#nullable enable
using System;
using Stratocraft.Core.Constants;

namespace Stratocraft.Core.Inventory
{
    /// <summary>
    /// 3B dunya ve elde tutma (first-person) esya gorsel fallback politikasi.
    /// </summary>
    public enum ItemVisualFallbackPolicy : byte
    {
        /// <summary>Diskte hazir .glb modeli tercih edilir; bulunamazsa yalnizca ilgili prosedurel arketip kullanilir.</summary>
        GlbPreferred = 0,

        /// <summary>Bu esyaya ozel prosedurel 3B model uretilir (henuz ayri .glb yok).</summary>
        DedicatedProcedural = 1,

        /// <summary>Ortak prosedurel 3B geometri ve malzeme/varyasyon ile cizilir.</summary>
        SharedProcedural = 2,

        /// <summary>Yalnizca gercek voksel insa blogu (VoxelBlock = 6) icin gecerlidir.</summary>
        VoxelBlockCube = 3,

        /// <summary>Kaldirilmis sihirli cep kiti (31, 90, 91).</summary>
        RemovedKit = 4
    }

    /// <summary>
    /// Tekil InventoryItemKind (1..147) icin tek gercek kaynak (Single Source of Truth) 3B gorsel katalog kaydi.
    /// Stratocraft.Core icinde saf C# olarak tutulur (0 B/kare GC Alloc, sifir Unity bagimliligi).
    /// </summary>
    public readonly struct ItemVisualCatalogEntry
    {
        public readonly ushort ItemKindId;
        public readonly string CanonicalName;
        public readonly string GlbFileName;
        public readonly string GlbSubfolder;
        public readonly byte TemplatePrimaryMatId;
        public readonly byte DefaultTargetMatId;
        public readonly byte FallbackArchetypeId;
        public readonly byte HolsterSlot;
        public readonly float HandMaxMeters;
        public readonly float HandGripPosX;
        public readonly float HandGripPosY;
        public readonly float HandGripPosZ;
        public readonly float HandGripRotX;
        public readonly float HandGripRotY;
        public readonly float HandGripRotZ;
        public readonly float WorldScaleMultiplier;
        public readonly ItemVisualFallbackPolicy FallbackPolicy;

        public ItemVisualCatalogEntry(
            ushort itemKindId,
            string canonicalName,
            string glbFileName,
            string glbSubfolder,
            byte templatePrimaryMatId,
            byte defaultTargetMatId,
            byte fallbackArchetypeId,
            byte holsterSlot,
            float handMaxMeters,
            float handGripPosX,
            float handGripPosY,
            float handGripPosZ,
            float handGripRotX,
            float handGripRotY,
            float handGripRotZ,
            float worldScaleMultiplier,
            ItemVisualFallbackPolicy fallbackPolicy)
        {
            ItemKindId = itemKindId;
            CanonicalName = canonicalName;
            GlbFileName = glbFileName;
            GlbSubfolder = glbSubfolder;
            TemplatePrimaryMatId = templatePrimaryMatId;
            DefaultTargetMatId = defaultTargetMatId;
            FallbackArchetypeId = fallbackArchetypeId;
            HolsterSlot = holsterSlot;
            HandMaxMeters = handMaxMeters;
            HandGripPosX = handGripPosX;
            HandGripPosY = handGripPosY;
            HandGripPosZ = handGripPosZ;
            HandGripRotX = handGripRotX;
            HandGripRotY = handGripRotY;
            HandGripRotZ = handGripRotZ;
            WorldScaleMultiplier = worldScaleMultiplier;
            FallbackPolicy = fallbackPolicy;
        }

        public bool IsValid => ItemKindId >= ItemVisualCatalogRegistry.MinItemKindId &&
                               ItemKindId <= ItemVisualCatalogRegistry.MaxItemKindId &&
                               !string.IsNullOrEmpty(CanonicalName);

        public bool HasGlb => !string.IsNullOrEmpty(GlbFileName) && !string.IsNullOrEmpty(GlbSubfolder);

        public bool IsRemovedKit => FallbackPolicy == ItemVisualFallbackPolicy.RemovedKit;

        public bool UsesArchitecturalBlockFallback =>
            FallbackArchetypeId == ItemVisualCatalogRegistry.ArchArchitecturalBlock;
    }

    /// <summary>
    /// BOLUM F — Tum InventoryItemKind (1..147) esyalari icin tek kaynak 3B dunya/el gorsel defteri.
    /// 5 kopuk hatti (SpawnPhysicalWorldItem, [Q] Drop, UpdateHeldVisuals, GetOrCreate3DMatMeshForSlot,
    /// ApplySelectedInventoryHotbarSlot) tek merkezde birlestirir.
    /// </summary>
    public static class ItemVisualCatalogRegistry
    {
        public const int MinItemKindId = 1;
        public const int MaxItemKindId = 173;

        // PhysicalItemArchetype sayisal sabitleri (Stratocraft.Core -> Stratocraft.Inventory dongusuz bagimlilik icin).
        public const byte ArchArchitecturalBlock = 0;
        public const byte ArchNaturalStick = 1;
        public const byte ArchSplitFirewood = 2;
        public const byte ArchLeafPile = 3;
        public const byte ArchPlantFiber = 4;
        public const byte ArchRoughStone = 5;
        public const byte ArchFlintStone = 6;
        public const byte ArchQuartzCrystalCluster = 7;
        public const byte ArchOreBearingRock = 8;
        public const byte ArchDirtClod = 9;
        public const byte ArchSandMound = 10;
        public const byte ArchClayLump = 11;
        public const byte ArchKnappedAxeHead = 12;
        public const byte ArchKnappedPickaxeHead = 13;
        public const byte ArchKnappedKnifeBlade = 14;
        public const byte ArchKnappedHammerHead = 15;
        public const byte ArchRawMeatCut = 16;
        public const byte ArchCookedMeatCut = 17;
        public const byte ArchBurntCharredMeat = 18;
        public const byte ArchWildBerryCluster = 19;
        public const byte ArchRawHideRoll = 20;
        public const byte ArchCharcoalChunk = 21;
        public const byte ArchRoastedCrackedOre = 22;
        public const byte ArchCrushedOreGravel = 23;
        public const byte ArchClayTuyerePipe = 24;
        public const byte ArchClayCruciblePot = 25;
        public const byte ArchLeatherBellows = 26;
        public const byte ArchIronBloomSponge = 27;
        public const byte ArchWroughtIronBar = 28;
        public const byte ArchSlagGlassShard = 29;
        public const byte ArchWoodenWheel = 30;
        public const byte ArchMetalIngotBar = 31;
        public const byte ArchToolPrimitiveAxe = 34;
        public const byte ArchToolPrimitivePickaxe = 35;
        public const byte ArchToolPrimitiveKnife = 36;
        public const byte ArchToolPrimitiveHammer = 37;
        public const byte ArchWindmillSailPanel = 44;
        public const byte ArchWildGrainBundle = 45;
        public const byte ArchMilledFlour = 46;
        public const byte ArchCrushedOrePowder = 47;
        public const byte ArchCrushedFluxPowder = 48;
        public const byte ArchWovenClothTunic = 49;
        public const byte ArchOiledLeatherWindbreaker = 50;
        public const byte ArchHeavyFurWinterParka = 51;
        public const byte ArchFurLinedWinterBoots = 52;
        public const byte ArchToolHandSaw = 53;
        public const byte ArchToolAdze = 54;
        public const byte ArchToolTrowel = 55;
        public const byte ArchWoodenWedgeStake = 56;
        public const byte ArchCobPlasterBall = 57;
        public const byte ArchLimePasteBucket = 58;
        public const byte ArchTimberPlankBoard = 59;
        public const byte ArchWattleWeavePanel = 60;
        public const byte ArchThatchRoofBundle = 61;
        public const byte ArchCarpentryKitCrate = 62;
        public const byte ArchWoodenDowelPegPin = 63;
        public const byte ArchWroughtIronNailPin = 64;
        public const byte ArchBentIronNailPin = 65;
        public const byte ArchAshlarBlockItem = 66;
        public const byte ArchFiredBrickItem = 67;
        public const byte ArchRoofTileItem = 68;
        public const byte ArchToolMasonChiselItem = 69;
        public const byte ArchToolChalkLineItem = 70;
        public const byte ArchToolPlumbAndLevelItem = 71;
        public const byte ArchMortarBucketItem = 72;
        public const byte ArchRammedEarthMixBucketItem = 73;
        public const byte ArchWoodenArchCenteringItem = 74;
        public const byte ArchFloorJoistIronStrapItem = 75;
        public const byte ArchPortlandCementBagItem = 76;
        public const byte ArchFreshConcreteBucketItem = 77;
        public const byte ArchSteelRebarBundleItem = 78;
        public const byte ArchTimberWedgeShoringPropItem = 79;
        public const byte ArchSteelAnchorBoltSetItem = 80;
        public const byte ArchSteelHBeamColumnItem = 81;
        public const byte ArchSteelGuyWireBraceItem = 82;
        public const byte ArchSteelXBraceAndDeckItem = 83;
        public const byte ArchIronTampingRodItem = 84;
        public const byte ArchBlacksmithBoxSpannerAndDriftPinItem = 85;
        public const byte ArchTimberFormworkBoardItem = 86;
        public const byte ArchSlidingEarthFormworkItem = 87;
        public const byte ArchCementClinkerItem = 88;
        public const byte ArchStructuralLogBeamItem = 89;
        public const byte ArchHeavySiteRigKitItem = 90;
        public const byte ArchWoodenFormworkMalletItem = 91;
        public const byte ArchResonanceCompactionStaffItem = 92;
        public const byte ArchQuarryFeatherAndWedgesItem = 93;
        public const byte ArchBrickHodCarrierItem = 94;
        public const byte ArchHaulerCarryHook = 95;
        public const byte ArchAdobeBrickItem = 96;
        public const byte ArchGreenBrickItem = 97;
        public const byte ArchGlassPaneItem = 98;
        public const byte ArchGrobetonLevelingBucketItem = 99;
        public const byte ArchRomanPozzolanaConcreteBucketItem = 100;
        public const byte ArchHydraulicResonanceConcreteBucketItem = 101;
        public const byte ArchIronTongsItem = 102;
        public const byte ArchWoodAshItem = 103;
        public const byte ArchBrickRubbleItem = 104;
        public const byte ArchToolSledgehammerItem = 105;
        public const byte ArchDemolitionChargeTntItem = 106;
        public const byte ArchSteamRockDrillItem = 107;
        public const byte ArchCoalChunkItem = 108;
        public const byte ArchSteelIngotItem = 109;
        public const byte ArchForgedIronPlateItem = 110;
        public const byte ArchMachinedShaftAxleItem = 111;
        public const byte ArchRivetFastenerSetItem = 112;
        public const byte ArchGearWheelItem = 113;
        public const byte ArchSteamPistonItem = 114;
        public const byte ArchPressureSafetyValveItem = 115;
        public const byte ArchMechanicalRelayCoilItem = 116;
        public const byte ArchSteamBoilerItem = 117;
        public const byte ArchSteamEngineBlockItem = 118;
        public const byte ArchTrackedChassisKitItem = 119;
        public const byte ArchExcavatorBoomAndBucketItem = 120;
        public const byte ArchSteamExcavatorKitItem = 121;
        public const byte ArchSteamTowerCraneKitItem = 122;
        public const byte ArchSteamConcretePumpKitItem = 123;
        public const byte ArchRopeSiteHoistKitItem = 124;
        public const byte ArchDryingRuneStoneItem = 125;
        public const byte ArchFlameTimeRuneStoneItem = 126;
        public const byte ArchCoolingRuneStoneItem = 127;
        public const byte ArchBoilerRepairPatchKitItem = 128;
        public const byte ArchLatheAndAnvilStationItem = 129;
        public const byte ArchMechanicalAssemblyBenchItem = 130;
        public const byte ArchHeavyMachineryYardBayItem = 131;
        public const byte ArchCopperWireSpoolItem = 132;
        public const byte ArchNone = 255;

        public const byte HolsterSlotEmpty = 0;
        public const byte HolsterSlotSword = 1;
        public const byte HolsterSlotPickaxe = 2;
        public const byte HolsterSlotAxe = 3;
        public const byte HolsterSlotBlock = 4;
        public const byte HolsterSlotMicroChisel = 5;
        public const byte HolsterSlotFluidContainer = 6;
        public const byte HolsterSlotHandheldItem = 7;
        public const byte HolsterSlotConsumableOrScroll = 8;
        public const byte HolsterSlotArmor = 9;
        public const byte HolsterSlotCampfire = 10;
        public const byte HolsterSlotRemovedKit = 11;

        public static readonly ItemVisualCatalogEntry EmptyEntry = default;

        private static readonly ItemVisualCatalogEntry[] s_Entries = BuildCatalogTable();

        public static bool TryGetEntry(int itemKindId, out ItemVisualCatalogEntry entry)
        {
            if (itemKindId >= MinItemKindId && itemKindId <= MaxItemKindId)
            {
                entry = s_Entries[itemKindId];
                return entry.IsValid;
            }
            entry = default;
            return false;
        }

        public static ref readonly ItemVisualCatalogEntry GetEntryRef(int itemKindId)
        {
            if (itemKindId >= MinItemKindId && itemKindId <= MaxItemKindId)
            {
                return ref s_Entries[itemKindId];
            }
            return ref EmptyEntry;
        }

        public static byte ResolveHolsterSlot(int itemKindId)
        {
            if (itemKindId >= MinItemKindId && itemKindId <= MaxItemKindId)
            {
                byte slot = s_Entries[itemKindId].HolsterSlot;
                if (slot != 0) return slot;
            }
            return HolsterSlotEmpty;
        }

        public static bool IsRemovedKit(int itemKindId)
        {
            return itemKindId >= MinItemKindId &&
                   itemKindId <= MaxItemKindId &&
                   s_Entries[itemKindId].IsRemovedKit;
        }

        public static string ResolveRelativeGlbPath(in ItemVisualCatalogEntry entry)
        {
            if (!entry.HasGlb) return string.Empty;
            return $"Assets/Art/Generated/{entry.GlbSubfolder}/{entry.GlbFileName}";
        }

        /// <summary>
        /// Esya turu + SubId varyasyonuna gore (ilkel tas alet, dolu/bos matara/kova, iksir, zirh katmani,
        /// parsomen muhru, isitilmis cevher/sunger demir) gercek .glb dosya adini ve Color32 remap bilgisini dondurur.
        /// </summary>
        public static bool TryResolveItemGlb(
            int itemKindId,
            byte subId,
            out string glbFileName,
            out string glbSubfolder,
            out byte templatePrimaryMatId,
            out byte targetPrimaryMatId,
            out byte thermalTempByte)
        {
            glbFileName = string.Empty;
            glbSubfolder = string.Empty;
            templatePrimaryMatId = 0;
            targetPrimaryMatId = 0;
            thermalTempByte = 0;

            if (itemKindId < MinItemKindId || itemKindId > MaxItemKindId) return false;
            ref readonly ItemVisualCatalogEntry entry = ref s_Entries[itemKindId];
            if (!entry.IsValid) return false;

            // Alt-varyasyonda prosedurel modele gecen ozel durumlar
            if (itemKindId == 2 && subId == 1) return false; // Ilkel tas kazma (prosedurel KnapMask64)
            if (itemKindId == 106 && subId == 1) return false; // Cimento klinkeri
            if (itemKindId == 92 && subId >= 20 && subId <= 25) return false; // Meteoroloji aletleri

            // SubId'ye gore farkli .glb secilen ozel durumlar
            if (itemKindId == 1 && subId == 1) // Ilkel cakmaktasi bicak
            {
                glbFileName = "item_tool_primitive_knife.glb";
                glbSubfolder = "Items";
                templatePrimaryMatId = MaterialIdCatalog.Basalt;
                targetPrimaryMatId = MaterialIdCatalog.Basalt;
                return true;
            }
            if (itemKindId == 3 && subId == 1) // Ilkel cakmaktasi balta
            {
                glbFileName = "item_tool_primitive_axe.glb";
                glbSubfolder = "Items";
                templatePrimaryMatId = MaterialIdCatalog.Basalt;
                targetPrimaryMatId = MaterialIdCatalog.Basalt;
                return true;
            }

            if (!entry.HasGlb) return false;

            glbFileName = entry.GlbFileName;
            glbSubfolder = entry.GlbSubfolder;
            templatePrimaryMatId = entry.TemplatePrimaryMatId;
            targetPrimaryMatId = entry.DefaultTargetMatId;

            switch (itemKindId)
            {
                case 5: // ToolFluidFlask
                case 22: // FoodCleanWater
                {
                    bool isWater = itemKindId == 22 || subId == 1;
                    bool isLava = itemKindId == 5 && subId == 2;
                    bool isSaltWater = itemKindId == 5 && subId == 3;
                    targetPrimaryMatId = isLava
                        ? MaterialIdCatalog.MagmaBlock
                        : (isSaltWater
                            ? MaterialIdCatalog.FiniteWaterSurface
                            : (isWater ? MaterialIdCatalog.AstralOre : MaterialIdCatalog.Marble));
                    thermalTempByte = isLava ? (byte)230 : (byte)0;
                    return true;
                }
                case 24: // ToolFluidBucket
                {
                    bool isWater = subId == 1;
                    bool isLava = subId == 2;
                    bool isSaltWater = subId == 3;
                    targetPrimaryMatId = isLava
                        ? MaterialIdCatalog.MagmaBlock
                        : (isSaltWater
                            ? MaterialIdCatalog.FiniteWaterSurface
                            : (isWater ? MaterialIdCatalog.AstralOre : MaterialIdCatalog.OakWood));
                    thermalTempByte = isLava ? (byte)230 : (byte)0;
                    return true;
                }
                case 17: // PotionHealth
                    targetPrimaryMatId = MaterialIdCatalog.RubyGem;
                    thermalTempByte = 35;
                    return true;
                case 18: // PotionStamina
                    targetPrimaryMatId = MaterialIdCatalog.GlowingMoss;
                    thermalTempByte = 35;
                    return true;
                case 13: // ArmorHelmet
                case 14: // ArmorChestplate
                case 15: // ArmorVambrace
                case 16: // ArmorGreaves
                {
                    byte tier = subId == 0 ? (byte)4 : subId;
                    int layer = tier == 1 ? 1 : (tier <= 3 ? 2 : 3);
                    glbFileName = ResolveArmorGlbFileName(itemKindId - 13, layer);
                    glbSubfolder = "Armors_15Piece";
                    templatePrimaryMatId = 0;
                    targetPrimaryMatId = 0;
                    return true;
                }
                case 62: // ScrollMartialStance
                {
                    targetPrimaryMatId = (subId & 3) switch
                    {
                        1 => MaterialIdCatalog.RubyGem,      // Iaido_QuickDraw
                        2 => MaterialIdCatalog.MithrilOre,   // Fencing_Punta
                        3 => MaterialIdCatalog.CopperOre,    // TwoHand_Juggernaut
                        _ => MaterialIdCatalog.AstralOre     // HighGuard_VomTag
                    };
                    thermalTempByte = 15;
                    return true;
                }
                case 7: // OreChunk
                    if (subId == MaterialIdCatalog.QuartzGem)
                    {
                        glbFileName = "item_quartz_cluster.glb";
                        glbSubfolder = "Items";
                        templatePrimaryMatId = MaterialIdCatalog.QuartzGem;
                        targetPrimaryMatId = MaterialIdCatalog.QuartzGem;
                        return true;
                    }
                    if (subId != 0) targetPrimaryMatId = subId;
                    return true;
                case 8: // MetalIngot
                    targetPrimaryMatId = subId switch
                    {
                        1 => MaterialIdCatalog.Bronze,
                        2 => MaterialIdCatalog.Steel,
                        3 => MaterialIdCatalog.MithrilOre,
                        _ => subId != 0 ? subId : MaterialIdCatalog.Steel
                    };
                    return true;
                case 9: // RoughStoneChunk
                case 11: // SplitFirewood
                case 12: // Stick
                case 63: // LogDebarked
                case 69: // LimestoneChunk
                    if (subId != 0) targetPrimaryMatId = subId;
                    return true;
                case 41: // RoastedOreChunk
                    if (subId != 0) targetPrimaryMatId = subId;
                    thermalTempByte = 35;
                    return true;
                case 46: // IronBloomSponge
                    targetPrimaryMatId = MaterialIdCatalog.IronOre;
                    thermalTempByte = 205;
                    return true;
                case 20: // FoodCookedMeat
                    targetPrimaryMatId = MaterialIdCatalog.LeatherPadding;
                    return true;
                case 37: // FoodRawMeat
                    targetPrimaryMatId = MaterialIdCatalog.RubyGem;
                    return true;
                case 38: // FoodBurntMeat
                    targetPrimaryMatId = MaterialIdCatalog.Coal;
                    return true;
                case 48: // SlagShard
                    targetPrimaryMatId = MaterialIdCatalog.NaturalObsidian;
                    return true;
                case 107: // FreshConcreteBucket
                case 127: // GrobetonLevelingBucket
                case 128: // RomanPozzolanaConcreteBucket
                case 129: // HydraulicResonanceConcreteBucket
                    if (subId != 0 && subId != 1) targetPrimaryMatId = subId;
                    return true;
                default:
                    return true;
            }
        }

        private static string ResolveArmorGlbFileName(int zoneIndex, int layer)
        {
            return zoneIndex switch
            {
                0 => layer switch
                {
                    1 => "armor_slot_head_layer1_padded.glb",
                    2 => "armor_slot_head_layer2_mail.glb",
                    _ => "armor_slot_head_layer3_plate.glb"
                },
                1 => layer switch
                {
                    1 => "armor_slot_torso_layer1_gambeson.glb",
                    2 => "armor_slot_torso_layer2_hauberk.glb",
                    _ => "armor_slot_torso_layer3_cuirass.glb"
                },
                2 => layer switch
                {
                    1 => "armor_slot_arms_layer1_sleeve.glb",
                    2 => "armor_slot_arms_layer2_vambrace_mail.glb",
                    _ => "armor_slot_arms_layer3_pauldron_plate.glb"
                },
                _ => layer switch
                {
                    1 => "armor_slot_legs_layer1_chausses_cloth.glb",
                    2 => "armor_slot_legs_layer2_chausses_mail.glb",
                    _ => "armor_slot_legs_layer3_greaves_plate.glb"
                }
            };
        }

        private static ItemVisualCatalogEntry[] BuildCatalogTable()
        {
            var t = new ItemVisualCatalogEntry[MaxItemKindId + 1];

            void Glb(
                ushort id,
                string name,
                string glbFile,
                string subfolder,
                byte fallbackArch,
                byte holsterSlot,
                byte templateMat = 0,
                byte defaultTargetMat = 0,
                float handMaxM = 0.24f,
                float worldScale = 1.48f,
                float gx = 0.30f, float gy = -0.22f, float gz = 0.54f,
                float rx = 14f, float ry = 24f, float rz = -6f)
            {
                t[id] = new ItemVisualCatalogEntry(
                    id, name, glbFile, subfolder, templateMat, defaultTargetMat,
                    fallbackArch, holsterSlot, handMaxM, gx, gy, gz, rx, ry, rz, worldScale,
                    ItemVisualFallbackPolicy.GlbPreferred);
            }

            void Proc(
                ushort id,
                string name,
                byte fallbackArch,
                byte holsterSlot,
                bool dedicated,
                float handMaxM = 0.22f,
                float worldScale = 1.48f,
                float gx = 0.31f, float gy = -0.21f, float gz = 0.54f,
                float rx = 14f, float ry = 28f, float rz = -6f)
            {
                t[id] = new ItemVisualCatalogEntry(
                    id, name, string.Empty, string.Empty, 0, 0,
                    fallbackArch, holsterSlot, handMaxM, gx, gy, gz, rx, ry, rz, worldScale,
                    dedicated ? ItemVisualFallbackPolicy.DedicatedProcedural : ItemVisualFallbackPolicy.SharedProcedural);
            }

            // --- 1..25: Silahlar, Ana Aletler, Voksel Blok, Zirhlar, Iksirler, Yiyecekler, Kaplar ---
            Glb(1,  "WeaponSword",          "weapon_longsword.glb",               "Weapons",            ArchToolPrimitiveKnife,  HolsterSlotSword,            0, 0, 0.90f, 3.20f);
            Glb(2,  "ToolPickaxe",          "tool_pickaxe_iron.glb",              "Weapons_Modular",    ArchToolPrimitivePickaxe,HolsterSlotPickaxe,          0, 0, 0.72f, 3.20f);
            Glb(3,  "ToolAxe",              "item_tool_axe_iron.glb",             "Items",              ArchToolPrimitiveAxe,    HolsterSlotAxe,              0, 0, 0.68f, 3.20f);
            Glb(4,  "ToolMicroChisel",      "item_tool_micro_chisel.glb",         "Items",              ArchToolMasonChiselItem, HolsterSlotMicroChisel,      0, 0, 0.26f, 2.80f);
            Glb(5,  "ToolFluidFlask",       "item_fluid_flask.glb",               "Items",              ArchNone,                HolsterSlotFluidContainer,   MaterialIdCatalog.AstralOre, MaterialIdCatalog.Marble, 0.19f, 2.80f);
            t[6] = new ItemVisualCatalogEntry(
                6, "VoxelBlock", string.Empty, string.Empty, 0, 0,
                ArchArchitecturalBlock, HolsterSlotBlock, 0.18f, 0.32f, -0.22f, 0.54f, 14f, 32f, -8f, 1.15f,
                ItemVisualFallbackPolicy.VoxelBlockCube);
            Glb(7,  "OreChunk",             "item_ore_chunk.glb",                 "Items",              ArchOreBearingRock,      HolsterSlotHandheldItem,     MaterialIdCatalog.CopperOre, MaterialIdCatalog.CopperOre, 0.21f, 1.68f);
            Glb(8,  "MetalIngot",           "item_metal_ingot.glb",               "Items",              ArchMetalIngotBar,       HolsterSlotBlock,            MaterialIdCatalog.Steel, MaterialIdCatalog.Steel, 0.21f, 1.68f);
            Glb(9,  "RoughStoneChunk",      "item_rough_stone.glb",               "Items",              ArchRoughStone,          HolsterSlotHandheldItem,     MaterialIdCatalog.Stone, MaterialIdCatalog.Stone, 0.21f, 1.82f);
            Proc(10,"LooseDirtClod",                                                                    ArchDirtClod,            HolsterSlotHandheldItem,     dedicated: false, 0.21f, 1.82f);
            Glb(11, "SplitFirewood",        "item_split_firewood.glb",            "Items",              ArchSplitFirewood,       HolsterSlotHandheldItem,     MaterialIdCatalog.OakWood, MaterialIdCatalog.OakWood, 0.24f, 1.50f);
            Glb(12, "Stick",                "item_natural_stick.glb",             "Items",              ArchNaturalStick,        HolsterSlotHandheldItem,     MaterialIdCatalog.OakWood, MaterialIdCatalog.OakWood, 0.34f, 1.50f, 0.30f, -0.22f, 0.56f, 58f, -14f, 10f);
            Glb(13, "ArmorHelmet",          "armor_slot_head_layer3_plate.glb",   "Armors_15Piece",     ArchNone,                HolsterSlotArmor,            0, 0, 0.22f, 2.80f);
            Glb(14, "ArmorChestplate",      "armor_slot_torso_layer3_cuirass.glb","Armors_15Piece",     ArchNone,                HolsterSlotArmor,            0, 0, 0.24f, 2.80f);
            Glb(15, "ArmorVambrace",        "armor_slot_arms_layer2_vambrace_mail.glb","Armors_15Piece",ArchNone,                HolsterSlotArmor,            0, 0, 0.22f, 2.80f);
            Glb(16, "ArmorGreaves",         "armor_slot_legs_layer3_greaves_plate.glb","Armors_15Piece",ArchNone,                HolsterSlotArmor,            0, 0, 0.22f, 2.80f);
            Glb(17, "PotionHealth",         "item_potion_bottle.glb",             "Items",              ArchNone,                HolsterSlotConsumableOrScroll, MaterialIdCatalog.RubyGem, MaterialIdCatalog.RubyGem, 0.17f, 2.80f);
            Glb(18, "PotionStamina",        "item_potion_bottle.glb",             "Items",              ArchNone,                HolsterSlotConsumableOrScroll, MaterialIdCatalog.RubyGem, MaterialIdCatalog.GlowingMoss, 0.17f, 2.80f);
            Glb(19, "MedicalBandage",       "item_medical_bandage.glb",           "Items",              ArchNone,                HolsterSlotConsumableOrScroll, 0, 0, 0.14f, 2.80f);
            Glb(20, "FoodCookedMeat",       "item_meat_cut.glb",                  "Items",              ArchCookedMeatCut,       HolsterSlotConsumableOrScroll, MaterialIdCatalog.RubyGem, MaterialIdCatalog.LeatherPadding, 0.20f, 1.68f);
            Glb(21, "FoodWildBerries",      "item_wild_berries.glb",              "Items",              ArchWildBerryCluster,    HolsterSlotConsumableOrScroll, MaterialIdCatalog.RedDiamondGem, MaterialIdCatalog.RedDiamondGem, 0.18f, 1.82f);
            Glb(22, "FoodCleanWater",       "item_fluid_flask.glb",               "Items",              ArchNone,                HolsterSlotConsumableOrScroll, MaterialIdCatalog.AstralOre, MaterialIdCatalog.AstralOre, 0.19f, 2.80f);
            Glb(23, "PlaceableCampfire",    "item_torch_campfire.glb",            "Items",              ArchNone,                HolsterSlotCampfire,         0, 0, 0.34f, 2.80f);
            Glb(24, "ToolFluidBucket",      "item_fluid_bucket.glb",              "Items",              ArchNone,                HolsterSlotFluidContainer,   MaterialIdCatalog.AstralOre, MaterialIdCatalog.OakWood, 0.23f, 2.80f);
            Glb(25, "ToolFluidCauldron",    "item_fluid_cauldron.glb",            "Items",              ArchNone,                HolsterSlotFluidContainer,   0, 0, 0.25f, 2.80f);

            // --- 26..62: Ilkel Uretim, Metalurji, Kis Giysileri, Kılıç Arketipleri & Parsomen ---
            Glb(26, "FlintStone",           "item_flint_stone.glb",               "Items",              ArchFlintStone,          HolsterSlotHandheldItem,     MaterialIdCatalog.Basalt, MaterialIdCatalog.Basalt, 0.18f, 1.82f);
            Proc(27,"PlantFiber",                                                                       ArchPlantFiber,          HolsterSlotHandheldItem,     dedicated: true, 0.20f, 1.82f);
            Proc(28,"KnappedAxeHead",                                                                   ArchKnappedAxeHead,      HolsterSlotHandheldItem,     dedicated: true, 0.20f, 1.68f);
            Proc(29,"KnappedPickaxeHead",                                                               ArchKnappedPickaxeHead,  HolsterSlotHandheldItem,     dedicated: true, 0.20f, 1.68f);
            Proc(30,"KnappedKnifeBlade",                                                                ArchKnappedKnifeBlade,   HolsterSlotHandheldItem,     dedicated: true, 0.20f, 1.68f);
            t[31] = new ItemVisualCatalogEntry(
                31, "PlaceableStoneKiln", string.Empty, string.Empty, 0, 0,
                ArchNone, HolsterSlotRemovedKit, 0.18f, 0.32f, -0.22f, 0.54f, 14f, 32f, -8f, 1.0f,
                ItemVisualFallbackPolicy.RemovedKit);
            Proc(32,"LeafPile",                                                                         ArchLeafPile,            HolsterSlotHandheldItem,     dedicated: true, 0.21f, 1.82f);
            Proc(33,"ClayLump",                                                                         ArchClayLump,            HolsterSlotHandheldItem,     dedicated: false, 0.21f, 1.82f);
            Proc(34,"SandPile",                                                                         ArchSandMound,           HolsterSlotHandheldItem,     dedicated: false, 0.21f, 1.82f);
            Proc(35,"KnappedHammerHead",                                                                ArchKnappedHammerHead,   HolsterSlotHandheldItem,     dedicated: true, 0.20f, 1.68f);
            Glb(36, "ToolStoneHammer",      "item_tool_stone_hammer.glb",         "Items",              ArchToolPrimitiveHammer, HolsterSlotHandheldItem,     MaterialIdCatalog.Cobblestone, MaterialIdCatalog.Cobblestone, 0.34f, 1.38f, 0.30f, -0.22f, 0.56f, 58f, -14f, 10f);
            Glb(37, "FoodRawMeat",          "item_meat_cut.glb",                  "Items",              ArchRawMeatCut,          HolsterSlotHandheldItem,     MaterialIdCatalog.RubyGem, MaterialIdCatalog.RubyGem, 0.20f, 1.68f);
            Glb(38, "FoodBurntMeat",        "item_meat_cut.glb",                  "Items",              ArchBurntCharredMeat,    HolsterSlotHandheldItem,     MaterialIdCatalog.RubyGem, MaterialIdCatalog.Coal, 0.18f, 1.68f);
            Proc(39,"RawHide",                                                                          ArchRawHideRoll,         HolsterSlotHandheldItem,     dedicated: true, 0.22f, 1.68f);
            Proc(40,"CharcoalChunk",                                                                    ArchCharcoalChunk,       HolsterSlotHandheldItem,     dedicated: true, 0.20f, 1.82f);
            Glb(41, "RoastedOreChunk",      "item_ore_chunk.glb",                 "Items",              ArchRoastedCrackedOre,   HolsterSlotHandheldItem,     MaterialIdCatalog.CopperOre, MaterialIdCatalog.IronOre, 0.21f, 1.68f);
            Proc(42,"CrushedOrePowder",                                                                 ArchCrushedOreGravel,    HolsterSlotHandheldItem,     dedicated: false, 0.20f, 1.82f);
            Proc(43,"ClayTuyerePipe",                                                                   ArchClayTuyerePipe,      HolsterSlotHandheldItem,     dedicated: true, 0.26f, 1.68f, 0.30f, -0.22f, 0.56f, 58f, -14f, 10f);
            Glb(44, "LeatherBellows",       "item_leather_bellows.glb",           "Items",              ArchLeatherBellows,      HolsterSlotHandheldItem,     MaterialIdCatalog.LeatherPadding, MaterialIdCatalog.LeatherPadding, 0.26f, 1.50f);
            Glb(45, "ClayCruciblePot",      "item_clay_crucible.glb",             "Items",              ArchClayCruciblePot,     HolsterSlotHandheldItem,     MaterialIdCatalog.Clay, MaterialIdCatalog.Clay, 0.22f, 1.68f);
            Glb(46, "IronBloomSponge",      "item_ore_chunk.glb",                 "Items",              ArchIronBloomSponge,     HolsterSlotHandheldItem,     MaterialIdCatalog.CopperOre, MaterialIdCatalog.IronOre, 0.21f, 1.68f);
            Glb(47, "WroughtIronBar",       "item_metal_ingot.glb",               "Items",              ArchWroughtIronBar,      HolsterSlotHandheldItem,     MaterialIdCatalog.Steel, MaterialIdCatalog.Steel, 0.22f, 1.68f);
            Glb(48, "SlagShard",            "item_flint_stone.glb",               "Items",              ArchSlagGlassShard,      HolsterSlotHandheldItem,     MaterialIdCatalog.Basalt, MaterialIdCatalog.NaturalObsidian, 0.19f, 1.82f);
            Proc(49,"WoodenWheel",                                                                      ArchWoodenWheel,         HolsterSlotHandheldItem,     dedicated: false, 0.28f, 1.50f);
            Glb(50, "ResonanceCrystal",     "item_quartz_cluster.glb",            "Items",              ArchQuartzCrystalCluster,HolsterSlotHandheldItem,     MaterialIdCatalog.QuartzGem, MaterialIdCatalog.QuartzGem, 0.21f, 1.68f);
            Proc(51,"WindmillSailPanel",                                                                ArchWindmillSailPanel,   HolsterSlotHandheldItem,     dedicated: true, 0.30f, 1.48f);
            Proc(52,"WildGrainBundle",                                                                  ArchWildGrainBundle,     HolsterSlotHandheldItem,     dedicated: true, 0.24f, 1.48f);
            Proc(53,"MilledFlour",                                                                      ArchMilledFlour,         HolsterSlotHandheldItem,     dedicated: false, 0.21f, 1.48f);
            Proc(54,"CrushedFluxPowder",                                                                ArchCrushedFluxPowder,   HolsterSlotHandheldItem,     dedicated: false, 0.21f, 1.48f);
            Proc(55,"WovenClothTunic",                                                                  ArchWovenClothTunic,     HolsterSlotArmor,            dedicated: false, 0.24f, 1.48f);
            Proc(56,"OiledLeatherWindbreaker",                                                          ArchOiledLeatherWindbreaker, HolsterSlotArmor,        dedicated: false, 0.24f, 1.48f);
            Proc(57,"HeavyFurWinterParka",                                                              ArchHeavyFurWinterParka, HolsterSlotArmor,            dedicated: false, 0.26f, 1.48f);
            Proc(58,"FurLinedWinterBoots",                                                              ArchFurLinedWinterBoots, HolsterSlotArmor,            dedicated: true, 0.22f, 1.48f);
            Glb(59, "WeaponKatana",         "weapon_katana.glb",                  "Weapons",            ArchNone,                HolsterSlotSword,            0, 0, 0.92f, 3.20f);
            Glb(60, "WeaponGreatsword",     "weapon_zweihander.glb",              "Weapons",            ArchNone,                HolsterSlotSword,            0, 0, 1.15f, 3.20f);
            Glb(61, "WeaponRapier",         "weapon_rapier.glb",                  "Weapons",            ArchNone,                HolsterSlotSword,            0, 0, 0.92f, 3.20f);
            Glb(62, "ScrollMartialStance",  "item_martial_scroll.glb",            "Items",              ArchNone,                HolsterSlotConsumableOrScroll, MaterialIdCatalog.RubyGem, MaterialIdCatalog.AstralOre, 0.24f, 2.80f, 0.29f, -0.20f, 0.52f, 28f, -22f, 68f);

            // --- 63..92: Insaat Hammaddeleri, Baglayicilar, Aletler ve Kitler ---
            Proc(63,"LogDebarked",                                                                      ArchStructuralLogBeamItem, HolsterSlotHandheldItem,   dedicated: false, 0.34f, 1.48f);
            Proc(64,"TimberPlank",                                                                      ArchTimberPlankBoard,    HolsterSlotHandheldItem,     dedicated: false, 0.30f, 1.48f);
            Proc(65,"TimberBeam",                                                                       ArchStructuralLogBeamItem, HolsterSlotHandheldItem,   dedicated: false, 0.34f, 1.48f);
            Proc(66,"WattlePanel",                                                                      ArchWattleWeavePanel,    HolsterSlotHandheldItem,     dedicated: true, 0.30f, 1.48f);
            Proc(67,"AdobeBrick",                                                                       ArchAdobeBrickItem,      HolsterSlotHandheldItem,     dedicated: true, 0.22f, 1.26f);
            Proc(68,"ChinkingMossClay",                                                                 ArchClayLump,            HolsterSlotHandheldItem,     dedicated: false, 0.21f, 1.82f);
            Glb(69, "LimestoneChunk",       "item_rough_stone.glb",               "Items",              ArchRoughStone,          HolsterSlotHandheldItem,     MaterialIdCatalog.Stone, MaterialIdCatalog.Limestone, 0.21f, 1.82f);
            Proc(70,"QuicklimePowder",                                                                  ArchLimePasteBucket,     HolsterSlotHandheldItem,     dedicated: false, 0.23f, 1.48f);
            Proc(71,"SlakedLimePaste",                                                                  ArchLimePasteBucket,     HolsterSlotHandheldItem,     dedicated: false, 0.23f, 1.48f);
            Proc(72,"MortarBucket",                                                                     ArchMortarBucketItem,    HolsterSlotHandheldItem,     dedicated: true, 0.24f, 1.48f);
            Proc(73,"AshlarBlock",                                                                      ArchAshlarBlockItem,     HolsterSlotHandheldItem,     dedicated: true, 0.24f, 1.15f);
            Proc(74,"FiredBrick",                                                                       ArchFiredBrickItem,      HolsterSlotHandheldItem,     dedicated: true, 0.22f, 1.26f);
            Proc(75,"RoofTile",                                                                         ArchRoofTileItem,        HolsterSlotHandheldItem,     dedicated: true, 0.24f, 1.22f);
            Glb(76, "IronHardware",         "IronHingeHardware.glb",              "Items",              ArchWroughtIronBar,      HolsterSlotHandheldItem,     0, 0, 0.20f, 1.48f);
            Proc(77,"GlassPane",                                                                        ArchGlassPaneItem,       HolsterSlotHandheldItem,     dedicated: true, 0.25f, 1.25f);
            Proc(78,"ThatchBundle",                                                                     ArchThatchRoofBundle,    HolsterSlotHandheldItem,     dedicated: true, 0.26f, 1.48f);
            Proc(79,"WoodShingle",                                                                      ArchTimberPlankBoard,    HolsterSlotHandheldItem,     dedicated: false, 0.22f, 1.48f);
            Proc(80,"ToolTrowel",                                                                       ArchToolTrowel,          HolsterSlotHandheldItem,     dedicated: true, 0.26f, 1.38f, 0.30f, -0.22f, 0.56f, 52f, -14f, 10f);
            Proc(81,"ToolChalkLine",                                                                    ArchToolChalkLineItem,   HolsterSlotHandheldItem,     dedicated: true, 0.22f, 1.38f);
            Proc(82,"ToolHandSaw",                                                                      ArchToolHandSaw,         HolsterSlotHandheldItem,     dedicated: true, 0.34f, 1.38f, 0.30f, -0.22f, 0.56f, 52f, -14f, 10f);
            Proc(83,"ToolMasonChisel",                                                                  ArchToolMasonChiselItem, HolsterSlotHandheldItem,     dedicated: true, 0.26f, 1.38f, 0.30f, -0.22f, 0.56f, 56f, -14f, 10f);
            Proc(84,"ToolAdze",                                                                         ArchToolAdze,            HolsterSlotHandheldItem,     dedicated: true, 0.34f, 1.38f, 0.30f, -0.22f, 0.56f, 56f, -14f, 10f);
            Proc(85,"RopeAndPulley",                                                                    ArchWoodenWheel,         HolsterSlotHandheldItem,     dedicated: false, 0.26f, 1.50f);
            Proc(86,"ModularScaffoldingKit",                                                            ArchHeavySiteRigKitItem, HolsterSlotHandheldItem,     dedicated: false, 0.28f, 1.48f);
            Proc(87,"PulleyCraneKit",                                                                   ArchHeavySiteRigKitItem, HolsterSlotHandheldItem,     dedicated: false, 0.28f, 1.48f);
            Proc(88,"DoorKit",                                                                          ArchCarpentryKitCrate,   HolsterSlotHandheldItem,     dedicated: false, 0.26f, 1.48f);
            Proc(89,"WindowKit",                                                                        ArchCarpentryKitCrate,   HolsterSlotHandheldItem,     dedicated: false, 0.26f, 1.48f);
            t[90] = new ItemVisualCatalogEntry(
                90, "StairKit", string.Empty, string.Empty, 0, 0,
                ArchNone, HolsterSlotRemovedKit, 0.22f, 0.31f, -0.21f, 0.54f, 14f, 28f, -6f, 1.0f,
                ItemVisualFallbackPolicy.RemovedKit);
            t[91] = new ItemVisualCatalogEntry(
                91, "FireplaceChimneyKit", string.Empty, string.Empty, 0, 0,
                ArchNone, HolsterSlotRemovedKit, 0.22f, 0.31f, -0.21f, 0.54f, 14f, 28f, -6f, 1.0f,
                ItemVisualFallbackPolicy.RemovedKit);
            Proc(92,"InteriorFurnitureKit",                                                             ArchCarpentryKitCrate,   HolsterSlotHandheldItem,     dedicated: false, 0.26f, 1.48f);

            // --- 93..118: 9-Ekol Aletler, Kalip/Donati, Betonarme ve Celik ---
            // Hazir GLB baglandi: item_tool_shovel_spade.glb (eskiden kazma modeline gidiyordu!)
            Glb(93, "ToolShovel",           "item_tool_shovel_spade.glb",         "Items",              ArchToolPrimitivePickaxe,HolsterSlotHandheldItem,     0, 0, 0.42f, 1.38f, 0.30f, -0.22f, 0.56f, 58f, -14f, 10f);
            Proc(94,"ToolEarthTamper",                                                                  ArchToolPrimitiveHammer, HolsterSlotHandheldItem,     dedicated: false, 0.38f, 1.38f, 0.30f, -0.22f, 0.56f, 58f, -14f, 10f);
            Proc(95,"ToolPlumbAndLevel",                                                                ArchToolPlumbAndLevelItem, HolsterSlotHandheldItem,   dedicated: true, 0.28f, 1.38f);
            Proc(96,"WoodenStake",                                                                      ArchWoodenWedgeStake,    HolsterSlotHandheldItem,     dedicated: true, 0.26f, 1.48f);
            Proc(97,"WoodenDowelPeg",                                                                   ArchWoodenDowelPegPin,   HolsterSlotHandheldItem,     dedicated: true, 0.16f, 1.48f);
            Proc(98,"TemporaryWoodBrace",                                                               ArchStructuralLogBeamItem, HolsterSlotHandheldItem,   dedicated: false, 0.34f, 1.48f);
            Proc(99,"CobMudBall",                                                                       ArchCobPlasterBall,      HolsterSlotHandheldItem,     dedicated: true, 0.20f, 1.48f);
            Proc(100,"RammedEarthMixBucket",                                                            ArchRammedEarthMixBucketItem, HolsterSlotHandheldItem,dedicated: true, 0.24f, 1.48f);
            Proc(101,"GroovedTimberPost",                                                               ArchStructuralLogBeamItem, HolsterSlotHandheldItem,   dedicated: false, 0.34f, 1.48f);
            Glb(102,"TimberFormworkBoard",  "TimberFormworkBoard.glb",            "Structures_Modular", ArchTimberFormworkBoardItem, HolsterSlotHandheldItem, 0, 0, 0.32f, 1.48f);
            // Hazir GLB baglandi: mod_wooden_arch_centering_2m.glb
            Glb(103,"WoodenArchCentering",  "mod_wooden_arch_centering_2m.glb",   "Structures_Modular", ArchWoodenArchCenteringItem, HolsterSlotHandheldItem, 0, 0, 0.34f, 1.48f);
            // Hazir GLB baglandi: mod_sliding_earth_formwork_2m.glb
            Glb(104,"SlidingEarthFormwork", "mod_sliding_earth_formwork_2m.glb",  "Structures_Modular", ArchSlidingEarthFormworkItem, HolsterSlotHandheldItem,0, 0, 0.34f, 1.48f);
            Proc(105,"FloorJoistIronStrap",                                                             ArchFloorJoistIronStrapItem, HolsterSlotHandheldItem, dedicated: true, 0.24f, 1.48f);
            Proc(106,"PortlandCementBag",                                                               ArchPortlandCementBagItem, HolsterSlotHandheldItem,   dedicated: true, 0.26f, 1.48f);
            Glb(107,"FreshConcreteBucket",  "PouringConcreteBucket.glb",          "Items",              ArchFreshConcreteBucketItem, HolsterSlotHandheldItem, MaterialIdCatalog.WetPortlandConcrete, MaterialIdCatalog.WetPortlandConcrete, 0.24f, 1.08f);
            Proc(108,"SteelRebarBundle",                                                                ArchSteelRebarBundleItem, HolsterSlotHandheldItem,    dedicated: true, 0.34f, 1.48f);
            Glb(109,"TimberWedgeShoringProp","TimberWedgeShoringProp.glb",        "Structures_Modular", ArchTimberWedgeShoringPropItem, HolsterSlotHandheldItem, 0, 0, 0.34f, 1.48f);
            Proc(110,"SteelAnchorBoltSet",                                                              ArchSteelAnchorBoltSetItem, HolsterSlotHandheldItem,  dedicated: true, 0.22f, 1.48f);
            Proc(111,"SteelHBeamColumn",                                                                ArchSteelHBeamColumnItem, HolsterSlotHandheldItem,    dedicated: true, 0.36f, 1.48f);
            Proc(112,"SteelGuyWireBrace",                                                               ArchSteelGuyWireBraceItem, HolsterSlotHandheldItem,   dedicated: true, 0.28f, 1.48f);
            Proc(113,"SteelXBraceAndDeck",                                                              ArchSteelXBraceAndDeckItem, HolsterSlotHandheldItem,  dedicated: true, 0.32f, 1.48f);
            Glb(114,"IronTampingRod",       "IronTampingRod.glb",                 "Items",              ArchIronTampingRodItem,  HolsterSlotHandheldItem,     0, 0, 0.40f, 1.38f, 0.30f, -0.22f, 0.56f, 58f, -14f, 10f);
            Glb(115,"BlacksmithBoxSpannerAndDriftPin","BlacksmithBoxSpannerAndDriftPin.glb","Items",    ArchBlacksmithBoxSpannerAndDriftPinItem, HolsterSlotHandheldItem, 0, 0, 0.32f, 1.38f, 0.30f, -0.22f, 0.56f, 54f, -14f, 10f);
            Proc(116,"WroughtIronNail",                                                                 ArchWroughtIronNailPin,  HolsterSlotHandheldItem,     dedicated: true, 0.14f, 1.48f);
            Proc(117,"BentIronNail",                                                                    ArchBentIronNailPin,     HolsterSlotHandheldItem,     dedicated: true, 0.14f, 1.48f);
            Proc(118,"SimpleWoodenLadder",                                                              ArchCarpentryKitCrate,   HolsterSlotHandheldItem,     dedicated: false, 0.34f, 1.48f);

            // --- 119..147: R1 Santiye Aletleri, Beton Karisimlari, Istasyonlar ve Yikim ---
            Glb(119,"WoodenFormworkMallet", "WoodenFormworkMallet.glb",           "Items",              ArchWoodenFormworkMalletItem, HolsterSlotHandheldItem, 0, 0, 0.32f, 1.38f, 0.30f, -0.22f, 0.56f, 58f, -14f, 10f);
            Glb(120,"ResonanceCompactionStaff","ResonanceCompactionStaff.glb",    "Items",              ArchResonanceCompactionStaffItem, HolsterSlotHandheldItem, 0, 0, 0.42f, 1.38f, 0.30f, -0.22f, 0.56f, 58f, -14f, 10f);
            Glb(121,"QuarryFeatherAndWedges","QuarryFeatherAndWedges.glb",        "Items",              ArchQuarryFeatherAndWedgesItem, HolsterSlotHandheldItem, 0, 0, 0.24f, 1.38f);
            // Hazir 14 GLB baglandi (eskiden yagmur olcer / sandik / TimberWedgeShoringProp / BrickHod!)
            Glb(122,"BeltedWorkLantern",    "BeltedWorkLantern.glb",              "Items",              ArchNone,                HolsterSlotHandheldItem,     0, 0, 0.22f, 1.48f);
            Glb(123,"TripodSiteFloodlight", "TripodSiteFloodlight.glb",           "Items",              ArchHeavySiteRigKitItem, HolsterSlotHandheldItem,     0, 0, 0.32f, 1.48f);
            Proc(124,"PozzolanaVolcanicAsh",                                                            ArchCrushedOrePowder,    HolsterSlotHandheldItem,     dedicated: false, 0.20f, 1.82f);
            Proc(125,"CrushedGravelAggregate",                                                          ArchCrushedOreGravel,    HolsterSlotHandheldItem,     dedicated: false, 0.20f, 1.82f);
            Proc(126,"CementClinkerNodule",                                                             ArchCementClinkerItem,   HolsterSlotHandheldItem,     dedicated: true, 0.20f, 1.48f);
            Glb(127,"GrobetonLevelingBucket","PouringConcreteBucket.glb",         "Items",              ArchGrobetonLevelingBucketItem, HolsterSlotHandheldItem, MaterialIdCatalog.WetPortlandConcrete, MaterialIdCatalog.CrushedLimeAggregate, 0.24f, 1.08f);
            Glb(128,"RomanPozzolanaConcreteBucket","PouringConcreteBucket.glb",   "Items",              ArchRomanPozzolanaConcreteBucketItem, HolsterSlotHandheldItem, MaterialIdCatalog.WetPortlandConcrete, MaterialIdCatalog.LimeMortarStoneWall, 0.24f, 1.08f);
            Glb(129,"HydraulicResonanceConcreteBucket","PouringConcreteBucket.glb","Items",             ArchHydraulicResonanceConcreteBucketItem, HolsterSlotHandheldItem, MaterialIdCatalog.WetPortlandConcrete, MaterialIdCatalog.CuredReinforcedConcrete, 0.24f, 1.08f);
            Glb(130,"IronScrewJackProp",    "IronScrewJackProp.glb",              "Structures_Modular", ArchTimberWedgeShoringPropItem, HolsterSlotHandheldItem, 0, 0, 0.34f, 1.48f);
            Glb(131,"BrickHod",             "BrickHod.glb",                       "Items",              ArchBrickHodCarrierItem, HolsterSlotHandheldItem,     0, 0, 0.32f, 1.48f);
            Glb(132,"LogAndSteelCart",      "LogAndSteelCart.glb",                "Siege_And_Vehicles", ArchHeavySiteRigKitItem, HolsterSlotHandheldItem,     0, 0, 0.34f, 1.48f);
            Glb(133,"SiteTarpaulinShed",    "SiteTarpaulinShed.glb",              "Structures_Modular", ArchHeavySiteRigKitItem, HolsterSlotHandheldItem,     0, 0, 0.34f, 1.48f);
            Glb(134,"StrawShippingCrate",   "StrawShippingCrate.glb",             "Items",              ArchCarpentryKitCrate,   HolsterSlotHandheldItem,     0, 0, 0.28f, 1.48f);
            Glb(135,"HandQuernStone",       "HandQuernStone.glb",                 "Workshops_29Devices",ArchHeavySiteRigKitItem, HolsterSlotHandheldItem,     0, 0, 0.28f, 1.48f);
            Glb(136,"ConcreteMixingTrough", "ConcreteMixingTrough.glb",           "Workshops_29Devices",ArchHeavySiteRigKitItem, HolsterSlotHandheldItem,     0, 0, 0.32f, 1.48f);
            Glb(137,"MortarSlakingTrough",  "MortarSlakingTrough.glb",            "Workshops_29Devices",ArchHeavySiteRigKitItem, HolsterSlotHandheldItem,     0, 0, 0.32f, 1.48f);
            Glb(138,"SiteBrazier",          "SiteBrazier.glb",                    "Workshops_29Devices",ArchHeavySiteRigKitItem, HolsterSlotHandheldItem,     0, 0, 0.30f, 1.48f);
            Glb(139,"WaterwheelAssembly",   "WaterwheelAssembly.glb",             "Workshops_29Devices",ArchHeavySiteRigKitItem, HolsterSlotHandheldItem,     0, 0, 0.36f, 1.48f);
            Glb(140,"MechanicalAutoBellows","MechanicalAutoBellows.glb",          "Workshops_29Devices",ArchHeavySiteRigKitItem, HolsterSlotHandheldItem,     0, 0, 0.30f, 1.48f);
            Glb(141,"ContinuousPaddleMixer","ContinuousPaddleMixer.glb",          "Workshops_29Devices",ArchHeavySiteRigKitItem, HolsterSlotHandheldItem,     0, 0, 0.34f, 1.48f);
            Glb(142,"HaulerCarryHook",      "HaulerCarryHook.glb",                "Items",              ArchHaulerCarryHook,     HolsterSlotHandheldItem,     0, 0, 0.28f, 1.38f);
            Proc(143,"IronTongs",                                                                       ArchIronTongsItem,       HolsterSlotHandheldItem,     dedicated: true, 0.34f, 1.38f, 0.30f, -0.22f, 0.56f, 54f, -14f, 10f);
            Proc(144,"WoodAsh",                                                                         ArchWoodAshItem,         HolsterSlotHandheldItem,     dedicated: false, 0.20f, 1.82f);
            Proc(145,"BrickRubble",                                                                     ArchBrickRubbleItem,     HolsterSlotHandheldItem,     dedicated: false, 0.21f, 1.82f);
            Proc(146,"ToolSledgehammer",                                                                ArchToolSledgehammerItem,HolsterSlotHandheldItem,     dedicated: true, 0.44f, 1.38f, 0.30f, -0.22f, 0.56f, 58f, -14f, 10f);
            Proc(147,"DemolitionChargeTNT",                                                             ArchDemolitionChargeTntItem, HolsterSlotHandheldItem, dedicated: true, 0.24f, 1.30f);

            // --- 148..173: BOLUM E 1800'ler Mekanik/Buharli Motor, Kazan, Is Makinesi & Zaman Runleri ---
            Glb(148,"SteamRockDrill",           "steam_rock_drill_world.glb",          "Machinery_E", ArchSteamRockDrillItem,          HolsterSlotHandheldItem, 0, 0, 0.46f, 1.32f, 0.30f, -0.22f, 0.54f, 16f, 18f, -6f);
            Glb(149,"CoalChunk",                "coal_chunk_world.glb",                "Machinery_E", ArchCoalChunkItem,               HolsterSlotHandheldItem, 0, 0, 0.19f, 1.65f);
            Glb(150,"SteelIngot",               "steel_ingot_world.glb",               "Machinery_E", ArchSteelIngotItem,              HolsterSlotBlock,        0, 0, 0.22f, 1.65f);
            Glb(151,"ForgedIronPlate",          "forged_iron_plate_world.glb",         "Machinery_E", ArchForgedIronPlateItem,         HolsterSlotHandheldItem, 0, 0, 0.32f, 1.35f);
            Glb(152,"MachinedShaftAxle",        "machined_shaft_axle_world.glb",       "Machinery_E", ArchMachinedShaftAxleItem,       HolsterSlotHandheldItem, 0, 0, 0.34f, 1.35f);
            Glb(153,"RivetFastenerSet",         "rivet_fastener_set_world.glb",        "Machinery_E", ArchRivetFastenerSetItem,        HolsterSlotHandheldItem, 0, 0, 0.20f, 1.50f);
            Glb(154,"GearWheel",                "gear_wheel_world.glb",                "Machinery_E", ArchGearWheelItem,               HolsterSlotHandheldItem, 0, 0, 0.30f, 1.40f);
            Glb(155,"SteamPiston",              "steam_piston_world.glb",              "Machinery_E", ArchSteamPistonItem,             HolsterSlotHandheldItem, 0, 0, 0.30f, 1.40f);
            Glb(156,"PressureSafetyValve",      "pressure_safety_valve_world.glb",     "Machinery_E", ArchPressureSafetyValveItem,     HolsterSlotHandheldItem, 0, 0, 0.22f, 1.50f);
            Glb(157,"MechanicalRelayCoil",      "mechanical_relay_coil_world.glb",     "Machinery_E", ArchMechanicalRelayCoilItem,     HolsterSlotHandheldItem, 0, 0, 0.22f, 1.50f);
            Glb(158,"SteamBoiler",              "steam_boiler_world.glb",              "Machinery_E", ArchSteamBoilerItem,             HolsterSlotHandheldItem, 0, 0, 0.36f, 1.15f);
            Glb(159,"SteamEngineBlock",         "steam_engine_block_world.glb",        "Machinery_E", ArchSteamEngineBlockItem,        HolsterSlotHandheldItem, 0, 0, 0.36f, 1.15f);
            Glb(160,"TrackedChassisKit",        "tracked_chassis_world.glb",           "Machinery_E", ArchTrackedChassisKitItem,       HolsterSlotHandheldItem, 0, 0, 0.38f, 1.10f);
            Glb(161,"ExcavatorBoomAndBucket",   "excavator_boom_bucket_world.glb",     "Machinery_E", ArchExcavatorBoomAndBucketItem,  HolsterSlotHandheldItem, 0, 0, 0.38f, 1.10f);
            Glb(162,"SteamExcavatorKit",        "steam_excavator_world.glb",           "Machinery_E", ArchSteamExcavatorKitItem,       HolsterSlotHandheldItem, 0, 0, 0.40f, 1.00f);
            Glb(163,"SteamTowerCraneKit",       "steam_tower_crane_world.glb",         "Machinery_E", ArchSteamTowerCraneKitItem,      HolsterSlotHandheldItem, 0, 0, 0.40f, 1.00f);
            Glb(164,"SteamConcretePumpKit",     "steam_concrete_pump_world.glb",       "Machinery_E", ArchSteamConcretePumpKitItem,    HolsterSlotHandheldItem, 0, 0, 0.38f, 1.10f);
            Glb(165,"RopeSiteHoistKit",         "rope_site_hoist_world.glb",           "Machinery_E", ArchRopeSiteHoistKitItem,        HolsterSlotHandheldItem, 0, 0, 0.38f, 1.10f);
            Glb(166,"DryingRuneStone",          "drying_rune_stone_world.glb",         "Machinery_E", ArchDryingRuneStoneItem,         HolsterSlotConsumableOrScroll, 0, 0, 0.22f, 1.55f);
            Glb(167,"FlameTimeRuneStone",       "flame_time_rune_stone_world.glb",     "Machinery_E", ArchFlameTimeRuneStoneItem,      HolsterSlotConsumableOrScroll, 0, 0, 0.22f, 1.55f);
            Glb(168,"CoolingRuneStone",         "cooling_rune_stone_world.glb",        "Machinery_E", ArchCoolingRuneStoneItem,        HolsterSlotConsumableOrScroll, 0, 0, 0.22f, 1.55f);
            Glb(169,"BoilerRepairPatchKit",     "boiler_repair_patch_kit_world.glb",   "Machinery_E", ArchBoilerRepairPatchKitItem,    HolsterSlotHandheldItem, 0, 0, 0.24f, 1.45f);
            Glb(170,"LatheAndAnvilStation",     "lathe_anvil_station_world.glb",       "Machinery_E", ArchLatheAndAnvilStationItem,    HolsterSlotHandheldItem, 0, 0, 0.36f, 1.15f);
            Glb(171,"MechanicalAssemblyBench",  "mechanical_assembly_bench_world.glb", "Machinery_E", ArchMechanicalAssemblyBenchItem, HolsterSlotHandheldItem, 0, 0, 0.36f, 1.15f);
            Glb(172,"HeavyMachineryYardBay",    "heavy_machinery_yard_bay_world.glb",  "Machinery_E", ArchHeavyMachineryYardBayItem,   HolsterSlotHandheldItem, 0, 0, 0.38f, 1.10f);
            Glb(173,"CopperWireSpool",          "copper_wire_spool_world.glb",         "Machinery_E", ArchCopperWireSpoolItem,         HolsterSlotHandheldItem, 0, 0, 0.22f, 1.55f);

            return t;
        }
    }
}
