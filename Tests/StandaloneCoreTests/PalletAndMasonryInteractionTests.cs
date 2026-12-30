#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using System.Runtime.CompilerServices;
using NUnit.Framework;
using Stratocraft.Character;
using Stratocraft.Core.Constants;
using Stratocraft.Core.Logging;
using Stratocraft.Inventory.Systems;
using Stratocraft.Networking.Replication;
using Stratocraft.Physics.Materials;
using Stratocraft.Physics.RigidTimber;
using Stratocraft.Voxel.Data;
using Stratocraft.Voxel.Jobs;

namespace Stratocraft.StandaloneCoreTests
{
    /// <summary>
    /// Faz U2 / U4 / U5 / U7 (DOK1 İP-3..İP-6, DOK4 §3, §5, §8.1, §8.3–§8.4) Sözleşme Testleri:
    /// - T-U19: Palet [E] ile elden/BrickHod'dan 64'lük çapraz küp istif doldurma + [F4] [Shift+E] anında 64/64 doldurma.
    /// - T-U20: 0/64 boşalan paletin kilitli MaterialId sıfırlaması ve malzeme uyumsuzluğu reddi ([U2-CARRY] op=PalletReject).
    /// - T-U21: Survival'da dolu palet [P] ışınlamasının (~223 kg) reddi, boş palet (18 kg) taşıma ve PalletSled ile fiziksel çekme.
    /// - T-U22: Kırılan / altı kazılan dolu paletten tüm 64 tuğlanın sıfır silinmeyle (0 kayıp) düşmesi.
    /// - T-U23: MasonryKiln ham "2 Kil + 1 Kum" kısayolunun reddi (yalnızca kurumuş yeşil tuğla/kiremit), [B] Sekme 5 sihirli üretim kilidi.
    /// - T-U24: ToolTrowel etkileşim ayrımı (Site-Link / Sıva-Boya / 2B Sürükle / Kucaktan Tekil), 0 sessiz tuğla↔taş düşüşü, harç bittiğinde kırmızı hayalet ve [F2] ayrık palet etiket/renkleri.
    /// - Ek U7 doğrulamaları: 11 yeni Faz U7 COLOR_0 .glb kaydı, merkezi PhysicalCarryState + Save/Load v5, derinleştirilmiş istasyonlar ve RUDP kancaları.
    /// </summary>
    [TestFixture]
    public sealed class PalletAndMasonryInteractionTests
    {
        private readonly List<string> _capturedLogs = new(64);

        [SetUp]
        public void SetUp()
        {
            _capturedLogs.Clear();
            RevisionDiagnosticLogger.Enabled = true;
            RevisionDiagnosticLogger.Clear();
            RevisionDiagnosticLogger.TestSink = msg => _capturedLogs.Add(msg);
        }

        [TearDown]
        public void TearDown()
        {
            RevisionDiagnosticLogger.TestSink = null;
            RevisionDiagnosticLogger.Enabled = true;
            RevisionDiagnosticLogger.Clear();
            _capturedLogs.Clear();
        }

        // =====================================================================
        // T-U19: Palet [E] 64'lük Çapraz İstif Doldurma + [F4] Anında 64/64
        // =====================================================================
        [Test]
        public void T_U19_PalletDirectDeposit_64CrossTieMesh_And_CreativeShiftEInstantFill()
        {
            var reg = new SiteStationAndPileRegistry();
            Assert.That(reg.TryCreateSiteMaterialPile(
                SiteMaterialPileKind.StoneBrickPallet,
                MaterialIdCatalog.Air,
                new Vector3(4f, 0f, 4f),
                initialCount: 0,
                out uint palletId), Is.True);

            // 1) Kucaktan (4 FiredBrick) + BrickHod'dan (12 FiredBrick) doğrudan [E] ile dizme
            PhysicalCarryState handCarry = default;
            Assert.That(handCarry.TryPickupBulkOrSingleObject(
                CarryKind.BrickStack, CanonicalInventoryItemIds.FiredBrick, count: 4), Is.True);

            Assert.That(reg.TryDepositFromCarryIntoSitePile(
                palletId, ref handCarry, maxUnits: 4, out int dep1, out string fb1), Is.True);
            Assert.That(dep1, Is.EqualTo(4));
            Assert.That(handCarry.IsCarrying, Is.False, "4 tuğlanın tamamı palete dizilince eller serbest kalmalıdır.");
            Assert.That(fb1, Does.Contain("Tuğla Paleti"));

            PhysicalCarryState hodCarry = default;
            Assert.That(hodCarry.TryPickupBulkOrSingleObject(
                CarryKind.BrickHod, CanonicalInventoryItemIds.FiredBrick, count: 12), Is.True);
            Assert.That(reg.TryDepositFromCarryIntoSitePile(
                palletId, ref hodCarry, maxUnits: 12, out int dep2, out _), Is.True);
            Assert.That(dep2, Is.EqualTo(12));
            Assert.That(hodCarry.Kind, Is.EqualTo(CarryKind.BrickHod), "Boşalan BrickHod omuzda kalmalıdır.");
            Assert.That(hodCarry.TotalUnitCount, Is.EqualTo(0));

            Assert.That(reg.TryGetSitePileById(palletId, out SiteMaterialPileRecord midRec), Is.True);
            Assert.That(midRec.CurrentCount, Is.EqualTo(16));
            Assert.That(midRec.MaterialId, Is.EqualTo(MaterialIdCatalog.FiredClayBrick));

            // 2) [F4] [Shift+E] anında 64/64 doldurma + 64 ayrık 3B çapraz-istif tuğla mesh doğrulaması
            PhysicalCarryState emptyCarry = default;
            Assert.That(reg.TryDepositFromCarryIntoSitePile(
                palletId, ref emptyCarry, maxUnits: 64, out int depCreative, out string fbCreative, isCreativeInstantFill: true), Is.True);
            Assert.That(depCreative, Is.EqualTo(48));
            Assert.That(fbCreative, Does.Contain("64/64"));

            Assert.That(reg.TryGetSitePileById(palletId, out SiteMaterialPileRecord fullRec), Is.True);
            Assert.That(fullRec.CurrentCount, Is.EqualTo(64));

            var meshTris = new List<FacetedVoxelTriangle>(1024);
            int emittedBricks = SitePileMeshBuilder.BuildDynamicFillMesh(meshTris, in fullRec);
            Assert.That(emittedBricks, Is.EqualTo(64), "64/64 dolu tuğla paleti tam 64 ayrık 3B tuğla (4 kat × 16, 90° çapraz istif) üretmelidir.");
            Assert.That(meshTris.Count, Is.EqualTo(64 * 12));
        }

        // =====================================================================
        // T-U20: 0/64 Boş Palet Malzeme Sıfırlama & Malzeme Uyumsuzluğu Reddi
        // =====================================================================
        [Test]
        public void T_U20_EmptyPalletMaterialReset_And_MaterialMismatchRejection()
        {
            var reg = new SiteStationAndPileRegistry();
            reg.TryCreateSiteMaterialPile(
                SiteMaterialPileKind.StoneBrickPallet,
                MaterialIdCatalog.FiredClayBrick,
                Vector3.Zero,
                initialCount: 8,
                out uint palletId);

            // 1) Tuğla yüklü palete Kesme Taş koymaya çalışma -> RED + [U2-CARRY] op=PalletReject
            PhysicalCarryState ashlarCarry = default;
            Assert.That(ashlarCarry.TryPickupBulkOrSingleObject(
                CarryKind.AshlarBlock, CanonicalInventoryItemIds.AshlarBlock, count: 1), Is.True);

            _capturedLogs.Clear();
            Assert.That(reg.TryDepositFromCarryIntoSitePile(
                palletId, ref ashlarCarry, maxUnits: 1, out int mismatchDep, out string mismatchMsg), Is.False);
            Assert.That(mismatchDep, Is.EqualTo(0));
            Assert.That(mismatchMsg, Does.Contain("boş palet"));
            Assert.That(ashlarCarry.TotalUnitCount, Is.EqualTo(1), "Reddedilen kesme taş elde korunmalıdır.");
            Assert.That(_capturedLogs.Exists(l => l.Contains("[U2-CARRY]") && l.Contains("op=PalletReject")), Is.True);

            // 2) Paleti 0/64 boşaltınca kilitli MaterialId sıfırlanır (Air) -> artık Kesme Taş kabul eder!
            Assert.That(reg.TryConsumeFromSpecificSitePile(palletId, 8, out int rem), Is.True);
            Assert.That(rem, Is.EqualTo(0));
            Assert.That(reg.TryGetSitePileById(palletId, out SiteMaterialPileRecord emptiedRec), Is.True);
            Assert.That(emptiedRec.MaterialId, Is.EqualTo(MaterialIdCatalog.Air), "0/64 boşalınca kilitli MaterialId sıfırlanmalıdır.");

            Assert.That(reg.TryDepositFromCarryIntoSitePile(
                palletId, ref ashlarCarry, maxUnits: 1, out int ashlarDep, out _), Is.True);
            Assert.That(ashlarDep, Is.EqualTo(1));
            Assert.That(reg.TryGetSitePileById(palletId, out SiteMaterialPileRecord reusedRec), Is.True);
            Assert.That(reusedRec.MaterialId, Is.EqualTo(MaterialIdCatalog.CutAshlarStone));
            Assert.That(reusedRec.CurrentCount, Is.EqualTo(1));
        }

        // =====================================================================
        // T-U21: Survival Dolu Palet [P] Reddi (~223 kg), Boş Palet (18 kg) & PalletSled
        // =====================================================================
        [Test]
        public void T_U21_LoadedPalletTeleportRejectedInSurvival_EmptyPalletCarriable_And_PalletSledHaul()
        {
            var reg = new SiteStationAndPileRegistry();
            Vector3 startPos = new Vector3(10f, 0f, 10f);
            Vector3 destPos = new Vector3(22f, 0f, 15f);

            reg.TryCreateSiteMaterialPile(
                SiteMaterialPileKind.StoneBrickPallet,
                MaterialIdCatalog.FiredClayBrick,
                startPos,
                initialCount: 64,
                out uint loadedPalletId);

            // 1) Survival'da dolu 64'lük palet (~222.8 -> 223 kg): [P] ile ışınlama KESİNLİKLE REDDEDİLİR!
            _capturedLogs.Clear();
            Assert.That(reg.TryRelocateSiteMaterialPile(
                loadedPalletId, destPos, isCreativeMode: false, usingPalletSled: false, out _, out string rejectFb), Is.False);
            Assert.That(rejectFb, Does.Contain("223 kg"));
            Assert.That(rejectFb, Does.Contain("PalletSled"));
            Assert.That(reg.TryGetSitePileById(loadedPalletId, out SiteMaterialPileRecord unchanged), Is.True);
            Assert.That(unchanged.Position, Is.EqualTo(startPos), "Reddedilen palet yerinden kımıldamamalıdır.");
            Assert.That(_capturedLogs.Exists(l => l.Contains("[U2-CARRY]") && l.Contains("LoadedPalletTeleportBlocked")), Is.True);

            // 2) Palet Kızağı (PalletSled) ile dolu palet fiziksel olarak çekilebilir (dik yokuş > 14° hariç)!
            Assert.That(reg.TryCreatePalletSled(startPos + new Vector3(1.0f, 0f, 0f), 0f, out uint sledId), Is.True);
            Assert.That(reg.TryLoadPalletOntoSled(sledId, loadedPalletId, out string sledLoadFb), Is.True);
            Assert.That(sledLoadFb, Does.Contain("Palet Kızağına"));

            Assert.That(reg.TryMovePalletSled(sledId, destPos, upslopeAngleDeg: 22f, out _, out string slopeReject), Is.False);
            Assert.That(slopeReject, Does.Contain("14°"));

            Assert.That(reg.TryMovePalletSled(sledId, destPos, upslopeAngleDeg: 5f, out float haulSpeed, out _), Is.True);
            Assert.That(haulSpeed, Is.EqualTo(SiteStationAndPileRegistry.DefaultPalletSledHaulSpeedMultiplier).Within(1e-4f));
            Assert.That(reg.TryUnloadPalletFromSled(sledId, destPos, out uint unloadedId), Is.True);
            Assert.That(unloadedId, Is.EqualTo(loadedPalletId));
            Assert.That(reg.TryGetSitePileById(loadedPalletId, out SiteMaterialPileRecord hauledRec), Is.True);
            Assert.That(hauledRec.Position, Is.EqualTo(destPos));

            // 3) Boş palet (18 kg): Survival'da iki elle taşınabilir!
            reg.TryCreateSiteMaterialPile(
                SiteMaterialPileKind.StoneBrickPallet,
                MaterialIdCatalog.Air,
                startPos,
                initialCount: 0,
                out uint emptyPalletId);
            Assert.That(reg.CanRelocateSiteMaterialPile(emptyPalletId, isCreativeMode: false, usingPalletSled: false, out float emptyMassKg, out _), Is.True);
            Assert.That(emptyMassKg, Is.EqualTo(18.0f).Within(1e-3f));
            Assert.That(reg.TryRelocateSiteMaterialPile(emptyPalletId, destPos, isCreativeMode: false, usingPalletSled: false, out _, out _), Is.True);

            // 4) [F4] Yaratıcı Modda dolu palet hızlı test taşımasına izin verir
            Assert.That(reg.CanRelocateSiteMaterialPile(loadedPalletId, isCreativeMode: true, usingPalletSled: false, out _, out _), Is.True);
        }

        // =====================================================================
        // T-U22: Kırılan / Altı Kazılan Palet Tüm 64 Tuğlayı 0 Kayıpla Düşürür
        // =====================================================================
        [Test]
        public void T_U22_BrokenOrUnderminedPallet_DropsAll64BricksWithZeroDeletion()
        {
            var reg = new SiteStationAndPileRegistry();
            reg.TryCreateSiteMaterialPile(
                SiteMaterialPileKind.StoneBrickPallet,
                MaterialIdCatalog.FiredClayBrick,
                new Vector3(3f, 2f, 3f),
                initialCount: 64,
                out uint palletId);

            Span<PhysicalCarryDropItem> drops = stackalloc PhysicalCarryDropItem[4];
            Assert.That(reg.TryBreakOrUndermineSitePile(
                palletId, drops, out int entryCount, out int totalDropped, out string breakFb), Is.True);

            Assert.That(entryCount, Is.EqualTo(1));
            Assert.That(totalDropped, Is.EqualTo(64), "64 tuğlanın tek bir adedi bile silinmemelidir!");
            Assert.That(drops[0].Entry.ItemKindId, Is.EqualTo(CanonicalInventoryItemIds.FiredBrick));
            Assert.That(drops[0].Entry.Count, Is.EqualTo(64));
            Assert.That(breakFb, Does.Contain("64"));
            Assert.That(reg.TryGetSitePileById(palletId, out _), Is.False, "Kırılan palet kaydı pasifleşmelidir.");
            Assert.That(reg.ActiveSitePileCount, Is.EqualTo(0));
        }

        // =====================================================================
        // T-U23: MasonryKiln Ham Kil Kısayolu Reddi & [B] Sekme 5 Sihirli Üretim Kilidi
        // =====================================================================
        [Test]
        public void T_U23_MasonryKilnRejectsRawClayShortcut_RequiresDriedGreenBricks_And_Tab5MagicCraftGated()
        {
            // 1) Survival'da MasonryKiln ham "2 Kil + 1 Kum" kısayolunu reddeder; yalnızca kurumuş yeşil tuğla kabul eder
            Assert.That(SiteStationAndPileRegistry.ValidateMasonryKilnAllowsRawClayShortcut(isCreativeMode: false, out string rawReject), Is.False);
            Assert.That(rawReject, Does.Contain("BrickMold"));
            Assert.That(rawReject, Does.Contain("BrickDryingRack"));
            Assert.That(SiteStationAndPileRegistry.ValidateMasonryKilnAllowsRawClayShortcut(isCreativeMode: true, out _), Is.True);

            var reg = new SiteStationAndPileRegistry();
            Assert.That(reg.TryPlaceArchitecturalStation(
                ArchitecturalStationType.MasonryKiln, Vector3.Zero, 0f,
                isEnclosedInterior: false, isOnNonCombustibleFloor: true, hasChimneyOrVent: true,
                distanceToCombustibleWallMeters: 4.0f, hasStoneFirebackOrCollar: true,
                out uint kilnStationId, out _), Is.True);

            // Kerpiç (Adobe) fırına reddedilir
            Span<DryingBrickSlot> adobeBatch = stackalloc DryingBrickSlot[16];
            for (int i = 0; i < 16; i++)
            {
                adobeBatch[i] = DryingBrickSlot.CreateGreen(isAdobe: true, isTile: false);
                adobeBatch[i].Moisture01 = 0.05f;
            }
            Assert.That(reg.TryLoadDriedGreenBricksIntoMasonryKiln(kilnStationId, adobeBatch, fuelUnits: 4, out _), Is.False);

            // 16 kurumuş yeşil tuğla kalıcı MasonryKiln'e (%40 yakıt tasarrufu: 3 yakıt yeter!) yüklenir
            Span<DryingBrickSlot> driedBricks16 = stackalloc DryingBrickSlot[16];
            for (int i = 0; i < 16; i++)
            {
                driedBricks16[i] = DryingBrickSlot.CreateGreen(isAdobe: false, isTile: false);
                driedBricks16[i].Moisture01 = 0.05f;
            }
            Assert.That(reg.TryLoadDriedGreenBricksIntoMasonryKiln(kilnStationId, driedBricks16, fuelUnits: 3, out string okMsg), Is.True);
            Assert.That(okMsg, Does.Contain("%40 yakıt tasarrufu"));

            // 2) [B] Sekme 5: Survival'da tek-tık sihirli üretim KAPALI; tüm ekipman/istasyonlar fiziksel tezgah/şablona yönlendirilir!
            Assert.That(Stage1SurvivalRecipeBookUi.AllowsTab5DirectMagicCraft(isCreativeMode: false), Is.False);
            Assert.That(Stage1SurvivalRecipeBookUi.AllowsTab5DirectMagicCraft(isCreativeMode: true), Is.True);
            Assert.That(Stage1SurvivalRecipeBookUi.ResolvePhysicalAssemblyStationGuideForItem(CanonicalInventoryItemIds.BrickHod),
                Does.Contain("CarpentryAssemblyBench"));
            Assert.That(Stage1SurvivalRecipeBookUi.ResolvePhysicalAssemblyStationGuideForItem(CanonicalInventoryItemIds.LogAndSteelCart),
                Does.Contain("BlacksmithWeldingBench"));
            Assert.That(Stage1SurvivalRecipeBookUi.ResolvePhysicalAssemblyStationGuideForItem(CanonicalInventoryItemIds.ConcreteMixingTrough),
                Does.Contain("On-Site Blueprint Assembly"));
        }

        // =====================================================================
        // T-U24: ToolTrowel Ayrımı, 0 Sessiz Tuğla↔Taş Düşüşü, Kırmızı Hayalet & [F2] Renkler
        // =====================================================================
        [Test]
        public void T_U24_ToolTrowelSeparation_NoSilentBrickAshlarFallback_RedGhostWhenMortarEmpty_And_DistinctPalletLabels()
        {
            PhysicalCarryState emptyHands = default;

            // 1) ToolTrowel + Palet/Tekne RMB -> YALNIZCA Site-Link (asla sıva değil!)
            ToolTrowelActionKind linkAct = ToolTrowelInteractionPolicy.ResolveAction(
                holdingToolTrowel: true, in emptyHands,
                isAimingAtPalletOrTrough: true, isAimingAtWall: false, isRmbHoldDragging: false,
                hasLinkedBrickPallet: false, linkedPalletMaterialId: 0, linkedPalletStockCount: 0,
                hasMortarAvailable: false, isCreativeMode: false,
                out _, out bool linkRedGhost, out _);
            Assert.That(linkAct, Is.EqualTo(ToolTrowelActionKind.SiteLinkPalletOrTrough));
            Assert.That(linkRedGhost, Is.False);

            // 2) ToolTrowel + Duvar Tek RMB -> YALNIZCA Sıva / Boya (+ HUD renk kartelası)
            ToolTrowelActionKind plasterAct = ToolTrowelInteractionPolicy.ResolveAction(
                holdingToolTrowel: true, in emptyHands,
                isAimingAtPalletOrTrough: false, isAimingAtWall: true, isRmbHoldDragging: false,
                hasLinkedBrickPallet: true, linkedPalletMaterialId: MaterialIdCatalog.FiredClayBrick, linkedPalletStockCount: 64,
                hasMortarAvailable: true, isCreativeMode: false,
                out _, out _, out _);
            Assert.That(plasterAct, Is.EqualTo(ToolTrowelActionKind.PlasterOrPaintWall));
            Assert.That(ToolTrowelInteractionPolicy.FormatPaintColorHudSwatch(2), Does.Contain("#BC5C3E"));

            // 3) ToolTrowel + Basılı-Tut RMB Sürükle: Harç bittiğinde KIRMIZI HAYALET + "Harç bitti!" (0 sessiz geçiş!)
            ToolTrowelActionKind noMortarAct = ToolTrowelInteractionPolicy.ResolveAction(
                holdingToolTrowel: true, in emptyHands,
                isAimingAtPalletOrTrough: false, isAimingAtWall: false, isRmbHoldDragging: true,
                hasLinkedBrickPallet: true, linkedPalletMaterialId: MaterialIdCatalog.FiredClayBrick, linkedPalletStockCount: 32,
                hasMortarAvailable: false, isCreativeMode: false,
                out byte matOnEmptyMortar, out bool mortarRedGhost, out string mortarFb);
            Assert.That(noMortarAct, Is.EqualTo(ToolTrowelActionKind.BlockedMortarEmptyRedGhost));
            Assert.That(mortarRedGhost, Is.True);
            Assert.That(matOnEmptyMortar, Is.EqualTo(MaterialIdCatalog.Air));
            Assert.That(mortarFb, Does.Contain("Harç bitti"));

            // 4) Bağlı Tuğla Paleti bittiğinde (0/64): Kesme Taşa sessiz geri düşüş YASAK!
            ToolTrowelActionKind emptyBrickAct = ToolTrowelInteractionPolicy.ResolveAction(
                holdingToolTrowel: true, in emptyHands,
                isAimingAtPalletOrTrough: false, isAimingAtWall: false, isRmbHoldDragging: true,
                hasLinkedBrickPallet: true, linkedPalletMaterialId: MaterialIdCatalog.FiredClayBrick, linkedPalletStockCount: 0,
                hasMortarAvailable: true, isCreativeMode: false,
                out byte matOnEmptyBrick, out bool brickRedGhost, out string brickFb);
            Assert.That(emptyBrickAct, Is.EqualTo(ToolTrowelActionKind.BlockedLinkedStockEmptyNoSilentFallback));
            Assert.That(brickRedGhost, Is.True);
            Assert.That(matOnEmptyBrick, Is.EqualTo(MaterialIdCatalog.Air));
            Assert.That(brickFb, Does.Contain("sessizce geçilmez"));

            // 5) Hem bağlı tuğla hem harç varken sürükleme -> birebir FiredClayBrick 2B örme!
            ToolTrowelActionKind dragOkAct = ToolTrowelInteractionPolicy.ResolveAction(
                holdingToolTrowel: true, in emptyHands,
                isAimingAtPalletOrTrough: false, isAimingAtWall: false, isRmbHoldDragging: true,
                hasLinkedBrickPallet: true, linkedPalletMaterialId: MaterialIdCatalog.FiredClayBrick, linkedPalletStockCount: 32,
                hasMortarAvailable: true, isCreativeMode: false,
                out byte resolvedDragMat, out bool okRedGhost, out _);
            Assert.That(dragOkAct, Is.EqualTo(ToolTrowelActionKind.Drag2DMasonryWall));
            Assert.That(okRedGhost, Is.False);
            Assert.That(resolvedDragMat, Is.EqualTo(MaterialIdCatalog.FiredClayBrick));

            // 6) Kucakta fiziksel tuğla varken RMB -> Tekil kuru / tamir yerleştirme
            PhysicalCarryState handBrick = default;
            handBrick.TryPickupBulkOrSingleObject(CarryKind.BrickStack, CanonicalInventoryItemIds.FiredBrick, count: 2);
            ToolTrowelActionKind dryPlaceAct = ToolTrowelInteractionPolicy.ResolveAction(
                holdingToolTrowel: false, in handBrick,
                isAimingAtPalletOrTrough: false, isAimingAtWall: true, isRmbHoldDragging: false,
                hasLinkedBrickPallet: false, linkedPalletMaterialId: 0, linkedPalletStockCount: 0,
                hasMortarAvailable: false, isCreativeMode: false,
                out byte dryMat, out _, out _);
            Assert.That(dryPlaceAct, Is.EqualTo(ToolTrowelActionKind.SingleBrickDryOrRepairPlacement));
            Assert.That(dryMat, Is.EqualTo(MaterialIdCatalog.FiredClayBrick));

            // 7) [F2] Ayrık Palet Etiket ve RGB Renkleri (Tuğla terakota kırmızı, Kesme Taş açık gri/krem, Kiremit kavisli kırmızı)
            var brickPallet = new SiteMaterialPileRecord { Kind = SiteMaterialPileKind.StoneBrickPallet, MaterialId = MaterialIdCatalog.FiredClayBrick, CurrentCount = 64, MaxCapacity = 64 };
            var ashlarPallet = new SiteMaterialPileRecord { Kind = SiteMaterialPileKind.StoneBrickPallet, MaterialId = MaterialIdCatalog.CutAshlarStone, CurrentCount = 64, MaxCapacity = 64 };
            var tilePallet = new SiteMaterialPileRecord { Kind = SiteMaterialPileKind.StoneBrickPallet, MaterialId = MaterialIdCatalog.RoofClayTile, CurrentCount = 64, MaxCapacity = 64 };

            SiteStationAndPileRegistry.ResolveDistinctPalletLabelAndRgb(in brickPallet, out string bLbl, out byte br, out byte bg, out byte bb);
            SiteStationAndPileRegistry.ResolveDistinctPalletLabelAndRgb(in ashlarPallet, out string aLbl, out byte ar, out byte ag, out byte ab);
            SiteStationAndPileRegistry.ResolveDistinctPalletLabelAndRgb(in tilePallet, out string tLbl, out byte tr, out byte tg, out byte tb);

            Assert.That(bLbl, Does.Contain("Tuğla"));
            Assert.That((br, bg, bb), Is.EqualTo(((byte)188, (byte)92, (byte)62)));
            Assert.That(aLbl, Does.Contain("Kesme Taş"));
            Assert.That((ar, ag, ab), Is.EqualTo(((byte)207, (byte)198, (byte)178)));
            Assert.That(tLbl, Does.Contain("Kiremit"));
            Assert.That((tr, tg, tb), Is.EqualTo(((byte)178, (byte)76, (byte)50)));
        }

        // =====================================================================
        // FAZ U7: 11 Yeni UV-Free COLOR_0 GLB Kaydı & Disk Doğrulaması
        // =====================================================================
        [Test]
        public void FazU7_All11NewGlbAssets_RegisteredWithColor0Lut_And_ExistOnDisk_ZeroGcLookup()
        {
            string[] expectedU7Assets =
            {
                "BrickMold1",
                "BrickMold4",
                "CurvedTileMold",
                "BrickDryingRack",
                "CarpentryAssemblyBench",
                "BlacksmithWeldingBench",
                "ToolBroadaxe",
                "ToolFroeWedge",
                "IronHingeHardware",
                "LeatherStrapHinge",
                "PalletSled"
            };

            Assert.That(StructureRoleGlbRegistry.RealismCraftU7GlbAssetCount, Is.EqualTo(11));
            Assert.That(StructureRoleGlbRegistry.TotalGlbAssetCount, Is.EqualTo(65 + 23 + 11));
            Assert.That(StructureRoleGlbRegistry.RealismCraftU7AssetsSpan.Length, Is.EqualTo(11));

            for (int i = 0; i < expectedU7Assets.Length; i++)
            {
                string name = expectedU7Assets[i];
                Assert.That(StructureRoleGlbRegistry.TryGetRealismCraftU7Metadata(name, out StructureGlbAssetMetadata meta), Is.True, $"Missing U7 GLB registration: {name}");
                Assert.That(meta.UsesMaterialIdColor0, Is.True, $"{name} must use UV-free COLOR_0 LUT (+0.0 MB VRAM).");
                Assert.That(StructureRoleGlbRegistry.TryResolveRealismCraftU7GlbDiskPath(name, out string diskPath), Is.True);
                Assert.That(File.Exists(diskPath), Is.True, $"Expected U7 .glb file on disk: {diskPath}");
            }

            // Steady-state 0 B GC lookup kontrolü (warm-up + NoInlining ölçüm)
            MeasureU7GlbLookupLoop(8);
            _ = GC.GetAllocatedBytesForCurrentThread();
            long before = GC.GetAllocatedBytesForCurrentThread();
            int hits = MeasureU7GlbLookupLoop(200);
            long after = GC.GetAllocatedBytesForCurrentThread();
            Assert.That(hits, Is.EqualTo(400));
            Assert.That(after - before, Is.EqualTo(0L), "U7 GLB lookup must be 0 B GC.");
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static int MeasureU7GlbLookupLoop(int iterations)
        {
            int count = 0;
            for (int i = 0; i < iterations; i++)
            {
                if (StructureRoleGlbRegistry.TryGetRealismCraftU7AssetId("BrickDryingRack", out _)) count++;
                if (StructureRoleGlbRegistry.TryGetRealismCraftU7GlbPath("PalletSled", out _)) count++;
            }
            return count;
        }

        // =====================================================================
        // FAZ U2: ShoulderAndBrickHodCarryCore Merkezi PhysicalCarryState Kilidi
        // =====================================================================
        [Test]
        public void FazU2_ShoulderAndBrickHodCarryCore_CentralizedLock_MixedWood_HeavyRoll_And_SaveV5()
        {
            var core = new ShoulderAndBrickHodCarryCore();

            // 1) Boş ellerde 950 kg yaş Meşe düz zeminde 0.20x hızla yuvarlanabilir; yokuşta reddedilir
            Assert.That(core.CanRollHeavyLog(950f, upslopeAngleDeg: 0f, out float rollSpeed, out _), Is.True);
            Assert.That(rollSpeed, Is.EqualTo(0.20f).Within(1e-4f));
            Assert.That(core.CanRollHeavyLog(950f, upslopeAngleDeg: 18f, out _, out _), Is.False);

            // 2) En fazla 3 karışık ağaç türü/kesitli kalas yükleme -> tüm menü/hotbar/alet/merdiven kilitli!
            Assert.That(core.TryPickupPhysicalTimberBoard(woodSpeciesId: 9, MaterialIdCatalog.OakWood, 0.15f, 0.03f, 2.0f, 12f), Is.True);
            Assert.That(core.TryPickupPhysicalTimberBoard(woodSpeciesId: 4, MaterialIdCatalog.OakWood, 0.20f, 0.05f, 2.0f, 11f), Is.True);
            Assert.That(core.TryPickupPhysicalTimberBoard(woodSpeciesId: 1, MaterialIdCatalog.OakWood, 0.10f, 0.03f, 1.5f, 6f), Is.True);
            Assert.That(core.IsTwoHandsLockedByCarry, Is.True);
            Assert.That(core.CanSwitchHotbar, Is.False);
            Assert.That(core.CanUseToolsOrWeapons, Is.False);
            Assert.That(core.CanOpenMenus, Is.False);
            Assert.That(core.CanClimbVerticalLadderWithCurrentLoad(false, core.TotalShoulderCargoMassKg, true, out _), Is.False);

            // 3) Save/Load v5 104 B round-trip
            Span<byte> saveBuf = stackalloc byte[PhysicalCarryState.BinarySerializedSizeBytes];
            Assert.That(core.WriteActiveCarryStateV5(saveBuf), Is.EqualTo(PhysicalCarryState.BinarySerializedSizeBytes));

            var restored = new ShoulderAndBrickHodCarryCore();
            Assert.That(restored.TryReadActiveCarryStateV5(saveBuf), Is.True);
            Assert.That(restored.PhysicalCarry.Kind, Is.EqualTo(CarryKind.TimberBoardStack));
            Assert.That(restored.PhysicalCarry.SubEntryCount, Is.EqualTo(3));
            Assert.That(restored.TotalShoulderCargoMassKg, Is.EqualTo(29f).Within(1e-3f));

            // 4) [G] Acil Bırakma: 0.10 s geçiş süresi ve 0 kayıp + ıslak yeşil tuğla sert düşüşte ClayLump'a döner
            PhysicalCarryDropBatch boardDrop = restored.EmergencyDropPhysicalCarry(deformWetGreenBrickToClay: false);
            Assert.That(boardDrop.TotalDroppedUnitCount, Is.EqualTo(3));
            Assert.That(restored.EmergencyDropUnlockTimerSec, Is.EqualTo(0.10f).Within(1e-4f));
            restored.StepEmergencyDropUnlockTimer(0.11f);
            Assert.That(restored.CanSwitchHotbar, Is.True);

            Assert.That(restored.TryPickupPhysicalBulkOrObject(
                CarryKind.GreenBrickStack, CanonicalInventoryItemIds.FiredBrick, count: 2, unitMassKg: 3.8f, moisture01: 0.22f), Is.True);
            PhysicalCarryDropBatch wetDrop = restored.EmergencyDropPhysicalCarry(deformWetGreenBrickToClay: true);
            Assert.That(wetDrop.Count, Is.EqualTo(1));
            Assert.That(wetDrop[0].DegradedToClayLump, Is.True);
            Assert.That(wetDrop[0].Entry.ItemKindId, Is.EqualTo(CanonicalInventoryItemIds.ClayLump));

            // 5) BrickHod tek-el merdiven istisnası (<= 60 kg iken merdiven serbest, hotbar/alet kilitli!)
            restored.StepEmergencyDropUnlockTimer(0.2f);
            Assert.That(restored.TryLoadBrickHod(BrickHodPayloadKind.Bricks, 10, out int hodLoaded, out _), Is.True);
            Assert.That(hodLoaded, Is.EqualTo(10));
            Assert.That(restored.CanSwitchHotbar, Is.False);
            Assert.That(restored.CanClimbVerticalLadderWithCurrentLoad(false, restored.BrickHodMassKg, true, out _), Is.True);
        }

        // =====================================================================
        // FAZ U4: SiteStationAndPileRegistry Kalıp -> Kurutma -> ClampKiln & 3 İstasyon
        // =====================================================================
        [Test]
        public void FazU4_SiteRigRegistry_MoldDryClampKiln_Ashlar4Face_PotashGlass_And_HeatedSteel()
        {
            var reg = new SiteStationAndPileRegistry();

            // 1) BrickMold4 (kumla -> bas -> sıyır -> çıkar) -> BrickDryingRack (yağmur korumalı %22 -> %5) -> ClampKiln -> WoodAsh
            Assert.That(reg.TryPlaceBrickMold(BrickMoldKind.BrickMold4, Vector3.Zero, out uint moldId), Is.True);
            Assert.That(reg.TryPlaceBrickDryingRack(new Vector3(2f, 0f, 0f), 0f, isSheltered: true, out uint rackId), Is.True);

            Span<DryingBrickSlot> demolded = stackalloc DryingBrickSlot[4];
            for (int cycle = 0; cycle < 4; cycle++)
            {
                Assert.That(reg.TryStepBrickMoldOperation(moldId, true, false, false, false, false, 1f, demolded, out _, out _), Is.True);
                Assert.That(reg.TryStepBrickMoldOperation(moldId, false, true, false, false, false, 1f, demolded, out _, out _), Is.True);
                Assert.That(reg.TryStepBrickMoldOperation(moldId, false, false, true, false, false, 1f, demolded, out _, out _), Is.True);
                Assert.That(reg.TryStepBrickMoldOperation(moldId, false, false, false, true, false, 1f, demolded, out DemoldResult dRes, out _), Is.True);
                Assert.That(dRes.IntactGreenCount, Is.EqualTo(4));
                Assert.That(dRes.MoldRemainsIntact, Is.True);

                for (int b = 0; b < 4; b++)
                {
                    Assert.That(reg.TryLoadGreenBrickIntoDryingRack(rackId, in demolded[b], out _), Is.True);
                }
            }

            // Yağmur yağarken sundurmalı kurutma rafı %100 korur ve gerçek sürede (900s) kurutur
            reg.StepAllDryingRacks(dtSeconds: BrickAndCeramicProcessCore.SunnyDryDurationSeconds, ambientTempC: 22f, isRaining: true, rainIntensity01: 1.5f, out int rainMelted, out int frostCracked);
            Assert.That(rainMelted, Is.EqualTo(0));
            Assert.That(frostCracked, Is.EqualTo(0));

            Span<DryingBrickSlot> dry16 = stackalloc DryingBrickSlot[16];
            int withdrawn = reg.TryWithdrawDriedSlotsFromRack(rackId, dry16, requireFullyDry: true);
            Assert.That(withdrawn, Is.EqualTo(16));

            Assert.That(reg.TryAssembleClampKilnAtSite(new Vector3(5f, 0f, 0f), dry16, fuelUnits: 4, mudSealed: true, out uint clampId, out _), Is.True);
            Assert.That(reg.TryIgniteClampKilnAtSite(clampId), Is.True);
            reg.StepAllClampKilns(dtSeconds: BrickAndCeramicProcessCore.ClampKilnFiringDurationSec, forcedTargetTempC: 950f, ambientTempC: 20f);
            // Sıcakken çıplak elle alma -> 8 HP yanık!
            Assert.That(reg.TryUnloadClampKilnAtSite(clampId, 4, usingIronTongs: false, out KilnUnloadAttemptResult burnRes, out _, out _), Is.False);
            Assert.That(burnRes.BurnDamageHp, Is.EqualTo(8f).Within(1e-3f));

            // Soğuduktan sonra (< 65°C, ~660s) güvenli alma + WoodAsh çıkışı!
            reg.StepAllClampKilns(dtSeconds: 660f, ambientTempC: 20f);
            Assert.That(reg.TryUnloadClampKilnAtSite(clampId, 16, usingIronTongs: false, out KilnUnloadAttemptResult coolRes, out int woodAsh, out _), Is.True);
            Assert.That(coolRes.UnloadedCount, Is.EqualTo(16));
            Assert.That(woodAsh, Is.GreaterThanOrEqualTo(1));

            // 2) Derinleştirilmiş 3 İstasyon: 4-yüz Kesme Taş, Potaslı Cam, >900°C Çelik
            Assert.That(reg.TryPlaceArchitecturalStation(
                ArchitecturalStationType.MasonsChiselTable, Vector3.UnitX, 0f,
                false, true, true, 4f, true, out uint chiselId, out _), Is.True);
            Assert.That(reg.TryStepMasonsChisel4FaceAshlar(chiselId, 0, true, true, 1f, out _, out _), Is.False,
                "Ham taş yüklenmeden bedava kesme taş üretilmemelidir.");
            Assert.That(reg.TryLoadStationInput(chiselId, rawUnits: 1, fuelUnits: 0, attachBellows: false, out _), Is.True);
            for (int f = 0; f < 4; f++)
            {
                Assert.That(reg.TryStepMasonsChisel4FaceAshlar(chiselId, f, true, true, 1f, out int chips, out bool done), Is.True);
                Assert.That(chips, Is.EqualTo(1));
                Assert.That(done, Is.EqualTo(f == 3));
            }

            Assert.That(reg.TryPlaceArchitecturalStation(
                ArchitecturalStationType.GlassPotFurnace, Vector3.UnitZ, 0f,
                false, true, true, 4f, true, out uint glassId, out _), Is.True);
            var noPotash = new PotashGlassBatch { FineSandUnits = 2f, PotashUnits = 0f, LimeUnits = 0.5f, FurnaceTempC = 1260f, HasBellowsDraft = true };
            Assert.That(reg.TryStepPotashGlassFurnaceBatch(glassId, in noPotash, 10f, out _),
                Is.EqualTo(GlassMeltStatus.MissingPotashFluxRequires1700C));

            Assert.That(reg.TryPlaceArchitecturalStation(
                ArchitecturalStationType.SteelRebarBench, new Vector3(0f, 0f, 3f), 0f,
                false, true, true, 4f, true, out uint steelId, out _), Is.True);
            Assert.That(reg.TryLoadStationInput(steelId, rawUnits: 3, fuelUnits: 0, attachBellows: false, out _), Is.True);
            Assert.That(reg.TryStepHeatedSteelRebarBenchStrike(
                steelId, SteelForgeProductKind.SteelRebarBundle, ironStockUnits: 3, heatedTempC: 600f,
                hasTongs: true, hasForgeHammer: true, out bool coldRej, out _), Is.False);
            Assert.That(coldRej, Is.True, "<= 900°C soğuk demir dövme kesin olarak reddedilmelidir.");
        }

        // =====================================================================
        // FAZ U7: RUDP Kancaları (Bench CAS, <=2 Hz Delta, 20 Hz/0 B Kapı & 64 B Collapse)
        // =====================================================================
        [Test]
        public void FazU7_RudpSyncBridge_BenchCas_LowFreq2HzDelta_Moving20HzSleeping0B_And_DoorBreakCollapse()
        {
            var bridge = new RealismCraftRudpSyncBridge();
            Span<byte> pktBuf = stackalloc byte[64];

            // 1) Bench CAS fastener sync: 2 oyuncu aynı noktaya vurunca yalnızca 1'i kabul edilir
            var bench = new CompositeAssemblyBench(benchId: 77u, AssemblyBenchKind.CarpentryAssemblyBench);
            var board = AssemblyPartSlot.CreateWoodBoard(
                TimberWoodSpecies.Oak, MaterialIdCatalog.OakWood, AssemblyStructuralRole.VerticalLeafPlank,
                Vector3.Zero, new Vector3(0.20f, 2.0f, 0.04f), requiredFasteners: 2);
            AddPartOutcome added = bench.TryAddPart(in board);
            Assert.That(added.Succeeded, Is.True);

            bool p1Ok = bridge.TryApplyAuthoritativeBenchFastenerCas(
                bench, added.SlotIndex, fastenerPointIndex: 0, playerNetId: 101,
                AssemblyFastenerKind.WroughtIronNail, pktBuf, out int casLen1);
            Assert.That(p1Ok, Is.True);
            Assert.That(casLen1, Is.EqualTo(BenchFastenerCasSyncPacket.ByteSize));
            Assert.That(BenchFastenerCasSyncPacket.TryDecode(pktBuf.Slice(0, casLen1), out BenchFastenerCasSyncPacket decCas1), Is.True);
            Assert.That(decCas1.Accepted, Is.EqualTo(1));

            bool p2Dup = bridge.TryApplyAuthoritativeBenchFastenerCas(
                bench, added.SlotIndex, fastenerPointIndex: 0, playerNetId: 202,
                AssemblyFastenerKind.WroughtIronNail, pktBuf, out int casLen2);
            Assert.That(p2Dup, Is.False, "İkinci oyuncunun aynı çivi noktasına eşzamanlı vuruşu CAS ile reddedilmelidir.");
            Assert.That(BenchFastenerCasSyncPacket.TryDecode(pktBuf.Slice(0, casLen2), out BenchFastenerCasSyncPacket decCas2), Is.True);
            Assert.That(decCas2.Accepted, Is.EqualTo(0));

            // 2) Palet / Kurutma / Fırın <= 2 Hz ve yalnızca değiştiğinde 24 B delta
            var palletDelta1 = new SitePalletAndCeramicDeltaPacket(SiteCeramicDeltaKind.PalletStock, MaterialIdCatalog.FiredClayBrick, 0, 10u, 32, 64, 0f, 0f);
            Assert.That(bridge.TryEmitLowFreqSiteOrCeramicDelta(in palletDelta1, pktBuf, out int dLen1), Is.True);
            Assert.That(dLen1, Is.EqualTo(SitePalletAndCeramicDeltaPacket.ByteSize));

            // Değişiklik yoksa 0 B/s
            bridge.AdvanceClock(1.0f);
            Assert.That(bridge.TryEmitLowFreqSiteOrCeramicDelta(in palletDelta1, pktBuf, out _), Is.False);

            // t = 1.0s'de değişiklik yayınlanır, ardından < 0.50 s (2 Hz üstü) yeni değişiklik rate-limited olur!
            var palletDelta2 = new SitePalletAndCeramicDeltaPacket(SiteCeramicDeltaKind.PalletStock, MaterialIdCatalog.FiredClayBrick, 0, 10u, 36, 64, 0f, 0f);
            Assert.That(bridge.TryEmitLowFreqSiteOrCeramicDelta(in palletDelta2, pktBuf, out int dLen2), Is.True);
            Assert.That(SitePalletAndCeramicDeltaPacket.TryDecode(pktBuf.Slice(0, dLen2), out SitePalletAndCeramicDeltaPacket decPallet), Is.True);
            Assert.That(decPallet.PrimaryCount, Is.EqualTo(36));

            var palletDelta3 = new SitePalletAndCeramicDeltaPacket(SiteCeramicDeltaKind.PalletStock, MaterialIdCatalog.FiredClayBrick, 0, 10u, 40, 64, 0f, 0f);
            bridge.AdvanceClock(0.20f);
            Assert.That(bridge.TryEmitLowFreqSiteOrCeramicDelta(in palletDelta3, pktBuf, out _), Is.False, "< 0.50 s aralığında 2 Hz tavanı uygulanmalıdır.");
            bridge.AdvanceClock(0.35f);
            Assert.That(bridge.TryEmitLowFreqSiteOrCeramicDelta(in palletDelta3, pktBuf, out int dLen3), Is.True);
            Assert.That(SitePalletAndCeramicDeltaPacket.TryDecode(pktBuf.Slice(0, dLen3), out SitePalletAndCeramicDeltaPacket decPallet3), Is.True);
            Assert.That(decPallet3.PrimaryCount, Is.EqualTo(40));

            // 3) Kapı açısı: uyuyan kapı = 0 B/s; hareketli kapı = 20 Hz (0.05 s)
            Assert.That(bridge.TryEmitMovingDoorAngleDelta(55u, 0f, angularVelRadSec: 0f, 0f, false, false, pktBuf, out _), Is.False);
            Assert.That(bridge.TryEmitMovingDoorAngleDelta(55u, 0.25f, angularVelRadSec: 1.2f, 0.01f, false, false, pktBuf, out int doorLen), Is.True);
            Assert.That(doorLen, Is.EqualTo(MovingDoorAngleSyncPacket.ByteSize));
            Assert.That(bridge.TryEmitMovingDoorAngleDelta(55u, 0.28f, angularVelRadSec: 1.2f, 0.01f, false, false, pktBuf, out _), Is.False, "20 Hz tavanı (< 0.05 s) aşmamalıdır.");
            bridge.AdvanceClock(0.055f);
            Assert.That(bridge.TryEmitMovingDoorAngleDelta(55u, 0.35f, angularVelRadSec: 1.2f, 0.01f, false, false, pktBuf, out _), Is.True);

            // 4) Kapı kırılma / devrilme -> mevcut StructureCollapseNetEvent hattından kodlanır
            int collapseBytes = bridge.BroadcastOrEncodeDoorBreakFreeCollapseEvent(
                doorGroupId: 55u, serverTick: 1200u, deterministicSeed: 42u,
                hingeEpicenterWorld: new Vector3(12f, 1.5f, 8f),
                fallDirectionWorld: Vector3.UnitX,
                supportPieceId: 9,
                pktBuf);
            Assert.That(collapseBytes, Is.EqualTo(StructureCollapseNetHeader.ByteSize + 2));
            Span<ushort> severedOut = stackalloc ushort[4];
            Assert.That(StructureCollapseNetEvent.TryDecode(pktBuf.Slice(0, collapseBytes), severedOut, out StructureCollapseNetHeader hdr, out int sevCount), Is.True);
            Assert.That(hdr.StructureGroupId, Is.EqualTo(55u));
            Assert.That(sevCount, Is.EqualTo(1));
            Assert.That(severedOut[0], Is.EqualTo(9));

            // 5) Steady-state 0 B GC alloc kontrolü (warm-up + NoInlining ölçüm)
            MeasureRudpIdleLoop(bridge, in palletDelta3, 8);
            _ = GC.GetAllocatedBytesForCurrentThread();
            long gcBefore = GC.GetAllocatedBytesForCurrentThread();
            int emittedIdle = MeasureRudpIdleLoop(bridge, in palletDelta3, 100);
            long gcAfter = GC.GetAllocatedBytesForCurrentThread();
            Assert.That(emittedIdle, Is.EqualTo(0));
            Assert.That(gcAfter - gcBefore, Is.EqualTo(0L), "RUDP sync steady-state idle check must allocate 0 B GC.");
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static int MeasureRudpIdleLoop(
            RealismCraftRudpSyncBridge bridge,
            in SitePalletAndCeramicDeltaPacket unchangedDelta,
            int iterations)
        {
            Span<byte> buf = stackalloc byte[64];
            int emitted = 0;
            for (int i = 0; i < iterations; i++)
            {
                bridge.AdvanceClock(0.06f);
                if (bridge.TryEmitMovingDoorAngleDelta(55u, 0.35f, 0f, 0.01f, false, false, buf, out _)) emitted++;
                if (bridge.TryEmitLowFreqSiteOrCeramicDelta(in unchangedDelta, buf, out _)) emitted++;
            }
            return emitted;
        }
    }
}
