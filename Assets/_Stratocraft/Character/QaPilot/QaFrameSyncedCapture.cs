#nullable enable
#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using UnityEngine;

namespace Stratocraft.Editor.QaPilot
{
    [Serializable]
    public sealed class QaCaptureTelemetry
    {
        public string label = string.Empty;
        public string pngRelativePath = string.Empty;
        public int frameBefore;
        public int frameAfter;
        public float[] playerPos = new float[3];
        public float cameraYaw;
        public float cameraPitch;
        public string statusNote = string.Empty;
        public string timestampUtc = string.Empty;
    }

    /// <summary>
    /// Modül 3 (Faz QA-3): Garantili taze kare (en az 3 çizilmiş kare + WaitForEndOfFrame) ekran görüntüsü yakalayıcı.
    /// ASLA Assets/Screenshots/ altına yazmaz; repo kökünde Screenshots/QaPilot/ içine kaydeder.
    /// </summary>
    public static class QaFrameSyncedCapture
    {
        public const string OutputRelativeDir = "Screenshots/QaPilot";

        public static IEnumerator CaptureFreshFrameCoroutine(
            string label,
            int minWaitFrames,
            Func<QaCaptureTelemetry>? telemetryBuilder,
            Action<string, QaCaptureTelemetry>? onCaptured)
        {
            int safeWait = Mathf.Max(2, minWaitFrames);
            int frameBefore = Time.frameCount;

            while (Time.frameCount < frameBefore + safeWait)
            {
                yield return null;
            }
            yield return new WaitForEndOfFrame();

            int frameAfter = Time.frameCount;
            string safeLabel = SanitizeFileName(string.IsNullOrWhiteSpace(label) ? "qa_frame" : label);
            string stamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss_fff");
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string outDir = Path.Combine(projectRoot, "Screenshots", "QaPilot");
            Directory.CreateDirectory(outDir);

            string relPng = $"{OutputRelativeDir}/{safeLabel}_{stamp}.png";
            string fullPng = Path.Combine(outDir, $"{safeLabel}_{stamp}.png");
            string fullJson = Path.Combine(outDir, $"{safeLabel}_{stamp}.json");

            Texture2D? tex = ScreenCapture.CaptureScreenshotAsTexture();
            if (tex != null)
            {
                try
                {
                    byte[] pngBytes = tex.EncodeToPNG();
                    File.WriteAllBytes(fullPng, pngBytes);
                }
                finally
                {
                    UnityEngine.Object.Destroy(tex);
                }
            }

            QaCaptureTelemetry telemetry = telemetryBuilder != null ? telemetryBuilder() : new QaCaptureTelemetry();
            telemetry.label = safeLabel;
            telemetry.pngRelativePath = relPng;
            telemetry.frameBefore = frameBefore;
            telemetry.frameAfter = frameAfter;
            telemetry.timestampUtc = DateTime.UtcNow.ToString("O");

            File.WriteAllText(fullJson, JsonUtility.ToJson(telemetry, true));
            onCaptured?.Invoke(fullPng, telemetry);
        }

        private static string SanitizeFileName(string raw)
        {
            char[] invalid = Path.GetInvalidFileNameChars();
            char[] chars = raw.ToCharArray();
            for (int i = 0; i < chars.Length; i++)
            {
                if (Array.IndexOf(invalid, chars[i]) >= 0 || chars[i] == ' ')
                {
                    chars[i] = '_';
                }
            }
            return new string(chars);
        }
    }
}
#endif
