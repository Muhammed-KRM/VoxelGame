#if UNITY_5_3_OR_NEWER
#nullable enable
using System;
using System.Collections.Generic;
using Stratocraft.Core.Constants;
using Stratocraft.Core.Construction;
using Stratocraft.Core.Logging;
using Stratocraft.Inventory.Systems;
using Stratocraft.Physics.RigidTimber;
using Stratocraft.Voxel.Data;
using Stratocraft.Voxel.Jobs;
using Input = Stratocraft.Character.StratocraftDualInput;
using UnityEngine;
using SysVec3 = System.Numerics.Vector3;

namespace Stratocraft.Character
{
    public enum TimberBuildPreviewKind : byte
    {
        None = 0,
        RealLogFromCart = 1,
        LogArchCart = 2,
        WoodScaffolding = 3,
        ParbuckleRamp2To1 = 4,
        GinPoleHoist = 5,
        SawhorseBench = 6,
        StoneFireplace = 7,
        WoodBed = 8,
        HingedDoor = 9,
        WindowShutter = 10,
        StorageChest = 11,
        PlankCarpentry = 12,
        TableAndBench = 13,
        WallTorchSconce = 14,
        WattleWall = 15,
        MortarMixingTrough = 16,
        FirewoodDryingRack = 17,
        HearthPotAndDryingPole = 18,
        RainWaterBarrel = 19,
        PantryShelfAndJars = 20,
        WallToolAndWeaponRack = 21,
        WovenRugAndHideMat = 22,
        RootCellarTrapdoor = 23,
        OilTallowLamp = 24,
        StairRailingSegment = 25,
        MechanicalSawmill = 26,
        SimpleWoodenLadder = 27,
        FiredBrick = 28,
        AshlarBlock = 29,
        AdobeBrick = 30,
        MortarBucket = 31,
        FreshConcreteBucket = 32,
        GrobetonLevelingBucket = 33,
        RomanPozzolanaConcreteBucket = 34,
        HydraulicResonanceConcreteBucket = 35,
        TimberFormworkBoard = 36,
        SteelRebarBundle = 37,
        TimberWedgeShoringProp = 38,
        IronScrewJackProp = 39,
        SteelHBeamColumn = 40,
        SteelXBraceAndDeck = 41,
        SiteTarpaulinShed = 42,
        StrawShippingCrate = 43
    }

    /// <summary>
    /// Gercekci 1:1 3B Hayalet Onizleme + [T] Menusu Tek-Parca Insaat Paneli (Sifir gizli kisayol!).
    /// - Gercek kestigin agaci Kutuk El Arabasina yuklediginde baktigin yerde 1:1 kütük önizlemesi cikar:
    ///   [V] Dikey (Cukura Dik) / Yatay (Duvar-Kiris) | [R] 45° Dondur | [Sol Tik] Yerlestir!
    /// - [T] Insa Menusu acikken 6 santiye/ev-ici aracindan birine tiklayinca 1:1 3B onizleme acilir:
    ///   [R] Dondur | [Sol Tik] Kur | [Sag Tik / ESC] Iptal!
    /// </summary>
    public sealed class Stage1TimberPlacementPreviewController
    {
        private sealed class PinnedBlueprint
        {
            public TimberBuildPreviewKind Kind;
            public Vector3 Position;
            public float YawDeg;
            public GameObject? RootGo;
            public MeshRenderer? Renderer;
        }

        private readonly List<PinnedBlueprint> _pinnedBlueprints = new(16);
        private TimberBuildPreviewKind _activeKind = TimberBuildPreviewKind.None;
        private int _ignorePlaceUntilFrame;
        private bool _logVerticalMode = true;
        private bool _logAutoOrientMode = true;
        private int _plankCarpentryMode; // 0=Otomatik Fiziksel Yuzey, 1=Kat Merdiveni, 3=Tekil Serbest Tahta
        private float _plankTiltDeg;
        private Stage1RigidTimberBridge.AxeCarpentryToolMode _axeCarpentryMode = Stage1RigidTimberBridge.AxeCarpentryToolMode.TreeAndLooseChop;
        private int _axeManualSectorOffset;
        private bool _axePairBothPosts = true;
        private int _lastAimedAxePostIdx = -1;
        private bool _wasHoldingAxeLastFrame;
        private bool _isShowingRealLogOrPlankPreviewThisFrame;
        private GameObject? _axeCarpentryGhostGo;
        private float _previewYawDeg;
        private float _lastBuiltLen;
        private Vector3 _lastBuiltPlankSize;
        private TimberBuildPreviewKind _lastBuiltKind;
        private bool _lastBuiltVertical;

        private GameObject? _ghostGo;
        private Material? _ghostMat;
        private Material? _pinnedBlueprintMat;
        private Material? _pinnedBlueprintCompleteMat;
        private readonly List<FacetedVoxelTriangle> _meshScratch = new(256);

        public bool HasActiveToolPreview =>
            _activeKind != TimberBuildPreviewKind.None &&
            _activeKind != TimberBuildPreviewKind.RealLogFromCart &&
            _activeKind != TimberBuildPreviewKind.PlankCarpentry;
        public bool ConsumedKeyQThisFrame { get; private set; }
        public bool ConsumedKeyFThisFrame { get; private set; }
        public bool IsHoldingPlankAtTarget => _isHoldingPlankAtTarget;
        public bool IsLockingCameraForPlankNailMode { get; private set; }
        public bool IsConsumingScrollWheelThisFrame { get; private set; }
        public bool FreezePhysicsMode { get; set; }
        public WorldTargetDualHandIkSequencer? DualHandIkSequencer { get; set; }

        private bool _isHoldingPlankAtTarget;
        private bool _isHoldingPlankFastenedAlready;
        private Vector3 _heldPlankTargetPos;
        private Vector3 _heldPlankRayOrigin;
        private Vector3 _heldPlankRayDir;
        private int _heldPlankHitTimberIdx = -1;
        private float _heldPlankYawDeg;
        private float _heldPlankTiltDeg;
        private bool _heldPlankIsThatch;
        private float _heldPlankAvailLenM;
        private bool _heldPlankFromShoulder;
        private bool _heldPlankDagSnapped;
        private DagLayer _heldPlankDagLayer;
        private float _heldPlankAxialOffsetFrac;
        private float _heldPlankLateralOffsetFrac;
        private float _holdLmbDurationSec;
        private int _plankGripPresetIndex;
        private static readonly float[] s_GripPresetFractions = { 0f, -0.86f, 0.86f, -0.45f, 0.45f };
        private static readonly string[] s_GripPresetLabels = { "Orta", "Ön Uç (%14)", "Arka Uç (%14)", "Ön Çeyrek", "Arka Çeyrek" };
        private static readonly string[] s_ManualPinHudHints =
        {
            "🔨 HASSAS MOD (Kamera Kilitli): [F] Hızlı Oto-Çak | [Fare + Sağ Tık] Çivi Yeri Seç | [Tekerlek] Uca Kaydır | [ESC] İptal",
            "🎯 HASSAS ÇİVİ (1/4 Seçildi): [Sağ Tık] Çivi Ekle/Sil | [Tekerlek] Kaydır | [F veya Sol Tık Bırak] ÇAK! | [ESC] İptal",
            "🎯 HASSAS ÇİVİ (2/4 Seçildi): [Sağ Tık] Çivi Ekle/Sil | [Tekerlek] Kaydır | [F veya Sol Tık Bırak] ÇAK! | [ESC] İptal",
            "🎯 HASSAS ÇİVİ (3/4 Seçildi): [Sağ Tık] Çivi Ekle/Sil | [Tekerlek] Kaydır | [F veya Sol Tık Bırak] ÇAK! | [ESC] İptal",
            "🎯 HASSAS ÇİVİ (4/4 Seçildi): [Sağ Tık] Çivi Ekle/Sil | [Tekerlek] Kaydır | [F veya Sol Tık Bırak] ÇAK! | [ESC] İptal"
        };
        private string _lastRawPlankHudHint = string.Empty;
        private int _lastPlankHudGripIdx = -1;
        private bool _lastPlankHudDagSnapped;
        private DagLayer _lastPlankHudDagLayer;
        private string _cachedPlankHudHint = string.Empty;
        private readonly SupportContactPoint[] _manualPins = new SupportContactPoint[WorldTargetDualHandIkSequencer.MaxQueuedContacts];
        private int _manualPinCount;
        private Vector3 _lastRmbSweepPinWorld = new(99999f, 99999f, 99999f);
        private readonly SupportContactPoint[] _previewPinScratch = new SupportContactPoint[WorldTargetDualHandIkSequencer.MaxQueuedContacts];
        private readonly GameObject?[] _previewPinMarkerGos = new GameObject?[WorldTargetDualHandIkSequencer.MaxQueuedContacts];
        private readonly Material?[] _previewPinMarkerMats = new Material?[WorldTargetDualHandIkSequencer.MaxQueuedContacts];
        private GameObject? _manualCursorNailGo;
        private Material? _manualCursorNailMat;
        private GameObject? _gripPivotDotGo;
        private Material? _gripPivotDotMat;
        private readonly DualHandFasteningTarget[] _ikTargetScratch = new DualHandFasteningTarget[WorldTargetDualHandIkSequencer.MaxQueuedContacts];
        public bool IsConsumingKeyR =>
            HasActiveToolPreview ||
            _isShowingRealLogOrPlankPreviewThisFrame ||
            (_wasHoldingAxeLastFrame &&
             (_axeCarpentryMode == Stage1RigidTimberBridge.AxeCarpentryToolMode.VerticalWallGroove ||
              _axeCarpentryMode == Stage1RigidTimberBridge.AxeCarpentryToolMode.SideMortiseAndNotch));
        public int PinnedBlueprintCount => _pinnedBlueprints.Count;

        public Stage1RigidTimberBridge.AxeCarpentryToolMode ActiveAxeCarpentryMode => _axeCarpentryMode;
        public int ActiveAxeManualSectorOffset => _axeManualSectorOffset;
        public bool ActiveAxePairBothPosts => _axePairBothPosts;
        public float SavedCarpentryCutLengthM { get; private set; }
        public int PlankCarpentryMode => _plankCarpentryMode;
        public bool LogVerticalMode => _logVerticalMode;
        public bool LogAutoOrientMode => _logAutoOrientMode;
        public int CurrentPlankMode => _plankCarpentryMode;
        public Stage1RigidTimberBridge.AxeCarpentryToolMode CurrentAxeMode => _axeCarpentryMode;

        public void SetAxeModeDirect(Stage1RigidTimberBridge.AxeCarpentryToolMode mode)
        {
            _axeAutoAssistEnabled = false;
            _axeCarpentryMode = mode;
            _axeManualSectorOffset = 0;
        }

        public void SetPlankModeDirect(int mode)
        {
            _plankCarpentryMode = mode;
        }

        public void SetLogModeDirect(bool autoOrient, bool vertical)
        {
            _logAutoOrientMode = autoOrient;
            _logVerticalMode = vertical;
        }

        private bool _axeAutoAssistEnabled = true;
        private bool _hasManualMeasuredCut;
        private Stage1RigidTimberBridge.AxeCarpentryToolMode _lastAutoSwitchedMode;
        private GameObject? _guidedBeaconGo;
        private GameObject? _guidedLogGlowGo;
        private Material? _guidedGlowMat;
        private float _lastBeaconLenM;
        private float _lastBeaconThickM;
        private float _lastLogGlowLenM;
        private int _lastGuidedDagNodeId = -1;
        private DagLayer _lastGuidedDagLayer;
        private PlanElementKind _lastGuidedDagElemKind;
        private BuildingSchoolPlanKind _lastGuidedDagSchool = (BuildingSchoolPlanKind)255;
        private bool _lastGuidedDagIsSteel;
        private bool _lastGuidedDagToolMatch;
        private float _lastGuidedDagLenM = -1f;
        private string _cachedGuidedDagHint = string.Empty;

        // [R2-PREVIEW] Free-world school piece preview transition logger & 0-GC HUD cache
        private TimberBuildPreviewKind _lastLoggedFreePreviewKind = TimberBuildPreviewKind.None;
        private FreePlaceGhostState _lastLoggedFreePreviewState = (FreePlaceGhostState)255;
        private bool _lastLoggedFreePreviewHitValid;
        private TimberBuildPreviewKind _cachedFreeHudKind = TimberBuildPreviewKind.None;
        private FreePlaceGhostState _cachedFreeHudState = (FreePlaceGhostState)255;
        private int _cachedFreeHudSupportPct = -1;
        private int _cachedFreeHudYawDeg = int.MinValue;
        private string _cachedFreeHudReason = string.Empty;
        private string _cachedFreeHudText = string.Empty;
        private Color _lastGhostTintColor = new Color(-1f, -1f, -1f, -1f);

        public bool AxeAutoAssistEnabled => _axeAutoAssistEnabled;
        public void SetAxeAutoAssist(bool enabled) => _axeAutoAssistEnabled = enabled;

        public void SetSavedCarpentryCutLength(float lenM) => SavedCarpentryCutLengthM = Mathf.Clamp(lenM, 0f, 18.0f);
        public void ClearSavedCarpentryCutLength() => SavedCarpentryCutLengthM = 0f;

        public void Dispose()
        {
            if (_ghostGo != null)
            {
                UnityEngine.Object.Destroy(_ghostGo);
                _ghostGo = null;
            }
            if (_axeCarpentryGhostGo != null)
            {
                UnityEngine.Object.Destroy(_axeCarpentryGhostGo);
                _axeCarpentryGhostGo = null;
            }
            if (_guidedBeaconGo != null)
            {
                UnityEngine.Object.Destroy(_guidedBeaconGo);
                _guidedBeaconGo = null;
            }
            if (_guidedLogGlowGo != null)
            {
                UnityEngine.Object.Destroy(_guidedLogGlowGo);
                _guidedLogGlowGo = null;
            }
            if (_guidedGlowMat != null)
            {
                UnityEngine.Object.Destroy(_guidedGlowMat);
                _guidedGlowMat = null;
            }
            for (int i = 0; i < _pinnedBlueprints.Count; i++)
            {
                if (_pinnedBlueprints[i].RootGo != null)
                {
                    UnityEngine.Object.Destroy(_pinnedBlueprints[i].RootGo);
                }
            }
            _pinnedBlueprints.Clear();
            if (_ghostMat != null)
            {
                UnityEngine.Object.Destroy(_ghostMat);
                _ghostMat = null;
                _lastGhostTintColor = new Color(-1f, -1f, -1f, -1f);
            }
            if (_pinnedBlueprintMat != null)
            {
                UnityEngine.Object.Destroy(_pinnedBlueprintMat);
                _pinnedBlueprintMat = null;
            }
            if (_pinnedBlueprintCompleteMat != null)
            {
                UnityEngine.Object.Destroy(_pinnedBlueprintCompleteMat);
                _pinnedBlueprintCompleteMat = null;
            }
            for (int i = 0; i < _previewPinMarkerGos.Length; i++)
            {
                if (_previewPinMarkerGos[i] != null) UnityEngine.Object.Destroy(_previewPinMarkerGos[i]);
                _previewPinMarkerGos[i] = null;
                if (_previewPinMarkerMats[i] != null) UnityEngine.Object.Destroy(_previewPinMarkerMats[i]);
                _previewPinMarkerMats[i] = null;
            }
            if (_manualCursorNailGo != null) UnityEngine.Object.Destroy(_manualCursorNailGo);
            _manualCursorNailGo = null;
            if (_manualCursorNailMat != null) UnityEngine.Object.Destroy(_manualCursorNailMat);
            _manualCursorNailMat = null;
            if (_gripPivotDotGo != null) UnityEngine.Object.Destroy(_gripPivotDotGo);
            _gripPivotDotGo = null;
            if (_gripPivotDotMat != null) UnityEngine.Object.Destroy(_gripPivotDotMat);
            _gripPivotDotMat = null;
            _activeKind = TimberBuildPreviewKind.None;
            IsLockingCameraForPlankNailMode = false;
            IsConsumingScrollWheelThisFrame = false;
        }

        public bool TryFindAimedBlueprint(UnityEngine.Camera? cam, Transform playerTr, out int index, out string label)
        {
            index = -1;
            label = string.Empty;
            if (_pinnedBlueprints.Count == 0) return false;

            Vector3 origin = cam != null ? cam.transform.position : playerTr.position + Vector3.up * 1.5f;
            Vector3 dir = cam != null ? cam.transform.forward : playerTr.forward;
            float bestScore = float.MaxValue;

            for (int i = 0; i < _pinnedBlueprints.Count; i++)
            {
                Vector3 center = _pinnedBlueprints[i].Position + Vector3.up * 0.9f;
                Vector3 to = center - origin;
                float dist = to.magnitude;
                if (dist > 8.5f) continue;

                float dot = dist > 0.05f ? Vector3.Dot(dir, to / dist) : 1f;
                if (dist > 4.5f && dot < 0.72f) continue;
                if (dist > 2.8f && dot < 0.30f) continue;

                float score = dist * (1.25f - Mathf.Clamp01(dot));
                if (score < bestScore)
                {
                    bestScore = score;
                    index = i;
                    label = GetKindLabel(_pinnedBlueprints[i].Kind);
                }
            }
            return index >= 0;
        }

        public bool TryGetBlueprintKindAt(int index, out TimberBuildPreviewKind kind)
        {
            kind = TimberBuildPreviewKind.None;
            if (index < 0 || index >= _pinnedBlueprints.Count) return false;
            kind = _pinnedBlueprints[index].Kind;
            return true;
        }

        public bool RemoveBlueprintAt(int index, out string feedback)
        {
            feedback = string.Empty;
            if (index < 0 || index >= _pinnedBlueprints.Count) return false;
            PinnedBlueprint bp = _pinnedBlueprints[index];
            if (bp.RootGo != null) UnityEngine.Object.Destroy(bp.RootGo);
            string lbl = GetKindLabel(bp.Kind);
            _pinnedBlueprints.RemoveAt(index);
            feedback = $"🗑️ {lbl} proje izi (planı) kaldırıldı.";
            return true;
        }

        public bool ClearAllBlueprints(out string feedback)
        {
            int cnt = _pinnedBlueprints.Count;
            if (cnt == 0)
            {
                feedback = string.Empty;
                return false;
            }
            for (int i = 0; i < _pinnedBlueprints.Count; i++)
            {
                if (_pinnedBlueprints[i].RootGo != null) UnityEngine.Object.Destroy(_pinnedBlueprints[i].RootGo);
            }
            _pinnedBlueprints.Clear();
            feedback = $"🗑️ Tüm proje izleri ({cnt} adet) temizlendi.";
            return true;
        }

        private struct PendingHandAssembly
        {
            public bool Active;
            public TimberBuildPreviewKind Kind;
            public Vector3 Position;
            public float YawDeg;
            public float ElapsedSec;
            public float DurationSec;
            public int BlueprintIndex;
            public int[] MatchedLooseIndices;
            public int MatchedCount;
        }

        private PendingHandAssembly _assembly;
        public bool IsHandAssembling => _assembly.Active;
        public float HandAssemblyProgress01 => _assembly.Active && _assembly.DurationSec > 0.01f
            ? Mathf.Clamp01(_assembly.ElapsedSec / _assembly.DurationSec)
            : 0f;
        public string HandAssemblyLabel => _assembly.Active ? GetKindLabel(_assembly.Kind) : string.Empty;

        public bool TryRemoveAimedBlueprint(UnityEngine.Camera? cam, Transform playerTr, out string feedback)
        {
            feedback = string.Empty;
            if (!TryFindAimedBlueprint(cam, playerTr, out int idx, out _)) return false;
            return RemoveBlueprintAt(idx, out feedback);
        }

        private enum RequiredSlotMaterial : byte
        {
            Wood = 0,
            Fiber = 1,
            Stone = 2,
            Clay = 3,
            WoodenWheel = 4
        }

        private readonly struct BlueprintSlotSpec
        {
            public readonly string Label;
            public readonly Vector3 LocalOffset;
            public readonly Vector3 HalfSize;
            public readonly RequiredSlotMaterial Material;
            public readonly float ToleranceM;

            public BlueprintSlotSpec(string label, Vector3 localOffset, Vector3 halfSize, RequiredSlotMaterial material, float toleranceM = 0.95f)
            {
                Label = label;
                LocalOffset = localOffset;
                HalfSize = halfSize;
                Material = material;
                ToleranceM = toleranceM;
            }
        }

        private static readonly BlueprintSlotSpec[] LogArchCartSlots =
        {
            new("Sol Teker (Ahşap Teker)", new Vector3(-0.78f, 0.45f, 0.00f), new Vector3(0.09f, 0.44f, 0.44f), RequiredSlotMaterial.WoodenWheel, 0.95f),
            new("Sağ Teker (Ahşap Teker)", new Vector3(0.78f, 0.45f, 0.00f), new Vector3(0.09f, 0.44f, 0.44f), RequiredSlotMaterial.WoodenWheel, 0.95f),
            new("Dingil Odunu (Dal/Odun)", new Vector3(0.00f, 0.16f, 0.00f), new Vector3(0.74f, 0.10f, 0.10f), RequiredSlotMaterial.Wood, 0.95f),
            new("Çekme Kolu (Dal/Odun)", new Vector3(0.00f, 0.16f, 1.02f), new Vector3(0.10f, 0.10f, 0.92f), RequiredSlotMaterial.Wood, 1.05f),
            new("Merkez Bağlama Lifi", new Vector3(0.00f, 0.14f, 0.22f), new Vector3(0.18f, 0.12f, 0.18f), RequiredSlotMaterial.Fiber, 0.95f)
        };

        private static readonly BlueprintSlotSpec[] ScaffoldingSlots =
        {
            new("Sol-Ön Direk (Dal/Odun)", new Vector3(-0.85f, 0.48f, 0.85f), new Vector3(0.10f, 0.48f, 0.10f), RequiredSlotMaterial.Wood, 0.95f),
            new("Sağ-Ön Direk (Dal/Odun)", new Vector3(0.85f, 0.48f, 0.85f), new Vector3(0.10f, 0.48f, 0.10f), RequiredSlotMaterial.Wood, 0.95f),
            new("Sol-Arka Direk (Dal/Odun)", new Vector3(-0.85f, 0.48f, -0.85f), new Vector3(0.10f, 0.48f, 0.10f), RequiredSlotMaterial.Wood, 0.95f),
            new("Sağ-Arka Direk (Dal/Odun)", new Vector3(0.85f, 0.48f, -0.85f), new Vector3(0.10f, 0.48f, 0.10f), RequiredSlotMaterial.Wood, 0.95f)
        };

        private static readonly BlueprintSlotSpec[] ParbuckleRampSlots =
        {
            new("Sol Sırık (Dal/Odun)", new Vector3(-0.72f, 0.16f, 0.00f), new Vector3(0.11f, 0.11f, 1.15f), RequiredSlotMaterial.Wood, 1.05f),
            new("Sağ Sırık (Dal/Odun)", new Vector3(0.72f, 0.16f, 0.00f), new Vector3(0.11f, 0.11f, 1.15f), RequiredSlotMaterial.Wood, 1.05f),
            new("Üst Halat Lifi", new Vector3(0.00f, 0.15f, 0.95f), new Vector3(0.20f, 0.13f, 0.20f), RequiredSlotMaterial.Fiber, 1.00f)
        };

        private static readonly BlueprintSlotSpec[] GinPoleSlots =
        {
            new("Ana Direk (Dal/Odun)", new Vector3(0.00f, 0.55f, 0.00f), new Vector3(0.12f, 0.55f, 0.12f), RequiredSlotMaterial.Wood, 1.00f),
            new("Üst Bom (Dal/Odun)", new Vector3(0.00f, 0.16f, 1.05f), new Vector3(0.11f, 0.11f, 0.95f), RequiredSlotMaterial.Wood, 1.05f),
            new("Sol Gergi Lifi", new Vector3(-0.92f, 0.14f, -0.35f), new Vector3(0.18f, 0.12f, 0.18f), RequiredSlotMaterial.Fiber, 1.00f),
            new("Sağ Gergi Lifi", new Vector3(0.92f, 0.14f, -0.35f), new Vector3(0.18f, 0.12f, 0.18f), RequiredSlotMaterial.Fiber, 1.00f)
        };

        private static readonly BlueprintSlotSpec[] SawhorseSlots =
        {
            new("Sol Ayak/Kiriş (Dal/Odun)", new Vector3(-0.68f, 0.16f, 0.00f), new Vector3(0.11f, 0.11f, 0.85f), RequiredSlotMaterial.Wood, 1.00f),
            new("Sağ Ayak/Kiriş (Dal/Odun)", new Vector3(0.68f, 0.16f, 0.00f), new Vector3(0.11f, 0.11f, 0.85f), RequiredSlotMaterial.Wood, 1.00f)
        };

        private static readonly BlueprintSlotSpec[] FireplaceSlots =
        {
            new("Sol Ocak Taşı", new Vector3(-0.68f, 0.20f, 0.00f), new Vector3(0.22f, 0.20f, 0.35f), RequiredSlotMaterial.Stone, 0.90f),
            new("Sağ Ocak Taşı", new Vector3(0.68f, 0.20f, 0.00f), new Vector3(0.22f, 0.20f, 0.35f), RequiredSlotMaterial.Stone, 0.90f),
            new("Arka Ocak Taşı", new Vector3(0.00f, 0.20f, -0.58f), new Vector3(0.42f, 0.20f, 0.22f), RequiredSlotMaterial.Stone, 0.90f),
            new("Baca Temel Taşı", new Vector3(0.00f, 0.56f, -0.50f), new Vector3(0.32f, 0.18f, 0.22f), RequiredSlotMaterial.Stone, 0.95f),
            new("Harç Kili (Merkez)", new Vector3(0.00f, 0.15f, 0.12f), new Vector3(0.22f, 0.14f, 0.22f), RequiredSlotMaterial.Clay, 0.95f)
        };

        private static readonly BlueprintSlotSpec[] WoodBedSlots =
        {
            new("Sol Yatak Çerçevesi (Dal/Odun)", new Vector3(-0.48f, 0.16f, 0.00f), new Vector3(0.10f, 0.10f, 0.95f), RequiredSlotMaterial.Wood, 0.95f),
            new("Sağ Yatak Çerçevesi (Dal/Odun)", new Vector3(0.48f, 0.16f, 0.00f), new Vector3(0.10f, 0.10f, 0.95f), RequiredSlotMaterial.Wood, 0.95f),
            new("Baş Döşeği (Yaprak/Lif)", new Vector3(0.00f, 0.18f, 0.45f), new Vector3(0.32f, 0.12f, 0.32f), RequiredSlotMaterial.Fiber, 0.95f),
            new("Ayak Döşeği (Yaprak/Lif)", new Vector3(0.00f, 0.18f, -0.45f), new Vector3(0.32f, 0.12f, 0.32f), RequiredSlotMaterial.Fiber, 0.95f)
        };

        private static readonly BlueprintSlotSpec[] HingedDoorSlots =
        {
            new("Sol Kapı Kanadı (Odun/Kalas)", new Vector3(0.35f, 0.16f, 0.00f), new Vector3(0.14f, 0.10f, 0.85f), RequiredSlotMaterial.Wood, 0.95f),
            new("Orta Kapı Kanadı (Odun/Kalas)", new Vector3(0.95f, 0.16f, 0.00f), new Vector3(0.14f, 0.10f, 0.85f), RequiredSlotMaterial.Wood, 0.95f),
            new("Sağ Kapı Kanadı (Odun/Kalas)", new Vector3(1.55f, 0.16f, 0.00f), new Vector3(0.14f, 0.10f, 0.85f), RequiredSlotMaterial.Wood, 0.95f),
            new("Menteşe Bağı (Lif)", new Vector3(0.08f, 0.15f, 0.00f), new Vector3(0.16f, 0.12f, 0.16f), RequiredSlotMaterial.Fiber, 0.95f)
        };

        private static readonly BlueprintSlotSpec[] WindowShutterSlots =
        {
            new("Sol Kepenk Kanadı (Odun/Kalas)", new Vector3(0.42f, 0.16f, 0.00f), new Vector3(0.14f, 0.10f, 0.50f), RequiredSlotMaterial.Wood, 0.95f),
            new("Sağ Kepenk Kanadı (Odun/Kalas)", new Vector3(1.25f, 0.16f, 0.00f), new Vector3(0.14f, 0.10f, 0.50f), RequiredSlotMaterial.Wood, 0.95f),
            new("Kepenk Bağı (Lif)", new Vector3(0.08f, 0.15f, 0.00f), new Vector3(0.15f, 0.11f, 0.15f), RequiredSlotMaterial.Fiber, 0.95f)
        };

        private static readonly BlueprintSlotSpec[] StorageChestSlots =
        {
            new("Sol Sandık Yanı (Odun/Kalas)", new Vector3(-0.42f, 0.16f, 0.00f), new Vector3(0.10f, 0.14f, 0.30f), RequiredSlotMaterial.Wood, 0.90f),
            new("Sağ Sandık Yanı (Odun/Kalas)", new Vector3(0.42f, 0.16f, 0.00f), new Vector3(0.10f, 0.14f, 0.30f), RequiredSlotMaterial.Wood, 0.90f),
            new("Üst Kapak (Odun/Kalas)", new Vector3(0.00f, 0.32f, 0.00f), new Vector3(0.38f, 0.08f, 0.28f), RequiredSlotMaterial.Wood, 0.90f),
            new("Kapak Menteşe Lifi", new Vector3(0.00f, 0.16f, -0.25f), new Vector3(0.15f, 0.11f, 0.15f), RequiredSlotMaterial.Fiber, 0.90f)
        };

        private static readonly BlueprintSlotSpec[] TableAndBenchSlots =
        {
            new("Masa Tablası (Kalas/Odun)", new Vector3(0.00f, 0.75f, 0.00f), new Vector3(0.85f, 0.08f, 0.45f), RequiredSlotMaterial.Wood, 0.95f),
            new("Ön Bank (Kalas/Odun)", new Vector3(0.00f, 0.42f, -0.72f), new Vector3(0.75f, 0.08f, 0.20f), RequiredSlotMaterial.Wood, 0.95f),
            new("Arka Bank (Kalas/Odun)", new Vector3(0.00f, 0.42f, 0.72f), new Vector3(0.75f, 0.08f, 0.20f), RequiredSlotMaterial.Wood, 0.95f)
        };

        private static readonly BlueprintSlotSpec[] WallTorchSlots =
        {
            new("Meşale Gövdesi (Dal + Lif)", new Vector3(0.00f, 0.05f, 0.00f), new Vector3(0.10f, 0.32f, 0.10f), RequiredSlotMaterial.Wood, 0.85f)
        };

        private static BlueprintSlotSpec[] GetSlotsForKind(TimberBuildPreviewKind kind) => kind switch
        {
            TimberBuildPreviewKind.LogArchCart => LogArchCartSlots,
            TimberBuildPreviewKind.WoodScaffolding => ScaffoldingSlots,
            TimberBuildPreviewKind.ParbuckleRamp2To1 => ParbuckleRampSlots,
            TimberBuildPreviewKind.GinPoleHoist => GinPoleSlots,
            TimberBuildPreviewKind.SawhorseBench => SawhorseSlots,
            TimberBuildPreviewKind.StoneFireplace => FireplaceSlots,
            TimberBuildPreviewKind.WoodBed => WoodBedSlots,
            TimberBuildPreviewKind.HingedDoor => HingedDoorSlots,
            TimberBuildPreviewKind.WindowShutter => WindowShutterSlots,
            TimberBuildPreviewKind.StorageChest => StorageChestSlots,
            TimberBuildPreviewKind.TableAndBench => TableAndBenchSlots,
            TimberBuildPreviewKind.WallTorchSconce => WallTorchSlots,
            _ => Array.Empty<BlueprintSlotSpec>()
        };

        private static bool MatchesSlotMaterial(LooseBuildPartKind partKind, RequiredSlotMaterial req) => req switch
        {
            RequiredSlotMaterial.WoodenWheel => partKind == LooseBuildPartKind.WoodenWheel,
            RequiredSlotMaterial.Wood => partKind == LooseBuildPartKind.Stick || partKind == LooseBuildPartKind.SplitFirewood || (byte)partKind >= 16,
            RequiredSlotMaterial.Fiber => partKind == LooseBuildPartKind.PlantFiber || partKind == LooseBuildPartKind.LeafPile,
            RequiredSlotMaterial.Stone => partKind == LooseBuildPartKind.RoughStoneChunk,
            RequiredSlotMaterial.Clay => partKind == LooseBuildPartKind.ClayLump || partKind == LooseBuildPartKind.LooseDirtClod,
            _ => false
        };

        private readonly bool[] _slotFilledScratch = new bool[8];
        private readonly int[] _slotMatchedIdxScratch = new int[8];

        private int EvaluateSpatialSlots(
            TimberBuildPreviewKind kind,
            Vector3 bpPos,
            float bpYawDeg,
            ReadOnlySpan<LoosePartPoint> cloud,
            bool[] filledOut,
            int[] matchedPartIndicesOut)
        {
            BlueprintSlotSpec[] slots = GetSlotsForKind(kind);
            Quaternion rot = Quaternion.Euler(0f, bpYawDeg, 0f);
            int filledCount = 0;

            for (int s = 0; s < slots.Length; s++)
            {
                filledOut[s] = false;
                matchedPartIndicesOut[s] = -1;
                Vector3 slotWorld = bpPos + rot * slots[s].LocalOffset;
                float tolSq = slots[s].ToleranceM * slots[s].ToleranceM;
                int bestIdx = -1;
                float bestDistSq = tolSq;

                for (int i = 0; i < cloud.Length; i++)
                {
                    ref readonly LoosePartPoint pt = ref cloud[i];
                    if (pt.BoundStationId != 0u) continue;
                    if (!MatchesSlotMaterial(pt.Kind, slots[s].Material)) continue;

                    // Ayni fiziksel parca iki farkli yuvaya sayilamaz!
                    bool alreadyUsed = false;
                    for (int prev = 0; prev < s; prev++)
                    {
                        if (matchedPartIndicesOut[prev] == i) { alreadyUsed = true; break; }
                    }
                    if (alreadyUsed) continue;

                    float dx = pt.Position.X - slotWorld.x;
                    float dz = pt.Position.Z - slotWorld.z;
                    float dSq = dx * dx + dz * dz;
                    if (dSq <= bestDistSq)
                    {
                        bestDistSq = dSq;
                        bestIdx = i;
                    }
                }

                if (bestIdx >= 0)
                {
                    filledOut[s] = true;
                    matchedPartIndicesOut[s] = bestIdx;
                    filledCount++;
                }
            }
            return filledCount;
        }

        /// <summary>
        /// Gercekci "Yere Materyal Yuvalarina Diz -> [T] Sag Tikla / Dogrula -> El Animasyonuyla Insa Et" dogrulayicisi.
        /// Her parcanin (orn. Sol Teker, Sag Teker, Dingil Odunu, Cekme Kolu, Merkez Lif) yaklasik dogru yuvada olmasini sart kosar!
        /// </summary>
        public bool TryValidateGroundClusterAndStartAssembly(
            TimberBuildPreviewKind kind,
            UnityEngine.Camera? cam,
            Transform playerTr,
            WorldLooseBuildSystem looseBuildSystem,
            out string feedback)
        {
            feedback = string.Empty;
            if (_assembly.Active)
            {
                feedback = $"🛠️ Zaten {GetKindLabel(_assembly.Kind)} ellerle monte ediliyor...";
                return false;
            }

            int bpIdx = -1;
            Vector3 center = playerTr.position + (cam != null ? new Vector3(cam.transform.forward.x, 0f, cam.transform.forward.z).normalized : playerTr.forward) * 2.8f;
            float yawDeg = Mathf.Round((cam != null ? cam.transform.eulerAngles.y : playerTr.eulerAngles.y) / 45f) * 45f;
            if (TryFindAimedBlueprint(cam, playerTr, out int aimedIdx, out _))
            {
                PinnedBlueprint bp = _pinnedBlueprints[aimedIdx];
                if (bp.Kind == kind)
                {
                    bpIdx = aimedIdx;
                    center = bp.Position;
                    yawDeg = bp.YawDeg;
                }
            }
            if (bpIdx < 0)
            {
                float bestSq = 6.5f * 6.5f;
                for (int i = 0; i < _pinnedBlueprints.Count; i++)
                {
                    PinnedBlueprint bp = _pinnedBlueprints[i];
                    if (bp.Kind != kind) continue;
                    float dSq = (bp.Position - playerTr.position).sqrMagnitude;
                    if (dSq < bestSq)
                    {
                        bestSq = dSq;
                        bpIdx = i;
                        center = bp.Position;
                        yawDeg = bp.YawDeg;
                    }
                }
            }

            BlueprintSlotSpec[] slots = GetSlotsForKind(kind);
            ReadOnlySpan<LoosePartPoint> cloud = looseBuildSystem.SnapshotPointCloud();
            int filledCount = EvaluateSpatialSlots(kind, center, yawDeg, cloud, _slotFilledScratch, _slotMatchedIdxScratch);

            if (filledCount < slots.Length)
            {
                string missing = string.Empty;
                bool missingWheel = false;
                for (int s = 0; s < slots.Length; s++)
                {
                    if (!_slotFilledScratch[s])
                    {
                        missing += (missing.Length > 0 ? ", " : "") + slots[s].Label;
                        if (slots[s].Material == RequiredSlotMaterial.WoodenWheel) missingWheel = true;
                    }
                }
                string wheelTip = missingWheel ? " (İpucu: Ahşap Tekerleği [I] Bez Örtüde odun+dal ile üretebilirsin!)" : string.Empty;
                feedback = $"⚠️ Dizilim eksik/yanlış yerde ({filledCount}/{slots.Length})! Eksik yuvalar: {missing}{wheelTip}";
                return false;
            }

            int[] matched = new int[slots.Length];
            for (int s = 0; s < slots.Length; s++) matched[s] = _slotMatchedIdxScratch[s];

            _assembly = new PendingHandAssembly
            {
                Active = true,
                Kind = kind,
                Position = center,
                YawDeg = yawDeg,
                ElapsedSec = 0f,
                DurationSec = 1.6f,
                BlueprintIndex = bpIdx,
                MatchedLooseIndices = matched,
                MatchedCount = slots.Length
            };

            feedback = $"🛠️ Tüm yuvalar doğru dizildi ({slots.Length}/{slots.Length})! Elleriyle {GetKindLabel(kind)} monte ediliyor...";
            return true;
        }

        public bool StepHandAssembly(
            float dt,
            WorldLooseBuildSystem looseBuildSystem,
            Stage1LogArchCartController logCartCtrl,
            Stage1TimberSiteRigController siteRigCtrl,
            Stage1TimberInteriorController interiorCtrl,
            Stage1RigidTimberBridge rigidTimberBridge,
            Stage1HolsterAndBackpackController holsterCtrl,
            Dictionary<(int cx, int cz), uint[]>? worldChunks,
            Material? sharedVoxelMat,
            out string completedFeedback)
        {
            completedFeedback = string.Empty;
            if (!_assembly.Active) return false;

            _assembly.ElapsedSec += dt;
            if (_assembly.ElapsedSec < _assembly.DurationSec)
            {
                // 1.6 sn montaj sirasinda kilavuzun zeminde hafifce titreyip yukselerek kurulum animasyonu vermesi
                if (_assembly.BlueprintIndex >= 0 && _assembly.BlueprintIndex < _pinnedBlueprints.Count)
                {
                    GameObject? bpGo = _pinnedBlueprints[_assembly.BlueprintIndex].RootGo;
                    if (bpGo != null)
                    {
                        float p01 = Mathf.Clamp01(_assembly.ElapsedSec / Mathf.Max(0.01f, _assembly.DurationSec));
                        float pulse = 1.0f + 0.04f * Mathf.Sin(p01 * Mathf.PI * 10f);
                        bpGo.transform.localScale = new Vector3(pulse, Mathf.Lerp(0.35f, 1.05f, p01), pulse);
                    }
                }
                return false;
            }

            TimberBuildPreviewKind kind = _assembly.Kind;
            Vector3 pos = _assembly.Position;
            float yaw = _assembly.YawDeg;
            int bpIdx = _assembly.BlueprintIndex;
            int[]? matched = _assembly.MatchedLooseIndices;
            int matchCnt = _assembly.MatchedCount;
            _assembly = default;

            if (matched == null || matchCnt <= 0)
            {
                completedFeedback = "⚠️ Fiziksel malzeme kümesi doğrulanamadı; montaj iptal edildi!";
                return false;
            }

            // Yerdeki fiziksel parcalari (dal/teker/lif/tas/kil) GERCEKTEN tuketip yok et!
            looseBuildSystem.ConsumeAndDestroyLooseParts(new ReadOnlySpan<int>(matched, 0, matchCnt));

            // Varsa gorsel kilavuz planini kaldir
            if (bpIdx >= 0 && bpIdx < _pinnedBlueprints.Count)
            {
                if (_pinnedBlueprints[bpIdx].RootGo != null) UnityEngine.Object.Destroy(_pinnedBlueprints[bpIdx].RootGo);
                _pinnedBlueprints.RemoveAt(bpIdx);
            }

            bool allowPlacement = holsterCtrl.IsCreativeMode;
            switch (kind)
            {
                case TimberBuildPreviewKind.LogArchCart:
                    logCartCtrl.SpawnLogArchCart(pos, yaw, sharedVoxelMat, worldChunks, out completedFeedback);
                    break;
                case TimberBuildPreviewKind.WoodScaffolding:
                    siteRigCtrl.TryBuildSiteRig(TimberSiteRigKind.WoodScaffolding, pos, yaw, allowPlacement, holsterCtrl, sharedVoxelMat, out completedFeedback, materialsAlreadyConsumed: true);
                    break;
                case TimberBuildPreviewKind.ParbuckleRamp2To1:
                    siteRigCtrl.TryBuildSiteRig(TimberSiteRigKind.ParbuckleRamp2To1, pos, yaw, allowPlacement, holsterCtrl, sharedVoxelMat, out completedFeedback, materialsAlreadyConsumed: true);
                    break;
                case TimberBuildPreviewKind.GinPoleHoist:
                    siteRigCtrl.TryBuildSiteRig(TimberSiteRigKind.GinPoleHoist, pos, yaw, allowPlacement, holsterCtrl, sharedVoxelMat, out completedFeedback, materialsAlreadyConsumed: true);
                    break;
                case TimberBuildPreviewKind.SawhorseBench:
                    interiorCtrl.TryPlaceInteriorFixture(InteriorFixtureKind.SawhorseBench, pos, yaw, allowPlacement, holsterCtrl, sharedVoxelMat, out completedFeedback, rigidTimberBridge);
                    break;
                default:
                    if (TryMapPreviewToFixtureKind(kind, out InteriorFixtureKind extraFx))
                    {
                        interiorCtrl.TryPlaceInteriorFixture(extraFx, pos, yaw, allowPlacement, holsterCtrl, sharedVoxelMat, out completedFeedback, rigidTimberBridge);
                    }
                    break;
            }
            return true;
        }

        private static bool TryMapPreviewToFixtureKind(TimberBuildPreviewKind kind, out InteriorFixtureKind fx)
        {
            switch (kind)
            {
                case TimberBuildPreviewKind.SawhorseBench: fx = InteriorFixtureKind.SawhorseBench; return true;
                case TimberBuildPreviewKind.StoneFireplace: fx = InteriorFixtureKind.StoneFireplaceWithChimney; return true;
                case TimberBuildPreviewKind.WoodBed: fx = InteriorFixtureKind.WoodBed; return true;
                case TimberBuildPreviewKind.HingedDoor: fx = InteriorFixtureKind.HingedDoor; return true;
                case TimberBuildPreviewKind.WindowShutter: fx = InteriorFixtureKind.WindowShutter; return true;
                case TimberBuildPreviewKind.StorageChest: fx = InteriorFixtureKind.StorageChest; return true;
                case TimberBuildPreviewKind.TableAndBench: fx = InteriorFixtureKind.TableAndBench; return true;
                case TimberBuildPreviewKind.WallTorchSconce: fx = InteriorFixtureKind.WallTorchSconce; return true;
                case TimberBuildPreviewKind.MortarMixingTrough: fx = InteriorFixtureKind.MortarMixingTrough; return true;
                case TimberBuildPreviewKind.FirewoodDryingRack: fx = InteriorFixtureKind.FirewoodDryingRack; return true;
                case TimberBuildPreviewKind.HearthPotAndDryingPole: fx = InteriorFixtureKind.HearthPotAndDryingPole; return true;
                case TimberBuildPreviewKind.RainWaterBarrel: fx = InteriorFixtureKind.RainWaterBarrel; return true;
                case TimberBuildPreviewKind.PantryShelfAndJars: fx = InteriorFixtureKind.PantryShelfAndJars; return true;
                case TimberBuildPreviewKind.WallToolAndWeaponRack: fx = InteriorFixtureKind.WallToolAndWeaponRack; return true;
                case TimberBuildPreviewKind.WovenRugAndHideMat: fx = InteriorFixtureKind.WovenRugAndHideMat; return true;
                case TimberBuildPreviewKind.RootCellarTrapdoor: fx = InteriorFixtureKind.RootCellarTrapdoor; return true;
                case TimberBuildPreviewKind.OilTallowLamp: fx = InteriorFixtureKind.OilTallowLamp; return true;
                case TimberBuildPreviewKind.StairRailingSegment: fx = InteriorFixtureKind.StairRailingSegment; return true;
                case TimberBuildPreviewKind.MechanicalSawmill: fx = InteriorFixtureKind.MechanicalSawmill; return true;
                default: fx = default; return false;
            }
        }

        private static void GetRequiredGroundMaterials(TimberBuildPreviewKind kind, out int wood, out int fiber, out int stone)
        {
            wood = 0; fiber = 0; stone = 0;
            switch (kind)
            {
                case TimberBuildPreviewKind.LogArchCart: wood = 2; fiber = 1; break;
                case TimberBuildPreviewKind.WoodScaffolding: wood = 4; break;
                case TimberBuildPreviewKind.ParbuckleRamp2To1: wood = 2; fiber = 1; break;
                case TimberBuildPreviewKind.GinPoleHoist: wood = 2; fiber = 2; break;
                case TimberBuildPreviewKind.SawhorseBench: wood = 2; break;
                case TimberBuildPreviewKind.StoneFireplace: stone = 4; break;
            }
        }

        private static string BuildRequirementText(int wood, int fiber, int stone)
        {
            string s = string.Empty;
            if (wood > 0) s += $"{wood}x Dal/Odun";
            if (fiber > 0) s += (s.Length > 0 ? " + " : "") + $"{fiber}x Bitki Lifi";
            if (stone > 0) s += (s.Length > 0 ? " + " : "") + $"{stone}x Taş";
            return s;
        }

        public void CancelPreview()
        {
            _activeKind = TimberBuildPreviewKind.None;
            _isHoldingPlankAtTarget = false;
            _isHoldingPlankFastenedAlready = false;
            _manualPinCount = 0;
            _holdLmbDurationSec = 0f;
            IsLockingCameraForPlankNailMode = false;
            IsConsumingScrollWheelThisFrame = false;
            HidePlankNailHelperVisuals();
            if (_ghostGo != null) _ghostGo.SetActive(false);
        }

        private static Vector3 ToU3(SysVec3 v) => new(v.X, v.Y, v.Z);

        private Material CreateTranslucentHelperMaterial(Color col)
        {
            Shader? sh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            Material mat = new Material(sh);
            mat.color = col;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", col);
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
            if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 0f);
            if (mat.HasProperty("_SrcBlend")) mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            if (mat.HasProperty("_DstBlend")) mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            if (mat.HasProperty("_ZWrite")) mat.SetInt("_ZWrite", 0);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = 3260;
            return mat;
        }

        private void EnsurePlankNailHelperVisuals()
        {
            for (int i = 0; i < _previewPinMarkerGos.Length; i++)
            {
                if (_previewPinMarkerGos[i] == null)
                {
                    GameObject pin = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    pin.name = $"PlankPreviewPinDot_{i}";
                    Collider col = pin.GetComponent<Collider>();
                    if (col != null) UnityEngine.Object.Destroy(col);
                    pin.transform.localScale = new Vector3(0.032f, 0.020f, 0.032f);
                    Material mat = CreateTranslucentHelperMaterial(new Color(0.15f, 1.0f, 0.42f, 0.92f));
                    MeshRenderer mr = pin.GetComponent<MeshRenderer>();
                    mr.sharedMaterial = mat;
                    mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    mr.receiveShadows = false;
                    pin.SetActive(false);
                    _previewPinMarkerGos[i] = pin;
                    _previewPinMarkerMats[i] = mat;
                }
            }

            if (_manualCursorNailGo == null)
            {
                GameObject cur = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                cur.name = "PlankManualNailCursor";
                Collider col = cur.GetComponent<Collider>();
                if (col != null) UnityEngine.Object.Destroy(col);
                cur.transform.localScale = new Vector3(0.038f, 0.036f, 0.038f);
                _manualCursorNailMat = CreateTranslucentHelperMaterial(new Color(0.18f, 1.0f, 0.46f, 0.95f));
                MeshRenderer mr = cur.GetComponent<MeshRenderer>();
                mr.sharedMaterial = _manualCursorNailMat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
                cur.SetActive(false);
                _manualCursorNailGo = cur;
            }

            if (_gripPivotDotGo == null)
            {
                GameObject piv = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                piv.name = "PlankGripPivotMarker";
                Collider col = piv.GetComponent<Collider>();
                if (col != null) UnityEngine.Object.Destroy(col);
                piv.transform.localScale = new Vector3(0.046f, 0.046f, 0.046f);
                _gripPivotDotMat = CreateTranslucentHelperMaterial(new Color(1.0f, 0.84f, 0.22f, 0.92f));
                MeshRenderer mr = piv.GetComponent<MeshRenderer>();
                mr.sharedMaterial = _gripPivotDotMat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
                piv.SetActive(false);
                _gripPivotDotGo = piv;
            }
        }

        private void HidePlankNailHelperVisuals()
        {
            for (int i = 0; i < _previewPinMarkerGos.Length; i++)
            {
                if (_previewPinMarkerGos[i] != null) _previewPinMarkerGos[i]!.SetActive(false);
            }
            if (_manualCursorNailGo != null) _manualCursorNailGo.SetActive(false);
            if (_gripPivotDotGo != null) _gripPivotDotGo.SetActive(false);
        }

        private static void SetHelperMarkerState(
            GameObject? go,
            Material? mat,
            Vector3 worldPos,
            Vector3 normal,
            Color col,
            bool active)
        {
            if (go == null) return;
            if (!active)
            {
                if (go.activeSelf) go.SetActive(false);
                return;
            }
            if (!go.activeSelf) go.SetActive(true);
            Vector3 n = normal.sqrMagnitude > 1e-4f ? normal.normalized : Vector3.up;
            go.transform.position = worldPos + n * 0.016f;
            go.transform.rotation = Quaternion.FromToRotation(Vector3.up, n);
            if (mat != null)
            {
                mat.color = col;
                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", col);
            }
        }

        private static void QueryPlayerFastenerAndToolAvailability(
            Stage1HolsterAndBackpackController holsterCtrl,
            out FastenerAvailabilityFlags availFasteners,
            out HandToolAvailabilityFlags availTools,
            out FastenerKind preferredFastener)
        {
            availFasteners = FastenerAvailabilityFlags.None;
            availTools = HandToolAvailabilityFlags.None;
            preferredFastener = FastenerKind.None;

            var inv = holsterCtrl.InventoryUi;
            if (inv == null) return;

            int nails = inv.CountItemInInventory(InventoryItemKind.WroughtIronNail, 0, ignoreSubId: true);
            int pegs = inv.CountItemInInventory(InventoryItemKind.WoodenDowelPeg, 0, ignoreSubId: true);
            int fibers = inv.CountItemInInventory(InventoryItemKind.PlantFiber, 0, ignoreSubId: true);
            int cob = inv.CountItemInInventory(InventoryItemKind.CobMudBall, 0, ignoreSubId: true);
            int mortar = inv.CountItemInInventory(InventoryItemKind.MortarBucket, 0, ignoreSubId: true) +
                         inv.CountItemInInventory(InventoryItemKind.SlakedLimePaste, 0, ignoreSubId: true);

            if (nails > 0) availFasteners |= FastenerAvailabilityFlags.WroughtIronNail;
            if (pegs > 0) availFasteners |= FastenerAvailabilityFlags.WoodenPeg;
            if (fibers > 0) availFasteners |= FastenerAvailabilityFlags.PlantFiberLashing;
            if (cob > 0 || mortar > 0) availFasteners |= FastenerAvailabilityFlags.WetMortar;

            if (inv.CountItemInInventory(InventoryItemKind.ToolStoneHammer, 0, ignoreSubId: true) > 0)
                availTools |= HandToolAvailabilityFlags.Hammer;
            if (inv.CountItemInInventory(InventoryItemKind.ToolTrowel, 0, ignoreSubId: true) > 0)
                availTools |= HandToolAvailabilityFlags.Trowel;
            if (inv.CountItemInInventory(InventoryItemKind.ToolAxe, 0, ignoreSubId: true) > 0 ||
                inv.CountItemInInventory(InventoryItemKind.ToolAdze, 0, ignoreSubId: true) > 0)
                availTools |= HandToolAvailabilityFlags.Axe;
            if (inv.CountItemInInventory(InventoryItemKind.ToolMasonChisel, 0, ignoreSubId: true) > 0 ||
                inv.CountItemInInventory(InventoryItemKind.ToolMicroChisel, 0, ignoreSubId: true) > 0)
                availTools |= HandToolAvailabilityFlags.Chisel;

            // El/kemer slotunda secili baglayici varsa oncelik ver; yoksa cekiç + civi / kavela sirasi
            var activeSlot = inv.GetActiveHotbarSlot();
            preferredFastener = activeSlot.Kind switch
            {
                InventoryItemKind.WroughtIronNail => FastenerKind.WroughtIronNail,
                InventoryItemKind.WoodenDowelPeg => FastenerKind.WoodenPeg,
                InventoryItemKind.PlantFiber => FastenerKind.PlantFiberLashing,
                InventoryItemKind.CobMudBall or InventoryItemKind.MortarBucket or InventoryItemKind.SlakedLimePaste => FastenerKind.WetMortar,
                _ => nails > 0 ? FastenerKind.WroughtIronNail : (pegs > 0 ? FastenerKind.WoodenPeg : FastenerKind.None)
            };
        }

        private bool StepUniversalPlankCarpentryPreviewAndFastening(
            UnityEngine.Camera? cam,
            Vector3 liveTargetPos,
            int liveHitTimberIdx,
            bool hitAnySurfaceInRange,
            bool shiftHeld,
            Stage1MatterCrystalAndMiningController miningCtrl,
            Stage1RigidTimberBridge rigidTimberBridge,
            Stage1HolsterAndBackpackController holsterCtrl,
            Dictionary<(int cx, int cz), uint[]>? worldChunks,
            Material? sharedVoxelMat,
            Stage1TimberBlueprintPlannerController? blueprintPlanner,
            out string hudHint)
        {
            hudHint = string.Empty;
            var activeSlot = holsterCtrl.InventoryUi.GetActiveHotbarSlot();
            bool carryingShoulderPlanks = holsterCtrl.IsCarryingLongPlanks && activeSlot.IsEmpty;
            bool isThatchRoof = !carryingShoulderPlanks && activeSlot.Kind == InventoryItemKind.ThatchBundle;
            float availPlankLen = isThatchRoof
                ? 1.75f
                : (carryingShoulderPlanks && holsterCtrl.ShoulderPlankCount > 0
                    ? holsterCtrl.ShoulderPlankLengths[holsterCtrl.ShoulderPlankCount - 1]
                    : CanonicalCarpentrySpec.CanonicalPlankLengthM);

            bool ctrlHeld = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
            Vector3 rayOrig = cam != null ? cam.transform.position : liveTargetPos + Vector3.up * 2.5f;
            Vector3 rayDir = cam != null ? cam.transform.forward : Vector3.down;

            // Wave 4 DAG Kalas Kilidi: Elde TimberPlank varken bakilan ReadyToBuild FloorPlank/RoofPlank/RidgeCap
            // yuvasini oncelikli snap ipucu olarak coz (0-GC; [Q] pivot + 0.22s civi modu + IK 100% korunur).
            bool hasDagPlankSnap = false;
            Vector3 dagPlankAnchor = liveTargetPos;
            Vector3 dagPlankRayDir = rayDir;
            float dagPlankSnapYaw = _previewYawDeg;
            float dagPlankLen = availPlankLen;
            DagLayer dagPlankLayer = DagLayer.L3_FloorDeckOrStair;

            if (!_isHoldingPlankAtTarget &&
                !isThatchRoof &&
                blueprintPlanner != null &&
                blueprintPlanner.DependencyDag.NodeCount > 0 &&
                blueprintPlanner.TrySelectBestReadyTarget(
                    rayOrig, rayDir, liveTargetPos, DagRequiredTool.TimberPlank,
                    out BlueprintDagNode bestDagPlank, out bool isDagPlankMatch) &&
                isDagPlankMatch &&
                bestDagPlank.State == DagNodeState.ReadyToBuild &&
                (bestDagPlank.Layer == DagLayer.L3_FloorDeckOrStair ||
                 bestDagPlank.Layer == DagLayer.L4b_RoofPlank ||
                 bestDagPlank.Layer == DagLayer.L4c_RidgeCap) &&
                (bestDagPlank.ElementKind == PlanElementKind.FloorPlank ||
                 bestDagPlank.ElementKind == PlanElementKind.RoofSheathing))
            {
                Vector3 nodePos = new Vector3(
                    bestDagPlank.WorldPosition.X,
                    bestDagPlank.WorldPosition.Y,
                    bestDagPlank.WorldPosition.Z);
                Vector3 toNode = nodePos - rayOrig;
                float distFromCamSq = toNode.sqrMagnitude;
                float distFromTargetSq = (nodePos - liveTargetPos).sqrMagnitude;
                if (distFromCamSq <= 8.5f * 8.5f &&
                    (distFromTargetSq <= 2.35f * 2.35f || !hitAnySurfaceInRange))
                {
                    hasDagPlankSnap = true;
                    dagPlankAnchor = nodePos;
                    dagPlankLayer = bestDagPlank.Layer;
                    if (distFromCamSq > 1e-4f)
                    {
                        dagPlankRayDir = toNode / Mathf.Sqrt(distFromCamSq);
                    }
                    if (bestDagPlank.TargetLengthM >= 0.45f)
                    {
                        dagPlankLen = Mathf.Clamp(
                            bestDagPlank.TargetLengthM,
                            0.90f,
                            Mathf.Max(0.90f, availPlankLen));
                    }
                    if (TryResolveDagNodeSpanAxis(blueprintPlanner.DependencyDag, in bestDagPlank, out Vector3 spanAxis))
                    {
                        Vector3 flatAxis = new Vector3(spanAxis.x, 0f, spanAxis.z);
                        if (flatAxis.sqrMagnitude > 1e-4f)
                        {
                            dagPlankSnapYaw = Mathf.Atan2(flatAxis.x, flatAxis.z) * Mathf.Rad2Deg;
                        }
                    }
                }
            }

            if (!_isHoldingPlankAtTarget && !hitAnySurfaceInRange && !hasDagPlankSnap)
            {
                if (_ghostGo != null) _ghostGo.SetActive(false);
                HidePlankNailHelperVisuals();
                return false;
            }

            EnsurePlankNailHelperVisuals();
            Vector3 effectiveLiveTarget = hasDagPlankSnap ? dagPlankAnchor : liveTargetPos;
            Vector3 effectiveLiveRayDir = hasDagPlankSnap ? dagPlankRayDir : rayDir;
            float effectiveLiveYaw = hasDagPlankSnap ? dagPlankSnapYaw : _previewYawDeg;
            float effectiveLiveLen = hasDagPlankSnap ? dagPlankLen : availPlankLen;

            QueryPlayerFastenerAndToolAvailability(
                holsterCtrl, out var availFasteners, out var availTools, out var preferredFastener);

            // [Shift+Q]: Kalas tutus pivotunu degistir; yalin [Q] ve [X] omuzdaki uzun kalaslari yere birakmak icin serbesttir!
            if (shiftHeld && Input.GetKeyDown(KeyCode.Q))
            {
                ConsumedKeyQThisFrame = true;
                _plankGripPresetIndex = (_plankGripPresetIndex + 1) % s_GripPresetFractions.Length;
                if (_isHoldingPlankAtTarget)
                {
                    _heldPlankAxialOffsetFrac = s_GripPresetFractions[_plankGripPresetIndex];
                    _manualPinCount = 0;
                }
                else
                {
                    miningCtrl.LastFeedbackText =
                        $"🤏 Kalas Tutuş Noktası: {s_GripPresetLabels[_plankGripPresetIndex]} ([Shift+Q] Tutuş | [Q/X] Bırak | Basılı Sol Tık + Tekerlek: Uca Kaydır)";
                }
            }

            if (Time.frameCount >= _ignorePlaceUntilFrame && Input.GetMouseButtonDown(0) && !_isHoldingPlankAtTarget)
            {
                _isHoldingPlankAtTarget = true;
                _isHoldingPlankFastenedAlready = false;
                _heldPlankTargetPos = effectiveLiveTarget;
                _heldPlankRayOrigin = rayOrig;
                _heldPlankRayDir = effectiveLiveRayDir;
                _heldPlankHitTimberIdx = liveHitTimberIdx;
                if (hasDagPlankSnap)
                {
                    _previewYawDeg = effectiveLiveYaw;
                }
                _heldPlankYawDeg = effectiveLiveYaw;
                _heldPlankTiltDeg = _plankTiltDeg;
                _heldPlankIsThatch = isThatchRoof;
                _heldPlankAvailLenM = effectiveLiveLen;
                _heldPlankFromShoulder = carryingShoulderPlanks;
                _heldPlankDagSnapped = hasDagPlankSnap;
                _heldPlankDagLayer = dagPlankLayer;
                _heldPlankAxialOffsetFrac = s_GripPresetFractions[_plankGripPresetIndex];
                _heldPlankLateralOffsetFrac = 0f;
                _holdLmbDurationSec = 0f;
                _manualPinCount = 0;
                _lastRmbSweepPinWorld = new Vector3(99999f, 99999f, 99999f);
            }

            if (_isHoldingPlankAtTarget && !_isHoldingPlankFastenedAlready)
            {
                _holdLmbDurationSec += Time.unscaledDeltaTime;

                if (Input.GetKeyDown(KeyCode.Escape))
                {
                    _isHoldingPlankAtTarget = false;
                    _isHoldingPlankFastenedAlready = false;
                    _manualPinCount = 0;
                    _holdLmbDurationSec = 0f;
                    _ignorePlaceUntilFrame = Time.frameCount + 5;
                    IsLockingCameraForPlankNailMode = false;
                    IsConsumingScrollWheelThisFrame = false;
                    HidePlankNailHelperVisuals();
                    miningCtrl.LastFeedbackText = "Kalas tutuşu iptal edildi.";
                    return true;
                }

                // [R] ile tutarken bile dondurmeye/egime izin ver
                if (!Mathf.Approximately(_heldPlankYawDeg, _previewYawDeg) ||
                    !Mathf.Approximately(_heldPlankTiltDeg, _plankTiltDeg))
                {
                    _heldPlankYawDeg = _previewYawDeg;
                    _heldPlankTiltDeg = _plankTiltDeg;
                    _manualPinCount = 0;
                }

                // Basili Sol Tik sirasinda Mouse ScrollWheel -> Hotbar'i kilitle ve kalasi ucundan ucuna hassas kaydir!
                IsConsumingScrollWheelThisFrame = true;
                float wheel = Input.GetAxis("Mouse ScrollWheel");
                if (Mathf.Abs(wheel) > 0.001f)
                {
                    float deltaFrac = wheel > 0f ? 0.06f : -0.06f;
                    if (shiftHeld)
                        _heldPlankLateralOffsetFrac = Mathf.Clamp(_heldPlankLateralOffsetFrac + deltaFrac, -0.82f, 0.82f);
                    else
                        _heldPlankAxialOffsetFrac = Mathf.Clamp(_heldPlankAxialOffsetFrac + deltaFrac, -0.92f, 0.92f);
                    _manualPinCount = 0;
                }
            }

            Vector3 evalTarget = _isHoldingPlankAtTarget ? _heldPlankTargetPos : effectiveLiveTarget;
            Vector3 evalOrigin = _isHoldingPlankAtTarget ? _heldPlankRayOrigin : rayOrig;
            Vector3 evalDir = _isHoldingPlankAtTarget ? _heldPlankRayDir : effectiveLiveRayDir;
            int evalHitIdx = _isHoldingPlankAtTarget ? _heldPlankHitTimberIdx : liveHitTimberIdx;
            float evalYaw = _isHoldingPlankAtTarget ? _heldPlankYawDeg : effectiveLiveYaw;
            float evalTilt = _isHoldingPlankAtTarget ? _heldPlankTiltDeg : _plankTiltDeg;
            bool evalThatch = _isHoldingPlankAtTarget ? _heldPlankIsThatch : isThatchRoof;
            float evalLen = _isHoldingPlankAtTarget ? _heldPlankAvailLenM : effectiveLiveLen;
            bool activeDagPlankSnap = _isHoldingPlankAtTarget ? _heldPlankDagSnapped : hasDagPlankSnap;
            DagLayer activeDagPlankLayer = _isHoldingPlankAtTarget ? _heldPlankDagLayer : dagPlankLayer;
            bool effectiveCtrlSnap = ctrlHeld || activeDagPlankSnap;
            float activeAxialFrac = _isHoldingPlankAtTarget ? _heldPlankAxialOffsetFrac : s_GripPresetFractions[_plankGripPresetIndex];
            float activeLatFrac = _isHoldingPlankAtTarget ? _heldPlankLateralOffsetFrac : 0f;

            bool canPreview = rigidTimberBridge.TryEvaluateAndPlacePlankCarpentry(
                _plankCarpentryMode,
                evalTarget,
                evalYaw,
                executePlace: false,
                sharedVoxelMat,
                worldChunks,
                out Vector3 pPos,
                out Quaternion pRot,
                out Vector3 pSize,
                out hudHint,
                isThatchRoof: evalThatch,
                manualTiltDeg: evalTilt,
                availablePlankLengthM: evalLen,
                rayOrigin: evalOrigin,
                rayDir: evalDir,
                directHitPieceIdx: evalHitIdx,
                ctrlSnapHeld: effectiveCtrlSnap,
                unfastenedOnly: true,
                availFasteners: availFasteners,
                availTools: availTools,
                isCreativeMode: holsterCtrl.IsCreativeMode,
                freezePhysics: FreezePhysicsMode,
                preferredFastener: preferredFastener,
                axialOffsetFraction: activeAxialFrac,
                lateralOffsetFraction: activeLatFrac,
                manualPins: _manualPinCount > 0 ? _manualPins : null,
                manualPinCount: _manualPinCount);

            EnsurePlankGhostVisual(pSize);
            Color ghostTint;
            if (!canPreview || rigidTimberBridge.LastPlacementGhostBlockedBySat)
                ghostTint = new Color(0.95f, 0.16f, 0.16f, 0.65f);
            else if (hudHint.Contains("DÜŞER/KAYAR") || _isHoldingPlankAtTarget)
                ghostTint = new Color(0.96f, 0.72f, 0.16f, 0.64f);
            else
                ghostTint = new Color(0.24f, 0.94f, 0.44f, 0.62f);
            SetGhostTintColor(ghostTint);

            if (_ghostGo != null)
            {
                _ghostGo.SetActive(true);
                _ghostGo.transform.position = pPos;
                _ghostGo.transform.rotation = pRot;
            }

            // Tutus pivot noktasi isaretcisi (Orta disindaysa altin kure)
            if (Mathf.Abs(activeAxialFrac) > 0.02f || Mathf.Abs(activeLatFrac) > 0.02f)
            {
                float maxAx = Mathf.Max(0f, pSize.z * 0.5f - 0.065f);
                float maxLat = Mathf.Max(0f, pSize.x * 0.5f - 0.035f);
                Vector3 gripWorld = pPos - (pRot * Vector3.forward) * (activeAxialFrac * maxAx) -
                                    (pRot * Vector3.right) * (activeLatFrac * maxLat) +
                                    (pRot * Vector3.up) * (pSize.y * 0.5f);
                SetHelperMarkerState(_gripPivotDotGo, _gripPivotDotMat, gripWorld, pRot * Vector3.up, new Color(1.0f, 0.84f, 0.22f, 0.92f), true);
            }
            else
            {
                SetHelperMarkerState(_gripPivotDotGo, _gripPivotDotMat, Vector3.zero, Vector3.up, Color.white, false);
            }

            // Kamera Kilitli Hassas Manuel Civi Imleci (Hold LMB >= 0.22 sn iken acilir!)
            bool manualCursorActive = _isHoldingPlankAtTarget && !_isHoldingPlankFastenedAlready && _holdLmbDurationSec >= 0.22f && cam != null;
            if (manualCursorActive && cam != null)
            {
                IsLockingCameraForPlankNailMode = true;
                Vector3 pUp = pRot * Vector3.up;
                if (Vector3.Dot(cam.transform.position - pPos, pUp) < 0f) pUp = -pUp;
                Plane facePlane = new Plane(pUp, pPos + pUp * (pSize.y * 0.5f));
                Ray mouseRay = cam.ScreenPointToRay(Input.mousePosition);
                bool cursorVisibleOnBoard = false;

                if (facePlane.Raycast(mouseRay, out float hitDist) && hitDist > 0.1f && hitDist <= 10.0f)
                {
                    Vector3 mouseWorldPt = mouseRay.GetPoint(hitDist);
                    bool rawValidBacking = rigidTimberBridge.TryValidateAndProjectNailPointOnPlank(
                        mouseWorldPt, pPos, pRot, pSize * 0.5f, cam.transform.position,
                        clampToPlankBounds: false, out SupportContactPoint candPin, out SubstrateMaterialClass spotSub);
                    bool validBacking = canPreview && !rigidTimberBridge.LastPlacementGhostBlockedBySat && rawValidBacking;

                    bool compatibleMat = false;
                    if (validBacking)
                    {
                        SubstrateMaterialClass pieceMat = evalThatch ? SubstrateMaterialClass.ThatchOrWattle : SubstrateMaterialClass.Wood;
                        FasteningEvalResult matCheck = FastenerCompatibilityMatrix.EvaluateFastening(
                            pieceMat, spotSub, availFasteners, availTools, hasPreCutJoinery: false, holsterCtrl.IsCreativeMode);
                        compatibleMat = matCheck.IsAllowed;
                    }

                    bool spotOk = validBacking && compatibleMat;
                    Color cursorCol = spotOk
                        ? new Color(0.16f, 1.0f, 0.45f, 0.96f)
                        : new Color(1.0f, 0.20f, 0.20f, 0.95f);
                    Vector3 pinShowPos = ToU3(candPin.WorldPos);
                    Vector3 pinShowNrm = ToU3(candPin.Normal);
                    if (pinShowNrm.sqrMagnitude < 1e-4f) pinShowNrm = pUp;

                    SetHelperMarkerState(_manualCursorNailGo, _manualCursorNailMat, pinShowPos, pinShowNrm, cursorCol, true);
                    cursorVisibleOnBoard = true;

                    // [Sag Tik] Tek Tik: Mevcut civiye tiklanirsa sil; yoksa yeni manuel civi ekle! [Basili Sag Tik]: Surukleyerek civi diz!
                    if (Input.GetMouseButtonDown(1))
                    {
                        int nearExisting = -1;
                        for (int k = 0; k < _manualPinCount; k++)
                        {
                            if ((ToU3(_manualPins[k].WorldPos) - pinShowPos).sqrMagnitude <= 0.042f * 0.042f)
                            {
                                nearExisting = k;
                                break;
                            }
                        }
                        if (nearExisting >= 0)
                        {
                            for (int k = nearExisting; k < _manualPinCount - 1; k++)
                                _manualPins[k] = _manualPins[k + 1];
                            _manualPinCount--;
                        }
                        else if (spotOk && _manualPinCount < _manualPins.Length)
                        {
                            _manualPins[_manualPinCount++] = candPin;
                            _lastRmbSweepPinWorld = pinShowPos;
                        }
                    }
                    else if (Input.GetMouseButton(1) && spotOk && _manualPinCount < _manualPins.Length)
                    {
                        if ((pinShowPos - _lastRmbSweepPinWorld).sqrMagnitude >= 0.085f * 0.085f)
                        {
                            bool tooClose = false;
                            for (int k = 0; k < _manualPinCount; k++)
                            {
                                if ((ToU3(_manualPins[k].WorldPos) - pinShowPos).sqrMagnitude < 0.055f * 0.055f)
                                {
                                    tooClose = true;
                                    break;
                                }
                            }
                            if (!tooClose)
                            {
                                _manualPins[_manualPinCount++] = candPin;
                                _lastRmbSweepPinWorld = pinShowPos;
                            }
                        }
                    }
                }

                if (!cursorVisibleOnBoard)
                {
                    SetHelperMarkerState(_manualCursorNailGo, _manualCursorNailMat, Vector3.zero, Vector3.up, Color.white, false);
                }

                int clampedPins = Mathf.Clamp(_manualPinCount, 0, s_ManualPinHudHints.Length - 1);
                hudHint = s_ManualPinHudHints[clampedPins];
            }
            else
            {
                SetHelperMarkerState(_manualCursorNailGo, _manualCursorNailMat, Vector3.zero, Vector3.up, Color.white, false);
                if (_isHoldingPlankAtTarget && !_isHoldingPlankFastenedAlready)
                {
                    hudHint = "🔨 SABİTLEME TUTUŞU: [F] Otomatik Çak | [Basılı Tut 0.2s] Çivi Yeri Seç | [Tekerlek] Uca Kaydır | [Bırak] Çivisiz Koy";
                }
                else
                {
                    if (!string.Equals(hudHint, _lastRawPlankHudHint, StringComparison.Ordinal) ||
                        _lastPlankHudGripIdx != _plankGripPresetIndex ||
                        _lastPlankHudDagSnapped != activeDagPlankSnap ||
                        _lastPlankHudDagLayer != activeDagPlankLayer)
                    {
                        _lastRawPlankHudHint = hudHint;
                        _lastPlankHudGripIdx = _plankGripPresetIndex;
                        _lastPlankHudDagSnapped = activeDagPlankSnap;
                        _lastPlankHudDagLayer = activeDagPlankLayer;
                        string dagPrefix = activeDagPlankSnap
                            ? (activeDagPlankLayer == DagLayer.L4c_RidgeCap
                                ? "🎯 PLAN MAHYA KAPAĞI | "
                                : (activeDagPlankLayer == DagLayer.L4b_RoofPlank
                                    ? "🎯 PLAN ÇATI TAHTASI (0.24m) | "
                                    : "🎯 PLAN DÖŞEME KALASI (0.24m) | "))
                            : string.Empty;
                        _cachedPlankHudHint = $"{dagPrefix}{hudHint} | [Shift+Q] Tutuş: {s_GripPresetLabels[_plankGripPresetIndex]} | [Q/X] Bırak";
                    }
                    hudHint = _cachedPlankHudHint;
                }
            }

            // Canli 3B Yesil Onizleme Civi Noktalari (0 havada civi! Kullanici cakmadan once civilerin nereye gidecegini gorur)
            if (_manualPinCount > 0)
            {
                for (int i = 0; i < _previewPinMarkerGos.Length; i++)
                {
                    if (i < _manualPinCount)
                    {
                        SupportContactPoint mp = _manualPins[i];
                        SetHelperMarkerState(
                            _previewPinMarkerGos[i],
                            _previewPinMarkerMats[i],
                            ToU3(mp.WorldPos),
                            ToU3(mp.Normal),
                            new Color(0.18f, 0.96f, 1.0f, 0.98f),
                            true);
                    }
                    else
                    {
                        SetHelperMarkerState(_previewPinMarkerGos[i], _previewPinMarkerMats[i], Vector3.zero, Vector3.up, Color.white, false);
                    }
                }
            }
            else if (canPreview && !rigidTimberBridge.LastPlacementGhostBlockedBySat)
            {
                int autoPinCount = rigidTimberBridge.GetLastPreviewValidPins(_previewPinScratch);
                for (int i = 0; i < _previewPinMarkerGos.Length; i++)
                {
                    if (i < autoPinCount)
                    {
                        SupportContactPoint ap = _previewPinScratch[i];
                        SetHelperMarkerState(
                            _previewPinMarkerGos[i],
                            _previewPinMarkerMats[i],
                            ToU3(ap.WorldPos),
                            ToU3(ap.Normal),
                            new Color(0.16f, 0.98f, 0.44f, 0.92f),
                            true);
                    }
                    else
                    {
                        SetHelperMarkerState(_previewPinMarkerGos[i], _previewPinMarkerMats[i], Vector3.zero, Vector3.up, Color.white, false);
                    }
                }
            }
            else
            {
                for (int i = 0; i < _previewPinMarkerGos.Length; i++)
                {
                    SetHelperMarkerState(_previewPinMarkerGos[i], _previewPinMarkerMats[i], Vector3.zero, Vector3.up, Color.white, false);
                }
            }

            bool pressedF = _isHoldingPlankAtTarget && Input.GetKeyDown(KeyCode.F);
            bool releasedWithManualPins = _isHoldingPlankAtTarget && !Input.GetMouseButton(0) && _manualPinCount > 0 && !_isHoldingPlankFastenedAlready;

            // 1) [F] HIZLI OTOMATIK CAKMA veya [MANUEL SECIM SONRASI BIRAKMA / F] -> GERCEK SABITLEME + 2-EL IK CEKIC/MALA!
            if (pressedF || releasedWithManualPins)
            {
                if (pressedF) ConsumedKeyFThisFrame = true;
                if (_isHoldingPlankFastenedAlready)
                {
                    if (!Input.GetMouseButton(0))
                    {
                        _isHoldingPlankAtTarget = false;
                        _isHoldingPlankFastenedAlready = false;
                        IsLockingCameraForPlankNailMode = false;
                        HidePlankNailHelperVisuals();
                    }
                    return true;
                }

                bool hasPlankStock = holsterCtrl.IsCreativeMode ||
                    (_heldPlankFromShoulder
                        ? holsterCtrl.ShoulderPlankCount > 0
                        : (evalThatch
                            ? holsterCtrl.InventoryUi.CountItemInInventory(InventoryItemKind.ThatchBundle, 0, ignoreSubId: true) >= 1
                            : holsterCtrl.InventoryUi.CountItemInInventory(InventoryItemKind.TimberPlank, 0, ignoreSubId: true) >= 1));

                if (!hasPlankStock)
                {
                    miningCtrl.LastFeedbackText = "❌ Çantada veya omuzda kalas/saz kalmadı!";
                    _isHoldingPlankAtTarget = false;
                    _manualPinCount = 0;
                    IsLockingCameraForPlankNailMode = false;
                    HidePlankNailHelperVisuals();
                    return true;
                }

                bool fastened = rigidTimberBridge.TryEvaluateAndPlacePlankCarpentry(
                    _plankCarpentryMode,
                    evalTarget,
                    evalYaw,
                    executePlace: true,
                    sharedVoxelMat,
                    worldChunks,
                    out Vector3 placedPlankPos,
                    out _,
                    out _,
                    out string fastMsg,
                    isThatchRoof: evalThatch,
                    manualTiltDeg: evalTilt,
                    availablePlankLengthM: evalLen,
                    rayOrigin: evalOrigin,
                    rayDir: evalDir,
                    directHitPieceIdx: evalHitIdx,
                    ctrlSnapHeld: effectiveCtrlSnap,
                    unfastenedOnly: false,
                    availFasteners: availFasteners,
                    availTools: availTools,
                    isCreativeMode: holsterCtrl.IsCreativeMode,
                    freezePhysics: FreezePhysicsMode,
                    preferredFastener: preferredFastener,
                    axialOffsetFraction: activeAxialFrac,
                    lateralOffsetFraction: activeLatFrac,
                    manualPins: _manualPinCount > 0 ? _manualPins : null,
                    manualPinCount: _manualPinCount);

                if (!fastened)
                {
                    miningCtrl.LastFeedbackText = fastMsg;
                    if (releasedWithManualPins)
                    {
                        _isHoldingPlankAtTarget = false;
                        _manualPinCount = 0;
                        IsLockingCameraForPlankNailMode = false;
                        HidePlankNailHelperVisuals();
                    }
                    return true;
                }

                if (blueprintPlanner != null && blueprintPlanner.DependencyDag.NodeCount > 0)
                {
                    BlueprintPieceKind placedBpKind = activeDagPlankSnap && activeDagPlankLayer == DagLayer.L3_FloorDeckOrStair
                        ? BlueprintPieceKind.FloorDeck
                        : (evalThatch || (activeDagPlankSnap && (activeDagPlankLayer == DagLayer.L4b_RoofPlank || activeDagPlankLayer == DagLayer.L4c_RidgeCap))
                            ? BlueprintPieceKind.RoofSlope
                            : BlueprintPieceKind.FloorDeck);
                    blueprintPlanner.NotifyWorldPieceBuilt(placedPlankPos, placedBpKind);
                }

                // Gercek temas sayisinca civi/kavela + 1 kalas tuket
                if (!holsterCtrl.IsCreativeMode)
                {
                    int reqPinCount = Math.Max(1, rigidTimberBridge.LastFasteningContactCount);
                    FastenerKind usedF = rigidTimberBridge.LastFasteningUsedKind;
                    if (usedF == FastenerKind.WroughtIronNail)
                        holsterCtrl.InventoryUi.TryConsumeItemFromInventory(InventoryItemKind.WroughtIronNail, 0, reqPinCount, miningCtrl, ignoreSubId: true);
                    else if (usedF == FastenerKind.WoodenPeg)
                        holsterCtrl.InventoryUi.TryConsumeItemFromInventory(InventoryItemKind.WoodenDowelPeg, 0, reqPinCount, miningCtrl, ignoreSubId: true);
                    else if (usedF == FastenerKind.PlantFiberLashing)
                        holsterCtrl.InventoryUi.TryConsumeItemFromInventory(InventoryItemKind.PlantFiber, 0, reqPinCount, miningCtrl, ignoreSubId: true);
                    else if (usedF == FastenerKind.WetMortar)
                    {
                        int remMortar = reqPinCount;
                        int cobAvail = holsterCtrl.InventoryUi.CountItemInInventory(InventoryItemKind.CobMudBall, 0, ignoreSubId: true);
                        if (cobAvail > 0)
                        {
                            int takeCob = Math.Min(remMortar, cobAvail);
                            if (holsterCtrl.InventoryUi.TryConsumeItemFromInventory(InventoryItemKind.CobMudBall, 0, takeCob, miningCtrl, ignoreSubId: true))
                                remMortar -= takeCob;
                        }
                        if (remMortar > 0)
                        {
                            int bucketAvail = holsterCtrl.InventoryUi.CountItemInInventory(InventoryItemKind.MortarBucket, 0, ignoreSubId: true);
                            if (bucketAvail > 0)
                            {
                                int takeBucket = Math.Min(remMortar, bucketAvail);
                                if (holsterCtrl.InventoryUi.TryConsumeItemFromInventory(InventoryItemKind.MortarBucket, 0, takeBucket, miningCtrl, ignoreSubId: true))
                                    remMortar -= takeBucket;
                            }
                        }
                        if (remMortar > 0)
                        {
                            holsterCtrl.InventoryUi.TryConsumeItemFromInventory(InventoryItemKind.SlakedLimePaste, 0, remMortar, miningCtrl, ignoreSubId: true);
                        }
                    }

                    if (_heldPlankFromShoulder)
                        holsterCtrl.TryPopShoulderPlank(out _, out _);
                    else if (evalThatch)
                        holsterCtrl.InventoryUi.TryConsumeItemFromInventory(InventoryItemKind.ThatchBundle, 0, 1, miningCtrl, ignoreSubId: true);
                    else
                        holsterCtrl.InventoryUi.TryConsumeItemFromInventory(InventoryItemKind.TimberPlank, 0, 1, miningCtrl, ignoreSubId: true);
                    holsterCtrl.ApplySelectedInventoryHotbarSlot(miningCtrl);
                }

                if (DualHandIkSequencer != null)
                {
                    int targetCount = rigidTimberBridge.GetLastFasteningTargets(_ikTargetScratch);
                    if (targetCount > 0)
                    {
                        DualHandIkSequencer.TryStartSequence(
                            _ikTargetScratch.AsSpan(0, targetCount),
                            rigidTimberBridge.LastFasteningLeftHandPos,
                            rigidTimberBridge.LastFasteningLeftHandNormal,
                            rigidTimberBridge.LastFasteningRequiredTool,
                            activeSlot.Kind);
                    }
                }

                _manualPinCount = 0;
                IsLockingCameraForPlankNailMode = false;
                HidePlankNailHelperVisuals();
                if (releasedWithManualPins)
                {
                    _isHoldingPlankAtTarget = false;
                    _isHoldingPlankFastenedAlready = false;
                }
                else
                {
                    _isHoldingPlankFastenedAlready = true;
                }
                miningCtrl.LastFeedbackText = fastMsg;
                return true;
            }

            // 2) SOL TIK BIRAKILDIGINDA -> SABITLEMEDEN KOY (YERCEKIMI + COM + SURTUNME DEVREYE GIRER!)
            if (_isHoldingPlankAtTarget && !Input.GetMouseButton(0))
            {
                _isHoldingPlankAtTarget = false;
                _manualPinCount = 0;
                IsLockingCameraForPlankNailMode = false;
                HidePlankNailHelperVisuals();
                if (_isHoldingPlankFastenedAlready)
                {
                    _isHoldingPlankFastenedAlready = false;
                    return true;
                }

                if (!canPreview)
                {
                    miningCtrl.LastFeedbackText = hudHint;
                    return true;
                }

                bool hasStock = holsterCtrl.IsCreativeMode ||
                    (_heldPlankFromShoulder
                        ? holsterCtrl.ShoulderPlankCount > 0
                        : (evalThatch
                            ? holsterCtrl.InventoryUi.CountItemInInventory(InventoryItemKind.ThatchBundle, 0, ignoreSubId: true) >= 1
                            : holsterCtrl.InventoryUi.CountItemInInventory(InventoryItemKind.TimberPlank, 0, ignoreSubId: true) >= 1));

                if (!hasStock)
                {
                    miningCtrl.LastFeedbackText = "❌ Çantada/omuzda bırakılacak kalas yok!";
                    return true;
                }

                bool placedFree = rigidTimberBridge.TryEvaluateAndPlacePlankCarpentry(
                    _plankCarpentryMode,
                    evalTarget,
                    evalYaw,
                    executePlace: true,
                    sharedVoxelMat,
                    worldChunks,
                    out _,
                    out _,
                    out _,
                    out string freeMsg,
                    isThatchRoof: evalThatch,
                    manualTiltDeg: evalTilt,
                    availablePlankLengthM: evalLen,
                    rayOrigin: evalOrigin,
                    rayDir: evalDir,
                    directHitPieceIdx: evalHitIdx,
                    ctrlSnapHeld: effectiveCtrlSnap,
                    unfastenedOnly: true,
                    availFasteners: availFasteners,
                    availTools: availTools,
                    isCreativeMode: holsterCtrl.IsCreativeMode,
                    freezePhysics: FreezePhysicsMode,
                    preferredFastener: preferredFastener,
                    axialOffsetFraction: activeAxialFrac,
                    lateralOffsetFraction: activeLatFrac);

                if (placedFree && !holsterCtrl.IsCreativeMode)
                {
                    if (_heldPlankFromShoulder)
                        holsterCtrl.TryPopShoulderPlank(out _, out _);
                    else if (evalThatch)
                        holsterCtrl.InventoryUi.TryConsumeItemFromInventory(InventoryItemKind.ThatchBundle, 0, 1, miningCtrl, ignoreSubId: true);
                    else
                        holsterCtrl.InventoryUi.TryConsumeItemFromInventory(InventoryItemKind.TimberPlank, 0, 1, miningCtrl, ignoreSubId: true);
                    holsterCtrl.ApplySelectedInventoryHotbarSlot(miningCtrl);
                }
                miningCtrl.LastFeedbackText = freeMsg;
                return true;
            }

            return false;
        }

        public void StartToolPreview(TimberBuildPreviewKind kind, float initialYawDeg, out string feedback)
        {
            _activeKind = kind;
            _ignorePlaceUntilFrame = Time.frameCount + 2;
            _previewYawDeg = Mathf.Round(initialYawDeg / 45f) * 45f;
            feedback = $"📐 Önizleme Aktif ({GetKindLabel(kind)}) | [R] 45° Döndür | [Sol Tık] Dış Çizgi Planı Sabitle | [Sağ Tık / ESC] İptal";
        }

        /// <summary>
        /// [T] Insa Menusu acikken ekranin ustunde (en ust katmanda, ana menuyu kapatmadan!) 6 butonluk yatay serit cizer.
        /// </summary>
        public bool DrawMindMenuConstructionPanel(
            float playerYawDeg,
            bool isCreativeMode,
            out string feedback)
        {
            feedback = string.Empty;
            float panelW = Mathf.Min(Screen.width - 24f, 1140f);
            float panelH = 104f;
            float x = (Screen.width - panelW) * 0.5f;
            float y = 6f;

            Color prevBg = GUI.backgroundColor;
            GUI.backgroundColor = new Color(0.14f, 0.11f, 0.08f, 0.96f);
            GUI.Box(new Rect(x, y, panelW, panelH), "🪵 TEK-PARÇA ŞANTİYE, KAPI/PENCERE & EV İÇİ MOBİLYA (Tıkla -> 1:1 3B Önizleme | [R] Döndür | [Sol Tık] Kur)");

            float pad = 7f;
            float btnW = (panelW - pad * 7f) / 6f;
            float row1Y = y + 24f;
            float row2Y = y + 63f;
            float btnH = 33f;

            // 1. Satir: Santiye & Atolye
            GUI.backgroundColor = new Color(0.32f, 0.52f, 0.28f, 1.0f);
            if (GUI.Button(new Rect(x + pad + (btnW + pad) * 0, row1Y, btnW, btnH), isCreativeMode ? "🛞 Kütük Arabası" : "🛞 Kütük Arabası (2D+2L)"))
            {
                GUI.backgroundColor = prevBg;
                StartToolPreview(TimberBuildPreviewKind.LogArchCart, playerYawDeg, out feedback);
                return true;
            }
            if (GUI.Button(new Rect(x + pad + (btnW + pad) * 1, row1Y, btnW, btnH), isCreativeMode ? "🪜 Ahşap İskele" : "🪜 İskele (4D+2L)"))
            {
                GUI.backgroundColor = prevBg;
                StartToolPreview(TimberBuildPreviewKind.WoodScaffolding, playerYawDeg, out feedback);
                return true;
            }
            if (GUI.Button(new Rect(x + pad + (btnW + pad) * 2, row1Y, btnW, btnH), isCreativeMode ? "🪢 Parbuckle Rampa" : "🪢 Rampa (2D+2L)"))
            {
                GUI.backgroundColor = prevBg;
                StartToolPreview(TimberBuildPreviewKind.ParbuckleRamp2To1, playerYawDeg, out feedback);
                return true;
            }
            if (GUI.Button(new Rect(x + pad + (btnW + pad) * 3, row1Y, btnW, btnH), isCreativeMode ? "🏗️ Gin Pole Vinç" : "🏗️ Vinç (2M+4L)"))
            {
                GUI.backgroundColor = prevBg;
                StartToolPreview(TimberBuildPreviewKind.GinPoleHoist, playerYawDeg, out feedback);
                return true;
            }
            if (GUI.Button(new Rect(x + pad + (btnW + pad) * 4, row1Y, btnW, btnH), isCreativeMode ? "🪚 Bıçkı Sehpası" : "🪚 Sehpa (2 Odun)"))
            {
                GUI.backgroundColor = prevBg;
                StartToolPreview(TimberBuildPreviewKind.SawhorseBench, playerYawDeg, out feedback);
                return true;
            }
            if (GUI.Button(new Rect(x + pad + (btnW + pad) * 5, row1Y, btnW, btnH), isCreativeMode ? "🔥 Taş Şömine & Baca" : "🔥 Şömine (6 Taş)"))
            {
                GUI.backgroundColor = prevBg;
                StartToolPreview(TimberBuildPreviewKind.StoneFireplace, playerYawDeg, out feedback);
                return true;
            }

            // 2. Satir: Kapi, Kepenk ve Ev Ici Yasam Mobilyalari
            GUI.backgroundColor = new Color(0.55f, 0.40f, 0.24f, 1.0f);
            if (GUI.Button(new Rect(x + pad + (btnW + pad) * 0, row2Y, btnW, btnH), isCreativeMode ? "🚪 Menteşeli Kapı" : "🚪 Kapı (2 Kalas)"))
            {
                GUI.backgroundColor = prevBg;
                StartToolPreview(TimberBuildPreviewKind.HingedDoor, playerYawDeg, out feedback);
                return true;
            }
            if (GUI.Button(new Rect(x + pad + (btnW + pad) * 1, row2Y, btnW, btnH), isCreativeMode ? "🪟 Pencere Kepengi" : "🪟 Kepenk (2 Kalas)"))
            {
                GUI.backgroundColor = prevBg;
                StartToolPreview(TimberBuildPreviewKind.WindowShutter, playerYawDeg, out feedback);
                return true;
            }
            if (GUI.Button(new Rect(x + pad + (btnW + pad) * 2, row2Y, btnW, btnH), isCreativeMode ? "🛏️ Ahşap Yatak" : "🛏️ Yatak (2 Kalas+Lif)"))
            {
                GUI.backgroundColor = prevBg;
                StartToolPreview(TimberBuildPreviewKind.WoodBed, playerYawDeg, out feedback);
                return true;
            }
            if (GUI.Button(new Rect(x + pad + (btnW + pad) * 3, row2Y, btnW, btnH), isCreativeMode ? "📦 Eşya Sandığı" : "📦 Sandık (2 Kalas)"))
            {
                GUI.backgroundColor = prevBg;
                StartToolPreview(TimberBuildPreviewKind.StorageChest, playerYawDeg, out feedback);
                return true;
            }
            if (GUI.Button(new Rect(x + pad + (btnW + pad) * 4, row2Y, btnW, btnH), isCreativeMode ? "🪑 Masa & Bank" : "🪑 Masa & Bank (2 Kalas)"))
            {
                GUI.backgroundColor = prevBg;
                StartToolPreview(TimberBuildPreviewKind.TableAndBench, playerYawDeg, out feedback);
                return true;
            }
            if (GUI.Button(new Rect(x + pad + (btnW + pad) * 5, row2Y, btnW, btnH), isCreativeMode ? "🕯️ Duvar Meşalesi" : "🕯️ Meşale (1 Dal+Lif)"))
            {
                GUI.backgroundColor = prevBg;
                StartToolPreview(TimberBuildPreviewKind.WallTorchSconce, playerYawDeg, out feedback);
                return true;
            }

            GUI.backgroundColor = prevBg;
            return false;
        }

        public static bool TryPeekAvailableRealLog(
            Transform playerTr,
            Stage1LogArchCartController logCartCtrl,
            Stage1HolsterAndBackpackController holsterCtrl,
            Stage1TimberSiteRigController siteRigCtrl,
            out int sourceKind, // 1=Cart, 2=Shoulder, 3=HoistRig
            out float lengthM,
            out float diamM,
            out byte woodMat,
            out byte tenonEndMask)
        {
            if (logCartCtrl.TryPeekBoundLog(out lengthM, out diamM, out woodMat))
            {
                sourceKind = 1;
                tenonEndMask = logCartCtrl.PeekBoundLogTenonEndMask();
                return true;
            }
            if (holsterCtrl.IsCarryingRoundLog)
            {
                sourceKind = 2;
                lengthM = Mathf.Clamp(holsterCtrl.ShoulderLogExactLengthM, TimberLogHarvestCatalog.MinSplitSegmentLengthM, 18.0f);
                diamM = Mathf.Clamp(holsterCtrl.ShoulderLogDiameterM, WoodSpeciesPhysicsLut.MinCanonicalLogDiameterM, WoodSpeciesPhysicsLut.MaxCanonicalLogDiameterM);
                woodMat = holsterCtrl.ShoulderLogMaterialId != 0 ? holsterCtrl.ShoulderLogMaterialId : MaterialIdCatalog.OakWood;
                tenonEndMask = holsterCtrl.ShoulderLogTenonEndMask;
                return true;
            }
            if (siteRigCtrl.TryPeekCompletedHoistLog(playerTr.position, 6.8f, out lengthM, out diamM, out woodMat))
            {
                sourceKind = 3;
                tenonEndMask = 3;
                return true;
            }
            sourceKind = 0;
            lengthM = 0f;
            diamM = 0.42f;
            woodMat = MaterialIdCatalog.OakWood;
            tenonEndMask = 0;
            return false;
        }

        private static bool TryConsumeAvailableRealLog(
            int sourceKind,
            Transform playerTr,
            Stage1LogArchCartController logCartCtrl,
            Stage1HolsterAndBackpackController holsterCtrl,
            Stage1TimberSiteRigController siteRigCtrl,
            out float lengthM,
            out float diamM,
            out byte woodMat,
            out byte tenonEndMask)
        {
            tenonEndMask = 0;
            if (sourceKind == 1)
            {
                tenonEndMask = logCartCtrl.PeekBoundLogTenonEndMask();
                return logCartCtrl.TryConsumeBoundLogForPlacement(out lengthM, out diamM, out woodMat);
            }
            if (sourceKind == 2 && holsterCtrl.IsCarryingShoulderLog)
            {
                lengthM = Mathf.Clamp(holsterCtrl.ShoulderLogExactLengthM, TimberLogHarvestCatalog.MinSplitSegmentLengthM, 18.0f);
                diamM = Mathf.Clamp(holsterCtrl.ShoulderLogDiameterM, WoodSpeciesPhysicsLut.MinCanonicalLogDiameterM, WoodSpeciesPhysicsLut.MaxCanonicalLogDiameterM);
                woodMat = holsterCtrl.ShoulderLogMaterialId != 0 ? holsterCtrl.ShoulderLogMaterialId : MaterialIdCatalog.OakWood;
                tenonEndMask = holsterCtrl.ShoulderLogTenonEndMask;
                holsterCtrl.ClearCarriedShoulderLog();
                return true;
            }
            if (sourceKind == 3)
            {
                tenonEndMask = 3;
                return siteRigCtrl.TryConsumeCompletedHoistLog(playerTr.position, 6.8f, out lengthM, out diamM, out woodMat);
            }

            lengthM = 0f;
            diamM = 0.42f;
            woodMat = MaterialIdCatalog.OakWood;
            return false;
        }

        /// <summary>
        /// Her karede 1:1 3B hayalet önizlemeyi günceller; [V], [R], [Sol Tık] ve [Sağ Tık/ESC] girdilerini işler.
        /// </summary>
        public bool StepPreviewAndPlacement(
            bool menuOpen,
            UnityEngine.Camera? cam,
            Transform playerTr,
            Stage1MatterCrystalAndMiningController miningCtrl,
            WorldLooseBuildSystem looseBuildSystem,
            Stage1LogArchCartController logCartCtrl,
            Stage1RigidTimberBridge rigidTimberBridge,
            Stage1StructuralCollapseBridge collapseBridge,
            Stage1TimberSiteRigController siteRigCtrl,
            Stage1TimberInteriorController interiorCtrl,
            Stage1HolsterAndBackpackController holsterCtrl,
            Dictionary<(int cx, int cz), uint[]>? worldChunks,
            Material? sharedVoxelMat,
            out string hudHint,
            Stage1TimberBlueprintPlannerController? blueprintPlanner = null)
        {
            hudHint = string.Empty;
            ConsumedKeyQThisFrame = false;
            ConsumedKeyFThisFrame = false;
            IsLockingCameraForPlankNailMode = false;
            IsConsumingScrollWheelThisFrame = false;
            _isShowingRealLogOrPlankPreviewThisFrame = false;
            UpdatePinnedBlueprintTintColors(looseBuildSystem);
            if (menuOpen || miningCtrl.IsCrystalActive)
            {
                _isHoldingPlankAtTarget = false;
                _isHoldingPlankFastenedAlready = false;
                _manualPinCount = 0;
                _lastLoggedFreePreviewKind = TimberBuildPreviewKind.None;
                HidePlankNailHelperVisuals();
                if (_ghostGo != null) _ghostGo.SetActive(false);
                if (_axeCarpentryGhostGo != null) _axeCarpentryGhostGo.SetActive(false);
                if (_guidedBeaconGo != null) _guidedBeaconGo.SetActive(false);
                if (_guidedLogGlowGo != null) _guidedLogGlowGo.SetActive(false);
                return false;
            }

            // 3 Kaynakli Gercek Kutuk Kontrolu: 1) El Arabasi, 2) Omuzda Kutuk (<=4.25m), 3) Rampa/Vinc Tepe Askisi!
            bool hasRealLog = TryPeekAvailableRealLog(
                playerTr, logCartCtrl, holsterCtrl, siteRigCtrl,
                out int logSourceKind, out float availLogLen, out float availLogDiam, out byte availWoodMat, out byte availLogTenonMask);

            VisualInventorySlot activeSlot = holsterCtrl.InventoryUi.GetActiveHotbarSlot();

            // 3B Parlayan Insaat & Cati Hedefi + Yerdeki Uygun Kutuk Isik Rehberi (Wave 4 DAG + 0-GC)
            string guidedHudHint = string.Empty;
            UpdateGuidedTargetAndLogGlow(
                cam, playerTr, miningCtrl, holsterCtrl, hasRealLog, in activeSlot,
                rigidTimberBridge, collapseBridge, blueprintPlanner,
                out Vector3? guidedBeamTargetPos, out guidedHudHint);
            bool holdingPlank = !activeSlot.IsEmpty && activeSlot.Kind == InventoryItemKind.TimberPlank;
            bool holdingStairKit = !activeSlot.IsEmpty && activeSlot.Kind == InventoryItemKind.StairKit;
            bool holdingThatch = !activeSlot.IsEmpty && activeSlot.Kind == InventoryItemKind.ThatchBundle;
            bool holdingWattle = !activeSlot.IsEmpty && activeSlot.Kind == InventoryItemKind.WattlePanel;
            bool holdingAxe = !activeSlot.IsEmpty && activeSlot.Kind == InventoryItemKind.ToolAxe;
            bool holdingScaffoldingKit = !activeSlot.IsEmpty && activeSlot.Kind == InventoryItemKind.ModularScaffoldingKit;
            bool holdingPulleyCraneKit = !activeSlot.IsEmpty && activeSlot.Kind == InventoryItemKind.PulleyCraneKit;
            bool holdingSimpleLadder = !activeSlot.IsEmpty && activeSlot.Kind == InventoryItemKind.SimpleWoodenLadder;
            bool allowCartLogPreview = activeSlot.IsEmpty || logCartCtrl.IsPullingCart || holsterCtrl.IsCarryingRoundLog;

            TimberBuildPreviewKind heldAutoKind = TimberBuildPreviewKind.None;
            if (holsterCtrl.IsCarryingLongPlanks && activeSlot.IsEmpty)
            {
                heldAutoKind = TimberBuildPreviewKind.PlankCarpentry;
            }
            else if (!activeSlot.IsEmpty)
            {
                heldAutoKind = activeSlot.Kind switch
                {
                    InventoryItemKind.TimberPlank or InventoryItemKind.StairKit or InventoryItemKind.ThatchBundle => TimberBuildPreviewKind.PlankCarpentry,
                    InventoryItemKind.WattlePanel => TimberBuildPreviewKind.WattleWall,
                    InventoryItemKind.ModularScaffoldingKit => TimberBuildPreviewKind.WoodScaffolding,
                    InventoryItemKind.SimpleWoodenLadder => TimberBuildPreviewKind.SimpleWoodenLadder,
                    InventoryItemKind.PulleyCraneKit => TimberBuildPreviewKind.GinPoleHoist,
                    InventoryItemKind.DoorKit => TimberBuildPreviewKind.HingedDoor,
                    InventoryItemKind.WindowKit => TimberBuildPreviewKind.WindowShutter,
                    InventoryItemKind.FireplaceChimneyKit => TimberBuildPreviewKind.StoneFireplace,
                    InventoryItemKind.FiredBrick => TimberBuildPreviewKind.FiredBrick,
                    InventoryItemKind.AshlarBlock => TimberBuildPreviewKind.AshlarBlock,
                    InventoryItemKind.AdobeBrick => TimberBuildPreviewKind.AdobeBrick,
                    InventoryItemKind.MortarBucket => TimberBuildPreviewKind.MortarBucket,
                    InventoryItemKind.FreshConcreteBucket => TimberBuildPreviewKind.FreshConcreteBucket,
                    InventoryItemKind.GrobetonLevelingBucket => TimberBuildPreviewKind.GrobetonLevelingBucket,
                    InventoryItemKind.RomanPozzolanaConcreteBucket => TimberBuildPreviewKind.RomanPozzolanaConcreteBucket,
                    InventoryItemKind.HydraulicResonanceConcreteBucket => TimberBuildPreviewKind.HydraulicResonanceConcreteBucket,
                    InventoryItemKind.TimberFormworkBoard => TimberBuildPreviewKind.TimberFormworkBoard,
                    InventoryItemKind.SteelRebarBundle => TimberBuildPreviewKind.SteelRebarBundle,
                    InventoryItemKind.TimberWedgeShoringProp => TimberBuildPreviewKind.TimberWedgeShoringProp,
                    InventoryItemKind.IronScrewJackProp => TimberBuildPreviewKind.IronScrewJackProp,
                    InventoryItemKind.SteelHBeamColumn => TimberBuildPreviewKind.SteelHBeamColumn,
                    InventoryItemKind.SteelXBraceAndDeck => TimberBuildPreviewKind.SteelXBraceAndDeck,
                    InventoryItemKind.SiteTarpaulinShed => TimberBuildPreviewKind.SiteTarpaulinShed,
                    InventoryItemKind.StrawShippingCrate => TimberBuildPreviewKind.StrawShippingCrate,
                    InventoryItemKind.InteriorFurnitureKit => activeSlot.SubId switch
                    {
                        0 => TimberBuildPreviewKind.WallTorchSconce,
                        1 => TimberBuildPreviewKind.SawhorseBench,
                        2 or 5 => TimberBuildPreviewKind.WoodBed,
                        3 => TimberBuildPreviewKind.StorageChest,
                        4 => TimberBuildPreviewKind.TableAndBench,
                        6 => TimberBuildPreviewKind.WallToolAndWeaponRack,
                        7 => TimberBuildPreviewKind.MortarMixingTrough,
                        8 => TimberBuildPreviewKind.FirewoodDryingRack,
                        9 => TimberBuildPreviewKind.HearthPotAndDryingPole,
                        10 => TimberBuildPreviewKind.RainWaterBarrel,
                        11 => TimberBuildPreviewKind.PantryShelfAndJars,
                        12 => TimberBuildPreviewKind.WovenRugAndHideMat,
                        13 => TimberBuildPreviewKind.RootCellarTrapdoor,
                        14 => TimberBuildPreviewKind.OilTallowLamp,
                        15 => TimberBuildPreviewKind.StairRailingSegment,
                        16 => TimberBuildPreviewKind.MechanicalSawmill,
                        _ => TimberBuildPreviewKind.TableAndBench
                    },
                    _ => TimberBuildPreviewKind.None
                };
            }

            if (!holdingAxe)
            {
                if (_wasHoldingAxeLastFrame)
                {
                    // Balta birakildiginda akilli otomatik asistan ve kesim kipine sifirla!
                    _axeAutoAssistEnabled = true;
                    _axeCarpentryMode = Stage1RigidTimberBridge.AxeCarpentryToolMode.TreeAndLooseChop;
                    _axeManualSectorOffset = 0;
                    _lastAimedAxePostIdx = -1;
                }
                if (_axeCarpentryGhostGo != null) _axeCarpentryGhostGo.SetActive(false);
            }
            _wasHoldingAxeLastFrame = holdingAxe;

            TimberBuildPreviewKind effectiveKind = HasActiveToolPreview
                ? _activeKind
                : ((hasRealLog && allowCartLogPreview && !holdingAxe && heldAutoKind == TimberBuildPreviewKind.None)
                    ? TimberBuildPreviewKind.RealLogFromCart
                    : heldAutoKind);
            _isShowingRealLogOrPlankPreviewThisFrame = effectiveKind != TimberBuildPreviewKind.None;

            if (_assembly.Active)
            {
                if (_ghostGo != null) _ghostGo.SetActive(false);
                if (_axeCarpentryGhostGo != null) _axeCarpentryGhostGo.SetActive(false);
                int pct = Mathf.RoundToInt(HandAssemblyProgress01 * 100f);
                hudHint = $"🛠️ Elleriyle {GetKindLabel(_assembly.Kind)} monte ediliyor... %{pct}";
                return false;
            }

            bool shiftHeld = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);

            if (Time.frameCount >= _ignorePlaceUntilFrame && (Input.GetKeyDown(KeyCode.M) || Input.GetMouseButtonDown(2)))
            {
                if (shiftHeld && Input.GetKeyDown(KeyCode.M))
                {
                    _hasManualMeasuredCut = false;
                    ClearSavedCarpentryCutLength();
                    miningCtrl.LastFeedbackText = "📏 Kaydedilmiş kütük ölçüsü temizlendi.";
                    return true;
                }

                Vector3 mOrigin = cam != null ? cam.transform.position : playerTr.position + Vector3.up * 1.5f;
                Vector3 mFwd = cam != null ? cam.transform.forward : playerTr.forward;
                Vector3 measureTarget = mOrigin + mFwd * 3.5f;
                if (rigidTimberBridge.TryRaycastAnyPiece(mOrigin, mFwd, 7.5f, out _, out Vector3 mHit, out _, out _))
                    measureTarget = mHit;
                else if (miningCtrl.HasAimHit && miningCtrl.AimHit.distance <= 7.5f)
                    measureTarget = miningCtrl.AimHit.point;

                if (rigidTimberBridge.TryMeasureAimedPostSpanForCut(measureTarget, out float reqCutLenM, out _, out _, out _, out string measFeedback))
                {
                    _hasManualMeasuredCut = true;
                    SavedCarpentryCutLengthM = reqCutLenM;
                    miningCtrl.LastFeedbackText = measFeedback;
                    return true;
                }
                if (Input.GetKeyDown(KeyCode.M))
                {
                    miningCtrl.LastFeedbackText = measFeedback;
                    return true;
                }
            }

            if (!IsFreeWorldSchoolPreviewKind(effectiveKind))
            {
                _lastLoggedFreePreviewKind = TimberBuildPreviewKind.None;
            }

            if (effectiveKind == TimberBuildPreviewKind.None)
            {
                if (_ghostGo != null) _ghostGo.SetActive(false);
                if (TryFindAimedBlueprint(cam, playerTr, out int aimedIdx, out string aimedBpLbl))
                {
                    if (_axeCarpentryGhostGo != null) _axeCarpentryGhostGo.SetActive(false);
                    PinnedBlueprint bp = _pinnedBlueprints[aimedIdx];
                    BlueprintSlotSpec[] slots = GetSlotsForKind(bp.Kind);
                    int filled = EvaluateSpatialSlots(bp.Kind, bp.Position, bp.YawDeg, looseBuildSystem.SnapshotPointCloud(), _slotFilledScratch, _slotMatchedIdxScratch);
                    string checklist = string.Empty;
                    for (int s = 0; s < slots.Length; s++)
                    {
                        checklist += (s > 0 ? " | " : "") + (_slotFilledScratch[s] ? "✅" : "❌") + slots[s].Label;
                    }
                    hudHint = $"📐 {aimedBpLbl} [{filled}/{slots.Length}]: {checklist}  ([T] Doğrula | [K] Şablonu Kaldır)";
                    return false;
                }

                // 4-KIPLI AKILLI BALTA MARANGOZLUK SISTEMI (Otomatik Asistan + Manuel [V] + 0-Atlama [R]):
                if (holdingAxe && cam != null)
                {
                    bool axeAct = StepAxeCarpentryModesAndHologram(
                        cam, shiftHeld, miningCtrl, holsterCtrl, rigidTimberBridge, collapseBridge, worldChunks, guidedBeamTargetPos, blueprintPlanner, out hudHint);
                    if (string.IsNullOrEmpty(hudHint) && !string.IsNullOrEmpty(guidedHudHint)) hudHint = guidedHudHint;
                    return axeAct;
                }

                if (_axeCarpentryGhostGo != null) _axeCarpentryGhostGo.SetActive(false);
                if (!string.IsNullOrEmpty(guidedHudHint)) hudHint = guidedHudHint;
                return false;
            }
            if (_axeCarpentryGhostGo != null) _axeCarpentryGhostGo.SetActive(false);

            // Iptal ([Sag Tik] / [ESC] / [Q]) — sadece arac onizlemesi icin ([Q] tuketildigi icin eldeki esyayi yere atmaz!)
            bool qCancelPressed = Input.GetKeyDown(KeyCode.Q);
            if (HasActiveToolPreview && (Input.GetMouseButtonDown(1) || Input.GetKeyDown(KeyCode.Escape) || qCancelPressed))
            {
                if (qCancelPressed) ConsumedKeyQThisFrame = true;
                CancelPreview();
                miningCtrl.LastFeedbackText = "Önizleme iptal edildi.";
                return true;
            }

            // [R]: Kalas modunda [Shift+R] egim verir; varsayilan [R] 15° ([Alt+R] 5°, [Ctrl+R] 90°) serbest dondurur!
            if (Input.GetKeyDown(KeyCode.R))
            {
                if (effectiveKind == TimberBuildPreviewKind.PlankCarpentry && shiftHeld)
                {
                    _plankTiltDeg = _plankTiltDeg switch
                    {
                        < 10f => 15f,
                        < 25f => 30f,
                        < 40f => 45f,
                        < 55f => 60f,
                        < 75f => 90f,
                        _ => 0f
                    };
                }
                else if (effectiveKind == TimberBuildPreviewKind.PlankCarpentry)
                {
                    bool ctrlNow = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
                    bool altNow = Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt);
                    float plankYawStep = ctrlNow ? 90f : (altNow ? 5f : 15f);
                    _previewYawDeg = (_previewYawDeg + plankYawStep) % 360f;
                }
                else
                {
                    float stepDeg = shiftHeld ? 5f : 15f;
                    _previewYawDeg = (_previewYawDeg + stepDeg) % 360f;
                }
            }

            // BIRLESIK NISANGAH RAYCAST (Faz M1): Hem voksel zemini hem de RigidTimber direk/kiris/dosemeleri yakalar!
            Vector3 fwdFlat = cam != null ? new Vector3(cam.transform.forward.x, 0f, cam.transform.forward.z).normalized : playerTr.forward;
            if (fwdFlat.sqrMagnitude < 1e-4f) fwdFlat = Vector3.forward;

            float bestDist = 7.5f;
            Vector3 targetPos = playerTr.position + fwdFlat * 3.2f;
            Vector3 targetHitNormal = Vector3.up;
            bool hitTimber = false;
            bool hitTerrainInRange = false;
            int hitTimberIdx = -1;

            if (miningCtrl.HasAimHit && miningCtrl.AimHit.distance <= bestDist)
            {
                bestDist = miningCtrl.AimHit.distance;
                targetPos = miningCtrl.AimHit.point;
                targetHitNormal = miningCtrl.AimHit.normal;
                hitTerrainInRange = true;
            }
            if (cam != null && rigidTimberBridge.TryRaycastAnyPiece(
                    cam.transform.position, cam.transform.forward, bestDist, out int tIdx, out Vector3 tHitPt, out Vector3 tHitNormal, out float tDist))
            {
                bestDist = tDist;
                targetPos = tHitPt;
                targetHitNormal = tHitNormal;
                hitTimber = true;
                hitTimberIdx = tIdx;
            }
            int usedHitTimberIdx = hitTimber ? hitTimberIdx : -1;
            if (effectiveKind != TimberBuildPreviewKind.PlankCarpentry)
            {
                _isHoldingPlankAtTarget = false;
                _isHoldingPlankFastenedAlready = false;
                _manualPinCount = 0;
                HidePlankNailHelperVisuals();
            }
            else if (_plankCarpentryMode != 1)
            {
                bool hitAnySurface = hitTimber || hitTerrainInRange;
                bool hasActiveDag = blueprintPlanner != null && blueprintPlanner.DependencyDag.NodeCount > 0;
                if (!_isHoldingPlankAtTarget && !hitAnySurface && !hasActiveDag)
                {
                    if (_ghostGo != null) _ghostGo.SetActive(false);
                    HidePlankNailHelperVisuals();
                    hudHint = string.Empty;
                    return false;
                }
                return StepUniversalPlankCarpentryPreviewAndFastening(
                    cam, targetPos, usedHitTimberIdx, hitAnySurface, shiftHeld, miningCtrl, rigidTimberBridge, holsterCtrl,
                    worldChunks, sharedVoxelMat, blueprintPlanner, out hudHint);
            }
            else
            {
                HidePlankNailHelperVisuals();
            }

            // A-FREE) SERBEST DUNYA EKOL & SANTIYE ELEMANLARI 1:1 CANLI 3B HAYALET ONIZLEME ([R2-PREVIEW])
            if (IsFreeWorldSchoolPreviewKind(effectiveKind))
            {
                StepFreeWorldSchoolPiecePreview(
                    effectiveKind,
                    activeSlot.Kind,
                    cam,
                    playerTr,
                    fwdFlat,
                    bestDist,
                    targetPos,
                    targetHitNormal,
                    hitTerrainInRange,
                    hitTimber,
                    usedHitTimberIdx,
                    rigidTimberBridge,
                    holsterCtrl,
                    worldChunks,
                    out hudHint);
                return false;
            }

            // A0) ILKEL ORGU DUVAR (WATTLE WALL PANEL — Oluksuz direkler arasi hafif duvar!)
            if (effectiveKind == TimberBuildPreviewKind.WattleWall)
            {
                bool canWattle = rigidTimberBridge.TryPlacePrimitiveWattleWall(
                    targetPos, executePlace: false, sharedVoxelMat, blueprintPlanner, worldChunks,
                    out Vector3 wPos, out Quaternion wRot, out Vector3 wSize, out hudHint);

                if (canWattle && rigidTimberBridge.TryCheckUniversal3DSatCollision(
                        wPos, wRot, new Vector3(wSize.x * 0.44f, wSize.y * 0.44f, Mathf.Max(0.25f, wSize.z * 0.40f)),
                        -1, ignoreFlatDecksAndRoof: false, out _, out _, out string watHit))
                {
                    canWattle = false;
                    hudHint = $"⛔ Dal Örgü Duvar mevcut parça ({watHit}) içine giremez!";
                }

                bool isGableWattle = hudHint.Contains("ÜÇGEN DAL ÖRGÜ");
                if (canWattle && !isGableWattle && !holsterCtrl.IsCreativeMode &&
                    holsterCtrl.InventoryUi.CountItemInInventory(InventoryItemKind.PlantFiber, 0, ignoreSubId: true) < 1)
                {
                    canWattle = false;
                    hudHint = "🌿 Dal örgü duvarı direklere bağlamak için çantada 1× Bitki Lifi gerekir!";
                }
                if (isGableWattle && !holsterCtrl.IsCreativeMode)
                {
                    var watCost = Stratocraft.Physics.RigidTimber.GableRoofClosureMath.GetSurvivalCost(
                        Stratocraft.Physics.RigidTimber.GableClosureMethod.WattleAndDaubInfill);
                    hudHint += $" | Maliyet: {watCost.WattleCount}× Panel + {watCost.StickCount}× Dal";
                }

                EnsurePlankGhostVisual(wSize);
                SetGhostTintColor(canWattle
                    ? new Color(0.32f, 0.94f, 0.48f, 0.62f)
                    : new Color(0.96f, 0.65f, 0.22f, 0.56f));
                if (_ghostGo != null)
                {
                    _ghostGo.SetActive(true);
                    _ghostGo.transform.position = wPos;
                    _ghostGo.transform.rotation = wRot;
                }

                if (Time.frameCount >= _ignorePlaceUntilFrame && Input.GetMouseButtonDown(0))
                {
                    if (!canWattle)
                    {
                        miningCtrl.LastFeedbackText = hudHint;
                        return true;
                    }
                    if (!holsterCtrl.IsCreativeMode)
                    {
                        if (isGableWattle)
                        {
                            var watCost = Stratocraft.Physics.RigidTimber.GableRoofClosureMath.GetSurvivalCost(
                                Stratocraft.Physics.RigidTimber.GableClosureMethod.WattleAndDaubInfill);
                            int haveW = holsterCtrl.InventoryUi.CountItemInInventory(InventoryItemKind.WattlePanel, 0, ignoreSubId: true);
                            int haveS = holsterCtrl.InventoryUi.CountItemInInventory(InventoryItemKind.Stick, 0, ignoreSubId: true);
                            if (haveW < watCost.WattleCount || haveS < watCost.StickCount)
                            {
                                miningCtrl.LastFeedbackText = $"🌿 Üçgen Dal Örgü Kalkan için {watCost.WattleCount}× Örgü Paneli + {watCost.StickCount}× Dal gerekir (Panel:{haveW}/{watCost.WattleCount}, Dal:{haveS}/{watCost.StickCount})!";
                                return true;
                            }
                            holsterCtrl.InventoryUi.TryConsumeItemFromInventory(InventoryItemKind.WattlePanel, 0, watCost.WattleCount, miningCtrl, ignoreSubId: true);
                            holsterCtrl.InventoryUi.TryConsumeItemFromInventory(InventoryItemKind.Stick, 0, watCost.StickCount, miningCtrl, ignoreSubId: true);
                        }
                        else if (!holsterCtrl.InventoryUi.TryConsumeActiveHotbarSlot(1) &&
                                 !holsterCtrl.InventoryUi.TryConsumeItemFromInventory(InventoryItemKind.WattlePanel, 0, 1, miningCtrl, ignoreSubId: true))
                        {
                            miningCtrl.LastFeedbackText = "🌿 Örgü Duvar Paneli kalmadı! ([I] Bez Örtü: 4 Dal + 2 Lif = 2× Panel)";
                            return true;
                        }
                    }
                    rigidTimberBridge.TryPlacePrimitiveWattleWall(
                        targetPos, executePlace: true, sharedVoxelMat, blueprintPlanner, worldChunks,
                        out _, out _, out _, out string placedWattleMsg);
                    holsterCtrl.ApplySelectedInventoryHotbarSlot(miningCtrl);
                    miningCtrl.LastFeedbackText = placedWattleMsg;
                    return true;
                }
                return false;
            }

            // A) TIMBER PLANK / OMUZ UZUN KALAS / STAIR KIT / THATCH BUNDLE (TEK TIP TEKIL KALAS + MERTEK/KENAR KILITLEME!)
            if (effectiveKind == TimberBuildPreviewKind.PlankCarpentry)
            {
                bool nearHalfStair = holdingPlank && rigidTimberBridge.HasHalfStairStringerNear(targetPos, 2.4f);
                int activePlankMode = (holdingStairKit || nearHalfStair) ? 1 : (_plankCarpentryMode == 3 ? 3 : (_plankCarpentryMode == 2 ? 2 : 0));
                bool isThatchRoof = holdingThatch && activePlankMode != 1;
                bool carryingShoulderPlanks = holsterCtrl.IsCarryingLongPlanks && activeSlot.IsEmpty;
                float availPlankLen = (holdingStairKit && holsterCtrl.IsCreativeMode)
                    ? 6.0f
                    : (carryingShoulderPlanks
                        ? holsterCtrl.ShoulderPlankLengths[holsterCtrl.ShoulderPlankCount - 1]
                        : (isThatchRoof ? 1.75f : 2.20f));

                Vector3 rayOrigin = cam != null ? cam.transform.position : playerTr.position + Vector3.up * 1.5f;
                Vector3 rayDir = cam != null ? cam.transform.forward : playerTr.forward;
                int directHitIdx = hitTimber ? hitTimberIdx : -1;

                bool canPlaceCarpentry = rigidTimberBridge.TryEvaluateAndPlacePlankCarpentry(
                    activePlankMode,
                    targetPos,
                    _previewYawDeg,
                    executePlace: false,
                    sharedVoxelMat,
                    worldChunks,
                    out Vector3 pPos,
                    out Quaternion pRot,
                    out Vector3 pSize,
                    out hudHint,
                    isThatchRoof: isThatchRoof,
                    manualTiltDeg: _plankTiltDeg,
                    availablePlankLengthM: availPlankLen,
                    rayOrigin: rayOrigin,
                    rayDir: rayDir,
                    directHitPieceIdx: directHitIdx);

                if (activePlankMode == 1 && !holsterCtrl.IsCreativeMode)
                    hudHint += " | Maliyet: 1× Merdiven Kiti";
                else if (carryingShoulderPlanks)
                    hudHint += $" | Omuzda Kalas: {holsterCtrl.ShoulderPlankCount}/3 ({availPlankLen:F2}m)";
                else if (!holsterCtrl.IsCreativeMode)
                    hudHint += isThatchRoof ? " | Maliyet: 1× Saz Demeti" : $" | Maliyet: 1× Kalas (Eğim:{_plankTiltDeg:0}° [Shift+R])";

                EnsurePlankGhostVisual(pSize);
                SetGhostTintColor(canPlaceCarpentry
                    ? new Color(0.38f, 0.92f, 0.52f, 0.56f)
                    : new Color(0.96f, 0.25f, 0.20f, 0.62f));
                if (_ghostGo != null)
                {
                    _ghostGo.SetActive(true);
                    _ghostGo.transform.position = pPos;
                    _ghostGo.transform.rotation = pRot;
                }

                if (Time.frameCount >= _ignorePlaceUntilFrame && Input.GetMouseButtonDown(0))
                {
                    if (!canPlaceCarpentry)
                    {
                        miningCtrl.LastFeedbackText = hudHint;
                        return true;
                    }
                    if (!holsterCtrl.IsCreativeMode)
                    {
                        var ui = holsterCtrl.InventoryUi;
                        if (activePlankMode == 1)
                        {
                            if (nearHalfStair && !holdingStairKit)
                            {
                                if (ui.CountItemInInventory(InventoryItemKind.TimberPlank, 0, ignoreSubId: true) < 4 ||
                                    !ui.TryConsumeItemFromInventory(InventoryItemKind.TimberPlank, 0, 4, miningCtrl, ignoreSubId: true))
                                {
                                    miningCtrl.LastFeedbackText = "🪜 Merdiven basamaklarını çakmak için 4× Kalas gerekir!";
                                    return true;
                                }
                            }
                            else
                            {
                                bool hasStairKit = holdingStairKit
                                    ? ui.TryConsumeActiveHotbarSlot(1)
                                    : ui.TryConsumeItemFromInventory(InventoryItemKind.StairKit, 0, 1, miningCtrl, ignoreSubId: true);
                                if (!hasStairKit)
                                {
                                    miningCtrl.LastFeedbackText = "🪜 Kat merdiveni kurmak için önce Bıçkı Sehpasında Kat Merdiveni Kiti (6 Kalas + 2 Dal + 2 Lif) üretmelisin!";
                                    return true;
                                }
                            }
                        }
                        else if (carryingShoulderPlanks)
                        {
                            // Omuzdaki uzun kalasi kullan (kalan artigi offcut olarak hesaplanacak)
                        }
                        else if (isThatchRoof)
                        {
                            if (ui.CountItemInInventory(InventoryItemKind.ThatchBundle, 0, ignoreSubId: true) < 1 ||
                                !ui.TryConsumeItemFromInventory(InventoryItemKind.ThatchBundle, 0, 1, miningCtrl, ignoreSubId: true))
                            {
                                miningCtrl.LastFeedbackText = "🌿 Saz yerleştirmek için en az 1× Saz Demeti gerekir!";
                                return true;
                            }
                        }
                        else
                        {
                            if (ui.CountItemInInventory(InventoryItemKind.TimberPlank, 0, ignoreSubId: true) < 1 ||
                                !ui.TryConsumeItemFromInventory(InventoryItemKind.TimberPlank, 0, 1, miningCtrl, ignoreSubId: true))
                            {
                                miningCtrl.LastFeedbackText = "⚠️ Bunun için omuzda uzun kalas veya en az 1× Kalas gerekir! (Bıçkı Sehpası [E])";
                                return true;
                            }
                        }
                    }

                    rigidTimberBridge.TryEvaluateAndPlacePlankCarpentry(
                        activePlankMode, targetPos, _previewYawDeg, executePlace: true, sharedVoxelMat, worldChunks,
                        out _, out _, out _, out string placedPlankMsg,
                        isThatchRoof: isThatchRoof, manualTiltDeg: _plankTiltDeg, availablePlankLengthM: availPlankLen,
                        rayOrigin: rayOrigin, rayDir: rayDir, directHitPieceIdx: directHitIdx);

                    if (carryingShoulderPlanks && !holsterCtrl.IsCreativeMode &&
                        holsterCtrl.TryPopShoulderPlank(out float poppedLen, out byte poppedMat))
                    {
                        TimberWoodSpecies plankSp = WoodSpeciesPhysicsLut.FromMaterialIdOrDefault(poppedMat, TimberWoodSpecies.Pine);
                        var sourceBoardSpec = new TimberBoardSpec(plankSp, 0.15f, 0.03f, poppedLen, 0.20f, (byte)TimberMillingTier.FrameSaw);
                        bool hasPhysicalRemainder = TimberCrossSectionPlanner.EvaluateBoardTrimRemainder(
                            in sourceBoardSpec,
                            rigidTimberBridge.LastConsumedPlankSpanLengthM,
                            out TimberBoardSpec remainderBoard,
                            out int offcutFirewoodCount);
                        if (hasPhysicalRemainder)
                        {
                            Vector3 dropF = new Vector3(playerTr.forward.x, 0f, playerTr.forward.z).normalized;
                            if (dropF.sqrMagnitude < 1e-4f) dropF = Vector3.forward;
                            byte dropMat = poppedMat != 0 ? poppedMat : WoodSpeciesPhysicsLut.ToMaterialId(plankSp);
                            collapseBridge.SpawnExactLengthFallenPlank(
                                playerTr.position + dropF * 1.1f + Vector3.up * 0.35f,
                                dropF,
                                dropMat,
                                remainderBoard.LengthM,
                                sharedVoxelMat,
                                remainderBoard.WidthM,
                                remainderBoard.ThicknessM,
                                remainderBoard.Moisture01,
                                remainderBoard.MillingTier);
                            placedPlankMsg += $" (Artan {remainderBoard.LengthM:F2}m fiziksel kısa tahta yere bırakıldı!)";
                        }
                        else if (offcutFirewoodCount > 0)
                        {
                            byte fireMat = poppedMat != 0 ? poppedMat : MaterialIdCatalog.OakWood;
                            holsterCtrl.InventoryUi.TryAddHarvestedWorldItem(InventoryItemKind.SplitFirewood, fireMat, offcutFirewoodCount, miningCtrl);
                            placedPlankMsg += $" (Artan <0.50m parça -> +{offcutFirewoodCount}× Yakacak Odun)";
                        }
                    }

                    holsterCtrl.ApplySelectedInventoryHotbarSlot(miningCtrl);
                    miningCtrl.LastFeedbackText = placedPlankMsg;
                    return true;
                }
                return false;
            }

            // B) [T] -> [7] SANTIYE VE EV-ICI PLANLARI (2./3. kat dosemesini, ust uste iskeleyi ve pencere yuksekligini tanir — Faz M5)
            bool snappedToScaffoldTop = false;
            float ladderYawDeg = (Mathf.Atan2(fwdFlat.x, fwdFlat.z) * Mathf.Rad2Deg + _previewYawDeg) % 360f;
            bool ladderSnappedToWall = false;
            if (effectiveKind != TimberBuildPreviewKind.RealLogFromCart)
            {
                if (effectiveKind == TimberBuildPreviewKind.SimpleWoodenLadder)
                {
                    if ((hitTimber || hitTerrainInRange) && Mathf.Abs(targetHitNormal.y) < 0.55f)
                    {
                        Vector3 wallOutXZ = new Vector3(targetHitNormal.x, 0f, targetHitNormal.z);
                        if (wallOutXZ.sqrMagnitude > 0.04f)
                        {
                            wallOutXZ.Normalize();
                            ladderYawDeg = (Mathf.Atan2(-wallOutXZ.x, -wallOutXZ.z) * Mathf.Rad2Deg + 360f) % 360f;
                            targetPos.x += wallOutXZ.x * 0.40f;
                            targetPos.z += wallOutXZ.z * 0.40f;
                            ladderSnappedToWall = true;
                        }
                    }
                }
                else if (effectiveKind == TimberBuildPreviewKind.WoodScaffolding)
                {
                    bool foundScaffoldCand = siteRigCtrl.TrySampleSupportingScaffoldTopY(targetPos, out float scafTopY, out Vector3 scafXZ);
                    if (!foundScaffoldCand && cam != null)
                    {
                        Vector3 rOrig = cam.transform.position;
                        Vector3 rDir = cam.transform.forward;
                        float bestScore = float.MaxValue;
                        for (int probeStep = 0; probeStep < 5; probeStep++)
                        {
                            float d = 1.5f + probeStep * 1.25f;
                            Vector3 probe = rOrig + rDir * d;
                            if (siteRigCtrl.TrySampleSupportingScaffoldTopY(probe, out float candTopY, out Vector3 candXZ))
                            {
                                float dx = probe.x - candXZ.x;
                                float dz = probe.z - candXZ.z;
                                float score = dx * dx + dz * dz;
                                if (score < bestScore)
                                {
                                    bestScore = score;
                                    scafTopY = candTopY;
                                    scafXZ = candXZ;
                                    foundScaffoldCand = true;
                                }
                            }
                        }
                    }

                    if (foundScaffoldCand)
                    {
                        bool shouldStack = false;
                        if (cam != null)
                        {
                            Vector3 rOrig = cam.transform.position;
                            Vector3 rDir = cam.transform.forward;
                            Vector3 toColXZ = new Vector3(scafXZ.x - rOrig.x, 0f, scafXZ.z - rOrig.z);
                            Vector3 dirXZ = new Vector3(rDir.x, 0f, rDir.z);
                            float dirXZSq = dirXZ.sqrMagnitude;
                            float tRay = dirXZSq > 1e-5f
                                ? Mathf.Clamp(Vector3.Dot(toColXZ, dirXZ) / dirXZSq, 0.4f, 7.5f)
                                : 3.2f;
                            Vector3 rayAtCol = rOrig + rDir * tRay;
                            bool insideColumnFootprint =
                                Mathf.Abs(rayAtCol.x - scafXZ.x) <= 1.25f &&
                                Mathf.Abs(rayAtCol.z - scafXZ.z) <= 1.25f;
                            if (insideColumnFootprint &&
                                rayAtCol.y >= scafTopY - 1.45f &&
                                rayAtCol.y <= scafTopY + 1.50f)
                            {
                                shouldStack = true;
                            }
                        }

                        if (!shouldStack &&
                            Mathf.Abs(targetPos.x - scafXZ.x) <= 1.15f &&
                            Mathf.Abs(targetPos.z - scafXZ.z) <= 1.15f &&
                            targetPos.y >= scafTopY - 1.35f)
                        {
                            shouldStack = true;
                        }

                        if (shouldStack)
                        {
                            targetPos = new Vector3(scafXZ.x, scafTopY, scafXZ.z);
                            snappedToScaffoldTop = true;
                        }
                    }
                }

                if (!snappedToScaffoldTop)
                {
                    if (effectiveKind == TimberBuildPreviewKind.WindowShutter && hitTimber)
                    {
                        targetPos.y = Mathf.Max(targetPos.y, playerTr.position.y + 0.9f);
                    }
                    else if (effectiveKind == TimberBuildPreviewKind.WallTorchSconce && hitTimber)
                    {
                        targetPos.y = Mathf.Max(targetPos.y, playerTr.position.y + 1.45f);
                    }
                    else if (worldChunks != null)
                    {
                        float refY = Mathf.Max(playerTr.position.y, targetPos.y) + 2.5f;
                        float yC = Stage1LogArchCartController.SampleTerrainY(worldChunks, targetPos.x, targetPos.z, refY);
                        float y1 = Stage1LogArchCartController.SampleTerrainY(worldChunks, targetPos.x + 0.65f, targetPos.z, refY);
                        float y2 = Stage1LogArchCartController.SampleTerrainY(worldChunks, targetPos.x - 0.65f, targetPos.z, refY);
                        float y3 = Stage1LogArchCartController.SampleTerrainY(worldChunks, targetPos.x, targetPos.z + 0.65f, refY);
                        float y4 = Stage1LogArchCartController.SampleTerrainY(worldChunks, targetPos.x, targetPos.z - 0.65f, refY);
                        float terrainMax = Mathf.Max(yC, Mathf.Max(Mathf.Max(y1, y2), Mathf.Max(y3, y4)));
                        if (rigidTimberBridge.TrySampleSupportingFloorTopY(targetPos.x, targetPos.z, refY, out float deckTopY) && deckTopY > terrainMax + 0.2f)
                        {
                            targetPos.y = deckTopY;
                        }
                        else
                        {
                            targetPos.y = terrainMax;
                        }
                    }
                    else
                    {
                        targetPos.y = playerTr.position.y;
                    }
                }
            }

            // C) GERCEK KUTUK YERLESTIRME + OTOMATIK BAGLAM + KAPI/PENCERE BOSLUGU KORUMA
            Vector3 logRayOrig = cam != null ? cam.transform.position : playerTr.position + Vector3.up * 1.55f;
            Vector3 logRayDir = cam != null ? cam.transform.forward : playerTr.forward;
            bool effectiveVertical = logSourceKind == 3 ? false : _logVerticalMode;
            bool snappedToBlueprintPost = false;
            bool snappedToOpeningFrame = false;
            bool snappedOpeningIsWindow = false;
            bool jumpedOverOpening = false;
            bool jumpedOpeningIsWindow = false;
            bool hasProbedHorizEval = false;
            Stage1RigidTimberBridge.HorizontalPlacementEval horizEval = default;
            float ghostLen = hasRealLog ? availLogLen : 4.5f;
            Color ghostTint = snappedToScaffoldTop
                ? new Color(0.24f, 0.96f, 0.48f, 0.72f)
                : new Color(0.96f, 0.84f, 0.42f, 0.58f);

            if ((effectiveKind == TimberBuildPreviewKind.HingedDoor || effectiveKind == TimberBuildPreviewKind.WindowShutter) &&
                blueprintPlanner != null &&
                blueprintPlanner.TryFindOpeningCoveringBay(targetPos, 2.35f, out bool opIsWin, out Vector3 opBase, out float opClrMinY, out _, out float opYaw, out _) &&
                opIsWin == (effectiveKind == TimberBuildPreviewKind.WindowShutter))
            {
                targetPos = new Vector3(opBase.x, opIsWin ? opClrMinY : opBase.y, opBase.z);
                _previewYawDeg = opYaw;
                snappedToOpeningFrame = true;
                snappedOpeningIsWindow = opIsWin;
                ghostTint = new Color(0.24f, 0.96f, 0.48f, 0.72f);
            }
            else if (effectiveKind == TimberBuildPreviewKind.RealLogFromCart && _logAutoOrientMode && logSourceKind != 3)
            {
                // Akilli Otomatik Yon: Wave 4 DAG aktifken YALNIZCA cukuru kazilmis ReadyToBuild direge dikey kilitlenir!
                if (blueprintPlanner != null &&
                    blueprintPlanner.TryFindBestReadyPost(targetPos, 1.45f, out Vector3 bpPostBase, out _, out _))
                {
                    effectiveVertical = true;
                    targetPos = bpPostBase;
                    snappedToBlueprintPost = true;
                    ghostTint = new Color(0.24f, 0.96f, 0.48f, 0.72f);
                }
                else
                {
                    // Yatay duvar/kiris DAG yuvasi yakinsa hedefi alt sira yuvasi (slotY ve aciklik merkezi) uzerine cek!
                    if (blueprintPlanner != null &&
                        blueprintPlanner.DependencyDag.NodeCount > 0 &&
                        blueprintPlanner.TrySelectBestReadyTarget(logRayOrig, logRayDir, targetPos, DagRequiredTool.TimberLog, out BlueprintDagNode readyLogNode, out bool isMatch) &&
                        isMatch &&
                        (readyLogNode.Layer == DagLayer.L2a_WallLog || readyLogNode.Layer == DagLayer.L2b_FloorBeamOrPlate))
                    {
                        Vector3 nodePos = new Vector3(readyLogNode.WorldPosition.X, readyLogNode.WorldPosition.Y, readyLogNode.WorldPosition.Z);
                        float distToTarget = Vector3.Distance(targetPos, nodePos);
                        float projAlongRay = Vector3.Dot(nodePos - logRayOrig, logRayDir);
                        float rayPerpDist = (projAlongRay > 0.35f && projAlongRay <= 7.5f)
                            ? Vector3.Distance(logRayOrig + logRayDir * projAlongRay, nodePos)
                            : float.MaxValue;
                        if (distToTarget <= 1.25f || rayPerpDist <= 0.75f)
                        {
                            targetPos = nodePos;
                        }
                    }

                    Stage1RigidTimberBridge.HorizontalPlacementEval probeEval =
                        rigidTimberBridge.EvaluateSmartHorizontalPlacement(targetPos, _previewYawDeg, availLogLen, availLogDiam, worldChunks, availLogTenonMask);
                    horizEval = probeEval;
                    hasProbedHorizEval = true;
                    effectiveVertical = probeEval.Mode == Stage1RigidTimberBridge.HorizontalSnapMode.FreeGroundSill ||
                                        probeEval.Mode == Stage1RigidTimberBridge.HorizontalSnapMode.BlockedUnsupportedAir;
                }
            }

            if (!snappedToOpeningFrame && !snappedToBlueprintPost && effectiveKind == TimberBuildPreviewKind.RealLogFromCart && effectiveVertical &&
                blueprintPlanner != null &&
                blueprintPlanner.TryFindBestReadyPost(targetPos, 1.45f, out Vector3 bpPostBase2, out _, out _))
            {
                targetPos = bpPostBase2;
                snappedToBlueprintPost = true;
                ghostTint = new Color(0.24f, 0.96f, 0.48f, 0.72f);
            }
            else if (!snappedToOpeningFrame && effectiveKind == TimberBuildPreviewKind.RealLogFromCart && !effectiveVertical)
            {
                if (!hasProbedHorizEval)
                {
                    horizEval = rigidTimberBridge.EvaluateSmartHorizontalPlacement(targetPos, _previewYawDeg, availLogLen, availLogDiam, worldChunks, availLogTenonMask);
                }
                if (blueprintPlanner != null &&
                    blueprintPlanner.TryFindOpeningCoveringBay(horizEval.CenterPos, 1.35f, out bool openIsWin, out Vector3 openBase, out float clrMinY, out float clrMaxY, out float openYawDeg, out float openSpan) &&
                    horizEval.Mode is Stage1RigidTimberBridge.HorizontalSnapMode.GroovedPostInfill
                        or Stage1RigidTimberBridge.HorizontalSnapMode.BlockedMissingTenonEnds
                        or Stage1RigidTimberBridge.HorizontalSnapMode.BlockedMissingGroove
                        or Stage1RigidTimberBridge.HorizontalSnapMode.BlockedTooShort &&
                    horizEval.CenterPos.y >= clrMinY && horizEval.CenterPos.y <= clrMaxY)
                {
                    // Yalnizca acikligin gercek teget/normal kutusu icindeyse ust lentoya zipla (yandaki saglam duvar kapiya atlamaz!)
                    float openYawRad = openYawDeg * Mathf.Deg2Rad;
                    Vector3 openTangent = new Vector3(Mathf.Sin(openYawRad), 0f, Mathf.Cos(openYawRad));
                    Vector3 openNormal = new Vector3(openTangent.z, 0f, -openTangent.x);
                    Vector3 openDelta = horizEval.CenterPos - openBase;
                    openDelta.y = 0f;
                    float along = Vector3.Dot(openDelta, openTangent);
                    float perp = Vector3.Dot(openDelta, openNormal);
                    float openingHalfSpan = Mathf.Clamp(openSpan * 0.5f, 0.45f, 0.85f);
                    if (Mathf.Abs(along) <= openingHalfSpan + 0.10f && Mathf.Abs(perp) <= 0.65f)
                    {
                        targetPos.y = clrMaxY + availLogDiam * 0.55f;
                        horizEval = rigidTimberBridge.EvaluateSmartHorizontalPlacement(targetPos, _previewYawDeg, availLogLen, availLogDiam, worldChunks, availLogTenonMask);
                        jumpedOverOpening = true;
                        jumpedOpeningIsWindow = openIsWin;
                    }
                }

                bool rafterNeedsMaterials =
                    !holsterCtrl.IsCreativeMode &&
                    horizEval.Mode == Stage1RigidTimberBridge.HorizontalSnapMode.InclinedRafter;
                int haveRafterFiber = rafterNeedsMaterials ? holsterCtrl.InventoryUi.CountItemInInventory(InventoryItemKind.PlantFiber, 0, ignoreSubId: true) : 1;
                int haveRafterSticks = rafterNeedsMaterials ? holsterCtrl.InventoryUi.CountItemInInventory(InventoryItemKind.Stick, 0, ignoreSubId: true) : 1;
                bool hasRafterBinders = !rafterNeedsMaterials || (haveRafterFiber >= 1 && haveRafterSticks >= 1);

                ghostLen = Mathf.Max(0.6f, horizEval.ClearBodyLengthM);
                ghostTint = (!horizEval.CanPlace || !hasRafterBinders)
                    ? new Color(0.96f, 0.22f, 0.18f, 0.70f)
                    : (horizEval.Mode == Stage1RigidTimberBridge.HorizontalSnapMode.FreeGroundSill
                        ? new Color(0.96f, 0.84f, 0.42f, 0.58f)
                        : new Color(0.30f, 0.94f, 0.48f, 0.64f));
            }

            EnsureGhostVisual(effectiveKind, ghostLen, effectiveVertical);
            SetGhostTintColor(ghostTint);
            if (_ghostGo != null)
            {
                _ghostGo.SetActive(true);
                if (effectiveKind == TimberBuildPreviewKind.RealLogFromCart)
                {
                    if (effectiveVertical)
                    {
                        _ghostGo.transform.position = targetPos + Vector3.up * (availLogLen * 0.5f);
                        _ghostGo.transform.rotation = Quaternion.Euler(0f, _previewYawDeg, 0f);
                    }
                    else if (horizEval.Mode == Stage1RigidTimberBridge.HorizontalSnapMode.InclinedRafter &&
                             (horizEval.EndPosB - horizEval.EndPosA).sqrMagnitude > 1e-4f)
                    {
                        _ghostGo.transform.position = horizEval.CenterPos;
                        _ghostGo.transform.rotation = Quaternion.FromToRotation(Vector3.up, (horizEval.EndPosB - horizEval.EndPosA).normalized);
                    }
                    else if (horizEval.Mode == Stage1RigidTimberBridge.HorizontalSnapMode.GableBevelLog &&
                             horizEval.EndPosB.sqrMagnitude > 1e-4f)
                    {
                        _ghostGo.transform.position = horizEval.CenterPos;
                        _ghostGo.transform.rotation = Quaternion.LookRotation(horizEval.EndPosB.normalized, Vector3.up) * Quaternion.Euler(90f, 0f, 0f);
                    }
                    else
                    {
                        _ghostGo.transform.position = horizEval.CenterPos;
                        _ghostGo.transform.rotation = Quaternion.Euler(0f, horizEval.YawDeg, 0f) * Quaternion.Euler(0f, 0f, 90f);
                    }
                }
                else if (effectiveKind == TimberBuildPreviewKind.SimpleWoodenLadder)
                {
                    _ghostGo.transform.position = targetPos;
                    _ghostGo.transform.rotation = Quaternion.Euler(0f, ladderYawDeg, 0f);
                    if (ladderSnappedToWall)
                    {
                        SetGhostTintColor(new Color(0.24f, 0.96f, 0.48f, 0.72f));
                    }
                }
                else
                {
                    _ghostGo.transform.position = targetPos;
                    _ghostGo.transform.rotation = Quaternion.Euler(0f, _previewYawDeg, 0f);
                }
            }

            string srcTag = logSourceKind == 2 ? "Omuzdan" : (logSourceKind == 3 ? "Rampa/Vinç Askısından" : "Arabadan");
            if (effectiveKind == TimberBuildPreviewKind.RealLogFromCart)
            {
                if (effectiveVertical)
                {
                    hudHint = snappedToBlueprintPost
                        ? $"🎯 PLAN DİREĞİNE TAM KİLİTLİ ({availLogLen:F2}m — {srcTag}) | [Sol Tık] Tam Yerine Dik | [V Basılı Tut] Çark"
                        : $"🪵 ANA DİREK DİKME ({availLogLen:F2}m — {srcTag}) | [V Basılı Tut] Çark (Yatay/Otomatik) | [Sol Tık] Dik";
                }
                else
                {
                    int carvedTenonCnt = (availLogTenonMask & 1) + ((availLogTenonMask >> 1) & 1);
                    string openingPrefix = jumpedOverOpening && horizEval.CanPlace
                        ? (jumpedOpeningIsWindow
                            ? "🪟 PENCERE BOŞLUĞU KORUNDU (Üst Lento olarak oturacak!) | "
                            : "🚪 KAPI BOŞLUĞU KORUNDU (Üst Lento olarak oturacak!) | ")
                        : string.Empty;
                    hudHint = openingPrefix + (horizEval.Mode switch
                    {
                        Stage1RigidTimberBridge.HorizontalSnapMode.BlockedMissingGroove =>
                            "⛔ OLUK AÇILMAMIŞ! İç içe geçme yasak — önce [2] Balta ile direklere Dikey Oluk (veya Tepe Beşiği) açın!",
                        Stage1RigidTimberBridge.HorizontalSnapMode.BlockedTooShort =>
                            $"⛔ KÜTÜK KISA GELİYOR! Eldeki: {availLogLen:F2}m < Gerekli: {horizEval.RequiredTotalCutM:F2}m — daha uzun kütük getirin!",
                        Stage1RigidTimberBridge.HorizontalSnapMode.BlockedMissingTenonEnds =>
                            $"⛔ KÜTÜK UÇLARI YONTULMAMIŞ! ({carvedTenonCnt}/2) — Duvar oluğu için iki ucuna [2] Balta ile Zıvana Dili yont (Tepe Beşiğinde gerekmez)!",
                        Stage1RigidTimberBridge.HorizontalSnapMode.BlockedUnsupportedAir =>
                            "❌ HAVADA DURAMAZ! Zemine veya iki direk/kiriş desteğine bakarak yerleştir ([V Basılı Tut] Çark).",
                        Stage1RigidTimberBridge.HorizontalSnapMode.TopSaddleBeam =>
                            $"✅ TEPE KİRİŞ BEŞİĞİNE KİLİTLİ ({srcTag}): {horizEval.ClearBodyLengthM:F2}m zıvanasız oturacak | [Sol Tık] Koy",
                        Stage1RigidTimberBridge.HorizontalSnapMode.GableBevelLog =>
                            (!holsterCtrl.IsCreativeMode &&
                             holsterCtrl.InventoryUi.CountItemInInventory(InventoryItemKind.PlantFiber, 0, ignoreSubId: true) < 2)
                                ? "⚠️ Açılı kalkan kütüğü yosun derzi için çantada en az 2× Bitki Lifi gerekir!"
                                : $"✅ AÇILI KALKAN KÜTÜĞÜ #{horizEval.CourseNumber} ({srcTag}): {horizEval.ClearBodyLengthM:F2}m (30° açılı kesim + 2× Lif, artan düşer) | [Sol Tık] Çak",
                        Stage1RigidTimberBridge.HorizontalSnapMode.InclinedRafter =>
                            (!holsterCtrl.IsCreativeMode &&
                             (holsterCtrl.InventoryUi.CountItemInInventory(InventoryItemKind.PlantFiber, 0, ignoreSubId: true) < 1 ||
                              holsterCtrl.InventoryUi.CountItemInInventory(InventoryItemKind.Stick, 0, ignoreSubId: true) < 1))
                                ? "⚠️ Merteği bağlamak için çantada 1x Bitki Lifi (halat sargısı) + 1x Dal (ahşap kavela pimi) gerekir! (Demir gerektirmez)"
                                : $"✅ EĞİMLİ MERTEK ({srcTag}, {Mathf.Abs(horizEval.PitchDeg):0}°): {horizEval.ClearBodyLengthM:F2}m (1x Bitki Lifi + 1x Dal Kavela) | [Sol Tık] Bağla",
                        Stage1RigidTimberBridge.HorizontalSnapMode.GroovedPostInfill =>
                            $"✅ {horizEval.CourseNumber}. SIRA OLUKLU DUVAR ({srcTag}): {horizEval.ClearBodyLengthM:F2}m takılacak | {horizEval.LeftoverLengthM:F2}m artacak | [Sol Tık] Sür",
                        Stage1RigidTimberBridge.HorizontalSnapMode.SideMortiseMainGirder =>
                            $"✅ YAN ZIVANALI ANA KAT KİRİŞİ ({srcTag}): {horizEval.ClearBodyLengthM:F2}m oturacak | [Sol Tık] Oturt",
                        Stage1RigidTimberBridge.HorizontalSnapMode.SaddleNotchCrossStack =>
                            $"✅ 90° EYER KERTİĞİ YIĞMA ({srcTag}): {horizEval.ClearBodyLengthM:F2}m oyuğa oturacak | [Sol Tık] Bindir",
                        _ =>
                            $"🪵 TABAN KÜTÜĞÜ ({availLogLen:F2}m — {srcTag}) | [V Basılı Tut] Çark | [R] 15° ({_previewYawDeg:0}°) | [Sol Tık] Yatır"
                    });
                    if (horizEval.CanPlace && horizEval.CourseSafetyState != StackedLogSafetyState.GreenSafe)
                    {
                        hudHint += horizEval.CourseSafetyState == StackedLogSafetyState.CrushingOrBendingFailure
                            ? $" | ⚠️ SARI/KRİTİK UYARI: Alttaki ince kütük ezilme riskinde (%{horizEval.CourseStressRatio * 100f:0} — koyulursa kırılabilir!)"
                            : $" | ⚠️ SARI UYARI: Çap/kertik uyumsuzluğu dayanımı düşürür (%{horizEval.CourseStressRatio * 100f:0})";
                    }
                    if (horizEval.CanPlace && horizEval.CourseSeamAirLeakPenalty > 0.01f)
                    {
                        hudHint += " | 💨 |ΔD|>8cm derz boşluğu (ekstra chinking gerekir)";
                    }
                }
            }
            else if (snappedToOpeningFrame)
            {
                hudHint = snappedOpeningIsWindow
                    ? "🪟 PENCERE ÇERÇEVESİNE KİLİTLİ! [Sol Tık] Pencere Kepengini Monte Et | Takınca [E] Aç/Kapa"
                    : "🚪 ALTIN KAPI ÇERÇEVESİNE KİLİTLİ! [Sol Tık] Menteşeli Kapıyı Monte Et (4 Kalas) | Takınca [E] Aç/Kapa";
            }
            else if (holdingSimpleLadder && effectiveKind == TimberBuildPreviewKind.SimpleWoodenLadder)
            {
                hudHint = ladderSnappedToWall
                    ? $"🪜 AHŞAP EL MERDİVENİ (3.4m, 12° Duvara Dayalı) | [Sol Tık] Daya & Tırman ([K] Sök)"
                    : $"🪜 AHŞAP EL MERDİVENİ (3.4m, 12° Eğim) | [R] 15° Döndür ({ladderYawDeg:0}°) | [Sol Tık] Kur ([K] Sök)";
            }
            else if (holdingScaffoldingKit && effectiveKind == TimberBuildPreviewKind.WoodScaffolding)
            {
                hudHint = snappedToScaffoldTop
                    ? $"🪜 İSKELE ÜSTÜNE KİLİTLİ (Y={targetPos.y:F1}m) | [R] 15° Döndür ({_previewYawDeg:0}°) | [Sol Tık] İskele Kiti Kur"
                    : $"🪜 AHŞAP İSKELE KİTİ (2×2×2m, Üst Üste İstiflenebilir) | [R] 15° Döndür ({_previewYawDeg:0}°) | [Sol Tık] Kur";
            }
            else if (holdingPulleyCraneKit && effectiveKind == TimberBuildPreviewKind.GinPoleHoist)
            {
                hudHint = $"🏗️ MAKARALI ŞANTİYE VİNCİ KİTİ (14.0m Kaldırma) | [R] 15° Döndür ({_previewYawDeg:0}°) | [Sol Tık] Kur";
            }
            else if (snappedToScaffoldTop)
            {
                hudHint = $"🪜 İSKELE ÜSTÜNE KİLİTLİ (Y={targetPos.y:F1}m) | [R] 15° Döndür ({_previewYawDeg:0}°) | [Sol Tık] Planı Sabitle | [Sağ Tık / ESC] İptal";
            }
            else
            {
                hudHint = $"📐 {GetKindLabel(effectiveKind)} PROJE PLANI | [R] 15° Döndür ({_previewYawDeg:0}°) | [Sol Tık] Planı Sabitle | [Sağ Tık / ESC] İptal";
            }

            if (Time.frameCount >= _ignorePlaceUntilFrame && Input.GetMouseButtonDown(0))
            {
                if (effectiveKind == TimberBuildPreviewKind.RealLogFromCart)
                {
                    if (!effectiveVertical && !horizEval.CanPlace)
                    {
                        miningCtrl.LastFeedbackText = hudHint;
                        return true;
                    }
                    if (!effectiveVertical && !holsterCtrl.IsCreativeMode &&
                        horizEval.Mode == Stage1RigidTimberBridge.HorizontalSnapMode.InclinedRafter &&
                        (holsterCtrl.InventoryUi.CountItemInInventory(InventoryItemKind.PlantFiber, 0, ignoreSubId: true) < 1 ||
                         holsterCtrl.InventoryUi.CountItemInInventory(InventoryItemKind.Stick, 0, ignoreSubId: true) < 1))
                    {
                        miningCtrl.LastFeedbackText = "⚠️ Merteği bağlamak için çantada 1x Bitki Lifi (halat sargısı) + 1x Dal (ahşap kavela pimi) gerekir! (Demir gerektirmez)";
                        return true;
                    }
                    if (!effectiveVertical && horizEval.Mode == Stage1RigidTimberBridge.HorizontalSnapMode.InclinedRafter &&
                        (horizEval.EndPosB - horizEval.EndPosA).sqrMagnitude > 1e-4f)
                    {
                        Quaternion rRot = Quaternion.LookRotation(Vector3.forward, (horizEval.EndPosB - horizEval.EndPosA).normalized);
                        Vector3 rHalf = new Vector3(availLogDiam * 0.42f, Mathf.Max(0.25f, horizEval.ClearBodyLengthM * 0.36f), availLogDiam * 0.42f);
                        if (rigidTimberBridge.TryCheckUniversal3DSatCollision(
                                horizEval.CenterPos, rRot, rHalf, horizEval.PostA, false,
                                out _, out _, out string rafterHit, secondaryIgnoreIdx: horizEval.PostB))
                        {
                            miningCtrl.LastFeedbackText = $"⛔ Mertek ara açıklıkta başka parçanın ({rafterHit}) içinden geçemez!";
                            return true;
                        }
                    }
                    if (!effectiveVertical && !holsterCtrl.IsCreativeMode &&
                        horizEval.Mode == Stage1RigidTimberBridge.HorizontalSnapMode.GableBevelLog &&
                        holsterCtrl.InventoryUi.CountItemInInventory(InventoryItemKind.PlantFiber, 0, ignoreSubId: true) < 2)
                    {
                        miningCtrl.LastFeedbackText = "⚠️ Açılı kalkan kütüğü yalıtım derzi için çantada en az 2× Bitki Lifi gerekir!";
                        return true;
                    }

                    if (TryConsumeAvailableRealLog(logSourceKind, playerTr, logCartCtrl, holsterCtrl, siteRigCtrl, out float len, out float diam, out byte wMat, out byte consumedTenonMask))
                    {
                        TimberWoodSpecies sp = WoodSpeciesPhysicsLut.FromMaterialIdOrDefault(wMat, TimberWoodSpecies.Oak);
                        if (effectiveVertical)
                        {
                            rigidTimberBridge.TryTipInLogIntoHole(targetPos, len, diam, sp, sharedVoxelMat, worldChunks, out string tipMsg, lockExactXZ: snappedToBlueprintPost);
                            miningCtrl.LastFeedbackText = tipMsg;
                        }
                        else
                        {
                            if (rigidTimberBridge.TryPlaceSmartHorizontalTimber(
                                    targetPos, _previewYawDeg, len, diam, sp, sharedVoxelMat, worldChunks, out float leftoverLen, out string hMsg, consumedTenonMask))
                            {
                                if (!holsterCtrl.IsCreativeMode && horizEval.Mode == Stage1RigidTimberBridge.HorizontalSnapMode.InclinedRafter)
                                {
                                    holsterCtrl.InventoryUi.TryConsumeItemFromInventory(InventoryItemKind.PlantFiber, 0, 1, miningCtrl, ignoreSubId: true);
                                    holsterCtrl.InventoryUi.TryConsumeItemFromInventory(InventoryItemKind.Stick, 0, 1, miningCtrl, ignoreSubId: true);
                                }
                                else if (!holsterCtrl.IsCreativeMode && horizEval.Mode == Stage1RigidTimberBridge.HorizontalSnapMode.GableBevelLog)
                                {
                                    var bevelCost = Stratocraft.Physics.RigidTimber.GableRoofClosureMath.GetSurvivalCost(
                                        Stratocraft.Physics.RigidTimber.GableClosureMethod.BeveledHorizontalLogs);
                                    holsterCtrl.InventoryUi.TryConsumeItemFromInventory(InventoryItemKind.PlantFiber, 0, bevelCost.FiberCount, miningCtrl, ignoreSubId: true);
                                    if (leftoverLen < 0.85f && leftoverLen >= 0.12f && bevelCost.LeftoverLogRefund > 0)
                                    {
                                        holsterCtrl.InventoryUi.TryAddHarvestedWorldItem(InventoryItemKind.SplitFirewood, 0, bevelCost.LeftoverLogRefund, miningCtrl);
                                    }
                                }
                                // Artan kutuk >= 0.85m ise kaybolmaz -> bulundugun kat dosemesinin veya zeminin ustune gercek kutuk olarak duser!
                                // Bir ucu zaten yontulmustu (bit 1), yeni kesilen ucu (bit 2) yeniden yontman gerekir -> tenonEndMask: 1!
                                if (leftoverLen >= 0.85f)
                                {
                                    Vector3 rightFlat = new Vector3(fwdFlat.z, 0f, -fwdFlat.x);
                                    Vector3 dropPos = playerTr.position + rightFlat * 1.20f + fwdFlat * 0.85f;
                                    dropPos.y = rigidTimberBridge.ResolveSupportingSurfaceY(dropPos.x, dropPos.z, playerTr.position.y + 1.2f) + 0.38f;
                                    collapseBridge.SpawnExactLengthFallenLog(dropPos, fwdFlat, wMat, leftoverLen, diam, sharedVoxelMat, tenonEndMask: 1);
                                }
                            }
                            miningCtrl.LastFeedbackText = hMsg;
                        }
                    }
                    return true;
                }

                // Ev ici mobilya / kapi / kepenk / atolye secimlerinde oyuncunun envanterinde Kalas/Tas varsa DOGRUDAN kurar (pencere/duvar yuksekligine de takilabilir!);
                // envanterinde yoksa yere 3B proje kilavuz plani sabitler!
                InteriorFixtureKind? directFx = TryMapPreviewToFixtureKind(effectiveKind, out InteriorFixtureKind mappedFx)
                    ? mappedFx
                    : null;
                if (directFx.HasValue)
                {
                    if (interiorCtrl.TryPlaceInteriorFixture(
                        directFx.Value, targetPos, _previewYawDeg, holsterCtrl.IsCreativeMode, holsterCtrl, sharedVoxelMat, out string placedFxMsg, rigidTimberBridge))
                    {
                        holsterCtrl.ApplySelectedInventoryHotbarSlot(miningCtrl);
                        miningCtrl.LastFeedbackText = placedFxMsg;
                        CancelPreview();
                        return true;
                    }
                    if (!HasActiveToolPreview && heldAutoKind != TimberBuildPreviewKind.None)
                    {
                        miningCtrl.LastFeedbackText = placedFxMsg;
                        return true;
                    }
                }

                if (holdingSimpleLadder && effectiveKind == TimberBuildPreviewKind.SimpleWoodenLadder)
                {
                    if (siteRigCtrl.TryPlaceSimpleWoodenLadder(
                            targetPos,
                            ladderYawDeg,
                            holsterCtrl.IsCreativeMode,
                            holsterCtrl,
                            sharedVoxelMat,
                            out string ladderMsg))
                    {
                        holsterCtrl.ApplySelectedInventoryHotbarSlot(miningCtrl);
                        miningCtrl.LastFeedbackText = ladderMsg;
                        CancelPreview();
                        return true;
                    }
                    miningCtrl.LastFeedbackText = string.IsNullOrEmpty(ladderMsg)
                        ? "⚠️ Ahşap El Merdiveni yerleştirilemedi!"
                        : ladderMsg;
                    return true;
                }

                // Eldeki hazir Santiye Kiti (ModularScaffoldingKit / PulleyCraneKit) dogrudan kurulur ve hotbar'dan 1 kit tuketir!
                if (holdingScaffoldingKit && effectiveKind == TimberBuildPreviewKind.WoodScaffolding)
                {
                    if (siteRigCtrl.TryBuildSiteRig(
                            TimberSiteRigKind.WoodScaffolding,
                            targetPos,
                            _previewYawDeg,
                            holsterCtrl.IsCreativeMode,
                            holsterCtrl,
                            sharedVoxelMat,
                            out string scafMsg,
                            materialsAlreadyConsumed: true))
                    {
                        if (!holsterCtrl.IsCreativeMode)
                        {
                            holsterCtrl.InventoryUi.TryConsumeActiveHotbarSlot(1);
                        }
                        holsterCtrl.ApplySelectedInventoryHotbarSlot(miningCtrl);
                        miningCtrl.LastFeedbackText = scafMsg;
                        CancelPreview();
                        return true;
                    }
                    miningCtrl.LastFeedbackText = "⚠️ Ahşap İskele Kiti kurulamadı!";
                    return true;
                }

                if (holdingPulleyCraneKit && effectiveKind == TimberBuildPreviewKind.GinPoleHoist)
                {
                    if (siteRigCtrl.TryBuildSiteRig(
                            TimberSiteRigKind.GinPoleHoist,
                            targetPos,
                            _previewYawDeg,
                            holsterCtrl.IsCreativeMode,
                            holsterCtrl,
                            sharedVoxelMat,
                            out string craneMsg,
                            materialsAlreadyConsumed: true,
                            isPulleyCraneKit: true))
                    {
                        if (!holsterCtrl.IsCreativeMode)
                        {
                            holsterCtrl.InventoryUi.TryConsumeActiveHotbarSlot(1);
                        }
                        holsterCtrl.ApplySelectedInventoryHotbarSlot(miningCtrl);
                        miningCtrl.LastFeedbackText = craneMsg;
                        CancelPreview();
                        return true;
                    }
                    miningCtrl.LastFeedbackText = "⚠️ Makaralı Şantiye Vinci Kiti kurulamadı!";
                    return true;
                }

                // Santiye araclari (veya envanterde hazir kalas/tas yoksa) icin dis cizgili yari-seffaf 3B Proje Izi (Kilavuz) yerlestirir!
                PinWireframeBlueprint(effectiveKind, targetPos, _previewYawDeg);
                miningCtrl.LastFeedbackText =
                    $"📐 {GetKindLabel(effectiveKind)} görsel kılavuz planı yerleştirildi! Malzemeleri içine yere diz, sonra [T] → Kart/Plan Üstünde [Sağ Tık / Doğrula] ile el ile inşa et!";
                CancelPreview();
                return true;
            }

            return HasActiveToolPreview;
        }

        private void PinWireframeBlueprint(TimberBuildPreviewKind kind, Vector3 worldPos, float yawDeg)
        {
            EnsurePinnedBlueprintMaterials();
            GameObject bpGo = new GameObject($"PinnedBlueprint_{kind}_{_pinnedBlueprints.Count}");
            bpGo.transform.position = worldPos;
            bpGo.transform.rotation = Quaternion.Euler(0f, yawDeg, 0f);

            _meshScratch.Clear();
            BuildWireframeSilhouette(_meshScratch, kind, 4.5f);
            Mesh mesh = HybridSurfaceNetsAndShapeMesher.BuildUnityMeshZeroGc(_meshScratch, $"Mesh_Blueprint_{kind}");
            bpGo.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer mr = bpGo.AddComponent<MeshRenderer>();
            mr.sharedMaterial = _pinnedBlueprintMat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;

            _pinnedBlueprints.Add(new PinnedBlueprint
            {
                Kind = kind,
                Position = worldPos,
                YawDeg = yawDeg,
                RootGo = bpGo,
                Renderer = mr
            });
        }

        private static Material CreateTransparentWireframeMaterial(Color col)
        {
            Shader? sh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            Material mat = new Material(sh);
            mat.color = col;
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
            if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 0f);
            if (mat.HasProperty("_SrcBlend")) mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            if (mat.HasProperty("_DstBlend")) mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            if (mat.HasProperty("_ZWrite")) mat.SetInt("_ZWrite", 0);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = 3250; // Bulutlarin (3000..3100) ustunde, opak zemin/agac derinlik testi (ZTest LEqual) korunarak cizilir!
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", col);
            return mat;
        }

        private void EnsurePinnedBlueprintMaterials()
        {
            if (_pinnedBlueprintMat == null)
            {
                _pinnedBlueprintMat = CreateTransparentWireframeMaterial(new Color(0.20f, 0.82f, 0.96f, 0.55f));
            }
            if (_pinnedBlueprintCompleteMat == null)
            {
                _pinnedBlueprintCompleteMat = CreateTransparentWireframeMaterial(new Color(0.20f, 0.95f, 0.45f, 0.72f));
            }
        }

        private void UpdatePinnedBlueprintTintColors(WorldLooseBuildSystem looseBuildSystem)
        {
            if (_pinnedBlueprints.Count == 0) return;
            EnsurePinnedBlueprintMaterials();
            ReadOnlySpan<LoosePartPoint> cloud = looseBuildSystem.SnapshotPointCloud();
            for (int i = 0; i < _pinnedBlueprints.Count; i++)
            {
                PinnedBlueprint bp = _pinnedBlueprints[i];
                if (bp.RootGo == null) continue;
                MeshRenderer? mr = bp.Renderer;
                if (mr == null)
                {
                    mr = bp.RootGo.GetComponent<MeshRenderer>();
                    bp.Renderer = mr;
                }
                if (mr == null) continue;

                BlueprintSlotSpec[] slots = GetSlotsForKind(bp.Kind);
                bool isComplete = slots.Length > 0 &&
                    EvaluateSpatialSlots(bp.Kind, bp.Position, bp.YawDeg, cloud, _slotFilledScratch, _slotMatchedIdxScratch) >= slots.Length;
                Material? targetMat = isComplete ? _pinnedBlueprintCompleteMat : _pinnedBlueprintMat;
                if (targetMat != null && mr.sharedMaterial != targetMat)
                {
                    mr.sharedMaterial = targetMat;
                }
            }
        }

        private void EnsureGhostMaterial()
        {
            if (_ghostMat != null) return;
            _ghostMat = CreateTransparentWireframeMaterial(new Color(0.96f, 0.84f, 0.42f, 0.58f)); // Yari-seffaf Da Vinci altin-parsomen dis cizgi!
        }

        private static bool IsFreeWorldSchoolPreviewKind(TimberBuildPreviewKind kind) =>
            kind >= TimberBuildPreviewKind.FiredBrick && kind <= TimberBuildPreviewKind.StrawShippingCrate;

        private static Vector3 GetFreeSchoolPieceHalfExtents(
            TimberBuildPreviewKind kind,
            Stage1HolsterAndBackpackController holsterCtrl)
        {
            switch (kind)
            {
                case TimberBuildPreviewKind.FiredBrick:
                    return new Vector3(
                        CourseAssistPreviewSession.DefaultBrickLengthM * 0.5f,
                        CourseAssistPreviewSession.DefaultBrickHeightM * 0.5f,
                        CourseAssistPreviewSession.DefaultBrickDepthM * 0.5f);
                case TimberBuildPreviewKind.AshlarBlock:
                    return new Vector3(
                        CourseAssistPreviewSession.DefaultAshlarLengthM * 0.5f,
                        CourseAssistPreviewSession.DefaultAshlarHeightM * 0.5f,
                        CourseAssistPreviewSession.DefaultAshlarDepthM * 0.5f);
                case TimberBuildPreviewKind.AdobeBrick:
                    return new Vector3(0.20f, 0.09f, 0.12f);
                case TimberBuildPreviewKind.MortarBucket:
                {
                    bool hasBrick = holsterCtrl.InventoryUi.CountItemInInventory(InventoryItemKind.FiredBrick, 0, ignoreSubId: true) > 0;
                    bool hasAshlar = !hasBrick && holsterCtrl.InventoryUi.CountItemInInventory(InventoryItemKind.AshlarBlock, 0, ignoreSubId: true) > 0;
                    return hasAshlar
                        ? new Vector3(
                            CourseAssistPreviewSession.DefaultAshlarLengthM * 0.5f,
                            CourseAssistPreviewSession.DefaultAshlarHeightM * 0.5f,
                            CourseAssistPreviewSession.DefaultAshlarDepthM * 0.5f)
                        : new Vector3(
                            CourseAssistPreviewSession.DefaultBrickLengthM * 0.5f,
                            CourseAssistPreviewSession.DefaultBrickHeightM * 0.5f,
                            CourseAssistPreviewSession.DefaultBrickDepthM * 0.5f);
                }
                case TimberBuildPreviewKind.GrobetonLevelingBucket:
                    return new Vector3(0.45f, 0.09f, 0.45f);
                case TimberBuildPreviewKind.FreshConcreteBucket:
                case TimberBuildPreviewKind.RomanPozzolanaConcreteBucket:
                case TimberBuildPreviewKind.HydraulicResonanceConcreteBucket:
                    return new Vector3(0.42f, 0.22f, 0.42f);
                case TimberBuildPreviewKind.TimberFormworkBoard:
                    return new Vector3(0.45f, 0.65f, 0.04f);
                case TimberBuildPreviewKind.SteelRebarBundle:
                    return new Vector3(0.16f, 0.90f, 0.16f);
                case TimberBuildPreviewKind.TimberWedgeShoringProp:
                    return new Vector3(0.08f, 1.35f, 0.08f);
                case TimberBuildPreviewKind.IronScrewJackProp:
                    return new Vector3(0.09f, 1.35f, 0.09f);
                case TimberBuildPreviewKind.SteelHBeamColumn:
                    return new Vector3(0.14f, 1.45f, 0.14f);
                case TimberBuildPreviewKind.SteelXBraceAndDeck:
                    return new Vector3(0.65f, 0.06f, 0.65f);
                case TimberBuildPreviewKind.SiteTarpaulinShed:
                    return new Vector3(1.40f, 1.15f, 1.10f);
                case TimberBuildPreviewKind.StrawShippingCrate:
                    return new Vector3(0.45f, 0.40f, 0.45f);
                default:
                    return new Vector3(0.25f, 0.25f, 0.25f);
            }
        }

        private void StepFreeWorldSchoolPiecePreview(
            TimberBuildPreviewKind previewKind,
            InventoryItemKind heldItemKind,
            UnityEngine.Camera? cam,
            Transform playerTr,
            Vector3 fwdFlat,
            float bestDist,
            Vector3 targetPos,
            Vector3 targetHitNormal,
            bool hitTerrainInRange,
            bool hitTimber,
            int usedHitTimberIdx,
            Stage1RigidTimberBridge rigidTimberBridge,
            Stage1HolsterAndBackpackController holsterCtrl,
            Dictionary<(int cx, int cz), uint[]>? worldChunks,
            out string hudHint)
        {
            Vector3 halfExtents = GetFreeSchoolPieceHalfExtents(previewKind, holsterCtrl);
            bool hitValid = (hitTimber || hitTerrainInRange) && bestDist <= 6.2f;
            bool hitPieceFlag = hitValid && hitTimber;
            bool hitTerrainFlag = hitValid && !hitTimber && hitTerrainInRange;
            int evalHitPieceIdx = hitPieceFlag ? usedHitTimberIdx : -1;
            Vector3 surfNrm = hitValid && targetHitNormal.sqrMagnitude > 1e-4f ? targetHitNormal.normalized : Vector3.up;

            Vector3 basePt = hitValid
                ? targetPos
                : (cam != null
                    ? cam.transform.position + cam.transform.forward * 3.8f
                    : playerTr.position + fwdFlat * 3.2f + Vector3.up * 1.25f);

            // Dogal yumusatilmis arazide cubic DDA AimHit.point yerine gorunen VoxelTerrain mesh yuzeyine tam oturt (0-GC)
            if (hitTerrainFlag && surfNrm.y >= 0.55f &&
                Stage1LogArchCartController.TryRaycastRenderedTerrainY(basePt.x, basePt.z, basePt.y + 0.5f, out float renderedTerrainY) &&
                Mathf.Abs(renderedTerrainY - basePt.y) <= 2.2f)
            {
                basePt.y = renderedTerrainY;
                surfNrm = Vector3.up;
            }

            float camYaw = cam != null ? cam.transform.eulerAngles.y : playerTr.eulerAngles.y;
            float baseYawSnap = Mathf.Round(camYaw / 90f) * 90f;
            float finalYawDeg = (baseYawSnap + _previewYawDeg) % 360f;
            if (finalYawDeg < 0f) finalYawDeg += 360f;
            Quaternion worldRot = Quaternion.Euler(0f, finalYawDeg, 0f);

            // SIFIR capraz merdiven kaymasi! Yuzeye tam dik oturum:
            Vector3 worldPos = hitValid ? (basePt + surfNrm * halfExtents.y) : basePt;
            bool isMasonryBlock = previewKind is TimberBuildPreviewKind.FiredBrick
                or TimberBuildPreviewKind.AshlarBlock
                or TimberBuildPreviewKind.AdobeBrick
                or TimberBuildPreviewKind.MortarBucket;
            if (isMasonryBlock && hitPieceFlag && surfNrm.y > 0.7f &&
                (uint)evalHitPieceIdx < (uint)rigidTimberBridge.ActivePieceCount &&
                rigidTimberBridge.RawPieceRemovedFlags[evalHitPieceIdx] == 0)
            {
                ref readonly RigidStructurePiece hitPc = ref rigidTimberBridge.RawPiecesBuffer[evalHitPieceIdx];
                Quaternion hRot = new Quaternion(hitPc.Rotation.X, hitPc.Rotation.Y, hitPc.Rotation.Z, hitPc.Rotation.W);
                worldRot = hRot * Quaternion.Euler(0f, _previewYawDeg, 0f);
            }

            FreePlaceGhostState ghostState = rigidTimberBridge.EvaluateFreeSchoolPiecePlacement(
                (int)heldItemKind,
                worldPos,
                worldRot,
                halfExtents,
                hitTerrainFlag,
                hitPieceFlag,
                evalHitPieceIdx,
                worldChunks,
                out float supportContactRatio,
                out bool hasFoundationOrAnchor,
                out string evalReason);

            EnsureFreeSchoolGhostVisual(previewKind, halfExtents);
            Color tint = ghostState switch
            {
                FreePlaceGhostState.GreenValid => new Color(0.14f, 0.94f, 0.44f, 0.58f),
                FreePlaceGhostState.YellowWarn => new Color(0.98f, 0.78f, 0.16f, 0.62f),
                _ => new Color(0.96f, 0.18f, 0.18f, 0.66f)
            };
            SetGhostTintColor(tint);
            if (_ghostGo != null)
            {
                _ghostGo.transform.SetPositionAndRotation(worldPos, worldRot);
                _ghostGo.SetActive(true);
            }

            int supportPct = Mathf.Clamp(Mathf.RoundToInt(supportContactRatio * 100f), 0, 100);
            int yawInt = Mathf.RoundToInt(finalYawDeg);
            string reasonSafe = evalReason ?? string.Empty;
            if (_cachedFreeHudKind != previewKind ||
                _cachedFreeHudState != ghostState ||
                _cachedFreeHudSupportPct != supportPct ||
                _cachedFreeHudYawDeg != yawInt ||
                !string.Equals(_cachedFreeHudReason, reasonSafe, StringComparison.Ordinal))
            {
                _cachedFreeHudKind = previewKind;
                _cachedFreeHudState = ghostState;
                _cachedFreeHudSupportPct = supportPct;
                _cachedFreeHudYawDeg = yawInt;
                _cachedFreeHudReason = reasonSafe;
                string label = GetKindLabel(previewKind);
                _cachedFreeHudText = ghostState switch
                {
                    FreePlaceGhostState.GreenValid =>
                        $"✅ {label} (Destek %{supportPct}) | [Sağ Tık] Yerleştir | [R] Döndür ({yawInt}°)",
                    FreePlaceGhostState.YellowWarn =>
                        string.IsNullOrEmpty(reasonSafe)
                            ? $"⚠️ {label} (Destek %{supportPct}) — Uyarı: Destek/Harç zayıf | [Sağ Tık] Yerleştir"
                            : $"⚠️ {label}: {reasonSafe} (Destek %{supportPct}) | [Sağ Tık] Yerleştir",
                    _ =>
                        string.IsNullOrEmpty(reasonSafe)
                            ? $"⛔ {label}: Geçersiz yerleşim (Destek %{supportPct} — havada/desteksiz)!"
                            : $"⛔ {label}: {reasonSafe} (Destek %{supportPct})"
                };
            }
            hudHint = _cachedFreeHudText;

            if (_lastLoggedFreePreviewKind != previewKind ||
                _lastLoggedFreePreviewState != ghostState ||
                _lastLoggedFreePreviewHitValid != hitValid)
            {
                _lastLoggedFreePreviewKind = previewKind;
                _lastLoggedFreePreviewState = ghostState;
                _lastLoggedFreePreviewHitValid = hitValid;
                string colorStateStr = ghostState switch
                {
                    FreePlaceGhostState.GreenValid => "GreenValid",
                    FreePlaceGhostState.YellowWarn => "YellowWarn",
                    _ => "RedInvalid"
                };
                RevisionDiagnosticLogger.LogEvent(
                    "R2-PREVIEW",
                    "StepFreeWorldSchoolPiecePreview",
                    $"kind={GetFreePreviewKindLogName(previewKind)} hitValid={hitValid} supportRatio={supportContactRatio:F2} hasFoundation={hasFoundationOrAnchor} colorState={colorStateStr} reason={reasonSafe}");
            }
        }

        private void EnsureFreeSchoolGhostVisual(TimberBuildPreviewKind kind, Vector3 halfExtents)
        {
            if (_ghostGo != null &&
                _lastBuiltKind == kind &&
                Vector3.Distance(_lastBuiltPlankSize, halfExtents) < 0.015f)
            {
                return;
            }

            if (_ghostGo != null) UnityEngine.Object.Destroy(_ghostGo);
            _ghostGo = new GameObject($"TimberPreviewGhost_Free_{kind}");
            _lastBuiltKind = kind;
            _lastBuiltPlankSize = halfExtents;

            EnsureGhostMaterial();
            _meshScratch.Clear();
            BuildFreeSchoolGhostGeometry(_meshScratch, kind, halfExtents);

            Mesh m = HybridSurfaceNetsAndShapeMesher.BuildUnityMeshZeroGc(_meshScratch, $"Mesh_Ghost_Free_{kind}");
            _ghostGo.AddComponent<MeshFilter>().sharedMesh = m;
            MeshRenderer mr = _ghostGo.AddComponent<MeshRenderer>();
            mr.sharedMaterial = _ghostMat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
        }

        private static void BuildFreeSchoolGhostGeometry(List<FacetedVoxelTriangle> dst, TimberBuildPreviewKind kind, Vector3 h)
        {
            switch (kind)
            {
                case TimberBuildPreviewKind.SteelHBeamColumn:
                {
                    // 1:1 H-Profil flanslari + govde perdesi
                    float flangeThick = Mathf.Max(0.025f, h.z * 0.28f);
                    float webThick = Mathf.Max(0.022f, h.x * 0.24f);
                    EmitBox(dst, new Vector3(-h.x, -h.y, h.z - flangeThick), new Vector3(h.x, h.y, h.z), MaterialIdCatalog.StructuralSteelHBeam);
                    EmitBox(dst, new Vector3(-h.x, -h.y, -h.z), new Vector3(h.x, h.y, -h.z + flangeThick), MaterialIdCatalog.StructuralSteelHBeam);
                    EmitBox(dst, new Vector3(-webThick * 0.5f, -h.y, -h.z + flangeThick), new Vector3(webThick * 0.5f, h.y, h.z - flangeThick), MaterialIdCatalog.StructuralSteelHBeam);
                    EmitWireframeBox(dst, -h, h, 0.018f, MaterialIdCatalog.StructuralSteelHBeam);
                    return;
                }
                case TimberBuildPreviewKind.SteelRebarBundle:
                {
                    // 4 kose dikey donati demiri + 4 yatay etriye halkasi
                    float barR = 0.020f;
                    float ox = Mathf.Max(0.04f, h.x - barR);
                    float oz = Mathf.Max(0.04f, h.z - barR);
                    EmitBox(dst, new Vector3(-ox - barR, -h.y, -oz - barR), new Vector3(-ox + barR, h.y, -oz + barR), MaterialIdCatalog.SteelRebarMesh);
                    EmitBox(dst, new Vector3(ox - barR, -h.y, -oz - barR), new Vector3(ox + barR, h.y, -oz + barR), MaterialIdCatalog.SteelRebarMesh);
                    EmitBox(dst, new Vector3(-ox - barR, -h.y, oz - barR), new Vector3(-ox + barR, h.y, oz + barR), MaterialIdCatalog.SteelRebarMesh);
                    EmitBox(dst, new Vector3(ox - barR, -h.y, oz - barR), new Vector3(ox + barR, h.y, oz + barR), MaterialIdCatalog.SteelRebarMesh);
                    for (int r = 0; r < 4; r++)
                    {
                        float y = Mathf.Lerp(-h.y + 0.14f, h.y - 0.14f, r / 3f);
                        EmitWireframeBox(dst, new Vector3(-h.x, y - 0.02f, -h.z), new Vector3(h.x, y + 0.02f, h.z), 0.018f, MaterialIdCatalog.SteelRebarMesh);
                    }
                    return;
                }
                case TimberBuildPreviewKind.TimberWedgeShoringProp:
                case TimberBuildPreviewKind.IronScrewJackProp:
                {
                    // Ana dikey direk + taban plakasi + tepe basligi
                    byte matId = kind == TimberBuildPreviewKind.IronScrewJackProp ? MaterialIdCatalog.Steel : MaterialIdCatalog.OakWood;
                    float postR = Mathf.Max(0.032f, Mathf.Min(h.x, h.z) * 0.55f);
                    EmitBox(dst, new Vector3(-postR, -h.y, -postR), new Vector3(postR, h.y, postR), matId);
                    EmitBox(dst, new Vector3(-h.x * 1.4f, -h.y, -h.z * 1.4f), new Vector3(h.x * 1.4f, -h.y + 0.06f, h.z * 1.4f), matId);
                    EmitBox(dst, new Vector3(-h.x * 1.6f, h.y - 0.07f, -h.z * 1.6f), new Vector3(h.x * 1.6f, h.y, h.z * 1.6f), matId);
                    return;
                }
                case TimberBuildPreviewKind.SiteTarpaulinShed:
                {
                    // 4 kose diregi + ust branda tentesi
                    float p = 0.08f;
                    EmitBox(dst, new Vector3(-h.x, -h.y, -h.z), new Vector3(-h.x + p, h.y, -h.z + p), MaterialIdCatalog.OakWood);
                    EmitBox(dst, new Vector3(h.x - p, -h.y, -h.z), new Vector3(h.x, h.y, -h.z + p), MaterialIdCatalog.OakWood);
                    EmitBox(dst, new Vector3(-h.x, -h.y, h.z - p), new Vector3(-h.x + p, h.y, h.z), MaterialIdCatalog.OakWood);
                    EmitBox(dst, new Vector3(h.x - p, -h.y, h.z - p), new Vector3(h.x, h.y, h.z), MaterialIdCatalog.OakWood);
                    EmitBox(dst, new Vector3(-h.x, h.y - 0.14f, -h.z), new Vector3(h.x, h.y, h.z), MaterialIdCatalog.WoodPlank);
                    EmitWireframeBox(dst, -h, h, 0.030f, MaterialIdCatalog.WoodPlank);
                    return;
                }
                case TimberBuildPreviewKind.SteelXBraceAndDeck:
                {
                    EmitBox(dst, -h, h, MaterialIdCatalog.CorrugatedSteelDeck);
                    EmitWireframeBox(dst, -h, h, 0.022f, MaterialIdCatalog.CorrugatedSteelDeck);
                    return;
                }
                default:
                {
                    // Tugla, Kesme Tas, Kerpic, Beton, Kalip Tahtasi, Sandik: 1:1 yari-seffaf dolgu + kenar cerceve
                    EmitBox(dst, -h, h, MaterialIdCatalog.WoodPlank);
                    float edgeT = Mathf.Clamp(Mathf.Min(h.x, Mathf.Min(h.y, h.z)) * 0.22f, 0.010f, 0.026f);
                    EmitWireframeBox(dst, -h, h, edgeT, MaterialIdCatalog.WoodPlank);
                    return;
                }
            }
        }

        private static string GetFreePreviewKindLogName(TimberBuildPreviewKind kind) => kind switch
        {
            TimberBuildPreviewKind.FiredBrick => "FiredBrick",
            TimberBuildPreviewKind.AshlarBlock => "AshlarBlock",
            TimberBuildPreviewKind.AdobeBrick => "AdobeBrick",
            TimberBuildPreviewKind.MortarBucket => "MortarBucket",
            TimberBuildPreviewKind.FreshConcreteBucket => "FreshConcreteBucket",
            TimberBuildPreviewKind.GrobetonLevelingBucket => "GrobetonLevelingBucket",
            TimberBuildPreviewKind.RomanPozzolanaConcreteBucket => "RomanPozzolanaConcreteBucket",
            TimberBuildPreviewKind.HydraulicResonanceConcreteBucket => "HydraulicResonanceConcreteBucket",
            TimberBuildPreviewKind.TimberFormworkBoard => "TimberFormworkBoard",
            TimberBuildPreviewKind.SteelRebarBundle => "SteelRebarBundle",
            TimberBuildPreviewKind.TimberWedgeShoringProp => "TimberWedgeShoringProp",
            TimberBuildPreviewKind.IronScrewJackProp => "IronScrewJackProp",
            TimberBuildPreviewKind.SteelHBeamColumn => "SteelHBeamColumn",
            TimberBuildPreviewKind.SteelXBraceAndDeck => "SteelXBraceAndDeck",
            TimberBuildPreviewKind.SiteTarpaulinShed => "SiteTarpaulinShed",
            TimberBuildPreviewKind.StrawShippingCrate => "StrawShippingCrate",
            _ => "Other"
        };

        private void SetGhostTintColor(Color col)
        {
            EnsureGhostMaterial();
            if (_ghostMat == null) return;
            if (_lastGhostTintColor == col) return;
            _lastGhostTintColor = col;
            _ghostMat.color = col;
            if (_ghostMat.HasProperty("_BaseColor")) _ghostMat.SetColor("_BaseColor", col);
        }

        private void EnsurePlankGhostVisual(Vector3 fullSize)
        {
            if (_ghostGo != null && _lastBuiltKind == TimberBuildPreviewKind.PlankCarpentry &&
                Vector3.Distance(_lastBuiltPlankSize, fullSize) < 0.05f)
            {
                return;
            }
            if (_ghostGo != null) UnityEngine.Object.Destroy(_ghostGo);
            _ghostGo = new GameObject("TimberPreviewGhost_PlankCarpentry");
            _lastBuiltKind = TimberBuildPreviewKind.PlankCarpentry;
            _lastBuiltPlankSize = fullSize;

            EnsureGhostMaterial();
            _meshScratch.Clear();
            Vector3 h = fullSize * 0.5f;
            EmitWireframeBox(_meshScratch, -h, h, 0.028f, MaterialIdCatalog.WoodPlank);
            Mesh m = HybridSurfaceNetsAndShapeMesher.BuildUnityMeshZeroGc(_meshScratch, "Mesh_Ghost_PlankCarpentry");
            _ghostGo.AddComponent<MeshFilter>().sharedMesh = m;
            MeshRenderer mr = _ghostGo.AddComponent<MeshRenderer>();
            mr.sharedMaterial = _ghostMat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
        }

        private void EnsureGhostVisual(TimberBuildPreviewKind kind, float logLen, bool vertical)
        {
            if (_ghostGo != null && _lastBuiltKind == kind && Mathf.Abs(_lastBuiltLen - logLen) < 0.1f && _lastBuiltVertical == vertical)
            {
                return;
            }

            if (_ghostGo != null) UnityEngine.Object.Destroy(_ghostGo);
            _ghostGo = new GameObject($"TimberPreviewGhost_{kind}");
            _lastBuiltKind = kind;
            _lastBuiltLen = logLen;
            _lastBuiltVertical = vertical;

            EnsureGhostMaterial();

            _meshScratch.Clear();
            BuildWireframeSilhouette(_meshScratch, kind, logLen);

            Mesh m = HybridSurfaceNetsAndShapeMesher.BuildUnityMeshZeroGc(_meshScratch, $"Mesh_Ghost_{kind}");
            _ghostGo.AddComponent<MeshFilter>().sharedMesh = m;
            MeshRenderer mr = _ghostGo.AddComponent<MeshRenderer>();
            mr.sharedMaterial = _ghostMat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
        }

        private static void BuildWireframeSilhouette(List<FacetedVoxelTriangle> dst, TimberBuildPreviewKind kind, float logLen)
        {
            if (kind == TimberBuildPreviewKind.RealLogFromCart)
            {
                EmitWireframeBox(dst, new Vector3(-0.24f, -logLen * 0.5f, -0.24f), new Vector3(0.24f, logLen * 0.5f, 0.24f), 0.030f, MaterialIdCatalog.OakWood);
                // Uzun kutuklerde (orn. 14-16m) goz hizasinda da net gorunmesi icin her 1.5 metrede bir ara kusak halkasi ciz!
                for (float y = -logLen * 0.5f + 1.5f; y < logLen * 0.5f - 0.5f; y += 1.5f)
                {
                    EmitWireframeBox(dst, new Vector3(-0.25f, y - 0.03f, -0.25f), new Vector3(0.25f, y + 0.03f, 0.25f), 0.025f, MaterialIdCatalog.OakWood);
                }
                return;
            }

            if (kind == TimberBuildPreviewKind.SimpleWoodenLadder)
            {
                const float tiltRad = 12f * Mathf.Deg2Rad;
                Vector3 baseLocal = new Vector3(0f, 0f, -0.35f);
                Vector3 ladderUp = new Vector3(0f, Mathf.Cos(tiltRad), Mathf.Sin(tiltRad));
                Vector3 ladderFwd = new Vector3(0f, -Mathf.Sin(tiltRad), Mathf.Cos(tiltRad));
                Vector3 ladderRight = Vector3.right;
                EmitOrientedSlab(dst, baseLocal + ladderUp * 1.70f - ladderRight * 0.26f, ladderFwd, ladderRight, ladderUp, 0.065f, 3.40f, 0.070f, MaterialIdCatalog.OakWood);
                EmitOrientedSlab(dst, baseLocal + ladderUp * 1.70f + ladderRight * 0.26f, ladderFwd, ladderRight, ladderUp, 0.065f, 3.40f, 0.070f, MaterialIdCatalog.OakWood);
                for (int r = 0; r < 11; r++)
                {
                    float h = 0.28f + r * 0.284f;
                    EmitOrientedSlab(dst, baseLocal + ladderUp * h, ladderFwd, ladderRight, ladderUp, 0.48f, 0.050f, 0.050f, MaterialIdCatalog.WoodPlank);
                }
                return;
            }

            // Bitmis arac seklinde DEGIL -> Oyuncunun yere tek tek dizecegi HER BIR MATERYAL YUVASININ kendi sekli (Tekerlek halkasi, dal/odun cubugu, lif dugumu, tas blok)!
            BlueprintSlotSpec[] slots = GetSlotsForKind(kind);
            if (slots.Length == 0 && TryMapPreviewToFixtureKind(kind, out InteriorFixtureKind fxKind))
            {
                Stage1TimberInteriorController.GetFixtureFootprint(fxKind, out Vector3 ext, out float hM);
                EmitWireframeBox(dst, new Vector3(-ext.x, 0f, -ext.z), new Vector3(ext.x, hM, ext.z), 0.024f, MaterialIdCatalog.OakWood);
                return;
            }
            for (int s = 0; s < slots.Length; s++)
            {
                ref readonly BlueprintSlotSpec slot = ref slots[s];
                Vector3 c = slot.LocalOffset;
                Vector3 h = slot.HalfSize;
                if (slot.Material == RequiredSlotMaterial.WoodenWheel)
                {
                    EmitWireframeWheel(dst, c, radius: Mathf.Max(h.y, h.z), halfThick: h.x, lineT: 0.024f, MaterialIdCatalog.OakWood);
                }
                else
                {
                    byte matId = slot.Material switch
                    {
                        RequiredSlotMaterial.Stone => MaterialIdCatalog.StoneBrick,
                        RequiredSlotMaterial.Clay => MaterialIdCatalog.Clay,
                        RequiredSlotMaterial.Fiber => MaterialIdCatalog.WoodPlank,
                        _ => MaterialIdCatalog.OakWood
                    };
                    EmitWireframeBox(dst, c - h, c + h, 0.022f, matId);
                }
            }
        }

        private static void EmitWireframeWheel(List<FacetedVoxelTriangle> dst, Vector3 center, float radius, float halfThick, float lineT, byte matId)
        {
            // 8 kenarli tekerlek cemberi + 2 capraz parmaklik (oyuncu bunun Ahsap Tekerlek yuvasi oldugunu aninda anlar!)
            const int segs = 8;
            for (int i = 0; i < segs; i++)
            {
                float a0 = (i / (float)segs) * Mathf.PI * 2f;
                float a1 = ((i + 1) / (float)segs) * Mathf.PI * 2f;
                Vector3 p0 = center + new Vector3(0f, Mathf.Sin(a0) * radius, Mathf.Cos(a0) * radius);
                Vector3 p1 = center + new Vector3(0f, Mathf.Sin(a1) * radius, Mathf.Cos(a1) * radius);
                Vector3 min = Vector3.Min(p0, p1) - new Vector3(halfThick, lineT, lineT);
                Vector3 max = Vector3.Max(p0, p1) + new Vector3(halfThick, lineT, lineT);
                EmitBox(dst, min, max, matId);
            }
            // Merkez gobek + dikey/yatay parmaklik
            EmitBox(dst, center - new Vector3(halfThick, radius * 0.92f, lineT), center + new Vector3(halfThick, radius * 0.92f, lineT), matId);
            EmitBox(dst, center - new Vector3(halfThick, lineT, radius * 0.92f), center + new Vector3(halfThick, lineT, radius * 0.92f), matId);
        }

        private static string GetKindLabel(TimberBuildPreviewKind kind) => kind switch
        {
            TimberBuildPreviewKind.LogArchCart => "Kütük El Arabası",
            TimberBuildPreviewKind.WoodScaffolding => "Ahşap İskele (2×2×2m)",
            TimberBuildPreviewKind.ParbuckleRamp2To1 => "Parbuckle 2:1 Rampa",
            TimberBuildPreviewKind.GinPoleHoist => "Gin Pole Vinç",
            TimberBuildPreviewKind.SawhorseBench => "Bıçkı Sehpası",
            TimberBuildPreviewKind.StoneFireplace => "Taş Şömine & Baca",
            TimberBuildPreviewKind.WoodBed => "Ahşap Yatak",
            TimberBuildPreviewKind.HingedDoor => "Menteşeli Ahşap Kapı",
            TimberBuildPreviewKind.WindowShutter => "Pencere Kepengi",
            TimberBuildPreviewKind.StorageChest => "Ahşap Eşya Sandığı",
            TimberBuildPreviewKind.TableAndBench => "Ahşap Masa & Bank",
            TimberBuildPreviewKind.WallTorchSconce => "Duvar Meşalesi",
            TimberBuildPreviewKind.WattleWall => "İlkel Dal Örgü Duvar",
            TimberBuildPreviewKind.MortarMixingTrough => "Ahşap Harç Teknesi",
            TimberBuildPreviewKind.FirewoodDryingRack => "Odun Kurutma Rafı",
            TimberBuildPreviewKind.HearthPotAndDryingPole => "Ocak Kazanı & Kurutma Sırığı",
            TimberBuildPreviewKind.RainWaterBarrel => "Yağmur Suyu Fıçısı",
            TimberBuildPreviewKind.PantryShelfAndJars => "Kiler Rafı & Küpler",
            TimberBuildPreviewKind.WallToolAndWeaponRack => "Duvar Alet / Silah Askısı",
            TimberBuildPreviewKind.WovenRugAndHideMat => "Hasır / Post Zemin Halısı",
            TimberBuildPreviewKind.RootCellarTrapdoor => "Zemin Altı Kiler Kapağı",
            TimberBuildPreviewKind.OilTallowLamp => "Dumansız Yağ Kandili",
            TimberBuildPreviewKind.StairRailingSegment => "Merdiven Korkuluğu",
            TimberBuildPreviewKind.MechanicalSawmill => "Yel Değirmenli Mekanik Hızar",
            TimberBuildPreviewKind.SimpleWoodenLadder => "Ahşap El Merdiveni (3.4m)",
            TimberBuildPreviewKind.FiredBrick => "Pişmiş Tuğla",
            TimberBuildPreviewKind.AshlarBlock => "Kesme Taş Blok",
            TimberBuildPreviewKind.AdobeBrick => "Kerpiç Tuğla",
            TimberBuildPreviewKind.MortarBucket => "Harçlı Örgü",
            TimberBuildPreviewKind.FreshConcreteBucket => "Taze Beton Dökümü",
            TimberBuildPreviewKind.GrobetonLevelingBucket => "Grobeton Tesviye Tabakası",
            TimberBuildPreviewKind.RomanPozzolanaConcreteBucket => "Roma Puzolan Betonu",
            TimberBuildPreviewKind.HydraulicResonanceConcreteBucket => "Hidrolik Rezonans Betonu",
            TimberBuildPreviewKind.TimberFormworkBoard => "Ahşap Kalıp Tahtası",
            TimberBuildPreviewKind.SteelRebarBundle => "Çelik Donatı Kafesi",
            TimberBuildPreviewKind.TimberWedgeShoringProp => "Ahşap Kama Dikmesi",
            TimberBuildPreviewKind.IronScrewJackProp => "Demir Vidalı Dikme",
            TimberBuildPreviewKind.SteelHBeamColumn => "Çelik H-Profil Kolon",
            TimberBuildPreviewKind.SteelXBraceAndDeck => "Çelik Çapraz & Trapez Sac",
            TimberBuildPreviewKind.SiteTarpaulinShed => "Şantiye Branda Sundurması",
            TimberBuildPreviewKind.StrawShippingCrate => "Samanlı Nakliye Sandığı",
            _ => "Kütük"
        };

        private static string GetAxeModeTitle(Stage1RigidTimberBridge.AxeCarpentryToolMode mode) => mode switch
        {
            Stage1RigidTimberBridge.AxeCarpentryToolMode.VerticalWallGroove => "🪵 DİKEY DUVAR OLUĞU AÇMA",
            Stage1RigidTimberBridge.AxeCarpentryToolMode.SideMortiseAndNotch => "🏗️ YAN KİRİŞ YUVASI & ZIVANA / EYER",
            Stage1RigidTimberBridge.AxeCarpentryToolMode.StructuralTrimAndCut => "🪚 YAPI KESİM & DİREK BUDAMA",
            Stage1RigidTimberBridge.AxeCarpentryToolMode.TopBeamSaddle => "🪓 TEPE KİRİŞ BEŞİĞİ (U-OLUK)",
            _ => "🪓 AĞAÇ & YERDEKİ KÜTÜK KESİMİ (Yapı Korumalı 🛡️)"
        };

        private static DagRequiredTool ResolveHeldDagTool(
            in VisualInventorySlot activeSlot,
            Stage1HolsterAndBackpackController holsterCtrl,
            bool hasRealLog)
        {
            if (holsterCtrl.IsCarryingRoundLog)
            {
                return DagRequiredTool.TimberLog;
            }
            if (holsterCtrl.IsCarryingLongPlanks)
            {
                return DagRequiredTool.TimberPlank;
            }
            if (!activeSlot.IsEmpty)
            {
                switch (activeSlot.Kind)
                {
                    case InventoryItemKind.ToolShovel:
                        return DagRequiredTool.Shovel;
                    case InventoryItemKind.ToolAxe:
                    case InventoryItemKind.ToolAdze:
                    case InventoryItemKind.ToolHandSaw:
                        return DagRequiredTool.AxeCarpentry;
                    case InventoryItemKind.TimberPlank:
                    case InventoryItemKind.StairKit:
                    case InventoryItemKind.WattlePanel:
                    case InventoryItemKind.ThatchBundle:
                    case InventoryItemKind.RoofTile:
                    case InventoryItemKind.WoodShingle:
                        return DagRequiredTool.TimberPlank;
                    case InventoryItemKind.FiredBrick:
                    case InventoryItemKind.AshlarBlock:
                    case InventoryItemKind.AdobeBrick:
                    case InventoryItemKind.MortarBucket:
                        return DagRequiredTool.MasonryBlockAndMortar;
                    case InventoryItemKind.WoodenArchCentering:
                        return DagRequiredTool.ArchCenteringKit;
                    case InventoryItemKind.TimberFormworkBoard:
                    case InventoryItemKind.TimberWedgeShoringProp:
                    case InventoryItemKind.IronScrewJackProp:
                        return DagRequiredTool.FormworkAndProps;
                    case InventoryItemKind.SteelRebarBundle:
                        return DagRequiredTool.RebarBundle;
                    case InventoryItemKind.FreshConcreteBucket:
                    case InventoryItemKind.GrobetonLevelingBucket:
                    case InventoryItemKind.RomanPozzolanaConcreteBucket:
                    case InventoryItemKind.HydraulicResonanceConcreteBucket:
                    case InventoryItemKind.IronTampingRod:
                    case InventoryItemKind.WoodenFormworkMallet:
                    case InventoryItemKind.ResonanceCompactionStaff:
                        return DagRequiredTool.ConcretePourBucket;
                    case InventoryItemKind.SteelHBeamColumn:
                    case InventoryItemKind.SteelXBraceAndDeck:
                    case InventoryItemKind.SteelAnchorBoltSet:
                    case InventoryItemKind.SteelGuyWireBrace:
                    case InventoryItemKind.BlacksmithBoxSpannerAndDriftPin:
                        return DagRequiredTool.SteelBeamAndWrench;
                    case InventoryItemKind.ToolTrowel:
                    case InventoryItemKind.SlakedLimePaste:
                    case InventoryItemKind.QuicklimePowder:
                        return DagRequiredTool.TrowelOrPlaster;
                    case InventoryItemKind.LogDebarked:
                    case InventoryItemKind.TimberBeam:
                    case InventoryItemKind.GroovedTimberPost:
                        return DagRequiredTool.TimberLog;
                }
            }
            if (hasRealLog)
            {
                return DagRequiredTool.TimberLog;
            }
            return DagRequiredTool.TimberLog;
        }

        private static BlueprintPieceKind MapDagNodeToBlueprintKind(in BlueprintDagNode node)
        {
            return node.Layer switch
            {
                DagLayer.L0_FoundationPit => BlueprintPieceKind.Post,
                DagLayer.L1_Post => BlueprintPieceKind.Post,
                DagLayer.L2a_WallLog => BlueprintPieceKind.WallLog,
                DagLayer.L2b_FloorBeamOrPlate => node.ElementKind == PlanElementKind.RidgeOrTieBeam
                    ? BlueprintPieceKind.RidgeOrTieBeam
                    : BlueprintPieceKind.FloorBeam,
                DagLayer.L3_FloorDeckOrStair => BlueprintPieceKind.FloorDeck,
                DagLayer.L4a_RidgeAndRafter => node.ElementKind == PlanElementKind.RidgeOrTieBeam
                    ? BlueprintPieceKind.RidgeOrTieBeam
                    : BlueprintPieceKind.RoofSlope,
                DagLayer.L4b_RoofPlank or DagLayer.L4c_RidgeCap => BlueprintPieceKind.RoofSlope,
                _ => BlueprintPieceKind.WallLog
            };
        }

        private static bool TryResolveDagNodeSpanAxis(
            BlueprintDependencyDag dag,
            in BlueprintDagNode node,
            out Vector3 spanAxis)
        {
            spanAxis = Vector3.up;
            if (node.Layer == DagLayer.L0_FoundationPit || node.Layer == DagLayer.L1_Post)
            {
                return true;
            }

            int probeId = node.NodeId;
            for (int hop = 0; hop < 12; hop++)
            {
                ReadOnlySpan<int> prereqs = dag.GetPrerequisites(probeId);
                if (prereqs.Length >= 2)
                {
                    ref readonly BlueprintDagNode pA = ref dag.GetNode(prereqs[0]);
                    ref readonly BlueprintDagNode pB = ref dag.GetNode(prereqs[1]);
                    Vector3 delta = new Vector3(
                        pB.WorldPosition.X - pA.WorldPosition.X,
                        pB.WorldPosition.Y - pA.WorldPosition.Y,
                        pB.WorldPosition.Z - pA.WorldPosition.Z);
                    if (node.Layer == DagLayer.L4c_RidgeCap)
                    {
                        Vector3 flatDelta = new Vector3(delta.x, 0f, delta.z);
                        Vector3 alongRidge = Vector3.Cross(Vector3.up, flatDelta);
                        if (alongRidge.sqrMagnitude > 1e-4f)
                        {
                            spanAxis = alongRidge.normalized;
                            return true;
                        }
                    }
                    else if (delta.sqrMagnitude > 1e-4f)
                    {
                        spanAxis = delta.normalized;
                        return true;
                    }
                    break;
                }

                if (prereqs.Length == 1)
                {
                    ref readonly BlueprintDagNode parent = ref dag.GetNode(prereqs[0]);
                    if (parent.Layer == DagLayer.L2a_WallLog)
                    {
                        probeId = parent.NodeId;
                        continue;
                    }
                }
                break;
            }
            return false;
        }

        private string GetCachedGuidedDagHint(
            Stage1TimberBlueprintPlannerController blueprintPlanner,
            in BlueprintDagNode node,
            bool isToolMatch)
        {
            BuildingSchoolPlanKind school = blueprintPlanner.ModularPlanGraph.School;
            bool isSteel = blueprintPlanner.ModularPlanGraph.IsSteelFrameVariant;
            if (_lastGuidedDagNodeId == node.NodeId &&
                _lastGuidedDagLayer == node.Layer &&
                _lastGuidedDagElemKind == node.ElementKind &&
                _lastGuidedDagSchool == school &&
                _lastGuidedDagIsSteel == isSteel &&
                _lastGuidedDagToolMatch == isToolMatch &&
                Mathf.Abs(_lastGuidedDagLenM - node.TargetLengthM) <= 0.01f)
            {
                return _cachedGuidedDagHint;
            }

            _lastGuidedDagNodeId = node.NodeId;
            _lastGuidedDagLayer = node.Layer;
            _lastGuidedDagElemKind = node.ElementKind;
            _lastGuidedDagSchool = school;
            _lastGuidedDagIsSteel = isSteel;
            _lastGuidedDagToolMatch = isToolMatch;
            _lastGuidedDagLenM = node.TargetLengthM;

            _cachedGuidedDagHint = Stage1TimberBlueprintPlannerController.BuildSchoolAwareDagStepHint(school, isSteel, in node);
            blueprintPlanner.NotifyGuidedHudStepDisplayed(
                school,
                isSteel,
                Stage1TimberBlueprintPlannerController.GetDagLayerTag(node.Layer),
                _cachedGuidedDagHint);
            return _cachedGuidedDagHint;
        }

        private void UpdateGuidedTargetAndLogGlow(
            UnityEngine.Camera? cam,
            Transform playerTr,
            Stage1MatterCrystalAndMiningController miningCtrl,
            Stage1HolsterAndBackpackController holsterCtrl,
            bool hasRealLog,
            in VisualInventorySlot activeSlot,
            Stage1RigidTimberBridge rigidTimberBridge,
            Stage1StructuralCollapseBridge collapseBridge,
            Stage1TimberBlueprintPlannerController? blueprintPlanner,
            out Vector3? guidedBeamTargetPos,
            out string guidedHint)
        {
            guidedBeamTargetPos = null;
            guidedHint = string.Empty;

            if (blueprintPlanner == null)
            {
                if (_guidedBeaconGo != null) _guidedBeaconGo.SetActive(false);
                if (_guidedLogGlowGo != null) _guidedLogGlowGo.SetActive(false);
                return;
            }

            BlueprintPieceKind stepKind;
            Vector3 stepPos;
            Quaternion stepRot = Quaternion.identity;
            float stepLenM;
            bool isDagActive = blueprintPlanner.DependencyDag.NodeCount > 0;
            bool isDagPit = false;
            bool isDagTimberLogNeed = false;
            bool isDagPost = false;
            bool isDagWallLog = false;
            bool isDagPlankBox = false;
            bool isDagToolMatch = false;

            if (isDagActive)
            {
                Vector3 camPos = cam != null ? cam.transform.position : playerTr.position + Vector3.up * 1.55f;
                Vector3 camFwd = cam != null ? cam.transform.forward : playerTr.forward;
                Vector3 aimHit = miningCtrl.HasAimHit && miningCtrl.AimHit.distance <= 14.0f
                    ? miningCtrl.AimHit.point
                    : camPos + camFwd * 5.0f;
                DagRequiredTool heldDagTool = ResolveHeldDagTool(in activeSlot, holsterCtrl, hasRealLog);

                if (!blueprintPlanner.TrySelectBestReadyTarget(
                        camPos, camFwd, aimHit, heldDagTool,
                        out BlueprintDagNode bestDagNode, out isDagToolMatch))
                {
                    if (_guidedBeaconGo != null) _guidedBeaconGo.SetActive(false);
                    if (_guidedLogGlowGo != null) _guidedLogGlowGo.SetActive(false);
                    return;
                }

                stepKind = MapDagNodeToBlueprintKind(in bestDagNode);
                stepPos = new Vector3(bestDagNode.WorldPosition.X, bestDagNode.WorldPosition.Y, bestDagNode.WorldPosition.Z);
                stepLenM = bestDagNode.TargetLengthM;
                isDagPit = bestDagNode.Layer == DagLayer.L0_FoundationPit;
                isDagPost = bestDagNode.Layer == DagLayer.L1_Post;
                isDagWallLog = bestDagNode.Layer == DagLayer.L2a_WallLog;
                isDagPlankBox = bestDagNode.Layer is DagLayer.L3_FloorDeckOrStair or DagLayer.L4b_RoofPlank or DagLayer.L4c_RidgeCap;
                isDagTimberLogNeed = bestDagNode.Layer is DagLayer.L1_Post or DagLayer.L2a_WallLog or DagLayer.L2b_FloorBeamOrPlate or DagLayer.L4a_RidgeAndRafter;

                if (!isDagPit && !isDagPost && TryResolveDagNodeSpanAxis(blueprintPlanner.DependencyDag, in bestDagNode, out Vector3 spanAxis))
                {
                    stepRot = Quaternion.FromToRotation(Vector3.up, spanAxis);
                }

                if (bestDagNode.Layer == DagLayer.L2b_FloorBeamOrPlate ||
                    bestDagNode.Layer == DagLayer.L4a_RidgeAndRafter ||
                    bestDagNode.ElementKind == PlanElementKind.FloorBeam ||
                    bestDagNode.ElementKind == PlanElementKind.RidgeOrTieBeam)
                {
                    guidedBeamTargetPos = stepPos;
                }

                guidedHint = GetCachedGuidedDagHint(blueprintPlanner, in bestDagNode, isDagToolMatch);
            }
            else
            {
                if (!blueprintPlanner.TryGetNextGuidedBuildStep(
                        playerTr.position,
                        out stepKind,
                        out stepPos,
                        out stepRot,
                        out stepLenM,
                        out _,
                        out guidedHint))
                {
                    if (_guidedBeaconGo != null) _guidedBeaconGo.SetActive(false);
                    if (_guidedLogGlowGo != null) _guidedLogGlowGo.SetActive(false);
                    return;
                }

                if (stepKind == BlueprintPieceKind.FloorBeam || stepKind == BlueprintPieceKind.RidgeOrTieBeam)
                {
                    guidedBeamTargetPos = stepPos;
                }
            }

            // Hedef parcayi parlat (Nabizli Altin-Turkuaz 3B Cerceve)
            EnsureGuidedGlowMaterial();
            float pulse = 0.45f + 0.45f * Mathf.PingPong(Time.unscaledTime * 2.8f, 1.0f);
            Color glowCol = isDagActive
                ? (isDagToolMatch
                    ? new Color(1.00f, 0.86f, 0.20f, pulse)
                    : new Color(0.18f, 0.96f, 1.00f, pulse))
                : (stepKind is BlueprintPieceKind.FloorBeam or BlueprintPieceKind.RidgeOrTieBeam or BlueprintPieceKind.RoofSlope
                    ? new Color(0.18f, 0.96f, 1.00f, pulse)
                    : new Color(1.00f, 0.86f, 0.20f, pulse));
            if (_guidedGlowMat != null)
            {
                _guidedGlowMat.color = glowCol;
                if (_guidedGlowMat.HasProperty("_BaseColor")) _guidedGlowMat.SetColor("_BaseColor", glowCol);
            }

            float targetLen = isDagPit ? 0.35f : Mathf.Max(0.8f, stepLenM);
            float targetThick = isDagPit
                ? 0.90f
                : (isDagPlankBox || stepKind == BlueprintPieceKind.RoofSlope ? 0.24f : 0.48f);
            if (_guidedBeaconGo == null || Mathf.Abs(_lastBeaconLenM - targetLen) > 0.15f || Mathf.Abs(_lastBeaconThickM - targetThick) > 0.08f)
            {
                if (_guidedBeaconGo != null) UnityEngine.Object.Destroy(_guidedBeaconGo);
                _guidedBeaconGo = new GameObject("GuidedBuildBeacon3D");
                _guidedBeaconGo.AddComponent<MeshFilter>();
                var mr = _guidedBeaconGo.AddComponent<MeshRenderer>();
                mr.sharedMaterial = _guidedGlowMat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;

                _meshScratch.Clear();
                float ht = targetThick * 0.5f;
                float hl = targetLen * 0.5f;
                Vector3 halfBox = (!isDagActive && stepKind == BlueprintPieceKind.RoofSlope)
                    ? new Vector3(hl, ht, 1.4f)
                    : new Vector3(ht, hl, ht);
                EmitWireframeBox(_meshScratch, -halfBox, halfBox, 0.040f, MaterialIdCatalog.OakWood);
                _guidedBeaconGo.GetComponent<MeshFilter>().sharedMesh =
                    HybridSurfaceNetsAndShapeMesher.BuildUnityMeshZeroGc(_meshScratch, "Mesh_GuidedBeacon");
                _lastBeaconLenM = targetLen;
                _lastBeaconThickM = targetThick;
            }
            _guidedBeaconGo.transform.SetPositionAndRotation(stepPos, stepRot);
            _guidedBeaconGo.SetActive(true);

            // Direk/Kiris/Duvar/Mertek adimiysa (yalnizca ahşap ekollerde) yerdeki uygun kutugu parlat + otomatik olcuyu oner!
            bool isTimberSchool = blueprintPlanner.ModularPlanGraph.School is BuildingSchoolPlanKind.LogPostAndFill or BuildingSchoolPlanKind.LogCabinNotched;
            bool needsTimberLog = isTimberSchool && (isDagActive
                ? isDagTimberLogNeed
                : stepKind is BlueprintPieceKind.Post or BlueprintPieceKind.FloorBeam or BlueprintPieceKind.RidgeOrTieBeam or BlueprintPieceKind.WallLog);
            if (needsTimberLog && stepLenM >= 0.8f)
            {
                bool isPostStep = isDagActive ? isDagPost : stepKind == BlueprintPieceKind.Post;
                bool isWallLogStep = isDagActive ? isDagWallLog : stepKind == BlueprintPieceKind.WallLog;
                if (!_hasManualMeasuredCut && !isPostStep)
                {
                    float reqCut = Mathf.Clamp(stepLenM + (isWallLogStep ? 0.14f : 0.0f), 0.85f, 16.0f);
                    SavedCarpentryCutLengthM = reqCut;
                }

                float minSearchLen = isPostStep ? Mathf.Max(2.2f, stepLenM - 0.5f) : stepLenM;
                if (collapseBridge.TryFindBestFallenLogForTargetLength(
                        playerTr.position, 28.0f, minSearchLen,
                        out Vector3 logCenter, out Vector3 logAxis, out float foundLogLen, out float foundLogDiam, out _))
                {
                    if (_guidedLogGlowGo == null || Mathf.Abs(_lastLogGlowLenM - foundLogLen) > 0.15f)
                    {
                        if (_guidedLogGlowGo != null) UnityEngine.Object.Destroy(_guidedLogGlowGo);
                        _guidedLogGlowGo = new GameObject("GuidedGroundLogHighlight3D");
                        _guidedLogGlowGo.AddComponent<MeshFilter>();
                        var lmr = _guidedLogGlowGo.AddComponent<MeshRenderer>();
                        lmr.sharedMaterial = _guidedGlowMat;
                        lmr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                        lmr.receiveShadows = false;

                        _meshScratch.Clear();
                        float r = foundLogDiam * 0.5f + 0.09f;
                        EmitWireframeBox(_meshScratch, new Vector3(-r, -foundLogLen * 0.5f - 0.05f, -r), new Vector3(r, foundLogLen * 0.5f + 0.05f, r), 0.036f, MaterialIdCatalog.OakWood);
                        _guidedLogGlowGo.GetComponent<MeshFilter>().sharedMesh =
                            HybridSurfaceNetsAndShapeMesher.BuildUnityMeshZeroGc(_meshScratch, "Mesh_GuidedLogGlow");
                        _lastLogGlowLenM = foundLogLen;
                    }
                    Quaternion qLog = Quaternion.FromToRotation(Vector3.up, logAxis.sqrMagnitude > 1e-4f ? logAxis.normalized : Vector3.forward);
                    _guidedLogGlowGo.transform.SetPositionAndRotation(logCenter, qLog);
                    _guidedLogGlowGo.SetActive(true);
                    return;
                }
            }

            if (_guidedLogGlowGo != null) _guidedLogGlowGo.SetActive(false);
            _ = rigidTimberBridge;
        }

        private void EnsureGuidedGlowMaterial()
        {
            if (_guidedGlowMat != null) return;
            Shader? sh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            _guidedGlowMat = new Material(sh);
            Color c = new Color(0.20f, 0.96f, 1.00f, 0.78f);
            _guidedGlowMat.color = c;
            if (_guidedGlowMat.HasProperty("_Surface")) _guidedGlowMat.SetFloat("_Surface", 1f);
            if (_guidedGlowMat.HasProperty("_Blend")) _guidedGlowMat.SetFloat("_Blend", 0f);
            if (_guidedGlowMat.HasProperty("_SrcBlend")) _guidedGlowMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            if (_guidedGlowMat.HasProperty("_DstBlend")) _guidedGlowMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            if (_guidedGlowMat.HasProperty("_ZWrite")) _guidedGlowMat.SetInt("_ZWrite", 0);
            _guidedGlowMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            _guidedGlowMat.renderQueue = 3260;
            if (_guidedGlowMat.HasProperty("_BaseColor")) _guidedGlowMat.SetColor("_BaseColor", c);
        }

        private bool StepAxeCarpentryModesAndHologram(
            UnityEngine.Camera cam,
            bool shiftHeld,
            Stage1MatterCrystalAndMiningController miningCtrl,
            Stage1HolsterAndBackpackController holsterCtrl,
            Stage1RigidTimberBridge rigidTimberBridge,
            Stage1StructuralCollapseBridge collapseBridge,
            Dictionary<(int cx, int cz), uint[]>? worldChunks,
            Vector3? guidedBeamTargetPos,
            Stage1TimberBlueprintPlannerController? blueprintPlanner,
            out string hudHint)
        {
            hudHint = string.Empty;

            // Akilli Otomatik Balta Asistani: Baktigin yere gore (Zivana / Kesim / Kiris Yuvasi / Oluk / Budama) otomatik ayarlar!
            if (_axeAutoAssistEnabled)
            {
                Stage1RigidTimberBridge.AxeCarpentryToolMode targetAutoMode = _axeCarpentryMode;
                if (collapseBridge.IsAimingNearFallenLogEndForAutoTenon(cam.transform.position, cam.transform.forward, 4.25f, out bool needsTenon) && needsTenon)
                {
                    targetAutoMode = Stage1RigidTimberBridge.AxeCarpentryToolMode.SideMortiseAndNotch;
                }
                else if (collapseBridge.TryInspectAimedFallenLogCutRuler(cam.transform.position, cam.transform.forward, 4.25f, out _, out _, out _))
                {
                    targetAutoMode = Stage1RigidTimberBridge.AxeCarpentryToolMode.TreeAndLooseChop;
                }
                else
                {
                    // Wave 4 DAG Balta Asistani: Dikili direge bakarken once hazir DAG cocuklarina sor (0-GC)!
                    Vector3? effectiveBeamHintPos = guidedBeamTargetPos;
                    bool resolvedByDagHint = false;
                    if (blueprintPlanner != null &&
                        blueprintPlanner.DependencyDag.NodeCount > 0 &&
                        rigidTimberBridge.TryRaycastAnyPiece(
                            cam.transform.position, cam.transform.forward, 4.25f,
                            out int aimedPieceIdx, out Vector3 aimedHitPt, out _, out _) &&
                        (uint)aimedPieceIdx < (uint)rigidTimberBridge.ActivePieceCount &&
                        rigidTimberBridge.RawPieceRemovedFlags[aimedPieceIdx] == 0)
                    {
                        ref readonly RigidStructurePiece aimedPiece = ref rigidTimberBridge.RawPiecesBuffer[aimedPieceIdx];
                        if (aimedPiece.Kind == RigidTimberPieceKind.Post &&
                            aimedPiece.State == RigidTimberState.StaticAnchored)
                        {
                            Vector3 postWorldPos = new Vector3(aimedPiece.Position.X, aimedPiece.Position.Y, aimedPiece.Position.Z);
                            if (blueprintPlanner.TryGetReadyCarpentryHintForPost(
                                    postWorldPos,
                                    out bool needsWallGroove,
                                    out bool needsBeamMortise,
                                    out float suggestedHeightY))
                            {
                                float postTopY = postWorldPos.y + aimedPiece.LengthM * 0.5f;
                                if (needsBeamMortise && !needsWallGroove)
                                {
                                    effectiveBeamHintPos = new Vector3(postWorldPos.x, suggestedHeightY, postWorldPos.z);
                                    targetAutoMode = (suggestedHeightY >= postTopY - 0.48f || aimedHitPt.y >= postTopY - 0.42f)
                                        ? Stage1RigidTimberBridge.AxeCarpentryToolMode.TopBeamSaddle
                                        : Stage1RigidTimberBridge.AxeCarpentryToolMode.SideMortiseAndNotch;
                                    resolvedByDagHint = true;
                                }
                                else if (needsWallGroove && !needsBeamMortise)
                                {
                                    targetAutoMode = Stage1RigidTimberBridge.AxeCarpentryToolMode.VerticalWallGroove;
                                    resolvedByDagHint = true;
                                }
                                else if (needsWallGroove && needsBeamMortise)
                                {
                                    if (aimedHitPt.y >= postTopY - 0.42f)
                                    {
                                        targetAutoMode = Stage1RigidTimberBridge.AxeCarpentryToolMode.TopBeamSaddle;
                                    }
                                    else if (aimedHitPt.y >= suggestedHeightY + 1.85f)
                                    {
                                        targetAutoMode = Stage1RigidTimberBridge.AxeCarpentryToolMode.SideMortiseAndNotch;
                                    }
                                    else
                                    {
                                        targetAutoMode = Stage1RigidTimberBridge.AxeCarpentryToolMode.VerticalWallGroove;
                                    }
                                    resolvedByDagHint = true;
                                }
                            }
                        }
                    }

                    if (!resolvedByDagHint &&
                        rigidTimberBridge.TryInspectPostForAutoAxeMode(
                            cam.transform.position, cam.transform.forward, 4.25f, effectiveBeamHintPos,
                            out bool useMortise, out bool useTrim, out bool useTopSaddle))
                    {
                        if (useTrim) targetAutoMode = Stage1RigidTimberBridge.AxeCarpentryToolMode.StructuralTrimAndCut;
                        else if (useTopSaddle) targetAutoMode = Stage1RigidTimberBridge.AxeCarpentryToolMode.TopBeamSaddle;
                        else if (useMortise) targetAutoMode = Stage1RigidTimberBridge.AxeCarpentryToolMode.SideMortiseAndNotch;
                        else targetAutoMode = Stage1RigidTimberBridge.AxeCarpentryToolMode.VerticalWallGroove;
                    }
                }

                if (targetAutoMode != _lastAutoSwitchedMode)
                {
                    _axeCarpentryMode = targetAutoMode;
                    _lastAutoSwitchedMode = targetAutoMode;
                    _axeManualSectorOffset = 0;
                }
            }

            bool inGrooveOrMortise =
                _axeCarpentryMode == Stage1RigidTimberBridge.AxeCarpentryToolMode.VerticalWallGroove ||
                _axeCarpentryMode == Stage1RigidTimberBridge.AxeCarpentryToolMode.SideMortiseAndNotch ||
                _axeCarpentryMode == Stage1RigidTimberBridge.AxeCarpentryToolMode.TopBeamSaddle;

            // [R]: Oluk ve Zivana kiplerinde secili yuzu direk etrafinda 45° dondur!
            if (inGrooveOrMortise && Input.GetKeyDown(KeyCode.R))
            {
                _axeManualSectorOffset = (_axeManualSectorOffset + (shiftHeld ? 7 : 1)) & 7;
            }

            // [J]: Cift Direk Otomatik Hizalama <-> Sadece Tek Direk gecisi (Shift/Kosma ile cakismaz!)
            if (inGrooveOrMortise && Input.GetKeyDown(KeyCode.J))
            {
                _axePairBothPosts = !_axePairBothPosts;
                miningCtrl.LastFeedbackText = _axePairBothPosts
                    ? "🔗 ÇİFT DİREK EŞLEME AÇIK ([J]): Oluk açarken karşı direk de otomatik aynı eksende oyulur!"
                    : "🎯 TEK DİREK KİPİ ([J]): Yalnızca baktığınız direğin seçili yüzü oyulur.";
            }

            // [K]: Acilmis olugu veya eyer kertigini geri kapatma (Alt/Geri Atilma ile SIFIR cakisma!)
            if (inGrooveOrMortise && Input.GetKeyDown(KeyCode.K))
            {
                if (rigidTimberBridge.TryUndoAxeCarpentryKeyK(
                        _axeCarpentryMode,
                        _axeManualSectorOffset,
                        cam.transform.position,
                        cam.transform.forward,
                        4.25f,
                        worldChunks,
                        out string undoMsg))
                {
                    miningCtrl.LastFeedbackText = undoMsg;
                    return true;
                }
            }

            bool hasTimberTarget = rigidTimberBridge.TryEvaluateAxeCarpentryPreview(
                _axeCarpentryMode,
                _axeManualSectorOffset,
                _axePairBothPosts,
                cam.transform.position,
                cam.transform.forward,
                4.25f,
                worldChunks,
                out Stage1RigidTimberBridge.AxeCarpentryPreviewState st);

            if (hasTimberTarget && st.HasTarget)
            {
                if (st.PieceIdx != _lastAimedAxePostIdx)
                {
                    _lastAimedAxePostIdx = st.PieceIdx;
                    _axeManualSectorOffset = 0;
                    rigidTimberBridge.TryEvaluateAxeCarpentryPreview(
                        _axeCarpentryMode, 0, _axePairBothPosts, cam.transform.position, cam.transform.forward, 4.25f, worldChunks, out st);
                }

                hudHint = st.HudText;
                UpdateAxeCarpentryHologramMesh(in st);

                // Kip 1, 2, 3'te [Sol Tik] dogrudan tam onizlenen yuzeye/halkaya milimetrik uygulanir (savurma sirasinda kayma olmaz!)
                if (_axeCarpentryMode != Stage1RigidTimberBridge.AxeCarpentryToolMode.TreeAndLooseChop &&
                    Time.frameCount >= _ignorePlaceUntilFrame &&
                    Input.GetMouseButtonDown(0))
                {
                    if (rigidTimberBridge.TryExecuteAxeCarpentryAction(
                            _axeCarpentryMode,
                            _axeManualSectorOffset,
                            _axePairBothPosts,
                            cam.transform.position,
                            cam.transform.forward,
                            4.25f,
                            worldChunks,
                            out byte salvMat,
                            out int salvCnt,
                            out string actMsg))
                    {
                        if (salvCnt > 0)
                        {
                            if (salvMat == MaterialIdCatalog.WoodPlank)
                            {
                                // U2/U3: Yapi kalas/tahta fire parcasi asla cebe TimberPlank olarak girmez; fiziksel kisa tahta olarak yere duser!
                                Vector3 dropFwd = new Vector3(cam.transform.forward.x, 0f, cam.transform.forward.z);
                                if (dropFwd.sqrMagnitude < 1e-4f) dropFwd = Vector3.forward;
                                dropFwd.Normalize();
                                collapseBridge.SpawnExactLengthFallenPlank(
                                    cam.transform.position + dropFwd * 1.15f - Vector3.up * 0.45f,
                                    dropFwd,
                                    MaterialIdCatalog.OakWood,
                                    Mathf.Max(TimberCrossSectionPlanner.MinBoardLengthM, salvCnt * 0.50f),
                                    collapseBridge.DefaultVoxelMaterial,
                                    0.15f,
                                    0.03f);
                            }
                            else
                            {
                                holsterCtrl.InventoryUi.TryAddHarvestedWorldItem(InventoryItemKind.SplitFirewood, salvMat, salvCnt, miningCtrl);
                            }
                        }
                        miningCtrl.LastFeedbackText = actMsg;
                        return true;
                    }
                }
                return false;
            }

            if (_axeCarpentryGhostGo != null) _axeCarpentryGhostGo.SetActive(false);

            if (_axeCarpentryMode == Stage1RigidTimberBridge.AxeCarpentryToolMode.SideMortiseAndNotch &&
                collapseBridge.TryInspectAimedFallenLogTenonEnd(
                    cam.transform.position, cam.transform.forward, 4.25f,
                    out _, out _, out byte curTenonMask, out float tenonLogLenM, out _, out _))
            {
                int carved = (curTenonMask & 1) + ((curTenonMask >> 1) & 1);
                hudHint = carved >= 2
                    ? $"✅ ZIVANA DİLİ HAZIR (2/2 Uç — {tenonLogLenM:F2}m) | [E] ile al ve oluklu direklere sür!"
                    : $"🪓 ZIVANA DİLİ YONTMA ({carved}/2 Uç — {tenonLogLenM:F2}m) | [Sol Tık] Baktığın Kütük Ucunu Yont!";
                if (Time.frameCount >= _ignorePlaceUntilFrame && Input.GetMouseButtonDown(0) &&
                    collapseBridge.TryCarveAimedFallenLogTenonEnd(cam.transform.position, cam.transform.forward, 4.25f, out string carveMsg))
                {
                    miningCtrl.LastFeedbackText = carveMsg;
                    return true;
                }
            }
            else if (_axeCarpentryMode == Stage1RigidTimberBridge.AxeCarpentryToolMode.TreeAndLooseChop &&
                     SavedCarpentryCutLengthM > 0.50f &&
                     collapseBridge.TryInspectExactCutOnFallenLog(
                         cam.transform.position, cam.transform.forward, 4.25f, SavedCarpentryCutLengthM,
                         out float totLen, out _, out _, out Vector3 cutRingPos, out Vector3 cutAxis, out float cutDiam, out string exactHint))
            {
                hudHint = exactHint;
                DrawExactCutRingHologram(cutRingPos, cutAxis, cutDiam * 0.5f, Mathf.Abs(totLen - SavedCarpentryCutLengthM) <= 0.12f);
                if (Time.frameCount >= _ignorePlaceUntilFrame && Input.GetMouseButtonDown(0) &&
                    collapseBridge.TryCutFallenTreeLogAtExactLength(cam.transform.position, cam.transform.forward, 4.25f, SavedCarpentryCutLengthM, out string exactCutMsg))
                {
                    _ignorePlaceUntilFrame = Time.frameCount + 3;
                    miningCtrl.LastFeedbackText = exactCutMsg;
                    return true;
                }
            }
            else if (_axeCarpentryMode == Stage1RigidTimberBridge.AxeCarpentryToolMode.TreeAndLooseChop &&
                     collapseBridge.TryInspectAimedFallenLogCutRuler(cam.transform.position, cam.transform.forward, 3.85f, out float lM, out float rM, out float totM))
            {
                hudHint = $"📏 AĞAÇ KESİM CETVELİ: Sol {lM:F2}m | Sağ {rM:F2}m (Toplam {totM:F2}m) — [Sol Tık] Kes | [M] Direkten Ölç | [V] Kip";
            }
            else
            {
                hudHint = SavedCarpentryCutLengthM > 0.50f
                    ? $"{GetAxeModeTitle(_axeCarpentryMode)} | Kayıtlı Ölçü: {SavedCarpentryCutLengthM:F2}m ([Shift+M] Sil) | [V] Kip"
                    : $"{GetAxeModeTitle(_axeCarpentryMode)} | [V] Kip Değiştir | [M] Direk Arası Ölç";
            }
            return false;
        }

        private void DrawExactCutRingHologram(Vector3 ringCenter, Vector3 axis, float radM, bool exactMatch)
        {
            EnsureGhostMaterial();
            if (_axeCarpentryGhostGo == null)
            {
                _axeCarpentryGhostGo = new GameObject("AxeCarpentry3DHologram");
                _axeCarpentryGhostGo.AddComponent<MeshFilter>();
                var mr = _axeCarpentryGhostGo.AddComponent<MeshRenderer>();
                mr.sharedMaterial = _ghostMat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
            }
            _meshScratch.Clear();
            Vector3 ax = axis.sqrMagnitude > 1e-4f ? axis.normalized : Vector3.forward;
            Vector3 u = Mathf.Abs(ax.y) > 0.8f ? Vector3.right : Vector3.up;
            Vector3 v = Vector3.Cross(ax, u).normalized;
            u = Vector3.Cross(v, ax).normalized;
            float ringR = Mathf.Max(0.26f, radM + 0.06f);
            EmitOrientedSlab(_meshScratch, ringCenter + u * ringR, u, v, ax, ringR * 2.1f, 0.065f, 0.065f, MaterialIdCatalog.WoodPlank);
            EmitOrientedSlab(_meshScratch, ringCenter - u * ringR, u, v, ax, ringR * 2.1f, 0.065f, 0.065f, MaterialIdCatalog.WoodPlank);
            EmitOrientedSlab(_meshScratch, ringCenter + v * ringR, v, u, ax, ringR * 2.1f, 0.065f, 0.065f, MaterialIdCatalog.WoodPlank);
            EmitOrientedSlab(_meshScratch, ringCenter - v * ringR, v, u, ax, ringR * 2.1f, 0.065f, 0.065f, MaterialIdCatalog.WoodPlank);
            SetGhostTintColor(exactMatch ? new Color(0.24f, 0.96f, 0.48f, 0.78f) : new Color(1.00f, 0.84f, 0.22f, 0.85f));
            _axeCarpentryGhostGo.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            _axeCarpentryGhostGo.GetComponent<MeshFilter>().sharedMesh = HybridSurfaceNetsAndShapeMesher.BuildUnityMeshZeroGc(_meshScratch, "Mesh_AxeExactCutHolo");
            _axeCarpentryGhostGo.SetActive(true);
        }

        private void UpdateAxeCarpentryHologramMesh(in Stage1RigidTimberBridge.AxeCarpentryPreviewState st)
        {
            if (st.Mode == Stage1RigidTimberBridge.AxeCarpentryToolMode.TreeAndLooseChop &&
                st.PieceKind == RigidTimberPieceKind.Post)
            {
                if (_axeCarpentryGhostGo != null) _axeCarpentryGhostGo.SetActive(false);
                return;
            }

            EnsureGhostMaterial();
            if (_axeCarpentryGhostGo == null)
            {
                _axeCarpentryGhostGo = new GameObject("AxeCarpentry3DHologram");
                _axeCarpentryGhostGo.AddComponent<MeshFilter>();
                var mr = _axeCarpentryGhostGo.AddComponent<MeshRenderer>();
                mr.sharedMaterial = _ghostMat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
            }

            _meshScratch.Clear();
            Color holoCol = new Color(0.22f, 0.98f, 0.48f, 0.72f);

            if (st.Mode == Stage1RigidTimberBridge.AxeCarpentryToolMode.VerticalWallGroove &&
                st.PieceKind == RigidTimberPieceKind.Post)
            {
                holoCol = st.AlreadyCarved
                    ? new Color(0.35f, 0.85f, 1.00f, 0.65f)
                    : new Color(0.18f, 0.98f, 0.45f, 0.76f);

                Vector3 fwd = st.FaceDirWorld.sqrMagnitude > 1e-4f ? st.FaceDirWorld.normalized : Vector3.forward;
                Vector3 right = new Vector3(-fwd.z, 0f, fwd.x);
                float r = st.PieceRadiusM + 0.025f;
                float botY = Mathf.Max(st.PieceCenter.y - st.PieceLengthM * 0.5f + 0.15f, st.HitWorldPt.y - 1.45f);
                float topY = Mathf.Min(st.PieceCenter.y + st.PieceLengthM * 0.5f - 0.15f, st.HitWorldPt.y + 1.45f);
                Vector3 faceBase = new Vector3(st.PieceCenter.x, 0f, st.PieceCenter.z) + fwd * r;

                // 1) Direk yuzeyinde parlak 3B dikey U-oluk seridi
                EmitOrientedSlab(_meshScratch, new Vector3(faceBase.x, (botY + topY) * 0.5f, faceBase.z), fwd, right, Vector3.up,
                    width: 0.16f, height: Mathf.Max(0.4f, topY - botY), depth: 0.07f, MaterialIdCatalog.WoodPlank);

                // 2) Oluk yonunu net gosteren kalin 3B disari ok (Shaft + 2 Kanat!)
                Vector3 arrowOrigin = new Vector3(faceBase.x, st.HitWorldPt.y, faceBase.z) + fwd * 0.34f;
                EmitOrientedSlab(_meshScratch, arrowOrigin, fwd, right, Vector3.up, width: 0.08f, height: 0.08f, depth: 0.58f, MaterialIdCatalog.WoodPlank);
                Vector3 tip = arrowOrigin + fwd * 0.32f;
                EmitOrientedSlab(_meshScratch, tip - fwd * 0.10f + right * 0.11f, (fwd - right).normalized, (fwd + right).normalized, Vector3.up, 0.07f, 0.08f, 0.26f, MaterialIdCatalog.WoodPlank);
                EmitOrientedSlab(_meshScratch, tip - fwd * 0.10f - right * 0.11f, (fwd + right).normalized, (right - fwd).normalized, Vector3.up, 0.07f, 0.08f, 0.26f, MaterialIdCatalog.WoodPlank);

                // 3) Karsi direk hizadaysa iki direk arasina parlayan yesil 3B hizalama baglanti cizgisi!
                if (st.PairedPostIdx >= 0)
                {
                    Vector3 pStart = new Vector3(faceBase.x, st.HitWorldPt.y, faceBase.z);
                    Vector3 pEnd = new Vector3(st.PairedPostFacePt.x, st.HitWorldPt.y, st.PairedPostFacePt.z);
                    Vector3 spanVec = pEnd - pStart;
                    float spanLen = spanVec.magnitude;
                    if (spanLen > 0.25f)
                    {
                        Vector3 sDir = spanVec / spanLen;
                        Vector3 sRight = new Vector3(-sDir.z, 0f, sDir.x);
                        EmitOrientedSlab(_meshScratch, (pStart + pEnd) * 0.5f, sDir, sRight, Vector3.up, 0.055f, 0.055f, spanLen, MaterialIdCatalog.WoodPlank);
                        // Karsi direk ic yuzunde de karsilikli oluk izi!
                        EmitOrientedSlab(_meshScratch, pEnd, -sDir, sRight, Vector3.up, 0.16f, 1.40f, 0.07f, MaterialIdCatalog.WoodPlank);
                    }
                }
            }
            else if (st.Mode == Stage1RigidTimberBridge.AxeCarpentryToolMode.SideMortiseAndNotch)
            {
                holoCol = new Color(1.00f, 0.78f, 0.20f, 0.76f);
                if (st.PieceKind == RigidTimberPieceKind.Post)
                {
                    Vector3 fwd = st.FaceDirWorld.sqrMagnitude > 1e-4f ? st.FaceDirWorld.normalized : Vector3.forward;
                    Vector3 right = new Vector3(-fwd.z, 0f, fwd.x);
                    Vector3 pocketPos = new Vector3(st.PieceCenter.x, st.HitWorldPt.y, st.PieceCenter.z) + fwd * (st.PieceRadiusM + 0.04f);
                    EmitOrientedSlab(_meshScratch, pocketPos, fwd, right, Vector3.up, width: 0.28f, height: 0.42f, depth: 0.14f, MaterialIdCatalog.WoodPlank);
                    EmitOrientedSlab(_meshScratch, pocketPos + Vector3.down * 0.23f + fwd * 0.08f, fwd, right, Vector3.up, width: 0.32f, height: 0.07f, depth: 0.24f, MaterialIdCatalog.WoodPlank);

                    if (st.PairedPostIdx >= 0)
                    {
                        Vector3 pEnd = new Vector3(st.PairedPostFacePt.x, st.HitWorldPt.y, st.PairedPostFacePt.z);
                        Vector3 spanVec = pEnd - pocketPos;
                        float spanLen = spanVec.magnitude;
                        if (spanLen > 0.25f)
                        {
                            Vector3 sDir = spanVec / spanLen;
                            Vector3 sRight = new Vector3(-sDir.z, 0f, sDir.x);
                            EmitOrientedSlab(_meshScratch, (pocketPos + pEnd) * 0.5f, sDir, sRight, Vector3.up, 0.06f, 0.06f, spanLen, MaterialIdCatalog.WoodPlank);
                            EmitOrientedSlab(_meshScratch, pEnd, -sDir, sRight, Vector3.up, 0.28f, 0.42f, 0.14f, MaterialIdCatalog.WoodPlank);
                        }
                    }
                }
                else
                {
                    Vector3 endDir = st.FaceDirWorld.sqrMagnitude > 1e-4f ? st.FaceDirWorld.normalized : Vector3.right;
                    Vector3 notchPos = st.PieceCenter + endDir * Mathf.Max(0.1f, st.PieceLengthM * 0.5f - 0.34f) + Vector3.up * (st.PieceRadiusM * 0.65f);
                    Vector3 right = Vector3.Cross(Vector3.up, endDir).normalized;
                    if (right.sqrMagnitude < 1e-4f) right = Vector3.right;
                    EmitOrientedSlab(_meshScratch, notchPos, endDir, right, Vector3.up, width: st.PieceRadiusM * 2.1f, height: 0.22f, depth: 0.42f, MaterialIdCatalog.WoodPlank);
                }
            }
            else if (_axeCarpentryMode == Stage1RigidTimberBridge.AxeCarpentryToolMode.TopBeamSaddle &&
                     st.PieceKind == RigidTimberPieceKind.Post)
            {
                holoCol = st.AlreadyCarved
                    ? new Color(0.32f, 0.90f, 1.00f, 0.72f)
                    : new Color(0.24f, 1.00f, 0.48f, 0.80f);
                Vector3 fwd = st.FaceDirWorld.sqrMagnitude > 1e-4f ? st.FaceDirWorld.normalized : Vector3.forward;
                Vector3 right = new Vector3(-fwd.z, 0f, fwd.x);
                Vector3 topCenter = new Vector3(st.PieceCenter.x, st.PieceCenter.y + st.PieceLengthM * 0.5f, st.PieceCenter.z);
                float r = st.PieceRadiusM;
                // Direk tepesinde parlak 3B U-Besik sol/sag yan kulakcik ve alt yatak!
                EmitOrientedSlab(_meshScratch, topCenter + right * (r * 0.72f), fwd, right, Vector3.up, width: 0.08f, height: 0.24f, depth: r * 1.85f, MaterialIdCatalog.WoodPlank);
                EmitOrientedSlab(_meshScratch, topCenter - right * (r * 0.72f), fwd, right, Vector3.up, width: 0.08f, height: 0.24f, depth: r * 1.85f, MaterialIdCatalog.WoodPlank);
                EmitOrientedSlab(_meshScratch, topCenter - Vector3.up * 0.08f, fwd, right, Vector3.up, width: r * 1.50f, height: 0.06f, depth: r * 1.85f, MaterialIdCatalog.WoodPlank);
                // Yon oku
                EmitOrientedSlab(_meshScratch, topCenter + fwd * (r + 0.35f), fwd, right, Vector3.up, width: 0.08f, height: 0.08f, depth: 0.62f, MaterialIdCatalog.WoodPlank);
                if (st.PairedPostIdx >= 0)
                {
                    Vector3 spanVec = st.PairedPostFacePt - topCenter;
                    float spanLen = spanVec.magnitude;
                    if (spanLen > 0.25f)
                    {
                        Vector3 sDir = spanVec / spanLen;
                        Vector3 sRight = new Vector3(-sDir.z, 0f, sDir.x);
                        EmitOrientedSlab(_meshScratch, (topCenter + st.PairedPostFacePt) * 0.5f, sDir, sRight, Vector3.up, 0.06f, 0.06f, spanLen, MaterialIdCatalog.WoodPlank);
                    }
                }
            }
            else
            {
                // Kip 3 (Yapi Kesim & Cati Ustu Budama) veya Kip 0 Serbest Kutuk Kesim Halkasi!
                holoCol = st.IsSafePostTopTrim
                    ? new Color(0.20f, 0.94f, 1.00f, 0.78f) // Turkuaz: Guvenli cati ustu direk budama!
                    : new Color(1.00f, 0.24f, 0.20f, 0.78f); // Kirmizi: Kesim halkasi!

                Vector3 axis = (st.PieceRot * Vector3.up).normalized;
                float tAlong = Vector3.Dot(st.HitWorldPt - st.PieceCenter, axis);
                Vector3 ringCenter = st.PieceCenter + axis * tAlong;
                Vector3 u = Mathf.Abs(axis.y) > 0.8f ? Vector3.right : Vector3.up;
                Vector3 v = Vector3.Cross(axis, u).normalized;
                u = Vector3.Cross(v, axis).normalized;
                float ringR = Mathf.Max(0.26f, st.PieceRadiusM + 0.055f);
                EmitOrientedSlab(_meshScratch, ringCenter + u * ringR, u, v, axis, ringR * 2.1f, 0.06f, 0.06f, MaterialIdCatalog.WoodPlank);
                EmitOrientedSlab(_meshScratch, ringCenter - u * ringR, u, v, axis, ringR * 2.1f, 0.06f, 0.06f, MaterialIdCatalog.WoodPlank);
                EmitOrientedSlab(_meshScratch, ringCenter + v * ringR, v, u, axis, ringR * 2.1f, 0.06f, 0.06f, MaterialIdCatalog.WoodPlank);
                EmitOrientedSlab(_meshScratch, ringCenter - v * ringR, v, u, axis, ringR * 2.1f, 0.06f, 0.06f, MaterialIdCatalog.WoodPlank);
            }

            SetGhostTintColor(holoCol);
            _axeCarpentryGhostGo.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            var mf = _axeCarpentryGhostGo.GetComponent<MeshFilter>();
            mf.sharedMesh = HybridSurfaceNetsAndShapeMesher.BuildUnityMeshZeroGc(_meshScratch, "Mesh_AxeCarpentryHolo");
            _axeCarpentryGhostGo.SetActive(_meshScratch.Count > 0);
        }

        private static void EmitOrientedSlab(
            List<FacetedVoxelTriangle> dst,
            Vector3 center,
            Vector3 fwd,
            Vector3 right,
            Vector3 up,
            float width,
            float height,
            float depth,
            byte matId)
        {
            Vector3 rx = right.normalized * (width * 0.5f);
            Vector3 uy = up.normalized * (height * 0.5f);
            Vector3 fz = fwd.normalized * (depth * 0.5f);

            Vector3 p000 = center - rx - uy - fz;
            Vector3 p100 = center + rx - uy - fz;
            Vector3 p010 = center - rx + uy - fz;
            Vector3 p110 = center + rx + uy - fz;
            Vector3 p001 = center - rx - uy + fz;
            Vector3 p101 = center + rx - uy + fz;
            Vector3 p011 = center - rx + uy + fz;
            Vector3 p111 = center + rx + uy + fz;

            EmitQuad(dst, p000, p010, p110, p100, -fwd, matId);
            EmitQuad(dst, p101, p111, p011, p001, fwd, matId);
            EmitQuad(dst, p001, p011, p010, p000, -right, matId);
            EmitQuad(dst, p100, p110, p111, p101, right, matId);
            EmitQuad(dst, p010, p011, p111, p110, up, matId);
            EmitQuad(dst, p001, p000, p100, p101, -up, matId);
        }

        private static void EmitWireframeBox(List<FacetedVoxelTriangle> dst, Vector3 min, Vector3 max, float t, byte matId)
        {
            // 4 dikey kose kenari
            EmitBox(dst, new Vector3(min.x, min.y, min.z), new Vector3(min.x + t, max.y, min.z + t), matId);
            EmitBox(dst, new Vector3(max.x - t, min.y, min.z), new Vector3(max.x, max.y, min.z + t), matId);
            EmitBox(dst, new Vector3(min.x, min.y, max.z - t), new Vector3(min.x + t, max.y, max.z), matId);
            EmitBox(dst, new Vector3(max.x - t, min.y, max.z - t), new Vector3(max.x, max.y, max.z), matId);
            // 4 alt yatay kenar
            EmitBox(dst, new Vector3(min.x, min.y, min.z), new Vector3(max.x, min.y + t, min.z + t), matId);
            EmitBox(dst, new Vector3(min.x, min.y, max.z - t), new Vector3(max.x, min.y + t, max.z), matId);
            EmitBox(dst, new Vector3(min.x, min.y, min.z), new Vector3(min.x + t, min.y + t, max.z), matId);
            EmitBox(dst, new Vector3(max.x - t, min.y, min.z), new Vector3(max.x, min.y + t, max.z), matId);
            // 4 ust yatay kenar
            EmitBox(dst, new Vector3(min.x, max.y - t, min.z), new Vector3(max.x, max.y, min.z + t), matId);
            EmitBox(dst, new Vector3(min.x, max.y - t, max.z - t), new Vector3(max.x, max.y, max.z), matId);
            EmitBox(dst, new Vector3(min.x, max.y - t, min.z), new Vector3(min.x + t, max.y, max.z), matId);
            EmitBox(dst, new Vector3(max.x - t, max.y - t, min.z), new Vector3(max.x, max.y, max.z), matId);
        }

        private static void EmitBox(List<FacetedVoxelTriangle> dst, Vector3 min, Vector3 max, byte matId)
        {
            EmitQuad(dst, new Vector3(min.x, min.y, min.z), new Vector3(min.x, max.y, min.z), new Vector3(max.x, max.y, min.z), new Vector3(max.x, min.y, min.z), Vector3.back, matId);
            EmitQuad(dst, new Vector3(max.x, min.y, max.z), new Vector3(max.x, max.y, max.z), new Vector3(min.x, max.y, max.z), new Vector3(min.x, min.y, max.z), Vector3.forward, matId);
            EmitQuad(dst, new Vector3(min.x, min.y, max.z), new Vector3(min.x, max.y, max.z), new Vector3(min.x, max.y, min.z), new Vector3(min.x, min.y, min.z), Vector3.left, matId);
            EmitQuad(dst, new Vector3(max.x, min.y, min.z), new Vector3(max.x, max.y, min.z), new Vector3(max.x, max.y, max.z), new Vector3(max.x, min.y, max.z), Vector3.right, matId);
            EmitQuad(dst, new Vector3(min.x, max.y, min.z), new Vector3(min.x, max.y, max.z), new Vector3(max.x, max.y, max.z), new Vector3(max.x, max.y, min.z), Vector3.up, matId);
            EmitQuad(dst, new Vector3(min.x, min.y, max.z), new Vector3(min.x, min.y, min.z), new Vector3(max.x, min.y, min.z), new Vector3(max.x, min.y, max.z), Vector3.down, matId);
        }

        private static void EmitQuad(List<FacetedVoxelTriangle> dst, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n, byte matId)
        {
            var va = new SysVec3(a.x, a.y, a.z);
            var vb = new SysVec3(b.x, b.y, b.z);
            var vc = new SysVec3(c.x, c.y, c.z);
            var vd = new SysVec3(d.x, d.y, d.z);
            var vn = new SysVec3(n.x, n.y, n.z);
            dst.Add(new FacetedVoxelTriangle { V0 = va, V1 = vb, V2 = vc, Normal = vn, MaterialId = matId, FacetShade = 215, AmbientOcclusion = 255 });
            dst.Add(new FacetedVoxelTriangle { V0 = va, V1 = vc, V2 = vd, Normal = vn, MaterialId = matId, FacetShade = 215, AmbientOcclusion = 255 });
        }
    }
}
#endif
