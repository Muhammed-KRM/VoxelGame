#nullable enable
using System;
using System.IO;
using System.Numerics;
using NUnit.Framework;
using Stratocraft.Character;
using Stratocraft.Contracts.Items;
using Stratocraft.Inventory;
using Stratocraft.Inventory.Systems;
using Stratocraft.Physics.Materials;

namespace Stratocraft.StandaloneCoreTests
{
    [TestFixture]
    public sealed class AlanCBrickProduction5N1KTests
    {
        [Test]
        public void C1_C2_C4_ConstantsAnd1To1MoldCosts_MatchSpec()
        {
            Assert.That(BrickAndCeramicProcessCore.SunnyDryDurationSeconds, Is.EqualTo(900.0f));
            Assert.That(BrickAndCeramicProcessCore.BrazierDryDurationSeconds, Is.EqualTo(360.0f));
            Assert.That(BrickAndCeramicProcessCore.DryingHeatSourceRadiusM, Is.EqualTo(4.0f));
            Assert.That(BrickAndCeramicProcessCore.ClampKilnFiringDurationSec, Is.EqualTo(1080.0f));
            Assert.That(BrickAndCeramicProcessCore.KilnCooldownDecayRatePerSec, Is.EqualTo(0.0046f));
            Assert.That(BrickAndCeramicProcessCore.WheelbarrowBrickUnloadCapacity, Is.EqualTo(36));
            Assert.That(WheelbarrowCargoBuffer.MaxCapacity, Is.EqualTo(36));
            Assert.That(BrickAndCeramicProcessCore.DropImmunityDurationSec, Is.EqualTo(2.0f));
            Assert.That(BrickAndCeramicProcessCore.GreenBrickCrushImpactSpeedMps, Is.EqualTo(2.2f));
            Assert.That(BrickAndCeramicProcessCore.MinClampKilnSpacingMeters, Is.EqualTo(2.2f));
            Assert.That(BrickAndCeramicProcessCore.TorchDrenchedWetnessThreshold01, Is.EqualTo(0.70f));

            // 1:1 gerçek maliyet — indirim yok!
            Assert.That(BrickAndCeramicProcessCore.ComputeMoldMaterialCost(BrickMoldKind.BrickMold1), Is.EqualTo(1));
            Assert.That(BrickAndCeramicProcessCore.ComputeMoldMaterialCost(BrickMoldKind.BrickMold4), Is.EqualTo(4));
            Assert.That(BrickAndCeramicProcessCore.ComputeMoldMaterialCost(BrickMoldKind.BrickMold6), Is.EqualTo(6));
            Assert.That(BrickAndCeramicProcessCore.ComputeMoldMaterialCost(BrickMoldKind.CurvedTileMold), Is.EqualTo(1));
        }

        [Test]
        public void C4_AtomicMoldHold_AutoSands_AndTracksRawClayRisk()
        {
            BrickMoldInstance mold6 = default;
            Assert.That(BrickAndCeramicProcessCore.TryPlaceMold(ref mold6, BrickMoldKind.BrickMold6), Is.True);
            Span<DryingBrickSlot> slots = stackalloc DryingBrickSlot[6];

            Assert.That(BrickAndCeramicProcessCore.TryCompleteAtomicMoldHold(
                ref mold6, isAdobeMix: false, usedRawClay: false, slots, out DemoldResult resTempered), Is.True);
            Assert.That(resTempered.IntactGreenCount, Is.EqualTo(6));
            Assert.That(resTempered.RuinedStuckCount, Is.EqualTo(0));
            Assert.That(slots[0].UnderTemperedRisk, Is.False);
            Assert.That(slots[0].Moisture01, Is.EqualTo(BrickAndCeramicProcessCore.InitialGreenMoisture01).Within(1e-4f));

            Assert.That(BrickAndCeramicProcessCore.TryCompleteAtomicMoldHold(
                ref mold6, isAdobeMix: false, usedRawClay: true, slots, out DemoldResult resRaw), Is.True);
            Assert.That(resRaw.IntactGreenCount, Is.EqualTo(6));
            Assert.That(slots[0].UnderTemperedRisk, Is.True);
            Assert.That(slots[0].UnderTemperedCrackRisk01, Is.EqualTo(0.20f).Within(1e-4f));

            BrickMoldInstance tileMold = default;
            Assert.That(BrickAndCeramicProcessCore.TryPlaceMold(ref tileMold, BrickMoldKind.CurvedTileMold), Is.True);
            Assert.That(BrickAndCeramicProcessCore.TryCompleteAtomicMoldHold(
                ref tileMold, isAdobeMix: true, usedRawClay: false, slots, out _), Is.False);
        }

        [Test]
        public void C5_DropImmunity_AndCrushYields_MatchSpec()
        {
            Assert.That(BrickAndCeramicProcessCore.ShouldCrushDroppedGreenBrick(dropImmunityTimer: 1.5f, isIntentionalThrow: true, impactSpeedMps: 10f), Is.False);
            Assert.That(BrickAndCeramicProcessCore.ShouldCrushDroppedGreenBrick(dropImmunityTimer: 0.0f, isIntentionalThrow: false, impactSpeedMps: 0.0f), Is.False);
            Assert.That(BrickAndCeramicProcessCore.ShouldCrushDroppedGreenBrick(dropImmunityTimer: 0.0f, isIntentionalThrow: false, impactSpeedMps: 2.2f), Is.True);
            Assert.That(BrickAndCeramicProcessCore.ShouldCrushDroppedGreenBrick(dropImmunityTimer: 0.0f, isIntentionalThrow: true, impactSpeedMps: 0.5f), Is.True);

            DryingBrickSlot wet = DryingBrickSlot.CreateGreen(isAdobe: false, isTile: false);
            Assert.That(BrickAndCeramicProcessCore.DropWetGreenBrickToClayLump(ref wet, out int clayWet, out int rubbleWet), Is.True);
            Assert.That(clayWet, Is.EqualTo(1));
            Assert.That(rubbleWet, Is.EqualTo(0));

            DryingBrickSlot dryAdobe = DryingBrickSlot.CreateGreen(isAdobe: true, isTile: false);
            dryAdobe.Moisture01 = BrickAndCeramicProcessCore.DryTargetMoistureAdobe01;
            Assert.That(BrickAndCeramicProcessCore.DropWetGreenBrickToClayLump(ref dryAdobe, out int clayDry, out int rubbleDry), Is.True);
            Assert.That(clayDry, Is.EqualTo(0));
            Assert.That(rubbleDry, Is.EqualTo(1));
        }

        [Test]
        public void C6_C7_DryingRackPoses_Colors_RealDurations_StormInner12_AndCollapseYield()
        {
            BrickAndCeramicProcessCore.GetDryingRackSlotLocalPose(0, out float x0, out float y0, out float z0);
            BrickAndCeramicProcessCore.GetDryingRackSlotLocalPose(4, out _, out float y4, out float z4);
            BrickAndCeramicProcessCore.GetDryingRackSlotLocalPose(8, out _, out float y8, out _);
            BrickAndCeramicProcessCore.GetDryingRackSlotLocalPose(16, out _, out float y16, out _);
            Assert.That(x0, Is.EqualTo(-0.57f).Within(1e-4f));
            Assert.That(y0, Is.EqualTo(0.491f).Within(1e-4f));
            Assert.That(y4, Is.EqualTo(0.491f).Within(1e-4f));
            Assert.That(z0, Is.EqualTo(-0.30f).Within(1e-4f));
            Assert.That(z4, Is.EqualTo(0.30f).Within(1e-4f));
            Assert.That(y8, Is.EqualTo(0.951f).Within(1e-4f));
            Assert.That(y16, Is.EqualTo(1.411f).Within(1e-4f));

            // Fırtınada iç 12 yuva öncelikli
            Span<byte> occ = stackalloc byte[24];
            int firstStormSlot = BrickAndCeramicProcessCore.SelectDryingRackSlotIndex(occ, isHighWindStorm: true);
            Assert.That(BrickAndCeramicProcessCore.IsDryingRackSlotOuterWindExposed(firstStormSlot), Is.False);
            Assert.That(firstStormSlot, Is.EqualTo(1));

            // Yıkım yield: Floor/Ceil
            BrickAndCeramicProcessCore.ComputeDryingRackCollapseYield(wetCount: 3, dryCount: 1, out int stakes, out int clay, out int intactDry, out int rubble);
            Assert.That(stakes, Is.EqualTo(2));
            Assert.That(clay, Is.EqualTo(3));
            Assert.That(intactDry, Is.EqualTo(0));
            Assert.That(rubble, Is.EqualTo(1));

            // Renk kodları + gerçek süreler (900s / 360s)
            DryingBrickSlot sun = DryingBrickSlot.CreateGreen(isAdobe: false, isTile: false);
            Assert.That(BrickAndCeramicProcessCore.GetDryingBrickColorHex(in sun), Is.EqualTo("#4A3321"));
            BrickAndCeramicProcessCore.StepDryingSlot(ref sun, dtSeconds: 900.0f, ambientTempC: 20f, isRaining: false);
            Assert.That(sun.Moisture01, Is.LessThanOrEqualTo(0.051f));
            Assert.That(BrickAndCeramicProcessCore.GetDryingBrickColorHex(in sun), Is.EqualTo("#D6B682"));

            DryingBrickSlot brazier = DryingBrickSlot.CreateGreen(isAdobe: false, isTile: false);
            BrickAndCeramicProcessCore.StepDryingSlot(ref brazier, dtSeconds: 360.0f, ambientTempC: 20f, isRaining: false, nearLitHeatSource: true);
            Assert.That(brazier.Moisture01, Is.LessThanOrEqualTo(0.051f));

            DryingBrickSlot frost = DryingBrickSlot.CreateGreen(isAdobe: false, isTile: false);
            BrickAndCeramicProcessCore.StepDryingSlot(ref frost, dtSeconds: 10.0f, ambientTempC: -5f, isRaining: false);
            Assert.That(frost.IsCracked, Is.True);
            Assert.That(BrickAndCeramicProcessCore.GetDryingBrickColorHex(in frost), Is.EqualTo("#5A544E"));
        }

        [Test]
        public void C9_C10_KilnSpacing_InitialFuel_WithdrawUnfired_AndSteamSpallReset()
        {
            var reg = new SiteStationAndPileRegistry();
            Assert.That(reg.TryPlaceEmptyClampKilnAtSite(new Vector3(0f, 0f, 0f), out uint k1, out _), Is.True);
            Assert.That(reg.ClampKilnsSpan[0].Kiln.FuelUnitsLoaded, Is.EqualTo(4));
            // < 2.2m reddedilir
            Assert.That(reg.TryPlaceEmptyClampKilnAtSite(new Vector3(1.5f, 0f, 0f), out _, out string tooClose), Is.False);
            Assert.That(tooClose, Does.Contain("2.2"));
            Assert.That(reg.TryPlaceEmptyClampKilnAtSite(new Vector3(2.3f, 0f, 0f), out _, out _), Is.True);

            // R2-QC1: Pişmemiş tuğlayı geri alma (nem korunur, sıfıra inince temizlenir)
            Assert.That(reg.TryLoadCarriedBrickIntoClampKiln(k1, 10, 0.20f, isTileBatch: false, confirmWetLoadOverride: false, out _, out bool wetWarn, out _), Is.False);
            Assert.That(wetWarn, Is.True);
            Assert.That(reg.TryLoadCarriedBrickIntoClampKiln(k1, 10, 0.20f, isTileBatch: false, confirmWetLoadOverride: true, out int loaded, out _, out _), Is.True);
            Assert.That(loaded, Is.EqualTo(10));

            Assert.That(reg.TryWithdrawUnfiredBricksFromClampKilnAtSite(k1, 4, out int wd1, out _, out float m1, out _), Is.True);
            Assert.That(wd1, Is.EqualTo(4));
            Assert.That(m1, Is.EqualTo(0.20f).Within(1e-3f));

            // R2-QC3: SteamSpallingOccurred yeni ıslak yüklemede sıfırlanır
            ClampKilnRecord k = BrickAndCeramicProcessCore.CreateEmptyClampKiln(false);
            k.SteamSpallingOccurred = true;
            Assert.That(BrickAndCeramicProcessCore.TryLoadBricksIntoClampKiln(ref k, 16, 0.20f, false, true, out _), Is.True);
            Assert.That(k.SteamSpallingOccurred, Is.False);
        }

        [Test]
        public void C13_C14_RealFiring_RainExtinguishCooldownFix_ClinkerRule_Tnt_AndBurnDamage()
        {
            // Yağmurda sönen 650°C sıvasız ocak DONMAZ, Exp(-0.0046f * dt) ile soğur!
            ClampKilnRecord rainKiln = BrickAndCeramicProcessCore.CreateEmptyClampKiln(false);
            rainKiln.MudSealed = false;
            rainKiln.FuelUnitsLoaded = 8;
            Assert.That(BrickAndCeramicProcessCore.TryLoadBricksIntoClampKiln(ref rainKiln, 16, 0.05f, false, false, out _), Is.True);
            Assert.That(BrickAndCeramicProcessCore.TryIgniteKiln(ref rainKiln), Is.True);
            rainKiln.FiringProgress01 = 0.60f;
            rainKiln.CurrentTempC = 650f;
            rainKiln.CoolDownTempC = 650f;
            Assert.That(BrickAndCeramicProcessCore.TryApplyRainToClampKiln(ref rainKiln, 0.50f), Is.True);
            Assert.That(rainKiln.IsLit, Is.False);
            Assert.That(rainKiln.FuelUnitsLoaded, Is.EqualTo(4));
            Assert.That(rainKiln.FiringProgress01, Is.EqualTo(0.30f).Within(1e-4f));
            BrickAndCeramicProcessCore.StepKilnFiringAndCooldown(ref rainKiln, dtSeconds: 660.0f, ambientTempC: 20f);
            Assert.That(rainKiln.CurrentTempC, Is.LessThan(65f));

            // 950°C -> <65°C cooldown (~660s)
            ClampKilnRecord fired = BrickAndCeramicProcessCore.CreateEmptyClampKiln(false);
            fired.FuelUnitsLoaded = 8;
            Assert.That(BrickAndCeramicProcessCore.TryLoadBricksIntoClampKiln(ref fired, 16, 0.05f, false, false, out _), Is.True);
            fired.MudSealed = true;
            Assert.That(BrickAndCeramicProcessCore.TryIgniteKiln(ref fired), Is.True);
            BrickAndCeramicProcessCore.StepKilnFiringAndCooldown(ref fired, dtSeconds: 1080.0f, forcedTargetTempC: 950f, ambientTempC: 20f);
            Assert.That(fired.IsFiringComplete, Is.True);
            Assert.That(fired.Outcome, Is.EqualTo(KilnFiringOutcome.ProperlyFiredTerracotta));
            Assert.That(fired.WoodAshEmitted, Is.GreaterThanOrEqualTo(1));

            // >80°C maşasız -> 8 HP yanık + DroppedHotBrick
            KilnUnloadAttemptResult burn = BrickAndCeramicProcessCore.TryUnloadFiredBricks(ref fired, 4, usingIronTongs: false);
            Assert.That(burn.Succeeded, Is.False);
            Assert.That(burn.BurnDamageHp, Is.EqualTo(8.0f));
            Assert.That(burn.DroppedHotBrick, Is.True);

            // 65..80°C maşasız -> 0 HP red
            fired.CoolDownTempC = 72f;
            KilnUnloadAttemptResult warmReject = BrickAndCeramicProcessCore.TryUnloadFiredBricks(ref fired, 4, usingIronTongs: false);
            Assert.That(warmReject.Succeeded, Is.False);
            Assert.That(warmReject.BurnDamageHp, Is.EqualTo(0f));

            // 660s Newton cooldown
            fired.CurrentTempC = 950f;
            fired.CoolDownTempC = 950f;
            BrickAndCeramicProcessCore.StepKilnFiringAndCooldown(ref fired, dtSeconds: 660.0f, ambientTempC: 20f);
            Assert.That(fired.CurrentTempC, Is.LessThan(65f));

            // Klinker YALNIZCA kalıcı kâgir fırın + körük/kömür + >=1400°C
            ClampKilnRecord tempClamp = BrickAndCeramicProcessCore.CreateEmptyClampKiln(false);
            tempClamp.FuelUnitsLoaded = 8;
            Assert.That(BrickAndCeramicProcessCore.TryLoadBricksIntoClampKiln(ref tempClamp, 16, 0.05f, false, false, out _), Is.True);
            tempClamp.MudSealed = true;
            Assert.That(BrickAndCeramicProcessCore.TryIgniteKiln(ref tempClamp), Is.True);
            BrickAndCeramicProcessCore.StepKilnFiringAndCooldown(ref tempClamp, dtSeconds: 1080.0f, forcedTargetTempC: 1450f);
            Assert.That(tempClamp.Outcome, Is.EqualTo(KilnFiringOutcome.ProperlyFiredTerracotta));

            ClampKilnRecord permBellows = BrickAndCeramicProcessCore.CreateEmptyClampKiln(true);
            permBellows.HasBellowsOrCoal = true;
            permBellows.FuelUnitsLoaded = 8;
            BrickAndCeramicProcessCore.TryLoadBricksIntoClampKiln(ref permBellows, 16, 0.05f, false, false, out _);
            BrickAndCeramicProcessCore.TryIgniteKiln(ref permBellows);
            BrickAndCeramicProcessCore.StepKilnFiringAndCooldown(ref permBellows, dtSeconds: 1080.0f, forcedTargetTempC: 1450f);
            Assert.That(permBellows.Outcome, Is.EqualTo(KilnFiringOutcome.OverfiredClinker));

            // TNT her durumda doğru enkaz
            ClampKilnRecord hotTnt = BrickAndCeramicProcessCore.CreateEmptyClampKiln(false);
            hotTnt.TotalLoadedBricks = 20;
            hotTnt.IsLit = true;
            hotTnt.CurrentTempC = 500f;
            BrickAndCeramicProcessCore.TryDetonateTntOnClampKiln(ref hotTnt, out int hotRub, out int hotClay, out float hotDmg, out float hotRad);
            Assert.That(hotRub, Is.EqualTo(12));
            Assert.That(hotClay, Is.EqualTo(0));
            Assert.That(hotDmg, Is.EqualTo(8.0f));
            Assert.That(hotRad, Is.EqualTo(3.5f));

            ClampKilnRecord coldTnt = BrickAndCeramicProcessCore.CreateEmptyClampKiln(false);
            coldTnt.TotalLoadedBricks = 20;
            BrickAndCeramicProcessCore.TryDetonateTntOnClampKiln(ref coldTnt, out int coldRub, out int coldClay, out float coldDmg, out _);
            Assert.That(coldRub, Is.EqualTo(10));
            Assert.That(coldClay, Is.EqualTo(10));
            Assert.That(coldDmg, Is.EqualTo(0f));
        }

        [Test]
        public void C5_WheelbarrowMoisture01_AndF2Catalog601To603_Exist()
        {
            var buf = new WheelbarrowCargoBuffer();
            Assert.That(buf.TryPush(74, 0, default), Is.True);
            Assert.That(buf.TrySetMoisture(0, 0.21f), Is.True);
            Assert.That(buf.GetAt(0).Moisture01, Is.EqualTo(0.21f).Within(1e-4f));

            Assert.That(F2GeneralTestMenuCatalog.TryGetScenario(F2TestScenarioId.U4_DryingRackEmptyAndHalfFilled, out _), Is.True);
            Assert.That(F2GeneralTestMenuCatalog.TryGetScenario(F2TestScenarioId.U4_FastDryAllRacksPlus900s, out _), Is.True);
            Assert.That(F2GeneralTestMenuCatalog.TryGetScenario(F2TestScenarioId.U4_ClampKilnWetOverrideSteamTest, out _), Is.True);
            Assert.That((int)F2TestScenarioId.U4_DryingRackEmptyAndHalfFilled, Is.EqualTo(601));
            Assert.That((int)F2TestScenarioId.U4_FastDryAllRacksPlus900s, Is.EqualTo(602));
            Assert.That((int)F2TestScenarioId.U4_ClampKilnWetOverrideSteamTest, Is.EqualTo(603));
        }

        [Test]
        public void C15_NoCreativeTainted_NoTrySandMold_InProductionCode()
        {
            string repoRoot = Path.GetFullPath(Path.Combine(TestContext.CurrentContext.TestDirectory, "..", "..", "..", "..", ".."));
            string brickCore = File.ReadAllText(Path.Combine(repoRoot, "Assets", "_Stratocraft", "Physics", "Materials", "BrickAndCeramicProcessCore.cs"));
            string siteRig = File.ReadAllText(Path.Combine(repoRoot, "Assets", "_Stratocraft", "Character", "Stage1TimberSiteRigController.cs"));

            Assert.That(brickCore, Does.Not.Contain("TrySandMold"));
            Assert.That(brickCore, Does.Not.Contain("CreativeTainted"));
            Assert.That(siteRig, Does.Not.Contain("TrySandMold"));
            Assert.That(siteRig, Does.Not.Contain("CreativeTainted"));
            Assert.That(siteRig, Does.Not.Contain("1b) Hotbar slotunda"));
        }

        [Test]
        public void UserBugFix_ClayLumpSubId_MoldCrateNotFormworkBoard_KilnPromptElseIf()
        {
            string repoRoot = Path.GetFullPath(Path.Combine(TestContext.CurrentContext.TestDirectory, "..", "..", "..", "..", ".."));
            string siteRig = File.ReadAllText(Path.Combine(repoRoot, "Assets", "_Stratocraft", "Character", "Stage1TimberSiteRigController.cs"));
            string invUi = File.ReadAllText(Path.Combine(repoRoot, "Assets", "_Stratocraft", "Character", "Stage1VisualHotbarAndInventoryUi.cs"));
            string playCtrl = File.ReadAllText(Path.Combine(repoRoot, "Assets", "_Stratocraft", "Character", "Stage1InteractivePlayController.cs"));

            // 1. Raw clay counts SubId != 1 (so world-mined SubId == MaterialIdCatalog.Clay works!)
            Assert.That(invUi, Does.Contain("public int CountRawClayInInventory()"));
            Assert.That(invUi, Does.Contain("s.SubId != 1"));
            Assert.That(siteRig, Does.Contain("CountItemInInventory(InventoryItemKind.ClayLump, 0, ignoreSubId: true)"));
            Assert.That(siteRig, Does.Not.Contain("CountItemInInventory(InventoryItemKind.ClayLump, 0, ignoreSubId: false)"));
            Assert.That(siteRig, Does.Contain("Kalıplanıyor ({stage})... %{prog * 100f:0} [{bar}]"));

            // 2. BrickMold dismantle carries MoldCrate with itemKindId: 0 (NOT TimberFormworkBoard!) and [G] re-places real BrickMold
            Assert.That(siteRig, Does.Not.Contain("(ushort)InventoryItemKind.TimberFormworkBoard"));
            Assert.That(playCtrl, Does.Contain("carryBeforeDrop.Kind == CarryKind.MoldCrate"));
            Assert.That(playCtrl, Does.Contain("_timberSiteRigCtrl.TryPlaceBrickMoldVisual(moldKind, moldDropPos"));

            // 3. ClampKiln prompt/badges/interact delegate to ClampKilnEvaluator.Evaluate so IsLit / IsFiringComplete are NEVER overwritten by Hazir/Atesle
            string evaluatorSrc = File.ReadAllText(Path.Combine(repoRoot, "Assets", "_Stratocraft", "Physics", "Materials", "ClampKilnEvaluator.cs"));
            Assert.That(siteRig, Does.Contain("ClampKilnEvaluator.Evaluate("));
            Assert.That(evaluatorSrc, Does.Contain("if (kiln.TotalLoadedBricks <= 0) return ClampKilnFsmState.Empty;"));
            Assert.That(siteRig, Does.Not.Contain("}\n                    if (k.TotalLoadedBricks <= 0)"));
            Assert.That(siteRig, Does.Not.Contain("}\r\n                    if (k.TotalLoadedBricks <= 0)"));
        }
    }
}
