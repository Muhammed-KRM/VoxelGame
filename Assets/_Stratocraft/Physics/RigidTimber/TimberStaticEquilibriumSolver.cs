#nullable enable
using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using Stratocraft.Contracts.Construction;
using Stratocraft.Contracts.Telemetry;
using Stratocraft.Core.Constants;
using Stratocraft.Core.Structures;

namespace Stratocraft.Physics.RigidTimber
{
    /// <summary>
    /// Tas/Kagir aciklik, kemer kilit tasi ve islak harc kurali dogrulama nedeni.
    /// </summary>
    public enum MasonrySpanRuleOutcome : byte
    {
        Valid = 0,
        SpanExceedsFlatLimitRequiresLintelOrArch = 1,
        ArchVoussoirRequiresCenteringOrKeystone = 2,
        WetMortarStackOverload = 3,
        UncuredConcreteOrEarthRequiresFormwork = 4
    }

    /// <summary>
    /// Yigma kagir / kemer / harc tekil parca stabilite karari (DOK4 Bolum 5).
    /// </summary>
    public enum MasonryStabilityOutcome : byte
    {
        Valid = 0,
        CompressionCrush = 1,
        SpanExceedsFlatLimitRequiresLintelOrArch = 2,
        ArchVoussoirRequiresCenteringOrKeystone = 3,
        WetMortarStackOverload = 4,
        UncuredConcreteOrEarthRequiresFormwork = 5,
        ArchLateralThrust = 6
    }
    /// <summary>
    /// Alan 4 (COMPLETE_SPEC §1.5): ArchKeystone yerlestirme sonrasi ada birlestirme, karma harc &lt;0.45 uyarisi
    /// ve Heyman itki kontrolu ozet raporu (0 B GC blittable).
    /// </summary>
    public readonly struct ArchStabilityReport
    {
        public readonly int MergedIslandId;
        public readonly int MergedPieceCount;
        public readonly int ArchStoneCount;
        public readonly bool IsSelfSupporting;
        public readonly bool HasKeystoneLocked;
        public readonly bool HasUncuredMortarStone;
        public readonly bool RequiresWarning1500ms;
        public readonly float ComputedThrustN;
        public readonly float AvailableCapacityN;

        public ArchStabilityReport(
            int mergedIslandId,
            int mergedPieceCount,
            int archStoneCount,
            bool isSelfSupporting,
            bool hasKeystoneLocked,
            bool hasUncuredMortarStone,
            bool requiresWarning1500ms,
            float computedThrustN,
            float availableCapacityN)
        {
            MergedIslandId = mergedIslandId;
            MergedPieceCount = mergedPieceCount;
            ArchStoneCount = archStoneCount;
            IsSelfSupporting = isSelfSupporting;
            HasKeystoneLocked = hasKeystoneLocked;
            HasUncuredMortarStone = hasUncuredMortarStone;
            RequiresWarning1500ms = requiresWarning1500ms;
            ComputedThrustN = computedThrustN;
            AvailableCapacityN = availableCapacityN;
        }
    }

    /// <summary>
    /// KM-5 / DOK4 Bolum 2, 3 &amp; 4: Olay-Tabanli Statik Denge, Kiris Sehimi ve Cati Disa Itmesi Cozucusu (0 B GC).
    /// - Uyuyan yapi: 0.00 ms/kare.
    /// - Degisimde: Ground-Anchor BFS -> double yuk/moment/sehim + Cati Outward Thrust -> Broms/Winkler sutun testi -> Secici XPBD uyanisi.
    /// </summary>
    public sealed class TimberStaticEquilibriumSolver : IRigidTimberIslandSolver
    {
        public const float DefaultRoofSlopeRad = 0.785398f; // 45 derece
        public const float OverturnKickAngularSpeedRadPerSec = 0.85f;

        [ThreadStatic] private static int[]? _tlsQueue;
        [ThreadStatic] private static byte[]? _tlsVisited;
        [ThreadStatic] private static double[]? _tlsAccumLoadKg;
        [ThreadStatic] private static Vector3[]? _tlsAccumLateralN;
        [ThreadStatic] private static int[]? _tlsIslandPieces;
        [ThreadStatic] private static uint[]? _tlsHashKeys;
        [ThreadStatic] private static int[]? _tlsHashVals;
        [ThreadStatic] private static int[]? _tlsHashStamps;
        [ThreadStatic] private static int _tlsHashGen;
        [ThreadStatic] private static int[]? _tlsIslandBondIdx;
        [ThreadStatic] private static int[]? _tlsIslandBondIdxA;
        [ThreadStatic] private static int[]? _tlsIslandBondIdxB;
        [ThreadStatic] private static int[]? _tlsAdjHead;
        [ThreadStatic] private static int[]? _tlsAdjNext;
        [ThreadStatic] private static int[]? _tlsAdjTo;
        [ThreadStatic] private static int[]? _tlsAdjBondIdx;
        [ThreadStatic] private static int[]? _tlsDownSupportCount;
        [ThreadStatic] private static int[]? _tlsTopDownOrder;

        public static double ComputeBeamMidpointSagMeters(
            TimberWoodSpecies species,
            float spanLengthM,
            float diameterM,
            double distributedLoadNPerM,
            double centerPointLoadN)
        {
            WoodSpeciesSpec spec = WoodSpeciesPhysicsLut.Get(species);
            double E = spec.ElasticModulusPa;
            double I = WoodSpeciesPhysicsLut.ComputeSecondMomentOfArea(diameterM);
            double ei = Math.Max(1.0, E * I);
            double L = Math.Max(0.25, spanLengthM);
            double L3 = L * L * L;
            double L4 = L3 * L;
            return (5.0 * distributedLoadNPerM * L4) / (384.0 * ei) + (centerPointLoadN * L3) / (48.0 * ei);
        }

        public static double ComputeRoofOutwardThrustN(double roofWeightN, float roofPitchRad = DefaultRoofSlopeRad)
        {
            double tanTheta = Math.Max(0.25, Math.Tan(Math.Clamp(roofPitchRad, 0.25f, 1.30f)));
            return roofWeightN / (2.0 * tanTheta);
        }

        /// <summary>
        /// Kagir / tas / tugla aciklik (> 2.50m lento veya kemer zorunlulugu), kemer tasi (voussoir) kalip + kilit tasi
        /// ve islak harc (>= 3 sira veya taze beton/sikistirilmamis toprak kalip) kuralini tekil fizik cozucusunde dogrular (0 B GC).
        /// </summary>
        public const float MaxUnreinforcedFlatMasonrySpanMeters = 2.50f;
        public const float RunningBondShearBonusMultiplier = 1.30f;

        // Alan B (5N1K B.2..B.8) tekil yapilandirma sabitleri
        public const float MasonryCourseHeightM = 0.225f;
        public const float MasonryHalfCourseY = 0.1125f;
        public const float MasonryMaxOverhangCapM = 0.24f;
        public const float MasonryInvertedPyramidCoMTolM = 0.05f;
        public const float MasonryWideWallSupportSpanM = 0.90f;
        public const float ConcreteCantileverLimitStandardM = 1.40f;
        public const float ConcreteCantileverLimitDesignedM = 1.80f;
        public const float ConcreteBeamSpanLimitStandardM = 4.20f;
        public const float ConcreteBeamSpanLimitThickM = 6.40f;
        public const float ConcreteCoverM = 0.04f;
        public const float ConcreteMinCureFactorFloor = 0.10f;
        public const float ConcreteEarlyStripCollapseCure = 0.45f;
        public const float ConcreteWarningCureThreshold = 0.75f;
        public const float ConcreteFlexWarnRatio = 0.85f;
        public const float ConcreteBalanceDiffRatioLimit = 0.65f;
        public const float SkyscraperStoryHeightM = 2.95f;
        public const int SkyscraperMaxWindStories = 24;
        public const float WarningCrackStrainDurationSec = 1.50f;

        // Diegetic uyari bayraklari (HUD/ekran yazisi YOK!)
        public const byte WarningFlagNone = 0;
        public const byte WarningFlagStrainCrack = 1 << 0;
        public const byte WarningFlagLevelingBedOnly = 1 << 1;
        public const byte WarningFlagWindSway = 1 << 2;
        public const byte WarningFlagImmediateCollapse = 1 << 3;

        /// <summary>
        /// B.5b / B.6 kanonik beton egilme dayanimi hesabi:
        /// M_Rd = 0.104 * f_ck * b * d^2 * max(0.10, cure01) * (isDesignedCantilever ? 1.35 : 1.0), d = h - 0.04 m.
        /// 12/22/30/48 MPa (Grobeton / RomanPozzolana / StructuralC25 / HydraulicResonanceC40) birebir eslesir.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static double ComputeConcreteFlexuralCapacityNm(
            ConcreteMixKind mix,
            float widthM,
            float heightM,
            float cure01,
            bool isDesignedCantilever = false)
        {
            ConcreteMixKind effMix = mix != ConcreteMixKind.None ? mix : ConcreteMixKind.StructuralC25;
            double fckPa = ConcreteMixConstants.GetProfile(effMix).BaseCompressiveMpa * 1_000_000.0;
            double dM = Math.Max(0.05, heightM - ConcreteCoverM);
            double mRdBase = 0.104 * fckPa * Math.Max(0.05, widthM) * dM * dM;
            double effCure = Math.Max(ConcreteMinCureFactorFloor, Math.Clamp(cure01, 0f, 1f));
            return mRdBase * effCure * (isDesignedCantilever ? 1.35 : 1.0);
        }

        /// <summary>
        /// Eurocode 6 (EN 1996-1-1) uyumlu kagir yatay kesme dayanimi hesabi (0 B GC).
        /// Sasirtmali orgu (running bond) temas ciftlerine 1.30x (+%30) kesme dayanimi carpani uygular.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float ComputeMasonryShearCapacityN(
            MortarType mortar,
            float cureRatio01,
            float bearingAreaM2,
            float normalCompressionN,
            bool isRunningBondStaggered)
        {
            float area = MathF.Max(0.02f, bearingAreaM2);
            float normalN = MathF.Max(0f, normalCompressionN);
            float mu = mortar == MortarType.None ? 0.65f : 0.72f;
            float baseCohesionPa = mortar switch
            {
                MortarType.None => 0f,
                MortarType.Clay => 4.5e5f,
                MortarType.CobMud => 4.0e5f,
                MortarType.Lime => 9.5e5f,
                MortarType.Horasan => 1.4e6f,
                MortarType.PortlandConcrete => 2.2e6f,
                MortarType.RammedEarthCompact => 5.5e5f,
                _ => 8.0e5f
            };
            float cohesionN = baseCohesionPa * area * MortarConstants.EvaluateMortarStrengthFactor(mortar, cureRatio01);
            float rawShearCapacityN = cohesionN + (mu * normalN);
            return isRunningBondStaggered ? rawShearCapacityN * RunningBondShearBonusMultiplier : rawShearCapacityN;
        }

        /// <summary>
        /// Ust uste iki kagir blok arasindaki temas ciftinin sasirtmali (running bond) yerlesime uyup uymadigini belirler (0 B GC).
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool IsRunningBondContactPair(in RigidStructurePiece lowerPiece, in RigidStructurePiece upperPiece)
        {
            bool lowerMasonry = lowerPiece.Kind is RigidTimberPieceKind.MasonryBlock
                or RigidTimberPieceKind.ArchVoussoir
                or RigidTimberPieceKind.ArchKeystone;
            bool upperMasonry = upperPiece.Kind is RigidTimberPieceKind.MasonryBlock
                or RigidTimberPieceKind.ArchVoussoir
                or RigidTimberPieceKind.ArchKeystone;
            if (!lowerMasonry || !upperMasonry) return false;
            if (MathF.Abs(upperPiece.Position.Y - lowerPiece.Position.Y) <= 0.08f) return false;

            float longHalf = MathF.Max(lowerPiece.HalfExtents.X, MathF.Max(lowerPiece.HalfExtents.Z, lowerPiece.LengthM * 0.5f));
            float dx = upperPiece.Position.X - lowerPiece.Position.X;
            float dz = upperPiece.Position.Z - lowerPiece.Position.Z;
            float horizOffset = MathF.Sqrt((dx * dx) + (dz * dz));
            return horizOffset >= MathF.Max(0.10f, longHalf * 0.35f) && horizOffset <= longHalf * 1.95f;
        }

        public static MasonrySpanRuleOutcome EvaluateMasonrySpanAndArchRule(
            StructuralElementRole role,
            byte materialId,
            MortarType mortar,
            float cureRatio01,
            bool isGrounded,
            float clearSpanMeters,
            bool hasLintelOrArchSupport,
            bool hasCenteringOrFormwork,
            bool hasKeystoneLocked,
            int stackedUncuredCourses = 1,
            bool isCompactedOrTamped = false)
        {
            if (role == StructuralElementRole.ArchVoussoir &&
                !isGrounded &&
                !hasCenteringOrFormwork &&
                !hasKeystoneLocked)
            {
                return MasonrySpanRuleOutcome.ArchVoussoirRequiresCenteringOrKeystone;
            }

            if (role == StructuralElementRole.RammedEarthWall &&
                !isCompactedOrTamped &&
                cureRatio01 < 1.0f &&
                !hasCenteringOrFormwork)
            {
                return MasonrySpanRuleOutcome.UncuredConcreteOrEarthRequiresFormwork;
            }

            if (!isGrounded &&
                mortar == MortarType.PortlandConcrete &&
                cureRatio01 < MortarConstants.ConcreteSlabShoringCureThreshold &&
                !isCompactedOrTamped &&
                !hasCenteringOrFormwork)
            {
                return MasonrySpanRuleOutcome.UncuredConcreteOrEarthRequiresFormwork;
            }

            if (clearSpanMeters > 0.1f &&
                !isGrounded &&
                !hasLintelOrArchSupport &&
                role is StructuralElementRole.RubbleMasonryCourse
                    or StructuralElementRole.AshlarMasonryWall
                    or StructuralElementRole.EnglishBondBrickWall
                    or StructuralElementRole.RammedEarthWall
                    or StructuralElementRole.CobCurvedWall
                    or StructuralElementRole.RawCrystalMassSegment)
            {
                StructureMaterialMechanicsProfile prof = StructureMaterialCatalog.GetProfile(materialId);
                float profLimit = prof.MaxUnreinforcedSpanMeters > 0.1f
                    ? prof.MaxUnreinforcedSpanMeters
                    : MaxUnreinforcedFlatMasonrySpanMeters;
                float maxFlatSpan = mortar == MortarType.None
                    ? MathF.Min(MaxUnreinforcedFlatMasonrySpanMeters, profLimit * 0.90f)
                    : MathF.Min(MaxUnreinforcedFlatMasonrySpanMeters, profLimit);

                if (clearSpanMeters > maxFlatSpan)
                {
                    return MasonrySpanRuleOutcome.SpanExceedsFlatLimitRequiresLintelOrArch;
                }
            }

            if (mortar != MortarType.None &&
                mortar != MortarType.RammedEarthCompact &&
                cureRatio01 < MortarConstants.WetCureThreshold &&
                !isCompactedOrTamped)
            {
                int maxSafeUncuredCourses = mortar switch
                {
                    MortarType.CobMud => 2,
                    MortarType.Clay => 6,
                    _ => 13 // Lime, Horasan, PortlandConcrete: tek vardiyada 8-12 sira guvenli, 13+ islak sira ezilme
                };
                if (stackedUncuredCourses >= maxSafeUncuredCourses)
                {
                    return MasonrySpanRuleOutcome.WetMortarStackOverload;
                }
            }

            return MasonrySpanRuleOutcome.Valid;
        }

        /// <summary>
        /// Heyman kemer yatay itki kontrolu: H = W_tot * L / (8 * f).
        /// Yan ayak (abutment) veya demir gergi cubugu kapasitesi yatay itkiyi karsiliyorsa true doner (0 B GC).
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool EvaluateHeymanArchThrustRule(
            float totalArchLoadN,
            float archSpanMeters,
            float archRiseMeters,
            float availableAbutmentOrTieCapacityN,
            out float computedThrustN)
        {
            float wTot = MathF.Max(0f, totalArchLoadN);
            float span = MathF.Max(0.25f, archSpanMeters);
            float riseDenom = MathF.Max(0.25f, 8.0f * MathF.Max(0.10f, archRiseMeters));
            computedThrustN = (1.00f * wTot * span) / riseDenom;
            return computedThrustN <= MathF.Max(0f, availableAbutmentOrTieCapacityN);
        }

        /// <summary>
        /// Alan 4 (COMPLETE_SPEC §1.5): Iki ayrik yapi adasini (or. kemer sol &amp; sag ayak adalari)
        /// kucuk olan kanonik IslandId altinda 0-GC olarak birlestirir.
        /// </summary>
        public static int MergeIslands(
            Span<RigidStructurePiece> pieces,
            int islandIdA,
            int islandIdB,
            out int mergedPieceCount)
        {
            mergedPieceCount = 0;
            if (islandIdA <= 0 && islandIdB <= 0)
            {
                return 0;
            }
            if (islandIdA <= 0)
            {
                return islandIdB;
            }
            if (islandIdB <= 0 || islandIdA == islandIdB)
            {
                return islandIdA;
            }

            int keepId = Math.Min(islandIdA, islandIdB);
            int dropId = Math.Max(islandIdA, islandIdB);
            for (int i = 0; i < pieces.Length; i++)
            {
                if (pieces[i].IslandId == dropId)
                {
                    pieces[i].IslandId = keepId;
                    mergedPieceCount++;
                }
            }
            return keepId;
        }

        /// <summary>
        /// Alan 4 (COMPLETE_SPEC §1.5): ArchKeystone yerlestirildiginde iki ayak adasini MergeIslands ile birlestirir,
        /// karma harc (Lime + Horasan vb.) icinde &lt;0.45 kurlu tek bir tas bile varsa uyari verir ve Heyman itkisini denetler (0 B GC).
        /// </summary>
        public static ArchStabilityReport EvaluateArchKeystoneMergeAndHeyman(
            Span<RigidStructurePiece> pieces,
            ReadOnlySpan<byte> pieceMortarTypes,
            ReadOnlySpan<float> pieceCureRatios01,
            int keystoneIndex,
            int leftAbutmentIslandId,
            int rightAbutmentIslandId,
            float archSpanMeters,
            float archRiseMeters,
            float availableAbutmentOrTieCapacityN,
            bool hasKeystoneLocked = true)
        {
            int mergedIslandId = MergeIslands(pieces, leftAbutmentIslandId, rightAbutmentIslandId, out int mergedCount);
            if ((uint)keystoneIndex < (uint)pieces.Length && mergedIslandId > 0)
            {
                if (pieces[keystoneIndex].IslandId != mergedIslandId)
                {
                    pieces[keystoneIndex].IslandId = mergedIslandId;
                    mergedCount++;
                }
            }

            int archStoneCount = 0;
            double totalArchWeightN = 0.0;
            bool hasUncuredMortar = false;
            for (int i = 0; i < pieces.Length; i++)
            {
                ref readonly RigidStructurePiece p = ref pieces[i];
                if (mergedIslandId > 0 && p.IslandId != mergedIslandId)
                    continue;
                if (p.Kind is not (RigidTimberPieceKind.ArchVoussoir or RigidTimberPieceKind.ArchKeystone))
                    continue;

                archStoneCount++;
                totalArchWeightN += Math.Max(0.0, p.MassKg) * WoodSpeciesPhysicsLut.GravityMps2;

                MortarType mortar = (uint)i < (uint)pieceMortarTypes.Length
                    ? (MortarType)pieceMortarTypes[i]
                    : MortarType.None;
                if (mortar != MortarType.None && mortar != MortarType.RammedEarthCompact)
                {
                    float cure = (uint)i < (uint)pieceCureRatios01.Length ? pieceCureRatios01[i] : 1.0f;
                    if (cure < 0.45f)
                    {
                        hasUncuredMortar = true;
                    }
                }
            }

            bool thrustOk = EvaluateHeymanArchThrustRule(
                (float)totalArchWeightN,
                archSpanMeters,
                archRiseMeters,
                availableAbutmentOrTieCapacityN,
                out float computedThrustN);

            bool selfSupporting = hasKeystoneLocked && thrustOk && !hasUncuredMortar;
            bool warn = !hasKeystoneLocked || !thrustOk || hasUncuredMortar;
            return new ArchStabilityReport(
                mergedIslandId,
                mergedCount,
                archStoneCount,
                selfSupporting,
                hasKeystoneLocked,
                hasUncuredMortar,
                warn,
                computedThrustN,
                MathF.Max(0f, availableAbutmentOrTieCapacityN));
        }

        /// <summary>
        /// Tekil yigma / kagir / kemer / harcli parca icin 3'lu fizik kuralini dogrular (0 B GC):
        /// (1) Basinc ezilmesi (CompressionCrush),
        /// (2) Yigma aciklik / islak harc (Cob &gt;= 2, Kil &gt;= 6, Kirec/Horasan/Portland &gt;= 13 sira) / kemer kalibi &amp; kilit tasi kurali,
        /// (3) Heyman kemer yatay itki kontrolu (H = W_tot * L / (8 * f)).
        /// </summary>
        public static MasonryStabilityOutcome EvaluateMasonryPieceStability(
            StructuralElementRole role,
            byte materialId,
            MortarType mortar,
            float cureRatio01,
            bool isGroundAnchored,
            float accumulatedLoadN,
            float bearingAreaM2,
            float clearSpanMeters,
            bool hasLintelOrArchSupport,
            bool hasCenteringOrFormwork,
            bool hasKeystoneLocked,
            int stackedUncuredCourses = 1,
            bool isCompactedOrTamped = false,
            float archTotalLoadN = 0f,
            float archSpanMeters = 0f,
            float archRiseMeters = 0.5f,
            float availableAbutmentOrTieCapacityN = float.MaxValue,
            bool isRunningBondStaggered = false,
            float lateralShearLoadN = 0f)
        {
            StructureMaterialMechanicsProfile matProf = StructureMaterialCatalog.GetProfile(materialId);
            float safeArea = MathF.Max(0.02f, bearingAreaM2);
            float compStressPa = MathF.Max(0f, accumulatedLoadN) / safeArea;
            float maxCompPa = matProf.CompressionStrengthMpa * 1e6f * MortarConstants.EvaluateMortarStrengthFactor(mortar, cureRatio01);
            if (matProf.CompressionStrengthMpa > 0f && compStressPa > maxCompPa)
            {
                return MasonryStabilityOutcome.CompressionCrush;
            }

            if (lateralShearLoadN > 0f &&
                role is StructuralElementRole.RubbleMasonryCourse
                    or StructuralElementRole.AshlarMasonryWall
                    or StructuralElementRole.EnglishBondBrickWall
                    or StructuralElementRole.RammedEarthWall
                    or StructuralElementRole.CobCurvedWall)
            {
                float shearCapN = ComputeMasonryShearCapacityN(mortar, cureRatio01, safeArea, accumulatedLoadN, isRunningBondStaggered);
                if (lateralShearLoadN > shearCapN)
                {
                    return MasonryStabilityOutcome.ArchLateralThrust;
                }
            }

            MasonrySpanRuleOutcome spanOutcome = EvaluateMasonrySpanAndArchRule(
                role,
                materialId,
                mortar,
                cureRatio01,
                isGroundAnchored,
                clearSpanMeters,
                hasLintelOrArchSupport,
                hasCenteringOrFormwork,
                hasKeystoneLocked,
                stackedUncuredCourses,
                isCompactedOrTamped);
            if (spanOutcome != MasonrySpanRuleOutcome.Valid)
            {
                return spanOutcome switch
                {
                    MasonrySpanRuleOutcome.SpanExceedsFlatLimitRequiresLintelOrArch => MasonryStabilityOutcome.SpanExceedsFlatLimitRequiresLintelOrArch,
                    MasonrySpanRuleOutcome.ArchVoussoirRequiresCenteringOrKeystone => MasonryStabilityOutcome.ArchVoussoirRequiresCenteringOrKeystone,
                    MasonrySpanRuleOutcome.WetMortarStackOverload => MasonryStabilityOutcome.WetMortarStackOverload,
                    MasonrySpanRuleOutcome.UncuredConcreteOrEarthRequiresFormwork => MasonryStabilityOutcome.UncuredConcreteOrEarthRequiresFormwork,
                    _ => MasonryStabilityOutcome.SpanExceedsFlatLimitRequiresLintelOrArch
                };
            }

            if (role is StructuralElementRole.ArchVoussoir or StructuralElementRole.ArchKeystone)
            {
                float wTot = archTotalLoadN > 0f ? archTotalLoadN : MathF.Max(0f, accumulatedLoadN);
                if (archSpanMeters > 0.1f && !EvaluateHeymanArchThrustRule(
                        wTot,
                        archSpanMeters,
                        archRiseMeters,
                        availableAbutmentOrTieCapacityN,
                        out _))
                {
                    return MasonryStabilityOutcome.ArchLateralThrust;
                }
            }

            return MasonryStabilityOutcome.Valid;
        }

        /// <summary>
        /// Kemer kalibi (WoodenArchCentering) veya beton dikmesi sokulurken kilit tasi ve harc kur esigi kontrolu.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool CanStripArchOrFormworkSafely(
            MortarType mortar,
            float cureRatio01,
            bool isArchCentering,
            bool hasKeystoneLocked,
            bool isSideFormworkOnly = false,
            bool isTampedEarth = false)
        {
            if (isArchCentering && !hasKeystoneLocked)
            {
                return false;
            }
            if (mortar == MortarType.PortlandConcrete)
            {
                return isTampedEarth || CanStripConcreteFormworkOrShoring(!isSideFormworkOnly, cureRatio01);
            }
            return MortarConstants.CanStripFormwork(mortar, cureRatio01, isSideFormworkOnly, isTampedEarth);
        }

        /// <summary>
        /// ASTM C1074 Nurse-Saul Beton Olgunluk Fonksiyonu (geriye uyumlu 6-arg kopru):
        /// Tek kaynakli datum (Normal T0 = 0 C) ve surekli AirVoid mukavemet egrisini kullanir.
        /// </summary>
        public static void StepNurseSaulConcreteMaturity(
            ref float maturityDegSec,
            ref float cureRatio01,
            ref byte tempFlags,
            float ambientTempCelsius,
            float gameDeltaSeconds,
            bool isCreative)
        {
            bool isVibrated = (tempFlags & (byte)TemporarySupportFlags.IsVibratedConcrete) != 0;
            float syntheticAirVoid = isVibrated
                ? ConcreteMixConstants.AirVoidCurveMinVoid01
                : ConcreteMixConstants.AirVoidCurveMaxVoid01;
            StepNurseSaulConcreteMaturity(
                ref maturityDegSec,
                ref cureRatio01,
                ConcreteMixKind.StructuralC25,
                syntheticAirVoid,
                ambientTempCelsius,
                gameDeltaSeconds,
                nearBrazier: false,
                isCreative: isCreative);
        }

        /// <summary>
        /// Alan 3 (COMPLETE_SPEC #1-#2): Tek kaynakli Nurse-Saul olgunluk fonksiyonu (0 B GC).
        /// - Normal karisimlar T0 = 0.0 C (T_local &lt;= 0 C -&gt; 0.00x kesin don kilidi).
        /// - HydraulicResonanceC40 T0 = -10.0 C (T_local &lt;= -10 C -&gt; 0.00x kesin don kilidi).
        /// - SiteBrazier aktifken T_local = max(ambient, +15.0 C) ve 1.15x priz hizi.
        /// - AirVoid01 surekli lineer egri: t = clamp((0.14 - AirVoid01) / 0.12, 0, 1); cap = 0.55 + 0.45 * t.
        /// </summary>
        public static void StepNurseSaulConcreteMaturity(
            ref float maturityDegSec,
            ref float cureRatio01,
            ConcreteMixKind mixKind,
            float airVoid01,
            float ambientTempCelsius,
            float gameDeltaSeconds,
            bool nearBrazier,
            bool isCreative)
        {
            if (isCreative)
            {
                cureRatio01 = 1.0f;
                return;
            }

            if (gameDeltaSeconds <= 0f || cureRatio01 >= 1.0f)
            {
                return;
            }

            float datumT0 = ConcreteMixConstants.GetNurseSaulDatumTempC(mixKind);
            float effectiveTempC = ConcreteMixConstants.ComputeEffectiveConcreteTempC(ambientTempCelsius, nearBrazier);
            float deltaT = MathF.Max(0.0f, effectiveTempC - datumT0);
            if (deltaT <= 0.0f)
            {
                return;
            }

            float brazierMult = nearBrazier ? ConcreteMixConstants.BrazierWarmCureRateMultiplier : 1.0f;
            float fullMaturity = ConcreteMixConstants.FullMaturityDegSec;
            maturityDegSec = MathF.Min(fullMaturity, MathF.Max(0f, maturityDegSec) + (deltaT * gameDeltaSeconds * brazierMult));
            float rawProgress = maturityDegSec / fullMaturity;

            float qualityCap = ConcreteMixConstants.ComputeContinuousAirVoidStrengthCap(airVoid01);
            cureRatio01 = Math.Clamp(rawProgress * qualityCap, 0f, qualityCap);
        }

        /// <summary>
        /// Betonarme yan kalip (&gt;= 0.225) veya doseme alti teleskopik dikme (&gt;= 0.75) guvenli sokum esigini denetler.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool CanStripConcreteFormworkOrShoring(bool isSlabShoringProp, float cureRatio01)
        {
            return isSlabShoringProp
                ? cureRatio01 >= MortarConstants.ConcreteSlabShoringCureThreshold
                : cureRatio01 >= MortarConstants.ConcreteSideFormStripCureThreshold;
        }

        /// <summary>
        /// Yagmur yikanmasi, don (-3 °C alti) ve puzolanik/hidrolik su direnci (Horasan &amp; PortlandConcrete) dahil
        /// tekil harc/beton/toprak kurlenme adimi (0 B GC).
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float StepMortarCuring(
            MortarType mortar,
            float currentCureRatio01,
            float deltaTimeSeconds,
            float rainIntensity01 = 0f,
            bool isRainSheltered = true,
            float ambientTempCelsius = 20f,
            bool isCreativeMode = false)
        {
            return StepMortarCuringDetailed(
                mortar,
                currentCureRatio01,
                deltaTimeSeconds,
                rainIntensity01,
                isRainSheltered,
                ambientTempCelsius,
                isCreativeMode,
                out _,
                out _);
        }

        public static float StepMortarCuringDetailed(
            MortarType mortar,
            float currentCureRatio01,
            float deltaTimeSeconds,
            float rainIntensity01,
            bool isRainSheltered,
            float ambientTempCelsius,
            bool isCreativeMode,
            out bool rainWashedDegraded,
            out bool frostCracked)
        {
            rainWashedDegraded = false;
            frostCracked = false;

            if (mortar == MortarType.None || isCreativeMode)
            {
                return 1.0f;
            }

            float clampedCure = Math.Clamp(currentCureRatio01, 0f, 1f);
            if (deltaTimeSeconds <= 0f)
            {
                return clampedCure;
            }

            float rain = isRainSheltered ? 0f : Math.Clamp(rainIntensity01, 0f, 1f);
            float frostThreshold = mortar == MortarType.PortlandConcrete
                ? MortarConstants.WetCureThreshold
                : MathF.Max(MortarConstants.WetCureThreshold, MortarConstants.GetLoadBearingCureThreshold(mortar));

            float tempMultiplier = 1.0f;
            if (ambientTempCelsius < -3.0f && clampedCure < frostThreshold)
            {
                frostCracked = mortar != MortarType.Horasan;
                tempMultiplier = mortar == MortarType.Horasan ? 0.40f : 0.05f;
            }
            else if (ambientTempCelsius < 5.0f)
            {
                tempMultiplier = Math.Clamp((ambientTempCelsius + 3.0f) / 8.0f, 0.15f, 1.0f);
            }

            float rainMultiplier = 1.0f;
            float washoutLoss = 0f;
            if (rain > 0f)
            {
                switch (mortar)
                {
                    case MortarType.Clay:
                        rainMultiplier = Math.Clamp(1.0f - (0.90f * rain), 0.05f, 1.0f);
                        if (rain >= 0.35f && clampedCure < 0.85f)
                        {
                            washoutLoss = 0.0015f * rain * deltaTimeSeconds;
                            rainWashedDegraded = true;
                        }
                        break;
                    case MortarType.CobMud:
                        rainMultiplier = Math.Clamp(1.0f - (0.92f * rain), 0.05f, 1.0f);
                        if (rain >= 0.30f && clampedCure < 0.90f)
                        {
                            washoutLoss = 0.0020f * rain * deltaTimeSeconds;
                            rainWashedDegraded = true;
                        }
                        break;
                    case MortarType.Lime:
                        if (clampedCure < MortarConstants.WetCureThreshold)
                        {
                            rainMultiplier = Math.Clamp(1.0f - (0.88f * rain), 0.08f, 1.0f);
                            if (rain >= 0.45f)
                            {
                                washoutLoss = 0.0014f * rain * deltaTimeSeconds;
                                rainWashedDegraded = true;
                            }
                        }
                        else if (clampedCure < 1.0f)
                        {
                            rainMultiplier = Math.Clamp(1.0f - (0.35f * rain), 0.50f, 1.0f);
                        }
                        break;
                    case MortarType.RammedEarthCompact:
                        rainMultiplier = Math.Clamp(1.0f - (0.70f * rain), 0.15f, 1.0f);
                        if (rain >= 0.65f && clampedCure < 0.50f)
                        {
                            washoutLoss = 0.0006f * rain * deltaTimeSeconds;
                            rainWashedDegraded = true;
                        }
                        break;
                    case MortarType.Horasan:
                    case MortarType.PortlandConcrete:
                        rainMultiplier = 1.0f;
                        break;
                }
            }

            float effectiveDt = deltaTimeSeconds * tempMultiplier * rainMultiplier;
            float stepped = MortarConstants.StepCureRatio(mortar, clampedCure, effectiveDt, isCreativeMode: false);
            if (washoutLoss > 0f)
            {
                stepped = MathF.Max(0f, stepped - washoutLoss);
            }
            return Math.Clamp(stepped, 0f, 1f);
        }

        public int EvaluateDirtyIsland(
            int islandId,
            Span<RigidStructurePiece> pieces,
            Span<SoilEmbedProfile> soilProfiles,
            Span<CornerBond4Interface> bonds,
            Vector3 externalWindAccel,
            long currentTick,
            IRigidPhysicsTraceSink? traceSink = null)
        {
            return EvaluateDirtyIslandWithSnow(
                islandId, pieces, soilProfiles, bonds, externalWindAccel, currentTick, roofSnowLoadKgPerSqM: 0f, traceSink);
        }

        public IActionTraceSink? ActionTraceSink { get; set; }
        public int LastEvaluatedGroundedCount { get; private set; }
        public int LastEvaluatedSupportCount { get; private set; }

        public int EvaluateDirtyIslandWithSnow(
            int islandId,
            Span<RigidStructurePiece> pieces,
            Span<SoilEmbedProfile> soilProfiles,
            Span<CornerBond4Interface> bonds,
            Vector3 externalWindAccel,
            long currentTick,
            float roofSnowLoadKgPerSqM,
            IRigidPhysicsTraceSink? traceSink = null)
        {
            return EvaluateDirtyIslandWithSnow(
                islandId,
                pieces,
                soilProfiles,
                bonds,
                externalWindAccel,
                currentTick,
                roofSnowLoadKgPerSqM,
                ReadOnlySpan<byte>.Empty,
                ReadOnlySpan<byte>.Empty,
                ReadOnlySpan<byte>.Empty,
                ReadOnlySpan<float>.Empty,
                ReadOnlySpan<byte>.Empty,
                traceSink);
        }

        public int EvaluateDirtyIslandWithSnow(
            int islandId,
            Span<RigidStructurePiece> pieces,
            Span<SoilEmbedProfile> soilProfiles,
            Span<CornerBond4Interface> bonds,
            Vector3 externalWindAccel,
            long currentTick,
            float roofSnowLoadKgPerSqM,
            ReadOnlySpan<byte> pieceMaterialIds,
            ReadOnlySpan<byte> pieceRoles,
            ReadOnlySpan<byte> pieceMortarTypes,
            ReadOnlySpan<float> pieceCureRatios01,
            ReadOnlySpan<byte> pieceTempFlags,
            IRigidPhysicsTraceSink? traceSink = null)
        {
            return EvaluateDirtyIslandWithSnow(
                islandId,
                pieces,
                soilProfiles,
                bonds,
                externalWindAccel,
                currentTick,
                roofSnowLoadKgPerSqM,
                pieceMaterialIds,
                pieceRoles,
                pieceMortarTypes,
                pieceCureRatios01,
                pieceTempFlags,
                ReadOnlySpan<byte>.Empty,
                ReadOnlySpan<byte>.Empty,
                Span<byte>.Empty,
                groundWind10mMps: 0f,
                groundWindDirXZ: default,
                plannedOutriggerCount: 0,
                intactOutriggerCount: 0,
                traceSink: traceSink);
        }

        public int EvaluateDirtyIslandWithSnow(
            int islandId,
            Span<RigidStructurePiece> pieces,
            Span<SoilEmbedProfile> soilProfiles,
            Span<CornerBond4Interface> bonds,
            Vector3 externalWindAccel,
            long currentTick,
            float roofSnowLoadKgPerSqM,
            ReadOnlySpan<byte> pieceMaterialIds,
            ReadOnlySpan<byte> pieceRoles,
            ReadOnlySpan<byte> pieceMortarTypes,
            ReadOnlySpan<float> pieceCureRatios01,
            ReadOnlySpan<byte> pieceTempFlags,
            ReadOnlySpan<byte> pieceConcreteMixKinds,
            ReadOnlySpan<byte> pieceStructuralMetaFlags,
            Span<byte> outWarningFlags = default,
            float groundWind10mMps = 0f,
            Vector2 groundWindDirXZ = default,
            int plannedOutriggerCount = 0,
            int intactOutriggerCount = 0,
            IRigidPhysicsTraceSink? traceSink = null)
        {
            int n = pieces.Length;
            if (n == 0) return 0;

            EnsureScratchBuffers(n, bonds.Length);
            int[] queue = _tlsQueue!;
            byte[] visited = _tlsVisited!;
            double[] accumLoadKg = _tlsAccumLoadKg!;
            Vector3[] accumLatN = _tlsAccumLateralN!;
            int[] islandPieces = _tlsIslandPieces!;

            // Tek O(n) geciste adanin parcalarini topla (ada bossa sifir is ile cik) ve O(1) PieceId hash kur
            int islandPieceCount = 0;
            for (int i = 0; i < n; i++)
            {
                if (pieces[i].IslandId == islandId && pieces[i].Position.Y > -5000f)
                {
                    islandPieces[islandPieceCount++] = i;
                }
            }
            if (islandPieceCount == 0)
            {
                return 0;
            }

            _tlsHashGen++;
            if (_tlsHashGen <= 0)
            {
                Array.Clear(_tlsHashStamps!, 0, _tlsHashStamps!.Length);
                _tlsHashGen = 1;
            }
            int hashGen = _tlsHashGen;
            int hashMask = _tlsHashKeys!.Length - 1;
            uint[] hKeys = _tlsHashKeys!;
            int[] hVals = _tlsHashVals!;
            int[] hStamps = _tlsHashStamps!;
            int[] adjHead = _tlsAdjHead!;
            Array.Fill(adjHead, -1, 0, n);

            for (int i = 0; i < n; i++)
            {
                uint pid = pieces[i].PieceId;
                if (pid == 0u || pieces[i].Position.Y < -5000f) continue;
                int slot = (int)((pid * 2654435761u) ^ (pid >> 15)) & hashMask;
                while (hStamps[slot] == hashGen)
                {
                    if (hKeys[slot] == pid) break;
                    slot = (slot + 1) & hashMask;
                }
                hStamps[slot] = hashGen;
                hKeys[slot] = pid;
                hVals[slot] = i;
            }

            // Tek O(bonds.Length) geciste ada baglarini ve komsuluk listesini cikar
            int islandBondCount = 0;
            int adjEdgeCount = 0;
            int[] islandBondIdx = _tlsIslandBondIdx!;
            int[] islandBondIdxA = _tlsIslandBondIdxA!;
            int[] islandBondIdxB = _tlsIslandBondIdxB!;
            int[] adjNext = _tlsAdjNext!;
            int[] adjTo = _tlsAdjTo!;
            int[] adjBondIdx = _tlsAdjBondIdx!;

            for (int b = 0; b < bonds.Length; b++)
            {
                ref readonly CornerBond4Interface bond = ref bonds[b];
                int idxA = LookupPieceFast(bond.PieceA, hashMask, hashGen);
                int idxB = LookupPieceFast(bond.PieceB, hashMask, hashGen);
                if (idxA < 0 || idxB < 0) continue;
                if (pieces[idxA].IslandId != islandId && pieces[idxB].IslandId != islandId) continue;

                islandBondIdx[islandBondCount] = b;
                islandBondIdxA[islandBondCount] = idxA;
                islandBondIdxB[islandBondCount] = idxB;
                islandBondCount++;

                int eA = adjEdgeCount++;
                adjTo[eA] = idxB;
                adjBondIdx[eA] = b;
                adjNext[eA] = adjHead[idxA];
                adjHead[idxA] = eA;

                int eB = adjEdgeCount++;
                adjTo[eB] = idxA;
                adjBondIdx[eB] = b;
                adjNext[eB] = adjHead[idxB];
                adjHead[idxB] = eB;
            }

            Array.Clear(visited, 0, n);
            if (!outWarningFlags.IsEmpty)
            {
                int wfLen = Math.Min(outWarningFlags.Length, n);
                for (int ip = 0; ip < islandPieceCount; ip++)
                {
                    int pi = islandPieces[ip];
                    if ((uint)pi < (uint)wfLen) outWarningFlags[pi] = WarningFlagNone;
                }
            }

            // Ada yuksekliginden dinamik kaskad tur sayisi (4..24): 24 katli gokdelenin yikimi 4. turda kesilmez!
            float islandMinYAll = float.MaxValue, islandMaxYAll = float.MinValue;
            for (int ip = 0; ip < islandPieceCount; ip++)
            {
                int pi = islandPieces[ip];
                float py = pieces[pi].Position.Y;
                if (py < islandMinYAll) islandMinYAll = py;
                if (py > islandMaxYAll) islandMaxYAll = py;
            }
            int islandMaxStories = islandPieceCount > 0 && islandMaxYAll >= islandMinYAll
                ? Math.Max(1, (int)MathF.Ceiling((islandMaxYAll - islandMinYAll) / SkyscraperStoryHeightM))
                : 1;
            int maxCascades = Math.Clamp(islandMaxStories, 4, SkyscraperMaxWindStories);

            int totalWoken = 0;
            Span<Vector2> supportPts = stackalloc Vector2[128];
            Span<Vector2> hullPts = stackalloc Vector2[129]; // Q-B11: UNIQUE+1 -> 128 ekstrem noktada 0 taşma!
            Span<float> storyMinPerp = stackalloc float[32];
            Span<float> storyMaxPerp = stackalloc float[32];
            Span<float> sortedProjScratch = stackalloc float[128];
            Span<float> slabProjX = stackalloc float[64];
            Span<float> slabProjZ = stackalloc float[64];
            Span<Vector2> slabSupPts = stackalloc Vector2[16];
            Span<Vector2> slabHull = stackalloc Vector2[17];
            Span<Vector2> slabCorners = stackalloc Vector2[4];

            // Dinamik kaskad dongusu (4..24 tur)
            for (int cascade = 0; cascade < maxCascades; cascade++)
            {
                for (int ip = 0; ip < islandPieceCount; ip++)
                {
                    int pi = islandPieces[ip];
                    visited[pi] = 0;
                    accumLoadKg[pi] = 0.0;
                    accumLatN[pi] = Vector3.Zero;
                }

                // 1) Adada TieBeam (gergi kirisi) veya alttan dikmeyle zemine oturan gercek RidgeBeam var mi?
                bool hasTieBeam = false;
                bool hasSupportedRidgeBeam = false;
                double totalRoofMassKg = 0.0;
                double totalRoofAreaSqM = 0.0;
                int topWallSupportCount = 0;
                float minRoofX = float.MaxValue, maxRoofX = float.MinValue;
                float minRoofZ = float.MaxValue, maxRoofZ = float.MinValue;
                float roofCenterX = 0f, roofCenterZ = 0f;
                int roofCentroidCount = 0;

                for (int ip = 0; ip < islandPieceCount; ip++)
                {
                    int i = islandPieces[ip];
                    ref readonly RigidStructurePiece p = ref pieces[i];
                    if (p.State != RigidTimberState.StaticAnchored) continue;
                    if (p.Kind == RigidTimberPieceKind.TieBeam)
                    {
                        hasTieBeam = true;
                    }
                    else if (p.Kind == RigidTimberPieceKind.RidgeBeam)
                    {
                        // Mahya yalnizca altinda destek sutunu (Post/duvar) bagliysa yuk tasir; yuzer mahya itmeyi tek basina tutmaz!
                        for (int e = adjHead[i]; e >= 0; e = adjNext[e])
                        {
                            int bIdx = adjBondIdx[e];
                            if (bonds[bIdx].IsActive == 0) continue;
                            int supIdx = adjTo[e];
                            if (supIdx >= 0 && pieces[supIdx].State == RigidTimberState.StaticAnchored &&
                                (pieces[supIdx].Kind == RigidTimberPieceKind.Post || pieces[supIdx].Position.Y < p.Position.Y - 0.35f) &&
                                pieces[supIdx].Kind != RigidTimberPieceKind.Rafter &&
                                pieces[supIdx].Kind != RigidTimberPieceKind.RoofSheathing)
                            {
                                hasSupportedRidgeBeam = true;
                                break;
                            }
                        }
                    }
                    else if (p.Kind == RigidTimberPieceKind.Rafter || p.Kind == RigidTimberPieceKind.RoofSheathing)
                    {
                        totalRoofMassKg += p.MassKg;
                        if (p.Kind == RigidTimberPieceKind.RoofSheathing || p.HalfExtents.X >= 0.40f)
                        {
                            totalRoofAreaSqM += Math.Max(0.4, (p.HalfExtents.X * 2.0) * (p.HalfExtents.Z * 2.0));
                        }
                        if (p.Position.X < minRoofX) minRoofX = p.Position.X;
                        if (p.Position.X > maxRoofX) maxRoofX = p.Position.X;
                        if (p.Position.Z < minRoofZ) minRoofZ = p.Position.Z;
                        if (p.Position.Z > maxRoofZ) maxRoofZ = p.Position.Z;
                        roofCenterX += p.Position.X;
                        roofCenterZ += p.Position.Z;
                        roofCentroidCount++;
                    }
                    else if (p.Kind == RigidTimberPieceKind.Post)
                    {
                        topWallSupportCount++;
                    }
                }
                if (roofSnowLoadKgPerSqM > 0.1f && totalRoofAreaSqM > 0.1)
                {
                    totalRoofMassKg += totalRoofAreaSqM * roofSnowLoadKgPerSqM;
                }
                float roofSpanXZ = roofCentroidCount > 0 ? MathF.Max(maxRoofX - minRoofX, maxRoofZ - minRoofZ) : 0f;
                if (roofCentroidCount > 0)
                {
                    roofCenterX /= roofCentroidCount;
                    roofCenterZ /= roofCentroidCount;
                }
                bool hasRoofTieOrRidge = hasTieBeam || hasSupportedRidgeBeam;

                // 2) Ground-Anchor BFS: Saglam gomulu kok sutunlardan basla (Plank, RoofSheathing, SteelDeck ve RebarCage ASLA Flags |= 2 ile yer ankraji alamaz!)
                int qHead = 0, qTail = 0;
                for (int ip = 0; ip < islandPieceCount; ip++)
                {
                    int i = islandPieces[ip];
                    ref readonly RigidStructurePiece p = ref pieces[i];
                    if (p.State != RigidTimberState.StaticAnchored) continue;

                    bool isPlankOrSheathing = p.Kind == RigidTimberPieceKind.Plank ||
                                              p.Kind == RigidTimberPieceKind.RoofSheathing ||
                                              p.Kind == RigidTimberPieceKind.SteelDeck ||
                                              p.Kind == RigidTimberPieceKind.RebarCage ||
                                              ((uint)i < (uint)pieceRoles.Length &&
                                               (StructuralElementRole)pieceRoles[i] == StructuralElementRole.RebarColumnCage);
                    if (isPlankOrSheathing)
                    {
                        continue;
                    }

                    bool isGroundAnchored = (p.Flags & 2) != 0;
                    int soilIdx = FindSoilProfileFast(soilProfiles, i, p.PieceId);
                    if (soilIdx >= 0)
                    {
                        SoilEmbedDecision dec = soilProfiles[soilIdx].LastDecision;
                        isGroundAnchored = soilProfiles[soilIdx].EmbedDepthM > 0.08f &&
                                           dec != SoilEmbedDecision.GeotechnicalOverturn &&
                                           dec != SoilEmbedDecision.WoodShaftFracture;
                    }

                    if (isGroundAnchored)
                    {
                        visited[i] = 1;
                        queue[qTail++] = i;
                    }
                }

                while (qHead < qTail)
                {
                    int curIdx = queue[qHead++];
                    ref readonly RigidStructurePiece curPiece = ref pieces[curIdx];
                    bool curIsRebarLeaf = curPiece.Kind == RigidTimberPieceKind.RebarCage ||
                                          ((uint)curIdx < (uint)pieceRoles.Length &&
                                           (StructuralElementRole)pieceRoles[curIdx] == StructuralElementRole.RebarColumnCage);
                    if (curIsRebarLeaf)
                    {
                        // Ciplak demir donati (beton kolonu kirildiginda) tek basina ust kat kirisini/tabliyesini yukaridan tasiyamaz!
                        continue;
                    }

                    bool curIsHorizontalConcreteSlab = curPiece.Kind == RigidTimberPieceKind.ConcreteElement &&
                                                       (curPiece.Flags & 2) == 0 &&
                                                       curPiece.HalfExtents.Y <= MathF.Min(curPiece.HalfExtents.X, curPiece.HalfExtents.Z) * 0.45f;
                    bool curIsDeckLeaf = curPiece.Kind == RigidTimberPieceKind.Plank ||
                                         curPiece.Kind == RigidTimberPieceKind.RoofSheathing ||
                                         curPiece.Kind == RigidTimberPieceKind.SteelDeck ||
                                         curIsHorizontalConcreteSlab;

                    for (int e = adjHead[curIdx]; e >= 0; e = adjNext[e])
                    {
                        ref readonly CornerBond4Interface bond = ref bonds[adjBondIdx[e]];
                        if (bond.IsActive == 0 || bond.IntactCornerCount() == 0) continue;
                        if (bond.LoadRole != StructuralBondLoadRole.LoadBearingVerticalOrSeat) continue;

                        int otherIdx = adjTo[e];
                        if (otherIdx >= 0 &&
                            visited[otherIdx] == 0 &&
                            pieces[otherIdx].IslandId == islandId &&
                            pieces[otherIdx].State == RigidTimberState.StaticAnchored)
                        {
                            // Doseme/cati kaplama kalasi, celik deck veya yatay beton doseme kendisinden ALTTAKI kirisi/mertegi/kolonu yukaridan asili tutamaz!
                            if (curIsDeckLeaf && pieces[otherIdx].Position.Y < curPiece.Position.Y - 0.08f)
                            {
                                continue;
                            }

                            // B.2 / B.4: Kemer govdesi tekil BFS ile rastgele ayaktan veya yan duvardan acilmaz;
                            // B.4 cift-ayak dogrulama gecisinde bothSpringingsVisited == true ise acilir!
                            StructuralElementRole curRoleBfs = ResolvePieceRole(in curPiece, curIdx, pieceRoles);
                            StructuralElementRole otherRoleBfs = ResolvePieceRole(in pieces[otherIdx], otherIdx, pieceRoles);
                            bool curIsArchOrLintel = curRoleBfs is StructuralElementRole.ArchSpringing or StructuralElementRole.StoneOrWoodLintel;
                            bool otherIsLintel = otherRoleBfs == StructuralElementRole.StoneOrWoodLintel;
                            bool otherIsArchBody = otherRoleBfs is StructuralElementRole.ArchVoussoir or StructuralElementRole.ArchKeystone;
                            if (otherIsArchBody && curRoleBfs != StructuralElementRole.ArchSpringing)
                            {
                                continue;
                            }

                            // B.2 (Q-B3): Tugladan tuglaya HEM yatay HEM asagi yonlu destek gecisi KESINLIKLE yasak (sira-bagimsiz DAG)!
                            // StoneOrWoodLintel iki kagir ayak arasina oturdugu icin bu tekil-tugla tasma sinirindan muaftir.
                            // Rotasyonlu bloklarda (MasonryPlanEmitter: localY=uzunluk) dunya AABB yarim boyutlari kullanilir!
                            if (!curIsArchOrLintel && !otherIsLintel &&
                                curPiece.Kind == RigidTimberPieceKind.MasonryBlock &&
                                pieces[otherIdx].Kind == RigidTimberPieceKind.MasonryBlock)
                            {
                                ComputeWorldHalfExtents(in curPiece, out Vector3 curWorldHe);
                                ComputeWorldHalfExtents(in pieces[otherIdx], out Vector3 otherWorldHe);
                                float curHalfY = MathF.Max(0.05f, curWorldHe.Y);
                                float minCourseDy = MathF.Min(MasonryHalfCourseY, curHalfY * 0.5f);
                                float dyM = pieces[otherIdx].Position.Y - curPiece.Position.Y;
                                if (dyM < minCourseDy) continue;
                                float curLongLen = MathF.Max(curWorldHe.X, curWorldHe.Z) * 2.0f;
                                float otherLongLen = MathF.Max(otherWorldHe.X, otherWorldHe.Z) * 2.0f;
                                float refLongLen = MathF.Max(curLongLen, otherLongLen);
                                // 0.30/0.45/0.60m tugla/tas icin kesin 0.24m tavan; >= 0.70m anitsal kesme tas (MasonryPlanEmitter 0.80m) icin %55 sasirtmali bindirme!
                                float maxOverhang = refLongLen >= 0.70f
                                    ? refLongLen * 0.55f
                                    : MathF.Min(MasonryMaxOverhangCapM, refLongLen * 0.55f);
                                if (ComputeHorizontalOverhangMeters(in curPiece, in pieces[otherIdx]) > maxOverhang) continue;
                            }

                            visited[otherIdx] = 1;
                            queue[qTail++] = otherIdx;
                        }
                    }
                }

                // B.4 (Q-B4 / Q-B14): Cift-Ayakli Kemer Dogrulama ve Acma Gecisi (0 B GC)
                // Kemer govdesi yalnizca aktif ahşap kalip varsa VEYA 2 zit ziyaretli ArchSpringing (64) ayagi
                // + iki yandan bagli ArchKeystone + >= %45 harc olgunlugu varsa acilir!
                OpenValidatedArchesAndPropagate(
                    islandId,
                    islandPieces,
                    islandPieceCount,
                    pieces,
                    bonds,
                    visited,
                    queue,
                    ref qTail,
                    pieceRoles,
                    pieceMortarTypes,
                    pieceCureRatios01,
                    pieceTempFlags,
                    outWarningFlags);

                // B.3 (Q-B12): Ters piramit cikinti devrilmesi (duz duvar yutma engelli flood-fill + 2D convex hull CoM > 0.05m)
                int wokenThisRound = WakeOverturningMasonrySubGroups(
                    islandPieces,
                    islandPieceCount,
                    pieces,
                    bonds,
                    visited,
                    currentTick,
                    traceSink);

                // 3) Zemine yolu kesilen parcalari aninda DynamicActive uyandir!
                for (int ip = 0; ip < islandPieceCount; ip++)
                {
                    int i = islandPieces[ip];
                    ref RigidStructurePiece p = ref pieces[i];
                    if (p.State != RigidTimberState.StaticAnchored) continue;
                    if (visited[i] == 0)
                    {
                        WakePieceDynamic(ref p, Vector3.Zero, currentTick, traceSink);
                        wokenThisRound++;
                    }
                }

                // 3b) 0-GC 2D Konveks Zarf (Monotone Chain Convex Hull) Destek Cokgeni & Devrilme Cozucusu:
                // - Herhangi bir sayida destek (1, 2, 3, 4, 6, 9, ...) ile calisir!
                // - 2 saglam direk arasindaki duz duvar (mesafe ~0m < 0.45m) veya 3 direkli L-kose (CoM ucgen icinde, margin > 0.25m)
                //   ya da saglam 4/6/9 kolonlu bina (CoM konveks zarf icinde) ASLA kendi kendine yikilmaz!
                // - Binanin yarisi kazildiginda kalan desteklerin 2D konveks zarfi kuculur; ust yapi CoM'u zarfin disina
                //   tasar (>= 0.35m; 1 noktada >= 0.75m, 2 noktada >= 0.45m) ve son kolon kirilmadan devrilir!
                int visitedCount = 0;
                int groundedVisitedCount = 0;
                int foundationBaseVisitedCount = 0;
                int superVisitedCount = 0;
                int supportCount = 0;
                float minY = float.MaxValue, maxY = float.MinValue;
                double totalMass = 0.0, comX = 0.0, comZ = 0.0;
                double superMass = 0.0, superComX = 0.0, superComZ = 0.0;

                for (int ip = 0; ip < islandPieceCount; ip++)
                {
                    int i = islandPieces[ip];
                    if (visited[i] == 0) continue;
                    ref readonly RigidStructurePiece p = ref pieces[i];
                    visitedCount++;
                    if (p.Position.Y < minY) minY = p.Position.Y;
                    if (p.Position.Y > maxY) maxY = p.Position.Y;
                    totalMass += p.MassKg;
                    comX += p.Position.X * p.MassKg;
                    comZ += p.Position.Z * p.MassKg;

                    bool isNonSupportLeaf =
                        p.Kind == RigidTimberPieceKind.Plank ||
                        p.Kind == RigidTimberPieceKind.RoofSheathing ||
                        p.Kind == RigidTimberPieceKind.SteelDeck ||
                        p.Kind == RigidTimberPieceKind.RebarCage ||
                        ((uint)i < (uint)pieceRoles.Length &&
                         (StructuralElementRole)pieceRoles[i] == StructuralElementRole.RebarColumnCage);

                    bool isPieceGrounded = false;
                    if (!isNonSupportLeaf)
                    {
                        isPieceGrounded = (p.Flags & 2) != 0;
                        int soilIdx = FindSoilProfileFast(soilProfiles, i, p.PieceId);
                        if (soilIdx >= 0)
                        {
                            SoilEmbedDecision dec = soilProfiles[soilIdx].LastDecision;
                            isPieceGrounded = soilProfiles[soilIdx].EmbedDepthM > 0.08f &&
                                              dec != SoilEmbedDecision.GeotechnicalOverturn &&
                                              dec != SoilEmbedDecision.WoodShaftFracture;
                        }
                    }

                    if (isPieceGrounded)
                    {
                        groundedVisitedCount++;
                        ComputeWorldHalfExtents(in p, out Vector3 pWHeGround);
                        bool isFoundationBase = IsFoundationSlabOrStemBase(in p, i, pieceMaterialIds, pieceRoles, in pWHeGround);
                        if (isFoundationBase)
                        {
                            foundationBaseVisitedCount++;
                            // Faz 4 Bug #6 Kök Neden Düzeltmesi:
                            // Hem yassı radye plak (ConcreteFoundationSlab) hem de 1.10m çevre temel perdesi (ConcreteStemWall) / pabuçlar
                            // kendi başlarına hayalet çevre konveks zarfı üretmez; YALNIZCA üstlerinde başka bir temel altlığı olmayan
                            // CANLI düşey üst-yapı taşıyıcılarını (kolon/duvar/ayak, Position.Y > baseTopY + 0.05m) Convex Hull'a ekler!
                            float baseTopY = p.Position.Y + pWHeGround.Y;
                            int[] gAdjH = _tlsAdjHead!;
                            int[] gAdjN = _tlsAdjNext!;
                            int[] gAdjT = _tlsAdjTo!;
                            int[] gAdjB = _tlsAdjBondIdx!;
                            for (int e = gAdjH[i]; e >= 0; e = gAdjN[e])
                            {
                                int b = gAdjB[e];
                                if (bonds[b].IsActive == 0 || bonds[b].IntactCornerCount() == 0) continue;
                                if (bonds[b].LoadRole != StructuralBondLoadRole.LoadBearingVerticalOrSeat) continue;
                                int upIdx = gAdjT[e];
                                if (upIdx < 0 || visited[upIdx] == 0 || pieces[upIdx].State != RigidTimberState.StaticAnchored) continue;
                                ref readonly RigidStructurePiece upPiece = ref pieces[upIdx];
                                if (upPiece.Kind is RigidTimberPieceKind.RebarCage or RigidTimberPieceKind.FormworkPanel) continue;
                                ComputeWorldHalfExtents(in upPiece, out Vector3 upWHe);
                                bool upIsFoundationBase = ((upPiece.Flags & 2) != 0) &&
                                                          IsFoundationSlabOrStemBase(in upPiece, upIdx, pieceMaterialIds, pieceRoles, in upWHe);
                                if (!upIsFoundationBase && upPiece.Position.Y > baseTopY + 0.05f)
                                {
                                    AddSupportPointCompressed(supportPts, hullPts, ref supportCount, new Vector2(upPiece.Position.X, upPiece.Position.Z));
                                }
                            }
                        }
                        else
                        {
                            AddSupportPointCompressed(supportPts, hullPts, ref supportCount, new Vector2(p.Position.X, p.Position.Z));
                        }
                    }
                    else
                    {
                        superVisitedCount++;
                        superMass += p.MassKg;
                        superComX += p.Position.X * p.MassKg;
                        superComZ += p.Position.Z * p.MassKg;
                    }
                }

                LastEvaluatedGroundedCount = groundedVisitedCount;
                LastEvaluatedSupportCount = supportCount;

                // Faz 4 Bug #6 Kök Neden #1: ComputeConvexHull2D ÖNCESİNDE ve (visitedCount >= 10 && height >= 2.0m) eşiğinden BAĞIMSIZ
                // koşulsuz sıfır-destek çökmesi! (0 noktalı hull okuması imkânsız; desteği sıfırlanan her yapı DynamicActive olur!)
                if (supportCount == 0 && (foundationBaseVisitedCount > 0 || (visitedCount == 0 && wokenThisRound > 0)) && (totalMass > 1.0 || (visitedCount == 0 && wokenThisRound > 0)))
                {
                    if (visitedCount == 0 && wokenThisRound > 0)
                    {
                        int cx0 = ((int)MathF.Floor(pieces[islandPieces[0]].Position.X)) >> 4;
                        int cz0 = ((int)MathF.Floor(pieces[islandPieces[0]].Position.Z)) >> 4;
                        CollapseTraceReason.RecordCollapseEvent(
                            ActionTraceSink,
                            frameIndex: (int)currentTick,
                            chunkCx: cx0,
                            chunkCz: cz0,
                            clusterIslandId: islandId,
                            groundedCount: 0,
                            supportCount: 0,
                            dynamicCount: wokenThisRound,
                            reasonCode: CollapseTraceReason.ZeroSupportUnconditionalCollapse);
                    }
                    else if (groundedVisitedCount == 0 || superVisitedCount > 0)
                    {
                        for (int ib = 0; ib < islandBondCount; ib++)
                        {
                            int b = islandBondIdx[ib];
                            if (bonds[b].IsActive == 0) continue;
                            bonds[b].CornerBrokenMask = 0x0F;
                            bonds[b].IsActive = 0;
                        }

                        int zeroSupWoken = 0;
                        for (int ip = 0; ip < islandPieceCount; ip++)
                        {
                            int i = islandPieces[ip];
                            if (visited[i] == 0) continue;
                            ref RigidStructurePiece p = ref pieces[i];
                            if (p.State != RigidTimberState.StaticAnchored) continue;
                            if (groundedVisitedCount > 0 && (p.Flags & 2) != 0)
                            {
                                ComputeWorldHalfExtents(in p, out Vector3 pWHeKeep);
                                if (IsFoundationSlabOrStemBase(in p, i, pieceMaterialIds, pieceRoles, in pWHeKeep))
                                {
                                    continue;
                                }
                            }
                            WakePieceDynamic(ref p, Vector3.Zero, currentTick, traceSink);
                            SetWarningFlag(outWarningFlags, i, WarningFlagImmediateCollapse);
                            wokenThisRound++;
                            zeroSupWoken++;
                        }

                        if (zeroSupWoken > 0)
                        {
                            int cxZ = ((int)MathF.Floor(pieces[islandPieces[0]].Position.X)) >> 4;
                            int czZ = ((int)MathF.Floor(pieces[islandPieces[0]].Position.Z)) >> 4;
                            CollapseTraceReason.RecordCollapseEvent(
                                ActionTraceSink,
                                frameIndex: (int)currentTick,
                                chunkCx: cxZ,
                                chunkCz: czZ,
                                clusterIslandId: islandId,
                                groundedCount: groundedVisitedCount,
                                supportCount: 0,
                                dynamicCount: wokenThisRound,
                                reasonCode: CollapseTraceReason.ZeroSupportUnconditionalCollapse);
                            totalWoken += wokenThisRound;
                            continue;
                        }
                    }
                }

                if (visitedCount >= 10 && (maxY - minY) >= 2.0f && supportCount >= 1 && totalMass > 1.0)
                {
                    int hullCount = ComputeConvexHull2D(supportPts, supportCount, hullPts);
                    Vector2 com = superMass > 1.0
                        ? new Vector2((float)(superComX / superMass), (float)(superComZ / superMass))
                        : new Vector2((float)(comX / totalMass), (float)(comZ / totalMass));
                    Vector2 nearestSupport = hullPts[0];
                    Vector2 tipVec = Vector2.Zero;
                    bool shouldOverturn = false;

                    // B.7 (Q-B8): Yanal capraz kol (outrigger) saglamlik orani & gercek 10m ruzgar devrilme momenti
                    float hullOverturnTol1 = 0.75f;
                    float hullOverturnTol2 = 0.45f;
                    float hullOverturnTol34 = 0.35f;
                    float hull3InwardMargin = 0.25f;

                    int localStories = Math.Max(1, (int)MathF.Ceiling((maxY - minY) / SkyscraperStoryHeightM));
                    if (localStories >= 9 || plannedOutriggerCount > 0)
                    {
                        float rOut = plannedOutriggerCount > 0
                            ? Math.Clamp((float)intactOutriggerCount / plannedOutriggerCount, 0f, 1f)
                            : 1f;
                        // Sakin gunde (0 m/s) bile outrigger saglamligi < %50 ise CoM marjlari sikilastirilir!
                        if (rOut < 0.50f)
                        {
                            hullOverturnTol1 = 0.38f;
                            hullOverturnTol2 = 0.22f;
                            hullOverturnTol34 = 0.18f;
                            hull3InwardMargin = 0.55f;
                        }

                        if (groundWind10mMps > 0.1f)
                        {
                            Vector2 wDirN = groundWindDirXZ.LengthSquared() > 1e-4f
                                ? Vector2.Normalize(groundWindDirXZ)
                                : Vector2.UnitX;
                            Vector2 perpW = new Vector2(-wDirN.Y, wDirN.X);
                            storyMinPerp.Fill(float.MaxValue);
                            storyMaxPerp.Fill(float.MinValue);

                            for (int ip = 0; ip < islandPieceCount; ip++)
                            {
                                int i = islandPieces[ip];
                                if (visited[i] == 0) continue;
                                ref readonly RigidStructurePiece wp = ref pieces[i];
                                int s = Math.Clamp((int)((wp.Position.Y - minY) / SkyscraperStoryHeightM), 0, 31);
                                float projPerp = Vector2.Dot(new Vector2(wp.Position.X - com.X, wp.Position.Z - com.Y), perpW);
                                float hePerp = MathF.Abs(perpW.X) * wp.HalfExtents.X + MathF.Abs(perpW.Y) * wp.HalfExtents.Z;
                                if (projPerp - hePerp < storyMinPerp[s]) storyMinPerp[s] = projPerp - hePerp;
                                if (projPerp + hePerp > storyMaxPerp[s]) storyMaxPerp[s] = projPerp + hePerp;
                            }

                            double mWindTotal = 0.0;
                            int storyLoop = Math.Min(localStories, SkyscraperMaxWindStories);
                            for (int s = 0; s < storyLoop; s++)
                            {
                                float facadeW = storyMaxPerp[s] > storyMinPerp[s] ? (storyMaxPerp[s] - storyMinPerp[s]) : 0f;
                                if (facadeW <= 0.01f) continue;
                                float zM = (s + 0.5f) * SkyscraperStoryHeightM;
                                float vZ = groundWind10mMps * MathF.Pow(MathF.Max(10f, zM) / 10f, 0.30f);
                                double fWindN = 0.5 * 1.225 * 1.25 * (facadeW * SkyscraperStoryHeightM) * vZ * vZ;
                                mWindTotal += fWindN * zM;
                            }

                            float minAlongW = float.MaxValue, maxAlongW = float.MinValue;
                            for (int h = 0; h < hullCount; h++)
                            {
                                float pAlong = Vector2.Dot(hullPts[h], wDirN);
                                if (pAlong < minAlongW) minAlongW = pAlong;
                                if (pAlong > maxAlongW) maxAlongW = pAlong;
                            }
                            float halfBaseW = MathF.Max(0.5f, 0.5f * (maxAlongW - minAlongW));
                            double mResist = totalMass * 9.81 * halfBaseW * (1.0 + 0.25 * rOut);
                            double mWindEff = rOut >= 0.50f ? mWindTotal * (1.0 + (1.0 - rOut) * 0.60) : mWindTotal * 1.60;

                            if (mWindEff > mResist)
                            {
                                shouldOverturn = true;
                                tipVec = wDirN;
                                MarkIslandWarningFlags(islandPieces, islandPieceCount, visited, outWarningFlags, WarningFlagWindSway | WarningFlagImmediateCollapse);
                            }
                            else if (mWindEff > mResist * 0.85)
                            {
                                MarkIslandWarningFlags(islandPieces, islandPieceCount, visited, outWarningFlags, WarningFlagWindSway | WarningFlagStrainCrack);
                            }
                        }
                    }

                    if (!shouldOverturn && hullCount == 1)
                    {
                        nearestSupport = hullPts[0];
                        tipVec = com - nearestSupport;
                        shouldOverturn = tipVec.Length() >= hullOverturnTol1;
                    }
                    else if (!shouldOverturn && hullCount == 2)
                    {
                        nearestSupport = ClosestPointOnSegment2D(com, hullPts[0], hullPts[1]);
                        tipVec = com - nearestSupport;
                        // Iki direk arasindaki duz duvarin CoM'u dogru uzerindedir (mesafe ~0m -> yikilmaz);
                        // yan tarafa desteksiz >= tol2 (0.45m / r<0.50 icin 0.22m) tasarsa devrilir!
                        shouldOverturn = tipVec.Length() >= hullOverturnTol2;
                    }
                    else if (!shouldOverturn && hullCount == 3)
                    {
                        Vector2 p0 = hullPts[0], p1 = hullPts[1], p2 = hullPts[2];
                        nearestSupport = ClosestPointOnTriangle2D(com, p0, p1, p2);
                        float outDist = Vector2.Distance(com, nearestSupport);
                        Vector2 postCentroid = (p0 + p1 + p2) / 3.0f;

                        Vector2 eA = p0, eB = p1, opp = p2;
                        float d01 = Vector2.DistanceSquared(p0, p1);
                        float d12 = Vector2.DistanceSquared(p1, p2);
                        float d20 = Vector2.DistanceSquared(p2, p0);
                        if (d12 >= d01 && d12 >= d20) { eA = p1; eB = p2; opp = p0; }
                        else if (d20 >= d01 && d20 >= d12) { eA = p2; eB = p0; opp = p1; }

                        Vector2 edgeDir = Vector2.Normalize(eB - eA);
                        Vector2 inwardNormal = new Vector2(-edgeDir.Y, edgeDir.X);
                        if (Vector2.Dot(opp - eA, inwardNormal) < 0f) inwardNormal = -inwardNormal;
                        float inwardMargin = Vector2.Dot(com - eA, inwardNormal);

                        if (outDist >= hullOverturnTol34)
                        {
                            shouldOverturn = true;
                            tipVec = com - nearestSupport;
                        }
                        else if (inwardMargin <= hull3InwardMargin)
                        {
                            shouldOverturn = true;
                            tipVec = com - postCentroid;
                            if (tipVec.LengthSquared() < 1e-4f) tipVec = -inwardNormal;
                        }
                    }
                    else if (!shouldOverturn && hullCount >= 4)
                    {
                        bool strictlyInsideOrOnBoundary = true;
                        float bestDistSq = float.MaxValue;
                        Vector2 bestClosest = hullPts[0];

                        for (int h = 0; h < hullCount; h++)
                        {
                            Vector2 a = hullPts[h];
                            Vector2 b = hullPts[(h + 1) % hullCount];
                            if (Cross2D(a, b, com) < -1e-4f)
                            {
                                strictlyInsideOrOnBoundary = false;
                            }
                            Vector2 cp = ClosestPointOnSegment2D(com, a, b);
                            float dSq = Vector2.DistanceSquared(com, cp);
                            if (dSq < bestDistSq)
                            {
                                bestDistSq = dSq;
                                bestClosest = cp;
                            }
                        }

                        if (!strictlyInsideOrOnBoundary && bestDistSq >= hullOverturnTol34 * hullOverturnTol34)
                        {
                            shouldOverturn = true;
                            nearestSupport = bestClosest;
                            tipVec = com - nearestSupport;
                        }
                    }

                    if (shouldOverturn && tipVec.LengthSquared() > 1e-4f)
                    {
                        Vector3 tipDir = Vector3.Normalize(new Vector3(tipVec.X, 0f, tipVec.Y));
                        for (int ib = 0; ib < islandBondCount; ib++)
                        {
                            int b = islandBondIdx[ib];
                            if (bonds[b].IsActive == 0) continue;
                            bonds[b].CornerBrokenMask = 0x0F;
                            bonds[b].IsActive = 0;
                        }

                        int overturnWoken = 0;
                        for (int ip = 0; ip < islandPieceCount; ip++)
                        {
                            int i = islandPieces[ip];
                            if (visited[i] == 0) continue;
                            ref RigidStructurePiece p = ref pieces[i];
                            if (p.State != RigidTimberState.StaticAnchored) continue;
                            float heightFactor = Math.Clamp((p.Position.Y - minY) / MathF.Max(1.0f, maxY - minY), 0.1f, 1.0f);
                            WakePieceDynamic(ref p, tipDir * (1.25f * heightFactor), currentTick, traceSink);
                            p.LinearVelocity += tipDir * (1.1f * heightFactor);
                            wokenThisRound++;
                            overturnWoken++;
                        }

                        if (overturnWoken > 0)
                        {
                            int cxO = ((int)MathF.Floor(pieces[islandPieces[0]].Position.X)) >> 4;
                            int czO = ((int)MathF.Floor(pieces[islandPieces[0]].Position.Z)) >> 4;
                            CollapseTraceReason.RecordCollapseEvent(
                                ActionTraceSink,
                                frameIndex: (int)currentTick,
                                chunkCx: cxO,
                                chunkCz: czO,
                                clusterIslandId: islandId,
                                groundedCount: groundedVisitedCount,
                                supportCount: supportCount,
                                dynamicCount: wokenThisRound,
                                reasonCode: CollapseTraceReason.ConvexHullOverturnCollapse);
                        }
                    }
                }

                // 3.5) Tek ucu desteksiz kalan yatay duvar kutukleri, kirisler, doseme kalaslari, egimli cati kaplamalari & B.5a beton kiris geometrisi
                for (int ip = 0; ip < islandPieceCount; ip++)
                {
                    int i = islandPieces[ip];
                    if (visited[i] == 0) continue;
                    ref RigidStructurePiece p = ref pieces[i];
                    if (p.State != RigidTimberState.StaticAnchored) continue;

                    // B.5a (Q-B6): Yatay betonarme kiris SADECE GEOMETRI kontrolu (accumLoadKg BURADA KULLANILMAZ!)
                    // Rotasyonlu (localY = uzunluk) kirisler dahil 3 eksen uzerinden dunya boyutlari cozulur!
                    if (p.Kind == RigidTimberPieceKind.ConcreteElement && (p.Flags & 2) == 0 &&
                        !IsBareRebarMesh(i, pieceMaterialIds) &&
                        IsHorizontalConcreteBeamOrSlab(in p, out bool isSlabB5a, out Vector3 localLongC, out Vector3 axisWC, out float longHalfC, out float bBeamA, out float hBeamA) &&
                        !isSlabB5a)
                    {
                        bool isDesignedCant = (uint)i < (uint)pieceStructuralMetaFlags.Length &&
                                              (pieceStructuralMetaFlags[i] & (byte)PieceStructuralMetaFlags.IsDesignedCantilever) != 0;
                        float cantLim = isDesignedCant ? ConcreteCantileverLimitDesignedM : ConcreteCantileverLimitStandardM;
                        bool isThick = bBeamA >= 0.33f || hBeamA >= 0.40f || longHalfC * 2f >= 4.50f;
                        float spanLim = isThick ? ConcreteBeamSpanLimitThickM : ConcreteBeamSpanLimitStandardM;

                        int kSup = CollectSortedLowerSupportProjections(
                            i, in p, localLongC, longHalfC, pieces, bonds, visited, sortedProjScratch, pieceMaterialIds);
                        float leftCant = kSup > 0 ? MathF.Max(0f, sortedProjScratch[0] - (-longHalfC)) : longHalfC * 2f;
                        float rightCant = kSup > 0 ? MathF.Max(0f, longHalfC - sortedProjScratch[kSup - 1]) : longHalfC * 2f;
                        float maxCant = MathF.Max(leftCant, rightCant);
                        float maxGap = longHalfC * 2f;
                        if (kSup > 0)
                        {
                            maxGap = 0f;
                            for (int s = 0; s + 1 < kSup; s++)
                            {
                                float g = sortedProjScratch[s + 1] - sortedProjScratch[s];
                                if (g > maxGap) maxGap = g;
                            }
                        }
                        // Iki uctan mesnetli kanonik 6.40m beton/celik kirisler icin MaxConcreteSpanSegM=6.40m izni;
                        // tek uclu konsol (maxCant > cantLim) ve >6.45m acikliklar kesinlikle coker!
                        if (kSup >= 2 && maxCant <= cantLim && (bBeamA >= 0.23f || hBeamA >= 0.23f))
                        {
                            spanLim = ConcreteBeamSpanLimitThickM + 0.05f;
                        }
                        if (kSup == 0 || maxCant > cantLim || maxGap > spanLim)
                        {
                            Vector3 failDir = kSup == 0
                                ? Vector3.Zero
                                : ((sortedProjScratch[0] - (-longHalfC)) > (longHalfC - sortedProjScratch[kSup - 1]) ? -axisWC : axisWC);
                            BreakAllBondsForPieceFast(bonds, i);
                            WakePieceDynamic(ref p, failDir * 0.45f, currentTick, traceSink);
                            SetWarningFlag(outWarningFlags, i, WarningFlagImmediateCollapse);
                            wokenThisRound++;
                        }
                        continue;
                    }

                    bool isPlankOrSheathing = p.Kind == RigidTimberPieceKind.Plank || p.Kind == RigidTimberPieceKind.RoofSheathing;
                    if ((p.Flags & 2) != 0) continue;
                    if (!isPlankOrSheathing &&
                        p.Kind != RigidTimberPieceKind.Log &&
                        p.Kind != RigidTimberPieceKind.Beam &&
                        p.Kind != RigidTimberPieceKind.RidgeBeam)
                    {
                        continue;
                    }

                    bool isBoxShape = UniversalCollisionAndSupportSolver.IsBoxShape(in p);
                    float longAxisLenM = isBoxShape
                        ? MathF.Max(p.HalfExtents.X, p.HalfExtents.Z) * 2.0f
                        : p.LengthM;
                    float minTestableLenM = isPlankOrSheathing ? 0.95f : 2.0f;
                    if (longAxisLenM < minTestableLenM) continue;

                    Vector3 localLongAxis = isBoxShape
                        ? (p.HalfExtents.X >= p.HalfExtents.Z ? Vector3.UnitX : Vector3.UnitZ)
                        : Vector3.UnitY;
                    Vector3 axisW = Vector3.Transform(localLongAxis, p.Rotation);
                    float maxVerticalAxisY = isPlankOrSheathing ? 0.85f : 0.35f;
                    if (MathF.Abs(axisW.Y) > maxVerticalAxisY) continue;

                    float minSupportProj = float.MaxValue;
                    float maxSupportProj = float.MinValue;
                    float minIronNailProj = float.MaxValue;
                    float maxIronNailProj = float.MinValue;
                    int supportBondCount = 0;
                    int ironNailSupportCount = 0;
                    uint pid = p.PieceId;

                    for (int e = adjHead[i]; e >= 0; e = adjNext[e])
                    {
                        int b = adjBondIdx[e];
                        if (bonds[b].IsActive == 0 || bonds[b].IntactCornerCount() == 0) continue;
                        if (bonds[b].LoadRole != StructuralBondLoadRole.LoadBearingVerticalOrSeat) continue;

                        int otherIdx = adjTo[e];
                        Vector3 localCentroid = bonds[b].PieceA == pid
                            ? 0.25f * (bonds[b].LocalA0 + bonds[b].LocalA1 + bonds[b].LocalA2 + bonds[b].LocalA3)
                            : 0.25f * (bonds[b].LocalB0 + bonds[b].LocalB1 + bonds[b].LocalB2 + bonds[b].LocalB3);

                        if (otherIdx < 0 || pieces[otherIdx].State != RigidTimberState.StaticAnchored) continue;
                        ref readonly RigidStructurePiece other = ref pieces[otherIdx];
                        if (isPlankOrSheathing)
                        {
                            bool otherIsFrame = other.Kind == RigidTimberPieceKind.Post ||
                                                other.Kind == RigidTimberPieceKind.Beam ||
                                                other.Kind == RigidTimberPieceKind.Rafter ||
                                                other.Kind == RigidTimberPieceKind.TieBeam ||
                                                other.Kind == RigidTimberPieceKind.RidgeBeam ||
                                                other.Kind == RigidTimberPieceKind.Log ||
                                                other.Kind == RigidTimberPieceKind.ConcreteElement ||
                                                other.Kind == RigidTimberPieceKind.SteelHBeam;
                            if (!otherIsFrame && other.Position.Y > p.Position.Y + 0.04f) continue;
                        }
                        else
                        {
                            if (other.Kind != RigidTimberPieceKind.Post && other.Position.Y > p.Position.Y + 0.25f) continue;
                        }

                        float longProj = Vector3.Dot(localCentroid, localLongAxis);
                        if (longProj < minSupportProj) minSupportProj = longProj;
                        if (longProj > maxSupportProj) maxSupportProj = longProj;
                        supportBondCount++;

                        if (bonds[b].Joinery == TimberJoineryKind.IronNailed)
                        {
                            if (longProj < minIronNailProj) minIronNailProj = longProj;
                            if (longProj > maxIronNailProj) maxIronNailProj = longProj;
                            ironNailSupportCount++;
                        }
                    }

                    if (isPlankOrSheathing)
                    {
                        bool singleHalfOnly = supportBondCount == 0 ||
                                              minSupportProj > 0.10f * longAxisLenM ||
                                              maxSupportProj < -0.10f * longAxisLenM;
                        bool hasCantileverNailSpan = ironNailSupportCount >= 2 &&
                                                     (maxIronNailProj - minIronNailProj) >= 0.35f;
                        if (singleHalfOnly && !hasCantileverNailSpan)
                        {
                            Vector3 unsupportedDir = supportBondCount == 0
                                ? Vector3.Zero
                                : (minSupportProj > 0.10f * longAxisLenM ? -axisW : axisW);
                            BreakAllBondsForPieceFast(bonds, i);
                            WakePieceDynamic(ref p, unsupportedDir * 0.45f, currentTick, traceSink);
                            wokenThisRound++;
                        }
                    }
                    else if (supportBondCount > 0 && (minSupportProj > 0.15f * longAxisLenM || maxSupportProj < -0.15f * longAxisLenM))
                    {
                        Vector3 unsupportedDir = minSupportProj > 0.15f * longAxisLenM ? -axisW : axisW;
                        BreakAllBondsForPieceFast(bonds, i);
                        WakePieceDynamic(ref p, unsupportedDir * 0.45f, currentTick, traceSink);
                        wokenThisRound++;
                    }
                }

                // 4) Bagli kalan parcalarda yuk birikimi + Kiris sehimi + Kertiksiz kayma + Cati Outward Thrust + Sutun Broms testi
                // Kucuk kulube (<= 3.65m ve dusuk kar yuku): duvar kose gecme direnci itmeyi karsilar.
                // Buyuk aciklik (> 3.65m) veya kar yuku altinda TieBeam / destekli RidgeBeam yoksa disa itme duvarlara biner!
                bool requiresTieOrRidgeThrust = !hasRoofTieOrRidge && totalRoofMassKg > 1.0 && topWallSupportCount > 0 &&
                                                (roofSpanXZ > 3.65f || roofSnowLoadKgPerSqM >= 15.0f);
                double roofThrustPerSupportN = requiresTieOrRidgeThrust
                    ? ComputeRoofOutwardThrustN(totalRoofMassKg * WoodSpeciesPhysicsLut.GravityMps2) / topWallSupportCount
                    : 0.0;

                // Yukari -> Asagi yuk & disa itme birikimi
                for (int ip = 0; ip < islandPieceCount; ip++)
                {
                    int i = islandPieces[ip];
                    if (visited[i] == 0) continue;
                    ref readonly RigidStructurePiece p = ref pieces[i];
                    double pieceSnowKg = (roofSnowLoadKgPerSqM > 0.1f && (p.Kind == RigidTimberPieceKind.RoofSheathing || (p.Kind == RigidTimberPieceKind.Rafter && p.HalfExtents.X >= 0.40f)))
                        ? Math.Max(0.25, (p.HalfExtents.X * 2.0) * (p.HalfExtents.Z * 2.0)) * roofSnowLoadKgPerSqM
                        : 0.0;
                    accumLoadKg[i] += p.MassKg + pieceSnowKg;
                    accumLatN[i] += externalWindAccel * (float)(p.MassKg + pieceSnowKg);
                    if (roofThrustPerSupportN > 1.0 && p.Kind == RigidTimberPieceKind.Post)
                    {
                        Vector3 outDir = new Vector3(p.Position.X - roofCenterX, 0f, p.Position.Z - roofCenterZ);
                        float len = outDir.Length();
                        if (len > 0.05f)
                        {
                            accumLatN[i] += (outDir / len) * (float)roofThrustPerSupportN;
                        }
                    }
                }

                int[] downCount = _tlsDownSupportCount!;
                int[] topDownOrder = _tlsTopDownOrder!;
                for (int ip = 0; ip < islandPieceCount; ip++)
                {
                    int i = islandPieces[ip];
                    downCount[i] = 0;
                    topDownOrder[ip] = i;
                }

                for (int ib = 0; ib < islandBondCount; ib++)
                {
                    int b = islandBondIdx[ib];
                    ref readonly CornerBond4Interface bond = ref bonds[b];
                    if (bond.IsActive == 0 || bond.IntactCornerCount() == 0) continue;
                    if (bond.LoadRole != StructuralBondLoadRole.LoadBearingVerticalOrSeat) continue;
                    int idxA = islandBondIdxA[ib];
                    int idxB = islandBondIdxB[ib];
                    if (idxA < 0 || idxB < 0 || visited[idxA] == 0 || visited[idxB] == 0) continue;

                    if (TryResolveDownwardLoadPair(idxA, idxB, pieces, soilProfiles, out int upper, out _))
                    {
                        downCount[upper]++;
                    }
                }

                SortIndicesByPositionYDescending(topDownOrder, islandPieceCount, pieces);

                for (int ip = 0; ip < islandPieceCount; ip++)
                {
                    int upper = topDownOrder[ip];
                    if (visited[upper] == 0) continue;
                    int dc = downCount[upper];
                    if (dc <= 0) continue;

                    double factor = dc <= 1 ? 1.0 : (1.0 / dc);
                    for (int e = adjHead[upper]; e >= 0; e = adjNext[e])
                    {
                        int b = adjBondIdx[e];
                        ref readonly CornerBond4Interface bond = ref bonds[b];
                        if (bond.IsActive == 0 || bond.IntactCornerCount() == 0) continue;
                        if (bond.LoadRole != StructuralBondLoadRole.LoadBearingVerticalOrSeat) continue;

                        int nb = adjTo[e];
                        if (nb < 0 || visited[nb] == 0) continue;
                        if (TryResolveDownwardLoadPair(upper, nb, pieces, soilProfiles, out int resolvedUpper, out int lower) &&
                            resolvedUpper == upper)
                        {
                            accumLoadKg[lower] += accumLoadKg[upper] * factor;
                            accumLatN[lower] += accumLatN[upper] * (float)factor;
                        }
                    }
                }

                for (int ib = 0; ib < islandBondCount; ib++)
                {
                    int b = islandBondIdx[ib];
                    ref CornerBond4Interface bond = ref bonds[b];
                    if (bond.IsActive == 0 || bond.IntactCornerCount() == 0) continue;
                    if (bond.LoadRole != StructuralBondLoadRole.LoadBearingVerticalOrSeat) continue;
                    if (bond.Joinery != TimberJoineryKind.FrictionOnly) continue;

                    int idxA = islandBondIdxA[ib];
                    int idxB = islandBondIdxB[ib];
                    if (idxA < 0 || idxB < 0 || visited[idxA] == 0 || visited[idxB] == 0) continue;

                    bool postRootA = IsGroundAnchoredFoundationPostFast(in pieces[idxA], idxA, soilProfiles);
                    bool postRootB = IsGroundAnchoredFoundationPostFast(in pieces[idxB], idxB, soilProfiles);
                    int upper = postRootA && !postRootB
                        ? idxB
                        : (postRootB && !postRootA
                            ? idxA
                            : (pieces[idxA].Position.Y >= pieces[idxB].Position.Y ? idxA : idxB));
                    // Kertiksiz (FrictionOnly) baglantida yanal kuvvet > mu * N ise kayip dagilir!
                    JoineryStrengthSpec jSpec = ReducedAemBondEvaluator.GetJoinerySpec(TimberJoineryKind.FrictionOnly);
                    float normalN = (float)(accumLoadKg[upper] * WoodSpeciesPhysicsLut.GravityMps2);
                    float lateralN = new Vector2(accumLatN[upper].X, accumLatN[upper].Z).Length();
                    if (lateralN > jSpec.EffectiveFrictionMu * normalN + 15f)
                    {
                        bond.CornerBrokenMask = 0x0F;
                        bond.IsActive = 0;
                        WakePieceDynamic(ref pieces[upper], new Vector3(accumLatN[upper].X, 0f, accumLatN[upper].Z), currentTick, traceSink);
                        wokenThisRound++;
                    }
                }

                // Kiris egilme/sehim & kirilma kontrolu + Gomulu sutun Broms/Winkler kontrolu
                for (int ip = 0; ip < islandPieceCount; ip++)
                {
                    int i = islandPieces[ip];
                    if (visited[i] == 0) continue;
                    ref RigidStructurePiece p = ref pieces[i];
                    if (p.State != RigidTimberState.StaticAnchored) continue;

                    if ((p.Flags & 2) == 0 &&
                        p.Kind is RigidTimberPieceKind.Beam or RigidTimberPieceKind.Plank or RigidTimberPieceKind.Rafter or RigidTimberPieceKind.RoofSheathing)
                    {
                        bool isVerticalJamb = p.Kind == RigidTimberPieceKind.Beam &&
                                              !UniversalCollisionAndSupportSolver.IsBoxShape(in p) &&
                                              MathF.Abs(Vector3.Transform(Vector3.UnitY, p.Rotation).Y) > 0.80f;
                        if (isVerticalJamb) continue;
                        double wDistNPerM = (p.MassKg * WoodSpeciesPhysicsLut.GravityMps2) / Math.Max(0.5, p.LengthM);
                        double extraCenterN = Math.Max(0.0, (accumLoadKg[i] - p.MassKg) * WoodSpeciesPhysicsLut.GravityMps2);
                        double mMax = (wDistNPerM * p.LengthM * p.LengthM) / 8.0 + (extraCenterN * p.LengthM) / 4.0;
                        // RoofSheathing gercek ince kalastir (sadece mertek araligini tasir, genislik carpanini abartmaz!).
                        double panelWidthFactor = 1.0;
                        if (p.Kind != RigidTimberPieceKind.RoofSheathing &&
                            (p.HalfExtents.X > p.DiameterM * 0.65f || p.HalfExtents.Z > p.DiameterM * 0.65f))
                        {
                            double panelW = Math.Max(p.HalfExtents.X * 2.0, p.HalfExtents.Z * 2.0);
                            panelWidthFactor = Math.Max(1.0, (panelW / Math.Max(0.15, p.DiameterM)) * 1.4);
                        }
                        double mYield = WoodSpeciesPhysicsLut.ComputeYieldMomentNm(p.Species, p.DiameterM) * panelWidthFactor;
                        double sag = ComputeBeamMidpointSagMeters(p.Species, p.LengthM, p.DiameterM, wDistNPerM, extraCenterN);

                        p.VisualSagMeters = (float)Math.Clamp(sag * 25.0, 0.0, 0.18); // Gozle gorulur elastik sehim
                        if (mMax >= mYield)
                        {
                            p.Damage01 = 1.0f;
                            BreakAllBondsForPieceFast(bonds, i);
                            WakePieceDynamic(ref p, Vector3.Zero, currentTick, traceSink);
                            wokenThisRound++;
                        }
                    }
                    else if (p.Kind == RigidTimberPieceKind.Post)
                    {
                        int soilIdx = FindSoilProfileFast(soilProfiles, i, p.PieceId);
                        if (soilIdx >= 0)
                        {
                            Vector3 lat = accumLatN[i];
                            if (roofThrustPerSupportN > 1.0)
                            {
                                // Cati disa itmesi: gergi kirisi yoksa sutunu disa iter!
                                lat.X += (float)roofThrustPerSupportN;
                            }

                            SoilEmbedDecision dec = SoilEmbedmentEvaluator.EvaluatePostStability(
                                ref p,
                                ref soilProfiles[soilIdx],
                                topLoadKg: (float)Math.Max(0.0, accumLoadKg[i] - p.MassKg),
                                lateralForceWorldN: lat,
                                lateralHeightAboveGroundM: MathF.Max(1.0f, p.LengthM - soilProfiles[soilIdx].EmbedDepthM),
                                topLoadEccentricityXZ: Vector2.Zero,
                                currentTick: currentTick,
                                traceSink: traceSink);

                            if (dec == SoilEmbedDecision.GeotechnicalOverturn || dec == SoilEmbedDecision.WoodShaftFracture)
                            {
                                Vector3 tiltDir = new Vector3(soilProfiles[soilIdx].OverturnDirX, 0f, soilProfiles[soilIdx].OverturnDirZ);
                                BreakAllBondsForPieceFast(bonds, i);
                                WakePieceDynamic(ref p, tiltDir, currentTick, traceSink);
                                wokenThisRound++;
                            }
                        }
                    }
                    else if (p.Kind == RigidTimberPieceKind.ConcreteElement && (p.Flags & 2) == 0 &&
                             !IsBareRebarMesh(i, pieceMaterialIds) &&
                             IsHorizontalConcreteBeamOrSlab(in p, out bool isSlabElem, out Vector3 localLongC, out Vector3 axisWC, out float longHalf, out float beamWidthM, out float beamHeightM))
                    {
                        ConcreteMixKind mix = (uint)i < (uint)pieceConcreteMixKinds.Length && pieceConcreteMixKinds[i] != 0
                            ? (ConcreteMixKind)pieceConcreteMixKinds[i]
                            : ConcreteMixKind.StructuralC25; // eski kayit fallback: 30 MPa
                        if (mix == ConcreteMixKind.Grobeton)
                        {
                            SetWarningFlag(outWarningFlags, i, WarningFlagLevelingBedOnly);
                        }
                        float cure01 = ResolvePieceCureRatio(i, pieceCureRatios01);
                        bool isDesignedCant = (uint)i < (uint)pieceStructuralMetaFlags.Length &&
                                              (pieceStructuralMetaFlags[i] & (byte)PieceStructuralMetaFlags.IsDesignedCantilever) != 0;
                        float cantLim = isDesignedCant ? ConcreteCantileverLimitDesignedM : ConcreteCantileverLimitStandardM;

                        if (!isSlabElem)
                        {
                            // B.5b (Q-B5 / Q-B14): Gercek beton karisim dayanimi, aciklik/konsol momenti, tekil uc yuku, terazi dengesi & dikme sokumu
                            bool isThick = beamWidthM >= 0.33f || beamHeightM >= 0.40f || longHalf * 2f >= 4.50f || p.Kind == RigidTimberPieceKind.SteelHBeam;
                            float bM = isThick ? 0.35f : 0.28f;
                            float hM = isThick ? 0.45f : 0.28f;
                            double mRdEff = ComputeConcreteFlexuralCapacityNm(mix, bM, hM, cure01, isDesignedCant);

                            float longLen = MathF.Max(0.25f, longHalf * 2f);
                            int kSup = CollectSortedLowerSupportProjections(
                                i, in p, localLongC, longHalf, pieces, bonds, visited, sortedProjScratch, pieceMaterialIds);
                            float leftCant = kSup > 0 ? MathF.Max(0f, sortedProjScratch[0] + longHalf) : longLen;
                            float rightCant = kSup > 0 ? MathF.Max(0f, longHalf - sortedProjScratch[kSup - 1]) : longLen;
                            float maxCant = MathF.Max(leftCant, rightCant);
                            float supSpan = kSup >= 2 ? (sortedProjScratch[kSup - 1] - sortedProjScratch[0]) : 0f;
                            float maxGap = 0f;
                            for (int s = 0; s + 1 < kSup; s++)
                            {
                                float g = sortedProjScratch[s + 1] - sortedProjScratch[s];
                                if (g > maxGap) maxGap = g;
                            }

                            bool hasShoringProp = HasActiveTemporaryPropOrFormwork(i, pieces, bonds, pieceRoles, pieceTempFlags);
                            double wNPerM = (accumLoadKg[i] * WoodSpeciesPhysicsLut.GravityMps2) / longLen;
                            double mEdSpan = (wNPerM * maxGap * maxGap) / 8.0;

                            // Konsol ucundaki tekil yuk (F_tip * L_c) ve terazi dengesi (k == 1 || supSpan <= 0.60m)
                            double fTipMomentNm = 0.0;
                            bool isBalanceCase = kSup == 1 || (kSup >= 2 && supSpan <= 0.60f);
                            float pivot = kSup > 0 ? 0.5f * (sortedProjScratch[0] + sortedProjScratch[kSup - 1]) : 0f;
                            double leftMoment = 0.0, rightMoment = 0.0;
                            if (isBalanceCase)
                            {
                                float leftLen = Math.Clamp(pivot + longHalf, 0f, longLen);
                                float rightLen = longLen - leftLen;
                                leftMoment += (p.MassKg * (leftLen / longLen)) * WoodSpeciesPhysicsLut.GravityMps2 * (leftLen * 0.5f);
                                rightMoment += (p.MassKg * (rightLen / longLen)) * WoodSpeciesPhysicsLut.GravityMps2 * (rightLen * 0.5f);
                            }

                            int[] adjH = _tlsAdjHead!;
                            int[] adjN = _tlsAdjNext!;
                            int[] adjT = _tlsAdjTo!;
                            int[] adjB = _tlsAdjBondIdx!;
                            uint selfPid = p.PieceId;
                            for (int e = adjH[i]; e >= 0; e = adjN[e])
                            {
                                int b = adjB[e];
                                if (bonds[b].IsActive == 0 || bonds[b].IntactCornerCount() == 0) continue;
                                if (bonds[b].LoadRole != StructuralBondLoadRole.LoadBearingVerticalOrSeat) continue;
                                int otherIdx = adjT[e];
                                if (otherIdx < 0 || visited[otherIdx] == 0 || pieces[otherIdx].State != RigidTimberState.StaticAnchored) continue;
                                if (pieces[otherIdx].Position.Y <= p.Position.Y + 0.05f) continue;

                                Vector3 localCent = bonds[b].PieceA == selfPid
                                    ? 0.25f * (bonds[b].LocalA0 + bonds[b].LocalA1 + bonds[b].LocalA2 + bonds[b].LocalA3)
                                    : 0.25f * (bonds[b].LocalB0 + bonds[b].LocalB1 + bonds[b].LocalB2 + bonds[b].LocalB3);
                                float u = Math.Clamp(Vector3.Dot(localCent, localLongC), -longHalf, longHalf);
                                double otherForceN = Math.Max(0.0, accumLoadKg[otherIdx]) * WoodSpeciesPhysicsLut.GravityMps2 * 0.5;
                                if (kSup > 0)
                                {
                                    if (u < sortedProjScratch[0])
                                        fTipMomentNm += otherForceN * (sortedProjScratch[0] - u);
                                    else if (u > sortedProjScratch[kSup - 1])
                                        fTipMomentNm += otherForceN * (u - sortedProjScratch[kSup - 1]);
                                }
                                if (isBalanceCase)
                                {
                                    float arm = MathF.Abs(u - pivot);
                                    if (u < pivot) leftMoment += otherForceN * arm;
                                    else rightMoment += otherForceN * arm;
                                }
                            }

                            double mEdCant = (wNPerM * maxCant * maxCant) * 0.5 + fTipMomentNm;
                            double mEdMax = Math.Max(mEdSpan, mEdCant);
                            double dM = Math.Abs(leftMoment - rightMoment);

                            if (kSup == 0 || (maxCant > cantLim && !hasShoringProp) || mEdMax > mRdEff || (isBalanceCase && dM > ConcreteBalanceDiffRatioLimit * mRdEff))
                            {
                                Vector3 failDir = (isBalanceCase && leftMoment > rightMoment) ? -axisWC : axisWC;
                                p.Damage01 = 1.0f;
                                BreakAllBondsForPieceFast(bonds, i);
                                WakePieceDynamic(ref p, failDir * 0.55f, currentTick, traceSink);
                                SetWarningFlag(outWarningFlags, i, WarningFlagImmediateCollapse);
                                wokenThisRound++;
                            }
                            else if (!hasShoringProp && cure01 < ConcreteEarlyStripCollapseCure && mix != ConcreteMixKind.Grobeton)
                            {
                                // Q-B14: WarningCrack beklemeden aninda cokme!
                                p.Damage01 = 1.0f;
                                BreakAllBondsForPieceFast(bonds, i);
                                WakePieceDynamic(ref p, Vector3.Zero, currentTick, traceSink);
                                SetWarningFlag(outWarningFlags, i, WarningFlagImmediateCollapse);
                                wokenThisRound++;
                            }
                            else if (mEdMax >= ConcreteFlexWarnRatio * mRdEff || (!hasShoringProp && cure01 < ConcreteWarningCureThreshold))
                            {
                                // Diegetic uyari bayragi (ekran yazisi YOK!) — 1.50s gerilme sayaci
                                SetWarningFlag(outWarningFlags, i, WarningFlagStrainCrack);
                            }
                        }
                        else
                        {
                            // B.6 (Q-B6): Iki eksenli doseme plagi + 3-koseli L-kose diyagonal konsol kontrolu + erken dikme sokumu
                            bool hasShoringPropSlab = HasActiveTemporaryPropOrFormwork(i, pieces, bonds, pieceRoles, pieceTempFlags);
                            if (!hasShoringPropSlab && cure01 < ConcreteEarlyStripCollapseCure && mix != ConcreteMixKind.Grobeton)
                            {
                                // Q-B14: Kur < %45 ve dikmesiz taze beton doseme WarningCrack beklemeden aninda coker!
                                p.Damage01 = 1.0f;
                                BreakAllBondsForPieceFast(bonds, i);
                                WakePieceDynamic(ref p, Vector3.Zero, currentTick, traceSink);
                                SetWarningFlag(outWarningFlags, i, WarningFlagImmediateCollapse);
                                wokenThisRound++;
                                continue;
                            }

                            float slabH = MathF.Max(0.08f, p.HalfExtents.Y * 2f);
                            float slabSpanLim = slabH >= 0.24f ? ConcreteBeamSpanLimitThickM : ConcreteBeamSpanLimitStandardM;
                            double mRdSlabEff = ComputeConcreteFlexuralCapacityNm(mix, 1.0f, slabH, cure01, isDesignedCant);
                            float halfX = MathF.Max(0.25f, p.HalfExtents.X);
                            float halfZ = MathF.Max(0.25f, p.HalfExtents.Z);
                            float lenX = halfX * 2f;
                            float lenZ = halfZ * 2f;

                            CollectSlabSupportsBiaxial(
                                i, in p, pieces, bonds, visited, slabProjX, slabProjZ, slabSupPts,
                                out int kX, out int kZ, out int supPtsCount, pieceMaterialIds);

                            float leftCantX = kX > 0 ? MathF.Max(0f, slabProjX[0] + halfX) : lenX;
                            float rightCantX = kX > 0 ? MathF.Max(0f, halfX - slabProjX[kX - 1]) : lenX;
                            float maxCantX = MathF.Max(leftCantX, rightCantX);
                            float maxGapX = ComputeMaxGap(slabProjX, kX);

                            float leftCantZ = kZ > 0 ? MathF.Max(0f, slabProjZ[0] + halfZ) : lenZ;
                            float rightCantZ = kZ > 0 ? MathF.Max(0f, halfZ - slabProjZ[kZ - 1]) : lenZ;
                            float maxCantZ = MathF.Max(leftCantZ, rightCantZ);
                            float maxGapZ = ComputeMaxGap(slabProjZ, kZ);

                            double areaM2 = Math.Max(0.25, lenX * lenZ);
                            double qNPerM2 = (accumLoadKg[i] * WoodSpeciesPhysicsLut.GravityMps2) / areaM2;
                            double mEdSpanX = (qNPerM2 * maxGapX * maxGapX) / 8.0;
                            double mEdSpanZ = (qNPerM2 * maxGapZ * maxGapZ) / 8.0;
                            double mEdCantX = (qNPerM2 * maxCantX * maxCantX) * 0.5;
                            double mEdCantZ = (qNPerM2 * maxCantZ * maxCantZ) * 0.5;

                            bool isSupBothEndsX = kX >= 2 && leftCantX <= cantLim && rightCantX <= cantLim;
                            bool isSupBothEndsZ = kZ >= 2 && leftCantZ <= cantLim && rightCantZ <= cantLim;
                            bool oneWayXOk = isSupBothEndsX && maxGapX <= slabSpanLim && mEdSpanX <= mRdSlabEff;
                            bool oneWayZOk = isSupBothEndsZ && maxGapZ <= slabSpanLim && mEdSpanZ <= mRdSlabEff;

                            bool lCornerDiagFail = false;
                            if (supPtsCount >= 3 && ComputeConvexHull2D(slabSupPts, supPtsCount, slabHull) == 3)
                            {
                                slabCorners[0] = new Vector2(-halfX, -halfZ);
                                slabCorners[1] = new Vector2(halfX, -halfZ);
                                slabCorners[2] = new Vector2(halfX, halfZ);
                                slabCorners[3] = new Vector2(-halfX, halfZ);
                                float freeDiagM = ComputeMaxCornerOutsideDistance2D(slabCorners, slabHull, 3);
                                if (freeDiagM > cantLim)
                                {
                                    lCornerDiagFail = true;
                                }
                            }

                            // Faz S4 (HATA-3): Tek eksen dolu gorunse bile karsi eksende > cantLim acik on-cephe konsolu varsa
                            // (or. on kolonlar kirilinca z=-3.20m -> 3.40m acik konsol) OR kisa-devresi plakayi kurtaramaz!
                            bool severeUnbracedCantilever =
                                (kX == 0 || kZ == 0) ||
                                (maxCantX > cantLim && mEdCantX > mRdSlabEff * 0.50) ||
                                (maxCantZ > cantLim && mEdCantZ > mRdSlabEff * 0.50) ||
                                maxCantX > cantLim * 1.35f ||
                                maxCantZ > cantLim * 1.35f;

                            if ((kX == 0 && kZ == 0) || lCornerDiagFail || severeUnbracedCantilever)
                            {
                                p.Damage01 = 1.0f;
                                BreakAllBondsForPieceFast(bonds, i);
                                WakePieceDynamic(ref p, Vector3.Zero, currentTick, traceSink);
                                SetWarningFlag(outWarningFlags, i, WarningFlagImmediateCollapse);
                                wokenThisRound++;
                            }
                            else if (!(oneWayXOk || oneWayZOk))
                            {
                                if (maxCantX > cantLim || maxCantZ > cantLim || mEdCantX > mRdSlabEff || mEdCantZ > mRdSlabEff)
                                {
                                    p.Damage01 = 1.0f;
                                    BreakAllBondsForPieceFast(bonds, i);
                                    WakePieceDynamic(ref p, Vector3.Zero, currentTick, traceSink);
                                    SetWarningFlag(outWarningFlags, i, WarningFlagImmediateCollapse);
                                    wokenThisRound++;
                                }
                                else if (Math.Max(mEdCantX, mEdCantZ) >= ConcreteFlexWarnRatio * mRdSlabEff)
                                {
                                    SetWarningFlag(outWarningFlags, i, WarningFlagStrainCrack);
                                }
                            }
                        }
                    }
                    else if (IsNonTimberMasonryEvaluationTarget(in p, i, pieceRoles))
                    {
                        byte matId = ResolvePieceMaterialId(in p, i, pieceMaterialIds);
                        StructuralElementRole role = ResolvePieceRole(in p, i, pieceRoles);
                        MortarType mortar = ResolvePieceMortarType(in p, i, pieceMortarTypes, bonds);
                        float cure01 = ResolvePieceCureRatio(i, pieceCureRatios01);
                        byte tFlags = (uint)i < (uint)pieceTempFlags.Length ? pieceTempFlags[i] : (byte)0;
                        bool isGrounded = (p.Flags & 2) != 0;
                        bool isCompacted = (tFlags & (byte)TemporarySupportFlags.IsCompactedOrCured) != 0 || cure01 >= 1.0f;

                        float bearingAreaM2 = MathF.Max(
                            0.02f,
                            MathF.Max(p.HalfExtents.X, p.DiameterM * 0.5f) *
                            MathF.Max(p.HalfExtents.Z, p.DiameterM * 0.5f) * 4.0f);
                        float accumLoadN = (float)(accumLoadKg[i] * WoodSpeciesPhysicsLut.GravityMps2);

                        ComputeMasonryNeighborhoodContext(
                            i,
                            pieces,
                            bonds,
                            accumLoadKg,
                            islandPieces,
                            islandPieceCount,
                            pieceMaterialIds,
                            pieceRoles,
                            pieceMortarTypes,
                            pieceCureRatios01,
                            pieceTempFlags,
                            out bool hasLintelOrArchSupport,
                            out bool hasCenteringOrFormwork,
                            out bool hasKeystoneLocked,
                            out int stackedUncuredCourses,
                            out float clearSpanM,
                            out float archTotalLoadN,
                            out float archSpanM,
                            out float archRiseM,
                            out float availableAbutmentCapN,
                            out bool isRunningBondStaggered);

                        float lateralShearN = new Vector2(accumLatN[i].X, accumLatN[i].Z).Length();
                        MasonryStabilityOutcome mOutcome = EvaluateMasonryPieceStability(
                            role,
                            matId,
                            mortar,
                            cure01,
                            isGrounded,
                            accumLoadN,
                            bearingAreaM2,
                            clearSpanM,
                            hasLintelOrArchSupport,
                            hasCenteringOrFormwork,
                            hasKeystoneLocked,
                            stackedUncuredCourses,
                            isCompacted,
                            archTotalLoadN,
                            archSpanM,
                            archRiseM,
                            availableAbutmentCapN,
                            isRunningBondStaggered,
                            lateralShearN);

                        if (mOutcome != MasonryStabilityOutcome.Valid)
                        {
                            p.Damage01 = 1.0f;
                            Vector3 kickDir = mOutcome == MasonryStabilityOutcome.ArchLateralThrust
                                ? (lateralShearN > 1f
                                    ? Vector3.Normalize(new Vector3(accumLatN[i].X, 0f, accumLatN[i].Z))
                                    : ComputeArchOutwardKickDirXZ(in p, pieces, i, islandPieces, islandPieceCount))
                                : Vector3.Zero;
                            BreakAllBondsForPieceFast(bonds, i);
                            WakePieceDynamic(ref p, kickDir, currentTick, traceSink);
                            wokenThisRound++;
                        }
                    }
                }

                totalWoken += wokenThisRound;
                if (wokenThisRound == 0)
                {
                    break;
                }
            }

            // 4.5) Son Dogrulama: StaticAnchored kalan her Plank / RoofSheathing / SteelDeck en az bir aktif StaticAnchored
            //      LoadBearingVerticalOrSeat alt destek hedefine bagli olmalidir; aksi halde aninda DynamicActive uyanir!
            for (int ip = 0; ip < islandPieceCount; ip++)
            {
                int i = islandPieces[ip];
                ref RigidStructurePiece p = ref pieces[i];
                if (p.State != RigidTimberState.StaticAnchored) continue;
                if (p.Kind != RigidTimberPieceKind.Plank &&
                    p.Kind != RigidTimberPieceKind.RoofSheathing &&
                    p.Kind != RigidTimberPieceKind.SteelDeck) continue;

                bool hasValidSupportTarget = false;
                for (int e = adjHead[i]; e >= 0; e = adjNext[e])
                {
                    ref readonly CornerBond4Interface bond = ref bonds[adjBondIdx[e]];
                    if (bond.IsActive == 0 || bond.IntactCornerCount() == 0) continue;
                    if (bond.LoadRole != StructuralBondLoadRole.LoadBearingVerticalOrSeat) continue;

                    int otherIdx = adjTo[e];
                    if (otherIdx >= 0 && pieces[otherIdx].State == RigidTimberState.StaticAnchored)
                    {
                        hasValidSupportTarget = true;
                        break;
                    }
                }

                if (!hasValidSupportTarget)
                {
                    BreakAllBondsForPieceFast(bonds, i);
                    WakePieceDynamic(ref p, Vector3.Zero, currentTick, traceSink);
                    totalWoken++;
                }
            }

            // 5) RestingUnfastened parcalar asla Ground-Anchor BFS ile zemine baglanmaz;
            //    altlarindaki tasiyici kiris/mertek kirilir veya uyanirsa onlar da DynamicActive uyanir!
            for (int ip = 0; ip < islandPieceCount; ip++)
            {
                int i = islandPieces[ip];
                ref RigidStructurePiece p = ref pieces[i];
                if (p.State != RigidTimberState.RestingUnfastened) continue;
                bool isPlankOrSheathing = p.Kind == RigidTimberPieceKind.Plank ||
                                          p.Kind == RigidTimberPieceKind.RoofSheathing ||
                                          p.Kind == RigidTimberPieceKind.SteelDeck;
                if (!isPlankOrSheathing && (p.Flags & 2) != 0) continue;
                if (HasActiveIntactBondFast(bonds, i)) continue;

                UniversalCollisionAndSupportSolver.CollectObbSupportContacts(
                    in p, pieces, i, soilSampler: null, out ContactManifold4 manifold);
                UnfastenedStabilityResult stab = UniversalCollisionAndSupportSolver.EvaluateUnfastenedStability(
                    p.Position, p.MassKg, in manifold, p.EffectiveFrictionMu);
                if (stab.Outcome != UnfastenedOutcome.RestingStable)
                {
                    Vector3 kickDir = stab.Outcome == UnfastenedOutcome.SlideDownSlope
                        ? stab.DownhillDirectionWorld
                        : Vector3.Zero;
                    WakePieceDynamic(ref p, kickDir, currentTick, traceSink);
                    totalWoken++;
                }
            }

            if (traceSink != null && traceSink.IsEnabled)
            {
                var ev = new RigidPhysicsTraceEvent
                {
                    Tick = currentTick,
                    PieceId = 0,
                    IslandId = islandId,
                    EventKind = RigidTimberTraceEventKind.StaticSolved,
                    State = totalWoken > 0 ? RigidTimberState.DynamicActive : RigidTimberState.StaticAnchored,
                    DriveMomentNm = totalWoken
                };
                traceSink.Record(in ev, "TimberStaticEquilibriumSolver.EvaluateDirtyIsland");
            }

            return totalWoken;
        }

        private static void WakePieceDynamic(
            ref RigidStructurePiece p,
            Vector3 overturnDirXZ,
            long currentTick,
            IRigidPhysicsTraceSink? traceSink)
        {
            p.State = RigidTimberState.DynamicActive;
            p.InvMass = 1.0f / MathF.Max(1.0f, p.MassKg);
            p.SleepTimerSec = 0f;

            if (overturnDirXZ.LengthSquared() > 1e-4f)
            {
                Vector3 u = Vector3.Normalize(new Vector3(overturnDirXZ.X, 0f, overturnDirXZ.Z));
                // u yonune devrilme ekseni: Y x u
                Vector3 rotAxis = Vector3.Cross(Vector3.UnitY, u);
                if (rotAxis.LengthSquared() > 1e-4f)
                {
                    p.AngularVelocity += Vector3.Normalize(rotAxis) * OverturnKickAngularSpeedRadPerSec;
                }
                p.LinearVelocity += u * 0.45f;
            }

            if (traceSink != null && traceSink.IsEnabled)
            {
                var ev = new RigidPhysicsTraceEvent
                {
                    Tick = currentTick,
                    PieceId = p.PieceId,
                    IslandId = p.IslandId,
                    EventKind = RigidTimberTraceEventKind.IslandWakeDynamic,
                    State = RigidTimberState.DynamicActive,
                    DirX = overturnDirXZ.X,
                    DirY = overturnDirXZ.Y,
                    DirZ = overturnDirXZ.Z
                };
                traceSink.Record(in ev, "TimberStaticEquilibriumSolver.WakePieceDynamic");
            }
        }

        public static void BreakAllBondsForPiece(Span<CornerBond4Interface> bonds, uint pieceId)
        {
            for (int i = 0; i < bonds.Length; i++)
            {
                if (bonds[i].PieceA == pieceId || bonds[i].PieceB == pieceId)
                {
                    bonds[i].CornerBrokenMask = 0x0F;
                    bonds[i].IsActive = 0;
                }
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool HasActiveIntactBond(ReadOnlySpan<CornerBond4Interface> bonds, uint pieceId)
        {
            for (int i = 0; i < bonds.Length; i++)
            {
                if (bonds[i].IsActive == 0 || bonds[i].IntactCornerCount() == 0) continue;
                if (bonds[i].PieceA == pieceId || bonds[i].PieceB == pieceId) return true;
            }
            return false;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static int FindPieceIndex(Span<RigidStructurePiece> pieces, uint pieceId)
        {
            for (int i = 0; i < pieces.Length; i++)
            {
                if (pieces[i].PieceId == pieceId) return i;
            }
            return -1;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool IsGroundAnchoredFoundationPost(in RigidStructurePiece p, Span<SoilEmbedProfile> soilProfiles)
        {
            if (p.Kind != RigidTimberPieceKind.Post) return false;
            if ((p.Flags & 2) != 0) return true;
            int soilIdx = FindSoilProfileIndex(soilProfiles, p.PieceId);
            if (soilIdx < 0) return false;
            SoilEmbedDecision dec = soilProfiles[soilIdx].LastDecision;
            return soilProfiles[soilIdx].EmbedDepthM > 0.08f &&
                   dec != SoilEmbedDecision.GeotechnicalOverturn &&
                   dec != SoilEmbedDecision.WoodShaftFracture;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static int FindSoilProfileIndex(Span<SoilEmbedProfile> profiles, uint pieceId)
        {
            for (int i = 0; i < profiles.Length; i++)
            {
                if (profiles[i].PieceId == pieceId) return i;
            }
            return -1;
        }

        private static Vector2 ClosestPointOnSegment2D(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float lenSq = ab.LengthSquared();
            if (lenSq < 1e-6f) return a;
            float t = Math.Clamp(Vector2.Dot(p - a, ab) / lenSq, 0f, 1f);
            return a + ab * t;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static float Cross2D(Vector2 o, Vector2 a, Vector2 b) =>
            (a.X - o.X) * (b.Y - o.Y) - (a.Y - o.Y) * (b.X - o.X);

        private static void AddSupportPointCompressed(Span<Vector2> pts, Span<Vector2> hullScratch, ref int count, Vector2 p)
        {
            if (count >= pts.Length)
            {
                int compressed = ComputeConvexHull2D(pts, count, hullScratch);
                if (compressed < pts.Length)
                {
                    hullScratch.Slice(0, compressed).CopyTo(pts);
                    count = compressed;
                }
                else
                {
                    // Q-B11: 128 ekstrem noktada bile 4 ana yon ucunu (minX, maxX, minZ, maxZ) koru!
                    int minXIdx = 0, maxXIdx = 0, minZIdx = 0, maxZIdx = 0;
                    for (int i = 1; i < count; i++)
                    {
                        if (pts[i].X < pts[minXIdx].X) minXIdx = i;
                        if (pts[i].X > pts[maxXIdx].X) maxXIdx = i;
                        if (pts[i].Y < pts[minZIdx].Y) minZIdx = i;
                        if (pts[i].Y > pts[maxZIdx].Y) maxZIdx = i;
                    }
                    bool expandsBox = p.X < pts[minXIdx].X || p.X > pts[maxXIdx].X ||
                                      p.Y < pts[minZIdx].Y || p.Y > pts[maxZIdx].Y;
                    if (!expandsBox) return;

                    for (int i = 0; i < count; i++)
                    {
                        if (i == minXIdx || i == maxXIdx || i == minZIdx || i == maxZIdx) continue;
                        pts[i] = p;
                        break;
                    }
                    return;
                }
            }
            pts[count++] = p;
        }

        /// <summary>
        /// 0-GC Andrew's Monotone Chain 2D Convex Hull (CCW). Kollinear noktalari eler.
        /// </summary>
        private static int ComputeConvexHull2D(Span<Vector2> pts, int count, Span<Vector2> hull)
        {
            if (count <= 0 || hull.Length == 0) return 0;
            if (count == 1)
            {
                hull[0] = pts[0];
                return 1;
            }

            // Lexicographic insertion sort (X, then Y) - 0-GC
            for (int i = 1; i < count; i++)
            {
                Vector2 key = pts[i];
                int j = i - 1;
                while (j >= 0 && (pts[j].X > key.X || (pts[j].X == key.X && pts[j].Y > key.Y)))
                {
                    pts[j + 1] = pts[j];
                    j--;
                }
                pts[j + 1] = key;
            }

            // Deduplicate near-identical points in-place
            int unique = 1;
            for (int i = 1; i < count; i++)
            {
                if (Vector2.DistanceSquared(pts[i], pts[unique - 1]) > 1e-6f)
                {
                    pts[unique++] = pts[i];
                }
            }

            if (unique <= 2)
            {
                int copyLen = Math.Min(unique, hull.Length);
                for (int i = 0; i < copyLen; i++) hull[i] = pts[i];
                return copyLen;
            }

            int k = 0;
            for (int i = 0; i < unique; i++)
            {
                while (k >= 2 && Cross2D(hull[k - 2], hull[k - 1], pts[i]) <= 1e-5f)
                {
                    k--;
                }
                if (k >= hull.Length) break;
                hull[k++] = pts[i];
            }

            int lowerSize = k + 1;
            for (int i = unique - 2; i >= 0; i--)
            {
                while (k >= lowerSize && Cross2D(hull[k - 2], hull[k - 1], pts[i]) <= 1e-5f)
                {
                    k--;
                }
                if (k >= hull.Length) break;
                hull[k++] = pts[i];
            }

            return Math.Max(1, k - 1);
        }

        private static Vector2 ClosestPointOnTriangle2D(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            // Barycentric ic bolge kontrolu
            Vector2 v0 = c - a, v1 = b - a, v2 = p - a;
            float dot00 = Vector2.Dot(v0, v0);
            float dot01 = Vector2.Dot(v0, v1);
            float dot02 = Vector2.Dot(v0, v2);
            float dot11 = Vector2.Dot(v1, v1);
            float dot12 = Vector2.Dot(v1, v2);
            float denom = dot00 * dot11 - dot01 * dot01;
            if (MathF.Abs(denom) > 1e-6f)
            {
                float inv = 1f / denom;
                float u = (dot11 * dot02 - dot01 * dot12) * inv;
                float v = (dot00 * dot12 - dot01 * dot02) * inv;
                if (u >= -0.01f && v >= -0.01f && (u + v) <= 1.02f) return p;
            }
            Vector2 pAB = ClosestPointOnSegment2D(p, a, b);
            Vector2 pBC = ClosestPointOnSegment2D(p, b, c);
            Vector2 pCA = ClosestPointOnSegment2D(p, c, a);
            float dAB = Vector2.DistanceSquared(p, pAB);
            float dBC = Vector2.DistanceSquared(p, pBC);
            float dCA = Vector2.DistanceSquared(p, pCA);
            if (dAB <= dBC && dAB <= dCA) return pAB;
            return dBC <= dCA ? pBC : pCA;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static int LookupPieceFast(uint pieceId, int hashMask, int hashGen)
        {
            if (pieceId == 0u) return -1;
            uint[] hKeys = _tlsHashKeys!;
            int[] hVals = _tlsHashVals!;
            int[] hStamps = _tlsHashStamps!;
            int slot = (int)((pieceId * 2654435761u) ^ (pieceId >> 15)) & hashMask;
            while (hStamps[slot] == hashGen)
            {
                if (hKeys[slot] == pieceId) return hVals[slot];
                slot = (slot + 1) & hashMask;
            }
            return -1;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static int FindSoilProfileFast(Span<SoilEmbedProfile> profiles, int pieceIdx, uint pieceId)
        {
            if ((uint)pieceIdx < (uint)profiles.Length && profiles[pieceIdx].PieceId == pieceId)
            {
                return pieceIdx;
            }
            return FindSoilProfileIndex(profiles, pieceId);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool IsGroundAnchoredFoundationPostFast(in RigidStructurePiece p, int pieceIdx, Span<SoilEmbedProfile> soilProfiles)
        {
            if (p.Kind != RigidTimberPieceKind.Post)
            {
                return (p.Flags & 2) != 0 &&
                       p.HalfExtents.Y >= 0.40f &&
                       p.Kind is RigidTimberPieceKind.MasonryBlock
                           or RigidTimberPieceKind.ConcreteElement
                           or RigidTimberPieceKind.SteelHBeam;
            }
            if ((p.Flags & 2) != 0) return true;
            int soilIdx = FindSoilProfileFast(soilProfiles, pieceIdx, p.PieceId);
            if (soilIdx < 0) return false;
            SoilEmbedDecision dec = soilProfiles[soilIdx].LastDecision;
            return soilProfiles[soilIdx].EmbedDepthM > 0.08f &&
                   dec != SoilEmbedDecision.GeotechnicalOverturn &&
                   dec != SoilEmbedDecision.WoodShaftFracture;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void BreakAllBondsForPieceFast(Span<CornerBond4Interface> bonds, int pieceIdx)
        {
            int[] adjHead = _tlsAdjHead!;
            int[] adjNext = _tlsAdjNext!;
            int[] adjBondIdx = _tlsAdjBondIdx!;
            for (int e = adjHead[pieceIdx]; e >= 0; e = adjNext[e])
            {
                int bIdx = adjBondIdx[e];
                if (bonds[bIdx].IsActive != 0)
                {
                    bonds[bIdx].CornerBrokenMask = 0x0F;
                    bonds[bIdx].IsActive = 0;
                }
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool HasActiveIntactBondFast(Span<CornerBond4Interface> bonds, int pieceIdx)
        {
            int[] adjHead = _tlsAdjHead!;
            int[] adjNext = _tlsAdjNext!;
            int[] adjBondIdx = _tlsAdjBondIdx!;
            for (int e = adjHead[pieceIdx]; e >= 0; e = adjNext[e])
            {
                int bIdx = adjBondIdx[e];
                if (bonds[bIdx].IsActive != 0 && bonds[bIdx].IntactCornerCount() > 0) return true;
            }
            return false;
        }

        private static int NextPowerOfTwo(int value, int minCap)
        {
            int cap = minCap;
            while (cap < value && cap < (1 << 30))
            {
                cap <<= 1;
            }
            return cap < value ? value : cap;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool IsNonTimberMasonryEvaluationTarget(
            in RigidStructurePiece p,
            int idx,
            ReadOnlySpan<byte> pieceRoles)
        {
            if (p.Kind is RigidTimberPieceKind.MasonryBlock
                or RigidTimberPieceKind.ArchVoussoir
                or RigidTimberPieceKind.ArchKeystone
                or RigidTimberPieceKind.ConcreteElement
                or RigidTimberPieceKind.SteelHBeam
                or RigidTimberPieceKind.SteelDeck)
            {
                return true;
            }

            if ((uint)idx < (uint)pieceRoles.Length &&
                p.Kind != RigidTimberPieceKind.Post &&
                p.Kind != RigidTimberPieceKind.FormworkPanel &&
                p.Kind != RigidTimberPieceKind.ShoringProp)
            {
                StructuralElementRole role = (StructuralElementRole)pieceRoles[idx];
                return role is StructuralElementRole.TrenchRubbleFooting
                    or StructuralElementRole.StonePlinthFoundation
                    or StructuralElementRole.MonumentalAshlarPedestal
                    or StructuralElementRole.RubbleMasonryCourse
                    or StructuralElementRole.AshlarMasonryWall
                    or StructuralElementRole.EnglishBondBrickWall
                    or StructuralElementRole.StoneOrWoodLintel
                    or StructuralElementRole.ArchVoussoir
                    or StructuralElementRole.ArchKeystone
                    or StructuralElementRole.ArchSpringing
                    or StructuralElementRole.RelievingArch
                    or StructuralElementRole.RammedEarthWall
                    or StructuralElementRole.CobCurvedWall
                    or StructuralElementRole.RawCrystalMassSegment
                    or StructuralElementRole.SteelHBeamColumn
                    or StructuralElementRole.CorrugatedMetalDeck;
            }

            return false;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static byte ResolvePieceMaterialId(
            in RigidStructurePiece p,
            int idx,
            ReadOnlySpan<byte> pieceMaterialIds)
        {
            if ((uint)idx < (uint)pieceMaterialIds.Length && pieceMaterialIds[idx] != 0)
            {
                return pieceMaterialIds[idx];
            }

            if (p.Kind == RigidTimberPieceKind.SteelHBeam)
            {
                return MaterialIdCatalog.StructuralSteelHBeam;
            }
            if (p.Kind == RigidTimberPieceKind.SteelDeck)
            {
                return MaterialIdCatalog.CorrugatedSteelDeck;
            }
            if (p.Kind == RigidTimberPieceKind.ConcreteElement)
            {
                return MaterialIdCatalog.CuredReinforcedConcrete;
            }
            if (p.Kind == RigidTimberPieceKind.RebarCage)
            {
                return MaterialIdCatalog.SteelRebarMesh;
            }

            if (p.Kind is RigidTimberPieceKind.MasonryBlock
                or RigidTimberPieceKind.ArchVoussoir
                or RigidTimberPieceKind.ArchKeystone)
            {
                return MaterialIdCatalog.CutAshlarStone;
            }

            return MaterialIdCatalog.OakWood;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static StructuralElementRole ResolvePieceRole(
            in RigidStructurePiece p,
            int idx,
            ReadOnlySpan<byte> pieceRoles)
        {
            if (p.Kind == RigidTimberPieceKind.ArchVoussoir) return StructuralElementRole.ArchVoussoir;
            if (p.Kind == RigidTimberPieceKind.ArchKeystone) return StructuralElementRole.ArchKeystone;
            if ((uint)idx < (uint)pieceRoles.Length && pieceRoles[idx] != 0)
            {
                return (StructuralElementRole)pieceRoles[idx];
            }
            if (p.Kind == RigidTimberPieceKind.SteelHBeam) return StructuralElementRole.SteelHBeamColumn;
            if (p.Kind == RigidTimberPieceKind.SteelDeck) return StructuralElementRole.CorrugatedMetalDeck;
            if (p.Kind == RigidTimberPieceKind.RebarCage) return StructuralElementRole.RebarColumnCage;
            if (p.Kind == RigidTimberPieceKind.ConcreteElement) return StructuralElementRole.TimberRingBeam;
            if (p.Kind == RigidTimberPieceKind.MasonryBlock) return StructuralElementRole.AshlarMasonryWall;
            if (p.Kind == RigidTimberPieceKind.FormworkPanel) return StructuralElementRole.WoodenArchCentering;
            if (p.Kind == RigidTimberPieceKind.ShoringProp) return StructuralElementRole.TelescopicShoringProp;
            return StructuralElementRole.AshlarMasonryWall;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static MortarType ResolvePieceMortarType(
            in RigidStructurePiece p,
            int idx,
            ReadOnlySpan<byte> pieceMortarTypes,
            Span<CornerBond4Interface> bonds)
        {
            if ((uint)idx < (uint)pieceMortarTypes.Length)
            {
                return (MortarType)pieceMortarTypes[idx];
            }

            if (p.Kind is RigidTimberPieceKind.SteelHBeam or RigidTimberPieceKind.SteelDeck or RigidTimberPieceKind.RebarCage)
            {
                return MortarType.None;
            }

            if (p.Kind == RigidTimberPieceKind.ConcreteElement || p.NotchFlags == TimberJoineryKind.ConcreteMonolithicPour)
            {
                return MortarType.PortlandConcrete;
            }

            if (p.NotchFlags == TimberJoineryKind.MortarBonded)
            {
                return MortarType.Lime;
            }

            int[] adjHead = _tlsAdjHead!;
            int[] adjNext = _tlsAdjNext!;
            int[] adjBondIdx = _tlsAdjBondIdx!;
            for (int e = adjHead[idx]; e >= 0; e = adjNext[e])
            {
                int b = adjBondIdx[e];
                if (bonds[b].IsActive == 0) continue;
                if (bonds[b].Joinery == TimberJoineryKind.ConcreteMonolithicPour)
                {
                    return MortarType.PortlandConcrete;
                }
                if (bonds[b].Joinery == TimberJoineryKind.MortarBonded)
                {
                    return MortarType.Lime;
                }
            }

            return MortarType.None;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static float ResolvePieceCureRatio(int idx, ReadOnlySpan<float> pieceCureRatios01)
        {
            if ((uint)idx < (uint)pieceCureRatios01.Length)
            {
                return Math.Clamp(pieceCureRatios01[idx], 0f, 1f);
            }
            return 1.0f;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool IsTemporaryCenteringOrProp(
            in RigidStructurePiece p,
            int idx,
            ReadOnlySpan<byte> pieceRoles,
            ReadOnlySpan<byte> pieceTempFlags)
        {
            if (p.Kind is RigidTimberPieceKind.FormworkPanel or RigidTimberPieceKind.ShoringProp)
            {
                return true;
            }
            if ((uint)idx < (uint)pieceTempFlags.Length &&
                (pieceTempFlags[idx] & (byte)(TemporarySupportFlags.TemporarySupport |
                                               TemporarySupportFlags.AdditionalReshoreSupport |
                                               TemporarySupportFlags.ArchCentering)) != 0)
            {
                return true;
            }
            if ((uint)idx < (uint)pieceRoles.Length)
            {
                StructuralElementRole r = (StructuralElementRole)pieceRoles[idx];
                return r is StructuralElementRole.WoodenArchCentering
                    or StructuralElementRole.TemporaryCenteringScaffold
                    or StructuralElementRole.TelescopicShoringProp
                    or StructuralElementRole.SlabDeckFormwork
                    or StructuralElementRole.SlidingEarthFormwork
                    or StructuralElementRole.ConcreteColumnFormwork;
            }
            return false;
        }

        private static void ComputeMasonryNeighborhoodContext(
            int idx,
            Span<RigidStructurePiece> pieces,
            Span<CornerBond4Interface> bonds,
            double[] accumLoadKg,
            int[] islandPieces,
            int islandPieceCount,
            ReadOnlySpan<byte> pieceMaterialIds,
            ReadOnlySpan<byte> pieceRoles,
            ReadOnlySpan<byte> pieceMortarTypes,
            ReadOnlySpan<float> pieceCureRatios01,
            ReadOnlySpan<byte> pieceTempFlags,
            out bool hasLintelOrArchSupport,
            out bool hasCenteringOrFormwork,
            out bool hasKeystoneLocked,
            out int stackedUncuredCourses,
            out float clearSpanM,
            out float archTotalLoadN,
            out float archSpanM,
            out float archRiseM,
            out float availableAbutmentCapN,
            out bool isRunningBondStaggered)
        {
            int[] adjHead = _tlsAdjHead!;
            int[] adjNext = _tlsAdjNext!;
            int[] adjTo = _tlsAdjTo!;
            int[] adjBondIdx = _tlsAdjBondIdx!;

            ref readonly RigidStructurePiece self = ref pieces[idx];
            StructuralElementRole selfRole = ResolvePieceRole(in self, idx, pieceRoles);
            bool selfIsArchBody = selfRole is StructuralElementRole.ArchVoussoir or StructuralElementRole.ArchKeystone;
            MortarType selfMortar = ResolvePieceMortarType(in self, idx, pieceMortarTypes, bonds);
            float selfCure = ResolvePieceCureRatio(idx, pieceCureRatios01);

            hasLintelOrArchSupport = selfRole == StructuralElementRole.StoneOrWoodLintel;
            hasCenteringOrFormwork = false;
            hasKeystoneLocked = false; // B.4: yalnizca iki zit ArchSpringing ayagi + iki yanli kilit tasi baglantisiyla true olur!
            stackedUncuredCourses = 1;
            clearSpanM = 0f;
            archTotalLoadN = (float)(accumLoadKg[idx] * WoodSpeciesPhysicsLut.GravityMps2);
            archSpanM = 0f;
            archRiseM = 0.5f;
            availableAbutmentCapN = float.MaxValue;
            isRunningBondStaggered = false;

            bool hasDirectLowerSupport = (self.Flags & 2) != 0;
            int staggeredLowerMasonryCount = 0;
            for (int e = adjHead[idx]; e >= 0; e = adjNext[e])
            {
                int b = adjBondIdx[e];
                if (bonds[b].IsActive == 0 || bonds[b].IntactCornerCount() == 0) continue;
                int nb = adjTo[e];
                if (nb < 0 || pieces[nb].State != RigidTimberState.StaticAnchored) continue;

                if (IsTemporaryCenteringOrProp(in pieces[nb], nb, pieceRoles, pieceTempFlags))
                {
                    hasCenteringOrFormwork = true;
                    hasLintelOrArchSupport = true;
                }

                if (bonds[b].LoadRole == StructuralBondLoadRole.LoadBearingVerticalOrSeat &&
                    pieces[nb].Position.Y < self.Position.Y - 0.05f)
                {
                    hasDirectLowerSupport = true;
                    if (IsRunningBondContactPair(in pieces[nb], in self))
                    {
                        staggeredLowerMasonryCount++;
                    }
                }
            }
            isRunningBondStaggered = staggeredLowerMasonryCount >= 1;

            // Q-B4 Fix 2: Kemer tasi/kilit tasi hasDirectLowerSupport ile tek basina destekli sayilmaz;
            // yalnizca arch-disi gercek zemin, gecerli lento veya B.4 cift-ayakli saglam kemer kabul edilir!
            if (hasDirectLowerSupport && !selfIsArchBody)
            {
                hasLintelOrArchSupport = true;
            }

            // Islak harc alt sira sayimi (ust uste >= 3 islak sira ezilme/kayma kontrolu)
            if (selfMortar != MortarType.None &&
                selfMortar != MortarType.RammedEarthCompact &&
                selfCure < MortarConstants.WetCureThreshold)
            {
                int cur = idx;
                for (int step = 0; step < 8; step++)
                {
                    int nextLower = -1;
                    for (int e = adjHead[cur]; e >= 0; e = adjNext[e])
                    {
                        int b = adjBondIdx[e];
                        if (bonds[b].IsActive == 0 || bonds[b].IntactCornerCount() == 0) continue;
                        if (bonds[b].LoadRole != StructuralBondLoadRole.LoadBearingVerticalOrSeat) continue;

                        int nb = adjTo[e];
                        if (nb < 0 || pieces[nb].State != RigidTimberState.StaticAnchored) continue;
                        if (pieces[nb].Position.Y >= pieces[cur].Position.Y - 0.08f) continue;
                        if (IsTemporaryCenteringOrProp(in pieces[nb], nb, pieceRoles, pieceTempFlags)) continue;

                        MortarType nbMortar = ResolvePieceMortarType(in pieces[nb], nb, pieceMortarTypes, bonds);
                        if (nbMortar == MortarType.None || nbMortar == MortarType.RammedEarthCompact) continue;

                        float nbCure = ResolvePieceCureRatio(nb, pieceCureRatios01);
                        if (nbCure < MortarConstants.WetCureThreshold)
                        {
                            nextLower = nb;
                            break;
                        }
                    }

                    if (nextLower < 0) break;
                    stackedUncuredCourses++;
                    cur = nextLower;
                }
            }

            float pieceSpanM = MathF.Max(
                self.LengthM,
                MathF.Max(self.HalfExtents.X, self.HalfExtents.Z) * 2.0f);
            if (!hasDirectLowerSupport &&
                pieceSpanM > MaxUnreinforcedFlatMasonrySpanMeters &&
                selfRole is StructuralElementRole.RubbleMasonryCourse
                    or StructuralElementRole.AshlarMasonryWall
                    or StructuralElementRole.EnglishBondBrickWall
                    or StructuralElementRole.RammedEarthWall
                    or StructuralElementRole.CobCurvedWall
                    or StructuralElementRole.RawCrystalMassSegment)
            {
                clearSpanM = pieceSpanM;
            }

            if (selfRole is StructuralElementRole.ArchVoussoir or StructuralElementRole.ArchKeystone)
            {
                Span<int> archQueue = stackalloc int[64];
                Span<int> abutmentNodes = stackalloc int[16];
                Span<int> springingNodes = stackalloc int[8];
                int archCount = 0;
                int abutmentCount = 0;
                int springingCount = 0;
                archQueue[archCount++] = idx;

                float minX = self.Position.X, maxX = self.Position.X;
                float minY = self.Position.Y, maxY = self.Position.Y;
                float minZ = self.Position.Z, maxZ = self.Position.Z;
                double sumLoadKg = 0.0;
                hasKeystoneLocked = false;
                bool hasKeystoneCandidate = false;
                int keystoneIdxFound = -1;

                for (int aq = 0; aq < archCount; aq++)
                {
                    int a = archQueue[aq];
                    ref readonly RigidStructurePiece ap = ref pieces[a];
                    sumLoadKg += Math.Max(0.0, accumLoadKg[a]);

                    if (ap.Position.X < minX) minX = ap.Position.X;
                    if (ap.Position.X > maxX) maxX = ap.Position.X;
                    if (ap.Position.Y < minY) minY = ap.Position.Y;
                    if (ap.Position.Y > maxY) maxY = ap.Position.Y;
                    if (ap.Position.Z < minZ) minZ = ap.Position.Z;
                    if (ap.Position.Z > maxZ) maxZ = ap.Position.Z;

                    StructuralElementRole aRole = ResolvePieceRole(in ap, a, pieceRoles);
                    if (aRole == StructuralElementRole.ArchKeystone &&
                        HasTwoOppositeActiveArchNeighbors(a, pieces, bonds, pieceRoles))
                    {
                        hasKeystoneCandidate = true;
                        keystoneIdxFound = a;
                    }

                    for (int e = adjHead[a]; e >= 0; e = adjNext[e])
                    {
                        int b = adjBondIdx[e];
                        if (bonds[b].IsActive == 0 || bonds[b].IntactCornerCount() == 0) continue;
                        int nb = adjTo[e];
                        if (nb < 0 || pieces[nb].State != RigidTimberState.StaticAnchored) continue;

                        if (IsTemporaryCenteringOrProp(in pieces[nb], nb, pieceRoles, pieceTempFlags))
                        {
                            hasCenteringOrFormwork = true;
                            hasLintelOrArchSupport = true;
                            continue;
                        }

                        StructuralElementRole nbRole = ResolvePieceRole(in pieces[nb], nb, pieceRoles);
                        if (nbRole is StructuralElementRole.ArchVoussoir or StructuralElementRole.ArchKeystone)
                        {
                            bool seen = false;
                            for (int k = 0; k < archCount; k++)
                            {
                                if (archQueue[k] == nb) { seen = true; break; }
                            }
                            if (!seen && archCount < archQueue.Length)
                            {
                                archQueue[archCount++] = nb;
                            }
                        }
                        else
                        {
                            if (nbRole == StructuralElementRole.ArchSpringing)
                            {
                                bool seenSp = false;
                                for (int k = 0; k < springingCount; k++)
                                {
                                    if (springingNodes[k] == nb) { seenSp = true; break; }
                                }
                                if (!seenSp && springingCount < springingNodes.Length)
                                {
                                    springingNodes[springingCount++] = nb;
                                }
                            }
                            bool seenAb = false;
                            for (int k = 0; k < abutmentCount; k++)
                            {
                                if (abutmentNodes[k] == nb) { seenAb = true; break; }
                            }
                            if (!seenAb && abutmentCount < abutmentNodes.Length)
                            {
                                abutmentNodes[abutmentCount++] = nb;
                            }
                        }
                    }
                }

                // Q-B4 Fix 1: Legacy KeystoneLock bypass TAMAMEN KALDIRILDI!
                // 2 zit ArchSpringing ayagi + iki yanli aktif kilit tasi zorunlu!
                bool bothSpringingsConnected = HasOppositeSpringingPair(springingNodes, springingCount, pieces);
                if (hasKeystoneCandidate && bothSpringingsConnected && keystoneIdxFound >= 0)
                {
                    hasKeystoneLocked = true;
                    hasLintelOrArchSupport = true;
                }

                archTotalLoadN = (float)(sumLoadKg * WoodSpeciesPhysicsLut.GravityMps2);
                float xzSpan = MathF.Max(maxX - minX, maxZ - minZ);
                archSpanM = MathF.Max(self.LengthM, xzSpan + 0.40f);
                archRiseM = MathF.Max(0.25f, (maxY - minY) + 0.15f);

                float capN = 0f;
                for (int k = 0; k < abutmentCount; k++)
                {
                    int ab = abutmentNodes[k];
                    ref readonly RigidStructurePiece abPiece = ref pieces[ab];
                    float abNormalN = (float)(Math.Max(abPiece.MassKg, accumLoadKg[ab]) * WoodSpeciesPhysicsLut.GravityMps2);
                    bool abGrounded = (abPiece.Flags & 2) != 0;
                    MortarType abMortar = ResolvePieceMortarType(in abPiece, ab, pieceMortarTypes, bonds);
                    float abCure = ResolvePieceCureRatio(ab, pieceCureRatios01);
                    float muEff = abMortar == MortarType.None ? 0.72f : (0.72f + 1.15f * abCure);
                    float shearResN = abMortar != MortarType.None
                        ? (0.30f * 1.4e6f * MortarConstants.EvaluateMortarStrengthFactor(abMortar, abCure) * 0.08f)
                        : 0f;
                    bool abRunningBond = false;
                    for (int abe = adjHead[ab]; abe >= 0; abe = adjNext[abe])
                    {
                        int abBond = adjBondIdx[abe];
                        if (bonds[abBond].IsActive == 0 || bonds[abBond].IntactCornerCount() == 0) continue;
                        int abNb = adjTo[abe];
                        if (abNb >= 0 && pieces[abNb].State == RigidTimberState.StaticAnchored &&
                            (IsRunningBondContactPair(in pieces[abNb], in abPiece) || IsRunningBondContactPair(in abPiece, in pieces[abNb])))
                        {
                            abRunningBond = true;
                            break;
                        }
                    }
                    if (abRunningBond)
                    {
                        shearResN *= RunningBondShearBonusMultiplier;
                    }
                    float pierCap = (abNormalN * muEff) + shearResN;
                    if (!abGrounded) pierCap *= 0.35f;
                    capN += pierCap;
                }

                for (int ip = 0; ip < islandPieceCount; ip++)
                {
                    int tieIdx = islandPieces[ip];
                    if (pieces[tieIdx].State != RigidTimberState.StaticAnchored) continue;
                    StructuralElementRole tieRole = ResolvePieceRole(in pieces[tieIdx], tieIdx, pieceRoles);
                    byte tieMat = (uint)tieIdx < (uint)pieceMaterialIds.Length ? pieceMaterialIds[tieIdx] : (byte)0;
                    if (tieRole == StructuralElementRole.IronTieRod || tieMat == MaterialIdCatalog.IronTieBeamBlock)
                    {
                        capN += 250_000f;
                    }
                    else if (pieces[tieIdx].Kind == RigidTimberPieceKind.TieBeam)
                    {
                        capN += 85_000f;
                    }
                }

                availableAbutmentCapN = capN;
            }
        }

        private static Vector3 ComputeArchOutwardKickDirXZ(
            in RigidStructurePiece p,
            Span<RigidStructurePiece> pieces,
            int idx,
            int[] islandPieces,
            int islandPieceCount)
        {
            float cx = 0f;
            float cz = 0f;
            int count = 0;
            for (int ip = 0; ip < islandPieceCount; ip++)
            {
                int k = islandPieces[ip];
                if (pieces[k].Kind is RigidTimberPieceKind.ArchVoussoir or RigidTimberPieceKind.ArchKeystone)
                {
                    cx += pieces[k].Position.X;
                    cz += pieces[k].Position.Z;
                    count++;
                }
            }
            if (count > 0)
            {
                cx /= count;
                cz /= count;
                Vector3 dir = new Vector3(p.Position.X - cx, 0f, p.Position.Z - cz);
                if (dir.LengthSquared() > 1e-4f)
                {
                    return Vector3.Normalize(dir);
                }
            }
            return new Vector3(0.75f, 0f, 0f);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool TryResolveDownwardLoadPair(
            int idxA,
            int idxB,
            Span<RigidStructurePiece> pieces,
            Span<SoilEmbedProfile> soilProfiles,
            out int upper,
            out int lower)
        {
            bool postRootA = IsGroundAnchoredFoundationPostFast(in pieces[idxA], idxA, soilProfiles);
            bool postRootB = IsGroundAnchoredFoundationPostFast(in pieces[idxB], idxB, soilProfiles);
            float dy = pieces[idxA].Position.Y - pieces[idxB].Position.Y;
            if (postRootA && !postRootB)
            {
                lower = idxA;
                upper = idxB;
            }
            else if (postRootB && !postRootA)
            {
                lower = idxB;
                upper = idxA;
            }
            else
            {
                upper = dy >= 0f ? idxA : idxB;
                lower = upper == idxA ? idxB : idxA;
                if (MathF.Abs(dy) <= 0.12f)
                {
                    return false;
                }
            }

            bool upperIsWallOrPier = pieces[upper].Kind is RigidTimberPieceKind.Post
                or RigidTimberPieceKind.MasonryBlock
                or RigidTimberPieceKind.ConcreteElement
                or RigidTimberPieceKind.SteelHBeam;
            bool lowerIsSleeper = (pieces[lower].Flags & 2) != 0 && pieces[lower].Kind == RigidTimberPieceKind.Beam;
            if (lowerIsSleeper && upperIsWallOrPier)
            {
                return false;
            }

            bool lowerIsTiltedStringer = pieces[lower].Kind == RigidTimberPieceKind.Beam &&
                !UniversalCollisionAndSupportSolver.IsBoxShape(in pieces[lower]) &&
                MathF.Abs(Vector3.Transform(Vector3.UnitY, pieces[lower].Rotation).Y) > 0.40f;
            bool upperIsStairTread = pieces[upper].Kind == RigidTimberPieceKind.Plank;
            if (lowerIsTiltedStringer && !upperIsStairTread)
            {
                return false;
            }

            bool lowerIsCovering = pieces[lower].Kind is RigidTimberPieceKind.RoofSheathing
                or RigidTimberPieceKind.Plank
                or RigidTimberPieceKind.SteelDeck;
            bool upperIsCovering = pieces[upper].Kind is RigidTimberPieceKind.RoofSheathing
                or RigidTimberPieceKind.Plank
                or RigidTimberPieceKind.SteelDeck;
            if (lowerIsCovering && !upperIsCovering)
            {
                return false;
            }
            if ((pieces[lower].Kind == RigidTimberPieceKind.RoofSheathing || pieces[lower].Kind == RigidTimberPieceKind.SteelDeck) &&
                pieces[lower].Kind == pieces[upper].Kind)
            {
                return false;
            }

            return true;
        }

        private static void SortIndicesByPositionYDescending(int[] order, int count, Span<RigidStructurePiece> pieces)
        {
            for (int gap = count >> 1; gap > 0; gap >>= 1)
            {
                for (int i = gap; i < count; i++)
                {
                    int key = order[i];
                    float keyY = pieces[key].Position.Y;
                    int j = i;
                    while (j >= gap && pieces[order[j - gap]].Position.Y < keyY)
                    {
                        order[j] = order[j - gap];
                        j -= gap;
                    }
                    order[j] = key;
                }
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void SetWarningFlag(Span<byte> outWarningFlags, int pieceIdx, byte flag)
        {
            if ((uint)pieceIdx < (uint)outWarningFlags.Length)
            {
                outWarningFlags[pieceIdx] |= flag;
            }
        }

        private static void MarkIslandWarningFlags(
            int[] islandPieces,
            int islandPieceCount,
            byte[] visited,
            Span<byte> outWarningFlags,
            byte flag)
        {
            if (outWarningFlags.IsEmpty) return;
            int len = outWarningFlags.Length;
            for (int ip = 0; ip < islandPieceCount; ip++)
            {
                int i = islandPieces[ip];
                if (visited[i] != 0 && (uint)i < (uint)len)
                {
                    outWarningFlags[i] |= flag;
                }
            }
        }

        /// <summary>
        /// 0-GC rotasyonlu dunya eksenine hizali yarim boyut (OBB -> AABB half-extents).
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void ComputeWorldHalfExtents(in RigidStructurePiece p, out Vector3 worldHe)
        {
            Vector3 ax = Vector3.Transform(Vector3.UnitX, p.Rotation);
            Vector3 ay = Vector3.Transform(Vector3.UnitY, p.Rotation);
            Vector3 az = Vector3.Transform(Vector3.UnitZ, p.Rotation);
            Vector3 he = p.HalfExtents;
            worldHe = new Vector3(
                MathF.Abs(ax.X) * he.X + MathF.Abs(ay.X) * he.Y + MathF.Abs(az.X) * he.Z,
                MathF.Abs(ax.Y) * he.X + MathF.Abs(ay.Y) * he.Y + MathF.Abs(az.Y) * he.Z,
                MathF.Abs(ax.Z) * he.X + MathF.Abs(ay.Z) * he.Y + MathF.Abs(az.Z) * he.Z);
        }

        /// <summary>
        /// B.2: Upper tuglanin lower tuglanin rotasyonlu dunya XZ izdusumunden en buyuk yatay tasma mesafesi (metre).
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static float ComputeHorizontalOverhangMeters(in RigidStructurePiece lower, in RigidStructurePiece upper)
        {
            ComputeWorldHalfExtents(in lower, out Vector3 lowerW);
            ComputeWorldHalfExtents(in upper, out Vector3 upperW);
            float dx = MathF.Abs(upper.Position.X - lower.Position.X);
            float dz = MathF.Abs(upper.Position.Z - lower.Position.Z);
            float lowerHx = MathF.Max(0.05f, lowerW.X);
            float lowerHz = MathF.Max(0.05f, lowerW.Z);
            float upperHx = MathF.Max(0.05f, upperW.X);
            float upperHz = MathF.Max(0.05f, upperW.Z);
            float overX = MathF.Max(0f, (dx + upperHx) - lowerHx);
            float overZ = MathF.Max(0f, (dz + upperHz) - lowerHz);
            return MathF.Max(overX, overZ);
        }

        private static bool HasOppositeSpringingPair(Span<int> springings, int count, Span<RigidStructurePiece> pieces)
        {
            for (int i = 0; i < count; i++)
            {
                Vector3 pi = pieces[springings[i]].Position;
                for (int j = i + 1; j < count; j++)
                {
                    Vector3 pj = pieces[springings[j]].Position;
                    float dx = pi.X - pj.X;
                    float dz = pi.Z - pj.Z;
                    if (dx * dx + dz * dz >= 0.25f * 0.25f)
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        private static bool HasTwoOppositeActiveArchNeighbors(
            int keystoneIdx,
            Span<RigidStructurePiece> pieces,
            Span<CornerBond4Interface> bonds,
            ReadOnlySpan<byte> pieceRoles)
        {
            int[] adjHead = _tlsAdjHead!;
            int[] adjNext = _tlsAdjNext!;
            int[] adjTo = _tlsAdjTo!;
            int[] adjBondIdx = _tlsAdjBondIdx!;

            Vector3 kp = pieces[keystoneIdx].Position;
            Vector2 d0 = Vector2.Zero;
            bool hasFirst = false;

            for (int e = adjHead[keystoneIdx]; e >= 0; e = adjNext[e])
            {
                int b = adjBondIdx[e];
                if (bonds[b].IsActive == 0 || bonds[b].IntactCornerCount() == 0) continue;
                int nb = adjTo[e];
                if (nb < 0 || pieces[nb].State != RigidTimberState.StaticAnchored) continue;
                StructuralElementRole nbRole = ResolvePieceRole(in pieces[nb], nb, pieceRoles);
                if (nbRole is not (StructuralElementRole.ArchVoussoir or StructuralElementRole.ArchKeystone or StructuralElementRole.ArchSpringing))
                {
                    continue;
                }
                Vector2 dir = new Vector2(pieces[nb].Position.X - kp.X, pieces[nb].Position.Z - kp.Z);
                if (dir.LengthSquared() < 1e-4f) continue;
                dir = Vector2.Normalize(dir);
                if (!hasFirst)
                {
                    d0 = dir;
                    hasFirst = true;
                }
                else if (Vector2.Dot(d0, dir) <= -0.25f)
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// B.4 (Q-B4 / Q-B14): Ziyaret edilmemis kemer bilesenlerini kontrol eder.
        /// Gecerli kalip VEYA (2 zit ziyaretli ArchSpringing (64) + iki yandan kilitli ArchKeystone + >= %45 kur)
        /// varsa kemer taslarini acar ve ustundeki duvarlara yukari destek yayar.
        /// </summary>
        private static void OpenValidatedArchesAndPropagate(
            int islandId,
            int[] islandPieces,
            int islandPieceCount,
            Span<RigidStructurePiece> pieces,
            Span<CornerBond4Interface> bonds,
            byte[] visited,
            int[] queue,
            ref int qTail,
            ReadOnlySpan<byte> pieceRoles,
            ReadOnlySpan<byte> pieceMortarTypes,
            ReadOnlySpan<float> pieceCureRatios01,
            ReadOnlySpan<byte> pieceTempFlags,
            Span<byte> outWarningFlags)
        {
            int[] adjHead = _tlsAdjHead!;
            int[] adjNext = _tlsAdjNext!;
            int[] adjTo = _tlsAdjTo!;
            int[] adjBondIdx = _tlsAdjBondIdx!;

            Span<int> archQueue = stackalloc int[64];
            Span<int> visitedSpringings = stackalloc int[8];
            Span<int> checkedArchPieces = stackalloc int[64];
            int checkedCount = 0;

            for (int ip = 0; ip < islandPieceCount; ip++)
            {
                int seed = islandPieces[ip];
                if (visited[seed] != 0 || pieces[seed].State != RigidTimberState.StaticAnchored) continue;
                StructuralElementRole seedRole = ResolvePieceRole(in pieces[seed], seed, pieceRoles);
                if (seedRole is not (StructuralElementRole.ArchVoussoir or StructuralElementRole.ArchKeystone)) continue;

                bool alreadyChecked = false;
                for (int c = 0; c < checkedCount; c++)
                {
                    if (checkedArchPieces[c] == seed) { alreadyChecked = true; break; }
                }
                if (alreadyChecked) continue;

                int archCount = 0;
                int springCount = 0;
                bool hasCentering = false;
                bool hasKeystoneCandidate = false;
                float minArchCure = 1.0f;
                archQueue[archCount++] = seed;
                if (checkedCount < checkedArchPieces.Length) checkedArchPieces[checkedCount++] = seed;

                for (int aq = 0; aq < archCount; aq++)
                {
                    int a = archQueue[aq];
                    MortarType m = ResolvePieceMortarType(in pieces[a], a, pieceMortarTypes, bonds);
                    if (m != MortarType.None && m != MortarType.RammedEarthCompact)
                    {
                        float cr = ResolvePieceCureRatio(a, pieceCureRatios01);
                        if (cr < minArchCure) minArchCure = cr;
                    }
                    StructuralElementRole aRole = ResolvePieceRole(in pieces[a], a, pieceRoles);
                    if (aRole == StructuralElementRole.ArchKeystone &&
                        HasTwoOppositeActiveArchNeighbors(a, pieces, bonds, pieceRoles))
                    {
                        hasKeystoneCandidate = true;
                    }

                    for (int e = adjHead[a]; e >= 0; e = adjNext[e])
                    {
                        int b = adjBondIdx[e];
                        if (bonds[b].IsActive == 0 || bonds[b].IntactCornerCount() == 0) continue;
                        int nb = adjTo[e];
                        if (nb < 0 || pieces[nb].State != RigidTimberState.StaticAnchored) continue;

                        if (IsTemporaryCenteringOrProp(in pieces[nb], nb, pieceRoles, pieceTempFlags))
                        {
                            hasCentering = true;
                            continue;
                        }

                        StructuralElementRole nbRole = ResolvePieceRole(in pieces[nb], nb, pieceRoles);
                        if (nbRole == StructuralElementRole.ArchSpringing && visited[nb] != 0)
                        {
                            bool seenSp = false;
                            for (int s = 0; s < springCount; s++)
                            {
                                if (visitedSpringings[s] == nb) { seenSp = true; break; }
                            }
                            if (!seenSp && springCount < visitedSpringings.Length)
                            {
                                visitedSpringings[springCount++] = nb;
                            }
                        }
                        else if (nbRole is StructuralElementRole.ArchVoussoir or StructuralElementRole.ArchKeystone)
                        {
                            bool seenA = false;
                            for (int k = 0; k < archCount; k++)
                            {
                                if (archQueue[k] == nb) { seenA = true; break; }
                            }
                            if (!seenA && archCount < archQueue.Length)
                            {
                                archQueue[archCount++] = nb;
                                if (checkedCount < checkedArchPieces.Length) checkedArchPieces[checkedCount++] = nb;
                            }
                        }
                    }
                }

                bool bothSpringingsVisited = HasOppositeSpringingPair(visitedSpringings, springCount, pieces);
                bool archValid = hasCentering || (bothSpringingsVisited && hasKeystoneCandidate && minArchCure >= ConcreteEarlyStripCollapseCure);
                if (archValid)
                {
                    int localHead = qTail;
                    for (int k = 0; k < archCount; k++)
                    {
                        int ai = archQueue[k];
                        if (visited[ai] == 0)
                        {
                            visited[ai] = 1;
                            if (qTail < queue.Length) queue[qTail++] = ai;
                        }
                    }

                    // Acilan saglam kemerin uzerindeki duvar bloklarina destek yay (B.2 yatay/asagi yasagi korunur!)
                    while (localHead < qTail)
                    {
                        int cur = queue[localHead++];
                        ref readonly RigidStructurePiece curP = ref pieces[cur];
                        for (int e = adjHead[cur]; e >= 0; e = adjNext[e])
                        {
                            int b = adjBondIdx[e];
                            if (bonds[b].IsActive == 0 || bonds[b].IntactCornerCount() == 0) continue;
                            if (bonds[b].LoadRole != StructuralBondLoadRole.LoadBearingVerticalOrSeat) continue;
                            int nb = adjTo[e];
                            if (nb < 0 || visited[nb] != 0 || pieces[nb].IslandId != islandId || pieces[nb].State != RigidTimberState.StaticAnchored) continue;
                            StructuralElementRole nbRole = ResolvePieceRole(in pieces[nb], nb, pieceRoles);
                            if (nbRole is StructuralElementRole.ArchVoussoir or StructuralElementRole.ArchKeystone) continue;
                            if (pieces[nb].Position.Y < curP.Position.Y + 0.02f) continue;
                            visited[nb] = 1;
                            if (qTail < queue.Length) queue[qTail++] = nb;
                        }
                    }
                }
                else
                {
                    for (int k = 0; k < archCount; k++)
                    {
                        SetWarningFlag(outWarningFlags, archQueue[k], WarningFlagImmediateCollapse);
                    }
                }
            }
        }

        /// <summary>
        /// B.3 (Q-B12): Ters piramit cikinti devrilmesi.
        /// Flood-fill genis duvar destegine (>= 0.90m veya >= 2 ayri alt mesnet) ulastiginda durur;
        /// L-kose/coklu destek icin ComputeConvexHull2D kullanir; CoM > 0.05m tasarsa tum subGroup uyanir.
        /// </summary>
        private static int WakeOverturningMasonrySubGroups(
            int[] islandPieces,
            int islandPieceCount,
            Span<RigidStructurePiece> pieces,
            Span<CornerBond4Interface> bonds,
            byte[] visited,
            long currentTick,
            IRigidPhysicsTraceSink? traceSink)
        {
            int[] adjHead = _tlsAdjHead!;
            int[] adjNext = _tlsAdjNext!;
            int[] adjTo = _tlsAdjTo!;
            int[] adjBondIdx = _tlsAdjBondIdx!;

            Span<int> subGroup = stackalloc int[64];
            Span<Vector2> supPts = stackalloc Vector2[64];
            Span<Vector2> subHull = stackalloc Vector2[65];
            int woken = 0;

            for (int ip = 0; ip < islandPieceCount; ip++)
            {
                int root = islandPieces[ip];
                if (visited[root] == 0) continue;
                ref readonly RigidStructurePiece rp = ref pieces[root];
                if (rp.State != RigidTimberState.StaticAnchored || rp.Kind != RigidTimberPieceKind.MasonryBlock) continue;
                if ((rp.Flags & 2) != 0) continue;

                // Alt destekleri say ve min overhang olc
                int supCount = 0;
                float minOverhang = float.MaxValue;
                for (int e = adjHead[root]; e >= 0; e = adjNext[e])
                {
                    int b = adjBondIdx[e];
                    if (bonds[b].IsActive == 0 || bonds[b].IntactCornerCount() == 0) continue;
                    if (bonds[b].LoadRole != StructuralBondLoadRole.LoadBearingVerticalOrSeat) continue;
                    int nb = adjTo[e];
                    if (nb < 0 || visited[nb] == 0 || pieces[nb].State != RigidTimberState.StaticAnchored) continue;
                    float curHalfY = MathF.Max(0.05f, pieces[nb].HalfExtents.Y);
                    float minDy = MathF.Min(MasonryHalfCourseY, curHalfY * 0.5f);
                    if (rp.Position.Y - pieces[nb].Position.Y < minDy) continue;
                    supCount++;
                    float oh = ComputeHorizontalOverhangMeters(in pieces[nb], in rp);
                    if (oh < minOverhang) minOverhang = oh;
                }

                if (supCount == 0 || (supCount >= 2 && minOverhang <= MasonryInvertedPyramidCoMTolM))
                {
                    continue;
                }

                // Flood-fill cikinti kumesi (genis duvar govdesi >= 0.90m veya >= 2 ayri alt mesnette dur!)
                int sgCount = 0;
                int supPtCount = 0;
                subGroup[sgCount++] = root;

                for (int s = 0; s < sgCount; s++)
                {
                    int cur = subGroup[s];
                    ref readonly RigidStructurePiece cp = ref pieces[cur];

                    for (int e = adjHead[cur]; e >= 0; e = adjNext[e])
                    {
                        int b = adjBondIdx[e];
                        if (bonds[b].IsActive == 0 || bonds[b].IntactCornerCount() == 0) continue;
                        if (bonds[b].LoadRole != StructuralBondLoadRole.LoadBearingVerticalOrSeat) continue;
                        int nb = adjTo[e];
                        if (nb < 0 || visited[nb] == 0 || pieces[nb].State != RigidTimberState.StaticAnchored) continue;

                        bool inSub = false;
                        for (int k = 0; k < sgCount; k++)
                        {
                            if (subGroup[k] == nb) { inSub = true; break; }
                        }
                        if (inSub) continue;

                        ref readonly RigidStructurePiece np = ref pieces[nb];
                        if (np.Position.Y < cp.Position.Y - 0.05f)
                        {
                            // Destek siniri (rotasyonlu dunya AABB 4 kose eklenir -> gercek taban korunur!)
                            if (supPtCount + 4 <= supPts.Length)
                            {
                                ComputeWorldHalfExtents(in np, out Vector3 npW);
                                float hx = MathF.Max(0.05f, npW.X);
                                float hz = MathF.Max(0.05f, npW.Z);
                                supPts[supPtCount++] = new Vector2(np.Position.X - hx, np.Position.Z - hz);
                                supPts[supPtCount++] = new Vector2(np.Position.X + hx, np.Position.Z - hz);
                                supPts[supPtCount++] = new Vector2(np.Position.X + hx, np.Position.Z + hz);
                                supPts[supPtCount++] = new Vector2(np.Position.X - hx, np.Position.Z + hz);
                            }
                            continue;
                        }

                        if (np.Kind != RigidTimberPieceKind.MasonryBlock || (np.Flags & 2) != 0) continue;
                        if (np.Position.Y < cp.Position.Y - 0.05f) continue;

                        // DURDURMA: nb'nin altinda genis duvar destegi (>= 0.90m veya >= 2 ayri non-subgroup mesnet) varsa duz duvar govdesidir!
                        int nbExtSupCount = 0;
                        float nbMinX = float.MaxValue, nbMaxX = float.MinValue, nbMinZ = float.MaxValue, nbMaxZ = float.MinValue;
                        for (int ne = adjHead[nb]; ne >= 0; ne = adjNext[ne])
                        {
                            int nbBond = adjBondIdx[ne];
                            if (bonds[nbBond].IsActive == 0 || bonds[nbBond].IntactCornerCount() == 0) continue;
                            int sup = adjTo[ne];
                            if (sup < 0 || visited[sup] == 0 || pieces[sup].State != RigidTimberState.StaticAnchored) continue;
                            if (pieces[sup].Position.Y >= np.Position.Y - 0.05f) continue;
                            bool supInSg = false;
                            for (int k = 0; k < sgCount; k++)
                            {
                                if (subGroup[k] == sup) { supInSg = true; break; }
                            }
                            if (supInSg) continue;
                            nbExtSupCount++;
                            ComputeWorldHalfExtents(in pieces[sup], out Vector3 supW);
                            float sx = pieces[sup].Position.X;
                            float sz = pieces[sup].Position.Z;
                            float shx = supW.X;
                            float shz = supW.Z;
                            if (sx - shx < nbMinX) nbMinX = sx - shx;
                            if (sx + shx > nbMaxX) nbMaxX = sx + shx;
                            if (sz - shz < nbMinZ) nbMinZ = sz - shz;
                            if (sz + shz > nbMaxZ) nbMaxZ = sz + shz;
                        }
                        float nbSpanXZ = nbExtSupCount > 0 ? MathF.Max(nbMaxX - nbMinX, nbMaxZ - nbMinZ) : 0f;
                        if (nbExtSupCount >= 2 || nbSpanXZ >= MasonryWideWallSupportSpanM)
                        {
                            continue;
                        }

                        if (sgCount < subGroup.Length)
                        {
                            subGroup[sgCount++] = nb;
                        }
                    }
                }

                if (sgCount < 2 || supPtCount < 3) continue;

                double sumM = 0.0, cx = 0.0, cz = 0.0;
                for (int k = 0; k < sgCount; k++)
                {
                    ref readonly RigidStructurePiece sp = ref pieces[subGroup[k]];
                    double m = Math.Max(0.1, sp.MassKg);
                    sumM += m;
                    cx += sp.Position.X * m;
                    cz += sp.Position.Z * m;
                }
                Vector2 com = new Vector2((float)(cx / sumM), (float)(cz / sumM));
                int hullCnt = ComputeConvexHull2D(supPts, supPtCount, subHull);
                if (hullCnt < 3) continue;

                bool inside = true;
                float bestDistSq = float.MaxValue;
                Vector2 bestClosest = subHull[0];
                for (int h = 0; h < hullCnt; h++)
                {
                    Vector2 a = subHull[h];
                    Vector2 b = subHull[(h + 1) % hullCnt];
                    if (Cross2D(a, b, com) < -1e-4f) inside = false;
                    Vector2 cp2 = ClosestPointOnSegment2D(com, a, b);
                    float dSq = Vector2.DistanceSquared(com, cp2);
                    if (dSq < bestDistSq) { bestDistSq = dSq; bestClosest = cp2; }
                }

                if (!inside && bestDistSq > MasonryInvertedPyramidCoMTolM * MasonryInvertedPyramidCoMTolM)
                {
                    Vector2 tip2 = com - bestClosest;
                    Vector3 tipDir = tip2.LengthSquared() > 1e-6f
                        ? Vector3.Normalize(new Vector3(tip2.X, 0f, tip2.Y))
                        : Vector3.UnitX;
                    for (int k = 0; k < sgCount; k++)
                    {
                        int idx = subGroup[k];
                        if (pieces[idx].State != RigidTimberState.StaticAnchored) continue;
                        BreakAllBondsForPieceFast(bonds, idx);
                        WakePieceDynamic(ref pieces[idx], tipDir * 0.65f, currentTick, traceSink);
                        visited[idx] = 0;
                        woken++;
                    }
                }
            }
            return woken;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool IsHorizontalConcreteBeamOrSlab(
            in RigidStructurePiece p,
            out bool isSlab,
            out Vector3 localLongAxis,
            out Vector3 axisWorld,
            out float longHalf,
            out float widthFull,
            out float heightFull)
        {
            ComputeWorldHalfExtents(in p, out Vector3 wHe);
            Vector3 ax = Vector3.Transform(Vector3.UnitX, p.Rotation);
            Vector3 ay = Vector3.Transform(Vector3.UnitY, p.Rotation);
            Vector3 az = Vector3.Transform(Vector3.UnitZ, p.Rotation);

            // Faz S4 (HATA-3 Kesin Cozumu): Donmus kirislerde dunya AABB (wHe) sisip kirisi doseme (isSlab)
            // gibi siniflandirmasin diye kalinlik/genislik siniflandirmasi yerel eksenlerden yapilir!
            float absAxY = MathF.Abs(ax.Y);
            float absAyY = MathF.Abs(ay.Y);
            float absAzY = MathF.Abs(az.Y);
            float localVertHalf, localH0, localH1;
            if (absAyY >= absAxY && absAyY >= absAzY)
            {
                localVertHalf = p.HalfExtents.Y;
                localH0 = p.HalfExtents.X;
                localH1 = p.HalfExtents.Z;
            }
            else if (absAxY >= absAzY)
            {
                localVertHalf = p.HalfExtents.X;
                localH0 = p.HalfExtents.Y;
                localH1 = p.HalfExtents.Z;
            }
            else
            {
                localVertHalf = p.HalfExtents.Z;
                localH0 = p.HalfExtents.X;
                localH1 = p.HalfExtents.Y;
            }
            float localHorizMin = MathF.Min(localH0, localH1);
            float localHorizMax = MathF.Max(localH0, localH1);

            isSlab = localVertHalf <= localHorizMin * 0.45f;
            heightFull = MathF.Max(0.05f, localVertHalf * 2f);
            widthFull = MathF.Max(0.05f, localHorizMin * 2f);
            longHalf = MathF.Max(0.05f, localHorizMax);

            // 3 yerel eksenden hangisi en uzun yatay dunya eksenine en yakin? (Rotasyonlu localY kirisleri yakalar!)
            float hx = p.HalfExtents.X * MathF.Sqrt(ax.X * ax.X + ax.Z * ax.Z);
            float hy = p.HalfExtents.Y * MathF.Sqrt(ay.X * ay.X + ay.Z * ay.Z);
            float hz = p.HalfExtents.Z * MathF.Sqrt(az.X * az.X + az.Z * az.Z);

            if (hy >= hx && hy >= hz)
            {
                localLongAxis = Vector3.UnitY;
                axisWorld = ay;
                longHalf = MathF.Max(0.05f, p.HalfExtents.Y);
            }
            else if (hx >= hz)
            {
                localLongAxis = Vector3.UnitX;
                axisWorld = ax;
                longHalf = MathF.Max(0.05f, p.HalfExtents.X);
            }
            else
            {
                localLongAxis = Vector3.UnitZ;
                axisWorld = az;
                longHalf = MathF.Max(0.05f, p.HalfExtents.Z);
            }

            if (isSlab)
            {
                return MathF.Abs(ay.Y) >= 0.55f || localVertHalf <= localHorizMin * 0.45f;
            }
            return localVertHalf < localHorizMax * 0.75f && MathF.Abs(axisWorld.Y) <= 0.35f;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool IsBareRebarMesh(int pieceIdx, ReadOnlySpan<byte> pieceMaterialIds)
        {
            return (uint)pieceIdx < (uint)pieceMaterialIds.Length &&
                   pieceMaterialIds[pieceIdx] == MaterialIdCatalog.SteelRebarMesh;
        }

        /// <summary>
        /// Balyoz/TNT ile bir betonarme eleman kirildiginda, ayni adada ve icinde gomulu duran
        /// ortusen donati kafesi (RebarCage) parcalarini da kaldirip baglarini koparir.
        /// </summary>
        public static int TryRemoveCoLocatedRebarCages(
            int smashedPieceIdx,
            Span<RigidStructurePiece> pieces,
            Span<byte> pieceRemoved,
            ReadOnlySpan<byte> pieceMaterialIds,
            Span<CornerBond4Interface> bonds)
        {
            if ((uint)smashedPieceIdx >= (uint)pieces.Length) return 0;
            ref readonly RigidStructurePiece target = ref pieces[smashedPieceIdx];
            if (target.Kind != RigidTimberPieceKind.ConcreteElement || IsBareRebarMesh(smashedPieceIdx, pieceMaterialIds))
            {
                return 0;
            }
            ComputeWorldHalfExtents(in target, out Vector3 tWHe);
            float tMinY = target.Position.Y - tWHe.Y;
            float tMaxY = target.Position.Y + tWHe.Y;
            int removed = 0;
            for (int i = 0; i < pieces.Length; i++)
            {
                if (i == smashedPieceIdx || pieceRemoved[i] != 0) continue;
                if (pieces[i].IslandId != target.IslandId || !IsBareRebarMesh(i, pieceMaterialIds)) continue;
                float dx = pieces[i].Position.X - target.Position.X;
                float dz = pieces[i].Position.Z - target.Position.Z;
                if (dx * dx + dz * dz > 0.45f * 0.45f) continue;
                ComputeWorldHalfExtents(in pieces[i], out Vector3 rWHe);
                if (pieces[i].Position.Y + rWHe.Y < tMinY - 0.15f || pieces[i].Position.Y - rWHe.Y > tMaxY + 0.15f) continue;
                pieceRemoved[i] = 1;
                pieces[i].Flags &= unchecked((byte)~RigidStructurePiece.FlagGroundedAnchor);
                pieces[i].State = RigidTimberState.StaticLooseEntity;
                BreakAllBondsForPiece(bonds, pieces[i].PieceId);
                removed++;
            }
            return removed;
        }

        private static int CollectSortedLowerSupportProjections(
            int pieceIdx,
            in RigidStructurePiece p,
            Vector3 localLongAxis,
            float beamLongHalf,
            Span<RigidStructurePiece> pieces,
            Span<CornerBond4Interface> bonds,
            byte[] visited,
            Span<float> sortedOut,
            ReadOnlySpan<byte> pieceMaterialIds = default)
        {
            int[] adjHead = _tlsAdjHead!;
            int[] adjNext = _tlsAdjNext!;
            int[] adjTo = _tlsAdjTo!;
            int[] adjBondIdx = _tlsAdjBondIdx!;

            Vector3 axisWorldN = Vector3.Transform(localLongAxis, p.Rotation);
            float aLen = axisWorldN.Length();
            axisWorldN = aLen > 1e-4f ? axisWorldN / aLen : Vector3.UnitX;

            ComputeWorldHalfExtents(in p, out Vector3 pWHe);
            float pBottomY = p.Position.Y - pWHe.Y;
            int k = 0;
            uint pid = p.PieceId;
            for (int e = adjHead[pieceIdx]; e >= 0; e = adjNext[e])
            {
                int b = adjBondIdx[e];
                if (bonds[b].IsActive == 0 || bonds[b].IntactCornerCount() == 0) continue;
                if (bonds[b].LoadRole != StructuralBondLoadRole.LoadBearingVerticalOrSeat) continue;
                int otherIdx = adjTo[e];
                if (otherIdx < 0 || visited[otherIdx] == 0 || pieces[otherIdx].State != RigidTimberState.StaticAnchored) continue;
                if (IsBareRebarMesh(otherIdx, pieceMaterialIds)) continue;

                // 5N1K Hata #7 (3-Kural Alt Tasiyici Filtresi — DUNYA Y ekseni ile!):
                // Ayni kottaki yatay komsu kiris/doseme yan baglari ve ustten binen elemanlar alt destek SAYILMAZ!
                // Monolitik kolon-kiris yan birlesimlerinde dikey/grounded elemanin tabaninin kiris tabaninin altinda olmasi yeterlidir.
                ref readonly RigidStructurePiece otherP = ref pieces[otherIdx];
                ComputeWorldHalfExtents(in otherP, out Vector3 otherWHe);
                float otherTopY = otherP.Position.Y + otherWHe.Y;
                float otherBottomY = otherP.Position.Y - otherWHe.Y;
                bool verticalOrGroundedBelow = otherP.Position.Y < p.Position.Y - 0.06f && otherBottomY < pBottomY - 0.05f;
                bool lowerBeamBelow = otherTopY <= pBottomY + 0.14f && otherP.Position.Y < p.Position.Y - 0.06f;

                bool ruleGrounded = (otherP.Flags & 2) != 0 && verticalOrGroundedBelow;
                bool allowMasonryAsVert = !((p.Kind == RigidTimberPieceKind.ConcreteElement || p.Kind == RigidTimberPieceKind.SteelHBeam) && beamLongHalf * 2f >= 2.40f);
                bool isVerticalSupport =
                    verticalOrGroundedBelow &&
                    (otherP.Kind == RigidTimberPieceKind.Post ||
                     (allowMasonryAsVert && otherP.Kind == RigidTimberPieceKind.MasonryBlock) ||
                     otherP.Kind == RigidTimberPieceKind.ShoringProp ||
                     ((otherP.Kind == RigidTimberPieceKind.ConcreteElement || otherP.Kind == RigidTimberPieceKind.SteelHBeam) &&
                      otherWHe.Y >= 0.45f && otherWHe.Y >= MathF.Min(otherWHe.X, otherWHe.Z) * 1.10f));
                bool ruleLowerMainBeam =
                    !isVerticalSupport &&
                    lowerBeamBelow &&
                    (otherP.Kind == RigidTimberPieceKind.ConcreteElement ||
                     otherP.Kind == RigidTimberPieceKind.SteelHBeam ||
                     otherP.Kind == RigidTimberPieceKind.Beam ||
                     otherP.Kind == RigidTimberPieceKind.TieBeam) &&
                    HasDirectLowerSupportAtPass(otherIdx, in otherP, pieces, bonds, visited, pieceMaterialIds);
                // Dik (perpendicular) ayni kat ana kiris mesneti (merdiven boslugu / tali kirisler icin):
                // Ayni dogrultudaki konsol devami (|Dot| >= 0.35f) kesinlikle RED;
                // yalnizca iki ucundan destekli (konsol olmayan) veya birlesim yakininda dusey mesnedi olan dik ana kiris kabul!
                bool isPerpMainBeamSameFloor = false;
                if (!ruleGrounded && !isVerticalSupport && !ruleLowerMainBeam &&
                    MathF.Abs(otherP.Position.Y - p.Position.Y) <= 0.35f &&
                    (otherP.Kind == RigidTimberPieceKind.ConcreteElement || otherP.Kind == RigidTimberPieceKind.SteelHBeam) &&
                    HasDirectLowerSupportAtPass(otherIdx, in otherP, pieces, bonds, visited, pieceMaterialIds))
                {
                    bool otherBothEnds = IsHorizontalBeamSupportedAtBothEnds(otherIdx, in otherP, pieces, bonds, visited, 0, pieceMaterialIds);
                    if (beamLongHalf * 2f <= 1.50f && otherBothEnds)
                    {
                        isPerpMainBeamSameFloor = true;
                    }
                    else if (IsHorizontalConcreteBeamOrSlab(in otherP, out bool otherIsSlab, out _, out Vector3 otherAxisW, out _, out _, out _) && !otherIsSlab)
                    {
                        float axisDot = MathF.Abs(Vector3.Dot(axisWorldN, otherAxisW));
                        if (axisDot < 0.35f && otherBothEnds)
                        {
                            isPerpMainBeamSameFloor = true;
                        }
                        else if ((p.Kind == RigidTimberPieceKind.ConcreteElement || p.Kind == RigidTimberPieceKind.SteelHBeam) &&
                                 MathF.Abs(otherP.Position.Y - p.Position.Y) <= 0.18f &&
                                 axisDot >= 0.92f)
                        {
                            // Ayni dogrultuda kesilmis (plateSegs >= 2) monolitik betonarme kiris surekliligi
                            isPerpMainBeamSameFloor = true;
                        }
                    }
                }
                if (!ruleGrounded && !isVerticalSupport && !ruleLowerMainBeam && !isPerpMainBeamSameFloor) continue;

                Vector3 localCent = bonds[b].PieceA == pid
                    ? 0.25f * (bonds[b].LocalA0 + bonds[b].LocalA1 + bonds[b].LocalA2 + bonds[b].LocalA3)
                    : 0.25f * (bonds[b].LocalB0 + bonds[b].LocalB1 + bonds[b].LocalB2 + bonds[b].LocalB3);
                float proj = Vector3.Dot(localCent, localLongAxis);
                // Gercek mesnet temas genisligi (rotasyonlu dunya XZ AABB projeksiyonu)
                float otherHalfAlong = MathF.Abs(axisWorldN.X) * otherWHe.X + MathF.Abs(axisWorldN.Z) * otherWHe.Z;
                float projMin = Math.Clamp(proj - otherHalfAlong, -beamLongHalf, beamLongHalf);
                float projMax = Math.Clamp(proj + otherHalfAlong, -beamLongHalf, beamLongHalf);
                InsertSortedFloat(sortedOut, ref k, projMin);
                if (projMax - projMin > 0.05f)
                {
                    InsertSortedFloat(sortedOut, ref k, projMax);
                }
            }
            return k;
        }

        /// <summary>
        /// 2. gecis (tali/ara kirislerin altindaki ana kiris dogrulamasi): yalnizca dogrudan zemine
        /// veya dikey tasiyici kolona/perdeye oturan ana kirisler gecerli alt destek sayilir.
        /// </summary>
        private static bool HasDirectLowerSupportAtPass(
            int beamIdx,
            in RigidStructurePiece beamP,
            Span<RigidStructurePiece> pieces,
            Span<CornerBond4Interface> bonds,
            byte[] visited,
            ReadOnlySpan<byte> pieceMaterialIds = default)
        {
            if ((beamP.Flags & 2) != 0) return true;
            int[] adjHead = _tlsAdjHead!;
            int[] adjNext = _tlsAdjNext!;
            int[] adjTo = _tlsAdjTo!;
            int[] adjBondIdx = _tlsAdjBondIdx!;
            ComputeWorldHalfExtents(in beamP, out Vector3 bWHe);
            float bBotY = beamP.Position.Y - bWHe.Y;
            bool allowMasonryAsVert = !((beamP.Kind == RigidTimberPieceKind.ConcreteElement || beamP.Kind == RigidTimberPieceKind.SteelHBeam) && MathF.Max(bWHe.X, bWHe.Z) * 2f >= 2.40f);

            for (int e = adjHead[beamIdx]; e >= 0; e = adjNext[e])
            {
                int b = adjBondIdx[e];
                if (bonds[b].IsActive == 0 || bonds[b].IntactCornerCount() == 0) continue;
                if (bonds[b].LoadRole != StructuralBondLoadRole.LoadBearingVerticalOrSeat) continue;
                int sIdx = adjTo[e];
                if (sIdx < 0 || visited[sIdx] == 0 || pieces[sIdx].State != RigidTimberState.StaticAnchored) continue;
                if (IsBareRebarMesh(sIdx, pieceMaterialIds)) continue;
                ref readonly RigidStructurePiece sp = ref pieces[sIdx];
                if (!allowMasonryAsVert && sp.Kind == RigidTimberPieceKind.MasonryBlock) continue;
                ComputeWorldHalfExtents(in sp, out Vector3 spWHe);
                if (sp.Position.Y >= beamP.Position.Y - 0.06f) continue;
                if ((sp.Position.Y - spWHe.Y) >= bBotY - 0.05f) continue;
                if ((sp.Flags & 2) != 0 ||
                    sp.Kind == RigidTimberPieceKind.Post ||
                    (allowMasonryAsVert && sp.Kind == RigidTimberPieceKind.MasonryBlock) ||
                    sp.Kind == RigidTimberPieceKind.ShoringProp ||
                    ((sp.Kind == RigidTimberPieceKind.ConcreteElement || sp.Kind == RigidTimberPieceKind.SteelHBeam) &&
                     spWHe.Y >= 0.45f && spWHe.Y >= MathF.Min(spWHe.X, spWHe.Z) * 1.10f))
                {
                    return true;
                }
            }
            return false;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void InsertSortedFloat(Span<float> arr, ref int count, float value)
        {
            if (count >= arr.Length)
            {
                // Kapasite dolsa bile en uc mesnet noktalarini ([min, max]) asla kaybetme!
                if (arr.Length > 0)
                {
                    if (value < arr[0]) arr[0] = value;
                    else if (value > arr[arr.Length - 1]) arr[arr.Length - 1] = value;
                }
                return;
            }
            int ins = count++;
            while (ins > 0 && arr[ins - 1] > value)
            {
                arr[ins] = arr[ins - 1];
                ins--;
            }
            arr[ins] = value;
        }

        private static bool HasActiveTemporaryPropOrFormwork(
            int pieceIdx,
            Span<RigidStructurePiece> pieces,
            Span<CornerBond4Interface> bonds,
            ReadOnlySpan<byte> pieceRoles,
            ReadOnlySpan<byte> pieceTempFlags)
        {
            int[] adjHead = _tlsAdjHead!;
            int[] adjNext = _tlsAdjNext!;
            int[] adjTo = _tlsAdjTo!;
            int[] adjBondIdx = _tlsAdjBondIdx!;
            for (int e = adjHead[pieceIdx]; e >= 0; e = adjNext[e])
            {
                int b = adjBondIdx[e];
                if (bonds[b].IsActive == 0 || bonds[b].IntactCornerCount() == 0) continue;
                int nb = adjTo[e];
                if (nb < 0 || pieces[nb].State != RigidTimberState.StaticAnchored) continue;
                if (IsTemporaryCenteringOrProp(in pieces[nb], nb, pieceRoles, pieceTempFlags))
                {
                    return true;
                }
            }
            return false;
        }

        private static bool IsHorizontalBeamSupportedAtBothEnds(
            int beamIdx,
            in RigidStructurePiece beam,
            Span<RigidStructurePiece> pieces,
            Span<CornerBond4Interface> bonds,
            byte[] visited,
            int depth = 0,
            ReadOnlySpan<byte> pieceMaterialIds = default)
        {
            if ((beam.Flags & RigidStructurePiece.FlagGroundedAnchor) != 0) return true;
            if (!IsHorizontalConcreteBeamOrSlab(in beam, out bool isSlab, out Vector3 localLong, out Vector3 axisW, out float longHalf, out _, out _) || isSlab)
            {
                return false;
            }
            Vector3 axN = axisW.LengthSquared() > 1e-6f ? Vector3.Normalize(axisW) : Vector3.UnitX;
            int[] adjHead = _tlsAdjHead!;
            int[] adjNext = _tlsAdjNext!;
            int[] adjTo = _tlsAdjTo!;
            int[] adjBondIdx = _tlsAdjBondIdx!;
            ComputeWorldHalfExtents(in beam, out Vector3 bWHe);
            float bBotY = beam.Position.Y - bWHe.Y;
            bool allowMasonryAsVert = !((beam.Kind == RigidTimberPieceKind.ConcreteElement || beam.Kind == RigidTimberPieceKind.SteelHBeam) && longHalf * 2f >= 2.40f);
            float minU = float.MaxValue;
            float maxU = float.MinValue;
            int supCount = 0;
            for (int e = adjHead[beamIdx]; e >= 0; e = adjNext[e])
            {
                int b = adjBondIdx[e];
                if (bonds[b].IsActive == 0 || bonds[b].IntactCornerCount() == 0) continue;
                if (bonds[b].LoadRole != StructuralBondLoadRole.LoadBearingVerticalOrSeat) continue;
                int sIdx = adjTo[e];
                if (sIdx < 0 || visited[sIdx] == 0 || pieces[sIdx].State != RigidTimberState.StaticAnchored) continue;
                if (IsBareRebarMesh(sIdx, pieceMaterialIds)) continue;
                ref readonly RigidStructurePiece sp = ref pieces[sIdx];
                if (!allowMasonryAsVert && sp.Kind == RigidTimberPieceKind.MasonryBlock) continue;
                ComputeWorldHalfExtents(in sp, out Vector3 spWHe);
                bool validVert =
                    (sp.Flags & RigidStructurePiece.FlagGroundedAnchor) != 0 ||
                    (sp.Position.Y < beam.Position.Y - 0.12f && (spWHe.Y >= 0.25f || (sp.Position.Y - spWHe.Y) <= bBotY - 0.15f));
                if (!validVert && depth == 0 &&
                    MathF.Abs(sp.Position.Y - beam.Position.Y) <= 0.35f &&
                    (sp.Kind == RigidTimberPieceKind.ConcreteElement || sp.Kind == RigidTimberPieceKind.SteelHBeam) &&
                    IsHorizontalConcreteBeamOrSlab(in sp, out bool spIsSlab, out _, out Vector3 spAxisW, out _, out _, out _) &&
                    !spIsSlab &&
                    MathF.Abs(Vector3.Dot(axN, spAxisW.LengthSquared() > 1e-6f ? Vector3.Normalize(spAxisW) : Vector3.UnitX)) < 0.35f &&
                    IsHorizontalBeamSupportedAtBothEnds(sIdx, in sp, pieces, bonds, visited, depth + 1, pieceMaterialIds))
                {
                    validVert = true;
                }
                if (!validVert) continue;
                float u = Vector3.Dot(sp.Position - beam.Position, axN);
                float uHalf = MathF.Abs(axN.X) * spWHe.X + MathF.Abs(axN.Z) * spWHe.Z;
                if (u - uHalf < minU) minU = u - uHalf;
                if (u + uHalf > maxU) maxU = u + uHalf;
                supCount++;
            }
            if (supCount == 0) return false;
            float leftCant = MathF.Max(0f, minU + longHalf);
            float rightCant = MathF.Max(0f, longHalf - maxU);
            return leftCant <= ConcreteCantileverLimitStandardM && rightCant <= ConcreteCantileverLimitStandardM;
        }

        private static bool HasLowerVerticalSupportUnderHorizontalMember(
            int beamIdx,
            in RigidStructurePiece beam,
            Vector3 beamWHe,
            Span<RigidStructurePiece> pieces,
            Span<CornerBond4Interface> bonds,
            byte[] visited,
            ReadOnlySpan<byte> pieceMaterialIds = default)
        {
            return IsHorizontalBeamSupportedAtBothEnds(beamIdx, in beam, pieces, bonds, visited, 0, pieceMaterialIds);
        }

        private static void CollectSlabSupportsBiaxial(
            int pieceIdx,
            in RigidStructurePiece p,
            Span<RigidStructurePiece> pieces,
            Span<CornerBond4Interface> bonds,
            byte[] visited,
            Span<float> projX,
            Span<float> projZ,
            Span<Vector2> supPts,
            out int kX,
            out int kZ,
            out int supCount,
            ReadOnlySpan<byte> pieceMaterialIds = default)
        {
            int[] adjHead = _tlsAdjHead!;
            int[] adjNext = _tlsAdjNext!;
            int[] adjTo = _tlsAdjTo!;
            int[] adjBondIdx = _tlsAdjBondIdx!;

            kX = 0;
            kZ = 0;
            supCount = 0;
            uint pid = p.PieceId;
            Quaternion invSlabRot = Quaternion.Inverse(p.Rotation);

            for (int e = adjHead[pieceIdx]; e >= 0; e = adjNext[e])
            {
                int b = adjBondIdx[e];
                if (bonds[b].IsActive == 0 || bonds[b].IntactCornerCount() == 0) continue;
                if (bonds[b].LoadRole != StructuralBondLoadRole.LoadBearingVerticalOrSeat) continue;
                int otherIdx = adjTo[e];
                if (otherIdx < 0 || visited[otherIdx] == 0 || pieces[otherIdx].State != RigidTimberState.StaticAnchored) continue;
                if (IsBareRebarMesh(otherIdx, pieceMaterialIds)) continue;

                ComputeWorldHalfExtents(in pieces[otherIdx], out Vector3 otherWHe);
                float pBotY = p.Position.Y - p.HalfExtents.Y;
                float otherBotY = pieces[otherIdx].Position.Y - otherWHe.Y;
                bool extendsBelowSlab = otherBotY <= pBotY + 0.05f &&
                                        pieces[otherIdx].Kind != RigidTimberPieceKind.MasonryBlock &&
                                        pieces[otherIdx].Kind != RigidTimberPieceKind.Plank &&
                                        pieces[otherIdx].Kind != RigidTimberPieceKind.SteelDeck &&
                                        pieces[otherIdx].Kind != RigidTimberPieceKind.RoofSheathing;
                if (pieces[otherIdx].Position.Y > p.Position.Y + 0.15f && !extendsBelowSlab) continue;

                // Faz S4 (HATA-3 Kesin Cozumu): Yatay kiris iki ucundan destekliyse tum govdesiyle mesnet olur;
                // konsol kaldiysa sadece altindaki gercek dusey kolon/duvar/zemin noktalarini izdusurur!
                bool otherIsVerticalOrGrounded =
                    (pieces[otherIdx].Flags & RigidStructurePiece.FlagGroundedAnchor) != 0 ||
                    otherWHe.Y >= MathF.Max(otherWHe.X, otherWHe.Z) * 0.65f;
                if (!otherIsVerticalOrGrounded && !IsHorizontalBeamSupportedAtBothEnds(otherIdx, in pieces[otherIdx], pieces, bonds, visited, 0, pieceMaterialIds))
                {
                    float beamBotY = pieces[otherIdx].Position.Y - otherWHe.Y;
                    for (int be = adjHead[otherIdx]; be >= 0; be = adjNext[be])
                    {
                        int bb = adjBondIdx[be];
                        if (bonds[bb].IsActive == 0 || bonds[bb].IntactCornerCount() == 0) continue;
                        if (bonds[bb].LoadRole != StructuralBondLoadRole.LoadBearingVerticalOrSeat) continue;
                        int sIdx = adjTo[be];
                        if (sIdx < 0 || visited[sIdx] == 0 || pieces[sIdx].State != RigidTimberState.StaticAnchored) continue;
                        if (IsBareRebarMesh(sIdx, pieceMaterialIds)) continue;
                        ref readonly RigidStructurePiece sp = ref pieces[sIdx];
                        if (sp.Kind == RigidTimberPieceKind.MasonryBlock) continue;
                        ComputeWorldHalfExtents(in sp, out Vector3 spWHe);
                        bool validVert =
                            (sp.Flags & RigidStructurePiece.FlagGroundedAnchor) != 0 ||
                            (sp.Position.Y < pieces[otherIdx].Position.Y - 0.12f && (spWHe.Y >= 0.25f || (sp.Position.Y - spWHe.Y) <= beamBotY - 0.15f));
                        if (!validVert) continue;
                        Vector3 slc = Vector3.Transform(sp.Position - p.Position, invSlabRot);
                        float sxMin = Math.Clamp(slc.X - spWHe.X, -p.HalfExtents.X, p.HalfExtents.X);
                        float sxMax = Math.Clamp(slc.X + spWHe.X, -p.HalfExtents.X, p.HalfExtents.X);
                        float szMin = Math.Clamp(slc.Z - spWHe.Z, -p.HalfExtents.Z, p.HalfExtents.Z);
                        float szMax = Math.Clamp(slc.Z + spWHe.Z, -p.HalfExtents.Z, p.HalfExtents.Z);
                        InsertSortedFloat(projX, ref kX, sxMin);
                        if (sxMax - sxMin > 0.05f) InsertSortedFloat(projX, ref kX, sxMax);
                        InsertSortedFloat(projZ, ref kZ, szMin);
                        if (szMax - szMin > 0.05f) InsertSortedFloat(projZ, ref kZ, szMax);
                        if (supCount < supPts.Length) supPts[supCount++] = new Vector2(slc.X, slc.Z);
                    }
                    continue;
                }

                Vector3 localCent = bonds[b].PieceA == pid
                    ? 0.25f * (bonds[b].LocalA0 + bonds[b].LocalA1 + bonds[b].LocalA2 + bonds[b].LocalA3)
                    : 0.25f * (bonds[b].LocalB0 + bonds[b].LocalB1 + bonds[b].LocalB2 + bonds[b].LocalB3);

                float otherHx = MathF.Max(pieces[otherIdx].HalfExtents.X, otherWHe.X * 0.5f);
                float otherHz = MathF.Max(pieces[otherIdx].HalfExtents.Z, otherWHe.Z * 0.5f);
                float xMin = Math.Clamp(localCent.X - otherHx, -p.HalfExtents.X, p.HalfExtents.X);
                float xMax = Math.Clamp(localCent.X + otherHx, -p.HalfExtents.X, p.HalfExtents.X);
                float zMin = Math.Clamp(localCent.Z - otherHz, -p.HalfExtents.Z, p.HalfExtents.Z);
                float zMax = Math.Clamp(localCent.Z + otherHz, -p.HalfExtents.Z, p.HalfExtents.Z);

                InsertSortedFloat(projX, ref kX, xMin);
                if (xMax - xMin > 0.05f) InsertSortedFloat(projX, ref kX, xMax);
                InsertSortedFloat(projZ, ref kZ, zMin);
                if (zMax - zMin > 0.05f) InsertSortedFloat(projZ, ref kZ, zMax);
                if (supCount < supPts.Length)
                {
                    supPts[supCount++] = new Vector2(localCent.X, localCent.Z);
                }
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static float ComputeMaxGap(Span<float> sortedProj, int count)
        {
            float maxGap = 0f;
            for (int i = 0; i + 1 < count; i++)
            {
                float g = sortedProj[i + 1] - sortedProj[i];
                if (g > maxGap) maxGap = g;
            }
            return maxGap;
        }

        private static float ComputeMaxCornerOutsideDistance2D(
            ReadOnlySpan<Vector2> corners,
            ReadOnlySpan<Vector2> hull,
            int hullCount)
        {
            if (hullCount < 3) return float.MaxValue;
            float maxDist = 0f;
            for (int c = 0; c < corners.Length; c++)
            {
                Vector2 pt = corners[c];
                bool inside = true;
                float bestSq = float.MaxValue;
                for (int h = 0; h < hullCount; h++)
                {
                    Vector2 a = hull[h];
                    Vector2 b = hull[(h + 1) % hullCount];
                    if (Cross2D(a, b, pt) < -1e-4f) inside = false;
                    Vector2 cp = ClosestPointOnSegment2D(pt, a, b);
                    float dSq = Vector2.DistanceSquared(pt, cp);
                    if (dSq < bestSq) bestSq = dSq;
                }
                if (!inside)
                {
                    float d = MathF.Sqrt(bestSq);
                    if (d > maxDist) maxDist = d;
                }
            }
            return maxDist;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool IsFoundationSlabOrStemBase(
            in RigidStructurePiece p,
            int pieceIndex,
            ReadOnlySpan<byte> pieceMaterialIds,
            ReadOnlySpan<byte> pieceRoles,
            in Vector3 worldHe)
        {
            byte matId = (uint)pieceIndex < (uint)pieceMaterialIds.Length ? pieceMaterialIds[pieceIndex] : (byte)0;
            byte roleByte = (uint)pieceIndex < (uint)pieceRoles.Length ? pieceRoles[pieceIndex] : (byte)0;
            StructuralPieceKind sKind = StructuralPieceSaveMigration.ResolvePieceStructuralKind(in p, matId, roleByte);
            if (sKind is StructuralPieceKind.ConcreteFoundationSlab or StructuralPieceKind.ConcreteStemWall)
            {
                return true;
            }
            // Gomulu betonarme pabuclar ve bakim basamaklari (<= 1.30m toplam yukseklik, worldHe.Y <= 0.65m):
            // Gercek kat kolonlari >= 2.30m (worldHe.Y >= 1.15m) oldugu icin 0.65m altindaki pabuclar da temel altligidir.
            return StructuralPieceKindCodec.IsConcreteKind(sKind) && worldHe.Y <= 0.65f;
        }

        private static void EnsureScratchBuffers(int n, int bondCount)
        {
            int nodeCap = NextPowerOfTwo(n, 1024);
            if (_tlsQueue == null || _tlsQueue.Length < n) _tlsQueue = new int[nodeCap];
            if (_tlsVisited == null || _tlsVisited.Length < n) _tlsVisited = new byte[nodeCap];
            if (_tlsAccumLoadKg == null || _tlsAccumLoadKg.Length < n) _tlsAccumLoadKg = new double[nodeCap];
            if (_tlsAccumLateralN == null || _tlsAccumLateralN.Length < n) _tlsAccumLateralN = new Vector3[nodeCap];
            if (_tlsIslandPieces == null || _tlsIslandPieces.Length < n) _tlsIslandPieces = new int[nodeCap];
            if (_tlsAdjHead == null || _tlsAdjHead.Length < n) _tlsAdjHead = new int[nodeCap];
            if (_tlsDownSupportCount == null || _tlsDownSupportCount.Length < n) _tlsDownSupportCount = new int[nodeCap];
            if (_tlsTopDownOrder == null || _tlsTopDownOrder.Length < n) _tlsTopDownOrder = new int[nodeCap];

            int reqHashCap = Math.Max(1024, n * 2);
            if (_tlsHashKeys == null || _tlsHashKeys.Length < reqHashCap)
            {
                int cap = NextPowerOfTwo(reqHashCap, 2048);
                _tlsHashKeys = new uint[cap];
                _tlsHashVals = new int[cap];
                _tlsHashStamps = new int[cap];
                _tlsHashGen = 0;
            }

            int reqBonds = Math.Max(1024, bondCount);
            if (_tlsIslandBondIdx == null || _tlsIslandBondIdx.Length < reqBonds)
            {
                int bondCap = NextPowerOfTwo(reqBonds, 1024);
                _tlsIslandBondIdx = new int[bondCap];
                _tlsIslandBondIdxA = new int[bondCap];
                _tlsIslandBondIdxB = new int[bondCap];
            }

            int reqEdges = reqBonds * 2;
            if (_tlsAdjNext == null || _tlsAdjNext.Length < reqEdges)
            {
                int edgeCap = NextPowerOfTwo(reqEdges, 2048);
                _tlsAdjNext = new int[edgeCap];
                _tlsAdjTo = new int[edgeCap];
                _tlsAdjBondIdx = new int[edgeCap];
            }
        }
    }
}
