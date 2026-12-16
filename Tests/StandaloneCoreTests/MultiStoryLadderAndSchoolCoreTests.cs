#nullable enable
using System.Collections.Generic;
using NUnit.Framework;
using Stratocraft.Core.Construction;

namespace Stratocraft.StandaloneCoreTests
{
    /// <summary>
    /// Faz 3.0 Sozlesme Testleri:
    /// - Ayrik cok katli kanat / 1x1 kulelerde her bilesen ve kat icin dikey erisim garantisi
    /// - 1x2 sigmayan dar/bolunmus odalara zorunlu 1x1 VerticalLadderHatch uretimi ve 1x1 kuyu kesimi
    /// - Yapi ekolu secimi (School) & Undo uyumlulugu
    /// </summary>
    [TestFixture]
    public sealed class MultiStoryLadderAndSchoolCoreTests
    {
        [Test]
        public void DetachedWingsAnd1x1Tower_AllStoriesReceiveVerticalAccess()
        {
            var graph = new ModularBuildingPlanGraph();
            var flat = new FlatTerrainProbeSource(10.0f);

            // Kanat A: 3x3 4-katli ana bina -> 1x2 Staircase13Step alir
            Assert.That(graph.TryAddRoomRectFullHeightToStory(3, new CellCoord(0, 0), new CellCoord(2, 2), in flat), Is.True);

            // Kanat B: Ayrik 2x2 kule ekleyip 3 hucresini budayarak gercek ayrik 1x1 (6,0) 4-katli kule elde et
            Assert.That(graph.TryAddRoomRectFullHeightToStory(3, new CellCoord(6, 0), new CellCoord(7, 1), in flat), Is.True);
            for (int s = 3; s >= 0; s--)
            {
                Assert.That(graph.TryEraseCellOrEdge(s, new CellCoord(7, 0), -1, in flat), Is.True);
                Assert.That(graph.TryEraseCellOrEdge(s, new CellCoord(6, 1), -1, in flat), Is.True);
                Assert.That(graph.TryEraseCellOrEdge(s, new CellCoord(7, 1), -1, in flat), Is.True);
            }

            graph.AutoEnsureStairwellsForAllStories();
            Assert.That(graph.StoryCount, Is.EqualTo(4));
            Assert.That(graph.Stairwells.Count, Is.GreaterThanOrEqualTo(6), "Both main 3x3 wing and detached 1x1 tower must get stairs on all 3 floor transitions.");

            int towerLadderCount = 0;
            int mainStairCount = 0;
            for (int i = 0; i < graph.Stairwells.Count; i++)
            {
                ModularStairwellSpec st = graph.Stairwells[i];
                if (!st.IsValid) continue;
                if (st.OriginCell.X == 6 && st.OriginCell.Z == 0)
                {
                    if (st.StairKind == ModularStairKind.VerticalLadderHatch)
                        towerLadderCount++;
                }
                else if (st.OriginCell.X >= 0 && st.OriginCell.X <= 2 && st.OriginCell.Z >= 0 && st.OriginCell.Z <= 2)
                {
                    mainStairCount++;
                }
            }

            Assert.That(mainStairCount, Is.EqualTo(3), "3x3 wing must keep 1 staircase per story transition.");
            Assert.That(towerLadderCount, Is.EqualTo(3), "1x1 tower must get a VerticalLadderHatch on all 3 story transitions.");
            Assert.That(graph.Validation.MissingStairwellHint, Is.False);
        }

        [Test]
        public void Partitioned2x2Room_AutoAddsVerticalLadderForClosedHalf()
        {
            var graph = new ModularBuildingPlanGraph();
            var flat = new FlatTerrainProbeSource(10.0f);

            // 2x2 3-katli oda
            Assert.That(graph.TryAddRoomRectFullHeightToStory(2, new CellCoord(0, 0), new CellCoord(1, 1), in flat), Is.True);
            // Kat 1 ve Kat 2'yi tam ortadan x=1 ve z=1 ic bolme duvarlariyla 4 ayrik 1x1 odaya bol
            Assert.That(graph.TryAddWallLine(1, new CellCoord(1, 0), new CellCoord(1, 2), in flat), Is.True);
            Assert.That(graph.TryAddWallLine(1, new CellCoord(0, 1), new CellCoord(2, 1), in flat), Is.True);
            Assert.That(graph.TryAddWallLine(2, new CellCoord(1, 0), new CellCoord(1, 2), in flat), Is.True);
            Assert.That(graph.TryAddWallLine(2, new CellCoord(0, 1), new CellCoord(2, 1), in flat), Is.True);

            graph.AutoEnsureStairwellsForAllStories();
            // Kat 1->2: 4 bagimsiz 1x1 kapali bilesenin her biri 1x1 VerticalLadderHatch almali!
            int stairsToStory2 = 0;
            for (int i = 0; i < graph.Stairwells.Count; i++)
            {
                if (graph.Stairwells[i].IsValid && graph.Stairwells[i].FromStory == 1)
                {
                    stairsToStory2++;
                    Assert.That(graph.Stairwells[i].StairKind, Is.EqualTo(ModularStairKind.VerticalLadderHatch));
                }
            }
            Assert.That(stairsToStory2, Is.EqualTo(4), "Each enclosed 1x1 quadrant on story 2 must get its own VerticalLadderHatch.");
        }

        [Test]
        public void VerticalLadderHatch_EmitterCutsSingle1x1Hatch_AndEmitsVerticalLadderElements()
        {
            var graph = new ModularBuildingPlanGraph();
            var flat = new FlatTerrainProbeSource(10.0f);
            // Zemin 2x2 + Kat 1'de (0,0) 1x1 kule hucresi
            Assert.That(graph.TryAddRoomRectFullHeightToStory(1, new CellCoord(0, 0), new CellCoord(1, 1), in flat), Is.True);
            Assert.That(graph.TryEraseCellOrEdge(1, new CellCoord(1, 0), -1, in flat), Is.True);
            Assert.That(graph.TryEraseCellOrEdge(1, new CellCoord(0, 1), -1, in flat), Is.True);
            Assert.That(graph.TryEraseCellOrEdge(1, new CellCoord(1, 1), -1, in flat), Is.True);

            graph.AutoEnsureStairwellsForAllStories();
            Assert.That(graph.School, Is.EqualTo(BuildingSchoolPlanKind.LogPostAndFill));
            Assert.That(graph.TrySetBuildingSchool(BuildingSchoolPlanKind.LogCabinNotched), Is.True);
            Assert.That(graph.TrySetBuildingSchool(BuildingSchoolPlanKind.LogPostAndFill), Is.True);

            var emitter = new PostAndFillLogCabinEmitter();
            var roofSolver = new ModularRoofFramingSolver();
            var roofResult = new ModularRoofFramingResult();
            var elements = new List<PlanElementEmit>(256);
            var zones = new List<PlanCoverageZoneSpec>(16);
            var openings = new List<PlanOpeningEmit>(16);
            var macroVolumes = new List<PlannerMacroVolume>(128);
            var dagEmits = new List<StructuredPlanEmit>(256);
            var dagEdges = new List<DagEdgePair>(512);

            emitter.EmitModular(graph, roofSolver, roofResult, elements, zones, openings, macroVolumes, dagEmits, dagEdges);

            int rungCount = 0;
            int verticalRailCount = 0;
            for (int i = 0; i < elements.Count; i++)
            {
                PlanElementEmit e = elements[i];
                if (e.Kind == PlanElementKind.VerticalLadderHatch)
                {
                    rungCount++;
                }
                else if (e.Kind == PlanElementKind.FloorBeam && e.Stage == PlanBuildStage.Stage3_BeamsAndFloor && e.DiameterM < 0.14f)
                {
                    verticalRailCount++;
                }
            }

            Assert.That(verticalRailCount, Is.EqualTo(2), "VerticalLadderHatch must emit 2 vertical side rails.");
            Assert.That(rungCount, Is.GreaterThanOrEqualTo(9), "VerticalLadderHatch must emit >= 9 rungs.");
        }
    }
}
