#nullable enable
using System;
using System.IO;
using System.Numerics;
using System.Runtime.CompilerServices;
using NUnit.Framework;
using Stratocraft.Character;
using Stratocraft.Core.Constants;
using Stratocraft.Core.Construction;
using Stratocraft.Core.Logging;
using Stratocraft.Core.Structures;
using Stratocraft.Physics.Concrete;
using Stratocraft.Physics.RigidTimber;

namespace Stratocraft.StandaloneCoreTests
{
    /// <summary>
    /// Faz R7.5 Sistem Geneli Hata Denetimi Regresyon Testleri:
    /// - BUG-1: Pismis tugla / kesme tas islak harc (Lime, Horasan, PortlandConcrete) 7..12 sira guvenli,
    ///   CobMud >= 2, Clay >= 6, Lime/Horasan/Portland >= 13 sira WetMortarStackOverload + 8 sira canli ada cozumu.
    /// - BUG-5: Save/Load v4 tam round-trip sonrasi SlurryPuddles (baslik + 256 hucre), SiteTarpaulinShed,
    ///   SiteBrazier, SiteMaterialPile stoklari ve SiteBom verilerinin canli ViscousConcreteSlurrySystem ve
    ///   SiteStationAndPileRegistry orneklerine sifir bozulma ile geri yuklenmesi + [R7.5-SAVE-RESTORE] tanilama logu.
    /// - BUG-2: Saf C# BlueprintDependencyDag kalici yapi tamamlanma (0 ReadyDig / 0 ReadyBuild / 0 Locked) sozlesmesi.
    /// </summary>
    [TestFixture]
    public sealed class BugFixR75RegressionTests
    {
        private const uint TrailingSidecarSentinel = 0x494E5452u; // 'INTR'

        [Test]
        public void R75_01_Bug1_WetMasonryCourseThresholds_Allow7To12ForLimeHorasanPortland_WhileCobFailsAt2_ClayAt6_AndLimeAt13Plus()
        {
            const float wetCure = 0.05f; // < MortarConstants.WetCureThreshold

            // 1) Lime, Horasan ve PortlandConcrete harcli tugla/tas duvarlar tek vardiyada 7..12 sira guvenle orulur
            MortarType[] structuralMasonryMortars =
            {
                MortarType.Lime,
                MortarType.Horasan,
                MortarType.PortlandConcrete
            };

            foreach (MortarType mortar in structuralMasonryMortars)
            {
                foreach (int courses in new[] { 1, 4, 7, 8, 9, 10, 12 })
                {
                    MasonrySpanRuleOutcome spanOut = TimberStaticEquilibriumSolver.EvaluateMasonrySpanAndArchRule(
                        StructuralElementRole.EnglishBondBrickWall,
                        MaterialIdCatalog.FiredClayBrick,
                        mortar,
                        cureRatio01: wetCure,
                        isGrounded: true,
                        clearSpanMeters: 0.0f,
                        hasLintelOrArchSupport: false,
                        hasCenteringOrFormwork: false,
                        hasKeystoneLocked: false,
                        stackedUncuredCourses: courses);
                    Assert.That(
                        spanOut,
                        Is.EqualTo(MasonrySpanRuleOutcome.Valid),
                        $"mortar={mortar} courses={courses} must remain Valid during wet masonry laying.");

                    MasonryStabilityOutcome stabOut = TimberStaticEquilibriumSolver.EvaluateMasonryPieceStability(
                        StructuralElementRole.EnglishBondBrickWall,
                        MaterialIdCatalog.FiredClayBrick,
                        mortar,
                        cureRatio01: wetCure,
                        isGroundAnchored: true,
                        accumulatedLoadN: courses * 180f,
                        bearingAreaM2: 0.24f,
                        clearSpanMeters: 0.0f,
                        hasLintelOrArchSupport: false,
                        hasCenteringOrFormwork: false,
                        hasKeystoneLocked: false,
                        stackedUncuredCourses: courses);
                    Assert.That(
                        stabOut,
                        Is.EqualTo(MasonryStabilityOutcome.Valid),
                        $"mortar={mortar} courses={courses} stability must remain Valid.");
                }

                foreach (int overloadCourses in new[] { 13, 14, 16 })
                {
                    MasonrySpanRuleOutcome overloadOut = TimberStaticEquilibriumSolver.EvaluateMasonrySpanAndArchRule(
                        StructuralElementRole.EnglishBondBrickWall,
                        MaterialIdCatalog.FiredClayBrick,
                        mortar,
                        cureRatio01: wetCure,
                        isGrounded: true,
                        clearSpanMeters: 0.0f,
                        hasLintelOrArchSupport: false,
                        hasCenteringOrFormwork: false,
                        hasKeystoneLocked: false,
                        stackedUncuredCourses: overloadCourses);
                    Assert.That(
                        overloadOut,
                        Is.EqualTo(MasonrySpanRuleOutcome.WetMortarStackOverload),
                        $"mortar={mortar} courses={overloadCourses} must fail with WetMortarStackOverload.");
                }
            }

            // 2) CobMud (yas kerpic/camur): 1 sira Valid, 2+ sira WetMortarStackOverload
            Assert.That(
                TimberStaticEquilibriumSolver.EvaluateMasonrySpanAndArchRule(
                    StructuralElementRole.CobCurvedWall,
                    MaterialIdCatalog.CobMudBrick,
                    MortarType.CobMud,
                    cureRatio01: wetCure,
                    isGrounded: true,
                    clearSpanMeters: 0f,
                    hasLintelOrArchSupport: false,
                    hasCenteringOrFormwork: false,
                    hasKeystoneLocked: false,
                    stackedUncuredCourses: 1),
                Is.EqualTo(MasonrySpanRuleOutcome.Valid));

            Assert.That(
                TimberStaticEquilibriumSolver.EvaluateMasonrySpanAndArchRule(
                    StructuralElementRole.CobCurvedWall,
                    MaterialIdCatalog.CobMudBrick,
                    MortarType.CobMud,
                    cureRatio01: wetCure,
                    isGrounded: true,
                    clearSpanMeters: 0f,
                    hasLintelOrArchSupport: false,
                    hasCenteringOrFormwork: false,
                    hasKeystoneLocked: false,
                    stackedUncuredCourses: 2),
                Is.EqualTo(MasonrySpanRuleOutcome.WetMortarStackOverload));

            // 3) Clay (yumusak kil harc): 5 sira Valid, 6+ sira WetMortarStackOverload
            Assert.That(
                TimberStaticEquilibriumSolver.EvaluateMasonrySpanAndArchRule(
                    StructuralElementRole.RubbleMasonryCourse,
                    MaterialIdCatalog.Cobblestone,
                    MortarType.Clay,
                    cureRatio01: wetCure,
                    isGrounded: true,
                    clearSpanMeters: 0f,
                    hasLintelOrArchSupport: false,
                    hasCenteringOrFormwork: false,
                    hasKeystoneLocked: false,
                    stackedUncuredCourses: 5),
                Is.EqualTo(MasonrySpanRuleOutcome.Valid));

            Assert.That(
                TimberStaticEquilibriumSolver.EvaluateMasonrySpanAndArchRule(
                    StructuralElementRole.RubbleMasonryCourse,
                    MaterialIdCatalog.Cobblestone,
                    MortarType.Clay,
                    cureRatio01: wetCure,
                    isGrounded: true,
                    clearSpanMeters: 0f,
                    hasLintelOrArchSupport: false,
                    hasCenteringOrFormwork: false,
                    hasKeystoneLocked: false,
                    stackedUncuredCourses: 6),
                Is.EqualTo(MasonrySpanRuleOutcome.WetMortarStackOverload));
        }

        [Test]
        public void R75_02_Bug1_LiveSolver_8CourseUncuredLimeBrickWall_StandsWithZeroCollapse()
        {
            const int courseCount = 8;
            const float brickLenM = 0.50f;
            const float brickHeightM = 0.14f;
            const float brickHalfY = brickHeightM * 0.5f;

            var pieces = new RigidStructurePiece[courseCount];
            var bonds = new CornerBond4Interface[courseCount - 1];
            var matIds = new byte[courseCount];
            var roles = new byte[courseCount];
            var mortars = new byte[courseCount];
            var cures = new float[courseCount];
            var tempFlags = new byte[courseCount];

            for (int c = 0; c < courseCount; c++)
            {
                uint pid = (uint)(100 + c);
                float centerY = brickHalfY + c * brickHeightM;
                var piece = RigidStructurePiece.Create(
                    pid,
                    RigidTimberPieceKind.MasonryBlock,
                    TimberWoodSpecies.Oak,
                    brickLenM,
                    brickHeightM,
                    new Vector3(0f, centerY, 0f),
                    Quaternion.Identity,
                    RigidTimberState.StaticAnchored,
                    TimberJoineryKind.MortarBonded);
                piece.IslandId = 0;
                piece.HalfExtents = new Vector3(brickLenM * 0.5f, brickHalfY, 0.12f);
                piece.MassKg = 32f;
                if (c == 0)
                {
                    piece.Flags |= 2; // Ground-anchored base course
                }

                pieces[c] = piece;
                matIds[c] = MaterialIdCatalog.FiredClayBrick;
                roles[c] = (byte)StructuralElementRole.EnglishBondBrickWall;
                mortars[c] = (byte)MortarType.Lime;
                cures[c] = 0.04f; // Fresh wet lime mortar
                tempFlags[c] = 0;

                if (c > 0)
                {
                    float seamY = c * brickHeightM;
                    bonds[c - 1] = ReducedAemBondEvaluator.CreateInterface(
                        (uint)c,
                        in pieces[c - 1],
                        in pieces[c],
                        new Vector3(0f, seamY, 0f),
                        Vector3.UnitY,
                        0.22f,
                        0.12f,
                        TimberJoineryKind.MortarBonded);
                }
            }

            var solver = new TimberStaticEquilibriumSolver();
            int woken = solver.EvaluateDirtyIslandWithSnow(
                0,
                pieces,
                Span<SoilEmbedProfile>.Empty,
                bonds,
                Vector3.Zero,
                10L,
                0f,
                matIds,
                roles,
                mortars,
                cures,
                tempFlags);

            Assert.That(woken, Is.EqualTo(0), "8-course wet lime brick wall must stand intact with 0 collapsed bricks.");
            for (int c = 0; c < courseCount; c++)
            {
                Assert.That(pieces[c].State, Is.EqualTo(RigidTimberState.StaticAnchored));
                Assert.That(pieces[c].Damage01, Is.EqualTo(0f));
            }
        }

        [Test]
        public void R75_03_Bug5_SaveLoadV4_FullLiveRestoreRoundTrip_RestoresSlurryPuddles_Shed_Braziers_Piles_AndEmitsDiagnosticLog()
        {
            // 1) Kaynak canli ViscousConcreteSlurrySystem: hem kalipli C40 hem kalipsiz su-alti RomanPozzolana bulamaci
            var sourceSlurry = new ViscousConcreteSlurrySystem { EmitTransitionLogs = false };
            int dummySlot0 = sourceSlurry.InjectPour(
                new Vector3(-30.0f, 64.0f, -30.0f),
                ConcreteMixKind.Grobeton,
                volumeLiters: 12.0f,
                isConfinedInFormwork: false,
                formHalfX: 0f,
                formHalfZ: 0f,
                terrainHeightSampler: (_, _) => 64.0f);
            Assert.That(dummySlot0, Is.EqualTo(0));

            int confinedSlot = sourceSlurry.InjectPour(
                new Vector3(14.0f, 64.0f, -8.0f),
                ConcreteMixKind.HydraulicResonanceC40,
                volumeLiters: 52.0f,
                isConfinedInFormwork: true,
                formHalfX: 0.40f,
                formHalfZ: 0.40f,
                terrainHeightSampler: (_, _) => 64.0f);
            sourceSlurry.ApplyCompactionImpulse(new Vector3(14.0f, 64.2f, -8.0f), CompactionToolKind.ResonanceCompactionStaff, out _);
            sourceSlurry.StepSimulation(0.5f, ambientTempC: -14.0f, nearBrazier: true, out _);

            int slumpSlot = sourceSlurry.InjectPour(
                new Vector3(22.4f, 63.5f, 5.2f),
                ConcreteMixKind.RomanPozzolana,
                volumeLiters: 36.0f,
                isConfinedInFormwork: false,
                formHalfX: 0f,
                formHalfZ: 0f,
                terrainHeightSampler: (x, z) => 63.5f + 0.02f * (x - 22.4f));
            sourceSlurry.SetPuddleSubmergedState(slumpSlot, isUnderwater: true);
            sourceSlurry.StepSimulation(0.6f, ambientTempC: 12.0f, nearBrazier: false, out _);

            RevisionV4SlurryPuddleSnapshot[]? capturedPuddles = RevisionV4SavePayload.CaptureSlurryPuddles(sourceSlurry);
            Assert.That(capturedPuddles, Is.Not.Null);
            Assert.That(capturedPuddles!.Length, Is.EqualTo(3));

            // 2) Kaynak SitePiles + SiteTarpaulinShed + SiteBrazier (FuelCount=0 ama hala yanmakta olan sinir durumu dahil!) + SiteBom
            var reqBom = new SiteBomCounts { Bricks = 320, MortarBuckets = 32, CementBags = 16 };
            var availBom = new SiteBomCounts { Bricks = 48, MortarBuckets = 20, CementBags = 2 };

            var inputSnapshot = new BridgeBinarySaveSnapshot
            {
                FormatVersion = Stage1RigidTimberBridge.BinaryFormatVersion,
                NextPieceId = 25000u,
                NextBondId = 400u,
                NextIslandId = 9,
                Pieces = Array.Empty<BridgePieceBinaryRecord>(),
                Bonds = Array.Empty<CornerBond4Interface>(),
                RevisionV4 = new RevisionV4SavePayload
                {
                    NearSiteBrazierHint = true,
                    WeatherAmbientTempC = -11.0f,
                    WeatherUnderRain = true,
                    HasActiveSiteBomPlan = true,
                    SiteBomRequired = reqBom,
                    SiteBomAvailable = availBom,
                    SlurryPuddles = capturedPuddles,
                    SitePiles = new[]
                    {
                        new SiteMaterialPileRecord
                        {
                            Id = 71u,
                            Kind = SiteMaterialPileKind.StoneBrickPallet,
                            MaterialId = MaterialIdCatalog.FiredClayBrick,
                            Position = new Vector3(10.5f, 64.0f, -4.25f),
                            CurrentCount = 48,
                            MaxCapacity = 64,
                            IsActive = true
                        },
                        new SiteMaterialPileRecord
                        {
                            Id = 72u,
                            Kind = SiteMaterialPileKind.MortarTrough,
                            MaterialId = MaterialIdCatalog.LimeWashPlaster,
                            Position = new Vector3(12.0f, 64.0f, -4.25f),
                            CurrentCount = 21,
                            MaxCapacity = 32,
                            IsActive = true
                        },
                        new SiteMaterialPileRecord
                        {
                            Id = 73u,
                            Kind = SiteMaterialPileKind.SpoilPile,
                            MaterialId = MaterialIdCatalog.Dirt,
                            Position = new Vector3(16.0f, 64.0f, -2.0f),
                            CurrentCount = 37,
                            MaxCapacity = 64,
                            IsActive = true
                        }
                    },
                    TarpaulinSheds = new[]
                    {
                        new SiteTarpaulinShedRecord
                        {
                            Id = 801u,
                            Position = new Vector3(12.0f, 64.0f, -6.5f),
                            YawDegrees = 90.0f,
                            ShelterRadiusM = 2.80f,
                            CanopyHeightM = 2.40f,
                            IsActive = true
                        }
                    },
                    SiteBraziers = new[]
                    {
                        new SiteBrazierRecord
                        {
                            Id = 901u,
                            Position = new Vector3(14.5f, 64.0f, -7.5f),
                            HeatRadiusM = 4.50f,
                            FuelCount = 5,
                            BurnRemainingSec = 742.5f,
                            IsLit = true,
                            IsActive = true
                        },
                        new SiteBrazierRecord
                        {
                            Id = 902u,
                            Position = new Vector3(-6.0f, 64.0f, 8.0f),
                            HeatRadiusM = 4.50f,
                            FuelCount = 0,
                            BurnRemainingSec = 95.0f,
                            IsLit = true,
                            IsActive = true
                        }
                    }
                }
            };

            // 3) Binary v4 yaz -> oku (trailing sidecar hizalamasiyla)
            using var ms = new MemoryStream();
            using (var bw = new BinaryWriter(ms, System.Text.Encoding.UTF8, leaveOpen: true))
            {
                Stage1RigidTimberBridge.WriteBinarySnapshot(bw, in inputSnapshot, Stage1RigidTimberBridge.BinaryFormatVersion);
                bw.Write(TrailingSidecarSentinel);
            }

            ms.Position = 0;
            using var br = new BinaryReader(ms, System.Text.Encoding.UTF8, leaveOpen: true);
            bool readOk = Stage1RigidTimberBridge.TryReadBinarySnapshot(br, out BridgeBinarySaveSnapshot loaded, out BinarySaveReadStatus status);
            Assert.That(readOk, Is.True);
            Assert.That(status, Is.EqualTo(BinarySaveReadStatus.Success));
            Assert.That(br.ReadUInt32(), Is.EqualTo(TrailingSidecarSentinel));

            // 4) Hedef canli sistemleri once bayat (stale) verilerle kirlet -> ardindan yuklenen v4 ile geri yukle!
            var targetSlurry = new ViscousConcreteSlurrySystem { EmitTransitionLogs = false };
            targetSlurry.InjectPour(
                new Vector3(99.0f, 70.0f, 99.0f),
                ConcreteMixKind.StructuralC25,
                volumeLiters: 18.0f,
                isConfinedInFormwork: false,
                formHalfX: 0f,
                formHalfZ: 0f,
                terrainHeightSampler: (_, _) => 70.0f);

            var targetRegistry = new SiteStationAndPileRegistry();
            targetRegistry.TryCreateSiteMaterialPile(SiteMaterialPileKind.LogStack, MaterialIdCatalog.OakWood, new Vector3(90f, 64f, 90f), 12, out _);
            targetRegistry.TryRegisterTarpaulinShed(new Vector3(88f, 64f, 88f), 0f, out _);
            targetRegistry.TryRegisterSiteBrazier(new Vector3(85f, 64f, 85f), 2, startLit: true, out _);

            RevisionDiagnosticLogger.Clear();
            RevisionDiagnosticLogger.Enabled = true;

            loaded.RevisionV4.RestoreLiveSystemsPure(
                targetSlurry,
                targetRegistry,
                out int restoredPuddles,
                out int restoredPiles,
                out int restoredSheds,
                out int restoredBraziers,
                emitDiagnosticLog: true);

            Assert.That(restoredPuddles, Is.EqualTo(3));
            Assert.That(restoredPiles, Is.EqualTo(3));
            Assert.That(restoredSheds, Is.EqualTo(1));
            Assert.That(restoredBraziers, Is.EqualTo(2));

            // [R7.5-SAVE-RESTORE] tanilama logu dogrulamasi
            Assert.That(RevisionDiagnosticLogger.TryGetFromNewest(0, out RevisionLogEntry latestLog), Is.True);
            Assert.That(latestLog.Tag, Is.EqualTo(RevisionV4SavePayload.SaveRestoreLogTag));
            Assert.That(latestLog.Details, Does.Contain("puddles=3"));
            Assert.That(latestLog.Details, Does.Contain("piles=3"));
            Assert.That(latestLog.Details, Does.Contain("sheds=1"));
            Assert.That(latestLog.Details, Does.Contain("braziers=2"));

            // 5) Canli ViscousConcreteSlurrySystem dogrulamasi (tum basliklar + 3 x 256 = 768 hucre + kirli maske + dunya ornekleme)
            Assert.That(targetSlurry.ActivePuddleCount, Is.EqualTo(3));
            Assert.That(targetSlurry.PendingDirtyMask, Is.Not.EqualTo(0));
            Assert.That(targetSlurry.TrySampleFluidAtWorldXZ(99.0f, 99.0f, out _, out _, out _, out _), Is.False, "Stale puddle must be cleared.");
            Assert.That(targetSlurry.TrySampleFluidAtWorldXZ(14.0f, -8.0f, out int hitConfined, out _, out _, out SlurryColumnCell hitCellC40), Is.True);
            Assert.That(hitConfined, Is.EqualTo(confinedSlot));
            Assert.That(hitCellC40.MixKind, Is.EqualTo(ConcreteMixKind.HydraulicResonanceC40));
            Assert.That(hitCellC40.IsConfined, Is.EqualTo((byte)1));

            for (int p = 0; p < 3; p++)
            {
                ref readonly SlurryPuddleHeader srcH = ref sourceSlurry.GetPuddleHeader(p);
                ref readonly SlurryPuddleHeader dstH = ref targetSlurry.GetPuddleHeader(p);
                Assert.That(dstH.IsActive, Is.EqualTo(srcH.IsActive));
                Assert.That(dstH.DominantMixKind, Is.EqualTo(srcH.DominantMixKind));
                Assert.That(dstH.IsConfinedFormwork, Is.EqualTo(srcH.IsConfinedFormwork));
                Assert.That(dstH.IsSubmergedUnderwater, Is.EqualTo(srcH.IsSubmergedUnderwater));
                Assert.That(dstH.WetCellCount, Is.EqualTo(srcH.WetCellCount));
                Assert.That(dstH.ConfinedCellCount, Is.EqualTo(srcH.ConfinedCellCount));
                Assert.That(dstH.TotalVolumeLiters, Is.EqualTo(srcH.TotalVolumeLiters).Within(1e-4f));
                Assert.That(dstH.AverageAirVoid01, Is.EqualTo(srcH.AverageAirVoid01).Within(1e-6f));
                Assert.That(dstH.AverageCure01, Is.EqualTo(srcH.AverageCure01).Within(1e-6f));

                ReadOnlySpan<SlurryColumnCell> srcCells = sourceSlurry.GetPuddleCellsSpan(p);
                ReadOnlySpan<SlurryColumnCell> dstCells = targetSlurry.GetPuddleCellsSpan(p);
                for (int c = 0; c < ViscousConcreteSlurrySystem.CellsPerPuddle; c++)
                {
                    Assert.That(dstCells[c].BaseElevationM, Is.EqualTo(srcCells[c].BaseElevationM).Within(1e-5f));
                    Assert.That(dstCells[c].FluidDepthM, Is.EqualTo(srcCells[c].FluidDepthM).Within(1e-6f));
                    Assert.That(dstCells[c].AirVoid01, Is.EqualTo(srcCells[c].AirVoid01).Within(1e-6f));
                    Assert.That(dstCells[c].Cure01, Is.EqualTo(srcCells[c].Cure01).Within(1e-6f));
                    Assert.That(dstCells[c].MixKind, Is.EqualTo(srcCells[c].MixKind));
                    Assert.That(dstCells[c].IsConfined, Is.EqualTo(srcCells[c].IsConfined));
                }
            }

            // 6) Canli SiteStationAndPileRegistry dogrulamasi (Piles, Sheds, Braziers, BOM ve ID cakismamasi)
            Assert.That(targetRegistry.ActiveSitePileCount, Is.EqualTo(3));
            Assert.That(targetRegistry.TryGetSitePileById(71u, out SiteMaterialPileRecord brickPile), Is.True);
            Assert.That(brickPile.Kind, Is.EqualTo(SiteMaterialPileKind.StoneBrickPallet));
            Assert.That(brickPile.MaterialId, Is.EqualTo(MaterialIdCatalog.FiredClayBrick));
            Assert.That(brickPile.CurrentCount, Is.EqualTo(48));
            Assert.That(brickPile.MaxCapacity, Is.EqualTo(64));

            Assert.That(targetRegistry.TryGetSitePileById(72u, out SiteMaterialPileRecord mortarPile), Is.True);
            Assert.That(mortarPile.CurrentCount, Is.EqualTo(21));

            Assert.That(targetRegistry.TryGetSitePileById(73u, out SiteMaterialPileRecord spoilPile), Is.True);
            Assert.That(spoilPile.CurrentCount, Is.EqualTo(37));

            // Sundurma yagmur koruma yaricapi ve yuksekligi canli sorguda calismali
            Assert.That(targetRegistry.ActiveTarpaulinShedCount, Is.EqualTo(1));
            Assert.That(targetRegistry.IsPointProtectedBySiteTarpaulinShed(new Vector3(88f, 64.5f, 88f)), Is.False, "Stale shed must be cleared.");
            Assert.That(targetRegistry.IsPointProtectedBySiteTarpaulinShed(new Vector3(12.5f, 65.8f, -6.5f)), Is.True);

            // Mangal isitma yaricapi, FuelCount eksiltilmemesi ve FuelCount=0 + BurnRemainingSec>0 aktif kalmasi
            Assert.That(targetRegistry.ActiveSiteBrazierCount, Is.EqualTo(2));
            Assert.That(targetRegistry.IsPointWarmedBySiteBrazier(new Vector3(85f, 64.2f, 85f)), Is.False, "Stale brazier must be cleared.");
            Assert.That(targetRegistry.IsPointWarmedBySiteBrazier(new Vector3(14.5f, 64.2f, -7.5f)), Is.True);
            Assert.That(targetRegistry.IsPointWarmedBySiteBrazier(new Vector3(-6.0f, 64.2f, 8.0f)), Is.True);
            Assert.That(targetRegistry.SiteBraziersSpan[0].FuelCount, Is.EqualTo((byte)5));
            Assert.That(targetRegistry.SiteBraziersSpan[0].BurnRemainingSec, Is.EqualTo(742.5f).Within(1e-4f));
            Assert.That(targetRegistry.SiteBraziersSpan[1].FuelCount, Is.EqualTo((byte)0));
            Assert.That(targetRegistry.SiteBraziersSpan[1].BurnRemainingSec, Is.EqualTo(95.0f).Within(1e-4f));
            Assert.That(targetRegistry.SiteBraziersSpan[1].IsActivelyHeating, Is.True);

            // SiteBom geri yukleme kontrolu
            Assert.That(targetRegistry.SiteBomTracker.HasActivePlan, Is.True);
            Assert.That(targetRegistry.SiteBomTracker.GetRequired(SiteBomCategory.Bricks), Is.EqualTo(320));
            Assert.That(targetRegistry.SiteBomTracker.GetAvailable(SiteBomCategory.Bricks), Is.EqualTo(48));

            // Yeni eklenen yigin restore edilen en yuksek ID (902) ile cakismamali
            Assert.That(
                targetRegistry.TryCreateSiteMaterialPile(
                    SiteMaterialPileKind.TimberStack,
                    MaterialIdCatalog.WoodPlank,
                    new Vector3(0f, 64f, 0f),
                    initialCount: 20,
                    out uint newPileId),
                Is.True);
            Assert.That(newPileId, Is.GreaterThan(902u));

            // 7) Bos (legacy v3 / empty) payload geri yuklendiginde mevcut canli kayitlar silinmemeli
            RevisionV4SavePayload emptyLegacyPayload = RevisionV4SavePayload.CreateDefault();
            emptyLegacyPayload.RestoreLiveSystemsPure(
                targetSlurry,
                targetRegistry,
                out int emptyPuddles,
                out int emptyPiles,
                out int emptySheds,
                out int emptyBraziers,
                emitDiagnosticLog: false);
            Assert.That(emptyPuddles, Is.EqualTo(0));
            Assert.That(emptyPiles, Is.EqualTo(0));
            Assert.That(emptySheds, Is.EqualTo(0));
            Assert.That(emptyBraziers, Is.EqualTo(0));
            Assert.That(targetSlurry.ActivePuddleCount, Is.EqualTo(3));
            Assert.That(targetRegistry.ActiveSitePileCount, Is.EqualTo(4));
        }

        [Test]
        public void R75_04_Bug2_BlueprintDependencyDag_AllNodesForceOrNormalBuilt_ReachesZeroRemainingWorkHudHideState()
        {
            var dag = new BlueprintDependencyDag(16, 32);
            Span<StructuredPlanEmit> emits = stackalloc StructuredPlanEmit[4];
            emits[0] = new StructuredPlanEmit
            {
                NodeId = 0,
                BlueprintNodeIndex = -1,
                Layer = DagLayer.L0_FoundationPit,
                ElementKind = PlanElementKind.ConcreteFoundationSlab,
                PrimaryTool = DagRequiredTool.Shovel,
                WorldPosition = new Vector3(0f, 64f, 0f)
            };
            emits[1] = new StructuredPlanEmit
            {
                NodeId = 1,
                BlueprintNodeIndex = 0,
                Layer = DagLayer.L1_Post,
                ElementKind = PlanElementKind.Post,
                PrimaryTool = DagRequiredTool.TimberLog,
                WorldPosition = new Vector3(0f, 65.3f, 0f)
            };
            emits[2] = new StructuredPlanEmit
            {
                NodeId = 2,
                BlueprintNodeIndex = 1,
                Layer = DagLayer.L2a_WallLog,
                ElementKind = PlanElementKind.MasonryWallBlock,
                PrimaryTool = DagRequiredTool.MasonryBlockAndMortar,
                WorldPosition = new Vector3(1.5f, 64.2f, 0f)
            };
            emits[3] = new StructuredPlanEmit
            {
                NodeId = 3,
                BlueprintNodeIndex = 2,
                Layer = DagLayer.L4a_RidgeAndRafter,
                ElementKind = PlanElementKind.Rafter,
                PrimaryTool = DagRequiredTool.TimberLog,
                WorldPosition = new Vector3(1.5f, 67.0f, 0f)
            };

            Span<DagEdgePair> edges = stackalloc DagEdgePair[3];
            edges[0] = new DagEdgePair(0, 1);
            edges[1] = new DagEdgePair(1, 2);
            edges[2] = new DagEdgePair(2, 3);

            dag.BuildFromStructuredEmit(emits, edges);
            Assert.That(dag.ReadyDigCount, Is.EqualTo(1));
            Assert.That(dag.LockedCount, Is.EqualTo(3));

            // Kalici dugumler (1..3) dunyadan senkronla force-built edildiginde ve L0 da tamamlandiginda 0 kalan is kalir
            Assert.That(dag.MarkBuilt(1, allowForceFromLocked: true), Is.True);
            Assert.That(dag.MarkBuilt(2, allowForceFromLocked: true), Is.True);
            Assert.That(dag.MarkBuilt(3, allowForceFromLocked: true), Is.True);
            Assert.That(dag.MarkBuilt(0, allowForceFromLocked: true), Is.True);

            Assert.That(dag.ReadyDigCount, Is.EqualTo(0));
            Assert.That(dag.ReadyBuildCount, Is.EqualTo(0));
            Assert.That(dag.LockedCount, Is.EqualTo(0));
            Assert.That(dag.BuiltCount, Is.EqualTo(dag.NodeCount));
        }

        [Test]
        public void R75_05_SteadyStateIdleSlurryAndRegistryStep_AfterRestore_AllocatesZeroBytes()
        {
            var slurry = new ViscousConcreteSlurrySystem { EmitTransitionLogs = false };
            slurry.InjectPour(
                new Vector3(4f, 64f, 4f),
                ConcreteMixKind.StructuralC25,
                volumeLiters: 24f,
                isConfinedInFormwork: true,
                formHalfX: 0.4f,
                formHalfZ: 0.4f,
                terrainHeightSampler: (_, _) => 64f);
            RevisionV4SlurryPuddleSnapshot[]? snaps = RevisionV4SavePayload.CaptureSlurryPuddles(slurry);

            var restored = new ViscousConcreteSlurrySystem { EmitTransitionLogs = false };
            RevisionV4SavePayload.RestoreSlurryPuddles(restored, snaps);

            long allocBytes = MeasurePostRestoreSimulationAllocBytes(restored);
            Assert.That(allocBytes, Is.EqualTo(0L), "Post-restore ViscousConcreteSlurrySystem steady-state steps must allocate 0 B/frame.");
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static long MeasurePostRestoreSimulationAllocBytes(ViscousConcreteSlurrySystem restored)
        {
            for (int w = 0; w < 8; w++)
            {
                restored.StepSimulation(0.016f, 20f, nearBrazier: false, out _);
            }
            _ = GC.GetAllocatedBytesForCurrentThread();

            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 128; i++)
            {
                restored.StepSimulation(0.016f, 20f, nearBrazier: true, out _);
            }
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }
    }
}
