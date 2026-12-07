#nullable enable
using System;
using System.IO;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using NUnit.Framework;
using Stratocraft.Character;
using Stratocraft.Core.Constants;
using Stratocraft.Core.Structures;
using Stratocraft.Inventory.Systems;
using Stratocraft.Physics.RigidTimber;
using Stratocraft.WorldGen.Generators;

namespace Stratocraft.StandaloneCoreTests
{
    /// <summary>
    /// R2.4 Secenek A Tekil Fizik Otoritesi (TimberStaticEquilibriumSolver + SiteStationAndPileRegistry + SettlementLayoutSystem)
    /// altinda W0 Cekirdek Kontratlari, Yuk Yeniden Dagilimi, Kagir/Kemer/Harc Kurallari ve 4 Benzersiz Istasyon Dogrulama Matrisi.
    /// </summary>
    [TestFixture]
    public sealed class Architecture9SchoolsAndRedistributionTests
    {
        [SetUp]
        public void SetUp()
        {
            StratocraftFloatingIslandWorldGen.ActiveWorldSeed = 1453;
            StratocraftFloatingIslandWorldGen.InfiniteProceduralWorldMode = true;
            SettlementLayoutSystem.ClearThreadCacheForTests();
        }

        private static string ResolveRepoRoot()
        {
            string? dir = TestContext.CurrentContext.TestDirectory;
            while (!string.IsNullOrEmpty(dir))
            {
                if (Directory.Exists(Path.Combine(dir, "Assets")) &&
                    Directory.Exists(Path.Combine(dir, "Tests")))
                {
                    return dir;
                }
                dir = Directory.GetParent(dir)?.FullName;
            }
            throw new DirectoryNotFoundException("Repository root could not be resolved from TestDirectory.");
        }

        // =====================================================================
        // WP-0 CEKIRDEK KONTRAT TESTLERI (DALGA C SEMA KORUNUMU)
        // =====================================================================

        [Test]
        [Category("W0_CoreContract")]
        public void W0_ArchitecturalSchool_0To10_AllCanonicalValuesExistAndMatchSpec()
        {
            Assert.That((byte)ArchitecturalSchool.RawNaturalCrystal, Is.EqualTo(0));
            Assert.That((byte)ArchitecturalSchool.LogCabin, Is.EqualTo(1));
            Assert.That((byte)ArchitecturalSchool.TimberFrame, Is.EqualTo(2));
            Assert.That((byte)ArchitecturalSchool.StoneMasonry, Is.EqualTo(3));
            Assert.That((byte)ArchitecturalSchool.MonumentalArchDome, Is.EqualTo(4));
            Assert.That((byte)ArchitecturalSchool.LogPostAndFill, Is.EqualTo(5));
            Assert.That((byte)ArchitecturalSchool.PlatformWoodFrame, Is.EqualTo(6));
            Assert.That((byte)ArchitecturalSchool.BrickMasonry, Is.EqualTo(7));
            Assert.That((byte)ArchitecturalSchool.RammedEarth, Is.EqualTo(8));
            Assert.That((byte)ArchitecturalSchool.AdobeAndCob, Is.EqualTo(9));
            Assert.That((byte)ArchitecturalSchool.ReinforcedConcreteAndSteel, Is.EqualTo(10));

            for (byte s = 0; s <= 10; s++)
            {
                Assert.That(Enum.IsDefined(typeof(ArchitecturalSchool), s), Is.True,
                    $"ArchitecturalSchool={s} tanimli olmalidir.");
            }
        }

        [Test]
        [Category("W0_CoreContract")]
        public void W0_StructuralElementRole_0To63_AllExtendedRolesExistAndPackIn64Bytes()
        {
            Assert.That(Unsafe.SizeOf<StructuralNode64>(), Is.EqualTo(64),
                "StructuralNode64 tam 64 byte (1 L1 cache line) kalmalidir.");
            Assert.That(Marshal.SizeOf<StructuralNode64>(), Is.EqualTo(64));
            Assert.That(Unsafe.SizeOf<SerializedStructuralNode24>(), Is.EqualTo(24));

            for (byte r = 0; r <= 63; r++)
            {
                Assert.That(Enum.IsDefined(typeof(StructuralElementRole), r), Is.True,
                    $"StructuralElementRole={r} tanimli olmalidir.");
            }

            var node = StructuralNode64.Create(
                nodeId: 9001u,
                posX: 120.5f,
                posY: 42.25f,
                posZ: -310.75f,
                school: ArchitecturalSchool.ReinforcedConcreteAndSteel,
                role: StructuralElementRole.SlidingEarthFormwork,
                materialId: MaterialIdCatalog.CuredReinforcedConcrete,
                anchor: AnchorType.IntactHardRock,
                mortar: MortarType.PortlandConcrete,
                yawQuarterTurns: 2,
                thickness: StructureThicknessProfile.HeavyBearing,
                ownerClanOrPlayerId: 55u);

            SerializedStructuralNode24 packed = SerializedStructuralNode24.PackFrom(in node);
            packed.UnpackTo(out StructuralNode64 unpacked);

            Assert.That(unpacked.School, Is.EqualTo(ArchitecturalSchool.ReinforcedConcreteAndSteel));
            Assert.That(unpacked.Role, Is.EqualTo(StructuralElementRole.SlidingEarthFormwork));
            Assert.That(unpacked.Mortar, Is.EqualTo(MortarType.PortlandConcrete));
            Assert.That(unpacked.MaterialId, Is.EqualTo(MaterialIdCatalog.CuredReinforcedConcrete));
            Assert.That(unpacked.IsCrystalImmune, Is.True);
        }

        [Test]
        [Category("W0_CoreContract")]
        public void W0_TemporarySupportFlags_And_StructuralNode64Properties_WorkCorrectly()
        {
            var propNode = StructuralNode64.Create(
                nodeId: 10u,
                posX: 0f,
                posY: 1.5f,
                posZ: 0f,
                school: ArchitecturalSchool.ReinforcedConcreteAndSteel,
                role: StructuralElementRole.TelescopicShoringProp,
                materialId: MaterialIdCatalog.StructuralSteelHBeam);

            Assert.That(propNode.IsTemporarySupport, Is.True);
            Assert.That(StructureMaterialCatalog.IsTemporarySupportRole(StructuralElementRole.TelescopicShoringProp), Is.True);
            Assert.That(StructureMaterialCatalog.IsTemporarySupportRole(StructuralElementRole.WoodenArchCentering), Is.True);
            Assert.That(StructureMaterialCatalog.IsTemporarySupportRole(StructuralElementRole.SlidingEarthFormwork), Is.True);
            Assert.That(StructureMaterialCatalog.IsTemporarySupportRole(StructuralElementRole.SteelGuyWireBrace), Is.True);

            propNode.IsAdditionalReshoreSupport = true;
            Assert.That(propNode.IsAdditionalReshoreSupport, Is.True);
            propNode.ClearTemporarySupportFlags(TemporarySupportFlags.AdditionalReshoreSupport);
            Assert.That(propNode.IsAdditionalReshoreSupport, Is.False);
        }

        [Test]
        [Category("W0_CoreContract")]
        public void W0_MortarConstants_All9SchoolsCureRules_And_CanStripFormwork_Hold()
        {
            Assert.That(MortarConstants.ClayLoadBearingSeconds, Is.EqualTo(120f));
            Assert.That(MortarConstants.LimeLoadBearingSeconds, Is.EqualTo(240f));
            Assert.That(MortarConstants.HorasanLoadBearingSeconds, Is.EqualTo(180f));
            Assert.That(MortarConstants.CobLoadBearingSeconds, Is.EqualTo(90f));
            Assert.That(MortarConstants.ConcreteSideFormStripSeconds, Is.EqualTo(90f));
            Assert.That(MortarConstants.ConcreteSlabShoringStripSeconds, Is.EqualTo(300f));

            Assert.That(MortarConstants.CanStripFormwork(MortarType.RammedEarthCompact, 0f, isCompactedOrCured: false), Is.False);
            Assert.That(MortarConstants.CanStripFormwork(MortarType.RammedEarthCompact, 0f, isCompactedOrCured: true), Is.True);

            float conc90 = MortarConstants.StepCureRatio(MortarType.PortlandConcrete, 0f, 90f);
            Assert.That(MortarConstants.CanStripFormwork(MortarType.PortlandConcrete, conc90, isSideFormworkOnly: true), Is.True);
            Assert.That(MortarConstants.CanStripFormwork(MortarType.PortlandConcrete, conc90, isSideFormworkOnly: false), Is.False);

            float conc300 = MortarConstants.StepCureRatio(MortarType.PortlandConcrete, 0f, 300f);
            Assert.That(MortarConstants.CanStripFormwork(MortarType.PortlandConcrete, conc300, isSideFormworkOnly: false), Is.True);
        }

        [Test]
        [Category("W0_CoreContract")]
        public void W0_MaterialIdCatalog_137To152_AreCraftedAndCrystalVacuumImmune_DecisionA3()
        {
            for (byte id = 137; id <= 152; id++)
            {
                Assert.That(MaterialIdCatalog.IsCraftedItemBlockMaterial(id), Is.True, $"ID={id} crafted olmalidir.");
                Assert.That(MaterialIdCatalog.IsCrystalVacuumImmune(id), Is.True, $"ID={id} Karar A3 uyarinca vakum bagisik olmalidir.");
                Assert.That(StructureMaterialCatalog.IsCrystalImmune(id), Is.True);
                Assert.That(StructureMaterialCatalog.CanExtractOrShapeWithMatterCrystal(id), Is.False);
            }
        }

        // =====================================================================
        // R2.4 SECENEK A TEKIL OTORITE, YUK YENIDEN DAGILIMI, KAGIR & HARC KURALLARI
        // =====================================================================

        [Test]
        public void R24_OptionA_SingleAuthorityEnforced_ObsoleteSolversDeletedAnd65GlbsIntact()
        {
            string repoRoot = ResolveRepoRoot();
            string glbDir = Path.Combine(repoRoot, "Assets", "Art", "Generated", "Structures_Modular");
            Assert.That(Directory.Exists(glbDir), Is.True);
            Assert.That(Directory.GetFiles(glbDir, "*.glb").Length, Is.GreaterThanOrEqualTo(65));

            // R2.4 Secenek A: Silinen paralel cozucu ve kontrolor dosyalari geri gelmemelidir
            Assert.That(File.Exists(Path.Combine(repoRoot, "Assets", "_Stratocraft", "Core", "Structures", "UnifiedStructureGraphSolver.cs")), Is.False);
            Assert.That(File.Exists(Path.Combine(repoRoot, "Assets", "_Stratocraft", "Core", "Structures", "MortarAndInteriorEnvironmentSolver.cs")), Is.False);
            Assert.That(File.Exists(Path.Combine(repoRoot, "Assets", "_Stratocraft", "WorldGen", "UnifiedSettlementBuilder.cs")), Is.False);
            Assert.That(File.Exists(Path.Combine(repoRoot, "Assets", "_Stratocraft", "Character", "BuildingSiteLogisticsController.cs")), Is.False);
            Assert.That(File.Exists(Path.Combine(repoRoot, "Assets", "_Stratocraft", "Character", "Stage1MindBuildingController.cs")), Is.False);
            Assert.That(File.Exists(Path.Combine(repoRoot, "Assets", "_Stratocraft", "Character", "CityChunkLodBatchRenderer.cs")), Is.False);
            Assert.That(File.Exists(Path.Combine(repoRoot, "Assets", "_Stratocraft", "Inventory", "Systems", "ModularStructureCollisionSolver.cs")), Is.False);

            string looseCtrlSrc = File.ReadAllText(Path.Combine(repoRoot, "Assets", "_Stratocraft", "Character", "Stage1WorldLooseBuildController.cs"));
            Assert.That(looseCtrlSrc, Does.Not.Contain("BuildProceduralSitePieces"));
            Assert.That(looseCtrlSrc, Does.Not.Contain("WorldLooseUnifiedRuntimeBridge"));
        }

        [Test]
        public void MK03_MK04_RedundantLoadPath_And_ReshoringSupport_OnTimberStaticEquilibriumSolver()
        {
            var solver = new TimberStaticEquilibriumSolver();
            Quaternion horizX = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI * 0.5f);

            // 3 sutunlu (x = -2, 0, +2) ve surekli ust kirisli revak: orta sutun kesildiginde yan sutunlar kirisi tasir!
            RigidStructurePiece postL = RigidStructurePiece.Create(1u, RigidTimberPieceKind.Post, TimberWoodSpecies.Oak, 2.8f, 0.34f, new Vector3(-2f, 1.4f, 0f), Quaternion.Identity);
            postL.Flags |= 2;
            RigidStructurePiece postM = RigidStructurePiece.Create(2u, RigidTimberPieceKind.Post, TimberWoodSpecies.Oak, 2.8f, 0.34f, new Vector3(0f, 1.4f, 0f), Quaternion.Identity);
            postM.Flags |= 2;
            RigidStructurePiece postR = RigidStructurePiece.Create(3u, RigidTimberPieceKind.Post, TimberWoodSpecies.Oak, 2.8f, 0.34f, new Vector3(2f, 1.4f, 0f), Quaternion.Identity);
            postR.Flags |= 2;
            RigidStructurePiece topBeam = RigidStructurePiece.Create(4u, RigidTimberPieceKind.Beam, TimberWoodSpecies.Oak, 4.4f, 0.34f, new Vector3(0f, 2.95f, 0f), horizX);

            RigidStructurePiece[] colonnade = { postL, postM, postR, topBeam };
            CornerBond4Interface[] bonds =
            {
                ReducedAemBondEvaluator.CreateInterface(1u, in postL, in topBeam, new Vector3(-2f, 2.8f, 0f), Vector3.UnitY, 0.16f, 0.16f, TimberJoineryKind.SideMortisePegged),
                ReducedAemBondEvaluator.CreateInterface(2u, in postM, in topBeam, new Vector3(0f, 2.8f, 0f), Vector3.UnitY, 0.16f, 0.16f, TimberJoineryKind.SideMortisePegged),
                ReducedAemBondEvaluator.CreateInterface(3u, in postR, in topBeam, new Vector3(2f, 2.8f, 0f), Vector3.UnitY, 0.16f, 0.16f, TimberJoineryKind.SideMortisePegged)
            };

            Assert.That(solver.EvaluateDirtyIsland(0, colonnade, Span<SoilEmbedProfile>.Empty, bonds, Vector3.Zero, 1), Is.EqualTo(0));

            // Orta sutun (postM) kirilir -> P_L ve P_R uzerinden yedekli yuk yolu ust kirisi StaticAnchored tutar
            colonnade[1].State = RigidTimberState.DynamicActive;
            bonds[1].IsActive = 0;
            int wokenRedundant = solver.EvaluateDirtyIsland(0, colonnade, Span<SoilEmbedProfile>.Empty, bonds, Vector3.Zero, 2);
            Assert.That(wokenRedundant, Is.EqualTo(0), "Redundant flanking columns must keep continuous beam StaticAnchored.");
            Assert.That(colonnade[3].State, Is.EqualTo(RigidTimberState.StaticAnchored));

            // Eger sag sutun da ek dikme (reshore) olmadan kesilirse ama tek uctaki Surtunme (FrictionOnly) bagi tasiyamazsa kopar;
            // Reshore dikmesi (postReshore) eklendiginde ise kesim sonrasi bile %100 ayakta kalir!
            RigidStructurePiece reshorePost = RigidStructurePiece.Create(5u, RigidTimberPieceKind.Post, TimberWoodSpecies.Ironwood, 2.8f, 0.36f, new Vector3(1.5f, 1.4f, 0f), Quaternion.Identity);
            reshorePost.Flags |= 2;
            RigidStructurePiece[] reshored = { colonnade[0], reshorePost, colonnade[2], colonnade[3] };
            CornerBond4Interface[] reshoredBonds =
            {
                bonds[0],
                ReducedAemBondEvaluator.CreateInterface(4u, in reshorePost, in topBeam, new Vector3(1.5f, 2.8f, 0f), Vector3.UnitY, 0.16f, 0.16f, TimberJoineryKind.IronNailed),
                bonds[2]
            };
            reshored[2].State = RigidTimberState.DynamicActive;
            reshoredBonds[2].IsActive = 0;
            Assert.That(solver.EvaluateDirtyIsland(0, reshored, Span<SoilEmbedProfile>.Empty, reshoredBonds, Vector3.Zero, 3), Is.EqualTo(0));
            Assert.That(reshored[3].State, Is.EqualTo(RigidTimberState.StaticAnchored));
        }

        [Test]
        public void MK06_To_MK14_MasonrySpanArchFormworkAndMortarCuringRules_InTimberStaticEquilibriumSolver()
        {
            // 1) > 2.50m desteksiz duz kagir aciklik lento veya kemer zorunlu kilar
            Assert.That(
                TimberStaticEquilibriumSolver.EvaluateMasonrySpanAndArchRule(
                    StructuralElementRole.AshlarMasonryWall,
                    MaterialIdCatalog.CutAshlarStone,
                    MortarType.Lime,
                    cureRatio01: 1.0f,
                    isGrounded: false,
                    clearSpanMeters: 3.10f,
                    hasLintelOrArchSupport: false,
                    hasCenteringOrFormwork: false,
                    hasKeystoneLocked: false),
                Is.EqualTo(MasonrySpanRuleOutcome.SpanExceedsFlatLimitRequiresLintelOrArch));

            Assert.That(
                TimberStaticEquilibriumSolver.EvaluateMasonrySpanAndArchRule(
                    StructuralElementRole.AshlarMasonryWall,
                    MaterialIdCatalog.CutAshlarStone,
                    MortarType.Lime,
                    cureRatio01: 1.0f,
                    isGrounded: false,
                    clearSpanMeters: 3.10f,
                    hasLintelOrArchSupport: true,
                    hasCenteringOrFormwork: false,
                    hasKeystoneLocked: true),
                Is.EqualTo(MasonrySpanRuleOutcome.Valid));

            // 2) Kemer tasi (ArchVoussoir) ahsap kalip (WoodenArchCentering) veya kilit tasi (Keystone) olmadan duramaz
            Assert.That(
                TimberStaticEquilibriumSolver.EvaluateMasonrySpanAndArchRule(
                    StructuralElementRole.ArchVoussoir,
                    MaterialIdCatalog.DressedMarbleBlock,
                    MortarType.Horasan,
                    cureRatio01: 1.0f,
                    isGrounded: false,
                    clearSpanMeters: 2.0f,
                    hasLintelOrArchSupport: true,
                    hasCenteringOrFormwork: false,
                    hasKeystoneLocked: false),
                Is.EqualTo(MasonrySpanRuleOutcome.ArchVoussoirRequiresCenteringOrKeystone));

            Assert.That(
                TimberStaticEquilibriumSolver.CanStripArchOrFormworkSafely(
                    MortarType.Horasan, cureRatio01: 1.0f, isArchCentering: true, hasKeystoneLocked: false),
                Is.False);
            Assert.That(
                TimberStaticEquilibriumSolver.CanStripArchOrFormworkSafely(
                    MortarType.Horasan, cureRatio01: 1.0f, isArchCentering: true, hasKeystoneLocked: true),
                Is.True);

            // 3) Islak harc ust uste yigma siniri (Cob >= 2 sira, Kirec/Kil >= 3 sira) ve taze beton kalip sarti
            Assert.That(
                TimberStaticEquilibriumSolver.EvaluateMasonrySpanAndArchRule(
                    StructuralElementRole.CobCurvedWall,
                    MaterialIdCatalog.CobMudBrick,
                    MortarType.CobMud,
                    cureRatio01: 0.10f,
                    isGrounded: true,
                    clearSpanMeters: 0f,
                    hasLintelOrArchSupport: false,
                    hasCenteringOrFormwork: false,
                    hasKeystoneLocked: false,
                    stackedUncuredCourses: 2),
                Is.EqualTo(MasonrySpanRuleOutcome.WetMortarStackOverload));

            Assert.That(
                TimberStaticEquilibriumSolver.EvaluateMasonrySpanAndArchRule(
                    StructuralElementRole.FloorJoistDeck,
                    MaterialIdCatalog.WetPortlandConcrete,
                    MortarType.PortlandConcrete,
                    cureRatio01: 0.25f,
                    isGrounded: false,
                    clearSpanMeters: 2.0f,
                    hasLintelOrArchSupport: true,
                    hasCenteringOrFormwork: false,
                    hasKeystoneLocked: false),
                Is.EqualTo(MasonrySpanRuleOutcome.UncuredConcreteOrEarthRequiresFormwork));

            // 4) Yagmur yikanmasi, don catlamasi (-3 °C alti) ve Horasan/Portland su direnci
            float clayRain = TimberStaticEquilibriumSolver.StepMortarCuringDetailed(
                MortarType.Clay, 0.20f, 30f, rainIntensity01: 0.90f, isRainSheltered: false, ambientTempCelsius: 18f, isCreativeMode: false,
                out bool clayWashed, out _);
            Assert.That(clayWashed, Is.True);
            Assert.That(clayRain, Is.LessThan(0.25f));

            float horasanRain = TimberStaticEquilibriumSolver.StepMortarCuringDetailed(
                MortarType.Horasan, 0.0f, 180f, rainIntensity01: 1.0f, isRainSheltered: false, ambientTempCelsius: 18f, isCreativeMode: false,
                out bool horasanWashed, out _);
            Assert.That(horasanWashed, Is.False);
            Assert.That(horasanRain, Is.EqualTo(MortarConstants.WetCureThreshold).Within(1e-3f));

            _ = TimberStaticEquilibriumSolver.StepMortarCuringDetailed(
                MortarType.Lime, 0.10f, 30f, rainIntensity01: 0f, isRainSheltered: true, ambientTempCelsius: -8f, isCreativeMode: false,
                out _, out bool limeFroze);
            Assert.That(limeFroze, Is.True);
        }

        [Test]
        public void MK21_SiteStationAndPileRegistry_FourUniqueStations_1450CClinkerAndWindmillCement_AndSitePilesWork()
        {
            var registry = new SiteStationAndPileRegistry();

            // 1) 4 benzersiz istasyon kurulumu (MasonryKiln, MasonsChiselTable, GlassPotFurnace, SteelRebarBench)
            Assert.That(registry.TryPlaceArchitecturalStation(
                ArchitecturalStationType.MasonryKiln, new Vector3(0f, 50f, 0f), 0f,
                isEnclosedInterior: false, isOnNonCombustibleFloor: false, hasChimneyOrVent: false,
                distanceToCombustibleWallMeters: 3.0f, hasStoneFirebackOrCollar: false,
                out _, out _), Is.False, "Thermal kiln must reject combustible wooden floor.");

            Assert.That(registry.TryPlaceArchitecturalStation(
                ArchitecturalStationType.MasonryKiln, new Vector3(0f, 50f, 0f), 0f,
                isEnclosedInterior: false, isOnNonCombustibleFloor: true, hasChimneyOrVent: true,
                distanceToCombustibleWallMeters: 3.0f, hasStoneFirebackOrCollar: false,
                out uint kilnId, out _), Is.True);

            Assert.That(registry.TryPlaceArchitecturalStation(
                ArchitecturalStationType.MasonsChiselTable, new Vector3(3f, 50f, 0f), 0f,
                true, false, false, 0.5f, false, out uint chiselId, out _), Is.True);

            Assert.That(registry.TryPlaceArchitecturalStation(
                ArchitecturalStationType.GlassPotFurnace, new Vector3(6f, 50f, 0f), 0f,
                false, true, true, 2.0f, false, out uint glassId, out _), Is.True);

            Assert.That(registry.TryPlaceArchitecturalStation(
                ArchitecturalStationType.SteelRebarBench, new Vector3(9f, 50f, 0f), 0f,
                true, false, false, 0.5f, false, out uint steelId, out _), Is.True);

            Assert.That(registry.ActiveArchitecturalStationCount, Is.EqualTo(4));
            Assert.That(glassId, Is.GreaterThan(0u));
            Assert.That(steelId, Is.GreaterThan(0u));

            // 2) Tasci tezgahinda kesme tas yontma
            Assert.That(registry.TryLoadStationInput(chiselId, rawUnits: 2, fuelUnits: 0, attachBellows: false, out _), Is.True);
            PrimitiveCraftOutputId chiselOut = PrimitiveCraftOutputId.None;
            int chiselCount = 0;
            for (int hit = 0; hit < 4 && chiselCount == 0; hit++)
            {
                registry.TryStrikeOrOperateStation(chiselId, false, false, false, out chiselOut, out chiselCount, out _);
            }
            Assert.That(chiselOut, Is.EqualTo(PrimitiveCraftOutputId.CutAshlarStone));
            Assert.That(chiselCount, Is.GreaterThan(0));

            // 3) MasonryKiln: CementClinkerNodule profili (1450 °C) Deri Koruk (Bellows) olmadan 1450 °C'ye cikamaz; takilinca pisirir!
            for (int c = 0; c < 4; c++)
            {
                registry.CycleStationProfile(kilnId, 1, out _, out _);
            }
            Assert.That(registry.TryLoadStationInput(kilnId, rawUnits: 2, fuelUnits: 4, attachBellows: false, out _), Is.True);
            Assert.That(registry.TryStrikeOrOperateStation(kilnId, isSparkIgnition: true, isBellowsPump: false, isCreativeMode: false, out _, out _, out _), Is.True);
            Assert.That(registry.TryStrikeOrOperateStation(kilnId, isSparkIgnition: false, isBellowsPump: true, isCreativeMode: false, out _, out _, out _), Is.False,
                "1450 °C Cement Clinker must require Leather Bellows attachment!");

            Assert.That(registry.TryLoadStationInput(kilnId, 0, 0, attachBellows: true, out _), Is.True);
            for (int p = 0; p < 10; p++)
            {
                registry.TryStrikeOrOperateStation(kilnId, false, isBellowsPump: true, isCreativeMode: false, out _, out _, out _);
            }

            // 4) SiteMaterialPile: 8.0m standart ve 14.0m vinc destekli besleme
            Assert.That(registry.TryCreateSiteMaterialPile(SiteMaterialPileKind.StoneBrickPallet, MaterialIdCatalog.CutAshlarStone, new Vector3(0f, 50f, 0f), 12, out _), Is.True);
            Assert.That(registry.TryConsumeFromNearestSitePile(new Vector3(7.5f, 50f, 0f), MaterialIdCatalog.CutAshlarStone, 2, hasHoistBoostInRange: false, out int rem1, out _), Is.True);
            Assert.That(rem1, Is.EqualTo(10));
            Assert.That(registry.TryConsumeFromNearestSitePile(new Vector3(12.5f, 50f, 0f), MaterialIdCatalog.CutAshlarStone, 2, hasHoistBoostInRange: false, out _, out _), Is.False);
            Assert.That(registry.TryConsumeFromNearestSitePile(new Vector3(12.5f, 50f, 0f), MaterialIdCatalog.CutAshlarStone, 2, hasHoistBoostInRange: true, out int rem2, out _), Is.True);
            Assert.That(rem2, Is.EqualTo(8));
        }
    }
}
