#nullable enable
using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Stratocraft.Core.Logging;

namespace Stratocraft.Physics.RigidTimber
{
    /// <summary>
    /// Faz U6 (DOK1 İP-7 §7.2): Menteşe hırdavat türü (0-metal ham deri şeritten ağır dövme menteşeye).
    /// </summary>
    public enum HingeKind : byte
    {
        None = 0,
        LeatherStrapHinge = 1,
        IronHinge = 2,
        HeavyForgedHinge = 3
    }

    /// <summary>
    /// Faz U6 (DOK1 §7.3): Menteşe montaj tork güvenliği durumu.
    /// YellowWarning (&gt;= %70) ve OverloadBreak (&gt; %100) oyuncuyu yapay olarak KİLİTLEMEZ;
    /// takmaya izin verir ve aşırı yükte gerçek fiziksel kırılma gerçekleşir!
    /// </summary>
    public enum HingeMountSafetyState : byte
    {
        GreenSafe = 0,
        YellowWarning = 1,
        OverloadBreak = 2
    }

    /// <summary>
    /// Faz U6 (DOK1 §7.3 Tablosu): Referans taşıyıcı söve / çıta / kolon güvenli moment profilleri.
    /// </summary>
    public enum DoorSupportPresetKind : byte
    {
        ThinWillowBatten3x10 = 0,
        PineStud10x10 = 1,
        OakMainColumn20x20 = 2,
        MasonryBrickOrAshlarJamb = 3,
        ReinforcedConcreteColumnC25 = 4,
        StructuralSteelHBeam = 5
    }

    /// <summary>
    /// Opsiyonel 0-GC özel açısal süpürme engel sorgusu (voksel/oyuncu kapsülü vb. ek engeller için).
    /// </summary>
    public delegate bool DoorSweepAngleObstaclePredicate(float candidateAngleRad, in OrientedBox3D sweptLeafObb);

    /// <summary>
    /// Faz U6 (DOK1 §7.3): Menteşe ve taşıyıcı tork güvenlik değerlendirmesi sonucu (0-GC).
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    public readonly struct HingeMountEvaluation
    {
        public readonly HingeMountSafetyState SafetyState;
        public readonly bool IsMountAllowed;
        public readonly float AppliedTorqueNm;
        public readonly float SupportMaxTorqueNm;
        public readonly float SupportTorqueRatio;
        public readonly float PerHingeTorqueNm;
        public readonly bool HasLeatherOverMassWarning;
        public readonly bool HasInsufficientHingeCountWarning;

        public HingeMountEvaluation(
            HingeMountSafetyState safetyState,
            bool isMountAllowed,
            float appliedTorqueNm,
            float supportMaxTorqueNm,
            float supportTorqueRatio,
            float perHingeTorqueNm,
            bool hasLeatherOverMassWarning,
            bool hasInsufficientHingeCountWarning)
        {
            SafetyState = safetyState;
            IsMountAllowed = isMountAllowed;
            AppliedTorqueNm = appliedTorqueNm;
            SupportMaxTorqueNm = supportMaxTorqueNm;
            SupportTorqueRatio = supportTorqueRatio;
            PerHingeTorqueNm = perHingeTorqueNm;
            HasLeatherOverMassWarning = hasLeatherOverMassWarning;
            HasInsufficientHingeCountWarning = hasInsufficientHingeCountWarning;
        }
    }

    /// <summary>
    /// Faz U6 (DOK1 İP-7, DOK4 §7): Serbest boyut/şekil/malzeme bileşik kapı kanadı ve menteşe durum kaydı (0-GC).
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    public struct CompositeDoorRecord
    {
        public uint DoorId;
        public uint AssemblyRefId;
        public int PartCount;

        public float MassKg;
        public Vector3 ComOffsetM;
        public float InertiaY;

        public float CurrentAngleRad;
        public float AngularVelRadSec;
        public float MinAngleRad;
        public float MaxAngleRad;

        public HingeKind HingeKind;
        public byte HingeCount;
        public int SupportPieceIdx;
        public float SupportMaxTorqueNm;

        public bool IsBolted;
        public bool HasZBrace;
        public float SagAngleRad;
        public bool IsBrokenFree;
        public bool IsSleeping;

        public bool HasGlassSubPart;
        public bool IsGlassShattered;
        public float GlassSubPartMassKg;
        public Vector3 GlassSubPartLocalPosM;

        public Vector3 HingeOriginWorld;
        public Quaternion HingeBaseRotation;
        public Vector3 LeafBoundsMinLocalM;
        public Vector3 LeafBoundsMaxLocalM;

        public float OverloadCrackTimerSec;
        public float OverloadCrackDelaySec;
        public float HingeWear01;

        public readonly float HorizontalLeverArmM =>
            MathF.Sqrt(ComOffsetM.X * ComOffsetM.X + ComOffsetM.Z * ComOffsetM.Z);

        public readonly float LeafWidthM =>
            MathF.Max(0.15f, LeafBoundsMaxLocalM.X - LeafBoundsMinLocalM.X);

        public readonly float LeafHeightM =>
            MathF.Max(0.15f, LeafBoundsMaxLocalM.Y - LeafBoundsMinLocalM.Y);

        public static CompositeDoorRecord CreateFromFinalizedAssembly(
            uint doorId,
            in FinalizedCompositeObject finalized,
            HingeKind hingeKind,
            byte hingeCount,
            int supportPieceIdx,
            float supportMaxTorqueNm,
            Vector3 hingeOriginWorld = default,
            Quaternion? hingeBaseRotation = null,
            float minAngleRad = -1.92f,
            float maxAngleRad = 1.92f)
        {
            return new CompositeDoorRecord
            {
                DoorId = doorId,
                AssemblyRefId = finalized.AssemblyId,
                PartCount = finalized.PartCount,
                MassKg = MathF.Max(0.25f, finalized.TotalMassKg),
                ComOffsetM = finalized.CenterOfMassLocalM,
                InertiaY = MathF.Max(1e-3f, finalized.InertiaYKgM2),
                CurrentAngleRad = 0f,
                AngularVelRadSec = 0f,
                MinAngleRad = MathF.Min(minAngleRad, maxAngleRad),
                MaxAngleRad = MathF.Max(minAngleRad, maxAngleRad),
                HingeKind = hingeKind,
                HingeCount = Math.Max((byte)1, hingeCount),
                SupportPieceIdx = supportPieceIdx,
                SupportMaxTorqueNm = MathF.Max(1.0f, supportMaxTorqueNm),
                IsBolted = false,
                HasZBrace = finalized.HasZBrace,
                SagAngleRad = 0f,
                IsBrokenFree = false,
                IsSleeping = true,
                HasGlassSubPart = finalized.HasGlassSubPart,
                IsGlassShattered = false,
                GlassSubPartMassKg = finalized.GlassMassKg,
                GlassSubPartLocalPosM = finalized.GlassCenterLocalM,
                HingeOriginWorld = hingeOriginWorld,
                HingeBaseRotation = hingeBaseRotation ?? Quaternion.Identity,
                LeafBoundsMinLocalM = finalized.BoundsMinLocalM,
                LeafBoundsMaxLocalM = finalized.BoundsMaxLocalM,
                OverloadCrackTimerSec = 0f,
                OverloadCrackDelaySec = 0.25f,
                HingeWear01 = 0f
            };
        }
    }

    /// <summary>
    /// Tek fizik adımında bileşik kapı açısal dinamiği ve OBB süpürme sonucu (0-GC).
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    public readonly struct DoorDynamicsStepResult
    {
        public readonly bool BlockedBySweep;
        public readonly int HitObstacleIndex;
        public readonly float ContactAngleRad;
        public readonly float ImpactImpulseNms;
        public readonly bool SupportBrokeThisStep;
        public readonly bool GlassShatteredThisStep;
        public readonly float CurrentDynamicTorqueNm;

        public DoorDynamicsStepResult(
            bool blockedBySweep,
            int hitObstacleIndex,
            float contactAngleRad,
            float impactImpulseNms,
            bool supportBrokeThisStep,
            bool glassShatteredThisStep,
            float currentDynamicTorqueNm)
        {
            BlockedBySweep = blockedBySweep;
            HitObstacleIndex = hitObstacleIndex;
            ContactAngleRad = contactAngleRad;
            ImpactImpulseNms = impactImpulseNms;
            SupportBrokeThisStep = supportBrokeThisStep;
            GlassShatteredThisStep = glassShatteredThisStep;
            CurrentDynamicTorqueNm = currentDynamicTorqueNm;
        }
    }

    /// <summary>
    /// Faz U6 (DOK1 İP-7, DOK3 §2.3, DOK4 §7): Serbest bileşik kapı menteşe tork güvenliği,
    /// sürtünmeli yarı-örtük Euler açısal salınım, 15-eksen OBB süpürme çarpışması, rüzgâr/sürgü,
    /// Z-kuşaksız sarkma (sag) ve taşıyıcı kesilme/kırılma devrilme fiziği (0-GC).
    /// </summary>
    public static class HingedCompositeDoorSystem
    {
        public const string LogTag = "[U6-DOOR]";

        public const float GravityMps2 = 9.81f;
        public const float YellowWarningTorqueRatio = 0.70f;
        public const float OverloadBreakTorqueRatio = 1.00f;

        public const float LeatherStrapMaxRecommendedMassKg = 30.0f;
        public const float MaxSubstepDtSec = 0.02f;
        public const float SleepOmegaThresholdRadSec = 0.001f;
        public const float MaxZBracelessSagAngleRad = 0.085f; // ~4.87°

        private const float AirDensityKgPerM3 = 1.225f;
        private const float DoorwayWindDischargeCoeff = 0.16f;

        /// <summary>
        /// DOK1 §7.3 tablosundaki kanonik taşıyıcı eleman güvenli eğilme/çekme momenti (N·m).
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float GetPresetSupportMaxTorqueNm(DoorSupportPresetKind preset) => preset switch
        {
            DoorSupportPresetKind.ThinWillowBatten3x10 => 95.0f,
            DoorSupportPresetKind.PineStud10x10 => 420.0f,
            DoorSupportPresetKind.OakMainColumn20x20 => 2400.0f,
            DoorSupportPresetKind.MasonryBrickOrAshlarJamb => 3200.0f,
            DoorSupportPresetKind.ReinforcedConcreteColumnC25 => 8500.0f,
            DoorSupportPresetKind.StructuralSteelHBeam => 14000.0f,
            _ => 420.0f
        };

        /// <summary>
        /// Ahşap taşıyıcı dikme/çıtaların gerçek kesit (b × h) ve ağaç türü mukavemetinden güvenli menteşe torkunu tahmin eder.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float ComputeWoodSupportMaxTorqueNm(
            TimberWoodSpecies species,
            float sectionWidthM,
            float sectionDepthM,
            float moisture01 = 0.12f)
        {
            float b = MathF.Max(0.015f, sectionWidthM);
            float h = MathF.Max(0.015f, sectionDepthM);
            float minDim = MathF.Min(b, h);
            float maxDim = MathF.Max(b, h);
            // Vida/zıvana çekme + yanal burulma etkin kesit modülü ölçeklemesi
            float sectionModulusM3 = (maxDim * minDim * minDim) / 6.0f;
            WoodSpeciesSpec spec = WoodSpeciesPhysicsLut.Get(species);
            float moistFactor = 0.82f + 0.18f * (1.0f - Math.Clamp(moisture01, 0f, 1f));
            // Kalibre edilmiş vida/zıvana ankraj etkinliği (~0.28f): 3x10 yumuşak çıta ~95 Nm, 10x10 çam ~420 Nm, 20x20 meşe ~2400 Nm
            float effectivePullBendingPa = spec.BendingStrengthPa * moistFactor * 0.016f;
            return MathF.Max(25.0f, effectivePullBendingPa * sectionModulusM3 * 1000.0f);
        }

        /// <summary>
        /// Menteşe montaj tork güvenliğini hesaplar (DOK1 §7.3, U7-2, U7-3):
        /// tau = M * 9.81 * L_cm * k_dyn.
        /// - GreenSafe (&lt; 0.70 * tauMax)
        /// - YellowWarning (&gt;= 0.70 * tauMax, OYUNCUYU ENGELLEMEZ!)
        /// - OverloadBreak (&gt; 1.00 * tauMax, takınca ince taşıyıcı çıta kırılır!)
        /// DİKKAT: 10 adet menteşe bile takılsa menteşe başına kesme yükü düşer ama taşıyıcı direğin
        /// kendi `supportMaxTorqueNm` kapasitesi ASLA artmaz!
        /// </summary>
        public static HingeMountEvaluation EvaluateHingeMountSafety(
            float doorMassKg,
            float comHorizontalLeverArmM,
            float supportMaxTorqueNm,
            HingeKind hingeKind,
            int hingeCount,
            float dynamicMultiplier = 1.0f,
            bool emitLog = false,
            uint doorIdForLog = 0)
        {
            float mass = MathF.Max(0.1f, doorMassKg);
            float lever = MathF.Max(0.02f, comHorizontalLeverArmM);
            float kDyn = MathF.Max(1.0f, dynamicMultiplier);
            // DİKKAT (U7-3): supportMaxTorqueNm hiçbir şekilde hingeCount ile çarpılmaz!
            float tauMax = MathF.Max(1.0f, supportMaxTorqueNm);
            int safeHingeCount = Math.Max(1, hingeCount);

            float tau = mass * GravityMps2 * lever * kDyn;
            float ratio = tau / tauMax;
            float perHingeTau = tau / safeHingeCount;

            HingeMountSafetyState state;
            if (ratio > OverloadBreakTorqueRatio)
                state = HingeMountSafetyState.OverloadBreak;
            else if (ratio >= YellowWarningTorqueRatio)
                state = HingeMountSafetyState.YellowWarning;
            else
                state = HingeMountSafetyState.GreenSafe;

            bool leatherOverMass = hingeKind == HingeKind.LeatherStrapHinge && mass > LeatherStrapMaxRecommendedMassKg;
            bool insufficientHinges =
                (mass > 35.0f && safeHingeCount < 2) ||
                (mass > 100.0f && (hingeKind != HingeKind.HeavyForgedHinge || safeHingeCount < 2));

            if (emitLog && RevisionDiagnosticLogger.Enabled)
            {
                string stateLabel = state switch
                {
                    HingeMountSafetyState.GreenSafe => "Green",
                    HingeMountSafetyState.YellowWarning => "Yellow",
                    _ => "Break"
                };
                RevisionDiagnosticLogger.LogEvent(
                    LogTag,
                    nameof(EvaluateHingeMountSafety),
                    $"doorId={doorIdForLog} tau={tau:F1} tauMax={tauMax:F1} state={stateLabel} hinges={safeHingeCount}");
            }

            // "Gerçekte Mümkünse Yap, Sonucuna Katlan": Yellow ve Overload montaja izin verir (IsMountAllowed = true)
            return new HingeMountEvaluation(
                safetyState: state,
                isMountAllowed: hingeKind != HingeKind.None && hingeCount >= 1,
                appliedTorqueNm: tau,
                supportMaxTorqueNm: tauMax,
                supportTorqueRatio: ratio,
                perHingeTorqueNm: perHingeTau,
                hasLeatherOverMassWarning: leatherOverMass,
                hasInsufficientHingeCountWarning: insufficientHinges);
        }

        public static HingeMountEvaluation EvaluateHingeMountSafety(
            in CompositeDoorRecord door,
            float dynamicMultiplier = 1.0f,
            bool emitLog = false)
        {
            return EvaluateHingeMountSafety(
                door.MassKg,
                door.HorizontalLeverArmM,
                door.SupportMaxTorqueNm,
                door.HingeKind,
                door.HingeCount,
                dynamicMultiplier,
                emitLog,
                door.DoorId);
        }

        /// <summary>
        /// Kapıyı yeni bir taşıyıcı söveye/çıtaya monte eder (veya sökülen kapıyı başka eve takar — U7-8).
        /// Taşıyıcı aşırı yükteyse (`OverloadBreak`) takmaya izin verir ve `0.15–0.40 sn` çıtırtı gecikmesini başlatır (U7-2).
        /// </summary>
        public static bool TryMountDoorOnSupport(
            ref CompositeDoorRecord door,
            int supportPieceIdx,
            float supportMaxTorqueNm,
            HingeKind hingeKind,
            byte hingeCount,
            out HingeMountEvaluation evaluation,
            float overloadCrackDelaySec = 0.25f,
            bool emitLog = false)
        {
            if ((supportPieceIdx < 0 && supportMaxTorqueNm <= 0f) || hingeKind == HingeKind.None || hingeCount == 0)
            {
                evaluation = default;
                return false;
            }

            door.SupportPieceIdx = supportPieceIdx;
            door.SupportMaxTorqueNm = MathF.Max(1.0f, supportMaxTorqueNm);
            door.HingeKind = hingeKind;
            door.HingeCount = hingeCount;
            door.IsBrokenFree = false;
            door.OverloadCrackTimerSec = 0f;
            door.OverloadCrackDelaySec = Math.Clamp(overloadCrackDelaySec, 0.15f, 0.40f);

            evaluation = EvaluateHingeMountSafety(in door, dynamicMultiplier: 1.0f, emitLog: emitLog);
            if (evaluation.SafetyState == HingeMountSafetyState.OverloadBreak || evaluation.HasLeatherOverMassWarning)
            {
                // Aşırı yükte kapı uyuyamaz; kısa çıtırtı süresinin sonunda çıta/deri kopacaktır
                door.IsSleeping = false;
            }

            return true;
        }

        /// <summary>
        /// `[K]` ile menteşe pimlerini sökerek kapı kanadını bütünlüğünü koruyarak taşıyıcıdan ayırır (U7-8).
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool TryDismountIntactDoor(ref CompositeDoorRecord door)
        {
            if (door.IsBrokenFree || (door.SupportPieceIdx < 0 && door.SupportMaxTorqueNm <= 0f))
                return false;

            door.SupportPieceIdx = -1;
            door.SupportMaxTorqueNm = 0f;
            door.AngularVelRadSec = 0f;
            door.IsBolted = false;
            door.IsSleeping = true;
            door.OverloadCrackTimerSec = 0f;
            return true;
        }

        /// <summary>
        /// Menteşeli olduğu taşıyıcı direk baltayla kesildiğinde veya yıkıldığında menteşe bağı anında kopar;
        /// kapı tek parça bileşik gövde olarak devrilir (U7-1).
        /// </summary>
        public static void NotifySupportPieceBrokenOrCut(
            ref CompositeDoorRecord door,
            float fallImpactSpeedMps = 4.5f,
            bool emitLog = false)
        {
            if (door.IsBrokenFree)
                return;

            door.IsBrokenFree = true;
            door.SupportPieceIdx = -1;
            door.IsBolted = false;
            door.IsSleeping = false;

            if (door.HasGlassSubPart && !door.IsGlassShattered && fallImpactSpeedMps >= 2.5f)
            {
                ShatterGlassInternal(ref door);
            }

            if (emitLog && RevisionDiagnosticLogger.Enabled)
            {
                RevisionDiagnosticLogger.LogWarning(
                    LogTag,
                    nameof(NotifySupportPieceBrokenOrCut),
                    $"doorId={door.DoorId} state=Break reason=SupportCut parts={door.PartCount} glassShattered={door.IsGlassShattered}");
            }
        }

        /// <summary>
        /// Karışık malzemeli kapıda yalnızca cam pencere kısmı kırıldığında kütlesi/ataleti düşer;
        /// kapının kalan ahşap/çelik gövdesi menteşede çalışmaya devam eder (U7-6).
        /// </summary>
        public static bool TryBreakGlassSubPart(ref CompositeDoorRecord door)
        {
            if (!door.HasGlassSubPart || door.IsGlassShattered)
                return false;

            ShatterGlassInternal(ref door);
            return true;
        }

        /// <summary>
        /// Verilen menteşe açısındaki (`angleRad`) kapı kanadı dünya-uzayı `OrientedBox3D` kutusunu üretir (0-GC).
        /// </summary>
        public static OrientedBox3D BuildDoorLeafWorldObb(in CompositeDoorRecord door, float angleRad)
        {
            Vector3 minL = door.LeafBoundsMinLocalM;
            Vector3 maxL = door.LeafBoundsMaxLocalM;
            if (maxL.X <= minL.X + 1e-4f || maxL.Y <= minL.Y + 1e-4f)
            {
                float fallbackW = MathF.Max(0.40f, door.HorizontalLeverArmM * 2.0f);
                minL = new Vector3(0f, 0f, -0.04f);
                maxL = new Vector3(fallbackW, 2.0f, 0.04f);
            }

            Vector3 localCenter = 0.5f * (minL + maxL);
            Vector3 halfExt = 0.5f * (maxL - minL);
            halfExt = new Vector3(
                MathF.Max(0.01f, halfExt.X),
                MathF.Max(0.01f, halfExt.Y),
                MathF.Max(0.01f, halfExt.Z));

            Quaternion baseQ = door.HingeBaseRotation.LengthSquared() > 1e-8f
                ? Quaternion.Normalize(door.HingeBaseRotation)
                : Quaternion.Identity;
            Quaternion swingQ = Quaternion.CreateFromAxisAngle(Vector3.UnitY, angleRad);
            Quaternion worldRot = Quaternion.Normalize(baseQ * swingQ);

            Vector3 worldCenter = door.HingeOriginWorld + Vector3.Transform(localCenter, worldRot);
            return OrientedBox3D.FromPositionRotationHalfExtents(worldCenter, worldRot, halfExt);
        }

        /// <summary>
        /// Faz U6 ana fizik adımı (0-GC):
        /// - Sürtünmeli ve viskoz sönümlü yarı-örtük Euler açısal integrasyonu (dt &lt;= 0.02 sn alt adımlı),
        /// - 15-eksenli SAT OBB süpürme çarpışma testi + ikili arama temas açısı kilidi (araba/duvar/oyuncu içinden geçmez),
        /// - Sürgüsüz kapıda rüzgâr aerodinamik torku (hafif ahşap kapıyı açar, ağır demir kapıyı kıpırdatamaz),
        /// - Z-kuşaksız kapıda zamanla ve salınımla sarkma (`SagAngleRad`) + zemin sürtünmesi,
        /// - Statik veya dinamik çarpma aşırı torkunda (`tau &gt; tauMax`) ince taşıyıcı çıta kırılması (`IsBrokenFree`).
        /// </summary>
        public static DoorDynamicsStepResult StepDoorAngularDynamics(
            ref CompositeDoorRecord door,
            float dtSeconds,
            float pushTorqueNm,
            float windSpeedMps,
            Vector3 windDirectionWorld,
            ReadOnlySpan<OrientedBox3D> worldObstacles,
            DoorSweepAngleObstaclePredicate? extraObstaclePredicate = null,
            bool isWetWeather = false,
            bool emitLog = false)
        {
            if (dtSeconds <= 0f || door.IsBrokenFree || (door.SupportPieceIdx < 0 && door.SupportMaxTorqueNm <= 0f))
            {
                return default;
            }

            // 1) Statik aşırı yük çıtırtı zamanlayıcısı (U7-2: 0.15..0.40 sn sonra çıta kırılır ve kapı devrilir!)
            HingeMountEvaluation staticEval = EvaluateHingeMountSafety(in door, dynamicMultiplier: 1.0f);
            bool supportBroke = false;
            bool glassShattered = false;

            if (staticEval.SafetyState == HingeMountSafetyState.OverloadBreak)
            {
                door.IsSleeping = false;
                door.OverloadCrackTimerSec += dtSeconds;
                float delay = door.OverloadCrackDelaySec > 0.01f ? door.OverloadCrackDelaySec : 0.25f;
                if (door.OverloadCrackTimerSec >= delay)
                {
                    bool hadIntactGlass = door.HasGlassSubPart && !door.IsGlassShattered;
                    BreakSupportAndToppleDoor(ref door, emitLog);
                    supportBroke = true;
                    glassShattered = hadIntactGlass && door.IsGlassShattered;
                    return new DoorDynamicsStepResult(
                        blockedBySweep: false,
                        hitObstacleIndex: -1,
                        contactAngleRad: door.CurrentAngleRad,
                        impactImpulseNms: 0f,
                        supportBrokeThisStep: supportBroke,
                        glassShatteredThisStep: glassShattered,
                        currentDynamicTorqueNm: staticEval.AppliedTorqueNm);
                }
            }

            // Ham deri menteşe ağır (>30 kg) yükte veya yağmurda yıpranır
            if (door.HingeKind == HingeKind.LeatherStrapHinge)
            {
                float wearRate = (isWetWeather ? 0.008f : 0.001f) + (staticEval.HasLeatherOverMassWarning ? 0.25f : 0f);
                door.HingeWear01 = Math.Clamp(door.HingeWear01 + wearRate * dtSeconds, 0f, 1f);
                if (door.HingeWear01 >= 1.0f)
                {
                    bool hadIntactGlass = door.HasGlassSubPart && !door.IsGlassShattered;
                    BreakSupportAndToppleDoor(ref door, emitLog);
                    return new DoorDynamicsStepResult(
                        blockedBySweep: false,
                        hitObstacleIndex: -1,
                        contactAngleRad: door.CurrentAngleRad,
                        impactImpulseNms: 0f,
                        supportBrokeThisStep: true,
                        glassShatteredThisStep: hadIntactGlass && door.IsGlassShattered,
                        currentDynamicTorqueNm: staticEval.AppliedTorqueNm);
                }
            }

            // 2) Sürgü (`IsBolted`) çekiliyse kapı kapalı kilitlenir; rüzgâr veya normal itme açamaz
            if (door.IsBolted && MathF.Abs(door.CurrentAngleRad) <= 0.08f)
            {
                door.CurrentAngleRad = 0f;
                door.AngularVelRadSec = 0f;
                door.IsSleeping = staticEval.SafetyState != HingeMountSafetyState.OverloadBreak;
                return new DoorDynamicsStepResult(false, -1, 0f, 0f, false, false, staticEval.AppliedTorqueNm);
            }

            // 3) Statik Coulomb pim sürtünmesi + Z-kuşaksız zemin sürtme direnci
            // 18 kg kapı: ~5.17 Nm (15 m/s rüzgâr ~20 Nm rahat açar), 180 kg demir kapı: ~44.05 Nm (15 m/s rüzgâr ~35 Nm kıpırdatamaz, ~92 Nm oyuncu itmesi ~2.55 sn'de açar)
            float basePinStaticFrictionNm = 0.85f + 0.24f * door.MassKg;
            float sagFloorScrapeNm = (!door.HasZBrace && door.SagAngleRad > 0.010f)
                ? (door.SagAngleRad / MaxZBracelessSagAngleRad) * (6.0f + 0.18f * door.MassKg) *
                  (MathF.Abs(door.CurrentAngleRad) < 0.35f ? 1.6f : 1.0f)
                : 0f;
            float totalStaticFrictionNm = basePinStaticFrictionNm + sagFloorScrapeNm;

            float initialWindTorque = ComputeWindTorqueNm(in door, door.CurrentAngleRad, windSpeedMps, windDirectionWorld);
            float initialDriveTorque = pushTorqueNm + initialWindTorque;

            if (door.IsSleeping &&
                MathF.Abs(door.AngularVelRadSec) < SleepOmegaThresholdRadSec &&
                MathF.Abs(initialDriveTorque) <= totalStaticFrictionNm &&
                staticEval.SafetyState != HingeMountSafetyState.OverloadBreak)
            {
                // Z-kuşaksız kapı uyurken bile yerçekimi altında çok yavaş sarkar
                StepZBracelessSag(ref door, dtSeconds, angularSpeed: 0f);
                return new DoorDynamicsStepResult(false, -1, door.CurrentAngleRad, 0f, false, false, staticEval.AppliedTorqueNm);
            }

            door.IsSleeping = false;

            int substeps = Math.Max(1, (int)MathF.Ceiling(dtSeconds / MaxSubstepDtSec));
            float subDt = dtSeconds / substeps;
            float inertiaY = MathF.Max(0.05f, door.InertiaY);
            // Viskoz sönüm: hafif kapıda düşük, ağır kapıda tok salınım
            float viscousDamping = 0.65f + 0.065f * door.MassKg;

            bool blockedBySweep = false;
            int hitObstacleIdx = -1;
            float contactAngle = door.CurrentAngleRad;
            float maxImpactImpulse = 0f;
            float peakDynamicTorque = staticEval.AppliedTorqueNm;

            for (int step = 0; step < substeps; step++)
            {
                float windTorque = ComputeWindTorqueNm(in door, door.CurrentAngleRad, windSpeedMps, windDirectionWorld);
                float driveTorque = pushTorqueNm + windTorque;
                float omega = door.AngularVelRadSec;

                float alpha;
                if (MathF.Abs(omega) < 1e-4f)
                {
                    if (MathF.Abs(driveTorque) <= totalStaticFrictionNm)
                    {
                        door.AngularVelRadSec = 0f;
                        StepZBracelessSag(ref door, subDt, 0f);
                        continue;
                    }
                    float netBreakaway = driveTorque - (driveTorque < 0f ? -MathF.Abs(totalStaticFrictionNm) : MathF.Abs(totalStaticFrictionNm));
                    alpha = netBreakaway / inertiaY;
                }
                else
                {
                    float coulombOppose = -(omega < 0f ? -MathF.Abs(totalStaticFrictionNm) : MathF.Abs(totalStaticFrictionNm));
                    float viscousOppose = -viscousDamping * omega;
                    alpha = (driveTorque + coulombOppose + viscousOppose) / inertiaY;
                }

                float nextOmega = omega + alpha * subDt;
                // Sürtünme hız işaretini tersine çevirip sıfır etrafında titreşim yapmasın (stiction yakalama)
                if (omega != 0f && MathF.Sign(nextOmega) != MathF.Sign(omega) && MathF.Abs(driveTorque) <= totalStaticFrictionNm)
                {
                    nextOmega = 0f;
                }

                float prevAngle = door.CurrentAngleRad;
                float candidateAngle = prevAngle + nextOmega * subDt;

                // Açı limitleri (menteşe mekanik durdurucusu)
                bool hitAngleStop = false;
                if (candidateAngle < door.MinAngleRad)
                {
                    candidateAngle = door.MinAngleRad;
                    hitAngleStop = true;
                }
                else if (candidateAngle > door.MaxAngleRad)
                {
                    candidateAngle = door.MaxAngleRad;
                    hitAngleStop = true;
                }

                // OBB Süpürme Çarpışma Kontrolü (el arabası, sandık, duvar, oyuncu)
                if (MathF.Abs(candidateAngle - prevAngle) > 1e-6f &&
                    TryDetectSweepObstacle(in door, candidateAngle, worldObstacles, extraObstaclePredicate, out int obsIdx))
                {
                    // İkili arama (6 iterasyon, 0-GC) ile en yakın engelsiz temas açısını bul
                    float lo = prevAngle;
                    float hi = candidateAngle;
                    for (int b = 0; b < 6; b++)
                    {
                        float mid = 0.5f * (lo + hi);
                        if (TryDetectSweepObstacle(in door, mid, worldObstacles, extraObstaclePredicate, out int midObs))
                        {
                            hi = mid;
                            obsIdx = midObs;
                        }
                        else
                        {
                            lo = mid;
                        }
                    }

                    blockedBySweep = true;
                    hitObstacleIdx = obsIdx;
                    contactAngle = lo;
                    float preHitSpeed = MathF.Abs(nextOmega);
                    float impulse = inertiaY * preHitSpeed;
                    if (impulse > maxImpactImpulse)
                        maxImpactImpulse = impulse;

                    door.CurrentAngleRad = lo;
                    door.AngularVelRadSec = 0f;

                    // Hızlı çarpma dinamik tork çarpanı (k_dyn = 1.35..2.20) -> YellowWarning bandındaki ince çıtayı kırabilir!
                    float slamKDyn = 1.0f + Math.Clamp(0.35f * preHitSpeed, 0f, 1.20f);
                    HingeMountEvaluation slamEval = EvaluateHingeMountSafety(in door, slamKDyn);
                    if (slamEval.AppliedTorqueNm > peakDynamicTorque)
                        peakDynamicTorque = slamEval.AppliedTorqueNm;

                    if (slamEval.SafetyState == HingeMountSafetyState.OverloadBreak)
                    {
                        bool hadIntactGlass = door.HasGlassSubPart && !door.IsGlassShattered;
                        BreakSupportAndToppleDoor(ref door, emitLog);
                        supportBroke = true;
                        glassShattered = hadIntactGlass && door.IsGlassShattered;
                    }
                    break;
                }

                door.CurrentAngleRad = candidateAngle;
                if (hitAngleStop)
                {
                    float stopSpeed = MathF.Abs(nextOmega);
                    door.AngularVelRadSec = 0f;
                    float stopKDyn = 1.0f + Math.Clamp(0.35f * stopSpeed, 0f, 1.20f);
                    HingeMountEvaluation stopEval = EvaluateHingeMountSafety(in door, stopKDyn);
                    if (stopEval.AppliedTorqueNm > peakDynamicTorque)
                        peakDynamicTorque = stopEval.AppliedTorqueNm;

                    if (stopEval.SafetyState == HingeMountSafetyState.OverloadBreak)
                    {
                        bool hadIntactGlass = door.HasGlassSubPart && !door.IsGlassShattered;
                        BreakSupportAndToppleDoor(ref door, emitLog);
                        supportBroke = true;
                        glassShattered = hadIntactGlass && door.IsGlassShattered;
                        break;
                    }
                }
                else
                {
                    door.AngularVelRadSec = nextOmega;
                }

                // Hızlı salınım merkezkaç/dinamik yük kontrolü
                float swingKDyn = 1.0f + Math.Clamp(0.22f * MathF.Abs(door.AngularVelRadSec) + 0.04f * MathF.Abs(alpha), 0f, 1.20f);
                HingeMountEvaluation swingEval = EvaluateHingeMountSafety(in door, swingKDyn);
                if (swingEval.AppliedTorqueNm > peakDynamicTorque)
                    peakDynamicTorque = swingEval.AppliedTorqueNm;

                if (swingEval.SafetyState == HingeMountSafetyState.OverloadBreak && swingKDyn >= 1.30f)
                {
                    bool hadIntactGlass = door.HasGlassSubPart && !door.IsGlassShattered;
                    BreakSupportAndToppleDoor(ref door, emitLog);
                    supportBroke = true;
                    glassShattered = hadIntactGlass && door.IsGlassShattered;
                    break;
                }

                StepZBracelessSag(ref door, subDt, MathF.Abs(door.AngularVelRadSec));
            }

            if (!door.IsBrokenFree &&
                MathF.Abs(door.AngularVelRadSec) < SleepOmegaThresholdRadSec &&
                MathF.Abs(pushTorqueNm + ComputeWindTorqueNm(in door, door.CurrentAngleRad, windSpeedMps, windDirectionWorld)) <= totalStaticFrictionNm &&
                staticEval.SafetyState != HingeMountSafetyState.OverloadBreak)
            {
                door.AngularVelRadSec = 0f;
                door.IsSleeping = true;
            }

            if (emitLog && (blockedBySweep || supportBroke) && RevisionDiagnosticLogger.Enabled)
            {
                float angleDeg = door.CurrentAngleRad * (180.0f / MathF.PI);
                string st = supportBroke ? "Break" : (staticEval.SafetyState == HingeMountSafetyState.YellowWarning ? "Yellow" : "Green");
                RevisionDiagnosticLogger.LogEvent(
                    LogTag,
                    nameof(StepDoorAngularDynamics),
                    $"doorId={door.DoorId} tau={peakDynamicTorque:F1} tauMax={door.SupportMaxTorqueNm:F1} state={st} angleDeg={angleDeg:F1} sweepHit={blockedBySweep}");
            }

            return new DoorDynamicsStepResult(
                blockedBySweep: blockedBySweep,
                hitObstacleIndex: hitObstacleIdx,
                contactAngleRad: blockedBySweep ? contactAngle : door.CurrentAngleRad,
                impactImpulseNms: maxImpactImpulse,
                supportBrokeThisStep: supportBroke,
                glassShatteredThisStep: glassShattered,
                currentDynamicTorqueNm: peakDynamicTorque);
        }

        /// <summary>
        /// Dünya engelleri olmadan (veya yalnızca özel callback ile) hızlı açısal adım aşırı yüklemesi (0-GC).
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static DoorDynamicsStepResult StepDoorAngularDynamics(
            ref CompositeDoorRecord door,
            float dtSeconds,
            float pushTorqueNm,
            float windSpeedMps = 0f,
            DoorSweepAngleObstaclePredicate? extraObstaclePredicate = null,
            bool emitLog = false)
        {
            return StepDoorAngularDynamics(
                ref door,
                dtSeconds,
                pushTorqueNm,
                windSpeedMps,
                Vector3.UnitZ,
                ReadOnlySpan<OrientedBox3D>.Empty,
                extraObstaclePredicate,
                isWetWeather: false,
                emitLog: emitLog);
        }

        private static bool TryDetectSweepObstacle(
            in CompositeDoorRecord door,
            float candidateAngleRad,
            ReadOnlySpan<OrientedBox3D> worldObstacles,
            DoorSweepAngleObstaclePredicate? extraPredicate,
            out int obstacleIndex)
        {
            OrientedBox3D leafObb = BuildDoorLeafWorldObb(in door, candidateAngleRad);
            for (int i = 0; i < worldObstacles.Length; i++)
            {
                if (UniversalCollisionAndSupportSolver.TryTestObbVsObb(in leafObb, in worldObstacles[i], out _, out _))
                {
                    obstacleIndex = i;
                    return true;
                }
            }

            if (extraPredicate != null && extraPredicate(candidateAngleRad, in leafObb))
            {
                obstacleIndex = worldObstacles.Length;
                return true;
            }

            obstacleIndex = -1;
            return false;
        }

        private static float ComputeWindTorqueNm(
            in CompositeDoorRecord door,
            float angleRad,
            float windSpeedMps,
            Vector3 windDirectionWorld)
        {
            if (windSpeedMps <= 0.05f || door.IsBolted)
                return 0f;

            Vector3 dir = new Vector3(windDirectionWorld.X, 0f, windDirectionWorld.Z);
            float dirLenSq = dir.LengthSquared();
            dir = dirLenSq > 1e-6f ? (dir / MathF.Sqrt(dirLenSq)) : Vector3.UnitZ;

            Quaternion baseQ = door.HingeBaseRotation.LengthSquared() > 1e-8f
                ? Quaternion.Normalize(door.HingeBaseRotation)
                : Quaternion.Identity;
            Quaternion swingQ = Quaternion.CreateFromAxisAngle(Vector3.UnitY, angleRad);
            Quaternion worldRot = Quaternion.Normalize(baseQ * swingQ);

            // Kapı kanadı yerel +X boyunca uzanır; yüzey normali yerel +Z yönündedir.
            // Sağ-el kuralıyla +Y etrafında +dtheta dönüşü yerel +X kolunu -Z yönüne süpürür (tau_y = -F_z * lever).
            Vector3 leafNormal = Vector3.Transform(Vector3.UnitZ, worldRot);
            float normalWind = Vector3.Dot(dir, leafNormal) * windSpeedMps;

            float areaM2 = door.LeafWidthM * door.LeafHeightM;
            float leverM = 0.5f * door.LeafWidthM;
            return -0.5f * AirDensityKgPerM3 * DoorwayWindDischargeCoeff * areaM2 * leverM * MathF.Abs(normalWind) * normalWind;
        }

        private static void StepZBracelessSag(ref CompositeDoorRecord door, float dtSeconds, float angularSpeed)
        {
            if (door.HasZBrace || dtSeconds <= 0f || door.SagAngleRad >= MaxZBracelessSagAngleRad)
                return;

            // Z-kuşaksız kapıda yerçekimi momenti (M*g*L_cm) ve ağır salınım çivi derzlerini sarktırır (U7-5)
            float gravityMoment = door.MassKg * GravityMps2 * door.HorizontalLeverArmM;
            float momentFactor = Math.Clamp(gravityMoment / 180.0f, 0.15f, 3.5f);
            float swingMultiplier = 1.0f + 4.5f * angularSpeed;
            float sagRateRadPerSec = 0.00045f * momentFactor * swingMultiplier;
            door.SagAngleRad = MathF.Min(MaxZBracelessSagAngleRad, door.SagAngleRad + sagRateRadPerSec * dtSeconds);
        }

        private static void BreakSupportAndToppleDoor(ref CompositeDoorRecord door, bool emitLog)
        {
            door.IsBrokenFree = true;
            door.SupportPieceIdx = -1;
            door.IsBolted = false;
            door.AngularVelRadSec = 0f;
            door.IsSleeping = false;

            if (door.HasGlassSubPart && !door.IsGlassShattered)
            {
                ShatterGlassInternal(ref door);
            }

            if (emitLog && RevisionDiagnosticLogger.Enabled)
            {
                RevisionDiagnosticLogger.LogWarning(
                    LogTag,
                    nameof(BreakSupportAndToppleDoor),
                    $"doorId={door.DoorId} tauMax={door.SupportMaxTorqueNm:F1} state=Break massKg={door.MassKg:F1}");
            }
        }

        private static void ShatterGlassInternal(ref CompositeDoorRecord door)
        {
            door.IsGlassShattered = true;
            float gMass = Math.Clamp(door.GlassSubPartMassKg, 0f, door.MassKg * 0.85f);
            if (gMass <= 1e-4f)
                return;

            float oldMass = door.MassKg;
            float newMass = MathF.Max(0.25f, oldMass - gMass);
            Vector3 newCom = (door.ComOffsetM * oldMass - door.GlassSubPartLocalPosM * gMass) / newMass;
            float glassRSq = door.GlassSubPartLocalPosM.X * door.GlassSubPartLocalPosM.X
                           + door.GlassSubPartLocalPosM.Z * door.GlassSubPartLocalPosM.Z;
            float newIy = MathF.Max(1e-3f, door.InertiaY - gMass * glassRSq);

            door.MassKg = newMass;
            door.ComOffsetM = newCom;
            door.InertiaY = newIy;
            door.GlassSubPartMassKg = 0f;
        }
    }
}
