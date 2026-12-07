#nullable enable
using System;
using System.Numerics;
using NUnit.Framework;
using Stratocraft.Character;
using Stratocraft.Core.Constants;
using Stratocraft.Core.Structures;
using Stratocraft.Inventory.Systems;
using Stratocraft.Physics.RigidTimber;

namespace Stratocraft.StandaloneCoreTests
{
    [TestFixture]
    public sealed class InteriorCollisionAndCraftingTests
    {
        [Test]
        public void T16_DoorFixtureObb_BlocksWhenClosed_PassesWhenSwungOpen90Deg_AndJambStaysSolid()
        {
            // ModRegistry uzerinde HingedWoodDoor, WindowShutter ve StairFlightKit kanonik kayitlari dogrula
            Assert.That(TimberCabinInteriorSystem.TryGetFixtureProductRecord(TimberInteriorCraftKind.HingedWoodDoor, out var doorProd), Is.True);
            Assert.That(doorProd.MassKg, Is.GreaterThan(1.0f));
            Assert.That(TimberCabinInteriorSystem.TryGetFixtureModRecipe(TimberInteriorCraftKind.HingedWoodDoor, out _), Is.True);

            // Sol ve sag kapi sovesi (RigidStructurePiece) + ortada 1.0m kapi kanadi (OrientedBox3D fixture)
            RigidStructurePiece leftJamb = RigidStructurePiece.Create(1u, RigidTimberPieceKind.Post, TimberWoodSpecies.Oak, 2.1f, 0.20f, new Vector3(9.35f, 1.05f, 10.0f), Quaternion.Identity);
            leftJamb.Flags |= 2;
            leftJamb.HalfExtents = new Vector3(0.15f, 1.05f, 0.15f);

            RigidStructurePiece rightJamb = RigidStructurePiece.Create(2u, RigidTimberPieceKind.Post, TimberWoodSpecies.Oak, 2.1f, 0.20f, new Vector3(10.65f, 1.05f, 10.0f), Quaternion.Identity);
            rightJamb.Flags |= 2;
            rightJamb.HalfExtents = new Vector3(0.15f, 1.05f, 0.15f);

            RigidStructurePiece[] jambs = { leftJamb, rightJamb };
            OrientedBox3D[] doorFixtures = new OrientedBox3D[1];
            byte[] fixtureMats = { MaterialIdCatalog.WoodPlank };

            // 1) Kapi kapaliyken (yaw = 0, merkez = 10.0, 1.0, 10.0, genislik = 1.0m) gecisi bloke eder
            doorFixtures[0] = OrientedBox3D.FromPositionRotationSize(new Vector3(10.0f, 1.0f, 10.0f), Quaternion.Identity, new Vector3(1.00f, 2.00f, 0.08f));
            var resolver = new UniversalWorldSurfaceResolver();
            resolver.BindWorldSources(jambs, jambs.Length, null, doorFixtures, 1, fixtureMats, null);

            Vector3 outside = new Vector3(10.0f, 1.0f, 8.8f);
            Vector3 inside = new Vector3(10.0f, 1.0f, 11.2f);
            Vector3 velClosed = inside - outside;
            Assert.That(resolver.TryResolveHorizontalItemCollision(outside, ref inside, ref velClosed, 0.30f), Is.True,
                "Closed hinged door OBB must block horizontal passage.");

            // 2) Kapi mentesesi etrafinda 90 derece iceri acildiginda (merkez x=9.54, z=10.50) kapi merkezinden gecis ACILIR!
            Quaternion openRot = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI * 0.5f);
            doorFixtures[0] = OrientedBox3D.FromPositionRotationSize(new Vector3(9.54f, 1.0f, 10.50f), openRot, new Vector3(1.00f, 2.00f, 0.08f));
            resolver.BindWorldSources(jambs, jambs.Length, null, doorFixtures, 1, fixtureMats, null);

            Vector3 openEnd = new Vector3(10.05f, 1.0f, 11.2f);
            Vector3 velOpen = openEnd - new Vector3(10.05f, 1.0f, 8.8f);
            Assert.That(resolver.TryResolveHorizontalItemCollision(new Vector3(10.05f, 1.0f, 8.8f), ref openEnd, ref velOpen, 0.24f), Is.False,
                "Swung-open door must allow unobstructed passage through doorway!");

            // 3) Kapi acikken bile sag yan sove (x = 10.65) kati engel olarak kalir
            Vector3 jambEnd = new Vector3(10.65f, 1.0f, 11.2f);
            Vector3 velJamb = jambEnd - new Vector3(10.65f, 1.0f, 8.8f);
            Assert.That(resolver.TryResolveHorizontalItemCollision(new Vector3(10.65f, 1.0f, 8.8f), ref jambEnd, ref velJamb, 0.24f), Is.True);
        }

        [Test]
        public void T16_StairFlightSteps_ClimbSmoothlyToSecondFloor_AndArchPassageValidatesKeystoneRule()
        {
            // 13 basamakli kat merdiveni (0.0m -> 2.08m) + 2. kat 0.24x0.045m doseme kalasi
            var pieces = new RigidStructurePiece[14];
            for (int s = 0; s < 13; s++)
            {
                float stepTopY = (s + 1) * 0.16f;
                float stepZ = -1.20f + s * 0.22f;
                RigidStructurePiece tread = RigidStructurePiece.Create(
                    (uint)(s + 1), RigidTimberPieceKind.Plank, TimberWoodSpecies.Oak, 1.0f, 0.24f,
                    new Vector3(0f, stepTopY - 0.0225f, stepZ), Quaternion.Identity);
                tread.HalfExtents = new Vector3(0.50f, 0.0225f, 0.11f);
                pieces[s] = tread;
            }
            RigidStructurePiece landingPlank = RigidStructurePiece.Create(
                14u, RigidTimberPieceKind.Plank, TimberWoodSpecies.Oak, 1.0f, 0.24f,
                new Vector3(0f, 2.08f - 0.0225f, 1.75f), Quaternion.Identity);
            landingPlank.HalfExtents = new Vector3(0.50f, 0.0225f, 0.30f);
            pieces[13] = landingPlank;

            var resolver = new UniversalWorldSurfaceResolver();
            resolver.BindWorldSources(pieces, pieces.Length, null, null, 0, null, null);

            float prevY = 0f;
            for (int s = 0; s < 13; s++)
            {
                float z = -1.20f + s * 0.22f;
                Assert.That(resolver.TrySampleHighestSupportBelow(new Vector3(0f, prevY + 0.55f, z), prevY + 0.55f, 0.01f, out WorldSurfaceHit hit), Is.True);
                Assert.That(hit.SurfaceY, Is.GreaterThan(prevY));
                prevY = hit.SurfaceY;
            }
            Assert.That(resolver.TrySampleHighestSupportBelow(new Vector3(0f, 2.50f, 1.75f), 2.50f, 0.10f, out WorldSurfaceHit topHit), Is.True);
            Assert.That(topHit.SurfaceY, Is.EqualTo(2.08f).Within(0.02f));

            // Ekol 4 Kemer kurali (TimberStaticEquilibriumSolver): kilit tasi kilitlenince kalip guvenle sokulebilir
            Assert.That(
                TimberStaticEquilibriumSolver.CanStripArchOrFormworkSafely(
                    MortarType.Horasan, cureRatio01: 1.0f, isArchCentering: true, hasKeystoneLocked: true),
                Is.True);

            // Kararli-durum (steady-state) 0 B GC yuzey ve yatay carpisma sorgulari
            for (int w = 0; w < 8; w++)
            {
                _ = resolver.TrySampleHighestSupportBelow(new Vector3(0f, 2.50f, 1.75f), 2.50f, 0.10f, out _);
            }
            long b0 = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 64; i++)
            {
                _ = resolver.TrySampleHighestSupportBelow(new Vector3(0f, 2.50f, 1.75f), 2.50f, 0.10f, out _);
            }
            long alloc = GC.GetAllocatedBytesForCurrentThread() - b0;
            Assert.That(alloc, Is.EqualTo(0L), $"UniversalWorldSurfaceResolver steady-state queries must allocate 0 B, got {alloc} B.");
        }

        [Test]
        public void T17_ConstructionCatalog_MatchesAllNewClothRecipes_OrderIndependent_AndZeroCollisions()
        {
            Assert.That(PrimitiveSurvivalCraftingCatalog.BuildingMaterialRecipes.Length, Is.EqualTo(5));
            Assert.That(PrimitiveSurvivalCraftingCatalog.ConstructionClothRecipes.Length, Is.GreaterThanOrEqualTo(18));

            Span<CraftIngredientToken> tokens = stackalloc CraftIngredientToken[3];
            Span<int> counts = stackalloc int[3];

            foreach (ClothMatCraftMatch recipe in PrimitiveSurvivalCraftingCatalog.ConstructionClothRecipes)
            {
                tokens[0] = recipe.ReqToken2;
                tokens[1] = recipe.ReqToken1;
                tokens[2] = recipe.ReqToken0;
                counts[0] = recipe.ReqCount2;
                counts[1] = recipe.ReqCount1;
                counts[2] = recipe.ReqCount0;

                bool matched = PrimitiveSurvivalCraftingCatalog.TryMatchClothMatRecipe(tokens, counts, out ClothMatCraftMatch result);
                Assert.That(matched, Is.True, $"Failed to match construction recipe {recipe.OutputId}");
                Assert.That(result.OutputId, Is.EqualTo(recipe.OutputId));
                Assert.That(PrimitiveSurvivalCraftingCatalog.CanMatterCrystalCraftOutput(recipe.OutputId), Is.False);
            }
        }

        [Test]
        public void LimeMortarChain_FollowsDecisionA2_AndProcessedBlocks126To136_AreCrystalImmune()
        {
            Assert.That(MaterialIdCatalog.Limestone, Is.EqualTo(20));
            Assert.That(MaterialIdCatalog.IsCraftedItemBlockMaterial(MaterialIdCatalog.Limestone), Is.False);
            Assert.That(StructureMaterialCatalog.CanExtractOrShapeWithMatterCrystal(MaterialIdCatalog.Limestone), Is.True);

            Assert.That(PrimitiveSurvivalCraftingCatalog.TryGetBuildingProcessRecipe(PrimitiveCraftOutputId.QuicklimePowder, out BuildingProcessRecipe quicklime), Is.True);
            Assert.That(quicklime.Station, Is.EqualTo(CraftStationKind.LimeAndBrickKiln));
            Assert.That(quicklime.RequiredTempCelsius, Is.EqualTo(900.0f));

            Assert.That(PrimitiveSurvivalCraftingCatalog.TryGetBuildingProcessRecipe(PrimitiveCraftOutputId.SlakedLimePaste, out BuildingProcessRecipe slaked), Is.True);
            Assert.That(slaked.Station, Is.EqualTo(CraftStationKind.MortarSlakingTrough));

            Assert.That(PrimitiveSurvivalCraftingCatalog.TryGetBuildingProcessRecipe(PrimitiveCraftOutputId.LimeMortarMix, out BuildingProcessRecipe mortar), Is.True);
            Assert.That(mortar.LoadBearingCureSeconds, Is.EqualTo(240.0f));
            Assert.That(mortar.FullCureSeconds, Is.EqualTo(600.0f));
            Assert.That(mortar.OutputMaterialId, Is.EqualTo(MaterialIdCatalog.LimeMortarStoneWall));

            for (byte matId = MaterialIdCatalog.CutAshlarStone; matId <= MaterialIdCatalog.TimberShingleRoof; matId++)
            {
                Assert.That(MaterialIdCatalog.IsCraftedItemBlockMaterial(matId), Is.True);
                Assert.That(MaterialIdCatalog.IsCrystalVacuumImmune(matId), Is.True);
                Assert.That(StructureMaterialCatalog.CanExtractOrShapeWithMatterCrystal(matId), Is.False);
            }
        }

        [Test]
        public void SiteStationPlacementRules_Enforce120cmFireClearance_StoneFloor_AndChimneyInEnclosedRooms()
        {
            var registry = new SiteStationAndPileRegistry();

            // 1) Yuksek sicaklikli firin (MasonryKiln / GlassPotFurnace) yanici ahsap dosemede reddedilir
            Assert.That(
                registry.TryPlaceArchitecturalStation(
                    ArchitecturalStationType.MasonryKiln, Vector3.Zero, 0f,
                    isEnclosedInterior: true, isOnNonCombustibleFloor: false, hasChimneyOrVent: true,
                    distanceToCombustibleWallMeters: 2.0f, hasStoneFirebackOrCollar: false,
                    out _, out _),
                Is.False);

            // 2) Kapali odada bacasiz firin reddedilir
            Assert.That(
                registry.TryPlaceArchitecturalStation(
                    ArchitecturalStationType.GlassPotFurnace, Vector3.Zero, 0f,
                    isEnclosedInterior: true, isOnNonCombustibleFloor: true, hasChimneyOrVent: false,
                    distanceToCombustibleWallMeters: 2.0f, hasStoneFirebackOrCollar: false,
                    out _, out _),
                Is.False);

            // 3) Yanici ahsap duvara < 1.20m mesafede tas yangin kalkani yoksa reddedilir
            Assert.That(
                registry.TryPlaceArchitecturalStation(
                    ArchitecturalStationType.MasonryKiln, Vector3.Zero, 0f,
                    isEnclosedInterior: true, isOnNonCombustibleFloor: true, hasChimneyOrVent: true,
                    distanceToCombustibleWallMeters: 0.90f, hasStoneFirebackOrCollar: false,
                    out _, out string fireErr),
                Is.False);
            Assert.That(fireErr, Does.Contain("1.20"));

            // 4) >= 1.20m mesafe VEYA tas yangin kalkani + tas zemin + baca ile izin verilir
            Assert.That(
                registry.TryPlaceArchitecturalStation(
                    ArchitecturalStationType.MasonryKiln, Vector3.Zero, 0f,
                    isEnclosedInterior: true, isOnNonCombustibleFloor: true, hasChimneyOrVent: true,
                    distanceToCombustibleWallMeters: 1.20f, hasStoneFirebackOrCollar: false,
                    out _, out _),
                Is.True);

            Assert.That(
                registry.TryPlaceArchitecturalStation(
                    ArchitecturalStationType.GlassPotFurnace, new Vector3(4f, 0f, 0f), 0f,
                    isEnclosedInterior: true, isOnNonCombustibleFloor: true, hasChimneyOrVent: true,
                    distanceToCombustibleWallMeters: 0.0f, hasStoneFirebackOrCollar: true,
                    out _, out _),
                Is.True);

            // 5) Dumansiz mekanik tezgahlar (MasonsChiselTable, SteelRebarBench) kapali ahsap atolyede serbesttir
            Assert.That(
                registry.TryPlaceArchitecturalStation(
                    ArchitecturalStationType.MasonsChiselTable, new Vector3(8f, 0f, 0f), 0f,
                    isEnclosedInterior: true, isOnNonCombustibleFloor: false, hasChimneyOrVent: false,
                    distanceToCombustibleWallMeters: 0.0f, hasStoneFirebackOrCollar: false,
                    out _, out _),
                Is.True);
        }

        [Test]
        public void SurvivalRecipeBookCatalog_PreservesFiveTabs_AndDocumentsNewMaterialsA2AndA3()
        {
            Assert.That(SurvivalRecipeBookCatalog.TabCount, Is.EqualTo(5));
            Assert.That(SurvivalRecipeBookCatalog.Tabs.Length, Is.EqualTo(5));

            Assert.That(SurvivalRecipeBookCatalog.TryFindEntryById("mat_limestone_and_lime_chain", out SurvivalRecipeBookEntry limeEntry), Is.True);
            Assert.That(limeEntry.StepByStepGuide, Does.Contain("240 sn"));
            Assert.That(limeEntry.StepByStepGuide, Does.Contain("600 sn"));
            Assert.That(limeEntry.Title, Does.Contain("Limestone ID=20"));

            Assert.That(SurvivalRecipeBookCatalog.TryFindEntryById("mat_ashlar_brick_tile_glass", out SurvivalRecipeBookEntry craftedEntry), Is.True);
            Assert.That(craftedEntry.StepByStepGuide, Does.Contain("126"));
            Assert.That(craftedEntry.StepByStepGuide, Does.Contain("136"));
            Assert.That(craftedEntry.StepByStepGuide, Does.Contain("CrystalImmune"));

            Assert.That(SurvivalRecipeBookCatalog.TryFindEntryById("craft_construction_hand_tools", out _), Is.True);
            Assert.That(SurvivalRecipeBookCatalog.TryFindEntryById("craft_doors_windows_stairs_interior", out _), Is.True);
            Assert.That(SurvivalRecipeBookCatalog.TryFindEntryById("mind_building_stations_kilns", out _), Is.True);
            Assert.That(SurvivalRecipeBookCatalog.TryFindEntryById("mind_site_logistics_scaffold_crane", out _), Is.True);
            Assert.That(SurvivalRecipeBookCatalog.TryFindEntryById("mind_interior_fireplace_workshops", out SurvivalRecipeBookEntry interiorEntry), Is.True);
            Assert.That(interiorEntry.StepByStepGuide, Does.Contain("1.20 m"));
            Assert.That(interiorEntry.StepByStepGuide, Does.Contain("1.95 m"));
        }
    }
}
