#nullable enable
using System;
using Stratocraft.Contracts.Interaction;
using Stratocraft.Contracts.Telemetry;

namespace Stratocraft.Physics.Materials
{
    /// <summary>
    /// ClampKilnWorldInteractable uzerinde oyuncu envanter/ortam yan-durumu.
    /// </summary>
    public struct ClampKilnInteractablePlayerEnv
    {
        public bool HasFlintInInventory;
        public bool HasDryTorchActive;
        public bool IsTorchWetBlocked;
        public bool HasIronTongsReady;
    }

    /// <summary>
    /// Canli sahne (Stage1TimberSiteRigController) ile IWorldInteractable adaptoru arasindaki ince dikis.
    /// </summary>
    public interface IClampKilnSiteBackend
    {
        bool TryReadClampKilnState(uint kilnId, out ClampKilnRecord kiln, out ClampKilnInteractablePlayerEnv env);
        InteractionExecutionResult ExecuteClampKilnCommandAtSite(uint kilnId, in InteractionContext ctx, in InteractionCommandSpec command);
    }

    /// <summary>
    /// Faz 2 (DOK4 §5): ClampKiln IWorldInteractable adaptoru.
    /// Hem bagimsiz (headless/test) ClampKilnRecord uzerinde hem de IClampKilnSiteBackend uzerinden
    /// canli sahne ocaklarinda calisir; her gecis ve red olayini ActionTraceCategory.Station olarak kaydeder.
    /// </summary>
    public sealed class ClampKilnWorldInteractable : IWorldInteractable
    {
        private ClampKilnRecord _localRecord;
        private ClampKilnInteractablePlayerEnv _localEnv;
        private readonly IClampKilnSiteBackend? _siteBackend;
        private IActionTraceSink? _traceSink;

        public uint InteractableEntityId { get; private set; }
        public byte CrosshairTargetKindCode => ClampKilnEvalInput.TargetKindClampKiln;
        public bool IsDismantled { get; private set; }
        public int RefundedFuelOnDismantle { get; private set; }
        public int LastUnloadedBrickCount { get; private set; }
        public int LastDepositedBrickCount { get; private set; }
        public int LastWithdrawnUnfiredCount { get; private set; }
        public int LastConsumedHotbarCount { get; private set; }

        public ref ClampKilnRecord LocalRecordRef => ref _localRecord;
        public ref ClampKilnInteractablePlayerEnv LocalEnvRef => ref _localEnv;

        public ClampKilnWorldInteractable(
            uint kilnEntityId,
            in ClampKilnRecord initialRecord = default,
            IActionTraceSink? traceSink = null,
            IClampKilnSiteBackend? siteBackend = null)
        {
            InteractableEntityId = kilnEntityId;
            _localRecord = initialRecord;
            _traceSink = traceSink;
            _siteBackend = siteBackend;
        }

        public void BindSiteEntity(uint kilnEntityId) => InteractableEntityId = kilnEntityId;
        public void SetTraceSink(IActionTraceSink? traceSink) => _traceSink = traceSink;

        public ClampKilnFsmState CurrentFsmState
        {
            get
            {
                if (_siteBackend != null && _siteBackend.TryReadClampKilnState(InteractableEntityId, out ClampKilnRecord k, out _))
                {
                    return ClampKilnEvaluator.ResolveState(in k);
                }
                return ClampKilnEvaluator.ResolveState(in _localRecord);
            }
        }

        public void Evaluate(in InteractionContext ctx, ref InteractionEvaluation evaluation)
        {
            ClampKilnRecord record = _localRecord;
            ClampKilnInteractablePlayerEnv env = _localEnv;
            if (_siteBackend != null && !_siteBackend.TryReadClampKilnState(InteractableEntityId, out record, out env))
            {
                evaluation.Clear();
                return;
            }

            ClampKilnEvalInput input = ClampKilnEvalInput.FromInteractionContext(
                kilnEntityId: InteractableEntityId,
                kiln: in record,
                ctx: in ctx,
                hasFlintInInventory: env.HasFlintInInventory,
                hasDryTorchActive: env.HasDryTorchActive,
                isTorchWetBlocked: env.IsTorchWetBlocked,
                hasIronTongsReady: env.HasIronTongsReady);

            ClampKilnEvaluator.Evaluate(in record, in input, ref evaluation);
        }

        public InteractionExecutionResult Execute(in InteractionContext ctx, in InteractionCommandSpec command)
        {
            LastUnloadedBrickCount = 0;
            LastDepositedBrickCount = 0;
            LastWithdrawnUnfiredCount = 0;
            LastConsumedHotbarCount = 0;

            if (_siteBackend != null)
            {
                return _siteBackend.ExecuteClampKilnCommandAtSite(InteractableEntityId, in ctx, in command);
            }

            ClampKilnFsmState beforeState = ClampKilnEvaluator.ResolveState(in _localRecord);
            ClampKilnEvalInput input = ClampKilnEvalInput.FromInteractionContext(
                kilnEntityId: InteractableEntityId,
                kiln: in _localRecord,
                ctx: in ctx,
                hasFlintInInventory: _localEnv.HasFlintInInventory,
                hasDryTorchActive: _localEnv.HasDryTorchActive,
                isTorchWetBlocked: _localEnv.IsTorchWetBlocked,
                hasIronTongsReady: _localEnv.HasIronTongsReady);

            if (!command.IsExecutable)
            {
                ushort reason = command.ReasonCode != InteractionReasonCodes.None
                    ? command.ReasonCode
                    : InteractionReasonCodes.CommandBlockedByEvaluation;
                string blockedMsg = ClampKilnEvaluator.BuildBlockedFeedback(in _localRecord, in input, reason);
                RecordStationTrace(in ctx, command.CommandCode, beforeState, beforeState, reason, 0, ActionTraceOutcome.Blocked);
                return InteractionExecutionResult.Blocked(reason, (byte)beforeState, blockedMsg);
            }

            var code = (ClampKilnCommandCode)command.CommandCode;
            bool ok = false;
            int payload = 0;
            string msg = string.Empty;

            switch (code)
            {
                case ClampKilnCommandCode.LoadDryBricks:
                case ClampKilnCommandCode.ForceLoadWetBricks:
                {
                    int free = Math.Max(0, BrickAndCeramicProcessCore.MaxClampKilnBricks - _localRecord.TotalLoadedBricks);
                    int toLoad = Math.Min((int)input.CarriedCount, free);
                    float moist = ClampKilnEvaluator.NormalizeCarriedBrickMoisture(input.CarriedMoisture01);
                    bool forceWet = code == ClampKilnCommandCode.ForceLoadWetBricks;
                    bool wetWarn = false;
                    ok = toLoad > 0 && BrickAndCeramicProcessCore.TryLoadBricksIntoClampKiln(
                        ref _localRecord, toLoad, moist, input.CarriedIsTile, confirmWetLoadOverride: forceWet, out wetWarn);
                    if (ok)
                    {
                        LastDepositedBrickCount = toLoad;
                        payload = toLoad;
                        msg = wetWarn
                            ? $"ZORLA YUKLENDI: {toLoad}x islak tugla ({_localRecord.TotalLoadedBricks}/64) — 100-204C buhar patlamasi riski!"
                            : $"{toLoad}x kuru tugla dizildi ({_localRecord.TotalLoadedBricks}/64).";
                    }
                    break;
                }
                case ClampKilnCommandCode.WithdrawUnfiredBricks:
                {
                    ok = BrickAndCeramicProcessCore.TryWithdrawUnfiredBricksFromClampKiln(
                        ref _localRecord, input.MaxUnfiredWithdrawTake, out int wd, out _, out _);
                    if (ok)
                    {
                        LastWithdrawnUnfiredCount = wd;
                        payload = wd;
                        msg = $"{wd}x pismemis tugla geri alindi (Kalan: {_localRecord.TotalLoadedBricks}/64).";
                    }
                    break;
                }
                case ClampKilnCommandCode.AddFuel:
                case ClampKilnCommandCode.AddFuelBatch4:
                {
                    int maxWanted = code == ClampKilnCommandCode.AddFuelBatch4
                        ? Math.Min(4, Math.Max(1, (int)input.ActiveHotbarCount))
                        : 1;
                    int addable = Math.Min(maxWanted, Math.Max(0, 64 - _localRecord.FuelUnitsLoaded));
                    ok = addable > 0 && BrickAndCeramicProcessCore.TryAddFuelToClampKiln(ref _localRecord, addable);
                    if (ok)
                    {
                        LastConsumedHotbarCount = input.IsCreativeMode ? 0 : addable;
                        payload = addable;
                        int req = ClampKilnEvaluator.ComputeEffectiveRequiredFuel(in _localRecord);
                        msg = (_localRecord.MudSealed || _localRecord.IsPermanentMasonryKiln)
                            ? $"Ates agzindan +{addable} yakit eklendi (Yakit: {_localRecord.FuelUnitsLoaded}/{req}, siva korundu)."
                            : $"+{addable} yakit eklendi (Yakit: {_localRecord.FuelUnitsLoaded}/{req}).";
                    }
                    break;
                }
                case ClampKilnCommandCode.SealWithMud:
                {
                    ok = !_localRecord.MudSealed && BrickAndCeramicProcessCore.TryMudSealClampKiln(ref _localRecord);
                    if (ok)
                    {
                        LastConsumedHotbarCount = input.IsCreativeMode ? 0 : 1;
                        payload = 1;
                        msg = "Dis kabuk camurla sivandi (950C tavan; ates agzi yakit eklemeye acik kaldi).";
                    }
                    break;
                }
                case ClampKilnCommandCode.UnsealMud:
                {
                    ok = _localRecord.MudSealed && BrickAndCeramicProcessCore.TryMudSealClampKiln(ref _localRecord);
                    if (ok)
                    {
                        payload = 1;
                        msg = "Camur siva acildi — artik tugla ekleyebilir veya geri alabilirsiniz.";
                    }
                    break;
                }
                case ClampKilnCommandCode.IgniteSealed950C:
                case ClampKilnCommandCode.IgniteUnsealed720C:
                {
                    ok = BrickAndCeramicProcessCore.TryIgniteKiln(ref _localRecord);
                    if (ok)
                    {
                        payload = code == ClampKilnCommandCode.IgniteSealed950C ? 950 : 720;
                        msg = code == ClampKilnCommandCode.IgniteSealed950C
                            ? "Sahra Ocagi ateslendi (950C terakota pisirme basladi)."
                            : "Sahra Ocagi sivasiz ateslendi (720C yarim pisirme siniri!).";
                    }
                    break;
                }
                case ClampKilnCommandCode.UnloadCoolBricks:
                case ClampKilnCommandCode.UnloadHotWithTongs:
                {
                    bool useTongs = code == ClampKilnCommandCode.UnloadHotWithTongs &&
                                    (input.HasIronTongsReady || input.IsCreativeMode);
                    KilnUnloadAttemptResult res = BrickAndCeramicProcessCore.TryUnloadFiredBricks(
                        ref _localRecord, Math.Max(1, input.FreeFiredUnloadHands), usingIronTongs: useTongs);
                    ok = res.Succeeded && res.UnloadedCount > 0;
                    if (ok)
                    {
                        LastUnloadedBrickCount = res.UnloadedCount;
                        payload = res.UnloadedCount;
                        msg = $"{res.UnloadedCount}x pismis urun alindi (Kalan: {res.RemainingInKiln}).";
                    }
                    break;
                }
                case ClampKilnCommandCode.DismantleEmptyKiln:
                {
                    if (_localRecord.TotalLoadedBricks <= 0 || _localRecord.IsFiringComplete)
                    {
                        ok = BrickAndCeramicProcessCore.TryDismantleClampKiln(in _localRecord, out _);
                        if (ok)
                        {
                            IsDismantled = true;
                            RefundedFuelOnDismantle = !_localRecord.IsFiringComplete ? _localRecord.FuelUnitsLoaded : 0;
                            payload = RefundedFuelOnDismantle;
                            msg = "Bos Sahra Ocagi sokuldu.";
                        }
                    }
                    break;
                }
            }

            ClampKilnFsmState afterState = ClampKilnEvaluator.ResolveState(in _localRecord);
            if (!ok)
            {
                RecordStationTrace(in ctx, command.CommandCode, beforeState, afterState, InteractionReasonCodes.CommandBlockedByEvaluation, 0, ActionTraceOutcome.FailedValidation);
                return InteractionExecutionResult.FailedValidation(InteractionReasonCodes.CommandBlockedByEvaluation, (byte)beforeState, "Ocak komutu dogrulamayi gecemedi.");
            }

            RecordStationTrace(in ctx, command.CommandCode, beforeState, afterState, InteractionReasonCodes.None, payload, ActionTraceOutcome.Executed);
            return InteractionExecutionResult.Executed((byte)beforeState, (byte)afterState, msg, payload);
        }

        private void RecordStationTrace(
            in InteractionContext ctx,
            byte chosenCommandCode,
            ClampKilnFsmState beforeState,
            ClampKilnFsmState afterState,
            ushort reasonCode,
            int numericPayload,
            ActionTraceOutcome outcome)
        {
            if (_traceSink == null) return;
            ActionTraceEvent evt = ActionTraceEvent.Create(
                category: ActionTraceCategory.Station,
                frameIndex: ctx.FrameIndex,
                targetId: InteractableEntityId,
                oldState: (byte)beforeState,
                newState: (byte)afterState,
                reasonCode: reasonCode,
                numericPayload: numericPayload,
                outcome: outcome,
                inputActionCode: chosenCommandCode,
                targetKindCode: ClampKilnEvalInput.TargetKindClampKiln,
                heldItemKindId: ctx.CarriedTotalCount > 0 ? (ushort)ctx.CarriedPrimaryItem : (ushort)ctx.ActiveHotbarItem,
                heldCount: ctx.CarriedTotalCount > 0 ? ctx.CarriedTotalCount : ctx.ActiveHotbarCount,
                carryKindCode: ctx.ActiveCarryKindCode,
                chosenCommandCode: chosenCommandCode);
            _traceSink.Record(in evt);
        }
    }
}
