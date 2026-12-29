#nullable enable
#if UNITY_EDITOR
using System;
using System.Collections;
using System.Reflection;
using Stratocraft.Character;
using Stratocraft.Core.Qa;
using UnityEngine;
using SysVec3 = System.Numerics.Vector3;

namespace Stratocraft.Editor.QaPilot
{
    /// <summary>
    /// Modül 2 (Faz QA-2): PoE / LoL tarzı ışınlanmasız hedefe yürüme sürücüsü.
    /// 2.5B A* yol bulma, etrafından dolaşma, gerçek Space zıplama, alçak tavanda otomatik eğilme
    /// ve kapalı kapıları otomatik [E] ile açıp içinden geçme desteklenir (ışınlanma YOK!).
    /// </summary>
    public sealed class QaClickToMoveNavigator
    {
        private static readonly BindingFlags s_Bf = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;

        private readonly QaClickToMoveGridPathfinder _pathfinder = new QaClickToMoveGridPathfinder();
        private readonly QaNavWaypoint[] _waypoints = new QaNavWaypoint[128];

        private int _waypointCount;
        private int _currentWaypointIdx;
        private Vector3 _goalWorld;
        private Vector3 _prevTickPos;
        private bool _hasPrevTickPos;
        private float _elapsedSec;
        private float _timeoutSec = 20f;
        private float _stuckTimerSec;
        private int _stuckRecoveryAttempts;
        private float _recoveryTimerSec;
        private float _recoveryStrafeSign = 1f;
        private float _doorWaitTimerSec;
        private float _doorOpenCooldownSec;
        private int _doorAimFramesRemaining;
        private Vector3 _lastProgressPos;
        private Vector3 _pendingDoorCenter;

        public bool AutoOpenDoors { get; set; } = true;
        public bool AutoCrouchUnderLowCeilings { get; set; } = true;

        public QaMoveResult CurrentState { get; private set; } = QaMoveResult.Arrived;
        public string LastStatusMessage { get; private set; } = string.Empty;
        public int WaypointCount => _waypointCount;
        public int AutoOpenedDoorCount { get; private set; }
        public int AutoJumpCount { get; private set; }
        public int AutoCrouchFrames { get; private set; }
        public float TotalWalkedDistanceM { get; private set; }

        public QaMoveResult SetDestination(
            Vector3 currentPlayerPos,
            Vector3 goalWorld,
            Stage1TimberInteriorController? interiorCtrl,
            Func<float, float, float, float?> heightSampler,
            float timeoutSec = 20f,
            bool resetMetrics = true)
        {
            _goalWorld = goalWorld;
            _elapsedSec = 0f;
            _timeoutSec = Mathf.Max(2f, timeoutSec);
            _stuckTimerSec = 0f;
            _stuckRecoveryAttempts = 0;
            _recoveryTimerSec = 0f;
            _doorWaitTimerSec = 0f;
            _doorOpenCooldownSec = 0f;
            _doorAimFramesRemaining = 0;
            _lastProgressPos = currentPlayerPos;
            _prevTickPos = currentPlayerPos;
            _hasPrevTickPos = true;
            _currentWaypointIdx = 0;

            if (resetMetrics)
            {
                AutoOpenedDoorCount = 0;
                AutoJumpCount = 0;
                AutoCrouchFrames = 0;
                TotalWalkedDistanceM = 0f;
            }

            QaMoveResult res = _pathfinder.FindPath(
                new SysVec3(currentPlayerPos.x, currentPlayerPos.y, currentPlayerPos.z),
                new SysVec3(goalWorld.x, goalWorld.y, goalWorld.z),
                (float wx, float wz, float refY, Span<float> outH, out bool blocked) =>
                {
                    blocked = false;
                    float? h = heightSampler(wx, wz, refY);
                    if (!h.HasValue) return 0;
                    outH[0] = h.Value;
                    if (interiorCtrl != null)
                    {
                        Vector3 probeUnity = new Vector3(wx, h.Value + 0.85f, wz);
                        if (AutoOpenDoors && IsInsideClosedDoorZone(interiorCtrl, probeUnity, 0.70f))
                        {
                            // AutoOpenDoors aciksa kapali kapidan rota gecirilir -> yururken [E] ile acilir!
                            blocked = false;
                        }
                        else
                        {
                            SysVec3 probe = new SysVec3(wx, h.Value + 0.85f, wz);
                            SysVec3 next = probe;
                            SysVec3 vel = SysVec3.Zero;
                            if (interiorCtrl.TryResolveHorizontalFixtureCollision(probe, ref next, ref vel, 0.25f))
                            {
                                blocked = true;
                            }
                        }
                    }
                    return 1;
                },
                null,
                _waypoints,
                out _waypointCount);

            CurrentState = res;
            LastStatusMessage = res == QaMoveResult.Moving
                ? $"Rota hazır ({_waypointCount} düğüm) → ({goalWorld.x:F1}, {goalWorld.y:F1}, {goalWorld.z:F1})"
                : $"Rota sonucu: {res}";
            return res;
        }

        public QaMoveResult Tick(
            float dt,
            Vector3 playerPos,
            float currentYawDeg,
            Stage1TimberInteriorController? interiorCtrl,
            Func<float, float, float, float?> heightSampler)
        {
            if (CurrentState != QaMoveResult.Moving)
            {
                QaInputVirtualizer.SetMovementAxis(0f, 0f);
                QaInputVirtualizer.SetKeyHeld(QaActionKey.LeftControl, false);
                return CurrentState;
            }

            if (_hasPrevTickPos)
            {
                float stepDist = Vector2.Distance(new Vector2(playerPos.x, playerPos.z), new Vector2(_prevTickPos.x, _prevTickPos.z));
                if (stepDist < 1.5f) TotalWalkedDistanceM += stepDist;
            }
            _prevTickPos = playerPos;
            _hasPrevTickPos = true;

            _elapsedSec += dt;
            if (_doorOpenCooldownSec > 0f) _doorOpenCooldownSec -= dt;

            if (_elapsedSec >= _timeoutSec)
            {
                Stop(QaMoveResult.TimedOut, "Zaman aşımı");
                return CurrentState;
            }

            float goalDistXZ = Vector2.Distance(
                new Vector2(playerPos.x, playerPos.z),
                new Vector2(_goalWorld.x, _goalWorld.z));
            if (goalDistXZ <= 0.48f && Mathf.Abs(playerPos.y - _goalWorld.y) <= 1.25f)
            {
                Stop(QaMoveResult.Arrived, $"Hedefe varıldı (hata={goalDistXZ:F2}m, yürünmüş={TotalWalkedDistanceM:F2}m, kapı={AutoOpenedDoorCount}, zıplama={AutoJumpCount}, eğilme={AutoCrouchFrames})");
                return CurrentState;
            }

            // Kapı açılma beklemesi (gerçek animasyonun >45° dönmesi için)
            if (_doorWaitTimerSec > 0f)
            {
                _doorWaitTimerSec -= dt;
                _stuckTimerSec = 0f;
                _lastProgressPos = playerPos;
                QaInputVirtualizer.SetMovementAxis(0f, 0f);
                QaInputVirtualizer.LookAtWorldPoint(playerPos + Vector3.up * 1.55f, _pendingDoorCenter);
                return CurrentState;
            }

            // 2 aşamalı kapı nişan alma -> [E] basma (Update içinde [E] kameradan önce işlendiği için 2 kare sabit nişan)
            if (_doorAimFramesRemaining > 0)
            {
                _doorAimFramesRemaining--;
                _stuckTimerSec = 0f;
                _lastProgressPos = playerPos;
                QaInputVirtualizer.SetMovementAxis(0f, 0f);
                QaInputVirtualizer.LookAtWorldPoint(playerPos + Vector3.up * 1.55f, _pendingDoorCenter);
                if (_doorAimFramesRemaining == 0)
                {
                    QaInputVirtualizer.TapKey(QaActionKey.E);
                    _doorWaitTimerSec = 1.05f;
                    _doorOpenCooldownSec = 2.0f;
                    AutoOpenedDoorCount++;
                    LastStatusMessage = $"Kapı nişanlandı -> [E] ile otomatik açılıyor (#{AutoOpenedDoorCount})";
                }
                return CurrentState;
            }

            if (_currentWaypointIdx >= _waypointCount)
            {
                Stop(QaMoveResult.Arrived, "Son düğüme ulaşıldı");
                return CurrentState;
            }

            QaNavWaypoint wp = _waypoints[_currentWaypointIdx];
            Vector3 wpPos = new Vector3(wp.Position.X, wp.Position.Y, wp.Position.Z);
            Vector3 toWp = wpPos - playerPos;
            Vector2 toWpXZ = new Vector2(toWp.x, toWp.z);
            if (toWpXZ.magnitude <= 0.45f && _currentWaypointIdx < _waypointCount - 1)
            {
                _currentWaypointIdx++;
                wp = _waypoints[_currentWaypointIdx];
                wpPos = new Vector3(wp.Position.X, wp.Position.Y, wp.Position.Z);
                toWp = wpPos - playerPos;
            }

            Vector3 dirXZ = new Vector3(toWp.x, 0f, toWp.z);
            if (dirXZ.sqrMagnitude > 1e-4f) dirXZ.Normalize();

            // Otomatik kapı açma (sıkışma kurtarmadan ÖNCE!): 2.75m içinde kapalı kapı varsa dur, 2 kare nişan al ve [E] bas!
            if (AutoOpenDoors && _doorOpenCooldownSec <= 0f && interiorCtrl != null &&
                TryFindClosedDoorAhead(interiorCtrl, playerPos, dirXZ, 2.75f, out Vector3 doorCenter))
            {
                _pendingDoorCenter = doorCenter;
                _doorAimFramesRemaining = 2;
                _recoveryTimerSec = 0f;
                _stuckTimerSec = 0f;
                _lastProgressPos = playerPos;
                QaInputVirtualizer.SetMovementAxis(0f, 0f);
                QaInputVirtualizer.LookAtWorldPoint(playerPos + Vector3.up * 1.55f, doorCenter);
                LastStatusMessage = "Kapalı kapı algılandı -> nişan alınıyor";
                return CurrentState;
            }

            // Sıkışma algılama + kurtarma (ışınlanma yok!)
            if (_recoveryTimerSec > 0f)
            {
                _recoveryTimerSec -= dt;
                QaInputVirtualizer.SetMovementAxis(_recoveryStrafeSign * 0.85f, -0.35f);
                return CurrentState;
            }

            if (Vector3.Distance(playerPos, _lastProgressPos) >= 0.18f)
            {
                _lastProgressPos = playerPos;
                _stuckTimerSec = 0f;
            }
            else
            {
                _stuckTimerSec += dt;
                if (_stuckTimerSec >= 1.0f)
                {
                    _stuckTimerSec = 0f;
                    _stuckRecoveryAttempts++;
                    if (_stuckRecoveryAttempts > 3)
                    {
                        Stop(QaMoveResult.Stuck, "3 sıkışma kurtarma denemesi başarısız");
                        return CurrentState;
                    }
                    _recoveryStrafeSign = (_stuckRecoveryAttempts & 1) == 0 ? 1f : -1f;
                    _recoveryTimerSec = 0.40f;
                    QaInputVirtualizer.TapKey(QaActionKey.Space);
                    AutoJumpCount++;
                    SetDestination(playerPos, _goalWorld, interiorCtrl, heightSampler, _timeoutSec - _elapsedSec, resetMetrics: false);
                    return CurrentState;
                }
            }

            // Alçak tavan / lento altında otomatik eğilme (LeftControl)
            if (AutoCrouchUnderLowCeilings)
            {
                Vector3 headProbeAhead = playerPos + dirXZ * 0.45f + Vector3.up * 0.35f;
                Vector3 headProbeHere = playerPos + Vector3.up * 0.35f;
                bool lowAhead = UnityEngine.Physics.Raycast(headProbeAhead, Vector3.up, out RaycastHit ceilHitA, 1.55f, ~0, QueryTriggerInteraction.Ignore)
                                && ceilHitA.distance >= 0.55f && ceilHitA.distance <= 1.55f;
                bool lowHere = UnityEngine.Physics.Raycast(headProbeHere, Vector3.up, out RaycastHit ceilHitH, 1.55f, ~0, QueryTriggerInteraction.Ignore)
                               && ceilHitH.distance >= 0.55f && ceilHitH.distance <= 1.55f;
                bool lowCeiling = lowAhead || lowHere;
                QaInputVirtualizer.SetKeyHeld(QaActionKey.LeftControl, lowCeiling);
                if (lowCeiling) AutoCrouchFrames++;
            }

            Vector3 eye = playerPos + Vector3.up * 1.55f;
            QaInputVirtualizer.LookAtWorldPoint(eye, wpPos + Vector3.up * 1.2f);

            // Hedef yönünü gerçek karakter yatay eksenine (WASD) çevir
            float rad = currentYawDeg * Mathf.Deg2Rad;
            Vector3 fwd = new Vector3(Mathf.Sin(rad), 0f, Mathf.Cos(rad));
            Vector3 right = new Vector3(Mathf.Cos(rad), 0f, -Mathf.Sin(rad));

            float moveH = Vector3.Dot(dirXZ, right);
            float moveV = Vector3.Dot(dirXZ, fwd);
            QaInputVirtualizer.SetMovementAxis(moveH, moveV);

            if (wp.RequiresJump || (wpPos.y - playerPos.y) > 0.55f)
            {
                QaInputVirtualizer.TapKey(QaActionKey.Space);
                AutoJumpCount++;
            }

            return CurrentState;
        }

        public void Stop(QaMoveResult finalState, string message)
        {
            CurrentState = finalState;
            LastStatusMessage = message;
            _doorAimFramesRemaining = 0;
            QaInputVirtualizer.SetMovementAxis(0f, 0f);
            QaInputVirtualizer.SetKeyHeld(QaActionKey.LeftControl, false);
        }

        private static bool IsInsideClosedDoorZone(Stage1TimberInteriorController interiorCtrl, Vector3 worldPt, float radiusM)
        {
            IList? fixList = interiorCtrl.GetType().GetField("_fixtures", s_Bf)?.GetValue(interiorCtrl) as IList;
            if (fixList == null) return false;
            float rSq = radiusM * radiusM;
            foreach (var fx in fixList)
            {
                if (fx.GetType().GetField("Kind", s_Bf)?.GetValue(fx)?.ToString() != "HingedDoor") continue;
                bool isOpen = (bool)fx.GetType().GetField("IsOpenOrLit", s_Bf).GetValue(fx);
                if (isOpen) continue;
                Vector3 pos = (Vector3)fx.GetType().GetField("Position", s_Bf).GetValue(fx);
                float yaw = (float)fx.GetType().GetField("BaseYawDeg", s_Bf).GetValue(fx);
                float dw = (float)fx.GetType().GetField("DoorWidthM", s_Bf).GetValue(fx);
                Vector3 center = pos + Quaternion.Euler(0f, yaw, 0f) * new Vector3(dw * 0.5f, 1.0f, 0f);
                if (Mathf.Abs(worldPt.y - center.y) > 1.8f) continue;
                Vector2 d = new Vector2(worldPt.x - center.x, worldPt.z - center.z);
                if (d.sqrMagnitude <= rSq) return true;
            }
            return false;
        }

        private static bool TryFindClosedDoorAhead(
            Stage1TimberInteriorController interiorCtrl,
            Vector3 playerPos,
            Vector3 moveDirXZ,
            float maxDistM,
            out Vector3 doorCenterOut)
        {
            doorCenterOut = Vector3.zero;
            IList? fixList = interiorCtrl.GetType().GetField("_fixtures", s_Bf)?.GetValue(interiorCtrl) as IList;
            if (fixList == null) return false;
            float bestDist = maxDistM;
            bool found = false;
            foreach (var fx in fixList)
            {
                if (fx.GetType().GetField("Kind", s_Bf)?.GetValue(fx)?.ToString() != "HingedDoor") continue;
                bool isOpen = (bool)fx.GetType().GetField("IsOpenOrLit", s_Bf).GetValue(fx);
                if (isOpen) continue;
                Vector3 pos = (Vector3)fx.GetType().GetField("Position", s_Bf).GetValue(fx);
                float yaw = (float)fx.GetType().GetField("BaseYawDeg", s_Bf).GetValue(fx);
                float dw = (float)fx.GetType().GetField("DoorWidthM", s_Bf).GetValue(fx);
                Vector3 center = pos + Quaternion.Euler(0f, yaw, 0f) * new Vector3(dw * 0.5f, 1.05f, 0f);
                if (Mathf.Abs(center.y - (playerPos.y + 1.0f)) > 1.6f) continue;
                Vector3 toDoor = new Vector3(center.x - playerPos.x, 0f, center.z - playerPos.z);
                float dist = toDoor.magnitude;
                if (dist > bestDist || dist < 0.05f) continue;
                float align = Vector3.Dot(toDoor / dist, moveDirXZ);
                if (align >= 0.20f)
                {
                    bestDist = dist;
                    doorCenterOut = center;
                    found = true;
                }
            }
            return found;
        }
    }
}
#endif
