#nullable enable
#if UNITY_EDITOR
using System;
using Stratocraft.Character;
using UnityEngine;

namespace Stratocraft.Editor.QaPilot
{
    [Serializable]
    public sealed class QaAiActionCommand
    {
        public string cmd = string.Empty; // MoveTo | LookAt | TapKey | HoldKey | ReleaseAll | Capture | RunScenario
        public float[] target = new float[3];
        public string key = string.Empty;
        public bool held;
        public string scenario = string.Empty;
        public string label = "ai_step";
        public bool captureAfter;
    }

    [Serializable]
    public sealed class QaAiObservation
    {
        public int frame;
        public float[] pos = new float[3];
        public float yaw;
        public float pitch;
        public string moveState = string.Empty;
        public int difficultyPreset;
        public string lastReport = string.Empty;
        public string screenshotPath = string.Empty;
    }

    /// <summary>
    /// Modül 5 (Faz QA-5): Modele bağımsız JSON Gözlem/Aksiyon köprüsü.
    /// Antigravity, Gemini Flash-Lite, Groq, Cerebras veya yerel Ollama hiçbir oyun kodu değişmeden bağlanabilir.
    /// </summary>
    public static class QaExternalAiBridge
    {
        public static string BuildObservationJson()
        {
            QaScenarioRunner runner = QaScenarioRunner.EnsureInstance();
            var ctrl = UnityEngine.Object.FindAnyObjectByType<Stage1InteractivePlayController>();
            var obs = new QaAiObservation
            {
                frame = Time.frameCount,
                moveState = runner.Navigator.CurrentState.ToString(),
                difficultyPreset = Stage1GameSettings.DifficultyPreset,
                lastReport = runner.LastReport,
                screenshotPath = runner.LastCapturedPngPath
            };
            if (ctrl != null)
            {
                Vector3 p = ctrl.transform.position;
                obs.pos = new[] { p.x, p.y, p.z };
                if (ctrl.PlayerCamera != null)
                {
                    obs.yaw = ctrl.PlayerCamera.transform.eulerAngles.y;
                    obs.pitch = ctrl.PlayerCamera.transform.eulerAngles.x;
                }
            }
            return JsonUtility.ToJson(obs);
        }

        public static string ExecuteActionJson(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) return "{\"ok\":false,\"error\":\"empty\"}";
            QaAiActionCommand? cmd = JsonUtility.FromJson<QaAiActionCommand>(json);
            if (cmd == null || string.IsNullOrWhiteSpace(cmd.cmd)) return "{\"ok\":false,\"error\":\"invalid_cmd\"}";

            QaScenarioRunner runner = QaScenarioRunner.EnsureInstance();
            var ctrl = UnityEngine.Object.FindAnyObjectByType<Stage1InteractivePlayController>();

            switch (cmd.cmd)
            {
                case "MoveTo" when ctrl != null && cmd.target.Length == 3:
                    QaInputVirtualizer.IsActive = true;
                    var interior = ctrl.GetComponent<Stage1TimberInteriorController>();
                    var r = runner.Navigator.SetDestination(
                        ctrl.transform.position,
                        new Vector3(cmd.target[0], cmd.target[1], cmd.target[2]),
                        interior,
                        (x, z, ry) => UnityEngine.Physics.Raycast(new Vector3(x, ry + 2.5f, z), Vector3.down, out RaycastHit h, 6f) ? h.point.y : (float?)null);
                    if (cmd.captureAfter) runner.StartFreshCapture(cmd.label, 3);
                    return $"{{\"ok\":true,\"moveResult\":\"{r}\"}}";

                case "LookAt" when ctrl != null && cmd.target.Length == 3:
                    QaInputVirtualizer.IsActive = true;
                    QaInputVirtualizer.LookAtWorldPoint(
                        ctrl.transform.position + Vector3.up * 1.55f,
                        new Vector3(cmd.target[0], cmd.target[1], cmd.target[2]));
                    if (cmd.captureAfter) runner.StartFreshCapture(cmd.label, 3);
                    return "{\"ok\":true}";

                case "TapKey" when Enum.TryParse(cmd.key, true, out QaActionKey tk):
                    QaInputVirtualizer.IsActive = true;
                    QaInputVirtualizer.TapKey(tk);
                    if (cmd.captureAfter) runner.StartFreshCapture(cmd.label, 3);
                    return "{\"ok\":true}";

                case "HoldKey" when Enum.TryParse(cmd.key, true, out QaActionKey hk):
                    QaInputVirtualizer.IsActive = true;
                    QaInputVirtualizer.SetKeyHeld(hk, cmd.held);
                    return "{\"ok\":true}";

                case "ReleaseAll":
                    QaInputVirtualizer.ReleaseAll();
                    QaInputVirtualizer.IsActive = false;
                    return "{\"ok\":true}";

                case "Capture":
                    runner.StartFreshCapture(string.IsNullOrWhiteSpace(cmd.label) ? "ai_cap" : cmd.label, 3);
                    return "{\"ok\":true}";

                case "RunScenario":
                    runner.StartScenario(cmd.scenario);
                    return "{\"ok\":true}";

                default:
                    return "{\"ok\":false,\"error\":\"unsupported_cmd\"}";
            }
        }
    }
}
#endif
