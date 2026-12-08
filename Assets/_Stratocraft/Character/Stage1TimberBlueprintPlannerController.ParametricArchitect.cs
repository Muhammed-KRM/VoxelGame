#if UNITY_5_3_OR_NEWER
#nullable enable
using System;
using System.Collections.Generic;
using Stratocraft.Core.Construction;
using Stratocraft.Core.Constants;
using Stratocraft.Physics.RigidTimber;
using UnityEngine;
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
        private readonly List<(Vector3 a, Vector3 b, float baseY, float topY)> _builtWallsScratch = new(32);
        private readonly List<BuiltWallSegment> _numBuiltWallsScratch = new(32);

        private FootprintPreset _selectedFootprint = FootprintPreset.Rectangle4;
        private RoofStylePreset _selectedRoofStyle = RoofStylePreset.Gable;
        private InteriorLayoutPreset _selectedInteriorLayout = InteriorLayoutPreset.EmptyOpenHall;
        private int _selectedStoryCount = 2;
        private float _selectedElongationRatio = 0.55f;

        private int _selectedWallEdgeIndex = -1;
        private int _draggingVertexIndex = -1;
        private int _draggingEdgeIndex = -1;
        private Vector2 _dragLastGroundXZ;

        private bool _hasManualInteriorStart;
        private Vector2 _manualInteriorStartXZ;

        private bool _enableFloorCutaway = true;
        private int _layerDisplayMode; // 0 = Otomatik Aktif Asama, 1..4 = Secili Asama, 5 = Tumu
        private int _currentActiveStage = 1;

        private bool _needPendingArchitectRebuild;
        private Stage1RigidTimberBridge? _cachedBridgeForUi;
        private Dictionary<(int cx, int cz), uint[]>? _cachedChunksForUi;

        public bool IsPointerOverPlannerUi { get; private set; }
        public int CurrentActiveBuildStage => _currentActiveStage;
        public int SelectedWallEdgeIndex => _selectedWallEdgeIndex;

        private void ResetParametricArchitectState()
        {
            ActivePlanGraph.Clear();
            _selectedWallEdgeIndex = -1;
            _draggingVertexIndex = -1;
            _draggingEdgeIndex = -1;
            _hasManualInteriorStart = false;
            _layerDisplayMode = 0;
            _currentActiveStage = 1;
            _needPendingArchitectRebuild = false;
        }

        public void SetParametricPresetAndPlace(
            FootprintPreset preset,
            Vector3 centerWorld,
            float yawDeg,
            Stage1RigidTimberBridge bridge,
            Dictionary<(int cx, int cz), uint[]>? worldChunks)
        {
            _selectedFootprint = preset;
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
            _selectedWallEdgeIndex = ActivePlanGraph.ExteriorEdges.Count > 0 ? 0 : -1;
            ApplyParametricPlanToWorldNodes(bridge, worldChunks);
        }

        public void ApplyParametricPlanToWorldNodes(
            Stage1RigidTimberBridge bridge,
            Dictionary<(int cx, int cz), uint[]>? worldChunks)
        {
            if (ActivePlanGraph.Vertices.Count < 3) return;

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
                BuildPlacedNodeVisual(placed);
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
                RefreshAutoHouseHearthGuideVisual();
            }

            SyncBuiltNodesFromWorld(bridge);
            ReanalyzeAllPlacedNodes();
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

        /// <summary>
        /// İP-5: Ekranda 225 ust uste tel kafes yerine yalnizca aktif asama + temiz dis silueti gosterir.
        /// K-1: Mimar kamerasinda Kat Kesiti aciksa secili katin ustunu gizler.
        /// </summary>
        private void ApplyLayeredNodeVisibility()
        {
            if (_nodes.Count == 0)
            {
                _currentActiveStage = 1;
                return;
            }

            // En dusuk tamamlanmamis asamayi bul (1: Direk -> 2: Duvar -> 3: Kiris/Doseme -> 4: Cati)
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

            int visibleTargetStage = _layerDisplayMode is >= 1 and <= 4
                ? _layerDisplayMode
                : _currentActiveStage;

            for (int i = 0; i < _nodes.Count; i++)
            {
                var node = _nodes[i];
                if (node.RootGo == null) continue;
                if (node.Eval.Tier == BlueprintStabilityTier.BuiltSolid || node.Spec.IsBuilt)
                {
                    node.RootGo.SetActive(false);
                    continue;
                }

                PlanBuildStage st = node.BuildStage != 0
                    ? node.BuildStage
                    : InferBuildStageForSpec(in node.Spec);

                // Mimar kamerasi Kat Kesiti (Floor Cutaway)
                if (IsDrawingModeActive && _enableFloorCutaway && node.StoryIndex > _activeStoryIndex)
                {
                    node.RootGo.SetActive(false);
                    continue;
                }

                // Tumu modu (5) degilse, aktif asamayi goster; ust asamalardan yalnizca kose direk/cati omurga siluetini ince birak
                bool show = _layerDisplayMode == 5 ||
                            (int)st == visibleTargetStage ||
                            (IsDrawingModeActive && node.IsPerimeterKeyAnchor);
                node.RootGo.SetActive(show);

                if (show && node.InstanceMat != null)
                {
                    Color c = GetColorForTier(node.Eval.Tier);
                    if ((int)st != visibleTargetStage && _layerDisplayMode != 5)
                    {
                        c.a *= 0.24f; // Arka plan silueti
                    }
                    else if (_selectedWallEdgeIndex >= 0 && ActivePlanGraph.Vertices.Count >= 3 && IsNodeNearSelectedEdge(in node.Spec))
                    {
                        c = new Color(1.0f, 0.88f, 0.16f, 0.85f); // Secili duvar kenari sari vurgu
                    }
                    node.InstanceMat.color = c;
                    if (node.InstanceMat.HasProperty("_BaseColor")) node.InstanceMat.SetColor("_BaseColor", c);
                }
            }
        }

        private bool IsNodeNearSelectedEdge(in BlueprintNodeSpec spec)
        {
            if (_selectedWallEdgeIndex < 0 || _selectedWallEdgeIndex >= ActivePlanGraph.ExteriorEdges.Count) return false;
            var edge = ActivePlanGraph.ExteriorEdges[_selectedWallEdgeIndex];
            NumVec2 a = ActivePlanGraph.Vertices[edge.VertexA].Position;
            NumVec2 b = ActivePlanGraph.Vertices[edge.VertexB].Position;
            NumVec2 p = new NumVec2(spec.Position.X, spec.Position.Z);
            return HousePlanGraph.DistancePointToSegment(p, a, b) <= 0.45f;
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

            if (_needPendingArchitectRebuild)
            {
                _needPendingArchitectRebuild = false;
                if (ActivePlanGraph.Vertices.Count < 3)
                {
                    Vector3 focus = architectCam != null ? architectCam.FocusWorldPos : playerTr.position + playerTr.forward * 5f;
                    SetParametricPresetAndPlace(_selectedFootprint, focus, playerTr.eulerAngles.y, rigidTimberBridge, worldChunks);
                }
                else
                {
                    ApplyParametricPlanToWorldNodes(rigidTimberBridge, worldChunks);
                }
            }

            if (architectCam == null || !architectCam.IsOverheadActive || cam == null)
            {
                return false;
            }

            if (IsPointerOverPlannerUi)
            {
                return true;
            }

            float planeY = ActivePlanGraph.Vertices.Count >= 3
                ? ActivePlanGraph.BaseGroundY
                : SampleGroundY(architectCam.FocusWorldPos.x, architectCam.FocusWorldPos.z, playerTr.position.y, worldChunks);

            Ray mouseRay = cam.ScreenPointToRay(Input.mousePosition);
            if (Mathf.Abs(mouseRay.direction.y) < 0.02f) return true;
            float hitT = (planeY - mouseRay.origin.y) / mouseRay.direction.y;
            if (hitT < 0.5f || hitT > 80f) return true;

            Vector3 groundPt = mouseRay.origin + mouseRay.direction * hitT;
            Vector2 hitXZ = new Vector2(groundPt.x, groundPt.z);
            bool ctrlHeld = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);

            if (Input.GetMouseButtonDown(0))
            {
                ConsumedClickThisFrame = true;

                // 1) Henuz plan yoksa direkt tiklanan yere secili cokgen evi yerlestir!
                if (ActivePlanGraph.Vertices.Count < 3)
                {
                    SetParametricPresetAndPlace(_selectedFootprint, groundPt, architectCam.YawDeg, rigidTimberBridge, worldChunks);
                    miningCtrl.LastFeedbackText = $"🏡 {_selectedFootprint} ev planı yerleştirildi! Köşe/duvar tutup sürükleyerek düzenle.";
                    return true;
                }

                // 2) Elle ic duvar modu seciliyse poligon ici tikla-ciz
                if (_selectedInteriorLayout == InteriorLayoutPreset.ManualInteriorWalls)
                {
                    var p2 = new NumVec2(hitXZ.x, hitXZ.y);
                    if (!_hasManualInteriorStart)
                    {
                        _hasManualInteriorStart = true;
                        _manualInteriorStartXZ = hitXZ;
                        miningCtrl.LastFeedbackText = "🧱 İç Duvar Başlangıcı kondu — bitiş noktasına tıkla!";
                    }
                    else
                    {
                        _hasManualInteriorStart = false;
                        ActivePlanGraph.AddManualInteriorWall(
                            new NumVec2(_manualInteriorStartXZ.x, _manualInteriorStartXZ.y),
                            p2,
                            _activeStoryIndex,
                            hasDoor: true);
                        ApplyParametricPlanToWorldNodes(rigidTimberBridge, worldChunks);
                        miningCtrl.LastFeedbackText = "🧱 İç bölme duvarı + kapı plana eklendi!";
                    }
                    return true;
                }

                // 3) Kose tutamaci yakalama (<= 0.85m)
                NumVec2 clickN = new NumVec2(hitXZ.x, hitXZ.y);
                int hitVert = -1;
                float bestVDist = 0.85f;
                for (int i = 0; i < ActivePlanGraph.Vertices.Count; i++)
                {
                    float d = NumVec2.Distance(clickN, ActivePlanGraph.Vertices[i].Position);
                    if (d < bestVDist)
                    {
                        bestVDist = d;
                        hitVert = i;
                    }
                }
                if (hitVert >= 0)
                {
                    _draggingVertexIndex = hitVert;
                    _draggingEdgeIndex = -1;
                    _dragLastGroundXZ = hitXZ;
                    return true;
                }

                // 4) Dis duvar kenari yakalama (<= 0.70m) -> Secili Duvar Mini Kutusu ac + surukleme baslat!
                int hitEdge = -1;
                float bestEDist = 0.70f;
                for (int e = 0; e < ActivePlanGraph.ExteriorEdges.Count; e++)
                {
                    var edge = ActivePlanGraph.ExteriorEdges[e];
                    NumVec2 a = ActivePlanGraph.Vertices[edge.VertexA].Position;
                    NumVec2 b = ActivePlanGraph.Vertices[edge.VertexB].Position;
                    float d = HousePlanGraph.DistancePointToSegment(clickN, a, b);
                    if (d < bestEDist)
                    {
                        bestEDist = d;
                        hitEdge = e;
                    }
                }
                if (hitEdge >= 0)
                {
                    _selectedWallEdgeIndex = hitEdge;
                    _draggingEdgeIndex = hitEdge;
                    _draggingVertexIndex = -1;
                    _dragLastGroundXZ = hitXZ;
                    ApplyLayeredNodeVisibility();
                    return true;
                }

                _selectedWallEdgeIndex = -1;
                ApplyLayeredNodeVisibility();
                return true;
            }

            if (Input.GetMouseButton(0) && (_draggingVertexIndex >= 0 || _draggingEdgeIndex >= 0))
            {
                Vector2 deltaXZ = hitXZ - _dragLastGroundXZ;
                if (deltaXZ.sqrMagnitude >= 0.025f)
                {
                    _dragLastGroundXZ = hitXZ;
                    bool changed = false;
                    if (_draggingVertexIndex >= 0)
                    {
                        changed = ActivePlanGraph.MoveVertex(_draggingVertexIndex, new NumVec2(hitXZ.x, hitXZ.y), ctrlHeld);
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
                            changed = ActivePlanGraph.DragWallEdgeNormal(_draggingEdgeIndex, normalDelta, ctrlHeld);
                        }
                    }

                    if (changed)
                    {
                        ApplyParametricPlanToWorldNodes(rigidTimberBridge, worldChunks);
                    }
                }
                return true;
            }

            if (Input.GetMouseButtonUp(0))
            {
                _draggingVertexIndex = -1;
                _draggingEdgeIndex = -1;
            }

            return true;
        }

        private void DrawParametricArchitectHud()
        {
            IsPointerOverPlannerUi = false;
            Vector2 guiMouse = Event.current != null
                ? Event.current.mousePosition
                : new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y);

            // 1. Insaat sirasinda (Plan Modu kapaliyken): Kompakt 4-Asama Katman Cubugu
            if (!IsDrawingModeActive)
            {
                if (_nodes.Count == 0) return;
                Rect stageBar = new Rect(Screen.width - 471f, 274f, 455f, 32f);
                if (stageBar.Contains(guiMouse)) IsPointerOverPlannerUi = true;
                GUI.Box(stageBar, string.Empty);

                float bx = stageBar.x + 6f;
                float by = stageBar.y + 5f;
                string[] labels = { "Oto", "1:Direk", "2:Duvar", "3:Döş", "4:Çatı", "Tümü" };
                for (int m = 0; m < labels.Length; m++)
                {
                    string lbl = m == 0 ? $"Oto(A{_currentActiveStage})" : labels[m];
                    bool active = _layerDisplayMode == m;
                    GUI.backgroundColor = active ? new Color(0.25f, 0.85f, 0.45f) : Color.white;
                    if (GUI.Button(new Rect(bx, by, 71f, 22f), lbl))
                    {
                        _layerDisplayMode = m;
                        ApplyLayeredNodeVisibility();
                    }
                    bx += 74f;
                }
                GUI.backgroundColor = Color.white;
                return;
            }

            // 2. [N] Mimar Modundayken: Sol Mimar Seridi (K-2)
            Rect leftPanel = new Rect(14f, 152f, 278f, 468f);
            if (leftPanel.Contains(guiMouse)) IsPointerOverPlannerUi = true;
            GUI.Box(leftPanel, "🏛️ MİMAR PLANLAYICI [N]");

            float px = leftPanel.x + 10f;
            float py = leftPanel.y + 28f;
            float bw = leftPanel.width - 20f;

            GUI.Label(new Rect(px, py, bw, 20f), "1. Yapı Ekolü (Template-First):");
            py += 20f;
            GUI.backgroundColor = new Color(0.28f, 0.85f, 0.46f);
            GUI.Button(new Rect(px, py, bw, 24f), "✅ Sütunlu Kütük Ev (Aktif Ekol 1)");
            GUI.backgroundColor = Color.white;
            py += 26f;
            GUI.Label(new Rect(px, py, bw, 18f), "Sıradaki: Yığma Kütük / Taş / Betonarme");
            py += 22f;

            // Ayak izi sekilleri (4/5/6/Uz.6/8/L)
            GUI.Label(new Rect(px, py, bw, 20f), "2. Ayak İzi Şekli (Çokgen):");
            py += 20f;
            FootprintPreset[] presets =
            {
                FootprintPreset.Rectangle4, FootprintPreset.Pentagon5, FootprintPreset.Hexagon6,
                FootprintPreset.ElongatedHexagon6, FootprintPreset.Octagon8, FootprintPreset.LShape
            };
            string[] presetNames = { "4-Gen", "5-Gen", "6-Gen", "Uz.6-Gen", "8-Gen", "L-Tipi" };
            for (int i = 0; i < presets.Length; i++)
            {
                int col = i % 3;
                int row = i / 3;
                Rect r = new Rect(px + col * 86f, py + row * 24f, 82f, 22f);
                GUI.backgroundColor = _selectedFootprint == presets[i] ? new Color(0.28f, 0.85f, 0.46f) : Color.white;
                if (GUI.Button(r, presetNames[i]))
                {
                    _selectedFootprint = presets[i];
                    Vector3 center = ActivePlanGraph.Vertices.Count >= 3
                        ? new Vector3(ActivePlanGraph.CentroidXZ.X, ActivePlanGraph.BaseGroundY, ActivePlanGraph.CentroidXZ.Y)
                        : Vector3.zero;
                    if (_cachedBridgeForUi != null && ActivePlanGraph.Vertices.Count >= 3)
                    {
                        SetParametricPresetAndPlace(_selectedFootprint, center, _manualYawDeg, _cachedBridgeForUi, _cachedChunksForUi);
                    }
                    else
                    {
                        _needPendingArchitectRebuild = true;
                    }
                }
            }
            GUI.backgroundColor = Color.white;
            py += 54f;

            // Kat sayisi (1..4) & Cati tipi
            GUI.Label(new Rect(px, py, 95f, 22f), $"3. Kat ({_selectedStoryCount}):");
            for (int st = 1; st <= 4; st++)
            {
                GUI.backgroundColor = _selectedStoryCount == st ? new Color(0.28f, 0.85f, 0.46f) : Color.white;
                if (GUI.Button(new Rect(px + 96f + (st - 1) * 40f, py, 36f, 22f), st.ToString()))
                {
                    _selectedStoryCount = st;
                    ActivePlanGraph.SetStoryCount(st);
                    _activeStoryIndex = Math.Min(_activeStoryIndex, st - 1);
                    if (_cachedBridgeForUi != null) ApplyParametricPlanToWorldNodes(_cachedBridgeForUi, _cachedChunksForUi);
                }
            }
            GUI.backgroundColor = Color.white;
            py += 26f;

            GUI.Label(new Rect(px, py, bw, 20f), "4. Çatı Tipi:");
            py += 20f;
            RoofStylePreset[] roofs = { RoofStylePreset.Gable, RoofStylePreset.Hip, RoofStylePreset.Shed, RoofStylePreset.FlatTerrace };
            string[] roofNames = { "Beşik", "Kırma", "TekEğim", "Düz" };
            for (int i = 0; i < roofs.Length; i++)
            {
                GUI.backgroundColor = _selectedRoofStyle == roofs[i] ? new Color(0.28f, 0.85f, 0.46f) : Color.white;
                if (GUI.Button(new Rect(px + i * 64f, py, 61f, 22f), roofNames[i]))
                {
                    _selectedRoofStyle = roofs[i];
                    ActivePlanGraph.SetRoofStyle(roofs[i], 30f);
                    if (_cachedBridgeForUi != null) ApplyParametricPlanToWorldNodes(_cachedBridgeForUi, _cachedChunksForUi);
                }
            }
            GUI.backgroundColor = Color.white;
            py += 28f;

            // Ic Oda Duzeni
            GUI.Label(new Rect(px, py, bw, 20f), "5. İç Oda Düzeni:");
            py += 20f;
            InteriorLayoutPreset[] rooms =
            {
                InteriorLayoutPreset.EmptyOpenHall,
                InteriorLayoutPreset.CenterCorridorRooms,
                InteriorLayoutPreset.LHallAndBedrooms,
                InteriorLayoutPreset.WorkshopAndLiving,
                InteriorLayoutPreset.ManualInteriorWalls
            };
            string[] roomNames = { "Boş Salon", "Merkez Koridor", "L-Salon+Oda", "Atölye+Yaşam", "Elle İç Duvar" };
            for (int i = 0; i < rooms.Length; i++)
            {
                int col = i % 2;
                int row = i / 2;
                Rect r = new Rect(px + col * 130f, py + row * 24f, 126f, 22f);
                GUI.backgroundColor = _selectedInteriorLayout == rooms[i] ? new Color(0.28f, 0.85f, 0.46f) : Color.white;
                if (GUI.Button(r, roomNames[i]))
                {
                    _selectedInteriorLayout = rooms[i];
                    _hasManualInteriorStart = false;
                    ActivePlanGraph.SetInteriorLayout(rooms[i]);
                    if (_cachedBridgeForUi != null) ApplyParametricPlanToWorldNodes(_cachedBridgeForUi, _cachedChunksForUi);
                }
            }
            GUI.backgroundColor = Color.white;
            py += 76f;

            // K-1 & K-4 Butonlari
            GUI.backgroundColor = _enableFloorCutaway ? new Color(0.35f, 0.78f, 0.95f) : Color.white;
            if (GUI.Button(new Rect(px, py, 126f, 24f), _enableFloorCutaway ? "✂️ Kat Kesiti: AÇIK" : "✂️ Kat Kesiti: KAPALI"))
            {
                _enableFloorCutaway = !_enableFloorCutaway;
                ApplyLayeredNodeVisibility();
            }
            GUI.backgroundColor = Color.white;
            if (GUI.Button(new Rect(px + 130f, py, 126f, 24f), "👁️ [F5] FPS Bakış"))
            {
                // ArchitectSiteCameraController Update icinde [F5] ile tetiklenir; bilgilendirme ipucu
                LastHudHint = "👁️ FPS önizleme için [F5] tuşuna basın (tekrar [F5] kuşbakışına döner).";
            }
            py += 28f;

            if (GUI.Button(new Rect(px, py, bw, 24f), "🧱 Bitmiş Dış Duvarları Tara (İç Oda Ekle)"))
            {
                if (_cachedBridgeForUi != null)
                {
                    int segs = _cachedBridgeForUi.CollectBuiltWallSegmentsNear(
                        new Vector3(ActivePlanGraph.CentroidXZ.X, ActivePlanGraph.BaseGroundY, ActivePlanGraph.CentroidXZ.Y),
                        18f,
                        _builtWallsScratch);
                    _numBuiltWallsScratch.Clear();
                    for (int s = 0; s < segs; s++)
                    {
                        var seg = _builtWallsScratch[s];
                        _numBuiltWallsScratch.Add(new BuiltWallSegment(
                            new NumVec2(seg.a.x, seg.a.z),
                            new NumVec2(seg.b.x, seg.b.z),
                            seg.baseY,
                            seg.topY));
                    }
                    if (ActivePlanGraph.ImportBuiltBoundary(_numBuiltWallsScratch, _builtWallsScratch.Count > 0 ? _builtWallsScratch[0].baseY : 96f))
                    {
                        ApplyParametricPlanToWorldNodes(_cachedBridgeForUi, _cachedChunksForUi);
                    }
                }
            }
            py += 28f;

            if (GUI.Button(new Rect(px, py, bw, 24f), "➕ Yan Oda / Kanat Ekle & Birleştir"))
            {
                if (_cachedBridgeForUi != null && ActivePlanGraph.Vertices.Count >= 3)
                {
                    var wing = new HousePlanGraph();
                    NumVec2 wingOrigin = ActivePlanGraph.CentroidXZ + new NumVec2(
                        (ActivePlanGraph.BoundsMaxXZ.X - ActivePlanGraph.BoundsMinXZ.X) * 0.5f + 1.85f,
                        0f);
                    wing.CreateFromPreset(wingOrigin, new NumVec2(4.0f, 4.0f), 0f, FootprintPreset.Rectangle4, ActivePlanGraph.BaseGroundY);
                    if (ActivePlanGraph.TrySnapAndMergeWing(wing, 0.75f, openConnectingDoor: true))
                    {
                        ApplyParametricPlanToWorldNodes(_cachedBridgeForUi, _cachedChunksForUi);
                    }
                }
            }
            py += 28f;

            if (GUI.Button(new Rect(px, py, 126f, 24f), "✅ İnşaya Başla [N]"))
            {
                ExitDrawingMode();
            }
            GUI.backgroundColor = new Color(0.95f, 0.42f, 0.36f);
            if (GUI.Button(new Rect(px + 130f, py, 126f, 24f), "🗑️ Planı Temizle"))
            {
                ClearAllNodes(keepUndoHistory: false);
            }
            GUI.backgroundColor = Color.white;

            // 3. Secili Duvar Mini Kutusu (K-3)
            if (_selectedWallEdgeIndex >= 0 && _selectedWallEdgeIndex < ActivePlanGraph.ExteriorEdges.Count)
            {
                var edge = ActivePlanGraph.ExteriorEdges[_selectedWallEdgeIndex];
                NumVec2 a = ActivePlanGraph.Vertices[edge.VertexA].Position;
                NumVec2 b = ActivePlanGraph.Vertices[edge.VertexB].Position;
                float edgeLen = NumVec2.Distance(a, b);

                Rect miniBox = new Rect(leftPanel.x, leftPanel.y + leftPanel.height + 10f, 278f, 118f);
                if (miniBox.Contains(guiMouse)) IsPointerOverPlannerUi = true;
                GUI.Box(miniBox, $"📏 Seçili Duvar #{_selectedWallEdgeIndex + 1} ({edgeLen:F1} m)");

                float mx = miniBox.x + 10f;
                float my = miniBox.y + 26f;
                if (GUI.Button(new Rect(mx, my, 124f, 24f), "➖ Boy -0.5m"))
                {
                    if (ActivePlanGraph.SetWallEdgeLength(_selectedWallEdgeIndex, edgeLen - 0.5f) && _cachedBridgeForUi != null)
                        ApplyParametricPlanToWorldNodes(_cachedBridgeForUi, _cachedChunksForUi);
                }
                if (GUI.Button(new Rect(mx + 132f, my, 124f, 24f), "➕ Boy +0.5m"))
                {
                    if (ActivePlanGraph.SetWallEdgeLength(_selectedWallEdgeIndex, edgeLen + 0.5f) && _cachedBridgeForUi != null)
                        ApplyParametricPlanToWorldNodes(_cachedBridgeForUi, _cachedChunksForUi);
                }
                my += 28f;

                if (GUI.Button(new Rect(mx, my, 124f, 24f), edge.HasDoor ? "🚪 Kapı: AÇIK" : "🚪 Kapı: KAPALI"))
                {
                    ActivePlanGraph.SetWallEdgeOpenings(_selectedWallEdgeIndex, !edge.HasDoor, edge.WindowCount, edge.IsGableEnd);
                    if (_cachedBridgeForUi != null) ApplyParametricPlanToWorldNodes(_cachedBridgeForUi, _cachedChunksForUi);
                }
                if (GUI.Button(new Rect(mx + 132f, my, 124f, 24f), $"🪟 Pencere: {edge.WindowCount}"))
                {
                    int nextW = (edge.WindowCount + 1) % 3;
                    ActivePlanGraph.SetWallEdgeOpenings(_selectedWallEdgeIndex, edge.HasDoor, nextW, edge.IsGableEnd);
                    if (_cachedBridgeForUi != null) ApplyParametricPlanToWorldNodes(_cachedBridgeForUi, _cachedChunksForUi);
                }
                my += 28f;

                if (GUI.Button(new Rect(mx, my, bw, 24f), edge.IsGableEnd ? "⛺ Çatı Kenarı: KALKAN" : "⛺ Çatı Kenarı: EĞİMLİ SAÇAK"))
                {
                    ActivePlanGraph.SetWallEdgeOpenings(_selectedWallEdgeIndex, edge.HasDoor, edge.WindowCount, !edge.IsGableEnd);
                    if (_cachedBridgeForUi != null) ApplyParametricPlanToWorldNodes(_cachedBridgeForUi, _cachedChunksForUi);
                }
            }
        }
    }
}
#endif
