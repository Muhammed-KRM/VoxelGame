#nullable enable
using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using Stratocraft.Core.Logging;

namespace Stratocraft.Physics.RigidTimber
{
    /// <summary>
    /// Faz U3 (DOK1 IP-2 §2.2 &amp; DOK4 §4): 4 tarihsel kereste bicme kademesi.
    /// </summary>
    public enum TimberMillingTier : byte
    {
        Rive = 0,
        Hew = 1,
        FrameSaw = 2,
        Sawmill = 3
    }

    /// <summary>
    /// Faz U3 (DOK1 §2.3 #3): Bicki sehpasi / hizar uzerinde 6 hazir mimari kesit sablonu ([1]..[6]).
    /// </summary>
    public enum TimberSectionPreset : byte
    {
        Board3x10Cm = 0,
        Board3x15Cm = 1,
        Plank5x20Cm = 2,
        Post10x10Cm = 3,
        Beam15x15Cm = 4,
        Column20x20Cm = 5
    }

    /// <summary>
    /// Faz U3 (DOK4 §4): Tekil yapisal tahta/kalas/kiris fiziksel tanimi (envantersiz, 0-GC blittable).
    /// </summary>
    public struct TimberBoardSpec
    {
        public TimberWoodSpecies Species;
        public float WidthM;      // 0.02 .. 0.60 m
        public float ThicknessM;  // 0.015 .. 0.60 m
        public float LengthM;     // 0.50 .. sourceLogLenM
        public float Moisture01;  // 0.00 (tam kuru) .. 1.00 (yas)
        public byte MillingTier;  // 0=Rive, 1=Hew, 2=FrameSaw, 3=Sawmill

        public TimberBoardSpec(
            TimberWoodSpecies species,
            float widthM,
            float thicknessM,
            float lengthM,
            float moisture01 = 0.28f,
            byte millingTier = (byte)TimberMillingTier.FrameSaw)
        {
            Species = species;
            WidthM = widthM;
            ThicknessM = thicknessM;
            LengthM = lengthM;
            Moisture01 = Math.Clamp(moisture01, 0f, 1f);
            MillingTier = millingTier;
        }

        /// <summary>
        /// Riving (Tier 0) lif boyunca yarildigi icin curumeye +%15 dogal direnc kazanir (DOK1 §2.2).
        /// </summary>
        public readonly float DecayResistanceBonusMultiplier =>
            MillingTier == (byte)TimberMillingTier.Rive ? 1.15f : 1.00f;
    }

    /// <summary>
    /// Faz U3 (DOK3 §2.1): Dikdortgen kesit egilme ve Euler-Tetmajer sutun burkulma muhendislik ozellikleri (0-GC).
    /// </summary>
    public readonly struct TimberSectionProperties
    {
        public readonly float WidthB;
        public readonly float HeightH;
        public readonly float AreaM2;
        public readonly float BendingInertiaI;       // I = b * h^3 / 12 (m^4)
        public readonly float SectionModulusW;       // W = b * h^2 / 6  (m^3)
        public readonly float WeakAxisInertiaMin;    // I_min = max(b,h) * min(b,h)^3 / 12 (m^4)
        public readonly float MinRadiusOfGyrationR;  // r_min = sqrt(I_min / A) (m)
        public readonly float SlendernessLambda;     // lambda = L_eff / r_min
        public readonly float EffectiveElasticModulusPa;
        public readonly float YieldBendingMomentNm;  // M_y = f_b_eff * W
        public readonly float EulerElasticCriticalLoadN;
        public readonly float EulerTetmajerCriticalLoadN;

        public TimberSectionProperties(
            float widthB,
            float heightH,
            float areaM2,
            float bendingInertiaI,
            float sectionModulusW,
            float weakAxisInertiaMin,
            float minRadiusOfGyrationR,
            float slendernessLambda,
            float effectiveElasticModulusPa,
            float yieldBendingMomentNm,
            float eulerElasticCriticalLoadN,
            float eulerTetmajerCriticalLoadN)
        {
            WidthB = widthB;
            HeightH = heightH;
            AreaM2 = areaM2;
            BendingInertiaI = bendingInertiaI;
            SectionModulusW = sectionModulusW;
            WeakAxisInertiaMin = weakAxisInertiaMin;
            MinRadiusOfGyrationR = minRadiusOfGyrationR;
            SlendernessLambda = slendernessLambda;
            EffectiveElasticModulusPa = effectiveElasticModulusPa;
            YieldBendingMomentNm = yieldBendingMomentNm;
            EulerElasticCriticalLoadN = eulerElasticCriticalLoadN;
            EulerTetmajerCriticalLoadN = eulerTetmajerCriticalLoadN;
        }
    }

    /// <summary>
    /// 2B dairesel kesim ve boyuna bolme tam planlama sonucu (0-GC).
    /// </summary>
    public readonly struct TimberMillingPlanResult
    {
        public readonly int BoardsPerCrossSection;
        public readonly int LengthSegmentCount;
        public readonly int TotalBoards;
        public readonly int OffcutFirewoodCount;
        public readonly int ReusableFlitchCount;
        public readonly int SawdustUnits;
        public readonly float InnerBarkFreeDiameterM;
        public readonly float RemainderLogLengthM;
        public readonly int ShortRemainderBoardCount;
        public readonly bool UsedHalfShiftedRowLayout;

        public bool IsGeometricallyValid => TotalBoards > 0;

        public TimberMillingPlanResult(
            int boardsPerCrossSection,
            int lengthSegmentCount,
            int totalBoards,
            int offcutFirewoodCount,
            int reusableFlitchCount,
            int sawdustUnits,
            float innerBarkFreeDiameterM,
            float remainderLogLengthM,
            int shortRemainderBoardCount,
            bool usedHalfShiftedRowLayout)
        {
            BoardsPerCrossSection = boardsPerCrossSection;
            LengthSegmentCount = lengthSegmentCount;
            TotalBoards = totalBoards;
            OffcutFirewoodCount = offcutFirewoodCount;
            ReusableFlitchCount = reusableFlitchCount;
            SawdustUnits = sawdustUnits;
            InnerBarkFreeDiameterM = innerBarkFreeDiameterM;
            RemainderLogLengthM = remainderLogLengthM;
            ShortRemainderBoardCount = shortRemainderBoardCount;
            UsedHalfShiftedRowLayout = usedHalfShiftedRowLayout;
        }
    }

    /// <summary>
    /// Faz U3 (DOK1 IP-2, DOK3 §2 &amp; DOK4 §4): Kerf'li 2B daire-icine-dikdortgen kereste paketleme,
    /// 6 hazir kesit sablonu + serbest WxTxL, yan kapak (Flitch &gt;=10x10 cm) kurtarma,
    /// &gt;=0.50 m kisa tahta vs &lt;0.50 m yakacak fire ayrimi ve dikdortgen kesit mukavemet motoru (Saf C#, 0-GC).
    /// </summary>
    public static class TimberCrossSectionPlanner
    {
        public const string LogTag = "[U3-MILL]";

        public const float BarkFreeDiameterRatio = 0.90f;
        public const float KerfRiveM = 0.012f;      // 12 mm
        public const float KerfHewM = 0.000f;       // Merkezden 1 masif kare kiris
        public const float KerfFrameSawM = 0.005f;  // 5 mm
        public const float KerfSawmillM = 0.003f;   // 3 mm

        public const float MinBoardWidthM = 0.020f;      // 2.0 cm
        public const float MaxBoardWidthM = 0.600f;      // 60.0 cm
        public const float MinBoardThicknessM = 0.015f;  // 1.5 cm
        public const float MaxBoardThicknessM = 0.600f;  // 60.0 cm
        public const float MinBoardLengthM = 0.500f;     // 0.50 m (< 0.50 m = SplitFirewood)
        public const float MinReusableFlitchDimM = 0.100f; // >= 10 x 10 cm Flitch
        public const float MaxManualSawhorseLogLengthM = 6.50f; // DOK1 U2-1: 6.0m + 0.5m tasma
        public const float SplitFirewoodUnitMassKg = 1.20f;

        private const double GeomEps = 1e-7;

        private static readonly (float WidthM, float ThicknessM)[] s_PresetWidthAndThickness =
        {
            (0.10f, 0.03f), // [1] 3x10 cm (ince duvar/cati tahtasi, cit citasi)
            (0.15f, 0.03f), // [2] 3x15 cm (genis cephe/cati kaplama tahtasi)
            (0.20f, 0.05f), // [3] 5x20 cm (doseme kalasi, basamak)
            (0.10f, 0.10f), // [4] 10x10 cm (orta dikme / mertek)
            (0.15f, 0.15f), // [5] 15x15 cm (kat kirisi)
            (0.20f, 0.20f)  // [6] 20x20 cm (agir ana sutun)
        };

        public static int PresetCount => s_PresetWidthAndThickness.Length;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float GetKerfMeters(TimberMillingTier tier)
        {
            return tier switch
            {
                TimberMillingTier.Rive => KerfRiveM,
                TimberMillingTier.Hew => KerfHewM,
                TimberMillingTier.FrameSaw => KerfFrameSawM,
                TimberMillingTier.Sawmill => KerfSawmillM,
                _ => KerfFrameSawM
            };
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float GetKerfMeters(byte millingTier)
        {
            return GetKerfMeters((TimberMillingTier)millingTier);
        }

        /// <summary>
        /// 6 hazir mimari sablondan ([1]..[6]) <see cref="TimberBoardSpec"/> olusturur.
        /// </summary>
        public static TimberBoardSpec CreatePresetSpec(
            TimberSectionPreset preset,
            TimberWoodSpecies species,
            float cutLengthM,
            float moisture01 = 0.28f,
            TimberMillingTier tier = TimberMillingTier.FrameSaw)
        {
            int idx = (int)preset;
            if ((uint)idx >= (uint)s_PresetWidthAndThickness.Length)
                idx = 0;

            (float w, float t) = s_PresetWidthAndThickness[idx];
            return new TimberBoardSpec(species, w, t, cutLengthM, moisture01, (byte)tier);
        }

        /// <summary>
        /// Serbest W x T x L secimini [2..60 cm], [1.5..60 cm] ve [0.50..logLen] sinirlarina gore dogrular.
        /// </summary>
        public static bool TryCreateFreeSpec(
            TimberWoodSpecies species,
            float widthM,
            float thicknessM,
            float cutLengthM,
            float sourceLogLengthM,
            float moisture01,
            TimberMillingTier tier,
            out TimberBoardSpec spec,
            out string rejectReason)
        {
            spec = default;
            if (widthM < MinBoardWidthM - 1e-5f || widthM > MaxBoardWidthM + 1e-5f)
            {
                rejectReason = "Tahta genisligi 2.0 cm ile 60.0 cm arasinda olmalidir.";
                return false;
            }

            if (thicknessM < MinBoardThicknessM - 1e-5f || thicknessM > MaxBoardThicknessM + 1e-5f)
            {
                rejectReason = "Tahta kalinligi 1.5 cm ile 60.0 cm arasinda olmalidir.";
                return false;
            }

            if (cutLengthM < MinBoardLengthM - 1e-5f)
            {
                rejectReason = "Kesim boyu en az 0.50 m olmalidir (< 0.50 m parcalar yakacak odun olur).";
                return false;
            }

            if (cutLengthM > sourceLogLengthM + 1e-5f)
            {
                rejectReason = "Kesim boyu kaynak kutuk boyunu asamaz (L_kesim <= L_kutuk)!";
                return false;
            }

            spec = new TimberBoardSpec(species, widthM, thicknessM, cutLengthM, moisture01, (byte)tier);
            rejectReason = string.Empty;
            return true;
        }

        private const int CanonicalSplitFirewoodId = 11;
        private const int CanonicalLogDebarkedId = 63;
        private const int CanonicalTimberBeamId = 65;
        private const int CanonicalGroovedTimberPostId = 101;

        /// <summary>
        /// DOK1 §2.1 &amp; DOK2 KN-07: Yakacak odun (SplitFirewood=11) veya daldan
        /// kalas uretimini kesin olarak reddeder; yalnizca gercek yapisal kutuk/kiris girdisine izin verir.
        /// </summary>
        public static bool ValidateMillingSourceItem(int itemKindId, out string rejectReason, bool emitLog = true)
        {
            bool isStructuralLog =
                itemKindId == CanonicalLogDebarkedId ||
                itemKindId == CanonicalTimberBeamId ||
                itemKindId == CanonicalGroovedTimberPostId;

            if (isStructuralLog)
            {
                rejectReason = string.Empty;
                return true;
            }

            rejectReason = itemKindId == CanonicalSplitFirewoodId
                ? "Yakacak odundan (SplitFirewood) yapisal tahta veya kalas bicilemez! Gercek kutuk yatirin."
                : "Bicki sehpasina yalnizca gercek tomruk/kutuk yatirilabilir.";

            if (emitLog)
            {
                RevisionDiagnosticLogger.LogEvent(
                    LogTag,
                    nameof(ValidateMillingSourceItem),
                    $"DECISION=REJECT reason=ForbiddenSourceItem itemKindId={itemKindId}");
            }
            return false;
        }

        /// <summary>
        /// DOK1 §2.5 U2-1: Manuel bicki sehpasinda &gt; 6.50 m kutuk denge disi kalir; uzatma kizakli hizarda serbesttir.
        /// </summary>
        public static bool ValidateLogLengthForBench(
            float logLengthM,
            bool hasSawmillExtensionCarriage,
            out string rejectReason)
        {
            if (logLengthM < MinBoardLengthM - 1e-5f)
            {
                rejectReason = "Kutuk boyu 0.50 m altinda; yalnizca yakacak odun olarak ayrilabilir.";
                return false;
            }

            if (!hasSawmillExtensionCarriage && logLengthM > MaxManualSawhorseLogLengthM + 1e-4f)
            {
                rejectReason = "Kutuk cok uzun (> 6.5 m)! Once baltayla bolun veya Mekanik Hizar uzatma kizagi kullanin.";
                return false;
            }

            rejectReason = string.Empty;
            return true;
        }

        /// <summary>
        /// DOK1 §1.2 &amp; §2.5 U2-10: Konik kutukte en dar uc capini (<c>D_min</c>) dondurur.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float ResolveEffectiveMinDiameter(float dipDiameterM, float topDiameterM)
        {
            if (topDiameterM <= 0f)
                return MathF.Max(0f, dipDiameterM);
            if (dipDiameterM <= 0f)
                return MathF.Max(0f, topDiameterM);
            return MathF.Min(dipDiameterM, topDiameterM);
        }

        /// <summary>
        /// DOK4 §4 Kanonik 2B Daire-Icine-Dikdortgen Kerf Paketleme Cozucusu (0-GC).
        /// Merkez-simetrik ve yarim-satir kaydirmali iki dizilimi dener ve maksimum tahta sayisini secer.
        /// </summary>
        public static int PackBoardsInLogCircle(
            float minDiameterM,
            float logLengthM,
            float boardW,
            float boardT,
            float cutLenM,
            float kerfM,
            Span<Vector2> outBoardCenters,
            out int offcutFirewoodCount,
            out int reusableFlitchCount)
        {
            TimberMillingPlanResult plan = PlanPackInternal(
                minDiameterM,
                logLengthM,
                boardW,
                boardT,
                cutLenM,
                kerfM,
                singleCenteredHewBeamOnly: false,
                TimberWoodSpecies.Pine,
                moisture01: 0.28f,
                outBoardCenters);

            offcutFirewoodCount = plan.OffcutFirewoodCount;
            reusableFlitchCount = plan.ReusableFlitchCount;
            return plan.TotalBoards;
        }

        /// <summary>
        /// <see cref="TimberBoardSpec"/> (Rive / Hew / FrameSaw / Sawmill dahil) icin tam paketleme ve yan urun planini hesaplar.
        /// </summary>
        public static TimberMillingPlanResult PlanMilling(
            in TimberBoardSpec spec,
            float minDiameterM,
            float logLengthM,
            Span<Vector2> outBoardCenters,
            bool emitLog = false)
        {
            bool isHew = spec.MillingTier == (byte)TimberMillingTier.Hew;
            float kerfM = GetKerfMeters(spec.MillingTier);
            TimberMillingPlanResult res = PlanPackInternal(
                minDiameterM,
                logLengthM,
                spec.WidthM,
                spec.ThicknessM,
                spec.LengthM,
                kerfM,
                isHew,
                spec.Species,
                spec.Moisture01,
                outBoardCenters);

            if (emitLog)
            {
                RevisionDiagnosticLogger.LogEvent(
                    LogTag,
                    nameof(PlanMilling),
                    $"tier={(TimberMillingTier)spec.MillingTier} dMin={minDiameterM:F3} len={logLengthM:F2} sec={spec.WidthM:F3}x{spec.ThicknessM:F3}x{spec.LengthM:F2} kerf={kerfM:F3} count={res.TotalBoards} flitch={res.ReusableFlitchCount} firewood={res.OffcutFirewoodCount}");
            }

            return res;
        }

        /// <summary>
        /// DOK1 §2.5 U2-5 &amp; DOK2 KN-09: Uzun bir tahtayi daha kisa bir acikliga caktiginda kalan parca
        /// &gt;= 0.50 m ise ayni tur ve kesitte gercek fiziksel kisa tahta olarak doner; &lt; 0.50 m ise yakacak odun olur (cebe ASLA girmez!).
        /// </summary>
        public static bool EvaluateBoardTrimRemainder(
            in TimberBoardSpec sourceBoard,
            float usedSpanLengthM,
            out TimberBoardSpec physicalRemainderBoard,
            out int offcutFirewoodCount)
        {
            physicalRemainderBoard = default;
            offcutFirewoodCount = 0;

            if (usedSpanLengthM <= 0f || sourceBoard.LengthM <= 0f)
                return false;

            float remainderM = sourceBoard.LengthM - usedSpanLengthM;
            if (remainderM <= 1e-4f)
                return false;

            if (remainderM >= MinBoardLengthM - 1e-5f)
            {
                physicalRemainderBoard = new TimberBoardSpec(
                    sourceBoard.Species,
                    sourceBoard.WidthM,
                    sourceBoard.ThicknessM,
                    remainderM,
                    sourceBoard.Moisture01,
                    sourceBoard.MillingTier);
                return true;
            }

            float wasteMassKg = ComputeBoardMassKg(
                sourceBoard.Species,
                sourceBoard.WidthM,
                sourceBoard.ThicknessM,
                remainderM,
                sourceBoard.Moisture01);
            offcutFirewoodCount = Math.Max(1, (int)MathF.Round(wasteMassKg / SplitFirewoodUnitMassKg));
            return false;
        }

        /// <summary>
        /// Nem oranina gore enterpolasyonlu gercek yogunluk uzerinden tek bir tahtanin kutlesini (kg) 0-GC hesaplar.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float ComputeBoardMassKg(
            TimberWoodSpecies species,
            float widthM,
            float thicknessM,
            float lengthM,
            float moisture01 = 0.20f)
        {
            if (widthM <= 0f || thicknessM <= 0f || lengthM <= 0f)
                return 0f;

            WoodSpeciesSpec sp = WoodSpeciesPhysicsLut.Get(species);
            float m = Math.Clamp(moisture01, 0f, 1f);
            float density = sp.DryDensityKgPerM3 + (sp.GreenDensityKgPerM3 - sp.DryDensityKgPerM3) * m;
            return widthM * thicknessM * lengthM * density;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float ComputeBoardMassKg(in TimberBoardSpec spec)
        {
            return ComputeBoardMassKg(spec.Species, spec.WidthM, spec.ThicknessM, spec.LengthM, spec.Moisture01);
        }

        /// <summary>
        /// DOK3 §1: USDA lif doyma nem carpani: <c>lerp(0.82, 1.0, 1 - Moisture01)</c>.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float ComputeMoistureStrengthMultiplier(float moisture01)
        {
            float dryRatio = 1.0f - Math.Clamp(moisture01, 0f, 1f);
            return 0.82f + 0.18f * dryRatio;
        }

        /// <summary>
        /// DOK3 §2.1 &amp; DOK4 §4: Dikdortgen kesit egilme atalet momenti (<c>I = b*h^3/12</c>),
        /// kesit modulu (<c>W = b*h^2/6</c>) ve Euler-Tetmajer narinlik/burkulma yukunu hesaplar.
        /// Not: <paramref name="widthB"/> yatay genislik, <paramref name="heightH"/> yuk dogrultusundaki dikey kesit yuksekligidir!
        /// </summary>
        public static TimberSectionProperties ComputeSectionProperties(
            TimberWoodSpecies species,
            float widthB,
            float heightH,
            float effectiveColumnLengthM,
            float moisture01 = 0.12f)
        {
            float b = MathF.Max(0.005f, widthB);
            float h = MathF.Max(0.005f, heightH);
            float lEff = MathF.Max(0.05f, effectiveColumnLengthM);

            float area = b * h;
            float inertiaBending = (b * h * h * h) / 12.0f;
            float sectionModulus = (b * h * h) / 6.0f;

            float minDim = MathF.Min(b, h);
            float maxDim = MathF.Max(b, h);
            float inertiaWeak = (maxDim * minDim * minDim * minDim) / 12.0f;
            float rMin = MathF.Sqrt(inertiaWeak / area);
            float lambda = lEff / MathF.Max(1e-6f, rMin);

            WoodSpeciesSpec wood = WoodSpeciesPhysicsLut.Get(species);
            float moistureFactor = ComputeMoistureStrengthMultiplier(moisture01);
            float eEff = wood.ElasticModulusPa * moistureFactor;
            float fbEff = wood.BendingStrengthPa * moistureFactor;
            float fcEff = wood.CompressionStrengthPa * moistureFactor;

            float yieldMomentNm = fbEff * sectionModulus;

            float piSq = MathF.PI * MathF.PI;
            float eulerCriticalLoadN = (piSq * eEff * inertiaWeak) / (lEff * lEff);

            // Euler-Tetmajer gecis narinligi: sigma_p = 0.5 * f_c_eff => lambda_p = pi * sqrt(E_eff / (0.5 * f_c_eff))
            float lambdaTransition = MathF.PI * MathF.Sqrt(eEff / MathF.Max(1.0f, 0.5f * fcEff));
            float eulerTetmajerCriticalStressPa;
            if (lambda >= lambdaTransition)
            {
                eulerTetmajerCriticalStressPa = (piSq * eEff) / (lambda * lambda);
            }
            else
            {
                eulerTetmajerCriticalStressPa = fcEff * (1.0f - 0.5f * (lambda / MathF.Max(1e-4f, lambdaTransition)));
            }

            float eulerTetmajerLoadN = eulerTetmajerCriticalStressPa * area;

            return new TimberSectionProperties(
                widthB: b,
                heightH: h,
                areaM2: area,
                bendingInertiaI: inertiaBending,
                sectionModulusW: sectionModulus,
                weakAxisInertiaMin: inertiaWeak,
                minRadiusOfGyrationR: rMin,
                slendernessLambda: lambda,
                effectiveElasticModulusPa: eEff,
                yieldBendingMomentNm: yieldMomentNm,
                eulerElasticCriticalLoadN: eulerCriticalLoadN,
                eulerTetmajerCriticalLoadN: eulerTetmajerLoadN);
        }

        private static TimberMillingPlanResult PlanPackInternal(
            float minDiameterM,
            float logLengthM,
            float boardW,
            float boardT,
            float cutLenM,
            float kerfM,
            bool singleCenteredHewBeamOnly,
            TimberWoodSpecies species,
            float moisture01,
            Span<Vector2> outBoardCenters)
        {
            if (minDiameterM <= 0f ||
                logLengthM < MinBoardLengthM - 1e-5f ||
                cutLenM < MinBoardLengthM - 1e-5f ||
                cutLenM > logLengthM + 1e-5f ||
                boardW < MinBoardWidthM - 1e-5f ||
                boardW > MaxBoardWidthM + 1e-5f ||
                boardT < MinBoardThicknessM - 1e-5f ||
                boardT > MaxBoardThicknessM + 1e-5f ||
                kerfM < -1e-6f)
            {
                return default;
            }

            double w = boardW;
            double t = boardT;
            double kerf = Math.Max(0.0, kerfM);
            double dInner = BarkFreeDiameterRatio * (double)minDiameterM;
            double radius = dInner * 0.5;

            // Tek kare/tahta diyagonal uygunluk sarti: sqrt(w^2 + t^2) <= 0.90 * dMin
            double diagonal = Math.Sqrt(w * w + t * t);
            if (diagonal > dInner + GeomEps)
            {
                return new TimberMillingPlanResult(
                    boardsPerCrossSection: 0,
                    lengthSegmentCount: 0,
                    TotalBoardsZero(),
                    offcutFirewoodCount: 0,
                    reusableFlitchCount: 0,
                    sawdustUnits: 0,
                    innerBarkFreeDiameterM: (float)dInner,
                    remainderLogLengthM: 0f,
                    shortRemainderBoardCount: 0,
                    usedHalfShiftedRowLayout: false);
            }

            int lengthSegments = (int)Math.Floor(((double)logLengthM + 1e-6) / cutLenM);
            if (lengthSegments <= 0)
                return default;

            float remLogLenM = MathF.Max(0f, logLengthM - lengthSegments * cutLenM);

            int boardsPerSection;
            bool useHalfShifted = false;
            double maxPackedYOuter;
            double maxPackedXOuter;

            if (singleCenteredHewBeamOnly)
            {
                boardsPerSection = 1;
                maxPackedYOuter = 0.5 * t;
                maxPackedXOuter = 0.5 * w;
                if (!outBoardCenters.IsEmpty)
                {
                    outBoardCenters[0] = Vector2.Zero;
                }
            }
            else
            {
                int countSymmetric = CountRowLayout(radius, w, t, kerf, halfShifted: false, out double maxYSym, out double maxXSym);
                int countHalfShifted = CountRowLayout(radius, w, t, kerf, halfShifted: true, out double maxYShift, out double maxXShift);

                if (countHalfShifted > countSymmetric)
                {
                    boardsPerSection = countHalfShifted;
                    useHalfShifted = true;
                    maxPackedYOuter = maxYShift;
                    maxPackedXOuter = maxXShift;
                }
                else
                {
                    boardsPerSection = countSymmetric;
                    useHalfShifted = false;
                    maxPackedYOuter = maxYSym;
                    maxPackedXOuter = maxXSym;
                }

                if (boardsPerSection <= 0)
                    return default;

                if (!outBoardCenters.IsEmpty)
                {
                    EmitRowLayoutCenters(radius, w, t, kerf, useHalfShifted, outBoardCenters);
                }
            }

            int totalBoards = boardsPerSection * lengthSegments;

            // Yan kapak (Flitch >= 10x10 cm) kurtarma analizi (DOK1 U2-3 & DOK3 §2.2)
            int flitchesPerSegment = 0;
            double topCapBaseY = maxPackedYOuter + kerf;
            if (radius - topCapBaseY >= MinReusableFlitchDimM - GeomEps)
            {
                double topCheckY = topCapBaseY + MinReusableFlitchDimM;
                if (topCheckY < radius - GeomEps)
                {
                    double topChordW = 2.0 * Math.Sqrt(Math.Max(0.0, radius * radius - topCheckY * topCheckY));
                    if (topChordW >= MinReusableFlitchDimM - GeomEps)
                    {
                        flitchesPerSegment += 2; // Ust ve alt simetrik iki kapak
                    }
                }
            }

            // Tek kiris / dar merkez kesiminde sol ve sag yan kapaklar (or. O64 Mese'den 15x15 yontma)
            double sideCapBaseX = maxPackedXOuter + kerf;
            if (2.0 * maxPackedYOuter >= MinReusableFlitchDimM - GeomEps &&
                radius - sideCapBaseX >= MinReusableFlitchDimM - GeomEps)
            {
                double sideCheckX = sideCapBaseX + MinReusableFlitchDimM;
                if (sideCheckX < radius - GeomEps)
                {
                    double sideChordH = 2.0 * Math.Sqrt(Math.Max(0.0, radius * radius - sideCheckX * sideCheckX));
                    if (sideChordH >= MinReusableFlitchDimM - GeomEps)
                    {
                        flitchesPerSegment += 2;
                    }
                }
            }

            int reusableFlitchCount = flitchesPerSegment * lengthSegments;

            // Boydan artan kisim >= 0.50 m ise fiziksel kisa tahta olabilir; < 0.50 m yakacak oduna eklenir
            int shortRemainderBoards = remLogLenM >= MinBoardLengthM - 1e-5f ? boardsPerSection : 0;
            float firewoodRemLengthM = shortRemainderBoards > 0 ? 0f : remLogLenM;

            // Yan odun ve talas kutle korunumu
            double fullCircleArea = Math.PI * (0.5 * minDiameterM) * (0.5 * minDiameterM);
            double packedBoardsArea = boardsPerSection * w * t;
            double flitchArea = flitchesPerSegment * (MinReusableFlitchDimM * MinReusableFlitchDimM);
            double kerfRibbonArea = kerf > 1e-6 ? Math.Min(fullCircleArea - packedBoardsArea, boardsPerSection * (w + t) * kerf) : 0.0;
            double slabWasteArea = Math.Max(0.0, fullCircleArea - packedBoardsArea - flitchArea - kerfRibbonArea);

            double wasteVolumeM3 = slabWasteArea * (lengthSegments * (double)cutLenM)
                                   + fullCircleArea * firewoodRemLengthM;
            _ = species;
            _ = moisture01;
            int offcutFirewoodCount = Math.Clamp((int)Math.Round(wasteVolumeM3 * 18.0), 1, 12);

            int sawdustUnits = kerf > 1e-6
                ? Math.Clamp((int)Math.Ceiling(kerfRibbonArea * lengthSegments * cutLenM * 30.0), 1, 8)
                : 0;

            return new TimberMillingPlanResult(
                boardsPerCrossSection: boardsPerSection,
                lengthSegmentCount: lengthSegments,
                totalBoards: totalBoards,
                offcutFirewoodCount: offcutFirewoodCount,
                reusableFlitchCount: reusableFlitchCount,
                sawdustUnits: sawdustUnits,
                innerBarkFreeDiameterM: (float)dInner,
                remainderLogLengthM: remLogLenM,
                shortRemainderBoardCount: shortRemainderBoards,
                usedHalfShiftedRowLayout: useHalfShifted);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static int TotalBoardsZero() => 0;

        private static int CountRowLayout(
            double radius,
            double w,
            double t,
            double kerf,
            bool halfShifted,
            out double maxYOuter,
            out double maxXOuter)
        {
            double stepY = t + kerf;
            int total = 0;
            maxYOuter = 0.0;
            maxXOuter = 0.0;

            for (int k = 0; k < 128; k++)
            {
                double yc = halfShifted ? (k + 0.5) * stepY : k * stepY;
                double yOuter = yc + 0.5 * t;
                if (yOuter >= radius - GeomEps)
                    break;

                double availWidth = 2.0 * Math.Sqrt(Math.Max(0.0, radius * radius - yOuter * yOuter));
                int nr = (int)Math.Floor((availWidth + kerf + GeomEps) / (w + kerf));
                if (nr <= 0)
                    break;

                double rowXOuter = 0.5 * (nr * w + (nr - 1) * kerf);
                if (yOuter > maxYOuter) maxYOuter = yOuter;
                if (rowXOuter > maxXOuter) maxXOuter = rowXOuter;

                if (!halfShifted && k == 0)
                    total += nr;
                else
                    total += 2 * nr;
            }

            return total;
        }

        private static int EmitRowLayoutCenters(
            double radius,
            double w,
            double t,
            double kerf,
            bool halfShifted,
            Span<Vector2> outCenters)
        {
            double stepY = t + kerf;
            double stepX = w + kerf;
            int written = 0;

            for (int k = 0; k < 128 && written < outCenters.Length; k++)
            {
                double yc = halfShifted ? (k + 0.5) * stepY : k * stepY;
                double yOuter = yc + 0.5 * t;
                if (yOuter >= radius - GeomEps)
                    break;

                double availWidth = 2.0 * Math.Sqrt(Math.Max(0.0, radius * radius - yOuter * yOuter));
                int nr = (int)Math.Floor((availWidth + kerf + GeomEps) / stepX);
                if (nr <= 0)
                    break;

                double x0 = -0.5 * (nr - 1) * stepX;

                if (!halfShifted && k == 0)
                {
                    for (int j = 0; j < nr && written < outCenters.Length; j++)
                    {
                        outCenters[written++] = new Vector2((float)(x0 + j * stepX), 0f);
                    }
                }
                else
                {
                    for (int j = 0; j < nr && written < outCenters.Length; j++)
                    {
                        outCenters[written++] = new Vector2((float)(x0 + j * stepX), (float)yc);
                    }
                    for (int j = 0; j < nr && written < outCenters.Length; j++)
                    {
                        outCenters[written++] = new Vector2((float)(x0 + j * stepX), (float)(-yc));
                    }
                }
            }

            return written;
        }
    }
}
