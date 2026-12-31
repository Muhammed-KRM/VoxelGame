#nullable enable
#if UNITY_EDITOR
using System; using Stratocraft.Contracts.Items;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Stratocraft.Character;
using Stratocraft.Core.Qa;
using UnityEngine;

namespace Stratocraft.Editor.QaPilot
{
    /// <summary>
    /// Modül 4 (Faz QA-4): Gerçek oyuncu akışlı 6 PlayMode regresyon senaryosunu yürüten MonoBehaviour koşucu.
    /// İsteğe bağlı olarak QaScenarioRunner.EnsureInstance() ile sahneye eklenir.
    /// </summary>
    public sealed class QaScenarioRunner : MonoBehaviour
    {
        private static QaScenarioRunner? s_Instance;

        public readonly QaClickToMoveNavigator Navigator = new QaClickToMoveNavigator();
        public bool IsScenarioRunning { get; private set; }
        public string LastReport { get; private set; } = string.Empty;
        public string LastCapturedPngPath { get; private set; } = string.Empty;
        public int LastFrameBefore { get; private set; }
        public int LastFrameAfter { get; private set; }

        public static QaScenarioRunner EnsureInstance()
        {
            if (s_Instance != null) return s_Instance;
            var existing = UnityEngine.Object.FindAnyObjectByType<QaScenarioRunner>();
            if (existing != null)
            {
                s_Instance = existing;
                return existing;
            }
            var go = new GameObject("[Stratocraft_EditorQaPilot]");
            go.hideFlags = HideFlags.DontSave;
            s_Instance = go.AddComponent<QaScenarioRunner>();
            return s_Instance;
        }

        private void LateUpdate()
        {
            QaInputVirtualizer.EndFrameTick();
        }

        private void OnDestroy()
        {
            QaInputVirtualizer.ReleaseAll();
            QaInputVirtualizer.IsActive = false;
            if (s_Instance == this) s_Instance = null;
        }

        public void StartFreshCapture(string label, int minWaitFrames = 3)
        {
            StartCoroutine(QaFrameSyncedCapture.CaptureFreshFrameCoroutine(
                label,
                minWaitFrames,
                BuildCurrentTelemetry,
                (fullPath, tel) =>
                {
                    LastCapturedPngPath = fullPath;
                    LastFrameBefore = tel.frameBefore;
                    LastFrameAfter = tel.frameAfter;
                    LastReport = $"CAPTURE PASS | {tel.label} | frames={tel.frameBefore}->{tel.frameAfter} | path={tel.pngRelativePath}";
                    Debug.Log($"[QA-PILOT] {LastReport}");
                }));
        }

        public void StartScenario(string scenarioName)
        {
            if (IsScenarioRunning) return;
            switch (scenarioName)
            {
                case "DoorWalkthrough":
                    StartCoroutine(RunDoorWalkthroughScenario());
                    break;
                case "SecondFloorBrickDrop":
                    StartCoroutine(RunSecondFloorBrickDropScenario());
                    break;
                case "PeacefulMode":
                    StartCoroutine(RunPeacefulModeScenario());
                    break;
                case "CuredWallELock":
                    StartCoroutine(RunCuredWallELockScenario());
                    break;
                case "WheelbarrowDoor":
                    StartCoroutine(RunWheelbarrowDoorSeparationScenario());
                    break;
                case "U4BrickLine":
                    StartCoroutine(RunU4BrickLineScenario());
                    break;
                case "LowCeilingCrouch":
                    StartCoroutine(RunLowCeilingCrouchScenario());
                    break;
                default:
                    LastReport = $"UNKNOWN_SCENARIO: {scenarioName}";
                    break;
            }
        }

        public IEnumerator RunPeacefulModeScenario()
        {
            IsScenarioRunning = true;
            try
            {
                int prev = Stage1GameSettings.DifficultyPreset;
                Stage1GameSettings.ApplyDifficultyPreset(0);
                yield return null;

                bool aggro = Stage1CreatureSimulationBridge.EvaluateShouldEngageHostilePure(
                    0, default, false, false, false, 3.0f, true, 100f, 100f,
                    Stage1GameSettings.CreatureAggressionMultiplier, isCreativeMode: true,
                    out float range, out _);

                bool pass = Stage1GameSettings.DifficultyPreset == 0 && range <= 0.001f && !aggro;
                LastReport = $"PeacefulMode {(pass ? "PASS" : "FAIL")} | preset={Stage1GameSettings.DifficultyPreset} aggroRange={range:F2} engage={aggro}";
                Debug.Log($"[QA-PILOT] {LastReport}");
                Stage1GameSettings.ApplyDifficultyPreset(prev);
            }
            finally
            {
                IsScenarioRunning = false;
            }
        }

        public IEnumerator RunDoorWalkthroughScenario()
        {
            IsScenarioRunning = true;
            QaInputVirtualizer.IsActive = true;
            try
            {
                Stage1InteractivePlayController? ctrl = UnityEngine.Object.FindAnyObjectByType<Stage1InteractivePlayController>();
                if (ctrl == null) { LastReport = "FAIL: No controller"; yield break; }

                BindingFlags bf = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
                var interior = ctrl.GetType().GetField("_timberInteriorCtrl", bf)?.GetValue(ctrl) as Stage1TimberInteriorController;
                var fixList = interior?.GetType().GetField("_fixtures", bf)?.GetValue(interior) as IList;
                object? door0 = null;
                if (fixList != null)
                {
                    foreach (var fx in fixList)
                    {
                        if (fx.GetType().GetField("Kind", bf)?.GetValue(fx)?.ToString() == "HingedDoor")
                        {
                            bool isOpen = (bool)fx.GetType().GetField("IsOpenOrLit", bf).GetValue(fx);
                            if (!isOpen)
                            {
                                door0 = fx;
                                break;
                            }
                            if (door0 == null) door0 = fx;
                        }
                    }
                }
                if (door0 == null) { LastReport = "FAIL: No HingedDoor"; yield break; }

                // Kapinin kapali basladigindan emin ol (gercek kapali kapiyi [E] ile acma testi)
                FieldInfo isOpenField = door0.GetType().GetField("IsOpenOrLit", bf);
                if ((bool)isOpenField.GetValue(door0))
                {
                    isOpenField.SetValue(door0, false);
                    FieldInfo angFieldInit = door0.GetType().GetField("CurrentAngleDeg", bf) ?? door0.GetType().GetField("CurrentSwingAngleDeg", bf);
                    angFieldInit?.SetValue(door0, 0f);
                }

                Vector3 dPos = (Vector3)door0.GetType().GetField("Position", bf).GetValue(door0);
                float dYaw = (float)door0.GetType().GetField("BaseYawDeg", bf).GetValue(door0);
                float dW = (float)door0.GetType().GetField("DoorWidthM", bf).GetValue(door0);
                Quaternion dq = Quaternion.Euler(0f, dYaw, 0f);
                Vector3 dCenter = dPos + dq * new Vector3(dW * 0.5f, 1.05f, 0f);
                Vector3 dNrm = dq * Vector3.forward;

                // Kapali kapinin 2.8m disindan evin 1.9m icine dogrudan MoveTo -> oto kapi acma + icinden gecis!
                Vector3 startOut = dCenter + dNrm * 2.8f;
                startOut.y = SampleGroundY(startOut.x, startOut.z, dPos.y) ?? (dPos.y + 0.05f);
                Vector3 goalIn = dCenter - dNrm * 1.9f;
                goalIn.y = SampleGroundY(goalIn.x, goalIn.z, dPos.y) ?? (dPos.y + 0.05f);

                ctrl.transform.position = startOut;
                Navigator.AutoOpenDoors = true;
                Navigator.AutoCrouchUnderLowCeilings = true;
                yield return null;
                yield return null;

                QaMoveResult startRes = Navigator.SetDestination(ctrl.transform.position, goalIn, interior, SampleGroundY, 16f);
                float t = 0f;
                while (Navigator.CurrentState == QaMoveResult.Moving && t < 16f)
                {
                    t += Time.deltaTime;
                    Navigator.Tick(Time.deltaTime, ctrl.transform.position, ctrl.transform.eulerAngles.y, interior, SampleGroundY);
                    yield return null;
                }

                bool doorOpened = (bool)isOpenField.GetValue(door0);
                FieldInfo? angField = door0.GetType().GetField("CurrentAngleDeg", bf) ?? door0.GetType().GetField("CurrentSwingAngleDeg", bf);
                float doorAngleDeg = angField != null ? (float)angField.GetValue(door0) : (doorOpened ? 90f : 0f);
                QaInputVirtualizer.LookAtWorldPoint(ctrl.transform.position + Vector3.up * 1.55f, dCenter);
                yield return QaFrameSyncedCapture.CaptureFreshFrameCoroutine("qa_autowalk_through_door", 4, BuildCurrentTelemetry, (p, tel) =>
                {
                    LastCapturedPngPath = p;
                    LastFrameBefore = tel.frameBefore;
                    LastFrameAfter = tel.frameAfter;
                });

                LastReport = $"DoorWalkthrough {Navigator.CurrentState} | startRes={startRes} walked={Navigator.TotalWalkedDistanceM:F2}m autoDoors={Navigator.AutoOpenedDoorCount} jumps={Navigator.AutoJumpCount} crouchF={Navigator.AutoCrouchFrames} doorOpen={doorOpened} doorAngleDeg={doorAngleDeg:F1} end=({ctrl.transform.position.x:F2},{ctrl.transform.position.y:F2},{ctrl.transform.position.z:F2})";
                Debug.Log($"[QA-PILOT] {LastReport}");
            }
            finally
            {
                QaInputVirtualizer.ReleaseAll();
                QaInputVirtualizer.IsActive = false;
                IsScenarioRunning = false;
            }
        }

        public IEnumerator RunSecondFloorBrickDropScenario()
        {
            IsScenarioRunning = true;
            QaInputVirtualizer.IsActive = true;
            try
            {
                Stage1InteractivePlayController? ctrl = UnityEngine.Object.FindAnyObjectByType<Stage1InteractivePlayController>();
                if (ctrl == null) { LastReport = "FAIL: No controller"; yield break; }

                BindingFlags bf = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
                var bridge = ctrl.GetType().GetField("_rigidTimberBridge", bf)?.GetValue(ctrl) as Stage1RigidTimberBridge;
                var mining = ctrl.GetType().GetField("_miningCtrl", bf)?.GetValue(ctrl) as Stage1MatterCrystalAndMiningController;
                if (bridge == null || mining == null) { LastReport = "FAIL: Missing bridge/mining"; yield break; }

                float minY = float.MaxValue;
                byte[] rem = bridge.RawPieceRemovedFlags;
                for (int i = 0; i < bridge.ActivePieceCount; i++)
                    if (rem[i] == 0 && bridge.RawPiecesBuffer[i].Position.Y < minY) minY = bridge.RawPiecesBuffer[i].Position.Y;

                Vector3 f2 = Vector3.zero;
                bool hasF2 = false;
                for (int i = 0; i < bridge.ActivePieceCount; i++)
                {
                    if (rem[i] != 0) continue;
                    var pc = bridge.RawPiecesBuffer[i];
                    if (pc.Kind.ToString() == "ConcreteElement" && pc.HalfExtents.X > pc.HalfExtents.Y * 1.8f && pc.HalfExtents.Z > pc.HalfExtents.Y * 1.8f &&
                        pc.Position.Y > minY + 2.0f && pc.Position.Y < minY + 4.5f)
                    {
                        f2 = new Vector3(pc.Position.X, pc.Position.Y + pc.HalfExtents.Y, pc.Position.Z);
                        hasF2 = true;
                        break;
                    }
                }
                if (!hasF2) { LastReport = "FAIL: No 2nd-floor slab"; yield break; }

                mining.SpawnPhysicalWorldItem(f2 + Vector3.up * 0.28f, InventoryItemKind.FiredBrick, 0, 1, default, ctrl.SharedVoxelMaterial);
                var itemsList = mining.GetType().GetField("_droppedWorldItems", bf)?.GetValue(mining) as IList;
                object bi = itemsList![itemsList.Count - 1];
                Vector3 p0 = (Vector3)bi.GetType().GetField("Position", bf).GetValue(bi);

                float wait = 0f;
                while (wait < 1.2f) { wait += Time.deltaTime; yield return null; }

                bi = itemsList[itemsList.Count - 1];
                Vector3 pEnd = (Vector3)bi.GetType().GetField("Position", bf).GetValue(bi);
                bool settled = (bool)bi.GetType().GetField("IsSettled", bf).GetValue(bi);
                float slide = Vector2.Distance(new Vector2(p0.x, p0.z), new Vector2(pEnd.x, pEnd.z));

                QaInputVirtualizer.LookAtWorldPoint(pEnd + new Vector3(-0.85f, 1.15f, -0.85f), pEnd);
                yield return QaFrameSyncedCapture.CaptureFreshFrameCoroutine("qa_floor2_brick", 4, BuildCurrentTelemetry, (p, tel) =>
                {
                    LastCapturedPngPath = p;
                    LastFrameBefore = tel.frameBefore;
                    LastFrameAfter = tel.frameAfter;
                });

                LastReport = $"SecondFloorBrickDrop {(slide < 0.45f ? "PASS" : "FAIL")} | settled={settled} slide={slide:F3}m frames={LastFrameBefore}->{LastFrameAfter}";
                Debug.Log($"[QA-PILOT] {LastReport}");
            }
            finally
            {
                QaInputVirtualizer.ReleaseAll();
                QaInputVirtualizer.IsActive = false;
                IsScenarioRunning = false;
            }
        }

        public IEnumerator RunCuredWallELockScenario()
        {
            IsScenarioRunning = true;
            try
            {
                Stage1InteractivePlayController? ctrl = UnityEngine.Object.FindAnyObjectByType<Stage1InteractivePlayController>();
                BindingFlags bf = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
                var bridge = ctrl?.GetType().GetField("_rigidTimberBridge", bf)?.GetValue(ctrl) as Stage1RigidTimberBridge;
                if (bridge == null) { LastReport = "FAIL: No bridge"; yield break; }

                byte[] rem = bridge.RawPieceRemovedFlags;
                for (int i = 0; i < bridge.ActivePieceCount; i++)
                {
                    if (rem[i] != 0) continue;
                    var pc = bridge.RawPiecesBuffer[i];
                    float maxDim = Mathf.Max(pc.HalfExtents.X, Mathf.Max(pc.HalfExtents.Y, pc.HalfExtents.Z)) * 2f;
                    if (pc.Kind.ToString() == "MasonryBlock" && maxDim > 0.65f)
                    {
                        Vector3 wp = new Vector3(pc.Position.X, pc.Position.Y, pc.Position.Z);
                        bool picked = bridge.TryPickupLooseAimedMasonryPiece(wp + Vector3.forward * 1.6f, Vector3.back, 4f, out _, out _, out string fb);
                        LastReport = $"CuredWallELock {(!picked ? "PASS" : "FAIL")} | picked={picked} fb='{fb}'";
                        Debug.Log($"[QA-PILOT] {LastReport}");
                        yield break;
                    }
                }
                LastReport = "CuredWallELock SKIP | no masonry strip";
            }
            finally { IsScenarioRunning = false; }
        }

        public IEnumerator RunWheelbarrowDoorSeparationScenario()
        {
            IsScenarioRunning = true;
            try
            {
                Stage1InteractivePlayController? ctrl = UnityEngine.Object.FindAnyObjectByType<Stage1InteractivePlayController>();
                BindingFlags bf = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
                var wb = ctrl?.GetType().GetField("_wheelbarrowCtrl", bf)?.GetValue(ctrl) as Stage1WheelbarrowController;
                bool hit = wb != null && ctrl?.PlayerCamera != null && wb.HasAimedWheelbarrow(ctrl.PlayerCamera, ctrl.transform.position, out _, out _);
                LastReport = $"WheelbarrowDoor INFO | currentAimWbHit={hit}";
                Debug.Log($"[QA-PILOT] {LastReport}");
                yield return null;
            }
            finally { IsScenarioRunning = false; }
        }

        public IEnumerator RunU4BrickLineScenario()
        {
            IsScenarioRunning = true;
            try
            {
                Stage1InteractivePlayController? ctrl = UnityEngine.Object.FindAnyObjectByType<Stage1InteractivePlayController>();
                string fb = string.Empty;
                bool ok = ctrl != null && ctrl.ExecuteGeneralTestScenario(F2TestScenarioId.U4_FullBrickAndTileProductionLine, out fb);
                LastReport = $"U4BrickLine {(ok ? "PASS" : "FAIL")} | {fb}";
                Debug.Log($"[QA-PILOT] {LastReport}");
                yield return null;
            }
            finally { IsScenarioRunning = false; }
        }

        public IEnumerator RunLowCeilingCrouchScenario()
        {
            IsScenarioRunning = true;
            QaInputVirtualizer.IsActive = true;
            GameObject? tempLintel = null;
            try
            {
                Stage1InteractivePlayController? ctrl = UnityEngine.Object.FindAnyObjectByType<Stage1InteractivePlayController>();
                if (ctrl == null) { LastReport = "FAIL: No controller"; yield break; }

                Vector3 fwd = ctrl.transform.forward;
                fwd.y = 0f;
                if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward;
                fwd.Normalize();

                Vector3 startPos = ctrl.transform.position;
                Vector3 goalPos = startPos + fwd * 4.2f;
                float groundY = SampleGroundY(startPos.x, startPos.z, startPos.y) ?? startPos.y;
                startPos.y = groundY + 0.02f;
                goalPos.y = SampleGroundY(goalPos.x, goalPos.z, groundY) ?? groundY;

                // Gecici alcak lento (alt yuzeyi +1.38m -> ayakta 1.75m takilir, egilince 1.05m gecer!)
                tempLintel = GameObject.CreatePrimitive(PrimitiveType.Cube);
                tempLintel.name = "[QA_TempLowLintel]";
                tempLintel.hideFlags = HideFlags.DontSave;
                tempLintel.transform.localScale = new Vector3(3.0f, 0.50f, 0.90f);
                tempLintel.transform.position = startPos + fwd * 2.0f + Vector3.up * 1.63f;
                tempLintel.transform.rotation = Quaternion.LookRotation(fwd, Vector3.up);
                var rend = tempLintel.GetComponent<Renderer>();
                if (rend != null && rend.material != null)
                {
                    rend.material.color = new Color(0.85f, 0.42f, 0.14f, 1f);
                }

                Collider? lintelCol = tempLintel.GetComponent<Collider>();
                float? SampleWithoutLintel(float x, float z, float refY)
                {
                    RaycastHit[] hits = UnityEngine.Physics.RaycastAll(new Vector3(x, refY + 2.5f, z), Vector3.down, 6.0f, ~0, QueryTriggerInteraction.Ignore);
                    float bestY = float.MinValue;
                    bool found = false;
                    for (int i = 0; i < hits.Length; i++)
                    {
                        if (hits[i].collider == lintelCol) continue;
                        if (hits[i].point.y > bestY)
                        {
                            bestY = hits[i].point.y;
                            found = true;
                        }
                    }
                    return found ? bestY : (float?)null;
                }

                ctrl.transform.position = startPos;
                Navigator.AutoOpenDoors = false;
                Navigator.AutoCrouchUnderLowCeilings = true;
                yield return null;
                yield return null;

                QaMoveResult startRes = Navigator.SetDestination(ctrl.transform.position, goalPos, null, SampleWithoutLintel, 12f);
                bool capturedMid = false;
                float t = 0f;
                while (Navigator.CurrentState == QaMoveResult.Moving && t < 12f)
                {
                    t += Time.deltaTime;
                    Navigator.Tick(Time.deltaTime, ctrl.transform.position, ctrl.transform.eulerAngles.y, null, SampleWithoutLintel);
                    if (!capturedMid && Navigator.AutoCrouchFrames >= 8)
                    {
                        capturedMid = true;
                        yield return QaFrameSyncedCapture.CaptureFreshFrameCoroutine("qa_autocrouch_lintel", 2, BuildCurrentTelemetry, (p, tel) =>
                        {
                            LastCapturedPngPath = p;
                            LastFrameBefore = tel.frameBefore;
                            LastFrameAfter = tel.frameAfter;
                        });
                    }
                    yield return null;
                }

                if (!capturedMid)
                {
                    yield return QaFrameSyncedCapture.CaptureFreshFrameCoroutine("qa_autocrouch_lintel", 3, BuildCurrentTelemetry, (p, tel) =>
                    {
                        LastCapturedPngPath = p;
                        LastFrameBefore = tel.frameBefore;
                        LastFrameAfter = tel.frameAfter;
                    });
                }

                bool pass = Navigator.CurrentState == QaMoveResult.Arrived && Navigator.AutoCrouchFrames > 0;
                LastReport = $"LowCeilingCrouch {(pass ? "PASS" : "FAIL")} | state={Navigator.CurrentState} startRes={startRes} walked={Navigator.TotalWalkedDistanceM:F2}m crouchF={Navigator.AutoCrouchFrames} jumps={Navigator.AutoJumpCount} end=({ctrl.transform.position.x:F2},{ctrl.transform.position.y:F2},{ctrl.transform.position.z:F2})";
                Debug.Log($"[QA-PILOT] {LastReport}");
            }
            finally
            {
                if (tempLintel != null) UnityEngine.Object.Destroy(tempLintel);
                QaInputVirtualizer.ReleaseAll();
                QaInputVirtualizer.IsActive = false;
                IsScenarioRunning = false;
            }
        }

        private float? SampleGroundY(float x, float z, float refY)
        {
            if (UnityEngine.Physics.Raycast(new Vector3(x, refY + 2.5f, z), Vector3.down, out RaycastHit hit, 6.0f, ~0, QueryTriggerInteraction.Ignore))
                return hit.point.y;
            return null;
        }

        private QaCaptureTelemetry BuildCurrentTelemetry()
        {
            var ctrl = UnityEngine.Object.FindAnyObjectByType<Stage1InteractivePlayController>();
            var t = new QaCaptureTelemetry { statusNote = LastReport };
            if (ctrl != null)
            {
                Vector3 p = ctrl.transform.position;
                t.playerPos = new[] { p.x, p.y, p.z };
                if (ctrl.PlayerCamera != null)
                {
                    t.cameraYaw = ctrl.PlayerCamera.transform.eulerAngles.y;
                    t.cameraPitch = ctrl.PlayerCamera.transform.eulerAngles.x;
                }
            }
            return t;
        }
    }
}
#endif
