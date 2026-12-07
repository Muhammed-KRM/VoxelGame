#nullable enable
using System;
using System.Runtime.CompilerServices;
using Stratocraft.Core.Modding;

namespace Stratocraft.Physics.RigidTimber
{
    /// <summary>
    /// Gercekci 3 kademeli duz tahta / kalas uretim teknolojisi:
    /// - Tier 0: Kama &amp; Keserle Yarma (0 Demir: 1 Odun + Kama/Dal -> 2 kalas + 1 yarma odun)
    /// - Tier 1: Cerceve / El Testeresi (Metal: ToolHandSaw -> 4 kalas + 1 talas/lif)
    /// - Tier 2: Yel Degirmenli Hizar (Mekanik: >=0.45 rad/s -> tek hamlede 6 kalas + 1 yarma odun)
    /// </summary>
    public enum PlankMillingTier : byte
    {
        PrimitiveRivingAndAdze = 0,
        FrameHandSaw = 1,
        WindmillMechanicalSawmill = 2
    }

    /// <summary>
    /// Kutuk duvarlarin gercekci ic yalitim ve samanli kil siva asamaları.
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
    /// Saf (.NET 10 / 0 B GC) 3 kademeli kalas uretimi, samanli kil siva kuruma termal kutlesi
    /// ve yasayan ev alt mekanikleri (odun kurutma, yagmur varili, et kurutma, yeralti kileri).
    /// </summary>
    public static class TimberPlankAndCabinSystems
    {
        public const float MinWindmillSawmillOmegaRadSec = 0.45f;

        private static readonly ModContentId s_RivingRecipeId = ModContentId.Create("stratocraft", "recipe_wood_plank_riving");
        private static readonly ModContentId s_HandSawRecipeId = ModContentId.Create("stratocraft", "recipe_wood_plank_from_oak_log");
        private static readonly ModContentId s_WindmillRecipeId = ModContentId.Create("stratocraft", "recipe_wood_plank_windmill_sawmill");

        /// <summary>
        /// Kademe ve anlik ilerleme adimina gore sonraki adimi ve ModRegistry tarifinden okunan kalas/yan urun miktarini hesaplar.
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
            outPlanks = 0;
            outOffcutFirewood = 0;
            outSawdustFiber = 0;
            completed = false;

            ModRegistry reg = registry ?? ModRegistry.Shared;

            if (tier == PlankMillingTier.WindmillMechanicalSawmill)
            {
                if (windmillOmegaRadSec < MinWindmillSawmillOmegaRadSec)
                {
                    nextStep = Math.Max(0, currentStep);
                    return;
                }
                nextStep = 0;
                outPlanks = reg.TryGetRecipeByContentId(s_WindmillRecipeId, out CompiledRecipeRecord millRec) && millRec.OutputCount > 0
                    ? millRec.OutputCount
                    : 6;
                outOffcutFirewood = 1;
                completed = true;
                return;
            }

            if (currentStep <= 0)
            {
                nextStep = 1;
                return;
            }

            nextStep = 0;
            completed = true;
            if (tier == PlankMillingTier.FrameHandSaw)
            {
                outPlanks = reg.TryGetRecipeByContentId(s_HandSawRecipeId, out CompiledRecipeRecord sawRec) && sawRec.OutputCount > 0
                    ? sawRec.OutputCount
                    : 4;
                outSawdustFiber = 1;
            }
            else
            {
                // PrimitiveRivingAndAdze (0 Demir: Kama ile lif yonunde yarma + keserle duzeltme)
                outPlanks = reg.TryGetRecipeByContentId(s_RivingRecipeId, out CompiledRecipeRecord riveRec) && riveRec.OutputCount > 0
                    ? riveRec.OutputCount
                    : 2;
                outOffcutFirewood = 1;
            }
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
