#nullable enable
using System;

namespace Stratocraft.Physics.RigidTimber.SparseDsm
{
    public enum StructuralSchoolKind : byte
    {
        TimberC24 = 0,
        MasonryBrick = 1,
        AshlarStone = 2,
        ReinforcedConcrete = 3,
        SteelFrame = 4
    }

    /// <summary>
    /// Eurocode 2 (Beton), 3 (Celik), 5 (Ahsap C24) ve 6 (Yigma) gercek malzeme sabitleri.
    /// Tum birimler SI (kg/m3, Pa, m) cinsindendir; DOK3 arastirmasiyla birebir uyumludur.
    /// </summary>
    public readonly struct StructuralMaterialProps
    {
        public readonly StructuralSchoolKind School;
        public readonly float DensityKgPerM3;
        public readonly float YoungsModulusPa;
        public readonly float ShearModulusPa;
        public readonly float CompStrengthPa;
        public readonly float TensStrengthPa;
        public readonly float ShearStrengthPa;
        public readonly float EffectiveLengthK;

        public StructuralMaterialProps(
            StructuralSchoolKind school,
            float densityKgPerM3,
            float youngsModulusPa,
            float shearModulusPa,
            float compStrengthPa,
            float tensStrengthPa,
            float shearStrengthPa,
            float effectiveLengthK)
        {
            School = school;
            DensityKgPerM3 = densityKgPerM3;
            YoungsModulusPa = youngsModulusPa;
            ShearModulusPa = shearModulusPa;
            CompStrengthPa = compStrengthPa;
            TensStrengthPa = tensStrengthPa;
            ShearStrengthPa = shearStrengthPa;
            EffectiveLengthK = effectiveLengthK;
        }
    }

    public static class StructuralMaterialCatalog
    {
        /// <summary>Secilen ekol ve harc/beton kur oranina gore etkin malzeme ozelliklerini dondurur (0-GC).</summary>
        public static StructuralMaterialProps Get(StructuralSchoolKind school, float cureRatio01 = 1.0f)
        {
            float c = Math.Clamp(cureRatio01, 0.10f, 1.0f);
            switch (school)
            {
                case StructuralSchoolKind.TimberC24:
                    // EN 338 C24: rho_mean=420, E=11 GPa, G=0.69 GPa, fc=21 MPa, fm/ft=14.5 MPa, fv=4 MPa
                    return new StructuralMaterialProps(school, 420f, 11.0e9f, 0.69e9f, 21.0e6f, 14.5e6f, 4.0e6f, 1.0f);
                case StructuralSchoolKind.MasonryBrick:
                    // EN 1996-1-1: fb=20, M10 harc -> fk=8.94 MPa, E=1000*fk, dusuk cekme!
                    return new StructuralMaterialProps(school, 1800f, 8.94e9f * c, 3.57e9f * c, 8.94e6f * c, 0.25e6f * c, 0.45e6f * c, 1.0f);
                case StructuralSchoolKind.AshlarStone:
                    // Yontma tas kagir: agir, yuksek basinc, cok dusuk cekme
                    return new StructuralMaterialProps(school, 2400f, 20.0e9f * c, 8.0e9f * c, 25.0e6f * c, 0.40e6f * c, 0.80e6f * c, 1.0f);
                case StructuralSchoolKind.ReinforcedConcrete:
                    // EN 1992-1-1 C25/30 + donati esdegeri cekme/egilme kapasitesi
                    return new StructuralMaterialProps(school, 2500f, 31.48e9f * c, 13.1e9f * c, 25.0e6f * c, 2.56e6f * c, 1.80e6f * c, 0.85f);
                case StructuralSchoolKind.SteelFrame:
                    // EN 1993-1-1 S275: rho=7850, E=210 GPa, G=81 GPa, fy=275 MPa
                    return new StructuralMaterialProps(school, 7850f, 210.0e9f, 81.0e9f, 275.0e6f, 275.0e6f, 158.0e6f, 0.80f);
                default:
                    return new StructuralMaterialProps(StructuralSchoolKind.TimberC24, 420f, 11.0e9f, 0.69e9f, 21.0e6f, 14.5e6f, 4.0e6f, 1.0f);
            }
        }

        /// <summary>Euler kritik burkulma yuku: Pcr = pi^2 * E * I / (K * L)^2.</summary>
        public static float ComputeEulerCriticalLoadN(float youngsModulusPa, float minInertiaM4, float lengthM, float effectiveK)
        {
            float kl = MathF.Max(0.10f, effectiveK * MathF.Max(0.10f, lengthM));
            return (MathF.PI * MathF.PI * youngsModulusPa * MathF.Max(1e-9f, minInertiaM4)) / (kl * kl);
        }
    }
}
