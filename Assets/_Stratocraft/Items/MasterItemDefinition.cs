#nullable enable
using System;
using Stratocraft.Contracts.Items;

namespace Stratocraft.Items
{
    /// <summary>
    /// Faz 1 (DOK1 §3 Ayak 3 &amp; DOK4 §4.1): 174 InventoryItemKind (0..173) + envantersiz fiziksel
    /// nesneler (BrickMold1/4/6, CurvedTileMold, EmptyWoodenPallet vb.) icin TEK DOGRULUK KAYNAGI (SSOT) kaydi.
    /// Factorio / RimWorld Freeze() modeli ile oyun ve test acilisinda dogrulanir; 0 B/kare GC uretir.
    /// </summary>
    public readonly struct MasterItemDefinition
    {
        public readonly ushort RawId;
        public readonly InventoryItemKind Kind;
        public readonly WorldPhysicalObjectId PhysicalObjectId;
        public readonly string CanonicalKey;
        public readonly string DisplayNameTr;
        public readonly string DisplayNameEn;
        public readonly string ShortBadgeLabel;
        public readonly string BannerTitle;
        public readonly string ShortBannerHint;
        public readonly string UsageHintTr;
        public readonly string SearchTags;

        public readonly ItemCatalogCategory Category;
        public readonly CreativeCatalogTab CreativeTab;
        public readonly ItemCarryMode CarryMode;
        public readonly ItemCarryPolicy CarryPolicy;
        public readonly ItemDropRule DropRule;
        public readonly ItemSemanticFlags Flags;

        public readonly byte CarryTierCode;         // 0=PocketClothMat, 1=HandsAndArms, 2=ExternalWorldOnly
        public readonly byte DefaultCarryKindCode;  // PhysicalCarryState.CarryKind sayisal karsiligi
        public readonly byte PhysicalArchetypeId;   // Dunyadaki PhysicalItemArchetype sayisal ID
        public readonly byte FallbackArchetypeId;   // GLB yokken prosedurel fallback arketipi
        public readonly byte HolsterSlot;           // 1..11 (aktif esyalarda 0 OLAMAZ)
        public readonly byte TemplatePrimaryMaterialId;
        public readonly byte PrimaryMaterialId;
        public readonly byte HoldMaterialId;        // 0 OLAMAZ! (QuicklimePowder -> LimePlaster=144, ASLA FiredClayBrick degil!)

        public readonly ItemIconArchetype IconArchetype;
        public readonly uint IconColorRgba;
        public readonly uint IconSecondaryRgba;
        public readonly ItemVisualPolicy VisualPolicy;

        public readonly sbyte ArmorSlotIndex;       // -1 = zirh degil, 0..3 = kafa/govde/kol/bacak
        public readonly byte WeaponArchetypeCode;   // 0 = silah degil, 1=Longsword, 2=Katana, 3=Greatsword, 4=Rapier

        public readonly ushort PocketMaxStack;
        public readonly ushort HandsMaxCount;
        public readonly ushort BrickHodMax;
        public readonly ushort WheelbarrowMax;
        public readonly ushort CartMax;
        public readonly ushort PalletMax;

        public readonly float UnitMassKg;
        public readonly float HandMaxMeters;
        public readonly float WorldScaleMultiplier;
        public readonly float HandGripPosX;
        public readonly float HandGripPosY;
        public readonly float HandGripPosZ;
        public readonly float HandGripRotX;
        public readonly float HandGripRotY;
        public readonly float HandGripRotZ;
        public readonly float PhysicalWidthM;
        public readonly float PhysicalHeightM;
        public readonly float PhysicalDepthM;

        public readonly string GlbSubfolder;
        public readonly string GlbFileName;
        public readonly string CraftToken;

        public MasterItemDefinition(
            ushort rawId,
            InventoryItemKind kind,
            WorldPhysicalObjectId physicalObjectId,
            string canonicalKey,
            string displayNameTr,
            string displayNameEn,
            string shortBadgeLabel,
            string bannerTitle,
            string shortBannerHint,
            string usageHintTr,
            string searchTags,
            ItemCatalogCategory category,
            CreativeCatalogTab creativeTab,
            ItemCarryMode carryMode,
            ItemCarryPolicy carryPolicy,
            ItemDropRule dropRule,
            ItemSemanticFlags flags,
            byte carryTierCode,
            byte defaultCarryKindCode,
            byte physicalArchetypeId,
            byte fallbackArchetypeId,
            byte holsterSlot,
            byte templatePrimaryMaterialId,
            byte primaryMaterialId,
            byte holdMaterialId,
            ItemIconArchetype iconArchetype,
            uint iconColorRgba,
            uint iconSecondaryRgba,
            ItemVisualPolicy visualPolicy,
            sbyte armorSlotIndex,
            byte weaponArchetypeCode,
            ushort pocketMaxStack,
            ushort handsMaxCount,
            ushort brickHodMax,
            ushort wheelbarrowMax,
            ushort cartMax,
            ushort palletMax,
            float unitMassKg,
            float handMaxMeters,
            float worldScaleMultiplier,
            float handGripPosX,
            float handGripPosY,
            float handGripPosZ,
            float handGripRotX,
            float handGripRotY,
            float handGripRotZ,
            float physicalWidthM,
            float physicalHeightM,
            float physicalDepthM,
            string glbSubfolder,
            string glbFileName,
            string craftToken)
        {
            RawId = rawId;
            Kind = kind;
            PhysicalObjectId = physicalObjectId;
            CanonicalKey = canonicalKey;
            DisplayNameTr = displayNameTr;
            DisplayNameEn = displayNameEn;
            ShortBadgeLabel = shortBadgeLabel;
            BannerTitle = bannerTitle;
            ShortBannerHint = shortBannerHint;
            UsageHintTr = usageHintTr;
            SearchTags = searchTags;
            Category = category;
            CreativeTab = creativeTab;
            CarryMode = carryMode;
            CarryPolicy = carryPolicy;
            DropRule = dropRule;
            Flags = flags;
            CarryTierCode = carryTierCode;
            DefaultCarryKindCode = defaultCarryKindCode;
            PhysicalArchetypeId = physicalArchetypeId;
            FallbackArchetypeId = fallbackArchetypeId;
            HolsterSlot = holsterSlot;
            TemplatePrimaryMaterialId = templatePrimaryMaterialId;
            PrimaryMaterialId = primaryMaterialId;
            HoldMaterialId = holdMaterialId;
            IconArchetype = iconArchetype;
            IconColorRgba = iconColorRgba;
            IconSecondaryRgba = iconSecondaryRgba;
            VisualPolicy = visualPolicy;
            ArmorSlotIndex = armorSlotIndex;
            WeaponArchetypeCode = weaponArchetypeCode;
            PocketMaxStack = pocketMaxStack;
            HandsMaxCount = handsMaxCount;
            BrickHodMax = brickHodMax;
            WheelbarrowMax = wheelbarrowMax;
            CartMax = cartMax;
            PalletMax = palletMax;
            UnitMassKg = unitMassKg;
            HandMaxMeters = handMaxMeters;
            WorldScaleMultiplier = worldScaleMultiplier;
            HandGripPosX = handGripPosX;
            HandGripPosY = handGripPosY;
            HandGripPosZ = handGripPosZ;
            HandGripRotX = handGripRotX;
            HandGripRotY = handGripRotY;
            HandGripRotZ = handGripRotZ;
            PhysicalWidthM = physicalWidthM;
            PhysicalHeightM = physicalHeightM;
            PhysicalDepthM = physicalDepthM;
            GlbSubfolder = glbSubfolder;
            GlbFileName = glbFileName;
            CraftToken = craftToken;
        }

        public ushort MaxStackSize => PocketMaxStack;
        public bool IsBucket => (Flags & ItemSemanticFlags.IsBucket) != 0;
        public bool IsFragile => (Flags & ItemSemanticFlags.IsFragile) != 0;
        public bool IsRainSensitive => (Flags & ItemSemanticFlags.IsRainSensitive) != 0;
        public bool IsRawTerrainCrystalMatter => (Flags & ItemSemanticFlags.IsRawTerrainCrystalMatter) != 0;
        public bool IsCreativeVisible => (Flags & ItemSemanticFlags.IsCreativeVisible) != 0;
        public bool IsMoldStation => (Flags & ItemSemanticFlags.IsMoldStation) != 0;
        public bool IsContainer => (Flags & ItemSemanticFlags.IsContainer) != 0;
        public bool IsRemovedKit => CarryMode == ItemCarryMode.RemovedLegacyKit || VisualPolicy == ItemVisualPolicy.RemovedKit;
        public bool HasGlb => !string.IsNullOrEmpty(GlbFileName) && !string.IsNullOrEmpty(GlbSubfolder);

        /// <summary>
        /// DEC-02: Survival ve [F4] Creative dahil cebe/hotbar yiginina giremeyen, yalnizca ellerde/omuzda/arabada
        /// fiziksel olarak tasinan esya kontrolu.
        /// </summary>
        public bool IsPhysicalOnly =>
            RawId != 0 &&
            CarryMode != ItemCarryMode.Pocket &&
            CarryMode != ItemCarryMode.RemovedLegacyKit;

        public bool AllowsPocketOrBackpack =>
            CarryTierCode == 0 &&
            PocketMaxStack > 0 &&
            !IsRemovedKit;

        public bool IsValid =>
            RawId != 0 &&
            !string.IsNullOrEmpty(CanonicalKey) &&
            !string.IsNullOrEmpty(DisplayNameTr) &&
            !string.IsNullOrEmpty(DisplayNameEn) &&
            !string.IsNullOrEmpty(ShortBadgeLabel) &&
            !string.IsNullOrEmpty(BannerTitle) &&
            !string.IsNullOrEmpty(ShortBannerHint) &&
            !string.IsNullOrEmpty(UsageHintTr) &&
            HoldMaterialId != 0;
    }

    public interface IMasterItemRegistry
    {
        bool IsFrozen { get; }
        int Count { get; }
        ref readonly MasterItemDefinition Get(InventoryItemKind kind);
        ref readonly MasterItemDefinition GetByRawId(ushort rawItemKindId);
        bool TryGet(int rawItemKindId, out MasterItemDefinition definition);
        bool IsPhysicalOnlyCarry(InventoryItemKind kind, byte subId = 0);
        bool IsBucket(InventoryItemKind kind, byte subId = 0);
    }
}
