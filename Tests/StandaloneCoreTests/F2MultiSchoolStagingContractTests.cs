#nullable enable
using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.CompilerServices;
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

            return EmitModularElements(graph, school, isSteelVariant);
        }

        private static List<PlanElementEmit> EmitMultiStorySetbackHouse(
            BuildingSchoolPlanKind school,
            bool isSteelVariant,
            out float baseY)
        {
            var graph = new ModularBuildingPlanGraph();
            var probe = new FlatProbe();
            graph.TrySetBuildingSchool(school);
            graph.TrySetSteelFrameVariant(isSteelVariant);
            graph.TryAddRoomRectFullHeightToStory(0, new CellCoord(0, 0), new CellCoord(5, 5), in probe);
            graph.TryAddRoomRectFullHeightToStory(1, new CellCoord(1, 1), new CellCoord(4, 4), in probe);
            graph.TryAddRoomRectFullHeightToStory(2, new CellCoord(1, 1), new CellCoord(3, 3), in probe);
            graph.TrySetRoofStyle(school == BuildingSchoolPlanKind.ReinforcedConcrete
                ? RoofStylePreset.FlatTerrace
                : RoofStylePreset.Gable);
            graph.AutoEnsureStairwellsForAllStories();
            graph.RebuildTopologyAndPostsSinglePass(in probe);
            baseY = graph.BaseGroundY;

            return EmitModularElements(graph, school, isSteelVariant);
        }

        private static List<PlanElementEmit> EmitModularElements(
            ModularBuildingPlanGraph graph,
            BuildingSchoolPlanKind school,
            bool isSteelVariant)
        {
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

        private static (int Total, int TempSupport, int MasonryWall, int Posts, int Logs, int Slabs, int Beams, int XBraces, int SteelCols, int RcCols, int Rebar, int UpperStoryAccepted)
            CountAtStage(BuildingSchoolPlanKind school, bool isSteel, int stage, List<PlanElementEmit> elements, float baseY)
        {
            int total = 0, temp = 0, masonry = 0, posts = 0, logs = 0, slabs = 0, beams = 0, xbraces = 0, steelCols = 0, rcCols = 0, rebar = 0, upper = 0;
            for (int i = 0; i < elements.Count; i++)
            {
                PlanElementEmit el = elements[i];
                if (!SchoolStagingStageFilter.ShouldSpawnElementAtStage(school, isSteel, stage, in el, baseY))
                {
                    continue;
                }

                total++;
                if (el.StoryIndex > 0) upper++;
                if (SchoolStagingStageFilter.IsTemporarySupportElement(el.Kind)) temp++;
                if (el.Kind == PlanElementKind.MasonryWallBlock) masonry++;
                if (el.Kind == PlanElementKind.Post) posts++;
                if (el.Kind == PlanElementKind.WallLog) logs++;
                if (el.Kind == PlanElementKind.ConcreteSlabDeck || el.Kind == PlanElementKind.ConcreteFoundationSlab) slabs++;
                if (el.Kind == PlanElementKind.FloorBeam || el.Kind == PlanElementKind.RidgeOrTieBeam) beams++;
                if (el.Kind == PlanElementKind.SteelXBrace) xbraces++;
                if (el.Kind == PlanElementKind.SteelHColumn) steelCols++;
                if (el.Kind == PlanElementKind.ConcreteColumn) rcCols++;
                if (el.Kind == PlanElementKind.RebarCage) rebar++;
            }
            return (total, temp, masonry, posts, logs, slabs, beams, xbraces, steelCols, rcCols, rebar, upper);
        }

        [Test]
        public void ReinforcedConcreteEmitter_EveryEmittedStructuralElement_HasAccurateStoryIndexAndPlanBuildStage()
        {
            foreach (bool isSteel in new[] { false, true })
            {
                var elements = EmitMultiStorySetbackHouse(BuildingSchoolPlanKind.ReinforcedConcrete, isSteel, out float baseY);
                Assert.That(elements.Count, Is.GreaterThan(30));

                int groundCols = 0;
                int upperCols = 0;
                int groundRebar = 0;
                int upperRebar = 0;

                for (int i = 0; i < elements.Count; i++)
                {
                    PlanElementEmit el = elements[i];
                    if (el.Kind is PlanElementKind.ConcreteColumn
                        or PlanElementKind.SteelHColumn
                        or PlanElementKind.FormworkPanel
                        or PlanElementKind.RebarCage
                        or PlanElementKind.ShoringProp)
                    {
                        if (el.StoryIndex == 0 && el.Stage == PlanBuildStage.Stage1_Posts)
                        {
                            // Hicbir ust kat tabliye/cati/kolon elemani StoryIndex == 0 && Stage == Stage1_Posts etiketi tasiyamaz!
                            Assert.That(el.Position.Y, Is.LessThan(baseY + 2.95f),
                                $"Upper element {el.Kind} at Y={el.Position.Y:F2} (baseY={baseY:F2}) illegally tagged StoryIndex=0 && Stage1_Posts!");
                        }

                        if (el.StoryIndex > 0)
                        {
                            Assert.That(el.Stage, Is.Not.EqualTo(PlanBuildStage.Stage1_Posts),
                                $"Upper-story {el.Kind} (story={el.StoryIndex}) must NEVER be tagged PlanBuildStage.Stage1_Posts!");
                        }
                    }

                    if (el.Kind == PlanElementKind.ConcreteColumn || el.Kind == PlanElementKind.SteelHColumn)
                    {
                        if (el.StoryIndex == 0) groundCols++;
                        else upperCols++;
                    }
                    else if (el.Kind == PlanElementKind.RebarCage)
                    {
                        if (el.StoryIndex == 0) groundRebar++;
                        else upperRebar++;
                    }
                }

                Assert.That(groundCols, Is.GreaterThan(0), $"Ground columns missing (steel={isSteel}).");
                Assert.That(upperCols, Is.GreaterThan(0), $"Upper-story columns must have StoryIndex >= 1 (steel={isSteel}).");
                if (!isSteel)
                {
                    Assert.That(groundRebar, Is.GreaterThan(0), "RC must emit StoryIndex == 0 ground RebarCage.");
                    Assert.That(upperRebar, Is.GreaterThan(0), "RC must emit StoryIndex >= 1 upper slab/column RebarCage.");
                }
            }
        }

        [Test]
        public void Stage3_ZeroFloatingUpperStoryElements_AcrossReinforcedConcrete_SteelFrame_AndStoneMasonry()
        {
            (BuildingSchoolPlanKind School, bool IsSteel, string Label)[] targets =
            {
                (BuildingSchoolPlanKind.ReinforcedConcrete, false, "ReinforcedConcrete"),
                (BuildingSchoolPlanKind.ReinforcedConcrete, true, "SteelFrame"),
                (BuildingSchoolPlanKind.StoneMasonry, false, "StoneMasonry")
            };

            foreach (var t in targets)
            {
                foreach (bool useSetback3Story in new[] { false, true })
                {
                    List<PlanElementEmit> elements = useSetback3Story
                        ? EmitMultiStorySetbackHouse(t.School, t.IsSteel, out float baseY)
                        : EmitFamilyHouse(t.School, t.IsSteel, out baseY);

                    // Sentetik ust kat MasonryPier / RebarCage / Kolon enjekte ederek filtre savunmasini dogrudan kanitla
                    elements.Add(new PlanElementEmit
                    {
                        Kind = PlanElementKind.RebarCage,
                        Stage = PlanBuildStage.Stage3_BeamsAndFloor,
                        StoryIndex = 1,
                        Position = new Vector3(0f, baseY + 3.20f, 0f),
                        HalfExtents = new Vector3(0.04f, 0.75f, 0.04f)
                    });
                    elements.Add(new PlanElementEmit
                    {
                        Kind = PlanElementKind.RebarCage,
                        Stage = PlanBuildStage.Stage4_RaftersAndRoof,
                        StoryIndex = 2,
                        Position = new Vector3(0f, baseY + 6.10f, 0f),
                        HalfExtents = new Vector3(0.04f, 0.75f, 0.04f)
                    });
                    elements.Add(new PlanElementEmit
                    {
                        Kind = PlanElementKind.ConcreteColumn,
                        Stage = PlanBuildStage.Stage3_BeamsAndFloor,
                        StoryIndex = 1,
                        Position = new Vector3(1.6f, baseY + 4.40f, 1.6f),
                        HalfExtents = new Vector3(0.20f, 1.45f, 0.20f)
                    });
                    elements.Add(new PlanElementEmit
                    {
                        Kind = PlanElementKind.SteelHColumn,
                        Stage = PlanBuildStage.Stage3_BeamsAndFloor,
                        StoryIndex = 1,
                        Position = new Vector3(-1.6f, baseY + 4.40f, -1.6f),
                        HalfExtents = new Vector3(0.15f, 1.45f, 0.15f)
                    });
                    elements.Add(new PlanElementEmit
                    {
                        Kind = PlanElementKind.MasonryPier,
                        Stage = PlanBuildStage.Stage1_Posts,
                        StoryIndex = 1,
                        Position = new Vector3(0f, baseY + 4.40f, 0f),
                        HalfExtents = new Vector3(0.24f, 1.45f, 0.24f)
                    });

                    SchoolStageFilterStats stats = SchoolStagingStageFilter.EvaluateFilterStats(
                        t.School, t.IsSteel, 3, elements, baseY);
                    Assert.That(stats.AcceptedCount, Is.GreaterThan(0), $"{t.Label} Stage 3 must spawn ground foundation/supports.");
                    Assert.That(stats.AcceptedUpperStoryCount, Is.EqualTo(0),
                        $"{t.Label} (setback={useSetback3Story}) Stage 3 must have ZERO StoryIndex > 0 elements!");
                    Assert.That(stats.RejectedUpperStoryCount, Is.GreaterThan(0),
                        $"{t.Label} (setback={useSetback3Story}) Stage 3 must reject all upper-story elements!");

                    for (int i = 0; i < elements.Count; i++)
                    {
                        PlanElementEmit el = elements[i];
                        if (!SchoolStagingStageFilter.ShouldSpawnElementAtStage(t.School, t.IsSteel, 3, in el, baseY))
                        {
                            continue;
                        }

                        Assert.That(el.StoryIndex, Is.EqualTo(0),
                            $"{t.Label} Stage 3 spawned floating upper-story {el.Kind} (StoryIndex={el.StoryIndex}, Stage={el.Stage}, Y={el.Position.Y:F2})!");
                    }
                }
            }
        }

        [Test]
        public void AllFiveSchools_Stages1To10_ProgressMonotonicallyAndAuthentically()
        {
            (BuildingSchoolPlanKind School, bool IsSteel, string Name)[] schools =
            {
                (BuildingSchoolPlanKind.LogPostAndFill, false, "LogPostAndFill"),
                (BuildingSchoolPlanKind.LogCabinNotched, false, "LogCabinNotched"),
                (BuildingSchoolPlanKind.StoneMasonry, false, "StoneMasonry"),
                (BuildingSchoolPlanKind.ReinforcedConcrete, false, "ReinforcedConcrete"),
                (BuildingSchoolPlanKind.ReinforcedConcrete, true, "SteelFrame")
            };

            foreach (var sc in schools)
            {
                var elements = EmitFamilyHouse(sc.School, sc.IsSteel, out float baseY);
                Assert.That(elements.Count, Is.GreaterThan(20), $"{sc.Name} must emit full family house.");

                // Stage 1 & 2: pad/kit & blueprint only -> 0 structural pieces spawned
                Assert.That(CountAtStage(sc.School, sc.IsSteel, 1, elements, baseY).Total, Is.EqualTo(0), $"{sc.Name} Stage 1 must spawn 0 house pieces.");
                Assert.That(CountAtStage(sc.School, sc.IsSteel, 2, elements, baseY).Total, Is.EqualTo(0), $"{sc.Name} Stage 2 must spawn 0 house pieces.");

                var s3 = CountAtStage(sc.School, sc.IsSteel, 3, elements, baseY);
                var s4 = CountAtStage(sc.School, sc.IsSteel, 4, elements, baseY);
                var s5 = CountAtStage(sc.School, sc.IsSteel, 5, elements, baseY);
                var s6 = CountAtStage(sc.School, sc.IsSteel, 6, elements, baseY);
                var s7 = CountAtStage(sc.School, sc.IsSteel, 7, elements, baseY);
                var s8 = CountAtStage(sc.School, sc.IsSteel, 8, elements, baseY);
                var s9 = CountAtStage(sc.School, sc.IsSteel, 9, elements, baseY);
                var s10 = CountAtStage(sc.School, sc.IsSteel, 10, elements, baseY);

                Assert.That(s3.Total, Is.GreaterThan(0), $"{sc.Name} Stage 3 must spawn ground foundation/posts.");
                Assert.That(s3.UpperStoryAccepted, Is.EqualTo(0), $"{sc.Name} Stage 3 must spawn 0 upper-story elements.");
                Assert.That(s4.Total, Is.GreaterThan(s3.Total), $"{sc.Name} Stage 4 must advance beyond Stage 3.");
                Assert.That(s5.Total, Is.GreaterThan(s4.Total), $"{sc.Name} Stage 5 must advance beyond Stage 4.");
                Assert.That(s7.TempSupport, Is.EqualTo(0), $"{sc.Name} Stage 7 must have 0 temporary formwork/shoring/centering.");
                Assert.That(s8.Total, Is.EqualTo(s7.Total), $"{sc.Name} Stage 8 structural shell must match Stage 7.");
                Assert.That(s9.Total, Is.EqualTo(s7.Total), $"{sc.Name} Stage 9 structural shell must match Stage 7 (+ plaster).");
                Assert.That(s10.Total, Is.EqualTo(s7.Total), $"{sc.Name} Stage 10 structural shell must match Stage 7 (+ paint).");
            }

            for (int st = 1; st <= 8; st++)
            {
                Assert.That(SchoolStagingStageFilter.ShouldApplyPlasterAtStage(st), Is.False);
                Assert.That(SchoolStagingStageFilter.ShouldApplyPaintAtStage(st), Is.False);
            }
            Assert.That(SchoolStagingStageFilter.ShouldApplyPlasterAtStage(9), Is.True);
            Assert.That(SchoolStagingStageFilter.ShouldApplyPaintAtStage(9), Is.False);
            Assert.That(SchoolStagingStageFilter.ShouldApplyPlasterAtStage(10), Is.True);
            Assert.That(SchoolStagingStageFilter.ShouldApplyPaintAtStage(10), Is.True);
        }

        [Test]
        public void LogPostAndFill_Stages1To10_SpawnsGroundPostsAtStage3AndFramesWallsFloorsRoof()
        {
            var elements = EmitFamilyHouse(BuildingSchoolPlanKind.LogPostAndFill, false, out float baseY);
            Assert.That(elements.Count, Is.GreaterThan(20));

            var s3 = CountAtStage(BuildingSchoolPlanKind.LogPostAndFill, false, 3, elements, baseY);
            var s4 = CountAtStage(BuildingSchoolPlanKind.LogPostAndFill, false, 4, elements, baseY);
            var s5 = CountAtStage(BuildingSchoolPlanKind.LogPostAndFill, false, 5, elements, baseY);
            var s6 = CountAtStage(BuildingSchoolPlanKind.LogPostAndFill, false, 6, elements, baseY);
            var s7 = CountAtStage(BuildingSchoolPlanKind.LogPostAndFill, false, 7, elements, baseY);

            Assert.That(s3.Posts, Is.GreaterThan(0), "Stage 3 must erect ground timber posts.");
            Assert.That(s3.Logs, Is.EqualTo(0), "Stage 3 must not place infill logs yet.");
            Assert.That(s4.Logs, Is.GreaterThan(0), "Stage 4 must place grooved wall logs.");
            Assert.That(s5.Beams, Is.GreaterThan(0), "Stage 5 must add beams & rafters.");
            Assert.That(s6.Total, Is.GreaterThan(s5.Total), "Stage 6 must add floor planks & stairs.");
            Assert.That(s7.Total, Is.GreaterThan(s6.Total), "Stage 7 must add roof sheathing.");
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
        public void ReinforcedConcrete_Stages1To10_PutsBrickInfillLast_ZeroFloatingRoofRebarAtStage4_AndStripsFormworkAtStage6()
        {
            var elements = EmitFamilyHouse(BuildingSchoolPlanKind.ReinforcedConcrete, false, out float baseY);
            Assert.That(elements.Count, Is.GreaterThan(30));

            var s3 = CountAtStage(BuildingSchoolPlanKind.ReinforcedConcrete, false, 3, elements, baseY);
            var s4 = CountAtStage(BuildingSchoolPlanKind.ReinforcedConcrete, false, 4, elements, baseY);
            var s5 = CountAtStage(BuildingSchoolPlanKind.ReinforcedConcrete, false, 5, elements, baseY);
            var s6 = CountAtStage(BuildingSchoolPlanKind.ReinforcedConcrete, false, 6, elements, baseY);

            Assert.That(s3.Slabs, Is.GreaterThan(0), "Stage 3 must include ConcreteFoundationSlab.");
            Assert.That(s3.RcCols, Is.GreaterThan(0), "Stage 3 must include ground ConcreteColumns.");
            Assert.That(s3.TempSupport, Is.GreaterThan(0), "Stage 3 must show column formwork.");
            Assert.That(s3.MasonryWall, Is.EqualTo(0), "Stage 3 must NOT place brick infill before RC frame!");
            Assert.That(s3.UpperStoryAccepted, Is.EqualTo(0), "Stage 3 must have ZERO StoryIndex > 0 elements!");

            Assert.That(s4.Beams, Is.GreaterThan(0), "Stage 4 must place ground-story frame beams.");
            Assert.That(s4.TempSupport, Is.GreaterThan(s3.TempSupport), "Stage 4 must add shoring props & 1st-floor deck formwork.");
            Assert.That(s4.MasonryWall, Is.EqualTo(0), "Stage 4 must NOT place brick infill yet!");

            for (int i = 0; i < elements.Count; i++)
            {
                PlanElementEmit el = elements[i];
                if (!SchoolStagingStageFilter.ShouldSpawnElementAtStage(BuildingSchoolPlanKind.ReinforcedConcrete, false, 4, in el, baseY))
                {
                    continue;
                }
                Assert.That(el.Stage, Is.Not.EqualTo(PlanBuildStage.Stage4_RaftersAndRoof),
                    $"RC Stage 4 must have ZERO floating roof/terrace elements, found {el.Kind} at Y={el.Position.Y:F2}!");
                if (el.Kind == PlanElementKind.FloorBeam)
                {
                    Assert.That(el.Stage, Is.Not.EqualTo(PlanBuildStage.Stage2_Walls),
                        "RC Stage 4 must NOT spawn doorway brick lintels before brick walls exist!");
                }
            }

            Assert.That(s5.Slabs, Is.GreaterThan(s3.Slabs), "Stage 5 must pour floor & flat terrace slabs.");
            Assert.That(s5.MasonryWall, Is.EqualTo(0), "Stage 5 must NOT place brick infill before slab pour!");

            Assert.That(s6.TempSupport, Is.EqualTo(0), "Stage 6 must strip temporary formwork & shoring props.");
            Assert.That(s6.MasonryWall, Is.GreaterThan(0), "Stage 6 must place non-load-bearing brick infill LAST.");
        }

        [Test]
        public void SteelFrame_Stages1To10_HasZeroFormwork_ZeroFloatingStage3ColumnsOrRebar_AndIncludesXBracesAtStage4()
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

            Assert.That(s3.SteelCols, Is.GreaterThan(0), "Stage 3 must erect anchor slab & ground SteelHColumns.");
            Assert.That(s3.UpperStoryAccepted, Is.EqualTo(0), "SteelFrame Stage 3 must have ZERO StoryIndex > 0 columns or rebar!");
            Assert.That(s4.SteelCols, Is.GreaterThan(s3.SteelCols), "Stage 4 must erect StoryIndex <= 1 SteelHColumns.");
            Assert.That(s4.Beams, Is.GreaterThan(0), "Stage 4 must add steel girders.");
            Assert.That(s4.XBraces, Is.GreaterThan(0), "Stage 4 must install SteelXBrace wind bracing.");
            Assert.That(s5.Slabs, Is.GreaterThan(s3.Slabs), "Stage 5 must add corrugated floor/terrace decks.");
            Assert.That(s6.MasonryWall, Is.GreaterThan(0), "Stage 6 must add exterior cladding/infill.");
        }

        [Test]
        public void SchoolStagingStageFilter_EvaluateFilterStats_AllocatesZeroBytesSteadyState()
        {
            var elements = EmitFamilyHouse(BuildingSchoolPlanKind.ReinforcedConcrete, false, out float baseY);
            long allocated = MeasureFilterStatsAllocBytes(elements, baseY);
            Assert.That(allocated, Is.EqualTo(0L), "SchoolStagingStageFilter steady-state evaluation must allocate 0 bytes.");
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static long MeasureFilterStatsAllocBytes(List<PlanElementEmit> elements, float baseY)
        {
            _ = SchoolStagingStageFilter.EvaluateFilterStats(BuildingSchoolPlanKind.ReinforcedConcrete, false, 3, elements, baseY);
            _ = SchoolStagingStageFilter.EvaluateFilterStats(BuildingSchoolPlanKind.ReinforcedConcrete, true, 4, elements, baseY);
            _ = GC.GetAllocatedBytesForCurrentThread();

            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int iter = 0; iter < 200; iter++)
            {
                for (int st = 1; st <= 10; st++)
                {
                    _ = SchoolStagingStageFilter.EvaluateFilterStats(BuildingSchoolPlanKind.ReinforcedConcrete, (iter & 1) == 1, st, elements, baseY);
                }
            }
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }
    }
}
