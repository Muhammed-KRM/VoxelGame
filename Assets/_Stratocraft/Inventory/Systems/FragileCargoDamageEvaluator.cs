#nullable enable
using System;
using Stratocraft.Contracts.Items;
using Stratocraft.Core.Logging;
using Stratocraft.Items;

namespace Stratocraft.Inventory.Systems
{
    /// <summary>
    /// R5.1 Kirilgan Kargo Hasari ve Yagmur Baglayici Bozulmasi (Saf C#, 0-GC).
    /// Faz 1: Kirilgan ve yagmura hassas esya bayraklari dogrudan <see cref="MasterItemRegistry"/> uzerinden okunur.
    /// </summary>
    public static class FragileCargoDamageEvaluator
    {
        public const string LogTagFragile = "[R5-FRAGILE]";
        public const string LogTagRain = "[R5-RAIN]";

        public const float UnprotectedFallThresholdM = 2.5f;
        public const float HardImpactSeverityThreshold01 = 0.40f;
        public const float MinBreakageFraction01 = 0.40f;
        public const float MaxBreakageFraction01 = 1.00f;
        public const float FullBreakageExtraFallM = 5.0f;

        public const float CementClumpStrengthMultiplier = 0.15f;
        public const float QuicklimeSpoiledStrengthMultiplier = 0.0f;
        public const float CementRainSpoilExposureSeconds = 8.0f;
        public const float QuicklimeRainSpoilExposureSeconds = 3.0f;

        private static bool s_CementLatched;
        private static bool s_QuicklimeLatched;

        public static bool IsFragileItem(int itemKindId) =>
            itemKindId >= MasterItemRegistry.MinItemKindId &&
            itemKindId <= MasterItemRegistry.MaxItemKindId &&
            MasterItemRegistry.GetByRawId((ushort)itemKindId).IsFragile;

        public static bool IsRainSensitiveBinder(int itemKindId) =>
            itemKindId >= MasterItemRegistry.MinItemKindId &&
            itemKindId <= MasterItemRegistry.MaxItemKindId &&
            MasterItemRegistry.GetByRawId((ushort)itemKindId).IsRainSensitive;

        public static float ComputeBreakageFraction01(
            int itemKindId,
            float fallDistanceM,
            float impactSeverity01,
            bool isInsideStrawShippingCrate,
            bool isCreativeMode)
        {
            if (isCreativeMode || isInsideStrawShippingCrate || !IsFragileItem(itemKindId)) return 0.0f;

            float fall = float.IsFinite(fallDistanceM) ? MathF.Max(0.0f, fallDistanceM) : 0.0f;
            float impact = float.IsFinite(impactSeverity01) ? Math.Clamp(impactSeverity01, 0.0f, 1.0f) : 0.0f;
            bool fallTrigger = fall > UnprotectedFallThresholdM;
            bool impactTrigger = impact >= HardImpactSeverityThreshold01;
            if (!fallTrigger && !impactTrigger) return 0.0f;

            float fallSeverity = fallTrigger ? Math.Clamp((fall - UnprotectedFallThresholdM) / FullBreakageExtraFallM, 0.0f, 1.0f) : 0.0f;
            float impactSeverity = impactTrigger
                ? Math.Clamp((impact - HardImpactSeverityThreshold01) / (1.0f - HardImpactSeverityThreshold01), 0.0f, 1.0f)
                : 0.0f;
            float severity = MathF.Max(fallSeverity, impactSeverity);
            return MinBreakageFraction01 + (MaxBreakageFraction01 - MinBreakageFraction01) * severity;
        }

        public static bool EvaluateFragileBreakage(
            int itemKindId,
            int stackCount,
            float fallDistanceM,
            float impactSeverity01,
            bool isInsideStrawShippingCrate,
            bool isCreativeMode,
            out int brokenCount)
        {
            brokenCount = 0;
            if (stackCount <= 0) return false;

            float fraction = ComputeBreakageFraction01(itemKindId, fallDistanceM, impactSeverity01, isInsideStrawShippingCrate, isCreativeMode);
            if (fraction <= 0.0f) return false;

            int broken = (int)MathF.Ceiling(stackCount * fraction - 0.0001f);
            brokenCount = Math.Clamp(broken, 1, stackCount);

            RevisionDiagnosticLogger.LogEvent(
                LogTagFragile,
                nameof(EvaluateFragileBreakage),
                $"Break kind={itemKindId} stack={stackCount} broken={brokenCount} fraction={fraction:F2} fallM={fallDistanceM:F2} impact01={impactSeverity01:F2}");
            return true;
        }

        public static void ResetDiagnosticLatches()
        {
            s_CementLatched = false;
            s_QuicklimeLatched = false;
        }

        public static bool EvaluateRainBinderSpoilage(
            int itemKindId,
            bool isUnderActiveRain,
            bool isProtectedByRoofOrTarpaulinShed,
            bool isCreativeMode,
            float exposedSeconds,
            out bool spoiled,
            out float strengthMultiplier)
        {
            spoiled = false;
            strengthMultiplier = 1.0f;

            if (!IsRainSensitiveBinder(itemKindId)) return false;
            bool isCement = itemKindId == (int)InventoryItemKind.PortlandCementBag;
            bool isLime = itemKindId == (int)InventoryItemKind.QuicklimePowder;
            if (!isCement && !isLime) return false;

            float exposed = float.IsFinite(exposedSeconds) ? MathF.Max(0.0f, exposedSeconds) : 0.0f;
            float threshold = isCement ? CementRainSpoilExposureSeconds : QuicklimeRainSpoilExposureSeconds;
            bool exposedToRain = !isCreativeMode && isUnderActiveRain && !isProtectedByRoofOrTarpaulinShed && exposed >= threshold;

            if (!exposedToRain)
            {
                if (isCement) s_CementLatched = false; else s_QuicklimeLatched = false;
                return false;
            }

            spoiled = true;
            strengthMultiplier = isCement ? CementClumpStrengthMultiplier : QuicklimeSpoiledStrengthMultiplier;

            bool alreadyLatched = isCement ? s_CementLatched : s_QuicklimeLatched;
            if (!alreadyLatched)
            {
                if (isCement) s_CementLatched = true; else s_QuicklimeLatched = true;
                RevisionDiagnosticLogger.LogEvent(
                    LogTagRain,
                    nameof(EvaluateRainBinderSpoilage),
                    isCement
                        ? $"Spoil kind={itemKindId} PortlandCementBag clumped strengthMult={strengthMultiplier:F2} exposedS={exposed:F1}"
                        : $"Spoil kind={itemKindId} QuicklimePowder exothermic strengthMult={strengthMultiplier:F2} exposedS={exposed:F1}");
            }

            return true;
        }
    }
}
