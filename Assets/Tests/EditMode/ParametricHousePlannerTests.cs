#nullable enable
using System;
using System.Collections.Generic;
using System.Numerics;
using NUnit.Framework;
using Stratocraft.Core.Construction;

namespace Stratocraft.Tests.EditMode
{
    [TestFixture]
    public sealed class ParametricHousePlannerTests
    {
        [Test]
        public void T01_AllPolygonPresets_GenerateValidVerticesRidgesAndNoCenterRoofPost()
        {
            var emitter = new PostAndFillLogCabinEmitter();
            var elements = new List<PlanElementEmit>(512);
            var zones = new List<PlanCoverageZoneSpec>(16);
            var openings = new List<PlanOpeningEmit>(16);

            FootprintPreset[] presets =
            {
                FootprintPreset.Rectangle4,
                FootprintPreset.Pentagon5,
                FootprintPreset.Hexagon6,
                FootprintPreset.ElongatedHexagon6,
                FootprintPreset.Octagon8,
                FootprintPreset.LShape
            };

            foreach (FootprintPreset preset in presets)
            {
                var graph = new HousePlanGraph();
                graph.SetStoryCount(2);
                graph.SetRoofStyle(preset == FootprintPreset.Rectangle4 || preset == FootprintPreset.ElongatedHexagon6
                    ? RoofStylePreset.Gable
                    : RoofStylePreset.Hip, 30f);
                graph.CreateFromPreset(new Vector2(10f, 10f), new Vector2(8f, 10f), 0f, preset, 96f);

                Assert.That(graph.Vertices.Count, Is.GreaterThanOrEqualTo(4), $"Preset {preset} vertices");
                Assert.That(graph.RoofFaces.Count, Is.GreaterThan(0), $"Preset {preset} roof faces");
                Assert.That(graph.RoofRafters.Count, Is.GreaterThan(0), $"Preset {preset} rafters");

                emitter.Emit(graph, elements, zones, openings);
                Assert.That(elements.Count, Is.GreaterThan(20));

                // Asla odanin tam ortasindan catiya cikan 7.4m ic direk uretmemeli!
                foreach (var el in elements)
                {
                    if (el.Kind != PlanElementKind.Post) continue;
                    float distFromCent = Vector2.Distance(new Vector2(el.Position.X, el.Position.Z), graph.CentroidXZ);
                    if (distFromCent < 0.75f)
                    {
                        float eaveY = graph.BaseGroundY + graph.StoryCount * graph.StoryHeightM;
                        float topY = el.Position.Y + el.LengthM * 0.5f;
                        Assert.That(topY, Is.LessThanOrEqualTo(eaveY + 0.05f),
                            $"Preset {preset}: center column must not pierce roof!");
                    }
                }
            }
        }

        [Test]
        public void T02_AsymmetricPentagon_DragVertexAndSetEdgeLength_RebuildsRoofAndStructure()
        {
            var graph = new HousePlanGraph();
            graph.SetStoryCount(2);
            graph.CreateFromPreset(Vector2.Zero, new Vector2(6f, 6f), 0f, FootprintPreset.Pentagon5, 90f);

            int initialRafters = graph.RoofRafters.Count;
            bool okLen = graph.SetWallEdgeLength(1, 11.0f);
            Assert.That(okLen, Is.True);
            bool okDrag = graph.DragWallEdgeNormal(2, 1.8f);
            Assert.That(okDrag, Is.True);

            Vector2 v0 = graph.Vertices[graph.ExteriorEdges[1].VertexA].Position;
            Vector2 v1 = graph.Vertices[graph.ExteriorEdges[1].VertexB].Position;
            Assert.That(Vector2.Distance(v0, v1), Is.GreaterThan(8.5f));
            Assert.That(graph.RoofFaces.Count, Is.EqualTo(5));
            Assert.That(graph.RoofRafters.Count, Is.GreaterThanOrEqualTo(initialRafters));
        }

        [Test]
        public void T03_InteriorRoomPresets_GenerateWallsDoorsAndStairwellInsidePolygon()
        {
            InteriorLayoutPreset[] layouts =
            {
                InteriorLayoutPreset.CenterCorridorRooms,
                InteriorLayoutPreset.LHallAndBedrooms,
                InteriorLayoutPreset.WorkshopAndLiving
            };

            foreach (InteriorLayoutPreset layout in layouts)
            {
                var graph = new HousePlanGraph();
                graph.SetStoryCount(2);
                graph.SetInteriorLayout(layout);
                graph.CreateFromPreset(Vector2.Zero, new Vector2(9f, 9f), 0f, FootprintPreset.ElongatedHexagon6, 95f);

                Assert.That(graph.Rooms.Count, Is.GreaterThanOrEqualTo(2), $"Layout {layout} rooms");
                Assert.That(graph.InteriorWalls.Count, Is.GreaterThan(0), $"Layout {layout} interior walls");
                Assert.That(graph.Stairwells.Count, Is.EqualTo(1), $"Layout {layout} stairwell");

                bool hasConnectingDoor = false;
                for (int i = 0; i < graph.InteriorWalls.Count; i++)
                {
                    if (graph.InteriorWalls[i].HasDoor) hasConnectingDoor = true;
                }
                Assert.That(hasConnectingDoor, Is.True, $"Layout {layout} connecting doorway");
            }
        }

        [Test]
        public void T04_SmallVsLargeHouse_AdaptsInteriorColumnsToSpan()
        {
            var smallHouse = new HousePlanGraph();
            smallHouse.SetStoryCount(2);
            smallHouse.CreateFromPreset(Vector2.Zero, new Vector2(3.8f, 3.6f), 0f, FootprintPreset.Rectangle4, 90f);

            int smallInteriorCols = 0;
            for (int i = 0; i < smallHouse.Columns.Count; i++)
            {
                if (!smallHouse.Columns[i].IsExteriorPerimeter) smallInteriorCols++;
            }
            Assert.That(smallInteriorCols, Is.EqualTo(0), "Small house needs no interior column");

            var largeHall = new HousePlanGraph();
            largeHall.SetStoryCount(2);
            largeHall.CreateFromPreset(Vector2.Zero, new Vector2(9.5f, 8.5f), 0f, FootprintPreset.Rectangle4, 90f);

            int largeInteriorCols = 0;
            for (int i = 0; i < largeHall.Columns.Count; i++)
            {
                if (!largeHall.Columns[i].IsExteriorPerimeter) largeInteriorCols++;
            }
            Assert.That(largeInteriorCols, Is.GreaterThan(0), "Large hall must adapt by adding interior columns");
        }

        [Test]
        public void T05_ImportBuiltBoundaryAndSnapMergeWing_UnifiesWallsAndRoof()
        {
            var builtSegments = new List<BuiltWallSegment>
            {
                new BuiltWallSegment(new Vector2(0f, 0f), new Vector2(6f, 0f), 90f, 93f),
                new BuiltWallSegment(new Vector2(6f, 0f), new Vector2(6f, 6f), 90f, 93f),
                new BuiltWallSegment(new Vector2(6f, 6f), new Vector2(0f, 6f), 90f, 93f),
                new BuiltWallSegment(new Vector2(0f, 6f), new Vector2(0f, 0f), 90f, 93f)
            };

            var host = new HousePlanGraph();
            bool imported = host.ImportBuiltBoundary(builtSegments, 90f);
            Assert.That(imported, Is.True);
            Assert.That(host.ExteriorEdges[0].IsBuiltLocked, Is.True);

            // Disi bitmis eve sonradan ic oda duzeni ekleme
            host.SetInteriorLayout(InteriorLayoutPreset.WorkshopAndLiving);
            Assert.That(host.InteriorWalls.Count, Is.GreaterThan(0));

            // Bitisik yeni kanat plani yaklastirildiginda otomatik miknatislanip birlesmeli
            var wing = new HousePlanGraph();
            wing.CreateFromPreset(new Vector2(8.20f, 3.0f), new Vector2(4.0f, 4.0f), 0f, FootprintPreset.Rectangle4, 90f);

            bool merged = host.TrySnapAndMergeWing(wing, snapRadiusM: 0.45f, openConnectingDoor: true);
            Assert.That(merged, Is.True);
            Assert.That(host.Vertices.Count, Is.GreaterThanOrEqualTo(6));
            Assert.That(host.RoofFaces.Count, Is.GreaterThanOrEqualTo(4));
        }

        [Test]
        public void T06_PostAndFillEmitter_Assigns4DistinctBuildStagesAndCoverageZones()
        {
            var graph = new HousePlanGraph();
            graph.SetStoryCount(2);
            graph.CreateFromPreset(Vector2.Zero, new Vector2(7f, 6f), 0f, FootprintPreset.Rectangle4, 96f);

            var emitter = new PostAndFillLogCabinEmitter();
            var elements = new List<PlanElementEmit>(512);
            var zones = new List<PlanCoverageZoneSpec>(16);
            var openings = new List<PlanOpeningEmit>(16);
            emitter.Emit(graph, elements, zones, openings);

            int s1 = 0, s2 = 0, s3 = 0, s4 = 0;
            for (int i = 0; i < elements.Count; i++)
            {
                switch (elements[i].Stage)
                {
                    case PlanBuildStage.Stage1_Posts: s1++; break;
                    case PlanBuildStage.Stage2_Walls: s2++; break;
                    case PlanBuildStage.Stage3_BeamsAndFloor: s3++; break;
                    case PlanBuildStage.Stage4_RaftersAndRoof: s4++; break;
                }
            }

            Assert.That(s1, Is.GreaterThan(0), "Stage 1 Posts");
            Assert.That(s2, Is.GreaterThan(0), "Stage 2 Walls");
            Assert.That(s3, Is.GreaterThan(0), "Stage 3 Beams & Floor");
            Assert.That(s4, Is.GreaterThan(0), "Stage 4 Rafters & Roof");
            Assert.That(zones.Count, Is.GreaterThanOrEqualTo(3), "Floor + 2 Roof coverage zones");
            Assert.That(openings.Count, Is.GreaterThanOrEqualTo(2), "Door + Window openings");
        }
    }
}
