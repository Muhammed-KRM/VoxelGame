#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Numerics;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using NUnit.Framework;
using Stratocraft.Character;
using Stratocraft.Core.Constants;
using Stratocraft.Core.Persistence;
using Stratocraft.Core.Structures;
using Stratocraft.Inventory.Systems;
using Stratocraft.Physics.RigidTimber;
using Stratocraft.Physics.Systems;
using Stratocraft.WorldGen.Generators;

namespace Stratocraft.StandaloneCoreTests
{
    [TestFixture]
    public sealed class ConstructionIntegrationAndEndToEndTests
    {
        private static string ResolveRepoRoot()
        {
            string? dir = TestContext.CurrentContext.TestDirectory;
            while (!string.IsNullOrEmpty(dir))
            {
                if (Directory.Exists(Path.Combine(dir, "Assets")) &&
                    Directory.Exists(Path.Combine(dir, "Tests")))
                {
                    return dir;
                }
                dir = Directory.GetParent(dir)?.FullName;
            }
            throw new DirectoryNotFoundException("Repository root could not be resolved from TestDirectory.");
        }

        [Test]
        public void T03_EndToEnd_SettlementPlot_RigidTimberAssembly_WorldSurfaceSupport_AndSitePileSupply()
        {
            StratocraftFloatingIslandWorldGen.ActiveWorldSeed = 1453;
            StratocraftFloatingIslandWorldGen.InfiniteProceduralWorldMode = true;
            SettlementLayoutSystem.ClearThreadCacheForTests();

            bool found = false;
            UnifiedSettlementSiteSpec chosenSite = default;
            Span<UnifiedSettlementSiteSpec> sites = stackalloc UnifiedSettlementSiteSpec[SettlementLayoutSystem.MaxSitesPerChunk];
            for (int cz = -24; cz <= 24 && !found; cz++)
            {
                for (int cx = -24; cx <= 24 && !found; cx++)
                {
                    int n = SettlementLayoutSystem.PopulateUnifiedChunkSites(cx, cz, sites);
                    if (n > 0)
                    {
                        chosenSite = sites[0];
                        found = true;
                    }
                }
            }
            Assert.That(found, Is.True, "At least one unified settlement plot must exist within [-24..24].");

            // Tekil Fizik ve Santiye İstasyonu Zinciri: SiteMaterialPile -> RigidStructurePiece -> TimberStaticEquilibriumSolver -> UniversalWorldSurfaceResolver
            var stationRegistry = new SiteStationAndPileRegistry();
            Vector3 buildOrigin = new Vector3(chosenSite.WorldCenterX, chosenSite.WorldBaseY, chosenSite.WorldCenterZ);
            Assert.That(stationRegistry.TryCreateSiteMaterialPile(
                SiteMaterialPileKind.TimberStack, MaterialIdCatalog.WoodPlank, buildOrigin + new Vector3(4.0f, 0f, 0f), initialCount: 16, out _), Is.True);

            Assert.That(stationRegistry.TryConsumeFromNearestSitePile(
                buildOrigin, MaterialIdCatalog.WoodPlank, requiredCount: 4, hasHoistBoostInRange: false, out int remAfterBuild, out _), Is.True);
            Assert.That(remAfterBuild, Is.EqualTo(12));

            Quaternion horizX = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI * 0.5f);
            RigidStructurePiece postA = RigidStructurePiece.Create(1u, RigidTimberPieceKind.Post, TimberWoodSpecies.Oak, 2.4f, 0.32f, buildOrigin + new Vector3(-1.0f, 1.2f, 0f), Quaternion.Identity);
            postA.Flags |= 2;
            RigidStructurePiece postB = RigidStructurePiece.Create(2u, RigidTimberPieceKind.Post, TimberWoodSpecies.Oak, 2.4f, 0.32f, buildOrigin + new Vector3(1.0f, 1.2f, 0f), Quaternion.Identity);
            postB.Flags |= 2;
            RigidStructurePiece beam = RigidStructurePiece.Create(3u, RigidTimberPieceKind.Beam, TimberWoodSpecies.Oak, 2.4f, 0.28f, buildOrigin + new Vector3(0f, 2.45f, 0f), horizX);
            RigidStructurePiece plank = RigidStructurePiece.Create(4u, RigidTimberPieceKind.Plank, TimberWoodSpecies.Oak, 2.20f, 0.24f, buildOrigin + new Vector3(0f, 2.6125f, 0f), Quaternion.Identity);
            plank.HalfExtents = new Vector3(0.12f, 0.0225f, 1.10f);

            RigidStructurePiece[] pieces = { postA, postB, beam, plank };
            CornerBond4Interface[] bonds =
            {
                ReducedAemBondEvaluator.CreateInterface(1u, in postA, in beam, buildOrigin + new Vector3(-1.0f, 2.4f, 0f), Vector3.UnitY, 0.14f, 0.14f, TimberJoineryKind.SideMortisePegged),
                ReducedAemBondEvaluator.CreateInterface(2u, in postB, in beam, buildOrigin + new Vector3(1.0f, 2.4f, 0f), Vector3.UnitY, 0.14f, 0.14f, TimberJoineryKind.SideMortisePegged),
                ReducedAemBondEvaluator.CreateInterface(3u, in beam, in plank, buildOrigin + new Vector3(0f, 2.59f, 0f), Vector3.UnitY, 0.12f, 0.12f, TimberJoineryKind.IronNailed)
            };

            var eqSolver = new TimberStaticEquilibriumSolver();
            Assert.That(eqSolver.EvaluateDirtyIsland(0, pieces, Span<SoilEmbedProfile>.Empty, bonds, Vector3.Zero, 1), Is.EqualTo(0));

            var surfaceResolver = new UniversalWorldSurfaceResolver();
            surfaceResolver.BindWorldSources(pieces, pieces.Length, null, null, 0, null, null);
            Assert.That(surfaceResolver.TrySampleHighestSupportBelow(buildOrigin + new Vector3(0f, 3.2f, 0f), buildOrigin.Y + 3.2f, 0.01f, out WorldSurfaceHit hit), Is.True);
            Assert.That(hit.SurfaceY, Is.EqualTo(pieces[3].Position.Y + pieces[3].HalfExtents.Y).Within(0.02f));
            Assert.That(hit.SupportPieceIdx, Is.EqualTo(3));
        }

        [Test]
        public void T13_DalgaCHooks_SiegeBreachAndDecisionA3_RemainIntactWithoutLegacyGraphSolver()
        {
            var collapseBridge = new Stage1StructuralCollapseBridge();
            int clanBreachEvents = 0;
            collapseBridge.OnClanBoundaryBreach = (in ClanBoundaryBreachNotification _) => clanBreachEvents++;

            var baseWall = StructuralNode64.Create(
                101u, 8f, 40f, 8f,
                ArchitecturalSchool.StoneMasonry,
                StructuralElementRole.AshlarMasonryWall,
                MaterialIdCatalog.Basalt,
                AnchorType.CompactedGravelOrTrench,
                MortarType.Horasan,
                ownerClanOrPlayerId: 5u,
                instantCure: true);
            var crystalShelter = StructuralNode64.Create(
                103u, 20f, 40f, 20f,
                ArchitecturalSchool.RawNaturalCrystal,
                StructuralElementRole.RawCrystalMassSegment,
                MaterialIdCatalog.Stone,
                AnchorType.FirmDrySoilOrClay,
                MortarType.None,
                instantCure: true);

            // Karar A3 Dalga C kancasi
            Assert.That(MatterCrystalDecisionA3Policy.CanCrystalVacuumNode(in baseWall, crystalTier: 5, out _, out string err), Is.False);
            Assert.That(err, Is.Not.Empty);
            Assert.That(MatterCrystalDecisionA3Policy.CanCrystalVacuumNode(in crystalShelter, crystalTier: 5, out _, out _), Is.True);

            // Kusatma gedigi Dalga C kancasi (Stage1StructuralCollapseBridge.ApplySiegeBreachImpact)
            StructuralNode64[] nodes = { baseWall };
            var debris = new StructuralNodeDebrisEvent[4];
            var breaches = new ClanBoundaryBreachNotification[4];
            var req = new SiegeImpactRequest
            {
                ImpactWorldX = 8f,
                ImpactWorldY = 40f,
                ImpactWorldZ = 8f,
                DirectionX = 0f,
                DirectionY = 0f,
                DirectionZ = 1f,
                ProjectileMassKg = 280f,
                ProjectileSpeedMps = 180f,
                BlastRadiusMeters = 3.0f,
                AttackerClanOrPlayerId = 99u,
                IsSiegeBreachWindowActive = true
            };
            SiegeBreachImpactResult siegeRes = collapseBridge.ApplySiegeBreachImpact(
                nodes, in req, debris, out int debrisCount, breaches, out int breachCount);

            Assert.That(siegeRes.DamagedNodeCount, Is.EqualTo(1));
            Assert.That(debrisCount, Is.GreaterThanOrEqualTo(1));
            Assert.That(breachCount, Is.GreaterThanOrEqualTo(1));
            Assert.That(clanBreachEvents, Is.GreaterThanOrEqualTo(1));
        }

        [Test]
        public async Task T22_A2_RegionFileStore_PersistsStructureGraphSection_AndOfflineMortarCuringCatchesUp()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "stratocraft_int_t22_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            try
            {
                var masonryWall = StructuralNode64.Create(
                    501u, 6.0f, 36.0f, 6.0f,
                    ArchitecturalSchool.StoneMasonry,
                    StructuralElementRole.AshlarMasonryWall,
                    MaterialIdCatalog.Basalt,
                    AnchorType.CompactedGravelOrTrench,
                    MortarType.Lime,
                    instantCure: false);
                var door = StructuralNode64.Create(
                    502u, 8.0f, 36.0f, 6.0f,
                    ArchitecturalSchool.TimberFrame,
                    StructuralElementRole.DoorFrameOpening,
                    MaterialIdCatalog.OakWood,
                    AnchorType.FirmDrySoilOrClay,
                    MortarType.None,
                    instantCure: true);
                door.IsDoorOrWindowOpen = true;
                door.IsLocked = true;

                var section = new StructureGraphSection(
                    new[]
                    {
                        SerializedStructuralNode24.PackFrom(in masonryWall),
                        SerializedStructuralNode24.PackFrom(in door)
                    },
                    mortarCureTick: 100UL);

                var store = new RegionFileStore(tempDir, worldSeedForDelta: 4242);
                var snap = new ChunkSerializationSnapshot(
                    chunkX: 0,
                    chunkZ: 0,
                    voxelCells: new uint[65536],
                    fluidCells: new ushort[65536],
                    lastVisitedGameDay: 1,
                    isInsideClan: false,
                    hasActiveStructures: true,
                    lastSimulatedGameSeconds: 100.0,
                    dirtyFlags: ChunkDirtyFlags.Terrain | ChunkDirtyFlags.Structures,
                    structureGraph: section);
                await store.SaveDirtyChunksBatchAsync(new[] { snap });

                ChunkSerializationSnapshot? loaded = await store.TryLoadChunkAsync(0, 0);
                Assert.That(loaded, Is.Not.Null);
                Assert.That((loaded!.DirtyFlags & ChunkDirtyFlags.Structures) != 0, Is.True);
                Assert.That(loaded.StructureGraph, Is.Not.Null);
                Assert.That(loaded.StructureGraph!.Nodes.Length, Is.EqualTo(2));

                loaded.StructureGraph.Nodes[0].UnpackTo(out StructuralNode64 rWall);
                rWall.CureRatio01 = TimberStaticEquilibriumSolver.StepMortarCuring(
                    rWall.Mortar, rWall.CureRatio01, deltaTimeSeconds: 240.0f);
                Assert.That(rWall.CureRatio01, Is.GreaterThanOrEqualTo(MortarConstants.WetCureThreshold).Within(0.01f));

                loaded.StructureGraph.Nodes[1].UnpackTo(out StructuralNode64 rDoor);
                Assert.That(rDoor.IsDoorOrWindowOpen, Is.True);
                Assert.That(rDoor.IsLocked, Is.True);
            }
            finally
            {
                if (Directory.Exists(tempDir))
                {
                    Directory.Delete(tempDir, recursive: true);
                }
            }
        }

        [Test]
        public void T15_TimberCabinInteriorSystem_SheltersWarmChinkedRoom_AndDetectsUnventedSmokeHazard()
        {
            var thermal = new CabinInteriorThermalState
            {
                TotalWallLogs = 24,
                ChinkedWallLogs = 24,
                TotalOpenings = 2,
                ClosedDoorsOrShutters = 2,
                HasRoofOverhead = 1,
                HasLitFireplace = 1,
                HasRoofChimneyFlue = 0
            };
            TimberCabinInteriorSystem.EvaluateCabinThermalAndSmoke(ref thermal);

            Assert.That(thermal.IsEnclosedWarmRoom, Is.True);
            Assert.That(thermal.SmokeHazardWarning, Is.EqualTo((byte)1), "Lit hearth inside sealed cabin without chimney flue must raise smoke hazard.");

            thermal.HasRoofChimneyFlue = 1;
            TimberCabinInteriorSystem.EvaluateCabinThermalAndSmoke(ref thermal);
            Assert.That(thermal.SmokeHazardWarning, Is.EqualTo((byte)0));
            Assert.That(thermal.IndoorTempDeltaC, Is.GreaterThanOrEqualTo(20.0f));
        }

        [Test]
        public void T23_TexturesVramBudgetUnder16Mb_All47ModularGlbsUvFreeColor0ZeroTextures_AndZeroGcSteadyStateLoop()
        {
            string repoRoot = ResolveRepoRoot();
            string texDir = Path.Combine(repoRoot, "Assets", "Art", "Generated", "Textures");
            Assert.That(Directory.Exists(texDir), Is.True);

            long totalTexBytes = 0;
            foreach (string file in Directory.EnumerateFiles(texDir, "*", SearchOption.AllDirectories))
            {
                totalTexBytes += new FileInfo(file).Length;
            }
            double totalTexMb = totalTexBytes / (1024.0 * 1024.0);
            Assert.That(totalTexMb, Is.LessThan(16.0),
                $"T23: Textures VRAM budget exceeded: {totalTexMb:0.00} MB >= 16.0 MB.");

            string modularDir = Path.Combine(repoRoot, "Assets", "Art", "Generated", "Structures_Modular");
            Assert.That(Directory.Exists(modularDir), Is.True);
            string[] glbFiles = Directory.GetFiles(modularDir, "*.glb", SearchOption.TopDirectoryOnly);
            Assert.That(glbFiles.Length, Is.GreaterThanOrEqualTo(47),
                $"T23: Expected at least 47 UV-free COLOR_0 modular GLBs, found {glbFiles.Length}.");

            foreach (string glbPath in glbFiles)
            {
                using var fs = File.OpenRead(glbPath);
                using var br = new BinaryReader(fs);
                uint magic = br.ReadUInt32();
                uint version = br.ReadUInt32();
                uint length = br.ReadUInt32();
                Assert.That(magic, Is.EqualTo(0x46546C67u), $"{Path.GetFileName(glbPath)} invalid glTF magic.");
                Assert.That(version, Is.EqualTo(2u));
                Assert.That(length, Is.LessThanOrEqualTo(fs.Length));

                uint jsonChunkLen = br.ReadUInt32();
                uint jsonChunkType = br.ReadUInt32();
                Assert.That(jsonChunkType, Is.EqualTo(0x4E4F534Au));
                byte[] jsonBytes = br.ReadBytes((int)jsonChunkLen);
                string json = Encoding.UTF8.GetString(jsonBytes).TrimEnd('\0', ' ');

                using JsonDocument doc = JsonDocument.Parse(json);
                JsonElement root = doc.RootElement;
                Assert.That(root.TryGetProperty("textures", out _), Is.False,
                    $"{Path.GetFileName(glbPath)} must have 0 embedded textures.");
                Assert.That(root.TryGetProperty("images", out _), Is.False,
                    $"{Path.GetFileName(glbPath)} must have 0 embedded images.");

                bool hasColor0 = false;
                bool hasTexCoord0 = false;
                foreach (JsonElement meshEl in root.GetProperty("meshes").EnumerateArray())
                {
                    foreach (JsonElement prim in meshEl.GetProperty("primitives").EnumerateArray())
                    {
                        JsonElement attrs = prim.GetProperty("attributes");
                        if (attrs.TryGetProperty("COLOR_0", out _)) hasColor0 = true;
                        if (attrs.TryGetProperty("TEXCOORD_0", out _)) hasTexCoord0 = true;
                    }
                }
                Assert.That(hasColor0, Is.True, $"{Path.GetFileName(glbPath)} missing COLOR_0.");
                Assert.That(hasTexCoord0, Is.False, $"{Path.GetFileName(glbPath)} must not contain TEXCOORD_0.");
            }

            // Steady-state 0 B/kare GC Alloc dogrulamasi (120 kare — tekil fizik otoritesi)
            RigidStructurePiece groundedPost = RigidStructurePiece.Create(
                1u, RigidTimberPieceKind.Post, TimberWoodSpecies.Oak, 2.6f, 0.32f, new Vector3(12f, 41.3f, 12f), Quaternion.Identity);
            groundedPost.Flags |= 2;
            RigidStructurePiece floorPlank = RigidStructurePiece.Create(
                2u, RigidTimberPieceKind.Plank, TimberWoodSpecies.Oak, 2.20f, 0.24f, new Vector3(12f, 42.62f, 12f), Quaternion.Identity);
            floorPlank.HalfExtents = new Vector3(0.12f, 0.0225f, 1.10f);

            RigidStructurePiece[] pieces = { groundedPost, floorPlank };
            CornerBond4Interface[] bonds =
            {
                ReducedAemBondEvaluator.CreateInterface(
                    1u, in groundedPost, in floorPlank, new Vector3(12f, 42.60f, 12f), Vector3.UnitY, 0.12f, 0.12f, TimberJoineryKind.IronNailed)
            };

            var eqSolver = new TimberStaticEquilibriumSolver();
            var resolver = new UniversalWorldSurfaceResolver();
            resolver.BindWorldSources(pieces, pieces.Length, null, null, 0, null, null);

            for (int w = 0; w < 16; w++)
            {
                _ = eqSolver.EvaluateDirtyIsland(0, pieces, Span<SoilEmbedProfile>.Empty, bonds, Vector3.Zero, w);
                _ = resolver.TrySampleHighestSupportBelow(new Vector3(12f, 43.5f, 12f), 43.5f, 0.10f, out _);
            }

            long beforeBytes = GC.GetAllocatedBytesForCurrentThread();
            long t0 = Stopwatch.GetTimestamp();
            for (int f = 0; f < 120; f++)
            {
                _ = eqSolver.EvaluateDirtyIsland(0, pieces, Span<SoilEmbedProfile>.Empty, bonds, Vector3.Zero, 100 + f);
                _ = resolver.TrySampleHighestSupportBelow(new Vector3(12f, 43.5f, 12f), 43.5f, 0.10f, out _);
            }
            double totalMs = (double)(Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency;
            long afterBytes = GC.GetAllocatedBytesForCurrentThread();
            Assert.That(totalMs / 120.0, Is.LessThan(0.5));
            Assert.That(afterBytes - beforeBytes, Is.EqualTo(0L),
                $"T23: Unified TimberStaticEquilibriumSolver + UniversalWorldSurfaceResolver loop must produce 0 B/frame GC (actual={afterBytes - beforeBytes} B).");
        }
    }
}
