#nullable enable
using System;
using System.Collections.Generic;
using Stratocraft.Character.Camera;
using Stratocraft.Core.Constants;
using Stratocraft.Core.Logging;
using Stratocraft.Voxel.Data;
#if UNITY_5_3_OR_NEWER
using System.IO;
using Stratocraft.Rendering;
using UnityEngine;
using Stratocraft.Character.Diagnostics;
#endif

namespace Stratocraft.Character
{
    /// <summary>Silah arketipleri ([1] kılıç eldeyken tekrar basılarak, [F8] ile veya silah standı ile değiştirilir).</summary>
    public enum CombatWeaponArchetype : byte
    {
        Longsword = 0,
        Greatsword = 1,
        Rapier = 2,
        Katana = 3
    }

    /// <summary>Dövüş sanatları / Dojo stilleri ([G] tuşu ile savaş içinde anlık geçiş yapılır).</summary>
    public enum CombatMartialStance : byte
    {
        HighGuard_VomTag = 0,
        Iaido_QuickDraw = 1,
        Fencing_Punta = 2,
        TwoHand_Juggernaut = 3
    }

    /// <summary>Tam-yay balistik savurma, saplanma/çekip çıkarma ve kılıç kilidi (Bind) evreleri.</summary>
    public enum BallisticSlashPhase : byte
    {
        IdleInGuard = 0,
        ReChamberingToStart = 1,
        ActiveFullArcSwing = 2,
        LodgedInTarget = 3,
        PullingOut = 4,
        BoundInClash = 5
    }

    /// <summary>Oyuncunun sağ tık (RMB) bloğuna gelen bir saldırının fiziksel çözümleme sonucu.</summary>
    public enum ParryResolutionOutcome : byte
    {
        SolidParry = 0,
        MasterDeflect = 1,
        GuardCrushedByMass = 2,
        MismatchedSelfRecoil = 3
    }

    /// <summary>Oyuncunun kılıcı düşman bloğuna çarptığında oluşan fiziksel tepki tipi.</summary>
    public enum PlayerBlockedReactionType : byte
    {
        CrushedEnemyBlock = 0,
        GlancingDeflection = 1,
        HardReboundBounce = 2
    }

    /// <summary>
    /// Paket 6 &amp; 7 — 240 Hz Fiziksel Guard-Konumlu Balistik Savurma, Gerçek Ağız Hizalaması (Flat-Blade Slap),
    /// Kamera Debriyajı (1-Euro Filter), Aldatma İptali (Feint [Q]), Saplama Morph ([ScrollUp]),
    /// Fiziksel Tekme ([F]) / Kabza Darbesi ([RMB+F]), Parry Spam Sönümü ve Stamina Entegrasyonu.
    /// </summary>
    public sealed class Stage1DirectionalCombatBridge
    {
        public const float DefaultBladeMassKg = 1.65f;
        public const float DefaultBladeLengthMeters = 0.88f;
        public const float DefaultHiltMassKg = 0.45f;
        public const float DefaultHiltRadiusMeters = 0.14f;
        public const int BladeSamplePointCount = 5;
        public const float KickRangeMeters = 1.85f;
        public const float MinWeaponViewDistanceOffsetMeters = -0.08f;
        public const float MaxWeaponViewDistanceOffsetMeters = 0.22f;

        private float _weaponViewDistanceOffsetMeters;

        /// <summary>
        /// Devir 078: ESC Ayarlar menusu icin FPS silah gorus mesafesi ofseti (metre, [-0.08..+0.22] araliginda sinirli).
        /// Pozitif degerler kilici kameradan ileri uzaklastirir, negatif degerler hafifce yaklastirir.
        /// </summary>
        public float WeaponViewDistanceOffsetMeters
        {
            get => _weaponViewDistanceOffsetMeters;
            set => _weaponViewDistanceOffsetMeters = Math.Clamp(value, MinWeaponViewDistanceOffsetMeters, MaxWeaponViewDistanceOffsetMeters);
        }

        /// <summary>
        /// Devir 078: Silah arketipine gore kalibre edilmis FPS taban kabza konumu (kamera yerel eksenleri: +X sag, +Y yukari, +Z ileri).
        /// Tum kiliclar ekran merkezini ve sol-ust gorus alanini kapatmayacak sekilde ileri, hafif asagi ve disa hizalanir.
        /// </summary>
        public static System.Numerics.Vector3 GetFpsSwordBaseLocalOffset(CombatWeaponArchetype archetype) => archetype switch
        {
            CombatWeaponArchetype.Rapier => new System.Numerics.Vector3(0.21f, -0.27f, 0.49f),
            CombatWeaponArchetype.Katana => new System.Numerics.Vector3(0.21f, -0.27f, 0.49f),
            CombatWeaponArchetype.Greatsword => new System.Numerics.Vector3(0.16f, -0.08f, 0.46f),
            _ => new System.Numerics.Vector3(0.22f, -0.30f, 0.53f)
        };

        /// <summary>
        /// Gercek 3B dovme kilic .glb dosya adini arketipe gore dondurur (Assets/Art/Generated/Weapons/).
        /// </summary>
        public static string ResolveForgedWeaponGlbFileName(CombatWeaponArchetype archetype) => archetype switch
        {
            CombatWeaponArchetype.Greatsword => "weapon_zweihander.glb",
            CombatWeaponArchetype.Rapier => "weapon_rapier.glb",
            CombatWeaponArchetype.Katana => "weapon_katana.glb",
            _ => "weapon_longsword.glb"
        };

        /// <summary>
        /// Tum 4 kilic arketipi icin milimetrik yerel kabza kavrama soketlerini dondurur (.NET 10 testlerinden dogrudan cagrilabilir).
        /// Tum 4 kilic modelinde balcak/tsuba alt yuzu y = 0.00m, kabza y &lt; 0.00m ve keskin namlu y &gt; +0.02m standardindadir;
        /// boylece sag el hicbir silah tipinde keskin namluya degmez!
        /// </summary>
        public static void GetWeaponArchetypeGripLocalSockets(
            CombatWeaponArchetype archetype,
            bool isHalfSword,
            bool leftArmSevered,
            out float rightY,
            out float leftY,
            out bool useTwoHands)
        {
            switch (archetype)
            {
                case CombatWeaponArchetype.Katana:
                    // Tsuba alt yuzu y = 0.00m: sag el tsuba hemen alti, sol el kashira; keskin namluya ASLA degmez!
                    rightY = -0.032f;
                    leftY = -0.185f;
                    useTwoHands = !leftArmSevered;
                    break;

                case CombatWeaponArchetype.Rapier:
                    // Canak/kafes siper ici tek-el eskrim tutusu; Rapier HER ZAMAN tek eldir!
                    rightY = -0.042f;
                    leftY = -0.12f;
                    useTwoHands = false;
                    break;

                case CombatWeaponArchetype.Greatsword:
                    // Zweihander: [X] Half-Sword acikken sol el deri sargili ricasso (+0.135m), kapaliyken alt kabza (-0.225m).
                    rightY = -0.036f;
                    leftY = isHalfSword ? 0.135f : -0.225f;
                    useTwoHands = !leftArmSevered;
                    break;

                default: // CombatWeaponArchetype.Longsword
                    // Longsword: [X] Half-Sword acikken sol el orta namlu (+0.36m), kapaliyken alt kabza (-0.155m).
                    rightY = -0.032f;
                    leftY = isHalfSword ? 0.36f : -0.155f;
                    useTwoHands = !leftArmSevered;
                    break;
            }
        }

        public static float ComputeWeaponMomentOfInertia(
            float bladeMassKg = DefaultBladeMassKg,
            float bladeLengthMeters = DefaultBladeLengthMeters,
            float hiltMassKg = DefaultHiltMassKg,
            float hiltRadiusMeters = DefaultHiltRadiusMeters)
        {
            float bladeTerm = (1.0f / 3.0f) * MathF.Max(0.1f, bladeMassKg) * bladeLengthMeters * bladeLengthMeters;
            float hiltTerm = MathF.Max(0.05f, hiltMassKg) * hiltRadiusMeters * hiltRadiusMeters;
            return MathF.Max(0.08f, bladeTerm + hiltTerm);
        }

#if UNITY_5_3_OR_NEWER
        private static readonly Mesh?[] _forgedSwordMeshCache = new Mesh?[4];
        private static readonly bool[] _forgedSwordGlbLoadAttempted = new bool[4];
        private static Material? _sharedForgedWeaponSteelMaterial;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetForgedWeaponStaticCaches()
        {
            Array.Clear(_forgedSwordMeshCache, 0, _forgedSwordMeshCache.Length);
            Array.Clear(_forgedSwordGlbLoadAttempted, 0, _forgedSwordGlbLoadAttempted.Length);
            _sharedForgedWeaponSteelMaterial = null;
        }

        /// <summary>
        /// Dovme 3B kilic GLB modelleri icin dogrudan RGB celik parlaklikli URP VertexColorUberLit materyali (_UsePaletteLUT = 0).
        /// Stage1ArticulatedRigAnimator.ResolveHumanVertexColorMaterial temelini kullanir; 0 B/kare kararli durum.
        /// </summary>
        public static Material? ResolveForgedWeaponSteelMaterial(Material? fallbackMat)
        {
            if (_sharedForgedWeaponSteelMaterial != null)
            {
                return _sharedForgedWeaponSteelMaterial;
            }

            Material? baseRgbMat = Stage1ArticulatedRigAnimator.ResolveHumanVertexColorMaterial(fallbackMat);
            if (baseRgbMat == null)
            {
                return fallbackMat;
            }

            Shader? sh = baseRgbMat.shader;
            if (sh == null)
            {
                return baseRgbMat;
            }

            _sharedForgedWeaponSteelMaterial = new Material(sh)
            {
                name = "M_Stratocraft_ForgedWeapon_SteelRGB"
            };
            _sharedForgedWeaponSteelMaterial.SetFloat("_UsePaletteLUT", 0.0f);
            _sharedForgedWeaponSteelMaterial.SetFloat("_SmoothFacetBlend", 0.36f);
            _sharedForgedWeaponSteelMaterial.SetFloat("_AmbientStrength", 0.68f);
            _sharedForgedWeaponSteelMaterial.SetFloat("_RimLightStrength", 0.28f);
            _sharedForgedWeaponSteelMaterial.SetFloat("_MatCapBlendWeight", 0.0f);
            _sharedForgedWeaponSteelMaterial.SetFloat("_MicroDetailStrength", 0.0f);
            return _sharedForgedWeaponSteelMaterial;
        }

        private static string ResolveForgedWeaponGlbDiskPath(CombatWeaponArchetype archetype)
        {
            string fileName = ResolveForgedWeaponGlbFileName(archetype);
            string dataPath = Application.dataPath;
            if (!string.IsNullOrEmpty(dataPath))
            {
                string viaDataPath = Path.Combine(dataPath, "Art", "Generated", "Weapons", fileName);
                if (File.Exists(viaDataPath))
                {
                    return viaDataPath;
                }
            }

            string viaRelative = Path.Combine("Assets", "Art", "Generated", "Weapons", fileName);
            if (File.Exists(viaRelative))
            {
                return viaRelative;
            }

            return !string.IsNullOrEmpty(dataPath)
                ? Path.Combine(dataPath, "Art", "Generated", "Weapons", fileName)
                : viaRelative;
        }

        /// <summary>
        /// 4 gercek dovme kilictan (.glb) ilgili arketip mesh'ini goreli disk yolundan yukler ve onbellege alir (0 B/kare).
        /// Diskte .glb yoksa 6-gen/elmas namlulu deterministik prosedurel yedek uretir (asla 7-kutulu bej kalas degil!).
        /// </summary>
        public static Mesh GetOrLoadForgedSwordMesh(CombatWeaponArchetype archetype)
        {
            int idx = Mathf.Clamp((int)archetype, 0, _forgedSwordMeshCache.Length - 1);
            Mesh? cached = _forgedSwordMeshCache[idx];
            if (cached != null)
            {
                return cached;
            }

            Mesh? loadedMesh = null;
            if (!_forgedSwordGlbLoadAttempted[idx])
            {
                _forgedSwordGlbLoadAttempted[idx] = true;
                string diskPath = ResolveForgedWeaponGlbDiskPath(archetype);
                if (!string.IsNullOrEmpty(diskPath) && File.Exists(diskPath))
                {
                    // Blender 4.2 RGB GLB: LoadArticulatedPartsFromDisk X-yansitma + sarim cevirmesi + Linear->Gamma COLOR_0 yapar
                    Dictionary<string, Mesh>? parts = GlbHierarchyLoader.LoadArticulatedPartsFromDisk(diskPath);
                    if (parts != null && parts.Count > 0)
                    {
                        foreach (var kv in parts)
                        {
                            if (kv.Value != null)
                            {
                                loadedMesh = kv.Value;
                                loadedMesh.name = $"ForgedGlbSword_{archetype}";
                                break;
                            }
                        }
                    }

                    if (loadedMesh == null)
                    {
                        GlbHierarchyLoader.LoadedGlbData? fallbackGlb =
                            GlbHierarchyLoader.LoadGlbFromDisk(diskPath, $"ForgedGlbSword_{archetype}");
                        if (fallbackGlb != null && fallbackGlb.CombinedMesh != null)
                        {
                            loadedMesh = fallbackGlb.CombinedMesh;
                        }
                    }
                }
            }

            loadedMesh ??= BuildProceduralHexSwordMesh(archetype);
            _forgedSwordMeshCache[idx] = loadedMesh;
            return loadedMesh;
        }

        private readonly CameraClutchController _clutch = new(minCutoff: 1.6f, beta: 0.015f);
        private readonly Vector3[] _prevBladeWorldPoints = new Vector3[BladeSamplePointCount];
        private readonly Vector3[] _currBladeWorldPoints = new Vector3[BladeSamplePointCount];
        private readonly Vector3[] _prevBladeLocalPoints = new Vector3[BladeSamplePointCount];
        private readonly Vector3[] _currBladeLocalPoints = new Vector3[BladeSamplePointCount];
        private bool _bladePointsInitialized;

        private Vector2 _guardAnglesRad = new(0.18f, 0.92f);
        private Vector2 _targetWristAnglesRad = new(0.18f, 0.92f);
        private Vector2 _currentBladeAnglesRad = new(0.18f, 0.92f);
        private Vector2 _angularVelocityRadPerSec;
        private Vector2 _slashStartAnglesRad;
        private Vector2 _slashEndAnglesRad;
        private Vector2 _slashDirUnit;
        private BallisticSlashPhase _slashPhase = BallisticSlashPhase.IdleInGuard;
        private float _rechamberTimer, _rechamberDuration = 0.16f;
        private float _slashProgress01, _activeSlashDuration = 0.22f;
        private float _cleaveDragTimer, _overswingStaggerTimer, _guardBreakTimer;
        private float _edgeRollRad, _edgeAlignment01 = 1.0f;
        private float _thrustExtensionMeters, _smoothedArmReachZ, _wallRecoilCooldown;
        private bool _parryPoseSmoothingInitialized;
        private float _smoothedParryArmArcX, _smoothedParryArmArcY;
        private Quaternion _smoothedParrySwingRot = Quaternion.identity;
        private float _lastStepDt = 0.016f;
        private bool _isParryStance, _isThrustMode;
        private float _prevClutchCamYawRad, _prevClutchCamPitchRad, _postSwingClutchGraceTimer;
        private float _preChamberWindowTimer;
        private bool _lastSlashWasPreChambered, _isPlayerAirborne, _lastStepIsMismatched;
        private float _playerVerticalVelocity, _lastCameraPitchDeg;
        private int _builtMeshArchetypeId = -1;
        private float _postSwingRecoveryTimer, _hitStopTimer, _riposteWindowTimer;
        private float _postSlashHoldBeforeVerticalTimer;
        private int _momentumChainCount;
        private float _momentumChainWindowTimer;
        private float _iaidoSheatheCharge01 = 1.0f;
        private bool _lastSlashWasIaidoCharged, _lastSlashWasRiposte;
        private bool _hasPendingSwingWhoosh;
        private float _pendingWhooshMassKg = 1.85f, _pendingWhooshSpeedMult = 1.0f;
        private bool _hasPendingWallRicochet;
        private Vector3 _pendingWallHitWorldPos;
        private byte _pendingWallHitMaterialId;
        private float _pendingWallImpactSpeedMps;
        private Vector3 _bodyMomentumLocalVel;
        private float _deflectFlickTimer, _deflectFlickSpeed;
        private Vector2 _deflectFlickDirUnit;
        private Vector3 _wristRecoilOffset, _wristRecoilVelocity;
        private Vector2 _cameraImpactKickDeg;
        private float _gripBreathPhase, _reboundTimer;
        private Vector2 _reboundVelRad;
        private float _peakSlashMouseFlickMag;

        // FAZ A & B: Savurma Telemetrisi ve Pencere İçi Jest Birikimcisi
        public SwingTraceRecorder TraceRecorder { get; } = new SwingTraceRecorder();
        private readonly SwingGestureAccumulator _gestureAccumulator = new SwingGestureAccumulator();
        private float _activeSwingPower01 = 1.0f;
        private float _timeSinceLastSwingEnd = 10.0f;
        private Vector2 _lastCompletedSlashDirUnit;
        private bool _lastSlashHadReversalTax;
        private float _lastRawMouseX, _lastRawMouseY;
        public float CurrentSwingPower01 => _activeSwingPower01;
        public bool IsMicroCut => _slashPhase == BallisticSlashPhase.ActiveFullArcSwing && _activeSwingPower01 < SwingGestureTuning.MicroCutPowerThreshold01;

        // Parry Spam Sönümü (300ms * 0.5^N_spam) & Feint / Morph / Kick / Bash durumları
        private bool _wasHoldingRmbLastStep;
        private float _parrySpamDecayTimer;
        private int _parrySpamCount;
        private float _kickActiveTimer, _kickCooldownTimer;
        private bool _isPommelBashActive;

        // Faz 2.1 (Asama 1.5) — Ciplak El Sag/Sol Yumruk Durumu
        public const float BareFistPunchDuration = 0.30f;
        public const float BareFistReachMeters = 1.95f;
        private float _fistPunchTimer, _fistPunchCooldown;
        private bool _nextPunchRightHand = true;
        private GameObject? _fpsRightFistGo, _fpsLeftFistGo;
        private Mesh? _cachedBareFistMesh;

        // Dalga A.2+ — On Duvar Yakinlik Kusagi (gercek karakter IK kollari Stage1ArticulatedRigAnimator tarafindan surulur)
        public float FrontWallClearanceMeters { get; private set; } = 3.0f;
        public WallProximityZone ActiveWallProximityZone { get; private set; } = WallProximityZone.OpenSpace;
        public bool IsCrampedCloseQuarters => ActiveWallProximityZone == WallProximityZone.CrampedNoSwing;

        public bool IsBareFistPunchActive => _fistPunchTimer > 0f;
        public bool IsCurrentPunchRightHand { get; private set; } = true;
        public int CurrentFistPunchId { get; private set; }
        public float CurrentFistProgress01 => _fistPunchTimer > 0f
            ? Mathf.Clamp01(1.0f - (_fistPunchTimer / BareFistPunchDuration))
            : 0f;
        public float CurrentRightFistExtend01 => (_fistPunchTimer > 0f && IsCurrentPunchRightHand)
            ? Mathf.Sin(CurrentFistProgress01 * Mathf.PI)
            : 0f;
        public float CurrentLeftFistExtend01 => (_fistPunchTimer > 0f && !IsCurrentPunchRightHand)
            ? Mathf.Sin(CurrentFistProgress01 * Mathf.PI)
            : 0f;

        public CombatWeaponArchetype ActiveWeaponArchetype { get; private set; } = CombatWeaponArchetype.Longsword;
        public Vector3 PendingBodyMomentumLocalVel => _bodyMomentumLocalVel;
        public bool IsActiveDeflectWindow => _deflectFlickTimer > 0f;
        public float ActiveDeflectWindowTimer => _deflectFlickTimer;
        public float ReboundTimer => _reboundTimer;
        public CombatMartialStance ActiveMartialStance { get; private set; } = CombatMartialStance.HighGuard_VomTag;
        public byte UnlockedStanceMask { get; private set; } = (byte)(1 << (int)CombatMartialStance.HighGuard_VomTag);
        public bool AllDojoStancesUnlocked { get; set; } = false;
        public float StanceMastery01 { get; set; } = 0.0f;

        // Faz K.4 (Posture & Turn Cap), Faz K.5 (Bind & Winden), Faz K.6 (Half-Swording / Halbschwert)
        private float _playerPosture01 = 1.0f;
        public bool ExternalSuppressKeyFKick { get; set; }

        private float _postureRegenDelayTimer;
        private bool _wasPostureBrokenLastBreak;
        public float PlayerPosture01 => _playerPosture01;
        public bool IsPostureBroken => _guardBreakTimer > 0f && _wasPostureBrokenLastBreak;
        public float ActiveTurnCapDegPerSec { get; private set; } = 175.0f;

        private float _bindTimerSec, _bindDurationSec, _bindLeverageAdvantage;
        private Vector2 _bindOpponentWeakDirUnit = new(1f, 0f);
        private Vector3 _bindContactWorldPos;
        private bool _hasPendingWindenBreak, _hasPendingBindScrape;
        private Vector3 _pendingWindenWorldPos, _pendingBindScrapePos;
        private float _pendingWindenLeverage;
        public bool IsBoundInClash => _slashPhase == BallisticSlashPhase.BoundInClash;
        public float BindRemainingTimer => _bindTimerSec;
        public float BindLeverageAdvantage => _bindLeverageAdvantage;
        public Vector2 BindOpponentWeakDirUnit => _bindOpponentWeakDirUnit;

        public bool IsHalfSwordActive { get; private set; }
        public float HalfSwordArmorPenetrationMultiplier => IsHalfSwordActive
            ? MeleeBiomechanicsSolver.HalfSwordArmorPenetrationMultiplier
            : 1.0f;
        public float EffectiveBladeReachMeters
        {
            get
            {
                GetWeaponStats(ActiveWeaponArchetype, out _, out _, out float wLen, out _);
                MeleeBiomechanicsSolver.EvaluateHalfSwordParameters(IsHalfSwordActive, wLen, out float reach, out _, out _);
                return reach;
            }
        }
        public int CurrentSwingId { get; private set; }
        private int _lastToolVoxelHitSwingId;
        private int _lastActiveHolsterSlot = -1;
        private ToolChamberTracker _toolChamberTracker;
        private bool _wasHoldingLmbForToolPullOut;
        public ToolCockSide CurrentToolCockSide => _toolChamberTracker.CockSide;
        public float CurrentToolCockCharge01 => _toolChamberTracker.CockCharge01;
        public BallisticSlashPhase CurrentSlashPhase => _slashPhase;
        public BallisticSlashPhase SlashPhase => _slashPhase;
        public float SlashProgress01 => _slashProgress01;
        public float AngularSpeedMagnitude => _angularVelocityRadPerSec.magnitude;
        public Vector2 CurrentGuardAnglesRad => _guardAnglesRad;
        public Vector2 CurrentSlashDirUnit => _slashDirUnit;
        public bool IsPreChamberedReady => _preChamberWindowTimer > 0f;
        public bool WasLastSlashPreChambered => _lastSlashWasPreChambered;
        public bool WasLastSlashIaidoCharged => _lastSlashWasIaidoCharged;
        public bool WasLastSlashRiposte => _lastSlashWasRiposte;
        public float RiposteWindowTimer => _riposteWindowTimer;
        public int MomentumChainCount => _momentumChainCount;
        public float IaidoSheatheCharge01 => _iaidoSheatheCharge01;
        public float PostSwingRecoveryTimer => _postSwingRecoveryTimer;
        public bool IsGuardCrushActive =>
            ActiveMartialStance == CombatMartialStance.TwoHand_Juggernaut &&
            (ActiveWeaponArchetype == CombatWeaponArchetype.Greatsword || _momentumChainCount >= 1 || _lastSlashWasPreChambered);
        public bool IsAerialJumpStrike { get; private set; }
        public float StatusBannerHighlightTimer { get; private set; }

        public bool HasPendingToolVoxelHit { get; private set; }
        public Vector3Int PendingToolVoxelHitCoord { get; private set; }
        public Vector3 PendingToolVoxelHitPoint { get; private set; }
        public float PendingToolHitNormalizedU { get; private set; } = 0.72f;
        public float PendingToolImpactPower { get; private set; }
        public float PendingSelfRecoilDamage { get; private set; }

        // FAZ L2 & L3: Saplanma (LodgedInTarget) ve 1D Eksenel Çekip Çıkarma (PullingOut) durum değişkenleri
        private Vector3 _lodgedWorldHiltPos;
        private Vector3 _lodgedWorldTipDir = Vector3.up;
        private Vector3 _lodgedWorldAnchorPoint;
        private Quaternion _lodgedWorldRot = Quaternion.identity;
        private Vector2 _lodgedSlashDirUnit = new(1f, 0f);
        private Vector2 _lodgedBladeAnglesRad;
        private float _lodgePenetrationDepth;
        private float _lodgeRequiredPullWork = 1.0f;
        private float _lodgePullProgress01;
        private float _lodgeStrainPhase;
        private byte _lodgedMaterialId;
        private Vector3Int _lodgedVoxelCoord;
        private bool _needsLodgedTransformCapture;
        private float _lodgeGraceTimer;
        private bool _lodgedVoxelBreaksOnPullOut;

        public bool HasPendingBreakOnPullOut { get; private set; }
        public Vector3Int PendingBreakOnPullOutCoord { get; private set; }
        public int PendingBreakOnPullOutSlot { get; private set; }

        public bool ConsumePendingBreakOnPullOut(out Vector3Int voxelCoord, out int slot)
        {
            if (!HasPendingBreakOnPullOut)
            {
                voxelCoord = default;
                slot = 0;
                return false;
            }
            HasPendingBreakOnPullOut = false;
            voxelCoord = PendingBreakOnPullOutCoord;
            slot = PendingBreakOnPullOutSlot;
            return true;
        }

        public bool IsWeaponLodged => _slashPhase == BallisticSlashPhase.LodgedInTarget || _slashPhase == BallisticSlashPhase.PullingOut;
        public float LodgePullProgress01 => _lodgePullProgress01;
        public float LodgePenetrationDepth => _lodgePenetrationDepth;
        public Vector3 LodgedWorldAnchorPoint => _lodgedWorldAnchorPoint;
        public Vector3Int LodgedVoxelCoord => _lodgedVoxelCoord;
        public byte LodgedMaterialId => _lodgedMaterialId;

        public bool IsClutchEngaged { get; private set; }
        public bool IsActiveAttackSwing { get; private set; }
        public float BladeLocalSwingSpeedMetersPerSec { get; private set; }
        public bool IsParryStance => _isParryStance && _guardBreakTimer <= 0f;
        public bool IsParrying => IsParryStance;
        public bool IsChamberingOrSwinging => IsClutchEngaged || _slashPhase != BallisticSlashPhase.IdleInGuard || _angularVelocityRadPerSec.magnitude > 1.2f;
        public float CurrentSwingYawRad => _currentBladeAnglesRad.x;
        public float CurrentSwingPitchRad => _currentBladeAnglesRad.y;
        public float CurrentThrustExtensionMeters => _thrustExtensionMeters;
        public float CurrentAngularSpeedRadPerSec => _angularVelocityRadPerSec.magnitude;
        public float EdgeAlignment01 => _edgeAlignment01;
        public bool IsFlatBladeSlap => _edgeAlignment01 <= 0.45f;
        public Vector2 CurrentBladeAnglesRad => _currentBladeAnglesRad;
        public Vector2 AngularVelocityVec => _angularVelocityRadPerSec;
        public ReadOnlySpan<Vector3> PrevBladeWorldPoints => _prevBladeWorldPoints;
        public ReadOnlySpan<Vector3> CurrBladeWorldPoints => _currBladeWorldPoints;
        public bool AreBladePointsValid => _bladePointsInitialized;
        public CameraClutchController ClutchController => _clutch;

        // Task 3: Feint [Q], Morph [ScrollUp], Kick [F], Pommel Bash [RMB+F], Parry Spam & Stamina
        public bool IsFeintTriggeredLastFrame { get; private set; }
        public bool IsMorphTriggeredLastFrame { get; private set; }
        public bool IsCombatConsumingScrollOrQ => _slashPhase != BallisticSlashPhase.IdleInGuard || _isParryStance || _isThrustMode;
        public bool IsKickActive => _kickActiveTimer > 0f && !_isPommelBashActive;
        public bool IsPommelBashActive => _kickActiveTimer > 0f && _isPommelBashActive;
        public bool IsKickOrBashActive => _kickActiveTimer > 0f;
        public int CurrentKickOrBashId { get; private set; }
        public int ParrySpamCount => _parrySpamCount;
        public float CurrentDeflectWindowDuration =>
            _parrySpamCount <= 0 ? 0.28f : Mathf.Clamp(0.30f * Mathf.Pow(0.5f, _parrySpamCount), 0.10f, 0.28f);
        public float PendingStaminaCost { get; set; }
        public bool IsPlayerExhaustedLock { get; set; }
        public bool IsPlayerHypothermic { get; set; }

        public string LastCombatActionText { get; set; } =
            "Guard Duruşu Hazır (RMB+Fare: Kılıcı Konumla & Blok | LMB+Fare: Kesik | [Q]: Feint | [ScrollUp]: Morph | [F]: Tekme)";

        public static void GetWeaponStats(
            CombatWeaponArchetype archetype,
            out string displayName,
            out float massKg,
            out float bladeLengthM,
            out Vector3 visualScale)
        {
            switch (archetype)
            {
                case CombatWeaponArchetype.Greatsword:
                    displayName = "Ağır Kılıç (Zweihänder 5.6kg)";
                    massKg = 5.60f; bladeLengthM = 1.42f; visualScale = new Vector3(0.88f, 0.88f, 0.88f);
                    break;
                case CombatWeaponArchetype.Rapier:
                    displayName = "İnce Eskrim Kılıcı (Rapier 0.95kg)";
                    massKg = 0.95f; bladeLengthM = 1.22f; visualScale = Vector3.one;
                    break;
                case CombatWeaponArchetype.Katana:
                    displayName = "Katana (Kavisli Samuray 1.35kg)";
                    massKg = 1.35f; bladeLengthM = 1.12f; visualScale = Vector3.one;
                    break;
                default:
                    displayName = "Uzun Kılıç (Longsword 1.85kg)";
                    massKg = 1.85f; bladeLengthM = 1.10f; visualScale = Vector3.one;
                    break;
            }
        }

        public static string GetStanceDisplayName(CombatMartialStance stance) => stance switch
        {
            CombatMartialStance.HighGuard_VomTag => "Şövalye Duruşu (Sağ Dik Siper + Kusursuz Kontra/Riposte)",
            CombatMartialStance.Iaido_QuickDraw => "Iaido / Battojutsu (Sol Bel Kınından Şimşek Çekiş)",
            CombatMartialStance.Fencing_Punta => "Eskrim / Düello (Merkez İğne Saplama & Oto-Saptırma)",
            CombatMartialStance.TwoHand_Juggernaut => "Çift El Yarma (Sol Baş Üstü Zornhau + Kasırga & Blok Yarma)",
            _ => "Standart Duruş"
        };

        public static string GetStanceSpecialAbilitySummary(CombatMartialStance stance) => stance switch
        {
            CombatMartialStance.HighGuard_VomTag => "YETENEK: Blok/Çarpışma sonrası 1.6sn KUSURSUZ KONTRA (Riposte: 0ms, 1.55x Hız, 1.85x Hasar)",
            CombatMartialStance.Iaido_QuickDraw => "YETENEK: Kında 0.6sn şarj -> IAIJUTSU ŞİMŞEK KESİĞİ (+0.55m Menzil, 1.75x Hız, 1.60x Kesik)",
            CombatMartialStance.Fencing_Punta => "YETENEK: İĞNE HAMLESİ (LMB+İleri veya ScrollUp Morph: +0.82m Zırh Delici Saplama)",
            CombatMartialStance.TwoHand_Juggernaut => "YETENEK: KASIRGA ZİNCİRİ (Arka arkaya ters kesikte 0sn bekleme, 3x Kombo) + BLOK YARMA",
            _ => string.Empty
        };

        public string GetWeaponDisplayName()
        {
            GetWeaponStats(ActiveWeaponArchetype, out string displayName, out _, out _, out _);
            return displayName;
        }

        public string GetStanceDisplayName() => GetStanceDisplayName(ActiveMartialStance);

        public string GetGuardDirectionLabel()
        {
            if (ActiveMartialStance == CombatMartialStance.Iaido_QuickDraw &&
                _slashPhase == BallisticSlashPhase.IdleInGuard && !_isParryStance)
            {
                return $"Sol Bel Kınında (Iaido Şarj: %{(_iaidoSheatheCharge01 * 100f):F0})";
            }

            Vector2 g = _currentBladeAnglesRad;
            string vert = g.y < -0.22f ? "AŞAĞI (Alt Guard)" : (g.y > 0.35f ? "YUKARI (Üst Guard)" : "ORTA");
            string horiz = g.x < -0.25f ? "SOL" : (g.x > 0.25f ? "SAĞ" : "MERKEZ");
            string extra = _riposteWindowTimer > 0f
                ? $" [⚡ RIPOSTE HAZIR: {_riposteWindowTimer:F1}s!]"
                : (_momentumChainCount > 0 ? $" [🔥 KASIRGA ZİNCİRİ x{_momentumChainCount + 1}!]" : string.Empty);
            return $"{vert} / {horiz}{extra}";
        }

        public static Vector2 GetDefaultStanceGuardAngles(CombatMartialStance stance) => stance switch
        {
            CombatMartialStance.HighGuard_VomTag => new Vector2(0.42f, 0.96f),
            CombatMartialStance.Iaido_QuickDraw => new Vector2(-0.88f, -0.64f),
            CombatMartialStance.Fencing_Punta => new Vector2(0.08f, 0.14f),
            CombatMartialStance.TwoHand_Juggernaut => new Vector2(-0.56f, 0.72f),
            _ => new Vector2(0.42f, 0.96f)
        };

        public void EvaluateWeaponStanceCompatibility(
            bool playerMissingArm,
            out float speedMultiplier,
            out float damageMultiplier,
            out float tipDroopRad,
            out bool isSeverelyMismatched)
        {
            GetWeaponStats(ActiveWeaponArchetype, out _, out float massKg, out _, out _);
            bool singleHandStance = ActiveMartialStance == CombatMartialStance.Fencing_Punta ||
                                    ActiveMartialStance == CombatMartialStance.Iaido_QuickDraw ||
                                    playerMissingArm;
            float maxComfortableMass = singleHandStance ? 1.95f : 6.50f;
            float overload = massKg / maxComfortableMass;

            if (overload > 1.35f)
            {
                isSeverelyMismatched = true;
                speedMultiplier = Mathf.Clamp(1.0f / overload, 0.36f, 0.55f);
                damageMultiplier = 0.35f;
                tipDroopRad = -0.58f;
                return;
            }

            isSeverelyMismatched = false;
            tipDroopRad = 0f;

            switch (ActiveMartialStance)
            {
                case CombatMartialStance.HighGuard_VomTag:
                    if (ActiveWeaponArchetype == CombatWeaponArchetype.Longsword) { speedMultiplier = 1.22f; damageMultiplier = 1.28f; }
                    else if (ActiveWeaponArchetype == CombatWeaponArchetype.Greatsword) { speedMultiplier = 0.74f; damageMultiplier = 0.88f; tipDroopRad = -0.05f; }
                    else { speedMultiplier = 1.02f; damageMultiplier = 1.00f; }
                    break;
                case CombatMartialStance.Iaido_QuickDraw:
                    if (ActiveWeaponArchetype == CombatWeaponArchetype.Katana) { speedMultiplier = 1.68f; damageMultiplier = 1.48f; }
                    else if (ActiveWeaponArchetype == CombatWeaponArchetype.Longsword) { speedMultiplier = 0.92f; damageMultiplier = 0.90f; }
                    else { speedMultiplier = 1.05f; damageMultiplier = 0.85f; }
                    break;
                case CombatMartialStance.Fencing_Punta:
                    if (ActiveWeaponArchetype == CombatWeaponArchetype.Rapier) { speedMultiplier = 1.52f; damageMultiplier = _isThrustMode ? 1.95f : 0.88f; }
                    else { speedMultiplier = 0.88f; damageMultiplier = _isThrustMode ? 1.18f : 0.78f; }
                    break;
                case CombatMartialStance.TwoHand_Juggernaut:
                    if (ActiveWeaponArchetype == CombatWeaponArchetype.Greatsword) { speedMultiplier = 1.25f; damageMultiplier = 1.75f; }
                    else if (ActiveWeaponArchetype == CombatWeaponArchetype.Longsword) { speedMultiplier = 1.12f; damageMultiplier = 1.32f; }
                    else if (ActiveWeaponArchetype == CombatWeaponArchetype.Rapier) { speedMultiplier = 0.95f; damageMultiplier = 0.55f; }
                    else { speedMultiplier = 1.08f; damageMultiplier = 1.18f; }
                    break;
                default:
                    speedMultiplier = 1.0f; damageMultiplier = 1.0f;
                    break;
            }

            if (_riposteWindowTimer > 0f) { speedMultiplier *= 1.45f; damageMultiplier *= 1.65f; }
            if (_momentumChainCount > 0 && ActiveMartialStance == CombatMartialStance.TwoHand_Juggernaut)
            {
                speedMultiplier *= (1.0f + 0.16f * _momentumChainCount);
                damageMultiplier *= (1.0f + 0.22f * _momentumChainCount);
            }
            float clampedMastery = Mathf.Clamp01(StanceMastery01);
            if (clampedMastery > 0.001f)
            {
                speedMultiplier *= 1.0f + clampedMastery * 0.10f;
                damageMultiplier *= 1.0f + clampedMastery * 0.12f;
            }
            if (IsHalfSwordActive && _isThrustMode)
            {
                // Zirh delme carpani (HalfSwordArmorPenetrationMultiplier = 1.35x) vurus cozumleyicide tek kez uygulanir;
                // burada yalnizca kisa menzilli saplama hassasiyet/hiz avantaji eklenir.
                speedMultiplier *= 1.12f;
            }
            if (IsPlayerHypothermic) speedMultiplier *= 0.80f;
            if (IsPlayerExhaustedLock) speedMultiplier *= 0.55f;
        }

        /// <summary>Faz K.4: Verilen Dojo dovus stilinin acik olup olmadigini kontrol eder.</summary>
        public bool IsMartialStanceUnlocked(CombatMartialStance stance, bool bypassUnlock = false)
        {
            if (bypassUnlock || AllDojoStancesUnlocked) return true;
            byte bit = (byte)(1 << (int)stance);
            return (UnlockedStanceMask & bit) != 0;
        }

        /// <summary>Faz K.4: Dojo parsomeni veya egitim ile yeni dovus stilini kalici olarak acar.</summary>
        public bool UnlockMartialStance(CombatMartialStance stance, out string message)
        {
            byte bit = (byte)(1 << (int)stance);
            if ((UnlockedStanceMask & bit) != 0)
            {
                message = $"📜 {GetStanceDisplayName(stance)} zaten öğrenilmiş!";
                LastCombatActionText = message;
                StatusBannerHighlightTimer = 2.6f;
                return false;
            }

            UnlockedStanceMask |= bit;
            if ((UnlockedStanceMask & 0x0F) == 0x0F)
            {
                AllDojoStancesUnlocked = true;
            }

            ActiveMartialStance = stance;
            _guardAnglesRad = GetDefaultStanceGuardAngles(stance);
            _targetWristAnglesRad = _guardAnglesRad;
            _currentBladeAnglesRad = _guardAnglesRad;
            _slashPhase = BallisticSlashPhase.IdleInGuard;
            _iaidoSheatheCharge01 = stance == CombatMartialStance.Iaido_QuickDraw ? 1.0f : 0f;
            message = $"📜 YENİ DOJO STİLİ ÖĞRENİLDİ: {GetStanceDisplayName(stance)}! ({GetStanceSpecialAbilitySummary(stance)})";
            LastCombatActionText = message;
            StatusBannerHighlightTimer = 4.2f;
            return true;
        }

        /// <summary>Faz K.4: Temiz isabet/parry/Winden ile stil ustaligini (StanceMastery01) artirir.</summary>
        public void GainStanceMastery(float delta01)
        {
            if (delta01 <= 0f) return;
            StanceMastery01 = Mathf.Clamp01(StanceMastery01 + delta01);
        }

        public void NotifyCleanHitForMastery(bool isSweetSpot)
        {
            GainStanceMastery(isSweetSpot ? 0.035f : 0.020f);
        }

        /// <summary>Faz K.4: Namlu temas noktasi ve bagil yaklasma hizina gore kinetik hasar carpanini hesaplar.</summary>
        public float EvaluateStrikeKineticMultiplier(
            float hitNormalizedU,
            float closingSpeedMps,
            out bool isHiltGlance,
            out bool isSweetSpot)
        {
            return MeleeBiomechanicsSolver.EvaluateKineticHitMultiplier(
                hitNormalizedU,
                closingSpeedMps,
                _edgeAlignment01,
                out isHiltGlance,
                out isSweetSpot);
        }

        /// <summary>Faz K.6: Yari-Kilic (Halbschwert [X]) modunu acip kapatir.</summary>
        public bool ToggleHalfSwordMode(bool playerLeftArmSevered = false)
        {
            if (!IsHalfSwordActive && playerLeftArmSevered)
            {
                StatusBannerHighlightTimer = 2.6f;
                LastCombatActionText = "⚠️ Sol kol olmadan Yarı-Kılıç (Halbschwert) tutuşu yapılamaz!";
                return false;
            }

            IsHalfSwordActive = !IsHalfSwordActive;
            StatusBannerHighlightTimer = 3.2f;
            LastCombatActionText = IsHalfSwordActive
                ? "⚔️ YARI-KILIÇ MODU (HALBSCHWERT [X] AÇIK): Sol el orta namluda (+0.28m) | Menzil ~0.60m (Dar Alan) | Zırh Delme 1.35x!"
                : "⚔️ YARI-KILIÇ MODU KAPALI: Standart kabza tutuşuna dönüldü.";
            return IsHalfSwordActive;
        }

        /// <summary>Faz K.5: Kilic-kilica carpismada Bind (Kilic Kilidi, 0.25-0.55s) evresine girer.</summary>
        public void EnterSwordBindClash(
            Vector3 clashWorldPos,
            float defenderContactU,
            float attackerContactU,
            float bladeCrossAngleDeg,
            Vector2 opponentWeakDirUnit)
        {
            _bindLeverageAdvantage = MeleeBiomechanicsSolver.EvaluateBindLeverageAdvantage(
                defenderContactU, attackerContactU, bladeCrossAngleDeg);
            _bindDurationSec = Mathf.Clamp(
                Mathf.Lerp(0.30f, 0.55f, Mathf.Clamp01((_bindLeverageAdvantage + 1.0f) * 0.5f)),
                0.25f,
                0.55f);
            _bindTimerSec = _bindDurationSec;
            _bindContactWorldPos = clashWorldPos;
            _bindOpponentWeakDirUnit = opponentWeakDirUnit.sqrMagnitude > 0.01f
                ? opponentWeakDirUnit.normalized
                : new Vector2(1f, 0f);

            _slashPhase = BallisticSlashPhase.BoundInClash;
            IsActiveAttackSwing = false;
            _slashProgress01 = 0f;
            _angularVelocityRadPerSec *= 0.15f;
            _hasPendingBindScrape = true;
            _pendingBindScrapePos = clashWorldPos;
            TriggerHitStop(0.036f);

            string weakDirHint = _bindOpponentWeakDirUnit.x >= 0f ? "SAĞA" : "SOLA";
            StatusBannerHighlightTimer = 2.8f;
            LastCombatActionText =
                $"⚔️ KILIÇ KİLİDİ (BIND | Kaldıraç={_bindLeverageAdvantage:+0.00;-0.00})! {_bindDurationSec:0.00}s içinde fareyi {weakDirHint} kırarak WINDEN (Sarma) yap!";
        }

        public bool ConsumePendingBindScrape(out Vector3 worldPos)
        {
            if (!_hasPendingBindScrape)
            {
                worldPos = default;
                return false;
            }
            _hasPendingBindScrape = false;
            worldPos = _pendingBindScrapePos;
            return true;
        }

        public bool ConsumePendingWindenBreak(out Vector3 worldPos, out float leverageAdvantage)
        {
            if (!_hasPendingWindenBreak)
            {
                worldPos = default;
                leverageAdvantage = 0f;
                return false;
            }
            _hasPendingWindenBreak = false;
            worldPos = _pendingWindenWorldPos;
            leverageAdvantage = _pendingWindenLeverage;
            return true;
        }

        public void CycleMartialStance(bool bypassUnlock = false)
        {
            CombatMartialStance nextStance = ActiveMartialStance;
            bool foundOtherUnlocked = false;
            for (int step = 1; step <= 4; step++)
            {
                var candidate = (CombatMartialStance)(((int)ActiveMartialStance + step) % 4);
                if (candidate == ActiveMartialStance) break;
                if (IsMartialStanceUnlocked(candidate, bypassUnlock))
                {
                    nextStance = candidate;
                    foundOtherUnlocked = true;
                    break;
                }
            }

            if (!foundOtherUnlocked)
            {
                StatusBannerHighlightTimer = 3.2f;
                LastCombatActionText =
                    $"🔒 Diğer Dojo stilleri kilitli! Mevcut: {GetStanceDisplayName(ActiveMartialStance)} (Yeni stilleri Dojo parşömenleriyle aç!)";
                return;
            }

            ActiveMartialStance = nextStance;
            _guardAnglesRad = GetDefaultStanceGuardAngles(ActiveMartialStance);
            _targetWristAnglesRad = _guardAnglesRad;
            _currentBladeAnglesRad = _guardAnglesRad;
            _postSlashHoldBeforeVerticalTimer = 0f;
            _preChamberWindowTimer = 0f;
            _slashPhase = BallisticSlashPhase.IdleInGuard;
            _momentumChainCount = 0;
            _iaidoSheatheCharge01 = ActiveMartialStance == CombatMartialStance.Iaido_QuickDraw ? 1.0f : 0f;
            StatusBannerHighlightTimer = 4.2f;
            EvaluateWeaponStanceCompatibility(false, out float spd, out float dmg, out _, out bool mismatch);
            GetWeaponStats(ActiveWeaponArchetype, out string wName, out _, out _, out _);
            string warn = mismatch
                ? " [⚠️ UYUMSUZ! Silah çok ağır -> Uç sarkar, 2.5x yavaşlar ve Guard Break cezası!]"
                : $" [Hız {spd:0.00}x | Hasar {dmg:0.00}x | Ustalık %{(StanceMastery01 * 100f):F0} | {GetStanceSpecialAbilitySummary(ActiveMartialStance)}]";
            LastCombatActionText = $"DÖVÜŞ STİLİ DEĞİŞTİ [G]: {GetStanceDisplayName(ActiveMartialStance)} + {wName}{warn}";
        }

        public bool SetMartialStanceDirect(CombatMartialStance stance, bool bypassUnlock = false)
        {
            if (!IsMartialStanceUnlocked(stance, bypassUnlock))
            {
                StatusBannerHighlightTimer = 3.2f;
                LastCombatActionText = $"🔒 {GetStanceDisplayName(stance)} henüz kilitli (Dojo parşömeni ile açılır).";
                return false;
            }

            ActiveMartialStance = stance;
            _guardAnglesRad = GetDefaultStanceGuardAngles(ActiveMartialStance);
            _targetWristAnglesRad = _guardAnglesRad;
            _currentBladeAnglesRad = _guardAnglesRad;
            _postSlashHoldBeforeVerticalTimer = 0f;
            _preChamberWindowTimer = 0f;
            _slashPhase = BallisticSlashPhase.IdleInGuard;
            _momentumChainCount = 0;
            _iaidoSheatheCharge01 = ActiveMartialStance == CombatMartialStance.Iaido_QuickDraw ? 1.0f : 0f;
            StatusBannerHighlightTimer = 3.8f;
            EvaluateWeaponStanceCompatibility(false, out float spd, out float dmg, out _, out bool mismatch);
            GetWeaponStats(ActiveWeaponArchetype, out string wName, out _, out _, out _);
            string warn = mismatch
                ? " [⚠️ UYUMSUZ AĞIRLIK!]"
                : $" [Hız {spd:0.00}x | Hasar {dmg:0.00}x | Ustalık %{(StanceMastery01 * 100f):F0}]";
            LastCombatActionText = $"⚔️ DÖVÜŞ STİLİ: {GetStanceDisplayName(ActiveMartialStance)} + {wName}{warn}";
            return true;
        }

        public static string GetStanceLabelForWheel(CombatMartialStance s) => GetStanceDisplayName(s);

        /// <summary>Faz K.4: Aktif kilic arketipini dogrudan ayarlar ve gorsel olcegi/meshi yeniler.</summary>
        public void SetWeaponArchetype(CombatWeaponArchetype archetype, Transform? weaponPivot = null)
        {
            if (ActiveWeaponArchetype == archetype && _builtMeshArchetypeId == (int)archetype)
            {
                if (weaponPivot != null) ApplyWeaponArchetypeScale(weaponPivot);
                return;
            }

            ActiveWeaponArchetype = archetype;
            _builtMeshArchetypeId = -1;
            ApplyWeaponArchetypeScale(weaponPivot);
            StatusBannerHighlightTimer = 3.4f;
            EvaluateWeaponStanceCompatibility(false, out float spd, out float dmg, out _, out bool mismatch);
            GetWeaponStats(ActiveWeaponArchetype, out string wName, out float wMass, out _, out _);
            string warn = mismatch
                ? " [⚠️ UYUMSUZ! Bu tek-el stil bu ağırlıktaki kılıç için uygun değil!]"
                : $" [Kütle={wMass:0.00}kg | Hız={spd:0.00}x | Hasar={dmg:0.00}x]";
            LastCombatActionText = $"KILIÇ SEÇİLDİ: {wName} | Aktif Stil: {GetStanceDisplayName(ActiveMartialStance)}{warn}";
        }

        public void SetWeaponArchetypeAndStance(
            CombatWeaponArchetype archetype,
            CombatMartialStance stance,
            Transform? weaponPivot = null)
        {
            ActiveWeaponArchetype = archetype;
            ActiveMartialStance = stance;
            _guardAnglesRad = GetDefaultStanceGuardAngles(stance);
            _targetWristAnglesRad = _guardAnglesRad;
            _currentBladeAnglesRad = _guardAnglesRad;
            _angularVelocityRadPerSec = Vector2.zero;
            _bodyMomentumLocalVel = Vector3.zero;
            _slashPhase = BallisticSlashPhase.IdleInGuard;
            _postSwingRecoveryTimer = 0f;
            _overswingStaggerTimer = 0f;
            _builtMeshArchetypeId = -1;
            ApplyWeaponArchetypeScale(weaponPivot);
        }

        public void CycleWeaponArchetype(Transform? weaponPivot)
        {
            ActiveWeaponArchetype = (CombatWeaponArchetype)(((int)ActiveWeaponArchetype + 1) % 4);
            _builtMeshArchetypeId = -1;
            ApplyWeaponArchetypeScale(weaponPivot);
            StatusBannerHighlightTimer = 4.2f;
            EvaluateWeaponStanceCompatibility(false, out float spd, out float dmg, out _, out bool mismatch);
            GetWeaponStats(ActiveWeaponArchetype, out string wName, out float wMass, out _, out _);
            string warn = mismatch
                ? " [⚠️ UYUMSUZ! Bu tek-el stil bu ağırlıktaki kılıç için uygun değil!]"
                : $" [Kütle={wMass:0.00}kg | Hız={spd:0.00}x | Hasar={dmg:0.00}x]";
            LastCombatActionText = $"KILIÇ DEĞİŞTİ [1 / F8]: {wName} | Aktif Stil: {GetStanceDisplayName(ActiveMartialStance)}{warn}";
        }

        public void ApplyWeaponArchetypeScale(Transform? weaponPivot)
        {
            if (weaponPivot == null) return;
            MeshFilter? mf = weaponPivot.GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != null &&
                mf.sharedMesh.name.IndexOf("ToolPrimitiveKnife", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return;
            }

            GetWeaponStats(ActiveWeaponArchetype, out _, out _, out _, out Vector3 scale);
            if ((weaponPivot.localScale - scale).sqrMagnitude > 1e-5f)
            {
                weaponPivot.localScale = scale;
            }

            Mesh forgedMesh = GetOrLoadForgedSwordMesh(ActiveWeaponArchetype);
            if (_builtMeshArchetypeId != (int)ActiveWeaponArchetype || (mf != null && mf.sharedMesh != forgedMesh))
            {
                RebuildWeaponArchetypeVisualMesh(weaponPivot, ActiveWeaponArchetype);
                _builtMeshArchetypeId = (int)ActiveWeaponArchetype;
            }
        }

        public static void RebuildWeaponArchetypeVisualMesh(Transform weaponPivot, CombatWeaponArchetype archetype)
        {
            MeshFilter? mf = weaponPivot.GetComponent<MeshFilter>();
            if (mf == null) return;

            Transform? legacySocketBlade = weaponPivot.Find("Socket_VoxelBlade");
            if (legacySocketBlade != null && legacySocketBlade.gameObject.activeSelf)
            {
                legacySocketBlade.gameObject.SetActive(false);
            }
            Transform? legacyDamascus = weaponPivot.Find("Forged16x32x4_DamascusSteelBlade");
            if (legacyDamascus != null && legacyDamascus.gameObject.activeSelf)
            {
                legacyDamascus.gameObject.SetActive(false);
            }

            Mesh targetMesh = GetOrLoadForgedSwordMesh(archetype);
            if (mf.sharedMesh != targetMesh)
            {
                mf.sharedMesh = targetMesh;
            }

            if (weaponPivot.TryGetComponent<MeshRenderer>(out MeshRenderer mr))
            {
                Material? steelMat = ResolveForgedWeaponSteelMaterial(mr.sharedMaterial);
                if (steelMat != null && mr.sharedMaterial != steelMat)
                {
                    mr.sharedMaterial = steelMat;
                }
            }
        }

        private static Mesh BuildProceduralHexSwordMesh(CombatWeaponArchetype archetype)
        {
            var verts = new List<Vector3>(256);
            var colors = new List<Color32>(256);
            var tris = new List<int>(512);

            static void AddBox(List<Vector3> v, List<Color32> c, List<int> t, Vector3 center, Vector3 he, Color32 bCol, Color32 tCol)
            {
                int b = v.Count;
                v.Add(center + new Vector3(-he.x, -he.y, -he.z));
                v.Add(center + new Vector3(he.x, -he.y, -he.z));
                v.Add(center + new Vector3(he.x, -he.y, he.z));
                v.Add(center + new Vector3(-he.x, -he.y, he.z));
                v.Add(center + new Vector3(-he.x, he.y, -he.z));
                v.Add(center + new Vector3(he.x, he.y, -he.z));
                v.Add(center + new Vector3(he.x, he.y, he.z));
                v.Add(center + new Vector3(-he.x, he.y, he.z));
                for (int i = 0; i < 4; i++) c.Add(bCol);
                for (int i = 0; i < 4; i++) c.Add(tCol);
                ReadOnlySpan<int> idx = stackalloc int[36]
                {
                    0,4,5, 0,5,1, 1,5,6, 1,6,2, 2,6,7, 2,7,3,
                    3,7,4, 3,4,0, 4,7,6, 4,6,5, 3,0,1, 3,1,2
                };
                for (int i = 0; i < idx.Length; i++) t.Add(b + idx[i]);
            }

            static void AddTaperedBox(
                List<Vector3> v, List<Color32> c, List<int> t,
                float yBot, float yTop,
                Vector2 halfBotXZ, Vector2 halfTopXZ,
                float xOffsetBot, float xOffsetTop,
                Color32 bCol, Color32 tCol)
            {
                int b = v.Count;
                v.Add(new Vector3(xOffsetBot - halfBotXZ.x, yBot, -halfBotXZ.y));
                v.Add(new Vector3(xOffsetBot + halfBotXZ.x, yBot, -halfBotXZ.y));
                v.Add(new Vector3(xOffsetBot + halfBotXZ.x, yBot,  halfBotXZ.y));
                v.Add(new Vector3(xOffsetBot - halfBotXZ.x, yBot,  halfBotXZ.y));
                v.Add(new Vector3(xOffsetTop - halfTopXZ.x, yTop, -halfTopXZ.y));
                v.Add(new Vector3(xOffsetTop + halfTopXZ.x, yTop, -halfTopXZ.y));
                v.Add(new Vector3(xOffsetTop + halfTopXZ.x, yTop,  halfTopXZ.y));
                v.Add(new Vector3(xOffsetTop - halfTopXZ.x, yTop,  halfTopXZ.y));
                for (int i = 0; i < 4; i++) c.Add(bCol);
                for (int i = 0; i < 4; i++) c.Add(tCol);
                ReadOnlySpan<int> idx = stackalloc int[36]
                {
                    0,4,5, 0,5,1, 1,5,6, 1,6,2, 2,6,7, 2,7,3,
                    3,7,4, 3,4,0, 4,7,6, 4,6,5, 3,0,1, 3,1,2
                };
                for (int i = 0; i < idx.Length; i++) t.Add(b + idx[i]);
            }

            static void AddHexBladeSegment(
                List<Vector3> v, List<Color32> c, List<int> t,
                float yBot, float yTop,
                float hwBot, float fwBot, float htBot,
                float hwTop, float fwTop, float htTop,
                Color32 fullerColBot, Color32 edgeColBot,
                Color32 fullerColTop, Color32 edgeColTop)
            {
                int b = v.Count;
                // Alt 6-gen kesit (ince-yassi fuller + keskin pahli agiz)
                v.Add(new Vector3(-hwBot, yBot, 0f));      c.Add(edgeColBot);
                v.Add(new Vector3(-fwBot, yBot, -htBot));  c.Add(fullerColBot);
                v.Add(new Vector3( fwBot, yBot, -htBot));  c.Add(fullerColBot);
                v.Add(new Vector3( hwBot, yBot, 0f));      c.Add(edgeColBot);
                v.Add(new Vector3( fwBot, yBot,  htBot));  c.Add(fullerColBot);
                v.Add(new Vector3(-fwBot, yBot,  htBot));  c.Add(fullerColBot);
                // Ust 6-gen kesit
                v.Add(new Vector3(-hwTop, yTop, 0f));      c.Add(edgeColTop);
                v.Add(new Vector3(-fwTop, yTop, -htTop));  c.Add(fullerColTop);
                v.Add(new Vector3( fwTop, yTop, -htTop));  c.Add(fullerColTop);
                v.Add(new Vector3( hwTop, yTop, 0f));      c.Add(edgeColTop);
                v.Add(new Vector3( fwTop, yTop,  htTop));  c.Add(fullerColTop);
                v.Add(new Vector3(-fwTop, yTop,  htTop));  c.Add(fullerColTop);
                for (int i = 0; i < 6; i++)
                {
                    int j = (i + 1) % 6;
                    t.Add(b + i);     t.Add(b + 6 + i); t.Add(b + 6 + j);
                    t.Add(b + i);     t.Add(b + 6 + j); t.Add(b + j);
                }
            }

            static void AddHexBladeTip(
                List<Vector3> v, List<Color32> c, List<int> t,
                float yBase, float yTip,
                float hwBase, float fwBase, float htBase,
                Color32 fullerCol, Color32 edgeCol, Color32 tipCol)
            {
                int b = v.Count;
                v.Add(new Vector3(-hwBase, yBase, 0f));       c.Add(edgeCol);
                v.Add(new Vector3(-fwBase, yBase, -htBase));  c.Add(fullerCol);
                v.Add(new Vector3( fwBase, yBase, -htBase));  c.Add(fullerCol);
                v.Add(new Vector3( hwBase, yBase, 0f));       c.Add(edgeCol);
                v.Add(new Vector3( fwBase, yBase,  htBase));  c.Add(fullerCol);
                v.Add(new Vector3(-fwBase, yBase,  htBase));  c.Add(fullerCol);
                int tipIdx = b + 6;
                v.Add(new Vector3(0f, yTip, 0f));             c.Add(tipCol);
                for (int i = 0; i < 6; i++)
                {
                    int j = (i + 1) % 6;
                    t.Add(b + i); t.Add(tipIdx); t.Add(b + j);
                }
            }

            switch (archetype)
            {
                case CombatWeaponArchetype.Greatsword:
                {
                    // Devir 078: Zarif, ince-yassi tarihsel Zweihander (~0.018m sirt kalinligi, fuller + pahli agiz,
                    // belirgin balcak + yan koruma halkalari + deri ricasso + parierhaken kancalari + sivri uc)
                    Color32 gripLeather = new(62, 34, 20, 255);
                    Color32 gripAccent = new(96, 56, 30, 255);
                    Color32 antiqueBrass = new(184, 146, 58, 255);
                    Color32 guardSteel = new(102, 110, 124, 255);
                    Color32 fullerDark = new(104, 114, 130, 255);
                    Color32 steelMid = new(168, 178, 194, 255);
                    Color32 brightEdge = new(228, 236, 248, 255);
                    Color32 tipGleam = new(244, 248, 255, 255);

                    // 1) Faceted armut (scent-stopper) topuz (pommel)
                    AddTaperedBox(verts, colors, tris, -0.315f, -0.285f, new(0.011f, 0.011f), new(0.022f, 0.019f), 0f, 0f, antiqueBrass, antiqueBrass);
                    AddTaperedBox(verts, colors, tris, -0.285f, -0.255f, new(0.022f, 0.019f), new(0.012f, 0.013f), 0f, 0f, antiqueBrass, guardSteel);

                    // 2) Ince iki-el bel kivrimli deri kabza + orta pirinc bilezik (y = -0.255 .. 0.000)
                    AddTaperedBox(verts, colors, tris, -0.255f, -0.135f, new(0.013f, 0.015f), new(0.015f, 0.017f), 0f, 0f, gripLeather, gripAccent);
                    AddBox(verts, colors, tris, new(0f, -0.130f, 0f), new(0.017f, 0.007f, 0.019f), antiqueBrass, antiqueBrass);
                    AddTaperedBox(verts, colors, tris, -0.123f,  0.000f, new(0.015f, 0.017f), new(0.014f, 0.016f), 0f, 0f, gripAccent, gripLeather);

                    // 3) Belirgin ince balcak (alt yuzu y = 0.000m!) + quillon uclari + yan koruma halkalari
                    AddBox(verts, colors, tris, new(0f, 0.010f, 0f), new(0.165f, 0.010f, 0.011f), guardSteel, antiqueBrass);
                    AddTaperedBox(verts, colors, tris, 0.004f, 0.042f, new(0.010f, 0.009f), new(0.006f, 0.007f), -0.165f, -0.192f, guardSteel, antiqueBrass);
                    AddTaperedBox(verts, colors, tris, 0.004f, 0.042f, new(0.010f, 0.009f), new(0.006f, 0.007f),  0.165f,  0.192f, guardSteel, antiqueBrass);
                    AddBox(verts, colors, tris, new(0f, 0.010f, -0.028f), new(0.042f, 0.007f, 0.006f), antiqueBrass, antiqueBrass);
                    AddBox(verts, colors, tris, new(0f, 0.010f,  0.028f), new(0.042f, 0.007f, 0.006f), antiqueBrass, antiqueBrass);

                    // 4) Deri sargili ince Ricasso (y = +0.020 .. +0.195) + Parierhaken (parry lugs)
                    AddHexBladeSegment(verts, colors, tris,
                        0.020f, 0.195f,
                        hwBot: 0.021f, fwBot: 0.010f, htBot: 0.0080f,
                        hwTop: 0.020f, fwTop: 0.009f, htTop: 0.0076f,
                        gripLeather, guardSteel, gripAccent, fullerDark);
                    AddTaperedBox(verts, colors, tris, 0.190f, 0.242f, new(0.012f, 0.0070f), new(0.005f, 0.0042f), -0.022f, -0.084f, guardSteel, brightEdge);
                    AddTaperedBox(verts, colors, tris, 0.190f, 0.242f, new(0.012f, 0.0070f), new(0.005f, 0.0042f),  0.022f,  0.084f, guardSteel, brightEdge);

                    // 5) Ince-yassi Zweihander 6-gen namlu
                    AddHexBladeSegment(verts, colors, tris,
                        0.195f, 0.560f,
                        hwBot: 0.028f, fwBot: 0.010f, htBot: 0.0078f,
                        hwTop: 0.023f, fwTop: 0.0080f, htTop: 0.0066f,
                        fullerDark, steelMid, fullerDark, brightEdge);
                    AddHexBladeSegment(verts, colors, tris,
                        0.560f, 0.940f,
                        hwBot: 0.023f, fwBot: 0.0080f, htBot: 0.0066f,
                        hwTop: 0.015f, fwTop: 0.0050f, htTop: 0.0048f,
                        fullerDark, brightEdge, steelMid, tipGleam);
                    AddHexBladeTip(verts, colors, tris,
                        0.940f, 1.120f,
                        hwBase: 0.015f, fwBase: 0.0050f, htBase: 0.0048f,
                        steelMid, tipGleam, tipGleam);
                    break;
                }
                case CombatWeaponArchetype.Rapier:
                {
                    Color32 gripCol = new(104, 30, 38, 255), silverCup = new(196, 206, 220, 255), goldTrim = new(214, 178, 82, 255), needleBlade = new(235, 244, 255, 255);
                    AddTaperedBox(verts, colors, tris, -0.155f, -0.118f, new(0.008f, 0.008f), new(0.016f, 0.016f), 0f, 0f, goldTrim, goldTrim);
                    AddTaperedBox(verts, colors, tris, -0.118f, 0.000f, new(0.011f, 0.010f), new(0.012f, 0.011f), 0f, 0f, gripCol, gripCol);
                    AddBox(verts, colors, tris, new(0.058f, -0.055f, 0f), new(0.005f, 0.058f, 0.006f), goldTrim, goldTrim);
                    AddTaperedBox(verts, colors, tris, -0.042f, 0.016f, new(0.058f, 0.058f), new(0.018f, 0.018f), 0f, 0f, goldTrim, silverCup);
                    AddBox(verts, colors, tris, new(0f, 0.007f, 0f), new(0.130f, 0.006f, 0.007f), goldTrim, goldTrim);
                    AddHexBladeSegment(verts, colors, tris, 0.020f, 0.880f, 0.011f, 0.003f, 0.0045f, 0.0045f, 0.0015f, 0.0022f, silverCup, needleBlade, silverCup, needleBlade);
                    AddHexBladeTip(verts, colors, tris, 0.880f, 1.015f, 0.0045f, 0.0015f, 0.0022f, silverCup, needleBlade, needleBlade);
                    break;
                }
                case CombatWeaponArchetype.Katana:
                {
                    Color32 tsukaCol = new(38, 34, 46, 255), wrapRed = new(148, 36, 42, 255), tsubaGold = new(196, 158, 66, 255), muneDark = new(82, 92, 108, 255), hamonBright = new(236, 242, 252, 255);
                    AddTaperedBox(verts, colors, tris, -0.235f, 0.000f, new(0.015f, 0.011f), new(0.016f, 0.012f), 0f, 0f, tsukaCol, wrapRed);
                    AddBox(verts, colors, tris, new(0f, 0.004f, 0f), new(0.040f, 0.004f, 0.038f), tsubaGold, tsubaGold);
                    AddHexBladeSegment(verts, colors, tris, 0.020f, 0.450f, 0.015f, 0.005f, 0.0040f, 0.013f, 0.004f, 0.0034f, muneDark, hamonBright, muneDark, hamonBright);
                    AddHexBladeSegment(verts, colors, tris, 0.450f, 0.815f, 0.013f, 0.004f, 0.0034f, 0.011f, 0.003f, 0.0028f, muneDark, hamonBright, muneDark, hamonBright);
                    AddHexBladeTip(verts, colors, tris, 0.815f, 0.878f, 0.011f, 0.003f, 0.0028f, muneDark, hamonBright, hamonBright);
                    break;
                }
                default:
                {
                    Color32 gripCol = new(74, 44, 26, 255), goldGuard = new(196, 158, 66, 255), fullerDark = new(92, 102, 118, 255), steelBase = new(175, 186, 204, 255), steelTip = new(236, 242, 252, 255);
                    AddTaperedBox(verts, colors, tris, -0.230f, -0.180f, new(0.012f, 0.011f), new(0.022f, 0.017f), 0f, 0f, goldGuard, goldGuard);
                    AddTaperedBox(verts, colors, tris, -0.180f, 0.000f, new(0.013f, 0.011f), new(0.016f, 0.013f), 0f, 0f, gripCol, gripCol);
                    AddBox(verts, colors, tris, new(0f, 0.010f, 0f), new(0.128f, 0.010f, 0.012f), goldGuard, goldGuard);
                    AddHexBladeSegment(verts, colors, tris, 0.020f, 0.560f, 0.024f, 0.007f, 0.0052f, 0.018f, 0.005f, 0.0040f, fullerDark, steelBase, fullerDark, steelTip);
                    AddHexBladeSegment(verts, colors, tris, 0.560f, 0.835f, 0.018f, 0.005f, 0.0040f, 0.012f, 0.003f, 0.0028f, fullerDark, steelTip, steelBase, steelTip);
                    AddHexBladeTip(verts, colors, tris, 0.835f, 0.935f, 0.012f, 0.003f, 0.0028f, steelBase, steelTip, steelTip);
                    break;
                }
            }

            Mesh mesh = new Mesh { name = $"ProceduralSword_{archetype}" };
            mesh.SetVertices(verts);
            mesh.SetColors(colors);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>
        /// Faz K.6 (Halbschwert / Yari-Kilic): Sol elin kavrayacagi arketipe ozel Yari-Kilic dunya soketini dondurur.
        /// Katana ve Rapier asla keskin namluya cikmaz (kabza soketinde kalir).
        /// </summary>
        public Vector3 GetHalfSwordMidBladeWorldSocket(Transform weaponPivot)
        {
            GetWeaponArchetypeGripLocalSockets(
                ActiveWeaponArchetype,
                isHalfSword: true,
                leftArmSevered: false,
                out _,
                out float halfSwordLeftY,
                out _);
            return weaponPivot.TransformPoint(new Vector3(0f, halfSwordLeftY, 0f));
        }

        /// <summary>
        /// Aktif kilicin gercek dunya kabza kavrama soketlerini (Sag El = balcak/tsuba alti, Sol El = alt kabza veya Halbschwert) dondurur.
        /// Tum 4 dovme kilicta balcak alt yuzu y = 0.00m oldugundan eller hicbir zaman keskin namluyu tutmaz!
        /// </summary>
        public bool TryGetWeaponGripWorldSockets(
            Transform? weaponPivot,
            bool playerLeftArmSevered,
            out Vector3 rightGripWorld,
            out Vector3 leftGripWorld,
            out bool useTwoHands)
        {
            rightGripWorld = Vector3.zero;
            leftGripWorld = Vector3.zero;
            useTwoHands = false;
            if (weaponPivot == null || !weaponPivot.gameObject.activeInHierarchy) return false;

            MeshFilter? mf = weaponPivot.GetComponent<MeshFilter>();
            string? meshName = mf != null && mf.sharedMesh != null ? mf.sharedMesh.name : null;
            bool isPrimitiveKnife = meshName != null &&
                                    meshName.Length > 0 &&
                                    meshName.IndexOf("ToolPrimitiveKnife", StringComparison.OrdinalIgnoreCase) >= 0;
            if (isPrimitiveKnife)
            {
                // Ilkel tas bicak istisnasi: yalnizca ahsap sap bolgesinden tek el tutus
                rightGripWorld = weaponPivot.TransformPoint(new Vector3(0f, -0.055f, 0f));
                leftGripWorld = weaponPivot.TransformPoint(new Vector3(0f, -0.110f, 0f));
                useTwoHands = false;
                return true;
            }

            GetWeaponArchetypeGripLocalSockets(
                ActiveWeaponArchetype,
                IsHalfSwordActive && !playerLeftArmSevered,
                playerLeftArmSevered,
                out float rightY,
                out float leftY,
                out useTwoHands);

            rightGripWorld = weaponPivot.TransformPoint(new Vector3(0f, rightY, 0f));
            leftGripWorld = weaponPivot.TransformPoint(new Vector3(0f, leftY, 0f));
            return true;
        }

        /// <summary>
        /// Eski sahte/kopuk FPS_WeaponHandsRig cocuk objesi varsa sahneden temizler.
        /// </summary>
        private static void CleanupLegacyFakeWeaponHandsRig(Transform weaponPivot)
        {
            Transform? legacy = weaponPivot.Find("FPS_WeaponHandsRig");
            if (legacy != null)
            {
                legacy.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(legacy.gameObject);
            }
        }

        /// <summary>
        /// Kamera onundeki dik duvar/sutun acikligini (0-GC) olcer. Zemin/yokuslari (wy+1 bos) dik duvar saymaz.
        /// </summary>
        private static float SampleFrontWallClearanceMeters(
            UnityEngine.Camera? playerCamera,
            Dictionary<(int cx, int cz), uint[]>? worldChunks,
            float maxCheckDist)
        {
            if (playerCamera == null || worldChunks == null || worldChunks.Count == 0) return maxCheckDist;

            Transform ct = playerCamera.transform;
            Vector3 origin = ct.position - Vector3.up * 0.14f;
            Vector3 fwd = ct.forward;
            Vector3 flatFwd = new Vector3(fwd.x, 0f, fwd.z);
            if (flatFwd.sqrMagnitude < 0.01f) flatFwd = Vector3.forward;
            else flatFwd.Normalize();

            // Merkez + ±18° omuz hizasi 3 isinla en yakin dik duvar mesafesini olc
            float bestClearance = maxCheckDist;
            Quaternion leftQ = Quaternion.Euler(0f, -18f, 0f);
            Quaternion rightQ = Quaternion.Euler(0f, 18f, 0f);

            for (int r = 0; r < 3; r++)
            {
                Vector3 rayDir = r == 0 ? flatFwd : (r == 1 ? (leftQ * flatFwd) : (rightQ * flatFwd));
                for (float d = 0.22f; d <= bestClearance; d += 0.10f)
                {
                    Vector3 p = origin + rayDir * d;
                    int wx = Mathf.FloorToInt(p.x), wy = Mathf.FloorToInt(p.y), wz = Mathf.FloorToInt(p.z);
                    uint raw = Stage1PlayerMovementBridge.ReadWorldVoxelRaw(worldChunks, wx, wy, wz);
                    if (!VoxelBitUtility.IsPhysicallySolid(raw)) continue;

                    // Yalnizca gercek dik duvar/sutun (uzerindeki voksel de kati veya oyuncu bas hizasinda kati)
                    uint above = Stage1PlayerMovementBridge.ReadWorldVoxelRaw(worldChunks, wx, wy + 1, wz);
                    if (!VoxelBitUtility.IsPhysicallySolid(above)) continue;

                    if (d < bestClearance) bestClearance = d;
                    break;
                }
            }
            return bestClearance;
        }

        public bool ConsumePendingToolVoxelHit(out Vector3Int voxelCoord, out float impactPower)
        {
            if (!HasPendingToolVoxelHit) { voxelCoord = default; impactPower = 0f; return false; }
            HasPendingToolVoxelHit = false;
            voxelCoord = PendingToolVoxelHitCoord;
            impactPower = PendingToolImpactPower;
            return true;
        }

        public float ConsumePendingSelfRecoilDamage()
        {
            float d = PendingSelfRecoilDamage;
            PendingSelfRecoilDamage = 0f;
            return d;
        }

        public float ConsumePendingStaminaDrain()
        {
            float ep = PendingStaminaCost;
            PendingStaminaCost = 0f;
            return ep;
        }

        public bool ConsumePendingSwingWhoosh(out float weaponMassKg, out float speedMult, out bool isPreChambered)
        {
            if (!_hasPendingSwingWhoosh) { weaponMassKg = DefaultBladeMassKg; speedMult = 1f; isPreChambered = false; return false; }
            _hasPendingSwingWhoosh = false;
            weaponMassKg = _pendingWhooshMassKg;
            speedMult = _pendingWhooshSpeedMult;
            isPreChambered = _lastSlashWasPreChambered || _lastSlashWasIaidoCharged || _lastSlashWasRiposte;
            return true;
        }

        public bool ConsumePendingWallRicochet(out Vector3 hitWorldPos, out byte materialId, out float impactSpeedMps)
        {
            if (!_hasPendingWallRicochet) { hitWorldPos = default; materialId = 0; impactSpeedMps = 0f; return false; }
            _hasPendingWallRicochet = false;
            hitWorldPos = _pendingWallHitWorldPos;
            materialId = _pendingWallHitMaterialId;
            impactSpeedMps = _pendingWallImpactSpeedMps;
            return true;
        }

        /// <summary>Faz K.3: En yakin dusmana yatay mesafe (Anti-Overshoot &lt; 1.15m korumasi icin).</summary>
        public float NearestEnemyHorizontalDistanceMeters { get; set; } = 999.0f;

        private Vector3 _pendingImmediateFootworkLocalVel;
        private float _pendingImmediateFootworkDecay = 12.0f;
        private bool _pendingImmediateFootworkIsKnockback;
        private float _pendingImmediateVerticalDipMeters;

        private void QueueImmediateFootworkImpulse(Vector3 localVel, float decayRate, bool isKnockback, float verticalDipMeters = 0f)
        {
            if (isKnockback)
            {
                _pendingImmediateFootworkLocalVel = localVel;
                _pendingImmediateFootworkDecay = decayRate;
                _pendingImmediateFootworkIsKnockback = true;
            }
            else
            {
                _pendingImmediateFootworkLocalVel += localVel;
                _pendingImmediateFootworkDecay = decayRate;
            }
            if (verticalDipMeters < _pendingImmediateVerticalDipMeters)
            {
                _pendingImmediateVerticalDipMeters = verticalDipMeters;
            }
        }

        /// <summary>Faz K.3: Ayni karede (0-kare gecikme) uygulanacak ayak isi / blok geri savrulma itkisini tuketir.</summary>
        public bool TryConsumeImmediateFootworkImpulse(
            Transform? playerTransform,
            out Vector3 worldVel,
            out float decayRate,
            out bool isKnockback,
            out float verticalDipMeters)
        {
            if (playerTransform == null ||
                (_pendingImmediateFootworkLocalVel.sqrMagnitude < 0.0001f && _pendingImmediateVerticalDipMeters >= -0.0001f))
            {
                worldVel = Vector3.zero;
                decayRate = 12.0f;
                isKnockback = false;
                verticalDipMeters = 0f;
                return false;
            }

            worldVel = playerTransform.TransformDirection(_pendingImmediateFootworkLocalVel);
            worldVel.y = 0f;
            decayRate = _pendingImmediateFootworkDecay;
            isKnockback = _pendingImmediateFootworkIsKnockback;
            verticalDipMeters = _pendingImmediateVerticalDipMeters;

            _pendingImmediateFootworkLocalVel = Vector3.zero;
            _pendingImmediateFootworkIsKnockback = false;
            _pendingImmediateVerticalDipMeters = 0f;
            return true;
        }

        public Vector3 ConsumePendingBodyMomentumWorldDelta(Transform? playerTransform, float dt)
        {
            if (playerTransform == null || _bodyMomentumLocalVel.sqrMagnitude < 0.0001f) return Vector3.zero;
            Vector3 worldVel = playerTransform.TransformDirection(_bodyMomentumLocalVel);
            worldVel.y = 0f;
            return worldVel * Mathf.Clamp(dt, 0.0005f, 0.05f);
        }

        public void TriggerHitStop(float durationSeconds = 0.042f)
        {
            _hitStopTimer = Mathf.Max(_hitStopTimer, Mathf.Clamp(durationSeconds, 0.01f, 0.09f));
        }

        public bool TryTriggerFeint()
        {
            if (_slashPhase != BallisticSlashPhase.ReChamberingToStart &&
                !(_slashPhase == BallisticSlashPhase.ActiveFullArcSwing && _slashProgress01 < 0.35f))
            {
                return false;
            }
            _slashPhase = BallisticSlashPhase.IdleInGuard;
            IsActiveAttackSwing = false;
            _slashProgress01 = 0f;
            _rechamberTimer = 0f;
            _postSwingRecoveryTimer = 0f;
            _preChamberWindowTimer = 1.6f;
            _angularVelocityRadPerSec *= 0.2f;
            PendingStaminaCost += 14.0f;
            IsFeintTriggeredLastFrame = true;
            StatusBannerHighlightTimer = 2.2f;
            LastCombatActionText = "🎭 ALDATMA İPTALİ (FEINT [Q] -14 EP)! Savurma ilk %35'te iptal edildi -> Yeni yönden kesik hazır!";
            return true;
        }

        public bool TryTriggerThrustMorph()
        {
            if (_slashPhase != BallisticSlashPhase.ReChamberingToStart &&
                !(_slashPhase == BallisticSlashPhase.ActiveFullArcSwing && _slashProgress01 < 0.35f))
            {
                return false;
            }
            _slashPhase = BallisticSlashPhase.IdleInGuard;
            _thrustPhase = DiscreteThrustPhase.Extending;
            _thrustPhaseTimerSec = 0f;
            _isThrustMode = true;
            _thrustExtensionMeters = 0.06f;
            CurrentSwingId++;
            PendingStaminaCost += 10.0f;
            IsMorphTriggeredLastFrame = true;
            StatusBannerHighlightTimer = 2.2f;
            LastCombatActionText = "🗡️ SAPLAMA MORPH ([ScrollUp] -10 EP)! Savurma başlangıcı doğrusal Zırh Delici Saplamaya dönüştü!";
            return true;
        }

        public bool TryTriggerKickOrPommelBash(bool holdingRmb)
        {
            if (_kickCooldownTimer > 0f || IsPlayerExhaustedLock) return false;
            _isPommelBashActive = holdingRmb;
            _kickActiveTimer = holdingRmb ? 0.28f : 0.30f;
            _kickCooldownTimer = holdingRmb ? 0.70f : 0.65f;
            CurrentKickOrBashId++;
            PendingStaminaCost += holdingRmb ? 18.0f : 15.0f;
            _wristRecoilVelocity += new Vector3(0f, 0.45f, holdingRmb ? 2.65f : 1.35f);
            _cameraImpactKickDeg += new Vector2(0f, holdingRmb ? 2.2f : 1.8f);
            _bodyMomentumLocalVel = new Vector3(0f, 0f, holdingRmb ? 1.85f : 1.45f);
            StatusBannerHighlightTimer = 2.2f;
            LastCombatActionText = holdingRmb
                ? "🔨 KABZA DARBESİ (POMMEL BASH [RMB+F] -18 EP)! Rakibin gardını kırar ve 0.8sn sersemletir!"
                : "🦵 FİZİKSEL TEKME (KICK [F] -15 EP | 1.85m Menzil)! Rakibin bloğunu yarar ve geriye iter!";
            return true;
        }

        /// <summary>
        /// Faz 2.1 (Asama 1.5): Ciplak el (Slot 0) ile sag direkt / sol kroşe donusumlu yumruk baslatir.
        /// Bosa veya araziye/agaca/kayaya savruldugunda 0 enerji ve 0 oz-hasar harcar; yalnizca canliya isabet edince tuketilir!
        /// </summary>
        public bool TryTriggerBareFistPunch(bool leftArmSevered = false)
        {
            if (_fistPunchCooldown > 0f || IsPlayerExhaustedLock) return false;

            bool useRight = leftArmSevered || _nextPunchRightHand;
            IsCurrentPunchRightHand = useRight;
            if (!leftArmSevered) _nextPunchRightHand = !_nextPunchRightHand;

            _fistPunchTimer = BareFistPunchDuration;
            _fistPunchCooldown = 0.24f;
            CurrentFistPunchId++;
            _cameraImpactKickDeg += new Vector2(useRight ? -0.95f : 0.95f, -0.65f);
            _hasPendingSwingWhoosh = true;
            _pendingWhooshMassKg = 0.85f;
            _pendingWhooshSpeedMult = 1.30f;
            return true;
        }

        /// <summary>
        /// FPS modunda ciplak el yumruk savrulurken ekranda prosedurel sag/sol yumruk hamlesini cizer (0 doku VRAM!).
        /// </summary>
        public void StepFirstPersonBareFistVisuals(
            UnityEngine.Camera? playerCamera,
            Material? sharedMat,
            bool isFirstPersonMode,
            int activeHolsterSlot,
            bool isCrystalActive)
        {
            bool showFist = isFirstPersonMode && activeHolsterSlot == 0 && !isCrystalActive && _fistPunchTimer > 0f && playerCamera != null;
            if (!showFist)
            {
                if (_fpsRightFistGo != null && _fpsRightFistGo.activeSelf) _fpsRightFistGo.SetActive(false);
                if (_fpsLeftFistGo != null && _fpsLeftFistGo.activeSelf) _fpsLeftFistGo.SetActive(false);
                return;
            }

            EnsureFirstPersonBareFistObjects(playerCamera!.transform, sharedMat);
            float p = CurrentFistProgress01;
            // Hizli ileri firlama (0..0.38) ve yumusak geri cekilme (0.38..1.0) egrisi
            float thrust01 = p < 0.38f
                ? Mathf.Sin((p / 0.38f) * (Mathf.PI * 0.5f))
                : Mathf.Cos(((p - 0.38f) / 0.62f) * (Mathf.PI * 0.5f));

            if (IsCurrentPunchRightHand)
            {
                if (_fpsLeftFistGo != null && _fpsLeftFistGo.activeSelf) _fpsLeftFistGo.SetActive(false);
                if (_fpsRightFistGo != null)
                {
                    if (!_fpsRightFistGo.activeSelf) _fpsRightFistGo.SetActive(true);
                    _fpsRightFistGo.transform.localPosition = Vector3.Lerp(
                        new Vector3(0.26f, -0.27f, 0.32f),
                        new Vector3(0.05f, -0.09f, 0.78f),
                        thrust01);
                    _fpsRightFistGo.transform.localRotation = Quaternion.Euler(
                        Mathf.Lerp(58f, 84f, thrust01),
                        Mathf.Lerp(-10f, -22f, thrust01),
                        Mathf.Lerp(-12f, -38f, thrust01));
                }
            }
            else
            {
                if (_fpsRightFistGo != null && _fpsRightFistGo.activeSelf) _fpsRightFistGo.SetActive(false);
                if (_fpsLeftFistGo != null)
                {
                    if (!_fpsLeftFistGo.activeSelf) _fpsLeftFistGo.SetActive(true);
                    _fpsLeftFistGo.transform.localPosition = Vector3.Lerp(
                        new Vector3(-0.26f, -0.27f, 0.32f),
                        new Vector3(-0.05f, -0.09f, 0.78f),
                        thrust01);
                    _fpsLeftFistGo.transform.localRotation = Quaternion.Euler(
                        Mathf.Lerp(58f, 84f, thrust01),
                        Mathf.Lerp(10f, 22f, thrust01),
                        Mathf.Lerp(12f, 38f, thrust01));
                }
            }
        }

        private void EnsureFirstPersonBareFistObjects(Transform camTr, Material? sharedMat)
        {
            if (_cachedBareFistMesh == null)
            {
                var verts = new List<Vector3>(32);
                var colors = new List<Color32>(32);
                var tris = new List<int>(72);
                static void AddPart(List<Vector3> v, List<Color32> c, List<int> t, Vector3 center, Vector3 he, Color32 bCol, Color32 tCol)
                {
                    int b = v.Count;
                    v.Add(center + new Vector3(-he.x, -he.y, -he.z));
                    v.Add(center + new Vector3(he.x, -he.y, -he.z));
                    v.Add(center + new Vector3(he.x, -he.y, he.z));
                    v.Add(center + new Vector3(-he.x, -he.y, he.z));
                    v.Add(center + new Vector3(-he.x, he.y, -he.z));
                    v.Add(center + new Vector3(he.x, he.y, -he.z));
                    v.Add(center + new Vector3(he.x, he.y, he.z));
                    v.Add(center + new Vector3(-he.x, he.y, he.z));
                    for (int i = 0; i < 4; i++) c.Add(bCol);
                    for (int i = 0; i < 4; i++) c.Add(tCol);
                    ReadOnlySpan<int> idx = stackalloc int[36]
                    {
                        0,4,5, 0,5,1, 1,5,6, 1,6,2, 2,6,7, 2,7,3,
                        3,7,4, 3,4,0, 4,7,6, 4,6,5, 3,0,1, 3,1,2
                    };
                    for (int i = 0; i < idx.Length; i++) t.Add(b + idx[i]);
                }

                Color32 forearmWrap = new(96, 68, 44, 255);
                Color32 skinShadow = new(184, 136, 102, 255);
                Color32 skinKnuckle = new(224, 174, 136, 255);
                // On kol sargisi + Siki yumruk + Bogum cikintilari
                AddPart(verts, colors, tris, new(0f, -0.14f, 0f), new(0.042f, 0.12f, 0.042f), forearmWrap, forearmWrap);
                AddPart(verts, colors, tris, new(0f, 0.02f, 0.005f), new(0.052f, 0.055f, 0.048f), skinShadow, skinKnuckle);
                AddPart(verts, colors, tris, new(0f, 0.075f, 0.014f), new(0.048f, 0.018f, 0.032f), skinKnuckle, skinKnuckle);

                _cachedBareFistMesh = new Mesh { name = "ProceduralBareFistMesh" };
                _cachedBareFistMesh.SetVertices(verts);
                _cachedBareFistMesh.SetColors(colors);
                _cachedBareFistMesh.SetTriangles(tris, 0);
                _cachedBareFistMesh.RecalculateNormals();
                _cachedBareFistMesh.RecalculateBounds();
            }

            if (_fpsRightFistGo == null)
            {
                _fpsRightFistGo = new GameObject("FPS_BareFist_Right");
                _fpsRightFistGo.transform.SetParent(camTr, false);
                _fpsRightFistGo.AddComponent<MeshFilter>().sharedMesh = _cachedBareFistMesh;
                var mr = _fpsRightFistGo.AddComponent<MeshRenderer>();
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                if (sharedMat != null) mr.sharedMaterial = sharedMat;
                _fpsRightFistGo.SetActive(false);
            }
            else if (_fpsRightFistGo.transform.parent != camTr)
            {
                _fpsRightFistGo.transform.SetParent(camTr, false);
            }

            if (_fpsLeftFistGo == null)
            {
                _fpsLeftFistGo = new GameObject("FPS_BareFist_Left");
                _fpsLeftFistGo.transform.SetParent(camTr, false);
                _fpsLeftFistGo.AddComponent<MeshFilter>().sharedMesh = _cachedBareFistMesh;
                var mr = _fpsLeftFistGo.AddComponent<MeshRenderer>();
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                if (sharedMat != null) mr.sharedMaterial = sharedMat;
                _fpsLeftFistGo.SetActive(false);
            }
            else if (_fpsLeftFistGo.transform.parent != camTr)
            {
                _fpsLeftFistGo.transform.SetParent(camTr, false);
            }
        }

        public float ComputeCurrentAttackImpulseNs(bool playerMissingArm = false)
        {
            GetWeaponStats(ActiveWeaponArchetype, out _, out float wMass, out float wLen, out _);
            EvaluateWeaponStanceCompatibility(playerMissingArm, out _, out float stanceDmgMult, out _, out bool mismatch);

            float power01 = Mathf.Clamp01(_activeSwingPower01);
            // FAZ B5: Mikro kesikte (power01 < 0.35) 4.2 m/s taban hız kaldırılır ve hasar <= %22 ile sınırlandırılır!
            float minActiveSpeedFloor = _slashPhase == BallisticSlashPhase.ActiveFullArcSwing
                ? Mathf.Lerp(1.1f, 4.2f, power01)
                : 1.2f;
            float measuredSpeed = Mathf.Max(
                BladeLocalSwingSpeedMetersPerSec,
                _angularVelocityRadPerSec.magnitude * wLen * 0.78f,
                minActiveSpeedFloor);
            float effectiveSpeedMps = IsMicroCut
                ? Mathf.Min(measuredSpeed, 2.2f)
                : measuredSpeed;

            float powerDamageScale = IsMicroCut
                ? Mathf.Lerp(SwingGestureTuning.MicroCutMinDamageMult, 0.23f, power01 / Mathf.Max(0.05f, SwingGestureTuning.MicroCutPowerThreshold01))
                : Mathf.Lerp(0.45f, 1.0f, (power01 - SwingGestureTuning.MicroCutPowerThreshold01) / (1.0f - SwingGestureTuning.MicroCutPowerThreshold01));

            float flickAccelFactor = IsMicroCut
                ? 0.85f
                : Mathf.Clamp(0.85f + _peakSlashMouseFlickMag * 0.48f, 0.85f, 1.85f);

            float bonusMult = 1.0f;
            if (!IsMicroCut)
            {
                if (_lastSlashWasPreChambered) bonusMult *= 1.28f;
                if (_lastSlashWasRiposte) bonusMult *= 1.42f;
                if (_lastSlashWasIaidoCharged) bonusMult *= 1.32f;
                if (IsAerialJumpStrike) bonusMult *= 1.35f;
                if (ActiveMartialStance == CombatMartialStance.TwoHand_Juggernaut) bonusMult *= 1.30f + 0.18f * _momentumChainCount;
            }
            if (mismatch) bonusMult *= 0.65f;

            return wMass * effectiveSpeedMps * flickAccelFactor * powerDamageScale * Mathf.Max(0.55f, stanceDmgMult) * bonusMult * 0.68f;
        }

        public ParryResolutionOutcome EvaluateIncomingStrikeAgainstPlayerGuard(
            float attackerWeaponMassKg,
            float attackerSwingSpeedMps,
            Vector2 incomingAttackDirUnit,
            bool playerMissingArm,
            out float bleedThroughDamage,
            out string resolutionSummary,
            float defenderContactU = 0.42f,
            float attackerContactU = 0.72f)
        {
            EvaluateWeaponStanceCompatibility(playerMissingArm, out _, out _, out _, out bool mismatch);
            GetWeaponStats(ActiveWeaponArchetype, out string playerWeaponName, out float playerWMass, out _, out _);

            float incomingImpulseNs = Mathf.Max(0.8f, attackerWeaponMassKg) * Mathf.Max(3.2f, attackerSwingSpeedMps) * 0.78f;
            bool isForteOnFoible = defenderContactU <= 0.38f && attackerContactU >= 0.65f;

            if (mismatch)
            {
                MeleeBiomechanicsSolver.StepPosture(ref _playerPosture01, incomingImpulseNs * 1.35f, isMasterDeflect: false, isForteOnFoible: false, _lastStepDt, out bool mismatchPostureBroken);
                _postureRegenDelayTimer = 1.0f;
                _wasPostureBrokenLastBreak = mismatchPostureBroken;
                _guardBreakTimer = mismatchPostureBroken ? 1.20f : 0.85f;
                _isParryStance = false;
                _angularVelocityRadPerSec = new Vector2(-11.5f, -9.5f);
                bleedThroughDamage = Mathf.Max(9.0f, attackerWeaponMassKg * 3.2f);
                PendingSelfRecoilDamage += bleedThroughDamage;
                PendingStaminaCost += 18.0f;
                _wristRecoilVelocity += new Vector3(0.9f, -1.6f, -2.8f);
                _cameraImpactKickDeg += new Vector2(4.2f, -3.8f);
                resolutionSummary =
                    $"GUARD BREAK & KENDİNE ÇARPMA! {playerWeaponName} bu tek-el stilde taşınamadığı için darbe kılıcı suratına savurdu (-{bleedThroughDamage:0} HP)!";
                LastCombatActionText = resolutionSummary;
                StatusBannerHighlightTimer = 2.6f;
                return ParryResolutionOutcome.MismatchedSelfRecoil;
            }

            if (_deflectFlickTimer > 0f)
            {
                MeleeBiomechanicsSolver.StepPosture(ref _playerPosture01, incomingImpulseNs, isMasterDeflect: true, isForteOnFoible: isForteOnFoible, _lastStepDt, out _);
                _postureRegenDelayTimer = 0.35f;
                GainStanceMastery(0.045f);
                bleedThroughDamage = 0f;
                _deflectFlickTimer = 0f;
                _parrySpamCount = 0;
                _parrySpamDecayTimer = 0f;
                _slashPhase = BallisticSlashPhase.IdleInGuard;
                IsActiveAttackSwing = false;
                _postSwingRecoveryTimer = 0f;
                PendingStaminaCost += 6.0f;

                Vector2 deflectSlideDir = _deflectFlickDirUnit.sqrMagnitude > 0.01f
                    ? _deflectFlickDirUnit.normalized
                    : new Vector2(-incomingAttackDirUnit.y, incomingAttackDirUnit.x).normalized;
                _angularVelocityRadPerSec = deflectSlideDir * 7.8f;
                _currentBladeAnglesRad = Vector2.ClampMagnitude(_currentBladeAnglesRad + deflectSlideDir * 0.34f, 1.22f);
                _guardAnglesRad = _currentBladeAnglesRad;
                _preChamberWindowTimer = 2.4f;
                _riposteWindowTimer = 2.15f;
                _lastSlashWasPreChambered = true;
                TriggerHitStop(0.055f);

                _wristRecoilVelocity += new Vector3(deflectSlideDir.x * 1.35f, deflectSlideDir.y * 1.15f, -0.95f);
                _cameraImpactKickDeg += new Vector2(deflectSlideDir.x * 2.1f, -deflectSlideDir.y * 1.6f);
                System.Numerics.Vector3 deflectSlip = MeleeBiomechanicsSolver.ComputeMasterDeflectSidestepLocalVel(
                    new System.Numerics.Vector2(incomingAttackDirUnit.x, incomingAttackDirUnit.y));
                QueueImmediateFootworkImpulse(new Vector3(deflectSlip.X, 0f, deflectSlip.Z), decayRate: 10.5f, isKnockback: false);
                resolutionSummary =
                    $"⚡ KUSURSUZ YÖNLÜ SAPTIRMA (MASTER DEFLECT)! [{playerWeaponName}] ile {attackerWeaponMassKg:F1}kg darbeyi yan-çapraz kaydırıp boşa çıkardın -> ŞİMDİ LMB İLE 2.1x KONTRA KESİK AT!";
                LastCombatActionText = resolutionSummary;
                StatusBannerHighlightTimer = 2.6f;
                return ParryResolutionOutcome.MasterDeflect;
            }

            float stanceBraceMult = ActiveMartialStance == CombatMartialStance.HighGuard_VomTag
                ? 1.28f
                : (ActiveMartialStance == CombatMartialStance.TwoHand_Juggernaut ? 1.22f : 0.90f);
            float masteryBraceBonus = 1.0f + Mathf.Clamp01(StanceMastery01) * 0.12f;
            float staticBlockCapacityNs = Mathf.Pow(Mathf.Max(0.75f, playerWMass), 1.35f) * 5.8f * stanceBraceMult * masteryBraceBonus;

            MeleeBiomechanicsSolver.StepPosture(ref _playerPosture01, incomingImpulseNs, isMasterDeflect: false, isForteOnFoible: isForteOnFoible, _lastStepDt, out bool postureBroken);
            _postureRegenDelayTimer = postureBroken ? 1.20f : 0.70f;

            if (postureBroken || incomingImpulseNs > staticBlockCapacityNs)
            {
                float excessImpulse = Mathf.Max(0f, incomingImpulseNs - staticBlockCapacityNs);
                bleedThroughDamage = postureBroken
                    ? Mathf.Clamp(7.5f + excessImpulse * 0.55f, 7.5f, 28.0f)
                    : Mathf.Clamp(4.5f + excessImpulse * 0.62f, 5.0f, 26.0f);
                PendingStaminaCost += 16.0f;
                _wasPostureBrokenLastBreak = postureBroken;
                _guardBreakTimer = postureBroken ? 1.20f : 0.58f;
                _postSwingRecoveryTimer = postureBroken ? 1.20f : 0.42f;
                _isParryStance = false;
                _slashPhase = BallisticSlashPhase.IdleInGuard;
                IsActiveAttackSwing = false;

                Vector2 crushDir = incomingAttackDirUnit.sqrMagnitude > 0.01f ? incomingAttackDirUnit.normalized : new Vector2(0f, -1f);
                _reboundTimer = 0.32f;
                _reboundVelRad = crushDir * 11.5f;
                _angularVelocityRadPerSec = crushDir * 10.5f;
                _wristRecoilVelocity += new Vector3(crushDir.x * 2.2f, -2.0f, -3.2f);
                _cameraImpactKickDeg += new Vector2(crushDir.x * 4.8f, -4.2f);
                float crushPushMps = MeleeBiomechanicsSolver.ComputeBlockPushbackImpulse(
                    attackerWeaponMassKg, attackerSwingSpeedMps, playerWMass, isGuardCrushed: true, out float crushDipM);
                _bodyMomentumLocalVel = new Vector3(crushDir.x * 1.45f, 0f, -crushPushMps * 0.45f);
                QueueImmediateFootworkImpulse(new Vector3(crushDir.x * 1.25f, 0f, -crushPushMps), decayRate: 8.5f, isKnockback: true, verticalDipMeters: crushDipM);
                TriggerHitStop(0.068f);

                resolutionSummary = postureBroken
                    ? $"💥 DENGE KIRILDI (POSTURE BREAK 1.2sn)! Gardın boşaldı (-{bleedThroughDamage:0} HP) -> Ağır darbelerde RMB+Fare ile SAPTIR!"
                    : $"💥 BLOK YARILDI (GUARD CRUSH)! {attackerWeaponMassKg:F1}kg ağır/hızlı darbe ({incomingImpulseNs:F1} N·s), [{playerWeaponName}] sabit blok direncini ({staticBlockCapacityNs:F1} N·s) ezdi (-{bleedThroughDamage:0} HP)!";
                LastCombatActionText = resolutionSummary;
                StatusBannerHighlightTimer = 3.0f;
                return ParryResolutionOutcome.GuardCrushedByMass;
            }

            GainStanceMastery(0.025f);
            bleedThroughDamage = 0f;
            PendingStaminaCost += 10.0f;
            Vector2 bounceDir = new Vector2(-_currentBladeAnglesRad.x * 0.55f, 0.38f);
            NotifySuccessfulParryOrClash(bounceDir, openRiposteWindow: true);
            float impactRatio01 = Mathf.Clamp01(incomingImpulseNs / Mathf.Max(1f, staticBlockCapacityNs));
            _wristRecoilVelocity += new Vector3(bounceDir.x * 1.25f, -0.85f * impactRatio01, -1.65f * impactRatio01);
            _cameraImpactKickDeg += new Vector2(bounceDir.x * 1.8f, -1.5f * impactRatio01);
            float blockPushMps = MeleeBiomechanicsSolver.ComputeBlockPushbackImpulse(
                attackerWeaponMassKg, attackerSwingSpeedMps, playerWMass, isGuardCrushed: false, out float blockDipM);
            _bodyMomentumLocalVel = new Vector3(0f, 0f, -blockPushMps * 0.35f);
            QueueImmediateFootworkImpulse(new Vector3(0f, 0f, -blockPushMps), decayRate: 9.5f, isKnockback: true, verticalDipMeters: blockDipM);

            string forteTag = isForteOnFoible ? " [FORTE KALDIRAÇ %50]" : string.Empty;
            resolutionSummary =
                $"🛡️ SAĞLAM YAN-SİPER BLOK! [{playerWeaponName}] (Denge: %{(_playerPosture01 * 100f):F0}{forteTag}) -> ŞİMDİ 1.85x RIPOSTE VUR!";
            LastCombatActionText = resolutionSummary;
            StatusBannerHighlightTimer = 2.2f;
            return ParryResolutionOutcome.SolidParry;
        }

        public PlayerBlockedReactionType ResolvePlayerAttackAgainstEnemyBlock(
            float defenderWeaponMassKg,
            Vector2 defenderGuardDirUnit,
            bool defenderDidActiveDeflect,
            bool playerMissingArm,
            out string reactionSummary)
        {
            GetWeaponStats(ActiveWeaponArchetype, out string wName, out float wMass, out _, out _);
            float playerImpulseNs = ComputeCurrentAttackImpulseNs(playerMissingArm);
            float defenderCapacityNs = Mathf.Pow(Mathf.Max(0.8f, defenderWeaponMassKg), 1.32f) * 6.0f;

            if (!defenderDidActiveDeflect && (IsGuardCrushActive || playerImpulseNs > defenderCapacityNs * 1.12f))
            {
                _cleaveDragTimer = 0.085f;
                TriggerHitStop(0.064f);
                _wristRecoilVelocity += new Vector3(_slashDirUnit.x * 1.1f, -1.35f, 1.45f);
                _cameraImpactKickDeg += new Vector2(_slashDirUnit.x * 2.4f, -2.1f);
                reactionSummary =
                    $"🔥 DÜŞMAN BLOĞU YARILDI! [{wName}] ({playerImpulseNs:F1} N·s darbe gücü) rakibin {defenderWeaponMassKg:F1}kg bloğunu ({defenderCapacityNs:F1} N·s) ezip geçti!";
                LastCombatActionText = reactionSummary;
                StatusBannerHighlightTimer = 2.5f;
                return PlayerBlockedReactionType.CrushedEnemyBlock;
            }

            float alignmentAbs = Mathf.Abs(Vector2.Dot(_slashDirUnit.normalized, defenderGuardDirUnit.normalized));
            if (defenderDidActiveDeflect || alignmentAbs < 0.72f)
            {
                _slashPhase = BallisticSlashPhase.IdleInGuard;
                IsActiveAttackSwing = false;

                Vector2 deflectedDir = new Vector2(_slashDirUnit.y, -_slashDirUnit.x).normalized;
                if (deflectedDir.y > 0.25f) deflectedDir = -deflectedDir;

                float deflectSpeed = Mathf.Lerp(11.8f, 6.8f, Mathf.Clamp01((wMass - 0.95f) / 4.65f));
                _reboundTimer = 0.25f;
                _reboundVelRad = deflectedDir * deflectSpeed;
                _angularVelocityRadPerSec = deflectedDir * (deflectSpeed * 0.85f);
                _currentBladeAnglesRad = Vector2.ClampMagnitude(_currentBladeAnglesRad + deflectedDir * 0.32f, 1.25f);
                _guardAnglesRad = Vector2.ClampMagnitude(_currentBladeAnglesRad + deflectedDir * 0.22f, 1.18f);
                _targetWristAnglesRad = _guardAnglesRad;
                _postSwingRecoveryTimer = Mathf.Clamp(0.14f * (wMass / 1.5f), 0.10f, 0.30f);
                _preChamberWindowTimer = 1.65f;
                TriggerHitStop(0.048f);

                _wristRecoilVelocity += new Vector3(deflectedDir.x * 2.15f, deflectedDir.y * 1.85f, -1.25f);
                _cameraImpactKickDeg += new Vector2(deflectedDir.x * 3.1f, -deflectedDir.y * 2.4f);
                _bodyMomentumLocalVel = new Vector3(deflectedDir.x * 1.15f, 0f, -0.35f);

                reactionSummary =
                    $"↩️ YÖN SAPMASI (GLANCING DEFLECT)! [{wName}] rakibin çapraz siperinden ({deflectedDir.x:+0.0;-0.0}, {deflectedDir.y:+0.0;-0.0}) yönüne kayarak saptı!";
                LastCombatActionText = reactionSummary;
                StatusBannerHighlightTimer = 2.3f;
                return PlayerBlockedReactionType.GlancingDeflection;
            }

            _slashPhase = BallisticSlashPhase.IdleInGuard;
            IsActiveAttackSwing = false;

            Vector2 reboundDir = -_slashDirUnit.normalized;
            float reboundSpeed = Mathf.Lerp(14.5f, 7.6f, Mathf.Clamp01((wMass - 0.95f) / 4.65f));
            _reboundTimer = 0.30f;
            _reboundVelRad = reboundDir * reboundSpeed;
            _angularVelocityRadPerSec = reboundDir * reboundSpeed;
            _currentBladeAnglesRad = Vector2.ClampMagnitude(_currentBladeAnglesRad + reboundDir * 0.36f, 1.25f);
            _guardAnglesRad = Vector2.ClampMagnitude(_currentBladeAnglesRad + reboundDir * 0.24f, 1.18f);
            _targetWristAnglesRad = _guardAnglesRad;
            _smoothedArmReachZ = Mathf.Min(_smoothedArmReachZ, -0.08f);
            _postSwingRecoveryTimer = Mathf.Clamp(0.18f * (wMass / 1.45f), 0.12f, 0.38f);
            _preChamberWindowTimer = 1.8f;
            _momentumChainCount = 0;
            TriggerHitStop(0.055f);

            _wristRecoilVelocity += new Vector3(reboundDir.x * 2.45f, reboundDir.y * 1.95f, -2.75f);
            _cameraImpactKickDeg += new Vector2(reboundDir.x * 3.6f, -reboundDir.y * 2.8f);
            _bodyMomentumLocalVel = new Vector3(reboundDir.x * 0.85f, 0f, -0.95f);

            reactionSummary =
                $"🛡️ SERT GERİ SEKME (REBOUND)! [{wName}] rakibin sağlam bloğuna çarpıp geriye sekti ({reboundSpeed:F1} rad/s geri tepme)!";
            LastCombatActionText = reactionSummary;
            StatusBannerHighlightTimer = 2.3f;
            return PlayerBlockedReactionType.HardReboundBounce;
        }

        public void NotifySuccessfulParryOrClash(Vector2 bounceDirRad, bool openRiposteWindow = true)
        {
            _slashPhase = BallisticSlashPhase.IdleInGuard;
            IsActiveAttackSwing = false;
            _postSwingRecoveryTimer = 0f;
            _parrySpamCount = 0;
            _parrySpamDecayTimer = 0f;
            Vector2 safeBounce = bounceDirRad.sqrMagnitude > 0.01f ? bounceDirRad.normalized : new Vector2(0.35f, 0.45f);
            _angularVelocityRadPerSec = safeBounce * 5.2f;
            _currentBladeAnglesRad = Vector2.ClampMagnitude(_currentBladeAnglesRad + safeBounce * 0.22f, 1.18f);
            _guardAnglesRad = _currentBladeAnglesRad;
            _preChamberWindowTimer = 2.0f;
            TriggerHitStop(0.048f);

            if (openRiposteWindow)
            {
                _riposteWindowTimer = ActiveMartialStance == CombatMartialStance.HighGuard_VomTag ? 1.85f : 1.35f;
            }
        }

        public bool NotifyParryImpactAndCheckGuardBreak(bool playerMissingArm)
            => NotifyParryImpactAndCheckGuardBreak(12f, out _, playerMissingArm);

        public bool NotifyParryImpactAndCheckGuardBreak(
            float incomingRawDamage, out float selfHitRecoilDamage, bool playerMissingArm = false)
        {
            EvaluateWeaponStanceCompatibility(playerMissingArm, out _, out _, out _, out bool mismatch);
            if (!mismatch)
            {
                selfHitRecoilDamage = 0f;
                NotifySuccessfulParryOrClash(new Vector2(-_currentBladeAnglesRad.x * 0.5f, 0.35f), openRiposteWindow: true);
                return false;
            }

            _guardBreakTimer = 0.85f;
            _isParryStance = false;
            _angularVelocityRadPerSec = new Vector2(-11.5f, -9.5f);
            selfHitRecoilDamage = Mathf.Max(8.0f, incomingRawDamage * 0.55f);
            PendingSelfRecoilDamage += selfHitRecoilDamage;
            LastCombatActionText =
                $"GUARD BREAK & KENDİNE ÇARPMA! Ağır kılıcı tek el stilde tutamadığın için darbe kılıcı suratına savurdu (-{selfHitRecoilDamage:0} HP)!";
            return true;
        }

        public void NotifyBladeCleaveThroughFlesh()
        {
            _cleaveDragTimer = 0.115f;
            TriggerHitStop(0.052f);
            _wristRecoilVelocity += new Vector3(_slashDirUnit.x * 1.15f, _slashDirUnit.y * 0.85f - 0.65f, 1.85f);
            _cameraImpactKickDeg += new Vector2(_slashDirUnit.x * 1.65f, -_slashDirUnit.y * 1.35f);
        }

        public void AbortSwingOnObstacle(float bounceRestitution = 0.35f)
        {
            _slashPhase = BallisticSlashPhase.IdleInGuard;
            _slashProgress01 = 0f;
            IsActiveAttackSwing = false;
            Vector2 reboundDir = -_slashDirUnit.normalized;
            _reboundTimer = 0.24f;
            _reboundVelRad = reboundDir * 9.5f;
            _angularVelocityRadPerSec = -_angularVelocityRadPerSec * bounceRestitution + reboundDir * 4.5f;
            _currentBladeAnglesRad = Vector2.Lerp(_currentBladeAnglesRad, _slashStartAnglesRad, 0.45f);
            _guardAnglesRad = Vector2.ClampMagnitude(_currentBladeAnglesRad, 1.12f);
            _targetWristAnglesRad = _guardAnglesRad;
            _smoothedArmReachZ = Mathf.Min(_smoothedArmReachZ, -0.12f);
            _wristRecoilVelocity += new Vector3(reboundDir.x * 2.1f, reboundDir.y * 1.6f, -2.6f);
            _cameraImpactKickDeg += new Vector2(reboundDir.x * 2.8f, -reboundDir.y * 2.2f);
            _wallRecoilCooldown = 0.22f;
            _postSwingRecoveryTimer = 0.18f;
            _momentumChainCount = 0;
            TriggerHitStop(0.048f);
        }

        public void TriggerWallRicochetAndAbort(Vector3 hitWorldPos, byte materialId, float bounceRestitution = 0.52f)
        {
            _hasPendingWallRicochet = true;
            _pendingWallHitWorldPos = hitWorldPos;
            _pendingWallHitMaterialId = materialId;
            _pendingWallImpactSpeedMps = Mathf.Max(2.8f, BladeLocalSwingSpeedMetersPerSec);
            AbortSwingOnObstacle(bounceRestitution);
        }

        /// <summary>
        /// FAZ L2 &amp; L3: Silah veya aletin hedef bloğa/kütüğe fiziksel olarak saplanması (LodgedInTarget).
        /// Dünya uzayındaki kabza pozisyonu ve yönelimi kilitlenir; oyuncu kamerayı çevirse bile silah hedefte saplı kalır!
        /// </summary>
        public void EnterLodgedState(
            Vector3 hitWorldPoint,
            Vector3Int voxelCoord,
            byte materialId,
            float penetrationDepth,
            float pullResistanceWork,
            Transform? weaponPivot = null,
            bool deferBlockBreakUntilPullOut = false)
        {
            _slashPhase = BallisticSlashPhase.LodgedInTarget;
            _slashProgress01 = 0f;
            IsActiveAttackSwing = false;
            _angularVelocityRadPerSec = Vector2.zero;
            _bodyMomentumLocalVel = Vector3.zero;
            _lodgedWorldAnchorPoint = hitWorldPoint;
            _lodgedVoxelCoord = voxelCoord;
            _lodgedMaterialId = materialId;
            _lodgePenetrationDepth = Mathf.Clamp(penetrationDepth, 0.04f, 0.35f);
            _lodgeRequiredPullWork = Mathf.Max(0.20f, pullResistanceWork);
            _lodgePullProgress01 = 0f;
            _lodgeStrainPhase = 0f;
            _lodgeGraceTimer = 0.25f;
            _lodgedVoxelBreaksOnPullOut = deferBlockBreakUntilPullOut;
            _lodgedSlashDirUnit = _slashDirUnit.sqrMagnitude > 0.01f ? _slashDirUnit.normalized : new Vector2(0f, -1f);
            _lodgedBladeAnglesRad = _currentBladeAnglesRad;

            if (weaponPivot != null)
            {
                _lodgedWorldTipDir = weaponPivot.up.sqrMagnitude > 0.01f ? weaponPivot.up.normalized : Vector3.up;
                float headOffsetMeters = ResolveWeaponOrToolHeadOffsetMeters(_lastActiveHolsterSlot > 0 ? _lastActiveHolsterSlot : 1);
                _lodgedWorldHiltPos = hitWorldPoint - _lodgedWorldTipDir * Mathf.Max(0.15f, headOffsetMeters - _lodgePenetrationDepth * 0.55f);
                _lodgedWorldRot = weaponPivot.rotation;
                _needsLodgedTransformCapture = false;
            }
            else
            {
                _lodgedWorldTipDir = Vector3.up;
                float headOffsetMeters = ResolveWeaponOrToolHeadOffsetMeters(_lastActiveHolsterSlot > 0 ? _lastActiveHolsterSlot : 1);
                _lodgedWorldHiltPos = hitWorldPoint - _lodgedWorldTipDir * Mathf.Max(0.15f, headOffsetMeters - _lodgePenetrationDepth * 0.55f);
                _lodgedWorldRot = Quaternion.identity;
                _needsLodgedTransformCapture = true;
            }

            _wristRecoilVelocity += new Vector3(_lodgedSlashDirUnit.x * 0.85f, _lodgedSlashDirUnit.y * 0.65f, 1.35f);
            _cameraImpactKickDeg += new Vector2(_lodgedSlashDirUnit.x * 1.45f, -_lodgedSlashDirUnit.y * 1.25f);
            _wallRecoilCooldown = 0.18f;
            TriggerHitStop(0.058f);

            string matName = Stage1MatterCrystalAndMiningController.GetMaterialDisplayName(materialId);
            StatusBannerHighlightTimer = 2.8f;
            LastCombatActionText =
                $"🪓 HEDEFTE SAPLANDI ({matName} | Derinlik: {_lodgePenetrationDepth * 100f:F0}cm)! Çekip çıkarmak için fareyi ters yöne çekin veya [Sağ Tık / F] asılın!";
        }

        private float ResolveWeaponOrToolHeadOffsetMeters(int slot)
        {
            if (slot == 2 || slot == 3)
            {
                ToolAxisCalibration cal = ToolChopArcProfile.GetCalibration(slot);
                return cal.LengthMeters * cal.HeadNormalizedU;
            }
            GetWeaponStats(ActiveWeaponArchetype, out _, out _, out float wLen, out _);
            return wLen * 1.28f * 0.78f;
        }

        /// <summary>
        /// Saplanmış silahı hedef kırıldığında, oyuncu çok uzaklaştığında veya çekip çıkarma (%100) tamamlandığında serbest bırakır.
        /// Çekip çıkarma tamamlandığında doğrudan ReChamberingToStart fazına geçerek "Sapla -> Çek -> Tekrar Savur" döngüsü kurar.
        /// </summary>
        public void ForceReleaseLodgedWeapon(bool transitionToRechamber = false)
        {
            if (!IsWeaponLodged) return;

            if (transitionToRechamber && _lodgedVoxelBreaksOnPullOut && _lodgedVoxelCoord.x != int.MinValue)
            {
                HasPendingBreakOnPullOut = true;
                PendingBreakOnPullOutCoord = _lodgedVoxelCoord;
                PendingBreakOnPullOutSlot = _lastActiveHolsterSlot > 0 ? _lastActiveHolsterSlot : 3;
            }
            _lodgedVoxelBreaksOnPullOut = false;

            Vector2 pullBackDir = -_lodgedSlashDirUnit;
            _wristRecoilVelocity += new Vector3(pullBackDir.x * 1.85f, pullBackDir.y * 1.45f + 0.35f, -2.15f);
            _cameraImpactKickDeg += new Vector2(pullBackDir.x * 2.1f, -pullBackDir.y * 1.75f);
            _lodgePullProgress01 = 0f;
            _lodgePenetrationDepth = 0f;
            _lodgeGraceTimer = 0f;

            if (transitionToRechamber)
            {
                bool isToolSlot = _lastActiveHolsterSlot == 2 || _lastActiveHolsterSlot == 3;
                if (isToolSlot)
                {
                    float pitchDownDeg = Mathf.Max(0f, _lastCameraPitchDeg);
                    _toolChamberTracker.EnterCockedFromPullOut(
                        _lastActiveHolsterSlot,
                        pitchDownDeg,
                        pullBackDir.x,
                        pullBackDir.y,
                        currentlyHoldingLmb: _wasHoldingLmbForToolPullOut);
                    ToolChopArcKind kind = ToolChopArcProfile.SelectArcKindPure(_lastActiveHolsterSlot, pitchDownDeg);
                    ToolChopArcProfile.GetArcEndpointsAndDirection(
                        kind,
                        Vector2.zero,
                        out Vector2 cockStartAngles,
                        out _,
                        out _,
                        _toolChamberTracker.CockSide);
                    _slashStartAnglesRad = cockStartAngles;
                    _guardAnglesRad = cockStartAngles;
                    _targetWristAnglesRad = cockStartAngles;
                }
                else
                {
                    _slashStartAnglesRad = Vector2.ClampMagnitude(_lodgedBladeAnglesRad + pullBackDir * 0.85f, 1.18f);
                    _guardAnglesRad = _slashStartAnglesRad;
                    _targetWristAnglesRad = _slashStartAnglesRad;
                }

                _rechamberDuration = 0.14f;
                _rechamberTimer = 0.14f;
                _preChamberWindowTimer = 1.8f;
                _slashPhase = BallisticSlashPhase.IdleInGuard;
                _postSwingRecoveryTimer = 0f;
                TriggerHitStop(0.032f);
                StatusBannerHighlightTimer = 2.0f;
                if (isToolSlot)
                {
                    string sideLabel = _toolChamberTracker.CockSide == ToolCockSide.Left
                        ? "SOL OMUZA"
                        : (_toolChamberTracker.CockSide == ToolCockSide.Overhead ? "BAŞ ÜSTÜNE" : "SAĞ OMUZA");
                    string strikeHint = _toolChamberTracker.CockSide == ToolCockSide.Left
                        ? "sağa savurun"
                        : (_toolChamberTracker.CockSide == ToolCockSide.Overhead ? "aşağı savurun" : "sola savurun");
                    LastCombatActionText =
                        $"🪓 ALET SÖKÜLDÜ VE {sideLabel} KURULDU! (Vurmak için {strikeHint} veya yeniden tıklayın)";
                }
                else
                {
                    LastCombatActionText =
                        "⚡ SİLAH SÖKÜLDÜ VE OMUZA KURULDU! (Ön-Kurulum Hazır -> Hemen tekrar savurabilirsiniz!)";
                }
            }
            else
            {
                _slashPhase = BallisticSlashPhase.IdleInGuard;
                _slashProgress01 = 0f;
                _postSwingRecoveryTimer = 0.10f;
            }
        }

        /// <summary>
        /// Alet (Balta/Kazma) bir voksele veya devrilmiş kütüğe vurduğunda ImpactResponseResolver ile
        /// Saplanma (Lodge), Sekme (Ricochet) veya Yarıp Geçme (CleaveThrough) kararını uygular.
        /// </summary>
        public ImpactResolutionResult ResolveAndApplyToolStrikeImpact(
            int activeHolsterSlot,
            byte materialId,
            bool targetBrokeOnHit,
            bool hasRequiredToolTier,
            Vector3 hitWorldPoint,
            Vector3Int targetVoxelCoord,
            Transform? activeToolTransform = null,
            bool deferBlockBreakUntilPullOut = false,
            byte damageBefore = 0,
            byte damageAfter = 0,
            byte contactFlag = 1)
        {
            _lastActiveHolsterSlot = activeHolsterSlot;
            WeaponImpactCategory weaponCat = ImpactResponseResolver.ClassifyWeaponOrTool(activeHolsterSlot, (int)ActiveWeaponArchetype);
            MaterialImpactClass matClass = ImpactResponseResolver.ClassifyVoxelMaterial(materialId);
            float uHit = Mathf.Clamp(PendingToolHitNormalizedU, 0.50f, 1.0f);
            float impactEnergy = Mathf.Clamp(BladeLocalSwingSpeedMetersPerSec / 6.5f, 0.85f, 2.25f);

            ImpactResolutionResult res = ImpactResponseResolver.Resolve(
                weaponCat,
                matClass,
                uHit,
                edgeAlignment01: 1.0f,
                impactEnergy: impactEnergy,
                hasRequiredToolTier: hasRequiredToolTier,
                targetBrokeOnHit: targetBrokeOnHit && !deferBlockBreakUntilPullOut);

            TraceRecorder.NotifyStrikeOutcome(
                contactFlag,
                targetVoxelCoord,
                hitWorldPoint,
                materialId,
                (byte)res.Outcome,
                damageBefore,
                damageAfter);

            if (res.Outcome == ImpactResponseOutcome.Ricochet)
            {
                TriggerWallRicochetAndAbort(hitWorldPoint, materialId, res.BounceRestitution);
            }
            else if (res.Outcome == ImpactResponseOutcome.Lodge)
            {
                EnterLodgedState(
                    hitWorldPoint,
                    targetVoxelCoord,
                    materialId,
                    res.PenetrationDepthMeters,
                    res.PullResistanceWork,
                    activeToolTransform,
                    deferBlockBreakUntilPullOut);
            }
            else
            {
                if (IsWeaponLodged) ForceReleaseLodgedWeapon(transitionToRechamber: false);
                NotifyBladeCleaveThroughFlesh();
            }

            return res;
        }

        private void StepLodgedWeaponPullOut(
            float dt,
            Vector2 mouseFlickVec,
            bool holdingLmb,
            bool holdingRmb,
            bool wantPullBoostKey)
        {
            // FAZ D2: Saplanma anından itibaren en az 0.25 sn boyunca alet hedefte saplı kalır (anında sökülmez!)
            if (_lodgeGraceTimer > 0f)
            {
                _lodgeGraceTimer = Mathf.Max(0f, _lodgeGraceTimer - dt);
                _slashPhase = BallisticSlashPhase.LodgedInTarget;
                return;
            }

            Vector2 pullAxis = -_lodgedSlashDirUnit;
            if (pullAxis.sqrMagnitude < 0.01f) pullAxis = new Vector2(0f, 1f);
            else pullAxis.Normalize();

            Vector2 perpAxis = new Vector2(-pullAxis.y, pullAxis.x);
            // Yalnızca TERS yöne fare çekişi (reverseMousePull > 0), RMB basılı tutma veya [F/Q] tuşu aleti söker!
            // İleri yöne fare hareketi ve LMB basılı tutmak ASLA aleti sökmez!
            float reverseMousePull = Mathf.Max(0f, Vector2.Dot(mouseFlickVec, pullAxis)) * 0.48f;
            float wiggleBonus = 1.0f + Mathf.Clamp(Mathf.Abs(Vector2.Dot(mouseFlickVec, perpAxis)) * 0.25f, 0f, 0.45f);
            float holdTugWork = (holdingRmb ? 1.85f : 0f) * dt;
            float keyTugImpulse = wantPullBoostKey ? 0.55f : 0f;

            float rawPullWork = (reverseMousePull + holdTugWork + keyTugImpulse) * wiggleBonus;
            if (rawPullWork > 0.001f)
            {
                _slashPhase = BallisticSlashPhase.PullingOut;
                _lodgeStrainPhase += dt * 28.0f;
                float prevProgress = _lodgePullProgress01;
                float effectiveReqWork = _lodgedVoxelBreaksOnPullOut
                    ? Mathf.Max(0.20f, _lodgeRequiredPullWork * 0.65f)
                    : Mathf.Max(0.20f, _lodgeRequiredPullWork);
                _lodgePullProgress01 = Mathf.Clamp01(_lodgePullProgress01 + rawPullWork / effectiveReqWork);
                PendingStaminaCost += (rawPullWork * 2.5f);

                string matName = Stage1MatterCrystalAndMiningController.GetMaterialDisplayName(_lodgedMaterialId);
                if (_lodgePullProgress01 >= 1.0f)
                {
                    ForceReleaseLodgedWeapon(transitionToRechamber: true);
                    return;
                }
                if (Mathf.Abs(_lodgePullProgress01 - prevProgress) > 0.01f)
                {
                    LastCombatActionText =
                        $"🪓 SİLAH ÇEKİLİYOR ({matName}): %{(_lodgePullProgress01 * 100f):F0} — Fareyi geri çekmeye veya [Sağ Tık / F] asılmaya devam edin!";
                }
            }
            else
            {
                _slashPhase = BallisticSlashPhase.LodgedInTarget;
            }
        }

        public void ApplyBackstepPullAssist(float dt)
        {
            if (!IsWeaponLodged) return;
            _slashPhase = BallisticSlashPhase.PullingOut;
            _lodgeStrainPhase += dt * 24.0f;
            _lodgePullProgress01 = Mathf.Clamp01(_lodgePullProgress01 + (dt * 1.45f) / Mathf.Max(0.20f, _lodgeRequiredPullWork));
            if (_lodgePullProgress01 >= 1.0f)
            {
                ForceReleaseLodgedWeapon(transitionToRechamber: true);
            }
        }

        public void NotifyBladeHitRegistered() => NotifyBladeCleaveThroughFlesh();

        // Faz A.2: Sabit 240 Hz PD, sert acili kamera cekmesi ve ayrik tek-vurus saplama (Thrust) durumu
        private DiscreteThrustPhase _thrustPhase;
        private float _thrustPhaseTimerSec;
        private bool _wasHoldingThrustCombo;
        private float _pdSubstepAccumulator;
        private float _cumulativeSwingPullDeg;

        // Dalga A Derin Teshis Gecici Degiskenleri (0-GC, yalnizca WaveADeepDiagnosticProbe.Enabled iken doldurulur)
        public int ProbePlayerStance;
        public float ProbePlayerSpeedMps;
        public bool LastFrameGroundSkimTriggered { get; private set; }
        public bool LastFrameWallPushTriggered { get; private set; }
        private float _probePiecewiseDriftDeg;
        private float _probeSwingPullYawDeg;
        private float _probeSwingPullPitchDeg;
        private float _probeLiveRetargetDeg;
        private Vector2 _probeBladeAfterPd;
        private float _probePdOverwriteDeltaRad;
        private float _probeEdgeRollDelta;
        private int _probeSubstepCount;
        private float _probeSubstepDt;

        public void StepCombatAndCameraInput(
            float rawMouseX,
            float rawMouseY,
            bool holdingLmb,
            bool holdingRmb,
            bool releasedLmb,
            bool canEngageCombat,
            float weaponMassScale,
            float deltaTime,
            ref float cameraYawDeg,
            ref float cameraPitchDeg,
            out bool isBladeSwingingFast,
            out float swingDirectionAngleRad,
            out float normalizedKineticPower01,
            bool playerMissingArm = false,
            bool isPlayerAirborne = false,
            float playerVerticalVelocity = 0f,
            bool feintPressed = false,
            bool morphScrollUp = false,
            bool kickPressed = false,
            int activeHolsterSlot = 1,
            float unscaledGestureMouseX = float.NaN,
            float unscaledGestureMouseY = float.NaN)
        {
            float dt = Mathf.Clamp(deltaTime, 0.0005f, 0.05f);
            float probeCamYawBefore = cameraYawDeg;
            float probeCamPitchBefore = cameraPitchDeg;
            if (WaveADeepDiagnosticProbe.Enabled)
            {
                _probePiecewiseDriftDeg = 0f;
                _probeSwingPullYawDeg = 0f;
                _probeSwingPullPitchDeg = 0f;
                _probeLiveRetargetDeg = 0f;
                _probeBladeAfterPd = _currentBladeAnglesRad;
                _probePdOverwriteDeltaRad = 0f;
                _probeEdgeRollDelta = 0f;
                _probeSubstepCount = 0;
                _probeSubstepDt = 0f;
            }
            _lastStepDt = dt;
            _timeSinceLastSwingEnd += dt;
            _lastRawMouseX = rawMouseX;
            _lastRawMouseY = rawMouseY;
            if (activeHolsterSlot >= 1 && activeHolsterSlot <= 3 && _lastActiveHolsterSlot < 0)
            {
                _lastActiveHolsterSlot = activeHolsterSlot;
            }
            else if (activeHolsterSlot != _lastActiveHolsterSlot)
            {
                _toolChamberTracker.Reset();
            }
            bool isToolEquipped = activeHolsterSlot == 2 || activeHolsterSlot == 3;
            _wasHoldingLmbForToolPullOut = holdingLmb;
            float effGestureX = float.IsNaN(unscaledGestureMouseX) ? rawMouseX : unscaledGestureMouseX;
            float effGestureY = float.IsNaN(unscaledGestureMouseY) ? rawMouseY : unscaledGestureMouseY;

            _isPlayerAirborne = isPlayerAirborne;
            _playerVerticalVelocity = playerVerticalVelocity;
            IsFeintTriggeredLastFrame = false;
            IsMorphTriggeredLastFrame = false;

            if (_wallRecoilCooldown > 0f) _wallRecoilCooldown = Mathf.Max(0f, _wallRecoilCooldown - dt);
            if (_cleaveDragTimer > 0f) _cleaveDragTimer = Mathf.Max(0f, _cleaveDragTimer - dt);
            if (_overswingStaggerTimer > 0f) _overswingStaggerTimer = Mathf.Max(0f, _overswingStaggerTimer - dt);
            if (_guardBreakTimer > 0f)
            {
                _guardBreakTimer = Mathf.Max(0f, _guardBreakTimer - dt);
                if (_guardBreakTimer <= 0f && _wasPostureBrokenLastBreak)
                {
                    _playerPosture01 = Mathf.Max(_playerPosture01, 0.45f);
                    _wasPostureBrokenLastBreak = false;
                }
            }
            if (_postureRegenDelayTimer > 0f) _postureRegenDelayTimer = Mathf.Max(0f, _postureRegenDelayTimer - dt);
            else if (_guardBreakTimer <= 0f)
            {
                MeleeBiomechanicsSolver.StepPosture(ref _playerPosture01, incomingImpulse: 0f, isMasterDeflect: false, isForteOnFoible: false, dt, out _);
            }
            if (_preChamberWindowTimer > 0f) _preChamberWindowTimer = Mathf.Max(0f, _preChamberWindowTimer - dt);
            if (_postSwingRecoveryTimer > 0f) _postSwingRecoveryTimer = Mathf.Max(0f, _postSwingRecoveryTimer - dt);
            if (_postSlashHoldBeforeVerticalTimer > 0f) _postSlashHoldBeforeVerticalTimer = Mathf.Max(0f, _postSlashHoldBeforeVerticalTimer - dt);
            if (_hitStopTimer > 0f) _hitStopTimer = Mathf.Max(0f, _hitStopTimer - dt);
            if (_riposteWindowTimer > 0f) _riposteWindowTimer = Mathf.Max(0f, _riposteWindowTimer - dt);
            if (_deflectFlickTimer > 0f) _deflectFlickTimer = Mathf.Max(0f, _deflectFlickTimer - dt);
            if (_reboundTimer > 0f) _reboundTimer = Mathf.Max(0f, _reboundTimer - dt);
            if (_kickActiveTimer > 0f) _kickActiveTimer = Mathf.Max(0f, _kickActiveTimer - dt);
            if (_kickCooldownTimer > 0f) _kickCooldownTimer = Mathf.Max(0f, _kickCooldownTimer - dt);
            if (_fistPunchTimer > 0f) _fistPunchTimer = Mathf.Max(0f, _fistPunchTimer - dt);
            if (_fistPunchCooldown > 0f) _fistPunchCooldown = Mathf.Max(0f, _fistPunchCooldown - dt);
            if (_parrySpamDecayTimer > 0f)
            {
                _parrySpamDecayTimer = Mathf.Max(0f, _parrySpamDecayTimer - dt);
                if (_parrySpamDecayTimer <= 0f) _parrySpamCount = 0;
            }
            if (_momentumChainWindowTimer > 0f)
            {
                _momentumChainWindowTimer = Mathf.Max(0f, _momentumChainWindowTimer - dt);
                if (_momentumChainWindowTimer <= 0f) _momentumChainCount = 0;
            }
            if (StatusBannerHighlightTimer > 0f) StatusBannerHighlightTimer = Mathf.Max(0f, StatusBannerHighlightTimer - dt);

            // Parry Spam Sönümü: 0.8s içinde arka arkaya sağ tık (RMB) bas-çek yapılırsa saptırma penceresi 0.30s * 0.5^N_spam daralır!
            if (holdingRmb && !_wasHoldingRmbLastStep)
            {
                if (_parrySpamDecayTimer > 0f) _parrySpamCount = Mathf.Min(4, _parrySpamCount + 1);
                _parrySpamDecayTimer = 0.80f;
            }
            _wasHoldingRmbLastStep = holdingRmb;

            // Canlı oyun modunda Feint [Q], Morph [ScrollUp] ve Tekme/Kabza [F / RMB+F] tuşlarını işle
            bool wantPullBoostKey = false;
            if (canEngageCombat)
            {
                bool wantFeint = feintPressed || (Application.isPlaying && (Input.GetKeyDown(Stage1GameSettings.KeyFeintOrSheathe) || Input.GetKeyDown(KeyCode.Q)));
                bool wantMorph = morphScrollUp || (Application.isPlaying && Input.GetAxis("Mouse ScrollWheel") > 0.005f);
                bool wantKick = !ExternalSuppressKeyFKick && (kickPressed || (Application.isPlaying && (Input.GetKeyDown(Stage1GameSettings.KeyKickOrBash) || Input.GetKeyDown(KeyCode.F))));

                if (IsWeaponLodged)
                {
                    wantPullBoostKey = wantFeint || wantKick;
                }
                else
                {
                    if (wantFeint && TryTriggerFeint())
                    {
                        holdingLmb = false;
                    }
                    else if (wantMorph && TryTriggerThrustMorph())
                    {
                        holdingLmb = false;
                    }
                    if (wantKick)
                    {
                        TryTriggerKickOrPommelBash(holdingRmb);
                    }
                }
            }

            if (ActiveMartialStance == CombatMartialStance.Iaido_QuickDraw &&
                _slashPhase == BallisticSlashPhase.IdleInGuard && !holdingLmb)
            {
                _iaidoSheatheCharge01 = Mathf.Clamp01(_iaidoSheatheCharge01 + dt * 1.65f);
            }

            EvaluateWeaponStanceCompatibility(
                playerMissingArm, out float stanceSpeedMult, out _, out float tipDroopRad, out bool isMismatched);
            _lastStepIsMismatched = isMismatched;

            bool activeSwingOrChamber = _slashPhase == BallisticSlashPhase.ReChamberingToStart ||
                                        _slashPhase == BallisticSlashPhase.ActiveFullArcSwing ||
                                        _slashPhase == BallisticSlashPhase.BoundInClash;
            if (!IsWeaponLodged && canEngageCombat && (holdingLmb || holdingRmb || activeSwingOrChamber) && _guardBreakTimer <= 0f)
            {
                _postSwingClutchGraceTimer = 0.11f;
            }
            else if (_postSwingClutchGraceTimer > 0f)
            {
                _postSwingClutchGraceTimer = Mathf.Max(0f, _postSwingClutchGraceTimer - dt);
            }

            // Silah saplıyken (IsWeaponLodged) veya Balta/Kazma (isToolEquipped) kullanırken kamera debriyajdan serbesttir!
            IsClutchEngaged = !IsWeaponLodged &&
                              !isToolEquipped &&
                              canEngageCombat &&
                              (holdingLmb || holdingRmb || activeSwingOrChamber || _postSwingClutchGraceTimer > 0f) &&
                              _guardBreakTimer <= 0f;
            if (IsWeaponLodged || isToolEquipped)
            {
                _thrustPhase = DiscreteThrustPhase.Inactive;
                _thrustPhaseTimerSec = 0f;
                _isThrustMode = false;
                _isParryStance = false;
                _wasHoldingThrustCombo = false;
            }
            else
            {
                bool thrustComboHeld = canEngageCombat && holdingLmb && holdingRmb && _guardBreakTimer <= 0f;
                if (thrustComboHeld && !_wasHoldingThrustCombo && _thrustPhase == DiscreteThrustPhase.Inactive && _overswingStaggerTimer <= 0f)
                {
                    _slashPhase = BallisticSlashPhase.IdleInGuard;
                    _slashProgress01 = 0f;
                    HasPendingToolVoxelHit = false;
                    _thrustPhase = DiscreteThrustPhase.Extending;
                    _thrustPhaseTimerSec = 0f;
                    _isThrustMode = true;
                    CurrentSwingId++;
                    PendingStaminaCost += 9.0f;
                    float lungeSpeed = MeleeBiomechanicsSolver.ComputeThrustLungeSpeedMps(
                        (int)ActiveWeaponArchetype, (int)ActiveMartialStance, NearestEnemyHorizontalDistanceMeters);
                    if (lungeSpeed > 0.05f)
                    {
                        QueueImmediateFootworkImpulse(new Vector3(0f, 0f, lungeSpeed), decayRate: 7.5f, isKnockback: false);
                    }
                }
                _wasHoldingThrustCombo = thrustComboHeld;
                _isThrustMode = _thrustPhase != DiscreteThrustPhase.Inactive;
                _isParryStance = canEngageCombat && holdingRmb && !holdingLmb && !_isThrustMode && _guardBreakTimer <= 0f;
            }

            // CameraClutchController (0.35 rad ölü bölge, 0.85 rad yumuşak takip, 1-Euro Filter 3B titreşim süzgeci)
            float rawYawRad = rawMouseX * 2.4f * Mathf.Deg2Rad;
            float rawPitchRad = -rawMouseY * 2.1f * Mathf.Deg2Rad;
            _clutch.StepAimInput(rawYawRad, rawPitchRad, IsClutchEngaged, dt);
            float clutchCamDeltaYawRad = _clutch.CameraYawRadians - _prevClutchCamYawRad;
            float clutchCamDeltaPitchRad = _clutch.CameraPitchRadians - _prevClutchCamPitchRad;
            _prevClutchCamYawRad = _clutch.CameraYawRadians;
            _prevClutchCamPitchRad = _clutch.CameraPitchRadians;

            if (!IsClutchEngaged)
            {
                float toolChamberCamScale = (isToolEquipped && !IsWeaponLodged &&
                                             (holdingLmb || holdingRmb) &&
                                             _slashPhase == BallisticSlashPhase.IdleInGuard)
                    ? 0.38f
                    : 1.0f;
                cameraYawDeg += rawMouseX * 2.35f * toolChamberCamScale;
                cameraPitchDeg = Mathf.Clamp(cameraPitchDeg - rawMouseY * 2.05f * toolChamberCamScale, -84f, 84f);
                _thrustExtensionMeters = Mathf.MoveTowards(_thrustExtensionMeters, 0f, dt * 2.4f);

                if (ActiveMartialStance == CombatMartialStance.Iaido_QuickDraw &&
                    !isToolEquipped &&
                    _slashPhase == BallisticSlashPhase.IdleInGuard &&
                    _preChamberWindowTimer <= 0f)
                {
                    _guardAnglesRad = Vector2.Lerp(_guardAnglesRad, GetDefaultStanceGuardAngles(CombatMartialStance.Iaido_QuickDraw), dt * 6.5f);
                }
                else if (_slashPhase == BallisticSlashPhase.IdleInGuard &&
                         (!isToolEquipped || (_toolChamberTracker.CockCharge01 <= 0.05f && !holdingLmb && !holdingRmb)) &&
                         _postSlashHoldBeforeVerticalTimer <= 0f &&
                         _preChamberWindowTimer <= 0f)
                {
                    // Kesik bittikten ~1 saniye sonra yeni saldırı gelmezse yumuşakça varsayılan guard duruşuna döndür
                    _guardAnglesRad = Vector2.Lerp(_guardAnglesRad, GetDefaultStanceGuardAngles(ActiveMartialStance), dt * 4.5f);
                }
            }
            else
            {
                // Faz A.2: Hayalet yaw kaymasi (piecewiseBonusYaw) kaldirildi — fare=0 iken kamera 0.000 deg/f sabit kalir!
                if (WaveADeepDiagnosticProbe.Enabled) _probePiecewiseDriftDeg = 0f;
                cameraYawDeg += clutchCamDeltaYawRad * Mathf.Rad2Deg;
                cameraPitchDeg = Mathf.Clamp(cameraPitchDeg + clutchCamDeltaPitchRad * Mathf.Rad2Deg, -84f, 84f);
            }

            Vector2 mouseFlickVec = new Vector2(rawMouseX, rawMouseY);
            float mouseFlickMag = mouseFlickVec.magnitude;

            if (IsWeaponLodged)
            {
                if (isToolEquipped)
                {
                    _toolChamberTracker.SyncMouseHoldDuringLodge(holdingLmb);
                }
                StepLodgedWeaponPullOut(dt, mouseFlickVec, holdingLmb, holdingRmb, wantPullBoostKey);
            }
            else if (_slashPhase == BallisticSlashPhase.BoundInClash)
            {
                _bindTimerSec -= dt;
                Vector2 windenFlick = new Vector2(effGestureX, effGestureY);
                float windenMag = windenFlick.magnitude;
                if (windenMag < mouseFlickMag)
                {
                    windenFlick = mouseFlickVec;
                    windenMag = mouseFlickMag;
                }

                if (windenMag >= 0.20f &&
                    MeleeBiomechanicsSolver.EvaluateWindenFlickSuccess(
                        new System.Numerics.Vector2(windenFlick.x, windenFlick.y),
                        new System.Numerics.Vector2(_bindOpponentWeakDirUnit.x, _bindOpponentWeakDirUnit.y),
                        _bindLeverageAdvantage,
                        windenMag))
                {
                    // Faz K.5: WINDEN BASARILI! Rakibin gardi kirilir, surtunme sesi + kivilcim + aninda Riposte acilir!
                    _slashPhase = BallisticSlashPhase.IdleInGuard;
                    _bindTimerSec = 0f;
                    _riposteWindowTimer = Mathf.Max(_riposteWindowTimer, 2.20f);
                    _preChamberWindowTimer = Mathf.Max(_preChamberWindowTimer, 2.0f);
                    _postSwingRecoveryTimer = 0f;
                    _playerPosture01 = Mathf.Clamp01(_playerPosture01 + 0.14f);
                    GainStanceMastery(0.040f);
                    _guardAnglesRad = Vector2.ClampMagnitude(_currentBladeAnglesRad + _bindOpponentWeakDirUnit * 0.36f, 1.18f);
                    _targetWristAnglesRad = _guardAnglesRad;
                    _angularVelocityRadPerSec = _bindOpponentWeakDirUnit * 8.5f;
                    _wristRecoilVelocity += new Vector3(_bindOpponentWeakDirUnit.x * 1.45f, _bindOpponentWeakDirUnit.y * 1.10f, 1.25f);
                    _cameraImpactKickDeg += new Vector2(_bindOpponentWeakDirUnit.x * 2.2f, -_bindOpponentWeakDirUnit.y * 1.4f);
                    _hasPendingWindenBreak = true;
                    _pendingWindenWorldPos = _bindContactWorldPos;
                    _pendingWindenLeverage = _bindLeverageAdvantage;
                    TriggerHitStop(0.045f);
                    StatusBannerHighlightTimer = 2.8f;
                    LastCombatActionText =
                        "⚡ WINDEN (KILIÇ SARMA)! Rakibin gardı yana kırıldı -> ŞİMDİ LMB İLE ANINDA 1.85x RIPOSTE VUR!";
                }
                else if (_bindTimerSec <= 0f)
                {
                    _slashPhase = BallisticSlashPhase.IdleInGuard;
                    _bindTimerSec = 0f;
                    _postSwingRecoveryTimer = 0.08f;
                    if (_bindLeverageAdvantage > 0.15f)
                    {
                        _riposteWindowTimer = Mathf.Max(_riposteWindowTimer, 1.0f);
                    }
                    LastCombatActionText = "⚔️ KILIÇ KİLİDİ ÇÖZÜLDÜ — Gard pozisyonuna dönüldü.";
                }
            }
            else if (isToolEquipped && canEngageCombat)
            {
                _gestureAccumulator.Reset();
                if (_slashPhase == BallisticSlashPhase.IdleInGuard && _overswingStaggerTimer <= 0f)
                {
                    bool canStartToolSwing = _postSwingRecoveryTimer <= 0f;
                    ToolChamberStepResult toolStep = _toolChamberTracker.Step(
                        activeHolsterSlot,
                        Mathf.Max(0f, cameraPitchDeg),
                        effGestureX,
                        effGestureY,
                        dt,
                        holdingLmb,
                        holdingRmb,
                        canStartToolSwing);

                    if (toolStep.ShouldTriggerStrike)
                    {
                        TriggerToolFixedPlaneChop(
                            activeHolsterSlot,
                            cameraPitchDeg,
                            mouseFlickVec,
                            weaponMassScale,
                            toolStep.ActiveCockSide);
                    }
                    else if (toolStep.CockCharge01 > 0.02f)
                    {
                        Vector2 desiredCockAngles = new Vector2(toolStep.TargetGuardX, toolStep.TargetGuardY);
                        _guardAnglesRad = Vector2.Lerp(_guardAnglesRad, desiredCockAngles, Mathf.Clamp01(dt * 14.0f));
                        _targetWristAnglesRad = _guardAnglesRad;
                        if (toolStep.IsActivelyChambering)
                        {
                            _preChamberWindowTimer = Mathf.Max(_preChamberWindowTimer, 1.25f);
                        }
                    }
                }
                else
                {
                    _toolChamberTracker.SyncMouseHoldDuringLodge(holdingLmb);
                }
            }
            else if (_isParryStance)
            {
                _slashPhase = BallisticSlashPhase.IdleInGuard;
                _slashProgress01 = 0f;
                HasPendingToolVoxelHit = false;
                GetWeaponStats(ActiveWeaponArchetype, out _, out float parryWMass, out _, out _);
                float effectiveParryMass = Mathf.Max(0.75f, parryWMass * Mathf.Clamp(weaponMassScale, 0.75f, 1.65f));
                float massHandlingFactor = Mathf.Pow(1.85f / effectiveParryMass, 1.15f);
                float stanceGuardFactor = isMismatched ? 0.38f : Mathf.Clamp(stanceSpeedMult, 0.75f, 1.25f);
                float recoveryGuardPenalty = _postSwingRecoveryTimer > 0f ? 0.42f : 1.0f;
                float guardHandlingFactor = Mathf.Clamp(massHandlingFactor * stanceGuardFactor * recoveryGuardPenalty, 0.14f, 2.35f);

                if (mouseFlickMag > 0.012f)
                {
                    Vector2 rawGuardDelta = mouseFlickVec * (0.148f * guardHandlingFactor);
                    float maxGuardRadPerSec = Mathf.Clamp(8.2f * guardHandlingFactor, 1.55f, 16.5f);
                    Vector2 clampedGuardDelta = Vector2.ClampMagnitude(rawGuardDelta, maxGuardRadPerSec * Mathf.Max(0.014f, dt));
                    _guardAnglesRad += clampedGuardDelta;
                    _guardAnglesRad.x = Mathf.Clamp(_guardAnglesRad.x, -1.25f, 1.25f);
                    _guardAnglesRad.y = Mathf.Clamp(_guardAnglesRad.y, -1.18f, 1.18f);
                    _preChamberWindowTimer = 2.5f;

                    if (mouseFlickMag >= 0.24f && !isMismatched)
                    {
                        _deflectFlickTimer = CurrentDeflectWindowDuration;
                        _deflectFlickDirUnit = mouseFlickVec.normalized;
                        _deflectFlickSpeed = mouseFlickMag / Mathf.Max(0.008f, dt);
                    }
                }
                else
                {
                    _preChamberWindowTimer = Mathf.Max(_preChamberWindowTimer, 1.5f);
                }
                _thrustExtensionMeters = Mathf.MoveTowards(_thrustExtensionMeters, 0f, dt * 2.0f);
            }
            else if (_isThrustMode)
            {
                _slashPhase = BallisticSlashPhase.IdleInGuard;
                _slashProgress01 = 0f;
                HasPendingToolVoxelHit = false;
                float maxReach = ActiveMartialStance == CombatMartialStance.Fencing_Punta ? 0.82f : 0.52f;
                bool stillThrusting = MeleeBiomechanicsSolver.StepDiscreteThrust(
                    ref _thrustPhase,
                    ref _thrustPhaseTimerSec,
                    ref _thrustExtensionMeters,
                    maxReach,
                    dt,
                    out _);
                _isThrustMode = stillThrusting;
            }
            else if (canEngageCombat && (holdingLmb || releasedLmb) && _slashPhase == BallisticSlashPhase.IdleInGuard && _overswingStaggerTimer <= 0f)
            {
                if (holdingLmb &&
                    ActiveMartialStance == CombatMartialStance.Fencing_Punta &&
                    ActiveWeaponArchetype == CombatWeaponArchetype.Rapier &&
                    effGestureY > 0.45f && Mathf.Abs(effGestureX) < 0.22f && _preChamberWindowTimer <= 0f &&
                    _thrustPhase == DiscreteThrustPhase.Inactive)
                {
                    _thrustPhase = DiscreteThrustPhase.Extending;
                    _thrustPhaseTimerSec = 0f;
                    _isThrustMode = true;
                    _thrustExtensionMeters = 0.08f;
                    PendingStaminaCost += 8.0f;
                    CurrentSwingId++;
                    _gestureAccumulator.Reset();
                }
                else
                {
                    // FAZ B2-B6: Pencere içi jest birikimi + sürekli güç eğrisi + sağ-sol spam (Reversal Tax) kontrolü
                    SwingGestureEvaluation gestureEval = _gestureAccumulator.PushSampleAndEvaluate(
                        effGestureX,
                        effGestureY,
                        dt,
                        holdingLmb,
                        releasedLmb,
                        _lastCompletedSlashDirUnit.x,
                        _lastCompletedSlashDirUnit.y,
                        _timeSinceLastSwingEnd);

                    if (gestureEval.ShouldTriggerSwing)
                    {
                        Vector2 flickUnit = new Vector2(gestureEval.DirX, gestureEval.DirY);
                        bool isJuggernautChainReady =
                            ActiveMartialStance == CombatMartialStance.TwoHand_Juggernaut &&
                            _momentumChainWindowTimer > 0f &&
                            Vector2.Dot(flickUnit, _slashDirUnit) < -0.15f &&
                            !gestureEval.IsMicroCut;

                        if (activeHolsterSlot == 1 && IsCrampedCloseQuarters)
                        {
                            // Duvara/engele cok yakin (< 0.62m): genis balistik savurma fiziksel olarak kilitlenir!
                            _wristRecoilOffset = new Vector3(0f, -0.02f, -0.06f);
                            _gestureAccumulator.Reset();
                            LastCombatActionText = "🧱 DUVARA ÇOK YAKIN (< 0.6m) — Geniş savurma yapılamaz! Geri çekil veya [F] Kabza Darbesi yap.";
                        }
                        else if (_postSwingRecoveryTimer <= 0f || _riposteWindowTimer > 0f || _preChamberWindowTimer > 0f || isJuggernautChainReady)
                        {
                            TriggerBallisticSlashFromCurrentGuard(
                                flickUnit,
                                gestureEval.PathLength,
                                weaponMassScale,
                                stanceSpeedMult,
                                isMismatched,
                                isJuggernautChainReady,
                                gestureEval.Power01,
                                gestureEval.IsReversalTaxApplied);
                        }
                    }
                    else if (holdingLmb && mouseFlickMag > 0.015f && ActiveMartialStance != CombatMartialStance.Iaido_QuickDraw)
                    {
                        _guardAnglesRad.x = Mathf.Clamp(_guardAnglesRad.x + mouseFlickVec.x * 0.08f, -1.22f, 1.22f);
                        _guardAnglesRad.y = Mathf.Clamp(_guardAnglesRad.y + mouseFlickVec.y * 0.08f, -1.15f, 1.15f);
                    }
                }
            }
            else if (!holdingLmb)
            {
                _gestureAccumulator.Reset();
            }

            StepBallisticSlashStateMachine(
                dt, mouseFlickVec, weaponMassScale, stanceSpeedMult, tipDroopRad, isMismatched,
                ref cameraYawDeg, ref cameraPitchDeg, isToolEquipped);

            // Faz K.4: Silah arketipine gore sert Turn Cap (deg/s) — agir savurmada helikopter/spin-bot onleyici
            bool isHeavyAttack = ActiveWeaponArchetype == CombatWeaponArchetype.Greatsword ||
                                 _lastSlashWasPreChambered ||
                                 ActiveMartialStance == CombatMartialStance.TwoHand_Juggernaut;
            ActiveTurnCapDegPerSec = MeleeBiomechanicsSolver.GetWeaponMaxTurnCapDegPerSec((int)ActiveWeaponArchetype, isHeavyAttack);
            if (!isToolEquipped &&
                (_slashPhase == BallisticSlashPhase.ActiveFullArcSwing ||
                 _slashPhase == BallisticSlashPhase.ReChamberingToStart ||
                 _isThrustMode))
            {
                float maxYawStepDeg = ActiveTurnCapDegPerSec * dt;
                float yawDeltaDeg = cameraYawDeg - probeCamYawBefore;
                if (Mathf.Abs(yawDeltaDeg) > maxYawStepDeg)
                {
                    cameraYawDeg = probeCamYawBefore + Mathf.Sign(yawDeltaDeg) * maxYawStepDeg;
                }
            }
            _lastCameraPitchDeg = cameraPitchDeg;

            if (isToolEquipped)
            {
                _edgeRollRad = 0f;
                _edgeAlignment01 = 1.0f;
            }
            else
            {
                UpdateDynamicEdgeAlignment(dt, mouseFlickVec);
            }

            float omegaMag = _angularVelocityRadPerSec.magnitude;
            swingDirectionAngleRad = _slashPhase == BallisticSlashPhase.ActiveFullArcSwing
                ? Mathf.Atan2(_slashDirUnit.y, _slashDirUnit.x)
                : (omegaMag > 0.25f
                    ? Mathf.Atan2(_angularVelocityRadPerSec.y, _angularVelocityRadPerSec.x)
                    : Mathf.Atan2(_currentBladeAnglesRad.y, _currentBladeAnglesRad.x));

            GetWeaponStats(ActiveWeaponArchetype, out _, out float wMass, out float wLen, out _);
            float inertia = ComputeWeaponMomentOfInertia(wMass * Mathf.Max(0.6f, weaponMassScale), wLen);
            float rotationalEnergyJoules = 0.5f * inertia * omegaMag * omegaMag + (_isThrustMode ? _thrustExtensionMeters * 38f : 0f);
            if ((_lastSlashWasPreChambered || _lastSlashWasRiposte || _lastSlashWasIaidoCharged) &&
                _slashPhase == BallisticSlashPhase.ActiveFullArcSwing)
            {
                rotationalEnergyJoules *= 1.32f;
            }
            if (IsAerialJumpStrike) rotationalEnergyJoules *= 1.35f;
            normalizedKineticPower01 = Mathf.Clamp01(rotationalEnergyJoules / 15.0f);

            isBladeSwingingFast = canEngageCombat && _wallRecoilCooldown <= 0f && _guardBreakTimer <= 0f &&
                                  (_slashPhase == BallisticSlashPhase.ActiveFullArcSwing ||
                                   (_thrustPhase == DiscreteThrustPhase.Extending && _thrustExtensionMeters >= 0.12f));
            IsActiveAttackSwing = isBladeSwingingFast;
            IsAerialJumpStrike = isBladeSwingingFast && _isPlayerAirborne;

            if ((IsClutchEngaged || isBladeSwingingFast) && _wallRecoilCooldown <= 0f && _guardBreakTimer <= 0f &&
                !IsFeintTriggeredLastFrame && !IsMorphTriggeredLastFrame && !IsKickOrBashActive)
            {
                UpdateLiveStatusText(swingDirectionAngleRad * Mathf.Rad2Deg, omegaMag, isMismatched);
            }

            if (WaveADeepDiagnosticProbe.Enabled && canEngageCombat &&
                (holdingLmb || holdingRmb || releasedLmb || _slashPhase != BallisticSlashPhase.IdleInGuard ||
                 _isThrustMode || _isParryStance || _thrustExtensionMeters > 0.01f || _bodyMomentumLocalVel.sqrMagnitude > 0.001f))
            {
                WaveADeepDiagnosticProbe.RecordCombatFrame(new WaveACombatFrameRecord
                {
                    FrameIndex = Time.frameCount,
                    TimeSec = Time.time,
                    RawDt = deltaTime,
                    EffectiveDt = _hitStopTimer > 0f ? (dt * 0.14f) : dt,
                    SubstepCount = _probeSubstepCount,
                    SubstepDt = _probeSubstepDt,
                    UnscaledMouseX = effGestureX,
                    UnscaledMouseY = effGestureY,
                    ScaledMouseX = rawMouseX,
                    ScaledMouseY = rawMouseY,
                    MouseSens = Stage1GameSettings.MouseSensitivity,
                    HoldingLmb = holdingLmb,
                    HoldingRmb = holdingRmb,
                    WeaponArchetype = (int)ActiveWeaponArchetype,
                    MartialStance = (int)ActiveMartialStance,
                    SlashPhase = (int)_slashPhase,
                    CurrentSwingId = CurrentSwingId,
                    SlashProgress01 = _slashProgress01,
                    IsClutchEngaged = IsClutchEngaged,
                    ClutchWristYawRad = _clutch.WristYawRadians,
                    ClutchWristPitchRad = _clutch.WristPitchRadians,
                    CamYawBefore = probeCamYawBefore,
                    CamYawAfter = cameraYawDeg,
                    CamPitchBefore = probeCamPitchBefore,
                    CamPitchAfter = cameraPitchDeg,
                    DeltaYawPiecewiseDrift = _probePiecewiseDriftDeg,
                    DeltaYawSwingPull = _probeSwingPullYawDeg,
                    DeltaPitchSwingPull = _probeSwingPullPitchDeg,
                    BodyMomentumX = _bodyMomentumLocalVel.x,
                    BodyMomentumZ = _bodyMomentumLocalVel.z,
                    SlashDirX = _slashDirUnit.x,
                    SlashDirY = _slashDirUnit.y,
                    LiveMouseRetargetDeltaDeg = _probeLiveRetargetDeg,
                    BladeAfterPdX = _probeBladeAfterPd.x,
                    BladeAfterPdY = _probeBladeAfterPd.y,
                    BladeAfterLerpX = _currentBladeAnglesRad.x,
                    BladeAfterLerpY = _currentBladeAnglesRad.y,
                    PdOverwriteDeltaRad = _probePdOverwriteDeltaRad,
                    AngularVelX = _angularVelocityRadPerSec.x,
                    AngularVelY = _angularVelocityRadPerSec.y,
                    EdgeRollRad = _edgeRollRad,
                    EdgeRollDelta = _probeEdgeRollDelta,
                    EdgeAlignment01 = _edgeAlignment01,
                    IsFlatBladeSlap = IsFlatBladeSlap,
                    IsThrustMode = _isThrustMode,
                    ThrustExtMeters = _thrustExtensionMeters,
                    IsParryStance = _isParryStance,
                    DeflectFlickTimer = _deflectFlickTimer,
                    IsActiveAttackSwing = IsActiveAttackSwing,
                    PlayerStance = ProbePlayerStance,
                    PlayerSpeedMps = ProbePlayerSpeedMps
                });
            }
        }

        private void TriggerToolFixedPlaneChop(
            int activeHolsterSlot,
            float cameraPitchDeg,
            Vector2 rawMouseHint,
            float weaponMassScale,
            ToolCockSide cockSide = ToolCockSide.Right)
        {
            _lastActiveHolsterSlot = activeHolsterSlot;
            ToolChopArcKind arcKind = ToolChopArcProfile.SelectArcKind(activeHolsterSlot, Mathf.Max(0f, cameraPitchDeg), rawMouseHint);
            ToolCockSide effectiveSide = cockSide == ToolCockSide.None
                ? ToolChopArcProfile.GetDefaultCockSide(arcKind)
                : cockSide;
            ToolChopArcProfile.GetArcEndpointsAndDirection(
                arcKind,
                rawMouseHint,
                out Vector2 startAnglesRad,
                out Vector2 endAnglesRad,
                out Vector2 slashDirUnit,
                effectiveSide);

            _slashDirUnit = slashDirUnit;
            _peakSlashMouseFlickMag = 1.0f;
            _activeSwingPower01 = 1.0f;
            _lastSlashHadReversalTax = false;
            _lastSlashWasPreChambered = _preChamberWindowTimer > 0f;
            _lastSlashWasRiposte = false;
            _lastSlashWasIaidoCharged = false;
            _momentumChainCount = 0;

            // Eger oyuncu aleti o omuzda zaten kurmussa (or. CockedRight/Left) mevcut acisindan basla (1 karelik isinlanmayi onle)
            Vector2 launchStart = Vector2.Distance(_currentBladeAnglesRad, startAnglesRad) <= 0.55f
                ? _currentBladeAnglesRad
                : startAnglesRad;

            _slashStartAnglesRad = launchStart;
            _slashEndAnglesRad = endAnglesRad;
            _currentBladeAnglesRad = launchStart;
            _targetWristAnglesRad = launchStart;
            _guardAnglesRad = startAnglesRad;

            // Sap ekseni etrafinda donme (Roll) %100 kilitlidir!
            _edgeRollRad = 0f;
            _edgeAlignment01 = 1.0f;

            PendingStaminaCost += activeHolsterSlot == 2 ? 7.5f : 6.5f;
            _activeSlashDuration = activeHolsterSlot == 2 ? 0.34f : 0.32f;
            _slashProgress01 = 0f;
            CurrentSwingId++;

            _hasPendingSwingWhoosh = true;
            _pendingWhooshMassKg = activeHolsterSlot == 2 ? 2.4f : 2.1f;
            _pendingWhooshSpeedMult = 1.0f;
            _slashPhase = BallisticSlashPhase.ActiveFullArcSwing;
        }

        private void TriggerBallisticSlashFromCurrentGuard(
            Vector2 slashDirUnit,
            float mouseFlickMag,
            float weaponMassScale,
            float stanceSpeedMult,
            bool isMismatched,
            bool isJuggernautChainReady = false,
            float gesturePower01 = 1.0f,
            bool isReversalTaxApplied = false)
        {
            _slashDirUnit = slashDirUnit;
            _peakSlashMouseFlickMag = mouseFlickMag;
            _activeSwingPower01 = Mathf.Clamp01(gesturePower01);
            _lastSlashHadReversalTax = isReversalTaxApplied;

            // FAZ B5: Mikro kesikte (Power01 < 0.35) savurma genliği küçülür, tam güçte (1.0) tam yay çizer
            float arcScale = Mathf.Lerp(0.48f, 1.0f, _activeSwingPower01);
            Vector2 idealStartCorner = -slashDirUnit * (1.18f * arcScale);
            Vector2 targetEndCorner = slashDirUnit * (1.22f * arcScale);
            if (slashDirUnit.y < -0.25f)
            {
                // Katman 2 (Overhead Ground Clearance Horizon): Yukarıdan aşağı kesiklerde bitiş açısını
                // normal kılıçlarda -0.78 rad, ağır kılıçta (Greatsword / uyumsuz) -0.96 rad ile sınırla.
                float minOverheadEndPitchRad = (ActiveWeaponArchetype == CombatWeaponArchetype.Greatsword || isMismatched)
                    ? -0.96f
                    : -0.78f;
                targetEndCorner.y = Mathf.Max(targetEndCorner.y, minOverheadEndPitchRad);
            }

            Vector2 effectiveStartPose = _preChamberWindowTimer > 0f
                ? Vector2.Lerp(_currentBladeAnglesRad, _guardAnglesRad, 0.85f)
                : _currentBladeAnglesRad;
            Vector2 curNorm = effectiveStartPose.sqrMagnitude > 0.02f ? effectiveStartPose.normalized : new Vector2(0f, 1f);
            float startAlignment = Vector2.Dot(curNorm, -slashDirUnit);

            bool hasPreChamberBonus = _preChamberWindowTimer > 0f && startAlignment >= 0.12f;
            _lastSlashWasPreChambered = hasPreChamberBonus;
            _preChamberWindowTimer = 0f;

            _lastSlashWasRiposte = _riposteWindowTimer > 0f;
            _riposteWindowTimer = 0f;

            _lastSlashWasIaidoCharged = ActiveMartialStance == CombatMartialStance.Iaido_QuickDraw && _iaidoSheatheCharge01 >= 0.55f;
            _iaidoSheatheCharge01 = 0f;

            if (isJuggernautChainReady) _momentumChainCount = Mathf.Min(3, _momentumChainCount + 1);
            else if (ActiveMartialStance != CombatMartialStance.TwoHand_Juggernaut) _momentumChainCount = 0;

            GetWeaponStats(ActiveWeaponArchetype, out _, out float wMass, out _, out _);
            // Savurma Stamina Tüketimi (6..18 EP silah ağırlığına göre ölçekli)
            float swingStaminaEp = Mathf.Clamp(6.0f + (wMass - 0.95f) * 2.55f, 6.0f, 18.0f);
            PendingStaminaCost += swingStaminaEp;

            float archetypeMassFactor = Mathf.Pow(Mathf.Max(0.8f, wMass) / 1.55f, 0.62f);
            float flickSpeedBoost = Mathf.Lerp(SwingGestureTuning.MicroCutMinSpeedMult, 1.18f, _activeSwingPower01);
            float preChamberMult = (hasPreChamberBonus && !IsMicroCut) ? 1.38f : 1.0f;
            float riposteMult = (_lastSlashWasRiposte && !IsMicroCut) ? 1.35f : 1.0f;
            float iaidoMult = (_lastSlashWasIaidoCharged && !IsMicroCut) ? 1.25f : 1.0f;
            float aerialMult = (_isPlayerAirborne && !IsMicroCut) ? 1.15f : 1.0f;
            float effectiveSpeedMult = Mathf.Max(0.30f, stanceSpeedMult * flickSpeedBoost * preChamberMult * riposteMult * iaidoMult * aerialMult);

            float combinedMassFactor = (Mathf.Clamp(weaponMassScale, 0.7f, 1.8f) * archetypeMassFactor) / effectiveSpeedMult;
            _activeSlashDuration = Mathf.Clamp(0.30f * combinedMassFactor, 0.18f, 0.78f);
            _slashProgress01 = 0f;
            _cumulativeSwingPullDeg = 0f;
            CurrentSwingId++;

            // Başlangıç ağız hizalaması: temiz kurulumda namlu ağzı kesim düzlemiyle hizalanır;
            // aşırı ters/uyumsuz bilek bükümünde ise başlangıç sapması oluşur.
            float desiredCutAngle = Mathf.Atan2(slashDirUnit.y, slashDirUnit.x);
            _edgeRollRad = isMismatched ? (desiredCutAngle + 1.15f) : desiredCutAngle;

            _hasPendingSwingWhoosh = true;
            _pendingWhooshMassKg = wMass;
            _pendingWhooshSpeedMult = effectiveSpeedMult;

            // FAZ B6: Hızlı sağ-sol spam (isReversalTaxApplied) durumunda anında ActiveFullArcSwing kestirmesi kapatılır!
            bool allowDirectFullArc = !isReversalTaxApplied || _lastSlashWasRiposte || isJuggernautChainReady || hasPreChamberBonus;

            if (allowDirectFullArc &&
                (startAlignment >= -0.05f ||
                 ActiveMartialStance == CombatMartialStance.Iaido_QuickDraw ||
                 _lastSlashWasRiposte ||
                 isJuggernautChainReady))
            {
                if (hasPreChamberBonus) _currentBladeAnglesRad = effectiveStartPose;
                _slashStartAnglesRad = ActiveMartialStance == CombatMartialStance.Iaido_QuickDraw
                    ? GetDefaultStanceGuardAngles(CombatMartialStance.Iaido_QuickDraw)
                    : _currentBladeAnglesRad;
                if (Vector2.Distance(_slashStartAnglesRad, targetEndCorner) < 1.35f * arcScale)
                {
                    _slashStartAnglesRad = Vector2.Lerp(_currentBladeAnglesRad, idealStartCorner, 0.45f);
                }
                _slashEndAnglesRad = targetEndCorner;
                _slashPhase = BallisticSlashPhase.ActiveFullArcSwing;
            }
            else
            {
                _slashStartAnglesRad = idealStartCorner;
                _slashEndAnglesRad = targetEndCorner;
                float baseRechamber = isMismatched ? 0.28f : Mathf.Clamp(0.14f * combinedMassFactor, 0.09f, 0.24f);
                _rechamberDuration = isReversalTaxApplied ? Mathf.Max(0.16f, baseRechamber + 0.05f) : baseRechamber;
                _rechamberTimer = _rechamberDuration;
                _slashPhase = BallisticSlashPhase.ReChamberingToStart;
            }

            if (WaveADeepDiagnosticProbe.Enabled)
            {
                WaveADeepDiagnosticProbe.RecordCombatHitEvent(new WaveACombatHitEventRecord
                {
                    FrameIndex = Time.frameCount,
                    TimeSec = Time.time,
                    EventTag = "SwingTrigger",
                    TargetType = ActiveWeaponArchetype.ToString(),
                    TargetId = (int)ActiveMartialStance,
                    SwingId = CurrentSwingId,
                    IsThrustMode = _isThrustMode,
                    ThrustExtMeters = _thrustExtensionMeters,
                    HitSpeedMps = _activeSwingPower01,
                    EdgeAlignment01 = _edgeAlignment01,
                    IsMicroCut = IsMicroCut,
                    FinalDamage = 0f,
                    StaminaBefore = PendingStaminaCost,
                    StaminaAfter = _activeSlashDuration,
                    NoteTag = _slashPhase == BallisticSlashPhase.ActiveFullArcSwing ? "DirectFullArc" : "ReChamber"
                });
            }
        }

        private void StepBallisticSlashStateMachine(
            float dt,
            Vector2 liveMouseDelta,
            float weaponMassScale,
            float stanceSpeedMult,
            float tipDroopRad,
            bool isMismatched,
            ref float cameraYawDeg,
            ref float cameraPitchDeg,
            bool isToolEquipped = false)
        {
            float effectiveDt = _hitStopTimer > 0f ? (dt * 0.14f) : dt;

            _gripBreathPhase += dt * (IsActiveAttackSwing ? 8.5f : 2.35f);
            Vector3 springAccel = (-_wristRecoilOffset * 165.0f) - (_wristRecoilVelocity * 19.5f);
            _wristRecoilVelocity += springAccel * dt;
            _wristRecoilOffset += _wristRecoilVelocity * dt;
            _wristRecoilOffset = Vector3.ClampMagnitude(_wristRecoilOffset, 0.19f);

            if (_cameraImpactKickDeg.sqrMagnitude > 0.0004f)
            {
                Vector2 kickStep = _cameraImpactKickDeg * Mathf.Clamp01(dt * 18.0f);
                cameraYawDeg += kickStep.x;
                cameraPitchDeg = Mathf.Clamp(cameraPitchDeg + kickStep.y, -84f, 84f);
                _cameraImpactKickDeg -= kickStep;
            }

            if (_reboundTimer > 0f)
            {
                _currentBladeAnglesRad += _reboundVelRad * effectiveDt;
                _currentBladeAnglesRad.x = Mathf.Clamp(_currentBladeAnglesRad.x, -1.42f, 1.42f);
                _currentBladeAnglesRad.y = Mathf.Clamp(_currentBladeAnglesRad.y, -1.32f, 1.32f);
                _guardAnglesRad = Vector2.ClampMagnitude(_currentBladeAnglesRad, 1.18f);
                _targetWristAnglesRad = _guardAnglesRad;
                _reboundVelRad = Vector2.MoveTowards(_reboundVelRad, Vector2.zero, effectiveDt * 28.0f);
            }

            if (_slashPhase == BallisticSlashPhase.ReChamberingToStart)
            {
                _rechamberTimer -= effectiveDt;
                float t = 1.0f - Mathf.Clamp01(_rechamberTimer / Mathf.Max(0.01f, _rechamberDuration));
                float smoothCoil = t * t * (3f - 2f * t);
                _targetWristAnglesRad = Vector2.Lerp(_currentBladeAnglesRad, _slashStartAnglesRad, smoothCoil);
                if (_rechamberTimer <= 0f)
                {
                    _slashStartAnglesRad = _currentBladeAnglesRad;
                    _slashProgress01 = 0f;
                    _slashPhase = BallisticSlashPhase.ActiveFullArcSwing;
                }
            }
            else if (_slashPhase == BallisticSlashPhase.ActiveFullArcSwing)
            {
                float dragMult = _cleaveDragTimer > 0f ? (_cleaveDragTimer > 0.045f ? 0.24f : 1.38f) : 1.0f;
                float stepProgress = (effectiveDt / Mathf.Max(0.12f, _activeSlashDuration)) * dragMult;
                _slashProgress01 += stepProgress;

                // Faz A.2: Canli fare yon saptirmasi kaldirildi (savurma yonu kilitlenir -> yorungeye girme biter!).
                if (WaveADeepDiagnosticProbe.Enabled) _probeLiveRetargetDeg = 0f;

                float s = Mathf.Clamp01(_slashProgress01);
                GetWeaponStats(ActiveWeaponArchetype, out _, out float wMass, out float wLen, out _);
                bool isTwoHanded = ActiveMartialStance == CombatMartialStance.TwoHand_Juggernaut ||
                                   ActiveWeaponArchetype == CombatWeaponArchetype.Greatsword ||
                                   ActiveWeaponArchetype == CombatWeaponArchetype.Longsword;
                MeleeBiomechanicsResult bio = MeleeBiomechanicsSolver.ComputeEffectiveBiomechanics(
                    wMass * Mathf.Clamp(weaponMassScale, 0.7f, 1.8f),
                    wLen,
                    isTwoHanded,
                    isMismatched,
                    ProbePlayerStance,
                    ProbePlayerSpeedMps,
                    _isPlayerAirborne,
                    isActiveSwing: true,
                    isParryStance: false);

                float massRatio = Mathf.Clamp(wMass / 1.85f, 0.5f, 2.8f);
                float smoothS = s * s * (3f - 2f * s);
                Vector2 baseArcPos = Vector2.Lerp(_slashStartAnglesRad, _slashEndAnglesRad, smoothS);
                Vector2 perpArc = new Vector2(-_slashDirUnit.y, _slashDirUnit.x);
                float circularBelly = isToolEquipped ? 0.04f * Mathf.Sin(s * Mathf.PI) : Mathf.Sin(s * Mathf.PI) * 0.14f * _activeSwingPower01;
                float followThroughOvershoot = s > 0.78f
                    ? Mathf.Sin(((s - 0.78f) / 0.22f) * Mathf.PI) * (0.05f * massRatio * _activeSwingPower01)
                    : 0f;

                _targetWristAnglesRad = baseArcPos + perpArc * circularBelly + _slashDirUnit * followThroughOvershoot;

                var numAngle = new System.Numerics.Vector2(_currentBladeAnglesRad.x, _currentBladeAnglesRad.y);
                var numOmega = new System.Numerics.Vector2(_angularVelocityRadPerSec.x, _angularVelocityRadPerSec.y);
                var numTarget = new System.Numerics.Vector2(_targetWristAnglesRad.x, _targetWristAnglesRad.y);
                int subSteps = MeleeBiomechanicsSolver.StepFixed240HzPd(
                    ref numAngle,
                    ref numOmega,
                    numTarget,
                    bio.EffectiveInertia,
                    bio.KpMuscle * (isToolEquipped ? 1.35f : 1.0f),
                    bio.KdDamping,
                    effectiveDt,
                    ref _pdSubstepAccumulator);
                _currentBladeAnglesRad = new Vector2(numAngle.X, numAngle.Y);
                _angularVelocityRadPerSec = new Vector2(numOmega.X, numOmega.Y);

                if (WaveADeepDiagnosticProbe.Enabled)
                {
                    _probeSubstepCount = subSteps;
                    _probeSubstepDt = MeleeBiomechanicsSolver.FixedSubstepDt;
                    _probeBladeAfterPd = _currentBladeAnglesRad;
                    _probePdOverwriteDeltaRad = 0f;
                }

                if (!isToolEquipped)
                {
                    MeleeBiomechanicsSolver.EvaluateCappedBodyAndCameraPull(
                        new System.Numerics.Vector2(_slashDirUnit.x, _slashDirUnit.y),
                        stepProgress,
                        s,
                        _activeSwingPower01,
                        bio.MaxCumulativeCameraPullDeg,
                        bio.FootMomentumScale,
                        ref _cumulativeSwingPullDeg,
                        out float clampedPullYaw,
                        out float clampedPullPitch,
                        out System.Numerics.Vector2 footMomXZ);
                    if (WaveADeepDiagnosticProbe.Enabled)
                    {
                        _probeSwingPullYawDeg = clampedPullYaw;
                        _probeSwingPullPitchDeg = clampedPullPitch;
                    }
                    cameraYawDeg += clampedPullYaw;
                    cameraPitchDeg = Mathf.Clamp(cameraPitchDeg + clampedPullPitch, -84f, 84f);

                    System.Numerics.Vector3 passingStep = MeleeBiomechanicsSolver.ComputePassingStepLocalVel(
                        new System.Numerics.Vector2(_slashDirUnit.x, _slashDirUnit.y),
                        _slashProgress01,
                        wMass,
                        NearestEnemyHorizontalDistanceMeters);
                    Vector3 targetThrowLocalVel = new Vector3(footMomXZ.X + passingStep.X, 0f, footMomXZ.Y + passingStep.Z);
                    _bodyMomentumLocalVel = Vector3.Lerp(_bodyMomentumLocalVel, targetThrowLocalVel, Mathf.Clamp01(effectiveDt * 14f));
                }

                if (_slashProgress01 >= 1.0f)
                {
                    _slashPhase = BallisticSlashPhase.IdleInGuard;
                    _slashProgress01 = 0f;
                    _lastCompletedSlashDirUnit = _slashDirUnit;
                    _timeSinceLastSwingEnd = 0f;

                    _guardAnglesRad = isToolEquipped
                        ? new Vector2(0.18f, 0.72f)
                        : (ActiveMartialStance == CombatMartialStance.Iaido_QuickDraw
                            ? GetDefaultStanceGuardAngles(CombatMartialStance.Iaido_QuickDraw)
                            : Vector2.ClampMagnitude(_currentBladeAnglesRad, 1.32f));
                    // Kesik bittiğinde kılıç 1 saniye boyunca bitiş açısında kalır (hızlı kombo zinciri için), sonra dik konuma döner
                    _postSlashHoldBeforeVerticalTimer = 1.05f;
                    _angularVelocityRadPerSec *= 0.25f;

                    float settleWeight = Mathf.Clamp(wMass / 1.85f, 0.45f, 2.2f);
                    _wristRecoilVelocity += new Vector3(_slashDirUnit.x * 0.55f * settleWeight, _slashDirUnit.y * 0.45f * settleWeight - 0.35f, -0.45f * settleWeight);
                    float baseRec = isToolEquipped ? 0.16f : Mathf.Clamp(0.09f * (wMass / 1.10f), 0.07f, 0.36f);
                    _postSwingRecoveryTimer = _lastSlashHadReversalTax
                        ? (baseRec + SwingGestureTuning.ReversalExtraRecoverySeconds)
                        : baseRec;
                    if (!isToolEquipped && ActiveMartialStance == CombatMartialStance.TwoHand_Juggernaut) _momentumChainWindowTimer = 0.68f;

                    if (!isToolEquipped && isMismatched)
                    {
                        _overswingStaggerTimer = 0.52f;
                        _postSwingRecoveryTimer = 0.52f;
                        LastCombatActionText = "AĞIR SİLAH YORGUNLUĞU (Overswing Stagger)! Ağır kılıç bu tek-el stilde dengeni zorladı!";
                    }
                }
                return;
            }
            else if (_slashPhase == BallisticSlashPhase.BoundInClash)
            {
                // Faz K.5: Bind (Kilic Kilidi) sirasinda namlu kilitli kalir ve yuksek frekansli celik gerilimi titresimi uretir
                float bindJitterX = Mathf.Sin(Time.time * 58f) * 0.0045f;
                float bindJitterY = Mathf.Cos(Time.time * 49f) * 0.0045f;
                _wristRecoilOffset = Vector3.Lerp(_wristRecoilOffset, new Vector3(bindJitterX, bindJitterY, 0.03f), Mathf.Clamp01(effectiveDt * 18f));
                _targetWristAnglesRad = _currentBladeAnglesRad;
                _angularVelocityRadPerSec *= 0.5f;
                _bodyMomentumLocalVel = Vector3.MoveTowards(_bodyMomentumLocalVel, Vector3.zero, effectiveDt * 14.0f);
                return;
            }
            else if (IsWeaponLodged)
            {
                _currentBladeAnglesRad = _lodgedBladeAnglesRad - _lodgedSlashDirUnit * (_lodgePullProgress01 * 0.28f);
                _targetWristAnglesRad = _currentBladeAnglesRad;
                _angularVelocityRadPerSec = Vector2.zero;
                _bodyMomentumLocalVel = Vector3.MoveTowards(_bodyMomentumLocalVel, Vector3.zero, effectiveDt * 18.0f);
                return;
            }
            else
            {
                _targetWristAnglesRad = _guardAnglesRad + new Vector2(0f, tipDroopRad);
            }

            GetWeaponStats(ActiveWeaponArchetype, out _, out float idleWMass, out float idleWLen, out _);
            bool idleTwoHand = ActiveMartialStance == CombatMartialStance.TwoHand_Juggernaut ||
                               ActiveWeaponArchetype == CombatWeaponArchetype.Greatsword ||
                               ActiveWeaponArchetype == CombatWeaponArchetype.Longsword ||
                               IsHalfSwordActive;
            bool isRechambering = _slashPhase == BallisticSlashPhase.ReChamberingToStart;
            MeleeBiomechanicsResult idleBio = MeleeBiomechanicsSolver.ComputeEffectiveBiomechanics(
                idleWMass * Mathf.Clamp(weaponMassScale, 0.7f, 1.8f),
                idleWLen,
                idleTwoHand,
                isMismatched,
                ProbePlayerStance,
                ProbePlayerSpeedMps,
                _isPlayerAirborne,
                isActiveSwing: isRechambering,
                isParryStance: _isParryStance);
            var idleNumAng = new System.Numerics.Vector2(_currentBladeAnglesRad.x, _currentBladeAnglesRad.y);
            var idleNumOmega = new System.Numerics.Vector2(_angularVelocityRadPerSec.x, _angularVelocityRadPerSec.y);
            var idleNumTarget = new System.Numerics.Vector2(_targetWristAnglesRad.x, _targetWristAnglesRad.y);
            MeleeBiomechanicsSolver.StepFixed240HzPd(
                ref idleNumAng,
                ref idleNumOmega,
                idleNumTarget,
                idleBio.EffectiveInertia,
                idleBio.KpMuscle,
                idleBio.KdDamping,
                effectiveDt,
                ref _pdSubstepAccumulator);
            _currentBladeAnglesRad = new Vector2(idleNumAng.X, idleNumAng.Y);
            _angularVelocityRadPerSec = new Vector2(idleNumOmega.X, idleNumOmega.Y);

            if (_isParryStance)
            {
                // Faz K.4: Parry sirasinda 240 Hz PD sonucunu ezen Vector2.Lerp kaldirildi (saf PD!).
                if (idleWMass >= 2.2f)
                {
                    float heavyGuardPull = Mathf.Clamp((idleWMass - 1.85f) / 3.75f, 0f, 1.35f) * (isMismatched ? 1.45f : 1.0f);
                    cameraYawDeg += Mathf.Clamp(_angularVelocityRadPerSec.x * effectiveDt * Mathf.Rad2Deg * 0.085f * heavyGuardPull, -0.85f, 0.85f);
                    cameraPitchDeg = Mathf.Clamp(
                        cameraPitchDeg + Mathf.Clamp(-_angularVelocityRadPerSec.y * effectiveDt * Mathf.Rad2Deg * 0.055f * heavyGuardPull, -0.55f, 0.55f),
                        -84f, 84f);
                    Vector3 guardHeaveVel = new Vector3(
                        Mathf.Clamp(_angularVelocityRadPerSec.x * 0.16f * heavyGuardPull, -0.95f, 0.95f),
                        0f,
                        Mathf.Clamp(-_angularVelocityRadPerSec.y * 0.09f * heavyGuardPull, -0.55f, 0.55f));
                    _bodyMomentumLocalVel = Vector3.Lerp(_bodyMomentumLocalVel, guardHeaveVel, Mathf.Clamp01(effectiveDt * 10f));
                    return;
                }
            }

            float frictionDecay = Mathf.Lerp(14.5f, 6.2f, Mathf.Clamp01((idleWMass - 0.95f) / 4.65f));
            _bodyMomentumLocalVel = Vector3.MoveTowards(_bodyMomentumLocalVel, Vector3.zero, effectiveDt * frictionDecay);
        }

        /// <summary>
        /// Gerçek Ağız Hizalaması ($\eta_{\text{edge}} = \cos(\beta_{\text{edge}})$):
        /// Sabit 1.0f bypass kaldırıldı! Kılıcın kesim düzlemi (_edgeRollRad) ile anlık savurma yörüngesi
        /// arasındaki açı > 55° saparsa (veya kesim ortasında ters yöne savrulursa) vuruş
        /// <b>Yassı Namlu Şaplağı (Flat-Blade Slap: 0.35x künt hasar, 0 kanama, 0 uzuv kopması)</b> olur!
        /// </summary>
        private void UpdateDynamicEdgeAlignment(float dt, Vector2 liveMouseFlickVec)
        {
            float prevEdgeRoll = _edgeRollRad;
            if (_slashPhase == BallisticSlashPhase.ActiveFullArcSwing)
            {
                Vector2 trajectoryDir = _slashDirUnit.sqrMagnitude > 0.01f ? _slashDirUnit.normalized : new Vector2(1f, 0f);
                _edgeRollRad = MeleeBiomechanicsSolver.StepDtIndependentEdgeRoll(
                    _edgeRollRad,
                    new System.Numerics.Vector2(trajectoryDir.x, trajectoryDir.y),
                    new System.Numerics.Vector2(liveMouseFlickVec.x, liveMouseFlickVec.y),
                    dt,
                    out _edgeAlignment01);
                if (WaveADeepDiagnosticProbe.Enabled) _probeEdgeRollDelta = _edgeRollRad - prevEdgeRoll;
                return;
            }

            float omega = _angularVelocityRadPerSec.magnitude;
            if (omega <= 1.2f)
            {
                _edgeAlignment01 = 1.0f;
                return;
            }

            float desiredEdgeRoll = Mathf.Atan2(_angularVelocityRadPerSec.y, _angularVelocityRadPerSec.x);
            float angleDiff = Mathf.DeltaAngle(_edgeRollRad * Mathf.Rad2Deg, desiredEdgeRoll * Mathf.Rad2Deg) * Mathf.Deg2Rad;
            _edgeRollRad += Mathf.Clamp(angleDiff, -18.0f * dt, 18.0f * dt);
            float alignCos = Mathf.Abs(Mathf.Cos(angleDiff));
            _edgeAlignment01 = Mathf.Abs(angleDiff) > 55.0f * Mathf.Deg2Rad ? 0.35f : Mathf.Lerp(0.35f, 1.0f, alignCos);
        }

        private void UpdateLiveStatusText(float angleDeg, float omega, bool isMismatched)
        {
            string mismatchTag = isMismatched ? " [UYUMSUZ STİL CEZASI]" : string.Empty;
            string halfSwordTag = IsHalfSwordActive ? " [YARI-KILIÇ 1.35x]" : string.Empty;
            if (_slashPhase == BallisticSlashPhase.BoundInClash)
            {
                string weakDirHint = _bindOpponentWeakDirUnit.x >= 0f ? "SAĞA" : "SOLA";
                LastCombatActionText =
                    $"⚔️ KILIÇ KİLİDİ (BIND | {_bindTimerSec * 1000f:F0}ms | Kaldıraç={_bindLeverageAdvantage:+0.00;-0.00}) -> Fareyi {weakDirHint} kırarak WINDEN yap!";
                return;
            }
            if (_isParryStance)
            {
                string spamTag = _parrySpamCount > 0 ? $" [Spam Sönümü x{_parrySpamCount}: {CurrentDeflectWindowDuration * 1000f:F0}ms]" : string.Empty;
                string deflectTag = _deflectFlickTimer > 0f
                    ? $" [⚡ AKTİF YÖNLÜ SAPTIRMA ({_deflectFlickTimer * 1000f:F0}ms)]{spamTag}"
                    : $" [Yan-Siper Bariyer | Denge %{(_playerPosture01 * 100f):F0}]{spamTag}";
                LastCombatActionText = $"SAĞ TIK YAN-SİPER BLOK ({GetGuardDirectionLabel()}){deflectTag}{halfSwordTag}{mismatchTag}";
            }
            else if (_isThrustMode)
            {
                string lungeTag = ActiveMartialStance == CombatMartialStance.Fencing_Punta ? " [İĞNE HAMLESİ 2.0x DELİCİ!]" : string.Empty;
                LastCombatActionText =
                    $"İLERİ SAPLAMA (Thrust){lungeTag}{halfSwordTag} | Uzanma={_thrustExtensionMeters * 100f:F0}cm | Stil={GetStanceDisplayName(ActiveMartialStance)}{mismatchTag}";
            }
            else if (_slashPhase == BallisticSlashPhase.ReChamberingToStart)
            {
                LastCombatActionText =
                    $"OMUZ KURULUMU ({_rechamberTimer * 1000f:F0}ms) -> [Q] İle Aldatma İptali (Feint) veya [ScrollUp] İle Saplama Morph!{halfSwordTag}{mismatchTag}";
            }
            else if (_slashPhase == BallisticSlashPhase.ActiveFullArcSwing)
            {
                if (IsFlatBladeSlap)
                {
                    LastCombatActionText =
                        "⚠️ YASSI NAMLU ŞAPLAĞI (Flat-Blade Slap)! Bilek açısı kesim yönüyle >55° uyumsuz -> %35 Künt Hasar, 0 Kanama, 0 Uzuv Kopması!";
                    return;
                }
                string bonusTag = _lastSlashWasRiposte
                    ? " [⚡ KUSURSUZ KONTRA / RIPOSTE 1.85x!]"
                    : (_lastSlashWasIaidoCharged
                        ? " [⚡ IAIJUTSU ŞİMŞEK KESİĞİ 1.60x!]"
                        : (_lastSlashWasPreChambered ? " [ÖN-KURUMLU 1.38x HIZ!]" : string.Empty));
                string chainTag = _momentumChainCount > 0 ? $" [🔥 KASIRGA ZİNCİRİ x{_momentumChainCount + 1}!]" : string.Empty;
                string jumpTag = IsAerialJumpStrike ? " [ZIPLA-VUR HAVA DARBESİ 1.40x!]" : string.Empty;
                LastCombatActionText =
                    $"TAM-YAY BALİSTİK KESİK (%{(_slashProgress01 * 100f):F0} | Ağız=%{(_edgeAlignment01 * 100f):F0}){bonusTag}{chainTag}{jumpTag}{halfSwordTag} | Yön={angleDeg:F0}°{mismatchTag}";
            }
        }

        private float ResolveCameraPitchDownDegrees(UnityEngine.Camera? playerCamera)
        {
            float camFwdDownDeg = 0f;
            if (playerCamera != null)
            {
                camFwdDownDeg = Mathf.Max(0f, Mathf.Asin(Mathf.Clamp(-playerCamera.transform.forward.y, -1f, 1f)) * Mathf.Rad2Deg);
            }
            return Mathf.Max(camFwdDownDeg, Mathf.Max(0f, _lastCameraPitchDeg));
        }

        public static float SampleExactVoxelSurfaceY(
            Dictionary<(int cx, int cz), uint[]> worldChunks,
            int wx,
            int wy,
            int wz,
            uint raw,
            out bool isFloorOrSlope)
        {
            uint rawAbove = Stage1PlayerMovementBridge.ReadWorldVoxelRaw(worldChunks, wx, wy + 1, wz);
            isFloorOrSlope = !VoxelBitUtility.IsPhysicallySolid(rawAbove);
            if (isFloorOrSlope && VoxelBitUtility.GetShapeId(raw) == 0)
            {
                return wy + Mathf.Clamp(((VoxelBitUtility.GetDensityOrLiquid(raw) - 64f) / 63f) * 0.55f + 0.15f, 0.12f, 0.72f);
            }
            return wy + 1.0f;
        }

        public void ApplyInertialWeaponTransform(
            Transform? weaponPivot,
            UnityEngine.Camera? playerCamera,
            Vector3 baseLocalPos,
            Quaternion baseLocalRot,
            bool isFirstPersonMode,
            Dictionary<(int cx, int cz), uint[]>? worldChunks = null,
            int activeHolsterSlot = 1)
        {
            if (weaponPivot == null) return;
            if (activeHolsterSlot == 1)
            {
                ApplyWeaponArchetypeScale(weaponPivot);
                CleanupLegacyFakeWeaponHandsRig(weaponPivot);
            }

            GetWeaponStats(ActiveWeaponArchetype, out _, out _, out float checkBladeLen, out _);
            MeleeBiomechanicsSolver.EvaluateHalfSwordParameters(IsHalfSwordActive, checkBladeLen, out float effectiveClearanceBladeLen, out _, out _);
            FrontWallClearanceMeters = SampleFrontWallClearanceMeters(playerCamera, worldChunks, effectiveClearanceBladeLen + 0.45f);
            ActiveWallProximityZone = MeleeBiomechanicsSolver.ClassifyFrontWallClearance(FrontWallClearanceMeters, checkBladeLen, IsHalfSwordActive);

            float gx = _currentBladeAnglesRad.x;
            float gy = _currentBladeAnglesRad.y;
            float camPitchDownDeg = ResolveCameraPitchDownDegrees(playerCamera);
            bool isHeavyBlade = ActiveWeaponArchetype == CombatWeaponArchetype.Greatsword || _lastStepIsMismatched;

            // Dar alan yakinlik (< 0.62m): Kilic duvara gomulup ters donmek yerine gogse cekilip dikey toplanir!
            bool crampedFoldActive = activeHolsterSlot == 1 &&
                                     IsCrampedCloseQuarters &&
                                     _slashPhase != BallisticSlashPhase.ActiveFullArcSwing &&
                                     !_isThrustMode;
            if (crampedFoldActive)
            {
                gx = Mathf.Lerp(gx, 0.16f, 0.65f);
                gy = Mathf.Max(gy, 0.78f);
                _currentBladeAnglesRad.y = Mathf.MoveTowards(_currentBladeAnglesRad.y, Mathf.Max(_currentBladeAnglesRad.y, 0.78f), _lastStepDt * 6.5f);
                _guardAnglesRad.y = Mathf.Max(_guardAnglesRad.y, 0.72f);
            }

            // Katman 2: Kamera aşağı eğildiğinde (camPitchDownDeg > 12°) IdleInGuard, Parry ve ReChambering
            // durumlarında bilek açısını otomatik dengele; aşağı bakınca veya yokuş çıkarken kılıç yere gömülmesin.
            float pitchLiftRad = 0f;
            if (camPitchDownDeg > 12f && _slashPhase != BallisticSlashPhase.ActiveFullArcSwing && !_isThrustMode)
            {
                pitchLiftRad = Mathf.Clamp((camPitchDownDeg - 12f) * Mathf.Deg2Rad * 0.68f, 0f, 0.88f);
                gy = Mathf.Max(gy + pitchLiftRad, -0.16f);
            }
            else if (_slashPhase == BallisticSlashPhase.ActiveFullArcSwing && _slashDirUnit.y < -0.25f && !_isPlayerAirborne)
            {
                // Normal yukarıdan-aşağı vuruşta (Overhead Ground Clearance Horizon) kesik yayının sonunu
                // bel/uyluk ufkunda süzerek kendi ayaklarının dibindeki toprağa saplanmasını önle.
                float intentionalGroundPitchThreshold = isHeavyBlade ? 32f : 52f;
                if (camPitchDownDeg < intentionalGroundPitchThreshold && _slashProgress01 > 0.42f)
                {
                    float horizonBlend = Mathf.Clamp01((_slashProgress01 - 0.42f) / 0.58f);
                    float minHorizonGy = isHeavyBlade ? -0.82f : -0.64f;
                    gy = Mathf.Lerp(gy, Mathf.Max(gy, minHorizonGy), horizonBlend * 0.85f);
                }
            }

            float aerialPitchBias = (_isPlayerAirborne && _slashPhase == BallisticSlashPhase.ActiveFullArcSwing) ? -0.38f : 0f;
            float armArcX = Mathf.Clamp(gx * 0.56f, -0.78f, 0.78f);
            float armArcY = Mathf.Clamp((gy + aerialPitchBias) * 0.46f, -0.64f, 0.62f);
            if (pitchLiftRad > 0f)
            {
                armArcY = Mathf.Max(armArcY, -0.10f + pitchLiftRad * 0.24f);
            }

            float swingArcReach = 0f;
            if (_slashPhase == BallisticSlashPhase.ActiveFullArcSwing)
            {
                float arcBell = Mathf.Sin(Mathf.Clamp01(_slashProgress01) * Mathf.PI);
                float iaidoBonusReach = _lastSlashWasIaidoCharged ? 0.24f : 0f;
                swingArcReach = (_isPlayerAirborne ? 0.58f : 0.46f) * (0.45f + 0.55f * arcBell) + iaidoBonusReach;
            }
            float targetReachZ = _thrustExtensionMeters +
                                 (IsPommelBashActive ? 0.35f : 0f) +
                                 (crampedFoldActive
                                     ? -0.22f
                                     : (_slashPhase == BallisticSlashPhase.ActiveFullArcSwing
                                         ? swingArcReach
                                         : (_isParryStance ? 0.12f : 0.04f)));
            _smoothedArmReachZ = Mathf.MoveTowards(_smoothedArmReachZ, targetReachZ, _lastStepDt * 5.2f);

            Vector3 bladeTipDirLocal;
            Vector3 edgeNormalLocal;

            bool isContinuousParryPoseActive = false;
            if (_isThrustMode)
            {
                bladeTipDirLocal = new Vector3(gx * (IsHalfSwordActive ? 0.18f : 0.32f), (gy + aerialPitchBias) * (IsHalfSwordActive ? 0.18f : 0.32f) - 0.02f, 0.98f).normalized;
                edgeNormalLocal = Vector3.up;
            }
            else if (_slashPhase == BallisticSlashPhase.BoundInClash)
            {
                // Faz K.5: Bind (Kilic Kilidi) pozu — namlu rakibin kiliciyla capraz kilitli!
                armArcX = Mathf.Clamp(gx * 0.44f, -0.46f, 0.46f);
                armArcY = Mathf.Clamp(gy * 0.32f + 0.08f, -0.22f, 0.36f);
                float weakSign = _bindOpponentWeakDirUnit.x >= 0f ? 1.0f : -1.0f;
                bladeTipDirLocal = new Vector3(-weakSign * 0.42f, 0.72f, 0.55f).normalized;
                edgeNormalLocal = new Vector3(weakSign * 0.84f, 0.26f, 0.48f).normalized;
            }
            else if (_slashPhase == BallisticSlashPhase.ActiveFullArcSwing)
            {
                float midSlashForward = 0.72f + 0.22f * Mathf.Sin(Mathf.Clamp01(_slashProgress01) * Mathf.PI);
                bladeTipDirLocal = new Vector3(gx * 1.08f, (gy + aerialPitchBias * 1.35f) * 1.02f, midSlashForward).normalized;
                edgeNormalLocal = new Vector3(-Mathf.Sin(_edgeRollRad), Mathf.Cos(_edgeRollRad), 0.24f).normalized;
            }
            else if (IsHalfSwordActive && activeHolsterSlot == 1 && !_isParryStance)
            {
                // Faz K.6: Yari-Kilic (Halbschwert) — kompakt, kisa menzilli (~0.60m), zirh delmeye hazir ileri uc durusu!
                armArcX = Mathf.Clamp(gx * 0.34f - 0.06f, -0.44f, 0.44f);
                armArcY = Mathf.Clamp(gy * 0.28f - 0.08f, -0.36f, 0.32f);
                bladeTipDirLocal = new Vector3(gx * 0.35f - 0.14f, gy * 0.42f + 0.16f, 0.89f).normalized;
                edgeNormalLocal = new Vector3(0.45f, 0.82f, 0.35f).normalized;
            }
            else if (_isParryStance)
            {
                // Devir 078: C1-surekli (sifir atlama / sifir takla) RMB Yan-Siper Bariyer pozu + zamansal yumusatma
                isContinuousParryPoseActive = activeHolsterSlot == 1;
                MeleeBiomechanicsSolver.EvaluateContinuousParryBarrierPose(
                    gx,
                    gy,
                    out System.Numerics.Vector2 parryArcXY,
                    out System.Numerics.Vector3 parryTipNum,
                    out System.Numerics.Vector3 parryEdgeNum);

                float smoothRate = _deflectFlickTimer > 0f ? 24.0f : 16.0f;
                float arcBlend = 1.0f - Mathf.Exp(-Mathf.Clamp(_lastStepDt, 0.001f, 0.05f) * smoothRate);
                if (!_parryPoseSmoothingInitialized)
                {
                    _smoothedParryArmArcX = parryArcXY.X;
                    _smoothedParryArmArcY = parryArcXY.Y;
                }
                else
                {
                    _smoothedParryArmArcX = Mathf.Lerp(_smoothedParryArmArcX, parryArcXY.X, arcBlend);
                    _smoothedParryArmArcY = Mathf.Lerp(_smoothedParryArmArcY, parryArcXY.Y, arcBlend);
                }

                armArcX = _smoothedParryArmArcX;
                armArcY = _smoothedParryArmArcY;
                bladeTipDirLocal = new Vector3(parryTipNum.X, parryTipNum.Y, parryTipNum.Z);
                edgeNormalLocal = new Vector3(parryEdgeNum.X, parryEdgeNum.Y, parryEdgeNum.Z);
            }
            else if (ActiveMartialStance == CombatMartialStance.Iaido_QuickDraw &&
                     activeHolsterSlot == 1 &&
                     _slashPhase == BallisticSlashPhase.IdleInGuard &&
                     _preChamberWindowTimer <= 0f)
            {
                armArcX = -0.58f; armArcY = -0.14f + pitchLiftRad * 0.20f; _smoothedArmReachZ = 0.02f;
                bladeTipDirLocal = new Vector3(0.42f, 0.18f + pitchLiftRad * 0.45f, 0.88f).normalized;
                edgeNormalLocal = new Vector3(0.15f, 0.95f, -0.22f).normalized;
            }
            else if (ActiveMartialStance == CombatMartialStance.Fencing_Punta && activeHolsterSlot == 1)
            {
                armArcX = Mathf.Clamp(gx * 0.32f - 0.08f, -0.45f, 0.45f);
                armArcY = Mathf.Clamp(gy * 0.32f - 0.05f, -0.42f, 0.42f);
                bladeTipDirLocal = new Vector3(gx * 0.45f, gy * 0.52f + 0.06f, 0.92f).normalized;
                edgeNormalLocal = Vector3.right;
            }
            else if (ActiveMartialStance == CombatMartialStance.TwoHand_Juggernaut &&
                     activeHolsterSlot == 1 && _preChamberWindowTimer <= 0f)
            {
                // Çift El Yarma (TwoHand_Juggernaut): iki el hotbar ustunde net gorunurken namlu sag tarafta acik kalir (sol-ustu kapatmaz!)
                armArcX = Mathf.Clamp(gx * 0.30f + 0.34f, -0.36f, 0.46f);
                armArcY = Mathf.Clamp(gy * 0.24f + 0.08f, -0.30f, 0.32f);
                float tipX = Mathf.Clamp(gx * 0.45f + 0.62f, -0.35f, 0.78f);
                float tipY = Mathf.Clamp(gy * 0.85f, -0.78f, 0.90f);
                float tipZ = Mathf.Lerp(0.26f, 0.56f, 1.0f - Mathf.Clamp01(Mathf.Abs(gy) * 0.75f));
                bladeTipDirLocal = new Vector3(tipX, tipY, tipZ).normalized;
                edgeNormalLocal = new Vector3(0.76f, -0.18f, 0.62f).normalized;
            }
            else
            {
                // Şövalye Duruşu (HighGuard_VomTag) ve varsayılan dikey guard:
                // gy yüksekken (~0.96 rad) namlu tam yukarı (tipY ~ 0.96, tipZ ~ 0.14) bakar; ileri uzatılmaz!
                float tipX = gx * 0.65f;
                float tipY = Mathf.Clamp(gy * 0.98f, -0.88f, 0.98f);
                float tipZ = Mathf.Lerp(0.14f, 0.54f, 1.0f - Mathf.Clamp01(Mathf.Abs(gy) * 0.82f)) + (gy < 0f ? (-gy * 0.22f) : 0f);
                bladeTipDirLocal = new Vector3(tipX, tipY, tipZ).normalized;
                Vector3 guardEdgeDir = new Vector3(-gy, gx, 0.35f);
                if (guardEdgeDir.sqrMagnitude < 0.01f) guardEdgeDir = new Vector3(0.85f, -0.15f, 0.50f);
                edgeNormalLocal = guardEdgeDir.normalized;
            }

            Vector3 orthoForward = edgeNormalLocal - Vector3.Dot(edgeNormalLocal, bladeTipDirLocal) * bladeTipDirLocal;
            if (orthoForward.sqrMagnitude < 0.001f)
            {
                orthoForward = Vector3.Cross(bladeTipDirLocal, Vector3.right);
                if (orthoForward.sqrMagnitude < 0.001f) orthoForward = Vector3.forward;
            }
            Quaternion swingRot = (activeHolsterSlot == 2 || activeHolsterSlot == 3)
                ? ToolChopArcProfile.ComputeLockedRollToolRotation(
                    activeHolsterSlot,
                    new Vector2(gx, gy),
                    _slashProgress01,
                    _slashPhase == BallisticSlashPhase.ActiveFullArcSwing,
                    _slashDirUnit.x)
                : Quaternion.LookRotation(orthoForward.normalized, bladeTipDirLocal);

            if (isContinuousParryPoseActive)
            {
                float rotSmoothRate = _deflectFlickTimer > 0f ? 26.0f : 18.0f;
                float rotBlend = 1.0f - Mathf.Exp(-Mathf.Clamp(_lastStepDt, 0.001f, 0.05f) * rotSmoothRate);
                if (!_parryPoseSmoothingInitialized)
                {
                    _smoothedParrySwingRot = swingRot;
                    _parryPoseSmoothingInitialized = true;
                }
                else
                {
                    _smoothedParrySwingRot = Quaternion.Slerp(_smoothedParrySwingRot, swingRot, rotBlend);
                }
                swingRot = _smoothedParrySwingRot;
            }
            else
            {
                _smoothedParryArmArcX = armArcX;
                _smoothedParryArmArcY = armArcY;
                _smoothedParrySwingRot = swingRot;
                _parryPoseSmoothingInitialized = true;
            }

            GetWeaponStats(ActiveWeaponArchetype, out _, out float gripWMass, out _, out _);
            float breathAmp = Mathf.Lerp(0.0045f, 0.011f, Mathf.Clamp01((gripWMass - 0.95f) / 4.65f));
            Vector3 organicGripSway = new Vector3(Mathf.Cos(_gripBreathPhase * 0.5f) * breathAmp, Mathf.Sin(_gripBreathPhase) * breathAmp, 0f);

            if (isFirstPersonMode && playerCamera != null)
            {
                // Devir 078 Kalibrasyon:
                // - Kiliclar (Slot 1): Silah arketipine gore ileri/hafif asagi/disa konumlanir + WeaponViewDistanceOffsetMeters eklenir.
                //   Merkez ve sol-ust gorus acisi ASLA kapanmaz; Greatsword icin genisletilmis kol erisim butcesi ile kameraya geri cekilmez.
                // - Kazma/Balta (Slot 2 & 3): GLB sap dibi y=0.0, el tutusu y=0.15..0.34 -> base (0.22, -0.44, 0.40) ile sap dibi kameraya ASLA girmez!
                bool isHarvestTool = activeHolsterSlot == 2 || activeHolsterSlot == 3;
                bool isGreatsword = !isHarvestTool && ActiveWeaponArchetype == CombatWeaponArchetype.Greatsword;
                System.Numerics.Vector3 swordBase = GetFpsSwordBaseLocalOffset(ActiveWeaponArchetype);
                float viewDistOffset = WeaponViewDistanceOffsetMeters;
                Vector3 rawFpsHilt = isHarvestTool
                    ? new Vector3(0.22f + armArcX * 0.66f, -0.44f + armArcY * 0.66f, 0.40f + _smoothedArmReachZ * 0.58f) + _wristRecoilOffset + organicGripSway
                    : new Vector3(
                        swordBase.X + armArcX * (isGreatsword ? 0.52f : 0.68f),
                        swordBase.Y + armArcY * (isGreatsword ? 0.46f : 0.64f),
                        swordBase.Z + viewDistOffset + _smoothedArmReachZ * 0.62f) + _wristRecoilOffset + organicGripSway;

                float extraForwardReach = Mathf.Max(0f, viewDistOffset);
                float fpsUpperArmBudget = isHarvestTool
                    ? 0.46f
                    : (isGreatsword ? (0.64f + extraForwardReach * 0.55f) : (0.52f + extraForwardReach * 0.55f));
                float fpsForearmBudget = (isHarvestTool
                    ? 0.44f
                    : (isGreatsword ? (0.62f + extraForwardReach * 0.55f) : (0.50f + extraForwardReach * 0.55f))) + (_isThrustMode ? 0.30f : 0f);
                System.Numerics.Vector3 fpsShoulderAnchor = isHarvestTool
                    ? new System.Numerics.Vector3(0.06f, -0.34f, 0.04f)
                    : (isGreatsword
                        ? new System.Numerics.Vector3(0.10f, -0.26f, 0.06f)
                        : new System.Numerics.Vector3(0.06f, -0.20f, 0.04f));

                var clampedNum = MeleeBiomechanicsSolver.ClampHiltToAnatomicalArmEnvelope(
                    fpsShoulderAnchor,
                    new System.Numerics.Vector3(rawFpsHilt.x, rawFpsHilt.y, rawFpsHilt.z),
                    upperArmLen: fpsUpperArmBudget,
                    forearmLen: fpsForearmBudget);
                Vector3 fpsShoulderPos = new Vector3(clampedNum.X, clampedNum.Y, clampedNum.Z);
                weaponPivot.position = playerCamera.transform.TransformPoint(fpsShoulderPos);
                weaponPivot.rotation = playerCamera.transform.rotation * swingRot;
            }
            else
            {
                weaponPivot.localPosition = baseLocalPos + new Vector3(armArcX * 0.95f, armArcY * 0.88f, _smoothedArmReachZ) + _wristRecoilOffset + organicGripSway;
                weaponPivot.localRotation = swingRot;
            }

            if (IsWeaponLodged)
            {
                if (activeHolsterSlot != _lastActiveHolsterSlot)
                {
                    _lastActiveHolsterSlot = activeHolsterSlot;
                    ForceReleaseLodgedWeapon(transitionToRechamber: false);
                }
                else if (worldChunks != null && _lodgedVoxelCoord.x != int.MinValue)
                {
                    uint lodgedRaw = Stage1PlayerMovementBridge.ReadWorldVoxelRaw(
                        worldChunks, _lodgedVoxelCoord.x, _lodgedVoxelCoord.y, _lodgedVoxelCoord.z);
                    if (!VoxelBitUtility.IsPhysicallySolid(lodgedRaw))
                    {
                        ForceReleaseLodgedWeapon(transitionToRechamber: false);
                    }
                }
            }

            if (IsWeaponLodged)
            {
                if (_needsLodgedTransformCapture)
                {
                    _lodgedWorldTipDir = weaponPivot.up.sqrMagnitude > 0.01f ? weaponPivot.up.normalized : Vector3.up;
                    float headOffsetMeters = ResolveWeaponOrToolHeadOffsetMeters(activeHolsterSlot);
                    _lodgedWorldHiltPos = _lodgedWorldAnchorPoint - _lodgedWorldTipDir * Mathf.Max(0.15f, headOffsetMeters - _lodgePenetrationDepth * 0.55f);
                    _lodgedWorldRot = weaponPivot.rotation;
                    _needsLodgedTransformCapture = false;
                }

                Vector3 pullOutSlide = -_lodgedWorldTipDir * (_lodgePenetrationDepth * _lodgePullProgress01);
                Vector3 strainJitter = _slashPhase == BallisticSlashPhase.PullingOut
                    ? new Vector3(
                        Mathf.Sin(_lodgeStrainPhase * 1.9f) * 0.008f,
                        Mathf.Cos(_lodgeStrainPhase * 2.4f) * 0.008f,
                        0f)
                    : Vector3.zero;
                weaponPivot.position = _lodgedWorldHiltPos + pullOutSlide + strainJitter;
                weaponPivot.rotation = _lodgedWorldRot;

                GetWeaponStats(ActiveWeaponArchetype, out _, out _, out float wLenLodged, out _);
                float effLenLodged = (activeHolsterSlot == 2 || activeHolsterSlot == 3)
                    ? ToolChopArcProfile.GetCalibration(activeHolsterSlot).LengthMeters
                    : (activeHolsterSlot == 1 ? (wLenLodged * 1.28f) : DefaultBladeLengthMeters);
                Vector3 lodgedHilt = weaponPivot.position;
                Vector3 lodgedDir = weaponPivot.up.normalized;
                for (int i = 0; i < BladeSamplePointCount; i++)
                {
                    Vector3 pt = lodgedHilt + lodgedDir * (effLenLodged * ((i + 1) * 0.20f));
                    _prevBladeWorldPoints[i] = pt;
                    _currBladeWorldPoints[i] = pt;
                }
                BladeLocalSwingSpeedMetersPerSec = 0f;
                TraceRecorder.RecordFrame(
                    Time.frameCount, Time.time, CurrentSwingId, activeHolsterSlot, (byte)_slashPhase, _slashProgress01,
                    _lastRawMouseX, _lastRawMouseY, _gestureAccumulator.LastAccumPathLength, _activeSwingPower01,
                    _currentBladeAnglesRad, _edgeRollRad, _slashDirUnit, 0f,
                    lodgedHilt, _currBladeWorldPoints[3], _currBladeWorldPoints[4], _lodgePullProgress01, Application.isPlaying);
                return;
            }

            UpdateAndResolveBladeWorldPoints(weaponPivot, playerCamera, worldChunks, activeHolsterSlot, isFirstPersonMode, baseLocalPos);
        }

        private void UpdateAndResolveBladeWorldPoints(
            Transform weaponPivot,
            UnityEngine.Camera? playerCamera,
            Dictionary<(int cx, int cz), uint[]>? worldChunks,
            int activeHolsterSlot,
            bool isFirstPersonMode,
            Vector3 baseLocalPos)
        {
            if (activeHolsterSlot != _lastActiveHolsterSlot)
            {
                _lastActiveHolsterSlot = activeHolsterSlot;
                HasPendingToolVoxelHit = false;
                _slashPhase = BallisticSlashPhase.IdleInGuard;
                _slashProgress01 = 0f;
                _lastToolVoxelHitSwingId = CurrentSwingId;
            }
            else if (_slashPhase != BallisticSlashPhase.ActiveFullArcSwing)
            {
                _slashProgress01 = 0f;
            }

            Vector3 hiltWorld = weaponPivot.position;
            Vector3 bladeDir = weaponPivot.up.normalized;
            Transform? localRef = playerCamera != null ? playerCamera.transform : weaponPivot.parent;
            float maxLocalSpeed = 0f;

            GetWeaponStats(ActiveWeaponArchetype, out _, out _, out float wLen, out _);
            float effectiveLen = (activeHolsterSlot == 2 || activeHolsterSlot == 3)
                ? ToolChopArcProfile.GetCalibration(activeHolsterSlot).LengthMeters
                : (activeHolsterSlot == 1
                    ? (IsHalfSwordActive ? MeleeBiomechanicsSolver.HalfSwordEffectiveReachMeters : (wLen * 1.28f))
                    : DefaultBladeLengthMeters);

            for (int i = 0; i < BladeSamplePointCount; i++)
            {
                float u = (i + 1) * 0.20f;
                Vector3 pt = hiltWorld + bladeDir * (effectiveLen * u);
                Vector3 localPt = localRef != null ? localRef.InverseTransformPoint(pt) : pt;
                if (!_bladePointsInitialized)
                {
                    _prevBladeWorldPoints[i] = pt; _currBladeWorldPoints[i] = pt;
                    _prevBladeLocalPoints[i] = localPt; _currBladeLocalPoints[i] = localPt;
                }
                else
                {
                    _prevBladeWorldPoints[i] = _currBladeWorldPoints[i]; _currBladeWorldPoints[i] = pt;
                    _prevBladeLocalPoints[i] = _currBladeLocalPoints[i]; _currBladeLocalPoints[i] = localPt;
                    float ptLocalSpeed = (localPt - _prevBladeLocalPoints[i]).magnitude / Mathf.Max(0.001f, _lastStepDt);
                    if (ptLocalSpeed > maxLocalSpeed) maxLocalSpeed = ptLocalSpeed;
                }
            }
            _bladePointsInitialized = true;
            BladeLocalSwingSpeedMetersPerSec = maxLocalSpeed;

            TraceRecorder.RecordFrame(
                Time.frameCount, Time.time, CurrentSwingId, activeHolsterSlot, (byte)_slashPhase, _slashProgress01,
                _lastRawMouseX, _lastRawMouseY, _gestureAccumulator.LastAccumPathLength, _activeSwingPower01,
                _currentBladeAnglesRad, _edgeRollRad, _slashDirUnit, BladeLocalSwingSpeedMetersPerSec,
                hiltWorld, _currBladeWorldPoints[3], _currBladeWorldPoints[4], _lodgePullProgress01, Application.isPlaying);

            if (worldChunks == null) return;

            float camPitchDownDeg = ResolveCameraPitchDownDegrees(playerCamera);
            bool isHeavyBlade = ActiveWeaponArchetype == CombatWeaponArchetype.Greatsword || _lastStepIsMismatched;

            if (_slashPhase == BallisticSlashPhase.ActiveFullArcSwing && _wallRecoilCooldown <= 0f)
            {
                if (activeHolsterSlot == 2 || activeHolsterSlot == 3)
                {
                    // FAZ C4: Balta ve Kazma için YALNIZCA baş (Head: i == 4 ve i == 3, u >= 0.80) noktaları
                    // ve kareler arası 4 alt-adımlı süpürme (sweep) ile temas tespiti yapılır; sap (i <= 2) teması sayılmaz!
                    if (_slashProgress01 >= 0.24f && CurrentSwingId > 0 && _lastToolVoxelHitSwingId != CurrentSwingId)
                    {
                        bool foundHeadHit = false;
                        for (int i = BladeSamplePointCount - 1; i >= 3 && !foundHeadHit; i--)
                        {
                            Vector3 prevPt = _prevBladeWorldPoints[i];
                            Vector3 currPt = _currBladeWorldPoints[i];
                            float uHit = (i + 1) * 0.20f;
                            for (int step = 1; step <= 4; step++)
                            {
                                Vector3 p = Vector3.Lerp(prevPt, currPt, step * 0.25f);
                                int wx = Mathf.FloorToInt(p.x), wy = Mathf.FloorToInt(p.y), wz = Mathf.FloorToInt(p.z);
                                uint raw = Stage1PlayerMovementBridge.ReadWorldVoxelRaw(worldChunks, wx, wy, wz);
                                if (!VoxelBitUtility.IsPhysicallySolid(raw)) continue;

                                float surfaceY = SampleExactVoxelSurfaceY(worldChunks, wx, wy, wz, raw, out bool isFloorOrSlope);
                                if (isFloorOrSlope && p.y > surfaceY) continue;

                                _lastToolVoxelHitSwingId = CurrentSwingId;
                                HasPendingToolVoxelHit = true;
                                PendingToolVoxelHitCoord = new Vector3Int(wx, wy, wz);
                                PendingToolVoxelHitPoint = p;
                                PendingToolHitNormalizedU = uHit;
                                PendingToolImpactPower = Mathf.Clamp(BladeLocalSwingSpeedMetersPerSec * 0.28f, 0.95f, 2.25f);
                                foundHeadHit = true;
                                break;
                            }
                        }
                    }
                    return;
                }

                for (int i = BladeSamplePointCount - 1; i >= 0; i--)
                {
                    Vector3 p = _currBladeWorldPoints[i];
                    int wx = Mathf.FloorToInt(p.x), wy = Mathf.FloorToInt(p.y), wz = Mathf.FloorToInt(p.z);
                    uint raw = Stage1PlayerMovementBridge.ReadWorldVoxelRaw(worldChunks, wx, wy, wz);
                    if (!VoxelBitUtility.IsPhysicallySolid(raw)) continue;

                    // Katman 1: Üst komşu (wy + 1) kontrolü ile Zemin/Yokuş vs. Dik Duvar ayrımı ve gerçek SDF yüzey yüksekliği
                    float surfaceY = SampleExactVoxelSurfaceY(worldChunks, wx, wy, wz, raw, out bool isFloorOrSlope);
                    if (isFloorOrSlope && p.y > surfaceY)
                    {
                        // Görsel SDF zemininin üstündeki hava boşluğu kesinlikle katı engel sayılmaz!
                        continue;
                    }

                    byte matId = VoxelBitUtility.GetMaterialId(raw);
                    float uHit = (i + 1) * 0.20f;

                    if (_isPlayerAirborne && i >= 3) continue;

                    // Katman 4: Silah Boyuna (Greatsword 5.6kg vs. Normal Kılıçlar) Göre Akıllı Zemin/Duvar Çarpma Kuralı
                    if (!isFloorOrSlope)
                    {
                        // Dik Duvar veya Sütun (wy + 1 dolu): Namlu gövdesi (i <= 3) çarptığında gerçek duvar sekmesi/saplanması çalışır.
                        if (i > 3) continue;
                    }
                    else
                    {
                        // Zemin veya Yokuş (isFloorOrSlope == true):
                        if (isHeavyBlade)
                        {
                            // Çok Büyük / Ağır Kılıç (Greatsword 5.6kg veya uyumsuz tek-el):
                            // Yokuş çıkarken veya karşıya/yatay/hafif eğimli vuruşlarda (camPitchDownDeg < 30° veya _slashProgress01 < 0.55)
                            // yere takılmaz; ancak aşağı doğru (camPitchDownDeg >= 32° ve _slashDirUnit.y < -0.45) ağır dikey darbe
                            // indirildiğinde savurmanın son fazında (_slashProgress01 >= 0.55) p.y < surfaceY - 0.06m ise yere çarpar!
                            bool heavyGroundSlam = !_isPlayerAirborne &&
                                                   camPitchDownDeg >= 32f &&
                                                   _slashDirUnit.y < -0.45f &&
                                                   _slashProgress01 >= 0.55f &&
                                                   p.y < (surfaceY - 0.06f);
                            if (!heavyGroundSlam) continue;
                        }
                        else
                        {
                            // Normal Kılıçlar (Rapier, Katana, Longsword):
                            // Normal yukarıdan-aşağı vuruşlarda ve yokuşlarda zemin teması teğetsel sıyrılır (vuruş kesilmez!).
                            // Yalnızca oyuncu kasıtlı olarak dik açıyla doğrudan yere bakıp (camPitchDownDeg >= 52°)
                            // iç namlu (i <= 2) ile p.y < surfaceY - 0.14m kadar yere gömülürse çarpar.
                            bool intentionalGroundStrike = !_isPlayerAirborne &&
                                                           camPitchDownDeg >= 52f &&
                                                           _slashDirUnit.y < -0.45f &&
                                                           i <= 2 &&
                                                           p.y < (surfaceY - 0.14f);
                            if (!intentionalGroundStrike) continue;
                        }
                    }

                    WeaponImpactCategory swordCat = ImpactResponseResolver.ClassifyWeaponOrTool(1, (int)ActiveWeaponArchetype);
                    MaterialImpactClass swordMatClass = ImpactResponseResolver.ClassifyVoxelMaterial(matId);
                    float swordEnergy = Mathf.Clamp(
                        (BladeLocalSwingSpeedMetersPerSec / 5.5f) * (isHeavyBlade ? 1.45f : 1.0f) * (_lastSlashWasPreChambered ? 1.25f : 1.0f),
                        0.85f,
                        2.25f);
                    float effSwordU = Mathf.Max(0.55f, uHit);
                    ImpactResolutionResult swordImpact = ImpactResponseResolver.Resolve(
                        swordCat,
                        swordMatClass,
                        effSwordU,
                        _edgeAlignment01,
                        swordEnergy,
                        hasRequiredToolTier: true,
                        targetBrokeOnHit: false);

                    if (swordImpact.Outcome == ImpactResponseOutcome.Lodge)
                    {
                        EnterLodgedState(
                            p,
                            new Vector3Int(wx, wy, wz),
                            matId,
                            swordImpact.PenetrationDepthMeters,
                            swordImpact.PullResistanceWork,
                            weaponPivot);
                    }
                    else
                    {
                        TriggerWallRicochetAndAbort(p, matId, swordImpact.BounceRestitution);
                        LastCombatActionText = isFloorOrSlope
                            ? $"💥 ZEMİN SEKMESİ (u={uHit:F2}) | Kılıç {Stage1MatterCrystalAndMiningController.GetMaterialDisplayName(matId)} zeminine çarpıp kıvılcımla sekti!"
                            : $"💥 DUVAR SEKMESİ (u={uHit:F2}) | Kılıç {Stage1MatterCrystalAndMiningController.GetMaterialDisplayName(matId)} bloğuna çarpıp kıvılcımla sekti!";
                    }
                    break;
                }
            }

            // Katman 3: Yokuş Çıkarken ve IdleInGuard Durumunda Sessiz Teğetsel Sıyırma (Silent Slope Skimming)
            bool anyWallPenetrating = false;
            bool anyFloorSkimming = false;
            LastFrameGroundSkimTriggered = false;
            LastFrameWallPushTriggered = false;
            float maxFloorLiftNeeded = 0f;
            Vector3 wallBlockCenterWorld = Vector3.zero;
            byte penetratingMatId = 0;

            for (int i = 0; i < BladeSamplePointCount; i++)
            {
                Vector3 p = _currBladeWorldPoints[i];
                int wx = Mathf.FloorToInt(p.x), wy = Mathf.FloorToInt(p.y), wz = Mathf.FloorToInt(p.z);
                uint raw = Stage1PlayerMovementBridge.ReadWorldVoxelRaw(worldChunks, wx, wy, wz);
                if (!VoxelBitUtility.IsPhysicallySolid(raw)) continue;
                if (_isPlayerAirborne && i >= 3) continue;

                float surfaceY = SampleExactVoxelSurfaceY(worldChunks, wx, wy, wz, raw, out bool isFloorOrSlope);
                if (isFloorOrSlope)
                {
                    if (p.y > surfaceY) continue;
                    anyFloorSkimming = true;
                    float depth = (surfaceY + 0.06f) - p.y;
                    if (depth > maxFloorLiftNeeded) maxFloorLiftNeeded = depth;
                    continue;
                }

                // Dik duvar/sütun (wy + 1 dolu): uç nokta (i == 4) hariç gövde girerse duvar itmesi uygula
                if (i <= 3)
                {
                    anyWallPenetrating = true;
                    wallBlockCenterWorld = new Vector3(wx + 0.5f, wy + 0.5f, wz + 0.5f);
                    penetratingMatId = VoxelBitUtility.GetMaterialId(raw);
                    break;
                }
            }

            if (anyFloorSkimming && !anyWallPenetrating)
            {
                LastFrameGroundSkimTriggered = true;
                // Sessiz Teğetsel Yokuş/Zemin Sıyırma: ASLA _hasPendingWallRicochet (kıvılcım/sekme) üretmez!
                // Kılıç ucunu yokuş eğimi boyunca yumuşakça yukarı kaldırır.
                float gentleLiftRad = Mathf.Clamp(maxFloorLiftNeeded * 0.55f, 0.04f, 0.32f);
                _currentBladeAnglesRad.y = Mathf.Clamp(
                    Mathf.MoveTowards(_currentBladeAnglesRad.y, Mathf.Max(_currentBladeAnglesRad.y, 0.18f), gentleLiftRad),
                    -0.65f, 1.25f);
                if (_slashPhase == BallisticSlashPhase.IdleInGuard)
                {
                    _guardAnglesRad.y = Mathf.Max(_guardAnglesRad.y, -0.18f);
                }

                float gx = _currentBladeAnglesRad.x, gy = _currentBladeAnglesRad.y;
                float armArcX = Mathf.Clamp(gx * 0.52f, -0.72f, 0.72f);
                float armArcY = Mathf.Clamp(gy * 0.44f + Mathf.Min(0.22f, maxFloorLiftNeeded * 0.45f), -0.22f, 0.62f);
                Vector3 skimmedTipDir = new Vector3(gx * 0.68f, Mathf.Clamp(gy * 0.88f + 0.22f, 0.05f, 0.96f), 0.72f).normalized;
                Quaternion skimmedRot = (activeHolsterSlot == 2 || activeHolsterSlot == 3)
                    ? ToolChopArcProfile.ComputeLockedRollToolRotation(
                        activeHolsterSlot,
                        new Vector2(gx, Mathf.Max(gy, 0.12f)),
                        _slashProgress01,
                        _slashPhase == BallisticSlashPhase.ActiveFullArcSwing,
                        _slashDirUnit.x)
                    : Quaternion.LookRotation(Vector3.forward, skimmedTipDir);
                if (isFirstPersonMode && playerCamera != null)
                {
                    weaponPivot.position = playerCamera.transform.TransformPoint(new Vector3(0.28f + armArcX, -0.22f + armArcY, 0.54f + _smoothedArmReachZ));
                    weaponPivot.rotation = playerCamera.transform.rotation * skimmedRot;
                }
                else
                {
                    weaponPivot.localPosition = baseLocalPos + new Vector3(armArcX * 0.90f, armArcY * 0.85f, _smoothedArmReachZ);
                    weaponPivot.localRotation = skimmedRot;
                }

                Vector3 newHilt = weaponPivot.position, newDir = weaponPivot.up.normalized;
                for (int i = 0; i < BladeSamplePointCount; i++)
                {
                    _currBladeWorldPoints[i] = newHilt + newDir * (effectiveLen * ((i + 1) * 0.20f));
                }
            }
            else if (anyWallPenetrating && localRef != null)
            {
                LastFrameWallPushTriggered = true;
                Vector3 localWallPos = localRef.InverseTransformPoint(wallBlockCenterWorld);
                float safeSideTargetX = localWallPos.x > 0.05f ? -0.26f : (localWallPos.x < -0.05f ? 0.26f : 0.14f);

                _thrustExtensionMeters = 0f;
                _smoothedArmReachZ = Mathf.MoveTowards(_smoothedArmReachZ, -0.24f, 0.16f);
                // Kritik Duzeltme: Duvar itmesinde kilic ASLA asagi/ters (-Y) itilmez; yumusakca gogus hizasinda dik toplanir!
                _currentBladeAnglesRad.x = Mathf.MoveTowards(_currentBladeAnglesRad.x, safeSideTargetX, 0.22f);
                _currentBladeAnglesRad.y = Mathf.MoveTowards(_currentBladeAnglesRad.y, Mathf.Max(0.76f, _currentBladeAnglesRad.y), 0.28f);
                _guardAnglesRad = Vector2.Lerp(_guardAnglesRad, _currentBladeAnglesRad, 0.55f);
                _angularVelocityRadPerSec *= 0.12f;

                // Katman 3: Aktif savurma (ActiveFullArcSwing) dışındaki durumlarda ASLA _hasPendingWallRicochet üretme!
                if (_slashPhase == BallisticSlashPhase.ActiveFullArcSwing &&
                    _wallRecoilCooldown <= 0f && maxLocalSpeed > 2.2f && activeHolsterSlot == 1)
                {
                    _hasPendingWallRicochet = true;
                    _pendingWallHitWorldPos = Vector3.Lerp(weaponPivot.position, wallBlockCenterWorld, 0.65f);
                    _pendingWallHitMaterialId = penetratingMatId;
                    _pendingWallImpactSpeedMps = maxLocalSpeed;
                    _wallRecoilCooldown = 0.25f;
                }

                float gx = _currentBladeAnglesRad.x, gy = _currentBladeAnglesRad.y;
                float armArcX = Mathf.Clamp(gx * 0.36f, -0.44f, 0.44f), armArcY = Mathf.Clamp(gy * 0.28f, -0.10f, 0.38f);
                float safeTipY = MeleeBiomechanicsSolver.ComputeSafeRetractedBladeTipY(gy * 0.78f + 0.36f);
                Vector3 retractedTipDir = new Vector3(gx * 0.38f, safeTipY, 0.24f).normalized;
                Quaternion safeRot = (activeHolsterSlot == 2 || activeHolsterSlot == 3)
                    ? ToolChopArcProfile.ComputeLockedRollToolRotation(
                        activeHolsterSlot,
                        new Vector2(gx, Mathf.Max(gy, 0.20f)),
                        _slashProgress01,
                        _slashPhase == BallisticSlashPhase.ActiveFullArcSwing,
                        _slashDirUnit.x)
                    : Quaternion.LookRotation(Vector3.forward, retractedTipDir);
                if (isFirstPersonMode && playerCamera != null)
                {
                    weaponPivot.position = playerCamera.transform.TransformPoint(new Vector3(0.22f + armArcX, -0.22f + armArcY, 0.36f + _smoothedArmReachZ));
                    weaponPivot.rotation = playerCamera.transform.rotation * safeRot;
                }
                else
                {
                    weaponPivot.localPosition = baseLocalPos + new Vector3(armArcX * 0.8f, armArcY * 0.8f, _smoothedArmReachZ);
                    weaponPivot.localRotation = safeRot;
                }

                Vector3 newHilt = weaponPivot.position, newDir = weaponPivot.up.normalized;
                for (int i = 0; i < BladeSamplePointCount; i++)
                {
                    _currBladeWorldPoints[i] = newHilt + newDir * (effectiveLen * ((i + 1) * 0.20f));
                }
            }

            if (!HasPendingToolVoxelHit &&
                _slashPhase == BallisticSlashPhase.ActiveFullArcSwing &&
                CurrentSwingId > 0 &&
                _lastToolVoxelHitSwingId != CurrentSwingId &&
                (activeHolsterSlot == 2 || activeHolsterSlot == 3) &&
                _slashProgress01 >= 0.42f && _slashProgress01 <= 0.78f && playerCamera != null)
            {
                Vector3 origin = playerCamera.transform.position, fwd = playerCamera.transform.forward;
                for (float d = 0.75f; d <= 2.65f; d += 0.22f)
                {
                    Vector3 probe = origin + fwd * d;
                    int wx = Mathf.FloorToInt(probe.x), wy = Mathf.FloorToInt(probe.y), wz = Mathf.FloorToInt(probe.z);
                    uint raw = Stage1PlayerMovementBridge.ReadWorldVoxelRaw(worldChunks, wx, wy, wz);
                    if (VoxelBitUtility.IsPhysicallySolid(raw))
                    {
                        _lastToolVoxelHitSwingId = CurrentSwingId;
                        HasPendingToolVoxelHit = true;
                        PendingToolVoxelHitCoord = new Vector3Int(wx, wy, wz);
                        PendingToolVoxelHitPoint = probe;
                        PendingToolHitNormalizedU = 0.80f;
                        PendingToolImpactPower = Mathf.Clamp(BladeLocalSwingSpeedMetersPerSec * 0.28f, 1.0f, 2.25f);
                        break;
                    }
                }
            }
        }
#endif
    }
}
