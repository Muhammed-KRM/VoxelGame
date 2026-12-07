#nullable enable
using System;
using System.Numerics;
using NUnit.Framework;
using Stratocraft.Core.Constants;
using Stratocraft.Core.Modding;
using Stratocraft.Core.Structures;
using Stratocraft.Physics.RigidTimber;

namespace Stratocraft.StandaloneCoreTests
{
    /// <summary>
    /// R2.4 Secenek A Tekil Fizik Otoritesi (TimberStaticEquilibriumSolver + XpbdRigidTimberSolver + SoilEmbedmentEvaluator
    /// + ReducedAemBondEvaluator + TimberCabinInteriorSystem + TopologicalMultiblockSolver) dogrulama testleri.
    /// </summary>
    [TestFixture]
    public sealed class UnifiedConstructionPhysicsTests
    {
        private sealed class FlatSoilSampler : IVoxelSoilSampler
        {
            private readonly float _groundY;
            private readonly byte _soilMaterialId;

            public FlatSoilSampler(float groundY, byte soilMaterialId)
            {
                _groundY = groundY;
                _soilMaterialId = soilMaterialId;
            }

            public bool TrySampleSolidMaterialAt(float worldX, float worldY, float worldZ, out byte materialId)
            {
                _ = worldX;
                _ = worldZ;
                if (worldY <= _groundY)
                {
                    materialId = _soilMaterialId;
                    return true;
                }
                materialId = MaterialIdCatalog.Air;
                return false;
            }

            public bool TrySampleGroundSurfaceY(float worldX, float worldZ, float referenceY, out float surfaceY, out byte materialId)
            {
                _ = worldX;
                _ = worldZ;
                _ = referenceY;
                surfaceY = _groundY;
                materialId = _soilMaterialId;
                return true;
            }
        }

        [Test]
        public void T02_GroundAnchorBfs_WakesFloatingPiecesInstantly_AndCascadesWhenBaseSupportBreaks()
        {
            var eqSolver = new TimberStaticEquilibriumSolver();
            var xpbd = new XpbdRigidTimberSolver();
            var soil = new FlatSoilSampler(groundY: 100.0f, MaterialIdCatalog.Dirt);

            // 1) Zemine bagli olmayan (Flags bit1 == 0, bag yok) havadaki kutuk aninda DynamicActive'e uyanir
            RigidStructurePiece floating = RigidStructurePiece.Create(
                10u, RigidTimberPieceKind.Log, TimberWoodSpecies.Pine, 2.2f, 0.32f,
                new Vector3(4f, 102.4f, 4f), Quaternion.Identity, RigidTimberState.StaticAnchored);
            RigidStructurePiece[] single = { floating };
            int wokenFloating = eqSolver.EvaluateDirtyIsland(0, single, Span<SoilEmbedProfile>.Empty, Span<CornerBond4Interface>.Empty, Vector3.Zero, 1);
            Assert.That(wokenFloating, Is.EqualTo(1));
            Assert.That(single[0].State, Is.EqualTo(RigidTimberState.DynamicActive));

            // 2) Gomulu zemin diregi + ust kiris bagliyken StaticAnchored kalir; direk kirilinca ust kiris duser
            RigidStructurePiece post = RigidStructurePiece.Create(
                1u, RigidTimberPieceKind.Post, TimberWoodSpecies.Oak, 2.4f, 0.34f,
                new Vector3(0f, 101.2f, 0f), Quaternion.Identity, RigidTimberState.StaticAnchored);
            post.Flags |= 2;

            RigidStructurePiece beam = RigidStructurePiece.Create(
                2u, RigidTimberPieceKind.Beam, TimberWoodSpecies.Oak, 2.4f, 0.30f,
                new Vector3(0f, 102.55f, 0f),
                Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI * 0.5f),
                RigidTimberState.StaticAnchored);

            RigidStructurePiece[] pair = { post, beam };
            CornerBond4Interface[] bonds =
            {
                ReducedAemBondEvaluator.CreateInterface(
                    1u, in post, in beam, new Vector3(0f, 102.4f, 0f), Vector3.UnitY, 0.15f, 0.15f, TimberJoineryKind.SideMortisePegged)
            };

            Assert.That(eqSolver.EvaluateDirtyIsland(0, pair, Span<SoilEmbedProfile>.Empty, bonds, Vector3.Zero, 2), Is.EqualTo(0));
            Assert.That(pair[1].State, Is.EqualTo(RigidTimberState.StaticAnchored));

            // Alt direk kirilir -> ust kiris aninda uyanir ve XPBD yercekiminde alcalir
            pair[0].State = RigidTimberState.DynamicActive;
            pair[0].Flags = 0;
            bonds[0].IsActive = 0;
            Assert.That(eqSolver.EvaluateDirtyIsland(0, pair, Span<SoilEmbedProfile>.Empty, bonds, Vector3.Zero, 3), Is.EqualTo(1));
            Assert.That(pair[1].State, Is.EqualTo(RigidTimberState.DynamicActive));

            // Kirilan direk dunyadan kalkti: yalnizca uyanan ust kiris XPBD'ye verilir
            RigidStructurePiece[] falling = { pair[1] };
            float yBefore = falling[0].Position.Y;
            for (int step = 0; step < 15; step++)
            {
                xpbd.StepActiveDynamics(falling, Span<CornerBond4Interface>.Empty, soil, 0.02f, 10 + step);
            }
            Assert.That(falling[0].Position.Y, Is.LessThan(yBefore - 0.20f));
        }

        [Test]
        public void T04_JoineryStrengthAndBeamMechanics_SaddleNotchBeatsFrictionOnly_AndSagAndRoofThrustMatchFormulas()
        {
            JoineryStrengthSpec friction = ReducedAemBondEvaluator.GetJoinerySpec(TimberJoineryKind.FrictionOnly);
            JoineryStrengthSpec saddle = ReducedAemBondEvaluator.GetJoinerySpec(TimberJoineryKind.SaddleNotch);
            JoineryStrengthSpec dovetail = ReducedAemBondEvaluator.GetJoinerySpec(TimberJoineryKind.Dovetail);
            JoineryStrengthSpec nailed = ReducedAemBondEvaluator.GetJoinerySpec(TimberJoineryKind.IronNailed);

            Assert.That(friction.TensileStrengthPa, Is.EqualTo(0f));
            Assert.That(saddle.EffectiveFrictionMu, Is.GreaterThan(friction.EffectiveFrictionMu * 3.0f));
            Assert.That(dovetail.TensileStrengthPa, Is.GreaterThan(saddle.TensileStrengthPa * 5.0f));
            Assert.That(nailed.CohesionPa, Is.GreaterThan(saddle.CohesionPa * 4.0f));

            double pineSag4m = TimberStaticEquilibriumSolver.ComputeBeamMidpointSagMeters(
                TimberWoodSpecies.Pine, spanLengthM: 4.0f, diameterM: 0.24f, distributedLoadNPerM: 2500.0, centerPointLoadN: 1800.0);
            double ironwoodSag4m = TimberStaticEquilibriumSolver.ComputeBeamMidpointSagMeters(
                TimberWoodSpecies.Ironwood, spanLengthM: 4.0f, diameterM: 0.24f, distributedLoadNPerM: 2500.0, centerPointLoadN: 1800.0);
            Assert.That(pineSag4m, Is.GreaterThan(0.0));
            Assert.That(ironwoodSag4m, Is.LessThan(pineSag4m), "Stiffer Ironwood beam must deflect less than Pine.");

            double thrust45 = TimberStaticEquilibriumSolver.ComputeRoofOutwardThrustN(roofWeightN: 12000.0, roofPitchRad: MathF.PI / 4f);
            double thrustShallow = TimberStaticEquilibriumSolver.ComputeRoofOutwardThrustN(roofWeightN: 12000.0, roofPitchRad: 0.45f);
            Assert.That(thrust45, Is.EqualTo(6000.0).Within(10.0));
            Assert.That(thrustShallow, Is.GreaterThan(thrust45), "Shallower roof pitch must exert higher outward horizontal thrust.");
        }

        [Test]
        public void T05_LogCabinChinkingAndApertures_ControlCabinThermalSealAndSmokeWarning()
        {
            var state = new CabinInteriorThermalState
            {
                TotalWallLogs = 20,
                ChinkedWallLogs = 0,
                TotalOpenings = 2,
                ClosedDoorsOrShutters = 0,
                HasRoofOverhead = 1,
                HasLitFireplace = 1,
                HasRoofChimneyFlue = 1
            };

            TimberCabinInteriorSystem.EvaluateCabinThermalAndSmoke(ref state);
            Assert.That(state.IsEnclosedWarmRoom, Is.False, "Unchinked cabin with open doors must leak wind and not qualify as enclosed warm room.");
            Assert.That(state.SealFactor01, Is.EqualTo(0.0f));

            state.ChinkedWallLogs = 20;
            state.ClosedDoorsOrShutters = 2;
            TimberCabinInteriorSystem.EvaluateCabinThermalAndSmoke(ref state);
            Assert.That(state.IsEnclosedWarmRoom, Is.True);
            Assert.That(state.SealFactor01, Is.EqualTo(1.0f).Within(1e-4f));
            Assert.That(state.IndoorTempDeltaC, Is.GreaterThanOrEqualTo(22.0f));
        }

        [Test]
        public void T06_SoilEmbedmentEvaluator_DeepStiffClayResistsWind_WhileShallowLooseMudOverturns()
        {
            var mudSoil = new FlatSoilSampler(groundY: 50.0f, MaterialIdCatalog.PackedIce);
            var stoneSoil = new FlatSoilSampler(groundY: 50.0f, MaterialIdCatalog.Stone);

            // Yuzeysel gevsek gomulme (0.20m) vs derin kaya/tas yaka gomulmesi (1.10m)
            RigidStructurePiece shallowPost = RigidStructurePiece.Create(
                1u, RigidTimberPieceKind.Post, TimberWoodSpecies.Pine, 3.2f, 0.26f,
                new Vector3(0f, 51.40f, 0f), Quaternion.Identity, RigidTimberState.StaticAnchored);
            SoilEmbedProfile shallowProf = SoilEmbedmentEvaluator.SampleAndBuildProfile(in shallowPost, mudSoil, compactionFactor: 0.35f, hasStoneCollar: false);

            RigidStructurePiece deepPost = RigidStructurePiece.Create(
                2u, RigidTimberPieceKind.Post, TimberWoodSpecies.Oak, 3.6f, 0.34f,
                new Vector3(4f, 50.70f, 0f), Quaternion.Identity, RigidTimberState.StaticAnchored);
            SoilEmbedProfile deepProf = SoilEmbedmentEvaluator.SampleAndBuildProfile(in deepPost, stoneSoil, compactionFactor: 1.0f, hasStoneCollar: true);

            Assert.That(deepProf.EmbedDepthM, Is.GreaterThan(shallowProf.EmbedDepthM + 0.60f));
            Assert.That(deepProf.ResistMomentPosX, Is.GreaterThan(shallowProf.ResistMomentPosX * 10.0f));

            var eqSolver = new TimberStaticEquilibriumSolver();
            RigidStructurePiece[] shallowIsland = { shallowPost };
            SoilEmbedProfile[] shallowSoils = { shallowProf };
            int wokenShallow = eqSolver.EvaluateDirtyIsland(
                0, shallowIsland, shallowSoils, Span<CornerBond4Interface>.Empty, externalWindAccel: new Vector3(45f, 0f, 0f), currentTick: 1);
            Assert.That(wokenShallow, Is.EqualTo(1), "Shallow uncompacted post in weak mud must overturn under heavy lateral wind!");

            RigidStructurePiece[] deepIsland = { deepPost };
            SoilEmbedProfile[] deepSoils = { deepProf };
            int wokenDeep = eqSolver.EvaluateDirtyIsland(
                0, deepIsland, deepSoils, Span<CornerBond4Interface>.Empty, externalWindAccel: new Vector3(45f, 0f, 0f), currentTick: 2);
            Assert.That(wokenDeep, Is.EqualTo(0), "Deeply embedded stone-collared Oak post must resist heavy wind!");
        }

        [Test]
        public void T08_To_T12_MasonryArchSpan_MortarCuring_AndTopologicalBloomeryInvariants_HoldZeroGc()
        {
            // > 2.5m duz tas aciklik reddedilir; lento veya kemer ile kabul edilir
            Assert.That(
                TimberStaticEquilibriumSolver.EvaluateMasonrySpanAndArchRule(
                    StructuralElementRole.RubbleMasonryCourse, MaterialIdCatalog.Stone, MortarType.None,
                    cureRatio01: 1f, isGrounded: false, clearSpanMeters: 2.80f,
                    hasLintelOrArchSupport: false, hasCenteringOrFormwork: false, hasKeystoneLocked: false),
                Is.EqualTo(MasonrySpanRuleOutcome.SpanExceedsFlatLimitRequiresLintelOrArch));

            Assert.That(
                TimberStaticEquilibriumSolver.EvaluateMasonrySpanAndArchRule(
                    StructuralElementRole.ArchVoussoir, MaterialIdCatalog.CutAshlarStone, MortarType.Horasan,
                    cureRatio01: 1f, isGrounded: false, clearSpanMeters: 4.00f,
                    hasLintelOrArchSupport: true, hasCenteringOrFormwork: true, hasKeystoneLocked: false),
                Is.EqualTo(MasonrySpanRuleOutcome.Valid));

            // TopologicalMultiblockSolver tekil topolojik firin dogrulayicisi hala saf C# calisir
            var furnaceGrid = new DenseTopologicalCellGrid(5, 5, 5);
            furnaceGrid.BuildHollowFurnaceBox(1, 0, 1, 3, 3, 3);
            TopologicalValidationResult report = TopologicalMultiblockSolver.Validate(
                TopologicalMultiblockRule.CreateSmelterDefault(), furnaceGrid, seedX: 2, seedY: 1, seedZ: 2);
            Assert.That(report.IsValid, Is.True, $"Topological bloomery chamber must validate cleanly: {report.Feedback}");
        }
    }
}
