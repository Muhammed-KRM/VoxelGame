#nullable enable
using System;
using System.Numerics;
using Stratocraft.Contracts.Interaction;
using Stratocraft.Contracts.Items;

namespace Stratocraft.Contracts.Stations
{
    /// <summary>
    /// [B] menusu seffaf yerlesim plani + bilesen yuvalari + yesil tik + montaj animasyonu
    /// hattindaki istasyon turleri (ArchitecturalStationType byte degerleriyle 1:1 uyumlu).
    /// </summary>
    public enum StationBlueprintKind : byte
    {
        None = 0,
        MasonryKiln = 2,
        MasonsChiselTable = 3,
        GlassPotFurnace = 4,
        SteelRebarBench = 5,
        HandQuernStone = 6,
        ConcreteMixingTrough = 7,
        MortarSlakingTrough = 8
    }

    /// <summary>
    /// Istasyon sablonu yasam dongusu durum makinesi (Empty -> PreviewGhost -> PlacedGhost ->
    /// PartialSlots -> ReadyToAssemble -> Assembling -> Completed / Cancelled).
    /// </summary>
    public enum StationBlueprintStage : byte
    {
        Empty = 0,
        PreviewGhost = 1,
        PlacedGhost = 2,
        PartialSlots = 3,
        ReadyToAssemble = 4,
        Assembling = 5,
        Completed = 6,
        Cancelled = 7
    }

    /// <summary>
    /// ActionTraceCategory.Station olaylari icin sabit 0-GC neden kodlari.
    /// </summary>
    public static class StationBlueprintReasonCodes
    {
        public const ushort None = 0;
        public const ushort InvalidKind = 3001;
        public const ushort SiteNotFound = 3002;
        public const ushort InvalidStage = 3003;
        public const ushort WrongMaterial = 3004;
        public const ushort AllSlotsAlreadyFilled = 3005;
        public const ushort MissingRequiredSlots = 3006;
        public const ushort SiteCapacityFull = 3007;
        public const ushort NoActivePreview = 3008;
        public const ushort AlreadyAssembling = 3009;
        public const ushort CancelledByPlayer = 3010;
        public const ushort ZeroQuantity = 3011;
    }

    /// <summary>
    /// Istasyon plani icindeki tek bir hayalet bilesen yuvasinin spesifikasyonu (0-GC).
    /// </summary>
    public readonly struct StationBlueprintSlotSpec
    {
        public readonly byte SlotIndex;
        public readonly string LabelTr;
        public readonly InventoryItemKind PrimaryItem;
        public readonly InventoryItemKind AlternateItem1;
        public readonly InventoryItemKind AlternateItem2;
        public readonly ushort RequiredCount;
        public readonly Vector3 LocalOffset;
        public readonly Vector3 HalfExtents;
        public readonly byte GhostMaterialId;

        public StationBlueprintSlotSpec(
            byte slotIndex,
            string labelTr,
            InventoryItemKind primaryItem,
            InventoryItemKind alternateItem1,
            InventoryItemKind alternateItem2,
            ushort requiredCount,
            Vector3 localOffset,
            Vector3 halfExtents,
            byte ghostMaterialId)
        {
            SlotIndex = slotIndex;
            LabelTr = labelTr ?? string.Empty;
            PrimaryItem = primaryItem;
            AlternateItem1 = alternateItem1;
            AlternateItem2 = alternateItem2;
            RequiredCount = requiredCount == 0 ? (ushort)1 : requiredCount;
            LocalOffset = localOffset;
            HalfExtents = halfExtents;
            GhostMaterialId = ghostMaterialId;
        }

        public bool AcceptsItem(InventoryItemKind item)
        {
            if (item == InventoryItemKind.Empty) return false;
            return item == PrimaryItem ||
                   (AlternateItem1 != InventoryItemKind.Empty && item == AlternateItem1) ||
                   (AlternateItem2 != InventoryItemKind.Empty && item == AlternateItem2);
        }
    }

    /// <summary>
    /// Yerlestirilmis plan icindeki tek bir yuvanin anlik doluluk / yesil tik durumu (0-GC).
    /// </summary>
    public readonly struct StationBlueprintSlotState
    {
        public readonly byte SlotIndex;
        public readonly ushort DeliveredCount;
        public readonly ushort RequiredCount;
        public readonly InventoryItemKind DeliveredItem;

        public bool IsFilled => RequiredCount > 0 && DeliveredCount >= RequiredCount;

        public StationBlueprintSlotState(
            byte slotIndex,
            ushort deliveredCount,
            ushort requiredCount,
            InventoryItemKind deliveredItem)
        {
            SlotIndex = slotIndex;
            DeliveredCount = deliveredCount;
            RequiredCount = requiredCount;
            DeliveredItem = deliveredItem;
        }
    }

    /// <summary>
    /// Yerlestirilmis bir istasyon planinin 0-GC anlik goruntusu (UI, 3B gorsel ve testler icin).
    /// </summary>
    public readonly struct StationBlueprintSnapshot
    {
        public readonly uint SiteId;
        public readonly StationBlueprintKind Kind;
        public readonly StationBlueprintStage Stage;
        public readonly Vector3 WorldPosition;
        public readonly float YawDegrees;
        public readonly byte TotalSlotCount;
        public readonly byte FilledSlotCount;
        public readonly ushort FilledSlotMask;
        public readonly float AssemblyProgress01;
        public readonly float AssemblyDurationSec;
        public readonly uint SpawnedStationEntityId;

        public bool AreAllSlotsFilled => TotalSlotCount > 0 && FilledSlotCount >= TotalSlotCount;
        public bool IsReadyToAssemble => Stage == StationBlueprintStage.ReadyToAssemble;
        public bool IsAssembling => Stage == StationBlueprintStage.Assembling;
        public bool IsCompleted => Stage == StationBlueprintStage.Completed;

        public StationBlueprintSnapshot(
            uint siteId,
            StationBlueprintKind kind,
            StationBlueprintStage stage,
            Vector3 worldPosition,
            float yawDegrees,
            byte totalSlotCount,
            byte filledSlotCount,
            ushort filledSlotMask,
            float assemblyProgress01,
            float assemblyDurationSec,
            uint spawnedStationEntityId = 0u)
        {
            SiteId = siteId;
            Kind = kind;
            Stage = stage;
            WorldPosition = worldPosition;
            YawDegrees = yawDegrees;
            TotalSlotCount = totalSlotCount;
            FilledSlotCount = filledSlotCount;
            FilledSlotMask = filledSlotMask;
            AssemblyProgress01 = assemblyProgress01;
            AssemblyDurationSec = assemblyDurationSec;
            SpawnedStationEntityId = spawnedStationEntityId;
        }

        public bool IsSlotFilled(int slotIndex)
        {
            if (slotIndex < 0 || slotIndex >= TotalSlotCount || slotIndex >= 16) return false;
            return (FilledSlotMask & (1 << slotIndex)) != 0;
        }
    }

    /// <summary>
    /// Bilesen yuvasi teslim sonucu (0-GC).
    /// </summary>
    public readonly struct StationBlueprintDeliveryResult
    {
        public readonly bool Accepted;
        public readonly byte MatchedSlotIndex;
        public readonly ushort ConsumedCount;
        public readonly StationBlueprintStage StageBefore;
        public readonly StationBlueprintStage StageAfter;
        public readonly ushort ReasonCode;
        public readonly string FeedbackMessage;

        public StationBlueprintDeliveryResult(
            bool accepted,
            byte matchedSlotIndex,
            ushort consumedCount,
            StationBlueprintStage stageBefore,
            StationBlueprintStage stageAfter,
            ushort reasonCode,
            string feedbackMessage)
        {
            Accepted = accepted;
            MatchedSlotIndex = matchedSlotIndex;
            ConsumedCount = consumedCount;
            StageBefore = stageBefore;
            StageAfter = stageAfter;
            ReasonCode = reasonCode;
            FeedbackMessage = feedbackMessage ?? string.Empty;
        }
    }

    /// <summary>
    /// StationBlueprintKind <-> ArchitecturalStationType donusum yardimcilari (0-GC).
    /// </summary>
    public static class StationBlueprintKindExtensions
    {
        public static bool IsSupportedArchitecturalStation(StationBlueprintKind kind) => kind switch
        {
            StationBlueprintKind.MasonryKiln => true,
            StationBlueprintKind.MasonsChiselTable => true,
            StationBlueprintKind.GlassPotFurnace => true,
            StationBlueprintKind.SteelRebarBench => true,
            StationBlueprintKind.HandQuernStone => true,
            StationBlueprintKind.ConcreteMixingTrough => true,
            StationBlueprintKind.MortarSlakingTrough => true,
            _ => false
        };

        public static bool TryToArchitecturalStationType(StationBlueprintKind kind, out ArchitecturalStationType stationType)
        {
            switch (kind)
            {
                case StationBlueprintKind.MasonryKiln:
                    stationType = ArchitecturalStationType.MasonryKiln;
                    return true;
                case StationBlueprintKind.MasonsChiselTable:
                    stationType = ArchitecturalStationType.MasonsChiselTable;
                    return true;
                case StationBlueprintKind.GlassPotFurnace:
                    stationType = ArchitecturalStationType.GlassPotFurnace;
                    return true;
                case StationBlueprintKind.SteelRebarBench:
                    stationType = ArchitecturalStationType.SteelRebarBench;
                    return true;
                case StationBlueprintKind.HandQuernStone:
                    stationType = ArchitecturalStationType.HandQuernStone;
                    return true;
                case StationBlueprintKind.ConcreteMixingTrough:
                    stationType = ArchitecturalStationType.ConcreteMixingTrough;
                    return true;
                case StationBlueprintKind.MortarSlakingTrough:
                    stationType = ArchitecturalStationType.MortarSlakingTrough;
                    return true;
                default:
                    stationType = default;
                    return false;
            }
        }

        public static StationBlueprintKind FromArchitecturalStationType(ArchitecturalStationType stationType) => stationType switch
        {
            ArchitecturalStationType.MasonryKiln => StationBlueprintKind.MasonryKiln,
            ArchitecturalStationType.MasonsChiselTable => StationBlueprintKind.MasonsChiselTable,
            ArchitecturalStationType.GlassPotFurnace => StationBlueprintKind.GlassPotFurnace,
            ArchitecturalStationType.SteelRebarBench => StationBlueprintKind.SteelRebarBench,
            ArchitecturalStationType.HandQuernStone => StationBlueprintKind.HandQuernStone,
            ArchitecturalStationType.ConcreteMixingTrough => StationBlueprintKind.ConcreteMixingTrough,
            ArchitecturalStationType.MortarSlakingTrough => StationBlueprintKind.MortarSlakingTrough,
            _ => StationBlueprintKind.None
        };
    }

    /// <summary>
    /// [B] tum istasyonlar icin tekil seffaf yerlesim plani, parca dizme, yesil tik
    /// ve montaj animasyonu servis sozlesmesi (noEngineReferences: true, 0-GC).
    /// </summary>
    public interface IStationBlueprintService
    {
        bool HasActivePreview { get; }
        StationBlueprintKind ActivePreviewKind { get; }
        float ActivePreviewYawDegrees { get; }
        int ActiveSiteCount { get; }

        bool BeginPlacementPreview(StationBlueprintKind kind, float initialYawDeg, int frameIndex = 0);
        bool RotatePreview(float deltaYawDeg = 45f, int frameIndex = 0);
        bool CancelPreview(int frameIndex = 0);

        bool TryCommitPreviewAt(Vector3 worldPosition, out uint siteId, out string feedback, int frameIndex = 0);
        bool TryDeliverMaterial(
            uint siteId,
            InventoryItemKind item,
            ushort count,
            out StationBlueprintDeliveryResult result,
            int frameIndex = 0,
            int preferredSlotIndex = -1);

        bool TryBeginAssembly(uint siteId, out string feedback, int frameIndex = 0);
        int StepAssembly(float deltaTimeSec, Span<StationBlueprintSnapshot> completedOut, int frameIndex = 0);
        bool TryMarkCompletedSpawned(uint siteId, uint spawnedStationEntityId, int frameIndex = 0);
        bool TryCancelOrDismantleSite(uint siteId, out string feedback, int frameIndex = 0);

        bool TryGetSiteSnapshot(uint siteId, out StationBlueprintSnapshot snapshot);
        int CopyActiveSiteSnapshots(Span<StationBlueprintSnapshot> destination);
        int CopySlotSpecs(StationBlueprintKind kind, Span<StationBlueprintSlotSpec> destination);
        bool TryGetSlotState(uint siteId, int slotIndex, out StationBlueprintSlotState slotState);
        bool TryFindSiteNearPoint(Vector3 point, float maxDistanceM, out uint siteId);
    }
}
