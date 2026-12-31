#nullable enable
using System;
using System.Collections.Generic;
using Stratocraft.Contracts.Items;
using Stratocraft.Core.Constants;

namespace Stratocraft.Items
{
    public static partial class MasterItemRegistry
    {
        private static void RegWorldObj(
            WorldPhysicalObjectId objId,
            string tr,
            string en,
            string badge,
            string banner,
            string usageTr,
            ItemCarryMode carryMode,
            ItemDropRule dropRule,
            ItemSemanticFlags flags,
            byte carryKind,
            byte holdMat,
            float kg,
            float wM,
            float hM,
            float dM)
        {
            s_PhysicalObjects[(ushort)objId - MinPhysicalObjectId] = new MasterItemDefinition(
                rawId: (ushort)objId,
                kind: InventoryItemKind.Empty,
                physicalObjectId: objId,
                canonicalKey: objId.ToString(),
                displayNameTr: tr,
                displayNameEn: en,
                shortBadgeLabel: badge,
                bannerTitle: banner,
                shortBannerHint: "[X/Q] Yere Kur | [G] Bırak",
                usageHintTr: usageTr,
                searchTags: objId.ToString(),
                category: ItemCatalogCategory.StationsAndMachinery,
                creativeTab: CreativeCatalogTab.None,
                carryMode: carryMode,
                carryPolicy: ItemCarryPolicy.PhysicalHandsOnly,
                dropRule: dropRule,
                flags: flags,
                carryTierCode: 2,
                defaultCarryKindCode: carryKind,
                physicalArchetypeId: 62,
                fallbackArchetypeId: 62,
                holsterSlot: HolsterSlotHandheldItem,
                templatePrimaryMaterialId: 0,
                primaryMaterialId: holdMat,
                holdMaterialId: holdMat,
                iconArchetype: ItemIconArchetype.SlidingFormwork,
                iconColorRgba: 0,
                iconSecondaryRgba: 0,
                visualPolicy: ItemVisualPolicy.DedicatedProcedural,
                armorSlotIndex: -1,
                weaponArchetypeCode: 0,
                pocketMaxStack: 0,
                handsMaxCount: 1,
                brickHodMax: 0,
                wheelbarrowMax: 2,
                cartMax: 4,
                palletMax: 8,
                unitMassKg: kg,
                handMaxMeters: wM,
                worldScaleMultiplier: 1.0f,
                handGripPosX: 0f,
                handGripPosY: -0.24f,
                handGripPosZ: 0.48f,
                handGripRotX: 0f,
                handGripRotY: 0f,
                handGripRotZ: 0f,
                physicalWidthM: wM,
                physicalHeightM: hM,
                physicalDepthM: dM,
                glbSubfolder: string.Empty,
                glbFileName: string.Empty,
                craftToken: string.Empty);
        }

        private static void PopulateItems93To173AndWorldObjects()
        {
            const ItemVisualPolicy Glb = ItemVisualPolicy.GlbPreferred;
            const ItemVisualPolicy Ded = ItemVisualPolicy.DedicatedProcedural;
            const ItemVisualPolicy Shr = ItemVisualPolicy.SharedProcedural;

            // --- 93..118: 9-Ekol Aletler, Kalip/Donati, Betonarme ve Celik ---
            Reg(InventoryItemKind.ToolShovel, "Demir İnşaat Küreği (T2 — Hızlı Kireç İpi Temel Hendeği Kazısı)", "Construction Shovel", "Kürek", "İnşaat Küreği", "[LMB] Temel Hendeği & Toprak Kaz",
                "[Sol Tık] Kireç İpi Boyunca Temel Hendeği Kaz, Toprak/Kum/Çakıl Çıkar", "kurek shovel kazi temel toprak",
                ItemCatalogCategory.ToolsAndWeapons, CreativeCatalogTab.ToolsAndWeapons, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                0, CarryKindNone, 35, 35, HolsterSlotHandheldItem, MaterialIdCatalog.Steel, ItemIconArchetype.Shovel, Glb,
                2.00f, 1, 1, 0, 10, 0, 16, "Items", "item_tool_shovel_spade.glb", 0, 0, 0.42f, 1.38f, 0.30f, -0.22f, 0.56f, 58f, -14f, 10f);

            Reg(InventoryItemKind.ToolEarthTamper, "Toprak & Blokaj Tokmağı (%50 Rammed Earth Sıkıştırma -> 0 sn Kalıp Sökümü)", "Earth Tamper", "Tokmak", "Toprak Tokmağı", "[LMB] Hendek / Toprak Sıkıştır",
                "[Sol Tık] Hendek Blokajını veya Kayar Kalıptaki Toprağı %50 Sıkıştır (-> 0sn Kalıp Sökümü!)", "tokmak tamper toprak sikistirma",
                ItemCatalogCategory.ToolsAndWeapons, CreativeCatalogTab.ToolsAndWeapons, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                0, CarryKindNone, 37, 37, HolsterSlotHandheldItem, MaterialIdCatalog.OakWood, ItemIconArchetype.EarthTamper, Shr,
                6.50f, 1, 1, 0, 6, 0, 12, "", "", 0, 0, 0.38f, 1.38f, 0.30f, -0.22f, 0.56f, 58f, -14f, 10f);

            Reg(InventoryItemKind.ToolPlumbAndLevel, "Şakul & Su Terazisi (Duvar Diklik & Kot Göstergesi)", "Plumb and Level", "Şakul", "Şakul & Su Terazisi", "Eldeyken Diklik & Kot Gösterir",
                "Eldeyken Duvar/Dikme Diklik Açısını ve Kot Farkını Gösterir (+Hizalı İnşa Bonusu)", "sakul su terazisi plumb level",
                ItemCatalogCategory.ToolsAndWeapons, CreativeCatalogTab.ToolsAndWeapons, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                0, CarryKindNone, 71, 71, HolsterSlotHandheldItem, MaterialIdCatalog.OakWood, ItemIconArchetype.PlumbAndLevel, Ded,
                0.80f, 1, 1, 0, 16, 0, 24, "", "", 0, 0, 0.28f, 1.38f);

            Reg(InventoryItemKind.WoodenStake, "Ahşap Temel Kazığı (Kireç İpi, Geçici Payanda & Kazıklı Temel Ankrajı)", "Wooden Stake", "Kazık", "Ahşap Kazık", "[LMB] Kazık Çak & İp Bağla",
                "[Sol Tık] Kireç İpi Kazığı Çak, Geçici Payanda Sabitle veya Kazıklı Temel Kur", "kazik ahsap wooden stake",
                ItemCatalogCategory.TimberAndCarpentry, CreativeCatalogTab.ArchitectureAndMachinery, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                0, CarryKindNone, 56, 56, HolsterSlotHandheldItem, MaterialIdCatalog.OakWood, ItemIconArchetype.WoodenStake, Ded,
                1.10f, 8, 6, 0, 32, 0, 48, "", "", 0, 0, 0.26f, 1.48f, craftToken: "WoodenStake");

            Reg(InventoryItemKind.WoodenDowelPeg, "Meşe Kavela / Ahşap Pim (Kertikli Kütük & Ahşap Çivi Sabitleyici — Sökünce Kırılır)", "Wooden Dowel Peg", "Kavela", "Meşe Kavela Pimi", "[LMB+F] Ahşap Elemanı Pimle",
                "[Sol Tık Basılı + F] Eldeki Ahşabı Çak (0 Demir) | Kütük Kertik Kilidi", "kavela pim dowel peg",
                ItemCatalogCategory.TimberAndCarpentry, CreativeCatalogTab.ArchitectureAndMachinery, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                0, CarryKindNone, 63, 63, HolsterSlotHandheldItem, MaterialIdCatalog.OakWood, ItemIconArchetype.WoodenDowelPeg, Ded,
                0.08f, 128, 32, 0, 256, 0, 256, "", "", 0, 0, 0.16f, 1.48f);

            Reg(InventoryItemKind.TemporaryWoodBrace, "Geçici 45° Kurulum Payandası ([Shift+E] ile %100 Geri Alınır)", "Temporary Wood Brace", "GçPaynd", "Geçici 45° Payanda", "[LMB] 45° Sabitle | [Shift+E] Sök",
                "[Sol Tık] Dikme/Çerçeveyi 45° Geçici Sabitle | Üst Kuşak/OSB Sonrası [Shift+E] %100 İade", "payanda gecici brace destek",
                ItemCatalogCategory.TimberAndCarpentry, CreativeCatalogTab.ArchitectureAndMachinery, ItemCarryMode.Shoulder, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                2, CarryKindTimberBoardStack, 89, 89, HolsterSlotHandheldItem, MaterialIdCatalog.OakWood, ItemIconArchetype.TemporaryWoodBrace, Shr,
                14.00f, 0, 2, 0, 6, 10, 16, "", "", 0, 0, 0.34f, 1.48f);

            Reg(InventoryItemKind.CobMudBall, "Samanlı Cob Çamur Topu (Kavisli Kalıpsız Duvar — Maks 45cm / 90sn Kür)", "Cob Mud Ball", "CobTopu", "Samanlı Cob Topu", "[LMB] Kalıpsız Cob Duvar Ör",
                "[Sol Tık / Sürükle] Kavisli Kalıpsız Cob Duvar Ör (Katman <= 45cm, 90sn Kuruma)", "cob camur topu kerpic saman",
                ItemCatalogCategory.MasonryAndClay, CreativeCatalogTab.ArchitectureAndMachinery, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.IsMortarOrMudSealant | ItemSemanticFlags.IsBrickHodLoadable,
                0, CarryKindNone, 57, 57, HolsterSlotHandheldItem, MaterialIdCatalog.CobMudBrick, ItemIconArchetype.CobMudBall, Ded,
                4.00f, 4, 4, 8, 24, 0, 48, "", "", 0, 0, 0.20f, 1.48f);

            Reg(InventoryItemKind.RammedEarthMixBucket, "Sıkıştırılmış Toprak Karışımı (Kayar Kalıba 15cm Dök -> Tokmakla)", "Rammed Earth Mix Bucket", "SkşTopr", "Sıkıştırılmış Toprak Kovası", "[LMB] Kayar Kalıba Dök",
                "[Sol Tık / Sürükle] Kayar Toprak Kalıbına Dök -> Tokmakla Sıkıştır", "sikistirilmis toprak rammed earth kova",
                ItemCatalogCategory.MasonryAndClay, CreativeCatalogTab.ArchitectureAndMachinery, ItemCarryMode.OneHandBucket, ItemDropRule.UprightBucket,
                ItemSemanticFlags.IsBucket | ItemSemanticFlags.IsBrickHodLoadable,
                2, CarryKindDualBuckets, 73, 73, HolsterSlotHandheldItem, MaterialIdCatalog.RammedEarthCompacted, ItemIconArchetype.RammedEarthBucket, Ded,
                22.00f, 0, 2, 2, 6, 0, 16, "", "", 0, 0, 0.24f, 1.48f);

            Reg(InventoryItemKind.GroovedTimberPost, "Oluklu Dikey Kütük Dikmesi (LogPostAndFill Kanallı Dikme İskeleti)", "Grooved Timber Post", "OlkDkm", "Oluklu Kütük Dikme", "[LMB] Dikmeli İskelet Kur",
                "[Sol Tık] Dikmeli-Kanallı Kütük İskeleti Dik -> Geçici 45° Payandayla Sabitle", "oluklu dikme grooved post kutuk",
                ItemCatalogCategory.TimberAndCarpentry, CreativeCatalogTab.ArchitectureAndMachinery, ItemCarryMode.Shoulder, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                2, CarryKindRoundLog, 89, 89, HolsterSlotHandheldItem, MaterialIdCatalog.GroovedLogTimber, ItemIconArchetype.GroovedTimberPost, Shr,
                55.00f, 0, 1, 0, 0, 3, 16, "", "", 0, 0, 0.34f, 1.48f);

            Reg(InventoryItemKind.TimberFormworkBoard, "Masif Çivili Kalıp Tahtası / Perde Levhası (Shear Wall & Beton Kalıp Kilidi)", "Timber Formwork Board", "KlpTht", "Masif Kalıp Tahtası", "[LMB] Beton Kalıbı / Perde Kur",
                "[Sol Tık / Sürükle] Platform Duvarı Shear Wall veya Beton Kalıbına Kilitle", "kalip tahtasi formwork perde",
                ItemCatalogCategory.ConcreteAndLime, CreativeCatalogTab.ArchitectureAndMachinery, ItemCarryMode.Shoulder, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                2, CarryKindTimberBoardStack, 86, 86, HolsterSlotHandheldItem, MaterialIdCatalog.FormworkTimberBoard, ItemIconArchetype.PlywoodPanel, Glb,
                16.00f, 0, 2, 0, 10, 16, 24, "Structures_Modular", "TimberFormworkBoard.glb", 0, 0, 0.32f, 1.48f, 0.30f, -0.22f, 0.54f, 14f, 24f, -6f, "TimberFormworkBoard");

            Reg(InventoryItemKind.WoodenArchCentering, "Ahşap Kemer Kalıbı (Kilit Taşı + Kür Sonrası [Shift+E] %100 İade)", "Wooden Arch Centering", "KmrKlb", "Ahşap Kemer Kalıbı", "[LMB] Kemer Altına Kur",
                "[Sol Tık] İki Söve Arasına Kemer Kalıbı Kur | Kilit Taşı + Kür Sonrası [Shift+E] %100 İade", "kemer kalibi arch centering",
                ItemCatalogCategory.MasonryAndClay, CreativeCatalogTab.ArchitectureAndMachinery, ItemCarryMode.TwoHandStack, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                2, CarryKindTimberBoardStack, 74, 74, HolsterSlotHandheldItem, MaterialIdCatalog.FormworkTimberBoard, ItemIconArchetype.WoodenArchCentering, Glb,
                35.00f, 0, 1, 0, 2, 4, 8, "Structures_Modular", "mod_wooden_arch_centering_2m.glb", 0, 0, 0.34f, 1.48f, 0.30f, -0.22f, 0.54f, 14f, 24f, -6f);

            Reg(InventoryItemKind.SlidingEarthFormwork, "Kayar Toprak Kalıbı (Tokmaklama Sonrası 0 sn'de [Shift+E] Sökülür)", "Sliding Earth Formwork", "KyrKlp", "Kayar Toprak Kalıbı", "[LMB] Kalıp Kur | [Shift+E] Sök",
                "[Sol Tık] Rammed Earth Kalıbı Kur | Tokmaklama Sonrası 0 sn'de [Shift+E] Sök & Taşı", "kayar toprak kalibi sliding formwork",
                ItemCatalogCategory.MasonryAndClay, CreativeCatalogTab.ArchitectureAndMachinery, ItemCarryMode.TwoHandStack, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                2, CarryKindTimberBoardStack, 87, 87, HolsterSlotHandheldItem, MaterialIdCatalog.FormworkTimberBoard, ItemIconArchetype.SlidingFormwork, Glb,
                38.00f, 0, 1, 0, 2, 4, 8, "Structures_Modular", "mod_sliding_earth_formwork_2m.glb", 0, 0, 0.34f, 1.48f, 0.30f, -0.22f, 0.54f, 14f, 24f, -6f);

            Reg(InventoryItemKind.FloorJoistIronStrap, "Döşeme Gergi Şeridi & Duvar Bağı (Tuğla/Taş Çok Katlı Diyafram Kilidi)", "Floor Joist Iron Strap", "GergŞrt", "Döşeme Gergi Şeridi", "[LMB] Kirişi Duvara Kilitle",
                "[Sol Tık] Döşeme Kirişini Taş/Tuğla Dış Duvara Çelik Gergi Şeridiyle Kilitle", "doseme gergi seridi joist strap",
                ItemCatalogCategory.SteelAndForging, CreativeCatalogTab.ArchitectureAndMachinery, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                0, CarryKindNone, 75, 75, HolsterSlotHandheldItem, MaterialIdCatalog.Steel, ItemIconArchetype.FloorJoistStrap, Ded,
                2.20f, 6, 4, 0, 24, 0, 48, "", "", 0, 0, 0.24f, 1.48f);

            Reg(InventoryItemKind.PortlandCementBag, "Portland Çimento Torbası (Beton Teknesinde Kum + Çakıl + Su ile Karıştır)", "Portland Cement Bag", "Çimento", "Portland Çimento Torbası", "[E] Beton Teknesine Dök",
                "Harç & Beton Teknesinde 2x Kum + 3x Çakıl + Su ile Taze Beton Karıştır", "portland cimento cement bag torba",
                ItemCatalogCategory.ConcreteAndLime, CreativeCatalogTab.ArchitectureAndMachinery, ItemCarryMode.TwoHandStack, ItemDropRule.WorldPhysicalItem,
                ItemSemanticFlags.IsSackOrBulkPowder | ItemSemanticFlags.IsRainSensitive | ItemSemanticFlags.IsBrickHodLoadable,
                2, CarryKindCementSack, 76, 76, HolsterSlotHandheldItem, MaterialIdCatalog.CuredReinforcedConcrete, ItemIconArchetype.PortlandCement, Ded,
                25.00f, 0, 1, 1, 6, 0, 24, "", "", 0, 0, 0.26f, 1.48f, craftToken: "PortlandCement");

            Reg(InventoryItemKind.FreshConcreteBucket, "Taze Portland Betonu Kovası (Grobeton, Kolon & Tabliye Dökümü)", "Fresh Concrete Bucket", "TzBeton", "Taze Beton Kovası", "[RMB] Kalıba Viskoz Beton Dök",
                "[Sol Tık / Sürükle] Kalıp ve Dikme Ormanı Üzerine Monolitik Beton Dök -> Demir Şişle Sıkıştır", "taze beton fresh concrete bucket kova",
                ItemCatalogCategory.ConcreteAndLime, CreativeCatalogTab.ArchitectureAndMachinery, ItemCarryMode.OneHandBucket, ItemDropRule.UprightBucket,
                ItemSemanticFlags.IsBucket | ItemSemanticFlags.IsBrickHodLoadable,
                2, CarryKindDualBuckets, 77, 77, HolsterSlotHandheldItem, MaterialIdCatalog.WetPortlandConcrete, ItemIconArchetype.FreshConcreteBucket, Glb,
                22.00f, 0, 2, 2, 6, 0, 16, "Items", "PouringConcreteBucket.glb", MaterialIdCatalog.WetPortlandConcrete, MaterialIdCatalog.WetPortlandConcrete, 0.24f, 1.08f, 0.30f, -0.22f, 0.54f, 14f, 24f, -6f);

            Reg(InventoryItemKind.SteelRebarBundle, "İnşaat Demiri Paketi (Rebar, L-Filiz, Etriye & Döşeme Hasırı)", "Steel Rebar Bundle", "Rebar", "İnşaat Demiri Paketi", "[LMB] Donatı Kafesi Yerleştir",
                "[Sol Tık] Temel L-Filizi, Etriyeli Kolon Kafesi ve Tabliye Donatısı Yerleştir", "insaat demiri rebar donati etriye",
                ItemCatalogCategory.ConcreteAndLime, CreativeCatalogTab.ArchitectureAndMachinery, ItemCarryMode.Shoulder, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                2, CarryKindTimberBoardStack, 78, 78, HolsterSlotHandheldItem, MaterialIdCatalog.SteelRebarMesh, ItemIconArchetype.SteelRebarBundle, Ded,
                38.00f, 0, 1, 0, 4, 6, 16, "", "", 0, 0, 0.34f, 1.48f, craftToken: "SteelRebar");

            Reg(InventoryItemKind.TimberWedgeShoringProp, "Kamalı Ahşap Dikme + Tabliye Kalıbı (%75 Kür Sonrası [Shift+E] %100 İade)", "Timber Wedge Shoring Prop", "KmlDkm", "Kamalı Ahşap Dikme", "[LMB] Tabliye Altına Kur",
                "[Sol Tık] Betonarme Tabliye Altına Kamalı Ahşap Dikme Kur | %75 Kür (300sn) Sonrası [Shift+E] %100 İade", "kamali dikme shoring prop tabliye",
                ItemCatalogCategory.ConcreteAndLime, CreativeCatalogTab.ArchitectureAndMachinery, ItemCarryMode.Shoulder, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                2, CarryKindTimberBoardStack, 79, 79, HolsterSlotHandheldItem, MaterialIdCatalog.FormworkTimberBoard, ItemIconArchetype.TelescopicProp, Glb,
                20.00f, 0, 1, 0, 6, 8, 16, "Structures_Modular", "TimberWedgeShoringProp.glb", 0, 0, 0.34f, 1.48f, 0.30f, -0.22f, 0.54f, 14f, 24f, -6f);

            Reg(InventoryItemKind.SteelAnchorBoltSet, "Çelik Ankraj Bulon Seti (Beton Temele H-Kolon Sabitleme)", "Steel Anchor Bolt Set", "Ankraj", "Çelik Ankraj Bulonu", "[LMB] Temele Ankraj Kur",
                "[Sol Tık] Betonarme Temele Çelik H-Kolon Ankraj Şablonu Kur", "ankraj bulon steel anchor bolt",
                ItemCatalogCategory.SteelAndForging, CreativeCatalogTab.ArchitectureAndMachinery, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                0, CarryKindNone, 80, 80, HolsterSlotHandheldItem, MaterialIdCatalog.Steel, ItemIconArchetype.SteelAnchorBolt, Ded,
                3.50f, 4, 2, 0, 16, 0, 32, "", "", 0, 0, 0.22f, 1.48f);

            Reg(InventoryItemKind.SteelHBeamColumn, "H/I Profil Çelik Kolon & Kiriş (Vinç 14m & Demirci Lokma Anahtarı Uyumlu)", "Steel H-Beam Column", "H-Çelik", "H-Profil Çelik Kolon", "[LMB] Çelik Karkas Kur",
                "[Sol Tık] H/I Profil Çelik Kolon & Kiriş Kur -> Geçici Çelik Halat + Lokma Anahtarı", "h profil celik kolon kiris hbeam",
                ItemCatalogCategory.SteelAndForging, CreativeCatalogTab.ArchitectureAndMachinery, ItemCarryMode.Shoulder, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                2, CarryKindRoundLog, 81, 81, HolsterSlotHandheldItem, MaterialIdCatalog.StructuralSteelHBeam, ItemIconArchetype.SteelHBeam, Ded,
                140.00f, 0, 1, 0, 0, 3, 16, "", "", 0, 0, 0.36f, 1.48f);

            Reg(InventoryItemKind.SteelGuyWireBrace, "Geçici Çelik Halat Gergisi (X-Çapraz Sonrası [Shift+E] %100 İade)", "Steel Guy-Wire Brace", "ÇlkHlt", "Çelik Halat Gergisi", "[LMB] Kolonu Geçici Ger",
                "[Sol Tık] Çelik Kolonu Rüzgâra Karşı Geçici Ger | X-Çapraz Sonrası [Shift+E] %100 İade", "celik halat gergi guy wire",
                ItemCatalogCategory.SteelAndForging, CreativeCatalogTab.ArchitectureAndMachinery, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                0, CarryKindNone, 82, 82, HolsterSlotHandheldItem, MaterialIdCatalog.Steel, ItemIconArchetype.SteelGuyWire, Ded,
                8.00f, 2, 2, 0, 12, 16, 24, "", "", 0, 0, 0.28f, 1.48f);

            Reg(InventoryItemKind.SteelXBraceAndDeck, "Çelik X-Çapraz & Trapez Sac Tabliye (Dikmesiz Metal Deck Döşeme)", "Steel X-Brace and Deck", "X-Sac", "Çelik X-Çapraz & Sac", "[LMB] X-Çapraz / Sac Döşe",
                "[Sol Tık] Kalıcı Çelik X-Çapraz veya Dikmesiz Trapez Sac Tabliye Döşe ([V] Varyant)", "x capraz trapez sac steel deck",
                ItemCatalogCategory.SteelAndForging, CreativeCatalogTab.ArchitectureAndMachinery, ItemCarryMode.Shoulder, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                2, CarryKindRoundLog, 83, 83, HolsterSlotHandheldItem, MaterialIdCatalog.StructuralSteelHBeam, ItemIconArchetype.SteelXBraceDeck, Ded,
                55.00f, 0, 1, 0, 0, 4, 16, "", "", 0, 0, 0.32f, 1.48f);

            Reg(InventoryItemKind.IronTampingRod, "Demir Beton Şişi (Taze Betonda %100 Mukavemet Sıkıştırma Kilidi)", "Iron Tamping Rod", "DmrŞiş", "Demir Beton Şişi", "[LMB] Taze Betonu Şişle",
                "[Sol Tık] Taze Dökülen Betonu Demir Şişle Sıkıştırarak Hava Boşluklarını Al (%100 Mukavemet)", "demir beton sisi tamping rod",
                ItemCatalogCategory.ToolsAndWeapons, CreativeCatalogTab.ToolsAndWeapons, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                0, CarryKindNone, 84, 84, HolsterSlotHandheldItem, MaterialIdCatalog.Steel, ItemIconArchetype.TampingRod, Glb,
                4.20f, 1, 1, 0, 8, 0, 16, "Items", "IronTampingRod.glb", 0, 0, 0.40f, 1.38f, 0.30f, -0.22f, 0.56f, 58f, -14f, 10f);

            Reg(InventoryItemKind.BlacksmithBoxSpannerAndDriftPin, "Demirci Lokma Anahtarı & Kama Pimi (Snug-Tight -> Tam Tork Çelik Bulon Kilidi)", "Box Spanner and Drift Pin", "LokmAn", "Demirci Lokma Anahtarı", "[LMB/E] Bulon & Perçin Sık",
                "[Sol Tık] Çelik Kolon/Kiriş Bulonlarını Snug-Tight -> Tam Tork Rijit Kilitle", "lokma anahtari spanner drift pin bulon",
                ItemCatalogCategory.ToolsAndWeapons, CreativeCatalogTab.ToolsAndWeapons, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                0, CarryKindNone, 85, 85, HolsterSlotHandheldItem, MaterialIdCatalog.Steel, ItemIconArchetype.BoxSpanner, Glb,
                3.20f, 1, 1, 0, 10, 0, 16, "Items", "BlacksmithBoxSpannerAndDriftPin.glb", 0, 0, 0.32f, 1.38f, 0.30f, -0.22f, 0.56f, 54f, -14f, 10f);

            Reg(InventoryItemKind.WroughtIronNail, "Dövme Demir Çivi (Ahşap İskelet Çivisi — Çekiç ile Çakılır, Sökümde Geri Alınır)", "Wrought Iron Nail", "DmrÇivi", "Dövme Demir Çivi", "[LMB+F] Çekiçle Çak",
                "[Sol Tık Basılı + F] Elde Çekiç Varken Ahşabı Demir Çiviyle Sağlam Çak", "civi demir nail marangoz",
                ItemCatalogCategory.SteelAndForging, CreativeCatalogTab.ArchitectureAndMachinery, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                0, CarryKindNone, 64, 64, HolsterSlotHandheldItem, MaterialIdCatalog.Steel, ItemIconArchetype.WroughtIronNail, Ded,
                0.04f, 256, 64, 0, 512, 0, 512, "", "", 0, 0, 0.14f, 1.48f);

            Reg(InventoryItemKind.BentIronNail, "Eğilmiş Demir Çivi (Sökümden Çıkan Hurda — Örste/Kömürde Düzeltilir veya Eritilir)", "Bent Iron Nail", "EğrÇivi", "Eğilmiş Demir Çivi", "[E] Örste Düzelt / Erit",
                "Sökümden Kalan Eğik Demir Çivi — Örste/Çanta İçi Düzeltme veya Döküm Hurdası", "egri civi hurda bent nail",
                ItemCatalogCategory.SteelAndForging, CreativeCatalogTab.ArchitectureAndMachinery, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                0, CarryKindNone, 65, 65, HolsterSlotHandheldItem, MaterialIdCatalog.Steel, ItemIconArchetype.BentIronNail, Ded,
                0.04f, 256, 64, 0, 512, 0, 512, "", "", 0, 0, 0.14f, 1.48f);

            Reg(InventoryItemKind.SimpleWoodenLadder, "Ahşap El Merdiveni (3.4m — 0 Demir Tırmanma Merdiveni)", "Simple Wooden Ladder", "Merdiven", "Ahşap Merdiven", "[T / RMB] Duvara Daya & Tırman",
                "[T] veya [Sağ Tık] Duvara/Kirişe Daya (3.4m Dik Tırmanış | [K] Sök)", "ahsap el merdiveni ladder",
                ItemCatalogCategory.ContainersAndLogistics, CreativeCatalogTab.ToolsAndWeapons, ItemCarryMode.Shoulder, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                2, CarryKindFurnitureObj, 62, 62, HolsterSlotHandheldItem, MaterialIdCatalog.OakWood, ItemIconArchetype.SimpleWoodenLadder, Shr,
                18.00f, 0, 1, 0, 0, 4, 8, "", "", 0, 0, 0.34f, 1.48f);

            // --- 119..147: R1 Santiye Aletleri, Beton Karisimlari, Istasyonlar ve Yikim (0 eksik UsageHint!) ---
            Reg(InventoryItemKind.WoodenFormworkMallet, "Ahşap Kalıp Tokmağı (Kalıp & Kama Yerleştirme / Sökme)", "Wooden Formwork Mallet", "KlpTkm", "Ahşap Kalıp Tokmağı", "[LMB] Kalıp Kaması Çak / Sök",
                "[Sol Tık] Beton Kalıbı Kamalarını Çak, Hizala ve Kür Sonrası Hasarsız Sök", "kalip tokmagi mallet kama",
                ItemCatalogCategory.ToolsAndWeapons, CreativeCatalogTab.ToolsAndWeapons, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                0, CarryKindNone, 91, 91, HolsterSlotHandheldItem, MaterialIdCatalog.OakWood, ItemIconArchetype.WoodenStake, Glb,
                2.40f, 1, 1, 0, 12, 0, 20, "Items", "WoodenFormworkMallet.glb", 0, 0, 0.32f, 1.38f, 0.30f, -0.22f, 0.56f, 58f, -14f, 10f);

            Reg(InventoryItemKind.ResonanceCompactionStaff, "Rezonans Sıkıştırma Asası (Yüksek Yoğunluklu Beton Sıkıştırma)", "Resonance Compaction Staff", "RznAsa", "Rezonans Sıkıştırma Asası", "[LMB] Taze Betonu Rezonansla Sıkıştır",
                "[Sol Tık] Taze Dökülen Betondaki Mikro Hava Kabarcıklarını Rezonansla Gider (%100 Dayanım)", "rezonans sikistirma asa compaction",
                ItemCatalogCategory.ToolsAndWeapons, CreativeCatalogTab.ToolsAndWeapons, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                0, CarryKindNone, 92, 92, HolsterSlotHandheldItem, MaterialIdCatalog.QuartzGem, ItemIconArchetype.TampingRod, Glb,
                4.80f, 1, 1, 0, 6, 0, 12, "Items", "ResonanceCompactionStaff.glb", 0, 0, 0.42f, 1.38f, 0.30f, -0.22f, 0.56f, 58f, -14f, 10f);

            Reg(InventoryItemKind.QuarryFeatherAndWedges, "Taş Ocağı Kamaları (Kaya Yarma & Kesme Taş Çıkarma)", "Quarry Feather and Wedges", "TşKama", "Taş Ocağı Kamaları", "[LMB] Ana Kayadan Blok Yar",
                "[Sol Tık] Kaya Damarına Sıralı Kama Çakarak Çatlaksız Yontmalık Kesme Taş Bloğu Ayır", "tas ocagi kama quarry wedge",
                ItemCatalogCategory.ToolsAndWeapons, CreativeCatalogTab.ToolsAndWeapons, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                0, CarryKindNone, 93, 93, HolsterSlotHandheldItem, MaterialIdCatalog.Steel, ItemIconArchetype.WoodenDowelPeg, Glb,
                2.80f, 2, 1, 0, 16, 0, 24, "Items", "QuarryFeatherAndWedges.glb", 0, 0, 0.24f, 1.38f);

            Reg(InventoryItemKind.BeltedWorkLantern, "Kemer Çalışma Feneri (Gece Şantiye Aydınlatması)", "Belted Work Lantern", "KmrFnr", "Kemer Çalışma Feneri", "[RMB] Yak / Söndür",
                "[Sağ Tık] Kemerde Eller Serbest Gece Şantiye Aydınlatması Aç / Kapat", "kemer feneri lantern isik",
                ItemCatalogCategory.ToolsAndWeapons, CreativeCatalogTab.ToolsAndWeapons, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                0, CarryKindNone, 42, ArchNone, HolsterSlotHandheldItem, MaterialIdCatalog.Bronze, ItemIconArchetype.SteelAnchorBolt, Glb,
                1.10f, 1, 1, 0, 12, 0, 16, "Items", "BeltedWorkLantern.glb", 0, 0, 0.22f, 1.48f);

            Reg(InventoryItemKind.TripodSiteFloodlight, "Üçayaklı Şantiye Feneri (Geniş Alan Gece Aydınlatması)", "Tripod Site Floodlight", "ÜçayFn", "Üçayaklı Şantiye Feneri", "[T/RMB] Şantiyeye Kur",
                "[Sağ Tık] Şantiye Sahasına Kurarak Geniş Açılı Gece Çalışma Aydınlatması Sağla ([K] Sök)", "ucayakli fener tripod floodlight",
                ItemCatalogCategory.StationsAndMachinery, CreativeCatalogTab.ToolsAndWeapons, ItemCarryMode.TwoHandStack, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                2, CarryKindFurnitureObj, 90, 90, HolsterSlotHandheldItem, MaterialIdCatalog.Bronze, ItemIconArchetype.SteelAnchorBolt, Glb,
                8.50f, 0, 1, 0, 4, 0, 8, "Items", "TripodSiteFloodlight.glb", 0, 0, 0.32f, 1.48f);

            Reg(InventoryItemKind.PozzolanaVolcanicAsh, "Puzolanik Volkanik Kül (Roma Su Altı Betonu Katkısı)", "Pozzolana Volcanic Ash", "Puzoln", "Puzolanik Volkanik Kül", "[E] Beton Teknesine Kat",
                "Beton Teknesinde Sönmüş Kireç + Çakıl ile Karıştırarak Su Geçirmez Roma Betonu Üret", "puzolan volkanik kul pozzolana roma",
                ItemCatalogCategory.ConcreteAndLime, CreativeCatalogTab.ToolsAndWeapons, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                0, CarryKindNone, 47, 47, HolsterSlotHandheldItem, MaterialIdCatalog.Basalt, ItemIconArchetype.CementClinker, Shr,
                1.20f, 12, 6, 0, 48, 0, 64, "", "", 0, 0, 0.20f, 1.82f);

            Reg(InventoryItemKind.CrushedGravelAggregate, "Kırma Çakıl Agregası (Beton & Temel Blokajı)", "Crushed Gravel Aggregate", "KrmÇkl", "Kırma Çakıl Agregası", "[E] Beton Teknesi / Temel Blokajı",
                "Beton Teknesinde Kum + Bağlayıcı ile Karıştır veya Temel Çukuruna Drenaj Blokajı Ser", "kirma cakil agrega gravel beton",
                ItemCatalogCategory.ConcreteAndLime, CreativeCatalogTab.ToolsAndWeapons, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem,
                ItemSemanticFlags.IsRawTerrainCrystalMatter | ItemSemanticFlags.IsBrickHodLoadable,
                0, CarryKindNone, 23, 23, HolsterSlotHandheldItem, MaterialIdCatalog.CrushedLimeAggregate, ItemIconArchetype.CementClinker, Shr,
                2.50f, 8, 4, 12, 48, 0, 96, "", "", 0, 0, 0.20f, 1.82f);

            Reg(InventoryItemKind.CementClinkerNodule, "Çimento Klinker Nodülü (1450 °C Sinterlenmiş Klinker)", "Cement Clinker Nodule", "Klinkr", "Çimento Klinkeri", "[E] El Değirmeni / Yel Değirmeninde Öğüt",
                "El Değirmeni Taşı veya Yel Değirmeninde Öğüterek Portland Çimento Torbası Üret", "klinker cimento clinker sinter",
                ItemCatalogCategory.ConcreteAndLime, CreativeCatalogTab.ToolsAndWeapons, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.IsBrickHodLoadable,
                0, CarryKindNone, 88, 88, HolsterSlotHandheldItem, MaterialIdCatalog.Cobblestone, ItemIconArchetype.CementClinker, Ded,
                3.00f, 6, 4, 8, 36, 0, 64, "", "", 0, 0, 0.20f, 1.48f);

            Reg(InventoryItemKind.GrobetonLevelingBucket, "Grobeton Tesviye Kovası (Temel Yatağı Tesviye Betonu)", "Grobeton Leveling Bucket", "Grobet", "Grobeton Tesviye Kovası", "[RMB] Temel Çukuruna Tesviye Dök",
                "[Sağ Tık] Kazılmış Temel Çukuru Tabanına Dökerek Radye Öncesi Düz Tesviye Katmanı Oluştur", "grobeton tesviye kova leveling concrete",
                ItemCatalogCategory.ConcreteAndLime, CreativeCatalogTab.ToolsAndWeapons, ItemCarryMode.OneHandBucket, ItemDropRule.UprightBucket,
                ItemSemanticFlags.IsBucket | ItemSemanticFlags.IsBrickHodLoadable,
                2, CarryKindDualBuckets, 99, 99, HolsterSlotHandheldItem, MaterialIdCatalog.CrushedLimeAggregate, ItemIconArchetype.FreshConcreteBucket, Glb,
                22.00f, 0, 2, 2, 6, 0, 16, "Items", "PouringConcreteBucket.glb", MaterialIdCatalog.WetPortlandConcrete, MaterialIdCatalog.CrushedLimeAggregate, 0.24f, 1.08f);

            Reg(InventoryItemKind.RomanPozzolanaConcreteBucket, "Roma Puzolan Betonu Kovası (Su Geçirmez Hidrolik Beton)", "Roman Pozzolana Concrete Bucket", "RmaBtn", "Roma Puzolan Betonu Kovası", "[RMB] Kalıba Hidrolik Beton Dök",
                "[Sağ Tık] Su Altı / Nemli Temel ve Tonoz Kalıplarına Puzolanik Hidrolik Beton Dök", "roma puzolan beton kova roman concrete",
                ItemCatalogCategory.ConcreteAndLime, CreativeCatalogTab.ToolsAndWeapons, ItemCarryMode.OneHandBucket, ItemDropRule.UprightBucket,
                ItemSemanticFlags.IsBucket | ItemSemanticFlags.IsBrickHodLoadable,
                2, CarryKindDualBuckets, 100, 100, HolsterSlotHandheldItem, MaterialIdCatalog.LimeMortarStoneWall, ItemIconArchetype.FreshConcreteBucket, Glb,
                21.00f, 0, 2, 2, 6, 0, 16, "Items", "PouringConcreteBucket.glb", MaterialIdCatalog.WetPortlandConcrete, MaterialIdCatalog.LimeMortarStoneWall, 0.24f, 1.08f);

            Reg(InventoryItemKind.HydraulicResonanceConcreteBucket, "Hidrolik Rezonans Betonu Kovası (Anıtsal Yüksek Dayanım Betonu)", "Hydraulic Resonance Concrete Bucket", "RznBtn", "Hidrolik Rezonans Betonu", "[RMB] C40 Yüksek Dayanım Dök",
                "[Sağ Tık] Çok Katlı Kolon/Tabliye Kalıplarına C40 Yüksek Dayanımlı Rezonans Betonu Dök", "hidrolik rezonans beton c40 kova",
                ItemCatalogCategory.ConcreteAndLime, CreativeCatalogTab.ToolsAndWeapons, ItemCarryMode.OneHandBucket, ItemDropRule.UprightBucket,
                ItemSemanticFlags.IsBucket | ItemSemanticFlags.IsBrickHodLoadable,
                2, CarryKindDualBuckets, 101, 101, HolsterSlotHandheldItem, MaterialIdCatalog.CuredReinforcedConcrete, ItemIconArchetype.FreshConcreteBucket, Glb,
                23.00f, 0, 2, 2, 6, 0, 16, "Items", "PouringConcreteBucket.glb", MaterialIdCatalog.WetPortlandConcrete, MaterialIdCatalog.CuredReinforcedConcrete, 0.24f, 1.08f);

            Reg(InventoryItemKind.IronScrewJackProp, "Vidalı Demir Dikme (Ağır Tabliye & Kemer Altı İnce Ayarlı Dikme)", "Iron Screw-Jack Prop", "VdlDkm", "Vidalı Demir Dikme", "[LMB] Ağır Tabliye Altına Kur",
                "[Sol Tık] Çok Katlı Ağır Betonarme Tabliye Altına Yüksek Taşıma Kapasiteli Vidalı Dikme Kur", "vidali demir dikme screw jack prop",
                ItemCatalogCategory.ConcreteAndLime, CreativeCatalogTab.ToolsAndWeapons, ItemCarryMode.Shoulder, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                2, CarryKindTimberBoardStack, 79, 79, HolsterSlotHandheldItem, MaterialIdCatalog.Steel, ItemIconArchetype.TelescopicProp, Glb,
                26.00f, 0, 1, 0, 5, 8, 16, "Structures_Modular", "IronScrewJackProp.glb", 0, 0, 0.34f, 1.48f);

            Reg(InventoryItemKind.BrickHod, "Omuz Tuğla/Harç Teknesi (Tuğla & Harç Taşıma Aparatı)", "Brick Hod", "TğlTkn", "Omuz Tuğla Teknesi", "[E] Tuğla Yükle (Kimlik Korunur)",
                "Omuzda 12 Pişmiş Tuğla veya 8 Kerpiç Tuğlayı Kimlik ve Nemini Kaybetmeden İskelede Taşır", "omuz tugla teknesi brick hod",
                ItemCatalogCategory.ContainersAndLogistics, CreativeCatalogTab.ToolsAndWeapons, ItemCarryMode.Shoulder, ItemDropRule.ContainerPreservePayload, ItemSemanticFlags.IsContainer,
                2, CarryKindBrickHod, 94, 94, HolsterSlotHandheldItem, MaterialIdCatalog.OakWood, ItemIconArchetype.SlidingFormwork, Glb,
                3.50f, 0, 1, 0, 4, 0, 8, "Items", "BrickHod.glb", 0, 0, 0.32f, 1.48f);

            Reg(InventoryItemKind.LogAndSteelCart, "Kütük & Çelik Profil Arabası (Ağır Uzun Eleman Nakliyesi)", "Log and Steel Cart", "KtkArb", "Kütük & Çelik Arabası", "[E] Ağır Kütük/H-Profil Yükle",
                "[Sağ Tık] Şantiyeye Kur; 3× Ağır Kütük veya 140 kg Çelik H-Kolonu Çekerek Naklet", "kutuk celik arabasi log steel cart",
                ItemCatalogCategory.ContainersAndLogistics, CreativeCatalogTab.ToolsAndWeapons, ItemCarryMode.CartOnly, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.IsContainer,
                2, CarryKindFurnitureObj, 90, 90, HolsterSlotHandheldItem, MaterialIdCatalog.OakWood, ItemIconArchetype.SlidingFormwork, Glb,
                45.00f, 0, 1, 0, 0, 0, 0, "Siege_And_Vehicles", "LogAndSteelCart.glb", 0, 0, 0.34f, 1.48f);

            Reg(InventoryItemKind.SiteTarpaulinShed, "Şantiye Branda Sundurması (Çimento & Kireç Yağmur Koruması)", "Site Tarpaulin Shed", "BrndÇt", "Branda Sundurma", "[RMB] Yağmur Koruması Kur",
                "[Sağ Tık] Çimento Torbası ve Sönmemiş Kireç Kovalarını Yağmur Bozulmasından Koruyan Sundurma Kur", "branda sundurma tarpaulin shed yagmur",
                ItemCatalogCategory.ContainersAndLogistics, CreativeCatalogTab.ToolsAndWeapons, ItemCarryMode.TwoHandStack, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                2, CarryKindFurnitureObj, 90, 90, HolsterSlotHandheldItem, MaterialIdCatalog.TacticalCloth, ItemIconArchetype.SlidingFormwork, Glb,
                14.00f, 0, 1, 0, 3, 6, 0, "Structures_Modular", "SiteTarpaulinShed.glb", 0, 0, 0.34f, 1.48f);

            Reg(InventoryItemKind.StrawShippingCrate, "Samanlı Kırılgan Kasa (Cam & Kiremit Kırılma Korumalı Nakliye)", "Straw Shipping Crate", "SmnKsf", "Samanlı Kırılgan Kasa", "[E] Cam/Kiremit Koy (%0 Kırılma)",
                "İçine Konulan Pencere Camı, Kiremit ve Kil Potaları Düşme/Çarpma Kırılmasından %100 Korur", "samanli kasa straw shipping crate kirilgan",
                ItemCatalogCategory.ContainersAndLogistics, CreativeCatalogTab.ToolsAndWeapons, ItemCarryMode.TwoHandStack, ItemDropRule.ContainerPreservePayload, ItemSemanticFlags.IsContainer,
                1, CarryKindShippingCrate, 94, 62, HolsterSlotHandheldItem, MaterialIdCatalog.OakWood, ItemIconArchetype.SlidingFormwork, Glb,
                4.00f, 0, 1, 0, 4, 0, 12, "Items", "StrawShippingCrate.glb", 0, 0, 0.28f, 1.48f);

            Reg(InventoryItemKind.HandQuernStone, "El Değirmeni Taşı (Klinker & Tahıl Öğütme)", "Hand Quern Stone", "ElDğrm", "El Değirmeni Taşı", "[RMB] Kur | [E] Klinker/Tahıl Öğüt",
                "[Sağ Tık] Zemine Kur; Çimento Klinkeri, Pişmiş Tuğla (Puzolan) ve Tahılı Elle Öğütür", "el degirmeni quern stone ogutme",
                ItemCatalogCategory.StationsAndMachinery, CreativeCatalogTab.ToolsAndWeapons, ItemCarryMode.TwoHandStack, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                2, CarryKindFurnitureObj, 90, 90, HolsterSlotHandheldItem, MaterialIdCatalog.Stone, ItemIconArchetype.SlidingFormwork, Glb,
                32.00f, 0, 1, 0, 1, 2, 0, "Workshops_29Devices", "HandQuernStone.glb", 0, 0, 0.28f, 1.48f);

            Reg(InventoryItemKind.ConcreteMixingTrough, "Beton Karma Teknesi (Taze Beton Hazırlama İstasyonu)", "Concrete Mixing Trough", "BtnTkn", "Beton Karma Teknesi", "[RMB] Kur | [E] 4 Beton Karıştır",
                "[Sağ Tık] Şantiyeye Kur; Çimento/Kireç + Kum + Çakıl + Su ile 4 Tip Viskoz Beton Üretir", "beton karma teknesi concrete mixing trough",
                ItemCatalogCategory.StationsAndMachinery, CreativeCatalogTab.ToolsAndWeapons, ItemCarryMode.TwoHandStack, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                2, CarryKindFurnitureObj, 90, 90, HolsterSlotHandheldItem, MaterialIdCatalog.OakWood, ItemIconArchetype.SlidingFormwork, Glb,
                42.00f, 0, 1, 0, 1, 2, 0, "Workshops_29Devices", "ConcreteMixingTrough.glb", 0, 0, 0.32f, 1.48f);

            Reg(InventoryItemKind.MortarSlakingTrough, "Kireç Söndürme & Harç Teknesi (Harç Hazırlama İstasyonu)", "Mortar Slaking Trough", "HrçTkn", "Kireç Söndürme Teknesi", "[RMB] Kur | [E] Kireç Söndür",
                "[Sağ Tık] Şantiyeye Kur; Sönmemiş Kireç + Su ile Sönmüş Kireç ve Kireç/Horasan Harcı Üretir", "kirec sondurme harc teknesi mortar slaking trough",
                ItemCatalogCategory.StationsAndMachinery, CreativeCatalogTab.ToolsAndWeapons, ItemCarryMode.TwoHandStack, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                2, CarryKindFurnitureObj, 90, 90, HolsterSlotHandheldItem, MaterialIdCatalog.OakWood, ItemIconArchetype.SlidingFormwork, Glb,
                38.00f, 0, 1, 0, 1, 2, 0, "Workshops_29Devices", "MortarSlakingTrough.glb", 0, 0, 0.32f, 1.48f);

            Reg(InventoryItemKind.SiteBrazier, "Şantiye Mangalı (Soğuk Havada Beton Kür Koruma Isıtıcısı)", "Site Brazier", "Mngl", "Şantiye Mangalı", "[RMB] Kur | [E] Yakıt Ekle",
                "[Sağ Tık] Don Riskli Havada Beton Kalıplarının Yanına Kurarak Kür Donmasını Önler ve Kurutmayı Hızlandırır", "santiye mangali site brazier isitici",
                ItemCatalogCategory.StationsAndMachinery, CreativeCatalogTab.ToolsAndWeapons, ItemCarryMode.TwoHandStack, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                2, CarryKindFurnitureObj, 90, 90, HolsterSlotHandheldItem, MaterialIdCatalog.Steel, ItemIconArchetype.SlidingFormwork, Glb,
                18.00f, 0, 1, 0, 2, 0, 0, "Workshops_29Devices", "SiteBrazier.glb", 0, 0, 0.30f, 1.48f);

            Reg(InventoryItemKind.WaterwheelAssembly, "Su Çarkı Düzeneği (Mekanik Güç Tahrik Ünitesi)", "Waterwheel Assembly", "SuÇrk", "Su Çarkı Düzeneği", "[RMB] Akarsuya Kur (Tork Üretir)",
                "Akarsu Yatağına Kurularak Paletli Mikser, Otomatik Körük ve Torna Tezgâhına Sürekli Tork Verir", "su carki waterwheel tork mekanik",
                ItemCatalogCategory.StationsAndMachinery, CreativeCatalogTab.ToolsAndWeapons, ItemCarryMode.CartOnly, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                2, CarryKindFurnitureObj, 90, 90, HolsterSlotHandheldItem, MaterialIdCatalog.OakWood, ItemIconArchetype.SlidingFormwork, Glb,
                120.00f, 0, 0, 0, 0, 1, 0, "Workshops_29Devices", "WaterwheelAssembly.glb", 0, 0, 0.36f, 1.48f);

            Reg(InventoryItemKind.MechanicalAutoBellows, "Mekanik Otomatik Körük (1450 °C Sürekli Fırın Üfleci)", "Mechanical Auto-Bellows", "OtoKrk", "Mekanik Otomatik Körük", "[RMB] Fırına Bağla (1450 °C)",
                "Tork Şaftıyla Beslendiğinde Kireç/İzabe Fırınını Elle Pompalamadan 1450 °C Klinker Isısına Çıkarır", "otomatik koruk mechanical bellows 1450",
                ItemCatalogCategory.StationsAndMachinery, CreativeCatalogTab.ToolsAndWeapons, ItemCarryMode.TwoHandStack, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                2, CarryKindFurnitureObj, 90, 90, HolsterSlotHandheldItem, MaterialIdCatalog.LeatherPadding, ItemIconArchetype.SlidingFormwork, Glb,
                24.00f, 0, 1, 0, 2, 0, 0, "Workshops_29Devices", "MechanicalAutoBellows.glb", 0, 0, 0.30f, 1.48f);

            Reg(InventoryItemKind.ContinuousPaddleMixer, "Sürekli Paletli Mikser (Yüksek Kapasiteli Beton Üretimi)", "Continuous Paddle Mixer", "PltKrs", "Sürekli Paletli Mikser", "[RMB] Şafta Bağla & Beton Üret",
                "Su Çarkı veya Buhar Motoru Torkuyla Bağlandığında Seri Taze Beton Kovası Karıştırır", "paletli mikser paddle mixer beton",
                ItemCatalogCategory.StationsAndMachinery, CreativeCatalogTab.ToolsAndWeapons, ItemCarryMode.CartOnly, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                2, CarryKindFurnitureObj, 90, 90, HolsterSlotHandheldItem, MaterialIdCatalog.Steel, ItemIconArchetype.SlidingFormwork, Glb,
                48.00f, 0, 0, 0, 1, 2, 0, "Workshops_29Devices", "ContinuousPaddleMixer.glb", 0, 0, 0.34f, 1.48f);

            Reg(InventoryItemKind.HaulerCarryHook, "Taşıyıcı Demir Kanca (Ağır Kütük/Kiriş Çekme & Kaldırma)", "Hauler Carry Hook", "TşmKnc", "Taşıyıcı Demir Kanca", "[LMB] Ağır Kütük/Taş Çek",
                "Ağır Kütük, Kesme Taş ve Çelik Profilleri Ergonomik Tutuşla El Arabasına/Vince Yükler", "tasiyici kanca hauler hook",
                ItemCatalogCategory.ToolsAndWeapons, CreativeCatalogTab.ToolsAndWeapons, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                0, CarryKindNone, 95, 95, HolsterSlotHandheldItem, MaterialIdCatalog.Steel, ItemIconArchetype.FloorJoistStrap, Glb,
                2.60f, 1, 1, 0, 8, 0, 16, "Items", "HaulerCarryHook.glb", 0, 0, 0.28f, 1.38f);

            Reg(InventoryItemKind.IronTongs, "Demirci Maşası (Kızgın Demir & Pota Tutma)", "Blacksmith Iron Tongs", "Kıskaç", "Demirci Maşası", "[E] 1360 °C Çelik Külçe Çek",
                "1360 °C İzabe Ocağından Akkor Çelik Külçesi ve Kızgın Çelik Plakaları Yanmadan Tutar", "demirci masasi kiskac iron tongs",
                ItemCatalogCategory.ToolsAndWeapons, CreativeCatalogTab.ToolsAndWeapons, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                0, CarryKindNone, 102, 102, HolsterSlotHandheldItem, MaterialIdCatalog.Steel, ItemIconArchetype.FloorJoistStrap, Ded,
                1.85f, 1, 1, 0, 12, 0, 16, "", "", 0, 0, 0.34f, 1.38f, 0.30f, -0.22f, 0.56f, 54f, -14f, 10f);

            Reg(InventoryItemKind.WoodAsh, "Odun Külü (Harç, Gübre & Kimya Hammaddesi)", "Wood Ash", "Kül", "Odun Külü", "[E] Pas Temizle / Sır Katkısı",
                "Taşçı Keskisiyle Birlikte Paslanmış Montaj Parçalarını Temizler ve Kül Sırı/Harç Katkısı Olur", "odun kulu wood ash pas",
                ItemCatalogCategory.RawResources, CreativeCatalogTab.ToolsAndWeapons, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.IsBrickHodLoadable,
                0, CarryKindNone, 103, 103, HolsterSlotHandheldItem, MaterialIdCatalog.LooseRubble, ItemIconArchetype.SoilMound, Shr,
                0.40f, 24, 12, 24, 64, 0, 128, "", "", 0, 0, 0.20f, 1.82f,
                iconCol1: PackRgba(143, 143, 138), iconCol2: PackRgba(194, 194, 186));

            Reg(InventoryItemKind.BrickRubble, "Tuğla Molozu (Dolgu & Horasan Agregası)", "Brick Rubble", "TğlMlz", "Tuğla Molozu", "[E] Öğüt -> Horasan/Puzolan",
                "Yıkımdan Çıkan Kırık Tuğla Molozu; Değirmende Öğütülerek Horasan Harcı Katkısına Dönüşür", "tugla molozu brick rubble horasan",
                ItemCatalogCategory.MasonryAndClay, CreativeCatalogTab.ToolsAndWeapons, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.IsBrickHodLoadable,
                0, CarryKindNone, 104, 104, HolsterSlotHandheldItem, MaterialIdCatalog.FiredClayBrick, ItemIconArchetype.RoughStone, Shr,
                1.80f, 12, 6, 12, 48, 0, 96, "", "", 0, MaterialIdCatalog.FiredClayBrick, 0.21f, 1.82f);

            Reg(InventoryItemKind.ToolSledgehammer, "Ağır Yıkım Balyozu (6.5 kg — Çift Tık Yıkım)", "Demolition Sledgehammer", "Balyoz", "Ağır Yıkım Balyozu", "[LMB ×2] Yapı Elemanını Kır",
                "[Sol Tık ×2 (3.0 sn)] Taşıyıcı/Prizli Bloğu Parçala (%0 Sağlam / %60 Moloz)", "balyoz yikim sledgehammer",
                ItemCatalogCategory.ToolsAndWeapons, CreativeCatalogTab.ToolsAndWeapons, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                0, CarryKindNone, 105, 105, HolsterSlotHandheldItem, MaterialIdCatalog.Steel, ItemIconArchetype.Sledgehammer, Ded,
                6.50f, 1, 1, 0, 2, 0, 4, "", "", 0, 0, 0.44f, 1.38f, 0.30f, -0.22f, 0.56f, 58f, -14f, 10f);

            Reg(InventoryItemKind.DemolitionChargeTNT, "Yıkım TNT Paketi (3 sn Fitil / [E] İptal)", "Demolition Charge TNT", "TNT", "Yıkım TNT Paketi", "[RMB] 3sn Fitil Kur | [E] İptal",
                "[Sağ Tık] 3 sn Fitilli TNT Yerleştir (4.5 m Çekirdek) | [E Basılı] 2.5 sn İptal", "tnt patlayici yikim demolition",
                ItemCatalogCategory.ToolsAndWeapons, CreativeCatalogTab.ToolsAndWeapons, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                0, CarryKindNone, 106, 106, HolsterSlotHandheldItem, MaterialIdCatalog.RubyGem, ItemIconArchetype.DemolitionTnt, Ded,
                2.50f, 4, 2, 0, 12, 0, 24, "", "", 0, 0, 0.24f, 1.30f);

            // --- 148..173: Bolum E 1800'ler Mekanik/Buharli Motor, Kazan, Is Makinesi & Zaman Runleri ---
            uint colTool = PackRgba(194, 143, 56);
            uint colPart = PackRgba(199, 122, 56);
            uint colMach = PackRgba(117, 87, 51);

            Reg(InventoryItemKind.SteamRockDrill, "Buharlı Darbeli Kaya Delgisi (15 m Hortum · 2× Kırma Hızı)", "Steam Rock Drill", "KyaDlg", "Buharlı Kaya Delgisi", "[LMB Basılı] 2× Hızlı Kaya Del",
                "[Sol Tık Basılı] Sert Kayayı Kazmanın 2× Hızında Kır (25 sn Sonra 10 sn Soğuma)", "buharli kaya delgisi steam rock drill",
                ItemCatalogCategory.ToolsAndWeapons, CreativeCatalogTab.ToolsAndWeapons, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                0, CarryKindNone, 107, 107, HolsterSlotHandheldItem, MaterialIdCatalog.Steel, ItemIconArchetype.MachineryAccent, Glb,
                8.20f, 1, 1, 0, 2, 0, 4, "Machinery_E", "steam_rock_drill_world.glb", 0, 0, 0.46f, 1.32f, 0.30f, -0.22f, 0.54f, 16f, 18f, -6f, iconCol1: colTool);

            Reg(InventoryItemKind.CoalChunk, "Taş Kömürü Parçası (1410°C Yüksek Isı · 43.2 sn Yanma)", "Mineral Coal Chunk", "TşKmr", "Taş Kömürü", "[E] Kazan / 1410°C İzabe Yakıtı",
                "Yüksek Isı Fırınında 1410°C Çelik Dökümü veya Kazanda 45 sn Ön Isıtma İçin Kullan", "tas komuru coal yakit 1410",
                ItemCatalogCategory.RawResources, CreativeCatalogTab.ToolsAndWeapons, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.IsFuel | ItemSemanticFlags.IsBrickHodLoadable,
                0, CarryKindNone, 108, 108, HolsterSlotHandheldItem, MaterialIdCatalog.Coal, ItemIconArchetype.RoughStone, Glb,
                1.15f, 16, 8, 16, 48, 0, 96, "Machinery_E", "coal_chunk_world.glb", 0, MaterialIdCatalog.Coal, 0.19f, 1.65f);

            Reg(InventoryItemKind.SteelIngot, "Karbonlu Çelik Külçesi (Taş Kömürü + Demir Maşa ile Döküm)", "Carbon Steel Ingot", "ÇlkKlç", "Karbonlu Çelik Külçe", "[E] Torna & Örste İşle",
                "Torna & Perçin Tezgâhında ≥700 °C Sıcak Plaka veya Soğuk Mil/Aks Üretiminde Kullanılır", "celik kulce steel ingot karbon",
                ItemCatalogCategory.SteelAndForging, CreativeCatalogTab.ToolsAndWeapons, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.IsBrickHodLoadable,
                0, CarryKindNone, 109, 109, HolsterSlotBlock, MaterialIdCatalog.Steel, ItemIconArchetype.MachineryAccent, Glb,
                3.40f, 6, 3, 6, 24, 0, 48, "Machinery_E", "steel_ingot_world.glb", 0, 0, 0.22f, 1.65f, craftToken: "SteelIngot", iconCol1: PackRgba(148, 163, 184));

            Reg(InventoryItemKind.ForgedIronPlate, "Dövme Çelik Plaka (8.5 kg · ≥700°C Sıcak İşlem)", "Forged Steel Plate", "ÇlkPlk", "Dövme Çelik Plaka", "[E] Montaj Tezgâhına Yerleştir",
                "Mekanik Montaj Tezgâhında Buhar Kazanı, Dişli Çark ve Buhar Pistonu Gövdesi Oluşturur", "dovme celik plaka forged plate",
                ItemCatalogCategory.SteelAndForging, CreativeCatalogTab.ArchitectureAndMachinery, ItemCarryMode.TwoHandStack, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.IsBrickHodLoadable,
                1, CarryKindTimberBoardStack, 110, 110, HolsterSlotHandheldItem, MaterialIdCatalog.Steel, ItemIconArchetype.MachineryAccent, Glb,
                8.50f, 0, 2, 4, 12, 8, 24, "Machinery_E", "forged_iron_plate_world.glb", 0, 0, 0.32f, 1.35f, iconCol1: colPart);

            Reg(InventoryItemKind.MachinedShaftAxle, "Tornalanmış Mil / Aks (6.2 kg · Soğuk/Sıcak İşlenebilir)", "Machined Shaft Axle", "TrnMil", "Tornalanmış Mil / Aks", "[E] Tork Şaftı / Montaj",
                "Mekanik Montaj Tezgâhında Dişli/Piston Mili veya Tork İletim Şaftı Olarak Kullanılır", "tornalanmis mil aks shaft axle",
                ItemCatalogCategory.SteelAndForging, CreativeCatalogTab.ArchitectureAndMachinery, ItemCarryMode.TwoHandStack, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                1, CarryKindTimberBoardStack, 111, 111, HolsterSlotHandheldItem, MaterialIdCatalog.Steel, ItemIconArchetype.MachineryAccent, Glb,
                6.20f, 0, 2, 0, 12, 8, 24, "Machinery_E", "machined_shaft_axle_world.glb", 0, 0, 0.34f, 1.35f, iconCol1: colPart);

            Reg(InventoryItemKind.RivetFastenerSet, "Çelik Perçin Takımı (1 Demir Çubuk → 4× Takım)", "Steel Rivet Fastener Set", "PrçTkm", "Çelik Perçin Takımı", "[E] Lokma Anahtarıyla Perçinle",
                "Montaj Tezgâhında ve Buhar Kazanı Birleştirmelerinde Lokma Anahtarıyla Sıkılır", "percin takimi rivet fastener",
                ItemCatalogCategory.SteelAndForging, CreativeCatalogTab.ToolsAndWeapons, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                0, CarryKindNone, 112, 112, HolsterSlotHandheldItem, MaterialIdCatalog.Steel, ItemIconArchetype.MachineryAccent, Glb,
                1.20f, 12, 6, 0, 36, 0, 64, "Machinery_E", "rivet_fastener_set_world.glb", 0, 0, 0.20f, 1.50f, iconCol1: colPart);

            Reg(InventoryItemKind.GearWheel, "Dişli Çark (4 Yuva: Mil + 2 Plaka + Perçin)", "Mechanical Gear Wheel", "Dişli", "Mekanik Dişli Çark", "[E] Buhar Motoru / Vinç Montajı",
                "Buhar Motoru, Kule Vinç ve Paletli Şasi Aktarma Organlarında Tork Çarpanı Sağlar", "disli cark gear wheel",
                ItemCatalogCategory.StationsAndMachinery, CreativeCatalogTab.ArchitectureAndMachinery, ItemCarryMode.TwoHandStack, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                1, CarryKindFurnitureObj, 113, 113, HolsterSlotHandheldItem, MaterialIdCatalog.Steel, ItemIconArchetype.MachineryAccent, Glb,
                11.00f, 0, 1, 0, 6, 6, 12, "Machinery_E", "gear_wheel_world.glb", 0, 0, 0.30f, 1.40f, iconCol1: colPart);

            Reg(InventoryItemKind.SteamPiston, "Buhar Pistonu (4 Yuva: Plaka + Mil + Perçin + Bakır Tel)", "Steam Piston", "Piston", "Buhar Pistonu", "[E] Motor / Pompa Montajı",
                "Buhar Motoru Bloğu, Beton Pompası ve Ekskavatör Bom Tahrikinde Basıncı Harekete Çevirir", "buhar pistonu steam piston",
                ItemCatalogCategory.StationsAndMachinery, CreativeCatalogTab.ArchitectureAndMachinery, ItemCarryMode.TwoHandStack, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                1, CarryKindFurnitureObj, 114, 114, HolsterSlotHandheldItem, MaterialIdCatalog.Steel, ItemIconArchetype.MachineryAccent, Glb,
                14.50f, 0, 1, 0, 4, 6, 12, "Machinery_E", "steam_piston_world.glb", 0, 0, 0.30f, 1.40f, iconCol1: colPart);

            Reg(InventoryItemKind.PressureSafetyValve, "Pirinç Emniyet Valfi (8.8 bar Buhar Tahliyesi)", "Pressure Safety Valve", "Valf", "Pirinç Emniyet Valfi", "[E] Buhar Kazanına Tak (8.8 bar)",
                "Buhar Kazanında 8.8 bar Aşırı Basıncı Otomatik Tahliye Ederek Kazan Patlamasını Önler", "emniyet valfi pressure safety valve",
                ItemCatalogCategory.StationsAndMachinery, CreativeCatalogTab.ToolsAndWeapons, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                0, CarryKindNone, 115, 115, HolsterSlotHandheldItem, MaterialIdCatalog.Bronze, ItemIconArchetype.MachineryAccent, Glb,
                3.80f, 2, 1, 0, 12, 0, 16, "Machinery_E", "pressure_safety_valve_world.glb", 0, 0, 0.22f, 1.50f, iconCol1: colPart);

            Reg(InventoryItemKind.MechanicalRelayCoil, "Anahtar, Bobin ve Röle (Maks 24 m Tel Menzili)", "Mechanical Relay Coil", "Bobin", "Mekanik Röle & Bobin", "[E] 24m Uzaktan Kumanda Bağla",
                "Bakır Tel Makarasıyla 24 m Mesafeye Kadar Buhar Vanalarını ve Asansörü Uzaktan Tetikler", "bobin role anahtar relay coil",
                ItemCatalogCategory.StationsAndMachinery, CreativeCatalogTab.ToolsAndWeapons, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                0, CarryKindNone, 116, 116, HolsterSlotHandheldItem, MaterialIdCatalog.CopperOre, ItemIconArchetype.MachineryAccent, Glb,
                2.10f, 4, 2, 0, 16, 0, 24, "Machinery_E", "mechanical_relay_coil_world.glb", 0, 0, 0.22f, 1.50f, iconCol1: colPart);

            Reg(InventoryItemKind.SteamBoiler, "Perçinli Buhar Kazanı (120 L · 4–8 bar Çalışma Bandı)", "Riveted Steam Boiler", "Kazan", "Perçinli Buhar Kazanı", "[RMB] Kur | Tatlı Su + Kömür Yükle",
                "120 L Tatlı Su ve Kömürle 4–8 bar Buhar Üretir; Kuru Yanmada (≥4 bar) Patlama Riski Vardır!", "percinli buhar kazani steam boiler",
                ItemCatalogCategory.StationsAndMachinery, CreativeCatalogTab.ArchitectureAndMachinery, ItemCarryMode.CartOnly, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                2, CarryKindFurnitureObj, 117, 117, HolsterSlotHandheldItem, MaterialIdCatalog.Steel, ItemIconArchetype.MachineryAccent, Glb,
                185.00f, 0, 0, 0, 0, 1, 1, "Machinery_E", "steam_boiler_world.glb", 0, 0, 0.36f, 1.15f, iconCol1: colMach);

            Reg(InventoryItemKind.SteamEngineBlock, "Mekanik Buhar Motoru Bloğu (533.6 Nm Pik Tork)", "Steam Engine Block", "BhrMtr", "Buhar Motoru Bloğu", "[E] Şaft Ağına / Ekskavatöre Kur",
                "Buhar Kazanına Bağlandığında 533.6 Nm Pik Tork Üretir veya Ekskavatör 2. Aşamasında Takılır", "buhar motoru steam engine tork",
                ItemCatalogCategory.StationsAndMachinery, CreativeCatalogTab.ArchitectureAndMachinery, ItemCarryMode.CartOnly, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                2, CarryKindFurnitureObj, 118, 118, HolsterSlotHandheldItem, MaterialIdCatalog.Steel, ItemIconArchetype.MachineryAccent, Glb,
                240.00f, 0, 0, 0, 0, 1, 1, "Machinery_E", "steam_engine_block_world.glb", 0, 0, 0.36f, 1.15f, iconCol1: colMach);

            Reg(InventoryItemKind.TrackedChassisKit, "Paletli Ağır Şasi Kiti (Ekskavatör 2. Aşama)", "Tracked Chassis Kit", "PtlŞsi", "Paletli Ağır Şasi", "[E] Ağır Makine Sehpasına Kur",
                "Ağır Makine Montaj Sehpasına (4×6 m) İlk Aşama Olarak Yerleştirilen Paletli Yürüyüş Şasisi", "paletli sasi tracked chassis ekskavator",
                ItemCatalogCategory.StationsAndMachinery, CreativeCatalogTab.ArchitectureAndMachinery, ItemCarryMode.CartOnly, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                2, CarryKindFurnitureObj, 119, 119, HolsterSlotHandheldItem, MaterialIdCatalog.Steel, ItemIconArchetype.MachineryAccent, Glb,
                420.00f, 0, 0, 0, 0, 0, 1, "Machinery_E", "tracked_chassis_world.glb", 0, 0, 0.38f, 1.10f, iconCol1: colMach);

            Reg(InventoryItemKind.ExcavatorBoomAndBucket, "Ekskavatör Bomu ve Kepçe (1:1.25 Kabarma Kazısı)", "Excavator Boom and Bucket", "BomKpç", "Ekskavatör Bom & Kepçesi", "[E] Şasi + Motor Üstüne Monte Et",
                "Montaj Sehpasındaki Şasi + Buhar Motoru Üzerine Takılarak Buharlı Ekskavatörü Tamamlar", "ekskavator bom kepce boom bucket",
                ItemCatalogCategory.StationsAndMachinery, CreativeCatalogTab.ArchitectureAndMachinery, ItemCarryMode.CartOnly, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                2, CarryKindFurnitureObj, 120, 120, HolsterSlotHandheldItem, MaterialIdCatalog.Steel, ItemIconArchetype.MachineryAccent, Glb,
                280.00f, 0, 0, 0, 0, 1, 1, "Machinery_E", "excavator_boom_bucket_world.glb", 0, 0, 0.38f, 1.10f, iconCol1: colMach);

            Reg(InventoryItemKind.SteamExcavatorKit, "Buharlı Ekskavatör (Max 8 · 18° Eğim · 2,500 kg Yüklü)", "Steam Excavator Kit", "Ekskvt", "Buharlı Ekskavatör", "[RMB] Düz Zemine Kur | [E] Bin",
                "18° Eğim Sınırlı, Cırcır Frenli ve 1:1.25 Toprak Kabarma Oranlı Buharlı Hafriyat Ekskavatörü", "buharli ekskavator steam excavator hafriyat",
                ItemCatalogCategory.StationsAndMachinery, CreativeCatalogTab.ArchitectureAndMachinery, ItemCarryMode.CartOnly, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                2, CarryKindFurnitureObj, 121, 121, HolsterSlotHandheldItem, MaterialIdCatalog.Steel, ItemIconArchetype.MachineryAccent, Glb,
                940.00f, 0, 0, 0, 0, 0, 0, "Machinery_E", "steam_excavator_world.glb", 0, 0, 0.40f, 1.00f, iconCol1: colMach);

            Reg(InventoryItemKind.SteamTowerCraneKit, "Buharlı Kule Palanga Vinci (28 m · 80 m Menzil · 1500 kg)", "Steam Tower Crane Kit", "KulVnç", "Buharlı Kule Vinci", "[RMB] Şantiyeye Kur (1500 kg)",
                "28 m Yükseklik ve 80 m Yatay Menzilde 1500 kg Ağır Çelik/Beton Yüklerini Yüksek Katlara Kaldırır", "buharli kule vinci tower crane",
                ItemCatalogCategory.StationsAndMachinery, CreativeCatalogTab.ArchitectureAndMachinery, ItemCarryMode.CartOnly, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                2, CarryKindFurnitureObj, 122, 122, HolsterSlotHandheldItem, MaterialIdCatalog.Steel, ItemIconArchetype.MachineryAccent, Glb,
                310.00f, 0, 0, 0, 0, 1, 1, "Machinery_E", "steam_tower_crane_world.glb", 0, 0, 0.40f, 1.00f, iconCol1: colMach);

            Reg(InventoryItemKind.SteamConcretePumpKit, "Pistonlu Beton Pompası (75 m Dikey / 40 m Yatay · 120 L/dk)", "Steam Concrete Pump Kit", "BtnPmp", "Pistonlu Beton Pompası", "[RMB] Kur & Boru Hattı Bağla",
                "75 m Dikey / 40 m Yatay Menzilde 120 L/dk Debiyle Yüksek Kat Kalıplarına Taze Beton Basar", "beton pompasi steam concrete pump",
                ItemCatalogCategory.StationsAndMachinery, CreativeCatalogTab.ArchitectureAndMachinery, ItemCarryMode.CartOnly, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                2, CarryKindFurnitureObj, 123, 123, HolsterSlotHandheldItem, MaterialIdCatalog.Steel, ItemIconArchetype.MachineryAccent, Glb,
                265.00f, 0, 0, 0, 0, 1, 1, "Machinery_E", "steam_concrete_pump_world.glb", 0, 0, 0.38f, 1.10f, iconCol1: colMach);

            Reg(InventoryItemKind.RopeSiteHoistKit, "Halatlı Şantiye Asansörü (80 m · 2 Oyuncu + 400 kg)", "Rope Site Hoist Kit", "HltAsn", "Halatlı Şantiye Asansörü", "[RMB] Cepheye Kur (80m / 400kg)",
                "80 m Yüksekliğe Kadar 2 Oyuncu + 400 kg Şantiye Yükü Taşıyan Halatlı Cephe Asansörü", "santiye asansoru rope hoist",
                ItemCatalogCategory.StationsAndMachinery, CreativeCatalogTab.ArchitectureAndMachinery, ItemCarryMode.CartOnly, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                2, CarryKindFurnitureObj, 124, 124, HolsterSlotHandheldItem, MaterialIdCatalog.Steel, ItemIconArchetype.MachineryAccent, Glb,
                290.00f, 0, 0, 0, 0, 1, 1, "Machinery_E", "rope_site_hoist_world.glb", 0, 0, 0.38f, 1.10f, iconCol1: colMach);

            Reg(InventoryItemKind.DryingRuneStone, "Kurutma Rün Taşı (6× Hız · 1 Kristal = 10 dk Şarj)", "Drying Rune Stone", "KrtRün", "Kurutma Rün Taşı", "[RMB] 6.5m Menzile Kur (6× Hız)",
                "Kurutma Rafı Yakınına (6.5 m) Yerleştir: 6× Kurutma Hızı (İstiflenmez, Max Alınır)", "kurutma run tasi drying rune",
                ItemCatalogCategory.StationsAndMachinery, CreativeCatalogTab.ToolsAndWeapons, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                0, CarryKindNone, 125, 125, HolsterSlotConsumableOrScroll, MaterialIdCatalog.QuartzGem, ItemIconArchetype.MachineryAccent, Glb,
                3.50f, 2, 1, 0, 8, 0, 16, "Machinery_E", "drying_rune_stone_world.glb", 0, 0, 0.22f, 1.55f, iconCol1: PackRgba(242, 199, 66));

            Reg(InventoryItemKind.FlameTimeRuneStone, "Alev / Zaman Rün Taşı (4× Pişirme & Ön Isıtma)", "Flame Time Rune Stone", "AlvRün", "Alev / Zaman Rün Taşı", "[RMB] Fırın Yanına Kur (4× Hız)",
                "ClampKiln / Kazan Yakınına (6.5 m) Yerleştir: 4× Isıtma/Pişirme Hızı", "alev zaman run tasi flame rune",
                ItemCatalogCategory.StationsAndMachinery, CreativeCatalogTab.ToolsAndWeapons, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                0, CarryKindNone, 126, 126, HolsterSlotConsumableOrScroll, MaterialIdCatalog.RubyGem, ItemIconArchetype.MachineryAccent, Glb,
                3.50f, 2, 1, 0, 8, 0, 16, "Machinery_E", "flame_time_rune_stone_world.glb", 0, 0, 0.22f, 1.55f, iconCol1: PackRgba(245, 87, 36));

            Reg(InventoryItemKind.CoolingRuneStone, "Soğutma Rün Taşı (4× Soğuma / Tavlama)", "Cooling Rune Stone", "SğtRün", "Soğutma Rün Taşı", "[RMB] Fırın Yanına Kur (4× Soğuma)",
                "ClampKiln Yakınına (6.5 m) Yerleştir: 4× Soğuma Hızı", "sogutma run tasi cooling rune",
                ItemCatalogCategory.StationsAndMachinery, CreativeCatalogTab.ToolsAndWeapons, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                0, CarryKindNone, 127, 127, HolsterSlotConsumableOrScroll, MaterialIdCatalog.SapphireGem, ItemIconArchetype.MachineryAccent, Glb,
                3.50f, 2, 1, 0, 8, 0, 16, "Machinery_E", "cooling_rune_stone_world.glb", 0, 0, 0.22f, 1.55f, iconCol1: PackRgba(71, 189, 245));

            Reg(InventoryItemKind.BoilerRepairPatchKit, "Kazan Perçin Yama Takımı (+%35 Gövde & Valf Temizleme)", "Boiler Repair Patch Kit", "YmaTkm", "Kazan Perçin Yaması", "[E] Soğumuş Kazanı Onar (+%35)",
                "Soğumuş Kazanda [E]: +%35 Gövde Bütünlüğü & Tıkalı Valf Temizliği", "kazan yama takimi boiler patch",
                ItemCatalogCategory.ToolsAndWeapons, CreativeCatalogTab.ToolsAndWeapons, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                0, CarryKindNone, 128, 128, HolsterSlotHandheldItem, MaterialIdCatalog.CopperOre, ItemIconArchetype.MachineryAccent, Glb,
                2.80f, 4, 2, 0, 16, 0, 24, "Machinery_E", "boiler_repair_patch_kit_world.glb", 0, 0, 0.24f, 1.45f, iconCol1: colPart);

            Reg(InventoryItemKind.LatheAndAnvilStation, "Basit Torna & Perçin Tezgâhı (40/25 Nm Şaft Desteği)", "Lathe and Rivet Bench", "Torna", "Torna & Perçin Tezgâhı", "[RMB] Atölyeye Kur (40 Nm)",
                "Şaft Torkuyla (≥25 Nm) veya Elle Dövme Plaka, Mil, Perçin ve Bakır Tel Makarası İşler", "torna percin tezgahi lathe station",
                ItemCatalogCategory.StationsAndMachinery, CreativeCatalogTab.ArchitectureAndMachinery, ItemCarryMode.CartOnly, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                2, CarryKindFurnitureObj, 129, 129, HolsterSlotHandheldItem, MaterialIdCatalog.Steel, ItemIconArchetype.MachineryAccent, Glb,
                58.00f, 0, 0, 0, 1, 2, 2, "Machinery_E", "lathe_anvil_station_world.glb", 0, 0, 0.36f, 1.15f, iconCol1: colMach);

            Reg(InventoryItemKind.MechanicalAssemblyBench, "Mekanik Montaj Tezgâhı (Dişli/Piston/Valf Dizme)", "Mechanical Assembly Bench", "MntTzg", "Mekanik Montaj Tezgâhı", "[RMB] Kur | [E] Parça Diz & Sık",
                "Mil, Plaka, Perçin ve Bakır Teli Yuvalarına Dizip Lokma Anahtarıyla Dişli/Piston/Valf Üretir", "mekanik montaj tezgahi assembly bench",
                ItemCatalogCategory.StationsAndMachinery, CreativeCatalogTab.ArchitectureAndMachinery, ItemCarryMode.CartOnly, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                2, CarryKindFurnitureObj, 130, 130, HolsterSlotHandheldItem, MaterialIdCatalog.OakWood, ItemIconArchetype.MachineryAccent, Glb,
                54.00f, 0, 0, 0, 1, 2, 2, "Machinery_E", "mechanical_assembly_bench_world.glb", 0, 0, 0.36f, 1.15f, iconCol1: colMach);

            Reg(InventoryItemKind.HeavyMachineryYardBay, "Ağır Makine Montaj Sehpası (4×6 m · Ekskavatör Kurulum)", "Heavy Machinery Yard Bay", "MknShp", "Ağır Makine Sehpası", "[RMB] 4×6m Düz Sahaya Kur",
                "Paletli Şasi -> Buhar Motoru -> Bom & Kepçe Sırasıyla Buharlı Ekskavatör Montaj Sehpası", "agir makine montaj sehpasi yard bay",
                ItemCatalogCategory.StationsAndMachinery, CreativeCatalogTab.ArchitectureAndMachinery, ItemCarryMode.CartOnly, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                2, CarryKindFurnitureObj, 131, 131, HolsterSlotHandheldItem, MaterialIdCatalog.OakWood, ItemIconArchetype.MachineryAccent, Glb,
                90.00f, 0, 0, 0, 0, 1, 1, "Machinery_E", "heavy_machinery_yard_bay_world.glb", 0, 0, 0.38f, 1.10f, iconCol1: colMach);

            Reg(InventoryItemKind.CopperWireSpool, "Bakır Bobin Teli Makarası (2× Bakır Külçesi)", "Copper Wire Spool", "BkrTel", "Bakır Tel Makarası", "[E] Röle / Vana Hattı Çek (24m)",
                "Tornada Bakır Külçeden Çekilir; Mekanik Röle ile Buhar Vanaları Arasında 24 m Hat Bağlar", "bakir tel makara copper wire spool",
                ItemCatalogCategory.SteelAndForging, CreativeCatalogTab.ToolsAndWeapons, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                0, CarryKindNone, 132, 132, HolsterSlotHandheldItem, MaterialIdCatalog.CopperOre, ItemIconArchetype.MachineryAccent, Glb,
                1.60f, 8, 4, 0, 24, 0, 48, "Machinery_E", "copper_wire_spool_world.glb", 0, 0, 0.22f, 1.55f, iconCol1: colPart);

            // --- 1001..1007: Envantersiz Fiziksel Dunya Nesneleri (1:1 Olcu + ItemKindId == 0 Yasagi!) ---
            RegWorldObj(WorldPhysicalObjectId.BrickMold1, "Tekli Ahşap Tuğla Kalıbı (0.281×0.090×0.166 m)", "Single Brick Mold", "Kalıp1", "Tekli Tuğla Kalıbı",
                "[X/Q] Zemine Tekli Tuğla Kalıbı Olarak Bırak | [E] 1× Çiğ Tuğla Kalıpla", ItemCarryMode.TwoHandStack, ItemDropRule.PlaceStationOrMold,
                ItemSemanticFlags.IsMoldStation, CarryKindMoldCrate, MaterialIdCatalog.OakWood, 2.40f, 0.281f, 0.090f, 0.166f);

            RegWorldObj(WorldPhysicalObjectId.BrickMold4, "4'lü Ahşap Tuğla Kalıbı (0.530×0.090×0.300 m)", "Quad Brick Mold", "Kalıp4", "4'lü Tuğla Kalıbı",
                "[X/Q] Zemine 4'lü Tuğla Kalıbı Olarak Bırak | [E] 4× Çiğ Tuğla Kalıpla", ItemCarryMode.TwoHandStack, ItemDropRule.PlaceStationOrMold,
                ItemSemanticFlags.IsMoldStation, CarryKindMoldCrate, MaterialIdCatalog.OakWood, 4.20f, 0.530f, 0.090f, 0.300f);

            RegWorldObj(WorldPhysicalObjectId.BrickMold6, "6'lı Ahşap Tuğla Kalıbı (0.779×0.090×0.300 m)", "Six-Cell Brick Mold", "Kalıp6", "6'lı Tuğla Kalıbı",
                "[X/Q] Zemine 6'lı (3×2) Tuğla Kalıbı Olarak Bırak | [E] 6× Çiğ Tuğla Kalıpla", ItemCarryMode.TwoHandStack, ItemDropRule.PlaceStationOrMold,
                ItemSemanticFlags.IsMoldStation, CarryKindMoldCrate, MaterialIdCatalog.OakWood, 5.80f, 0.779f, 0.090f, 0.300f);

            RegWorldObj(WorldPhysicalObjectId.CurvedTileMold, "Eğrisel Çatı Kiremiti Kalıbı (0.268×0.090×0.398 m)", "Curved Roof Tile Mold", "KrmKlp", "Kiremit Kalıbı",
                "[X/Q] Zemine Kiremit Kalıbı Olarak Bırak | [E] Çiğ Kiremit Kalıpla", ItemCarryMode.TwoHandStack, ItemDropRule.PlaceStationOrMold,
                ItemSemanticFlags.IsMoldStation, CarryKindMoldCrate, MaterialIdCatalog.OakWood, 3.10f, 0.268f, 0.090f, 0.398f);

            RegWorldObj(WorldPhysicalObjectId.EmptyWoodenPallet, "Boş Ahşap Şantiye Paleti (64 Kapasite)", "Empty Wooden Pallet", "Palet", "Ahşap Şantiye Paleti",
                "[X/Q] Zemine 64 Kapasiteli İstif Paleti Olarak Bırak", ItemCarryMode.TwoHandStack, ItemDropRule.PlaceStationOrMold,
                ItemSemanticFlags.IsContainer, CarryKindEmptyPallet, MaterialIdCatalog.OakWood, 18.00f, 1.200f, 0.145f, 1.000f);

            RegWorldObj(WorldPhysicalObjectId.HackBoard, "Ahşap Tuğla Taşıma Tahtası (HackBoard)", "Brick Hack Board", "TşmTht", "Tuğla Taşıma Tahtası",
                "Çiğ Tuğlaları Kalıptan Kurutma Rafına Ezmeden Taşıyan Ahşap Tabla", ItemCarryMode.TwoHandStack, ItemDropRule.WorldPhysicalItem,
                ItemSemanticFlags.IsContainer, CarryKindHackBoard, MaterialIdCatalog.OakWood, 2.20f, 0.850f, 0.035f, 0.240f);

            RegWorldObj(WorldPhysicalObjectId.CompositeDoorAssembly, "Montajlı Bileşik Kapı Kanadı", "Assembled Composite Door", "BlsKpi", "Bileşik Kapı Kanadı",
                "Marangoz Montaj Tezgâhında Üretilmiş Tam Boy Menteşeli Kapı Kanadı", ItemCarryMode.TwoHandStack, ItemDropRule.WorldPhysicalItem,
                ItemSemanticFlags.None, CarryKindCompositeDoor, MaterialIdCatalog.OakWood, 26.00f, 0.950f, 2.050f, 0.080f);
        }

        private static (InventoryItemKind Kind, byte SubId)[][] BuildCreativeCatalogTabs()
        {
            var lists = new List<(InventoryItemKind Kind, byte SubId)>[8];
            for (int i = 0; i < lists.Length; i++)
            {
                lists[i] = new List<(InventoryItemKind, byte)>(64);
            }

            // Tab 1: Bloklar (Dogal ham arazi bloklari)
            byte[] naturalBlocks =
            {
                MaterialIdCatalog.Stone, MaterialIdCatalog.Dirt, MaterialIdCatalog.Grass, MaterialIdCatalog.Sand,
                MaterialIdCatalog.Limestone, MaterialIdCatalog.Basalt, MaterialIdCatalog.NaturalObsidian,
                MaterialIdCatalog.Cobblestone, MaterialIdCatalog.StoneBrick, MaterialIdCatalog.Marble,
                MaterialIdCatalog.OakWood, MaterialIdCatalog.Ironwood, MaterialIdCatalog.WoodPlank,
                MaterialIdCatalog.GlowingMoss, MaterialIdCatalog.LooseRubble, MaterialIdCatalog.QuartzGem,
                MaterialIdCatalog.CopperOre, MaterialIdCatalog.IronOre, MaterialIdCatalog.GoldOre,
                MaterialIdCatalog.MithrilOre, MaterialIdCatalog.AstralOre, MaterialIdCatalog.StarCore,
                MaterialIdCatalog.MagmaBlock, MaterialIdCatalog.TitaniumOre, MaterialIdCatalog.OrichalcumOre,
                MaterialIdCatalog.ObsidianBrick, MaterialIdCatalog.ReinforcedSteelBlock
            };
            foreach (byte m in naturalBlocks) lists[(int)CreativeCatalogTab.Blocks].Add((InventoryItemKind.VoxelBlock, m));

            // Tab 2..7: Tum 1..173 kanonik esyalar + alt-varyasyonlar (0 eksik garantisi!)
            for (int id = MinItemKindId; id <= MaxItemKindId; id++)
            {
                if (id == (int)InventoryItemKind.VoxelBlock) continue;
                ref readonly MasterItemDefinition def = ref s_Items[id];
                var dst = lists[(int)def.CreativeTab];
                InventoryItemKind k = def.Kind;

                if (k == InventoryItemKind.ToolAxe || k == InventoryItemKind.ToolPickaxe ||
                    k == InventoryItemKind.WeaponSword || k == InventoryItemKind.ToolStoneHammer)
                {
                    dst.Add((k, 1));
                    dst.Add((k, 0));
                }
                else if (k == InventoryItemKind.ToolFluidFlask || k == InventoryItemKind.ToolFluidCauldron)
                {
                    dst.Add((k, 0)); dst.Add((k, 1)); dst.Add((k, 2));
                }
                else if (k == InventoryItemKind.ToolFluidBucket)
                {
                    dst.Add((k, 0)); dst.Add((k, 1)); dst.Add((k, 2)); dst.Add((k, 3));
                }
                else if (k == InventoryItemKind.MetalIngot)
                {
                    dst.Add((k, 1)); dst.Add((k, 2)); dst.Add((k, 3));
                }
                else if (k == InventoryItemKind.ArmorHelmet)
                {
                    dst.Add((k, 1)); dst.Add((k, 2)); dst.Add((k, 3)); dst.Add((k, 4));
                }
                else if (k == InventoryItemKind.ArmorChestplate)
                {
                    dst.Add((k, 1)); dst.Add((k, 2)); dst.Add((k, 3)); dst.Add((k, 4)); dst.Add((k, 6));
                }
                else if (k == InventoryItemKind.ArmorVambrace || k == InventoryItemKind.ArmorGreaves)
                {
                    dst.Add((k, 1)); dst.Add((k, 4));
                }
                else if (k == InventoryItemKind.WovenClothTunic) dst.Add((k, MaterialIdCatalog.TacticalCloth));
                else if (k == InventoryItemKind.OiledLeatherWindbreaker) dst.Add((k, MaterialIdCatalog.LeatherPadding));
                else if (k == InventoryItemKind.HeavyFurWinterParka || k == InventoryItemKind.FurLinedWinterBoots)
                    dst.Add((k, MaterialIdCatalog.CreatureFurAsh));
                else if (k == InventoryItemKind.ScrollMartialStance)
                {
                    dst.Add((k, 0)); dst.Add((k, 1)); dst.Add((k, 2)); dst.Add((k, 3));
                }
                else if (k == InventoryItemKind.RoughStoneChunk) dst.Add((k, MaterialIdCatalog.Stone));
                else if (k == InventoryItemKind.LimestoneChunk) dst.Add((k, MaterialIdCatalog.Limestone));
                else if (k == InventoryItemKind.SplitFirewood)
                {
                    dst.Add((k, MaterialIdCatalog.OakWood)); dst.Add((k, MaterialIdCatalog.Ironwood));
                }
                else if (k == InventoryItemKind.OreChunk)
                {
                    dst.Add((k, MaterialIdCatalog.QuartzGem)); dst.Add((k, MaterialIdCatalog.CopperOre)); dst.Add((k, MaterialIdCatalog.IronOre));
                }
                else if (k == InventoryItemKind.ResonanceCrystal)
                {
                    dst.Add((k, 2)); dst.Add((k, 3)); dst.Add((k, 4)); dst.Add((k, 5));
                }
                else if (k == InventoryItemKind.RoastedOreChunk) dst.Add((k, MaterialIdCatalog.IronOre));
                else if (k == InventoryItemKind.CrushedOrePowder)
                {
                    dst.Add((k, MaterialIdCatalog.IronOre)); dst.Add((k, MaterialIdCatalog.CopperOre));
                }
                else if (k == InventoryItemKind.CrushedFluxPowder || k == InventoryItemKind.MilledFlour)
                    dst.Add((k, MaterialIdCatalog.Marble));
                else if (k == InventoryItemKind.WindmillSailPanel) dst.Add((k, MaterialIdCatalog.TacticalCloth));
                else if (k == InventoryItemKind.WildGrainBundle) dst.Add((k, MaterialIdCatalog.ThatchTile));
                else if (k == InventoryItemKind.ToolTrowel || k == InventoryItemKind.ToolAdze ||
                         k == InventoryItemKind.ToolShovel || k == InventoryItemKind.MortarBucket ||
                         k == InventoryItemKind.PortlandCementBag)
                {
                    dst.Add((k, 0)); dst.Add((k, 1));
                }
                else if (k == InventoryItemKind.DoorKit)
                {
                    dst.Add((k, 0)); dst.Add((k, 1)); dst.Add((k, 2)); dst.Add((k, 3));
                }
                else if (k == InventoryItemKind.WindowKit || k == InventoryItemKind.StairKit)
                {
                    dst.Add((k, 0)); dst.Add((k, 1)); dst.Add((k, 2));
                }
                else if (k == InventoryItemKind.InteriorFurnitureKit)
                {
                    for (byte s = 0; s <= 16; s++) dst.Add((k, s));
                }
                else
                {
                    dst.Add((k, 0));
                }
            }

            // Islenmis mimari bloklar & 8 renkli boyali sivalar (Tab 7: ArchitectureAndMachinery)
            byte[] archBlocks =
            {
                MaterialIdCatalog.WoodPlank, MaterialIdCatalog.ThatchTile, MaterialIdCatalog.IronGrating,
                MaterialIdCatalog.CutAshlarStone, MaterialIdCatalog.DressedMarbleBlock, MaterialIdCatalog.FiredClayBrick,
                MaterialIdCatalog.RoofClayTile, MaterialIdCatalog.AdobeBrickBlock, MaterialIdCatalog.WattleDaubPanelBlock,
                MaterialIdCatalog.LimeMortarStoneWall, MaterialIdCatalog.ChinkedLogBlock, MaterialIdCatalog.IronTieBeamBlock,
                MaterialIdCatalog.LeadedGlassPane, MaterialIdCatalog.TimberShingleRoof, MaterialIdCatalog.EnglishBondBrickMasonry,
                MaterialIdCatalog.CobMudBrick, MaterialIdCatalog.RammedEarthCompacted, MaterialIdCatalog.DriedRammedEarth,
                MaterialIdCatalog.PlywoodOsbPanel, MaterialIdCatalog.TreatedTimberBeam, MaterialIdCatalog.GroovedLogTimber,
                MaterialIdCatalog.LimeWashPlaster, MaterialIdCatalog.SteelRebarMesh, MaterialIdCatalog.WetPortlandConcrete,
                MaterialIdCatalog.CuredReinforcedConcrete, MaterialIdCatalog.StructuralSteelHBeam, MaterialIdCatalog.CorrugatedSteelDeck,
                MaterialIdCatalog.StrawChinkingBundle, MaterialIdCatalog.CrushedLimeAggregate, MaterialIdCatalog.FormworkTimberBoard,
                MaterialIdCatalog.PlasterPaintWhite, MaterialIdCatalog.PlasterPaintTerracotta, MaterialIdCatalog.PlasterPaintOchre,
                MaterialIdCatalog.PlasterPaintSage, MaterialIdCatalog.PlasterPaintIndigo, MaterialIdCatalog.PlasterPaintCharcoal,
                MaterialIdCatalog.PlasterPaintCream, MaterialIdCatalog.PlasterPaintBurgundy
            };
            foreach (byte m in archBlocks) lists[(int)CreativeCatalogTab.ArchitectureAndMachinery].Add((InventoryItemKind.VoxelBlock, m));

            var res = new (InventoryItemKind, byte)[lists.Length][];
            for (int i = 0; i < lists.Length; i++) res[i] = lists[i].ToArray();
            return res;
        }
    }
}
