#nullable enable
using System;

namespace Stratocraft.Contracts.Telemetry
{
    /// <summary>
    /// Olay-bazli telemetri izleme kategorileri (0-GC sabit etiket eslemeli).
    /// </summary>
    public enum ActionTraceCategory : byte
    {
        Interact = 0,
        Carry = 1,
        Station = 2,
        Collapse = 3,
        Settings = 4
    }

    /// <summary>
    /// Etkilesim veya sistem olayinin sonuc kodu (DOK4 §3.1).
    /// </summary>
    public enum ActionTraceOutcome : byte
    {
        None = 0,
        Executed = 1,
        Blocked = 2,
        NoTarget = 3,
        Cancelled = 4,
        RejectedByModal = 5,
        FailedValidation = 6
    }

    /// <summary>
    /// ActionTrace enum sabitleri icin sifir-tahsisli (0-GC) metin etiket cozucusu.
    /// </summary>
    public static class ActionTraceLabels
    {
        public static string GetCategoryTag(ActionTraceCategory category) => category switch
        {
            ActionTraceCategory.Interact => "[INTERACT]",
            ActionTraceCategory.Carry => "[CARRY]",
            ActionTraceCategory.Station => "[STATION]",
            ActionTraceCategory.Collapse => "[COLLAPSE]",
            ActionTraceCategory.Settings => "[SETTINGS]",
            _ => string.Empty
        };

        public static string GetOutcomeLabel(ActionTraceOutcome outcome) => outcome switch
        {
            ActionTraceOutcome.None => "NONE",
            ActionTraceOutcome.Executed => "EXECUTED",
            ActionTraceOutcome.Blocked => "BLOCKED",
            ActionTraceOutcome.NoTarget => "NO_TARGET",
            ActionTraceOutcome.Cancelled => "CANCELLED",
            ActionTraceOutcome.RejectedByModal => "REJECTED_BY_MODAL",
            ActionTraceOutcome.FailedValidation => "FAILED_VALIDATION",
            _ => string.Empty
        };
    }

    /// <summary>
    /// Sabit boyutlu (0-GC) olay izleme kaydi.
    /// Hem DOK4 §3.1 InteractionRouter alanlarini hem de [INTERACT]/[CARRY]/[STATION]/[COLLAPSE]/[SETTINGS]
    /// olay payload'unu (TargetId, OldState, NewState, ReasonCode, NumericPayload) tek deger tipinde tasir.
    /// </summary>
    public readonly struct ActionTraceEvent
    {
        public readonly ulong SequenceId;
        public readonly int FrameIndex;
        public readonly long UtcTicks;
        public readonly ActionTraceCategory Category;
        public readonly byte InputActionCode;
        public readonly byte TargetKindCode;
        public readonly uint TargetEntityId;
        public readonly ushort HeldItemKindId;
        public readonly ushort HeldCount;
        public readonly byte CarryKindCode;
        public readonly byte EvaluatedBadgeCount;
        public readonly byte ChosenCommandCode;
        public readonly ActionTraceOutcome Outcome;
        public readonly byte StationStateBefore;
        public readonly byte StationStateAfter;
        public readonly ushort DetailReasonCode;
        public readonly int NumericPayload;

        public uint TargetId => TargetEntityId;
        public byte OldState => StationStateBefore;
        public byte NewState => StationStateAfter;
        public ushort ReasonCode => DetailReasonCode;

        public ActionTraceEvent(
            ulong sequenceId,
            int frameIndex,
            long utcTicks,
            byte inputActionCode,
            byte targetKindCode,
            uint targetEntityId,
            ushort heldItemKindId,
            ushort heldCount,
            byte carryKindCode,
            byte evaluatedBadgeCount,
            byte chosenCommandCode,
            ActionTraceOutcome outcome,
            byte stationStateBefore = 0,
            byte stationStateAfter = 0,
            ushort detailReasonCode = 0,
            ActionTraceCategory category = ActionTraceCategory.Interact,
            int numericPayload = 0)
        {
            SequenceId = sequenceId;
            FrameIndex = frameIndex;
            UtcTicks = utcTicks;
            Category = category;
            InputActionCode = inputActionCode;
            TargetKindCode = targetKindCode;
            TargetEntityId = targetEntityId;
            HeldItemKindId = heldItemKindId;
            HeldCount = heldCount;
            CarryKindCode = carryKindCode;
            EvaluatedBadgeCount = evaluatedBadgeCount;
            ChosenCommandCode = chosenCommandCode;
            Outcome = outcome;
            StationStateBefore = stationStateBefore;
            StationStateAfter = stationStateAfter;
            DetailReasonCode = detailReasonCode;
            NumericPayload = numericPayload;
        }

        public static ActionTraceEvent Create(
            ActionTraceCategory category,
            int frameIndex,
            uint targetId,
            byte oldState,
            byte newState,
            ushort reasonCode,
            int numericPayload = 0,
            ActionTraceOutcome outcome = ActionTraceOutcome.Executed,
            byte inputActionCode = 0,
            byte targetKindCode = 0,
            ushort heldItemKindId = 0,
            ushort heldCount = 0,
            byte carryKindCode = 0,
            byte evaluatedBadgeCount = 0,
            byte chosenCommandCode = 0,
            long utcTicks = 0L)
        {
            return new ActionTraceEvent(
                sequenceId: 0UL,
                frameIndex: frameIndex,
                utcTicks: utcTicks,
                inputActionCode: inputActionCode,
                targetKindCode: targetKindCode,
                targetEntityId: targetId,
                heldItemKindId: heldItemKindId,
                heldCount: heldCount,
                carryKindCode: carryKindCode,
                evaluatedBadgeCount: evaluatedBadgeCount,
                chosenCommandCode: chosenCommandCode,
                outcome: outcome,
                stationStateBefore: oldState,
                stationStateAfter: newState,
                detailReasonCode: reasonCode,
                category: category,
                numericPayload: numericPayload);
        }

        public ActionTraceEvent WithSequence(ulong sequenceId, long utcTicks)
        {
            return new ActionTraceEvent(
                sequenceId: sequenceId,
                frameIndex: FrameIndex,
                utcTicks: utcTicks,
                inputActionCode: InputActionCode,
                targetKindCode: TargetKindCode,
                targetEntityId: TargetEntityId,
                heldItemKindId: HeldItemKindId,
                heldCount: HeldCount,
                carryKindCode: CarryKindCode,
                evaluatedBadgeCount: EvaluatedBadgeCount,
                chosenCommandCode: ChosenCommandCode,
                outcome: Outcome,
                stationStateBefore: StationStateBefore,
                stationStateAfter: StationStateAfter,
                detailReasonCode: DetailReasonCode,
                category: Category,
                numericPayload: NumericPayload);
        }
    }

    /// <summary>
    /// Sifir-GC olay izleme hedefi sozlesmesi (DOK4 §3.1).
    /// </summary>
    public interface IActionTraceSink
    {
        void Record(in ActionTraceEvent evt);
        int CopyRecent(Span<ActionTraceEvent> destination);
    }
}
