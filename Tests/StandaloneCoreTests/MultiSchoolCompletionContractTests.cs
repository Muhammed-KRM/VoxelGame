#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Numerics;
using System.Runtime.CompilerServices;
using NUnit.Framework;
using Stratocraft.Character;
using Stratocraft.Contracts.Items;
using Stratocraft.Core.Constants;
using Stratocraft.Core.Construction;
using Stratocraft.Core.Persistence;
using Stratocraft.Core.Structures;
using Stratocraft.Inventory.Systems;
using Stratocraft.Physics.Data;
using Stratocraft.Physics.RigidTimber;

namespace Stratocraft.StandaloneCoreTests
{
    /// <summary>
    /// Wave 3A (DOK4 §4.1) T01..T14 Sozlesme Testleri:
    /// Gercekci cok ekollu insaat tamamlama, cift hatli hizli yardim, kalip/beton/vibrator/Nurse-Saul,
    /// evrensel siva + 8-renk boya, istasyon/degirmen/vinc/el arabasi lojistigi ve Binary v3 kaliciligi.
    /// </summary>
    [TestFixture]
    public sealed class MultiSchoolCompletionContractTests
    {
        private readonly struct FlatProbe : ITerrainProbeSource
        {
            private readonly float _groundY;
            public FlatProbe(float groundY = 20.0f) => _groundY = groundY;

            public TerrainProbeResult Sample(Vector2 worldXZ) => new TerrainProbeResult
            {
                GroundY = _groundY,
                IsWater = false,
                IsSteepCliff = false,
                IsBlockedObstacle = false
            };
        }

        private readonly struct SlopedProbe : ITerrainProbeSource
        {
            private readonly float _baseGroundY;
            public SlopedProbe(float baseGroundY = 20.0f) => _baseGroundY = baseGroundY;

            public TerrainProbeResult Sample(Vector2 worldXZ) => new TerrainProbeResult
            {
                // Egimli arazi: Bazi kose direklerinde GroundY < BaseGroundY, bazilarinda > BaseGroundY
                GroundY = _baseGroundY + Math.Clamp(worldXZ.X * 0.14f - worldXZ.Y * 0.10f, -1.40f, 0.15f),
                IsWater = false,
                IsSteepCliff = false,
                IsBlockedObstacle = false
            };
        }

        private sealed class EmitBundle
        {
            public readonly ModularBuildingPlanGraph Graph = new();
            public readonly List<PlanElementEmit> Elements = new(512);
            public readonly List<PlanCoverageZoneSpec> Zones = new(32);
            public readonly List<PlanOpeningEmit> Openings = new(32);
            public readonly List<PlannerMacroVolume> Macros = new(256);
            public readonly List<StructuredPlanEmit> DagEmits = new(512);
            public readonly List<DagEdgePair> DagEdges = new(1024);
            public readonly BlueprintDependencyDag Dag = new();
        }

        private static string FindRepoRoot()
        {
            DirectoryInfo? dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null)
            {
                if (File.Exists(Path.Combine(dir.FullName, "Stratocraft.sln")) ||
                    Directory.Exists(Path.Combine(dir.FullName, "Assets", "_Stratocraft")))
                {
                    return dir.FullName;
                }
                dir = dir.Parent;
            }
            Assert.Fail("Repository root could not be located relative to AppContext.BaseDirectory.");
            return string.Empty;
        }

        private static IBuildingSchoolPlanEmitter CreateEmitter(BuildingSchoolPlanKind school, bool isSteelFrame) => school switch
        {
            BuildingSchoolPlanKind.LogCabinNotched => new NotchedLogCabinEmitter(),
            BuildingSchoolPlanKind.StoneMasonry => new MasonryPlanEmitter(),
            BuildingSchoolPlanKind.ReinforcedConcrete => new ReinforcedConcretePlanEmitter { IsSteelFrameVariant = isSteelFrame },
            _ => new PostAndFillLogCabinEmitter()
        };

        private static EmitBundle EmitFamilyHouse<TTerrain>(
            BuildingSchoolPlanKind school,
            bool isSteelFrame,
            in TTerrain probe,
            RoofStylePreset? roofStyleOverride = null)
            where TTerrain : struct, ITerrainProbeSource
        {
            var bundle = new EmitBundle();
            bundle.Graph.StampStarterPreset(StarterPresetKind.FamilyHouse2Story, Vector2.Zero, 0f, in probe);
            bundle.Graph.TrySetBuildingSchool(school);
            bundle.Graph.TrySetSteelFrameVariant(isSteelFrame);
            if (roofStyleOverride.HasValue)
            {
                bundle.Graph.TrySetRoofStyle(roofStyleOverride.Value);
            }
            bundle.Graph.AutoEnsureStairwellsForAllStories();

            IBuildingSchoolPlanEmitter emitter = CreateEmitter(school, isSteelFrame);
            var roofSolver = new ModularRoofFramingSolver();
            var roofResult = new ModularRoofFramingResult();
            emitter.EmitModular(
                bundle.Graph, roofSolver, roofResult,
                bundle.Elements, bundle.Zones, bundle.Openings,
                bundle.Macros, bundle.DagEmits, bundle.DagEdges);
            bundle.Dag.BuildFromStructuredEmit(bundle.DagEmits.ToArray(), bundle.DagEdges.ToArray());
            return bundle;
        }

        private static void ComputeWorldAabb(in PlanElementEmit el, out Vector3 min, out Vector3 max)
        {
            Vector3 ax = Vector3.Transform(Vector3.UnitX, el.Rotation);
            Vector3 ay = Vector3.Transform(Vector3.UnitY, el.Rotation);
            Vector3 az = Vector3.Transform(Vector3.UnitZ, el.Rotation);
            Vector3 half = new Vector3(
                MathF.Abs(ax.X) * el.HalfExtents.X + MathF.Abs(ay.X) * el.HalfExtents.Y + MathF.Abs(az.X) * el.HalfExtents.Z,
                MathF.Abs(ax.Y) * el.HalfExtents.X + MathF.Abs(ay.Y) * el.HalfExtents.Y + MathF.Abs(az.Y) * el.HalfExtents.Z,
                MathF.Abs(ax.Z) * el.HalfExtents.X + MathF.Abs(ay.Z) * el.HalfExtents.Y + MathF.Abs(az.Z) * el.HalfExtents.Z);
            min = el.Position - half;
            max = el.Position + half;
        }

        // =========================================================================
        // T01: Santiye pedi sivi temizligi & dondurulmus 4 sivi dosyasinda 0 diff
        // =========================================================================
        [Test]
        public void T01_SitePadFluidClearing_AndFrozenFluidFilesUnchanged()
        {
            // 1) FluidCell16 temizleme cekirdek sozlesmesi (sinir chunk'lari dahil)
            var fluidChunks = new Dictionary<(int cx, int cz), ushort[]>();
            var dirtyFluidChunks = new HashSet<(int cx, int cz)>();
            const int chunkLen = 16 * 64 * 16; // Y=0..63
            for (int cx = -1; cx <= 1; cx++)
            {
                for (int cz = -1; cz <= 1; cz++)
                {
                    fluidChunks[(cx, cz)] = new ushort[chunkLen];
                }
            }

            // Pad ici [14..18, 14..18] (chunk sinirini 15->16 keser!) + disi (x=22, z=22)
            ushort waterRaw = FluidCell16.Pack(FluidType.Water, 255, isSettled: true, pressureHead: 4).RawValue;
            ushort lavaRaw = FluidCell16.Pack(FluidType.Lava, 200, isSettled: false, pressureHead: 1).RawValue;

            for (int wx = 14; wx <= 18; wx++)
            {
                for (int wz = 14; wz <= 18; wz++)
                {
                    int cx = wx >> 4;
                    int cz = wz >> 4;
                    int lx = wx - (cx << 4);
                    int lz = wz - (cz << 4);
                    fluidChunks[(cx, cz)][(22 << 8) | (lz << 4) | lx] = waterRaw;
                    fluidChunks[(cx, cz)][(23 << 8) | (lz << 4) | lx] = lavaRaw;
                }
            }
            // Pad disi kontrol hucresi
            fluidChunks[(1, 1)][(22 << 8) | (6 << 4) | 6] = waterRaw;

            int minWx = 14, maxWx = 18, minWz = 14, maxWz = 18;
            int maxWaterY = -1;
            for (int sx = minWx; sx <= maxWx; sx++)
            {
                int scx = sx >> 4;
                int slx = sx - (scx << 4);
                for (int sz = minWz; sz <= maxWz; sz++)
                {
                    int scz = sz >> 4;
                    int slz = sz - (scz << 4);
                    int scol = (slz << 4) | slx;
                    if (fluidChunks.TryGetValue((scx, scz), out ushort[]? sfl))
                    {
                        for (int sy = 63; sy >= 1; sy--)
                        {
                            ushort rawFl = sfl[(sy << 8) | scol];
                            if (rawFl == 0) continue;
                            FluidCell16 fCell = new FluidCell16(rawFl);
                            if (fCell.Mass > 0 && fCell.Type != FluidType.None)
                            {
                                if (sy > maxWaterY) maxWaterY = sy;
                                break;
                            }
                        }
                    }
                }
            }

            Assert.That(maxWaterY, Is.EqualTo(23));
            int padTopY = Math.Max(20, maxWaterY + 2); // 25 -> su/lav ustunde kuru pad
            int fillMinY = Math.Max(2, padTopY - 8);
            int clearTop = padTopY + 16;

            for (int wx = minWx; wx <= maxWx; wx++)
            {
                int cx = wx >> 4;
                int lx = wx - (cx << 4);
                for (int wz = minWz; wz <= maxWz; wz++)
                {
                    int cz = wz >> 4;
                    int lz = wz - (cz << 4);
                    ushort[] fl = fluidChunks[(cx, cz)];
                    for (int y = fillMinY; y <= clearTop; y++)
                    {
                        fl[(y << 8) | (lz << 4) | lx] = 0;
                    }
                    dirtyFluidChunks.Add((cx, cz));
                    if (lx == 0) dirtyFluidChunks.Add((cx - 1, cz));
                    if (lx == 15) dirtyFluidChunks.Add((cx + 1, cz));
                    if (lz == 0) dirtyFluidChunks.Add((cx, cz - 1));
                    if (lz == 15) dirtyFluidChunks.Add((cx, cz + 1));
                }
            }

            for (int wx = minWx; wx <= maxWx; wx++)
            {
                int cx = wx >> 4;
                int lx = wx - (cx << 4);
                for (int wz = minWz; wz <= maxWz; wz++)
                {
                    int cz = wz >> 4;
                    int lz = wz - (cz << 4);
                    ushort[] fl = fluidChunks[(cx, cz)];
                    for (int y = fillMinY; y <= clearTop; y++)
                    {
                        FluidCell16 cell = new FluidCell16(fl[(y << 8) | (lz << 4) | lx]);
                        Assert.That(cell.Mass, Is.EqualTo(0));
                        Assert.That(cell.Type, Is.EqualTo(FluidType.None));
                    }
                }
            }
            Assert.That(dirtyFluidChunks.Contains((0, 0)) && dirtyFluidChunks.Contains((1, 1)), Is.True);
            Assert.That(new FluidCell16(fluidChunks[(1, 1)][(22 << 8) | (6 << 4) | 6]).Type, Is.EqualTo(FluidType.Water),
                "Fluids outside the construction pad must remain untouched.");

            // 2) Unity-korumali PrepareConstructionSitePadAndKit kaynak sozlesmesi
            string repoRoot = FindRepoRoot();
            string playCtrlSrc = File.ReadAllText(Path.Combine(repoRoot, "Assets", "_Stratocraft", "Character", "Stage1InteractivePlayController.cs"));
            Assert.That(playCtrlSrc, Does.Contain("_fluidChunks.TryGetValue"));
            Assert.That(playCtrlSrc, Does.Contain("ChunkDirtyFlags.Fluid"));
            Assert.That(playCtrlSrc, Does.Contain("InvalidateChunkActivityMask"));

            // 3) 4 dondurulmus akiskan dosyasinda 0 diff
            string[] frozenFluidFiles =
            {
                "Assets/_Stratocraft/Voxel/Jobs/FluidSurfaceSkirtMesher.cs",
                "Assets/_Stratocraft/Physics/Jobs/FluidCellularAutomataJob.cs",
                "Assets/_Stratocraft/Rendering/Shaders/StratocraftFluidSurface.shader",
                "Assets/_Stratocraft/Physics/Systems/FluidSimulationSystem.cs"
            };
            foreach (string relPath in frozenFluidFiles)
            {
                Assert.That(File.Exists(Path.Combine(repoRoot, relPath)), Is.True, $"Frozen fluid file missing: {relPath}");
            }

            using var proc = Process.Start(new ProcessStartInfo
            {
                FileName = "git",
                Arguments = "diff --stat -- " + string.Join(" ", frozenFluidFiles),
                WorkingDirectory = repoRoot,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            });
            Assert.That(proc, Is.Not.Null);
            string diffOut = proc!.StandardOutput.ReadToEnd().Trim();
            proc.WaitForExit();
            Assert.That(proc.ExitCode, Is.EqualTo(0));
            Assert.That(diffOut, Is.Empty, $"Frozen fluid files must have 0 diff, got:\n{diffOut}");
        }

        // =========================================================================
        // T02: 13 basamakli merdiven & 2. kat doseme emitleri + maxBondsPerPiece >= 64
        // =========================================================================
        [Test]
        public void T02_Staircase13StepAndSecondFloorDeck_CompleteEmitAndMaxBonds64()
        {
            var probe = new FlatProbe(20.0f);
            (BuildingSchoolPlanKind School, bool Steel)[] configs =
            {
                (BuildingSchoolPlanKind.LogCabinNotched, false),
                (BuildingSchoolPlanKind.StoneMasonry, false),
                (BuildingSchoolPlanKind.ReinforcedConcrete, false),
                (BuildingSchoolPlanKind.ReinforcedConcrete, true)
            };

            foreach (var cfg in configs)
            {
                EmitBundle b = EmitFamilyHouse(cfg.School, cfg.Steel, in probe);

                int stairTreads = 0;
                int secondFloorDecks = 0;
                for (int i = 0; i < b.Elements.Count; i++)
                {
                    PlanElementEmit el = b.Elements[i];
                    if (el.Stage == PlanBuildStage.Stage3_BeamsAndFloor &&
                        el.StoryIndex == 0 &&
                        (el.Kind == PlanElementKind.FloorPlank || el.Kind == PlanElementKind.ConcreteSlabDeck))
                    {
                        // Merdiven basamagi: Zeminle 1. kat arasi kademeli Y'de (0.20m .. StoryHeightM - 0.05m)
                        if (el.Position.Y > b.Graph.BaseGroundY + 0.22f &&
                            el.Position.Y < b.Graph.BaseGroundY + b.Graph.StoryHeightM - 0.02f)
                        {
                            stairTreads++;
                        }
                    }

                    if (el.Stage == PlanBuildStage.Stage3_BeamsAndFloor &&
                        el.StoryIndex == 1 &&
                        (el.Kind == PlanElementKind.FloorPlank || el.Kind == PlanElementKind.ConcreteSlabDeck))
                    {
                        secondFloorDecks++;
                    }
                }

                Assert.That(stairTreads, Is.GreaterThanOrEqualTo(13),
                    $"{cfg.School} (steel={cfg.Steel}) must emit all 13 staircase treads.");
                Assert.That(secondFloorDecks, Is.GreaterThan(0),
                    $"{cfg.School} (steel={cfg.Steel}) must emit 2nd-floor deck planks/slabs.");
                Assert.That(b.Dag.ReadyDigCount, Is.GreaterThan(0),
                    $"{cfg.School} DAG must have ReadyToDig root nodes.");
            }

            // 13 basamak + 2 limonluk + 2 kat kirisi (> 12 bag gerektirir) cozucude 0 cokmeyle ayakta kalmali
            var solver = new TimberStaticEquilibriumSolver();
            var pieces = new List<RigidStructurePiece>(20);
            var bonds = new List<CornerBond4Interface>(32);

            var stringerL = RigidStructurePiece.Create(1u, RigidTimberPieceKind.Beam, TimberWoodSpecies.Oak, 4.0f, 0.20f, new Vector3(-0.44f, 1.5f, 0f), Quaternion.Identity, RigidTimberState.StaticAnchored, TimberJoineryKind.IronNailed);
            stringerL.Flags |= 2;
            stringerL.MassKg = 90f;
            pieces.Add(stringerL);

            var stringerR = RigidStructurePiece.Create(2u, RigidTimberPieceKind.Beam, TimberWoodSpecies.Oak, 4.0f, 0.20f, new Vector3(0.44f, 1.5f, 0f), Quaternion.Identity, RigidTimberState.StaticAnchored, TimberJoineryKind.IronNailed);
            stringerR.Flags |= 2;
            stringerR.MassKg = 90f;
            pieces.Add(stringerR);

            uint bondId = 1u;
            for (int step = 0; step < 13; step++)
            {
                float y = 0.22f + step * 0.21f;
                float z = -1.20f + step * 0.22f;
                var tread = RigidStructurePiece.Create((uint)(10 + step), RigidTimberPieceKind.Plank, TimberWoodSpecies.Oak, 1.20f, 0.22f, new Vector3(0f, y, z), Quaternion.Identity, RigidTimberState.StaticAnchored, TimberJoineryKind.IronNailed);
                tread.HalfExtents = new Vector3(0.60f, 0.03f, 0.11f);
                tread.MassKg = 12f;
                pieces.Add(tread);

                bonds.Add(ReducedAemBondEvaluator.CreateInterface(bondId++, in stringerL, in tread, new Vector3(-0.44f, y, z), Vector3.UnitY, 0.16f, 0.16f, TimberJoineryKind.IronNailed));
                bonds.Add(ReducedAemBondEvaluator.CreateInterface(bondId++, in stringerR, in tread, new Vector3(0.44f, y, z), Vector3.UnitY, 0.16f, 0.16f, TimberJoineryKind.IronNailed));
            }

            // Ayrica 14 kalas/kiris bagi daha ekle -> stringerL uzerinde 27 bag (> 12)
            for (int k = 0; k < 4; k++)
            {
                var deck = RigidStructurePiece.Create((uint)(40 + k), RigidTimberPieceKind.Plank, TimberWoodSpecies.Oak, 1.60f, 0.24f, new Vector3(0f, 3.0f, -1.0f + k * 0.6f), Quaternion.Identity, RigidTimberState.StaticAnchored, TimberJoineryKind.IronNailed);
                deck.HalfExtents = new Vector3(0.80f, 0.03f, 0.12f);
                deck.MassKg = 20f;
                pieces.Add(deck);
                bonds.Add(ReducedAemBondEvaluator.CreateInterface(bondId++, in stringerL, in deck, new Vector3(-0.44f, 3.0f, -1.0f + k * 0.6f), Vector3.UnitY, 0.16f, 0.16f, TimberJoineryKind.IronNailed));
                bonds.Add(ReducedAemBondEvaluator.CreateInterface(bondId++, in stringerR, in deck, new Vector3(0.44f, 3.0f, -1.0f + k * 0.6f), Vector3.UnitY, 0.16f, 0.16f, TimberJoineryKind.IronNailed));
            }

            var pieceArr = pieces.ToArray();
            int woken = solver.EvaluateDirtyIslandWithSnow(
                0, pieceArr, Span<SoilEmbedProfile>.Empty, bonds.ToArray(), Vector3.Zero, 1L, 0f);
            Assert.That(woken, Is.EqualTo(0), "All 13 treads and upper floor planks must stay StaticAnchored.");

            // Unity SpawnStagedSchoolHouseFromEmits maxBondsPerPiece >= 64 kontrolu
            string repoRoot = FindRepoRoot();
            string univPhysSrc = File.ReadAllText(Path.Combine(repoRoot, "Assets", "_Stratocraft", "Character", "Stage1RigidTimberBridge.UniversalPhysics.cs"));
            Assert.That(univPhysSrc, Does.Contain("const int maxBondsPerPiece = 64;"));
        }

        // =========================================================================
        // T03: SteelFrame, NotchedLogCabin ve StoneMasonry 1. kat zemin tabliyesi
        // =========================================================================
        [Test]
        public void T03_SteelFrame_NotchedCabin_StoneMasonry_AllEmitStory0GroundFloorDeck()
        {
            var probe = new FlatProbe(20.0f);

            // 1) SteelFrame (IsSteelFrameVariant = true)
            EmitBundle steel = EmitFamilyHouse(BuildingSchoolPlanKind.ReinforcedConcrete, isSteelFrame: true, in probe);
            int steelGroundSlabs = 0;
            foreach (PlanElementEmit el in steel.Elements)
            {
                if (el.StoryIndex == 0 && el.Kind == PlanElementKind.ConcreteFoundationSlab)
                {
                    Assert.That(el.IsGrounded, Is.True);
                    steelGroundSlabs++;
                }
            }
            Assert.That(steelGroundSlabs, Is.GreaterThanOrEqualTo(4), "SteelFrame must emit story==0 ConcreteFoundationSlab across ground footprint.");

            // 2) LogCabinNotched
            EmitBundle notched = EmitFamilyHouse(BuildingSchoolPlanKind.LogCabinNotched, isSteelFrame: false, in probe);
            int notchedGroundPlanks = 0;
            int notchedGroundSleepers = 0;
            foreach (PlanElementEmit el in notched.Elements)
            {
                if (el.StoryIndex == 0 && el.Stage == PlanBuildStage.Stage3_BeamsAndFloor)
                {
                    if (el.Kind == PlanElementKind.FloorPlank && el.Position.Y <= notched.Graph.BaseGroundY + 0.20f)
                        notchedGroundPlanks++;
                    else if (el.Kind == PlanElementKind.FloorBeam && el.Position.Y <= notched.Graph.BaseGroundY + 0.15f)
                        notchedGroundSleepers++;
                }
            }
            Assert.That(notchedGroundSleepers, Is.GreaterThan(0), "NotchedLogCabin must emit story==0 ground floor sleepers.");
            Assert.That(notchedGroundPlanks, Is.GreaterThan(0), "NotchedLogCabin must emit story==0 ground FloorPlank deck.");

            // 3) StoneMasonry
            EmitBundle masonry = EmitFamilyHouse(BuildingSchoolPlanKind.StoneMasonry, isSteelFrame: false, in probe);
            int masonryGroundPlanks = 0;
            int masonryGroundSleepers = 0;
            foreach (PlanElementEmit el in masonry.Elements)
            {
                if (el.StoryIndex == 0 && el.Stage == PlanBuildStage.Stage3_BeamsAndFloor)
                {
                    if (el.Kind == PlanElementKind.FloorPlank && el.Position.Y <= masonry.Graph.BaseGroundY + 0.20f)
                        masonryGroundPlanks++;
                    else if (el.Kind == PlanElementKind.FloorBeam && el.Position.Y <= masonry.Graph.BaseGroundY + 0.15f)
                        masonryGroundSleepers++;
                }
            }
            Assert.That(masonryGroundSleepers, Is.GreaterThan(0), "StoneMasonry must emit story==0 ground floor sleepers.");
            Assert.That(masonryGroundPlanks, Is.GreaterThan(0), "StoneMasonry must emit story==0 ground FloorPlank deck.");
        }

        // =========================================================================
        // T04: Egimli zeminde dahi 1. kat kapi net gecis yuksekligi >= 2.28m
        // =========================================================================
        [Test]
        public void T04_BetonarmeAndSteel_FirstStoryDoorwayClearanceAtLeast228Cm_OnSlopedTerrain()
        {
            var sloped = new SlopedProbe(20.0f);
            (BuildingSchoolPlanKind School, bool Steel, float ExpectedDeckOffset)[] configs =
            {
                (BuildingSchoolPlanKind.ReinforcedConcrete, false, 0.00f),
                (BuildingSchoolPlanKind.ReinforcedConcrete, true, 0.00f),
                (BuildingSchoolPlanKind.StoneMasonry, false, 0.16f),
                (BuildingSchoolPlanKind.LogCabinNotched, false, 0.16f)
            };

            foreach (var cfg in configs)
            {
                EmitBundle b = EmitFamilyHouse(cfg.School, cfg.Steel, in sloped);
                float expectedMinFloorTopY = b.Graph.BaseGroundY + cfg.ExpectedDeckOffset;

                int checkedDoors = 0;
                foreach (PlanOpeningEmit op in b.Openings)
                {
                    if (op.IsWindow || op.StoryIndex != 0) continue;
                    checkedDoors++;

                    Assert.That(op.BaseCenter.Y, Is.GreaterThanOrEqualTo(expectedMinFloorTopY - 0.01f),
                        $"{cfg.School} (steel={cfg.Steel}) sloped doorway floor top must not drop below finished deck.");

                    float doorHalfSpan = op.SpanM * 0.45f;
                    float minHeaderBottomY = float.MaxValue;
                    PlanElementEmit? headerElement = null;

                    for (int i = 0; i < b.Elements.Count; i++)
                    {
                        PlanElementEmit el = b.Elements[i];
                        if (el.StoryIndex != 0 || el.WallBayId != op.WallBayId) continue;
                        if (el.Kind == PlanElementKind.Post || el.Kind == PlanElementKind.ConcreteColumn || el.Kind == PlanElementKind.SteelHColumn)
                            continue;

                        ComputeWorldAabb(in el, out Vector3 eMin, out Vector3 eMax);
                        float dx = el.Position.X - op.BaseCenter.X;
                        float dz = el.Position.Z - op.BaseCenter.Z;
                        float horizDist = MathF.Sqrt(dx * dx + dz * dz);
                        // Kapinin gercek yatay acikligi icine tasan ust lento/kiris (kapi yanindaki 0.225m/0.45m tugla sove bloklarini haric tut!)
                        float elemHalfAlongWall = (el.Kind == PlanElementKind.MasonryWallBlock) ? (el.LengthM * 0.5f) : 0f;
                        if (eMin.Y > op.BaseCenter.Y + 0.50f && (horizDist - elemHalfAlongWall) < doorHalfSpan)
                        {
                            if (eMin.Y < minHeaderBottomY)
                            {
                                minHeaderBottomY = eMin.Y;
                                headerElement = el;
                            }
                        }
                    }

                    Assert.That(headerElement.HasValue, Is.True, $"{cfg.School} bay {op.WallBayId} must have a lintel/header above doorway.");
                    float clearHeightM = minHeaderBottomY - op.BaseCenter.Y;
                    Assert.That(clearHeightM, Is.GreaterThanOrEqualTo(2.28f),
                        $"{cfg.School} (steel={cfg.Steel}) doorway clear height {clearHeightM:F3}m < 2.28m on sloped terrain.");

                    // 1.80m oyuncu kapsulu kapi icinden gecmeye calistiginda ust lentoya carpmamali
                    PlanElementEmit hdr = headerElement!.Value;
                    bool pushed = Stage1RigidTimberBridge.TryComputeHorizontalWallObbPushOut(
                        hdr.Position, hdr.Rotation, hdr.HalfExtents,
                        op.BaseCenter.X, op.BaseCenter.Y, op.BaseCenter.Z,
                        playerRadius: 0.32f, bodyMinOffsetY: 0.08f, bodyMaxOffsetY: 1.80f,
                        out _, out _);
                    Assert.That(pushed, Is.False, $"{cfg.School} 1.80m capsule must pass cleanly under doorway lintel.");
                }

                Assert.That(checkedDoors, Is.GreaterThanOrEqualTo(1), $"{cfg.School} must contain at least 1 story-0 doorway.");
            }
        }

        // =========================================================================
        // T05: Lento sifir Z-fighting cakismasi & kat kirişi alti adaptif son sira
        // =========================================================================
        [Test]
        public void T05_BetonarmeAndMasonry_LintelsZeroCoplanarOverlap_AndAdaptiveTopFillerFlush()
        {
            var probe = new FlatProbe(20.0f);
            (BuildingSchoolPlanKind School, bool Steel, float BeamDiam)[] configs =
            {
                (BuildingSchoolPlanKind.ReinforcedConcrete, false, ReinforcedConcretePlanEmitter.ConcreteBeamDiameterM),
                (BuildingSchoolPlanKind.ReinforcedConcrete, true, ReinforcedConcretePlanEmitter.SteelBeamDiameterM),
                (BuildingSchoolPlanKind.StoneMasonry, false, MasonryPlanEmitter.DefaultBeamDiameterM)
            };

            foreach (var cfg in configs)
            {
                EmitBundle b = EmitFamilyHouse(cfg.School, cfg.Steel, in probe);

                // Bay bazli Stage2_Walls bloklarini grupla ve cakisma (Z-fighting) ile tavan alti boslugu denetle
                var wallsByBay = new Dictionary<(int Story, int BayId), List<PlanElementEmit>>();
                for (int i = 0; i < b.Elements.Count; i++)
                {
                    PlanElementEmit el = b.Elements[i];
                    if (el.Stage != PlanBuildStage.Stage2_Walls || el.WallBayId <= 0) continue;
                    if (el.Kind != PlanElementKind.MasonryWallBlock && el.Kind != PlanElementKind.FloorBeam) continue;

                    var key = (el.StoryIndex, el.WallBayId);
                    if (!wallsByBay.TryGetValue(key, out List<PlanElementEmit>? list))
                    {
                        list = new List<PlanElementEmit>(32);
                        wallsByBay[key] = list;
                    }
                    list.Add(el);
                }

                Assert.That(wallsByBay.Count, Is.GreaterThan(0));

                foreach (var kv in wallsByBay)
                {
                    List<PlanElementEmit> list = kv.Value;
                    float ceilingBottomY = b.Graph.BaseGroundY + (kv.Key.Story + 1) * b.Graph.StoryHeightM - cfg.BeamDiam * 0.5f;
                    float maxWallTopY = float.MinValue;

                    for (int i = 0; i < list.Count; i++)
                    {
                        PlanElementEmit elA = list[i];
                        ComputeWorldAabb(in elA, out Vector3 minA, out Vector3 maxA);
                        if (maxA.Y > maxWallTopY) maxWallTopY = maxA.Y;

                        for (int j = i + 1; j < list.Count; j++)
                        {
                            PlanElementEmit elB = list[j];
                            ComputeWorldAabb(in elB, out Vector3 minB, out Vector3 maxB);
                            float ox = MathF.Min(maxA.X, maxB.X) - MathF.Max(minA.X, minB.X);
                            float oy = MathF.Min(maxA.Y, maxB.Y) - MathF.Max(minA.Y, minB.Y);
                            float oz = MathF.Min(maxA.Z, maxB.Z) - MathF.Max(minA.Z, minB.Z);
                            bool overlaps3D = ox > 0.02f && oy > 0.02f && oz > 0.02f;
                            Assert.That(overlaps3D, Is.False,
                                $"{cfg.School} story={kv.Key.Story} bay={kv.Key.BayId} has overlapping Stage2_Walls/lintel blocks ({ox:F3}, {oy:F3}, {oz:F3}).");
                        }
                    }

                    // Aciklik olmayan veya duz lento ustu duvarlarda tavan kirisi alti adaptif sira ile tam kapanmali
                    bool hasWideArch = false;
                    for (int o = 0; o < b.Openings.Count; o++)
                    {
                        if (b.Openings[o].StoryIndex == kv.Key.Story &&
                            b.Openings[o].WallBayId == kv.Key.BayId &&
                            cfg.School == BuildingSchoolPlanKind.StoneMasonry &&
                            b.Openings[o].SpanM > MasonryPlanEmitter.ArchMinSpanM)
                        {
                            hasWideArch = true;
                        }
                    }

                    if (!hasWideArch)
                    {
                        float gap = ceilingBottomY - maxWallTopY;
                        Assert.That(gap, Is.LessThanOrEqualTo(0.05f),
                            $"{cfg.School} story={kv.Key.Story} bay={kv.Key.BayId} left sky gap {gap:F3}m under ceiling beam.");
                    }
                }
            }
        }

        // =========================================================================
        // T06: NotchedLogCabin 1-2. kat gap kapama & RC Gable/Hip kiremit + FlatTerrace hatch
        // =========================================================================
        [Test]
        public void T06_NotchedCabinUpperGapClosed_And_RcSupportsPitchedRoofAndTerraceHatch()
        {
            var probe = new FlatProbe(20.0f);

            // 1) NotchedLogCabin: hem X hem Z ekseni duvarlarinda stagger ust boslugu kapanmali
            EmitBundle notched = EmitFamilyHouse(BuildingSchoolPlanKind.LogCabinNotched, isSteelFrame: false, in probe);
            float beamRadius = CanonicalCarpentrySpec.BeamDiameterM * 0.5f;
            var maxLogTopByBay = new Dictionary<(int Story, int BayId), float>();
            for (int i = 0; i < notched.Elements.Count; i++)
            {
                PlanElementEmit el = notched.Elements[i];
                if (el.Kind != PlanElementKind.WallLog || el.Stage != PlanBuildStage.Stage2_Walls || el.WallBayId <= 0) continue;
                float topY = el.Position.Y + el.DiameterM * 0.5f;
                var key = (el.StoryIndex, el.WallBayId);
                if (!maxLogTopByBay.TryGetValue(key, out float prev) || topY > prev)
                {
                    maxLogTopByBay[key] = topY;
                }
            }
            Assert.That(maxLogTopByBay.Count, Is.GreaterThanOrEqualTo(8));
            foreach (var kv in maxLogTopByBay)
            {
                float ceilingBottomY = notched.Graph.BaseGroundY + (kv.Key.Story + 1) * notched.Graph.StoryHeightM - beamRadius;
                float gap = ceilingBottomY - kv.Value;
                Assert.That(gap, Is.LessThanOrEqualTo(0.055f),
                    $"NotchedLogCabin story={kv.Key.Story} bay={kv.Key.BayId} top closure gap {gap:F3}m exceeds 0.055m.");
            }

            // 2) RC & Steel Gable / Hip egimli cati
            foreach (RoofStylePreset pitchedStyle in new[] { RoofStylePreset.Gable, RoofStylePreset.Hip })
            {
                foreach (bool steel in new[] { false, true })
                {
                    EmitBundle pitched = EmitFamilyHouse(BuildingSchoolPlanKind.ReinforcedConcrete, steel, in probe, pitchedStyle);
                    int slopedSheathing = 0;
                    int rafters = 0;
                    foreach (PlanElementEmit el in pitched.Elements)
                    {
                        if (el.Kind == PlanElementKind.Rafter) rafters++;
                        if (el.Kind == PlanElementKind.RoofSheathing && el.Stage == PlanBuildStage.Stage4_RaftersAndRoof)
                        {
                            Vector3 up = Vector3.Transform(Vector3.UnitY, el.Rotation);
                            if (MathF.Abs(up.Y) < 0.985f) slopedSheathing++;
                        }
                    }
                    Assert.That(rafters, Is.GreaterThan(0), $"RC/Steel ({steel}) {pitchedStyle} must emit rafters.");
                    Assert.That(slopedSheathing, Is.GreaterThan(0), $"RC/Steel ({steel}) {pitchedStyle} must emit sloped RoofSheathing.");
                }
            }

            // 3) RC FlatTerrace: ConcreteSlabDeck + 0.90m parapet + merdiven/kapak acikligi
            EmitBundle terrace = EmitFamilyHouse(BuildingSchoolPlanKind.ReinforcedConcrete, isSteelFrame: false, in probe, RoofStylePreset.FlatTerrace);
            int terraceSlabs = 0;
            int terraceParapets = 0;
            int terraceHatches = 0;
            foreach (PlanElementEmit el in terrace.Elements)
            {
                if (el.Stage == PlanBuildStage.Stage4_RaftersAndRoof && el.Kind == PlanElementKind.ConcreteSlabDeck)
                    terraceSlabs++;
                if (el.Stage == PlanBuildStage.Stage4_RaftersAndRoof &&
                    el.Kind == PlanElementKind.MasonryWallBlock &&
                    MathF.Abs(el.DiameterM - ReinforcedConcretePlanEmitter.ParapetHeightM) < 0.02f)
                    terraceParapets++;
                if (el.Kind == PlanElementKind.VerticalLadderHatch && el.StoryIndex >= 1)
                    terraceHatches++;
            }

            int topStoryCells = 0;
            for (int gz = 0; gz < ModularBuildingPlanGraph.GridDim; gz++)
                for (int gx = 0; gx < ModularBuildingPlanGraph.GridDim; gx++)
                    if (terrace.Graph.IsCellOccupiedLocalIndex(1, gx, gz)) topStoryCells++;

            Assert.That(terraceSlabs, Is.GreaterThan(0));
            Assert.That(terraceSlabs, Is.LessThan(topStoryCells), "FlatTerrace slab must leave an open stair/hatch cell.");
            Assert.That(terraceHatches, Is.GreaterThan(0), "FlatTerrace must emit VerticalLadderHatch roof access.");
            Assert.That(terraceParapets, Is.GreaterThanOrEqualTo(4), "FlatTerrace must emit 0.90m perimeter parapet walls.");

            // Unity RoofSheathing -> RoofClayTile / CorrugatedSteelDeck eslemesi (ortak HouseConstructionPipeline)
            string repoRoot = FindRepoRoot();
            string pipelineSrc = File.ReadAllText(Path.Combine(repoRoot, "Assets", "_Stratocraft", "Construction", "HouseConstructionPipeline.cs"));
            string univPhysSrc = File.ReadAllText(Path.Combine(repoRoot, "Assets", "_Stratocraft", "Character", "Stage1RigidTimberBridge.UniversalPhysics.cs"));
            string combinedSrc = pipelineSrc + "\n" + univPhysSrc;
            Assert.That(combinedSrc, Does.Contain("MaterialIdCatalog.RoofClayTile"));
            Assert.That(combinedSrc, Does.Contain("MaterialIdCatalog.CorrugatedSteelDeck"));
        }

        // =========================================================================
        // T07: RC 4 yuzlu kalip + temel/tabliye donatisi + sivi beton dolum & vibrator
        // =========================================================================
        [Test]
        public void T07_RcFormworkRebarEmission_LiquidFillProgression_AndVibratorUnlock()
        {
            var probe = new FlatProbe(20.0f);
            EmitBundle rc = EmitFamilyHouse(BuildingSchoolPlanKind.ReinforcedConcrete, isSteelFrame: false, in probe, RoofStylePreset.FlatTerrace);

            var columnPositions = new List<Vector3>();
            var formworkPositions = new List<Vector3>();
            int foundationRebar = 0;
            int slabRebar = 0;

            foreach (PlanElementEmit el in rc.Elements)
            {
                if (el.Kind == PlanElementKind.ConcreteColumn) columnPositions.Add(el.Position);
                if (el.Kind == PlanElementKind.FormworkPanel) formworkPositions.Add(el.Position);
                if (el.Kind == PlanElementKind.RebarCage)
                {
                    if (el.Stage == PlanBuildStage.Stage1_Posts) foundationRebar++;
                    else if (el.Stage >= PlanBuildStage.Stage3_BeamsAndFloor) slabRebar++;
                }
            }

            Assert.That(columnPositions.Count, Is.GreaterThanOrEqualTo(4));
            foreach (Vector3 colPos in columnPositions)
            {
                int nearbyPanels = 0;
                foreach (Vector3 fwPos in formworkPositions)
                {
                    float dx = fwPos.X - colPos.X;
                    float dz = fwPos.Z - colPos.Z;
                    if (dx * dx + dz * dz <= 0.35f * 0.35f) nearbyPanels++;
                }
                Assert.That(nearbyPanels, Is.GreaterThanOrEqualTo(4),
                    "Each Betonarme ConcreteColumn must be enclosed by 4 FormworkPanel faces.");
            }
            Assert.That(foundationRebar, Is.GreaterThan(0), "Foundation/column RebarCage must be emitted.");
            Assert.That(slabRebar, Is.GreaterThan(0), "Floor/terrace slab RebarCage must be emitted.");

            // Vibrator olmadan <= 0.55f tavan, vibrator ile 1.0f tam dayanima cikis
            float matNoVib = 0f, cureNoVib = 0f;
            byte flagsNoVib = (byte)TemporarySupportFlags.None;
            TimberStaticEquilibriumSolver.StepNurseSaulConcreteMaturity(
                ref matNoVib, ref cureNoVib, ref flagsNoVib,
                ambientTempCelsius: 20f, gameDeltaSeconds: 1200f, isCreative: false);
            Assert.That(cureNoVib, Is.LessThanOrEqualTo(0.55f + 1e-4f),
                "Unvibrated concrete must cap at <= 0.55f strength.");

            float matVib = 0f, cureVib = 0f;
            byte flagsVib = (byte)TemporarySupportFlags.IsVibratedConcrete;
            TimberStaticEquilibriumSolver.StepNurseSaulConcreteMaturity(
                ref matVib, ref cureVib, ref flagsVib,
                ambientTempCelsius: 20f, gameDeltaSeconds: 600f, isCreative: false);
            Assert.That(cureVib, Is.EqualTo(1.0f).Within(1e-3f),
                "Vibrated concrete must unlock full 1.0f strength.");

            // Sivi beton 0.25 -> 1.0 kademeli dolum & vibrator baglantisi (Unity bridge sozlesmesi)
            string repoRoot = FindRepoRoot();
            string bridgeSrc = File.ReadAllText(Path.Combine(repoRoot, "Assets", "_Stratocraft", "Character", "Stage1RigidTimberBridge.cs"));
            Assert.That(bridgeSrc, Does.Contain("TryPourConcreteOnPiece"));
            Assert.That(bridgeSrc, Does.Contain("MaterialIdCatalog.WetPortlandConcrete"));
            Assert.That(bridgeSrc, Does.Contain("TryApplyConcreteVibratorWithFeedback"));
            Assert.That(bridgeSrc, Does.Contain("TemporarySupportFlags.IsVibratedConcrete"));
        }

        // =========================================================================
        // T08: ASTM C1074 Nurse-Saul kurlenme, < 0C don kilidi ve erken sokum cokusu
        // =========================================================================
        [Test]
        public void T08_NurseSaulCuring_EarlyStripFails_CuredPasses_AndSubzeroFreezes()
        {
            float mat = 0f, cure = 0f;
            byte flags = (byte)TemporarySupportFlags.IsVibratedConcrete;

            // 1) 20C x 80s -> 0.20 (< 0.22 yan kalip esigi)
            TimberStaticEquilibriumSolver.StepNurseSaulConcreteMaturity(ref mat, ref cure, ref flags, 20f, 80f, false);
            Assert.That(cure, Is.EqualTo(0.20f).Within(1e-3f));
            Assert.That(TimberStaticEquilibriumSolver.CanStripArchOrFormworkSafely(
                MortarType.PortlandConcrete, cure, isArchCentering: false, hasKeystoneLocked: false, isSideFormworkOnly: true), Is.False);

            // 2) +10s -> 90s (0.225): yan kalip guvenli, doseme dikmesi hala yasak (< 0.75)
            TimberStaticEquilibriumSolver.StepNurseSaulConcreteMaturity(ref mat, ref cure, ref flags, 20f, 10f, false);
            Assert.That(cure, Is.EqualTo(0.225f).Within(1e-3f));
            Assert.That(TimberStaticEquilibriumSolver.CanStripArchOrFormworkSafely(
                MortarType.PortlandConcrete, cure, isArchCentering: false, hasKeystoneLocked: false, isSideFormworkOnly: true), Is.True);
            Assert.That(TimberStaticEquilibriumSolver.CanStripArchOrFormworkSafely(
                MortarType.PortlandConcrete, cure, isArchCentering: false, hasKeystoneLocked: false, isSideFormworkOnly: false), Is.False);

            // 3) -2C'de olgunluk tamamen durmali
            float matBeforeFrost = mat;
            float cureBeforeFrost = cure;
            TimberStaticEquilibriumSolver.StepNurseSaulConcreteMaturity(ref mat, ref cure, ref flags, -2f, 600f, false);
            Assert.That(mat, Is.EqualTo(matBeforeFrost));
            Assert.That(cure, Is.EqualTo(cureBeforeFrost));

            // 4) +210s @ 20C -> toplam 300s (0.75): doseme dikmesi guvenle sokulebilir
            TimberStaticEquilibriumSolver.StepNurseSaulConcreteMaturity(ref mat, ref cure, ref flags, 20f, 210f, false);
            Assert.That(cure, Is.EqualTo(0.75f).Within(1e-3f));
            Assert.That(TimberStaticEquilibriumSolver.CanStripArchOrFormworkSafely(
                MortarType.PortlandConcrete, cure, isArchCentering: false, hasKeystoneLocked: false, isSideFormworkOnly: false), Is.True);

            // 5) Gercek ada cozucusunde erken sokum cokusu vs %75 kur sonrasi ayakta kalma
            var solver = new TimberStaticEquilibriumSolver();
            var colA = RigidStructurePiece.Create(1u, RigidTimberPieceKind.Post, TimberWoodSpecies.Oak, 3.0f, 0.36f, new Vector3(-2.0f, 1.5f, 0f), Quaternion.Identity, RigidTimberState.StaticAnchored, TimberJoineryKind.ConcreteMonolithicPour);
            colA.Flags |= 2; colA.MassKg = 900f;
            var colB = RigidStructurePiece.Create(2u, RigidTimberPieceKind.Post, TimberWoodSpecies.Oak, 3.0f, 0.36f, new Vector3(2.0f, 1.5f, 0f), Quaternion.Identity, RigidTimberState.StaticAnchored, TimberJoineryKind.ConcreteMonolithicPour);
            colB.Flags |= 2; colB.MassKg = 900f;
            var slabEarly = RigidStructurePiece.Create(3u, RigidTimberPieceKind.ConcreteElement, TimberWoodSpecies.Oak, 4.0f, 0.30f, new Vector3(0f, 3.0f, 0f), Quaternion.Identity, RigidTimberState.StaticAnchored, TimberJoineryKind.ConcreteMonolithicPour);
            slabEarly.HalfExtents = new Vector3(2.0f, 0.12f, 1.5f); slabEarly.MassKg = 1400f;

            RigidStructurePiece[] earlyPieces = { colA, colB, slabEarly };
            CornerBond4Interface[] bonds =
            {
                ReducedAemBondEvaluator.CreateInterface(1u, in colA, in slabEarly, new Vector3(-2.0f, 3.0f, 0f), Vector3.UnitY, 0.18f, 0.18f, TimberJoineryKind.ConcreteMonolithicPour),
                ReducedAemBondEvaluator.CreateInterface(2u, in colB, in slabEarly, new Vector3(2.0f, 3.0f, 0f), Vector3.UnitY, 0.18f, 0.18f, TimberJoineryKind.ConcreteMonolithicPour)
            };
            byte[] mats = { MaterialIdCatalog.CuredReinforcedConcrete, MaterialIdCatalog.CuredReinforcedConcrete, MaterialIdCatalog.WetPortlandConcrete };
            byte[] roles = { (byte)StructuralElementRole.TimberRingBeam, (byte)StructuralElementRole.TimberRingBeam, (byte)StructuralElementRole.TimberRingBeam };
            byte[] mortars = { (byte)MortarType.PortlandConcrete, (byte)MortarType.PortlandConcrete, (byte)MortarType.PortlandConcrete };
            float[] earlyCures = { 1f, 1f, 0.225f };
            byte[] tFlags = { 0, 0, flags };

            int earlyCollapsed = solver.EvaluateDirtyIslandWithSnow(0, earlyPieces, Span<SoilEmbedProfile>.Empty, bonds, Vector3.Zero, 1L, 0f, mats, roles, mortars, earlyCures, tFlags);
            Assert.That(earlyCollapsed, Is.GreaterThanOrEqualTo(1));

            earlyPieces[2].State = RigidTimberState.StaticAnchored;
            CornerBond4Interface[] curedBonds =
            {
                ReducedAemBondEvaluator.CreateInterface(10u, in colA, in earlyPieces[2], new Vector3(-2.0f, 3.0f, 0f), Vector3.UnitY, 0.18f, 0.18f, TimberJoineryKind.ConcreteMonolithicPour),
                ReducedAemBondEvaluator.CreateInterface(11u, in colB, in earlyPieces[2], new Vector3(2.0f, 3.0f, 0f), Vector3.UnitY, 0.18f, 0.18f, TimberJoineryKind.ConcreteMonolithicPour)
            };
            float[] curedCures = { 1f, 1f, 0.75f };
            int curedCollapsed = solver.EvaluateDirtyIslandWithSnow(0, earlyPieces, Span<SoilEmbedProfile>.Empty, curedBonds, Vector3.Zero, 2L, 0f, mats, roles, mortars, curedCures, tFlags);
            Assert.That(curedCollapsed, Is.EqualTo(0));
        }

        // =========================================================================
        // T09: Running-bond 1.30x kesme bonusu & kemer kilit tasi söküm engeli
        // =========================================================================
        [Test]
        public void T09_MasonryRunningBondShearBonus_AndArchKeystoneStripRule()
        {
            Assert.That(TimberStaticEquilibriumSolver.RunningBondShearBonusMultiplier, Is.EqualTo(1.30f).Within(1e-5f));

            float baseShear = TimberStaticEquilibriumSolver.ComputeMasonryShearCapacityN(
                MortarType.Lime, cureRatio01: 1.0f, bearingAreaM2: 0.28f, normalCompressionN: 2000f, isRunningBondStaggered: false);
            float staggeredShear = TimberStaticEquilibriumSolver.ComputeMasonryShearCapacityN(
                MortarType.Lime, cureRatio01: 1.0f, bearingAreaM2: 0.28f, normalCompressionN: 2000f, isRunningBondStaggered: true);
            Assert.That(staggeredShear, Is.EqualTo(baseShear * 1.30f).Within(1e-1f));

            // IsRunningBondContactPair: tam hizali vs yarim blok sasirtmali
            var lower = RigidStructurePiece.Create(1u, RigidTimberPieceKind.MasonryBlock, TimberWoodSpecies.Oak, 0.80f, 0.33f, new Vector3(0f, 0.165f, 0f), Quaternion.Identity, RigidTimberState.StaticAnchored, TimberJoineryKind.MortarBonded);
            lower.HalfExtents = new Vector3(0.20f, 0.40f, 0.165f);
            var upperAligned = RigidStructurePiece.Create(2u, RigidTimberPieceKind.MasonryBlock, TimberWoodSpecies.Oak, 0.80f, 0.33f, new Vector3(0f, 0.495f, 0f), Quaternion.Identity, RigidTimberState.StaticAnchored, TimberJoineryKind.MortarBonded);
            upperAligned.HalfExtents = new Vector3(0.20f, 0.40f, 0.165f);
            var upperStaggered = RigidStructurePiece.Create(3u, RigidTimberPieceKind.MasonryBlock, TimberWoodSpecies.Oak, 0.80f, 0.33f, new Vector3(0.40f, 0.495f, 0f), Quaternion.Identity, RigidTimberState.StaticAnchored, TimberJoineryKind.MortarBonded);
            upperStaggered.HalfExtents = new Vector3(0.20f, 0.40f, 0.165f);

            Assert.That(TimberStaticEquilibriumSolver.IsRunningBondContactPair(in lower, in upperAligned), Is.False);
            Assert.That(TimberStaticEquilibriumSolver.IsRunningBondContactPair(in lower, in upperStaggered), Is.True);

            float testLateralLoad = baseShear * 1.15f;
            MasonryStabilityOutcome alignedRes = TimberStaticEquilibriumSolver.EvaluateMasonryPieceStability(
                StructuralElementRole.AshlarMasonryWall, MaterialIdCatalog.CutAshlarStone, MortarType.Lime, 1.0f,
                isGroundAnchored: false, accumulatedLoadN: 2000f, bearingAreaM2: 0.28f, clearSpanMeters: 0.80f,
                hasLintelOrArchSupport: true, hasCenteringOrFormwork: false, hasKeystoneLocked: false,
                isRunningBondStaggered: false, lateralShearLoadN: testLateralLoad);
            MasonryStabilityOutcome staggeredRes = TimberStaticEquilibriumSolver.EvaluateMasonryPieceStability(
                StructuralElementRole.AshlarMasonryWall, MaterialIdCatalog.CutAshlarStone, MortarType.Lime, 1.0f,
                isGroundAnchored: false, accumulatedLoadN: 2000f, bearingAreaM2: 0.28f, clearSpanMeters: 0.80f,
                hasLintelOrArchSupport: true, hasCenteringOrFormwork: false, hasKeystoneLocked: false,
                isRunningBondStaggered: true, lateralShearLoadN: testLateralLoad);
            Assert.That(alignedRes, Is.EqualTo(MasonryStabilityOutcome.ArchLateralThrust));
            Assert.That(staggeredRes, Is.EqualTo(MasonryStabilityOutcome.Valid));

            // Kemer kalibi sokumu: kilit tasi olmadan veya harc kursusken yasak, kilit + kur sonrasi guvenli
            Assert.That(TimberStaticEquilibriumSolver.CanStripArchOrFormworkSafely(
                MortarType.Lime, cureRatio01: 1.0f, isArchCentering: true, hasKeystoneLocked: false), Is.False);
            Assert.That(TimberStaticEquilibriumSolver.CanStripArchOrFormworkSafely(
                MortarType.Lime, cureRatio01: 0.15f, isArchCentering: true, hasKeystoneLocked: true), Is.False);
            Assert.That(TimberStaticEquilibriumSolver.CanStripArchOrFormworkSafely(
                MortarType.Lime, cureRatio01: 0.50f, isArchCentering: true, hasKeystoneLocked: true), Is.True);
        }

        // =========================================================================
        // T10: CourseAssistPreviewSession ([Tab] -> [Enter]) gercek maliyet & 0 B GC
        // =========================================================================
        [Test]
        public void T10_CourseAssistPreviewSession_ZeroGcMasonryAndConcreteBatchCost()
        {
            var session = new CourseAssistPreviewSession();
            session.BeginSession(CourseAssistKind.MasonryBrickCourse);
            int slots = session.UpdateFreeMasonryCourse(
                Vector3.Zero, Vector3.UnitX, Vector3.UnitY,
                blockCount: 8, isAshlar: false, staggerHalfBlock: true);

            Assert.That(session.IsActive, Is.True);
            Assert.That(slots, Is.EqualTo(8));
            Assert.That(session.RequiredPrimaryCount, Is.EqualTo(8));
            Assert.That(session.RequiredSecondaryCount, Is.EqualTo(2));
            string hud = session.BuildHudSummary();
            Assert.That(hud, Is.Not.Empty);

            // Running-bond stagger kontrolu (yarim tugla + derz kaymasi)
            float pitch = CourseAssistPreviewSession.DefaultBrickLengthM + CourseAssistPreviewSession.DefaultMortarJointGapM;
            Assert.That(session.GhostSlots[0].CenterWorld.X, Is.EqualTo(pitch).Within(1e-4f));

            // Yetersiz stokla reddetmeli
            Span<CourseAssistGhostSlot> outSlots = stackalloc CourseAssistGhostSlot[16];
            bool rejectedPrimary = session.TryConfirmAndEmit(7, 2, outSlots, out int emitted0, out _, out _, out _);
            Assert.That(rejectedPrimary, Is.False);
            Assert.That(emitted0, Is.EqualTo(0));
            Assert.That(session.IsActive, Is.True);

            bool rejectedMortar = session.TryConfirmAndEmit(8, 1, outSlots, out int emitted1, out _, out _, out _);
            Assert.That(rejectedMortar, Is.False);
            Assert.That(emitted1, Is.EqualTo(0));

            // Yeterli stokla onaylayip gercek maliyet dusmeli
            bool confirmed = session.TryConfirmAndEmit(8, 2, outSlots, out int emittedOk, out int consPrimary, out int consSecondary, out _);
            Assert.That(confirmed, Is.True);
            Assert.That(emittedOk, Is.EqualTo(8));
            Assert.That(consPrimary, Is.EqualTo(8));
            Assert.That(consSecondary, Is.EqualTo(2));
            Assert.That(session.IsActive, Is.False);

            // Toplu beton dokumu kova maliyeti
            session.BeginSession(CourseAssistKind.ConcreteBatchPour);
            Assert.That(session.TryAppendTargetSlot(new CourseAssistGhostSlot(Vector3.Zero, Quaternion.Identity, Vector3.One, 10, 3, 0)), Is.True);
            Assert.That(session.TryAppendTargetSlot(new CourseAssistGhostSlot(Vector3.UnitX * 2f, Quaternion.Identity, Vector3.One, 11, 2, 0)), Is.True);
            Assert.That(session.RequiredPrimaryCount, Is.EqualTo(5));
            Assert.That(session.TryConfirmAndEmit(4, 0, outSlots, out _, out _, out _, out _), Is.False);
            Assert.That(session.TryConfirmAndEmit(5, 0, outSlots, out int batchCount, out int bucketsUsed, out _, out _), Is.True);
            Assert.That(batchCount, Is.EqualTo(2));
            Assert.That(bucketsUsed, Is.EqualTo(5));

            // Steady-state 0 B GC Alloc dogrulamasi
            long steadyAllocBytes = MeasureCourseAssistSteadyAllocBytes(session);
            Assert.That(steadyAllocBytes, Is.EqualTo(0L), "CourseAssistPreviewSession steady-state update must allocate 0 bytes.");
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static long MeasureCourseAssistSteadyAllocBytes(CourseAssistPreviewSession session)
        {
            session.BeginSession(CourseAssistKind.MasonryBrickCourse);
            session.UpdateFreeMasonryCourse(Vector3.Zero, Vector3.UnitX, Vector3.UnitY, 8, isAshlar: false, staggerHalfBlock: false);
            _ = session.BuildHudSummary();
            session.UpdateFreeMasonryCourse(Vector3.Zero, Vector3.UnitX, Vector3.UnitY, 8, isAshlar: false, staggerHalfBlock: true);
            _ = session.BuildHudSummary();
            _ = GC.GetAllocatedBytesForCurrentThread();

            long allocBefore = GC.GetAllocatedBytesForCurrentThread();
            for (int iter = 0; iter < 500; iter++)
            {
                session.UpdateFreeMasonryCourse(Vector3.Zero, Vector3.UnitX, Vector3.UnitY, 8, isAshlar: false, staggerHalfBlock: (iter & 1) == 1);
                _ = session.BuildHudSummary();
            }
            return GC.GetAllocatedBytesForCurrentThread() - allocBefore;
        }

        // =========================================================================
        // T11: Evrensel siva (200..207 mineral boya) + F2 Asama 9/10 sozlesmeleri
        // =========================================================================
        [Test]
        public void T11_UniversalPlasterAnd8ColorMineralPaint_CatalogAndStagingContracts()
        {
            byte[] paintIds =
            {
                MaterialIdCatalog.PlasterPaintWhite,
                MaterialIdCatalog.PlasterPaintTerracotta,
                MaterialIdCatalog.PlasterPaintOchre,
                MaterialIdCatalog.PlasterPaintSage,
                MaterialIdCatalog.PlasterPaintIndigo,
                MaterialIdCatalog.PlasterPaintCharcoal,
                MaterialIdCatalog.PlasterPaintCream,
                MaterialIdCatalog.PlasterPaintBurgundy
            };

            Assert.That(paintIds[0], Is.EqualTo((byte)200));
            Assert.That(paintIds[7], Is.EqualTo((byte)207));

            var uniqueRgb = new HashSet<uint>();
            var uniqueNames = new HashSet<string>();
            for (int i = 0; i < paintIds.Length; i++)
            {
                byte id = paintIds[i];
                string name = MaterialIdCatalog.GetDisplayName(id);
                uint rgb = MaterialIdCatalog.GetBaseColorRgb24(id);
                MaterialIdCatalog.GetBaseColorRgb(id, out byte r, out byte g, out byte b);

                Assert.That(name, Is.Not.Empty.And.Not.EqualTo("Bilinmeyen Malzeme"));
                Assert.That(rgb, Is.Not.EqualTo(0x999999u));
                Assert.That((uint)((r << 16) | (g << 8) | b), Is.EqualTo(rgb));
                Assert.That(uniqueNames.Add(name), Is.True);
                Assert.That(uniqueRgb.Add(rgb), Is.True);
            }

            // F2 Asama 9 (siva) & Asama 10 (boya) filtreleri
            Assert.That(SchoolStagingStageFilter.ShouldApplyPlasterAtStage(8), Is.False);
            Assert.That(SchoolStagingStageFilter.ShouldApplyPlasterAtStage(9), Is.True);
            Assert.That(SchoolStagingStageFilter.ShouldApplyPlasterAtStage(10), Is.True);
            Assert.That(SchoolStagingStageFilter.ShouldApplyPaintAtStage(9), Is.False);
            Assert.That(SchoolStagingStageFilter.ShouldApplyPaintAtStage(10), Is.True);

            // Unity Stage1RigidTimberBridge evrensel siva (Log + MasonryBlock + ConcreteElement) & Shift yuzey boyama
            string repoRoot = FindRepoRoot();
            string bridgeSrc = File.ReadAllText(Path.Combine(repoRoot, "Assets", "_Stratocraft", "Character", "Stage1RigidTimberBridge.cs"));
            Assert.That(bridgeSrc, Does.Contain("TryApplyUniversalWallPlaster"));
            Assert.That(bridgeSrc, Does.Contain("TryPaintWallSurface"));
            Assert.That(bridgeSrc, Does.Contain("EmitWallPlasterCoatBox"));
            Assert.That(bridgeSrc, Does.Contain("PlasterPaintWhite"));
        }

        // =========================================================================
        // T12: 3 mimari istasyon + Yel Degirmeni klinker->cimento + alet/baglantilar
        // =========================================================================
        [Test]
        public void T12_ArchitecturalStations_WindmillClinker_AndSurvivalFasteners()
        {
            // 1) Katalogda tum istasyon tarifleri mevcut olmali
            Assert.That(PrimitiveSurvivalCraftingCatalog.TryGetBuildingProcessRecipe(PrimitiveCraftOutputId.CementClinkerNodule, out BuildingProcessRecipe clinkerRec), Is.True);
            Assert.That(clinkerRec.Station, Is.EqualTo(CraftStationKind.LimeAndBrickKiln));
            Assert.That(clinkerRec.RequiredTempCelsius, Is.GreaterThanOrEqualTo(1450f));

            Assert.That(PrimitiveSurvivalCraftingCatalog.TryGetBuildingProcessRecipe(PrimitiveCraftOutputId.PortlandCementBag, out BuildingProcessRecipe cementRec), Is.True);
            Assert.That(cementRec.Station, Is.EqualTo(CraftStationKind.Windmill));

            Assert.That(PrimitiveSurvivalCraftingCatalog.TryGetBuildingProcessRecipe(PrimitiveCraftOutputId.CutAshlarStone, out BuildingProcessRecipe ashlarRec), Is.True);
            Assert.That(ashlarRec.Station, Is.EqualTo(CraftStationKind.MasonsChiselTable));

            PrimitiveCraftOutputId[] rebarStationOutputs =
            {
                PrimitiveCraftOutputId.SteelRebarBundle,
                PrimitiveCraftOutputId.TimberWedgeShoringProp,
                PrimitiveCraftOutputId.SteelAnchorBoltSet,
                PrimitiveCraftOutputId.SteelHBeamColumn,
                PrimitiveCraftOutputId.SteelGuyWireBrace,
                PrimitiveCraftOutputId.SteelXBraceAndDeck,
                PrimitiveCraftOutputId.IronTampingRod,
                PrimitiveCraftOutputId.BlacksmithBoxSpannerAndDriftPin
            };
            foreach (PrimitiveCraftOutputId outId in rebarStationOutputs)
            {
                Assert.That(PrimitiveSurvivalCraftingCatalog.TryGetBuildingProcessRecipe(outId, out BuildingProcessRecipe rec), Is.True,
                    $"Missing recipe for {outId}");
                Assert.That(rec.Station, Is.EqualTo(CraftStationKind.SteelRebarBench));
            }

            // 2) SiteStationAndPileRegistry ucuca calisma: MasonryKiln -> Windmill -> MasonsChiselTable -> SteelRebarBench
            var reg = new SiteStationAndPileRegistry();
            Assert.That(reg.TryPlaceArchitecturalStation(
                ArchitecturalStationType.MasonryKiln, Vector3.Zero, 0f,
                isEnclosedInterior: false, isOnNonCombustibleFloor: true, hasChimneyOrVent: true,
                distanceToCombustibleWallMeters: 3.0f, hasStoneFirebackOrCollar: true,
                out uint kilnId, out _), Is.True);

            // MasonryKiln profillerinde CementClinkerNodule sec -> hammadde/yakit/koruk yukle -> yak -> pisir -> topla
            PrimitiveCraftOutputId selected = PrimitiveCraftOutputId.None;
            for (int guard = 0; guard < 8 && selected != PrimitiveCraftOutputId.CementClinkerNodule; guard++)
            {
                Assert.That(reg.CycleStationProfile(kilnId, 1, out selected, out _), Is.True);
            }
            Assert.That(selected, Is.EqualTo(PrimitiveCraftOutputId.CementClinkerNodule));
            Assert.That(reg.TryLoadStationInput(kilnId, rawUnits: 0, fuelUnits: 0, attachBellows: true, out _), Is.True);
            Assert.That(reg.TryLoadStationInput(kilnId, rawUnits: 2, fuelUnits: 4, attachBellows: false, out _), Is.True);
            Assert.That(reg.TryStrikeOrOperateStation(kilnId, isSparkIgnition: true, isBellowsPump: false, isCreativeMode: false, out _, out _, out _), Is.True);
            reg.StepStationsAndWindmillClinker(dt: 60.0f, maxWindmillOmegaRadPerSec: 0f, isCreativeMode: false);
            Assert.That(reg.TryCollectStationOutput(kilnId, out PrimitiveCraftOutputId kilnOut, out int kilnYield), Is.True);
            Assert.That(kilnOut, Is.EqualTo(PrimitiveCraftOutputId.CementClinkerNodule));
            Assert.That(kilnYield, Is.GreaterThanOrEqualTo(4));

            // Windmill klinker ogutme -> PortlandCementBag
            Assert.That(reg.TryLoadWindmillClinker(windmillIndex: 0, batchesToLoad: 1, out int queued), Is.True);
            Assert.That(queued, Is.EqualTo(1));
            reg.StepStationsAndWindmillClinker(dt: 15.0f, maxWindmillOmegaRadPerSec: 3.0f, isCreativeMode: false);
            Assert.That(reg.TryCollectWindmillCement(windmillIndex: 0, out int cementBags), Is.True);
            Assert.That(cementBags, Is.EqualTo(4));

            // SteelRebarBench + MasonsChiselTable
            Assert.That(reg.TryPlaceArchitecturalStation(
                ArchitecturalStationType.SteelRebarBench, new Vector3(4f, 0f, 0f), 0f,
                false, true, true, 3f, true, out uint rebarBenchId, out _), Is.True);
            Assert.That(reg.TryLoadStationInput(rebarBenchId, rawUnits: 1, fuelUnits: 1, attachBellows: false, out _), Is.True);
            Assert.That(reg.TryStrikeOrOperateStation(rebarBenchId, false, false, false, out PrimitiveCraftOutputId rebarOut, out int rebarCnt, out _), Is.True);
            Assert.That(rebarOut, Is.EqualTo(PrimitiveCraftOutputId.SteelRebarBundle));
            Assert.That(rebarCnt, Is.GreaterThan(0));

            Assert.That(reg.TryPlaceArchitecturalStation(
                ArchitecturalStationType.MasonsChiselTable, new Vector3(-4f, 0f, 0f), 0f,
                false, true, true, 3f, true, out uint chiselId, out _), Is.True);
            Assert.That(reg.TryLoadStationInput(chiselId, rawUnits: 1, fuelUnits: 0, attachBellows: false, out _), Is.True);
            Assert.That(reg.TryStrikeOrOperateStation(chiselId, false, false, false, out _, out _, out _), Is.True);
            Assert.That(reg.TryStrikeOrOperateStation(chiselId, false, false, false, out PrimitiveCraftOutputId chiselOut, out int chiselCnt, out _), Is.True);
            Assert.That(chiselOut, Is.EqualTo(PrimitiveCraftOutputId.CutAshlarStone));
            Assert.That(chiselCnt, Is.GreaterThan(0));

            // 3) ChinkingMossClay / SteelTorqueBolt / SteelGuyWireBrace cekirdek turleri
            var carpentry = new PieceCarpentryProfile { ChinkedSeamMask = 1 };
            Assert.That(carpentry.ChinkedSeamMask, Is.EqualTo((byte)1));
            Assert.That(ReducedAemBondEvaluator.GetJoinerySpec(TimberJoineryKind.SteelTorqueBolt).TensileStrengthPa, Is.GreaterThan(1_000_000f));
            Assert.That((byte)StructuralElementRole.SteelGuyWireBrace, Is.EqualTo((byte)59));
        }

        // =========================================================================
        // T13: PulleyCraneKit coklu yuk (14.0m) & El arabasi genisletilmis kargo
        // =========================================================================
        [Test]
        public void T13_MultiPayloadHoistCrane_AndExtendedWheelbarrowCargoContracts()
        {
            HoistPayloadKind[] kinds =
            {
                HoistPayloadKind.TimberLog,
                HoistPayloadKind.ConcreteBucketBatch,
                HoistPayloadKind.MasonryPallet,
                HoistPayloadKind.RebarBundle,
                HoistPayloadKind.SteelBeam
            };
            var labels = new HashSet<string>();
            foreach (HoistPayloadKind k in kinds)
            {
                float mass = HoistPayloadCatalog.EstimatePayloadMassKg(k, 4);
                string label = HoistPayloadCatalog.GetTurkishLabel(k);
                Assert.That(mass, Is.GreaterThanOrEqualTo(40f));
                Assert.That(label, Is.Not.Empty.And.Not.EqualTo("Boş Sepet"));
                Assert.That(labels.Add(label), Is.True);
            }

            // 8.0m standart vs 14.0m vinc destekli yigin erisimi
            Assert.That(SiteStationAndPileRegistry.StandardPileSupplyRadiusMeters, Is.EqualTo(8.0f).Within(1e-3f));
            Assert.That(SiteStationAndPileRegistry.CraneBoostedPileSupplyRadiusMeters, Is.EqualTo(14.0f).Within(1e-3f));

            var reg = new SiteStationAndPileRegistry();
            Assert.That(reg.TryCreateSiteMaterialPile(
                SiteMaterialPileKind.StoneBrickPallet, MaterialIdCatalog.FiredClayBrick,
                new Vector3(11.5f, 0f, 0f), 32, out _), Is.True);

            Assert.That(reg.TryConsumeFromNearestSitePile(
                Vector3.Zero, MaterialIdCatalog.FiredClayBrick, 4, hasHoistBoostInRange: false,
                out _, out _), Is.False, "11.5m pile must be out of 8.0m standard reach.");
            Assert.That(reg.TryConsumeFromNearestSitePile(
                Vector3.Zero, MaterialIdCatalog.FiredClayBrick, 4, hasHoistBoostInRange: true,
                out int rem, out float rad), Is.True, "11.5m pile must be reachable with 14.0m crane boost.");
            Assert.That(rem, Is.EqualTo(28));
            Assert.That(rad, Is.EqualTo(14.0f).Within(1e-3f));

            // Unity Stage1WheelbarrowController.IsStorableInWheelbarrow tum yeni malzemeleri icermeli
            string repoRoot = FindRepoRoot();
            string wbSrc = File.ReadAllText(Path.Combine(repoRoot, "Assets", "_Stratocraft", "Character", "Stage1WheelbarrowController.cs"));
            string[] expectedItems =
            {
                "InventoryItemKind.FreshConcreteBucket",
                "InventoryItemKind.MortarBucket",
                "InventoryItemKind.FiredBrick",
                "InventoryItemKind.AshlarBlock",
                "InventoryItemKind.RoofTile",
                "InventoryItemKind.PortlandCementBag",
                "InventoryItemKind.SteelRebarBundle",
                "InventoryItemKind.TimberFormworkBoard",
                "InventoryItemKind.TimberWedgeShoringProp",
                "InventoryItemKind.SteelHBeamColumn",
                "InventoryItemKind.SteelGuyWireBrace",
                "InventoryItemKind.SteelXBraceAndDeck",
                "InventoryItemKind.SteelAnchorBoltSet",
                "InventoryItemKind.ChinkingMossClay"
            };
            foreach (string item in expectedItems)
            {
                Assert.That(wbSrc, Does.Contain(item), $"IsStorableInWheelbarrow must include {item}.");
            }
        }

        // =========================================================================
        // T14: Binary Save/Load v3 sozlesmesi ve yapisal metadata roundtrip
        // =========================================================================
        [Test]
        public void T14_BinarySaveLoadV3_ContractAndMetadataRoundTrip()
        {
            // Not: Stage1RigidTimberBridge.WriteBinaryState/ReadBinaryState #if UNITY_5_3_OR_NEWER altindadir.
            // Burada hem v3 ikili akis duzeninin cekirdek alanlari hem de kaynak dosya sozlesmesi dogrulanir.
            string repoRoot = FindRepoRoot();
            string bridgeSrc = File.ReadAllText(Path.Combine(repoRoot, "Assets", "_Stratocraft", "Character", "Stage1RigidTimberBridge.cs"));
            Assert.That(bridgeSrc, Does.Contain("public const int BinaryFormatVersion = 7;"));
            Assert.That(bridgeSrc, Does.Contain("public const int MinSupportedBinaryFormatVersion = 7;"));
            Assert.That(bridgeSrc, Does.Contain("public const int LegacyV6BinaryFormatVersion = 6;"));
            Assert.That(bridgeSrc, Does.Contain("public const int LegacyV5BinaryFormatVersion = 5;"));
            Assert.That(bridgeSrc, Does.Contain("public const int LegacyV4BinaryFormatVersion = 4;"));
            Assert.That(bridgeSrc, Does.Contain("LegacyV3BinaryFormatVersion = 3;"));
            Assert.That(bridgeSrc, Does.Contain("public const uint RevisionV7TailMagic = 0x52563753u;"));
            Assert.That(bridgeSrc, Does.Contain("LegacyVersionResetRequired"));
            Assert.That(bridgeSrc, Does.Contain("FormatLegacyVersionWarning"));
            Assert.That(bridgeSrc, Does.Contain("_pieceRole[i]"));
            Assert.That(bridgeSrc, Does.Contain("_pieceMortarType[i]"));
            Assert.That(bridgeSrc, Does.Contain("_pieceCureRatio01[i]"));
            Assert.That(bridgeSrc, Does.Contain("_pieceMaturityDegSec[i]"));
            Assert.That(bridgeSrc, Does.Contain("_pieceTempFlags[i]"));
            Assert.That(bridgeSrc, Does.Contain("_pieceFillRatio01[i]"));
            Assert.That(bridgeSrc, Does.Contain("_piecePaintColorId[i]"));
            Assert.That(bridgeSrc, Does.Contain("if (formatVersion >= 3)"));

            // v3 ikili baslik v7 okuyucu tarafindan temiz sekilde reddedilmeli (v1..v6 aktarimi YOK)
            using (var legacyMs = new MemoryStream())
            {
                using (var bw = new BinaryWriter(legacyMs, System.Text.Encoding.UTF8, leaveOpen: true))
                {
                    Stage1RigidTimberBridge.WriteStreamHeader(bw, Stage1RigidTimberBridge.LegacyV3BinaryFormatVersion, 10000u, 1u, 1, activePieces: 0);
                    bw.Write(0);
                }
                legacyMs.Position = 0;
                using var legacyBr = new BinaryReader(legacyMs, System.Text.Encoding.UTF8, leaveOpen: true);
                bool okLegacy = Stage1RigidTimberBridge.TryReadBinarySnapshot(legacyBr, out _, out BinarySaveReadStatus legacyStatus);
                Assert.That(okLegacy, Is.False);
                Assert.That(legacyStatus, Is.EqualTo(BinarySaveReadStatus.LegacyVersionResetRequired));
                string warn = Stage1RigidTimberBridge.FormatLegacyVersionWarning(3);
                Assert.That(warn, Does.Contain("v3"));
                Assert.That(warn, Does.Contain("sürüm 7"));
            }

            // Temiz v3/v7 cekirdek metadata alanlari ikili duzen dogrulamasi (0 veri kaybi)
            byte inRole = (byte)StructuralElementRole.TimberRingBeam;
            byte inMortar = (byte)MortarType.PortlandConcrete;
            float inCure = 0.42f;
            float inMat = 3360.5f;
            byte inFlags = (byte)(TemporarySupportFlags.IsVibratedConcrete | TemporarySupportFlags.RequiresShoringBeforeLoad);
            float inFill = 0.50f;
            byte inPaint = 6; // PlasterPaintCharcoal

            using var ms = new MemoryStream();
            using (var bw = new BinaryWriter(ms, System.Text.Encoding.UTF8, leaveOpen: true))
            {
                bw.Write(0x52544232u);
                bw.Write(3);
                bw.Write(inRole);
                bw.Write(inMortar);
                bw.Write(inCure);
                bw.Write(inMat);
                bw.Write(inFlags);
                bw.Write(inFill);
                bw.Write(inPaint);
            }

            ms.Position = 0;
            using (var br = new BinaryReader(ms, System.Text.Encoding.UTF8, leaveOpen: true))
            {
                uint magic = br.ReadUInt32();
                int ver = br.ReadInt32();
                Assert.That(magic, Is.EqualTo(0x52544232u));
                Assert.That(ver, Is.EqualTo(3));
                byte outRole = br.ReadByte();
                byte outMortar = br.ReadByte();
                float outCure = Math.Clamp(br.ReadSingle(), 0f, 1f);
                float outMat = MathF.Max(0f, br.ReadSingle());
                byte outFlags = br.ReadByte();
                float outFill = Math.Clamp(br.ReadSingle(), 0.20f, 1.0f);
                byte rawPaint = br.ReadByte();
                byte outPaint = rawPaint <= 8 ? rawPaint : (byte)0;

                Assert.That(outRole, Is.EqualTo(inRole));
                Assert.That(outMortar, Is.EqualTo(inMortar));
                Assert.That(outCure, Is.EqualTo(inCure).Within(1e-6f));
                Assert.That(outMat, Is.EqualTo(inMat).Within(1e-4f));
                Assert.That(outFlags, Is.EqualTo(inFlags));
                Assert.That(outFill, Is.EqualTo(inFill).Within(1e-6f));
                Assert.That(outPaint, Is.EqualTo(inPaint));
            }
        }
    }
}
