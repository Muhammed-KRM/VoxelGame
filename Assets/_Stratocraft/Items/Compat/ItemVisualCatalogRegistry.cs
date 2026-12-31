#nullable enable
using System;
using Stratocraft.Contracts.Items;
using Stratocraft.Items;

namespace Stratocraft.Core.Inventory
{
    public enum ItemVisualFallbackPolicy : byte
    {
        GlbPreferred = 0,
        DedicatedProcedural = 1,
        SharedProcedural = 2,
        VoxelBlockCube = 3,
        RemovedKit = 4
    }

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

        public ItemVisualCatalogEntry(in MasterItemDefinition def)
        {
            ItemKindId = def.RawId;
            CanonicalName = def.CanonicalKey;
            GlbFileName = def.GlbFileName;
            GlbSubfolder = def.GlbSubfolder;
            TemplatePrimaryMatId = def.TemplatePrimaryMaterialId;
            DefaultTargetMatId = def.PrimaryMaterialId;
            FallbackArchetypeId = def.FallbackArchetypeId;
            HolsterSlot = def.HolsterSlot;
            HandMaxMeters = def.HandMaxMeters;
            HandGripPosX = def.HandGripPosX;
            HandGripPosY = def.HandGripPosY;
            HandGripPosZ = def.HandGripPosZ;
            HandGripRotX = def.HandGripRotX;
            HandGripRotY = def.HandGripRotY;
            HandGripRotZ = def.HandGripRotZ;
            WorldScaleMultiplier = def.WorldScaleMultiplier;
            FallbackPolicy = (ItemVisualFallbackPolicy)def.VisualPolicy;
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
    /// Faz 1 Ince Yonlendirici: Tum verisini sifir kopya tablo ile dogrudan <see cref="MasterItemRegistry"/>
    /// uzerinden besler (cift liste tamamen kaldirilmistir).
    /// </summary>
    public static class ItemVisualCatalogRegistry
    {
        public const int MinItemKindId = MasterItemRegistry.MinItemKindId;
        public const int MaxItemKindId = MasterItemRegistry.MaxItemKindId;

        public const byte ArchArchitecturalBlock = 0;
        public const byte ArchLimePasteBucket = 58;
        public const byte ArchNone = MasterItemRegistry.ArchNone;

        public const byte HolsterSlotEmpty = MasterItemRegistry.HolsterSlotEmpty;
        public const byte HolsterSlotSword = MasterItemRegistry.HolsterSlotSword;
        public const byte HolsterSlotPickaxe = MasterItemRegistry.HolsterSlotPickaxe;
        public const byte HolsterSlotAxe = MasterItemRegistry.HolsterSlotAxe;
        public const byte HolsterSlotBlock = MasterItemRegistry.HolsterSlotBlock;
        public const byte HolsterSlotMicroChisel = MasterItemRegistry.HolsterSlotMicroChisel;
        public const byte HolsterSlotFluidContainer = MasterItemRegistry.HolsterSlotFluidContainer;
        public const byte HolsterSlotHandheldItem = MasterItemRegistry.HolsterSlotHandheldItem;
        public const byte HolsterSlotConsumableOrScroll = MasterItemRegistry.HolsterSlotConsumableOrScroll;
        public const byte HolsterSlotArmor = MasterItemRegistry.HolsterSlotArmor;
        public const byte HolsterSlotCampfire = MasterItemRegistry.HolsterSlotCampfire;
        public const byte HolsterSlotRemovedKit = MasterItemRegistry.HolsterSlotRemovedKit;

        public static readonly ItemVisualCatalogEntry EmptyEntry = default;
        private static readonly ItemVisualCatalogEntry[] s_Projected = BuildProjectedViews();

        private static ItemVisualCatalogEntry[] BuildProjectedViews()
        {
            var arr = new ItemVisualCatalogEntry[MaxItemKindId + 1];
            for (int id = MinItemKindId; id <= MaxItemKindId; id++)
            {
                arr[id] = new ItemVisualCatalogEntry(in MasterItemRegistry.GetByRawId((ushort)id));
            }
            return arr;
        }

        public static bool TryGetEntry(int itemKindId, out ItemVisualCatalogEntry entry)
        {
            if (itemKindId >= MinItemKindId && itemKindId <= MaxItemKindId)
            {
                entry = s_Projected[itemKindId];
                return entry.IsValid;
            }
            entry = default;
            return false;
        }

        public static ref readonly ItemVisualCatalogEntry GetEntryRef(int itemKindId)
        {
            if (itemKindId >= MinItemKindId && itemKindId <= MaxItemKindId)
            {
                return ref s_Projected[itemKindId];
            }
            return ref EmptyEntry;
        }

        public static byte ResolveHolsterSlot(int itemKindId)
        {
            if (itemKindId >= MinItemKindId && itemKindId <= MaxItemKindId)
            {
                byte slot = MasterItemRegistry.GetByRawId((ushort)itemKindId).HolsterSlot;
                if (slot != 0) return slot;
            }
            return HolsterSlotEmpty;
        }

        public static bool IsRemovedKit(int itemKindId) =>
            itemKindId >= MinItemKindId &&
            itemKindId <= MaxItemKindId &&
            MasterItemRegistry.GetByRawId((ushort)itemKindId).IsRemovedKit;

        public static string ResolveRelativeGlbPath(in ItemVisualCatalogEntry entry) =>
            !entry.HasGlb ? string.Empty : $"Assets/Art/Generated/{entry.GlbSubfolder}/{entry.GlbFileName}";

        public static bool TryResolveItemGlb(
            int itemKindId,
            byte subId,
            out string glbFileName,
            out string glbSubfolder,
            out byte templatePrimaryMatId,
            out byte targetPrimaryMatId,
            out byte thermalTempByte) =>
            MasterItemRegistry.TryResolveItemGlb(
                itemKindId,
                subId,
                out glbFileName,
                out glbSubfolder,
                out templatePrimaryMatId,
                out targetPrimaryMatId,
                out thermalTempByte);
    }
}
