#nullable enable
using System;
using System.Numerics;
using Stratocraft.Contracts.Items;
using Stratocraft.Contracts.Telemetry;

namespace Stratocraft.Contracts.Interaction
{
    /// <summary>
    /// Kanonik mimari istasyon turleri (Stage1TimberSiteRigController byte degerleriyle 1:1 uyumlu: 2..8).
    /// Stratocraft.Contracts icinde sifir Unity bagimliligiyla (noEngineReferences: true) yasar.
    /// </summary>
    public enum ArchitecturalStationType : byte
    {
        MasonryKiln = 2,
        MasonsChiselTable = 3,
        GlassPotFurnace = 4,
        SteelRebarBench = 5,
        HandQuernStone = 6,
        ConcreteMixingTrough = 7,
        MortarSlakingTrough = 8
    }

    /// <summary>
    /// Tek merkezli etkilesim komut turleri (Prompt == Action sozlesmesinin anahtari).
    /// </summary>
    public enum InteractionCommandKind : byte
    {
        None = 0,
        PrimaryUseE = 1,        // [E]
        AlternateUseShiftE = 2, // [Shift+E]
        SecondaryRmb = 3,       // [RMB]
        DismantleK = 4,         // [K]
        EmergencyDropG = 5,     // [G]
        SlowPlaceX = 6,         // [X]
        DropQ = 7,              // [Q]
        RotateOrCycleR = 8,     // [R]
        HoldPrimaryE = 9        // [E Basili]
    }

    /// <summary>
    /// ActionTraceCategory.Interact &amp; Station olaylari icin standart neden kodlari (0-GC).
    /// </summary>
    public static class InteractionReasonCodes
    {
        public const ushort None = 0;
        public const ushort NoCrosshairTarget = 1;
        public const ushort OutOfReach = 2;
        public const ushort OccludedByWorld = 3;
        public const ushort ModalBlocked = 4;
        public const ushort NoMatchingCommand = 5;
        public const ushort CommandBlockedByEvaluation = 6;
        public const ushort HoldNotCompleted = 7;
        public const ushort HandsOccupied = 8;
        public const ushort MissingFuel = 9;
        public const ushort MissingBricks = 10;
        public const ushort MissingIgniter = 11;
        public const ushort WetBrickBlocked = 12;
        public const ushort TargetAlreadySealed = 13;
        public const ushort TargetNotSealed = 14;
        public const ushort InventoryFull = 15;
        public const ushort LookingAwayRejectedDec01 = 16;
    }

    /// <summary>
    /// 0-GC evrensel 0-Tofu rozet spesifikasyonu.
    /// Hem HUD cizimi hem de InteractionRouter komut dagitimi ayni rozet kaydini tuketir (Prompt == Action).
    /// </summary>
    public readonly struct InteractionBadgeSpec
    {
        public readonly InteractionCommandKind CommandKind;
        public readonly byte CommandCode;
        public readonly byte PromptCategoryCode; // 0=GroundItem, 1=Station, 2=Structure, 3=Terrain, 4=VehicleMachine, 5=BlockedReason
        public readonly byte ActionGlyphCode;    // 0..13 (WorldInteractionPromptBuilder piksel atlas yuvalari)
        public readonly string KeyBadge;
        public readonly string ShortLabel;
        public readonly byte PriorityRank;       // 1=Kilit/Engel, 2=Birincil, 3=Ikincil, 4=Sok/Birak
        public readonly bool IsBlocked;
        public readonly bool RequiresHold;
        public readonly float HoldDurationSec;
        public readonly ushort ReasonCode;

        public bool IsExecutable => CommandKind != InteractionCommandKind.None && !IsBlocked;

        public InteractionBadgeSpec(
            InteractionCommandKind commandKind,
            byte commandCode,
            byte promptCategoryCode,
            byte actionGlyphCode,
            string keyBadge,
            string shortLabel,
            byte priorityRank = 2,
            bool isBlocked = false,
            bool requiresHold = false,
            float holdDurationSec = 0f,
            ushort reasonCode = InteractionReasonCodes.None)
        {
            CommandKind = commandKind;
            CommandCode = commandCode;
            PromptCategoryCode = promptCategoryCode;
            ActionGlyphCode = actionGlyphCode;
            KeyBadge = keyBadge ?? string.Empty;
            ShortLabel = shortLabel ?? string.Empty;
            PriorityRank = priorityRank == 0 ? (byte)2 : priorityRank;
            IsBlocked = isBlocked;
            RequiresHold = requiresHold;
            HoldDurationSec = holdDurationSec < 0f ? 0f : holdDurationSec;
            ReasonCode = reasonCode;
        }
    }

    /// <summary>
    /// Evaluate() asamasindan turetilen kesin komut spesifikasyonu.
    /// InteractionRouter yalnizca bu spesifikasyonu Execute()'a iletir (Prompt == Action garantisi).
    /// </summary>
    public readonly struct InteractionCommandSpec
    {
        public readonly InteractionCommandKind Kind;
        public readonly byte CommandCode;
        public readonly byte PriorityRank;
        public readonly bool IsBlocked;
        public readonly bool RequiresHold;
        public readonly float HoldDurationSec;
        public readonly ushort ReasonCode;
        public readonly string KeyBadge;
        public readonly string ShortLabel;

        public bool IsValid => Kind != InteractionCommandKind.None;
        public bool IsExecutable => IsValid && !IsBlocked;

        public InteractionCommandSpec(
            InteractionCommandKind kind,
            byte commandCode,
            byte priorityRank,
            bool isBlocked,
            bool requiresHold,
            float holdDurationSec,
            ushort reasonCode,
            string keyBadge,
            string shortLabel)
        {
            Kind = kind;
            CommandCode = commandCode;
            PriorityRank = priorityRank == 0 ? (byte)2 : priorityRank;
            IsBlocked = isBlocked;
            RequiresHold = requiresHold;
            HoldDurationSec = holdDurationSec < 0f ? 0f : holdDurationSec;
            ReasonCode = reasonCode;
            KeyBadge = keyBadge ?? string.Empty;
            ShortLabel = shortLabel ?? string.Empty;
        }

        public static InteractionCommandSpec FromBadge(in InteractionBadgeSpec badge)
        {
            return new InteractionCommandSpec(
                kind: badge.CommandKind,
                commandCode: badge.CommandCode,
                priorityRank: badge.PriorityRank,
                isBlocked: badge.IsBlocked,
                requiresHold: badge.RequiresHold,
                holdDurationSec: badge.HoldDurationSec,
                reasonCode: badge.ReasonCode,
                keyBadge: badge.KeyBadge,
                shortLabel: badge.ShortLabel);
        }
    }

    /// <summary>
    /// Etkilesim anindaki anlik oyuncu, nisangah ve tasima baglami (0-GC readonly struct).
    /// </summary>
    public readonly struct InteractionContext
    {
        public readonly Vector3 CameraOrigin;
        public readonly Vector3 CameraForward;
        public readonly Vector3 HitPoint;
        public readonly Vector3 HitNormal;
        public readonly float HitDistanceM;
        public readonly bool HasDirectCrosshairHit;
        public readonly InventoryItemKind ActiveHotbarItem;
        public readonly ushort ActiveHotbarCount;
        public readonly byte ActiveCarryKindCode;
        public readonly InventoryItemKind CarriedPrimaryItem;
        public readonly ushort CarriedTotalCount;
        public readonly float CarriedMoisture01;
        public readonly bool HasHandsOccupied;
        public readonly bool IsCreativeMode;
        public readonly bool IsShiftHeld;
        public readonly float HoldElapsedSec;
        public readonly int FrameIndex;

        public InteractionContext(
            Vector3 cameraOrigin,
            Vector3 cameraForward,
            Vector3 hitPoint,
            Vector3 hitNormal,
            float hitDistanceM,
            bool hasDirectCrosshairHit = true,
            InventoryItemKind activeHotbarItem = InventoryItemKind.Empty,
            ushort activeHotbarCount = 0,
            byte activeCarryKindCode = 0,
            InventoryItemKind carriedPrimaryItem = InventoryItemKind.Empty,
            ushort carriedTotalCount = 0,
            float carriedMoisture01 = 0f,
            bool hasHandsOccupied = false,
            bool isCreativeMode = false,
            bool isShiftHeld = false,
            float holdElapsedSec = 0f,
            int frameIndex = 0)
        {
            CameraOrigin = cameraOrigin;
            CameraForward = cameraForward;
            HitPoint = hitPoint;
            HitNormal = hitNormal;
            HitDistanceM = hitDistanceM;
            HasDirectCrosshairHit = hasDirectCrosshairHit;
            ActiveHotbarItem = activeHotbarItem;
            ActiveHotbarCount = activeHotbarCount;
            ActiveCarryKindCode = activeCarryKindCode;
            CarriedPrimaryItem = carriedPrimaryItem;
            CarriedTotalCount = carriedTotalCount;
            CarriedMoisture01 = carriedMoisture01;
            HasHandsOccupied = hasHandsOccupied || activeCarryKindCode != 0 || carriedTotalCount > 0;
            IsCreativeMode = isCreativeMode;
            IsShiftHeld = isShiftHeld;
            HoldElapsedSec = holdElapsedSec;
            FrameIndex = frameIndex;
        }
    }

    /// <summary>
    /// 0-GC sabit 8 yuvali Prompt == Action degerlendirme paketi.
    /// Hem WorldInteractionPromptBuilder hem de InteractionRouter ayni degerlendirmeyi okur.
    /// </summary>
    public struct InteractionEvaluation
    {
        public const int MaxBadges = 8;

        public string HeaderTitle;
        public uint TargetEntityId;
        public byte TargetKindCode;
        public byte TargetStateCode;
        public int BadgeCount;
        public InteractionBadgeSpec B0, B1, B2, B3, B4, B5, B6, B7;
        public float ActiveHoldProgress01;
        public string ActiveHoldLabel;
        public byte ActiveHoldGlyphCode;

        public void Clear(
            string headerTitle = "",
            uint targetEntityId = 0u,
            byte targetKindCode = 0,
            byte targetStateCode = 0)
        {
            HeaderTitle = headerTitle ?? string.Empty;
            TargetEntityId = targetEntityId;
            TargetKindCode = targetKindCode;
            TargetStateCode = targetStateCode;
            BadgeCount = 0;
            ActiveHoldProgress01 = -1f;
            ActiveHoldLabel = string.Empty;
            ActiveHoldGlyphCode = 0;
        }

        public void SetActiveHold(float progress01, string label, byte glyphCode = 11)
        {
            ActiveHoldProgress01 = progress01 > 1f ? 1f : progress01;
            ActiveHoldLabel = label ?? string.Empty;
            ActiveHoldGlyphCode = glyphCode;
        }

        public bool TryAddBadge(in InteractionBadgeSpec badge)
        {
            switch (BadgeCount)
            {
                case 0: B0 = badge; BadgeCount = 1; return true;
                case 1: B1 = badge; BadgeCount = 2; return true;
                case 2: B2 = badge; BadgeCount = 3; return true;
                case 3: B3 = badge; BadgeCount = 4; return true;
                case 4: B4 = badge; BadgeCount = 5; return true;
                case 5: B5 = badge; BadgeCount = 6; return true;
                case 6: B6 = badge; BadgeCount = 7; return true;
                case 7: B7 = badge; BadgeCount = 8; return true;
                default: return false;
            }
        }

        public readonly InteractionBadgeSpec this[int index] => index switch
        {
            0 => B0,
            1 => B1,
            2 => B2,
            3 => B3,
            4 => B4,
            5 => B5,
            6 => B6,
            7 => B7,
            _ => throw new ArgumentOutOfRangeException(nameof(index))
        };

        public readonly int CopyBadgesTo(Span<InteractionBadgeSpec> destination)
        {
            int count = BadgeCount < destination.Length ? BadgeCount : destination.Length;
            for (int i = 0; i < count; i++)
            {
                destination[i] = this[i];
            }
            return count;
        }

        /// <summary>
        /// Verilen komut turu icin Evaluate() tarafindan uretilmis en yuksek oncelikli rozeti
        /// (en kucuk PriorityRank; esitlikte engelli olmayan) dondurur.
        /// </summary>
        public readonly bool TryResolveCommand(InteractionCommandKind kind, out InteractionCommandSpec command)
        {
            command = default;
            if (kind == InteractionCommandKind.None || BadgeCount <= 0)
            {
                return false;
            }

            bool found = false;
            InteractionBadgeSpec best = default;
            for (int i = 0; i < BadgeCount; i++)
            {
                InteractionBadgeSpec cand = this[i];
                if (cand.CommandKind != kind) continue;
                if (!found ||
                    cand.PriorityRank < best.PriorityRank ||
                    (cand.PriorityRank == best.PriorityRank && !cand.IsBlocked && best.IsBlocked))
                {
                    best = cand;
                    found = true;
                }
            }

            if (!found)
            {
                return false;
            }

            command = InteractionCommandSpec.FromBadge(in best);
            return true;
        }

        public readonly bool HasExecutableCommand(InteractionCommandKind kind)
        {
            return TryResolveCommand(kind, out InteractionCommandSpec cmd) && cmd.IsExecutable;
        }

        public readonly bool HasBlockedCommand(InteractionCommandKind kind, out ushort reasonCode)
        {
            if (TryResolveCommand(kind, out InteractionCommandSpec cmd) && cmd.IsBlocked)
            {
                reasonCode = cmd.ReasonCode;
                return true;
            }
            reasonCode = InteractionReasonCodes.None;
            return false;
        }
    }

    /// <summary>
    /// Etkilesim yurutme sonucu (0-GC readonly struct + ActionTrace eslemeli).
    /// </summary>
    public readonly struct InteractionExecutionResult
    {
        public readonly bool Consumed;
        public readonly bool Succeeded;
        public readonly ActionTraceOutcome Outcome;
        public readonly byte StateBefore;
        public readonly byte StateAfter;
        public readonly ushort ReasonCode;
        public readonly int NumericPayload;
        public readonly string FeedbackMessage;

        public InteractionExecutionResult(
            bool consumed,
            bool succeeded,
            ActionTraceOutcome outcome,
            byte stateBefore = 0,
            byte stateAfter = 0,
            ushort reasonCode = InteractionReasonCodes.None,
            int numericPayload = 0,
            string feedbackMessage = "")
        {
            Consumed = consumed;
            Succeeded = succeeded;
            Outcome = outcome;
            StateBefore = stateBefore;
            StateAfter = stateAfter;
            ReasonCode = reasonCode;
            NumericPayload = numericPayload;
            FeedbackMessage = feedbackMessage ?? string.Empty;
        }

        public static InteractionExecutionResult Executed(
            byte stateBefore = 0,
            byte stateAfter = 0,
            string feedbackMessage = "",
            int numericPayload = 0,
            ushort reasonCode = InteractionReasonCodes.None)
            => new InteractionExecutionResult(true, true, ActionTraceOutcome.Executed, stateBefore, stateAfter, reasonCode, numericPayload, feedbackMessage);

        public static InteractionExecutionResult Blocked(
            ushort reasonCode,
            byte currentState = 0,
            string feedbackMessage = "",
            int numericPayload = 0)
            => new InteractionExecutionResult(true, false, ActionTraceOutcome.Blocked, currentState, currentState, reasonCode, numericPayload, feedbackMessage);

        public static InteractionExecutionResult NoTarget(
            ushort reasonCode = InteractionReasonCodes.NoCrosshairTarget,
            string feedbackMessage = "")
            => new InteractionExecutionResult(false, false, ActionTraceOutcome.NoTarget, 0, 0, reasonCode, 0, feedbackMessage);

        public static InteractionExecutionResult RejectedByModal(
            ushort reasonCode = InteractionReasonCodes.ModalBlocked)
            => new InteractionExecutionResult(false, false, ActionTraceOutcome.RejectedByModal, 0, 0, reasonCode, 0, string.Empty);

        public static InteractionExecutionResult FailedValidation(
            ushort reasonCode,
            byte currentState = 0,
            string feedbackMessage = "")
            => new InteractionExecutionResult(true, false, ActionTraceOutcome.FailedValidation, currentState, currentState, reasonCode, 0, feedbackMessage);
    }

    /// <summary>
    /// Dunya nesneleri ve istasyonlar icin tek Prompt == Action etkilesim sozlesmesi.
    /// </summary>
    public interface IWorldInteractable
    {
        uint InteractableEntityId { get; }
        byte CrosshairTargetKindCode { get; }

        void Evaluate(in InteractionContext ctx, ref InteractionEvaluation evaluation);
        InteractionExecutionResult Execute(in InteractionContext ctx, in InteractionCommandSpec command);

        void OnHoverEnter(in InteractionContext ctx) { }
        void OnHoverExit(uint previousEntityId) { }
    }

    /// <summary>
    /// Stratocraft.UI ile Stratocraft.Interaction arasinda dongusuz modal girdi kilidi dikisi.
    /// </summary>
    public interface IModalInputGate
    {
        bool IsWorldInputBlocked { get; }
        bool IsTypingInSearchField { get; }
        string ActiveModalName { get; }
    }

    /// <summary>
    /// Donanim / Unity.InputSystem / QA sanal girdi soyutlamasi (noEngineReferences: true).
    /// </summary>
    public interface IPlayerInputSource
    {
        bool GetKeyDown(int keyCode);
        bool GetKey(int keyCode);
        bool GetKeyUp(int keyCode);
        bool GetMouseButtonDown(int button);
        bool GetMouseButton(int button);
        bool IsShiftHeld { get; }
    }
}
