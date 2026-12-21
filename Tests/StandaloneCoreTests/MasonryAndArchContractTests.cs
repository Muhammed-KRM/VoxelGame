#nullable enable
using System;
using System.Collections.Generic;
using System.Numerics;
using NUnit.Framework;
using Stratocraft.Core.Construction;
using Stratocraft.Core.Constants;
using Stratocraft.Core.Structures;
using Stratocraft.Physics.RigidTimber;

namespace Stratocraft.StandaloneCoreTests
{
    /// <summary>
    /// Faz 3.3 (Paket 3B) Sozlesme Testleri:
    /// - Islak harc (&gt;= 3 sira) ust uste binince WetMortarStackOverload ile ezilme/cokme
    /// - Acik yagmurda Kirec (Lime) harcinin yikanmasi, Horasan harcinin yagmura bagisik olmasi ve -3 C altinda don hasari
    /// - Heyman kemer kurali: kilit tasi olmadan erken kalip sokumunde cokme; kilit tasi + kurlu harc + gergi/yan ayak ile ayakta kalma; yetersiz yan ayakta yatay itkiyle acilip cokme
    /// - MasonryPlanEmitter: &gt;= 0.60m temel hendegi, sasirtmali RunningBond duvar siralari, genis aciklikta WoodenArchCentering + ArchVoussoir + ArchKeystone uretimi ve 0-GC analiz uyumu
    /// </summary>
    [TestFixture]
    public sealed class MasonryAndArchContractTests
    {
        [Test]
        public void WetMortar_UncuredCourseLimits_RespectMortarType_R75()
        {
            // 1) R7.5 gercekci harc sinirlari: CobMud >= 2, Clay >= 6, Lime/Horasan/Portland >= 13
            MasonrySpanRuleOutcome lime12Courses = TimberStaticEquilibriumSolver.EvaluateMasonrySpanAndArchRule(
                StructuralElementRole.AshlarMasonryWall,
                MaterialIdCatalog.CutAshlarStone,
                MortarType.Lime,
                cureRatio01: 0.05f,
                isGrounded: false,
                clearSpanMeters: 0.80f,
                hasLintelOrArchSupport: true,
                hasCenteringOrFormwork: false,
                hasKeystoneLocked: false,
                stackedUncuredCourses: 12);
            Assert.That(lime12Courses, Is.EqualTo(MasonrySpanRuleOutcome.Valid));

            MasonrySpanRuleOutcome lime13Courses = TimberStaticEquilibriumSolver.EvaluateMasonrySpanAndArchRule(
                StructuralElementRole.AshlarMasonryWall,
                MaterialIdCatalog.CutAshlarStone,
                MortarType.Lime,
                cureRatio01: 0.05f,
                isGrounded: false,
                clearSpanMeters: 0.80f,
                hasLintelOrArchSupport: true,
                hasCenteringOrFormwork: false,
                hasKeystoneLocked: false,
                stackedUncuredCourses: 13);
            Assert.That(lime13Courses, Is.EqualTo(MasonrySpanRuleOutcome.WetMortarStackOverload));

            MasonryStabilityOutcome stability13 = TimberStaticEquilibriumSolver.EvaluateMasonryPieceStability(
                StructuralElementRole.AshlarMasonryWall,
                MaterialIdCatalog.CutAshlarStone,
                MortarType.Lime,
                cureRatio01: 0.05f,
                isGroundAnchored: false,
                accumulatedLoadN: 3000f,
                bearingAreaM2: 0.28f,
                clearSpanMeters: 0.80f,
                hasLintelOrArchSupport: true,
                hasCenteringOrFormwork: false,
                hasKeystoneLocked: false,
                stackedUncuredCourses: 13);
            Assert.That(stability13, Is.EqualTo(MasonryStabilityOutcome.WetMortarStackOverload));

            // 2) Gercek EvaluateDirtyIslandWithSnow ada cozucusu uzerinden: 3 islak Lime sirasi AYAKTA kalir, 2 islak CobMud sirasi COKER!
            var solver = new TimberStaticEquilibriumSolver();
            var c0 = RigidStructurePiece.Create(1u, RigidTimberPieceKind.MasonryBlock, TimberWoodSpecies.Oak, 0.80f, 0.33f, new Vector3(0f, 0.165f, 0f), Quaternion.Identity, RigidTimberState.StaticAnchored, TimberJoineryKind.MortarBonded);
            c0.Flags |= 2;
            c0.HalfExtents = new Vector3(0.18f, 0.40f, 0.165f);
            c0.MassKg = 240f;

            var c1 = RigidStructurePiece.Create(2u, RigidTimberPieceKind.MasonryBlock, TimberWoodSpecies.Oak, 0.80f, 0.33f, new Vector3(0f, 0.495f, 0f), Quaternion.Identity, RigidTimberState.StaticAnchored, TimberJoineryKind.MortarBonded);
            c1.HalfExtents = new Vector3(0.18f, 0.40f, 0.165f);
            c1.MassKg = 240f;

            var c2 = RigidStructurePiece.Create(3u, RigidTimberPieceKind.MasonryBlock, TimberWoodSpecies.Oak, 0.80f, 0.33f, new Vector3(0f, 0.825f, 0f), Quaternion.Identity, RigidTimberState.StaticAnchored, TimberJoineryKind.MortarBonded);
            c2.HalfExtents = new Vector3(0.18f, 0.40f, 0.165f);
            c2.MassKg = 240f;

            RigidStructurePiece[] limePieces = { c0, c1, c2 };
            CornerBond4Interface[] limeBonds =
            {
                ReducedAemBondEvaluator.CreateInterface(1u, in c0, in c1, new Vector3(0f, 0.33f, 0f), Vector3.UnitY, 0.18f, 0.18f, TimberJoineryKind.MortarBonded),
                ReducedAemBondEvaluator.CreateInterface(2u, in c1, in c2, new Vector3(0f, 0.66f, 0f), Vector3.UnitY, 0.18f, 0.18f, TimberJoineryKind.MortarBonded)
            };

            byte[] mats = { MaterialIdCatalog.CutAshlarStone, MaterialIdCatalog.CutAshlarStone, MaterialIdCatalog.CutAshlarStone };
            byte[] roles = { (byte)StructuralElementRole.AshlarMasonryWall, (byte)StructuralElementRole.AshlarMasonryWall, (byte)StructuralElementRole.AshlarMasonryWall };
            byte[] limeMortars = { (byte)MortarType.Lime, (byte)MortarType.Lime, (byte)MortarType.Lime };
            float[] cures = { 0.05f, 0.05f, 0.05f };
            byte[] tempFlags = { 0, 0, 0 };

            int limeWoken = solver.EvaluateDirtyIslandWithSnow(
                0, limePieces, Span<SoilEmbedProfile>.Empty, limeBonds, Vector3.Zero, 10L, 0f,
                mats, roles, limeMortars, cures, tempFlags);
            Assert.That(limeWoken, Is.EqualTo(0), "3 uncured Lime courses must remain standing under R7.5 rules.");
            Assert.That(limePieces[2].State, Is.EqualTo(RigidTimberState.StaticAnchored));

            RigidStructurePiece[] cobPieces = { c0, c1, c2 };
            CornerBond4Interface[] cobBonds =
            {
                ReducedAemBondEvaluator.CreateInterface(1u, in c0, in c1, new Vector3(0f, 0.33f, 0f), Vector3.UnitY, 0.18f, 0.18f, TimberJoineryKind.MortarBonded),
                ReducedAemBondEvaluator.CreateInterface(2u, in c1, in c2, new Vector3(0f, 0.66f, 0f), Vector3.UnitY, 0.18f, 0.18f, TimberJoineryKind.MortarBonded)
            };
            byte[] cobMortars = { (byte)MortarType.CobMud, (byte)MortarType.CobMud, (byte)MortarType.CobMud };
            int cobWoken = solver.EvaluateDirtyIslandWithSnow(
                0, cobPieces, Span<SoilEmbedProfile>.Empty, cobBonds, Vector3.Zero, 10L, 0f,
                mats, roles, cobMortars, cures, tempFlags);
            Assert.That(cobWoken, Is.GreaterThanOrEqualTo(1), "2+ uncured CobMud courses must collapse with WetMortarStackOverload.");
            Assert.That(cobPieces[1].State, Is.EqualTo(RigidTimberState.DynamicActive));
        }

        [Test]
        public void MortarCuring_RainWashesLimeMortar_WhileHorasanIsRainImmune_AndFrostDamagesBelowMinus3C()
        {
            // 1) Acik siddetli yagmurda taze Kirec (Lime) harci yikanir ve kur orani duser
            float initialLime = 0.25f;
            float limeAfterRain = TimberStaticEquilibriumSolver.StepMortarCuringDetailed(
                MortarType.Lime,
                initialLime,
                deltaTimeSeconds: 60f,
                rainIntensity01: 0.85f,
                isRainSheltered: false,
                ambientTempCelsius: 16f,
                isCreativeMode: false,
                out bool limeWashed,
                out bool limeFrozeWarm);

            Assert.That(limeWashed, Is.True, "Open rain must wash fresh lime mortar.");
            Assert.That(limeFrozeWarm, Is.False);
            Assert.That(limeAfterRain, Is.LessThan(initialLime), "Open heavy rain washout must degrade fresh lime cure ratio.");

            // 2) Horasan (puzolanik hidrolik harc) ayni acik yagmurda %100 bagisiktir ve normal priz alir
            float horasanAfterRain = TimberStaticEquilibriumSolver.StepMortarCuringDetailed(
                MortarType.Horasan,
                0.0f,
                deltaTimeSeconds: 180f,
                rainIntensity01: 1.0f,
                isRainSheltered: false,
                ambientTempCelsius: 16f,
                isCreativeMode: false,
                out bool horasanWashed,
                out bool horasanFrozeWarm);

            Assert.That(horasanWashed, Is.False, "Horasan mortar must be immune to open rain washout.");
            Assert.That(horasanFrozeWarm, Is.False);
            Assert.That(horasanAfterRain, Is.EqualTo(MortarConstants.WetCureThreshold).Within(1e-3f));

            // 3) -3 C altinda don hasari (Lime catlar, Horasan bagisik)
            float limeFrost = TimberStaticEquilibriumSolver.StepMortarCuringDetailed(
                MortarType.Lime,
                0.15f,
                deltaTimeSeconds: 30f,
                rainIntensity01: 0f,
                isRainSheltered: true,
                ambientTempCelsius: -6.0f,
                isCreativeMode: false,
                out _,
                out bool limeFrostCracked);
            Assert.That(limeFrostCracked, Is.True, "Fresh lime mortar below -3C must suffer frost cracking.");
            Assert.That(limeFrost, Is.LessThan(0.20f));

            _ = TimberStaticEquilibriumSolver.StepMortarCuringDetailed(
                MortarType.Horasan,
                0.15f,
                deltaTimeSeconds: 30f,
                rainIntensity01: 0f,
                isRainSheltered: true,
                ambientTempCelsius: -6.0f,
                isCreativeMode: false,
                out _,
                out bool horasanFrostCracked);
            Assert.That(horasanFrostCracked, Is.False);
        }

        [Test]
        public void HeymanArch_EarlyCenteringStripWithoutKeystoneCollapses_LockedKeystoneAndCuredMortarHolds()
        {
            var solver = new TimberStaticEquilibriumSolver();

            // A) Kalip (WoodenArchCentering) varken kilit tasisiz kemer durur; kalip erken sokulunce coker!
            Assert.That(
                TimberStaticEquilibriumSolver.CanStripArchOrFormworkSafely(
                    MortarType.Horasan, cureRatio01: 1.0f, isArchCentering: true, hasKeystoneLocked: false),
                Is.False);
            Assert.That(
                TimberStaticEquilibriumSolver.CanStripArchOrFormworkSafely(
                    MortarType.Horasan, cureRatio01: 1.0f, isArchCentering: true, hasKeystoneLocked: true),
                Is.True);

            var pierL = RigidStructurePiece.Create(10u, RigidTimberPieceKind.MasonryBlock, TimberWoodSpecies.Oak, 0.80f, 0.36f, new Vector3(-1.4f, 1.0f, 0f), Quaternion.Identity, RigidTimberState.StaticAnchored, TimberJoineryKind.MortarBonded);
            pierL.Flags |= 2;
            pierL.MassKg = 1200f;

            var pierR = RigidStructurePiece.Create(11u, RigidTimberPieceKind.MasonryBlock, TimberWoodSpecies.Oak, 0.80f, 0.36f, new Vector3(1.4f, 1.0f, 0f), Quaternion.Identity, RigidTimberState.StaticAnchored, TimberJoineryKind.MortarBonded);
            pierR.Flags |= 2;
            pierR.MassKg = 1200f;

            var centering = RigidStructurePiece.Create(12u, RigidTimberPieceKind.FormworkPanel, TimberWoodSpecies.Pine, 2.40f, 0.14f, new Vector3(0f, 1.95f, 0f), Quaternion.Identity, RigidTimberState.StaticAnchored, TimberJoineryKind.IronNailed);
            centering.MassKg = 45f;

            var vL = RigidStructurePiece.Create(13u, RigidTimberPieceKind.ArchVoussoir, TimberWoodSpecies.Oak, 0.70f, 0.33f, new Vector3(-0.7f, 2.25f, 0f), Quaternion.Identity, RigidTimberState.StaticAnchored, TimberJoineryKind.MortarBonded);
            vL.MassKg = 260f;
            var vR = RigidStructurePiece.Create(14u, RigidTimberPieceKind.ArchVoussoir, TimberWoodSpecies.Oak, 0.70f, 0.33f, new Vector3(0.7f, 2.25f, 0f), Quaternion.Identity, RigidTimberState.StaticAnchored, TimberJoineryKind.MortarBonded);
            vR.MassKg = 260f;

            RigidStructurePiece[] archNoKey = { pierL, pierR, centering, vL, vR };
            CornerBond4Interface[] archNoKeyBonds =
            {
                ReducedAemBondEvaluator.CreateInterface(1u, in pierL, in centering, new Vector3(-1.1f, 1.95f, 0f), Vector3.UnitY, 0.18f, 0.18f, TimberJoineryKind.IronNailed),
                ReducedAemBondEvaluator.CreateInterface(2u, in pierR, in centering, new Vector3(1.1f, 1.95f, 0f), Vector3.UnitY, 0.18f, 0.18f, TimberJoineryKind.IronNailed),
                ReducedAemBondEvaluator.CreateInterface(3u, in pierL, in vL, new Vector3(-1.05f, 2.0f, 0f), Vector3.UnitY, 0.18f, 0.18f, TimberJoineryKind.MortarBonded),
                ReducedAemBondEvaluator.CreateInterface(4u, in pierR, in vR, new Vector3(1.05f, 2.0f, 0f), Vector3.UnitY, 0.18f, 0.18f, TimberJoineryKind.MortarBonded),
                ReducedAemBondEvaluator.CreateInterface(5u, in centering, in vL, new Vector3(-0.7f, 2.05f, 0f), Vector3.UnitY, 0.18f, 0.18f, TimberJoineryKind.FrictionOnly),
                ReducedAemBondEvaluator.CreateInterface(6u, in centering, in vR, new Vector3(0.7f, 2.05f, 0f), Vector3.UnitY, 0.18f, 0.18f, TimberJoineryKind.FrictionOnly)
            };
            byte[] matsA = { MaterialIdCatalog.CutAshlarStone, MaterialIdCatalog.CutAshlarStone, MaterialIdCatalog.OakWood, MaterialIdCatalog.CutAshlarStone, MaterialIdCatalog.CutAshlarStone };
            byte[] rolesA = { (byte)StructuralElementRole.AshlarMasonryWall, (byte)StructuralElementRole.AshlarMasonryWall, (byte)StructuralElementRole.WoodenArchCentering, (byte)StructuralElementRole.ArchVoussoir, (byte)StructuralElementRole.ArchVoussoir };
            byte[] mortarsA = { (byte)MortarType.Horasan, (byte)MortarType.Horasan, (byte)MortarType.None, (byte)MortarType.Horasan, (byte)MortarType.Horasan };
            float[] curesA = { 1f, 1f, 1f, 1f, 1f };
            byte[] tFlagsA = { 0, 0, (byte)(TemporarySupportFlags.TemporarySupport | TemporarySupportFlags.ArchCentering), 0, 0 };

            int wokenWithCentering = solver.EvaluateDirtyIslandWithSnow(
                0, archNoKey, Span<SoilEmbedProfile>.Empty, archNoKeyBonds, Vector3.Zero, 1L, 0f,
                matsA, rolesA, mortarsA, curesA, tFlagsA);
            Assert.That(wokenWithCentering, Is.EqualTo(0), "ArchVoussoirs supported by WoodenArchCentering must stand before keystone.");

            // Kalibi kilit tasi olmadan erken sok!
            archNoKey[2].State = RigidTimberState.DynamicActive;
            archNoKeyBonds[0].IsActive = 0;
            archNoKeyBonds[1].IsActive = 0;
            archNoKeyBonds[4].IsActive = 0;
            archNoKeyBonds[5].IsActive = 0;

            int wokenAfterEarlyStrip = solver.EvaluateDirtyIslandWithSnow(
                0, archNoKey, Span<SoilEmbedProfile>.Empty, archNoKeyBonds, Vector3.Zero, 2L, 0f,
                matsA, rolesA, mortarsA, curesA, tFlagsA);
            Assert.That(wokenAfterEarlyStrip, Is.GreaterThanOrEqualTo(2), "Stripping centering without keystone must collapse arch voussoirs.");
            Assert.That(archNoKey[3].State, Is.EqualTo(RigidTimberState.DynamicActive));
            Assert.That(archNoKey[4].State, Is.EqualTo(RigidTimberState.DynamicActive));

            // B) Kilit tasi (ArchKeystone) + kurlu harc + demir gergi / guclu yan ayak ile kalipsiz %100 ayakta kalir
            var keystone = RigidStructurePiece.Create(15u, RigidTimberPieceKind.ArchKeystone, TimberWoodSpecies.Oak, 0.55f, 0.36f, new Vector3(0f, 2.55f, 0f), Quaternion.Identity, RigidTimberState.StaticAnchored, TimberJoineryKind.KeystoneLock);
            keystone.MassKg = 280f;
            var tieRod = RigidStructurePiece.Create(16u, RigidTimberPieceKind.TieBeam, TimberWoodSpecies.Ironwood, 2.80f, 0.12f, new Vector3(0f, 1.90f, 0f), Quaternion.Identity, RigidTimberState.StaticAnchored, TimberJoineryKind.SteelTorqueBolt);
            tieRod.MassKg = 80f;

            var vL2 = RigidStructurePiece.Create(13u, RigidTimberPieceKind.ArchVoussoir, TimberWoodSpecies.Oak, 0.70f, 0.33f, new Vector3(-0.7f, 2.25f, 0f), Quaternion.Identity, RigidTimberState.StaticAnchored, TimberJoineryKind.MortarBonded);
            vL2.MassKg = 260f;
            var vR2 = RigidStructurePiece.Create(14u, RigidTimberPieceKind.ArchVoussoir, TimberWoodSpecies.Oak, 0.70f, 0.33f, new Vector3(0.7f, 2.25f, 0f), Quaternion.Identity, RigidTimberState.StaticAnchored, TimberJoineryKind.MortarBonded);
            vR2.MassKg = 260f;

            RigidStructurePiece[] lockedArch = { pierL, pierR, vL2, vR2, keystone, tieRod };
            CornerBond4Interface[] lockedBonds =
            {
                ReducedAemBondEvaluator.CreateInterface(10u, in pierL, in vL2, new Vector3(-1.05f, 2.0f, 0f), Vector3.UnitY, 0.18f, 0.18f, TimberJoineryKind.MortarBonded),
                ReducedAemBondEvaluator.CreateInterface(11u, in pierR, in vR2, new Vector3(1.05f, 2.0f, 0f), Vector3.UnitY, 0.18f, 0.18f, TimberJoineryKind.MortarBonded),
                ReducedAemBondEvaluator.CreateInterface(12u, in vL2, in keystone, new Vector3(-0.35f, 2.45f, 0f), Vector3.UnitY, 0.18f, 0.18f, TimberJoineryKind.KeystoneLock),
                ReducedAemBondEvaluator.CreateInterface(13u, in vR2, in keystone, new Vector3(0.35f, 2.45f, 0f), Vector3.UnitY, 0.18f, 0.18f, TimberJoineryKind.KeystoneLock),
                ReducedAemBondEvaluator.CreateInterface(14u, in pierL, in tieRod, new Vector3(-1.4f, 1.90f, 0f), Vector3.UnitX, 0.12f, 0.12f, TimberJoineryKind.SteelTorqueBolt),
                ReducedAemBondEvaluator.CreateInterface(15u, in pierR, in tieRod, new Vector3(1.4f, 1.90f, 0f), Vector3.UnitX, 0.12f, 0.12f, TimberJoineryKind.SteelTorqueBolt)
            };
            byte[] matsB = { MaterialIdCatalog.CutAshlarStone, MaterialIdCatalog.CutAshlarStone, MaterialIdCatalog.CutAshlarStone, MaterialIdCatalog.CutAshlarStone, MaterialIdCatalog.CutAshlarStone, MaterialIdCatalog.IronTieBeamBlock };
            byte[] rolesB = { (byte)StructuralElementRole.AshlarMasonryWall, (byte)StructuralElementRole.AshlarMasonryWall, (byte)StructuralElementRole.ArchVoussoir, (byte)StructuralElementRole.ArchVoussoir, (byte)StructuralElementRole.ArchKeystone, (byte)StructuralElementRole.IronTieRod };
            byte[] mortarsB = { (byte)MortarType.Horasan, (byte)MortarType.Horasan, (byte)MortarType.Horasan, (byte)MortarType.Horasan, (byte)MortarType.Horasan, (byte)MortarType.None };
            float[] curesB = { 1f, 1f, 1f, 1f, 1f, 1f };
            byte[] tFlagsB = { 0, 0, 0, 0, 0, 0 };

            int wokenLocked = solver.EvaluateDirtyIslandWithSnow(
                0, lockedArch, Span<SoilEmbedProfile>.Empty, lockedBonds, Vector3.Zero, 3L, 0f,
                matsB, rolesB, mortarsB, curesB, tFlagsB);
            Assert.That(wokenLocked, Is.EqualTo(0), "Keystone-locked arch with cured mortar and tie rod must hold without centering.");

            // C) Heyman yatay itki (H = W_tot * L / (8 * f)) yan ayak kapasitesini asarsa kemer yanlara acilip coker
            Assert.That(
                TimberStaticEquilibriumSolver.EvaluateHeymanArchThrustRule(
                    totalArchLoadN: 20_000f,
                    archSpanMeters: 4.0f,
                    archRiseMeters: 0.50f,
                    availableAbutmentOrTieCapacityN: 10_000f,
                    out float thrustN),
                Is.False);
            Assert.That(thrustN, Is.EqualTo(20_000f).Within(1.0f));
        }

        [Test]
        public void MasonryPlanEmitter_EmitsDeepFoundationStaggeredWallCourses_AndArchElementsOnWideOpening()
        {
            var graph = new ModularBuildingPlanGraph();
            var flat = new FlatTerrainProbeSource(10.0f);

            // 2x2 (3.20m x 3.20m) 2-katli yigma kagir tas/tugla bina + genis kemer portali (WideArchPortal > 2.20m)
            Assert.That(graph.TryAddRoomRectFullHeightToStory(1, new CellCoord(0, 0), new CellCoord(1, 1), in flat), Is.True);
            Assert.That(graph.TrySetBuildingSchool(BuildingSchoolPlanKind.StoneMasonry), Is.True);
            graph.AutoEnsureStairwellsForAllStories();

            int wideBayId = -1;
            for (int i = 0; i < graph.WallBays.Count; i++)
            {
                if (graph.WallBays[i].StoryIndex == 0 && graph.WallBays[i].SpanM >= 2.80f)
                {
                    wideBayId = graph.WallBays[i].BayId;
                    break;
                }
            }
            Assert.That(wideBayId, Is.GreaterThan(0));
            Assert.That(graph.TrySetWallOpening(wideBayId, WallOpeningKind.DoubleWindow), Is.True);

            var emitter = new MasonryPlanEmitter();
            var roofSolver = new ModularRoofFramingSolver();
            var roofResult = new ModularRoofFramingResult();
            var elements = new List<PlanElementEmit>(512);
            var zones = new List<PlanCoverageZoneSpec>(32);
            var openings = new List<PlanOpeningEmit>(16);
            var macroVolumes = new List<PlannerMacroVolume>(256);
            var dagEmits = new List<StructuredPlanEmit>(512);
            var dagEdges = new List<DagEdgePair>(1024);
            var dag = new BlueprintDependencyDag(2048, 4096);

            emitter.EmitModular(graph, roofSolver, roofResult, elements, zones, openings, macroVolumes, dagEmits, dagEdges);
            Assert.That(emitter.School, Is.EqualTo(BuildingSchoolPlanKind.StoneMasonry));
            Assert.That(elements.Count, Is.GreaterThan(0));
            Assert.That(MasonryPlanEmitter.WallThicknessM, Is.GreaterThanOrEqualTo(0.39f));

            // 1) >= 0.60m derin temel hendegi (L0_FoundationPit), 0 duvar kose diregi & IsGrounded taban sirasi
            int perimeterPostCount = 0;
            int deepPitCount = 0;
            int groundedCourseBlockCount = 0;
            int upperCourseBlockCount = 0;
            int centeringCount = 0;
            int curvedVoussoirCount = 0;
            int keystoneCount = 0;

            float? solidBayCourse0FirstBlockCenterX = null;
            float? solidBayCourse1FirstBlockCenterX = null;
            int solidBayId = -1;
            for (int i = 0; i < graph.WallBays.Count; i++)
            {
                if (graph.WallBays[i].StoryIndex == 0 && graph.WallBays[i].BayId != wideBayId)
                {
                    solidBayId = graph.WallBays[i].BayId;
                    break;
                }
            }

            for (int i = 0; i < dagEmits.Count; i++)
            {
                StructuredPlanEmit d = dagEmits[i];
                if (d.Layer == DagLayer.L0_FoundationPit)
                {
                    deepPitCount++;
                    Assert.That(d.PlannedEmbedDepthM, Is.GreaterThanOrEqualTo(0.60f), "StoneMasonry trench pit must be >= 0.60m deep.");
                    Assert.That(d.PrimaryTool, Is.EqualTo(DagRequiredTool.Shovel));
                }

                if (d.BlueprintNodeIndex < 0) continue;
                PlanElementEmit el = elements[d.BlueprintNodeIndex];
                if (el.Kind == PlanElementKind.Post) perimeterPostCount++;

                if (el.Kind == PlanElementKind.MasonryWallBlock && el.Stage == PlanBuildStage.Stage2_Walls)
                {
                    Assert.That(d.PrimaryTool, Is.EqualTo(DagRequiredTool.MasonryBlockAndMortar));
                    if (el.StoryIndex == 0 && d.CourseIndex == 0)
                    {
                        Assert.That(el.IsGrounded, Is.True, "Ground-story masonry footing course must be IsGrounded.");
                        groundedCourseBlockCount++;
                    }
                    else if (el.StoryIndex > 0 || d.CourseIndex > 0)
                    {
                        Assert.That(el.IsGrounded, Is.False);
                        upperCourseBlockCount++;
                    }

                    if (el.WallBayId == solidBayId)
                    {
                        float proj = MathF.Abs(el.Position.X) + MathF.Abs(el.Position.Z);
                        if (d.CourseIndex == 0 && (!solidBayCourse0FirstBlockCenterX.HasValue || proj < solidBayCourse0FirstBlockCenterX.Value))
                            solidBayCourse0FirstBlockCenterX = proj;
                        if (d.CourseIndex == 1 && (!solidBayCourse1FirstBlockCenterX.HasValue || proj < solidBayCourse1FirstBlockCenterX.Value))
                            solidBayCourse1FirstBlockCenterX = proj;
                    }
                }
                else if (el.WallBayId == wideBayId && el.Kind == PlanElementKind.ArchCenteringFrame && el.Stage == PlanBuildStage.Stage2_Walls)
                {
                    Assert.That(d.PrimaryTool, Is.EqualTo(DagRequiredTool.ArchCenteringKit));
                    Assert.That(el.IsGrounded, Is.False);
                    centeringCount++;
                }
                else if (el.WallBayId == wideBayId && el.Kind == PlanElementKind.ArchVoussoirStone && el.Stage == PlanBuildStage.Stage2_Walls)
                {
                    Assert.That(d.PrimaryTool, Is.EqualTo(DagRequiredTool.MasonryBlockAndMortar));
                    Vector3 axisY = Vector3.Transform(Vector3.UnitY, el.Rotation);
                    if (MathF.Abs(axisY.Y) > 0.12f) curvedVoussoirCount++;
                }
                else if (el.WallBayId == wideBayId && el.Kind == PlanElementKind.ArchKeystone && el.Stage == PlanBuildStage.Stage2_Walls)
                {
                    Assert.That(d.PrimaryTool, Is.EqualTo(DagRequiredTool.MasonryBlockAndMortar));
                    keystoneCount++;
                }
            }

            Assert.That(perimeterPostCount, Is.EqualTo(0), "StoneMasonry must emit ZERO perimeter/corner PlanElementKind.Post.");
            Assert.That(deepPitCount, Is.GreaterThanOrEqualTo(4));
            Assert.That(groundedCourseBlockCount, Is.GreaterThanOrEqualTo(4));
            Assert.That(upperCourseBlockCount, Is.GreaterThan(0));
            Assert.That(centeringCount, Is.GreaterThanOrEqualTo(1), "Wide opening (>1.60m / >2.20m) must emit ArchCenteringFrame.");
            Assert.That(curvedVoussoirCount, Is.GreaterThanOrEqualTo(4), "Wide opening must emit curved ArchVoussoirStone blocks.");
            Assert.That(keystoneCount, Is.EqualTo(1), "Wide opening arch must emit central ArchKeystone.");
            Assert.That(solidBayCourse0FirstBlockCenterX.HasValue && solidBayCourse1FirstBlockCenterX.HasValue, Is.True);
            Assert.That(MathF.Abs(solidBayCourse1FirstBlockCenterX!.Value - solidBayCourse0FirstBlockCenterX!.Value), Is.GreaterThan(0.10f),
                "RunningBond odd course must be staggered relative to even course.");

            // 2) CSR DAG kurulumu ve TimberBlueprintStructuralAnalyzer (StoneMasonry) dogrulamasi
            dag.BuildFromStructuredEmit(dagEmits.ToArray(), dagEdges.ToArray());
            Assert.That(dag.NodeCount, Is.EqualTo(dagEmits.Count));
            Assert.That(dag.ReadyDigCount, Is.EqualTo(deepPitCount));

            var specs = new BlueprintNodeSpec[elements.Count];
            var evals = new BlueprintNodeEvaluation[elements.Count];
            for (int i = 0; i < elements.Count; i++)
            {
                PlanElementEmit el = elements[i];
                BlueprintPieceKind bpKind = el.Kind switch
                {
                    PlanElementKind.Post or PlanElementKind.MasonryPier => BlueprintPieceKind.Post,
                    PlanElementKind.WallLog or PlanElementKind.MasonryWallBlock => BlueprintPieceKind.WallLog,
                    PlanElementKind.FloorBeam or PlanElementKind.ArchCenteringFrame => BlueprintPieceKind.FloorBeam,
                    PlanElementKind.RidgeOrTieBeam or PlanElementKind.ArchVoussoirStone or PlanElementKind.ArchKeystone => BlueprintPieceKind.RidgeOrTieBeam,
                    PlanElementKind.FloorPlank or PlanElementKind.VerticalLadderHatch => BlueprintPieceKind.FloorDeck,
                    _ => BlueprintPieceKind.RoofSlope
                };
                specs[i] = new BlueprintNodeSpec
                {
                    Id = (uint)(i + 1),
                    Kind = bpKind,
                    Position = el.Position,
                    Rotation = el.Rotation,
                    LengthM = el.LengthM,
                    DiameterM = el.DiameterM,
                    HalfExtents = el.HalfExtents,
                    Species = TimberWoodSpecies.Oak,
                    IsGrounded = el.IsGrounded,
                    PlannedEmbedDepthM = el.IsGrounded ? MasonryPlanEmitter.FoundationTrenchDepthM : 0f
                };
            }

            BlueprintPlanSummary summary = TimberBlueprintStructuralAnalyzer.AnalyzePlan(
                specs, evals, BuildingSchoolPlanKind.StoneMasonry);
            Assert.That(summary.WillStand, Is.True, $"StoneMasonry plan failed: {TimberBlueprintStructuralAnalyzer.FormatLastFailureSummary()}");
            Assert.That(summary.CollapseCount, Is.EqualTo(0), TimberBlueprintStructuralAnalyzer.FormatLastFailureSummary());

            // 3) HousePlanGraph geriye donuk Emit testi
            var legacyGraph = new HousePlanGraph();
            legacyGraph.CreateFromTwoCorners(new Vector2(-2f, -2f), new Vector2(2f, 2f), FootprintPreset.Rectangle4, baseGroundY: 10f);
            legacyGraph.SetStoryCount(1);
            var legacyEls = new List<PlanElementEmit>(128);
            var legacyZones = new List<PlanCoverageZoneSpec>(8);
            var legacyOpens = new List<PlanOpeningEmit>(4);
            emitter.Emit(legacyGraph, legacyEls, legacyZones, legacyOpens);
            Assert.That(legacyEls.Count, Is.GreaterThan(0));
        }
    }
}
