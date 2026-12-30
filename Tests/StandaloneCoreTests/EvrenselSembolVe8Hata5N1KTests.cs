#nullable enable
using System;
using System.Collections.Generic;
using System.Numerics;
using NUnit.Framework;
using Stratocraft.Character;
using Stratocraft.Core.Construction;
using Stratocraft.Physics.RigidTimber;
using Stratocraft.UI.Config;

namespace Stratocraft.StandaloneCoreTests
{
    [TestFixture]
    public sealed class EvrenselSembolVe8Hata5N1KTests
    {
        [Test]
        public void PromptBuilder_Modes_Categories_Priority_Max8_And_HoldSuppression()
        {
            var b = new WorldInteractionPromptBuilder();
            b.BeginFrame();
            b.SubmitSimple(InteractionPromptCategory.Station, InteractionActionGlyph.DismantleRecycle, "[K]", "Sok", 4);
            b.SubmitSimple(InteractionPromptCategory.Station, InteractionActionGlyph.IgniteFire, "[E]", "Yak", 2);
            b.SubmitSimple(InteractionPromptCategory.Station, InteractionActionGlyph.CycleMode, "[R]", "Tarif", 3);
            b.SubmitSimple(InteractionPromptCategory.Station, InteractionActionGlyph.BlockedStop, "[E]", "DOLU", 1, isBlocked: true);
            b.SubmitSimple(InteractionPromptCategory.GroundItem, InteractionActionGlyph.PickupHand, "[E]", "Al", 2);
            b.SubmitSimple(InteractionPromptCategory.Structure, InteractionActionGlyph.DoorOpen, "[E]", "Kapi", 2);
            b.SubmitSimple(InteractionPromptCategory.Terrain, InteractionActionGlyph.BreakHammer, "[LMB]", "Kaz", 2);
            b.SubmitSimple(InteractionPromptCategory.VehicleMachine, InteractionActionGlyph.DriveWheel, "[E]", "Sur", 2);
            // 9. rozet reddedilmeli (max 8)
            Assert.That(b.SubmitSimpleReturn(InteractionPromptCategory.Station, InteractionActionGlyph.KeyCap, "[X]", "Tasma", 4), Is.False);

            // AlwaysOn + tum kategoriler (0x3F)
            int cAll = b.ResolveVisibleBadges(promptMode: 0, categoryMask: 0x3F, isF3Open: false);
            Assert.That(cAll, Is.EqualTo(8));
            Assert.That(b.GetVisibleBadge(0).PriorityRank, Is.EqualTo(1));
            Assert.That(b.GetVisibleBadge(0).IsBlocked, Is.True);
            Assert.That(b.GetVisibleBadge(7).PriorityRank, Is.EqualTo(4));

            // OnlyWhenF3Open
            Assert.That(b.ResolveVisibleBadges(promptMode: 1, categoryMask: 0x3F, isF3Open: false), Is.EqualTo(0));
            Assert.That(b.ResolveVisibleBadges(promptMode: 1, categoryMask: 0x3F, isF3Open: true), Is.EqualTo(8));

            // Off
            Assert.That(b.ResolveVisibleBadges(promptMode: 2, categoryMask: 0x3F, isF3Open: true), Is.EqualTo(0));

            // BlockedReason kapali (bit 5 = 0) -> DOLU rozeti gizlenir
            int noBlocked = b.ResolveVisibleBadges(promptMode: 0, categoryMask: 0x1F, isF3Open: false);
            Assert.That(noBlocked, Is.EqualTo(7));
            for (int i = 0; i < noBlocked; i++) Assert.That(b.GetVisibleBadge(i).IsBlocked, Is.False);

            // Yalnizca Station (bit1) + BlockedReason (bit5)
            int onlyStation = b.ResolveVisibleBadges(promptMode: 0, categoryMask: (1 << 1) | (1 << 5), isF3Open: false);
            Assert.That(onlyStation, Is.EqualTo(4));

            // Aktif basili tutma cubugu varken tum rozetler gizlenir
            b.SetActiveHold(0.45f, "Kaliplaniyor %45");
            Assert.That(b.ResolveVisibleBadges(promptMode: 0, categoryMask: 0x3F, isF3Open: true), Is.EqualTo(0));

            // 0-Tofu emoji temizleyici
            string clean = WorldInteractionPromptBuilder.StripEmojiAndTrim("🔥 Sahra Ocağı 🧱 [E] Yak", 40);
            Assert.That(clean, Does.Not.Contain("🔥"));
            Assert.That(clean, Does.Not.Contain("🧱"));
            Assert.That(clean, Does.Contain("Sahra Oca"));
        }

        [Test]
        public void UserSettingsConfig_PromptModeAnd6Categories_JsonRoundTrip()
        {
            var cfg = new UserSettingsConfig();
            cfg.GameplayAndHud.InteractionPromptMode = WorldInteractionPromptMode.OnlyWhenF3Open;
            cfg.GameplayAndHud.PromptCatGroundItems = false;
            cfg.GameplayAndHud.PromptCatStations = true;
            cfg.GameplayAndHud.PromptCatStructures = false;
            cfg.GameplayAndHud.PromptCatTerrainAndNature = true;
            cfg.GameplayAndHud.PromptCatVehiclesAndMachines = false;
            cfg.GameplayAndHud.PromptCatBlockedReasons = true;

            byte mask = cfg.GameplayAndHud.ComputePromptCategoryMask();
            Assert.That(mask, Is.EqualTo((1 << 1) | (1 << 3) | (1 << 5)));

            string json = cfg.ToJson(indented: false);
            Assert.That(UserSettingsConfig.TryFromJson(json, out UserSettingsConfig loaded), Is.True);
            Assert.That(loaded.GameplayAndHud.InteractionPromptMode, Is.EqualTo(WorldInteractionPromptMode.OnlyWhenF3Open));
            Assert.That(loaded.GameplayAndHud.ComputePromptCategoryMask(), Is.EqualTo(mask));
        }

        [Test]
        public void ReinforcedConcretePlanEmitter_EmitsDeepRaftAndStemWallAndSumpStep()
        {
            var graph = new ModularBuildingPlanGraph();
            var probe = default(FlatTerrainProbe);
            graph.Clear();
            Assert.That(graph.TrySetBuildingSchool(BuildingSchoolPlanKind.ReinforcedConcrete), Is.True);
            Assert.That(graph.TryAddRoomRectFullHeightToStory(1, new CellCoord(0, 0), new CellCoord(3, 3), in probe), Is.True);
            graph.AutoEnsureStairwellsForAllStories();
            graph.RebuildTopologyAndPostsSinglePass(in probe);

            var roofSolver = new ModularRoofFramingSolver();
            var roofResult = new ModularRoofFramingResult();
            var emitter = new ReinforcedConcretePlanEmitter { IsSteelFrameVariant = false };

            var elements = new List<PlanElementEmit>(512);
            var zones = new List<PlanCoverageZoneSpec>(32);
            var openings = new List<PlanOpeningEmit>(16);
            var macros = new List<PlannerMacroVolume>(512);
            var dagEmits = new List<StructuredPlanEmit>(512);
            var dagEdges = new List<DagEdgePair>(1024);
            emitter.EmitModular(graph, roofSolver, roofResult, elements, zones, openings, macros, dagEmits, dagEdges);

            float gY = graph.BaseGroundY;
            bool foundDeepRaft = false;
            bool foundStemWall = false;
            bool foundSumpStep = false;
            for (int i = 0; i < elements.Count; i++)
            {
                var el = elements[i];
                if (el.Kind != PlanElementKind.ConcreteFoundationSlab) continue;
                float botY = el.Position.Y - el.HalfExtents.Y;
                float topY = el.Position.Y + el.HalfExtents.Y;
                if (MathF.Abs(botY - (gY - 1.60f)) < 0.08f && MathF.Abs(topY - (gY - 1.10f)) < 0.08f)
                    foundDeepRaft = true;
                if (MathF.Abs(el.HalfExtents.Y - 0.47f) < 0.05f && MathF.Abs(topY - (gY - 0.16f)) < 0.08f && el.IsGrounded)
                    foundStemWall = true;
                if (MathF.Abs(el.HalfExtents.Y - 0.275f) < 0.04f && el.IsGrounded)
                    foundSumpStep = true;
            }
            Assert.That(foundDeepRaft, Is.True, "Radye temel plagi -1.60m .. -1.10m kotunda olmali!");
            Assert.That(foundStemWall, Is.True, "Cevre temel perdesi -1.10m .. 0.00m (1.10m yukseklik) emit edilmeli!");
            Assert.That(foundSumpStep, Is.True, "Softlock onleme 0.55m bakim basamagi emit edilmeli!");
        }

        private readonly struct FlatTerrainProbe : ITerrainProbeSource
        {
            public TerrainProbeResult Sample(Vector2 worldXZ) => new TerrainProbeResult
            {
                GroundY = 10f,
                IsWater = false,
                IsSteepCliff = false
            };
        }
    }

    internal static class WorldInteractionPromptBuilderTestExt
    {
        public static bool SubmitSimpleReturn(
            this WorldInteractionPromptBuilder b,
            InteractionPromptCategory cat,
            InteractionActionGlyph glyph,
            string key,
            string label,
            byte rank)
            => b.Submit(new InteractionPromptBadge(cat, glyph, key, label, rank));
    }
}
