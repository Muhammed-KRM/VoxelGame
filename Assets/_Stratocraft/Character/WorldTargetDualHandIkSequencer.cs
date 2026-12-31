#if UNITY_5_3_OR_NEWER
#nullable enable
using System; using Stratocraft.Contracts.Items;
using Stratocraft.Physics.RigidTimber;
using UnityEngine;

namespace Stratocraft.Character
{
    public enum DualHandToolVisualKind : byte
    {
        None = 0,
        Hammer = 1,
        Trowel = 2,
        HandSaw = 3,
        AxeOrChisel = 4
    }

    public struct DualHandFasteningTarget
    {
        public Vector3 NailHeadWorldPos;
        public Vector3 SurfaceNormal;
        public FastenerKind Fastener;
        public Transform? NailVisualTransform;
        public float InitialProtrusionMeters;
    }

    /// <summary>
    /// Faz F5: Dunya koordinati hedefli cift-el IK cekicleme ve mala sekanseri (0 B/kare GC).
    /// Sol el parcayi basili tutarken sag el aleti ceker, her gercek temas noktasindaki civi/kavela basina
    /// 3 fiziksel darbe indirir ve 3B civiyi her darbede +3 cm -> 0 cm yuzeye gomer.
    /// </summary>
    public sealed class WorldTargetDualHandIkSequencer
    {
        public const int MaxQueuedContacts = 4;
        public const int StrikesPerContact = 3;
        public const float DefaultDrawSeconds = 0.14f;
        public const float DefaultStrikeCycleSeconds = 0.24f;
        public const float DefaultReturnSeconds = 0.14f;
        public const float DefaultInitialProtrusionMeters = 0.03f;

        private readonly DualHandFasteningTarget[] _targets = new DualHandFasteningTarget[MaxQueuedContacts];
        private int _targetCount;
        private int _currentTargetIndex;
        private int _currentStrikeIndex;

        private enum SequencePhase : byte
        {
            Idle = 0,
            Unholstering = 1,
            Striking = 2,
            ReturningToPreviousItem = 3
        }

        private SequencePhase _phase = SequencePhase.Idle;
        private float _phaseTimer;
        private float _totalSequenceElapsed;
        private int _lastReportedStrikeIndex = -1;

        public Vector3 LeftHandPressWorldPos { get; private set; }
        public Vector3 LeftHandPressNormal { get; private set; } = Vector3.up;
        public DualHandToolVisualKind ActiveToolVisual { get; private set; }
        public InventoryItemKind ToolItemKind { get; private set; }
        public InventoryItemKind RestoreHotbarKind { get; private set; }

        public bool IsActive => _phase != SequencePhase.Idle && _targetCount > 0;
        public int TargetCount => _targetCount;
        public int CurrentTargetIndex => _currentTargetIndex;
        public int CurrentStrikeIndex => _currentStrikeIndex;
        public float CurrentTargetSink01
        {
            get
            {
                if (_targetCount <= 0 || _phase == SequencePhase.Idle) return 1f;
                if (_phase == SequencePhase.ReturningToPreviousItem) return 1f;
                if (_phase == SequencePhase.Unholstering) return 0f;
                float strikeFrac = (_currentStrikeIndex + Mathf.Clamp01((_phaseTimer / DefaultStrikeCycleSeconds - 0.35f) / 0.35f)) / StrikesPerContact;
                return Mathf.Clamp01(strikeFrac);
            }
        }

        public bool HasPendingImpactThisStep { get; private set; }
        public Vector3 LastImpactWorldPos { get; private set; }
        public Vector3 LastImpactNormal { get; private set; }
        public FastenerKind LastImpactFastener { get; private set; }

        public bool TryStartSequence(
            ReadOnlySpan<DualHandFasteningTarget> targets,
            Vector3 leftHandPressWorldPos,
            Vector3 leftHandPressNormal,
            HandToolAvailabilityFlags requiredTool,
            InventoryItemKind restoreHotbarKind)
        {
            if (targets.Length <= 0) return false;

            int count = Math.Min(targets.Length, MaxQueuedContacts);
            for (int i = 0; i < count; i++)
            {
                DualHandFasteningTarget t = targets[i];
                if (t.SurfaceNormal.sqrMagnitude < 1e-4f) t.SurfaceNormal = Vector3.up;
                else t.SurfaceNormal.Normalize();
                if (t.InitialProtrusionMeters <= 0f) t.InitialProtrusionMeters = DefaultInitialProtrusionMeters;
                _targets[i] = t;

                if (t.NailVisualTransform != null)
                {
                    t.NailVisualTransform.position = t.NailHeadWorldPos + t.SurfaceNormal * t.InitialProtrusionMeters;
                }
            }

            _targetCount = count;
            _currentTargetIndex = 0;
            _currentStrikeIndex = 0;
            _lastReportedStrikeIndex = -1;
            _phase = SequencePhase.Unholstering;
            _phaseTimer = 0f;
            _totalSequenceElapsed = 0f;
            HasPendingImpactThisStep = false;

            LeftHandPressWorldPos = leftHandPressWorldPos;
            LeftHandPressNormal = leftHandPressNormal.sqrMagnitude > 1e-4f ? leftHandPressNormal.normalized : Vector3.up;
            RestoreHotbarKind = restoreHotbarKind;

            if ((requiredTool & HandToolAvailabilityFlags.Trowel) != 0)
            {
                ActiveToolVisual = DualHandToolVisualKind.Trowel;
                ToolItemKind = InventoryItemKind.ToolTrowel;
            }
            else if ((requiredTool & (HandToolAvailabilityFlags.Axe | HandToolAvailabilityFlags.Chisel)) != 0 &&
                     (requiredTool & HandToolAvailabilityFlags.Hammer) == 0)
            {
                ActiveToolVisual = DualHandToolVisualKind.AxeOrChisel;
                ToolItemKind = (requiredTool & HandToolAvailabilityFlags.Chisel) != 0
                    ? InventoryItemKind.ToolMasonChisel
                    : InventoryItemKind.ToolAxe;
            }
            else
            {
                ActiveToolVisual = DualHandToolVisualKind.Hammer;
                ToolItemKind = InventoryItemKind.ToolStoneHammer;
            }
            return true;
        }

        public void Cancel()
        {
            for (int i = 0; i < _targetCount; i++)
            {
                Transform? tr = _targets[i].NailVisualTransform;
                if (tr != null)
                {
                    tr.position = _targets[i].NailHeadWorldPos;
                }
            }
            _phase = SequencePhase.Idle;
            _targetCount = 0;
            _currentTargetIndex = 0;
            _currentStrikeIndex = 0;
            HasPendingImpactThisStep = false;
        }

        public void Tick(float deltaTime)
        {
            HasPendingImpactThisStep = false;
            if (_phase == SequencePhase.Idle || _targetCount <= 0) return;

            float dt = Mathf.Clamp(deltaTime, 0f, 0.10f);
            _phaseTimer += dt;
            _totalSequenceElapsed += dt;

            if (_phase == SequencePhase.Unholstering)
            {
                if (_phaseTimer >= DefaultDrawSeconds)
                {
                    _phase = SequencePhase.Striking;
                    _phaseTimer = 0f;
                    _currentTargetIndex = 0;
                    _currentStrikeIndex = 0;
                    _lastReportedStrikeIndex = -1;
                }
                return;
            }

            if (_phase == SequencePhase.Striking)
            {
                float progress01 = _phaseTimer / DefaultStrikeCycleSeconds;
                if (progress01 >= 0.56f && _lastReportedStrikeIndex != _currentStrikeIndex)
                {
                    _lastReportedStrikeIndex = _currentStrikeIndex;
                    HasPendingImpactThisStep = true;
                    ref readonly DualHandFasteningTarget tgt = ref _targets[Mathf.Clamp(_currentTargetIndex, 0, _targetCount - 1)];
                    LastImpactWorldPos = tgt.NailHeadWorldPos;
                    LastImpactNormal = tgt.SurfaceNormal;
                    LastImpactFastener = tgt.Fastener;

                    // 3 darbe boyunca civiyi kademeli yuzeye gom (+3cm -> +2cm -> +1cm -> 0cm)
                    if (tgt.NailVisualTransform != null)
                    {
                        float remainFrac = 1f - ((_currentStrikeIndex + 1f) / StrikesPerContact);
                        tgt.NailVisualTransform.position = tgt.NailHeadWorldPos + tgt.SurfaceNormal * (tgt.InitialProtrusionMeters * Mathf.Max(0f, remainFrac));
                    }
                }

                if (_phaseTimer >= DefaultStrikeCycleSeconds)
                {
                    _phaseTimer -= DefaultStrikeCycleSeconds;
                    _currentStrikeIndex++;
                    if (_currentStrikeIndex >= StrikesPerContact)
                    {
                        ref readonly DualHandFasteningTarget completed = ref _targets[Mathf.Clamp(_currentTargetIndex, 0, _targetCount - 1)];
                        if (completed.NailVisualTransform != null)
                        {
                            completed.NailVisualTransform.position = completed.NailHeadWorldPos;
                        }
                        _currentStrikeIndex = 0;
                        _lastReportedStrikeIndex = -1;
                        _currentTargetIndex++;
                        if (_currentTargetIndex >= _targetCount)
                        {
                            _phase = SequencePhase.ReturningToPreviousItem;
                            _phaseTimer = 0f;
                        }
                    }
                }
                return;
            }

            if (_phase == SequencePhase.ReturningToPreviousItem)
            {
                if (_phaseTimer >= DefaultReturnSeconds)
                {
                    _phase = SequencePhase.Idle;
                    _targetCount = 0;
                }
            }
        }

        public void EvaluateWorldHandTargets(
            Transform playerRoot,
            UnityEngine.Camera? playerCamera,
            Vector3 leftShoulderWorld,
            Vector3 rightShoulderWorld,
            float maxArmReachMeters,
            out Vector3 leftPalmWorld,
            out Vector3 leftAxisUp,
            out Vector3 rightPalmWorld,
            out Vector3 rightAxisUp)
        {
            Vector3 camFwd = playerCamera != null ? playerCamera.transform.forward : playerRoot.forward;
            Vector3 camUp = playerCamera != null ? playerCamera.transform.up : Vector3.up;
            Vector3 camRight = playerCamera != null ? playerCamera.transform.right : playerRoot.right;

            // Sol el hedefi: parcayi yuzeye bastirma noktasi (kol erisimi icinde dogal kelepceli)
            Vector3 rawLeft = LeftHandPressWorldPos + LeftHandPressNormal * 0.045f;
            Vector3 leftDelta = rawLeft - leftShoulderWorld;
            if (leftDelta.sqrMagnitude > maxArmReachMeters * maxArmReachMeters)
            {
                rawLeft = leftShoulderWorld + leftDelta.normalized * (maxArmReachMeters * 0.94f);
            }
            leftPalmWorld = rawLeft;
            leftAxisUp = Vector3.Cross(LeftHandPressNormal, camFwd).sqrMagnitude > 1e-4f
                ? Vector3.Cross(camFwd, LeftHandPressNormal).normalized
                : camRight;

            int idx = Mathf.Clamp(_currentTargetIndex, 0, Math.Max(0, _targetCount - 1));
            DualHandFasteningTarget active = _targetCount > 0 ? _targets[idx] : default;
            Vector3 nailPos = active.NailHeadWorldPos;
            Vector3 nrm = active.SurfaceNormal.sqrMagnitude > 1e-4f ? active.SurfaceNormal.normalized : Vector3.up;

            // Cekiç/mala ucu mesafesi: avuc ici hedef civi basindan ~0.20m geride/yanda durur ki alet ucu civi basina degsin
            Vector3 sideTangent = Vector3.Cross(nrm, camFwd);
            if (sideTangent.sqrMagnitude < 1e-4f) sideTangent = camRight;
            sideTangent.Normalize();

            Vector3 strikeEndPalm = nailPos + nrm * 0.14f - camFwd * 0.10f + sideTangent * 0.04f;
            Vector3 strikeWindupPalm = nailPos + nrm * 0.36f - camFwd * 0.14f + sideTangent * 0.11f;
            Vector3 holsterRestPalm = rightShoulderWorld + camRight * 0.10f - camUp * 0.24f + camFwd * 0.28f;

            if (_phase == SequencePhase.Unholstering)
            {
                float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(_phaseTimer / DefaultDrawSeconds));
                rightPalmWorld = Vector3.Lerp(holsterRestPalm, strikeWindupPalm, t);
                rightAxisUp = Vector3.Slerp(camUp, (nrm * 0.65f + camFwd * 0.35f).normalized, t).normalized;
            }
            else if (_phase == SequencePhase.Striking)
            {
                float c = Mathf.Clamp01(_phaseTimer / DefaultStrikeCycleSeconds);
                if (ActiveToolVisual == DualHandToolVisualKind.Trowel)
                {
                    // Mala ile harc yayma: eliptik yatay-ark svama hareketi
                    float sweep = Mathf.Sin(c * Mathf.PI * 2f) * 0.12f;
                    float press = MathF.Abs(MathF.Sin(c * Mathf.PI)) * 0.04f;
                    rightPalmWorld = strikeEndPalm + sideTangent * sweep - nrm * press;
                    rightAxisUp = (nrm * 0.40f + camFwd * 0.85f).normalized;
                }
                else
                {
                    // Cekic darbe egrisi: %0..35 geri cekme, %35..60 hizli inis (t=0.56 darbe!), %60..100 sekme
                    float swing01;
                    if (c < 0.35f)
                    {
                        swing01 = 1f - Mathf.SmoothStep(0f, 1f, c / 0.35f);
                    }
                    else if (c < 0.60f)
                    {
                        float d = (c - 0.35f) / 0.25f;
                        swing01 = d * d; // ivmeli vurus!
                    }
                    else
                    {
                        float r = (c - 0.60f) / 0.40f;
                        swing01 = 1f - Mathf.SmoothStep(0f, 1f, r) * 0.88f;
                    }
                    rightPalmWorld = Vector3.Lerp(strikeWindupPalm, strikeEndPalm, swing01);
                    Vector3 windAxis = (nrm * 0.80f - camFwd * 0.45f).normalized;
                    Vector3 hitAxis = (-nrm * 0.35f + camFwd * 0.88f).normalized;
                    rightAxisUp = Vector3.Slerp(windAxis, hitAxis, swing01).normalized;
                }
            }
            else
            {
                float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(_phaseTimer / DefaultReturnSeconds));
                rightPalmWorld = Vector3.Lerp(strikeWindupPalm, holsterRestPalm, t);
                rightAxisUp = Vector3.Slerp((nrm * 0.65f + camFwd * 0.35f).normalized, camUp, t).normalized;
            }

            Vector3 rightDelta = rightPalmWorld - rightShoulderWorld;
            if (rightDelta.sqrMagnitude > maxArmReachMeters * maxArmReachMeters)
            {
                rightPalmWorld = rightShoulderWorld + rightDelta.normalized * (maxArmReachMeters * 0.96f);
            }
        }
    }
}
#endif
