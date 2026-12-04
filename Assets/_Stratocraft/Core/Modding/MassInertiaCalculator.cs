#nullable enable
using System;
using System.Numerics;

namespace Stratocraft.Core.Modding
{
    /// <summary>
    /// Bilesik carpistirici sekillerinden (OrientedBox, Sphere, Capsule) analitik hacim,
    /// yerel kutle merkezi (CenterOfMassLocal) ve Paralel Eksen Teoremi ile asal eylemsizlik momenti
    /// (InertiaDiagonalLocal) hesaplayan 0-GC saf C# yardimcisi.
    /// </summary>
    public static class MassInertiaCalculator
    {
        private const float FourThirdsPi = (4.0f / 3.0f) * MathF.PI;
        private const float MinPositiveExtent = 0.002f;

        /// <summary>
        /// Tekil bir bilesik seklin hacmini (m^3) ve seklin yerel eksenlerinden ust ebeveyn eksenlerine
        /// dondurulmus birim-kutleli (I / m) asal eylemsizlik diyagonalini hesaplar.
        /// </summary>
        public static void ComputeShapeVolumeAndLocalInertia(
            in CompoundColliderShape shape,
            out float volumeM3,
            out Vector3 unitMassInertiaDiag)
        {
            Vector3 localDiag;
            switch (shape.Kind)
            {
                case CompoundColliderKind.Sphere:
                {
                    float r = MathF.Max(MinPositiveExtent, shape.HalfExtentsOrRadius.X);
                    volumeM3 = FourThirdsPi * r * r * r;
                    float iSphere = 0.4f * r * r;
                    localDiag = new Vector3(iSphere, iSphere, iSphere);
                    break;
                }
                case CompoundColliderKind.Capsule:
                {
                    // HalfExtentsOrRadius = (radius, halfLengthAlongY, 0)
                    // Kapsul: silindir kismi halfCyl = Max(0, halfTotalY - r) veya acik silindir yarim yuksekligi.
                    // Tutarlilik icin: X = yaricap r, Y = yarim toplam uzunluk (en az r); silindir uzunlugu h = 2 * Max(0, Y - r).
                    float r = MathF.Max(MinPositiveExtent, shape.HalfExtentsOrRadius.X);
                    float halfTotalY = MathF.Max(r, shape.HalfExtentsOrRadius.Y);
                    float cylLen = 2.0f * MathF.Max(0f, halfTotalY - r);
                    float vCyl = MathF.PI * r * r * cylLen;
                    float vSphere = FourThirdsPi * r * r * r;
                    volumeM3 = MathF.Max(1e-8f, vCyl + vSphere);

                    float mCylFrac = vCyl / volumeM3;
                    float mSphFrac = vSphere / volumeM3;

                    // Y ekseni simetri ekseni: silindir I_yy = 0.5*r^2, I_xx=I_zz = (1/12)*h^2 + (1/4)*r^2
                    float iCylY = 0.5f * r * r;
                    float iCylXZ = (1.0f / 12.0f) * (cylLen * cylLen) + 0.25f * r * r;

                    // Yarim kureler merkezleri +/- (cylLen/2 + 3r/8) mesafede: tam analitik formul
                    float iSph = 0.4f * r * r;
                    float hemiCenterY = 0.5f * cylLen + 0.375f * r;
                    float iSphXZ = iSph + hemiCenterY * hemiCenterY - 0.140625f * r * r + 0.140625f * r * r;

                    float iY = mCylFrac * iCylY + mSphFrac * iSph;
                    float iXZ = mCylFrac * iCylXZ + mSphFrac * iSphXZ;
                    localDiag = new Vector3(iXZ, iY, iXZ);
                    break;
                }
                default: // CompoundColliderKind.OrientedBox
                {
                    float hx = MathF.Max(MinPositiveExtent, shape.HalfExtentsOrRadius.X);
                    float hy = MathF.Max(MinPositiveExtent, shape.HalfExtentsOrRadius.Y);
                    float hz = MathF.Max(MinPositiveExtent, shape.HalfExtentsOrRadius.Z);
                    volumeM3 = 8.0f * hx * hy * hz;
                    // Kutu tam boyutlari: w=2hx, h=2hy, d=2hz => I_xx/m = (h^2+d^2)/12 = (hy^2+hz^2)/3
                    localDiag = new Vector3(
                        (hy * hy + hz * hz) / 3.0f,
                        (hx * hx + hz * hz) / 3.0f,
                        (hx * hx + hy * hy) / 3.0f);
                    break;
                }
            }

            // Seklin kendi LocalRotation'i varsa I' = R * diag(I) * R^T diyagonalini ebeveyn eksenine cevir
            Quaternion q = NormalizeSafe(shape.LocalRotation);
            if (MathF.Abs(q.W) > 0.99999f)
            {
                unitMassInertiaDiag = localDiag;
                return;
            }

            Vector3 r0 = Vector3.Transform(Vector3.UnitX, q);
            Vector3 r1 = Vector3.Transform(Vector3.UnitY, q);
            Vector3 r2 = Vector3.Transform(Vector3.UnitZ, q);

            // R'nin sutunlari r0, r1, r2 -> I'_aa = r0_a^2 * Ix + r1_a^2 * Iy + r2_a^2 * Iz
            unitMassInertiaDiag = new Vector3(
                r0.X * r0.X * localDiag.X + r1.X * r1.X * localDiag.Y + r2.X * r2.X * localDiag.Z,
                r0.Y * r0.Y * localDiag.X + r1.Y * r1.Y * localDiag.Y + r2.Y * r2.Y * localDiag.Z,
                r0.Z * r0.Z * localDiag.X + r1.Z * r1.Z * localDiag.Y + r2.Z * r2.Z * localDiag.Z);
        }

        /// <summary>
        /// Bilesik sekil dizisinden hacim agirlikli yerel kutle merkezini (CenterOfMassLocal) ve
        /// Paralel Eksen Teoremi ile CoM etrafindaki asal eylemsizlik diyagonalini (kg*m^2) hesaplar.
        /// </summary>
        public static void ComputeCompoundMassProperties(
            ReadOnlySpan<CompoundColliderShape> shapes,
            float totalMassKg,
            out Vector3 centerOfMassLocal,
            out Vector3 inertiaDiagonalAroundCoM)
        {
            float safeMass = MathF.Max(0.005f, totalMassKg);
            if (shapes.Length == 0)
            {
                centerOfMassLocal = Vector3.Zero;
                float iso = safeMass * (1.0f / 6.0f);
                inertiaDiagonalAroundCoM = new Vector3(iso, iso, iso);
                return;
            }

            float totalVol = 0f;
            Vector3 weightedCenterSum = Vector3.Zero;

            for (int i = 0; i < shapes.Length; i++)
            {
                ComputeShapeVolumeAndLocalInertia(in shapes[i], out float vol, out _);
                totalVol += vol;
                weightedCenterSum += shapes[i].LocalCenter * vol;
            }

            if (totalVol <= 1e-10f)
            {
                centerOfMassLocal = Vector3.Zero;
                float iso = safeMass * 0.01f;
                inertiaDiagonalAroundCoM = new Vector3(iso, iso, iso);
                return;
            }

            centerOfMassLocal = weightedCenterSum / totalVol;

            Vector3 totalInertia = Vector3.Zero;
            for (int i = 0; i < shapes.Length; i++)
            {
                ComputeShapeVolumeAndLocalInertia(in shapes[i], out float vol, out Vector3 unitDiag);
                float partMass = safeMass * (vol / totalVol);
                Vector3 d = shapes[i].LocalCenter - centerOfMassLocal;

                // Paralel Eksen Teoremi: I = I_local + m * diag(dy^2 + dz^2, dx^2 + dz^2, dx^2 + dy^2)
                totalInertia.X += partMass * (unitDiag.X + d.Y * d.Y + d.Z * d.Z);
                totalInertia.Y += partMass * (unitDiag.Y + d.X * d.X + d.Z * d.Z);
                totalInertia.Z += partMass * (unitDiag.Z + d.X * d.X + d.Y * d.Y);
            }

            inertiaDiagonalAroundCoM = new Vector3(
                MathF.Max(1e-6f, totalInertia.X),
                MathF.Max(1e-6f, totalInertia.Y),
                MathF.Max(1e-6f, totalInertia.Z));
        }

        /// <summary>
        /// Kutu dis sinirlarindan (BoundsMeters) tek-kutu analitik eylemsizlik diyagonali hesaplar.
        /// </summary>
        public static Vector3 ComputeAnalyticalBoxInertia(Vector3 boundsMeters, float massKg)
        {
            float m = MathF.Max(0.005f, massKg);
            float w = MathF.Max(0.004f, boundsMeters.X);
            float h = MathF.Max(0.004f, boundsMeters.Y);
            float d = MathF.Max(0.004f, boundsMeters.Z);
            return new Vector3(
                m * (h * h + d * d) / 12.0f,
                m * (w * w + d * d) / 12.0f,
                m * (w * w + h * h) / 12.0f);
        }

        private static Quaternion NormalizeSafe(Quaternion q)
        {
            float lenSq = q.LengthSquared();
            if (lenSq <= 1e-12f)
                return Quaternion.Identity;
            return Quaternion.Normalize(q);
        }
    }
}
