#nullable enable
using System.Collections.Generic;
using System.Numerics;
using NUnit.Framework;
using Stratocraft.Core.Construction;

namespace Stratocraft.StandaloneCoreTests
{
    [TestFixture]
    public sealed class F2MultiSchoolStagingContractTests
    {
        private readonly struct FlatProbe : ITerrainProbeSource
        {
            public TerrainProbeResult Sample(Vector2 worldXZ) => new TerrainProbeResult
            {
                GroundY = 20f,
                IsWater = false,
                IsSteepCliff = false,
                IsBlockedObstacle = false
            };
        }

        private static List<PlanElementEmit> EmitFamilyHouse(
            BuildingSchoolPlanKind school,
            bool isSteelVariant,
            out float baseY)
        {
            var graph = new ModularBuildingPlanGraph();
            var probe = new FlatProbe();
            graph.StampStarterPreset(StarterPresetKind.FamilyHouse2Story, Vector2.Zero, 0f, in probe);
            graph.TrySetBuildingSchool(school);
            graph.TrySetSteelFrameVariant(isSteelVariant);
            graph.TrySetRoofStyle(school == BuildingSchoolPlanKind.ReinforcedConcrete
                ? RoofStylePreset.FlatTerrace
                : RoofStylePreset.Gable);
            baseY = graph.BaseGroundY;

            IBuildingSchoolPlanEmitter emitter = school switch
            {
                BuildingSchoolPlanKind.LogCabinNotched => new NotchedLogCabinEmitter(),
                BuildingSchoolPlanKind.StoneMasonry => new MasonryPlanEmitter(),
                BuildingSchoolPlanKind.ReinforcedConcrete => new ReinforcedConcretePlanEmitter { IsSteelFrameVariant = isSteelVariant },
                _ => new PostAndFillLogCabinEmitter()
            };

            var roofSolver = new ModularRoofFramingSolver();
            var roofResult = new ModularRoofFramingResult();
            var elements = new List<PlanElementEmit>(512);
            var zones = new List<PlanCoverageZoneSpec>(32);
            var openings = new List<PlanOpeningEmit>(32);
            var macros = new List<PlannerMacroVolume>(256);
            var dagEmits = new List<StructuredPlanEmit>(512);
            var dagEdges = new List<DagEdgePair>(1024);

            emitter.EmitModular(graph, roofSolver, roofResult, elements, zones, openings, macros, dagEmits, dagEdges);
            return elements;
        }

        private static (int Total, int TempSupport, int MasonryWall, int Posts, int Logs, int Slabs, int Beams, int XBraces, int SteelCols)
            CountAtStage(BuildingSchoolPlanKind school, bool isSteel, int stage, List<PlanElementEmit> elements, float baseY)
        {
            int total = 0, temp = 0, masonry = 0, posts = 0, logs = 0, slabs = 0, beams = 0, xbraces = 0, steelCols = 0;
            for (int i = 0; i < elements.Count; i++)
            {
                PlanElementEmit el = elements[i];
                if (!SchoolStagingStageFilter.ShouldSpawnElementAtStage(school, isSteel, stage, in el, baseY))
                {
                    continue;
                }

                total++;
                if (SchoolStagingStageFilter.IsTemporarySupportElement(el.Kind)) temp++;
                if (el.Kind == PlanElementKind.MasonryWallBlock) masonry++;
                if (el.Kind == PlanElementKind.Post) posts++;
                if (el.Kind == PlanElementKind.WallLog) logs++;
                if (el.Kind == PlanElementKind.ConcreteSlabDeck || el.Kind == PlanElementKind.ConcreteFoundationSlab) slabs++;
                if (el.Kind == PlanElementKind.FloorBeam || el.Kind == PlanElementKind.RidgeOrTieBeam) beams++;
                if (el.Kind == PlanElementKind.SteelXBrace) xbraces++;
                if (el.Kind == PlanElementKind.SteelHColumn) steelCols++;
            }
            return (total, temp, masonry, posts, logs, slabs, beams, xbraces, steelCols);
        }

        [Test]
        public void NotchedLogCabin_Stages1To10_ProgressAuthentically()
        {
            var elements = EmitFamilyHouse(BuildingSchoolPlanKind.LogCabinNotched, false, out float baseY);
            Assert.That(elements.Count, Is.GreaterThan(20));

            Assert.That(CountAtStage(BuildingSchoolPlanKind.LogCabinNotched, false, 1, elements, baseY).Total, Is.EqualTo(0));
            Assert.That(CountAtStage(BuildingSchoolPlanKind.LogCabinNotched, false, 2, elements, baseY).Total, Is.EqualTo(0));

            var s3 = CountAtStage(BuildingSchoolPlanKind.LogCabinNotched, false, 3, elements, baseY);
            var s4 = CountAtStage(BuildingSchoolPlanKind.LogCabinNotched, false, 4, elements, baseY);
            var s5 = CountAtStage(BuildingSchoolPlanKind.LogCabinNotched, false, 5, elements, baseY);
            var s7 = CountAtStage(BuildingSchoolPlanKind.LogCabinNotched, false, 7, elements, baseY);

            Assert.That(s3.Logs, Is.GreaterThan(0), "Stage 3 notched must place base sill logs.");
            Assert.That(s3.Posts, Is.EqualTo(0), "Notched cabin Stage 3 must have zero posts.");
            Assert.That(s4.Logs, Is.GreaterThan(s3.Logs), "Stage 4 must add full notched wall courses.");
            Assert.That(s5.Beams, Is.GreaterThan(0), "Stage 5 must add beams/roof framing.");
            Assert.That(s7.Total, Is.EqualTo(elements.Count), "Stage 7 must include full completed shell.");
        }

        [Test]
        public void StoneMasonry_Stages1To10_PlacesWallsAndStripsArchCenteringAfterKeystone()
        {
            var elements = EmitFamilyHouse(BuildingSchoolPlanKind.StoneMasonry, false, out float baseY);
            Assert.That(elements.Count, Is.GreaterThan(30));

            var s3 = CountAtStage(BuildingSchoolPlanKind.StoneMasonry, false, 3, elements, baseY);
            var s4 = CountAtStage(BuildingSchoolPlanKind.StoneMasonry, false, 4, elements, baseY);
            var s5 = CountAtStage(BuildingSchoolPlanKind.StoneMasonry, false, 5, elements, baseY);
            var s7 = CountAtStage(BuildingSchoolPlanKind.StoneMasonry, false, 7, elements, baseY);

            Assert.That(s3.MasonryWall, Is.GreaterThan(0), "Stage 3 must lay base footing masonry courses.");
            Assert.That(s4.MasonryWall, Is.GreaterThan(s3.MasonryWall), "Stage 4 must raise masonry walls and arches.");
            Assert.That(s5.TempSupport, Is.EqualTo(0), "Stage 5 must strip arch centering after keystone cures.");
            Assert.That(s5.Beams, Is.GreaterThan(0), "Stage 5 must add ring beams and gable roof framing.");
            Assert.That(s7.Total, Is.GreaterThan(s5.Total), "Stage 7 must add floors/stairs/roof sheathing.");
        }

        [Test]
        public void ReinforcedConcrete_Stages1To10_PutsBrickInfillLastAndStripsFormworkAtStage6()
        {
            var elements = EmitFamilyHouse(BuildingSchoolPlanKind.ReinforcedConcrete, false, out float baseY);
            Assert.That(elements.Count, Is.GreaterThan(30));

            var s3 = CountAtStage(BuildingSchoolPlanKind.ReinforcedConcrete, false, 3, elements, baseY);
            var s4 = CountAtStage(BuildingSchoolPlanKind.ReinforcedConcrete, false, 4, elements, baseY);
            var s5 = CountAtStage(BuildingSchoolPlanKind.ReinforcedConcrete, false, 5, elements, baseY);
            var s6 = CountAtStage(BuildingSchoolPlanKind.ReinforcedConcrete, false, 6, elements, baseY);

            Assert.That(s3.Slabs, Is.GreaterThan(0), "Stage 3 must include ConcreteFoundationSlab.");
            Assert.That(s3.TempSupport, Is.GreaterThan(0), "Stage 3 must show column formwork.");
            Assert.That(s3.MasonryWall, Is.EqualTo(0), "Stage 3 must NOT place brick infill before RC frame!");

            Assert.That(s4.Beams, Is.GreaterThan(0), "Stage 4 must place frame beams.");
            Assert.That(s4.TempSupport, Is.GreaterThanOrEqualTo(s3.TempSupport), "Stage 4 must keep formwork & shoring props.");
            Assert.That(s4.MasonryWall, Is.EqualTo(0), "Stage 4 must NOT place brick infill yet!");

            Assert.That(s5.Slabs, Is.GreaterThan(s3.Slabs), "Stage 5 must pour floor & flat terrace slabs.");
            Assert.That(s5.MasonryWall, Is.EqualTo(0), "Stage 5 must NOT place brick infill before slab pour!");

            Assert.That(s6.TempSupport, Is.EqualTo(0), "Stage 6 must strip temporary formwork & shoring props.");
            Assert.That(s6.MasonryWall, Is.GreaterThan(0), "Stage 6 must place non-load-bearing brick infill LAST.");
        }

        [Test]
        public void SteelFrame_Stages1To10_HasZeroFormworkAndIncludesXBracesAtStage4()
        {
            var elements = EmitFamilyHouse(BuildingSchoolPlanKind.ReinforcedConcrete, true, out float baseY);
            Assert.That(elements.Count, Is.GreaterThan(20));

            for (int st = 1; st <= 10; st++)
            {
                var counts = CountAtStage(BuildingSchoolPlanKind.ReinforcedConcrete, true, st, elements, baseY);
                Assert.That(counts.TempSupport, Is.EqualTo(0), $"Steel frame stage {st} must never emit temporary formwork or shoring.");
            }

            var s3 = CountAtStage(BuildingSchoolPlanKind.ReinforcedConcrete, true, 3, elements, baseY);
            var s4 = CountAtStage(BuildingSchoolPlanKind.ReinforcedConcrete, true, 4, elements, baseY);
            var s5 = CountAtStage(BuildingSchoolPlanKind.ReinforcedConcrete, true, 5, elements, baseY);
            var s6 = CountAtStage(BuildingSchoolPlanKind.ReinforcedConcrete, true, 6, elements, baseY);

            Assert.That(s3.SteelCols, Is.GreaterThan(0), "Stage 3 must erect anchor slab & SteelHColumns.");
            Assert.That(s4.Beams, Is.GreaterThan(0), "Stage 4 must add steel girders.");
            Assert.That(s4.XBraces, Is.GreaterThan(0), "Stage 4 must install SteelXBrace wind bracing.");
            Assert.That(s5.Slabs, Is.GreaterThan(s3.Slabs), "Stage 5 must add corrugated floor/terrace decks.");
            Assert.That(s6.MasonryWall, Is.GreaterThan(0), "Stage 6 must add exterior cladding/infill.");
        }
    }
}
