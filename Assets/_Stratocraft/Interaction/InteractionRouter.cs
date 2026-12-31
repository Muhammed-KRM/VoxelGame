#nullable enable
using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using Stratocraft.Contracts.Interaction;
using Stratocraft.Contracts.Items;
using Stratocraft.Contracts.Telemetry;

namespace Stratocraft.Interaction
{
    /// <summary>
    /// Unity KeyCode degerleriyle birebir uyumlu (ASCII kucuk harf) etkilesim tus baglantilari.
    /// </summary>
    public readonly struct InteractionInputKeyBindings
    {
        public readonly int InteractKeyCode;      // KeyCode.E = 101
        public readonly int DismantleKeyCode;     // KeyCode.K = 107
        public readonly int RotateKeyCode;        // KeyCode.R = 114
        public readonly int SlowPlaceKeyCode;     // KeyCode.X = 120
        public readonly int DropKeyCode;          // KeyCode.Q = 113
        public readonly int EmergencyDropKeyCode; // KeyCode.G = 103
        public readonly int SecondaryMouseButton; // RMB = 1

        public static readonly InteractionInputKeyBindings Default = new InteractionInputKeyBindings(
            interactKeyCode: 101,
            dismantleKeyCode: 107,
            rotateKeyCode: 114,
            slowPlaceKeyCode: 120,
            dropKeyCode: 113,
            emergencyDropKeyCode: 103,
            secondaryMouseButton: 1);

        public InteractionInputKeyBindings(
            int interactKeyCode = 101,
            int dismantleKeyCode = 107,
            int rotateKeyCode = 114,
            int slowPlaceKeyCode = 120,
            int dropKeyCode = 113,
            int emergencyDropKeyCode = 103,
            int secondaryMouseButton = 1)
        {
            InteractKeyCode = interactKeyCode;
            DismantleKeyCode = dismantleKeyCode;
            RotateKeyCode = rotateKeyCode;
            SlowPlaceKeyCode = slowPlaceKeyCode;
            DropKeyCode = dropKeyCode;
            EmergencyDropKeyCode = emergencyDropKeyCode;
            SecondaryMouseButton = secondaryMouseButton;
        }
    }

    /// <summary>
    /// DEC-01 saf C# 0-GC Ray-OBB kesisim matematigi (Kay-Kajiya slab).
    /// </summary>
    public static class InteractionObbRayMath
    {
        public const float MinHitDistanceM = 0.02f;

        public static bool TryIntersectRayObb(
            Vector3 rayOrigin,
            Vector3 rayDir,
            Vector3 centerWorld,
            Quaternion rotationWorld,
            Vector3 halfExtents,
            float maxDistanceM,
            out float tEnter,
            out Vector3 normalWorld)
        {
            tEnter = 0f;
            normalWorld = Vector3.UnitY;

            if (maxDistanceM <= MinHitDistanceM)
            {
                return false;
            }

            float dirLenSq = rayDir.LengthSquared();
            if (dirLenSq < 1e-8f)
            {
                return false;
            }

            if (MathF.Abs(dirLenSq - 1f) > 1e-4f)
            {
                rayDir /= MathF.Sqrt(dirLenSq);
            }

            Quaternion normRot = Quaternion.Normalize(rotationWorld);
            Quaternion invRot = Quaternion.Inverse(normRot);
            Vector3 o = Vector3.Transform(rayOrigin - centerWorld, invRot);
            Vector3 d = Vector3.Transform(rayDir, invRot);

            float tMin = 0f;
            float tMax = maxDistanceM;
            int hitAxis = -1;
            float hitSign = 1f;

            if (!TestSlab(o.X, d.X, halfExtents.X, 0, ref tMin, ref tMax, ref hitAxis, ref hitSign)) return false;
            if (!TestSlab(o.Y, d.Y, halfExtents.Y, 1, ref tMin, ref tMax, ref hitAxis, ref hitSign)) return false;
            if (!TestSlab(o.Z, d.Z, halfExtents.Z, 2, ref tMin, ref tMax, ref hitAxis, ref hitSign)) return false;

            if (tMax < MinHitDistanceM)
            {
                return false;
            }

            float hitT = tMin >= MinHitDistanceM ? tMin : tMax;
            if (hitT < MinHitDistanceM || hitT > maxDistanceM)
            {
                return false;
            }

            tEnter = hitT;
            Vector3 localNormal = hitAxis == 0 ? new Vector3(hitSign, 0f, 0f)
                                : hitAxis == 1 ? new Vector3(0f, hitSign, 0f)
                                : hitAxis == 2 ? new Vector3(0f, 0f, hitSign)
                                : -d;
            normalWorld = Vector3.Normalize(Vector3.Transform(localNormal, normRot));
            return true;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool TestSlab(
            float originAxis,
            float dirAxis,
            float halfExtent,
            int axisIndex,
            ref float tMin,
            ref float tMax,
            ref int hitAxis,
            ref float hitSign)
        {
            if (MathF.Abs(dirAxis) < 1e-6f)
            {
                return originAxis >= -halfExtent && originAxis <= halfExtent;
            }

            float invD = 1f / dirAxis;
            float t1 = (-halfExtent - originAxis) * invD;
            float t2 = (halfExtent - originAxis) * invD;
            float sign = -1f;
            if (t1 > t2)
            {
                float tmp = t1;
                t1 = t2;
                t2 = tmp;
                sign = 1f;
            }

            if (t1 > tMin)
            {
                tMin = t1;
                hitAxis = axisIndex;
                hitSign = sign;
            }

            if (t2 < tMax)
            {
                tMax = t2;
            }

            return tMin <= tMax;
        }
    }

    /// <summary>
    /// Faz 2 Tek Yetkili Etkilesim Hakemi (InteractionRouter):
    /// 1) DEC-01 Strict Single Crosshair Raycast (sifir mesafe/koni tahmin fallback'i).
    /// 2) OnHoverEnter / OnHoverExit yasam dongusu.
    /// 3) 0-GC sabit InteractionBadgeSpec[8] rozet tamponu.
    /// 4) Tek [E] / [Shift+E] / [RMB] / [K] / [R] / [X] / [Q] / [G] komut dagiticisi (Prompt == Action).
    /// 5) Her onay ve red olayinda 0-GC ActionTraceCategory.Interact telemetri kaydi.
    /// </summary>
    public sealed class InteractionRouter
    {
        public const float DefaultMaxReachM = 4.25f;
        private const float OcclusionToleranceM = 0.015f;

        private readonly InteractionBadgeSpec[] _badgeBuffer = new InteractionBadgeSpec[InteractionEvaluation.MaxBadges];
        private IActionTraceSink? _traceSink;
        private IModalInputGate? _modalGate;

        private IWorldInteractable? _hoveredTarget;
        private uint _hoveredEntityId;

        private IWorldInteractable? _candidateBestTarget;
        private float _candidateBestDistM;
        private Vector3 _candidateBestHitPoint;
        private Vector3 _candidateBestHitNormal;
        private Vector3 _frameRayOrigin;
        private Vector3 _frameRayForward;
        private float _frameOcclusionDistM;
        private int _frameIndex;

        private InteractionContext _currentContext;
        private InteractionEvaluation _currentEvaluation;
        private int _activeBadgeCount;
        private InteractionExecutionResult _lastExecutionResult;

        public IWorldInteractable? CurrentTarget => _hoveredTarget;
        public uint CurrentTargetEntityId => _hoveredEntityId;
        public ref readonly InteractionContext CurrentContext => ref _currentContext;
        public ref readonly InteractionEvaluation CurrentEvaluation => ref _currentEvaluation;
        public int ActiveBadgeCount => _activeBadgeCount;
        public ReadOnlySpan<InteractionBadgeSpec> ActiveBadges => _badgeBuffer.AsSpan(0, _activeBadgeCount);
        public InteractionExecutionResult LastExecutionResult => _lastExecutionResult;

        public InteractionRouter(IActionTraceSink? traceSink = null, IModalInputGate? modalGate = null)
        {
            _traceSink = traceSink;
            _modalGate = modalGate;
            _currentEvaluation.Clear();
        }

        public void SetTraceSink(IActionTraceSink? traceSink) => _traceSink = traceSink;
        public void SetModalInputGate(IModalInputGate? modalGate) => _modalGate = modalGate;

        /// <summary>
        /// Yeni kare merkezi '+' isin taramasini baslatir (0 B GC).
        /// </summary>
        public void BeginCrosshairFrame(
            Vector3 rayOrigin,
            Vector3 rayForward,
            int frameIndex,
            float maxReachM = DefaultMaxReachM,
            float worldOcclusionDistanceM = DefaultMaxReachM)
        {
            _frameRayOrigin = rayOrigin;
            float lenSq = rayForward.LengthSquared();
            _frameRayForward = lenSq > 1e-8f ? Vector3.Normalize(rayForward) : Vector3.UnitZ;
            _frameIndex = frameIndex;

            float clampedReach = maxReachM > 0f ? maxReachM : DefaultMaxReachM;
            float clampedOcc = worldOcclusionDistanceM > 0f ? worldOcclusionDistanceM : clampedReach;
            _frameOcclusionDistM = clampedOcc < clampedReach ? clampedOcc : clampedReach;

            _candidateBestTarget = null;
            _candidateBestDistM = _frameOcclusionDistM + OcclusionToleranceM;
            _candidateBestHitPoint = Vector3.Zero;
            _candidateBestHitNormal = Vector3.UnitY;
        }

        /// <summary>
        /// DEC-01: Aday nesneyi yalnizca merkezi '+' isini 3B OBB'sini deliyorsa ve duvar okluzyonunun
        /// onundeyse yaristirir. Arkada kalan veya baska yondeki nesneler asla secilmez.
        /// </summary>
        public bool SubmitObbCandidate(
            IWorldInteractable? candidate,
            Vector3 centerWorld,
            Quaternion rotationWorld,
            Vector3 halfExtents,
            float maxReachM = DefaultMaxReachM)
        {
            if (candidate == null)
            {
                return false;
            }

            float reachLimit = maxReachM < _candidateBestDistM ? maxReachM : _candidateBestDistM;
            float occCap = _frameOcclusionDistM + OcclusionToleranceM;
            if (reachLimit > occCap)
            {
                reachLimit = occCap;
            }

            if (reachLimit <= InteractionObbRayMath.MinHitDistanceM)
            {
                return false;
            }

            if (!InteractionObbRayMath.TryIntersectRayObb(
                    _frameRayOrigin,
                    _frameRayForward,
                    centerWorld,
                    rotationWorld,
                    halfExtents,
                    reachLimit,
                    out float hitDist,
                    out Vector3 hitNormal))
            {
                return false;
            }

            if (hitDist >= _candidateBestDistM)
            {
                return false;
            }

            _candidateBestTarget = candidate;
            _candidateBestDistM = hitDist;
            _candidateBestHitPoint = _frameRayOrigin + _frameRayForward * hitDist;
            _candidateBestHitNormal = hitNormal;
            return true;
        }

        /// <summary>
        /// SubmitObbCandidate cagrilari bittikten sonra hedefi kesinlestirir, OnHoverEnter/Exit calistirir
        /// ve tek Evaluate() ciktisini sabit InteractionBadgeSpec[8] tamponuna yazar (0 B GC).
        /// </summary>
        public void CommitCrosshairFrame(
            InventoryItemKind activeHotbarItem = InventoryItemKind.Empty,
            ushort activeHotbarCount = 0,
            byte activeCarryKindCode = 0,
            InventoryItemKind carriedPrimaryItem = InventoryItemKind.Empty,
            ushort carriedTotalCount = 0,
            float carriedMoisture01 = 0f,
            bool hasHandsOccupied = false,
            bool isCreativeMode = false,
            bool isShiftHeld = false,
            float holdElapsedSec = 0f)
        {
            bool hasHit = _candidateBestTarget != null;
            var ctx = new InteractionContext(
                cameraOrigin: _frameRayOrigin,
                cameraForward: _frameRayForward,
                hitPoint: hasHit ? _candidateBestHitPoint : Vector3.Zero,
                hitNormal: hasHit ? _candidateBestHitNormal : Vector3.UnitY,
                hitDistanceM: hasHit ? _candidateBestDistM : float.PositiveInfinity,
                hasDirectCrosshairHit: hasHit,
                activeHotbarItem: activeHotbarItem,
                activeHotbarCount: activeHotbarCount,
                activeCarryKindCode: activeCarryKindCode,
                carriedPrimaryItem: carriedPrimaryItem,
                carriedTotalCount: carriedTotalCount,
                carriedMoisture01: carriedMoisture01,
                hasHandsOccupied: hasHandsOccupied,
                isCreativeMode: isCreativeMode,
                isShiftHeld: isShiftHeld,
                holdElapsedSec: holdElapsedSec,
                frameIndex: _frameIndex);

            ResolveTargetAndEvaluate(_candidateBestTarget, in ctx);
        }

        /// <summary>
        /// Disaridan (ornegin Unity Collider raycast veya dogrudan adaptor) gelen dogrulanmis crosshair
        /// vurusunu isler. ctx.HasDirectCrosshairHit == false ise DEC-01 geregi hedef zorla null yapilir!
        /// </summary>
        public void ResolveTargetAndEvaluate(IWorldInteractable? target, in InteractionContext ctx)
        {
            IWorldInteractable? effectiveTarget = ctx.HasDirectCrosshairHit ? target : null;
            _currentContext = ctx;

            uint nextEntityId = effectiveTarget != null ? effectiveTarget.InteractableEntityId : 0u;
            bool targetChanged = !ReferenceEquals(_hoveredTarget, effectiveTarget) || _hoveredEntityId != nextEntityId;

            if (targetChanged)
            {
                if (_hoveredTarget != null)
                {
                    _hoveredTarget.OnHoverExit(_hoveredEntityId);
                }

                _hoveredTarget = effectiveTarget;
                _hoveredEntityId = nextEntityId;

                if (_hoveredTarget != null)
                {
                    _hoveredTarget.OnHoverEnter(in ctx);
                }
            }

            if (_hoveredTarget == null)
            {
                _currentEvaluation.Clear(string.Empty, 0u, 0, 0);
                _activeBadgeCount = 0;
                return;
            }

            _currentEvaluation.Clear(
                headerTitle: string.Empty,
                targetEntityId: _hoveredTarget.InteractableEntityId,
                targetKindCode: _hoveredTarget.CrosshairTargetKindCode,
                targetStateCode: 0);

            _hoveredTarget.Evaluate(in ctx, ref _currentEvaluation);
            _activeBadgeCount = _currentEvaluation.CopyBadgesTo(_badgeBuffer);
        }

        /// <summary>
        /// Aktif hedefin hover durumunu ve rozet tamponunu temizler (0 B GC).
        /// </summary>
        public void ClearHover()
        {
            if (_hoveredTarget != null)
            {
                _hoveredTarget.OnHoverExit(_hoveredEntityId);
                _hoveredTarget = null;
                _hoveredEntityId = 0u;
            }

            _currentEvaluation.Clear();
            _activeBadgeCount = 0;
        }

        /// <summary>
        /// Tek komut dagiticisi: Prompt == Action garantisiyle yalnizca son Evaluate() paketinde bulunan
        /// ve engelli olmayan komutu yurutur. Tum onay/red olaylarini ActionTraceCategory.Interact olarak kaydeder.
        /// </summary>
        public InteractionExecutionResult DispatchCommand(InteractionCommandKind kind)
        {
            if (kind == InteractionCommandKind.None)
            {
                _lastExecutionResult = InteractionExecutionResult.NoTarget(InteractionReasonCodes.NoMatchingCommand);
                return _lastExecutionResult;
            }

            if (_modalGate != null && (_modalGate.IsWorldInputBlocked || _modalGate.IsTypingInSearchField))
            {
                var modalRes = InteractionExecutionResult.RejectedByModal(InteractionReasonCodes.ModalBlocked);
                _lastExecutionResult = modalRes;
                RecordInteractTrace(
                    kind: kind,
                    chosenCommandCode: 0,
                    result: in modalRes);
                return modalRes;
            }

            if (_hoveredTarget == null || !_currentContext.HasDirectCrosshairHit)
            {
                var noTargetRes = InteractionExecutionResult.NoTarget(
                    InteractionReasonCodes.LookingAwayRejectedDec01);
                _lastExecutionResult = noTargetRes;
                RecordInteractTrace(
                    kind: kind,
                    chosenCommandCode: 0,
                    result: in noTargetRes);
                return noTargetRes;
            }

            if (!_currentEvaluation.TryResolveCommand(kind, out InteractionCommandSpec resolvedCmd))
            {
                var noCmdRes = InteractionExecutionResult.Blocked(
                    reasonCode: InteractionReasonCodes.NoMatchingCommand,
                    currentState: _currentEvaluation.TargetStateCode);
                _lastExecutionResult = noCmdRes;
                RecordInteractTrace(
                    kind: kind,
                    chosenCommandCode: 0,
                    result: in noCmdRes);
                return noCmdRes;
            }

            if (resolvedCmd.IsBlocked)
            {
                ushort blockReason = resolvedCmd.ReasonCode != InteractionReasonCodes.None
                    ? resolvedCmd.ReasonCode
                    : InteractionReasonCodes.CommandBlockedByEvaluation;
                var blockedRes = InteractionExecutionResult.Blocked(
                    reasonCode: blockReason,
                    currentState: _currentEvaluation.TargetStateCode,
                    feedbackMessage: resolvedCmd.ShortLabel);
                _lastExecutionResult = blockedRes;
                RecordInteractTrace(
                    kind: kind,
                    chosenCommandCode: resolvedCmd.CommandCode,
                    result: in blockedRes);
                return blockedRes;
            }

            if (resolvedCmd.RequiresHold && _currentContext.HoldElapsedSec + 1e-4f < resolvedCmd.HoldDurationSec)
            {
                var holdRes = InteractionExecutionResult.Blocked(
                    reasonCode: InteractionReasonCodes.HoldNotCompleted,
                    currentState: _currentEvaluation.TargetStateCode,
                    feedbackMessage: resolvedCmd.ShortLabel);
                _lastExecutionResult = holdRes;
                RecordInteractTrace(
                    kind: kind,
                    chosenCommandCode: resolvedCmd.CommandCode,
                    result: in holdRes);
                return holdRes;
            }

            InteractionExecutionResult execRes = _hoveredTarget.Execute(in _currentContext, in resolvedCmd);
            _lastExecutionResult = execRes;
            RecordInteractTrace(
                kind: kind,
                chosenCommandCode: resolvedCmd.CommandCode,
                result: in execRes);
            return execRes;
        }

        /// <summary>
        /// IPlayerInputSource uzerinden tek seferde [Shift+E] / [E] / [K] / [RMB] / [R] / [X] / [Q] / [G]
        /// kenarlarini okur ve eslesen ilk komutu DispatchCommand(...) ile yurutur (0 B GC).
        /// </summary>
        public bool PollAndDispatch(
            IPlayerInputSource? input,
            in InteractionInputKeyBindings bindings,
            out InteractionCommandKind triggeredKind,
            out InteractionExecutionResult result)
        {
            triggeredKind = InteractionCommandKind.None;
            result = default;

            if (input == null)
            {
                return false;
            }

            bool shift = input.IsShiftHeld || _currentContext.IsShiftHeld;

            if (bindings.InteractKeyCode != 0 && input.GetKeyDown(bindings.InteractKeyCode))
            {
                triggeredKind = shift
                    ? InteractionCommandKind.AlternateUseShiftE
                    : InteractionCommandKind.PrimaryUseE;
                result = DispatchCommand(triggeredKind);
                return true;
            }

            if (bindings.DismantleKeyCode != 0 && input.GetKeyDown(bindings.DismantleKeyCode))
            {
                triggeredKind = InteractionCommandKind.DismantleK;
                result = DispatchCommand(triggeredKind);
                return true;
            }

            if (bindings.SecondaryMouseButton >= 0 && input.GetMouseButtonDown(bindings.SecondaryMouseButton))
            {
                triggeredKind = InteractionCommandKind.SecondaryRmb;
                result = DispatchCommand(triggeredKind);
                return true;
            }

            if (bindings.RotateKeyCode != 0 && input.GetKeyDown(bindings.RotateKeyCode))
            {
                triggeredKind = InteractionCommandKind.RotateOrCycleR;
                result = DispatchCommand(triggeredKind);
                return true;
            }

            if (bindings.SlowPlaceKeyCode != 0 && input.GetKeyDown(bindings.SlowPlaceKeyCode))
            {
                triggeredKind = InteractionCommandKind.SlowPlaceX;
                result = DispatchCommand(triggeredKind);
                return true;
            }

            if (bindings.DropKeyCode != 0 && input.GetKeyDown(bindings.DropKeyCode))
            {
                triggeredKind = InteractionCommandKind.DropQ;
                result = DispatchCommand(triggeredKind);
                return true;
            }

            if (bindings.EmergencyDropKeyCode != 0 && input.GetKeyDown(bindings.EmergencyDropKeyCode))
            {
                triggeredKind = InteractionCommandKind.EmergencyDropG;
                result = DispatchCommand(triggeredKind);
                return true;
            }

            return false;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private void RecordInteractTrace(
            InteractionCommandKind kind,
            byte chosenCommandCode,
            in InteractionExecutionResult result)
        {
            if (_traceSink == null)
            {
                return;
            }

            uint targetId = _hoveredTarget != null ? _hoveredTarget.InteractableEntityId : 0u;
            byte targetKind = _hoveredTarget != null ? _hoveredTarget.CrosshairTargetKindCode : (byte)0;
            ushort heldId = _currentContext.CarriedTotalCount > 0
                ? (ushort)_currentContext.CarriedPrimaryItem
                : (ushort)_currentContext.ActiveHotbarItem;
            ushort heldCount = _currentContext.CarriedTotalCount > 0
                ? _currentContext.CarriedTotalCount
                : _currentContext.ActiveHotbarCount;

            ActionTraceEvent evt = ActionTraceEvent.Create(
                category: ActionTraceCategory.Interact,
                frameIndex: _currentContext.FrameIndex,
                targetId: targetId,
                oldState: result.StateBefore,
                newState: result.StateAfter,
                reasonCode: result.ReasonCode,
                numericPayload: result.NumericPayload,
                outcome: result.Outcome,
                inputActionCode: (byte)kind,
                targetKindCode: targetKind,
                heldItemKindId: heldId,
                heldCount: heldCount,
                carryKindCode: _currentContext.ActiveCarryKindCode,
                evaluatedBadgeCount: (byte)_activeBadgeCount,
                chosenCommandCode: chosenCommandCode);

            _traceSink.Record(in evt);
        }
    }
}
