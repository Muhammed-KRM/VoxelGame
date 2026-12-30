#nullable enable
using System;
using System.IO;
using System.Numerics;
using NUnit.Framework;
using Stratocraft.Character;
using Stratocraft.Core.Construction;
using Stratocraft.Core.Inventory;
using Stratocraft.Inventory.Data;
using Stratocraft.Inventory.Systems;
using Stratocraft.Physics.Materials;

namespace Stratocraft.StandaloneCoreTests
{
    /// <summary>
    /// BOLUM E (E.1..E.10) — 1800'ler Mekanik/Buharli Motor, Kazan, Disli, Ekskavator,
    /// Yuksek Kat Lojistik ve Buyulu Zaman Runleri (T-E1..T-E10).
    /// </summary>
    [TestFixture]
    public sealed class AlanESteamMachineryAndRunes5N1KTests
    {
        private static string ResolveRepoRoot()
        {
            string dir = AppContext.BaseDirectory;
            for (int i = 0; i < 8; i++)
            {
                if (Directory.Exists(Path.Combine(dir, "Assets", "_Stratocraft")))
                {
                    return dir;
                }
                DirectoryInfo? parent = Directory.GetParent(dir);
                if (parent == null) break;
                dir = parent.FullName;
            }
            Assert.Fail("Repo koku bulunamadi.");
            return string.Empty;
        }

        [Test]
        public void TE1_CoalBloomery1410C_PriorityBurn_AndIronTongsSteelTap()
        {
            var f = BloomeryThermodynamicsSystem.CreateBloomeryFurnace(
                1u, Vector3.Zero, 0f, hasTuyere: true, hasBellows: true, hasCrucible: true);
            Assert.That(BloomeryThermodynamicsSystem.TryChargeCoalUnit(ref f), Is.True);
            Assert.That(BloomeryThermodynamicsSystem.TryChargeCoalUnit(ref f), Is.True);
            Assert.That(BloomeryThermodynamicsSystem.TryChargeCoalUnit(ref f), Is.True);
            f.CharcoalUnits = 2;
            f.WoodFuelUnits = 2;
            f.BellowsAirflow01 = 1.0f;

            Assert.That(BloomeryThermodynamicsSystem.ComputeEffectiveMaxTempC(in f), Is.EqualTo(1410.0f).Within(0.01f));
            Assert.That(BloomeryThermodynamicsSystem.ComputeTargetFurnaceTempC(in f), Is.EqualTo(1410.0f).Within(0.01f));
            Assert.That(BloomeryFurnaceState.CoalBellowsSpanC, Is.EqualTo(615.0f).Within(0.01f));
            Assert.That(BloomeryFurnaceState.CoalBurnDurationSec, Is.EqualTo(43.2f).Within(0.01f));

            f.IsLit = true;
            f.BellowsAirflow01 = 0f;
            BloomeryThermodynamicsSystem.StepBloomery(ref f, 43.3f);
            Assert.That(f.CoalUnits, Is.EqualTo(2), "Tas komuru oncelikli yanmalidir.");
            Assert.That(f.CharcoalUnits, Is.EqualTo(2));
            Assert.That(f.WoodFuelUnits, Is.EqualTo(2));

            f.OreMaterialId = BloomeryFurnaceState.IronMatId;
            f.HasReadyIronBloom = true;
            f.TemperatureCelsius = 1360.0f;
            Assert.That(BloomeryThermodynamicsSystem.TryTapSteelIngot(ref f, playerHoldingIronTongs143: false), Is.False,
                "IronTongs (143) olmadan celik kulcesi cekilemez.");
            Assert.That(BloomeryThermodynamicsSystem.TryTapSteelIngot(ref f, playerHoldingIronTongs143: true), Is.True);
            Assert.That(f.CoalUnits, Is.EqualTo(0), "SteelIngot (150) 2 birim tas komuru tuketir.");
            Assert.That(f.HasReadyIronBloom, Is.False);
        }

        [Test]
        public void TE2_LathePlateHotPause_ColdShaftRivetCopper_AndTorqueFallback()
        {
            Assert.That(MechanicalTorqueNetworkSystem.GetDemandNm(MechanicalTorqueNetworkSystem.NodeKind.LatheBench), Is.EqualTo(40.0f));
            Assert.That(MechanicalTorqueNetworkSystem.GetMinOperatingNm(MechanicalTorqueNetworkSystem.NodeKind.LatheBench), Is.EqualTo(25.0f));
            Assert.That(Stage1SteamMachineryController.GetLatheOutputCount(LatheOutputProfile.RivetSet), Is.EqualTo(4));

            var plate = new LatheWorkpieceState
            {
                IsOccupied = true,
                Profile = LatheOutputProfile.Plate,
                TempCelsius = 710.0f,
                Progress01 = 0.40f,
                TorqueNm = 35.0f
            };
            bool active = Stage1SteamMachineryController.StepLatheWork(ref plate, 2.0f, out bool finished);
            Assert.That(active, Is.False, "700 C altina dusunce plaka duraklamali.");
            Assert.That(finished, Is.False);
            Assert.That(plate.TempCelsius, Is.EqualTo(688.0f).Within(0.01f), "11 C/sn sogumali.");
            Assert.That(plate.Progress01, Is.EqualTo(0.40f).Within(0.001f), "Progress01 silinmemeli.");

            var copper = new LatheWorkpieceState
            {
                IsOccupied = true,
                Profile = LatheOutputProfile.CopperWireSpool,
                TempCelsius = 20.0f,
                TorqueNm = 10.0f // < 25 Nm -> el modu 0.11/sn
            };
            Assert.That(Stage1SteamMachineryController.StepLatheWork(ref copper, 1.0f, out _), Is.True);
            Assert.That(copper.Progress01, Is.EqualTo(0.11f).Within(0.001f));

            Assert.That(Stage1SteamMachineryController.LatheStationRecipe.Length, Is.EqualTo(4));
            Assert.That(Stage1SteamMachineryController.LatheStationDismantleRefund.Length, Is.EqualTo(3));
        }

        [Test]
        public void TE3_AssemblyBenchMasks_WrongSlotReject_Rust900sClean_AndQualityFormula()
        {
            var ctrl = new Stage1SteamMachineryController();
            uint id = ctrl.PlaceAssemblyBench(Vector3.Zero, 45f, MechanicalSubAssemblyRecipe.GearWheel);
            MechanicalBenchRecord bench = ctrl.AssemblyBenches[0];
            Assert.That(bench.BenchId, Is.EqualTo(id));
            Assert.That(bench.RequiredSlotMask, Is.EqualTo(0x0F));
            Assert.That(Stage1SteamMachineryController.GetRequiredSlotMask(MechanicalSubAssemblyRecipe.SteamPiston), Is.EqualTo(0x0F));
            Assert.That(Stage1SteamMachineryController.GetRequiredSlotMask(MechanicalSubAssemblyRecipe.PressureSafetyValve), Is.EqualTo(0x07));

            // Yanlis parca reddi
            Assert.That(Stage1SteamMachineryController.TryPlaceBenchSlotItem(ref bench, 0, CanonicalInventoryItemIds.CoalChunk), Is.False);
            Assert.That(Stage1SteamMachineryController.TryPlaceBenchSlotItem(ref bench, 0, CanonicalInventoryItemIds.MachinedShaftAxle), Is.True);
            Assert.That(Stage1SteamMachineryController.TryPlaceBenchSlotItem(ref bench, 1, CanonicalInventoryItemIds.ForgedIronPlate), Is.True);
            Assert.That(Stage1SteamMachineryController.TryPlaceBenchSlotItem(ref bench, 2, CanonicalInventoryItemIds.ForgedIronPlate), Is.True);
            Assert.That(Stage1SteamMachineryController.TryPlaceBenchSlotItem(ref bench, 3, CanonicalInventoryItemIds.RivetFastenerSet), Is.True);
            Assert.That(bench.PlacedSlotMask, Is.EqualTo(0x0F));

            for (int i = 0; i < 4; i++)
            {
                Assert.That(Stage1SteamMachineryController.TryFastenBench(ref bench, holdingBoxSpanner115: true, out bool done), Is.True);
                Assert.That(done, Is.EqualTo(i == 3));
            }

            // 900 sn acik yagmur paslanmasi -> QualityPct 65, keski+kul ile temizlenir
            Stage1SteamMachineryController.StepBenchRainExposure(ref bench, 900.0f, exposedToRain: true);
            Assert.That(bench.Rust01, Is.EqualTo(1.0f).Within(0.001f));
            Assert.That(bench.QualityPct, Is.EqualTo(65));
            Assert.That(Stage1SteamMachineryController.TryCleanBenchRust(ref bench, hasMasonChisel83: false, hasWoodAsh144: true), Is.False);
            Assert.That(Stage1SteamMachineryController.TryCleanBenchRust(ref bench, hasMasonChisel83: true, hasWoodAsh144: true), Is.True);
            Assert.That(bench.Rust01, Is.EqualTo(0f));
            Assert.That(bench.QualityPct, Is.EqualTo(100));

            Assert.That(Stage1SteamMachineryController.ComputeQualityTorqueMultiplier(50), Is.EqualTo(0.875f).Within(0.001f));
            Assert.That(Stage1SteamMachineryController.ComputeQualityWearMultiplier(50), Is.EqualTo(1.60f).Within(0.001f));
            Assert.That(Stage1SteamMachineryController.ComputeQualityValveClogMultiplier(50), Is.EqualTo(2.50f).Within(0.001f));
        }

        [Test]
        public void TE4_BoilerDryFire_ExplosionVsLeak_Saltwater_Freeze_Scald_AndPatchKit()
        {
            // >= 4 bar kuru yanma -> patlama (7m, 85 HP, 11 m/s, %40 fire, 4..6 debris)
            SteamBoilerState bExp = Stage1SteamMachineryController.CreateBoiler(1u);
            bExp.IsLit = true;
            bExp.WaterLiters = 0f;
            bExp.PressureBar = 5.0f;
            bExp.HullIntegrity01 = 0.04f;
            BoilerStepEvent ev = Stage1SteamMachineryController.StepBoiler(ref bExp, 1.0f, 20f, 1f, 1f, out BoilerExplosionReport rep);
            Assert.That(ev, Is.EqualTo(BoilerStepEvent.Exploded));
            Assert.That(rep.RadiusM, Is.EqualTo(7.0f));
            Assert.That(rep.MaxDamageHp, Is.EqualTo(85.0f));
            Assert.That(rep.KnockbackSpeedMps, Is.EqualTo(11.0f));
            Assert.That(rep.FireChance01, Is.EqualTo(0.40f));
            Assert.That(rep.RolledDebrisCount, Is.InRange(4, 6));

            // < 4 bar kuru yanma -> patlamaz, kacak kilidi
            SteamBoilerState bLeak = Stage1SteamMachineryController.CreateBoiler(2u);
            bLeak.IsLit = true;
            bLeak.WaterLiters = 0f;
            bLeak.PressureBar = 2.0f;
            bLeak.HullIntegrity01 = 0.04f;
            Assert.That(Stage1SteamMachineryController.StepBoiler(ref bLeak, 1.0f, 20f, 1f, 1f, out _),
                Is.EqualTo(BoilerStepEvent.SteamLeakLockout));
            Assert.That(bLeak.IsExploded, Is.False);
            Assert.That(Stage1SteamMachineryController.TryRepairBoilerWithPatchKit(ref bLeak), Is.True);
            Assert.That(bLeak.HullIntegrity01, Is.EqualTo(0.35f).Within(0.001f));
            Assert.That(bLeak.IsLeakLockedOut, Is.False);

            // Tuzlu su SubId=3 + tatli su yikama
            SteamBoilerState bSalt = Stage1SteamMachineryController.CreateBoiler(3u);
            Stage1SteamMachineryController.AddWaterToBoiler(ref bSalt, 100.0f, waterSubId: 3);
            Assert.That(bSalt.SaltFouling01, Is.EqualTo(0.40f).Within(0.001f));
            Assert.That(Stage1SteamMachineryController.ComputeBoilerEfficiency(in bSalt), Is.EqualTo(0.80f).Within(0.001f));
            Stage1SteamMachineryController.FlushBoilerWithFreshWater(ref bSalt, 20.0f);
            Assert.That(bSalt.SaltFouling01, Is.EqualTo(0.15f).Within(0.001f));

            // Donma 120s (-0.18f hull)
            SteamBoilerState bFreeze = Stage1SteamMachineryController.CreateBoiler(4u);
            bFreeze.WaterLiters = 50.0f;
            Assert.That(Stage1SteamMachineryController.StepBoiler(ref bFreeze, 120.0f, -5.0f, 1f, 1f, out _),
                Is.EqualTo(BoilerStepEvent.Froze));
            Assert.That(bFreeze.IsFrozen, Is.True);
            Assert.That(bFreeze.HullIntegrity01, Is.EqualTo(0.82f).Within(0.001f));

            // Haslanma 2.5m +-30 deg 14 HP/s
            Assert.That(Stage1SteamMachineryController.ComputeScaldDamage(Vector3.Zero, Vector3.UnitZ, new Vector3(0f, 0f, 2.0f), true, 1.0f),
                Is.EqualTo(14.0f).Within(0.001f));
            Assert.That(Stage1SteamMachineryController.ComputeScaldDamage(Vector3.Zero, Vector3.UnitZ, new Vector3(0f, 0f, 3.0f), true, 1.0f),
                Is.EqualTo(0f));
        }

        [Test]
        public void TE5_SteamEngine533_6Nm_TorqueShare_Relay24m_AndGearShiftWear()
        {
            var net = new MechanicalTorqueNetworkSystem();
            var ctrl = new Stage1SteamMachineryController();
            Assert.That(MechanicalTorqueNetworkSystem.SteamEnginePeakTorqueNm, Is.EqualTo(533.6f).Within(0.01f));
            Assert.That(Stage1SteamMachineryController.CanConnectRelayWire(Vector3.Zero, new Vector3(24.0f, 0f, 0f)), Is.True);
            Assert.That(Stage1SteamMachineryController.CanConnectRelayWire(Vector3.Zero, new Vector3(24.1f, 0f, 0f)), Is.False);

            ctrl.PlaceSteamEngine(Vector3.Zero, 0f, net, creativeInstantStart: true);
            int engNode = ctrl.SteamEngines[0].TorqueNodeId;
            int crusher = net.AddNode(MechanicalTorqueNetworkSystem.NodeKind.StoneCrusher, 2f, 0f, 0f);
            int lathe = net.AddNode(MechanicalTorqueNetworkSystem.NodeKind.LatheBench, 3f, 0f, 0f);
            Assert.That(net.TryLink(engNode, crusher), Is.EqualTo(MechanicalTorqueNetworkSystem.LinkResult.Linked));
            Assert.That(net.TryLink(engNode, lathe), Is.EqualTo(MechanicalTorqueNetworkSystem.LinkResult.Linked));
            net.SetSteamEngineTorqueNm(engNode, MechanicalTorqueNetworkSystem.SteamEnginePeakTorqueNm);
            net.Step();
            Assert.That(net.GetSourceTorqueNm(engNode), Is.EqualTo(533.6f).Within(0.05f));
            Assert.That(net.IsNodeRunning(crusher), Is.True);
            Assert.That(net.IsNodeRunning(lathe), Is.True);

            SteamEngineRecord eng = ctrl.SteamEngines[0];
            eng.FlywheelRpm = 90.0f;
            Assert.That(Stage1SteamMachineryController.TryShiftSteamEngineGear(ref eng, highTorqueGear: false), Is.True);
            Assert.That(eng.Wear01, Is.EqualTo(0.02f).Within(0.0001f));
            eng.FlywheelRpm = 0.0f;
            Assert.That(Stage1SteamMachineryController.TryShiftSteamEngineGear(ref eng, highTorqueGear: true), Is.False);
            Assert.That(eng.Wear01, Is.EqualTo(0.02f).Within(0.0001f));

            string rigPath = Path.Combine(ResolveRepoRoot(), "Assets", "_Stratocraft", "Character", "Stage1TimberSiteRigController.cs");
            string rigSrc = File.ReadAllText(rigPath);
            Assert.That(rigSrc, Does.Contain("NodeKind.LatheBench:"));
            Assert.That(rigSrc, Does.Contain("LatheAndAnvilStation"));
            Assert.That(rigSrc, Does.Contain("NodeKind.SteamEngine:"));
            Assert.That(rigSrc, Does.Contain("SteamEngineBlock"));
        }

        [Test]
        public void TE6_TE7_TE8_ExcavatorMax8_Slope18_Preheat_RatchetBrake_SwellAndDismantle()
        {
            var ctrl = new Stage1SteamMachineryController();
            uint firstId = 0;
            for (int i = 0; i < 8; i++)
            {
                Assert.That(ctrl.TryPlaceExcavatorBay(new Vector3(i * 6f, 0f, 0f), 0f, out uint id, out _), Is.True);
                if (i == 0) firstId = id;
            }
            Assert.That(ctrl.TryPlaceExcavatorBay(new Vector3(99f, 0f, 0f), 0f, out _, out string capMsg), Is.False);
            Assert.That(capMsg, Does.Contain("8/8"));

            Assert.That(ctrl.TryAdvanceExcavatorAssembly(firstId, CanonicalInventoryItemIds.TrackedChassisKit), Is.True);
            Assert.That(ctrl.TryAdvanceExcavatorAssembly(firstId, CanonicalInventoryItemIds.SteamEngineBlock), Is.True);
            Assert.That(ctrl.TryAdvanceExcavatorAssembly(firstId, CanonicalInventoryItemIds.ExcavatorBoomAndBucket, creativeInstantStart: true), Is.True);

            SteamExcavatorRecord ex = ctrl.Excavators[0];
            Assert.That(ex.Boiler.PressureBar, Is.EqualTo(6.2f).Within(0.01f));
            Assert.That(Stage1SteamMachineryController.CanExcavatorClimbSlope(18.0f), Is.True);
            Assert.That(Stage1SteamMachineryController.CanExcavatorClimbSlope(18.1f), Is.False);
            Assert.That(Stage1SteamMachineryController.ExcavatorLoadedMassKg, Is.EqualTo(2500.0f));
            Assert.That(Stage1SteamMachineryController.GetPreheatDurationSec(BoilerFuelKind.Coal), Is.EqualTo(45.0f));
            Assert.That(Stage1SteamMachineryController.GetPreheatDurationSec(BoilerFuelKind.Charcoal), Is.EqualTo(62.0f));
            Assert.That(Stage1SteamMachineryController.GetPreheatDurationSec(BoilerFuelKind.Wood), Is.EqualTo(88.0f));

            // 1:1.25 kazma & SpoilPile(64) -> ExcavationSpoilTotalM3 koprusu
            Assert.That(ctrl.TryExcavateOneVoxel(ref ex, 4.5f, out float looseM3), Is.True);
            Assert.That(looseM3, Is.EqualTo(1.25f).Within(0.001f));
            int smallPile = 64;
            float overflow = ctrl.DumpBucketToSpoil(ref ex, ref smallPile, out int addedSmall);
            Assert.That(addedSmall, Is.EqualTo(0));
            Assert.That(overflow, Is.EqualTo(1.25f).Within(0.001f));
            Assert.That(ctrl.ExcavationSpoilTotalM3, Is.EqualTo(1.25f).Within(0.001f));

            // Dolu/sicak ekskavator sokulemez
            Assert.That(ctrl.TryDismantleExcavatorStep(firstId, out _, out _), Is.False);

            // Yokus circir freni
            ex.SlopeDeg = 10.0f;
            ex.Boiler.PressureBar = 0.5f;
            Assert.That(Stage1SteamMachineryController.ApplyUphillRatchetBrake(ref ex), Is.True);
            Assert.That(ex.RatchetBrakeLocked, Is.True);
            Assert.That(ex.ForwardSpeedMps, Is.EqualTo(0f));

            // Bosaltma sonrasi ters kit iadesi 161 -> 159 -> 160
            var cleanEx = ctrl.Excavators[0];
            cleanEx.BucketFilledM3 = 0f;
            cleanEx.Boiler.IsLit = false;
            cleanEx.Boiler.PressureBar = 0f;
            cleanEx.Boiler.WaterLiters = 0f;
            var rec = ctrl.ExportV7Record();
            rec.Excavators[0] = cleanEx;
            ctrl.ImportV7Record(in rec);
            Assert.That(ctrl.TryDismantleExcavatorStep(firstId, out int r1, out _), Is.True);
            Assert.That(r1, Is.EqualTo(CanonicalInventoryItemIds.ExcavatorBoomAndBucket));
            Assert.That(ctrl.TryDismantleExcavatorStep(firstId, out int r2, out _), Is.True);
            Assert.That(r2, Is.EqualTo(CanonicalInventoryItemIds.SteamEngineBlock));
            Assert.That(ctrl.TryDismantleExcavatorStep(firstId, out int r3, out _), Is.True);
            Assert.That(r3, Is.EqualTo(CanonicalInventoryItemIds.TrackedChassisKit));
        }

        [Test]
        public void TE9_HighRiseParity_Drill15m2x_RunesNonStackingCap_AndBrickMacroTimes()
        {
            Assert.That(Stage1SteamMachineryController.TowerCraneCapacityKg, Is.EqualTo(Stage1HighRiseLogisticsController.TowerCraneMaxLoadKg));
            Assert.That(Stage1SteamMachineryController.ConcretePumpFlowRateLpm, Is.EqualTo(Stage1HighRiseLogisticsController.ConcretePumpFlowRateLpm));
            Assert.That(Stage1SteamMachineryController.RopeHoistSpeedMps, Is.EqualTo(Stage1HighRiseLogisticsController.SiteHoistSpeedMps));
            Assert.That(BrickAndCeramicProcessCore.SunnyDryDurationSeconds, Is.EqualTo(900.0f));
            Assert.That(BrickAndCeramicProcessCore.ClampKilnFiringDurationSec, Is.EqualTo(1080.0f));
            Assert.That(BrickAndCeramicProcessCore.KilnCooldownDecayRatePerSec, Is.EqualTo(0.0046f).Within(0.0001f));

            var drill = new SteamRockDrillState { HoseLengthM = 15.0f };
            Assert.That(Stage1SteamMachineryController.StepSteamRockDrill(ref drill, true, 1.0f, out float speedMul), Is.True);
            Assert.That(speedMul, Is.EqualTo(2.0f).Within(0.01f));
            Assert.That(Stage1SteamMachineryController.StepSteamRockDrill(ref drill, true, 25.0f, out _), Is.False);
            Assert.That(drill.IsOverheated, Is.True);

            var ctrl = new Stage1SteamMachineryController();
            ctrl.PlaceTimeRuneStone(TimeRuneKind.Drying6x, Vector3.Zero, 1);
            ctrl.PlaceTimeRuneStone(TimeRuneKind.Drying6x, Vector3.Zero, 3);
            Assert.That(ctrl.TimeRunes[1].RemainingChargeSec, Is.EqualTo(1800.0f));
            Assert.That(ctrl.ComputePhaseTimeMultiplierAtPoint(TimeRuneKind.Drying6x, new Vector3(2f, 0f, 0f), 2.5f),
                Is.EqualTo(6.0f).Within(0.001f), "Drying 6x + Brazier 2.5x = Max(6, 2.5) = 6.0x (carpilmaz!).");
            Assert.That(ctrl.ComputePhaseTimeMultiplierAtPoint(TimeRuneKind.FlameTime4x, Vector3.Zero, 1.0f), Is.EqualTo(1.0f));
        }

        [Test]
        public void TE10_WearCurve_SaveV7RoundTrip_OldVersionReset_F2_607_AndCatalog173Parity()
        {
            Assert.That(Stage1SteamMachineryController.ComputeWearEfficiency(1.0f), Is.EqualTo(0.70f).Within(0.001f));
            Assert.That(Stage1SteamMachineryController.ComputeRopeSnapProbabilityPerMinute(0.80f), Is.EqualTo(0.0625f).Within(0.001f));
            Assert.That(Stage1SteamMachineryController.ComputeRopeSnapProbabilityPerMinute(1.00f), Is.EqualTo(0.25f).Within(0.001f));

            var ctrl = new Stage1SteamMachineryController();
            ctrl.PlaceLatheStation(new Vector3(1, 2, 3), 90f);
            ctrl.PlaceAssemblyBench(new Vector3(4, 0, 5), 180f, MechanicalSubAssemblyRecipe.SteamPiston);
            ctrl.PlaceSteamEngine(new Vector3(6, 0, 7), 0f, null, creativeInstantStart: true);
            ctrl.PlaceTimeRuneStone(TimeRuneKind.Cooling4x, new Vector3(2, 0, 2), 2);
            ctrl.ExcavationSpoilTotalM3 = 8963.75f;

            byte[] bytes = Stage1SteamMachineryController.SerializeMachineryV7Payload(ctrl.ExportV7Record());
            Assert.That(Stage1SteamMachineryController.TryDeserializeMachineryV7Payload(bytes, out MachineryV7Record loaded, out string warn), Is.True);
            Assert.That(warn, Is.Empty);
            Assert.That(loaded.ExcavationSpoilTotalM3, Is.EqualTo(8963.75f).Within(0.01f));
            Assert.That(loaded.TimeRunes.Length, Is.EqualTo(1));
            Assert.That(loaded.SteamEngines.Length, Is.EqualTo(1));

            // v6 eski kayit reddi -> temiz sifirlama + Turkce uyari
            byte[] oldBytes = (byte[])bytes.Clone();
            oldBytes[0] = 6;
            Assert.That(Stage1SteamMachineryController.TryDeserializeMachineryV7Payload(oldBytes, out _, out string oldWarn), Is.False);
            Assert.That(oldWarn, Does.Contain("v6"));
            Assert.That(oldWarn, Does.Contain("RV7S"));

            // [F2:607] tek kesin kategori
            Assert.That(F2GeneralTestMenuCatalog.TryGetScenario(F2TestScenarioId.Machinery_SteamExcavatorAndRunesShowcase, out F2TestScenarioEntry entry), Is.True);
            Assert.That((int)entry.Id, Is.EqualTo(607));
            Assert.That(entry.Category, Is.EqualTo(F2TestCategoryId.SiteStationsAndLogisticsR1R6));

            // ItemVisualCatalogRegistry & InventoryWeight 148..173 paritesi
            Assert.That(ItemVisualCatalogRegistry.MaxItemKindId, Is.EqualTo(173));
            Assert.That(InventoryWeightAndEncumbranceSystem.MaxItemKindId, Is.EqualTo(173));
            for (int id = 148; id <= 173; id++)
            {
                Assert.That(ItemVisualCatalogRegistry.TryGetEntry(id, out ItemVisualCatalogEntry cat), Is.True, $"ID {id} katalogda eksik.");
                Assert.That(cat.GlbSubfolder, Is.EqualTo("Machinery_E"));
                Assert.That(cat.GlbFileName, Does.EndWith("_world.glb"));
                Assert.That(InventoryWeightAndEncumbranceSystem.TryGetCarrySpec(id, out _), Is.True, $"ID {id} tasima tablosunda eksik.");
            }
        }
    }
}
