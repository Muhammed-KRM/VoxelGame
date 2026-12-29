#nullable enable
using System;
using System.Numerics;
using System.Runtime.CompilerServices;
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
            int totalWoken = 0;
            Span<Vector2> supportPts = stackalloc Vector2[128];
            Span<Vector2> hullPts = stackalloc Vector2[128];

            // Kaskad dongusu (maks 4 tur: bir sutun/kiris kirilinca ustundeki parcalar da ayni olayda uyanir!)
            for (int cascade = 0; cascade < 4; cascade++)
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

                            visited[otherIdx] = 1;
                            queue[qTail++] = otherIdx;
                        }
                    }
                }

                // 3) Zemine yolu kesilen parcalari aninda DynamicActive uyandir!
                int wokenThisRound = 0;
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
                        bool isGroundedSlab = p.Kind == RigidTimberPieceKind.ConcreteElement &&
                                              p.HalfExtents.Y <= MathF.Min(p.HalfExtents.X, p.HalfExtents.Z) * 0.45f;
                        if (isGroundedSlab)
                        {
                            Vector3 ax = Vector3.Transform(Vector3.UnitX, p.Rotation) * p.HalfExtents.X;
                            Vector3 az = Vector3.Transform(Vector3.UnitZ, p.Rotation) * p.HalfExtents.Z;
                            AddSupportPointCompressed(supportPts, hullPts, ref supportCount, new Vector2(p.Position.X - ax.X - az.X, p.Position.Z - ax.Z - az.Z));
                            AddSupportPointCompressed(supportPts, hullPts, ref supportCount, new Vector2(p.Position.X + ax.X - az.X, p.Position.Z + ax.Z - az.Z));
                            AddSupportPointCompressed(supportPts, hullPts, ref supportCount, new Vector2(p.Position.X + ax.X + az.X, p.Position.Z + ax.Z + az.Z));
                            AddSupportPointCompressed(supportPts, hullPts, ref supportCount, new Vector2(p.Position.X - ax.X + az.X, p.Position.Z - ax.Z + az.Z));
                        }
                        else
                        {
                            AddSupportPointCompressed(supportPts, hullPts, ref supportCount, new Vector2(p.Position.X, p.Position.Z));
                        }
                    }
                    else
                    {
                        superMass += p.MassKg;
                        superComX += p.Position.X * p.MassKg;
                        superComZ += p.Position.Z * p.MassKg;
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

                    if (hullCount == 1)
                    {
                        nearestSupport = hullPts[0];
                        tipVec = com - nearestSupport;
                        shouldOverturn = tipVec.Length() >= 0.75f;
                    }
                    else if (hullCount == 2)
                    {
                        nearestSupport = ClosestPointOnSegment2D(com, hullPts[0], hullPts[1]);
                        tipVec = com - nearestSupport;
                        // Iki direk arasindaki duz duvarin CoM'u dogru uzerindedir (mesafe ~0m -> yikilmaz);
                        // yan tarafa desteksiz >= 0.45m tasarsa devrilir!
                        shouldOverturn = tipVec.Length() >= 0.45f;
                    }
                    else if (hullCount == 3)
                    {
                        Vector2 p0 = hullPts[0], p1 = hullPts[1], p2 = hullPts[2];
                        nearestSupport = ClosestPointOnTriangle2D(com, p0, p1, p2);
                        float outDist = Vector2.Distance(com, nearestSupport);
                        Vector2 postCentroid = (p0 + p1 + p2) / 3.0f;

                        // En uzun kenara (kesilen 4. kosenin karsisindaki diyagonal hipotenuse) gore ic guvenlik payini olc:
                        // - Gercek 3 direkli L-duvarda superCom hipotenusun > 0.85m ICINDEDIR -> ASLA yikilmaz!
                        // - 4 koseli bir binanin 1 kose sutunu kesildiginde ust yapi CoM'u diyagonal sinirin ustune/disina (inwardMargin <= 0.25m) duser -> kesilen koseye devrilir!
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

                        if (outDist >= 0.35f)
                        {
                            shouldOverturn = true;
                            tipVec = com - nearestSupport;
                        }
                        else if (inwardMargin <= 0.25f)
                        {
                            shouldOverturn = true;
                            tipVec = com - postCentroid;
                            if (tipVec.LengthSquared() < 1e-4f) tipVec = -inwardNormal;
                        }
                    }
                    else if (hullCount >= 4)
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

                        if (!strictlyInsideOrOnBoundary && bestDistSq >= 0.35f * 0.35f)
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
                        }
                    }
                }

                // 3.5) Tek ucu desteksiz kalan yatay duvar kutukleri, kirisler, doseme kalaslari & egimli cati kaplamalari
                for (int ip = 0; ip < islandPieceCount; ip++)
                {
                    int i = islandPieces[ip];
                    if (visited[i] == 0) continue;
                    ref RigidStructurePiece p = ref pieces[i];
                    if (p.State != RigidTimberState.StaticAnchored) continue;

                    bool isPlankOrSheathing = p.Kind == RigidTimberPieceKind.Plank || p.Kind == RigidTimberPieceKind.RoofSheathing;
                    if (!isPlankOrSheathing && (p.Flags & 2) != 0) continue;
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

                    double factor = dc <= 1 ? 0.55 : (1.0 / dc);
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
            if (count <= 0) return 0;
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
                for (int i = 0; i < unique; i++) hull[i] = pts[i];
                return unique;
            }

            int k = 0;
            for (int i = 0; i < unique; i++)
            {
                while (k >= 2 && Cross2D(hull[k - 2], hull[k - 1], pts[i]) <= 1e-5f)
                {
                    k--;
                }
                hull[k++] = pts[i];
            }

            int lowerSize = k + 1;
            for (int i = unique - 2; i >= 0; i--)
            {
                while (k >= lowerSize && Cross2D(hull[k - 2], hull[k - 1], pts[i]) <= 1e-5f)
                {
                    k--;
                }
                hull[k++] = pts[i];
            }

            return k - 1;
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
            MortarType selfMortar = ResolvePieceMortarType(in self, idx, pieceMortarTypes, bonds);
            float selfCure = ResolvePieceCureRatio(idx, pieceCureRatios01);

            hasLintelOrArchSupport = selfRole == StructuralElementRole.StoneOrWoodLintel;
            hasCenteringOrFormwork = false;
            hasKeystoneLocked = selfRole == StructuralElementRole.ArchKeystone;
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

                StructuralElementRole nbRole = ResolvePieceRole(in pieces[nb], nb, pieceRoles);
                if (nbRole == StructuralElementRole.ArchKeystone ||
                    pieces[nb].Kind == RigidTimberPieceKind.ArchKeystone ||
                    bonds[b].Joinery == TimberJoineryKind.KeystoneLock)
                {
                    hasKeystoneLocked = true;
                    hasLintelOrArchSupport = true;
                }
            }
            isRunningBondStaggered = staggeredLowerMasonryCount >= 1;

            if (hasDirectLowerSupport)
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
                Span<int> archQueue = stackalloc int[32];
                Span<int> abutmentNodes = stackalloc int[16];
                int archCount = 0;
                int abutmentCount = 0;
                archQueue[archCount++] = idx;

                float minX = self.Position.X, maxX = self.Position.X;
                float minY = self.Position.Y, maxY = self.Position.Y;
                float minZ = self.Position.Z, maxZ = self.Position.Z;
                double sumLoadKg = 0.0;
                hasKeystoneLocked = false;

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
                    if (aRole == StructuralElementRole.ArchKeystone)
                    {
                        int intactLinks = 0;
                        for (int e = adjHead[a]; e >= 0; e = adjNext[e])
                        {
                            int b = adjBondIdx[e];
                            if (bonds[b].IsActive != 0 && bonds[b].IntactCornerCount() > 0)
                            {
                                int nb = adjTo[e];
                                if (nb >= 0 && pieces[nb].State == RigidTimberState.StaticAnchored)
                                {
                                    intactLinks++;
                                }
                            }
                        }
                        if (intactLinks >= 2 || ap.NotchFlags == TimberJoineryKind.KeystoneLock)
                        {
                            hasKeystoneLocked = true;
                            hasLintelOrArchSupport = true;
                        }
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
