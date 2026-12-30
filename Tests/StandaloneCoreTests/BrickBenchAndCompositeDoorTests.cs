#nullable enable
using System;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using Stratocraft.Core.Constants;
using Stratocraft.Core.Logging;
using Stratocraft.Physics.Materials;
using Stratocraft.Physics.RigidTimber;

namespace Stratocraft.StandaloneCoreTests
{
    /// <summary>
    /// Faz U4, U5 &amp; U6 Sözleşme Testleri (DOK4 §8.4):
    /// - T-U13..T-U18: Tuğla/kiremit kalıplama-kumlama, kurutma-yağmur-don, Clamp Kiln pişirme-buhar patlaması-yanık-kül,
    ///                 4-yüz Kesme Taş, Odun Külü Potaslı Cam ve &gt;900 °C Kızgın Çelik dövme/kaynak.
    /// - T-U31..T-U35: Fiziksel montaj tezgâhları, basılı tut-çak (~0.35s), yarım montaj kalıcılığı, karışık ağaç/malzeme,
    ///                 tabla sınır taşması + 3.2m kızak, `[K]` söküm (`BentIronNail`) ve çoklu oyuncu CAS kilidi.
    /// - T-U36..T-U42: Bileşik kapı M/CoM/I_y fiziği, sarı uyarı + ince çıta kırılması, 10 menteşenin çıtayı kurtarmaması,
    ///                 OBB süpürme engeli (el arabası/duvar), Z-kuşaksız sarkma, rüzgâr/sürgü ve kesilen direk devrilmesi.
    /// </summary>
    [TestFixture]
    public sealed class BrickBenchAndCompositeDoorTests
    {
        // =====================================================================
        // FAZ U4 — T-U13 .. T-U18
        // =====================================================================

        [Test]
        public void T_U13_BrickMold_SandingVsUnsanded50PercentStick_TileMold_And_MoldNeverEntersKiln()
        {
            Span<DryingBrickSlot> greenBuffer = stackalloc DryingBrickSlot[6];

            // 1) Kumlanmış BrickMold4: 4/4 sağlam %22 nemli yeşil tuğla çıkar, kalıp masada/elde sağlam kalır
            BrickMoldInstance mold4 = default;
            Assert.That(BrickAndCeramicProcessCore.TryPlaceMold(ref mold4, BrickMoldKind.BrickMold4), Is.True);
            Assert.That(mold4.State, Is.EqualTo(BrickMoldState.Placed));
            Assert.That(BrickAndCeramicProcessCore.CanLoadMoldIntoKiln(in mold4), Is.False, "Ahşap kalıp ASLA fırına giremez.");

            ClayTemperBatch temper = new ClayTemperBatch
            {
                ClayLumpUnits = 4f,
                SandPileUnits = 2f,
                HasWater = true,
                IsAdobeMix = false
            };
            Assert.That(BrickAndCeramicProcessCore.StepClayTempering(ref temper, kneadDurationSec: 4.0f, emitLog: true), Is.True);
            Assert.That(temper.IsFullyTempered, Is.True);

            // C.4 tek kesintisiz 2.50s [E] basili tutma akisi (otomatik kumlama + kil basma + siyirma + cikarma)
            Assert.That(BrickAndCeramicProcessCore.TryCompleteAtomicMoldHold(
                ref mold4,
                isAdobeMix: false,
                usedRawClay: !temper.IsFullyTempered,
                greenBuffer,
                out DemoldResult sandedRes,
                emitLog: true), Is.True);
            Assert.That(mold4.State, Is.EqualTo(BrickMoldState.Demolded));
            Assert.That(sandedRes.IntactGreenCount, Is.EqualTo(4));
            Assert.That(sandedRes.RuinedStuckCount, Is.EqualTo(0));
            Assert.That(sandedRes.ReturnedClayLumpCount, Is.EqualTo(0));
            Assert.That(sandedRes.MoldRemainsIntact, Is.True);
            Assert.That(greenBuffer[0].Moisture01, Is.EqualTo(0.22f).Within(1e-4f));
            Assert.That(greenBuffer[0].IsTile, Is.False);
            Assert.That(greenBuffer[0].IsAdobe, Is.False);

            // 2) Kumlama ATLANMIŞ BrickMold6: %50 (3/6) kalıba yapışıp bozulur ve ClayLump olarak geri döner!
            BrickMoldInstance mold6 = default;
            Assert.That(BrickAndCeramicProcessCore.TryPlaceMold(ref mold6, BrickMoldKind.BrickMold6), Is.True);
            Assert.That(BrickAndCeramicProcessCore.TryFillMoldWithClay(ref mold6, false, 1.0f, out bool warnUnsanded6), Is.True);
            Assert.That(warnUnsanded6, Is.True, "Kumlama atlandığında sarı uyarı verilmelidir.");
            Assert.That(BrickAndCeramicProcessCore.TryStrikeFlat(ref mold6), Is.True);
            Assert.That(BrickAndCeramicProcessCore.TryDemold(ref mold6, greenBuffer, out DemoldResult unsandedRes6), Is.True);
            Assert.That(unsandedRes6.SkippedSandingWarning, Is.True);
            Assert.That(unsandedRes6.IntactGreenCount, Is.EqualTo(3));
            Assert.That(unsandedRes6.RuinedStuckCount, Is.EqualTo(3));
            Assert.That(unsandedRes6.ReturnedClayLumpCount, Is.EqualTo(3));

            // 3) BrickMold1 kumsuz ardışık 2 basım: toplam 1 sağlam + 1 ClayLump (%50 yapışma)
            BrickMoldInstance mold1 = default;
            BrickAndCeramicProcessCore.TryPlaceMold(ref mold1, BrickMoldKind.BrickMold1);
            BrickAndCeramicProcessCore.TryFillMoldWithClay(ref mold1, false, 1.0f, out _);
            BrickAndCeramicProcessCore.TryStrikeFlat(ref mold1);
            BrickAndCeramicProcessCore.TryDemold(ref mold1, greenBuffer, out DemoldResult m1First);
            BrickAndCeramicProcessCore.TryFillMoldWithClay(ref mold1, false, 1.0f, out _);
            BrickAndCeramicProcessCore.TryStrikeFlat(ref mold1);
            BrickAndCeramicProcessCore.TryDemold(ref mold1, greenBuffer, out DemoldResult m1Second);
            Assert.That(m1First.RuinedStuckCount + m1Second.RuinedStuckCount, Is.EqualTo(1));
            Assert.That(m1First.IntactGreenCount + m1Second.IntactGreenCount, Is.EqualTo(1));

            // 4) CurvedTileMold: yalnızca kiremit (IsTile = true) üretir, kerpiç kabul etmez; ateşe atılırsa yanar
            BrickMoldInstance tileMold = default;
            BrickAndCeramicProcessCore.TryPlaceMold(ref tileMold, BrickMoldKind.CurvedTileMold);
            Assert.That(BrickAndCeramicProcessCore.TryCompleteAtomicMoldHold(
                ref tileMold, isAdobeMix: true, usedRawClay: false, greenBuffer, out _), Is.False);
            Assert.That(BrickAndCeramicProcessCore.TryCompleteAtomicMoldHold(
                ref tileMold, isAdobeMix: false, usedRawClay: false, greenBuffer, out DemoldResult tileRes), Is.True);
            Assert.That(tileRes.IntactGreenCount, Is.EqualTo(1));
            Assert.That(greenBuffer[0].IsTile, Is.True);

            BrickAndCeramicProcessCore.TossMoldIntoOpenFire(ref tileMold, emitLog: true);
            Assert.That(tileMold.IsDestroyedByFire, Is.True);
            Assert.That(BrickAndCeramicProcessCore.TryCompleteAtomicMoldHold(
                ref tileMold, isAdobeMix: false, usedRawClay: false, greenBuffer, out _), Is.False);
        }

        [Test]
        public void T_U14_DryingBrick_SunnyAndBrazierDrying_UnshelteredRainMelt35_ShelteredRackProtection_And_WetDrop()
        {
            // 1) Güneşli 20°C havada 900 sn (15 dk) %22 -> %5 tam kuruma; mangal yanında 2.5x hızlı (360 sn)
            DryingBrickSlot sunny = DryingBrickSlot.CreateGreen(isAdobe: false, isTile: false, isSheltered: false, initialTempC: 20f);
            DryingBrickSlot nearBrazier = DryingBrickSlot.CreateGreen(isAdobe: false, isTile: false, isSheltered: false, initialTempC: 20f);

            BrickAndCeramicProcessCore.StepDryingSlot(ref nearBrazier, dtSeconds: BrickAndCeramicProcessCore.BrazierDryDurationSeconds, ambientTempC: 20f, isRaining: false, nearLitHeatSource: true);
            Assert.That(nearBrazier.IsFullyDriedForKiln, Is.True, "Yanan mangal yanında 2.5x hızla 360 sn içinde kurumalıdır.");

            BrickAndCeramicProcessCore.StepDryingSlot(ref sunny, dtSeconds: BrickAndCeramicProcessCore.SunnyDryDurationSeconds, ambientTempC: 20f, isRaining: false, nearLitHeatSource: false, emitLog: true);
            Assert.That(sunny.Moisture01, Is.EqualTo(0.05f).Within(1e-3f));
            Assert.That(sunny.IsFullyDriedForKiln, Is.True);

            // 2) Kerpiç (Adobe) %22 -> %6 güneşte kuruyunca fırına girmeden biter
            DryingBrickSlot adobe = DryingBrickSlot.CreateGreen(isAdobe: true, isTile: false, isSheltered: true);
            BrickAndCeramicProcessCore.StepDryingSlot(ref adobe, dtSeconds: 860.0f, ambientTempC: 22f, isRaining: false);
            Assert.That(adobe.IsFinishedAdobeBrick, Is.True);
            Assert.That(BrickAndCeramicProcessCore.CanLoadSlotIntoKiln(in adobe, out _), Is.False, "Kerpiç fırına girmez.");

            // 3) Örtüsüz yağmurda nem +0.001/sn artar ve >= 0.35 olduğunda eriyip ClayLump döner; örtülü BrickDryingRack %100 korur!
            DryingBrickSlot unsheltered = DryingBrickSlot.CreateGreen(isAdobe: false, isTile: false, isSheltered: false);
            DryingBrickSlot shelteredRack = DryingBrickSlot.CreateGreen(isAdobe: false, isTile: false, isSheltered: true);

            BrickAndCeramicProcessCore.StepDryingSlot(ref unsheltered, dtSeconds: 50.0f, ambientTempC: 15f, isRaining: true);
            Assert.That(unsheltered.Moisture01, Is.EqualTo(0.27f).Within(1e-4f), "Yağmurda örtüsüz nem +0.001/s artmalıdır.");
            Assert.That(unsheltered.IsMelted, Is.False);

            BrickAndCeramicProcessCore.StepDryingSlot(ref shelteredRack, dtSeconds: 50.0f, ambientTempC: 15f, isRaining: true);
            Assert.That(shelteredRack.Moisture01, Is.LessThan(0.22f), "BrickDryingRack sundurması yağmurdan %100 korumalıdır.");

            DryingStepOutcome meltOut = BrickAndCeramicProcessCore.StepDryingSlot(
                ref unsheltered, dtSeconds: 85.0f, ambientTempC: 15f, isRaining: true, emitLog: true);
            Assert.That(unsheltered.IsMelted, Is.True);
            Assert.That(meltOut.JustMeltedFromRain, Is.True);
            Assert.That(meltOut.ReturnedClayLumps, Is.EqualTo(1));

            // 4) Islak yeşil tuğlayı taşırken düşürmek ClayLump geri döndürür (U3-5)
            DryingBrickSlot droppedWet = DryingBrickSlot.CreateGreen(isAdobe: false, isTile: false);
            droppedWet.Moisture01 = 0.12f;
            Assert.That(BrickAndCeramicProcessCore.DropWetGreenBrickToClayLump(ref droppedWet, out int droppedClay), Is.True);
            Assert.That(droppedClay, Is.EqualTo(1));
            Assert.That(droppedWet.IsMelted, Is.True);
        }

        [Test]
        public void T_U15_DryingBrick_SubZeroFreezeCracksAbove10PercentMoisture_HeatProtects()
        {
            DryingBrickSlot freezingWet = DryingBrickSlot.CreateGreen(isAdobe: false, isTile: false, isSheltered: true);
            freezingWet.Moisture01 = 0.16f;

            DryingBrickSlot heatedWet = DryingBrickSlot.CreateGreen(isAdobe: false, isTile: false, isSheltered: true);
            heatedWet.Moisture01 = 0.16f;

            DryingBrickSlot dryCold = DryingBrickSlot.CreateGreen(isAdobe: false, isTile: false, isSheltered: true);
            dryCold.Moisture01 = 0.06f;

            DryingStepOutcome freezeRes = BrickAndCeramicProcessCore.StepDryingSlot(
                ref freezingWet, dtSeconds: 5.0f, ambientTempC: -8.0f, isRaining: false, nearLitHeatSource: false, emitLog: true);
            Assert.That(freezeRes.JustCrackedFromFrost, Is.True);
            Assert.That(freezingWet.IsCracked, Is.True);

            BrickAndCeramicProcessCore.StepDryingSlot(
                ref heatedWet, dtSeconds: 5.0f, ambientTempC: -8.0f, isRaining: false, nearLitHeatSource: true);
            Assert.That(heatedWet.IsCracked, Is.False, "SiteBrazier veya şömine don çatlağını önlemelidir.");

            BrickAndCeramicProcessCore.StepDryingSlot(
                ref dryCold, dtSeconds: 5.0f, ambientTempC: -8.0f, isRaining: false, nearLitHeatSource: false);
            Assert.That(dryCold.IsCracked, Is.False, "<= %10 nemdeki kuru tuğla soğukta çatlamamalıdır.");
        }

        [Test]
        public void T_U16_ClampKiln_Capacity16To64_Unsealed720CUnderfired_WetSteamSpalling40To80Rubble_And_Overfire1400C()
        {
            // Kapasite (16..64) ve yakıt oranı (1 yakıt / ~4 tuğla; kalıcı MasonryKiln %40 tasarruflu)
            Assert.That(BrickAndCeramicProcessCore.ComputeRequiredKilnFuel(32, isPermanentMasonryKiln: false), Is.EqualTo(8));
            Assert.That(BrickAndCeramicProcessCore.ComputeRequiredKilnFuel(32, isPermanentMasonryKiln: true), Is.EqualTo(5));

            Span<DryingBrickSlot> tooFew = stackalloc DryingBrickSlot[12];
            for (int i = 0; i < tooFew.Length; i++)
            {
                tooFew[i] = DryingBrickSlot.CreateGreen(false, false);
                tooFew[i].Moisture01 = 0.05f;
            }
            Assert.That(BrickAndCeramicProcessCore.TryAssembleClampKiln(tooFew, 4, true, out _), Is.False, "< 16 tuğla reddedilmelidir.");

            // 1) Çamur sıvasız (MudSealed = false) Clamp Kiln: tepe sıcaklığı 720 °C'de kalır -> UnderfiredSoft (U3-8)
            Span<DryingBrickSlot> dryBatch20 = stackalloc DryingBrickSlot[20];
            for (int i = 0; i < 20; i++)
            {
                dryBatch20[i] = DryingBrickSlot.CreateGreen(false, false);
                dryBatch20[i].Moisture01 = 0.05f;
            }

            Assert.That(BrickAndCeramicProcessCore.TryAssembleClampKiln(dryBatch20, fuelUnits: 5, mudSealed: false, out ClampKilnRecord unsealedKiln), Is.True);
            Assert.That(BrickAndCeramicProcessCore.TryIgniteKiln(ref unsealedKiln), Is.True);
            BrickAndCeramicProcessCore.StepKilnFiringAndCooldown(ref unsealedKiln, dtSeconds: BrickAndCeramicProcessCore.ClampKilnFiringDurationSec, forcedTargetTempC: 950f, emitLog: true);
            Assert.That(unsealedKiln.IsFiringComplete, Is.True);
            Assert.That(unsealedKiln.PeakTempC, Is.EqualTo(720.0f).Within(0.5f));
            Assert.That(unsealedKiln.Outcome, Is.EqualTo(KilnFiringOutcome.UnderfiredSoft));
            Assert.That(unsealedKiln.UnderfiredBrickCount, Is.EqualTo(20));
            Assert.That(unsealedKiln.WoodAshEmitted, Is.GreaterThanOrEqualTo(1), "Clamp Kiln odun külü (WoodAsh) üretmelidir.");

            // 2) Islak yeşil tuğla (Moisture01 = 0.19 > 0.08): 100-204°C evresinde %40..%80 buhar patlaması -> BrickRubble (agrega olarak kullanılabilir!)
            Span<DryingBrickSlot> wetBatch20 = stackalloc DryingBrickSlot[20];
            for (int i = 0; i < 20; i++)
            {
                wetBatch20[i] = DryingBrickSlot.CreateGreen(false, false);
                wetBatch20[i].Moisture01 = 0.19f;
            }

            Assert.That(BrickAndCeramicProcessCore.TryAssembleClampKiln(wetBatch20, fuelUnits: 5, mudSealed: true, out ClampKilnRecord wetKiln, emitLog: true), Is.True);
            Assert.That(wetKiln.HasWetBrickSteamWarning, Is.True);
            Assert.That(wetKiln.WetBricksAboveSafeThreshold, Is.EqualTo(20));
            BrickAndCeramicProcessCore.TryIgniteKiln(ref wetKiln);
            BrickAndCeramicProcessCore.StepKilnFiringAndCooldown(ref wetKiln, dtSeconds: BrickAndCeramicProcessCore.ClampKilnFiringDurationSec, forcedTargetTempC: 950f, emitLog: true);
            Assert.That(wetKiln.SteamSpallingOccurred, Is.True);
            Assert.That(wetKiln.BrickRubbleCount, Is.InRange(8, 16), "%40–%80 (8..16 / 20) buhar patlaması molozu oluşmalıdır.");
            Assert.That(wetKiln.RubbleBatch.IsReusableConcreteAggregate, Is.True);
            Assert.That(wetKiln.RubbleBatch.CanUseInStructuralMasonry, Is.False);

            // 3) >= 1400 °C Aşırı Ateşleme (kalıcı MasonryKiln + körük/kömür gereklidir): Klinker tuğla + %25 yamulma kaybı (U3-7)
            Assert.That(BrickAndCeramicProcessCore.TryAssembleClampKiln(dryBatch20, fuelUnits: 8, mudSealed: true, out ClampKilnRecord overfireKiln, isPermanentMasonryKiln: true), Is.True);
            overfireKiln.HasBellowsOrCoal = true;
            BrickAndCeramicProcessCore.TryIgniteKiln(ref overfireKiln);
            BrickAndCeramicProcessCore.StepKilnFiringAndCooldown(ref overfireKiln, dtSeconds: BrickAndCeramicProcessCore.ClampKilnFiringDurationSec, forcedTargetTempC: 1420f);
            Assert.That(overfireKiln.Outcome, Is.EqualTo(KilnFiringOutcome.OverfiredClinker));
            Assert.That(overfireKiln.WarpedLossCount, Is.EqualTo(5), "20 tuğlanın %25'i (5 adet) eriyip yamulmalıdır.");
            Assert.That(overfireKiln.ClinkerBrickCount, Is.EqualTo(15));
        }

        [Test]
        public void T_U17_KilnCooldown_Above80CBareHandBurn8Hp_TongsSafe_Below65CSafeUnload()
        {
            Span<DryingBrickSlot> dryBatch32 = stackalloc DryingBrickSlot[32];
            for (int i = 0; i < 32; i++)
            {
                dryBatch32[i] = DryingBrickSlot.CreateGreen(false, false);
                dryBatch32[i].Moisture01 = 0.05f;
            }

            BrickAndCeramicProcessCore.TryAssembleClampKiln(dryBatch32, fuelUnits: 8, mudSealed: true, out ClampKilnRecord kiln);
            BrickAndCeramicProcessCore.TryIgniteKiln(ref kiln);
            BrickAndCeramicProcessCore.StepKilnFiringAndCooldown(ref kiln, dtSeconds: BrickAndCeramicProcessCore.ClampKilnFiringDurationSec, forcedTargetTempC: 950f);
            Assert.That(kiln.IsFiringComplete, Is.True);
            Assert.That(kiln.GoodFiredCount, Is.EqualTo(32));

            // Sıcaklık ~220 °C iken çıplak elle alma -> 8 HP yanık hasarı ve tuğla düşer!
            kiln.CurrentTempC = 220f;
            kiln.CoolDownTempC = 220f;
            KilnUnloadAttemptResult burnAttempt = BrickAndCeramicProcessCore.TryUnloadFiredBricks(
                ref kiln, requestedCount: 4, usingIronTongs: false, emitLog: true);
            Assert.That(burnAttempt.Succeeded, Is.False);
            Assert.That(burnAttempt.BurnDamageHp, Is.EqualTo(8.0f).Within(1e-4f));
            Assert.That(burnAttempt.DroppedHotBrick, Is.True);
            Assert.That(kiln.RemainingToUnload, Is.EqualTo(32));

            // Aynı 220 °C sıcaklıkta Demir Maşa ile alma -> 0 yanık, başarılı!
            KilnUnloadAttemptResult tongsAttempt = BrickAndCeramicProcessCore.TryUnloadFiredBricks(
                ref kiln, requestedCount: 4, usingIronTongs: true);
            Assert.That(tongsAttempt.Succeeded, Is.True);
            Assert.That(tongsAttempt.BurnDamageHp, Is.EqualTo(0f));
            Assert.That(tongsAttempt.UnloadedCount, Is.EqualTo(4));
            Assert.That(kiln.RemainingToUnload, Is.EqualTo(28));

            // < 65 °C soğuduktan sonra BrickHod (12) ve El Arabası ile güvenli seri boşaltma (U3-12)
            BrickAndCeramicProcessCore.StepKilnFiringAndCooldown(ref kiln, dtSeconds: 660.0f, ambientTempC: 20f);
            Assert.That(kiln.CoolDownTempC, Is.LessThan(65.0f));

            KilnUnloadAttemptResult hodUnload = BrickAndCeramicProcessCore.TryUnloadFiredBricks(
                ref kiln, requestedCount: BrickAndCeramicProcessCore.BrickHodUnloadCapacity, usingIronTongs: false, emitLog: true);
            Assert.That(hodUnload.Succeeded, Is.True);
            Assert.That(hodUnload.UnloadedCount, Is.EqualTo(12));
            Assert.That(kiln.RemainingToUnload, Is.EqualTo(16));
        }

        [Test]
        public void T_U18_Ashlar4Face_PotashGlassFromWoodAsh_And_HeatedSteelAbove900C()
        {
            // 1) Taş ocağı kaması + 4-yüz kesme taş yontma
            QuarryWedgeSplitState quarry = QuarryWedgeSplitState.CreateDefault(requiredHoles: 3, requiredStrikes: 3);
            for (int i = 0; i < 3; i++)
                Assert.That(BrickAndCeramicProcessCore.TryStepQuarryFeatherAndWedges(ref quarry, true, false, false), Is.True);
            Assert.That(BrickAndCeramicProcessCore.TryStepQuarryFeatherAndWedges(ref quarry, false, true, false), Is.True);
            for (int i = 0; i < 3; i++)
                Assert.That(BrickAndCeramicProcessCore.TryStepQuarryFeatherAndWedges(ref quarry, false, false, true), Is.True);
            Assert.That(quarry.HasSplitRoughBlock, Is.True);

            Ashlar4FaceState ashlar = BrickAndCeramicProcessCore.CreateAshlarStateFromRoughBlock();
            for (int face = 0; face < 3; face++)
            {
                Assert.That(BrickAndCeramicProcessCore.TryChiselAshlarFace(ref ashlar, face, true, true, 1.0f, out int chips), Is.True);
                Assert.That(chips, Is.EqualTo(1));
                Assert.That(ashlar.IsCompletedAshlar, Is.False, "4 yüzün tamamı bitmeden kesme taş tamamlanamaz.");
            }
            Assert.That(BrickAndCeramicProcessCore.TryChiselAshlarFace(ref ashlar, 3, true, true, 1.0f, out _, emitLog: true), Is.True);
            Assert.That(ashlar.DressedFaceCount, Is.EqualTo(4));
            Assert.That(ashlar.IsCompletedAshlar, Is.True);

            // 2) Odun Külü -> Potas -> 1250 °C Cam Ergitme -> Suya atma ısıl şok çatlaması vs Yavaş Tavlama
            Assert.That(BrickAndCeramicProcessCore.TryLeachPotashFromWoodAsh(woodAshUnits: 2, hasWater: true, out int potash), Is.True);
            Assert.That(potash, Is.EqualTo(2));

            PotashGlassBatch noPotashBatch = new PotashGlassBatch
            {
                FineSandUnits = 2f,
                PotashUnits = 0f,
                LimeUnits = 0.5f,
                FurnaceTempC = 1280f,
                HasBellowsDraft = true
            };
            Assert.That(BrickAndCeramicProcessCore.StepPotashGlassMelting(ref noPotashBatch, 25f),
                Is.EqualTo(GlassMeltStatus.MissingPotashFluxRequires1700C));

            PotashGlassBatch quenchedGlass = new PotashGlassBatch
            {
                FineSandUnits = 2f,
                PotashUnits = 1f,
                LimeUnits = 0.5f,
                FurnaceTempC = 1260f,
                HasBellowsDraft = true
            };
            Assert.That(BrickAndCeramicProcessCore.StepPotashGlassMelting(ref quenchedGlass, 25f),
                Is.EqualTo(GlassMeltStatus.MoltenReadyToCast));
            Assert.That(BrickAndCeramicProcessCore.TryCastMoltenGlassToTable(ref quenchedGlass), Is.True);
            Assert.That(BrickAndCeramicProcessCore.TryStepGlassAnnealing(ref quenchedGlass, 1f, coolingRateCPerSec: 300f, quenchedInColdWater: true, emitLog: true), Is.False);
            Assert.That(quenchedGlass.IsShatteredThermalShock, Is.True);

            PotashGlassBatch annealedGlass = new PotashGlassBatch
            {
                FineSandUnits = 2f,
                PotashUnits = 1f,
                LimeUnits = 0.5f,
                FurnaceTempC = 1260f,
                HasBellowsDraft = true
            };
            BrickAndCeramicProcessCore.StepPotashGlassMelting(ref annealedGlass, 25f);
            BrickAndCeramicProcessCore.TryCastMoltenGlassToTable(ref annealedGlass);
            Assert.That(BrickAndCeramicProcessCore.TryStepGlassAnnealing(ref annealedGlass, 16f, coolingRateCPerSec: 18f, quenchedInColdWater: false), Is.True);
            Assert.That(BrickAndCeramicProcessCore.TryFrameAnnealedGlassPane(ref annealedGlass, hasLeadOrIronHardware: true), Is.True);
            Assert.That(annealedGlass.IsCompletedGlassPane, Is.True);

            // 3) Kızgın çelik (> 900 °C): soğuk külçe reddedilir, > 900 °C tavlanmış demir dövülerek tamamlanır
            HeatedSteelForgeState coldHBeam = BrickAndCeramicProcessCore.CreateSteelForgeBatch(
                SteelForgeProductKind.SteelHBeam, ironStockUnits: 6, initialTempC: 450f);
            Assert.That(BrickAndCeramicProcessCore.TryApplyHeatedSteelForgeStrike(ref coldHBeam, true, true, out bool coldRejected), Is.False);
            Assert.That(coldRejected, Is.True);

            HeatedSteelForgeState hotRebar = BrickAndCeramicProcessCore.CreateSteelForgeBatch(
                SteelForgeProductKind.SteelRebarBundle, ironStockUnits: 3, initialTempC: 1080f);
            for (int s = 0; s < hotRebar.RequiredStrikes; s++)
            {
                hotRebar.CurrentTempC = MathF.Max(hotRebar.CurrentTempC, 960f);
                Assert.That(BrickAndCeramicProcessCore.TryApplyHeatedSteelForgeStrike(ref hotRebar, true, true, out bool rej, emitLog: true), Is.True);
                Assert.That(rej, Is.False);
            }
            Assert.That(hotRebar.IsCompleted, Is.True);
        }

        [Test]
        public void T_U19_IncrementalClampKiln_EmptyToDryLoad8Pct_AddFuel_MudSeal_Fire950C_UnloadTerracotta()
        {
            // 1) Sıkılaştırılmış tekil güvenli nem eşiği: <= 0.08f (%8) güvenli, > 0.08f buhar patlaması riski
            Assert.That(BrickAndCeramicProcessCore.KilnSafeMoistureThreshold01, Is.EqualTo(0.08f).Within(1e-6f));

            DryingBrickSlot atThresholdDry = DryingBrickSlot.CreateGreen(isAdobe: false, isTile: false);
            atThresholdDry.Moisture01 = 0.08f;
            Assert.That(atThresholdDry.IsSafeForKilnWithoutSteamRisk, Is.True);

            DryingBrickSlot aboveThresholdWet = DryingBrickSlot.CreateGreen(isAdobe: false, isTile: false);
            aboveThresholdWet.Moisture01 = 0.09f;
            Assert.That(aboveThresholdWet.IsSafeForKilnWithoutSteamRisk, Is.False, "%9 nem (>%8) artık ıslak kabul edilmelidir.");

            // 2) Boş Clamp Kiln başlangıcı: boşken yakılamaz ve 0 tuğlayla çamur sıvanamaz
            ClampKilnRecord kiln = BrickAndCeramicProcessCore.CreateEmptyClampKiln();
            Assert.That(kiln.TotalLoadedBricks, Is.EqualTo(0));
            Assert.That(kiln.FuelUnitsLoaded, Is.EqualTo(0));
            Assert.That(kiln.MudSealed, Is.False);
            Assert.That(BrickAndCeramicProcessCore.TryIgniteKiln(ref kiln), Is.False);
            Assert.That(BrickAndCeramicProcessCore.TryMudSealClampKiln(ref kiln), Is.False);

            // Kerpiç (Adobe) fırına konulamaz
            DryingBrickSlot adobeSlot = DryingBrickSlot.CreateGreen(isAdobe: true, isTile: false);
            adobeSlot.Moisture01 = 0.05f;
            Assert.That(BrickAndCeramicProcessCore.TryLoadBrickIntoClampKiln(ref kiln, in adobeSlot, out string adobeReject), Is.False);
            Assert.That(adobeReject, Does.Contain("Kerpiç"));

            // 3) 16 adet kuru (%5 <= %8) tuğlayı tek tek yükle
            DryingBrickSlot dryBrick = DryingBrickSlot.CreateGreen(isAdobe: false, isTile: false);
            dryBrick.Moisture01 = 0.05f;
            for (int i = 0; i < 16; i++)
            {
                Assert.That(BrickAndCeramicProcessCore.TryLoadBrickIntoClampKiln(ref kiln, in dryBrick, out string statusMsg), Is.True);
                Assert.That(statusMsg, Does.Contain("<=%8"));
            }
            Assert.That(kiln.TotalLoadedBricks, Is.EqualTo(16));
            Assert.That(kiln.WetBricksAboveSafeThreshold, Is.EqualTo(0));
            Assert.That(kiln.WetBricksAbove10Pct, Is.EqualTo(0));
            Assert.That(kiln.HasWetBrickSteamWarning, Is.False);

            // Tuğla partisine kiremit karıştırılamaz
            DryingBrickSlot dryTile = DryingBrickSlot.CreateGreen(isAdobe: false, isTile: true);
            dryTile.Moisture01 = 0.05f;
            Assert.That(BrickAndCeramicProcessCore.TryLoadBrickIntoClampKiln(ref kiln, in dryTile, out _), Is.False);

            // Yakıtsız ateşleme reddedilir
            Assert.That(BrickAndCeramicProcessCore.TryIgniteKiln(ref kiln), Is.False);

            // 4) Yakıt ekle (16 tuğla -> 4 yakıt)
            Assert.That(BrickAndCeramicProcessCore.TryAddFuelToClampKiln(ref kiln, 0), Is.False);
            Assert.That(BrickAndCeramicProcessCore.TryAddFuelToClampKiln(ref kiln, 2), Is.True);
            Assert.That(BrickAndCeramicProcessCore.TryIgniteKiln(ref kiln), Is.False, "Yetersiz yakıtla (2 < 4) ateşlenemez.");
            Assert.That(BrickAndCeramicProcessCore.TryAddFuelToClampKiln(ref kiln, 2), Is.True);
            Assert.That(kiln.FuelUnitsLoaded, Is.EqualTo(4));

            // 5) Çamur sıvama toggle: sıva -> aç -> tekrar sıva (sıvalıyken yeni tuğla eklenemez)
            Assert.That(BrickAndCeramicProcessCore.TryMudSealClampKiln(ref kiln), Is.True);
            Assert.That(kiln.MudSealed, Is.True);
            Assert.That(BrickAndCeramicProcessCore.TryLoadBrickIntoClampKiln(ref kiln, in dryBrick, out _), Is.False);
            Assert.That(BrickAndCeramicProcessCore.TryMudSealClampKiln(ref kiln), Is.True);
            Assert.That(kiln.MudSealed, Is.False);
            Assert.That(BrickAndCeramicProcessCore.TryMudSealClampKiln(ref kiln), Is.True);
            Assert.That(kiln.MudSealed, Is.True);

            // 6) Ateşle -> 950°C pişir -> yanarken yükleme/sıva/söküm kilidi
            Assert.That(BrickAndCeramicProcessCore.TryIgniteKiln(ref kiln), Is.True);
            Assert.That(kiln.IsLit, Is.True);
            Assert.That(BrickAndCeramicProcessCore.TryLoadBrickIntoClampKiln(ref kiln, in dryBrick, out _), Is.False);
            Assert.That(BrickAndCeramicProcessCore.TryAddFuelToClampKiln(ref kiln, 1), Is.False);
            Assert.That(BrickAndCeramicProcessCore.TryMudSealClampKiln(ref kiln), Is.False);
            Assert.That(BrickAndCeramicProcessCore.TryDismantleClampKiln(in kiln, out float litBurnHp), Is.False);
            Assert.That(litBurnHp, Is.EqualTo(BrickAndCeramicProcessCore.BareHandBurnDamageHp));

            BrickAndCeramicProcessCore.StepKilnFiringAndCooldown(ref kiln, dtSeconds: BrickAndCeramicProcessCore.ClampKilnFiringDurationSec, forcedTargetTempC: 950f, emitLog: true);
            Assert.That(kiln.IsFiringComplete, Is.True);
            Assert.That(kiln.PeakTempC, Is.EqualTo(950.0f).Within(0.5f));
            Assert.That(kiln.SteamSpallingOccurred, Is.False);
            Assert.That(kiln.Outcome, Is.EqualTo(KilnFiringOutcome.ProperlyFiredTerracotta));
            Assert.That(kiln.GoodFiredCount, Is.EqualTo(16));
            Assert.That(kiln.BrickRubbleCount, Is.EqualTo(0));
            Assert.That(kiln.WoodAshEmitted, Is.EqualTo(2));

            // 7) < 65°C soğut ve 16 terakota tuğlayı boşalt; boş soğuk fırın güvenle sökülür
            BrickAndCeramicProcessCore.StepKilnFiringAndCooldown(ref kiln, dtSeconds: 660.0f, ambientTempC: 20f);
            Assert.That(kiln.CoolDownTempC, Is.LessThan(BrickAndCeramicProcessCore.SafeBareHandUnloadTempC));

            KilnUnloadAttemptResult unloadRes = BrickAndCeramicProcessCore.TryUnloadFiredBricks(
                ref kiln, requestedCount: 16, usingIronTongs: false);
            Assert.That(unloadRes.Succeeded, Is.True);
            Assert.That(unloadRes.UnloadedCount, Is.EqualTo(16));
            Assert.That(kiln.RemainingToUnload, Is.EqualTo(0));
            Assert.That(BrickAndCeramicProcessCore.TryDismantleClampKiln(in kiln, out float coolBurnHp), Is.True);
            Assert.That(coolBurnHp, Is.EqualTo(0f));
        }

        [Test]
        public void T_U20_IncrementalClampKiln_WetBrickLoaded_TriggersSteamSpallingIn100To204CWaterSmokingZone()
        {
            ClampKilnRecord kiln = BrickAndCeramicProcessCore.CreateEmptyClampKiln();

            // 1) 12 adet kuru (%5) tuğla yükle
            DryingBrickSlot drySlot = DryingBrickSlot.CreateGreen(isAdobe: false, isTile: false);
            drySlot.Moisture01 = 0.05f;
            for (int i = 0; i < 12; i++)
            {
                Assert.That(BrickAndCeramicProcessCore.TryLoadBrickIntoClampKiln(ref kiln, in drySlot, out _), Is.True);
            }
            Assert.That(kiln.HasWetBrickSteamWarning, Is.False);

            // Toplu yükleme yardımcısı: confirmWetLoadOverride == false iken ilk basışta yüklemez ve uyarı döndürür
            Assert.That(BrickAndCeramicProcessCore.TryLoadBricksIntoClampKiln(
                ref kiln, brickCount: 4, batchMoisture01: 0.22f, isTileBatch: false,
                confirmWetLoadOverride: false, out bool firstPressWarn), Is.False);
            Assert.That(firstPressWarn, Is.True);
            Assert.That(kiln.TotalLoadedBricks, Is.EqualTo(12));

            // 2) 4 adet ıslak (%22 > %8) yaş tuğlayı yükle -> açık 100-204°C buhar patlaması riski uyarısı!
            DryingBrickSlot wetSlot = DryingBrickSlot.CreateGreen(isAdobe: false, isTile: false);
            wetSlot.Moisture01 = 0.22f;
            for (int i = 0; i < 4; i++)
            {
                Assert.That(BrickAndCeramicProcessCore.TryLoadBrickIntoClampKiln(ref kiln, in wetSlot, out string wetWarnMsg), Is.True);
                Assert.That(wetWarnMsg, Does.Contain("100–204°C"));
            }

            Assert.That(kiln.TotalLoadedBricks, Is.EqualTo(16));
            Assert.That(kiln.WetBricksAboveSafeThreshold, Is.EqualTo(4));
            Assert.That(kiln.HasWetBrickSteamWarning, Is.True);
            Assert.That(kiln.AverageWetMoisture01, Is.EqualTo(0.22f).Within(1e-4f));

            // 3) Yakıt ekle, çamurla sıva ve ateşle
            Assert.That(BrickAndCeramicProcessCore.TryAddFuelToClampKiln(ref kiln, 4), Is.True);
            Assert.That(BrickAndCeramicProcessCore.TryMudSealClampKiln(ref kiln), Is.True);
            Assert.That(BrickAndCeramicProcessCore.TryIgniteKiln(ref kiln), Is.True);

            // 4) 100°C altında (~76°C) henüz su-buharı patlaması başlamaz
            BrickAndCeramicProcessCore.StepKilnFiringAndCooldown(ref kiln, dtSeconds: 45.0f, forcedTargetTempC: 950f, ambientTempC: 20f);
            Assert.That(kiln.CurrentTempC, Is.LessThan(BrickAndCeramicProcessCore.WaterSmokingZoneMinTempC));
            Assert.That(kiln.SteamSpallingOccurred, Is.False);
            Assert.That(kiln.BrickRubbleCount, Is.EqualTo(0));

            // 5) 100–204°C su-buharı (water-smoking) kuşağına girdiğinde (~144.9°C >= 120°C) buhar patlaması tetiklenir!
            BrickAndCeramicProcessCore.StepKilnFiringAndCooldown(ref kiln, dtSeconds: 55.0f, forcedTargetTempC: 950f, ambientTempC: 20f, emitLog: true);
            Assert.That(kiln.CurrentTempC, Is.InRange(
                BrickAndCeramicProcessCore.WaterSmokingZoneMinTempC,
                BrickAndCeramicProcessCore.WaterSmokingZoneMaxTempC));
            Assert.That(kiln.SteamSpallingOccurred, Is.True);
            Assert.That(kiln.BrickRubbleCount, Is.EqualTo(3), "4 ıslak (%22) tuğlanın %75'i (3 adet) 100–204°C kuşağında parçalanmalıdır.");

            // 6) 950°C pişirim tamamlandığında moloz çifte sayılmaz; kalan 13 tuğla sağlam terakota olarak çıkar
            BrickAndCeramicProcessCore.StepKilnFiringAndCooldown(ref kiln, dtSeconds: 985.0f, forcedTargetTempC: 950f, ambientTempC: 20f, emitLog: true);
            Assert.That(kiln.IsFiringComplete, Is.True);
            Assert.That(kiln.Outcome, Is.EqualTo(KilnFiringOutcome.ProperlyFiredTerracotta));
            Assert.That(kiln.BrickRubbleCount, Is.EqualTo(3));
            Assert.That(kiln.GoodFiredCount, Is.EqualTo(13));
        }

        // =====================================================================
        // FAZ U5 — T-U31 .. T-U35
        // =====================================================================

        [Test]
        public void T_U31_AssemblyBench_HoldToFasten035s_HalfAssemblyPersistence_And_DismantleZeroLoss()
        {
            var bench = new CompositeAssemblyBench(benchId: 101u, AssemblyBenchKind.CarpentryAssemblyBench);
            bench.SetTemplateId(7);

            for (int i = 0; i < 4; i++)
            {
                var plank = AssemblyPartSlot.CreateWoodBoard(
                    TimberWoodSpecies.Oak,
                    MaterialIdCatalog.OakWood,
                    AssemblyStructuralRole.VerticalLeafPlank,
                    new Vector3(0.125f + i * 0.25f, 1.0f, 0f),
                    new Vector3(0.25f, 2.0f, 0.04f),
                    requiredFasteners: 2);
                AddPartOutcome addRes = bench.TryAddPart(in plank);
                Assert.That(addRes.Succeeded, Is.True);
                Assert.That(addRes.HasOverflowWarning, Is.False);
            }

            // İlk 2 kalası basılı tutarak (~0.35s / çivi -> 0.70s = 2 çivi) çak, 3. kalasın 1 çivisini + 0.15s yarım basılı tut (%60 montaj!)
            Assert.That(bench.TryStepHoldToFasten(0, 1, AssemblyFastenerKind.WroughtIronNail, 0.72f, true, out int n0, out bool f0), Is.True);
            Assert.That(n0, Is.EqualTo(2));
            Assert.That(f0, Is.True);

            Assert.That(bench.TryStepHoldToFasten(1, 1, AssemblyFastenerKind.WroughtIronNail, 0.72f, true, out int n1, out bool f1), Is.True);
            Assert.That(n1, Is.EqualTo(2));
            Assert.That(f1, Is.True);

            Assert.That(bench.TryStepHoldToFasten(2, 1, AssemblyFastenerKind.WroughtIronNail, 0.50f, true, out int n2, out bool f2), Is.True);
            Assert.That(n2, Is.EqualTo(1));
            Assert.That(f2, Is.False);
            Assert.That(bench.IsReadyToFinalize(), Is.False);

            // Save/Load v5 0-GC binary round-trip: yarım montaj (%60) eksiksiz korunur (U6-1)
            Span<byte> saveBytes = stackalloc byte[bench.GetRequiredSerializationBytes()];
            int written = bench.WriteBinaryState(saveBytes);
            Assert.That(written, Is.GreaterThan(0));

            var restoredBench = new CompositeAssemblyBench(benchId: 999u, AssemblyBenchKind.CarpentryAssemblyBench);
            Assert.That(restoredBench.TryReadBinaryState(saveBytes.Slice(0, written)), Is.True);
            Assert.That(restoredBench.BenchId, Is.EqualTo(101u));
            Assert.That(restoredBench.TemplateId, Is.EqualTo(7));
            Assert.That(restoredBench.OccupiedPartCount, Is.EqualTo(4));
            Assert.That(restoredBench.GetSlotRef(0).CompletedFasteners, Is.EqualTo(2));
            Assert.That(restoredBench.GetSlotRef(2).CompletedFasteners, Is.EqualTo(1));
            Assert.That(restoredBench.GetSlotRef(2).CurrentHoldProgressSec, Is.EqualTo(0.15f).Within(1e-3f));

            // Yarım montajı olan tezgâh sökülürse 4/4 parça ve çakılmış 5 çivi (BentIronNail) kayıpsız düşer (U6-2)
            Span<AssemblyPartSlot> recovered = stackalloc AssemblyPartSlot[8];
            int recCount = restoredBench.DismantleBenchRecoverAllParts(recovered, out int recBentNails);
            Assert.That(recCount, Is.EqualTo(4));
            Assert.That(recBentNails, Is.EqualTo(5));
            Assert.That(restoredBench.OccupiedPartCount, Is.EqualTo(0));
        }

        [Test]
        public void T_U32_AssemblyBench_MixedWoodSpeciesAndMixedMaterials_ExactMassAndStrength()
        {
            // U6-3: 4 tahtalı kapıda 2× Meşe (Oak) + 2× Çam (Pine) karışık kullanımına izin verilir ve gerçek kütle toplanır
            var bench = new CompositeAssemblyBench(202u, AssemblyBenchKind.CarpentryAssemblyBench);
            Vector3 boardDim = new Vector3(0.25f, 2.0f, 0.04f);

            float singleOakMass = CompositeAssemblyBenchCore.ComputePartMassKg(AssemblyPartKind.WoodBoard, TimberWoodSpecies.Oak, boardDim, 0.12f);
            float singlePineMass = CompositeAssemblyBenchCore.ComputePartMassKg(AssemblyPartKind.WoodBoard, TimberWoodSpecies.Pine, boardDim, 0.12f);
            Assert.That(singleOakMass, Is.GreaterThan(singlePineMass));

            for (int i = 0; i < 4; i++)
            {
                TimberWoodSpecies sp = i < 2 ? TimberWoodSpecies.Oak : TimberWoodSpecies.Pine;
                var part = AssemblyPartSlot.CreateWoodBoard(
                    sp,
                    MaterialIdCatalog.OakWood,
                    AssemblyStructuralRole.VerticalLeafPlank,
                    new Vector3(0.125f + i * 0.25f, 1.0f, 0f),
                    boardDim,
                    requiredFasteners: 2);
                bench.TryAddPart(in part);
                bench.TryStepHoldToFasten(i, 1, AssemblyFastenerKind.WroughtIronNail, 0.80f, true, out _, out _);
            }

            // Üst kısma cam pencere bölmesi ekle (karışık malzeme kapı — U7-6)
            var glass = AssemblyPartSlot.CreateGlassInsert(
                MaterialIdCatalog.LeadedGlassPane,
                new Vector3(0.50f, 1.50f, 0f),
                new Vector3(0.40f, 0.40f, 0.012f),
                requiredFasteners: 2);
            bench.TryAddPart(in glass);
            bench.TryStepHoldToFasten(4, 1, AssemblyFastenerKind.WroughtIronNail, 0.80f, true, out _, out _);

            Assert.That(bench.TryFinalizeIntoCompositeObject(out FinalizedCompositeObject mixedObj, emitLog: true), Is.True);
            float expectedTotalMass = 2f * singleOakMass + 2f * singlePineMass + glass.MassKg;
            Assert.That(mixedObj.PartCount, Is.EqualTo(5));
            Assert.That(mixedObj.TotalMassKg, Is.EqualTo(expectedTotalMass).Within(1e-3f));
            Assert.That(mixedObj.HasGlassSubPart, Is.True);
            uint oakAndPineBits = (1u << (int)TimberWoodSpecies.Oak) | (1u << (int)TimberWoodSpecies.Pine);
            Assert.That(mixedObj.MixedWoodSpeciesMask & oakAndPineBits, Is.EqualTo(oakAndPineBits));
            // İlk yarı (x < 0.5) ağır Meşe, ikinci yarı (x > 0.5) hafif Çam olduğu için CoM.X < 0.50 m olmalıdır!
            Assert.That(mixedObj.CenterOfMassLocalM.X, Is.LessThan(0.50f));
        }

        [Test]
        public void T_U33_AssemblyBench_TableBoundsOverflowWarning_ExtensionRail32m_And_OnSiteBlueprint()
        {
            // 2.20 × 1.10 m marangoz tezgâhında 3.00 × 1.00 m yüksek kapı taşma uyarısı verir; 3.20 m uzatma kızağı takılınca sığar!
            var carpentryBench = new CompositeAssemblyBench(303u, AssemblyBenchKind.CarpentryAssemblyBench, hasExtensionRail: false);
            var tallPlank = AssemblyPartSlot.CreateWoodBoard(
                TimberWoodSpecies.Oak,
                MaterialIdCatalog.OakWood,
                AssemblyStructuralRole.VerticalLeafPlank,
                new Vector3(0.50f, 1.50f, 0f),
                new Vector3(1.00f, 3.00f, 0.05f));

            AddPartOutcome overflowRes = carpentryBench.TryAddPart(in tallPlank);
            Assert.That(overflowRes.Succeeded, Is.True);
            Assert.That(overflowRes.HasOverflowWarning, Is.True, "3.0 m kapı 2.2 m tablada taşma uyarısı vermelidir.");

            carpentryBench.SetExtensionRail(true);
            carpentryBench.EvaluateBoundsOverflow(out float spanL, out float spanW, out bool hasOverflowAfterExt);
            Assert.That(spanL, Is.EqualTo(3.00f).Within(1e-3f));
            Assert.That(spanW, Is.EqualTo(1.00f).Within(1e-3f));
            Assert.That(hasOverflowAfterExt, Is.False, "3.20 m uzatma kızağı ile 3.00 × 1.00 m kapı tablaya sığmalıdır.");

            // 3.00 × 2.00 m geniş kale kapısı 1.10 m enindeki tablaya sığmaz -> Yerinde Şablon Montajı (OnSiteBlueprintAssembly) uyarısız kabul eder
            var wideGateLeaf = AssemblyPartSlot.CreateWoodBoard(
                TimberWoodSpecies.Ironwood,
                MaterialIdCatalog.Ironwood,
                AssemblyStructuralRole.VerticalLeafPlank,
                new Vector3(1.00f, 1.50f, 0f),
                new Vector3(2.00f, 3.00f, 0.08f));
            AddPartOutcome wideRes = carpentryBench.TryAddPart(in wideGateLeaf);
            Assert.That(wideRes.HasOverflowWarning, Is.True);

            var onSiteBench = new CompositeAssemblyBench(304u, AssemblyBenchKind.OnSiteBlueprintAssembly);
            AddPartOutcome onSiteRes = onSiteBench.TryAddPart(in wideGateLeaf);
            Assert.That(onSiteRes.Succeeded, Is.True);
            Assert.That(onSiteRes.HasOverflowWarning, Is.False);
        }

        [Test]
        public void T_U34_AssemblyBench_PrySinglePart_ReturnsBentIronNails_And_WoodenPegPrimitiveSupport()
        {
            var bench = new CompositeAssemblyBench(404u, AssemblyBenchKind.CarpentryAssemblyBench);
            var goodPlank = AssemblyPartSlot.CreateWoodBoard(
                TimberWoodSpecies.Pine, MaterialIdCatalog.WoodPlank, AssemblyStructuralRole.VerticalLeafPlank,
                new Vector3(0.20f, 1.0f, 0f), new Vector3(0.40f, 2.0f, 0.04f), requiredFasteners: 3);
            var crookedPlank = AssemblyPartSlot.CreateWoodBoard(
                TimberWoodSpecies.Pine, MaterialIdCatalog.WoodPlank, AssemblyStructuralRole.VerticalLeafPlank,
                new Vector3(0.60f, 1.0f, 0f), new Vector3(0.40f, 2.0f, 0.04f), requiredFasteners: 3);

            bench.TryAddPart(in goodPlank);
            bench.TryAddPart(in crookedPlank);
            bench.TryStepHoldToFasten(0, 1, AssemblyFastenerKind.WoodenDowelPeg, 1.20f, true, out _, out _);
            bench.TryStepHoldToFasten(1, 1, AssemblyFastenerKind.WroughtIronNail, 1.20f, true, out _, out _);

            // [K] ile yalnızca yamuk çakılan 2. tahtayı sök: 3 adet BentIronNail çıkar, 1. tahta sağlam kalır (U6-7)
            Assert.That(bench.TryRemovePartWithPry(1, out AssemblyPartSlot priedBoard, out PryRemovalResult salvage, emitLog: true), Is.True);
            Assert.That(priedBoard.IsOccupied, Is.True);
            Assert.That(salvage.BentIronNailCount, Is.EqualTo(3));
            Assert.That(bench.OccupiedPartCount, Is.EqualTo(1));
            Assert.That(bench.GetSlotRef(0).IsFullyFastened, Is.True);

            // 0-metal çağda yalnızca ahşap kavela (WoodenDowelPeg) ile ahşap kapı tamamlanabilir (%75 kesme dayanımı — U6-6)
            Assert.That(bench.TryFinalizeIntoCompositeObject(out FinalizedCompositeObject pegDoor), Is.True);
            Assert.That(pegDoor.EffectiveShearStrengthMultiplier, Is.EqualTo(0.75f).Within(1e-4f));

            // Ağır çelik kapıda ahşap kavela reddedilir; sıcak kaynak (>900 °C) veya demir perçin zorunludur
            var weldBench = new CompositeAssemblyBench(405u, AssemblyBenchKind.BlacksmithWeldingBench);
            var steelPlate = AssemblyPartSlot.CreateSteelPart(
                MaterialIdCatalog.Steel, AssemblyStructuralRole.VerticalLeafPlank,
                new Vector3(0.50f, 1.0f, 0f), new Vector3(1.0f, 2.0f, 0.012f), requiredFasteners: 4, metalTempC: 980f);
            weldBench.TryAddPart(in steelPlate);
            Assert.That(weldBench.TryStepHoldToFasten(0, 1, AssemblyFastenerKind.WoodenDowelPeg, 2.0f, true, out _, out _), Is.False);
            Assert.That(weldBench.TryStepHoldToFasten(0, 1, AssemblyFastenerKind.ForgeHotWeld, 1.60f, true, out int welds, out bool welded), Is.True);
            Assert.That(welds, Is.EqualTo(4));
            Assert.That(welded, Is.True);
        }

        [Test]
        public void T_U35_AssemblyBench_MultiplayerConcurrentCAS_ZeroDoubleFastenerConsume()
        {
            var bench = new CompositeAssemblyBench(505u, AssemblyBenchKind.CarpentryAssemblyBench);
            var heavyBoard = AssemblyPartSlot.CreateWoodBoard(
                TimberWoodSpecies.Oak,
                MaterialIdCatalog.OakWood,
                AssemblyStructuralRole.VerticalLeafPlank,
                new Vector3(0.5f, 1.0f, 0f),
                new Vector3(1.0f, 2.0f, 0.05f),
                requiredFasteners: CompositeAssemblyBenchCore.MaxFastenersPerPart); // 8 bağlantı noktası

            bench.TryAddPart(in heavyBoard);

            int totalSuccessfulCommits = 0;
            using var startGate = new ManualResetEventSlim(false);
            Task[] workers = new Task[8];

            for (int w = 0; w < workers.Length; w++)
            {
                int playerNetId = w + 1;
                workers[w] = Task.Run(() =>
                {
                    startGate.Wait();
                    for (int pt = 0; pt < CompositeAssemblyBenchCore.MaxFastenersPerPart; pt++)
                    {
                        if (bench.TryCommitFastenerPointCAS(0, pt, playerNetId, AssemblyFastenerKind.WroughtIronNail))
                        {
                            Interlocked.Increment(ref totalSuccessfulCommits);
                        }
                    }
                });
            }

            startGate.Set();
            Task.WaitAll(workers);

            Assert.That(totalSuccessfulCommits, Is.EqualTo(CompositeAssemblyBenchCore.MaxFastenersPerPart),
                "8 eşzamanlı oyuncu aynı 8 çivi yuvasına saldırdığında tam 8 çivi tüketilmeli, çifte tüketim = 0 olmalıdır!");
            Assert.That(bench.GetSlotRef(0).CompletedFasteners, Is.EqualTo(CompositeAssemblyBenchCore.MaxFastenersPerPart));
        }

        // =====================================================================
        // FAZ U6 — T-U36 .. T-U42
        // =====================================================================

        [Test]
        public void T_U36_CompositeDoor_ExactMassComAndParallelAxisInertia_LightVsHeavySwingTiming()
        {
            // 1) Analitik doğrulama: W = 1.0 m ince homojen kapı kanadı (x = 0..1.0 m, M = 18 kg) -> CoM.X = 0.50 m, I_y = 1/3 * M * W^2 = 6.0 kg*m^2
            var pineBench = new CompositeAssemblyBench(601u, AssemblyBenchKind.CarpentryAssemblyBench);
            for (int i = 0; i < 4; i++)
            {
                var plank = AssemblyPartSlot.CreateWoodBoard(
                    TimberWoodSpecies.Pine,
                    MaterialIdCatalog.WoodPlank,
                    i == 3 ? AssemblyStructuralRole.DiagonalZBrace : AssemblyStructuralRole.VerticalLeafPlank,
                    new Vector3(0.125f + i * 0.25f, 1.0f, 0f),
                    new Vector3(0.25f, 2.0f, 0.01f),
                    requiredFasteners: 2);
                plank.MassKg = 4.5f; // 4 * 4.5 = 18.0 kg tam referans
                pineBench.TryAddPart(in plank);
                pineBench.TryStepHoldToFasten(i, 1, AssemblyFastenerKind.WroughtIronNail, 0.80f, true, out _, out _);
            }

            Assert.That(pineBench.TryFinalizeIntoCompositeObject(out FinalizedCompositeObject lightDoorObj), Is.True);
            Assert.That(lightDoorObj.TotalMassKg, Is.EqualTo(18.0f).Within(1e-4f));
            Assert.That(lightDoorObj.CenterOfMassLocalM.X, Is.EqualTo(0.50f).Within(1e-4f));
            // 1/3 * 18 * 1.0^2 = 6.0 (+ kalınlık terimi 1/12 * 18 * 0.01^2 = 0.00015)
            Assert.That(lightDoorObj.InertiaYKgM2, Is.EqualTo(6.00015f).Within(1e-2f));

            // 2) 18 kg çam oda kapısı (~0.6 sn çevik açılış) vs 180 kg demir kale kapısı (~2.4 sn ağır salınım)
            CompositeDoorRecord lightDoor = CompositeDoorRecord.CreateFromFinalizedAssembly(
                1u, in lightDoorObj, HingeKind.IronHinge, 2, supportPieceIdx: 10,
                HingedCompositeDoorSystem.GetPresetSupportMaxTorqueNm(DoorSupportPresetKind.PineStud10x10));

            var ironBench = new CompositeAssemblyBench(602u, AssemblyBenchKind.BlacksmithWeldingBench);
            var ironLeaf = AssemblyPartSlot.CreateSteelPart(
                MaterialIdCatalog.Steel, AssemblyStructuralRole.VerticalLeafPlank,
                new Vector3(0.60f, 1.10f, 0f), new Vector3(1.20f, 2.20f, 0.02f),
                requiredFasteners: 4, metalTempC: 980f, explicitMassKg: 180.0f);
            ironBench.TryAddPart(in ironLeaf);
            ironBench.TryStepHoldToFasten(0, 1, AssemblyFastenerKind.ForgeHotWeld, 1.60f, true, out _, out _);
            Assert.That(ironBench.TryFinalizeIntoCompositeObject(out FinalizedCompositeObject heavyIronObj), Is.True);

            CompositeDoorRecord heavyDoor = CompositeDoorRecord.CreateFromFinalizedAssembly(
                2u, in heavyIronObj, HingeKind.HeavyForgedHinge, 3, supportPieceIdx: 11,
                HingedCompositeDoorSystem.GetPresetSupportMaxTorqueNm(DoorSupportPresetKind.MasonryBrickOrAshlarJamb));

            // Tek karede -90° ışınlanma YOK: ilk 0.05 sn adımda açı küçük ve yumuşak artar
            HingedCompositeDoorSystem.StepDoorAngularDynamics(ref lightDoor, dtSeconds: 0.05f, pushTorqueNm: 58.0f);
            Assert.That(lightDoor.CurrentAngleRad, Is.GreaterThan(0.005f).And.LessThan(0.25f));

            float lightTimeTo90Deg = 0.05f;
            while (lightDoor.CurrentAngleRad < MathF.PI * 0.5f && lightTimeTo90Deg < 5.0f)
            {
                HingedCompositeDoorSystem.StepDoorAngularDynamics(ref lightDoor, dtSeconds: 0.02f, pushTorqueNm: 58.0f);
                lightTimeTo90Deg += 0.02f;
            }

            float heavyTimeTo90Deg = 0f;
            while (heavyDoor.CurrentAngleRad < MathF.PI * 0.5f && heavyTimeTo90Deg < 6.0f)
            {
                HingedCompositeDoorSystem.StepDoorAngularDynamics(ref heavyDoor, dtSeconds: 0.02f, pushTorqueNm: 92.0f);
                heavyTimeTo90Deg += 0.02f;
            }

            Assert.That(lightTimeTo90Deg, Is.InRange(0.45f, 0.85f), "18 kg çam kapı ~0.6 sn civarında çevik açılmalıdır.");
            Assert.That(heavyTimeTo90Deg, Is.InRange(2.00f, 3.20f), "180 kg demir kapı ~2.2–3.0 sn ağır salınımla açılmalıdır.");
            Assert.That(heavyTimeTo90Deg, Is.GreaterThan(lightTimeTo90Deg * 2.5f));
        }

        [Test]
        public void T_U37_HingeMountSafety_GreenYellowAllowed_And_ThinWillowBattenOverloadBreak()
        {
            float willowTauMax = HingedCompositeDoorSystem.GetPresetSupportMaxTorqueNm(DoorSupportPresetKind.ThinWillowBatten3x10); // 95 N*m

            // 1) 15 kg hafif kepenk (L_cm = 0.40 m -> tau = 58.86 Nm < 66.5 Nm) + 0-metal LeatherStrapHinge (<= 30 kg) -> GreenSafe
            HingeMountEvaluation greenEval = HingedCompositeDoorSystem.EvaluateHingeMountSafety(
                doorMassKg: 15.0f, comHorizontalLeverArmM: 0.40f, supportMaxTorqueNm: willowTauMax,
                hingeKind: HingeKind.LeatherStrapHinge, hingeCount: 2, emitLog: true, doorIdForLog: 10u);
            Assert.That(greenEval.SafetyState, Is.EqualTo(HingeMountSafetyState.GreenSafe));
            Assert.That(greenEval.IsMountAllowed, Is.True);
            Assert.That(greenEval.HasLeatherOverMassWarning, Is.False);

            // 2) 18 kg kapı (L_cm = 0.45 m -> tau = 79.46 Nm in [66.5, 95.0]) -> YellowWarning ve MONTAJA İZİN VERİLİR!
            HingeMountEvaluation yellowEval = HingedCompositeDoorSystem.EvaluateHingeMountSafety(
                doorMassKg: 18.0f, comHorizontalLeverArmM: 0.45f, supportMaxTorqueNm: willowTauMax,
                hingeKind: HingeKind.IronHinge, hingeCount: 2, emitLog: true, doorIdForLog: 11u);
            Assert.That(yellowEval.SafetyState, Is.EqualTo(HingeMountSafetyState.YellowWarning));
            Assert.That(yellowEval.IsMountAllowed, Is.True, "Sarı uyarı oyuncuyu yapay olarak kilitlememelidir!");

            // Sert çarpmada (k_dyn = 1.45 -> tau = 115.2 Nm > 95 Nm) aynı Yellow kapı OverloadBreak'e geçer
            HingeMountEvaluation yellowSlamEval = HingedCompositeDoorSystem.EvaluateHingeMountSafety(
                doorMassKg: 18.0f, comHorizontalLeverArmM: 0.45f, supportMaxTorqueNm: willowTauMax,
                hingeKind: HingeKind.IronHinge, hingeCount: 2, dynamicMultiplier: 1.45f);
            Assert.That(yellowSlamEval.SafetyState, Is.EqualTo(HingeMountSafetyState.OverloadBreak));

            // 3) İnce 3x10 Söğüt çıtaya 140 kg demir kapı takma (L_cm = 0.55 m -> tau = 755.37 Nm > 95 Nm — U7-2):
            // Takmaya izin verir, 0.25 sn çıtırtı sonrası ince çıta kırılır ve kapı devrilir!
            CompositeDoorRecord overloadedDoor = new CompositeDoorRecord
            {
                DoorId = 12u,
                PartCount = 6,
                MassKg = 140.0f,
                ComOffsetM = new Vector3(0.55f, 1.0f, 0f),
                InertiaY = 62.0f,
                MinAngleRad = -1.6f,
                MaxAngleRad = 1.6f,
                LeafBoundsMinLocalM = new Vector3(0f, 0f, -0.03f),
                LeafBoundsMaxLocalM = new Vector3(1.10f, 2.10f, 0.03f)
            };

            Assert.That(HingedCompositeDoorSystem.TryMountDoorOnSupport(
                ref overloadedDoor, supportPieceIdx: 42, supportMaxTorqueNm: willowTauMax,
                HingeKind.HeavyForgedHinge, hingeCount: 3, out HingeMountEvaluation mountEval,
                overloadCrackDelaySec: 0.25f, emitLog: true), Is.True);
            Assert.That(mountEval.SafetyState, Is.EqualTo(HingeMountSafetyState.OverloadBreak));
            Assert.That(mountEval.IsMountAllowed, Is.True);

            // 0.10 sn: henüz çatırdıyor
            DoorDynamicsStepResult step1 = HingedCompositeDoorSystem.StepDoorAngularDynamics(ref overloadedDoor, 0.10f, 0f);
            Assert.That(step1.SupportBrokeThisStep, Is.False);
            Assert.That(overloadedDoor.IsBrokenFree, Is.False);

            // +0.20 sn (toplam 0.30 sn >= 0.25 sn): ince çıta kırılır, kapı ekseninden kopup devrilir!
            DoorDynamicsStepResult step2 = HingedCompositeDoorSystem.StepDoorAngularDynamics(ref overloadedDoor, 0.20f, 0f, emitLog: true);
            Assert.That(step2.SupportBrokeThisStep, Is.True);
            Assert.That(overloadedDoor.IsBrokenFree, Is.True);
            Assert.That(overloadedDoor.SupportPieceIdx, Is.EqualTo(-1));
        }

        [Test]
        public void T_U38_TenHingesNeverIncreaseSupportBeamTauMax()
        {
            float willowTauMax = HingedCompositeDoorSystem.GetPresetSupportMaxTorqueNm(DoorSupportPresetKind.ThinWillowBatten3x10); // 95 Nm

            HingeMountEvaluation eval1Hinge = HingedCompositeDoorSystem.EvaluateHingeMountSafety(
                doorMassKg: 140.0f, comHorizontalLeverArmM: 0.55f, supportMaxTorqueNm: willowTauMax,
                hingeKind: HingeKind.HeavyForgedHinge, hingeCount: 1);

            HingeMountEvaluation eval10Hinges = HingedCompositeDoorSystem.EvaluateHingeMountSafety(
                doorMassKg: 140.0f, comHorizontalLeverArmM: 0.55f, supportMaxTorqueNm: willowTauMax,
                hingeKind: HingeKind.HeavyForgedHinge, hingeCount: 10);

            // Menteşe başına düşen kesme yükü 10 kat düşer, FAKAT taşıyıcı direğin kendi tauMax'ı (95 Nm) ASLA artmaz!
            Assert.That(eval10Hinges.PerHingeTorqueNm, Is.EqualTo(eval1Hinge.PerHingeTorqueNm * 0.10f).Within(1e-2f));
            Assert.That(eval10Hinges.SupportMaxTorqueNm, Is.EqualTo(95.0f).Within(1e-4f));
            Assert.That(eval10Hinges.SupportTorqueRatio, Is.EqualTo(eval1Hinge.SupportTorqueRatio).Within(1e-4f));
            Assert.That(eval10Hinges.SafetyState, Is.EqualTo(HingeMountSafetyState.OverloadBreak));

            // 10 menteşeyle takılsa bile ince çıta yine kırılır (U7-3)
            CompositeDoorRecord door10 = new CompositeDoorRecord
            {
                DoorId = 38u,
                PartCount = 4,
                MassKg = 140.0f,
                ComOffsetM = new Vector3(0.55f, 1.0f, 0f),
                InertiaY = 60.0f,
                MinAngleRad = -1.6f,
                MaxAngleRad = 1.6f
            };
            HingedCompositeDoorSystem.TryMountDoorOnSupport(
                ref door10, 7, willowTauMax, HingeKind.HeavyForgedHinge, hingeCount: 10, out _, overloadCrackDelaySec: 0.20f);
            DoorDynamicsStepResult res = HingedCompositeDoorSystem.StepDoorAngularDynamics(ref door10, 0.25f, 0f);
            Assert.That(res.SupportBrokeThisStep, Is.True);
            Assert.That(door10.IsBrokenFree, Is.True);
        }

        [Test]
        public void T_U39_DoorObbSweepCollision_StopsAtWheelbarrowAndWallObstacle()
        {
            // Kapı: menteşe (0,0,0), kapalıyken +X yönünde [0..1.0 m], +Y etrafında +theta açısı kanadı -Z bölgesine süpürür
            CompositeDoorRecord door = new CompositeDoorRecord
            {
                DoorId = 39u,
                PartCount = 4,
                MassKg = 24.0f,
                ComOffsetM = new Vector3(0.50f, 1.0f, 0f),
                InertiaY = 8.0f,
                MinAngleRad = -1.8f,
                MaxAngleRad = 1.8f,
                HingeKind = HingeKind.IronHinge,
                HingeCount = 2,
                SupportPieceIdx = 5,
                SupportMaxTorqueNm = 2400f,
                HasZBrace = true,
                HingeOriginWorld = Vector3.Zero,
                HingeBaseRotation = Quaternion.Identity,
                LeafBoundsMinLocalM = new Vector3(0.02f, 0.0f, -0.025f),
                LeafBoundsMaxLocalM = new Vector3(1.00f, 2.0f, 0.025f)
            };

            // El arabasını ~34° açılma yayının üzerine koy (x = 0.72, z = -0.66, yarı-boyut 0.16)
            Span<OrientedBox3D> obstacles = stackalloc OrientedBox3D[1];
            obstacles[0] = OrientedBox3D.FromPositionRotationHalfExtents(
                new Vector3(0.72f, 0.45f, -0.66f),
                Quaternion.Identity,
                new Vector3(0.16f, 0.40f, 0.16f));

            bool everBlocked = false;
            float hitAngleDeg = 0f;
            for (int frame = 0; frame < 40; frame++)
            {
                DoorDynamicsStepResult step = HingedCompositeDoorSystem.StepDoorAngularDynamics(
                    ref door,
                    dtSeconds: 0.025f,
                    pushTorqueNm: 55.0f,
                    windSpeedMps: 0f,
                    windDirectionWorld: Vector3.UnitZ,
                    worldObstacles: obstacles,
                    emitLog: true);

                if (step.BlockedBySweep)
                {
                    everBlocked = true;
                    hitAngleDeg = step.ContactAngleRad * (180.0f / MathF.PI);
                    Assert.That(step.HitObstacleIndex, Is.EqualTo(0));
                    break;
                }
            }

            Assert.That(everBlocked, Is.True, "Kapı arkasındaki el arabasının içinden geçmemeli, OBB süpürme ile durmalıdır (U7-7).");
            Assert.That(hitAngleDeg, Is.InRange(24.0f, 44.0f));
            Assert.That(door.AngularVelRadSec, Is.EqualTo(0f).Within(1e-4f));

            // Duvarda kapı boşluğu açılmamışsa (U7-11) kapı 0°–5° aralığında hemen duvara çarpıp durur
            door.CurrentAngleRad = 0f;
            door.AngularVelRadSec = 0f;
            obstacles[0] = OrientedBox3D.FromPositionRotationHalfExtents(
                new Vector3(0.55f, 1.0f, -0.14f),
                Quaternion.Identity,
                new Vector3(0.50f, 1.0f, 0.08f));

            DoorDynamicsStepResult wallStep = HingedCompositeDoorSystem.StepDoorAngularDynamics(
                ref door, 0.10f, pushTorqueNm: 60.0f, 0f, Vector3.UnitZ, obstacles);
            Assert.That(wallStep.BlockedBySweep, Is.True);
            Assert.That(door.CurrentAngleRad * (180.0f / MathF.PI), Is.LessThanOrEqualTo(6.0f));
        }

        [Test]
        public void T_U40_ZBracelessDoorSagGrowth_Vs_ZBracedZeroSag()
        {
            CompositeDoorRecord unbraced = new CompositeDoorRecord
            {
                DoorId = 40u,
                PartCount = 4,
                MassKg = 48.0f,
                ComOffsetM = new Vector3(0.55f, 1.0f, 0f),
                InertiaY = 19.0f,
                MinAngleRad = -1.7f,
                MaxAngleRad = 1.7f,
                HingeKind = HingeKind.IronHinge,
                HingeCount = 2,
                SupportPieceIdx = 1,
                SupportMaxTorqueNm = 2400f,
                HasZBrace = false
            };

            CompositeDoorRecord zBraced = unbraced;
            zBraced.DoorId = 41u;
            zBraced.HasZBrace = true;

            for (int i = 0; i < 60; i++)
            {
                float dir = (i < 30) ? 75.0f : -75.0f;
                HingedCompositeDoorSystem.StepDoorAngularDynamics(ref unbraced, 0.10f, pushTorqueNm: dir);
                HingedCompositeDoorSystem.StepDoorAngularDynamics(ref zBraced, 0.10f, pushTorqueNm: dir);
            }

            Assert.That(unbraced.SagAngleRad, Is.GreaterThan(0.015f), "Z-kuşaksız kapı kendi ağırlığı ve salınımla sarkmalıdır (U7-5).");
            Assert.That(zBraced.SagAngleRad, Is.EqualTo(0f).Within(1e-6f), "Çapraz Z-kuşaklı kapı sarkmamalıdır.");
        }

        [Test]
        public void T_U41_WindTorque_SwingsUnboltedLightWoodDoor_RespectsSlideBolt_And_CannotMoveHeavyIronGate()
        {
            CompositeDoorRecord lightWoodDoor = new CompositeDoorRecord
            {
                DoorId = 410u,
                PartCount = 4,
                MassKg = 18.0f,
                ComOffsetM = new Vector3(0.475f, 1.0f, 0f),
                InertiaY = 5.42f,
                MinAngleRad = -1.7f,
                MaxAngleRad = 1.7f,
                HingeKind = HingeKind.IronHinge,
                HingeCount = 2,
                SupportPieceIdx = 1,
                SupportMaxTorqueNm = 420f,
                IsBolted = true,
                HasZBrace = true,
                IsSleeping = true,
                LeafBoundsMinLocalM = new Vector3(0f, 0f, -0.02f),
                LeafBoundsMaxLocalM = new Vector3(0.95f, 2.0f, 0.02f)
            };

            CompositeDoorRecord heavyIronGate = new CompositeDoorRecord
            {
                DoorId = 411u,
                PartCount = 5,
                MassKg = 180.0f,
                ComOffsetM = new Vector3(0.60f, 1.1f, 0f),
                InertiaY = 86.4f,
                MinAngleRad = -1.7f,
                MaxAngleRad = 1.7f,
                HingeKind = HingeKind.HeavyForgedHinge,
                HingeCount = 3,
                SupportPieceIdx = 2,
                SupportMaxTorqueNm = 3200f,
                IsBolted = false,
                HasZBrace = true,
                IsSleeping = true,
                LeafBoundsMinLocalM = new Vector3(0f, 0f, -0.03f),
                LeafBoundsMaxLocalM = new Vector3(1.20f, 2.20f, 0.03f)
            };

            // 1) Sürgü (IsBolted = true) çekiliyken 15 m/s fırtına hafif ahşap kapıyı AÇAMAZ
            HingedCompositeDoorSystem.StepDoorAngularDynamics(
                ref lightWoodDoor, 1.0f, pushTorqueNm: 0f, windSpeedMps: 15.0f,
                windDirectionWorld: -Vector3.UnitZ, ReadOnlySpan<OrientedBox3D>.Empty);
            Assert.That(lightWoodDoor.CurrentAngleRad, Is.EqualTo(0f).Within(1e-5f));

            // 2) Sürgü açılınca (IsBolted = false) aynı 15 m/s fırtına hafif ahşap kapıyı savurup açar!
            lightWoodDoor.IsBolted = false;
            HingedCompositeDoorSystem.StepDoorAngularDynamics(
                ref lightWoodDoor, 1.0f, pushTorqueNm: 0f, windSpeedMps: 15.0f,
                windDirectionWorld: -Vector3.UnitZ, ReadOnlySpan<OrientedBox3D>.Empty);
            Assert.That(MathF.Abs(lightWoodDoor.CurrentAngleRad), Is.GreaterThan(0.35f));

            // 3) Aynı 15 m/s rüzgâr sürgüsüz 180 kg ağır demir kale kapısını etkileyemez (DOK1 §7.4)
            HingedCompositeDoorSystem.StepDoorAngularDynamics(
                ref heavyIronGate, 1.0f, pushTorqueNm: 0f, windSpeedMps: 15.0f,
                windDirectionWorld: -Vector3.UnitZ, ReadOnlySpan<OrientedBox3D>.Empty);
            Assert.That(heavyIronGate.CurrentAngleRad, Is.EqualTo(0f).Within(1e-5f));
        }

        [Test]
        public void T_U42_SupportPostCut_BreaksDoorFreeAsSingleCompositeBody_And_GlassSubPartBreak()
        {
            CompositeDoorRecord mixedDoor = new CompositeDoorRecord
            {
                DoorId = 420u,
                AssemblyRefId = 88u,
                PartCount = 5,
                MassKg = 46.0f,
                ComOffsetM = new Vector3(0.50f, 1.0f, 0f),
                InertiaY = 16.0f,
                MinAngleRad = -1.7f,
                MaxAngleRad = 1.7f,
                HingeKind = HingeKind.IronHinge,
                HingeCount = 2,
                SupportPieceIdx = 99,
                SupportMaxTorqueNm = 2400f,
                HasZBrace = true,
                HasGlassSubPart = true,
                IsGlassShattered = false,
                GlassSubPartMassKg = 4.0f,
                GlassSubPartLocalPosM = new Vector3(0.55f, 1.50f, 0f),
                LeafBoundsMinLocalM = new Vector3(0f, 0f, -0.025f),
                LeafBoundsMaxLocalM = new Vector3(1.0f, 2.0f, 0.025f)
            };

            // 1) Yalnızca cam pencere kırılırsa (U7-6) kütle ve I_y azalır ama kapı menteşesinde çalışmaya devam eder!
            CompositeDoorRecord windowBrokenDoor = mixedDoor;
            Assert.That(HingedCompositeDoorSystem.TryBreakGlassSubPart(ref windowBrokenDoor), Is.True);
            Assert.That(windowBrokenDoor.IsGlassShattered, Is.True);
            Assert.That(windowBrokenDoor.IsBrokenFree, Is.False);
            Assert.That(windowBrokenDoor.MassKg, Is.EqualTo(42.0f).Within(1e-4f));
            Assert.That(windowBrokenDoor.InertiaY, Is.LessThan(16.0f));
            HingedCompositeDoorSystem.StepDoorAngularDynamics(ref windowBrokenDoor, 0.40f, pushTorqueNm: 55.0f);
            Assert.That(windowBrokenDoor.CurrentAngleRad, Is.GreaterThan(0.20f), "Camı kırılan kapı kanadı çalışmaya devam etmelidir.");

            // 2) [K] ile sağlam söküp başka söveye yeniden takma (U7-8)
            Assert.That(HingedCompositeDoorSystem.TryDismountIntactDoor(ref windowBrokenDoor), Is.True);
            Assert.That(windowBrokenDoor.SupportPieceIdx, Is.EqualTo(-1));
            Assert.That(windowBrokenDoor.IsBrokenFree, Is.False);
            Assert.That(HingedCompositeDoorSystem.TryMountDoorOnSupport(
                ref windowBrokenDoor, 105, 2400f, HingeKind.IronHinge, 2, out _), Is.True);
            Assert.That(windowBrokenDoor.SupportPieceIdx, Is.EqualTo(105));

            // 3) Taşıyıcı direk baltayla kesildiğinde (U7-1) menteşe bağı kopar, kapı tek parça bileşik gövde olarak devrilir ve camı kırılır!
            RevisionDiagnosticLogger.Clear();
            HingedCompositeDoorSystem.NotifySupportPieceBrokenOrCut(ref mixedDoor, fallImpactSpeedMps: 5.0f, emitLog: true);
            Assert.That(mixedDoor.IsBrokenFree, Is.True);
            Assert.That(mixedDoor.SupportPieceIdx, Is.EqualTo(-1));
            Assert.That(mixedDoor.PartCount, Is.EqualTo(5), "Bileşik kapı parçalara dağılmadan tek parça gövde referansını korumalıdır.");
            Assert.That(mixedDoor.IsGlassShattered, Is.True);
            Assert.That(RevisionDiagnosticLogger.BufferedCount, Is.GreaterThanOrEqualTo(1));
        }
    }
}
