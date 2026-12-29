#nullable enable
#if UNITY_EDITOR
using System;
using Stratocraft.Character;
using Stratocraft.Core.Qa;
using UnityEngine;
using SysVec3 = System.Numerics.Vector3;

namespace Stratocraft.Editor.QaPilot
{
    /// <summary>
    /// Modül 2 (Faz QA-2): PoE / LoL tarzı ışınlanmasız hedefe yürüme sürücüsü.
    /// WorldSurfaceResolver üzerinde 2.5B A* planlayıp yalnızca gerçek WASD / Space / Look girdileri üretir.
    /// </summary>
    public sealed class QaClickToMoveNavigator
    {
        private readonly QaClickToMoveGridPathfinder _pathfinder = new QaClickToMoveGridPathfinder();
        private readonly QaNavWaypoint[] _waypoints = new QaNavWaypoint[128];

        private int _waypointCount;
        private int _currentWaypointIdx;
        private Vector3 _goalWorld;
        private float _elapsedSec;
        private float _timeoutSec = 20f;
        private float _stuckTimerSec;
        private int _stuckRecoveryAttempts;
        private float _recoveryTimerSec;
        private float _recoveryStrafeSign = 1f;
        private Vector3 _lastProgressPos;

        public QaMoveResult CurrentState { get; private set; } = QaMoveResult.Arrived;
        public string LastStatusMessage { get; private set; } = string.Empty;
        public int WaypointCount => _waypointCount;

        public QaMoveResult SetDestination(
            Vector3 currentPlayerPos,
            Vector3 goalWorld,
            Stage1TimberInteriorController? interiorCtrl,
            Func<float, float, float, float?> heightSampler,
            float timeoutSec = 20f)
        {
            _goalWorld = goalWorld;
            _elapsedSec = 0f;
            _timeoutSec = Mathf.Max(2f, timeoutSec);
            _stuckTimerSec = 0f;
            _stuckRecoveryAttempts = 0;
            _recoveryTimerSec = 0f;
            _lastProgressPos = currentPlayerPos;
            _currentWaypointIdx = 0;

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
                        SysVec3 probe = new SysVec3(wx, h.Value + 0.85f, wz);
                        SysVec3 next = probe;
                        SysVec3 vel = SysVec3.Zero;
                        if (interiorCtrl.TryResolveHorizontalFixtureCollision(probe, ref next, ref vel, 0.25f))
                        {
                            blocked = true;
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
                return CurrentState;
            }

            _elapsedSec += dt;
            if (_elapsedSec >= _timeoutSec)
            {
                Stop(QaMoveResult.TimedOut, "Zaman aşımı");
                return CurrentState;
            }

            float goalDistXZ = Vector2.Distance(
                new Vector2(playerPos.x, playerPos.z),
                new Vector2(_goalWorld.x, _goalWorld.z));
            if (goalDistXZ <= 0.45f && Mathf.Abs(playerPos.y - _goalWorld.y) <= 1.25f)
            {
                Stop(QaMoveResult.Arrived, $"Hedefe varıldı (hata={goalDistXZ:F2}m)");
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
                    SetDestination(playerPos, _goalWorld, interiorCtrl, heightSampler, _timeoutSec - _elapsedSec);
                    return CurrentState;
                }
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
            if (toWpXZ.magnitude <= 0.42f && _currentWaypointIdx < _waypointCount - 1)
            {
                _currentWaypointIdx++;
                wp = _waypoints[_currentWaypointIdx];
                wpPos = new Vector3(wp.Position.X, wp.Position.Y, wp.Position.Z);
                toWp = wpPos - playerPos;
            }

            Vector3 eye = playerPos + Vector3.up * 1.55f;
            QaInputVirtualizer.LookAtWorldPoint(eye, wpPos + Vector3.up * 1.2f);

            // Hedef yönünü gerçek karakter yatay eksenine (WASD) çevir
            float rad = currentYawDeg * Mathf.Deg2Rad;
            Vector3 fwd = new Vector3(Mathf.Sin(rad), 0f, Mathf.Cos(rad));
            Vector3 right = new Vector3(Mathf.Cos(rad), 0f, -Mathf.Sin(rad));
            Vector3 dirXZ = new Vector3(toWp.x, 0f, toWp.z);
            if (dirXZ.sqrMagnitude > 1e-4f) dirXZ.Normalize();

            float moveH = Vector3.Dot(dirXZ, right);
            float moveV = Vector3.Dot(dirXZ, fwd);
            QaInputVirtualizer.SetMovementAxis(moveH, moveV);

            if (wp.RequiresJump || (wpPos.y - playerPos.y) > 0.55f)
            {
                QaInputVirtualizer.TapKey(QaActionKey.Space);
            }

            return CurrentState;
        }

        public void Stop(QaMoveResult finalState, string message)
        {
            CurrentState = finalState;
            LastStatusMessage = message;
            QaInputVirtualizer.SetMovementAxis(0f, 0f);
        }
    }
}
#endif
