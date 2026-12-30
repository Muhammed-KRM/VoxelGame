#nullable enable
using System;
using System.IO;
using System.Numerics;
using NUnit.Framework;
using Stratocraft.Character;
using Stratocraft.Core.Construction;
using Stratocraft.WorldGen;

namespace Stratocraft.StandaloneCoreTests
{
    [TestFixture]
    public sealed class AlanAFoundationAndSkyscraper5N1KTests
    {
        [Test]
        public void T_A1_FoundationTiers_1To24_GaplessPitDepth_AutoUpgrade_AndSlendernessLock()
        {
            for (int s = 1; s <= 24; s++)
            {
                float minBase = s <= 2 ? 6.4f : (s <= 8 ? 12.8f : 24.0f);
                FoundationTierSpec spec = TerrainBedrockProfile.ComputeFoundationTierSpec(
                    s, StructuralSystemKind.RcMomentFrame, minBase, bedrockDepthM: 18.0f);

                float expectedPit = spec.BasementStoryCount == 0
                    ? TerrainBedrockProfile.GrobetonThicknessM + spec.RaftThicknessM + (spec.SubasmanTotalHeightM - spec.SubasmanExposedM)
                    : TerrainBedrockProfile.GrobetonThicknessM + spec.RaftThicknessM + spec.BasementStoryCount * TerrainBedrockProfile.StoryHeightM - spec.SubasmanExposedM;

                Assert.That(spec.PitDepthM, Is.EqualTo(expectedPit).Within(0.001f),
                    $"Story {s}: PitDepthM must follow gapless formula.");
                Assert.That(spec.IsSlendernessBlocked, Is.False,
                    $"Story {s} on {minBase}m base should satisfy H/B <= 8.0.");

                if (s <= 2) { Assert.That(spec.Tier, Is.EqualTo(1)); Assert.That(spec.PitDepthM, Is.EqualTo(1.30f).Within(0.001f)); }
                else if (s <= 4) { Assert.That(spec.Tier, Is.EqualTo(2)); Assert.That(spec.PitDepthM, Is.EqualTo(3.35f).Within(0.001f)); }
                else if (s <= 6) { Assert.That(spec.Tier, Is.EqualTo(3)); Assert.That(spec.PitDepthM, Is.EqualTo(3.45f).Within(0.001f)); Assert.That(spec.RequiresBoredPiles, Is.True); }
                else if (s <= 8) { Assert.That(spec.Tier, Is.EqualTo(3)); Assert.That(spec.PitDepthM, Is.EqualTo(6.40f).Within(0.001f)); Assert.That(spec.RequiresBoredPiles, Is.True); }
                else
                {
                    Assert.That(spec.Tier, Is.EqualTo(4));
                    Assert.That(spec.SystemKind, Is.EqualTo(StructuralSystemKind.CompositeCoreOutrigger),
                        $"Story {s} must auto-upgrade to CompositeCoreOutrigger.");
                    Assert.That(spec.OutriggerInterval, Is.EqualTo(4));
                    Assert.That(spec.RequiresRockSockets, Is.True);
                }
            }

            // Narinlik kilidi (H/B > 8.0 reddedilir)
            FoundationTierSpec tooSlender = TerrainBedrockProfile.ComputeFoundationTierSpec(
                24, StructuralSystemKind.CompositeCoreOutrigger, minFootprintDimM: 6.0f, bedrockDepthM: 18.0f);
            Assert.That(tooSlender.IsSlendernessBlocked, Is.True);

            // Daglik 6.0m anakaya: fazla bodrum zemin ustu podyuma cevrilir
            FoundationTierSpec mountain24 = TerrainBedrockProfile.ComputeFoundationTierSpec(
                24, StructuralSystemKind.CompositeCoreOutrigger, minFootprintDimM: 24.0f, bedrockDepthM: TerrainBedrockProfile.MountainBedrockDepthM);
            Assert.That(mountain24.PitDepthM, Is.LessThanOrEqualTo(6.001f));
            Assert.That(mountain24.PodiumStories, Is.GreaterThan(0));
            Assert.That(mountain24.BasementStoryCount + mountain24.PodiumStories, Is.EqualTo(4));
        }

        [Test]
        public void T_A2_HighRiseWind_Z03_OutriggerFixed4_Cascade24()
        {
            Assert.That(TerrainBedrockProfile.ComputePlannedOutriggerCount(24), Is.EqualTo(5)); // 4,8,12,16,20
            Assert.That(TerrainBedrockProfile.IsOutriggerStory(24, 4), Is.True);
            Assert.That(TerrainBedrockProfile.IsOutriggerStory(24, 8), Is.True);
            Assert.That(TerrainBedrockProfile.IsOutriggerStory(24, 12), Is.True);
            Assert.That(TerrainBedrockProfile.IsOutriggerStory(24, 16), Is.True);
            Assert.That(TerrainBedrockProfile.IsOutriggerStory(24, 20), Is.True);
            Assert.That(TerrainBedrockProfile.IsOutriggerStory(24, 5), Is.False);
            Assert.That(TerrainBedrockProfile.ComputeDynamicCollapseCascadeLimit(24), Is.EqualTo(24));
            Assert.That(TerrainBedrockProfile.ComputeDynamicCollapseCascadeLimit(2), Is.EqualTo(4));

            float vBft9 = TerrainBedrockProfile.ComputeBeaufortWind10mMps(9);
            Assert.That(vBft9, Is.EqualTo(21.0f).Within(0.01f));

            TerrainBedrockProfile.EvaluateHighRiseWindOverturn(
                storyCount: 24, groundWind10mMps: vBft9, buildingWidthPerpToWindM: 24f,
                halfBaseWidthAlongWindM: 12f, totalAnchoredMassKg: 4_000_000f,
                rockSocketCount: 16, plannedOutriggers: 100, intactOutriggers: 49,
                out _, out float effWind49, out _, out bool warn49, out _);
            Assert.That(warn49, Is.True, "r=0.49 must raise outrigger warning.");
            Assert.That(float.IsFinite(effWind49), Is.True);

            TerrainBedrockProfile.EvaluateHighRiseWindOverturn(
                storyCount: 24, groundWind10mMps: vBft9, buildingWidthPerpToWindM: 24f,
                halfBaseWidthAlongWindM: 12f, totalAnchoredMassKg: 4_000_000f,
                rockSocketCount: 16, plannedOutriggers: 100, intactOutriggers: 34,
                out _, out float effWind34, out _, out bool warn34, out bool mustOverturn34);
            Assert.That(warn34, Is.True);
            Assert.That(mustOverturn34, Is.True, "r=0.34 must force overturn.");
            Assert.That(float.IsPositiveInfinity(effWind34), Is.True);
        }

        [Test]
        public void T_A3_PitColumns1m_90PctGate_CornerTol050_AndTntSwell125()
        {
            var tracker = new FoundationPitColumnTracker(0, 0, 24, 24, baseGroundY: 10f, targetPitDepthM: 3.0f);
            Assert.That(tracker.ColumnCount, Is.EqualTo(576));
            Assert.That(tracker.RequiredM3, Is.EqualTo(24f * 24f * 3.0f).Within(0.01f));

            // Tum sutunlari hedefe kaz, bir koseyi sig birak -> kapi acilmaz!
            for (int x = 0; x < 24; x++)
            for (int z = 0; z < 24; z++)
            {
                float topY = (x == 23 && z == 23) ? 8.0f : 7.0f; // kose sadece 2.0m kazili (< 2.5m)
                tracker.OnTerrainVoxelChanged(x, z, topY);
            }
            Assert.That(tracker.IsFoundationPitGateSatisfied(out _, out _), Is.False,
                "Shallow exterior corner must block pit gate even when total ratio > 90%.");

            // Koseyi 2.55m kaz (0.50m tolerans icinde) -> kapi acilir!
            tracker.OnTerrainVoxelChanged(23, 23, 7.45f);
            Assert.That(tracker.IsFoundationPitGateSatisfied(out bool overDig, out _), Is.True);
            Assert.That(overDig, Is.False);

            // Asiri kazi uyarisi (> target + 0.50m)
            tracker.OnTerrainVoxelChanged(5, 5, 6.20f);
            Assert.That(tracker.IsFoundationPitGateSatisfied(out overDig, out float overDigM), Is.True);
            Assert.That(overDig, Is.True);
            Assert.That(overDigM, Is.EqualTo(0.30f).Within(0.01f));

            // TNT 1.25x gevseme katsayisi ve sinirsiz ExcavationSpoilPile
            Assert.That(TerrainBedrockProfile.TntVoxelExcavationRadiusSoilM, Is.EqualTo(3.80f).Within(0.001f));
            Assert.That(TerrainBedrockProfile.TntVoxelExcavationRadiusRockM, Is.EqualTo(2.80f).Within(0.001f));
            Assert.That(TerrainBedrockProfile.TntMaxMergedExcavationPiles, Is.EqualTo(12));
            Assert.That(TerrainBedrockProfile.ComputeSwellVolumeM3(100.0f), Is.EqualTo(125.0f).Within(0.01f));

            var spoil = new ExcavationSpoilPile { VolumeM3 = 900.0f, DistanceFromRimM = 1.5f };
            Assert.That(spoil.IsRimOverloadRisk, Is.True);
            spoil.DistanceFromRimM = 2.5f;
            Assert.That(spoil.IsRimOverloadRisk, Is.False);

            // Regresyon: TNT krateri kalan en yuksek kati Y'yi (orn. 10 -> 7) bildirdiginde kazi ilerlemesi artmali!
            var craterTracker = new FoundationPitColumnTracker(0, 0, 2, 2, baseGroundY: 10f, targetPitDepthM: 3.0f);
            craterTracker.OnTerrainVoxelChanged(0, 0, 7f); // 8,9,10 temizlendi -> kalan kati ust = 7
            Assert.That(craterTracker.ExcavatedM3, Is.EqualTo(3.0f).Within(0.01f));
            Assert.That(craterTracker.ExcavationRatio01, Is.EqualTo(3.0f / 12.0f).Within(0.01f));
        }

        [Test]
        public void T_A4_PitSlope_Hysteresis90_82_Cooldown12_Max3()
        {
            var tracker = new FoundationPitColumnTracker(0, 0, 8, 8, 10f, 4.0f);

            // %88 -> kapali
            tracker.EvaluateSlopeSloughStep(0.88f, false, false, 0f, out bool clod, out _, out _);
            Assert.That(tracker.IsSloughActive, Is.False);
            Assert.That(clod, Is.False);

            // %91 -> acik + 1. dokuntu (sideSlot = 0.90m)
            tracker.EvaluateSlopeSloughStep(0.91f, false, false, 1f, out clod, out float off, out float vol);
            Assert.That(tracker.IsSloughActive, Is.True);
            Assert.That(clod, Is.True);
            Assert.That(off, Is.EqualTo(0.90f).Within(0.01f));
            Assert.That(vol, Is.EqualTo(0.50f).Within(0.01f));

            // Cooldown icinde (5s) -> yeni dokuntu yok
            tracker.EvaluateSlopeSloughStep(0.83f, false, false, 5f, out clod, out _, out _);
            Assert.That(tracker.IsSloughActive, Is.True, "Risk 0.83 must remain active (close threshold is 0.82).");
            Assert.That(clod, Is.False);

            // 2. ve 3. dokuntu
            tracker.EvaluateSlopeSloughStep(0.83f, false, false, 13f, out clod, out _, out _);
            Assert.That(clod, Is.True);
            tracker.EvaluateSlopeSloughStep(0.83f, false, false, 25f, out clod, out _, out _);
            Assert.That(clod, Is.True);

            // 4. dokuntu engellenir (max 3 ardisik)
            tracker.EvaluateSlopeSloughStep(0.83f, false, false, 40f, out clod, out _, out _);
            Assert.That(clod, Is.False);
            Assert.That(tracker.ConsecutiveSloughCount, Is.EqualTo(3));

            // %81 -> kapanir ve sayac sifirlanir
            tracker.EvaluateSlopeSloughStep(0.81f, false, false, 41f, out _, out _, out _);
            Assert.That(tracker.IsSloughActive, Is.False);
            Assert.That(tracker.ConsecutiveSloughCount, Is.EqualTo(0));
        }

        [Test]
        public void T_A5_AlluviumBedrock18m_Tier4_RockSocketMoment()
        {
            FoundationTierSpec t4 = TerrainBedrockProfile.ComputeFoundationTierSpec(
                24, StructuralSystemKind.CompositeCoreOutrigger, minFootprintDimM: 24.0f,
                bedrockDepthM: TerrainBedrockProfile.AlluvialBedrockDepthM);

            Assert.That(t4.BasementStoryCount, Is.EqualTo(4));
            Assert.That(t4.PitDepthM, Is.EqualTo(12.45f).Within(0.001f));
            Assert.That(t4.PileLengthM, Is.EqualTo(7.05f).Within(0.001f),
                "Alluvial 18m - Pit 12.45m + 1.50m socket = 7.05m.");

            float momentNm = TerrainBedrockProfile.ComputeCoreAnchorMomentNm(10, halfBaseWidthAlongWindM: 12.0f);
            Assert.That(momentNm, Is.EqualTo(10f * 2_400_000f * 12.0f).Within(1.0f));
        }

        [Test]
        public void T_A6_Backfill50PctUnlocksShoring_AndStemWallUnderTunnel160m()
        {
            var tracker = new FoundationPitColumnTracker(0, 0, 8, 8, 10f, 3.0f);
            tracker.BackfillRatio01 = 0.49f;
            Assert.That(tracker.CanRemoveShoringPanel(out float refund), Is.False);
            Assert.That(refund, Is.EqualTo(0f));

            tracker.BackfillRatio01 = 0.50f;
            Assert.That(tracker.CanRemoveShoringPanel(out refund), Is.True);
            Assert.That(refund, Is.EqualTo(1.0f));

            // Perde alti 0.50m adim: 4 bosluk (2.0m >= 1.60m) -> cokmeli
            Assert.That(TerrainBedrockProfile.IsStemWallSegmentUndermined(stackalloc bool[] { true, false, false, false, false, true }), Is.True);
            // 3 bosluk (1.50m < 1.60m, 3/6 = 50% < 60%) -> ayakta
            Assert.That(TerrainBedrockProfile.IsStemWallSegmentUndermined(stackalloc bool[] { true, false, false, false, true, true }), Is.False);
            // 4/6 = 66% >= 60% -> cokmeli
            Assert.That(TerrainBedrockProfile.IsStemWallSegmentUndermined(stackalloc bool[] { false, true, false, false, true, false }), Is.True);
        }

        [Test]
        public void T_A7_PaidSurvivalRebarLedger_NoDoubleRefund_NoCreativeTaint()
        {
            var ledger = new PaidSurvivalRebarLedger();
            for (int i = 0; i < 10; i++) ledger.OnSurvivalRebarPlaced(5, isCreativeMode: false);
            ledger.OnSurvivalRebarPlaced(5, isCreativeMode: true); // Creative sayilmaz
            ledger.OnRebarRemovedOrDestroyed(5); // 1 tanesi sokuldu -> 9 kaldi
            Assert.That(ledger.PaidSurvivalRebarByStory[5], Is.EqualTo(9));

            int refund1 = ledger.ConsumeShrinkRefund(newStoryCount: 2, oldStoryCount: 12);
            Assert.That(refund1, Is.EqualTo((int)MathF.Floor(9 * 0.70f))); // 6
            int refund2 = ledger.ConsumeShrinkRefund(newStoryCount: 2, oldStoryCount: 12);
            Assert.That(refund2, Is.EqualTo(0), "Double refund must be impossible.");
        }

        [Test]
        public void T_A8_HighRiseLogistics_CraneOverlap18m_SiteHoist42Mps_Guardrail_AndRockDrill148()
        {
            var logi = new Stage1HighRiseLogisticsController();
            Assert.That(logi.TryPlaceStation(HighRiseStationKind.TowerCrane, new Vector3(0, 0, 0), 30f, 1u, isSiegeable: true, out _, out _), Is.True);
            // Ayni bolgede <18m kot farki -> engellenir
            Assert.That(logi.TryPlaceStation(HighRiseStationKind.TowerCrane, new Vector3(20, 0, 0), 40f, 1u, isSiegeable: true, out _, out string blockMsg), Is.False);
            Assert.That(blockMsg, Does.Contain("18 m"));
            // >=18m kot farki -> izinli
            Assert.That(logi.TryPlaceStation(HighRiseStationKind.TowerCrane, new Vector3(20, 0, 0), 48f, 1u, isSiegeable: true, out _, out _), Is.True);

            // Beton dokumu 5. kat (storyIndex=4) erisim kapisi
            Assert.That(logi.CanPourConcreteAtStory(3, false, new Vector3(100, 0, 100)), Is.True);
            Assert.That(logi.CanPourConcreteAtStory(4, false, new Vector3(100, 0, 100)), Is.False);
            Assert.That(logi.CanPourConcreteAtStory(4, false, new Vector3(10, 0, 0)), Is.True);

            // Asansor serbest dusus: %8 drag, 42 m/s terminal tavan
            Stage1HighRiseLogisticsController.ComputeSiteHoistFreeFall(200f, out float vImp, out float eqH);
            Assert.That(vImp, Is.EqualTo(42.0f).Within(0.01f));
            Assert.That(eqH, Is.GreaterThan(80.0f));

            // SteamRockDrill = 148 & fallback 0.35x
            Assert.That(Stage1HighRiseLogisticsController.SteamRockDrillItemKindId, Is.EqualTo(148));
            string hotbarPath = Path.GetFullPath(Path.Combine(TestContext.CurrentContext.TestDirectory, "..", "..", "..", "..", "..", "Assets", "_Stratocraft", "Character", "Stage1VisualHotbarAndInventoryUi.cs"));
            Assert.That(File.ReadAllText(hotbarPath), Does.Contain("SteamRockDrill = 148"));
            Assert.That(Stage1HighRiseLogisticsController.ResolveRockDrillSpeedMultiplier(false, true, true), Is.EqualTo(0.35f).Within(0.001f));
            Assert.That(Stage1HighRiseLogisticsController.ResolveRockDrillSpeedMultiplier(true, false, false), Is.EqualTo(1.0f).Within(0.001f));

            // Kenar guvenligi korkuluk (storyIndex >= 4)
            Assert.That(Stage1HighRiseLogisticsController.EvaluateHighRiseEdgeSafety(4, false, false, false, out float expNo, out _), Is.False);
            Assert.That(expNo, Is.EqualTo(1.0f));
            Assert.That(Stage1HighRiseLogisticsController.EvaluateHighRiseEdgeSafety(4, false, false, true, out float expG, out _), Is.True);
            Assert.That(expG, Is.EqualTo(0.25f).Within(0.001f));

            // F2:604 katalog kaydi
            Assert.That((int)F2TestScenarioId.RC_FoundationTiersShowcase, Is.EqualTo(604));
        }

        [Test]
        public void T_A9_NoLegacyPneumaticRockDrillOrCreativeTaintedInNewFiles()
        {
            string repoRoot = Path.GetFullPath(Path.Combine(TestContext.CurrentContext.TestDirectory, "..", "..", "..", "..", ".."));
            string[] files =
            {
                Path.Combine(repoRoot, "Assets", "_Stratocraft", "WorldGen", "TerrainBedrockProfile.cs"),
                Path.Combine(repoRoot, "Assets", "_Stratocraft", "Character", "Stage1HighRiseLogisticsController.cs")
            };
            foreach (string f in files)
            {
                Assert.That(File.Exists(f), Is.True, $"Missing file: {f}");
                string text = File.ReadAllText(f);
                Assert.That(text.Contains("PneumaticRockDrill", StringComparison.Ordinal), Is.False, $"{f} must not reference PneumaticRockDrill.");
                Assert.That(text.Contains("CreativeTainted", StringComparison.Ordinal), Is.False, $"{f} must not reference CreativeTainted.");
            }
        }
    }
}
