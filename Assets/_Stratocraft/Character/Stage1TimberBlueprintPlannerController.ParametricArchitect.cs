#if UNITY_5_3_OR_NEWER
#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using Stratocraft.Core.Construction;
using Stratocraft.Core.Constants;
using Stratocraft.Physics.RigidTimber;
using UnityEngine;
using Debug = UnityEngine.Debug;
using Input = Stratocraft.Character.StratocraftDualInput;
using NumVec2 = System.Numerics.Vector2;
using NumVec3 = System.Numerics.Vector3;
using NumQuat = System.Numerics.Quaternion;

namespace Stratocraft.Character
{
    public sealed partial class Stage1TimberBlueprintPlannerController
    {
        public HousePlanGraph ActivePlanGraph { get; } = new();

        private readonly PostAndFillLogCabinEmitter _postAndFillEmitter = new();
        private readonly List<PlanElementEmit> _emittedElements = new(512);
        private readonly List<PlanCoverageZoneSpec> _emittedCoverageZones = new(16);
        private readonly List<PlanOpeningEmit> _emittedOpenings = new(16);
        private readonly List<PlannerMacroVolume> _macroVolumes = new(128);

        private FootprintPreset _selectedFootprint = FootprintPreset.Rectangle4;
        private RoofStylePreset _selectedRoofStyle = RoofStylePreset.Gable;
        private InteriorLayoutPreset _selectedInteriorLayout = InteriorLayoutPreset.EmptyOpenHall;
        private int _selectedStoryCount = 2;
        private float _selectedElongationRatio = 0.55f;

        private int _selectedWallEdgeIndex = -1;
        private int _hoveredVertexIndex = -1;
        private int _hoveredEdgeIndex = -1;
        private int _connectStartVertexIndex = -1;
        private int _draggingVertexIndex = -1;
        private int _draggingEdgeIndex = -1;
        private Vector2 _dragLastGroundXZ;
        private Vector3 _dragStartScreenPos;
        private bool _didMoveDuringDrag;
        private bool _dragStartedWithCtrlScale;
        private float _dragStartBoundsSpanX;
        private float _dragStartBoundsSpanZ;

        private bool _hasHoverGround;
        private Vector3 _lastHoverGroundPos;
        private bool _isHoveringCloseLoopTarget;
        private float _rubberBandLengthM;

        // Varsayilan Kat Kesiti KAPALI (tum yapinin silueti + catisi gorunur!)
        private bool _enableFloorCutaway = false;
        private int _layerDisplayMode; // 0 = Oto Aktif Asama, 1..4 = Secili Asama, 5 = Tumu
        private int _currentActiveStage = 1;

        private bool _pendingDeferredFullRebuild;
        private float _deferredFullRebuildDueTime;
        private Stage1RigidTimberBridge? _cachedBridgeForUi;
        private Dictionary<(int cx, int cz), uint[]>? _cachedChunksForUi;

        // 0-GC UI Rect & PlayTest Koordinat Kaydi
        private readonly Rect[] _activePlannerUiRects = new Rect[8];
        private int _activePlannerUiRectCount;
        private bool _uiRectsDirty = true;
        private bool _handleRectsDirty = true;
        private int _lastLoggedUiScreenW;
        private int _lastLoggedUiScreenH;
        private int _lastLoggedUiSignature = int.MinValue;
        private float _nextHandleRectLogAllowedTime;

        private readonly StringBuilder _uiSb = new(256);
        private readonly StringBuilder _rectLogSb = new(768);
        private readonly GUIContent _summaryContent = new();
        private readonly GUIContent _tooltipContent = new();
        private readonly GUIContent _wallInfoContent = new();
        private readonly GUIContent _wallWinContent = new();
        private readonly GUIContent _stageOtoContent = new();

        private int _lastSummaryHash = int.MinValue;
        private int _lastTooltipHash = int.MinValue;
        private int _lastWallInfoHash = int.MinValue;
        private int _lastStageOtoNum = -1;

        private GUIStyle? _barBgStyle;
        private GUIStyle? _btnNormalStyle;
        private GUIStyle? _btnDangerStyle;
        private GUIStyle? _btnConfirmStyle;
        private GUIStyle? _stripLabelStyle;
        private GUIStyle? _summaryLabelStyle;
        private GUIStyle? _tooltipBoxStyle;

        // Pre-allocated static GUIContents (0-GC OnGUI)
        private static readonly GUIContent ContentModeFree = new("[1] Serbest Plan");
        private static readonly GUIContent ContentModeQuick = new("[2] Hızlı Ev");
        private static readonly GUIContent ContentFpsEnter = new("[F5] FPS Bakış");
        private static readonly GUIContent ContentFpsReturn = new("[F5] Kuşbakışı");
        private static readonly GUIContent ContentClear = new("Temizle");
        private static readonly GUIContent ContentConfirm = new("İnşaya Başla [N]");
        private static readonly GUIContent ContentStoryLbl = new("Kat:");
        private static readonly GUIContent ContentRoofLbl = new("Çatı:");
        private static readonly GUIContent ContentRoomLbl = new("Oda:");
        private static readonly GUIContent ContentCutawayOff = new("Kesit: Kapalı");
        private static readonly GUIContent ContentCutawayOn = new("Kesit: Açık");
        private static readonly GUIContent ContentWallMinus = new("-0.5m");
        private static readonly GUIContent ContentWallPlus = new("+0.5m");
        private static readonly GUIContent ContentWallDoorOn = new("Kapı: Açık");
        private static readonly GUIContent ContentWallDoorOff = new("Kapı: Kapalı");
        private static readonly GUIContent ContentWallGableOn = new("Kalkan");
        private static readonly GUIContent ContentWallGableOff = new("Saçak");
        private static readonly GUIContent ContentWallDelete = new("Duvarı Sil");

        private static readonly FootprintPreset[] QuickFootprintPresets =
        {
            FootprintPreset.Rectangle4,
            FootprintPreset.Pentagon5,
            FootprintPreset.Hexagon6,
            FootprintPreset.ElongatedHexagon6,
            FootprintPreset.Octagon8,
            FootprintPreset.LShape
        };
        private static readonly GUIContent[] QuickFootprintContents =
        {
            new("4-Gen"), new("5-Gen"), new("6-Gen"), new("Uz.6"), new("8-Gen"), new("L-Tipi")
        };
        private static readonly string[] QuickFootprintLogKeys =
        {
            "shape4", "shape5", "shape6", "shapeUz6", "shape8", "shapeL"
        };

        private static readonly GUIContent[] StoryContents =
        {
            new("1"), new("2"), new("3"), new("4")
        };

        private static readonly RoofStylePreset[] RoofPresets =
        {
            RoofStylePreset.Gable, RoofStylePreset.Hip, RoofStylePreset.Shed, RoofStylePreset.FlatTerrace
        };
        private static readonly GUIContent[] RoofContents =
        {
            new("Beşik"), new("Kırma"), new("Tek"), new("Düz")
        };
        private static readonly string[] RoofLogKeys =
        {
            "roofGable", "roofHip", "roofShed", "roofFlat"
        };

        private static readonly InteriorLayoutPreset[] RoomPresets =
        {
            InteriorLayoutPreset.EmptyOpenHall,
            InteriorLayoutPreset.CenterCorridorRooms,
            InteriorLayoutPreset.LHallAndBedrooms,
            InteriorLayoutPreset.WorkshopAndLiving
        };
        private static readonly GUIContent[] RoomContents =
        {
            new("Boş"), new("Koridor"), new("L-Oda"), new("Atölye")
        };
        private static readonly string[] RoomLogKeys =
        {
            "roomEmpty", "roomCorridor", "roomL", "roomWorkshop"
        };

        private static readonly GUIContent[] FpsStageContents =
        {
            new("Oto"), new("1:Direk"), new("2:Duvar"), new("3:Döş"), new("4:Çatı"), new("Tümü")
        };

        public bool IsPointerOverPlannerUi { get; private set; }
        public int CurrentActiveBuildStage => _currentActiveStage;
        public int SelectedWallEdgeIndex => _selectedWallEdgeIndex;

        private void OnEnterIsometricArchitectMode()
        {
            _enableFloorCutaway = false;
            _selectedWallEdgeIndex = -1;
            _hoveredVertexIndex = -1;
            _hoveredEdgeIndex = -1;
            _connectStartVertexIndex = -1;
            _draggingVertexIndex = -1;
            _draggingEdgeIndex = -1;
            _pendingDeferredFullRebuild = false;

            // Bos planla [N] acildiginda VARSAYILAN mod: [1] Serbest Plan!
            if (ActivePlanGraph.Vertices.Count == 0 && _nodes.Count == 0)
            {
                ActivePlanGraph.IsFreePolygonMode = true;
            }
            else if (ActivePlanGraph.IsPolygonClosed && _macroVolumes.Count == 0)
            {
                _postAndFillEmitter.EmitMacroPreviewVolumes(ActivePlanGraph, _macroVolumes);
            }

            _hologramDirty = true;
            _uiRectsDirty = true;
            _handleRectsDirty = true;
            _lastSummaryHash = int.MinValue;
            _lastTooltipHash = int.MinValue;
        }

        private void ResetParametricArchitectState()
        {
            bool preserveFreeMode = ActivePlanGraph.IsFreePolygonMode;
            ActivePlanGraph.Clear();
            ActivePlanGraph.IsFreePolygonMode = preserveFreeMode;
            _macroVolumes.Clear();
            _selectedWallEdgeIndex = -1;
            _hoveredVertexIndex = -1;
            _hoveredEdgeIndex = -1;
            _connectStartVertexIndex = -1;
            _draggingVertexIndex = -1;
            _draggingEdgeIndex = -1;
            _enableFloorCutaway = false;
            _layerDisplayMode = 0;
            _currentActiveStage = 1;
            _pendingDeferredFullRebuild = false;
            _hologramDirty = true;
            _uiRectsDirty = true;
            _handleRectsDirty = true;
            _lastSummaryHash = int.MinValue;
        }

        public void SetParametricPresetAndPlace(
            FootprintPreset preset,
            Vector3 centerWorld,
            float yawDeg,
            Stage1RigidTimberBridge bridge,
            Dictionary<(int cx, int cz), uint[]>? worldChunks)
        {
            _selectedFootprint = preset;
            ActivePlanGraph.IsFreePolygonMode = false;
            float gY = SampleGroundY(centerWorld.x, centerWorld.z, centerWorld.y, worldChunks);
            ActivePlanGraph.SetStoryCount(_selectedStoryCount);
            ActivePlanGraph.SetRoofStyle(_selectedRoofStyle, 30f);
            ActivePlanGraph.SetInteriorLayout(_selectedInteriorLayout);
            ActivePlanGraph.CreateFromPreset(
                new NumVec2(centerWorld.x, centerWorld.z),
                new NumVec2(7.2f, 8.4f),
                yawDeg * Mathf.Deg2Rad,
                preset,
                gY,
                _selectedElongationRatio);
            _selectedWallEdgeIndex = -1;
            _connectStartVertexIndex = -1;
            ApplyParametricPlanToWorldNodes(bridge, worldChunks);
        }

        private void RebuildMacroHologramOnly()
        {
            _macroVolumes.Clear();
            if (ActivePlanGraph.IsPolygonClosed && ActivePlanGraph.Vertices.Count >= 3)
            {
                _postAndFillEmitter.EmitMacroPreviewVolumes(ActivePlanGraph, _macroVolumes);
            }
            _hologramDirty = true;
            _lastSummaryHash = int.MinValue;
        }

        private void FlushPendingDeferredFullRebuild()
        {
            if (!_pendingDeferredFullRebuild) return;
            _pendingDeferredFullRebuild = false;
            if (_cachedBridgeForUi != null && ActivePlanGraph.IsPolygonClosed && ActivePlanGraph.Vertices.Count >= 3)
            {
                ApplyParametricPlanToWorldNodes(_cachedBridgeForUi, _cachedChunksForUi);
            }
            else
            {
                RebuildMacroHologramOnly();
            }
        }

        public void ApplyParametricPlanToWorldNodes(
            Stage1RigidTimberBridge bridge,
            Dictionary<(int cx, int cz), uint[]>? worldChunks)
        {
            _ = worldChunks;
            _pendingDeferredFullRebuild = false;

            if (!ActivePlanGraph.IsPolygonClosed || ActivePlanGraph.Vertices.Count < 3)
            {
                _nodes.Clear();
                _openingMarkers.Clear();
                _macroVolumes.Clear();
                LastSummary = default;
                _hologramDirty = true;
                _uiRectsDirty = true;
                _handleRectsDirty = true;
                return;
            }

            long t0 = Stopwatch.GetTimestamp();

            _nodes.Clear();
            _openingMarkers.Clear();
            _macroVolumes.Clear();

            // 1) Hafif makro hologram hacimlerini uret (Izometrik mod icin 40-90 hacim, 0-GC!)
            _postAndFillEmitter.EmitMacroPreviewVolumes(ActivePlanGraph, _macroVolumes);

            // 2) Tam yapi dugumlerini uret (yapisal analiz + FPS insaat asamasi icin; 0 GameObject!)
            _postAndFillEmitter.Emit(ActivePlanGraph, _emittedElements, _emittedCoverageZones, _emittedOpenings);

            int maxBay = 0;
            for (int i = 0; i < _emittedElements.Count; i++)
            {
                PlanElementEmit el = _emittedElements[i];
                if (el.IsBuiltLocked) continue;

                BlueprintPieceKind bpKind = MapPlanElementKind(el.Kind);
                var spec = new BlueprintNodeSpec
                {
                    Id = _nextNodeId++,
                    Kind = bpKind,
                    Position = el.Position,
                    Rotation = el.Rotation,
                    LengthM = el.LengthM,
                    DiameterM = el.DiameterM,
                    HalfExtents = el.HalfExtents,
                    Species = TimberWoodSpecies.Oak,
                    IsGrounded = el.IsGrounded,
                    PlannedEmbedDepthM = el.IsGrounded ? PostAndFillLogCabinEmitter.DefaultPostEmbedM : 0f
                };

                var placed = new PlacedBlueprintNode
                {
                    Spec = spec,
                    WallBayId = el.WallBayId,
                    BuildStage = el.Stage,
                    StoryIndex = el.StoryIndex,
                    IsPerimeterKeyAnchor = el.Kind == PlanElementKind.Post || el.Kind == PlanElementKind.RidgeOrTieBeam
                };
                if (el.WallBayId > maxBay) maxBay = el.WallBayId;
                _nodes.Add(placed);
            }
            _nextWallBayId = Math.Max(_nextWallBayId, maxBay + 1);

            for (int i = 0; i < _emittedOpenings.Count; i++)
            {
                var op = _emittedOpenings[i];
                Vector3 bPos = new Vector3(op.BaseCenter.X, op.BaseCenter.Y, op.BaseCenter.Z);
                Quaternion bRot = new Quaternion(op.Rotation.X, op.Rotation.Y, op.Rotation.Z, op.Rotation.W);
                SpawnPermanentOpeningMarker(op.WallBayId, bPos, bRot, op.SpanM, op.IsWindow);
            }

            if (ActivePlanGraph.IncludeFireplaceHint)
            {
                _hasAutoHouseFireplaceCorner = true;
                _autoHouseFireplacePos = new Vector3(
                    ActivePlanGraph.FireplacePosXZ.X,
                    ActivePlanGraph.BaseGroundY,
                    ActivePlanGraph.FireplacePosXZ.Y);
            }

            // Izometrik planlama modundayken dunya parca taramasini ATLA (0 ms maliyet!)
            if (!IsDrawingModeActive)
            {
                SyncBuiltNodesFromWorld(bridge);
            }
            ReanalyzeAllPlacedNodes();

            LastRebuildMs = (Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency;
            _hologramDirty = true;
            _uiRectsDirty = true;
            _handleRectsDirty = true;
            _lastSummaryHash = int.MinValue;

            // Makro gorunurluk ve kontrat dogrulamasi
            int visPosts = 0, visWalls = 0, visRoofs = 0;
            for (int i = 0; i < _macroVolumes.Count; i++)
            {
                var mv = _macroVolumes[i];
                if (_enableFloorCutaway && mv.StoryIndex > _activeStoryIndex) continue;
                switch (mv.Kind)
                {
                    case PlanElementKind.Post: visPosts++; break;
                    case PlanElementKind.WallLog: visWalls++; break;
                    case PlanElementKind.Rafter:
                    case PlanElementKind.RoofSheathing:
                    case PlanElementKind.RidgeOrTieBeam:
                        visRoofs++;
                        break;
                }
            }
            LastVisiblePosts = visPosts;
            LastVisibleWalls = visWalls;
            LastVisibleRoofs = visRoofs;

            Debug.Log(
                $"[PLANNER-CONTRACT][REBUILD] preset={ActivePlanGraph.Preset} freePoly={ActivePlanGraph.IsFreePolygonMode} stories={ActivePlanGraph.StoryCount} roof={ActivePlanGraph.RoofStyle} " +
                $"nodes={_nodes.Count} macroVols={_macroVolumes.Count} visiblePosts={visPosts} visibleWalls={visWalls} visibleRoofs={visRoofs} " +
                $"willStand={LastSummary.WillStand} collapseCount={LastSummary.CollapseCount} nodeGoCount={PlannerNodeGoCount} leakedMeshes={LeakedMeshCount} matCount={PlannerMaterialCount} " +
                $"drawCalls={LastDrawCallCount} rebuildMs={LastRebuildMs:F2} analyzeMs={LastAnalyzeMs:F2}");

            bool roofOk = visRoofs > 0 || ActivePlanGraph.RoofStyle == RoofStylePreset.FlatTerrace;
            if (IsDrawingModeActive && (visPosts <= 0 || visWalls <= 0 || !roofOk))
            {
                Debug.LogError(
                    $"[PLANNER-CONTRACT][FAIL] Visibility invariant failed! expected=(posts>0,walls>0,roofOk=True) actual=(posts={visPosts},walls={visWalls},roofs={visRoofs},roofStyle={ActivePlanGraph.RoofStyle},cutaway={_enableFloorCutaway})");
            }
            if (LastSummary.CollapseCount > 0)
            {
                Debug.LogWarning(
                    $"[PLANNER-CONTRACT][FAIL] Structural stability warning: collapseCount={LastSummary.CollapseCount} primaryFailure={LastSummary.PrimaryFailure}");
            }
        }

        private static BlueprintPieceKind MapPlanElementKind(PlanElementKind kind) => kind switch
        {
            PlanElementKind.Post => BlueprintPieceKind.Post,
            PlanElementKind.WallLog => BlueprintPieceKind.WallLog,
            PlanElementKind.FloorBeam => BlueprintPieceKind.FloorBeam,
            PlanElementKind.RidgeOrTieBeam => BlueprintPieceKind.RidgeOrTieBeam,
            PlanElementKind.FloorPlank => BlueprintPieceKind.FloorDeck,
            PlanElementKind.Rafter => BlueprintPieceKind.RoofSlope,
            PlanElementKind.RoofSheathing => BlueprintPieceKind.RoofSlope,
            _ => BlueprintPieceKind.WallLog
        };

        private static PlanBuildStage InferBuildStageForSpec(in BlueprintNodeSpec spec) => spec.Kind switch
        {
            BlueprintPieceKind.Post => PlanBuildStage.Stage1_Posts,
            BlueprintPieceKind.WallLog => PlanBuildStage.Stage2_Walls,
            BlueprintPieceKind.FloorBeam => PlanBuildStage.Stage3_BeamsAndFloor,
            BlueprintPieceKind.FloorDeck => PlanBuildStage.Stage3_BeamsAndFloor,
            _ => PlanBuildStage.Stage4_RaftersAndRoof
        };

        private void ApplyLayeredNodeVisibility()
        {
            if (_nodes.Count == 0)
            {
                _currentActiveStage = 1;
                _hologramDirty = true;
                return;
            }

            int minIncompleteStage = 4;
            bool anyUnbuilt = false;
            for (int i = 0; i < _nodes.Count; i++)
            {
                if (_nodes[i].Spec.IsBuilt) continue;
                anyUnbuilt = true;
                PlanBuildStage st = _nodes[i].BuildStage != 0
                    ? _nodes[i].BuildStage
                    : InferBuildStageForSpec(in _nodes[i].Spec);
                if ((int)st < minIncompleteStage) minIncompleteStage = (int)st;
            }
            _currentActiveStage = anyUnbuilt ? minIncompleteStage : 4;
            _hologramDirty = true;
        }

        private bool IsPointInActivePlannerUiRects(Vector2 guiMouse)
        {
            for (int i = 0; i < _activePlannerUiRectCount; i++)
            {
                if (_activePlannerUiRects[i].Contains(guiMouse))
                {
                    return true;
                }
            }
            return false;
        }

        private bool StepParametricArchitectInput(
            UnityEngine.Camera? cam,
            Transform playerTr,
            Stage1MatterCrystalAndMiningController miningCtrl,
            Stage1RigidTimberBridge rigidTimberBridge,
            ArchitectSiteCameraController? architectCam,
            Dictionary<(int cx, int cz), uint[]>? worldChunks)
        {
            _cachedBridgeForUi = rigidTimberBridge;
            _cachedChunksForUi = worldChunks;

            // Debounced tam rebuild zamanlayicisi (surukleme bittiginde veya 0.15s bosta kalinca)
            if (_pendingDeferredFullRebuild && _draggingVertexIndex < 0 && _draggingEdgeIndex < 0 && Time.unscaledTime >= _deferredFullRebuildDueTime)
            {
                FlushPendingDeferredFullRebuild();
            }

            // [F5] FPS Bakis modunda mimar oturumu acik kalir ama eski WallLine akisina DUSMEZ!
            if (architectCam != null && architectCam.IsActive && !architectCam.IsOverheadActive)
            {
                LastHudHint = "👁️ [F5] FPS Önizleme — Kuşbakışına dönmek için [F5], inşaya geçmek için [N]";
                return true;
            }

            if (architectCam == null || !architectCam.IsOverheadActive || cam == null)
            {
                return false;
            }

            // PlayTest/gercek imlec hizli tiklamalari icin Update icinde de aktif UI rect kontrolu yap!
            bool isActiveDrag = _draggingVertexIndex >= 0 || _draggingEdgeIndex >= 0;
            Vector2 currentGuiMouse = new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y);
            bool overUiNow = IsPointInActivePlannerUiRects(currentGuiMouse);
            IsPointerOverPlannerUi = overUiNow;
            if (!isActiveDrag && overUiNow)
            {
                if (Input.GetMouseButtonDown(0) || Input.GetMouseButton(0) || Input.GetMouseButtonUp(0) ||
                    Input.GetMouseButtonDown(1) || Input.GetMouseButton(1))
                {
                    ConsumedClickThisFrame = true;
                }
                return true;
            }

            // Mod kisayollari: [1] Serbest Plan, [2] Hizli Ev
            if (Input.GetKeyDown(KeyCode.Alpha1))
            {
                SwitchArchitectMode(freePolygon: true, miningCtrl);
            }
            else if (Input.GetKeyDown(KeyCode.Alpha2))
            {
                SwitchArchitectMode(freePolygon: false, miningCtrl);
            }

            // Zemin duzlem kesisimi
            float planeY = ActivePlanGraph.Vertices.Count > 0
                ? ActivePlanGraph.BaseGroundY
                : SampleGroundY(architectCam.FocusWorldPos.x, architectCam.FocusWorldPos.z, playerTr.position.y, worldChunks);

            Ray mouseRay = cam.ScreenPointToRay(Input.mousePosition);
            if (Mathf.Abs(mouseRay.direction.y) < 0.02f) return true;
            float hitT = (planeY - mouseRay.origin.y) / mouseRay.direction.y;
            if (hitT < 0.5f || hitT > 95f) return true;

            Vector3 groundPt = mouseRay.origin + mouseRay.direction * hitT;
            Vector2 hitXZ = new Vector2(groundPt.x, groundPt.z);
            NumVec2 hitN = new NumVec2(hitXZ.x, hitXZ.y);
            bool ctrlHeld = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
            bool altHeld = Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt);

            bool cursorMovedEnough = !_hasHoverGround || (_lastHoverGroundPos - groundPt).sqrMagnitude > 0.0004f;
            _hasHoverGround = true;
            _lastHoverGroundPos = groundPt;

            // Surekli fare hover tespiti (kose <= 0.90m, duvar kenari <= 0.75m)
            int prevHoverV = _hoveredVertexIndex;
            int prevHoverE = _hoveredEdgeIndex;
            bool prevCloseTarget = _isHoveringCloseLoopTarget;

            int newHoverV = FindNearestVertexIndex(hitN, 0.90f);
            int newHoverE = (newHoverV < 0 && ActivePlanGraph.IsPolygonClosed)
                ? FindNearestExteriorEdgeIndex(hitN, 0.75f)
                : -1;

            _hoveredVertexIndex = newHoverV;
            _hoveredEdgeIndex = newHoverE;
            _isHoveringCloseLoopTarget =
                ActivePlanGraph.IsFreePolygonMode &&
                !ActivePlanGraph.IsPolygonClosed &&
                ActivePlanGraph.Vertices.Count >= 3 &&
                NumVec2.Distance(hitN, ActivePlanGraph.Vertices[0].Position) <= 0.90f;

            if (ActivePlanGraph.IsFreePolygonMode && !ActivePlanGraph.IsPolygonClosed && ActivePlanGraph.Vertices.Count >= 1)
            {
                NumVec2 lastV = ActivePlanGraph.Vertices[ActivePlanGraph.Vertices.Count - 1].Position;
                NumVec2 targetV = _isHoveringCloseLoopTarget ? ActivePlanGraph.Vertices[0].Position : hitN;
                _rubberBandLengthM = NumVec2.Distance(lastV, targetV);
                if (cursorMovedEnough) _hologramDirty = true;
            }
            else if (ActivePlanGraph.Vertices.Count == 0 && cursorMovedEnough)
            {
                _hologramDirty = true;
            }

            if (prevHoverV != _hoveredVertexIndex || prevHoverE != _hoveredEdgeIndex || prevCloseTarget != _isHoveringCloseLoopTarget)
            {
                _hologramDirty = true;
                _lastTooltipHash = int.MinValue;
            }

            // [Delete] tusu: hover/secili duvari sil veya acik serbest poligonda son koseyi geri al
            if (Input.GetKeyDown(KeyCode.Delete) || (Input.GetKeyDown(KeyCode.Backspace) && ActivePlanGraph.IsFreePolygonMode && !ActivePlanGraph.IsPolygonClosed))
            {
                if (ActivePlanGraph.IsFreePolygonMode && !ActivePlanGraph.IsPolygonClosed)
                {
                    TryUndoFreeVertexAndRefresh(miningCtrl);
                    return true;
                }
                int edgeToDel = _hoveredEdgeIndex >= 0 ? _hoveredEdgeIndex : _selectedWallEdgeIndex;
                if (edgeToDel >= 0)
                {
                    TryDeleteEdgeAndRefresh(edgeToDel, rigidTimberBridge, worldChunks, miningCtrl);
                    return true;
                }
            }

            // Hizli Sag Tik (kamera yorunge suruklemesi degilse): Serbest Plan'da son koseyi geri al / secimi iptal et
            if (Input.GetMouseButtonUp(1) && !architectCam.LastRightMouseUpWasOrbitDrag)
            {
                ConsumedClickThisFrame = true;
                if (_connectStartVertexIndex >= 0)
                {
                    _connectStartVertexIndex = -1;
                    _hologramDirty = true;
                    miningCtrl.LastFeedbackText = "Köşe bağlama iptal edildi.";
                    return true;
                }
                if (ActivePlanGraph.IsFreePolygonMode && !ActivePlanGraph.IsPolygonClosed && ActivePlanGraph.Vertices.Count > 0)
                {
                    TryUndoFreeVertexAndRefresh(miningCtrl);
                    return true;
                }
                if (_selectedWallEdgeIndex >= 0)
                {
                    _selectedWallEdgeIndex = -1;
                    _hologramDirty = true;
                    _uiRectsDirty = true;
                    return true;
                }
            }

            // Sol Tik Baslangici
            if (Input.GetMouseButtonDown(0))
            {
                ConsumedClickThisFrame = true;

                // 1) Alt + Sol Tik: hover edilen duvari sil
                if (altHeld && ActivePlanGraph.IsPolygonClosed && _hoveredEdgeIndex >= 0)
                {
                    TryDeleteEdgeAndRefresh(_hoveredEdgeIndex, rigidTimberBridge, worldChunks, miningCtrl);
                    return true;
                }

                // 2) [1] Serbest Plan: acik poligona kose ekle / ilk koseye tiklayip kapat
                if (ActivePlanGraph.IsFreePolygonMode && !ActivePlanGraph.IsPolygonClosed)
                {
                    if (ActivePlanGraph.Vertices.Count == 0)
                    {
                        float gY = SampleGroundY(groundPt.x, groundPt.z, groundPt.y, worldChunks);
                        ActivePlanGraph.StartFreePolygon(hitN, gY, _selectedStoryCount, _selectedRoofStyle);
                        Debug.Log($"[PLANNER-CONTRACT][FREEPOLY] StartFreePolygon pt=({hitN.X:F2},{hitN.Y:F2}) verts={ActivePlanGraph.Vertices.Count} closed={ActivePlanGraph.IsPolygonClosed}");
                        miningCtrl.LastFeedbackText = "1. köşe konuldu — sıradaki köşelere tıkla, kapatmak için ilk köşeye tıkla!";
                        _hologramDirty = true;
                        _uiRectsDirty = true;
                        _handleRectsDirty = true;
                        return true;
                    }

                    bool added = ActivePlanGraph.TryAppendFreeVertex(hitN, 0.90f, out bool closedLoop);
                    Debug.Log($"[PLANNER-CONTRACT][FREEPOLY] AppendVertex added={added} verts={ActivePlanGraph.Vertices.Count} closed={closedLoop}");
                    if (closedLoop)
                    {
                        ActivePlanGraph.SetStoryCount(_selectedStoryCount);
                        ActivePlanGraph.SetRoofStyle(_selectedRoofStyle, 30f);
                        ActivePlanGraph.SetInteriorLayout(_selectedInteriorLayout);
                        ApplyParametricPlanToWorldNodes(rigidTimberBridge, worldChunks);
                        miningCtrl.LastFeedbackText = $"Serbest plan kapatıldı ({ActivePlanGraph.Vertices.Count} köşe) — köşe/duvar sürükle veya kat/çatı seç!";
                    }
                    else if (added)
                    {
                        _hologramDirty = true;
                        _handleRectsDirty = true;
                        miningCtrl.LastFeedbackText = ActivePlanGraph.Vertices.Count >= 3
                            ? $"{ActivePlanGraph.Vertices.Count}. köşe konuldu — kapatmak için yeşil halkaya (1. köşe) tıkla!"
                            : $"{ActivePlanGraph.Vertices.Count}. köşe konuldu — devam et veya Sağ Tık ile geri al.";
                    }
                    return true;
                }

                // 3) [2] Hizli Ev: plan bossa tiklanan yere secili hazir evi damgala!
                if (!ActivePlanGraph.IsFreePolygonMode && !ActivePlanGraph.IsPolygonClosed)
                {
                    SetParametricPresetAndPlace(_selectedFootprint, groundPt, architectCam.YawDeg, rigidTimberBridge, worldChunks);
                    miningCtrl.LastFeedbackText = $"{_selectedFootprint} ev yerleştirildi — köşe/duvar sürükle ([Ctrl] orantılı ölçek)!";
                    return true;
                }

                // 4) Kapali Plan / Ev Uzerinde Tutamac Etkilesimi: Kose Tutamaci (<= 0.90m)
                if (_hoveredVertexIndex >= 0)
                {
                    _draggingVertexIndex = _hoveredVertexIndex;
                    _draggingEdgeIndex = -1;
                    _dragLastGroundXZ = hitXZ;
                    _dragStartScreenPos = Input.mousePosition;
                    _didMoveDuringDrag = false;
                    _dragStartedWithCtrlScale = ctrlHeld;
                    CaptureDragStartBounds();
                    _hologramDirty = true;
                    return true;
                }

                // 5) Kapali Plan / Ev Uzerinde Duvar Kenari Tutamaci (<= 0.75m)
                if (_hoveredEdgeIndex >= 0)
                {
                    _selectedWallEdgeIndex = _hoveredEdgeIndex;
                    _draggingEdgeIndex = _hoveredEdgeIndex;
                    _draggingVertexIndex = -1;
                    _connectStartVertexIndex = -1;
                    _dragLastGroundXZ = hitXZ;
                    _dragStartScreenPos = Input.mousePosition;
                    _didMoveDuringDrag = false;
                    _dragStartedWithCtrlScale = ctrlHeld;
                    CaptureDragStartBounds();
                    _hologramDirty = true;
                    _uiRectsDirty = true;
                    return true;
                }

                // Bos zemine tik -> secimi temizle
                _selectedWallEdgeIndex = -1;
                _connectStartVertexIndex = -1;
                _hologramDirty = true;
                _uiRectsDirty = true;
                return true;
            }

            // Aktif Kose / Duvar Surukleme (60 FPS hafif makro yenileme + fare birakinca/0.15s tam analiz!)
            if (Input.GetMouseButton(0) && (_draggingVertexIndex >= 0 || _draggingEdgeIndex >= 0))
            {
                ConsumedClickThisFrame = true;
                Vector2 deltaXZ = hitXZ - _dragLastGroundXZ;
                if (!_didMoveDuringDrag && (Input.mousePosition - _dragStartScreenPos).sqrMagnitude >= 25f)
                {
                    _didMoveDuringDrag = true;
                    _connectStartVertexIndex = -1;
                }

                if (_didMoveDuringDrag && deltaXZ.sqrMagnitude >= 0.0036f)
                {
                    _dragLastGroundXZ = hitXZ;
                    bool changed = false;
                    if (_draggingVertexIndex >= 0)
                    {
                        if (ctrlHeld)
                        {
                            _dragStartedWithCtrlScale = true;
                            changed = ActivePlanGraph.ScaleUniformFromCornerDrag(_draggingVertexIndex, hitN);
                        }
                        else
                        {
                            changed = ActivePlanGraph.MoveVertex(_draggingVertexIndex, hitN, orthoSnap: false);
                        }
                    }
                    else if (_draggingEdgeIndex >= 0 && _draggingEdgeIndex < ActivePlanGraph.ExteriorEdges.Count)
                    {
                        var edge = ActivePlanGraph.ExteriorEdges[_draggingEdgeIndex];
                        NumVec2 a = ActivePlanGraph.Vertices[edge.VertexA].Position;
                        NumVec2 b = ActivePlanGraph.Vertices[edge.VertexB].Position;
                        NumVec2 ed = b - a;
                        float eLen = ed.Length();
                        if (eLen > 0.1f)
                        {
                            NumVec2 outward = new NumVec2(ed.Y / eLen, -ed.X / eLen);
                            float normalDelta = deltaXZ.x * outward.X + deltaXZ.y * outward.Y;
                            if (ctrlHeld) _dragStartedWithCtrlScale = true;
                            changed = ActivePlanGraph.DragWallEdgeNormal(_draggingEdgeIndex, normalDelta, preserveParallel: ctrlHeld);
                        }
                    }

                    if (changed)
                    {
                        RebuildMacroHologramOnly();
                        _pendingDeferredFullRebuild = true;
                        _deferredFullRebuildDueTime = Time.unscaledTime + 0.15f;
                    }
                }
                return true;
            }

            // Sol Tik Birakma: Surukleme bitir (hizli/simule up dahil son delta + Ctrl scale kontrat logu) veya kose-kose bagla
            if (Input.GetMouseButtonUp(0) && (_draggingVertexIndex >= 0 || _draggingEdgeIndex >= 0))
            {
                ConsumedClickThisFrame = true;
                if (!_didMoveDuringDrag && (Input.mousePosition - _dragStartScreenPos).sqrMagnitude >= 25f)
                {
                    _didMoveDuringDrag = true;
                    _connectStartVertexIndex = -1;
                }
                if (_didMoveDuringDrag)
                {
                    Vector2 finalDeltaXZ = hitXZ - _dragLastGroundXZ;
                    if (finalDeltaXZ.sqrMagnitude >= 0.0036f)
                    {
                        _dragLastGroundXZ = hitXZ;
                        bool useCtrlScale = ctrlHeld || _dragStartedWithCtrlScale;
                        bool finalChanged = false;
                        if (_draggingVertexIndex >= 0)
                        {
                            if (useCtrlScale)
                            {
                                _dragStartedWithCtrlScale = true;
                                finalChanged = ActivePlanGraph.ScaleUniformFromCornerDrag(_draggingVertexIndex, hitN);
                            }
                            else
                            {
                                finalChanged = ActivePlanGraph.MoveVertex(_draggingVertexIndex, hitN, orthoSnap: false);
                            }
                        }
                        else if (_draggingEdgeIndex >= 0 && _draggingEdgeIndex < ActivePlanGraph.ExteriorEdges.Count)
                        {
                            var edge = ActivePlanGraph.ExteriorEdges[_draggingEdgeIndex];
                            NumVec2 a = ActivePlanGraph.Vertices[edge.VertexA].Position;
                            NumVec2 b = ActivePlanGraph.Vertices[edge.VertexB].Position;
                            NumVec2 ed = b - a;
                            float eLen = ed.Length();
                            if (eLen > 0.1f)
                            {
                                NumVec2 outward = new NumVec2(ed.Y / eLen, -ed.X / eLen);
                                float normalDelta = finalDeltaXZ.x * outward.X + finalDeltaXZ.y * outward.Y;
                                if (useCtrlScale) _dragStartedWithCtrlScale = true;
                                finalChanged = ActivePlanGraph.DragWallEdgeNormal(_draggingEdgeIndex, normalDelta, preserveParallel: useCtrlScale);
                            }
                        }
                        if (finalChanged)
                        {
                            RebuildMacroHologramOnly();
                            _pendingDeferredFullRebuild = true;
                        }
                    }
                }
                int releasedVert = _draggingVertexIndex;
                bool wasDrag = _didMoveDuringDrag;
                bool wasCtrlScale = _dragStartedWithCtrlScale;
                _draggingVertexIndex = -1;
                _draggingEdgeIndex = -1;
                _didMoveDuringDrag = false;
                _dragStartedWithCtrlScale = false;

                if (wasDrag)
                {
                    if (wasCtrlScale && _dragStartBoundsSpanX > 0.1f && _dragStartBoundsSpanZ > 0.1f)
                    {
                        float endSpanX = ActivePlanGraph.BoundsMaxXZ.X - ActivePlanGraph.BoundsMinXZ.X;
                        float endSpanZ = ActivePlanGraph.BoundsMaxXZ.Y - ActivePlanGraph.BoundsMinXZ.Y;
                        float ratioX = endSpanX / _dragStartBoundsSpanX;
                        float ratioZ = endSpanZ / _dragStartBoundsSpanZ;
                        float aspectDiff = Mathf.Abs(ratioX - ratioZ);
                        bool ok = aspectDiff <= 0.03f;
                        Debug.Log(
                            $"[PLANNER-CONTRACT][SCALE] CtrlDragUniformScale start=({_dragStartBoundsSpanX:F2}x{_dragStartBoundsSpanZ:F2}) end=({endSpanX:F2}x{endSpanZ:F2}) " +
                            $"ratioX={ratioX:F3} ratioZ={ratioZ:F3} diff={aspectDiff:F4} pass={ok}");
                        if (!ok)
                        {
                            Debug.LogError($"[PLANNER-CONTRACT][FAIL] CtrlDragUniformScale aspect ratio drift diff={aspectDiff:F4} (>0.03)");
                        }
                    }

                    FlushPendingDeferredFullRebuild();
                    _handleRectsDirty = true;
                }
                else if (releasedVert >= 0 && ActivePlanGraph.IsFreePolygonMode)
                {
                    // Surukleme olmadi -> Serbest Plan kose-kose baglama
                    if (_connectStartVertexIndex < 0)
                    {
                        _connectStartVertexIndex = releasedVert;
                        miningCtrl.LastFeedbackText = $"Köşe #{releasedVert + 1} seçildi — bağlamak için başka bir köşeye tıkla (Sağ Tık: İptal).";
                    }
                    else if (_connectStartVertexIndex == releasedVert)
                    {
                        _connectStartVertexIndex = -1;
                    }
                    else
                    {
                        int vA = _connectStartVertexIndex;
                        int vB = releasedVert;
                        _connectStartVertexIndex = -1;
                        bool connected = ActivePlanGraph.TryConnectVertices(vA, vB);
                        Debug.Log($"[PLANNER-CONTRACT][FREEPOLY] ConnectVertices vA={vA} vB={vB} connected={connected}");
                        if (connected)
                        {
                            ApplyParametricPlanToWorldNodes(rigidTimberBridge, worldChunks);
                            miningCtrl.LastFeedbackText = $"Köşe #{vA + 1} <-> #{vB + 1} bağlandı!";
                        }
                    }
                }

                _hologramDirty = true;
                return true;
            }

            return true;
        }

        private void SwitchArchitectMode(bool freePolygon, Stage1MatterCrystalAndMiningController? miningCtrl)
        {
            ActivePlanGraph.IsFreePolygonMode = freePolygon;
            _connectStartVertexIndex = -1;
            _hologramDirty = true;
            _uiRectsDirty = true;
            _lastSummaryHash = int.MinValue;
            _lastTooltipHash = int.MinValue;
            Debug.Log($"[PLANNER-CONTRACT][UI] ModeSwitch expected=(FreePoly={freePolygon}) actual=(FreePoly={ActivePlanGraph.IsFreePolygonMode})");
            if (miningCtrl != null)
            {
                miningCtrl.LastFeedbackText = freePolygon
                    ? "[1] Serbest Plan: Zemine tıklayıp köşe koy, 1. köşeye tıklayıp kapat!"
                    : "[2] Hızlı Ev: Üstten şekil seç ve zemine tıklayıp yerleştir!";
            }
        }

        private void TryUndoFreeVertexAndRefresh(Stage1MatterCrystalAndMiningController? miningCtrl)
        {
            bool undone = ActivePlanGraph.TryUndoLastFreeVertex();
            Debug.Log($"[PLANNER-CONTRACT][FREEPOLY] UndoVertex undone={undone} verts={ActivePlanGraph.Vertices.Count} closed={ActivePlanGraph.IsPolygonClosed}");
            if (undone)
            {
                RebuildMacroHologramOnly();
                _uiRectsDirty = true;
                _handleRectsDirty = true;
                if (miningCtrl != null)
                {
                    miningCtrl.LastFeedbackText = $"Son köşe geri alındı (Kalan: {ActivePlanGraph.Vertices.Count} köşe).";
                }
            }
        }

        private void TryDeleteEdgeAndRefresh(
            int edgeIndex,
            Stage1RigidTimberBridge? bridge,
            Dictionary<(int cx, int cz), uint[]>? worldChunks,
            Stage1MatterCrystalAndMiningController? miningCtrl)
        {
            bool deleted = ActivePlanGraph.TryDeleteWallEdge(edgeIndex);
            Debug.Log($"[PLANNER-CONTRACT][FREEPOLY] DeleteWallEdge edge={edgeIndex} deleted={deleted} verts={ActivePlanGraph.Vertices.Count} closed={ActivePlanGraph.IsPolygonClosed}");
            if (!deleted) return;

            _selectedWallEdgeIndex = -1;
            _hoveredEdgeIndex = -1;
            _connectStartVertexIndex = -1;
            if (ActivePlanGraph.IsPolygonClosed && bridge != null)
            {
                ApplyParametricPlanToWorldNodes(bridge, worldChunks);
            }
            else
            {
                _nodes.Clear();
                _openingMarkers.Clear();
                RebuildMacroHologramOnly();
            }
            _uiRectsDirty = true;
            _handleRectsDirty = true;
            if (miningCtrl != null)
            {
                miningCtrl.LastFeedbackText = $"Duvar #{edgeIndex + 1} silindi.";
            }
        }

        private void CaptureDragStartBounds()
        {
            _dragStartBoundsSpanX = Mathf.Max(0.1f, ActivePlanGraph.BoundsMaxXZ.X - ActivePlanGraph.BoundsMinXZ.X);
            _dragStartBoundsSpanZ = Mathf.Max(0.1f, ActivePlanGraph.BoundsMaxXZ.Y - ActivePlanGraph.BoundsMinXZ.Y);
        }

        private int FindNearestVertexIndex(NumVec2 pointXZ, float maxRadiusM)
        {
            int best = -1;
            float bestD = maxRadiusM;
            for (int i = 0; i < ActivePlanGraph.Vertices.Count; i++)
            {
                float d = NumVec2.Distance(pointXZ, ActivePlanGraph.Vertices[i].Position);
                if (d < bestD)
                {
                    bestD = d;
                    best = i;
                }
            }
            return best;
        }

        private int FindNearestExteriorEdgeIndex(NumVec2 pointXZ, float maxRadiusM)
        {
            int best = -1;
            float bestD = maxRadiusM;
            for (int e = 0; e < ActivePlanGraph.ExteriorEdges.Count; e++)
            {
                var edge = ActivePlanGraph.ExteriorEdges[e];
                if (edge.VertexA < 0 || edge.VertexA >= ActivePlanGraph.Vertices.Count ||
                    edge.VertexB < 0 || edge.VertexB >= ActivePlanGraph.Vertices.Count) continue;
                NumVec2 a = ActivePlanGraph.Vertices[edge.VertexA].Position;
                NumVec2 b = ActivePlanGraph.Vertices[edge.VertexB].Position;
                float d = HousePlanGraph.DistancePointToSegment(pointXZ, a, b);
                if (d < bestD)
                {
                    bestD = d;
                    best = e;
                }
            }
            return best;
        }

        private void EmitPlannerHandleRectsLog(UnityEngine.Camera cam, ArchitectSiteCameraController architectCam)
        {
            _rectLogSb.Clear();
            _rectLogSb.Append("[PLANNER-HANDLE-RECTS] screen=").Append(Screen.width).Append('x').Append(Screen.height);

            // Zemin damga noktasi (kamera odagi)
            Vector3 stampWorld = architectCam.FocusWorldPos;
            Vector3 stampScr = cam.WorldToScreenPoint(stampWorld);
            if (stampScr.z > 0.1f)
            {
                _rectLogSb.Append(" stampPt=(").Append(Mathf.RoundToInt(stampScr.x)).Append(',').Append(Mathf.RoundToInt(stampScr.y)).Append(')');
            }

            float baseY = ActivePlanGraph.Vertices.Count > 0 ? ActivePlanGraph.BaseGroundY : stampWorld.y;
            for (int i = 0; i < ActivePlanGraph.Vertices.Count; i++)
            {
                var v = ActivePlanGraph.Vertices[i].Position;
                Vector3 sp = cam.WorldToScreenPoint(new Vector3(v.X, baseY + 0.25f, v.Y));
                if (sp.z > 0.1f)
                {
                    _rectLogSb.Append(" v").Append(i).Append("=(").Append(Mathf.RoundToInt(sp.x)).Append(',').Append(Mathf.RoundToInt(sp.y)).Append(')');
                }
            }

            if (ActivePlanGraph.IsPolygonClosed)
            {
                for (int e = 0; e < ActivePlanGraph.ExteriorEdges.Count; e++)
                {
                    var edge = ActivePlanGraph.ExteriorEdges[e];
                    if (edge.VertexA < 0 || edge.VertexA >= ActivePlanGraph.Vertices.Count ||
                        edge.VertexB < 0 || edge.VertexB >= ActivePlanGraph.Vertices.Count) continue;
                    NumVec2 mid = (ActivePlanGraph.Vertices[edge.VertexA].Position + ActivePlanGraph.Vertices[edge.VertexB].Position) * 0.5f;
                    Vector3 sp = cam.WorldToScreenPoint(new Vector3(mid.X, baseY + 0.25f, mid.Y));
                    if (sp.z > 0.1f)
                    {
                        _rectLogSb.Append(" edge").Append(e).Append("=(").Append(Mathf.RoundToInt(sp.x)).Append(',').Append(Mathf.RoundToInt(sp.y)).Append(')');
                    }
                }
            }

            Debug.Log(_rectLogSb.ToString());
        }

        private void EnsurePlannerGuiStyles()
        {
            if (_barBgStyle != null && _btnNormalStyle != null) return;

            _barBgStyle = new GUIStyle(GUI.skin.box)
            {
                alignment = TextAnchor.MiddleCenter,
                padding = new RectOffset(6, 6, 4, 4)
            };
            _btnNormalStyle = new GUIStyle(GUI.skin.button)
            {
                fontSize = 12,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                padding = new RectOffset(4, 4, 2, 2)
            };
            _btnDangerStyle = new GUIStyle(_btnNormalStyle);
            _btnConfirmStyle = new GUIStyle(_btnNormalStyle);
            _stripLabelStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 12,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleRight
            };
            _summaryLabelStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 12,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };
            _tooltipBoxStyle = new GUIStyle(GUI.skin.box)
            {
                fontSize = 12,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                padding = new RectOffset(8, 8, 3, 3)
            };
        }

        private void RegisterPlannerUiRect(Rect r, Vector2 guiMouse, EventType evType)
        {
            if (_activePlannerUiRectCount < _activePlannerUiRects.Length)
            {
                _activePlannerUiRects[_activePlannerUiRectCount++] = r;
            }
            if (r.Contains(guiMouse))
            {
                IsPointerOverPlannerUi = true;
                if (evType == EventType.MouseDown || evType == EventType.MouseUp || evType == EventType.MouseDrag)
                {
                    ConsumedClickThisFrame = true;
                }
            }
        }

        private void AppendButtonCenterForLog(string key, Rect r)
        {
            int cx = Mathf.RoundToInt(r.center.x);
            int cy = Mathf.RoundToInt(Screen.height - r.center.y);
            _rectLogSb.Append(' ').Append(key).Append("=(").Append(cx).Append(',').Append(cy).Append(')');
        }

        private void DrawParametricArchitectHud(ArchitectSiteCameraController? architectCam, UnityEngine.Camera? cam)
        {
            _ = cam;
            EnsurePlannerGuiStyles();
            IsPointerOverPlannerUi = false;
            _activePlannerUiRectCount = 0;

            Event? ev = Event.current;
            EventType evType = ev != null ? ev.type : EventType.Repaint;
            Vector2 guiMouse = new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y);

            // 1. FPS Insaat Modu (Plan Modu kapaliyken): Kompakt 4-Asama Katman Cubugu (0-GC)
            if (!IsDrawingModeActive)
            {
                if (_nodes.Count == 0) return;
                Rect stageBar = new Rect(Screen.width - 471f, 268f, 455f, 32f);
                RegisterPlannerUiRect(stageBar, guiMouse, evType);
                GUI.Box(stageBar, GUIContent.none, _barBgStyle!);

                if (_lastStageOtoNum != _currentActiveStage)
                {
                    _lastStageOtoNum = _currentActiveStage;
                    _uiSb.Clear();
                    _uiSb.Append("Oto(A").Append(_currentActiveStage).Append(')');
                    _stageOtoContent.text = _uiSb.ToString();
                }

                float bx = stageBar.x + 6f;
                float by = stageBar.y + 4f;
                for (int m = 0; m < FpsStageContents.Length; m++)
                {
                    GUIContent lbl = m == 0 ? _stageOtoContent : FpsStageContents[m];
                    bool active = _layerDisplayMode == m;
                    GUI.backgroundColor = active ? new Color(0.24f, 0.86f, 0.46f) : new Color(0.86f, 0.90f, 0.94f);
                    if (StratocraftDualInput.DualGuiButton(new Rect(bx, by, 71f, 24f), lbl, _btnNormalStyle!))
                    {
                        ConsumedClickThisFrame = true;
                        _layerDisplayMode = m;
                        ApplyLayeredNodeVisibility();
                        Debug.Log($"[PLANNER-CONTRACT][UI] FpsStageFilter mode={m} activeStage={_currentActiveStage}");
                    }
                    bx += 74f;
                }
                GUI.backgroundColor = Color.white;
                return;
            }

            // 2. [N] Izometrik Mimar Modu — Minimalist 2-Mod Ust-Orta Bar + Alt-Orta Ozet + Imlec Ipucu
            bool isFreeMode = ActivePlanGraph.IsFreePolygonMode;
            bool isClosed = ActivePlanGraph.IsPolygonClosed && ActivePlanGraph.Vertices.Count >= 3;
            bool isFpsPreview = architectCam != null && architectCam.IsFpsPreviewMode;
            bool showSelectedWall = isClosed && _selectedWallEdgeIndex >= 0 && _selectedWallEdgeIndex < ActivePlanGraph.ExteriorEdges.Count;

            int uiSig = (isFreeMode ? 1 : 0) |
                        (isClosed ? 2 : 0) |
                        (isFpsPreview ? 4 : 0) |
                        (showSelectedWall ? 8 : 0) |
                        (_enableFloorCutaway ? 16 : 0) |
                        ((_selectedStoryCount & 7) << 5) |
                        (((int)_selectedFootprint & 7) << 8) |
                        (((int)_selectedRoofStyle & 7) << 11);

            bool shouldLogUiRects = evType == EventType.Repaint &&
                                    (_uiRectsDirty ||
                                     uiSig != _lastLoggedUiSignature ||
                                     Screen.width != _lastLoggedUiScreenW ||
                                     Screen.height != _lastLoggedUiScreenH);
            if (shouldLogUiRects)
            {
                _uiRectsDirty = false;
                _lastLoggedUiSignature = uiSig;
                _lastLoggedUiScreenW = Screen.width;
                _lastLoggedUiScreenH = Screen.height;
                _rectLogSb.Clear();
                _rectLogSb.Append("[PLANNER-UI-RECTS] screen=").Append(Screen.width).Append('x').Append(Screen.height)
                    .Append(" mode=").Append(isFreeMode ? "FreePolygon" : "QuickHouse")
                    .Append(" closed=").Append(isClosed ? "True" : "False");
            }

            // =========================================================================
            // SATIR 1: Ust-Orta Mod & Aksiyon Cubugu
            // =========================================================================
            const float row1W = 648f;
            const float row1H = 36f;
            float row1X = Mathf.Max(8f, (Screen.width - row1W) * 0.5f);
            float row1Y = 12f;
            Rect row1Rect = new Rect(row1X, row1Y, row1W, row1H);
            RegisterPlannerUiRect(row1Rect, guiMouse, evType);

            GUI.backgroundColor = new Color(0.10f, 0.14f, 0.18f, 0.92f);
            GUI.Box(row1Rect, GUIContent.none, _barBgStyle!);

            float cx = row1X + 8f;
            float cy = row1Y + 5f;
            const float bh = 26f;

            // [1] Serbest Plan
            Rect freeBtnRect = new Rect(cx, cy, 138f, bh);
            if (shouldLogUiRects) AppendButtonCenterForLog("freeBtn", freeBtnRect);
            GUI.backgroundColor = isFreeMode ? new Color(0.20f, 0.86f, 0.48f) : new Color(0.75f, 0.82f, 0.88f);
            if (StratocraftDualInput.DualGuiButton(freeBtnRect, ContentModeFree, _btnNormalStyle!))
            {
                ConsumedClickThisFrame = true;
                SwitchArchitectMode(freePolygon: true, miningCtrl: null);
            }
            cx += 144f;

            // [2] Hizli Ev
            Rect quickBtnRect = new Rect(cx, cy, 114f, bh);
            if (shouldLogUiRects) AppendButtonCenterForLog("quickBtn", quickBtnRect);
            GUI.backgroundColor = !isFreeMode ? new Color(0.20f, 0.86f, 0.48f) : new Color(0.75f, 0.82f, 0.88f);
            if (StratocraftDualInput.DualGuiButton(quickBtnRect, ContentModeQuick, _btnNormalStyle!))
            {
                ConsumedClickThisFrame = true;
                SwitchArchitectMode(freePolygon: false, miningCtrl: null);
            }
            cx += 130f;

            // [F5] FPS Bakis (GERCEK ToggleFpsPreview cagrisi!)
            Rect fpsBtnRect = new Rect(cx, cy, 122f, bh);
            if (shouldLogUiRects) AppendButtonCenterForLog("fpsBtn", fpsBtnRect);
            GUI.backgroundColor = isFpsPreview ? new Color(0.28f, 0.78f, 0.98f) : new Color(0.80f, 0.86f, 0.92f);
            if (StratocraftDualInput.DualGuiButton(fpsBtnRect, isFpsPreview ? ContentFpsReturn : ContentFpsEnter, _btnNormalStyle!))
            {
                ConsumedClickThisFrame = true;
                if (architectCam != null)
                {
                    architectCam.ToggleFpsPreview();
                }
                _uiRectsDirty = true;
                Debug.Log($"[PLANNER-CONTRACT][UI] FpsPreviewButton clicked -> IsFpsPreview={(architectCam != null && architectCam.IsFpsPreviewMode)}");
            }
            cx += 128f;

            // Temizle
            Rect clearBtnRect = new Rect(cx, cy, 80f, bh);
            if (shouldLogUiRects) AppendButtonCenterForLog("clearBtn", clearBtnRect);
            GUI.backgroundColor = new Color(0.95f, 0.36f, 0.32f);
            if (StratocraftDualInput.DualGuiButton(clearBtnRect, ContentClear, _btnDangerStyle!))
            {
                ConsumedClickThisFrame = true;
                ClearAllNodes(keepUndoHistory: false);
                Debug.Log($"[PLANNER-CONTRACT][UI] ClearPlan clicked -> nodes={_nodes.Count} verts={ActivePlanGraph.Vertices.Count}");
            }
            cx += 86f;

            // Insaya Basla [N]
            Rect confirmBtnRect = new Rect(cx, cy, 144f, bh);
            if (shouldLogUiRects) AppendButtonCenterForLog("confirmBtn", confirmBtnRect);
            GUI.backgroundColor = new Color(0.22f, 0.88f, 0.48f);
            if (StratocraftDualInput.DualGuiButton(confirmBtnRect, ContentConfirm, _btnConfirmStyle!))
            {
                ConsumedClickThisFrame = true;
                ExitDrawingMode(architectCam);
                ApplyLayeredNodeVisibility();
                Debug.Log($"[PLANNER-CONTRACT][UI] ConfirmStartBuild clicked -> Drawing={IsDrawingModeActive} nodes={_nodes.Count}");
            }
            GUI.backgroundColor = Color.white;

            float nextRowY = row1Y + row1H + 4f;

            // =========================================================================
            // SATIR 2A: Hizli Ev Sekil Sablonlari (Yalnizca Hizli Ev Modunda)
            // =========================================================================
            if (!isFreeMode)
            {
                const float presetBarW = 436f;
                const float presetBarH = 32f;
                float pX = Mathf.Max(8f, (Screen.width - presetBarW) * 0.5f);
                Rect presetRect = new Rect(pX, nextRowY, presetBarW, presetBarH);
                RegisterPlannerUiRect(presetRect, guiMouse, evType);

                GUI.backgroundColor = new Color(0.10f, 0.14f, 0.18f, 0.88f);
                GUI.Box(presetRect, GUIContent.none, _barBgStyle!);

                float px = pX + 8f;
                float py = nextRowY + 4f;
                for (int i = 0; i < QuickFootprintPresets.Length; i++)
                {
                    Rect r = new Rect(px, py, 66f, 24f);
                    if (shouldLogUiRects) AppendButtonCenterForLog(QuickFootprintLogKeys[i], r);
                    GUI.backgroundColor = _selectedFootprint == QuickFootprintPresets[i]
                        ? new Color(0.22f, 0.86f, 0.48f)
                        : new Color(0.80f, 0.86f, 0.90f);
                    if (StratocraftDualInput.DualGuiButton(r, QuickFootprintContents[i], _btnNormalStyle!))
                    {
                        ConsumedClickThisFrame = true;
                        _selectedFootprint = QuickFootprintPresets[i];
                        Debug.Log($"[PLANNER-CONTRACT][UI] SelectPreset preset={_selectedFootprint} hadClosed={isClosed}");
                        if (isClosed && _cachedBridgeForUi != null)
                        {
                            Vector3 center = new Vector3(ActivePlanGraph.CentroidXZ.X, ActivePlanGraph.BaseGroundY, ActivePlanGraph.CentroidXZ.Y);
                            float yaw = architectCam != null ? architectCam.YawDeg : _manualYawDeg;
                            SetParametricPresetAndPlace(_selectedFootprint, center, yaw, _cachedBridgeForUi, _cachedChunksForUi);
                        }
                        _uiRectsDirty = true;
                    }
                    px += 70f;
                }
                GUI.backgroundColor = Color.white;
                nextRowY += presetBarH + 4f;
            }

            // =========================================================================
            // SATIR 2B: Parametrik Kat / Cati / Oda / Kesit Seridi (Kapali plan/ev varken)
            // =========================================================================
            if (isClosed)
            {
                const float paramW = 816f;
                const float paramH = 32f;
                float pmX = Mathf.Max(8f, (Screen.width - paramW) * 0.5f);
                Rect paramRect = new Rect(pmX, nextRowY, paramW, paramH);
                RegisterPlannerUiRect(paramRect, guiMouse, evType);

                GUI.backgroundColor = new Color(0.10f, 0.14f, 0.18f, 0.88f);
                GUI.Box(paramRect, GUIContent.none, _barBgStyle!);
                GUI.backgroundColor = Color.white;

                float ux = pmX + 6f;
                float uy = nextRowY + 4f;

                // Kat: 1 2 3 4
                GUI.Label(new Rect(ux, uy, 30f, 24f), ContentStoryLbl, _stripLabelStyle!);
                ux += 32f;
                for (int st = 1; st <= 4; st++)
                {
                    Rect r = new Rect(ux, uy, 28f, 24f);
                    if (shouldLogUiRects)
                    {
                        _rectLogSb.Append(" story").Append(st).Append("=(")
                            .Append(Mathf.RoundToInt(r.center.x)).Append(',')
                            .Append(Mathf.RoundToInt(Screen.height - r.center.y)).Append(')');
                    }
                    GUI.backgroundColor = _selectedStoryCount == st ? new Color(0.22f, 0.86f, 0.48f) : new Color(0.80f, 0.86f, 0.90f);
                    if (StratocraftDualInput.DualGuiButton(r, StoryContents[st - 1], _btnNormalStyle!))
                    {
                        ConsumedClickThisFrame = true;
                        _selectedStoryCount = st;
                        ActivePlanGraph.SetStoryCount(st);
                        _activeStoryIndex = Math.Min(_activeStoryIndex, st - 1);
                        Debug.Log($"[PLANNER-CONTRACT][UI] StoryCount stories={st}");
                        if (_cachedBridgeForUi != null) ApplyParametricPlanToWorldNodes(_cachedBridgeForUi, _cachedChunksForUi);
                    }
                    ux += 30f;
                }
                ux += 8f;

                // Cati: Besik | Kirma | Tek | Duz
                GUI.backgroundColor = Color.white;
                GUI.Label(new Rect(ux, uy, 34f, 24f), ContentRoofLbl, _stripLabelStyle!);
                ux += 36f;
                for (int i = 0; i < RoofPresets.Length; i++)
                {
                    float rw = i < 2 ? 52f : 42f;
                    Rect r = new Rect(ux, uy, rw, 24f);
                    if (shouldLogUiRects) AppendButtonCenterForLog(RoofLogKeys[i], r);
                    GUI.backgroundColor = _selectedRoofStyle == RoofPresets[i] ? new Color(0.22f, 0.86f, 0.48f) : new Color(0.80f, 0.86f, 0.90f);
                    if (StratocraftDualInput.DualGuiButton(r, RoofContents[i], _btnNormalStyle!))
                    {
                        ConsumedClickThisFrame = true;
                        _selectedRoofStyle = RoofPresets[i];
                        ActivePlanGraph.SetRoofStyle(RoofPresets[i], 30f);
                        Debug.Log($"[PLANNER-CONTRACT][UI] RoofStyle roof={RoofPresets[i]}");
                        if (_cachedBridgeForUi != null) ApplyParametricPlanToWorldNodes(_cachedBridgeForUi, _cachedChunksForUi);
                    }
                    ux += rw + 2f;
                }
                ux += 8f;

                // Oda: Bos | Koridor | L-Oda | Atolye
                GUI.backgroundColor = Color.white;
                GUI.Label(new Rect(ux, uy, 34f, 24f), ContentRoomLbl, _stripLabelStyle!);
                ux += 36f;
                for (int i = 0; i < RoomPresets.Length; i++)
                {
                    float iw = i == 0 ? 44f : (i == 1 ? 60f : (i == 2 ? 52f : 56f));
                    Rect r = new Rect(ux, uy, iw, 24f);
                    if (shouldLogUiRects) AppendButtonCenterForLog(RoomLogKeys[i], r);
                    GUI.backgroundColor = _selectedInteriorLayout == RoomPresets[i] ? new Color(0.22f, 0.86f, 0.48f) : new Color(0.80f, 0.86f, 0.90f);
                    if (StratocraftDualInput.DualGuiButton(r, RoomContents[i], _btnNormalStyle!))
                    {
                        ConsumedClickThisFrame = true;
                        _selectedInteriorLayout = RoomPresets[i];
                        ActivePlanGraph.SetInteriorLayout(RoomPresets[i]);
                        Debug.Log($"[PLANNER-CONTRACT][UI] InteriorLayout layout={RoomPresets[i]}");
                        if (_cachedBridgeForUi != null) ApplyParametricPlanToWorldNodes(_cachedBridgeForUi, _cachedChunksForUi);
                    }
                    ux += iw + 2f;
                }
                ux += 8f;

                // Kesit: Kapali / Acik (Varsayilan Kapali!)
                Rect cutRect = new Rect(ux, uy, 100f, 24f);
                if (shouldLogUiRects) AppendButtonCenterForLog("cutawayBtn", cutRect);
                GUI.backgroundColor = _enableFloorCutaway ? new Color(0.32f, 0.78f, 0.98f) : new Color(0.80f, 0.86f, 0.90f);
                if (StratocraftDualInput.DualGuiButton(cutRect, _enableFloorCutaway ? ContentCutawayOn : ContentCutawayOff, _btnNormalStyle!))
                {
                    ConsumedClickThisFrame = true;
                    _enableFloorCutaway = !_enableFloorCutaway;
                    ApplyLayeredNodeVisibility();
                    _uiRectsDirty = true;
                    Debug.Log($"[PLANNER-CONTRACT][UI] CutawayToggle enabled={_enableFloorCutaway}");
                }
                GUI.backgroundColor = Color.white;
                nextRowY += paramH + 4f;
            }

            // =========================================================================
            // SATIR 2C: Secili Duvar Mini-Cubugu (Yalnizca bir duvara tiklandiginda)
            // =========================================================================
            if (showSelectedWall)
            {
                var edge = ActivePlanGraph.ExteriorEdges[_selectedWallEdgeIndex];
                NumVec2 a = ActivePlanGraph.Vertices[edge.VertexA].Position;
                NumVec2 b = ActivePlanGraph.Vertices[edge.VertexB].Position;
                float edgeLen = NumVec2.Distance(a, b);
                int wallHash = (_selectedWallEdgeIndex * 397) ^ Mathf.RoundToInt(edgeLen * 10f) ^ (edge.WindowCount << 16);
                if (wallHash != _lastWallInfoHash)
                {
                    _lastWallInfoHash = wallHash;
                    _uiSb.Clear();
                    _uiSb.Append("Duvar #").Append(_selectedWallEdgeIndex + 1).Append(" (").Append(edgeLen.ToString("F1")).Append("m)");
                    _wallInfoContent.text = _uiSb.ToString();
                    _uiSb.Clear();
                    _uiSb.Append("Pencere: ").Append(edge.WindowCount);
                    _wallWinContent.text = _uiSb.ToString();
                }

                const float wallBarW = 568f;
                const float wallBarH = 30f;
                float wx = Mathf.Max(8f, (Screen.width - wallBarW) * 0.5f);
                Rect wallBarRect = new Rect(wx, nextRowY, wallBarW, wallBarH);
                RegisterPlannerUiRect(wallBarRect, guiMouse, evType);

                GUI.backgroundColor = new Color(0.14f, 0.15f, 0.10f, 0.90f);
                GUI.Box(wallBarRect, GUIContent.none, _barBgStyle!);
                GUI.backgroundColor = Color.white;

                float bx = wx + 8f;
                float by = nextRowY + 3f;
                GUI.Label(new Rect(bx, by, 114f, 24f), _wallInfoContent, _stripLabelStyle!);
                bx += 118f;

                Rect wMinusR = new Rect(bx, by, 54f, 24f);
                if (shouldLogUiRects) AppendButtonCenterForLog("wallMinus", wMinusR);
                if (StratocraftDualInput.DualGuiButton(wMinusR, ContentWallMinus, _btnNormalStyle!))
                {
                    ConsumedClickThisFrame = true;
                    if (ActivePlanGraph.SetWallEdgeLength(_selectedWallEdgeIndex, edgeLen - 0.5f) && _cachedBridgeForUi != null)
                        ApplyParametricPlanToWorldNodes(_cachedBridgeForUi, _cachedChunksForUi);
                }
                bx += 58f;

                Rect wPlusR = new Rect(bx, by, 54f, 24f);
                if (shouldLogUiRects) AppendButtonCenterForLog("wallPlus", wPlusR);
                if (StratocraftDualInput.DualGuiButton(wPlusR, ContentWallPlus, _btnNormalStyle!))
                {
                    ConsumedClickThisFrame = true;
                    if (ActivePlanGraph.SetWallEdgeLength(_selectedWallEdgeIndex, edgeLen + 0.5f) && _cachedBridgeForUi != null)
                        ApplyParametricPlanToWorldNodes(_cachedBridgeForUi, _cachedChunksForUi);
                }
                bx += 60f;

                Rect wDoorR = new Rect(bx, by, 82f, 24f);
                if (shouldLogUiRects) AppendButtonCenterForLog("wallDoor", wDoorR);
                if (StratocraftDualInput.DualGuiButton(wDoorR, edge.HasDoor ? ContentWallDoorOn : ContentWallDoorOff, _btnNormalStyle!))
                {
                    ConsumedClickThisFrame = true;
                    ActivePlanGraph.SetWallEdgeOpenings(_selectedWallEdgeIndex, !edge.HasDoor, edge.WindowCount, edge.IsGableEnd);
                    if (_cachedBridgeForUi != null) ApplyParametricPlanToWorldNodes(_cachedBridgeForUi, _cachedChunksForUi);
                }
                bx += 86f;

                Rect wWinR = new Rect(bx, by, 80f, 24f);
                if (shouldLogUiRects) AppendButtonCenterForLog("wallWin", wWinR);
                if (StratocraftDualInput.DualGuiButton(wWinR, _wallWinContent, _btnNormalStyle!))
                {
                    ConsumedClickThisFrame = true;
                    int nextW = (edge.WindowCount + 1) % 3;
                    ActivePlanGraph.SetWallEdgeOpenings(_selectedWallEdgeIndex, edge.HasDoor, nextW, edge.IsGableEnd);
                    if (_cachedBridgeForUi != null) ApplyParametricPlanToWorldNodes(_cachedBridgeForUi, _cachedChunksForUi);
                }
                bx += 84f;

                Rect wGableR = new Rect(bx, by, 62f, 24f);
                if (shouldLogUiRects) AppendButtonCenterForLog("wallGable", wGableR);
                if (StratocraftDualInput.DualGuiButton(wGableR, edge.IsGableEnd ? ContentWallGableOn : ContentWallGableOff, _btnNormalStyle!))
                {
                    ConsumedClickThisFrame = true;
                    ActivePlanGraph.SetWallEdgeOpenings(_selectedWallEdgeIndex, edge.HasDoor, edge.WindowCount, !edge.IsGableEnd);
                    if (_cachedBridgeForUi != null) ApplyParametricPlanToWorldNodes(_cachedBridgeForUi, _cachedChunksForUi);
                }
                bx += 66f;

                Rect wDelR = new Rect(bx, by, 76f, 24f);
                if (shouldLogUiRects) AppendButtonCenterForLog("wallDelete", wDelR);
                GUI.backgroundColor = new Color(0.95f, 0.36f, 0.32f);
                if (StratocraftDualInput.DualGuiButton(wDelR, ContentWallDelete, _btnDangerStyle!))
                {
                    ConsumedClickThisFrame = true;
                    TryDeleteEdgeAndRefresh(_selectedWallEdgeIndex, _cachedBridgeForUi, _cachedChunksForUi, null);
                }
                GUI.backgroundColor = Color.white;
            }

            if (shouldLogUiRects)
            {
                Debug.Log(_rectLogSb.ToString());
            }

            // =========================================================================
            // ALT-ORTA: Tek Satir Canli Ozet Cubugu (0-GC)
            // =========================================================================
            float sumW = Mathf.Min(Screen.width - 32f, 840f);
            const float sumH = 30f;
            Rect sumRect = new Rect((Screen.width - sumW) * 0.5f, Screen.height - sumH - 12f, sumW, sumH);
            RegisterPlannerUiRect(sumRect, guiMouse, evType);

            float spanX = isClosed ? (ActivePlanGraph.BoundsMaxXZ.X - ActivePlanGraph.BoundsMinXZ.X) : 0f;
            float spanZ = isClosed ? (ActivePlanGraph.BoundsMaxXZ.Y - ActivePlanGraph.BoundsMinXZ.Y) : 0f;
            int sumHash = (isFreeMode ? 1 : 0) ^ (isClosed ? 2 : 0) ^ (ActivePlanGraph.Vertices.Count << 3) ^
                          (_nodes.Count << 8) ^ (LastSummary.OverallStabilityPct << 18) ^
                          (LastSummary.WillStand ? 1 << 26 : 0) ^
                          (Mathf.RoundToInt(spanX * 10f) * 31) ^ (Mathf.RoundToInt(spanZ * 10f) * 131);
            if (sumHash != _lastSummaryHash)
            {
                _lastSummaryHash = sumHash;
                _uiSb.Clear();
                _uiSb.Append(isFreeMode ? "Mod: Serbest Plan" : "Mod: Hızlı Ev");
                if (isClosed)
                {
                    _uiSb.Append("  |  ").Append(spanX.ToString("F1")).Append('x').Append(spanZ.ToString("F1")).Append(" m");
                    _uiSb.Append(LastSummary.WillStand ? "  |  SAĞLAM (%" : "  |  KRİTİK (%")
                        .Append(LastSummary.OverallStabilityPct).Append(')');
                    _uiSb.Append("  |  Parça: ").Append(_nodes.Count);
                    _uiSb.Append("  |  [Ctrl] Orantılı  [Alt+Tık/Del] Sil  [WASD/Sağ Tık] Kamera");
                }
                else if (isFreeMode)
                {
                    _uiSb.Append("  |  Köşe: ").Append(ActivePlanGraph.Vertices.Count);
                    _uiSb.Append("  |  [Sol Tık] Köşe Koy  [İlk Köşe] Kapat  [Sağ Tık] Geri Al  [WASD] Kamera");
                }
                else
                {
                    _uiSb.Append("  |  [Sol Tık] Zemine Ev Yerleştir  [WASD/Sağ Tık] Kamera");
                }
                _summaryContent.text = _uiSb.ToString();
            }

            GUI.backgroundColor = new Color(0.08f, 0.11f, 0.15f, 0.90f);
            GUI.Box(sumRect, GUIContent.none, _barBgStyle!);
            GUI.backgroundColor = Color.white;
            GUI.Label(sumRect, _summaryContent, _summaryLabelStyle!);

            // =========================================================================
            // BAGLAMSAL IMLEC IPUCU (Yalnizca 3B dunya uzerindeyken)
            // =========================================================================
            if (!IsPointerOverPlannerUi && architectCam != null && architectCam.IsOverheadActive)
            {
                int tipState = 0;
                int tipLenDeci = Mathf.RoundToInt(_rubberBandLengthM * 10f);
                if (_draggingVertexIndex >= 0) tipState = _dragStartedWithCtrlScale ? 1 : 2;
                else if (_draggingEdgeIndex >= 0) tipState = _dragStartedWithCtrlScale ? 3 : 4;
                else if (_isHoveringCloseLoopTarget) tipState = 5;
                else if (_connectStartVertexIndex >= 0 && _hoveredVertexIndex >= 0 && _hoveredVertexIndex != _connectStartVertexIndex) tipState = 6;
                else if (_hoveredVertexIndex >= 0) tipState = 7;
                else if (_hoveredEdgeIndex >= 0) tipState = 8;
                else if (isFreeMode && !isClosed && ActivePlanGraph.Vertices.Count > 0) tipState = 9;
                else if (isFreeMode && !isClosed) tipState = 10;
                else if (!isFreeMode && !isClosed) tipState = 11;
                else tipState = 12;

                int tipHash = (tipState << 16) ^ (tipState is 5 or 9 ? tipLenDeci : 0);
                if (tipHash != _lastTooltipHash)
                {
                    _lastTooltipHash = tipHash;
                    _uiSb.Clear();
                    switch (tipState)
                    {
                        case 1: _uiSb.Append("Köşe (Ctrl): Orantılı Ölçek"); break;
                        case 2: _uiSb.Append("Köşe: Taşı | Ctrl: Orantılı"); break;
                        case 3: _uiSb.Append("Duvar (Ctrl): Orantılı Ölçek"); break;
                        case 4: _uiSb.Append("Duvar: Uzat | Ctrl: Orantılı"); break;
                        case 5: _uiSb.Append("İlk Köşe: Kapat (").Append(_rubberBandLengthM.ToString("F1")).Append("m)"); break;
                        case 6: _uiSb.Append("Köşe: Bağla | Sağ Tık: İptal"); break;
                        case 7: _uiSb.Append("Köşe: Sürükle | Ctrl: Orantılı"); break;
                        case 8: _uiSb.Append("Duvar: Uzat | Alt+Tık/Del: Sil"); break;
                        case 9: _uiSb.Append("Zemin: Köşe Koy (").Append(_rubberBandLengthM.ToString("F1")).Append("m) | Sağ Tık: Geri Al"); break;
                        case 10: _uiSb.Append("Zemin: Köşe Koy | Sağ Tık: Geri Al"); break;
                        case 11: _uiSb.Append("Zemin: Tıkla ve Evi Yerleştir"); break;
                        default: _uiSb.Append("Köşe/Duvar Sürükle | Ctrl: Orantılı"); break;
                    }
                    _tooltipContent.text = _uiSb.ToString();
                }

                float tipW = Mathf.Clamp(_tooltipContent.text.Length * 7.6f + 22f, 150f, 340f);
                const float tipH = 26f;
                float tx = Mathf.Clamp(guiMouse.x + 18f, 8f, Screen.width - tipW - 8f);
                float ty = Mathf.Clamp(guiMouse.y + 18f, 8f, Screen.height - tipH - 50f);
                GUI.backgroundColor = new Color(0.06f, 0.09f, 0.12f, 0.90f);
                GUI.Box(new Rect(tx, ty, tipW, tipH), _tooltipContent, _tooltipBoxStyle!);
                GUI.backgroundColor = Color.white;
            }
        }
    }
}
#endif
