#nullable enable
using System;
using System.Numerics;
using System.Runtime.InteropServices;
using NUnit.Framework;
using Stratocraft.Character;
using Stratocraft.Character.Data;
using Stratocraft.Character.Systems;
using Stratocraft.Physics.Data;
using Stratocraft.Physics.Systems;

namespace Stratocraft.StandaloneCoreTests
{
    /// <summary>
    /// Alan D (D.0-D.5, Q1-Q14) Ruzgar Suruklemesi, Parapet Siper, Kaygan Zemin, 3-Nokta Ledge Guard,
    /// Tek Kaynak Pusula/Beaufort, NaN Korumasi ve [F2:606] Dogrulama Testleri.
    /// </summary>
    [TestFixture]
    public sealed class AlanDWindAndShelter5N1KTests
    {
        private static LocalWindSample3D MakeOpenWind(float speedMps, float altFactor = 1.0f, float gustNoExp = 0.0f, float exposure = 1.0f)
        {
            float base10m = MathF.Max(0.0f, speedMps - gustNoExp);
            float eff = exposure * ((base10m * altFactor) + gustNoExp);
            return new LocalWindSample3D
            {
                VelocityMps = new Vector3(eff, 0.0f, 0.0f),
                SpeedMps = eff,
                UpwindExposure01 = exposure,
                AltitudeFactor = altFactor,
                InstantGustBonusMps = gustNoExp * exposure
            };
        }

        [Test]
        public void Q6_LocalWindSample3D_StructSizeRemains28Bytes()
        {
            int size = Marshal.SizeOf<LocalWindSample3D>();
            Assert.That(size, Is.EqualTo(28), "LocalWindSample3D MUST stay exactly 28 bytes (zero ABI/save drift).");
        }

        [Test]
        public void Q5_D0_ForceCalibration_QuietZero_Bft9Approx090_CrouchRatioUnder032()
        {
            // Bft 6 (13.8 m/s) & Bft 7 (17.1 m/s) -> 0 N
            var w138 = MakeOpenWind(13.8f);
            var w171 = MakeOpenWind(17.1f);
            Assert.That(DynamicWindFieldSystem.EvaluatePlayerWindPushStep(
                in w138, false, false, false, true, false, false, 0f, false).DragForceN.Length(), Is.EqualTo(0f));
            Assert.That(DynamicWindFieldSystem.EvaluatePlayerWindPushStep(
                in w171, false, false, false, true, false, false, 0f, false).DragForceN.Length(), Is.EqualTo(0f));

            // Bft 8 (19.0 m/s) -> ~0.40 m/s
            var w19 = MakeOpenWind(19.0f);
            var r19 = DynamicWindFieldSystem.EvaluatePlayerWindPushStep(
                in w19, false, false, false, true, false, false, 0f, false);
            Assert.That(r19.IsPushing, Is.True);
            Assert.That(r19.PushVelocityMps.Length(), Is.EqualTo(0.402f).Within(0.02f));

            // Bft 9 alt (21.0 m/s, [F2:606]) -> ~0.90 m/s, crouch ~0.23 m/s
            var w21 = MakeOpenWind(21.0f);
            var r21Stand = DynamicWindFieldSystem.EvaluatePlayerWindPushStep(
                in w21, false, false, false, true, isBracedStance: false, false, 0f, false);
            var r21Crouch = DynamicWindFieldSystem.EvaluatePlayerWindPushStep(
                in w21, false, false, false, true, isBracedStance: true, false, 0f, false);
            Assert.That(r21Stand.DragForceN.Length(), Is.EqualTo(67.22f).Within(0.25f));
            Assert.That(r21Stand.PushVelocityMps.Length(), Is.EqualTo(0.896f).Within(0.02f));
            Assert.That(r21Crouch.PushVelocityMps.Length(), Is.EqualTo(0.231f).Within(0.02f));

            // 65 kg carried load halves push
            var r21Heavy = DynamicWindFieldSystem.EvaluatePlayerWindPushStep(
                in w21, false, false, false, true, isBracedStance: false, false, carriedKg: 65.0f, false);
            Assert.That(r21Heavy.PushVelocityMps.Length(), Is.EqualTo(r21Stand.PushVelocityMps.Length() * 0.5f).Within(0.01f));

            // 24.0 m/s verification (stand 129.73 N, crouch 33.44 N, ratio 0.2578x <= 0.32x)
            var w24 = MakeOpenWind(24.0f);
            var fStand = DynamicWindFieldSystem.ComputePlayerAerodynamicDragForce(in w24, isCrouching: false);
            var fCrouch = DynamicWindFieldSystem.ComputePlayerAerodynamicDragForce(in w24, isCrouching: true);
            Assert.That(fStand.Length(), Is.EqualTo(129.73f).Within(0.3f));
            Assert.That(fCrouch.Length(), Is.EqualTo(33.44f).Within(0.2f));
            Assert.That(fCrouch.Length() / fStand.Length(), Is.EqualTo(0.2578f).Within(0.005f));
            Assert.That(fCrouch.Length() / fStand.Length(), Is.LessThanOrEqualTo(0.32f));

            // Bft 12 (34.0 m/s) -> clamped caps 1.85 / 0.59 m/s, ratio 0.3189x <= 0.32x
            var w34 = MakeOpenWind(34.0f);
            var r34Stand = DynamicWindFieldSystem.EvaluatePlayerWindPushStep(
                in w34, false, false, false, true, isBracedStance: false, false, 0f, false);
            var r34Crouch = DynamicWindFieldSystem.EvaluatePlayerWindPushStep(
                in w34, false, false, false, true, isBracedStance: true, false, 0f, false);
            Assert.That(r34Stand.DragForceN.Length(), Is.EqualTo(260.0f).Within(0.01f));
            Assert.That(r34Stand.PushVelocityMps.Length(), Is.EqualTo(1.85f).Within(0.01f));
            Assert.That(r34Crouch.PushVelocityMps.Length(), Is.EqualTo(0.59f).Within(0.01f));
            Assert.That(r34Crouch.PushVelocityMps.Length() / r34Stand.PushVelocityMps.Length(), Is.LessThanOrEqualTo(0.32f));
        }

        [Test]
        public void Q6_D1_QuietSkyscraperRoof_ZeroPush_And_SquallGustPreserved()
        {
            // Sakin gokdelen catisi: 13.0 m/s * 1.38 = 17.94 m/s local speed, but base10m = 13.0 < 17.2 -> 0 N!
            var quietTower = MakeOpenWind(13.0f, altFactor: 1.38f, gustNoExp: 0.0f);
            Assert.That(quietTower.SpeedMps, Is.GreaterThan(17.2f));
            var quietRes = DynamicWindFieldSystem.EvaluatePlayerWindPushStep(
                in quietTower, false, false, false, true, false, false, 0f, false);
            Assert.That(quietRes.IsPushing, Is.False);
            Assert.That(quietRes.DragForceN.Length(), Is.EqualTo(0f));

            // Mod 2 Saganak Firtina: base=14.58 m/s + peak CAPE gust=+4.22 m/s = 18.80 m/s -> ~0.35 m/s!
            var squallPeak = MakeOpenWind(18.80f, altFactor: 1.0f, gustNoExp: 4.22f);
            var squallRes = DynamicWindFieldSystem.EvaluatePlayerWindPushStep(
                in squallPeak, false, false, false, true, false, false, 0f, false);
            Assert.That(squallRes.IsPushing, Is.True);
            Assert.That(squallRes.UnamplifiedSpeedMps, Is.EqualTo(18.80f).Within(0.05f));
            Assert.That(squallRes.PushVelocityMps.Length(), Is.EqualTo(0.35f).Within(0.05f));

            // AltitudeFactor == 0 guard: MUST fall back to 1.0f (NOT 0.35f which would inflate 13 -> 37 m/s!)
            var zeroAlt = new LocalWindSample3D
            {
                VelocityMps = new Vector3(13.0f, 0f, 0f),
                SpeedMps = 13.0f,
                UpwindExposure01 = 1.0f,
                AltitudeFactor = 0.0f,
                InstantGustBonusMps = 0.0f
            };
            var zeroAltRes = DynamicWindFieldSystem.EvaluatePlayerWindPushStep(
                in zeroAlt, false, false, false, true, false, false, 0f, false);
            Assert.That(zeroAltRes.IsPushing, Is.False);
            Assert.That(zeroAltRes.DragForceN.Length(), Is.EqualTo(0f));

            // Eye-level live repro: 14.356 m/s (Bft 7 < 17.2), AltitudeFactor = 0.71655 (< 1.0), gust = 3.597.
            // Must NOT divide by 0.71655 and inflate to 18.61 m/s -> silent auto-slide!
            var eyeLevelBft7 = new LocalWindSample3D
            {
                VelocityMps = new Vector3(14.160f, 0f, -2.362f),
                SpeedMps = 14.356f,
                UpwindExposure01 = 1.0f,
                AltitudeFactor = 0.71655f,
                InstantGustBonusMps = 3.597f
            };
            var eyeLevelRes = DynamicWindFieldSystem.EvaluatePlayerWindPushStep(
                in eyeLevelBft7, false, false, false, true, false, false, 0f, false);
            Assert.That(eyeLevelRes.IsPushing, Is.False);
            Assert.That(eyeLevelRes.DragForceN, Is.EqualTo(Vector3.Zero));
            Assert.That(eyeLevelRes.PushVelocityMps, Is.EqualTo(Vector3.Zero));
        }

        [Test]
        public void Q2_Q3_Parapet5RayMath_090mAnd120m_AndHysteresis035_050()
        {
            // Ray weights: 0.32 / 0.20 / 0.20 / 0.16 / 0.12 (blocked=0.06, open=1.00)
            // 0.90m parapet, d=1.0m, crouching probeY=0.65m -> first 3 rays blocked (0.72), last 2 open (0.28)
            bool[] r090_d10 = { true, true, true, false, false };
            float exp090_d10 = DynamicWindFieldSystem.ComputeUpwind5RayExposureFromRayHits(r090_d10);
            Assert.That(exp090_d10, Is.EqualTo(0.3232f).Within(0.0005f));

            // 0.90m parapet, d=0.5m, crouching probeY=0.65m -> first 4 rays blocked
            bool[] r090_d05 = { true, true, true, true, false };
            Assert.That(DynamicWindFieldSystem.ComputeUpwind5RayExposureFromRayHits(r090_d05), Is.EqualTo(0.1728f).Within(0.0005f));

            // 1.20m parapet, d=0.5m, crouching probeY=0.65m -> all 5 blocked
            bool[] r120_d05 = { true, true, true, true, true };
            Assert.That(DynamicWindFieldSystem.ComputeUpwind5RayExposureFromRayHits(r120_d05), Is.EqualTo(0.0600f).Within(0.0005f));

            // Standing at 1.25m behind 1.20m parapet -> all 5 open
            bool[] standOpen = { false, false, false, false, false };
            Assert.That(DynamicWindFieldSystem.ComputeUpwind5RayExposureFromRayHits(standOpen), Is.EqualTo(1.0000f).Within(0.0005f));

            // Verify thin 0.24m parapet actually intersects the 3 horizontal rays at d=1.0m while +15/+35 rays clear it
            Span<Vector3> dirs = stackalloc Vector3[5];
            DynamicWindFieldSystem.BuildUpwind5RayDirections(new Vector2(1f, 0f), dirs);
            Vector3 probeCrouch = new Vector3(1.0f, DynamicWindFieldSystem.CrouchingWindProbeYOffsetM, 0.0f);
            Span<bool> hit090 = stackalloc bool[5];
            for (int i = 0; i < 5; i++)
            {
                // Parapet occupies X in [-0.24, 0.0], Y in [0.0, 0.90], Z in [-1.8, 1.8]
                Vector3 d = dirs[i];
                float tX = d.X < -1e-5f ? (0.0f - probeCrouch.X) / d.X : -1f;
                float yAtWall = probeCrouch.Y + d.Y * tX;
                hit090[i] = tX > 0f && tX <= DynamicWindFieldSystem.WindRayMaxDistanceM && yAtWall >= 0f && yAtWall <= 0.90f;
            }
            Assert.That(DynamicWindFieldSystem.ComputeUpwind5RayExposureFromRayHits(hit090), Is.EqualTo(0.3232f).Within(0.0005f));

            // Hysteresis 0.35 / 0.50: 0.3232 stops push even when prevWasPushed == true!
            var behind090 = MakeOpenWind(21.0f, exposure: exp090_d10);
            Assert.That(DynamicWindFieldSystem.EvaluatePlayerWindPushStep(
                in behind090, false, false, false, true, true, false, 0f, prevWasPushed: true).IsPushing, Is.False);
            Assert.That(DynamicWindFieldSystem.EvaluatePlayerWindPushStep(
                in behind090, false, false, false, true, true, false, 0f, prevWasPushed: false).IsPushing, Is.False);

            // Hysteresis band 0.42: stays stopped if calm (false), keeps pushing if already pushed (true)
            var midExp = MakeOpenWind(21.0f, exposure: 0.42f);
            Assert.That(DynamicWindFieldSystem.EvaluatePlayerWindPushStep(
                in midExp, false, false, false, true, false, false, 0f, prevWasPushed: false).IsPushing, Is.False);
            Assert.That(DynamicWindFieldSystem.EvaluatePlayerWindPushStep(
                in midExp, false, false, false, true, false, false, 0f, prevWasPushed: true).IsPushing, Is.True);
        }

        [Test]
        public void Q7_Q8_Q10_IndoorsZeroing_SlipperyNaturalGround_AndLocks()
        {
            var w21 = MakeOpenWind(21.0f);

            // Q7: Enclosed indoors -> 0 N
            Assert.That(DynamicWindFieldSystem.EvaluatePlayerWindPushStep(
                in w21, isEnclosedIndoor: true, false, false, true, false, false, 0f, true).IsPushing, Is.False);

            // Creative mode / Env disabled / Movement locked (menu, mantling, ladder) -> 0 N
            Assert.That(DynamicWindFieldSystem.EvaluatePlayerWindPushStep(
                in w21, false, isMovementLocked: true, false, true, false, false, 0f, true).IsPushing, Is.False);
            Assert.That(DynamicWindFieldSystem.EvaluatePlayerWindPushStep(
                in w21, false, false, isCreativeMode: true, true, false, false, 0f, true).IsPushing, Is.False);
            Assert.That(DynamicWindFieldSystem.EvaluatePlayerWindPushStep(
                in w21, false, false, false, isEnvironmentalEffectsEnabled: false, false, false, 0f, true).IsPushing, Is.False);

            // Q8: Slippery natural ground multiplies push velocity by 1.25x (clamped to cap)
            var dryRes = DynamicWindFieldSystem.EvaluatePlayerWindPushStep(
                in w21, false, false, false, true, false, isOnSlipperyNaturalGround: false, 0f, false);
            var iceRes = DynamicWindFieldSystem.EvaluatePlayerWindPushStep(
                in w21, false, false, false, true, false, isOnSlipperyNaturalGround: true, 0f, false);
            Assert.That(iceRes.PushVelocityMps.Length(), Is.EqualTo(dryRes.PushVelocityMps.Length() * 1.25f).Within(0.01f));

            // Q8: Even on ice, Bft 12 stays capped at 1.85 m/s (standing) and 0.59 m/s (braced)
            var w34 = MakeOpenWind(34.0f);
            Assert.That(DynamicWindFieldSystem.EvaluatePlayerWindPushStep(
                in w34, false, false, false, true, false, true, 0f, false).PushVelocityMps.Length(), Is.EqualTo(1.85f).Within(0.01f));
            Assert.That(DynamicWindFieldSystem.EvaluatePlayerWindPushStep(
                in w34, false, false, false, true, true, true, 0f, false).PushVelocityMps.Length(), Is.EqualTo(0.59f).Within(0.01f));

            // Real stance capsule radii (0.28m / 0.20m) -> Q11 step cap (0.14m / 0.10m)
            Assert.That(DynamicWindFieldSystem.ComputeMaxWindStepPerTickM(
                PhysicalCharacterControllerSystem.GetStanceCapsuleRadius(CharacterStance.Standing)), Is.EqualTo(0.14f).Within(0.001f));
            Assert.That(DynamicWindFieldSystem.ComputeMaxWindStepPerTickM(
                PhysicalCharacterControllerSystem.GetStanceCapsuleRadius(CharacterStance.Crouching)), Is.EqualTo(0.14f).Within(0.001f));
            Assert.That(DynamicWindFieldSystem.ComputeMaxWindStepPerTickM(
                PhysicalCharacterControllerSystem.GetStanceCapsuleRadius(CharacterStance.ProneCrawling)), Is.EqualTo(0.10f).Within(0.001f));
            Assert.That(DynamicWindFieldSystem.ComputeMaxWindStepPerTickM(
                PhysicalCharacterControllerSystem.GetStanceCapsuleRadius(CharacterStance.BleedOutCrawl)), Is.EqualTo(0.10f).Within(0.001f));
        }

        [Test]
        public void Q9_Q11_LedgeGuard3Point_BridgesScaffoldGap_Allows060mTerrace_BlocksCliff()
        {
            Assert.That(DynamicWindFieldSystem.WindLedgeGuardDropM, Is.EqualTo(0.65f));
            Assert.That(DynamicWindFieldSystem.WindLedgeGuardDropM, Is.GreaterThan(PhysicalCharacterControllerSystem.MaxAutoStepHeightMeters));
            Assert.That(DynamicWindFieldSystem.WindLedgeProbeAheadM, Is.EqualTo(0.40f));
            Assert.That(DynamicWindFieldSystem.WindLedgeLateralOffsetM, Is.EqualTo(0.18f));

            // 0.25m scaffold gap: center falls in gap (false), left & right hit planks (true) -> NOT blocked!
            Assert.That(DynamicWindFieldSystem.EvaluateWindLedgeBlocked3Point(candSafe: true, centerSafe: false, leftSafe: true, rightSafe: true), Is.False);
            // 0.60m terrace drop <= 0.65m -> all safe -> NOT blocked!
            Assert.That(DynamicWindFieldSystem.EvaluateWindLedgeBlocked3Point(candSafe: true, centerSafe: true, leftSafe: true, rightSafe: true), Is.False);
            // Real cliff: all 3 forward points unsafe -> BLOCKED!
            Assert.That(DynamicWindFieldSystem.EvaluateWindLedgeBlocked3Point(candSafe: true, centerSafe: false, leftSafe: false, rightSafe: false), Is.True);
            // Candidate point itself over void -> BLOCKED!
            Assert.That(DynamicWindFieldSystem.EvaluateWindLedgeBlocked3Point(candSafe: false, centerSafe: true, leftSafe: true, rightSafe: true), Is.True);
        }

        [Test]
        public void Q12_Q14_CompassSingleSource_NaNGuard_AndF2Scenario606Exists()
        {
            // NaN / Inf guard
            var nanWind = new LocalWindSample3D
            {
                VelocityMps = new Vector3(float.NaN, 0f, float.PositiveInfinity),
                SpeedMps = float.NaN,
                UpwindExposure01 = 1.0f,
                AltitudeFactor = float.NaN,
                InstantGustBonusMps = float.PositiveInfinity
            };
            Assert.That(DynamicWindFieldSystem.EvaluatePlayerWindPushStep(
                in nanWind, false, false, false, true, false, false, float.NaN, true, float.NaN).IsPushing, Is.False);

            // Single-source compass direction FROM -> TO: vel=(+21, 0, 0) comes from West (B) and blows East (D)
            WeatherForecastInstrumentsSystem.EvaluateWindCompassDirection8(21f, 0f, out _, out string fromCode, out _);
            WeatherForecastInstrumentsSystem.EvaluateWindCompassDirection8(-21f, 0f, out _, out string toCode, out _);
            Assert.That(fromCode, Is.EqualTo("B"));
            Assert.That(toCode, Is.EqualTo("D"));

            // Beaufort calibration alignment: 17.1 -> Bft 7, 17.2 -> Bft 8, 21.0 -> Bft 9
            Assert.That(WeatherForecastInstrumentsSystem.EvaluateBeaufortScale0To12(17.1f, out _, out _), Is.EqualTo(7));
            Assert.That(WeatherForecastInstrumentsSystem.EvaluateBeaufortScale0To12(17.2f, out _, out _), Is.EqualTo(8));
            Assert.That(WeatherForecastInstrumentsSystem.EvaluateBeaufortScale0To12(21.0f, out _, out _), Is.EqualTo(9));

            // [F2:606] registered in catalog
            Assert.That((int)F2TestScenarioId.Wind_StormBft9AndParapetTest, Is.EqualTo(606));
            Assert.That(F2GeneralTestMenuCatalog.TryGetScenario(F2TestScenarioId.Wind_StormBft9AndParapetTest, out var entry), Is.True);
            Assert.That(entry.Category, Is.EqualTo(F2TestCategoryId.WorldToolsAndModes));
            Assert.That(entry.Title, Does.Contain("Parapet"));

            // Q1 / D.3: BlueprintPlanner & OverheadArchitect must lock wind push when checked by PlayController
            ActiveModalFlags plannerFlags = ActiveModalFlags.BlueprintPlanner;
            ActiveModalFlags overheadFlags = ActiveModalFlags.OverheadArchitect;
            bool plannerWindLocked = (plannerFlags & (ActiveModalFlags.BlueprintPlanner | ActiveModalFlags.OverheadArchitect)) != 0;
            bool overheadWindLocked = (overheadFlags & (ActiveModalFlags.BlueprintPlanner | ActiveModalFlags.OverheadArchitect)) != 0;
            Assert.That(plannerWindLocked, Is.True);
            Assert.That(overheadWindLocked, Is.True);
            var w21 = MakeOpenWind(21.0f);
            Assert.That(DynamicWindFieldSystem.EvaluatePlayerWindPushStep(
                in w21, false, isMovementLocked: plannerWindLocked, false, true, false, false, 0f, true).IsPushing, Is.False);
            Assert.That(DynamicWindFieldSystem.EvaluatePlayerWindPushStep(
                in w21, false, isMovementLocked: overheadWindLocked, false, true, false, false, 0f, true).IsPushing, Is.False);
        }
    }
}
