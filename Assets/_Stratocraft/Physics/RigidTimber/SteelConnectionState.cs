#nullable enable
using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Stratocraft.Physics.RigidTimber
{
    /// <summary>
    /// Alan 4 (CELIK_ISKELET_VE_TAS_KEMER_5N1K.md §1.2):
    /// Celik baglanti / civata tork durum makinesi (0..4, blittable, 0 B GC).
    /// </summary>
    public enum SteelFastenState : byte
    {
        /// <summary>Sadece pimlenmis / gevsek civata (0.25x kapasite, [K] ile sokulebilir).</summary>
        UnboltedPinned = 0,
        /// <summary>Yari sıkilmis / snug-tight civata (0.60x kapasite, [K] kapali).</summary>
        SnugTight = 1,
        /// <summary>Tam torklanmis civata (1.00x kapasite, [K] kapali).</summary>
        FullTorque = 2,
        /// <summary>Perçinlenmis baglanti (1.20x kapasite, anahtarla acilmaz; Balyoz/TNT/Spiral gerekir).</summary>
        Riveted = 3,
        /// <summary>Sicak kaynakli baglanti (1.60x kapasite, anahtarla acilmaz; Balyoz/TNT/Spiral gerekir).</summary>
        HotWelded = 4
    }

    /// <summary>
    /// Alan 4 (§1.2 &amp; §1.4): Tekil celik elemanin baglanti, paslanma ve termal burkulma durumu (0 B GC blittable).
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    public struct SteelMemberThermalAndCorrosionState
    {
        public SteelFastenState FastenState;
        public byte IsHeatBent;
        public byte HasPaintProtection;
        public byte Reserved0;
        public float Corrosion01;
        public float TemperatureC;

        public readonly bool IsPermanentlyHeatBent => IsHeatBent != 0;
        public readonly bool IsPainted => HasPaintProtection != 0;
    }

    /// <summary>
    /// Alan 4 (COMPLETE_SPEC §1.2-§1.4): Saf C# 0-GC celik civata ilerleyisi, paslanma/temizleme,
    /// &gt;350°C boya yanmasi, 500-650°C elastik akma dususu, &gt;650°C kalici IsHeatBent burkulmasi,
    /// beton temel ankraj kur esigi ve deterministik hurda artik akümülatoru.
    /// </summary>
    public static class SteelConnectionRules
    {
        public const float UnboltedCapacityMultiplier = 0.25f;
        public const float SnugTightCapacityMultiplier = 0.60f;
        public const float FullTorqueCapacityMultiplier = 1.00f;
        public const float RivetedCapacityMultiplier = 1.20f;
        public const float HotWeldedCapacityMultiplier = 1.60f;

        public const float MaxCorrosion01 = 0.35f;
        public const float RustRatePerSecAtFullRain = 0.00015f;

        public const float PaintBurnTempCelsius = 350.0f;
        public const float ElasticYieldStartTempCelsius = 500.0f;
        public const float ReferenceYieldDrop600TempCelsius = 600.0f;
        public const float ReferenceYieldDrop600Multiplier = 0.47f;
        public const float PermanentHeatBendTempCelsius = 650.0f;
        public const float HeatBentStrengthMultiplier = 0.60f;

        public const float AnchorMinConcreteCureThreshold = 0.45f;
        public const float AnchorFullConcreteCureThreshold = 0.75f;
        public const float SteelNominalReferenceLengthM = 3.0f;
        public const float SteelNominalBeamMassKgPerM = 18.0f;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float GetFastenCapacityMultiplier(SteelFastenState state) => state switch
        {
            SteelFastenState.UnboltedPinned => UnboltedCapacityMultiplier,
            SteelFastenState.SnugTight => SnugTightCapacityMultiplier,
            SteelFastenState.FullTorque => FullTorqueCapacityMultiplier,
            SteelFastenState.Riveted => RivetedCapacityMultiplier,
            SteelFastenState.HotWelded => HotWeldedCapacityMultiplier,
            _ => UnboltedCapacityMultiplier
        };

        /// <summary>Sadece pimli (UnboltedPinned) celik elemanlar [K] ile sokulebilir.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool CanDismantleByHandKeyK(SteelFastenState state) =>
            state == SteelFastenState.UnboltedPinned;

        /// <summary>Yalnizca civatali baglantilar (Unbolted/Snug/FullTorque) yildiz anahtar ile acilip sikilabilir.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool CanOperateWithBoxSpanner(SteelFastenState state) =>
            state is SteelFastenState.UnboltedPinned or SteelFastenState.SnugTight or SteelFastenState.FullTorque;

        /// <summary>
        /// BlacksmithBoxSpannerAndDriftPin LMB: UnboltedPinned -&gt; SnugTight -&gt; FullTorque.
        /// Riveted / HotWelded veya zaten FullTorque ise false doner.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool TryTightenWithSpanner(ref SteelFastenState state)
        {
            switch (state)
            {
                case SteelFastenState.UnboltedPinned:
                    state = SteelFastenState.SnugTight;
                    return true;
                case SteelFastenState.SnugTight:
                    state = SteelFastenState.FullTorque;
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>
        /// BlacksmithBoxSpannerAndDriftPin RMB: FullTorque -&gt; SnugTight -&gt; UnboltedPinned.
        /// Ustunde yuklu bagimli parca varsa (hasDependentLoadedPieces == true) guvenlik kilidi nedeniyle false doner!
        /// Riveted / HotWelded anahtarla gevsetilemez (Balyoz/TNT/Spiral gerekir).
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool TryLoosenWithSpanner(ref SteelFastenState state, bool hasDependentLoadedPieces)
        {
            if (hasDependentLoadedPieces)
            {
                return false;
            }

            switch (state)
            {
                case SteelFastenState.FullTorque:
                    state = SteelFastenState.SnugTight;
                    return true;
                case SteelFastenState.SnugTight:
                    state = SteelFastenState.UnboltedPinned;
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>
        /// Alan 4 (§1.4): Boyasiz ve acik yagmur altinda paslanma (+0.00015 * rain * dt, tavan 0.35).
        /// Boyali yuzey paslanmayi %100 durdurur.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float StepCorrosion(
            ref SteelMemberThermalAndCorrosionState state,
            float rainIntensity01,
            bool isRainExposed,
            float dtSeconds)
        {
            state.Corrosion01 = Math.Clamp(state.Corrosion01, 0.0f, MaxCorrosion01);
            if (!isRainExposed || state.HasPaintProtection != 0 || dtSeconds <= 0.0f || state.Corrosion01 >= MaxCorrosion01)
            {
                return state.Corrosion01;
            }

            float rain = Math.Clamp(rainIntensity01, 0.0f, 1.0f);
            state.Corrosion01 = Math.Clamp(
                state.Corrosion01 + (RustRatePerSecAtFullRain * rain * dtSeconds),
                0.0f,
                MaxCorrosion01);
            return state.Corrosion01;
        }

        /// <summary>Tel firca / zimpara ile pasin tamamen temizlenmesi (Corrosion01 -&gt; 0.00).</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void CleanCorrosionWithWireBrush(ref SteelMemberThermalAndCorrosionState state)
        {
            state.Corrosion01 = 0.0f;
        }

        /// <summary>
        /// Boya uygulama: pas temiz (0.00) ise tam koruma saglar.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool TryApplyProtectivePaint(ref SteelMemberThermalAndCorrosionState state)
        {
            if (state.Corrosion01 > 0.001f)
            {
                return false;
            }
            state.HasPaintProtection = 1;
            return true;
        }

        /// <summary>
        /// Alan 4 (§1.4): Termal durum guncellemesi.
        /// - T &gt; 350 °C: boya yanar (HasPaintProtection = 0).
        /// - T &gt; 650 °C: kalici IsHeatBent = 1 (-%40 mukavemet; soguyunca da geri donmez!).
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void UpdateTemperature(ref SteelMemberThermalAndCorrosionState state, float temperatureCelsius)
        {
            state.TemperatureC = float.IsFinite(temperatureCelsius) ? temperatureCelsius : 20.0f;
            if (state.TemperatureC > PaintBurnTempCelsius)
            {
                state.HasPaintProtection = 0;
            }
            if (state.TemperatureC > PermanentHeatBendTempCelsius)
            {
                state.IsHeatBent = 1;
            }
        }

        /// <summary>
        /// Alan 4 (§1.4): Elastik sicaklik akma carpani.
        /// - &lt;= 500 °C: 1.00x
        /// - 600 °C: 0.47x
        /// - 650 °C: ~0.205x (elastik bolge sonu; &gt;650°C kalici IsHeatBent bayragi devreye girer).
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float EvaluateElasticThermalMultiplier(float temperatureCelsius)
        {
            if (temperatureCelsius <= ElasticYieldStartTempCelsius)
            {
                return 1.00f;
            }

            float dropPerDeg = (1.00f - ReferenceYieldDrop600Multiplier) / (ReferenceYieldDrop600TempCelsius - ElasticYieldStartTempCelsius);
            float tOver = MathF.Max(0.0f, temperatureCelsius - ElasticYieldStartTempCelsius);
            return Math.Clamp(1.00f - (dropPerDeg * tOver), 0.15f, 1.00f);
        }

        /// <summary>
        /// Pas, elastik yangin dususu ve kalici IsHeatBent (-%40) etkilerini birlestiren celik malzeme dayanim carpani.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float EvaluateSteelMaterialStrengthMultiplier(in SteelMemberThermalAndCorrosionState state)
        {
            float corrosionMult = 1.00f - Math.Clamp(state.Corrosion01, 0.0f, MaxCorrosion01);
            float elasticThermalMult = EvaluateElasticThermalMultiplier(state.TemperatureC);
            float heatBendMult = state.IsHeatBent != 0 ? HeatBentStrengthMultiplier : 1.00f;
            return corrosionMult * elasticThermalMult * heatBendMult;
        }

        /// <summary>Celik malzeme dayanim carpani * baglanti tork carpani (0 B GC).</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float EvaluateTotalJointCapacityMultiplier(in SteelMemberThermalAndCorrosionState state)
        {
            return EvaluateSteelMaterialStrengthMultiplier(in state) * GetFastenCapacityMultiplier(state.FastenState);
        }

        /// <summary>
        /// Alan 4 (§1.4): Orste / SteelRebarBench'te sicak duzeltme (sadece T &gt; 650°C isitilip islenirse IsHeatBent sifirlanir).
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool TryStraightenHeatBentSteel(ref SteelMemberThermalAndCorrosionState state, float forgeTempCelsius)
        {
            if (state.IsHeatBent == 0 || forgeTempCelsius <= PermanentHeatBendTempCelsius)
            {
                return false;
            }
            state.IsHeatBent = 0;
            return true;
        }

        /// <summary>
        /// Alan 4 (§1.4): Beton temelde SteelAnchorBoltSet kur esigi ve kapasite carpani (0 B GC).
        /// - cure &lt; 0.45: engelli (0.0f)
        /// - 0.45 .. 0.749: dusuk cekme/ankraj kapasitesi + uyari
        /// - &gt;= 0.75: tam guvenli (1.0f)
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float EvaluateSteelAnchorCapacityMultiplier(
            float concreteFoundationCure01,
            out bool isBlocked,
            out bool isLowCapacityWarning)
        {
            float c = Math.Clamp(concreteFoundationCure01, 0.0f, 1.0f);
            if (c < AnchorMinConcreteCureThreshold)
            {
                isBlocked = true;
                isLowCapacityWarning = false;
                return 0.0f;
            }
            if (c < AnchorFullConcreteCureThreshold)
            {
                isBlocked = false;
                isLowCapacityWarning = true;
                float t = (c - AnchorMinConcreteCureThreshold) / (AnchorFullConcreteCureThreshold - AnchorMinConcreteCureThreshold);
                return 0.45f + (0.45f * t);
            }
            isBlocked = false;
            isLowCapacityWarning = false;
            return 1.0f;
        }

        /// <summary>
        /// Alan 4 (Tur 2 notu): Boya orantili deterministik hurda artik akümülatoru (ornek: %50 * L / 3.0m).
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int ComputeDeterministicScrapReturn(
            float pieceLengthM,
            float returnFraction,
            ref float scrapResidueAccumulator)
        {
            float exact = MathF.Max(0.0f, returnFraction) * (MathF.Max(0.0f, pieceLengthM) / SteelNominalReferenceLengthM);
            float total = MathF.Max(0.0f, scrapResidueAccumulator) + exact;
            int wholeUnits = (int)MathF.Floor(total + 1e-5f);
            scrapResidueAccumulator = MathF.Max(0.0f, total - wholeUnits);
            return wholeUnits;
        }
    }
}
