#nullable enable
using System;
using Stratocraft.Contracts.Items;
using Stratocraft.Core.Constants;

namespace Stratocraft.Items
{
    public static partial class MasterItemRegistry
    {
        private static uint PackRgba(byte r, byte g, byte b, byte a = 255) =>
            ((uint)r << 24) | ((uint)g << 16) | ((uint)b << 8) | a;

        private static void Reg(
            InventoryItemKind kind,
            string tr,
            string en,
            string badge,
            string banner,
            string bannerHint,
            string usageTr,
            string tags,
            ItemCatalogCategory cat,
            CreativeCatalogTab tab,
            ItemCarryMode carryMode,
            ItemDropRule dropRule,
            ItemSemanticFlags flags,
            byte carryTier,
            byte carryKind,
            byte physArch,
            byte fallbackArch,
            byte holster,
            byte holdMat,
            ItemIconArchetype icon,
            ItemVisualPolicy visPolicy,
            float kg,
            ushort pocket,
            ushort hands,
            ushort hod,
            ushort wb,
            ushort cart,
            ushort pallet,
            string glbSub = "",
            string glbFile = "",
            byte tplMat = 0,
            byte primMat = 0,
            float handMaxM = 0.22f,
            float worldScale = 1.48f,
            float gx = 0.31f, float gy = -0.21f, float gz = 0.54f,
            float rx = 14f, float ry = 28f, float rz = -6f,
            string craftToken = "",
            sbyte armorSlot = -1,
            byte weaponArch = 0,
            uint iconCol1 = 0,
            uint iconCol2 = 0)
        {
            ItemCarryPolicy policy = carryMode switch
            {
                ItemCarryMode.RemovedLegacyKit => ItemCarryPolicy.RemovedLegacyKit,
                ItemCarryMode.Pocket => pocket == 1 && (cat == ItemCatalogCategory.ToolsAndWeapons)
                    ? ItemCarryPolicy.ToolBelt
                    : ItemCarryPolicy.PocketStackable,
                ItemCarryMode.Shoulder or ItemCarryMode.CartOnly => ItemCarryPolicy.ShoulderOrTwoHanded,
                _ => ItemCarryPolicy.PhysicalHandsOnly
            };

            s_Items[(int)kind] = new MasterItemDefinition(
                rawId: (ushort)kind,
                kind: kind,
                physicalObjectId: WorldPhysicalObjectId.None,
                canonicalKey: kind.ToString(),
                displayNameTr: tr,
                displayNameEn: en,
                shortBadgeLabel: badge,
                bannerTitle: banner,
                shortBannerHint: bannerHint,
                usageHintTr: usageTr,
                searchTags: tags,
                category: cat,
                creativeTab: tab,
                carryMode: carryMode,
                carryPolicy: policy,
                dropRule: dropRule,
                flags: flags | ItemSemanticFlags.IsCreativeVisible,
                carryTierCode: carryTier,
                defaultCarryKindCode: carryKind,
                physicalArchetypeId: physArch,
                fallbackArchetypeId: fallbackArch,
                holdMaterialId: holdMat,
                holsterSlot: holster,
                templatePrimaryMaterialId: tplMat,
                primaryMaterialId: primMat,
                iconArchetype: icon,
                iconColorRgba: iconCol1,
                iconSecondaryRgba: iconCol2,
                visualPolicy: visPolicy,
                armorSlotIndex: armorSlot,
                weaponArchetypeCode: weaponArch,
                pocketMaxStack: pocket,
                handsMaxCount: hands,
                brickHodMax: hod,
                wheelbarrowMax: wb,
                cartMax: cart,
                palletMax: pallet,
                unitMassKg: kg,
                handMaxMeters: handMaxM,
                worldScaleMultiplier: worldScale,
                handGripPosX: gx,
                handGripPosY: gy,
                handGripPosZ: gz,
                handGripRotX: rx,
                handGripRotY: ry,
                handGripRotZ: rz,
                physicalWidthM: 0f,
                physicalHeightM: 0f,
                physicalDepthM: 0f,
                glbSubfolder: glbSub,
                glbFileName: glbFile,
                craftToken: craftToken);
        }

        private static void PopulateItems0To92()
        {
            s_Items[0] = new MasterItemDefinition(
                0, InventoryItemKind.Empty, WorldPhysicalObjectId.None, "Empty",
                "Boş Yuva", "Empty Hand", "Boş", "Boş El", "[E] Etkileşim",
                "[0] BOŞ EL", "bos empty hand",
                ItemCatalogCategory.ToolsAndWeapons, CreativeCatalogTab.None,
                ItemCarryMode.Pocket, ItemCarryPolicy.None, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                0, CarryKindNone, ArchNone, ArchNone, HolsterSlotEmpty, 0, 0, MaterialIdCatalog.OakWood,
                ItemIconArchetype.EmptyHand, 0, 0, ItemVisualPolicy.SharedProcedural, -1, 0,
                0, 0, 0, 0, 0, 0, 0f, 0f, 1f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, string.Empty, string.Empty, string.Empty);

            const ItemVisualPolicy Glb = ItemVisualPolicy.GlbPreferred;
            const ItemVisualPolicy Ded = ItemVisualPolicy.DedicatedProcedural;
            const ItemVisualPolicy Shr = ItemVisualPolicy.SharedProcedural;

            // --- 1..25: Silahlar, Ana Aletler, Voksel Blok, Zirhlar, Iksirler, Yiyecekler, Kaplar ---
            Reg(InventoryItemKind.WeaponSword, "Çelik Uzun Kılıç (Longsword — 1.85 kg)", "Longsword", "UzunKılıç", "Çelik Uzun Kılıç", "[LMB] Kesik [RMB] Blok [G] Stil",
                "[Sol Tık+Fare] Dengeli Kesik | [Sağ Tık+Fare] Çapraz Blok & Riposte | [X] Yarı-Kılıç | [G] Stil", "kilic sword longsword bicak",
                ItemCatalogCategory.ToolsAndWeapons, CreativeCatalogTab.ToolsAndWeapons, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                0, CarryKindNone, ArchNone, 36, HolsterSlotSword, MaterialIdCatalog.Steel, ItemIconArchetype.WeaponSword, Glb,
                1.40f, 1, 1, 0, 8, 0, 0, "Weapons", "weapon_longsword.glb", 0, 0, 0.90f, 3.20f, 0.30f, -0.22f, 0.54f, 14f, 24f, -6f, "", -1, 1);

            Reg(InventoryItemKind.ToolPickaxe, "Demir Kazma (T2 - 2.40 kg)", "Pickaxe", "Kazma", "Demir Kazma", "[LMB] Kaya & Cevher Kaz",
                "[Sol Tik+Fare] Kaya ve Cevher Damari Kirma (T2+)", "kazma pickaxe maden kaya",
                ItemCatalogCategory.ToolsAndWeapons, CreativeCatalogTab.ToolsAndWeapons, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                0, CarryKindNone, ArchNone, 35, HolsterSlotPickaxe, MaterialIdCatalog.Steel, ItemIconArchetype.Pickaxe, Glb,
                2.20f, 1, 1, 0, 10, 0, 16, "Weapons_Modular", "tool_pickaxe_iron.glb", 0, 0, 0.72f, 3.20f, 0.30f, -0.22f, 0.54f, 14f, 24f, -6f);

            Reg(InventoryItemKind.ToolAxe, "Demir Balta (T2 - 2.10 kg)", "Axe", "Balta", "Demir Balta", "[LMB] Kes/Oy | [V] Kip | [R] 45° Yön | [J] Tek/Çift | [K] Kapat",
                "[Sol Tik+Fare] Agac Govdesi Devirme & Ahsap Kirma", "balta axe agac odun kes",
                ItemCatalogCategory.ToolsAndWeapons, CreativeCatalogTab.ToolsAndWeapons, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                0, CarryKindNone, ArchNone, 34, HolsterSlotAxe, MaterialIdCatalog.Steel, ItemIconArchetype.Axe, Glb,
                1.90f, 1, 1, 0, 10, 0, 16, "Items", "item_tool_axe_iron.glb", 0, 0, 0.68f, 3.20f, 0.30f, -0.22f, 0.54f, 14f, 24f, -6f);

            Reg(InventoryItemKind.ToolMicroChisel, "Mimari Mikro-Keski (4x4x4 Yontma)", "Micro Chisel", "Keski", "Mikro-Keski", "[LMB] Yont [RMB] Ekle",
                "[Sol Tik] 4x4x4 Mikro-Voksel Yont | [Sag Tik] Mikro-Voksel Ekle", "mikro keski chisel yontma",
                ItemCatalogCategory.ToolsAndWeapons, CreativeCatalogTab.ToolsAndWeapons, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                0, CarryKindNone, ArchNone, 69, HolsterSlotMicroChisel, MaterialIdCatalog.Steel, ItemIconArchetype.MicroChisel, Glb,
                0.40f, 1, 1, 0, 16, 0, 0, "Items", "item_tool_micro_chisel.glb", 0, 0, 0.26f, 2.80f, 0.30f, -0.22f, 0.54f, 14f, 24f, -6f);

            Reg(InventoryItemKind.ToolFluidFlask, "Boş Kristal Matara (380 Br)", "Fluid Flask", "BoşMtr", "Boş Matara", "[LMB] Su/Lav Al [RMB] Dök",
                "[Sol Tik] Gol/Nehirden Su veya Lav Doldur (380 Br)", "matara flask su lav sivi",
                ItemCatalogCategory.ToolsAndWeapons, CreativeCatalogTab.ToolsAndWeapons, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                0, CarryKindNone, ArchNone, ArchNone, HolsterSlotFluidContainer, MaterialIdCatalog.Marble, ItemIconArchetype.FluidFlask, Glb,
                0.30f, 4, 1, 0, 24, 0, 0, "Items", "item_fluid_flask.glb", MaterialIdCatalog.AstralOre, MaterialIdCatalog.Marble, 0.19f, 2.80f, 0.30f, -0.22f, 0.54f, 14f, 24f, -6f);

            Reg(InventoryItemKind.VoxelBlock, "Voksel Yapı Bloğu", "Voxel Block", "Blok", "Voksel Blok", "[RMB] Koy [R] Döndür [C] Kristal",
                "[Sag Tik] Dunyaya Blok Yerlestir | [V] Mimari Sekil Degistir | [R] 24-Yon Dondur", "blok voxel insa tas",
                ItemCatalogCategory.RawResources, CreativeCatalogTab.Blocks, ItemCarryMode.TwoHandStack, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                2, CarryKindBrickStack, ArchNone, 0, HolsterSlotBlock, MaterialIdCatalog.Stone, ItemIconArchetype.VoxelCube, ItemVisualPolicy.VoxelBlockCube,
                24.00f, 0, 1, 0, 6, 0, 16, "", "", 0, 0, 0.18f, 1.15f, 0.32f, -0.22f, 0.54f, 14f, 32f, -8f);

            Reg(InventoryItemKind.OreChunk, "Ham Cevher Parçası", "Ore Chunk", "Cevher", "Ham Cevher", "[RMB] Kavur / Koy",
                "[Sağ Tık] Kamp Ateşinde Kavur, Yel Değirmeninde Öğüt veya Yere Diz", "cevher ore maden bakir demir kuvars",
                ItemCatalogCategory.RawResources, CreativeCatalogTab.NatureAndMetallurgy, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.IsRawTerrainCrystalMatter,
                0, CarryKindNone, 8, 8, HolsterSlotHandheldItem, MaterialIdCatalog.CopperOre, ItemIconArchetype.OreChunk, Glb,
                2.50f, 8, 4, 8, 40, 0, 64, "Items", "item_ore_chunk.glb", MaterialIdCatalog.CopperOre, MaterialIdCatalog.CopperOre, 0.21f, 1.68f, 0.30f, -0.22f, 0.54f, 14f, 24f, -6f);

            Reg(InventoryItemKind.MetalIngot, "Metal Külçe", "Metal Ingot", "Demir", "Metal Külçe", "[RMB] Koy veya Örste İşle",
                "[Sağ Tık] Dünyaya Koy veya Örste İşle", "kulce ingot metal bakir demir mithril",
                ItemCatalogCategory.SteelAndForging, CreativeCatalogTab.ToolsAndWeapons, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                0, CarryKindNone, 31, 31, HolsterSlotBlock, MaterialIdCatalog.Steel, ItemIconArchetype.MetalIngot, Glb,
                2.90f, 8, 4, 8, 40, 0, 64, "Items", "item_metal_ingot.glb", MaterialIdCatalog.Steel, MaterialIdCatalog.Steel, 0.21f, 1.68f, 0.30f, -0.22f, 0.54f, 14f, 24f, -6f);

            Reg(InventoryItemKind.RoughStoneChunk, "Kaba Taş Parçası", "Rough Stone Chunk", "KabaTaş", "Kaba Taş", "[Tık/E] Çukur Sıkıştır | [R] Çakmakla Yont",
                "Yerdeyken eline Çakmaktaşı alıp [R] ile Yont, Yel Değirmeninde Öğüt veya [Sağ Tık] Yere Taş Diz", "kaba tas stone kaya",
                ItemCatalogCategory.RawResources, CreativeCatalogTab.NatureAndMetallurgy, ItemCarryMode.TwoHandStack, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.IsRawTerrainCrystalMatter | ItemSemanticFlags.IsBrickHodLoadable,
                1, CarryKindBrickStack, 5, 5, HolsterSlotHandheldItem, MaterialIdCatalog.Stone, ItemIconArchetype.RoughStone, Glb,
                6.50f, 0, 2, 6, 24, 0, 64, "Items", "item_rough_stone.glb", MaterialIdCatalog.Stone, MaterialIdCatalog.Stone, 0.21f, 1.82f, 0.30f, -0.22f, 0.54f, 14f, 24f, -6f, "RoughStoneChunk");

            Reg(InventoryItemKind.LooseDirtClod, "Avuç Toprak Topağı", "Loose Dirt Clod", "Toprak", "Toprak Topağı", "[RMB] Örtü / Harç Koy",
                "[Sağ Tık] Kömür Yığını Örtüsü veya Harç Olarak Yere Koy", "toprak dirt clod camur",
                ItemCatalogCategory.RawResources, CreativeCatalogTab.NatureAndMetallurgy, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.IsRawTerrainCrystalMatter,
                0, CarryKindNone, 9, 9, HolsterSlotHandheldItem, MaterialIdCatalog.Dirt, ItemIconArchetype.LooseDirt, Shr,
                1.50f, 12, 6, 12, 48, 0, 128, "", "", 0, MaterialIdCatalog.Dirt, 0.21f, 1.82f, craftToken: "LooseDirtClod");

            Reg(InventoryItemKind.SplitFirewood, "Meşe Yarma Odun", "Split Firewood", "Odun", "Yarma Odun", "[RMB] Ateş / Fırın Yakıtı",
                "[Sağ Tık] Kamp Ateşi / Kömür Yığını / Yel Değirmeni İçin Yere Diz", "odun firewood yakit mese",
                ItemCatalogCategory.TimberAndCarpentry, CreativeCatalogTab.NatureAndMetallurgy, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.IsFuel,
                0, CarryKindNone, 2, 2, HolsterSlotHandheldItem, MaterialIdCatalog.OakWood, ItemIconArchetype.Firewood, Glb,
                1.20f, 8, 6, 0, 36, 0, 64, "Items", "item_split_firewood.glb", MaterialIdCatalog.OakWood, MaterialIdCatalog.OakWood, 0.24f, 1.50f, 0.30f, -0.22f, 0.54f, 14f, 24f, -6f, "SplitFirewood");

            Reg(InventoryItemKind.Stick, "Doğal Kuru Dal", "Dry Stick", "Dal", "Kuru Dal", "[I] Çantada Sap Bağla | [RMB] Yere Diz",
                "[I] Çantada Sap / Yelken Kanadı Bağla veya [Sağ Tık] Yere Diz", "dal stick sopa cubuk",
                ItemCatalogCategory.TimberAndCarpentry, CreativeCatalogTab.NatureAndMetallurgy, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.IsFuel,
                0, CarryKindNone, 1, 1, HolsterSlotHandheldItem, MaterialIdCatalog.OakWood, ItemIconArchetype.Stick, Glb,
                0.35f, 24, 12, 0, 64, 0, 96, "Items", "item_natural_stick.glb", MaterialIdCatalog.OakWood, MaterialIdCatalog.OakWood, 0.34f, 1.50f, 0.30f, -0.22f, 0.56f, 58f, -14f, 10f, "Stick");

            Reg(InventoryItemKind.ArmorHelmet, "Dövme Demir Miğfer (1.2 kg | Termal Köprü!)", "Helmet", "Miğfer", "Savaş Miğferi", "[RMB] Kuşan / Çıkar",
                "[Sağ Tık] Başa Kuşan / Çıkar (Kafa Hasar Koruması)", "migfer helmet zirh kafa",
                ItemCatalogCategory.ToolsAndWeapons, CreativeCatalogTab.ArmorAndClothing, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                0, CarryKindNone, ArchNone, ArchNone, HolsterSlotArmor, MaterialIdCatalog.Steel, ItemIconArchetype.ArmorHelmet, Glb,
                2.50f, 1, 1, 0, 8, 0, 0, "Armors_15Piece", "armor_slot_head_layer3_plate.glb", 0, 0, 0.22f, 2.80f, 0.30f, -0.22f, 0.54f, 14f, 24f, -6f, "", 0);

            Reg(InventoryItemKind.ArmorChestplate, "Dövme Demir Göğüslük (4.5 kg | Termal Köprü!)", "Chestplate", "Zırh", "Zırh Göğüslüğü", "[RMB] Kuşan / Çıkar",
                "[Sağ Tık] Göğse Kuşan / Çıkar (Gövde Darbe & Termal Koruması)", "zirh chestplate gogusluk",
                ItemCatalogCategory.ToolsAndWeapons, CreativeCatalogTab.ArmorAndClothing, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                0, CarryKindNone, ArchNone, ArchNone, HolsterSlotArmor, MaterialIdCatalog.Steel, ItemIconArchetype.ArmorChestplate, Glb,
                11.00f, 1, 1, 0, 4, 0, 0, "Armors_15Piece", "armor_slot_torso_layer3_cuirass.glb", 0, 0, 0.24f, 2.80f, 0.30f, -0.22f, 0.54f, 14f, 24f, -6f, "", 1);

            Reg(InventoryItemKind.ArmorVambrace, "Demir Plaka Ön Kolçak (1.0 kg)", "Vambrace", "Kolçak", "Zırh Kolçağı", "[RMB] Kuşan / Çıkar",
                "[Sağ Tık] Kollara Kuşan / Çıkar (Kol Koruması)", "kolcak vambrace zirh kol",
                ItemCatalogCategory.ToolsAndWeapons, CreativeCatalogTab.ArmorAndClothing, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                0, CarryKindNone, ArchNone, ArchNone, HolsterSlotArmor, MaterialIdCatalog.Steel, ItemIconArchetype.ArmorVambrace, Glb,
                2.20f, 1, 1, 0, 10, 0, 0, "Armors_15Piece", "armor_slot_arms_layer2_vambrace_mail.glb", 0, 0, 0.22f, 2.80f, 0.30f, -0.22f, 0.54f, 14f, 24f, -6f, "", 2);

            Reg(InventoryItemKind.ArmorGreaves, "Demir Plaka Dizlik ve Çizme (2.2 kg)", "Greaves", "Dizlik", "Zırh Dizliği", "[RMB] Kuşan / Çıkar",
                "[Sağ Tık] Bacaklara Kuşan / Çıkar (Bacak ve Ayak Koruması)", "dizlik greaves cizme zirh",
                ItemCatalogCategory.ToolsAndWeapons, CreativeCatalogTab.ArmorAndClothing, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                0, CarryKindNone, ArchNone, ArchNone, HolsterSlotArmor, MaterialIdCatalog.Steel, ItemIconArchetype.ArmorGreaves, Glb,
                4.50f, 1, 1, 0, 6, 0, 0, "Armors_15Piece", "armor_slot_legs_layer3_greaves_plate.glb", 0, 0, 0.22f, 2.80f, 0.30f, -0.22f, 0.54f, 14f, 24f, -6f, "", 3);

            Reg(InventoryItemKind.PotionHealth, "Şifalı Can İksiri (+%45 Can)", "Health Potion", "Canİks", "Şifalı Can İksiri", "[LMB] Kullan",
                "[Sol Tık] İç (+45 HP Can Yeniler)", "can iksir health potion sifa",
                ItemCatalogCategory.FoodAndSurvival, CreativeCatalogTab.PotionsAndScrolls, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                0, CarryKindNone, ArchNone, ArchNone, HolsterSlotConsumableOrScroll, MaterialIdCatalog.RubyGem, ItemIconArchetype.PotionBottle, Glb,
                0.25f, 8, 1, 0, 32, 0, 0, "Items", "item_potion_bottle.glb", MaterialIdCatalog.RubyGem, MaterialIdCatalog.RubyGem, 0.17f, 2.80f, 0.30f, -0.22f, 0.54f, 14f, 24f, -6f,
                iconCol1: PackRgba(224, 46, 46));

            Reg(InventoryItemKind.PotionStamina, "Dayanıklılık / Enerji İksiri (+%70 Enerji)", "Stamina Potion", "Enrİks", "Dayanıklılık İksiri", "[LMB] Kullan",
                "[Sol Tık] İç (+70 EP Enerji Yeniler)", "enerji stamina iksir potion",
                ItemCatalogCategory.FoodAndSurvival, CreativeCatalogTab.PotionsAndScrolls, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                0, CarryKindNone, ArchNone, ArchNone, HolsterSlotConsumableOrScroll, MaterialIdCatalog.GlowingMoss, ItemIconArchetype.PotionBottle, Glb,
                0.25f, 8, 1, 0, 32, 0, 0, "Items", "item_potion_bottle.glb", MaterialIdCatalog.RubyGem, MaterialIdCatalog.GlowingMoss, 0.17f, 2.80f, 0.30f, -0.22f, 0.54f, 14f, 24f, -6f,
                iconCol1: PackRgba(56, 209, 82));

            Reg(InventoryItemKind.MedicalBandage, "Tıbbi Bandaj (Kanamayı Durdurur & +%20 Can)", "Medical Bandage", "Bandaj", "Tıbbi Bandaj", "[LMB] Kullan",
                "[Sol Tık] Sar (Kanamayı Durdurur, +20 HP)", "bandaj sargi medical bandage kanama",
                ItemCatalogCategory.FoodAndSurvival, CreativeCatalogTab.PotionsAndScrolls, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                0, CarryKindNone, ArchNone, ArchNone, HolsterSlotConsumableOrScroll, MaterialIdCatalog.TacticalCloth, ItemIconArchetype.Bandage, Glb,
                0.10f, 12, 4, 0, 64, 0, 0, "Items", "item_medical_bandage.glb", 0, 0, 0.14f, 2.80f, 0.30f, -0.22f, 0.54f, 14f, 24f, -6f);

            Reg(InventoryItemKind.FoodCookedMeat, "Közde Pişmiş Et (+35 Can & +50 Enerji)", "Cooked Meat", "PişmişEt", "Pişmiş Et", "[LMB] Tüket",
                "[Sol Tık] Ye (+35 HP, +50 EP, Tokluk Sağlar)", "pismis et yemek cooked meat",
                ItemCatalogCategory.FoodAndSurvival, CreativeCatalogTab.NatureAndMetallurgy, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                0, CarryKindNone, 17, 17, HolsterSlotConsumableOrScroll, MaterialIdCatalog.LeatherPadding, ItemIconArchetype.CookedMeat, Glb,
                0.55f, 16, 2, 0, 48, 0, 0, "Items", "item_meat_cut.glb", MaterialIdCatalog.RubyGem, MaterialIdCatalog.LeatherPadding, 0.20f, 1.68f, 0.30f, -0.22f, 0.54f, 14f, 24f, -6f);

            Reg(InventoryItemKind.FoodWildBerries, "Yaban Orman Böğürtleni (+10 Can & +20 Enerji)", "Wild Berries", "Böğürt", "Yaban Böğürtleni", "[LMB] Tüket",
                "[Sol Tık] Ye (+10 HP, +20 EP) veya Yel Değirmeninde Öğüt", "bogurtlen meyve berries gida",
                ItemCatalogCategory.FoodAndSurvival, CreativeCatalogTab.NatureAndMetallurgy, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                0, CarryKindNone, 19, 19, HolsterSlotConsumableOrScroll, MaterialIdCatalog.RedDiamondGem, ItemIconArchetype.WildBerries, Glb,
                0.18f, 24, 6, 0, 64, 0, 0, "Items", "item_wild_berries.glb", MaterialIdCatalog.RedDiamondGem, MaterialIdCatalog.RedDiamondGem, 0.18f, 1.82f, 0.30f, -0.22f, 0.54f, 14f, 24f, -6f);

            Reg(InventoryItemKind.FoodCleanWater, "Arıtılmış Temiz Su (+40 Enerji & Ferahlama)", "Clean Water", "Su", "Temiz İçme Suyu", "[LMB] Tüket",
                "[Sol Tık] İç (Susuzluğu Giderir, +40 EP)", "temiz su clean water icme",
                ItemCatalogCategory.FoodAndSurvival, CreativeCatalogTab.NatureAndMetallurgy, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                0, CarryKindNone, ArchNone, ArchNone, HolsterSlotConsumableOrScroll, MaterialIdCatalog.AstralOre, ItemIconArchetype.CleanWater, Glb,
                0.80f, 8, 1, 0, 24, 0, 0, "Items", "item_fluid_flask.glb", MaterialIdCatalog.AstralOre, MaterialIdCatalog.AstralOre, 0.19f, 2.80f, 0.30f, -0.22f, 0.54f, 14f, 24f, -6f);

            Reg(InventoryItemKind.PlaceableCampfire, "Eski Kamp Ateşi Kiti", "Campfire Kit", "Ateş", "Kamp Ateşi Kiti", "[T] Zemine Kur",
                "[Eski Prototip — Kamp Ateşi Artık Yere Dal + Yaprak Dizilip [T] ile Kurulur]", "kamp atesi campfire mesale",
                ItemCatalogCategory.StationsAndMachinery, CreativeCatalogTab.NatureAndMetallurgy, ItemCarryMode.TwoHandStack, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                1, CarryKindFurnitureObj, ArchNone, ArchNone, HolsterSlotCampfire, MaterialIdCatalog.OakWood, ItemIconArchetype.Campfire, Glb,
                15.00f, 0, 1, 0, 4, 0, 0, "Items", "item_torch_campfire.glb", 0, 0, 0.34f, 2.80f, 0.30f, -0.22f, 0.54f, 14f, 24f, -6f);

            Reg(InventoryItemKind.ToolFluidBucket, "Boş Ahşap/Sıvı Kovası (1275 Br)", "Fluid Bucket", "BoşKova", "Boş Kova", "[LMB] Su/Lav Al [RMB] Dök",
                "[Sol Tik] Gol/Nehirden Bol Su veya Lav Doldur (1275 Br = 5 Blok)", "kova bucket su lav sivi",
                ItemCatalogCategory.ContainersAndLogistics, CreativeCatalogTab.ToolsAndWeapons, ItemCarryMode.Pocket, ItemDropRule.UprightBucket, ItemSemanticFlags.None,
                0, CarryKindNone, ArchNone, ArchNone, HolsterSlotFluidContainer, MaterialIdCatalog.OakWood, ItemIconArchetype.FluidBucket, Glb,
                2.00f, 2, 2, 2, 8, 0, 16, "Items", "item_fluid_bucket.glb", MaterialIdCatalog.AstralOre, MaterialIdCatalog.OakWood, 0.23f, 2.80f, 0.30f, -0.22f, 0.54f, 14f, 24f, -6f);

            Reg(InventoryItemKind.ToolFluidCauldron, "Boş Taşınabilir Kazan (3825 Br)", "Fluid Cauldron", "BoşKzn", "Boş Kazan", "[LMB] Havzadan Al [RMB] Dök",
                "[Sol Tik] Havzadan Dev Kazan Doldur (3825 Br = 15 Blok)", "kazan cauldron su lav",
                ItemCatalogCategory.ContainersAndLogistics, CreativeCatalogTab.ToolsAndWeapons, ItemCarryMode.TwoHandStack, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.IsContainer,
                1, CarryKindFurnitureObj, ArchNone, ArchNone, HolsterSlotFluidContainer, MaterialIdCatalog.Steel, ItemIconArchetype.FluidCauldron, Glb,
                8.00f, 0, 1, 0, 4, 0, 8, "Items", "item_fluid_cauldron.glb", 0, 0, 0.25f, 2.80f, 0.30f, -0.22f, 0.54f, 14f, 24f, -6f);

            // --- 26..62: Ilkel Uretim, Metalurji, Kis Giysileri, Kilic Arketipleri & Parsomen ---
            Reg(InventoryItemKind.FlintStone, "Çakmaktaşı Yumrusu", "Flint Stone", "ÇakmakT", "Çakmaktaşı", "[R] Taş Yont / Ateş Yak",
                "Yerdeki Kaba Taşa Bakıp [R] ile Taş Yont | Sönük Ateşe Çakarak Kıvılcımla Yak", "cakmaktasi flint ates yontma",
                ItemCatalogCategory.RawResources, CreativeCatalogTab.NatureAndMetallurgy, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.IsFireStarter,
                0, CarryKindNone, 6, 6, HolsterSlotHandheldItem, MaterialIdCatalog.Basalt, ItemIconArchetype.FlintStone, Glb,
                0.45f, 24, 6, 0, 64, 0, 64, "Items", "item_flint_stone.glb", MaterialIdCatalog.Basalt, MaterialIdCatalog.Basalt, 0.18f, 1.82f, 0.30f, -0.22f, 0.54f, 14f, 24f, -6f, "FlintStone");

            Reg(InventoryItemKind.PlantFiber, "Sert Bitki Lifi Demeti", "Plant Fiber", "Lif", "Bitki Lifi", "[I] Çantada Sap / Kumaş Bağla",
                "[I] Çanta Ortasında Taş Başlık, Yelken Kanadı ve Kış Giysisi Bağlar", "lif bitki ip fiber",
                ItemCatalogCategory.RawResources, CreativeCatalogTab.NatureAndMetallurgy, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                0, CarryKindNone, 4, 4, HolsterSlotHandheldItem, MaterialIdCatalog.ThatchTile, ItemIconArchetype.PlantFiber, Ded,
                0.15f, 32, 16, 0, 64, 0, 64, "", "", 0, 0, 0.20f, 1.82f, craftToken: "PlantFiber");

            Reg(InventoryItemKind.KnappedAxeHead, "Yontulmuş Taş Balta Başı", "Knapped Axe Head", "BaltaBaş", "Taş Balta Başı", "[I] Dal + Lif ile Bağla",
                "[I] Çanta Ortasında: Balta Başı + Kuru Dal + Bitki Lifi -> Taş Balta", "tas balta basi knapped axe head",
                ItemCatalogCategory.ToolsAndWeapons, CreativeCatalogTab.NatureAndMetallurgy, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                0, CarryKindNone, 12, 12, HolsterSlotHandheldItem, MaterialIdCatalog.Basalt, ItemIconArchetype.KnappedAxeHead, Ded,
                0.95f, 8, 2, 0, 32, 0, 32, "", "", 0, 0, 0.20f, 1.68f, craftToken: "KnappedAxeHead");

            Reg(InventoryItemKind.KnappedPickaxeHead, "Yontulmuş Taş Kazma Başı", "Knapped Pickaxe Head", "KazmaBaş", "Taş Kazma Başı", "[I] Dal + Lif ile Bağla",
                "[I] Çanta Ortasında: Kazma Başı + Kuru Dal + Bitki Lifi -> Taş Kazma", "tas kazma basi knapped pickaxe head",
                ItemCatalogCategory.ToolsAndWeapons, CreativeCatalogTab.NatureAndMetallurgy, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                0, CarryKindNone, 13, 13, HolsterSlotHandheldItem, MaterialIdCatalog.Basalt, ItemIconArchetype.KnappedPickaxeHead, Ded,
                1.05f, 8, 2, 0, 32, 0, 32, "", "", 0, 0, 0.20f, 1.68f, craftToken: "KnappedPickaxeHead");

            Reg(InventoryItemKind.KnappedKnifeBlade, "Yontulmuş Taş Bıçak Ağzı", "Knapped Knife Blade", "BıçakUcu", "Taş Bıçak Ağzı", "[I] Dal + Lif ile Bağla",
                "[I] Çanta Ortasında: Bıçak Ağzı + Kuru Dal + Bitki Lifi -> Taş Bıçak", "tas bicak agzi knapped knife",
                ItemCatalogCategory.ToolsAndWeapons, CreativeCatalogTab.NatureAndMetallurgy, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                0, CarryKindNone, 14, 14, HolsterSlotHandheldItem, MaterialIdCatalog.Basalt, ItemIconArchetype.KnappedKnifeBlade, Ded,
                0.35f, 16, 4, 0, 48, 0, 48, "", "", 0, 0, 0.20f, 1.68f, craftToken: "KnappedKnifeBlade");

            Reg(InventoryItemKind.PlaceableStoneKiln, "Eski Taş Fırın Kiti", "Legacy Stone Kiln Kit", "TaşFırın", "Eski Taş Fırın Kiti", "[B] Şantiyede Yerinde Kurulur",
                "[Eski Prototip — İzabe Fırını Artık Yere Taş + Kil Dizilip [T] ile Kurulur]", "tas firin kiln legacy",
                ItemCatalogCategory.StationsAndMachinery, CreativeCatalogTab.NatureAndMetallurgy, ItemCarryMode.RemovedLegacyKit, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                2, CarryKindNone, ArchNone, ArchNone, HolsterSlotRemovedKit, MaterialIdCatalog.Stone, ItemIconArchetype.StoneKiln, ItemVisualPolicy.RemovedKit,
                0.00f, 0, 0, 0, 0, 0, 0, "", "", 0, 0, 0.18f, 1.0f, 0.32f, -0.22f, 0.54f, 14f, 32f, -8f);

            Reg(InventoryItemKind.LeafPile, "Kuru/Yeşil Yaprak Öbeği", "Leaf Pile", "Yaprak", "Yaprak Öbeği", "[RMB] Tutuşturucu Koy",
                "[Sağ Tık] Kamp Ateşi Tutuşturucusu Olarak Zemine Koy", "yaprak leaf tutusturucu",
                ItemCatalogCategory.RawResources, CreativeCatalogTab.NatureAndMetallurgy, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.IsFuel,
                0, CarryKindNone, 3, 3, HolsterSlotHandheldItem, MaterialIdCatalog.Grass, ItemIconArchetype.LeafPile, Ded,
                0.25f, 24, 12, 0, 48, 0, 64, "", "", 0, 0, 0.21f, 1.82f);

            Reg(InventoryItemKind.ClayLump, "Doğal Kil Topağı", "Clay Lump", "Kil", "Kil Topağı", "[RMB] Harç / Kalıp / Sıva",
                "[Sağ Tık] İzabe Bacası Harcı Ör veya Hava Borusu/Pota Şekillendir", "kil clay camur tugla",
                ItemCatalogCategory.MasonryAndClay, CreativeCatalogTab.NatureAndMetallurgy, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem,
                ItemSemanticFlags.IsRawTerrainCrystalMatter | ItemSemanticFlags.IsMortarOrMudSealant | ItemSemanticFlags.IsBrickHodLoadable,
                0, CarryKindNone, 11, 11, HolsterSlotHandheldItem, MaterialIdCatalog.Clay, ItemIconArchetype.SoilMound, Shr,
                1.25f, 12, 6, 12, 48, 0, 96, "", "", 0, MaterialIdCatalog.Clay, 0.21f, 1.82f, craftToken: "ClayLump",
                iconCol1: PackRgba(148, 107, 87), iconCol2: PackRgba(179, 138, 112));

            Reg(InventoryItemKind.SandPile, "Avuç İnce Kum", "Sand Pile", "Kum", "İnce Kum", "[RMB] Harç / Cam Karışımı",
                "[Sağ Tık] İzabe Harcı veya Kil Karışımı İçin Yere Koy", "kum sand silika cam harc",
                ItemCatalogCategory.RawResources, CreativeCatalogTab.NatureAndMetallurgy, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem,
                ItemSemanticFlags.IsRawTerrainCrystalMatter | ItemSemanticFlags.IsBrickHodLoadable,
                0, CarryKindNone, 10, 10, HolsterSlotHandheldItem, MaterialIdCatalog.Sand, ItemIconArchetype.SoilMound, Shr,
                1.50f, 12, 6, 12, 48, 0, 96, "", "", 0, MaterialIdCatalog.Sand, 0.21f, 1.82f, craftToken: "SandPile",
                iconCol1: PackRgba(214, 189, 117), iconCol2: PackRgba(240, 219, 148));

            Reg(InventoryItemKind.KnappedHammerHead, "Yontulmuş Ağır Taş Çekiç Başı", "Knapped Hammer Head", "ÇekiçBaş", "Taş Çekiç Başı", "[I] Dal + 2x Lif ile Bağla",
                "[I] Çanta Ortasında: Çekiç Başı + Kuru Dal + 2x Lif -> Ağır Taş Çekiç", "tas cekic basi hammer head",
                ItemCatalogCategory.ToolsAndWeapons, CreativeCatalogTab.NatureAndMetallurgy, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                0, CarryKindNone, 15, 15, HolsterSlotHandheldItem, MaterialIdCatalog.Cobblestone, ItemIconArchetype.KnappedHammerHead, Ded,
                1.25f, 8, 2, 0, 32, 0, 32, "", "", 0, 0, 0.20f, 1.68f);

            Reg(InventoryItemKind.ToolStoneHammer, "Demirci Çekici (T2)", "Blacksmith Hammer", "DmrÇekiç", "Demirci Çekici", "[LMB] Katman Diz / Döv [RMB/Q] İptal",
                "[Sol Tık] Kavrulmuş Cevheri Kır veya Sıcak Sünger Demiri Düz Kayada Döv!", "cekic hammer demirci",
                ItemCatalogCategory.ToolsAndWeapons, CreativeCatalogTab.ToolsAndWeapons, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                0, CarryKindNone, 37, 37, HolsterSlotHandheldItem, MaterialIdCatalog.Cobblestone, ItemIconArchetype.StoneHammer, Glb,
                1.95f, 1, 1, 0, 10, 0, 16, "Items", "item_tool_stone_hammer.glb", MaterialIdCatalog.Cobblestone, MaterialIdCatalog.Cobblestone, 0.34f, 1.38f, 0.30f, -0.22f, 0.56f, 58f, -14f, 10f);

            Reg(InventoryItemKind.FoodRawMeat, "Çiğ Av Eti (Kamp Ateşinde Pişirilmeli)", "Raw Meat", "ÇiğEt", "Çiğ Av Eti", "[RMB] Kamp Ateşinde Pişir",
                "[Sağ Tık] Yanan Kamp Ateşinin Üstüne Koyarak Pişir (Unutursan Yanar!)", "cig et raw meat av",
                ItemCatalogCategory.FoodAndSurvival, CreativeCatalogTab.NatureAndMetallurgy, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                0, CarryKindNone, 16, 16, HolsterSlotHandheldItem, MaterialIdCatalog.RubyGem, ItemIconArchetype.RawMeat, Glb,
                0.65f, 16, 2, 0, 48, 0, 0, "Items", "item_meat_cut.glb", MaterialIdCatalog.RubyGem, MaterialIdCatalog.RubyGem, 0.20f, 1.68f, 0.30f, -0.22f, 0.54f, 14f, 24f, -6f);

            Reg(InventoryItemKind.FoodBurntMeat, "Yanmış Kömür Et (Yenmez)", "Burnt Meat", "YanıkEt", "Yanmış Et", "Yenemez (Atık)",
                "Ateşte Fazla Kaldığı İçin Kömürleşmiş (Yenemez)", "yanik et burnt meat komur",
                ItemCatalogCategory.FoodAndSurvival, CreativeCatalogTab.NatureAndMetallurgy, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                0, CarryKindNone, 18, 18, HolsterSlotHandheldItem, MaterialIdCatalog.Coal, ItemIconArchetype.BurntMeat, Glb,
                0.40f, 16, 2, 0, 48, 0, 0, "Items", "item_meat_cut.glb", MaterialIdCatalog.RubyGem, MaterialIdCatalog.Coal, 0.18f, 1.68f, 0.30f, -0.22f, 0.54f, 14f, 24f, -6f);

            Reg(InventoryItemKind.RawHide, "Ham Hayvan Derisi (Körük & Zırh Malzemesi)", "Raw Hide", "HamDeri", "Ham Deri", "[I] Körük / Kış Giysisi Üret",
                "[I] Çantada Deri Körük veya Kış Giysisi / Zırh Astarı Üretimi", "ham deri post raw hide",
                ItemCatalogCategory.FoodAndSurvival, CreativeCatalogTab.NatureAndMetallurgy, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                0, CarryKindNone, 20, 20, HolsterSlotHandheldItem, MaterialIdCatalog.LeatherPadding, ItemIconArchetype.RawHide, Ded,
                1.40f, 8, 4, 0, 24, 0, 32, "", "", 0, 0, 0.22f, 1.68f, craftToken: "LeatherPadding");

            Reg(InventoryItemKind.CharcoalChunk, "Odun Kömürü (1300 °C İzabe Yakıtı)", "Charcoal Chunk", "OdunKmr", "Odun Kömürü", "[RMB] Fırın / Ocak Yakıtı",
                "[Sağ Tık] İzabe Bacasına Üstten Doldur (1300 °C Yüksek Isı Yakıtı)", "odun komuru charcoal yakit",
                ItemCatalogCategory.SteelAndForging, CreativeCatalogTab.NatureAndMetallurgy, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.IsFuel | ItemSemanticFlags.IsBrickHodLoadable,
                0, CarryKindNone, 21, 21, HolsterSlotHandheldItem, MaterialIdCatalog.Coal, ItemIconArchetype.CharcoalChunk, Ded,
                0.45f, 24, 12, 24, 64, 0, 128, "", "", 0, MaterialIdCatalog.Coal, 0.20f, 1.82f);

            Reg(InventoryItemKind.RoastedOreChunk, "Kavrulmuş Çatlak Cevher (Taş Çekiçle Kırılmalı)", "Roasted Ore Chunk", "KavrCvh", "Kavrulmuş Cevher", "[LMB] Çekiçle Kır | [RMB] Öğüt",
                "Düz Kayada Taş Çekiçle Kır veya Yel Değirmeni Hunisine [Sağ Tık] ile Yükle", "kavrulmus cevher roasted ore",
                ItemCatalogCategory.SteelAndForging, CreativeCatalogTab.NatureAndMetallurgy, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.IsBrickHodLoadable,
                0, CarryKindNone, 22, 22, HolsterSlotHandheldItem, MaterialIdCatalog.IronOre, ItemIconArchetype.OreChunk, Glb,
                1.85f, 8, 4, 8, 40, 0, 64, "Items", "item_ore_chunk.glb", MaterialIdCatalog.CopperOre, MaterialIdCatalog.IronOre, 0.21f, 1.68f, 0.30f, -0.22f, 0.54f, 14f, 24f, -6f);

            Reg(InventoryItemKind.CrushedOrePowder, "Kırılmış Cevher Tozu (İzabe Ocağına Hazır)", "Crushed Ore Powder", "KırıkCvh", "Kırılmış Cevher", "[RMB] İzabe Ocağına Doldur",
                "[Sağ Tık] İzabe Bacasına Kömürle Katmanlı Olarak Doldur", "kirik cevher tozu crushed ore",
                ItemCatalogCategory.SteelAndForging, CreativeCatalogTab.NatureAndMetallurgy, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                0, CarryKindNone, 47, 23, HolsterSlotHandheldItem, MaterialIdCatalog.IronOre, ItemIconArchetype.SoilMound, Shr,
                1.20f, 16, 6, 0, 48, 0, 64, "", "", 0, MaterialIdCatalog.IronOre, 0.20f, 1.82f,
                iconCol1: PackRgba(138, 71, 51), iconCol2: PackRgba(194, 107, 66));

            Reg(InventoryItemKind.ClayTuyerePipe, "Pişmiş Kil Hava Borusu (Tuyere)", "Clay Tuyere Pipe", "KilBoru", "Pişmiş Kil Boru", "[RMB] Fırına Tak",
                "[Sağ Tık] İzabe Bacasının Alt Deliğine Tak (Körük Bağlantısı)", "kil boru tuyere izabe",
                ItemCatalogCategory.MasonryAndClay, CreativeCatalogTab.NatureAndMetallurgy, ItemCarryMode.Pocket, ItemDropRule.FragileBreakable, ItemSemanticFlags.IsFragile,
                0, CarryKindNone, 24, 24, HolsterSlotHandheldItem, MaterialIdCatalog.Clay, ItemIconArchetype.TuyerePipe, Ded,
                2.60f, 4, 2, 0, 16, 0, 24, "", "", 0, 0, 0.26f, 1.68f, 0.30f, -0.22f, 0.56f, 58f, -14f, 10f);

            Reg(InventoryItemKind.LeatherBellows, "El Yapımı Deri Körük (İzabe Hava Pompası)", "Leather Bellows", "DeriKörük", "Deri Körük", "[RMB] Tak [E] Pompala",
                "[Sağ Tık] Kil Hava Borusuna Tak ve [E/Sol Tık] ile Pompalayarak 1250 °C'ye Çık!", "deri koruk bellows pompa",
                ItemCatalogCategory.ToolsAndWeapons, CreativeCatalogTab.NatureAndMetallurgy, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                0, CarryKindNone, 26, 26, HolsterSlotHandheldItem, MaterialIdCatalog.LeatherPadding, ItemIconArchetype.LeatherBellows, Glb,
                3.40f, 1, 1, 0, 6, 0, 8, "Items", "item_leather_bellows.glb", MaterialIdCatalog.LeatherPadding, MaterialIdCatalog.LeatherPadding, 0.26f, 1.50f, 0.30f, -0.22f, 0.54f, 14f, 24f, -6f);

            Reg(InventoryItemKind.ClayCruciblePot, "Isıya Dayanıklı Kil Pota (Bakır Eritme)", "Clay Crucible Pot", "KilPota", "Pişmiş Kil Pota", "[RMB] Fırına Koy",
                "[Sağ Tık] Bakır Eritmek İçin İzabe Fırınına Yerleştir", "kil pota crucible eritme",
                ItemCatalogCategory.MasonryAndClay, CreativeCatalogTab.NatureAndMetallurgy, ItemCarryMode.Pocket, ItemDropRule.FragileBreakable, ItemSemanticFlags.IsFragile,
                0, CarryKindNone, 25, 25, HolsterSlotHandheldItem, MaterialIdCatalog.Clay, ItemIconArchetype.ClayCrucible, Glb,
                2.20f, 4, 2, 0, 16, 0, 24, "Items", "item_clay_crucible.glb", MaterialIdCatalog.Clay, MaterialIdCatalog.Clay, 0.22f, 1.68f, 0.30f, -0.22f, 0.54f, 14f, 24f, -6f);

            Reg(InventoryItemKind.IronBloomSponge, "Akkor Sünger Demir Kütlesi (Sıcakken Kayada/Örste Dövülmeli!)", "Iron Bloom Sponge", "SüngerFe", "Sünger Demir", "[LMB] Sıcakken Kayada Döv",
                "Sıcakken (>=720 °C) Düz Granit Kayada Çekiçle Döverek Cürufunu At!", "sunger demir bloom iron",
                ItemCatalogCategory.SteelAndForging, CreativeCatalogTab.NatureAndMetallurgy, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.IsBrickHodLoadable,
                0, CarryKindNone, 27, 27, HolsterSlotHandheldItem, MaterialIdCatalog.IronOre, ItemIconArchetype.BloomSponge, Glb,
                4.80f, 4, 2, 4, 24, 0, 48, "Items", "item_ore_chunk.glb", MaterialIdCatalog.CopperOre, MaterialIdCatalog.IronOre, 0.21f, 1.68f, 0.30f, -0.22f, 0.54f, 14f, 24f, -6f);

            Reg(InventoryItemKind.WroughtIronBar, "Dövme Demir Lama (Cüruftan Arındırılmış Saf Demir)", "Wrought Iron Bar", "DövmeFe", "Dövme Demir", "[RMB] Örste / Tornada İşle",
                "Saf Dövme Demir — T2 Demir Alet ve Silah Üretimi", "dovme demir lama wrought iron",
                ItemCatalogCategory.SteelAndForging, CreativeCatalogTab.NatureAndMetallurgy, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.IsBrickHodLoadable,
                0, CarryKindNone, 28, 28, HolsterSlotHandheldItem, MaterialIdCatalog.Steel, ItemIconArchetype.WroughtIronBar, Glb,
                3.20f, 6, 3, 6, 32, 0, 64, "Items", "item_metal_ingot.glb", MaterialIdCatalog.Steel, MaterialIdCatalog.Steel, 0.22f, 1.68f, 0.30f, -0.22f, 0.54f, 14f, 24f, -6f, "WroughtIronBar");

            Reg(InventoryItemKind.SlagShard, "Donmuş Cüruf Cam Parçası", "Slag Shard", "Cüruf", "Cüruf Parçası", "[RMB] Klinker / Dolgu Katkısı",
                "İzabe Fırını veya Demir Dövme Sırasında Ayrışan Cüruf Atığı", "curuf slag cam izabe",
                ItemCatalogCategory.RawResources, CreativeCatalogTab.NatureAndMetallurgy, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.IsBrickHodLoadable,
                0, CarryKindNone, 29, 29, HolsterSlotHandheldItem, MaterialIdCatalog.NaturalObsidian, ItemIconArchetype.SlagShard, Glb,
                0.55f, 24, 10, 16, 64, 0, 96, "Items", "item_flint_stone.glb", MaterialIdCatalog.Basalt, MaterialIdCatalog.NaturalObsidian, 0.19f, 1.82f, 0.30f, -0.22f, 0.54f, 14f, 24f, -6f, "SlagGlassShard");

            Reg(InventoryItemKind.WoodenWheel, "Ahşap El Arabası Tekerleği", "Wooden Wheel", "Tekerlek", "Ahşap Teker", "[T] El Arabası / Değirmen Kur",
                "El Arabası veya Yel Değirmeni Kurulumunda Kullanılan Ahşap Çark", "ahsap tekerlek wheel araba",
                ItemCatalogCategory.TimberAndCarpentry, CreativeCatalogTab.NatureAndMetallurgy, ItemCarryMode.TwoHandStack, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                1, CarryKindFurnitureObj, 30, 30, HolsterSlotHandheldItem, MaterialIdCatalog.OakWood, ItemIconArchetype.WoodenWheel, Shr,
                7.50f, 0, 1, 0, 6, 8, 12, "", "", 0, 0, 0.28f, 1.50f);

            Reg(InventoryItemKind.ResonanceCrystal, "T2 Rezonans Kristali", "Resonance Crystal", "Kristal", "Rezonans Kristali", "[C] veya [RMB] Kristal Yükselt",
                "[C] Madde Kristali Aktifken [C] veya [Sağ Tık] ile Yedirerek Kristali Yükselt!", "rezonans kristal resonance rune",
                ItemCatalogCategory.RawResources, CreativeCatalogTab.NatureAndMetallurgy, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                0, CarryKindNone, 7, 7, HolsterSlotHandheldItem, MaterialIdCatalog.QuartzGem, ItemIconArchetype.ResonanceCrystal, Glb,
                0.85f, 16, 4, 0, 32, 0, 48, "Items", "item_quartz_cluster.glb", MaterialIdCatalog.QuartzGem, MaterialIdCatalog.QuartzGem, 0.21f, 1.68f, 0.30f, -0.22f, 0.54f, 14f, 24f, -6f);

            Reg(InventoryItemKind.WindmillSailPanel, "Yel Değirmeni Yelken Kanadı (Betz Rotor Yelkeni)", "Windmill Sail Panel", "Yelken", "Yel Değirmeni Kanadı", "[RMB] Değirmen Kur / Onar",
                "[Sağ Tık] Yere Dizip [T]->[5] Yel Değirmeni Kur veya Fırtınada Yırtılan Kanadı Onar", "yelken degirmen windmill sail",
                ItemCatalogCategory.StationsAndMachinery, CreativeCatalogTab.NatureAndMetallurgy, ItemCarryMode.TwoHandStack, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                2, CarryKindFurnitureObj, 44, 44, HolsterSlotHandheldItem, MaterialIdCatalog.TacticalCloth, ItemIconArchetype.WindmillSail, Ded,
                6.20f, 0, 1, 0, 4, 6, 8, "", "", 0, 0, 0.30f, 1.48f);

            Reg(InventoryItemKind.WildGrainBundle, "Yabani Tahıl Demeti (Yel Değirmeninde 6.000 J ile Öğütülür)", "Wild Grain Bundle", "Tahıl", "Tahıl Demeti", "[RMB] Değirmende Öğüt",
                "[Sağ Tık] Yel Değirmeni Hunisine Yükle (6.000 J -> 2x Öğütülmüş Un)", "tahil bugday grain un",
                ItemCatalogCategory.FoodAndSurvival, CreativeCatalogTab.NatureAndMetallurgy, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                0, CarryKindNone, 45, 45, HolsterSlotHandheldItem, MaterialIdCatalog.ThatchTile, ItemIconArchetype.WildGrain, Ded,
                0.75f, 16, 6, 0, 36, 0, 48, "", "", 0, 0, 0.24f, 1.48f, craftToken: "WildGrainBundle");

            Reg(InventoryItemKind.MilledFlour, "Öğütülmüş Un (MilledFlour — Besin & Ekmek Hammaddesi)", "Milled Flour", "Un", "Öğütülmüş Un", "[RMB] Ateşte Pişir",
                "Yel Değirmeninde Öğütülmüş İnce Un — Kamp Ateşinde Pişirme & Besin", "un flour ekmek degirmen",
                ItemCatalogCategory.FoodAndSurvival, CreativeCatalogTab.NatureAndMetallurgy, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                0, CarryKindNone, 46, 46, HolsterSlotHandheldItem, MaterialIdCatalog.Marble, ItemIconArchetype.FlourSack, Shr,
                1.00f, 16, 4, 0, 32, 0, 48, "", "", 0, 0, 0.21f, 1.48f, craftToken: "MilledFlour");

            Reg(InventoryItemKind.CrushedFluxPowder, "Kalsiyum Akı / Harç Tozu (CrushedFluxPowder — İzabe Cüruf Akısı)", "Crushed Flux Powder", "AkıTozu", "Kalsiyum Akı Tozu", "[RMB] İzabe Fırınına Kat",
                "[Sağ Tık] İzabe Fırınına Katkı Olarak Yükle (Cüruf Akışkanlığı Sağlar)", "aki tozu flux kalsiyum izabe",
                ItemCatalogCategory.SteelAndForging, CreativeCatalogTab.NatureAndMetallurgy, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                0, CarryKindNone, 48, 48, HolsterSlotHandheldItem, MaterialIdCatalog.Limestone, ItemIconArchetype.FluxPowder, Shr,
                1.00f, 16, 6, 0, 48, 0, 64, "", "", 0, 0, 0.21f, 1.48f, craftToken: "CrushedFluxPowder");

            Reg(InventoryItemKind.WovenClothTunic, "Dokuma Kumaş İçlik / Tunik (0.45 clo — Hızlı Kuruyan İç Katman)", "Woven Cloth Tunic", "Kumaşİç", "Kumaş Tunik", "[RMB] Kuşan / Çıkar",
                "[Sağ Tık] İçlik Yuvasına Kuşan (0.45 clo | Islanırsa %82 Yalıtım Kaybeder, Ateşte Hızlı Kurur)", "kumas tunik iclik cloth",
                ItemCatalogCategory.ToolsAndWeapons, CreativeCatalogTab.ArmorAndClothing, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                0, CarryKindNone, 49, 49, HolsterSlotArmor, MaterialIdCatalog.TacticalCloth, ItemIconArchetype.ClothTunic, Shr,
                1.30f, 1, 1, 0, 12, 0, 0, "", "", 0, 0, 0.24f, 1.48f, armorSlot: 2);

            Reg(InventoryItemKind.OiledLeatherWindbreaker, "Yağlı Deri Rüzgârlık Pelerin (0.80 clo — %88 Rüzgâr & Yağmur Kesici)", "Oiled Leather Windbreaker", "Rüzgârlk", "Deri Rüzgârlık", "[RMB] Kuşan / Çıkar",
                "[Sağ Tık] Rüzgârlık Yuvasına Kuşan (0.80 clo | %88 Wind Chill Kesici & %80 Su İtici)", "ruzgarlik deri pelerin windbreaker",
                ItemCatalogCategory.ToolsAndWeapons, CreativeCatalogTab.ArmorAndClothing, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                0, CarryKindNone, 50, 50, HolsterSlotArmor, MaterialIdCatalog.LeatherPadding, ItemIconArchetype.LeatherWindbreaker, Shr,
                2.10f, 1, 1, 0, 8, 0, 0, "", "", 0, 0, 0.24f, 1.48f, armorSlot: 0);

            Reg(InventoryItemKind.HeavyFurWinterParka, "Ağır Kürk Kış Parkası (1.45 clo — Tipi ve Hipotermi Kalkanı)", "Heavy Fur Winter Parka", "KürkPrk", "Kürk Parka", "[RMB] Kuşan / Çıkar",
                "[Sağ Tık] Gövde Yuvasına Kuşan (1.45 clo | Tipi ve Dondurucu Soğukta Normotermi Kalkanı)", "kurk parka kis fur winter",
                ItemCatalogCategory.ToolsAndWeapons, CreativeCatalogTab.ArmorAndClothing, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                0, CarryKindNone, 51, 51, HolsterSlotArmor, MaterialIdCatalog.CreatureFurAsh, ItemIconArchetype.FurParka, Shr,
                3.10f, 1, 1, 0, 6, 0, 0, "", "", 0, 0, 0.26f, 1.48f, armorSlot: 1);

            Reg(InventoryItemKind.FurLinedWinterBoots, "Kürk Astarlı Kış Çizmesi (1.45 clo — Derin Kar & Donma Direnci)", "Fur-Lined Winter Boots", "KürkÇzm", "Kürk Çizme", "[RMB] Kuşan / Çıkar",
                "[Sağ Tık] Çizme Yuvasına Kuşan (1.45 clo | Derin Kar ve Buz Tutma Direnci)", "kurk cizme bot kis boots",
                ItemCatalogCategory.ToolsAndWeapons, CreativeCatalogTab.ArmorAndClothing, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                0, CarryKindNone, 52, 52, HolsterSlotArmor, MaterialIdCatalog.CreatureFurAsh, ItemIconArchetype.FurBoots, Ded,
                1.40f, 1, 1, 0, 10, 0, 0, "", "", 0, 0, 0.22f, 1.48f, armorSlot: 3);

            Reg(InventoryItemKind.WeaponKatana, "Katana (Kavisli Samuray Kılıcı — 1.35 kg)", "Katana", "Katana", "Katana", "[LMB] Kesik [RMB] Saptır [G] Stil",
                "[Sol Tık+Fare] Kavisli Hızlı Kesik | [Sağ Tık+Fare] Saptırma | [G] Iaido Şimşek Çekiş Uyumu", "katana kilic samuray",
                ItemCatalogCategory.ToolsAndWeapons, CreativeCatalogTab.ToolsAndWeapons, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                0, CarryKindNone, ArchNone, ArchNone, HolsterSlotSword, MaterialIdCatalog.Steel, ItemIconArchetype.WeaponKatana, Glb,
                1.30f, 1, 1, 0, 8, 0, 0, "Weapons", "weapon_katana.glb", 0, 0, 0.92f, 3.20f, 0.30f, -0.22f, 0.54f, 14f, 24f, -6f, "", -1, 2);

            Reg(InventoryItemKind.WeaponGreatsword, "Ağır Çift El Kılıcı (Zweihänder — 5.60 kg)", "Zweihander Greatsword", "Zweihänder", "Zweihänder", "[LMB] Yarma [X] Yarı-Kılıç [G] Stil",
                "[Sol Tık+Fare] Ağır Yarma Darbesi | [X] Yarı-Kılıç | [G] Çift El Zornhau Uyumu", "zweihander greatsword cift el kilic",
                ItemCatalogCategory.ToolsAndWeapons, CreativeCatalogTab.ToolsAndWeapons, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                0, CarryKindNone, ArchNone, ArchNone, HolsterSlotSword, MaterialIdCatalog.Steel, ItemIconArchetype.WeaponGreatsword, Glb,
                3.20f, 1, 1, 0, 4, 0, 0, "Weapons", "weapon_zweihander.glb", 0, 0, 1.15f, 3.20f, 0.30f, -0.22f, 0.54f, 14f, 24f, -6f, "", -1, 3);

            Reg(InventoryItemKind.WeaponRapier, "İnce Eskrim Kılıcı (Rapier — 0.95 kg)", "Rapier", "Rapier", "Rapier", "[LMB+İleri] Sapla [RMB] Saptır",
                "[Sol Tık+İleri / ScrollUp] Zırh Delici İğne Saplama | [Sağ Tık+Fare] Çevik Saptırma | [G] Eskrim Uyumu", "rapier eskrim kilic",
                ItemCatalogCategory.ToolsAndWeapons, CreativeCatalogTab.ToolsAndWeapons, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                0, CarryKindNone, ArchNone, ArchNone, HolsterSlotSword, MaterialIdCatalog.Steel, ItemIconArchetype.WeaponRapier, Glb,
                1.10f, 1, 1, 0, 8, 0, 0, "Weapons", "weapon_rapier.glb", 0, 0, 0.92f, 3.20f, 0.30f, -0.22f, 0.54f, 14f, 24f, -6f, "", -1, 4);

            Reg(InventoryItemKind.ScrollMartialStance, "Kadim Dövüş Parşömeni: Şövalye Duruşu (High Guard / Vom Tag)", "Martial Stance Scroll", "Prş:Şövalye", "Parşömen: Şövalye", "[LMB/RMB] Oku & Öğren",
                "[Sol / Sağ Tık] Parşömeni Oku ve Kadim Dövüş Duruşunu Kalıcı Olarak Öğren ([G] ile Geçiş)", "parsomen scroll dovus durus",
                ItemCatalogCategory.ToolsAndWeapons, CreativeCatalogTab.PotionsAndScrolls, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                0, CarryKindNone, ArchNone, ArchNone, HolsterSlotConsumableOrScroll, MaterialIdCatalog.AstralOre, ItemIconArchetype.MartialScroll, Glb,
                0.15f, 4, 1, 0, 16, 0, 0, "Items", "item_martial_scroll.glb", MaterialIdCatalog.RubyGem, MaterialIdCatalog.AstralOre, 0.24f, 2.80f, 0.29f, -0.20f, 0.52f, 28f, -22f, 68f);

            // --- 63..92: Insaat Hammaddeleri, Baglayicilar, Aletler ve Ic Mekan Kitleri ---
            Reg(InventoryItemKind.LogDebarked, "Soyulmuş & Kertikli Kütük (Ekol 1 — %100 Vakum Bağışık)", "Debarked Log", "KertKtk", "Soyulmuş Kütük", "[T] Ekol 1 İnşa | [G] Bırak",
                "[T] Ekol 1-2 İnşa veya Bıçkı Sehpası / Şantiye Yığını ([C] Kristal kullanmaz!)", "kutuk log debarked ahsap",
                ItemCatalogCategory.TimberAndCarpentry, CreativeCatalogTab.ArchitectureAndMachinery, ItemCarryMode.Shoulder, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                2, CarryKindRoundLog, 89, 89, HolsterSlotHandheldItem, MaterialIdCatalog.OakWood, ItemIconArchetype.LogDebarked, Shr,
                48.00f, 0, 1, 0, 0, 3, 16, "", "", 0, MaterialIdCatalog.OakWood, 0.34f, 1.48f, craftToken: "DebarkedLog");

            Reg(InventoryItemKind.TimberPlank, "Biçilmiş Ahşap Kalas (Ekol 2 — Bıçkı Sehpası Ürünü)", "Timber Plank", "Kalas", "Ahşap Kalas", "[T] Ekol 2 İnşa | [G] Bırak",
                "[T] Ekol 1-2 İnşa veya Bıçkı Sehpası / Şantiye Yığını ([C] Kristal kullanmaz!)", "kalas tahta plank timber",
                ItemCatalogCategory.TimberAndCarpentry, CreativeCatalogTab.ArchitectureAndMachinery, ItemCarryMode.Shoulder, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                1, CarryKindTimberBoardStack, 59, 59, HolsterSlotHandheldItem, MaterialIdCatalog.WoodPlank, ItemIconArchetype.TimberPlank, Shr,
                11.50f, 0, 3, 0, 12, 16, 48, "", "", 0, 0, 0.30f, 1.48f, craftToken: "WoodPlank");

            Reg(InventoryItemKind.TimberBeam, "Taşıyıcı Ana Kiriş / Dikme (20×20 cm — Ekol 2)", "Timber Beam", "Kiriş", "Taşıyıcı Ahşap Kiriş", "[T] Karkas Kirişi Kur",
                "[T] Ekol 1-2 İnşa veya Bıçkı Sehpası / Şantiye Yığını ([C] Kristal kullanmaz!)", "kiris dikme beam timber",
                ItemCatalogCategory.TimberAndCarpentry, CreativeCatalogTab.ArchitectureAndMachinery, ItemCarryMode.Shoulder, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                2, CarryKindRoundLog, 89, 89, HolsterSlotHandheldItem, MaterialIdCatalog.TreatedTimberBeam, ItemIconArchetype.TimberBeam, Shr,
                50.00f, 0, 1, 0, 0, 3, 16, "", "", 0, 0, 0.34f, 1.48f, craftToken: "TimberBeam");

            Reg(InventoryItemKind.WattlePanel, "Dal Örgü & Çamur Sıva Paneli (Wattle & Daub — Ekol 2 Dolgu)", "Wattle Panel", "DalÖrgü", "Dal Örgü Paneli", "[T] Dolgu Duvarı Ör",
                "[T] Ekol 1-2 Dolgu Duvarı (Rüzgâr & Isı Kalkanı — Çatı Saçağıyla Koruyun)", "dal orgu wattle daub panel",
                ItemCatalogCategory.TimberAndCarpentry, CreativeCatalogTab.ArchitectureAndMachinery, ItemCarryMode.TwoHandStack, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                1, CarryKindTimberBoardStack, 60, 60, HolsterSlotHandheldItem, MaterialIdCatalog.WattleDaubPanelBlock, ItemIconArchetype.WattlePanel, Ded,
                10.00f, 0, 1, 0, 6, 8, 16, "", "", 0, 0, 0.30f, 1.48f);

            Reg(InventoryItemKind.AdobeBrick, "Güneşte Kurutulmuş Kerpiç Tuğla (Adobe — Ekol 1-2)", "Adobe Brick", "Kerpiç", "Kerpiç Tuğla", "[T] Duvar Ör | [X] Tek Tek Koy",
                "[T] Ekol 1-2 Dolgu Duvarı (Rüzgâr & Isı Kalkanı — Çatı Saçağıyla Koruyun)", "kerpic adobe brick tugla",
                ItemCatalogCategory.MasonryAndClay, CreativeCatalogTab.ArchitectureAndMachinery, ItemCarryMode.TwoHandStack, ItemDropRule.SingleUnit2x2Stack,
                ItemSemanticFlags.IsMoistureSensitive | ItemSemanticFlags.IsBrickHodLoadable | ItemSemanticFlags.IsMortarOrMudSealant,
                1, CarryKindBrickStack, 96, 96, HolsterSlotHandheldItem, MaterialIdCatalog.AdobeBrickBlock, ItemIconArchetype.AdobeBrick, Ded,
                3.80f, 0, 4, 8, 28, 0, 64, "", "", 0, 0, 0.22f, 1.26f);

            Reg(InventoryItemKind.ChinkingMossClay, "Yosun & Kil Derz Dolgusu (Chinking — Seal >= 0.70)", "Chinking Moss Clay", "DerzMhr", "Yosun & Kil Derzi", "[LMB] Kütük Derzi Sür",
                "[Sol Tık] Kütük Duvar Aralıklarına Sür -> Kapalı Sıcak Oda (Seal >= 0.70)", "derz yosun kil chinking",
                ItemCatalogCategory.MasonryAndClay, CreativeCatalogTab.ArchitectureAndMachinery, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.IsMortarOrMudSealant | ItemSemanticFlags.IsBrickHodLoadable,
                0, CarryKindNone, 11, 11, HolsterSlotHandheldItem, MaterialIdCatalog.Clay, ItemIconArchetype.ChinkingMossClay, Shr,
                3.50f, 6, 4, 12, 24, 0, 48, "", "", 0, 0, 0.21f, 1.82f);

            Reg(InventoryItemKind.LimestoneChunk, "Doğal Kireçtaşı Parçası (Limestone ID=20 — Kireç Fırını Hammaddesi)", "Limestone Chunk", "KireçTş", "Kireçtaşı Parçası", "[E] Kireç Fırınında Yak",
                "Kireç Fırınında 900 °C'de 35 sn Yak -> Sönmemiş Kireç (CaO)", "kirectasi limestone kirec cao",
                ItemCatalogCategory.ConcreteAndLime, CreativeCatalogTab.ArchitectureAndMachinery, ItemCarryMode.TwoHandStack, ItemDropRule.WorldPhysicalItem,
                ItemSemanticFlags.IsRawTerrainCrystalMatter | ItemSemanticFlags.IsBrickHodLoadable,
                1, CarryKindBrickStack, 5, 5, HolsterSlotHandheldItem, MaterialIdCatalog.Limestone, ItemIconArchetype.LimestoneChunk, Glb,
                6.50f, 0, 2, 6, 24, 0, 64, "Items", "item_rough_stone.glb", MaterialIdCatalog.Stone, MaterialIdCatalog.Limestone, 0.21f, 1.82f, 0.30f, -0.22f, 0.54f, 14f, 24f, -6f, "LimestoneChunk");

            // BUG #2 KESIN TANIMI (DOK1/DOK4): QuicklimePowder (70) -> hem yerde hem tek elde Beyaz Kirec Kovasi (LimePasteBucket, 12.0 kg, IsBucket=true, HoldMaterialId=LimePlaster=144)!
            Reg(InventoryItemKind.QuicklimePowder, "Sönmemiş Kireç Kovası (CaO — 900 °C Kireç Fırını Ürünü, 12.0 kg)", "Quicklime Bucket", "SönmKrc", "Sönmemiş Kireç Kovası", "[E] Söndürme Teknesine Dök",
                "Söndürme Teknesinde +Su Kovası (6 sn) -> Sönmüş Kireç (Tek Elde Kova, Yağmurdan Koruyun!)", "sonmemis kirec quicklime cao kova",
                ItemCatalogCategory.ConcreteAndLime, CreativeCatalogTab.ArchitectureAndMachinery, ItemCarryMode.OneHandBucket, ItemDropRule.UprightBucket,
                ItemSemanticFlags.IsBucket | ItemSemanticFlags.IsRainSensitive | ItemSemanticFlags.IsBrickHodLoadable,
                2, CarryKindDualBuckets, 58, 58, HolsterSlotHandheldItem, MaterialIdCatalog.LimePlaster, ItemIconArchetype.QuicklimeBucket, Shr,
                12.00f, 0, 2, 2, 8, 0, 24, "", "", 0, MaterialIdCatalog.LimePlaster, 0.23f, 1.48f, craftToken: "QuicklimePowder");

            Reg(InventoryItemKind.SlakedLimePaste, "Sönmüş Kireç Macunu Kovası (Ca(OH)2 — Söndürme Teknesi Ürünü)", "Slaked Lime Paste Bucket", "SönmşKr", "Sönmüş Kireç Kovası", "[E] Harç Teknesinde Karıştır",
                "Harç Teknesinde +1x Kum + Su -> 2x Kireç Harcı (+1x Pişmiş Tuğla = Horasan Harcı)", "sonmus kirec slaked lime macun kova",
                ItemCatalogCategory.ConcreteAndLime, CreativeCatalogTab.ArchitectureAndMachinery, ItemCarryMode.OneHandBucket, ItemDropRule.UprightBucket,
                ItemSemanticFlags.IsBucket | ItemSemanticFlags.IsMortarOrMudSealant | ItemSemanticFlags.IsBrickHodLoadable,
                2, CarryKindDualBuckets, 58, 58, HolsterSlotHandheldItem, MaterialIdCatalog.LimePlaster, ItemIconArchetype.SlakedLimePaste, Shr,
                14.00f, 0, 2, 2, 8, 0, 24, "", "", 0, MaterialIdCatalog.LimePlaster, 0.23f, 1.48f, craftToken: "SlakedLimePaste");

            Reg(InventoryItemKind.MortarBucket, "Kireç Harcı Kovası (Karar A2: 240s Yük / 600s Tam Kür)", "Lime Mortar Bucket", "HarçKov", "Kireç Harcı Kovası", "[LMB] Mala ile Taş/Tuğlaya Sür",
                "Mala ile Taş/Tuğla Sırasına Sür (Karar A2: 240s Yük Taşıma / 600s Tam Sertleşme)", "harc kovasi mortar bucket horasan",
                ItemCatalogCategory.ConcreteAndLime, CreativeCatalogTab.ArchitectureAndMachinery, ItemCarryMode.OneHandBucket, ItemDropRule.UprightBucket,
                ItemSemanticFlags.IsBucket | ItemSemanticFlags.IsMortarOrMudSealant | ItemSemanticFlags.IsBrickHodLoadable,
                2, CarryKindDualBuckets, 72, 72, HolsterSlotHandheldItem, MaterialIdCatalog.LimePlaster, ItemIconArchetype.MortarBucket, Ded,
                20.00f, 0, 2, 2, 6, 0, 16, "", "", 0, MaterialIdCatalog.LimePlaster, 0.24f, 1.48f, craftToken: "LimeMortarBucket");

            Reg(InventoryItemKind.AshlarBlock, "Gönyeli Kesme Taş Bloğu (Ashlar — Ekol 3-4)", "Cut Ashlar Block", "KesmTaş", "Kesme Taş Bloğu", "[T] Kâgir Duvar / Kemer Ör",
                "[T] Ekol 3-4 Gerçek İnşa (%100 Vakum Bağışık — [C] Kristal Üretemez!)", "kesme tas ashlar kagir",
                ItemCatalogCategory.MasonryAndClay, CreativeCatalogTab.ArchitectureAndMachinery, ItemCarryMode.TwoHandStack, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.IsBrickHodLoadable,
                2, CarryKindAshlarBlock, 66, 66, HolsterSlotHandheldItem, MaterialIdCatalog.CutAshlarStone, ItemIconArchetype.AshlarBlock, Ded,
                36.00f, 0, 1, 3, 12, 0, 48, "", "", 0, 0, 0.24f, 1.15f, craftToken: "CutAshlarBlock");

            Reg(InventoryItemKind.FiredBrick, "Pişmiş Kırmızı Kil Tuğla (950 °C — Tonoz/Kubbe/Baca)", "Fired Clay Brick", "PişTuğl", "Pişmiş Kırmızı Tuğla", "[T] Tuğla Ör | [X] Tek Tek Koy",
                "[T] Ekol 3-4 Gerçek İnşa (%100 Vakum Bağışık — [C] Kristal Üretemez!)", "pismis tugla fired brick kirmizi",
                ItemCatalogCategory.MasonryAndClay, CreativeCatalogTab.ArchitectureAndMachinery, ItemCarryMode.TwoHandStack, ItemDropRule.SingleUnit2x2Stack, ItemSemanticFlags.IsBrickHodLoadable,
                1, CarryKindBrickStack, 67, 67, HolsterSlotHandheldItem, MaterialIdCatalog.FiredClayBrick, ItemIconArchetype.FiredBrick, Ded,
                3.20f, 0, 4, 12, 40, 0, 64, "", "", 0, 0, 0.22f, 1.26f, craftToken: "FiredClayBrick");

            Reg(InventoryItemKind.RoofTile, "Terracotta Çatı Kiremiti (%100 Su Geçirmez & Yanmaz)", "Terracotta Roof Tile", "Kiremit", "Terracotta Kiremit", "[T] Çatı Kapla | [X] İstifle",
                "[T] Ekol 3-4 Gerçek İnşa (%100 Vakum Bağışık — [C] Kristal Üretemez!)", "kiremit cati roof tile terracotta",
                ItemCatalogCategory.MasonryAndClay, CreativeCatalogTab.ArchitectureAndMachinery, ItemCarryMode.TwoHandStack, ItemDropRule.FragileBreakable,
                ItemSemanticFlags.IsFragile | ItemSemanticFlags.IsBrickHodLoadable,
                1, CarryKindRoofTileStack, 68, 68, HolsterSlotHandheldItem, MaterialIdCatalog.RoofClayTile, ItemIconArchetype.RoofTile, Ded,
                3.20f, 0, 4, 10, 36, 0, 64, "", "", 0, 0, 0.24f, 1.22f);

            Reg(InventoryItemKind.IronHardware, "Demir Kenet, Menteşe, Çivi & Kilit Seti (Örs Ürünü)", "Iron Hardware Set", "DmrKnt", "Demir Menteşe & Kenet", "[E] Kapı / İskele Montajı",
                "Kapı/Kepenk Menteşesi, Kilit, Taş Keneti ve İskele/Vinç Montajı", "mentese kenet kilit iron hardware",
                ItemCatalogCategory.SteelAndForging, CreativeCatalogTab.ArchitectureAndMachinery, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                0, CarryKindNone, 28, 28, HolsterSlotHandheldItem, MaterialIdCatalog.Steel, ItemIconArchetype.IronHardware, Glb,
                0.80f, 12, 4, 0, 48, 0, 64, "Items", "IronHingeHardware.glb", 0, 0, 0.20f, 1.48f, 0.30f, -0.22f, 0.54f, 14f, 24f, -6f, "IronHardware");

            Reg(InventoryItemKind.GlassPane, "Kurşunlu Mimari Pencere Camı (1150 °C — %88 Işık / %100 Isı)", "Leaded Glass Pane", "CamLvh", "Mimari Pencere Camı", "[T] Pencereye Tak (Kırılgan!)",
                "[T] Ekol 3-4 Gerçek İnşa (%100 Vakum Bağışık — [C] Kristal Üretemez!)", "cam pencere glass pane kirilgan",
                ItemCatalogCategory.ArchitectureAndDoors, CreativeCatalogTab.ArchitectureAndMachinery, ItemCarryMode.TwoHandStack, ItemDropRule.FragileBreakable, ItemSemanticFlags.IsFragile,
                1, CarryKindGlassPane, 98, 98, HolsterSlotHandheldItem, MaterialIdCatalog.LeadedGlassPane, ItemIconArchetype.GlassPane, Ded,
                6.00f, 0, 1, 0, 8, 0, 16, "", "", 0, 0, 0.25f, 1.25f, craftToken: "GlassPane");

            Reg(InventoryItemKind.ThatchBundle, "Saz / Saman Çatı Demeti (Ekol 1 İlk Gece Örtüsü)", "Thatch Roof Bundle", "SazDmt", "Saz Çatı Demeti", "[T] Eğimli Çatı Kapla",
                "[T] Ekol 1-2 Eğimli Çatı Kaplaması", "saz saman cati thatch",
                ItemCatalogCategory.TimberAndCarpentry, CreativeCatalogTab.ArchitectureAndMachinery, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                0, CarryKindNone, 61, 61, HolsterSlotHandheldItem, MaterialIdCatalog.ThatchTile, ItemIconArchetype.ThatchBundle, Ded,
                4.20f, 4, 4, 0, 16, 0, 32, "", "", 0, 0, 0.26f, 1.48f);

            Reg(InventoryItemKind.WoodShingle, "Yarma Ahşap Zona / Pedavra (Ekol 1-2 Kar Kaydırıcı Çatı)", "Wood Shingle", "AhşZona", "Ahşap Zona Çatı", "[T] Eğimli Çatı Kapla",
                "[T] Ekol 1-2 Eğimli Çatı Kaplaması", "zona pedavra ahsap cati shingle",
                ItemCatalogCategory.TimberAndCarpentry, CreativeCatalogTab.ArchitectureAndMachinery, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.IsBrickHodLoadable,
                0, CarryKindNone, 59, 59, HolsterSlotHandheldItem, MaterialIdCatalog.TimberShingleRoof, ItemIconArchetype.WoodShingle, Shr,
                0.60f, 16, 8, 16, 48, 0, 64, "", "", 0, 0, 0.22f, 1.48f);

            Reg(InventoryItemKind.ToolTrowel, "Demir Taşçı Malası (Sürüklemeli Şaşırtmalı Harç & Sıva Uygulama)", "Mason Trowel", "Mala", "Taşçı Malası", "[LMB Basılı] Harç & Sıva Sür",
                "[Sol Tık Basılı Tut] Şantiye Yığınından Sürüklemeli Şaşırtmalı Harç Duvarı Ör", "mala siva harc trowel",
                ItemCatalogCategory.ToolsAndWeapons, CreativeCatalogTab.ArchitectureAndMachinery, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                0, CarryKindNone, 55, 55, HolsterSlotHandheldItem, MaterialIdCatalog.Steel, ItemIconArchetype.Trowel, Ded,
                0.55f, 1, 1, 0, 16, 0, 24, "", "", 0, 0, 0.26f, 1.38f, 0.30f, -0.22f, 0.56f, 52f, -14f, 10f);

            Reg(InventoryItemKind.ToolChalkLine, "Kireç İpi & Kazık Seti (90° Gönye & Su Terazisi)", "Chalk Line Set", "Kireçİp", "Kireç İpi & Gönye", "[LMB] İki Kazık Arası İp Çek",
                "[Sol Tık] İki Köşe Kazığı Çakarak 90° Gönye & Su Terazisi Kılavuzu Çek ([E] Topla)", "kirec ipi gonye chalk line",
                ItemCatalogCategory.ToolsAndWeapons, CreativeCatalogTab.ToolsAndWeapons, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                0, CarryKindNone, 70, 70, HolsterSlotHandheldItem, MaterialIdCatalog.OakWood, ItemIconArchetype.ChalkLine, Ded,
                0.60f, 1, 1, 0, 16, 0, 24, "", "", 0, 0, 0.22f, 1.38f);

            Reg(InventoryItemKind.ToolHandSaw, "Marangoz El Testeresi (Bıçkı Sehpasında 1 Odun -> 4× Düz Kalas)", "Carpenter Hand Saw", "Testere", "Marangoz Testeresi", "[E] Bıçkı Sehpasında Biç",
                "Bıçkı Sehpasında 2 Darbede Kalas, Ana Kiriş & Mertek Biç", "testere marangoz saw bicki",
                ItemCatalogCategory.ToolsAndWeapons, CreativeCatalogTab.ArchitectureAndMachinery, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                0, CarryKindNone, 53, 53, HolsterSlotHandheldItem, MaterialIdCatalog.Steel, ItemIconArchetype.HandSaw, Ded,
                1.25f, 1, 1, 0, 12, 0, 20, "", "", 0, 0, 0.34f, 1.38f, 0.30f, -0.22f, 0.56f, 52f, -14f, 10f);

            Reg(InventoryItemKind.ToolMasonChisel, "Taşçı Keskisi & Gönye (Kesme Taş & Mermer Yontma)", "Mason Chisel", "TaşKsk", "Taşçı Keskisi", "[E] Taşçı Tezgâhında Yont",
                "Taşçı Tezgâhında 2 Darbede Kesme Taş, Mermer & Kemer Taşı Yont", "tasci keskisi mason chisel",
                ItemCatalogCategory.ToolsAndWeapons, CreativeCatalogTab.ToolsAndWeapons, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                0, CarryKindNone, 69, 69, HolsterSlotHandheldItem, MaterialIdCatalog.Steel, ItemIconArchetype.MasonChisel, Ded,
                0.90f, 1, 1, 0, 16, 0, 24, "", "", 0, 0, 0.26f, 1.38f, 0.30f, -0.22f, 0.56f, 56f, -14f, 10f);

            Reg(InventoryItemKind.ToolAdze, "Bakır / Demir Marangoz Keseri (Kütük Soyma, Kırlangıç Kertik & Kalas)", "Carpenter Adze", "Keser", "Marangoz Keseri", "[LMB] Kütük Soy & Kertik Aç",
                "Ham Kütük Kabuğu Soy, Kırlangıç Kertik Aç & Ahşap Zona Yar", "keser marangoz adze kertik",
                ItemCatalogCategory.ToolsAndWeapons, CreativeCatalogTab.ArchitectureAndMachinery, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                0, CarryKindNone, 54, 54, HolsterSlotHandheldItem, MaterialIdCatalog.Steel, ItemIconArchetype.Adze, Ded,
                1.55f, 1, 1, 0, 12, 0, 20, "", "", 0, 0, 0.34f, 1.38f, 0.30f, -0.22f, 0.56f, 56f, -14f, 10f);

            Reg(InventoryItemKind.RopeAndPulley, "Halat & Ahşap Makara Çarkı (Palanga / Vinç Mekanizması)", "Rope and Pulley", "Makara", "Halat & Makara", "[T] Palanga / Vinç Kur",
                "Ahşap İskele Tepesine Palanga veya Döner Şantiye Vinci Kur", "halat makara palanga rope pulley",
                ItemCatalogCategory.ContainersAndLogistics, CreativeCatalogTab.ArchitectureAndMachinery, ItemCarryMode.Pocket, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                0, CarryKindNone, 30, 30, HolsterSlotHandheldItem, MaterialIdCatalog.OakWood, ItemIconArchetype.RopeAndPulley, Shr,
                4.50f, 2, 2, 0, 12, 0, 16, "", "", 0, 0, 0.26f, 1.50f);

            Reg(InventoryItemKind.ModularScaffoldingKit, "Yürünebilir Ahşap İskele Modülü (2×2×2m + İç Merdiven + Korkuluk)", "Modular Scaffolding Kit", "İskele", "Ahşap İskele Modülü", "[T] Cepheye Kur | [K] Sök",
                "[T] Dış Cepheye Kur (Platform + İç Merdiven + 0.95m Korkuluk | [K] Sök (%100 İade))", "iskele scaffolding cephe platform",
                ItemCatalogCategory.ContainersAndLogistics, CreativeCatalogTab.ArchitectureAndMachinery, ItemCarryMode.TwoHandStack, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                2, CarryKindFurnitureObj, 90, 90, HolsterSlotHandheldItem, MaterialIdCatalog.OakWood, ItemIconArchetype.ScaffoldingKit, Shr,
                65.00f, 0, 1, 0, 2, 4, 8, "", "", 0, 0, 0.28f, 1.48f);

            Reg(InventoryItemKind.PulleyCraneKit, "Makaralı Şantiye Vinci / Palanga (14.0 m Yığın Besleme)", "Pulley Crane Kit", "Vinç", "Şantiye Vinci", "[T] Vinç Kur (14m Menzil)",
                "[T] Şantiye Vinci Kur (14.0 m Otomatik Yığın Besleme & 250 kg Taş/Mermer Kaldırma)", "vinc palanga crane santiye",
                ItemCatalogCategory.StationsAndMachinery, CreativeCatalogTab.ArchitectureAndMachinery, ItemCarryMode.TwoHandStack, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                2, CarryKindFurnitureObj, 90, 90, HolsterSlotHandheldItem, MaterialIdCatalog.OakWood, ItemIconArchetype.PulleyCraneKit, Shr,
                140.00f, 0, 1, 0, 0, 2, 0, "", "", 0, 0, 0.28f, 1.48f);

            Reg(InventoryItemKind.DoorKit, "Menteşeli Ev Kapısı & İç Sürgü Kiti ([E] Aç/Kapa, [Shift+E] Kilitle)", "Door Kit", "EvKapı", "Ev Kapısı Kiti", "[T] Kasaya Tak | [E] Aç/Kapa",
                "[T] Kapı Kasasına Tak | [E] Aç/Kapa | [Shift+E] İç Sürgüyü Kilitle", "kapi door mentese surgu",
                ItemCatalogCategory.ArchitectureAndDoors, CreativeCatalogTab.ArchitectureAndMachinery, ItemCarryMode.TwoHandStack, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                1, CarryKindCompositeDoor, 62, 62, HolsterSlotHandheldItem, MaterialIdCatalog.OakWood, ItemIconArchetype.DoorKit, Shr,
                22.00f, 0, 1, 0, 4, 6, 8, "", "", 0, 0, 0.26f, 1.48f);

            Reg(InventoryItemKind.WindowKit, "Ahşap Kepenkli Pencere Kiti (Açıkken Ok/Görüş Geçirir, Kapsülü Tutar)", "Window Kit", "KepPnc", "Kepenkli Pencere Kiti", "[T] Pencere Kasasına Tak",
                "[T] Pencere Kasasına Tak | [E] Kepenk/Kanat Aç-Kapa (Kapsülü Tutar, Açıkken Ok Geçirir)", "pencere kepenk window",
                ItemCatalogCategory.ArchitectureAndDoors, CreativeCatalogTab.ArchitectureAndMachinery, ItemCarryMode.TwoHandStack, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                1, CarryKindCompositeDoor, 62, 62, HolsterSlotHandheldItem, MaterialIdCatalog.OakWood, ItemIconArchetype.WindowKit, Shr,
                12.00f, 0, 1, 0, 6, 8, 12, "", "", 0, 0, 0.26f, 1.48f);

            Reg(InventoryItemKind.StairKit, "Düz Ahşap Merdiven & Tırabzan Kiti (Zıplamadan 2. Kat Çıkışı)", "Legacy Stair Kit", "DüzMrd", "Eski Merdiven Kiti", "[T] Katlar Arası Merdiven",
                "[T] Katlar Arası Merdiven Kur (Üst Döşemede >= 1.95m StairwellTrimmerOpening Açın)", "merdiven stair kat",
                ItemCatalogCategory.ArchitectureAndDoors, CreativeCatalogTab.ArchitectureAndMachinery, ItemCarryMode.RemovedLegacyKit, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                2, CarryKindNone, 62, ArchNone, HolsterSlotRemovedKit, MaterialIdCatalog.OakWood, ItemIconArchetype.StairKit, ItemVisualPolicy.RemovedKit,
                0.00f, 0, 0, 0, 0, 0, 0, "", "", 0, 0, 0.22f, 1.0f);

            Reg(InventoryItemKind.FireplaceChimneyKit, "Taş/Tuğla Şömine Ocağı & Baca Şaftı Kiti (Yanmaz Taban + %100 Çekiş)", "Legacy Fireplace Kit", "Şömine", "Eski Şömine Kiti", "[T] Yanmaz Zemine Kur",
                "[T] Taş/Toprak Zemine Kur (Yanıcı Ahşaptan >= 1.20 m veya Taş Yangın Duvarı!)", "somine baca fireplace chimney",
                ItemCatalogCategory.ArchitectureAndDoors, CreativeCatalogTab.ArchitectureAndMachinery, ItemCarryMode.RemovedLegacyKit, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                2, CarryKindNone, 62, ArchNone, HolsterSlotRemovedKit, MaterialIdCatalog.Stone, ItemIconArchetype.FireplaceChimneyKit, ItemVisualPolicy.RemovedKit,
                0.00f, 0, 0, 0, 0, 0, 0, "", "", 0, 0, 0.22f, 1.0f);

            Reg(InventoryItemKind.InteriorFurnitureKit, "İç Mekân Mobilya Kiti (Masa, Bank, Sandık, Raf & Meşale Askısı)", "Interior Furniture Kit", "Mobilya", "İç Mekân Mobilya Kiti", "[T] İç Mekâna Yerleştir",
                "[T] İç Mekân Masa, Bank, 16-Yuva Sandık, Raf & Duvar Meşale Askısı Yerleştir", "mobilya masa yatak sandik furniture",
                ItemCatalogCategory.ArchitectureAndDoors, CreativeCatalogTab.ArchitectureAndMachinery, ItemCarryMode.TwoHandStack, ItemDropRule.WorldPhysicalItem, ItemSemanticFlags.None,
                2, CarryKindFurnitureObj, 62, 62, HolsterSlotHandheldItem, MaterialIdCatalog.OakWood, ItemIconArchetype.FurnitureKit, Shr,
                28.00f, 0, 1, 0, 3, 4, 8, "", "", 0, 0, 0.26f, 1.48f);
        }
    }
}
