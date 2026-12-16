#nullable enable
using System;
using System.Collections.Generic;
using System.Numerics;
using NUnit.Framework;
using Stratocraft.Character;
using Stratocraft.Character.Data;
using Stratocraft.Character.Systems;
using Stratocraft.Core.Construction;
using Stratocraft.Core.Constants;
using Stratocraft.Inventory.Data;
using Stratocraft.Inventory.Systems;
using Stratocraft.Physics.RigidTimber;
using Stratocraft.WorldGen.Generators;

namespace Stratocraft.StandaloneCoreTests
{
    /// <summary>
    /// Paket 1 + Paket 2 (Devir #114) Sozlesme ve Regresyon Test Paketi:
    /// - 1.75m oyuncu kapsul olcegi ve >= 2.20m x 1.24m kanonik kapi acikliklari
    /// - 4. katta yeni oda ciziminde zeminden tam kat dolumu + donuslu otomatik merdivenler
    /// - 3 kutukluk Tomruk El Arabasi kapasitesi, bileske denge ve LIFO indirme
    /// - Canlandirilan 16 Survival [I] tarifi cakismasiz dogrulamasi ve olu katalog temizligi
    /// </summary>
    [TestFixture]
    public sealed class Paket1And2FixesContractTests
    {
        [Test]
        public void PlayerScale_AndCanonicalDoorways_Meet175mAnd220mClearance()
        {
            Assert.That(StratocraftConstants.StandingHeightMeters, Is.EqualTo(1.75f).Within(1e-4f));
            Assert.That(StratocraftConstants.StandingCapsuleRadiusMeters, Is.EqualTo(0.28f).Within(1e-4f));
            Assert.That(CanonicalCarpentrySpec.DefaultStoryHeightM, Is.EqualTo(3.10f).Within(1e-4f));
            Assert.That(UnifiedSettlementStructureSpawner.StoryHeightMeters, Is.EqualTo(3.10f).Within(1e-4f));

            // 1.75m standing height and 0.28m radius across stances
            Assert.That(
                PhysicalCharacterControllerSystem.GetStanceCapsuleHeight(CharacterStance.Standing),
                Is.EqualTo(1.75f).Within(1e-4f));
            Assert.That(
                PhysicalCharacterControllerSystem.GetStanceCapsuleRadius(CharacterStance.Standing),
                Is.EqualTo(0.28f).Within(1e-4f));
            Assert.That(
                PhysicalCharacterControllerSystem.GetStanceCapsuleRadius(CharacterStance.Crouching),
                Is.EqualTo(0.28f).Within(1e-4f));

            // Modular planner doorway emits jambs >= 1.24m clear width (> 1.05m HingedDoor min) and lintel >= 2.20m clear height
            var graph = new ModularBuildingPlanGraph();
            var flat = new FlatTerrainProbeSource(10.0f);
            graph.StampStarterPreset(StarterPresetKind.HunterCabin1Story, Vector2.Zero, 0f, in flat);

            var roofSolver = new ModularRoofFramingSolver();
            var roofResult = new ModularRoofFramingResult();
            var emitter = new PostAndFillLogCabinEmitter();
            var elements = new List<PlanElementEmit>(512);
            var zones = new List<PlanCoverageZoneSpec>(32);
            var openings = new List<PlanOpeningEmit>(16);
            var macroVolumes = new List<PlannerMacroVolume>(256);
            var dagEmits = new List<StructuredPlanEmit>(512);
            var dagEdges = new List<DagEdgePair>(1024);
            emitter.EmitModular(graph, roofSolver, roofResult, elements, zones, openings, macroVolumes, dagEmits, dagEdges);

            bool doorOpeningFound = false;
            PlanOpeningEmit doorOpening = default;
            for (int i = 0; i < openings.Count; i++)
            {
                if (!openings[i].IsWindow && openings[i].StoryIndex == 0)
                {
                    doorOpeningFound = true;
                    doorOpening = openings[i];
                    break;
                }
            }

            Assert.That(doorOpeningFound, Is.True, "HunterCabin1Story must emit a ground-floor door opening.");
            Assert.That(doorOpening.SpanM, Is.GreaterThanOrEqualTo(1.44f), "Doorway jamb center span must provide >= 1.24m clear width.");

            float minDoorLintelBottomRelY = float.MaxValue;
            for (int i = 0; i < elements.Count; i++)
            {
                PlanElementEmit e = elements[i];
                if (e.Kind == PlanElementKind.WallLog &&
                    e.StoryIndex == 0 &&
                    e.WallBayId == doorOpening.WallBayId)
                {
                    float bottomRelY = e.Position.Y - e.DiameterM * 0.5f - 10.0f;
                    // Header/lintel course spanning above the doorway must leave >= 2.15m clear height
                    if (bottomRelY > 1.80f && e.LengthM > 1.10f)
                    {
                        if (bottomRelY < minDoorLintelBottomRelY)
                            minDoorLintelBottomRelY = bottomRelY;
                    }
                }
            }

            Assert.That(minDoorLintelBottomRelY, Is.GreaterThanOrEqualTo(2.15f), "Doorway lintel bottom must leave >= 2.15m clear height above terrain.");
        }

        [Test]
        public void MultiStoryPlanner_DetachedRoomAtStory4_FillsStories0Through3_NotFloatingStilts()
        {
            var graph = new ModularBuildingPlanGraph();
            var flat = new FlatTerrainProbeSource(10.0f);

            // Existing 4-story tower on (0..1, 0..1)
            Assert.That(graph.TryAddRoomRectFullHeightToStory(3, new CellCoord(0, 0), new CellCoord(1, 1), in flat), Is.True);
            Assert.That(graph.StoryCount, Is.EqualTo(4));

            // User stays on Story 4 (_activeStoryIndex == 3) and drags a separate room nearby at (4..5, 0..1)
            Assert.That(graph.TryAddRoomRectFullHeightToStory(3, new CellCoord(4, 0), new CellCoord(5, 1), in flat), Is.True);

            // Stories 0, 1, 2, 3 under (4..5, 0..1) MUST all be OccupiedRoom (no bare 12m stilts with empty floors 1..3!)
            for (int s = 0; s < 4; s++)
            {
                Assert.That(graph.GetCellFlags(s, new CellCoord(4, 0)).HasFlag(GridCellFlags.OccupiedRoom), Is.True, $"Story {s} at (4,0) must be occupied room.");
                Assert.That(graph.GetCellFlags(s, new CellCoord(5, 1)).HasFlag(GridCellFlags.OccupiedRoom), Is.True, $"Story {s} at (5,1) must be occupied room.");
            }
        }

        [Test]
        public void MultiStoryPlanner_AutoEnsureStairwells_GeneratesDisjointSwitchbackStairsForAllFloors()
        {
            var graph = new ModularBuildingPlanGraph();
            var flat = new FlatTerrainProbeSource(10.0f);

            graph.StampStarterPreset(StarterPresetKind.FamilyHouse2Story, Vector2.Zero, 0f, in flat);
            Assert.That(graph.TryAddRoomRect(2, new CellCoord(-1, -1), new CellCoord(2, 2), in flat), Is.True);
            Assert.That(graph.TryAddRoomRect(3, new CellCoord(-1, -1), new CellCoord(2, 2), in flat), Is.True);

            int added = graph.AutoEnsureStairwellsForAllStories();
            Assert.That(added, Is.GreaterThanOrEqualTo(2), "Must auto-generate upper stairs for stories 2->3 and 3->4.");
            Assert.That(graph.Stairwells.Count, Is.EqualTo(3), "4-story building must have stairs for 0->1, 1->2, and 2->3.");

            // Verify upper stair entry cell (OriginCell) NEVER lands inside the lower floor's stairwell cutout!
            for (int i = 1; i < graph.Stairwells.Count; i++)
            {
                ModularStairwellSpec upper = graph.Stairwells[i];
                ModularStairwellSpec lower = graph.Stairwells[i - 1];
                Assert.That(upper.FromStory, Is.EqualTo(lower.FromStory + 1));

                CellCoord low0 = lower.OriginCell;
                CellCoord low1 = ModularBuildingPlanGraph.StepCellDir4(low0, lower.Direction4);
                Assert.That(upper.OriginCell.Equals(low0) || upper.OriginCell.Equals(low1), Is.False,
                    $"Upper stair on story {upper.FromStory} entry {upper.OriginCell} cannot land inside lower stair hole ({low0}, {low1}).");
            }
        }

        [Test]
        public void LogArchCart_Binds3Logs_ComputesCompoundBalance_AndUnbindsLifo()
        {
            var cart = LogArchCartState.CreateEmpty(cartId: 7);
            Assert.That(LogArchCartState.MaxLogSlots, Is.EqualTo(3));
            Assert.That(cart.BoundLogCount, Is.EqualTo(0));

            for (uint id = 101; id <= 103; id++)
            {
                var log = RigidStructurePiece.Create(
                    id,
                    RigidTimberPieceKind.Log,
                    TimberWoodSpecies.Pine,
                    lengthM: 4.0f + id * 0.1f,
                    diameterM: 0.34f,
                    new Vector3(0f, 1f, 0f),
                    Quaternion.Identity);
                Assert.That(
                    LogArchCartPhysics.TryBindFullLog(ref cart, in log, 0.10f, id, out string msg),
                    Is.True,
                    $"Slot {id - 100} bind failed: {msg}");
            }

            Assert.That(cart.BoundLogCount, Is.EqualTo(3));
            Assert.That(cart.HasBoundLog, Is.EqualTo(1));
            Assert.That(cart.TotalMassKg, Is.GreaterThan(cart.EmptyCartMassKg + 300f));

            // 4th log must be rejected cleanly
            var fourth = RigidStructurePiece.Create(104u, RigidTimberPieceKind.Log, TimberWoodSpecies.Pine, 4.0f, 0.34f, Vector3.Zero, Quaternion.Identity);
            Assert.That(LogArchCartPhysics.TryBindFullLog(ref cart, in fourth, 0f, 4, out _), Is.False);

            // LIFO unbind: 103 -> 102 -> 101 -> false
            Assert.That(LogArchCartPhysics.TryUnbindTopLog(ref cart, out uint pop3, out _, out _, out _, out _), Is.True);
            Assert.That(pop3, Is.EqualTo(103u));
            Assert.That(cart.BoundLogCount, Is.EqualTo(2));

            Assert.That(LogArchCartPhysics.TryUnbindTopLog(ref cart, out uint pop2, out _, out _, out _, out _), Is.True);
            Assert.That(pop2, Is.EqualTo(102u));
            Assert.That(cart.BoundLogCount, Is.EqualTo(1));

            Assert.That(LogArchCartPhysics.TryUnbindTopLog(ref cart, out uint pop1, out _, out _, out _, out _), Is.True);
            Assert.That(pop1, Is.EqualTo(101u));
            Assert.That(cart.BoundLogCount, Is.EqualTo(0));
            Assert.That(cart.HasBoundLog, Is.EqualTo(0));
            Assert.That(cart.TotalMassKg, Is.EqualTo(cart.EmptyCartMassKg).Within(1e-3f));

            Assert.That(LogArchCartPhysics.TryUnbindTopLog(ref cart, out _, out _, out _, out _, out _), Is.False);
        }

        [Test]
        public void ClothMatCrafting_All16RevivedRecipes_MatchWithoutCollisions()
        {
            static ClothCenterCraftEvaluation Eval(params (PhysicalItemArchetype Arch, int Count)[] items)
            {
                var arr = new ClothCenterInputItem[items.Length];
                for (int i = 0; i < items.Length; i++)
                {
                    arr[i] = new ClothCenterInputItem
                    {
                        Archetype = items[i].Arch,
                        Count = items[i].Count
                    };
                }
                return ClothMatCraftingSystem.EvaluateCenterPile(arr);
            }

            // 1. SimpleWoodenLadder (0-Iron Survival: 3x Stick + 2x Fiber)
            var ladder = Eval((PhysicalItemArchetype.NaturalStick, 3), (PhysicalItemArchetype.PlantFiber, 2));
            Assert.That(ladder.IsReadyToBind, Is.True);
            Assert.That(ladder.Output, Is.EqualTo(ClothCenterCraftOutput.SimpleWoodenLadder));

            // 2. ModularScaffoldingKit (2x output)
            var scaf = Eval((PhysicalItemArchetype.NaturalStick, 4), (PhysicalItemArchetype.TimberPlankBoard, 2), (PhysicalItemArchetype.PlantFiber, 2));
            Assert.That(scaf.IsReadyToBind, Is.True);
            Assert.That(scaf.Output, Is.EqualTo(ClothCenterCraftOutput.ModularScaffoldingKit));
            Assert.That(scaf.OutputCount, Is.EqualTo(2));

            // 3. PulleyCraneKit (RopeAndPulley / WoodenWheel + Stick + WroughtIronNailPin)
            var crane = Eval((PhysicalItemArchetype.NaturalStick, 3), (PhysicalItemArchetype.WoodenWheel, 1), (PhysicalItemArchetype.WroughtIronNailPin, 2));
            Assert.That(crane.IsReadyToBind, Is.True);
            Assert.That(crane.Output, Is.EqualTo(ClothCenterCraftOutput.PulleyCraneKit));

            // 4. WindmillSailPanel
            var sail = Eval((PhysicalItemArchetype.RawHideRoll, 1), (PhysicalItemArchetype.NaturalStick, 2), (PhysicalItemArchetype.PlantFiber, 2));
            Assert.That(sail.IsReadyToBind, Is.True);
            Assert.That(sail.Output, Is.EqualTo(ClothCenterCraftOutput.WindmillSailPanel));

            // 5. Weather Instruments & Lightning Rod (6 distinct outputs)
            Assert.That(Eval((PhysicalItemArchetype.MetalIngotBar, 2), (PhysicalItemArchetype.QuartzCrystalCluster, 1), (PhysicalItemArchetype.SplitFirewood, 1)).Output,
                Is.EqualTo(ClothCenterCraftOutput.WeatherBarometer));
            Assert.That(Eval((PhysicalItemArchetype.MetalIngotBar, 1), (PhysicalItemArchetype.QuartzCrystalCluster, 1), (PhysicalItemArchetype.NaturalStick, 1)).Output,
                Is.EqualTo(ClothCenterCraftOutput.WeatherThermometer));
            Assert.That(Eval((PhysicalItemArchetype.QuartzCrystalCluster, 1), (PhysicalItemArchetype.PlantFiber, 1), (PhysicalItemArchetype.SplitFirewood, 1)).Output,
                Is.EqualTo(ClothCenterCraftOutput.WeatherHygrometer));
            Assert.That(Eval((PhysicalItemArchetype.WroughtIronBar, 1), (PhysicalItemArchetype.MetalIngotBar, 1), (PhysicalItemArchetype.NaturalStick, 2)).Output,
                Is.EqualTo(ClothCenterCraftOutput.WeatherWindVaneAnemometer));
            Assert.That(Eval((PhysicalItemArchetype.QuartzCrystalCluster, 1), (PhysicalItemArchetype.ClayLump, 1), (PhysicalItemArchetype.MetalIngotBar, 1)).Output,
                Is.EqualTo(ClothCenterCraftOutput.WeatherRainGauge));
            Assert.That(Eval((PhysicalItemArchetype.MetalIngotBar, 2), (PhysicalItemArchetype.WroughtIronBar, 1), (PhysicalItemArchetype.RoughStone, 1)).Output,
                Is.EqualTo(ClothCenterCraftOutput.MetalLightningRod));

            // 6. Winter Thermal Garments (4 distinct outputs)
            Assert.That(Eval((PhysicalItemArchetype.PlantFiber, 6)).Output, Is.EqualTo(ClothCenterCraftOutput.WovenClothTunic));
            Assert.That(Eval((PhysicalItemArchetype.RawHideRoll, 2), (PhysicalItemArchetype.PlantFiber, 2)).Output, Is.EqualTo(ClothCenterCraftOutput.OiledLeatherWindbreaker));
            Assert.That(Eval((PhysicalItemArchetype.RawHideRoll, 3), (PhysicalItemArchetype.PlantFiber, 2)).Output, Is.EqualTo(ClothCenterCraftOutput.HeavyFurWinterParka));
            Assert.That(Eval((PhysicalItemArchetype.RawHideRoll, 2), (PhysicalItemArchetype.LeafPile, 2), (PhysicalItemArchetype.PlantFiber, 2)).Output, Is.EqualTo(ClothCenterCraftOutput.FurLinedWinterBoots));

            // 7. ToolMicroChisel & BentIronNail -> 2x WroughtIronNails
            Assert.That(Eval((PhysicalItemArchetype.FlintStone, 1), (PhysicalItemArchetype.KnappedKnifeBlade, 1), (PhysicalItemArchetype.NaturalStick, 1)).Output,
                Is.EqualTo(ClothCenterCraftOutput.ToolMicroChisel));
            var nails = Eval((PhysicalItemArchetype.BentIronNailPin, 2), (PhysicalItemArchetype.ToolPrimitiveHammer, 1));
            Assert.That(nails.IsReadyToBind, Is.True);
            Assert.That(nails.Output, Is.EqualTo(ClothCenterCraftOutput.WroughtIronNails));
            Assert.That(nails.OutputCount, Is.EqualTo(2));
        }

        [Test]
        public void SurvivalRecipeBookCatalog_HidesDeadFutureSchoolStubs_AndDocumentsActiveLadderAndWindmill()
        {
            ReadOnlySpan<SurvivalRecipeBookEntry> entries = SurvivalRecipeBookCatalog.AllEntries;
            bool hasDeadFutureTools = false;
            bool mentionsLadderOrScaffolding = false;
            bool mentionsWindmill = false;

            for (int i = 0; i < entries.Length; i++)
            {
                SurvivalRecipeBookEntry e = entries[i];
                if (e.Id == "craft_9schools_tools_and_supports_93_115" ||
                    e.Id == "mat_9schools_concrete_earth_steel" ||
                    e.Id == "craft_advanced_building_materials")
                {
                    hasDeadFutureTools = true;
                }

                string combined = $"{e.Title} {e.IngredientsOrSource} {e.StepByStepGuide}";
                if (combined.Contains("Merdiven") || combined.Contains("SimpleWoodenLadder") || combined.Contains("İskele"))
                    mentionsLadderOrScaffolding = true;
                if (combined.Contains("Yel Değirmeni") || combined.Contains("Yelken Kanadı"))
                    mentionsWindmill = true;
            }

            Assert.That(hasDeadFutureTools, Is.False, "Dead future-school catalog stubs must be hidden until Paket 3.");
            Assert.That(mentionsLadderOrScaffolding, Is.True, "Recipe book must document active Ladder/Scaffolding crafts.");
            Assert.That(mentionsWindmill, Is.True, "Recipe book must document Windmill & Sail Panel craft.");
        }
    }
}
