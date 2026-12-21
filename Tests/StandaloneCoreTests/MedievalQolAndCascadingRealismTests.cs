#nullable enable
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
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
            RevisionDiagnosticLogger.TestSink = null;
            FragileCargoDamageEvaluator.ResetDiagnosticLatches();
            ThermalAndBiologySystem.ResetMetabolismLogLatches();
            ThermalAndBiologySystem.GlobalPlayerBleedRateHpPerSec = 0f;
        }

        [TearDown]
        public void TearDown()
        {
            RevisionDiagnosticLogger.TestSink = null;
            ThermalAndBiologySystem.GlobalPlayerBleedRateHpPerSec = 0f;
        }

        [Test]
        public void R5_01_MechanicalTorque_Waterwheel_DrivesStationsWithin8m_EnforcesLinkBounds_AndRampsKiln()
        {
            var logs = new List<string>();
            RevisionDiagnosticLogger.TestSink = logs.Add;

            Assert.That(MechanicalTorqueNetworkSystem.ComputeWaterwheelTorqueNm(0.02f, 1.0f), Is.EqualTo(0f));
            Assert.That(MechanicalTorqueNetworkSystem.ComputeWaterwheelTorqueNm(2.0f, 0.02f), Is.EqualTo(0f));
            Assert.That(
                MechanicalTorqueNetworkSystem.ComputeWaterwheelTorqueNm(2.0f, 0.5f),
                Is.EqualTo(MechanicalTorqueNetworkSystem.WaterwheelRatedTorqueNm).Within(0.01f));

            var net = new MechanicalTorqueNetworkSystem();
            int wheel = net.AddNode(MechanicalTorqueNetworkSystem.NodeKind.Waterwheel, 0f, 0f, 0f);
            int bellows = net.AddNode(MechanicalTorqueNetworkSystem.NodeKind.AutoBellows, 5f, 0f, 0f);
            int crusher = net.AddNode(MechanicalTorqueNetworkSystem.NodeKind.StoneCrusher, 6f, 0f, 0f);
            int boundaryMixer = net.AddNode(MechanicalTorqueNetworkSystem.NodeKind.PaddleMixer, 8.0f, 0f, 0f);
            int overLimitMixer = net.AddNode(MechanicalTorqueNetworkSystem.NodeKind.PaddleMixer, 8.05f, 0f, 0f);

            Assert.That(net.TryLink(wheel, wheel), Is.EqualTo(MechanicalTorqueNetworkSystem.LinkResult.SameNode));
            Assert.That(net.TryLink(wheel, 99), Is.EqualTo(MechanicalTorqueNetworkSystem.LinkResult.InvalidNode));
            Assert.That(net.TryLink(wheel, bellows), Is.EqualTo(MechanicalTorqueNetworkSystem.LinkResult.Linked));
            Assert.That(net.TryLink(wheel, bellows), Is.EqualTo(MechanicalTorqueNetworkSystem.LinkResult.Duplicate));
            Assert.That(net.TryLink(wheel, crusher), Is.EqualTo(MechanicalTorqueNetworkSystem.LinkResult.Linked));
            Assert.That(net.TryLink(wheel, boundaryMixer), Is.EqualTo(MechanicalTorqueNetworkSystem.LinkResult.Linked));
            Assert.That(net.TryLink(wheel, overLimitMixer), Is.EqualTo(MechanicalTorqueNetworkSystem.LinkResult.TooFar));

            net.SetRiverFlowSample(wheel, flowSpeedMps: 2.5f, waterDepthM: 1.2f);
            net.Step();

            Assert.That(net.IsNodeRunning(bellows), Is.True);
            Assert.That(net.IsNodeRunning(crusher), Is.True);
            Assert.That(net.IsNodeRunning(boundaryMixer), Is.True);
            Assert.That(net.IsNodeRunning(overLimitMixer), Is.False);
            Assert.That(net.IsMixerPoweredAtPos(8.0f, 0f, 0f), Is.True);
            Assert.That(net.IsMixerPoweredAtPos(12.0f, 0f, 0f), Is.False);

            float kilnTempC = 900f;
            bool heated = net.StepKilnTemperature(bellows, ref kilnTempC, 30f);
            Assert.That(heated, Is.True);
            Assert.That(kilnTempC, Is.GreaterThanOrEqualTo(1400f));
            Assert.That(kilnTempC, Is.EqualTo(MechanicalTorqueNetworkSystem.KilnMaintainedTempCelsius).Within(0.01f));

            Assert.That(logs, Has.Some.Contains("[R5-TORQUE]"));
        }

        [Test]
        public void R5_02_MechanicalTorque_Windmill_MultiHopChain_DisconnectionStop_CrusherAndPotLife()
        {
            var logs = new List<string>();
            RevisionDiagnosticLogger.TestSink = logs.Add;

            Assert.That(MechanicalTorqueNetworkSystem.ComputeWindmillTorqueNm(1.5f), Is.EqualTo(0f));
            Assert.That(MechanicalTorqueNetworkSystem.ComputeWindmillTorqueNm(28.5f), Is.EqualTo(0f));
            Assert.That(
                MechanicalTorqueNetworkSystem.ComputeWindmillTorqueNm(10.0f),
                Is.EqualTo(MechanicalTorqueNetworkSystem.WindmillRatedTorqueNm).Within(0.01f));

            var net = new MechanicalTorqueNetworkSystem();
            int windmill = net.AddNode(MechanicalTorqueNetworkSystem.NodeKind.Windmill, 0f, 0f, 0f);
            int bellows = net.AddNode(MechanicalTorqueNetworkSystem.NodeKind.AutoBellows, 7.5f, 0f, 0f);
            int crusher = net.AddNode(MechanicalTorqueNetworkSystem.NodeKind.StoneCrusher, 15.0f, 0f, 0f);
            int mixer = net.AddNode(MechanicalTorqueNetworkSystem.NodeKind.PaddleMixer, 22.0f, 0f, 0f);

            // Direct 22 m link exceeds 8.0 m shaft limit, but 3-hop chain (7.5 m + 7.5 m + 7.0 m) connects all nodes.
            Assert.That(net.TryLink(windmill, mixer), Is.EqualTo(MechanicalTorqueNetworkSystem.LinkResult.TooFar));
            Assert.That(net.TryLink(windmill, bellows), Is.EqualTo(MechanicalTorqueNetworkSystem.LinkResult.Linked));
            Assert.That(net.TryLink(bellows, crusher), Is.EqualTo(MechanicalTorqueNetworkSystem.LinkResult.Linked));
            Assert.That(net.TryLink(crusher, mixer), Is.EqualTo(MechanicalTorqueNetworkSystem.LinkResult.Linked));

            net.SetWindSample(windmill, localWindSpeedMps: 10.0f);
            net.Step();

            Assert.That(net.IsNodeRunning(bellows), Is.True);
            Assert.That(net.IsNodeRunning(crusher), Is.True);
            Assert.That(net.IsNodeRunning(mixer), Is.True);
            Assert.That(net.IsMixerPoweredAtPos(22.0f, 0f, 0f), Is.True);

            // Powered crusher processes clinker nodules -> Portland cement bags and limestone -> crushed gravel.
            bool crushedClinker = net.StepCrusher(
                crusher,
                deltaSeconds: 8.0f,
                inputItemKindId: MechanicalTorqueNetworkSystem.ItemIdCementClinkerNodule,
                inputAvailableCount: 5,
                out int consumedClinker,
                out int clinkerOutputId,
                out int producedCement);
            Assert.That(crushedClinker, Is.True);
            Assert.That(consumedClinker, Is.EqualTo(2));
            Assert.That(clinkerOutputId, Is.EqualTo(MechanicalTorqueNetworkSystem.ItemIdPortlandCementBag));
            Assert.That(producedCement, Is.EqualTo(2));

            bool crushedLimestone = net.StepCrusher(
                crusher,
                deltaSeconds: 4.0f,
                inputItemKindId: MechanicalTorqueNetworkSystem.ItemIdLimestoneChunk,
                inputAvailableCount: 3,
                out int consumedLime,
                out int limeOutputId,
                out int producedGravel);
            Assert.That(crushedLimestone, Is.True);
            Assert.That(consumedLime, Is.EqualTo(1));
            Assert.That(limeOutputId, Is.EqualTo(MechanicalTorqueNetworkSystem.ItemIdCrushedGravelAggregate));
            Assert.That(producedGravel, Is.EqualTo(1));

            // Pot-life pauses while ContinuousPaddleMixer is powered.
            float potLifeWhilePowered = MechanicalTorqueNetworkSystem.AdvanceConcretePotLifeSeconds(
                720f, 25f, isMixerPowered: net.IsMixerPoweredAtPos(22.0f, 0f, 0f));
            Assert.That(potLifeWhilePowered, Is.EqualTo(720f));

            // Multi-hop disconnection: sever middle shaft (bellows <-> crusher); downstream crusher & mixer must stop.
            Assert.That(net.Unlink(bellows, crusher), Is.True);
            net.Step();

            Assert.That(net.IsNodeRunning(bellows), Is.True);
            Assert.That(net.IsNodeRunning(crusher), Is.False);
            Assert.That(net.IsNodeRunning(mixer), Is.False);
            Assert.That(net.IsMixerPoweredAtPos(22.0f, 0f, 0f), Is.False);

            // Unpowered mixer lets pot-life decay normally; unpowered crusher produces 0 output.
            float potLifeAfterDisconnect = MechanicalTorqueNetworkSystem.AdvanceConcretePotLifeSeconds(
                potLifeWhilePowered, 25f, isMixerPowered: net.IsMixerPoweredAtPos(22.0f, 0f, 0f));
            Assert.That(potLifeAfterDisconnect, Is.EqualTo(695f));

            bool crushedWhileStopped = net.StepCrusher(
                crusher,
                deltaSeconds: 10.0f,
                inputItemKindId: MechanicalTorqueNetworkSystem.ItemIdCementClinkerNodule,
                inputAvailableCount: 5,
                out int consumedStopped,
                out _,
                out int producedStopped);
            Assert.That(crushedWhileStopped, Is.False);
            Assert.That(consumedStopped, Is.EqualTo(0));
            Assert.That(producedStopped, Is.EqualTo(0));

            // Direct disconnection: sever remaining shaft (windmill <-> bellows); kiln heating stops.
            Assert.That(net.Unlink(windmill, bellows), Is.True);
            net.Step();
            Assert.That(net.IsNodeRunning(bellows), Is.False);

            float unpoweredKilnC = 900f;
            Assert.That(net.StepKilnTemperature(bellows, ref unpoweredKilnC, 30f), Is.False);
            Assert.That(unpoweredKilnC, Is.EqualTo(900f));
            Assert.That(logs, Has.Some.Contains("Stall"));
        }

        [Test]
        public void R5_03_SiteBomTrackerBuffer_Filters12mRadius_ExactBoundary()
        {
            Assert.That(SiteBomTrackerBuffer.IsWithinBomRadius(0.0f), Is.True);
            Assert.That(SiteBomTrackerBuffer.IsWithinBomRadius(12.0f), Is.True);
            Assert.That(SiteBomTrackerBuffer.IsWithinBomRadius(12.01f), Is.False);
            Assert.That(SiteBomTrackerBuffer.IsWithinBomRadius(-0.5f), Is.False);
            Assert.That(SiteBomTrackerBuffer.IsWithinBomRadius(float.NaN), Is.False);

            var bom = new SiteBomTrackerBuffer();
            var req = new SiteBomCounts
            {
                Bricks = 100,
                Ashlar = 40,
                MortarBuckets = 10
            };
            bom.SetRequired(in req);

            bom.BeginStockScan();
            Assert.That(bom.AddStockSource(SiteBomCategory.Bricks, 20, 0.0f), Is.True);
            Assert.That(bom.AddStockSource(SiteBomCategory.Bricks, 30, 12.0f), Is.True);
            Assert.That(bom.AddStockSource(SiteBomCategory.Bricks, 99, 12.05f), Is.False);
            Assert.That(bom.AddStockSource(SiteBomCategory.Bricks, 50, 18.0f), Is.False);
            Assert.That(bom.AddStockSource(SiteBomCategory.Bricks, 0, 3.0f), Is.False);
            Assert.That(bom.AddStockSource(SiteBomCategory.Ashlar, 12, 9.5f), Is.True);
            Assert.That(bom.AddStockSource(SiteBomCategory.MortarBuckets, 6, 4.0f), Is.True);
            bom.CommitStockScan();

            Assert.That(bom.GetAvailable(SiteBomCategory.Bricks), Is.EqualTo(50));
            Assert.That(bom.GetAvailable(SiteBomCategory.Ashlar), Is.EqualTo(12));
            Assert.That(bom.GetAvailable(SiteBomCategory.MortarBuckets), Is.EqualTo(6));
        }

        [Test]
        public void R5_04_SiteBomTrackerBuffer_LowStockBitmask_TriggersBelow20Percent_AndClearsAfterRestocking()
        {
            var logs = new List<string>();
            RevisionDiagnosticLogger.TestSink = logs.Add;

            var bom = new SiteBomTrackerBuffer();
            var req = new SiteBomCounts
            {
                Bricks = 100,
                Planks = 50,
                MortarBuckets = 10,
                CementBags = 20
            };
            bom.SetRequired(in req);

            // Scan 1: Bricks 19/100 (19% < 20% -> low), Planks 10/50 (exact 20% -> NOT low),
            // Mortar 5/10 (50% -> NOT low), CementBags 3/20 (15% < 20% -> low).
            bom.BeginStockScan();
            bom.AddStockSource(SiteBomCategory.Bricks, 19, 6.0f);
            bom.AddStockSource(SiteBomCategory.Planks, 10, 5.0f);
            bom.AddStockSource(SiteBomCategory.MortarBuckets, 5, 3.0f);
            bom.AddStockSource(SiteBomCategory.CementBags, 3, 7.0f);
            Assert.That(bom.CommitStockScan(), Is.True);

            uint expectedLowMask =
                (1u << (int)SiteBomCategory.Bricks) |
                (1u << (int)SiteBomCategory.CementBags);

            Assert.That(bom.LowStockMask, Is.EqualTo(expectedLowMask));
            Assert.That(bom.IsLowStock(SiteBomCategory.Bricks), Is.True);
            Assert.That(bom.IsLowStock(SiteBomCategory.CementBags), Is.True);
            Assert.That(bom.IsLowStock(SiteBomCategory.Planks), Is.False);
            Assert.That(bom.IsLowStock(SiteBomCategory.MortarBuckets), Is.False);

            string hudLow = bom.BuildCompactBomHudLine();
            Assert.That(hudLow, Does.Contain("Tuğla 19/100 !"));
            Assert.That(hudLow, Does.Contain("Çimento 3/20 !"));
            Assert.That(hudLow, Does.Not.Contain("Tahta 10/50 !"));

            // Scan 2 (Restock within 12 m): Bricks -> 45/100, CementBags -> 10/20; all low-stock bits must clear.
            bom.BeginStockScan();
            bom.AddStockSource(SiteBomCategory.Bricks, 45, 6.0f);
            bom.AddStockSource(SiteBomCategory.Planks, 10, 5.0f);
            bom.AddStockSource(SiteBomCategory.MortarBuckets, 5, 3.0f);
            bom.AddStockSource(SiteBomCategory.CementBags, 10, 7.0f);
            Assert.That(bom.CommitStockScan(), Is.True);

            Assert.That(bom.LowStockMask, Is.EqualTo(0u));
            Assert.That(bom.IsLowStock(SiteBomCategory.Bricks), Is.False);
            Assert.That(bom.IsLowStock(SiteBomCategory.CementBags), Is.False);

            string hudRestocked = bom.BuildCompactBomHudLine();
            Assert.That(hudRestocked, Does.Not.Contain("!"));
            Assert.That(hudRestocked, Does.Contain("Tuğla 45/100"));
            Assert.That(hudRestocked, Does.Contain("Çimento 10/20"));
            Assert.That(logs, Has.Some.Contains("[R5-BOM]"));
        }

        [Test]
        public void R5_05_FragileCargo_GlassPaneAndRoofTile_BreakUnprotected_ZeroInStrawCrate_AndBypassInCreative()
        {
            var logs = new List<string>();
            RevisionDiagnosticLogger.TestSink = logs.Add;

            // Unprotected GlassPane drop > 2.5 m breaks >= 1 pane.
            bool glassBroke = FragileCargoDamageEvaluator.EvaluateFragileBreakage(
                CanonicalInventoryItemIds.GlassPane,
                stackCount: 6,
                fallDistanceM: 3.4f,
                impactSeverity01: 0.65f,
                isInsideStrawShippingCrate: false,
                isCreativeMode: false,
                out int glassBrokenCount);
            Assert.That(glassBroke, Is.True);
            Assert.That(glassBrokenCount, Is.InRange(1, 6));

            // Unprotected RoofTile drop / hard impact breaks >= 1 tile; extreme 8.0 m fall breaks entire stack.
            bool tileHardImpactBroke = FragileCargoDamageEvaluator.EvaluateFragileBreakage(
                CanonicalInventoryItemIds.RoofTile,
                stackCount: 10,
                fallDistanceM: 0.5f,
                impactSeverity01: 0.80f,
                isInsideStrawShippingCrate: false,
                isCreativeMode: false,
                out int tileImpactBroken);
            Assert.That(tileHardImpactBroke, Is.True);
            Assert.That(tileImpactBroken, Is.InRange(4, 10));

            bool tileFullFallBroke = FragileCargoDamageEvaluator.EvaluateFragileBreakage(
                CanonicalInventoryItemIds.RoofTile,
                stackCount: 8,
                fallDistanceM: 8.0f,
                impactSeverity01: 1.0f,
                isInsideStrawShippingCrate: false,
                isCreativeMode: false,
                out int tileFullBroken);
            Assert.That(tileFullFallBroke, Is.True);
            Assert.That(tileFullBroken, Is.EqualTo(8));

            // Gentle drop below threshold (<= 2.5 m and < 0.40 impact) breaks nothing.
            bool gentleDrop = FragileCargoDamageEvaluator.EvaluateFragileBreakage(
                CanonicalInventoryItemIds.GlassPane,
                stackCount: 6,
                fallDistanceM: 1.2f,
                impactSeverity01: 0.20f,
                isInsideStrawShippingCrate: false,
                isCreativeMode: false,
                out int gentleBroken);
            Assert.That(gentleDrop, Is.False);
            Assert.That(gentleBroken, Is.EqualTo(0));

            // StrawShippingCrate protection yields 0 breakage for BOTH GlassPane and RoofTile even on severe impact.
            bool glassInCrate = FragileCargoDamageEvaluator.EvaluateFragileBreakage(
                CanonicalInventoryItemIds.GlassPane,
                stackCount: 6,
                fallDistanceM: 9.0f,
                impactSeverity01: 1.0f,
                isInsideStrawShippingCrate: true,
                isCreativeMode: false,
                out int glassCrateBroken);
            Assert.That(glassInCrate, Is.False);
            Assert.That(glassCrateBroken, Is.EqualTo(0));

            bool tileInCrate = FragileCargoDamageEvaluator.EvaluateFragileBreakage(
                CanonicalInventoryItemIds.RoofTile,
                stackCount: 10,
                fallDistanceM: 9.0f,
                impactSeverity01: 1.0f,
                isInsideStrawShippingCrate: true,
                isCreativeMode: false,
                out int tileCrateBroken);
            Assert.That(tileInCrate, Is.False);
            Assert.That(tileCrateBroken, Is.EqualTo(0));

            // Creative mode bypasses breakage completely even without crate.
            bool glassCreative = FragileCargoDamageEvaluator.EvaluateFragileBreakage(
                CanonicalInventoryItemIds.GlassPane,
                stackCount: 6,
                fallDistanceM: 10.0f,
                impactSeverity01: 1.0f,
                isInsideStrawShippingCrate: false,
                isCreativeMode: true,
                out int glassCreativeBroken);
            Assert.That(glassCreative, Is.False);
            Assert.That(glassCreativeBroken, Is.EqualTo(0));

            bool tileCreative = FragileCargoDamageEvaluator.EvaluateFragileBreakage(
                CanonicalInventoryItemIds.RoofTile,
                stackCount: 10,
                fallDistanceM: 10.0f,
                impactSeverity01: 1.0f,
                isInsideStrawShippingCrate: false,
                isCreativeMode: true,
                out int tileCreativeBroken);
            Assert.That(tileCreative, Is.False);
            Assert.That(tileCreativeBroken, Is.EqualTo(0));

            Assert.That(logs, Has.Some.Contains("[R5-FRAGILE]"));
        }

        [Test]
        public void R5_06_RainBinderSpoilage_CementAndQuicklime_SpoilInRain_ProtectedByTarpaulinOrRoof_AndBypassInCreative()
        {
            var logs = new List<string>();
            RevisionDiagnosticLogger.TestSink = logs.Add;

            // Brief rain exposure below 8.0 s threshold does not clump PortlandCementBag yet.
            bool cementBrief = FragileCargoDamageEvaluator.EvaluateRainBinderSpoilage(
                CanonicalInventoryItemIds.PortlandCementBag,
                isUnderActiveRain: true,
                isProtectedByRoofOrTarpaulinShed: false,
                isCreativeMode: false,
                exposedSeconds: 5.0f,
                out bool cementBriefSpoiled,
                out float cementBriefMult);
            Assert.That(cementBrief || cementBriefSpoiled, Is.False);
            Assert.That(cementBriefMult, Is.EqualTo(1.0f));

            // Exposed PortlandCementBag >= 8.0 s under rain clumps to 0.15x strength.
            bool cementSpoiledCall = FragileCargoDamageEvaluator.EvaluateRainBinderSpoilage(
                CanonicalInventoryItemIds.PortlandCementBag,
                isUnderActiveRain: true,
                isProtectedByRoofOrTarpaulinShed: false,
                isCreativeMode: false,
                exposedSeconds: 10.0f,
                out bool cementSpoiled,
                out float cementMult);
            Assert.That(cementSpoiledCall && cementSpoiled, Is.True);
            Assert.That(cementMult, Is.EqualTo(0.15f).Within(0.01f));

            // Exposed QuicklimePowder >= 3.0 s under rain spoils exothermically to 0.0x strength.
            bool limeSpoiledCall = FragileCargoDamageEvaluator.EvaluateRainBinderSpoilage(
                CanonicalInventoryItemIds.QuicklimePowder,
                isUnderActiveRain: true,
                isProtectedByRoofOrTarpaulinShed: false,
                isCreativeMode: false,
                exposedSeconds: 4.0f,
                out bool limeSpoiled,
                out float limeMult);
            Assert.That(limeSpoiledCall && limeSpoiled, Is.True);
            Assert.That(limeMult, Is.EqualTo(0.0f).Within(0.001f));

            // Roof / SiteTarpaulinShed protects both PortlandCementBag and QuicklimePowder indefinitely in rain.
            bool cementProtected = FragileCargoDamageEvaluator.EvaluateRainBinderSpoilage(
                CanonicalInventoryItemIds.PortlandCementBag,
                isUnderActiveRain: true,
                isProtectedByRoofOrTarpaulinShed: true,
                isCreativeMode: false,
                exposedSeconds: 45.0f,
                out bool cementProtSpoiled,
                out float cementProtMult);
            Assert.That(cementProtected || cementProtSpoiled, Is.False);
            Assert.That(cementProtMult, Is.EqualTo(1.0f));

            bool limeProtected = FragileCargoDamageEvaluator.EvaluateRainBinderSpoilage(
                CanonicalInventoryItemIds.QuicklimePowder,
                isUnderActiveRain: true,
                isProtectedByRoofOrTarpaulinShed: true,
                isCreativeMode: false,
                exposedSeconds: 45.0f,
                out bool limeProtSpoiled,
                out float limeProtMult);
            Assert.That(limeProtected || limeProtSpoiled, Is.False);
            Assert.That(limeProtMult, Is.EqualTo(1.0f));

            // Creative mode bypasses rain spoilage for both binders even when completely exposed.
            bool cementCreative = FragileCargoDamageEvaluator.EvaluateRainBinderSpoilage(
                CanonicalInventoryItemIds.PortlandCementBag,
                isUnderActiveRain: true,
                isProtectedByRoofOrTarpaulinShed: false,
                isCreativeMode: true,
                exposedSeconds: 60.0f,
                out bool cementCreativeSpoiled,
                out float cementCreativeMult);
            Assert.That(cementCreative || cementCreativeSpoiled, Is.False);
            Assert.That(cementCreativeMult, Is.EqualTo(1.0f));

            bool limeCreative = FragileCargoDamageEvaluator.EvaluateRainBinderSpoilage(
                CanonicalInventoryItemIds.QuicklimePowder,
                isUnderActiveRain: true,
                isProtectedByRoofOrTarpaulinShed: false,
                isCreativeMode: true,
                exposedSeconds: 60.0f,
                out bool limeCreativeSpoiled,
                out float limeCreativeMult);
            Assert.That(limeCreative || limeCreativeSpoiled, Is.False);
            Assert.That(limeCreativeMult, Is.EqualTo(1.0f));

            Assert.That(logs, Has.Some.Contains("[R5-RAIN]"));
        }

        [Test]
        public void R5_07_ThermalAndBiology_HeavyLabor1p8xTo3p0xDrain_DehydrationStaminaPenalty_AndCreativeBypass()
        {
            var logs = new List<string>();
            RevisionDiagnosticLogger.TestSink = logs.Add;

            Assert.That(ThermalAndBiologySystem.ClampHeavyLaborMultiplier(0.3f), Is.EqualTo(1.0f));
            Assert.That(ThermalAndBiologySystem.ClampHeavyLaborMultiplier(float.NaN), Is.EqualTo(1.0f));
            Assert.That(ThermalAndBiologySystem.ClampHeavyLaborMultiplier(1.8f), Is.EqualTo(1.8f).Within(0.001f));
            Assert.That(ThermalAndBiologySystem.ClampHeavyLaborMultiplier(4.5f), Is.EqualTo(3.0f));

            var vitalsBase = new CharacterVitalsComponent
            {
                CurrentHp = 100f,
                MaxHp = 100f,
                Stamina = 100f,
                MaxStamina = 100f,
                HungerKcal = 2500f,
                ThirstHydration = 100f
            };
            var vitalsCarry18 = vitalsBase;
            var vitalsTamp24 = vitalsBase;
            var vitalsDig30 = vitalsBase;

            ThermalAndBiologySystem.StepSurvivalMetabolismAndBleedOut(
                ref vitalsBase, 10f, isCreativeMode: false, isSprintingOrCombat: false, heavyLaborMetabolismMultiplier: 1.0f);
            ThermalAndBiologySystem.StepSurvivalMetabolismAndBleedOut(
                ref vitalsCarry18, 10f, isCreativeMode: false, isSprintingOrCombat: false, heavyLaborMetabolismMultiplier: 1.8f);
            ThermalAndBiologySystem.StepSurvivalMetabolismAndBleedOut(
                ref vitalsTamp24, 10f, isCreativeMode: false, isSprintingOrCombat: false, heavyLaborMetabolismMultiplier: 2.4f);
            ThermalAndBiologySystem.StepSurvivalMetabolismAndBleedOut(
                ref vitalsDig30, 10f, isCreativeMode: false, isSprintingOrCombat: false, heavyLaborMetabolismMultiplier: 3.0f);

            float baseKcalDrain = 2500f - vitalsBase.HungerKcal;
            float carryKcalDrain = 2500f - vitalsCarry18.HungerKcal;
            float tampKcalDrain = 2500f - vitalsTamp24.HungerKcal;
            float digKcalDrain = 2500f - vitalsDig30.HungerKcal;

            float baseThirstDrain = 100f - vitalsBase.ThirstHydration;
            float carryThirstDrain = 100f - vitalsCarry18.ThirstHydration;
            float tampThirstDrain = 100f - vitalsTamp24.ThirstHydration;
            float digThirstDrain = 100f - vitalsDig30.ThirstHydration;

            Assert.That(carryKcalDrain, Is.EqualTo(baseKcalDrain * 1.8f).Within(0.02f));
            Assert.That(tampKcalDrain, Is.EqualTo(baseKcalDrain * 2.4f).Within(0.02f));
            Assert.That(digKcalDrain, Is.EqualTo(baseKcalDrain * 3.0f).Within(0.02f));

            Assert.That(carryThirstDrain, Is.EqualTo(baseThirstDrain * 1.8f).Within(0.01f));
            Assert.That(tampThirstDrain, Is.EqualTo(baseThirstDrain * 2.4f).Within(0.01f));
            Assert.That(digThirstDrain, Is.EqualTo(baseThirstDrain * 3.0f).Within(0.01f));

            // < 20% thirst hydration imposes 0.50x stamina regen penalty; >= 20% restores 1.0x.
            Assert.That(ThermalAndBiologySystem.EvaluateDehydrationStaminaRegenMultiplier(19.9f), Is.EqualTo(0.50f));
            Assert.That(ThermalAndBiologySystem.EvaluateDehydrationStaminaRegenMultiplier(5.0f), Is.EqualTo(0.50f));
            Assert.That(ThermalAndBiologySystem.EvaluateDehydrationStaminaRegenMultiplier(20.0f), Is.EqualTo(1.0f));
            Assert.That(ThermalAndBiologySystem.EvaluateDehydrationStaminaRegenMultiplier(75.0f), Is.EqualTo(1.0f));

            // Crossing < 20% hydration during heavy labor logs dehydrated transition.
            var vitalsNearDehydrated = vitalsBase;
            vitalsNearDehydrated.ThirstHydration = 20.1f;
            ThermalAndBiologySystem.StepSurvivalMetabolismAndBleedOut(
                ref vitalsNearDehydrated, 5f, isCreativeMode: false, isSprintingOrCombat: false, heavyLaborMetabolismMultiplier: 3.0f);
            Assert.That(vitalsNearDehydrated.ThirstHydration, Is.LessThan(20.0f));
            Assert.That(
                ThermalAndBiologySystem.EvaluateDehydrationStaminaRegenMultiplier(vitalsNearDehydrated.ThirstHydration),
                Is.EqualTo(0.50f));

            // Creative mode bypasses all kcal/thirst drain and restores full vitals.
            var vitalsCreative = new CharacterVitalsComponent
            {
                CurrentHp = 35f,
                MaxHp = 100f,
                Stamina = 12f,
                MaxStamina = 100f,
                HungerKcal = 400f,
                ThirstHydration = 8f,
                BleedOutTimerSeconds = 11f
            };
            ThermalAndBiologySystem.StepSurvivalMetabolismAndBleedOut(
                ref vitalsCreative, 60f, isCreativeMode: true, isSprintingOrCombat: true, heavyLaborMetabolismMultiplier: 3.0f);
            Assert.That(vitalsCreative.CurrentHp, Is.EqualTo(100f));
            Assert.That(vitalsCreative.Stamina, Is.EqualTo(100f));
            Assert.That(vitalsCreative.HungerKcal, Is.EqualTo(2500f));
            Assert.That(vitalsCreative.ThirstHydration, Is.EqualTo(100f));
            Assert.That(vitalsCreative.BleedOutTimerSeconds, Is.EqualTo(30f));

            Assert.That(logs, Has.Some.Contains("[R5-METAB]"));
        }

        [Test]
        public void R5_08_ThermalAndBiology_ColdExposure_Vs_HearthAndBrazierWarmthDelta()
        {
            float ambientCold = ThermalAndBiologySystem.EvaluateAmbientTemperatureCelsius(
                baseSeasonTempCelsius: -6.0f,
                worldAltitudeMeters: 0.0f,
                isUndergroundEnclosed: false,
                isNightTime: true,
                windSpeedMetersPerSec: 8.0f,
                nearbyHeatSourceBonusCelsius: 0.0f);

            float brazierWarmthBonusC = 24.0f;
            float ambientNearBrazierOrHearth = ThermalAndBiologySystem.EvaluateAmbientTemperatureCelsius(
                baseSeasonTempCelsius: -6.0f,
                worldAltitudeMeters: 0.0f,
                isUndergroundEnclosed: false,
                isNightTime: true,
                windSpeedMetersPerSec: 8.0f,
                nearbyHeatSourceBonusCelsius: brazierWarmthBonusC);

            Assert.That(ambientNearBrazierOrHearth - ambientCold, Is.EqualTo(brazierWarmthBonusC).Within(0.01f));

            var bioCold = new ThermalAndBiologySystem();
            var bioWarmed = new ThermalAndBiologySystem();
            var vitalsCold = new CharacterVitalsComponent
            {
                CurrentHp = 100f,
                MaxHp = 100f,
                Stamina = 100f,
                MaxStamina = 100f,
                HungerKcal = 2200f,
                ThirstHydration = 90f,
                CoreBodyTempCelsius = ThermalAndBiologySystem.NormalBodyTempCelsius
            };
            var vitalsWarmed = vitalsCold;

            bioCold.StepBiology(ref vitalsCold, ambientCold, armorThermalInsulation01: 0.15f, isSubmergedOrInRain: false, deltaTime: 60f);
            bioWarmed.StepBiology(ref vitalsWarmed, ambientNearBrazierOrHearth, armorThermalInsulation01: 0.15f, isSubmergedOrInRain: false, deltaTime: 60f);

            Assert.That(vitalsWarmed.CoreBodyTempCelsius, Is.GreaterThan(vitalsCold.CoreBodyTempCelsius + 1.5f));
            Assert.That(vitalsCold.CoreBodyTempCelsius, Is.LessThan(ThermalAndBiologySystem.HypothermiaThresholdCelsius));
            Assert.That(vitalsCold.ActiveDiseaseFlags & (byte)BiologicalAfflictionFlags.Hypothermia, Is.Not.EqualTo(0));
            Assert.That(vitalsWarmed.CoreBodyTempCelsius, Is.GreaterThanOrEqualTo(36.0f));
            Assert.That(vitalsWarmed.ActiveDiseaseFlags & (byte)BiologicalAfflictionFlags.Hypothermia, Is.EqualTo(0));
            Assert.That(vitalsWarmed.HungerKcal, Is.GreaterThan(vitalsCold.HungerKcal));

            // Fire / brazier heat also accelerates wet clothing drying compared to unheated shelter.
            float wetColdShade = 0.80f;
            float wetByBrazier = 0.80f;
            ThermalAndBiologySystem.StepRainWetnessAndDrying(ref wetColdShade, 0f, hasOpenSkyAbove: false, nearFireHeatCelsius: 0f, gameDeltaSeconds: 8f);
            ThermalAndBiologySystem.StepRainWetnessAndDrying(ref wetByBrazier, 0f, hasOpenSkyAbove: false, nearFireHeatCelsius: 28f, gameDeltaSeconds: 8f);
            Assert.That(wetByBrazier, Is.LessThan(wetColdShade));
        }

        [Test]
        public void R5_09_SteadyState_ZeroGc_AcrossTorqueBomFragileAndMetabolismSystems()
        {
            // 1) MechanicalTorqueNetworkSystem steady-state step + queries (0 B GC)
            var net = new MechanicalTorqueNetworkSystem();
            int windmill = net.AddNode(MechanicalTorqueNetworkSystem.NodeKind.Windmill, 0f, 0f, 0f);
            int wheel = net.AddNode(MechanicalTorqueNetworkSystem.NodeKind.Waterwheel, 2f, 0f, 0f);
            int bellows = net.AddNode(MechanicalTorqueNetworkSystem.NodeKind.AutoBellows, 5f, 0f, 0f);
            int crusher = net.AddNode(MechanicalTorqueNetworkSystem.NodeKind.StoneCrusher, 6f, 0f, 0f);
            int mixer = net.AddNode(MechanicalTorqueNetworkSystem.NodeKind.PaddleMixer, 7f, 0f, 0f);
            net.TryLink(windmill, bellows);
            net.TryLink(wheel, crusher);
            net.TryLink(crusher, mixer);
            net.SetWindSample(windmill, 9.5f);
            net.SetRiverFlowSample(wheel, 2.2f, 0.8f);
            net.Step(); // warm-up transition logs
            Assert.That(MeasureSteadyTorqueAllocBytes(net, bellows), Is.EqualTo(0L));

            // 2) SiteBomTrackerBuffer cached HUD line + unchanged scan commit (0 B GC)
            var bom = new SiteBomTrackerBuffer();
            var req = new SiteBomCounts { Bricks = 80, MortarBuckets = 8, Planks = 24 };
            bom.SetRequired(in req);
            bom.BeginStockScan();
            bom.AddStockSource(SiteBomCategory.Bricks, 12, 5.0f);
            bom.AddStockSource(SiteBomCategory.MortarBuckets, 6, 4.0f);
            bom.AddStockSource(SiteBomCategory.Planks, 20, 7.0f);
            bom.CommitStockScan();
            string initialHud = bom.BuildCompactBomHudLine();
            Assert.That(MeasureSteadyBomAllocBytes(bom, initialHud), Is.EqualTo(0L));

            // 3) FragileCargoDamageEvaluator steady-state protected & latched checks (0 B GC)
            _ = FragileCargoDamageEvaluator.EvaluateRainBinderSpoilage(
                CanonicalInventoryItemIds.PortlandCementBag,
                isUnderActiveRain: true,
                isProtectedByRoofOrTarpaulinShed: false,
                isCreativeMode: false,
                exposedSeconds: 12.0f,
                out _,
                out _); // latch initial transition log
            Assert.That(MeasureSteadyFragileAllocBytes(), Is.EqualTo(0L));

            // 4) ThermalAndBiologySystem steady-state metabolism & thermal step (0 B GC)
            var bio = new ThermalAndBiologySystem();
            var vitals = new CharacterVitalsComponent
            {
                CurrentHp = 100f,
                MaxHp = 100f,
                Stamina = 90f,
                MaxStamina = 100f,
                HungerKcal = 2200f,
                ThirstHydration = 80f,
                CoreBodyTempCelsius = 37.0f
            };
            Assert.That(MeasureSteadyBiologyAllocBytes(bio, ref vitals), Is.EqualTo(0L));
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static long MeasureSteadyTorqueAllocBytes(MechanicalTorqueNetworkSystem net, int bellowsNodeId)
        {
            float kilnC = 1450f;
            for (int w = 0; w < 64; w++)
            {
                net.Step();
                _ = net.IsMixerPoweredAtPos(7f, 0f, 0f);
                _ = net.StepKilnTemperature(bellowsNodeId, ref kilnC, 0.016f);
                _ = MechanicalTorqueNetworkSystem.AdvanceConcretePotLifeSeconds(600f, 0.016f, isMixerPowered: true);
            }
            _ = GC.GetAllocatedBytesForCurrentThread();

            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 64; i++)
            {
                net.Step();
                _ = net.IsMixerPoweredAtPos(7f, 0f, 0f);
                _ = net.StepKilnTemperature(bellowsNodeId, ref kilnC, 0.016f);
                _ = MechanicalTorqueNetworkSystem.AdvanceConcretePotLifeSeconds(600f, 0.016f, isMixerPowered: true);
            }
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static long MeasureSteadyBomAllocBytes(SiteBomTrackerBuffer bom, string initialHud)
        {
            for (int w = 0; w < 64; w++)
            {
                bom.BeginStockScan();
                bom.AddStockSource(SiteBomCategory.Bricks, 12, 5.0f);
                bom.AddStockSource(SiteBomCategory.MortarBuckets, 6, 4.0f);
                bom.AddStockSource(SiteBomCategory.Planks, 20, 7.0f);
                _ = bom.CommitStockScan();
                _ = bom.BuildCompactBomHudLine();
            }
            _ = GC.GetAllocatedBytesForCurrentThread();

            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 64; i++)
            {
                bom.BeginStockScan();
                bom.AddStockSource(SiteBomCategory.Bricks, 12, 5.0f);
                bom.AddStockSource(SiteBomCategory.MortarBuckets, 6, 4.0f);
                bom.AddStockSource(SiteBomCategory.Planks, 20, 7.0f);
                bool changed = bom.CommitStockScan();
                string cachedHud = bom.BuildCompactBomHudLine();
                if (changed || !ReferenceEquals(initialHud, cachedHud))
                {
                    return -1L;
                }
            }
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static long MeasureSteadyFragileAllocBytes()
        {
            for (int w = 0; w < 64; w++)
            {
                _ = FragileCargoDamageEvaluator.EvaluateFragileBreakage(
                    CanonicalInventoryItemIds.GlassPane, 4, 3.0f, 0.7f,
                    isInsideStrawShippingCrate: true, isCreativeMode: false, out _);
                _ = FragileCargoDamageEvaluator.EvaluateRainBinderSpoilage(
                    CanonicalInventoryItemIds.PortlandCementBag,
                    isUnderActiveRain: true,
                    isProtectedByRoofOrTarpaulinShed: false,
                    isCreativeMode: false,
                    exposedSeconds: 15.0f,
                    out _,
                    out _);
                _ = FragileCargoDamageEvaluator.EvaluateRainBinderSpoilage(
                    CanonicalInventoryItemIds.QuicklimePowder,
                    isUnderActiveRain: true,
                    isProtectedByRoofOrTarpaulinShed: true,
                    isCreativeMode: false,
                    exposedSeconds: 15.0f,
                    out _,
                    out _);
            }
            _ = GC.GetAllocatedBytesForCurrentThread();

            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 64; i++)
            {
                _ = FragileCargoDamageEvaluator.EvaluateFragileBreakage(
                    CanonicalInventoryItemIds.GlassPane, 4, 3.0f, 0.7f,
                    isInsideStrawShippingCrate: true, isCreativeMode: false, out _);
                _ = FragileCargoDamageEvaluator.EvaluateRainBinderSpoilage(
                    CanonicalInventoryItemIds.PortlandCementBag,
                    isUnderActiveRain: true,
                    isProtectedByRoofOrTarpaulinShed: false,
                    isCreativeMode: false,
                    exposedSeconds: 15.0f,
                    out _,
                    out _);
                _ = FragileCargoDamageEvaluator.EvaluateRainBinderSpoilage(
                    CanonicalInventoryItemIds.QuicklimePowder,
                    isUnderActiveRain: true,
                    isProtectedByRoofOrTarpaulinShed: true,
                    isCreativeMode: false,
                    exposedSeconds: 15.0f,
                    out _,
                    out _);
            }
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static long MeasureSteadyBiologyAllocBytes(ThermalAndBiologySystem bio, ref CharacterVitalsComponent vitals)
        {
            for (int w = 0; w < 64; w++)
            {
                ThermalAndBiologySystem.StepSurvivalMetabolismAndBleedOut(
                    ref vitals, 0.001f, isCreativeMode: false, isSprintingOrCombat: false, heavyLaborMetabolismMultiplier: 2.2f);
                _ = ThermalAndBiologySystem.EvaluateDehydrationStaminaRegenMultiplier(vitals.ThirstHydration);
                float tEnv = ThermalAndBiologySystem.EvaluateAmbientTemperatureCelsius(8.0f, 0f, false, false, 3.0f, 10.0f);
                bio.StepBiology(ref vitals, tEnv, 0.4f, isSubmergedOrInRain: false, deltaTime: 0.001f);
            }
            _ = GC.GetAllocatedBytesForCurrentThread();

            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 64; i++)
            {
                ThermalAndBiologySystem.StepSurvivalMetabolismAndBleedOut(
                    ref vitals, 0.001f, isCreativeMode: false, isSprintingOrCombat: false, heavyLaborMetabolismMultiplier: 2.2f);
                _ = ThermalAndBiologySystem.EvaluateDehydrationStaminaRegenMultiplier(vitals.ThirstHydration);
                float tEnv = ThermalAndBiologySystem.EvaluateAmbientTemperatureCelsius(8.0f, 0f, false, false, 3.0f, 10.0f);
                bio.StepBiology(ref vitals, tEnv, 0.4f, isSubmergedOrInRain: false, deltaTime: 0.001f);
            }
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }
    }
}
