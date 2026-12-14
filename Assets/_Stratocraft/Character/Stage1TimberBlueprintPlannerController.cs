#if UNITY_5_3_OR_NEWER
#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using Stratocraft.Core.Construction;
using Stratocraft.Core.Constants;
using Stratocraft.Core.Modding;
using Stratocraft.Physics.RigidTimber;
using Stratocraft.Voxel.Data;
using Stratocraft.Voxel.Jobs;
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
            public int StoryIndex;
            public bool IsPerimeterKeyAnchor;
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

        private const float StoryHeightM = 2.60f;
        private const float GroundPostHeightM = 3.25f; // 0.65m gomulu + 2.60m 1. kat yuksekligi!
        private const float DefaultPostEmbedM = 0.65f;
        private const float MaxAutoBaySpanM = 3.20f;
        private const float StandardPlankWidthM = 0.24f;
        private const float StandardPlankPitchM = 0.242f;
        private const float StandardPlankThicknessM = 0.045f;
        private const float StandardPlankLengthM = 2.20f;

        private readonly List<PlacedBlueprintNode> _nodes = new(160);
        private readonly List<OpeningMarkerVisual> _openingMarkers = new(16);
        private readonly List<BlueprintUndoSnapshot> _undoStack = new(24);
        private readonly List<PreviewNodeItem> _previewItems = new(64);
        private BlueprintNodeSpec[] _analyzeSpecsBuf = new BlueprintNodeSpec[256];
        private BlueprintNodeEvaluation[] _analyzeEvalsBuf = new BlueprintNodeEvaluation[256];
        private readonly StringBuilder _fpsHudSb = new(256);
        private readonly GUIContent _fpsHudStatusContent = new();
        private readonly GUIContent _fpsHudDiagContent = new();
        private readonly GUIContent _fpsHudCountsContent = new();
        private static readonly GUIContent _fpsHudLegendContent = new("Kök | Güvenli | Sınırda | Çöker | [N] Plan Modu");
        private static readonly GUIContent _fpsHudClearContent = new("Planı Temizle");
        private int _fpsHudCachedNodeCount = -1;
        private int _fpsHudCachedBuilt = -1;
        private int _fpsHudCachedStability = -1;
        private int _fpsHudCachedCollapse = -1;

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
            if (tool == BlueprintDrawTool.DoorOrWindowCut)
            {
                _cutoutIsWindow = windowCut;
            }
            if (storyIdx >= 0 && storyIdx <= 2)
            {
                _activeStoryIndex = storyIdx;
            }
            _hasAnchor = false;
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
            FlushPendingDeferredFullRebuild();
            IsDrawingModeActive = false;
            _hasAnchor = false;
            _hasFpsPreviewVisual = false;
            _hasOpeningPreviewVisual = false;
            _draggingVertexIndex = -1;
            _draggingEdgeIndex = -1;
            _hoveredVertexIndex = -1;
            _hoveredEdgeIndex = -1;
            _connectStartVertexIndex = -1;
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
            bool entering = !IsDrawingModeActive;
            _hasAnchor = false;
            _hasFpsPreviewVisual = false;
            _hasOpeningPreviewVisual = false;

            if (entering)
            {
                IsDrawingModeActive = true;
                float startYaw = cam != null ? cam.transform.eulerAngles.y : playerTr.eulerAngles.y;
                architectCam.Enter(playerTr.position, startYaw);
                OnEnterIsometricArchitectMode();
                miningCtrl.LastFeedbackText = ActivePlanGraph.IsFreePolygonMode
                    ? "Mimar Planlayıcı [1] Serbest Plan: Zemine tıklayarak köşe koy, ilk köşeye tıklayıp kapat!"
                    : "Mimar Planlayıcı [2] Hızlı Ev: Zemine tıklayıp evi yerleştir, köşe/duvar sürükle!";
                Debug.Log($"[PLANNER-CONTRACT][TOGGLE] Enter expected=(Drawing=True,Overhead=True,Cutaway=False,Cursor=None) actual=(Drawing={IsDrawingModeActive},Overhead={architectCam.IsOverheadActive},Cutaway={_enableFloorCutaway},Cursor={Cursor.lockState},FreePoly={ActivePlanGraph.IsFreePolygonMode})");
                if (!IsDrawingModeActive || !architectCam.IsOverheadActive || Cursor.lockState != CursorLockMode.None)
                {
                    Debug.LogError("[PLANNER-CONTRACT][FAIL] EnterIsometric invariant violated!");
                }
            }
            else
            {
                ExitDrawingMode(architectCam);
                ApplyLayeredNodeVisibility();
                miningCtrl.LastFeedbackText = _nodes.Count > 0
                    ? $"Ev planı hazır ({_nodes.Count} parça — {(LastSummary.WillStand ? $"SAĞLAM %{LastSummary.OverallStabilityPct}" : "KRİTİK RİSK")})!"
                    : "Mimar planlayıcı kapatıldı.";
                Debug.Log($"[PLANNER-CONTRACT][TOGGLE] Exit expected=(Drawing=False,Overhead=False,Cursor=Locked) actual=(Drawing={IsDrawingModeActive},Overhead={architectCam.IsOverheadActive},Cursor={Cursor.lockState},Nodes={_nodes.Count})");
            }
        }

        public void SetStoryIndex(int storyIdx, Stage1MatterCrystalAndMiningController? miningCtrl = null)
        {
            _activeStoryIndex = Math.Clamp(storyIdx, 0, 2);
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
            ClearAllNodes();
            DisposeHologramResources();
            IsDrawingModeActive = false;
            _hasAnchor = false;
            _hasFpsPreviewVisual = false;
            _hasOpeningPreviewVisual = false;
        }

        public void ClearAllNodes(bool keepUndoHistory = false)
        {
            _nodes.Clear();
            _openingMarkers.Clear();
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

            // 1) [N]: 3B Ev Plani Cizim Modunu Ac / Kapat (PlayController tarafindan Step oncesinde islenmediyse)
            if (!toggleHandledExternally && !menuOpen && !miningCtrl.IsCrystalActive && Input.GetKeyDown(KeyCode.N))
            {
                if (architectCam != null)
                {
                    ToggleIsometricPlannerMode(playerTr, cam, miningCtrl, architectCam);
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

            // 2) Gercek insaat parcalariyla otomatik ilerleme senkronizasyonu (IsDrawingModeActive == true iken ATLA!)
            if (!IsDrawingModeActive && _nodes.Count > 0 && (rigidTimberBridge.ActivePieceCount != _lastSyncedRealPieceCount || Time.unscaledTime >= _nextSyncTime))
            {
                _nextSyncTime = Time.unscaledTime + 0.35f;
                _lastSyncedRealPieceCount = rigidTimberBridge.ActivePieceCount;
                SyncBuiltNodesFromWorld(rigidTimberBridge, interiorCtrl, miningCtrl);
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
                if (Input.GetKeyDown(KeyCode.Q) || Input.GetKeyDown(KeyCode.Escape))
                {
                    if (Input.GetKeyDown(KeyCode.Q)) ConsumedKeyQThisFrame = true;
                    ExitDrawingMode(architectCam);
                    ApplyLayeredNodeVisibility();
                }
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

                    if (Input.GetKeyDown(KeyCode.Escape) || Input.GetMouseButtonDown(1))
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
                if (_nodes.Count > 0)
                {
                    VisualInventorySlot active = holsterCtrl.InventoryUi.GetActiveHotbarSlot();
                    if (!active.IsEmpty && active.Kind == InventoryItemKind.ToolShovel &&
                        TryFindNearestUnbuiltPost(playerTr.position, 4.5f, out _, out float distM))
                    {
                        LastHudHint = $"⛏️ PLANLI DİREK ÇUKURU ({distM:F1}m yakında) — [Sol Tık] ile mavi çemberin içini kaz!";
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
            _activeStoryIndex = Mathf.Clamp(storyIndex, 0, 2);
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
            _activeStoryIndex = Mathf.Clamp(storyIndex, 0, 2);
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

        /// <summary>
        /// Plandaki siradaki insa edilmemis parcayi yapisal oncelik sirasina gore (Direk -> Sacak/Mahya Kirisi -> Duvar -> Doseme -> Cati) bulur.
        /// Parlayan 3B rehber ve otomatik balta/olcu yardimcisi icin kullanilir (0-GC).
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

            if (_nodes.Count == 0) return false;

            int bestIdx = -1;
            int bestPriority = int.MaxValue;
            float bestDistSq = float.MaxValue;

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
                if (prio < bestPriority || (prio == bestPriority && dSq < bestDistSq))
                {
                    bestPriority = prio;
                    bestDistSq = dSq;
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

            stepHint = stepKind switch
            {
                BlueprintPieceKind.Post =>
                    $"✨ SIRADAKİ ADIM: Parlayan noktaya {stepLengthM:F1}m Ana Direk dik ([Sol Tık] kaz -> [E] dik)!",
                BlueprintPieceKind.FloorBeam =>
                    $"✨ SIRADAKİ ADIM: Parlayan yan kirişe ({stepLengthM:F2}m) iki direğin üstünden [2] Balta ile Zıvana/Oluk açıp kütüğü koy!",
                BlueprintPieceKind.RidgeOrTieBeam =>
                    $"✨ SIRADAKİ ADIM: Orta Tepe (Mahya) Kirişi ({stepLengthM:F2}m) — uzun direklerin tepesine paralel oturt!",
                BlueprintPieceKind.WallLog =>
                    $"✨ SIRADAKİ ADIM: Duvar Kütüğü ({stepLengthM:F2}m) — parlayan yerdeki kütüğü al/kes ve araya sür!",
                BlueprintPieceKind.FloorDeck =>
                    "✨ SIRADAKİ ADIM: [6] Kalas (V: Döşeme) ile kirişlerin üstüne basıp kat döşemesi at!",
                BlueprintPieceKind.RoofSlope =>
                    "✨ SIRADAKİ ADIM: Kalas veya Saz Demeti (V: Eğimli Çatı) alıp parlayan eğimli yamaca Sol Tık yap!",
                _ => "✨ Parlayan hedef noktayı inşa et!"
            };
            return true;
        }

        public BlueprintPlanSummary DrawGableRoofBetween(
            Vector3 cornerA, Vector3 cornerB, int storyIndex,
            Dictionary<(int cx, int cz), uint[]>? worldChunks)
        {
            _activeStoryIndex = Mathf.Clamp(storyIndex, 0, 2);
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
            _activeStoryIndex = Mathf.Clamp(storyIndex, 0, 2);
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

            Vector2 guiMouse = Event.current != null
                ? Event.current.mousePosition
                : new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y);

            float w = 455f;
            float h = 108f;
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
            if (_fpsHudCachedNodeCount != _nodes.Count ||
                _fpsHudCachedBuilt != sum.BuiltPieces ||
                _fpsHudCachedStability != sum.OverallStabilityPct ||
                _fpsHudCachedCollapse != sum.CollapseCount)
            {
                _fpsHudCachedNodeCount = _nodes.Count;
                _fpsHudCachedBuilt = sum.BuiltPieces;
                _fpsHudCachedStability = sum.OverallStabilityPct;
                _fpsHudCachedCollapse = sum.CollapseCount;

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
                    _fpsHudSb.Append("PLAN ÇÖKER! (").Append(sum.CollapseCount).Append(" Kritik | %").Append(sum.OverallStabilityPct).Append(')');
                }
                _fpsHudStatusContent.text = _fpsHudSb.ToString();

                _fpsHudSb.Clear();
                _fpsHudSb.Append(TimberBlueprintStructuralAnalyzer.GetReasonTextTurkish(sum.PrimaryFailure));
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
            if (StratocraftDualInput.DualGuiButton(new Rect(x + w - 122f, y + 74f, 112f, 22f), _fpsHudClearContent))
            {
                ConsumedClickThisFrame = true;
                ClearAllNodes(keepUndoHistory: false);
            }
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

            storyCount = Mathf.Clamp(storyCount, 1, 3);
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
            _activeStoryIndex = Mathf.Clamp(storyCount - 1, 0, 2);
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

        public void SyncBuiltNodesFromWorld(
            Stage1RigidTimberBridge bridge,
            Stage1TimberInteriorController? interiorCtrl = null,
            Stage1MatterCrystalAndMiningController? feedbackCtrl = null)
        {
            if (IsDrawingModeActive) return;

            bool anyChanged = false;
            int builtCount = 0;
            for (int i = 0; i < _nodes.Count; i++)
            {
                var nd = _nodes[i];
                bool matched = bridge.HasStaticPieceMatchingBlueprint(
                    ToUnity(nd.Spec.Position),
                    nd.Spec.Kind,
                    toleranceM: 0.72f);
                if (matched != nd.Spec.IsBuilt)
                {
                    nd.Spec.IsBuilt = matched;
                    anyChanged = true;
                }
                if (nd.Spec.IsBuilt) builtCount++;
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

            if (anyChanged) ReanalyzeAllPlacedNodes();

            // Ev %100 tamamlandiginda plan hayaletlerini tamamen kapat
            if (_nodes.Count > 0 && builtCount >= _nodes.Count)
            {
                ClearAllNodes(keepUndoHistory: false);
                IsDrawingModeActive = false;
                _hasFpsPreviewVisual = false;
                _hasOpeningPreviewVisual = false;
                LastHudHint = "✅ Ev planı %100 tamamlandı — plan hayaletleri temizlendi!";
                if (feedbackCtrl != null) feedbackCtrl.LastFeedbackText = LastHudHint;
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
            _openingMarkers.Add(new OpeningMarkerVisual
            {
                WallBayId = wallBayId,
                IsWindow = isWindow,
                BayBase = bayBase,
                BayRot = bayLogRot,
                BaySpan = baySpan
            });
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
        // 0-GC YARI-SAYDAM HOLOGRAM + KESKIN DIS KONTUR + 3B TUTAMAC RENDERER (LateUpdate)
        // 0 Node GameObject, 0 Leaked Mesh, <= 2 Paylasimli Material, 0 B GC/kare!
        // =========================================================================
        private enum HologramBucket : byte
        {
            AnchorBlue = 0,
            SafeGreen = 1,
            CautionYellow = 2,
            CriticalRed = 3,
            SelectedGold = 4,
            FaintGhost = 5,
            HandleCyan = 6,
            HandleGold = 7,
            HandleGreen = 8,
            Count = 9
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

        private readonly List<Vector3> _lineVerts = new(4096);
        private readonly List<Color32> _lineColors = new(4096);
        private readonly List<int> _lineIndices = new(4096);

        private static List<Matrix4x4>[] CreateMatrixBuckets(int count)
        {
            var arr = new List<Matrix4x4>[count];
            for (int i = 0; i < count; i++) arr[i] = new List<Matrix4x4>(64);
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
                    _sharedSolidMat.color = new Color(0.20f, 0.85f, 0.55f, 0.28f);
                    if (_sharedSolidMat.HasProperty(ShaderBaseColorId))
                        _sharedSolidMat.SetColor(ShaderBaseColorId, new Color(0.20f, 0.85f, 0.55f, 0.28f));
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
                ActivePlanGraph.Vertices.Count > 0 ||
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
            float activeSolidAlpha = IsDrawingModeActive ? 0.28f : 0.32f;

            // Pass A — Yari-Saydam Katı Hologram Dolgusu (Graphics.DrawMeshInstanced)
            for (int b = 0; b < (int)HologramBucket.Count; b++)
            {
                Color bucketCol = GetSolidColorForBucket((HologramBucket)b, activeSolidAlpha);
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

            // Pass B — Keskin Dis Kontur & Tutamac/Lastik-Bant Cizgileri (1 DrawCall, MeshTopology.Lines)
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

            // 1) Izometrik / Planlama Modu: Makro Hacimler + 3B Tutamaclar + Lastik Bant
            if (IsDrawingModeActive)
            {
                if (_macroVolumes.Count > 0)
                {
                    for (int i = 0; i < _macroVolumes.Count; i++)
                    {
                        PlannerMacroVolume vol = _macroVolumes[i];
                        if (_enableFloorCutaway && vol.StoryIndex > _activeStoryIndex)
                        {
                            continue;
                        }

                        Vector3 pos = new Vector3(vol.Position.X, vol.Position.Y, vol.Position.Z);
                        Quaternion rot = new Quaternion(vol.Rotation.X, vol.Rotation.Y, vol.Rotation.Z, vol.Rotation.W);
                        Vector3 he = new Vector3(
                            Mathf.Max(0.02f, vol.HalfExtents.X),
                            Mathf.Max(0.02f, vol.HalfExtents.Y),
                            Mathf.Max(0.02f, vol.HalfExtents.Z));

                        HologramBucket bucket = ResolveMacroVolumeBucket(in vol, pos);
                        Matrix4x4 trs = Matrix4x4.TRS(pos, rot, he * 2f);
                        if (vol.IsCylinder)
                        {
                            _cylBuckets[(int)bucket].Add(trs);
                            EmitOctCylinderOutlineLines(pos, rot, he, GetLineColorForBucket(bucket, 235));
                        }
                        else
                        {
                            _boxBuckets[(int)bucket].Add(trs);
                            EmitBoxOutlineLines(pos, rot, he, GetLineColorForBucket(bucket, 235));
                        }

                        switch (vol.Kind)
                        {
                            case PlanElementKind.Post: LastVisiblePosts++; break;
                            case PlanElementKind.WallLog: LastVisibleWalls++; break;
                            case PlanElementKind.Rafter:
                            case PlanElementKind.RoofSheathing:
                            case PlanElementKind.RidgeOrTieBeam:
                                LastVisibleRoofs++;
                                break;
                        }
                    }
                }
                else if (_nodes.Count > 0 && ActivePlanGraph.Vertices.Count == 0)
                {
                    // Eski FPS aracindan kalma plan dugumleri varsa izometrikte de goster
                    EmitFpsNodesToHologram(forceAllVivid: true);
                }

                // Aciklik (kapi/pencere) konturlari
                for (int m = 0; m < _openingMarkers.Count; m++)
                {
                    var om = _openingMarkers[m];
                    Color32 col = om.IsWindow ? new Color32(45, 232, 255, 235) : new Color32(255, 206, 48, 240);
                    EmitOpeningFrameLines(om.BayBase, om.BayRot, om.BaySpan, om.IsWindow, col);
                }

                // 3B Kose Tutamaclari, Duvar Orta Ok Tutamaclari, Zemin Konturu & Serbest Poligon Lastik Bandi
                EmitIsometricHandlesAndFootprint(isOverhead);
            }
            else if (_nodes.Count > 0)
            {
                // 2) FPS Insa Modu: Kalan insa edilmemis tum ev yumusak siluet (0.10 / 0.30) + aktif asama canli (0.32 / 0.92)!
                EmitFpsNodesToHologram(forceAllVivid: false);

                for (int m = 0; m < _openingMarkers.Count; m++)
                {
                    var om = _openingMarkers[m];
                    Color32 col = om.IsWindow ? new Color32(45, 232, 255, 210) : new Color32(255, 206, 48, 220);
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
                Color32 pLineCol = GetLineColorForBucket(pb, 240);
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

        private void EmitFpsNodesToHologram(bool forceAllVivid)
        {
            int visibleTargetStage = _layerDisplayMode is >= 1 and <= 4
                ? _layerDisplayMode
                : _currentActiveStage;

            for (int i = 0; i < _nodes.Count; i++)
            {
                PlacedBlueprintNode node = _nodes[i];
                if (node.Spec.IsBuilt || node.Eval.Tier == BlueprintStabilityTier.BuiltSolid) continue;

                PlanBuildStage st = node.BuildStage != 0
                    ? node.BuildStage
                    : InferBuildStageForSpec(in node.Spec);

                bool isVivid = forceAllVivid || _layerDisplayMode == 5 || (int)st == visibleTargetStage;
                HologramBucket bucket = isVivid ? TierToBucket(node.Eval.Tier) : HologramBucket.FaintGhost;
                byte lineAlpha = isVivid ? (byte)235 : (byte)76;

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
                else
                {
                    _boxBuckets[(int)bucket].Add(trs);
                    EmitBoxOutlineLines(pos, rot, he, GetLineColorForBucket(bucket, lineAlpha));
                }

                if (node.Spec.Kind == BlueprintPieceKind.Post && node.Spec.IsGrounded && isVivid)
                {
                    float holeY = pos.y - node.Spec.LengthM * 0.5f + node.Spec.PlannedEmbedDepthM + 0.05f;
                    EmitCircleRingLines(new Vector3(pos.x, holeY, pos.z), 0.36f, 12, new Color32(45, 200, 255, 235));
                }

                switch (node.Spec.Kind)
                {
                    case BlueprintPieceKind.Post: LastVisiblePosts++; break;
                    case BlueprintPieceKind.WallLog: LastVisibleWalls++; break;
                    case BlueprintPieceKind.RoofSlope:
                    case BlueprintPieceKind.RidgeOrTieBeam:
                        LastVisibleRoofs++;
                        break;
                }
            }
        }

        private HologramBucket ResolveMacroVolumeBucket(in PlannerMacroVolume vol, Vector3 worldPos)
        {
            if (vol.Kind == PlanElementKind.WallLog)
            {
                int highlightEdge = _draggingEdgeIndex >= 0 ? _draggingEdgeIndex : (_hoveredEdgeIndex >= 0 ? _hoveredEdgeIndex : _selectedWallEdgeIndex);
                if (highlightEdge >= 0 && highlightEdge < ActivePlanGraph.ExteriorEdges.Count)
                {
                    var edge = ActivePlanGraph.ExteriorEdges[highlightEdge];
                    if (edge.VertexA >= 0 && edge.VertexA < ActivePlanGraph.Vertices.Count &&
                        edge.VertexB >= 0 && edge.VertexB < ActivePlanGraph.Vertices.Count)
                    {
                        var a = ActivePlanGraph.Vertices[edge.VertexA].Position;
                        var b = ActivePlanGraph.Vertices[edge.VertexB].Position;
                        float d = HousePlanGraph.DistancePointToSegment(new System.Numerics.Vector2(worldPos.x, worldPos.z), a, b);
                        if (d <= 0.50f)
                        {
                            return HologramBucket.SelectedGold;
                        }
                    }
                }
            }

            if (LastSummary.CollapseCount > 0 || LastSummary.WarningCount > 0)
            {
                BlueprintStabilityTier worst = BlueprintStabilityTier.GroundedBlue;
                bool matchedAny = false;
                float tolXZ = Mathf.Max(0.85f, Mathf.Max(vol.HalfExtents.X, vol.HalfExtents.Z) + 0.35f);
                float tolY = Mathf.Max(0.95f, vol.HalfExtents.Y + 0.35f);
                for (int i = 0; i < _nodes.Count; i++)
                {
                    var nd = _nodes[i];
                    if (nd.Eval.Tier != BlueprintStabilityTier.CriticalRed && nd.Eval.Tier != BlueprintStabilityTier.CautionYellow) continue;
                    float dx = nd.Spec.Position.X - worldPos.x;
                    float dz = nd.Spec.Position.Z - worldPos.z;
                    float dy = Mathf.Abs(nd.Spec.Position.Y - worldPos.y);
                    if (dy <= tolY && (dx * dx + dz * dz) <= tolXZ * tolXZ)
                    {
                        if (!matchedAny || nd.Eval.Tier > worst)
                        {
                            worst = nd.Eval.Tier;
                            matchedAny = true;
                        }
                    }
                }
                if (matchedAny) return TierToBucket(worst);
            }

            return vol.Kind switch
            {
                PlanElementKind.Post => HologramBucket.AnchorBlue,
                PlanElementKind.RidgeOrTieBeam => HologramBucket.AnchorBlue,
                _ => HologramBucket.SafeGreen
            };
        }

        private void EmitIsometricHandlesAndFootprint(bool isOverhead)
        {
            int vCount = ActivePlanGraph.Vertices.Count;
            float baseY = vCount > 0 ? ActivePlanGraph.BaseGroundY : _lastHoverGroundPos.y;
            float lineY = baseY + 0.08f;

            // 1) Zemin Ayak Izi Dis Konturu (kapali veya acik serbest poligon)
            if (ActivePlanGraph.IsPolygonClosed && ActivePlanGraph.ExteriorEdges.Count > 0)
            {
                for (int e = 0; e < ActivePlanGraph.ExteriorEdges.Count; e++)
                {
                    var edge = ActivePlanGraph.ExteriorEdges[e];
                    if (edge.VertexA < 0 || edge.VertexA >= vCount || edge.VertexB < 0 || edge.VertexB >= vCount) continue;
                    var a2 = ActivePlanGraph.Vertices[edge.VertexA].Position;
                    var b2 = ActivePlanGraph.Vertices[edge.VertexB].Position;
                    Vector3 pa = new Vector3(a2.X, lineY, a2.Y);
                    Vector3 pb = new Vector3(b2.X, lineY, b2.Y);

                    bool isDrag = _draggingEdgeIndex == e;
                    bool isHoverOrSel = _hoveredEdgeIndex == e || _selectedWallEdgeIndex == e;
                    Color32 edgeCol = isDrag
                        ? new Color32(48, 255, 112, 255)
                        : (isHoverOrSel ? new Color32(255, 220, 42, 255) : new Color32(48, 232, 255, 240));
                    AddLineSegment(pa, pb, edgeCol);

                    // Duvar orta tutamac cubugu + cift yonlu ok
                    Vector3 mid = (pa + pb) * 0.5f;
                    Vector3 dir = pb - pa;
                    float len = dir.magnitude;
                    if (len > 0.35f)
                    {
                        dir /= len;
                        Vector3 outward = new Vector3(dir.z, 0f, -dir.x);
                        float scale = (isDrag || isHoverOrSel) ? 1.32f : 1.0f;
                        Quaternion barRot = Quaternion.LookRotation(dir, Vector3.up);
                        Vector3 barPos = mid + Vector3.up * 0.16f;
                        Vector3 barScale = new Vector3(0.22f * scale, 0.22f * scale, Mathf.Min(0.72f, len * 0.32f) * scale);
                        HologramBucket hb = isDrag
                            ? HologramBucket.HandleGreen
                            : (isHoverOrSel ? HologramBucket.HandleGold : HologramBucket.HandleCyan);
                        _boxBuckets[(int)hb].Add(Matrix4x4.TRS(barPos, barRot, barScale));
                        EmitEdgeHandleArrowLines(barPos + Vector3.up * 0.08f, dir, outward, 0.48f * scale, edgeCol);
                    }
                }
            }
            else if (vCount > 0)
            {
                // Acik serbest poligon: mevcut kenarlar + yari saydam duvar silueti + canli lastik bant
                Color32 openWallCol = new Color32(55, 238, 255, 245);
                for (int i = 0; i < vCount - 1; i++)
                {
                    var a2 = ActivePlanGraph.Vertices[i].Position;
                    var b2 = ActivePlanGraph.Vertices[i + 1].Position;
                    Vector3 pa = new Vector3(a2.X, lineY, a2.Y);
                    Vector3 pb = new Vector3(b2.X, lineY, b2.Y);
                    AddLineSegment(pa, pb, openWallCol);

                    Vector3 delta = pb - pa;
                    float segLen = delta.magnitude;
                    if (segLen > 0.2f)
                    {
                        Vector3 mid = (pa + pb) * 0.5f;
                        Quaternion segRot = Quaternion.LookRotation(delta / segLen, Vector3.up);
                        float wallH = ActivePlanGraph.StoryHeightM;
                        Vector3 wallCenter = new Vector3(mid.x, baseY + wallH * 0.5f, mid.z);
                        Vector3 wallHe = new Vector3(0.14f, wallH * 0.5f, segLen * 0.5f);
                        _boxBuckets[(int)HologramBucket.SafeGreen].Add(Matrix4x4.TRS(wallCenter, segRot, wallHe * 2f));
                        EmitBoxOutlineLines(wallCenter, segRot, wallHe, new Color32(70, 235, 130, 215));
                    }
                }

                // Ilk kose (Vertex 0) etrafinda >= 3 kose varken parlak yesil manyetik kapatma halkasi!
                if (vCount >= 3)
                {
                    var v0 = ActivePlanGraph.Vertices[0].Position;
                    Vector3 v0Pos = new Vector3(v0.X, lineY + 0.02f, v0.Y);
                    bool nearClose = _hasHoverGround && _isHoveringCloseLoopTarget;
                    Color32 ringCol = nearClose ? new Color32(60, 255, 110, 255) : new Color32(45, 235, 130, 225);
                    EmitCircleRingLines(v0Pos, nearClose ? 0.92f : 0.72f, 20, ringCol);
                    EmitCircleRingLines(v0Pos + Vector3.up * 0.05f, 0.42f, 16, ringCol);
                }

                // Canli lastik-bant cizgisi (son koseden imlec zemin noktasina)
                if (isOverhead && _hasHoverGround && !IsPointerOverPlannerUi)
                {
                    var lastV = ActivePlanGraph.Vertices[vCount - 1].Position;
                    Vector3 pStart = new Vector3(lastV.X, lineY + 0.04f, lastV.Y);
                    Vector3 pEnd = _isHoveringCloseLoopTarget
                        ? new Vector3(ActivePlanGraph.Vertices[0].Position.X, lineY + 0.04f, ActivePlanGraph.Vertices[0].Position.Y)
                        : new Vector3(_lastHoverGroundPos.x, lineY + 0.04f, _lastHoverGroundPos.z);
                    Color32 rubberCol = _isHoveringCloseLoopTarget
                        ? new Color32(65, 255, 120, 255)
                        : new Color32(255, 230, 68, 250);
                    AddLineSegment(pStart, pEnd, rubberCol);

                    Vector3 rDelta = pEnd - pStart;
                    float rLen = rDelta.magnitude;
                    if (rLen > 0.25f)
                    {
                        Quaternion rRot = Quaternion.LookRotation(rDelta / rLen, Vector3.up);
                        Vector3 rMid = (pStart + pEnd) * 0.5f + Vector3.up * 0.65f;
                        EmitBoxOutlineLines(rMid, rRot, new Vector3(0.10f, 0.65f, rLen * 0.5f), rubberCol);
                    }
                }
            }

            // 2) Kose Tutamaclari (Kure/Silindir — Bosta Camgobegi, Hover 1.3x Altin, Suruklemede Yesil)
            for (int i = 0; i < vCount; i++)
            {
                var v = ActivePlanGraph.Vertices[i].Position;
                bool isDragging = _draggingVertexIndex == i;
                bool isCloseSnap = !ActivePlanGraph.IsPolygonClosed && vCount >= 3 && i == 0 && _isHoveringCloseLoopTarget;
                bool isHovered = _hoveredVertexIndex == i || _connectStartVertexIndex == i;
                float scale = (isDragging || isHovered || isCloseSnap) ? 1.32f : 1.0f;

                HologramBucket hb = (isDragging || isCloseSnap)
                    ? HologramBucket.HandleGreen
                    : (isHovered ? HologramBucket.HandleGold : HologramBucket.HandleCyan);

                float rad = 0.26f * scale;
                float h = 0.52f * scale;
                Vector3 hPos = new Vector3(v.X, baseY + h * 0.5f + 0.04f, v.Y);
                _cylBuckets[(int)hb].Add(Matrix4x4.TRS(hPos, Quaternion.identity, new Vector3(rad * 2f, h, rad * 2f)));
                Color32 hCol = GetLineColorForBucket(hb, 255);
                EmitCircleRingLines(new Vector3(v.X, baseY + 0.08f, v.Y), rad * 1.45f, 14, hCol);
                EmitOctCylinderOutlineLines(hPos, Quaternion.identity, new Vector3(rad, h * 0.5f, rad), hCol);
            }

            // 3) Kose-kose baglama onizleme cizgisi (Serbest Plan'da mevcut kose seciliyken)
            if (_connectStartVertexIndex >= 0 && _connectStartVertexIndex < vCount && isOverhead && _hasHoverGround)
            {
                var sv = ActivePlanGraph.Vertices[_connectStartVertexIndex].Position;
                Vector3 pA = new Vector3(sv.X, lineY + 0.12f, sv.Y);
                Vector3 pB = new Vector3(_lastHoverGroundPos.x, lineY + 0.12f, _lastHoverGroundPos.z);
                AddLineSegment(pA, pB, new Color32(255, 224, 52, 255));
            }

            // 4) Hizli Ev damgalama imlec halkasi (plan bosken zeminde hedef gostergesi)
            if (vCount == 0 && isOverhead && _hasHoverGround && !IsPointerOverPlannerUi)
            {
                Vector3 gPos = new Vector3(_lastHoverGroundPos.x, _lastHoverGroundPos.y + 0.08f, _lastHoverGroundPos.z);
                Color32 cursorCol = ActivePlanGraph.IsFreePolygonMode
                    ? new Color32(48, 240, 255, 245)
                    : new Color32(72, 255, 130, 245);
                EmitCircleRingLines(gPos, 0.55f, 16, cursorCol);
                AddLineSegment(gPos + Vector3.left * 0.75f, gPos + Vector3.right * 0.75f, cursorCol);
                AddLineSegment(gPos + Vector3.back * 0.75f, gPos + Vector3.forward * 0.75f, cursorCol);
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

            // Sadece 12 dis kenar (ic kafes yok!)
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
            BlueprintStabilityTier.GroundedBlue => HologramBucket.AnchorBlue,
            BlueprintStabilityTier.SafeGreen => HologramBucket.SafeGreen,
            BlueprintStabilityTier.CautionYellow => HologramBucket.CautionYellow,
            BlueprintStabilityTier.CriticalRed => HologramBucket.CriticalRed,
            _ => HologramBucket.SafeGreen
        };

        private static Color GetSolidColorForBucket(HologramBucket bucket, float activeAlpha) => bucket switch
        {
            HologramBucket.AnchorBlue => new Color(0.16f, 0.72f, 1.00f, activeAlpha),
            HologramBucket.SafeGreen => new Color(0.18f, 0.88f, 0.48f, activeAlpha),
            HologramBucket.CautionYellow => new Color(0.98f, 0.78f, 0.16f, activeAlpha + 0.04f),
            HologramBucket.CriticalRed => new Color(0.96f, 0.20f, 0.18f, activeAlpha + 0.10f),
            HologramBucket.SelectedGold => new Color(1.00f, 0.85f, 0.18f, activeAlpha + 0.08f),
            HologramBucket.FaintGhost => new Color(0.24f, 0.74f, 0.94f, 0.10f),
            HologramBucket.HandleCyan => new Color(0.14f, 0.92f, 1.00f, 0.82f),
            HologramBucket.HandleGold => new Color(1.00f, 0.86f, 0.16f, 0.92f),
            HologramBucket.HandleGreen => new Color(0.22f, 1.00f, 0.44f, 0.92f),
            _ => new Color(0.20f, 0.85f, 0.50f, activeAlpha)
        };

        private static Color32 GetLineColorForBucket(HologramBucket bucket, byte alpha) => bucket switch
        {
            HologramBucket.AnchorBlue => new Color32(62, 212, 255, alpha),
            HologramBucket.SafeGreen => new Color32(72, 244, 132, alpha),
            HologramBucket.CautionYellow => new Color32(255, 206, 48, alpha),
            HologramBucket.CriticalRed => new Color32(255, 68, 62, alpha),
            HologramBucket.SelectedGold => new Color32(255, 224, 52, alpha),
            HologramBucket.FaintGhost => new Color32(95, 200, 240, alpha),
            HologramBucket.HandleCyan => new Color32(55, 242, 255, alpha),
            HologramBucket.HandleGold => new Color32(255, 226, 48, alpha),
            HologramBucket.HandleGreen => new Color32(68, 255, 118, alpha),
            _ => new Color32(72, 244, 132, alpha)
        };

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

        private static SysVec3 ToSys(Vector3 v) => new(v.x, v.y, v.z);
        private static SysQuat ToSys(Quaternion q) => new(q.x, q.y, q.z, q.w);
        private static Vector3 ToUnity(SysVec3 v) => new(v.X, v.Y, v.Z);
        private static Quaternion ToUnity(SysQuat q) => new(q.X, q.Y, q.Z, q.W);
    }
}
#endif
