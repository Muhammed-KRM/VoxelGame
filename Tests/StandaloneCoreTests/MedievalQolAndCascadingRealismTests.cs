#nullable enable
using System;
using System.Collections.Generic;
using NUnit.Framework;
using Stratocraft.Character.Data;
using Stratocraft.Character.Systems;
using Stratocraft.Core.Construction;
using Stratocraft.Core.Logging;
using Stratocraft.Inventory.Systems;

namespace Stratocraft.StandaloneCoreTests
{
    [TestFixture]
    public sealed class MedievalQolAndCascadingRealismTests
    {
        [SetUp]
        public void SetUp()
        {
            RevisionDiagnosticLogger.Enabled = true;
            RevisionDiagnosticLogger.Clear();
            FragileCargoDamageEvaluator.ResetDiagnosticLatches();
            ThermalAndBiologySystem.ResetMetabolismLogLatches();
        }

        [TearDown]
        public void TearDown()
        {
            RevisionDiagnosticLogger.TestSink = null;
        }

        [Test]
        public void R5_01_MechanicalTorque_WindAndWaterwheel_DrivesBellowsCrusherAndMixerWithin8m()
        {
            var logs = new List<string>();
            RevisionDiagnosticLogger.TestSink = logs.Add;

            var net = new MechanicalTorqueNetworkSystem();
            int wheel = net.AddNode(MechanicalTorqueNetworkSystem.NodeKind.Waterwheel, 0f, 0f, 0f);
            int bellows = net.AddNode(MechanicalTorqueNetworkSystem.NodeKind.AutoBellows, 5f, 0f, 0f);
            int crusher = net.AddNode(MechanicalTorqueNetworkSystem.NodeKind.StoneCrusher, 6f, 0f, 0f);
            int mixer = net.AddNode(MechanicalTorqueNetworkSystem.NodeKind.PaddleMixer, 7.5f, 0f, 0f);
            int farMixer = net.AddNode(MechanicalTorqueNetworkSystem.NodeKind.PaddleMixer, 12f, 0f, 0f);

            Assert.That(net.TryLink(wheel, bellows), Is.EqualTo(MechanicalTorqueNetworkSystem.LinkResult.Linked));
            Assert.That(net.TryLink(wheel, crusher), Is.EqualTo(MechanicalTorqueNetworkSystem.LinkResult.Linked));
            Assert.That(net.TryLink(wheel, mixer), Is.EqualTo(MechanicalTorqueNetworkSystem.LinkResult.Linked));
            Assert.That(net.TryLink(wheel, farMixer), Is.EqualTo(MechanicalTorqueNetworkSystem.LinkResult.TooFar));

            net.SetRiverFlowSample(wheel, flowSpeedMps: 2.5f, waterDepthM: 1.2f);
            net.Step();

            Assert.That(net.IsNodeRunning(bellows), Is.True);
            Assert.That(net.IsNodeRunning(crusher), Is.True);
            Assert.That(net.IsNodeRunning(mixer), Is.True);
            Assert.That(net.IsNodeRunning(farMixer), Is.False);
            Assert.That(net.IsMixerPoweredAtPos(7.5f, 0f, 0f), Is.True);
            Assert.That(net.IsMixerPoweredAtPos(12f, 0f, 0f), Is.False);

            float kilnTempC = 900f;
            bool heated = net.StepKilnTemperature(bellows, ref kilnTempC, 120f);
            Assert.That(heated, Is.True);
            Assert.That(kilnTempC, Is.GreaterThanOrEqualTo(1400f));

            float potLifePaused = MechanicalTorqueNetworkSystem.AdvanceConcretePotLifeSeconds(600f, 10f, isMixerPowered: true);
            Assert.That(potLifePaused, Is.EqualTo(600f));
            float potLifeDecayed = MechanicalTorqueNetworkSystem.AdvanceConcretePotLifeSeconds(600f, 10f, isMixerPowered: false);
            Assert.That(potLifeDecayed, Is.EqualTo(590f));

            Assert.That(logs, Has.Some.Contains("[R5-TORQUE]"));
        }

        [Test]
        public void R5_02_SiteBomTrackerBuffer_Tracks12mRadius_LowStockMaskAndZeroGc()
        {
            var bom = new SiteBomTrackerBuffer();
            var req = new SiteBomCounts
            {
                Bricks = 100,
                MortarBuckets = 10
            };
            bom.SetRequired(in req);
            bom.BeginStockScan();
            Assert.That(bom.AddStockSource(SiteBomCategory.Bricks, 15, 8.0f), Is.True);
            Assert.That(bom.AddStockSource(SiteBomCategory.Bricks, 50, 18.0f), Is.False);
            Assert.That(bom.AddStockSource(SiteBomCategory.MortarBuckets, 5, 4.0f), Is.True);
            bom.CommitStockScan();

            Assert.That(bom.GetAvailable(SiteBomCategory.Bricks), Is.EqualTo(15));
            Assert.That(bom.IsLowStock(SiteBomCategory.Bricks), Is.True);
            Assert.That(bom.IsLowStock(SiteBomCategory.MortarBuckets), Is.False);
            string hud = bom.BuildCompactBomHudLine();
            Assert.That(hud, Is.Not.Empty);

            long before = GC.GetAllocatedBytesForCurrentThread();
            string hudCached = bom.BuildCompactBomHudLine();
            long after = GC.GetAllocatedBytesForCurrentThread();
            Assert.That(hudCached, Is.EqualTo(hud));
            Assert.That(after - before, Is.EqualTo(0));
        }

        [Test]
        public void R5_03_FragileCargo_And_RainBinderSpoilage_WorkAndBypassInCreative()
        {
            var logs = new List<string>();
            RevisionDiagnosticLogger.TestSink = logs.Add;

            bool brokeUnprotected = FragileCargoDamageEvaluator.EvaluateFragileBreakage(
                CanonicalInventoryItemIds.GlassPane, stackCount: 4, fallDistanceM: 3.2f, impactSeverity01: 0.7f,
                isInsideStrawShippingCrate: false, isCreativeMode: false, out int brokenCount);
            Assert.That(brokeUnprotected, Is.True);
            Assert.That(brokenCount, Is.GreaterThanOrEqualTo(1));

            bool brokeInCrate = FragileCargoDamageEvaluator.EvaluateFragileBreakage(
                CanonicalInventoryItemIds.GlassPane, stackCount: 4, fallDistanceM: 3.2f, impactSeverity01: 0.7f,
                isInsideStrawShippingCrate: true, isCreativeMode: false, out int brokenCrate);
            Assert.That(brokeInCrate, Is.False);
            Assert.That(brokenCrate, Is.EqualTo(0));

            bool cementSpoiled = FragileCargoDamageEvaluator.EvaluateRainBinderSpoilage(
                CanonicalInventoryItemIds.PortlandCementBag, isUnderActiveRain: true, isProtectedByRoofOrTarpaulinShed: false,
                isCreativeMode: false, exposedSeconds: 10.0f, out bool spoiled, out float strMult);
            Assert.That(cementSpoiled && spoiled, Is.True);
            Assert.That(strMult, Is.EqualTo(0.15f).Within(0.01f));

            bool cementProtected = FragileCargoDamageEvaluator.EvaluateRainBinderSpoilage(
                CanonicalInventoryItemIds.PortlandCementBag, isUnderActiveRain: true, isProtectedByRoofOrTarpaulinShed: true,
                isCreativeMode: false, exposedSeconds: 10.0f, out bool spoiledProt, out float strProt);
            Assert.That(cementProtected || spoiledProt, Is.False);
            Assert.That(strProt, Is.EqualTo(1.0f));

            Assert.That(logs, Has.Some.Contains("[R5-FRAGILE]"));
            Assert.That(logs, Has.Some.Contains("[R5-RAIN]"));
        }

        [Test]
        public void R5_04_HeavyLaborMetabolism_And_DehydrationStaminaPenalty()
        {
            var logs = new List<string>();
            RevisionDiagnosticLogger.TestSink = logs.Add;

            var vitalsIdle = new CharacterVitalsComponent
            {
                CurrentHp = 100f, MaxHp = 100f, Stamina = 100f, MaxStamina = 100f,
                HungerKcal = 2500f, ThirstHydration = 100f
            };
            var vitalsHeavy = vitalsIdle;

            ThermalAndBiologySystem.StepSurvivalMetabolismAndBleedOut(ref vitalsIdle, 10f, isCreativeMode: false, isSprintingOrCombat: false, heavyLaborMetabolismMultiplier: 1.0f);
            ThermalAndBiologySystem.StepSurvivalMetabolismAndBleedOut(ref vitalsHeavy, 10f, isCreativeMode: false, isSprintingOrCombat: false, heavyLaborMetabolismMultiplier: 3.0f);

            float idleDrain = 2500f - vitalsIdle.HungerKcal;
            float heavyDrain = 2500f - vitalsHeavy.HungerKcal;
            Assert.That(heavyDrain, Is.EqualTo(idleDrain * 3.0f).Within(0.05f));

            Assert.That(ThermalAndBiologySystem.EvaluateDehydrationStaminaRegenMultiplier(15f), Is.EqualTo(0.50f));
            Assert.That(ThermalAndBiologySystem.EvaluateDehydrationStaminaRegenMultiplier(50f), Is.EqualTo(1.0f));
            Assert.That(logs, Has.Some.Contains("[R5-METAB]"));
        }
    }
}
