#nullable enable
using System;
using System.Numerics;
using NUnit.Framework;
using Stratocraft.Core.Construction;
using Stratocraft.Core.Structures;
using Stratocraft.Physics.Concrete;
using Stratocraft.Physics.RigidTimber;

namespace Stratocraft.StandaloneCoreTests
{
    [TestFixture]
    public sealed class Dalga3WoodConcreteSteelTests
    {
        // =========================================================================
        // ALAN 2: Wood Decay (RoofSheathing + Class 5 game days + freeze lock),
        //         BurnRate (BaseCharRatePerSec = 0.0085f), TimberStackBundle Overflow
        // =========================================================================
        [Test]
        public void Alan2_DecayKinds_FreezeLock_AndBalancedClass5Timing()
        {
            Assert.That(WoodSpeciesPhysicsLut.IsDecayableWoodPieceKind(RigidTimberPieceKind.RoofSheathing), Is.True);
            Assert.That(WoodSpeciesPhysicsLut.IsDecayableWoodPieceKind(RigidTimberPieceKind.LadderRungFrame), Is.True);
            Assert.That(WoodSpeciesPhysicsLut.IsDecayableWoodPieceKind(RigidTimberPieceKind.SteelHBeam), Is.False);
            Assert.That(WoodSpeciesPhysicsLut.IsDecayableWoodPieceKind(RigidTimberPieceKind.MasonryBlock), Is.False);

            // Freeze lock (T <= 0°C -> 0.0x decay)
            float frozenDecay = WoodSpeciesPhysicsLut.StepWoodDecay01(
                TimberWoodSpecies.Willow, 0.10f, wetness01: 1.0f, deltaTimeSeconds: 9000f,
                isGroundOrWaterContact: true, ambientTempCelsius: 0.0f);
            Assert.That(frozenDecay, Is.EqualTo(0.10f).Within(1e-6f));

            // Class 5 wet air: ~2.31 game days at wet=1.0 (~2.48 game days at wet=0.95)
            float wetAirFull = WoodSpeciesPhysicsLut.StepWoodDecay01(
                TimberWoodSpecies.Willow, 0.0f, wetness01: 1.0f, deltaTimeSeconds: 2.35f * 3600f,
                isGroundOrWaterContact: false, ambientTempCelsius: 18.0f);
            Assert.That(wetAirFull, Is.EqualTo(1.0f).Within(1e-4f));

            float wetAirHalf = WoodSpeciesPhysicsLut.StepWoodDecay01(
                TimberWoodSpecies.Willow, 0.0f, wetness01: 0.95f, deltaTimeSeconds: 1.24f * 3600f,
                isGroundOrWaterContact: false, ambientTempCelsius: 18.0f);
            Assert.That(wetAirHalf, Is.InRange(0.45f, 0.55f));

            // Class 5 ground/water contact: ~1.25 game days at wet=1.0
            float wetSoilFull = WoodSpeciesPhysicsLut.StepWoodDecay01(
                TimberWoodSpecies.Willow, 0.0f, wetness01: 1.0f, deltaTimeSeconds: 1.26f * 3600f,
                isGroundOrWaterContact: true, ambientTempCelsius: 18.0f);
            Assert.That(wetSoilFull, Is.EqualTo(1.0f).Within(1e-4f));

            // Drying rate: 0.002/sec; exposed rain raises to >= 0.55
            Assert.That(WoodSpeciesPhysicsLut.StepWoodMoisture01(0.20f, isRainingExposed: true, dtSeconds: 1f),
                Is.EqualTo(0.55f).Within(1e-5f));
            Assert.That(WoodSpeciesPhysicsLut.StepWoodMoisture01(0.80f, isRainingExposed: false, dtSeconds: 100f),
                Is.EqualTo(0.60f).Within(1e-5f));
        }

        [Test]
        public void Alan2_BurnRate_BaseCharRatePerSec_AndPlasterShield()
        {
            Assert.That(WoodSpeciesPhysicsLut.BaseCharRatePerSec, Is.EqualTo(0.0085f).Within(1e-6f));
            Assert.That(WoodSpeciesPhysicsLut.EvaluateFireShieldMultiplier(0), Is.EqualTo(1.00f).Within(1e-5f));
            Assert.That(WoodSpeciesPhysicsLut.EvaluateFireShieldMultiplier(1), Is.EqualTo(0.65f).Within(1e-5f));
            Assert.That(WoodSpeciesPhysicsLut.EvaluateFireShieldMultiplier(2), Is.EqualTo(0.65f).Within(1e-5f));
            Assert.That(WoodSpeciesPhysicsLut.EvaluateFireShieldMultiplier(3), Is.EqualTo(0.25f).Within(1e-5f));
            Assert.That(WoodSpeciesPhysicsLut.EvaluateFireShieldMultiplier(4), Is.EqualTo(0.25f).Within(1e-5f));

            // Spec target times (bare): Willow ≈ 81s, Chestnut ≈ 138s, Oak ≈ 163s, Ironwood ≈ 309s
            float willowT = 1.0f / (WoodSpeciesPhysicsLut.BaseCharRatePerSec * WoodSpeciesPhysicsLut.Get(TimberWoodSpecies.Willow).BurnRate);
            float chestnutT = 1.0f / (WoodSpeciesPhysicsLut.BaseCharRatePerSec * WoodSpeciesPhysicsLut.Get(TimberWoodSpecies.Chestnut).BurnRate);
            float oakT = 1.0f / (WoodSpeciesPhysicsLut.BaseCharRatePerSec * WoodSpeciesPhysicsLut.Get(TimberWoodSpecies.Oak).BurnRate);
            float ironwoodT = 1.0f / (WoodSpeciesPhysicsLut.BaseCharRatePerSec * WoodSpeciesPhysicsLut.Get(TimberWoodSpecies.Ironwood).BurnRate);

            Assert.That(willowT, Is.EqualTo(81.14f).Within(0.5f));
            Assert.That(chestnutT, Is.EqualTo(138.41f).Within(0.5f));
            Assert.That(oakT, Is.EqualTo(163.40f).Within(0.5f));
            Assert.That(ironwoodT, Is.EqualTo(309.60f).Within(0.5f));

            // Plaster Stage 3 reduces burn rate to 25%
            float bareChar = WoodSpeciesPhysicsLut.StepWoodCharDepth01(TimberWoodSpecies.Oak, 0f, 0, 10f, isOnFire: true);
            float plasteredChar = WoodSpeciesPhysicsLut.StepWoodCharDepth01(TimberWoodSpecies.Oak, 0f, 3, 10f, isOnFire: true);
            Assert.That(plasteredChar / bareChar, Is.EqualTo(0.25f).Within(1e-4f));

            // Rain or O2 < 0.12 extinguishes fire
            Assert.That(WoodSpeciesPhysicsLut.StepWoodCharDepth01(TimberWoodSpecies.Oak, 0.2f, 0, 10f, isOnFire: true, oxygen01: 0.11f),
                Is.EqualTo(0.2f).Within(1e-6f));
            Assert.That(WoodSpeciesPhysicsLut.StepWoodCharDepth01(TimberWoodSpecies.Oak, 0.2f, 0, 10f, isOnFire: true, isRainingOrWet: true),
                Is.EqualTo(0.2f).Within(1e-6f));

            // Permanent strength loss: 1.0 - 0.50 * CharDepth01
            Assert.That(WoodSpeciesPhysicsLut.EvaluateCharStrengthMultiplier(0.0f), Is.EqualTo(1.0f).Within(1e-5f));
            Assert.That(WoodSpeciesPhysicsLut.EvaluateCharStrengthMultiplier(1.0f), Is.EqualTo(0.5f).Within(1e-5f));
        }

        [Test]
        public void Alan2_TimberStackBundleOverflow_NeverDrops13thPlusBoard_AndSpiralSearch()
        {
            TimberStackBundlePlan plan = TimberPlankAndCabinSystems.PlanMilledBoardDeposit(
                totalBoards: 47, existingPileCapacityRemaining: 5);

            Assert.That(plan.TotalBoards, Is.EqualTo(47));
            Assert.That(plan.DepositedToPile, Is.EqualTo(5));
            Assert.That(plan.GroundOverflowBoards, Is.EqualTo(42));
            Assert.That(plan.FullBundleCount, Is.EqualTo(2));
            Assert.That(plan.RemainderLooseBoards, Is.EqualTo(2));
            Assert.That(plan.RequiredNewBundleObjects, Is.EqualTo(3));
            Assert.That(plan.SilentlyDroppedBoards, Is.EqualTo(0));
            Assert.That(plan.DepositedToPile + plan.FullBundleCount * TimberPlankAndCabinSystems.MaxBoardsPerBundle + plan.RemainderLooseBoards,
                Is.EqualTo(47));

            // Spiral search covers 25 unique cells (0..24) and rejects when all full
            int[] grid = new int[TimberPlankAndCabinSystems.MaxSpiralSearchCells];
            Array.Fill(grid, TimberPlankAndCabinSystems.MaxBundlesPerSpawnCell);
            Assert.That(TimberPlankAndCabinSystems.TryFindAvailableBundleCell(10, 20, grid, 1, out _, out _, out _), Is.False);

            // Free one r=2 neighbor (-2, +2) -> index = (2+2)*5 + (-2+2) = 20
            grid[20] = 2;
            Assert.That(TimberPlankAndCabinSystems.TryFindAvailableBundleCell(10, 20, grid, 2, out int tx, out int tz, out int offsetIdx), Is.True);
            Assert.That(tx, Is.EqualTo(8));
            Assert.That(tz, Is.EqualTo(22));
            Assert.That(offsetIdx, Is.GreaterThanOrEqualTo(9));
        }

        // =========================================================================
        // ALAN 3: Nurse-Saul Datum (0°C / -10°C / Brazier +15°C), Continuous AirVoid,
        //         4 Rubble -> 3 CoarseAggregate Crusher Batch
        // =========================================================================
        [Test]
        public void Alan3_NurseSaulUnifiedDatum_BrazierBreaksFreezeLock_AndContinuousAirVoid()
        {
            Assert.That(ConcreteMixConstants.GetNurseSaulDatumTempC(ConcreteMixKind.StructuralC25), Is.EqualTo(0.0f));
            Assert.That(ConcreteMixConstants.GetNurseSaulDatumTempC(ConcreteMixKind.HydraulicResonanceC40), Is.EqualTo(-10.0f));
            Assert.That(ConcreteMixConstants.ComputeEffectiveConcreteTempC(-15.0f, nearBrazier: true), Is.EqualTo(15.0f));
            Assert.That(ConcreteMixConstants.ComputeEffectiveConcreteTempC(24.0f, nearBrazier: true), Is.EqualTo(24.0f));

            // Continuous AirVoid curve: 0.14 -> 0.55x, 0.08 -> 0.775x, 0.02 -> 1.00x
            Assert.That(ConcreteMixChemistryEvaluator.ComputeAirVoidStrengthMultiplier(0.14f), Is.EqualTo(0.55f).Within(1e-5f));
            Assert.That(ConcreteMixChemistryEvaluator.ComputeAirVoidStrengthMultiplier(0.08f), Is.EqualTo(0.775f).Within(1e-5f));
            Assert.That(ConcreteMixChemistryEvaluator.ComputeAirVoidStrengthMultiplier(0.02f), Is.EqualTo(1.00f).Within(1e-5f));
            Assert.That(ConcreteMixChemistryEvaluator.ComputeAirVoidStrengthMultiplier(0.01f), Is.EqualTo(1.00f).Within(1e-5f));

            // SiteBrazier at -15°C raises T_local to +15°C (NOT 0.00x * 1.15x = 0.00x!)
            float mat = 0f, cure = 0f;
            TimberStaticEquilibriumSolver.StepNurseSaulConcreteMaturity(
                ref mat, ref cure, ConcreteMixKind.StructuralC25, airVoid01: 0.08f,
                ambientTempCelsius: -15.0f, gameDeltaSeconds: 100f, nearBrazier: true, isCreative: false);
            Assert.That(mat, Is.EqualTo(15.0f * 100f * 1.15f).Within(1e-2f));
            Assert.That(cure, Is.EqualTo((1725f / 8000f) * 0.775f).Within(1e-4f));

            // C40 cures at -5°C (T_local - T0 = +5°C) while StructuralC25 freezes (0.00x)
            float c40Mat = 0f, c40Cure = 0f;
            TimberStaticEquilibriumSolver.StepNurseSaulConcreteMaturity(
                ref c40Mat, ref c40Cure, ConcreteMixKind.HydraulicResonanceC40, airVoid01: 0.02f,
                ambientTempCelsius: -5.0f, gameDeltaSeconds: 200f, nearBrazier: false, isCreative: false);
            Assert.That(c40Mat, Is.EqualTo(1000f).Within(1e-2f));
            Assert.That(c40Cure, Is.EqualTo(0.125f).Within(1e-4f));

            float c25Mat = 0f, c25Cure = 0f;
            TimberStaticEquilibriumSolver.StepNurseSaulConcreteMaturity(
                ref c25Mat, ref c25Cure, ConcreteMixKind.StructuralC25, airVoid01: 0.02f,
                ambientTempCelsius: -5.0f, gameDeltaSeconds: 200f, nearBrazier: false, isCreative: false);
            Assert.That(c25Mat, Is.EqualTo(0f).Within(1e-5f));
            Assert.That(c25Cure, Is.EqualTo(0f).Within(1e-5f));

            // Canonical side formwork threshold is 0.225f (not old 0.22f)
            Assert.That(TimberStaticEquilibriumSolver.CanStripConcreteFormworkOrShoring(false, 0.221f), Is.False);
            Assert.That(TimberStaticEquilibriumSolver.CanStripConcreteFormworkOrShoring(false, 0.225f), Is.True);
        }

        [Test]
        public void Alan3_CrusherBatch_FourRubbleToThreeCoarseAggregate_WithResidue()
        {
            Assert.That(MechanicalTorqueNetworkSystem.TryGetCrusherBatchRecipe(
                MechanicalTorqueNetworkSystem.ItemIdBrickRubble, out int inCount, out int outId, out int outCount), Is.True);
            Assert.That(inCount, Is.EqualTo(4));
            Assert.That(outId, Is.EqualTo(MechanicalTorqueNetworkSystem.ItemIdCrushedGravelAggregate));
            Assert.That(outCount, Is.EqualTo(3));

            var net = new MechanicalTorqueNetworkSystem();
            int mill = net.AddNode(MechanicalTorqueNetworkSystem.NodeKind.Windmill, 0f, 0f, 0f);
            int crusher = net.AddNode(MechanicalTorqueNetworkSystem.NodeKind.StoneCrusher, 3f, 0f, 0f);
            net.SetWindSample(mill, 10f);
            Assert.That(net.TryLink(mill, crusher), Is.EqualTo(MechanicalTorqueNetworkSystem.LinkResult.Linked));
            net.Step();

            // Feed 2 rubble -> residue = 2, output = 0
            Assert.That(net.StepRubbleCrusherBatch(crusher, 6.0f, MechanicalTorqueNetworkSystem.ItemIdBrickRubble, 2,
                out int consumed1, out _, out int produced1), Is.True);
            Assert.That(consumed1, Is.EqualTo(2));
            Assert.That(produced1, Is.EqualTo(0));
            Assert.That(net.GetCrusherRubbleResidue(crusher), Is.EqualTo(2));

            // Feed 3 more rubble -> total 5 -> 1 batch (3 aggregate), residue = 1
            Assert.That(net.StepRubbleCrusherBatch(crusher, 9.0f, MechanicalTorqueNetworkSystem.ItemIdBrickRubble, 3,
                out int consumed2, out int producedId2, out int produced2), Is.True);
            Assert.That(consumed2, Is.EqualTo(3));
            Assert.That(producedId2, Is.EqualTo(MechanicalTorqueNetworkSystem.ItemIdCrushedGravelAggregate));
            Assert.That(produced2, Is.EqualTo(3));
            Assert.That(net.GetCrusherRubbleResidue(crusher), Is.EqualTo(1));
        }

        // =========================================================================
        // ALAN 4: Steel Bolt Progression, Corrosion/Brush, HeatBent >650°C,
        //         MergeIslands & Heyman Arch Stability
        // =========================================================================
        [Test]
        public void Alan4_SteelBoltTorque_Corrosion_AndPermanentHeatBent()
        {
            var steel = new SteelMemberThermalAndCorrosionState
            {
                FastenState = SteelFastenState.UnboltedPinned,
                HasPaintProtection = 0,
                Corrosion01 = 0f,
                TemperatureC = 20f
            };

            Assert.That(SteelConnectionRules.GetFastenCapacityMultiplier(steel.FastenState), Is.EqualTo(0.25f));
            Assert.That(SteelConnectionRules.CanDismantleByHandKeyK(steel.FastenState), Is.True);
            Assert.That(SteelConnectionRules.TryTightenWithSpanner(ref steel.FastenState), Is.True);
            Assert.That(steel.FastenState, Is.EqualTo(SteelFastenState.SnugTight));
            Assert.That(SteelConnectionRules.GetFastenCapacityMultiplier(steel.FastenState), Is.EqualTo(0.60f));
            Assert.That(SteelConnectionRules.CanDismantleByHandKeyK(steel.FastenState), Is.False);
            Assert.That(SteelConnectionRules.TryTightenWithSpanner(ref steel.FastenState), Is.True);
            Assert.That(steel.FastenState, Is.EqualTo(SteelFastenState.FullTorque));
            Assert.That(SteelConnectionRules.GetFastenCapacityMultiplier(steel.FastenState), Is.EqualTo(1.00f));

            // Loosen blocked when dependent loaded pieces exist
            Assert.That(SteelConnectionRules.TryLoosenWithSpanner(ref steel.FastenState, hasDependentLoadedPieces: true), Is.False);
            Assert.That(SteelConnectionRules.TryLoosenWithSpanner(ref steel.FastenState, hasDependentLoadedPieces: false), Is.True);
            Assert.That(steel.FastenState, Is.EqualTo(SteelFastenState.SnugTight));

            // Riveted/HotWelded reject spanner
            SteelFastenState riveted = SteelFastenState.Riveted;
            Assert.That(SteelConnectionRules.TryLoosenWithSpanner(ref riveted, false), Is.False);
            Assert.That(SteelConnectionRules.TryTightenWithSpanner(ref riveted), Is.False);

            // Corrosion cap 0.35, wire brush cleans to 0, paint blocks corrosion
            SteelConnectionRules.StepCorrosion(ref steel, rainIntensity01: 1.0f, isRainExposed: true, dtSeconds: 10000f);
            Assert.That(steel.Corrosion01, Is.EqualTo(0.35f).Within(1e-5f));
            Assert.That(SteelConnectionRules.TryApplyProtectivePaint(ref steel), Is.False, "Cannot paint over rust.");
            SteelConnectionRules.CleanCorrosionWithWireBrush(ref steel);
            Assert.That(steel.Corrosion01, Is.EqualTo(0.0f));
            Assert.That(SteelConnectionRules.TryApplyProtectivePaint(ref steel), Is.True);
            SteelConnectionRules.StepCorrosion(ref steel, rainIntensity01: 1.0f, isRainExposed: true, dtSeconds: 10000f);
            Assert.That(steel.Corrosion01, Is.EqualTo(0.0f));

            // Thermal: >350°C burns paint; 600°C -> 0.47x elastic; >650°C -> permanent IsHeatBent (-40%)
            SteelConnectionRules.UpdateTemperature(ref steel, 400f);
            Assert.That(steel.IsPainted, Is.False);
            Assert.That(steel.IsPermanentlyHeatBent, Is.False);

            SteelConnectionRules.UpdateTemperature(ref steel, 600f);
            Assert.That(SteelConnectionRules.EvaluateElasticThermalMultiplier(600f), Is.EqualTo(0.47f).Within(1e-4f));
            Assert.That(steel.IsPermanentlyHeatBent, Is.False);

            SteelConnectionRules.UpdateTemperature(ref steel, 700f);
            Assert.That(steel.IsPermanentlyHeatBent, Is.True);

            // Cool back to 20°C -> permanent -40% remains until straightened above 650°C
            SteelConnectionRules.UpdateTemperature(ref steel, 20f);
            Assert.That(SteelConnectionRules.EvaluateSteelMaterialStrengthMultiplier(in steel), Is.EqualTo(0.60f).Within(1e-4f));
            Assert.That(SteelConnectionRules.TryStraightenHeatBentSteel(ref steel, 500f), Is.False);
            Assert.That(SteelConnectionRules.TryStraightenHeatBentSteel(ref steel, 700f), Is.True);
            Assert.That(SteelConnectionRules.EvaluateSteelMaterialStrengthMultiplier(in steel), Is.EqualTo(1.00f).Within(1e-4f));

            // Anchor bolt concrete cure thresholds
            Assert.That(SteelConnectionRules.EvaluateSteelAnchorCapacityMultiplier(0.30f, out bool blk, out _), Is.EqualTo(0f));
            Assert.That(blk, Is.True);
            Assert.That(SteelConnectionRules.EvaluateSteelAnchorCapacityMultiplier(0.60f, out blk, out bool warn), Is.InRange(0.45f, 0.95f));
            Assert.That(blk, Is.False);
            Assert.That(warn, Is.True);
            Assert.That(SteelConnectionRules.EvaluateSteelAnchorCapacityMultiplier(0.80f, out blk, out warn), Is.EqualTo(1.0f));
            Assert.That(warn, Is.False);
        }

        [Test]
        public void Alan4_MergeIslands_AndHeymanArchStabilityWithMixedMortar()
        {
            RigidStructurePiece leftPier = RigidStructurePiece.Create(1u, RigidTimberPieceKind.MasonryBlock, TimberWoodSpecies.Oak, 1.0f, 0.4f, new Vector3(-2f, 1f, 0f), Quaternion.Identity);
            leftPier.IslandId = 10;
            RigidStructurePiece leftVoussoir = RigidStructurePiece.Create(2u, RigidTimberPieceKind.ArchVoussoir, TimberWoodSpecies.Oak, 0.6f, 0.4f, new Vector3(-1f, 2.5f, 0f), Quaternion.Identity);
            leftVoussoir.IslandId = 10;
            leftVoussoir.MassKg = 120f;
            RigidStructurePiece rightPier = RigidStructurePiece.Create(3u, RigidTimberPieceKind.MasonryBlock, TimberWoodSpecies.Oak, 1.0f, 0.4f, new Vector3(2f, 1f, 0f), Quaternion.Identity);
            rightPier.IslandId = 25;
            RigidStructurePiece rightVoussoir = RigidStructurePiece.Create(4u, RigidTimberPieceKind.ArchVoussoir, TimberWoodSpecies.Oak, 0.6f, 0.4f, new Vector3(1f, 2.5f, 0f), Quaternion.Identity);
            rightVoussoir.IslandId = 25;
            rightVoussoir.MassKg = 120f;
            RigidStructurePiece keystone = RigidStructurePiece.Create(5u, RigidTimberPieceKind.ArchKeystone, TimberWoodSpecies.Oak, 0.6f, 0.4f, new Vector3(0f, 3.0f, 0f), Quaternion.Identity);
            keystone.IslandId = 30;
            keystone.MassKg = 150f;

            RigidStructurePiece[] pieces = { leftPier, leftVoussoir, rightPier, rightVoussoir, keystone };
            byte[] mortars = { (byte)MortarType.Horasan, (byte)MortarType.Horasan, (byte)MortarType.Horasan, (byte)MortarType.Lime, (byte)MortarType.Horasan };
            float[] curesMixedUncured = { 1.0f, 1.0f, 1.0f, 0.30f, 1.0f };

            // Mixed mortar: 1 stone < 0.45f triggers warning even though islands merge & thrust is ok
            ArchStabilityReport warnReport = TimberStaticEquilibriumSolver.EvaluateArchKeystoneMergeAndHeyman(
                pieces, mortars, curesMixedUncured, keystoneIndex: 4,
                leftAbutmentIslandId: 10, rightAbutmentIslandId: 25,
                archSpanMeters: 4.0f, archRiseMeters: 1.5f, availableAbutmentOrTieCapacityN: 50_000f,
                hasKeystoneLocked: true);

            Assert.That(warnReport.MergedIslandId, Is.EqualTo(10));
            Assert.That(warnReport.ArchStoneCount, Is.EqualTo(3));
            Assert.That(warnReport.HasUncuredMortarStone, Is.True);
            Assert.That(warnReport.IsSelfSupporting, Is.False);
            Assert.That(warnReport.RequiresWarning1500ms, Is.True);
            for (int i = 0; i < pieces.Length; i++)
            {
                Assert.That(pieces[i].IslandId, Is.EqualTo(10));
            }

            // All stones >= 0.45f + sufficient abutment capacity -> self-supporting
            float[] curesOk = { 1.0f, 0.80f, 1.0f, 0.60f, 0.85f };
            ArchStabilityReport okReport = TimberStaticEquilibriumSolver.EvaluateArchKeystoneMergeAndHeyman(
                pieces, mortars, curesOk, keystoneIndex: 4,
                leftAbutmentIslandId: 10, rightAbutmentIslandId: 10,
                archSpanMeters: 4.0f, archRiseMeters: 1.5f, availableAbutmentOrTieCapacityN: 50_000f,
                hasKeystoneLocked: true);

            Assert.That(okReport.HasUncuredMortarStone, Is.False);
            Assert.That(okReport.IsSelfSupporting, Is.True);
            Assert.That(okReport.RequiresWarning1500ms, Is.False);
            Assert.That(okReport.ComputedThrustN, Is.EqualTo((390f * 9.81f * 4.0f) / (8.0f * 1.5f)).Within(1e-1f));

            // Insufficient abutment capacity -> Heyman thrust failure!
            ArchStabilityReport failReport = TimberStaticEquilibriumSolver.EvaluateArchKeystoneMergeAndHeyman(
                pieces, mortars, curesOk, keystoneIndex: 4,
                leftAbutmentIslandId: 10, rightAbutmentIslandId: 10,
                archSpanMeters: 4.0f, archRiseMeters: 1.5f, availableAbutmentOrTieCapacityN: 500f,
                hasKeystoneLocked: true);
            Assert.That(failReport.IsSelfSupporting, Is.False);
            Assert.That(failReport.RequiresWarning1500ms, Is.True);
        }
    }
}
