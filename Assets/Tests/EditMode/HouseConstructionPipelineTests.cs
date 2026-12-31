#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using NUnit.Framework;
using Stratocraft.Construction;
using Stratocraft.Contracts.Construction;
using Stratocraft.Core.Constants;
using Stratocraft.Core.Construction;
using Stratocraft.Voxel.Data;
using Stratocraft.WorldGen;

namespace Stratocraft.Tests.EditMode
{
    [TestFixture]
    public sealed class HouseConstructionPipelineTests
    {
        private readonly struct FlatProbe : ITerrainProbeSource
        {
            public readonly float GroundY;
            public FlatProbe(float groundY) => GroundY = groundY;
            public TerrainProbeResult Sample(Vector2 worldXZ) => new TerrainProbeResult { GroundY = GroundY };
        }

        private static Dictionary<(int cx, int cz), uint[]> CreateSolidTerrainChunks(int minChunk, int maxChunk, int topSolidY)
        {
            var chunks = new Dictionary<(int cx, int cz), uint[]>();
            uint dirt = VoxelBitUtility.PackStandard(MaterialIdCatalog.Dirt, VoxelBitUtility.FullDensity, 0, 0, default, 0);
            uint grass = VoxelBitUtility.PackStandard(MaterialIdCatalog.Grass, VoxelBitUtility.FullDensity, 0, 0, default, 0);

            for (int cx = minChunk; cx <= maxChunk; cx++)
            {
                for (int cz = minChunk; cz <= maxChunk; cz++)
                {
                    uint[] vox = new uint[16 * 16 * 64];
                    for (int lx = 0; lx < 16; lx++)
                    {
                        for (int lz = 0; lz < 16; lz++)
                        {
                            for (int y = 1; y < topSolidY; y++)
                            {
                                vox[(y << 8) | (lz << 4) | lx] = dirt;
                            }
                            vox[(topSolidY << 8) | (lz << 4) | lx] = grass;
                        }
                    }
                    chunks[(cx, cz)] = vox;
                }
            }
            return chunks;
        }

        private static List<PlanElementEmit> EmitTwoStoryReinforcedConcreteHouse(float baseGroundY)
        {
            var probe = new FlatProbe(baseGroundY);
            var graph = new ModularBuildingPlanGraph();
            Assert.That(graph.TrySetBuildingSchool(BuildingSchoolPlanKind.ReinforcedConcrete), Is.True);
            Assert.That(graph.TryAddRoomRectFullHeightToStory(1, new CellCoord(0, 0), new CellCoord(3, 3), in probe), Is.True);
            graph.AutoEnsureStairwellsForAllStories();

            var emitter = new ReinforcedConcretePlanEmitter { IsSteelFrameVariant = false };
            var roofSolver = new ModularRoofFramingSolver();
            var roofResult = new ModularRoofFramingResult();
            var elements = new List<PlanElementEmit>(512);
            emitter.EmitModular(
                graph, roofSolver, roofResult, elements,
                new List<PlanCoverageZoneSpec>(16),
                new List<PlanOpeningEmit>(16),
                new List<PlannerMacroVolume>(512),
                new List<StructuredPlanEmit>(512),
                new List<DagEdgePair>(1024));
            return elements;
        }

        [Test]
        public void InstantStagedVsIncrementalLiveBuild_ExcavatesIdentical160mPit_AndIdenticalPieces()
        {
            const float baseGroundY = 20.0f;
            List<PlanElementEmit> elements = EmitTwoStoryReinforcedConcreteHouse(baseGroundY);
            Assert.That(elements.Count, Is.GreaterThan(80));

            var worldStaged = CreateSolidTerrainChunks(-1, 2, topSolidY: 19);
            var worldLive = CreateSolidTerrainChunks(-1, 2, topSolidY: 19);
            var stagedTouched = new HashSet<(int, int)>();
            var liveTouched = new HashSet<(int, int)>();

            // Yol A: [F2] Aninda Spawn (Staged)
            FoundationExcavationResult stagedPit = HouseConstructionPipeline.ExcavateFoundationPit(
                worldStaged, BuildingSchoolPlanKind.ReinforcedConcrete, isSteelFrameVariant: false,
                elements, baseGroundY, onChunkTouched: (cx, cz) => stagedTouched.Add((cx, cz)));
            var stagedPieces = new List<PlannedSchoolPiece>(elements.Count);
            int stagedCount = HouseConstructionPipeline.BuildStagedPlacementPlan(
                BuildingSchoolPlanKind.ReinforcedConcrete, isSteelFrameVariant: false,
                stage: 10, elements, baseGroundY, stagedPieces);

            // Yol B: Adim Adim Canli Insa (Stage1LiveConstructionDemoRunner)
            FoundationExcavationResult livePit = HouseConstructionPipeline.ExcavateFoundationPit(
                worldLive, BuildingSchoolPlanKind.ReinforcedConcrete, isSteelFrameVariant: false,
                elements, baseGroundY, onChunkTouched: (cx, cz) => liveTouched.Add((cx, cz)));
            var livePieces = new List<PlannedSchoolPiece>(elements.Count);
            int liveCount = HouseConstructionPipeline.BuildIncrementalPlacementPlan(
                BuildingSchoolPlanKind.ReinforcedConcrete, isSteelFrameVariant: false,
                maxStage: 10, elements, baseGroundY, livePieces);

            // 1) Birebir ayni -1.60m temel cukuru kazisi
            Assert.That(stagedPit.Excavated, Is.True);
            Assert.That(livePit.Excavated, Is.True);
            Assert.That(stagedPit.Plan.PitDepthM, Is.EqualTo(1.60f).Within(1e-4f));
            Assert.That(livePit.Plan.PitDepthM, Is.EqualTo(1.60f).Within(1e-4f));
            Assert.That(stagedPit.CarvedVoxelCount, Is.GreaterThan(80));
            Assert.That(livePit.CarvedVoxelCount, Is.EqualTo(stagedPit.CarvedVoxelCount),
                "Aninda spawn ve adim-adim canli insa birebir ayni sayida temel vokseli kazmalidir!");
            Assert.That(liveTouched.SetEquals(stagedTouched), Is.True,
                "Aninda spawn ve canli insa birebir ayni kirli chunk kumesini bildirmelidir!");

            foreach (KeyValuePair<(int cx, int cz), uint[]> kv in worldStaged)
            {
                uint[] a = kv.Value;
                uint[] b = worldLive[kv.Key];
                Assert.That(b.Length, Is.EqualTo(a.Length));
                for (int idx = 0; idx < a.Length; idx++)
                {
                    if (a[idx] != b[idx])
                    {
                        Assert.Fail($"Chunk {kv.Key} voxel[{idx}] uyusmazligi: staged={a[idx]} vs live={b[idx]}");
                    }
                }
            }

            // Cukur icinde y=18..19 (20.0 - 1.60 = 18.4 -> Floor=18, Ceil(19.95)=20) tamamen kazili, y=17 hala kati olmali!
            var liveReader = new WorldChunksVoxelAdapter(worldLive);
            Assert.That(liveReader.TrySampleSolidMaterialAt(new Vector3(3.2f, 19.2f, 3.2f), out _), Is.False,
                "Cukur ust katmani (y=19) bosaltilmis olmalidir.");
            Assert.That(liveReader.TrySampleSolidMaterialAt(new Vector3(3.2f, 18.2f, 3.2f), out _), Is.False,
                "Cukur taban katmani (y=18, -1.60m) bosaltilmis olmalidir.");
            Assert.That(liveReader.TrySampleSolidMaterialAt(new Vector3(3.2f, 17.2f, 3.2f), out byte underMat), Is.True,
                "Radye tabani altindaki (y=17) dogal zemin kati olarak korunmalidir.");
            Assert.That(underMat, Is.EqualTo(MaterialIdCatalog.Dirt));

            // 2) Birebir ayni parca sayisi ve StructuralPieceKind dagilimi!
            Assert.That(stagedCount, Is.GreaterThan(80));
            Assert.That(liveCount, Is.EqualTo(stagedCount),
                "Aninda spawn ve adim-adim canli insa birebir ayni toplam parca sayisini uretmelidir!");

            var stagedHist = new Dictionary<StructuralPieceKind, int>();
            var liveHist = new Dictionary<StructuralPieceKind, int>();
            int stagedGrounded = 0, liveGrounded = 0;
            int stagedBricks = 0, liveBricks = 0;

            for (int i = 0; i < stagedPieces.Count; i++)
            {
                StructuralPieceKind k = stagedPieces[i].Spec.StructuralKind;
                stagedHist[k] = stagedHist.TryGetValue(k, out int c) ? c + 1 : 1;
                if (stagedPieces[i].Spec.IsGroundAnchored) stagedGrounded++;
                if (stagedPieces[i].Spec.IsDiscreteBeveledBrick) stagedBricks++;
            }
            for (int i = 0; i < livePieces.Count; i++)
            {
                StructuralPieceKind k = livePieces[i].Spec.StructuralKind;
                liveHist[k] = liveHist.TryGetValue(k, out int c) ? c + 1 : 1;
                if (livePieces[i].Spec.IsGroundAnchored) liveGrounded++;
                if (livePieces[i].Spec.IsDiscreteBeveledBrick) liveBricks++;
            }

            Assert.That(liveHist.Count, Is.EqualTo(stagedHist.Count));
            foreach (KeyValuePair<StructuralPieceKind, int> kv in stagedHist)
            {
                Assert.That(liveHist.TryGetValue(kv.Key, out int lv), Is.True, $"Canli insada {kv.Key} eksik!");
                Assert.That(lv, Is.EqualTo(kv.Value), $"StructuralPieceKind.{kv.Key} sayisi farkli!");
            }
            Assert.That(liveGrounded, Is.EqualTo(stagedGrounded));
            Assert.That(liveBricks, Is.EqualTo(stagedBricks));
            Assert.That(stagedBricks, Is.GreaterThan(20), "Betonarme icinde ayrik pahli tuglalar tespit edilmelidir.");
            for (int i = 0; i < stagedPieces.Count; i++)
            {
                ResolvedSchoolPieceSpec sp = stagedPieces[i].Spec;
                if (sp.IsDiscreteBeveledBrick)
                {
                    Assert.That(sp.BoxGeometryShapeKind, Is.EqualTo((byte)2), "Ayrik pahli tugla BoxGeometryShapeKind == 2 olmalidir.");
                }
                else if (!sp.IsCylinder)
                {
                    Assert.That(sp.BoxGeometryShapeKind, Is.EqualTo((byte)1), "Duz prizma yapi elemanlari BoxGeometryShapeKind == 1 olmalidir.");
                }
            }
            Assert.That(stagedHist.ContainsKey(StructuralPieceKind.ConcreteFoundationSlab), Is.True);
            Assert.That(stagedHist.ContainsKey(StructuralPieceKind.ConcreteStemWall), Is.True);
            Assert.That(stagedHist.ContainsKey(StructuralPieceKind.ConcreteColumn), Is.True);
            Assert.That(stagedHist.ContainsKey(StructuralPieceKind.ConcreteBeam), Is.True);
        }

        [Test]
        public void PitDepthM_ByStoryCount_Uses160mFor1To3Stories_AndScalesForHighRise()
        {
            Assert.That(HouseConstructionPipeline.ComputeFoundationPitDepthM(BuildingSchoolPlanKind.ReinforcedConcrete, false, storyCount: 1),
                Is.EqualTo(1.60f).Within(1e-4f));
            Assert.That(HouseConstructionPipeline.ComputeFoundationPitDepthM(BuildingSchoolPlanKind.ReinforcedConcrete, false, storyCount: 2),
                Is.EqualTo(1.60f).Within(1e-4f));
            Assert.That(HouseConstructionPipeline.ComputeFoundationPitDepthM(BuildingSchoolPlanKind.ReinforcedConcrete, false, storyCount: 3),
                Is.EqualTo(1.60f).Within(1e-4f));

            float fourStoryDepth = HouseConstructionPipeline.ComputeFoundationPitDepthM(BuildingSchoolPlanKind.ReinforcedConcrete, false, storyCount: 4, minFootprintDimM: 12.8f);
            float eightStoryDepth = HouseConstructionPipeline.ComputeFoundationPitDepthM(BuildingSchoolPlanKind.ReinforcedConcrete, false, storyCount: 8, minFootprintDimM: 16.0f);
            Assert.That(fourStoryDepth, Is.GreaterThan(3.0f));
            Assert.That(eightStoryDepth, Is.GreaterThan(fourStoryDepth));

            // Celik iskelet, tas/kagir ve kutuk ekolleri derin betonarme radye cukuru kazmaz
            Assert.That(HouseConstructionPipeline.ComputeFoundationPitDepthM(BuildingSchoolPlanKind.ReinforcedConcrete, isSteelFrameVariant: true, storyCount: 3), Is.EqualTo(0f));
            Assert.That(HouseConstructionPipeline.ComputeFoundationPitDepthM(BuildingSchoolPlanKind.StoneMasonry, false, storyCount: 2), Is.EqualTo(0f));
            Assert.That(HouseConstructionPipeline.ComputeFoundationPitDepthM(BuildingSchoolPlanKind.LogCabinNotched, false, storyCount: 2), Is.EqualTo(0f));
        }

        [Test]
        public void SingleFootprintFpsExcavation_CarvesRotatedChunkBorder_AndTracesNewFloor()
        {
            var chunks = CreateSolidTerrainChunks(0, 1, topSolidY: 19);
            var touched = new HashSet<(int cx, int cz)>();
            Quaternion rot30 = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 6f);

            FoundationExcavationResult res = HouseConstructionPipeline.ExcavateSingleFootprint(
                chunks,
                centerWorld: new Vector3(15.5f, 18.65f, 8.0f),
                rotation: rot30,
                halfExtents: new Vector3(1.6f, 0.25f, 1.6f),
                buildingBaseY: 20.0f,
                pitDepthM: 1.60f,
                marginM: 0.35f,
                onChunkTouched: (cx, cz) => touched.Add((cx, cz)));

            Assert.That(res.Excavated, Is.True);
            Assert.That(res.CarvedVoxelCount, Is.GreaterThan(20));
            Assert.That(touched, Does.Contain((0, 0)));
            Assert.That(touched, Does.Contain((1, 0)));

            var reader = new WorldChunksVoxelAdapter(chunks);
            Assert.That(reader.TryTraceDownwardSolidVoxel(new Vector3(15.5f, 19.8f, 8.0f), 4.0f, out float surfY, out byte matId), Is.True);
            Assert.That(surfY, Is.EqualTo(18.0f).Within(0.01f));
            Assert.That(matId, Is.EqualTo(MaterialIdCatalog.Dirt));
        }

        [Test]
        public void SortEmitsBottomUp_OrdersFoundationBeforeColumnsBeforeBeamsBeforeWalls()
        {
            var list = new List<PlanElementEmit>
            {
                new PlanElementEmit { Kind = PlanElementKind.RoofSheathing, StoryIndex = 1, Position = new Vector3(0, 16f, 0) },
                new PlanElementEmit { Kind = PlanElementKind.MasonryWallBlock, StoryIndex = 0, Position = new Vector3(0, 11f, 0) },
                new PlanElementEmit { Kind = PlanElementKind.FloorBeam, StoryIndex = 0, Position = new Vector3(0, 13f, 0) },
                new PlanElementEmit { Kind = PlanElementKind.ConcreteColumn, StoryIndex = 0, Position = new Vector3(0, 11.5f, 0) },
                new PlanElementEmit { Kind = PlanElementKind.ConcreteFoundationSlab, StoryIndex = 0, Position = new Vector3(0, 8.65f, 0) }
            };

            HouseConstructionPipeline.SortEmitsBottomUp(list);

            Assert.That(list[0].Kind, Is.EqualTo(PlanElementKind.ConcreteFoundationSlab));
            Assert.That(list[1].Kind, Is.EqualTo(PlanElementKind.ConcreteColumn));
            Assert.That(list[2].Kind, Is.EqualTo(PlanElementKind.FloorBeam));
            Assert.That(list[3].Kind, Is.EqualTo(PlanElementKind.MasonryWallBlock));
            Assert.That(list[4].Kind, Is.EqualTo(PlanElementKind.RoofSheathing));
        }

        [Test]
        public void DeleteOldPathContract_UniversalPhysicsAndController_UseHouseConstructionPipeline()
        {
            string dir = AppContext.BaseDirectory;
            string repoRoot = string.Empty;
            for (int i = 0; i < 10; i++)
            {
                if (File.Exists(Path.Combine(dir, "DECISIONS.md")) && Directory.Exists(Path.Combine(dir, "Assets", "_Stratocraft")))
                {
                    repoRoot = dir;
                    break;
                }
                DirectoryInfo? p = Directory.GetParent(dir);
                if (p == null) break;
                dir = p.FullName;
            }
            Assert.That(repoRoot, Is.Not.Empty);

            string upPath = Path.Combine(repoRoot, "Assets", "_Stratocraft", "Character", "Stage1RigidTimberBridge.UniversalPhysics.cs");
            string upSrc = File.ReadAllText(upPath);
            Assert.That(upSrc, Does.Contain("HouseConstructionPipeline.ExcavateFoundationPit("));
            Assert.That(upSrc, Does.Contain("HouseConstructionPipeline.ResolvePieceSpec("));
            Assert.That(upSrc, Does.Not.Contain("void ResolveSchoolEmitPieceSpec("),
                "Eski kopya ResolveSchoolEmitPieceSpec metodu silinmis olmalidir (delete-old-path)!");
            Assert.That(upSrc, Does.Not.Contain("vox[(gy << 8) | (lz << 4) | lx] = 0u"),
                "Eski kopya inline temel kazisi blogu silinmis olmalidir (delete-old-path)!");

            string ctrlPath = Path.Combine(repoRoot, "Assets", "_Stratocraft", "Character", "Stage1InteractivePlayController.cs");
            string ctrlSrc = File.ReadAllText(ctrlPath);
            Assert.That(ctrlSrc, Does.Contain("HouseConstructionPipeline.SortEmitsBottomUp("));
            Assert.That(ctrlSrc, Does.Contain("HouseConstructionPipeline.ShouldSpawnEmitAtStage("));
            Assert.That(ctrlSrc, Does.Contain("OnExcavateFoundationPit"));
        }
    }
}
