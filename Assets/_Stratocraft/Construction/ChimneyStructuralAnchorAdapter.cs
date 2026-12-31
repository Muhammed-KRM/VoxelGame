#nullable enable
using System;
using System.Numerics;

namespace Stratocraft.Construction
{
    /// <summary>
    /// Faz S1 (HATA-1 Kesin Cozumu): Somine ve baca safti icin cati/ara-kat bosluk kutusu
    /// ve cok nokta ankraj (taban + ara kat + cati yakasi) durum degerlendirmesi (0-GC).
    /// Baca asla 6 cm oturma boslugunda 32 derece yana yatipta havada kilitlenmez!
    /// </summary>
    public readonly struct ChimneyAnchorState
    {
        public readonly bool BaseSlabSupported;
        public readonly bool WallTieIntact;
        public readonly bool RoofCollarIntact;
        public readonly float SettlementGapM;
        public readonly bool ShouldSnapDownToSlab;
        public readonly bool ShouldTopple;

        public ChimneyAnchorState(
            bool baseSlabSupported,
            bool wallTieIntact,
            bool roofCollarIntact,
            float settlementGapM,
            bool shouldSnapDownToSlab,
            bool shouldTopple)
        {
            BaseSlabSupported = baseSlabSupported;
            WallTieIntact = wallTieIntact;
            RoofCollarIntact = roofCollarIntact;
            SettlementGapM = settlementGapM;
            ShouldSnapDownToSlab = shouldSnapDownToSlab;
            ShouldTopple = shouldTopple;
        }
    }

    public static class ChimneyStructuralAnchorAdapter
    {
        /// <summary>Baca safti icin standart doseme/cati gecis boslugu (m).</summary>
        public const float DefaultShaftClearanceHalfExtentM = 0.48f; // 0.96m x 0.96m

        /// <summary>Bu miktara kadar olan kucuk yerlesim farklari devrilme degil, dikey oturma (snap) olarak giderilir.</summary>
        public const float MaxVerticalSnapToleranceM = 0.16f;

        /// <summary>Verilen somine taban merkezinde belirtilen Y araligi icin baca bosluk kontrolu.</summary>
        public static bool OverlapsChimneyShaftXZ(
            Vector3 elementCenter,
            Vector3 elementHalfExtentsXZ,
            Vector3 chimneyBaseCenter,
            float shaftHalfExtentM = DefaultShaftClearanceHalfExtentM)
        {
            float dx = MathF.Abs(elementCenter.X - chimneyBaseCenter.X);
            float dz = MathF.Abs(elementCenter.Z - chimneyBaseCenter.Z);
            return dx < (elementHalfExtentsXZ.X + shaftHalfExtentM - 0.04f) &&
                   dz < (elementHalfExtentsXZ.Z + shaftHalfExtentM - 0.04f);
        }

        /// <summary>
        /// Taban doseme, yanal duvar bagi ve cati yakasi ankrajlarina gore bacanin devrilip devrilmeyecegini
        /// veya kucuk farki kapatip dikey oturacagini deterministik olarak degerlendirir.
        /// </summary>
        public static ChimneyAnchorState EvaluateAnchorStability(
            bool hasSlabUnderBase,
            float verticalGapToSlabM,
            bool hasIntactWallTie,
            bool hasIntactRoofCollar)
        {
            float safeGap = MathF.Max(0f, verticalGapToSlabM);

            // Kucuk yukseklik toleransi (<= 0.16 m) devrilmeye neden olmaz, temiz dikey oturma yapilir.
            if (hasSlabUnderBase && safeGap <= MaxVerticalSnapToleranceM)
            {
                return new ChimneyAnchorState(
                    baseSlabSupported: true,
                    wallTieIntact: hasIntactWallTie,
                    roofCollarIntact: hasIntactRoofCollar,
                    settlementGapM: safeGap,
                    shouldSnapDownToSlab: safeGap > 0.005f,
                    shouldTopple: false);
            }

            // Taban destek yokken iki yanal ankraj (duvar + cati) de kopmussa veya duvar bagi yoksa devrilir.
            bool laterallyHeld = hasIntactWallTie && hasIntactRoofCollar;
            bool shouldTopple = !hasSlabUnderBase && !laterallyHeld;

            return new ChimneyAnchorState(
                baseSlabSupported: hasSlabUnderBase,
                wallTieIntact: hasIntactWallTie,
                roofCollarIntact: hasIntactRoofCollar,
                settlementGapM: safeGap,
                shouldSnapDownToSlab: false,
                shouldTopple: shouldTopple);
        }

        /// <summary>
        /// Devrilmekte olan bacanin 32 derecede havada donmasini onler: zemin/duvara temas yoksa
        /// gercekci sekilde yere kadar serbestce devrilmesini (0..88 deg) saglar.
        /// </summary>
        public static float StepToppleAngleDeg(float currentTiltDeg, float deltaTimeSec, bool landedOnFloor)
        {
            if (landedOnFloor && currentTiltDeg > 0.5f && currentTiltDeg < 75f)
            {
                // Havada/egimde yarim kilitlenmeden yere tam devrilme tamamlanir.
                return MathF.Min(88f, currentTiltDeg + 140f * MathF.Max(0.001f, deltaTimeSec));
            }
            return MathF.Min(88f, currentTiltDeg + 95f * MathF.Max(0.001f, deltaTimeSec));
        }
    }
}
