#nullable enable
using System;
using System.Runtime.CompilerServices;

namespace Stratocraft.Character
{
    /// <summary>
    /// Dalga Q2.2 (QA-AK-08): Screen.height * 0.56f crosshair baglam yuvasinda 4+ sistemin
    /// ust uste binmesini sifirlayan 0 B/kare oncelik arabulucusu.
    /// </summary>
    public sealed class Stage1CrosshairPromptArbiter
    {
        public const int PriorityGenericInteraction = 10;
        public const int PriorityWeatherInstrument = 20;
        public const int PriorityCampfireOrCooking = 30;
        public const int PriorityBloomeryOrAnvil = 40;
        public const int PriorityTorqueStation = 45;
        public const int PriorityWheelbarrowOrCart = 50;
        public const int PriorityWorkstationActive = 60;

        private bool _hasSubmission;
        private int _bestPriority;
        private string _bestText = string.Empty;
        private float _bestWidth = 580f;
        private float _bestHeight = 46f;
        private int _submissionCountThisFrame;

        public bool HasSubmission => _hasSubmission;
        public int BestPriority => _bestPriority;
        public string BestText => _bestText;
        public float BestWidth => _bestWidth;
        public float BestHeight => _bestHeight;
        public int SubmissionCountThisFrame => _submissionCountThisFrame;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void BeginFrame()
        {
            _hasSubmission = false;
            _bestPriority = int.MinValue;
            _bestText = string.Empty;
            _bestWidth = 580f;
            _bestHeight = 46f;
            _submissionCountThisFrame = 0;
        }

        public void Submit(int priority, string? text, float preferredWidth = 580f, float preferredHeight = 46f)
        {
            if (string.IsNullOrEmpty(text)) return;
            _submissionCountThisFrame++;
            if (!_hasSubmission || priority > _bestPriority)
            {
                _hasSubmission = true;
                _bestPriority = priority;
                _bestText = text;
                _bestWidth = Math.Clamp(preferredWidth, 240f, 760f);
                _bestHeight = Math.Clamp(preferredHeight, 28f, 110f);
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float ComputeSafeCrosshairBoxY(float screenHeight, float boxHeight, float activeBottomReservedPx)
        {
            float preferredY = screenHeight * 0.56f;
            float maxSafeY = screenHeight - activeBottomReservedPx - boxHeight - 10f;
            float minSafeY = screenHeight * 0.50f + 20f;
            return Math.Clamp(Math.Min(preferredY, maxSafeY), minSafeY, Math.Max(minSafeY, maxSafeY));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float ComputeSafeSwordBannerY(float screenHeight, float activeVitalsStackTopOffsetFromBottom, float bannerHeight = 44f)
        {
            float desired = screenHeight - Math.Max(140f, activeVitalsStackTopOffsetFromBottom) - bannerHeight - 10f;
            return Math.Clamp(desired, 72f, screenHeight - bannerHeight - 120f);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float ComputeSafeArenaOverlayY(
            float screenWidth,
            float boxX,
            float rawBoxY,
            bool isDebugF3PanelVisible,
            float f3PanelRightEdgePx = 680f,
            float f3PanelBottomEdgePx = 184f)
        {
            if (!isDebugF3PanelVisible) return Math.Max(12f, rawBoxY);
            float effectiveRight = Math.Min(f3PanelRightEdgePx, screenWidth * 0.62f);
            if (boxX < effectiveRight && rawBoxY < f3PanelBottomEdgePx)
            {
                return f3PanelBottomEdgePx;
            }
            return Math.Max(12f, rawBoxY);
        }
    }
}
