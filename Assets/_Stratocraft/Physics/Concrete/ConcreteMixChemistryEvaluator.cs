#nullable enable
using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Stratocraft.Core.Logging;
using Stratocraft.Core.Structures;

namespace Stratocraft.Physics.Concrete
{
    /// <summary>
    /// Faz R3 (DOK1 §6 Kural 3 &amp; AK-33): Kova veya karistirma teknesindeki taze betonun
    /// 12-18 dk (720-1080 sn) pot-life durumunu 0-GC deger tipinde izler.
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    public struct ConcretePotLifeState
    {
        public ConcreteMixKind MixKind;
        public byte IsActive;
        public byte IsExpiredSolidified;
        public byte Reserved0;
        public float TotalPotLifeSeconds;
        public float RemainingSeconds;

        public readonly float NormalizedRemaining01 =>
            TotalPotLifeSeconds > 1e-4f
                ? Math.Clamp(RemainingSeconds / TotalPotLifeSeconds, 0f, 1f)
                : 0f;

        public readonly bool CanPour =>
            IsActive != 0 && IsExpiredSolidified == 0 && RemainingSeconds > 0f && MixKind != ConcreteMixKind.None;
    }

    /// <summary>
    /// Faz R3: Tek adimlik beton kimyasi ve kur degerlendirme sonucu (0-GC).
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    public readonly struct ConcreteCureEvaluationResult
    {
        public readonly float NextCure01;
        public readonly float CureRateMultiplier;
        public readonly float FrostStrengthMultiplier;
        public readonly float CompactionStrengthMultiplier;
        public readonly float EffectiveStrengthMultiplier;
        public readonly byte WashedOutUnderwaterByte;
        public readonly byte HasFrostDamageByte;

        public bool WashedOutUnderwater => WashedOutUnderwaterByte != 0;
        public bool HasFrostDamage => HasFrostDamageByte != 0;

        public ConcreteCureEvaluationResult(
            float nextCure01,
            float cureRateMultiplier,
            float frostStrengthMultiplier,
            float compactionStrengthMultiplier,
            float effectiveStrengthMultiplier,
            bool washedOutUnderwater,
            bool hasFrostDamage)
        {
            NextCure01 = nextCure01;
            CureRateMultiplier = cureRateMultiplier;
            FrostStrengthMultiplier = frostStrengthMultiplier;
            CompactionStrengthMultiplier = compactionStrengthMultiplier;
            EffectiveStrengthMultiplier = effectiveStrengthMultiplier;
            WashedOutUnderwaterByte = washedOutUnderwater ? (byte)1 : (byte)0;
            HasFrostDamageByte = hasFrostDamage ? (byte)1 : (byte)0;
        }
    }

    /// <summary>
    /// Faz R3 (DOK1 §3 &amp; §6, DOK3 §1-§2): Saf C# 0-GC beton kimyasi, su-alti kur, &lt;= -10 °C don cezasi,
    /// SiteBrazier (4.5 m) isitma hizlandirmasi (0.4x -&gt; 1.15x), Pot-Life (720..1080 sn),
    /// 1.20 m hidrostatik kalip patlamasi (Blowout), 3 sikistirma aleti hava boslugu azaltimi
    /// ve Cure01 &lt; 0.85 erken yukleme sehimi (Early-Load Creep) denetleyicisi.
    /// </summary>
    public static class ConcreteMixChemistryEvaluator
    {
        public const string LogTagChem = "[R3-CHEM]";
        public const string LogTagPotLife = "[R3-POTLIFE]";
        public const string LogTagBlowout = "[R3-BLOWOUT]";

        /// <summary>
        /// Verilen dunya noktasinin aktif bir SiteBrazier isiticisinin koruma yaricapi (varsayilan 4.5 m) icinde olup olmadigini denetler.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool IsNearSiteBrazier(
            Vector3 concreteWorldPos,
            Vector3 brazierWorldPos,
            float protectionRadiusM = ConcreteMixConstants.SiteBrazierProtectionRadiusM)
        {
            float r = MathF.Max(0f, protectionRadiusM);
            return Vector3.DistanceSquared(concreteWorldPos, brazierWorldPos) <= (r * r);
        }

        /// <summary>
        /// (a) Su-alti priz ve yikanma (washout) denetimi:
        /// RomanPozzolana su altinda kalipsiz bile %100 priz alir; diger karisimlar acik su altinda yikanir (washedOut = true).
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool EvaluateUnderwaterCuring(
            ConcreteMixKind mixKind,
            bool isUnderwater,
            bool isContainedInFormwork,
            out bool washedOut,
            out float underwaterStrengthFactor,
            bool emitLog = false)
        {
            if (mixKind == ConcreteMixKind.None)
            {
                washedOut = false;
                underwaterStrengthFactor = 0f;
                return false;
            }

            if (!isUnderwater)
            {
                washedOut = false;
                underwaterStrengthFactor = 1.0f;
                return true;
            }

            if (ConcreteMixConstants.CuresUnderwater(mixKind))
            {
                washedOut = false;
                underwaterStrengthFactor = 1.0f;
                if (emitLog && RevisionDiagnosticLogger.Enabled)
                {
                    RevisionDiagnosticLogger.LogEvent(
                        LogTagChem,
                        nameof(EvaluateUnderwaterCuring),
                        $"event=UnderwaterHydraulicCure mix={mixKind} strengthFactor=1.00");
                }
                return true;
            }

            if (isContainedInFormwork)
            {
                washedOut = false;
                underwaterStrengthFactor = 1.0f;
                return true;
            }

            washedOut = true;
            underwaterStrengthFactor = 0.0f;
            if (emitLog && RevisionDiagnosticLogger.Enabled)
            {
                RevisionDiagnosticLogger.LogEvent(
                    LogTagChem,
                    nameof(EvaluateUnderwaterCuring),
                    $"event=UnderwaterWashout mix={mixKind} contained=false");
            }
            return false;
        }

        /// <summary>
        /// Alan 3 (COMPLETE_SPEC #2): Tek kaynakli Nurse-Saul efektif sicaklik, datum ve priz hizi hesabi (0 B GC).
        /// - Normal karisimlar: T0 = 0.0 °C (T_local &lt;= 0.0 °C -&gt; 0.00x kesin don kilidi).
        /// - HydraulicResonanceC40: T0 = -10.0 °C (T_local &lt;= -10.0 °C -&gt; 0.00x kesin don kilidi, don hasari yok).
        /// - SiteBrazier (&lt;= 4.50 m): T_local = max(ambientTempC, +15.0 °C), hiz carpani 1.15x.
        /// - Korumasiz normal karisim T_local &lt;= -10.0 °C: kalici HasFrostDamage (0.60x).
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void EvaluateNurseSaulEffectiveTempAndRate(
            ConcreteMixKind mixKind,
            float ambientTempC,
            bool nearBrazier,
            out float effectiveLocalTempC,
            out float datumT0C,
            out float degSecPerSec,
            out bool suffersFrostPenalty,
            out float frostStrengthMult)
        {
            if (mixKind == ConcreteMixKind.None)
            {
                effectiveLocalTempC = ambientTempC;
                datumT0C = ConcreteMixConstants.NormalDatumTempCelsius;
                degSecPerSec = 0f;
                suffersFrostPenalty = false;
                frostStrengthMult = 0f;
                return;
            }

            datumT0C = ConcreteMixConstants.GetNurseSaulDatumTempC(mixKind);
            effectiveLocalTempC = ConcreteMixConstants.ComputeEffectiveConcreteTempC(ambientTempC, nearBrazier);
            float brazierBoost = nearBrazier ? ConcreteMixConstants.BrazierWarmCureRateMultiplier : 1.0f;
            degSecPerSec = MathF.Max(0.0f, effectiveLocalTempC - datumT0C) * brazierBoost;

            bool freezeImmune = ConcreteMixConstants.FreezeResistantBelowMinus10C(mixKind);
            if (!nearBrazier && !freezeImmune && effectiveLocalTempC <= ConcreteMixConstants.FrostThresholdTempCelsius)
            {
                suffersFrostPenalty = true;
                frostStrengthMult = 1.0f - ConcreteMixConstants.NormalFrostStrengthPenalty; // 0.60f (-40%)
            }
            else
            {
                suffersFrostPenalty = false;
                frostStrengthMult = 1.0f;
            }
        }

        /// <summary>
        /// (b) Alan 3 (COMPLETE_SPEC #2): Soguk biyom don hasari (-%40 mukavemet), tek kaynakli Nurse-Saul datum kilidi
        /// (Normal T0 = 0 °C -&gt; 0.00x; C40 T0 = -10 °C -&gt; 0.00x) ve SiteBrazier (T_local = max(ambient, +15 °C), 1.15x).
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void EvaluateColdWeatherAndBrazier(
            ConcreteMixKind mixKind,
            float ambientTempC,
            bool nearBrazier,
            out bool suffersFrostPenalty,
            out float frostStrengthMultiplier,
            out float cureRateMultiplier,
            bool emitLogOnFrost = false)
        {
            if (mixKind == ConcreteMixKind.None)
            {
                suffersFrostPenalty = false;
                frostStrengthMultiplier = 0f;
                cureRateMultiplier = 0f;
                return;
            }

            EvaluateNurseSaulEffectiveTempAndRate(
                mixKind,
                ambientTempC,
                nearBrazier,
                out float effectiveLocalTempC,
                out float datumT0C,
                out _,
                out suffersFrostPenalty,
                out frostStrengthMultiplier);

            if (nearBrazier)
            {
                cureRateMultiplier = ConcreteMixConstants.BrazierWarmCureRateMultiplier; // 1.15x (T_local >= +15 C)
                return;
            }

            if (effectiveLocalTempC <= datumT0C)
            {
                // Kesin don kilidi: Normal T <= 0 C -> 0.00x; C40 T <= -10 C -> 0.00x
                cureRateMultiplier = 0.0f;
                if (suffersFrostPenalty && emitLogOnFrost && RevisionDiagnosticLogger.Enabled)
                {
                    RevisionDiagnosticLogger.LogEvent(
                        LogTagChem,
                        nameof(EvaluateColdWeatherAndBrazier),
                        $"event=ColdFrostPenalty mix={mixKind} tempC={ambientTempC:F1} datumT0={datumT0C:F1} strengthMult={frostStrengthMultiplier:F2} cureRate=0.00");
                }
                return;
            }

            bool freezeImmune = ConcreteMixConstants.FreezeResistantBelowMinus10C(mixKind);
            if (!freezeImmune && effectiveLocalTempC < 10.0f)
            {
                // Normal karisimlarda 0 °C .. +10 °C arasi orantili yavaslama (0 °C'de 0.00x)
                cureRateMultiplier = Math.Clamp(effectiveLocalTempC / 10.0f, 0.0f, 1.0f);
            }
            else if (freezeImmune && effectiveLocalTempC <= 0.0f)
            {
                // C40 -10 °C .. 0 °C arasi donmadan priz almaya devam eder (1.00x -> 0.00x)
                cureRateMultiplier = Math.Clamp((effectiveLocalTempC - datumT0C) / 10.0f, 0.0f, 1.0f);
            }
            else
            {
                cureRateMultiplier = 1.0f;
            }
        }

        /// <summary>
        /// Su-alti yikanma, &lt;= -10 °C don, SiteBrazier hizlandirmasi ve hava boslugu mukavemetini birlestiren
        /// tek adimlik 0-GC kur ilerleticisi.
        /// </summary>
        public static ConcreteCureEvaluationResult StepConcreteCuring(
            ConcreteMixKind mixKind,
            float currentCure01,
            float currentAirVoid01,
            float dt,
            float ambientTempC,
            bool nearBrazier,
            bool isUnderwater = false,
            bool isContainedInFormwork = false,
            bool hadPriorFrostDamage = false,
            bool isCreativeMode = false,
            bool emitTransitionLogs = false)
        {
            if (mixKind == ConcreteMixKind.None)
            {
                return default;
            }

            float clampedCure = Math.Clamp(currentCure01, 0f, 1f);
            float compactionMult = ComputeAirVoidStrengthMultiplier(currentAirVoid01);
            float baseMixMult = ConcreteMixConstants.GetStrengthMultiplier(mixKind);

            if (isCreativeMode)
            {
                return new ConcreteCureEvaluationResult(
                    nextCure01: 1.0f,
                    cureRateMultiplier: 1.0f,
                    frostStrengthMultiplier: 1.0f,
                    compactionStrengthMultiplier: 1.0f,
                    effectiveStrengthMultiplier: baseMixMult,
                    washedOutUnderwater: false,
                    hasFrostDamage: false);
            }

            // Yalnizca henuz sertlesmemis taze beton acik su altinda yikanir
            bool stillVulnerableWet = clampedCure < ConcreteMixConstants.EarlyLoadCreepCureThreshold;
            if (stillVulnerableWet)
            {
                EvaluateUnderwaterCuring(
                    mixKind,
                    isUnderwater,
                    isContainedInFormwork,
                    out bool washedOut,
                    out _,
                    emitLog: emitTransitionLogs);

                if (washedOut)
                {
                    return new ConcreteCureEvaluationResult(
                        nextCure01: 0f,
                        cureRateMultiplier: 0f,
                        frostStrengthMultiplier: 1.0f,
                        compactionStrengthMultiplier: compactionMult,
                        effectiveStrengthMultiplier: 0f,
                        washedOutUnderwater: true,
                        hasFrostDamage: hadPriorFrostDamage);
                }
            }

            EvaluateColdWeatherAndBrazier(
                mixKind,
                ambientTempC,
                nearBrazier,
                out bool instantFrost,
                out _,
                out float cureRateMult,
                emitLogOnFrost: false);

            bool hasFrost = hadPriorFrostDamage || (stillVulnerableWet && instantFrost);
            if (!hadPriorFrostDamage && hasFrost && emitTransitionLogs && RevisionDiagnosticLogger.Enabled)
            {
                RevisionDiagnosticLogger.LogEvent(
                    LogTagChem,
                    nameof(StepConcreteCuring),
                    $"event=FrostDamageTriggered mix={mixKind} tempC={ambientTempC:F1} cure01={clampedCure:F2}");
            }

            float frostMult = hasFrost
                ? (1.0f - ConcreteMixConstants.NormalFrostStrengthPenalty)
                : 1.0f;

            float nextCure = clampedCure;
            if (dt > 0f && clampedCure < 1.0f)
            {
                float fullCureSec = ConcreteMixConstants.GetFullCureSeconds(mixKind);
                if (fullCureSec <= 1e-4f)
                {
                    nextCure = 1.0f;
                }
                else
                {
                    nextCure = Math.Clamp(clampedCure + (dt * cureRateMult) / fullCureSec, 0f, 1f);
                }
            }

            float effectiveMult = baseMixMult * frostMult * compactionMult;
            return new ConcreteCureEvaluationResult(
                nextCure01: nextCure,
                cureRateMultiplier: cureRateMult,
                frostStrengthMultiplier: frostMult,
                compactionStrengthMultiplier: compactionMult,
                effectiveStrengthMultiplier: effectiveMult,
                washedOutUnderwater: false,
                hasFrostDamage: hasFrost);
        }

        /// <summary>
        /// (c) Yeni hazirlanan beton teknesi veya kovasi icin 12-18 dk (720-1080 sn) Pot-Life baslatir.
        /// </summary>
        public static ConcretePotLifeState StartPotLife(ConcreteMixKind mixKind, bool emitLog = true)
        {
            if (mixKind == ConcreteMixKind.None)
            {
                return default;
            }

            float totalSec = ConcreteMixConstants.GetPotLifeSeconds(mixKind);
            var state = new ConcretePotLifeState
            {
                MixKind = mixKind,
                IsActive = 1,
                IsExpiredSolidified = 0,
                Reserved0 = 0,
                TotalPotLifeSeconds = totalSec,
                RemainingSeconds = totalSec
            };

            if (emitLog && RevisionDiagnosticLogger.Enabled)
            {
                RevisionDiagnosticLogger.LogEvent(
                    LogTagPotLife,
                    nameof(StartPotLife),
                    $"event=PotLifeStarted mix={mixKind} potLifeSec={totalSec:F0}");
            }

            return state;
        }

        /// <summary>
        /// (c) Pot-Life sayacini ilerletir; ContinuousPaddleMixer calisiyorsa veya [F4] Creative mod aktifse sayac duraklar.
        /// Suresi dolup kap icinde taslastigi tekil gecis karesinde true doner ve [R3-POTLIFE] kaydi uretir.
        /// </summary>
        public static bool StepPotLife(
            ref ConcretePotLifeState state,
            float dt,
            bool isContinuousMixerRunning,
            bool isCreativeMode = false,
            bool emitLogOnExpire = true)
        {
            if (state.IsActive == 0 || state.IsExpiredSolidified != 0 || state.MixKind == ConcreteMixKind.None || dt <= 0f)
            {
                return false;
            }

            if (isCreativeMode || isContinuousMixerRunning)
            {
                return false;
            }

            float next = state.RemainingSeconds - dt;
            if (next > 0f)
            {
                state.RemainingSeconds = next;
                return false;
            }

            state.RemainingSeconds = 0f;
            state.IsExpiredSolidified = 1;
            if (emitLogOnExpire && RevisionDiagnosticLogger.Enabled)
            {
                RevisionDiagnosticLogger.LogEvent(
                    LogTagPotLife,
                    nameof(StepPotLife),
                    $"event=PotLifeExpired mix={state.MixKind} solidifiedInContainer=true");
            }
            return true;
        }

        /// <summary>
        /// (c) Yalnizca float kalan sure tutan cagiricilar icin durumsuz (stateless) Pot-Life adimi.
        /// </summary>
        public static float StepPotLifeSeconds(
            ConcreteMixKind mixKind,
            float currentRemainingSeconds,
            float dt,
            bool isContinuousMixerRunning,
            out bool justExpired,
            bool isCreativeMode = false,
            bool emitLogOnExpire = true)
        {
            justExpired = false;
            if (mixKind == ConcreteMixKind.None || currentRemainingSeconds <= 0f || dt <= 0f)
            {
                return MathF.Max(0f, currentRemainingSeconds);
            }

            if (isCreativeMode || isContinuousMixerRunning)
            {
                return currentRemainingSeconds;
            }

            float next = currentRemainingSeconds - dt;
            if (next > 0f)
            {
                return next;
            }

            justExpired = true;
            if (emitLogOnExpire && RevisionDiagnosticLogger.Enabled)
            {
                RevisionDiagnosticLogger.LogEvent(
                    LogTagPotLife,
                    nameof(StepPotLifeSeconds),
                    $"event=PotLifeExpired mix={mixKind} solidifiedInContainer=true");
            }
            return 0f;
        }

        /// <summary>
        /// Islak beton sutununun kalip yan duvarina uyguladigi hidrostatik basinci (P_lat = rho * g * h, kPa) doner.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float ComputeHydrostaticLateralPressureKpa(float wetLiftHeightM)
        {
            return MathF.Max(0f, wetLiftHeightM) * ConcreteMixConstants.WetConcreteSpecificWeightKnPerM3;
        }

        /// <summary>
        /// (d) ACI 347 / DOK1 §6 Kural 4 hidrostatik kalip patlamasi (Blowout) denetimi:
        /// Dikme veya kusak destegi (!hasShoringOrBracing) yokken islak dokum yuksekligi h &gt; 1.20 m ise kalip patlar.
        /// </summary>
        public static bool EvaluateHydrostaticBlowout(float wetLiftHeightM, bool hasShoringOrBracing)
        {
            return EvaluateHydrostaticBlowout(wetLiftHeightM, hasShoringOrBracing, isCreativeMode: false, emitLog: true);
        }

        /// <summary>
        /// (d) [F4] Creative bypass ve sessiz on-kontrol destekli hidrostatik kalip patlamasi denetimi.
        /// </summary>
        public static bool EvaluateHydrostaticBlowout(
            float wetLiftHeightM,
            bool hasShoringOrBracing,
            bool isCreativeMode,
            bool emitLog = true)
        {
            if (isCreativeMode)
            {
                return false;
            }

            bool blownOut = !hasShoringOrBracing && wetLiftHeightM > ConcreteMixConstants.HydrostaticBlowoutHeightM;
            if (blownOut && emitLog && RevisionDiagnosticLogger.Enabled)
            {
                float pressureKpa = ComputeHydrostaticLateralPressureKpa(wetLiftHeightM);
                RevisionDiagnosticLogger.LogEvent(
                    LogTagBlowout,
                    nameof(EvaluateHydrostaticBlowout),
                    $"event=HydrostaticBlowout wetLiftHeightM={wetLiftHeightM:F2} limitM={ConcreteMixConstants.HydrostaticBlowoutHeightM:F2} pressureKpa={pressureKpa:F1}");
            }
            return blownOut;
        }

        /// <summary>
        /// (e) Verilen sikistirma aletinin tek darbe/uygulamada hapsolmus hava boslugunu (AirVoid01) ne kadar dusurdugunu hesaplar.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float ApplyCompactionStep(float currentAirVoid01, CompactionToolKind tool)
        {
            float clamped = Math.Clamp(currentAirVoid01, 0f, 0.50f);
            switch (tool)
            {
                case CompactionToolKind.IronTampingRod:
                    if (clamped <= ConcreteMixConstants.IronTampingRodMinAirVoid01) return clamped;
                    return MathF.Max(ConcreteMixConstants.IronTampingRodMinAirVoid01, clamped - 0.035f);

                case CompactionToolKind.WoodenFormworkMallet:
                    if (clamped <= ConcreteMixConstants.WoodenMalletMinAirVoid01) return clamped;
                    return MathF.Max(ConcreteMixConstants.WoodenMalletMinAirVoid01, clamped - 0.025f);

                case CompactionToolKind.ResonanceCompactionStaff:
                    if (clamped <= ConcreteMixConstants.ResonanceStaffMinAirVoid01) return clamped;
                    return MathF.Max(ConcreteMixConstants.ResonanceStaffMinAirVoid01, clamped - 0.080f);

                default:
                    return clamped;
            }
        }

        /// <summary>
        /// Sikistirma darbesi aninda tiksotropik akiskanlasma ile Bingham akma esiginin gecici carpani.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float GetCompactionThixotropicYieldFactor(CompactionToolKind tool) => tool switch
        {
            CompactionToolKind.IronTampingRod => 0.40f,
            CompactionToolKind.WoodenFormworkMallet => 0.35f,
            CompactionToolKind.ResonanceCompactionStaff => 0.20f,
            _ => 1.0f
        };

        /// <summary>
        /// Alan 3 (COMPLETE_SPEC #1): Surekli lineer hava boslugu mukavemet egrisi.
        /// t = clamp((0.14 - AirVoid01) / 0.12, 0, 1); cap = 0.55 + 0.45 * t.
        /// (0.14 -&gt; 0.55x, 0.02 -&gt; 1.00x).
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float ComputeAirVoidStrengthMultiplier(float airVoid01)
        {
            return ConcreteMixConstants.ComputeContinuousAirVoidStrengthCap(airVoid01);
        }

        /// <summary>
        /// (f) Erken yukleme sehimi (Early-Load Creep) denetimi: Cure01 &lt; 0.85 iken ust kat yuku binmesi sehime/kirilmaya yol acar.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool EvaluateEarlyLoadCreep(float cure01)
        {
            return cure01 < ConcreteMixConstants.EarlyLoadCreepCureThreshold;
        }

        /// <summary>
        /// (f) Ust yuk durumu, [F4] Creative bypass ve ayrik [R3-CHEM] tanilama kaydi destekli erken yukleme sehimi denetimi.
        /// </summary>
        public static bool EvaluateEarlyLoadCreep(
            float cure01,
            bool hasAppliedUpperLoad,
            bool isCreativeMode = false,
            bool emitLog = true)
        {
            if (isCreativeMode || !hasAppliedUpperLoad)
            {
                return false;
            }

            bool hasCreep = cure01 < ConcreteMixConstants.EarlyLoadCreepCureThreshold;
            if (hasCreep && emitLog && RevisionDiagnosticLogger.Enabled)
            {
                RevisionDiagnosticLogger.LogEvent(
                    LogTagChem,
                    nameof(EvaluateEarlyLoadCreep),
                    $"event=EarlyLoadCreep cure01={cure01:F2} threshold={ConcreteMixConstants.EarlyLoadCreepCureThreshold:F2}");
            }
            return hasCreep;
        }

        /// <summary>
        /// Cure01 &lt; 0.85 iken sehim siddeti [0..1] (Cure01 &gt;= 0.85 -&gt; 0.0).
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float ComputeEarlyLoadCreepSeverity01(float cure01)
        {
            if (cure01 >= ConcreteMixConstants.EarlyLoadCreepCureThreshold)
            {
                return 0f;
            }
            float clamped = Math.Clamp(cure01, 0f, ConcreteMixConstants.EarlyLoadCreepCureThreshold);
            return (ConcreteMixConstants.EarlyLoadCreepCureThreshold - clamped) / ConcreteMixConstants.EarlyLoadCreepCureThreshold;
        }
    }
}
