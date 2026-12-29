#nullable enable
using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using Stratocraft.Core.Modding;

namespace Stratocraft.Physics.RigidTimber
{
    /// <summary>
    /// Eski 3 kademeli kalas uretim tanimi (Geriye uyumlu kopru; Faz U3 4-kademe <see cref="TimberMillingTier"/> ile eslesir):
    /// - Tier 0: Kama &amp; Keserle Yarma (Kerf 12 mm)
    /// - Tier 1: Cerceve / El Testeresi (Kerf 5 mm)
    /// - Tier 2: Yel Degirmenli / Su Carkli Mekanik Hizar (Kerf 3 mm, &gt;= 0.45 rad/s)
    /// </summary>
    public enum PlankMillingTier : byte
    {
        PrimitiveRivingAndAdze = 0,
        FrameHandSaw = 1,
        WindmillMechanicalSawmill = 2
    }

    /// <summary>
    /// Kutuk duvarlarin gercekci ic yalitim ve samanli kil siva asamalari.
    /// </summary>
    public enum WallPlasterStage : byte
    {
        BareLogs = 0,
        MossWedgeChinked = 1,
        ClayStrawPlasterWet = 2,
        ClayStrawPlasterCured = 3,
        LimeWashedPlaster = 4
    }

    /// <summary>
    /// Alan 2 (COMPLETE_SPEC #16): Hizar kaynak turu. Flitch ikinci kez kesildiginde yeni Flitch uretmez.
    /// </summary>
    public enum SawmillSourceKind : byte
    {
        RoundLog = 0,
        Flitch = 1,
        SawnPlank = 2
    }

    /// <summary>
    /// Alan 2 (COMPLETE_SPEC #10): Bicilmis tahtalarin sessiz silinmeden (eski 12 tahta siniri yok)
    /// yigin + fiziksel TimberStackBundle paketlerine dagilim plani (0 B GC).
    /// </summary>
    public readonly struct TimberStackBundlePlan
    {
        public readonly int TotalBoards;
        public readonly int DepositedToPile;
        public readonly int GroundOverflowBoards;
        public readonly int FullBundleCount;
        public readonly int RemainderLooseBoards;
        public readonly int RequiredNewBundleObjects;
        public readonly int SilentlyDroppedBoards;

        public TimberStackBundlePlan(
            int totalBoards,
            int depositedToPile,
            int groundOverflowBoards,
            int fullBundleCount,
            int remainderLooseBoards,
            int requiredNewBundleObjects)
        {
            TotalBoards = totalBoards;
            DepositedToPile = depositedToPile;
            GroundOverflowBoards = groundOverflowBoards;
            FullBundleCount = fullBundleCount;
            RemainderLooseBoards = remainderLooseBoards;
            RequiredNewBundleObjects = requiredNewBundleObjects;
            SilentlyDroppedBoards = 0;
        }
    }

    /// <summary>
    /// Saf (.NET 10 / 0 B GC) kesitli ve kerf-paketlemeli kalas uretimi (<see cref="TimberCrossSectionPlanner"/>),
    /// samanli kil siva kuruma termal kutlesi ve yasayan ev alt mekanikleri.
    /// </summary>
    public static class TimberPlankAndCabinSystems
    {
        public const float MinWindmillSawmillOmegaRadSec = 0.45f;
        /// <summary>Alan 2 (COMPLETE_SPEC #10): Tek fiziksel TimberStackBundle icindeki maks tahta sayisi.</summary>
        public const int MaxBoardsPerBundle = 20;
        /// <summary>Alan 2 (COMPLETE_SPEC #10): Tek dogum hucresinde izin verilen maks paket sayisi.</summary>
        public const int MaxBundlesPerSpawnCell = 4;
        /// <summary>Alan 2 (COMPLETE_SPEC #10): Dolu hucrede komsu spiral arama yaricapi (r = 1..2 -> maks 24 komsu).</summary>
        public const int OverflowSpiralSearchRadius = 2;
        /// <summary>Merkez dahil (2*2+1)^2 = 25 hucrelik arama ust siniri.</summary>
        public const int MaxSpiralSearchCells = (2 * OverflowSpiralSearchRadius + 1) * (2 * OverflowSpiralSearchRadius + 1);

        /// <summary>
        /// Alan 2 (COMPLETE_SPEC #10): 13.+ tahtayi asla sessizce silmeden yigin + fiziksel TimberStackBundle
        /// ve tekil kalan tahta sayisina ayiran saf 0-GC planlayici.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static TimberStackBundlePlan PlanMilledBoardDeposit(
            int totalBoards,
            int existingPileCapacityRemaining)
        {
            int safeTotal = Math.Max(0, totalBoards);
            if (safeTotal == 0)
            {
                return new TimberStackBundlePlan(0, 0, 0, 0, 0, 0);
            }

            int safePileCap = Math.Max(0, existingPileCapacityRemaining);
            int toPile = Math.Min(safeTotal, safePileCap);
            int overflow = safeTotal - toPile;
            int fullBundles = overflow / MaxBoardsPerBundle;
            int remainder = overflow % MaxBoardsPerBundle;
            int bundleObjects = fullBundles + (remainder > 0 ? 1 : 0);
            return new TimberStackBundlePlan(safeTotal, toPile, overflow, fullBundles, remainder, bundleObjects);
        }

        /// <summary>
        /// Alan 2 (COMPLETE_SPEC #10): r = 0..2 spiral arama ofseti uretir (0 = merkez, 1..8 = r=1, 9..24 = r=2; 0 B GC).
        /// </summary>
        public static bool TryGetSpiralSearchOffset(int searchIndex, out int dx, out int dz)
        {
            dx = 0;
            dz = 0;
            if ((uint)searchIndex >= MaxSpiralSearchCells)
                return false;
            if (searchIndex == 0)
                return true;

            int cursor = 1;
            for (int r = 1; r <= OverflowSpiralSearchRadius; r++)
            {
                for (int x = -r; x <= r; x++)
                {
                    if (cursor++ == searchIndex) { dx = x; dz = -r; return true; }
                }
                for (int z = -r + 1; z <= r; z++)
                {
                    if (cursor++ == searchIndex) { dx = r; dz = z; return true; }
                }
                for (int x = r - 1; x >= -r; x--)
                {
                    if (cursor++ == searchIndex) { dx = x; dz = r; return true; }
                }
                for (int z = r - 1; z >= -r + 1; z--)
                {
                    if (cursor++ == searchIndex) { dx = -r; dz = z; return true; }
                }
            }
            return false;
        }

        /// <summary>
        /// Alan 2 (COMPLETE_SPEC #10): 5x5 hucre paket sayilari icinde (indeks = (dz+2)*5 + (dx+2))
        /// yeni paketlere yer olan ilk spiral komsu hucreyi bulur. Tumu doluysa false doner (kesim reddedilir, 0 silinme!).
        /// </summary>
        public static bool TryFindAvailableBundleCell(
            int centerCellX,
            int centerCellZ,
            ReadOnlySpan<int> cellBundleCounts5x5,
            int requiredNewBundles,
            out int targetCellX,
            out int targetCellZ,
            out int targetOffsetIndex)
        {
            targetCellX = centerCellX;
            targetCellZ = centerCellZ;
            targetOffsetIndex = -1;
            if (requiredNewBundles <= 0)
            {
                targetOffsetIndex = 0;
                return true;
            }
            if (cellBundleCounts5x5.Length < MaxSpiralSearchCells)
            {
                return false;
            }

            const int gridW = 2 * OverflowSpiralSearchRadius + 1;
            for (int i = 0; i < MaxSpiralSearchCells; i++)
            {
                if (!TryGetSpiralSearchOffset(i, out int dx, out int dz))
                    break;
                int flat = (dz + OverflowSpiralSearchRadius) * gridW + (dx + OverflowSpiralSearchRadius);
                if (cellBundleCounts5x5[flat] + requiredNewBundles <= MaxBundlesPerSpawnCell)
                {
                    targetCellX = centerCellX + dx;
                    targetCellZ = centerCellZ + dz;
                    targetOffsetIndex = i;
                    return true;
                }
            }
            return false;
        }

        // Kanonik wood_plank referans kesiti (24 x 4.5 cm x 2.20 m) ve kademeye uygun referans tomruk caplari
        private const float LegacyCanonicalPlankWidthM = 0.24f;
        private const float LegacyCanonicalPlankThicknessM = 0.045f;
        private const float LegacyCanonicalPlankLengthM = 2.20f;
        private const float LegacyRiveReferenceLogDiameterM = 0.31f;
        private const float LegacyFrameSawReferenceLogDiameterM = 0.37f;
        private const float LegacySawmillReferenceLogDiameterM = 0.44f;

        private static readonly ModContentId s_RivingRecipeId = ModContentId.Create("stratocraft", "recipe_wood_plank_riving");
        private static readonly ModContentId s_HandSawRecipeId = ModContentId.Create("stratocraft", "recipe_wood_plank_from_oak_log");
        private static readonly ModContentId s_WindmillRecipeId = ModContentId.Create("stratocraft", "recipe_wood_plank_windmill_sawmill");

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static TimberMillingTier MapToTimberMillingTier(PlankMillingTier legacyTier)
        {
            return legacyTier switch
            {
                PlankMillingTier.PrimitiveRivingAndAdze => TimberMillingTier.Rive,
                PlankMillingTier.FrameHandSaw => TimberMillingTier.FrameSaw,
                PlankMillingTier.WindmillMechanicalSawmill => TimberMillingTier.Sawmill,
                _ => TimberMillingTier.FrameSaw
            };
        }

        /// <summary>
        /// Faz U3 (DOK1 IP-2 &amp; DOK4 §4): Gercek kutuk en dar capi (<paramref name="logMinDiameterM"/>), kutuk boyu
        /// ve secilen <paramref name="boardSpec"/> kesiti uzerinden 2B kerf paketlemesiyle tahta, kapak (Flitch) ve yan odun uretir.
        /// </summary>
        public static void EvaluatePlankMillingStep(
            in TimberBoardSpec boardSpec,
            float logMinDiameterM,
            float logLengthM,
            int currentStep,
            float windmillOmegaRadSec,
            out int nextStep,
            out int outBoards,
            out int outOffcutFirewood,
            out int outReusableFlitch,
            out int outSawdustFiber,
            out bool completed,
            bool emitLog = false)
        {
            outBoards = 0;
            outOffcutFirewood = 0;
            outReusableFlitch = 0;
            outSawdustFiber = 0;
            completed = false;

            TimberMillingPlanResult plan = TimberCrossSectionPlanner.PlanMilling(
                in boardSpec,
                logMinDiameterM,
                logLengthM,
                Span<Vector2>.Empty,
                emitLog: false);

            if (!plan.IsGeometricallyValid)
            {
                nextStep = 0;
                if (emitLog)
                {
                    TimberCrossSectionPlanner.PlanMilling(in boardSpec, logMinDiameterM, logLengthM, Span<Vector2>.Empty, emitLog: true);
                }
                return;
            }

            TimberMillingTier tier = (TimberMillingTier)boardSpec.MillingTier;
            if (tier == TimberMillingTier.Sawmill)
            {
                if (windmillOmegaRadSec < MinWindmillSawmillOmegaRadSec)
                {
                    nextStep = Math.Max(0, currentStep);
                    return;
                }

                nextStep = 0;
                outBoards = plan.TotalBoards;
                outOffcutFirewood = plan.OffcutFirewoodCount;
                outReusableFlitch = plan.ReusableFlitchCount;
                outSawdustFiber = plan.SawdustUnits;
                completed = true;
                if (emitLog)
                {
                    TimberCrossSectionPlanner.PlanMilling(in boardSpec, logMinDiameterM, logLengthM, Span<Vector2>.Empty, emitLog: true);
                }
                return;
            }

            if (currentStep <= 0)
            {
                nextStep = 1;
                return;
            }

            nextStep = 0;
            completed = true;
            outBoards = plan.TotalBoards;
            outReusableFlitch = plan.ReusableFlitchCount;
            if (tier == TimberMillingTier.FrameSaw)
            {
                outSawdustFiber = Math.Max(1, plan.SawdustUnits);
                outOffcutFirewood = plan.OffcutFirewoodCount;
            }
            else
            {
                outOffcutFirewood = Math.Max(1, plan.OffcutFirewoodCount);
                outSawdustFiber = plan.SawdustUnits;
            }

            if (emitLog)
            {
                TimberCrossSectionPlanner.PlanMilling(in boardSpec, logMinDiameterM, logLengthM, Span<Vector2>.Empty, emitLog: true);
            }
        }

        /// <summary>
        /// DOK1 §2.3 #6 &amp; §2.5 U2-2/U2-6/U2-9: Basili tutarak surekli kesim (<c>SawCutProgress01</c> kaliciligi),
        /// agac sertligine ve kesim yuzey alanina gore hiz hesabi ve cikis paleti doluyken (<paramref name="isOutputPalletFull"/>) duraklama.
        /// </summary>
        public static bool StepContinuousPlankMilling(
            in TimberBoardSpec boardSpec,
            float logMinDiameterM,
            float logLengthM,
            float dt,
            float windmillOmegaRadSec,
            bool isOutputPalletFull,
            bool isToolIntact,
            ref float sawCutProgress01,
            out TimberMillingPlanResult completedPlan,
            out bool isOutputBlocked)
        {
            completedPlan = default;
            isOutputBlocked = isOutputPalletFull;
            sawCutProgress01 = Math.Clamp(sawCutProgress01, 0f, 1f);

            if (dt <= 0f || isOutputPalletFull || !isToolIntact)
                return false;

            TimberMillingTier tier = (TimberMillingTier)boardSpec.MillingTier;
            if (tier == TimberMillingTier.Sawmill && windmillOmegaRadSec < MinWindmillSawmillOmegaRadSec)
                return false;

            TimberMillingPlanResult plan = TimberCrossSectionPlanner.PlanMilling(
                in boardSpec,
                logMinDiameterM,
                logLengthM,
                Span<Vector2>.Empty,
                emitLog: false);
            if (!plan.IsGeometricallyValid)
                return false;

            WoodSpeciesSpec wood = WoodSpeciesPhysicsLut.Get(boardSpec.Species);
            // Yumusak agac (~400 kg/m3) -> ~1.0x, sert Mese/Demir Agaci (~720..950 kg/m3) -> ~2.0..2.6x daha yavas kesim
            float hardnessFactor = Math.Clamp(wood.DryDensityKgPerM3 / 380.0f, 0.85f, 2.65f);
            float cutSurfaceAreaM2 = MathF.Max(0.10f, plan.TotalBoards * (boardSpec.WidthM + boardSpec.ThicknessM) * boardSpec.LengthM);
            float speedScale = tier == TimberMillingTier.Sawmill
                ? MathF.Max(1.0f, windmillOmegaRadSec / MinWindmillSawmillOmegaRadSec) * 1.40f
                : 1.0f;

            float requiredSeconds = MathF.Max(1.25f, cutSurfaceAreaM2 * 1.35f * hardnessFactor / speedScale);
            sawCutProgress01 = Math.Clamp(sawCutProgress01 + dt / requiredSeconds, 0f, 1f);

            if (sawCutProgress01 >= 1.0f - 1e-6f)
            {
                sawCutProgress01 = 0f;
                completedPlan = plan;
                return true;
            }

            return false;
        }

        /// <summary>
        /// Geriye uyumlu eski imza: Sabit 2/4/6 yerine ModRegistry override'i yoksa kanonik kesiti
        /// dogrudan <see cref="TimberCrossSectionPlanner"/> uzerinden hesaplar.
        /// </summary>
        public static void EvaluatePlankMillingStep(
            PlankMillingTier tier,
            int currentStep,
            float windmillOmegaRadSec,
            out int nextStep,
            out int outPlanks,
            out int outOffcutFirewood,
            out int outSawdustFiber,
            out bool completed,
            ModRegistry? registry = null)
        {
            TimberMillingTier mappedTier = MapToTimberMillingTier(tier);
            float refDiameterM = tier switch
            {
                PlankMillingTier.PrimitiveRivingAndAdze => LegacyRiveReferenceLogDiameterM,
                PlankMillingTier.FrameHandSaw => LegacyFrameSawReferenceLogDiameterM,
                _ => LegacySawmillReferenceLogDiameterM
            };

            var canonicalSpec = new TimberBoardSpec(
                TimberWoodSpecies.Oak,
                LegacyCanonicalPlankWidthM,
                LegacyCanonicalPlankThicknessM,
                LegacyCanonicalPlankLengthM,
                moisture01: 0.20f,
                millingTier: (byte)mappedTier);

            EvaluatePlankMillingStep(
                in canonicalSpec,
                refDiameterM,
                LegacyCanonicalPlankLengthM,
                currentStep,
                windmillOmegaRadSec,
                out nextStep,
                out int packedBoards,
                out int packedOffcut,
                out _,
                out int packedSawdust,
                out completed,
                emitLog: false);

            if (!completed)
            {
                outPlanks = 0;
                outOffcutFirewood = 0;
                outSawdustFiber = 0;
                return;
            }

            ModRegistry reg = registry ?? ModRegistry.Shared;
            if (tier == PlankMillingTier.WindmillMechanicalSawmill)
            {
                outPlanks = reg.TryGetRecipeByContentId(s_WindmillRecipeId, out CompiledRecipeRecord millRec) && millRec.OutputCount > 0
                    ? millRec.OutputCount
                    : packedBoards;
                outOffcutFirewood = packedOffcut > 0 ? 1 : 0;
                outSawdustFiber = 0;
                return;
            }

            if (tier == PlankMillingTier.FrameHandSaw)
            {
                outPlanks = reg.TryGetRecipeByContentId(s_HandSawRecipeId, out CompiledRecipeRecord sawRec) && sawRec.OutputCount > 0
                    ? sawRec.OutputCount
                    : packedBoards;
                outOffcutFirewood = 0;
                outSawdustFiber = packedSawdust > 0 ? 1 : 0;
                return;
            }

            outPlanks = reg.TryGetRecipeByContentId(s_RivingRecipeId, out CompiledRecipeRecord riveRec) && riveRec.OutputCount > 0
                ? riveRec.OutputCount
                : packedBoards;
            outOffcutFirewood = packedOffcut > 0 ? 1 : 0;
            outSawdustFiber = 0;
        }

        /// <summary>
        /// Islak samanli kil sivanin kurumasini ilerletir. Somine yaniyorken ~3 kat hizli kurur.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void StepPlasterCuring(
            float cure01,
            bool hasLitFireplace,
            float dt,
            out float newCure01,
            out bool justCured)
        {
            float clamped = Math.Clamp(cure01, 0f, 1f);
            float ratePerSec = hasLitFireplace ? (1f / 18f) : (1f / 54f);
            newCure01 = Math.Clamp(clamped + Math.Max(0f, dt) * ratePerSec, 0f, 1f);
            justCured = clamped < 1f && newCure01 >= 1f;
        }

        /// <summary>
        /// Samanli kil siva, kirec badana, tavan saman yalitimi, hali/deri perde ve kuru odun
        /// katsayilarini mevcut termal duruma yansitir (Termal kutle: ates sonukken bile isi tutar).
        /// </summary>
        public static void ComputeEnhancedCabinThermal(
            ref CabinInteriorThermalState state,
            float plasteredRatio01,
            float limewashRatio01,
            float atticInsulation01,
            float rugAndHideBonus01,
            float firewoodDryRatio01)
        {
            if (state.HasRoofOverhead == 0)
                return;

            float p = Math.Clamp(plasteredRatio01, 0f, 1f);
            float lw = Math.Clamp(limewashRatio01, 0f, 1f);
            float att = Math.Clamp(atticInsulation01, 0f, 1f);
            float rug = Math.Clamp(rugAndHideBonus01, 0f, 1f);
            float dry = Math.Clamp(firewoodDryRatio01, 0f, 1f);

            float sealBoost = p * 0.24f + att * 0.10f + rug * 0.08f + lw * 0.04f;
            state.SealFactor01 = Math.Clamp(state.SealFactor01 + sealBoost, 0f, 1f);

            // Termal kutle (siva + tavan + hali): ates sonukken bile +4C..+9C ic mekan konforu saglar!
            float passiveThermalMass = p * 4.5f + lw * 1.2f + att * 2.2f + rug * 1.1f;
            float dryFirewoodBonus = state.HasLitFireplace != 0 ? (dry * 4.0f + att * 2.5f) : 0f;
            state.IndoorTempDeltaC = Math.Max(state.IndoorTempDeltaC, 0f) + passiveThermalMass + dryFirewoodBonus;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float StepFirewoodDrying(float dryness01, bool nearLitFireplace, float dt)
        {
            float cur = Math.Clamp(dryness01, 0f, 1f);
            float rate = nearLitFireplace ? (1f / 20f) : (1f / 120f);
            return Math.Clamp(cur + Math.Max(0f, dt) * rate, 0f, 1f);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float StepRainBarrelFill(float fill01, bool isRaining, bool hasRoofGutter, float dt)
        {
            float cur = Math.Clamp(fill01, 0f, 1f);
            if (!isRaining) return cur;
            float rate = hasRoofGutter ? (1f / 12f) : (1f / 45f);
            return Math.Clamp(cur + Math.Max(0f, dt) * rate, 0f, 1f);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float StepHearthDryingPole(float progress01, bool nearLitFireplace, float dt)
        {
            float cur = Math.Clamp(progress01, 0f, 1f);
            if (!nearLitFireplace) return cur;
            return Math.Clamp(cur + Math.Max(0f, dt) * (1f / 15f), 0f, 1f);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float ComputeRootCellarSpoilMultiplier(bool hasRootCellar)
        {
            return hasRootCellar ? 0.30f : 1.0f;
        }
    }
}
