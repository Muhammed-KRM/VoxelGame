#if UNITY_5_3_OR_NEWER
#nullable enable
using System;
using System.Collections.Generic;
using Stratocraft.Core.Construction;
using Stratocraft.Core.Constants;
using Stratocraft.Core.Modding;
using Stratocraft.Physics.RigidTimber;
using Stratocraft.Voxel.Data;
using Stratocraft.Voxel.Jobs;
using UnityEngine;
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
            public GameObject? RootGo;
            public Material? InstanceMat;
        }

        private sealed class OpeningMarkerVisual
        {
            public int WallBayId;
            public bool IsWindow;
            public Vector3 BayBase;
            public Quaternion BayRot;
            public float BaySpan;
            public GameObject? RootGo;
            public Material? Mat;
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
        private readonly List<FacetedVoxelTriangle> _meshScratch = new(512);

        private uint _nextNodeId = 1;
        private int _nextWallBayId = 1;

        private BlueprintDrawTool _tool = BlueprintDrawTool.WallLine;
        private int _activeStoryIndex;              // [H]: 0 = 1. Kat (+0.0m), 1 = 2. Kat (+2.6m), 2 = 3. Kat (+5.2m)
        private bool _autoIntermediatePosts = true; // [J]: 3.2m ustu duvarlara otomatik ara direk koy
        private bool _cutoutIsWindow;               // [J]: DoorOrWindowCut icin false=Kapi, true=Pencere
        private bool _autoHouseIncludeFireplace = true; // [J]: AutoHouseShell icinde somine/baca kosesi isareti
        private bool _hasAutoHouseFireplaceCorner;
        private Vector3 _autoHouseFireplacePos;
        private GameObject? _autoHouseHearthGuideGo;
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

        private GameObject? _previewGo;
        private Material? _previewMat;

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
            if (miningCtrl != null)
            {
                string label = tool == BlueprintDrawTool.DoorOrWindowCut ? (windowCut ? "🪟 Pencere Boşluğu" : "🚪 Kapı Boşluğu") : GetToolLabel(tool);
                miningCtrl.LastFeedbackText = $"📐 Plan Modu: {label} ({_activeStoryIndex + 1}. Kat) | [Sol Tık] Çiz | [V] Çark/Araç | [Q/ESC] Çık";
            }
        }

        public void ExitDrawingMode()
        {
            IsDrawingModeActive = false;
            _hasAnchor = false;
            if (_previewGo != null) _previewGo.SetActive(false);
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
            if (_previewGo != null)
            {
                UnityEngine.Object.Destroy(_previewGo);
                _previewGo = null;
            }
            if (_previewMat != null)
            {
                UnityEngine.Object.Destroy(_previewMat);
                _previewMat = null;
            }
            IsDrawingModeActive = false;
            _hasAnchor = false;
        }

        public void ClearAllNodes(bool keepUndoHistory = false)
        {
            for (int i = 0; i < _nodes.Count; i++)
            {
                if (_nodes[i].RootGo != null) UnityEngine.Object.Destroy(_nodes[i].RootGo);
                if (_nodes[i].InstanceMat != null) UnityEngine.Object.Destroy(_nodes[i].InstanceMat);
            }
            _nodes.Clear();
            for (int i = 0; i < _openingMarkers.Count; i++)
            {
                if (_openingMarkers[i].RootGo != null) UnityEngine.Object.Destroy(_openingMarkers[i].RootGo);
                if (_openingMarkers[i].Mat != null) UnityEngine.Object.Destroy(_openingMarkers[i].Mat);
            }
            _openingMarkers.Clear();
            LastSummary = default;
            _hasAnchor = false;
            _hasRefAxis = false;
            _hasAutoHouseFireplaceCorner = false;
            _hasPendingAutoDoor = false;
            _pendingAutoWindows.Clear();
            if (_autoHouseHearthGuideGo != null)
            {
                UnityEngine.Object.Destroy(_autoHouseHearthGuideGo);
                _autoHouseHearthGuideGo = null;
            }
            _activeStoryIndex = 0;
            _lastSyncedRealPieceCount = -1;
            ResetParametricArchitectState();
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
                BuildPlacedNodeVisual(node);
                _nodes.Add(node);
            }
            for (int i = 0; i < snap.Openings.Count; i++)
            {
                var o = snap.Openings[i];
                SpawnPermanentOpeningMarker(o.WallBayId, o.BayBase, o.BayRot, o.BaySpan, o.IsWindow);
            }
            ReanalyzeAllPlacedNodes();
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
            ArchitectSiteCameraController? architectCam = null)
        {
            ConsumedClickThisFrame = false;
            ConsumedKeyQThisFrame = false;
            ConsumedKeyKThisFrame = false;
            LastHudHint = string.Empty;

            // 1) [N]: 3B Ev Plani Cizim Modunu Ac / Kapat
            if (!menuOpen && !miningCtrl.IsCrystalActive && Input.GetKeyDown(KeyCode.N))
            {
                IsDrawingModeActive = !IsDrawingModeActive;
                _hasAnchor = false;
                if (IsDrawingModeActive)
                {
                    miningCtrl.LastFeedbackText =
                        "🏛️ MİMAR PLANLAYICI ([N]): Soldan Ekol/Şekil/Kat/Oda seç | Köşe veya duvarı tutup sürükle | [WASD/Sağ Tık/Tekerlek] Kamera | [F5] FPS Bakış";
                }
                else
                {
                    if (_previewGo != null) _previewGo.SetActive(false);
                    ApplyLayeredNodeVisibility();
                    miningCtrl.LastFeedbackText = _nodes.Count > 0
                        ? $"📐 Ev planı hazır ({_nodes.Count} parça — {(LastSummary.WillStand ? $"✅ AYAKTA KALIR %{LastSummary.OverallStabilityPct}" : "🔴 ÇÖKME RİSKİ VAR")})!"
                        : "📐 Ev planı çizim modu kapatıldı.";
                }
            }

            // 2) Gercek insaat parcalariyla otomatik ilerleme senkronizasyonu
            if (_nodes.Count > 0 && (rigidTimberBridge.ActivePieceCount != _lastSyncedRealPieceCount || Time.unscaledTime >= _nextSyncTime))
            {
                _nextSyncTime = Time.unscaledTime + 0.35f;
                _lastSyncedRealPieceCount = rigidTimberBridge.ActivePieceCount;
                SyncBuiltNodesFromWorld(rigidTimberBridge, interiorCtrl, miningCtrl);
            }

            if (menuOpen || miningCtrl.IsCrystalActive)
            {
                if (_previewGo != null) _previewGo.SetActive(false);
                return;
            }

            if (IsDrawingModeActive && StepParametricArchitectInput(cam, playerTr, miningCtrl, rigidTimberBridge, architectCam, worldChunks))
            {
                if (_previewGo != null) _previewGo.SetActive(false);
                if (Input.GetKeyDown(KeyCode.Q) || Input.GetKeyDown(KeyCode.Escape))
                {
                    if (Input.GetKeyDown(KeyCode.Q)) ConsumedKeyQThisFrame = true;
                    ExitDrawingMode();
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
                        if (_previewGo != null) _previewGo.SetActive(false);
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

                if (_previewGo != null) _previewGo.SetActive(false);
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
                    if (_previewGo != null) _previewGo.SetActive(false);
                    miningCtrl.LastFeedbackText = "📐 Hayalet plan önizlemesi iptal edildi — mevcut plan korunuyor.";
                    return;
                }
                if (Input.GetKeyDown(KeyCode.Q)) ConsumedKeyQThisFrame = true;
                _hasAnchor = false;
                IsDrawingModeActive = false;
                if (_previewGo != null) _previewGo.SetActive(false);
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
                    if (_previewGo != null) _previewGo.SetActive(false);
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
                if (_nodes[i].RootGo != null) UnityEngine.Object.Destroy(_nodes[i].RootGo);
                if (_nodes[i].InstanceMat != null) UnityEngine.Object.Destroy(_nodes[i].InstanceMat);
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
            if (_previewGo != null) _previewGo.SetActive(false);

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
            EmitWallRunItems(w11, w01, 0, worldChunks, _previewItems, ref bayId);
            EmitWallRunItems(w01, w00, 0, worldChunks, _previewItems, ref bayId);

            // 2. Kat duvarlari
            EmitWallRunItems(w00, w10, 1, worldChunks, _previewItems, ref bayId);
            EmitWallRunItems(w10, w11, 1, worldChunks, _previewItems, ref bayId);
            EmitWallRunItems(w11, w01, 1, worldChunks, _previewItems, ref bayId);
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
                    relY > 4.95f && Mathf.Abs(lp.x) > 2.80f)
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
                    if (_nodes[idx].RootGo != null) UnityEngine.Object.Destroy(_nodes[idx].RootGo);
                    if (_nodes[idx].InstanceMat != null) UnityEngine.Object.Destroy(_nodes[idx].InstanceMat);
                    _nodes.RemoveAt(idx);
                }
                SpawnPermanentOpeningMarker(wallBayId, new Vector3(bayCenter.x, baseLogY, bayCenter.z), bayRot, baySpan, isWindow);
                ReanalyzeAllPlacedNodes();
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

        public void DrawBlueprintStabilityHud()
        {
            DrawParametricArchitectHud();
            if (_nodes.Count == 0 && !IsDrawingModeActive) return;
            if (!IsDrawingModeActive && _nodes.Count > 0 && LastSummary.TotalPieces > 0 && LastSummary.BuiltPieces >= LastSummary.TotalPieces)
            {
                return;
            }

            float w = 455f;
            float h = IsDrawingModeActive ? 190f : 114f;
            float x = Screen.width - w - 16f;
            float y = 156f;

            GUI.Box(new Rect(x, y, w, h), string.Empty);
            var sum = LastSummary;

            string statusLine;
            if (_nodes.Count == 0)
                statusLine = "📐 EV PLANI (BOŞ) — [Sol Tık] ile ilk köşeyi koy ve uzat!";
            else if (sum.WillStand)
                statusLine = sum.WarningCount > 0
                    ? $"🟡 PLAN AYAKTA KALIR (%{sum.OverallStabilityPct}) — {sum.WarningCount} Uyarı"
                    : $"✅ PLAN SAĞLAM & AYAKTA KALIR (%{sum.OverallStabilityPct})";
            else
                statusLine = $"🔴 PLAN ÇÖKER! ({sum.CollapseCount} Kritik Parça | %{sum.OverallStabilityPct})";

            GUI.Label(new Rect(x + 10f, y + 8f, w - 20f, 22f), statusLine);

            if (_nodes.Count > 0)
            {
                string diag = TimberBlueprintStructuralAnalyzer.GetReasonTextTurkish(sum.PrimaryFailure);
                if (_hasAutoHouseFireplaceCorner) diag += " | 🔥 Şömine Köşesi & Sıva Hazır";
                GUI.Label(new Rect(x + 10f, y + 30f, w - 20f, 22f), $"🔍 {diag}");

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
                GUI.Label(new Rect(x + 10f, y + 54f, w - 20f, 22f),
                    $"📊 İnşa: {sum.BuiltPieces}/{sum.TotalPieces} | Direk:{posts} Duvar:{walls} Kiriş:{beams} Döş:{decks} Çatı:{roofs}");
                GUI.Label(new Rect(x + 10f, y + 76f, w - 135f, 22f),
                    "🔵Kök  🟢Güvenli  🟡Sınırda  🔴Çöker  |  [N] Plan Modu");
                if (GUI.Button(new Rect(x + w - 122f, y + 74f, 112f, 22f), "✅ Planı Tamamla / Sil"))
                {
                    ClearAllNodes(keepUndoHistory: false);
                }
            }

            if (IsDrawingModeActive)
            {
                string jOpt = _tool is BlueprintDrawTool.WallLine or BlueprintDrawTool.RectangleRoom
                    ? (_autoIntermediatePosts ? "Ara Direk: AÇIK" : "Ara Direk: KAPALI")
                    : (_tool == BlueprintDrawTool.DoorOrWindowCut
                        ? (_cutoutIsWindow ? "🪟 Pencere" : "🚪 Kapı")
                        : (_tool == BlueprintDrawTool.AutoHouseShell
                            ? (_autoHouseIncludeFireplace ? "🔥 Şömine Köşesi: AÇIK" : "⬜ Şömine Köşesi: KAPALI")
                            : "Standart"));
                GUI.Label(new Rect(x + 10f, y + 102f, w - 20f, 20f),
                    $"🏗️ AKTİF KAT [H / PgUp-Dn]: {_activeStoryIndex + 1}. KAT (+{_activeStoryIndex * StoryHeightM:F1}m)");
                GUI.Label(new Rect(x + 10f, y + 122f, w - 20f, 20f),
                    $"✏️ Araç [V]: {GetToolLabel(_tool)}  |  [J] {jOpt}");
                GUI.Label(new Rect(x + 10f, y + 142f, w - 20f, 20f),
                    "📐 [Ctrl Basılı]: 90° Tam Düz & Dikdörtgen Hizalama (Bırakınca Serbest)");
                GUI.Label(new Rect(x + 10f, y + 162f, w - 20f, 20f),
                    "[Sol Tık] Onayla | [Sağ Tık] Bitir | [K] Kare/Parça Sil (Merdiven Boşluğu) | [Backspace] Geri Al");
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
            List<PreviewNodeItem> dst, ref int bayIdCounter)
        {
            Vector2 a2 = new Vector2(a.x, a.z);
            Vector2 b2 = new Vector2(b.x, b.z);
            float dist = Vector2.Distance(a2, b2);
            if (dist < 0.8f) return;

            int bays = _autoIntermediatePosts ? Mathf.Max(1, Mathf.CeilToInt(dist / MaxAutoBaySpanM)) : 1;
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
                BuildPlacedNodeVisual(node);
                _nodes.Add(node);
            }
            _nextWallBayId = maxBayUsed + 1;
            ReanalyzeAllPlacedNodes();
        }

        private void ReanalyzeAllPlacedNodes()
        {
            int n = _nodes.Count;
            if (n == 0)
            {
                LastSummary = default;
                return;
            }

            var specs = new BlueprintNodeSpec[n];
            for (int i = 0; i < n; i++) specs[i] = _nodes[i].Spec;
            var evals = new BlueprintNodeEvaluation[n];
            LastSummary = TimberBlueprintStructuralAnalyzer.AnalyzePlan(specs, evals);

            for (int i = 0; i < n; i++)
            {
                _nodes[i].Eval = evals[i];
                ApplyTierColorToNode(_nodes[i]);
            }
            ApplyLayeredNodeVisibility();

            bool allBuilt = LastSummary.TotalPieces > 0 && LastSummary.BuiltPieces >= LastSummary.TotalPieces;
            for (int m = 0; m < _openingMarkers.Count; m++)
            {
                GameObject? markerRoot = _openingMarkers[m].RootGo;
                if (markerRoot != null)
                {
                    markerRoot.SetActive(!allBuilt);
                }
            }
        }

        public void SyncBuiltNodesFromWorld(
            Stage1RigidTimberBridge bridge,
            Stage1TimberInteriorController? interiorCtrl = null,
            Stage1MatterCrystalAndMiningController? feedbackCtrl = null)
        {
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
                    if (om.RootGo != null) UnityEngine.Object.Destroy(om.RootGo);
                    if (om.Mat != null) UnityEngine.Object.Destroy(om.Mat);
                    _openingMarkers.RemoveAt(i);
                }
            }

            if (_autoHouseHearthGuideGo != null && interiorCtrl != null &&
                interiorCtrl.HasFixtureNearWorld(_autoHouseFireplacePos, InteriorFixtureKind.StoneFireplaceWithChimney, 1.85f))
            {
                UnityEngine.Object.Destroy(_autoHouseHearthGuideGo);
                _autoHouseHearthGuideGo = null;
                _hasAutoHouseFireplaceCorner = false;
            }

            if (anyChanged) ReanalyzeAllPlacedNodes();

            // Ev %100 tamamlandiginda (veya >= %98 tamamlanip tum tasiyici/duvarlar bittiginde) plan hayaletlerini tamamen kapat
            if (_nodes.Count > 0 && builtCount >= _nodes.Count)
            {
                ClearAllNodes(keepUndoHistory: false);
                IsDrawingModeActive = false;
                if (_previewGo != null) _previewGo.SetActive(false);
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
                        if (_nodes[i].RootGo != null) UnityEngine.Object.Destroy(_nodes[i].RootGo);
                        if (_nodes[i].InstanceMat != null) UnityEngine.Object.Destroy(_nodes[i].InstanceMat);
                        _nodes.RemoveAt(i);
                        removed++;
                    }
                }
                ReanalyzeAllPlacedNodes();
                feedback = $"🗑️ Duvar bölümü #{bayId} ({removed} parça) plandan silindi!";
                return true;
            }

            string lbl = GetKindLabel(_nodes[bestIdx].Spec.Kind);
            if (_nodes[bestIdx].RootGo != null) UnityEngine.Object.Destroy(_nodes[bestIdx].RootGo);
            if (_nodes[bestIdx].InstanceMat != null) UnityEngine.Object.Destroy(_nodes[bestIdx].InstanceMat);
            _nodes.RemoveAt(bestIdx);
            ReanalyzeAllPlacedNodes();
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
            EnsurePreviewGo(new Color(0.15f, 0.92f, 1.0f, 0.85f));
            _previewGo!.SetActive(true);
            _previewGo.transform.position = Vector3.zero;
            _previewGo.transform.rotation = Quaternion.identity;

            _meshScratch.Clear();
            EmitOpeningFrameMesh(bayBase, bayLogRot, baySpan, isWindow, _meshScratch);
            var mf = _previewGo.GetComponent<MeshFilter>();
            if (mf.sharedMesh != null) UnityEngine.Object.Destroy(mf.sharedMesh);
            mf.sharedMesh = HybridSurfaceNetsAndShapeMesher.BuildUnityMeshZeroGc(_meshScratch, "Mesh_BP_OpeningPreview");

            Color col = isWindow ? new Color(0.20f, 0.92f, 1.0f, 0.85f) : new Color(1.0f, 0.82f, 0.18f, 0.88f);
            if (_previewMat != null)
            {
                _previewMat.color = col;
                if (_previewMat.HasProperty("_BaseColor")) _previewMat.SetColor("_BaseColor", col);
            }
        }

        private void SpawnPermanentOpeningMarker(int wallBayId, Vector3 bayBase, Quaternion bayLogRot, float baySpan, bool isWindow)
        {
            GameObject go = new GameObject($"BlueprintOpening_{(isWindow ? "Window" : "Door")}_{wallBayId}");
            _meshScratch.Clear();
            EmitOpeningFrameMesh(bayBase, bayLogRot, baySpan, isWindow, _meshScratch);
            go.AddComponent<MeshFilter>().sharedMesh = HybridSurfaceNetsAndShapeMesher.BuildUnityMeshZeroGc(_meshScratch, $"Mesh_Open_{wallBayId}");
            Color col = isWindow ? new Color(0.20f, 0.88f, 1.0f, 0.78f) : new Color(1.0f, 0.78f, 0.18f, 0.82f);
            Material mat = CreateTransparentBlueprintMat(col);
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            _openingMarkers.Add(new OpeningMarkerVisual
            {
                WallBayId = wallBayId,
                IsWindow = isWindow,
                BayBase = bayBase,
                BayRot = bayLogRot,
                BaySpan = baySpan,
                RootGo = go,
                Mat = mat
            });
        }

        private static void EmitOpeningFrameMesh(Vector3 bayBase, Quaternion bayLogRot, float baySpan, bool isWindow, List<FacetedVoxelTriangle> tris)
        {
            // WallLog'un +Y ekseni duvar boyunca uzanir; dikey eksen dunya +Y'dir.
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

            Matrix4x4 trs = Matrix4x4.TRS(bayBase + Vector3.up * midY, frameRot, Vector3.one);
            EmitWireBoxXform(tris, new Vector3(-0.18f, -halfH, -openW * 0.5f), new Vector3(0.18f, halfH, openW * 0.5f), 0.055f, trs);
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

        private void BuildPlacedNodeVisual(PlacedBlueprintNode node)
        {
            GameObject go = new GameObject($"BlueprintPlan_{node.Spec.Kind}_{node.Spec.Id}");
            go.transform.position = ToUnity(node.Spec.Position);
            go.transform.rotation = ToUnity(node.Spec.Rotation);

            _meshScratch.Clear();
            EmitSpecWireframeLocal(in node.Spec, Matrix4x4.identity, _meshScratch);
            Mesh m = HybridSurfaceNetsAndShapeMesher.BuildUnityMeshZeroGc(_meshScratch, $"Mesh_BP_{node.Spec.Id}");
            go.AddComponent<MeshFilter>().sharedMesh = m;
            var mr = go.AddComponent<MeshRenderer>();
            Material mat = CreateTransparentBlueprintMat(GetColorForTier(BlueprintStabilityTier.SafeGreen));
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;

            node.RootGo = go;
            node.InstanceMat = mat;
        }

        private void RefreshAutoHouseHearthGuideVisual()
        {
            if (_autoHouseHearthGuideGo != null)
            {
                UnityEngine.Object.Destroy(_autoHouseHearthGuideGo);
                _autoHouseHearthGuideGo = null;
            }
            if (!_hasAutoHouseFireplaceCorner) return;

            var go = new GameObject("AutoHouse_HearthGuide3D");
            go.transform.position = _autoHouseFireplacePos + Vector3.up * 0.04f;
            go.transform.rotation = Quaternion.Euler(0f, _refAxisYawDeg, 0f);
            var mf = go.AddComponent<MeshFilter>();
            var mr = go.AddComponent<MeshRenderer>();
            var shader = Shader.Find("Sprites/Default") ?? Shader.Find("Unlit/Color");
            if (shader != null)
            {
                var mat = new Material(shader);
                mat.color = new Color(1.0f, 0.56f, 0.16f, 0.72f);
                mr.sharedMaterial = mat;
            }
            _meshScratch.Clear();
            void Bar(Vector3 c, Vector3 s)
            {
                Vector3 h = s * 0.5f;
                Vector3 a = c - h, b = c + h;
                _meshScratch.Add(new FacetedVoxelTriangle { V0 = new(a.x, b.y, a.z), V1 = new(a.x, b.y, b.z), V2 = new(b.x, b.y, b.z), Normal = new(0, 1, 0), MaterialId = 1, FacetShade = 255, AmbientOcclusion = 255 });
                _meshScratch.Add(new FacetedVoxelTriangle { V0 = new(a.x, b.y, a.z), V1 = new(b.x, b.y, b.z), V2 = new(b.x, b.y, a.z), Normal = new(0, 1, 0), MaterialId = 1, FacetShade = 255, AmbientOcclusion = 255 });
            }
            Bar(new Vector3(0f, 0f, -0.58f), new Vector3(1.50f, 0.04f, 0.10f));
            Bar(new Vector3(0f, 0f, 0.58f), new Vector3(1.50f, 0.04f, 0.10f));
            Bar(new Vector3(-0.70f, 0f, 0f), new Vector3(0.10f, 0.04f, 1.26f));
            Bar(new Vector3(0.70f, 0f, 0f), new Vector3(0.10f, 0.04f, 1.26f));
            mf.sharedMesh = HybridSurfaceNetsAndShapeMesher.BuildUnityMeshZeroGc(_meshScratch, "AutoHearthGuideMesh");
            _autoHouseHearthGuideGo = go;
        }

        private void EnsurePreviewGo(Color initCol)
        {
            if (_previewGo != null) return;
            _previewGo = new GameObject("BlueprintDragPreviewRoot");
            _previewGo.AddComponent<MeshFilter>();
            _previewMat = CreateTransparentBlueprintMat(initCol);
            var mr = _previewGo.AddComponent<MeshRenderer>();
            mr.sharedMaterial = _previewMat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
        }

        private void RenderPreviewBatch(List<PreviewNodeItem> batch, BlueprintStabilityTier tier)
        {
            if (batch.Count == 0)
            {
                if (_previewGo != null) _previewGo.SetActive(false);
                return;
            }

            EnsurePreviewGo(GetColorForTier(tier));
            _previewGo!.SetActive(true);
            _previewGo.transform.position = Vector3.zero;
            _previewGo.transform.rotation = Quaternion.identity;

            _meshScratch.Clear();
            for (int i = 0; i < batch.Count; i++)
            {
                BlueprintNodeSpec sp = batch[i].Spec;
                Matrix4x4 trs = Matrix4x4.TRS(ToUnity(sp.Position), ToUnity(sp.Rotation), Vector3.one);
                EmitSpecWireframeLocal(in sp, trs, _meshScratch);
            }

            var mf = _previewGo.GetComponent<MeshFilter>();
            if (mf.sharedMesh != null) UnityEngine.Object.Destroy(mf.sharedMesh);
            mf.sharedMesh = HybridSurfaceNetsAndShapeMesher.BuildUnityMeshZeroGc(_meshScratch, "Mesh_BP_DragPreview");

            Color col = GetColorForTier(tier);
            col.a = 0.78f;
            if (_previewMat != null)
            {
                _previewMat.color = col;
                if (_previewMat.HasProperty("_BaseColor")) _previewMat.SetColor("_BaseColor", col);
            }
        }

        private static void ApplyTierColorToNode(PlacedBlueprintNode node)
        {
            if (node.RootGo == null || node.InstanceMat == null) return;
            if (node.Eval.Tier == BlueprintStabilityTier.BuiltSolid)
            {
                node.RootGo.SetActive(false);
                return;
            }
            node.RootGo.SetActive(true);
            Color c = GetColorForTier(node.Eval.Tier);
            node.InstanceMat.color = c;
            if (node.InstanceMat.HasProperty("_BaseColor")) node.InstanceMat.SetColor("_BaseColor", c);
        }

        private static void EmitSpecWireframeLocal(in BlueprintNodeSpec spec, Matrix4x4 xform, List<FacetedVoxelTriangle> tris)
        {
            Vector3 he = new Vector3(spec.HalfExtents.X, spec.HalfExtents.Y, spec.HalfExtents.Z);
            if (he.sqrMagnitude < 1e-4f) he = new Vector3(spec.DiameterM * 0.5f, spec.LengthM * 0.5f, spec.DiameterM * 0.5f);
            EmitWireBoxXform(tris, -he, he, 0.032f, xform);

            if (spec.Kind == BlueprintPieceKind.Post && spec.IsGrounded)
            {
                float holeY = -spec.LengthM * 0.5f + spec.PlannedEmbedDepthM + 0.04f;
                EmitWireBoxXform(tris, new Vector3(-0.34f, holeY - 0.02f, -0.34f), new Vector3(0.34f, holeY + 0.04f, 0.34f), 0.038f, xform);
            }
        }

        private static void EmitWireBoxXform(List<FacetedVoxelTriangle> tris, Vector3 min, Vector3 max, float t, Matrix4x4 m)
        {
            float x0 = min.x, x1 = max.x, y0 = min.y, y1 = max.y, z0 = min.z, z1 = max.z;
            EmitBoxXform(tris, new Vector3(x0, y0, z0), new Vector3(x1, y0 + t, z0 + t), m);
            EmitBoxXform(tris, new Vector3(x0, y0, z1 - t), new Vector3(x1, y0 + t, z1), m);
            EmitBoxXform(tris, new Vector3(x0, y1 - t, z0), new Vector3(x1, y1, z0 + t), m);
            EmitBoxXform(tris, new Vector3(x0, y1 - t, z1 - t), new Vector3(x1, y1, z1), m);

            EmitBoxXform(tris, new Vector3(x0, y0, z0), new Vector3(x0 + t, y0 + t, z1), m);
            EmitBoxXform(tris, new Vector3(x1 - t, y0, z0), new Vector3(x1, y0 + t, z1), m);
            EmitBoxXform(tris, new Vector3(x0, y1 - t, z0), new Vector3(x0 + t, y1, z1), m);
            EmitBoxXform(tris, new Vector3(x1 - t, y1 - t, z0), new Vector3(x1, y1, z1), m);

            EmitBoxXform(tris, new Vector3(x0, y0, z0), new Vector3(x0 + t, y1, z0 + t), m);
            EmitBoxXform(tris, new Vector3(x1 - t, y0, z0), new Vector3(x1, y1, z0 + t), m);
            EmitBoxXform(tris, new Vector3(x0, y0, z1 - t), new Vector3(x0 + t, y1, z1), m);
            EmitBoxXform(tris, new Vector3(x1 - t, y0, z1 - t), new Vector3(x1, y1, z1), m);
        }

        private static void EmitBoxXform(List<FacetedVoxelTriangle> tris, Vector3 bMin, Vector3 bMax, Matrix4x4 m)
        {
            SysVec3 v000 = ToSys(m.MultiplyPoint3x4(new Vector3(bMin.x, bMin.y, bMin.z)));
            SysVec3 v100 = ToSys(m.MultiplyPoint3x4(new Vector3(bMax.x, bMin.y, bMin.z)));
            SysVec3 v110 = ToSys(m.MultiplyPoint3x4(new Vector3(bMax.x, bMax.y, bMin.z)));
            SysVec3 v010 = ToSys(m.MultiplyPoint3x4(new Vector3(bMin.x, bMax.y, bMin.z)));
            SysVec3 v001 = ToSys(m.MultiplyPoint3x4(new Vector3(bMin.x, bMin.y, bMax.z)));
            SysVec3 v101 = ToSys(m.MultiplyPoint3x4(new Vector3(bMax.x, bMin.y, bMax.z)));
            SysVec3 v111 = ToSys(m.MultiplyPoint3x4(new Vector3(bMax.x, bMax.y, bMax.z)));
            SysVec3 v011 = ToSys(m.MultiplyPoint3x4(new Vector3(bMin.x, bMax.y, bMax.z)));

            EmitQuad(tris, v001, v101, v111, v011, SysVec3.UnitZ);
            EmitQuad(tris, v100, v000, v010, v110, -SysVec3.UnitZ);
            EmitQuad(tris, v000, v001, v011, v010, -SysVec3.UnitX);
            EmitQuad(tris, v101, v100, v110, v111, SysVec3.UnitX);
            EmitQuad(tris, v011, v111, v110, v010, SysVec3.UnitY);
            EmitQuad(tris, v000, v100, v101, v001, -SysVec3.UnitY);
        }

        private static void EmitQuad(List<FacetedVoxelTriangle> tris, SysVec3 a, SysVec3 b, SysVec3 c, SysVec3 d, SysVec3 n)
        {
            tris.Add(new FacetedVoxelTriangle { V0 = a, V1 = b, V2 = c, Normal = n, MaterialId = MaterialIdCatalog.Marble });
            tris.Add(new FacetedVoxelTriangle { V0 = a, V1 = c, V2 = d, Normal = n, MaterialId = MaterialIdCatalog.Marble });
        }

        private static Material CreateTransparentBlueprintMat(Color col)
        {
            Shader? sh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            var mat = new Material(sh);
            mat.color = col;
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
            if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 0f);
            if (mat.HasProperty("_SrcBlend")) mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            if (mat.HasProperty("_DstBlend")) mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            if (mat.HasProperty("_ZWrite")) mat.SetInt("_ZWrite", 0);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = 3260;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", col);
            return mat;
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

        private static Color GetColorForTier(BlueprintStabilityTier tier) => tier switch
        {
            BlueprintStabilityTier.GroundedBlue => new Color(0.20f, 0.65f, 1.00f, 0.62f),
            BlueprintStabilityTier.SafeGreen => new Color(0.22f, 0.92f, 0.44f, 0.56f),
            BlueprintStabilityTier.CautionYellow => new Color(0.98f, 0.78f, 0.16f, 0.64f),
            BlueprintStabilityTier.CriticalRed => new Color(0.96f, 0.20f, 0.18f, 0.74f),
            _ => new Color(0.60f, 0.90f, 0.70f, 0.30f)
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
                BuildPlacedNodeVisual(node);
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
