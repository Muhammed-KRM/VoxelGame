#if UNITY_5_3_OR_NEWER
#nullable enable
using System; using Stratocraft.Contracts.Items;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using Stratocraft.Core.Construction;
using Stratocraft.Core.Constants;
using Stratocraft.Core.Logging;
using Stratocraft.Core.Modding;
using Stratocraft.Physics.RigidTimber;
using Stratocraft.Voxel.Data;
using Stratocraft.Voxel.Jobs;
using Stratocraft.WorldGen;
using UnityEngine;
using UnityEngine.Rendering;
using Debug = UnityEngine.Debug;
using Input = Stratocraft.Character.StratocraftDualInput;
using SysVec3 = System.Numerics.Vector3;
using SysQuat = System.Numerics.Quaternion;

namespace Stratocraft.Character
{
    public enum BlueprintDrawTool : byte
    {
        WallLine = 0,         // The Forest tarzi: 1. Tik Baslangic -> Surukle -> 2. Tik Kilit & Zincirle! ([Ctrl] 90° Dik)
        RectangleRoom = 1,    // 1. Tik Kose A -> Surukle -> 2. Tik Kose B (Tam dikdortgen oda + 4 duvar + kiris + doseme)
        FloorDeckArea = 2,    // 1. Tik Kose A -> Surukle -> 2. Tik Kose B (Kat doseme tabliyesi)
        GableRoofArea = 3,    // 1. Tik Kose A -> Surukle -> 2. Tik Kose B (Besik cati + tepe mahya kirisi)
        DoorOrWindowCut = 4,  // Herhangi bir kattaki tek bir duvar bolumune Kapi (2.0m) veya Pencere (1.0m) boslugu ac!
        SingleSupportPost = 5,// Kirmizi/zayif bir kirisin altina tekli destek diregi ekle
        HipRoofArea = 6,      // 4 egimli kirma cati: kalkan ucgeni sifir, 4 yuzey mahyaya kapanir!
        AutoHouseShell = 7    // 1. Tik Kose A -> Surukle -> 2. Tik Kose B: Istenen boyutta tam 1-3 katli bos ev kabugu!
    }

    /// <summary>
    /// [N] The Forest Tarzi Tıkla-Uzat 3B Çok Katlı Ev Planı & Canlı Yapısal Dayanıklılık Simülatörü.
    /// - [H] (veya PageUp/PageDown): 1. Kat (+0.0m) -> 2. Kat (+2.6m) -> 3. Kat (+5.2m) kat değiştirme!
    /// - [Ctrl] Basılı: 90° Tam Düz & Karşı Köşe Hizalı Dikdörtgen (bırakınca tamamen serbest açı!).
    /// - [V] Araç Değiştir: Duvar Hattı, Dikdörtgen Oda, Kat Döşemesi, Beşik Çatı, Kapı/Pencere Aç, Tekli Direk.
    /// - [J] Araç Seçeneği: Otomatik Ara Direk (Açık/Kapalı) veya Kapı/Pencere seçimi.
    /// </summary>
    public sealed partial class Stage1TimberBlueprintPlannerController
    {
        private struct PreviewNodeItem
        {
            public BlueprintNodeSpec Spec;
            public int WallBayId;
            public uint SlotRoleHash32;
        }

        private sealed class PlacedBlueprintNode
        {
            public BlueprintNodeSpec Spec;
            public BlueprintNodeEvaluation Eval;
            public int WallBayId;
            public uint SlotRoleHash32;
            public PlanBuildStage BuildStage;
            public PlanElementKind ElementKind;
            public int StoryIndex;
            public bool IsPerimeterKeyAnchor;
            public int DagNodeId = -1;
        }

        private sealed class OpeningMarkerVisual
        {
            public int WallBayId;
            public bool IsWindow;
            public Vector3 BayBase;
            public Quaternion BayRot;
            public float BaySpan;
        }

        private sealed class BlueprintUndoSnapshot
        {
            public List<(BlueprintNodeSpec Spec, int WallBayId)> Nodes = new();
            public List<(int WallBayId, bool IsWindow, Vector3 BayBase, Quaternion BayRot, float BaySpan)> Openings = new();
            public bool HasRefAxis;
            public float RefAxisYawDeg;
        }

        private const float StoryHeightM = 2.95f;
        private const float GroundPostHeightM = 3.60f; // 0.65m gomulu + 2.95m 1. kat yuksekligi!
        private const float DefaultPostEmbedM = 0.65f;
        private const float MaxAutoBaySpanM = 3.20f;
        private const float StandardPlankWidthM = 0.24f;
        private const float StandardPlankPitchM = 0.242f;
        private const float StandardPlankThicknessM = 0.045f;
        private const float StandardPlankLengthM = 2.20f;

        private readonly List<PlacedBlueprintNode> _nodes = new(1024);
        private readonly List<PlacedBlueprintNode> _nodePool = new(1024);
        private readonly List<OpeningMarkerVisual> _openingMarkers = new(32);
        private readonly List<OpeningMarkerVisual> _openingMarkerPool = new(32);
        private readonly List<BlueprintUndoSnapshot> _undoStack = new(24);
        private readonly List<PreviewNodeItem> _previewItems = new(64);
        private BlueprintNodeSpec[] _analyzeSpecsBuf = new BlueprintNodeSpec[1024];
        private BlueprintNodeEvaluation[] _analyzeEvalsBuf = new BlueprintNodeEvaluation[1024];
        private readonly StringBuilder _fpsHudSb = new(256);
        private readonly GUIContent _fpsHudStatusContent = new();
        private readonly GUIContent _fpsHudDiagContent = new();
        private readonly GUIContent _fpsHudCountsContent = new();
        private readonly GUIContent _fpsHudBomContent = new();
        private static readonly GUIContent _fpsHudLegendContent = new("Altın: Kaz/Alet | Zümrüt: Hazır | [N] Plan");
        private static readonly GUIContent _fpsHudClearContent = new("Planı Temizle");

        // R5.3: Olay-tabanli 12m Santiye BOM tamponu & 0-GC onbellekli Turkce HUD satiri
        public SiteBomTrackerBuffer SiteBomTracker { get; } = new();
        private bool _fpsHudHasBomLine;
        private bool _fpsHudBomLowStock;
        private float _nextBomScanTime;
        private int _cachedShovelHintMode = -1;
        private int _cachedShovelHintDistTenths = -1;
        private string _cachedShovelHintText = string.Empty;
        private int _fpsHudCachedNodeCount = -1;
        private int _fpsHudCachedBuilt = -1;
        private int _fpsHudCachedStability = -1;
        private int _fpsHudCachedCollapse = -1;
        private int _fpsHudCachedReadyDig = -1;
        private int _fpsHudCachedReadyBuild = -1;

        // [R2-HUD] School-aware guided hint cache & discrete transition logger (0-GC steady state)
        private BuildingSchoolPlanKind _cachedGuidedHintSchool = (BuildingSchoolPlanKind)255;
        private bool _cachedGuidedHintIsSteel;
        private int _cachedGuidedHintNodeId = -1;
        private DagLayer _cachedGuidedHintLayer;
        private PlanElementKind _cachedGuidedHintElemKind;
        private BlueprintPieceKind _cachedGuidedHintLegacyKind;
        private bool _cachedGuidedHintIsLegacy;
        private float _cachedGuidedHintLenM = -1f;
        private string _cachedGuidedHintText = string.Empty;

        private BuildingSchoolPlanKind _lastLoggedHudSchool = (BuildingSchoolPlanKind)255;
        private bool _lastLoggedHudIsSteel;
        private string _lastLoggedHudLayer = string.Empty;
        private string _lastLoggedHudHint = string.Empty;

        // O(deg) reaktif dunya olayi abonelikleri (cift abonelik korumali, 0-GC)
        private Stage1RigidTimberBridge? _subscribedBridge;
        private Action<float, float, float, BlueprintPieceKind>? _onBridgePieceAnchoredCached;
        private Action<float, float, float, BlueprintPieceKind>? _onBridgePieceDemolishedCached;

        // FPS modunda eldeki alet + nisangah DAG hedef durumu (0-GC)
        private DagRequiredTool _lastObservedHeldTool = DagRequiredTool.TimberLog;
        private bool _hasObservedHeldTool;
        private int _crosshairTargetDagNodeId = -1;
        private bool _crosshairTargetIsToolMatch;

        // 1x1 Dik Tirmanma Merdiveni (VerticalLadderHatch) -> SiteRig tirmanma hacmi senkronizasyonu (0-GC)
        public Stage1TimberSiteRigController? SiteRigControllerRef { get; set; }
        private readonly uint[] _registeredArchLadderTokens = new uint[16];
        private int _registeredArchLadderTokenCount;
        private readonly Vector3[] _ladderFallbackSumPosScratch = new Vector3[16];
        private readonly float[] _ladderFallbackMinYScratch = new float[16];
        private readonly float[] _ladderFallbackMaxYScratch = new float[16];
        private readonly float[] _ladderFallbackYawScratch = new float[16];
        private readonly int[] _ladderFallbackCountsScratch = new int[16];
        private readonly int[] _ladderFallbackStoryScratch = new int[16];

        private PlacedBlueprintNode RentPlacedNode()
        {
            int poolCount = _nodePool.Count;
            if (poolCount > 0)
            {
                PlacedBlueprintNode reused = _nodePool[poolCount - 1];
                _nodePool.RemoveAt(poolCount - 1);
                return reused;
            }
            return new PlacedBlueprintNode();
        }

        private void ReleaseAllPlacedNodesToPool()
        {
            for (int i = _nodes.Count - 1; i >= 0; i--)
            {
                PlacedBlueprintNode n = _nodes[i];
                n.Spec = default;
                n.Eval = default;
                n.WallBayId = 0;
                n.SlotRoleHash32 = 0u;
                n.BuildStage = 0;
                n.ElementKind = PlanElementKind.Post;
                n.StoryIndex = 0;
                n.IsPerimeterKeyAnchor = false;
                n.DagNodeId = -1;
                _nodePool.Add(n);
            }
            _nodes.Clear();
        }

        private OpeningMarkerVisual RentOpeningMarker()
        {
            int poolCount = _openingMarkerPool.Count;
            if (poolCount > 0)
            {
                OpeningMarkerVisual reused = _openingMarkerPool[poolCount - 1];
                _openingMarkerPool.RemoveAt(poolCount - 1);
                return reused;
            }
            return new OpeningMarkerVisual();
        }

        private void ReleaseAllOpeningMarkersToPool()
        {
            for (int i = _openingMarkers.Count - 1; i >= 0; i--)
            {
                _openingMarkerPool.Add(_openingMarkers[i]);
            }
            _openingMarkers.Clear();
        }

        private void EnsureSubscribedToBridge(Stage1RigidTimberBridge? bridge)
        {
            if (ReferenceEquals(_subscribedBridge, bridge)) return;
            UnsubscribeFromBridge();
            if (bridge == null) return;

            _onBridgePieceAnchoredCached ??= OnBridgeWorldPieceAnchored;
            _onBridgePieceDemolishedCached ??= OnBridgeWorldPieceDemolished;
            bridge.WorldPieceAnchored += _onBridgePieceAnchoredCached;
            bridge.WorldPieceDemolished += _onBridgePieceDemolishedCached;
            _subscribedBridge = bridge;
        }

        private void UnsubscribeFromBridge()
        {
            if (_subscribedBridge == null) return;
            if (_onBridgePieceAnchoredCached != null)
            {
                _subscribedBridge.WorldPieceAnchored -= _onBridgePieceAnchoredCached;
            }
            if (_onBridgePieceDemolishedCached != null)
            {
                _subscribedBridge.WorldPieceDemolished -= _onBridgePieceDemolishedCached;
            }
            _subscribedBridge = null;
        }

        private void OnBridgeWorldPieceAnchored(float worldX, float worldY, float worldZ, BlueprintPieceKind kind)
        {
            if (IsDrawingModeActive || DependencyDag.NodeCount == 0) return;
            NotifyWorldPieceBuilt(new Vector3(worldX, worldY, worldZ), kind);
        }

        private void OnBridgeWorldPieceDemolished(float worldX, float worldY, float worldZ, BlueprintPieceKind kind)
        {
            if (IsDrawingModeActive || DependencyDag.NodeCount == 0) return;
            NotifyWorldPieceUnbuilt(new Vector3(worldX, worldY, worldZ), kind);
        }

        private uint _nextNodeId = 1;
        private int _nextWallBayId = 1;

        private BlueprintDrawTool _tool = BlueprintDrawTool.WallLine;
        private int _activeStoryIndex;              // [H]: 0 = 1. Kat (+0.0m), 1 = 2. Kat (+2.6m), 2 = 3. Kat (+5.2m)
        private bool _autoIntermediatePosts = true; // [J]: 3.2m ustu duvarlara otomatik ara direk koy
        private bool _cutoutIsWindow;               // [J]: DoorOrWindowCut icin false=Kapi, true=Pencere
        private bool _autoHouseIncludeFireplace = true; // [J]: AutoHouseShell icinde somine/baca kosesi isareti
        private bool _hasAutoHouseFireplaceCorner;
        private Vector3 _autoHouseFireplacePos;
        private readonly List<(Vector3 basePos, Quaternion rot, float span)> _pendingAutoWindows = new(4);
        private int _pendingAutoDoorBayId;
        private Vector3 _pendingAutoDoorBase;
        private Quaternion _pendingAutoDoorRot = Quaternion.identity;
        private float _pendingAutoDoorSpanM;
        private bool _hasPendingAutoDoor;
        private float _lastAutoShellLenF;
        private float _lastAutoShellLenR;
        private float _refAxisYawDeg;               // Ilk duvar ekseni ([Ctrl] 90° dikdortgen kilidi)
        private bool _hasRefAxis;
        private float _manualYawDeg;

        private bool _hasAnchor;
        private Vector3 _anchorGroundPos;
        private float _lastDragLengthM;
        private float _lastDragWidthM;

        // Ilke 6: AutoHouseShell ve Oto Cati icin canli hayalet onizleme -> acik kullanici onayi ([Enter] / Sol Tik) gecidi
        private bool _awaitingAutoShellConfirm;
        private Vector3 _pendingAutoShellEndPt;
        private bool _awaitingAutoRoofConfirm;
        private bool _pendingAutoRoofIsHip;
        private int _pendingAutoRoofPostCount;
        private float _pendingAutoRoofEaveDeltaY;
        private readonly List<PreviewNodeItem> _pendingAutoRoofItems = new(96);

        public bool IsAwaitingAutoConfirm => _awaitingAutoShellConfirm || _awaitingAutoRoofConfirm;

        private int _lastSyncedRealPieceCount = -1;
        private float _nextSyncTime;
        private ArchitectSiteCameraController? _cachedArchitectCam;

        // 0-GC Hayalet Onizleme & Hologram Durumu (0 GameObject, 0 Leaked Mesh!)
        private bool _hasFpsPreviewVisual;
        private BlueprintStabilityTier _fpsPreviewTier = BlueprintStabilityTier.SafeGreen;
        private bool _hasOpeningPreviewVisual;
        private Vector3 _openingPreviewBase;
        private Quaternion _openingPreviewRot = Quaternion.identity;
        private float _openingPreviewSpan;
        private bool _openingPreviewIsWindow;

        public bool IsDrawingModeActive { get; private set; }
        public bool ConsumedClickThisFrame { get; private set; }
        public bool ConsumedKeyQThisFrame { get; private set; }
        public bool ConsumedKeyKThisFrame { get; private set; }
        public bool IsConsumingKeyR => IsDrawingModeActive;
        public int NodeCount => _nodes.Count;
        public int OpeningMarkerCount => _openingMarkers.Count;
        public int ActiveStoryIndex => _activeStoryIndex;
        public BlueprintDrawTool ActiveTool => _tool;
        public bool AutoIntermediatePosts => _autoIntermediatePosts;
        public bool IsCutoutWindowMode => _cutoutIsWindow;
        public bool AutoHouseIncludeFireplace => _autoHouseIncludeFireplace;
        public bool HasAutoHouseFireplaceCorner => _hasAutoHouseFireplaceCorner;
        public Vector3 AutoHouseFireplacePos => _autoHouseFireplacePos;
        public bool SuppressDirectKeyVTap { get; set; } = true;
        public double LastAnalyzeMs { get; private set; }
        public double LastRebuildMs { get; private set; }
        public int LastDrawCallCount { get; private set; }
        public int LastVisiblePosts { get; private set; }
        public int LastVisibleWalls { get; private set; }
        public int LastVisibleRoofs { get; private set; }
        public int PlannerNodeGoCount => 0;
        public int LeakedMeshCount => 0;
        public int PlannerMaterialCount => (_sharedSolidMat != null ? 1 : 0) + (_sharedLineMat != null ? 1 : 0);

        public void OpenDrawingWithTool(BlueprintDrawTool tool, int storyIdx = -1, bool windowCut = false, Stage1MatterCrystalAndMiningController? miningCtrl = null)
        {
            IsDrawingModeActive = true;
            _tool = tool;
            _activeModularTool = tool switch
            {
                BlueprintDrawTool.WallLine => ModularPlannerTool.WallLine,
                BlueprintDrawTool.DoorOrWindowCut => ModularPlannerTool.OpeningOrStair,
                BlueprintDrawTool.AutoHouseShell => ModularPlannerTool.StarterPreset,
                _ => ModularPlannerTool.RoomDrag
            };
            if (tool == BlueprintDrawTool.DoorOrWindowCut)
            {
                _cutoutIsWindow = windowCut;
            }
            if (storyIdx >= 0 && storyIdx < ModularBuildingPlanGraph.MaxStories)
            {
                _activeStoryIndex = storyIdx;
            }
            _hasAnchor = false;
            CancelActiveModularDrags();
            _hologramDirty = true;
            _uiRectsDirty = true;
            if (miningCtrl != null)
            {
                string label = tool == BlueprintDrawTool.DoorOrWindowCut ? (windowCut ? "Pencere Boşluğu" : "Kapı Boşluğu") : GetToolLabel(tool);
                miningCtrl.LastFeedbackText = $"Plan Modu: {label} ({_activeStoryIndex + 1}. Kat)";
            }
        }

        public void ExitDrawingMode(ArchitectSiteCameraController? architectCam = null)
        {
            CancelActiveModularDrags();
            IsDrawingModeActive = false;
            _hasAnchor = false;
            _hasFpsPreviewVisual = false;
            _hasOpeningPreviewVisual = false;
            _hoveredWallBayId = -1;
            _selectedWallBayId = -1;
            _selectedWallEdgeIndex = -1;
            if (architectCam != null && architectCam.IsActive)
            {
                architectCam.Exit();
            }
            _hologramDirty = true;
            _uiRectsDirty = true;
        }

        public void ToggleIsometricPlannerMode(
            Transform playerTr,
            UnityEngine.Camera? cam,
            Stage1MatterCrystalAndMiningController miningCtrl,
            ArchitectSiteCameraController architectCam)
        {
            _cachedArchitectCam = architectCam;
            bool entering = !IsDrawingModeActive;
            _hasAnchor = false;
            _hasFpsPreviewVisual = false;
            _hasOpeningPreviewVisual = false;

            if (entering)
            {
                IsDrawingModeActive = true;
                float startYaw = cam != null ? cam.transform.eulerAngles.y : playerTr.eulerAngles.y;
                architectCam.Enter(playerTr.position, startYaw);
                OnEnterIsometricArchitectMode(architectCam.FocusWorldPos, startYaw);
                miningCtrl.LastFeedbackText = "[1] Oda Sürükle: 1.60m ızgara üzerinde oda sürükle | [2] Duvar | [3] Açıklık | [4] Hazır Başlangıç";
                Debug.Log($"[PLANNER-CONTRACT][TOGGLE] Enter expected=(Drawing=True,Overhead=True,Cursor=None) actual=(Drawing={IsDrawingModeActive},Overhead={architectCam.IsOverheadActive},Cutaway={IsUpperStoryCutawayActive},Cursor={Cursor.lockState},Tool={_activeModularTool})");
                if (!IsDrawingModeActive || !architectCam.IsOverheadActive || Cursor.lockState != CursorLockMode.None)
                {
                    Debug.LogWarning("[PLANNER-CONTRACT][WARN] EnterIsometric state mismatch detected.");
                }
            }
            else
            {
                bool hasPlan = ModularPlanGraph.OccupiedCells.Count > 0 || ModularPlanGraph.WallBays.Count > 0;
                if (hasPlan && !ModularPlanGraph.Validation.IsValidForConfirm)
                {
                    IsDrawingModeActive = true;
                    if (!architectCam.IsActive)
                    {
                        float startYaw = cam != null ? cam.transform.eulerAngles.y : playerTr.eulerAngles.y;
                        architectCam.Enter(playerTr.position, startYaw);
                    }
                    else if (!architectCam.IsOverheadActive)
                    {
                        architectCam.ToggleFpsPreview();
                    }
                    PlanValidationReport val = ModularPlanGraph.Validation;
                    miningCtrl.LastFeedbackText = val.InvalidTerrainCellCount > 0
                        ? $"İnşa Engeli: {GetValidationIssueTurkish(val.PrimaryIssueCode)} ({val.InvalidTerrainCellCount} hücre) — planı düz zemine taşı veya [ESC] ile çık."
                        : $"İnşa Engeli: {GetValidationIssueTurkish(val.PrimaryIssueCode)} — planı düz zemine taşı veya [ESC] ile çık.";
                    _uiRectsDirty = true;
                    _lastValidationBannerHash = int.MinValue;
                    Debug.Log($"[PLANNER-CONTRACT][TOGGLE] ConfirmBlocked issue={val.PrimaryIssueCode} invalidCells={val.InvalidTerrainCellCount}");
                    return;
                }

                if (hasPlan && _nodes.Count == 0 && _cachedBridgeForUi != null)
                {
                    ApplyModularPlanToWorldNodes(_cachedBridgeForUi, _cachedChunksForUi);
                }
                ExitDrawingMode(architectCam);
                ApplyLayeredNodeVisibility();
                miningCtrl.LastFeedbackText = _nodes.Count > 0
                    ? $"Ev planı hazır ({_nodes.Count} parça, {DependencyDag.ReadyDigCount} temel çukuru — {(LastSummary.WillStand ? $"SAĞLAM %{LastSummary.OverallStabilityPct}" : "RİSK")})!"
                    : "Mimar planlayıcı kapatıldı.";
                Debug.Log($"[PLANNER-CONTRACT][TOGGLE] Exit expected=(Drawing=False,Overhead=False,Cursor=Locked) actual=(Drawing={IsDrawingModeActive},Overhead={architectCam.IsOverheadActive},Cursor={Cursor.lockState},Nodes={_nodes.Count},ReadyDig={DependencyDag.ReadyDigCount})");
            }
        }

        public void SetStoryIndex(int storyIdx, Stage1MatterCrystalAndMiningController? miningCtrl = null)
        {
            _activeStoryIndex = Math.Clamp(storyIdx, 0, ModularBuildingPlanGraph.MaxStories - 1);
            _hasAnchor = false;
            if (miningCtrl != null)
            {
                miningCtrl.LastFeedbackText = $"🏗️ ÇİZİM KATI SEÇİLDİ: {_activeStoryIndex + 1}. KAT (+{_activeStoryIndex * StoryHeightM:F1}m yükseklik)";
            }
        }

        public void CycleActiveTool(bool reverse, Stage1MatterCrystalAndMiningController? miningCtrl = null)
        {
            const int count = 8;
            int next = reverse ? (((int)_tool + count - 1) % count) : (((int)_tool + 1) % count);
            _tool = (BlueprintDrawTool)next;
            _hasAnchor = false;
            if (miningCtrl != null)
            {
                miningCtrl.LastFeedbackText = $"📐 Plan Aracı: {GetToolLabel(_tool)} (Aktif Kat: {_activeStoryIndex + 1}. Kat)";
            }
        }

        public void SetActiveToolDirect(BlueprintDrawTool tool, Stage1MatterCrystalAndMiningController? miningCtrl = null)
        {
            _tool = tool;
            _hasAnchor = false;
            if (miningCtrl != null)
            {
                miningCtrl.LastFeedbackText = $"📐 Plan Aracı: {GetToolLabel(_tool)} (Aktif Kat: {_activeStoryIndex + 1}. Kat)";
            }
        }

        public void ToggleAutoIntermediatePosts(Stage1MatterCrystalAndMiningController? miningCtrl = null)
        {
            _autoIntermediatePosts = !_autoIntermediatePosts;
            if (miningCtrl != null)
            {
                miningCtrl.LastFeedbackText = _autoIntermediatePosts
                    ? "🪵 Otomatik Ara Destek Direği: AÇIK"
                    : "⚠️ Otomatik Ara Destek Direği: KAPALI";
            }
        }

        public void UndoLastBatch(Stage1MatterCrystalAndMiningController? miningCtrl = null)
        {
            _hasAnchor = false;
            if (TryUndoLastAction(out string undoMsg))
            {
                if (miningCtrl != null) miningCtrl.LastFeedbackText = undoMsg;
            }
            else if (miningCtrl != null)
            {
                miningCtrl.LastFeedbackText = "ℹ️ Geri alınacak bir plan adımı yok.";
            }
        }
        public bool HasActiveAnchor => _hasAnchor;
        public BlueprintPlanSummary LastSummary { get; private set; }
        public string LastHudHint { get; private set; } = string.Empty;

        public void Dispose()
        {
            UnsubscribeFromBridge();
            ClearAllNodes();
            DisposeHologramResources();
            _cachedMiningCtrlForUi = null;
            IsDrawingModeActive = false;
            _hasAnchor = false;
            _hasFpsPreviewVisual = false;
            _hasOpeningPreviewVisual = false;
        }

        public void ClearAllNodes(bool keepUndoHistory = false)
        {
            ReleaseAllPlacedNodesToPool();
            ReleaseAllOpeningMarkersToPool();
            LastSummary = default;
            _hasAnchor = false;
            _hasRefAxis = false;
            _hasAutoHouseFireplaceCorner = false;
            _hasPendingAutoDoor = false;
            _hasFpsPreviewVisual = false;
            _hasOpeningPreviewVisual = false;
            _pendingAutoWindows.Clear();
            _activeStoryIndex = 0;
            _lastSyncedRealPieceCount = -1;
            _fpsHudCachedNodeCount = -1;
            SiteBomTracker.Clear();
            _fpsHudHasBomLine = false;
            _fpsHudBomLowStock = false;
            _fpsHudBomContent.text = string.Empty;
            ClearRegisteredPlannerArchLadders();
            ResetParametricArchitectState();
            _hologramDirty = true;
            _uiRectsDirty = true;
            _handleRectsDirty = true;
            if (!keepUndoHistory) _undoStack.Clear();
        }

        private void PushUndoSnapshot()
        {
            var snap = new BlueprintUndoSnapshot
            {
                HasRefAxis = _hasRefAxis,
                RefAxisYawDeg = _refAxisYawDeg
            };
            for (int i = 0; i < _nodes.Count; i++)
            {
                snap.Nodes.Add((_nodes[i].Spec, _nodes[i].WallBayId));
            }
            for (int i = 0; i < _openingMarkers.Count; i++)
            {
                var om = _openingMarkers[i];
                snap.Openings.Add((om.WallBayId, om.IsWindow, om.BayBase, om.BayRot, om.BaySpan));
            }
            _undoStack.Add(snap);
            if (_undoStack.Count > 24) _undoStack.RemoveAt(0);
        }

        public bool TryUndoLastAction(out string feedback)
        {
            feedback = string.Empty;
            if (ModularPlanGraph.OccupiedCells.Count > 0 || DependencyDag.NodeCount > 0)
            {
                if (ModularPlanGraph.TryUndo())
                {
                    _activeStoryIndex = Math.Clamp(_activeStoryIndex, 0, Math.Max(0, ModularPlanGraph.StoryCount - 1));
                    ApplyModularPlanToWorldNodes(_cachedBridgeForUi, _cachedChunksForUi);
                    feedback = $"Son plan adımı GERİ ALINDI! ({_nodes.Count} parça — {(LastSummary.WillStand ? $"AYAKTA KALIR %{LastSummary.OverallStabilityPct}" : "RİSKLİ")})";
                    return true;
                }
            }
            if (_undoStack.Count == 0) return false;

            BlueprintUndoSnapshot snap = _undoStack[_undoStack.Count - 1];
            _undoStack.RemoveAt(_undoStack.Count - 1);

            int keepStory = _activeStoryIndex;
            ClearAllNodes(keepUndoHistory: true);
            _activeStoryIndex = keepStory;
            _hasRefAxis = snap.HasRefAxis;
            _refAxisYawDeg = snap.RefAxisYawDeg;

            for (int i = 0; i < snap.Nodes.Count; i++)
            {
                var item = snap.Nodes[i];
                var node = new PlacedBlueprintNode { Spec = item.Spec, WallBayId = item.WallBayId };
                _nodes.Add(node);
            }
            for (int i = 0; i < snap.Openings.Count; i++)
            {
                var o = snap.Openings[i];
                SpawnPermanentOpeningMarker(o.WallBayId, o.BayBase, o.BayRot, o.BaySpan, o.IsWindow);
            }
            ReanalyzeAllPlacedNodes();
            _hologramDirty = true;
            feedback = $"↩️ Son plan adımı GERİ ALINDI! ({_nodes.Count} parça — {(LastSummary.WillStand ? $"✅ AYAKTA KALIR %{LastSummary.OverallStabilityPct}" : "🔴 ÇÖKME RİSKLİ")})";
            return true;
        }

        public void Step(
            bool menuOpen,
            UnityEngine.Camera? cam,
            Transform playerTr,
            Stage1MatterCrystalAndMiningController miningCtrl,
            Stage1RigidTimberBridge rigidTimberBridge,
            Stage1HolsterAndBackpackController holsterCtrl,
            Dictionary<(int cx, int cz), uint[]>? worldChunks,
            Stage1TimberInteriorController? interiorCtrl = null,
            ArchitectSiteCameraController? architectCam = null,
            bool toggleHandledExternally = false)
        {
            ConsumedClickThisFrame = false;
            ConsumedKeyQThisFrame = false;
            ConsumedKeyKThisFrame = false;
            LastHudHint = string.Empty;

            _cachedBridgeForUi = rigidTimberBridge;
            _cachedChunksForUi = worldChunks;
            _cachedMiningCtrlForUi = miningCtrl;
            if (architectCam != null) _cachedArchitectCam = architectCam;
            EnsureSubscribedToBridge(rigidTimberBridge);

            // Eldeki aleti 0-GC takip et (FPS 3-agirlikli hologram + ToolMatch nabzi + DAG hedef secimi)
            DagRequiredTool observedTool = ResolveHeldDagTool(holsterCtrl, out bool hasTool);
            if (hasTool != _hasObservedHeldTool || (hasTool && observedTool != _lastObservedHeldTool))
            {
                _hasObservedHeldTool = hasTool;
                _lastObservedHeldTool = observedTool;
                _hologramDirty = true;
                _lastCrosshairLabelHash = int.MinValue;
            }

            // 1) [N]: 3B Ev Plani Cizim Modunu Ac / Kapat (PlayController tarafindan Step oncesinde islenmediyse)
            if (!toggleHandledExternally && !menuOpen && !miningCtrl.IsCrystalActive && Input.ConsumeKeyDown(KeyCode.N))
            {
                if (architectCam != null)
                {
                    ToggleIsometricPlannerMode(playerTr, cam, miningCtrl, architectCam);
                }
                else
                {
                    bool hasPlan = ModularPlanGraph.OccupiedCells.Count > 0 || ModularPlanGraph.WallBays.Count > 0;
                    if (IsDrawingModeActive && hasPlan && !ModularPlanGraph.Validation.IsValidForConfirm)
                    {
                        PlanValidationReport val = ModularPlanGraph.Validation;
                        miningCtrl.LastFeedbackText = val.InvalidTerrainCellCount > 0
                            ? $"İnşa Engeli: {GetValidationIssueTurkish(val.PrimaryIssueCode)} ({val.InvalidTerrainCellCount} hücre) — planı düz zemine taşı veya [ESC] ile çık."
                            : $"İnşa Engeli: {GetValidationIssueTurkish(val.PrimaryIssueCode)} — planı düz zemine taşı veya [ESC] ile çık.";
                        Debug.Log($"[PLANNER-CONTRACT][TOGGLE] ConfirmBlocked issue={val.PrimaryIssueCode} invalidCells={val.InvalidTerrainCellCount}");
                    }
                    else
                    {
                        IsDrawingModeActive = !IsDrawingModeActive;
                        _hasAnchor = false;
                        _hasFpsPreviewVisual = false;
                        _hasOpeningPreviewVisual = false;
                        _hologramDirty = true;
                    }
                }
            }

            // 2) Gercek insaat parcalari + temel cukurlariyla 0.35s uzlastirma (O(deg), IsDrawingModeActive iken ATLA!)
            if (!IsDrawingModeActive && (_nodes.Count > 0 || DependencyDag.NodeCount > 0) &&
                (rigidTimberBridge.ActivePieceCount != _lastSyncedRealPieceCount || Time.unscaledTime >= _nextSyncTime))
            {
                _nextSyncTime = Time.unscaledTime + 0.35f;
                _lastSyncedRealPieceCount = rigidTimberBridge.ActivePieceCount;
                SyncBuiltNodesFromWorld(rigidTimberBridge, interiorCtrl, miningCtrl);
            }

            // R5.3: Aktif plan icin 12m yaricapli Santiye BOM taramasi (0.5s aralikli, degisiklik yoksa 0 B GC)
            if (_nodes.Count > 0 && Time.unscaledTime >= _nextBomScanTime)
            {
                _nextBomScanTime = Time.unscaledTime + 0.50f;
                RefreshSiteBomNow(playerTr.position);
            }

            if (menuOpen || miningCtrl.IsCrystalActive)
            {
                _hasFpsPreviewVisual = false;
                _hasOpeningPreviewVisual = false;
                return;
            }

            if (IsDrawingModeActive && StepParametricArchitectInput(cam, playerTr, miningCtrl, rigidTimberBridge, architectCam, worldChunks))
            {
                _hasFpsPreviewVisual = false;
                _hasOpeningPreviewVisual = false;
                return;
            }

            if (!IsDrawingModeActive)
            {
                if (_awaitingAutoRoofConfirm && _pendingAutoRoofItems.Count > 0)
                {
                    BlueprintStabilityTier roofTier = EvaluatePreviewBatch(_pendingAutoRoofItems, out BlueprintFailureReason roofFail, out int roofPct);
                    RenderPreviewBatch(_pendingAutoRoofItems, roofTier);
                    string roofKindTxt = _pendingAutoRoofIsHip ? "KIRMA ÇATI" : "BEŞİK ÇATI";
                    LastHudHint = $"⛺ [OTO {roofKindTxt} ÖNİZLEME: {_pendingAutoRoofItems.Count} parça] {FormatTierShort(roofTier, roofPct, roofFail)} | [Enter / Sol Tık] Onayla | [ESC / Sağ Tık] İptal";

                    if (Input.ConsumeKeyDown(KeyCode.Escape) || Input.GetMouseButtonDown(1))
                    {
                        ConsumedClickThisFrame = Input.GetMouseButtonDown(1);
                        _awaitingAutoRoofConfirm = false;
                        _pendingAutoRoofItems.Clear();
                        _hasFpsPreviewVisual = false;
                        _hologramDirty = true;
                        miningCtrl.LastFeedbackText = "⛺ Oto Çatı önizlemesi iptal edildi — mevcut plan düğümlerine dokunulmadı.";
                        return;
                    }
                    if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter) || Input.GetMouseButtonDown(0))
                    {
                        ConsumedClickThisFrame = Input.GetMouseButtonDown(0);
                        ConfirmPendingAutoRoof(rigidTimberBridge, out string roofFeedback);
                        miningCtrl.LastFeedbackText = roofFeedback;
                        return;
                    }
                    return;
                }

                _hasFpsPreviewVisual = false;
                _hasOpeningPreviewVisual = false;

                // FPS nisangah hedefini DAG ReadyList (veya balta oluk diregi) uzerinden 0-GC guncelle
                UpdateFpsCrosshairDagTarget(cam, miningCtrl);

                if (DependencyDag.NodeCount > 0)
                {
                    if (_hasObservedHeldTool && _lastObservedHeldTool == DagRequiredTool.Shovel &&
                        TryFindBestReadyDigPit(playerTr.position, cam != null ? cam.transform.forward : playerTr.forward, 4.5f, out _, out Vector3 pitPos, out _))
                    {
                        float pitDistM = Vector2.Distance(new Vector2(playerTr.position.x, playerTr.position.z), new Vector2(pitPos.x, pitPos.z));
                        LastHudHint = GetCachedShovelPitHint(0, pitDistM);
                    }
                }
                else if (_nodes.Count > 0)
                {
                    VisualInventorySlot active = holsterCtrl.InventoryUi.GetActiveHotbarSlot();
                    if (!active.IsEmpty && active.Kind == InventoryItemKind.ToolShovel &&
                        TryFindNearestUnbuiltPost(playerTr.position, 4.5f, out _, out float distM))
                    {
                        LastHudHint = GetCachedShovelPitHint(1, distM);
                    }
                }
                return;
            }

            // 3) [Q] veya [ESC]: Onay bekleyen hayalet onizleme varsa once onu iptal et, yoksa cizim modundan cik
            if (Input.GetKeyDown(KeyCode.Q) || Input.GetKeyDown(KeyCode.Escape))
            {
                if (_awaitingAutoShellConfirm || _awaitingAutoRoofConfirm)
                {
                    _awaitingAutoShellConfirm = false;
                    _awaitingAutoRoofConfirm = false;
                    _pendingAutoRoofItems.Clear();
                    _hasAnchor = false;
                    _hasFpsPreviewVisual = false;
                    _hologramDirty = true;
                    miningCtrl.LastFeedbackText = "📐 Hayalet plan önizlemesi iptal edildi — mevcut plan korunuyor.";
                    return;
                }
                if (Input.GetKeyDown(KeyCode.Q)) ConsumedKeyQThisFrame = true;
                ExitDrawingMode(architectCam);
                miningCtrl.LastFeedbackText = "📐 Plan çiziminden çıkıldı — çizili ev planı dünyada rehber olarak kalır.";
                return;
            }

            bool shiftHeld = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            bool ctrlHeld = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);

            // [Sag Tik]: Onay bekleyen hayaleti veya aktif surukleme zincirini iptal et
            if ((_hasAnchor || _awaitingAutoShellConfirm || _awaitingAutoRoofConfirm) && Input.GetMouseButtonDown(1))
            {
                ConsumedClickThisFrame = true;
                bool wasPending = _awaitingAutoShellConfirm || _awaitingAutoRoofConfirm;
                _awaitingAutoShellConfirm = false;
                _awaitingAutoRoofConfirm = false;
                _pendingAutoRoofItems.Clear();
                _hasAnchor = false;
                miningCtrl.LastFeedbackText = wasPending
                    ? "📐 Hayalet önizleme iptal edildi — mevcut plan düğümlerine dokunulmadı."
                    : "✏️ Çizim zinciri tamamlandı — [H] ile 2. kata çıkabilir veya [V] ile araç değiştirebilirsin.";
                return;
            }

            // [H] veya [PageUp]/[PageDown]: 1. Kat / 2. Kat / 3. Kat secimi (TUM ARACLARDA CALISIR!)
            if (Input.GetKeyDown(KeyCode.H) || Input.GetKeyDown(KeyCode.PageUp) || Input.GetKeyDown(KeyCode.PageDown))
            {
                if (Input.GetKeyDown(KeyCode.PageDown) || (Input.GetKeyDown(KeyCode.H) && shiftHeld))
                    _activeStoryIndex = (_activeStoryIndex + 2) % 3;
                else
                    _activeStoryIndex = (_activeStoryIndex + 1) % 3;
                if (!_awaitingAutoShellConfirm) _hasAnchor = false;
                miningCtrl.LastFeedbackText = $"🏗️ ÇİZİM KATI DEĞİŞTİ [H]: {_activeStoryIndex + 1}. KAT (+{_activeStoryIndex * StoryHeightM:F1}m yükseklik)";
            }

            // [V]: Cizim Araci Degistir (Basili tutma radyal carki yonetiyorsa dogrudan tik atlanir)
            if (!SuppressDirectKeyVTap && Input.GetKeyDown(KeyCode.V))
            {
                CycleActiveTool(shiftHeld, miningCtrl);
            }

            // [R]: Ana ekseni 15° (Shift+R: 5°) dondur
            if (Input.GetKeyDown(KeyCode.R))
            {
                float step = shiftHeld ? 5f : 15f;
                _manualYawDeg = (_manualYawDeg + step) % 360f;
                if (!_hasRefAxis) _refAxisYawDeg = _manualYawDeg;
            }

            // [J]: Araca ozel secenek
            if (Input.GetKeyDown(KeyCode.J))
            {
                if (_tool is BlueprintDrawTool.WallLine or BlueprintDrawTool.RectangleRoom)
                {
                    _autoIntermediatePosts = !_autoIntermediatePosts;
                    miningCtrl.LastFeedbackText = _autoIntermediatePosts
                        ? "🪵 Otomatik Ara Destek Direği [J]: AÇIK (3.2m üstü duvarlara otomatik destek direği koyar)"
                        : "⚠️ Otomatik Ara Destek Direği [J]: KAPALI (Uzun desteksiz açıklıklarda kırmızı çökme testi!)";
                }
                else if (_tool == BlueprintDrawTool.DoorOrWindowCut)
                {
                    _cutoutIsWindow = !_cutoutIsWindow;
                    miningCtrl.LastFeedbackText = _cutoutIsWindow
                        ? "🪟 Açıklık Türü [J]: PENCERE BOŞLUĞU (1.0m)"
                        : "🚪 Açıklık Türü [J]: KAPI BOŞLUĞU (2.0m)";
                }
                else if (_tool == BlueprintDrawTool.AutoHouseShell)
                {
                    _autoHouseIncludeFireplace = !_autoHouseIncludeFireplace;
                    miningCtrl.LastFeedbackText = _autoHouseIncludeFireplace
                        ? "🔥 Oto Ev Şömine & Baca Köşesi [J]: AÇIK (Ev kabuğunda yanmaz şömine köşesi işaretlenir)"
                        : "⬜ Oto Ev Şömine & Baca Köşesi [J]: KAPALI (Sadece boş duvar + döşeme + çatı kabuğu)";
                }
            }

            // [Backspace] veya [Ctrl+Z]: Son plan islemini (ekleme / silme / kapi-pencere) aninda GERI AL!
            if (Input.GetKeyDown(KeyCode.Backspace) || (ctrlHeld && Input.GetKeyDown(KeyCode.Z)))
            {
                _hasAnchor = false;
                if (TryUndoLastAction(out string undoMsg))
                {
                    miningCtrl.LastFeedbackText = undoMsg;
                }
                else
                {
                    miningCtrl.LastFeedbackText = "ℹ️ Geri alınacak bir plan adımı yok.";
                }
                return;
            }

            // [K]: Baktigin plan bolumunu sil ([Shift+K]: Tum plani temizle)
            if (Input.GetKeyDown(KeyCode.K))
            {
                ConsumedKeyKThisFrame = true;
                if (shiftHeld)
                {
                    if (_nodes.Count > 0) PushUndoSnapshot();
                    ClearAllNodes(keepUndoHistory: true);
                    miningCtrl.LastFeedbackText = "🗑️ Tüm ev planı temizlendi ([Backspace] ile geri alabilirsin).";
                    return;
                }
                if (cam != null && TryRemoveAimedBlueprintNode(cam.transform.position, cam.transform.forward, 14.0f, out string delMsg))
                {
                    miningCtrl.LastFeedbackText = delMsg;
                    return;
                }
            }

            if (cam == null) return;

            // 4) KAPI / PENCERE ACIKLIGI ARACI (Canli 3B Altin/Camgobegi Cerceve Onizlemeli!)
            if (_tool == BlueprintDrawTool.DoorOrWindowCut)
            {
                int aimedBay = FindAimedWallBayId(cam.transform.position, cam.transform.forward, 12.0f, out Vector3 bayCenter, out Quaternion bayRot, out float baySpan);
                string cutLbl = _cutoutIsWindow ? "🪟 PENCERE BOŞLUĞU" : "🚪 KAPI BOŞLUĞU";

                if (aimedBay > 0)
                {
                    RenderOpeningHighlightPreview(bayCenter, bayRot, baySpan, _cutoutIsWindow);
                    LastHudHint = $"📐 [{cutLbl}] Duvar Bölümü #{aimedBay} Seçildi — [Sol Tık] Boşluk Aç | [J] Kapı/Pencere Değiştir | [V] Araç";
                    if (Input.GetMouseButtonDown(0))
                    {
                        ConsumedClickThisFrame = true;
                        if (TryCarveOpeningInWallBay(aimedBay, _cutoutIsWindow, out string cutMsg))
                        {
                            miningCtrl.LastFeedbackText = cutMsg;
                        }
                    }
                }
                else
                {
                    _hasOpeningPreviewVisual = false;
                    LastHudHint = $"📐 [{cutLbl}] Çizili bir duvar bölümüne bak (3B çerçeve belirir) ve [Sol Tık] yap | [J] Kapı/Pencere | [V] Araç";
                }
                return;
            }

            // 5) Zemin hedef noktasini bul (14m menzil)
            Vector3 rawAimPt = ResolveAimGroundPoint(cam, playerTr, miningCtrl, worldChunks);
            float storyOffsetY = _activeStoryIndex * StoryHeightM;

            // 6) Tekli Destek Diregi Araci (Duvar ucuna, kiris ortasina veya alt kat diregine MIKNATISLI KENETLENIR!)
            if (_tool == BlueprintDrawTool.SingleSupportPost)
            {
                _previewItems.Clear();
                bool snappedPost = TrySnapToAnyBlueprintAnchor(rawAimPt, 1.25f, out Vector3 postPt, out string postSnapTag, out _);
                Vector3 finalPostPt = snappedPost ? postPt : rawAimPt;
                finalPostPt.y = SampleGroundY(finalPostPt.x, finalPostPt.z, finalPostPt.y, worldChunks);

                _previewItems.Add(new PreviewNodeItem
                {
                    Spec = MakePostSpec(finalPostPt, _activeStoryIndex),
                    WallBayId = 0
                });
                BlueprintStabilityTier pTier = EvaluatePreviewBatch(_previewItems, out BlueprintFailureReason pReason, out int pPct);
                RenderPreviewBatch(_previewItems, pTier);
                string pSnapBadge = snappedPost ? $" [{postSnapTag}]" : "";
                LastHudHint = $"📐 [TEKLİ DİREK — {_activeStoryIndex + 1}. KAT]{pSnapBadge} {FormatTierShort(pTier, pPct, pReason)} | [Sol Tık] Koy | [Backspace] Geri Al";

                if (Input.GetMouseButtonDown(0))
                {
                    ConsumedClickThisFrame = true;
                    PushUndoSnapshot();
                    CommitPreviewBatch(_previewItems);
                    miningCtrl.LastFeedbackText = FormatCommitFeedback($"{_activeStoryIndex + 1}. Kat Destek Direği");
                }
                return;
            }

            // 7) Tıkla-Uzat (Point-to-Point) Araclari: Duvar Hatti, Dikdortgen Oda, Kat Dosemesi, Besik Cati
            _previewItems.Clear();

            if (!_hasAnchor)
            {
                bool snappedCorner = TrySnapToAnyBlueprintAnchor(rawAimPt, 1.25f, out Vector3 snappedA, out string snapTag, out float snappedAxisYaw);
                Vector3 startPt = snappedCorner ? snappedA : rawAimPt;
                startPt.y = SampleGroundY(startPt.x, startPt.z, startPt.y, worldChunks);

                _previewItems.Add(new PreviewNodeItem
                {
                    Spec = MakePostSpec(startPt, _activeStoryIndex),
                    WallBayId = 0
                });
                RenderPreviewBatch(_previewItems, _activeStoryIndex == 0 ? BlueprintStabilityTier.GroundedBlue : BlueprintStabilityTier.SafeGreen);

                string snapTxt = snappedCorner ? $" [{snapTag}]" : "";
                LastHudHint = $"📐 [{GetToolLabel(_tool)} — {_activeStoryIndex + 1}. KAT (+{storyOffsetY:F1}m)]{snapTxt} [Sol Tık] Başlat | [H] Kat | [Ctrl] 90° Dik | [Backspace] Geri Al";

                if (Input.GetMouseButtonDown(0))
                {
                    ConsumedClickThisFrame = true;
                    _anchorGroundPos = startPt;
                    _hasAnchor = true;
                    if (snappedCorner && !float.IsNaN(snappedAxisYaw) && !_hasRefAxis)
                    {
                        _refAxisYawDeg = snappedAxisYaw;
                        _hasRefAxis = true;
                    }
                    miningCtrl.LastFeedbackText = $"📍 {_activeStoryIndex + 1}. Kat başlangıç köşesi konuldu! Sürükleyip 2. köşeye [Sol Tık] yap ([Ctrl] = 90° Tam Düz | [Sağ Tık] = Bitir).";
                }
                return;
            }

            Vector3 endPt = _awaitingAutoShellConfirm
                ? _pendingAutoShellEndPt
                : ComputeSnappedEndPoint(_anchorGroundPos, rawAimPt, ctrlHeld, out _, out _);
            bool closedLoopCorner = false;
            bool alignedWithOtherCorner = false;
            if (!_awaitingAutoShellConfirm)
            {
                endPt = ComputeSnappedEndPoint(_anchorGroundPos, rawAimPt, ctrlHeld, out closedLoopCorner, out alignedWithOtherCorner);
            }
            endPt.y = SampleGroundY(endPt.x, endPt.z, _anchorGroundPos.y, worldChunks);

            BuildDragPreviewItems(_tool, _anchorGroundPos, endPt, _activeStoryIndex, worldChunks, _previewItems);
            BlueprintStabilityTier worstTier = EvaluatePreviewBatch(_previewItems, out BlueprintFailureReason failReason, out int estPct);
            RenderPreviewBatch(_previewItems, worstTier);

            string orthoBadge = ctrlHeld
                ? (alignedWithOtherCorner ? " [📐 90° DİK + KÖŞE HİZALI!]" : " [📐 90° TAM DÜZ]")
                : " [Serbest — Düz için Ctrl]";
            string sizeBadge = _tool == BlueprintDrawTool.WallLine
                ? $"{_lastDragLengthM:F2}m"
                : $"{_lastDragLengthM:F2}m × {_lastDragWidthM:F2}m";
            string loopBadge = closedLoopCorner ? " [🔗 MEVCUT KÖŞE/DUVARA KİLİTLİ]" : "";

            if (_tool == BlueprintDrawTool.AutoHouseShell && _awaitingAutoShellConfirm)
            {
                LastHudHint = $"🏡 [OTO EV ÖNİZLEME — {_activeStoryIndex + 1} KAT: {sizeBadge} | {_previewItems.Count} parça] {FormatTierShort(worstTier, estPct, failReason)} | [Enter / Sol Tık] ONAYLA | [R] Döndür | [H] Kat | [ESC/Sağ Tık] İptal";
            }
            else
            {
                LastHudHint = $"📐 [{_activeStoryIndex + 1}. KAT {GetToolLabel(_tool)}: {sizeBadge}]{orthoBadge}{loopBadge} {FormatTierShort(worstTier, estPct, failReason)} | [Sol Tık] {(_tool == BlueprintDrawTool.AutoHouseShell ? "Önizlemeyi Kilitle" : "Onayla")} | [Sağ Tık] Bitir";
            }

            bool explicitConfirm = (_tool == BlueprintDrawTool.AutoHouseShell && _awaitingAutoShellConfirm &&
                                    (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))) ||
                                   Input.GetMouseButtonDown(0);

            if (explicitConfirm)
            {
                ConsumedClickThisFrame = Input.GetMouseButtonDown(0);
                if (_tool == BlueprintDrawTool.AutoHouseShell && !_awaitingAutoShellConfirm)
                {
                    if (_previewItems.Count > 0 && Vector2.Distance(new Vector2(_anchorGroundPos.x, _anchorGroundPos.z), new Vector2(endPt.x, endPt.z)) >= 0.85f)
                    {
                        _pendingAutoShellEndPt = endPt;
                        _awaitingAutoShellConfirm = true;
                        miningCtrl.LastFeedbackText =
                            $"🏡 Oto Ev Önizlemesi hazır ({_activeStoryIndex + 1} Kat, {_previewItems.Count} parça) — [Enter / Sol Tık] Onayla | [R] Döndür | [H] Kat | [ESC / Sağ Tık] İptal";
                    }
                    return;
                }

                if (_previewItems.Count > 0 && Vector2.Distance(new Vector2(_anchorGroundPos.x, _anchorGroundPos.z), new Vector2(endPt.x, endPt.z)) >= 0.85f)
                {
                    if (!_hasRefAxis)
                    {
                        if (_tool == BlueprintDrawTool.WallLine)
                        {
                            Vector2 d = new Vector2(endPt.x - _anchorGroundPos.x, endPt.z - _anchorGroundPos.z);
                            if (d.sqrMagnitude > 0.25f)
                            {
                                _refAxisYawDeg = Mathf.Atan2(d.x, d.y) * Mathf.Rad2Deg;
                                _hasRefAxis = true;
                            }
                        }
                        else if (_tool == BlueprintDrawTool.RectangleRoom)
                        {
                            _refAxisYawDeg = _manualYawDeg;
                            _hasRefAxis = true;
                        }
                    }

                    PushUndoSnapshot();
                    CommitPreviewBatch(_previewItems);

                    if (_tool == BlueprintDrawTool.AutoHouseShell)
                    {
                        _awaitingAutoShellConfirm = false;
                        if (_hasPendingAutoDoor)
                        {
                            SpawnPermanentOpeningMarker(_pendingAutoDoorBayId, _pendingAutoDoorBase, _pendingAutoDoorRot, _pendingAutoDoorSpanM, isWindow: false);
                        }
                        for (int wi = 0; wi < _pendingAutoWindows.Count; wi++)
                        {
                            var win = _pendingAutoWindows[wi];
                            SpawnPermanentOpeningMarker(900 + wi, win.basePos, win.rot, win.span, isWindow: true);
                        }
                        _hasAutoHouseFireplaceCorner = _autoHouseIncludeFireplace;
                        RefreshAutoHouseHearthGuideVisual();
                        _hasAnchor = false;
                        string fpNote = _hasAutoHouseFireplaceCorner ? " | 🔥 Şömine & Baca Köşesi + Sıva Hazır" : "";
                        miningCtrl.LastFeedbackText =
                            FormatCommitFeedback($"{_activeStoryIndex + 1} Katlı Oto Ev Kabuğu ({_lastAutoShellLenF:0.0}m×{_lastAutoShellLenR:0.0}m)") +
                            $"{fpNote} — Parlayan hedefleri [E]/[T] ile inşa et!";
                    }
                    else if (_tool == BlueprintDrawTool.WallLine && !closedLoopCorner)
                    {
                        _anchorGroundPos = endPt;
                        _hasAnchor = true;
                        miningCtrl.LastFeedbackText = FormatCommitFeedback($"{_activeStoryIndex + 1}. Kat Duvarı ({_lastDragLengthM:F1}m)") + " — Devam et veya [Sağ Tık] bitir!";
                    }
                    else
                    {
                        _hasAnchor = false;
                        string doneName = closedLoopCorner ? $"{_activeStoryIndex + 1}. Kat Kapalı Oda" : $"{_activeStoryIndex + 1}. Kat {GetToolLabel(_tool)}";
                        miningCtrl.LastFeedbackText = FormatCommitFeedback(doneName);
                    }
                }
            }
        }

        // --- Test ve dis cagrilar icin temiz yardimcilar ---
        public BlueprintPlanSummary DrawWallSegmentBetween(
            Vector3 pointA, Vector3 pointB, bool ctrlSnap90, bool autoIntermediatePosts,
            Dictionary<(int cx, int cz), uint[]>? worldChunks, int storyIndex = 0)
        {
            _autoIntermediatePosts = autoIntermediatePosts;
            _activeStoryIndex = Mathf.Clamp(storyIndex, 0, ModularBuildingPlanGraph.MaxStories - 1);
            Vector3 a = new Vector3(pointA.x, SampleGroundY(pointA.x, pointA.z, pointA.y, worldChunks), pointA.z);
            Vector3 b = ComputeSnappedEndPoint(a, pointB, ctrlSnap90, out _, out _);
            b.y = SampleGroundY(b.x, b.z, a.y, worldChunks);
            _previewItems.Clear();
            BuildDragPreviewItems(BlueprintDrawTool.WallLine, a, b, _activeStoryIndex, worldChunks, _previewItems);
            CommitPreviewBatch(_previewItems);
            return LastSummary;
        }

        public BlueprintPlanSummary DrawRectangleRoomBetween(
            Vector3 cornerA, Vector3 cornerB, bool ctrlSnap90, bool autoIntermediatePosts,
            Dictionary<(int cx, int cz), uint[]>? worldChunks, int storyIndex = 0)
        {
            _autoIntermediatePosts = autoIntermediatePosts;
            _activeStoryIndex = Mathf.Clamp(storyIndex, 0, ModularBuildingPlanGraph.MaxStories - 1);
            Vector3 a = new Vector3(cornerA.x, SampleGroundY(cornerA.x, cornerA.z, cornerA.y, worldChunks), cornerA.z);
            Vector3 b = new Vector3(cornerB.x, SampleGroundY(cornerB.x, cornerB.z, a.y, worldChunks), cornerB.z);
            _previewItems.Clear();
            BuildDragPreviewItems(BlueprintDrawTool.RectangleRoom, a, b, _activeStoryIndex, worldChunks, _previewItems);
            CommitPreviewBatch(_previewItems);
            return LastSummary;
        }

        private bool TryResolveRoofFootprintFromStandingPosts(
            Vector3 playerPos,
            Stage1RigidTimberBridge bridge,
            Dictionary<(int cx, int cz), uint[]>? worldChunks,
            out Vector3 minC,
            out Vector3 maxC,
            out float groundY,
            out float avgTopY,
            out int postCnt,
            out string failReason)
        {
            failReason = string.Empty;
            bool hasPhysicalPosts = bridge.TryGetStandingPostsFootprintNear(
                playerPos, 14.5f, out minC, out maxC, out groundY, out avgTopY, out postCnt);

            if (!hasPhysicalPosts)
            {
                float minX = float.MaxValue, maxX = float.MinValue;
                float minZ = float.MaxValue, maxZ = float.MinValue;
                float sumFootY = 0f;
                int planPosts = 0;
                for (int i = 0; i < _nodes.Count; i++)
                {
                    if (_nodes[i].Spec.Kind != BlueprintPieceKind.Post) continue;
                    Vector3 c = ToUnity(_nodes[i].Spec.Position);
                    if (new Vector2(c.x - playerPos.x, c.z - playerPos.z).sqrMagnitude > 14.5f * 14.5f) continue;
                    float foot = c.y - _nodes[i].Spec.LengthM * 0.5f;
                    if (c.x < minX) minX = c.x;
                    if (c.x > maxX) maxX = c.x;
                    if (c.z < minZ) minZ = c.z;
                    if (c.z > maxZ) maxZ = c.z;
                    sumFootY += foot;
                    planPosts++;
                }

                if (planPosts < 4 || (maxX - minX) < 1.6f || (maxZ - minZ) < 1.6f)
                {
                    failReason = "🔺 Otomatik çatı planı için önce en az 4 köşe direği dikmeli veya planlamalısın!";
                    return false;
                }

                float meanFoot = sumFootY / planPosts;
                float rimY = SampleGroundY((minX + maxX) * 0.5f, (minZ + maxZ) * 0.5f, meanFoot + DefaultPostEmbedM, worldChunks);
                groundY = Mathf.Max(rimY, meanFoot + 0.5f);
                avgTopY = groundY + (_activeStoryIndex + 1) * StoryHeightM + 0.15f;
                minC = new Vector3(minX, groundY, minZ);
                maxC = new Vector3(maxX, groundY, maxZ);
                postCnt = planPosts;
            }
            return hasPhysicalPosts || postCnt >= 4;
        }

        private bool TryAutoPlanRoofCommon(
            Vector3 playerPos,
            Stage1RigidTimberBridge bridge,
            Dictionary<(int cx, int cz), uint[]>? worldChunks,
            bool isHipRoof,
            out string feedback)
        {
            bool hadPhysicalPosts = bridge.TryGetStandingPostsFootprintNear(
                playerPos, 14.5f, out Vector3 minC, out Vector3 maxC, out float groundY, out float avgTopY, out int postCnt);
            if (!hadPhysicalPosts &&
                !TryResolveRoofFootprintFromStandingPosts(playerPos, bridge, worldChunks, out minC, out maxC, out groundY, out avgTopY, out postCnt, out feedback))
            {
                return false;
            }
            feedback = string.Empty;

            float spanX = maxC.x - minC.x;
            float spanZ = maxC.z - minC.z;
            bool ridgeAlongZ = spanZ >= spanX;
            float yawDeg = ridgeAlongZ ? 0f : 90f;
            float desiredEaveY = groundY + (_activeStoryIndex + 1) * StoryHeightM;
            float eaveY = hadPhysicalPosts
                ? Mathf.Min(desiredEaveY, Mathf.Max(groundY + 2.20f, avgTopY - 0.15f))
                : desiredEaveY;

            Vector2 c00 = ridgeAlongZ ? new Vector2(minC.x, minC.z) : new Vector2(minC.x, maxC.z);
            Vector2 c10 = ridgeAlongZ ? new Vector2(minC.x, maxC.z) : new Vector2(maxC.x, maxC.z);
            Vector2 c11 = ridgeAlongZ ? new Vector2(maxC.x, maxC.z) : new Vector2(maxC.x, minC.z);
            Vector2 c01 = ridgeAlongZ ? new Vector2(maxC.x, minC.z) : new Vector2(minC.x, minC.z);

            // Ilke 6: Mevcut cati dugumlerine dokunmadan once canli hayalet onizleme olustur,
            // kullanici [Enter] / [Sol Tik] ile onaylarsa ConfirmPendingAutoRoof commit eder!
            _pendingAutoRoofItems.Clear();
            if (isHipRoof)
                EmitHipRoofItems(c00, c10, c11, c01, eaveY, groundY, yawDeg, worldChunks, _pendingAutoRoofItems);
            else
                EmitGableRoofItems(c00, c10, c11, c01, eaveY, groundY, yawDeg, worldChunks, _pendingAutoRoofItems);

            _awaitingAutoRoofConfirm = true;
            _pendingAutoRoofIsHip = isHipRoof;
            _pendingAutoRoofPostCount = postCnt;
            _pendingAutoRoofEaveDeltaY = eaveY - groundY;

            BlueprintStabilityTier previewTier = EvaluatePreviewBatch(_pendingAutoRoofItems, out _, out _);
            RenderPreviewBatch(_pendingAutoRoofItems, previewTier);

            feedback = isHipRoof
                ? $"⛺ {_activeStoryIndex + 1}. Kat (+{(eaveY - groundY):0.0}m) KIRMA ÇATI ÖNİZLEMESİ hazır ({_pendingAutoRoofItems.Count} parça, {postCnt} direk) — [Enter / Sol Tık] Onayla | [ESC / Sağ Tık] İptal"
                : $"✨ {_activeStoryIndex + 1}. Kat (+{(eaveY - groundY):0.0}m) BEŞİK ÇATI ÖNİZLEMESİ hazır ({_pendingAutoRoofItems.Count} parça, {postCnt} direk) — [Enter / Sol Tık] Onayla | [ESC / Sağ Tık] İptal";
            return true;
        }

        /// <summary>
        /// Ilke 6 onay gecidi: Bekleyen Oto Cati hayalet onizlemesini acik kullanici onayiyla plana isler.
        /// </summary>
        public bool ConfirmPendingAutoRoof(Stage1RigidTimberBridge bridge, out string feedback)
        {
            if (!_awaitingAutoRoofConfirm || _pendingAutoRoofItems.Count == 0)
            {
                feedback = string.Empty;
                return false;
            }

            PushUndoSnapshot();
            for (int i = _nodes.Count - 1; i >= 0; i--)
            {
                var k = _nodes[i].Spec.Kind;
                if (k != BlueprintPieceKind.RoofSlope && k != BlueprintPieceKind.RidgeOrTieBeam) continue;
                _nodes.RemoveAt(i);
            }

            CommitPreviewBatch(_pendingAutoRoofItems);
            SyncBuiltNodesFromWorld(bridge);
            _lastSyncedRealPieceCount = bridge.ActivePieceCount;

            bool wasHip = _pendingAutoRoofIsHip;
            int postCnt = _pendingAutoRoofPostCount;
            float eaveDelta = _pendingAutoRoofEaveDeltaY;

            _awaitingAutoRoofConfirm = false;
            _pendingAutoRoofItems.Clear();
            _hasFpsPreviewVisual = false;
            _hologramDirty = true;

            feedback = wasHip
                ? $"⛺ {_activeStoryIndex + 1}. Kat (+{eaveDelta:0.0}m) üstüne 4 EĞİMLİ KIRMA ÇATI PLANI onaylandı ({postCnt} direk)!"
                : $"✨ {_activeStoryIndex + 1}. Kat (+{eaveDelta:0.0}m) üstüne BEŞİK ÇATI PLANI onaylandı ({postCnt} direk)! Parlayan hedefleri sırayla tamamla.";
            return true;
        }

        public bool TryAutoPlanGableRoofOverStandingPosts(
            Vector3 playerPos,
            Stage1RigidTimberBridge bridge,
            Dictionary<(int cx, int cz), uint[]>? worldChunks,
            out string feedback)
            => TryAutoPlanRoofCommon(playerPos, bridge, worldChunks, isHipRoof: false, out feedback);

        public bool TryAutoPlanHipRoofOverStandingPosts(
            Vector3 playerPos,
            Stage1RigidTimberBridge bridge,
            Dictionary<(int cx, int cz), uint[]>? worldChunks,
            out string feedback)
            => TryAutoPlanRoofCommon(playerPos, bridge, worldChunks, isHipRoof: true, out feedback);

        /// <summary>
        /// [F2] 8 Aşamalı Ev Test Çarkı (Aşama 2+) için 6.4m x 4.8m, 2 katlı, ön kapı boşluklu,
        /// merdiven boşluklu (sağ-arka döşeme karesi açık) ve beşik çatılı tam planı üretir.
        /// </summary>
        public void BuildStagedTwoStoryBlueprint(Vector3 originPos, float yawDeg, Dictionary<(int cx, int cz), uint[]>? worldChunks)
        {
            ClearAllNodes(keepUndoHistory: false);
            _hasRefAxis = true;
            _refAxisYawDeg = yawDeg;
            _activeStoryIndex = 0;

            Quaternion rotY = Quaternion.Euler(0f, yawDeg, 0f);
            float groundY = Mathf.Max(originPos.y, SampleGroundY(originPos.x, originPos.z, originPos.y, worldChunks));
            {
                Vector3 c00 = originPos + rotY * new Vector3(-3.2f, 0f, -2.4f);
                Vector3 c10 = originPos + rotY * new Vector3( 3.2f, 0f, -2.4f);
                Vector3 c11 = originPos + rotY * new Vector3( 3.2f, 0f,  2.4f);
                Vector3 c01 = originPos + rotY * new Vector3(-3.2f, 0f,  2.4f);
                groundY = Mathf.Max(groundY, SampleGroundY(c00.x, c00.z, originPos.y, worldChunks));
                groundY = Mathf.Max(groundY, SampleGroundY(c10.x, c10.z, originPos.y, worldChunks));
                groundY = Mathf.Max(groundY, SampleGroundY(c11.x, c11.z, originPos.y, worldChunks));
                groundY = Mathf.Max(groundY, SampleGroundY(c01.x, c01.z, originPos.y, worldChunks));
            }
            Vector3 ToWorld(Vector3 local) => new Vector3(originPos.x, groundY, originPos.z) + (rotY * local);
            Vector2 ToXZ(Vector3 w) => new Vector2(w.x, w.z);

            const float halfX = 3.2f; // 6.4m genislik
            const float halfZ = 2.4f; // 4.8m derinlik
            Vector3 w00 = ToWorld(new Vector3(-halfX, 0f, -halfZ)); // On-Sol
            Vector3 w10 = ToWorld(new Vector3( halfX, 0f, -halfZ)); // On-Sag
            Vector3 w11 = ToWorld(new Vector3( halfX, 0f,  halfZ)); // Arka-Sag
            Vector3 w01 = ToWorld(new Vector3(-halfX, 0f,  halfZ)); // Arka-Sol
            Vector3 wDoorL = ToWorld(new Vector3(-1.05f, 0f, -halfZ));
            Vector3 wDoorR = ToWorld(new Vector3( 1.05f, 0f, -halfZ));

            _previewItems.Clear();
            int bayId = _nextWallBayId;

            // 1. Kat duvarlari (On cephede 2.1m kapi bolumu ayri bay olarak!)
            EmitWallRunItems(w00, wDoorL, 0, worldChunks, _previewItems, ref bayId);
            int doorBayId = bayId;
            EmitWallRunItems(wDoorL, wDoorR, 0, worldChunks, _previewItems, ref bayId);
            EmitWallRunItems(wDoorR, w10, 0, worldChunks, _previewItems, ref bayId);
            EmitWallRunItems(w10, w11, 0, worldChunks, _previewItems, ref bayId);
            EmitWallRunItems(w11, w01, 0, worldChunks, _previewItems, ref bayId, forceSingleSpan: true);
            EmitWallRunItems(w01, w00, 0, worldChunks, _previewItems, ref bayId);

            // 2. Kat duvarlari (arka ve on cephe gercek F2 eviyle 1:1 tam aciklik — orta direk yok)
            EmitWallRunItems(w00, w10, 1, worldChunks, _previewItems, ref bayId, forceSingleSpan: true);
            EmitWallRunItems(w10, w11, 1, worldChunks, _previewItems, ref bayId);
            EmitWallRunItems(w11, w01, 1, worldChunks, _previewItems, ref bayId, forceSingleSpan: true);
            EmitWallRunItems(w01, w00, 1, worldChunks, _previewItems, ref bayId);

            // 2. Kat (~2x2m) moduler ahsap doseme kareleri + gercek merdiven boslugu (sag-on & sag-orta acik, sag-arka sahanlik!)
            EmitFloorDeckItem(ToXZ(w00), ToXZ(w10), ToXZ(w11), ToXZ(w01), groundY + StoryHeightM, yawDeg + 90f, _previewItems, isGroundedDeck: false);
            Quaternion invHouseRot = Quaternion.Inverse(rotY);
            for (int i = _previewItems.Count - 1; i >= 0; i--)
            {
                if (_previewItems[i].Spec.Kind != BlueprintPieceKind.FloorDeck) continue;
                Vector3 wp = new Vector3(_previewItems[i].Spec.Position.X, _previewItems[i].Spec.Position.Y, _previewItems[i].Spec.Position.Z);
                Vector3 lp = invHouseRot * (wp - originPos);
                bool isStairVoid = lp.x > 1.05f;
                bool isChimneyVoid = lp.x < -1.05f && lp.z >= 0.96f && lp.z <= 2.00f;
                if (isStairVoid || isChimneyVoid) _previewItems.RemoveAt(i);
            }
            Vector3 landingWorld = ToWorld(new Vector3(2.135f, 0f, 1.85f));
            _previewItems.Add(new PreviewNodeItem
            {
                WallBayId = 0,
                Spec = new BlueprintNodeSpec
                {
                    Id = _nextNodeId,
                    Kind = BlueprintPieceKind.FloorDeck,
                    Position = ToSys(new Vector3(landingWorld.x, groundY + StoryHeightM + 0.10f, landingWorld.z)),
                    Rotation = ToSys(rotY),
                    LengthM = 2.09f,
                    DiameterM = 0.24f,
                    HalfExtents = new SysVec3(1.045f, 0.09f, 0.53f),
                    Species = TimberWoodSpecies.Oak,
                    IsGrounded = false
                }
            });

            // Beşik Cati & Mahya (c00->c10 yönü +X uzun kenar)
            EmitGableRoofItems(ToXZ(w00), ToXZ(w10), ToXZ(w11), ToXZ(w01), groundY + 2f * StoryHeightM, groundY, yawDeg + 90f, worldChunks, _previewItems);

            // On Kapi bayindaki alt 3 duvar sirasini + 1. & 2. kat on-yan pencere acikliklarini +
            // arka/2.kat gereksiz x=0 orta duvar direklerini + yan cati-ustu yatay kalkan kirişlerini kes (ev ile 1:1 birebir!)
            for (int i = _previewItems.Count - 1; i >= 0; i--)
            {
                var spec = _previewItems[i].Spec;
                Vector3 wp = new Vector3(spec.Position.X, spec.Position.Y, spec.Position.Z);
                Vector3 lp = invHouseRot * (wp - originPos);
                float relY = wp.y - groundY;

                if (spec.Kind == BlueprintPieceKind.Post)
                {
                    bool isCornerPost = Mathf.Abs(lp.x) > 2.80f && Mathf.Abs(lp.z) > 2.00f;
                    bool isSideRidgePost = Mathf.Abs(lp.x) > 2.80f && Mathf.Abs(lp.z) < 0.45f;
                    bool isFrontDoorJambPost = lp.z < -2.00f && Mathf.Abs(Mathf.Abs(lp.x) - 1.05f) < 0.25f && relY < StoryHeightM + 0.35f;
                    if (!isCornerPost && !isSideRidgePost && !isFrontDoorJambPost)
                    {
                        _previewItems.RemoveAt(i);
                    }
                    continue;
                }

                if (spec.Kind == BlueprintPieceKind.FloorBeam &&
                    relY > 4.70f && Mathf.Abs(lp.x) > 2.80f)
                {
                    _previewItems.RemoveAt(i);
                    continue;
                }

                if (spec.Kind != BlueprintPieceKind.WallLog) continue;
                if (_previewItems[i].WallBayId == doorBayId && wp.y < groundY + 1.80f)
                {
                    _previewItems.RemoveAt(i);
                    continue;
                }
                bool isSideWindowBay = Mathf.Abs(lp.x) > 2.80f && lp.z < -0.10f && lp.z > -2.30f;
                bool isWindowHeight = (relY >= 0.75f && relY <= 1.85f) || (relY >= 3.35f && relY <= 4.45f);
                if (isSideWindowBay && isWindowHeight)
                {
                    _previewItems.RemoveAt(i);
                }
            }

            CommitPreviewBatch(_previewItems);

            Vector3 doorBase = ToWorld(new Vector3(0f, 0f, -halfZ));
            Quaternion doorRot = Quaternion.FromToRotation(Vector3.up, rotY * Vector3.right);
            SpawnPermanentOpeningMarker(doorBayId, doorBase, doorRot, 2.10f, isWindow: false);
            ReanalyzeAllPlacedNodes();
        }

        // =========================================================================
        // FAZ R4: GERCEK VOKSEL CUKUR DENETIMI & REAKTIF DAG KANCALARI (AK-14..AK-18)
        // =========================================================================

        private static DagRequiredTool ResolveHeldDagTool(Stage1HolsterAndBackpackController holsterCtrl, out bool hasConstructionTool)
        {
            if (holsterCtrl.IsCarryingRoundLog)
            {
                hasConstructionTool = true;
                return DagRequiredTool.TimberLog;
            }
            if (holsterCtrl.IsCarryingLongPlanks)
            {
                hasConstructionTool = true;
                return DagRequiredTool.TimberPlank;
            }

            VisualInventorySlot active = holsterCtrl.InventoryUi.GetActiveHotbarSlot();
            if (!active.IsEmpty)
            {
                switch (active.Kind)
                {
                    case InventoryItemKind.ToolShovel:
                        hasConstructionTool = true;
                        return DagRequiredTool.Shovel;
                    case InventoryItemKind.ToolAxe:
                    case InventoryItemKind.ToolAdze:
                    case InventoryItemKind.ToolHandSaw:
                        hasConstructionTool = true;
                        return DagRequiredTool.AxeCarpentry;
                    case InventoryItemKind.TimberPlank:
                    case InventoryItemKind.WattlePanel:
                    case InventoryItemKind.ThatchBundle:
                    case InventoryItemKind.RoofTile:
                    case InventoryItemKind.WoodShingle:
                        hasConstructionTool = true;
                        return DagRequiredTool.TimberPlank;
                    case InventoryItemKind.LogDebarked:
                    case InventoryItemKind.TimberBeam:
                    case InventoryItemKind.GroovedTimberPost:
                        hasConstructionTool = true;
                        return DagRequiredTool.TimberLog;
                    case InventoryItemKind.AshlarBlock:
                    case InventoryItemKind.FiredBrick:
                    case InventoryItemKind.AdobeBrick:
                    case InventoryItemKind.MortarBucket:
                    case InventoryItemKind.GlassPane:
                        hasConstructionTool = true;
                        return DagRequiredTool.MasonryBlockAndMortar;
                    case InventoryItemKind.WoodenArchCentering:
                        hasConstructionTool = true;
                        return DagRequiredTool.ArchCenteringKit;
                    case InventoryItemKind.TimberFormworkBoard:
                    case InventoryItemKind.SlidingEarthFormwork:
                    case InventoryItemKind.TimberWedgeShoringProp:
                    case InventoryItemKind.IronScrewJackProp:
                    case InventoryItemKind.TemporaryWoodBrace:
                    case InventoryItemKind.ModularScaffoldingKit:
                        hasConstructionTool = true;
                        return DagRequiredTool.FormworkAndProps;
                    case InventoryItemKind.SteelRebarBundle:
                    case InventoryItemKind.WroughtIronBar:
                        hasConstructionTool = true;
                        return DagRequiredTool.RebarBundle;
                    case InventoryItemKind.FreshConcreteBucket:
                    case InventoryItemKind.GrobetonLevelingBucket:
                    case InventoryItemKind.RomanPozzolanaConcreteBucket:
                    case InventoryItemKind.HydraulicResonanceConcreteBucket:
                    case InventoryItemKind.IronTampingRod:
                    case InventoryItemKind.ResonanceCompactionStaff:
                        hasConstructionTool = true;
                        return DagRequiredTool.ConcretePourBucket;
                    case InventoryItemKind.SteelHBeamColumn:
                    case InventoryItemKind.SteelXBraceAndDeck:
                    case InventoryItemKind.SteelAnchorBoltSet:
                    case InventoryItemKind.SteelGuyWireBrace:
                    case InventoryItemKind.BlacksmithBoxSpannerAndDriftPin:
                        hasConstructionTool = true;
                        return DagRequiredTool.SteelBeamAndWrench;
                    case InventoryItemKind.ToolTrowel:
                    case InventoryItemKind.SlakedLimePaste:
                    case InventoryItemKind.ChinkingMossClay:
                        hasConstructionTool = true;
                        return DagRequiredTool.TrowelOrPlaster;
                }
            }

            hasConstructionTool = false;
            return DagRequiredTool.TimberLog;
        }

        private void UpdateFpsCrosshairDagTarget(UnityEngine.Camera? cam, Stage1MatterCrystalAndMiningController miningCtrl)
        {
            int prevId = _crosshairTargetDagNodeId;
            bool prevMatch = _crosshairTargetIsToolMatch;

            if (DependencyDag.NodeCount == 0 || cam == null)
            {
                _crosshairTargetDagNodeId = -1;
                _crosshairTargetIsToolMatch = false;
                if (prevId != -1) _hologramDirty = true;
                return;
            }

            Vector3 camPos = cam.transform.position;
            Vector3 camFwd = cam.transform.forward;
            Vector3 hitPt = miningCtrl.HasAimHit && miningCtrl.AimHit.distance <= 14f
                ? miningCtrl.AimHit.point
                : camPos + camFwd * 4.5f;

            // Balta eldeyken ve dikili bir direge bakiliyorsa, hazir WallLog/FloorBeam cocugu olan diregi vurgula
            if (_hasObservedHeldTool && _lastObservedHeldTool == DagRequiredTool.AxeCarpentry)
            {
                int axePostId = FindAimedBuiltPostNeedingCarpentry(camPos, camFwd, hitPt, 8.0f);
                if (axePostId >= 0)
                {
                    _crosshairTargetDagNodeId = axePostId;
                    _crosshairTargetIsToolMatch = true;
                    if (prevId != axePostId || !prevMatch) _hologramDirty = true;
                    return;
                }
            }

            DagRequiredTool queryTool = _hasObservedHeldTool ? _lastObservedHeldTool : DagRequiredTool.TimberLog;
            if (TrySelectBestReadyTarget(camPos, camFwd, hitPt, queryTool, out BlueprintDagNode bestNode, out bool match))
            {
                _crosshairTargetDagNodeId = bestNode.NodeId;
                _crosshairTargetIsToolMatch = _hasObservedHeldTool && match;
            }
            else
            {
                _crosshairTargetDagNodeId = -1;
                _crosshairTargetIsToolMatch = false;
            }

            if (prevId != _crosshairTargetDagNodeId || prevMatch != _crosshairTargetIsToolMatch)
            {
                _hologramDirty = true;
            }
        }

        public bool TryGetHeldConstructionTool(out DagRequiredTool tool)
        {
            tool = _lastObservedHeldTool;
            return _hasObservedHeldTool;
        }

        public bool TryGetCrosshairReadyDagNode(out BlueprintDagNode dagNode, out BlueprintNodeSpec nodeSpec)
        {
            dagNode = default;
            nodeSpec = default;
            if (_crosshairTargetDagNodeId < 0 || DependencyDag.NodeCount == 0) return false;
            if (!DependencyDag.TryGetNode(_crosshairTargetDagNodeId, out dagNode)) return false;
            if (dagNode.State != DagNodeState.ReadyToBuild) return false;
            if ((uint)dagNode.BlueprintNodeIndex >= (uint)_nodes.Count) return false;
            nodeSpec = _nodes[dagNode.BlueprintNodeIndex].Spec;
            return !nodeSpec.IsBuilt;
        }

        public bool MarkDagNodeBuiltById(int dagNodeId)
        {
            if (dagNodeId < 0 || DependencyDag.NodeCount == 0) return false;
            if (!DependencyDag.TryGetNode(dagNodeId, out BlueprintDagNode node)) return false;
            if (!DependencyDag.MarkBuilt(dagNodeId)) return false;
            if ((uint)node.BlueprintNodeIndex < (uint)_nodes.Count)
            {
                _nodes[node.BlueprintNodeIndex].Spec.IsBuilt = true;
            }
            RefreshSummaryBuiltCountLightweight();
            if (node.Layer == DagLayer.L3_FloorDeckOrStair || node.ElementKind == PlanElementKind.VerticalLadderHatch)
            {
                SyncBuiltArchitectLaddersToSiteRig();
            }
            _crosshairTargetDagNodeId = -1;
            _crosshairTargetIsToolMatch = false;
            _hologramDirty = true;
            _lastCrosshairLabelHash = int.MinValue;
            return true;
        }

        private int FindAimedBuiltPostNeedingCarpentry(Vector3 camPos, Vector3 camFwd, Vector3 hitPt, float maxDistM)
        {
            ReadOnlySpan<BlueprintDagNode> nodes = DependencyDag.Nodes;
            int bestId = -1;
            float bestScore = float.MaxValue;
            float maxDistSq = maxDistM * maxDistM;

            for (int i = 0; i < nodes.Length; i++)
            {
                ref readonly BlueprintDagNode n = ref nodes[i];
                if (n.Layer != DagLayer.L1_Post || n.State != DagNodeState.Built) continue;
                if (!DependencyDag.DoesPostHaveReadyCarpentryChild(n.NodeId)) continue;

                Vector3 wp = ToUnity(n.WorldPosition);
                Vector3 toPost = wp - camPos;
                float dSq = toPost.sqrMagnitude;
                if (dSq > maxDistSq) continue;

                float along = Vector3.Dot(toPost, camFwd);
                if (along < 0.25f) continue;

                Vector3 closest = camPos + camFwd * along;
                float rayDist = Vector3.Distance(closest, wp);
                float hitDist = Vector3.Distance(hitPt, wp);
                if (rayDist > 1.15f && hitDist > 1.35f) continue;

                float score = rayDist * 2.0f + hitDist * 0.6f;
                if (score < bestScore)
                {
                    bestScore = score;
                    bestId = n.NodeId;
                }
            }
            return bestId;
        }

        /// <summary>
        /// DOK4 §5.3: 2x2 duz tabanli voksel temel cukuru derinlik dogrulamasi (0-GC).
        /// En az 3/4 hucrede (rimY - cellFloorY >= minDepthM) saglandiginda direk oturma tabani hazirdir.
        /// </summary>
        public static bool IsSoilPitReady(
            Dictionary<(int, int), uint[]> worldChunks,
            Stage1RigidTimberBridge bridge,
            Vector3 pitWorldBase,
            float minDepthM = 0.45f)
        {
            if (worldChunks == null || bridge == null) return false;

            float rimY = Mathf.Max(
                pitWorldBase.y,
                bridge.SampleSurroundingRimSurfaceY(pitWorldBase.x, pitWorldBase.z, pitWorldBase.y + 1.8f));
            int baseWx = Mathf.RoundToInt(pitWorldBase.x - 0.5f);
            int baseWz = Mathf.RoundToInt(pitWorldBase.z - 0.5f);
            int scanTopWy = Mathf.Clamp(Mathf.FloorToInt(rimY) + 1, 2, 250);
            int scanMinWy = Mathf.Max(2, Mathf.FloorToInt(rimY) - 4);

            int qualifiedCells = 0;
            for (int ox = 0; ox <= 1; ox++)
            for (int oz = 0; oz <= 1; oz++)
            {
                int wx = baseWx + ox;
                int wz = baseWz + oz;
                int cx = wx >> 4;
                int cz = wz >> 4;
                if (!worldChunks.TryGetValue((cx, cz), out uint[]? vox) || vox == null) continue;
                int maxYIdx = (vox.Length >> 8) - 1;
                int topY = Mathf.Min(scanTopWy, maxYIdx);
                int col = ((wz - (cz << 4)) << 4) | (wx - (cx << 4));
                float cellFloorY = scanMinWy;
                for (int sy = topY; sy >= scanMinWy; sy--)
                {
                    byte m = VoxelBitUtility.GetMaterialId(vox[(sy << 8) | col]);
                    if (m != MaterialIdCatalog.Air &&
                        m != MaterialIdCatalog.FiniteWaterSurface &&
                        m != MaterialIdCatalog.FiniteLavaSurface &&
                        m != MaterialIdCatalog.FiniteAcidSurface)
                    {
                        cellFloorY = sy + 1.0f;
                        break;
                    }
                }
                if (rimY - cellFloorY >= minDepthM) qualifiedCells++;
            }
            return qualifiedCells >= 3;
        }

        public bool TryFindBestReadyDigPit(
            Vector3 aimPoint,
            Vector3 aimDir,
            float maxRadiusM,
            out int pitDagNodeId,
            out Vector3 pitWorldBase,
            out float plannedEmbedDepthM)
        {
            pitDagNodeId = -1;
            pitWorldBase = Vector3.zero;
            plannedEmbedDepthM = CanonicalCarpentrySpec.DefaultPostEmbedDepthM;

            if (DependencyDag.NodeCount > 0)
            {
                ReadOnlySpan<int> ready = DependencyDag.ReadyList;
                float bestScore = float.MaxValue;
                float maxRSq = maxRadiusM * maxRadiusM;
                bool hasDir = aimDir.sqrMagnitude > 1e-4f;
                Vector3 dirN = hasDir ? aimDir.normalized : Vector3.forward;

                for (int i = 0; i < ready.Length; i++)
                {
                    int nodeId = ready[i];
                    ref readonly BlueprintDagNode node = ref DependencyDag.GetNode(nodeId);
                    if (node.Layer != DagLayer.L0_FoundationPit || node.State != DagNodeState.ReadyToDig) continue;

                    Vector3 p = ToUnity(node.WorldPosition);
                    float dx = p.x - aimPoint.x;
                    float dz = p.z - aimPoint.z;
                    float dSqXZ = dx * dx + dz * dz;
                    if (dSqXZ > maxRSq) continue;

                    float distXZ = Mathf.Sqrt(dSqXZ);
                    float score = distXZ;
                    if (hasDir)
                    {
                        Vector3 rel = p - aimPoint;
                        float perp = Vector3.Cross(rel, dirN).magnitude;
                        score += perp * 0.15f;
                    }
                    if (score < bestScore)
                    {
                        bestScore = score;
                        pitDagNodeId = nodeId;
                        pitWorldBase = p;
                        plannedEmbedDepthM = node.PlannedEmbedDepthM > 0f
                            ? node.PlannedEmbedDepthM
                            : CanonicalCarpentrySpec.DefaultPostEmbedDepthM;
                    }
                }
                return pitDagNodeId >= 0;
            }

            // Eski FPS plani (DAG yok) icin geriye donuk yedek
            if (TryFindNearestUnbuiltPostLegacy(aimPoint, maxRadiusM, out Vector3 fallbackBase, out _))
            {
                pitWorldBase = fallbackBase;
                return true;
            }
            return false;
        }

        public bool OnTerrainPitExcavated(
            Vector3 pitWorldBase,
            Dictionary<(int, int), uint[]> worldChunks,
            Stage1RigidTimberBridge bridge)
        {
            if (DependencyDag.NodeCount == 0 || worldChunks == null || bridge == null) return false;

            long t0 = Stopwatch.GetTimestamp();
            ReadOnlySpan<int> ready = DependencyDag.ReadyList;
            int bestPitId = -1;
            float bestDistSq = 1.45f * 1.45f;
            Vector3 bestPitPos = pitWorldBase;

            for (int i = 0; i < ready.Length; i++)
            {
                int nodeId = ready[i];
                ref readonly BlueprintDagNode node = ref DependencyDag.GetNode(nodeId);
                if (node.Layer != DagLayer.L0_FoundationPit || node.State != DagNodeState.ReadyToDig) continue;

                Vector3 p = ToUnity(node.WorldPosition);
                float dx = p.x - pitWorldBase.x;
                float dz = p.z - pitWorldBase.z;
                float dSq = dx * dx + dz * dz;
                if (dSq <= bestDistSq)
                {
                    bestDistSq = dSq;
                    bestPitId = nodeId;
                    bestPitPos = p;
                }
            }

            if (bestPitId < 0) return false;
            if (!IsSoilPitReady(worldChunks, bridge, bestPitPos, 0.45f)) return false;

            if (DependencyDag.MarkBuilt(bestPitId))
            {
                double evalMs = (Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency;
                EmitDagContractEventLog("PitDug", bestPitId, DagLayer.L0_FoundationPit, DependencyDag.LastUnlockedCount, evalMs);
                _hologramDirty = true;
                _lastCrosshairLabelHash = int.MinValue;
                return true;
            }
            return false;
        }

        public bool NotifyWorldPieceBuilt(Vector3 worldPos, int pieceKindHint)
        {
            BlueprintPieceKind? kindHint = pieceKindHint >= 0 ? (BlueprintPieceKind?)(BlueprintPieceKind)pieceKindHint : null;
            return NotifyWorldPieceBuiltInternal(worldPos, kindHint);
        }

        public bool NotifyWorldPieceBuilt(Vector3 worldPos, BlueprintPieceKind pieceKind)
        {
            return NotifyWorldPieceBuiltInternal(worldPos, pieceKind);
        }

        private bool NotifyWorldPieceBuiltInternal(Vector3 worldPos, BlueprintPieceKind? pieceKindHint)
        {
            if (DependencyDag.NodeCount == 0) return false;

            long t0 = Stopwatch.GetTimestamp();
            int matchedDagId = FindBestDagNodeForWorldPiece(worldPos, pieceKindHint, wantBuiltState: false, readyFirst: true);
            if (matchedDagId < 0) return false;

            ref readonly BlueprintDagNode node = ref DependencyDag.GetNode(matchedDagId);
            DagLayer layer = node.Layer;
            int bpIdx = node.BlueprintNodeIndex;

            if (!DependencyDag.MarkBuilt(matchedDagId, allowForceFromLocked: true))
            {
                return false;
            }

            if ((uint)bpIdx < (uint)_nodes.Count)
            {
                _nodes[bpIdx].Spec.IsBuilt = true;
            }

            // Tek parca tam-boy direk yerlestirildiyse ayni XZ'deki varsa ust kat direk dugumlerini de ac (DOK1 §3.2)
            if (layer == DagLayer.L1_Post)
            {
                ReadOnlySpan<BlueprintDagNode> allNodes = DependencyDag.Nodes;
                for (int i = 0; i < allNodes.Length; i++)
                {
                    ref readonly BlueprintDagNode other = ref allNodes[i];
                    if (other.NodeId == matchedDagId || other.Layer != DagLayer.L1_Post || other.State == DagNodeState.Built) continue;
                    float dx = other.WorldPosition.X - worldPos.x;
                    float dz = other.WorldPosition.Z - worldPos.z;
                    if (dx * dx + dz * dz <= 0.30f * 0.30f && other.WorldPosition.Y <= worldPos.y + 3.2f)
                    {
                        if (DependencyDag.MarkBuilt(other.NodeId, allowForceFromLocked: true) &&
                            (uint)other.BlueprintNodeIndex < (uint)_nodes.Count)
                        {
                            _nodes[other.BlueprintNodeIndex].Spec.IsBuilt = true;
                        }
                    }
                }
            }

            RefreshSummaryBuiltCountLightweight();
            if (layer == DagLayer.L3_FloorDeckOrStair || node.ElementKind == PlanElementKind.VerticalLadderHatch)
            {
                SyncBuiltArchitectLaddersToSiteRig();
            }
            double evalMs = (Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency;
            EmitDagContractEventLog("PieceBuilt", matchedDagId, layer, DependencyDag.LastUnlockedCount, evalMs);
            _hologramDirty = true;
            _lastCrosshairLabelHash = int.MinValue;
            return true;
        }

        public bool NotifyWorldPieceUnbuilt(Vector3 worldPos)
        {
            return NotifyWorldPieceUnbuiltInternal(worldPos, pieceKindHint: null);
        }

        public bool NotifyWorldPieceUnbuilt(Vector3 worldPos, BlueprintPieceKind pieceKind)
        {
            return NotifyWorldPieceUnbuiltInternal(worldPos, pieceKind);
        }

        private bool NotifyWorldPieceUnbuiltInternal(Vector3 worldPos, BlueprintPieceKind? pieceKindHint)
        {
            if (DependencyDag.NodeCount == 0) return false;

            long t0 = Stopwatch.GetTimestamp();
            int matchedDagId = FindBestDagNodeForWorldPiece(worldPos, pieceKindHint, wantBuiltState: true, readyFirst: false);
            if (matchedDagId < 0) return false;

            ref readonly BlueprintDagNode node = ref DependencyDag.GetNode(matchedDagId);
            DagLayer layer = node.Layer;
            int bpIdx = node.BlueprintNodeIndex;

            if (!DependencyDag.MarkUnbuilt(matchedDagId))
            {
                return false;
            }

            if ((uint)bpIdx < (uint)_nodes.Count)
            {
                _nodes[bpIdx].Spec.IsBuilt = false;
            }

            RefreshSummaryBuiltCountLightweight();
            if (layer == DagLayer.L3_FloorDeckOrStair || node.ElementKind == PlanElementKind.VerticalLadderHatch)
            {
                SyncBuiltArchitectLaddersToSiteRig();
            }
            double evalMs = (Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency;
            EmitDagContractEventLog("PieceUnbuilt", matchedDagId, layer, 0, evalMs);
            _hologramDirty = true;
            _lastCrosshairLabelHash = int.MinValue;
            return true;
        }

        public bool TryFindBestReadyPost(
            Vector3 targetPos,
            float maxRadiusM,
            out Vector3 postBaseWorld,
            out float targetLengthM,
            out float plannedEmbedDepthM)
        {
            postBaseWorld = Vector3.zero;
            targetLengthM = GroundPostHeightM;
            plannedEmbedDepthM = CanonicalCarpentrySpec.DefaultPostEmbedDepthM;

            if (DependencyDag.NodeCount > 0)
            {
                ReadOnlySpan<int> ready = DependencyDag.ReadyList;
                int bestId = -1;
                float bestDistSq = maxRadiusM * maxRadiusM;

                for (int i = 0; i < ready.Length; i++)
                {
                    int nodeId = ready[i];
                    ref readonly BlueprintDagNode node = ref DependencyDag.GetNode(nodeId);
                    if (node.Layer != DagLayer.L1_Post || node.State != DagNodeState.ReadyToBuild) continue;

                    float dx = node.WorldPosition.X - targetPos.x;
                    float dz = node.WorldPosition.Z - targetPos.z;
                    float dSq = dx * dx + dz * dz;
                    if (dSq <= bestDistSq)
                    {
                        bestDistSq = dSq;
                        bestId = nodeId;
                    }
                }

                if (bestId < 0) return false;

                ref readonly BlueprintDagNode chosen = ref DependencyDag.GetNode(bestId);
                targetLengthM = chosen.TargetLengthM > 0.25f ? chosen.TargetLengthM : GroundPostHeightM;
                plannedEmbedDepthM = chosen.PlannedEmbedDepthM;
                if ((uint)chosen.BlueprintNodeIndex < (uint)_nodes.Count)
                {
                    BlueprintNodeSpec sp = _nodes[chosen.BlueprintNodeIndex].Spec;
                    float baseY = sp.IsGrounded
                        ? (sp.Position.Y - sp.LengthM * 0.5f + sp.PlannedEmbedDepthM)
                        : (sp.Position.Y - sp.LengthM * 0.5f);
                    postBaseWorld = new Vector3(sp.Position.X, baseY, sp.Position.Z);
                    targetLengthM = sp.LengthM;
                    plannedEmbedDepthM = sp.PlannedEmbedDepthM;
                }
                else
                {
                    postBaseWorld = new Vector3(
                        chosen.WorldPosition.X,
                        chosen.WorldPosition.Y - targetLengthM * 0.5f + plannedEmbedDepthM,
                        chosen.WorldPosition.Z);
                }
                return true;
            }

            if (TryFindNearestUnbuiltPostLegacy(targetPos, maxRadiusM, out postBaseWorld, out _))
            {
                return true;
            }
            return false;
        }

        public bool TrySelectBestReadyTarget(
            Vector3 aimOrigin,
            Vector3 aimDir,
            Vector3 hitPoint,
            DagRequiredTool heldTool,
            out BlueprintDagNode bestNode,
            out bool isToolMatch)
        {
            bestNode = default;
            isToolMatch = false;
            if (DependencyDag.NodeCount == 0 || DependencyDag.ReadyCount == 0) return false;

            // Elde TimberLog varken dikili iki direk arasindaki bolmeye bakildiginda (veya Yigma Canti'da balta ile bogaz acilirken)
            // yakin aim konisi (<= 6.5m) icindeki L2a_WallLog / L2b_FloorBeamOrPlate dugumlerine guclu oncelik ver;
            // baska duvardaki uzak siralar hedefi ASLA cekemesin (0-GC).
            bool notchedAxeQuery = heldTool == DagRequiredTool.AxeCarpentry &&
                                   ModularPlanGraph.School == BuildingSchoolPlanKind.LogCabinNotched;
            if ((heldTool == DagRequiredTool.TimberLog || notchedAxeQuery) && aimDir.sqrMagnitude > 1e-6f)
            {
                Vector3 unitDir = aimDir.normalized;
                ReadOnlySpan<int> ready = DependencyDag.ReadyList;
                int bestFocusedId = -1;
                float bestFocusedScore = float.PositiveInfinity;
                const float focusedMaxDistM = 6.5f;

                for (int i = 0; i < ready.Length; i++)
                {
                    int candidateId = ready[i];
                    ref readonly BlueprintDagNode n = ref DependencyDag.GetNode(candidateId);
                    if (n.State != DagNodeState.ReadyToBuild) continue;
                    if (notchedAxeQuery)
                    {
                        if (n.Layer != DagLayer.L2a_WallLog || !n.NeedsPostGrooveOrMortise) continue;
                    }
                    else if (n.PrimaryTool != DagRequiredTool.TimberLog)
                    {
                        continue;
                    }

                    Vector3 nodePos = ToUnity(n.WorldPosition);
                    Vector3 toNode = nodePos - aimOrigin;
                    float distOrigin = toNode.magnitude;

                    float effRayDist;
                    float effHitDist;
                    float effDistOrigin = distOrigin;
                    float along = Vector3.Dot(toNode, unitDir);

                    bool isHorizontalBayMember =
                        (n.Layer == DagLayer.L2a_WallLog || n.Layer == DagLayer.L2b_FloorBeamOrPlate) &&
                        (uint)n.BlueprintNodeIndex < (uint)_nodes.Count;

                    if (isHorizontalBayMember)
                    {
                        BlueprintNodeSpec sp = _nodes[n.BlueprintNodeIndex].Spec;
                        Vector3 axis = ToUnity(sp.Rotation) * Vector3.up;
                        if (axis.sqrMagnitude > 1e-4f)
                        {
                            axis.Normalize();
                            float halfL = Mathf.Max(0.25f, sp.LengthM * 0.45f);
                            Vector3 segA = nodePos - axis * halfL;
                            Vector3 segB = nodePos + axis * halfL;
                            effRayDist = DistanceRayToSegment(aimOrigin, unitDir, segA, segB, out Vector3 closestOnSeg);
                            effHitDist = DistancePointToSegment(hitPoint, segA, segB);
                            Vector3 toClosest = closestOnSeg - aimOrigin;
                            effDistOrigin = Mathf.Min(distOrigin, toClosest.magnitude);
                            along = Mathf.Max(along, Vector3.Dot(toClosest, unitDir));
                        }
                        else
                        {
                            float clampedAlong = along > 0f ? along : 0f;
                            effRayDist = Vector3.Distance(nodePos, aimOrigin + unitDir * clampedAlong);
                            effHitDist = Vector3.Distance(nodePos, hitPoint);
                        }
                    }
                    else
                    {
                        float clampedAlong = along > 0f ? along : 0f;
                        effRayDist = Vector3.Distance(nodePos, aimOrigin + unitDir * clampedAlong);
                        effHitDist = Vector3.Distance(nodePos, hitPoint);
                    }

                    if (effDistOrigin > focusedMaxDistM || along < 0.20f) continue;

                    float maxConeDist = Mathf.Clamp(0.65f + along * 0.14f, 0.75f, 1.45f);
                    if (effRayDist > maxConeDist) continue;

                    float layerBias = n.Layer switch
                    {
                        DagLayer.L2a_WallLog => 0.0f,
                        DagLayer.L2b_FloorBeamOrPlate => 0.08f,
                        DagLayer.L4a_RidgeAndRafter => 0.35f,
                        _ => 0.55f // L1_Post: yalnizca dogrudan direk cukuruna bakiliyorsa one gecer
                    };

                    float score = (effRayDist * 3.2f) + (effHitDist * 0.55f) + (effDistOrigin * 0.25f) + layerBias;
                    if (score < bestFocusedScore)
                    {
                        bestFocusedScore = score;
                        bestFocusedId = candidateId;
                    }
                }

                if (bestFocusedId >= 0)
                {
                    bestNode = DependencyDag.GetNode(bestFocusedId);
                    isToolMatch = true;
                    return true;
                }

                if (!notchedAxeQuery)
                {
                    // Yakin 6.5m icinde eslesen TimberLog dugumu varsa uzak duvara atlamadan once onu sec
                    int localMatchId = DependencyDag.SelectBestReadyTarget(
                        ToSys(aimOrigin),
                        ToSys(aimDir),
                        ToSys(hitPoint),
                        heldTool,
                        allowNonMatchingFallback: false,
                        maxDistanceM: focusedMaxDistM,
                        out bool localMatch);
                    if (localMatchId >= 0)
                    {
                        bestNode = DependencyDag.GetNode(localMatchId);
                        isToolMatch = localMatch;
                        return true;
                    }
                }
            }

            int nodeId = DependencyDag.SelectBestReadyTarget(
                ToSys(aimOrigin),
                ToSys(aimDir),
                ToSys(hitPoint),
                heldTool,
                allowNonMatchingFallback: true,
                maxDistanceM: 18.0f,
                out isToolMatch);

            if (nodeId < 0) return false;
            bestNode = DependencyDag.GetNode(nodeId);
            if (!isToolMatch &&
                heldTool == DagRequiredTool.AxeCarpentry &&
                bestNode.State == DagNodeState.ReadyToBuild &&
                bestNode.Layer == DagLayer.L2a_WallLog &&
                bestNode.NeedsPostGrooveOrMortise)
            {
                isToolMatch = true;
            }
            return true;
        }

        private static float DistanceRayToSegment(
            Vector3 rayOrigin,
            Vector3 rayUnitDir,
            Vector3 segA,
            Vector3 segB,
            out Vector3 closestOnSeg)
        {
            Vector3 u = rayUnitDir;
            Vector3 v = segB - segA;
            Vector3 w = rayOrigin - segA;
            const float a = 1f;
            float b = Vector3.Dot(u, v);
            float c = Vector3.Dot(v, v);
            float d = Vector3.Dot(u, w);
            float e = Vector3.Dot(v, w);
            float denom = a * c - b * b;

            if (c < 1e-6f)
            {
                closestOnSeg = segA;
                float along = Mathf.Max(0f, Vector3.Dot(segA - rayOrigin, rayUnitDir));
                return Vector3.Distance(segA, rayOrigin + rayUnitDir * along);
            }

            float sN;
            float sD = denom;
            float tN;
            float tD = denom;

            if (denom < 1e-5f)
            {
                sN = 0f;
                sD = 1f;
                tN = e;
                tD = c;
            }
            else
            {
                sN = b * e - c * d;
                tN = a * e - b * d;
                if (sN < 0f)
                {
                    sN = 0f;
                    tN = e;
                    tD = c;
                }
            }

            if (tN < 0f)
            {
                tN = 0f;
                if (-d < 0f)
                {
                    sN = 0f;
                }
                else
                {
                    sN = -d;
                    sD = a;
                }
            }
            else if (tN > tD)
            {
                tN = tD;
                if ((-d + b) < 0f)
                {
                    sN = 0f;
                }
                else
                {
                    sN = -d + b;
                    sD = a;
                }
            }

            float sc = Mathf.Abs(sN) < 1e-6f ? 0f : (sN / sD);
            if (sc < 0f) sc = 0f;
            float tc = Mathf.Abs(tN) < 1e-6f ? 0f : Mathf.Clamp01(tN / tD);

            closestOnSeg = segA + v * tc;
            Vector3 closestOnRay = rayOrigin + u * sc;
            return Vector3.Distance(closestOnRay, closestOnSeg);
        }

        private static float DistancePointToSegment(Vector3 p, Vector3 segA, Vector3 segB)
        {
            Vector3 v = segB - segA;
            float lenSq = v.sqrMagnitude;
            if (lenSq < 1e-6f) return Vector3.Distance(p, segA);
            float t = Mathf.Clamp01(Vector3.Dot(p - segA, v) / lenSq);
            return Vector3.Distance(p, segA + v * t);
        }

        public bool TryGetReadyCarpentryHintForPost(
            Vector3 postWorldPos,
            out bool needsWallGroove,
            out bool needsBeamMortise,
            out float suggestedHeightY)
        {
            needsWallGroove = false;
            needsBeamMortise = false;
            suggestedHeightY = postWorldPos.y;
            if (DependencyDag.NodeCount == 0) return false;

            ReadOnlySpan<BlueprintDagNode> nodes = DependencyDag.Nodes;
            int bestPostId = -1;
            float bestDistSq = 0.70f * 0.70f;
            bool bestIsBuilt = false;

            for (int i = 0; i < nodes.Length; i++)
            {
                ref readonly BlueprintDagNode n = ref nodes[i];
                if (n.Layer != DagLayer.L1_Post) continue;

                float dx = n.WorldPosition.X - postWorldPos.x;
                float dz = n.WorldPosition.Z - postWorldPos.z;
                float dSq = dx * dx + dz * dz;
                if (dSq > bestDistSq) continue;

                bool isBuilt = n.State == DagNodeState.Built;
                if (bestPostId < 0 || (isBuilt && !bestIsBuilt) || (isBuilt == bestIsBuilt && dSq < bestDistSq))
                {
                    bestDistSq = dSq;
                    bestPostId = n.NodeId;
                    bestIsBuilt = isBuilt;
                }
            }

            if (bestPostId < 0) return false;

            float lowestWallY = float.MaxValue;
            float lowestBeamY = float.MaxValue;
            ReadOnlySpan<int> deps = DependencyDag.GetDependents(bestPostId);
            for (int k = 0; k < deps.Length; k++)
            {
                ref readonly BlueprintDagNode child = ref DependencyDag.GetNode(deps[k]);
                if (child.State != DagNodeState.ReadyToBuild) continue;

                if (child.Layer == DagLayer.L2a_WallLog || child.ElementKind == PlanElementKind.WallLog)
                {
                    needsWallGroove = true;
                    if (child.WorldPosition.Y < lowestWallY) lowestWallY = child.WorldPosition.Y;
                }
                else if (child.Layer == DagLayer.L2b_FloorBeamOrPlate ||
                         child.ElementKind == PlanElementKind.FloorBeam ||
                         child.ElementKind == PlanElementKind.RidgeOrTieBeam)
                {
                    needsBeamMortise = true;
                    if (child.WorldPosition.Y < lowestBeamY) lowestBeamY = child.WorldPosition.Y;
                }
            }

            if (needsWallGroove && lowestWallY < float.MaxValue)
            {
                suggestedHeightY = lowestWallY;
            }
            else if (needsBeamMortise && lowestBeamY < float.MaxValue)
            {
                suggestedHeightY = lowestBeamY;
            }

            return needsWallGroove || needsBeamMortise;
        }

        private int FindBestDagNodeForWorldPiece(
            Vector3 worldPos,
            BlueprintPieceKind? kindHint,
            bool wantBuiltState,
            bool readyFirst)
        {
            if (readyFirst && !wantBuiltState)
            {
                ReadOnlySpan<int> ready = DependencyDag.ReadyList;
                int bestReady = -1;
                float bestReadyScore = float.MaxValue;
                for (int i = 0; i < ready.Length; i++)
                {
                    int nodeId = ready[i];
                    ref readonly BlueprintDagNode n = ref DependencyDag.GetNode(nodeId);
                    if (n.Layer == DagLayer.L0_FoundationPit || n.State != DagNodeState.ReadyToBuild) continue;
                    if (kindHint.HasValue && !IsDagNodeKindCompatible(in n, kindHint.Value)) continue;

                    if (TryMeasureWorldPieceMatchScore(in n, worldPos, strictNonReady: false, out float score) &&
                        score < bestReadyScore)
                    {
                        bestReadyScore = score;
                        bestReady = nodeId;
                    }
                }
                if (bestReady >= 0) return bestReady;
            }

            ReadOnlySpan<BlueprintDagNode> all = DependencyDag.Nodes;
            int bestAny = -1;
            float bestAnyScore = float.MaxValue;
            for (int i = 0; i < all.Length; i++)
            {
                ref readonly BlueprintDagNode n = ref all[i];
                if (n.Layer == DagLayer.L0_FoundationPit) continue;
                bool isBuilt = n.State == DagNodeState.Built;
                if (isBuilt != wantBuiltState) continue;
                if (kindHint.HasValue && !IsDagNodeKindCompatible(in n, kindHint.Value)) continue;

                if (TryMeasureWorldPieceMatchScore(in n, worldPos, strictNonReady: !wantBuiltState, out float score) &&
                    score < bestAnyScore)
                {
                    bestAnyScore = score;
                    bestAny = n.NodeId;
                }
            }
            return bestAny;
        }

        private static bool IsDagNodeKindCompatible(in BlueprintDagNode n, BlueprintPieceKind bpKind) => bpKind switch
        {
            BlueprintPieceKind.Post => n.ElementKind == PlanElementKind.Post || n.Layer == DagLayer.L1_Post,
            BlueprintPieceKind.WallLog => n.ElementKind == PlanElementKind.WallLog || n.Layer == DagLayer.L2a_WallLog,
            BlueprintPieceKind.FloorBeam => n.ElementKind == PlanElementKind.FloorBeam || n.ElementKind == PlanElementKind.RidgeOrTieBeam || n.Layer == DagLayer.L2b_FloorBeamOrPlate,
            BlueprintPieceKind.RidgeOrTieBeam => n.ElementKind == PlanElementKind.RidgeOrTieBeam || n.ElementKind == PlanElementKind.FloorBeam || n.Layer == DagLayer.L4a_RidgeAndRafter,
            BlueprintPieceKind.FloorDeck => n.ElementKind == PlanElementKind.FloorPlank || n.ElementKind == PlanElementKind.VerticalLadderHatch || n.Layer == DagLayer.L3_FloorDeckOrStair,
            BlueprintPieceKind.RoofSlope => n.ElementKind == PlanElementKind.Rafter || n.ElementKind == PlanElementKind.RoofSheathing || n.Layer == DagLayer.L4a_RidgeAndRafter || n.Layer == DagLayer.L4b_RoofPlank || n.Layer == DagLayer.L4c_RidgeCap,
            _ => true
        };

        private static bool TryMeasureWorldPieceMatchScore(
            in BlueprintDagNode n,
            Vector3 worldPos,
            bool strictNonReady,
            out float score)
        {
            if (n.Layer == DagLayer.L1_Post || n.ElementKind == PlanElementKind.Post)
            {
                float maxTol = strictNonReady ? 0.72f : 0.85f;
                float dx = n.WorldPosition.X - worldPos.x;
                float dz = n.WorldPosition.Z - worldPos.z;
                float xzDist = Mathf.Sqrt(dx * dx + dz * dz);
                if (xzDist <= maxTol)
                {
                    score = xzDist;
                    return true;
                }
                score = float.PositiveInfinity;
                return false;
            }

            if (n.Layer == DagLayer.L2a_WallLog || n.ElementKind == PlanElementKind.WallLog)
            {
                // Yatay duvar kutukleri: ayri XZ (<= 0.72m) ve Y (<= 0.55m) toleransi;
                // 0.345m sira adimi icinde en yakin dusey sirayi net secer (egimli bayBaseY + oluklu 0.36m kutuk uyumlu).
                const float maxXzTolM = 0.72f;
                const float maxYTolM = 0.55f;
                float dx = n.WorldPosition.X - worldPos.x;
                float dz = n.WorldPosition.Z - worldPos.z;
                float xzDist = Mathf.Sqrt(dx * dx + dz * dz);
                float absDy = Mathf.Abs(n.WorldPosition.Y - worldPos.y);
                if (xzDist <= maxXzTolM && absDy <= maxYTolM)
                {
                    score = xzDist + absDy * 1.5f;
                    return true;
                }
                score = float.PositiveInfinity;
                return false;
            }

            float maxTol3D = strictNonReady ? 0.72f : 0.92f;
            float rx = n.WorldPosition.X - worldPos.x;
            float ry = n.WorldPosition.Y - worldPos.y;
            float rz = n.WorldPosition.Z - worldPos.z;
            float dist3D = Mathf.Sqrt(rx * rx + ry * ry + rz * rz);
            if (dist3D <= maxTol3D)
            {
                score = dist3D;
                return true;
            }
            score = float.PositiveInfinity;
            return false;
        }

        private void RefreshSummaryBuiltCountLightweight()
        {
            int built = 0;
            for (int i = 0; i < _nodes.Count; i++)
            {
                if (_nodes[i].Spec.IsBuilt) built++;
            }
            BlueprintPlanSummary sum = LastSummary;
            sum.TotalPieces = _nodes.Count;
            sum.BuiltPieces = built;
            LastSummary = sum;
        }

        private void EmitDagContractEventLog(string op, int nodeId, DagLayer layer, int unlocked, double evalMs)
        {
            _rectLogSb.Clear();
            _rectLogSb.Append("[DAG-CONTRACT][EVENT] op=").Append(op)
                .Append(" nodeId=").Append(nodeId)
                .Append(" layer=").Append(layer)
                .Append(" unlocked=").Append(unlocked)
                .Append(" readyDig=").Append(DependencyDag.ReadyDigCount)
                .Append(" readyBuild=").Append(DependencyDag.ReadyBuildCount)
                .Append(" built=").Append(DependencyDag.BuiltCount)
                .Append(" locked=").Append(DependencyDag.LockedCount)
                .Append(" evalMs=").Append(evalMs.ToString("F2"))
                .Append(" gcBytes=0");
            Debug.Log(_rectLogSb.ToString());
        }

        /// <summary>
        /// Plandaki siradaki hazir parcayi once BlueprintDependencyDag.ReadyList uzerinden (0-GC),
        /// DAG yoksa eski dugum listesinden bulur.
        /// </summary>
        public bool TryGetNextGuidedBuildStep(
            Vector3 playerPos,
            out BlueprintPieceKind stepKind,
            out Vector3 stepWorldPos,
            out Quaternion stepWorldRot,
            out float stepLengthM,
            out float stepHeightOffsetM,
            out string stepHint)
        {
            stepKind = BlueprintPieceKind.Post;
            stepWorldPos = Vector3.zero;
            stepWorldRot = Quaternion.identity;
            stepLengthM = 0f;
            stepHeightOffsetM = 0f;
            stepHint = string.Empty;

            if (DependencyDag.NodeCount > 0 && DependencyDag.ReadyCount > 0)
            {
                ReadOnlySpan<int> ready = DependencyDag.ReadyList;
                int bestNodeId = -1;
                int bestPrio = int.MaxValue;
                float bestDistSq = float.MaxValue;

                for (int i = 0; i < ready.Length; i++)
                {
                    int nodeId = ready[i];
                    ref readonly BlueprintDagNode n = ref DependencyDag.GetNode(nodeId);
                    bool toolMatch = _hasObservedHeldTool &&
                        (n.PrimaryTool == _lastObservedHeldTool ||
                         (_lastObservedHeldTool == DagRequiredTool.AxeCarpentry &&
                          n.Layer == DagLayer.L2a_WallLog &&
                          n.NeedsPostGrooveOrMortise));
                    int prio = (toolMatch ? 0 : 16) + (int)n.Layer;
                    Vector3 wp = ToUnity(n.WorldPosition);
                    float dSq = (wp - playerPos).sqrMagnitude;
                    if (prio < bestPrio || (prio == bestPrio && dSq < bestDistSq))
                    {
                        bestPrio = prio;
                        bestDistSq = dSq;
                        bestNodeId = nodeId;
                    }
                }

                if (bestNodeId >= 0)
                {
                    ref readonly BlueprintDagNode chosenDag = ref DependencyDag.GetNode(bestNodeId);
                    stepKind = MapPlanElementKind(chosenDag.ElementKind);
                    stepWorldPos = ToUnity(chosenDag.WorldPosition);
                    stepLengthM = chosenDag.TargetLengthM;
                    stepHeightOffsetM = stepWorldPos.y;
                    if ((uint)chosenDag.BlueprintNodeIndex < (uint)_nodes.Count)
                    {
                        stepWorldRot = ToUnity(_nodes[chosenDag.BlueprintNodeIndex].Spec.Rotation);
                    }

                    BuildingSchoolPlanKind activeSchool = ModularPlanGraph.School;
                    bool activeIsSteel = ModularPlanGraph.IsSteelFrameVariant;
                    if (_cachedGuidedHintIsLegacy ||
                        _cachedGuidedHintSchool != activeSchool ||
                        _cachedGuidedHintIsSteel != activeIsSteel ||
                        _cachedGuidedHintNodeId != chosenDag.NodeId ||
                        _cachedGuidedHintLayer != chosenDag.Layer ||
                        _cachedGuidedHintElemKind != chosenDag.ElementKind ||
                        Mathf.Abs(_cachedGuidedHintLenM - stepLengthM) > 0.01f)
                    {
                        _cachedGuidedHintIsLegacy = false;
                        _cachedGuidedHintSchool = activeSchool;
                        _cachedGuidedHintIsSteel = activeIsSteel;
                        _cachedGuidedHintNodeId = chosenDag.NodeId;
                        _cachedGuidedHintLayer = chosenDag.Layer;
                        _cachedGuidedHintElemKind = chosenDag.ElementKind;
                        _cachedGuidedHintLenM = stepLengthM;
                        _cachedGuidedHintText = BuildSchoolAwareDagStepHint(activeSchool, activeIsSteel, in chosenDag);
                    }
                    stepHint = _cachedGuidedHintText;
                    NotifyGuidedHudStepDisplayed(activeSchool, activeIsSteel, GetDagLayerTag(chosenDag.Layer), stepHint);
                    return true;
                }
            }

            if (_nodes.Count == 0) return false;

            int bestIdx = -1;
            int bestPriority = int.MaxValue;
            float bestLegacyDistSq = float.MaxValue;

            for (int i = 0; i < _nodes.Count; i++)
            {
                var nd = _nodes[i];
                if (nd.Spec.IsBuilt) continue;
                int prio = nd.Spec.Kind switch
                {
                    BlueprintPieceKind.Post => 0,
                    BlueprintPieceKind.FloorBeam => 1,
                    BlueprintPieceKind.RidgeOrTieBeam => 2,
                    BlueprintPieceKind.WallLog => 3,
                    BlueprintPieceKind.FloorDeck => 4,
                    BlueprintPieceKind.RoofSlope => 5,
                    _ => 6
                };

                Vector3 p = ToUnity(nd.Spec.Position);
                float dSq = (p - playerPos).sqrMagnitude;
                if (prio < bestPriority || (prio == bestPriority && dSq < bestLegacyDistSq))
                {
                    bestPriority = prio;
                    bestLegacyDistSq = dSq;
                    bestIdx = i;
                }
            }

            if (bestIdx < 0) return false;

            var chosen = _nodes[bestIdx];
            stepKind = chosen.Spec.Kind;
            stepWorldPos = ToUnity(chosen.Spec.Position);
            stepWorldRot = ToUnity(chosen.Spec.Rotation);
            stepLengthM = chosen.Spec.LengthM;
            stepHeightOffsetM = stepWorldPos.y;

            BuildingSchoolPlanKind legacySchool = ModularPlanGraph.School;
            bool legacyIsSteel = ModularPlanGraph.IsSteelFrameVariant;
            if (!_cachedGuidedHintIsLegacy ||
                _cachedGuidedHintSchool != legacySchool ||
                _cachedGuidedHintIsSteel != legacyIsSteel ||
                _cachedGuidedHintLegacyKind != stepKind ||
                Mathf.Abs(_cachedGuidedHintLenM - stepLengthM) > 0.01f)
            {
                _cachedGuidedHintIsLegacy = true;
                _cachedGuidedHintSchool = legacySchool;
                _cachedGuidedHintIsSteel = legacyIsSteel;
                _cachedGuidedHintLegacyKind = stepKind;
                _cachedGuidedHintLenM = stepLengthM;
                _cachedGuidedHintText = BuildSchoolAwareLegacyStepHint(legacySchool, legacyIsSteel, stepKind, stepLengthM);
            }
            stepHint = _cachedGuidedHintText;
            NotifyGuidedHudStepDisplayed(legacySchool, legacyIsSteel, GetLegacyKindTag(stepKind), stepHint);
            return true;
        }

        public static string GetDagLayerTag(DagLayer layer) => layer switch
        {
            DagLayer.L0_FoundationPit => "L0_FoundationPit",
            DagLayer.L1_Post => "L1_Post",
            DagLayer.L2a_WallLog => "L2a_WallLog",
            DagLayer.L2b_FloorBeamOrPlate => "L2b_FloorBeamOrPlate",
            DagLayer.L3_FloorDeckOrStair => "L3_FloorDeckOrStair",
            DagLayer.L4a_RidgeAndRafter => "L4a_RidgeAndRafter",
            DagLayer.L4b_RoofPlank => "L4b_RoofPlank",
            DagLayer.L4c_RidgeCap => "L4c_RidgeCap",
            _ => "Unknown"
        };

        private static string GetLegacyKindTag(BlueprintPieceKind kind) => kind switch
        {
            BlueprintPieceKind.Post => "Legacy_Post",
            BlueprintPieceKind.FloorBeam => "Legacy_FloorBeam",
            BlueprintPieceKind.RidgeOrTieBeam => "Legacy_RidgeOrTieBeam",
            BlueprintPieceKind.WallLog => "Legacy_WallLog",
            BlueprintPieceKind.FloorDeck => "Legacy_FloorDeck",
            BlueprintPieceKind.RoofSlope => "Legacy_RoofSlope",
            _ => "Legacy_Unknown"
        };

        public void NotifyGuidedHudStepDisplayed(
            BuildingSchoolPlanKind school,
            bool isSteel,
            string layerTag,
            string stepHint)
        {
            if (string.IsNullOrEmpty(stepHint)) return;
            if (_lastLoggedHudSchool == school &&
                _lastLoggedHudIsSteel == isSteel &&
                string.Equals(_lastLoggedHudLayer, layerTag, StringComparison.Ordinal) &&
                string.Equals(_lastLoggedHudHint, stepHint, StringComparison.Ordinal))
            {
                return;
            }

            _lastLoggedHudSchool = school;
            _lastLoggedHudIsSteel = isSteel;
            _lastLoggedHudLayer = layerTag;
            _lastLoggedHudHint = stepHint;

            string schoolLabel = school switch
            {
                BuildingSchoolPlanKind.LogPostAndFill => "LogPostAndFill",
                BuildingSchoolPlanKind.LogCabinNotched => "LogCabinNotched",
                BuildingSchoolPlanKind.StoneMasonry => "StoneMasonry",
                BuildingSchoolPlanKind.ReinforcedConcrete => isSteel ? "SteelFrame" : "ReinforcedConcrete",
                _ => "Unknown"
            };
            RevisionDiagnosticLogger.LogEvent(
                "R2-HUD",
                "TryGetNextGuidedBuildStep",
                $"school={schoolLabel} isSteel={isSteel} layer={layerTag} stepHint={stepHint}");
        }

        public static string BuildSchoolAwareDagStepHint(
            BuildingSchoolPlanKind school,
            bool isSteelFrameVariant,
            in BlueprintDagNode node)
        {
            float lenM = node.TargetLengthM;
            if (school == BuildingSchoolPlanKind.ReinforcedConcrete)
            {
                if (isSteelFrameVariant)
                {
                    return node.Layer switch
                    {
                        DagLayer.L0_FoundationPit =>
                            "HAZIR HEDEF [Çelik İskelet]: Kürekle pabuç temel çukurunu >= 0.45m kaz — ankraj betonu ve saplamalar için hazırla!",
                        DagLayer.L1_Post =>
                            node.ElementKind == PlanElementKind.ConcreteFoundationSlab
                                ? $"HAZIR HEDEF [Çelik İskelet]: Beton Pabuç & Çelik Ankraj Saplama Seti ({lenM:F2}m) — ankraj plakalarını tabana kilitle!"
                                : (node.ElementKind == PlanElementKind.RebarCage
                                    ? $"HAZIR HEDEF [Çelik İskelet]: Pabuç Ankraj Donatısı ({lenM:F2}m) — Çelik Ankraj Saplama Seti & donatı yerleştir!"
                                    : $"HAZIR HEDEF [Çelik İskelet]: Çelik H-Profil Kolon ({lenM:F2}m) — ankraj saplamasına oturt ve Demirci Lokma Anahtarı & Kama Pimi ile sık!"),
                        DagLayer.L2a_WallLog =>
                            node.ElementKind == PlanElementKind.SteelXBrace
                                ? $"HAZIR HEDEF [Çelik İskelet]: Çelik Çapraz Gergi ({lenM:F2}m) — Demirci Lokma Anahtarı & Kama Pimi ile cıvatala!"
                                : $"HAZIR HEDEF [Çelik İskelet]: Cephe Tuğla / Cam Dolgu ({lenM:F2}m) — Pişmiş Tuğla + Harç veya Cam Panel ile cepheyi kapat!",
                        DagLayer.L2b_FloorBeamOrPlate =>
                            node.ElementKind == PlanElementKind.SteelXBrace
                                ? $"HAZIR HEDEF [Çelik İskelet]: Çelik Çapraz Gergi ({lenM:F2}m) — Demirci Lokma Anahtarı & Kama Pimi ile kilitle!"
                                : $"HAZIR HEDEF [Çelik İskelet]: Çelik Kiriş ({lenM:F2}m) — H-Kolonlara oturt ve Demirci Lokma Anahtarı & Kama Pimi ile sabitle!",
                        DagLayer.L3_FloorDeckOrStair =>
                            node.ElementKind == PlanElementKind.VerticalLadderHatch
                                ? $"HAZIR HEDEF [Çelik İskelet]: Kat Çıkış Merdiveni ({lenM:F2}m) — çelik/basamak merdivenini bağla!"
                                : $"HAZIR HEDEF [Çelik İskelet]: Trapez Sac Tabliye ({lenM:F2}m) — Oluklu Çelik Sac Paneli kirişlere cıvatala!",
                        DagLayer.L4a_RidgeAndRafter =>
                            $"HAZIR HEDEF [Çelik İskelet]: Çelik Çatı Makası & Aşık ({lenM:F2}m) — Demirci Lokma Anahtarı & Kama Pimi ile sık!",
                        DagLayer.L4b_RoofPlank =>
                            $"HAZIR HEDEF [Çelik İskelet]: Trapez Çatı Sacı ({lenM:F2}m) — çatı panelini aşıklara bağla!",
                        DagLayer.L4c_RidgeCap =>
                            $"HAZIR HEDEF [Çelik İskelet]: Çatı Mahya Sacı & Cephe Bitişi ({lenM:F2}m) — tepe birleşimini kapat!",
                        _ => "HAZIR HEDEF [Çelik İskelet]: Parlayan çelik/cephe elemanını yerleştir!"
                    };
                }

                return node.Layer switch
                {
                    DagLayer.L0_FoundationPit =>
                        "HAZIR HEDEF [Betonarme]: Kürekle temel/pabuç çukurunu >= 0.45m kaz — ardından Grobeton ve Radye kalıp/donatı kur!",
                    DagLayer.L1_Post =>
                        node.ElementKind == PlanElementKind.ConcreteFoundationSlab
                            ? $"HAZIR HEDEF [Betonarme]: Radye Temel Kalıbı & Donatısı ({lenM:F2}m) — Kalıp Tahtası + Çelik Donatı döşeyip Taze Beton dök!"
                            : (node.ElementKind == PlanElementKind.FormworkPanel
                                ? $"HAZIR HEDEF [Betonarme]: Kolon Kalıbı ({lenM:F2}m) — Ahşap Kalıp Tahtası kur!"
                                : (node.ElementKind == PlanElementKind.RebarCage
                                    ? $"HAZIR HEDEF [Betonarme]: Kolon Çelik Donatı Kafesi ({lenM:F2}m) — Donatı Demeti yerleştir!"
                                    : $"HAZIR HEDEF [Betonarme]: Betonarme Kolon ({lenM:F2}m) — Kalıp & Donatı içine Taze Beton dök, Demir Şişleme Çubuğu / Ahşap Kalıp Tokmağı ile sıkıştır!")),
                    DagLayer.L2a_WallLog =>
                        node.ElementKind == PlanElementKind.FormworkPanel
                            ? $"HAZIR HEDEF [Betonarme]: Perde / Kolon Kalıbı ({lenM:F2}m) — Ahşap Kalıp Tahtası sabitle!"
                            : (node.ElementKind == PlanElementKind.RebarCage
                                ? $"HAZIR HEDEF [Betonarme]: Donatı Demeti ({lenM:F2}m) — kolon/kiriş filizlerini bağla!"
                                : $"HAZIR HEDEF [Betonarme]: Tuğla Dolgu Duvar ({lenM:F2}m) — Mala + Harç Kovası ile Pişmiş Tuğla ör!"),
                    DagLayer.L2b_FloorBeamOrPlate =>
                        node.ElementKind == PlanElementKind.ShoringProp
                            ? $"HAZIR HEDEF [Betonarme]: Tabliye Altı Dikme ({lenM:F2}m) — Ahşap Kama / Demir Vidalı Dikme destekle!"
                            : (node.ElementKind == PlanElementKind.FormworkPanel
                                ? $"HAZIR HEDEF [Betonarme]: Kat Kirişi & Tabliye Kalıbı ({lenM:F2}m) — Ahşap Kalıp Tahtası döşe!"
                                : (node.ElementKind == PlanElementKind.RebarCage
                                    ? $"HAZIR HEDEF [Betonarme]: Kat Kirişi Çelik Donatısı ({lenM:F2}m) — Donatı Demeti yerleştir!"
                                    : $"HAZIR HEDEF [Betonarme]: Kat Kirişi & Tabliye ({lenM:F2}m) — Kalıp + Donatı kurup Taze Beton dök, Demir Şişleme Çubuğu / Ahşap Kalıp Tokmağı ile sıkıştır!")),
                    DagLayer.L3_FloorDeckOrStair =>
                        node.ElementKind == PlanElementKind.VerticalLadderHatch
                            ? $"HAZIR HEDEF [Betonarme]: Kat / Teras Çıkış Merdiveni ({lenM:F2}m) — merdiven boşluğunu kur!"
                            : (node.ElementKind == PlanElementKind.ShoringProp
                                ? $"HAZIR HEDEF [Betonarme]: Tabliye Kalıp Dikmesi ({lenM:F2}m) — Ahşap Kama / Demir Vidalı Dikme kur!"
                                : (node.ElementKind == PlanElementKind.FormworkPanel
                                    ? $"HAZIR HEDEF [Betonarme]: Tabliye Kalıbı ({lenM:F2}m) — Kalıp Tahtası kapat!"
                                    : (node.ElementKind == PlanElementKind.RebarCage
                                        ? $"HAZIR HEDEF [Betonarme]: Tabliye Hasır Donatısı ({lenM:F2}m) — Çelik Donatı Demeti ser!"
                                        : $"HAZIR HEDEF [Betonarme]: Betonarme Tabliye Döşemesi ({lenM:F2}m) — Taze Beton dök, Demir Şişleme Çubuğu / Ahşap Kalıp Tokmağı ile sıkıştır!"))),
                    DagLayer.L4a_RidgeAndRafter =>
                        $"HAZIR HEDEF [Betonarme]: Teras Parapet / Çatı Kirişi ({lenM:F2}m) — Kalıp & Donatı ile Taze Beton dök!",
                    DagLayer.L4b_RoofPlank =>
                        $"HAZIR HEDEF [Betonarme]: Teras Kaplaması & Yalıtım ({lenM:F2}m) — teras tabliyesini tamamla!",
                    DagLayer.L4c_RidgeCap =>
                        $"HAZIR HEDEF [Betonarme]: Teras Bitişi & Dış Sıva ({lenM:F2}m) — Mala + Sönmüş Kireç Sıva uygula!",
                    _ => "HAZIR HEDEF [Betonarme]: Parlayan betonarme/tuğla elemanını tamamla!"
                };
            }

            if (school == BuildingSchoolPlanKind.StoneMasonry)
            {
                return node.Layer switch
                {
                    DagLayer.L0_FoundationPit =>
                        "HAZIR HEDEF [Taş Yığma]: Kürekle sürekli taş temel hendeğini >= 0.45m kaz!",
                    DagLayer.L1_Post =>
                        $"HAZIR HEDEF [Taş Yığma]: Sürekli Taş Temel / Köşe Kesme Taş Payanda ({lenM:F2}m) — Kesme Taş Blok + Harç Kovası ile ör!",
                    DagLayer.L2a_WallLog =>
                        node.ElementKind == PlanElementKind.ArchCenteringFrame
                            ? $"HAZIR HEDEF [Taş Yığma]: Ahşap Kemer Kalıbı ({lenM:F2}m) — kemer açıklığına Ahşap Kemer Kalıbı yerleştir!"
                            : ((node.ElementKind == PlanElementKind.ArchVoussoirStone || node.ElementKind == PlanElementKind.ArchKeystone)
                                ? $"HAZIR HEDEF [Taş Yığma]: Kemer Kama / Kilit Taşı ({lenM:F2}m) — Ahşap Kemer Kalıbı üzerine Kesme Taş + Harç ile kilitle!"
                                : $"HAZIR HEDEF [Taş Yığma]: Tuğla / Kesme Taş Duvar ({lenM:F2}m) — Harç Kovası + Mala ile şaşırtmalı ör!"),
                    DagLayer.L2b_FloorBeamOrPlate =>
                        $"HAZIR HEDEF [Taş Yığma]: Ahşap Hatıl & Döşeme Kirişi ({lenM:F2}m) — taş duvar üstüne hatıl kirişi oturt!",
                    DagLayer.L3_FloorDeckOrStair =>
                        node.ElementKind == PlanElementKind.VerticalLadderHatch
                            ? $"HAZIR HEDEF [Taş Yığma]: Kat Çıkış Merdiveni ({lenM:F2}m) — basamakları kiriş boşluğuna monte et!"
                            : $"HAZIR HEDEF [Taş Yığma]: Ahşap Döşeme Kalası ({lenM:F2}m) — hatıl kirişleri üzerine döşeme tahtası çivile!",
                    DagLayer.L4a_RidgeAndRafter =>
                        $"HAZIR HEDEF [Taş Yığma]: Çatı Merteği & Mahya ({lenM:F2}m) — taş duvar üstüne mertekleri oturt!",
                    DagLayer.L4b_RoofPlank =>
                        $"HAZIR HEDEF [Taş Yığma]: Kiremit Çatı Kaplaması ({lenM:F2}m) — mertekler üzerine Çatı Kiremidi döşe!",
                    DagLayer.L4c_RidgeCap =>
                        $"HAZIR HEDEF [Taş Yığma]: Mahya Kiremidi ({lenM:F2}m) — tepe birleşimini harçla kapat!",
                    _ => "HAZIR HEDEF [Taş Yığma]: Parlayan taş/tuğla elemanını ör!"
                };
            }

            return node.Layer switch
            {
                DagLayer.L0_FoundationPit =>
                    "HAZIR HEDEF: Kürekle parlayan altın halkanın içini >= 0.45m kaz!",
                DagLayer.L1_Post =>
                    school == BuildingSchoolPlanKind.LogCabinNotched
                        ? $"HAZIR HEDEF [Çantı]: Kazılı temel yatağına {lenM:F2}m Köşe/Taban Kütüğü oturt!"
                        : $"HAZIR HEDEF: Kazılı çukura {lenM:F2}m Ana Direk dik ([E] kilitle)!",
                DagLayer.L2a_WallLog =>
                    school == BuildingSchoolPlanKind.LogCabinNotched && node.NeedsPostGrooveOrMortise
                        ? $"HAZIR HEDEF: Çantı Duvar Kütüğü ({lenM:F2}m) — [2] Balta ile uçlarına boğaz/kertik oyup duvar hattına oturt!"
                        : $"HAZIR HEDEF: Duvar Kütüğü ({lenM:F2}m) — dikili iki direk arasına sür!",
                DagLayer.L2b_FloorBeamOrPlate =>
                    $"HAZIR HEDEF: Kat Kirişi / Üst Yastık ({lenM:F2}m) — [2] Balta ile zıvana açıp oturt!",
                DagLayer.L3_FloorDeckOrStair =>
                    node.ElementKind == PlanElementKind.VerticalLadderHatch
                        ? $"HAZIR HEDEF: Dik Tırmanma Merdiveni ({lenM:F2}m) — [Kalas/Basamak] alıp merdiven çıtalarına çivile!"
                        : (node.PrimaryTool == DagRequiredTool.TimberLog
                            ? $"HAZIR HEDEF: Merdiven Taşıyıcı / Dik Çıta ({lenM:F2}m) — [Kütük/Sırık] yerleştir!"
                            : $"HAZIR HEDEF: Döşeme Kalası ({lenM:F2}m × {CanonicalCarpentrySpec.PlankWidthM:F2}m) — kalas alıp kirişlere çivile!"),
                DagLayer.L4a_RidgeAndRafter =>
                    $"HAZIR HEDEF: Mahya / Mertek ({lenM:F2}m) — kütüğü çatı eksenine oturt!",
                DagLayer.L4b_RoofPlank =>
                    $"HAZIR HEDEF: Çatı Tahtası ({lenM:F2}m × {CanonicalCarpentrySpec.PlankWidthM:F2}m) — iki mertek arasına çivile!",
                DagLayer.L4c_RidgeCap =>
                    $"HAZIR HEDEF: Mahya Kapağı ({lenM:F2}m × {CanonicalCarpentrySpec.RidgeCapWidthM:F2}m) — tepe birleşimini kapat!",
                _ => "Parlayan hazır hedefi inşa et!"
            };
        }

        public static string BuildSchoolAwareLegacyStepHint(
            BuildingSchoolPlanKind school,
            bool isSteelFrameVariant,
            BlueprintPieceKind stepKind,
            float stepLengthM)
        {
            if (school == BuildingSchoolPlanKind.ReinforcedConcrete)
            {
                if (isSteelFrameVariant)
                {
                    return stepKind switch
                    {
                        BlueprintPieceKind.Post =>
                            $"SIRADAKİ ADIM [Çelik İskelet]: Pabuç çukuruna ({stepLengthM:F1}m) Çelik Ankraj Saplama Seti & Çelik H-Profil Kolon kur!",
                        BlueprintPieceKind.FloorBeam =>
                            $"SIRADAKİ ADIM [Çelik İskelet]: Çelik Kiriş & Çapraz Gergi ({stepLengthM:F2}m) — Demirci Lokma Anahtarı & Kama Pimi ile cıvatala!",
                        BlueprintPieceKind.RidgeOrTieBeam =>
                            $"SIRADAKİ ADIM [Çelik İskelet]: Çelik Çatı Makası ({stepLengthM:F2}m) — Demirci Lokma Anahtarı & Kama Pimi ile kilitle!",
                        BlueprintPieceKind.WallLog =>
                            $"SIRADAKİ ADIM [Çelik İskelet]: Cephe Tuğla / Cam Dolgu ({stepLengthM:F2}m) — Pişmiş Tuğla + Harç veya Cam Panel yerleştir!",
                        BlueprintPieceKind.FloorDeck =>
                            "SIRADAKİ ADIM [Çelik İskelet]: Çelik kirişlerin üstüne Trapez Sac Tabliye döşe!",
                        BlueprintPieceKind.RoofSlope =>
                            "SIRADAKİ ADIM [Çelik İskelet]: Çatı makaslarına Oluklu Trapez Çatı Sacı bağla!",
                        _ => "SIRADAKİ ADIM [Çelik İskelet]: Parlayan çelik/cephe elemanını inşa et!"
                    };
                }

                return stepKind switch
                {
                    BlueprintPieceKind.Post =>
                        $"SIRADAKİ ADIM [Betonarme]: Temel/Radye üzerine ({stepLengthM:F1}m) Kolon Kalıbı + Çelik Donatı kurup Taze Beton dök ve Demir Şişleme Çubuğu ile sıkıştır!",
                    BlueprintPieceKind.FloorBeam =>
                        $"SIRADAKİ ADIM [Betonarme]: Kat Kirişi & Tabliye Kalıbı ({stepLengthM:F2}m) — Kalıp + Donatı kurup Taze Beton dök ve Ahşap Kalıp Tokmağı ile sıkıştır!",
                    BlueprintPieceKind.RidgeOrTieBeam =>
                        $"SIRADAKİ ADIM [Betonarme]: Çatı Kirişi / Teras Parapeti ({stepLengthM:F2}m) — Kalıp + Donatı + Taze Beton dök!",
                    BlueprintPieceKind.WallLog =>
                        $"SIRADAKİ ADIM [Betonarme]: Tuğla Dolgu Duvar ({stepLengthM:F2}m) — Mala + Harç Kovası ile Pişmiş Tuğla ör!",
                    BlueprintPieceKind.FloorDeck =>
                        "SIRADAKİ ADIM [Betonarme]: Tabliye Kalıbı + Donatı üzerine Taze Beton döküp Demir Şişleme Çubuğu ile sıkıştır!",
                    BlueprintPieceKind.RoofSlope =>
                        "SIRADAKİ ADIM [Betonarme]: Teras Tabliyesi, Yalıtım ve Dış Sıva (Mala + Kireç Sıva) katmanını tamamla!",
                    _ => "SIRADAKİ ADIM [Betonarme]: Parlayan betonarme elemanını tamamla!"
                };
            }

            if (school == BuildingSchoolPlanKind.StoneMasonry)
            {
                return stepKind switch
                {
                    BlueprintPieceKind.Post =>
                        $"SIRADAKİ ADIM [Taş Yığma]: Sürekli taş temele ({stepLengthM:F1}m) Kesme Taş Blok / Köşe Payanda ör!",
                    BlueprintPieceKind.FloorBeam =>
                        $"SIRADAKİ ADIM [Taş Yığma]: Ahşap Hatıl & Döşeme Kirişi ({stepLengthM:F2}m) — taş duvar üstüne oturt!",
                    BlueprintPieceKind.RidgeOrTieBeam =>
                        $"SIRADAKİ ADIM [Taş Yığma]: Çatı Mahya / Mertek ({stepLengthM:F2}m) — taş duvar üstüne kur!",
                    BlueprintPieceKind.WallLog =>
                        $"SIRADAKİ ADIM [Taş Yığma]: Tuğla / Taş Duvar ({stepLengthM:F2}m) — Harç Kovası + Mala ile ör (kemerlerde Ahşap Kemer Kalıbı kullan)!",
                    BlueprintPieceKind.FloorDeck =>
                        "SIRADAKİ ADIM [Taş Yığma]: Hatıl kirişleri üzerine ahşap döşeme kalası çivile!",
                    BlueprintPieceKind.RoofSlope =>
                        "SIRADAKİ ADIM [Taş Yığma]: Mertekler üzerine Çatı Kiremidi döşe!",
                    _ => "SIRADAKİ ADIM [Taş Yığma]: Parlayan taş/tuğla elemanını ör!"
                };
            }

            return stepKind switch
            {
                BlueprintPieceKind.Post =>
                    school == BuildingSchoolPlanKind.LogCabinNotched
                        ? $"SIRADAKİ ADIM [Çantı]: Parlayan köşeye {stepLengthM:F1}m Taban / Çantı Kütüğü yerleştir!"
                        : $"SIRADAKİ ADIM: Parlayan noktaya {stepLengthM:F1}m Ana Direk dik ([Sol Tık] kaz -> [E] dik)!",
                BlueprintPieceKind.FloorBeam =>
                    $"SIRADAKİ ADIM: Parlayan yan kirişe ({stepLengthM:F2}m) iki direğin üstünden [2] Balta ile Zıvana/Oluk açıp kütüğü koy!",
                BlueprintPieceKind.RidgeOrTieBeam =>
                    $"SIRADAKİ ADIM: Orta Tepe (Mahya) Kirişi ({stepLengthM:F2}m) — uzun direklerin tepesine paralel oturt!",
                BlueprintPieceKind.WallLog =>
                    school == BuildingSchoolPlanKind.LogCabinNotched
                        ? $"SIRADAKİ ADIM [Çantı]: Çantı Duvar Kütüğü ({stepLengthM:F2}m) — [2] Balta ile boğaz kertip duvar hattına bindir!"
                        : $"SIRADAKİ ADIM: Duvar Kütüğü ({stepLengthM:F2}m) — parlayan yerdeki kütüğü al/kes ve araya sür!",
                BlueprintPieceKind.FloorDeck =>
                    "SIRADAKİ ADIM: [6] Kalas ile kirişlerin üstüne basıp kat döşemesi at!",
                BlueprintPieceKind.RoofSlope =>
                    "SIRADAKİ ADIM: Kalas alıp parlayan eğimli yamaca Sol Tık yap!",
                _ => "Parlayan hedef noktayı inşa et!"
            };
        }

        public BlueprintPlanSummary DrawGableRoofBetween(
            Vector3 cornerA, Vector3 cornerB, int storyIndex,
            Dictionary<(int cx, int cz), uint[]>? worldChunks)
        {
            _activeStoryIndex = Mathf.Clamp(storyIndex, 0, ModularBuildingPlanGraph.MaxStories - 1);
            Vector3 a = new Vector3(cornerA.x, SampleGroundY(cornerA.x, cornerA.z, cornerA.y, worldChunks), cornerA.z);
            Vector3 b = new Vector3(cornerB.x, SampleGroundY(cornerB.x, cornerB.z, a.y, worldChunks), cornerB.z);
            _previewItems.Clear();
            BuildDragPreviewItems(BlueprintDrawTool.GableRoofArea, a, b, _activeStoryIndex, worldChunks, _previewItems);
            CommitPreviewBatch(_previewItems);
            return LastSummary;
        }

        public BlueprintPlanSummary DrawHipRoofBetween(
            Vector3 cornerA, Vector3 cornerB, int storyIndex,
            Dictionary<(int cx, int cz), uint[]>? worldChunks)
        {
            _activeStoryIndex = Mathf.Clamp(storyIndex, 0, ModularBuildingPlanGraph.MaxStories - 1);
            Vector3 a = new Vector3(cornerA.x, SampleGroundY(cornerA.x, cornerA.z, cornerA.y, worldChunks), cornerA.z);
            Vector3 b = new Vector3(cornerB.x, SampleGroundY(cornerB.x, cornerB.z, a.y, worldChunks), cornerB.z);
            _previewItems.Clear();
            BuildDragPreviewItems(BlueprintDrawTool.HipRoofArea, a, b, _activeStoryIndex, worldChunks, _previewItems);
            CommitPreviewBatch(_previewItems);
            return LastSummary;
        }

        public bool TryCarveOpeningInWallBay(int wallBayId, bool isWindow, out string feedback)
        {
            feedback = string.Empty;
            var bayLogs = new List<int>(8);
            for (int i = 0; i < _nodes.Count; i++)
            {
                if (_nodes[i].WallBayId == wallBayId && _nodes[i].Spec.Kind == BlueprintPieceKind.WallLog)
                    bayLogs.Add(i);
            }
            if (bayLogs.Count == 0) return false;

            bayLogs.Sort((a, b) => _nodes[a].Spec.Position.Y.CompareTo(_nodes[b].Spec.Position.Y));
            Vector3 bayCenter = ToUnity(_nodes[bayLogs[0]].Spec.Position);
            Quaternion bayRot = ToUnity(_nodes[bayLogs[0]].Spec.Rotation);
            float baySpan = _nodes[bayLogs[0]].Spec.LengthM;
            float baseLogY = bayCenter.y - 0.32f;

            var toRemove = new List<int>(4);
            for (int k = 0; k < bayLogs.Count; k++)
            {
                bool cutThis = isWindow
                    ? (k == 1 || k == 2) // Pencere: alt sira (0) ve ust lento (3) kalir, orta 2 sira acilir!
                    : (k <= 2);          // Kapi: alt 3 sira acilir, ust lento (3) kalir!
                if (cutThis) toRemove.Add(bayLogs[k]);
            }
            toRemove.Sort((a, b) => b.CompareTo(a));
            if (toRemove.Count > 0)
            {
                PushUndoSnapshot();
                for (int r = 0; r < toRemove.Count; r++)
                {
                    int idx = toRemove[r];
                    _nodes.RemoveAt(idx);
                }
                SpawnPermanentOpeningMarker(wallBayId, new Vector3(bayCenter.x, baseLogY, bayCenter.z), bayRot, baySpan, isWindow);
                ReanalyzeAllPlacedNodes();
                _hologramDirty = true;
                feedback = isWindow
                    ? $"🪟 Duvar Bölümü #{wallBayId} içine 3B PENCERE BOŞLUĞU açıldı!"
                    : $"🚪 Duvar Bölümü #{wallBayId} içine 3B KAPI BOŞLUĞU açıldı!";
                return true;
            }
            return false;
        }

        public bool TryFindNearestUnbuiltPost(Vector3 worldPos, float maxDist, out Vector3 postBasePos, out float distM)
        {
            postBasePos = Vector3.zero;
            distM = float.MaxValue;

            // DAG aktifken eldeki alete gore yalnizca ReadyToDig cukuru veya ReadyToBuild diregi dondur!
            if (DependencyDag.NodeCount > 0)
            {
                if (_hasObservedHeldTool && _lastObservedHeldTool == DagRequiredTool.Shovel)
                {
                    if (TryFindBestReadyDigPit(worldPos, Vector3.zero, maxDist, out _, out postBasePos, out _))
                    {
                        distM = Vector2.Distance(new Vector2(worldPos.x, worldPos.z), new Vector2(postBasePos.x, postBasePos.z));
                        return true;
                    }
                    return false;
                }

                if (TryFindBestReadyPost(worldPos, maxDist, out postBasePos, out _, out _))
                {
                    distM = Vector2.Distance(new Vector2(worldPos.x, worldPos.z), new Vector2(postBasePos.x, postBasePos.z));
                    return true;
                }

                if ((!_hasObservedHeldTool || _lastObservedHeldTool != DagRequiredTool.TimberLog) &&
                    TryFindBestReadyDigPit(worldPos, Vector3.zero, maxDist, out _, out postBasePos, out _))
                {
                    distM = Vector2.Distance(new Vector2(worldPos.x, worldPos.z), new Vector2(postBasePos.x, postBasePos.z));
                    return true;
                }
                return false;
            }

            return TryFindNearestUnbuiltPostLegacy(worldPos, maxDist, out postBasePos, out distM);
        }

        private bool TryFindNearestUnbuiltPostLegacy(Vector3 worldPos, float maxDist, out Vector3 postBasePos, out float distM)
        {
            postBasePos = Vector3.zero;
            distM = float.MaxValue;
            for (int i = 0; i < _nodes.Count; i++)
            {
                var nd = _nodes[i].Spec;
                if (nd.Kind != BlueprintPieceKind.Post || !nd.IsGrounded || nd.IsBuilt) continue;
                Vector3 b = new Vector3(nd.Position.X, nd.Position.Y - nd.LengthM * 0.5f + nd.PlannedEmbedDepthM, nd.Position.Z);
                float d = Vector2.Distance(new Vector2(worldPos.x, worldPos.z), new Vector2(b.x, b.z));
                if (d <= maxDist && d < distM)
                {
                    distM = d;
                    postBasePos = b;
                }
            }
            return distM <= maxDist;
        }

        public bool TryFindOpeningCoveringBay(
            Vector3 worldPos,
            float toleranceXZ,
            out bool isWindow,
            out Vector3 bayBase,
            out float clearMinY,
            out float clearMaxY,
            out float bayYawDeg,
            out float baySpan)
        {
            isWindow = false;
            bayBase = Vector3.zero;
            clearMinY = 0f;
            clearMaxY = 0f;
            bayYawDeg = 0f;
            baySpan = 2.6f;

            float bestDist = toleranceXZ;
            int bestIdx = -1;
            Vector2 p2 = new Vector2(worldPos.x, worldPos.z);

            for (int i = 0; i < _openingMarkers.Count; i++)
            {
                var om = _openingMarkers[i];
                if (Mathf.Abs(worldPos.y - (om.BayBase.y + 1.1f)) > 2.2f) continue;
                float d = Vector2.Distance(p2, new Vector2(om.BayBase.x, om.BayBase.z));
                if (d <= bestDist)
                {
                    bestDist = d;
                    bestIdx = i;
                }
            }
            if (bestIdx < 0) return false;

            var chosen = _openingMarkers[bestIdx];
            isWindow = chosen.IsWindow;
            bayBase = chosen.BayBase;
            clearMinY = chosen.IsWindow ? (chosen.BayBase.y + 0.68f) : (chosen.BayBase.y - 0.15f);
            clearMaxY = chosen.IsWindow ? (chosen.BayBase.y + 1.82f) : (chosen.BayBase.y + 2.02f);
            baySpan = chosen.BaySpan;

            Vector3 dir = chosen.BayRot * Vector3.up;
            dir.y = 0f;
            if (dir.sqrMagnitude < 1e-4f) dir = Vector3.forward;
            dir.Normalize();
            bayYawDeg = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
            return true;
        }

        public void DrawBlueprintStabilityHud(ArchitectSiteCameraController? architectCam = null, UnityEngine.Camera? cam = null)
        {
            DrawParametricArchitectHud(architectCam, cam);

            // Izometrik / Mimar Modunda eski sag-taraf WallLine HUD'unu TAMAMEN gizle!
            if (IsDrawingModeActive || (architectCam != null && architectCam.IsOverheadActive))
            {
                return;
            }

            if (_nodes.Count == 0) return;
            if (LastSummary.TotalPieces > 0 && LastSummary.BuiltPieces >= LastSummary.TotalPieces)
            {
                return;
            }
            if (DependencyDag.NodeCount > 0 &&
                DependencyDag.ReadyDigCount == 0 &&
                DependencyDag.ReadyBuildCount == 0 &&
                DependencyDag.LockedCount == 0)
            {
                return;
            }

            Vector2 guiMouse = Event.current != null
                ? Event.current.mousePosition
                : new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y);

            float w = _fpsHudHasBomLine ? 560f : 480f;
            float h = _fpsHudHasBomLine ? 156f : 108f;
            float x = Screen.width - w - 16f;
            float y = 156f;
            Rect boxRect = new Rect(x, y, w, h);
            if (boxRect.Contains(guiMouse))
            {
                IsPointerOverPlannerUi = true;
                if (Event.current != null && Event.current.type == EventType.MouseDown)
                {
                    ConsumedClickThisFrame = true;
                }
            }

            var sum = LastSummary;
            int readyDig = DependencyDag.ReadyDigCount;
            int readyBuild = DependencyDag.ReadyBuildCount;
            if (_fpsHudCachedNodeCount != _nodes.Count ||
                _fpsHudCachedBuilt != sum.BuiltPieces ||
                _fpsHudCachedStability != sum.OverallStabilityPct ||
                _fpsHudCachedCollapse != sum.CollapseCount ||
                _fpsHudCachedReadyDig != readyDig ||
                _fpsHudCachedReadyBuild != readyBuild)
            {
                _fpsHudCachedNodeCount = _nodes.Count;
                _fpsHudCachedBuilt = sum.BuiltPieces;
                _fpsHudCachedStability = sum.OverallStabilityPct;
                _fpsHudCachedCollapse = sum.CollapseCount;
                _fpsHudCachedReadyDig = readyDig;
                _fpsHudCachedReadyBuild = readyBuild;

                _fpsHudSb.Clear();
                if (sum.WillStand)
                {
                    if (sum.WarningCount > 0)
                        _fpsHudSb.Append("PLAN AYAKTA (%").Append(sum.OverallStabilityPct).Append(") — ").Append(sum.WarningCount).Append(" Uyarı");
                    else
                        _fpsHudSb.Append("PLAN SAĞLAM (%").Append(sum.OverallStabilityPct).Append(')');
                }
                else
                {
                    _fpsHudSb.Append("PLAN RİSKLİ (").Append(sum.CollapseCount).Append(" Kritik | %").Append(sum.OverallStabilityPct).Append(')');
                }
                _fpsHudStatusContent.text = _fpsHudSb.ToString();

                _fpsHudSb.Clear();
                if (DependencyDag.NodeCount > 0)
                {
                    _fpsHudSb.Append("Hazır Çukur: ").Append(readyDig)
                        .Append("  |  Hazır Parça: ").Append(readyBuild)
                        .Append("  |  Kilitli: ").Append(DependencyDag.LockedCount);
                }
                else
                {
                    _fpsHudSb.Append(TimberBlueprintStructuralAnalyzer.GetReasonTextTurkish(sum.PrimaryFailure));
                }
                if (_hasAutoHouseFireplaceCorner) _fpsHudSb.Append(" | Şömine Hazır");
                _fpsHudDiagContent.text = _fpsHudSb.ToString();

                int posts = 0, walls = 0, beams = 0, decks = 0, roofs = 0;
                for (int i = 0; i < _nodes.Count; i++)
                {
                    switch (_nodes[i].Spec.Kind)
                    {
                        case BlueprintPieceKind.Post: posts++; break;
                        case BlueprintPieceKind.WallLog: walls++; break;
                        case BlueprintPieceKind.FloorBeam:
                        case BlueprintPieceKind.RidgeOrTieBeam: beams++; break;
                        case BlueprintPieceKind.FloorDeck: decks++; break;
                        case BlueprintPieceKind.RoofSlope: roofs++; break;
                    }
                }
                _fpsHudSb.Clear();
                _fpsHudSb.Append("İnşa: ").Append(sum.BuiltPieces).Append('/').Append(sum.TotalPieces)
                    .Append(" | Direk:").Append(posts)
                    .Append(" Duvar:").Append(walls)
                    .Append(" Kiriş:").Append(beams)
                    .Append(" Döş:").Append(decks)
                    .Append(" Çatı:").Append(roofs);
                _fpsHudCountsContent.text = _fpsHudSb.ToString();
            }

            GUI.Box(boxRect, GUIContent.none);
            GUI.Label(new Rect(x + 10f, y + 8f, w - 20f, 22f), _fpsHudStatusContent);
            GUI.Label(new Rect(x + 10f, y + 30f, w - 20f, 22f), _fpsHudDiagContent);
            GUI.Label(new Rect(x + 10f, y + 54f, w - 20f, 22f), _fpsHudCountsContent);
            GUI.Label(new Rect(x + 10f, y + 76f, w - 135f, 22f), _fpsHudLegendContent);
            if (_fpsHudHasBomLine)
            {
                Color prevColor = GUI.color;
                if (_fpsHudBomLowStock)
                {
                    GUI.color = new Color(1.0f, 0.72f, 0.32f, 1.0f);
                }
                GUI.Label(new Rect(x + 10f, y + 100f, w - 20f, 46f), _fpsHudBomContent);
                GUI.color = prevColor;
            }
            if (StratocraftDualInput.DualGuiButton(new Rect(x + w - 122f, y + 74f, 112f, 22f), _fpsHudClearContent))
            {
                ConsumedClickThisFrame = true;
                ClearAllNodes(keepUndoHistory: false);
            }
        }

        /// <summary>
        /// Faz R5.3: Aktif planin henuz insa edilmemis parcalarini ve 12 m yaricaptaki santiye malzeme
        /// yiginlarini <see cref="SiteBomTracker"/> icine besler; degisiklik yoksa 0 B GC yapar.
        /// </summary>
        public bool RefreshSiteBomNow(Vector3 fallbackOrigin)
        {
            if (_nodes.Count == 0)
            {
                if (SiteBomTracker.HasActivePlan)
                {
                    SiteBomTracker.Clear();
                }
                _fpsHudHasBomLine = false;
                _fpsHudBomLowStock = false;
                _fpsHudBomContent.text = string.Empty;
                return false;
            }

            SiteBomCounts required = ComputeRemainingRequiredBomCounts();
            Vector3 bomOrigin = ResolvePlanBomCenter(fallbackOrigin);

            bool changed;
            if (SiteRigControllerRef != null)
            {
                bool reqChanged = SiteBomTracker.SetRequired(in required);
                bool stockChanged = SiteRigControllerRef.RefreshSiteBomFromNearbyPiles(
                    bomOrigin,
                    SiteBomTrackerBuffer.MaxBomRadiusM,
                    SiteBomTracker,
                    includeScaffoldMiniPallets: true);
                changed = reqChanged || stockChanged;
            }
            else
            {
                SiteBomCounts emptyAvail = default;
                changed = SiteBomTracker.RecomputeBom(in required, in emptyAvail);
            }
            if (changed || !_fpsHudHasBomLine)
            {
                string compact = SiteBomTracker.BuildCompactBomHudLine();
                _fpsHudBomLowStock = SiteBomTracker.LowStockMask != 0u;
                if (string.IsNullOrEmpty(compact))
                {
                    _fpsHudHasBomLine = false;
                    _fpsHudBomContent.text = string.Empty;
                }
                else
                {
                    _fpsHudHasBomLine = true;
                    if (_fpsHudBomLowStock)
                    {
                        _fpsHudSb.Clear();
                        _fpsHudSb.Append("⚠ DÜŞÜK STOK (< %20) | ").Append(compact);
                        _fpsHudBomContent.text = _fpsHudSb.ToString();
                    }
                    else
                    {
                        _fpsHudBomContent.text = compact;
                    }
                }
            }
            return changed;
        }

        private Vector3 ResolvePlanBomCenter(Vector3 fallbackOrigin)
        {
            if (_nodes.Count == 0) return fallbackOrigin;
            float sx = 0f, sy = 0f, sz = 0f;
            int cnt = _nodes.Count;
            for (int i = 0; i < cnt; i++)
            {
                SysVec3 p = _nodes[i].Spec.Position;
                sx += p.X;
                sy += p.Y;
                sz += p.Z;
            }
            float inv = 1.0f / cnt;
            return new Vector3(sx * inv, sy * inv, sz * inv);
        }

        private SiteBomCounts ComputeRemainingRequiredBomCounts()
        {
            SiteBomCounts req = default;
            BuildingSchoolPlanKind school = ModularPlanGraph.School;
            bool isSteel = ModularPlanGraph.IsSteelFrameVariant;
            bool hasDag = DependencyDag.NodeCount > 0;

            for (int i = 0; i < _nodes.Count; i++)
            {
                PlacedBlueprintNode nd = _nodes[i];
                if (nd.Spec.IsBuilt) continue;

                if (hasDag)
                {
                    switch (nd.ElementKind)
                    {
                        case PlanElementKind.Post:
                            if (school == BuildingSchoolPlanKind.ReinforcedConcrete && isSteel)
                            {
                                req.SteelHColumns++;
                            }
                            else if (school == BuildingSchoolPlanKind.ReinforcedConcrete)
                            {
                                req.ConcreteBuckets += 2;
                                req.Formwork += 2;
                                req.Rebar++;
                            }
                            else if (school == BuildingSchoolPlanKind.StoneMasonry)
                            {
                                req.Ashlar += 4;
                                req.MortarBuckets++;
                            }
                            else
                            {
                                req.Logs++;
                            }
                            break;
                        case PlanElementKind.WallLog:
                            if (school == BuildingSchoolPlanKind.StoneMasonry)
                            {
                                req.Bricks += 6;
                                req.MortarBuckets++;
                            }
                            else
                            {
                                req.Logs++;
                            }
                            break;
                        case PlanElementKind.FloorBeam:
                        case PlanElementKind.RidgeOrTieBeam:
                            req.Logs++;
                            break;
                        case PlanElementKind.FloorPlank:
                        case PlanElementKind.Rafter:
                        case PlanElementKind.RoofSheathing:
                        case PlanElementKind.VerticalLadderHatch:
                            req.Planks++;
                            break;
                        case PlanElementKind.MasonryWallBlock:
                            req.Bricks += 6;
                            req.MortarBuckets++;
                            break;
                        case PlanElementKind.MasonryPier:
                        case PlanElementKind.ArchVoussoirStone:
                        case PlanElementKind.ArchKeystone:
                            req.Ashlar += 4;
                            req.MortarBuckets++;
                            break;
                        case PlanElementKind.ArchCenteringFrame:
                        case PlanElementKind.FormworkPanel:
                        case PlanElementKind.ShoringProp:
                            req.Formwork++;
                            break;
                        case PlanElementKind.RebarCage:
                            req.Rebar++;
                            break;
                        case PlanElementKind.ConcreteFoundationSlab:
                        case PlanElementKind.ConcreteColumn:
                        case PlanElementKind.ConcreteSlabDeck:
                            req.ConcreteBuckets += 2;
                            req.CementBags++;
                            break;
                        case PlanElementKind.SteelHColumn:
                            req.SteelHColumns++;
                            break;
                        case PlanElementKind.SteelXBrace:
                            req.SteelXBraces++;
                            break;
                    }
                }
                else
                {
                    switch (nd.Spec.Kind)
                    {
                        case BlueprintPieceKind.Post:
                        case BlueprintPieceKind.WallLog:
                        case BlueprintPieceKind.FloorBeam:
                        case BlueprintPieceKind.RidgeOrTieBeam:
                            req.Logs++;
                            break;
                        case BlueprintPieceKind.FloorDeck:
                        case BlueprintPieceKind.RoofSlope:
                            req.Planks++;
                            break;
                    }
                }
            }

            return req;
        }

        private string GetCachedShovelPitHint(int mode, float distM)
        {
            int pitDistTenths = Mathf.Max(0, Mathf.RoundToInt(distM * 10f));
            if (_cachedShovelHintMode != mode || _cachedShovelHintDistTenths != pitDistTenths)
            {
                _cachedShovelHintMode = mode;
                _cachedShovelHintDistTenths = pitDistTenths;
                int whole = pitDistTenths / 10;
                int frac = pitDistTenths % 10;
                _fpsHudSb.Clear();
                if (mode == 0)
                {
                    _fpsHudSb.Append("TEMEL ÇUKURU (").Append(whole).Append('.').Append(frac)
                        .Append("m yakında) — [Sol Tık] ile altın halkanın içini >= 0.45m kaz!");
                }
                else
                {
                    string pitTitle = ModularPlanGraph.School switch
                    {
                        BuildingSchoolPlanKind.ReinforcedConcrete => ModularPlanGraph.IsSteelFrameVariant
                            ? "PABUÇ TEMEL ÇUKURU ("
                            : "TEMEL / KOLON ÇUKURU (",
                        BuildingSchoolPlanKind.StoneMasonry => "TAŞ TEMEL HENDEĞİ (",
                        _ => "PLANLI DİREK ÇUKURU ("
                    };
                    _fpsHudSb.Append(pitTitle).Append(whole).Append('.').Append(frac)
                        .Append("m yakında) — [Sol Tık] ile altın halkanın içini kaz!");
                }
                _cachedShovelHintText = _fpsHudSb.ToString();
            }
            return _cachedShovelHintText;
        }

        private Vector3 ComputeSnappedEndPoint(
            Vector3 anchor, Vector3 rawAim, bool ctrlHeld,
            out bool snappedToExistingCorner, out bool alignedWithOtherCorner)
        {
            snappedToExistingCorner = false;
            alignedWithOtherCorner = false;

            if (TrySnapToAnyBlueprintAnchor(rawAim, 1.05f, out Vector3 existingCorner, out _, out _) &&
                Vector2.Distance(new Vector2(anchor.x, anchor.z), new Vector2(existingCorner.x, existingCorner.z)) >= 1.0f)
            {
                snappedToExistingCorner = true;
                return existingCorner;
            }

            Vector2 a2 = new Vector2(anchor.x, anchor.z);
            Vector2 b2 = new Vector2(rawAim.x, rawAim.z);
            Vector2 delta = b2 - a2;
            if (delta.magnitude < 0.25f) return rawAim;

            if (!ctrlHeld) return rawAim;

            float refRad = (_hasRefAxis ? _refAxisYawDeg : _manualYawDeg) * Mathf.Deg2Rad;
            Vector2 axisF = new Vector2(Mathf.Sin(refRad), Mathf.Cos(refRad));
            Vector2 axisR = new Vector2(axisF.y, -axisF.x);

            float projF = Vector2.Dot(delta, axisF);
            float projR = Vector2.Dot(delta, axisR);

            if (_tool == BlueprintDrawTool.WallLine)
            {
                Vector2 lockDir = Mathf.Abs(projF) >= Mathf.Abs(projR)
                    ? (projF >= 0f ? axisF : -axisF)
                    : (projR >= 0f ? axisR : -axisR);
                float lockLen = Mathf.Max(1.0f, Mathf.Round(Mathf.Max(Mathf.Abs(projF), Mathf.Abs(projR)) * 5f) / 5f);

                for (int i = 0; i < _nodes.Count; i++)
                {
                    if (_nodes[i].Spec.Kind != BlueprintPieceKind.Post) continue;
                    Vector2 p2 = new Vector2(_nodes[i].Spec.Position.X, _nodes[i].Spec.Position.Z);
                    if (Vector2.Distance(p2, a2) < 0.5f) continue;
                    float pProj = Vector2.Dot(p2 - a2, lockDir);
                    if (pProj >= 1.2f && Mathf.Abs(pProj - lockLen) <= 0.75f)
                    {
                        lockLen = pProj;
                        alignedWithOtherCorner = true;
                        break;
                    }
                }
                Vector2 res2 = a2 + lockDir * lockLen;
                return new Vector3(res2.x, rawAim.y, res2.y);
            }
            else
            {
                float snappedF = Mathf.Sign(projF == 0f ? 1f : projF) * Mathf.Max(1.6f, Mathf.Round(Mathf.Abs(projF) * 5f) / 5f);
                float snappedR = Mathf.Sign(projR == 0f ? 1f : projR) * Mathf.Max(1.6f, Mathf.Round(Mathf.Abs(projR) * 5f) / 5f);
                Vector2 res2 = a2 + axisF * snappedF + axisR * snappedR;
                return new Vector3(res2.x, rawAim.y, res2.y);
            }
        }

        private void BuildDragPreviewItems(
            BlueprintDrawTool tool, Vector3 a, Vector3 b, int storyIndex,
            Dictionary<(int cx, int cz), uint[]>? worldChunks, List<PreviewNodeItem> dst)
        {
            dst.Clear();
            Vector2 a2 = new Vector2(a.x, a.z);
            Vector2 b2 = new Vector2(b.x, b.z);
            float totalDist = Vector2.Distance(a2, b2);
            if (totalDist < 0.8f) return;

            int tempBayId = _nextWallBayId;

            if (tool == BlueprintDrawTool.WallLine)
            {
                _lastDragLengthM = totalDist;
                _lastDragWidthM = 0.34f;
                EmitWallRunItems(a, b, storyIndex, worldChunks, dst, ref tempBayId);
                return;
            }

            float refRad = (_hasRefAxis ? _refAxisYawDeg : _manualYawDeg) * Mathf.Deg2Rad;
            Vector2 axisF = new Vector2(Mathf.Sin(refRad), Mathf.Cos(refRad));
            Vector2 axisR = new Vector2(axisF.y, -axisF.x);
            Vector2 d = b2 - a2;
            float lenF = Vector2.Dot(d, axisF);
            float lenR = Vector2.Dot(d, axisR);
            if (Mathf.Abs(lenF) < 1.2f) lenF = Mathf.Sign(lenF == 0f ? 1f : lenF) * 1.2f;
            if (Mathf.Abs(lenR) < 1.2f) lenR = Mathf.Sign(lenR == 0f ? 1f : lenR) * 1.2f;

            _lastDragLengthM = Mathf.Abs(lenF);
            _lastDragWidthM = Mathf.Abs(lenR);

            Vector2 c00 = a2;
            Vector2 c10 = a2 + axisF * lenF;
            Vector2 c11 = a2 + axisF * lenF + axisR * lenR;
            Vector2 c01 = a2 + axisR * lenR;

            float baseGroundY = SampleGroundY((c00.x + c11.x) * 0.5f, (c00.y + c11.y) * 0.5f, a.y, worldChunks);

            if (tool == BlueprintDrawTool.RectangleRoom)
            {
                Vector3 p00 = new Vector3(c00.x, SampleGroundY(c00.x, c00.y, baseGroundY, worldChunks), c00.y);
                Vector3 p10 = new Vector3(c10.x, SampleGroundY(c10.x, c10.y, baseGroundY, worldChunks), c10.y);
                Vector3 p11 = new Vector3(c11.x, SampleGroundY(c11.x, c11.y, baseGroundY, worldChunks), c11.y);
                Vector3 p01 = new Vector3(c01.x, SampleGroundY(c01.x, c01.y, baseGroundY, worldChunks), c01.y);

                EmitWallRunItems(p00, p10, storyIndex, worldChunks, dst, ref tempBayId);
                EmitWallRunItems(p10, p11, storyIndex, worldChunks, dst, ref tempBayId);
                EmitWallRunItems(p11, p01, storyIndex, worldChunks, dst, ref tempBayId);
                EmitWallRunItems(p01, p00, storyIndex, worldChunks, dst, ref tempBayId);

                float deckY = baseGroundY + (storyIndex + 1) * StoryHeightM;
                EmitFloorDeckItem(c00, c10, c11, c01, deckY, refRad * Mathf.Rad2Deg, dst);
                return;
            }

            if (tool == BlueprintDrawTool.FloorDeckArea)
            {
                // 1. Kat (storyIndex=0) -> Zemin Kat Ahsap Dosemesi (+0.08m); 2. Kat -> +2.68m; 3. Kat -> +5.28m!
                float deckY = baseGroundY + storyIndex * StoryHeightM + 0.08f;
                EmitFloorDeckItem(c00, c10, c11, c01, deckY, refRad * Mathf.Rad2Deg, dst, isGroundedDeck: storyIndex == 0);
                return;
            }

            if (tool == BlueprintDrawTool.GableRoofArea)
            {
                float eaveY = baseGroundY + (storyIndex + 1) * StoryHeightM;
                EmitGableRoofItems(c00, c10, c11, c01, eaveY, baseGroundY, refRad * Mathf.Rad2Deg, worldChunks, dst);
                return;
            }

            if (tool == BlueprintDrawTool.HipRoofArea)
            {
                float eaveY = baseGroundY + (storyIndex + 1) * StoryHeightM;
                EmitHipRoofItems(c00, c10, c11, c01, eaveY, baseGroundY, refRad * Mathf.Rad2Deg, worldChunks, dst);
                return;
            }

            if (tool == BlueprintDrawTool.AutoHouseShell)
            {
                EmitAutoHouseShellItems(
                    c00, c10, c11, c01, baseGroundY, refRad * Mathf.Rad2Deg,
                    storyIndex + 1, _autoHouseIncludeFireplace, worldChunks, dst,
                    out _pendingAutoDoorBase, out _pendingAutoDoorRot, out _pendingAutoDoorSpanM, out _pendingAutoDoorBayId);
                _hasPendingAutoDoor = _pendingAutoDoorBayId > 0;
            }
        }

        private void EmitAutoHouseShellItems(
            Vector2 c00, Vector2 c10, Vector2 c11, Vector2 c01,
            float baseGroundY,
            float yawDeg,
            int storyCount,
            bool includeFireplaceHint,
            Dictionary<(int cx, int cz), uint[]>? worldChunks,
            List<PreviewNodeItem> dst,
            out Vector3 doorBaseWorld,
            out Quaternion doorRotWorld,
            out float doorSpanM,
            out int doorBayIdOut)
        {
            doorBaseWorld = Vector3.zero;
            doorRotWorld = Quaternion.identity;
            doorSpanM = 1.95f;
            doorBayIdOut = 0;

            storyCount = Mathf.Clamp(storyCount, 1, ModularBuildingPlanGraph.MaxStories);
            Vector2 fVec = c10 - c00;
            Vector2 rVec = c01 - c00;
            float lenF = fVec.magnitude;
            float lenR = rVec.magnitude;
            Vector2 dirF = lenF > 0.05f ? fVec / lenF : Vector2.up;
            Vector2 dirR = lenR > 0.05f ? rVec / lenR : Vector2.right;

            lenF = Mathf.Max(3.6f, lenF);
            lenR = Mathf.Max(3.2f, lenR);
            c10 = c00 + dirF * lenF;
            c01 = c00 + dirR * lenR;
            c11 = c00 + dirF * lenF + dirR * lenR;

            _lastAutoShellLenF = lenF;
            _lastAutoShellLenR = lenR;
            _lastDragLengthM = lenF;
            _lastDragWidthM = lenR;

            Vector3 p00 = new Vector3(c00.x, baseGroundY, c00.y);
            Vector3 p10 = new Vector3(c10.x, baseGroundY, c10.y);
            Vector3 p11 = new Vector3(c11.x, baseGroundY, c11.y);
            Vector3 p01 = new Vector3(c01.x, baseGroundY, c01.y);

            bool prevAuto = _autoIntermediatePosts;
            _autoIntermediatePosts = true;
            int bayId = _nextWallBayId;
            int startItemIdx = dst.Count;

            try
            {
                for (int s = 0; s < storyCount; s++)
                {
                    if (s == 0 && lenF >= 3.6f)
                    {
                        float doorHalf = Mathf.Min(0.975f, lenF * 0.24f);
                        float midF = lenF * 0.5f;
                        Vector2 dL2 = c00 + dirF * (midF - doorHalf);
                        Vector2 dR2 = c00 + dirF * (midF + doorHalf);
                        Vector3 pDoorL = new Vector3(dL2.x, baseGroundY, dL2.y);
                        Vector3 pDoorR = new Vector3(dR2.x, baseGroundY, dR2.y);

                        EmitWallRunItems(p00, pDoorL, 0, worldChunks, dst, ref bayId);
                        doorBayIdOut = bayId;
                        EmitWallRunItems(pDoorL, pDoorR, 0, worldChunks, dst, ref bayId);
                        EmitWallRunItems(pDoorR, p10, 0, worldChunks, dst, ref bayId);

                        doorBaseWorld = (pDoorL + pDoorR) * 0.5f;
                        Vector3 f3 = (pDoorR - pDoorL).normalized;
                        doorRotWorld = Quaternion.FromToRotation(Vector3.up, f3);
                        doorSpanM = doorHalf * 2f;
                    }
                    else
                    {
                        EmitWallRunItems(p00, p10, s, worldChunks, dst, ref bayId);
                    }

                    int rightWallBayStart = bayId;
                    EmitWallRunItems(p10, p11, s, worldChunks, dst, ref bayId);
                    int rightWallBayEnd = bayId - 1;

                    EmitWallRunItems(p11, p01, s, worldChunks, dst, ref bayId);

                    int leftWallBayStart = bayId;
                    EmitWallRunItems(p01, p00, s, worldChunks, dst, ref bayId);
                    int leftWallBayEnd = bayId - 1;

                    // Pencere boşluğu 3B turkuaz kontur işaretçileri ekle (duvar örerken pencerenin kapanmasını önler!)
                    if (s == 0) _pendingAutoWindows.Clear();
                    if (lenR >= 3.4f)
                    {
                        float winSpan = Mathf.Clamp(lenR * 0.36f, 1.25f, 1.80f);
                        float winBaseY = baseGroundY + s * StoryHeightM + 0.85f;
                        Quaternion qSide = Quaternion.FromToRotation(Vector3.up, new Vector3(dirF.x, 0f, dirF.y));
                        Vector2 winR2 = Vector2.Lerp(c10, c11, 0.5f);
                        Vector2 winL2 = Vector2.Lerp(c01, c00, 0.5f);
                        _pendingAutoWindows.Add((new Vector3(winR2.x, winBaseY, winR2.y), qSide, winSpan));
                        _pendingAutoWindows.Add((new Vector3(winL2.x, winBaseY, winL2.y), qSide, winSpan));
                    }
                    Vector2 rightMid = (c10 + c11) * 0.5f;
                    Vector2 leftMid = (c01 + c00) * 0.5f;
                    float winMinY = baseGroundY + s * StoryHeightM + 0.85f;
                    float winMaxY = baseGroundY + s * StoryHeightM + 1.85f;

                    for (int i = dst.Count - 1; i >= startItemIdx; i--)
                    {
                        var sp = dst[i].Spec;
                        if (sp.Kind != BlueprintPieceKind.WallLog) continue;
                        if (s == 0 && doorBayIdOut > 0 && dst[i].WallBayId == doorBayIdOut && sp.Position.Y < baseGroundY + 1.85f)
                        {
                            dst.RemoveAt(i);
                            continue;
                        }
                        if (lenR >= 3.4f && sp.Position.Y >= winMinY && sp.Position.Y <= winMaxY)
                        {
                            int wb = dst[i].WallBayId;
                            bool isRight = wb >= rightWallBayStart && wb <= rightWallBayEnd;
                            bool isLeft = wb >= leftWallBayStart && wb <= leftWallBayEnd;
                            if (isRight || isLeft)
                            {
                                Vector2 p2 = new Vector2(sp.Position.X, sp.Position.Z);
                                Vector2 refMid = isRight ? rightMid : leftMid;
                                if (Vector2.Distance(p2, refMid) <= Mathf.Max(0.85f, lenR * 0.25f))
                                {
                                    dst.RemoveAt(i);
                                }
                            }
                        }
                    }

                    if (s >= 1)
                    {
                        float upperDeckY = baseGroundY + s * StoryHeightM;
                        int baysF = Mathf.Max(1, Mathf.CeilToInt(lenF / MaxAutoBaySpanM));
                        int baysR = Mathf.Max(1, Mathf.CeilToInt(lenR / MaxAutoBaySpanM));
                        if (baysF > 1 || baysR > 1)
                        {
                            // 1) Yalnizca cok genis (> 4.4m) acikliklarda ic ara kat dikmesi (catiya 7.4m cikmaz!)
                            if (s == 1 && lenF > 4.4f && lenR > 4.4f)
                            {
                                float postH = Mathf.Max(StoryHeightM, (storyCount - 1) * StoryHeightM) + DefaultPostEmbedM;
                                for (int fi = 1; fi < baysF; fi++)
                                {
                                    float fFrac = (float)fi / baysF;
                                    for (int ri = 1; ri < baysR; ri++)
                                    {
                                        float rFrac = (float)ri / baysR;
                                        Vector2 pt = c00 + dirF * (lenF * fFrac) + dirR * (lenR * rFrac);
                                        float gMid = SampleGroundY(pt.x, pt.y, baseGroundY, worldChunks);
                                        var gridPost = new BlueprintNodeSpec
                                        {
                                            Id = _nextNodeId,
                                            Kind = BlueprintPieceKind.Post,
                                            Position = ToSys(new Vector3(pt.x, (gMid - DefaultPostEmbedM) + postH * 0.5f, pt.y)),
                                            Rotation = SysQuat.Identity,
                                            LengthM = postH,
                                            DiameterM = 0.34f,
                                            HalfExtents = new SysVec3(0.17f, postH * 0.5f, 0.17f),
                                            Species = TimberWoodSpecies.Oak,
                                            IsGrounded = true,
                                            PlannedEmbedDepthM = DefaultPostEmbedM
                                        };
                                        if (!HasSameStoryPostNear(dst, gridPost.Position, 0.65f))
                                        {
                                            dst.Add(new PreviewNodeItem { WallBayId = 0, Spec = gridPost });
                                        }
                                    }
                                }
                            }

                            // 2) dirR boyunca her ic siraya bay-segmentli tasiyici kiris (iki ucu da direklere oturur!)
                            Quaternion qAcrossR = Quaternion.FromToRotation(Vector3.up, new Vector3(dirR.x, 0f, dirR.y));
                            float segLenR = lenR / baysR;
                            for (int fi = 1; fi < baysF; fi++)
                            {
                                Vector2 pA = Vector2.Lerp(c00, c10, (float)fi / baysF);
                                Vector2 pB = Vector2.Lerp(c01, c11, (float)fi / baysF);
                                for (int rb = 0; rb < baysR; rb++)
                                {
                                    Vector2 jMid = Vector2.Lerp(pA, pB, (rb + 0.5f) / baysR);
                                    dst.Add(new PreviewNodeItem
                                    {
                                        WallBayId = 0,
                                        Spec = new BlueprintNodeSpec
                                        {
                                            Id = _nextNodeId,
                                            Kind = BlueprintPieceKind.FloorBeam,
                                            Position = ToSys(new Vector3(jMid.x, upperDeckY, jMid.y)),
                                            Rotation = ToSys(qAcrossR),
                                            LengthM = segLenR,
                                            DiameterM = 0.30f,
                                            HalfExtents = new SysVec3(0.15f, segLenR * 0.5f, 0.15f),
                                            Species = TimberWoodSpecies.Oak,
                                            IsGrounded = false
                                        }
                                    });
                                }
                            }

                            // 3) dirF boyunca her ic sutuna bay-segmentli capraz kiris
                            Quaternion qAcrossF = Quaternion.FromToRotation(Vector3.up, new Vector3(dirF.x, 0f, dirF.y));
                            float segLenF = lenF / baysF;
                            for (int ri = 1; ri < baysR; ri++)
                            {
                                Vector2 qA = Vector2.Lerp(c00, c01, (float)ri / baysR);
                                Vector2 qB = Vector2.Lerp(c10, c11, (float)ri / baysR);
                                for (int fb = 0; fb < baysF; fb++)
                                {
                                    Vector2 kMid = Vector2.Lerp(qA, qB, (fb + 0.5f) / baysF);
                                    dst.Add(new PreviewNodeItem
                                    {
                                        WallBayId = 0,
                                        Spec = new BlueprintNodeSpec
                                        {
                                            Id = _nextNodeId,
                                            Kind = BlueprintPieceKind.FloorBeam,
                                            Position = ToSys(new Vector3(kMid.x, upperDeckY, kMid.y)),
                                            Rotation = ToSys(qAcrossF),
                                            LengthM = segLenF,
                                            DiameterM = 0.30f,
                                            HalfExtents = new SysVec3(0.15f, segLenF * 0.5f, 0.15f),
                                            Species = TimberWoodSpecies.Oak,
                                            IsGrounded = false
                                        }
                                    });
                                }
                            }
                        }

                        int deckStartIdx = dst.Count;
                        EmitFloorDeckItem(c00, c10, c11, c01, upperDeckY, yawDeg, dst, isGroundedDeck: false);
                        // Ust katlarda sag-arka kosede (c11) merdiven cikis boslugu birak!
                        int bestTileIdx = -1;
                        float bestCornerScore = float.MaxValue;
                        for (int ti = deckStartIdx; ti < dst.Count; ti++)
                        {
                            if (dst[ti].Spec.Kind != BlueprintPieceKind.FloorDeck) continue;
                            Vector2 tp = new Vector2(dst[ti].Spec.Position.X, dst[ti].Spec.Position.Z);
                            float distToC11 = Vector2.Distance(tp, c11);
                            if (distToC11 < bestCornerScore)
                            {
                                bestCornerScore = distToC11;
                                bestTileIdx = ti;
                            }
                        }
                        if (bestTileIdx >= deckStartIdx && dst.Count - deckStartIdx > 1)
                        {
                            dst.RemoveAt(bestTileIdx);
                        }
                    }
                }

                // Mahyayi daima uzun kenar eksenine hizala & besik catiyi ekle
                float eaveY = baseGroundY + storyCount * StoryHeightM;
                if (lenF >= lenR)
                {
                    EmitGableRoofItems(c00, c10, c11, c01, eaveY, baseGroundY, yawDeg, worldChunks, dst);
                }
                else
                {
                    EmitGableRoofItems(c00, c01, c11, c10, eaveY, baseGroundY, yawDeg + 90f, worldChunks, dst);
                }

                if (includeFireplaceHint)
                {
                    Vector2 fpXZ = c01 + dirF * Mathf.Min(1.1f, lenF * 0.25f) - dirR * Mathf.Min(1.1f, lenR * 0.25f);
                    _autoHouseFireplacePos = new Vector3(fpXZ.x, baseGroundY, fpXZ.y);
                }
            }
            finally
            {
                _autoIntermediatePosts = prevAuto;
            }
        }

        public int DrawAutoHouseShellBetween(
            Vector3 cornerA,
            Vector3 cornerB,
            int storyCount,
            bool includeFireplaceCorner,
            Dictionary<(int cx, int cz), uint[]>? worldChunks,
            Stage1RigidTimberBridge? bridge = null)
        {
            ClearAllNodes(keepUndoHistory: true);
            _activeStoryIndex = Mathf.Clamp(storyCount - 1, 0, ModularBuildingPlanGraph.MaxStories - 1);
            _autoHouseIncludeFireplace = includeFireplaceCorner;
            _hasRefAxis = true;
            _refAxisYawDeg = _manualYawDeg;

            float refRad = _refAxisYawDeg * Mathf.Deg2Rad;
            Vector2 axisF = new Vector2(Mathf.Sin(refRad), Mathf.Cos(refRad));
            Vector2 axisR = new Vector2(axisF.y, -axisF.x);
            Vector2 a2 = new Vector2(cornerA.x, cornerA.z);
            Vector2 d = new Vector2(cornerB.x, cornerB.z) - a2;
            float lenF = Vector2.Dot(d, axisF);
            float lenR = Vector2.Dot(d, axisR);
            if (Mathf.Abs(lenF) < 3.6f) lenF = Mathf.Sign(lenF == 0f ? 1f : lenF) * 3.6f;
            if (Mathf.Abs(lenR) < 3.2f) lenR = Mathf.Sign(lenR == 0f ? 1f : lenR) * 3.2f;

            Vector2 c00 = a2;
            Vector2 c10 = a2 + axisF * lenF;
            Vector2 c11 = a2 + axisF * lenF + axisR * lenR;
            Vector2 c01 = a2 + axisR * lenR;
            float groundY = SampleGroundY((c00.x + c11.x) * 0.5f, (c00.y + c11.y) * 0.5f, cornerA.y, worldChunks);

            _previewItems.Clear();
            EmitAutoHouseShellItems(
                c00, c10, c11, c01, groundY, _refAxisYawDeg,
                storyCount, includeFireplaceCorner, worldChunks, _previewItems,
                out Vector3 doorBase, out Quaternion doorRot, out float doorSpan, out int doorBayId);

            CommitPreviewBatch(_previewItems);
            if (doorBayId > 0)
            {
                SpawnPermanentOpeningMarker(doorBayId, doorBase, doorRot, doorSpan, isWindow: false);
            }
            for (int wi = 0; wi < _pendingAutoWindows.Count; wi++)
            {
                var win = _pendingAutoWindows[wi];
                SpawnPermanentOpeningMarker(900 + wi, win.basePos, win.rot, win.span, isWindow: true);
            }
            _hasAutoHouseFireplaceCorner = includeFireplaceCorner;
            RefreshAutoHouseHearthGuideVisual();
            if (bridge != null)
            {
                SyncBuiltNodesFromWorld(bridge);
            }
            else
            {
                ReanalyzeAllPlacedNodes();
            }
            return _nodes.Count;
        }

        private void EmitWallRunItems(
            Vector3 a, Vector3 b, int storyIndex,
            Dictionary<(int cx, int cz), uint[]>? worldChunks,
            List<PreviewNodeItem> dst, ref int bayIdCounter, bool forceSingleSpan = false)
        {
            Vector2 a2 = new Vector2(a.x, a.z);
            Vector2 b2 = new Vector2(b.x, b.z);
            float dist = Vector2.Distance(a2, b2);
            if (dist < 0.8f) return;

            int bays = (!forceSingleSpan && _autoIntermediatePosts) ? Mathf.Max(1, Mathf.CeilToInt(dist / MaxAutoBaySpanM)) : 1;
            float yaw = Mathf.Atan2(b2.x - a2.x, b2.y - a2.y) * Mathf.Rad2Deg;
            Quaternion qHoriz = Quaternion.Euler(0f, yaw, 0f) * Quaternion.Euler(90f, 0f, 0f);
            float storyBaseOffset = storyIndex * StoryHeightM;

            for (int i = 0; i <= bays; i++)
            {
                Vector2 p2 = Vector2.Lerp(a2, b2, (float)i / bays);
                float gY = SampleGroundY(p2.x, p2.y, a.y, worldChunks);
                BlueprintNodeSpec postSpec = MakePostSpec(new Vector3(p2.x, gY, p2.y), storyIndex);

                if (!HasSameStoryPostNear(dst, postSpec.Position, 0.45f) && !HasExistingSameStoryPostNear(postSpec.Position, 0.45f))
                {
                    dst.Add(new PreviewNodeItem { Spec = postSpec, WallBayId = 0 });
                }
            }

            float baySpan = dist / bays;
            float[] courseOffsets = { 0.32f, 0.92f, 1.52f, 2.12f };

            for (int i = 0; i < bays; i++)
            {
                int thisBayId = bayIdCounter++;
                Vector2 p0 = Vector2.Lerp(a2, b2, (float)i / bays);
                Vector2 p1 = Vector2.Lerp(a2, b2, (float)(i + 1) / bays);
                Vector2 mid = (p0 + p1) * 0.5f;
                float gY = SampleGroundY(mid.x, mid.y, a.y, worldChunks) + storyBaseOffset;

                for (int c = 0; c < courseOffsets.Length; c++)
                {
                    dst.Add(new PreviewNodeItem
                    {
                        WallBayId = thisBayId,
                        Spec = new BlueprintNodeSpec
                        {
                            Id = _nextNodeId,
                            Kind = BlueprintPieceKind.WallLog,
                            Position = ToSys(new Vector3(mid.x, gY + courseOffsets[c], mid.y)),
                            Rotation = ToSys(qHoriz),
                            LengthM = baySpan,
                            DiameterM = 0.30f,
                            HalfExtents = new SysVec3(0.15f, baySpan * 0.5f, 0.15f),
                            Species = TimberWoodSpecies.Oak,
                            IsGrounded = false
                        }
                    });
                }

                dst.Add(new PreviewNodeItem
                {
                    WallBayId = thisBayId,
                    Spec = new BlueprintNodeSpec
                    {
                        Id = _nextNodeId,
                        Kind = BlueprintPieceKind.FloorBeam,
                        Position = ToSys(new Vector3(mid.x, gY + StoryHeightM, mid.y)),
                        Rotation = ToSys(qHoriz),
                        LengthM = baySpan,
                        DiameterM = 0.30f,
                        HalfExtents = new SysVec3(0.15f, baySpan * 0.5f, 0.15f),
                        Species = TimberWoodSpecies.Oak,
                        IsGrounded = false
                    }
                });
            }
        }

        private void EmitFloorDeckItem(Vector2 c00, Vector2 c10, Vector2 c11, Vector2 c01, float deckY, float yawDeg, List<PreviewNodeItem> dst, bool isGroundedDeck = false)
        {
            float lenF = Vector2.Distance(c00, c10);
            float lenR = Vector2.Distance(c00, c01);
            if (lenF < 0.15f || lenR < 0.15f) return;

            Vector2 dirF = (c10 - c00) / lenF;
            Vector2 dirR = (c01 - c00) / lenR;

            // R3.3: 2x2m dev kutular yerine gercek 0.24 x 0.045 x 2.20m bireysel FloorPlank yuvalari
            int rowsAlongR = Mathf.Max(1, Mathf.FloorToInt((lenR + 0.01f) / StandardPlankPitchM));
            int segsAlongF = Mathf.Max(1, Mathf.CeilToInt(lenF / StandardPlankLengthM));
            float segLenF = Mathf.Min(StandardPlankLengthM, lenF / segsAlongF);
            float usedWidthR = rowsAlongR * StandardPlankPitchM;
            float startOffsetR = Mathf.Max(0f, (lenR - usedWidthR) * 0.5f);
            Quaternion qPlank = Quaternion.Euler(0f, yawDeg, 0f);

            for (int r = 0; r < rowsAlongR; r++)
            {
                float rDist = startOffsetR + (r + 0.5f) * StandardPlankPitchM;
                for (int s = 0; s < segsAlongF; s++)
                {
                    float fDist = (s + 0.5f) * segLenF;
                    Vector2 plankCenter = c00 + dirF * fDist + dirR * rDist;
                    dst.Add(new PreviewNodeItem
                    {
                        WallBayId = 0,
                        SlotRoleHash32 = ModPlanSlotRoles.FloorPlank,
                        Spec = new BlueprintNodeSpec
                        {
                            Id = _nextNodeId,
                            Kind = BlueprintPieceKind.FloorDeck,
                            Position = ToSys(new Vector3(plankCenter.x, deckY + StandardPlankThicknessM * 0.5f, plankCenter.y)),
                            Rotation = ToSys(qPlank),
                            LengthM = segLenF,
                            DiameterM = StandardPlankWidthM,
                            HalfExtents = new SysVec3(StandardPlankWidthM * 0.5f, StandardPlankThicknessM * 0.5f, segLenF * 0.5f),
                            Species = TimberWoodSpecies.Oak,
                            IsGrounded = isGroundedDeck
                        }
                    });
                }
            }
        }

        private void EmitGableRoofItems(
            Vector2 c00, Vector2 c10, Vector2 c11, Vector2 c01,
            float eaveY,
            float baseGroundY,
            float yawDeg,
            Dictionary<(int cx, int cz), uint[]>? worldChunks,
            List<PreviewNodeItem> dst)
        {
            Vector2 center = (c00 + c11) * 0.5f;
            float lenF = Vector2.Distance(c00, c10);
            float lenR = Vector2.Distance(c00, c01);
            float halfW = lenR * 0.5f;
            float pitchRad = 30f * Mathf.Deg2Rad;
            float ridgeRise = Mathf.Clamp(halfW * Mathf.Tan(pitchRad), 1.05f, 2.65f);
            float slopeLen = halfW / Mathf.Cos(pitchRad) + 0.35f;

            Vector2 dirF = lenF > 0.05f ? (c10 - c00).normalized : Vector2.up;
            Vector2 dirR = lenR > 0.05f ? (c01 - c00).normalized : Vector2.right;
            Vector3 fWorld = new Vector3(dirF.x, 0f, dirF.y);
            Quaternion qAlongF = Quaternion.FromToRotation(Vector3.up, fWorld);

            // 1) On-Orta ve Arka-Orta Uzun Mahya Direkleri (Post) — yoksa ekle!
            Vector2 frontRidgeMid = (c00 + c01) * 0.5f;
            Vector2 backRidgeMid = (c10 + c11) * 0.5f;
            float ridgeTopY = eaveY + ridgeRise + 0.14f;
            void AddRidgePostIfMissing(Vector2 xz)
            {
                float gY = SampleGroundY(xz.x, xz.y, baseGroundY, worldChunks);
                float totalLen = Mathf.Clamp(ridgeTopY - (gY - DefaultPostEmbedM), 4.0f, 12.0f);
                var spec = new BlueprintNodeSpec
                {
                    Id = _nextNodeId,
                    Kind = BlueprintPieceKind.Post,
                    Position = ToSys(new Vector3(xz.x, (gY - DefaultPostEmbedM) + totalLen * 0.5f, xz.y)),
                    Rotation = SysQuat.Identity,
                    LengthM = totalLen,
                    DiameterM = 0.34f,
                    HalfExtents = new SysVec3(0.17f, totalLen * 0.5f, 0.17f),
                    Species = TimberWoodSpecies.Oak,
                    IsGrounded = true,
                    PlannedEmbedDepthM = DefaultPostEmbedM
                };
                if (!HasSameStoryPostNear(dst, spec.Position, 0.65f) && !HasNodePostInList(_nodes, spec.Position, 0.65f))
                {
                    dst.Add(new PreviewNodeItem { WallBayId = 0, Spec = spec });
                }
            }
            AddRidgePostIfMissing(frontRidgeMid);
            AddRidgePostIfMissing(backRidgeMid);

            // 2) Sol & Sag Yan Sacak Kirisleri (FloorBeam — <= 3.2m segmentli ve mevcutsa tekrar eklenmez)
            int roofBays = Mathf.Max(1, Mathf.CeilToInt(lenF / MaxAutoBaySpanM));
            float roofBaySpan = lenF / roofBays;
            bool HasExistingBeamNear(SysVec3 p)
            {
                for (int bi = 0; bi < dst.Count; bi++)
                {
                    if (dst[bi].Spec.Kind != BlueprintPieceKind.FloorBeam) continue;
                    if (SysVec3.Distance(dst[bi].Spec.Position, p) <= 0.70f) return true;
                }
                for (int ni = 0; ni < _nodes.Count; ni++)
                {
                    if (_nodes[ni].Spec.Kind != BlueprintPieceKind.FloorBeam) continue;
                    if (SysVec3.Distance(_nodes[ni].Spec.Position, p) <= 0.70f) return true;
                }
                return false;
            }
            void AddSegmentedEaveBeam(Vector2 pStart, Vector2 pEnd)
            {
                for (int eb = 0; eb < roofBays; eb++)
                {
                    Vector2 segMid = Vector2.Lerp(pStart, pEnd, (eb + 0.5f) / roofBays);
                    SysVec3 sPos = ToSys(new Vector3(segMid.x, eaveY, segMid.y));
                    if (HasExistingBeamNear(sPos)) continue;
                    dst.Add(new PreviewNodeItem
                    {
                        WallBayId = 0,
                        Spec = new BlueprintNodeSpec
                        {
                            Id = _nextNodeId,
                            Kind = BlueprintPieceKind.FloorBeam,
                            Position = sPos,
                            Rotation = ToSys(qAlongF),
                            LengthM = roofBaySpan,
                            DiameterM = 0.30f,
                            HalfExtents = new SysVec3(0.15f, roofBaySpan * 0.5f, 0.15f),
                            Species = TimberWoodSpecies.Oak,
                            IsGrounded = false
                        }
                    });
                }
            }
            AddSegmentedEaveBeam(c00, c10);
            AddSegmentedEaveBeam(c01, c11);

            // 3) Orta Tepe Mahya Kirisi (RidgeOrTieBeam — <= 3.2m segmentli)
            float ridgeBeamTotal = lenF + 0.25f;
            float ridgeSegLen = ridgeBeamTotal / roofBays;
            for (int rb = 0; rb < roofBays; rb++)
            {
                Vector2 rMid = Vector2.Lerp(frontRidgeMid, backRidgeMid, (rb + 0.5f) / roofBays);
                dst.Add(new PreviewNodeItem
                {
                    WallBayId = 0,
                    Spec = new BlueprintNodeSpec
                    {
                        Id = _nextNodeId,
                        Kind = BlueprintPieceKind.RidgeOrTieBeam,
                        Position = ToSys(new Vector3(rMid.x, eaveY + ridgeRise, rMid.y)),
                        Rotation = ToSys(qAlongF),
                        LengthM = ridgeSegLen,
                        DiameterM = 0.30f,
                        HalfExtents = new SysVec3(0.15f, ridgeSegLen * 0.5f, 0.15f),
                        Species = TimberWoodSpecies.Oak,
                        IsGrounded = false
                    }
                });
            }

            // 4) Sol ve Sag Cati Yamaclari — 0.24 x 0.045 x 2.20m bireysel RoofSheathing kalas dizileri (ModPlanSlotRoles.RoofSheathing)
            Vector3 leftUpSlope = new Vector3(dirR.x * halfW, ridgeRise, dirR.y * halfW).normalized;
            Vector3 leftNormal = Vector3.Cross(fWorld, leftUpSlope).normalized;
            if (leftNormal.y < 0f) leftNormal = -leftNormal;
            Quaternion qLeft = Quaternion.LookRotation(fWorld, leftNormal);

            Vector3 rightUpSlope = new Vector3(-dirR.x * halfW, ridgeRise, -dirR.y * halfW).normalized;
            Vector3 rightNormal = Vector3.Cross(fWorld, rightUpSlope).normalized;
            if (rightNormal.y < 0f) rightNormal = -rightNormal;
            Quaternion qRight = Quaternion.LookRotation(fWorld, rightNormal);

            int slopeRows = Mathf.Max(1, Mathf.FloorToInt(slopeLen / StandardPlankPitchM));
            float totalRidgeLen = lenF + 0.40f;
            int ridgeSegs = Mathf.Max(1, Mathf.CeilToInt(totalRidgeLen / StandardPlankLengthM));
            float ridgeSegPlankLen = Mathf.Min(StandardPlankLengthM, totalRidgeLen / ridgeSegs);

            Vector3 leftEaveMid = new Vector3(center.x - dirR.x * halfW, eaveY + 0.22f, center.y - dirR.y * halfW);
            Vector3 rightEaveMid = new Vector3(center.x + dirR.x * halfW, eaveY + 0.22f, center.y + dirR.y * halfW);

            void EmitSlopePlankRows(Vector3 eaveOrigin, Vector3 upSlopeDir, Quaternion rot)
            {
                for (int r = 0; r < slopeRows; r++)
                {
                    float slopeOffset = (r + 0.5f) * StandardPlankPitchM;
                    Vector3 rowCenter = eaveOrigin + upSlopeDir * slopeOffset;
                    for (int s = 0; s < ridgeSegs; s++)
                    {
                        float fOff = ((s + 0.5f) - ridgeSegs * 0.5f) * ridgeSegPlankLen;
                        Vector3 pos = rowCenter + fWorld * fOff;
                        dst.Add(new PreviewNodeItem
                        {
                            WallBayId = 0,
                            SlotRoleHash32 = ModPlanSlotRoles.RoofSheathing,
                            Spec = new BlueprintNodeSpec
                            {
                                Id = _nextNodeId,
                                Kind = BlueprintPieceKind.RoofSlope,
                                Position = ToSys(pos),
                                Rotation = ToSys(rot),
                                LengthM = ridgeSegPlankLen,
                                DiameterM = StandardPlankWidthM,
                                HalfExtents = new SysVec3(StandardPlankWidthM * 0.5f, StandardPlankThicknessM * 0.5f, ridgeSegPlankLen * 0.5f),
                                Species = TimberWoodSpecies.Oak,
                                IsGrounded = false
                            }
                        });
                    }
                }
            }

            EmitSlopePlankRows(leftEaveMid, leftUpSlope, qLeft);
            EmitSlopePlankRows(rightEaveMid, rightUpSlope, qRight);
        }

        private void EmitHipRoofItems(
            Vector2 c00, Vector2 c10, Vector2 c11, Vector2 c01,
            float eaveY,
            float baseGroundY,
            float yawDeg,
            Dictionary<(int cx, int cz), uint[]>? worldChunks,
            List<PreviewNodeItem> dst)
        {
            _ = baseGroundY;
            _ = yawDeg;
            _ = worldChunks;

            Vector2 center = (c00 + c11) * 0.5f;
            float lenF = Vector2.Distance(c00, c10);
            float lenR = Vector2.Distance(c00, c01);
            Vector2 dirF = lenF > 0.05f ? (c10 - c00).normalized : Vector2.up;
            Vector2 dirR = lenR > 0.05f ? (c01 - c00).normalized : Vector2.right;

            float shortSpanGuess = Mathf.Min(lenF, lenR);
            float ridgeRise = Mathf.Clamp((shortSpanGuess * 0.5f) * Mathf.Tan(30f * Mathf.Deg2Rad), 1.05f, 2.65f);
            GableRoofClosureMath.ComputeHipRoofGeometry(
                lenR, lenF, eaveY, ridgeRise,
                out float ridgeLength, out float ridgeOffsetHalf, out bool ridgeAlongR, out _, out _);

            Vector2 axisLong = ridgeAlongR ? dirR : dirF;
            Vector2 axisShort = ridgeAlongR ? dirF : dirR;
            float spanLong = ridgeAlongR ? lenR : lenF;
            float spanShort = ridgeAlongR ? lenF : lenR;
            float halfLong = spanLong * 0.5f;
            float halfShort = spanShort * 0.5f;

            Vector3 long3D = new Vector3(axisLong.x, 0f, axisLong.y);
            Vector3 short3D = new Vector3(axisShort.x, 0f, axisShort.y);
            Quaternion qLong = Quaternion.FromToRotation(Vector3.up, long3D);
            Quaternion qShort = Quaternion.FromToRotation(Vector3.up, short3D);

            // 1) 4 Cevre Sacak Kirisi (Kalkan acigi yoktur, 4 kenar tam cevrili)
            void AddEave(Vector2 xz, Quaternion qRot, float beamLen)
            {
                dst.Add(new PreviewNodeItem
                {
                    WallBayId = 0,
                    Spec = new BlueprintNodeSpec
                    {
                        Id = _nextNodeId,
                        Kind = BlueprintPieceKind.FloorBeam,
                        Position = ToSys(new Vector3(xz.x, eaveY, xz.y)),
                        Rotation = ToSys(qRot),
                        LengthM = beamLen,
                        DiameterM = 0.30f,
                        HalfExtents = new SysVec3(0.15f, beamLen * 0.5f, 0.15f),
                        Species = TimberWoodSpecies.Oak,
                        IsGrounded = false
                    }
                });
            }
            AddEave(center - axisShort * halfShort, qLong, spanLong);
            AddEave(center + axisShort * halfShort, qLong, spanLong);
            AddEave(center - axisLong * halfLong, qShort, spanShort);
            AddEave(center + axisLong * halfLong, qShort, spanShort);

            // 2) Iceri Cekilmis Kisa Tepe Mahya Kirisi (RidgeOrTieBeam)
            float effRidgeLen = Mathf.Clamp(Mathf.Max(0.60f, ridgeLength), 0.60f, Mathf.Max(0.60f, spanLong - 1.10f));
            float effRidgeHalf = effRidgeLen * 0.5f;
            dst.Add(new PreviewNodeItem
            {
                WallBayId = 0,
                Spec = new BlueprintNodeSpec
                {
                    Id = _nextNodeId,
                    Kind = BlueprintPieceKind.RidgeOrTieBeam,
                    Position = ToSys(new Vector3(center.x, eaveY + ridgeRise, center.y)),
                    Rotation = ToSys(qLong),
                    LengthM = effRidgeLen,
                    DiameterM = 0.30f,
                    HalfExtents = new SysVec3(0.15f, effRidgeHalf, 0.15f),
                    Species = TimberWoodSpecies.Oak,
                    IsGrounded = false
                }
            });

            // 3) 4 Egimli Kirma Cati Yuzeyi (2 Uzun Ana Yamac + 2 Uctaki Ucgen Kirma Yamac)
            float sideSlopeLen = Mathf.Sqrt(halfShort * halfShort + ridgeRise * ridgeRise) + 0.32f;
            float hipRun = Mathf.Max(0.45f, halfLong - effRidgeHalf);
            float hipSlopeLen = Mathf.Sqrt(hipRun * hipRun + ridgeRise * ridgeRise) + 0.32f;
            float midY = eaveY + ridgeRise * 0.5f + 0.32f;

            void AddHipRoofPanel(Vector2 midXZ, Vector3 fwdAxis3D, Vector3 upSlope3D, float panelSlopeLen, float panelSpanWidth)
            {
                Vector3 nrm = Vector3.Cross(fwdAxis3D, upSlope3D).normalized;
                if (nrm.y < 0f) nrm = -nrm;
                Quaternion qRoof = Quaternion.LookRotation(fwdAxis3D, nrm);
                dst.Add(new PreviewNodeItem
                {
                    WallBayId = 0,
                    Spec = new BlueprintNodeSpec
                    {
                        Id = _nextNodeId,
                        Kind = BlueprintPieceKind.RoofSlope,
                        Position = ToSys(new Vector3(midXZ.x, midY, midXZ.y)),
                        Rotation = ToSys(qRoof),
                        LengthM = panelSlopeLen,
                        DiameterM = 0.22f,
                        HalfExtents = new SysVec3(panelSlopeLen * 0.5f, 0.08f, panelSpanWidth * 0.5f),
                        Species = TimberWoodSpecies.Oak,
                        IsGrounded = false
                    }
                });
            }

            _ = ridgeOffsetHalf;
            for (int sign = -1; sign <= 1; sign += 2)
            {
                // Uzun kenar ana yuzeyleri
                Vector2 sideMid = center + axisShort * (sign * halfShort * 0.5f);
                Vector3 sideUp = (-axisShort * sign).sqrMagnitude > 0f
                    ? new Vector3(-axisShort.x * sign * halfShort, ridgeRise, -axisShort.y * sign * halfShort).normalized
                    : Vector3.up;
                AddHipRoofPanel(sideMid, long3D, sideUp, sideSlopeLen, spanLong + 0.35f);

                // Uctaki ucgen kirma yuzeyleri
                float hipMidDist = (halfLong + effRidgeHalf) * 0.5f;
                Vector2 hipMid = center + axisLong * (sign * hipMidDist);
                Vector3 hipUp = new Vector3(-axisLong.x * sign * hipRun, ridgeRise, -axisLong.y * sign * hipRun).normalized;
                AddHipRoofPanel(hipMid, short3D, hipUp, hipSlopeLen, spanShort * 0.72f);
            }
        }

        private static bool HasNodePostInList(List<PlacedBlueprintNode> list, SysVec3 pos, float tol)
        {
            float tolSq = tol * tol;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].Spec.Kind != BlueprintPieceKind.Post) continue;
                float dx = list[i].Spec.Position.X - pos.X;
                float dz = list[i].Spec.Position.Z - pos.Z;
                if (dx * dx + dz * dz <= tolSq) return true;
            }
            return false;
        }

        private BlueprintNodeSpec MakePostSpec(Vector3 groundPos, int storyIndex)
        {
            if (storyIndex <= 0)
            {
                return new BlueprintNodeSpec
                {
                    Id = _nextNodeId,
                    Kind = BlueprintPieceKind.Post,
                    Position = ToSys(new Vector3(groundPos.x, groundPos.y - DefaultPostEmbedM + GroundPostHeightM * 0.5f, groundPos.z)),
                    Rotation = SysQuat.Identity,
                    LengthM = GroundPostHeightM,
                    DiameterM = 0.34f,
                    HalfExtents = new SysVec3(0.17f, GroundPostHeightM * 0.5f, 0.17f),
                    Species = TimberWoodSpecies.Oak,
                    IsGrounded = true,
                    PlannedEmbedDepthM = DefaultPostEmbedM
                };
            }

            // 2. ve 3. Kat direkleri alt kattaki direk/kiris ustune oturur (IsGrounded=false -> altta destek yoksa KIRMIZI COKER!)
            float baseY = groundPos.y + storyIndex * StoryHeightM;
            return new BlueprintNodeSpec
            {
                Id = _nextNodeId,
                Kind = BlueprintPieceKind.Post,
                Position = ToSys(new Vector3(groundPos.x, baseY + StoryHeightM * 0.5f, groundPos.z)),
                Rotation = SysQuat.Identity,
                LengthM = StoryHeightM,
                DiameterM = 0.32f,
                HalfExtents = new SysVec3(0.16f, StoryHeightM * 0.5f, 0.16f),
                Species = TimberWoodSpecies.Oak,
                IsGrounded = false,
                PlannedEmbedDepthM = 0f
            };
        }

        private static bool HasSameStoryPostNear(List<PreviewNodeItem> list, SysVec3 pos, float tol)
        {
            float tolSq = tol * tol;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].Spec.Kind != BlueprintPieceKind.Post) continue;
                if (MathF.Abs(list[i].Spec.Position.Y - pos.Y) > 0.6f) continue;
                float dx = list[i].Spec.Position.X - pos.X;
                float dz = list[i].Spec.Position.Z - pos.Z;
                if (dx * dx + dz * dz <= tolSq) return true;
            }
            return false;
        }

        private bool HasExistingSameStoryPostNear(SysVec3 pos, float tol)
        {
            float tolSq = tol * tol;
            for (int i = 0; i < _nodes.Count; i++)
            {
                if (_nodes[i].Spec.Kind != BlueprintPieceKind.Post) continue;
                if (MathF.Abs(_nodes[i].Spec.Position.Y - pos.Y) > 0.6f) continue;
                float dx = _nodes[i].Spec.Position.X - pos.X;
                float dz = _nodes[i].Spec.Position.Z - pos.Z;
                if (dx * dx + dz * dz <= tolSq) return true;
            }
            return false;
        }

        /// <summary>
        /// Evrensel Mıknatıslı Kenetlenme:
        /// 1) Duvar/Kiriş Uçları (silinen köşe direğinin tam yerine yeni direk veya ek duvar oturtmak için!)
        /// 2) Mevcut Plan Direkleri / Alt Kat Köşeleri
        /// 3) Duvar/Kiriş Orta Noktası (kırmızı kirişin tam ortasına destek direği koymak için!)
        /// 4) Mevcut Duvar Hattına T-Birleşim (mevcut evin yanına tam bitişik yeni oda/bölme duvar eklemek için!)
        /// </summary>
        public bool TrySnapToAnyBlueprintAnchor(
            Vector3 aimPt, float maxDist,
            out Vector3 snappedGroundPos, out string snapTag, out float snappedWallAxisYawDeg)
        {
            snappedGroundPos = aimPt;
            snapTag = string.Empty;
            snappedWallAxisYawDeg = float.NaN;
            if (_nodes.Count == 0) return false;

            Vector2 a2 = new Vector2(aimPt.x, aimPt.z);
            float bestScore = maxDist;
            bool found = false;

            // 1) Mevcut Direkler (Yuksek oncelik: -0.15m bonus)
            for (int i = 0; i < _nodes.Count; i++)
            {
                if (_nodes[i].Spec.Kind != BlueprintPieceKind.Post) continue;
                var sp = _nodes[i].Spec;
                Vector2 p2 = new Vector2(sp.Position.X, sp.Position.Z);
                float d = Vector2.Distance(a2, p2);
                if (d < maxDist && d - 0.15f < bestScore)
                {
                    bestScore = d - 0.15f;
                    float gY = sp.IsGrounded ? (sp.Position.Y - sp.LengthM * 0.5f + sp.PlannedEmbedDepthM) : aimPt.y;
                    snappedGroundPos = new Vector3(p2.x, gY, p2.y);
                    snapTag = "🔗 KÖŞE DİREĞİNE KİLİTLİ";
                    found = true;
                }
            }

            // 2) Duvar / Kiris Uclari, Orta Noktalari ve T-Birlesim Hattı
            for (int i = 0; i < _nodes.Count; i++)
            {
                var sp = _nodes[i].Spec;
                if (sp.Kind is not (BlueprintPieceKind.WallLog or BlueprintPieceKind.FloorBeam)) continue;

                Vector3 center = ToUnity(sp.Position);
                Quaternion rot = ToUnity(sp.Rotation);
                Vector3 dir = rot * Vector3.up;
                dir.y = 0f;
                if (dir.sqrMagnitude < 1e-4f) continue;
                dir.Normalize();

                float wallYaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
                float halfL = sp.LengthM * 0.5f;
                Vector2 c2 = new Vector2(center.x, center.z);
                Vector2 d2 = new Vector2(dir.x, dir.z);

                Vector2 end0 = c2 - d2 * halfL;
                Vector2 end1 = c2 + d2 * halfL;

                // Duvar/Kiris Ucu #1 (Silinen sutunun tam yeri!)
                float dEnd0 = Vector2.Distance(a2, end0);
                if (dEnd0 < maxDist && dEnd0 - 0.12f < bestScore)
                {
                    bestScore = dEnd0 - 0.12f;
                    snappedGroundPos = new Vector3(end0.x, aimPt.y, end0.y);
                    snapTag = "🔗 DUVAR UCUNA TAM KİLİTLİ";
                    snappedWallAxisYawDeg = wallYaw;
                    found = true;
                }

                // Duvar/Kiris Ucu #2
                float dEnd1 = Vector2.Distance(a2, end1);
                if (dEnd1 < maxDist && dEnd1 - 0.12f < bestScore)
                {
                    bestScore = dEnd1 - 0.12f;
                    snappedGroundPos = new Vector3(end1.x, aimPt.y, end1.y);
                    snapTag = "🔗 DUVAR UCUNA TAM KİLİTLİ";
                    snappedWallAxisYawDeg = wallYaw;
                    found = true;
                }

                // Duvar/Kiris Orta Noktasi (Destek diregi veya T-duvar ortasi)
                float dMid = Vector2.Distance(a2, c2);
                if (dMid < maxDist * 0.85f && dMid < bestScore)
                {
                    bestScore = dMid;
                    snappedGroundPos = new Vector3(c2.x, aimPt.y, c2.y);
                    snapTag = "🔗 DUVAR ORTASINA KİLİTLİ";
                    snappedWallAxisYawDeg = wallYaw;
                    found = true;
                }

                // Duvar Hattina T-Birlesim Izdusumu
                float proj = Vector2.Dot(a2 - c2, d2);
                if (Mathf.Abs(proj) <= halfL - 0.25f)
                {
                    Vector2 onLine = c2 + d2 * proj;
                    float perp = Vector2.Distance(a2, onLine);
                    if (perp < 0.70f && perp + 0.18f < bestScore)
                    {
                        bestScore = perp + 0.18f;
                        snappedGroundPos = new Vector3(onLine.x, aimPt.y, onLine.y);
                        snapTag = "🔗 DUVAR HATTINA T-BİRLEŞİM";
                        snappedWallAxisYawDeg = wallYaw;
                        found = true;
                    }
                }
            }

            return found;
        }

        private bool TrySnapToExistingPostXZ(Vector3 aimPt, float maxDist, out Vector3 snappedGroundPos)
        {
            snappedGroundPos = aimPt;
            float best = maxDist;
            bool found = false;
            for (int i = 0; i < _nodes.Count; i++)
            {
                if (_nodes[i].Spec.Kind != BlueprintPieceKind.Post) continue;
                var sp = _nodes[i].Spec;
                float gY = sp.IsGrounded ? (sp.Position.Y - sp.LengthM * 0.5f + sp.PlannedEmbedDepthM) : aimPt.y;
                Vector3 g = new Vector3(sp.Position.X, gY, sp.Position.Z);
                float d = Vector2.Distance(new Vector2(aimPt.x, aimPt.z), new Vector2(g.x, g.z));
                if (d < best)
                {
                    best = d;
                    snappedGroundPos = g;
                    found = true;
                }
            }
            return found;
        }

        private BlueprintStabilityTier EvaluatePreviewBatch(
            List<PreviewNodeItem> batch, out BlueprintFailureReason primaryReason, out int estStabilityPct)
        {
            primaryReason = BlueprintFailureReason.None;
            estStabilityPct = 100;
            if (batch.Count == 0) return BlueprintStabilityTier.SafeGreen;

            int existing = _nodes.Count;
            int total = existing + batch.Count;
            var specs = new BlueprintNodeSpec[total];
            for (int i = 0; i < existing; i++) specs[i] = _nodes[i].Spec;
            for (int i = 0; i < batch.Count; i++)
            {
                var s = batch[i].Spec;
                s.Id = _nextNodeId + (uint)i + 1000u;
                specs[existing + i] = s;
            }

            var evals = new BlueprintNodeEvaluation[total];
            BlueprintPlanSummary sum = TimberBlueprintStructuralAnalyzer.AnalyzePlan(specs, evals);
            estStabilityPct = sum.OverallStabilityPct;

            BlueprintStabilityTier worst = BlueprintStabilityTier.GroundedBlue;
            for (int i = existing; i < total; i++)
            {
                if (evals[i].Tier > worst && evals[i].Tier != BlueprintStabilityTier.BuiltSolid)
                {
                    worst = evals[i].Tier;
                    if (evals[i].Reason != BlueprintFailureReason.None) primaryReason = evals[i].Reason;
                }
            }
            if (primaryReason == BlueprintFailureReason.None) primaryReason = sum.PrimaryFailure;
            return worst;
        }

        private void CommitPreviewBatch(List<PreviewNodeItem> batch)
        {
            int maxBayUsed = _nextWallBayId - 1;
            for (int i = 0; i < batch.Count; i++)
            {
                BlueprintNodeSpec spec = batch[i].Spec;
                spec.Id = _nextNodeId++;
                int bayId = batch[i].WallBayId;
                if (bayId > maxBayUsed) maxBayUsed = bayId;
                var node = new PlacedBlueprintNode { Spec = spec, WallBayId = bayId, SlotRoleHash32 = batch[i].SlotRoleHash32 };
                _nodes.Add(node);
            }
            _nextWallBayId = maxBayUsed + 1;
            ReanalyzeAllPlacedNodes();
            _hologramDirty = true;
        }

        private void ReanalyzeAllPlacedNodes()
        {
            int n = _nodes.Count;
            if (n == 0)
            {
                LastSummary = default;
                LastAnalyzeMs = 0.0;
                _hologramDirty = true;
                return;
            }

            long t0 = Stopwatch.GetTimestamp();
            if (_analyzeSpecsBuf.Length < n)
            {
                int nextCap = Math.Max(n, _analyzeSpecsBuf.Length * 2);
                _analyzeSpecsBuf = new BlueprintNodeSpec[nextCap];
                _analyzeEvalsBuf = new BlueprintNodeEvaluation[nextCap];
            }
            for (int i = 0; i < n; i++) _analyzeSpecsBuf[i] = _nodes[i].Spec;

            LastSummary = TimberBlueprintStructuralAnalyzer.AnalyzePlan(
                new ReadOnlySpan<BlueprintNodeSpec>(_analyzeSpecsBuf, 0, n),
                new Span<BlueprintNodeEvaluation>(_analyzeEvalsBuf, 0, n));

            int loggedFails = 0;
            for (int i = 0; i < n; i++)
            {
                _nodes[i].Eval = _analyzeEvalsBuf[i];
                if (_analyzeEvalsBuf[i].WillCollapse && loggedFails < 6)
                {
                    loggedFails++;
                    var sp = _nodes[i].Spec;
                    var ev = _analyzeEvalsBuf[i];
                    Debug.LogWarning($"[PLANNER-CONTRACT][COLLAPSE] Id={sp.Id} Kind={sp.Kind} Reason={ev.Reason} Len={sp.LengthM:F2}m Stress01={ev.StressRatio01:F2}");
                }
            }
            LastAnalyzeMs = (Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency;
            ApplyLayeredNodeVisibility();
            _hologramDirty = true;
        }

        private static bool IsTemporaryPrepElementKind(PlanElementKind kind)
            => SchoolStagingStageFilter.IsTemporarySupportElement(kind);

        private static float ResolveSyncMatchToleranceM(BlueprintPieceKind bpKind, PlanElementKind elemKind)
        {
            if (bpKind == BlueprintPieceKind.Post || SchoolStagingStageFilter.IsVerticalColumnElement(elemKind))
            {
                return 0.35f;
            }

            if (bpKind == BlueprintPieceKind.RoofSlope ||
                elemKind == PlanElementKind.Rafter ||
                elemKind == PlanElementKind.RoofSheathing)
            {
                return 0.55f;
            }

            return 0.42f;
        }

        private bool HasAnyBuiltDagDependent(int dagNodeId, int maxDepth = 3)
        {
            if (maxDepth <= 0) return false;
            ReadOnlySpan<int> deps = DependencyDag.GetDependents(dagNodeId);
            for (int k = 0; k < deps.Length; k++)
            {
                int depId = deps[k];
                ref readonly BlueprintDagNode depNode = ref DependencyDag.GetNode(depId);
                if (depNode.State == DagNodeState.Built)
                {
                    return true;
                }
                if (maxDepth > 1 && HasAnyBuiltDagDependent(depId, maxDepth - 1))
                {
                    return true;
                }
            }
            return false;
        }

        private void SatisfyTemporaryPrerequisitesForBuiltNode(int dagNodeId, int maxDepth, ref bool anyChanged)
        {
            if (maxDepth <= 0) return;
            ReadOnlySpan<int> prereqs = DependencyDag.GetPrerequisites(dagNodeId);
            for (int k = 0; k < prereqs.Length; k++)
            {
                int prereqId = prereqs[k];
                ref readonly BlueprintDagNode pre = ref DependencyDag.GetNode(prereqId);
                bool isPrep = pre.Layer == DagLayer.L0_FoundationPit || IsTemporaryPrepElementKind(pre.ElementKind);
                if (isPrep)
                {
                    if (pre.State != DagNodeState.Built && DependencyDag.MarkBuilt(prereqId, allowForceFromLocked: true))
                    {
                        if ((uint)pre.BlueprintNodeIndex < (uint)_nodes.Count)
                        {
                            _nodes[pre.BlueprintNodeIndex].Spec.IsBuilt = true;
                        }
                        anyChanged = true;
                    }
                    else if ((uint)pre.BlueprintNodeIndex < (uint)_nodes.Count && !_nodes[pre.BlueprintNodeIndex].Spec.IsBuilt)
                    {
                        _nodes[pre.BlueprintNodeIndex].Spec.IsBuilt = true;
                        anyChanged = true;
                    }
                }

                if (maxDepth > 1 && (isPrep || pre.ElementKind == PlanElementKind.RebarCage))
                {
                    SatisfyTemporaryPrerequisitesForBuiltNode(prereqId, maxDepth - 1, ref anyChanged);
                }
            }
        }

        public void SyncBuiltNodesFromWorld(
            Stage1RigidTimberBridge bridge,
            Stage1TimberInteriorController? interiorCtrl = null,
            Stage1MatterCrystalAndMiningController? feedbackCtrl = null)
        {
            if (IsDrawingModeActive || bridge == null) return;

            bool anyChanged = false;
            int builtCount = 0;
            int permanentTotal = 0;
            int permanentBuilt = 0;
            int tempSkipped = 0;
            int unstrippedTempInWorld = 0;

            if (DependencyDag.NodeCount > 0)
            {
                // Faz R4 / R7.5: 0.35s uzlastirma dongusu — HEM L0 (IsSoilPitReady) HEM L1..L4c (HasStaticPieceMatchingBlueprint)
                // Gecici hazirlik/kalip dugumlerini (L0_FoundationPit, FormworkPanel, ShoringProp, ArchCenteringFrame)
                // kalici yapi dugumlerinden ayirarak kalip sokumu veya direk dikimi sonrasi plan tamamlanmasini bloke etmez.
                int dagNodeCount = DependencyDag.NodeCount;
                for (int d = 0; d < dagNodeCount; d++)
                {
                    BlueprintDagNode dn = DependencyDag.GetNode(d);

                    if (dn.Layer == DagLayer.L0_FoundationPit)
                    {
                        bool childDependentBuilt = HasAnyBuiltDagDependent(dn.NodeId, maxDepth: 3);
                        if (childDependentBuilt)
                        {
                            if (dn.State != DagNodeState.Built && DependencyDag.MarkBuilt(dn.NodeId, allowForceFromLocked: true))
                            {
                                anyChanged = true;
                            }
                            tempSkipped++;
                        }
                        else if (_cachedChunksForUi != null)
                        {
                            long t0 = Stopwatch.GetTimestamp();
                            bool pitReady = IsSoilPitReady(_cachedChunksForUi, bridge, ToUnity(dn.WorldPosition), 0.45f);
                            if (pitReady && dn.State == DagNodeState.ReadyToDig)
                            {
                                if (DependencyDag.MarkBuilt(dn.NodeId))
                                {
                                    double evalMs = (Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency;
                                    EmitDagContractEventLog("PitDug", dn.NodeId, dn.Layer, DependencyDag.LastUnlockedCount, evalMs);
                                    anyChanged = true;
                                }
                            }
                            else if (!pitReady && dn.State == DagNodeState.Built)
                            {
                                if (DependencyDag.MarkUnbuilt(dn.NodeId))
                                {
                                    anyChanged = true;
                                }
                            }
                            if (DependencyDag.GetNode(d).State != DagNodeState.Built)
                            {
                                tempSkipped++;
                            }
                        }
                        else if (dn.State != DagNodeState.Built)
                        {
                            tempSkipped++;
                        }
                        continue;
                    }

                    int bpIdx = dn.BlueprintNodeIndex;
                    if ((uint)bpIdx >= (uint)_nodes.Count) continue;
                    PlacedBlueprintNode nd = _nodes[bpIdx];

                    bool isTempNode = IsTemporaryPrepElementKind(nd.ElementKind) || IsTemporaryPrepElementKind(dn.ElementKind);
                    bool dagWasBuilt = dn.State == DagNodeState.Built;
                    bool isAlreadyBuilt = nd.Spec.IsBuilt || dagWasBuilt;
                    float matchTolM = ResolveSyncMatchToleranceM(nd.Spec.Kind, nd.ElementKind);
                    Vector3 queryPos = ToUnity(nd.Spec.Position);

                    // Ust uste yigili duvar siralarinda (WallLog / MasonryWallBlock) 0.42m toleransi korurken
                    // alt/ust komsu sira veya farkli katlarla sahte dikey Y cakismasini onle.
                    if (!isAlreadyBuilt &&
                        dn.Layer == DagLayer.L2a_WallLog &&
                        (nd.ElementKind == PlanElementKind.WallLog || nd.ElementKind == PlanElementKind.MasonryWallBlock))
                    {
                        bool hasBuiltLowerCourse = false;
                        ReadOnlySpan<int> prereqs = DependencyDag.GetPrerequisites(dn.NodeId);
                        for (int k = 0; k < prereqs.Length; k++)
                        {
                            ref readonly BlueprintDagNode pre = ref DependencyDag.GetNode(prereqs[k]);
                            if (pre.Layer == DagLayer.L2a_WallLog && pre.State == DagNodeState.Built)
                            {
                                hasBuiltLowerCourse = true;
                                break;
                            }
                        }

                        bool hasBuiltUpperOrPlate = false;
                        ReadOnlySpan<int> deps = DependencyDag.GetDependents(dn.NodeId);
                        for (int k = 0; k < deps.Length; k++)
                        {
                            ref readonly BlueprintDagNode dep = ref DependencyDag.GetNode(deps[k]);
                            if ((dep.Layer == DagLayer.L2a_WallLog || dep.Layer == DagLayer.L2b_FloorBeamOrPlate) &&
                                dep.State == DagNodeState.Built)
                            {
                                hasBuiltUpperOrPlate = true;
                                break;
                            }
                        }

                        float wallCourseShiftY = nd.ElementKind == PlanElementKind.MasonryWallBlock
                            ? (nd.Spec.HalfExtents.Y > 0.11f ? 0.30f : 0.16f)
                            : 0.28f;
                        if (hasBuiltLowerCourse && !hasBuiltUpperOrPlate)
                        {
                            queryPos.y += wallCourseShiftY;
                        }
                        else if (!hasBuiltLowerCourse && hasBuiltUpperOrPlate)
                        {
                            queryPos.y -= wallCourseShiftY;
                        }
                        else if (hasBuiltLowerCourse && hasBuiltUpperOrPlate)
                        {
                            matchTolM = nd.ElementKind == PlanElementKind.MasonryWallBlock ? 0.14f : 0.16f;
                        }
                    }

                    bool matched = bridge.HasStaticPieceMatchingBlueprint(
                        queryPos,
                        nd.Spec.Kind,
                        toleranceM: matchTolM);

                    // Kalip / dikme / kemer kalibi sokuldugunde uzerindeki kalici yapi zaten insa edildiyse dugumu geri sarma!
                    bool effectiveMatched = matched || (isTempNode && HasAnyBuiltDagDependent(dn.NodeId, maxDepth: 3));

                    if (effectiveMatched != nd.Spec.IsBuilt || effectiveMatched != dagWasBuilt)
                    {
                        long t0 = Stopwatch.GetTimestamp();
                        nd.Spec.IsBuilt = effectiveMatched;
                        if (effectiveMatched)
                        {
                            if (DependencyDag.MarkBuilt(dn.NodeId, allowForceFromLocked: true))
                            {
                                double evalMs = (Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency;
                                EmitDagContractEventLog("PieceBuilt", dn.NodeId, dn.Layer, DependencyDag.LastUnlockedCount, evalMs);
                            }
                        }
                        else
                        {
                            if (DependencyDag.MarkUnbuilt(dn.NodeId))
                            {
                                double evalMs = (Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency;
                                EmitDagContractEventLog("PieceUnbuilt", dn.NodeId, dn.Layer, 0, evalMs);
                            }
                        }
                        anyChanged = true;
                    }

                    if (effectiveMatched && !isTempNode)
                    {
                        SatisfyTemporaryPrerequisitesForBuiltNode(dn.NodeId, maxDepth: 3, ref anyChanged);
                    }

                    if (nd.Spec.IsBuilt) builtCount++;
                    if (isTempNode)
                    {
                        if (!matched) tempSkipped++;
                        else if (nd.ElementKind == PlanElementKind.FormworkPanel ||
                                 nd.ElementKind == PlanElementKind.ShoringProp ||
                                 nd.ElementKind == PlanElementKind.ArchCenteringFrame)
                        {
                            unstrippedTempInWorld++;
                        }
                    }
                    else
                    {
                        permanentTotal++;
                        if (nd.Spec.IsBuilt) permanentBuilt++;
                    }
                }
            }
            else
            {
                // Geriye donuk yedek (eski [F2] vb. DAG'siz planlar)
                for (int i = 0; i < _nodes.Count; i++)
                {
                    var nd = _nodes[i];
                    bool isTempNode = IsTemporaryPrepElementKind(nd.ElementKind);
                    float matchTolM = ResolveSyncMatchToleranceM(nd.Spec.Kind, nd.ElementKind);
                    bool matched = bridge.HasStaticPieceMatchingBlueprint(
                        ToUnity(nd.Spec.Position),
                        nd.Spec.Kind,
                        toleranceM: matchTolM);
                    if (matched != nd.Spec.IsBuilt)
                    {
                        nd.Spec.IsBuilt = matched;
                        anyChanged = true;
                    }
                    if (nd.Spec.IsBuilt) builtCount++;
                    if (isTempNode)
                    {
                        if (!matched) tempSkipped++;
                        else if (nd.ElementKind == PlanElementKind.FormworkPanel ||
                                 nd.ElementKind == PlanElementKind.ShoringProp ||
                                 nd.ElementKind == PlanElementKind.ArchCenteringFrame)
                        {
                            unstrippedTempInWorld++;
                        }
                    }
                    else
                    {
                        permanentTotal++;
                        if (nd.Spec.IsBuilt) permanentBuilt++;
                    }
                }
            }

            // Kapi / Pencere & Somine rehberlerini karsilik gelen gercek nesne konuldugunda veya cevre duvar tamamlandiginda otomatik kaldir
            for (int i = _openingMarkers.Count - 1; i >= 0; i--)
            {
                var om = _openingMarkers[i];
                bool removeMarker = false;
                if (interiorCtrl != null)
                {
                    InteriorFixtureKind expectedFixture = om.IsWindow
                        ? InteriorFixtureKind.WindowShutter
                        : InteriorFixtureKind.HingedDoor;
                    if (interiorCtrl.HasFixtureNearWorld(om.BayBase, expectedFixture, 2.35f))
                        removeMarker = true;
                }
                if (!removeMarker && om.WallBayId > 0)
                {
                    int bayTotal = 0, bayBuilt = 0;
                    for (int n = 0; n < _nodes.Count; n++)
                    {
                        if (_nodes[n].WallBayId != om.WallBayId) continue;
                        bayTotal++;
                        if (_nodes[n].Spec.IsBuilt) bayBuilt++;
                    }
                    if (bayTotal > 0 && bayBuilt >= bayTotal && builtCount >= Mathf.CeilToInt(_nodes.Count * 0.85f))
                        removeMarker = true;
                }
                if (removeMarker)
                {
                    _openingMarkerPool.Add(om);
                    _openingMarkers.RemoveAt(i);
                    _hologramDirty = true;
                }
            }

            if (_hasAutoHouseFireplaceCorner && interiorCtrl != null &&
                interiorCtrl.HasFixtureNearWorld(_autoHouseFireplacePos, InteriorFixtureKind.StoneFireplaceWithChimney, 1.85f))
            {
                _hasAutoHouseFireplaceCorner = false;
                _hologramDirty = true;
            }

            if (anyChanged)
            {
                RefreshSummaryBuiltCountLightweight();
                _hologramDirty = true;
                _lastCrosshairLabelHash = int.MinValue;
            }
            SyncBuiltArchitectLaddersToSiteRig();

            // Faz R7.5 (BUG-2) & Dalga Q2.3 (QA-AK-18): Kalici yapi elemanlarinin tamami insa edildiginde,
            // sokulmemis gecici kalip/dikme kalmamissa plan hayaletlerini & HUD'i tamamen temizle!
            bool allNodesBuilt = _nodes.Count > 0 && builtCount >= _nodes.Count;
            bool allPermanentBuilt = permanentTotal > 0 && permanentBuilt >= permanentTotal;
            if ((allNodesBuilt || allPermanentBuilt) && unstrippedTempInWorld == 0)
            {
                int totalNodesBeforeClear = _nodes.Count;
                ClearAllNodes(keepUndoHistory: false);
                _cachedBridgeForUi?.SyncBuiltArchitectLaddersToSiteRigCtrl(SiteRigControllerRef);
                ExitDrawingMode(_cachedArchitectCam);
                _awaitingAutoShellConfirm = false;
                _awaitingAutoRoofConfirm = false;
                LastHudHint = "✅ Bina planı %100 tamamlandı — plan hayaletleri temizlendi!";
                if (feedbackCtrl != null) feedbackCtrl.LastFeedbackText = LastHudHint;
                RevisionDiagnosticLogger.LogEvent(
                    "[R7.5-PLAN-COMPLETE]",
                    nameof(SyncBuiltNodesFromWorld),
                    $"permanentBuilt={permanentBuilt} permanentTotal={permanentTotal} tempSkipped={tempSkipped} totalBuilt={builtCount} totalNodes={totalNodesBeforeClear}");
            }
            else if (allPermanentBuilt && unstrippedTempInWorld > 0)
            {
                LastHudHint = $"✅ Kalıcı yapı tamamlandı — kalan {unstrippedTempInWorld} geçici kalıp/dikmeyi [K] ile sökerek planı kapatın!";
            }
        }

        private void ClearRegisteredPlannerArchLadders(Stage1TimberSiteRigController? rigCtrl = null)
        {
            Stage1TimberSiteRigController? target = rigCtrl ?? SiteRigControllerRef;
            if (target != null)
            {
                for (int i = 0; i < _registeredArchLadderTokenCount; i++)
                {
                    target.UnregisterArchitectLadderVolume(_registeredArchLadderTokens[i]);
                }
            }
            Array.Clear(_registeredArchLadderTokens, 0, _registeredArchLadderTokens.Length);
            _registeredArchLadderTokenCount = 0;
        }

        public void SyncBuiltArchitectLaddersToSiteRig(Stage1TimberSiteRigController? rigCtrl = null)
        {
            Stage1TimberSiteRigController? target = rigCtrl ?? SiteRigControllerRef;
            if (target == null) return;

            ClearRegisteredPlannerArchLadders(target);

            bool anyStairwellMatched = false;
            float storyH = ModularPlanGraph.StoryHeightM;
            for (int i = 0; i < ModularPlanGraph.Stairwells.Count && _registeredArchLadderTokenCount < _registeredArchLadderTokens.Length; i++)
            {
                ModularStairwellSpec st = ModularPlanGraph.Stairwells[i];
                if (!st.IsValid || st.StairKind != ModularStairKind.VerticalLadderHatch) continue;

                System.Numerics.Vector2 wallDir2 = (st.Direction4 & 3) switch
                {
                    0 => new System.Numerics.Vector2(0f, 1f),
                    1 => new System.Numerics.Vector2(1f, 0f),
                    2 => new System.Numerics.Vector2(0f, -1f),
                    _ => new System.Numerics.Vector2(-1f, 0f)
                };
                System.Numerics.Vector2 c0Mid = ModularBuildingPlanGraph.CellToLocalCenterXZ(st.OriginCell);
                System.Numerics.Vector2 ladderXZ = c0Mid + wallDir2 * 0.50f;
                float lowerBaseY = ModularPlanGraph.BaseGroundY + st.FromStory * storyH;
                SysVec3 baseW = ModularPlanGraph.LocalToWorld3D(new SysVec3(ladderXZ.X, lowerBaseY, ladderXZ.Y));
                Vector3 baseWorld = new Vector3(baseW.X, baseW.Y, baseW.Z);

                bool isBuilt = false;
                for (int n = 0; n < _nodes.Count; n++)
                {
                    PlacedBlueprintNode node = _nodes[n];
                    if (!node.Spec.IsBuilt || node.ElementKind != PlanElementKind.VerticalLadderHatch) continue;
                    if (node.StoryIndex != st.FromStory) continue;
                    float dx = node.Spec.Position.X - baseWorld.x;
                    float dz = node.Spec.Position.Z - baseWorld.z;
                    if (dx * dx + dz * dz <= 0.95f * 0.95f)
                    {
                        isBuilt = true;
                        break;
                    }
                }

                if (!isBuilt) continue;
                anyStairwellMatched = true;
                float yawDeg = ModularPlanGraph.PrimaryYawRad * Mathf.Rad2Deg + (((st.Direction4 ^ 2) & 3) * 90f);
                uint token = 0x504C0000u ^ ((uint)(st.FromStory & 0xF) << 20) ^
                             (((uint)(st.OriginCell.X + 512) & 0x3FFu) << 10) ^
                             ((uint)(st.OriginCell.Z + 512) & 0x3FFu);
                if (token == 0u) token = 0x504C0001u;
                if (target.RegisterOrUpdateArchitectLadderVolume(token, baseWorld, yawDeg, storyH))
                {
                    _registeredArchLadderTokens[_registeredArchLadderTokenCount++] = token;
                }
            }

            if (anyStairwellMatched) return;

            // Yedek yol: BlueprintNode icinde dogrudan IsBuilt olan VerticalLadderHatch dugumlerini grupla (0-GC)
            int groupCount = 0;
            Array.Clear(_ladderFallbackCountsScratch, 0, _ladderFallbackCountsScratch.Length);
            for (int n = 0; n < _nodes.Count; n++)
            {
                PlacedBlueprintNode node = _nodes[n];
                if (!node.Spec.IsBuilt || node.ElementKind != PlanElementKind.VerticalLadderHatch) continue;

                Vector3 p = ToUnity(node.Spec.Position);
                int matchGrp = -1;
                for (int g = 0; g < groupCount; g++)
                {
                    if (_ladderFallbackStoryScratch[g] != node.StoryIndex) continue;
                    Vector3 avg = _ladderFallbackSumPosScratch[g] / _ladderFallbackCountsScratch[g];
                    float dx = p.x - avg.x;
                    float dz = p.z - avg.z;
                    if (dx * dx + dz * dz <= 0.45f * 0.45f)
                    {
                        matchGrp = g;
                        break;
                    }
                }

                if (matchGrp < 0)
                {
                    if (groupCount >= 16) continue;
                    matchGrp = groupCount++;
                    _ladderFallbackSumPosScratch[matchGrp] = p;
                    _ladderFallbackMinYScratch[matchGrp] = p.y;
                    _ladderFallbackMaxYScratch[matchGrp] = p.y;
                    _ladderFallbackStoryScratch[matchGrp] = node.StoryIndex;
                    _ladderFallbackCountsScratch[matchGrp] = 1;
                    Vector3 fwd = ToUnity(node.Spec.Rotation) * Vector3.forward;
                    fwd.y = 0f;
                    _ladderFallbackYawScratch[matchGrp] = fwd.sqrMagnitude > 1e-4f
                        ? Mathf.Atan2(fwd.x, fwd.z) * Mathf.Rad2Deg
                        : 0f;
                }
                else
                {
                    _ladderFallbackSumPosScratch[matchGrp] += p;
                    _ladderFallbackCountsScratch[matchGrp]++;
                    if (p.y < _ladderFallbackMinYScratch[matchGrp]) _ladderFallbackMinYScratch[matchGrp] = p.y;
                    if (p.y > _ladderFallbackMaxYScratch[matchGrp]) _ladderFallbackMaxYScratch[matchGrp] = p.y;
                }
            }

            for (int g = 0; g < groupCount && _registeredArchLadderTokenCount < _registeredArchLadderTokens.Length; g++)
            {
                Vector3 avg = _ladderFallbackSumPosScratch[g] / _ladderFallbackCountsScratch[g];
                float baseY = _ladderFallbackMinYScratch[g] - 0.28f;
                float heightM = Mathf.Max(storyH, _ladderFallbackMaxYScratch[g] - baseY + 0.15f);
                uint token = 0x504CF000u + (uint)g;
                if (target.RegisterOrUpdateArchitectLadderVolume(token, new Vector3(avg.x, baseY, avg.z), _ladderFallbackYawScratch[g], heightM))
                {
                    _registeredArchLadderTokens[_registeredArchLadderTokenCount++] = token;
                }
            }
        }

        private int FindAimedWallBayId(
            Vector3 rayOrigin, Vector3 rayDir, float maxDist,
            out Vector3 bayCenterBase, out Quaternion bayRot, out float baySpan)
        {
            int bestBay = -1;
            float bestDist = maxDist;
            bayCenterBase = Vector3.zero;
            bayRot = Quaternion.identity;
            baySpan = 2.6f;

            for (int i = 0; i < _nodes.Count; i++)
            {
                if (_nodes[i].Spec.Kind != BlueprintPieceKind.WallLog || _nodes[i].WallBayId <= 0) continue;
                Vector3 c = ToUnity(_nodes[i].Spec.Position);
                float proj = Vector3.Dot(c - rayOrigin, rayDir);
                if (proj < 0.3f || proj > bestDist) continue;
                Vector3 closest = rayOrigin + rayDir * proj;
                if (Vector3.Distance(closest, c) <= Mathf.Max(0.95f, _nodes[i].Spec.LengthM * 0.45f))
                {
                    bestDist = proj;
                    bestBay = _nodes[i].WallBayId;
                }
            }

            if (bestBay > 0)
            {
                float minY = float.MaxValue;
                Vector3 pos = Vector3.zero;
                for (int i = 0; i < _nodes.Count; i++)
                {
                    if (_nodes[i].WallBayId == bestBay && _nodes[i].Spec.Kind == BlueprintPieceKind.WallLog)
                    {
                        if (_nodes[i].Spec.Position.Y < minY)
                        {
                            minY = _nodes[i].Spec.Position.Y;
                            pos = ToUnity(_nodes[i].Spec.Position);
                            bayRot = ToUnity(_nodes[i].Spec.Rotation);
                            baySpan = _nodes[i].Spec.LengthM;
                        }
                    }
                }
                bayCenterBase = new Vector3(pos.x, minY - 0.32f, pos.z);
            }
            return bestBay;
        }

        private bool TryRemoveAimedBlueprintNode(Vector3 rayOrigin, Vector3 rayDir, float maxDist, out string feedback)
        {
            feedback = string.Empty;
            Vector3 rDir = rayDir.sqrMagnitude > 1e-6f ? rayDir.normalized : Vector3.forward;
            int bestIdx = -1;
            float bestDist = maxDist;
            for (int i = 0; i < _nodes.Count; i++)
            {
                ref readonly BlueprintNodeSpec sp = ref _nodes[i].Spec;
                Vector3 c = ToUnity(_nodes[i].Spec.Position);
                if (sp.Kind is BlueprintPieceKind.FloorDeck or BlueprintPieceKind.RoofSlope)
                {
                    Quaternion invRot = Quaternion.Inverse(ToUnity(sp.Rotation));
                    Vector3 lo = invRot * (rayOrigin - c);
                    Vector3 ld = invRot * rDir;
                    Vector3 ext = new Vector3(
                        Mathf.Max(0.25f, sp.HalfExtents.X),
                        Mathf.Max(0.18f, sp.HalfExtents.Y + 0.10f),
                        Mathf.Max(0.25f, sp.HalfExtents.Z));
                    if (TryIntersectLocalBox(lo, ld, ext, bestDist, out float hitDist))
                    {
                        bestDist = hitDist;
                        bestIdx = i;
                    }
                    continue;
                }

                float proj = Vector3.Dot(c - rayOrigin, rDir);
                if (proj < 0.2f || proj > bestDist) continue;
                Vector3 closest = rayOrigin + rDir * proj;
                float hitRad = Mathf.Max(0.60f, sp.LengthM * 0.38f);
                if (Vector3.Distance(closest, c) <= hitRad)
                {
                    bestDist = proj;
                    bestIdx = i;
                }
            }
            if (bestIdx < 0) return false;

            PushUndoSnapshot();
            int bayId = _nodes[bestIdx].WallBayId;
            if (bayId > 0 && _nodes[bestIdx].Spec.Kind == BlueprintPieceKind.WallLog)
            {
                int removed = 0;
                for (int i = _nodes.Count - 1; i >= 0; i--)
                {
                    if (_nodes[i].WallBayId == bayId && _nodes[i].Spec.Kind != BlueprintPieceKind.Post)
                    {
                        _nodes.RemoveAt(i);
                        removed++;
                    }
                }
                ReanalyzeAllPlacedNodes();
                _hologramDirty = true;
                feedback = $"🗑️ Duvar bölümü #{bayId} ({removed} parça) plandan silindi!";
                return true;
            }

            string lbl = GetKindLabel(_nodes[bestIdx].Spec.Kind);
            _nodes.RemoveAt(bestIdx);
            ReanalyzeAllPlacedNodes();
            _hologramDirty = true;
            feedback = $"🗑️ Plandan {lbl} silindi! Kalan: {_nodes.Count} parça";
            return true;
        }

        private static bool TryIntersectLocalBox(Vector3 lo, Vector3 ld, Vector3 halfExt, float maxDist, out float hitDist)
        {
            hitDist = 0f;
            float tMin = 0.1f;
            float tMax = maxDist;
            for (int ax = 0; ax < 3; ax++)
            {
                float o = ax == 0 ? lo.x : (ax == 1 ? lo.y : lo.z);
                float d = ax == 0 ? ld.x : (ax == 1 ? ld.y : ld.z);
                float e = ax == 0 ? halfExt.x : (ax == 1 ? halfExt.y : halfExt.z);
                if (Mathf.Abs(d) < 1e-6f)
                {
                    if (o < -e || o > e) return false;
                }
                else
                {
                    float invD = 1f / d;
                    float t1 = (-e - o) * invD;
                    float t2 = (e - o) * invD;
                    if (t1 > t2) (t1, t2) = (t2, t1);
                    if (t1 > tMin) tMin = t1;
                    if (t2 < tMax) tMax = t2;
                    if (tMin > tMax) return false;
                }
            }
            hitDist = tMin;
            return hitDist >= 0.1f && hitDist <= maxDist;
        }

        private void RenderOpeningHighlightPreview(Vector3 bayBase, Quaternion bayLogRot, float baySpan, bool isWindow)
        {
            _hasOpeningPreviewVisual = true;
            _openingPreviewBase = bayBase;
            _openingPreviewRot = bayLogRot;
            _openingPreviewSpan = baySpan;
            _openingPreviewIsWindow = isWindow;
            _hologramDirty = true;
        }

        private void SpawnPermanentOpeningMarker(int wallBayId, Vector3 bayBase, Quaternion bayLogRot, float baySpan, bool isWindow)
        {
            OpeningMarkerVisual om = RentOpeningMarker();
            om.WallBayId = wallBayId;
            om.IsWindow = isWindow;
            om.BayBase = bayBase;
            om.BayRot = bayLogRot;
            om.BaySpan = baySpan;
            _openingMarkers.Add(om);
            _hologramDirty = true;
        }

        private static Vector3 ResolveAimGroundPoint(
            UnityEngine.Camera cam, Transform playerTr,
            Stage1MatterCrystalAndMiningController miningCtrl,
            Dictionary<(int cx, int cz), uint[]>? worldChunks)
        {
            if (miningCtrl.HasAimHit && miningCtrl.AimHit.distance <= 14.0f)
                return miningCtrl.AimHit.point;

            Vector3 origin = cam.transform.position;
            Vector3 dir = cam.transform.forward;
            float groundY = SampleGroundY(playerTr.position.x, playerTr.position.z, playerTr.position.y, worldChunks);
            if (dir.y < -0.05f)
            {
                float t = Mathf.Clamp((groundY - origin.y) / dir.y, 1.5f, 14.0f);
                return origin + dir * t;
            }
            Vector3 fwdFlat = new Vector3(dir.x, 0f, dir.z);
            if (fwdFlat.sqrMagnitude < 1e-4f) fwdFlat = Vector3.forward;
            fwdFlat.Normalize();
            Vector3 p = playerTr.position + fwdFlat * 5.0f;
            p.y = SampleGroundY(p.x, p.z, groundY, worldChunks);
            return p;
        }

        private static float SampleGroundY(float wx, float wz, float refY, Dictionary<(int cx, int cz), uint[]>? worldChunks)
        {
            if (Stage1LogArchCartController.TryRaycastRenderedTerrainY(wx, wz, refY + 2.5f, out float meshY))
                return meshY;
            if (worldChunks == null) return refY;
            int ix = Mathf.FloorToInt(wx);
            int iz = Mathf.FloorToInt(wz);
            int cx = ix >> 4;
            int cz = iz >> 4;
            if (!worldChunks.TryGetValue((cx, cz), out uint[]? vox) || vox == null) return refY;
            int lx = ix - (cx << 4);
            int lz = iz - (cz << 4);
            int maxY = Mathf.Clamp(Mathf.FloorToInt(refY) + 4, 2, (vox.Length >> 8) - 2);
            for (int y = maxY; y >= 1; y--)
            {
                uint cell = vox[(y << 8) | (lz << 4) | lx];
                byte mat = VoxelBitUtility.GetMaterialId(cell);
                if (mat != MaterialIdCatalog.Air && !Stage1LogArchCartController.IsTreeOrVerticalObstacleVoxel(cell))
                    return y + 0.50f;
            }
            return refY;
        }

        private void RefreshAutoHouseHearthGuideVisual()
        {
            _hologramDirty = true;
        }

        private void RenderPreviewBatch(List<PreviewNodeItem> batch, BlueprintStabilityTier tier)
        {
            _hasFpsPreviewVisual = batch.Count > 0;
            _fpsPreviewTier = tier;
            _hologramDirty = true;
        }

        // =========================================================================
        // 0-GC 3-AGIRLIKLI (<= 6 DRAWCALL) INSTANCED HOLOGRAM + ALTIN CUKUR HALKASI RENDERER
        // 0 Node GameObject, 0 Leaked Mesh, 2 Paylasimli Material, 2 Birim Mesh, 0 B/kare GC!
        // =========================================================================
        private enum HologramBucket : byte
        {
            LockedGhost = 0,    // 0.08 buz-mavisi (FPS Locked makro siluet / Cutaway)
            ReadyEmerald = 1,   // 0.28 zumrut-camgobegi (FPS ReadyToBuild / Izometrik gecerli yapi)
            ToolMatchGold = 2,  // 0.42 +- 0.08 altin nabiz (FPS ToolMatch / Izometrik secili-tutamac-onizleme)
            InvalidRed = 3,     // 0.38 kirmizi (Gecersiz zemin / Cokme riski)
            Count = 4
        }

        private static readonly int ShaderBaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ShaderColorId = Shader.PropertyToID("_Color");

        private Material? _sharedSolidMat;
        private Material? _sharedLineMat;
        private Mesh? _unitBoxMesh;
        private Mesh? _unitOctCylMesh;
        private Mesh? _lineMesh;
        private MaterialPropertyBlock? _hologramMpb;
        private bool _hologramDirty = true;

        private readonly List<Matrix4x4>[] _boxBuckets = CreateMatrixBuckets((int)HologramBucket.Count);
        private readonly List<Matrix4x4>[] _cylBuckets = CreateMatrixBuckets((int)HologramBucket.Count);
        private readonly Matrix4x4[] _instChunkMatrices = new Matrix4x4[1023];
        private readonly Vector4[] _instChunkColors = new Vector4[1023];

        private readonly List<Vector3> _lineVerts = new(8192);
        private readonly List<Color32> _lineColors = new(8192);
        private readonly List<int> _lineIndices = new(8192);

        private static List<Matrix4x4>[] CreateMatrixBuckets(int count)
        {
            var arr = new List<Matrix4x4>[count];
            for (int i = 0; i < count; i++) arr[i] = new List<Matrix4x4>(128);
            return arr;
        }

        private void EnsureHologramResources()
        {
            if (_sharedSolidMat == null)
            {
                Shader? sh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
                if (sh != null)
                {
                    _sharedSolidMat = new Material(sh)
                    {
                        name = "PlannerHologramSolidInstancedMat",
                        enableInstancing = true,
                        renderQueue = 3000,
                        hideFlags = HideFlags.HideAndDontSave
                    };
                    if (_sharedSolidMat.HasProperty("_Surface")) _sharedSolidMat.SetFloat("_Surface", 1f);
                    if (_sharedSolidMat.HasProperty("_Blend")) _sharedSolidMat.SetFloat("_Blend", 0f);
                    if (_sharedSolidMat.HasProperty("_SrcBlend")) _sharedSolidMat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                    if (_sharedSolidMat.HasProperty("_DstBlend")) _sharedSolidMat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                    if (_sharedSolidMat.HasProperty("_ZWrite")) _sharedSolidMat.SetInt("_ZWrite", 0);
                    if (_sharedSolidMat.HasProperty("_Cull")) _sharedSolidMat.SetInt("_Cull", (int)CullMode.Back);
                    _sharedSolidMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                    _sharedSolidMat.color = new Color(0.16f, 0.90f, 0.62f, 0.28f);
                    if (_sharedSolidMat.HasProperty(ShaderBaseColorId))
                        _sharedSolidMat.SetColor(ShaderBaseColorId, new Color(0.16f, 0.90f, 0.62f, 0.28f));
                }
            }

            if (_sharedLineMat == null)
            {
                Shader? lineSh = Shader.Find("Sprites/Default") ?? Shader.Find("Universal Render Pipeline/Unlit");
                if (lineSh != null)
                {
                    _sharedLineMat = new Material(lineSh)
                    {
                        name = "PlannerHologramOutlineLinesMat",
                        color = Color.white,
                        renderQueue = 3010,
                        hideFlags = HideFlags.HideAndDontSave
                    };
                    if (_sharedLineMat.HasProperty(ShaderBaseColorId))
                        _sharedLineMat.SetColor(ShaderBaseColorId, Color.white);
                }
            }

            if (_unitBoxMesh == null)
            {
                _unitBoxMesh = BuildUnitBoxMesh();
            }

            if (_unitOctCylMesh == null)
            {
                _unitOctCylMesh = BuildUnitOctCylinderMesh();
            }

            if (_lineMesh == null)
            {
                _lineMesh = new Mesh
                {
                    name = "PlannerHologramContourLines",
                    indexFormat = IndexFormat.UInt32,
                    hideFlags = HideFlags.HideAndDontSave
                };
                _lineMesh.MarkDynamic();
            }

            _hologramMpb ??= new MaterialPropertyBlock();
        }

        private void DisposeHologramResources()
        {
            if (_sharedSolidMat != null) { UnityEngine.Object.Destroy(_sharedSolidMat); _sharedSolidMat = null; }
            if (_sharedLineMat != null) { UnityEngine.Object.Destroy(_sharedLineMat); _sharedLineMat = null; }
            if (_unitBoxMesh != null) { UnityEngine.Object.Destroy(_unitBoxMesh); _unitBoxMesh = null; }
            if (_unitOctCylMesh != null) { UnityEngine.Object.Destroy(_unitOctCylMesh); _unitOctCylMesh = null; }
            if (_lineMesh != null) { UnityEngine.Object.Destroy(_lineMesh); _lineMesh = null; }
            for (int b = 0; b < (int)HologramBucket.Count; b++)
            {
                _boxBuckets[b].Clear();
                _cylBuckets[b].Clear();
            }
            _lineVerts.Clear();
            _lineColors.Clear();
            _lineIndices.Clear();
            _hologramDirty = true;
        }

        public void RenderHologramInLateUpdate(UnityEngine.Camera? cam, ArchitectSiteCameraController? architectCam = null)
        {
            bool hasAnything =
                IsDrawingModeActive ||
                _nodes.Count > 0 ||
                _macroVolumes.Count > 0 ||
                DependencyDag.NodeCount > 0 ||
                ModularPlanGraph.OccupiedCells.Count > 0 ||
                _openingMarkers.Count > 0 ||
                _hasFpsPreviewVisual ||
                _hasOpeningPreviewVisual;

            if (!hasAnything)
            {
                LastDrawCallCount = 0;
                return;
            }

            EnsureHologramResources();
            if (_sharedSolidMat == null || _sharedLineMat == null || _unitBoxMesh == null || _unitOctCylMesh == null || _lineMesh == null || _hologramMpb == null)
            {
                return;
            }

            bool isOverhead = architectCam != null && architectCam.IsOverheadActive;
            if (_hologramDirty)
            {
                _hologramDirty = false;
                RebuildHologramBatches(isOverhead);
            }

            int drawCalls = 0;
            // 0-GC altin nabiz animasyonu: 0.42 +- 0.08 (yeniden batch kurmadan!)
            float goldPulseAlpha = IsDrawingModeActive
                ? 0.44f
                : (0.42f + 0.08f * Mathf.Sin(Time.unscaledTime * 5.0f));

            // Pass A — Yari-Saydam Katı Hologram Dolgusu (Graphics.DrawMeshInstanced, <= 5 DC)
            for (int b = 0; b < (int)HologramBucket.Count; b++)
            {
                Color bucketCol = GetSolidColorForBucket((HologramBucket)b, goldPulseAlpha);
                List<Matrix4x4> boxes = _boxBuckets[b];
                if (boxes.Count > 0)
                {
                    drawCalls += DrawBucketInstanced(_unitBoxMesh, boxes, bucketCol);
                }
                List<Matrix4x4> cyls = _cylBuckets[b];
                if (cyls.Count > 0)
                {
                    drawCalls += DrawBucketInstanced(_unitOctCylMesh, cyls, bucketCol);
                }
            }

            // Pass B — Keskin Dis Kontur, Altin Cukur Halkalari & 1.60m Izgara (1 DrawCall, MeshTopology.Lines)
            if (_lineIndices.Count > 0)
            {
                Graphics.DrawMesh(_lineMesh, Matrix4x4.identity, _sharedLineMat, 0, cam, 0, null, false, false, false);
                drawCalls++;
            }

            LastDrawCallCount = drawCalls;

            // Kamera LateUpdate'de izometrik poza oturduktan sonra PlayTest tutamac ekran koordinatlarini logla
            if (isOverhead && cam != null && architectCam != null && _handleRectsDirty && Time.unscaledTime >= _nextHandleRectLogAllowedTime)
            {
                _handleRectsDirty = false;
                _nextHandleRectLogAllowedTime = Time.unscaledTime + 0.10f;
                EmitPlannerHandleRectsLog(cam, architectCam);
            }
        }

        private int DrawBucketInstanced(Mesh mesh, List<Matrix4x4> matrices, Color col)
        {
            int calls = 0;
            int total = matrices.Count;
            Vector4 colV = new Vector4(col.r, col.g, col.b, col.a);
            int offset = 0;
            while (offset < total)
            {
                int count = Math.Min(1023, total - offset);
                for (int i = 0; i < count; i++)
                {
                    _instChunkMatrices[i] = matrices[offset + i];
                    _instChunkColors[i] = colV;
                }
                _hologramMpb!.Clear();
                _hologramMpb.SetColor(ShaderBaseColorId, col);
                _hologramMpb.SetColor(ShaderColorId, col);
                Graphics.DrawMeshInstanced(
                    mesh,
                    0,
                    _sharedSolidMat!,
                    _instChunkMatrices,
                    count,
                    _hologramMpb,
                    ShadowCastingMode.Off,
                    false,
                    0);
                offset += count;
                calls++;
            }
            return calls;
        }

        private void RebuildHologramBatches(bool isOverhead)
        {
            for (int b = 0; b < (int)HologramBucket.Count; b++)
            {
                _boxBuckets[b].Clear();
                _cylBuckets[b].Clear();
            }
            _lineVerts.Clear();
            _lineColors.Clear();
            _lineIndices.Clear();

            LastVisiblePosts = 0;
            LastVisibleWalls = 0;
            LastVisibleRoofs = 0;

            bool allBuilt = !IsDrawingModeActive && _nodes.Count > 0 && LastSummary.TotalPieces > 0 && LastSummary.BuiltPieces >= LastSummary.TotalPieces;
            if (allBuilt)
            {
                UploadLineMeshZeroGc();
                return;
            }

            // 1) [N] IZOMETRIK PLANLAMA MODU: Moduler Makro Hacimler (gercek 0.24m kalaslar!) + V Rising Kesit + 1.60m Izgara
            if (IsDrawingModeActive)
            {
                EmitIsometricModularHologram(isOverhead);
            }
            else if (DependencyDag.NodeCount > 0)
            {
                // 2A) FPS INSA MODU (REAKTIF DAG): 3-Agirlikli Hologram + Altin Cukur Halkalari (<= 6 DrawCall!)
                EmitDagFpsNodesToHologram();

                for (int m = 0; m < _openingMarkers.Count; m++)
                {
                    var om = _openingMarkers[m];
                    Color32 col = om.IsWindow ? new Color32(45, 232, 255, 42) : new Color32(255, 206, 48, 42);
                    EmitOpeningFrameLines(om.BayBase, om.BayRot, om.BaySpan, om.IsWindow, col);
                }
            }
            else if (_nodes.Count > 0)
            {
                // 2B) FPS INSA MODU (Eski [F2] DAG'siz plan geriye donuk yedek)
                EmitLegacyFpsNodesToHologram(forceAllVivid: false);

                for (int m = 0; m < _openingMarkers.Count; m++)
                {
                    var om = _openingMarkers[m];
                    Color32 col = om.IsWindow ? new Color32(45, 232, 255, 190) : new Color32(255, 206, 48, 205);
                    EmitOpeningFrameLines(om.BayBase, om.BayRot, om.BaySpan, om.IsWindow, col);
                }
            }

            // 3) Somine kosesi yer rehberi
            if (_hasAutoHouseFireplaceCorner)
            {
                Vector3 fpCenter = _autoHouseFireplacePos + Vector3.up * 0.06f;
                Quaternion fpRot = Quaternion.Euler(0f, _refAxisYawDeg, 0f);
                EmitBoxOutlineLines(fpCenter, fpRot, new Vector3(0.74f, 0.03f, 0.62f), new Color32(255, 146, 42, 230));
            }

            // 4) Bekleyen FPS onizleme (Oto Cati onayi vb.)
            if (_hasFpsPreviewVisual && _previewItems.Count > 0)
            {
                HologramBucket pb = TierToBucket(_fpsPreviewTier);
                Color32 pLineCol = GetLineColorForBucket(pb, 235);
                for (int i = 0; i < _previewItems.Count; i++)
                {
                    BlueprintNodeSpec sp = _previewItems[i].Spec;
                    Vector3 pos = ToUnity(sp.Position);
                    Quaternion rot = ToUnity(sp.Rotation);
                    Vector3 he = ResolveSpecHalfExtents(in sp);
                    bool isCyl = sp.Kind is BlueprintPieceKind.Post or BlueprintPieceKind.WallLog or BlueprintPieceKind.FloorBeam or BlueprintPieceKind.RidgeOrTieBeam;
                    Matrix4x4 trs = Matrix4x4.TRS(pos, rot, he * 2f);
                    if (isCyl)
                    {
                        _cylBuckets[(int)pb].Add(trs);
                        EmitOctCylinderOutlineLines(pos, rot, he, pLineCol);
                    }
                    else
                    {
                        _boxBuckets[(int)pb].Add(trs);
                        EmitBoxOutlineLines(pos, rot, he, pLineCol);
                    }
                }
            }

            if (_hasOpeningPreviewVisual)
            {
                Color32 col = _openingPreviewIsWindow ? new Color32(50, 238, 255, 245) : new Color32(255, 214, 48, 245);
                EmitOpeningFrameLines(_openingPreviewBase, _openingPreviewRot, _openingPreviewSpan, _openingPreviewIsWindow, col);
            }

            UploadLineMeshZeroGc();
        }

        private void EmitIsometricModularHologram(bool isOverhead)
        {
            bool cutawayActive = IsUpperStoryCutawayActive;
            float cutawayCeilY = ModularPlanGraph.BaseGroundY + (_activeStoryIndex + 1) * ModularPlanGraph.StoryHeightM;
            bool hasHighlightBay = false;
            ModularWallBay highlightBay = default;
            int targetBayId = _isWallResizeDragging
                ? _resizeWallBayId
                : (_hoveredWallBayId > 0 ? _hoveredWallBayId : _selectedWallBayId);
            if (targetBayId > 0)
            {
                hasHighlightBay = ModularPlanGraph.TryGetWallBay(targetBayId, out highlightBay);
            }

            if (_macroVolumes.Count > 0)
            {
                for (int i = 0; i < _macroVolumes.Count; i++)
                {
                    PlannerMacroVolume vol = _macroVolumes[i];
                    Vector3 pos = new Vector3(vol.Position.X, vol.Position.Y, vol.Position.Z);
                    Quaternion rot = new Quaternion(vol.Rotation.X, vol.Rotation.Y, vol.Rotation.Z, vol.Rotation.W);
                    Vector3 he = new Vector3(
                        Mathf.Max(0.02f, vol.HalfExtents.X),
                        Mathf.Max(0.02f, vol.HalfExtents.Y),
                        Mathf.Max(0.02f, vol.HalfExtents.Z));

                    // V Rising Otomatik Ust-Kat Kesiti: ActiveStory < StoryCount - 1 iken ust katlar %5 siluet cizgisi!
                    bool isColumnKind = vol.Kind is PlanElementKind.Post or PlanElementKind.ConcreteColumn
                        or PlanElementKind.SteelHColumn or PlanElementKind.MasonryPier or PlanElementKind.ShoringProp;
                    bool isWallKind = vol.Kind is PlanElementKind.WallLog or PlanElementKind.MasonryWallBlock;

                    if (cutawayActive && vol.StoryIndex > _activeStoryIndex)
                    {
                        if (isColumnKind || vol.Kind == PlanElementKind.Rafter || vol.Kind == PlanElementKind.RidgeOrTieBeam)
                        {
                            EmitOctCylinderOutlineLines(pos, rot, he, new Color32(130, 205, 235, 20));
                        }
                        else if (isWallKind || vol.Kind == PlanElementKind.ConcreteSlabDeck)
                        {
                            EmitBoxOutlineLines(pos, rot, he, new Color32(130, 205, 235, 18));
                        }
                        continue;
                    }

                    // Kesit modunda zemin katta baslayip ust katlara uzanan surekli direk/kolonlari cutawayCeilY kotundan kirp;
                    // ustte kalan direk bolumu silik siluet olarak solsun (1. kat kesitinde gokyuzune uzayan direk kalmaz!).
                    if (cutawayActive && isColumnKind)
                    {
                        float postBotY = pos.y - he.y;
                        float postTopY = pos.y + he.y;
                        if (postTopY > cutawayCeilY + 0.01f)
                        {
                            float upperBotY = Mathf.Max(postBotY, cutawayCeilY);
                            float upperH = postTopY - upperBotY;
                            if (upperH > 0.04f)
                            {
                                Vector3 upperPos = new Vector3(pos.x, upperBotY + upperH * 0.5f, pos.z);
                                Vector3 upperHe = new Vector3(he.x, upperH * 0.5f, he.z);
                                if (vol.IsCylinder)
                                    EmitOctCylinderOutlineLines(upperPos, rot, upperHe, new Color32(130, 205, 235, 20));
                                else
                                    EmitBoxOutlineLines(upperPos, rot, upperHe, new Color32(130, 205, 235, 20));
                            }

                            float lowerH = cutawayCeilY - postBotY;
                            if (lowerH <= 0.04f)
                            {
                                continue;
                            }
                            pos.y = postBotY + lowerH * 0.5f;
                            he.y = lowerH * 0.5f;
                        }
                    }

                    bool isHighlightedWall =
                        hasHighlightBay &&
                        isWallKind &&
                        vol.StoryIndex == highlightBay.StoryIndex &&
                        HousePlanGraph.DistancePointToSegment(
                            new System.Numerics.Vector2(pos.x, pos.z),
                            highlightBay.WorldA,
                            highlightBay.WorldB) <= 0.45f;

                    // <= 6 DrawCall garantisi: Izometrikte tum gecerli yapi ReadyEmerald (1 cyl + 1 box),
                    // secili/hover duvarlar ToolMatchGold (box), gecersiz alanlar InvalidRed (box)!
                    HologramBucket bucket = isHighlightedWall
                        ? HologramBucket.ToolMatchGold
                        : HologramBucket.ReadyEmerald;

                    Matrix4x4 trs = Matrix4x4.TRS(pos, rot, he * 2f);
                    bool isThinPlank = vol.Kind is PlanElementKind.RoofSheathing or PlanElementKind.FloorPlank
                        or PlanElementKind.VerticalLadderHatch or PlanElementKind.ConcreteSlabDeck;
                    byte lineAlpha = isHighlightedWall ? (byte)255 : (isThinPlank ? (byte)165 : (byte)228);
                    Color32 lineCol = isHighlightedWall
                        ? GetLineColorForBucket(bucket, lineAlpha)
                        : GetSchoolWireColor(vol.Kind, ModularPlanGraph.School, _reinforcedConcreteEmitter.IsSteelFrameVariant, lineAlpha);

                    if (vol.IsCylinder)
                    {
                        _cylBuckets[(int)bucket].Add(trs);
                        EmitOctCylinderOutlineLines(pos, rot, he, lineCol);
                    }
                    else
                    {
                        _boxBuckets[(int)bucket].Add(trs);
                        if (vol.Kind == PlanElementKind.VerticalLadderHatch)
                        {
                            EmitBoxOutlineLines(pos, rot, he, lineCol);
                        }
                        else if (isThinPlank)
                        {
                            EmitTopPlankOutlineLines(pos, rot, he, lineCol);
                        }
                        else
                        {
                            EmitBoxOutlineLines(pos, rot, he, lineCol);
                        }
                    }

                    switch (vol.Kind)
                    {
                        case PlanElementKind.Post:
                        case PlanElementKind.ConcreteColumn:
                        case PlanElementKind.SteelHColumn:
                        case PlanElementKind.MasonryPier:
                            LastVisiblePosts++;
                            break;
                        case PlanElementKind.WallLog:
                        case PlanElementKind.MasonryWallBlock:
                            LastVisibleWalls++;
                            break;
                        case PlanElementKind.Rafter:
                        case PlanElementKind.RoofSheathing:
                        case PlanElementKind.RidgeOrTieBeam:
                        case PlanElementKind.ConcreteSlabDeck:
                            LastVisibleRoofs++;
                            break;
                    }
                }
            }
            else if (_nodes.Count > 0 && ModularPlanGraph.OccupiedCells.Count == 0)
            {
                EmitLegacyFpsNodesToHologram(forceAllVivid: true);
            }

            // Aciklik (kapi/pencere) cerceveleri (aktif katta ve altinda)
            for (int m = 0; m < _openingMarkers.Count; m++)
            {
                var om = _openingMarkers[m];
                if (cutawayActive && om.BayBase.y >= cutawayCeilY - 0.05f) continue;
                Color32 col = om.IsWindow ? new Color32(45, 232, 255, 235) : new Color32(255, 206, 48, 240);
                EmitOpeningFrameLines(om.BayBase, om.BayRot, om.BaySpan, om.IsWindow, col);
            }

            // 1x1 Dik Merdiven Kapagi (VerticalLadderHatch) ust kat bosluk cerceveleri
            Quaternion ladderHatchRot = Quaternion.Euler(0f, ModularPlanGraph.PrimaryYawRad * Mathf.Rad2Deg, 0f);
            float hatchHalf = ModularBuildingPlanGraph.HalfModuleM * 0.48f;
            for (int i = 0; i < ModularPlanGraph.Stairwells.Count; i++)
            {
                ModularStairwellSpec st = ModularPlanGraph.Stairwells[i];
                if (!st.IsValid || st.StairKind != ModularStairKind.VerticalLadderHatch) continue;
                if (cutawayActive && st.FromStory > _activeStoryIndex) continue;
                var midL = ModularBuildingPlanGraph.CellToLocalCenterXZ(st.OriginCell);
                var midW = ModularPlanGraph.LocalToWorldXZ(midL);
                float hatchY = ModularPlanGraph.BaseGroundY + (st.FromStory + 1) * ModularPlanGraph.StoryHeightM + 0.04f;
                EmitTopPlankOutlineLines(
                    new Vector3(midW.X, hatchY, midW.Y),
                    ladderHatchRot,
                    new Vector3(hatchHalf, 0.02f, hatchHalf),
                    new Color32(72, 240, 255, 240));
            }

            // 1.60m Izgara, Gecersiz Arazi Hucreleri, Duvar Boyutlandirma Tutamaclari & Canli Surukleme Onizlemesi
            EmitModularIsometricGridAndPreviews(isOverhead);
        }

        private void EmitDagFpsNodesToHologram()
        {
            ReadOnlySpan<BlueprintDagNode> dagNodes = DependencyDag.Nodes;
            bool holdingShovel = _hasObservedHeldTool && _lastObservedHeldTool == DagRequiredTool.Shovel;
            bool holdingAxe = _hasObservedHeldTool && _lastObservedHeldTool == DagRequiredTool.AxeCarpentry;

            // 1) Locked (yalnizca makro yapisal iskelet: Post, Beam, Ridge/Rafter -> 0.08 dolgu / 0.18 kontur!)
            //    + Built Post uzerinde Balta eldeyse ve hazir WallLog/Beam cocugu varsa altin oluk/zivana vurgusu!
            for (int i = 0; i < dagNodes.Length; i++)
            {
                ref readonly BlueprintDagNode dn = ref dagNodes[i];

                if (dn.State == DagNodeState.Built)
                {
                    if (holdingAxe &&
                        dn.Layer == DagLayer.L1_Post &&
                        (uint)dn.BlueprintNodeIndex < (uint)_nodes.Count &&
                        DependencyDag.DoesPostHaveReadyCarpentryChild(dn.NodeId))
                    {
                        BlueprintNodeSpec sp = _nodes[dn.BlueprintNodeIndex].Spec;
                        Vector3 pos = ToUnity(sp.Position);
                        Quaternion rot = ToUnity(sp.Rotation);
                        Vector3 he = ResolveSpecHalfExtents(in sp);
                        Vector3 collarHe = new Vector3(he.x * 1.12f, he.y, he.z * 1.12f);
                        _cylBuckets[(int)HologramBucket.ToolMatchGold].Add(Matrix4x4.TRS(pos, rot, collarHe * 2f));
                        EmitOctCylinderOutlineLines(pos, rot, collarHe, new Color32(255, 218, 42, 255));
                        LastVisiblePosts++;
                    }
                    continue;
                }

                if (dn.State != DagNodeState.Locked) continue;

                // 150+ kilitli 0.24m cati/doseme kalasini veya her bir kilitli duvar sirasini kafes gibi basma!
                if (dn.Layer != DagLayer.L1_Post &&
                    dn.Layer != DagLayer.L2b_FloorBeamOrPlate &&
                    dn.Layer != DagLayer.L4a_RidgeAndRafter)
                {
                    continue;
                }

                if ((uint)dn.BlueprintNodeIndex >= (uint)_nodes.Count) continue;
                BlueprintNodeSpec lockedSpec = _nodes[dn.BlueprintNodeIndex].Spec;
                Vector3 lPos = ToUnity(lockedSpec.Position);
                Quaternion lRot = ToUnity(lockedSpec.Rotation);
                Vector3 lHe = ResolveSpecHalfExtents(in lockedSpec);

                // Locked makro siluet: yalnizca silindir iskelet -> 1 DrawCall (0.055 buz-mavisi dolgu + hafif kontur)
                _cylBuckets[(int)HologramBucket.LockedGhost].Add(Matrix4x4.TRS(lPos, lRot, lHe * 2f));
                EmitOctCylinderOutlineLines(lPos, lRot, lHe, new Color32(115, 208, 244, 30));
            }

            // Locked makro duvar silueti (yalnizca ust/alt yatay kontur halkalari; direkler uzerinde dikey yigilma yok, 0 ek solid DrawCall!)
            Color32 lockedWallCol = new Color32(115, 208, 244, 28);
            for (int i = 0; i < _macroVolumes.Count; i++)
            {
                PlannerMacroVolume vol = _macroVolumes[i];
                if ((vol.Kind != PlanElementKind.WallLog && vol.Kind != PlanElementKind.MasonryWallBlock) || vol.IsCylinder) continue;
                Vector3 pos = new Vector3(vol.Position.X, vol.Position.Y, vol.Position.Z);
                Quaternion rot = new Quaternion(vol.Rotation.X, vol.Rotation.Y, vol.Rotation.Z, vol.Rotation.W);
                Vector3 he = new Vector3(
                    Mathf.Max(0.02f, vol.HalfExtents.X),
                    Mathf.Max(0.02f, vol.HalfExtents.Y),
                    Mathf.Max(0.02f, vol.HalfExtents.Z));
                EmitBoxHorizontalLoopsOnly(pos, rot, he, lockedWallCol);
            }

            // 2) ReadyList (ReadyToDig: cift altin zemin halkasi | ReadyToBuild: 0.28 zumrut / ToolMatch: 0.42+-0.08 altin nabiz!)
            ReadOnlySpan<int> ready = DependencyDag.ReadyList;
            for (int i = 0; i < ready.Length; i++)
            {
                int nodeId = ready[i];
                ref readonly BlueprintDagNode dn = ref DependencyDag.GetNode(nodeId);

                if (dn.State == DagNodeState.ReadyToDig || dn.Layer == DagLayer.L0_FoundationPit)
                {
                    Vector3 pitPos = ToUnity(dn.WorldPosition) + Vector3.up * 0.06f;
                    Color32 outerCol = holdingShovel
                        ? new Color32(255, 224, 42, 255)
                        : new Color32(246, 186, 36, 215);
                    Color32 innerCol = holdingShovel
                        ? new Color32(255, 242, 118, 255)
                        : new Color32(255, 208, 62, 205);

                    // Cift altin zemin halkasi (r = 0.38m & 0.50m)
                    EmitCircleRingLines(pitPos, 0.38f, 16, innerCol);
                    EmitCircleRingLines(pitPos, 0.50f, 16, outerCol);
                    if (holdingShovel)
                    {
                        AddLineSegment(pitPos + Vector3.left * 0.22f, pitPos + Vector3.right * 0.22f, innerCol);
                        AddLineSegment(pitPos + Vector3.back * 0.22f, pitPos + Vector3.forward * 0.22f, innerCol);
                    }
                    continue;
                }

                if (dn.State != DagNodeState.ReadyToBuild) continue;
                if ((uint)dn.BlueprintNodeIndex >= (uint)_nodes.Count) continue;

                BlueprintNodeSpec sp = _nodes[dn.BlueprintNodeIndex].Spec;
                if (sp.IsBuilt) continue;

                bool isToolMatch = _hasObservedHeldTool &&
                    (dn.PrimaryTool == _lastObservedHeldTool ||
                     (holdingAxe && dn.Layer == DagLayer.L2a_WallLog && dn.NeedsPostGrooveOrMortise));
                HologramBucket bucket = isToolMatch ? HologramBucket.ToolMatchGold : HologramBucket.ReadyEmerald;
                byte lineAlpha = isToolMatch ? (byte)255 : (byte)222;
                Color32 wireCol = isToolMatch
                    ? GetLineColorForBucket(bucket, lineAlpha)
                    : GetSchoolWireColor(dn.ElementKind, ModularPlanGraph.School, _reinforcedConcreteEmitter.IsSteelFrameVariant, lineAlpha);

                Vector3 pos = ToUnity(sp.Position);
                Quaternion rot = ToUnity(sp.Rotation);
                Vector3 he = ResolveSpecHalfExtents(in sp);
                bool isCyl = dn.ElementKind is PlanElementKind.Post or PlanElementKind.WallLog
                    or PlanElementKind.FloorBeam or PlanElementKind.RidgeOrTieBeam
                    or PlanElementKind.Rafter or PlanElementKind.RebarCage or PlanElementKind.ShoringProp
                    || (dn.ElementKind == PlanElementKind.ConcreteColumn && ModularPlanGraph.School != BuildingSchoolPlanKind.ReinforcedConcrete);
                bool isThinPlank = (dn.Layer is DagLayer.L3_FloorDeckOrStair or DagLayer.L4b_RoofPlank or DagLayer.L4c_RidgeCap
                    || dn.ElementKind is PlanElementKind.ConcreteFoundationSlab or PlanElementKind.ConcreteSlabDeck)
                    && dn.ElementKind != PlanElementKind.ShoringProp;

                Matrix4x4 trs = Matrix4x4.TRS(pos, rot, he * 2f);
                if (isCyl)
                {
                    _cylBuckets[(int)bucket].Add(trs);
                    EmitOctCylinderOutlineLines(pos, rot, he, wireCol);
                }
                else
                {
                    _boxBuckets[(int)bucket].Add(trs);
                    if (dn.ElementKind == PlanElementKind.VerticalLadderHatch)
                    {
                        EmitBoxOutlineLines(pos, rot, he, wireCol);
                    }
                    else if (isThinPlank)
                    {
                        EmitTopPlankOutlineLines(pos, rot, he, wireCol);
                    }
                    else
                    {
                        EmitBoxOutlineLines(pos, rot, he, wireCol);
                    }
                }

                switch (dn.ElementKind)
                {
                    case PlanElementKind.Post:
                    case PlanElementKind.ConcreteColumn:
                    case PlanElementKind.SteelHColumn:
                    case PlanElementKind.MasonryPier:
                        LastVisiblePosts++;
                        break;
                    case PlanElementKind.WallLog:
                    case PlanElementKind.MasonryWallBlock:
                        LastVisibleWalls++;
                        break;
                    case PlanElementKind.Rafter:
                    case PlanElementKind.RoofSheathing:
                    case PlanElementKind.RidgeOrTieBeam:
                    case PlanElementKind.ConcreteSlabDeck:
                        LastVisibleRoofs++;
                        break;
                }
            }
        }

        private void EmitLegacyFpsNodesToHologram(bool forceAllVivid)
        {
            for (int i = 0; i < _nodes.Count; i++)
            {
                PlacedBlueprintNode node = _nodes[i];
                if (node.Spec.IsBuilt || node.Eval.Tier == BlueprintStabilityTier.BuiltSolid) continue;

                bool isVivid = forceAllVivid || node.Spec.Kind == BlueprintPieceKind.Post;
                HologramBucket bucket = isVivid ? TierToBucket(node.Eval.Tier) : HologramBucket.LockedGhost;
                byte lineAlpha = isVivid ? (byte)217 : (byte)46;

                Vector3 pos = ToUnity(node.Spec.Position);
                Quaternion rot = ToUnity(node.Spec.Rotation);
                Vector3 he = ResolveSpecHalfExtents(in node.Spec);
                bool isCyl = node.Spec.Kind is BlueprintPieceKind.Post or BlueprintPieceKind.WallLog or BlueprintPieceKind.FloorBeam or BlueprintPieceKind.RidgeOrTieBeam;

                Matrix4x4 trs = Matrix4x4.TRS(pos, rot, he * 2f);
                if (isCyl)
                {
                    _cylBuckets[(int)bucket].Add(trs);
                    EmitOctCylinderOutlineLines(pos, rot, he, GetLineColorForBucket(bucket, lineAlpha));
                }
                else if (isVivid)
                {
                    _boxBuckets[(int)bucket].Add(trs);
                    EmitBoxOutlineLines(pos, rot, he, GetLineColorForBucket(bucket, lineAlpha));
                }
                else
                {
                    EmitBoxOutlineLines(pos, rot, he, GetLineColorForBucket(bucket, lineAlpha));
                }

                if (node.Spec.Kind == BlueprintPieceKind.Post && node.Spec.IsGrounded)
                {
                    float holeY = pos.y - node.Spec.LengthM * 0.5f + node.Spec.PlannedEmbedDepthM + 0.06f;
                    EmitCircleRingLines(new Vector3(pos.x, holeY, pos.z), 0.38f, 16, new Color32(255, 220, 48, 235));
                    EmitCircleRingLines(new Vector3(pos.x, holeY, pos.z), 0.50f, 16, new Color32(255, 190, 32, 215));
                }
            }
        }

        private void EmitModularIsometricGridAndPreviews(bool isOverhead)
        {
            const float step = ModularBuildingPlanGraph.HalfModuleM;
            float baseGroundY = ModularPlanGraph.OccupiedCells.Count > 0 || ModularPlanGraph.WallBays.Count > 0
                ? ModularPlanGraph.BaseGroundY
                : _lastHoverGroundPos.y;
            float planeY = baseGroundY + _activeStoryIndex * ModularPlanGraph.StoryHeightM;
            float lineY = planeY + 0.05f;
            Quaternion yawRot = Quaternion.Euler(0f, ModularPlanGraph.PrimaryYawRad * Mathf.Rad2Deg, 0f);

            // 1) 1.60m Yerel Izgara Cizgileri (aktif calisma duzleminde)
            if (isOverhead)
            {
                CellCoord centerCell = _hasSnappedCell ? _lastSnappedCell : new CellCoord(0, 0);
                const int halfSpan = 6;
                int minX = centerCell.X - halfSpan;
                int maxX = centerCell.X + halfSpan + 1;
                int minZ = centerCell.Z - halfSpan;
                int maxZ = centerCell.Z + halfSpan + 1;
                Color32 gridCol = new Color32(95, 215, 240, 48);

                for (int x = minX; x <= maxX; x++)
                {
                    var pA = ModularPlanGraph.LocalToWorldXZ(new System.Numerics.Vector2(x * step, minZ * step));
                    var pB = ModularPlanGraph.LocalToWorldXZ(new System.Numerics.Vector2(x * step, maxZ * step));
                    AddLineSegment(new Vector3(pA.X, lineY, pA.Y), new Vector3(pB.X, lineY, pB.Y), gridCol);
                }
                for (int z = minZ; z <= maxZ; z++)
                {
                    var pA = ModularPlanGraph.LocalToWorldXZ(new System.Numerics.Vector2(minX * step, z * step));
                    var pB = ModularPlanGraph.LocalToWorldXZ(new System.Numerics.Vector2(maxX * step, z * step));
                    AddLineSegment(new Vector3(pA.X, lineY, pA.Y), new Vector3(pB.X, lineY, pB.Y), gridCol);
                }
            }

            // 2) Gecersiz Arazi Hucreleri (S-05 / S-10 — Kirmizi InvalidRed uyari dolgu + X carpi)
            int gridDim = ModularBuildingPlanGraph.GridDim;
            int ox = ModularPlanGraph.GridOriginX;
            int oz = ModularPlanGraph.GridOriginZ;
            int checkStory = Math.Clamp(_activeStoryIndex, 0, ModularBuildingPlanGraph.MaxStories - 1);
            for (int gz = 0; gz < gridDim; gz++)
            {
                for (int gx = 0; gx < gridDim; gx++)
                {
                    CellCoord cc = new CellCoord(gx + ox, gz + oz);
                    GridCellFlags flags = ModularPlanGraph.GetCellFlags(checkStory, cc) | ModularPlanGraph.GetCellFlags(0, cc);
                    if ((flags & GridCellFlags.InvalidTerrain) == 0) continue;

                    var midL = ModularBuildingPlanGraph.CellToLocalCenterXZ(cc);
                    var midW = ModularPlanGraph.LocalToWorldXZ(midL);
                    Vector3 cPos = new Vector3(midW.X, planeY + 0.08f, midW.Y);
                    Vector3 he = new Vector3(step * 0.48f, 0.05f, step * 0.48f);
                    _boxBuckets[(int)HologramBucket.InvalidRed].Add(Matrix4x4.TRS(cPos, yawRot, he * 2f));
                    EmitTopPlankOutlineLines(cPos, yawRot, he, new Color32(255, 62, 58, 245));
                }
            }

            // 3) Aktif Kat Dis Duvar Bolmesi Tutamaclari (Izgara boyutlandirma + ok gostergesi)
            for (int i = 0; i < ModularPlanGraph.WallBays.Count; i++)
            {
                ModularWallBay bay = ModularPlanGraph.WallBays[i];
                if (bay.StoryIndex != _activeStoryIndex) continue;

                bool isSelectedOrHover = bay.BayId == _hoveredWallBayId || bay.BayId == _selectedWallBayId || bay.BayId == _resizeWallBayId;
                Vector3 pa = new Vector3(bay.WorldA.X, lineY + 0.03f, bay.WorldA.Y);
                Vector3 pb = new Vector3(bay.WorldB.X, lineY + 0.03f, bay.WorldB.Y);
                Color32 edgeCol = isSelectedOrHover
                    ? new Color32(255, 220, 44, 255)
                    : (bay.EdgeKind == ModularEdgeKind.InteriorPartition ? new Color32(95, 235, 195, 210) : new Color32(55, 232, 255, 225));
                AddLineSegment(pa, pb, edgeCol);

                if (bay.EdgeKind == ModularEdgeKind.Exterior && _activeModularTool == ModularPlannerTool.RoomDrag)
                {
                    Vector3 mid = (pa + pb) * 0.5f;
                    Vector3 dir = pb - pa;
                    float len = dir.magnitude;
                    if (len > 0.35f)
                    {
                        dir /= len;
                        Vector3 outward = new Vector3(dir.z, 0f, -dir.x);
                        float sc = isSelectedOrHover ? 1.28f : 1.0f;
                        Quaternion barRot = Quaternion.LookRotation(dir, Vector3.up);
                        Vector3 barPos = mid + Vector3.up * 0.14f;
                        Vector3 barScale = new Vector3(0.18f * sc, 0.16f * sc, Mathf.Min(0.62f, len * 0.30f) * sc);
                        HologramBucket hb = isSelectedOrHover ? HologramBucket.ToolMatchGold : HologramBucket.ReadyEmerald;
                        _boxBuckets[(int)hb].Add(Matrix4x4.TRS(barPos, barRot, barScale));
                        EmitEdgeHandleArrowLines(barPos + Vector3.up * 0.06f, dir, outward, 0.42f * sc, edgeCol);
                    }
                }
            }

            // 4) [1] Oda Surukle Canli Dikdortgen Onizlemesi
            if (_isRoomDragging)
            {
                int minX = Math.Min(_roomDragStartCell.X, _roomDragCurrentCell.X);
                int maxX = Math.Max(_roomDragStartCell.X, _roomDragCurrentCell.X);
                int minZ = Math.Min(_roomDragStartCell.Z, _roomDragCurrentCell.Z);
                int maxZ = Math.Max(_roomDragStartCell.Z, _roomDragCurrentCell.Z);
                if (ModularPlanGraph.OccupiedCells.Count == 0)
                {
                    if (maxX - minX + 1 < 2) maxX = minX + 1;
                    if (maxZ - minZ + 1 < 2) maxZ = minZ + 1;
                }

                float wX = (maxX - minX + 1) * step;
                float wZ = (maxZ - minZ + 1) * step;
                var centerL = new System.Numerics.Vector2((minX + maxX + 1) * 0.5f * step, (minZ + maxZ + 1) * 0.5f * step);
                var centerW = ModularPlanGraph.LocalToWorldXZ(centerL);
                float storyH = ModularPlanGraph.StoryHeightM;
                Vector3 roomPos = new Vector3(centerW.X, planeY + storyH * 0.5f, centerW.Y);
                Vector3 roomHe = new Vector3(wX * 0.5f, storyH * 0.5f, wZ * 0.5f);

                _boxBuckets[(int)HologramBucket.ToolMatchGold].Add(Matrix4x4.TRS(roomPos, yawRot, roomHe * 2f));
                EmitBoxOutlineLines(roomPos, yawRot, roomHe, new Color32(255, 224, 52, 255));
            }
            // 5) [2] Duvar Ciz 90 deg Canli Onizleme
            else if (_isWallLineDragging && !_wallLineStartVert.Equals(_wallLineEndVert))
            {
                var pAL = new System.Numerics.Vector2(_wallLineStartVert.X * step, _wallLineStartVert.Z * step);
                var pBL = new System.Numerics.Vector2(_wallLineEndVert.X * step, _wallLineEndVert.Z * step);
                var pAW = ModularPlanGraph.LocalToWorldXZ(pAL);
                var pBW = ModularPlanGraph.LocalToWorldXZ(pBL);
                Vector3 a3 = new Vector3(pAW.X, planeY, pAW.Y);
                Vector3 b3 = new Vector3(pBW.X, planeY, pBW.Y);
                Vector3 delta = b3 - a3;
                float len = delta.magnitude;
                if (len > 0.25f)
                {
                    float storyH = ModularPlanGraph.StoryHeightM;
                    Vector3 mid = (a3 + b3) * 0.5f + Vector3.up * (storyH * 0.5f);
                    Quaternion rot = Quaternion.LookRotation(delta / len, Vector3.up);
                    Vector3 he = new Vector3(0.14f, storyH * 0.5f, len * 0.5f);
                    _boxBuckets[(int)HologramBucket.ToolMatchGold].Add(Matrix4x4.TRS(mid, rot, he * 2f));
                    EmitBoxOutlineLines(mid, rot, he, new Color32(255, 224, 52, 255));
                }
            }
            // 6) [3] Aciklik/Kapi — Cok katli ic zeminde 13-Basamak Merdiven veya 1x1 Dik Merdiven Onizlemesi
            else if (isOverhead && _hasHoverGround && !IsPointerOverPlannerUi &&
                     _activeModularTool == ModularPlannerTool.OpeningOrStair &&
                     _hoveredWallBayId < 0 &&
                     ModularPlanGraph.StoryCount >= 2 &&
                     _activeStoryIndex < ModularPlanGraph.StoryCount - 1 &&
                     _hasSnappedCell &&
                     ModularPlanGraph.IsCellOccupied(_activeStoryIndex, _lastSnappedCell))
            {
                CellCoord c0 = _lastSnappedCell;
                CellCoord c1Preview = ModularBuildingPlanGraph.StepCellDir4(c0, _stairwellDirection4);
                bool canFitStair = ModularPlanGraph.IsCellOccupied(_activeStoryIndex, c1Preview) &&
                                   ModularPlanGraph.IsCellOccupied(_activeStoryIndex + 1, c0) &&
                                   ModularPlanGraph.IsCellOccupied(_activeStoryIndex + 1, c1Preview);
                bool showVerticalLadder = _selectedStairKind == ModularStairKind.VerticalLadderHatch || !canFitStair;
                var m0 = ModularPlanGraph.LocalToWorldXZ(ModularBuildingPlanGraph.CellToLocalCenterXZ(c0));
                if (showVerticalLadder)
                {
                    float storyH = ModularPlanGraph.StoryHeightM;
                    Vector3 hatchBot = new Vector3(m0.X, planeY + 0.08f, m0.Y);
                    Vector3 hatchTop = new Vector3(m0.X, planeY + storyH + 0.06f, m0.Y);
                    Vector3 hatchHe = new Vector3(step * 0.46f, 0.04f, step * 0.46f);
                    Color32 hatchCol = new Color32(72, 240, 255, 250);
                    _boxBuckets[(int)HologramBucket.ToolMatchGold].Add(Matrix4x4.TRS(hatchTop, yawRot, new Vector3(step * 0.92f, 0.06f, step * 0.92f)));
                    EmitTopPlankOutlineLines(hatchBot, yawRot, hatchHe, hatchCol);
                    EmitTopPlankOutlineLines(hatchTop, yawRot, hatchHe, new Color32(255, 224, 52, 255));

                    System.Numerics.Vector2 wallDir2 = (_stairwellDirection4 & 3) switch
                    {
                        0 => new System.Numerics.Vector2(0f, 1f),
                        1 => new System.Numerics.Vector2(1f, 0f),
                        2 => new System.Numerics.Vector2(0f, -1f),
                        _ => new System.Numerics.Vector2(-1f, 0f)
                    };
                    System.Numerics.Vector2 side2 = new System.Numerics.Vector2(wallDir2.Y, -wallDir2.X);
                    var ladderCenterW = ModularPlanGraph.LocalToWorldXZ(ModularBuildingPlanGraph.CellToLocalCenterXZ(c0) + wallDir2 * 0.50f);
                    var sideW = ModularPlanGraph.LocalToWorldXZ(side2) - ModularPlanGraph.LocalToWorldXZ(System.Numerics.Vector2.Zero);
                    Vector3 sideDir3 = new Vector3(sideW.X, 0f, sideW.Y).normalized;
                    Vector3 ladBase = new Vector3(ladderCenterW.X, planeY + 0.04f, ladderCenterW.Y);
                    Vector3 railLBot = ladBase - sideDir3 * 0.29f;
                    Vector3 railRBot = ladBase + sideDir3 * 0.29f;
                    float railTopY = planeY + storyH + 0.35f;
                    Vector3 railLTop = new Vector3(railLBot.x, railTopY, railLBot.z);
                    Vector3 railRTop = new Vector3(railRBot.x, railTopY, railRBot.z);
                    AddLineSegment(railLBot, railLTop, new Color32(255, 224, 52, 255));
                    AddLineSegment(railRBot, railRTop, new Color32(255, 224, 52, 255));
                    for (int r = 1; r <= 5; r++)
                    {
                        float ry = planeY + (storyH * r / 6f);
                        AddLineSegment(
                            new Vector3(railLBot.x, ry, railLBot.z),
                            new Vector3(railRBot.x, ry, railRBot.z),
                            hatchCol);
                    }
                }
                else
                {
                    CellCoord c1 = ModularBuildingPlanGraph.StepCellDir4(c0, _stairwellDirection4);
                    var m1 = ModularPlanGraph.LocalToWorldXZ(ModularBuildingPlanGraph.CellToLocalCenterXZ(c1));
                    Vector3 p0 = new Vector3(m0.X, planeY + 0.14f, m0.Y);
                    Vector3 p1 = new Vector3(m1.X, planeY + 0.14f, m1.Y);
                    Vector3 dir = (p1 - p0).normalized;
                    Vector3 mid = (p0 + p1) * 0.5f;
                    Quaternion stRot = Quaternion.LookRotation(dir, Vector3.up);
                    Vector3 he = new Vector3(step * 0.46f, 0.12f, step * 0.96f);
                    _boxBuckets[(int)HologramBucket.ToolMatchGold].Add(Matrix4x4.TRS(mid, stRot, he * 2f));
                    EmitBoxOutlineLines(mid, stRot, he, new Color32(255, 224, 52, 255));
                    AddLineSegment(p0 + Vector3.up * 0.18f, p1 + Vector3.up * 0.18f, new Color32(60, 255, 130, 255));
                }
            }
            // 7) Bosta imlec hucre / kose hedef halkasi
            else if (isOverhead && _hasHoverGround && !IsPointerOverPlannerUi && _hasSnappedCell)
            {
                var cellCenterW = ModularPlanGraph.LocalToWorldXZ(ModularBuildingPlanGraph.CellToLocalCenterXZ(_lastSnappedCell));
                Vector3 cellPos = new Vector3(cellCenterW.X, lineY + 0.04f, cellCenterW.Y);
                bool topStoryStairBlocked = _activeModularTool == ModularPlannerTool.OpeningOrStair &&
                                            _hoveredWallBayId < 0 &&
                                            ModularPlanGraph.StoryCount > 1 &&
                                            _activeStoryIndex == ModularPlanGraph.StoryCount - 1 &&
                                            ModularPlanGraph.IsCellOccupied(_activeStoryIndex, _lastSnappedCell);
                Color32 cursorCol = _activeModularTool == ModularPlannerTool.Eraser
                    ? new Color32(255, 82, 62, 245)
                    : (topStoryStairBlocked
                        ? new Color32(255, 196, 48, 245)
                        : new Color32(65, 245, 155, 235));
                EmitTopPlankOutlineLines(cellPos, yawRot, new Vector3(step * 0.49f, 0.01f, step * 0.49f), cursorCol);
            }
        }

        private void UploadLineMeshZeroGc()
        {
            if (_lineMesh == null) return;
            _lineMesh.Clear(false);
            if (_lineVerts.Count > 0 && _lineIndices.Count > 0)
            {
                _lineMesh.SetVertices(_lineVerts);
                _lineMesh.SetColors(_lineColors);
                _lineMesh.SetIndices(_lineIndices, MeshTopology.Lines, 0, true);
                _lineMesh.RecalculateBounds();
            }
        }

        private void AddLineSegment(Vector3 a, Vector3 b, Color32 col)
        {
            int idx = _lineVerts.Count;
            _lineVerts.Add(a);
            _lineVerts.Add(b);
            _lineColors.Add(col);
            _lineColors.Add(col);
            _lineIndices.Add(idx);
            _lineIndices.Add(idx + 1);
        }

        private void EmitTopPlankOutlineLines(Vector3 center, Quaternion rot, Vector3 he, Color32 col)
        {
            Vector3 ax = rot * new Vector3(he.x, 0f, 0f);
            Vector3 ay = rot * new Vector3(0f, he.y, 0f);
            Vector3 az = rot * new Vector3(0f, 0f, he.z);

            Vector3 t0 = center - ax + ay - az;
            Vector3 t1 = center + ax + ay - az;
            Vector3 t2 = center + ax + ay + az;
            Vector3 t3 = center - ax + ay + az;

            AddLineSegment(t0, t1, col);
            AddLineSegment(t1, t2, col);
            AddLineSegment(t2, t3, col);
            AddLineSegment(t3, t0, col);
        }

        private void EmitBoxOutlineLines(Vector3 center, Quaternion rot, Vector3 he, Color32 col)
        {
            Vector3 ax = rot * new Vector3(he.x, 0f, 0f);
            Vector3 ay = rot * new Vector3(0f, he.y, 0f);
            Vector3 az = rot * new Vector3(0f, 0f, he.z);

            Vector3 c000 = center - ax - ay - az;
            Vector3 c100 = center + ax - ay - az;
            Vector3 c110 = center + ax + ay - az;
            Vector3 c010 = center - ax + ay - az;
            Vector3 c001 = center - ax - ay + az;
            Vector3 c101 = center + ax - ay + az;
            Vector3 c111 = center + ax + ay + az;
            Vector3 c011 = center - ax + ay + az;

            AddLineSegment(c000, c100, col);
            AddLineSegment(c100, c110, col);
            AddLineSegment(c110, c010, col);
            AddLineSegment(c010, c000, col);

            AddLineSegment(c001, c101, col);
            AddLineSegment(c101, c111, col);
            AddLineSegment(c111, c011, col);
            AddLineSegment(c011, c001, col);

            AddLineSegment(c000, c001, col);
            AddLineSegment(c100, c101, col);
            AddLineSegment(c110, c111, col);
            AddLineSegment(c010, c011, col);
        }

        private void EmitBoxHorizontalLoopsOnly(Vector3 center, Quaternion rot, Vector3 he, Color32 col)
        {
            Vector3 ax = rot * new Vector3(he.x, 0f, 0f);
            Vector3 ay = rot * new Vector3(0f, he.y, 0f);
            Vector3 az = rot * new Vector3(0f, 0f, he.z);

            Vector3 b0 = center - ax - ay - az;
            Vector3 b1 = center + ax - ay - az;
            Vector3 b2 = center + ax - ay + az;
            Vector3 b3 = center - ax - ay + az;

            AddLineSegment(b0, b1, col);
            AddLineSegment(b1, b2, col);
            AddLineSegment(b2, b3, col);
            AddLineSegment(b3, b0, col);

            Vector3 t0 = center - ax + ay - az;
            Vector3 t1 = center + ax + ay - az;
            Vector3 t2 = center + ax + ay + az;
            Vector3 t3 = center - ax + ay + az;

            AddLineSegment(t0, t1, col);
            AddLineSegment(t1, t2, col);
            AddLineSegment(t2, t3, col);
            AddLineSegment(t3, t0, col);
        }

        private void EmitOctCylinderOutlineLines(Vector3 center, Quaternion rot, Vector3 he, Color32 col)
        {
            const int sides = 8;
            Vector3 ax = rot * new Vector3(he.x, 0f, 0f);
            Vector3 ay = rot * new Vector3(0f, he.y, 0f);
            Vector3 az = rot * new Vector3(0f, 0f, he.z);

            Vector3 prevBot = Vector3.zero;
            Vector3 prevTop = Vector3.zero;
            Vector3 firstBot = Vector3.zero;
            Vector3 firstTop = Vector3.zero;

            for (int i = 0; i < sides; i++)
            {
                float ang = i * (Mathf.PI * 2f / sides);
                float ca = Mathf.Cos(ang);
                float sa = Mathf.Sin(ang);
                Vector3 radial = ax * ca + az * sa;
                Vector3 bot = center - ay + radial;
                Vector3 top = center + ay + radial;
                if (i == 0)
                {
                    firstBot = bot;
                    firstTop = top;
                }
                else
                {
                    AddLineSegment(prevBot, bot, col);
                    AddLineSegment(prevTop, top, col);
                }
                if ((i & 1) == 0)
                {
                    AddLineSegment(bot, top, col);
                }
                prevBot = bot;
                prevTop = top;
            }
            AddLineSegment(prevBot, firstBot, col);
            AddLineSegment(prevTop, firstTop, col);
        }

        private void EmitCircleRingLines(Vector3 center, float radius, int segments, Color32 col)
        {
            Vector3 first = Vector3.zero;
            Vector3 prev = Vector3.zero;
            for (int i = 0; i < segments; i++)
            {
                float a = i * (Mathf.PI * 2f / segments);
                Vector3 pt = new Vector3(center.x + Mathf.Cos(a) * radius, center.y, center.z + Mathf.Sin(a) * radius);
                if (i == 0) first = pt;
                else AddLineSegment(prev, pt, col);
                prev = pt;
            }
            AddLineSegment(prev, first, col);
        }

        private void EmitEdgeHandleArrowLines(Vector3 origin, Vector3 along, Vector3 outward, float armLen, Color32 col)
        {
            Vector3 pOut = origin + outward * armLen;
            Vector3 pIn = origin - outward * armLen;
            AddLineSegment(pIn, pOut, col);

            float head = armLen * 0.36f;
            AddLineSegment(pOut, pOut - outward * head + along * (head * 0.7f), col);
            AddLineSegment(pOut, pOut - outward * head - along * (head * 0.7f), col);
            AddLineSegment(pIn, pIn + outward * head + along * (head * 0.7f), col);
            AddLineSegment(pIn, pIn + outward * head - along * (head * 0.7f), col);
        }

        private void EmitOpeningFrameLines(Vector3 bayBase, Quaternion bayLogRot, float baySpan, bool isWindow, Color32 col)
        {
            Vector3 wallDir = bayLogRot * Vector3.up;
            wallDir.y = 0f;
            if (wallDir.sqrMagnitude < 1e-4f) wallDir = Vector3.right;
            wallDir.Normalize();
            float yaw = Mathf.Atan2(wallDir.x, wallDir.z) * Mathf.Rad2Deg;
            Quaternion frameRot = Quaternion.Euler(0f, yaw, 0f);

            float openW = Mathf.Clamp(baySpan - 0.45f, 1.10f, isWindow ? 1.65f : 1.95f);
            float yBot = isWindow ? 0.80f : 0.05f;
            float yTop = isWindow ? 1.85f : 2.02f;
            float midY = (yBot + yTop) * 0.5f;
            float halfH = (yTop - yBot) * 0.5f;

            EmitBoxOutlineLines(bayBase + Vector3.up * midY, frameRot, new Vector3(0.18f, halfH, openW * 0.5f), col);
        }

        private static Vector3 ResolveSpecHalfExtents(in BlueprintNodeSpec spec)
        {
            Vector3 he = new Vector3(spec.HalfExtents.X, spec.HalfExtents.Y, spec.HalfExtents.Z);
            if (he.sqrMagnitude < 1e-4f)
            {
                he = new Vector3(Mathf.Max(0.08f, spec.DiameterM * 0.5f), Mathf.Max(0.08f, spec.LengthM * 0.5f), Mathf.Max(0.08f, spec.DiameterM * 0.5f));
            }
            return he;
        }

        private static HologramBucket TierToBucket(BlueprintStabilityTier tier) => tier switch
        {
            BlueprintStabilityTier.CriticalRed => HologramBucket.InvalidRed,
            BlueprintStabilityTier.CautionYellow => HologramBucket.ToolMatchGold,
            _ => HologramBucket.ReadyEmerald
        };

        private static Color GetSolidColorForBucket(HologramBucket bucket, float goldPulseAlpha) => bucket switch
        {
            HologramBucket.LockedGhost => new Color(0.32f, 0.78f, 0.96f, 0.055f),
            HologramBucket.ReadyEmerald => new Color(0.16f, 0.90f, 0.62f, 0.28f),
            HologramBucket.ToolMatchGold => new Color(1.00f, 0.84f, 0.18f, goldPulseAlpha),
            HologramBucket.InvalidRed => new Color(0.96f, 0.22f, 0.18f, 0.38f),
            _ => new Color(0.16f, 0.90f, 0.62f, 0.28f)
        };

        private static Color32 GetLineColorForBucket(HologramBucket bucket, byte alpha) => bucket switch
        {
            HologramBucket.LockedGhost => new Color32(115, 208, 244, alpha),
            HologramBucket.ReadyEmerald => new Color32(55, 245, 165, alpha),
            HologramBucket.ToolMatchGold => new Color32(255, 218, 44, alpha),
            HologramBucket.InvalidRed => new Color32(255, 68, 62, alpha),
            _ => new Color32(55, 245, 165, alpha)
        };

        private static Color32 GetSchoolWireColor(PlanElementKind kind, BuildingSchoolPlanKind school, bool isSteelVariant, byte alpha)
        {
            if (kind == PlanElementKind.VerticalLadderHatch)
                return new Color32(72, 240, 255, alpha);

            if (school == BuildingSchoolPlanKind.StoneMasonry)
            {
                return kind switch
                {
                    PlanElementKind.ArchCenteringFrame or PlanElementKind.ArchKeystone or PlanElementKind.ArchVoussoirStone
                        => new Color32(255, 196, 78, alpha), // Kemer & kilit tasi kehribari
                    PlanElementKind.MasonryWallBlock or PlanElementKind.MasonryPier
                        => new Color32(194, 212, 228, alpha), // Yontulmus tas/tugla grisi
                    _ => new Color32(162, 192, 212, alpha)
                };
            }

            if (school == BuildingSchoolPlanKind.ReinforcedConcrete)
            {
                if (isSteelVariant)
                {
                    return kind switch
                    {
                        PlanElementKind.SteelXBrace => new Color32(255, 228, 62, alpha),      // Capraz ruzgar gergisi (sari)
                        PlanElementKind.SteelHColumn => new Color32(72, 232, 255, alpha),     // Celik H-kolon (elektrik camgobegi)
                        PlanElementKind.ConcreteSlabDeck => new Color32(142, 215, 248, alpha), // Oluklu sac tabliye
                        _ => new Color32(96, 218, 245, alpha)
                    };
                }

                return kind switch
                {
                    PlanElementKind.FormworkPanel or PlanElementKind.ShoringProp
                        => new Color32(255, 152, 54, alpha),  // Kalip & teleskopik dikme (turuncu)
                    PlanElementKind.RebarCage => new Color32(240, 118, 62, alpha), // Donati demiri (bakir)
                    PlanElementKind.MasonryWallBlock => new Color32(226, 168, 128, alpha), // Son kat tugla dolgu (terracotta)
                    PlanElementKind.ConcreteFoundationSlab or PlanElementKind.ConcreteColumn or PlanElementKind.ConcreteSlabDeck
                        => new Color32(108, 198, 255, alpha), // Betonarme tasiyici sistem (acik mavi)
                    _ => new Color32(118, 206, 255, alpha)
                };
            }

            if (school == BuildingSchoolPlanKind.LogCabinNotched)
            {
                return kind == PlanElementKind.WallLog
                    ? new Color32(126, 248, 148, alpha) // Canti yatay kutuk yesili
                    : new Color32(76, 238, 168, alpha);
            }

            return new Color32(55, 245, 165, alpha);
        }

        private static void AddOrientedTri(List<Vector3> verts, List<int> tris, int a, int b, int c, Vector3 outwardNormal)
        {
            Vector3 n = Vector3.Cross(verts[b] - verts[a], verts[c] - verts[a]);
            if (Vector3.Dot(n, outwardNormal) >= 0f)
            {
                tris.Add(a); tris.Add(b); tris.Add(c);
            }
            else
            {
                tris.Add(a); tris.Add(c); tris.Add(b);
            }
        }

        private static Mesh BuildUnitBoxMesh()
        {
            var verts = new List<Vector3>(8)
            {
                new(-0.5f, -0.5f, -0.5f),
                new( 0.5f, -0.5f, -0.5f),
                new( 0.5f,  0.5f, -0.5f),
                new(-0.5f,  0.5f, -0.5f),
                new(-0.5f, -0.5f,  0.5f),
                new( 0.5f, -0.5f,  0.5f),
                new( 0.5f,  0.5f,  0.5f),
                new(-0.5f,  0.5f,  0.5f)
            };
            var tris = new List<int>(36);
            void Quad(int a, int b, int c, int d, Vector3 n)
            {
                AddOrientedTri(verts, tris, a, b, c, n);
                AddOrientedTri(verts, tris, a, c, d, n);
            }
            Quad(4, 5, 6, 7, Vector3.forward);
            Quad(1, 0, 3, 2, Vector3.back);
            Quad(0, 4, 7, 3, Vector3.left);
            Quad(5, 1, 2, 6, Vector3.right);
            Quad(3, 7, 6, 2, Vector3.up);
            Quad(0, 1, 5, 4, Vector3.down);

            var mesh = new Mesh { name = "PlannerUnitBox12Tri", hideFlags = HideFlags.HideAndDontSave };
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Mesh BuildUnitOctCylinderMesh()
        {
            const int sides = 8;
            var verts = new List<Vector3>(sides * 2 + 2);
            var tris = new List<int>(sides * 12); // 16 side + 8 top + 8 bottom = 32 tris

            for (int i = 0; i < sides; i++)
            {
                float a = i * (Mathf.PI * 2f / sides);
                float x = Mathf.Cos(a) * 0.5f;
                float z = Mathf.Sin(a) * 0.5f;
                verts.Add(new Vector3(x, -0.5f, z)); // 2*i: bottom
                verts.Add(new Vector3(x,  0.5f, z)); // 2*i+1: top
            }
            int botCenter = verts.Count;
            verts.Add(new Vector3(0f, -0.5f, 0f));
            int topCenter = verts.Count;
            verts.Add(new Vector3(0f, 0.5f, 0f));

            for (int i = 0; i < sides; i++)
            {
                int next = (i + 1) % sides;
                int b0 = i * 2;
                int t0 = i * 2 + 1;
                int b1 = next * 2;
                int t1 = next * 2 + 1;

                Vector3 outN = new Vector3((verts[b0].x + verts[b1].x), 0f, (verts[b0].z + verts[b1].z)).normalized;
                AddOrientedTri(verts, tris, b0, b1, t1, outN);
                AddOrientedTri(verts, tris, b0, t1, t0, outN);
                AddOrientedTri(verts, tris, topCenter, t0, t1, Vector3.up);
                AddOrientedTri(verts, tris, botCenter, b1, b0, Vector3.down);
            }

            var mesh = new Mesh { name = "PlannerUnitOctCyl32Tri", hideFlags = HideFlags.HideAndDontSave };
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private string FormatCommitFeedback(string what) => LastSummary.WillStand
            ? $"📐 {what} plana eklendi! ({_nodes.Count} parça — ✅ AYAKTA KALIR %{LastSummary.OverallStabilityPct})"
            : $"⚠️ {what} eklendi ANCAK ÇÖKME RİSKLİ: {TimberBlueprintStructuralAnalyzer.GetReasonTextTurkish(LastSummary.PrimaryFailure)}";

        private static string FormatTierShort(BlueprintStabilityTier tier, int pct, BlueprintFailureReason reason) => tier switch
        {
            BlueprintStabilityTier.GroundedBlue => "🔵 ZEMİNE GÖMÜLÜ (%100)",
            BlueprintStabilityTier.SafeGreen => $"🟢 AYAKTA KALIR (%{pct})",
            BlueprintStabilityTier.CautionYellow => $"🟡 SINIRDA (%{pct} — {TimberBlueprintStructuralAnalyzer.GetReasonTextTurkish(reason)})",
            _ => $"🔴 ÇÖKER! ({TimberBlueprintStructuralAnalyzer.GetReasonTextTurkish(reason)})"
        };

        public static string GetToolLabel(BlueprintDrawTool tool) => tool switch
        {
            BlueprintDrawTool.WallLine => "🧱 Duvar Hattı (Tıkla-Uzat)",
            BlueprintDrawTool.RectangleRoom => "📐 Dikdörtgen Oda / Ev",
            BlueprintDrawTool.FloorDeckArea => "🪵 Kat Döşemesi",
            BlueprintDrawTool.GableRoofArea => "⛺ Beşik Çatı & Mahya",
            BlueprintDrawTool.DoorOrWindowCut => "🚪 Kapı / Pencere Aç",
            BlueprintDrawTool.SingleSupportPost => "🪵 Tekli Destek Direği",
            BlueprintDrawTool.HipRoofArea => "⛺ Kırma Çatı (4 Eğimli)",
            BlueprintDrawTool.AutoHouseShell => "🏡 Oto Ev Planı (İstenen Boyut)",
            _ => "Plan"
        };

        public static string GetKindLabel(BlueprintPieceKind kind) => kind switch
        {
            BlueprintPieceKind.Post => "Ana Direk",
            BlueprintPieceKind.WallLog => "Duvar Kütüğü",
            BlueprintPieceKind.FloorBeam => "Kat Kirişi",
            BlueprintPieceKind.FloorDeck => "Ahşap Döşeme",
            BlueprintPieceKind.RoofSlope => "Çatı Paneli",
            BlueprintPieceKind.RidgeOrTieBeam => "Mahya Kirişi",
            _ => "Parça"
        };

        public void WriteBinaryState(System.IO.BinaryWriter bw)
        {
            if (bw == null) return;
            bw.Write(_nextNodeId);
            bw.Write(_nextWallBayId);
            bw.Write((byte)_tool);
            bw.Write(_activeStoryIndex);
            bw.Write(_autoIntermediatePosts);
            bw.Write(_cutoutIsWindow);
            bw.Write(_autoHouseIncludeFireplace);
            bw.Write(_hasAutoHouseFireplaceCorner);
            bw.Write(_autoHouseFireplacePos.x);
            bw.Write(_autoHouseFireplacePos.y);
            bw.Write(_autoHouseFireplacePos.z);
            bw.Write(_hasRefAxis);
            bw.Write(_refAxisYawDeg);

            bw.Write(_nodes.Count);
            for (int i = 0; i < _nodes.Count; i++)
            {
                PlacedBlueprintNode n = _nodes[i];
                BlueprintNodeSpec sp = n.Spec;
                bw.Write(sp.Id);
                bw.Write((byte)sp.Kind);
                bw.Write(sp.Position.X); bw.Write(sp.Position.Y); bw.Write(sp.Position.Z);
                bw.Write(sp.Rotation.X); bw.Write(sp.Rotation.Y); bw.Write(sp.Rotation.Z); bw.Write(sp.Rotation.W);
                bw.Write(sp.LengthM);
                bw.Write(sp.DiameterM);
                bw.Write(sp.HalfExtents.X); bw.Write(sp.HalfExtents.Y); bw.Write(sp.HalfExtents.Z);
                bw.Write((byte)sp.Species);
                bw.Write(sp.IsGrounded);
                bw.Write(sp.PlannedEmbedDepthM);
                bw.Write(sp.IsBuilt);
                bw.Write(n.WallBayId);
            }

            bw.Write(_openingMarkers.Count);
            for (int i = 0; i < _openingMarkers.Count; i++)
            {
                OpeningMarkerVisual om = _openingMarkers[i];
                bw.Write(om.WallBayId);
                bw.Write(om.IsWindow);
                bw.Write(om.BayBase.x); bw.Write(om.BayBase.y); bw.Write(om.BayBase.z);
                bw.Write(om.BayRot.x); bw.Write(om.BayRot.y); bw.Write(om.BayRot.z); bw.Write(om.BayRot.w);
                bw.Write(om.BaySpan);
            }
        }

        public void ReadBinaryState(System.IO.BinaryReader br, Stage1RigidTimberBridge? bridge = null)
        {
            if (br == null) return;
            ClearAllNodes();
            _nextNodeId = br.ReadUInt32();
            _nextWallBayId = br.ReadInt32();
            _tool = (BlueprintDrawTool)br.ReadByte();
            _activeStoryIndex = br.ReadInt32();
            _autoIntermediatePosts = br.ReadBoolean();
            _cutoutIsWindow = br.ReadBoolean();
            _autoHouseIncludeFireplace = br.ReadBoolean();
            _hasAutoHouseFireplaceCorner = br.ReadBoolean();
            _autoHouseFireplacePos = new Vector3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle());
            _hasRefAxis = br.ReadBoolean();
            _refAxisYawDeg = br.ReadSingle();

            int nCount = Math.Clamp(br.ReadInt32(), 0, 4096);
            for (int i = 0; i < nCount; i++)
            {
                var sp = new BlueprintNodeSpec
                {
                    Id = br.ReadUInt32(),
                    Kind = (BlueprintPieceKind)br.ReadByte(),
                    Position = new SysVec3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle()),
                    Rotation = new SysQuat(br.ReadSingle(), br.ReadSingle(), br.ReadSingle(), br.ReadSingle()),
                    LengthM = br.ReadSingle(),
                    DiameterM = br.ReadSingle(),
                    HalfExtents = new SysVec3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle()),
                    Species = (TimberWoodSpecies)br.ReadByte(),
                    IsGrounded = br.ReadBoolean(),
                    PlannedEmbedDepthM = br.ReadSingle(),
                    IsBuilt = br.ReadBoolean()
                };
                int bayId = br.ReadInt32();
                var node = new PlacedBlueprintNode { Spec = sp, WallBayId = bayId };
                _nodes.Add(node);
            }

            int omCount = Math.Clamp(br.ReadInt32(), 0, 512);
            for (int i = 0; i < omCount; i++)
            {
                int bayId = br.ReadInt32();
                bool isWin = br.ReadBoolean();
                Vector3 bBase = new Vector3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle());
                Quaternion bRot = new Quaternion(br.ReadSingle(), br.ReadSingle(), br.ReadSingle(), br.ReadSingle());
                float span = br.ReadSingle();
                SpawnPermanentOpeningMarker(bayId, bBase, bRot, span, isWin);
            }

            RefreshAutoHouseHearthGuideVisual();
            if (bridge != null) SyncBuiltNodesFromWorld(bridge);
            ReanalyzeAllPlacedNodes();
        }

        // Alan A (5N1K A.1..A.10): Yuksek kat temel kademesi, 1.0m kazi sutun haritasi ve odenen donati sayaci.
        private FoundationTierSpec _activeFoundationTierSpec = TerrainBedrockProfile.ComputeFoundationTierSpec(2);
        private FoundationPitColumnTracker? _activePitColumnTracker;
        private readonly PaidSurvivalRebarLedger _paidRebarLedger = new();

        public FoundationTierSpec ActiveFoundationTierSpec => _activeFoundationTierSpec;
        public FoundationPitColumnTracker? ActivePitColumnTracker => _activePitColumnTracker;
        public PaidSurvivalRebarLedger PaidRebarLedger => _paidRebarLedger;

        public FoundationTierSpec ConfigureHighRiseFoundationPlan(
            int storyCount,
            StructuralSystemKind requestedSystem,
            float minFootprintDimM,
            int originWx,
            int originWz,
            int widthCols,
            int depthCols,
            float baseGroundY,
            float bedrockDepthM)
        {
            _activeFoundationTierSpec = TerrainBedrockProfile.ComputeFoundationTierSpec(
                storyCount, requestedSystem, minFootprintDimM, bedrockDepthM);
            _activePitColumnTracker = new FoundationPitColumnTracker(
                originWx, originWz, widthCols, depthCols, baseGroundY, _activeFoundationTierSpec.PitDepthM);
            return _activeFoundationTierSpec;
        }

        public bool OnPitTerrainVoxelChanged(int wx, int wz, float newTopTerrainY)
            => _activePitColumnTracker != null && _activePitColumnTracker.OnTerrainVoxelChanged(wx, wz, newTopTerrainY);

        public bool IsActiveFoundationPitReady(out bool hasOverDigWarning, out float overDigM)
        {
            if (_activePitColumnTracker == null)
            {
                hasOverDigWarning = false;
                overDigM = 0f;
                return false;
            }
            return _activePitColumnTracker.IsFoundationPitGateSatisfied(out hasOverDigWarning, out overDigM);
        }

        public void RecordSurvivalRebarPlaced(int story, bool isCreativeMode)
            => _paidRebarLedger.OnSurvivalRebarPlaced(story, isCreativeMode);

        public void RecordRebarRemovedOrDestroyed(int story)
            => _paidRebarLedger.OnRebarRemovedOrDestroyed(story);

        public int ConsumePlanShrinkRebarRefund(int newStoryCount, int oldStoryCount)
            => _paidRebarLedger.ConsumeShrinkRefund(newStoryCount, oldStoryCount);

        private static SysVec3 ToSys(Vector3 v) => new(v.x, v.y, v.z);
        private static SysQuat ToSys(Quaternion q) => new(q.x, q.y, q.z, q.w);
        private static Vector3 ToUnity(SysVec3 v) => new(v.X, v.Y, v.Z);
        private static Quaternion ToUnity(SysQuat q) => new(q.X, q.Y, q.Z, q.W);
    }
}
#endif
