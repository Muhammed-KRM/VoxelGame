#nullable enable
using System;
using System.Collections.Generic;
using System.Numerics;
using NUnit.Framework;
using Stratocraft.Core.Construction;
using Stratocraft.Core.Structures;
using Stratocraft.Physics.RigidTimber;

namespace Stratocraft.StandaloneCoreTests
{
    /// <summary>
    /// Faz 3.2 (Paket 3A) Sozlesme Testleri:
    /// - Sutunsuz kurtbogazi canti evi: 0 duvar kose diregi (Post/L1_Post = 0) &amp; zemine oturan SillLog
    /// - Dis duvarlarda 0.30m kose cikintisi (+0.60m) ve X/Z yarim-sira (coursePitch * 0.5f) stagger
    /// - Kapi/pencere BuckFrame kasalari (>= 2.20m) &amp; uste boydan boya lento
    /// - Cok katli merdiven + 1x1 VerticalLadderHatch destegi
    /// - ReducedAemBondEvaluator yeni TimberJoineryKind (10..13) &amp; islak/kurlu harc dayanimi
    /// </summary>
    [TestFixture]
    public sealed class NotchedLogCabinContractTests
    {
        [Test]
        public void NotchedCabin_EmitsZeroWallCornerPosts_AndGroundsBaseSillLogs()
        {
            var flat = new FlatTerrainProbeSource(10.0f);
            var emitter = new NotchedLogCabinEmitter();
            var roofSolver = new ModularRoofFramingSolver();
            var roofResult = new ModularRoofFramingResult();

            var elements = new List<PlanElementEmit>(256);
            var zones = new List<PlanCoverageZoneSpec>(16);
            var openings = new List<PlanOpeningEmit>(16);
            var macroVolumes = new List<PlannerMacroVolume>(128);
            var dagEmits = new List<StructuredPlanEmit>(256);
            var dagEdges = new List<DagEdgePair>(512);
            var dag = new BlueprintDependencyDag();

            for (int stories = 1; stories <= 2; stories++)
            {
                var graph = new ModularBuildingPlanGraph();
                Assert.That(graph.TryAddRoomRectFullHeightToStory(stories - 1, new CellCoord(0, 0), new CellCoord(1, 1), in flat), Is.True);
                Assert.That(graph.TrySetBuildingSchool(BuildingSchoolPlanKind.LogCabinNotched), Is.True);
                if (stories >= 2)
                {
                    graph.AutoEnsureStairwellsForAllStories();
                }

                emitter.EmitModular(graph, roofSolver, roofResult, elements, zones, openings, macroVolumes, dagEmits, dagEdges);
                Assert.That(emitter.School, Is.EqualTo(BuildingSchoolPlanKind.LogCabinNotched));
                Assert.That(elements.Count, Is.GreaterThan(0));

                int postElementCount = 0;
                int stage1PostCount = 0;
                int groundSillLogCount = 0;
                int upperWallLogCount = 0;
                int nonGroundedBaseCourseCount = 0;

                // Her zemin duvar bolmesi icin en dusuk Y merkezine sahip WallLog sirasi taban esigidir (SillLog)
                var minYByBay = new Dictionary<int, float>(16);
                for (int i = 0; i < elements.Count; i++)
                {
                    PlanElementEmit el = elements[i];
                    if (el.Kind == PlanElementKind.Post) postElementCount++;
                    if (el.Stage == PlanBuildStage.Stage1_Posts) stage1PostCount++;

                    if (el.Kind == PlanElementKind.WallLog && el.StoryIndex == 0 && el.WallBayId > 0 && el.Stage == PlanBuildStage.Stage2_Walls)
                    {
                        if (!minYByBay.TryGetValue(el.WallBayId, out float curMin) || el.Position.Y < curMin)
                        {
                            minYByBay[el.WallBayId] = el.Position.Y;
                        }
                    }
                }

                for (int i = 0; i < elements.Count; i++)
                {
                    PlanElementEmit el = elements[i];
                    if (el.Kind != PlanElementKind.WallLog || el.Stage != PlanBuildStage.Stage2_Walls) continue;

                    if (el.StoryIndex == 0 && el.WallBayId > 0 && minYByBay.TryGetValue(el.WallBayId, out float baseY))
                    {
                        if (MathF.Abs(el.Position.Y - baseY) < 0.02f)
                        {
                            if (el.IsGrounded) groundSillLogCount++;
                            else nonGroundedBaseCourseCount++;
                        }
                    }
                    else if (el.StoryIndex > 0)
                    {
                        upperWallLogCount++;
                        Assert.That(el.IsGrounded, Is.False, "Upper-story wall logs must not be marked IsGrounded.");
                    }
                }

                int l1PostDagCount = 0;
                int l0FoundationPadCount = 0;
                for (int i = 0; i < dagEmits.Count; i++)
                {
                    if (dagEmits[i].Layer == DagLayer.L1_Post) l1PostDagCount++;
                    if (dagEmits[i].Layer == DagLayer.L0_FoundationPit) l0FoundationPadCount++;
                }

                Assert.That(postElementCount, Is.EqualTo(0), $"Notched cabin ({stories} story) must emit 0 Post elements.");
                Assert.That(stage1PostCount, Is.EqualTo(0), $"Notched cabin ({stories} story) must emit 0 Stage1_Posts elements.");
                Assert.That(l1PostDagCount, Is.EqualTo(0), $"Notched cabin ({stories} story) must emit 0 L1_Post DAG nodes.");
                Assert.That(l0FoundationPadCount, Is.GreaterThanOrEqualTo(4), "Ground bays must emit L0_FoundationPit leveling pads.");
                Assert.That(groundSillLogCount, Is.GreaterThanOrEqualTo(4), "All 4 ground bays must have grounded SillLogs.");
                Assert.That(nonGroundedBaseCourseCount, Is.EqualTo(0), "All ground-story base course SillLogs must have IsGrounded == true.");
                if (stories >= 2)
                {
                    Assert.That(upperWallLogCount, Is.GreaterThan(0), "2-story cabin must emit upper-story WallLogs.");
                }

                dag.BuildFromStructuredEmit(dagEmits.ToArray(), dagEdges.ToArray());
                Assert.That(dag.NodeCount, Is.EqualTo(dagEmits.Count));
                Assert.That(dag.ReadyDigCount, Is.EqualTo(l0FoundationPadCount), "All L0 foundation pads must start ReadyToDig.");
            }
        }

        [Test]
        public void NotchedCabin_Applies30CmCrownOverhang_AndHalfCourseXZStagger()
        {
            var graph = new ModularBuildingPlanGraph();
            var flat = new FlatTerrainProbeSource(10.0f);

            // 2x2 (3.20m x 3.20m) tek katli canti plani: her 4 dis duvar tek bay (SpanM = 3.20m)
            Assert.That(graph.TryAddRoomRectFullHeightToStory(0, new CellCoord(0, 0), new CellCoord(1, 1), in flat), Is.True);
            Assert.That(graph.TrySetBuildingSchool(BuildingSchoolPlanKind.LogCabinNotched), Is.True);
            Assert.That(graph.WallBays.Count, Is.EqualTo(4));

            // 1. bay'e kapi koy (BuckFrame + lintel testi icin), diger 3 bay duz solid duvar kalsin
            int doorBayId = -1;
            var axisXSolidBayIds = new HashSet<int>();
            var axisZSolidBayIds = new HashSet<int>();
            float refSpanM = 0f;

            for (int i = 0; i < graph.WallBays.Count; i++)
            {
                ModularWallBay bay = graph.WallBays[i];
                bool isAxisX = MathF.Abs(bay.LocalB.X - bay.LocalA.X) >= MathF.Abs(bay.LocalB.Y - bay.LocalA.Y);
                if (isAxisX && doorBayId < 0)
                {
                    doorBayId = bay.BayId;
                    Assert.That(graph.TrySetWallOpening(doorBayId, WallOpeningKind.Door), Is.True);
                }
            }

            // Re-scan WallBays after opening update
            for (int i = 0; i < graph.WallBays.Count; i++)
            {
                ModularWallBay bay = graph.WallBays[i];
                refSpanM = bay.SpanM;
                if (bay.Opening != WallOpeningKind.Solid) continue;
                bool isAxisX = MathF.Abs(bay.LocalB.X - bay.LocalA.X) >= MathF.Abs(bay.LocalB.Y - bay.LocalA.Y);
                if (isAxisX) axisXSolidBayIds.Add(bay.BayId);
                else axisZSolidBayIds.Add(bay.BayId);
            }

            Assert.That(axisXSolidBayIds.Count, Is.GreaterThanOrEqualTo(1));
            Assert.That(axisZSolidBayIds.Count, Is.GreaterThanOrEqualTo(1));

            var emitter = new NotchedLogCabinEmitter();
            var roofSolver = new ModularRoofFramingSolver();
            var roofResult = new ModularRoofFramingResult();
            var elements = new List<PlanElementEmit>(256);
            var zones = new List<PlanCoverageZoneSpec>(16);
            var openings = new List<PlanOpeningEmit>(16);
            var macroVolumes = new List<PlannerMacroVolume>(128);
            var dagEmits = new List<StructuredPlanEmit>(256);
            var dagEdges = new List<DagEdgePair>(512);

            emitter.EmitModular(graph, roofSolver, roofResult, elements, zones, openings, macroVolumes, dagEmits, dagEdges);

            float minFirstCourseX = float.MaxValue;
            float minFirstCourseZ = float.MaxValue;
            int xSolidLogCount = 0;
            int zSolidLogCount = 0;
            int doorBuckFrameCount = 0;
            int doorLintelLogCount = 0;

            for (int i = 0; i < elements.Count; i++)
            {
                PlanElementEmit el = elements[i];
                if (el.Stage != PlanBuildStage.Stage2_Walls) continue;

                if (el.Kind == PlanElementKind.FloorBeam && el.WallBayId == doorBayId)
                {
                    doorBuckFrameCount++;
                    Assert.That(el.LengthM, Is.GreaterThanOrEqualTo(2.20f), "Door BuckFrame must have >= 2.20m vertical height.");
                    continue;
                }

                if (el.Kind != PlanElementKind.WallLog) continue;

                if (axisXSolidBayIds.Contains(el.WallBayId))
                {
                    xSolidLogCount++;
                    Assert.That(el.LengthM, Is.GreaterThanOrEqualTo(refSpanM + 0.59f), "Exterior X logs must include 2 * 0.30m crown overhang.");
                    if (el.Position.Y < minFirstCourseX) minFirstCourseX = el.Position.Y;
                }
                else if (axisZSolidBayIds.Contains(el.WallBayId))
                {
                    zSolidLogCount++;
                    Assert.That(el.LengthM, Is.GreaterThanOrEqualTo(refSpanM + 0.59f), "Exterior Z logs must include 2 * 0.30m crown overhang.");
                    if (el.Position.Y < minFirstCourseZ) minFirstCourseZ = el.Position.Y;
                }
                else if (el.WallBayId == doorBayId && el.LengthM >= refSpanM + 0.59f)
                {
                    doorLintelLogCount++;
                }
            }

            Assert.That(xSolidLogCount, Is.GreaterThan(0));
            Assert.That(zSolidLogCount, Is.GreaterThan(0));
            Assert.That(doorBuckFrameCount, Is.EqualTo(2), "Door bay must emit left & right vertical BuckFrame casings.");
            Assert.That(doorLintelLogCount, Is.GreaterThanOrEqualTo(1), "Full-length notched lintel log must continue above door opening.");

            float expectedStagger = CanonicalCarpentrySpec.WallCoursePitchM * 0.5f;
            float actualDeltaY = minFirstCourseZ - minFirstCourseX;
            Assert.That(actualDeltaY, Is.EqualTo(expectedStagger).Within(0.01f),
                "Z-axis wall courses must be staggered half a course (~coursePitch * 0.5f) above X-axis wall courses.");
        }

        [Test]
        public void NotchedCabin_SupportsMultiStoryStairsAndVerticalLadderHatch()
        {
            var graph = new ModularBuildingPlanGraph();
            var flat = new FlatTerrainProbeSource(10.0f);

            // Kanat A: 2x2 2-katli ana govde (1x2 Staircase13Step alir)
            Assert.That(graph.TryAddRoomRectFullHeightToStory(1, new CellCoord(0, 0), new CellCoord(1, 1), in flat), Is.True);
            // Kanat B: Ayrik 1x1 2-katli kule (1x1 VerticalLadderHatch alir)
            Assert.That(graph.TryAddRoomRectFullHeightToStory(1, new CellCoord(4, 0), new CellCoord(5, 1), in flat), Is.True);
            for (int s = 1; s >= 0; s--)
            {
                Assert.That(graph.TryEraseCellOrEdge(s, new CellCoord(5, 0), -1, in flat), Is.True);
                Assert.That(graph.TryEraseCellOrEdge(s, new CellCoord(4, 1), -1, in flat), Is.True);
                Assert.That(graph.TryEraseCellOrEdge(s, new CellCoord(5, 1), -1, in flat), Is.True);
            }

            graph.AutoEnsureStairwellsForAllStories();
            Assert.That(graph.TrySetBuildingSchool(BuildingSchoolPlanKind.LogCabinNotched), Is.True);

            var emitter = new NotchedLogCabinEmitter();
            var roofSolver = new ModularRoofFramingSolver();
            var roofResult = new ModularRoofFramingResult();
            var elements = new List<PlanElementEmit>(512);
            var zones = new List<PlanCoverageZoneSpec>(32);
            var openings = new List<PlanOpeningEmit>(16);
            var macroVolumes = new List<PlannerMacroVolume>(256);
            var dagEmits = new List<StructuredPlanEmit>(512);
            var dagEdges = new List<DagEdgePair>(1024);

            emitter.EmitModular(graph, roofSolver, roofResult, elements, zones, openings, macroVolumes, dagEmits, dagEdges);

            int ladderRungCount = 0;
            int ladderRailCount = 0;
            int postCount = 0;
            int stairStringerOrBeamCount = 0;

            for (int i = 0; i < elements.Count; i++)
            {
                PlanElementEmit e = elements[i];
                if (e.Kind == PlanElementKind.Post) postCount++;
                else if (e.Kind == PlanElementKind.VerticalLadderHatch) ladderRungCount++;
                else if (e.Kind == PlanElementKind.FloorBeam && e.Stage == PlanBuildStage.Stage3_BeamsAndFloor)
                {
                    if (e.DiameterM < 0.14f) ladderRailCount++;
                    else stairStringerOrBeamCount++;
                }
            }

            Assert.That(postCount, Is.EqualTo(0), "Multi-story notched cabin must not emit wall corner posts.");
            Assert.That(ladderRailCount, Is.EqualTo(2), "1x1 detached tower must emit 2 vertical ladder side rails.");
            Assert.That(ladderRungCount, Is.GreaterThanOrEqualTo(9), "1x1 detached tower must emit >= 9 VerticalLadderHatch rungs.");
            Assert.That(stairStringerOrBeamCount, Is.GreaterThan(0), "2x2 main wing must emit floor beams and 13-step stair stringers.");
        }

        [Test]
        public void ReducedAem_WetMortarWeakensBondStrength_VsCuredMortar()
        {
            RigidStructurePiece blockA = RigidStructurePiece.Create(
                pieceId: 201,
                kind: RigidTimberPieceKind.MasonryBlock,
                species: TimberWoodSpecies.Oak,
                lengthM: 0.60f,
                diameterM: 0.30f,
                position: new Vector3(0f, 0.25f, 0f),
                rotation: Quaternion.Identity,
                initialState: RigidTimberState.StaticAnchored,
                notchFlags: TimberJoineryKind.MortarBonded);

            RigidStructurePiece blockB = RigidStructurePiece.Create(
                pieceId: 202,
                kind: RigidTimberPieceKind.MasonryBlock,
                species: TimberWoodSpecies.Oak,
                lengthM: 0.60f,
                diameterM: 0.30f,
                position: new Vector3(0f, 0.75f, 0f),
                rotation: Quaternion.Identity,
                initialState: RigidTimberState.DynamicActive,
                notchFlags: TimberJoineryKind.MortarBonded);

            CornerBond4Interface wetBond = ReducedAemBondEvaluator.CreateInterface(
                bondId: 1,
                in blockA,
                in blockB,
                contactCenterWorld: new Vector3(0f, 0.50f, 0f),
                contactNormalWorld: Vector3.UnitY,
                halfWidthA: 0.15f,
                halfWidthB: 0.15f,
                joinery: TimberJoineryKind.MortarBonded);

            CornerBond4Interface curedBond = wetBond;

            // Kurlu harcin (cure = 1.0) tek kose cekme kapasitesinin %60'ini uyguluyoruz:
            // Islak harcta (cure = 0.05 -> ~%35.6 olcek) kirilmali, tam kurlu harcta (%100 olcek) saglam kalmali!
            JoineryStrengthSpec mortarSpec = ReducedAemBondEvaluator.GetJoinerySpec(TimberJoineryKind.MortarBonded);
            float cornerArea = MathF.Max(0.005f, wetBond.ContactAreaM2 * 0.25f);
            float fullCornerTensileN = mortarSpec.TensileStrengthPa * cornerArea;
            float dt = 1.0f / 240.0f;
            float testForceN = fullCornerTensileN * 0.60f;
            float lambdaN = testForceN * dt * dt;

            wetBond.LambdaN0 = lambdaN;
            curedBond.LambdaN0 = lambdaN;

            bool wetBroke = ReducedAemBondEvaluator.EvaluateAndFractureCorners(
                ref wetBond, dt, islandId: 1, currentTick: 100, traceSink: null, cureRatio01: 0.05f);
            bool curedBroke = ReducedAemBondEvaluator.EvaluateAndFractureCorners(
                ref curedBond, dt, islandId: 1, currentTick: 100, traceSink: null, cureRatio01: 1.0f);

            Assert.That(wetBroke, Is.True, "Wet mortar (cureRatio01 = 0.05) must fracture under 60% cured load.");
            Assert.That(wetBond.CornerBrokenMask, Is.Not.EqualTo(0));
            Assert.That(curedBroke, Is.False, "Fully cured mortar (cureRatio01 = 1.0) must hold under 60% cured load.");
            Assert.That(curedBond.CornerBrokenMask, Is.EqualTo(0));

            // Yeni ekol eklem turleri ve bayraklarinin dogrulamasi
            JoineryStrengthSpec dryStone = ReducedAemBondEvaluator.GetJoinerySpec(TimberJoineryKind.DryStoneInterlock);
            JoineryStrengthSpec keystone = ReducedAemBondEvaluator.GetJoinerySpec(TimberJoineryKind.KeystoneLock);
            JoineryStrengthSpec concrete = ReducedAemBondEvaluator.GetJoinerySpec(TimberJoineryKind.ConcreteMonolithicPour);
            JoineryStrengthSpec bolt = ReducedAemBondEvaluator.GetJoinerySpec(TimberJoineryKind.SteelTorqueBolt);

            Assert.That(dryStone.TensileStrengthPa, Is.EqualTo(0f));
            Assert.That(dryStone.EffectiveFrictionMu, Is.EqualTo(0.72f).Within(0.001f));
            Assert.That(keystone.EffectiveFrictionMu, Is.EqualTo(1.85f).Within(0.001f));
            Assert.That(concrete.TensileStrengthPa, Is.EqualTo(2.8e6f).Within(1f));
            Assert.That(bolt.CompressionStrengthPa, Is.EqualTo(120e6f).Within(1f));

            TemporarySupportFlags flags = TemporarySupportFlags.TemporarySupport | TemporarySupportFlags.IsVibratedConcrete;
            Assert.That((flags & TemporarySupportFlags.TemporarySupport) != 0, Is.True);
            Assert.That((flags & TemporarySupportFlags.IsFormworkStripped) != 0, Is.False);
        }

        [Test]
        public void NotchedCabin_Flat64x64_ZeroPosts_StandsWithHighStability()
        {
            var flat = new FlatTerrainProbeSource(10.0f);
            var graph = new ModularBuildingPlanGraph();
            Assert.That(graph.TrySetBuildingSchool(BuildingSchoolPlanKind.LogCabinNotched), Is.True);
            Assert.That(graph.TryAddRoomRectFullHeightToStory(0, new CellCoord(0, 0), new CellCoord(3, 3), in flat), Is.True);
            Assert.That(graph.Posts.Count, Is.EqualTo(0), "6.4x6.4m 1-story LogCabinNotched must emit 0 wall/interior posts.");

            var emitter = new NotchedLogCabinEmitter();
            var roofSolver = new ModularRoofFramingSolver();
            var roofResult = new ModularRoofFramingResult();
            var elements = new List<PlanElementEmit>(256);
            var zones = new List<PlanCoverageZoneSpec>(16);
            var openings = new List<PlanOpeningEmit>(16);
            var macroVolumes = new List<PlannerMacroVolume>(128);
            var dagEmits = new List<StructuredPlanEmit>(256);
            var dagEdges = new List<DagEdgePair>(512);

            emitter.EmitModular(graph, roofSolver, roofResult, elements, zones, openings, macroVolumes, dagEmits, dagEdges);

            var nodes = new BlueprintNodeSpec[elements.Count];
            var evals = new BlueprintNodeEvaluation[elements.Count];
            for (int i = 0; i < elements.Count; i++)
            {
                PlanElementEmit el = elements[i];
                BlueprintPieceKind bpKind = el.Kind switch
                {
                    PlanElementKind.Post => BlueprintPieceKind.Post,
                    PlanElementKind.FloorBeam => BlueprintPieceKind.FloorBeam,
                    PlanElementKind.RidgeOrTieBeam => BlueprintPieceKind.RidgeOrTieBeam,
                    PlanElementKind.FloorPlank or PlanElementKind.VerticalLadderHatch => BlueprintPieceKind.FloorDeck,
                    PlanElementKind.Rafter or PlanElementKind.RoofSheathing => BlueprintPieceKind.RoofSlope,
                    _ => BlueprintPieceKind.WallLog
                };
                nodes[i] = new BlueprintNodeSpec
                {
                    Id = (uint)(i + 1),
                    Kind = bpKind,
                    Position = el.Position,
                    Rotation = el.Rotation,
                    LengthM = el.LengthM,
                    DiameterM = el.DiameterM,
                    HalfExtents = el.HalfExtents,
                    Species = TimberWoodSpecies.Oak,
                    IsGrounded = el.IsGrounded,
                    PlannedEmbedDepthM = el.IsGrounded ? CanonicalCarpentrySpec.DefaultPostEmbedDepthM : 0f
                };
            }

            BlueprintPlanSummary summary = TimberBlueprintStructuralAnalyzer.AnalyzePlan(
                nodes, evals, BuildingSchoolPlanKind.LogCabinNotched);

            Assert.That(summary.WillStand, Is.True, () => $"Expected WillStand=true, failures={TimberBlueprintStructuralAnalyzer.FormatLastFailureSummary()}");
            Assert.That(summary.CollapseCount, Is.EqualTo(0), () => TimberBlueprintStructuralAnalyzer.FormatLastFailureSummary());
            Assert.That(summary.OverallStabilityPct, Is.GreaterThanOrEqualTo(80));
        }
    }
}
