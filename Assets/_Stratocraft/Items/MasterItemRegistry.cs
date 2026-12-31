#nullable enable
using System;
using System.Collections.Generic;
using Stratocraft.Contracts.Items;
using Stratocraft.Core.Constants;

namespace Stratocraft.Items
{
    /// <summary>
    /// Faz 1 (DOK1 §3 Ayak 3 &amp; DOK4 §4.1): Tum 174 InventoryItemKind (0..173) ve envantersiz fiziksel
    /// dunya nesneleri (1001..1007: BrickMold1/4/6, CurvedTileMold, EmptyWoodenPallet, HackBoard, CompositeDoorAssembly)
    /// icin Factorio/RimWorld Freeze() modelinde TEK DOGRULUK KAYNAGI (SSOT) kayit defteri.
    /// Tum sicak yol okumalar O(1) sabit dizi indeksidir (0 B/kare GC Alloc).
    /// </summary>
    public static partial class MasterItemRegistry
    {
        public const int MinItemKindId = 1;
        public const int MaxItemKindId = 173;
        public const ushort MinPhysicalObjectId = 1001;
        public const ushort MaxPhysicalObjectId = 1007;

        // CarryKind sayisal sabitleri (PhysicalCarryState ile 1:1)
        public const byte CarryKindNone = 0;
        public const byte CarryKindRoundLog = 1;
        public const byte CarryKindTimberBoardStack = 2;
        public const byte CarryKindBrickStack = 3;
        public const byte CarryKindGreenBrickStack = 4;
        public const byte CarryKindHackBoard = 5;
        public const byte CarryKindAshlarBlock = 6;
        public const byte CarryKindRoofTileStack = 7;
        public const byte CarryKindDualBuckets = 8;
        public const byte CarryKindCementSack = 9;
        public const byte CarryKindGlassPane = 10;
        public const byte CarryKindBrickHod = 11;
        public const byte CarryKindEmptyPallet = 12;
        public const byte CarryKindCompositeDoor = 13;
        public const byte CarryKindFurnitureObj = 14;
        public const byte CarryKindMoldCrate = 15;
        public const byte CarryKindShippingCrate = 16;

        // HolsterSlot sayisal sabitleri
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

        public const byte ArchNone = 255;

        public static readonly MasterItemDefinition InvalidDefinition = default;

        private static readonly MasterItemDefinition[] s_Items = new MasterItemDefinition[MaxItemKindId + 1];
        private static readonly MasterItemDefinition[] s_PhysicalObjects =
            new MasterItemDefinition[MaxPhysicalObjectId - MinPhysicalObjectId + 1];
        private static readonly int[] s_RawTerrainCrystalIds = BuildRawTerrainCrystalList();
        private static readonly (InventoryItemKind Kind, byte SubId)[][] s_CreativeTabs;
        private static bool s_IsFrozen;

        public static IMasterItemRegistry Instance { get; } = new MasterItemRegistryAdapter();
        public static bool IsFrozen => s_IsFrozen;
        public static int ItemCount => MaxItemKindId;
        public static int TotalDefinitionCount => MaxItemKindId + s_PhysicalObjects.Length;
        public static ReadOnlySpan<int> RawTerrainCrystalItemIds => s_RawTerrainCrystalIds;

        static MasterItemRegistry()
        {
            PopulateItems0To92();
            PopulateItems93To173AndWorldObjects();
            Freeze();
            s_RawTerrainCrystalIds = BuildRawTerrainCrystalList();
            s_CreativeTabs = BuildCreativeCatalogTabs();
        }

        public static void Freeze()
        {
            if (s_IsFrozen) return;
            ValidateAll();
            s_IsFrozen = true;
        }

        public static void ValidateAll()
        {
            for (int id = MinItemKindId; id <= MaxItemKindId; id++)
            {
                ref readonly MasterItemDefinition def = ref s_Items[id];
                string expectedName = ((InventoryItemKind)id).ToString();
                if (!def.IsValid)
                {
                    throw new InvalidOperationException(
                        $"[MasterItemRegistry] Eksik veya gecersiz tanim: ID={id} ({expectedName}), HoldMat={def.HoldMaterialId}.");
                }
                if (!string.Equals(def.CanonicalKey, expectedName, StringComparison.Ordinal))
                {
                    throw new InvalidOperationException(
                        $"[MasterItemRegistry] CanonicalKey uyusmazligi ID={id}: beklenen='{expectedName}', bulunan='{def.CanonicalKey}'.");
                }
                if (def.HolsterSlot == 0)
                {
                    throw new InvalidOperationException(
                        $"[MasterItemRegistry] HolsterSlot=0 olamaz: ID={id} ({def.CanonicalKey}).");
                }
                if (def.IsRemovedKit)
                {
                    if (def.UnitMassKg != 0f)
                        throw new InvalidOperationException($"[MasterItemRegistry] Kaldirilmis kit kutlesi 0 olmali: ID={id}.");
                }
                else if (def.UnitMassKg <= 0f)
                {
                    throw new InvalidOperationException($"[MasterItemRegistry] Aktif esya kutlesi > 0 olmali: ID={id}.");
                }
            }

            // Bug #2 degismezi: QuicklimePowder (70) kesinlikle tek el beyaz kirec kovasidir, ASLA FiredClayBrick degildir!
            ref readonly MasterItemDefinition quicklime = ref s_Items[(int)InventoryItemKind.QuicklimePowder];
            if (!quicklime.IsBucket ||
                quicklime.CarryMode != ItemCarryMode.OneHandBucket ||
                quicklime.HoldMaterialId != MaterialIdCatalog.LimePlaster ||
                quicklime.HoldMaterialId == MaterialIdCatalog.FiredClayBrick)
            {
                throw new InvalidOperationException(
                    "[MasterItemRegistry] Bug #2 sozlesme ihlali: QuicklimePowder (70) beyaz kirec kovasi (OneHandBucket, LimePlaster) olmalidir!");
            }

            for (int i = 0; i < s_PhysicalObjects.Length; i++)
            {
                ushort expectedRaw = (ushort)(MinPhysicalObjectId + i);
                ref readonly MasterItemDefinition pDef = ref s_PhysicalObjects[i];
                if (!pDef.IsValid || pDef.RawId != expectedRaw || pDef.UnitMassKg <= 0f)
                {
                    throw new InvalidOperationException(
                        $"[MasterItemRegistry] Envantersiz fiziksel nesne tanimi gecersiz: RawId={expectedRaw}.");
                }
            }
        }

        public static ref readonly MasterItemDefinition Get(InventoryItemKind kind)
        {
            byte idx = (byte)kind;
            if (idx <= MaxItemKindId)
            {
                return ref s_Items[idx];
            }
            return ref InvalidDefinition;
        }

        public static ref readonly MasterItemDefinition GetByRawId(ushort rawId)
        {
            if (rawId <= MaxItemKindId)
            {
                return ref s_Items[rawId];
            }
            if (rawId >= MinPhysicalObjectId && rawId <= MaxPhysicalObjectId)
            {
                return ref s_PhysicalObjects[rawId - MinPhysicalObjectId];
            }
            return ref InvalidDefinition;
        }

        public static ref readonly MasterItemDefinition GetPhysicalObject(WorldPhysicalObjectId objectId) =>
            ref GetByRawId((ushort)objectId);

        public static bool TryGet(int rawItemKindId, out MasterItemDefinition definition)
        {
            if (rawItemKindId >= MinItemKindId && rawItemKindId <= MaxItemKindId)
            {
                definition = s_Items[rawItemKindId];
                return definition.IsValid;
            }
            if (rawItemKindId >= MinPhysicalObjectId && rawItemKindId <= MaxPhysicalObjectId)
            {
                definition = s_PhysicalObjects[rawItemKindId - MinPhysicalObjectId];
                return definition.IsValid;
            }
            definition = default;
            return false;
        }

        public static bool IsBucket(InventoryItemKind kind, byte subId = 0)
        {
            if (kind == InventoryItemKind.ToolFluidBucket)
            {
                return subId != 0;
            }
            return Get(kind).IsBucket;
        }

        public static bool IsBucketRaw(int rawItemKindId, int subId = 0)
        {
            if (rawItemKindId == (int)InventoryItemKind.ToolFluidBucket)
            {
                return subId != 0;
            }
            return rawItemKindId >= MinItemKindId &&
                   rawItemKindId <= MaxItemKindId &&
                   s_Items[rawItemKindId].IsBucket;
        }

        public static bool IsPhysicalOnlyCarry(InventoryItemKind kind, byte subId = 0)
        {
            if (kind == InventoryItemKind.ToolFluidBucket && subId != 0)
            {
                return true;
            }
            return Get(kind).IsPhysicalOnly;
        }

        public static bool IsPhysicalOnlyCarryRaw(int rawItemKindId, int subId = 0)
        {
            if (rawItemKindId == (int)InventoryItemKind.ToolFluidBucket && subId != 0)
            {
                return true;
            }
            if (rawItemKindId >= MinItemKindId && rawItemKindId <= MaxItemKindId)
            {
                return s_Items[rawItemKindId].IsPhysicalOnly;
            }
            if (rawItemKindId >= MinPhysicalObjectId && rawItemKindId <= MaxPhysicalObjectId)
            {
                return true;
            }
            return false;
        }

        public static float GetUnitMassKg(int rawItemKindId, int subId = 0)
        {
            if (subId != 0)
            {
                if (rawItemKindId == (int)InventoryItemKind.ToolFluidFlask) return 1.30f;
                if (rawItemKindId == (int)InventoryItemKind.ToolFluidBucket) return 14.00f;
            }
            ref readonly MasterItemDefinition def = ref GetByRawId((ushort)(rawItemKindId < 0 || rawItemKindId > ushort.MaxValue ? 0 : rawItemKindId));
            return def.RawId != 0 ? def.UnitMassKg : 0f;
        }

        public static byte ResolveDefaultCarryKindCode(int rawItemKindId, int subId = 0)
        {
            if (rawItemKindId == (int)InventoryItemKind.ToolFluidBucket && subId != 0)
            {
                return CarryKindDualBuckets;
            }
            if (rawItemKindId == (int)InventoryItemKind.AdobeBrick && subId == 1)
            {
                return CarryKindGreenBrickStack;
            }
            if (rawItemKindId < 0 || rawItemKindId > ushort.MaxValue)
            {
                return CarryKindNone;
            }
            ref readonly MasterItemDefinition def = ref GetByRawId((ushort)rawItemKindId);
            return def.RawId != 0 ? def.DefaultCarryKindCode : CarryKindNone;
        }

        /// <summary>
        /// Fiziksel tasima (kucak/tek el kova/omuz) 3B gorsel malzemesini O(1) cozumler.
        /// QuicklimePowder (70) ve SlakedLimePaste (71) icin DAIMA LimePlaster (144) doner; ASLA FiredClayBrick dusmez!
        /// </summary>
        public static byte ResolveHoldMaterialId(ushort rawItemKindId, ushort subId = 0, float moisture01 = 0f)
        {
            if (rawItemKindId == (ushort)InventoryItemKind.ToolFluidBucket)
            {
                if (subId == 2) return MaterialIdCatalog.MagmaBlock;
                if (subId == 1 || subId == 3) return MaterialIdCatalog.FiniteWaterSurface;
                return MaterialIdCatalog.OakWood;
            }
            if (rawItemKindId == (ushort)InventoryItemKind.MortarBucket && subId == 1)
            {
                return MaterialIdCatalog.FiredClayBrick; // Horasan Harci
            }
            if (rawItemKindId == (ushort)InventoryItemKind.AdobeBrick)
            {
                if (subId == 1 || moisture01 > 0.12f) return MaterialIdCatalog.Dirt;
                return MaterialIdCatalog.AdobeBrickBlock;
            }

            ref readonly MasterItemDefinition def = ref GetByRawId(rawItemKindId);
            return def.HoldMaterialId != 0 ? def.HoldMaterialId : MaterialIdCatalog.OakWood;
        }

        public static string ResolveRelativeGlbPath(in MasterItemDefinition def)
        {
            if (!def.HasGlb) return string.Empty;
            return $"Assets/Art/Generated/{def.GlbSubfolder}/{def.GlbFileName}";
        }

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
            ref readonly MasterItemDefinition def = ref s_Items[itemKindId];
            if (!def.IsValid) return false;

            if (itemKindId == (int)InventoryItemKind.ToolPickaxe && subId == 1) return false;
            if (itemKindId == (int)InventoryItemKind.PortlandCementBag && subId == 1) return false;
            if (itemKindId == (int)InventoryItemKind.InteriorFurnitureKit && subId >= 20 && subId <= 25) return false;

            if (itemKindId == (int)InventoryItemKind.WeaponSword && subId == 1)
            {
                glbFileName = "item_tool_primitive_knife.glb";
                glbSubfolder = "Items";
                templatePrimaryMatId = MaterialIdCatalog.Basalt;
                targetPrimaryMatId = MaterialIdCatalog.Basalt;
                return true;
            }
            if (itemKindId == (int)InventoryItemKind.ToolAxe && subId == 1)
            {
                glbFileName = "item_tool_primitive_axe.glb";
                glbSubfolder = "Items";
                templatePrimaryMatId = MaterialIdCatalog.Basalt;
                targetPrimaryMatId = MaterialIdCatalog.Basalt;
                return true;
            }

            if (!def.HasGlb) return false;

            glbFileName = def.GlbFileName;
            glbSubfolder = def.GlbSubfolder;
            templatePrimaryMatId = def.TemplatePrimaryMaterialId;
            targetPrimaryMatId = def.PrimaryMaterialId;

            if (itemKindId == (int)InventoryItemKind.ToolFluidFlask || itemKindId == (int)InventoryItemKind.FoodCleanWater)
            {
                bool isWater = itemKindId == (int)InventoryItemKind.FoodCleanWater || subId == 1;
                bool isLava = itemKindId == (int)InventoryItemKind.ToolFluidFlask && subId == 2;
                bool isSaltWater = itemKindId == (int)InventoryItemKind.ToolFluidFlask && subId == 3;
                targetPrimaryMatId = isLava
                    ? MaterialIdCatalog.MagmaBlock
                    : (isSaltWater
                        ? MaterialIdCatalog.FiniteWaterSurface
                        : (isWater ? MaterialIdCatalog.AstralOre : MaterialIdCatalog.Marble));
                thermalTempByte = isLava ? (byte)230 : (byte)0;
                return true;
            }
            if (itemKindId == (int)InventoryItemKind.ToolFluidBucket)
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
            if (itemKindId == (int)InventoryItemKind.PotionHealth)
            {
                targetPrimaryMatId = MaterialIdCatalog.RubyGem;
                thermalTempByte = 35;
                return true;
            }
            if (itemKindId == (int)InventoryItemKind.PotionStamina)
            {
                targetPrimaryMatId = MaterialIdCatalog.GlowingMoss;
                thermalTempByte = 35;
                return true;
            }
            if (itemKindId >= (int)InventoryItemKind.ArmorHelmet && itemKindId <= (int)InventoryItemKind.ArmorGreaves)
            {
                byte tier = subId == 0 ? (byte)4 : subId;
                int layer = tier == 1 ? 1 : (tier <= 3 ? 2 : 3);
                glbFileName = ResolveArmorGlbFileName(itemKindId - (int)InventoryItemKind.ArmorHelmet, layer);
                glbSubfolder = "Armors_15Piece";
                templatePrimaryMatId = 0;
                targetPrimaryMatId = 0;
                return true;
            }
            if (itemKindId == (int)InventoryItemKind.ScrollMartialStance)
            {
                int st = subId & 3;
                targetPrimaryMatId = st == 1 ? MaterialIdCatalog.RubyGem
                    : (st == 2 ? MaterialIdCatalog.MithrilOre
                    : (st == 3 ? MaterialIdCatalog.CopperOre : MaterialIdCatalog.AstralOre));
                thermalTempByte = 15;
                return true;
            }
            if (itemKindId == (int)InventoryItemKind.OreChunk)
            {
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
            }
            if (itemKindId == (int)InventoryItemKind.MetalIngot)
            {
                targetPrimaryMatId = subId == 1 ? MaterialIdCatalog.Bronze
                    : (subId == 2 ? MaterialIdCatalog.Steel
                    : (subId == 3 ? MaterialIdCatalog.MithrilOre
                    : (subId != 0 ? subId : MaterialIdCatalog.Steel)));
                return true;
            }
            if (itemKindId == (int)InventoryItemKind.RoughStoneChunk ||
                itemKindId == (int)InventoryItemKind.SplitFirewood ||
                itemKindId == (int)InventoryItemKind.Stick ||
                itemKindId == (int)InventoryItemKind.LogDebarked ||
                itemKindId == (int)InventoryItemKind.LimestoneChunk)
            {
                if (subId != 0) targetPrimaryMatId = subId;
                return true;
            }
            if (itemKindId == (int)InventoryItemKind.RoastedOreChunk)
            {
                if (subId != 0) targetPrimaryMatId = subId;
                thermalTempByte = 35;
                return true;
            }
            if (itemKindId == (int)InventoryItemKind.IronBloomSponge)
            {
                targetPrimaryMatId = MaterialIdCatalog.IronOre;
                thermalTempByte = 205;
                return true;
            }
            if (itemKindId == (int)InventoryItemKind.FoodCookedMeat)
            {
                targetPrimaryMatId = MaterialIdCatalog.LeatherPadding;
                return true;
            }
            if (itemKindId == (int)InventoryItemKind.FoodRawMeat)
            {
                targetPrimaryMatId = MaterialIdCatalog.RubyGem;
                return true;
            }
            if (itemKindId == (int)InventoryItemKind.FoodBurntMeat)
            {
                targetPrimaryMatId = MaterialIdCatalog.Coal;
                return true;
            }
            if (itemKindId == (int)InventoryItemKind.SlagShard)
            {
                targetPrimaryMatId = MaterialIdCatalog.NaturalObsidian;
                return true;
            }
            if ((itemKindId == (int)InventoryItemKind.FreshConcreteBucket ||
                 itemKindId == (int)InventoryItemKind.GrobetonLevelingBucket ||
                 itemKindId == (int)InventoryItemKind.RomanPozzolanaConcreteBucket ||
                 itemKindId == (int)InventoryItemKind.HydraulicResonanceConcreteBucket) &&
                subId != 0 && subId != 1)
            {
                targetPrimaryMatId = subId;
            }
            return true;
        }

        public static (InventoryItemKind Kind, byte SubId)[] GetCreativeTabEntries(CreativeCatalogTab tab)
        {
            int idx = (int)tab;
            return (uint)idx < (uint)s_CreativeTabs.Length ? s_CreativeTabs[idx] : Array.Empty<(InventoryItemKind, byte)>();
        }

        public static bool IsRepresentedInCreativeCatalog(InventoryItemKind kind)
        {
            if (kind == InventoryItemKind.Empty) return true;
            for (int t = 1; t < s_CreativeTabs.Length; t++)
            {
                var arr = s_CreativeTabs[t];
                for (int i = 0; i < arr.Length; i++)
                {
                    if (arr[i].Kind == kind) return true;
                }
            }
            return false;
        }

        private static string ResolveArmorGlbFileName(int zoneIndex, int layer) => zoneIndex switch
        {
            0 => layer == 1 ? "armor_slot_head_layer1_padded.glb" : (layer == 2 ? "armor_slot_head_layer2_mail.glb" : "armor_slot_head_layer3_plate.glb"),
            1 => layer == 1 ? "armor_slot_torso_layer1_gambeson.glb" : (layer == 2 ? "armor_slot_torso_layer2_hauberk.glb" : "armor_slot_torso_layer3_cuirass.glb"),
            2 => layer == 1 ? "armor_slot_arms_layer1_sleeve.glb" : (layer == 2 ? "armor_slot_arms_layer2_vambrace_mail.glb" : "armor_slot_arms_layer3_pauldron_plate.glb"),
            _ => layer == 1 ? "armor_slot_legs_layer1_chausses_cloth.glb" : (layer == 2 ? "armor_slot_legs_layer2_chausses_mail.glb" : "armor_slot_legs_layer3_greaves_plate.glb")
        };

        private static int[] BuildRawTerrainCrystalList()
        {
            var list = new List<int>(8);
            for (int id = MinItemKindId; id <= MaxItemKindId; id++)
            {
                if (s_Items[id].IsRawTerrainCrystalMatter)
                {
                    list.Add(id);
                }
            }
            return list.ToArray();
        }

        private sealed class MasterItemRegistryAdapter : IMasterItemRegistry
        {
            public bool IsFrozen => MasterItemRegistry.IsFrozen;
            public int Count => MasterItemRegistry.ItemCount;
            public ref readonly MasterItemDefinition Get(InventoryItemKind kind) => ref MasterItemRegistry.Get(kind);
            public ref readonly MasterItemDefinition GetByRawId(ushort rawItemKindId) => ref MasterItemRegistry.GetByRawId(rawItemKindId);
            public bool TryGet(int rawItemKindId, out MasterItemDefinition definition) => MasterItemRegistry.TryGet(rawItemKindId, out definition);
            public bool IsPhysicalOnlyCarry(InventoryItemKind kind, byte subId = 0) => MasterItemRegistry.IsPhysicalOnlyCarry(kind, subId);
            public bool IsBucket(InventoryItemKind kind, byte subId = 0) => MasterItemRegistry.IsBucket(kind, subId);
        }
    }
}
