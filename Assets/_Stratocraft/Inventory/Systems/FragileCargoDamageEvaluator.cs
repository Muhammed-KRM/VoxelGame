#nullable enable
using System;
using Stratocraft.Core.Logging;

namespace Stratocraft.Inventory.Systems
{
    /// <summary>
    /// R5.1 Kirilgan Kargo Hasari ve Yagmur Baglayici Bozulmasi (Saf C#, 0-GC).
    /// - Kirilgan esyalar: GlassPane(77), RoofTile(75), ClayCruciblePot(45), ClayTuyerePipe(43).
    ///   Korumasiz dusme &gt; 2.5 m veya sert carpma (impactSeverity01 &gt;= 0.40) -> %40..%100 kirilma.
    ///   StrawShippingCrate (134) icinde kirilma = %0. [F4] Creative bypass.
    /// - Yagmur: PortlandCementBag(106) topaklanir (-%85 -> 0.15x), QuicklimePowder(70) ekzotermik bozulur (0.0x).
    ///   Cati / SiteTarpaulinShed korumasi ve Creative bypass.
    /// [R5-FRAGILE] her kirilma olayinda, [R5-RAIN] ise bozulmaya gecis aninda (tur basina mandalli) bir kez yazilir.
    /// </summary>
    public static class FragileCargoDamageEvaluator
    {
        public const string LogTagFragile = "[R5-FRAGILE]";
        public const string LogTagRain = "[R5-RAIN]";

        public const float UnprotectedFallThresholdM = 2.5f;
        public const float HardImpactSeverityThreshold01 = 0.40f;
        public const float MinBreakageFraction01 = 0.40f;
        public const float MaxBreakageFraction01 = 1.00f;
        /// <summary>Dusme mesafesi bu kadar metre asildiginda %100 kirilma (2.5 m + 5.0 m = 7.5 m).</summary>
        public const float FullBreakageExtraFallM = 5.0f;

        public const float CementClumpStrengthMultiplier = 0.15f;
        public const float QuicklimeSpoiledStrengthMultiplier = 0.0f;
        public const float CementRainSpoilExposureSeconds = 8.0f;
        public const float QuicklimeRainSpoilExposureSeconds = 3.0f;

        private static bool s_CementLatched;
        private static bool s_QuicklimeLatched;

        public static bool IsFragileItem(int itemKindId) =>
            itemKindId == CanonicalInventoryItemIds.GlassPane ||
            itemKindId == CanonicalInventoryItemIds.RoofTile ||
            itemKindId == CanonicalInventoryItemIds.ClayCruciblePot ||
            itemKindId == CanonicalInventoryItemIds.ClayTuyerePipe;

        public static bool IsRainSensitiveBinder(int itemKindId) =>
            itemKindId == CanonicalInventoryItemIds.PortlandCementBag ||
            itemKindId == CanonicalInventoryItemIds.QuicklimePowder;

        /// <summary>
        /// Kirilma orani (0 = kirilmaz, 0.40..1.00 = tetiklendi). Korumasiz dusme &gt; 2.5 m VEYA impactSeverity01 &gt;= 0.40.
        /// Kutu icinde / Creative / kirilgan olmayan esya -> 0.
        /// </summary>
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

        /// <summary>
        /// Yiginin kirilan adedini hesaplar (en az 1, en fazla stackCount). true = en az 1 adet kirildi.
        /// </summary>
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

        /// <summary>Mandal durumlarini sifirlar (test / oyun yeniden baslatma).</summary>
        public static void ResetDiagnosticLatches()
        {
            s_CementLatched = false;
            s_QuicklimeLatched = false;
        }

        /// <summary>
        /// Yagmur altinda korumasiz kalan baglayicilarin bozulmasi. PortlandCementBag: topaklanir (0.15x);
        /// QuicklimePowder: ekzotermik tepki (0.0x). Cati/SiteTarpaulinShed korumasi ve Creative bypass.
        /// true = bozuldu (spoiled ile ayni). [R5-RAIN] logu bozulmaya gecis aninda bir kez yazilir.
        /// </summary>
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

            bool isCement = itemKindId == CanonicalInventoryItemIds.PortlandCementBag;
            bool isLime = itemKindId == CanonicalInventoryItemIds.QuicklimePowder;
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
