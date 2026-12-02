#nullable enable
using System;

namespace Stratocraft.Physics.RigidTimber
{
    public enum GableClosureMethod : byte
    {
        BeveledHorizontalLogs = 0,
        VerticalBoardAndBatten = 1,
        WattleAndDaubInfill = 2,
        BargeboardAndFriezeTrim = 3,
        HipRoofFourSlope = 4
    }

    public readonly struct GableSurvivalCost
    {
        public readonly GableClosureMethod Method;
        public readonly int LogCount;
        public readonly int PlankCount;
        public readonly int StickCount;
        public readonly int WattleCount;
        public readonly int FiberCount;
        public readonly int ClayLumpCount;
        public readonly int LeftoverLogRefund;

        public GableSurvivalCost(
            GableClosureMethod method,
            int logCount,
            int plankCount,
            int stickCount,
            int wattleCount,
            int fiberCount,
            int clayLumpCount,
            int leftoverLogRefund)
        {
            Method = method;
            LogCount = logCount;
            PlankCount = plankCount;
            StickCount = stickCount;
            WattleCount = wattleCount;
            FiberCount = fiberCount;
            ClayLumpCount = clayLumpCount;
            LeftoverLogRefund = leftoverLogRefund;
        }
    }

    /// <summary>
    /// Saf (.NET 10 / 0 B GC) kalkan duvar üçgeni (gable) ve 4 eğimli kırma çatı (hip roof)
    /// geometri + hayatta kalma maliyet hesaplayıcısı.
    /// </summary>
    public static class GableRoofClosureMath
    {
        public static GableSurvivalCost GetSurvivalCost(GableClosureMethod method)
        {
            return method switch
            {
                GableClosureMethod.BeveledHorizontalLogs => new GableSurvivalCost(
                    method, logCount: 1, plankCount: 0, stickCount: 0, wattleCount: 0, fiberCount: 2, clayLumpCount: 0, leftoverLogRefund: 1),
                GableClosureMethod.VerticalBoardAndBatten => new GableSurvivalCost(
                    method, logCount: 0, plankCount: 4, stickCount: 2, wattleCount: 0, fiberCount: 0, clayLumpCount: 0, leftoverLogRefund: 0),
                GableClosureMethod.WattleAndDaubInfill => new GableSurvivalCost(
                    method, logCount: 0, plankCount: 0, stickCount: 2, wattleCount: 2, fiberCount: 2, clayLumpCount: 4, leftoverLogRefund: 0),
                GableClosureMethod.BargeboardAndFriezeTrim => new GableSurvivalCost(
                    method, logCount: 0, plankCount: 2, stickCount: 1, wattleCount: 0, fiberCount: 0, clayLumpCount: 0, leftoverLogRefund: 0),
                GableClosureMethod.HipRoofFourSlope => new GableSurvivalCost(
                    method, logCount: 0, plankCount: 4, stickCount: 2, wattleCount: 0, fiberCount: 2, clayLumpCount: 0, leftoverLogRefund: 0),
                _ => new GableSurvivalCost(method, 0, 0, 0, 0, 0, 0, 0)
            };
        }

        /// <summary>
        /// Eğimli çatı üçgeni altında yatay kütük sırasının alt ve üst yarı-genişliklerini hesaplar.
        /// Düz kutu yerine merdiven boşluğu bırakmayan açılı trapez (bevel-cut) verir.
        /// </summary>
        public static bool ComputeBeveledCourseTrapezoid(
            float halfSpanM,
            float ridgeRiseM,
            float yBottomLocal,
            float yTopLocal,
            float insetM,
            out float halfWidthBottom,
            out float halfWidthTop)
        {
            float span = MathF.Max(0.10f, halfSpanM);
            float rise = MathF.Max(0.10f, ridgeRiseM);
            float y0 = Math.Clamp(yBottomLocal, 0f, rise);
            float y1 = Math.Clamp(yTopLocal, 0f, rise);

            if (y1 <= y0 + 0.005f)
            {
                halfWidthBottom = 0f;
                halfWidthTop = 0f;
                return false;
            }

            float t0 = y0 / rise;
            float t1 = y1 / rise;

            halfWidthBottom = MathF.Max(0f, span * (1f - t0) - MathF.Max(0f, insetM));
            halfWidthTop = MathF.Max(0f, span * (1f - t1) - MathF.Max(0f, insetM));
            return halfWidthBottom > 0.04f;
        }

        /// <summary>
        /// Düşey bindirmeli tahta (Board &amp; Batten) diliminin yatay merkezi, genişliği ve üçgen eğimine göre tepe yüksekliğini hesaplar.
        /// </summary>
        public static bool ComputeVerticalBoardStripBounds(
            float halfSpanM,
            float ridgeRiseM,
            int stripIndex,
            int totalStrips,
            out float centerU,
            out float stripWidth,
            out float topHeight)
        {
            float span = MathF.Max(0.10f, halfSpanM);
            float rise = MathF.Max(0.10f, ridgeRiseM);
            int count = Math.Max(1, totalStrips);
            int idx = Math.Clamp(stripIndex, 0, count - 1);

            stripWidth = (2f * span) / count;
            centerU = -span + (idx + 0.5f) * stripWidth;

            float absU = MathF.Abs(centerU);
            float t = Math.Clamp(1f - absU / span, 0f, 1f);
            topHeight = rise * t;
            return topHeight > 0.02f;
        }

        /// <summary>
        /// Dikdörtgen veya kare çatı tabanı için 4 eğimli kırma çatı (Hip Roof) mahya ve eğim açısı parametrelerini üretir.
        /// </summary>
        public static void ComputeHipRoofGeometry(
            float widthX,
            float depthZ,
            float eaveY,
            float ridgeRiseM,
            out float ridgeLength,
            out float ridgeOffsetAlongLongAxis,
            out bool ridgeAlongX,
            out float sideSlopeAngleDeg,
            out float hipSlopeAngleDeg)
        {
            _ = eaveY;
            float wx = MathF.Max(0.50f, widthX);
            float dz = MathF.Max(0.50f, depthZ);
            float rise = MathF.Max(0.25f, ridgeRiseM);

            ridgeAlongX = wx >= dz;
            float longSpan = ridgeAlongX ? wx : dz;
            float shortSpan = ridgeAlongX ? dz : wx;
            float halfShort = shortSpan * 0.5f;

            if (longSpan > shortSpan + 0.25f)
            {
                ridgeLength = longSpan - shortSpan;
            }
            else
            {
                // Kare taban: 4 üçgen yüzey tek merkez mahya noktasında birleşir (piramit/kırma tepe).
                ridgeLength = 0f;
            }

            ridgeOffsetAlongLongAxis = ridgeLength * 0.5f;
            float hipRun = MathF.Max(0.25f, longSpan * 0.5f - ridgeOffsetAlongLongAxis);

            sideSlopeAngleDeg = MathF.Atan2(rise, halfShort) * (180f / MathF.PI);
            hipSlopeAngleDeg = MathF.Atan2(rise, hipRun) * (180f / MathF.PI);
        }
    }
}
