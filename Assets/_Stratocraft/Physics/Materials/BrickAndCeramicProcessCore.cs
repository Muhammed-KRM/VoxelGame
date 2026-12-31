#nullable enable
using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Stratocraft.Core.Logging;

namespace Stratocraft.Physics.Materials
{
    /// <summary>
    /// Faz U4 (DOK1 İP-3, DOK4 §5): Ahşap tuğla ve kavisli kiremit kalıbı türleri.
    /// Kalıp ASLA fırına girmez; yalnızca açık ateşe atılırsa yanarak yok olur.
    /// </summary>
    public enum BrickMoldKind : byte
    {
        BrickMold1 = 0,
        BrickMold4 = 1,
        BrickMold6 = 2,
        CurvedTileMold = 3
    }

    /// <summary>
    /// Faz U4: Tuğla / kiremit kalıplama aşama makinesi.
    /// </summary>
    public enum BrickMoldState : byte
    {
        None = 0,
        Placed = 1,
        Sanded = 2,
        ClayFilled = 3,
        StruckFlat = 4,
        Demolded = 5
    }

    /// <summary>
    /// Faz U4: Clamp Kiln / MasonryKiln pişirme sonucu.
    /// </summary>
    public enum KilnFiringOutcome : byte
    {
        NotFired = 0,
        UnderfiredSoft = 1,
        ProperlyFiredTerracotta = 2,
        OverfiredClinker = 3
    }

    /// <summary>
    /// Faz U4: Isıtılmış (> 900 °C) demir/çelik dövme ve kaynak hedef ürünü.
    /// </summary>
    public enum SteelForgeProductKind : byte
    {
        SteelRebarBundle = 0,
        SteelHBeam = 1
    }

    /// <summary>
    /// Faz U4: Cam potası ergitme adımı durum kodu.
    /// </summary>
    public enum GlassMeltStatus : byte
    {
        InvalidMix = 0,
        MissingPotashFluxRequires1700C = 1,
        MissingBellowsOrBelowTemp = 2,
        MeltingInProgress = 3,
        MoltenReadyToCast = 4
    }

    /// <summary>
    /// Faz U4 (DOK1 §3.1 Aşama 1 &amp; §3.2): Kil yoğurma teknesi (Tempering Pit) durumu.
    /// Tuğla/kiremit: 2× Kil + 1× Kum + Su. Kerpiç (Adobe): 2× Kil + 1× Saman/Lif + 0.5× Kum + Su.
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    public struct ClayTemperBatch
    {
        public float ClayLumpUnits;
        public float SandPileUnits;
        public float StrawFiberUnits;
        public float KneadProgress01;
        public bool HasWater;
        public bool IsAdobeMix;

        public readonly bool HasValidRecipeProportions
        {
            get
            {
                if (!HasWater || ClayLumpUnits < 2.0f - 1e-4f)
                    return false;

                float batches = ClayLumpUnits * 0.5f;
                if (IsAdobeMix)
                    return StrawFiberUnits + 1e-4f >= batches && SandPileUnits + 1e-4f >= (0.5f * batches);

                return SandPileUnits + 1e-4f >= batches;
            }
        }

        public readonly bool IsFullyTempered => HasValidRecipeProportions && KneadProgress01 >= 0.999f;

        /// <summary>
        /// Yetersiz yoğurma veya ham kil basımı fırında +%15..%20 çatlama riski bırakır (U3-9).
        /// </summary>
        public readonly float UnderTemperedCrackRisk01
        {
            get
            {
                if (!HasValidRecipeProportions || KneadProgress01 <= 1e-4f)
                    return 0.20f;
                if (KneadProgress01 >= 0.999f)
                    return 0.0f;
                return 0.15f + 0.05f * (1.0f - Math.Clamp(KneadProgress01, 0f, 1f));
            }
        }
    }

    /// <summary>
    /// Faz U4 (DOK1 §3.1 Aşama 2): Tekli/çoklu ahşap tuğla veya kiremit kalıbı durumu (0-GC).
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    public struct BrickMoldInstance
    {
        public BrickMoldKind MoldKind;
        public BrickMoldState State;
        public bool WasSanded;
        public bool IsAdobeBatch;
        public bool UnderTemperedRisk;
        public bool IsDestroyedByFire;
        public float UnderTemperedCrackRisk01;
        public int PressSequence;
    }

    /// <summary>
    /// Kalıbı ters çevirip çıkarma (Demold) çıktısı (0-GC).
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    public readonly struct DemoldResult
    {
        public readonly int IntactGreenCount;
        public readonly int RuinedStuckCount;
        public readonly int ReturnedClayLumpCount;
        public readonly bool SkippedSandingWarning;
        public readonly bool MoldRemainsIntact;

        public DemoldResult(
            int intactGreenCount,
            int ruinedStuckCount,
            int returnedClayLumpCount,
            bool skippedSandingWarning,
            bool moldRemainsIntact)
        {
            IntactGreenCount = intactGreenCount;
            RuinedStuckCount = ruinedStuckCount;
            ReturnedClayLumpCount = returnedClayLumpCount;
            SkippedSandingWarning = skippedSandingWarning;
            MoldRemainsIntact = moldRemainsIntact;
        }
    }

    /// <summary>
    /// Faz U4 (DOK1 §3.1 Aşama 3 &amp; §3.2): Kurutma rafı veya açık hava hack sırasındaki tekil yeşil tuğla/kerpiç/kiremit yuvası (0-GC).
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    public struct DryingBrickSlot
    {
        public bool IsAdobe;
        public bool IsTile;
        public bool IsSheltered;
        public bool IsCracked;
        public bool IsMelted;
        public bool UnderTemperedRisk;
        public float Moisture01;
        public float TempC;
        public float UnderTemperedCrackRisk01;

        public static DryingBrickSlot CreateGreen(
            bool isAdobe,
            bool isTile,
            bool isSheltered = false,
            float initialTempC = 20.0f,
            bool underTemperedRisk = false,
            float underTemperedCrackRisk01 = 0.0f)
        {
            return new DryingBrickSlot
            {
                IsAdobe = isAdobe,
                IsTile = isTile,
                IsSheltered = isSheltered,
                IsCracked = false,
                IsMelted = false,
                UnderTemperedRisk = underTemperedRisk,
                Moisture01 = BrickAndCeramicProcessCore.InitialGreenMoisture01,
                TempC = initialTempC,
                UnderTemperedCrackRisk01 = underTemperedRisk
                    ? Math.Clamp(underTemperedCrackRisk01 > 0f ? underTemperedCrackRisk01 : 0.15f, 0f, 0.50f)
                    : 0f
            };
        }

        /// <summary>
        /// Pişmiş tuğla/kiremit için fırına buhar patlaması riski olmadan girebilir mi (&lt;= %8 nem, ideal %5).
        /// </summary>
        public readonly bool IsSafeForKilnWithoutSteamRisk =>
            !IsAdobe && !IsCracked && !IsMelted && Moisture01 <= BrickAndCeramicProcessCore.KilnSafeMoistureThreshold01;

        /// <summary>
        /// Tam kurumuş yeşil tuğla / kiremit (&lt;= %5.05 nem).
        /// </summary>
        public readonly bool IsFullyDriedForKiln =>
            !IsAdobe && !IsCracked && !IsMelted && Moisture01 <= BrickAndCeramicProcessCore.DryTargetMoistureBrickTile01 + 1e-4f;

        /// <summary>
        /// Kerpiç (Adobe) fırına girmez; güneşte %6 ve altına indiğinde kullanıma hazırdır (DOK1 §3.2).
        /// </summary>
        public readonly bool IsFinishedAdobeBrick =>
            IsAdobe && !IsCracked && !IsMelted && Moisture01 <= BrickAndCeramicProcessCore.DryTargetMoistureAdobe01 + 1e-4f;
    }

    /// <summary>
    /// Tek adımlık kurutma değerlendirme sonucu (0-GC).
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    public readonly struct DryingStepOutcome
    {
        public readonly bool JustReachedTargetDryness;
        public readonly bool JustMeltedFromRain;
        public readonly bool JustCrackedFromFrost;
        public readonly int ReturnedClayLumps;

        public DryingStepOutcome(
            bool justReachedTargetDryness,
            bool justMeltedFromRain,
            bool justCrackedFromFrost,
            int returnedClayLumps)
        {
            JustReachedTargetDryness = justReachedTargetDryness;
            JustMeltedFromRain = justMeltedFromRain;
            JustCrackedFromFrost = justCrackedFromFrost;
            ReturnedClayLumps = returnedClayLumps;
        }
    }

    /// <summary>
    /// Buhar patlaması veya kırılmadan çıkan tuğla molozu (BrickRubble — U3-14).
    /// Grobeton / yol dolgusu / drenaj agregası olarak yeniden kullanılır; yapısal tuğla duvar örmede kullanılamaz.
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    public readonly struct BrickRubbleBatch
    {
        public readonly int UnitCount;

        public bool IsReusableConcreteAggregate => UnitCount > 0;
        public bool CanUseInStructuralMasonry => false;

        public BrickRubbleBatch(int unitCount)
        {
            UnitCount = Math.Max(0, unitCount);
        }
    }

    /// <summary>
    /// Faz U4 (DOK1 §3.1 Aşama 4–5, U3-2, U3-6..8, U3-12..14): Clamp Kiln ve kalıcı MasonryKiln pişirme/soğutma kaydı (0-GC).
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    public struct ClampKilnRecord
    {
        public int TotalLoadedBricks;
        public int WetBricksAboveSafeThreshold;
        public int UnderTemperedBrickCount;
        public int FuelUnitsLoaded;
        public int FuelUnitsConsumed;

        public bool IsTileBatch;
        public bool IsPermanentMasonryKiln;
        public bool MudSealed;
        public bool IsLit;
        public bool IsFiringComplete;
        public bool HasWetBrickSteamWarning;
        public bool SteamSpallingOccurred;

        public float AverageWetMoisture01;
        public float AverageUnderTemperedRisk01;
        public float CurrentTempC;
        public float PeakTempC;
        public float FiringProgress01;
        public float CoolDownTempC;

        public KilnFiringOutcome Outcome;
        public int GoodFiredCount;
        public int ClinkerBrickCount;
        public int UnderfiredBrickCount;
        public int BrickRubbleCount;
        public int WarpedLossCount;
        public int WoodAshEmitted;
        public int RemainingToUnload;
        public bool HasBellowsOrCoal;
        public bool IsReFiringUnderfired;

        /// <summary>
        /// Kaynak uyumluluğu yönlendiricisi: Kanonik <see cref="BrickAndCeramicProcessCore.KilnSafeMoistureThreshold01"/> (&gt; %8 nem)
        /// eşiğini aşan ıslak tuğla sayısını (<see cref="WetBricksAboveSafeThreshold"/>) döndürür/atar (0 ek bellek).
        /// </summary>
        public int WetBricksAbove10Pct
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            readonly get => WetBricksAboveSafeThreshold;
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            set => WetBricksAboveSafeThreshold = value;
        }

        public readonly BrickRubbleBatch RubbleBatch => new BrickRubbleBatch(BrickRubbleCount);
    }

    /// <summary>
    /// Fırından tuğla çıkarma girişimi sonucu (0-GC).
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    public readonly struct KilnUnloadAttemptResult
    {
        public readonly bool Succeeded;
        public readonly int UnloadedCount;
        public readonly float BurnDamageHp;
        public readonly bool DroppedHotBrick;
        public readonly int RemainingInKiln;

        public KilnUnloadAttemptResult(
            bool succeeded,
            int unloadedCount,
            float burnDamageHp,
            bool droppedHotBrick,
            int remainingInKiln)
        {
            Succeeded = succeeded;
            UnloadedCount = unloadedCount;
            BurnDamageHp = burnDamageHp;
            DroppedHotBrick = droppedHotBrick;
            RemainingInKiln = remainingInKiln;
        }
    }

    /// <summary>
    /// Faz U4 (DOK1 §3.3): Taş ocağında QuarryFeatherAndWedges ile kaba blok koparma durumu (0-GC).
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    public struct QuarryWedgeSplitState
    {
        public int DrilledHoleCount;
        public int RequiredHoleCount;
        public int HammerStrikes;
        public int RequiredStrikes;
        public bool WedgesInserted;
        public bool HasSplitRoughBlock;

        public static QuarryWedgeSplitState CreateDefault(int requiredHoles = 4, int requiredStrikes = 6)
        {
            return new QuarryWedgeSplitState
            {
                DrilledHoleCount = 0,
                RequiredHoleCount = Math.Max(2, requiredHoles),
                HammerStrikes = 0,
                RequiredStrikes = Math.Max(2, requiredStrikes),
                WedgesInserted = false,
                HasSplitRoughBlock = false
            };
        }
    }

    /// <summary>
    /// Faz U4 (DOK1 §3.3, KN-11): Taşçı sehpasında kaba ocak bloğunun 4 yüzünü keski + çekiç ile yontma durumu (0-GC).
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    public struct Ashlar4FaceState
    {
        public bool HasRoughQuarryBlock;
        public byte DressedFaceMask; // bit0..bit3 = 4 yan yüz
        public float FaceProgress0;
        public float FaceProgress1;
        public float FaceProgress2;
        public float FaceProgress3;
        public int StoneChipsProduced;
        public bool IsCompletedAshlar;

        public readonly int DressedFaceCount
        {
            get
            {
                int mask = DressedFaceMask & 0x0F;
                int c = 0;
                while (mask != 0)
                {
                    c += mask & 1;
                    mask >>= 1;
                }
                return c;
            }
        }
    }

    /// <summary>
    /// Faz U4 (DOK1 §3.3, DOK3 §3.3): Odun külü Potaslı cam potası ergitme, döküm, tavlama (annealing) ve kurşun/demir çerçeveleme durumu (0-GC).
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    public struct PotashGlassBatch
    {
        public float FineSandUnits;
        public float PotashUnits;
        public float LimeUnits;
        public float FurnaceTempC;
        public float MeltProgress01;
        public float AnnealProgress01;
        public bool HasBellowsDraft;
        public bool IsCastOnTable;
        public bool IsShatteredThermalShock;
        public bool IsFramedWithHardware;
        public bool IsCompletedGlassPane;
    }

    /// <summary>
    /// Faz U4 (DOK1 §3.3, KN-11): &gt; 900 °C kızgın sarı sıcaklıkta çelik donatı veya H-kiriş dövme/kaynak durumu (0-GC).
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    public struct HeatedSteelForgeState
    {
        public SteelForgeProductKind ProductKind;
        public int IronStockUnits;
        public float CurrentTempC;
        public int StrikesCompleted;
        public int RequiredStrikes;
        public bool IsCompleted;
    }

    /// <summary>
    /// Faz U4 (DOK1 İP-3, DOK3 §3, DOK4 §5): Tuğla, kerpiç, kiremit kalıplama-kurutma-pişirme,
    /// kesme taş 4-yüz yontma, odun külü potaslı cam ve &gt; 900 °C sıcak çelik dövme saf C# 0-GC çekirdeği.
    /// </summary>
    public static class BrickAndCeramicProcessCore
    {
        public const string LogTag = "[U4-BRICK]";

        public const float InitialGreenMoisture01 = 0.22f;
        public const float DryTargetMoistureBrickTile01 = 0.05f;
        public const float DryTargetMoistureAdobe01 = 0.06f;
        public const float KilnSafeMoistureThreshold01 = 0.08f;

        public const float WaterSmokingZoneMinTempC = 100.0f;
        public const float WetBrickSteamSpallTempC = 120.0f;
        public const float WaterSmokingZoneMaxTempC = 204.0f;

        public const float SunnyDryDurationSeconds = 900.0f;
        public const float BrazierDryDurationSeconds = 360.0f;
        public const float DryingHeatSourceRadiusM = 4.0f;
        public const float BrazierHeatDryMultiplier = 2.5f;
        public const float SubZeroEvaporationMultiplier = 0.10f;
        public const float RainMoistureGainPerSec = 0.001f;
        public const float RainMeltMoistureThreshold01 = 0.35f;

        public const float FreezeTempThresholdC = 0.0f;
        public const float FreezeMoistureThreshold01 = 0.10f;

        public const int TemperingPitOutputCount = 4;
        public const float TemperingPitHoldDurationSec = 3.50f;
        public const float TemperingPitHoldCreativeDurationSec = 0.50f;
        public const float SingleHoldMoldDurationSec = 2.50f;
        public const float SingleHoldMoldCreativeDurationSec = 0.50f;
        public const float DropImmunityDurationSec = 2.0f;
        public const float GreenBrickCrushImpactSpeedMps = 2.2f;
        public const float MinClampKilnSpacingMeters = 2.2f;
        public const float TorchDrenchedWetnessThreshold01 = 0.70f;
        public const float ClampKilnRainExtinguishThreshold01 = 0.45f;
        public const float ClampKilnTntBlastRadiusM = 3.5f;
        public const float ClampKilnTntBurnDamageHp = 8.0f;

        public const int MinClampKilnBricks = 16;
        public const int MaxClampKilnBricks = 64;
        public const int BricksPerFuelUnit = 4;
        public const float PermanentMasonryKilnFuelFactor = 0.60f;

        public const float AmbientBaselineTempC = 20.0f;
        public const float UnsealedClampMaxTempC = 720.0f;
        public const float StandardKilnTargetTempC = 950.0f;
        public const float OverfireClinkerTempC = 1400.0f;
        public const float OverfireWarpLossRatio = 0.25f;
        public const float ClampKilnFiringDurationSec = 1080.0f;
        public const float KilnCooldownDecayRatePerSec = 0.0046f;

        public const float HotKilnBurnTempThresholdC = 80.0f;
        public const float SafeBareHandUnloadTempC = 65.0f;
        public const float BareHandBurnDamageHp = 8.0f;

        public const int MaxHandGreenBrickCarry = 4;
        public const int HackBoardGreenBrickCapacity = 4;
        public const int BrickHodUnloadCapacity = 12;
        public const int WheelbarrowBrickUnloadCapacity = 36;

        public const float PureSilicaMeltingTempC = 1700.0f;
        public const float PotashGlassMinMeltTempC = 1150.0f;
        public const float PotashGlassMaxMeltTempC = 1350.0f;
        public const float MaxSafeGlassCoolingRateCPerSec = 45.0f;

        public const float MinSteelForgingYellowHeatC = 900.0f;

        // =====================================================================
        // 1. KİL YOĞURMA (TEMPERING PIT)
        // =====================================================================

        /// <summary>
        /// Yoğurma teknesinde basılı tutma (3–4 sn) ile kil hamuru kıvamını ilerletir.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool StepClayTempering(
            ref ClayTemperBatch batch,
            float kneadDurationSec,
            float requiredTotalSeconds = 3.5f,
            bool emitLog = false)
        {
            if (!batch.HasValidRecipeProportions || kneadDurationSec <= 0f)
                return false;

            float prev = batch.KneadProgress01;
            float rate = 1.0f / MathF.Max(0.5f, requiredTotalSeconds);
            batch.KneadProgress01 = Math.Clamp(prev + kneadDurationSec * rate, 0f, 1f);

            if (emitLog && prev < 0.999f && batch.KneadProgress01 >= 0.999f && RevisionDiagnosticLogger.Enabled)
            {
                RevisionDiagnosticLogger.LogEvent(
                    LogTag,
                    nameof(StepClayTempering),
                    $"stage=Temper isAdobe={batch.IsAdobeMix} progress=1.00");
            }
            return true;
        }

        // =====================================================================
        // 2. AHŞAP TUĞLA / KAVİSLİ KİREMİT KALIBI (MOLDING)
        // =====================================================================

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int GetMoldUnitCapacity(BrickMoldKind kind) => kind switch
        {
            BrickMoldKind.BrickMold1 => 1,
            BrickMoldKind.BrickMold4 => 4,
            BrickMoldKind.BrickMold6 => 6,
            BrickMoldKind.CurvedTileMold => 1,
            _ => 1
        };

        /// <summary>
        /// Ahşap kalıplar ASLA fırına girmez (DOK1 §3.1 Aşama 2).
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool CanLoadMoldIntoKiln(in BrickMoldInstance mold)
        {
            _ = mold;
            return false;
        }

        /// <summary>
        /// Kalıp yalnızca açık ateşe/fırın alevine kasten atılırsa ahşap olduğu için yanar (U3-4).
        /// </summary>
        public static void TossMoldIntoOpenFire(ref BrickMoldInstance mold, bool emitLog = false)
        {
            mold.IsDestroyedByFire = true;
            mold.State = BrickMoldState.None;
            mold.WasSanded = false;

            if (emitLog && RevisionDiagnosticLogger.Enabled)
            {
                RevisionDiagnosticLogger.LogWarning(
                    LogTag,
                    nameof(TossMoldIntoOpenFire),
                    $"stage=Mold op=BurnedInFire kind={mold.MoldKind}");
            }
        }

        /// <summary>
        /// Alan C.4 (Q-C4): Birebir gercek malzeme maliyeti (1->1, 4->4, 6->6, Tile->1; indirim YOK, zaman tasarrufu!).
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int ComputeMoldMaterialCost(BrickMoldKind kind) => GetMoldUnitCapacity(kind);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool TryPlaceMold(ref BrickMoldInstance mold, BrickMoldKind kind)
        {
            if (mold.IsDestroyedByFire)
                return false;

            int seq = mold.PressSequence;
            mold = new BrickMoldInstance
            {
                MoldKind = kind,
                State = BrickMoldState.Placed,
                WasSanded = false,
                IsAdobeBatch = false,
                UnderTemperedRisk = false,
                IsDestroyedByFire = false,
                UnderTemperedCrackRisk01 = 0f,
                PressSequence = seq
            };
            return true;
        }

        /// <summary>
        /// Alan C.4 (Q-C4): Tek kesintisiz 2.50s [E] basili tutma ile otomatik kumlama + kil basma + siyirma + cikarma (0-GC).
        /// </summary>
        public static bool TryCompleteAtomicMoldHold(
            ref BrickMoldInstance mold,
            bool isAdobeMix,
            bool usedRawClay,
            Span<DryingBrickSlot> outGreenUnits,
            out DemoldResult result,
            float ambientTempC = AmbientBaselineTempC,
            bool isSheltered = false,
            bool emitLog = false)
        {
            result = default;
            if (mold.IsDestroyedByFire)
                return false;
            if (mold.MoldKind == BrickMoldKind.CurvedTileMold && isAdobeMix)
                return false;

            mold.WasSanded = true;
            mold.IsAdobeBatch = isAdobeMix;
            mold.UnderTemperedRisk = usedRawClay;
            mold.UnderTemperedCrackRisk01 = usedRawClay ? 0.20f : 0.0f;
            mold.State = BrickMoldState.StruckFlat;
            return TryDemold(ref mold, outGreenUnits, out result, ambientTempC, isSheltered, emitLog);
        }

        /// <summary>
        /// Kalıba kil hamuru basar. Kumlama (Sanded) atlanmışsa engellemez, ancak çıkarırken %50 yapışma uyarısı üretir (U3-1).
        /// Kavisli kiremit kalıbına kerpiç (Adobe) basılmaz (DOK1 §3.2).
        /// </summary>
        public static bool TryFillMoldWithClay(
            ref BrickMoldInstance mold,
            bool isAdobeMix,
            float temperProgress01,
            out bool skippedSandingWarning)
        {
            skippedSandingWarning = false;
            if (mold.IsDestroyedByFire)
                return false;
            if (mold.State != BrickMoldState.Placed && mold.State != BrickMoldState.Sanded && mold.State != BrickMoldState.Demolded)
                return false;
            if (mold.MoldKind == BrickMoldKind.CurvedTileMold && isAdobeMix)
                return false;

            if (mold.State == BrickMoldState.Demolded)
            {
                mold.WasSanded = false;
            }

            skippedSandingWarning = !mold.WasSanded;
            mold.IsAdobeBatch = isAdobeMix;
            float clampedTemper = Math.Clamp(temperProgress01, 0f, 1f);
            mold.UnderTemperedRisk = clampedTemper < 0.999f;
            mold.UnderTemperedCrackRisk01 = clampedTemper <= 1e-4f
                ? 0.20f
                : (clampedTemper >= 0.999f ? 0.0f : 0.15f + 0.05f * (1.0f - clampedTemper));
            mold.State = BrickMoldState.ClayFilled;
            return true;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool TryStrikeFlat(ref BrickMoldInstance mold)
        {
            if (mold.IsDestroyedByFire || mold.State != BrickMoldState.ClayFilled)
                return false;

            mold.State = BrickMoldState.StruckFlat;
            return true;
        }

        /// <summary>
        /// Kalıbı ters çevirip yukarı çeker. Kalıp sağlam şekilde elde/masada kalır (fırına girmez).
        /// Kumlama atlandıysa tuğlaların %50'si kalıba yapışıp bozulur ve ClayLump olarak geri döner (U3-1).
        /// </summary>
        public static bool TryDemold(
            ref BrickMoldInstance mold,
            Span<DryingBrickSlot> outGreenUnits,
            out DemoldResult result,
            float ambientTempC = 20.0f,
            bool isSheltered = false,
            bool emitLog = false)
        {
            if (mold.IsDestroyedByFire || mold.State != BrickMoldState.StruckFlat)
            {
                result = default;
                return false;
            }

            int capacity = GetMoldUnitCapacity(mold.MoldKind);
            bool skippedSand = !mold.WasSanded;
            int ruined = 0;
            if (skippedSand)
            {
                if (capacity >= 2)
                {
                    ruined = capacity / 2; // 4 -> 2 (%50), 6 -> 3 (%50)
                }
                else
                {
                    // Tekli kalıpta ilk kumsuz basımda yapışır, ardışık basımlarda tam %50 ortalamayı korur
                    ruined = (mold.PressSequence & 1) == 0 ? 1 : 0;
                }
            }

            int intact = capacity - ruined;
            if (outGreenUnits.Length < intact)
            {
                result = default;
                return false;
            }

            bool isTile = mold.MoldKind == BrickMoldKind.CurvedTileMold;
            for (int i = 0; i < intact; i++)
            {
                outGreenUnits[i] = DryingBrickSlot.CreateGreen(
                    isAdobe: mold.IsAdobeBatch,
                    isTile: isTile,
                    isSheltered: isSheltered,
                    initialTempC: ambientTempC,
                    underTemperedRisk: mold.UnderTemperedRisk,
                    underTemperedCrackRisk01: mold.UnderTemperedCrackRisk01);
            }

            mold.PressSequence++;
            mold.State = BrickMoldState.Demolded;
            mold.WasSanded = false;

            result = new DemoldResult(
                intactGreenCount: intact,
                ruinedStuckCount: ruined,
                returnedClayLumpCount: ruined,
                skippedSandingWarning: skippedSand,
                moldRemainsIntact: true);

            if (emitLog && RevisionDiagnosticLogger.Enabled)
            {
                RevisionDiagnosticLogger.LogEvent(
                    LogTag,
                    nameof(TryDemold),
                    $"stage=Mold kind={mold.MoldKind} intact={intact} stuckLoss={ruined} moisture={InitialGreenMoisture01:F2}");
            }

            return true;
        }

        // =====================================================================
        // 3. KURUTMA RAFI / HACK SIRA FİZİĞİ (YAĞMUR ERİME & DON ÇATLAMA)
        // =====================================================================

        /// <summary>
        /// Tek bir kurutma yuvasını (yeşil tuğla, kerpiç veya kiremit) zaman adımında ilerletir (0-GC).
        /// - Güneşli havada ~90 sn'de %22 -&gt; %5 kurur; yanan mangal/fırın yakınında 2.5× hızlanır.
        /// - Üstü örtüsüzken yağmur yağarsa nem +0.001/sn artar; &gt;= 0.35 olduğunda eriyip ClayLump'a döner (U3-3).
        /// - T &lt; 0 °C ve Moisture01 &gt; 0.10 ise donarak çatlar (U3-10; ısı kaynağı yakınında korunur).
        /// </summary>
        public static DryingStepOutcome StepDryingSlot(
            ref DryingBrickSlot slot,
            float dtSeconds,
            float ambientTempC,
            bool isRaining,
            bool nearLitHeatSource = false,
            float rainIntensity01 = 1.0f,
            bool emitLog = false,
            float extraSpeedMultiplier = 1.0f)
        {
            if (dtSeconds <= 0f || slot.IsMelted || slot.IsCracked)
                return default;

            float effectiveTempC = nearLitHeatSource ? MathF.Max(ambientTempC + 18.0f, 16.0f) : ambientTempC;
            slot.TempC = effectiveTempC;

            float targetFloor = DryTargetMoistureBrickTile01;
            float readyThreshold = slot.IsAdobe ? DryTargetMoistureAdobe01 : DryTargetMoistureBrickTile01;
            bool wasReadyBefore = slot.Moisture01 <= readyThreshold + 1e-4f;

            // 1) Örtüsüz yağmur: nem yükselir (+0.001/s), >= 0.35 eriyip ClayLump döner
            if (isRaining && !slot.IsSheltered && rainIntensity01 > 0f)
            {
                float clampedRain = Math.Clamp(rainIntensity01, 0.1f, 3.0f);
                slot.Moisture01 += RainMoistureGainPerSec * clampedRain * dtSeconds;
                if (slot.Moisture01 >= RainMeltMoistureThreshold01)
                {
                    slot.IsMelted = true;
                    if (emitLog && RevisionDiagnosticLogger.Enabled)
                    {
                        RevisionDiagnosticLogger.LogWarning(
                            LogTag,
                            nameof(StepDryingSlot),
                            $"stage=RainMelt moisture={slot.Moisture01:F3} tempC={effectiveTempC:F1} loss=1");
                    }
                    return new DryingStepOutcome(
                        justReachedTargetDryness: false,
                        justMeltedFromRain: true,
                        justCrackedFromFrost: false,
                        returnedClayLumps: 1);
                }
            }
            else if (slot.Moisture01 > targetFloor)
            {
                // 2) Buharlaşma ile kuruma
                float baseDryRatePerSec = (InitialGreenMoisture01 - DryTargetMoistureBrickTile01) / SunnyDryDurationSeconds;
                float envMult;
                if (effectiveTempC < FreezeTempThresholdC)
                {
                    envMult = SubZeroEvaporationMultiplier; // Kışın < 0°C'de 0.1x (U3-10)
                }
                else
                {
                    // 0°C -> 0.45x, 20°C -> 1.0x, 35°C -> 1.30x
                    envMult = Math.Clamp(0.45f + (effectiveTempC / 20.0f) * 0.55f, 0.45f, 1.35f);
                }

                if (nearLitHeatSource)
                {
                    envMult *= BrazierHeatDryMultiplier;
                }
                if (extraSpeedMultiplier > 1.0f)
                {
                    envMult *= extraSpeedMultiplier;
                }

                slot.Moisture01 = MathF.Max(targetFloor, slot.Moisture01 - baseDryRatePerSec * envMult * dtSeconds);
            }

            // 3) Don çatlağı kuralı: < 0°C && Moisture01 > 0.10
            if (effectiveTempC < FreezeTempThresholdC && slot.Moisture01 > FreezeMoistureThreshold01)
            {
                slot.IsCracked = true;
                if (emitLog && RevisionDiagnosticLogger.Enabled)
                {
                    RevisionDiagnosticLogger.LogWarning(
                        LogTag,
                        nameof(StepDryingSlot),
                        $"stage=FreezeCrack moisture={slot.Moisture01:F3} tempC={effectiveTempC:F1} loss=1");
                }
                return new DryingStepOutcome(
                    justReachedTargetDryness: false,
                    justMeltedFromRain: false,
                    justCrackedFromFrost: true,
                    returnedClayLumps: 0);
            }

            bool isReadyNow = slot.Moisture01 <= readyThreshold + 1e-4f;
            bool justFinished = !wasReadyBefore && isReadyNow;
            if (justFinished && emitLog && RevisionDiagnosticLogger.Enabled)
            {
                RevisionDiagnosticLogger.LogEvent(
                    LogTag,
                    nameof(StepDryingSlot),
                    $"stage=Dry isAdobe={slot.IsAdobe} isTile={slot.IsTile} moisture={slot.Moisture01:F3} tempC={effectiveTempC:F1} loss=0");
            }

            return new DryingStepOutcome(
                justReachedTargetDryness: justFinished,
                justMeltedFromRain: false,
                justCrackedFromFrost: false,
                returnedClayLumps: 0);
        }

        /// <summary>
        /// Alan C.5 (Q-C5): Yerde duran yas tugla kendi kendine ezilmez; dokunulmazlik suresi dolunca
        /// yalnizca [G] firlatma veya &gt;= 2.2 m/s darbede ezilir.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool ShouldCrushDroppedGreenBrick(float dropImmunityTimer, bool isIntentionalThrow, float impactSpeedMps)
            => dropImmunityTimer <= 0f && (isIntentionalThrow || impactSpeedMps >= GreenBrickCrushImpactSpeedMps);

        /// <summary>
        /// Alan C.6 (Q-C8): 3x8 = 24 yuvali kurutma rafinin kesin 3B yuva merkezlerini hesaplar (0 mm gomulme).
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void GetDryingRackSlotLocalPose(int slotIndex, out float xCenter, out float shelfTopY, out float zCenter)
        {
            int s = Math.Clamp(slotIndex, 0, 23);
            int tier = s / 8;
            int local = s % 8;
            int row = local / 4;
            int col = local % 4;
            shelfTopY = 0.491f + tier * 0.46f;
            xCenter = -0.57f + col * 0.38f;
            zCenter = row == 0 ? -0.30f : 0.30f;
        }

        /// <summary>
        /// Alan C.7 (Q-C9): 8 Bofor ve ustu firtinada yatay savrulan yagmurun islattigi dis 12 yuva (col==0 veya col==3).
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool IsDryingRackSlotOuterWindExposed(int slotIndex)
        {
            int col = (Math.Clamp(slotIndex, 0, 23) % 8) % 4;
            return col == 0 || col == 3;
        }

        /// <summary>
        /// Alan C.7 (Q-C9): Firtina (&gt;= 8 Bft + yagmur) altinda once korunakli ic 12 yuva (col==1,2) secilir.
        /// </summary>
        public static int SelectDryingRackSlotIndex(ReadOnlySpan<byte> occupied, bool isHighWindStorm)
        {
            int len = Math.Min(occupied.Length, 24);
            if (isHighWindStorm)
            {
                for (int s = 0; s < len; s++)
                {
                    if (occupied[s] == 0 && !IsDryingRackSlotOuterWindExposed(s))
                        return s;
                }
            }
            for (int s = 0; s < len; s++)
            {
                if (occupied[s] == 0)
                    return s;
            }
            return -1;
        }

        /// <summary>
        /// Alan C.6 (Q-C8): Kurutma rafi yikiminda 2 ahsap kazik + islak -> kil + kuru -> Floor/Ceil.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void ComputeDryingRackCollapseYield(
            int wetCount,
            int dryCount,
            out int woodenStakes,
            out int returnedClayLumps,
            out int intactDryBricks,
            out int brickRubbleCount)
        {
            int w = Math.Max(0, wetCount);
            int d = Math.Max(0, dryCount);
            woodenStakes = 2;
            returnedClayLumps = w;
            intactDryBricks = d / 2;
            brickRubbleCount = (d + 1) / 2;
        }

        /// <summary>
        /// Alan C.7: Nem durumuna gore gorsel renk kodu (#4A3321 / #8F6B46 / #D6B682 / #5A544E).
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static string GetDryingBrickColorHex(in DryingBrickSlot slot)
        {
            if (slot.IsCracked) return "#5A544E";
            if (slot.Moisture01 > 0.14f) return "#4A3321";
            if (slot.Moisture01 > KilnSafeMoistureThreshold01) return "#8F6B46";
            return "#D6B682";
        }

        /// <summary>
        /// Yaş / pişmemiş yeşil tuğlayı taşırken düşürme veya sert darbe durumunda:
        /// - &gt; %6 nem veya pişmemiş kil -&gt; ClayLump (SubId=0)
        /// - Tam kuru kerpiç (AdobeBrick) -&gt; BrickRubble (145) (Q-C7)
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool DropWetGreenBrickToClayLump(ref DryingBrickSlot slot, out int returnedClayLumps)
            => DropWetGreenBrickToClayLump(ref slot, out returnedClayLumps, out _);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool DropWetGreenBrickToClayLump(
            ref DryingBrickSlot slot,
            out int returnedClayLumps,
            out int returnedBrickRubble)
        {
            if (slot.IsMelted)
            {
                returnedClayLumps = 0;
                returnedBrickRubble = 0;
                return false;
            }

            if (slot.Moisture01 > DryTargetMoistureAdobe01 || !slot.IsAdobe)
            {
                slot.IsMelted = true;
                returnedClayLumps = 1;
                returnedBrickRubble = 0;
                return true;
            }

            // Tam kuru kerpic sert dusunce kirilir -> BrickRubble (145) (Q-C7)
            slot.IsCracked = true;
            returnedClayLumps = 0;
            returnedBrickRubble = 1;
            return true;
        }

        /// <summary>
        /// Sıvasız kerpiç (Adobe) dış duvarda yağmur altında zamanla aşınır (DOK1 §3.2).
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float StepUnplasteredAdobeRainErosion(
            float currentIntegrity01,
            bool isRainingUnsheltered,
            bool hasLimeOrMudPlasterCoat,
            float dtSeconds)
        {
            float clamped = Math.Clamp(currentIntegrity01, 0f, 1f);
            if (!isRainingUnsheltered || hasLimeOrMudPlasterCoat || dtSeconds <= 0f)
                return clamped;

            return MathF.Max(0f, clamped - 0.0025f * dtSeconds);
        }

        // =====================================================================
        // 4. CLAMP KILN & MASONRY KILN PİŞİRME, BUHAR PATLAMASI, SOĞUMA & KÜL
        // =====================================================================

        private const string MsgKilnRejectBurning = "Yanan fırına yeni tuğla yüklenemez.";
        private const string MsgKilnRejectCompleted = "Pişirim tamamlandı; önce pişmiş tuğlaları boşaltın.";
        private const string MsgKilnRejectMudSealed = "Çamur sıvalı fırına tuğla eklenemez; önce dış sıvayı açın.";
        private const string MsgKilnRejectFull = "Fırın kapasitesi dolu (64/64).";
        private const string MsgKilnRejectAdobe = "Kerpiç (Adobe) güneşte kurutulur; fırına konulamaz.";
        private const string MsgKilnRejectDamaged = "Çatlamış veya yağmurda erimiş tuğla fırına yüklenemez.";
        private const string MsgKilnRejectMixedTileAndBrick = "Aynı fırın partisinde tuğla ve kavisli kiremit karıştırılamaz.";
        private const string MsgKilnLoadedDryOk = "Kuru tuğla fırına güvenle dizildi (<=%8 nem).";
        private const string MsgKilnLoadedWetSteamRisk =
            "UYARI: Islak tuğla yüklendi (>%8 nem)! 100–204°C su-buharı (water-smoking) evresinde buhar patlaması ve çatlama riski!";

        /// <summary>
        /// Kerpiç (Adobe), çatlamış veya erimiş tuğla fırına konulamaz.
        /// Nemli (&gt; %8, <see cref="KilnSafeMoistureThreshold01"/>) yeşil tuğla konulabilir ancak
        /// 100–204 °C su-buharı (water-smoking) evresinde buhar patlaması uyarısı üretir (U3-2, #23).
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool CanLoadSlotIntoKiln(in DryingBrickSlot slot, out bool wetSteamWarning)
        {
            wetSteamWarning = false;
            if (slot.IsAdobe || slot.IsCracked || slot.IsMelted)
                return false;

            wetSteamWarning = slot.Moisture01 > KilnSafeMoistureThreshold01;
            return true;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static ClampKilnFsmState GetClampKilnFsmState(in ClampKilnRecord kiln) =>
            ClampKilnEvaluator.ResolveState(in kiln);

        /// <summary>
        /// Sahada boş (0 tuğla, 0 yakıt, sıvasız) yeni bir Clamp Kiln (veya kalıcı MasonryKiln) kaydı başlatır (0-GC).
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static ClampKilnRecord CreateEmptyClampKiln(bool isPermanentMasonryKiln = false)
        {
            return new ClampKilnRecord
            {
                IsPermanentMasonryKiln = isPermanentMasonryKiln,
                MudSealed = isPermanentMasonryKiln,
                CurrentTempC = AmbientBaselineTempC,
                PeakTempC = AmbientBaselineTempC,
                CoolDownTempC = AmbientBaselineTempC,
                Outcome = KilnFiringOutcome.NotFired
            };
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void EnsureAmbientBaselineIfUntouched(ref ClampKilnRecord kiln)
        {
            if (!kiln.IsLit && !kiln.IsFiringComplete && kiln.CurrentTempC <= 0f)
            {
                kiln.CurrentTempC = AmbientBaselineTempC;
                kiln.PeakTempC = AmbientBaselineTempC;
                kiln.CoolDownTempC = AmbientBaselineTempC;
            }
        }

        /// <summary>
        /// Boş veya kısmen dolu bir <see cref="ClampKilnRecord"/> içine tekil bir tuğla/kiremit yuvasını artımlı olarak yükler (0-GC).
        /// - &lt;= %8 (<see cref="KilnSafeMoistureThreshold01"/>) kuru tuğlaları temiz şekilde yükler.
        /// - &gt; %8 ıslak tuğlaları <see cref="ClampKilnRecord.WetBricksAboveSafeThreshold"/> ve
        ///   <see cref="ClampKilnRecord.HasWetBrickSteamWarning"/> ile işaretleyip açık 100–204 °C buhar patlaması riski uyarısı döndürür.
        /// </summary>
        public static bool TryLoadBrickIntoClampKiln(
            ref ClampKilnRecord kiln,
            in DryingBrickSlot slot,
            out string rejectOrStatusMsg)
        {
            if (kiln.IsLit)
            {
                rejectOrStatusMsg = MsgKilnRejectBurning;
                return false;
            }
            if (kiln.IsFiringComplete)
            {
                rejectOrStatusMsg = MsgKilnRejectCompleted;
                return false;
            }
            if (!kiln.IsPermanentMasonryKiln && kiln.MudSealed)
            {
                rejectOrStatusMsg = MsgKilnRejectMudSealed;
                return false;
            }
            if (kiln.TotalLoadedBricks >= MaxClampKilnBricks)
            {
                rejectOrStatusMsg = MsgKilnRejectFull;
                return false;
            }
            if (!CanLoadSlotIntoKiln(in slot, out bool isWet))
            {
                rejectOrStatusMsg = slot.IsAdobe ? MsgKilnRejectAdobe : MsgKilnRejectDamaged;
                return false;
            }
            if (kiln.TotalLoadedBricks > 0 && kiln.IsTileBatch != slot.IsTile)
            {
                rejectOrStatusMsg = MsgKilnRejectMixedTileAndBrick;
                return false;
            }

            EnsureAmbientBaselineIfUntouched(ref kiln);

            if (kiln.TotalLoadedBricks == 0)
            {
                kiln.IsTileBatch = slot.IsTile;
            }

            kiln.TotalLoadedBricks++;

            if (slot.UnderTemperedRisk)
            {
                float risk = slot.UnderTemperedCrackRisk01 > 0f ? slot.UnderTemperedCrackRisk01 : 0.15f;
                float prevRiskSum = kiln.AverageUnderTemperedRisk01 * kiln.UnderTemperedBrickCount;
                kiln.UnderTemperedBrickCount++;
                kiln.AverageUnderTemperedRisk01 = (prevRiskSum + risk) / kiln.UnderTemperedBrickCount;
            }

            if (isWet)
            {
                // R2-QC3: Sogumus ocaga yeni islak tugla yuklenirse buhar patlamasi bayragi tazelenir!
                if (!kiln.IsLit && kiln.CurrentTempC < WetBrickSteamSpallTempC)
                {
                    kiln.SteamSpallingOccurred = false;
                }
                float prevWetSum = kiln.AverageWetMoisture01 * kiln.WetBricksAboveSafeThreshold;
                kiln.WetBricksAboveSafeThreshold++;
                kiln.AverageWetMoisture01 = (prevWetSum + slot.Moisture01) / kiln.WetBricksAboveSafeThreshold;
                kiln.HasWetBrickSteamWarning = true;
                rejectOrStatusMsg = MsgKilnLoadedWetSteamRisk;
                return true;
            }

            rejectOrStatusMsg = MsgKilnLoadedDryOk;
            return true;
        }

        /// <summary>
        /// Boş veya kısmen dolu Clamp Kiln'e eldeki tuğla/kiremit istifini (ör. 4 adet) toplu yükler (0-GC, DOK4 §2.3.A).
        /// <paramref name="batchMoisture01"/> &gt; %8 ve <paramref name="confirmWetLoadOverride"/> == false ise
        /// ilk basışta yüklemez ve <paramref name="requiresWetSteamWarning"/> = true ile 100–204 °C buhar patlaması uyarısı ister.
        /// </summary>
        public static bool TryLoadBricksIntoClampKiln(
            ref ClampKilnRecord kiln,
            int brickCount,
            float batchMoisture01,
            bool isTileBatch,
            bool confirmWetLoadOverride,
            out bool requiresWetSteamWarning)
        {
            requiresWetSteamWarning = false;
            if (brickCount <= 0 || kiln.IsLit || kiln.IsFiringComplete)
                return false;
            if (!kiln.IsPermanentMasonryKiln && kiln.MudSealed)
                return false;
            if (kiln.TotalLoadedBricks + brickCount > MaxClampKilnBricks)
                return false;
            if (kiln.TotalLoadedBricks > 0 && kiln.IsTileBatch != isTileBatch)
                return false;

            float clampedMoisture = Math.Clamp(batchMoisture01, 0f, 1f);
            bool isWet = clampedMoisture > KilnSafeMoistureThreshold01;
            if (isWet && !confirmWetLoadOverride)
            {
                requiresWetSteamWarning = true;
                return false;
            }

            EnsureAmbientBaselineIfUntouched(ref kiln);

            if (kiln.TotalLoadedBricks == 0)
            {
                kiln.IsTileBatch = isTileBatch;
            }

            kiln.TotalLoadedBricks += brickCount;
            if (isWet)
            {
                // R2-QC3: Sogumus ocaga yeni islak tugla yuklenirse buhar patlamasi bayragi tazelenir!
                if (!kiln.IsLit && kiln.CurrentTempC < WetBrickSteamSpallTempC)
                {
                    kiln.SteamSpallingOccurred = false;
                }
                float prevWetSum = kiln.AverageWetMoisture01 * kiln.WetBricksAboveSafeThreshold;
                kiln.WetBricksAboveSafeThreshold += brickCount;
                kiln.AverageWetMoisture01 = (prevWetSum + clampedMoisture * brickCount) / kiln.WetBricksAboveSafeThreshold;
                kiln.HasWetBrickSteamWarning = true;
                requiresWetSteamWarning = true;
            }

            return true;
        }

        /// <summary>
        /// Alan C.10 (R2-QC1): Yanmayan, pismemis ve sivasiz ClampKiln icinden pismemis tuglalari nem/risk oranini koruyarak geri alir.
        /// </summary>
        public static bool TryWithdrawUnfiredBricksFromClampKiln(
            ref ClampKilnRecord kiln,
            int maxWithdrawCount,
            out int withdrawnCount,
            out bool isTileBatch,
            out float avgMoisture01)
        {
            withdrawnCount = 0;
            isTileBatch = kiln.IsTileBatch;
            avgMoisture01 = DryTargetMoistureBrickTile01;
            if (kiln.IsLit || kiln.IsFiringComplete || (!kiln.IsPermanentMasonryKiln && kiln.MudSealed) || kiln.TotalLoadedBricks <= 0 || maxWithdrawCount <= 0)
                return false;

            withdrawnCount = Math.Min(maxWithdrawCount, kiln.TotalLoadedBricks);
            int prevTotal = kiln.TotalLoadedBricks;
            int wetToRemove = Math.Clamp(
                (int)MathF.Round((float)kiln.WetBricksAboveSafeThreshold * withdrawnCount / prevTotal),
                0,
                Math.Min(withdrawnCount, kiln.WetBricksAboveSafeThreshold));
            int dryRemoved = withdrawnCount - wetToRemove;
            avgMoisture01 = ((wetToRemove * kiln.AverageWetMoisture01) + (dryRemoved * DryTargetMoistureBrickTile01)) / withdrawnCount;
            kiln.WetBricksAboveSafeThreshold -= wetToRemove;
            if (kiln.WetBricksAboveSafeThreshold <= 0)
            {
                kiln.WetBricksAboveSafeThreshold = 0;
                kiln.AverageWetMoisture01 = 0f;
                kiln.HasWetBrickSteamWarning = false;
            }

            int utToRemove = Math.Clamp(
                (int)MathF.Round((float)kiln.UnderTemperedBrickCount * withdrawnCount / prevTotal),
                0,
                Math.Min(withdrawnCount, kiln.UnderTemperedBrickCount));
            kiln.UnderTemperedBrickCount -= utToRemove;
            if (kiln.UnderTemperedBrickCount <= 0)
            {
                kiln.UnderTemperedBrickCount = 0;
                kiln.AverageUnderTemperedRisk01 = 0f;
            }

            kiln.TotalLoadedBricks -= withdrawnCount;
            if (kiln.TotalLoadedBricks <= 0)
            {
                kiln.TotalLoadedBricks = 0;
                kiln.FiringProgress01 = 0f;
                kiln.SteamSpallingOccurred = false;
                kiln.IsReFiringUnderfired = false;
            }
            return true;
        }

        /// <summary>
        /// Alan C.13 (Q-C16): Sivasiz ve kalici olmayan ClampKiln yagmur siddeti &gt;= 0.45 iken soner, yakit ve ilerleme yariya iner.
        /// </summary>
        public static bool TryApplyRainToClampKiln(ref ClampKilnRecord kiln, float rainIntensity01)
        {
            if (!kiln.IsLit || kiln.IsFiringComplete || kiln.IsPermanentMasonryKiln || kiln.MudSealed)
                return false;
            if (rainIntensity01 < ClampKilnRainExtinguishThreshold01)
                return false;

            kiln.IsLit = false;
            kiln.FuelUnitsLoaded /= 2;
            kiln.FiringProgress01 *= 0.5f;
            return true;
        }

        /// <summary>
        /// Alan C.13 (Q-C16): Dinamit (TNT 147) patlamasinda her durumdaki ocak enkaz oranlari.
        /// </summary>
        public static void TryDetonateTntOnClampKiln(
            ref ClampKilnRecord kiln,
            out int brickRubbleOut,
            out int clayLumpOut,
            out float blastBurnDamageHp,
            out float blastRadiusM)
        {
            int count = kiln.IsFiringComplete ? Math.Max(0, kiln.RemainingToUnload) : Math.Max(0, kiln.TotalLoadedBricks);
            bool hotOrLit = kiln.IsLit || kiln.CurrentTempC >= SafeBareHandUnloadTempC || kiln.CoolDownTempC >= SafeBareHandUnloadTempC;
            if (hotOrLit)
            {
                brickRubbleOut = (int)MathF.Round(count * 0.60f);
                clayLumpOut = 0;
                blastBurnDamageHp = ClampKilnTntBurnDamageHp;
                blastRadiusM = ClampKilnTntBlastRadiusM;
            }
            else
            {
                brickRubbleOut = (int)MathF.Round(count * 0.50f);
                clayLumpOut = count - brickRubbleOut;
                blastBurnDamageHp = 0f;
                blastRadiusM = ClampKilnTntBlastRadiusM;
            }
            kiln.IsLit = false;
            kiln.FuelUnitsLoaded = 0;
            kiln.TotalLoadedBricks = 0;
            kiln.RemainingToUnload = 0;
            kiln.WetBricksAboveSafeThreshold = 0;
            kiln.HasWetBrickSteamWarning = false;
            kiln.CurrentTempC = AmbientBaselineTempC;
            kiln.CoolDownTempC = AmbientBaselineTempC;
        }

        /// <summary>
        /// Ateşlenmemiş fırının açık kemerli ateş ağzına odun/kömür yakıtı ekler (0-GC).
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool TryAddFuelToClampKiln(ref ClampKilnRecord kiln, int units)
        {
            if (units <= 0 || kiln.IsLit || kiln.IsFiringComplete)
                return false;

            EnsureAmbientBaselineIfUntouched(ref kiln);
            kiln.FuelUnitsLoaded += units;
            return true;
        }

        /// <summary>
        /// Ateşlenmemiş sahra fırınının (Clamp Kiln) dış kabuğuna çamur sıva uygular veya daha fazla tuğla dizmek için sıvayı açar (0-GC).
        /// Çamur sıva olmadan fırın 720 °C'de kalır; sıvalı fırın 950 °C terakota pişirim sıcaklığına ulaşır.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool TryMudSealClampKiln(ref ClampKilnRecord kiln)
        {
            if (kiln.IsLit || kiln.IsFiringComplete || kiln.IsPermanentMasonryKiln)
                return false;
            if (!kiln.MudSealed && kiln.TotalLoadedBricks <= 0)
                return false;

            EnsureAmbientBaselineIfUntouched(ref kiln);
            kiln.MudSealed = !kiln.MudSealed;
            return true;
        }

        /// <summary>
        /// Sahra fırınını [K] ile sökme güvenlik kontrolü: &gt; 80 °C sıcak fırına dokunmak 8 HP yanık hasarı verir ve sökmeyi reddeder.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool TryDismantleClampKiln(in ClampKilnRecord kiln, out float burnDamageHp)
        {
            if (kiln.IsLit || kiln.CurrentTempC > HotKilnBurnTempThresholdC || kiln.CoolDownTempC > HotKilnBurnTempThresholdC)
            {
                burnDamageHp = BareHandBurnDamageHp;
                return false;
            }
            if (kiln.RemainingToUnload > 0)
            {
                burnDamageHp = 0f;
                return false;
            }

            burnDamageHp = 0f;
            return true;
        }

        /// <summary>
        /// Clamp Kiln için gereken minimum yakıt adedi (1 odun/kömür ≈ 4 tuğla; kalıcı MasonryKiln %40 tasarruflu).
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int ComputeRequiredKilnFuel(int brickCount, bool isPermanentMasonryKiln = false)
        {
            int clamped = Math.Max(0, brickCount);
            if (clamped == 0)
                return 0;

            int baseFuel = (clamped + BricksPerFuelUnit - 1) / BricksPerFuelUnit;
            if (!isPermanentMasonryKiln)
                return Math.Max(1, baseFuel);

            return Math.Max(1, (int)MathF.Ceiling(baseFuel * PermanentMasonryKilnFuelFactor));
        }

        /// <summary>
        /// 16..64 adet yeşil tuğla/kiremit ile Clamp Kiln (veya kalıcı MasonryKiln) kurar (0-GC).
        /// </summary>
        public static bool TryAssembleClampKiln(
            ReadOnlySpan<DryingBrickSlot> slots,
            int fuelUnits,
            bool mudSealed,
            out ClampKilnRecord kiln,
            bool isPermanentMasonryKiln = false,
            bool emitLog = false)
        {
            kiln = default;
            if (slots.Length < MinClampKilnBricks || slots.Length > MaxClampKilnBricks)
                return false;

            int requiredFuel = ComputeRequiredKilnFuel(slots.Length, isPermanentMasonryKiln);
            if (fuelUnits < requiredFuel)
                return false;

            int wetCount = 0;
            float wetMoistureSum = 0f;
            int underTemperedCount = 0;
            float underTemperedRiskSum = 0f;
            bool firstIsTile = slots[0].IsTile;

            for (int i = 0; i < slots.Length; i++)
            {
                ref readonly DryingBrickSlot s = ref slots[i];
                if (!CanLoadSlotIntoKiln(in s, out bool isWet))
                    return false;
                if (s.IsTile != firstIsTile)
                    return false;

                if (isWet)
                {
                    wetCount++;
                    wetMoistureSum += s.Moisture01;
                }
                if (s.UnderTemperedRisk)
                {
                    underTemperedCount++;
                    underTemperedRiskSum += s.UnderTemperedCrackRisk01 > 0f ? s.UnderTemperedCrackRisk01 : 0.15f;
                }
            }

            kiln = new ClampKilnRecord
            {
                TotalLoadedBricks = slots.Length,
                WetBricksAboveSafeThreshold = wetCount,
                UnderTemperedBrickCount = underTemperedCount,
                FuelUnitsLoaded = fuelUnits,
                FuelUnitsConsumed = 0,
                IsTileBatch = firstIsTile,
                IsPermanentMasonryKiln = isPermanentMasonryKiln,
                MudSealed = isPermanentMasonryKiln || mudSealed,
                IsLit = false,
                IsFiringComplete = false,
                HasWetBrickSteamWarning = wetCount > 0,
                SteamSpallingOccurred = false,
                AverageWetMoisture01 = wetCount > 0 ? (wetMoistureSum / wetCount) : 0f,
                AverageUnderTemperedRisk01 = underTemperedCount > 0 ? (underTemperedRiskSum / underTemperedCount) : 0f,
                CurrentTempC = AmbientBaselineTempC,
                PeakTempC = AmbientBaselineTempC,
                FiringProgress01 = 0f,
                CoolDownTempC = AmbientBaselineTempC,
                Outcome = KilnFiringOutcome.NotFired
            };

            if (emitLog && kiln.HasWetBrickSteamWarning && RevisionDiagnosticLogger.Enabled)
            {
                RevisionDiagnosticLogger.LogWarning(
                    LogTag,
                    nameof(TryAssembleClampKiln),
                    $"stage=KilnFire op=WetBrickWarning wetCount={wetCount}/{slots.Length} avgMoisture={kiln.AverageWetMoisture01:F3}");
            }

            return true;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool TryIgniteKiln(ref ClampKilnRecord kiln)
        {
            if (kiln.TotalLoadedBricks < MinClampKilnBricks || kiln.IsLit || kiln.IsFiringComplete)
                return false;

            int reqFuel = ComputeRequiredKilnFuel(kiln.TotalLoadedBricks, kiln.IsPermanentMasonryKiln);
            if (kiln.FuelUnitsLoaded < reqFuel)
                return false;

            kiln.IsLit = true;
            return true;
        }

        /// <summary>
        /// Fırın yanma ve pişirme sonrası soğuma fiziğini ilerletir (0-GC).
        /// - Çamur sıvasız (MudSealed == false) Clamp Kiln 720 °C'yi geçemez -&gt; yarı pişmiş yumuşak tuğla (U3-8).
        /// - Moisture01 &gt; 0.08 (<see cref="KilnSafeMoistureThreshold01"/>) ıslak tuğlalar 100–204 °C su-buharı (water-smoking)
        ///   evresinde (&gt;= 120 °C) %40–%80 buhar patlamasıyla BrickRubble molozuna döner (U3-2, #23).
        /// - &gt;= 1400 °C aşırı ateşlemede klinker tuğla + %25 erime/yamulma firesi oluşur (U3-7).
        /// - Pişirme bitince cam potası için WoodAsh (odun külü) üretilir (U3-13).
        /// </summary>
        public static void StepKilnFiringAndCooldown(
            ref ClampKilnRecord kiln,
            float dtSeconds,
            float forcedTargetTempC = StandardKilnTargetTempC,
            float ambientTempC = AmbientBaselineTempC,
            bool emitLog = false,
            float firingSpeedMultiplier = 1.0f,
            float coolingSpeedMultiplier = 1.0f)
        {
            if (dtSeconds <= 0f)
                return;

            if (kiln.IsLit && !kiln.IsFiringComplete && kiln.TotalLoadedBricks > 0)
            {
                float maxReachableTemp = (!kiln.IsPermanentMasonryKiln && !kiln.MudSealed)
                    ? MathF.Min(forcedTargetTempC, UnsealedClampMaxTempC)
                    : MathF.Max(AmbientBaselineTempC, forcedTargetTempC);

                float fireMult = firingSpeedMultiplier > 1.0f ? firingSpeedMultiplier : 1.0f;
                float prevProgress = kiln.FiringProgress01;
                kiln.FiringProgress01 = Math.Clamp(prevProgress + (dtSeconds * fireMult) / ClampKilnFiringDurationSec, 0f, 1f);

                float heatRamp01 = Math.Clamp(kiln.FiringProgress01 * 1.45f, 0f, 1f);
                kiln.CurrentTempC = ambientTempC + (maxReachableTemp - ambientTempC) * heatRamp01;
                if (kiln.CurrentTempC > kiln.PeakTempC)
                {
                    kiln.PeakTempC = kiln.CurrentTempC;
                }
                kiln.CoolDownTempC = kiln.CurrentTempC;

                // 100-204 °C su-buharı (water-smoking) evresi: >= 120 °C eşiğinde gözenek içi buhar basıncı ıslak tuğlaları çatlatır
                if (!kiln.SteamSpallingOccurred &&
                    kiln.WetBricksAboveSafeThreshold > 0 &&
                    kiln.PeakTempC >= WetBrickSteamSpallTempC)
                {
                    kiln.SteamSpallingOccurred = true;
                    int earlySpalledRubble = ComputeWetBrickSteamSpalledRubble(in kiln);
                    if (kiln.BrickRubbleCount < earlySpalledRubble)
                    {
                        kiln.BrickRubbleCount = earlySpalledRubble;
                    }

                    if (emitLog && RevisionDiagnosticLogger.Enabled)
                    {
                        RevisionDiagnosticLogger.LogWarning(
                            LogTag,
                            nameof(StepKilnFiringAndCooldown),
                            $"stage=SteamPop zone=100-204C moisture={kiln.AverageWetMoisture01:F3} tempC={kiln.CurrentTempC:F1} loss={earlySpalledRubble}");
                    }
                }

                if (kiln.FiringProgress01 >= 0.999f)
                {
                    FinalizeKilnBatchOutcome(ref kiln, emitLog);
                }
                return;
            }

            // Q-C16 KRITIK FIX: Yanmayan ve ortam sicakligindan sicak olan HER ocak sogur (yagmurda sonen 650C ocak donmaz!).
            if (!kiln.IsLit && kiln.CurrentTempC > ambientTempC)
            {
                float coolMult = coolingSpeedMultiplier > 1.0f ? coolingSpeedMultiplier : 1.0f;
                // Newton soğuma yasası: ~660 sn (11 dk) içinde 950°C -> <65°C (CoolingRuneStone ile 4x -> ~165 sn)
                float decay = MathF.Exp(-KilnCooldownDecayRatePerSec * dtSeconds * coolMult);
                kiln.CurrentTempC = ambientTempC + (kiln.CurrentTempC - ambientTempC) * decay;
                if (kiln.CurrentTempC - ambientTempC < 0.25f)
                {
                    kiln.CurrentTempC = ambientTempC;
                }
                kiln.CoolDownTempC = kiln.CurrentTempC;
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static int ComputeWetBrickSteamSpalledRubble(in ClampKilnRecord kiln)
        {
            if (kiln.WetBricksAboveSafeThreshold <= 0 || kiln.PeakTempC < WetBrickSteamSpallTempC)
                return 0;

            float excess01 = Math.Clamp((kiln.AverageWetMoisture01 - KilnSafeMoistureThreshold01) / 0.12f, 0f, 1f);
            float spallRatio = 0.40f + 0.40f * excess01; // [0.40 .. 0.80]
            int steamSpalledRubble = (int)MathF.Round(kiln.WetBricksAboveSafeThreshold * spallRatio);
            int minSpall = Math.Max(1, (int)MathF.Ceiling(kiln.WetBricksAboveSafeThreshold * 0.40f - 1e-4f));
            int maxSpall = Math.Max(minSpall, (int)MathF.Round(kiln.WetBricksAboveSafeThreshold * 0.80f));
            return Math.Clamp(steamSpalledRubble, minSpall, Math.Min(kiln.WetBricksAboveSafeThreshold, maxSpall));
        }

        private static void FinalizeKilnBatchOutcome(ref ClampKilnRecord kiln, bool emitLog)
        {
            kiln.IsLit = false;
            kiln.IsFiringComplete = true;
            kiln.FuelUnitsConsumed = kiln.FuelUnitsLoaded;

            // 1) Islak (> %8 nem) tuğlalarda 100-204 °C su-buharı evresinde %40..%80 buhar patlaması (Steam Spalling -> BrickRubble)
            int steamSpalledRubble = ComputeWetBrickSteamSpalledRubble(in kiln);
            if (steamSpalledRubble > 0 && !kiln.SteamSpallingOccurred)
            {
                kiln.SteamSpallingOccurred = true;
                if (emitLog && RevisionDiagnosticLogger.Enabled)
                {
                    RevisionDiagnosticLogger.LogWarning(
                        LogTag,
                        nameof(StepKilnFiringAndCooldown),
                        $"stage=SteamPop zone=100-204C moisture={kiln.AverageWetMoisture01:F3} tempC={kiln.PeakTempC:F1} loss={steamSpalledRubble}");
                }
            }

            int surviving = kiln.TotalLoadedBricks - steamSpalledRubble;

            // 2) Yetersiz yoğrulmuş kilden kaynaklı ek hava kabarcığı çatlağı (+%15..%20)
            int underTemperedCracked = 0;
            if (kiln.UnderTemperedBrickCount > 0 && surviving > 0)
            {
                int effectiveCandidates = Math.Min(surviving, kiln.UnderTemperedBrickCount);
                underTemperedCracked = (int)MathF.Round(effectiveCandidates * kiln.AverageUnderTemperedRisk01);
                underTemperedCracked = Math.Clamp(underTemperedCracked, 0, surviving);
                surviving -= underTemperedCracked;
            }

            int warpedLoss = 0;
            int goodFired = 0;
            int clinkerCount = 0;
            int underfiredCount = 0;

            // 3) Tepe sıcaklığına göre ürün kalitesi
            if (kiln.PeakTempC < 820.0f)
            {
                // Çamur sıvasız Clamp Kiln (720 °C tavan) -> Yarı pişmiş (U3-8)
                kiln.Outcome = KilnFiringOutcome.UnderfiredSoft;
                underfiredCount = surviving;
            }
            else if (kiln.IsPermanentMasonryKiln && kiln.HasBellowsOrCoal && kiln.PeakTempC >= OverfireClinkerTempC)
            {
                // Q-C16: Klinker yalnizca kalici kagir firinda, koruk/komur ile >= 1400 °C -> + %25 yamulma firesi
                kiln.Outcome = KilnFiringOutcome.OverfiredClinker;
                warpedLoss = surviving > 0 ? Math.Max(1, (int)MathF.Round(surviving * OverfireWarpLossRatio)) : 0;
                warpedLoss = Math.Min(surviving, warpedLoss);
                clinkerCount = surviving - warpedLoss;
            }
            else
            {
                // Normal ~950 °C terakota pişirme
                kiln.Outcome = KilnFiringOutcome.ProperlyFiredTerracotta;
                goodFired = surviving;
            }

            kiln.GoodFiredCount = goodFired;
            kiln.ClinkerBrickCount = clinkerCount;
            kiln.UnderfiredBrickCount = underfiredCount;
            kiln.WarpedLossCount = warpedLoss;
            kiln.BrickRubbleCount = steamSpalledRubble + underTemperedCracked + warpedLoss;
            kiln.WoodAshEmitted = kiln.IsReFiringUnderfired ? 0 : Math.Max(1, (kiln.FuelUnitsConsumed + 1) / 2);
            kiln.RemainingToUnload = goodFired + clinkerCount + underfiredCount;

            if (emitLog && RevisionDiagnosticLogger.Enabled)
            {
                RevisionDiagnosticLogger.LogEvent(
                    LogTag,
                    nameof(StepKilnFiringAndCooldown),
                    $"stage=KilnFire outcome={kiln.Outcome} tempC={kiln.PeakTempC:F1} good={goodFired} clinker={clinkerCount} underfired={underfiredCount} loss={kiln.BrickRubbleCount} ash={kiln.WoodAshEmitted}");
            }
        }

        /// <summary>
        /// Fırından pişmiş tuğlaları çıkarma girişimi (U3-6 &amp; U3-12):
        /// - Sıcaklık &gt; 80 °C iken çıplak elle (usingIronTongs == false) alınırsa 8 HP yanık hasarı verir ve tuğla düşer!
        /// - Demir Maşa (usingIronTongs == true) ile sıcakken yanmadan çıkarılabilir.
        /// - Soğuduktan (&lt; 65 °C) sonra çıplak elle (4), BrickHod (12) veya El Arabası (40) ile toplu boşaltılabilir.
        /// </summary>
        public static KilnUnloadAttemptResult TryUnloadFiredBricks(
            ref ClampKilnRecord kiln,
            int requestedCount,
            bool usingIronTongs,
            bool emitLog = false)
        {
            if (!kiln.IsFiringComplete || kiln.RemainingToUnload <= 0 || requestedCount <= 0)
            {
                return new KilnUnloadAttemptResult(false, 0, 0f, false, kiln.RemainingToUnload);
            }

            if (kiln.CoolDownTempC > HotKilnBurnTempThresholdC && !usingIronTongs)
            {
                if (emitLog && RevisionDiagnosticLogger.Enabled)
                {
                    RevisionDiagnosticLogger.LogWarning(
                        LogTag,
                        nameof(TryUnloadFiredBricks),
                        $"stage=Cooldown op=BareHandBurn tempC={kiln.CoolDownTempC:F1} burnHp={BareHandBurnDamageHp:F1}");
                }
                return new KilnUnloadAttemptResult(
                    succeeded: false,
                    unloadedCount: 0,
                    burnDamageHp: BareHandBurnDamageHp,
                    droppedHotBrick: true,
                    remainingInKiln: kiln.RemainingToUnload);
            }

            // 65..80 °C aralığında maşasız toplu kucaklama engellenir (yanık hasarı yok ama soğuma/maşa uyarısı)
            if (kiln.CoolDownTempC >= SafeBareHandUnloadTempC && !usingIronTongs)
            {
                return new KilnUnloadAttemptResult(
                    succeeded: false,
                    unloadedCount: 0,
                    burnDamageHp: 0f,
                    droppedHotBrick: false,
                    remainingInKiln: kiln.RemainingToUnload);
            }

            int unloaded = Math.Min(requestedCount, kiln.RemainingToUnload);
            kiln.RemainingToUnload -= unloaded;

            if (emitLog && RevisionDiagnosticLogger.Enabled)
            {
                RevisionDiagnosticLogger.LogEvent(
                    LogTag,
                    nameof(TryUnloadFiredBricks),
                    $"stage=Cooldown op=Unload tempC={kiln.CoolDownTempC:F1} count={unloaded} rem={kiln.RemainingToUnload}");
            }

            return new KilnUnloadAttemptResult(
                succeeded: true,
                unloadedCount: unloaded,
                burnDamageHp: 0f,
                droppedHotBrick: false,
                remainingInKiln: kiln.RemainingToUnload);
        }

        // =====================================================================
        // 5. KESME TAŞ (QUARRY WEDGE + 4-FACE ASHLAR CHISEL)
        // =====================================================================

        /// <summary>
        /// Taş ocağında sıralı delik + kama (QuarryFeatherAndWedges) çakarak kaba ocak bloğu koparır.
        /// </summary>
        public static bool TryStepQuarryFeatherAndWedges(
            ref QuarryWedgeSplitState state,
            bool drillHoleStep,
            bool insertWedgesStep,
            bool hammerStrikeStep)
        {
            if (state.HasSplitRoughBlock)
                return true;

            if (state.RequiredHoleCount <= 0)
                state.RequiredHoleCount = 4;
            if (state.RequiredStrikes <= 0)
                state.RequiredStrikes = 6;

            if (drillHoleStep && state.DrilledHoleCount < state.RequiredHoleCount)
            {
                state.DrilledHoleCount++;
                return true;
            }

            if (insertWedgesStep && state.DrilledHoleCount >= state.RequiredHoleCount && !state.WedgesInserted)
            {
                state.WedgesInserted = true;
                return true;
            }

            if (hammerStrikeStep && state.WedgesInserted)
            {
                state.HammerStrikes++;
                if (state.HammerStrikes >= state.RequiredStrikes)
                {
                    state.HasSplitRoughBlock = true;
                }
                return true;
            }

            return false;
        }

        public static Ashlar4FaceState CreateAshlarStateFromRoughBlock()
        {
            return new Ashlar4FaceState
            {
                HasRoughQuarryBlock = true,
                DressedFaceMask = 0,
                FaceProgress0 = 0f,
                FaceProgress1 = 0f,
                FaceProgress2 = 0f,
                FaceProgress3 = 0f,
                StoneChipsProduced = 0,
                IsCompletedAshlar = false
            };
        }

        /// <summary>
        /// Taşçı sehpasında kaba bloğun 4 yüzünü (0..3) ToolMasonChisel + Çekiç ile yontar.
        /// Tek vuruşla kesme taş çıkma kısayolu kalkar; 4 yüzün tamamı düzleştirilmelidir (DOK1 §3.3, KN-11).
        /// </summary>
        public static bool TryChiselAshlarFace(
            ref Ashlar4FaceState state,
            int faceIndex,
            bool hasMasonChisel,
            bool hasHammer,
            float progressDelta01,
            out int stoneChipsDropped,
            bool emitLog = false)
        {
            stoneChipsDropped = 0;
            if (!state.HasRoughQuarryBlock || !hasMasonChisel || !hasHammer)
                return false;
            if ((uint)faceIndex >= 4u || progressDelta01 <= 0f)
                return false;

            float cur = faceIndex switch
            {
                0 => state.FaceProgress0,
                1 => state.FaceProgress1,
                2 => state.FaceProgress2,
                _ => state.FaceProgress3
            };

            if (cur >= 1.0f)
                return false;

            float next = Math.Clamp(cur + progressDelta01, 0f, 1f);
            switch (faceIndex)
            {
                case 0: state.FaceProgress0 = next; break;
                case 1: state.FaceProgress1 = next; break;
                case 2: state.FaceProgress2 = next; break;
                default: state.FaceProgress3 = next; break;
            }

            if (next >= 0.999f)
            {
                byte bit = (byte)(1 << faceIndex);
                if ((state.DressedFaceMask & bit) == 0)
                {
                    state.DressedFaceMask |= bit;
                    stoneChipsDropped = 1;
                    state.StoneChipsProduced++;
                }
            }

            if (state.DressedFaceMask == 0x0F && !state.IsCompletedAshlar)
            {
                state.IsCompletedAshlar = true;
                if (emitLog && RevisionDiagnosticLogger.Enabled)
                {
                    RevisionDiagnosticLogger.LogEvent(
                        LogTag,
                        nameof(TryChiselAshlarFace),
                        $"stage=Ashlar faces=4/4 chips={state.StoneChipsProduced}");
                }
            }

            return true;
        }

        // =====================================================================
        // 6. POTASLI CAM (WOOD ASH -> POTASH -> 1150-1350°C MELT -> ANNEAL)
        // =====================================================================

        /// <summary>
        /// Ocak veya Clamp Kiln'den çıkan odun külünü (WoodAsh) suyla özütleyip ergitici Potas tuzuna çevirir (DOK1 §3.3).
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool TryLeachPotashFromWoodAsh(int woodAshUnits, bool hasWater, out int potashUnits)
        {
            if (!hasWater || woodAshUnits <= 0)
            {
                potashUnits = 0;
                return false;
            }

            potashUnits = woodAshUnits;
            return true;
        }

        /// <summary>
        /// Cam potası ergitme adımı:
        /// - Potas (WoodAsh özütü) yoksa saf kum 1700 °C ister ve 1150–1350 °C cam fırınında ERİMEZ!
        /// - 2× Kum + 1× Potas + 0.5× Kireç + Körük (1150–1350 °C) ile ergiyik cama dönüşür.
        /// </summary>
        public static GlassMeltStatus StepPotashGlassMelting(
            ref PotashGlassBatch batch,
            float dtSeconds,
            float meltDurationSeconds = 20.0f)
        {
            if (batch.IsShatteredThermalShock || batch.FineSandUnits < 2.0f - 1e-4f)
                return GlassMeltStatus.InvalidMix;

            if (batch.PotashUnits < 1.0f - 1e-4f)
            {
                // Saf silika kum 1700 °C ister!
                if (batch.FurnaceTempC < PureSilicaMeltingTempC)
                    return GlassMeltStatus.MissingPotashFluxRequires1700C;
            }
            else if (batch.LimeUnits < 0.5f - 1e-4f)
            {
                return GlassMeltStatus.InvalidMix;
            }

            if (!batch.HasBellowsDraft ||
                batch.FurnaceTempC < PotashGlassMinMeltTempC ||
                (batch.PotashUnits >= 1.0f - 1e-4f && batch.FurnaceTempC > PotashGlassMaxMeltTempC + 150.0f))
            {
                return GlassMeltStatus.MissingBellowsOrBelowTemp;
            }

            if (dtSeconds > 0f && batch.MeltProgress01 < 1.0f)
            {
                batch.MeltProgress01 = Math.Clamp(
                    batch.MeltProgress01 + dtSeconds / MathF.Max(1.0f, meltDurationSeconds),
                    0f,
                    1f);
            }

            return batch.MeltProgress01 >= 0.999f
                ? GlassMeltStatus.MoltenReadyToCast
                : GlassMeltStatus.MeltingInProgress;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool TryCastMoltenGlassToTable(ref PotashGlassBatch batch)
        {
            if (batch.IsShatteredThermalShock || batch.MeltProgress01 < 0.999f || batch.IsCastOnTable)
                return false;

            batch.IsCastOnTable = true;
            return true;
        }

        /// <summary>
        /// Döküm tablasındaki kızgın camın tavlama (yavaş soğutma) kontrolü:
        /// Suya atılırsa veya aşırı hızlı soğutulursa ısıl şokla tuzla buz olur (DOK1 §3.3).
        /// </summary>
        public static bool TryStepGlassAnnealing(
            ref PotashGlassBatch batch,
            float dtSeconds,
            float coolingRateCPerSec,
            bool quenchedInColdWater,
            float annealDurationSeconds = 15.0f,
            bool emitLog = false)
        {
            if (!batch.IsCastOnTable || batch.IsShatteredThermalShock)
                return false;

            if (quenchedInColdWater || coolingRateCPerSec > MaxSafeGlassCoolingRateCPerSec)
            {
                batch.IsShatteredThermalShock = true;
                batch.IsCompletedGlassPane = false;
                if (emitLog && RevisionDiagnosticLogger.Enabled)
                {
                    RevisionDiagnosticLogger.LogWarning(
                        LogTag,
                        nameof(TryStepGlassAnnealing),
                        $"stage=Glass op=ThermalShockShatter quench={quenchedInColdWater} coolRate={coolingRateCPerSec:F1}");
                }
                return false;
            }

            if (dtSeconds > 0f)
            {
                batch.AnnealProgress01 = Math.Clamp(
                    batch.AnnealProgress01 + dtSeconds / MathF.Max(1.0f, annealDurationSeconds),
                    0f,
                    1f);
            }
            return true;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool TryFrameAnnealedGlassPane(ref PotashGlassBatch batch, bool hasLeadOrIronHardware)
        {
            if (!hasLeadOrIronHardware || !batch.IsCastOnTable || batch.IsShatteredThermalShock || batch.AnnealProgress01 < 0.999f)
                return false;

            batch.IsFramedWithHardware = true;
            batch.IsCompletedGlassPane = true;
            return true;
        }

        // =====================================================================
        // 7. > 900 °C KIZGIN SARI ÇELİK DÖVME / KAYNAK (REBAR & H-BEAM)
        // =====================================================================

        public static HeatedSteelForgeState CreateSteelForgeBatch(
            SteelForgeProductKind productKind,
            int ironStockUnits,
            float initialTempC)
        {
            int reqStrikes = productKind == SteelForgeProductKind.SteelHBeam ? 10 : 6;
            return new HeatedSteelForgeState
            {
                ProductKind = productKind,
                IronStockUnits = Math.Max(0, ironStockUnits),
                CurrentTempC = initialTempC,
                StrikesCompleted = 0,
                RequiredStrikes = reqStrikes,
                IsCompleted = false
            };
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int GetRequiredIronStockForSteelProduct(SteelForgeProductKind productKind) =>
            productKind == SteelForgeProductKind.SteelHBeam ? 6 : 3;

        /// <summary>
        /// Kızgın (&gt; 900 °C) demir/çelik üzerinde dövme veya kaynak darbesi uygular.
        /// 900 °C ve altındaki soğuk külçelerle donatı veya 140 kg H-kiriş üretilmesi kesin olarak reddedilir (DOK1 §3.3, KN-11).
        /// </summary>
        public static bool TryApplyHeatedSteelForgeStrike(
            ref HeatedSteelForgeState state,
            bool hasTongs,
            bool hasForgeHammer,
            out bool rejectedColdBelow900C,
            bool emitLog = false)
        {
            rejectedColdBelow900C = false;
            if (state.IsCompleted || !hasTongs || !hasForgeHammer)
                return false;

            int minStock = GetRequiredIronStockForSteelProduct(state.ProductKind);
            if (state.IronStockUnits < minStock)
                return false;

            if (state.CurrentTempC <= MinSteelForgingYellowHeatC)
            {
                rejectedColdBelow900C = true;
                return false;
            }

            if (state.RequiredStrikes <= 0)
                state.RequiredStrikes = state.ProductKind == SteelForgeProductKind.SteelHBeam ? 10 : 6;

            state.StrikesCompleted++;
            // Her çekiç/kaynak darbesinde metal biraz ısı kaybeder; <= 900 °C altına düşerse yeniden tavlanmalıdır
            state.CurrentTempC = MathF.Max(AmbientBaselineTempC, state.CurrentTempC - 18.0f);

            if (state.StrikesCompleted >= state.RequiredStrikes)
            {
                state.IsCompleted = true;
                if (emitLog && RevisionDiagnosticLogger.Enabled)
                {
                    RevisionDiagnosticLogger.LogEvent(
                        LogTag,
                        nameof(TryApplyHeatedSteelForgeStrike),
                        $"stage=Steel product={state.ProductKind} strikes={state.StrikesCompleted} endTempC={state.CurrentTempC:F1}");
                }
            }

            return true;
        }
    }
}
