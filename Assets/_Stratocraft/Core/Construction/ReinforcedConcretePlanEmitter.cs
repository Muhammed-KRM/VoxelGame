#nullable enable
using System;
using System.Collections.Generic;
using System.Numerics;

namespace Stratocraft.Core.Construction
{
    /// <summary>
    /// 4. Ekol (Faz 3.4 / Paket 3C): Betonarme &amp; Celik Iskelet plan ureticisi (0-GC CSR DAG).
    /// - Betonarme Modu (!IsSteelFrameVariant):
    ///   L0_FoundationPit (grobeton + L-filiz donati pabucu, >= 0.70m) ->
    ///   Stage1_Posts (betonarme kolon + yan FormworkTimberBoard kalip) ->
    ///   Stage2_Walls (perde/dolgu duvar &amp; <= 6.40m betonarme lento/kiris) ->
    ///   Stage3_BeamsAndFloor (kat kirisleri + zorunlu TelescopicShoringProp dikme izgarasi + betonarme doseme + 1x2/1x1 merdivenler) ->
    ///   Stage4_RaftersAndRoof (teras/egimli cati elemanlari).
    /// - Celik Iskelet Modu (IsSteelFrameVariant == true):
    ///   Ankraj civata pabucu -> SteelHBeamColumn -> gecici SteelGuyWireBrace/SteelXBrace ruzgar gergisi ->
    ///   ana SteelHBeam kat kirisleri -> dikmesiz (0 TelescopicShoringProp) oluklu celik doseme panelleri -> cati makaslari &amp; merdivenler.
    /// </summary>
    public sealed class ReinforcedConcretePlanEmitter : IBuildingSchoolPlanEmitter
    {
        public const float FoundationPitDepthM = 1.60f;
        public const float FoundationSlabThicknessM = 0.50f;
        public const float FoundationStemWallHeightM = 1.10f;
        public const float GrobetonThicknessM = 0.10f;
        public const float CanonicalStoryHeightM = 2.95f;
        public const int MaxHighRiseStories = 24;
        public const int OutriggerFixedInterval = 4;
        public const float ParapetHeightM = 0.90f;
        public const float ColumnHalfWidthM = 0.20f;
        public const float SteelColumnHalfWidthM = 0.15f;
        public const float WallThicknessM = 0.28f;
        public const float CourseHeightM = 0.225f;
        public const float MaxBrickBlockLengthM = 0.45f;
        public const float MaxRaftSlabDimM = 2.70f;
        public const float FormworkThicknessM = 0.05f;
        public const float ShoringPropDiameterM = 0.12f;
        public const float SteelBraceDiameterM = 0.09f;
        public const float MaxConcreteSpanSegM = 6.40f;
        public const float ConcreteBeamDiameterM = 0.28f;
        public const float SteelBeamDiameterM = 0.24f;
        public const float ConcreteSlabThicknessM = 0.16f;
        public const float SteelDeckThicknessM = 0.07f;
        public const float DefaultTieBeamDiameterM = CanonicalCarpentrySpec.TieBeamDiameterM;
        public const float DefaultRafterDiameterM = CanonicalCarpentrySpec.RafterDiameterM;
        public const float CanonicalRcHouseWidthM = 7.20f;
        public const float CanonicalRcHouseDepthM = 5.40f;
        public const float CanonicalRcBaySpanXM = 3.60f;
        public const float CanonicalRcBaySpanZM = 2.70f;
        public const float MinDoorClearHeightM = 2.30f;

        private const int GridDim = ModularBuildingPlanGraph.GridDim;
        private const int VertexDim = ModularBuildingPlanGraph.VertexDim;
        private const int CellsPerStory = GridDim * GridDim;
        private const int HorizEdgesPerStory = GridDim * VertexDim;
        private const int VertEdgesPerStory = VertexDim * GridDim;
        private const int VerticesPerStory = VertexDim * VertexDim;
        private const int StairStepCount = 13;
        private const int MaxMergedSlabShortAxisCells = 5;
        private const int MaxRaftMergedAxisCells = 2;
        private const int MaxWallSegPerRow = 64;

        public BuildingSchoolPlanKind School => BuildingSchoolPlanKind.ReinforcedConcrete;

        /// <summary>
        /// false (varsayilan): Kalip + Donati + Beton + Teleskopik Dikme betonarme yapim yontemi.
        /// true: Ankraj pabucu + H-Profil Celik Kolon/Kiris + Capraz Gergi + Dikmesiz Oluklu Celik Doseme.
        /// </summary>
        public bool IsSteelFrameVariant { get; set; }

        public int LastEmittedFormworkCount { get; private set; }
        public int LastEmittedShoringPropCount { get; private set; }
        public int LastEmittedSteelBraceCount { get; private set; }

        // ==================== EMITMODULAR 0-GC ON-TAHSISLI TAMPONLAR ====================
        private int[] _postDagIds = new int[128];
        private int[] _postPitDagIds = new int[128];
        private int[] _postStoryDagIds = new int[512];
        private int[] _bayPlateDagIds = new int[512];
        private int[] _gableLastCourseDagByBay = new int[512];
        private int[] _gableLastCourseDagRightByBay = new int[512];
        private int[] _kingPostDagIds = new int[64];
        private int[] _ridgeDagIds = new int[64];
        private int[] _rafterDagIds = new int[512];
        private int[] _roofPlankDagIds = new int[2048];

        private readonly byte[] _floorCellMask = new byte[CellsPerStory];
        private readonly CornerChamferMask[] _floorCellChamfer = new CornerChamferMask[CellsPerStory];
        private readonly byte[] _stairCutMask = new byte[CellsPerStory];
        private readonly int[] _horizBeamDag = new int[HorizEdgesPerStory];
        private readonly int[] _vertBeamDag = new int[VertEdgesPerStory];
        private readonly byte[] _horizBeamBlockedByStair = new byte[HorizEdgesPerStory];
        private readonly byte[] _vertBeamBlockedByStair = new byte[VertEdgesPerStory];
        private readonly int[] _vertPostDag = new int[VerticesPerStory];
        private readonly int[] _shoringGridDag = new int[VerticesPerStory];
        private readonly int[] _foundationCellDag = new int[CellsPerStory];
        private readonly byte[] _slabMergeVisited = new byte[CellsPerStory];
        private readonly int[] _slabBeamParentsScratch = new int[128];
        private readonly int[] _slabPropParentsScratch = new int[128];

        private readonly float[] _prevWallSegT0 = new float[MaxWallSegPerRow];
        private readonly float[] _prevWallSegT1 = new float[MaxWallSegPerRow];
        private readonly int[] _prevWallSegDag = new int[MaxWallSegPerRow];
        private readonly float[] _curWallSegT0 = new float[MaxWallSegPerRow];
        private readonly float[] _curWallSegT1 = new float[MaxWallSegPerRow];
        private readonly int[] _curWallSegDag = new int[MaxWallSegPerRow];
        private readonly int[] _ridgeJointDagScratch = new int[32];

        private BeamRecord[] _storyBeams = new BeamRecord[512];
        private int _storyBeamCount;
        private RidgeSegmentRecord[] _ridgeSegs = new RidgeSegmentRecord[128];
        private int _ridgeSegCount;
        private RafterSegmentRecord[] _rafterSegs = new RafterSegmentRecord[1024];
        private int _rafterSegCount;

        private SynthesizedColumnSpec[] _synthCols = new SynthesizedColumnSpec[128];
        private int _synthColCount;
        private int[] _colFirstFormDag = new int[512];
        private readonly int[] _vertexToSynthCol = new int[VerticesPerStory];
        private readonly byte[] _storyVertexHasCol = new byte[ModularBuildingPlanGraph.MaxStories * VerticesPerStory];
        private readonly byte[] _rcColAxisX = new byte[VertexDim];
        private readonly byte[] _rcColAxisZ = new byte[VertexDim];
        private readonly byte[] _storyNodeMask = new byte[ModularBuildingPlanGraph.MaxStories * VerticesPerStory];
        private readonly byte[] _needGirderVx = new byte[VertexDim];
        private readonly byte[] _needGirderVz = new byte[VertexDim];
        private readonly float[] _baySplitT = new float[16];
        private readonly int[] _baySplitCol = new int[16];

        private struct SynthesizedColumnSpec
        {
            public short Vx;
            public short Vz;
            public Vector2 LocalXZ;
            public Vector2 WorldXZ;
            public float GroundY;
            public float BaseY;
            public float TopY;
            public float PlannedEmbedDepthM;
            public byte MinStory;
            public byte MaxStory;
            public bool IsGrounded;
            public bool IsBuiltLocked;
        }

        private struct SubBaySlice
        {
            public ModularWallBay Bay;
            public int ColIdxA;
            public int ColIdxB;
        }

        private struct BeamRecord
        {
            public int StoryIndex;
            public int WallBayId;
            public int DagId;
            public Vector2 LocalA;
            public Vector2 LocalB;
            public float Y;
        }

        private struct RidgeSegmentRecord
        {
            public int RidgeId;
            public int DagId;
            public Vector3 StartLocal;
            public Vector3 EndLocal;
        }

        private struct RafterSegmentRecord
        {
            public int RafterId;
            public int DagId;
            public Vector3 BottomLocal;
            public Vector3 TopLocal;
        }

        [ThreadStatic] private static List<(Vector2 A, Vector2 B)>? _tsClippedSegs;
        [ThreadStatic] private static List<float>? _tsClipHits;
        [ThreadStatic] private static List<float>? _tsClipUniq;

        private static List<(Vector2 A, Vector2 B)> AcquireClippedSegs() => _tsClippedSegs ??= new List<(Vector2 A, Vector2 B)>(8);
        private static List<float> AcquireClipHits() => _tsClipHits ??= new List<float>(16);
        private static List<float> AcquireClipUniq() => _tsClipUniq ??= new List<float>(16);

        // =========================================================================
        // GERIYE DONUK UYUMLU HOUSEPLANGRAPH YAYIMI (BETONARME / CELIK ISKELET)
        // =========================================================================

        /// <summary>
        /// Geriye donuk HousePlanGraph icin ferah 7.20m x 5.40m (2x2 bay: 3.60m x 2.70m) 2 katli kanonik Betonarme ev plani kurar.
        /// </summary>
        public static void ConfigureCanonicalTwoStoryHousePlan(
            HousePlanGraph graph,
            Vector2 centerXZ,
            float baseGroundY = 0f)
        {
            if (graph == null) return;
            Vector2 half = new Vector2(CanonicalRcHouseWidthM * 0.5f, CanonicalRcHouseDepthM * 0.5f);
            graph.School = BuildingSchoolPlanKind.ReinforcedConcrete;
            graph.CreateFromTwoCorners(centerXZ - half, centerXZ + half, FootprintPreset.Rectangle4, baseGroundY);
            graph.SetStoryCount(2);
            graph.SetRoofStyle(RoofStylePreset.FlatTerrace);
        }

        public void Emit(
            HousePlanGraph graph,
            List<PlanElementEmit> outElements,
            List<PlanCoverageZoneSpec> outCoverageZones,
            List<PlanOpeningEmit> outOpenings)
        {
            outElements.Clear();
            outCoverageZones.Clear();
            outOpenings.Clear();
            LastEmittedFormworkCount = 0;
            LastEmittedShoringPropCount = 0;
            LastEmittedSteelBraceCount = 0;

            if (graph == null || graph.Vertices.Count == 0) return;

            bool steel = IsSteelFrameVariant;
            float colHalfW = steel ? SteelColumnHalfWidthM : ColumnHalfWidthM;
            float beamDiam = steel ? SteelBeamDiameterM : ConcreteBeamDiameterM;
            float beamHalfH = beamDiam * 0.5f;
            float beamHalfW = steel ? beamHalfH : colHalfW;
            float deckThick = steel ? SteelDeckThicknessM : ConcreteSlabThicknessM;
            float storyH = MathF.Max(2.85f, graph.StoryHeightM);
            int storyCount = System.Math.Max(1, graph.StoryCount);
            Quaternion qYaw = Quaternion.CreateFromAxisAngle(Vector3.UnitY, graph.PrimaryYawRad);
            Vector2 fAxis = new Vector2(MathF.Sin(graph.PrimaryYawRad), MathF.Cos(graph.PrimaryYawRad));
            Vector2 rAxis = new Vector2(fAxis.Y, -fAxis.X);

            if (steel)
            {
                for (int i = 0; i < graph.Columns.Count; i++)
                {
                    PlanColumnSpec col = graph.Columns[i];
                    bool isGroundedCol = col.BaseY <= graph.BaseGroundY + 0.25f;
                    int colStory = isGroundedCol
                        ? 0
                        : System.Math.Max(1, (int)MathF.Round((col.BaseY - graph.BaseGroundY) / MathF.Max(0.5f, storyH)));
                    PlanBuildStage colStage = colStory == 0
                        ? PlanBuildStage.Stage1_Posts
                        : PlanBuildStage.Stage3_BeamsAndFloor;
                    float embed = isGroundedCol ? FoundationPitDepthM : 0f;
                    float h = MathF.Max(0.50f, (col.TopY - col.BaseY) + embed);
                    float cy = (col.BaseY - embed) + h * 0.5f;
                    outElements.Add(new PlanElementEmit
                    {
                        Kind = PlanElementKind.SteelHColumn,
                        Stage = colStage,
                        StoryIndex = colStory,
                        WallBayId = 0,
                        Position = new Vector3(col.PositionXZ.X, cy, col.PositionXZ.Y),
                        Rotation = qYaw,
                        LengthM = h,
                        DiameterM = colHalfW * 2f,
                        HalfExtents = new Vector3(colHalfW, h * 0.5f, colHalfW),
                        IsGrounded = isGroundedCol,
                        IsBuiltLocked = false
                    });
                }

                int legacyBayId = 1;
                for (int s = 0; s < storyCount; s++)
                {
                    float storyBaseY = graph.BaseGroundY + s * storyH;
                    for (int e = 0; e < graph.ExteriorEdges.Count; e++)
                    {
                        PlanWallEdge edge = graph.ExteriorEdges[e];
                        if (edge.VertexA < 0 || edge.VertexA >= graph.Vertices.Count ||
                            edge.VertexB < 0 || edge.VertexB >= graph.Vertices.Count) continue;

                        Vector2 pA = graph.Vertices[edge.VertexA].Position;
                        Vector2 pB = graph.Vertices[edge.VertexB].Position;
                        bool hasDoorOnStory = (s == 0) && edge.HasDoor;
                        EmitLegacyWallWithOpenings(
                            pA, pB,
                            storyBaseY, storyH, s,
                            hasDoorOnStory, edge.DoorWidthM, edge.WindowCount,
                            edge.IsBuiltLocked, colHalfW, beamHalfH, deckThick, steel: true,
                            ref legacyBayId, outElements, outOpenings);
                    }

                    float topBeamY = storyBaseY + storyH;
                    for (int e = 0; e < graph.ExteriorEdges.Count; e++)
                    {
                        PlanWallEdge edge = graph.ExteriorEdges[e];
                        if (edge.VertexA < 0 || edge.VertexA >= graph.Vertices.Count ||
                            edge.VertexB < 0 || edge.VertexB >= graph.Vertices.Count) continue;

                        EmitSegmentedGirderBeam(
                            graph.Vertices[edge.VertexA].Position,
                            graph.Vertices[edge.VertexB].Position,
                            topBeamY, s, edge.IsBuiltLocked, beamDiam, beamHalfW, outElements);
                    }
                }

                for (int iw = 0; iw < graph.InteriorWalls.Count; iw++)
                {
                    PlanInteriorWall wall = graph.InteriorWalls[iw];
                    if (wall.StoryIndex >= storyCount) continue;
                    float baseY = graph.BaseGroundY + wall.StoryIndex * storyH;
                    EmitLegacyWallWithOpenings(
                        wall.Start, wall.End,
                        baseY, storyH, wall.StoryIndex,
                        wall.HasDoor, wall.DoorWidthM, windowCount: 0,
                        isLocked: false, colHalfW, beamHalfH, deckThick, steel: true,
                        ref legacyBayId, outElements, outOpenings);
                }

                if (graph.IsPolygonClosed && graph.Vertices.Count >= 3)
                {
                    EmitLegacyInteriorFloorAndRoof(graph, fAxis, rAxis, beamDiam, steel: true, outElements, outCoverageZones);
                }
                return;
            }

            // BETONARME (!steel): Tam olcekli radye temel, her katta kose + cevre + ic aks ConcreteColumn (+ RebarCage + 4x FormworkPanel),
            // kesintisiz cevre/ic aks FloorBeam hatillari, ConcreteSlabDeck kat/teras plaklari ve kolonlar arasi temiz MasonryWallBlock dolgu.
            EmitCompleteReinforcedConcreteHousePlanGraph(
                graph, qYaw, fAxis, rAxis, storyCount, storyH, colHalfW, beamDiam, beamHalfH, beamHalfW, deckThick,
                outElements, outCoverageZones, outOpenings);
        }

        // =========================================================================
        // KANONIK MODULER BETONARME & CELIK ISKELET URETICISI (FAZ 3.4 — 0-GC)
        // =========================================================================

        public void EmitModular(
            ModularBuildingPlanGraph graph,
            ModularRoofFramingSolver roofSolver,
            ModularRoofFramingResult roofResult,
            List<PlanElementEmit> outElements,
            List<PlanCoverageZoneSpec> outCoverageZones,
            List<PlanOpeningEmit> outOpenings,
            List<PlannerMacroVolume> outMacroVolumes,
            List<StructuredPlanEmit> outDagEmits,
            List<DagEdgePair> outDagEdges)
        {
            outElements.Clear();
            outCoverageZones.Clear();
            outOpenings.Clear();
            outMacroVolumes.Clear();
            outDagEmits.Clear();
            outDagEdges.Clear();
            LastEmittedFormworkCount = 0;
            LastEmittedShoringPropCount = 0;
            LastEmittedSteelBraceCount = 0;

            if (graph == null)
            {
                roofResult?.Clear();
                return;
            }

            if (graph.WallBays.Count == 0 && graph.OccupiedCells.Count == 0)
            {
                roofResult?.Clear();
                return;
            }

            bool hasOccupiedRoom = graph.OccupiedCells.Count > 0;
            if (hasOccupiedRoom && roofSolver != null && roofResult != null)
            {
                roofSolver.Solve(graph, roofResult);
            }
            else
            {
                roofResult?.Clear();
            }

            bool steel = IsSteelFrameVariant;
            float colHalfW = steel ? SteelColumnHalfWidthM : ColumnHalfWidthM;
            float beamDiam = steel ? SteelBeamDiameterM : ConcreteBeamDiameterM;

            Quaternion qYaw = Quaternion.CreateFromAxisAngle(Vector3.UnitY, graph.PrimaryYawRad);
            _storyBeamCount = 0;
            _ridgeSegCount = 0;
            _rafterSegCount = 0;

            SynthesizeColumnsForModularZeroGc(graph, steel);
            int postCount = _synthColCount;
            int postStorySlots = ModularBuildingPlanGraph.MaxStories * System.Math.Max(1, postCount);
            EnsureIntCapacity(ref _postDagIds, postCount);
            EnsureIntCapacity(ref _postPitDagIds, postCount);
            EnsureIntCapacity(ref _postStoryDagIds, postStorySlots);
            EnsureIntCapacity(ref _colFirstFormDag, postStorySlots);
            Array.Fill(_postDagIds, -1, 0, postCount);
            Array.Fill(_postPitDagIds, -1, 0, postCount);
            Array.Fill(_postStoryDagIds, -1, 0, postStorySlots);
            Array.Fill(_colFirstFormDag, -1, 0, postStorySlots);
            Array.Fill(_vertPostDag, -1, 0, VerticesPerStory);
            Array.Fill(_foundationCellDag, -1, 0, CellsPerStory);

            int maxBayId = graph.WallBays.Count;
            for (int i = 0; i < graph.WallBays.Count; i++)
            {
                if (graph.WallBays[i].BayId > maxBayId) maxBayId = graph.WallBays[i].BayId;
            }
            EnsureIntCapacity(ref _bayPlateDagIds, maxBayId + 1);
            EnsureIntCapacity(ref _gableLastCourseDagByBay, maxBayId + 1);
            EnsureIntCapacity(ref _gableLastCourseDagRightByBay, maxBayId + 1);
            Array.Fill(_bayPlateDagIds, -1, 0, maxBayId + 1);
            Array.Fill(_gableLastCourseDagByBay, -1, 0, maxBayId + 1);
            Array.Fill(_gableLastCourseDagRightByBay, -1, 0, maxBayId + 1);

            float cellM = ModularBuildingPlanGraph.HalfModuleM;
            float beamHalfH = beamDiam * 0.5f;
            float deckThick = steel ? SteelDeckThicknessM : ConcreteSlabThicknessM;

            // 1A) Betonarme (!steel) & Celik Iskelet (steel): Kazilmis Radye/Ankraj Temel betonu (ConcreteFoundationSlab, IsGrounded = true)
            if (hasOccupiedRoom && !steel)
            {
                EmitMonolithicRaftFoundationSlabs(
                    graph, cellM, colHalfW, qYaw,
                    outElements, outMacroVolumes, outDagEmits, outDagEdges);
            }
            else if (hasOccupiedRoom)
            {
                float slabHalfH = FoundationSlabThicknessM * 0.5f;
                float slabCenterY = graph.BaseGroundY - slabHalfH;
                Vector3 rightW = Vector3.Transform(Vector3.UnitX, qYaw);
                Vector3 fwdW = Vector3.Transform(Vector3.UnitZ, qYaw);
                Quaternion rotEdgeX = CreateBasisRotation(fwdW, rightW, Vector3.UnitY);
                Quaternion rotEdgeZ = CreateBasisRotation(-rightW, fwdW, Vector3.UnitY);
                Quaternion rebarRotX = CreateFromToUp(rightW);
                Quaternion rebarRotZ = CreateFromToUp(fwdW);
                float extOut = steel ? 0f : colHalfW;
                const float raftSeam = 0.006f;

                for (int gz = 0; gz < GridDim; gz++)
                {
                    for (int gx = 0; gx < GridDim; gx++)
                    {
                        if (!graph.IsCellOccupiedLocalIndex(0, gx, gz)) continue;
                        bool southOcc = gz > 0 && graph.IsCellOccupiedLocalIndex(0, gx, gz - 1);
                        bool northOcc = gz + 1 < GridDim && graph.IsCellOccupiedLocalIndex(0, gx, gz + 1);
                        bool westOcc = gx > 0 && graph.IsCellOccupiedLocalIndex(0, gx - 1, gz);
                        bool eastOcc = gx + 1 < GridDim && graph.IsCellOccupiedLocalIndex(0, gx + 1, gz);

                        float x0 = (gx + graph.GridOriginX) * cellM - (westOcc ? -raftSeam * 0.5f : extOut);
                        float x1 = (gx + 1 + graph.GridOriginX) * cellM + (eastOcc ? -raftSeam * 0.5f : extOut);
                        float z0 = (gz + graph.GridOriginZ) * cellM - (southOcc ? -raftSeam * 0.5f : extOut);
                        float z1 = (gz + 1 + graph.GridOriginZ) * cellM + (northOcc ? -raftSeam * 0.5f : extOut);
                        float cx = (x0 + x1) * 0.5f;
                        float cz = (z0 + z1) * 0.5f;
                        float slabW = x1 - x0;
                        float slabD = z1 - z0;

                        Vector3 slabPos = graph.LocalToWorld3D(new Vector3(cx, slabCenterY, cz));
                        Vector3 slabHe = new Vector3(slabW * 0.5f, slabHalfH, slabD * 0.5f);

                        int raftPitDag = AppendVirtualDagNode(
                            outDagEmits,
                            DagLayer.L0_FoundationPit,
                            PlanElementKind.ConcreteFoundationSlab,
                            DagRequiredTool.Shovel,
                            storyIndex: 0,
                            wallBayId: 0,
                            courseIndex: 0,
                            worldPosition: new Vector3(slabPos.X, graph.BaseGroundY, slabPos.Z),
                            targetLengthM: MathF.Max(slabW, slabD),
                            plannedEmbedDepthM: FoundationPitDepthM,
                            needsPostGrooveOrMortise: false);

                        int lastEdgeFormDag = -1;
                        int rebarX = -1;
                        int rebarZ = -1;

                        if (!steel)
                        {
                            // Radye temel cevre kenar kalibi (FormworkPanel)
                            for (int side = 0; side < 4; side++)
                            {
                                bool neighborOcc = side switch
                                {
                                    0 => southOcc,
                                    1 => northOcc,
                                    2 => westOcc,
                                    _ => eastOcc
                                };
                                if (neighborOcc) continue;

                                float edgeLen = side < 2 ? slabW : slabD;
                                Vector3 localEdgePos = side switch
                                {
                                    0 => new Vector3(cx, slabCenterY, z0 - FormworkThicknessM * 0.5f),
                                    1 => new Vector3(cx, slabCenterY, z1 + FormworkThicknessM * 0.5f),
                                    2 => new Vector3(x0 - FormworkThicknessM * 0.5f, slabCenterY, cz),
                                    _ => new Vector3(x1 + FormworkThicknessM * 0.5f, slabCenterY, cz)
                                };
                                Quaternion edgeRot = side < 2 ? rotEdgeX : rotEdgeZ;
                                Vector3 edgePos = graph.LocalToWorld3D(localEdgePos);
                                Vector3 edgeHe = new Vector3(FormworkThicknessM * 0.5f, edgeLen * 0.5f, FoundationSlabThicknessM * 0.5f);

                                int edgeFormDag = AppendPhysicalElementAndDag(
                                    outElements,
                                    outDagEmits,
                                    new PlanElementEmit
                                    {
                                        Kind = PlanElementKind.FormworkPanel,
                                        Stage = PlanBuildStage.Stage1_Posts,
                                        StoryIndex = 0,
                                        WallBayId = 0,
                                        Position = edgePos,
                                        Rotation = edgeRot,
                                        LengthM = edgeLen,
                                        DiameterM = FoundationSlabThicknessM,
                                        HalfExtents = edgeHe,
                                        IsGrounded = true,
                                        IsBuiltLocked = false
                                    },
                                    DagLayer.L1_Post,
                                    DagRequiredTool.FormworkAndProps,
                                    courseIndex: side,
                                    plannedEmbedDepthM: 0f,
                                    needsPostGrooveOrMortise: false);

                                outMacroVolumes.Add(new PlannerMacroVolume
                                {
                                    Position = edgePos,
                                    Rotation = edgeRot,
                                    HalfExtents = edgeHe,
                                    Kind = PlanElementKind.FormworkPanel,
                                    Stage = PlanBuildStage.Stage1_Posts,
                                    StoryIndex = 0,
                                    IsCylinder = false
                                });

                                AddDagEdge(outDagEdges, raftPitDag, edgeFormDag);
                                lastEdgeFormDag = edgeFormDag;
                                LastEmittedFormworkCount++;
                            }

                            // Radye temel alt/ust celik donati hasir izgarasi (RebarCage)
                            float rebarLenX = MathF.Max(0.24f, slabW - 0.12f);
                            float rebarLenZ = MathF.Max(0.24f, slabD - 0.12f);
                            Vector3 rebarHeX = new Vector3(0.04f, rebarLenX * 0.5f, 0.04f);
                            Vector3 rebarHeZ = new Vector3(0.04f, rebarLenZ * 0.5f, 0.04f);
                            Vector3 rPosX = slabPos + Vector3.UnitY * 0.02f;
                            Vector3 rPosZ = slabPos - Vector3.UnitY * 0.02f;

                            rebarX = AppendPhysicalElementAndDag(
                                outElements,
                                outDagEmits,
                                new PlanElementEmit
                                {
                                    Kind = PlanElementKind.RebarCage,
                                    Stage = PlanBuildStage.Stage1_Posts,
                                    StoryIndex = 0,
                                    WallBayId = 0,
                                    Position = rPosX,
                                    Rotation = rebarRotX,
                                    LengthM = rebarLenX,
                                    DiameterM = 0.08f,
                                    HalfExtents = rebarHeX,
                                    IsGrounded = true,
                                    IsBuiltLocked = false
                                },
                                DagLayer.L1_Post,
                                DagRequiredTool.RebarBundle,
                                courseIndex: 0,
                                plannedEmbedDepthM: 0f,
                                needsPostGrooveOrMortise: false);

                            rebarZ = AppendPhysicalElementAndDag(
                                outElements,
                                outDagEmits,
                                new PlanElementEmit
                                {
                                    Kind = PlanElementKind.RebarCage,
                                    Stage = PlanBuildStage.Stage1_Posts,
                                    StoryIndex = 0,
                                    WallBayId = 0,
                                    Position = rPosZ,
                                    Rotation = rebarRotZ,
                                    LengthM = rebarLenZ,
                                    DiameterM = 0.08f,
                                    HalfExtents = rebarHeZ,
                                    IsGrounded = true,
                                    IsBuiltLocked = false
                                },
                                DagLayer.L1_Post,
                                DagRequiredTool.RebarBundle,
                                courseIndex: 1,
                                plannedEmbedDepthM: 0f,
                                needsPostGrooveOrMortise: false);

                            outMacroVolumes.Add(new PlannerMacroVolume
                            {
                                Position = rPosX,
                                Rotation = rebarRotX,
                                HalfExtents = rebarHeX,
                                Kind = PlanElementKind.RebarCage,
                                Stage = PlanBuildStage.Stage1_Posts,
                                StoryIndex = 0,
                                IsCylinder = true
                            });
                            outMacroVolumes.Add(new PlannerMacroVolume
                            {
                                Position = rPosZ,
                                Rotation = rebarRotZ,
                                HalfExtents = rebarHeZ,
                                Kind = PlanElementKind.RebarCage,
                                Stage = PlanBuildStage.Stage1_Posts,
                                StoryIndex = 0,
                                IsCylinder = true
                            });

                            AddDagEdge(outDagEdges, raftPitDag, rebarX);
                            AddDagEdge(outDagEdges, raftPitDag, rebarZ);
                            if (lastEdgeFormDag >= 0)
                            {
                                AddDagEdge(outDagEdges, lastEdgeFormDag, rebarX);
                                AddDagEdge(outDagEdges, lastEdgeFormDag, rebarZ);
                            }
                        }

                        int raftSlabDag = AppendPhysicalElementAndDag(
                            outElements,
                            outDagEmits,
                            new PlanElementEmit
                            {
                                Kind = PlanElementKind.ConcreteFoundationSlab,
                                Stage = PlanBuildStage.Stage1_Posts,
                                StoryIndex = 0,
                                WallBayId = 0,
                                Position = slabPos,
                                Rotation = qYaw,
                                LengthM = slabW,
                                DiameterM = slabD,
                                HalfExtents = slabHe,
                                IsGrounded = true,
                                IsBuiltLocked = false
                            },
                            DagLayer.L1_Post,
                            DagRequiredTool.ConcretePourBucket,
                            courseIndex: 0,
                            plannedEmbedDepthM: FoundationPitDepthM,
                            needsPostGrooveOrMortise: false);

                        outMacroVolumes.Add(new PlannerMacroVolume
                        {
                            Position = slabPos,
                            Rotation = qYaw,
                            HalfExtents = slabHe,
                            Kind = PlanElementKind.ConcreteFoundationSlab,
                            Stage = PlanBuildStage.Stage1_Posts,
                            StoryIndex = 0,
                            IsCylinder = false
                        });

                        AddDagEdge(outDagEdges, raftPitDag, raftSlabDag);
                        if (rebarX >= 0) AddDagEdge(outDagEdges, rebarX, raftSlabDag);
                        if (rebarZ >= 0) AddDagEdge(outDagEdges, rebarZ, raftSlabDag);
                        _foundationCellDag[gz * GridDim + gx] = raftSlabDag;
                    }
                }
            }

            // 1B) Tasiyici Kolonlar (kat kademeli lift yayimi — StoryIndex 0 zemin, 1+ ust katlar):
            //     Betonarme (!steel): Her katta kose + cevre + ic aks kolonlari, radye/doseme ustunden hatil kiris altina (beam soffit) kadar kesintisiz,
            //     her biri eslesmis RebarCage + 4 sokulebilir FormworkPanel ahsap kalip yuzu ile!
            //     Celik Iskelet (steel): L0_FoundationPit -> SteelHColumn (kalipsiz)
            for (int i = 0; i < postCount; i++)
            {
                SynthesizedColumnSpec post = _synthCols[i];
                int minStory = System.Math.Clamp((int)post.MinStory, 0, ModularBuildingPlanGraph.MaxStories - 1);
                int maxStory = System.Math.Clamp(System.Math.Max(minStory, (int)post.MaxStory), 0, ModularBuildingPlanGraph.MaxStories - 1);
                bool hasGroundLift = post.IsGrounded && minStory == 0;
                float embedDepth = hasGroundLift
                    ? MathF.Max(FoundationPitDepthM, post.PlannedEmbedDepthM)
                    : 0f;

                PlanElementKind colKind = steel ? PlanElementKind.SteelHColumn : PlanElementKind.ConcreteColumn;
                DagRequiredTool colTool = steel ? DagRequiredTool.SteelBeamAndWrench : DagRequiredTool.ConcretePourBucket;
                float anchorGroundY = MathF.Min(graph.BaseGroundY, post.GroundY);

                int pitDagId = -1;
                if (hasGroundLift)
                {
                    pitDagId = AppendVirtualDagNode(
                        outDagEmits,
                        DagLayer.L0_FoundationPit,
                        colKind,
                        DagRequiredTool.Shovel,
                        storyIndex: 0,
                        wallBayId: 0,
                        courseIndex: 0,
                        worldPosition: new Vector3(post.WorldXZ.X, anchorGroundY, post.WorldXZ.Y),
                        targetLengthM: embedDepth,
                        plannedEmbedDepthM: embedDepth,
                        needsPostGrooveOrMortise: false);
                }

                _postPitDagIds[i] = pitDagId;
                int raftParentDag = FindNearestFoundationSlabDag(graph, post.LocalXZ);
                int prevLiftColDag = pitDagId >= 0 ? pitDagId : raftParentDag;
                Vector3 rightW = Vector3.Transform(Vector3.UnitX, qYaw);
                Vector3 fwdW = Vector3.Transform(Vector3.UnitZ, qYaw);

                for (int sLift = minStory; sLift <= maxStory; sLift++)
                {
                    bool isGroundLift = hasGroundLift && sLift == 0;
                    PlanBuildStage liftStage = sLift == 0
                        ? PlanBuildStage.Stage1_Posts
                        : PlanBuildStage.Stage3_BeamsAndFloor;

                    float storyFloorY = graph.BaseGroundY + sLift * graph.StoryHeightM;
                    float storyCeilY = graph.BaseGroundY + (sLift + 1) * graph.StoryHeightM;

                    float baseY;
                    float topY;
                    if (!steel)
                    {
                        // Betonarme: Zemin kolon pabuclari kazili temelden hatil kiris altina (beam soffit),
                        // Ust kat (Story >= 1) kolonlari ise kat tabliyesi (ConcreteSlabDeck) ustunden o katin hatil kiris altina kadar kesintisiz cikar!
                        baseY = isGroundLift
                            ? (anchorGroundY - embedDepth)
                            : (storyFloorY + beamHalfH + deckThick);
                        topY = MathF.Max(baseY + 0.50f, storyCeilY - beamHalfH);
                    }
                    else
                    {
                        baseY = isGroundLift
                            ? (post.GroundY - embedDepth)
                            : (sLift == minStory ? MathF.Max(post.BaseY, storyFloorY) : storyFloorY);
                        topY = sLift == maxStory
                            ? MathF.Max(baseY + 0.50f, post.TopY)
                            : MathF.Max(baseY + 0.50f, MathF.Min(post.TopY, storyCeilY));
                    }

                    float len = MathF.Max(0.50f, topY - baseY);
                    float midY = baseY + len * 0.5f;
                    Vector3 colPos = new Vector3(post.WorldXZ.X, midY, post.WorldXZ.Y);
                    Vector3 colHe = new Vector3(colHalfW, len * 0.5f, colHalfW);

                    int prereqDag = prevLiftColDag;
                    if (!steel)
                    {
                        if (isGroundLift)
                        {
                            float pierBotY = anchorGroundY - FoundationPitDepthM;
                            float pierTopY = anchorGroundY - FoundationSlabThicknessM;
                            float pierH = MathF.Max(0.20f, pierTopY - pierBotY);
                            float pierHalfW = colHalfW * 1.50f;
                            Vector3 pierPos = new Vector3(post.WorldXZ.X, 0.5f * (pierBotY + pierTopY), post.WorldXZ.Y);
                            Vector3 pierHe = new Vector3(pierHalfW, pierH * 0.5f, pierHalfW);
                            int pierDagId = AppendPhysicalElementAndDag(
                                outElements,
                                outDagEmits,
                                new PlanElementEmit
                                {
                                    Kind = PlanElementKind.ConcreteFoundationSlab,
                                    Stage = PlanBuildStage.Stage1_Posts,
                                    StoryIndex = 0,
                                    WallBayId = 0,
                                    Position = pierPos,
                                    Rotation = qYaw,
                                    LengthM = pierHalfW * 2f,
                                    DiameterM = pierH,
                                    HalfExtents = pierHe,
                                    IsGrounded = true,
                                    IsBuiltLocked = post.IsBuiltLocked
                                },
                                DagLayer.L1_Post,
                                DagRequiredTool.ConcretePourBucket,
                                courseIndex: 0,
                                plannedEmbedDepthM: FoundationPitDepthM,
                                needsPostGrooveOrMortise: false);

                            outMacroVolumes.Add(new PlannerMacroVolume
                            {
                                Position = pierPos,
                                Rotation = qYaw,
                                HalfExtents = pierHe,
                                Kind = PlanElementKind.ConcreteFoundationSlab,
                                Stage = PlanBuildStage.Stage1_Posts,
                                StoryIndex = 0,
                                IsCylinder = false
                            });

                            if (pitDagId >= 0) AddDagEdge(outDagEdges, pitDagId, pierDagId);
                            if (raftParentDag >= 0 && raftParentDag != pitDagId)
                            {
                                AddDagEdge(outDagEdges, raftParentDag, pierDagId);
                            }
                            prereqDag = pierDagId;
                        }

                        float formBaseY = isGroundLift ? anchorGroundY : baseY;
                        float formH = MathF.Max(0.45f, topY - formBaseY);
                        float formMidY = formBaseY + formH * 0.5f;
                        Vector3 colCenter = new Vector3(post.WorldXZ.X, formMidY, post.WorldXZ.Y);

                        int colForm0 = -1, colForm1 = -1, colForm2 = -1, colForm3 = -1;
                        for (int side = 0; side < 4; side++)
                        {
                            float offsetDist = colHalfW + FormworkThicknessM * 0.5f;
                            Vector3 formPos = side switch
                            {
                                0 => colCenter + rightW * offsetDist,
                                1 => colCenter - rightW * offsetDist,
                                2 => colCenter + fwdW * offsetDist,
                                _ => colCenter - fwdW * offsetDist
                            };
                            Vector3 formHe = side < 2
                                ? new Vector3(FormworkThicknessM * 0.5f, formH * 0.5f, colHalfW)
                                : new Vector3(colHalfW + FormworkThicknessM, formH * 0.5f, FormworkThicknessM * 0.5f);

                            int formDagId = AppendPhysicalElementAndDag(
                                outElements,
                                outDagEmits,
                                new PlanElementEmit
                                {
                                    Kind = PlanElementKind.FormworkPanel,
                                    Stage = liftStage,
                                    StoryIndex = sLift,
                                    WallBayId = 0,
                                    Position = formPos,
                                    Rotation = qYaw,
                                    LengthM = formH,
                                    DiameterM = colHalfW * 2f,
                                    HalfExtents = formHe,
                                    IsGrounded = false,
                                    IsBuiltLocked = post.IsBuiltLocked
                                },
                                DagLayer.L1_Post,
                                DagRequiredTool.FormworkAndProps,
                                courseIndex: side,
                                plannedEmbedDepthM: 0f,
                                needsPostGrooveOrMortise: false);

                            outMacroVolumes.Add(new PlannerMacroVolume
                            {
                                Position = formPos,
                                Rotation = qYaw,
                                HalfExtents = formHe,
                                Kind = PlanElementKind.FormworkPanel,
                                Stage = liftStage,
                                StoryIndex = sLift,
                                IsCylinder = false
                            });

                            if (prevLiftColDag >= 0) AddDagEdge(outDagEdges, prevLiftColDag, formDagId);
                            if (isGroundLift && raftParentDag >= 0 && raftParentDag != prevLiftColDag)
                            {
                                AddDagEdge(outDagEdges, raftParentDag, formDagId);
                            }
                            if (side == 0) colForm0 = formDagId;
                            else if (side == 1) colForm1 = formDagId;
                            else if (side == 2) colForm2 = formDagId;
                            else colForm3 = formDagId;
                            LastEmittedFormworkCount++;
                        }

                        _colFirstFormDag[sLift * postCount + i] = colForm0;

                        float rebarBotY = isGroundLift ? (baseY + 0.04f) : (baseY + 0.02f);
                        float rebarTopY = topY - 0.02f;
                        float rebarLen = MathF.Max(0.42f, rebarTopY - rebarBotY);
                        Vector3 rebarPos = new Vector3(post.WorldXZ.X, (rebarBotY + rebarTopY) * 0.5f, post.WorldXZ.Y);
                        Vector3 rebarHe = new Vector3(colHalfW * 0.65f, rebarLen * 0.5f, colHalfW * 0.65f);
                        int rebarDagId = AppendPhysicalElementAndDag(
                            outElements,
                            outDagEmits,
                            new PlanElementEmit
                            {
                                Kind = PlanElementKind.RebarCage,
                                Stage = liftStage,
                                StoryIndex = sLift,
                                WallBayId = 0,
                                Position = rebarPos,
                                Rotation = qYaw,
                                LengthM = rebarLen,
                                DiameterM = colHalfW * 1.30f,
                                HalfExtents = rebarHe,
                                IsGrounded = isGroundLift,
                                IsBuiltLocked = post.IsBuiltLocked
                            },
                            DagLayer.L1_Post,
                            DagRequiredTool.RebarBundle,
                            courseIndex: 1,
                            plannedEmbedDepthM: 0f,
                            needsPostGrooveOrMortise: false);

                        outMacroVolumes.Add(new PlannerMacroVolume
                        {
                            Position = rebarPos,
                            Rotation = qYaw,
                            HalfExtents = rebarHe,
                            Kind = PlanElementKind.RebarCage,
                            Stage = liftStage,
                            StoryIndex = sLift,
                            IsCylinder = true
                        });

                        AddDagEdge(outDagEdges, colForm0, rebarDagId);
                        AddDagEdge(outDagEdges, colForm1, rebarDagId);
                        AddDagEdge(outDagEdges, colForm2, rebarDagId);
                        AddDagEdge(outDagEdges, colForm3, rebarDagId);
                        if (isGroundLift && prereqDag >= 0 && prereqDag != pitDagId)
                        {
                            AddDagEdge(outDagEdges, prereqDag, rebarDagId);
                        }
                        prereqDag = rebarDagId;
                    }

                    int colDagId = AppendPhysicalElementAndDag(
                        outElements,
                        outDagEmits,
                        new PlanElementEmit
                        {
                            Kind = colKind,
                            Stage = liftStage,
                            StoryIndex = sLift,
                            WallBayId = 0,
                            Position = colPos,
                            Rotation = qYaw,
                            LengthM = len,
                            DiameterM = colHalfW * 2f,
                            HalfExtents = colHe,
                            IsGrounded = isGroundLift,
                            IsBuiltLocked = post.IsBuiltLocked
                        },
                        DagLayer.L1_Post,
                        colTool,
                        courseIndex: steel ? 0 : 2,
                        plannedEmbedDepthM: isGroundLift ? embedDepth : 0f,
                        needsPostGrooveOrMortise: false);

                    outMacroVolumes.Add(new PlannerMacroVolume
                    {
                        Position = colPos,
                        Rotation = qYaw,
                        HalfExtents = colHe,
                        Kind = colKind,
                        Stage = liftStage,
                        StoryIndex = sLift,
                        IsCylinder = false
                    });

                    if (isGroundLift && pitDagId >= 0)
                    {
                        AddDagEdge(outDagEdges, pitDagId, colDagId);
                    }
                    if (prereqDag >= 0 && prereqDag != pitDagId)
                    {
                        AddDagEdge(outDagEdges, prereqDag, colDagId);
                    }

                    _postStoryDagIds[sLift * postCount + i] = colDagId;
                    if (sLift == minStory)
                    {
                        _postDagIds[i] = colDagId;
                    }
                    prevLiftColDag = colDagId;
                }
            }
            PopulateVertPostDagForStory(graph, 0, postCount);

            // 2) TASIYICI CERCEVE ISKELET (Betonarme/Celik kirişler -> Çelik X-gergiler -> Dikme & Döşeme Plağı -> Teras/Çatı)
            //    Gercek hayat siralamasi: duvar dolgusu iskelet & dosemeler bittikten SONRA yapilir!
            int maxStoryLoop = graph.StoryCount;
            for (int i = 0; i < graph.WallBays.Count; i++)
            {
                if (graph.WallBays[i].StoryIndex + 1 > maxStoryLoop)
                {
                    maxStoryLoop = graph.WallBays[i].StoryIndex + 1;
                }
            }

            DagRequiredTool frameBeamTool = steel ? DagRequiredTool.SteelBeamAndWrench : DagRequiredTool.ConcretePourBucket;
            float maxBaySpanSeg = steel ? 8.00f : MaxConcreteSpanSegM;
            Span<SubBaySlice> subBayScratch = stackalloc SubBaySlice[16];
            Array.Clear(_storyNodeMask, 0, _storyNodeMask.Length);

            for (int story = 0; story < maxStoryLoop; story++)
            {
                PopulateVertPostDagForStory(graph, story, postCount);

                if (!steel)
                {
                    EmitRcStoryPerimeterAndPartitionRingBeams(
                        graph, story, postCount, colHalfW, beamDiam, beamHalfH, frameBeamTool, subBayScratch,
                        outElements, outMacroVolumes, outDagEmits, outDagEdges);
                }
                else
                {
                    for (int i = 0; i < graph.WallBays.Count; i++)
                    {
                        ModularWallBay bay = graph.WallBays[i];
                        if (bay.StoryIndex != story || bay.SpanM < 0.30f) continue;

                        Vector2 deltaW = bay.WorldB - bay.WorldA;
                        float lenW = deltaW.Length();
                        if (lenW < 0.25f) continue;

                        Vector2 dirW2 = deltaW / lenW;
                        Vector3 dirW3 = new Vector3(dirW2.X, 0f, dirW2.Y);
                        Vector3 wallNormal = Vector3.Normalize(Vector3.Cross(dirW3, Vector3.UnitY));
                        Quaternion blockRot = CreateBasisRotation(wallNormal, dirW3, Vector3.UnitY);

                        float storyBaseY = graph.BaseGroundY + bay.StoryIndex * graph.StoryHeightM;
                        float topBeamY = storyBaseY + graph.StoryHeightM;
                        float bayBaseY = storyBaseY;
                        if (bay.StoryIndex == 0 &&
                            (uint)bay.PostIndexA < (uint)postCount &&
                            (uint)bay.PostIndexB < (uint)postCount)
                        {
                            float localGroundY = MathF.Max(_synthCols[bay.PostIndexA].GroundY, _synthCols[bay.PostIndexB].GroundY);
                            bayBaseY = HousePlanGraph.Clamp(localGroundY, graph.BaseGroundY - 1.60f, graph.BaseGroundY + 0.20f);
                        }

                        int postDagA = GetPostDagForStory(bay.PostIndexA, story, postCount);
                        int postDagB = GetPostDagForStory(bay.PostIndexB, story, postCount);
                        int fallbackSupportDag = story == 0
                            ? FindNearestFoundationSlabDag(graph, (bay.LocalA + bay.LocalB) * 0.5f)
                            : FindAnyNearestStoryBeamDag(story - 1, (bay.LocalA + bay.LocalB) * 0.5f);
                        if (fallbackSupportDag < 0) fallbackSupportDag = FindAnyNearestGroundPostDag(graph, (bay.LocalA + bay.LocalB) * 0.5f);

                        float clearSpan = MathF.Max(0.30f, lenW - (colHalfW * 2f));
                        int plateSegs = lenW > maxBaySpanSeg ? System.Math.Max(2, (int)MathF.Ceiling(lenW / maxBaySpanSeg)) : 1;
                        float segLen = lenW / plateSegs;
                        int firstPlateDag = -1;

                        for (int ps = 0; ps < plateSegs; ps++)
                        {
                            Vector2 segA = Vector2.Lerp(bay.WorldA, bay.WorldB, (float)ps / plateSegs);
                            Vector2 segB = Vector2.Lerp(bay.WorldA, bay.WorldB, (float)(ps + 1) / plateSegs);
                            Vector2 segMid = (segA + segB) * 0.5f;
                            Vector3 platePos = new Vector3(segMid.X, topBeamY, segMid.Y);
                            Vector3 plateHe = new Vector3(beamDiam * 0.5f, segLen * 0.5f, beamDiam * 0.5f);

                            int plateDagId = AppendPhysicalElementAndDag(
                                outElements,
                                outDagEmits,
                                new PlanElementEmit
                                {
                                    Kind = PlanElementKind.FloorBeam,
                                    Stage = PlanBuildStage.Stage3_BeamsAndFloor,
                                    StoryIndex = bay.StoryIndex,
                                    WallBayId = bay.BayId,
                                    Position = platePos,
                                    Rotation = blockRot,
                                    LengthM = clearSpan > 0.30f ? segLen : 0.30f,
                                    DiameterM = beamDiam,
                                    HalfExtents = plateHe,
                                    IsGrounded = false,
                                    IsBuiltLocked = bay.IsBuiltLocked
                                },
                                DagLayer.L2b_FloorBeamOrPlate,
                                frameBeamTool,
                                courseIndex: ps,
                                plannedEmbedDepthM: 0f,
                                needsPostGrooveOrMortise: false);

                            outMacroVolumes.Add(new PlannerMacroVolume
                            {
                                Position = platePos,
                                Rotation = blockRot,
                                HalfExtents = plateHe,
                                Kind = PlanElementKind.FloorBeam,
                                Stage = PlanBuildStage.Stage3_BeamsAndFloor,
                                StoryIndex = bay.StoryIndex,
                                IsCylinder = false
                            });

                            if (postDagA >= 0) AddDagEdge(outDagEdges, postDagA, plateDagId);
                            if (postDagB >= 0) AddDagEdge(outDagEdges, postDagB, plateDagId);
                            if (postDagA < 0 && postDagB < 0 && fallbackSupportDag >= 0)
                            {
                                AddDagEdge(outDagEdges, fallbackSupportDag, plateDagId);
                            }

                            if (firstPlateDag < 0) firstPlateDag = plateDagId;
                            Vector2 locSegA = Vector2.Lerp(bay.LocalA, bay.LocalB, (float)ps / plateSegs);
                            Vector2 locSegB = Vector2.Lerp(bay.LocalA, bay.LocalB, (float)(ps + 1) / plateSegs);
                            RecordStoryBeam(bay.StoryIndex, bay.BayId, plateDagId, locSegA, locSegB, topBeamY);
                        }

                        if ((uint)bay.BayId < (uint)_bayPlateDagIds.Length && firstPlateDag >= 0)
                        {
                            _bayPlateDagIds[bay.BayId] = firstPlateDag;
                        }

                        if (bay.Opening == WallOpeningKind.Solid &&
                            bay.EdgeKind != ModularEdgeKind.InteriorPartition &&
                            lenW >= 1.20f)
                        {
                            EmitSteelBayXBraces(
                                in bay, bayBaseY, storyBaseY + graph.StoryHeightM,
                                postDagA, postDagB, firstPlateDag, fallbackSupportDag,
                                outElements, outMacroVolumes, outDagEmits, outDagEdges);
                        }
                    }
                }

                if (hasOccupiedRoom && story + 1 < graph.StoryCount)
                {
                    EmitModularStoryFloorDeckAndStairs(
                        graph, story + 1, qYaw, steel, beamDiam,
                        outElements, outCoverageZones, outMacroVolumes, outDagEmits, outDagEdges);

                    if (!steel)
                    {
                        LinkUpperStoryColumnsToSupportingBeamsDag(story + 1, postCount, outDagEdges);
                    }
                }
            }

            // 3) Cati / Monolitik Teras Betonarme Tabliyesi + Parapet
            if (hasOccupiedRoom)
            {
                int topOccStory = FindTopOccupiedStoryIndex(graph);
                if (topOccStory >= 0)
                {
                    PopulateVertPostDagForStory(graph, topOccStory, postCount);
                }
                if (graph.RoofStyle == RoofStylePreset.FlatTerrace)
                {
                    EmitFlatTerraceConcreteOrSteelRoof(
                        graph, qYaw, steel, beamDiam,
                        outElements, outCoverageZones, outMacroVolumes, outDagEmits, outDagEdges);
                }
                else if (roofResult != null)
                {
                    EmitModularRoofFraming(
                        graph, roofResult, qYaw, steel, beamDiam,
                        outElements, outCoverageZones, outMacroVolumes, outDagEmits, outDagEdges);
                }
            }

            // 4) EN SON (DAG'da cerceve & doseme sonrasi): Tasiyici olmayan Tugla Dolgu / Dis Kaplama Duvarlari
            for (int story = 0; story < maxStoryLoop; story++)
            {
                PopulateVertPostDagForStory(graph, story, postCount);
                for (int i = 0; i < graph.WallBays.Count; i++)
                {
                    ModularWallBay rawBay = graph.WallBays[i];
                    if (rawBay.StoryIndex != story || rawBay.SpanM < 0.30f) continue;

                    int sliceCount = !steel
                        ? SplitWallBayAtColumnsZeroGc(graph, in rawBay, story, subBayScratch)
                        : 1;
                    if (steel)
                    {
                        subBayScratch[0] = new SubBaySlice
                        {
                            Bay = rawBay,
                            ColIdxA = rawBay.PostIndexA,
                            ColIdxB = rawBay.PostIndexB
                        };
                    }

                    for (int sl = 0; sl < sliceCount; sl++)
                    {
                        ModularWallBay bay = subBayScratch[sl].Bay;
                        int colIdxA = subBayScratch[sl].ColIdxA;
                        int colIdxB = subBayScratch[sl].ColIdxB;

                        Vector2 deltaW = bay.WorldB - bay.WorldA;
                        float lenW = deltaW.Length();
                        if (lenW < 0.25f) continue;

                        Vector2 dirW2 = deltaW / lenW;
                        Vector3 dirW3 = new Vector3(dirW2.X, 0f, dirW2.Y);
                        Vector3 wallNormal = Vector3.Normalize(Vector3.Cross(dirW3, Vector3.UnitY));
                        Quaternion blockRot = CreateBasisRotation(wallNormal, dirW3, Vector3.UnitY);

                        float storyBaseY = graph.BaseGroundY + bay.StoryIndex * graph.StoryHeightM;
                        float bayBaseY = storyBaseY;
                        if (bay.StoryIndex == 0 &&
                            (uint)colIdxA < (uint)postCount &&
                            (uint)colIdxB < (uint)postCount)
                        {
                            float localGroundY = MathF.Max(_synthCols[colIdxA].GroundY, _synthCols[colIdxB].GroundY);
                            bayBaseY = HousePlanGraph.Clamp(localGroundY, graph.BaseGroundY - 1.60f, graph.BaseGroundY + 0.20f);
                        }

                        int postDagA = GetPostDagForStory(colIdxA, story, postCount);
                        int postDagB = GetPostDagForStory(colIdxB, story, postCount);
                        Vector2 midLocal = (bay.LocalA + bay.LocalB) * 0.5f;
                        int frameBeamDag = FindSupportingStoryBeamDag(story, midLocal, 0.55f);
                        if (frameBeamDag < 0) frameBeamDag = GetBayPlateDagId(bay.BayId);

                        int lowerSupportDag = bay.StoryIndex == 0
                            ? FindNearestFoundationSlabDag(graph, midLocal)
                            : FindSupportingStoryBeamDag(bay.StoryIndex - 1, midLocal, 0.75f);
                        if (lowerSupportDag < 0)
                        {
                            lowerSupportDag = postDagA >= 0 ? postDagA : (postDagB >= 0 ? postDagB : FindAnyNearestGroundPostDag(graph, midLocal));
                        }

                        EmitWallBayCoursesAndBracing(
                            in bay,
                            storyBaseY,
                            graph.StoryHeightM,
                            bayBaseY,
                            lowerSupportDag,
                            frameBeamDag,
                            postDagA,
                            postDagB,
                            hasColAtA: postDagA >= 0 || (!steel && (uint)colIdxA < (uint)postCount),
                            hasColAtB: postDagB >= 0 || (!steel && (uint)colIdxB < (uint)postCount),
                            colHalfW,
                            steel,
                            dirW3,
                            blockRot,
                            outElements,
                            outOpenings,
                            outMacroVolumes,
                            outDagEmits,
                            outDagEdges);
                    }
                }
            }
        }

        private int FindNearestFoundationSlabDag(ModularBuildingPlanGraph graph, Vector2 localXZ)
        {
            float cellM = ModularBuildingPlanGraph.HalfModuleM;
            int gx = System.Math.Clamp((int)MathF.Floor(localXZ.X / cellM) - graph.GridOriginX, 0, GridDim - 1);
            int gz = System.Math.Clamp((int)MathF.Floor(localXZ.Y / cellM) - graph.GridOriginZ, 0, GridDim - 1);
            int exact = _foundationCellDag[gz * GridDim + gx];
            if (exact >= 0) return exact;

            int bestDag = -1;
            int bestDistSq = int.MaxValue;
            for (int r = 0; r < GridDim; r++)
            {
                for (int c = 0; c < GridDim; c++)
                {
                    int d = _foundationCellDag[r * GridDim + c];
                    if (d < 0) continue;
                    int dx = c - gx;
                    int dz = r - gz;
                    int dSq = dx * dx + dz * dz;
                    if (dSq < bestDistSq)
                    {
                        bestDistSq = dSq;
                        bestDag = d;
                    }
                }
            }
            return bestDag;
        }

        private void EmitSteelBayXBraces(
            in ModularWallBay bay,
            float bayBaseY,
            float storyTopY,
            int postDagA,
            int postDagB,
            int topBeamDag,
            int fallbackSupportDag,
            List<PlanElementEmit> outElements,
            List<PlannerMacroVolume> outMacroVolumes,
            List<StructuredPlanEmit> outDagEmits,
            List<DagEdgePair> outDagEdges)
        {
            Vector3 botA = new Vector3(bay.WorldA.X, bayBaseY + 0.18f, bay.WorldA.Y);
            Vector3 topB = new Vector3(bay.WorldB.X, storyTopY - 0.18f, bay.WorldB.Y);
            Vector3 botB = new Vector3(bay.WorldB.X, bayBaseY + 0.18f, bay.WorldB.Y);
            Vector3 topA = new Vector3(bay.WorldA.X, storyTopY - 0.18f, bay.WorldA.Y);

            for (int diag = 0; diag < 2; diag++)
            {
                Vector3 p0 = diag == 0 ? botA : botB;
                Vector3 p1 = diag == 0 ? topB : topA;
                Vector3 delta = p1 - p0;
                float braceLen = delta.Length();
                if (braceLen < 0.80f) continue;

                Quaternion braceRot = CreateFromToUp(delta / braceLen);
                Vector3 braceMid = (p0 + p1) * 0.5f;
                Vector3 braceHe = new Vector3(SteelBraceDiameterM * 0.5f, braceLen * 0.5f, SteelBraceDiameterM * 0.5f);

                int braceDag = AppendPhysicalElementAndDag(
                    outElements, outDagEmits,
                    new PlanElementEmit
                    {
                        Kind = PlanElementKind.SteelXBrace,
                        Stage = PlanBuildStage.Stage2_Walls,
                        StoryIndex = bay.StoryIndex,
                        WallBayId = bay.BayId,
                        Position = braceMid,
                        Rotation = braceRot,
                        LengthM = braceLen,
                        DiameterM = SteelBraceDiameterM,
                        HalfExtents = braceHe,
                        IsGrounded = false,
                        IsBuiltLocked = bay.IsBuiltLocked
                    },
                    DagLayer.L2b_FloorBeamOrPlate,
                    DagRequiredTool.SteelBeamAndWrench,
                    courseIndex: diag,
                    plannedEmbedDepthM: 0f,
                    needsPostGrooveOrMortise: false);

                outMacroVolumes.Add(new PlannerMacroVolume
                {
                    Position = braceMid,
                    Rotation = braceRot,
                    HalfExtents = braceHe,
                    Kind = PlanElementKind.SteelXBrace,
                    Stage = PlanBuildStage.Stage2_Walls,
                    StoryIndex = bay.StoryIndex,
                    IsCylinder = true
                });

                if (postDagA >= 0) AddDagEdge(outDagEdges, postDagA, braceDag);
                if (postDagB >= 0) AddDagEdge(outDagEdges, postDagB, braceDag);
                if (topBeamDag >= 0) AddDagEdge(outDagEdges, topBeamDag, braceDag);
                if (postDagA < 0 && postDagB < 0 && fallbackSupportDag >= 0) AddDagEdge(outDagEdges, fallbackSupportDag, braceDag);
                LastEmittedSteelBraceCount++;
            }
        }

        private int EmitWallBayCoursesAndBracing(
            in ModularWallBay bay,
            float storyBaseY,
            float storyHeightM,
            float bayBaseY,
            int baySupportDagId,
            int frameBeamDagId,
            int postDagA,
            int postDagB,
            bool hasColAtA,
            bool hasColAtB,
            float colHalfW,
            bool steel,
            Vector3 dirW3,
            Quaternion blockRot,
            List<PlanElementEmit> outElements,
            List<PlanOpeningEmit> outOpenings,
            List<PlannerMacroVolume> outMacroVolumes,
            List<StructuredPlanEmit> outDagEmits,
            List<DagEdgePair> outDagEdges)
        {
            float spanM = bay.SpanM;
            float storyTopY = storyBaseY + storyHeightM;
            float beamHalfH = (steel ? SteelBeamDiameterM : ConcreteBeamDiameterM) * 0.5f;
            float ceilingBottomY = storyTopY - beamHalfH;
            float groundDeckTopOffset = bay.StoryIndex == 0
                ? 0.0f
                : (beamHalfH + (steel ? SteelDeckThicknessM : ConcreteSlabThicknessM));
            float wallStartY = bay.StoryIndex == 0
                ? bayBaseY
                : MathF.Max(bayBaseY, storyBaseY + groundDeckTopOffset);

            if (ceilingBottomY - wallStartY < 0.20f) return 0;

            float colClearanceM = bay.EdgeKind == ModularEdgeKind.ChamferExterior45
                ? (colHalfW * 1.425f + 0.004f)
                : (colHalfW + 0.004f);
            float wallTMin = hasColAtA
                ? MathF.Min(0.36f, colClearanceM / MathF.Max(0.25f, spanM))
                : (spanM > 0.85f ? (colHalfW / spanM) : 0.04f);
            float wallTMax = 1f - (hasColAtB
                ? MathF.Min(0.36f, colClearanceM / MathF.Max(0.25f, spanM))
                : (spanM > 0.85f ? (colHalfW / spanM) : 0.04f));
            if (wallTMax - wallTMin < 0.06f) return 0;

            float clearWallSpanM = (wallTMax - wallTMin) * spanM;

            WallOpeningKind opening = bay.Opening;
            if (bay.EdgeKind == ModularEdgeKind.OpenPortal)
            {
                opening = WallOpeningKind.WideArchPortal;
            }

            bool hasOpening = opening != WallOpeningKind.Solid;
            bool hasSplitOpening = false;
            float openT0 = wallTMin;
            float openT1 = wallTMax;
            float openSpanM = MathF.Max(0.60f, clearWallSpanM);

            if (opening == WallOpeningKind.Door ||
                opening == WallOpeningKind.SingleWindow ||
                opening == WallOpeningKind.DoubleWindow)
            {
                float halfW = opening switch
                {
                    WallOpeningKind.DoubleWindow => 1.00f,
                    WallOpeningKind.Door => 0.74f,
                    _ => 0.62f
                };
                float midT = 0.5f * (wallTMin + wallTMax);
                if (spanM >= 2.20f && (clearWallSpanM * 0.5f - halfW > 0.12f))
                {
                    hasSplitOpening = true;
                    openT0 = midT - halfW / spanM;
                    openT1 = midT + halfW / spanM;
                    openSpanM = halfW * 2f;
                }
                else
                {
                    openT0 = wallTMin;
                    openT1 = wallTMax;
                    openSpanM = MathF.Max(0.60f, clearWallSpanM);
                }
            }

            bool isWinOpening = opening == WallOpeningKind.SingleWindow || opening == WallOpeningKind.DoubleWindow;
            float doorFloorTopY = MathF.Max(wallStartY, storyBaseY + groundDeckTopOffset);
            float maxAllowableDoorTopY = MathF.Max(doorFloorTopY + 2.22f, ceilingBottomY - 0.18f);
            float doorTopWorldY = MathF.Min(doorFloorTopY + MinDoorClearHeightM, maxAllowableDoorTopY);
            float winBottomY = doorFloorTopY + 0.85f;
            float winTopWorldY = MathF.Min(ceilingBottomY - 0.22f, doorFloorTopY + 1.85f);

            if (hasOpening)
            {
                Vector2 midW = Vector2.Lerp(bay.WorldA, bay.WorldB, 0.5f * (openT0 + openT1));
                float openingBaseY = isWinOpening ? winBottomY : doorFloorTopY;
                outOpenings.Add(new PlanOpeningEmit
                {
                    WallBayId = bay.BayId,
                    StoryIndex = bay.StoryIndex,
                    BaseCenter = new Vector3(midW.X, openingBaseY, midW.Y),
                    Rotation = blockRot,
                    SpanM = openSpanM,
                    IsWindow = isWinOpening
                });
            }

            if (hasSplitOpening)
            {
                openT0 = MathF.Max(wallTMin + 0.04f, openT0);
                openT1 = MathF.Min(wallTMax - 0.04f, openT1);
            }
            else if (hasOpening)
            {
                openT0 = MathF.Max(wallTMin, openT0);
                openT1 = MathF.Min(wallTMax, openT1);
            }

            EmitModularMacroWallPanels(
                in bay, wallTMin, wallTMax, wallStartY, ceilingBottomY,
                doorFloorTopY, doorTopWorldY, winBottomY, winTopWorldY, dirW3,
                opening, hasSplitOpening, openT0, openT1, outMacroVolumes);

            float openingBotY = isWinOpening ? winBottomY : doorFloorTopY;
            float openingTopY = isWinOpening ? winTopWorldY : doorTopWorldY;
            const float lintelBearingExt = 0.24f;
            float lintelMinT = hasOpening ? MathF.Max(wallTMin, openT0 - lintelBearingExt / MathF.Max(0.25f, spanM)) : openT0;
            float lintelMaxT = hasOpening ? MathF.Min(wallTMax, openT1 + lintelBearingExt / MathF.Max(0.25f, spanM)) : openT1;
            float lintelLen = MathF.Max(0.40f, (lintelMaxT - lintelMinT) * spanM);
            float lintelBottomY = openingTopY;
            float lintelTopY = MathF.Min(ceilingBottomY, lintelBottomY + CourseHeightM * 0.80f);
            if (ceilingBottomY - lintelTopY > 0.0f && ceilingBottomY - lintelTopY < 0.06f)
            {
                lintelTopY = ceilingBottomY;
            }
            float lintelCenterY = 0.5f * (lintelBottomY + lintelTopY);
            float lintelHalfH = MathF.Max(0.08f, (lintelTopY - lintelBottomY) * 0.5f);

            int lintelDag = -1;
            bool emittedLintel = false;
            int prevCount = 0;
            int courseIdx = 0;
            int lastLeftJambDag = baySupportDagId;
            int lastRightJambDag = baySupportDagId;

            float courseBotY = wallStartY;
            while (courseBotY < ceilingBottomY - 0.008f)
            {
                float rawTopY = courseBotY + CourseHeightM;
                float remAfter = ceilingBottomY - rawTopY;
                float courseTopY = (remAfter > 0.004f && remAfter < 0.08f)
                    ? ceilingBottomY
                    : MathF.Min(ceilingBottomY, rawTopY);
                float courseH = courseTopY - courseBotY;
                if (courseH < 0.04f) break;
                float courseY = 0.5f * (courseBotY + courseTopY);

                if (hasOpening && !emittedLintel && courseTopY >= lintelBottomY - 0.005f)
                {
                    EmitReinforcedLintelBeam(
                        in bay,
                        lintelCenterY,
                        lintelHalfH,
                        lintelMinT,
                        lintelMaxT,
                        lintelLen,
                        blockRot,
                        lastLeftJambDag >= 0 ? lastLeftJambDag : baySupportDagId,
                        lastRightJambDag >= 0 ? lastRightJambDag : baySupportDagId,
                        out lintelDag,
                        outElements,
                        outMacroVolumes,
                        outDagEmits,
                        outDagEdges);
                    emittedLintel = true;
                }

                bool overlapsLintel = hasOpening &&
                    courseTopY > lintelBottomY + 0.001f &&
                    courseBotY < lintelTopY - 0.001f;
                bool inHoleY = hasOpening && !overlapsLintel &&
                    courseTopY > openingBotY + 0.001f &&
                    courseBotY < lintelBottomY - 0.001f;

                int segCount = 0;
                if (overlapsLintel)
                {
                    if (lintelMinT - wallTMin >= 0.03f)
                    {
                        EmitCourseSpan(
                            in bay, courseIdx, courseY, courseH, wallTMin, lintelMinT,
                            blockRot,
                            prevCount, baySupportDagId, frameBeamDagId, postDagA, -1, lintelDag,
                            steel,
                            outElements, outDagEmits, outDagEdges, ref segCount);
                        if (segCount > 0) lastLeftJambDag = _curWallSegDag[0];
                    }
                    if (wallTMax - lintelMaxT >= 0.03f)
                    {
                        int beforeRight = segCount;
                        EmitCourseSpan(
                            in bay, courseIdx, courseY, courseH, lintelMaxT, wallTMax,
                            blockRot,
                            prevCount, baySupportDagId, frameBeamDagId, -1, postDagB, lintelDag,
                            steel,
                            outElements, outDagEmits, outDagEdges, ref segCount);
                        if (segCount > beforeRight) lastRightJambDag = _curWallSegDag[segCount - 1];
                    }

                    // Lento ustunde tavan kirisi altina kalan son boslugu [lintelMinT..lintelMaxT] araliginda adaptif sirayla kapat
                    // Lento ustunde ayni siranin kalan ust bandini ([lintelTopY..courseTopY]) [lintelMinT..lintelMaxT] uzerinde kapat
                    if (courseTopY > lintelTopY + 0.015f)
                    {
                        float aboveBotY = MathF.Max(courseBotY, lintelTopY);
                        float fillH = courseTopY - aboveBotY;
                        float fillY = aboveBotY + fillH * 0.5f;
                        EmitCourseSpan(
                            in bay, courseIdx + 1, fillY, fillH, lintelMinT, lintelMaxT,
                            blockRot,
                            prevCount, baySupportDagId, frameBeamDagId, postDagA, postDagB, lintelDag,
                            steel,
                            outElements, outDagEmits, outDagEdges, ref segCount);
                    }
                }
                else if (!inHoleY)
                {
                    segCount = EmitCourseSpan(
                        in bay, courseIdx, courseY, courseH, wallTMin, wallTMax,
                        blockRot,
                        prevCount, baySupportDagId, frameBeamDagId, postDagA, postDagB, lintelDag,
                        steel,
                        outElements, outDagEmits, outDagEdges, ref segCount);
                    if (segCount > 0 && courseTopY <= openingBotY + 0.01f)
                    {
                        lastLeftJambDag = _curWallSegDag[0];
                        lastRightJambDag = _curWallSegDag[segCount - 1];
                    }
                }
                else if (hasSplitOpening)
                {
                    if (openT0 - wallTMin >= 0.04f)
                    {
                        EmitCourseSpan(
                            in bay, courseIdx, courseY, courseH, wallTMin, openT0,
                            blockRot,
                            prevCount, baySupportDagId, frameBeamDagId, postDagA, -1, -1,
                            steel,
                            outElements, outDagEmits, outDagEdges, ref segCount);
                        if (segCount > 0) lastLeftJambDag = _curWallSegDag[0];
                    }
                    if (wallTMax - openT1 >= 0.04f)
                    {
                        int beforeRight = segCount;
                        EmitCourseSpan(
                            in bay, courseIdx, courseY, courseH, openT1, wallTMax,
                            blockRot,
                            prevCount, baySupportDagId, frameBeamDagId, -1, postDagB, -1,
                            steel,
                            outElements, outDagEmits, outDagEdges, ref segCount);
                        if (segCount > beforeRight) lastRightJambDag = _curWallSegDag[segCount - 1];
                    }

                    if (isWinOpening && openingBotY - courseBotY >= 0.04f)
                    {
                        float sillH = MathF.Min(courseTopY, openingBotY) - courseBotY;
                        float sillY = courseBotY + sillH * 0.5f;
                        EmitCourseSpan(
                            in bay, courseIdx, sillY, sillH, openT0, openT1,
                            blockRot,
                            prevCount, baySupportDagId, frameBeamDagId, postDagA, postDagB, -1,
                            steel,
                            outElements, outDagEmits, outDagEdges, ref segCount);
                    }
                }

                for (int k = 0; k < segCount; k++)
                {
                    _prevWallSegT0[k] = _curWallSegT0[k];
                    _prevWallSegT1[k] = _curWallSegT1[k];
                    _prevWallSegDag[k] = _curWallSegDag[k];
                }
                prevCount = segCount;
                courseBotY = courseTopY;
                courseIdx++;
            }

            if (hasOpening && !emittedLintel)
            {
                EmitReinforcedLintelBeam(
                    in bay,
                    lintelCenterY,
                    lintelHalfH,
                    lintelMinT,
                    lintelMaxT,
                    lintelLen,
                    blockRot,
                    lastLeftJambDag >= 0 ? lastLeftJambDag : baySupportDagId,
                    lastRightJambDag >= 0 ? lastRightJambDag : baySupportDagId,
                    out lintelDag,
                    outElements,
                    outMacroVolumes,
                    outDagEmits,
                    outDagEdges);
            }

            return prevCount;
        }

        private int EmitCourseSpan(
            in ModularWallBay bay,
            int courseIdx,
            float courseY,
            float courseHeightM,
            float tStart,
            float tEnd,
            Quaternion blockRot,
            int prevCount,
            int baySupportDagId,
            int frameBeamDagId,
            int postDagA,
            int postDagB,
            int lintelDag,
            bool steel,
            List<PlanElementEmit> outElements,
            List<StructuredPlanEmit> outDagEmits,
            List<DagEdgePair> outDagEdges,
            ref int segCount)
        {
            float spanM = bay.SpanM;
            float segWorldLen = (tEnd - tStart) * spanM;
            if (segWorldLen < 0.12f) return segCount;

            Span<float> cutPoints = stackalloc float[MaxWallSegPerRow + 1];
            int blockCount = FillRunningBondCuts(segWorldLen, courseIdx, MaxBrickBlockLengthM, cutPoints, MaxWallSegPerRow);
            // Dalga Q2.3 (QA-AK-17): SteelFrame cephe dolgu dugumleri tugla+harc/cam kabul eder (celik kolon tuketmez!)
            DagRequiredTool wallTool = DagRequiredTool.MasonryBlockAndMortar;

            for (int s = 0; s < blockCount; s++)
            {
                if (segCount >= _curWallSegDag.Length) break;
                float u0 = tStart + (tEnd - tStart) * (cutPoints[s] / segWorldLen);
                float u1 = tStart + (tEnd - tStart) * (cutPoints[s + 1] / segWorldLen);
                float lenM = cutPoints[s + 1] - cutPoints[s];
                if (lenM < 0.08f) continue;

                Vector2 midW = Vector2.Lerp(bay.WorldA, bay.WorldB, 0.5f * (u0 + u1));
                Vector3 pos = new Vector3(midW.X, courseY, midW.Y);
                Vector3 he = new Vector3(WallThicknessM * 0.5f, lenM * 0.5f, courseHeightM * 0.5f);

                int dagId = AppendPhysicalElementAndDag(
                    outElements,
                    outDagEmits,
                    new PlanElementEmit
                    {
                        Kind = PlanElementKind.MasonryWallBlock,
                        Stage = PlanBuildStage.Stage2_Walls,
                        StoryIndex = bay.StoryIndex,
                        WallBayId = bay.BayId,
                        Position = pos,
                        Rotation = blockRot,
                        LengthM = lenM,
                        DiameterM = courseHeightM,
                        HalfExtents = he,
                        IsGrounded = false,
                        IsBuiltLocked = bay.IsBuiltLocked
                    },
                    DagLayer.L2a_WallLog,
                    wallTool,
                    courseIndex: courseIdx,
                    plannedEmbedDepthM: 0f,
                    needsPostGrooveOrMortise: false);

                bool linkedLower = false;
                for (int p = 0; p < prevCount; p++)
                {
                    if (_prevWallSegT1[p] > u0 + 0.004f && _prevWallSegT0[p] < u1 - 0.004f)
                    {
                        AddDagEdge(outDagEdges, _prevWallSegDag[p], dagId);
                        linkedLower = true;
                    }
                }
                if (!linkedLower)
                {
                    if (lintelDag >= 0) AddDagEdge(outDagEdges, lintelDag, dagId);
                    else AddDagEdge(outDagEdges, baySupportDagId, dagId);
                }
                if (courseIdx == 0 && frameBeamDagId >= 0) AddDagEdge(outDagEdges, frameBeamDagId, dagId);
                if (postDagA >= 0 && u0 <= 0.22f) AddDagEdge(outDagEdges, postDagA, dagId);
                if (postDagB >= 0 && u1 >= 0.78f) AddDagEdge(outDagEdges, postDagB, dagId);

                _curWallSegT0[segCount] = u0;
                _curWallSegT1[segCount] = u1;
                _curWallSegDag[segCount] = dagId;
                segCount++;
            }

            return segCount;
        }

        /// <summary>
        /// Running-bond tugla dizilimi: cift siralar tam blok (MaxBrickBlockLengthM),
        /// tek siralar yarim blok ofsetli baslar; sonda ince kirinti (< 0.14m) olusursa son iki blok dengelenir.
        /// </summary>
        private static int FillRunningBondCuts(
            float segWorldLen,
            int courseIdx,
            float maxBlockLenM,
            Span<float> outCuts,
            int maxBlocks)
        {
            if (maxBlocks <= 1 || segWorldLen <= maxBlockLenM + 1e-4f)
            {
                outCuts[0] = 0f;
                outCuts[1] = segWorldLen;
                return 1;
            }

            const float minSliverM = 0.14f;
            int count = 0;
            outCuts[0] = 0f;
            float cursor = 0f;

            bool staggerOdd = (courseIdx & 1) != 0;
            if (staggerOdd)
            {
                float halfBlock = maxBlockLenM * 0.5f;
                if (segWorldLen > halfBlock + minSliverM)
                {
                    cursor = halfBlock;
                    outCuts[++count] = cursor;
                }
            }

            while (segWorldLen - cursor > maxBlockLenM + 1e-4f && count + 1 < maxBlocks)
            {
                float next = cursor + maxBlockLenM;
                float rem = segWorldLen - next;
                if (rem > 1e-4f && rem < minSliverM)
                {
                    float splitMid = cursor + 0.5f * (segWorldLen - cursor);
                    outCuts[++count] = splitMid;
                    outCuts[++count] = segWorldLen;
                    return count;
                }

                cursor = next;
                outCuts[++count] = cursor;
            }

            outCuts[++count] = segWorldLen;
            return count;
        }

        private static void EmitReinforcedLintelBeam(
            in ModularWallBay bay,
            float lintelY,
            float lintelHalfH,
            float lintelMinT,
            float lintelMaxT,
            float lintelLen,
            Quaternion blockRot,
            int leftJambDag,
            int rightJambDag,
            out int lintelDag,
            List<PlanElementEmit> outElements,
            List<PlannerMacroVolume> outMacroVolumes,
            List<StructuredPlanEmit> outDagEmits,
            List<DagEdgePair> outDagEdges)
        {
            Vector2 midW = Vector2.Lerp(bay.WorldA, bay.WorldB, 0.5f * (lintelMinT + lintelMaxT));
            Vector3 pos = new Vector3(midW.X, lintelY, midW.Y);
            Vector3 he = new Vector3(WallThicknessM * 0.50f, lintelLen * 0.5f, lintelHalfH);

            lintelDag = AppendPhysicalElementAndDag(
                outElements,
                outDagEmits,
                new PlanElementEmit
                {
                    Kind = PlanElementKind.FloorBeam,
                    Stage = PlanBuildStage.Stage2_Walls,
                    StoryIndex = bay.StoryIndex,
                    WallBayId = bay.BayId,
                    Position = pos,
                    Rotation = blockRot,
                    LengthM = lintelLen,
                    DiameterM = lintelHalfH * 2f,
                    HalfExtents = he,
                    IsGrounded = false,
                    IsBuiltLocked = bay.IsBuiltLocked
                },
                DagLayer.L2a_WallLog,
                DagRequiredTool.ConcretePourBucket,
                courseIndex: 50,
                plannedEmbedDepthM: 0f,
                needsPostGrooveOrMortise: false);

            outMacroVolumes.Add(new PlannerMacroVolume
            {
                Position = pos,
                Rotation = blockRot,
                HalfExtents = he,
                Kind = PlanElementKind.FloorBeam,
                Stage = PlanBuildStage.Stage2_Walls,
                StoryIndex = bay.StoryIndex,
                IsCylinder = false
            });

            AddDagEdge(outDagEdges, leftJambDag, lintelDag);
            AddDagEdge(outDagEdges, rightJambDag, lintelDag);
        }

        private static void EmitModularMacroWallPanels(
            in ModularWallBay bay,
            float wallTMin,
            float wallTMax,
            float wallStartY,
            float ceilingBottomY,
            float doorFloorTopY,
            float doorTopWorldY,
            float winBottomY,
            float winTopWorldY,
            Vector3 dirW3,
            WallOpeningKind opening,
            bool hasSplitOpening,
            float openT0,
            float openT1,
            List<PlannerMacroVolume> outMacroVolumes)
        {
            Quaternion panelRot = CreateLookRotation(dirW3, Vector3.UnitY);
            float halfThick = WallThicknessM * 0.5f;

            if (opening == WallOpeningKind.Solid)
            {
                AddMacroWallBox(in bay, wallTMin, wallTMax, wallStartY, ceilingBottomY, panelRot, halfThick, outMacroVolumes);
                return;
            }
            if (opening == WallOpeningKind.WideArchPortal)
            {
                if (doorFloorTopY > wallStartY + 0.05f)
                    AddMacroWallBox(in bay, wallTMin, wallTMax, wallStartY, doorFloorTopY, panelRot, halfThick, outMacroVolumes);
                AddMacroWallBox(in bay, wallTMin, wallTMax, doorTopWorldY, ceilingBottomY, panelRot, halfThick, outMacroVolumes);
                return;
            }
            if (hasSplitOpening)
            {
                AddMacroWallBox(in bay, wallTMin, openT0, wallStartY, ceilingBottomY, panelRot, halfThick, outMacroVolumes);
                AddMacroWallBox(in bay, openT1, wallTMax, wallStartY, ceilingBottomY, panelRot, halfThick, outMacroVolumes);
            }
            if (opening == WallOpeningKind.Door)
            {
                if (doorFloorTopY > wallStartY + 0.05f)
                    AddMacroWallBox(in bay, openT0, openT1, wallStartY, doorFloorTopY, panelRot, halfThick, outMacroVolumes);
                AddMacroWallBox(in bay, openT0, openT1, doorTopWorldY, ceilingBottomY, panelRot, halfThick, outMacroVolumes);
            }
            else
            {
                AddMacroWallBox(in bay, openT0, openT1, wallStartY, winBottomY, panelRot, halfThick, outMacroVolumes);
                AddMacroWallBox(in bay, openT0, openT1, winTopWorldY, ceilingBottomY, panelRot, halfThick, outMacroVolumes);
            }
        }

        private static void AddMacroWallBox(
            in ModularWallBay bay,
            float t0,
            float t1,
            float y0,
            float y1,
            Quaternion panelRot,
            float halfThick,
            List<PlannerMacroVolume> outMacroVolumes)
        {
            float segLen = (t1 - t0) * bay.SpanM;
            float h = y1 - y0;
            if (segLen < 0.18f || h < 0.12f) return;

            Vector2 midW = Vector2.Lerp(bay.WorldA, bay.WorldB, 0.5f * (t0 + t1));
            outMacroVolumes.Add(new PlannerMacroVolume
            {
                Position = new Vector3(midW.X, 0.5f * (y0 + y1), midW.Y),
                Rotation = panelRot,
                HalfExtents = new Vector3(halfThick, h * 0.5f, segLen * 0.5f),
                Kind = PlanElementKind.MasonryWallBlock,
                Stage = PlanBuildStage.Stage2_Walls,
                StoryIndex = bay.StoryIndex,
                IsCylinder = false
            });
        }

        private void EmitModularStoryFloorDeckAndStairs(
            ModularBuildingPlanGraph graph,
            int deckStory,
            Quaternion qYaw,
            bool steel,
            float beamDiam,
            List<PlanElementEmit> outElements,
            List<PlanCoverageZoneSpec> outCoverageZones,
            List<PlannerMacroVolume> outMacroVolumes,
            List<StructuredPlanEmit> outDagEmits,
            List<DagEdgePair> outDagEdges)
        {
            int supportStory = deckStory - 1;
            float deckY = graph.BaseGroundY + deckStory * graph.StoryHeightM;
            float lowerFloorY = graph.BaseGroundY + supportStory * graph.StoryHeightM;
            float cellM = ModularBuildingPlanGraph.HalfModuleM;

            Array.Clear(_floorCellMask, 0, CellsPerStory);
            Array.Clear(_floorCellChamfer, 0, CellsPerStory);
            Array.Clear(_stairCutMask, 0, CellsPerStory);
            Array.Fill(_horizBeamDag, -1, 0, HorizEdgesPerStory);
            Array.Fill(_vertBeamDag, -1, 0, VertEdgesPerStory);
            Array.Clear(_horizBeamBlockedByStair, 0, HorizEdgesPerStory);
            Array.Clear(_vertBeamBlockedByStair, 0, VertEdgesPerStory);
            Array.Fill(_shoringGridDag, -1, 0, VerticesPerStory);

            int minGx = GridDim, maxGx = -1, minGz = GridDim, maxGz = -1;
            for (int gz = 0; gz < GridDim; gz++)
            {
                for (int gx = 0; gx < GridDim; gx++)
                {
                    bool occCur = graph.IsCellOccupiedLocalIndex(deckStory, gx, gz);
                    bool occBelow = graph.IsCellOccupiedLocalIndex(supportStory, gx, gz);
                    if (!occCur && !occBelow) continue;

                    int cIdx = gz * GridDim + gx;
                    _floorCellMask[cIdx] = 1;
                    CornerChamferMask chCur = occCur ? graph.GetCellChamferLocalIndex(deckStory, gx, gz) : CornerChamferMask.None;
                    CornerChamferMask chBelow = occBelow ? graph.GetCellChamferLocalIndex(supportStory, gx, gz) : CornerChamferMask.None;
                    _floorCellChamfer[cIdx] = (occCur && occBelow)
                        ? ((chCur == chBelow) ? chCur : CornerChamferMask.None)
                        : (occCur ? chCur : chBelow);

                    if (gx < minGx) minGx = gx;
                    if (gx > maxGx) maxGx = gx;
                    if (gz < minGz) minGz = gz;
                    if (gz > maxGz) maxGz = gz;
                }
            }

            if (maxGx < minGx) return;

            for (int i = 0; i < graph.Stairwells.Count; i++)
            {
                ModularStairwellSpec st = graph.Stairwells[i];
                if (!st.IsValid || st.FromStory != supportStory) continue;

                CellCoord c0 = st.OriginCell;
                int gx0 = c0.X - graph.GridOriginX;
                int gz0 = c0.Z - graph.GridOriginZ;
                if ((uint)gx0 < GridDim && (uint)gz0 < GridDim) _stairCutMask[gz0 * GridDim + gx0] = 1;

                if (st.StairKind == ModularStairKind.Staircase13Step)
                {
                    CellCoord c1 = ModularBuildingPlanGraph.StepCellDir4(c0, st.Direction4);
                    int gx1 = c1.X - graph.GridOriginX;
                    int gz1 = c1.Z - graph.GridOriginZ;
                    if ((uint)gx1 < GridDim && (uint)gz1 < GridDim) _stairCutMask[gz1 * GridDim + gx1] = 1;

                    if (gx0 == gx1)
                    {
                        int sharedVz = gz0 > gz1 ? gz0 : gz1;
                        if ((uint)gx0 < GridDim && (uint)sharedVz < VertexDim)
                            _horizBeamBlockedByStair[sharedVz * GridDim + gx0] = 1;
                    }
                    else if (gz0 == gz1)
                    {
                        int sharedVx = gx0 > gx1 ? gx0 : gx1;
                        if ((uint)sharedVx < VertexDim && (uint)gz0 < GridDim)
                            _vertBeamBlockedByStair[gz0 * VertexDim + sharedVx] = 1;
                    }
                }
            }

            if (!steel)
            {
                PopulateBeamGridFromStoryBeams(graph, supportStory);
            }
            else
            {
                for (int i = 0; i < graph.WallBays.Count; i++)
                {
                    ModularWallBay bay = graph.WallBays[i];
                    if (bay.StoryIndex != supportStory || bay.EdgeKind == ModularEdgeKind.ChamferExterior45) continue;
                    int plateDag = (uint)bay.BayId < (uint)_bayPlateDagIds.Length ? _bayPlateDagIds[bay.BayId] : -1;
                    if (plateDag < 0) continue;

                    int vxA = (int)MathF.Round(bay.LocalA.X / cellM - graph.GridOriginX);
                    int vzA = (int)MathF.Round(bay.LocalA.Y / cellM - graph.GridOriginZ);
                    int vxB = (int)MathF.Round(bay.LocalB.X / cellM - graph.GridOriginX);
                    int vzB = (int)MathF.Round(bay.LocalB.Y / cellM - graph.GridOriginZ);

                    if (vzA == vzB && (uint)vzA < VertexDim)
                    {
                        int x0 = vxA < vxB ? vxA : vxB;
                        int x1 = vxA < vxB ? vxB : vxA;
                        for (int gx = x0; gx < x1; gx++)
                            if ((uint)gx < GridDim) _horizBeamDag[vzA * GridDim + gx] = plateDag;
                    }
                    else if (vxA == vxB && (uint)vxA < VertexDim)
                    {
                        int z0 = vzA < vzB ? vzA : vzB;
                        int z1 = vzA < vzB ? vzB : vzA;
                        for (int gz = z0; gz < z1; gz++)
                            if ((uint)gz < GridDim) _vertBeamDag[gz * VertexDim + vxA] = plateDag;
                    }
                }
            }

            // Betonarme Modunda (!steel): Doseme alti zorunlu TelescopicShoringProp dikme izgarasi!
            // Celik Iskelet Modunda (steel): Dikmesiz (0 TelescopicShoringProp).
            if (!steel)
            {
                float beamHalfH = beamDiam * 0.5f;
                float finishedLowerFloorY = supportStory == 0
                    ? lowerFloorY
                    : (lowerFloorY + beamHalfH + ConcreteSlabThicknessM);
                float slabSoffitY = deckY + beamHalfH;
                float propLen = MathF.Max(0.80f, slabSoffitY - finishedLowerFloorY);
                float propMidY = finishedLowerFloorY + propLen * 0.5f;
                Vector3 propHe = new Vector3(ShoringPropDiameterM * 0.5f, propLen * 0.5f, ShoringPropDiameterM * 0.5f);

                for (int vz = minGz + 1; vz <= maxGz; vz += 2)
                {
                    for (int vx = minGx + 1; vx <= maxGx; vx += 2)
                    {
                        bool anyAdjOcc =
                            _floorCellMask[(vz - 1) * GridDim + (vx - 1)] != 0 ||
                            _floorCellMask[(vz - 1) * GridDim + vx] != 0 ||
                            _floorCellMask[vz * GridDim + (vx - 1)] != 0 ||
                            _floorCellMask[vz * GridDim + vx] != 0;
                        if (!anyAdjOcc) continue;

                        bool inStairCut =
                            (_stairCutMask[(vz - 1) * GridDim + (vx - 1)] != 0 && _stairCutMask[vz * GridDim + vx] != 0) ||
                            (_stairCutMask[(vz - 1) * GridDim + vx] != 0 && _stairCutMask[vz * GridDim + (vx - 1)] != 0);
                        if (inStairCut) continue;

                        Vector2 locXZ = new Vector2((vx + graph.GridOriginX) * cellM, (vz + graph.GridOriginZ) * cellM);
                        Vector3 worldPos = graph.LocalToWorld3D(new Vector3(locXZ.X, propMidY, locXZ.Y));
                        int lowerSupportDag = supportStory > 0
                            ? FindAnyNearestStoryBeamDag(supportStory - 1, locXZ)
                            : FindNearestFoundationSlabDag(graph, locXZ);
                        if (lowerSupportDag < 0) lowerSupportDag = FindAnyNearestGroundPostDag(graph, locXZ);

                        int propDag = AppendPhysicalElementAndDag(
                            outElements, outDagEmits,
                            new PlanElementEmit
                            {
                                Kind = PlanElementKind.ShoringProp,
                                Stage = PlanBuildStage.Stage3_BeamsAndFloor,
                                StoryIndex = supportStory,
                                WallBayId = 0,
                                Position = worldPos,
                                Rotation = Quaternion.Identity,
                                LengthM = propLen,
                                DiameterM = ShoringPropDiameterM,
                                HalfExtents = propHe,
                                IsGrounded = false,
                                IsBuiltLocked = false
                            },
                            DagLayer.L2b_FloorBeamOrPlate,
                            DagRequiredTool.FormworkAndProps,
                            courseIndex: 0,
                            plannedEmbedDepthM: 0f,
                            needsPostGrooveOrMortise: false);

                        outMacroVolumes.Add(new PlannerMacroVolume
                        {
                            Position = worldPos,
                            Rotation = Quaternion.Identity,
                            HalfExtents = propHe,
                            Kind = PlanElementKind.ShoringProp,
                            Stage = PlanBuildStage.Stage3_BeamsAndFloor,
                            StoryIndex = supportStory,
                            IsCylinder = true
                        });

                        if (lowerSupportDag >= 0) AddDagEdge(outDagEdges, lowerSupportDag, propDag);
                        _shoringGridDag[vz * VertexDim + vx] = propDag;
                        LastEmittedShoringPropCount++;
                    }
                }
            }

            if (!steel)
            {
                EmitRcFloorOrRoofGirders(
                    graph, supportStory, deckStory, deckY, minGx, maxGx, minGz, maxGz, beamDiam,
                    outElements, outMacroVolumes, outDagEmits, outDagEdges);
            }
            else
            {
                // Celik (8.00m / 5 hucre) ana kat kirisleri
                const int maxBeamCells = 5;
                for (int vz = minGz; vz <= maxGz + 1; vz++)
                {
                    bool isRegularGirderLine = ((vz - minGz) & 1) == 0 || vz == maxGz + 1;
                    int gx = minGx;
                    while (gx <= maxGx)
                    {
                        bool southOcc = vz > 0 && _floorCellMask[(vz - 1) * GridDim + gx] != 0;
                        bool northOcc = vz < GridDim && _floorCellMask[vz * GridDim + gx] != 0;
                        bool isBoundary = southOcc != northOcc;
                        bool isStairEdge = (vz > 0 && _stairCutMask[(vz - 1) * GridDim + gx] != 0) ||
                                           (vz < GridDim && _stairCutMask[vz * GridDim + gx] != 0);
                        bool cutByChamfer =
                            (southOcc && !northOcc && IsChamferCuttingNorth(_floorCellChamfer[(vz - 1) * GridDim + gx])) ||
                            (northOcc && !southOcc && IsChamferCuttingSouth(_floorCellChamfer[vz * GridDim + gx]));

                        bool needHoriz = (southOcc || northOcc) &&
                                         !cutByChamfer &&
                                         _horizBeamDag[vz * GridDim + gx] < 0 &&
                                         _horizBeamBlockedByStair[vz * GridDim + gx] == 0 &&
                                         (isBoundary || isRegularGirderLine || isStairEdge);

                        if (!needHoriz) { gx++; continue; }

                        int runStart = gx;
                        gx++;
                        while (gx <= maxGx)
                        {
                            bool sO = vz > 0 && _floorCellMask[(vz - 1) * GridDim + gx] != 0;
                            bool nO = vz < GridDim && _floorCellMask[vz * GridDim + gx] != 0;
                            bool bnd = sO != nO;
                            bool stE = (vz > 0 && _stairCutMask[(vz - 1) * GridDim + gx] != 0) ||
                                       (vz < GridDim && _stairCutMask[vz * GridDim + gx] != 0);
                            bool chCut =
                                (sO && !nO && IsChamferCuttingNorth(_floorCellChamfer[(vz - 1) * GridDim + gx])) ||
                                (nO && !sO && IsChamferCuttingSouth(_floorCellChamfer[vz * GridDim + gx]));

                            bool needNext = (sO || nO) && !chCut &&
                                            _horizBeamDag[vz * GridDim + gx] < 0 &&
                                            _horizBeamBlockedByStair[vz * GridDim + gx] == 0 &&
                                            (bnd || isRegularGirderLine || stE);
                            if (!needNext) break;
                            gx++;
                        }
                        int runEnd = gx;

                        int segA = runStart;
                        while (segA < runEnd)
                        {
                            int segB = segA + 1;
                            while (segB < runEnd && (segB - segA) < maxBeamCells) segB++;

                            Vector2 locA = new Vector2((segA + graph.GridOriginX) * cellM, (vz + graph.GridOriginZ) * cellM);
                            Vector2 locB = new Vector2((segB + graph.GridOriginX) * cellM, (vz + graph.GridOriginZ) * cellM);

                            int parentA = ResolveGridVertexFloorBeamParent(supportStory, segA, vz, locA, allowHoriz: false);
                            int parentB = ResolveGridVertexFloorBeamParent(supportStory, segB, vz, locB, allowHoriz: false);

                            int girderDag = EmitModularFloorBeamSegment(
                                graph, supportStory, deckY, locA, locB,
                                parentA, parentB, beamDiam, steel: true,
                                outElements, outMacroVolumes, outDagEmits, outDagEdges);

                            for (int k = segA; k < segB; k++) _horizBeamDag[vz * GridDim + k] = girderDag;
                            segA = segB;
                        }
                    }
                }

                for (int vx = minGx; vx <= maxGx + 1; vx++)
                {
                    int gz = minGz;
                    while (gz <= maxGz)
                    {
                        bool westOcc = vx > 0 && _floorCellMask[gz * GridDim + (vx - 1)] != 0;
                        bool eastOcc = vx < GridDim && _floorCellMask[gz * GridDim + vx] != 0;
                        bool cutByChamfer =
                            (westOcc && !eastOcc && IsChamferCuttingEast(_floorCellChamfer[gz * GridDim + (vx - 1)])) ||
                            (eastOcc && !westOcc && IsChamferCuttingWest(_floorCellChamfer[gz * GridDim + vx]));

                        bool needVert = (westOcc || eastOcc) &&
                                        !cutByChamfer &&
                                        _vertBeamDag[gz * VertexDim + vx] < 0 &&
                                        _vertBeamBlockedByStair[gz * VertexDim + vx] == 0;
                        if (!needVert) { gz++; continue; }

                        int runStart = gz;
                        gz++;
                        while (gz <= maxGz)
                        {
                            bool wO = vx > 0 && _floorCellMask[gz * GridDim + (vx - 1)] != 0;
                            bool eO = vx < GridDim && _floorCellMask[gz * GridDim + vx] != 0;
                            bool chCut =
                                (wO && !eO && IsChamferCuttingEast(_floorCellChamfer[gz * GridDim + (vx - 1)])) ||
                                (eO && !wO && IsChamferCuttingWest(_floorCellChamfer[gz * GridDim + vx]));
                            if (!(wO || eO) || chCut ||
                                _vertBeamDag[gz * VertexDim + vx] >= 0 ||
                                _vertBeamBlockedByStair[gz * VertexDim + vx] != 0) break;
                            gz++;
                        }
                        int runEnd = gz;

                        int segA = runStart;
                        while (segA < runEnd)
                        {
                            int segB = segA + 1;
                            while (segB < runEnd && (segB - segA) < maxBeamCells)
                            {
                                if (HasHorizBeamTouchingVertex(vx, segB)) break;
                                segB++;
                            }

                            Vector2 locA = new Vector2((vx + graph.GridOriginX) * cellM, (segA + graph.GridOriginZ) * cellM);
                            Vector2 locB = new Vector2((vx + graph.GridOriginX) * cellM, (segB + graph.GridOriginZ) * cellM);

                            int parentA = ResolveGridVertexFloorBeamParent(supportStory, vx, segA, locA, allowHoriz: true);
                            int parentB = ResolveGridVertexFloorBeamParent(supportStory, vx, segB, locB, allowHoriz: true);

                            int joistDag = EmitModularFloorBeamSegment(
                                graph, supportStory, deckY, locA, locB,
                                parentA, parentB, beamDiam, steel: true,
                                outElements, outMacroVolumes, outDagEmits, outDagEdges);

                            for (int k = segA; k < segB; k++) _vertBeamDag[k * VertexDim + vx] = joistDag;
                            segA = segB;
                        }
                    }
                }
            }

            float xOrigin = (minGx + graph.GridOriginX) * cellM;
            float zOrigin = (minGz + graph.GridOriginZ) * cellM;
            float spanX = (maxGx - minGx + 1) * cellM;
            float spanZ = (maxGz - minGz + 1) * cellM;
            Vector3 zoneCenterW = graph.LocalToWorld3D(new Vector3(xOrigin + spanX * 0.5f, deckY + 0.16f, zOrigin + spanZ * 0.5f));
            outCoverageZones.Add(new PlanCoverageZoneSpec
            {
                Stage = PlanBuildStage.Stage3_BeamsAndFloor,
                ElementKind = PlanElementKind.FloorPlank,
                Center = zoneCenterW,
                Rotation = qYaw,
                HalfExtents = new Vector3(spanX * 0.48f, 0.25f, spanZ * 0.48f)
            });

            // Doseme plaklari (Betonarme: derzsiz monolitik dikdortgen plaklar; Celik/Pah: 1.60m oluklu celik paneller)
            float deckThick = steel ? SteelDeckThicknessM : ConcreteSlabThicknessM;
            float slabY = deckY + beamDiam * 0.5f + deckThick * 0.5f;
            const float panelGap = 0.01f;
            Vector3 rightW = Vector3.Transform(Vector3.UnitX, qYaw);
            Vector3 fwdW = Vector3.Transform(Vector3.UnitZ, qYaw);
            Quaternion rotEdgeX = CreateBasisRotation(fwdW, rightW, Vector3.UnitY);
            Quaternion rotEdgeZ = CreateBasisRotation(-rightW, fwdW, Vector3.UnitY);
            Quaternion rebarRotX = CreateFromToUp(rightW);
            Quaternion rebarRotZ = CreateFromToUp(fwdW);

            Array.Clear(_slabMergeVisited, 0, CellsPerStory);
            if (!steel)
            {
                EmitMonolithicElevatedConcreteSlabs(
                    graph,
                    supportStory,
                    slabStoryIndex: deckStory,
                    slabStage: PlanBuildStage.Stage3_BeamsAndFloor,
                    rebarLayer: DagLayer.L3_FloorDeckOrStair,
                    slabLayer: DagLayer.L3_FloorDeckOrStair,
                    slabTool: DagRequiredTool.ConcretePourBucket,
                    useTopStoryChamferLookup: false,
                    minGx, maxGx, minGz, maxGz,
                    cellM, slabY, deckThick, qYaw,
                    outElements, outMacroVolumes, outDagEmits, outDagEdges);
            }

            for (int gz = minGz; gz <= maxGz; gz++)
            {
                for (int gx = minGx; gx <= maxGx; gx++)
                {
                    int cIdx = gz * GridDim + gx;
                    if (_floorCellMask[cIdx] == 0 || _stairCutMask[cIdx] != 0) continue;
                    if (!steel && _slabMergeVisited[cIdx] != 0) continue;

                    CornerChamferMask ch = _floorCellChamfer[cIdx];
                    float z0 = (gz + graph.GridOriginZ) * cellM + panelGap * 0.5f;
                    float z1 = z0 + cellM - panelGap;
                    float bayLeftX = (gx + graph.GridOriginX) * cellM;
                    float bayRightX = bayLeftX + cellM;
                    float panelW;

                    if (!steel && ch == CornerChamferMask.None)
                    {
                        bool southExt = gz == 0 || _floorCellMask[(gz - 1) * GridDim + gx] == 0;
                        bool northExt = gz + 1 >= GridDim || _floorCellMask[(gz + 1) * GridDim + gx] == 0;
                        bool westExt = gx == 0 || _floorCellMask[gz * GridDim + (gx - 1)] == 0;
                        bool eastExt = gx + 1 >= GridDim || _floorCellMask[gz * GridDim + (gx + 1)] == 0;

                        z0 = (gz + graph.GridOriginZ) * cellM - (southExt ? ColumnHalfWidthM : -panelGap * 0.5f);
                        z1 = (gz + 1 + graph.GridOriginZ) * cellM + (northExt ? ColumnHalfWidthM : -panelGap * 0.5f);
                        float x0 = bayLeftX - (westExt ? ColumnHalfWidthM : -panelGap * 0.5f);
                        float x1 = bayRightX + (eastExt ? ColumnHalfWidthM : -panelGap * 0.5f);
                        bayLeftX = x0;
                        bayRightX = x1;
                        panelW = x1 - x0;
                    }
                    else
                    {
                        ClipFloorCellForChamfer(ch, gz, graph.GridOriginZ, cellM, z0, z1, ref bayLeftX, ref bayRightX);
                        panelW = (bayRightX - bayLeftX) - panelGap;
                    }

                    if (panelW < 0.20f) continue;
                    float zMid = (z0 + z1) * 0.5f;
                    float panelDepth = z1 - z0;

                    float centerX = (bayLeftX + bayRightX) * 0.5f;
                    int leftBeamDag = _vertBeamDag[gz * VertexDim + gx];
                    int rightBeamDag = _vertBeamDag[gz * VertexDim + (gx + 1)];
                    if (leftBeamDag < 0) leftBeamDag = FindSupportingStoryBeamDag(supportStory, new Vector2(bayLeftX, zMid), 0.75f);
                    if (rightBeamDag < 0) rightBeamDag = FindSupportingStoryBeamDag(supportStory, new Vector2(bayRightX, zMid), 0.75f);
                    if (leftBeamDag < 0) leftBeamDag = _horizBeamDag[gz * GridDim + gx];
                    if (rightBeamDag < 0) rightBeamDag = _horizBeamDag[(gz + 1) * GridDim + gx];
                    if (leftBeamDag < 0) leftBeamDag = FindAnyNearestStoryBeamDag(supportStory, new Vector2(centerX, zMid));
                    if (rightBeamDag < 0) rightBeamDag = leftBeamDag;

                    Vector3 worldPos = graph.LocalToWorld3D(new Vector3(centerX, slabY, zMid));
                    Vector3 halfExt = new Vector3(panelW * 0.5f, deckThick * 0.5f, panelDepth * 0.5f);

                    int sh00 = !steel ? _shoringGridDag[gz * VertexDim + gx] : -1;
                    int sh10 = !steel ? _shoringGridDag[gz * VertexDim + (gx + 1)] : -1;
                    int sh01 = !steel ? _shoringGridDag[(gz + 1) * VertexDim + gx] : -1;
                    int sh11 = !steel ? _shoringGridDag[(gz + 1) * VertexDim + (gx + 1)] : -1;

                    int rebarX = -1;
                    int rebarZ = -1;
                    int lastEdgeFormDag = -1;

                    if (!steel)
                    {
                        // Döşeme kenar kalıbı (dış sınır veya merdiven boşluğu kenarı)
                        for (int side = 0; side < 4; side++)
                        {
                            int nx = gx + (side == 2 ? -1 : side == 3 ? 1 : 0);
                            int nz = gz + (side == 0 ? -1 : side == 1 ? 1 : 0);
                            bool neighborOpen = (uint)nx >= GridDim || (uint)nz >= GridDim ||
                                                _floorCellMask[nz * GridDim + nx] == 0 ||
                                                _stairCutMask[nz * GridDim + nx] != 0;
                            if (!neighborOpen) continue;

                            float edgeSpan = side < 2 ? panelW : panelDepth;
                            float offX = side == 2 ? -(panelW * 0.5f + FormworkThicknessM * 0.5f) : (side == 3 ? (panelW * 0.5f + FormworkThicknessM * 0.5f) : 0f);
                            float offZ = side == 0 ? -(panelDepth * 0.5f + FormworkThicknessM * 0.5f) : (side == 1 ? (panelDepth * 0.5f + FormworkThicknessM * 0.5f) : 0f);
                            Quaternion edgeRot = side < 2 ? rotEdgeX : rotEdgeZ;
                            Vector3 edgePos = graph.LocalToWorld3D(new Vector3(centerX + offX, slabY, zMid + offZ));
                            Vector3 edgeHe = new Vector3(FormworkThicknessM * 0.5f, edgeSpan * 0.5f, deckThick * 0.5f);

                            int edgeFormDag = AppendPhysicalElementAndDag(
                                outElements, outDagEmits,
                                new PlanElementEmit
                                {
                                    Kind = PlanElementKind.FormworkPanel,
                                    Stage = PlanBuildStage.Stage3_BeamsAndFloor,
                                    StoryIndex = deckStory,
                                    WallBayId = 0,
                                    Position = edgePos,
                                    Rotation = edgeRot,
                                    LengthM = edgeSpan,
                                    DiameterM = deckThick,
                                    HalfExtents = edgeHe,
                                    IsGrounded = false,
                                    IsBuiltLocked = false
                                },
                                DagLayer.L2b_FloorBeamOrPlate,
                                DagRequiredTool.FormworkAndProps,
                                courseIndex: side,
                                plannedEmbedDepthM: 0f,
                                needsPostGrooveOrMortise: false);

                            outMacroVolumes.Add(new PlannerMacroVolume
                            {
                                Position = edgePos,
                                Rotation = edgeRot,
                                HalfExtents = edgeHe,
                                Kind = PlanElementKind.FormworkPanel,
                                Stage = PlanBuildStage.Stage3_BeamsAndFloor,
                                StoryIndex = deckStory,
                                IsCylinder = false
                            });

                            AddDagEdge(outDagEdges, leftBeamDag, edgeFormDag);
                            AddDagEdge(outDagEdges, rightBeamDag, edgeFormDag);
                            if (sh00 >= 0) AddDagEdge(outDagEdges, sh00, edgeFormDag);
                            if (sh10 >= 0) AddDagEdge(outDagEdges, sh10, edgeFormDag);
                            if (sh01 >= 0) AddDagEdge(outDagEdges, sh01, edgeFormDag);
                            if (sh11 >= 0) AddDagEdge(outDagEdges, sh11, edgeFormDag);
                            lastEdgeFormDag = edgeFormDag;
                            LastEmittedFormworkCount++;
                        }

                        // Döşeme çift yönlü çelik donatı hasırı (RebarCage)
                        float lenX = MathF.Max(0.20f, panelW - 0.12f);
                        float lenZ = MathF.Max(0.20f, panelDepth - 0.12f);
                        Vector3 rHeX = new Vector3(0.04f, lenX * 0.5f, 0.04f);
                        Vector3 rHeZ = new Vector3(0.04f, lenZ * 0.5f, 0.04f);
                        Vector3 rPosX = worldPos + Vector3.UnitY * 0.02f;
                        Vector3 rPosZ = worldPos - Vector3.UnitY * 0.02f;

                        rebarX = AppendPhysicalElementAndDag(
                            outElements, outDagEmits,
                            new PlanElementEmit
                            {
                                Kind = PlanElementKind.RebarCage,
                                Stage = PlanBuildStage.Stage3_BeamsAndFloor,
                                StoryIndex = deckStory,
                                WallBayId = 0,
                                Position = rPosX,
                                Rotation = rebarRotX,
                                LengthM = lenX,
                                DiameterM = 0.08f,
                                HalfExtents = rHeX,
                                IsGrounded = false,
                                IsBuiltLocked = false
                            },
                            DagLayer.L3_FloorDeckOrStair,
                            DagRequiredTool.RebarBundle,
                            courseIndex: gz - minGz,
                            plannedEmbedDepthM: 0f,
                            needsPostGrooveOrMortise: false);

                        rebarZ = AppendPhysicalElementAndDag(
                            outElements, outDagEmits,
                            new PlanElementEmit
                            {
                                Kind = PlanElementKind.RebarCage,
                                Stage = PlanBuildStage.Stage3_BeamsAndFloor,
                                StoryIndex = deckStory,
                                WallBayId = 0,
                                Position = rPosZ,
                                Rotation = rebarRotZ,
                                LengthM = lenZ,
                                DiameterM = 0.08f,
                                HalfExtents = rHeZ,
                                IsGrounded = false,
                                IsBuiltLocked = false
                            },
                            DagLayer.L3_FloorDeckOrStair,
                            DagRequiredTool.RebarBundle,
                            courseIndex: gz - minGz,
                            plannedEmbedDepthM: 0f,
                            needsPostGrooveOrMortise: false);

                        outMacroVolumes.Add(new PlannerMacroVolume
                        {
                            Position = rPosX,
                            Rotation = rebarRotX,
                            HalfExtents = rHeX,
                            Kind = PlanElementKind.RebarCage,
                            Stage = PlanBuildStage.Stage3_BeamsAndFloor,
                            StoryIndex = deckStory,
                            IsCylinder = true
                        });
                        outMacroVolumes.Add(new PlannerMacroVolume
                        {
                            Position = rPosZ,
                            Rotation = rebarRotZ,
                            HalfExtents = rHeZ,
                            Kind = PlanElementKind.RebarCage,
                            Stage = PlanBuildStage.Stage3_BeamsAndFloor,
                            StoryIndex = deckStory,
                            IsCylinder = true
                        });

                        AddDagEdge(outDagEdges, leftBeamDag, rebarX);
                        AddDagEdge(outDagEdges, rightBeamDag, rebarX);
                        AddDagEdge(outDagEdges, leftBeamDag, rebarZ);
                        AddDagEdge(outDagEdges, rightBeamDag, rebarZ);
                        if (lastEdgeFormDag >= 0)
                        {
                            AddDagEdge(outDagEdges, lastEdgeFormDag, rebarX);
                            AddDagEdge(outDagEdges, lastEdgeFormDag, rebarZ);
                        }
                    }

                    DagRequiredTool slabTool = steel ? DagRequiredTool.SteelBeamAndWrench : DagRequiredTool.ConcretePourBucket;
                    int slabDag = AppendPhysicalElementAndDag(
                        outElements, outDagEmits,
                        new PlanElementEmit
                        {
                            Kind = PlanElementKind.ConcreteSlabDeck,
                            Stage = PlanBuildStage.Stage3_BeamsAndFloor,
                            StoryIndex = deckStory,
                            WallBayId = 0,
                            Position = worldPos,
                            Rotation = qYaw,
                            LengthM = panelW,
                            DiameterM = panelDepth,
                            HalfExtents = halfExt,
                            IsGrounded = false,
                            IsBuiltLocked = false
                        },
                        DagLayer.L3_FloorDeckOrStair,
                        slabTool,
                        courseIndex: gz - minGz,
                        plannedEmbedDepthM: 0f,
                        needsPostGrooveOrMortise: false);

                    outMacroVolumes.Add(new PlannerMacroVolume
                    {
                        Position = worldPos,
                        Rotation = qYaw,
                        HalfExtents = halfExt,
                        Kind = PlanElementKind.ConcreteSlabDeck,
                        Stage = PlanBuildStage.Stage3_BeamsAndFloor,
                        StoryIndex = deckStory,
                        IsCylinder = false
                    });

                    AddDagEdge(outDagEdges, leftBeamDag, slabDag);
                    AddDagEdge(outDagEdges, rightBeamDag, slabDag);
                    if (rebarX >= 0) AddDagEdge(outDagEdges, rebarX, slabDag);
                    if (rebarZ >= 0) AddDagEdge(outDagEdges, rebarZ, slabDag);

                    if (!steel)
                    {
                        if (sh00 >= 0) AddDagEdge(outDagEdges, sh00, slabDag);
                        if (sh10 >= 0) AddDagEdge(outDagEdges, sh10, slabDag);
                        if (sh01 >= 0) AddDagEdge(outDagEdges, sh01, slabDag);
                        if (sh11 >= 0) AddDagEdge(outDagEdges, sh11, slabDag);
                    }
                }
            }

            // 1x2 Staircase13Step & 1x1 VerticalLadderHatch merdivenler
            for (int i = 0; i < graph.Stairwells.Count; i++)
            {
                ModularStairwellSpec st = graph.Stairwells[i];
                if (!st.IsValid || st.FromStory != supportStory) continue;

                if (st.StairKind == ModularStairKind.VerticalLadderHatch)
                {
                    EmitModularVerticalLadderHatch(
                        graph, in st, deckY, qYaw, steel,
                        outElements, outMacroVolumes, outDagEmits, outDagEdges);
                }
                else
                {
                    EmitModularStaircase13Step(
                        graph, in st, deckY, qYaw, beamDiam, steel,
                        outElements, outMacroVolumes, outDagEmits, outDagEdges);
                }
            }
        }

        private int EmitModularFloorBeamSegment(
            ModularBuildingPlanGraph graph,
            int storyIndex,
            float deckY,
            Vector2 localA,
            Vector2 localB,
            int parentDagA,
            int parentDagB,
            float beamDiam,
            bool steel,
            List<PlanElementEmit> outElements,
            List<PlannerMacroVolume> outMacroVolumes,
            List<StructuredPlanEmit> outDagEmits,
            List<DagEdgePair> outDagEdges,
            float trimStartM = 0f,
            float trimEndM = 0f)
        {
            Vector2 rawDeltaL = localB - localA;
            float rawLenL = rawDeltaL.Length();
            Vector2 effLocalA = localA;
            Vector2 effLocalB = localB;
            if (rawLenL > 0.45f && (MathF.Abs(trimStartM) > 1e-4f || MathF.Abs(trimEndM) > 1e-4f))
            {
                Vector2 dirL = rawDeltaL / rawLenL;
                float maxTrim = (rawLenL - 0.30f) * 0.48f;
                float ts = MathF.Min(trimStartM, maxTrim);
                float te = MathF.Min(trimEndM, maxTrim);
                effLocalA = localA + dirL * ts;
                effLocalB = localB - dirL * te;
            }

            Vector2 worldA = graph.LocalToWorldXZ(effLocalA);
            Vector2 worldB = graph.LocalToWorldXZ(effLocalB);
            Vector2 deltaW = worldB - worldA;
            float len = MathF.Max(0.24f, deltaW.Length());
            Vector3 dirW3 = deltaW.LengthSquared() > 1e-6f ? Vector3.Normalize(new Vector3(deltaW.X, 0f, deltaW.Y)) : Vector3.UnitX;
            Vector3 beamNormal = Vector3.Normalize(Vector3.Cross(dirW3, Vector3.UnitY));
            Quaternion rot = steel ? CreateFromToUp(dirW3) : CreateBasisRotation(beamNormal, dirW3, Vector3.UnitY);

            float beamHalfH = beamDiam * 0.5f;
            float beamHalfW = steel ? beamHalfH : ColumnHalfWidthM;
            Vector2 midW = (worldA + worldB) * 0.5f;
            Vector3 worldPos = new Vector3(midW.X, deckY, midW.Y);
            Vector3 he = steel
                ? new Vector3(beamHalfH, len * 0.5f, beamHalfH)
                : new Vector3(beamHalfW, len * 0.5f, beamHalfH);

            int beamDag = AppendPhysicalElementAndDag(
                outElements, outDagEmits,
                new PlanElementEmit
                {
                    Kind = PlanElementKind.FloorBeam,
                    Stage = PlanBuildStage.Stage3_BeamsAndFloor,
                    StoryIndex = storyIndex,
                    WallBayId = 0,
                    Position = worldPos,
                    Rotation = rot,
                    LengthM = len,
                    DiameterM = beamDiam,
                    HalfExtents = he,
                    IsGrounded = false,
                    IsBuiltLocked = false
                },
                DagLayer.L2b_FloorBeamOrPlate,
                steel ? DagRequiredTool.SteelBeamAndWrench : DagRequiredTool.ConcretePourBucket,
                courseIndex: 0,
                plannedEmbedDepthM: 0f,
                needsPostGrooveOrMortise: false);

            outMacroVolumes.Add(new PlannerMacroVolume
            {
                Position = worldPos,
                Rotation = rot,
                HalfExtents = he,
                Kind = PlanElementKind.FloorBeam,
                Stage = PlanBuildStage.Stage3_BeamsAndFloor,
                StoryIndex = storyIndex,
                IsCylinder = false
            });

            AddDagEdge(outDagEdges, parentDagA, beamDag);
            AddDagEdge(outDagEdges, parentDagB, beamDag);
            RecordStoryBeam(storyIndex, wallBayId: 0, beamDag, localA, localB, deckY);
            return beamDag;
        }

        private void EmitModularStaircase13Step(
            ModularBuildingPlanGraph graph,
            in ModularStairwellSpec st,
            float upperDeckY,
            Quaternion qYaw,
            float beamDiam,
            bool steel,
            List<PlanElementEmit> outElements,
            List<PlannerMacroVolume> outMacroVolumes,
            List<StructuredPlanEmit> outDagEmits,
            List<DagEdgePair> outDagEdges)
        {
            CellCoord c0 = st.OriginCell;
            CellCoord c1 = ModularBuildingPlanGraph.StepCellDir4(c0, st.Direction4);
            Vector2 c0Mid = ModularBuildingPlanGraph.CellToLocalCenterXZ(c0);
            Vector2 c1Mid = ModularBuildingPlanGraph.CellToLocalCenterXZ(c1);

            Vector2 flight2 = c1Mid - c0Mid;
            float fLen = flight2.Length();
            if (fLen < 0.5f) return;
            flight2 /= fLen;
            Vector2 side2 = new Vector2(flight2.Y, -flight2.X);

            float lowerBaseY = graph.BaseGroundY + st.FromStory * graph.StoryHeightM;
            Vector2 botXZ = c0Mid - flight2 * 0.22f;
            Vector2 topXZ = c1Mid + flight2 * 0.62f;
            Vector3 botLocal = new Vector3(botXZ.X, lowerBaseY + 0.16f, botXZ.Y);
            Vector3 topLocal = new Vector3(topXZ.X, upperDeckY - 0.04f, topXZ.Y);

            Vector2 headerMidLocal = c1Mid + flight2 * (ModularBuildingPlanGraph.HalfModuleM * 0.5f);
            int headerBeamDag = FindSupportingStoryBeamDag(st.FromStory, headerMidLocal, 0.75f);
            if (headerBeamDag < 0) headerBeamDag = FindAnyNearestStoryBeamDag(st.FromStory, headerMidLocal);

            int lowerSupportDag = -1;
            if (st.FromStory > 0)
            {
                lowerSupportDag = FindSupportingStoryBeamDag(st.FromStory - 1, botXZ, 1.20f);
                if (lowerSupportDag < 0) lowerSupportDag = FindAnyNearestStoryBeamDag(st.FromStory - 1, botXZ);
            }

            Vector3 sideW3 = Vector3.Transform(new Vector3(side2.X, 0f, side2.Y), qYaw);
            Quaternion treadRot = CreateBasisRotation(sideW3, Vector3.UnitY, Vector3.Cross(sideW3, Vector3.UnitY));

            Vector3 strDeltaLocal = topLocal - botLocal;
            Vector3 strDeltaW = Vector3.Transform(strDeltaLocal, qYaw);
            float stringerLen = strDeltaW.Length();
            Quaternion stringerRot = CreateFromToUp(strDeltaW / MathF.Max(1e-4f, stringerLen));
            float stringerDiam = MathF.Min(0.22f, beamDiam);
            const float stringerHalfOffset = 0.44f;

            DagRequiredTool stairTool = steel ? DagRequiredTool.SteelBeamAndWrench : DagRequiredTool.ConcretePourBucket;
            int leftStringerDag = -1;
            int rightStringerDag = -1;

            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 offLocal = new Vector3(side2.X * (side * stringerHalfOffset), 0f, side2.Y * (side * stringerHalfOffset));
                Vector3 midWorld = graph.LocalToWorld3D((botLocal + topLocal) * 0.5f + offLocal);
                Vector3 he = new Vector3(stringerDiam * 0.5f, stringerLen * 0.5f, stringerDiam * 0.5f);

                int strDag = AppendPhysicalElementAndDag(
                    outElements, outDagEmits,
                    new PlanElementEmit
                    {
                        Kind = PlanElementKind.FloorBeam,
                        Stage = PlanBuildStage.Stage3_BeamsAndFloor,
                        StoryIndex = st.FromStory,
                        WallBayId = 0,
                        Position = midWorld,
                        Rotation = stringerRot,
                        LengthM = stringerLen,
                        DiameterM = stringerDiam,
                        HalfExtents = he,
                        IsGrounded = false,
                        IsBuiltLocked = false
                    },
                    DagLayer.L3_FloorDeckOrStair,
                    stairTool,
                    courseIndex: side < 0 ? 0 : 1,
                    plannedEmbedDepthM: 0f,
                    needsPostGrooveOrMortise: false);

                outMacroVolumes.Add(new PlannerMacroVolume
                {
                    Position = midWorld,
                    Rotation = stringerRot,
                    HalfExtents = he,
                    Kind = PlanElementKind.FloorBeam,
                    Stage = PlanBuildStage.Stage3_BeamsAndFloor,
                    StoryIndex = st.FromStory,
                    IsCylinder = false
                });

                AddDagEdge(outDagEdges, headerBeamDag, strDag);
                if (lowerSupportDag >= 0) AddDagEdge(outDagEdges, lowerSupportDag, strDag);

                if (side < 0) leftStringerDag = strDag;
                else rightStringerDag = strDag;
            }

            const float treadWidthM = 1.20f;
            float treadDepthM = CanonicalCarpentrySpec.PlankWidthM;
            float treadThickM = 0.06f;
            Vector3 treadHe = new Vector3(treadWidthM * 0.5f, treadThickM * 0.5f, treadDepthM * 0.5f);

            for (int step = 0; step < StairStepCount; step++)
            {
                float t = (step + 0.5f) / StairStepCount;
                Vector3 posLocal = Vector3.Lerp(botLocal, topLocal, t) + Vector3.UnitY * 0.05f;
                Vector3 posWorld = graph.LocalToWorld3D(posLocal);
                bool groundedStarter = step == 0 && st.FromStory == 0;

                int treadDag = AppendPhysicalElementAndDag(
                    outElements, outDagEmits,
                    new PlanElementEmit
                    {
                        Kind = PlanElementKind.ConcreteSlabDeck,
                        Stage = PlanBuildStage.Stage3_BeamsAndFloor,
                        StoryIndex = st.FromStory,
                        WallBayId = 0,
                        Position = posWorld,
                        Rotation = treadRot,
                        LengthM = treadWidthM,
                        DiameterM = treadDepthM,
                        HalfExtents = treadHe,
                        IsGrounded = groundedStarter,
                        IsBuiltLocked = false
                    },
                    DagLayer.L3_FloorDeckOrStair,
                    stairTool,
                    courseIndex: step,
                    plannedEmbedDepthM: 0f,
                    needsPostGrooveOrMortise: false);

                outMacroVolumes.Add(new PlannerMacroVolume
                {
                    Position = posWorld,
                    Rotation = treadRot,
                    HalfExtents = treadHe,
                    Kind = PlanElementKind.ConcreteSlabDeck,
                    Stage = PlanBuildStage.Stage3_BeamsAndFloor,
                    StoryIndex = st.FromStory,
                    IsCylinder = false
                });

                AddDagEdge(outDagEdges, leftStringerDag, treadDag);
                AddDagEdge(outDagEdges, rightStringerDag, treadDag);
            }
        }

        private void EmitModularVerticalLadderHatch(
            ModularBuildingPlanGraph graph,
            in ModularStairwellSpec st,
            float upperDeckY,
            Quaternion qYaw,
            bool steel,
            List<PlanElementEmit> outElements,
            List<PlannerMacroVolume> outMacroVolumes,
            List<StructuredPlanEmit> outDagEmits,
            List<DagEdgePair> outDagEdges)
        {
            CellCoord c0 = st.OriginCell;
            Vector2 c0Mid = ModularBuildingPlanGraph.CellToLocalCenterXZ(c0);
            Vector2 wallDir2 = (st.Direction4 & 3) switch
            {
                0 => new Vector2(0f, 1f),
                1 => new Vector2(1f, 0f),
                2 => new Vector2(0f, -1f),
                _ => new Vector2(-1f, 0f)
            };
            Vector2 side2 = new Vector2(wallDir2.Y, -wallDir2.X);
            Vector2 ladderXZ = c0Mid + wallDir2 * 0.50f;

            float lowerBaseY = graph.BaseGroundY + st.FromStory * graph.StoryHeightM;
            float railLen = graph.StoryHeightM + 0.35f;
            float railMidY = lowerBaseY + 0.02f + railLen * 0.5f;
            const float railHalfSpan = 0.29f;
            const float railDiam = 0.10f;

            Vector2 headerMidLocal = c0Mid + wallDir2 * (ModularBuildingPlanGraph.HalfModuleM * 0.5f);
            int headerBeamDag = FindSupportingStoryBeamDag(st.FromStory, headerMidLocal, 0.90f);
            if (headerBeamDag < 0) headerBeamDag = FindAnyNearestStoryBeamDag(st.FromStory, headerMidLocal);

            int lowerSupportDag = -1;
            if (st.FromStory > 0)
            {
                lowerSupportDag = FindSupportingStoryBeamDag(st.FromStory - 1, ladderXZ, 1.20f);
                if (lowerSupportDag < 0) lowerSupportDag = FindAnyNearestStoryBeamDag(st.FromStory - 1, ladderXZ);
            }
            else
            {
                lowerSupportDag = FindNearestFoundationSlabDag(graph, ladderXZ);
            }

            DagRequiredTool ladderTool = steel ? DagRequiredTool.SteelBeamAndWrench : DagRequiredTool.ConcretePourBucket;
            int leftRailDag = -1;
            int rightRailDag = -1;
            for (int side = -1; side <= 1; side += 2)
            {
                Vector2 railLocalXZ = ladderXZ + side2 * (side * railHalfSpan);
                Vector3 railWorld = graph.LocalToWorld3D(new Vector3(railLocalXZ.X, railMidY, railLocalXZ.Y));
                Vector3 he = new Vector3(railDiam * 0.5f, railLen * 0.5f, railDiam * 0.5f);

                int railDag = AppendPhysicalElementAndDag(
                    outElements, outDagEmits,
                    new PlanElementEmit
                    {
                        Kind = PlanElementKind.FloorBeam,
                        Stage = PlanBuildStage.Stage3_BeamsAndFloor,
                        StoryIndex = st.FromStory,
                        WallBayId = 0,
                        Position = railWorld,
                        Rotation = Quaternion.Identity,
                        LengthM = railLen,
                        DiameterM = railDiam,
                        HalfExtents = he,
                        IsGrounded = false,
                        IsBuiltLocked = false
                    },
                    DagLayer.L3_FloorDeckOrStair,
                    ladderTool,
                    courseIndex: side < 0 ? 0 : 1,
                    plannedEmbedDepthM: 0f,
                    needsPostGrooveOrMortise: false);

                outMacroVolumes.Add(new PlannerMacroVolume
                {
                    Position = railWorld,
                    Rotation = Quaternion.Identity,
                    HalfExtents = he,
                    Kind = PlanElementKind.FloorBeam,
                    Stage = PlanBuildStage.Stage3_BeamsAndFloor,
                    StoryIndex = st.FromStory,
                    IsCylinder = false
                });

                AddDagEdge(outDagEdges, headerBeamDag, railDag);
                if (lowerSupportDag >= 0) AddDagEdge(outDagEdges, lowerSupportDag, railDag);

                if (side < 0) leftRailDag = railDag;
                else rightRailDag = railDag;
            }

            Vector3 sideW3 = Vector3.Transform(new Vector3(side2.X, 0f, side2.Y), qYaw);
            Quaternion rungRot = CreateBasisRotation(sideW3, Vector3.UnitY, Vector3.Cross(sideW3, Vector3.UnitY));

            const float rungWidthM = 0.58f;
            const float rungDepthM = 0.08f;
            const float rungSpacingM = 0.28f;
            float rungThickM = CanonicalCarpentrySpec.PlankThicknessM;
            Vector3 rungHe = new Vector3(rungWidthM * 0.5f, rungThickM * 0.5f, rungDepthM * 0.5f);

            int rungCount = System.Math.Clamp((int)MathF.Floor((graph.StoryHeightM + 0.05f) / rungSpacingM), 10, 12);
            for (int r = 0; r < rungCount; r++)
            {
                float y = lowerBaseY + (r + 1) * rungSpacingM;
                if (y > upperDeckY + 0.12f) break;
                Vector3 rungWorld = graph.LocalToWorld3D(new Vector3(ladderXZ.X, y, ladderXZ.Y));
                bool groundedStarter = r == 0 && st.FromStory == 0;

                int rungDag = AppendPhysicalElementAndDag(
                    outElements, outDagEmits,
                    new PlanElementEmit
                    {
                        Kind = PlanElementKind.VerticalLadderHatch,
                        Stage = PlanBuildStage.Stage3_BeamsAndFloor,
                        StoryIndex = st.FromStory,
                        WallBayId = 0,
                        Position = rungWorld,
                        Rotation = rungRot,
                        LengthM = rungWidthM,
                        DiameterM = rungDepthM,
                        HalfExtents = rungHe,
                        IsGrounded = groundedStarter,
                        IsBuiltLocked = false
                    },
                    DagLayer.L3_FloorDeckOrStair,
                    ladderTool,
                    courseIndex: r,
                    plannedEmbedDepthM: 0f,
                    needsPostGrooveOrMortise: false);

                outMacroVolumes.Add(new PlannerMacroVolume
                {
                    Position = rungWorld,
                    Rotation = rungRot,
                    HalfExtents = rungHe,
                    Kind = PlanElementKind.VerticalLadderHatch,
                    Stage = PlanBuildStage.Stage3_BeamsAndFloor,
                    StoryIndex = st.FromStory,
                    IsCylinder = false
                });

                AddDagEdge(outDagEdges, leftRailDag, rungDag);
                AddDagEdge(outDagEdges, rightRailDag, rungDag);
            }
        }

        private void EmitFlatTerraceConcreteOrSteelRoof(
            ModularBuildingPlanGraph graph,
            Quaternion qYaw,
            bool steel,
            float beamDiam,
            List<PlanElementEmit> outElements,
            List<PlanCoverageZoneSpec> outCoverageZones,
            List<PlannerMacroVolume> outMacroVolumes,
            List<StructuredPlanEmit> outDagEmits,
            List<DagEdgePair> outDagEdges)
        {
            int topStory = FindTopOccupiedStoryIndex(graph);
            if (topStory < 0) return;

            float terraceY = graph.BaseGroundY + (topStory + 1) * graph.StoryHeightM;
            float lowerFloorY = graph.BaseGroundY + topStory * graph.StoryHeightM;
            float cellM = ModularBuildingPlanGraph.HalfModuleM;

            Array.Clear(_floorCellMask, 0, CellsPerStory);
            Array.Clear(_stairCutMask, 0, CellsPerStory);
            Array.Fill(_horizBeamDag, -1, 0, HorizEdgesPerStory);
            Array.Fill(_vertBeamDag, -1, 0, VertEdgesPerStory);
            Array.Fill(_shoringGridDag, -1, 0, VerticesPerStory);

            int minGx = GridDim, maxGx = -1, minGz = GridDim, maxGz = -1;
            for (int gz = 0; gz < GridDim; gz++)
            {
                for (int gx = 0; gx < GridDim; gx++)
                {
                    if (!graph.IsCellOccupiedLocalIndex(topStory, gx, gz)) continue;
                    _floorCellMask[gz * GridDim + gx] = 1;
                    if (gx < minGx) minGx = gx;
                    if (gx > maxGx) maxGx = gx;
                    if (gz < minGz) minGz = gz;
                    if (gz > maxGz) maxGz = gz;
                }
            }
            if (maxGx < minGx) return;

            bool hasExplicitTopStair = false;
            for (int i = 0; i < graph.Stairwells.Count; i++)
            {
                ModularStairwellSpec st = graph.Stairwells[i];
                if (!st.IsValid || st.FromStory != topStory) continue;
                hasExplicitTopStair = true;
                CellCoord c0 = st.OriginCell;
                int gx0 = c0.X - graph.GridOriginX;
                int gz0 = c0.Z - graph.GridOriginZ;
                if ((uint)gx0 < GridDim && (uint)gz0 < GridDim) _stairCutMask[gz0 * GridDim + gx0] = 1;
                if (st.StairKind == ModularStairKind.Staircase13Step)
                {
                    CellCoord c1 = ModularBuildingPlanGraph.StepCellDir4(c0, st.Direction4);
                    int gx1 = c1.X - graph.GridOriginX;
                    int gz1 = c1.Z - graph.GridOriginZ;
                    if ((uint)gx1 < GridDim && (uint)gz1 < GridDim) _stairCutMask[gz1 * GridDim + gx1] = 1;
                }
            }

            bool hasSyntheticRoofHatch = false;
            ModularStairwellSpec syntheticRoofHatch = default;
            if (!hasExplicitTopStair)
            {
                // En ust katta teras merdiveni tanimli degilse alt kat merdiven bosluguyla cakismayan bir 1x1 teras cikis kapagi sec
                int occupiedCount = 0;
                int bestGx = -1, bestGz = -1;
                byte bestDir = 0;
                for (int gz = minGz; gz <= maxGz; gz++)
                {
                    for (int gx = minGx; gx <= maxGx; gx++)
                    {
                        if (_floorCellMask[gz * GridDim + gx] == 0) continue;
                        occupiedCount++;
                        bool overlapsLowerStair = false;
                        for (int s = 0; s < graph.Stairwells.Count; s++)
                        {
                            ModularStairwellSpec st = graph.Stairwells[s];
                            if (!st.IsValid) continue;
                            int sgx = st.OriginCell.X - graph.GridOriginX;
                            int sgz = st.OriginCell.Z - graph.GridOriginZ;
                            if (sgx == gx && sgz == gz) { overlapsLowerStair = true; break; }
                            if (st.StairKind == ModularStairKind.Staircase13Step)
                            {
                                CellCoord sc1 = ModularBuildingPlanGraph.StepCellDir4(st.OriginCell, st.Direction4);
                                if (sc1.X - graph.GridOriginX == gx && sc1.Z - graph.GridOriginZ == gz)
                                {
                                    overlapsLowerStair = true;
                                    break;
                                }
                            }
                        }
                        if (overlapsLowerStair) continue;

                        if (bestGx < 0)
                        {
                            if (gz + 1 >= GridDim || _floorCellMask[(gz + 1) * GridDim + gx] == 0) { bestGx = gx; bestGz = gz; bestDir = 0; }
                            else if (gx + 1 >= GridDim || _floorCellMask[gz * GridDim + (gx + 1)] == 0) { bestGx = gx; bestGz = gz; bestDir = 1; }
                            else if (gz - 1 < 0 || _floorCellMask[(gz - 1) * GridDim + gx] == 0) { bestGx = gx; bestGz = gz; bestDir = 2; }
                            else if (gx - 1 < 0 || _floorCellMask[gz * GridDim + (gx - 1)] == 0) { bestGx = gx; bestGz = gz; bestDir = 3; }
                        }

                        if (bestGx >= 0 && occupiedCount >= 2) break;
                    }
                    if (bestGx >= 0 && occupiedCount >= 2) break;
                }

                if (bestGx >= 0 && occupiedCount >= 2)
                {
                    _stairCutMask[bestGz * GridDim + bestGx] = 1;
                    hasSyntheticRoofHatch = true;
                    syntheticRoofHatch = new ModularStairwellSpec
                    {
                        OriginCell = new CellCoord(bestGx + graph.GridOriginX, bestGz + graph.GridOriginZ),
                        FromStory = (byte)topStory,
                        Direction4 = bestDir,
                        StairKind = ModularStairKind.VerticalLadderHatch,
                        ComponentIndex = 1,
                        IsValid = true
                    };
                }
            }

            Array.Clear(_horizBeamBlockedByStair, 0, HorizEdgesPerStory);
            Array.Clear(_vertBeamBlockedByStair, 0, VertEdgesPerStory);
            if (hasExplicitTopStair)
            {
                for (int i = 0; i < graph.Stairwells.Count; i++)
                {
                    ModularStairwellSpec st = graph.Stairwells[i];
                    if (!st.IsValid || st.FromStory != topStory || st.StairKind != ModularStairKind.Staircase13Step) continue;
                    CellCoord c0 = st.OriginCell;
                    CellCoord c1 = ModularBuildingPlanGraph.StepCellDir4(c0, st.Direction4);
                    int gx0 = c0.X - graph.GridOriginX, gz0 = c0.Z - graph.GridOriginZ;
                    int gx1 = c1.X - graph.GridOriginX, gz1 = c1.Z - graph.GridOriginZ;
                    if (gx0 == gx1)
                    {
                        int sharedVz = gz0 > gz1 ? gz0 : gz1;
                        if ((uint)gx0 < GridDim && (uint)sharedVz < VertexDim)
                            _horizBeamBlockedByStair[sharedVz * GridDim + gx0] = 1;
                    }
                    else if (gz0 == gz1)
                    {
                        int sharedVx = gx0 > gx1 ? gx0 : gx1;
                        if ((uint)sharedVx < VertexDim && (uint)gz0 < GridDim)
                            _vertBeamBlockedByStair[gz0 * VertexDim + sharedVx] = 1;
                    }
                }
            }

            if (!steel)
            {
                PopulateBeamGridFromStoryBeams(graph, topStory);
            }
            else
            {
                for (int i = 0; i < graph.WallBays.Count; i++)
                {
                    ModularWallBay bay = graph.WallBays[i];
                    if (bay.StoryIndex != topStory || bay.EdgeKind == ModularEdgeKind.ChamferExterior45) continue;
                    int plateDag = GetBayPlateDagId(bay.BayId);
                    if (plateDag < 0) continue;

                    int vxA = (int)MathF.Round(bay.LocalA.X / cellM - graph.GridOriginX);
                    int vzA = (int)MathF.Round(bay.LocalA.Y / cellM - graph.GridOriginZ);
                    int vxB = (int)MathF.Round(bay.LocalB.X / cellM - graph.GridOriginX);
                    int vzB = (int)MathF.Round(bay.LocalB.Y / cellM - graph.GridOriginZ);

                    if (vzA == vzB && (uint)vzA < VertexDim)
                    {
                        int x0 = vxA < vxB ? vxA : vxB;
                        int x1 = vxA < vxB ? vxB : vxA;
                        for (int gx = x0; gx < x1; gx++)
                            if ((uint)gx < GridDim) _horizBeamDag[vzA * GridDim + gx] = plateDag;
                    }
                    else if (vxA == vxB && (uint)vxA < VertexDim)
                    {
                        int z0 = vzA < vzB ? vzA : vzB;
                        int z1 = vzA < vzB ? vzB : vzA;
                        for (int gz = z0; gz < z1; gz++)
                            if ((uint)gz < GridDim) _vertBeamDag[gz * VertexDim + vxA] = plateDag;
                    }
                }
            }

            if (!steel)
            {
                float beamHalfH = beamDiam * 0.5f;
                float finishedLowerFloorY = topStory == 0
                    ? lowerFloorY
                    : (lowerFloorY + beamHalfH + ConcreteSlabThicknessM);
                float slabSoffitY = terraceY + beamHalfH;
                float propLen = MathF.Max(0.80f, slabSoffitY - finishedLowerFloorY);
                float propMidY = finishedLowerFloorY + propLen * 0.5f;
                Vector3 propHe = new Vector3(ShoringPropDiameterM * 0.5f, propLen * 0.5f, ShoringPropDiameterM * 0.5f);

                for (int vz = minGz + 1; vz <= maxGz; vz += 2)
                {
                    for (int vx = minGx + 1; vx <= maxGx; vx += 2)
                    {
                        bool anyAdjOcc =
                            _floorCellMask[(vz - 1) * GridDim + (vx - 1)] != 0 ||
                            _floorCellMask[(vz - 1) * GridDim + vx] != 0 ||
                            _floorCellMask[vz * GridDim + (vx - 1)] != 0 ||
                            _floorCellMask[vz * GridDim + vx] != 0;
                        if (!anyAdjOcc) continue;

                        Vector2 locXZ = new Vector2((vx + graph.GridOriginX) * cellM, (vz + graph.GridOriginZ) * cellM);
                        Vector3 propWorld = graph.LocalToWorld3D(new Vector3(locXZ.X, propMidY, locXZ.Y));
                        int lowerSupportDag = topStory > 0
                            ? FindAnyNearestStoryBeamDag(topStory - 1, locXZ)
                            : FindNearestFoundationSlabDag(graph, locXZ);
                        if (lowerSupportDag < 0) lowerSupportDag = FindAnyNearestGroundPostDag(graph, locXZ);

                        PlanBuildStage terracePropStage = topStory == 0
                            ? PlanBuildStage.Stage3_BeamsAndFloor
                            : PlanBuildStage.Stage4_RaftersAndRoof;
                        int propDag = AppendPhysicalElementAndDag(
                            outElements, outDagEmits,
                            new PlanElementEmit
                            {
                                Kind = PlanElementKind.ShoringProp,
                                Stage = terracePropStage,
                                StoryIndex = topStory,
                                WallBayId = 0,
                                Position = propWorld,
                                Rotation = Quaternion.Identity,
                                LengthM = propLen,
                                DiameterM = ShoringPropDiameterM,
                                HalfExtents = propHe,
                                IsGrounded = false,
                                IsBuiltLocked = false
                            },
                            DagLayer.L2b_FloorBeamOrPlate,
                            DagRequiredTool.FormworkAndProps,
                            courseIndex: 0,
                            plannedEmbedDepthM: 0f,
                            needsPostGrooveOrMortise: false);

                        outMacroVolumes.Add(new PlannerMacroVolume
                        {
                            Position = propWorld,
                            Rotation = Quaternion.Identity,
                            HalfExtents = propHe,
                            Kind = PlanElementKind.ShoringProp,
                            Stage = terracePropStage,
                            StoryIndex = topStory,
                            IsCylinder = true
                        });

                        if (lowerSupportDag >= 0) AddDagEdge(outDagEdges, lowerSupportDag, propDag);
                        _shoringGridDag[vz * VertexDim + vx] = propDag;
                        LastEmittedShoringPropCount++;
                    }
                }
            }

            DagRequiredTool roofTool = steel ? DagRequiredTool.SteelBeamAndWrench : DagRequiredTool.ConcretePourBucket;
            if (!steel)
            {
                EmitRcFloorOrRoofGirders(
                    graph, topStory, upperStory: -1, terraceY, minGx, maxGx, minGz, maxGz, beamDiam,
                    outElements, outMacroVolumes, outDagEmits, outDagEdges);
            }
            else
            {
                const int maxBeamCells = 5;
                for (int vz = minGz + 1; vz <= maxGz; vz++)
                {
                    if (((vz - minGz) % maxBeamCells) != 0) continue;
                    int gx = minGx;
                    while (gx <= maxGx)
                    {
                        bool interior = _floorCellMask[(vz - 1) * GridDim + gx] != 0 && _floorCellMask[vz * GridDim + gx] != 0;
                        if (!interior || _horizBeamDag[vz * GridDim + gx] >= 0) { gx++; continue; }

                        int runStart = gx;
                        while (gx <= maxGx &&
                               _floorCellMask[(vz - 1) * GridDim + gx] != 0 &&
                               _floorCellMask[vz * GridDim + gx] != 0 &&
                               _horizBeamDag[vz * GridDim + gx] < 0)
                        {
                            gx++;
                        }
                        int runEnd = gx;

                        int segA = runStart;
                        while (segA < runEnd)
                        {
                            int segB = System.Math.Min(runEnd, segA + maxBeamCells);
                            Vector2 locA = new Vector2((segA + graph.GridOriginX) * cellM, (vz + graph.GridOriginZ) * cellM);
                            Vector2 locB = new Vector2((segB + graph.GridOriginX) * cellM, (vz + graph.GridOriginZ) * cellM);
                            int parentA = ResolveGridVertexFloorBeamParent(topStory, segA, vz, locA, allowHoriz: false);
                            int parentB = ResolveGridVertexFloorBeamParent(topStory, segB, vz, locB, allowHoriz: false);
                            int gDag = EmitModularFloorBeamSegment(
                                graph, topStory, terraceY, locA, locB,
                                parentA, parentB, beamDiam, steel: true,
                                outElements, outMacroVolumes, outDagEmits, outDagEdges);
                            for (int k = segA; k < segB; k++) _horizBeamDag[vz * GridDim + k] = gDag;
                            segA = segB;
                        }
                    }
                }

                for (int vx = minGx; vx <= maxGx + 1; vx++)
                {
                    if (((vx - minGx) & 1) != 0 && vx != maxGx + 1) continue;
                    int gz = minGz;
                    while (gz <= maxGz)
                    {
                        bool westOcc = vx > 0 && _floorCellMask[gz * GridDim + (vx - 1)] != 0;
                        bool eastOcc = vx < GridDim && _floorCellMask[gz * GridDim + vx] != 0;
                        if (!(westOcc || eastOcc) || _vertBeamDag[gz * VertexDim + vx] >= 0) { gz++; continue; }

                        int runStart = gz;
                        while (gz <= maxGz)
                        {
                            bool wO = vx > 0 && _floorCellMask[gz * GridDim + (vx - 1)] != 0;
                            bool eO = vx < GridDim && _floorCellMask[gz * GridDim + vx] != 0;
                            if (!(wO || eO) || _vertBeamDag[gz * VertexDim + vx] >= 0) break;
                            gz++;
                        }
                        int runEnd = gz;

                        int segA = runStart;
                        while (segA < runEnd)
                        {
                            int segB = System.Math.Min(runEnd, segA + maxBeamCells);
                            Vector2 locA = new Vector2((vx + graph.GridOriginX) * cellM, (segA + graph.GridOriginZ) * cellM);
                            Vector2 locB = new Vector2((vx + graph.GridOriginX) * cellM, (segB + graph.GridOriginZ) * cellM);
                            int parentA = ResolveGridVertexFloorBeamParent(topStory, vx, segA, locA, allowHoriz: true);
                            int parentB = ResolveGridVertexFloorBeamParent(topStory, vx, segB, locB, allowHoriz: true);
                            int vDag = EmitModularFloorBeamSegment(
                                graph, topStory, terraceY, locA, locB,
                                parentA, parentB, beamDiam, steel: true,
                                outElements, outMacroVolumes, outDagEmits, outDagEdges);
                            for (int k = segA; k < segB; k++) _vertBeamDag[k * VertexDim + vx] = vDag;
                            segA = segB;
                        }
                    }
                }
            }

            float xOrigin = (minGx + graph.GridOriginX) * cellM;
            float zOrigin = (minGz + graph.GridOriginZ) * cellM;
            float spanX = (maxGx - minGx + 1) * cellM;
            float spanZ = (maxGz - minGz + 1) * cellM;
            float deckThick = steel ? SteelDeckThicknessM : ConcreteSlabThicknessM;
            float roofSlabY = terraceY + beamDiam * 0.5f + deckThick * 0.5f;

            outCoverageZones.Add(new PlanCoverageZoneSpec
            {
                Stage = PlanBuildStage.Stage4_RaftersAndRoof,
                ElementKind = PlanElementKind.RoofSheathing,
                Center = graph.LocalToWorld3D(new Vector3(xOrigin + spanX * 0.5f, roofSlabY + 0.10f, zOrigin + spanZ * 0.5f)),
                Rotation = qYaw,
                HalfExtents = new Vector3(spanX * 0.48f, 0.25f, spanZ * 0.48f)
            });

            // Monolitik teras plağı (ConcreteSlabDeck — derzsiz monolitik dikdortgen dokum, 0 ahsap besik mertek)
            const float panelGap = 0.01f;
            Vector3 rightW = Vector3.Transform(Vector3.UnitX, qYaw);
            Vector3 fwdW = Vector3.Transform(Vector3.UnitZ, qYaw);
            Quaternion rotEdgeX = CreateBasisRotation(fwdW, rightW, Vector3.UnitY);
            Quaternion rotEdgeZ = CreateBasisRotation(-rightW, fwdW, Vector3.UnitY);
            Quaternion rebarRotX = CreateFromToUp(rightW);
            Quaternion rebarRotZ = CreateFromToUp(fwdW);

            Array.Clear(_slabMergeVisited, 0, CellsPerStory);
            if (!steel)
            {
                EmitMonolithicElevatedConcreteSlabs(
                    graph,
                    supportStory: topStory,
                    slabStoryIndex: graph.StoryCount,
                    slabStage: PlanBuildStage.Stage4_RaftersAndRoof,
                    rebarLayer: DagLayer.L4a_RidgeAndRafter,
                    slabLayer: DagLayer.L4b_RoofPlank,
                    slabTool: roofTool,
                    useTopStoryChamferLookup: true,
                    minGx, maxGx, minGz, maxGz,
                    cellM, roofSlabY, deckThick, qYaw,
                    outElements, outMacroVolumes, outDagEmits, outDagEdges);
            }

            for (int gz = minGz; gz <= maxGz; gz++)
            {
                for (int gx = minGx; gx <= maxGx; gx++)
                {
                    int cIdx = gz * GridDim + gx;
                    if (_floorCellMask[cIdx] == 0 || _stairCutMask[cIdx] != 0) continue;
                    if (!steel && _slabMergeVisited[cIdx] != 0) continue;

                    CornerChamferMask ch = graph.GetCellChamferLocalIndex(topStory, gx, gz);
                    float z0 = (gz + graph.GridOriginZ) * cellM + panelGap * 0.5f;
                    float z1 = z0 + cellM - panelGap;
                    float x0 = (gx + graph.GridOriginX) * cellM + panelGap * 0.5f;
                    float x1 = x0 + cellM - panelGap;

                    if (!steel && ch == CornerChamferMask.None)
                    {
                        bool southExt = gz == 0 || _floorCellMask[(gz - 1) * GridDim + gx] == 0;
                        bool northExt = gz + 1 >= GridDim || _floorCellMask[(gz + 1) * GridDim + gx] == 0;
                        bool westExt = gx == 0 || _floorCellMask[gz * GridDim + (gx - 1)] == 0;
                        bool eastExt = gx + 1 >= GridDim || _floorCellMask[gz * GridDim + (gx + 1)] == 0;

                        z0 = (gz + graph.GridOriginZ) * cellM - (southExt ? ColumnHalfWidthM : -panelGap * 0.5f);
                        z1 = (gz + 1 + graph.GridOriginZ) * cellM + (northExt ? ColumnHalfWidthM : -panelGap * 0.5f);
                        x0 = (gx + graph.GridOriginX) * cellM - (westExt ? ColumnHalfWidthM : -panelGap * 0.5f);
                        x1 = (gx + 1 + graph.GridOriginX) * cellM + (eastExt ? ColumnHalfWidthM : -panelGap * 0.5f);
                    }

                    float zMid = (z0 + z1) * 0.5f;
                    float panelDepth = z1 - z0;
                    float xMid = (x0 + x1) * 0.5f;
                    float panelW = x1 - x0;

                    int beamParent = _horizBeamDag[gz * GridDim + gx];
                    if (beamParent < 0) beamParent = _horizBeamDag[(gz + 1) * GridDim + gx];
                    if (beamParent < 0) beamParent = _vertBeamDag[gz * VertexDim + gx];
                    if (beamParent < 0) beamParent = _vertBeamDag[gz * VertexDim + (gx + 1)];
                    if (beamParent < 0) beamParent = FindAnyNearestStoryBeamDag(topStory, new Vector2(xMid, zMid));

                    Vector3 worldPos = graph.LocalToWorld3D(new Vector3(xMid, roofSlabY, zMid));
                    Vector3 halfExt = new Vector3(panelW * 0.5f, deckThick * 0.5f, panelDepth * 0.5f);

                    int sh00 = !steel ? _shoringGridDag[gz * VertexDim + gx] : -1;
                    int sh10 = !steel ? _shoringGridDag[gz * VertexDim + (gx + 1)] : -1;
                    int sh01 = !steel ? _shoringGridDag[(gz + 1) * VertexDim + gx] : -1;
                    int sh11 = !steel ? _shoringGridDag[(gz + 1) * VertexDim + (gx + 1)] : -1;

                    int rebarX = -1;
                    int rebarZ = -1;
                    int lastEdgeFormDag = -1;

                    if (!steel)
                    {
                        // Teras döşeme kenar kalıbı (kapak açıklığı kenarları dahil)
                        for (int side = 0; side < 4; side++)
                        {
                            int nx = gx + (side == 2 ? -1 : side == 3 ? 1 : 0);
                            int nz = gz + (side == 0 ? -1 : side == 1 ? 1 : 0);
                            bool neighborOpen = (uint)nx >= GridDim || (uint)nz >= GridDim ||
                                                _floorCellMask[nz * GridDim + nx] == 0 ||
                                                _stairCutMask[nz * GridDim + nx] != 0;
                            if (!neighborOpen) continue;

                            float edgeSpan = side < 2 ? panelW : panelDepth;
                            float offX = side == 2 ? -(panelW * 0.5f + FormworkThicknessM * 0.5f) : (side == 3 ? (panelW * 0.5f + FormworkThicknessM * 0.5f) : 0f);
                            float offZ = side == 0 ? -(panelDepth * 0.5f + FormworkThicknessM * 0.5f) : (side == 1 ? (panelDepth * 0.5f + FormworkThicknessM * 0.5f) : 0f);
                            Quaternion edgeRot = side < 2 ? rotEdgeX : rotEdgeZ;
                            Vector3 edgePos = graph.LocalToWorld3D(new Vector3(xMid + offX, roofSlabY, zMid + offZ));
                            Vector3 edgeHe = new Vector3(FormworkThicknessM * 0.5f, edgeSpan * 0.5f, deckThick * 0.5f);

                            int edgeFormDag = AppendPhysicalElementAndDag(
                                outElements, outDagEmits,
                                new PlanElementEmit
                                {
                                    Kind = PlanElementKind.FormworkPanel,
                                    Stage = PlanBuildStage.Stage4_RaftersAndRoof,
                                    StoryIndex = graph.StoryCount,
                                    WallBayId = 0,
                                    Position = edgePos,
                                    Rotation = edgeRot,
                                    LengthM = edgeSpan,
                                    DiameterM = deckThick,
                                    HalfExtents = edgeHe,
                                    IsGrounded = false,
                                    IsBuiltLocked = false
                                },
                                DagLayer.L2b_FloorBeamOrPlate,
                                DagRequiredTool.FormworkAndProps,
                                courseIndex: side,
                                plannedEmbedDepthM: 0f,
                                needsPostGrooveOrMortise: false);

                            outMacroVolumes.Add(new PlannerMacroVolume
                            {
                                Position = edgePos,
                                Rotation = edgeRot,
                                HalfExtents = edgeHe,
                                Kind = PlanElementKind.FormworkPanel,
                                Stage = PlanBuildStage.Stage4_RaftersAndRoof,
                                StoryIndex = graph.StoryCount,
                                IsCylinder = false
                            });

                            if (beamParent >= 0) AddDagEdge(outDagEdges, beamParent, edgeFormDag);
                            if (sh00 >= 0) AddDagEdge(outDagEdges, sh00, edgeFormDag);
                            if (sh10 >= 0) AddDagEdge(outDagEdges, sh10, edgeFormDag);
                            if (sh01 >= 0) AddDagEdge(outDagEdges, sh01, edgeFormDag);
                            if (sh11 >= 0) AddDagEdge(outDagEdges, sh11, edgeFormDag);
                            lastEdgeFormDag = edgeFormDag;
                            LastEmittedFormworkCount++;
                        }

                        // Teras döşemesi donatı hasırı (RebarCage)
                        float lenX = MathF.Max(0.20f, panelW - 0.12f);
                        float lenZ = MathF.Max(0.20f, panelDepth - 0.12f);
                        Vector3 rHeX = new Vector3(0.04f, lenX * 0.5f, 0.04f);
                        Vector3 rHeZ = new Vector3(0.04f, lenZ * 0.5f, 0.04f);
                        Vector3 rPosX = worldPos + Vector3.UnitY * 0.02f;
                        Vector3 rPosZ = worldPos - Vector3.UnitY * 0.02f;

                        rebarX = AppendPhysicalElementAndDag(
                            outElements, outDagEmits,
                            new PlanElementEmit
                            {
                                Kind = PlanElementKind.RebarCage,
                                Stage = PlanBuildStage.Stage4_RaftersAndRoof,
                                StoryIndex = graph.StoryCount,
                                WallBayId = 0,
                                Position = rPosX,
                                Rotation = rebarRotX,
                                LengthM = lenX,
                                DiameterM = 0.08f,
                                HalfExtents = rHeX,
                                IsGrounded = false,
                                IsBuiltLocked = false
                            },
                            DagLayer.L4a_RidgeAndRafter,
                            DagRequiredTool.RebarBundle,
                            courseIndex: gz - minGz,
                            plannedEmbedDepthM: 0f,
                            needsPostGrooveOrMortise: false);

                        rebarZ = AppendPhysicalElementAndDag(
                            outElements, outDagEmits,
                            new PlanElementEmit
                            {
                                Kind = PlanElementKind.RebarCage,
                                Stage = PlanBuildStage.Stage4_RaftersAndRoof,
                                StoryIndex = graph.StoryCount,
                                WallBayId = 0,
                                Position = rPosZ,
                                Rotation = rebarRotZ,
                                LengthM = lenZ,
                                DiameterM = 0.08f,
                                HalfExtents = rHeZ,
                                IsGrounded = false,
                                IsBuiltLocked = false
                            },
                            DagLayer.L4a_RidgeAndRafter,
                            DagRequiredTool.RebarBundle,
                            courseIndex: gz - minGz,
                            plannedEmbedDepthM: 0f,
                            needsPostGrooveOrMortise: false);

                        outMacroVolumes.Add(new PlannerMacroVolume
                        {
                            Position = rPosX,
                            Rotation = rebarRotX,
                            HalfExtents = rHeX,
                            Kind = PlanElementKind.RebarCage,
                            Stage = PlanBuildStage.Stage4_RaftersAndRoof,
                            StoryIndex = graph.StoryCount,
                            IsCylinder = true
                        });
                        outMacroVolumes.Add(new PlannerMacroVolume
                        {
                            Position = rPosZ,
                            Rotation = rebarRotZ,
                            HalfExtents = rHeZ,
                            Kind = PlanElementKind.RebarCage,
                            Stage = PlanBuildStage.Stage4_RaftersAndRoof,
                            StoryIndex = graph.StoryCount,
                            IsCylinder = true
                        });

                        if (beamParent >= 0)
                        {
                            AddDagEdge(outDagEdges, beamParent, rebarX);
                            AddDagEdge(outDagEdges, beamParent, rebarZ);
                        }
                        if (lastEdgeFormDag >= 0)
                        {
                            AddDagEdge(outDagEdges, lastEdgeFormDag, rebarX);
                            AddDagEdge(outDagEdges, lastEdgeFormDag, rebarZ);
                        }
                    }

                    int roofSlabDag = AppendPhysicalElementAndDag(
                        outElements, outDagEmits,
                        new PlanElementEmit
                        {
                            Kind = PlanElementKind.ConcreteSlabDeck,
                            Stage = PlanBuildStage.Stage4_RaftersAndRoof,
                            StoryIndex = graph.StoryCount,
                            WallBayId = 0,
                            Position = worldPos,
                            Rotation = qYaw,
                            LengthM = panelW,
                            DiameterM = panelDepth,
                            HalfExtents = halfExt,
                            IsGrounded = false,
                            IsBuiltLocked = false
                        },
                        DagLayer.L4b_RoofPlank,
                        roofTool,
                        courseIndex: gz - minGz,
                        plannedEmbedDepthM: 0f,
                        needsPostGrooveOrMortise: false);

                    outMacroVolumes.Add(new PlannerMacroVolume
                    {
                        Position = worldPos,
                        Rotation = qYaw,
                        HalfExtents = halfExt,
                        Kind = PlanElementKind.ConcreteSlabDeck,
                        Stage = PlanBuildStage.Stage4_RaftersAndRoof,
                        StoryIndex = graph.StoryCount,
                        IsCylinder = false
                    });

                    if (beamParent >= 0) AddDagEdge(outDagEdges, beamParent, roofSlabDag);
                    if (rebarX >= 0) AddDagEdge(outDagEdges, rebarX, roofSlabDag);
                    if (rebarZ >= 0) AddDagEdge(outDagEdges, rebarZ, roofSlabDag);
                    if (!steel)
                    {
                        if (sh00 >= 0) AddDagEdge(outDagEdges, sh00, roofSlabDag);
                        if (sh10 >= 0) AddDagEdge(outDagEdges, sh10, roofSlabDag);
                        if (sh01 >= 0) AddDagEdge(outDagEdges, sh01, roofSlabDag);
                        if (sh11 >= 0) AddDagEdge(outDagEdges, sh11, roofSlabDag);
                    }
                }
            }

            if (hasExplicitTopStair)
            {
                for (int i = 0; i < graph.Stairwells.Count; i++)
                {
                    ModularStairwellSpec st = graph.Stairwells[i];
                    if (!st.IsValid || st.FromStory != topStory) continue;
                    if (st.StairKind == ModularStairKind.VerticalLadderHatch)
                    {
                        EmitModularVerticalLadderHatch(
                            graph, in st, terraceY, qYaw, steel,
                            outElements, outMacroVolumes, outDagEmits, outDagEdges);
                    }
                    else
                    {
                        EmitModularStaircase13Step(
                            graph, in st, terraceY, qYaw, beamDiam, steel,
                            outElements, outMacroVolumes, outDagEmits, outDagEdges);
                    }
                }
            }
            else if (hasSyntheticRoofHatch)
            {
                EmitModularVerticalLadderHatch(
                    graph, in syntheticRoofHatch, terraceY, qYaw, steel,
                    outElements, outMacroVolumes, outDagEmits, outDagEdges);
            }

            // 0.90m Teras cevre parapet duvari
            float parapetCenterY = terraceY + beamDiam * 0.5f + deckThick + ParapetHeightM * 0.5f;
            Span<float> pCuts = stackalloc float[MaxWallSegPerRow + 1];
            for (int i = 0; i < graph.WallBays.Count; i++)
            {
                ModularWallBay bay = graph.WallBays[i];
                if (bay.StoryIndex != topStory || bay.EdgeKind != ModularEdgeKind.Exterior || bay.SpanM < 0.30f)
                    continue;

                Vector2 deltaW = bay.WorldB - bay.WorldA;
                float lenW = deltaW.Length();
                if (lenW < 0.30f) continue;

                Vector2 dirW2 = deltaW / lenW;
                Vector3 dirW3 = new Vector3(dirW2.X, 0f, dirW2.Y);
                Vector3 wallNormal = Vector3.Normalize(Vector3.Cross(dirW3, Vector3.UnitY));
                Quaternion pRot = CreateBasisRotation(wallNormal, dirW3, Vector3.UnitY);

                int pSegs = FillRunningBondCuts(lenW, 0, MaxBrickBlockLengthM, pCuts, MaxWallSegPerRow);
                int plateDag = GetBayPlateDagId(bay.BayId);
                if (plateDag < 0) plateDag = FindAnyNearestStoryBeamDag(topStory, (bay.LocalA + bay.LocalB) * 0.5f);

                for (int s = 0; s < pSegs; s++)
                {
                    float t0 = pCuts[s] / lenW;
                    float t1 = pCuts[s + 1] / lenW;
                    float segLen = pCuts[s + 1] - pCuts[s];
                    if (segLen < 0.08f) continue;
                    Vector2 segMid = Vector2.Lerp(bay.WorldA, bay.WorldB, 0.5f * (t0 + t1));
                    Vector3 pPos = new Vector3(segMid.X, parapetCenterY, segMid.Y);
                    Vector3 pHe = new Vector3(0.12f, segLen * 0.5f, ParapetHeightM * 0.5f);

                    int paraDag = AppendPhysicalElementAndDag(
                        outElements, outDagEmits,
                        new PlanElementEmit
                        {
                            Kind = PlanElementKind.MasonryWallBlock,
                            Stage = PlanBuildStage.Stage4_RaftersAndRoof,
                            StoryIndex = graph.StoryCount,
                            WallBayId = bay.BayId,
                            Position = pPos,
                            Rotation = pRot,
                            LengthM = segLen,
                            DiameterM = ParapetHeightM,
                            HalfExtents = pHe,
                            IsGrounded = false,
                            IsBuiltLocked = false
                        },
                        DagLayer.L4c_RidgeCap,
                        DagRequiredTool.MasonryBlockAndMortar,
                        courseIndex: s,
                        plannedEmbedDepthM: 0f,
                        needsPostGrooveOrMortise: false);

                    outMacroVolumes.Add(new PlannerMacroVolume
                    {
                        Position = pPos,
                        Rotation = pRot,
                        HalfExtents = pHe,
                        Kind = PlanElementKind.MasonryWallBlock,
                        Stage = PlanBuildStage.Stage4_RaftersAndRoof,
                        StoryIndex = graph.StoryCount,
                        IsCylinder = false
                    });

                    if (plateDag >= 0) AddDagEdge(outDagEdges, plateDag, paraDag);
                }
            }
        }

        private void EmitModularRoofFraming(
            ModularBuildingPlanGraph graph,
            ModularRoofFramingResult roofResult,
            Quaternion qYaw,
            bool steel,
            float beamDiam,
            List<PlanElementEmit> outElements,
            List<PlanCoverageZoneSpec> outCoverageZones,
            List<PlannerMacroVolume> outMacroVolumes,
            List<StructuredPlanEmit> outDagEmits,
            List<DagEdgePair> outDagEdges)
        {
            int topStory = FindTopOccupiedStoryIndex(graph);
            if (topStory < 0) return;

            EmitModularAtticTieBeams(
                graph, topStory, roofResult.EaveY, steel, beamDiam,
                outElements, outMacroVolumes, outDagEmits, outDagEdges);

            int kingCount = roofResult.GableKingPosts.Count;
            int ridgeCount = roofResult.Ridges.Count;
            int rafterCount = roofResult.Rafters.Count;
            int plankCount = roofResult.Planks.Count;

            EnsureIntCapacity(ref _kingPostDagIds, kingCount);
            EnsureIntCapacity(ref _ridgeDagIds, ridgeCount);
            EnsureIntCapacity(ref _rafterDagIds, rafterCount);
            EnsureIntCapacity(ref _roofPlankDagIds, plankCount);
            Array.Fill(_kingPostDagIds, -1, 0, kingCount);
            Array.Fill(_ridgeDagIds, -1, 0, ridgeCount);
            Array.Fill(_rafterDagIds, -1, 0, rafterCount);
            Array.Fill(_roofPlankDagIds, -1, 0, plankCount);

            for (int i = 0; i < kingCount; i++)
            {
                GableKingPostSpec kp = roofResult.GableKingPosts[i];
                if (kp.IsGrounded || kp.SupportWallBayId < 0) continue;
                float h = kp.TopY - kp.BaseY;
                if (h < 0.20f) continue;

                int supportPlateDag = GetBayPlateDagId(kp.SupportWallBayId);
                if (supportPlateDag < 0) supportPlateDag = FindSupportingStoryBeamDag(topStory, kp.PositionLocalXZ, 0.55f);
                if (supportPlateDag < 0) continue;

                float diam = kp.DiameterM > 0.05f ? kp.DiameterM : 0.24f;
                Vector3 worldPos = graph.LocalToWorld3D(new Vector3(kp.PositionLocalXZ.X, kp.BaseY + h * 0.5f, kp.PositionLocalXZ.Y));
                Vector3 he = new Vector3(diam * 0.5f, h * 0.5f, diam * 0.5f);

                int kingDag = AppendPhysicalElementAndDag(
                    outElements, outDagEmits,
                    new PlanElementEmit
                    {
                        Kind = PlanElementKind.RidgeOrTieBeam,
                        Stage = PlanBuildStage.Stage4_RaftersAndRoof,
                        StoryIndex = topStory,
                        WallBayId = kp.SupportWallBayId,
                        Position = worldPos,
                        Rotation = Quaternion.Identity,
                        LengthM = h,
                        DiameterM = diam,
                        HalfExtents = he,
                        IsGrounded = false,
                        IsBuiltLocked = false
                    },
                    DagLayer.L4a_RidgeAndRafter,
                    steel ? DagRequiredTool.SteelBeamAndWrench : DagRequiredTool.ConcretePourBucket,
                    courseIndex: 0,
                    plannedEmbedDepthM: 0f,
                    needsPostGrooveOrMortise: false);

                outMacroVolumes.Add(new PlannerMacroVolume
                {
                    Position = worldPos,
                    Rotation = Quaternion.Identity,
                    HalfExtents = he,
                    Kind = PlanElementKind.RidgeOrTieBeam,
                    Stage = PlanBuildStage.Stage4_RaftersAndRoof,
                    StoryIndex = topStory,
                    IsCylinder = false
                });

                AddDagEdge(outDagEdges, supportPlateDag, kingDag);
                if ((uint)kp.KingPostId < (uint)_kingPostDagIds.Length)
                {
                    _kingPostDagIds[kp.KingPostId] = kingDag;
                }
            }

            // Kalkan duvar siralari
            Span<float> gCuts = stackalloc float[MaxWallSegPerRow + 1];
            for (int i = 0; i < roofResult.GableTriangleLogs.Count; i++)
            {
                GableTriangleLogSpec glog = roofResult.GableTriangleLogs[i];
                if (glog.LengthM < 0.25f) continue;

                int plateDag = GetBayPlateDagId(glog.WallBayId);
                if (plateDag < 0) plateDag = FindSupportingStoryBeamDag(topStory, new Vector2(glog.CenterLocal.X, glog.CenterLocal.Z), 0.75f);
                if (plateDag < 0) plateDag = FindAnyNearestStoryBeamDag(topStory, new Vector2(glog.CenterLocal.X, glog.CenterLocal.Z));

                float diam = glog.DiameterM > 0.05f ? glog.DiameterM : CourseHeightM;
                Quaternion worldRot = Quaternion.Normalize(qYaw * glog.RotationLocal);
                bool hasBaySlot = (uint)glog.WallBayId < (uint)_gableLastCourseDagByBay.Length;
                int prevL = (glog.CourseIndex > 0 && hasBaySlot) ? _gableLastCourseDagByBay[glog.WallBayId] : -1;
                int prevR = (glog.CourseIndex > 0 && hasBaySlot) ? _gableLastCourseDagRightByBay[glog.WallBayId] : -1;

                Vector3 baseCenterW = graph.LocalToWorld3D(glog.CenterLocal);
                Vector3 axisDirW = Vector3.Transform(Vector3.UnitY, worldRot);
                int segCount = FillRunningBondCuts(glog.LengthM, glog.CourseIndex, MaxBrickBlockLengthM, gCuts, MaxWallSegPerRow);

                int firstSegDag = -1;
                int lastSegDag = -1;
                for (int seg = 0; seg < segCount; seg++)
                {
                    float segLen = gCuts[seg + 1] - gCuts[seg];
                    if (segLen < 0.08f) continue;
                    Vector3 he = new Vector3(WallThicknessM * 0.45f, segLen * 0.5f, diam * 0.5f);
                    float offsetAlong = 0.5f * (gCuts[seg] + gCuts[seg + 1]) - 0.5f * glog.LengthM;
                    Vector3 worldPos = baseCenterW + axisDirW * offsetAlong;

                    int gDag = AppendPhysicalElementAndDag(
                        outElements, outDagEmits,
                        new PlanElementEmit
                        {
                            Kind = PlanElementKind.MasonryWallBlock,
                            Stage = PlanBuildStage.Stage4_RaftersAndRoof,
                            StoryIndex = topStory,
                            WallBayId = glog.WallBayId,
                            Position = worldPos,
                            Rotation = worldRot,
                            LengthM = segLen,
                            DiameterM = diam,
                            HalfExtents = he,
                            IsGrounded = false,
                            IsBuiltLocked = false
                        },
                        DagLayer.L2a_WallLog, DagRequiredTool.MasonryBlockAndMortar, glog.CourseIndex, 0f, false);

                    outMacroVolumes.Add(new PlannerMacroVolume
                    {
                        Position = worldPos,
                        Rotation = worldRot,
                        HalfExtents = he,
                        Kind = PlanElementKind.MasonryWallBlock,
                        Stage = PlanBuildStage.Stage4_RaftersAndRoof,
                        StoryIndex = topStory,
                        IsCylinder = false
                    });

                    if (prevL >= 0)
                    {
                        AddDagEdge(outDagEdges, prevL, gDag);
                        if (prevR >= 0 && prevR != prevL) AddDagEdge(outDagEdges, prevR, gDag);
                    }
                    else
                    {
                        AddDagEdge(outDagEdges, plateDag, gDag);
                    }
                    if (lastSegDag >= 0) AddDagEdge(outDagEdges, lastSegDag, gDag);

                    if (firstSegDag < 0) firstSegDag = gDag;
                    lastSegDag = gDag;
                }

                if (hasBaySlot && firstSegDag >= 0)
                {
                    _gableLastCourseDagByBay[glog.WallBayId] = firstSegDag;
                    _gableLastCourseDagRightByBay[glog.WallBayId] = lastSegDag;
                }
            }

            // Mahya kirisleri
            for (int i = 0; i < ridgeCount; i++)
            {
                RoofRidgeSpec ridge = roofResult.Ridges[i];
                Vector3 deltaLocal = ridge.EndLocal - ridge.StartLocal;
                float len = deltaLocal.Length();
                if (len < 0.20f) continue;

                int parentA = (uint)ridge.SupportKingPostIdA < (uint)kingCount ? _kingPostDagIds[ridge.SupportKingPostIdA] : -1;
                int parentB = (uint)ridge.SupportKingPostIdB < (uint)kingCount ? _kingPostDagIds[ridge.SupportKingPostIdB] : -1;

                if (parentA < 0) parentA = FindAnyNearestStoryBeamDag(topStory, new Vector2(ridge.StartLocal.X, ridge.StartLocal.Z));
                if (parentB < 0) parentB = FindAnyNearestStoryBeamDag(topStory, new Vector2(ridge.EndLocal.X, ridge.EndLocal.Z));

                float diam = ridge.DiameterM > 0.05f ? ridge.DiameterM : CanonicalCarpentrySpec.RidgeBeamDiameterM;
                Vector3 dirW = Vector3.Normalize(Vector3.Transform(deltaLocal / len, qYaw));
                Quaternion rotW = CreateFromToUp(dirW);

                int segs = len > 3.60f ? System.Math.Max(2, (int)MathF.Ceiling(len / ModularBuildingPlanGraph.FullBayM)) : 1;
                float segLen = len / segs;
                Vector3 he = new Vector3(diam * 0.5f, segLen * 0.5f, diam * 0.5f);

                int jointCap = System.Math.Min(segs, _ridgeJointDagScratch.Length - 1);
                _ridgeJointDagScratch[0] = parentA;
                _ridgeJointDagScratch[jointCap] = parentB;

                for (int k = 1; k < jointCap; k++)
                {
                    Vector3 jointLocal = Vector3.Lerp(ridge.StartLocal, ridge.EndLocal, (float)k / segs);
                    Vector2 jointXZ = new Vector2(jointLocal.X, jointLocal.Z);
                    int jointSupportDag = -1;

                    for (int kpIdx = 0; kpIdx < kingCount; kpIdx++)
                    {
                        if (Vector2.DistanceSquared(roofResult.GableKingPosts[kpIdx].PositionLocalXZ, jointXZ) <= 0.12f)
                        {
                            jointSupportDag = _kingPostDagIds[kpIdx];
                            break;
                        }
                    }

                    float kingH = jointLocal.Y - roofResult.EaveY;
                    if (jointSupportDag < 0 && kingH >= 0.20f)
                    {
                        int supportTieDag = FindSupportingStoryBeamDag(topStory, jointXZ, 0.55f);
                        if (supportTieDag >= 0)
                        {
                            const float trussKingDiam = 0.24f;
                            Vector3 kingWorldPos = graph.LocalToWorld3D(new Vector3(jointXZ.X, roofResult.EaveY + kingH * 0.5f, jointXZ.Y));
                            Vector3 kingHe = new Vector3(trussKingDiam * 0.5f, kingH * 0.5f, trussKingDiam * 0.5f);

                            jointSupportDag = AppendPhysicalElementAndDag(
                                outElements, outDagEmits,
                                new PlanElementEmit
                                {
                                    Kind = PlanElementKind.RidgeOrTieBeam,
                                    Stage = PlanBuildStage.Stage4_RaftersAndRoof,
                                    StoryIndex = topStory,
                                    WallBayId = 0,
                                    Position = kingWorldPos,
                                    Rotation = Quaternion.Identity,
                                    LengthM = kingH,
                                    DiameterM = trussKingDiam,
                                    HalfExtents = kingHe,
                                    IsGrounded = false,
                                    IsBuiltLocked = false
                                },
                                DagLayer.L4a_RidgeAndRafter, steel ? DagRequiredTool.SteelBeamAndWrench : DagRequiredTool.ConcretePourBucket, 0, 0f, false);

                            outMacroVolumes.Add(new PlannerMacroVolume
                            {
                                Position = kingWorldPos,
                                Rotation = Quaternion.Identity,
                                HalfExtents = kingHe,
                                Kind = PlanElementKind.RidgeOrTieBeam,
                                Stage = PlanBuildStage.Stage4_RaftersAndRoof,
                                StoryIndex = topStory,
                                IsCylinder = false
                            });

                            AddDagEdge(outDagEdges, supportTieDag, jointSupportDag);
                        }
                    }

                    _ridgeJointDagScratch[k] = jointSupportDag;
                }

                for (int s = 0; s < segs; s++)
                {
                    Vector3 segStartL = Vector3.Lerp(ridge.StartLocal, ridge.EndLocal, (float)s / segs);
                    Vector3 segEndL = Vector3.Lerp(ridge.StartLocal, ridge.EndLocal, (float)(s + 1) / segs);
                    Vector3 midW = graph.LocalToWorld3D((segStartL + segEndL) * 0.5f);

                    int ridgeDag = AppendPhysicalElementAndDag(
                        outElements, outDagEmits,
                        new PlanElementEmit
                        {
                            Kind = PlanElementKind.RidgeOrTieBeam,
                            Stage = PlanBuildStage.Stage4_RaftersAndRoof,
                            StoryIndex = graph.StoryCount,
                            WallBayId = 0,
                            Position = midW,
                            Rotation = rotW,
                            LengthM = segLen,
                            DiameterM = diam,
                            HalfExtents = he,
                            IsGrounded = false,
                            IsBuiltLocked = false
                        },
                        DagLayer.L4a_RidgeAndRafter, steel ? DagRequiredTool.SteelBeamAndWrench : DagRequiredTool.ConcretePourBucket, s, 0f, false);

                    outMacroVolumes.Add(new PlannerMacroVolume
                    {
                        Position = midW,
                        Rotation = rotW,
                        HalfExtents = he,
                        Kind = PlanElementKind.RidgeOrTieBeam,
                        Stage = PlanBuildStage.Stage4_RaftersAndRoof,
                        StoryIndex = graph.StoryCount,
                        IsCylinder = false
                    });

                    int segParentA = s < jointCap && _ridgeJointDagScratch[s] >= 0 ? _ridgeJointDagScratch[s] : parentA;
                    int segParentB = (s + 1) <= jointCap && _ridgeJointDagScratch[s + 1] >= 0 ? _ridgeJointDagScratch[s + 1] : parentB;
                    AddDagEdge(outDagEdges, segParentA, ridgeDag);
                    AddDagEdge(outDagEdges, segParentB, ridgeDag);

                    if (s == 0 && (uint)ridge.RidgeId < (uint)_ridgeDagIds.Length)
                    {
                        _ridgeDagIds[ridge.RidgeId] = ridgeDag;
                    }
                    RecordRidgeSegment(ridge.RidgeId, ridgeDag, segStartL, segEndL);
                }
            }

            // Cati mertekleri / celik makas kollari
            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = 0; i < rafterCount; i++)
                {
                    RoofRafterSpec raf = roofResult.Rafters[i];
                    bool isDiag = raf.Role == RoofRafterRole.Hip || raf.Role == RoofRafterRole.Valley;
                    if ((pass == 0 && !isDiag) || (pass == 1 && isDiag)) continue;

                    Vector3 deltaL = raf.TopLocal - raf.BottomLocal;
                    float len = deltaL.Length();
                    if (len < 0.20f) continue;

                    int plateDag = GetBayPlateDagId(raf.SupportPlateBayId);
                    if (plateDag < 0) plateDag = FindSupportingStoryBeamDag(topStory, new Vector2(raf.BottomLocal.X, raf.BottomLocal.Z), 0.75f);
                    if (plateDag < 0) plateDag = FindAnyNearestStoryBeamDag(topStory, new Vector2(raf.BottomLocal.X, raf.BottomLocal.Z));

                    int upperParentDag = ResolveRafterUpperParentDag(roofResult, in raf, topStory);

                    float diam = raf.DiameterM > 0.05f ? raf.DiameterM : DefaultRafterDiameterM;
                    Vector3 dirW = Vector3.Normalize(Vector3.Transform(deltaL / len, qYaw));
                    Quaternion rotW = CreateFromToUp(dirW);

                    int segs = len > MaxConcreteSpanSegM ? System.Math.Max(2, (int)MathF.Ceiling(len / MaxConcreteSpanSegM)) : 1;
                    float segLen = len / segs;
                    Vector3 he = new Vector3(diam * 0.5f, segLen * 0.5f, diam * 0.5f);

                    for (int s = 0; s < segs; s++)
                    {
                        Vector3 segBotL = Vector3.Lerp(raf.BottomLocal, raf.TopLocal, (float)s / segs);
                        Vector3 segTopL = Vector3.Lerp(raf.BottomLocal, raf.TopLocal, (float)(s + 1) / segs);
                        Vector3 midW = graph.LocalToWorld3D((segBotL + segTopL) * 0.5f);

                        int rafDag = AppendPhysicalElementAndDag(
                            outElements, outDagEmits,
                            new PlanElementEmit
                            {
                                Kind = PlanElementKind.Rafter,
                                Stage = PlanBuildStage.Stage4_RaftersAndRoof,
                                StoryIndex = graph.StoryCount,
                                WallBayId = raf.FacetId,
                                Position = midW,
                                Rotation = rotW,
                                LengthM = segLen,
                                DiameterM = diam,
                                HalfExtents = he,
                                IsGrounded = false,
                                IsBuiltLocked = false
                            },
                            DagLayer.L4a_RidgeAndRafter, steel ? DagRequiredTool.SteelBeamAndWrench : DagRequiredTool.ConcretePourBucket, s, 0f, false);

                        outMacroVolumes.Add(new PlannerMacroVolume
                        {
                            Position = midW,
                            Rotation = rotW,
                            HalfExtents = he,
                            Kind = PlanElementKind.Rafter,
                            Stage = PlanBuildStage.Stage4_RaftersAndRoof,
                            StoryIndex = graph.StoryCount,
                            IsCylinder = false
                        });

                        AddDagEdge(outDagEdges, plateDag, rafDag);
                        AddDagEdge(outDagEdges, upperParentDag, rafDag);

                        if (s == 0 && (uint)raf.RafterId < (uint)_rafterDagIds.Length)
                        {
                            _rafterDagIds[raf.RafterId] = rafDag;
                        }
                        RecordRafterSegment(raf.RafterId, rafDag, segBotL, segTopL);
                    }
                }
            }

            // Cati kapsama bolgeleri
            float pitchRad = roofResult.PitchDeg * (MathF.PI / 180f);
            float cosPitch = MathF.Max(0.25f, MathF.Cos(pitchRad));
            for (int f = 0; f < roofResult.Facets.Count; f++)
            {
                RoofFacetSpec facet = roofResult.Facets[f];
                float slopeSpanLen = facet.SlopeRunM / cosPitch;
                if (facet.EaveLengthM < 0.25f || slopeSpanLen < 0.25f) continue;

                Vector3 centerLocal =
                    facet.EaveOriginLocal +
                    facet.EaveDirLocal * (facet.EaveLengthM * 0.5f) +
                    facet.UpSlopeDirLocal * (slopeSpanLen * 0.5f) +
                    facet.SlopeNormalLocal * 0.13f;
                Quaternion qLocal = CreateBasisRotation(
                    facet.EaveDirLocal,
                    facet.SlopeNormalLocal,
                    Vector3.Cross(facet.EaveDirLocal, facet.SlopeNormalLocal));

                outCoverageZones.Add(new PlanCoverageZoneSpec
                {
                    Stage = PlanBuildStage.Stage4_RaftersAndRoof,
                    ElementKind = PlanElementKind.RoofSheathing,
                    Center = graph.LocalToWorld3D(centerLocal),
                    Rotation = Quaternion.Normalize(qYaw * qLocal),
                    HalfExtents = new Vector3(facet.EaveLengthM * 0.48f, 0.25f, slopeSpanLen * 0.48f)
                });
            }

            // Cati betonarme teras / sac kaplama siralari (L4b_RoofPlank)
            float roofCoverThick = steel ? SteelDeckThicknessM : 0.08f;
            for (int i = 0; i < plankCount; i++)
            {
                RoofPlankSpec rp = roofResult.Planks[i];
                if (rp.LengthM < 0.05f || rp.WidthM < 0.02f) continue;

                Vector3 worldPos = graph.LocalToWorld3D(rp.CenterLocal);
                Quaternion worldRot = Quaternion.Normalize(qYaw * rp.RotationLocal);
                Vector3 halfExt = new Vector3(rp.LengthM * 0.5f, MathF.Max(rp.ThicknessM, roofCoverThick) * 0.5f, rp.WidthM * 0.5f);

                int plankDag = AppendPhysicalElementAndDag(
                    outElements, outDagEmits,
                    new PlanElementEmit
                    {
                        Kind = PlanElementKind.RoofSheathing,
                        Stage = PlanBuildStage.Stage4_RaftersAndRoof,
                        StoryIndex = graph.StoryCount,
                        WallBayId = rp.FacetId,
                        Position = worldPos,
                        Rotation = worldRot,
                        LengthM = rp.LengthM,
                        DiameterM = rp.WidthM,
                        HalfExtents = halfExt,
                        IsGrounded = false,
                        IsBuiltLocked = false
                    },
                    DagLayer.L4b_RoofPlank,
                    steel ? DagRequiredTool.SteelBeamAndWrench : DagRequiredTool.ConcretePourBucket,
                    courseIndex: rp.RowIndex,
                    plannedEmbedDepthM: 0f,
                    needsPostGrooveOrMortise: false);

                outMacroVolumes.Add(new PlannerMacroVolume
                {
                    Position = worldPos,
                    Rotation = worldRot,
                    HalfExtents = halfExt,
                    Kind = PlanElementKind.RoofSheathing,
                    Stage = PlanBuildStage.Stage4_RaftersAndRoof,
                    StoryIndex = graph.StoryCount,
                    IsCylinder = false
                });

                int leftRafDag = ResolveRafterSegmentDagNear(rp.LeftRafterId, rp.CenterLocal);
                int rightRafDag = ResolveRafterSegmentDagNear(rp.RightRafterId, rp.CenterLocal);
                if (leftRafDag < 0 && rightRafDag < 0)
                {
                    int fallbackPlate = (uint)rp.FacetId < (uint)roofResult.Facets.Count
                        ? GetBayPlateDagId(roofResult.Facets[rp.FacetId].LinkedWallPlateBayId)
                        : -1;
                    if (fallbackPlate < 0) fallbackPlate = FindAnyNearestStoryBeamDag(topStory, new Vector2(rp.CenterLocal.X, rp.CenterLocal.Z));
                    AddDagEdge(outDagEdges, fallbackPlate, plankDag);
                }
                else
                {
                    AddDagEdge(outDagEdges, leftRafDag, plankDag);
                    AddDagEdge(outDagEdges, rightRafDag, plankDag);
                }

                if ((uint)rp.PlankId < (uint)_roofPlankDagIds.Length)
                {
                    _roofPlankDagIds[rp.PlankId] = plankDag;
                }
            }

            // Mahya kapaklari (L4c_RidgeCap)
            for (int i = 0; i < roofResult.RidgeCaps.Count; i++)
            {
                RidgeCapSpec cap = roofResult.RidgeCaps[i];
                if (cap.LengthM < 0.05f) continue;

                Vector3 worldPos = graph.LocalToWorld3D(cap.CenterLocal);
                Quaternion worldRot = Quaternion.Normalize(qYaw * cap.RotationLocal);
                Vector3 halfExt = new Vector3(cap.LengthM * 0.5f, cap.ThicknessM * 0.5f, cap.WidthM * 0.5f);

                int capDag = AppendPhysicalElementAndDag(
                    outElements, outDagEmits,
                    new PlanElementEmit
                    {
                        Kind = PlanElementKind.RoofSheathing,
                        Stage = PlanBuildStage.Stage4_RaftersAndRoof,
                        StoryIndex = graph.StoryCount,
                        WallBayId = cap.RidgeId,
                        Position = worldPos,
                        Rotation = worldRot,
                        LengthM = cap.LengthM,
                        DiameterM = cap.WidthM,
                        HalfExtents = halfExt,
                        IsGrounded = false,
                        IsBuiltLocked = false
                    },
                    DagLayer.L4c_RidgeCap,
                    steel ? DagRequiredTool.SteelBeamAndWrench : DagRequiredTool.ConcretePourBucket,
                    courseIndex: 0,
                    plannedEmbedDepthM: 0f,
                    needsPostGrooveOrMortise: false);

                outMacroVolumes.Add(new PlannerMacroVolume
                {
                    Position = worldPos,
                    Rotation = worldRot,
                    HalfExtents = halfExt,
                    Kind = PlanElementKind.RoofSheathing,
                    Stage = PlanBuildStage.Stage4_RaftersAndRoof,
                    StoryIndex = graph.StoryCount,
                    IsCylinder = false
                });

                int leftTopDag = (uint)cap.LeftTopPlankId < (uint)_roofPlankDagIds.Length ? _roofPlankDagIds[cap.LeftTopPlankId] : -1;
                int rightTopDag = (uint)cap.RightTopPlankId < (uint)_roofPlankDagIds.Length ? _roofPlankDagIds[cap.RightTopPlankId] : -1;

                if (leftTopDag >= 0 || rightTopDag >= 0)
                {
                    AddDagEdge(outDagEdges, leftTopDag, capDag);
                    AddDagEdge(outDagEdges, rightTopDag, capDag);
                }
                else
                {
                    int ridgeDag = ResolveRidgeSegmentDagNear(cap.RidgeId, cap.CenterLocal);
                    AddDagEdge(outDagEdges, ridgeDag, capDag);
                }
            }
        }

        private void EmitModularAtticTieBeams(
            ModularBuildingPlanGraph graph,
            int topStory,
            float eaveY,
            bool steel,
            float beamDiam,
            List<PlanElementEmit> outElements,
            List<PlannerMacroVolume> outMacroVolumes,
            List<StructuredPlanEmit> outDagEmits,
            List<DagEdgePair> outDagEdges)
        {
            float cellM = ModularBuildingPlanGraph.HalfModuleM;
            float tieDiam = beamDiam;
            float tieRad = tieDiam * 0.5f;

            Array.Clear(_floorCellMask, 0, CellsPerStory);
            Array.Fill(_horizBeamDag, -1, 0, HorizEdgesPerStory);
            Array.Fill(_vertBeamDag, -1, 0, VertEdgesPerStory);

            int minGx = GridDim, maxGx = -1, minGz = GridDim, maxGz = -1;
            for (int gz = 0; gz < GridDim; gz++)
            {
                for (int gx = 0; gx < GridDim; gx++)
                {
                    if (!graph.IsCellOccupiedLocalIndex(topStory, gx, gz)) continue;
                    _floorCellMask[gz * GridDim + gx] = 1;
                    if (gx < minGx) minGx = gx;
                    if (gx > maxGx) maxGx = gx;
                    if (gz < minGz) minGz = gz;
                    if (gz > maxGz) maxGz = gz;
                }
            }
            if (maxGx < minGx) return;

            if (!steel)
            {
                PopulateBeamGridFromStoryBeams(graph, topStory);
            }
            else
            {
                for (int i = 0; i < graph.WallBays.Count; i++)
                {
                    ModularWallBay bay = graph.WallBays[i];
                    if (bay.StoryIndex != topStory || bay.EdgeKind == ModularEdgeKind.ChamferExterior45) continue;
                    int plateDag = GetBayPlateDagId(bay.BayId);
                    if (plateDag < 0) continue;

                    int vxA = (int)MathF.Round(bay.LocalA.X / cellM - graph.GridOriginX);
                    int vzA = (int)MathF.Round(bay.LocalA.Y / cellM - graph.GridOriginZ);
                    int vxB = (int)MathF.Round(bay.LocalB.X / cellM - graph.GridOriginX);
                    int vzB = (int)MathF.Round(bay.LocalB.Y / cellM - graph.GridOriginZ);

                    if (vzA == vzB && (uint)vzA < VertexDim)
                    {
                        int x0 = vxA < vxB ? vxA : vxB;
                        int x1 = vxA < vxB ? vxB : vxA;
                        for (int gx = x0; gx < x1; gx++)
                            if ((uint)gx < GridDim) _horizBeamDag[vzA * GridDim + gx] = plateDag;
                    }
                    else if (vxA == vxB && (uint)vxA < VertexDim)
                    {
                        int z0 = vzA < vzB ? vzA : vzB;
                        int z1 = vzA < vzB ? vzB : vzA;
                        for (int gz = z0; gz < z1; gz++)
                            if ((uint)gz < GridDim) _vertBeamDag[gz * VertexDim + vxA] = plateDag;
                    }
                }
            }

            const int maxTieCells = 2;
            EmitAtticTieBeamAxisPass(graph, topStory, eaveY, minGx, maxGx, minGz, maxGz, tieDiam, tieRad, steel, alongZ: false, maxSegCells: maxTieCells, outElements, outMacroVolumes, outDagEmits, outDagEdges);
            EmitAtticTieBeamAxisPass(graph, topStory, eaveY, minGx, maxGx, minGz, maxGz, tieDiam, tieRad, steel, alongZ: true, maxSegCells: maxTieCells, outElements, outMacroVolumes, outDagEmits, outDagEdges);
        }

        private void EmitAtticTieBeamAxisPass(
            ModularBuildingPlanGraph graph,
            int topStory,
            float eaveY,
            int minGx,
            int maxGx,
            int minGz,
            int maxGz,
            float tieDiam,
            float tieRad,
            bool steel,
            bool alongZ,
            int maxSegCells,
            List<PlanElementEmit> outElements,
            List<PlannerMacroVolume> outMacroVolumes,
            List<StructuredPlanEmit> outDagEmits,
            List<DagEdgePair> outDagEdges)
        {
            float cellM = ModularBuildingPlanGraph.HalfModuleM;
            DagRequiredTool tieTool = steel ? DagRequiredTool.SteelBeamAndWrench : DagRequiredTool.ConcretePourBucket;
            float tieHalfW = steel ? tieRad : ColumnHalfWidthM;

            if (!alongZ)
            {
                for (int vz = minGz + 1; vz <= maxGz; vz++)
                {
                    if (((vz - minGz) & 1) != 0) continue;
                    int gx = minGx;
                    while (gx <= maxGx)
                    {
                        bool interior = _floorCellMask[(vz - 1) * GridDim + gx] != 0 && _floorCellMask[vz * GridDim + gx] != 0;
                        if (!interior || _horizBeamDag[vz * GridDim + gx] >= 0) { gx++; continue; }

                        int runStart = gx;
                        while (gx <= maxGx &&
                               _floorCellMask[(vz - 1) * GridDim + gx] != 0 &&
                               _floorCellMask[vz * GridDim + gx] != 0 &&
                               _horizBeamDag[vz * GridDim + gx] < 0)
                        {
                            gx++;
                        }
                        int runEnd = gx;

                        int segA = runStart;
                        while (segA < runEnd)
                        {
                            int segB = segA + 1;
                            while (segB < runEnd && (segB - segA) < maxSegCells)
                            {
                                if (HasVertBeamTouchingVertex(segB, vz)) break;
                                segB++;
                            }

                            Vector2 locA = new Vector2((segA + graph.GridOriginX) * cellM, (vz + graph.GridOriginZ) * cellM);
                            Vector2 locB = new Vector2((segB + graph.GridOriginX) * cellM, (vz + graph.GridOriginZ) * cellM);
                            int parentA = ResolveGridVertexFloorBeamParent(topStory, segA, vz, locA, allowHoriz: false);
                            int parentB = ResolveGridVertexFloorBeamParent(topStory, segB, vz, locB, allowHoriz: false);

                            Vector2 wA = graph.LocalToWorldXZ(locA);
                            Vector2 wB = graph.LocalToWorldXZ(locB);
                            Vector2 dW = wB - wA;
                            float len = dW.Length();
                            if (len >= 0.30f)
                            {
                                Vector3 dirW3 = new Vector3(dW.X / len, 0f, dW.Y / len);
                                Quaternion rot = steel
                                    ? CreateFromToUp(dirW3)
                                    : CreateBasisRotation(Vector3.Normalize(Vector3.Cross(dirW3, Vector3.UnitY)), dirW3, Vector3.UnitY);
                                Vector3 pos = new Vector3((wA.X + wB.X) * 0.5f, eaveY, (wA.Y + wB.Y) * 0.5f);
                                Vector3 he = new Vector3(tieHalfW, len * 0.5f, tieRad);

                                int tieDag = AppendPhysicalElementAndDag(
                                    outElements, outDagEmits,
                                    new PlanElementEmit
                                    {
                                        Kind = PlanElementKind.RidgeOrTieBeam,
                                        Stage = PlanBuildStage.Stage4_RaftersAndRoof,
                                        StoryIndex = topStory,
                                        WallBayId = 0,
                                        Position = pos,
                                        Rotation = rot,
                                        LengthM = len,
                                        DiameterM = tieDiam,
                                        HalfExtents = he,
                                        IsGrounded = false,
                                        IsBuiltLocked = false
                                    },
                                    DagLayer.L2b_FloorBeamOrPlate, tieTool, 0, 0f, false);

                                outMacroVolumes.Add(new PlannerMacroVolume
                                {
                                    Position = pos,
                                    Rotation = rot,
                                    HalfExtents = he,
                                    Kind = PlanElementKind.RidgeOrTieBeam,
                                    Stage = PlanBuildStage.Stage4_RaftersAndRoof,
                                    StoryIndex = topStory,
                                    IsCylinder = false
                                });

                                AddDagEdge(outDagEdges, parentA, tieDag);
                                AddDagEdge(outDagEdges, parentB, tieDag);
                                RecordStoryBeam(topStory, 0, tieDag, locA, locB, eaveY);
                                for (int k = segA; k < segB; k++) _horizBeamDag[vz * GridDim + k] = tieDag;
                            }
                            segA = segB;
                        }
                    }
                }
            }
            else
            {
                for (int vx = minGx + 1; vx <= maxGx; vx++)
                {
                    if (((vx - minGx) & 1) != 0) continue;
                    int gz = minGz;
                    while (gz <= maxGz)
                    {
                        bool interior = _floorCellMask[gz * GridDim + (vx - 1)] != 0 && _floorCellMask[gz * GridDim + vx] != 0;
                        if (!interior || _vertBeamDag[gz * VertexDim + vx] >= 0) { gz++; continue; }

                        int runStart = gz;
                        while (gz <= maxGz &&
                               _floorCellMask[gz * GridDim + (vx - 1)] != 0 &&
                               _floorCellMask[gz * GridDim + vx] != 0 &&
                               _vertBeamDag[gz * VertexDim + vx] < 0)
                        {
                            gz++;
                        }
                        int runEnd = gz;

                        int segA = runStart;
                        while (segA < runEnd)
                        {
                            int segB = segA + 1;
                            while (segB < runEnd && (segB - segA) < maxSegCells)
                            {
                                if (HasHorizBeamTouchingVertex(vx, segB)) break;
                                segB++;
                            }

                            Vector2 locA = new Vector2((vx + graph.GridOriginX) * cellM, (segA + graph.GridOriginZ) * cellM);
                            Vector2 locB = new Vector2((vx + graph.GridOriginX) * cellM, (segB + graph.GridOriginZ) * cellM);
                            int parentA = ResolveGridVertexFloorBeamParent(topStory, vx, segA, locA, allowHoriz: true);
                            int parentB = ResolveGridVertexFloorBeamParent(topStory, vx, segB, locB, allowHoriz: true);

                            Vector2 wA = graph.LocalToWorldXZ(locA);
                            Vector2 wB = graph.LocalToWorldXZ(locB);
                            Vector2 dW = wB - wA;
                            float len = dW.Length();
                            if (len >= 0.30f)
                            {
                                Vector3 dirW3 = new Vector3(dW.X / len, 0f, dW.Y / len);
                                Quaternion rot = steel
                                    ? CreateFromToUp(dirW3)
                                    : CreateBasisRotation(Vector3.Normalize(Vector3.Cross(dirW3, Vector3.UnitY)), dirW3, Vector3.UnitY);
                                Vector3 pos = new Vector3((wA.X + wB.X) * 0.5f, eaveY, (wA.Y + wB.Y) * 0.5f);
                                Vector3 he = new Vector3(tieHalfW, len * 0.5f, tieRad);

                                int tieDag = AppendPhysicalElementAndDag(
                                    outElements, outDagEmits,
                                    new PlanElementEmit
                                    {
                                        Kind = PlanElementKind.RidgeOrTieBeam,
                                        Stage = PlanBuildStage.Stage4_RaftersAndRoof,
                                        StoryIndex = topStory,
                                        WallBayId = 0,
                                        Position = pos,
                                        Rotation = rot,
                                        LengthM = len,
                                        DiameterM = tieDiam,
                                        HalfExtents = he,
                                        IsGrounded = false,
                                        IsBuiltLocked = false
                                    },
                                    DagLayer.L2b_FloorBeamOrPlate, tieTool, 0, 0f, false);

                                outMacroVolumes.Add(new PlannerMacroVolume
                                {
                                    Position = pos,
                                    Rotation = rot,
                                    HalfExtents = he,
                                    Kind = PlanElementKind.RidgeOrTieBeam,
                                    Stage = PlanBuildStage.Stage4_RaftersAndRoof,
                                    StoryIndex = topStory,
                                    IsCylinder = false
                                });

                                AddDagEdge(outDagEdges, parentA, tieDag);
                                AddDagEdge(outDagEdges, parentB, tieDag);
                                RecordStoryBeam(topStory, 0, tieDag, locA, locB, eaveY);
                                for (int k = segA; k < segB; k++) _vertBeamDag[k * VertexDim + vx] = tieDag;
                            }
                            segA = segB;
                        }
                    }
                }
            }
        }

        // ==================== BETONARME KANONIK COK-KATLI KOLON & HATIL MOTORU (0-GC) ====================

        private static int ChooseBalancedRcBayStepCells(int remainCells, int totalRunCells)
        {
            if (remainCells <= 3 || totalRunCells <= 3) return remainCells;
            if (totalRunCells <= 6)
            {
                if (remainCells == 4) return 2;
                if (remainCells == 5) return 3;
                if (remainCells == 6) return 2;
                return remainCells;
            }

            if (remainCells <= 4) return remainCells;
            if (remainCells == 5) return 3;
            if (remainCells == 6) return 3;
            if (remainCells == 7) return 4;
            return 3;
        }

        private static bool IsVertexCutOffBySingleCellChamfer(ModularBuildingPlanGraph graph, int story, int vx, int vz)
        {
            bool sw = vx > 0 && vz > 0 && graph.IsCellOccupiedLocalIndex(story, vx - 1, vz - 1);
            bool se = vx < GridDim && vz > 0 && graph.IsCellOccupiedLocalIndex(story, vx, vz - 1);
            bool nw = vx > 0 && vz < GridDim && graph.IsCellOccupiedLocalIndex(story, vx - 1, vz);
            bool ne = vx < GridDim && vz < GridDim && graph.IsCellOccupiedLocalIndex(story, vx, vz);

            int cnt = (sw ? 1 : 0) + (se ? 1 : 0) + (nw ? 1 : 0) + (ne ? 1 : 0);
            if (cnt != 1) return false;

            if (sw) return graph.GetCellChamferLocalIndex(story, vx - 1, vz - 1) == CornerChamferMask.CutNorthEast;
            if (se) return graph.GetCellChamferLocalIndex(story, vx, vz - 1) == CornerChamferMask.CutNorthWest;
            if (nw) return graph.GetCellChamferLocalIndex(story, vx - 1, vz) == CornerChamferMask.CutSouthEast;
            return graph.GetCellChamferLocalIndex(story, vx, vz) == CornerChamferMask.CutSouthWest;
        }

        private static void GetChamferEndpointVertices(int gx, int gz, CornerChamferMask ch, out int ax, out int az, out int bx, out int bz)
        {
            switch (ch)
            {
                case CornerChamferMask.CutNorthEast:
                    ax = gx; az = gz + 1; bx = gx + 1; bz = gz; return;
                case CornerChamferMask.CutNorthWest:
                    ax = gx; az = gz; bx = gx + 1; bz = gz + 1; return;
                case CornerChamferMask.CutSouthEast:
                    ax = gx; az = gz; bx = gx + 1; bz = gz + 1; return;
                default:
                    ax = gx; az = gz + 1; bx = gx + 1; bz = gz; return;
            }
        }

        private static int CountOccupiedCellsTouchingVertex(ModularBuildingPlanGraph graph, int story, int vx, int vz)
        {
            int cnt = 0;
            if (vx > 0 && vz > 0 && graph.IsCellOccupiedLocalIndex(story, vx - 1, vz - 1)) cnt++;
            if (vx < GridDim && vz > 0 && graph.IsCellOccupiedLocalIndex(story, vx, vz - 1)) cnt++;
            if (vx > 0 && vz < GridDim && graph.IsCellOccupiedLocalIndex(story, vx - 1, vz)) cnt++;
            if (vx < GridDim && vz < GridDim && graph.IsCellOccupiedLocalIndex(story, vx, vz)) cnt++;
            return cnt;
        }

        private static bool IsInteriorVertexAtLeastTwoCellsFromExterior(ModularBuildingPlanGraph graph, int story, int vx, int vz)
        {
            if (vx < 2 || vx > GridDim - 2 || vz < 2 || vz > GridDim - 2) return false;
            for (int dz = -2; dz <= 1; dz++)
            {
                for (int dx = -2; dx <= 1; dx++)
                {
                    if ((dx == -2 || dx == 1) && (dz == -2 || dz == 1)) continue;
                    if (!graph.IsCellOccupiedLocalIndex(story, vx + dx, vz + dz)) return false;
                }
            }
            return true;
        }

        private static bool IsVertexOnStairwellInteriorSharedEdge(ModularBuildingPlanGraph graph, int fromStory, int vx, int vz)
        {
            for (int i = 0; i < graph.Stairwells.Count; i++)
            {
                ModularStairwellSpec st = graph.Stairwells[i];
                if (!st.IsValid || st.FromStory != fromStory || st.StairKind != ModularStairKind.Staircase13Step) continue;
                CellCoord c0 = st.OriginCell;
                CellCoord c1 = ModularBuildingPlanGraph.StepCellDir4(c0, st.Direction4);
                int gx0 = c0.X - graph.GridOriginX, gz0 = c0.Z - graph.GridOriginZ;
                int gx1 = c1.X - graph.GridOriginX, gz1 = c1.Z - graph.GridOriginZ;
                if (gx0 == gx1)
                {
                    int sharedVz = gz0 > gz1 ? gz0 : gz1;
                    if (vz == sharedVz && (vx == gx0 || vx == gx0 + 1)) return true;
                }
                else if (gz0 == gz1)
                {
                    int sharedVx = gx0 > gx1 ? gx0 : gx1;
                    if (vx == sharedVx && (vz == gz0 || vz == gz0 + 1)) return true;
                }
            }
            return false;
        }

        private void EnsureSynthColCapacity(int needed)
        {
            if (_synthCols.Length < needed)
            {
                int cap = _synthCols.Length;
                while (cap < needed) cap *= 2;
                Array.Resize(ref _synthCols, cap);
            }
        }

        private static float EstimateGroundYNearLocal(ModularBuildingPlanGraph graph, Vector2 localXZ)
        {
            if (graph.Posts.Count == 0) return graph.BaseGroundY;
            float bestSq = float.MaxValue;
            float bestY = graph.BaseGroundY;
            for (int i = 0; i < graph.Posts.Count; i++)
            {
                float dSq = Vector2.DistanceSquared(localXZ, graph.Posts[i].LocalXZ);
                if (dSq < bestSq)
                {
                    bestSq = dSq;
                    bestY = graph.Posts[i].GroundY;
                }
            }
            return bestY;
        }

        private void SynthesizeColumnsForModularZeroGc(ModularBuildingPlanGraph graph, bool steel)
        {
            _synthColCount = 0;
            Array.Fill(_vertexToSynthCol, -1, 0, VerticesPerStory);
            Array.Clear(_storyVertexHasCol, 0, _storyVertexHasCol.Length);

            float cellM = ModularBuildingPlanGraph.HalfModuleM;
            int rawCount = graph.Posts.Count;
            EnsureSynthColCapacity(System.Math.Max(64, rawCount + 64));

            if (steel)
            {
                for (int i = 0; i < rawCount; i++)
                {
                    ModularPostSpec p = graph.Posts[i];
                    int vx = (int)MathF.Round(p.LocalXZ.X / cellM - graph.GridOriginX);
                    int vz = (int)MathF.Round(p.LocalXZ.Y / cellM - graph.GridOriginZ);
                    bool snapped = (uint)vx < VertexDim && (uint)vz < VertexDim &&
                                   MathF.Abs((vx + graph.GridOriginX) * cellM - p.LocalXZ.X) <= 0.12f &&
                                   MathF.Abs((vz + graph.GridOriginZ) * cellM - p.LocalXZ.Y) <= 0.12f;

                    _synthCols[_synthColCount] = new SynthesizedColumnSpec
                    {
                        Vx = snapped ? (short)vx : (short)-1,
                        Vz = snapped ? (short)vz : (short)-1,
                        LocalXZ = p.LocalXZ,
                        WorldXZ = p.WorldXZ,
                        GroundY = p.GroundY,
                        BaseY = p.BaseY,
                        TopY = p.TopY,
                        PlannedEmbedDepthM = p.PlannedEmbedDepthM,
                        MinStory = p.MinStory,
                        MaxStory = p.MaxStory,
                        IsGrounded = p.IsGrounded,
                        IsBuiltLocked = p.IsBuiltLocked
                    };
                    if (snapped)
                    {
                        _vertexToSynthCol[vz * VertexDim + vx] = _synthColCount;
                        int minS = System.Math.Clamp((int)p.MinStory, 0, ModularBuildingPlanGraph.MaxStories - 1);
                        int maxS = System.Math.Clamp((int)p.MaxStory, minS, ModularBuildingPlanGraph.MaxStories - 1);
                        for (int s = minS; s <= maxS; s++)
                        {
                            _storyVertexHasCol[s * VerticesPerStory + vz * VertexDim + vx] = 1;
                        }
                    }
                    _synthColCount++;
                }
                return;
            }

            // BETONARME (!steel):
            // 1) Mevcut graph.Posts kayitlarini iceri al
            for (int i = 0; i < rawCount; i++)
            {
                ModularPostSpec p = graph.Posts[i];
                int vx = (int)MathF.Round(p.LocalXZ.X / cellM - graph.GridOriginX);
                int vz = (int)MathF.Round(p.LocalXZ.Y / cellM - graph.GridOriginZ);
                bool snapped = (uint)vx < VertexDim && (uint)vz < VertexDim &&
                               MathF.Abs((vx + graph.GridOriginX) * cellM - p.LocalXZ.X) <= 0.12f &&
                               MathF.Abs((vz + graph.GridOriginZ) * cellM - p.LocalXZ.Y) <= 0.12f;

                int minS = System.Math.Clamp((int)p.MinStory, 0, ModularBuildingPlanGraph.MaxStories - 1);
                int maxS = System.Math.Clamp((int)p.MaxStory, minS, ModularBuildingPlanGraph.MaxStories - 1);

                if (snapped)
                {
                    int vFlat = vz * VertexDim + vx;
                    for (int s = minS; s <= maxS; s++)
                    {
                        _storyVertexHasCol[s * VerticesPerStory + vFlat] = 1;
                    }
                    int existing = _vertexToSynthCol[vFlat];
                    if (existing >= 0)
                    {
                        ref SynthesizedColumnSpec ex = ref _synthCols[existing];
                        if (minS < ex.MinStory) ex.MinStory = (byte)minS;
                        if (maxS > ex.MaxStory) ex.MaxStory = (byte)maxS;
                        ex.IsGrounded |= p.IsGrounded || ex.MinStory == 0;
                        ex.IsBuiltLocked |= p.IsBuiltLocked;
                        continue;
                    }
                    _vertexToSynthCol[vFlat] = _synthColCount;
                }

                EnsureSynthColCapacity(_synthColCount + 1);
                _synthCols[_synthColCount++] = new SynthesizedColumnSpec
                {
                    Vx = snapped ? (short)vx : (short)-1,
                    Vz = snapped ? (short)vz : (short)-1,
                    LocalXZ = p.LocalXZ,
                    WorldXZ = p.WorldXZ,
                    GroundY = p.GroundY,
                    BaseY = p.BaseY,
                    TopY = p.TopY,
                    PlannedEmbedDepthM = MathF.Max(FoundationPitDepthM, p.PlannedEmbedDepthM),
                    MinStory = (byte)minS,
                    MaxStory = (byte)maxS,
                    IsGrounded = p.IsGrounded || minS == 0,
                    IsBuiltLocked = p.IsBuiltLocked
                };
            }

            int storyCap = System.Math.Clamp(graph.StoryCount, 1, ModularBuildingPlanGraph.MaxStories);
            bool hasOccupiedCells = graph.OccupiedCells.Count > 0;

            if (hasOccupiedCells)
            {
                // 2) Her katta dis koseler, 45° pah uclari ve dengeli cevre bay bolumleri (3.20m..4.80m, 0 adet 1.60m dar kutu!)
                for (int s = 0; s < storyCap; s++)
                {
                    if (graph.GetOccupiedCellCount(s) == 0) continue;
                    int sOff = s * VerticesPerStory;

                    // 2A) Pah uclari ve dis koseler
                    for (int gz = 0; gz < GridDim; gz++)
                    {
                        for (int gx = 0; gx < GridDim; gx++)
                        {
                            if (!graph.IsCellOccupiedLocalIndex(s, gx, gz)) continue;
                            CornerChamferMask ch = graph.GetCellChamferLocalIndex(s, gx, gz);
                            if (ch != CornerChamferMask.None)
                            {
                                GetChamferEndpointVertices(gx, gz, ch, out int ax, out int az, out int bx, out int bz);
                                _storyVertexHasCol[sOff + az * VertexDim + ax] = 1;
                                _storyVertexHasCol[sOff + bz * VertexDim + bx] = 1;
                            }
                        }
                    }

                    for (int vz = 0; vz < VertexDim; vz++)
                    {
                        for (int vx = 0; vx < VertexDim; vx++)
                        {
                            bool sw = vx > 0 && vz > 0 && graph.IsCellOccupiedLocalIndex(s, vx - 1, vz - 1);
                            bool se = vx < GridDim && vz > 0 && graph.IsCellOccupiedLocalIndex(s, vx, vz - 1);
                            bool nw = vx > 0 && vz < GridDim && graph.IsCellOccupiedLocalIndex(s, vx - 1, vz);
                            bool ne = vx < GridDim && vz < GridDim && graph.IsCellOccupiedLocalIndex(s, vx, vz);
                            int cnt = (sw ? 1 : 0) + (se ? 1 : 0) + (nw ? 1 : 0) + (ne ? 1 : 0);
                            bool isDiagSaddle = cnt == 2 && ((sw && ne) || (se && nw));
                            if (cnt == 1 || cnt == 3 || isDiagSaddle)
                            {
                                if (!IsVertexCutOffBySingleCellChamfer(graph, s, vx, vz))
                                {
                                    _storyVertexHasCol[sOff + vz * VertexDim + vx] = 1;
                                }
                            }
                        }
                    }

                    // 2B) Yatay dis cephe kenar run'larini dengeli bay adimlariyla bol
                    for (int vz = 0; vz < VertexDim; vz++)
                    {
                        int gx = 0;
                        while (gx < GridDim)
                        {
                            bool sOcc = vz > 0 && graph.IsCellOccupiedLocalIndex(s, gx, vz - 1);
                            bool nOcc = vz < GridDim && graph.IsCellOccupiedLocalIndex(s, gx, vz);
                            bool cut = (sOcc && !nOcc && IsChamferCuttingNorth(graph.GetCellChamferLocalIndex(s, gx, vz - 1))) ||
                                       (nOcc && !sOcc && IsChamferCuttingSouth(graph.GetCellChamferLocalIndex(s, gx, vz)));
                            if (sOcc == nOcc || cut) { gx++; continue; }

                            bool signSouth = sOcc;
                            int runStart = gx;
                            gx++;
                            while (gx < GridDim)
                            {
                                bool sO = vz > 0 && graph.IsCellOccupiedLocalIndex(s, gx, vz - 1);
                                bool nO = vz < GridDim && graph.IsCellOccupiedLocalIndex(s, gx, vz);
                                bool chC = (sO && !nO && IsChamferCuttingNorth(graph.GetCellChamferLocalIndex(s, gx, vz - 1))) ||
                                           (nO && !sO && IsChamferCuttingSouth(graph.GetCellChamferLocalIndex(s, gx, vz)));
                                if (sO == nO || chC || sO != signSouth) break;
                                gx++;
                            }
                            int runEnd = gx;
                            int totalCells = runEnd - runStart;
                            _storyVertexHasCol[sOff + vz * VertexDim + runStart] = 1;
                            _storyVertexHasCol[sOff + vz * VertexDim + runEnd] = 1;

                            int cur = runStart;
                            while (cur < runEnd)
                            {
                                int step = ChooseBalancedRcBayStepCells(runEnd - cur, totalCells);
                                cur += step;
                                _storyVertexHasCol[sOff + vz * VertexDim + cur] = 1;
                            }
                        }
                    }

                    // 2C) Dikey dis cephe kenar run'larini dengeli bay adimlariyla bol
                    for (int vx = 0; vx < VertexDim; vx++)
                    {
                        int gz = 0;
                        while (gz < GridDim)
                        {
                            bool wOcc = vx > 0 && graph.IsCellOccupiedLocalIndex(s, vx - 1, gz);
                            bool eOcc = vx < GridDim && graph.IsCellOccupiedLocalIndex(s, vx, gz);
                            bool cut = (wOcc && !eOcc && IsChamferCuttingEast(graph.GetCellChamferLocalIndex(s, vx - 1, gz))) ||
                                       (eOcc && !wOcc && IsChamferCuttingWest(graph.GetCellChamferLocalIndex(s, vx, gz)));
                            if (wOcc == eOcc || cut) { gz++; continue; }

                            bool signWest = wOcc;
                            int runStart = gz;
                            gz++;
                            while (gz < GridDim)
                            {
                                bool wO = vx > 0 && graph.IsCellOccupiedLocalIndex(s, vx - 1, gz);
                                bool eO = vx < GridDim && graph.IsCellOccupiedLocalIndex(s, vx, gz);
                                bool chC = (wO && !eO && IsChamferCuttingEast(graph.GetCellChamferLocalIndex(s, vx - 1, gz))) ||
                                           (eO && !wO && IsChamferCuttingWest(graph.GetCellChamferLocalIndex(s, vx, gz)));
                                if (wO == eO || chC || wO != signWest) break;
                                gz++;
                            }
                            int runEnd = gz;
                            int totalCells = runEnd - runStart;
                            _storyVertexHasCol[sOff + runStart * VertexDim + vx] = 1;
                            _storyVertexHasCol[sOff + runEnd * VertexDim + vx] = 1;

                            int cur = runStart;
                            while (cur < runEnd)
                            {
                                int step = ChooseBalancedRcBayStepCells(runEnd - cur, totalCells);
                                cur += step;
                                _storyVertexHasCol[sOff + cur * VertexDim + vx] = 1;
                            }
                        }
                    }
                }

                // 3) Yukari yonlu kat surekliligi (Story 0'daki cevre/merkez kolonlar ust kat doluysa kesilmez!)
                for (int s = 1; s < storyCap; s++)
                {
                    if (graph.GetOccupiedCellCount(s) == 0) continue;
                    int prevOff = (s - 1) * VerticesPerStory;
                    int curOff = s * VerticesPerStory;
                    for (int vz = 0; vz < VertexDim; vz++)
                    {
                        for (int vx = 0; vx < VertexDim; vx++)
                        {
                            int vFlat = vz * VertexDim + vx;
                            if (_storyVertexHasCol[prevOff + vFlat] == 0) continue;

                            int occ = CountOccupiedCellsTouchingVertex(graph, s, vx, vz);
                            if (occ >= 1 && occ <= 3 && !IsVertexCutOffBySingleCellChamfer(graph, s, vx, vz))
                            {
                                _storyVertexHasCol[curOff + vFlat] = 1;
                            }
                            else if (occ == 4 &&
                                     IsInteriorVertexAtLeastTwoCellsFromExterior(graph, s, vx, vz) &&
                                     !IsVertexOnStairwellInteriorSharedEdge(graph, s - 1, vx, vz) &&
                                     !IsVertexOnStairwellInteriorSharedEdge(graph, s, vx, vz))
                            {
                                _storyVertexHasCol[curOff + vFlat] = 1;
                            }
                        }
                    }
                }

                // 4) Genis aciklik (> 4.00m X ve Z) ic merkez aks kolon kesisimleri
                for (int s = 0; s < storyCap; s++)
                {
                    if (graph.GetOccupiedCellCount(s) == 0) continue;
                    int sOff = s * VerticesPerStory;
                    Array.Clear(_rcColAxisX, 0, VertexDim);
                    Array.Clear(_rcColAxisZ, 0, VertexDim);

                    for (int vz = 0; vz < VertexDim; vz++)
                    {
                        for (int vx = 0; vx < VertexDim; vx++)
                        {
                            if (_storyVertexHasCol[sOff + vz * VertexDim + vx] == 0) continue;
                            int occ = CountOccupiedCellsTouchingVertex(graph, s, vx, vz);
                            if (occ >= 1 && occ <= 3)
                            {
                                _rcColAxisX[vx] = 1;
                                _rcColAxisZ[vz] = 1;
                            }
                        }
                    }

                    for (int vz = 2; vz <= GridDim - 2; vz++)
                    {
                        if (_rcColAxisZ[vz] == 0) continue;
                        for (int vx = 2; vx <= GridDim - 2; vx++)
                        {
                            if (_rcColAxisX[vx] == 0) continue;
                            if (CountOccupiedCellsTouchingVertex(graph, s, vx, vz) != 4) continue;
                            if (!IsInteriorVertexAtLeastTwoCellsFromExterior(graph, s, vx, vz)) continue;
                            if (IsVertexOnStairwellInteriorSharedEdge(graph, s, vx, vz)) continue;
                            if (s > 0 && IsVertexOnStairwellInteriorSharedEdge(graph, s - 1, vx, vz)) continue;
                            _storyVertexHasCol[sOff + vz * VertexDim + vx] = 1;
                        }
                    }
                }

                // 5) Asagi -> Yukari dusey yuk yolu hizalamasi
                for (int s = storyCap - 1; s >= 1; s--)
                {
                    int upOff = s * VerticesPerStory;
                    int dnOff = (s - 1) * VerticesPerStory;
                    for (int vz = 0; vz < VertexDim; vz++)
                    {
                        for (int vx = 0; vx < VertexDim; vx++)
                        {
                            int vFlat = vz * VertexDim + vx;
                            if (_storyVertexHasCol[upOff + vFlat] == 0) continue;
                            int occBelow = CountOccupiedCellsTouchingVertex(graph, s - 1, vx, vz);
                            if (occBelow >= 1 && occBelow <= 3 && !IsVertexCutOffBySingleCellChamfer(graph, s - 1, vx, vz))
                            {
                                _storyVertexHasCol[dnOff + vFlat] = 1;
                            }
                            else if (occBelow == 4 &&
                                     IsInteriorVertexAtLeastTwoCellsFromExterior(graph, s - 1, vx, vz) &&
                                     !IsVertexOnStairwellInteriorSharedEdge(graph, s - 1, vx, vz))
                            {
                                _storyVertexHasCol[dnOff + vFlat] = 1;
                            }
                        }
                    }
                }

                for (int s = 1; s < storyCap; s++)
                {
                    if (graph.GetOccupiedCellCount(s) == 0) continue;
                    int prevOff = (s - 1) * VerticesPerStory;
                    int curOff = s * VerticesPerStory;
                    for (int vz = 0; vz < VertexDim; vz++)
                    {
                        for (int vx = 0; vx < VertexDim; vx++)
                        {
                            int vFlat = vz * VertexDim + vx;
                            if (_storyVertexHasCol[prevOff + vFlat] == 0) continue;
                            int occ = CountOccupiedCellsTouchingVertex(graph, s, vx, vz);
                            if ((occ >= 1 && occ <= 3 && !IsVertexCutOffBySingleCellChamfer(graph, s, vx, vz)) ||
                                (occ == 4 && IsInteriorVertexAtLeastTwoCellsFromExterior(graph, s, vx, vz) &&
                                 !IsVertexOnStairwellInteriorSharedEdge(graph, s - 1, vx, vz) &&
                                 !IsVertexOnStairwellInteriorSharedEdge(graph, s, vx, vz)))
                            {
                                _storyVertexHasCol[curOff + vFlat] = 1;
                            }
                        }
                    }
                }

                // 6) Tum aktif (vx, vz) kolonlarini _synthCols icine materyalize et / guncelle
                for (int vz = 0; vz < VertexDim; vz++)
                {
                    for (int vx = 0; vx < VertexDim; vx++)
                    {
                        int vFlat = vz * VertexDim + vx;
                        int minS = -1;
                        int maxS = -1;
                        for (int s = 0; s < storyCap; s++)
                        {
                            if (_storyVertexHasCol[s * VerticesPerStory + vFlat] != 0)
                            {
                                if (minS < 0) minS = s;
                                maxS = s;
                            }
                        }
                        if (minS < 0) continue;

                        int colIdx = _vertexToSynthCol[vFlat];
                        if (colIdx >= 0)
                        {
                            ref SynthesizedColumnSpec sc = ref _synthCols[colIdx];
                            sc.MinStory = (byte)minS;
                            sc.MaxStory = (byte)maxS;
                            sc.IsGrounded = minS == 0;
                            sc.PlannedEmbedDepthM = sc.IsGrounded ? MathF.Max(FoundationPitDepthM, sc.PlannedEmbedDepthM) : 0f;
                            sc.TopY = graph.BaseGroundY + (maxS + 1) * graph.StoryHeightM;
                            for (int s = minS; s <= maxS; s++)
                            {
                                _storyVertexHasCol[s * VerticesPerStory + vFlat] = 1;
                            }
                        }
                        else
                        {
                            Vector2 locXZ = new Vector2((vx + graph.GridOriginX) * cellM, (vz + graph.GridOriginZ) * cellM);
                            Vector2 worldXZ = graph.LocalToWorldXZ(locXZ);
                            float groundY = EstimateGroundYNearLocal(graph, locXZ);
                            bool grounded = minS == 0;
                            float anchorY = MathF.Min(graph.BaseGroundY, groundY);

                            EnsureSynthColCapacity(_synthColCount + 1);
                            int newIdx = _synthColCount++;
                            _vertexToSynthCol[vFlat] = newIdx;
                            _synthCols[newIdx] = new SynthesizedColumnSpec
                            {
                                Vx = (short)vx,
                                Vz = (short)vz,
                                LocalXZ = locXZ,
                                WorldXZ = worldXZ,
                                GroundY = groundY,
                                BaseY = grounded ? (anchorY - FoundationPitDepthM) : (graph.BaseGroundY + minS * graph.StoryHeightM),
                                TopY = graph.BaseGroundY + (maxS + 1) * graph.StoryHeightM,
                                PlannedEmbedDepthM = grounded ? FoundationPitDepthM : 0f,
                                MinStory = (byte)minS,
                                MaxStory = (byte)maxS,
                                IsGrounded = grounded,
                                IsBuiltLocked = false
                            };
                            for (int s = minS; s <= maxS; s++)
                            {
                                _storyVertexHasCol[s * VerticesPerStory + vFlat] = 1;
                            }
                        }
                    }
                }
            }
        }

        private bool HasSynthColumnAtGridVertexOnStory(int vx, int vz, int story)
        {
            if ((uint)vx >= VertexDim || (uint)vz >= VertexDim || (uint)story >= ModularBuildingPlanGraph.MaxStories)
                return false;
            int colIdx = _vertexToSynthCol[vz * VertexDim + vx];
            if (colIdx < 0) return false;
            ref readonly SynthesizedColumnSpec sc = ref _synthCols[colIdx];
            return story >= sc.MinStory && story <= sc.MaxStory;
        }

        private int FindSynthColumnOnStoryNearLocal(Vector2 localXZ, int story, float tolM = 0.14f)
        {
            float bestSq = tolM * tolM;
            int best = -1;
            for (int i = 0; i < _synthColCount; i++)
            {
                ref readonly SynthesizedColumnSpec sc = ref _synthCols[i];
                if (story < sc.MinStory || story > sc.MaxStory) continue;
                float dSq = Vector2.DistanceSquared(localXZ, sc.LocalXZ);
                if (dSq <= bestSq)
                {
                    bestSq = dSq;
                    best = i;
                }
            }
            return best;
        }

        private int SplitWallBayAtColumnsZeroGc(
            ModularBuildingPlanGraph graph,
            in ModularWallBay bay,
            int story,
            Span<SubBaySlice> outSlices)
        {
            Vector2 ab = bay.LocalB - bay.LocalA;
            float lenSq = ab.LengthSquared();
            if (lenSq < 0.09f || outSlices.Length == 0)
            {
                if (outSlices.Length > 0)
                {
                    outSlices[0] = new SubBaySlice
                    {
                        Bay = bay,
                        ColIdxA = FindSynthColumnOnStoryNearLocal(bay.LocalA, story),
                        ColIdxB = FindSynthColumnOnStoryNearLocal(bay.LocalB, story)
                    };
                    return 1;
                }
                return 0;
            }

            float len = MathF.Sqrt(lenSq);
            Vector2 dir = ab / len;
            int hitCount = 0;

            _baySplitT[0] = 0f;
            _baySplitCol[0] = FindSynthColumnOnStoryNearLocal(bay.LocalA, story);
            hitCount = 1;

            for (int i = 0; i < _synthColCount && hitCount < _baySplitT.Length - 1; i++)
            {
                ref readonly SynthesizedColumnSpec sc = ref _synthCols[i];
                if (story < sc.MinStory || story > sc.MaxStory) continue;
                Vector2 ap = sc.LocalXZ - bay.LocalA;
                float proj = Vector2.Dot(ap, dir);
                if (proj <= 0.25f || proj >= len - 0.25f) continue;
                Vector2 perp = ap - dir * proj;
                if (perp.LengthSquared() > 0.08f * 0.08f) continue;

                float t = proj / len;
                bool dup = false;
                for (int k = 0; k < hitCount; k++)
                {
                    if (MathF.Abs(_baySplitT[k] - t) * len <= 0.20f) { dup = true; break; }
                }
                if (dup) continue;

                int ins = hitCount;
                while (ins > 1 && _baySplitT[ins - 1] > t)
                {
                    _baySplitT[ins] = _baySplitT[ins - 1];
                    _baySplitCol[ins] = _baySplitCol[ins - 1];
                    ins--;
                }
                _baySplitT[ins] = t;
                _baySplitCol[ins] = i;
                hitCount++;
            }

            _baySplitT[hitCount] = 1f;
            _baySplitCol[hitCount] = FindSynthColumnOnStoryNearLocal(bay.LocalB, story);
            hitCount++;

            int segCount = System.Math.Min(hitCount - 1, outSlices.Length);
            bool assignedDoor = false;
            int bestDoorSlice = 0;
            if (segCount > 1 && bay.Opening == WallOpeningKind.Door)
            {
                float widest = -1f;
                for (int s = 0; s < segCount; s++)
                {
                    float slLen = (_baySplitT[s + 1] - _baySplitT[s]) * len;
                    if (slLen > widest) { widest = slLen; bestDoorSlice = s; }
                }
            }

            for (int s = 0; s < segCount; s++)
            {
                float t0 = _baySplitT[s];
                float t1 = _baySplitT[s + 1];
                Vector2 locA = Vector2.Lerp(bay.LocalA, bay.LocalB, t0);
                Vector2 locB = Vector2.Lerp(bay.LocalA, bay.LocalB, t1);
                float slSpan = Vector2.Distance(locA, locB);

                WallOpeningKind subOpening = bay.Opening;
                if (segCount > 1 && subOpening != WallOpeningKind.Solid)
                {
                    if (subOpening == WallOpeningKind.Door)
                    {
                        if (!assignedDoor && s == bestDoorSlice)
                        {
                            subOpening = WallOpeningKind.Door;
                            assignedDoor = true;
                        }
                        else
                        {
                            subOpening = WallOpeningKind.Solid;
                        }
                    }
                    else if (subOpening == WallOpeningKind.SingleWindow || subOpening == WallOpeningKind.DoubleWindow)
                    {
                        subOpening = slSpan >= 2.15f ? WallOpeningKind.SingleWindow : WallOpeningKind.Solid;
                    }
                }

                ModularWallBay sub = bay;
                sub.LocalA = locA;
                sub.LocalB = locB;
                sub.WorldA = graph.LocalToWorldXZ(locA);
                sub.WorldB = graph.LocalToWorldXZ(locB);
                sub.SpanM = slSpan;
                sub.Opening = subOpening;
                sub.PostIndexA = _baySplitCol[s];
                sub.PostIndexB = _baySplitCol[s + 1];

                outSlices[s] = new SubBaySlice
                {
                    Bay = sub,
                    ColIdxA = _baySplitCol[s],
                    ColIdxB = _baySplitCol[s + 1]
                };
            }

            return segCount;
        }

        private static bool HasCollinearWallBayBeyondEndpoint(
            ModularBuildingPlanGraph graph,
            int story,
            Vector2 endpointLocal,
            bool horizontalAxis,
            int signDir)
        {
            for (int i = 0; i < graph.WallBays.Count; i++)
            {
                ModularWallBay b = graph.WallBays[i];
                if (b.StoryIndex != story || b.EdgeKind == ModularEdgeKind.ChamferExterior45) continue;
                Vector2 d = b.LocalB - b.LocalA;
                bool isHoriz = MathF.Abs(d.Y) <= 0.05f && MathF.Abs(d.X) > 0.20f;
                bool isVert = MathF.Abs(d.X) <= 0.05f && MathF.Abs(d.Y) > 0.20f;
                if (horizontalAxis && isHoriz && MathF.Abs(b.LocalA.Y - endpointLocal.Y) <= 0.06f)
                {
                    float minX = MathF.Min(b.LocalA.X, b.LocalB.X);
                    float maxX = MathF.Max(b.LocalA.X, b.LocalB.X);
                    if (signDir < 0 && minX < endpointLocal.X - 0.15f && maxX >= endpointLocal.X - 0.06f) return true;
                    if (signDir > 0 && maxX > endpointLocal.X + 0.15f && minX <= endpointLocal.X + 0.06f) return true;
                }
                else if (!horizontalAxis && isVert && MathF.Abs(b.LocalA.X - endpointLocal.X) <= 0.06f)
                {
                    float minZ = MathF.Min(b.LocalA.Y, b.LocalB.Y);
                    float maxZ = MathF.Max(b.LocalA.Y, b.LocalB.Y);
                    if (signDir < 0 && minZ < endpointLocal.Y - 0.15f && maxZ >= endpointLocal.Y - 0.06f) return true;
                    if (signDir > 0 && maxZ > endpointLocal.Y + 0.15f && minZ <= endpointLocal.Y + 0.06f) return true;
                }
            }
            return false;
        }

        private static bool IsHorizGridEdgeBlockedByStairOnStory(ModularBuildingPlanGraph graph, int story, int gx, int vz)
        {
            for (int i = 0; i < graph.Stairwells.Count; i++)
            {
                ModularStairwellSpec st = graph.Stairwells[i];
                if (!st.IsValid || st.FromStory != story || st.StairKind != ModularStairKind.Staircase13Step) continue;
                CellCoord c0 = st.OriginCell;
                CellCoord c1 = ModularBuildingPlanGraph.StepCellDir4(c0, st.Direction4);
                int gx0 = c0.X - graph.GridOriginX, gz0 = c0.Z - graph.GridOriginZ;
                int gx1 = c1.X - graph.GridOriginX, gz1 = c1.Z - graph.GridOriginZ;
                if (gx0 == gx1 && gx0 == gx && (gz0 > gz1 ? gz0 : gz1) == vz) return true;
            }
            return false;
        }

        private static bool IsVertGridEdgeBlockedByStairOnStory(ModularBuildingPlanGraph graph, int story, int vx, int gz)
        {
            for (int i = 0; i < graph.Stairwells.Count; i++)
            {
                ModularStairwellSpec st = graph.Stairwells[i];
                if (!st.IsValid || st.FromStory != story || st.StairKind != ModularStairKind.Staircase13Step) continue;
                CellCoord c0 = st.OriginCell;
                CellCoord c1 = ModularBuildingPlanGraph.StepCellDir4(c0, st.Direction4);
                int gx0 = c0.X - graph.GridOriginX, gz0 = c0.Z - graph.GridOriginZ;
                int gx1 = c1.X - graph.GridOriginX, gz1 = c1.Z - graph.GridOriginZ;
                if (gz0 == gz1 && gz0 == gz && (gx0 > gx1 ? gx0 : gx1) == vx) return true;
            }
            return false;
        }

        private static bool HasStoryHorizContinuationAtVertex(
            ModularBuildingPlanGraph graph,
            int story,
            int upperStory,
            bool hasFloorOrFlatRoofGirders,
            Vector2 endpointLocal,
            int vx,
            int vz,
            int signDir)
        {
            if (HasCollinearWallBayBeyondEndpoint(graph, story, endpointLocal, horizontalAxis: true, signDir))
                return true;
            if (!hasFloorOrFlatRoofGirders || (uint)vz >= VertexDim) return false;

            int gx = signDir < 0 ? (vx - 1) : vx;
            if ((uint)gx >= GridDim) return false;
            if (IsHorizGridEdgeBlockedByStairOnStory(graph, story, gx, vz)) return false;

            bool southOcc = vz > 0 && (graph.IsCellOccupiedLocalIndex(story, gx, vz - 1) ||
                                       (upperStory >= 0 && graph.IsCellOccupiedLocalIndex(upperStory, gx, vz - 1)));
            bool northOcc = vz < GridDim && (graph.IsCellOccupiedLocalIndex(story, gx, vz) ||
                                             (upperStory >= 0 && graph.IsCellOccupiedLocalIndex(upperStory, gx, vz)));
            if (!southOcc && !northOcc) return false;

            if (southOcc && !northOcc && IsChamferCuttingNorth(graph.GetCellChamferLocalIndex(story, gx, vz - 1))) return false;
            if (northOcc && !southOcc && IsChamferCuttingSouth(graph.GetCellChamferLocalIndex(story, gx, vz))) return false;
            return true;
        }

        private static bool HasStoryVertContinuationAtVertex(
            ModularBuildingPlanGraph graph,
            int story,
            int upperStory,
            bool hasFloorOrFlatRoofGirders,
            Vector2 endpointLocal,
            int vx,
            int vz,
            int signDir)
        {
            if (HasCollinearWallBayBeyondEndpoint(graph, story, endpointLocal, horizontalAxis: false, signDir))
                return true;
            if (!hasFloorOrFlatRoofGirders || (uint)vx >= VertexDim) return false;

            int gz = signDir < 0 ? (vz - 1) : vz;
            if ((uint)gz >= GridDim) return false;
            if (IsVertGridEdgeBlockedByStairOnStory(graph, story, vx, gz)) return false;

            bool westOcc = vx > 0 && (graph.IsCellOccupiedLocalIndex(story, vx - 1, gz) ||
                                      (upperStory >= 0 && graph.IsCellOccupiedLocalIndex(upperStory, vx - 1, gz)));
            bool eastOcc = vx < GridDim && (graph.IsCellOccupiedLocalIndex(story, vx, gz) ||
                                            (upperStory >= 0 && graph.IsCellOccupiedLocalIndex(upperStory, vx, gz)));
            if (!westOcc && !eastOcc) return false;

            if (westOcc && !eastOcc && IsChamferCuttingEast(graph.GetCellChamferLocalIndex(story, vx - 1, gz))) return false;
            if (eastOcc && !westOcc && IsChamferCuttingWest(graph.GetCellChamferLocalIndex(story, vx, gz))) return false;
            return true;
        }

        private void EmitRcStoryPerimeterAndPartitionRingBeams(
            ModularBuildingPlanGraph graph,
            int story,
            int postCount,
            float colHalfW,
            float beamDiam,
            float beamHalfH,
            DagRequiredTool frameBeamTool,
            Span<SubBaySlice> subBayScratch,
            List<PlanElementEmit> outElements,
            List<PlannerMacroVolume> outMacroVolumes,
            List<StructuredPlanEmit> outDagEmits,
            List<DagEdgePair> outDagEdges)
        {
            const byte NodeMaskNegX = 1;
            const byte NodeMaskPosX = 2;
            const byte NodeMaskHoriz = 3;
            const byte NodeMaskNegZ = 4;
            const byte NodeMaskPosZ = 8;
            const byte NodeMaskVert = 12;

            float cellM = ModularBuildingPlanGraph.HalfModuleM;
            float storyBaseY = graph.BaseGroundY + story * graph.StoryHeightM;
            float topBeamY = storyBaseY + graph.StoryHeightM;
            int maskBase = story * VerticesPerStory;
            int topOccStory = FindTopOccupiedStoryIndex(graph);
            int upperStory = (story + 1 < graph.StoryCount && graph.GetOccupiedCellCount(story + 1) > 0) ? (story + 1) : -1;
            bool hasFloorOrFlatRoofGirders = upperStory >= 0 || (story == topOccStory && graph.RoofStyle == RoofStylePreset.FlatTerrace);

            // Pass 0: X-ekseni ve diyagonal cevre/bolme kirisleri (dis uc dugumleri +colHalfW uzar; es-dogrultulu kirisler kolon merkezinde sifir cakismayla bulusur)
            // Pass 1: Z-ekseni kirisleri (X-kirisi sahipli dugumlerde +colHalfW iceriden alinip sifir Z-fighting 90° alin birlesimi yapar)
            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = 0; i < graph.WallBays.Count; i++)
                {
                    ModularWallBay rawBay = graph.WallBays[i];
                    if (rawBay.StoryIndex != story || rawBay.SpanM < 0.30f) continue;

                    Vector2 rawDirL = rawBay.LocalB - rawBay.LocalA;
                    bool isVertAxis = rawBay.EdgeKind != ModularEdgeKind.ChamferExterior45 &&
                                      MathF.Abs(rawDirL.X) <= 0.05f && MathF.Abs(rawDirL.Y) > 0.20f;
                    bool isHorizAxis = rawBay.EdgeKind != ModularEdgeKind.ChamferExterior45 &&
                                       MathF.Abs(rawDirL.Y) <= 0.05f && MathF.Abs(rawDirL.X) > 0.20f;

                    if ((pass == 0 && isVertAxis) || (pass == 1 && !isVertAxis)) continue;

                    int sliceCount = SplitWallBayAtColumnsZeroGc(graph, in rawBay, story, subBayScratch);
                    int firstPlateDag = -1;

                    for (int sl = 0; sl < sliceCount; sl++)
                    {
                        ModularWallBay sub = subBayScratch[sl].Bay;
                        int colA = subBayScratch[sl].ColIdxA;
                        int colB = subBayScratch[sl].ColIdxB;

                        Vector2 geomLocA = sub.LocalA;
                        Vector2 geomLocB = sub.LocalB;

                        if (isHorizAxis)
                        {
                            bool aIsMin = geomLocA.X <= geomLocB.X;
                            Vector2 minPt = aIsMin ? geomLocA : geomLocB;
                            Vector2 maxPt = aIsMin ? geomLocB : geomLocA;
                            int vz = (int)MathF.Round(sub.LocalA.Y / cellM - graph.GridOriginZ);
                            int vx0 = (int)MathF.Round(minPt.X / cellM - graph.GridOriginX);
                            int vx1 = (int)MathF.Round(maxPt.X / cellM - graph.GridOriginX);

                            if ((uint)vz < VertexDim && (uint)vx0 < VertexDim && (uint)vx1 < VertexDim)
                            {
                                byte m0 = _storyNodeMask[maskBase + vz * VertexDim + vx0];
                                if ((m0 & NodeMaskVert) != 0 || (m0 & NodeMaskPosX) != 0)
                                {
                                    minPt.X += colHalfW;
                                }
                                else
                                {
                                    m0 |= NodeMaskPosX;
                                    bool isOuterMinSlice = sl == (aIsMin ? 0 : sliceCount - 1);
                                    if (isOuterMinSlice && (m0 & NodeMaskNegX) == 0 &&
                                        !HasStoryHorizContinuationAtVertex(graph, story, upperStory, hasFloorOrFlatRoofGirders, minPt, vx0, vz, signDir: -1))
                                    {
                                        minPt.X -= colHalfW;
                                        m0 |= NodeMaskNegX;
                                    }
                                    _storyNodeMask[maskBase + vz * VertexDim + vx0] = m0;
                                }

                                for (int vxMid = vx0 + 1; vxMid < vx1; vxMid++)
                                {
                                    _storyNodeMask[maskBase + vz * VertexDim + vxMid] |= NodeMaskHoriz;
                                }

                                byte m1 = _storyNodeMask[maskBase + vz * VertexDim + vx1];
                                if ((m1 & NodeMaskVert) != 0 || (m1 & NodeMaskNegX) != 0)
                                {
                                    maxPt.X -= colHalfW;
                                }
                                else
                                {
                                    m1 |= NodeMaskNegX;
                                    bool isOuterMaxSlice = sl == (aIsMin ? sliceCount - 1 : 0);
                                    if (isOuterMaxSlice && (m1 & NodeMaskPosX) == 0 &&
                                        !HasStoryHorizContinuationAtVertex(graph, story, upperStory, hasFloorOrFlatRoofGirders, maxPt, vx1, vz, signDir: +1))
                                    {
                                        maxPt.X += colHalfW;
                                        m1 |= NodeMaskPosX;
                                    }
                                    _storyNodeMask[maskBase + vz * VertexDim + vx1] = m1;
                                }
                            }

                            if (maxPt.X - minPt.X >= 0.24f)
                            {
                                geomLocA = aIsMin ? minPt : maxPt;
                                geomLocB = aIsMin ? maxPt : minPt;
                            }
                        }
                        else if (isVertAxis)
                        {
                            bool aIsMin = geomLocA.Y <= geomLocB.Y;
                            Vector2 minPt = aIsMin ? geomLocA : geomLocB;
                            Vector2 maxPt = aIsMin ? geomLocB : geomLocA;
                            int vx = (int)MathF.Round(sub.LocalA.X / cellM - graph.GridOriginX);
                            int vz0 = (int)MathF.Round(minPt.Y / cellM - graph.GridOriginZ);
                            int vz1 = (int)MathF.Round(maxPt.Y / cellM - graph.GridOriginZ);

                            if ((uint)vx < VertexDim && (uint)vz0 < VertexDim && (uint)vz1 < VertexDim)
                            {
                                byte m0 = _storyNodeMask[maskBase + vz0 * VertexDim + vx];
                                if ((m0 & NodeMaskHoriz) != 0 || (m0 & NodeMaskPosZ) != 0)
                                {
                                    minPt.Y += colHalfW;
                                }
                                else
                                {
                                    m0 |= NodeMaskPosZ;
                                    bool isOuterMinSlice = sl == (aIsMin ? 0 : sliceCount - 1);
                                    if (isOuterMinSlice && (m0 & NodeMaskNegZ) == 0 &&
                                        !HasStoryVertContinuationAtVertex(graph, story, upperStory, hasFloorOrFlatRoofGirders, minPt, vx, vz0, signDir: -1))
                                    {
                                        minPt.Y -= colHalfW;
                                        m0 |= NodeMaskNegZ;
                                    }
                                    _storyNodeMask[maskBase + vz0 * VertexDim + vx] = m0;
                                }

                                for (int vzMid = vz0 + 1; vzMid < vz1; vzMid++)
                                {
                                    _storyNodeMask[maskBase + vzMid * VertexDim + vx] |= NodeMaskVert;
                                }

                                byte m1 = _storyNodeMask[maskBase + vz1 * VertexDim + vx];
                                if ((m1 & NodeMaskHoriz) != 0 || (m1 & NodeMaskNegZ) != 0)
                                {
                                    maxPt.Y -= colHalfW;
                                }
                                else
                                {
                                    m1 |= NodeMaskNegZ;
                                    bool isOuterMaxSlice = sl == (aIsMin ? sliceCount - 1 : 0);
                                    if (isOuterMaxSlice && (m1 & NodeMaskPosZ) == 0 &&
                                        !HasStoryVertContinuationAtVertex(graph, story, upperStory, hasFloorOrFlatRoofGirders, maxPt, vx, vz1, signDir: +1))
                                    {
                                        maxPt.Y += colHalfW;
                                        m1 |= NodeMaskPosZ;
                                    }
                                    _storyNodeMask[maskBase + vz1 * VertexDim + vx] = m1;
                                }
                            }

                            if (maxPt.Y - minPt.Y >= 0.24f)
                            {
                                geomLocA = aIsMin ? minPt : maxPt;
                                geomLocB = aIsMin ? maxPt : minPt;
                            }
                        }

                        Vector2 wA = graph.LocalToWorldXZ(geomLocA);
                        Vector2 wB = graph.LocalToWorldXZ(geomLocB);
                        Vector2 deltaW = wB - wA;
                        float segLen = deltaW.Length();
                        if (segLen < 0.24f) continue;

                        Vector3 dirW3 = new Vector3(deltaW.X / segLen, 0f, deltaW.Y / segLen);
                        Vector3 wallNormal = Vector3.Normalize(Vector3.Cross(dirW3, Vector3.UnitY));
                        Quaternion blockRot = CreateBasisRotation(wallNormal, dirW3, Vector3.UnitY);

                        Vector2 segMid = (wA + wB) * 0.5f;
                        Vector3 platePos = new Vector3(segMid.X, topBeamY, segMid.Y);
                        Vector3 plateHe = new Vector3(colHalfW, segLen * 0.5f, beamHalfH);

                        int postDagA = GetPostDagForStory(colA, story, postCount);
                        int postDagB = GetPostDagForStory(colB, story, postCount);
                        Vector2 midLoc = (sub.LocalA + sub.LocalB) * 0.5f;
                        int fallbackSupportDag = story == 0
                            ? FindNearestFoundationSlabDag(graph, midLoc)
                            : FindAnyNearestStoryBeamDag(story - 1, midLoc);
                        if (fallbackSupportDag < 0) fallbackSupportDag = FindAnyNearestGroundPostDag(graph, midLoc);

                        int plateDagId = AppendPhysicalElementAndDag(
                            outElements,
                            outDagEmits,
                            new PlanElementEmit
                            {
                                Kind = PlanElementKind.FloorBeam,
                                Stage = PlanBuildStage.Stage3_BeamsAndFloor,
                                StoryIndex = rawBay.StoryIndex,
                                WallBayId = rawBay.BayId,
                                Position = platePos,
                                Rotation = blockRot,
                                LengthM = segLen,
                                DiameterM = beamDiam,
                                HalfExtents = plateHe,
                                IsGrounded = false,
                                IsBuiltLocked = rawBay.IsBuiltLocked
                            },
                            DagLayer.L2b_FloorBeamOrPlate,
                            frameBeamTool,
                            courseIndex: sl,
                            plannedEmbedDepthM: 0f,
                            needsPostGrooveOrMortise: false);

                        outMacroVolumes.Add(new PlannerMacroVolume
                        {
                            Position = platePos,
                            Rotation = blockRot,
                            HalfExtents = plateHe,
                            Kind = PlanElementKind.FloorBeam,
                            Stage = PlanBuildStage.Stage3_BeamsAndFloor,
                            StoryIndex = rawBay.StoryIndex,
                            IsCylinder = false
                        });

                        if (postDagA >= 0) AddDagEdge(outDagEdges, postDagA, plateDagId);
                        if (postDagB >= 0) AddDagEdge(outDagEdges, postDagB, plateDagId);
                        if (postDagA < 0 && postDagB < 0 && fallbackSupportDag >= 0)
                        {
                            AddDagEdge(outDagEdges, fallbackSupportDag, plateDagId);
                        }

                        if (firstPlateDag < 0) firstPlateDag = plateDagId;
                        RecordStoryBeam(rawBay.StoryIndex, rawBay.BayId, plateDagId, sub.LocalA, sub.LocalB, topBeamY);
                    }

                    if ((uint)rawBay.BayId < (uint)_bayPlateDagIds.Length && firstPlateDag >= 0)
                    {
                        _bayPlateDagIds[rawBay.BayId] = firstPlateDag;
                    }
                }
            }
        }

        private void LinkUpperStoryColumnsToSupportingBeamsDag(
            int upperStory,
            int postCount,
            List<DagEdgePair> outDagEdges)
        {
            if (upperStory <= 0 || upperStory >= ModularBuildingPlanGraph.MaxStories) return;
            int supportStory = upperStory - 1;
            for (int i = 0; i < postCount; i++)
            {
                int formSlot = upperStory * postCount + i;
                if ((uint)formSlot >= (uint)_colFirstFormDag.Length) continue;
                int formDag = _colFirstFormDag[formSlot];
                if (formDag < 0) continue;

                int beamDag = FindSupportingStoryBeamDag(supportStory, _synthCols[i].LocalXZ, 0.75f);
                if (beamDag >= 0)
                {
                    AddDagEdge(outDagEdges, beamDag, formDag);
                }
            }
        }

        private void PopulateBeamGridFromStoryBeams(ModularBuildingPlanGraph graph, int storyIndex)
        {
            float cellM = ModularBuildingPlanGraph.HalfModuleM;
            for (int i = 0; i < _storyBeamCount; i++)
            {
                ref readonly BeamRecord rec = ref _storyBeams[i];
                if (rec.StoryIndex != storyIndex || rec.DagId < 0) continue;

                float fxA = rec.LocalA.X / cellM - graph.GridOriginX;
                float fzA = rec.LocalA.Y / cellM - graph.GridOriginZ;
                float fxB = rec.LocalB.X / cellM - graph.GridOriginX;
                float fzB = rec.LocalB.Y / cellM - graph.GridOriginZ;
                int vxA = (int)MathF.Round(fxA);
                int vzA = (int)MathF.Round(fzA);
                int vxB = (int)MathF.Round(fxB);
                int vzB = (int)MathF.Round(fzB);

                if (MathF.Abs(fzA - vzA) <= 0.08f && MathF.Abs(fzB - vzB) <= 0.08f && vzA == vzB && (uint)vzA < VertexDim)
                {
                    int x0 = vxA < vxB ? vxA : vxB;
                    int x1 = vxA < vxB ? vxB : vxA;
                    for (int gx = x0; gx < x1; gx++)
                    {
                        if ((uint)gx < GridDim) _horizBeamDag[vzA * GridDim + gx] = rec.DagId;
                    }
                }
                else if (MathF.Abs(fxA - vxA) <= 0.08f && MathF.Abs(fxB - vxB) <= 0.08f && vxA == vxB && (uint)vxA < VertexDim)
                {
                    int z0 = vzA < vzB ? vzA : vzB;
                    int z1 = vzA < vzB ? vzB : vzA;
                    for (int gz = z0; gz < z1; gz++)
                    {
                        if ((uint)gz < GridDim) _vertBeamDag[gz * VertexDim + vxA] = rec.DagId;
                    }
                }
            }
        }

        private void EmitRcFloorOrRoofGirders(
            ModularBuildingPlanGraph graph,
            int supportStory,
            int upperStory,
            float deckY,
            int minGx,
            int maxGx,
            int minGz,
            int maxGz,
            float beamDiam,
            List<PlanElementEmit> outElements,
            List<PlannerMacroVolume> outMacroVolumes,
            List<StructuredPlanEmit> outDagEmits,
            List<DagEdgePair> outDagEdges)
        {
            const int maxBeamCells = 4;
            float cellM = ModularBuildingPlanGraph.HalfModuleM;
            Array.Clear(_needGirderVx, 0, VertexDim);
            Array.Clear(_needGirderVz, 0, VertexDim);

            // Kolon akslari (bit 1 = ana tasiyici kolon aksi), ust kat kolon akslari, dis sinirlar ve merdiven kenarlari
            for (int vz = minGz; vz <= maxGz + 1; vz++)
            {
                for (int vx = minGx; vx <= maxGx + 1; vx++)
                {
                    bool hasLowerCol = _vertPostDag[vz * VertexDim + vx] >= 0;
                    if (hasLowerCol || (upperStory >= 0 && HasSynthColumnAtGridVertexOnStory(vx, vz, upperStory)))
                    {
                        byte flag = hasLowerCol ? (byte)3 : (byte)1;
                        _needGirderVx[vx] |= flag;
                        _needGirderVz[vz] |= flag;
                    }
                }
            }

            for (int gz = minGz; gz <= maxGz; gz++)
            {
                for (int gx = minGx; gx <= maxGx; gx++)
                {
                    if (_stairCutMask[gz * GridDim + gx] != 0)
                    {
                        _needGirderVx[gx] |= 1;
                        _needGirderVx[gx + 1] |= 1;
                        _needGirderVz[gz] |= 1;
                        _needGirderVz[gz + 1] |= 1;
                    }
                }
            }

            // Span > 4.00m (>= 3 hucre = 4.80m) fakat ara kolonsuz aciklik varsa merkez aks kirisi ekle
            if (maxGx - minGx + 1 >= 3)
            {
                bool anyInteriorVx = false;
                for (int vx = minGx + 1; vx <= maxGx; vx++) if (_needGirderVx[vx] != 0) { anyInteriorVx = true; break; }
                if (!anyInteriorVx) _needGirderVx[minGx + (maxGx - minGx + 1) / 2] |= 1;
            }
            if (maxGz - minGz + 1 >= 3)
            {
                bool anyInteriorVz = false;
                for (int vz = minGz + 1; vz <= maxGz; vz++) if (_needGirderVz[vz] != 0) { anyInteriorVz = true; break; }
                if (!anyInteriorVz) _needGirderVz[minGz + (maxGz - minGz + 1) / 2] |= 1;
            }

            // Gecis 1-2: Once merdivenle kesilmeyen ana kolon akslari (kolondan kolona kesintisiz ana kirisler)
            EmitRcVerticalGirderLines(graph, supportStory, deckY, minGx, maxGx, minGz, maxGz, beamDiam, maxBeamCells, cellM, onlyUnblockedLines: true, onlyPrimaryColumnLines: true, outElements, outMacroVolumes, outDagEmits, outDagEdges);
            EmitRcHorizontalGirderLines(graph, supportStory, deckY, minGx, maxGx, minGz, maxGz, beamDiam, maxBeamCells, cellM, forceAllNeededLines: false, onlyUnblockedLines: true, onlyPrimaryColumnLines: true, outElements, outMacroVolumes, outDagEmits, outDagEdges);

            // Gecis 3: Kesintisiz tali/merdiven kenar Z-trimmer kirisleri (ana X-kirislere oturur, bloklu X-kirislere mesnet olur)
            EmitRcVerticalGirderLines(graph, supportStory, deckY, minGx, maxGx, minGz, maxGz, beamDiam, maxBeamCells, cellM, onlyUnblockedLines: true, onlyPrimaryColumnLines: false, outElements, outMacroVolumes, outDagEmits, outDagEdges);

            // Gecis 4-5: Kalan X-kirisleri (merdivenle kesilen ana + tali X-basliklari) ve kalan bloklu Z-kirisleri
            EmitRcHorizontalGirderLines(graph, supportStory, deckY, minGx, maxGx, minGz, maxGz, beamDiam, maxBeamCells, cellM, forceAllNeededLines: false, onlyUnblockedLines: false, onlyPrimaryColumnLines: false, outElements, outMacroVolumes, outDagEmits, outDagEdges);
            EmitRcVerticalGirderLines(graph, supportStory, deckY, minGx, maxGx, minGz, maxGz, beamDiam, maxBeamCells, cellM, onlyUnblockedLines: false, onlyPrimaryColumnLines: false, outElements, outMacroVolumes, outDagEmits, outDagEdges);

            // Gecis D: Genis aciklik (>= 3x3 hucre) icinde hicbir kenarinda kiris olmayan tabliye hucresi kaldiysa tali dis kirisi ekle
            bool addedSecondaryRib = false;
            for (int gz = minGz; gz <= maxGz; gz++)
            {
                for (int gx = minGx; gx <= maxGx; gx++)
                {
                    int cIdx = gz * GridDim + gx;
                    if (_floorCellMask[cIdx] == 0 || _stairCutMask[cIdx] != 0) continue;
                    if (_horizBeamDag[gz * GridDim + gx] < 0 &&
                        _horizBeamDag[(gz + 1) * GridDim + gx] < 0 &&
                        _vertBeamDag[gz * VertexDim + gx] < 0 &&
                        _vertBeamDag[gz * VertexDim + (gx + 1)] < 0)
                    {
                        _needGirderVz[gz + 1] |= 1;
                        addedSecondaryRib = true;
                    }
                }
            }
            if (addedSecondaryRib)
            {
                EmitRcHorizontalGirderLines(graph, supportStory, deckY, minGx, maxGx, minGz, maxGz, beamDiam, maxBeamCells, cellM, forceAllNeededLines: true, onlyUnblockedLines: false, onlyPrimaryColumnLines: false, outElements, outMacroVolumes, outDagEmits, outDagEdges);
            }
        }

        private void EmitRcVerticalGirderLines(
            ModularBuildingPlanGraph graph, int supportStory, float deckY,
            int minGx, int maxGx, int minGz, int maxGz,
            float beamDiam, int maxBeamCells, float cellM,
            bool onlyUnblockedLines, bool onlyPrimaryColumnLines,
            List<PlanElementEmit> outElements, List<PlannerMacroVolume> outMacroVolumes,
            List<StructuredPlanEmit> outDagEmits, List<DagEdgePair> outDagEdges)
        {
            for (int vx = minGx; vx <= maxGx + 1; vx++)
            {
                if (onlyPrimaryColumnLines && (_needGirderVx[vx] & 2) == 0) continue;
                if (onlyUnblockedLines)
                {
                    bool anyBlocked = false;
                    for (int gzChk = minGz; gzChk <= maxGz; gzChk++)
                    {
                        if (_vertBeamBlockedByStair[gzChk * VertexDim + vx] != 0) { anyBlocked = true; break; }
                    }
                    if (anyBlocked) continue;
                }

                int gz = minGz;
                while (gz <= maxGz)
                {
                    bool westOcc = vx > 0 && _floorCellMask[gz * GridDim + (vx - 1)] != 0;
                    bool eastOcc = vx < GridDim && _floorCellMask[gz * GridDim + vx] != 0;
                    bool isBoundary = westOcc != eastOcc;
                    bool isStairEdge = (vx > 0 && _stairCutMask[gz * GridDim + (vx - 1)] != 0) ||
                                       (vx < GridDim && _stairCutMask[gz * GridDim + vx] != 0);
                    bool cutByChamfer =
                        (westOcc && !eastOcc && IsChamferCuttingEast(_floorCellChamfer[gz * GridDim + (vx - 1)])) ||
                        (eastOcc && !westOcc && IsChamferCuttingWest(_floorCellChamfer[gz * GridDim + vx]));

                    bool needVert = (westOcc || eastOcc) &&
                                    !cutByChamfer &&
                                    _vertBeamDag[gz * VertexDim + vx] < 0 &&
                                    _vertBeamBlockedByStair[gz * VertexDim + vx] == 0 &&
                                    (isBoundary || isStairEdge || _needGirderVx[vx] != 0);
                    if (!needVert) { gz++; continue; }

                    int runStart = gz;
                    gz++;
                    while (gz <= maxGz)
                    {
                        bool wO = vx > 0 && _floorCellMask[gz * GridDim + (vx - 1)] != 0;
                        bool eO = vx < GridDim && _floorCellMask[gz * GridDim + vx] != 0;
                        bool bnd = wO != eO;
                        bool stE = (vx > 0 && _stairCutMask[gz * GridDim + (vx - 1)] != 0) ||
                                   (vx < GridDim && _stairCutMask[gz * GridDim + vx] != 0);
                        bool chCut =
                            (wO && !eO && IsChamferCuttingEast(_floorCellChamfer[gz * GridDim + (vx - 1)])) ||
                            (eO && !wO && IsChamferCuttingWest(_floorCellChamfer[gz * GridDim + vx]));
                        if (!(wO || eO) || chCut ||
                            _vertBeamDag[gz * VertexDim + vx] >= 0 ||
                            _vertBeamBlockedByStair[gz * VertexDim + vx] != 0 ||
                            !(bnd || stE || _needGirderVx[vx] != 0))
                        {
                            break;
                        }
                        gz++;
                    }
                    int runEnd = gz;

                    int segA = runStart;
                    int maskBase = supportStory * VerticesPerStory;
                    while (segA < runEnd)
                    {
                        int segB = segA + 1;
                        while (segB < runEnd && (segB - segA) < maxBeamCells)
                        {
                            byte mMid = _storyNodeMask[maskBase + segB * VertexDim + vx];
                            if (_vertPostDag[segB * VertexDim + vx] >= 0 ||
                                (mMid & 3) != 0 ||
                                HasHorizBeamTouchingVertex(vx, segB))
                                break;
                            segB++;
                        }

                        Vector2 locA = new Vector2((vx + graph.GridOriginX) * cellM, (segA + graph.GridOriginZ) * cellM);
                        Vector2 locB = new Vector2((vx + graph.GridOriginX) * cellM, (segB + graph.GridOriginZ) * cellM);

                        float trimA;
                        byte mA = _storyNodeMask[maskBase + segA * VertexDim + vx];
                        if ((mA & 3) != 0 || (mA & 8) != 0 || HasHorizBeamTouchingVertex(vx, segA))
                        {
                            trimA = ColumnHalfWidthM;
                        }
                        else
                        {
                            mA |= 8;
                            bool hasSouthCont = segA > 0 && (_vertBeamDag[(segA - 1) * VertexDim + vx] >= 0 || (mA & 4) != 0);
                            if (!hasSouthCont)
                            {
                                mA |= 4;
                                trimA = -ColumnHalfWidthM;
                            }
                            else
                            {
                                trimA = 0f;
                            }
                            _storyNodeMask[maskBase + segA * VertexDim + vx] = mA;
                        }

                        for (int vzMid = segA + 1; vzMid < segB; vzMid++)
                        {
                            _storyNodeMask[maskBase + vzMid * VertexDim + vx] |= 12;
                        }

                        float trimB;
                        byte mB = _storyNodeMask[maskBase + segB * VertexDim + vx];
                        if ((mB & 3) != 0 || (mB & 4) != 0 || HasHorizBeamTouchingVertex(vx, segB))
                        {
                            trimB = ColumnHalfWidthM;
                        }
                        else
                        {
                            mB |= 4;
                            bool hasNorthCont = (segB < runEnd) ||
                                                (segB < GridDim && (_vertBeamDag[segB * VertexDim + vx] >= 0 || (mB & 8) != 0));
                            if (!hasNorthCont)
                            {
                                mB |= 8;
                                trimB = -ColumnHalfWidthM;
                            }
                            else
                            {
                                trimB = 0f;
                            }
                            _storyNodeMask[maskBase + segB * VertexDim + vx] = mB;
                        }

                        int parentA = ResolveGridVertexFloorBeamParent(supportStory, vx, segA, locA, allowHoriz: true);
                        int parentB = ResolveGridVertexFloorBeamParent(supportStory, vx, segB, locB, allowHoriz: true);

                        int joistDag = EmitModularFloorBeamSegment(
                            graph, supportStory, deckY, locA, locB,
                            parentA, parentB, beamDiam, steel: false,
                            outElements, outMacroVolumes, outDagEmits, outDagEdges,
                            trimStartM: trimA, trimEndM: trimB);

                        for (int vzShor = segA; vzShor <= segB; vzShor++)
                        {
                            if ((uint)vzShor < VertexDim && _shoringGridDag[vzShor * VertexDim + vx] >= 0)
                            {
                                AddDagEdge(outDagEdges, _shoringGridDag[vzShor * VertexDim + vx], joistDag);
                            }
                        }

                        for (int k = segA; k < segB; k++) _vertBeamDag[k * VertexDim + vx] = joistDag;
                        segA = segB;
                    }
                }
            }
        }

        private void EmitRcHorizontalGirderLines(
            ModularBuildingPlanGraph graph, int supportStory, float deckY,
            int minGx, int maxGx, int minGz, int maxGz,
            float beamDiam, int maxBeamCells, float cellM,
            bool forceAllNeededLines, bool onlyUnblockedLines, bool onlyPrimaryColumnLines,
            List<PlanElementEmit> outElements, List<PlannerMacroVolume> outMacroVolumes,
            List<StructuredPlanEmit> outDagEmits, List<DagEdgePair> outDagEdges)
        {
            for (int vz = minGz; vz <= maxGz + 1; vz++)
            {
                if (onlyPrimaryColumnLines && (_needGirderVz[vz] & 2) == 0) continue;
                if (onlyUnblockedLines)
                {
                    bool anyBlocked = false;
                    for (int gxChk = minGx; gxChk <= maxGx; gxChk++)
                    {
                        if (_horizBeamBlockedByStair[vz * GridDim + gxChk] != 0) { anyBlocked = true; break; }
                    }
                    if (anyBlocked) continue;
                }
                int gx = minGx;
                while (gx <= maxGx)
                {
                    bool southOcc = vz > 0 && _floorCellMask[(vz - 1) * GridDim + gx] != 0;
                    bool northOcc = vz < GridDim && _floorCellMask[vz * GridDim + gx] != 0;
                    bool isBoundary = southOcc != northOcc;
                    bool isStairEdge = (vz > 0 && _stairCutMask[(vz - 1) * GridDim + gx] != 0) ||
                                       (vz < GridDim && _stairCutMask[vz * GridDim + gx] != 0);
                    bool cutByChamfer =
                        (southOcc && !northOcc && IsChamferCuttingNorth(_floorCellChamfer[(vz - 1) * GridDim + gx])) ||
                        (northOcc && !southOcc && IsChamferCuttingSouth(_floorCellChamfer[vz * GridDim + gx]));

                    bool needHoriz = (southOcc || northOcc) &&
                                     !cutByChamfer &&
                                     _horizBeamDag[vz * GridDim + gx] < 0 &&
                                     _horizBeamBlockedByStair[vz * GridDim + gx] == 0 &&
                                     (isBoundary || isStairEdge || _needGirderVz[vz] != 0 || forceAllNeededLines && _needGirderVz[vz] != 0);
                    if (!needHoriz) { gx++; continue; }

                    int runStart = gx;
                    gx++;
                    while (gx <= maxGx)
                    {
                        bool sO = vz > 0 && _floorCellMask[(vz - 1) * GridDim + gx] != 0;
                        bool nO = vz < GridDim && _floorCellMask[vz * GridDim + gx] != 0;
                        bool bnd = sO != nO;
                        bool stE = (vz > 0 && _stairCutMask[(vz - 1) * GridDim + gx] != 0) ||
                                   (vz < GridDim && _stairCutMask[vz * GridDim + gx] != 0);
                        bool chCut =
                            (sO && !nO && IsChamferCuttingNorth(_floorCellChamfer[(vz - 1) * GridDim + gx])) ||
                            (nO && !sO && IsChamferCuttingSouth(_floorCellChamfer[vz * GridDim + gx]));
                        if (!(sO || nO) || chCut ||
                            _horizBeamDag[vz * GridDim + gx] >= 0 ||
                            _horizBeamBlockedByStair[vz * GridDim + gx] != 0 ||
                            !(bnd || stE || _needGirderVz[vz] != 0))
                        {
                            break;
                        }
                        gx++;
                    }
                    int runEnd = gx;

                    int segA = runStart;
                    int maskBase = supportStory * VerticesPerStory;
                    while (segA < runEnd)
                    {
                        int segB = segA + 1;
                        while (segB < runEnd && (segB - segA) < maxBeamCells)
                        {
                            byte mMid = _storyNodeMask[maskBase + vz * VertexDim + segB];
                            if (_vertPostDag[vz * VertexDim + segB] >= 0 ||
                                (mMid & 12) != 0 ||
                                HasVertBeamTouchingVertex(segB, vz))
                                break;
                            segB++;
                        }

                        Vector2 locA = new Vector2((segA + graph.GridOriginX) * cellM, (vz + graph.GridOriginZ) * cellM);
                        Vector2 locB = new Vector2((segB + graph.GridOriginX) * cellM, (vz + graph.GridOriginZ) * cellM);

                        float trimA;
                        byte mA = _storyNodeMask[maskBase + vz * VertexDim + segA];
                        if ((mA & 12) != 0 || (mA & 2) != 0 || HasVertBeamTouchingVertex(segA, vz))
                        {
                            trimA = ColumnHalfWidthM;
                        }
                        else
                        {
                            mA |= 2;
                            bool hasWestCont = segA > 0 && (_horizBeamDag[vz * GridDim + (segA - 1)] >= 0 || (mA & 1) != 0);
                            if (!hasWestCont)
                            {
                                mA |= 1;
                                trimA = -ColumnHalfWidthM;
                            }
                            else
                            {
                                trimA = 0f;
                            }
                            _storyNodeMask[maskBase + vz * VertexDim + segA] = mA;
                        }

                        for (int vxMid = segA + 1; vxMid < segB; vxMid++)
                        {
                            _storyNodeMask[maskBase + vz * VertexDim + vxMid] |= 3;
                        }

                        float trimB;
                        byte mB = _storyNodeMask[maskBase + vz * VertexDim + segB];
                        if ((mB & 12) != 0 || (mB & 1) != 0 || HasVertBeamTouchingVertex(segB, vz))
                        {
                            trimB = ColumnHalfWidthM;
                        }
                        else
                        {
                            mB |= 1;
                            bool hasEastCont = (segB < runEnd) ||
                                               (segB < GridDim && (_horizBeamDag[vz * GridDim + segB] >= 0 || (mB & 2) != 0));
                            if (!hasEastCont)
                            {
                                mB |= 2;
                                trimB = -ColumnHalfWidthM;
                            }
                            else
                            {
                                trimB = 0f;
                            }
                            _storyNodeMask[maskBase + vz * VertexDim + segB] = mB;
                        }

                        int parentA = ResolveGridVertexFloorBeamParent(supportStory, segA, vz, locA, allowHoriz: false);
                        int parentB = ResolveGridVertexFloorBeamParent(supportStory, segB, vz, locB, allowHoriz: false);

                        int girderDag = EmitModularFloorBeamSegment(
                            graph, supportStory, deckY, locA, locB,
                            parentA, parentB, beamDiam, steel: false,
                            outElements, outMacroVolumes, outDagEmits, outDagEdges,
                            trimStartM: trimA, trimEndM: trimB);

                        for (int vxShor = segA; vxShor <= segB; vxShor++)
                        {
                            if ((uint)vxShor < VertexDim && _shoringGridDag[vz * VertexDim + vxShor] >= 0)
                            {
                                AddDagEdge(outDagEdges, _shoringGridDag[vz * VertexDim + vxShor], girderDag);
                            }
                        }

                        for (int k = segA; k < segB; k++) _horizBeamDag[vz * GridDim + k] = girderDag;
                        segA = segB;
                    }
                }
            }
        }

        // ==================== GERIYE DONUK LEGACY EMIT YARDIMCILARI ====================

        private void EmitCompleteReinforcedConcreteHousePlanGraph(
            HousePlanGraph graph,
            Quaternion qYaw,
            Vector2 fAxis,
            Vector2 rAxis,
            int storyCount,
            float storyH,
            float colHalfW,
            float beamDiam,
            float beamHalfH,
            float beamHalfW,
            float deckThick,
            List<PlanElementEmit> outElements,
            List<PlanCoverageZoneSpec> outCoverageZones,
            List<PlanOpeningEmit> outOpenings)
        {
            Vector3 rightW = Vector3.Transform(Vector3.UnitX, qYaw);
            Vector3 fwdW = Vector3.Transform(Vector3.UnitZ, qYaw);

            // 1) Poligon ayak izi eksen sinirlari & radye temel (ConcreteFoundationSlab)
            float minF = float.MaxValue, maxF = float.MinValue;
            float minR = float.MaxValue, maxR = float.MinValue;
            for (int i = 0; i < graph.Vertices.Count; i++)
            {
                Vector2 dv = graph.Vertices[i].Position - graph.CentroidXZ;
                float pf = Vector2.Dot(dv, fAxis);
                float pr = Vector2.Dot(dv, rAxis);
                if (pf < minF) minF = pf;
                if (pf > maxF) maxF = pf;
                if (pr < minR) minR = pr;
                if (pr > maxR) maxR = pr;
            }

            float spanF = MathF.Max(1.0f, maxF - minF);
            float spanR = MathF.Max(1.0f, maxR - minR);
            Quaternion qFlat = CreateBasisRotation(new Vector3(rAxis.X, 0f, rAxis.Y), Vector3.UnitY, new Vector3(fAxis.X, 0f, fAxis.Y));
            Vector2 boxCenterXZ = graph.CentroidXZ + fAxis * ((minF + maxF) * 0.5f) + rAxis * ((minR + maxR) * 0.5f);

            float raftHalfH = FoundationSlabThicknessM * 0.5f;
            float raftCenterY = graph.BaseGroundY - raftHalfH;
            float totalRaftR = spanR + colHalfW * 2f;
            float totalRaftF = spanF + colHalfW * 2f;
            int raftSegsR = System.Math.Max(1, (int)MathF.Ceiling(totalRaftR / MaxRaftSlabDimM));
            int raftSegsF = System.Math.Max(1, (int)MathF.Ceiling(totalRaftF / MaxRaftSlabDimM));
            float segR = totalRaftR / raftSegsR;
            float segF = totalRaftF / raftSegsF;
            Vector3 raftHe = new Vector3(segR * 0.5f, raftHalfH, segF * 0.5f);
            float startR = minR - colHalfW;
            float startF = minF - colHalfW;
            for (int rf = 0; rf < raftSegsF; rf++)
            {
                float offF = startF + (rf + 0.5f) * segF;
                for (int rr = 0; rr < raftSegsR; rr++)
                {
                    float offR = startR + (rr + 0.5f) * segR;
                    Vector2 segXZ = graph.CentroidXZ + fAxis * offF + rAxis * offR;
                    outElements.Add(new PlanElementEmit
                    {
                        Kind = PlanElementKind.ConcreteFoundationSlab,
                        Stage = PlanBuildStage.Stage1_Posts,
                        StoryIndex = 0,
                        WallBayId = 0,
                        Position = new Vector3(segXZ.X, raftCenterY, segXZ.Y),
                        Rotation = qFlat,
                        LengthM = segR,
                        DiameterM = segF,
                        HalfExtents = raftHe,
                        IsGrounded = true,
                        IsBuiltLocked = false
                    });
                }
            }

            // 2) Benzersiz tasiyici kolon XZ listesi (her poligon kosesi + > 4.0m cephelerde <= 3.60m dengeli bay kolonlari + > 4.0m ic merkez aks kolonu)
            Span<Vector2> colXZList = stackalloc Vector2[64];
            int colXZCount = 0;

            static void AddUniqueColXZ(ref Span<Vector2> list, ref int count, Vector2 pt)
            {
                for (int k = 0; k < count; k++)
                {
                    if (Vector2.DistanceSquared(list[k], pt) <= 0.22f * 0.22f) return;
                }
                if (count < list.Length) list[count++] = pt;
            }

            for (int v = 0; v < graph.Vertices.Count; v++)
            {
                AddUniqueColXZ(ref colXZList, ref colXZCount, graph.Vertices[v].Position);
            }

            for (int e = 0; e < graph.ExteriorEdges.Count; e++)
            {
                PlanWallEdge edge = graph.ExteriorEdges[e];
                if ((uint)edge.VertexA >= (uint)graph.Vertices.Count || (uint)edge.VertexB >= (uint)graph.Vertices.Count) continue;
                Vector2 pA = graph.Vertices[edge.VertexA].Position;
                Vector2 pB = graph.Vertices[edge.VertexB].Position;
                float edgeLen = Vector2.Distance(pA, pB);
                int bays = edgeLen > 4.00f ? System.Math.Max(2, (int)MathF.Ceiling(edgeLen / CanonicalRcBaySpanXM)) : 1;
                for (int b = 1; b < bays; b++)
                {
                    AddUniqueColXZ(ref colXZList, ref colXZCount, Vector2.Lerp(pA, pB, (float)b / bays));
                }
            }

            if (graph.IsPolygonClosed && spanR > 4.00f && spanF > 4.00f && graph.ContainsPoint(boxCenterXZ, marginM: 0.80f))
            {
                AddUniqueColXZ(ref colXZList, ref colXZCount, boxCenterXZ);
            }

            // Not: HousePlanGraph.Columns ahsap DefaultMaxBaySpanM (3.2m) 3-bay izgarasini tuttugu icin
            // Betonarme (3.6m x 2.7m 2x2 bay) cephe tugla dolgulari icine fazladan ahsap direk kopyalanmaz!

            // 3) HER KATTA (Story 0 VE Story 1+): ConcreteColumn + eslesmis RebarCage + 4 sokulebilir FormworkPanel
            for (int s = 0; s < storyCount; s++)
            {
                bool isGroundStory = s == 0;
                PlanBuildStage liftStage = isGroundStory ? PlanBuildStage.Stage1_Posts : PlanBuildStage.Stage3_BeamsAndFloor;
                float storyFloorY = graph.BaseGroundY + s * storyH;
                float storyCeilY = graph.BaseGroundY + (s + 1) * storyH;
                float colBotY = isGroundStory
                    ? (graph.BaseGroundY - FoundationPitDepthM)
                    : (storyFloorY + beamHalfH + deckThick);
                float colTopY = MathF.Max(colBotY + 0.50f, storyCeilY - beamHalfH);
                float colLen = colTopY - colBotY;
                float colMidY = colBotY + colLen * 0.5f;

                float formBotY = isGroundStory ? graph.BaseGroundY : colBotY;
                float formH = MathF.Max(0.45f, colTopY - formBotY);
                float formMidY = formBotY + formH * 0.5f;

                for (int c = 0; c < colXZCount; c++)
                {
                    Vector2 xz = colXZList[c];
                    if (isGroundStory)
                    {
                        float pierBotY = graph.BaseGroundY - FoundationPitDepthM;
                        float pierTopY = graph.BaseGroundY - FoundationSlabThicknessM;
                        float pierH = MathF.Max(0.20f, pierTopY - pierBotY);
                        float pierHalfW = colHalfW * 1.50f;
                        outElements.Add(new PlanElementEmit
                        {
                            Kind = PlanElementKind.ConcreteFoundationSlab,
                            Stage = PlanBuildStage.Stage1_Posts,
                            StoryIndex = 0,
                            WallBayId = 0,
                            Position = new Vector3(xz.X, 0.5f * (pierBotY + pierTopY), xz.Y),
                            Rotation = qYaw,
                            LengthM = pierHalfW * 2f,
                            DiameterM = pierH,
                            HalfExtents = new Vector3(pierHalfW, pierH * 0.5f, pierHalfW),
                            IsGrounded = true,
                            IsBuiltLocked = false
                        });
                    }

                    Vector3 formCenter = new Vector3(xz.X, formMidY, xz.Y);
                    for (int side = 0; side < 4; side++)
                    {
                        float off = colHalfW + FormworkThicknessM * 0.5f;
                        Vector3 formPos = side switch
                        {
                            0 => formCenter + rightW * off,
                            1 => formCenter - rightW * off,
                            2 => formCenter + fwdW * off,
                            _ => formCenter - fwdW * off
                        };
                        Vector3 formHe = side < 2
                            ? new Vector3(FormworkThicknessM * 0.5f, formH * 0.5f, colHalfW)
                            : new Vector3(colHalfW + FormworkThicknessM, formH * 0.5f, FormworkThicknessM * 0.5f);

                        outElements.Add(new PlanElementEmit
                        {
                            Kind = PlanElementKind.FormworkPanel,
                            Stage = liftStage,
                            StoryIndex = s,
                            WallBayId = 0,
                            Position = formPos,
                            Rotation = qYaw,
                            LengthM = formH,
                            DiameterM = colHalfW * 2f,
                            HalfExtents = formHe,
                            IsGrounded = false,
                            IsBuiltLocked = false
                        });
                        LastEmittedFormworkCount++;
                    }

                    float rebarBotY = isGroundStory ? (colBotY + 0.04f) : (colBotY + 0.02f);
                    float rebarTopY = colTopY - 0.02f;
                    float rebarLen = MathF.Max(0.42f, rebarTopY - rebarBotY);
                    outElements.Add(new PlanElementEmit
                    {
                        Kind = PlanElementKind.RebarCage,
                        Stage = liftStage,
                        StoryIndex = s,
                        WallBayId = 0,
                        Position = new Vector3(xz.X, (rebarBotY + rebarTopY) * 0.5f, xz.Y),
                        Rotation = qYaw,
                        LengthM = rebarLen,
                        DiameterM = colHalfW * 1.30f,
                        HalfExtents = new Vector3(colHalfW * 0.65f, rebarLen * 0.5f, colHalfW * 0.65f),
                        IsGrounded = isGroundStory,
                        IsBuiltLocked = false
                    });

                    outElements.Add(new PlanElementEmit
                    {
                        Kind = PlanElementKind.ConcreteColumn,
                        Stage = liftStage,
                        StoryIndex = s,
                        WallBayId = 0,
                        Position = new Vector3(xz.X, colMidY, xz.Y),
                        Rotation = qYaw,
                        LengthM = colLen,
                        DiameterM = colHalfW * 2f,
                        HalfExtents = new Vector3(colHalfW, colLen * 0.5f, colHalfW),
                        IsGrounded = isGroundStory,
                        IsBuiltLocked = false
                    });
                }
            }

            // 4) Her katta kolon basliklarini kesintisiz baglayan yatay RC hatil kirisleri + tabliye + en son kolonlar arasi tugla dolgu duvarlar
            int bayId = 1;
            var clippedSegs = AcquireClippedSegs();

            for (int s = 0; s < storyCount; s++)
            {
                float storyBaseY = graph.BaseGroundY + s * storyH;
                float topBeamY = storyBaseY + storyH;

                for (int e = 0; e < graph.ExteriorEdges.Count; e++)
                {
                    PlanWallEdge edge = graph.ExteriorEdges[e];
                    if ((uint)edge.VertexA >= (uint)graph.Vertices.Count || (uint)edge.VertexB >= (uint)graph.Vertices.Count) continue;
                    Vector2 pA = graph.Vertices[edge.VertexA].Position;
                    Vector2 pB = graph.Vertices[edge.VertexB].Position;
                    float edgeLen = Vector2.Distance(pA, pB);
                    int bays = edgeLen > 4.00f ? System.Math.Max(2, (int)MathF.Ceiling(edgeLen / CanonicalRcBaySpanXM)) : 1;

                    for (int b = 0; b < bays; b++)
                    {
                        Vector2 subA = Vector2.Lerp(pA, pB, (float)b / bays);
                        Vector2 subB = Vector2.Lerp(pA, pB, (float)(b + 1) / bays);
                        EmitSegmentedGirderBeam(subA, subB, topBeamY, s, edge.IsBuiltLocked, beamDiam, beamHalfW, outElements);

                        bool subHasDoor = (s == 0) && edge.HasDoor && b == 0;
                        int subWindows = (!subHasDoor && edge.WindowCount > 0) ? 1 : 0;
                        EmitLegacyWallWithOpenings(
                            subA, subB, storyBaseY, storyH, s,
                            subHasDoor, edge.DoorWidthM, subWindows,
                            edge.IsBuiltLocked, colHalfW, beamHalfH, deckThick, steel: false,
                            ref bayId, outElements, outOpenings);
                    }
                }

                if (graph.IsPolygonClosed && graph.Vertices.Count >= 3)
                {
                    if (spanF > 4.00f)
                    {
                        clippedSegs.Clear();
                        ClipLineInsidePolygonAnalytical(graph, boxCenterXZ, rAxis, clippedSegs);
                        for (int k = 0; k < clippedSegs.Count; k++)
                        {
                            EmitSegmentedGirderBeam(clippedSegs[k].A, clippedSegs[k].B, topBeamY, s, false, beamDiam, beamHalfW, outElements);
                        }
                    }
                    if (spanR > 4.00f)
                    {
                        clippedSegs.Clear();
                        ClipLineInsidePolygonAnalytical(graph, boxCenterXZ, fAxis, clippedSegs);
                        for (int k = 0; k < clippedSegs.Count; k++)
                        {
                            EmitSegmentedGirderBeam(clippedSegs[k].A, clippedSegs[k].B, topBeamY, s, false, beamDiam, beamHalfW, outElements);
                        }
                    }

                    // Kat veya duz teras cati ConcreteSlabDeck tabliyesi + gecici ShoringProp
                    bool isUpperFloor = s + 1 < storyCount;
                    bool isFlatRoof = s == storyCount - 1 && (graph.RoofStyle == RoofStylePreset.FlatTerrace || graph.RoofFaces.Count == 0);
                    if (isUpperFloor || isFlatRoof)
                    {
                        float finishedLowerY = s == 0 ? storyBaseY : (storyBaseY + beamHalfH + deckThick);
                        float slabSoffitY = topBeamY + beamHalfH;
                        float propLen = MathF.Max(0.80f, slabSoffitY - finishedLowerY);
                        PlanBuildStage propStage = (isUpperFloor || s == 0) ? PlanBuildStage.Stage3_BeamsAndFloor : PlanBuildStage.Stage4_RaftersAndRoof;
                        outElements.Add(new PlanElementEmit
                        {
                            Kind = PlanElementKind.ShoringProp,
                            Stage = propStage,
                            StoryIndex = s,
                            WallBayId = 0,
                            Position = new Vector3(boxCenterXZ.X, finishedLowerY + propLen * 0.5f, boxCenterXZ.Y),
                            Rotation = Quaternion.Identity,
                            LengthM = propLen,
                            DiameterM = ShoringPropDiameterM,
                            HalfExtents = new Vector3(ShoringPropDiameterM * 0.5f, propLen * 0.5f, ShoringPropDiameterM * 0.5f),
                            IsGrounded = false,
                            IsBuiltLocked = false
                        });
                        LastEmittedShoringPropCount++;

                        PlanBuildStage slabStage = isUpperFloor ? PlanBuildStage.Stage3_BeamsAndFloor : PlanBuildStage.Stage4_RaftersAndRoof;
                        int slabStory = isUpperFloor ? (s + 1) : storyCount;
                        float slabCenterY = slabSoffitY + deckThick * 0.5f;
                        Vector3 slabHe = new Vector3(spanR * 0.5f + colHalfW, deckThick * 0.5f, spanF * 0.5f + colHalfW);

                        outElements.Add(new PlanElementEmit
                        {
                            Kind = PlanElementKind.RebarCage,
                            Stage = slabStage,
                            StoryIndex = slabStory,
                            WallBayId = 0,
                            Position = new Vector3(boxCenterXZ.X, slabCenterY, boxCenterXZ.Y),
                            Rotation = CreateFromToUp(new Vector3(rAxis.X, 0f, rAxis.Y)),
                            LengthM = spanR,
                            DiameterM = 0.08f,
                            HalfExtents = new Vector3(0.04f, spanR * 0.5f, 0.04f),
                            IsGrounded = false,
                            IsBuiltLocked = false
                        });

                        outElements.Add(new PlanElementEmit
                        {
                            Kind = PlanElementKind.ConcreteSlabDeck,
                            Stage = slabStage,
                            StoryIndex = slabStory,
                            WallBayId = 0,
                            Position = new Vector3(boxCenterXZ.X, slabCenterY, boxCenterXZ.Y),
                            Rotation = qFlat,
                            LengthM = spanR + colHalfW * 2f,
                            DiameterM = spanF + colHalfW * 2f,
                            HalfExtents = slabHe,
                            IsGrounded = false,
                            IsBuiltLocked = false
                        });

                        outCoverageZones.Add(new PlanCoverageZoneSpec
                        {
                            Stage = slabStage,
                            ElementKind = isUpperFloor ? PlanElementKind.FloorPlank : PlanElementKind.RoofSheathing,
                            Center = new Vector3(boxCenterXZ.X, slabCenterY + 0.12f, boxCenterXZ.Y),
                            Rotation = qFlat,
                            HalfExtents = new Vector3(spanR * 0.48f, 0.25f, spanF * 0.48f)
                        });
                    }
                }
            }

            float perpClearThreshSq = (colHalfW + WallThicknessM * 0.5f + 0.03f) * (colHalfW + WallThicknessM * 0.5f + 0.03f);
            Span<float> iwSplitT = stackalloc float[16];
            for (int iw = 0; iw < graph.InteriorWalls.Count; iw++)
            {
                PlanInteriorWall wall = graph.InteriorWalls[iw];
                if (wall.StoryIndex >= storyCount) continue;
                float baseY = graph.BaseGroundY + wall.StoryIndex * storyH;
                Vector2 wStart = wall.Start;
                Vector2 wEnd = wall.End;
                Vector2 wDelta = wEnd - wStart;
                float wLen = wDelta.Length();
                if (wLen < 0.60f) continue;

                Vector2 wDir = wDelta / wLen;
                float startTrimProj = 0f;
                float endTrimProj = wLen;
                for (int c = 0; c < colXZCount; c++)
                {
                    Vector2 ap = colXZList[c] - wStart;
                    float proj = Vector2.Dot(ap, wDir);
                    Vector2 perp = ap - wDir * proj;
                    if (perp.LengthSquared() > perpClearThreshSq) continue;
                    if (proj > -colHalfW && proj <= colHalfW + 0.25f && proj > startTrimProj)
                        startTrimProj = proj;
                    else if (proj >= wLen - (colHalfW + 0.25f) && proj < wLen + colHalfW && proj < endTrimProj)
                        endTrimProj = proj;
                }

                if (endTrimProj - startTrimProj < 0.60f) continue;
                if (startTrimProj > 1e-4f || endTrimProj < wLen - 1e-4f)
                {
                    Vector2 origStart = wStart;
                    wStart = origStart + wDir * startTrimProj;
                    wEnd = origStart + wDir * endTrimProj;
                    wDelta = wEnd - wStart;
                    wLen = wDelta.Length();
                    if (wLen < 0.60f) continue;
                }

                iwSplitT[0] = 0f;
                int tCount = 1;
                for (int c = 0; c < colXZCount && tCount < iwSplitT.Length - 1; c++)
                {
                    Vector2 ap = colXZList[c] - wStart;
                    float proj = Vector2.Dot(ap, wDir);
                    if (proj <= colHalfW + 0.20f || proj >= wLen - (colHalfW + 0.20f)) continue;
                    Vector2 perp = ap - wDir * proj;
                    if (perp.LengthSquared() > perpClearThreshSq) continue;

                    float t = proj / wLen;
                    bool dup = false;
                    for (int k = 0; k < tCount; k++)
                    {
                        if (MathF.Abs(iwSplitT[k] - t) * wLen <= 0.25f) { dup = true; break; }
                    }
                    if (dup) continue;

                    int ins = tCount;
                    while (ins > 1 && iwSplitT[ins - 1] > t)
                    {
                        iwSplitT[ins] = iwSplitT[ins - 1];
                        ins--;
                    }
                    iwSplitT[ins] = t;
                    tCount++;
                }
                iwSplitT[tCount++] = 1f;

                for (int seg = 0; seg < tCount - 1; seg++)
                {
                    Vector2 subStart = Vector2.Lerp(wStart, wEnd, iwSplitT[seg]);
                    Vector2 subEnd = Vector2.Lerp(wStart, wEnd, iwSplitT[seg + 1]);
                    bool segHasDoor = wall.HasDoor && seg == 0;
                    EmitLegacyWallWithOpenings(
                        subStart, subEnd,
                        baseY, storyH, wall.StoryIndex,
                        segHasDoor, wall.DoorWidthM, windowCount: 0,
                        isLocked: false, colHalfW, beamHalfH, deckThick, steel: false,
                        ref bayId, outElements, outOpenings);
                }
            }
        }

        private static void EmitLegacyWallWithOpenings(
            Vector2 pA,
            Vector2 pB,
            float storyBaseY,
            float storyHeightM,
            int storyIndex,
            bool hasDoor,
            float doorWidthM,
            int windowCount,
            bool isLocked,
            float colHalfW,
            float beamHalfH,
            float deckThick,
            bool steel,
            ref int bayIdCounter,
            List<PlanElementEmit> outElements,
            List<PlanOpeningEmit> outOpenings)
        {
            Vector2 delta = pB - pA;
            float totalLen = delta.Length();
            if (totalLen < 0.60f) return;

            Vector3 dir3 = new Vector3(delta.X / totalLen, 0f, delta.Y / totalLen);
            Vector3 normal = Vector3.Normalize(Vector3.Cross(dir3, Vector3.UnitY));
            Quaternion rot = CreateBasisRotation(normal, dir3, Vector3.UnitY);

            float insetM = MathF.Min(colHalfW + 0.004f, totalLen * 0.28f);
            float tMin = insetM / totalLen;
            float tMax = 1f - tMin;
            float clearLen = (tMax - tMin) * totalLen;
            if (clearLen < 0.25f) return;

            float wallStartY = storyIndex == 0 ? storyBaseY : (storyBaseY + beamHalfH + deckThick);
            float ceilingBottomY = storyBaseY + storyHeightM - beamHalfH;
            if (ceilingBottomY - wallStartY < 0.30f) return;

            int bayId = bayIdCounter++;
            bool hasWin = !hasDoor && windowCount > 0 && clearLen >= 1.60f;
            bool hasOpening = hasDoor || hasWin;
            float openSpan = hasDoor
                ? HousePlanGraph.Clamp(doorWidthM > 0.2f ? doorWidthM : 1.40f, 1.20f, MathF.Max(1.20f, clearLen - 0.36f))
                : 1.24f;
            bool hasJambs = clearLen - openSpan >= 0.30f;
            float openT0 = hasJambs ? (0.5f - (openSpan * 0.5f) / totalLen) : tMin;
            float openT1 = hasJambs ? (0.5f + (openSpan * 0.5f) / totalLen) : tMax;
            float openBotY = hasDoor ? wallStartY : (wallStartY + 0.85f);
            float openTopY = hasDoor
                ? MathF.Min(wallStartY + MinDoorClearHeightM, MathF.Max(wallStartY + 2.22f, ceilingBottomY - 0.18f))
                : MathF.Min(ceilingBottomY - 0.22f, wallStartY + 1.85f);

            if (hasOpening)
            {
                Vector2 mid = (pA + pB) * 0.5f;
                outOpenings.Add(new PlanOpeningEmit
                {
                    WallBayId = bayId,
                    StoryIndex = storyIndex,
                    BaseCenter = new Vector3(mid.X, openBotY, mid.Y),
                    Rotation = rot,
                    SpanM = (openT1 - openT0) * totalLen,
                    IsWindow = hasWin
                });

                float lintelT0 = MathF.Max(tMin, openT0 - 0.22f / totalLen);
                float lintelT1 = MathF.Min(tMax, openT1 + 0.22f / totalLen);
                float lintelLen = MathF.Max(0.40f, (lintelT1 - lintelT0) * totalLen);
                float lintelTopY = MathF.Min(ceilingBottomY, openTopY + CourseHeightM * 0.80f);
                float lintelHalfH = MathF.Max(0.08f, (lintelTopY - openTopY) * 0.5f);
                Vector2 lMid = Vector2.Lerp(pA, pB, 0.5f * (lintelT0 + lintelT1));
                outElements.Add(new PlanElementEmit
                {
                    Kind = PlanElementKind.FloorBeam,
                    Stage = PlanBuildStage.Stage2_Walls,
                    StoryIndex = storyIndex,
                    WallBayId = bayId,
                    Position = new Vector3(lMid.X, openTopY + lintelHalfH, lMid.Y),
                    Rotation = rot,
                    LengthM = lintelLen,
                    DiameterM = lintelHalfH * 2f,
                    HalfExtents = new Vector3(WallThicknessM * 0.5f, lintelLen * 0.5f, lintelHalfH),
                    IsGrounded = false,
                    IsBuiltLocked = isLocked
                });
            }

            float lintelBandTopY = hasOpening ? MathF.Min(ceilingBottomY, openTopY + CourseHeightM * 0.80f) : openTopY;
            PlanElementKind wallKind = steel ? PlanElementKind.MasonryWallBlock : PlanElementKind.MasonryWallBlock;

            int courseIdx = 0;
            float curY = wallStartY;
            while (curY < ceilingBottomY - 0.01f)
            {
                float nextY = MathF.Min(ceilingBottomY, curY + CourseHeightM);
                if (ceilingBottomY - nextY > 0f && ceilingBottomY - nextY < 0.08f) nextY = ceilingBottomY;
                float cH = nextY - curY;
                float cMidY = curY + cH * 0.5f;

                bool inOpeningBand = hasOpening && nextY > openBotY + 0.005f && curY < lintelBandTopY - 0.005f;
                if (!inOpeningBand)
                {
                    EmitLegacyWallSubSpan(pA, pB, tMin, tMax, cMidY, cH, courseIdx, storyIndex, bayId, isLocked, wallKind, rot, outElements);
                }
                else
                {
                    if (openT0 - tMin >= 0.04f)
                        EmitLegacyWallSubSpan(pA, pB, tMin, openT0, cMidY, cH, courseIdx, storyIndex, bayId, isLocked, wallKind, rot, outElements);
                    if (tMax - openT1 >= 0.04f)
                        EmitLegacyWallSubSpan(pA, pB, openT1, tMax, cMidY, cH, courseIdx, storyIndex, bayId, isLocked, wallKind, rot, outElements);
                }

                curY = nextY;
                courseIdx++;
            }
        }

        private static void EmitLegacyWallSubSpan(
            Vector2 pA,
            Vector2 pB,
            float u0,
            float u1,
            float centerY,
            float heightM,
            int courseIdx,
            int storyIndex,
            int bayId,
            bool isLocked,
            PlanElementKind kind,
            Quaternion rot,
            List<PlanElementEmit> outElements)
        {
            float spanLen = Vector2.Distance(pA, pB) * (u1 - u0);
            if (spanLen < 0.12f) return;
            Span<float> cuts = stackalloc float[MaxWallSegPerRow + 1];
            int segs = FillRunningBondCuts(spanLen, courseIdx, MaxBrickBlockLengthM, cuts, MaxWallSegPerRow);
            for (int s = 0; s < segs; s++)
            {
                float tA = u0 + (u1 - u0) * (cuts[s] / spanLen);
                float tB = u0 + (u1 - u0) * (cuts[s + 1] / spanLen);
                float segLen = cuts[s + 1] - cuts[s];
                if (segLen < 0.08f) continue;
                Vector2 mid = Vector2.Lerp(pA, pB, 0.5f * (tA + tB));
                outElements.Add(new PlanElementEmit
                {
                    Kind = kind,
                    Stage = PlanBuildStage.Stage2_Walls,
                    StoryIndex = storyIndex,
                    WallBayId = bayId,
                    Position = new Vector3(mid.X, centerY, mid.Y),
                    Rotation = rot,
                    LengthM = segLen,
                    DiameterM = heightM,
                    HalfExtents = new Vector3(WallThicknessM * 0.5f, segLen * 0.5f, heightM * 0.5f),
                    IsGrounded = false,
                    IsBuiltLocked = isLocked
                });
            }
        }

        private static void EmitSegmentedGirderBeam(
            Vector2 pA,
            Vector2 pB,
            float y,
            int storyIndex,
            bool isLocked,
            float beamDiam,
            float beamHalfW,
            List<PlanElementEmit> outElements)
        {
            Vector2 delta = pB - pA;
            float totalLen = delta.Length();
            if (totalLen < 0.30f) return;

            Vector3 dir3 = new Vector3(delta.X / totalLen, 0f, delta.Y / totalLen);
            Vector3 normal = Vector3.Normalize(Vector3.Cross(dir3, Vector3.UnitY));
            Quaternion rot = CreateBasisRotation(normal, dir3, Vector3.UnitY);

            int segs = totalLen > MaxConcreteSpanSegM ? System.Math.Max(2, (int)MathF.Ceiling(totalLen / MaxConcreteSpanSegM)) : 1;
            float segLen = totalLen / segs;
            for (int s = 0; s < segs; s++)
            {
                Vector2 mid = Vector2.Lerp(pA, pB, (s + 0.5f) / segs);
                outElements.Add(new PlanElementEmit
                {
                    Kind = PlanElementKind.FloorBeam,
                    Stage = PlanBuildStage.Stage3_BeamsAndFloor,
                    StoryIndex = storyIndex,
                    WallBayId = 0,
                    Position = new Vector3(mid.X, y, mid.Y),
                    Rotation = rot,
                    LengthM = segLen,
                    DiameterM = beamDiam,
                    HalfExtents = new Vector3(beamHalfW, segLen * 0.5f, beamDiam * 0.5f),
                    IsGrounded = false,
                    IsBuiltLocked = isLocked
                });
            }
        }

        private static void EmitLegacyInteriorFloorAndRoof(
            HousePlanGraph graph,
            Vector2 fAxis,
            Vector2 rAxis,
            float beamDiam,
            bool steel,
            List<PlanElementEmit> outElements,
            List<PlanCoverageZoneSpec> outCoverageZones)
        {
            float minF = float.MaxValue, maxF = float.MinValue;
            float minR = float.MaxValue, maxR = float.MinValue;
            for (int i = 0; i < graph.Vertices.Count; i++)
            {
                Vector2 dv = graph.Vertices[i].Position - graph.CentroidXZ;
                float pf = Vector2.Dot(dv, fAxis);
                float pr = Vector2.Dot(dv, rAxis);
                if (pf < minF) minF = pf;
                if (pf > maxF) maxF = pf;
                if (pr < minR) minR = pr;
                if (pr > maxR) maxR = pr;
            }

            float eaveY = graph.BaseGroundY + graph.StoryCount * graph.StoryHeightM;
            Quaternion qFlat = CreateLookRotation(new Vector3(rAxis.X, 0f, rAxis.Y), Vector3.UnitY);
            var clippedSegs = AcquireClippedSegs();
            clippedSegs.Clear();

            for (int s = 1; s < graph.StoryCount; s++)
            {
                float deckY = graph.BaseGroundY + s * graph.StoryHeightM;
                int joistCount = System.Math.Max(1, (int)MathF.Floor((maxF - minF) / 3.20f));
                float stepF = (maxF - minF) / (joistCount + 1);
                for (int j = 1; j <= joistCount; j++)
                {
                    float pf = minF + j * stepF;
                    ClipLineInsidePolygonAnalytical(graph, graph.CentroidXZ + fAxis * pf, rAxis, clippedSegs);
                    for (int k = 0; k < clippedSegs.Count; k++)
                    {
                        EmitSegmentedGirderBeam(clippedSegs[k].A, clippedSegs[k].B, deckY, s - 1, false, beamDiam, beamDiam * 0.5f, outElements);
                    }
                }

                float spanF = MathF.Max(0.5f, maxF - minF);
                float spanR = MathF.Max(0.5f, maxR - minR);
                outCoverageZones.Add(new PlanCoverageZoneSpec
                {
                    Stage = PlanBuildStage.Stage3_BeamsAndFloor,
                    ElementKind = PlanElementKind.FloorPlank,
                    Center = new Vector3(graph.CentroidXZ.X, deckY + 0.16f, graph.CentroidXZ.Y),
                    Rotation = qFlat,
                    HalfExtents = new Vector3(spanF * 0.45f, 0.25f, spanR * 0.45f)
                });
            }

            for (int i = 0; i < graph.RoofRidgeBeams.Count; i++)
            {
                PlanRoofRidgeBeam rb = graph.RoofRidgeBeams[i];
                Vector3 d = rb.End - rb.Start;
                float len = d.Length();
                if (len < 0.25f) continue;
                outElements.Add(new PlanElementEmit
                {
                    Kind = PlanElementKind.RidgeOrTieBeam,
                    Stage = PlanBuildStage.Stage4_RaftersAndRoof,
                    StoryIndex = graph.StoryCount,
                    WallBayId = 0,
                    Position = (rb.Start + rb.End) * 0.5f,
                    Rotation = CreateFromToUp(d / len),
                    LengthM = len,
                    DiameterM = CanonicalCarpentrySpec.RidgeBeamDiameterM,
                    HalfExtents = new Vector3(0.14f, len * 0.5f, 0.14f),
                    IsGrounded = false,
                    IsBuiltLocked = false
                });
            }

            for (int i = 0; i < graph.RoofRafters.Count; i++)
            {
                PlanRafterSpec rf = graph.RoofRafters[i];
                Vector3 d = rf.RidgePos - rf.EavePos;
                float len = d.Length();
                if (len < 0.25f) continue;
                outElements.Add(new PlanElementEmit
                {
                    Kind = PlanElementKind.Rafter,
                    Stage = PlanBuildStage.Stage4_RaftersAndRoof,
                    StoryIndex = graph.StoryCount,
                    WallBayId = 0,
                    Position = (rf.EavePos + rf.RidgePos) * 0.5f,
                    Rotation = CreateFromToUp(d / len),
                    LengthM = len,
                    DiameterM = DefaultRafterDiameterM,
                    HalfExtents = new Vector3(0.09f, len * 0.5f, 0.09f),
                    IsGrounded = false,
                    IsBuiltLocked = false
                });
            }

            if (graph.RoofFaces.Count > 0)
            {
                for (int f = 0; f < graph.RoofFaces.Count; f++)
                {
                    PlanRoofFace face = graph.RoofFaces[f];
                    if (face.IsGableWallFace) continue;
                    Vector3 eaveMid = (face.EaveA + face.EaveB) * 0.5f;
                    Vector3 ridgeMid = (face.RidgeA + face.RidgeB) * 0.5f;
                    float slopeLen = Vector3.Distance(eaveMid, ridgeMid);
                    float eaveLen = Vector3.Distance(face.EaveA, face.EaveB);
                    if (slopeLen < 0.35f || eaveLen < 0.35f) continue;

                    Quaternion qFace = CreateLookRotation(Vector3.Normalize(face.EaveB - face.EaveA), face.SlopeNormal);
                    Vector3 faceCenter = (face.EaveA + face.EaveB + face.RidgeA + face.RidgeB) * 0.25f + face.SlopeNormal * 0.13f;
                    outCoverageZones.Add(new PlanCoverageZoneSpec
                    {
                        Stage = PlanBuildStage.Stage4_RaftersAndRoof,
                        ElementKind = PlanElementKind.RoofSheathing,
                        Center = faceCenter,
                        Rotation = qFace,
                        HalfExtents = new Vector3(slopeLen * 0.48f, 0.25f, eaveLen * 0.48f)
                    });
                }
            }
            else if (graph.RoofStyle == RoofStylePreset.FlatTerrace || steel)
            {
                float spanF = MathF.Max(0.5f, maxF - minF);
                float spanR = MathF.Max(0.5f, maxR - minR);
                outCoverageZones.Add(new PlanCoverageZoneSpec
                {
                    Stage = PlanBuildStage.Stage4_RaftersAndRoof,
                    ElementKind = PlanElementKind.RoofSheathing,
                    Center = new Vector3(graph.CentroidXZ.X, eaveY + 0.16f, graph.CentroidXZ.Y),
                    Rotation = qFlat,
                    HalfExtents = new Vector3(spanF * 0.45f, 0.25f, spanR * 0.45f)
                });
            }
        }

        // ==================== PAYLASILAN 0-GC YARDIMCILARI ====================

        private int GetPostDagForStory(int postIdx, int story, int postCount)
        {
            if ((uint)postIdx >= (uint)postCount) return -1;
            if ((uint)story < ModularBuildingPlanGraph.MaxStories)
            {
                int slot = story * postCount + postIdx;
                if ((uint)slot < (uint)_postStoryDagIds.Length && _postStoryDagIds[slot] >= 0)
                {
                    return _postStoryDagIds[slot];
                }
            }
            return _postDagIds[postIdx];
        }

        private void PopulateVertPostDagForStory(ModularBuildingPlanGraph graph, int story, int postCount)
        {
            Array.Fill(_vertPostDag, -1, 0, VerticesPerStory);
            float cellM = ModularBuildingPlanGraph.HalfModuleM;
            for (int i = 0; i < postCount; i++)
            {
                ref readonly SynthesizedColumnSpec post = ref _synthCols[i];
                int vx = post.Vx >= 0 ? post.Vx : (int)MathF.Round(post.LocalXZ.X / cellM - graph.GridOriginX);
                int vz = post.Vz >= 0 ? post.Vz : (int)MathF.Round(post.LocalXZ.Y / cellM - graph.GridOriginZ);
                if ((uint)vx < VertexDim && (uint)vz < VertexDim)
                {
                    if ((uint)story < ModularBuildingPlanGraph.MaxStories)
                    {
                        int slot = story * postCount + i;
                        if ((uint)slot < (uint)_postStoryDagIds.Length && _postStoryDagIds[slot] >= 0)
                        {
                            _vertPostDag[vz * VertexDim + vx] = _postStoryDagIds[slot];
                        }
                    }
                }
            }
        }

        private int FindAnyNearestGroundPostDag(ModularBuildingPlanGraph graph, Vector2 localXZ)
        {
            float cellM = ModularBuildingPlanGraph.HalfModuleM;
            int bestDag = -1;
            float bestSq = float.MaxValue;
            for (int vz = 0; vz < VertexDim; vz++)
            {
                for (int vx = 0; vx < VertexDim; vx++)
                {
                    int dag = _vertPostDag[vz * VertexDim + vx];
                    if (dag < 0) continue;
                    Vector2 p = new Vector2((vx + graph.GridOriginX) * cellM, (vz + graph.GridOriginZ) * cellM);
                    float dSq = Vector2.DistanceSquared(localXZ, p);
                    if (dSq < bestSq)
                    {
                        bestSq = dSq;
                        bestDag = dag;
                    }
                }
            }
            if (bestDag >= 0) return bestDag;
            return _postDagIds.Length > 0 ? _postDagIds[0] : -1;
        }

        private static int AppendVirtualDagNode(
            List<StructuredPlanEmit> outDagEmits,
            DagLayer layer,
            PlanElementKind elementKind,
            DagRequiredTool primaryTool,
            int storyIndex,
            int wallBayId,
            int courseIndex,
            Vector3 worldPosition,
            float targetLengthM,
            float plannedEmbedDepthM,
            bool needsPostGrooveOrMortise)
        {
            int nodeId = outDagEmits.Count;
            outDagEmits.Add(new StructuredPlanEmit
            {
                NodeId = nodeId,
                BlueprintNodeIndex = -1,
                SpecId = 0u,
                Layer = layer,
                ElementKind = elementKind,
                PrimaryTool = primaryTool,
                StoryIndex = storyIndex,
                WallBayId = wallBayId,
                CourseIndex = courseIndex,
                WorldPosition = worldPosition,
                TargetLengthM = targetLengthM,
                PlannedEmbedDepthM = plannedEmbedDepthM,
                NeedsPostGrooveOrMortise = needsPostGrooveOrMortise
            });
            return nodeId;
        }

        private static int AppendPhysicalElementAndDag(
            List<PlanElementEmit> outElements,
            List<StructuredPlanEmit> outDagEmits,
            in PlanElementEmit element,
            DagLayer layer,
            DagRequiredTool primaryTool,
            int courseIndex,
            float plannedEmbedDepthM,
            bool needsPostGrooveOrMortise,
            float targetLengthOverrideM = -1f)
        {
            int bpIdx = outElements.Count;
            outElements.Add(element);

            int nodeId = outDagEmits.Count;
            outDagEmits.Add(new StructuredPlanEmit
            {
                NodeId = nodeId,
                BlueprintNodeIndex = bpIdx,
                SpecId = (uint)(bpIdx + 1),
                Layer = layer,
                ElementKind = element.Kind,
                PrimaryTool = primaryTool,
                StoryIndex = element.StoryIndex,
                WallBayId = element.WallBayId,
                CourseIndex = courseIndex,
                WorldPosition = element.Position,
                TargetLengthM = targetLengthOverrideM > 0f ? targetLengthOverrideM : element.LengthM,
                PlannedEmbedDepthM = plannedEmbedDepthM,
                NeedsPostGrooveOrMortise = needsPostGrooveOrMortise
            });
            return nodeId;
        }

        private static void AddUniqueDagId(int[] buf, ref int count, int dagId)
        {
            if (dagId < 0 || count >= buf.Length) return;
            for (int i = 0; i < count; i++)
            {
                if (buf[i] == dagId) return;
            }
            buf[count++] = dagId;
        }

        private void EmitMonolithicRaftFoundationSlabs(
            ModularBuildingPlanGraph graph,
            float cellM,
            float colHalfW,
            Quaternion qYaw,
            List<PlanElementEmit> outElements,
            List<PlannerMacroVolume> outMacroVolumes,
            List<StructuredPlanEmit> outDagEmits,
            List<DagEdgePair> outDagEdges)
        {
            Array.Clear(_slabMergeVisited, 0, CellsPerStory);
            float slabHalfH = FoundationSlabThicknessM * 0.5f;
            // 5N1K Hata #7: Radye plak -1.60m .. -1.10m (0.50m), cevre temel perdesi -1.10m .. -0.16m (0.94m),
            // ve subasman/1. kat zemin dosemesi -0.16m .. 0.00m (0.16m, tam ankrajli)!
            float raftBotY = graph.BaseGroundY - FoundationPitDepthM;
            float slabCenterY = raftBotY + slabHalfH;
            const float subFloorThickM = 0.16f;
            float stemNetH = MathF.Max(0.40f, FoundationStemWallHeightM - subFloorThickM);
            float stemWallCenterY = raftBotY + FoundationSlabThicknessM + stemNetH * 0.5f;
            float stemWallHalfThick = 0.175f; // 0.35m cevre temel perdesi
            Vector3 rightW = Vector3.Transform(Vector3.UnitX, qYaw);
            Vector3 fwdW = Vector3.Transform(Vector3.UnitZ, qYaw);
            Quaternion rotEdgeX = CreateBasisRotation(fwdW, rightW, Vector3.UnitY);
            Quaternion rotEdgeZ = CreateBasisRotation(-rightW, fwdW, Vector3.UnitY);
            Quaternion rebarRotX = CreateFromToUp(rightW);
            Quaternion rebarRotZ = CreateFromToUp(fwdW);

            bool IsRaftCell(int tx, int tz)
                => (uint)tx < GridDim && (uint)tz < GridDim &&
                   _slabMergeVisited[tz * GridDim + tx] == 0 &&
                   graph.IsCellOccupiedLocalIndex(0, tx, tz);
            bool SouthExt(int tx, int tz) => tz == 0 || !graph.IsCellOccupiedLocalIndex(0, tx, tz - 1);
            bool NorthExt(int tx, int tz) => tz + 1 >= GridDim || !graph.IsCellOccupiedLocalIndex(0, tx, tz + 1);
            bool WestExt(int tx, int tz) => tx == 0 || !graph.IsCellOccupiedLocalIndex(0, tx - 1, tz);
            bool EastExt(int tx, int tz) => tx + 1 >= GridDim || !graph.IsCellOccupiedLocalIndex(0, tx + 1, tz);

            for (int gz = 0; gz < GridDim; gz++)
            {
                for (int gx = 0; gx < GridDim; gx++)
                {
                    if (!IsRaftCell(gx, gz)) continue;

                    bool southExt = SouthExt(gx, gz);
                    bool westExt = WestExt(gx, gz);
                    int gx1 = gx;
                    while (gx1 + 1 < GridDim &&
                           (gx1 + 1 - gx) < MaxRaftMergedAxisCells &&
                           IsRaftCell(gx1 + 1, gz) &&
                           SouthExt(gx1 + 1, gz) == southExt)
                    {
                        gx1++;
                    }

                    bool eastExt = EastExt(gx1, gz);
                    int bestGz1 = -1;
                    bool row0NorthExt = NorthExt(gx, gz);
                    bool row0UniformNorth = true;
                    for (int tx = gx + 1; tx <= gx1; tx++)
                    {
                        if (NorthExt(tx, gz) != row0NorthExt) { row0UniformNorth = false; break; }
                    }
                    if (row0UniformNorth) bestGz1 = gz;

                    int scanGz = gz;
                    while (scanGz + 1 < GridDim && (scanGz + 1 - gz) < MaxRaftMergedAxisCells)
                    {
                        int nextGz = scanGz + 1;
                        if (WestExt(gx, nextGz) != westExt || EastExt(gx1, nextGz) != eastExt) break;
                        bool rowOk = true;
                        for (int tx = gx; tx <= gx1; tx++)
                        {
                            if (!IsRaftCell(tx, nextGz)) { rowOk = false; break; }
                        }
                        if (!rowOk) break;

                        scanGz = nextGz;
                        bool n0 = NorthExt(gx, scanGz);
                        bool uniformN = true;
                        for (int tx = gx + 1; tx <= gx1; tx++)
                        {
                            if (NorthExt(tx, scanGz) != n0) { uniformN = false; break; }
                        }
                        if (uniformN) bestGz1 = scanGz;
                    }

                    if (bestGz1 < 0)
                    {
                        while (gx1 > gx && NorthExt(gx1, gz) != row0NorthExt)
                            gx1--;
                        eastExt = EastExt(gx1, gz);
                        bestGz1 = gz;
                        scanGz = gz;
                        while (scanGz + 1 < GridDim && (scanGz + 1 - gz) < MaxRaftMergedAxisCells)
                        {
                            int nextGz = scanGz + 1;
                            if (WestExt(gx, nextGz) != westExt || EastExt(gx1, nextGz) != eastExt) break;
                            bool rowOk = true;
                            for (int tx = gx; tx <= gx1; tx++)
                            {
                                if (!IsRaftCell(tx, nextGz)) { rowOk = false; break; }
                            }
                            if (!rowOk) break;

                            scanGz = nextGz;
                            bool n0 = NorthExt(gx, scanGz);
                            bool uniformN = true;
                            for (int tx = gx + 1; tx <= gx1; tx++)
                            {
                                if (NorthExt(tx, scanGz) != n0) { uniformN = false; break; }
                            }
                            if (uniformN) bestGz1 = scanGz;
                        }
                    }

                    int gz1 = bestGz1;
                    bool northExt = NorthExt(gx, gz1);
                    for (int tz = gz; tz <= gz1; tz++)
                    {
                        for (int tx = gx; tx <= gx1; tx++)
                        {
                            _slabMergeVisited[tz * GridDim + tx] = 1;
                        }
                    }

                    float x0 = (gx + graph.GridOriginX) * cellM - (westExt ? colHalfW : 0f);
                    float x1 = (gx1 + 1 + graph.GridOriginX) * cellM + (eastExt ? colHalfW : 0f);
                    float z0 = (gz + graph.GridOriginZ) * cellM - (southExt ? colHalfW : 0f);
                    float z1 = (gz1 + 1 + graph.GridOriginZ) * cellM + (northExt ? colHalfW : 0f);
                    float cx = (x0 + x1) * 0.5f;
                    float cz = (z0 + z1) * 0.5f;
                    float slabW = x1 - x0;
                    float slabD = z1 - z0;

                    Vector3 slabPos = graph.LocalToWorld3D(new Vector3(cx, slabCenterY, cz));
                    Vector3 slabHe = new Vector3(slabW * 0.5f, slabHalfH, slabD * 0.5f);

                    int raftPitDag = AppendVirtualDagNode(
                        outDagEmits,
                        DagLayer.L0_FoundationPit,
                        PlanElementKind.ConcreteFoundationSlab,
                        DagRequiredTool.Shovel,
                        storyIndex: 0,
                        wallBayId: 0,
                        courseIndex: 0,
                        worldPosition: new Vector3(slabPos.X, graph.BaseGroundY, slabPos.Z),
                        targetLengthM: MathF.Max(slabW, slabD),
                        plannedEmbedDepthM: FoundationPitDepthM,
                        needsPostGrooveOrMortise: false);

                    int lastEdgeFormDag = -1;
                    for (int side = 0; side < 2; side++)
                    {
                        int nz = side == 0 ? gz - 1 : gz1 + 1;
                        int tx = gx;
                        while (tx <= gx1)
                        {
                            bool open = (uint)nz >= GridDim || !graph.IsCellOccupiedLocalIndex(0, tx, nz);
                            if (!open) { tx++; continue; }
                            int runA = tx;
                            while (tx + 1 <= gx1 && ((uint)nz >= GridDim || !graph.IsCellOccupiedLocalIndex(0, tx + 1, nz)))
                                tx++;
                            int runB = tx;
                            tx++;

                            float rx0 = runA == gx ? x0 : (runA + graph.GridOriginX) * cellM;
                            float rx1 = runB == gx1 ? x1 : (runB + 1 + graph.GridOriginX) * cellM;
                            float totalEdgeLen = rx1 - rx0;
                            int fSegs = totalEdgeLen > MaxConcreteSpanSegM
                                ? System.Math.Max(2, (int)MathF.Ceiling(totalEdgeLen / MaxConcreteSpanSegM))
                                : 1;
                            float edgeLen = totalEdgeLen / fSegs;
                            float edgeZ = side == 0 ? (z0 - FormworkThicknessM * 0.5f) : (z1 + FormworkThicknessM * 0.5f);
                            Vector3 edgeHe = new Vector3(FormworkThicknessM * 0.5f, edgeLen * 0.5f, FoundationSlabThicknessM * 0.5f);

                            for (int fs = 0; fs < fSegs; fs++)
                            {
                                float edgeMidX = rx0 + (fs + 0.5f) * edgeLen;
                                Vector3 edgePos = graph.LocalToWorld3D(new Vector3(edgeMidX, slabCenterY, edgeZ));

                                int edgeFormDag = AppendPhysicalElementAndDag(
                                    outElements,
                                    outDagEmits,
                                    new PlanElementEmit
                                    {
                                        Kind = PlanElementKind.FormworkPanel,
                                        Stage = PlanBuildStage.Stage1_Posts,
                                        StoryIndex = 0,
                                        WallBayId = 0,
                                        Position = edgePos,
                                        Rotation = rotEdgeX,
                                        LengthM = edgeLen,
                                        DiameterM = FoundationSlabThicknessM,
                                        HalfExtents = edgeHe,
                                        IsGrounded = true,
                                        IsBuiltLocked = false
                                    },
                                    DagLayer.L1_Post,
                                    DagRequiredTool.FormworkAndProps,
                                    courseIndex: side,
                                    plannedEmbedDepthM: 0f,
                                    needsPostGrooveOrMortise: false);

                                outMacroVolumes.Add(new PlannerMacroVolume
                                {
                                    Position = edgePos,
                                    Rotation = rotEdgeX,
                                    HalfExtents = edgeHe,
                                    Kind = PlanElementKind.FormworkPanel,
                                    Stage = PlanBuildStage.Stage1_Posts,
                                    StoryIndex = 0,
                                    IsCylinder = false
                                });

                                AddDagEdge(outDagEdges, raftPitDag, edgeFormDag);
                                lastEdgeFormDag = edgeFormDag;
                                LastEmittedFormworkCount++;
                            }
                        }
                    }

                    for (int side = 2; side < 4; side++)
                    {
                        int nx = side == 2 ? gx - 1 : gx1 + 1;
                        int tz = gz;
                        while (tz <= gz1)
                        {
                            bool open = (uint)nx >= GridDim || !graph.IsCellOccupiedLocalIndex(0, nx, tz);
                            if (!open) { tz++; continue; }
                            int runA = tz;
                            while (tz + 1 <= gz1 && ((uint)nx >= GridDim || !graph.IsCellOccupiedLocalIndex(0, nx, tz + 1)))
                                tz++;
                            int runB = tz;
                            tz++;

                            float rz0 = runA == gz ? z0 : (runA + graph.GridOriginZ) * cellM;
                            float rz1 = runB == gz1 ? z1 : (runB + 1 + graph.GridOriginZ) * cellM;
                            float totalEdgeLen = rz1 - rz0;
                            int fSegs = totalEdgeLen > MaxConcreteSpanSegM
                                ? System.Math.Max(2, (int)MathF.Ceiling(totalEdgeLen / MaxConcreteSpanSegM))
                                : 1;
                            float edgeLen = totalEdgeLen / fSegs;
                            float edgeX = side == 2 ? (x0 - FormworkThicknessM * 0.5f) : (x1 + FormworkThicknessM * 0.5f);
                            Vector3 edgeHe = new Vector3(FormworkThicknessM * 0.5f, edgeLen * 0.5f, FoundationSlabThicknessM * 0.5f);

                            for (int fs = 0; fs < fSegs; fs++)
                            {
                                float edgeMidZ = rz0 + (fs + 0.5f) * edgeLen;
                                Vector3 edgePos = graph.LocalToWorld3D(new Vector3(edgeX, slabCenterY, edgeMidZ));

                                int edgeFormDag = AppendPhysicalElementAndDag(
                                    outElements,
                                    outDagEmits,
                                    new PlanElementEmit
                                    {
                                        Kind = PlanElementKind.FormworkPanel,
                                        Stage = PlanBuildStage.Stage1_Posts,
                                        StoryIndex = 0,
                                        WallBayId = 0,
                                        Position = edgePos,
                                        Rotation = rotEdgeZ,
                                        LengthM = edgeLen,
                                        DiameterM = FoundationSlabThicknessM,
                                        HalfExtents = edgeHe,
                                        IsGrounded = true,
                                        IsBuiltLocked = false
                                    },
                                    DagLayer.L1_Post,
                                    DagRequiredTool.FormworkAndProps,
                                    courseIndex: side,
                                    plannedEmbedDepthM: 0f,
                                    needsPostGrooveOrMortise: false);

                                outMacroVolumes.Add(new PlannerMacroVolume
                                {
                                    Position = edgePos,
                                    Rotation = rotEdgeZ,
                                    HalfExtents = edgeHe,
                                    Kind = PlanElementKind.FormworkPanel,
                                    Stage = PlanBuildStage.Stage1_Posts,
                                    StoryIndex = 0,
                                    IsCylinder = false
                                });

                                AddDagEdge(outDagEdges, raftPitDag, edgeFormDag);
                                lastEdgeFormDag = edgeFormDag;
                                LastEmittedFormworkCount++;
                            }
                        }
                    }

                    float totalRebarLenX = MathF.Max(0.24f, slabW - 0.12f);
                    float totalRebarLenZ = MathF.Max(0.24f, slabD - 0.12f);
                    int rxSegs = totalRebarLenX > MaxConcreteSpanSegM
                        ? System.Math.Max(2, (int)MathF.Ceiling(totalRebarLenX / MaxConcreteSpanSegM))
                        : 1;
                    int rzSegs = totalRebarLenZ > MaxConcreteSpanSegM
                        ? System.Math.Max(2, (int)MathF.Ceiling(totalRebarLenZ / MaxConcreteSpanSegM))
                        : 1;
                    float rebarLenX = totalRebarLenX / rxSegs;
                    float rebarLenZ = totalRebarLenZ / rzSegs;
                    Vector3 rebarHeX = new Vector3(0.04f, rebarLenX * 0.5f, 0.04f);
                    Vector3 rebarHeZ = new Vector3(0.04f, rebarLenZ * 0.5f, 0.04f);

                    int lastRebarX = -1;
                    for (int rs = 0; rs < rxSegs; rs++)
                    {
                        float offX = -0.5f * totalRebarLenX + (rs + 0.5f) * rebarLenX;
                        Vector3 rPosX = slabPos + rightW * offX + Vector3.UnitY * 0.02f;
                        int rebarX = AppendPhysicalElementAndDag(
                            outElements,
                            outDagEmits,
                            new PlanElementEmit
                            {
                                Kind = PlanElementKind.RebarCage,
                                Stage = PlanBuildStage.Stage1_Posts,
                                StoryIndex = 0,
                                WallBayId = 0,
                                Position = rPosX,
                                Rotation = rebarRotX,
                                LengthM = rebarLenX,
                                DiameterM = 0.08f,
                                HalfExtents = rebarHeX,
                                IsGrounded = true,
                                IsBuiltLocked = false
                            },
                            DagLayer.L1_Post,
                            DagRequiredTool.RebarBundle,
                            courseIndex: 0,
                            plannedEmbedDepthM: 0f,
                            needsPostGrooveOrMortise: false);

                        outMacroVolumes.Add(new PlannerMacroVolume
                        {
                            Position = rPosX,
                            Rotation = rebarRotX,
                            HalfExtents = rebarHeX,
                            Kind = PlanElementKind.RebarCage,
                            Stage = PlanBuildStage.Stage1_Posts,
                            StoryIndex = 0,
                            IsCylinder = true
                        });

                        AddDagEdge(outDagEdges, raftPitDag, rebarX);
                        if (lastEdgeFormDag >= 0) AddDagEdge(outDagEdges, lastEdgeFormDag, rebarX);
                        lastRebarX = rebarX;
                    }

                    int lastRebarZ = -1;
                    for (int rs = 0; rs < rzSegs; rs++)
                    {
                        float offZ = -0.5f * totalRebarLenZ + (rs + 0.5f) * rebarLenZ;
                        Vector3 rPosZ = slabPos + fwdW * offZ - Vector3.UnitY * 0.02f;
                        int rebarZ = AppendPhysicalElementAndDag(
                            outElements,
                            outDagEmits,
                            new PlanElementEmit
                            {
                                Kind = PlanElementKind.RebarCage,
                                Stage = PlanBuildStage.Stage1_Posts,
                                StoryIndex = 0,
                                WallBayId = 0,
                                Position = rPosZ,
                                Rotation = rebarRotZ,
                                LengthM = rebarLenZ,
                                DiameterM = 0.08f,
                                HalfExtents = rebarHeZ,
                                IsGrounded = true,
                                IsBuiltLocked = false
                            },
                            DagLayer.L1_Post,
                            DagRequiredTool.RebarBundle,
                            courseIndex: 1,
                            plannedEmbedDepthM: 0f,
                            needsPostGrooveOrMortise: false);

                        outMacroVolumes.Add(new PlannerMacroVolume
                        {
                            Position = rPosZ,
                            Rotation = rebarRotZ,
                            HalfExtents = rebarHeZ,
                            Kind = PlanElementKind.RebarCage,
                            Stage = PlanBuildStage.Stage1_Posts,
                            StoryIndex = 0,
                            IsCylinder = true
                        });

                        AddDagEdge(outDagEdges, raftPitDag, rebarZ);
                        if (lastEdgeFormDag >= 0) AddDagEdge(outDagEdges, lastEdgeFormDag, rebarZ);
                        lastRebarZ = rebarZ;
                    }

                    // 5N1K Hata #7: Dis kenarlar boyunca 1.10m yuksekliginde betonarme cevre temel perdesi (-1.10m .. 0.00m)
                    bool emittedSumpStep = false;
                    for (int sSide = 0; sSide < 4; sSide++)
                    {
                        bool isExt = sSide switch
                        {
                            0 => southExt,
                            1 => northExt,
                            2 => westExt,
                            _ => eastExt
                        };
                        if (!isExt) continue;
                        float wallLen = sSide < 2 ? slabW : slabD;
                        Vector3 localWallPos = sSide switch
                        {
                            0 => new Vector3(cx, stemWallCenterY, z0 + stemWallHalfThick),
                            1 => new Vector3(cx, stemWallCenterY, z1 - stemWallHalfThick),
                            2 => new Vector3(x0 + stemWallHalfThick, stemWallCenterY, cz),
                            _ => new Vector3(x1 - stemWallHalfThick, stemWallCenterY, cz)
                        };
                        Vector3 wallHe = sSide < 2
                            ? new Vector3(wallLen * 0.5f, stemNetH * 0.5f, stemWallHalfThick)
                            : new Vector3(stemWallHalfThick, stemNetH * 0.5f, wallLen * 0.5f);
                        Vector3 wallPos = graph.LocalToWorld3D(localWallPos);
                        int stemDag = AppendPhysicalElementAndDag(
                            outElements,
                            outDagEmits,
                            new PlanElementEmit
                            {
                                Kind = PlanElementKind.ConcreteFoundationSlab,
                                Stage = PlanBuildStage.Stage1_Posts,
                                StoryIndex = 0,
                                WallBayId = 0,
                                Position = wallPos,
                                Rotation = qYaw,
                                LengthM = wallLen,
                                DiameterM = stemWallHalfThick * 2f,
                                HalfExtents = wallHe,
                                IsGrounded = true,
                                IsBuiltLocked = false
                            },
                            DagLayer.L1_Post,
                            DagRequiredTool.ConcretePourBucket,
                            courseIndex: sSide,
                            plannedEmbedDepthM: stemNetH,
                            needsPostGrooveOrMortise: false);
                        AddDagEdge(outDagEdges, raftPitDag, stemDag);

                        // Softlock onleme: Temel cukuru icine dusulurse stamina 0'da bile 2 adimda cikis icin 0.55m bakim basamagi
                        if (!emittedSumpStep && sSide == 0)
                        {
                            emittedSumpStep = true;
                            Vector3 stepPos = graph.LocalToWorld3D(new Vector3(cx, raftBotY + FoundationSlabThicknessM + 0.275f, z0 + stemWallHalfThick * 2f + 0.25f));
                            AppendPhysicalElementAndDag(
                                outElements,
                                outDagEmits,
                                new PlanElementEmit
                                {
                                    Kind = PlanElementKind.ConcreteFoundationSlab,
                                    Stage = PlanBuildStage.Stage1_Posts,
                                    StoryIndex = 0,
                                    WallBayId = 0,
                                    Position = stepPos,
                                    Rotation = qYaw,
                                    LengthM = 0.90f,
                                    DiameterM = 0.50f,
                                    HalfExtents = new Vector3(0.45f, 0.275f, 0.25f),
                                    IsGrounded = true,
                                    IsBuiltLocked = false
                                },
                                DagLayer.L1_Post,
                                DagRequiredTool.ConcretePourBucket,
                                courseIndex: 9,
                                plannedEmbedDepthM: 0.55f,
                                needsPostGrooveOrMortise: false);
                        }
                    }

                    // Subasman / 1. kat zemin betonarme dosemesi (-0.16m .. 0.00m): ic duvar ve kolonlar bosluga degil tam bu dosemeye oturur!
                    Vector3 subFloorPos = graph.LocalToWorld3D(new Vector3(cx, graph.BaseGroundY - subFloorThickM * 0.5f, cz));
                    Vector3 subFloorHe = new Vector3(slabW * 0.5f, subFloorThickM * 0.5f, slabD * 0.5f);
                    int subFloorDag = AppendPhysicalElementAndDag(
                        outElements,
                        outDagEmits,
                        new PlanElementEmit
                        {
                            Kind = PlanElementKind.ConcreteFoundationSlab,
                            Stage = PlanBuildStage.Stage1_Posts,
                            StoryIndex = 0,
                            WallBayId = 0,
                            Position = subFloorPos,
                            Rotation = qYaw,
                            LengthM = slabW,
                            DiameterM = slabD,
                            HalfExtents = subFloorHe,
                            IsGrounded = true,
                            IsBuiltLocked = false
                        },
                        DagLayer.L1_Post,
                        DagRequiredTool.ConcretePourBucket,
                        courseIndex: 10,
                        plannedEmbedDepthM: subFloorThickM,
                        needsPostGrooveOrMortise: false);
                    AddDagEdge(outDagEdges, raftPitDag, subFloorDag);

                    int raftSlabDag = AppendPhysicalElementAndDag(
                        outElements,
                        outDagEmits,
                        new PlanElementEmit
                        {
                            Kind = PlanElementKind.ConcreteFoundationSlab,
                            Stage = PlanBuildStage.Stage1_Posts,
                            StoryIndex = 0,
                            WallBayId = 0,
                            Position = slabPos,
                            Rotation = qYaw,
                            LengthM = slabW,
                            DiameterM = slabD,
                            HalfExtents = slabHe,
                            IsGrounded = true,
                            IsBuiltLocked = false
                        },
                        DagLayer.L1_Post,
                        DagRequiredTool.ConcretePourBucket,
                        courseIndex: 0,
                        plannedEmbedDepthM: FoundationPitDepthM,
                        needsPostGrooveOrMortise: false);

                    outMacroVolumes.Add(new PlannerMacroVolume
                    {
                        Position = slabPos,
                        Rotation = qYaw,
                        HalfExtents = slabHe,
                        Kind = PlanElementKind.ConcreteFoundationSlab,
                        Stage = PlanBuildStage.Stage1_Posts,
                        StoryIndex = 0,
                        IsCylinder = false
                    });

                    AddDagEdge(outDagEdges, raftPitDag, raftSlabDag);
                    if (lastRebarX >= 0) AddDagEdge(outDagEdges, lastRebarX, raftSlabDag);
                    if (lastRebarZ >= 0) AddDagEdge(outDagEdges, lastRebarZ, raftSlabDag);
                    for (int tz = gz; tz <= gz1; tz++)
                    {
                        for (int tx = gx; tx <= gx1; tx++)
                        {
                            _foundationCellDag[tz * GridDim + tx] = raftSlabDag;
                        }
                    }
                }
            }
        }

        private void EmitMonolithicElevatedConcreteSlabs(
            ModularBuildingPlanGraph graph,
            int supportStory,
            int slabStoryIndex,
            PlanBuildStage slabStage,
            DagLayer rebarLayer,
            DagLayer slabLayer,
            DagRequiredTool slabTool,
            bool useTopStoryChamferLookup,
            int minGx,
            int maxGx,
            int minGz,
            int maxGz,
            float cellM,
            float slabY,
            float deckThick,
            Quaternion qYaw,
            List<PlanElementEmit> outElements,
            List<PlannerMacroVolume> outMacroVolumes,
            List<StructuredPlanEmit> outDagEmits,
            List<DagEdgePair> outDagEdges)
        {
            Vector3 rightW = Vector3.Transform(Vector3.UnitX, qYaw);
            Vector3 fwdW = Vector3.Transform(Vector3.UnitZ, qYaw);
            Quaternion rotEdgeX = CreateBasisRotation(fwdW, rightW, Vector3.UnitY);
            Quaternion rotEdgeZ = CreateBasisRotation(-rightW, fwdW, Vector3.UnitY);
            Quaternion rebarRotX = CreateFromToUp(rightW);
            Quaternion rebarRotZ = CreateFromToUp(fwdW);

            bool IsMergeableCell(int tx, int tz)
            {
                if (tx < minGx || tx > maxGx || tz < minGz || tz > maxGz) return false;
                int idx = tz * GridDim + tx;
                if (_slabMergeVisited[idx] != 0 || _floorCellMask[idx] == 0 || _stairCutMask[idx] != 0)
                    return false;
                CornerChamferMask ch = useTopStoryChamferLookup
                    ? graph.GetCellChamferLocalIndex(supportStory, tx, tz)
                    : _floorCellChamfer[idx];
                return ch == CornerChamferMask.None;
            }

            bool SouthExt(int tx, int tz) => tz == 0 || _floorCellMask[(tz - 1) * GridDim + tx] == 0;
            bool NorthExt(int tx, int tz) => tz + 1 >= GridDim || _floorCellMask[(tz + 1) * GridDim + tx] == 0;
            bool WestExt(int tx, int tz) => tx == 0 || _floorCellMask[tz * GridDim + (tx - 1)] == 0;
            bool EastExt(int tx, int tz) => tx + 1 >= GridDim || _floorCellMask[tz * GridDim + (tx + 1)] == 0;
            bool IsOpenCell(int nx, int nz)
                => (uint)nx >= GridDim || (uint)nz >= GridDim ||
                   _floorCellMask[nz * GridDim + nx] == 0 ||
                   _stairCutMask[nz * GridDim + nx] != 0;

            for (int gz = minGz; gz <= maxGz; gz++)
            {
                for (int gx = minGx; gx <= maxGx; gx++)
                {
                    if (!IsMergeableCell(gx, gz)) continue;

                    bool southExt = SouthExt(gx, gz);
                    bool westExt = WestExt(gx, gz);
                    int gx1 = gx;
                    while (gx1 + 1 <= maxGx &&
                           IsMergeableCell(gx1 + 1, gz) &&
                           SouthExt(gx1 + 1, gz) == southExt)
                    {
                        gx1++;
                    }

                    bool eastExt = EastExt(gx1, gz);
                    int bestGz1 = -1;
                    bool row0NorthExt = NorthExt(gx, gz);
                    bool row0UniformNorth = true;
                    for (int tx = gx + 1; tx <= gx1; tx++)
                    {
                        if (NorthExt(tx, gz) != row0NorthExt) { row0UniformNorth = false; break; }
                    }
                    if (row0UniformNorth) bestGz1 = gz;

                    int scanGz = gz;
                    while (scanGz + 1 <= maxGz)
                    {
                        int nextGz = scanGz + 1;
                        if ((gx1 - gx + 1) > MaxMergedSlabShortAxisCells &&
                            (nextGz - gz + 1) > MaxMergedSlabShortAxisCells)
                            break;
                        if (WestExt(gx, nextGz) != westExt || EastExt(gx1, nextGz) != eastExt)
                            break;
                        bool rowOk = true;
                        for (int tx = gx; tx <= gx1; tx++)
                        {
                            if (!IsMergeableCell(tx, nextGz)) { rowOk = false; break; }
                        }
                        if (!rowOk) break;

                        scanGz = nextGz;
                        bool n0 = NorthExt(gx, scanGz);
                        bool uniformN = true;
                        for (int tx = gx + 1; tx <= gx1; tx++)
                        {
                            if (NorthExt(tx, scanGz) != n0) { uniformN = false; break; }
                        }
                        if (uniformN) bestGz1 = scanGz;
                    }

                    if (bestGz1 < 0)
                    {
                        while (gx1 > gx && NorthExt(gx1, gz) != row0NorthExt)
                            gx1--;
                        eastExt = EastExt(gx1, gz);
                        bestGz1 = gz;
                        scanGz = gz;
                        while (scanGz + 1 <= maxGz)
                        {
                            int nextGz = scanGz + 1;
                            if ((gx1 - gx + 1) > MaxMergedSlabShortAxisCells &&
                                (nextGz - gz + 1) > MaxMergedSlabShortAxisCells)
                                break;
                            if (WestExt(gx, nextGz) != westExt || EastExt(gx1, nextGz) != eastExt)
                                break;
                            bool rowOk = true;
                            for (int tx = gx; tx <= gx1; tx++)
                            {
                                if (!IsMergeableCell(tx, nextGz)) { rowOk = false; break; }
                            }
                            if (!rowOk) break;

                            scanGz = nextGz;
                            bool n0 = NorthExt(gx, scanGz);
                            bool uniformN = true;
                            for (int tx = gx + 1; tx <= gx1; tx++)
                            {
                                if (NorthExt(tx, scanGz) != n0) { uniformN = false; break; }
                            }
                            if (uniformN) bestGz1 = scanGz;
                        }
                    }

                    int gz1 = bestGz1;
                    bool northExt = NorthExt(gx, gz1);
                    for (int tz = gz; tz <= gz1; tz++)
                    {
                        for (int tx = gx; tx <= gx1; tx++)
                        {
                            _slabMergeVisited[tz * GridDim + tx] = 1;
                        }
                    }

                    // Ic konstruksiyon derzlerinde 0.000m sifir bosluk; dis cevrede kolon dis yuzune (+ColumnHalfWidthM) sifir oturus!
                    float x0 = (gx + graph.GridOriginX) * cellM - (westExt ? ColumnHalfWidthM : 0f);
                    float x1 = (gx1 + 1 + graph.GridOriginX) * cellM + (eastExt ? ColumnHalfWidthM : 0f);
                    float z0 = (gz + graph.GridOriginZ) * cellM - (southExt ? ColumnHalfWidthM : 0f);
                    float z1 = (gz1 + 1 + graph.GridOriginZ) * cellM + (northExt ? ColumnHalfWidthM : 0f);
                    float panelW = x1 - x0;
                    float panelDepth = z1 - z0;
                    if (panelW < 0.20f || panelDepth < 0.20f) continue;

                    float centerX = (x0 + x1) * 0.5f;
                    float zMid = (z0 + z1) * 0.5f;
                    Vector3 worldPos = graph.LocalToWorld3D(new Vector3(centerX, slabY, zMid));
                    Vector3 halfExt = new Vector3(panelW * 0.5f, deckThick * 0.5f, panelDepth * 0.5f);

                    int beamParentCount = 0;
                    for (int tz = gz; tz <= gz1; tz++)
                    {
                        for (int vx = gx; vx <= gx1 + 1; vx++)
                        {
                            if ((uint)vx < VertexDim)
                                AddUniqueDagId(_slabBeamParentsScratch, ref beamParentCount, _vertBeamDag[tz * VertexDim + vx]);
                        }
                    }
                    for (int vz = gz; vz <= gz1 + 1; vz++)
                    {
                        if ((uint)vz >= VertexDim) continue;
                        for (int tx = gx; tx <= gx1; tx++)
                        {
                            AddUniqueDagId(_slabBeamParentsScratch, ref beamParentCount, _horizBeamDag[vz * GridDim + tx]);
                        }
                    }
                    if (beamParentCount == 0)
                    {
                        AddUniqueDagId(_slabBeamParentsScratch, ref beamParentCount, FindSupportingStoryBeamDag(supportStory, new Vector2(x0, zMid), 0.75f));
                        AddUniqueDagId(_slabBeamParentsScratch, ref beamParentCount, FindSupportingStoryBeamDag(supportStory, new Vector2(x1, zMid), 0.75f));
                    }
                    if (beamParentCount == 0)
                    {
                        AddUniqueDagId(_slabBeamParentsScratch, ref beamParentCount, FindAnyNearestStoryBeamDag(supportStory, new Vector2(centerX, zMid)));
                    }

                    int propParentCount = 0;
                    for (int vz = gz; vz <= gz1 + 1; vz++)
                    {
                        if ((uint)vz >= VertexDim) continue;
                        for (int vx = gx; vx <= gx1 + 1; vx++)
                        {
                            if ((uint)vx < VertexDim)
                                AddUniqueDagId(_slabPropParentsScratch, ref propParentCount, _shoringGridDag[vz * VertexDim + vx]);
                        }
                    }

                    int lastEdgeFormDag = -1;
                    for (int side = 0; side < 2; side++)
                    {
                        int nz = side == 0 ? gz - 1 : gz1 + 1;
                        int tx = gx;
                        while (tx <= gx1)
                        {
                            if (!IsOpenCell(tx, nz)) { tx++; continue; }
                            int runA = tx;
                            while (tx + 1 <= gx1 && IsOpenCell(tx + 1, nz))
                                tx++;
                            int runB = tx;
                            tx++;

                            float rx0 = runA == gx ? x0 : (runA + graph.GridOriginX) * cellM;
                            float rx1 = runB == gx1 ? x1 : (runB + 1 + graph.GridOriginX) * cellM;
                            float totalEdgeSpan = rx1 - rx0;
                            int fSegs = totalEdgeSpan > MaxConcreteSpanSegM
                                ? System.Math.Max(2, (int)MathF.Ceiling(totalEdgeSpan / MaxConcreteSpanSegM))
                                : 1;
                            float edgeSpan = totalEdgeSpan / fSegs;
                            float edgeZ = side == 0 ? (z0 - FormworkThicknessM * 0.5f) : (z1 + FormworkThicknessM * 0.5f);
                            Vector3 edgeHe = new Vector3(FormworkThicknessM * 0.5f, edgeSpan * 0.5f, deckThick * 0.5f);

                            for (int fs = 0; fs < fSegs; fs++)
                            {
                                float edgeMidX = rx0 + (fs + 0.5f) * edgeSpan;
                                Vector3 edgePos = graph.LocalToWorld3D(new Vector3(edgeMidX, slabY, edgeZ));

                                int edgeFormDag = AppendPhysicalElementAndDag(
                                    outElements, outDagEmits,
                                    new PlanElementEmit
                                    {
                                        Kind = PlanElementKind.FormworkPanel,
                                        Stage = slabStage,
                                        StoryIndex = slabStoryIndex,
                                        WallBayId = 0,
                                        Position = edgePos,
                                        Rotation = rotEdgeX,
                                        LengthM = edgeSpan,
                                        DiameterM = deckThick,
                                        HalfExtents = edgeHe,
                                        IsGrounded = false,
                                        IsBuiltLocked = false
                                    },
                                    DagLayer.L2b_FloorBeamOrPlate,
                                    DagRequiredTool.FormworkAndProps,
                                    courseIndex: side,
                                    plannedEmbedDepthM: 0f,
                                    needsPostGrooveOrMortise: false);

                                outMacroVolumes.Add(new PlannerMacroVolume
                                {
                                    Position = edgePos,
                                    Rotation = rotEdgeX,
                                    HalfExtents = edgeHe,
                                    Kind = PlanElementKind.FormworkPanel,
                                    Stage = slabStage,
                                    StoryIndex = slabStoryIndex,
                                    IsCylinder = false
                                });

                                for (int b = 0; b < beamParentCount; b++)
                                    AddDagEdge(outDagEdges, _slabBeamParentsScratch[b], edgeFormDag);
                                for (int p = 0; p < propParentCount; p++)
                                    AddDagEdge(outDagEdges, _slabPropParentsScratch[p], edgeFormDag);
                                lastEdgeFormDag = edgeFormDag;
                                LastEmittedFormworkCount++;
                            }
                        }
                    }

                    for (int side = 2; side < 4; side++)
                    {
                        int nx = side == 2 ? gx - 1 : gx1 + 1;
                        int tz = gz;
                        while (tz <= gz1)
                        {
                            if (!IsOpenCell(nx, tz)) { tz++; continue; }
                            int runA = tz;
                            while (tz + 1 <= gz1 && IsOpenCell(nx, tz + 1))
                                tz++;
                            int runB = tz;
                            tz++;

                            float rz0 = runA == gz ? z0 : (runA + graph.GridOriginZ) * cellM;
                            float rz1 = runB == gz1 ? z1 : (runB + 1 + graph.GridOriginZ) * cellM;
                            float totalEdgeSpan = rz1 - rz0;
                            int fSegs = totalEdgeSpan > MaxConcreteSpanSegM
                                ? System.Math.Max(2, (int)MathF.Ceiling(totalEdgeSpan / MaxConcreteSpanSegM))
                                : 1;
                            float edgeSpan = totalEdgeSpan / fSegs;
                            float edgeX = side == 2 ? (x0 - FormworkThicknessM * 0.5f) : (x1 + FormworkThicknessM * 0.5f);
                            Vector3 edgeHe = new Vector3(FormworkThicknessM * 0.5f, edgeSpan * 0.5f, deckThick * 0.5f);

                            for (int fs = 0; fs < fSegs; fs++)
                            {
                                float edgeMidZ = rz0 + (fs + 0.5f) * edgeSpan;
                                Vector3 edgePos = graph.LocalToWorld3D(new Vector3(edgeX, slabY, edgeMidZ));

                                int edgeFormDag = AppendPhysicalElementAndDag(
                                    outElements, outDagEmits,
                                    new PlanElementEmit
                                    {
                                        Kind = PlanElementKind.FormworkPanel,
                                        Stage = slabStage,
                                        StoryIndex = slabStoryIndex,
                                        WallBayId = 0,
                                        Position = edgePos,
                                        Rotation = rotEdgeZ,
                                        LengthM = edgeSpan,
                                        DiameterM = deckThick,
                                        HalfExtents = edgeHe,
                                        IsGrounded = false,
                                        IsBuiltLocked = false
                                    },
                                    DagLayer.L2b_FloorBeamOrPlate,
                                    DagRequiredTool.FormworkAndProps,
                                    courseIndex: side,
                                    plannedEmbedDepthM: 0f,
                                    needsPostGrooveOrMortise: false);

                                outMacroVolumes.Add(new PlannerMacroVolume
                                {
                                    Position = edgePos,
                                    Rotation = rotEdgeZ,
                                    HalfExtents = edgeHe,
                                    Kind = PlanElementKind.FormworkPanel,
                                    Stage = slabStage,
                                    StoryIndex = slabStoryIndex,
                                    IsCylinder = false
                                });

                                for (int b = 0; b < beamParentCount; b++)
                                    AddDagEdge(outDagEdges, _slabBeamParentsScratch[b], edgeFormDag);
                                for (int p = 0; p < propParentCount; p++)
                                    AddDagEdge(outDagEdges, _slabPropParentsScratch[p], edgeFormDag);
                                lastEdgeFormDag = edgeFormDag;
                                LastEmittedFormworkCount++;
                            }
                        }
                    }

                    float totalLenX = MathF.Max(0.20f, panelW - 0.12f);
                    float totalLenZ = MathF.Max(0.20f, panelDepth - 0.12f);
                    int rxSegs = totalLenX > MaxConcreteSpanSegM
                        ? System.Math.Max(2, (int)MathF.Ceiling(totalLenX / MaxConcreteSpanSegM))
                        : 1;
                    int rzSegs = totalLenZ > MaxConcreteSpanSegM
                        ? System.Math.Max(2, (int)MathF.Ceiling(totalLenZ / MaxConcreteSpanSegM))
                        : 1;
                    float lenX = totalLenX / rxSegs;
                    float lenZ = totalLenZ / rzSegs;
                    Vector3 rHeX = new Vector3(0.04f, lenX * 0.5f, 0.04f);
                    Vector3 rHeZ = new Vector3(0.04f, lenZ * 0.5f, 0.04f);

                    int lastRebarX = -1;
                    for (int rs = 0; rs < rxSegs; rs++)
                    {
                        float offX = -0.5f * totalLenX + (rs + 0.5f) * lenX;
                        Vector3 rPosX = worldPos + rightW * offX + Vector3.UnitY * 0.02f;
                        int rebarX = AppendPhysicalElementAndDag(
                            outElements, outDagEmits,
                            new PlanElementEmit
                            {
                                Kind = PlanElementKind.RebarCage,
                                Stage = slabStage,
                                StoryIndex = slabStoryIndex,
                                WallBayId = 0,
                                Position = rPosX,
                                Rotation = rebarRotX,
                                LengthM = lenX,
                                DiameterM = 0.08f,
                                HalfExtents = rHeX,
                                IsGrounded = false,
                                IsBuiltLocked = false
                            },
                            rebarLayer,
                            DagRequiredTool.RebarBundle,
                            courseIndex: gz - minGz,
                            plannedEmbedDepthM: 0f,
                            needsPostGrooveOrMortise: false);

                        outMacroVolumes.Add(new PlannerMacroVolume
                        {
                            Position = rPosX,
                            Rotation = rebarRotX,
                            HalfExtents = rHeX,
                            Kind = PlanElementKind.RebarCage,
                            Stage = slabStage,
                            StoryIndex = slabStoryIndex,
                            IsCylinder = true
                        });

                        for (int b = 0; b < beamParentCount; b++)
                            AddDagEdge(outDagEdges, _slabBeamParentsScratch[b], rebarX);
                        if (lastEdgeFormDag >= 0)
                            AddDagEdge(outDagEdges, lastEdgeFormDag, rebarX);
                        lastRebarX = rebarX;
                    }

                    int lastRebarZ = -1;
                    for (int rs = 0; rs < rzSegs; rs++)
                    {
                        float offZ = -0.5f * totalLenZ + (rs + 0.5f) * lenZ;
                        Vector3 rPosZ = worldPos + fwdW * offZ - Vector3.UnitY * 0.02f;
                        int rebarZ = AppendPhysicalElementAndDag(
                            outElements, outDagEmits,
                            new PlanElementEmit
                            {
                                Kind = PlanElementKind.RebarCage,
                                Stage = slabStage,
                                StoryIndex = slabStoryIndex,
                                WallBayId = 0,
                                Position = rPosZ,
                                Rotation = rebarRotZ,
                                LengthM = lenZ,
                                DiameterM = 0.08f,
                                HalfExtents = rHeZ,
                                IsGrounded = false,
                                IsBuiltLocked = false
                            },
                            rebarLayer,
                            DagRequiredTool.RebarBundle,
                            courseIndex: gz - minGz,
                            plannedEmbedDepthM: 0f,
                            needsPostGrooveOrMortise: false);

                        outMacroVolumes.Add(new PlannerMacroVolume
                        {
                            Position = rPosZ,
                            Rotation = rebarRotZ,
                            HalfExtents = rHeZ,
                            Kind = PlanElementKind.RebarCage,
                            Stage = slabStage,
                            StoryIndex = slabStoryIndex,
                            IsCylinder = true
                        });

                        for (int b = 0; b < beamParentCount; b++)
                            AddDagEdge(outDagEdges, _slabBeamParentsScratch[b], rebarZ);
                        if (lastEdgeFormDag >= 0)
                            AddDagEdge(outDagEdges, lastEdgeFormDag, rebarZ);
                        lastRebarZ = rebarZ;
                    }

                    int slabDag = AppendPhysicalElementAndDag(
                        outElements, outDagEmits,
                        new PlanElementEmit
                        {
                            Kind = PlanElementKind.ConcreteSlabDeck,
                            Stage = slabStage,
                            StoryIndex = slabStoryIndex,
                            WallBayId = 0,
                            Position = worldPos,
                            Rotation = qYaw,
                            LengthM = panelW,
                            DiameterM = panelDepth,
                            HalfExtents = halfExt,
                            IsGrounded = false,
                            IsBuiltLocked = false
                        },
                        slabLayer,
                        slabTool,
                        courseIndex: gz - minGz,
                        plannedEmbedDepthM: 0f,
                        needsPostGrooveOrMortise: false);

                    outMacroVolumes.Add(new PlannerMacroVolume
                    {
                        Position = worldPos,
                        Rotation = qYaw,
                        HalfExtents = halfExt,
                        Kind = PlanElementKind.ConcreteSlabDeck,
                        Stage = slabStage,
                        StoryIndex = slabStoryIndex,
                        IsCylinder = false
                    });

                    for (int b = 0; b < beamParentCount; b++)
                        AddDagEdge(outDagEdges, _slabBeamParentsScratch[b], slabDag);
                    if (lastRebarX >= 0) AddDagEdge(outDagEdges, lastRebarX, slabDag);
                    if (lastRebarZ >= 0) AddDagEdge(outDagEdges, lastRebarZ, slabDag);
                    for (int p = 0; p < propParentCount; p++)
                        AddDagEdge(outDagEdges, _slabPropParentsScratch[p], slabDag);
                }
            }
        }

        private static void AddDagEdge(List<DagEdgePair> edges, int parentNodeId, int childNodeId)
        {
            if (parentNodeId >= 0 && childNodeId >= 0 && parentNodeId != childNodeId)
            {
                edges.Add(new DagEdgePair(parentNodeId, childNodeId));
            }
        }

        private static int FindTopOccupiedStoryIndex(ModularBuildingPlanGraph graph)
        {
            for (int s = graph.StoryCount - 1; s >= 0; s--)
                if (graph.GetOccupiedCellCount(s) > 0) return s;
            for (int s = ModularBuildingPlanGraph.MaxStories - 1; s >= 0; s--)
                if (graph.GetOccupiedCellCount(s) > 0) return s;
            return -1;
        }

        private int GetBayPlateDagId(int bayId)
            => (uint)bayId < (uint)_bayPlateDagIds.Length ? _bayPlateDagIds[bayId] : -1;

        private void RecordStoryBeam(int storyIndex, int wallBayId, int dagId, Vector2 localA, Vector2 localB, float y)
        {
            if (_storyBeamCount >= _storyBeams.Length) Array.Resize(ref _storyBeams, _storyBeams.Length * 2);
            _storyBeams[_storyBeamCount++] = new BeamRecord
            {
                StoryIndex = storyIndex,
                WallBayId = wallBayId,
                DagId = dagId,
                LocalA = localA,
                LocalB = localB,
                Y = y
            };
        }

        private void RecordRidgeSegment(int ridgeId, int dagId, Vector3 startLocal, Vector3 endLocal)
        {
            if (_ridgeSegCount >= _ridgeSegs.Length) Array.Resize(ref _ridgeSegs, _ridgeSegs.Length * 2);
            _ridgeSegs[_ridgeSegCount++] = new RidgeSegmentRecord
            {
                RidgeId = ridgeId,
                DagId = dagId,
                StartLocal = startLocal,
                EndLocal = endLocal
            };
        }

        private void RecordRafterSegment(int rafterId, int dagId, Vector3 botLocal, Vector3 topLocal)
        {
            if (_rafterSegCount >= _rafterSegs.Length) Array.Resize(ref _rafterSegs, _rafterSegs.Length * 2);
            _rafterSegs[_rafterSegCount++] = new RafterSegmentRecord
            {
                RafterId = rafterId,
                DagId = dagId,
                BottomLocal = botLocal,
                TopLocal = topLocal
            };
        }

        private int FindSupportingStoryBeamDag(int storyIndex, Vector2 localXZ, float maxDistM)
        {
            float bestSq = maxDistM * maxDistM;
            int bestDag = -1;
            for (int i = 0; i < _storyBeamCount; i++)
            {
                ref readonly BeamRecord rec = ref _storyBeams[i];
                if (rec.StoryIndex != storyIndex) continue;
                float dSq = DistancePointToSegment2DSq(localXZ, rec.LocalA, rec.LocalB);
                if (dSq <= bestSq)
                {
                    bestSq = dSq;
                    bestDag = rec.DagId;
                }
            }
            return bestDag;
        }

        private int FindAnyNearestStoryBeamDag(int storyIndex, Vector2 localXZ)
        {
            float bestSq = float.MaxValue;
            int bestDag = -1;
            for (int i = 0; i < _storyBeamCount; i++)
            {
                ref readonly BeamRecord rec = ref _storyBeams[i];
                if (rec.StoryIndex != storyIndex) continue;
                float dSq = DistancePointToSegment2DSq(localXZ, rec.LocalA, rec.LocalB);
                if (dSq < bestSq)
                {
                    bestSq = dSq;
                    bestDag = rec.DagId;
                }
            }
            return bestDag;
        }

        private int ResolveGridVertexFloorBeamParent(int supportStory, int vx, int vz, Vector2 localXZ, bool allowHoriz)
        {
            if ((uint)vx < VertexDim && (uint)vz < VertexDim)
            {
                if (allowHoriz)
                {
                    if (vx > 0 && _horizBeamDag[vz * GridDim + (vx - 1)] >= 0) return _horizBeamDag[vz * GridDim + (vx - 1)];
                    if (vx < GridDim && _horizBeamDag[vz * GridDim + vx] >= 0) return _horizBeamDag[vz * GridDim + vx];
                }

                if (vz > 0 && _vertBeamDag[(vz - 1) * VertexDim + vx] >= 0) return _vertBeamDag[(vz - 1) * VertexDim + vx];
                if (vz < GridDim && _vertBeamDag[vz * VertexDim + vx] >= 0) return _vertBeamDag[vz * VertexDim + vx];

                int postDag = _vertPostDag[vz * VertexDim + vx];
                if (postDag >= 0) return postDag;
            }

            int nearSupport = FindSupportingStoryBeamDag(supportStory, localXZ, 0.55f);
            if (nearSupport >= 0) return nearSupport;
            return FindAnyNearestStoryBeamDag(supportStory, localXZ);
        }

        private bool HasHorizBeamTouchingVertex(int vx, int vz)
        {
            if ((uint)vz >= VertexDim) return false;
            if (vx > 0 && _horizBeamDag[vz * GridDim + (vx - 1)] >= 0) return true;
            if (vx < GridDim && _horizBeamDag[vz * GridDim + vx] >= 0) return true;
            return false;
        }

        private bool HasVertBeamTouchingVertex(int vx, int vz)
        {
            if ((uint)vx >= VertexDim) return false;
            if (vz > 0 && _vertBeamDag[(vz - 1) * VertexDim + vx] >= 0) return true;
            if (vz < GridDim && _vertBeamDag[vz * VertexDim + vx] >= 0) return true;
            return false;
        }

        private int ResolveRafterUpperParentDag(ModularRoofFramingResult roofResult, in RoofRafterSpec raf, int topStory)
        {
            int id = raf.SupportRidgeOrDiagId;

            if (raf.Role == RoofRafterRole.Jack && (uint)id < (uint)roofResult.Rafters.Count)
            {
                RoofRafterSpec cand = roofResult.Rafters[id];
                if (cand.Role == RoofRafterRole.Hip || cand.Role == RoofRafterRole.Valley)
                {
                    float dTop = DistancePointToSegment3DSq(raf.TopLocal, cand.BottomLocal, cand.TopLocal);
                    float dBot = DistancePointToSegment3DSq(raf.BottomLocal, cand.BottomLocal, cand.TopLocal);
                    if (MathF.Min(dTop, dBot) <= 1.25f)
                    {
                        int diagDag = ResolveRafterSegmentDagNear(id, dTop <= dBot ? raf.TopLocal : raf.BottomLocal);
                        if (diagDag >= 0) return diagDag;
                    }
                }
            }

            if ((uint)id < (uint)roofResult.Ridges.Count)
            {
                int ridgeDag = ResolveRidgeSegmentDagNear(id, raf.TopLocal);
                if (ridgeDag >= 0) return ridgeDag;
            }

            int topPlate = FindSupportingStoryBeamDag(topStory, new Vector2(raf.TopLocal.X, raf.TopLocal.Z), 0.85f);
            if (topPlate >= 0) return topPlate;
            return FindAnyNearestStoryBeamDag(topStory, new Vector2(raf.TopLocal.X, raf.TopLocal.Z));
        }

        private int ResolveRidgeSegmentDagNear(int ridgeId, Vector3 localPt)
        {
            float bestSq = float.MaxValue;
            int bestDag = -1;
            for (int i = 0; i < _ridgeSegCount; i++)
            {
                ref readonly RidgeSegmentRecord rec = ref _ridgeSegs[i];
                if (rec.RidgeId != ridgeId) continue;
                float dSq = DistancePointToSegment3DSq(localPt, rec.StartLocal, rec.EndLocal);
                if (dSq < bestSq)
                {
                    bestSq = dSq;
                    bestDag = rec.DagId;
                }
            }
            if (bestDag >= 0) return bestDag;
            return (uint)ridgeId < (uint)_ridgeDagIds.Length ? _ridgeDagIds[ridgeId] : -1;
        }

        private int ResolveRafterSegmentDagNear(int rafterId, Vector3 localPt)
        {
            if (rafterId < 0) return -1;
            float bestSq = float.MaxValue;
            int bestDag = -1;
            for (int i = 0; i < _rafterSegCount; i++)
            {
                ref readonly RafterSegmentRecord rec = ref _rafterSegs[i];
                if (rec.RafterId != rafterId) continue;
                float dSq = DistancePointToSegment3DSq(localPt, rec.BottomLocal, rec.TopLocal);
                if (dSq < bestSq)
                {
                    bestSq = dSq;
                    bestDag = rec.DagId;
                }
            }
            if (bestDag >= 0) return bestDag;
            return (uint)rafterId < (uint)_rafterDagIds.Length ? _rafterDagIds[rafterId] : -1;
        }

        private static void ClipFloorCellForChamfer(
            CornerChamferMask ch,
            int gz,
            int gridOriginZ,
            float cellM,
            float zLo,
            float zHi,
            ref float xLo,
            ref float xHi)
        {
            if (ch == CornerChamferMask.None) return;
            float cellZ0 = (gz + gridOriginZ) * cellM;
            float fracLo = HousePlanGraph.Clamp((zLo - cellZ0) / cellM, 0f, 1f);
            float fracHi = HousePlanGraph.Clamp((zHi - cellZ0) / cellM, 0f, 1f);
            float cX0 = xLo;
            float cX1 = xHi;

            if (ch == CornerChamferMask.CutNorthEast) xHi = MathF.Min(xHi, cX1 - fracHi * cellM);
            else if (ch == CornerChamferMask.CutNorthWest) xLo = MathF.Max(xLo, cX0 + fracHi * cellM);
            else if (ch == CornerChamferMask.CutSouthEast) xHi = MathF.Min(xHi, cX0 + fracLo * cellM);
            else if (ch == CornerChamferMask.CutSouthWest) xLo = MathF.Max(xLo, cX1 - fracLo * cellM);
        }

        private static bool IsChamferCuttingNorth(CornerChamferMask ch)
            => ch == CornerChamferMask.CutNorthEast || ch == CornerChamferMask.CutNorthWest;

        private static bool IsChamferCuttingSouth(CornerChamferMask ch)
            => ch == CornerChamferMask.CutSouthEast || ch == CornerChamferMask.CutSouthWest;

        private static bool IsChamferCuttingEast(CornerChamferMask ch)
            => ch == CornerChamferMask.CutNorthEast || ch == CornerChamferMask.CutSouthEast;

        private static bool IsChamferCuttingWest(CornerChamferMask ch)
            => ch == CornerChamferMask.CutNorthWest || ch == CornerChamferMask.CutSouthWest;

        private static void ClipLineInsidePolygonAnalytical(
            HousePlanGraph graph,
            Vector2 lineOrigin,
            Vector2 dir,
            List<(Vector2 A, Vector2 B)> outSegments)
        {
            outSegments.Clear();
            int n = graph.Vertices.Count;
            if (n < 3) return;

            var hits = AcquireClipHits();
            hits.Clear();
            for (int i = 0; i < n; i++)
            {
                Vector2 vA = graph.Vertices[i].Position;
                Vector2 vB = graph.Vertices[(i + 1) % n].Position;
                Vector2 e = vB - vA;
                float denom = Cross2D(dir, e);
                if (MathF.Abs(denom) < 1e-6f)
                {
                    float perp = MathF.Abs(Cross2D(vA - lineOrigin, dir));
                    if (perp <= 1e-3f)
                    {
                        hits.Add(Vector2.Dot(vA - lineOrigin, dir));
                        hits.Add(Vector2.Dot(vB - lineOrigin, dir));
                    }
                    continue;
                }

                Vector2 w = vA - lineOrigin;
                float t = Cross2D(w, e) / denom;
                float u = Cross2D(w, dir) / denom;
                if (u >= -1e-4f && u <= 1f + 1e-4f)
                {
                    hits.Add(t);
                }
            }

            if (hits.Count < 2) return;
            hits.Sort();

            var uniq = AcquireClipUniq();
            uniq.Clear();
            for (int i = 0; i < hits.Count; i++)
            {
                if (uniq.Count == 0 || MathF.Abs(hits[i] - uniq[uniq.Count - 1]) > 1e-3f)
                {
                    uniq.Add(hits[i]);
                }
            }

            for (int i = 0; i < uniq.Count - 1; i++)
            {
                float t0 = uniq[i];
                float t1 = uniq[i + 1];
                if (t1 - t0 < 0.05f) continue;

                Vector2 mid = lineOrigin + dir * ((t0 + t1) * 0.5f);
                if (!graph.ContainsPoint(mid, marginM: 0f)) continue;

                if (outSegments.Count > 0 && Vector2.Distance(outSegments[outSegments.Count - 1].B, lineOrigin + dir * t0) <= 0.02f)
                {
                    var prev = outSegments[outSegments.Count - 1];
                    outSegments[outSegments.Count - 1] = (prev.A, lineOrigin + dir * t1);
                }
                else
                {
                    outSegments.Add((lineOrigin + dir * t0, lineOrigin + dir * t1));
                }
            }
        }

        private static float Cross2D(Vector2 a, Vector2 b) => a.X * b.Y - a.Y * b.X;

        private static float DistancePointToSegment2DSq(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float lenSq = ab.LengthSquared();
            if (lenSq < 1e-6f) return Vector2.DistanceSquared(p, a);
            float t = HousePlanGraph.Clamp(Vector2.Dot(p - a, ab) / lenSq, 0f, 1f);
            Vector2 proj = a + ab * t;
            return Vector2.DistanceSquared(p, proj);
        }

        private static float DistancePointToSegment3DSq(Vector3 p, Vector3 a, Vector3 b)
        {
            Vector3 ab = b - a;
            float lenSq = ab.LengthSquared();
            if (lenSq < 1e-6f) return Vector3.DistanceSquared(p, a);
            float t = HousePlanGraph.Clamp(Vector3.Dot(p - a, ab) / lenSq, 0f, 1f);
            Vector3 proj = a + ab * t;
            return Vector3.DistanceSquared(p, proj);
        }

        private static void EnsureIntCapacity(ref int[] buf, int needed)
        {
            if (buf.Length < needed)
            {
                int newCap = buf.Length;
                while (newCap < needed) newCap *= 2;
                buf = new int[newCap];
            }
        }

        private static Quaternion CreateFromToUp(Vector3 targetDir)
        {
            Vector3 from = Vector3.UnitY;
            Vector3 to = targetDir.LengthSquared() > 1e-6f ? Vector3.Normalize(targetDir) : Vector3.UnitY;
            float dot = Vector3.Dot(from, to);
            if (dot > 0.9999f) return Quaternion.Identity;
            if (dot < -0.9999f) return Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI);
            Vector3 axis = Vector3.Cross(from, to);
            float w = 1f + dot;
            return Quaternion.Normalize(new Quaternion(axis.X, axis.Y, axis.Z, w));
        }

        private static Quaternion CreateLookRotation(Vector3 forward, Vector3 up)
        {
            Vector3 z = forward.LengthSquared() > 1e-6f ? Vector3.Normalize(forward) : Vector3.UnitZ;
            Vector3 x = Vector3.Cross(up, z);
            x = x.LengthSquared() > 1e-6f ? Vector3.Normalize(x) : Vector3.UnitX;
            Vector3 y = Vector3.Cross(z, x);

            return CreateBasisRotation(x, y, z);
        }

        private static Quaternion CreateBasisRotation(Vector3 rightX, Vector3 upY, Vector3 forwardZ)
        {
            Vector3 x = rightX.LengthSquared() > 1e-6f ? Vector3.Normalize(rightX) : Vector3.UnitX;
            Vector3 y = upY.LengthSquared() > 1e-6f ? Vector3.Normalize(upY) : Vector3.UnitY;
            Vector3 z = forwardZ.LengthSquared() > 1e-6f ? Vector3.Normalize(forwardZ) : Vector3.UnitZ;

            float m00 = x.X, m01 = y.X, m02 = z.X;
            float m10 = x.Y, m11 = y.Y, m12 = z.Y;
            float m20 = x.Z, m21 = y.Z, m22 = z.Z;

            float trace = m00 + m11 + m22;
            Quaternion q;
            if (trace > 0f)
            {
                float s = MathF.Sqrt(trace + 1f) * 2f;
                q.W = 0.25f * s;
                q.X = (m21 - m12) / s;
                q.Y = (m02 - m20) / s;
                q.Z = (m10 - m01) / s;
            }
            else if (m00 > m11 && m00 > m22)
            {
                float s = MathF.Sqrt(1f + m00 - m11 - m22) * 2f;
                q.W = (m21 - m12) / s;
                q.X = 0.25f * s;
                q.Y = (m01 + m10) / s;
                q.Z = (m02 + m20) / s;
            }
            else if (m11 > m22)
            {
                float s = MathF.Sqrt(1f + m11 - m00 - m22) * 2f;
                q.W = (m02 - m20) / s;
                q.X = (m01 + m10) / s;
                q.Y = 0.25f * s;
                q.Z = (m12 + m21) / s;
            }
            else
            {
                float s = MathF.Sqrt(1f + m22 - m00 - m11) * 2f;
                q.W = (m10 - m01) / s;
                q.X = (m02 + m20) / s;
                q.Y = (m12 + m21) / s;
                q.Z = 0.25f * s;
            }
            return Quaternion.Normalize(q);
        }
    }
}
