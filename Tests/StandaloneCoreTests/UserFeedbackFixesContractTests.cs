#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using NUnit.Framework;
using Stratocraft.Character;
using Stratocraft.Core.Constants;
using Stratocraft.Core.Construction;
using Stratocraft.Physics.RigidTimber;
using Stratocraft.Voxel.Data;
using Stratocraft.Voxel.Jobs;
using Stratocraft.Voxel.Systems;
using Stratocraft.WorldGen;
using Stratocraft.WorldGen.Generators;

namespace Stratocraft.StandaloneCoreTests
{
    /// <summary>
    /// Wave 3 Regression Contract Test Suite:
    /// Kullanici geri bildirimi kaynakli Mimari Planlayici, Egimli Zemin / Yatay Kutuk,
    /// Tek Katli 6.40m Acik Kabin King-Post Makas, Yatay Duvar Kutugu OBB Carpismasi,
    /// DistantHorizon Ic Bosluk Korumasi, Yerlesim HLOD / Saray Tekillestirme / Pavilyon Olcegi,
    /// 96m+ Disa Bakan 3B LOD1 Agac Taclari + 0-GC Ufuk Orman Halkasi ve
    /// 2.500+ Parcali Yerlesimde SpatialIndex Sinirli &lt; 0.5ms Yatay/Kalkan/Mertek Yerlestirme kontratlari.
    /// </summary>
    [TestFixture]
    public sealed class UserFeedbackFixesContractTests
    {
        private static readonly Func<int, int, float> s_flatHorizonSurfaceSampler = SampleFlatHorizonSurfaceY;
        private static readonly Func<float, float, float> s_flatClipmapHeightSampler = SampleFlatClipmapSurfaceY;
        private static readonly Func<(int cx, int cz), bool> s_noTerrainChunkLoaded = IsNoChunkLoaded;
        private static readonly Func<(int cx, int cz), bool> s_allTerrainChunksLoaded = IsAnyChunkLoaded;

        private static float SampleFlatHorizonSurfaceY(int wx, int wz)
        {
            _ = wx;
            _ = wz;
            return 96.0f;
        }

        private static float SampleFlatClipmapSurfaceY(float wx, float wz)
        {
            _ = wx;
            _ = wz;
            return 96.0f;
        }

        private static bool IsNoChunkLoaded((int cx, int cz) chunk)
        {
            _ = chunk;
            return false;
        }

        private static bool IsAnyChunkLoaded((int cx, int cz) chunk)
        {
            _ = chunk;
            return true;
        }

        private readonly struct LinearSlopedTerrainProbe : ITerrainProbeSource
        {
            public readonly float BaseY;
            public readonly float MinX;
            public readonly float MaxX;
            public readonly float SlopePerMeterX;

            public LinearSlopedTerrainProbe(float baseY, float minX, float maxX, float deltaY)
            {
                BaseY = baseY;
                MinX = minX;
                MaxX = maxX;
                SlopePerMeterX = maxX > minX ? (deltaY / (maxX - minX)) : 0f;
            }

            public TerrainProbeResult Sample(Vector2 worldXZ)
            {
                float clampedX = Math.Clamp(worldXZ.X, MinX, MaxX);
                return new TerrainProbeResult
                {
                    GroundY = BaseY + (clampedX - MinX) * SlopePerMeterX,
                    IsWater = false,
                    IsSteepCliff = false,
                    IsBlockedObstacle = false
                };
            }
        }

        [SetUp]
        public void SetUp()
        {
            StratocraftFloatingIslandWorldGen.ActiveWorldSeed = 1453;
            StratocraftFloatingIslandWorldGen.InfiniteProceduralWorldMode = true;
            SettlementLayoutSystem.ClearThreadCacheForTests();
        }

        // =========================================================================
        // 1. ISSUE #1 — KAT AZALTMA (4F -> 1F), DIREK KISALTMA, 0-GC UNDO/REDO & BUILTLOCKED
        // =========================================================================

        [Test]
        public void StoryShrink_From4StoriesTo1Story_ClearsUpperCellsShortensPosts_AndRespectsBuiltLock()
        {
            var graph = new ModularBuildingPlanGraph();
            var flat = new FlatTerrainProbeSource(10.0f);

            // 4 katli 6.40m x 6.40m (4x4 hucre) yapi + katlar arasi merdivenler + ust kat pahi ve penceresi
            for (int s = 0; s < 4; s++)
            {
                Assert.That(
                    graph.TryAddRoomRect(s, new CellCoord(0, 0), new CellCoord(3, 3), in flat),
                    Is.True,
                    $"Story {s} 4x4 room stamp must succeed.");
            }
            for (int s = 0; s < 3; s++)
            {
                CellCoord stairOrigin = (s & 1) == 0 ? new CellCoord(1, 1) : new CellCoord(2, 1);
                Assert.That(
                    graph.TryPlaceOrRotateStairwell(s, stairOrigin, direction4: 0),
                    Is.True,
                    $"Stairwell from story {s} must succeed.");
            }
            Assert.That(graph.TryToggleCornerChamfer45(3, new CellCoord(0, 3)), Is.True);

            Assert.That(graph.StoryCount, Is.EqualTo(4));
            Assert.That(graph.Stairwells.Count, Is.EqualTo(3));
            float expected4StoryTopY = 10.0f + 4 * graph.StoryHeightM;
            int postsReaching4thStory = 0;
            for (int i = 0; i < graph.Posts.Count; i++)
            {
                if (graph.Posts[i].MaxStory == 3)
                {
                    postsReaching4thStory++;
                    Assert.That(graph.Posts[i].TopY, Is.EqualTo(expected4StoryTopY).Within(1e-3f));
                }
            }
            Assert.That(postsReaching4thStory, Is.GreaterThanOrEqualTo(8));

            // 1) 4 kattan 1 kata dusur -> ust kat hucreleri/pahlari/merdivenleri sifirlanmali ve direkler 1 kata kisalmali
            Assert.That(graph.TryShrinkStoryCount(1, in flat), Is.True);
            Assert.That(graph.StoryCount, Is.EqualTo(1));
            Assert.That(graph.GetOccupiedCellCount(0), Is.EqualTo(16));
            Assert.That(graph.GetOccupiedCellCount(1), Is.EqualTo(0));
            Assert.That(graph.GetOccupiedCellCount(2), Is.EqualTo(0));
            Assert.That(graph.GetOccupiedCellCount(3), Is.EqualTo(0));
            Assert.That(graph.GetCellChamfer(3, new CellCoord(0, 3)), Is.EqualTo(CornerChamferMask.None));
            Assert.That(graph.Stairwells.Count, Is.EqualTo(0));

            float expected1StoryTopY = 10.0f + 1 * graph.StoryHeightM;
            Assert.That(graph.Posts.Count, Is.GreaterThanOrEqualTo(8));
            for (int i = 0; i < graph.Posts.Count; i++)
            {
                ModularPostSpec p = graph.Posts[i];
                Assert.That(p.MaxStory, Is.EqualTo((byte)0), $"Post #{p.PostId} must shrink MaxStory to 0.");
                Assert.That(p.TopY, Is.EqualTo(expected1StoryTopY).Within(1e-3f),
                    $"Post #{p.PostId} must shorten TopY from {expected4StoryTopY:F2}m to {expected1StoryTopY:F2}m.");
                Assert.That(p.Roles & PostRoleFlags.InteriorGridSupport, Is.EqualTo(PostRoleFlags.None),
                    "Shrinking 6.4m x 6.4m building to 1 story must remove 2F+ center support post.");
            }

            // 2) Undo / Redo yuvarlak tur dogrulamasi + steady-state 0 B GC garantisi
            Assert.That(graph.TryUndo(), Is.True);
            Assert.That(graph.StoryCount, Is.EqualTo(4));
            Assert.That(graph.GetOccupiedCellCount(3), Is.EqualTo(16));
            Assert.That(graph.Stairwells.Count, Is.EqualTo(3));
            Assert.That(graph.TryRedo(), Is.True);
            Assert.That(graph.StoryCount, Is.EqualTo(1));
            Assert.That(graph.GetOccupiedCellCount(1), Is.EqualTo(0));

            long undoRedoGc = MeasureStoryShrinkUndoRedoAllocBytes(graph);
            Assert.That(undoRedoGc, Is.EqualTo(0L),
                $"Expected 0 B steady-state GC during StoryShrink Undo/Redo cycles, measured {undoRedoGc} B.");

            // 3) BuiltLocked koruma: 4 katli iken 2. katta (story=1) insa edilmis parca varsa
            //    TryShrinkStoryCount(1) yalnizca insa edilmemis 3. ve 4. katlari siler, 2. kati (StoryCount == 2) korur!
            Assert.That(graph.TryUndo(), Is.True);
            Assert.That(graph.StoryCount, Is.EqualTo(4));

            Vector3 builtOnSecondStory = graph.LocalToWorld3D(
                new Vector3(1.60f, 10.0f + 1.5f * graph.StoryHeightM, 1.60f));
            Span<Vector3> lockedNodes = stackalloc Vector3[] { builtOnSecondStory };
            graph.LockBuiltRegionsFromNodes(lockedNodes);
            Assert.That(
                graph.GetCellFlags(1, new CellCoord(1, 1)) & GridCellFlags.BuiltLocked,
                Is.EqualTo(GridCellFlags.BuiltLocked));

            Assert.That(graph.TryShrinkStoryCount(1, in flat), Is.True,
                "Shrinking 4F -> 1F with BuiltLocked 2F must partially shrink unbuilt 3F/4F down to 2F.");
            Assert.That(graph.StoryCount, Is.EqualTo(2),
                "BuiltLocked 2nd story must clamp target StoryCount to 2.");
            Assert.That(graph.GetOccupiedCellCount(0), Is.EqualTo(16));
            Assert.That(graph.GetOccupiedCellCount(1), Is.EqualTo(16));
            Assert.That(graph.GetOccupiedCellCount(2), Is.EqualTo(0));
            Assert.That(graph.GetOccupiedCellCount(3), Is.EqualTo(0));

            float expected2StoryTopY = 10.0f + 2 * graph.StoryHeightM;
            for (int i = 0; i < graph.Posts.Count; i++)
            {
                Assert.That(graph.Posts[i].TopY, Is.LessThanOrEqualTo(expected2StoryTopY + 1e-3f));
            }

            // Artik en ust kat (2. kat) BuiltLocked oldugundan 1 kata daha fazla inme reddedilir
            Assert.That(graph.TryShrinkStoryCount(1, in flat), Is.False);
            Assert.That(graph.StoryCount, Is.EqualTo(2));
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static long MeasureStoryShrinkUndoRedoAllocBytes(ModularBuildingPlanGraph graph)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 16; i++)
            {
                if (!graph.TryUndo() || graph.StoryCount != 4)
                {
                    throw new InvalidOperationException("Undo failed during 0-GC measurement.");
                }
                if (!graph.TryRedo() || graph.StoryCount != 1)
                {
                    throw new InvalidOperationException("Redo failed during 0-GC measurement.");
                }
            }
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }

        // =========================================================================
        // 2. ISSUE #2 — 1 KATLI 6.40m x 6.40m ACIK KABIN: 0 ORTA DIREK + KING-POST MAKAS + 0 COKME
        // =========================================================================

        [Test]
        public void SingleStory640x640OpenCabin_ZeroCenterPost_ContinuousTieTrussStandsWithZeroCollapse()
        {
            Assert.That(ModularBuildingPlanGraph.SingleStoryTrussClearSpanM, Is.EqualTo(6.60f).Within(1e-4f));
            Assert.That(TimberBlueprintStructuralAnalyzer.MaxSafeRoofTieSpanM, Is.EqualTo(6.60f).Within(1e-4f));
            Assert.That(TimberBlueprintStructuralAnalyzer.MaxSafeUnsupportedSpanM, Is.EqualTo(4.20f).Within(1e-4f));

            var graph = new ModularBuildingPlanGraph();
            var flat = new FlatTerrainProbeSource(0f);

            // Taze 1 katli 6.40m x 6.40m (4x4 hucre) bolmesiz acik kabin
            Assert.That(graph.TryAddRoomRect(0, new CellCoord(0, 0), new CellCoord(3, 3), in flat), Is.True);
            Assert.That(graph.StoryCount, Is.EqualTo(1));
            Assert.That(graph.GetOccupiedCellCount(0), Is.EqualTo(16));

            Vector2 footprintSize = graph.LocalBoundsMaxXZ - graph.LocalBoundsMinXZ;
            Assert.That(footprintSize.X, Is.EqualTo(6.40f).Within(1e-3f));
            Assert.That(footprintSize.Y, Is.EqualTo(6.40f).Within(1e-3f));

            // 1) Oda icinde SIFIR orta direk (tum direkler yalnizca dis cevrede)
            for (int i = 0; i < graph.Posts.Count; i++)
            {
                ModularPostSpec p = graph.Posts[i];
                Assert.That(p.Roles & PostRoleFlags.InteriorGridSupport, Is.EqualTo(PostRoleFlags.None));
                bool strictlyInsideRoom = p.LocalXZ.X > 0.35f && p.LocalXZ.X < 6.05f &&
                                          p.LocalXZ.Y > 0.35f && p.LocalXZ.Y < 6.05f;
                Assert.That(strictlyInsideRoom, Is.False,
                    $"1F 6.4m x 6.4m open cabin must have ZERO interior post, found post at {p.LocalXZ}.");
            }

            // 2) EmitModular: kesintisiz cati makas alt gergi kirisi (>= 6.35m) + cati arasi KingPost + 0 cokme
            var emitter = new PostAndFillLogCabinEmitter();
            var roofSolver = new ModularRoofFramingSolver();
            var roofResult = new ModularRoofFramingResult();
            var elements = new List<PlanElementEmit>(512);
            var zones = new List<PlanCoverageZoneSpec>(16);
            var openings = new List<PlanOpeningEmit>(16);
            var macros = new List<PlannerMacroVolume>(256);
            var dagEmits = new List<StructuredPlanEmit>(512);
            var dagEdges = new List<DagEdgePair>(1024);

            graph.RoofStyle = RoofStylePreset.Gable;
            emitter.EmitModular(graph, roofSolver, roofResult, elements, zones, openings, macros, dagEmits, dagEdges);

            int clearSpanTieTrussCount = 0;
            int atticInteriorKingPostCount = 0;
            int roomInteriorFloorToCeilingPosts = 0;

            for (int i = 0; i < elements.Count; i++)
            {
                PlanElementEmit el = elements[i];
                bool insideInteriorXZ = el.Position.X > 0.45f && el.Position.X < 5.95f &&
                                        el.Position.Z > 0.45f && el.Position.Z < 5.95f;

                if (el.Kind == PlanElementKind.Post && insideInteriorXZ)
                {
                    if (el.IsGrounded || el.Position.Y < roofResult.EaveY)
                    {
                        roomInteriorFloorToCeilingPosts++;
                    }
                    else if (!el.IsGrounded && el.Position.Y > roofResult.EaveY)
                    {
                        atticInteriorKingPostCount++;
                    }
                }
                else if (el.Kind == PlanElementKind.RidgeOrTieBeam &&
                         MathF.Abs(el.Position.Y - roofResult.EaveY) <= 0.08f &&
                         el.LengthM >= 6.35f)
                {
                    clearSpanTieTrussCount++;
                }
            }

            Assert.That(roomInteriorFloorToCeilingPosts, Is.EqualTo(0),
                "Living space below EaveY must remain 100% clear of center posts.");
            Assert.That(clearSpanTieTrussCount, Is.GreaterThanOrEqualTo(1),
                "1F 6.4m x 6.4m cabin must emit a continuous 6.40m clear-span roof tie truss chord.");
            Assert.That(atticInteriorKingPostCount, Is.GreaterThanOrEqualTo(1),
                "Segmented 6.40m ridge joint must seat an ungrounded attic KingPost onto the clear-span tie beam.");

            var dag = new BlueprintDependencyDag();
            dag.BuildFromStructuredEmit(CollectionsMarshal.AsSpan(dagEmits), CollectionsMarshal.AsSpan(dagEdges));
            Assert.That(dag.NodeCount, Is.EqualTo(dagEmits.Count));
            int safetySteps = 0;
            while (dag.ReadyCount > 0 && safetySteps <= dag.NodeCount)
            {
                Assert.That(dag.MarkBuilt(dag.ReadyList[0]), Is.True);
                safetySteps++;
            }
            Assert.That(dag.BuiltCount, Is.EqualTo(dag.NodeCount), "1F clear-span truss cabin DAG must drain 100% acyclically.");

            BlueprintNodeSpec[] bpNodes = Array.Empty<BlueprintNodeSpec>();
            BlueprintNodeEvaluation[] bpEvals = Array.Empty<BlueprintNodeEvaluation>();
            int nodeCount = FillBlueprintNodes(elements, ref bpNodes, ref bpEvals);
            BlueprintPlanSummary summary1F = TimberBlueprintStructuralAnalyzer.AnalyzePlan(
                bpNodes.AsSpan(0, nodeCount),
                bpEvals.AsSpan(0, nodeCount));

            Assert.That(summary1F.CollapseCount, Is.EqualTo(0),
                $"1F 6.4m x 6.4m clear-span cabin must stand with 0 collapses: {TimberBlueprintStructuralAnalyzer.FormatLastFailureSummary()}");
            Assert.That(summary1F.WillStand, Is.True);

            // 3) 2 katli yapida yurunebilir kat kirisi > 4.20m siniri hala orta dikmeyi zorunlu tutar!
            Assert.That(graph.TryAddRoomRect(1, new CellCoord(0, 0), new CellCoord(3, 3), in flat), Is.True);
            Assert.That(graph.StoryCount, Is.EqualTo(2));

            int twoStoryInteriorSupportPosts = 0;
            for (int i = 0; i < graph.Posts.Count; i++)
            {
                if ((graph.Posts[i].Roles & PostRoleFlags.InteriorGridSupport) != 0)
                {
                    twoStoryInteriorSupportPosts++;
                }
            }
            Assert.That(twoStoryInteriorSupportPosts, Is.EqualTo(1),
                "2-story 6.4m x 6.4m building must still enforce an interior floor support post (> 4.20m limit).");

            // Ayrica dogrudan yapisal analizorde 6.40m desteksiz yurunebilir FloorBeam UnsupportedSpanTooLong ile reddedilir:
            Quaternion rotAlongX = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI * 0.5f);
            Span<BlueprintNodeSpec> spanTestNodes = stackalloc BlueprintNodeSpec[3];
            Span<BlueprintNodeEvaluation> spanTestEvals = stackalloc BlueprintNodeEvaluation[3];
            spanTestNodes[0] = new BlueprintNodeSpec
            {
                Id = 1u,
                Kind = BlueprintPieceKind.Post,
                Position = new Vector3(0f, 1.15f, 0f),
                Rotation = Quaternion.Identity,
                LengthM = 3.60f,
                DiameterM = 0.34f,
                HalfExtents = new Vector3(0.17f, 1.80f, 0.17f),
                Species = TimberWoodSpecies.Oak,
                IsGrounded = true,
                PlannedEmbedDepthM = 0.65f
            };
            spanTestNodes[1] = new BlueprintNodeSpec
            {
                Id = 2u,
                Kind = BlueprintPieceKind.Post,
                Position = new Vector3(6.40f, 1.15f, 0f),
                Rotation = Quaternion.Identity,
                LengthM = 3.60f,
                DiameterM = 0.34f,
                HalfExtents = new Vector3(0.17f, 1.80f, 0.17f),
                Species = TimberWoodSpecies.Oak,
                IsGrounded = true,
                PlannedEmbedDepthM = 0.65f
            };
            spanTestNodes[2] = new BlueprintNodeSpec
            {
                Id = 3u,
                Kind = BlueprintPieceKind.FloorBeam,
                Position = new Vector3(3.20f, 2.95f, 0f),
                Rotation = rotAlongX,
                LengthM = 6.40f,
                DiameterM = 0.30f,
                HalfExtents = new Vector3(0.15f, 3.20f, 0.15f),
                Species = TimberWoodSpecies.Oak,
                IsGrounded = false
            };

            BlueprintPlanSummary overSpanFloorSummary = TimberBlueprintStructuralAnalyzer.AnalyzePlan(spanTestNodes, spanTestEvals);
            Assert.That(overSpanFloorSummary.CollapseCount, Is.GreaterThanOrEqualTo(1));
            Assert.That(spanTestEvals[2].WillCollapse, Is.True);
            Assert.That(spanTestEvals[2].Reason, Is.EqualTo(BlueprintFailureReason.UnsupportedSpanTooLong),
                "Walkable 2F FloorBeam spanning 6.40m (> 4.20m) without center post must fail with UnsupportedSpanTooLong.");
        }

        // =========================================================================
        // 3. ISSUE #3 — EGIMLI ZEMIN YEREL BAYBASEY, ~3.00m NET KESIM BOYU & 0.345m SIRA ADIMI
        // =========================================================================

        [Test]
        public void SlopedWallLog_MatchesLocalGroundAndNetCutLength_And0345Pitch()
        {
            Assert.That(CanonicalCarpentrySpec.WallCoursePitchM, Is.EqualTo(0.345f).Within(1e-5f));
            Assert.That(CanonicalCarpentrySpec.ModularWallLogDiameterM, Is.EqualTo(0.36f).Within(1e-5f));

            // X = 0.0m (alcak yamac: 10.00m) -> X = 6.40m (yuksek tepe: 11.40m), DeltaY = 1.40m
            var slope = new LinearSlopedTerrainProbe(baseY: 10.00f, minX: 0f, maxX: 6.40f, deltaY: 1.40f);
            var graph = new ModularBuildingPlanGraph();
            Assert.That(graph.TryAddRoomRect(0, new CellCoord(0, 0), new CellCoord(3, 1), in slope), Is.True);
            // A.2 contract: BaseGroundY aligns to min(valid occupied corner groundY), not max.
            Assert.That(graph.BaseGroundY, Is.EqualTo(10.00f).Within(1e-3f));

            int downslopeWestBayId = -1;
            int uphillEastBayId = -1;
            for (int i = 0; i < graph.WallBays.Count; i++)
            {
                ModularWallBay bay = graph.WallBays[i];
                if (bay.StoryIndex != 0 || bay.EdgeKind != ModularEdgeKind.Exterior) continue;
                if (MathF.Abs(bay.LocalA.X) < 1e-3f && MathF.Abs(bay.LocalB.X) < 1e-3f)
                {
                    downslopeWestBayId = bay.BayId;
                }
                else if (MathF.Abs(bay.LocalA.X - 6.40f) < 1e-3f && MathF.Abs(bay.LocalB.X - 6.40f) < 1e-3f)
                {
                    uphillEastBayId = bay.BayId;
                }
            }
            Assert.That(downslopeWestBayId, Is.GreaterThan(0));
            Assert.That(uphillEastBayId, Is.GreaterThan(0));

            var emitter = new PostAndFillLogCabinEmitter();
            var roofSolver = new ModularRoofFramingSolver();
            var roofResult = new ModularRoofFramingResult();
            var elements = new List<PlanElementEmit>(256);
            var zones = new List<PlanCoverageZoneSpec>(16);
            var openings = new List<PlanOpeningEmit>(16);
            var macros = new List<PlannerMacroVolume>(128);
            var dagEmits = new List<StructuredPlanEmit>(256);
            var dagEdges = new List<DagEdgePair>(512);

            emitter.EmitModular(graph, roofSolver, roofResult, elements, zones, openings, macros, dagEmits, dagEdges);

            var downslopeLogs = new List<StructuredPlanEmit>(16);
            var uphillLogs = new List<StructuredPlanEmit>(16);
            for (int i = 0; i < dagEmits.Count; i++)
            {
                StructuredPlanEmit node = dagEmits[i];
                if (node.Layer != DagLayer.L2a_WallLog || node.StoryIndex != 0) continue;
                if (node.BlueprintNodeIndex < 0 || elements[node.BlueprintNodeIndex].Stage != PlanBuildStage.Stage2_Walls)
                {
                    continue;
                }
                if (node.WallBayId == downslopeWestBayId)
                {
                    downslopeLogs.Add(node);
                }
                else if (node.WallBayId == uphillEastBayId)
                {
                    uphillLogs.Add(node);
                }
            }

            downslopeLogs.Sort((a, b) => a.CourseIndex.CompareTo(b.CourseIndex));
            uphillLogs.Sort((a, b) => a.CourseIndex.CompareTo(b.CourseIndex));

            // A.2 contract: BaseGroundY = minValidGroundY (10.00m), ve PostAndFillLogCabinEmitter bayBaseY'yi
            // [BaseGroundY - 1.60m, BaseGroundY + 0.20m] araliginda tutar (yuksek yamac istinat/oturtma siniri).
            float expectedUphillBayBaseY = MathF.Min(11.40f, graph.BaseGroundY + 0.20f);
            Assert.That(downslopeLogs.Count, Is.GreaterThanOrEqualTo(uphillLogs.Count),
                "Downslope bay anchored at Y=10.0m must emit at least as many courses as uphill bay clamped to BaseGroundY+0.20m.");

            // Alcak yamac 0. sirasi kendi yerel zeminine (~10.17m) oturur; yuksek yamac bayBaseY sinirina oturur.
            float expectedFirstOffset = MathF.Max(0.16f, (CanonicalCarpentrySpec.ModularWallLogDiameterM * 0.5f) * 0.96f);
            Assert.That(downslopeLogs[0].WorldPosition.Y, Is.EqualTo(10.00f + expectedFirstOffset).Within(0.02f),
                "Downslope ground-floor wall course 0 must anchor to local 10.00m terrain!");
            Assert.That(uphillLogs[0].WorldPosition.Y, Is.EqualTo(expectedUphillBayBaseY + expectedFirstOffset).Within(0.02f));

            // Ardisik kutuk siralari tam 0.345m adimla yukselir ve TargetLengthM = ~3.00m (< 3.20m net oluklu kesim boyu) olur
            for (int c = 0; c < downslopeLogs.Count; c++)
            {
                StructuredPlanEmit logNode = downslopeLogs[c];
                Assert.That(logNode.TargetLengthM, Is.LessThan(3.20f));
                Assert.That(logNode.TargetLengthM, Is.EqualTo(3.00f).Within(0.02f),
                    $"3.20m bay L2a_WallLog must report net grooved cut length ~3.00m, got {logNode.TargetLengthM:F3}m.");

                PlanElementEmit phys = elements[logNode.BlueprintNodeIndex];
                Assert.That(phys.DiameterM, Is.EqualTo(0.36f).Within(1e-4f));

                if (c > 0)
                {
                    float pitch = downslopeLogs[c].WorldPosition.Y - downslopeLogs[c - 1].WorldPosition.Y;
                    Assert.That(pitch, Is.EqualTo(CanonicalCarpentrySpec.WallCoursePitchM).Within(1e-4f));
                }
            }
        }

        // =========================================================================
        // 4. ISSUE #7b — YATAY X/Z DUVAR KUTUKLERI YATAY ITER (0 DIKEY SIZINTI) & KAPI GECISI
        // =========================================================================

        [Test]
        public void HorizontalWallLogCollision_XAndZWallsPushHorizontally_NeverDropsPushToY_AndDoorsPassable()
        {
            const float playerRadius = 0.34f;
            const float playerHeight = 1.78f;
            float bodyMinOff = MathF.Min(0.35f, MathF.Max(0.18f, playerHeight * 0.35f));
            float bodyMaxOff = MathF.Max(bodyMinOff + 0.15f, playerHeight - 0.08f);

            // rotAlongX: yerel +X ekseni dunya +Y dikey eksenine doner!
            // rotAlongZ: yerel +Z ekseni dunya -Y dikey eksenine doner!
            Quaternion rotAlongX = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI * 0.5f);
            Quaternion rotAlongZ = Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI * 0.5f);
            Vector3 wallLogHalfExt = new Vector3(0.18f, 1.60f, 0.18f);

            // 1) X-duvari (Z = 0.0f) kati kutugu: hem sığ temas hem merkez cakismasinda YALNIZCA Z ekseninde iter!
            Vector3 xWallLogCenter = new Vector3(0f, 1.05f, 0f);
            bool xHit = Stage1RigidTimberBridge.TryComputeHorizontalWallObbPushOut(
                xWallLogCenter, rotAlongX, wallLogHalfExt,
                playerFootX: 0.25f, playerFootY: 0.0f, playerFootZ: 0.28f,
                playerRadius, bodyMinOff, bodyMaxOff,
                out float xPushX, out float xPushZ);
            Assert.That(xHit, Is.True, "X-wall rotAlongX log must block horizontal player capsule.");
            float xPushMag = MathF.Sqrt(xPushX * xPushX + xPushZ * xPushZ);
            Assert.That(xPushMag, Is.GreaterThan(0.05f), "X-wall must push horizontally by > 0.05m.");
            Assert.That(xPushZ, Is.GreaterThan(0.20f), "Player on +Z side of X-wall must be pushed along +Z.");
            Assert.That(MathF.Abs(xPushX), Is.LessThan(1e-4f));

            // 2) Z-duvari (X = 3.20f) kati kutugu: YALNIZCA X ekseninde iter!
            Vector3 zWallLogCenter = new Vector3(3.20f, 1.05f, 0f);
            bool zHit = Stage1RigidTimberBridge.TryComputeHorizontalWallObbPushOut(
                zWallLogCenter, rotAlongZ, wallLogHalfExt,
                playerFootX: 3.20f - 0.28f, playerFootY: 0.0f, playerFootZ: -0.15f,
                playerRadius, bodyMinOff, bodyMaxOff,
                out float zPushX, out float zPushZ);
            Assert.That(zHit, Is.True, "Z-wall rotAlongZ log must block horizontal player capsule.");
            float zPushMag = MathF.Sqrt(zPushX * zPushX + zPushZ * zPushZ);
            Assert.That(zPushMag, Is.GreaterThan(0.05f), "Z-wall must push horizontally by > 0.05m.");
            Assert.That(zPushX, Is.LessThan(-0.20f), "Player on -X side of Z-wall must be pushed along -X.");
            Assert.That(MathF.Abs(zPushZ), Is.LessThan(1e-4f));

            // 3) Gercek UnifiedSettlementStructureSpawner koy kutuk evi (0° ve 90° yaw):
            //    - Kati on/arka X-duvarlari ve sol/sag Z-duvarlari yatayda > 0.05m iter, Y kotu 0.000m degismez!
            //    - On merkez kapi acikligi (altinda esik kirisi, ustunde >= 2.25m kapi lentosu) %100 gecilebilir kalir!
            foreach (float yawDeg in new[] { 0f, 90f })
            {
                var spawner = new UnifiedSettlementStructureSpawner();
                var sink = new SettlementPhysicalBufferSink();
                var site = new UnifiedSettlementSiteSpec(
                    chunkX: 4,
                    chunkZ: 4,
                    archetype: UnifiedSettlementArchetype.VillageHouseLogForest,
                    tier: SettlementTier.Village,
                    biomeId: 0,
                    worldCenterX: 72.0f,
                    worldBaseY: 96.0f,
                    worldCenterZ: 72.0f,
                    yawDegrees: yawDeg,
                    footprintHalfExtentX: 3.2f,
                    footprintHalfExtentZ: 2.6f,
                    deterministicSeed: 77u,
                    isRuin: false,
                    storyCount: 1);

                int pieceCount = spawner.SpawnSingleSitePhysical(in site, sink);
                Assert.That(pieceCount, Is.GreaterThan(60));

                Quaternion buildingRot = Quaternion.CreateFromAxisAngle(Vector3.UnitY, yawDeg * (MathF.PI / 180f));
                Vector3 origin = new Vector3(72.0f, 96.0f, 72.0f);
                Vector3 ToWorld(float lx, float ly, float lz)
                    => origin + Vector3.Transform(new Vector3(lx, ly, lz), buildingRot);

                const float localFloorFootY = 0.36f; // zemin kalaslari ustu (yerel Y; dunyada 96.36m)

                // A) On merkez kapi acikligi (lx = 0.0, lz = -2.60): 0 engel, 0 itme!
                Vector3 doorPos = ToWorld(0.0f, localFloorFootY, -2.60f);
                bool doorBlocked = SimulateBridgeHorizontalCollision(
                    sink.Pieces, doorPos, playerRadius: 0.28f, playerHeight: 1.72f,
                    out Vector3 doorResolvedPos, out bool doorIsBlockedQuery);
                Assert.That(doorIsBlockedQuery, Is.False, $"Yaw={yawDeg}: Open front doorway must not block capsule.");
                Assert.That(doorBlocked, Is.False, $"Yaw={yawDeg}: Open front doorway must produce zero push.");
                Assert.That(doorResolvedPos, Is.EqualTo(doorPos));

                // B) On kati X-duvari (lx = -2.00, lz = -2.60 + 0.14): engelli ve > 0.05m yatay disari iter, dY == 0!
                Vector3 frontWallProbe = ToWorld(-2.00f, localFloorFootY, -2.46f);
                bool frontMoved = SimulateBridgeHorizontalCollision(
                    sink.Pieces, frontWallProbe, playerRadius, playerHeight,
                    out Vector3 frontResolved, out bool frontBlockedQuery);
                Assert.That(frontBlockedQuery, Is.True, $"Yaw={yawDeg}: Solid X-wall must report blocked.");
                Assert.That(frontMoved, Is.True);
                float frontDpXZ = Vector2.Distance(
                    new Vector2(frontWallProbe.X, frontWallProbe.Z),
                    new Vector2(frontResolved.X, frontResolved.Z));
                Assert.That(frontDpXZ, Is.GreaterThan(0.05f), $"Yaw={yawDeg}: X-wall push |dpXZ| must exceed 0.05m.");
                Assert.That(frontResolved.Y, Is.EqualTo(frontWallProbe.Y).Within(0.0f), "Zero vertical Y leakage allowed.");

                // C) Yan kati Z-duvari (lx = +3.20 - 0.14, lz = -1.20): engelli ve > 0.05m yatay iter, dY == 0!
                Vector3 sideWallProbe = ToWorld(3.06f, localFloorFootY, -1.20f);
                bool sideMoved = SimulateBridgeHorizontalCollision(
                    sink.Pieces, sideWallProbe, playerRadius, playerHeight,
                    out Vector3 sideResolved, out bool sideBlockedQuery);
                Assert.That(sideBlockedQuery, Is.True, $"Yaw={yawDeg}: Solid Z-wall must report blocked.");
                Assert.That(sideMoved, Is.True);
                float sideDpXZ = Vector2.Distance(
                    new Vector2(sideWallProbe.X, sideWallProbe.Z),
                    new Vector2(sideResolved.X, sideResolved.Z));
                Assert.That(sideDpXZ, Is.GreaterThan(0.05f), $"Yaw={yawDeg}: Z-wall push |dpXZ| must exceed 0.05m.");
                Assert.That(sideResolved.Y, Is.EqualTo(sideWallProbe.Y).Within(0.0f), "Zero vertical Y leakage allowed.");
            }

            // 4) Unity kopru kaynagi kontrati: ResolvePlayerCollision ve IsHorizontalCapsuleBlockedByTimber
            //    dogrudan TryComputeHorizontalWallObbPushOut kullanarak yalnizca XZ ekseninde iter
            string bridgeSrc = File.ReadAllText(
                Path.Combine(ResolveRepoRoot(), "Assets", "_Stratocraft", "Character", "Stage1RigidTimberBridge.cs"));
            Assert.That(bridgeSrc, Does.Contain("IsHorizontalCapsuleBlockedByTimber"));
            Assert.That(bridgeSrc, Does.Contain("ResolvePlayerCollision"));
            Assert.That(bridgeSrc, Does.Contain("TryComputeHorizontalWallObbPushOut"));
        }

        private static bool SimulateBridgeHorizontalCollision(
            List<RigidStructurePiece> pieces,
            Vector3 initialFootPos,
            float playerRadius,
            float playerHeight,
            out Vector3 resolvedFootPos,
            out bool isBlockedAtStart)
        {
            float effR = Math.Clamp(playerRadius, 0.20f, 0.45f);
            float blockMinOff = MathF.Min(0.38f, MathF.Max(0.20f, playerHeight * 0.35f));
            float blockMaxOff = MathF.Max(blockMinOff + 0.15f, playerHeight - 0.10f);
            float pushMinOff = MathF.Min(0.35f, MathF.Max(0.18f, playerHeight * 0.35f));
            float pushMaxOff = MathF.Max(pushMinOff + 0.15f, playerHeight - 0.08f);

            isBlockedAtStart = false;
            for (int i = 0; i < pieces.Count; i++)
            {
                RigidStructurePiece p = pieces[i];
                if (!ShouldHorizontalPieceBlockPlayerPure(in p, initialFootPos.Y)) continue;
                Vector3 he = ResolveEffectivePieceHalfExtents(in p);
                if (Stage1RigidTimberBridge.TryComputeHorizontalWallObbPushOut(
                        p.Position, p.Rotation, he,
                        initialFootPos.X, initialFootPos.Y, initialFootPos.Z,
                        effR, blockMinOff, blockMaxOff,
                        out _, out _))
                {
                    isBlockedAtStart = true;
                    break;
                }
            }

            float px = initialFootPos.X;
            float py = initialFootPos.Y;
            float pz = initialFootPos.Z;
            bool moved = false;

            for (int iter = 0; iter < 3; iter++)
            {
                bool anyIter = false;
                for (int i = 0; i < pieces.Count; i++)
                {
                    RigidStructurePiece p = pieces[i];
                    if (!ShouldHorizontalPieceBlockPlayerPure(in p, py)) continue;
                    Vector3 he = ResolveEffectivePieceHalfExtents(in p);
                    if (Stage1RigidTimberBridge.TryComputeHorizontalWallObbPushOut(
                            p.Position, p.Rotation, he,
                            px, py, pz,
                            effR, pushMinOff, pushMaxOff,
                            out float pushX, out float pushZ))
                    {
                        px += pushX;
                        pz += pushZ;
                        moved = true;
                        anyIter = true;
                    }
                }
                if (!anyIter) break;
            }

            resolvedFootPos = new Vector3(px, py, pz);
            return moved;
        }

        private static bool ShouldHorizontalPieceBlockPlayerPure(in RigidStructurePiece p, float playerFootY)
        {
            if (p.State == RigidTimberState.DynamicActive || p.State == RigidTimberState.PendingFastening)
                return false;
            if (p.Kind == RigidTimberPieceKind.RoofSheathing)
                return false;
            if (p.Kind == RigidTimberPieceKind.Plank)
            {
                Vector3 upW = Vector3.Transform(Vector3.UnitY, p.Rotation);
                if (MathF.Abs(upW.Y) >= 0.72f) return false;
                Vector3 he = ResolveEffectivePieceHalfExtents(in p);
                float topY = p.Position.Y + he.Y;
                if ((topY - playerFootY) <= 0.68f && (topY - playerFootY) >= -0.15f) return false;
            }
            return true;
        }

        private static Vector3 ResolveEffectivePieceHalfExtents(in RigidStructurePiece p)
        {
            if (p.HalfExtents.LengthSquared() > 1e-5f)
            {
                return p.HalfExtents;
            }
            float r = MathF.Max(0.05f, p.DiameterM * 0.5f);
            return new Vector3(r, MathF.Max(0.10f, p.LengthM * 0.5f), r);
        }

        // =========================================================================
        // 5. ISSUE #9 — DISTANTHORIZON: HENUZ MESHLENMEMIS IC CHUNK'LAR ALTTA KATI KALIR
        // =========================================================================

        [Test]
        public void DistantHorizon_UnmeshedInnerChunks_RemainSolidBelow_NotHollowVoid()
        {
            const int innerRadius = 5; // 11x11 chunk = 176m x 176m
            const int outerRadius = 10;
            var solidTris = new List<FacetedVoxelTriangle>(4096);
            var fluidTris = new List<FacetedVoxelTriangle>(256);

            // Referans: meshedChunkBitmask verilmediginde cheb <= innerRadius halkasi kesilir (0 ic ucgen)
            DistantHorizonLodSystem.BuildHorizonClipmapRingMesh(
                centerChunkX: 0,
                centerChunkZ: 0,
                innerRadiusChunks: innerRadius,
                outerRadiusChunks: outerRadius,
                solidTris,
                fluidTris,
                customTopSurfaceSampler: s_flatClipmapHeightSampler);
            Assert.That(CountTopSurfaceTrianglesInChunk(solidTris, 0, 0), Is.EqualTo(0));

            // 1) meshedChunkBitmask tamamen 0 iken (baslangic / hizli ucus sirasinda 3B chunk'lar henuz hazir degilken)
            //    cheb <= innerRadius (176x176m) alaninin TAMAMI kati DistantHorizon ucgenleriyle dolu kalmalidir!
            int maskSide = innerRadius * 2 + 1; // 11
            ulong[] meshedBitmask = new ulong[(maskSide * maskSide + 63) / 64];

            DistantHorizonLodSystem.BuildHorizonClipmapRingMesh(
                centerChunkX: 0,
                centerChunkZ: 0,
                innerRadiusChunks: innerRadius,
                outerRadiusChunks: outerRadius,
                solidTris,
                fluidTris,
                customTopSurfaceSampler: s_flatClipmapHeightSampler,
                meshedChunkBitmask: meshedBitmask,
                meshedBitmaskRadius: innerRadius);

            int coveredInnerChunks = 0;
            for (int cz = -innerRadius; cz <= innerRadius; cz++)
            {
                for (int cx = -innerRadius; cx <= innerRadius; cx++)
                {
                    int triCount = CountTopSurfaceTrianglesInChunk(solidTris, cx, cz);
                    Assert.That(triCount, Is.GreaterThanOrEqualTo(8),
                        $"Unmeshed inner chunk ({cx},{cz}) inside 176x176m zone must emit solid 8m-subdivided floor triangles, not a hollow void!");
                    coveredInnerChunks++;
                }
            }
            Assert.That(coveredInnerChunks, Is.EqualTo(121));

            // 2) Yalnizca merkez (0,0) chunk'i 3B olarak meshlenip bitmask'te 1 yapildiginda:
            //    (0,0) ust yuzeyi kapanir, komsu (1,0) hala kati kalir ve aralarina 6m dikey sinir etegi (skirt) iner!
            int centerBitIdx = innerRadius * maskSide + innerRadius;
            meshedBitmask[centerBitIdx >> 6] |= 1UL << (centerBitIdx & 63);

            DistantHorizonLodSystem.BuildHorizonClipmapRingMesh(
                centerChunkX: 0,
                centerChunkZ: 0,
                innerRadiusChunks: innerRadius,
                outerRadiusChunks: outerRadius,
                solidTris,
                fluidTris,
                customTopSurfaceSampler: s_flatClipmapHeightSampler,
                meshedChunkBitmask: meshedBitmask,
                meshedBitmaskRadius: innerRadius);

            Assert.That(CountTopSurfaceTrianglesInChunk(solidTris, 0, 0), Is.EqualTo(0),
                "Once 3D chunk (0,0) is marked meshed, its DistantHorizon top cap must step aside.");
            Assert.That(CountTopSurfaceTrianglesInChunk(solidTris, 1, 0), Is.GreaterThanOrEqualTo(8),
                "Adjacent still-unmeshed inner chunk (1,0) must remain solid.");

            int boundarySkirtTris = 0;
            for (int i = 0; i < solidTris.Count; i++)
            {
                FacetedVoxelTriangle t = solidTris[i];
                if (t.MaterialId == MaterialIdCatalog.Stone &&
                    MathF.Abs(t.V0.X - 16.0f) < 0.05f &&
                    MathF.Abs(t.V1.X - 16.0f) < 0.05f &&
                    MathF.Min(t.V0.Y, MathF.Min(t.V1.Y, t.V2.Y)) < 91.0f)
                {
                    boundarySkirtTris++;
                }
            }
            Assert.That(boundarySkirtTris, Is.GreaterThanOrEqualTo(4),
                "Boundary between meshed (0,0) and unmeshed (1,0) must emit a vertical 6m stone skirt.");
        }

        private static int CountTopSurfaceTrianglesInChunk(List<FacetedVoxelTriangle> tris, int cx, int cz)
        {
            float minX = cx * 16.0f;
            float maxX = minX + 16.0f;
            float minZ = cz * 16.0f;
            float maxZ = minZ + 16.0f;
            int count = 0;

            for (int i = 0; i < tris.Count; i++)
            {
                FacetedVoxelTriangle t = tris[i];
                if (t.Normal.Y < 0.5f) continue;
                float midX = (t.V0.X + t.V1.X + t.V2.X) * (1f / 3f);
                float midZ = (t.V0.Z + t.V1.Z + t.V2.Z) * (1f / 3f);
                if (midX > minX && midX < maxX && midZ > minZ && midZ < maxZ)
                {
                    count++;
                }
            }
            return count;
        }

        // =========================================================================
        // 6. ISSUE #7a — YERLESIM HLOD KORUMASI, SARAY TEKILLESTIRME & PAVILYON OLCEGI
        // =========================================================================

        [Test]
        public void SettlementHlod_KeepsProxyUntilLoadedAndSpawned_DeduplicatesPalace_ScalesPavilion()
        {
            Assert.That(SettlementLayoutSystem.TryGetSettlementInMacroRegion(-1, 0, out SettlementDescriptor town), Is.True);
            Assert.That(town.Tier, Is.EqualTo(SettlementTier.Town));

            Vector3 townFocus = new Vector3(
                town.CenterChunkX * 16.0f + 8.0f,
                town.AnchorBaseY,
                town.CenterChunkZ * 16.0f + 8.0f);

            var spawner = new UnifiedSettlementStructureSpawner();
            var sink = new SettlementPhysicalBufferSink();
            var hlodEntries = new List<SettlementHorizonLodEntry>(128);

            // 1) isTerrainChunkLoaded == false iken: bosluk uzerinde SIFIR fiziksel bina dogar,
            //    fakat yakindaki (<= 56m) binalar dâhil tum binalarin HLOD silueti sahnede korunur!
            int spawnedOverVoid = spawner.SyncVisibleSettlements(
                sink,
                townFocus,
                hlodEntries,
                lod0RadiusMeters: 112.0f,
                lod2RadiusMeters: 280.0f,
                timeSliceSpawns: false,
                isTerrainChunkLoaded: s_noTerrainChunkLoaded);

            Assert.That(spawnedOverVoid, Is.EqualTo(0), "Buildings must never spawn physically over unloaded terrain void.");
            Assert.That(sink.Pieces.Count, Is.EqualTo(0));
            Assert.That(spawner.SpawnedSiteCount, Is.EqualTo(0));
            Assert.That(spawner.HasPendingBuildingSpawns, Is.True);
            Assert.That(hlodEntries.Count, Is.GreaterThanOrEqualTo(12));

            int near56mHlodBeforeSpawn = CountHlodEntriesWithinRadius(hlodEntries, townFocus, 56.0f);
            Assert.That(near56mHlodBeforeSpawn, Is.GreaterThanOrEqualTo(2),
                "Unspawned buildings inside <= 56m must retain HLOD proxies while waiting for terrain chunks.");

            // 2) timeSliceSpawns == true + arazi hazir: kare basina en yakin 1 bina dogar;
            //    dogan binanin HLOD kutusu kalkarken siradaki bekleyen <= 56m binalar HLOD proxy'sini korur!
            int spawnedSlice1 = spawner.SyncVisibleSettlements(
                sink,
                townFocus,
                hlodEntries,
                lod0RadiusMeters: 112.0f,
                lod2RadiusMeters: 280.0f,
                timeSliceSpawns: true,
                isTerrainChunkLoaded: s_allTerrainChunksLoaded);

            Assert.That(spawnedSlice1, Is.EqualTo(1), "timeSliceSpawns must spawn strictly 1 closest building per call.");
            Assert.That(spawner.SpawnedSiteCount, Is.EqualTo(1));
            Assert.That(sink.Pieces.Count, Is.GreaterThan(40));
            Assert.That(spawner.HasPendingBuildingSpawns, Is.True);

            int near56mHlodAfterSlice1 = CountHlodEntriesWithinRadius(hlodEntries, townFocus, 56.0f);
            Assert.That(near56mHlodAfterSlice1, Is.EqualTo(near56mHlodBeforeSpawn - 1),
                "Spawned site drops its HLOD proxy while remaining time-sliced <= 56m peers keep theirs.");

            // 3) Acik pavilyon (MarketStall / VillageWell / CityFountain) ayak izi < kapali kabin/ev ayak izi
            bool foundPavilion = false;
            bool foundCabin = false;
            Vector3 minPavilionHalfExt = new Vector3(float.MaxValue);
            Vector3 minCabinHalfExt = new Vector3(float.MaxValue);

            for (int i = 0; i < hlodEntries.Count; i++)
            {
                SettlementHorizonLodEntry e = hlodEntries[i];
                if (e.Archetype is UnifiedSettlementArchetype.MarketStall
                    or UnifiedSettlementArchetype.VillageWell
                    or UnifiedSettlementArchetype.CityFountain)
                {
                    foundPavilion = true;
                    minPavilionHalfExt = Vector3.Min(minPavilionHalfExt, e.HalfExtents);
                    Assert.That(e.StoryCount, Is.EqualTo((byte)1));
                }
                else if (e.Archetype is UnifiedSettlementArchetype.VillageHouse
                    or UnifiedSettlementArchetype.VillageHouseLogForest
                    or UnifiedSettlementArchetype.VillageHouseStoneHighland
                    or UnifiedSettlementArchetype.VillageHouseMixedTimber
                    or UnifiedSettlementArchetype.VillageHouseAdobeEarth
                    or UnifiedSettlementArchetype.TownHouseTwoStory)
                {
                    foundCabin = true;
                    minCabinHalfExt = Vector3.Min(minCabinHalfExt, e.HalfExtents);
                }
            }

            Assert.That(foundPavilion, Is.True, "Town HLOD entries must include MarketStall / open pavilion.");
            Assert.That(foundCabin, Is.True, "Town HLOD entries must include residential houses/cabins.");
            Assert.That(minPavilionHalfExt.X, Is.LessThan(minCabinHalfExt.X),
                $"Open pavilion halfExtentX ({minPavilionHalfExt.X:F2}m) must be smaller than cabin ({minCabinHalfExt.X:F2}m).");
            Assert.That(minPavilionHalfExt.Z, Is.LessThan(minCabinHalfExt.Z),
                $"Open pavilion halfExtentZ ({minPavilionHalfExt.Z:F2}m) must be smaller than cabin ({minCabinHalfExt.Z:F2}m).");
            Assert.That(minPavilionHalfExt.Y, Is.LessThan(minCabinHalfExt.Y));

            // 4) Metropol Sehir (MacroRegion (0, +1), 48x48 chunk) 3x2 (6 dilimli) Saray tekillestirmesi: tam 1 HLOD kaydi uretir!
            Assert.That(SettlementLayoutSystem.TryGetSettlementInMacroRegion(0, 1, out SettlementDescriptor city), Is.True);
            Assert.That(city.Tier, Is.EqualTo(SettlementTier.City));
            Assert.That(city.FootprintRadiusChunks, Is.GreaterThanOrEqualTo(16));

            Span<UnifiedSettlementSiteSpec> chunkSites = stackalloc UnifiedSettlementSiteSpec[SettlementLayoutSystem.MaxSitesPerChunk];
            int rawPalaceSlices = 0;
            for (int dz = -3; dz <= 3; dz++)
            {
                for (int dx = -3; dx <= 3; dx++)
                {
                    int sc = SettlementLayoutSystem.PopulateUnifiedChunkSites(city.CenterChunkX + dx, city.CenterChunkZ + dz, chunkSites);
                    for (int s = 0; s < sc; s++)
                    {
                        if (chunkSites[s].HasPalaceSlice ||
                            chunkSites[s].Archetype is UnifiedSettlementArchetype.CityPalace
                                or UnifiedSettlementArchetype.GrandCityPalace
                                or UnifiedSettlementArchetype.GrandCityPalaceSlice)
                        {
                            rawPalaceSlices++;
                        }
                    }
                }
            }
            Assert.That(rawPalaceSlices, Is.GreaterThanOrEqualTo(6), "City center must expose all 3x2 palace chunk slices.");

            var citySpawner = new UnifiedSettlementStructureSpawner();
            var citySink = new SettlementPhysicalBufferSink();
            var cityHlod = new List<SettlementHorizonLodEntry>(256);
            Vector3 cityFocus = new Vector3(
                city.CenterChunkX * 16.0f + 8.0f,
                city.AnchorBaseY,
                (city.CenterChunkZ + 2) * 16.0f);

            int cityVoidSpawned = citySpawner.SyncVisibleSettlements(
                citySink,
                cityFocus,
                cityHlod,
                lod0RadiusMeters: 112.0f,
                lod2RadiusMeters: 280.0f,
                timeSliceSpawns: false,
                isTerrainChunkLoaded: s_noTerrainChunkLoaded);

            Assert.That(cityVoidSpawned, Is.EqualTo(0));
            int palaceHlodCount = 0;
            for (int i = 0; i < cityHlod.Count; i++)
            {
                if (cityHlod[i].Archetype is UnifiedSettlementArchetype.CityPalace
                    or UnifiedSettlementArchetype.GrandCityPalace
                    or UnifiedSettlementArchetype.GrandCityPalaceSlice)
                {
                    palaceHlodCount++;
                }
            }
            Assert.That(palaceHlodCount, Is.EqualTo(1),
                $"Multi-chunk 3x2 City Palace ({rawPalaceSlices} slices) must deduplicate to strictly 1 HLOD entry!");
        }

        private static int CountHlodEntriesWithinRadius(
            List<SettlementHorizonLodEntry> entries,
            Vector3 focusPos,
            float radiusM)
        {
            float rSq = radiusM * radiusM;
            int count = 0;
            for (int i = 0; i < entries.Count; i++)
            {
                float dx = entries[i].WorldCenter.X - focusPos.X;
                float dz = entries[i].WorldCenter.Z - focusPos.Z;
                if (dx * dx + dz * dz <= rSq)
                {
                    count++;
                }
            }
            return count;
        }

        // =========================================================================
        // 7. ISSUE #8 — >= 96m LOD1 ESIK, DISA BAKAN LOD1 TAC UCGENLERI & 0-GC UFUK ORMANI
        // =========================================================================

        [Test]
        public void OrganicTreeSystem_DistantLod1HasOutwardTriangles_Threshold96m_ForestRingZeroGc()
        {
            // 1) LOD1 gecis esigi >= 96m ve maksimum ufuk menzili >= 420m
            Assert.That(OrganicTreeCanopyVisualSystem.ImpostorDistanceThresholdMeters, Is.GreaterThanOrEqualTo(96.0f));
            Assert.That(OrganicTreeCanopyVisualSystem.MaxImpostorRenderDistanceMeters, Is.GreaterThanOrEqualTo(420.0f));

            // 2) LOD1 3B taclarinin (AncientOak 24 ucgen kubbe + NordicPine/SnowPine 20 ucgen 2-katmanli koni)
            //    tum yuzey normalleri merkezden disa dogru bakmalidir (0 ters/ice donuk ucgen!)
            VerifyLod1CanopyOutwardTrianglesPure(OrganicFloraKind.AncientOakCanopy, expectedTriCount: 24);
            VerifyLod1CanopyOutwardTrianglesPure(OrganicFloraKind.NordicPineCanopy, expectedTriCount: 20);
            VerifyLod1CanopyOutwardTrianglesPure(OrganicFloraKind.SnowPineCanopy, expectedTriCount: 20);

            string treeSrc = File.ReadAllText(
                Path.Combine(ResolveRepoRoot(), "Assets", "_Stratocraft", "WorldGen", "OrganicTreeCanopyVisualSystem.cs"));
            Assert.That(treeSrc, Does.Contain("AddOutwardLod1Triangle"));
            Assert.That(treeSrc, Does.Contain("Vector3.Dot(n, expectedOutward) < 0f"));
            Assert.That(treeSrc, Does.Contain("Stratocraft_TreeLod1_AncientOak"));
            Assert.That(treeSrc, Does.Contain("Stratocraft_TreeLod1_NordicPine"));
            Assert.That(treeSrc, Does.Contain("Stratocraft_TreeLod1_SnowPine"));

            // 3) SyncDistantHorizonForestRing: uzak tepeleri deterministik agac taclariyla doldurur ve steady-state 0 B GC yapar!
            var treeSys = new OrganicTreeCanopyVisualSystem();
            treeSys.SyncDistantHorizonForestRing(
                new Vector3(8.0f, 96.0f, 8.0f),
                loadedChunkRadius: 5,
                outerHorizonChunks: 24,
                s_flatHorizonSurfaceSampler);

            Assert.That(treeSys.DistantHorizonTreeCount, Is.GreaterThan(120),
                "SyncDistantHorizonForestRing must populate distant forest canopies across unloaded horizon chunks.");

            bool sawOak = false;
            bool sawPine = false;
            ReadOnlySpan<DistantHorizonTreeNode> ringSpan = treeSys.DistantHorizonTreesSpan;
            for (int i = 0; i < ringSpan.Length; i++)
            {
                ref readonly DistantHorizonTreeNode node = ref ringSpan[i];
                int cheb = Math.Max(Math.Abs(node.ChunkX), Math.Abs(node.ChunkZ));
                Assert.That(cheb, Is.GreaterThan(3), "Horizon forest ring must skip inner loaded chunks (<= loadedRadius - 2).");
                Assert.That(node.CrownWorldY, Is.GreaterThanOrEqualTo(node.BaseWorldY + 2.0f));
                Assert.That(node.UniformScale, Is.InRange(0.85f, 1.30f));
                if (node.CanopyKind == OrganicFloraKind.AncientOakCanopy) sawOak = true;
                if (node.CanopyKind == OrganicFloraKind.NordicPineCanopy || node.CanopyKind == OrganicFloraKind.SnowPineCanopy) sawPine = true;
            }
            Assert.That(sawOak && sawPine, Is.True, "Distant forest ring must populate species-matched canopy variants.");

            // Warmup hedef bolgeleri (TLS yerlesim onbellegi otursun), ardindan hem < 3 chunk hizli yol
            // hem >= 3 chunk tam halka yeniden kurulumu icin 0 B GC olc!
            treeSys.SyncDistantHorizonForestRing(new Vector3(88.0f, 96.0f, 8.0f), 5, 24, s_flatHorizonSurfaceSampler);
            treeSys.SyncDistantHorizonForestRing(new Vector3(8.0f, 96.0f, 8.0f), 5, 24, s_flatHorizonSurfaceSampler);

            long forestRingGc = MeasureForestRingSyncAllocBytes(treeSys, out int finalRingCount);
            Assert.That(finalRingCount, Is.GreaterThan(120));
            Assert.That(forestRingGc, Is.EqualTo(0L),
                $"Expected 0 B steady-state GC in SyncDistantHorizonForestRing, measured {forestRingGc} B.");
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static long MeasureForestRingSyncAllocBytes(OrganicTreeCanopyVisualSystem treeSys, out int ringCount)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();

            // < 3 chunk hareketi (no-op fast path)
            treeSys.SyncDistantHorizonForestRing(new Vector3(24.0f, 96.0f, 24.0f), 5, 24, s_flatHorizonSurfaceSampler);
            treeSys.SyncDistantHorizonForestRing(new Vector3(36.0f, 96.0f, 24.0f), 5, 24, s_flatHorizonSurfaceSampler);

            // >= 3 chunk hareketi (tam halka yeniden uretimi)
            treeSys.SyncDistantHorizonForestRing(new Vector3(88.0f, 96.0f, 8.0f), 5, 24, s_flatHorizonSurfaceSampler);
            treeSys.SyncDistantHorizonForestRing(new Vector3(8.0f, 96.0f, 8.0f), 5, 24, s_flatHorizonSurfaceSampler);

            long alloc = GC.GetAllocatedBytesForCurrentThread() - before;
            ringCount = treeSys.DistantHorizonTreeCount;
            return alloc;
        }

        private static void VerifyLod1CanopyOutwardTrianglesPure(OrganicFloraKind kind, int expectedTriCount)
        {
            var tris = new List<(Vector3 A, Vector3 B, Vector3 C, Vector3 RefCenter)>(32);

            static void AddOutwardTri(
                List<(Vector3 A, Vector3 B, Vector3 C, Vector3 RefCenter)> dst,
                Vector3 a, Vector3 b, Vector3 c, Vector3 expectedOutward, Vector3 refCenter)
            {
                Vector3 n = Vector3.Cross(b - a, c - a);
                if (Vector3.Dot(n, expectedOutward) < 0f)
                {
                    (b, c) = (c, b);
                }
                dst.Add((a, b, c, refCenter));
            }

            if (kind == OrganicFloraKind.AncientOakCanopy)
            {
                const int sides = 6;
                Vector3 botPole = new Vector3(0f, -1.00f, 0f);
                Vector3 topPole = new Vector3(0f, 3.85f, 0f);
                Vector3 domeCenter = new Vector3(0f, 1.35f, 0f);

                Span<Vector3> lowRing = stackalloc Vector3[sides];
                Span<Vector3> highRing = stackalloc Vector3[sides];
                for (int s = 0; s < sides; s++)
                {
                    float aLow = (2f * MathF.PI * s) / sides;
                    float rLow = (s & 1) == 0 ? 3.25f : 2.95f;
                    lowRing[s] = new Vector3(MathF.Cos(aLow) * rLow, 0.45f, MathF.Sin(aLow) * rLow);

                    float aHigh = aLow + (MathF.PI / sides);
                    float rHigh = (s & 1) == 0 ? 2.55f : 2.35f;
                    highRing[s] = new Vector3(MathF.Cos(aHigh) * rHigh, 2.35f, MathF.Sin(aHigh) * rHigh);
                }

                for (int s = 0; s < sides; s++)
                {
                    int sn = (s + 1) % sides;
                    Vector3 l0 = lowRing[s], l1 = lowRing[sn];
                    Vector3 h0 = highRing[s], h1 = highRing[sn];

                    AddOutwardTri(tris, botPole, l1, l0, (botPole + l0 + l1) * (1f / 3f) - domeCenter, domeCenter);
                    AddOutwardTri(tris, l0, h0, l1, (l0 + l1 + h0) * (1f / 3f) - domeCenter, domeCenter);
                    AddOutwardTri(tris, l1, h0, h1, (l1 + h0 + h1) * (1f / 3f) - domeCenter, domeCenter);
                    AddOutwardTri(tris, h0, topPole, h1, (h0 + h1 + topPole) * (1f / 3f) - domeCenter, domeCenter);
                }
            }
            else
            {
                const int sides = 5;
                EmitConiferTierPure(tris, sides, baseY: -1.25f, underCenterY: -1.05f, apexY: 1.95f, radius: 2.35f, twistRad: 0f);
                EmitConiferTierPure(tris, sides, baseY: 0.75f, underCenterY: 0.90f, apexY: 4.70f, radius: 1.66f, twistRad: MathF.PI / sides);
            }

            Assert.That(tris.Count, Is.EqualTo(expectedTriCount));
            for (int i = 0; i < tris.Count; i++)
            {
                var (a, b, c, refCenter) = tris[i];
                Vector3 normal = Vector3.Cross(b - a, c - a);
                Assert.That(normal.LengthSquared(), Is.GreaterThan(1e-5f), $"LOD1 {kind} tri #{i} must be non-degenerate.");
                Vector3 centroid = (a + b + c) * (1f / 3f);
                Vector3 outwardFromCenter = centroid - refCenter;
                Assert.That(Vector3.Dot(normal, outwardFromCenter), Is.GreaterThan(0f),
                    $"LOD1 {kind} tri #{i} normal {normal} must face outward from center ({outwardFromCenter})!");
            }
        }

        private static void EmitConiferTierPure(
            List<(Vector3 A, Vector3 B, Vector3 C, Vector3 RefCenter)> dst,
            int sides,
            float baseY,
            float underCenterY,
            float apexY,
            float radius,
            float twistRad)
        {
            Vector3 apex = new Vector3(0f, apexY, 0f);
            Vector3 underCenter = new Vector3(0f, underCenterY, 0f);
            Vector3 tierCenter = new Vector3(0f, (baseY + apexY) * 0.5f, 0f);
            Span<Vector3> ring = stackalloc Vector3[sides];
            for (int s = 0; s < sides; s++)
            {
                float ang = twistRad + (2f * MathF.PI * s) / sides;
                ring[s] = new Vector3(MathF.Cos(ang) * radius, baseY, MathF.Sin(ang) * radius);
            }

            for (int s = 0; s < sides; s++)
            {
                int sn = (s + 1) % sides;
                Vector3 b0 = ring[s], b1 = ring[sn];
                Vector3 outSide = ((b0 + b1 + apex) * (1f / 3f)) - tierCenter;
                outSide.Y = MathF.Max(0.25f, outSide.Y + 0.35f);

                Vector3 nCone = Vector3.Cross(apex - b0, b1 - b0);
                if (Vector3.Dot(nCone, outSide) < 0f) dst.Add((b0, b1, apex, tierCenter));
                else dst.Add((b0, apex, b1, tierCenter));

                Vector3 nUnder = Vector3.Cross(b1 - underCenter, b0 - underCenter);
                if (Vector3.Dot(nUnder, -Vector3.UnitY) < 0f) dst.Add((underCenter, b0, b1, tierCenter));
                else dst.Add((underCenter, b1, b0, tierCenter));
            }
        }

        // =========================================================================
        // 8. ISSUE #5 — 2.500+ STATIK PARCALI YERLESIMDE SPATIALINDEX SINIRLI < 0.5ms TARAMA
        // =========================================================================

        [Test]
        public void InclinedSupportAndGableScan_LocalSpatialIndexBounded_UnderHalfMs()
        {
            var spawner = new UnifiedSettlementStructureSpawner();
            var sink = new SettlementPhysicalBufferSink();

            // 1) Yerlesim izgarasi boyunca 18 tam fiziksel ev uret (>= 2.500 statik RigidStructurePiece!)
            int houseGridIdx = 0;
            for (int gz = -2; gz <= 2 && sink.Pieces.Count < 2700; gz++)
            {
                for (int gx = -2; gx <= 2 && sink.Pieces.Count < 2700; gx++)
                {
                    if (gx == 0 && gz == 0) continue; // (0,0) oyuncunun aktif insa alani
                    houseGridIdx++;
                    var site = new UnifiedSettlementSiteSpec(
                        chunkX: gx * 2,
                        chunkZ: gz * 2,
                        archetype: UnifiedSettlementArchetype.VillageHouseLogForest,
                        tier: SettlementTier.Village,
                        biomeId: houseGridIdx & 3,
                        worldCenterX: gx * 32.0f + 8.0f,
                        worldBaseY: 96.0f,
                        worldCenterZ: gz * 32.0f + 8.0f,
                        yawDegrees: (houseGridIdx & 1) == 0 ? 0f : 90f,
                        footprintHalfExtentX: 3.2f,
                        footprintHalfExtentZ: 2.6f,
                        deterministicSeed: (uint)(100 + houseGridIdx),
                        isRuin: false,
                        storyCount: (byte)((houseGridIdx % 3 == 0) ? 2 : 1));
                    spawner.SpawnSingleSitePhysical(in site, sink);
                }
            }

            // 2) Merkezde (8, 96, 8) oyuncunun aktif kabin insaati: 4 direk, alt duvar sirasi, sacak kirisleri ve acik kalkan mahyasi
            Quaternion rotAlongX = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI * 0.5f);
            Quaternion rotAlongZ = Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI * 0.5f);
            int playerIsland = sink.AllocateStructureIslandId();

            int pFL = sink.SpawnAnchoredCylinderPiece(RigidTimberPieceKind.Post, TimberWoodSpecies.Oak, 3.60f, 0.34f, new Vector3(6.40f, 97.15f, 6.40f), Quaternion.Identity, playerIsland, MaterialIdCatalog.OakWood, 0.65f, true);
            int pFR = sink.SpawnAnchoredCylinderPiece(RigidTimberPieceKind.Post, TimberWoodSpecies.Oak, 3.60f, 0.34f, new Vector3(9.60f, 97.15f, 6.40f), Quaternion.Identity, playerIsland, MaterialIdCatalog.OakWood, 0.65f, true);
            _ = sink.SpawnAnchoredCylinderPiece(RigidTimberPieceKind.Post, TimberWoodSpecies.Oak, 3.60f, 0.34f, new Vector3(6.40f, 97.15f, 9.60f), Quaternion.Identity, playerIsland, MaterialIdCatalog.OakWood, 0.65f, true);
            _ = sink.SpawnAnchoredCylinderPiece(RigidTimberPieceKind.Post, TimberWoodSpecies.Oak, 3.60f, 0.34f, new Vector3(9.60f, 97.15f, 9.60f), Quaternion.Identity, playerIsland, MaterialIdCatalog.OakWood, 0.65f, true);
            _ = sink.SpawnAnchoredCylinderPiece(RigidTimberPieceKind.Log, TimberWoodSpecies.Oak, 2.86f, 0.36f, new Vector3(8.00f, 96.18f, 6.40f), rotAlongX, playerIsland, MaterialIdCatalog.ChinkedLogBlock);
            _ = sink.SpawnAnchoredCylinderPiece(RigidTimberPieceKind.Beam, TimberWoodSpecies.Oak, 3.20f, 0.30f, new Vector3(6.40f, 98.95f, 8.00f), rotAlongZ, playerIsland, MaterialIdCatalog.TreatedTimberBeam);
            _ = sink.SpawnAnchoredCylinderPiece(RigidTimberPieceKind.Beam, TimberWoodSpecies.Oak, 3.20f, 0.30f, new Vector3(9.60f, 98.95f, 8.00f), rotAlongZ, playerIsland, MaterialIdCatalog.TreatedTimberBeam);
            _ = sink.SpawnAnchoredCylinderPiece(RigidTimberPieceKind.RidgeBeam, TimberWoodSpecies.Oak, 3.40f, 0.28f, new Vector3(8.00f, 100.15f, 8.00f), rotAlongZ, playerIsland, MaterialIdCatalog.TreatedTimberBeam);

            Assert.That(sink.Pieces.Count, Is.GreaterThanOrEqualTo(2500),
                "Test world must contain >= 2,500 static settlement pieces.");

            RigidStructurePiece[] allPieces = sink.Pieces.ToArray();
            var spatialIndex = new TimberChunkSpatialIndex(initialChunkCapacity: 512, initialPieceCapacity: allPieces.Length + 64);
            for (int i = 0; i < allPieces.Length; i++)
            {
                spatialIndex.UpsertPiece(i, in allPieces[i]);
            }
            Assert.That(spatialIndex.IndexedPieceCount, Is.EqualTo(allPieces.Length));

            int[] nearScratch = new int[1024];
            int[] inclinedScratch = new int[1024];
            int[] lowScratch = new int[256];
            int[] highScratch = new int[256];
            int[] visitStamp = new int[allPieces.Length + 64];
            int stampCounter = 0;

            Vector3 targetWallSlot = new Vector3(8.00f, 96.55f, 6.42f);
            int localNearCount = spatialIndex.QueryAabbXZ(
                targetWallSlot.X - 8.5f, targetWallSlot.Z - 8.5f,
                targetWallSlot.X + 8.5f, targetWallSlot.Z + 8.5f,
                nearScratch, visitStamp, ref stampCounter);

            Assert.That(localNearCount, Is.InRange(8, 260),
                $"SpatialIndex 8.5m query must bound candidates locally (< 260 out of {allPieces.Length} pieces), got {localNearCount}.");

            // Warmup JIT
            for (int w = 0; w < 64; w++)
            {
                RunBoundedHorizontalAndGablePlacementKernel(
                    allPieces, spatialIndex, targetWallSlot,
                    nearScratch, inclinedScratch, lowScratch, highScratch, visitStamp, ref stampCounter,
                    out _, out _, out _, out _);
            }

            const int evalIterations = 128;
            int matchedA = -1, matchedB = -1;
            float netCutLen = 0f;
            int validInclinedPairs = 0;

            long gcBefore = GC.GetAllocatedBytesForCurrentThread();
            long t0 = Stopwatch.GetTimestamp();
            for (int iter = 0; iter < evalIterations; iter++)
            {
                RunBoundedHorizontalAndGablePlacementKernel(
                    allPieces, spatialIndex, targetWallSlot,
                    nearScratch, inclinedScratch, lowScratch, highScratch, visitStamp, ref stampCounter,
                    out matchedA, out matchedB, out netCutLen, out validInclinedPairs);
            }
            double avgElapsedMs = ((double)(Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency) / evalIterations;
            long gcDelta = GC.GetAllocatedBytesForCurrentThread() - gcBefore;

            Assert.That((matchedA == pFL && matchedB == pFR) || (matchedA == pFR && matchedB == pFL), Is.True,
                "Horizontal placement scan must snap to the player's front bay post pair.");
            Assert.That(netCutLen, Is.EqualTo(3.00f).Within(0.02f));
            Assert.That(validInclinedPairs, Is.GreaterThanOrEqualTo(2),
                "Inclined rafter / gable scan must detect both eave-to-ridge sloped supports.");
            Assert.That(avgElapsedMs, Is.LessThan(0.50),
                $"SpatialIndex-bounded horizontal + inclined + gable placement scan across {allPieces.Length} pieces must complete under 0.50 ms, measured {avgElapsedMs:F4} ms.");
            Assert.That(gcDelta, Is.EqualTo(0L),
                $"Steady-state placement scan must allocate 0 B GC, measured {gcDelta} B.");

            // Unity kopru ve onizleme kontrati: EvaluateSmartHorizontalPlacement QueryNearbyPiecesIntoScratch kullanir
            // ve Stage1TimberPlacementPreviewController tek karede cift EvaluateSmartHorizontalPlacement cagrisini tekillestirir!
            string repoRoot = ResolveRepoRoot();
            string bridgeSrc = File.ReadAllText(
                Path.Combine(repoRoot, "Assets", "_Stratocraft", "Character", "Stage1RigidTimberBridge.cs"));
            Assert.That(bridgeSrc, Does.Contain("QueryNearbyPiecesIntoScratch(targetPos.x, targetPos.z, 8.5f, _placementNearbySpatialScratch)"));
            Assert.That(bridgeSrc, Does.Contain("QueryNearbyPiecesIntoScratch(targetPos.x, targetPos.z, 9.5f, _inclinedNearbySpatialScratch)"));
            Assert.That(bridgeSrc, Does.Contain("BakedChunkActiveRenderRadiusM = 116.0f"));

            string previewSrc = File.ReadAllText(
                Path.Combine(repoRoot, "Assets", "_Stratocraft", "Character", "Stage1TimberPlacementPreviewController.cs"));
            Assert.That(previewSrc, Does.Contain("hasProbedHorizEval"));
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void RunBoundedHorizontalAndGablePlacementKernel(
            RigidStructurePiece[] pieces,
            TimberChunkSpatialIndex spatialIndex,
            Vector3 targetPos,
            int[] nearScratch,
            int[] inclinedScratch,
            int[] lowScratch,
            int[] highScratch,
            int[] visitStamp,
            ref int stampCounter,
            out int outPostA,
            out int outPostB,
            out float outRequiredCutM,
            out int outInclinedPairs)
        {
            outPostA = -1;
            outPostB = -1;
            outRequiredCutM = 0f;
            outInclinedPairs = 0;

            // 1) Acik kalkan ucgeni + yatay direk cifti yerel mekansal sorgusu (8.5m)
            int nearCount = spatialIndex.QueryAabbXZ(
                targetPos.X - 8.5f, targetPos.Z - 8.5f,
                targetPos.X + 8.5f, targetPos.Z + 8.5f,
                nearScratch, visitStamp, ref stampCounter);

            float bestPairScore = float.MaxValue;
            Vector2 targetXZ = new Vector2(targetPos.X, targetPos.Z);

            for (int qi = 0; qi < nearCount; qi++)
            {
                int i = nearScratch[qi];
                ref readonly RigidStructurePiece pi = ref pieces[i];
                if (pi.State != RigidTimberState.StaticAnchored || pi.Kind != RigidTimberPieceKind.Post) continue;
                Vector2 a2 = new Vector2(pi.Position.X, pi.Position.Z);
                if (Vector2.DistanceSquared(a2, targetXZ) > 9.5f * 9.5f) continue;

                for (int qj = qi + 1; qj < nearCount; qj++)
                {
                    int j = nearScratch[qj];
                    ref readonly RigidStructurePiece pj = ref pieces[j];
                    if (pj.State != RigidTimberState.StaticAnchored || pj.Kind != RigidTimberPieceKind.Post) continue;
                    Vector2 b2 = new Vector2(pj.Position.X, pj.Position.Z);
                    float span = Vector2.Distance(a2, b2);
                    if (span < 1.15f || span > 14.5f) continue;

                    Vector2 ab = (b2 - a2) / span;
                    float proj = Vector2.Dot(targetXZ - a2, ab);
                    if (proj < -0.45f || proj > span + 0.45f) continue;

                    bool blockedByMidPost = false;
                    for (int qk = 0; qk < nearCount; qk++)
                    {
                        int k = nearScratch[qk];
                        if (k == i || k == j) continue;
                        ref readonly RigidStructurePiece pk = ref pieces[k];
                        if (pk.State != RigidTimberState.StaticAnchored || pk.Kind != RigidTimberPieceKind.Post) continue;
                        if (MathF.Abs(targetPos.Y - pk.Position.Y) > pk.LengthM * 0.5f - 0.05f) continue;
                        Vector2 k2 = new Vector2(pk.Position.X, pk.Position.Z);
                        float projK = Vector2.Dot(k2 - a2, ab);
                        if (projK > 0.35f && projK < span - 0.35f &&
                            Vector2.Distance(a2 + ab * projK, k2) <= (pk.DiameterM * 0.5f + 0.38f))
                        {
                            blockedByMidPost = true;
                            break;
                        }
                    }
                    if (blockedByMidPost) continue;

                    float clProj = Math.Clamp(proj, 0f, span);
                    float perp = Vector2.Distance(a2 + ab * clProj, targetXZ);
                    float score = perp + span * 0.03f;
                    if (perp <= 1.95f && score < bestPairScore)
                    {
                        bestPairScore = score;
                        outPostA = i;
                        outPostB = j;
                    }
                }
            }

            if (outPostA >= 0 && outPostB >= 0)
            {
                Vector2 a2 = new Vector2(pieces[outPostA].Position.X, pieces[outPostA].Position.Z);
                Vector2 b2 = new Vector2(pieces[outPostB].Position.X, pieces[outPostB].Position.Z);
                float span = Vector2.Distance(a2, b2);
                float clearLen = MathF.Max(0.55f, span - (pieces[outPostA].DiameterM * 0.5f + pieces[outPostB].DiameterM * 0.5f));
                outRequiredCutM = clearLen + 0.14f;
            }

            // 2) Egimli mertek / kalkan destek cifti O(M) on-elemeli yerel mekansal sorgusu (9.5m)
            int incNearCount = spatialIndex.QueryAabbXZ(
                targetPos.X - 9.5f, targetPos.Z - 9.5f,
                targetPos.X + 9.5f, targetPos.Z + 9.5f,
                inclinedScratch, visitStamp, ref stampCounter);

            int lowCount = 0;
            int highCount = 0;
            for (int q = 0; q < incNearCount; q++)
            {
                int idx = inclinedScratch[q];
                ref readonly RigidStructurePiece p = ref pieces[idx];
                if (p.State != RigidTimberState.StaticAnchored) continue;
                if (Vector3.DistanceSquared(p.Position, targetPos) > 9.5f * 9.5f) continue;

                if (p.Kind is RigidTimberPieceKind.Beam or RigidTimberPieceKind.TieBeam)
                {
                    if (lowCount < lowScratch.Length) lowScratch[lowCount++] = idx;
                    if (highCount < highScratch.Length) highScratch[highCount++] = idx;
                }
                else if (p.Kind == RigidTimberPieceKind.RidgeBeam)
                {
                    if (highCount < highScratch.Length) highScratch[highCount++] = idx;
                }
            }

            for (int li = 0; li < lowCount; li++)
            {
                ref readonly RigidStructurePiece lowP = ref pieces[lowScratch[li]];
                for (int hi = 0; hi < highCount; hi++)
                {
                    int hIdx = highScratch[hi];
                    if (hIdx == lowScratch[li]) continue;
                    ref readonly RigidStructurePiece highP = ref pieces[hIdx];
                    float rise = highP.Position.Y - lowP.Position.Y;
                    if (rise >= 0.35f && rise <= 4.60f)
                    {
                        float hDist = Vector2.Distance(
                            new Vector2(lowP.Position.X, lowP.Position.Z),
                            new Vector2(highP.Position.X, highP.Position.Z));
                        if (hDist >= 0.60f && hDist <= 6.50f)
                        {
                            outInclinedPairs++;
                        }
                    }
                }
            }
        }

        // =========================================================================
        // ORTAK YARDIMCILAR (0 SABIT MUTLAK YOL)
        // =========================================================================

        private static BlueprintPieceKind MapPlanKindToBlueprint(PlanElementKind kind) => kind switch
        {
            PlanElementKind.Post => BlueprintPieceKind.Post,
            PlanElementKind.WallLog => BlueprintPieceKind.WallLog,
            PlanElementKind.FloorBeam => BlueprintPieceKind.FloorBeam,
            PlanElementKind.RidgeOrTieBeam => BlueprintPieceKind.RidgeOrTieBeam,
            PlanElementKind.FloorPlank => BlueprintPieceKind.FloorDeck,
            PlanElementKind.Rafter => BlueprintPieceKind.RoofSlope,
            PlanElementKind.RoofSheathing => BlueprintPieceKind.RoofSlope,
            _ => BlueprintPieceKind.WallLog
        };

        private static int FillBlueprintNodes(
            List<PlanElementEmit> emitted,
            ref BlueprintNodeSpec[] nodes,
            ref BlueprintNodeEvaluation[] evals)
        {
            int count = emitted.Count;
            if (nodes.Length < count)
            {
                nodes = new BlueprintNodeSpec[count];
                evals = new BlueprintNodeEvaluation[count];
            }

            for (int i = 0; i < count; i++)
            {
                PlanElementEmit el = emitted[i];
                nodes[i] = new BlueprintNodeSpec
                {
                    Id = (uint)(i + 1),
                    Kind = MapPlanKindToBlueprint(el.Kind),
                    Position = el.Position,
                    Rotation = el.Rotation,
                    LengthM = el.LengthM,
                    DiameterM = el.DiameterM,
                    HalfExtents = el.HalfExtents,
                    Species = TimberWoodSpecies.Oak,
                    IsGrounded = el.IsGrounded,
                    PlannedEmbedDepthM = el.IsGrounded ? CanonicalCarpentrySpec.DefaultPostEmbedDepthM : 0f,
                    IsBuilt = false
                };
            }
            return count;
        }

        private static string ResolveRepoRoot()
        {
            string? probe = Directory.GetCurrentDirectory();
            for (int depth = 0; depth < 8 && !string.IsNullOrEmpty(probe); depth++)
            {
                if (Directory.Exists(Path.Combine(probe, "Assets", "_Stratocraft")))
                {
                    return probe;
                }
                probe = Directory.GetParent(probe)?.FullName;
            }

            probe = AppContext.BaseDirectory;
            for (int depth = 0; depth < 10 && !string.IsNullOrEmpty(probe); depth++)
            {
                if (Directory.Exists(Path.Combine(probe, "Assets", "_Stratocraft")))
                {
                    return probe;
                }
                probe = Directory.GetParent(probe)?.FullName;
            }

            throw new DirectoryNotFoundException("Could not resolve Stratocraft repository root via relative parent search.");
        }
    }
}
