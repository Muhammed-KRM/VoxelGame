#nullable enable
using System;
using System.Runtime.CompilerServices;

namespace Stratocraft.Core.Construction
{
    /// <summary>
    /// Tek kaynakli kanonik marangozluk olcu ve derz sabitleri.
    /// [N] Planlayici, FPS elle insa, [F2] sablon evi ve Koy/Kasaba yerlesim binalari
    /// birebir ayni olcu ve bay-kirpma matematigini buradan okur (0-GC, .NET 10 + Unity 6).
    /// </summary>
    public static class CanonicalCarpentrySpec
    {
        // Ana tasiyici ve duvar kutugu caplari (m)
        public const float PostDiameterM = 0.34f;
        public const float WallLogDiameterM = 0.28f;
        public const float ModularWallLogDiameterM = 0.36f;
        public const float BeamDiameterM = 0.30f;
        public const float TieBeamDiameterM = 0.22f;
        public const float RidgeBeamDiameterM = 0.28f;
        public const float RafterDiameterM = 0.22f;

        // Kanonik marangoz tahtasi / kalas olculeri ve derz adimlari (m)
        public const float PlankWidthM = 0.24f;
        public const float PlankThicknessM = 0.045f;
        public const float CanonicalPlankLengthM = 2.20f;
        public const float FloorRowPitchM = 0.246f;
        public const float RoofRowPitchM = 0.246f;
        public const float FloorRowSeamGapM = 0.006f;
        public const float RoofRowSeamGapM = 0.006f;

        // Aks derzleri, sacak tasmasi ve mahya kapak tahtasi (m)
        public const float RoofBaySeamGapM = 0.008f;
        public const float FloorBaySeamGapM = 0.006f;
        public const float RoofEaveOverhangM = 0.12f;
        public const float RidgeCapWidthM = 0.32f;
        public const float RidgeCapSeamGapM = 0.012f;

        // Cati egimi, mertek araligi, kat yuksekligi ve temel gomulme (m / deg)
        public const float DefaultRoofPitchDeg = 32.0f;
        public const float DefaultShedPitchDeg = 18.0f;
        public const float DefaultRafterBaySpanM = 1.60f;
        public const float MaxRafterBaySpanM = 1.80f;
        public const float DefaultStoryHeightM = 3.10f;
        public const float DefaultPostEmbedDepthM = 0.65f;
        public const float WallCoursePitchM = 0.345f;

        /// <summary>
        /// Tek bir aciklik (bay) icin komsu kalaslarla 0.000m es-duzlemli cakismayan
        /// kirpilmis kalas merkezi, uzunlugu ve [minX, maxX] araligini hesaplar.
        /// Dis acikliklarda (isFirstBay / isLastBay) yalnizca outerOverhangM kadar sacak tasmasi eklenir.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void ComputeClampedBayPlankInterval(
            float bayLeftX,
            float bayRightX,
            bool isFirstBay,
            bool isLastBay,
            float outerOverhangM,
            float seamGapM,
            out float centerX,
            out float lengthM,
            out float minX,
            out float maxX)
        {
            float x0 = isFirstBay ? (bayLeftX - outerOverhangM) : bayLeftX;
            float x1 = isLastBay ? (bayRightX + outerOverhangM) : bayRightX;
            float span = x1 - x0;
            float clampedGap = MathF.Max(0.004f, seamGapM);
            float segLen = MathF.Max(0.25f, span - clampedGap);
            if (span > 0.01f && segLen > span - 0.004f)
            {
                segLen = MathF.Max(0.01f, span - MathF.Min(clampedGap, span * 0.1f));
            }
            centerX = 0.5f * (x0 + x1);
            lengthM = segLen;
            minX = centerX - segLen * 0.5f;
            maxX = centerX + segLen * 0.5f;
        }
    }
}
