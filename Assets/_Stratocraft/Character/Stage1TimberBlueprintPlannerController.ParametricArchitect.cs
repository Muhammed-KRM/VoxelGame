#if UNITY_5_3_OR_NEWER
#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using Stratocraft.Core.Construction;
using Stratocraft.Core.Constants;
using Stratocraft.Physics.RigidTimber;
using Stratocraft.Voxel.Data;
using UnityEngine;
using Debug = UnityEngine.Debug;
using Input = Stratocraft.Character.StratocraftDualInput;
using NumVec2 = System.Numerics.Vector2;
using NumVec3 = System.Numerics.Vector3;
using NumQuat = System.Numerics.Quaternion;

namespace Stratocraft.Character
{
    public enum ModularPlannerTool : byte
    {
        RoomDrag = 0,       // [1] Oda Surukle (Varsayilan)
        WallLine = 1,       // [2] Duvar Ciz (90 deg + Shift 45 deg dis kose pahi)
        OpeningOrStair = 2, // [3] Aciklik/Kapi (Duvar acikligi dongusu + cok katli 13-basamak merdiven)
        StarterPreset = 3,  // [4] Hazir Baslangic (4 sablon -> %100 duzenlenebilir)
        Eraser = 4          // Silgi (Alt+Tik / Delete / Kisa Sag Tik / Ust Bar)
    }

    public sealed partial class Stage1TimberBlueprintPlannerController
    {
        private const float GridJiggleHysteresisM = 0.25f;

        // Geriye donuk uyumluluk (eski dis referanslar varsa kirilmasin)
        public HousePlanGraph ActivePlanGraph { get; } = new();

        // Faz R2/R3/R4 Kanonik Moduler Planlayici, Cati Cozucu & Reaktif CSR DAG (on-tahsisli, 0-GC)
        public ModularBuildingPlanGraph ModularPlanGraph { get; } = new();
        public BlueprintDependencyDag DependencyDag { get; } = new(2048, 4096);

        private readonly PostAndFillLogCabinEmitter _postAndFillEmitter = new();
        private readonly NotchedLogCabinEmitter _notchedLogEmitter = new();
        private readonly MasonryPlanEmitter _masonryEmitter = new();
        private readonly ReinforcedConcretePlanEmitter _reinforcedConcreteEmitter = new();
        private readonly ModularRoofFramingSolver _modularRoofSolver = new();

        private IBuildingSchoolPlanEmitter GetActiveSchoolEmitter()
        {
            return ModularPlanGraph.School switch
            {
                BuildingSchoolPlanKind.LogCabinNotched => _notchedLogEmitter,
                BuildingSchoolPlanKind.StoneMasonry => _masonryEmitter,
                BuildingSchoolPlanKind.ReinforcedConcrete => _reinforcedConcreteEmitter,
                _ => _postAndFillEmitter
            };
        }
        private readonly ModularRoofFramingResult _modularRoofResult = new();

        private readonly List<PlanElementEmit> _emittedElements = new(1024);
        private readonly List<PlanCoverageZoneSpec> _emittedCoverageZones = new(32);
        private readonly List<PlanOpeningEmit> _emittedOpenings = new(32);
        private readonly List<PlannerMacroVolume> _macroVolumes = new(1024);
        private readonly List<StructuredPlanEmit> _dagEmits = new(1024);
        private readonly List<DagEdgePair> _dagEdges = new(2048);

        private StructuredPlanEmit[] _dagEmitsArray = new StructuredPlanEmit[1024];
        private DagEdgePair[] _dagEdgesArray = new DagEdgePair[2048];
        private NumVec3[] _builtPositionsScratch = new NumVec3[256];
        private readonly byte[] _storyExtrudeVisited = new byte[ModularBuildingPlanGraph.GridDim * ModularBuildingPlanGraph.GridDim];

        private ModularPlannerTool _activeModularTool = ModularPlannerTool.RoomDrag;
        private StarterPresetKind _selectedStarterPreset = StarterPresetKind.LManor2Story;
        private RoofStylePreset _selectedRoofStyle = RoofStylePreset.Gable;
        private string _lastPresetLogName = "Custom";
        private float _plannerYawDeg;
        private byte _stairwellDirection4;
        private ModularStairKind _selectedStairKind = ModularStairKind.Staircase13Step;

        // V Rising otomatik ust-kat kesiti: ActiveStory < StoryCount - 1 iken ust katlar %5 siluet
        private bool _autoStoryCutaway = true;

        // Izgara imlec ve histerezis durumu (0.25m jiggle korumasi)
        private bool _hasHoverGround;
        private Vector3 _lastHoverGroundPos;
        private NumVec2 _lastHoverLocalXZ;
        private bool _hasSnappedCell;
        private CellCoord _lastSnappedCell;
        private bool _hasSnappedVertex;
        private CellCoord _lastSnappedVertex;

        private int _hoveredWallBayId = -1;
        private int _selectedWallBayId = -1;
        private int _selectedWallEdgeIndex = -1;

        // [1] Oda Surukle durumu
        private bool _isRoomDragging;
        private Vector2 _roomDragStartWorldXZ;
        private CellCoord _roomDragStartCell;
        private CellCoord _roomDragCurrentCell;
        private float _roomDragSpanXM;
        private float _roomDragSpanZM;

        // [2] Duvar Ciz durumu
        private bool _isWallLineDragging;
        private CellCoord _wallLineStartVert;
        private CellCoord _wallLineEndVert;
        private float _wallLinePreviewLenM;

        // Duvar Bolmesi Izgara Adimli Boyutlandirma (+Ctrl Orantili Olcekleme)
        private bool _isWallResizeDragging;
        private int _resizeWallBayId = -1;
        private NumVec2 _resizeNormalLocal;
        private NumVec2 _resizeAnchorLocalXZ;
        private bool _resizeStartWithCtrl;
        private int _resizeAppliedSteps;
        private float _resizeStartSpanX;
        private float _resizeStartSpanZ;

        private Stage1RigidTimberBridge? _cachedBridgeForUi;
        private Dictionary<(int cx, int cz), uint[]>? _cachedChunksForUi;
        private Stage1MatterCrystalAndMiningController? _cachedMiningCtrlForUi;

        // 0-GC UI Rect & PlayTest Koordinat Kaydi
        private readonly Rect[] _activePlannerUiRects = new Rect[10];
        private int _activePlannerUiRectCount;
        private bool _uiRectsDirty = true;
        private bool _handleRectsDirty = true;
        private int _lastLoggedUiScreenW;
        private int _lastLoggedUiScreenH;
        private int _lastLoggedUiSignature = int.MinValue;
        private float _nextHandleRectLogAllowedTime;

        private readonly StringBuilder _uiSb = new(256);
        private readonly StringBuilder _rectLogSb = new(1024);
        private readonly GUIContent _summaryContent = new();
        private readonly GUIContent _tooltipContent = new();
        private readonly GUIContent _roofStyleBtnContent = new();
        private readonly GUIContent _validationBannerContent = new();
        private readonly GUIContent _crosshairTargetContent = new();

        private int _lastSummaryHash = int.MinValue;
        private int _lastTooltipHash = int.MinValue;
        private int _lastRoofBtnStyle = -1;
        private int _lastValidationBannerHash = int.MinValue;
        private int _lastCrosshairLabelHash = int.MinValue;

        private GUIStyle? _barBgStyle;
        private GUIStyle? _btnNormalStyle;
        private GUIStyle? _btnDangerStyle;
        private GUIStyle? _btnConfirmStyle;
        private GUIStyle? _stripLabelStyle;
        private GUIStyle? _summaryLabelStyle;
        private GUIStyle? _tooltipBoxStyle;

        // 0-GC on-tahsisli statik GUIContent'ler
        private static readonly GUIContent ContentToolRoom = new("[1] Oda Sürükle");
        private static readonly GUIContent ContentToolWall = new("[2] Duvar Çiz");
        private static readonly GUIContent ContentToolOpen = new("[3] Açıklık/Kapı");
        private static readonly GUIContent ContentToolPreset = new("[4] Hazır Başlangıç");
        private static readonly GUIContent ContentToolEraser = new("Silgi");
        private static readonly GUIContent ContentUndo = new("Geri Al");
        private static readonly GUIContent ContentRedo = new("İleri Al");
        private static readonly GUIContent ContentFpsEnter = new("[F5] FPS Bakış");
        private static readonly GUIContent ContentFpsReturn = new("[F5] Kuşbakışı");
        private static readonly GUIContent ContentClear = new("Temizle");
        private static readonly GUIContent ContentConfirm = new("İnşaya Başla [N]");
        private static readonly GUIContent ContentStoryCountLbl = new("Kat Sayısı:");
        private static readonly GUIContent ContentStoryShrink = new("-");
        private static readonly GUIContent ContentStoryGrow = new("+");
        private static readonly GUIContent ContentViewStoryLbl = new("Görünüm:");
        private static readonly GUIContent ContentCutawayAuto = new("Kesit: Oto");
        private static readonly GUIContent ContentCutawayFull = new("Kesit: Tam");
        private static readonly GUIContent ContentRotate = new("Döndür [R]");

        private static readonly GUIContent[] StoryBtnContents =
        {
            new("1"), new("2"), new("3"), new("4")
        };

        private static readonly StarterPresetKind[] StarterPresetOrder =
        {
            StarterPresetKind.HunterCabin1Story,
            StarterPresetKind.FamilyHouse2Story,
            StarterPresetKind.LManor2Story,
            StarterPresetKind.TWorkshop2Story
        };

        private static readonly GUIContent[] StarterPresetContents =
        {
            new("Avcı Kulübesi 1-Kat"),
            new("Aile Evi 2-Kat"),
            new("L-Konak 2-Kat"),
            new("T-Atölye 2-Kat")
        };

        private static readonly string[] StarterPresetRectKeys =
        {
            "presetHunterRect",
            "presetFamilyRect",
            "presetLManorRect",
            "presetTWorkshopRect"
        };

        private static readonly RoofStylePreset[] RoofStyleOrder =
        {
            RoofStylePreset.Gable,
            RoofStylePreset.Hip,
            RoofStylePreset.Shed,
            RoofStylePreset.FlatTerrace
        };

        private static readonly GUIContent ContentSchoolLbl = new("Ekol:");
        private static readonly BuildingSchoolPlanKind[] SchoolOrder =
        {
            BuildingSchoolPlanKind.LogPostAndFill,
            BuildingSchoolPlanKind.LogCabinNotched,
            BuildingSchoolPlanKind.StoneMasonry,
            BuildingSchoolPlanKind.ReinforcedConcrete
        };
        private static readonly GUIContent[] SchoolBtnContents =
        {
            new("Sütunlu Kütük"),
            new("Yığma Çantı"),
            new("Taş/Tuğla"),
            new("Betonarme")
        };
        private static readonly GUIContent ContentConcreteVariantBtn = new("Beton / Çelik");
        private static readonly GUIContent ContentSteelVariantBtn = new("Çelik İskelet");
        private static readonly string[] SchoolRectKeys =
        {
            "schoolPostFillRect",
            "schoolNotchedRect",
            "schoolMasonryRect",
            "schoolConcreteRect"
        };

        private static bool IsBuildingSchoolImplemented(BuildingSchoolPlanKind school) =>
            school == BuildingSchoolPlanKind.LogPostAndFill ||
            school == BuildingSchoolPlanKind.LogCabinNotched ||
            school == BuildingSchoolPlanKind.StoneMasonry ||
            school == BuildingSchoolPlanKind.ReinforcedConcrete;

        public bool IsPointerOverPlannerUi { get; private set; }
        public int CurrentActiveBuildStage => DependencyDag.ReadyDigCount > 0 ? 1 : (DependencyDag.ReadyBuildCount > 0 ? 2 : 4);
        public int SelectedWallEdgeIndex => _selectedWallEdgeIndex;
        public ModularPlannerTool ActiveModularTool => _activeModularTool;
        public bool IsUpperStoryCutawayActive =>
            _autoStoryCutaway &&
            ModularPlanGraph.StoryCount > 1 &&
            _activeStoryIndex < ModularPlanGraph.StoryCount - 1;

        private bool IsAnyModularDragActive => _isRoomDragging || _isWallLineDragging || _isWallResizeDragging;

        /// <summary>
        /// 0-GC gercek dunya voksel + mesh arazi ornekleyicisi (ITerrainProbeSource).
        /// ModularBuildingPlanGraph generic TTerrain kisiti uzerinden sifir delegate tahsisi ile cagrilir.
        /// </summary>
        private readonly struct TerrainProbeAdapter : ITerrainProbeSource
        {
            private readonly Dictionary<(int cx, int cz), uint[]>? _worldChunks;
            private readonly float _fallbackGroundY;

            public TerrainProbeAdapter(Dictionary<(int cx, int cz), uint[]>? worldChunks, float fallbackGroundY)
            {
                _worldChunks = worldChunks;
                _fallbackGroundY = fallbackGroundY;
            }

            public TerrainProbeResult Sample(NumVec2 worldXZ)
            {
                float wx = worldXZ.X;
                float wz = worldXZ.Y;
                bool isWater = false;
                bool isSteepCliff = false;
                bool isBlockedObstacle = false;
                float groundY = _fallbackGroundY;
                bool hasVoxelY = false;

                if (_worldChunks != null && _worldChunks.Count > 0)
                {
                    if (TrySampleVoxelColumn(_worldChunks, wx, wz, _fallbackGroundY, out float colY, out bool colWater, out bool colObstacle))
                    {
                        groundY = colY;
                        hasVoxelY = true;
                        isWater = colWater;
                        isBlockedObstacle = colObstacle;

                        if (!isWater && !isBlockedObstacle)
                        {
                            float maxDiff = 0f;
                            if (TrySampleVoxelColumn(_worldChunks, wx + 1.25f, wz, colY, out float yE, out _, out _))
                                maxDiff = Mathf.Max(maxDiff, Mathf.Abs(yE - colY));
                            if (TrySampleVoxelColumn(_worldChunks, wx - 1.25f, wz, colY, out float yW, out _, out _))
                                maxDiff = Mathf.Max(maxDiff, Mathf.Abs(yW - colY));
                            if (TrySampleVoxelColumn(_worldChunks, wx, wz + 1.25f, colY, out float yN, out _, out _))
                                maxDiff = Mathf.Max(maxDiff, Mathf.Abs(yN - colY));
                            if (TrySampleVoxelColumn(_worldChunks, wx, wz - 1.25f, colY, out float yS, out _, out _))
                                maxDiff = Mathf.Max(maxDiff, Mathf.Abs(yS - colY));
                            if (maxDiff >= 2.25f)
                            {
                                isSteepCliff = true;
                            }
                        }
                    }
                }

                if (!isWater && Stage1LogArchCartController.TryRaycastRenderedTerrainY(wx, wz, _fallbackGroundY + 3.0f, out float meshY))
                {
                    if (!hasVoxelY || Mathf.Abs(meshY - groundY) <= 0.35f)
                    {
                        groundY = meshY;
                    }
                }

                return new TerrainProbeResult
                {
                    GroundY = groundY,
                    IsWater = isWater,
                    IsSteepCliff = isSteepCliff,
                    IsBlockedObstacle = isBlockedObstacle
                };
            }

            private static bool TrySampleVoxelColumn(
                Dictionary<(int cx, int cz), uint[]> chunks,
                float wx,
                float wz,
                float refY,
                out float surfaceY,
                out bool isWater,
                out bool isObstacle)
            {
                surfaceY = refY;
                isWater = false;
                isObstacle = false;

                int ix = Mathf.FloorToInt(wx);
                int iz = Mathf.FloorToInt(wz);
                int cx = ix >> 4;
                int cz = iz >> 4;
                if (!chunks.TryGetValue((cx, cz), out uint[]? vox) || vox == null)
                {
                    return false;
                }

                int lx = ix - (cx << 4);
                int lz = iz - (cz << 4);
                int col = (lz << 4) | lx;
                int maxChunkY = (vox.Length >> 8) - 2;
                int scanTop = Mathf.Clamp(Mathf.FloorToInt(refY) + 12, 2, maxChunkY);
                int scanBot = Mathf.Max(1, Mathf.FloorToInt(refY) - 16);

                for (int y = scanTop; y >= scanBot; y--)
                {
                    uint cell = vox[(y << 8) | col];
                    byte mat = VoxelBitUtility.GetMaterialId(cell);
                    if (mat == MaterialIdCatalog.Air) continue;

                    if (mat == MaterialIdCatalog.FiniteWaterSurface ||
                        mat == MaterialIdCatalog.FiniteLavaSurface ||
                        mat == MaterialIdCatalog.FiniteAcidSurface)
                    {
                        isWater = true;
                        surfaceY = y + 0.50f;
                        return true;
                    }

                    if (Stage1LogArchCartController.IsTreeOrVerticalObstacleVoxel(cell))
                    {
                        continue;
                    }

                    if (mat == MaterialIdCatalog.Bedrock ||
                        mat == MaterialIdCatalog.MagmaBlock ||
                        mat == MaterialIdCatalog.Stalagnate ||
                        mat == MaterialIdCatalog.NaturalObsidian)
                    {
                        isObstacle = true;
                    }

                    surfaceY = y + 0.50f;
                    return true;
                }

                return false;
            }
        }

        private void OnEnterIsometricArchitectMode(Vector3 focusWorldPos, float startYawDeg)
        {
            CancelActiveModularDrags();
            _hoveredWallBayId = -1;
            _selectedWallBayId = -1;
            _selectedWallEdgeIndex = -1;
            _hasSnappedCell = false;
            _hasSnappedVertex = false;

            if (ModularPlanGraph.OccupiedCells.Count == 0 && ModularPlanGraph.WallBays.Count == 0)
            {
                _activeModularTool = ModularPlannerTool.RoomDrag;
                _activeStoryIndex = 0;
                _plannerYawDeg = Mathf.Round(startYawDeg / 15f) * 15f;
                ModularPlanGraph.SetOriginAndYaw(new NumVec2(focusWorldPos.x, focusWorldPos.z), _plannerYawDeg * Mathf.Deg2Rad);
                ModularPlanGraph.RoofStyle = _selectedRoofStyle;
                _lastPresetLogName = "Custom";
            }
            else
            {
                _activeStoryIndex = Math.Clamp(_activeStoryIndex, 0, Math.Max(0, ModularPlanGraph.StoryCount - 1));
                _selectedRoofStyle = ModularPlanGraph.RoofStyle;
                _lastRoofBtnStyle = -1;
                _plannerYawDeg = ModularPlanGraph.PrimaryYawRad * Mathf.Rad2Deg;
            }

            _hologramDirty = true;
            _uiRectsDirty = true;
            _handleRectsDirty = true;
            _lastSummaryHash = int.MinValue;
            _lastTooltipHash = int.MinValue;
            _lastValidationBannerHash = int.MinValue;
        }

        private void ResetParametricArchitectState()
        {
            CancelActiveModularDrags();
            ActivePlanGraph.Clear();
            ModularPlanGraph.Clear();
            DependencyDag.Clear();
            _modularRoofResult.Clear();
            _macroVolumes.Clear();
            _emittedElements.Clear();
            _emittedCoverageZones.Clear();
            _emittedOpenings.Clear();
            _dagEmits.Clear();
            _dagEdges.Clear();

            _activeModularTool = ModularPlannerTool.RoomDrag;
            _selectedRoofStyle = RoofStylePreset.Gable;
            _selectedStairKind = ModularStairKind.Staircase13Step;
            _lastRoofBtnStyle = -1;
            _lastPresetLogName = "Custom";
            _hoveredWallBayId = -1;
            _selectedWallBayId = -1;
            _selectedWallEdgeIndex = -1;
            _hasSnappedCell = false;
            _hasSnappedVertex = false;
            _autoStoryCutaway = true;
            _crosshairTargetDagNodeId = -1;
            _crosshairTargetIsToolMatch = false;

            _hologramDirty = true;
            _uiRectsDirty = true;
            _handleRectsDirty = true;
            _lastSummaryHash = int.MinValue;
            _lastTooltipHash = int.MinValue;
            _lastValidationBannerHash = int.MinValue;
            _lastCrosshairLabelHash = int.MinValue;
        }

        private void CancelActiveModularDrags()
        {
            _isRoomDragging = false;
            _isWallLineDragging = false;
            _isWallResizeDragging = false;
            _resizeWallBayId = -1;
            _resizeAppliedSteps = 0;
        }

        // Geriye donuk uyumluluk: eski FootprintPreset cagrilarini yeni moduler baslangic sablonuna yonlendirir
        public void SetParametricPresetAndPlace(
            FootprintPreset preset,
            Vector3 centerWorld,
            float yawDeg,
            Stage1RigidTimberBridge bridge,
            Dictionary<(int cx, int cz), uint[]>? worldChunks)
        {
            StarterPresetKind mapped = preset switch
            {
                FootprintPreset.LShape => StarterPresetKind.LManor2Story,
                FootprintPreset.Rectangle4 => StarterPresetKind.FamilyHouse2Story,
                _ => StarterPresetKind.HunterCabin1Story
            };
            StampModularStarterPreset(mapped, centerWorld, yawDeg, bridge, worldChunks);
        }

        public void StampModularStarterPreset(
            StarterPresetKind preset,
            Vector3 centerWorld,
            float yawDeg,
            Stage1RigidTimberBridge? bridge,
            Dictionary<(int cx, int cz), uint[]>? worldChunks)
        {
            _selectedStarterPreset = preset;
            _lastPresetLogName = preset.ToString();
            _plannerYawDeg = yawDeg;

            float refY = SampleGroundY(centerWorld.x, centerWorld.z, centerWorld.y, worldChunks);
            var probe = new TerrainProbeAdapter(worldChunks, refY);
            ModularPlanGraph.StampStarterPreset(
                preset,
                new NumVec2(centerWorld.x, centerWorld.z),
                yawDeg * Mathf.Deg2Rad,
                in probe);
            _selectedRoofStyle = ModularPlanGraph.RoofStyle;
            _lastRoofBtnStyle = -1;
            _activeStoryIndex = Math.Max(0, ModularPlanGraph.StoryCount - 1);
            _selectedWallBayId = -1;
            _selectedWallEdgeIndex = -1;
            CancelActiveModularDrags();

            ApplyModularPlanToWorldNodes(bridge, worldChunks);
        }

        public void ApplyParametricPlanToWorldNodes(
            Stage1RigidTimberBridge bridge,
            Dictionary<(int cx, int cz), uint[]>? worldChunks)
        {
            ApplyModularPlanToWorldNodes(bridge, worldChunks);
        }

        public void ApplyModularPlanToWorldNodes(
            Stage1RigidTimberBridge? bridge,
            Dictionary<(int cx, int cz), uint[]>? worldChunks)
        {
            if (bridge != null)
            {
                _cachedBridgeForUi = bridge;
                EnsureSubscribedToBridge(bridge);
            }
            if (worldChunks != null)
            {
                _cachedChunksForUi = worldChunks;
            }

            if (ModularPlanGraph.OccupiedCells.Count == 0 && ModularPlanGraph.WallBays.Count == 0)
            {
                ReleaseAllPlacedNodesToPool();
                ReleaseAllOpeningMarkersToPool();
                _macroVolumes.Clear();
                _dagEmits.Clear();
                _dagEdges.Clear();
                DependencyDag.Clear();
                _modularRoofResult.Clear();
                LastSummary = default;
                LastVisiblePosts = 0;
                LastVisibleWalls = 0;
                LastVisibleRoofs = 0;
                _hologramDirty = true;
                _uiRectsDirty = true;
                _handleRectsDirty = true;
                _lastSummaryHash = int.MinValue;
                _lastValidationBannerHash = int.MinValue;
                return;
            }

            long t0 = Stopwatch.GetTimestamp();
            long gcBefore = GC.GetTotalMemory(false);

            // S-09: Mevcut insa edilmis parcalarin hucrelerini silinmeye karsi kilitle
            LockBuiltRegionsInModularGraphZeroGc();

            // 1) Tek gecisli kanonik parca, makro hacim, cati (0.24m tahtalar) ve CSR DAG kenar uretimi
            _reinforcedConcreteEmitter.IsSteelFrameVariant = ModularPlanGraph.IsSteelFrameVariant;
            GetActiveSchoolEmitter().EmitModular(
                ModularPlanGraph,
                _modularRoofSolver,
                _modularRoofResult,
                _emittedElements,
                _emittedCoverageZones,
                _emittedOpenings,
                _macroVolumes,
                _dagEmits,
                _dagEdges);

            // 2) _nodes listesini havuzdan 0-GC 1:1 doldur (BlueprintNodeIndex == _nodes indeksi!)
            ReleaseAllPlacedNodesToPool();
            ReleaseAllOpeningMarkersToPool();

            int maxBay = 0;
            for (int i = 0; i < _emittedElements.Count; i++)
            {
                PlanElementEmit el = _emittedElements[i];
                BlueprintPieceKind bpKind = MapPlanElementKind(el.Kind);
                PlacedBlueprintNode placed = RentPlacedNode();
                placed.Spec = new BlueprintNodeSpec
                {
                    Id = (uint)(i + 1),
                    Kind = bpKind,
                    Position = el.Position,
                    Rotation = el.Rotation,
                    LengthM = el.LengthM,
                    DiameterM = el.DiameterM,
                    HalfExtents = el.HalfExtents,
                    Species = TimberWoodSpecies.Oak,
                    IsGrounded = el.IsGrounded,
                    PlannedEmbedDepthM = el.IsGrounded ? CanonicalCarpentrySpec.DefaultPostEmbedDepthM : 0f,
                    IsBuilt = false
                };
                placed.Eval = default;
                placed.WallBayId = el.WallBayId;
                placed.SlotRoleHash32 = 0u;
                placed.BuildStage = el.Stage;
                placed.ElementKind = el.Kind;
                placed.StoryIndex = el.StoryIndex;
                placed.IsPerimeterKeyAnchor = el.Kind is PlanElementKind.Post or PlanElementKind.RidgeOrTieBeam
                    or PlanElementKind.ConcreteColumn or PlanElementKind.SteelHColumn or PlanElementKind.MasonryPier;
                placed.DagNodeId = -1;

                if (el.WallBayId > maxBay) maxBay = el.WallBayId;
                _nodes.Add(placed);
            }
            _nextNodeId = (uint)(_nodes.Count + 1);
            _nextWallBayId = Math.Max(_nextWallBayId, maxBay + 1);

            // 3) 0-GC CSR DAG kurulumu (ReadOnlySpan<StructuredPlanEmit>, ReadOnlySpan<DagEdgePair>)
            int emitCount = _dagEmits.Count;
            if (_dagEmitsArray.Length < emitCount)
            {
                int cap = _dagEmitsArray.Length;
                while (cap < emitCount) cap *= 2;
                _dagEmitsArray = new StructuredPlanEmit[cap];
            }
            for (int i = 0; i < emitCount; i++) _dagEmitsArray[i] = _dagEmits[i];

            int edgeCount = _dagEdges.Count;
            if (_dagEdgesArray.Length < edgeCount)
            {
                int cap = _dagEdgesArray.Length;
                while (cap < edgeCount) cap *= 2;
                _dagEdgesArray = new DagEdgePair[cap];
            }
            for (int i = 0; i < edgeCount; i++) _dagEdgesArray[i] = _dagEdges[i];

            DependencyDag.BuildFromStructuredEmit(
                new ReadOnlySpan<StructuredPlanEmit>(_dagEmitsArray, 0, emitCount),
                new ReadOnlySpan<DagEdgePair>(_dagEdgesArray, 0, edgeCount));

            ReadOnlySpan<BlueprintDagNode> dagNodes = DependencyDag.Nodes;
            for (int d = 0; d < dagNodes.Length; d++)
            {
                int bpIdx = dagNodes[d].BlueprintNodeIndex;
                if ((uint)bpIdx < (uint)_nodes.Count)
                {
                    _nodes[bpIdx].DagNodeId = dagNodes[d].NodeId;
                }
            }

            // 4) Aciklik isaretcilerini havuzdan doldur
            for (int i = 0; i < _emittedOpenings.Count; i++)
            {
                PlanOpeningEmit op = _emittedOpenings[i];
                Vector3 bPos = new Vector3(op.BaseCenter.X, op.BaseCenter.Y, op.BaseCenter.Z);
                Quaternion bRot = new Quaternion(op.Rotation.X, op.Rotation.Y, op.Rotation.Z, op.Rotation.W);
                SpawnPermanentOpeningMarker(op.WallBayId, bPos, bRot, op.SpanM, op.IsWindow);
            }

            // 5) FPS modundaysa gercek dunya parcalarini ve kazilmis cukurlari O(deg) senkronla
            if (!IsDrawingModeActive && bridge != null)
            {
                SyncBuiltNodesFromWorld(bridge);
            }

            // 6) Statik yapisal dogrulama (yalnizca plan degistiginde bir kez calisir)
            TimberBlueprintStructuralAnalyzer.ActivePlanSchoolHint = ModularPlanGraph.School;
            ReanalyzeAllPlacedNodes();
            SyncBuiltArchitectLaddersToSiteRig();

            long gcDelta = Math.Max(0L, GC.GetTotalMemory(false) - gcBefore);
            LastRebuildMs = (Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency;

            int fpsPosts = 0;
            for (int i = 0; i < _emittedElements.Count; i++)
            {
                if (_emittedElements[i].Kind is PlanElementKind.Post or PlanElementKind.ConcreteColumn
                    or PlanElementKind.SteelHColumn or PlanElementKind.MasonryPier)
                {
                    fpsPosts++;
                }
            }

            int macroPosts = 0, macroWalls = 0, macroRoofs = 0;
            for (int i = 0; i < _macroVolumes.Count; i++)
            {
                switch (_macroVolumes[i].Kind)
                {
                    case PlanElementKind.Post:
                    case PlanElementKind.ConcreteColumn:
                    case PlanElementKind.SteelHColumn:
                    case PlanElementKind.MasonryPier:
                        macroPosts++;
                        break;
                    case PlanElementKind.WallLog:
                    case PlanElementKind.MasonryWallBlock:
                        macroWalls++;
                        break;
                    case PlanElementKind.Rafter:
                    case PlanElementKind.RoofSheathing:
                    case PlanElementKind.RidgeOrTieBeam:
                    case PlanElementKind.ConcreteSlabDeck:
                        macroRoofs++;
                        break;
                }
            }
            LastVisiblePosts = macroPosts;
            LastVisibleWalls = macroWalls;
            LastVisibleRoofs = macroRoofs;

            _hologramDirty = true;
            _uiRectsDirty = true;
            _handleRectsDirty = true;
            _lastSummaryHash = int.MinValue;
            _lastValidationBannerHash = int.MinValue;

            // Kontrat loglari (DOK4 §7.1 — 0 Debug.LogError!)
            _rectLogSb.Clear();
            _rectLogSb.Append("[GRID-PLAN-CONTRACT][REBUILD] preset=").Append(_lastPresetLogName)
                .Append(" cells=").Append(ModularPlanGraph.OccupiedCells.Count)
                .Append(" stories=").Append(ModularPlanGraph.StoryCount)
                .Append(" posts=").Append(fpsPosts)
                .Append(" macroPosts=").Append(macroPosts)
                .Append(" wallBays=").Append(ModularPlanGraph.WallBays.Count)
                .Append(" openings=").Append(_emittedOpenings.Count)
                .Append(" stairwells=").Append(ModularPlanGraph.Stairwells.Count)
                .Append(" invalidCells=").Append(ModularPlanGraph.Validation.InvalidTerrainCellCount)
                .Append(" willStand=").Append(LastSummary.WillStand)
                .Append(" collapseCount=").Append(LastSummary.CollapseCount)
                .Append(" rebuildMs=").Append(LastRebuildMs.ToString("F2"))
                .Append(" analyzeMs=").Append(LastAnalyzeMs.ToString("F2"))
                .Append(" gcBytes=").Append(gcDelta);
            Debug.Log(_rectLogSb.ToString());

            _rectLogSb.Clear();
            _rectLogSb.Append("[ROOF-PLANK-CONTRACT][AUDIT] style=").Append(_modularRoofResult.SolvedStyle)
                .Append(" pitchDeg=").Append(_modularRoofResult.PitchDeg.ToString("F1"))
                .Append(" facets=").Append(_modularRoofResult.Facets.Count)
                .Append(" ridges=").Append(_modularRoofResult.Ridges.Count)
                .Append(" valleys=").Append(_modularRoofResult.ValleyRafterCount)
                .Append(" rafters=").Append(_modularRoofResult.Rafters.Count)
                .Append(" planks=").Append(_modularRoofResult.Planks.Count)
                .Append(" plankW=").Append(CanonicalCarpentrySpec.PlankWidthM.ToString("F3"))
                .Append(" plankT=").Append(CanonicalCarpentrySpec.PlankThicknessM.ToString("F3"))
                .Append(" rowPitch=").Append(CanonicalCarpentrySpec.RoofRowPitchM.ToString("F3"))
                .Append(" bayGap=").Append(CanonicalCarpentrySpec.RoofBaySeamGapM.ToString("F3"))
                .Append(" ridgeCaps=").Append(_modularRoofResult.RidgeCaps.Count)
                .Append(" maxOverlapM=").Append(_modularRoofResult.MaxPlankOverlapM.ToString("F4"))
                .Append(" floatingGablePosts=").Append(_modularRoofResult.FloatingGablePostCount)
                .Append(" gableClipCount=").Append(_modularRoofResult.GableClipCount);
            Debug.Log(_rectLogSb.ToString());
        }

        private void LockBuiltRegionsInModularGraphZeroGc()
        {
            int count = 0;
            for (int i = 0; i < _nodes.Count; i++)
            {
                if (!_nodes[i].Spec.IsBuilt) continue;
                if (count >= _builtPositionsScratch.Length)
                {
                    Array.Resize(ref _builtPositionsScratch, _builtPositionsScratch.Length * 2);
                }
                _builtPositionsScratch[count++] = _nodes[i].Spec.Position;
            }
            if (count > 0)
            {
                ModularPlanGraph.LockBuiltRegionsFromNodes(new ReadOnlySpan<NumVec3>(_builtPositionsScratch, 0, count));
            }
        }

        private static BlueprintPieceKind MapPlanElementKind(PlanElementKind kind) => kind switch
        {
            PlanElementKind.Post => BlueprintPieceKind.Post,
            PlanElementKind.MasonryPier => BlueprintPieceKind.Post,
            PlanElementKind.ConcreteColumn => BlueprintPieceKind.Post,
            PlanElementKind.SteelHColumn => BlueprintPieceKind.Post,
            PlanElementKind.WallLog => BlueprintPieceKind.WallLog,
            PlanElementKind.MasonryWallBlock => BlueprintPieceKind.WallLog,
            PlanElementKind.FormworkPanel => BlueprintPieceKind.WallLog,
            PlanElementKind.RebarCage => BlueprintPieceKind.WallLog,
            PlanElementKind.ShoringProp => BlueprintPieceKind.Post,
            PlanElementKind.FloorBeam => BlueprintPieceKind.FloorBeam,
            PlanElementKind.ArchCenteringFrame => BlueprintPieceKind.FloorBeam,
            PlanElementKind.SteelXBrace => BlueprintPieceKind.FloorBeam,
            PlanElementKind.RidgeOrTieBeam => BlueprintPieceKind.RidgeOrTieBeam,
            PlanElementKind.ArchVoussoirStone => BlueprintPieceKind.RidgeOrTieBeam,
            PlanElementKind.ArchKeystone => BlueprintPieceKind.RidgeOrTieBeam,
            PlanElementKind.FloorPlank => BlueprintPieceKind.FloorDeck,
            PlanElementKind.VerticalLadderHatch => BlueprintPieceKind.FloorDeck,
            PlanElementKind.ConcreteFoundationSlab => BlueprintPieceKind.FloorDeck,
            PlanElementKind.ConcreteSlabDeck => BlueprintPieceKind.FloorDeck,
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

        // =========================================================================
        // V RISING + THE RIFTBREAKER IZOMETRIK GIRIS & 4-ARAC ETKILESIMI (FAZ R5)
        // =========================================================================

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
            _cachedMiningCtrlForUi = miningCtrl;
            EnsureSubscribedToBridge(rigidTimberBridge);

            // 1) ESC 3-Asamali Kademeli Iptal (AK-12: ConsumeKeyDown -> ayni karede Pause menusu ASLA acilmaz!)
            if (Input.ConsumeKeyDown(KeyCode.Escape))
            {
                if (IsAnyModularDragActive)
                {
                    CancelActiveModularDrags();
                    _hologramDirty = true;
                    miningCtrl.LastFeedbackText = "Aktif sürükleme iptal edildi.";
                    return true;
                }
                if (_selectedWallBayId > 0)
                {
                    _selectedWallBayId = -1;
                    _selectedWallEdgeIndex = -1;
                    _hologramDirty = true;
                    _uiRectsDirty = true;
                    miningCtrl.LastFeedbackText = "Duvar seçimi temizlendi.";
                    return true;
                }
                ExitDrawingMode(architectCam);
                ApplyLayeredNodeVisibility();
                miningCtrl.LastFeedbackText = ModularPlanGraph.OccupiedCells.Count > 0
                    ? "Planlayıcıdan çıkıldı — taslak plan korundu."
                    : "Planlayıcı kapatıldı.";
                return true;
            }

            // [Q] ile hizli cikis (ConsumeKeyDown)
            if (Input.ConsumeKeyDown(KeyCode.Q))
            {
                ConsumedKeyQThisFrame = true;
                ExitDrawingMode(architectCam);
                ApplyLayeredNodeVisibility();
                return true;
            }

            // [F5] FPS Bakis modunda mimar oturumu acik kalir ama eski WallLine akisina dusmez
            if (architectCam != null && architectCam.IsActive && !architectCam.IsOverheadActive)
            {
                LastHudHint = "[F5] FPS Önizleme — Kuşbakışına dönmek için [F5], inşaya geçmek için [N]";
                return true;
            }

            if (architectCam == null || !architectCam.IsOverheadActive || cam == null)
            {
                return false;
            }

            bool ctrlHeld = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
            bool shiftHeld = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            bool altHeld = Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt);

            // 2) Klavye Kisayollari (tum kenarlar ConsumeKeyDown ile tekil tuketilir)
            if (Input.ConsumeKeyDown(KeyCode.Alpha1))
            {
                SwitchModularTool(ModularPlannerTool.RoomDrag, miningCtrl);
            }
            else if (Input.ConsumeKeyDown(KeyCode.Alpha2))
            {
                SwitchModularTool(ModularPlannerTool.WallLine, miningCtrl);
            }
            else if (Input.ConsumeKeyDown(KeyCode.Alpha3))
            {
                SwitchModularTool(ModularPlannerTool.OpeningOrStair, miningCtrl);
            }
            else if (Input.ConsumeKeyDown(KeyCode.Alpha4))
            {
                SwitchModularTool(ModularPlannerTool.StarterPreset, miningCtrl);
            }

            // Ctrl+Z (Geri Al) / Ctrl+Y (Ileri Al) — 32 adimli 0-GC ModularBuildingPlanGraph yigini
            if (ctrlHeld && Input.ConsumeKeyDown(KeyCode.Z))
            {
                CancelActiveModularDrags();
                if (ModularPlanGraph.TryUndo())
                {
                    _activeStoryIndex = Math.Clamp(_activeStoryIndex, 0, Math.Max(0, ModularPlanGraph.StoryCount - 1));
                    _selectedRoofStyle = ModularPlanGraph.RoofStyle;
                    _lastRoofBtnStyle = -1;
                    ApplyModularPlanToWorldNodes(rigidTimberBridge, worldChunks);
                    miningCtrl.LastFeedbackText = "Son plan adımı geri alındı (Ctrl+Z).";
                }
                else
                {
                    miningCtrl.LastFeedbackText = "Geri alınacak plan adımı yok.";
                }
                return true;
            }
            if (ctrlHeld && Input.ConsumeKeyDown(KeyCode.Y))
            {
                CancelActiveModularDrags();
                if (ModularPlanGraph.TryRedo())
                {
                    _activeStoryIndex = Math.Clamp(_activeStoryIndex, 0, Math.Max(0, ModularPlanGraph.StoryCount - 1));
                    _selectedRoofStyle = ModularPlanGraph.RoofStyle;
                    _lastRoofBtnStyle = -1;
                    ApplyModularPlanToWorldNodes(rigidTimberBridge, worldChunks);
                    miningCtrl.LastFeedbackText = "Plan adımı ileri alındı (Ctrl+Y).";
                }
                else
                {
                    miningCtrl.LastFeedbackText = "İleri alınacak plan adımı yok.";
                }
                return true;
            }

            // PageUp / PageDown: Aktif Kat + V Rising otomatik ust-kat kesiti
            if (Input.ConsumeKeyDown(KeyCode.PageUp))
            {
                int maxIdx = Math.Clamp(Math.Max(0, ModularPlanGraph.StoryCount - 1), 0, ModularBuildingPlanGraph.MaxStories - 1);
                if (_activeStoryIndex < maxIdx)
                {
                    SelectOrExtrudeStory(_activeStoryIndex + 1, rigidTimberBridge, worldChunks, miningCtrl, allowExtrude: false);
                }
            }
            else if (Input.ConsumeKeyDown(KeyCode.PageDown))
            {
                if (_activeStoryIndex > 0)
                {
                    SelectOrExtrudeStory(_activeStoryIndex - 1, rigidTimberBridge, worldChunks, miningCtrl, allowExtrude: false);
                }
            }

            // [R]: Merdiven yonunu 90 deg dondur (Aciklik aracinda) veya ana ekseni 15 deg (Shift+R: 5 deg) dondur
            if (Input.ConsumeKeyDown(KeyCode.R))
            {
                if (_activeModularTool == ModularPlannerTool.OpeningOrStair && ModularPlanGraph.StoryCount >= 2)
                {
                    if (shiftHeld)
                    {
                        _selectedStairKind = _selectedStairKind == ModularStairKind.Staircase13Step
                            ? ModularStairKind.VerticalLadderHatch
                            : ModularStairKind.Staircase13Step;
                    }
                    else
                    {
                        _stairwellDirection4 = (byte)((_stairwellDirection4 + 1) & 3);
                        if (_stairwellDirection4 == 0)
                        {
                            _selectedStairKind = _selectedStairKind == ModularStairKind.Staircase13Step
                                ? ModularStairKind.VerticalLadderHatch
                                : ModularStairKind.Staircase13Step;
                        }
                    }
                    _hologramDirty = true;
                    _lastTooltipHash = int.MinValue;
                    miningCtrl.LastFeedbackText = _selectedStairKind == ModularStairKind.VerticalLadderHatch
                        ? $"1×1 Dik Tırmanma Merdiveni (Sırt Duvarı: {GetDir4Label(_stairwellDirection4)})"
                        : $"13-Basamaklı merdiven yönü: {GetDir4Label(_stairwellDirection4)}";
                }
                else
                {
                    float stepDeg = shiftHeld ? 5f : 15f;
                    _plannerYawDeg = (_plannerYawDeg + stepDeg) % 360f;
                    if (ModularPlanGraph.OccupiedCells.Count == 0 && ModularPlanGraph.WallBays.Count == 0)
                    {
                        ModularPlanGraph.SetOriginAndYaw(ModularPlanGraph.OriginXZ, _plannerYawDeg * Mathf.Deg2Rad);
                    }
                    else
                    {
                        float refY = ModularPlanGraph.BaseGroundY;
                        var probe = new TerrainProbeAdapter(worldChunks, refY);
                        ModularPlanGraph.SetOriginAndYaw(ModularPlanGraph.OriginXZ, _plannerYawDeg * Mathf.Deg2Rad);
                        ModularPlanGraph.RebuildTopologyAndPostsSinglePass(in probe);
                        ApplyModularPlanToWorldNodes(rigidTimberBridge, worldChunks);
                    }
                    _hologramDirty = true;
                    miningCtrl.LastFeedbackText = $"Plan açısı: {_plannerYawDeg:F0}°";
                }
            }

            // UI uzerinde imlec korumasi (aktif surukleme yoksa dunya tikini engelle)
            Vector2 currentGuiMouse = new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y);
            bool overUiNow = IsPointInActivePlannerUiRects(currentGuiMouse);
            IsPointerOverPlannerUi = overUiNow;
            if (!IsAnyModularDragActive && overUiNow)
            {
                if (Input.GetMouseButtonDown(0) || Input.GetMouseButton(0) || Input.GetMouseButtonUp(0) ||
                    Input.GetMouseButtonDown(1) || Input.GetMouseButton(1))
                {
                    ConsumedClickThisFrame = true;
                }
                return true;
            }

            // 3) Yatay calisma duzlemi raycast: y = BaseGroundY + ActiveStory * 2.95m
            float baseGroundY = (ModularPlanGraph.OccupiedCells.Count > 0 || ModularPlanGraph.WallBays.Count > 0)
                ? ModularPlanGraph.BaseGroundY
                : SampleGroundY(architectCam.FocusWorldPos.x, architectCam.FocusWorldPos.z, playerTr.position.y, worldChunks);
            float workPlaneY = baseGroundY + _activeStoryIndex * ModularPlanGraph.StoryHeightM;

            Ray mouseRay = cam.ScreenPointToRay(Input.mousePosition);
            if (Mathf.Abs(mouseRay.direction.y) < 0.02f) return true;
            float hitT = (workPlaneY - mouseRay.origin.y) / mouseRay.direction.y;
            if (hitT < 0.5f || hitT > 120f) return true;

            Vector3 planePt = mouseRay.origin + mouseRay.direction * hitT;
            Vector2 hitXZ = new Vector2(planePt.x, planePt.z);
            NumVec2 hitN = new NumVec2(hitXZ.x, hitXZ.y);
            NumVec2 localXZ = ModularPlanGraph.WorldToLocalXZ(hitN);

            bool cursorMoved = !_hasHoverGround || (_lastHoverGroundPos - planePt).sqrMagnitude > 0.0004f;
            _hasHoverGround = true;
            _lastHoverGroundPos = planePt;
            _lastHoverLocalXZ = localXZ;

            // 1.60m Izgara Kuantizasyonu + 0.25m Jiggle Histerezisi
            CellCoord prevCell = _lastSnappedCell;
            CellCoord prevVert = _lastSnappedVertex;
            CellCoord snappedCell = SnapCellWithHysteresis(localXZ);
            CellCoord snappedVert = SnapGridVertexWithHysteresis(localXZ);

            int prevHoverBay = _hoveredWallBayId;
            _hoveredWallBayId = FindNearestModularWallBayId(hitN, _activeStoryIndex, 0.78f);

            if (prevHoverBay != _hoveredWallBayId ||
                !prevCell.Equals(snappedCell) ||
                !prevVert.Equals(snappedVert) ||
                (cursorMoved && IsAnyModularDragActive))
            {
                _hologramDirty = true;
                _lastTooltipHash = int.MinValue;
            }

            // 4) [Delete] tusu ile silme (S-09 BuiltLocked korumali)
            if (Input.ConsumeKeyDown(KeyCode.Delete))
            {
                int bayToDel = _hoveredWallBayId > 0 ? _hoveredWallBayId : _selectedWallBayId;
                TryEraseAtModularCursor(snappedCell, bayToDel, baseGroundY, rigidTimberBridge, worldChunks, miningCtrl);
                return true;
            }

            // 5) Kisa Sag Tik (ArchitectSiteCameraController.WasShortRightClickThisFrame: < 6 px && < 0.20 s)
            if (architectCam.WasShortRightClickThisFrame)
            {
                ConsumedClickThisFrame = true;
                if (IsAnyModularDragActive)
                {
                    CancelActiveModularDrags();
                    _hologramDirty = true;
                    miningCtrl.LastFeedbackText = "Aktif çizim iptal edildi.";
                    return true;
                }
                if (_selectedWallBayId > 0)
                {
                    _selectedWallBayId = -1;
                    _selectedWallEdgeIndex = -1;
                    _hologramDirty = true;
                    _uiRectsDirty = true;
                    return true;
                }
                TryEraseAtModularCursor(snappedCell, _hoveredWallBayId, baseGroundY, rigidTimberBridge, worldChunks, miningCtrl);
                return true;
            }

            // 6) Sol Tik Baslangici
            if (Input.GetMouseButtonDown(0))
            {
                ConsumedClickThisFrame = true;

                // Alt + Sol Tik veya Silgi araci -> temiz silme
                if (altHeld || _activeModularTool == ModularPlannerTool.Eraser)
                {
                    TryEraseAtModularCursor(snappedCell, _hoveredWallBayId, baseGroundY, rigidTimberBridge, worldChunks, miningCtrl);
                    return true;
                }

                // [4] Hazir Baslangic: tiklanan yere secili sablonu damgala (%100 duzenlenebilir!)
                if (_activeModularTool == ModularPlannerTool.StarterPreset)
                {
                    StampModularStarterPreset(_selectedStarterPreset, planePt, architectCam.YawDeg, rigidTimberBridge, worldChunks);
                    miningCtrl.LastFeedbackText = $"{GetStarterPresetTurkishName(_selectedStarterPreset)} yerleştirildi — [1-3] ile sınırsız düzenleyebilirsin!";
                    return true;
                }

                // [3] Aciklik/Kapi: duvar bolmesi aciklik dongusu veya cok katli 13-basamak merdiven
                if (_activeModularTool == ModularPlannerTool.OpeningOrStair)
                {
                    if (_hoveredWallBayId > 0)
                    {
                        if (ModularPlanGraph.TryCycleWallOpening(_hoveredWallBayId))
                        {
                            _lastPresetLogName = "Custom";
                            ApplyModularPlanToWorldNodes(rigidTimberBridge, worldChunks);
                            if (ModularPlanGraph.TryGetWallBay(_hoveredWallBayId, out ModularWallBay updatedBay))
                            {
                                miningCtrl.LastFeedbackText = $"Duvar #{updatedBay.BayId}: {GetOpeningTurkishLabel(updatedBay.Opening)}";
                            }
                        }
                        else
                        {
                            miningCtrl.LastFeedbackText = "Bu duvarda açıklık değiştirilemez (kilitli veya serbest kenar).";
                        }
                        return true;
                    }

                    if (ModularPlanGraph.StoryCount >= 2 &&
                        _activeStoryIndex < ModularPlanGraph.StoryCount - 1 &&
                        ModularPlanGraph.IsCellOccupied(_activeStoryIndex, snappedCell))
                    {
                        ModularStairKind targetKind = _selectedStairKind;
                        for (int si = 0; si < ModularPlanGraph.Stairwells.Count; si++)
                        {
                            ModularStairwellSpec existing = ModularPlanGraph.Stairwells[si];
                            if (existing.IsValid &&
                                existing.FromStory == _activeStoryIndex &&
                                existing.OriginCell.Equals(snappedCell))
                            {
                                targetKind = existing.StairKind == ModularStairKind.Staircase13Step
                                    ? ModularStairKind.VerticalLadderHatch
                                    : ModularStairKind.Staircase13Step;
                                _selectedStairKind = targetKind;
                                break;
                            }
                        }

                        bool placed = ModularPlanGraph.TryPlaceOrRotateStairwell(_activeStoryIndex, snappedCell, _stairwellDirection4, targetKind);
                        if (!placed && targetKind == ModularStairKind.Staircase13Step)
                        {
                            if (ModularPlanGraph.TryPlaceOrRotateStairwell(_activeStoryIndex, snappedCell, _stairwellDirection4, ModularStairKind.VerticalLadderHatch))
                            {
                                targetKind = ModularStairKind.VerticalLadderHatch;
                                _selectedStairKind = targetKind;
                                placed = true;
                            }
                        }

                        if (placed)
                        {
                            _lastPresetLogName = "Custom";
                            ApplyModularPlanToWorldNodes(rigidTimberBridge, worldChunks);
                            miningCtrl.LastFeedbackText = targetKind == ModularStairKind.VerticalLadderHatch
                                ? $"1×1 Dik Tırmanma Merdiveni + Kapak yerleştirildi ({_activeStoryIndex + 1}. -> {_activeStoryIndex + 2}. Kat, Sırt: {GetDir4Label(_stairwellDirection4)})."
                                : $"13-Basamaklı merdiven yerleştirildi ({_activeStoryIndex + 1}. -> {_activeStoryIndex + 2}. Kat, Yön: {GetDir4Label(_stairwellDirection4)}).";
                        }
                        else
                        {
                            miningCtrl.LastFeedbackText = "Merdiven için geçerli iç zemin gerekir — [R] ile yön/tür değiştir.";
                        }
                        return true;
                    }

                    if (ModularPlanGraph.StoryCount > 1 &&
                        _activeStoryIndex == ModularPlanGraph.StoryCount - 1 &&
                        ModularPlanGraph.IsCellOccupied(_activeStoryIndex, snappedCell))
                    {
                        miningCtrl.LastFeedbackText = "Merdiven eklemek/değiştirmek için [Görünüm: 1..N-1] katını seçin.";
                        return true;
                    }

                    miningCtrl.LastFeedbackText = "Açıklık için bir duvara, merdiven için çok katlı iç zemine tıkla.";
                    return true;
                }

                // [2] Duvar Ciz: Shift+Tik -> 45 deg dis kose pahi | Normal -> 90 deg duvar surukleme
                if (_activeModularTool == ModularPlannerTool.WallLine)
                {
                    if (shiftHeld && ModularPlanGraph.IsCellOccupied(_activeStoryIndex, snappedCell))
                    {
                        if (ModularPlanGraph.TryToggleCornerChamfer45(_activeStoryIndex, snappedCell))
                        {
                            _lastPresetLogName = "Custom";
                            ApplyModularPlanToWorldNodes(rigidTimberBridge, worldChunks);
                            miningCtrl.LastFeedbackText = "45° dış köşe pahı güncellendi (düzlemsel çatı).";
                        }
                        else
                        {
                            miningCtrl.LastFeedbackText = "45° pah yalnızca uygun bir dış köşeye uygulanabilir.";
                        }
                        return true;
                    }

                    EnsurePlanOriginInitializedIfEmpty(planePt, architectCam.YawDeg);
                    localXZ = ModularPlanGraph.WorldToLocalXZ(hitN);
                    snappedVert = SnapGridVertexWithHysteresis(localXZ);
                    _isWallLineDragging = true;
                    _wallLineStartVert = snappedVert;
                    _wallLineEndVert = snappedVert;
                    _wallLinePreviewLenM = 0f;
                    _hologramDirty = true;
                    return true;
                }

                // [1] Oda Surukle (Varsayilan):
                // Mevcut bir dis duvar bolmesinin ortasina tiklandiysa izgara adimli boyutlandirma (+Ctrl orantili) baslat
                if (_hoveredWallBayId > 0 &&
                    ModularPlanGraph.TryGetWallBay(_hoveredWallBayId, out ModularWallBay hitBay) &&
                    hitBay.EdgeKind == ModularEdgeKind.Exterior &&
                    IsNearWallBayCenterHandle(hitN, in hitBay, 0.72f))
                {
                    _selectedWallBayId = hitBay.BayId;
                    _selectedWallEdgeIndex = hitBay.BayId;
                    StartWallResizeDrag(in hitBay, localXZ, ctrlHeld);
                    _hologramDirty = true;
                    _uiRectsDirty = true;
                    return true;
                }

                // Oda dikdortgen surukleme baslangici
                EnsurePlanOriginInitializedIfEmpty(planePt, architectCam.YawDeg);
                localXZ = ModularPlanGraph.WorldToLocalXZ(hitN);
                snappedCell = SnapCellWithHysteresis(localXZ);
                _selectedWallBayId = -1;
                _selectedWallEdgeIndex = -1;
                _isRoomDragging = true;
                _roomDragStartWorldXZ = hitXZ;
                _roomDragStartCell = snappedCell;
                _roomDragCurrentCell = snappedCell;
                UpdateRoomDragPreviewSpan();
                _hologramDirty = true;
                return true;
            }

            // 7) Sol Tik Surukleme Devami
            if (Input.GetMouseButton(0) && IsAnyModularDragActive)
            {
                ConsumedClickThisFrame = true;

                if (_isRoomDragging)
                {
                    if (!snappedCell.Equals(_roomDragCurrentCell))
                    {
                        _roomDragCurrentCell = snappedCell;
                        UpdateRoomDragPreviewSpan();
                        _hologramDirty = true;
                        _lastTooltipHash = int.MinValue;
                    }
                    return true;
                }

                if (_isWallLineDragging)
                {
                    CellCoord orthoEnd = LockWallLineOrthogonal(_wallLineStartVert, snappedVert);
                    if (!orthoEnd.Equals(_wallLineEndVert))
                    {
                        _wallLineEndVert = orthoEnd;
                        int stepCount = Math.Abs(orthoEnd.X - _wallLineStartVert.X) + Math.Abs(orthoEnd.Z - _wallLineStartVert.Z);
                        _wallLinePreviewLenM = stepCount * ModularBuildingPlanGraph.HalfModuleM;
                        _hologramDirty = true;
                        _lastTooltipHash = int.MinValue;
                    }
                    return true;
                }

                if (_isWallResizeDragging && _resizeWallBayId > 0)
                {
                    if (ctrlHeld && !_resizeStartWithCtrl)
                    {
                        // Faz R1: surukleme ortasinda Ctrl basilirsa baslangic olcusunu atomik yenile (0 LogError!)
                        _resizeStartWithCtrl = true;
                        CaptureModularResizeStartBounds();
                    }

                    NumVec2 deltaL = localXZ - _resizeAnchorLocalXZ;
                    float alongNormal = deltaL.X * _resizeNormalLocal.X + deltaL.Y * _resizeNormalLocal.Y;
                    int desiredSteps = Mathf.RoundToInt(alongNormal / ModularBuildingPlanGraph.HalfModuleM);
                    int stepDelta = desiredSteps - _resizeAppliedSteps;
                    if (stepDelta != 0)
                    {
                        var probe = new TerrainProbeAdapter(worldChunks, baseGroundY);
                        bool resized = ModularPlanGraph.TryResizeWallByGridSteps(
                            _resizeWallBayId,
                            stepDelta,
                            uniformScaleAll: ctrlHeld || _resizeStartWithCtrl,
                            in probe);
                        if (resized)
                        {
                            _resizeAppliedSteps = desiredSteps;
                            _lastPresetLogName = "Custom";
                            ApplyModularPlanToWorldNodes(rigidTimberBridge, worldChunks);
                            int trackedBay = FindNearestModularWallBayId(hitN, _activeStoryIndex, 2.5f);
                            if (trackedBay > 0 &&
                                ModularPlanGraph.TryGetWallBay(trackedBay, out ModularWallBay nextBay) &&
                                nextBay.EdgeKind == ModularEdgeKind.Exterior)
                            {
                                _resizeWallBayId = trackedBay;
                                _selectedWallBayId = trackedBay;
                                _selectedWallEdgeIndex = trackedBay;
                            }
                        }
                    }
                    return true;
                }
            }

            // 8) Sol Tik Birakma -> Suruklemeyi Sonuclandir
            if (Input.GetMouseButtonUp(0) && IsAnyModularDragActive)
            {
                ConsumedClickThisFrame = true;

                if (_isRoomDragging)
                {
                    _isRoomDragging = false;
                    float dragDistM = Vector2.Distance(_roomDragStartWorldXZ, hitXZ);
                    if (dragDistM < ModularBuildingPlanGraph.MinDragDistanceM)
                    {
                        // S-01: < 0.80m yanlislikla tiklama temizce yoksayilir
                        _hologramDirty = true;
                        miningCtrl.LastFeedbackText = "Oda çizmek için en az 0.8m sürükle (minimum 3.2m × 3.2m).";
                        return true;
                    }

                    var probe = new TerrainProbeAdapter(worldChunks, baseGroundY);
                    if (ModularPlanGraph.TryAddRoomRectFullHeightToStory(_activeStoryIndex, _roomDragStartCell, _roomDragCurrentCell, in probe))
                    {
                        _lastPresetLogName = "Custom";
                        ApplyModularPlanToWorldNodes(rigidTimberBridge, worldChunks);
                        miningCtrl.LastFeedbackText = $"Oda eklendi ({_roomDragSpanXM:F1}m × {_roomDragSpanZM:F1}m — {_activeStoryIndex + 1}. Kat).";
                    }
                    else
                    {
                        _hologramDirty = true;
                    }
                    return true;
                }

                if (_isWallLineDragging)
                {
                    _isWallLineDragging = false;
                    if (!_wallLineStartVert.Equals(_wallLineEndVert))
                    {
                        var probe = new TerrainProbeAdapter(worldChunks, baseGroundY);
                        if (ModularPlanGraph.TryAddWallLine(_activeStoryIndex, _wallLineStartVert, _wallLineEndVert, in probe))
                        {
                            _lastPresetLogName = "Custom";
                            ApplyModularPlanToWorldNodes(rigidTimberBridge, worldChunks);
                            miningCtrl.LastFeedbackText = $"Duvar eklendi ({_wallLinePreviewLenM:F1}m — {_activeStoryIndex + 1}. Kat).";
                        }
                    }
                    _hologramDirty = true;
                    return true;
                }

                if (_isWallResizeDragging)
                {
                    bool wasCtrl = _resizeStartWithCtrl || ctrlHeld;
                    int steps = _resizeAppliedSteps;
                    _isWallResizeDragging = false;
                    _resizeWallBayId = -1;
                    _resizeAppliedSteps = 0;

                    if (wasCtrl && steps != 0 && _resizeStartSpanX > 0.1f && _resizeStartSpanZ > 0.1f)
                    {
                        float endX = Mathf.Max(0.1f, ModularPlanGraph.LocalBoundsMaxXZ.X - ModularPlanGraph.LocalBoundsMinXZ.X);
                        float endZ = Mathf.Max(0.1f, ModularPlanGraph.LocalBoundsMaxXZ.Y - ModularPlanGraph.LocalBoundsMinXZ.Y);
                        float ratioX = endX / _resizeStartSpanX;
                        float ratioZ = endZ / _resizeStartSpanZ;
                        float aspectDiff = Mathf.Abs(ratioX - ratioZ);
                        Debug.Log(
                            $"[PLANNER-CONTRACT][SCALE] GridUniformScale start=({_resizeStartSpanX:F2}x{_resizeStartSpanZ:F2}) end=({endX:F2}x{endZ:F2}) " +
                            $"ratioX={ratioX:F3} ratioZ={ratioZ:F3} diff={aspectDiff:F4} steps={steps}");
                    }
                    _hologramDirty = true;
                    return true;
                }
            }

            return true;
        }

        private void EnsurePlanOriginInitializedIfEmpty(Vector3 groundPt, float camYawDeg)
        {
            if (ModularPlanGraph.OccupiedCells.Count == 0 && ModularPlanGraph.WallBays.Count == 0)
            {
                _plannerYawDeg = Mathf.Round(camYawDeg / 15f) * 15f;
                ModularPlanGraph.SetOriginAndYaw(new NumVec2(groundPt.x, groundPt.z), _plannerYawDeg * Mathf.Deg2Rad);
                ModularPlanGraph.RoofStyle = _selectedRoofStyle;
            }
        }

        private void SwitchModularTool(ModularPlannerTool tool, Stage1MatterCrystalAndMiningController? miningCtrl)
        {
            CancelActiveModularDrags();
            _activeModularTool = tool;
            _hologramDirty = true;
            _uiRectsDirty = true;
            _lastSummaryHash = int.MinValue;
            _lastTooltipHash = int.MinValue;
            Debug.Log($"[PLANNER-CONTRACT][UI] ToolSwitch tool={tool} story={_activeStoryIndex + 1}");
            if (miningCtrl != null)
            {
                miningCtrl.LastFeedbackText = tool switch
                {
                    ModularPlannerTool.RoomDrag => "[1] Oda Sürükle: Zeminde 1.60m ızgara üzerinde oda sürükle (L/T/U/H/O otomatik birleşir).",
                    ModularPlannerTool.WallLine => "[2] Duvar Çiz: 90° iç bölme/duvar çiz | Shift+Tık: 45° dış köşe pahı.",
                    ModularPlannerTool.OpeningOrStair => "[3] Açıklık/Kapı: Duvara tıklayıp kapı/pencere değiştir | İç zeminde 13-basamak merdiven ([R] döndür).",
                    ModularPlannerTool.StarterPreset => "[4] Hazır Başlangıç: Üstten şablon seç veya zemine tıkla (sonra [1-3] ile düzenle).",
                    _ => "Silgi: Silmek istediğin oda veya duvara tıkla (inşa edilmiş parçalar korunur)."
                };
            }
        }

        private void SelectOrExtrudeStory(
            int targetStoryIndex,
            Stage1RigidTimberBridge? bridge,
            Dictionary<(int cx, int cz), uint[]>? worldChunks,
            Stage1MatterCrystalAndMiningController? miningCtrl,
            bool allowExtrude)
        {
            int maxStoryIdx = allowExtrude
                ? (ModularBuildingPlanGraph.MaxStories - 1)
                : Math.Max(0, ModularPlanGraph.StoryCount - 1);
            int clamped = Math.Clamp(targetStoryIndex, 0, maxStoryIdx);
            CancelActiveModularDrags();

            bool extruded = false;
            if (allowExtrude && clamped > 0 && ModularPlanGraph.GetOccupiedCellCount(clamped) == 0)
            {
                int srcStory = Math.Min(clamped - 1, Math.Max(0, ModularPlanGraph.StoryCount - 1));
                if (ModularPlanGraph.GetOccupiedCellCount(srcStory) > 0)
                {
                    float refY = ModularPlanGraph.BaseGroundY;
                    var probe = new TerrainProbeAdapter(worldChunks, refY);
                    for (int s = ModularPlanGraph.StoryCount; s <= clamped; s++)
                    {
                        extruded |= ExtrudeStoryFromBelow(s - 1, s, in probe);
                    }
                }
            }

            _activeStoryIndex = Math.Clamp(clamped, 0, Math.Max(0, ModularPlanGraph.StoryCount - 1));
            if (extruded)
            {
                _lastPresetLogName = "Custom";
                ApplyModularPlanToWorldNodes(bridge, worldChunks);
            }
            else
            {
                _hologramDirty = true;
                _uiRectsDirty = true;
                _lastSummaryHash = int.MinValue;
            }

            Debug.Log($"[PLANNER-CONTRACT][UI] ActiveStory story={_activeStoryIndex + 1} storyCount={ModularPlanGraph.StoryCount} cutaway={IsUpperStoryCutawayActive}");
            if (miningCtrl != null)
            {
                if (extruded)
                {
                    miningCtrl.LastFeedbackText = $"Kat sayısı {ModularPlanGraph.StoryCount}'e çıkarıldı (Kat {_activeStoryIndex + 1}/{ModularPlanGraph.StoryCount} aktif).";
                }
                else
                {
                    miningCtrl.LastFeedbackText = IsUpperStoryCutawayActive
                        ? $"Kat {_activeStoryIndex + 1}/{ModularPlanGraph.StoryCount} — Üst katlar kesit modunda (engelsiz iç planlama)."
                        : $"Kat {_activeStoryIndex + 1}/{Math.Max(1, ModularPlanGraph.StoryCount)} aktif.";
                }
            }
        }

        private void TryShrinkStoryCountFromUi(
            Stage1RigidTimberBridge? bridge,
            Dictionary<(int cx, int cz), uint[]>? worldChunks,
            Stage1MatterCrystalAndMiningController? miningCtrl)
        {
            bool hasPlan = ModularPlanGraph.OccupiedCells.Count > 0 || ModularPlanGraph.WallBays.Count > 0;
            if (!hasPlan)
            {
                if (miningCtrl != null) miningCtrl.LastFeedbackText = "Önce 1. katta bir oda çizin.";
                return;
            }
            if (ModularPlanGraph.StoryCount <= 1)
            {
                if (miningCtrl != null) miningCtrl.LastFeedbackText = "Bina zaten 1 katlı.";
                return;
            }

            CancelActiveModularDrags();
            LockBuiltRegionsInModularGraphZeroGc();

            int desiredStories = Math.Max(1, ModularPlanGraph.StoryCount - 1);
            var probe = new TerrainProbeAdapter(worldChunks, ModularPlanGraph.BaseGroundY);
            if (ModularPlanGraph.TryShrinkStoryCount(desiredStories, in probe))
            {
                _activeStoryIndex = Mathf.Clamp(_activeStoryIndex, 0, Math.Max(0, ModularPlanGraph.StoryCount - 1));
                _lastPresetLogName = "Custom";
                ApplyModularPlanToWorldNodes(bridge, worldChunks);
                if (miningCtrl != null)
                {
                    miningCtrl.LastFeedbackText = ModularPlanGraph.StoryCount > desiredStories
                        ? $"İnşa edilmiş katlar kilitli — kat sayısı {ModularPlanGraph.StoryCount}'e düşürüldü."
                        : $"Kat sayısı {ModularPlanGraph.StoryCount}'e düşürüldü.";
                }
                Debug.Log($"[PLANNER-CONTRACT][UI] ShrinkStories stories={ModularPlanGraph.StoryCount}");
            }
            else
            {
                if (miningCtrl != null)
                {
                    miningCtrl.LastFeedbackText = "Üst katta inşa edilmiş kilitli parçalar var — önce gerçek ahşap parçaları sök.";
                }
                Debug.Log($"[PLANNER-CONTRACT][UI] ShrinkStories stories={ModularPlanGraph.StoryCount} blocked=BuiltLocked");
            }
        }

        private bool ExtrudeStoryFromBelow(int fromStory, int toStory, in TerrainProbeAdapter probe)
        {
            Array.Clear(_storyExtrudeVisited, 0, _storyExtrudeVisited.Length);
            bool anyAdded = false;
            int gridDim = ModularBuildingPlanGraph.GridDim;
            int ox = ModularPlanGraph.GridOriginX;
            int oz = ModularPlanGraph.GridOriginZ;

            for (int gz = 0; gz < gridDim; gz++)
            {
                for (int gx = 0; gx < gridDim; gx++)
                {
                    int idx = gz * gridDim + gx;
                    if (_storyExtrudeVisited[idx] != 0) continue;
                    if (!ModularPlanGraph.IsCellOccupiedLocalIndex(fromStory, gx, gz)) continue;

                    int maxX = gx;
                    while (maxX + 1 < gridDim &&
                           _storyExtrudeVisited[gz * gridDim + (maxX + 1)] == 0 &&
                           ModularPlanGraph.IsCellOccupiedLocalIndex(fromStory, maxX + 1, gz))
                    {
                        maxX++;
                    }

                    int maxZ = gz;
                    while (maxZ + 1 < gridDim)
                    {
                        bool rowOk = true;
                        for (int x = gx; x <= maxX; x++)
                        {
                            if (_storyExtrudeVisited[(maxZ + 1) * gridDim + x] != 0 ||
                                !ModularPlanGraph.IsCellOccupiedLocalIndex(fromStory, x, maxZ + 1))
                            {
                                rowOk = false;
                                break;
                            }
                        }
                        if (!rowOk) break;
                        maxZ++;
                    }

                    for (int z = gz; z <= maxZ; z++)
                    {
                        for (int x = gx; x <= maxX; x++)
                        {
                            _storyExtrudeVisited[z * gridDim + x] = 1;
                        }
                    }

                    anyAdded |= ModularPlanGraph.TryAddRoomRect(
                        toStory,
                        new CellCoord(gx + ox, gz + oz),
                        new CellCoord(maxX + ox, maxZ + oz),
                        in probe);
                }
            }
            if (anyAdded)
            {
                ModularPlanGraph.AutoEnsureStairwellsForAllStories();
            }
            return anyAdded;
        }

        private void TryEraseAtModularCursor(
            CellCoord cell,
            int optionalWallBayId,
            float baseGroundY,
            Stage1RigidTimberBridge? bridge,
            Dictionary<(int cx, int cz), uint[]>? worldChunks,
            Stage1MatterCrystalAndMiningController? miningCtrl)
        {
            var probe = new TerrainProbeAdapter(worldChunks, baseGroundY);
            bool erased = ModularPlanGraph.TryEraseCellOrEdge(_activeStoryIndex, cell, optionalWallBayId, in probe);
            if (erased)
            {
                _selectedWallBayId = -1;
                _selectedWallEdgeIndex = -1;
                _activeStoryIndex = Math.Clamp(_activeStoryIndex, 0, Math.Max(0, ModularPlanGraph.StoryCount - 1));
                _lastPresetLogName = "Custom";
                ApplyModularPlanToWorldNodes(bridge, worldChunks);
                if (miningCtrl != null) miningCtrl.LastFeedbackText = "Seçili parça plandan silindi.";
            }
            else if (miningCtrl != null && (ModularPlanGraph.GetCellFlags(_activeStoryIndex, cell) & GridCellFlags.BuiltLocked) != 0)
            {
                miningCtrl.LastFeedbackText = "İnşa edilmiş bölge kilitlidir — önce gerçek ahşap parçaları sök.";
            }
        }

        private CellCoord SnapCellWithHysteresis(NumVec2 localXZ)
        {
            const float step = ModularBuildingPlanGraph.HalfModuleM;
            CellCoord raw = new CellCoord(
                (short)MathF.Floor(localXZ.X / step),
                (short)MathF.Floor(localXZ.Y / step));

            if (!_hasSnappedCell)
            {
                _hasSnappedCell = true;
                _lastSnappedCell = raw;
                return raw;
            }

            if (raw.Equals(_lastSnappedCell))
            {
                return _lastSnappedCell;
            }

            float minX = _lastSnappedCell.X * step;
            float maxX = minX + step;
            float minZ = _lastSnappedCell.Z * step;
            float maxZ = minZ + step;

            bool outX = localXZ.X < minX - GridJiggleHysteresisM || localXZ.X > maxX + GridJiggleHysteresisM;
            bool outZ = localXZ.Y < minZ - GridJiggleHysteresisM || localXZ.Y > maxZ + GridJiggleHysteresisM;
            if (outX || outZ)
            {
                _lastSnappedCell = raw;
            }
            return _lastSnappedCell;
        }

        private CellCoord SnapGridVertexWithHysteresis(NumVec2 localXZ)
        {
            const float step = ModularBuildingPlanGraph.HalfModuleM;
            CellCoord raw = new CellCoord(
                (short)MathF.Round(localXZ.X / step),
                (short)MathF.Round(localXZ.Y / step));

            if (!_hasSnappedVertex)
            {
                _hasSnappedVertex = true;
                _lastSnappedVertex = raw;
                return raw;
            }

            if (raw.Equals(_lastSnappedVertex))
            {
                return _lastSnappedVertex;
            }

            float vx = _lastSnappedVertex.X * step;
            float vz = _lastSnappedVertex.Z * step;
            if (MathF.Abs(localXZ.X - vx) > step * 0.5f + GridJiggleHysteresisM ||
                MathF.Abs(localXZ.Y - vz) > step * 0.5f + GridJiggleHysteresisM)
            {
                _lastSnappedVertex = raw;
            }
            return _lastSnappedVertex;
        }

        private static CellCoord LockWallLineOrthogonal(CellCoord startV, CellCoord curV)
        {
            int dx = curV.X - startV.X;
            int dz = curV.Z - startV.Z;
            return Math.Abs(dx) >= Math.Abs(dz)
                ? new CellCoord(curV.X, startV.Z)
                : new CellCoord(startV.X, curV.Z);
        }

        private void UpdateRoomDragPreviewSpan()
        {
            int cellsX = Math.Abs(_roomDragCurrentCell.X - _roomDragStartCell.X) + 1;
            int cellsZ = Math.Abs(_roomDragCurrentCell.Z - _roomDragStartCell.Z) + 1;
            if (ModularPlanGraph.OccupiedCells.Count == 0)
            {
                if (cellsX < 2) cellsX = 2;
                if (cellsZ < 2) cellsZ = 2;
            }
            _roomDragSpanXM = cellsX * ModularBuildingPlanGraph.HalfModuleM;
            _roomDragSpanZM = cellsZ * ModularBuildingPlanGraph.HalfModuleM;
        }

        private int FindNearestModularWallBayId(NumVec2 worldXZ, int storyIndex, float maxRadiusM)
        {
            int bestBayId = -1;
            float bestDist = maxRadiusM;
            for (int i = 0; i < ModularPlanGraph.WallBays.Count; i++)
            {
                ModularWallBay bay = ModularPlanGraph.WallBays[i];
                if (bay.StoryIndex != storyIndex) continue;
                float d = HousePlanGraph.DistancePointToSegment(worldXZ, bay.WorldA, bay.WorldB);
                if (d < bestDist)
                {
                    bestDist = d;
                    bestBayId = bay.BayId;
                }
            }
            return bestBayId;
        }

        private static bool IsNearWallBayCenterHandle(NumVec2 worldXZ, in ModularWallBay bay, float maxDistM)
        {
            NumVec2 mid = (bay.WorldA + bay.WorldB) * 0.5f;
            return NumVec2.Distance(worldXZ, mid) <= maxDistM;
        }

        private void StartWallResizeDrag(in ModularWallBay bay, NumVec2 localCursorXZ, bool ctrlHeld)
        {
            NumVec2 dir = bay.LocalB - bay.LocalA;
            float len = dir.Length();
            if (len < 0.1f) return;

            NumVec2 outward = new NumVec2(dir.Y / len, -dir.X / len);
            NumVec2 centerL = (ModularPlanGraph.LocalBoundsMinXZ + ModularPlanGraph.LocalBoundsMaxXZ) * 0.5f;
            NumVec2 bayMidL = (bay.LocalA + bay.LocalB) * 0.5f;
            if (NumVec2.Dot(bayMidL - centerL, outward) < 0f)
            {
                outward = -outward;
            }

            _isWallResizeDragging = true;
            _resizeWallBayId = bay.BayId;
            _resizeNormalLocal = outward;
            _resizeAnchorLocalXZ = localCursorXZ;
            _resizeStartWithCtrl = ctrlHeld;
            _resizeAppliedSteps = 0;
            CaptureModularResizeStartBounds();
        }

        private void CaptureModularResizeStartBounds()
        {
            _resizeStartSpanX = Mathf.Max(0.1f, ModularPlanGraph.LocalBoundsMaxXZ.X - ModularPlanGraph.LocalBoundsMinXZ.X);
            _resizeStartSpanZ = Mathf.Max(0.1f, ModularPlanGraph.LocalBoundsMaxXZ.Y - ModularPlanGraph.LocalBoundsMinXZ.Y);
        }

        private void EmitPlannerHandleRectsLog(UnityEngine.Camera cam, ArchitectSiteCameraController architectCam)
        {
            _rectLogSb.Clear();
            _rectLogSb.Append("[PLANNER-HANDLE-RECTS] screen=").Append(Screen.width).Append('x').Append(Screen.height);

            Vector3 stampWorld = architectCam.FocusWorldPos;
            Vector3 stampScr = cam.WorldToScreenPoint(stampWorld);
            if (stampScr.z > 0.1f)
            {
                _rectLogSb.Append(" stampPt=(").Append(Mathf.RoundToInt(stampScr.x)).Append(',').Append(Mathf.RoundToInt(stampScr.y)).Append(')');
            }

            float handleY = (ModularPlanGraph.OccupiedCells.Count > 0 ? ModularPlanGraph.BaseGroundY : stampWorld.y)
                            + _activeStoryIndex * ModularPlanGraph.StoryHeightM + 0.25f;

            int loggedPosts = 0;
            for (int i = 0; i < ModularPlanGraph.Posts.Count && loggedPosts < 16; i++)
            {
                ModularPostSpec p = ModularPlanGraph.Posts[i];
                if ((p.Roles & PostRoleFlags.ExteriorCorner) == 0) continue;
                Vector3 sp = cam.WorldToScreenPoint(new Vector3(p.WorldXZ.X, handleY, p.WorldXZ.Y));
                if (sp.z > 0.1f)
                {
                    _rectLogSb.Append(" v").Append(loggedPosts).Append("=(").Append(Mathf.RoundToInt(sp.x)).Append(',').Append(Mathf.RoundToInt(sp.y)).Append(')');
                    loggedPosts++;
                }
            }

            int loggedBays = 0;
            for (int i = 0; i < ModularPlanGraph.WallBays.Count && loggedBays < 16; i++)
            {
                ModularWallBay bay = ModularPlanGraph.WallBays[i];
                if (bay.StoryIndex != _activeStoryIndex || bay.EdgeKind != ModularEdgeKind.Exterior) continue;
                NumVec2 mid = (bay.WorldA + bay.WorldB) * 0.5f;
                Vector3 sp = cam.WorldToScreenPoint(new Vector3(mid.X, handleY, mid.Y));
                if (sp.z > 0.1f)
                {
                    _rectLogSb.Append(" edge").Append(loggedBays).Append("=(").Append(Mathf.RoundToInt(sp.x)).Append(',').Append(Mathf.RoundToInt(sp.y)).Append(')');
                    loggedBays++;
                }
            }

            Debug.Log(_rectLogSb.ToString());
        }

        // =========================================================================
        // 0-GC V RISING / RIFTBREAKER 4-ARAC UST BAR & [PLANNER-UI-RECTS] (FAZ R5)
        // =========================================================================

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
            _tooltipBoxStyle.normal.textColor = Color.white;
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

            // 1) FPS INSA MODU: Eski kati Oto(A1) kilidi YOK! Yalnizca nisangah altinda 0-GC hedef olcu etiketi!
            if (!IsDrawingModeActive)
            {
                DrawFpsCrosshairDagTargetLabel();
                return;
            }

            // 2) [N] IZOMETRIK PLANLAYICI — 4-ARAC UST BAR + KAT/CATI + HAZIR BASLANGIC + OZET
            bool hasPlan = ModularPlanGraph.OccupiedCells.Count > 0 || ModularPlanGraph.WallBays.Count > 0;
            bool isFpsPreview = architectCam != null && architectCam.IsFpsPreviewMode;
            bool showPresetsRow = _activeModularTool == ModularPlannerTool.StarterPreset || !hasPlan;
            bool canConfirm = ModularPlanGraph.Validation.IsValidForConfirm && hasPlan;

            int uiSig = ((int)_activeModularTool) |
                        ((_activeStoryIndex & 7) << 3) |
                        ((ModularPlanGraph.StoryCount & 7) << 6) |
                        (((int)ModularPlanGraph.RoofStyle & 7) << 9) |
                        (isFpsPreview ? (1 << 12) : 0) |
                        (showPresetsRow ? (1 << 13) : 0) |
                        (canConfirm ? (1 << 14) : 0) |
                        (_autoStoryCutaway ? (1 << 15) : 0) |
                        (((int)ModularPlanGraph.School & 3) << 16);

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
                    .Append(" tool=").Append(_activeModularTool)
                    .Append(" story=").Append(_activeStoryIndex + 1)
                    .Append(" stories=").Append(ModularPlanGraph.StoryCount)
                    .Append(" school=").Append(ModularPlanGraph.School)
                    .Append(" cells=").Append(ModularPlanGraph.OccupiedCells.Count);
            }

            // =========================================================================
            // SATIR 1: 4-Arac Ana Ust Cubuk + Silgi + Geri/Ileri + F5 + Temizle + Insaya Basla
            // Dalga Q2.2 (QA-AK-08): < 1050px ekranlarda kirpilmayi onleyen duyarli olcekleme
            // =========================================================================
            float row1W = Mathf.Min(Mathf.Max(640f, Screen.width - 16f), 1046f);
            float s1 = row1W / 1046f;
            const float row1H = 36f;
            float row1X = Mathf.Max(8f, (Screen.width - row1W) * 0.5f);
            float row1Y = 10f;
            Rect row1Rect = new Rect(row1X, row1Y, row1W, row1H);
            RegisterPlannerUiRect(row1Rect, guiMouse, evType);

            GUI.backgroundColor = new Color(0.09f, 0.13f, 0.17f, 0.94f);
            GUI.Box(row1Rect, GUIContent.none, _barBgStyle!);

            float cx = row1X + 6f * s1;
            float cy = row1Y + 5f;
            const float bh = 26f;

            Color activeCol = new Color(0.18f, 0.86f, 0.50f);
            Color idleCol = new Color(0.76f, 0.83f, 0.89f);

            // [1] Oda Surukle
            Rect toolRoomRect = new Rect(cx, cy, 122f * s1, bh);
            if (shouldLogUiRects) AppendButtonCenterForLog("toolRoomRect", toolRoomRect);
            GUI.backgroundColor = _activeModularTool == ModularPlannerTool.RoomDrag ? activeCol : idleCol;
            if (StratocraftDualInput.DualGuiButton(toolRoomRect, ContentToolRoom, _btnNormalStyle!))
            {
                ConsumedClickThisFrame = true;
                SwitchModularTool(ModularPlannerTool.RoomDrag, null);
            }
            cx += 126f * s1;

            // [2] Duvar Ciz
            Rect toolWallRect = new Rect(cx, cy, 104f * s1, bh);
            if (shouldLogUiRects) AppendButtonCenterForLog("toolWallRect", toolWallRect);
            GUI.backgroundColor = _activeModularTool == ModularPlannerTool.WallLine ? activeCol : idleCol;
            if (StratocraftDualInput.DualGuiButton(toolWallRect, ContentToolWall, _btnNormalStyle!))
            {
                ConsumedClickThisFrame = true;
                SwitchModularTool(ModularPlannerTool.WallLine, null);
            }
            cx += 108f * s1;

            // [3] Aciklik/Kapi
            Rect toolOpenRect = new Rect(cx, cy, 120f * s1, bh);
            if (shouldLogUiRects) AppendButtonCenterForLog("toolOpenRect", toolOpenRect);
            GUI.backgroundColor = _activeModularTool == ModularPlannerTool.OpeningOrStair ? activeCol : idleCol;
            if (StratocraftDualInput.DualGuiButton(toolOpenRect, ContentToolOpen, _btnNormalStyle!))
            {
                ConsumedClickThisFrame = true;
                SwitchModularTool(ModularPlannerTool.OpeningOrStair, null);
            }
            cx += 124f * s1;

            // [4] Hazir Baslangic
            Rect toolPresetRect = new Rect(cx, cy, 134f * s1, bh);
            if (shouldLogUiRects) AppendButtonCenterForLog("toolPresetRect", toolPresetRect);
            GUI.backgroundColor = _activeModularTool == ModularPlannerTool.StarterPreset ? activeCol : idleCol;
            if (StratocraftDualInput.DualGuiButton(toolPresetRect, ContentToolPreset, _btnNormalStyle!))
            {
                ConsumedClickThisFrame = true;
                SwitchModularTool(ModularPlannerTool.StarterPreset, null);
            }
            cx += 138f * s1;

            // Silgi
            Rect eraserRect = new Rect(cx, cy, 52f * s1, bh);
            if (shouldLogUiRects) AppendButtonCenterForLog("eraserRect", eraserRect);
            GUI.backgroundColor = _activeModularTool == ModularPlannerTool.Eraser ? new Color(0.98f, 0.45f, 0.25f) : idleCol;
            if (StratocraftDualInput.DualGuiButton(eraserRect, ContentToolEraser, _btnNormalStyle!))
            {
                ConsumedClickThisFrame = true;
                SwitchModularTool(ModularPlannerTool.Eraser, null);
            }
            cx += 58f * s1;

            // Geri Al
            Rect undoRect = new Rect(cx, cy, 62f * s1, bh);
            if (shouldLogUiRects) AppendButtonCenterForLog("undoRect", undoRect);
            GUI.backgroundColor = idleCol;
            if (StratocraftDualInput.DualGuiButton(undoRect, ContentUndo, _btnNormalStyle!))
            {
                ConsumedClickThisFrame = true;
                if (ModularPlanGraph.TryUndo())
                {
                    _activeStoryIndex = Math.Clamp(_activeStoryIndex, 0, Math.Max(0, ModularPlanGraph.StoryCount - 1));
                    _selectedRoofStyle = ModularPlanGraph.RoofStyle;
                    _lastRoofBtnStyle = -1;
                    ApplyModularPlanToWorldNodes(_cachedBridgeForUi, _cachedChunksForUi);
                }
            }
            cx += 66f * s1;

            // Ileri Al
            Rect redoRect = new Rect(cx, cy, 62f * s1, bh);
            if (shouldLogUiRects) AppendButtonCenterForLog("redoRect", redoRect);
            GUI.backgroundColor = idleCol;
            if (StratocraftDualInput.DualGuiButton(redoRect, ContentRedo, _btnNormalStyle!))
            {
                ConsumedClickThisFrame = true;
                if (ModularPlanGraph.TryRedo())
                {
                    _activeStoryIndex = Math.Clamp(_activeStoryIndex, 0, Math.Max(0, ModularPlanGraph.StoryCount - 1));
                    _selectedRoofStyle = ModularPlanGraph.RoofStyle;
                    _lastRoofBtnStyle = -1;
                    ApplyModularPlanToWorldNodes(_cachedBridgeForUi, _cachedChunksForUi);
                }
            }
            cx += 68f * s1;

            // [F5] FPS Bakis
            Rect fpsBtnRect = new Rect(cx, cy, 114f * s1, bh);
            if (shouldLogUiRects) AppendButtonCenterForLog("fpsBtn", fpsBtnRect);
            GUI.backgroundColor = isFpsPreview ? new Color(0.28f, 0.78f, 0.98f) : idleCol;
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
            cx += 118f * s1;

            // Temizle
            Rect clearBtnRect = new Rect(cx, cy, 66f * s1, bh);
            if (shouldLogUiRects) AppendButtonCenterForLog("clearBtn", clearBtnRect);
            GUI.backgroundColor = new Color(0.95f, 0.36f, 0.32f);
            if (StratocraftDualInput.DualGuiButton(clearBtnRect, ContentClear, _btnDangerStyle!))
            {
                ConsumedClickThisFrame = true;
                ClearAllNodes(keepUndoHistory: false);
                Debug.Log($"[PLANNER-CONTRACT][UI] ClearPlan clicked -> nodes={_nodes.Count} cells={ModularPlanGraph.OccupiedCells.Count}");
            }
            cx += 70f * s1;

            // Insaya Basla [N] (Gecersiz zeminde pasif + net Turkce neden)
            Rect confirmBtnRect = new Rect(cx, cy, Mathf.Max(90f, row1Rect.xMax - cx - 6f * s1), bh);
            if (shouldLogUiRects) AppendButtonCenterForLog("confirmBtn", confirmBtnRect);
            GUI.backgroundColor = canConfirm ? new Color(0.20f, 0.88f, 0.46f) : new Color(0.45f, 0.30f, 0.30f);
            if (StratocraftDualInput.DualGuiButton(confirmBtnRect, ContentConfirm, _btnConfirmStyle!))
            {
                ConsumedClickThisFrame = true;
                if (canConfirm)
                {
                    if (_nodes.Count == 0 && hasPlan)
                    {
                        ApplyModularPlanToWorldNodes(_cachedBridgeForUi, _cachedChunksForUi);
                    }
                    ExitDrawingMode(architectCam);
                    ApplyLayeredNodeVisibility();
                    Debug.Log($"[PLANNER-CONTRACT][UI] ConfirmStartBuild clicked -> Drawing={IsDrawingModeActive} nodes={_nodes.Count} readyDig={DependencyDag.ReadyDigCount}");
                }
                else
                {
                    Debug.Log($"[PLANNER-CONTRACT][UI] ConfirmBlocked issue={ModularPlanGraph.Validation.PrimaryIssueCode} invalidCells={ModularPlanGraph.Validation.InvalidTerrainCellCount}");
                }
            }
            GUI.backgroundColor = Color.white;

            float nextRowY = row1Y + row1H + 4f;

            // =========================================================================
            // SATIR 2A: Kat Sayisi (- / +) + Gorunum (Kat 1..4 Kesit) + Kesit Modu + Cati Secici + Dondur [R]
            // =========================================================================
            const float row2W = 696f;
            const float row2H = 32f;
            float row2X = Mathf.Max(6f, (Screen.width - row2W) * 0.5f);
            Rect row2Rect = new Rect(row2X, nextRowY, row2W, row2H);
            RegisterPlannerUiRect(row2Rect, guiMouse, evType);

            GUI.backgroundColor = new Color(0.10f, 0.14f, 0.18f, 0.90f);
            GUI.Box(row2Rect, GUIContent.none, _barBgStyle!);
            GUI.backgroundColor = Color.white;

            float ux = row2X + 8f;
            float uy = nextRowY + 4f;
            Color disabledCol = new Color(0.32f, 0.36f, 0.40f, 0.72f);
            int curStories = Math.Clamp(ModularPlanGraph.StoryCount, 1, ModularBuildingPlanGraph.MaxStories);

            // Kat Sayisi: [-] {StoryCount} [+]
            GUI.Label(new Rect(ux, uy, 74f, 24f), ContentStoryCountLbl, _stripLabelStyle!);
            ux += 76f;

            Rect shrinkRect = new Rect(ux, uy, 26f, 24f);
            if (shouldLogUiRects) AppendButtonCenterForLog("storyShrinkBtn", shrinkRect);
            bool canShrink = hasPlan && curStories > 1;
            GUI.backgroundColor = canShrink ? new Color(0.95f, 0.56f, 0.30f) : disabledCol;
            if (StratocraftDualInput.DualGuiButton(shrinkRect, ContentStoryShrink, _btnNormalStyle!))
            {
                ConsumedClickThisFrame = true;
                TryShrinkStoryCountFromUi(_cachedBridgeForUi, _cachedChunksForUi, _cachedMiningCtrlForUi);
            }
            ux += 28f;

            GUI.backgroundColor = Color.white;
            GUI.Label(new Rect(ux, uy, 22f, 24f), StoryBtnContents[curStories - 1], _summaryLabelStyle!);
            ux += 24f;

            Rect growRect = new Rect(ux, uy, 26f, 24f);
            if (shouldLogUiRects) AppendButtonCenterForLog("storyGrowBtn", growRect);
            bool canGrow = hasPlan && curStories < ModularBuildingPlanGraph.MaxStories;
            GUI.backgroundColor = canGrow ? activeCol : disabledCol;
            if (StratocraftDualInput.DualGuiButton(growRect, ContentStoryGrow, _btnNormalStyle!))
            {
                ConsumedClickThisFrame = true;
                if (!hasPlan)
                {
                    if (_cachedMiningCtrlForUi != null)
                    {
                        _cachedMiningCtrlForUi.LastFeedbackText = "Kat eklemek için önce 1. katta bir oda çizin.";
                    }
                }
                else if (curStories >= ModularBuildingPlanGraph.MaxStories)
                {
                    if (_cachedMiningCtrlForUi != null)
                    {
                        _cachedMiningCtrlForUi.LastFeedbackText = "En fazla 4 kat eklenebilir.";
                    }
                }
                else
                {
                    SelectOrExtrudeStory(curStories, _cachedBridgeForUi, _cachedChunksForUi, _cachedMiningCtrlForUi, allowExtrude: true);
                }
            }
            ux += 34f;

            // Gorunum: [1] [2] [3] [4] (yalnizca kesit kat secimi — ASLA gizli kat eklemez!)
            GUI.backgroundColor = Color.white;
            GUI.Label(new Rect(ux, uy, 66f, 24f), ContentViewStoryLbl, _stripLabelStyle!);
            ux += 68f;
            for (int st = 1; st <= 4; st++)
            {
                Rect sr = new Rect(ux, uy, 26f, 24f);
                if (shouldLogUiRects)
                {
                    _rectLogSb.Append(" story").Append(st).Append("=(")
                        .Append(Mathf.RoundToInt(sr.center.x)).Append(',')
                        .Append(Mathf.RoundToInt(Screen.height - sr.center.y)).Append(')');
                }
                bool isCurrent = _activeStoryIndex == st - 1;
                bool exists = st <= curStories;
                GUI.backgroundColor = isCurrent
                    ? activeCol
                    : (exists ? new Color(0.56f, 0.78f, 0.90f) : disabledCol);
                if (StratocraftDualInput.DualGuiButton(sr, StoryBtnContents[st - 1], _btnNormalStyle!))
                {
                    ConsumedClickThisFrame = true;
                    if (exists)
                    {
                        SelectOrExtrudeStory(st - 1, _cachedBridgeForUi, _cachedChunksForUi, _cachedMiningCtrlForUi, allowExtrude: false);
                    }
                    else if (_cachedMiningCtrlForUi != null)
                    {
                        _cachedMiningCtrlForUi.LastFeedbackText =
                            $"Bu bina şu an {curStories} katlı — yeni kat eklemek için Kat Sayısı [+] butonunu kullan.";
                    }
                }
                ux += 29f;
            }
            ux += 6f;

            // Kesit: Oto (V Rising) / Tam
            Rect cutRect = new Rect(ux, uy, 88f, 24f);
            if (shouldLogUiRects) AppendButtonCenterForLog("cutawayBtn", cutRect);
            GUI.backgroundColor = _autoStoryCutaway ? new Color(0.28f, 0.78f, 0.98f) : idleCol;
            if (StratocraftDualInput.DualGuiButton(cutRect, _autoStoryCutaway ? ContentCutawayAuto : ContentCutawayFull, _btnNormalStyle!))
            {
                ConsumedClickThisFrame = true;
                _autoStoryCutaway = !_autoStoryCutaway;
                _hologramDirty = true;
                _uiRectsDirty = true;
                Debug.Log($"[PLANNER-CONTRACT][UI] CutawayMode auto={_autoStoryCutaway} active={IsUpperStoryCutawayActive}");
            }
            ux += 94f;

            // Cati Secici (Besik / Kirma / Tek Egim / Teras)
            if (_lastRoofBtnStyle != (int)ModularPlanGraph.RoofStyle)
            {
                _lastRoofBtnStyle = (int)ModularPlanGraph.RoofStyle;
                _uiSb.Clear();
                _uiSb.Append("Çatı: ").Append(GetRoofStyleTurkishName(ModularPlanGraph.RoofStyle));
                _roofStyleBtnContent.text = _uiSb.ToString();
            }
            Rect roofStyleRect = new Rect(ux, uy, 142f, 24f);
            if (shouldLogUiRects) AppendButtonCenterForLog("roofStyleRect", roofStyleRect);
            GUI.backgroundColor = new Color(0.84f, 0.88f, 0.94f);
            if (StratocraftDualInput.DualGuiButton(roofStyleRect, _roofStyleBtnContent, _btnNormalStyle!))
            {
                ConsumedClickThisFrame = true;
                int nextIdx = ((int)ModularPlanGraph.RoofStyle + 1) % RoofStyleOrder.Length;
                _selectedRoofStyle = RoofStyleOrder[nextIdx];
                ModularPlanGraph.TrySetRoofStyle(_selectedRoofStyle);
                _lastRoofBtnStyle = -1;
                if (hasPlan)
                {
                    ApplyModularPlanToWorldNodes(_cachedBridgeForUi, _cachedChunksForUi);
                }
                _uiRectsDirty = true;
                Debug.Log($"[PLANNER-CONTRACT][UI] RoofStyle roof={_selectedRoofStyle}");
            }
            ux += 148f;

            // Dondur [R]
            Rect rotateRect = new Rect(ux, uy, 86f, 24f);
            if (shouldLogUiRects) AppendButtonCenterForLog("rotateBtn", rotateRect);
            GUI.backgroundColor = idleCol;
            if (StratocraftDualInput.DualGuiButton(rotateRect, ContentRotate, _btnNormalStyle!))
            {
                ConsumedClickThisFrame = true;
                if (_activeModularTool == ModularPlannerTool.OpeningOrStair && ModularPlanGraph.StoryCount >= 2)
                {
                    _stairwellDirection4 = (byte)((_stairwellDirection4 + 1) & 3);
                    if (_stairwellDirection4 == 0)
                    {
                        _selectedStairKind = _selectedStairKind == ModularStairKind.Staircase13Step
                            ? ModularStairKind.VerticalLadderHatch
                            : ModularStairKind.Staircase13Step;
                    }
                    _hologramDirty = true;
                    _lastTooltipHash = int.MinValue;
                    if (_cachedMiningCtrlForUi != null)
                    {
                        _cachedMiningCtrlForUi.LastFeedbackText = _selectedStairKind == ModularStairKind.VerticalLadderHatch
                            ? $"1×1 Dik Tırmanma Merdiveni (Sırt Duvarı: {GetDir4Label(_stairwellDirection4)})"
                            : $"13-Basamaklı merdiven yönü: {GetDir4Label(_stairwellDirection4)}";
                    }
                }
                else
                {
                    _plannerYawDeg = (_plannerYawDeg + 15f) % 360f;
                    ModularPlanGraph.SetOriginAndYaw(ModularPlanGraph.OriginXZ, _plannerYawDeg * Mathf.Deg2Rad);
                    if (hasPlan)
                    {
                        var probe = new TerrainProbeAdapter(_cachedChunksForUi, ModularPlanGraph.BaseGroundY);
                        ModularPlanGraph.RebuildTopologyAndPostsSinglePass(in probe);
                        ApplyModularPlanToWorldNodes(_cachedBridgeForUi, _cachedChunksForUi);
                    }
                }
            }
            GUI.backgroundColor = Color.white;
            nextRowY += row2H + 4f;

            // =========================================================================
            // SATIR 2E: Yapi Ekolu Secici (Sutunlu Kutuk | Yigma Canti | Tas/Tugla | Betonarme [+ Beton/Celik])
            // =========================================================================
            bool isConcreteSchoolSelected = ModularPlanGraph.School == BuildingSchoolPlanKind.ReinforcedConcrete;
            float schoolBarW = isConcreteSchoolSelected ? 656f : 540f;
            const float schoolBarH = 30f;
            float schoolX = Mathf.Max(6f, (Screen.width - schoolBarW) * 0.5f);
            Rect schoolRect = new Rect(schoolX, nextRowY, schoolBarW, schoolBarH);
            RegisterPlannerUiRect(schoolRect, guiMouse, evType);

            GUI.backgroundColor = new Color(0.10f, 0.14f, 0.18f, 0.90f);
            GUI.Box(schoolRect, GUIContent.none, _barBgStyle!);
            GUI.backgroundColor = Color.white;

            float sx = schoolX + 8f;
            float sy = nextRowY + 3f;
            GUI.Label(new Rect(sx, sy, 40f, 24f), ContentSchoolLbl, _stripLabelStyle!);
            sx += 44f;

            for (int i = 0; i < SchoolOrder.Length; i++)
            {
                BuildingSchoolPlanKind sk = SchoolOrder[i];
                float sw = i == 0 ? 118f : (i == 1 ? 112f : (i == 2 ? 100f : 110f));
                Rect sr = new Rect(sx, sy, sw, 24f);
                if (shouldLogUiRects) AppendButtonCenterForLog(SchoolRectKeys[i], sr);

                bool implemented = IsBuildingSchoolImplemented(sk);
                bool selected = ModularPlanGraph.School == sk;
                GUI.backgroundColor = selected
                    ? activeCol
                    : (implemented ? idleCol : new Color(0.50f, 0.55f, 0.62f, 0.85f));
                if (StratocraftDualInput.DualGuiButton(sr, SchoolBtnContents[i], _btnNormalStyle!))
                {
                    ConsumedClickThisFrame = true;
                    if (implemented)
                    {
                        bool changed = ModularPlanGraph.TrySetBuildingSchool(sk);
                        if (changed)
                        {
                            _selectedRoofStyle = ModularPlanGraph.RoofStyle;
                            if (hasPlan)
                            {
                                ApplyModularPlanToWorldNodes(_cachedBridgeForUi, _cachedChunksForUi);
                            }
                        }
                        if (_cachedMiningCtrlForUi != null)
                        {
                            _cachedMiningCtrlForUi.LastFeedbackText = sk switch
                            {
                                BuildingSchoolPlanKind.LogCabinNotched => "Yapı Ekolü: Yığma Çantı (Aktif — Sütunsuz Boğaz Kütük).",
                                BuildingSchoolPlanKind.StoneMasonry => "Taş & Tuğla (Yığma Kâgir) aktif: >=0.60m temel, şaşırtmalı harçlı duvar, >2.20m kemer kalıbı & kilit taşı.",
                                BuildingSchoolPlanKind.ReinforcedConcrete => _reinforcedConcreteEmitter.IsSteelFrameVariant
                                    ? "Betonarme & Çelik (Çelik İskelet) aktif: ankraj pabucu, H-profil kolon/kiriş, dikmesiz oluklu sac (Çatı: Teras / Beşik / Kırma)."
                                    : "Betonarme & Çelik (Betonarme) aktif: >=0.70m grobeton, kalıp/donatı, döşeme dikmesi & Nurse-Saul priz (Çatı: Teras / Beşik / Kırma).",
                                _ => "Yapı Ekolü: Sütunlu Kütük (Aktif)."
                            };
                        }
                        _uiRectsDirty = true;
                        _hologramDirty = true;
                        Debug.Log($"[PLANNER-CONTRACT][UI] SchoolSelect school={sk} implemented=true");
                    }
                    else
                    {
                        if (_cachedMiningCtrlForUi != null)
                        {
                            _cachedMiningCtrlForUi.LastFeedbackText = "Seçilen yapı ekolü henüz aktif değil.";
                        }
                        Debug.Log($"[PLANNER-CONTRACT][UI] SchoolSelect school={sk} implemented=false");
                    }
                }
                sx += sw + 6f;
            }

            if (isConcreteSchoolSelected)
            {
                Rect variantRect = new Rect(sx, sy, 110f, 24f);
                if (shouldLogUiRects) AppendButtonCenterForLog("concreteVariantRect", variantRect);
                bool isSteel = _reinforcedConcreteEmitter.IsSteelFrameVariant;
                GUI.backgroundColor = isSteel ? activeCol : idleCol;
                if (StratocraftDualInput.DualGuiButton(variantRect, isSteel ? ContentSteelVariantBtn : ContentConcreteVariantBtn, _btnNormalStyle!))
                {
                    ConsumedClickThisFrame = true;
                    bool nextSteel = !isSteel;
                    _reinforcedConcreteEmitter.IsSteelFrameVariant = nextSteel;
                    ModularPlanGraph.TrySetSteelFrameVariant(nextSteel);
                    if (hasPlan)
                    {
                        ApplyModularPlanToWorldNodes(_cachedBridgeForUi, _cachedChunksForUi);
                    }
                    if (_cachedMiningCtrlForUi != null)
                    {
                        _cachedMiningCtrlForUi.LastFeedbackText = _reinforcedConcreteEmitter.IsSteelFrameVariant
                            ? "Beton/Çelik Varyantı: Çelik H-Profil İskelet (Dikmesiz oluklu sac & çapraz gergi)."
                            : "Beton/Çelik Varyantı: Betonarme (Kalıp, donatı, taze beton, vibratör & döşeme dikmesi).";
                    }
                    _uiRectsDirty = true;
                    _hologramDirty = true;
                    Debug.Log($"[PLANNER-CONTRACT][UI] ConcreteVariant steel={_reinforcedConcreteEmitter.IsSteelFrameVariant}");
                }
            }
            GUI.backgroundColor = Color.white;
            nextRowY += schoolBarH + 4f;

            // =========================================================================
            // SATIR 2B: [4] Hazir Baslangic Sablonlari (4 Kanonik Sablon -> %100 Duzenlenebilir)
            // =========================================================================
            if (showPresetsRow)
            {
                const float presetBarW = 636f;
                const float presetBarH = 32f;
                float pX = Mathf.Max(6f, (Screen.width - presetBarW) * 0.5f);
                Rect presetRect = new Rect(pX, nextRowY, presetBarW, presetBarH);
                RegisterPlannerUiRect(presetRect, guiMouse, evType);

                GUI.backgroundColor = new Color(0.10f, 0.14f, 0.18f, 0.90f);
                GUI.Box(presetRect, GUIContent.none, _barBgStyle!);

                float px = pX + 8f;
                float py = nextRowY + 4f;
                for (int i = 0; i < StarterPresetOrder.Length; i++)
                {
                    float bw = i == 0 ? 168f : (i == 1 ? 142f : (i == 2 ? 142f : 150f));
                    Rect pr = new Rect(px, py, bw, 24f);
                    if (shouldLogUiRects) AppendButtonCenterForLog(StarterPresetRectKeys[i], pr);
                    GUI.backgroundColor = _selectedStarterPreset == StarterPresetOrder[i] ? activeCol : idleCol;
                    if (StratocraftDualInput.DualGuiButton(pr, StarterPresetContents[i], _btnNormalStyle!))
                    {
                        ConsumedClickThisFrame = true;
                        Vector3 stampPos = hasPlan
                            ? new Vector3(ModularPlanGraph.OriginXZ.X, ModularPlanGraph.BaseGroundY, ModularPlanGraph.OriginXZ.Y)
                            : (architectCam != null ? architectCam.FocusWorldPos : _lastHoverGroundPos);
                        float yaw = architectCam != null ? architectCam.YawDeg : _plannerYawDeg;
                        StampModularStarterPreset(StarterPresetOrder[i], stampPos, yaw, _cachedBridgeForUi, _cachedChunksForUi);
                        Debug.Log($"[PLANNER-CONTRACT][UI] StampStarterPreset preset={StarterPresetOrder[i]}");
                    }
                    px += bw + 6f;
                }
                GUI.backgroundColor = Color.white;
                nextRowY += presetBarH + 4f;
            }

            // =========================================================================
            // SATIR 2C: Gecersiz Zemin / Merdiven Uyari Seridi (S-05, S-08, S-10)
            // =========================================================================
            PlanValidationReport val = ModularPlanGraph.Validation;
            bool showInvalidBanner = hasPlan && !val.IsValidForConfirm;
            bool showTopStoryStairHint = hasPlan &&
                                         _activeModularTool == ModularPlannerTool.OpeningOrStair &&
                                         ModularPlanGraph.StoryCount > 1 &&
                                         _activeStoryIndex == ModularPlanGraph.StoryCount - 1;
            bool showStairHint = hasPlan && val.IsValidForConfirm && (val.MissingStairwellHint || showTopStoryStairHint);
            if (showInvalidBanner || showStairHint)
            {
                int valHash = (val.IsValidForConfirm ? 1 : 0) |
                              (val.PrimaryIssueCode << 2) |
                              (val.InvalidTerrainCellCount << 8) |
                              (val.UnsupportedUpperCellCount << 16) |
                              (val.MissingStairwellHint ? (1 << 24) : 0) |
                              (showTopStoryStairHint ? (1 << 25) : 0);
                if (valHash != _lastValidationBannerHash)
                {
                    _lastValidationBannerHash = valHash;
                    _uiSb.Clear();
                    if (showInvalidBanner)
                    {
                        _uiSb.Append("İnşa Engeli: ").Append(GetValidationIssueTurkish(val.PrimaryIssueCode));
                        if (val.InvalidTerrainCellCount > 0)
                        {
                            _uiSb.Append(" (").Append(val.InvalidTerrainCellCount).Append(" hücre)");
                        }
                    }
                    else if (showTopStoryStairHint)
                    {
                        _uiSb.Append("Merdiven eklemek/değiştirmek için [Görünüm: 1..N-1] katını seçin");
                    }
                    else
                    {
                        _uiSb.Append("İpucu: Çok katlı ev için [3] Açıklık/Kapı ile iç zemine 13-basamak merdiven ekleyebilirsin ([R] döndür).");
                    }
                    _validationBannerContent.text = _uiSb.ToString();
                }

                const float warnW = 620f;
                const float warnH = 26f;
                Rect warnRect = new Rect(Mathf.Max(6f, (Screen.width - warnW) * 0.5f), nextRowY, warnW, warnH);
                RegisterPlannerUiRect(warnRect, guiMouse, evType);
                GUI.backgroundColor = showInvalidBanner
                    ? new Color(0.72f, 0.14f, 0.14f, 0.92f)
                    : new Color(0.68f, 0.48f, 0.10f, 0.88f);
                GUI.Box(warnRect, _validationBannerContent, _tooltipBoxStyle!);
                GUI.backgroundColor = Color.white;
            }

            if (shouldLogUiRects)
            {
                Debug.Log(_rectLogSb.ToString());
            }

            // =========================================================================
            // ALT-ORTA: Tek Satir 0-GC Canli Ozet Cubugu
            // =========================================================================
            float sumW = Mathf.Min(Screen.width - 24f, 920f);
            const float sumH = 28f;
            Rect sumRect = new Rect((Screen.width - sumW) * 0.5f, Screen.height - sumH - 10f, sumW, sumH);
            RegisterPlannerUiRect(sumRect, guiMouse, evType);

            float spanX = hasPlan ? (ModularPlanGraph.LocalBoundsMaxXZ.X - ModularPlanGraph.LocalBoundsMinXZ.X) : 0f;
            float spanZ = hasPlan ? (ModularPlanGraph.LocalBoundsMaxXZ.Y - ModularPlanGraph.LocalBoundsMinXZ.Y) : 0f;
            int displayPostCount = ModularPlanGraph.School == BuildingSchoolPlanKind.LogCabinNotched
                ? 0
                : ModularPlanGraph.Posts.Count;
            int sumHash = ((int)_activeModularTool) ^
                          ((_activeStoryIndex + 1) << 4) ^
                          (ModularPlanGraph.StoryCount << 8) ^
                          (displayPostCount << 12) ^
                          (_nodes.Count << 18) ^
                          (LastSummary.OverallStabilityPct << 24) ^
                          (IsUpperStoryCutawayActive ? (1 << 30) : 0) ^
                          (showTopStoryStairHint ? (1 << 31) : 0) ^
                          (((int)ModularPlanGraph.School & 3) * 199) ^
                          (Mathf.RoundToInt(spanX * 10f) * 31) ^
                          (Mathf.RoundToInt(spanZ * 10f) * 131);

            if (sumHash != _lastSummaryHash)
            {
                _lastSummaryHash = sumHash;
                _uiSb.Clear();
                if (showTopStoryStairHint)
                {
                    _uiSb.Append("Merdiven eklemek/değiştirmek için [Görünüm: 1..N-1] katını seçin | ");
                }
                _uiSb.Append(GetModularToolShortName(_activeModularTool))
                    .Append(" | Kat ").Append(_activeStoryIndex + 1).Append('/').Append(Math.Max(1, ModularPlanGraph.StoryCount));
                if (IsUpperStoryCutawayActive) _uiSb.Append(" (Kesit)");
                if (hasPlan)
                {
                    _uiSb.Append(" | ").Append(spanX.ToString("F1")).Append('x').Append(spanZ.ToString("F1")).Append(" m")
                        .Append(" | Direk:").Append(displayPostCount)
                        .Append(" Parça:").Append(_nodes.Count)
                        .Append(LastSummary.WillStand ? " | SAĞLAM (%" : " | RİSK (%")
                        .Append(LastSummary.OverallStabilityPct).Append(')');
                }
                else
                {
                    _uiSb.Append(" | Zeminde 1.60m ızgarada oda sürükle veya [4] Hazır Başlangıç seç");
                }
                _uiSb.Append(" | [PgUp/Dn] Kat  [Ctrl+Z/Y] Geri/İleri  [ESC] İptal");
                _summaryContent.text = _uiSb.ToString();
            }

            GUI.backgroundColor = new Color(0.08f, 0.11f, 0.15f, 0.90f);
            GUI.Box(sumRect, GUIContent.none, _barBgStyle!);
            GUI.backgroundColor = Color.white;
            GUI.Label(sumRect, _summaryContent, _summaryLabelStyle!);

            // =========================================================================
            // BAGLAMSAL IMLEC OLCU ROZETI (0-GC)
            // =========================================================================
            if (!IsPointerOverPlannerUi && architectCam != null && architectCam.IsOverheadActive)
            {
                int tipState;
                int tipParamA = 0;
                int tipParamB = 0;
                if (_isRoomDragging)
                {
                    tipState = 1;
                    tipParamA = Mathf.RoundToInt(_roomDragSpanXM * 10f);
                    tipParamB = Mathf.RoundToInt(_roomDragSpanZM * 10f);
                }
                else if (_isWallLineDragging)
                {
                    tipState = 2;
                    tipParamA = Mathf.RoundToInt(_wallLinePreviewLenM * 10f);
                }
                else if (_isWallResizeDragging)
                {
                    tipState = _resizeStartWithCtrl ? 3 : 4;
                    tipParamA = _resizeAppliedSteps;
                }
                else if (_activeModularTool == ModularPlannerTool.OpeningOrStair && _hoveredWallBayId > 0)
                {
                    tipState = 5;
                    tipParamA = _hoveredWallBayId;
                    if (ModularPlanGraph.TryGetWallBay(_hoveredWallBayId, out ModularWallBay hBay))
                        tipParamB = (int)hBay.Opening;
                }
                else if (_activeModularTool == ModularPlannerTool.OpeningOrStair && ModularPlanGraph.StoryCount >= 2 && _activeStoryIndex < ModularPlanGraph.StoryCount - 1)
                {
                    tipState = 6;
                    tipParamA = _stairwellDirection4;
                    tipParamB = (int)_selectedStairKind;
                }
                else if (_activeModularTool == ModularPlannerTool.WallLine && (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift)))
                {
                    tipState = 7;
                }
                else if (_hoveredWallBayId > 0 && _activeModularTool == ModularPlannerTool.RoomDrag)
                {
                    tipState = 8;
                }
                else if (_activeModularTool == ModularPlannerTool.Eraser)
                {
                    tipState = 9;
                }
                else
                {
                    tipState = 10 + (int)_activeModularTool;
                }

                int tipHash = (tipState << 20) ^ (tipParamA << 8) ^ tipParamB;
                if (tipHash != _lastTooltipHash)
                {
                    _lastTooltipHash = tipHash;
                    _uiSb.Clear();
                    switch (tipState)
                    {
                        case 1:
                            _uiSb.Append(_roomDragSpanXM.ToString("F1")).Append("m × ").Append(_roomDragSpanZM.ToString("F1")).Append("m Oda");
                            break;
                        case 2:
                            _uiSb.Append("Duvar (90°): ").Append(_wallLinePreviewLenM.ToString("F1")).Append('m');
                            break;
                        case 3:
                            _uiSb.Append("Orantılı Ölçek [Ctrl] (").Append(_resizeAppliedSteps >= 0 ? "+" : "").Append((_resizeAppliedSteps * 1.6f).ToString("F1")).Append("m)");
                            break;
                        case 4:
                            _uiSb.Append("Duvar Uzat (").Append(_resizeAppliedSteps >= 0 ? "+" : "").Append((_resizeAppliedSteps * 1.6f).ToString("F1")).Append("m) | Ctrl: Orantılı");
                            break;
                        case 5:
                            _uiSb.Append("Açıklık: ").Append(GetOpeningTurkishLabel((WallOpeningKind)tipParamB)).Append(" (Tık: Değiştir)");
                            break;
                        case 6:
                            if ((ModularStairKind)tipParamB == ModularStairKind.VerticalLadderHatch)
                            {
                                _uiSb.Append("1×1 Dik Merdiven (Sırt: ").Append(GetDir4Label(_stairwellDirection4)).Append(") | Tık: Koy | [R] Döndür/Tür");
                            }
                            else
                            {
                                _uiSb.Append("13-Basamak Merdiven (Yön: ").Append(GetDir4Label(_stairwellDirection4)).Append(") | Tık: Koy/Dik | [R] Döndür/Tür");
                            }
                            break;
                        case 7:
                            _uiSb.Append("Shift+Tık: 45° Dış Köşe Pahı");
                            break;
                        case 8:
                            _uiSb.Append("Duvar Tutamacı: Sürükle (±1.6m) | Ctrl: Orantılı | Kısa Sağ Tık: Sil");
                            break;
                        case 9:
                            _uiSb.Append("Silgi: Tıkla ve Oda/Duvar Sil");
                            break;
                        case 10:
                            _uiSb.Append("[1] Oda Sürükle (1.60m Izgara)");
                            break;
                        case 11:
                            _uiSb.Append("[2] Duvar Çiz (90°) | Shift: 45° Pah");
                            break;
                        case 12:
                            _uiSb.Append("[3] Duvara Tıkla: Kapı/Pencere | İç Zemin: Merdiven");
                            break;
                        default:
                            _uiSb.Append("[4] Zemine Tıkla: ").Append(GetStarterPresetTurkishName(_selectedStarterPreset));
                            break;
                    }
                    _tooltipContent.text = _uiSb.ToString();
                }

                float tipW = Mathf.Clamp(_tooltipContent.text.Length * 7.6f + 22f, 156f, 390f);
                const float tipH = 26f;
                float tx = Mathf.Clamp(guiMouse.x + 18f, 8f, Screen.width - tipW - 8f);
                float ty = Mathf.Clamp(guiMouse.y + 18f, 8f, Screen.height - tipH - 46f);
                GUI.backgroundColor = new Color(0.06f, 0.09f, 0.12f, 0.90f);
                GUI.Box(new Rect(tx, ty, tipW, tipH), _tooltipContent, _tooltipBoxStyle!);
                GUI.backgroundColor = Color.white;
            }
        }

        private void DrawFpsCrosshairDagTargetLabel()
        {
            if (_crosshairTargetDagNodeId < 0 || DependencyDag.NodeCount == 0) return;
            if (!DependencyDag.TryGetNode(_crosshairTargetDagNodeId, out BlueprintDagNode node)) return;

            float targetLenM = node.TargetLengthM;
            if (targetLenM <= 0.01f && (uint)node.BlueprintNodeIndex < (uint)_nodes.Count)
            {
                float rawLen = _nodes[node.BlueprintNodeIndex].Spec.LengthM;
                targetLenM = (node.Layer == DagLayer.L2a_WallLog && ModularPlanGraph.School == BuildingSchoolPlanKind.LogPostAndFill)
                    ? Mathf.Max(0.45f, rawLen - CanonicalCarpentrySpec.PostDiameterM + 0.14f)
                    : rawLen;
            }
            int lenCm = Mathf.RoundToInt(targetLenM * 100f);

            int labelHash = (node.NodeId << 10) ^
                            ((int)node.Layer << 5) ^
                            ((int)node.State << 2) ^
                            ((int)node.ElementKind << 21) ^
                            ((int)node.PrimaryTool << 25) ^
                            (node.NeedsPostGrooveOrMortise ? 0x100000 : 0) ^
                            (((int)ModularPlanGraph.School & 3) * 197) ^
                            (_crosshairTargetIsToolMatch ? 2 : 0) ^
                            (_hasObservedHeldTool ? ((int)_lastObservedHeldTool << 18) : 0) ^
                            (lenCm * 131);

            if (labelHash != _lastCrosshairLabelHash)
            {
                _lastCrosshairLabelHash = labelHash;
                _uiSb.Clear();
                if (node.Layer == DagLayer.L0_FoundationPit)
                {
                    if (ModularPlanGraph.School == BuildingSchoolPlanKind.StoneMasonry)
                        _uiSb.Append("Temel Hendeği (Kaz >= 0.60m) [Kürek]");
                    else if (ModularPlanGraph.School == BuildingSchoolPlanKind.ReinforcedConcrete)
                        _uiSb.Append("Temel Çukuru (Grobeton >= 0.70m) [Kürek]");
                    else
                        _uiSb.Append("Temel Çukuru (Kaz >= 0.45m) [Kürek]");
                }
                else if (node.Layer == DagLayer.L1_Post && node.State == DagNodeState.Built &&
                         _hasObservedHeldTool && _lastObservedHeldTool == DagRequiredTool.AxeCarpentry)
                {
                    _uiSb.Append("Direk Oluk / Zıvana Aç [Balta]");
                }
                else if (node.Layer == DagLayer.L2a_WallLog && node.NeedsPostGrooveOrMortise &&
                         _hasObservedHeldTool && _lastObservedHeldTool == DagRequiredTool.AxeCarpentry)
                {
                    _uiSb.Append("Çantı Boğaz / Kertik Aç (").Append(targetLenM.ToString("F2")).Append("m) [Balta]");
                }
                else if (node.ElementKind == PlanElementKind.VerticalLadderHatch)
                {
                    _uiSb.Append("Dik Tırmanma Merdiveni (").Append(targetLenM.ToString("F2")).Append("m) [Kalas/Basamak]");
                }
                else
                {
                    if (node.Layer == DagLayer.L3_FloorDeckOrStair && node.PrimaryTool == DagRequiredTool.TimberLog)
                    {
                        _uiSb.Append("Merdiven Taşıyıcı / Dik Çıta (").Append(targetLenM.ToString("F2")).Append("m) [Kütük/Sırık]");
                    }
                    else
                    {
                        string elemName = node.ElementKind switch
                        {
                            PlanElementKind.MasonryWallBlock => ModularPlanGraph.School == BuildingSchoolPlanKind.ReinforcedConcrete
                                ? "Tuğla Bölme / Dolgu Duvarı"
                                : "Yığma Taş / Tuğla Duvar Sırası",
                            PlanElementKind.MasonryPier => "İç Yığma Taş Payanda",
                            PlanElementKind.ArchCenteringFrame => "Ahşap Kemer Kalıbı",
                            PlanElementKind.ArchVoussoirStone => "Kemer Kama Taşı",
                            PlanElementKind.ArchKeystone => "Kemer Kilit Taşı",
                            PlanElementKind.ConcreteFoundationSlab => "Radye Temel Betonu",
                            PlanElementKind.FormworkPanel => "Beton Kalıp Panosu",
                            PlanElementKind.RebarCage => "Çelik Donatı Kafesi",
                            PlanElementKind.ConcreteColumn => "Betonarme Kolon",
                            PlanElementKind.ConcreteSlabDeck => ModularPlanGraph.School == BuildingSchoolPlanKind.ReinforcedConcrete && _reinforcedConcreteEmitter.IsSteelFrameVariant
                                ? "Trapez Oluklu Çelik Tabliye"
                                : "Betonarme Döşeme / Teras Plağı",
                            PlanElementKind.ShoringProp => "Teleskopik Döşeme Dikmesi",
                            PlanElementKind.SteelHColumn => "Çelik H-Profil Kolon",
                            PlanElementKind.SteelXBrace => "Çapraz Çelik Rüzgar Gergisi",
                            _ => GetDagLayerTurkishLabel(node.Layer)
                        };
                        string toolName = node.PrimaryTool switch
                        {
                            DagRequiredTool.Shovel => "Kürek",
                            DagRequiredTool.AxeCarpentry => "Balta/Keser",
                            DagRequiredTool.TimberPlank => "Kalas",
                            DagRequiredTool.MasonryBlockAndMortar => "Taş/Tuğla + Harç",
                            DagRequiredTool.ArchCenteringKit => "Kemer Kalıbı",
                            DagRequiredTool.FormworkAndProps => "Kalıp & Dikme",
                            DagRequiredTool.RebarBundle => "Demir Donatı",
                            DagRequiredTool.ConcretePourBucket => "Taze Beton Kovası",
                            DagRequiredTool.SteelBeamAndWrench => "Çelik Profil + Anahtar",
                            DagRequiredTool.TrowelOrPlaster => "Mala & Sıva",
                            _ => (node.Layer == DagLayer.L2a_WallLog && node.NeedsPostGrooveOrMortise) ? "Kertikli Kütük" : "Kütük"
                        };

                        _uiSb.Append(elemName).Append(" (").Append(targetLenM.ToString("F2")).Append("m)");
                        if (node.Layer == DagLayer.L3_FloorDeckOrStair || node.Layer == DagLayer.L4b_RoofPlank)
                        {
                            if (node.ElementKind != PlanElementKind.ConcreteSlabDeck)
                                _uiSb.Append(" × ").Append(CanonicalCarpentrySpec.PlankWidthM.ToString("F2")).Append("m");
                        }
                        else if (node.Layer == DagLayer.L4c_RidgeCap)
                        {
                            _uiSb.Append(" × ").Append(CanonicalCarpentrySpec.RidgeCapWidthM.ToString("F2")).Append("m");
                        }
                        _uiSb.Append(" [").Append(toolName).Append(']');
                    }
                }
                _crosshairTargetContent.text = _uiSb.ToString();
            }

            float w = Mathf.Clamp(_crosshairTargetContent.text.Length * 7.6f + 24f, 180f, 440f);
            Rect r = new Rect((Screen.width - w) * 0.5f, Screen.height * 0.5f + 26f, w, 26f);
            GUI.backgroundColor = _crosshairTargetIsToolMatch
                ? new Color(0.52f, 0.38f, 0.04f, 0.88f)
                : new Color(0.06f, 0.14f, 0.18f, 0.84f);
            GUI.Box(r, _crosshairTargetContent, _tooltipBoxStyle!);
            GUI.backgroundColor = Color.white;
        }

        private static string GetModularToolShortName(ModularPlannerTool tool) => tool switch
        {
            ModularPlannerTool.RoomDrag => "[1] Oda Sürükle",
            ModularPlannerTool.WallLine => "[2] Duvar Çiz",
            ModularPlannerTool.OpeningOrStair => "[3] Açıklık/Kapı",
            ModularPlannerTool.StarterPreset => "[4] Hazır Başlangıç",
            _ => "Silgi"
        };

        private static string GetStarterPresetTurkishName(StarterPresetKind preset) => preset switch
        {
            StarterPresetKind.HunterCabin1Story => "Avcı Kulübesi (1-Kat)",
            StarterPresetKind.FamilyHouse2Story => "Aile Evi (2-Kat)",
            StarterPresetKind.LManor2Story => "L-Konak (2-Kat)",
            StarterPresetKind.TWorkshop2Story => "T-Atölye (2-Kat)",
            _ => "Hazır Plan"
        };

        private static string GetRoofStyleTurkishName(RoofStylePreset style) => style switch
        {
            RoofStylePreset.Gable => "Beşik",
            RoofStylePreset.Hip => "Kırma",
            RoofStylePreset.Shed => "Tek Eğim",
            RoofStylePreset.FlatTerrace => "Teras",
            _ => "Beşik"
        };

        private static string GetOpeningTurkishLabel(WallOpeningKind opening) => opening switch
        {
            WallOpeningKind.Solid => "Dolu Duvar",
            WallOpeningKind.Door => "Kapı",
            WallOpeningKind.SingleWindow => "1 Pencere",
            WallOpeningKind.DoubleWindow => "2 Pencere",
            WallOpeningKind.WideArchPortal => "Geniş Geçit",
            _ => "Dolu"
        };

        private static string GetDir4Label(byte dir4) => (dir4 & 3) switch
        {
            0 => "+Z (Kuzey)",
            1 => "+X (Doğu)",
            2 => "-Z (Güney)",
            _ => "-X (Batı)"
        };

        private static string GetValidationIssueTurkish(byte issueCode) => issueCode switch
        {
            1 => "Su veya lav üzerinde temel kurulamaz!",
            2 => "Dik uçurumda temel kurulamaz!",
            3 => "Kaya / kırılmaz engel üzerinde temel kurulamaz!",
            4 => "Üst kat çıkması (>1.60m) alt desteksiz!",
            5 => "Önce en az 3.2m × 3.2m bir oda çizin.",
            _ => "Plan zemine uygun değil."
        };

        public IReadOnlyList<PlanElementEmit> EmittedElementsView => _emittedElements;
        public IReadOnlyList<PlanOpeningEmit> EmittedOpeningsView => _emittedOpenings;
        public IReadOnlyList<StructuredPlanEmit> DagEmitsView => _dagEmits;
        public float LastStampedBaseY { get; private set; }

        /// <summary>
        /// [F2] Secilen bina ekolu (Yigma Canti, Tas/Tugla, Betonarme, Celik Iskelet) icin 2 katli kanonik aile evi planini kurar.
        /// Tum _emittedElements, _emittedOpenings, _dagEmits ve 3B ekol hologramini tek geciste uretir (0-GC).
        /// </summary>
        public void BuildStagedSchoolBlueprint(
            BuildingSchoolPlanKind school,
            bool isSteelFrameVariant,
            Vector3 originPos,
            float yawDeg,
            Dictionary<(int cx, int cz), uint[]>? worldChunks,
            Stage1RigidTimberBridge? bridge = null,
            RoofStylePreset? preferredRoofStyle = null)
        {
            ClearAllNodes(keepUndoHistory: false);

            float refY = SampleGroundY(originPos.x, originPos.z, originPos.y, worldChunks);
            refY = Mathf.Max(originPos.y, refY);
            var probe = new TerrainProbeAdapter(worldChunks, refY);

            _selectedStarterPreset = StarterPresetKind.FamilyHouse2Story;
            _lastPresetLogName = StarterPresetKind.FamilyHouse2Story.ToString();
            _plannerYawDeg = yawDeg;

            ModularPlanGraph.StampStarterPreset(
                StarterPresetKind.FamilyHouse2Story,
                new NumVec2(originPos.x, originPos.z),
                yawDeg * Mathf.Deg2Rad,
                in probe);

            bool steelFlag = school == BuildingSchoolPlanKind.ReinforcedConcrete && isSteelFrameVariant;
            RoofStylePreset targetRoof = preferredRoofStyle ??
                (school == BuildingSchoolPlanKind.ReinforcedConcrete
                    ? RoofStylePreset.FlatTerrace
                    : RoofStylePreset.Gable);

            ModularPlanGraph.TrySetBuildingSchool(school);
            ModularPlanGraph.TrySetSteelFrameVariant(steelFlag);
            ModularPlanGraph.TrySetRoofStyle(targetRoof);

            _selectedRoofStyle = ModularPlanGraph.RoofStyle;
            _lastRoofBtnStyle = -1;
            _activeStoryIndex = Math.Max(0, ModularPlanGraph.StoryCount - 1);
            _selectedWallBayId = -1;
            _selectedWallEdgeIndex = -1;
            CancelActiveModularDrags();

            LastStampedBaseY = ModularPlanGraph.BaseGroundY;
            ApplyModularPlanToWorldNodes(bridge, worldChunks);
        }

        private static string GetDagLayerTurkishLabel(DagLayer layer) => layer switch
        {
            DagLayer.L0_FoundationPit => "Temel Çukuru",
            DagLayer.L1_Post => "Ana Direk",
            DagLayer.L2a_WallLog => "Duvar Kütüğü",
            DagLayer.L2b_FloorBeamOrPlate => "Kat Kirişi / Üst Yastık",
            DagLayer.L3_FloorDeckOrStair => "Döşeme Kalası",
            DagLayer.L4a_RidgeAndRafter => "Mertek / Mahya",
            DagLayer.L4b_RoofPlank => "Çatı Tahtası",
            DagLayer.L4c_RidgeCap => "Mahya Kapağı",
            _ => "Yapı Parçası"
        };
    }
}
#endif
