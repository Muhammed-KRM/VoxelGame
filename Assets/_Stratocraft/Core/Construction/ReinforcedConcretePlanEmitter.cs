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
        public const float FoundationPitDepthM = 0.70f;
        public const float FoundationSlabThicknessM = 0.24f;
        public const float ParapetHeightM = 0.90f;
        public const float ColumnHalfWidthM = 0.20f;
        public const float SteelColumnHalfWidthM = 0.15f;
        public const float WallThicknessM = 0.28f;
        public const float CourseHeightM = 0.45f;
        public const float FormworkThicknessM = 0.05f;
        public const float ShoringPropDiameterM = 0.12f;
        public const float SteelBraceDiameterM = 0.09f;
        public const float MaxConcreteSpanSegM = 6.40f;
        public const float ConcreteBeamDiameterM = 0.28f;
        public const float SteelBeamDiameterM = 0.24f;
        public const float ConcreteSlabThicknessM = 0.18f;
        public const float SteelDeckThicknessM = 0.07f;
        public const float DefaultTieBeamDiameterM = CanonicalCarpentrySpec.TieBeamDiameterM;
        public const float DefaultRafterDiameterM = CanonicalCarpentrySpec.RafterDiameterM;

        private const int GridDim = ModularBuildingPlanGraph.GridDim;
        private const int VertexDim = ModularBuildingPlanGraph.VertexDim;
        private const int CellsPerStory = GridDim * GridDim;
        private const int HorizEdgesPerStory = GridDim * VertexDim;
        private const int VertEdgesPerStory = VertexDim * GridDim;
        private const int VerticesPerStory = VertexDim * VertexDim;
        private const int StairStepCount = 13;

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

        private readonly float[] _prevWallSegT0 = new float[24];
        private readonly float[] _prevWallSegT1 = new float[24];
        private readonly int[] _prevWallSegDag = new int[24];
        private readonly float[] _curWallSegT0 = new float[24];
        private readonly float[] _curWallSegT1 = new float[24];
        private readonly int[] _curWallSegDag = new int[24];
        private readonly int[] _ridgeJointDagScratch = new int[32];

        private BeamRecord[] _storyBeams = new BeamRecord[512];
        private int _storyBeamCount;
        private RidgeSegmentRecord[] _ridgeSegs = new RidgeSegmentRecord[128];
        private int _ridgeSegCount;
        private RafterSegmentRecord[] _rafterSegs = new RafterSegmentRecord[1024];
        private int _rafterSegCount;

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

            for (int i = 0; i < graph.Columns.Count; i++)
            {
                PlanColumnSpec col = graph.Columns[i];
                bool isGroundedCol = col.BaseY <= graph.BaseGroundY + 0.25f;
                int colStory = isGroundedCol
                    ? 0
                    : System.Math.Max(1, (int)MathF.Round((col.BaseY - graph.BaseGroundY) / MathF.Max(0.5f, graph.StoryHeightM)));
                PlanBuildStage colStage = colStory == 0
                    ? PlanBuildStage.Stage1_Posts
                    : PlanBuildStage.Stage3_BeamsAndFloor;
                float embed = isGroundedCol ? FoundationPitDepthM : 0f;
                float h = MathF.Max(0.50f, (col.TopY - col.BaseY) + embed);
                float cy = (col.BaseY - embed) + h * 0.5f;
                outElements.Add(new PlanElementEmit
                {
                    Kind = PlanElementKind.Post,
                    Stage = colStage,
                    StoryIndex = colStory,
                    WallBayId = 0,
                    Position = new Vector3(col.PositionXZ.X, cy, col.PositionXZ.Y),
                    Rotation = Quaternion.Identity,
                    LengthM = h,
                    DiameterM = colHalfW * 2f,
                    HalfExtents = new Vector3(colHalfW, h * 0.5f, colHalfW),
                    IsGrounded = isGroundedCol,
                    IsBuiltLocked = false
                });
            }

            int bayId = 1;
            Vector2 fAxis = new Vector2(MathF.Sin(graph.PrimaryYawRad), MathF.Cos(graph.PrimaryYawRad));
            Vector2 rAxis = new Vector2(fAxis.Y, -fAxis.X);

            for (int s = 0; s < graph.StoryCount; s++)
            {
                float storyBaseY = graph.BaseGroundY + s * graph.StoryHeightM;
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
                        storyBaseY, graph.StoryHeightM, s,
                        hasDoorOnStory, edge.DoorWidthM, edge.WindowCount,
                        edge.IsBuiltLocked, ref bayId, outElements, outOpenings);
                }

                float topBeamY = storyBaseY + graph.StoryHeightM;
                for (int e = 0; e < graph.ExteriorEdges.Count; e++)
                {
                    PlanWallEdge edge = graph.ExteriorEdges[e];
                    if (edge.VertexA < 0 || edge.VertexA >= graph.Vertices.Count ||
                        edge.VertexB < 0 || edge.VertexB >= graph.Vertices.Count) continue;

                    EmitSegmentedGirderBeam(
                        graph.Vertices[edge.VertexA].Position,
                        graph.Vertices[edge.VertexB].Position,
                        topBeamY, s, edge.IsBuiltLocked, beamDiam, outElements);
                }
            }

            for (int iw = 0; iw < graph.InteriorWalls.Count; iw++)
            {
                PlanInteriorWall wall = graph.InteriorWalls[iw];
                if (wall.StoryIndex >= graph.StoryCount) continue;
                float baseY = graph.BaseGroundY + wall.StoryIndex * graph.StoryHeightM;
                EmitLegacyWallWithOpenings(
                    wall.Start, wall.End,
                    baseY, graph.StoryHeightM, wall.StoryIndex,
                    wall.HasDoor, wall.DoorWidthM, windowCount: 0,
                    isLocked: false, ref bayId, outElements, outOpenings);
            }

            if (!graph.IsPolygonClosed || graph.Vertices.Count < 3)
            {
                return;
            }

            EmitLegacyInteriorFloorAndRoof(graph, fAxis, rAxis, beamDiam, steel, outElements, outCoverageZones);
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

            int postCount = graph.Posts.Count;
            int postStorySlots = ModularBuildingPlanGraph.MaxStories * System.Math.Max(1, postCount);
            EnsureIntCapacity(ref _postDagIds, postCount);
            EnsureIntCapacity(ref _postPitDagIds, postCount);
            EnsureIntCapacity(ref _postStoryDagIds, postStorySlots);
            Array.Fill(_postDagIds, -1, 0, postCount);
            Array.Fill(_postPitDagIds, -1, 0, postCount);
            Array.Fill(_postStoryDagIds, -1, 0, postStorySlots);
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

            // 1A) Betonarme (!steel) & Celik Iskelet (steel): Kazilmis Radye/Ankraj Temel betonu (ConcreteFoundationSlab, IsGrounded = true)
            if (hasOccupiedRoom)
            {
                float slabHalfH = FoundationSlabThicknessM * 0.5f;
                float slabCenterY = graph.BaseGroundY - slabHalfH;
                Vector3 rightW = Vector3.Transform(Vector3.UnitX, qYaw);
                Vector3 fwdW = Vector3.Transform(Vector3.UnitZ, qYaw);
                Quaternion rotEdgeX = CreateBasisRotation(fwdW, rightW, Vector3.UnitY);
                Quaternion rotEdgeZ = CreateBasisRotation(rightW, fwdW, Vector3.UnitY);
                Quaternion rebarRotX = CreateFromToUp(rightW);
                Quaternion rebarRotZ = CreateFromToUp(fwdW);

                for (int gz = 0; gz < GridDim; gz++)
                {
                    for (int gx = 0; gx < GridDim; gx++)
                    {
                        if (!graph.IsCellOccupiedLocalIndex(0, gx, gz)) continue;
                        float cx = (gx + graph.GridOriginX + 0.5f) * cellM;
                        float cz = (gz + graph.GridOriginZ + 0.5f) * cellM;
                        Vector3 slabPos = graph.LocalToWorld3D(new Vector3(cx, slabCenterY, cz));
                        Vector3 slabHe = new Vector3(cellM * 0.5f, slabHalfH, cellM * 0.5f);

                        int raftPitDag = AppendVirtualDagNode(
                            outDagEmits,
                            DagLayer.L0_FoundationPit,
                            PlanElementKind.ConcreteFoundationSlab,
                            DagRequiredTool.Shovel,
                            storyIndex: 0,
                            wallBayId: 0,
                            courseIndex: 0,
                            worldPosition: new Vector3(slabPos.X, graph.BaseGroundY, slabPos.Z),
                            targetLengthM: cellM,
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
                                int nx = gx + (side == 2 ? -1 : side == 3 ? 1 : 0);
                                int nz = gz + (side == 0 ? -1 : side == 1 ? 1 : 0);
                                bool neighborOcc = (uint)nx < GridDim && (uint)nz < GridDim && graph.IsCellOccupiedLocalIndex(0, nx, nz);
                                if (neighborOcc) continue;

                                float off = cellM * 0.5f + FormworkThicknessM * 0.5f;
                                Vector3 localOff = side switch
                                {
                                    0 => new Vector3(0f, 0f, -off),
                                    1 => new Vector3(0f, 0f, off),
                                    2 => new Vector3(-off, 0f, 0f),
                                    _ => new Vector3(off, 0f, 0f)
                                };
                                Quaternion edgeRot = side < 2 ? rotEdgeX : rotEdgeZ;
                                Vector3 edgePos = graph.LocalToWorld3D(new Vector3(cx + localOff.X, slabCenterY, cz + localOff.Z));
                                Vector3 edgeHe = new Vector3(FormworkThicknessM * 0.5f, cellM * 0.5f, FoundationSlabThicknessM * 0.5f);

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
                                        LengthM = cellM,
                                        DiameterM = FoundationSlabThicknessM,
                                        HalfExtents = edgeHe,
                                        IsGrounded = false,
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
                            float rebarLen = cellM - 0.12f;
                            Vector3 rebarHe = new Vector3(0.04f, rebarLen * 0.5f, 0.04f);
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
                                    LengthM = rebarLen,
                                    DiameterM = 0.08f,
                                    HalfExtents = rebarHe,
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
                                    LengthM = rebarLen,
                                    DiameterM = 0.08f,
                                    HalfExtents = rebarHe,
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
                                HalfExtents = rebarHe,
                                Kind = PlanElementKind.RebarCage,
                                Stage = PlanBuildStage.Stage1_Posts,
                                StoryIndex = 0,
                                IsCylinder = true
                            });
                            outMacroVolumes.Add(new PlannerMacroVolume
                            {
                                Position = rPosZ,
                                Rotation = rebarRotZ,
                                HalfExtents = rebarHe,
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
                                LengthM = cellM,
                                DiameterM = cellM,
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

            // 1B) Seyrek Tasiyici Kolonlar (kat kademeli lift yayimi — StoryIndex 0 zemin, 1+ ust katlar):
            //     Betonarme: L0_FoundationPit -> Kalip (FormworkPanel) -> Donati (RebarCage) -> Beton Kolon (ConcreteColumn)
            //     Celik Iskelet: L0_FoundationPit -> SteelHColumn (kalipsiz)
            for (int i = 0; i < postCount; i++)
            {
                ModularPostSpec post = graph.Posts[i];
                int minStory = System.Math.Clamp((int)post.MinStory, 0, ModularBuildingPlanGraph.MaxStories - 1);
                int maxStory = System.Math.Clamp(System.Math.Max(minStory, (int)post.MaxStory), 0, ModularBuildingPlanGraph.MaxStories - 1);
                bool hasGroundLift = post.IsGrounded && minStory == 0;
                float embedDepth = hasGroundLift
                    ? MathF.Max(FoundationPitDepthM, post.PlannedEmbedDepthM)
                    : 0f;

                PlanElementKind colKind = steel ? PlanElementKind.SteelHColumn : PlanElementKind.ConcreteColumn;
                DagRequiredTool colTool = steel ? DagRequiredTool.SteelBeamAndWrench : DagRequiredTool.ConcretePourBucket;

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
                        worldPosition: new Vector3(post.WorldXZ.X, post.GroundY, post.WorldXZ.Y),
                        targetLengthM: embedDepth,
                        plannedEmbedDepthM: embedDepth,
                        needsPostGrooveOrMortise: false);
                }

                _postPitDagIds[i] = pitDagId;
                int prevLiftColDag = pitDagId >= 0 ? pitDagId : FindNearestFoundationSlabDag(graph, post.LocalXZ);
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
                    float baseY = isGroundLift
                        ? (post.GroundY - embedDepth)
                        : (sLift == minStory ? MathF.Max(post.BaseY, storyFloorY) : storyFloorY);
                    float topY = sLift == maxStory
                        ? MathF.Max(baseY + 0.50f, post.TopY)
                        : MathF.Max(baseY + 0.50f, MathF.Min(post.TopY, storyCeilY));
                    float len = MathF.Max(0.50f, topY - baseY);
                    float midY = baseY + len * 0.5f;
                    Vector3 colPos = new Vector3(post.WorldXZ.X, midY, post.WorldXZ.Y);
                    Vector3 colHe = new Vector3(colHalfW, len * 0.5f, colHalfW);

                    int prereqDag = prevLiftColDag;
                    if (!steel)
                    {
                        float formBaseY = isGroundLift ? post.GroundY : baseY;
                        float formH = MathF.Min(graph.StoryHeightM * 0.90f, MathF.Max(0.45f, topY - formBaseY));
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
                            if (side == 0) colForm0 = formDagId;
                            else if (side == 1) colForm1 = formDagId;
                            else if (side == 2) colForm2 = formDagId;
                            else colForm3 = formDagId;
                            LastEmittedFormworkCount++;
                        }

                        Vector3 rebarHe = new Vector3(colHalfW * 0.65f, len * 0.48f, colHalfW * 0.65f);
                        int rebarDagId = AppendPhysicalElementAndDag(
                            outElements,
                            outDagEmits,
                            new PlanElementEmit
                            {
                                Kind = PlanElementKind.RebarCage,
                                Stage = liftStage,
                                StoryIndex = sLift,
                                WallBayId = 0,
                                Position = colPos,
                                Rotation = qYaw,
                                LengthM = len * 0.96f,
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
                            Position = colPos,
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

            for (int story = 0; story < maxStoryLoop; story++)
            {
                PopulateVertPostDagForStory(graph, story, postCount);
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
                        (uint)bay.PostIndexA < (uint)graph.Posts.Count &&
                        (uint)bay.PostIndexB < (uint)graph.Posts.Count)
                    {
                        float localGroundY = MathF.Max(graph.Posts[bay.PostIndexA].GroundY, graph.Posts[bay.PostIndexB].GroundY);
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

                    // Celik Iskelet Modu: Dolu dis cerceve akslarinda X-capraz ruzgar gergisi (2 diyagonal SteelXBrace)
                    if (steel &&
                        bay.Opening == WallOpeningKind.Solid &&
                        bay.EdgeKind != ModularEdgeKind.InteriorPartition &&
                        lenW >= 1.20f)
                    {
                        EmitSteelBayXBraces(
                            in bay, bayBaseY, storyBaseY + graph.StoryHeightM,
                            postDagA, postDagB, firstPlateDag, fallbackSupportDag,
                            outElements, outMacroVolumes, outDagEmits, outDagEdges);
                    }
                }

                if (hasOccupiedRoom && story + 1 < graph.StoryCount)
                {
                    EmitModularStoryFloorDeckAndStairs(
                        graph, story + 1, qYaw, steel, beamDiam,
                        outElements, outCoverageZones, outMacroVolumes, outDagEmits, outDagEdges);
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
                    float bayBaseY = storyBaseY;
                    if (bay.StoryIndex == 0 &&
                        (uint)bay.PostIndexA < (uint)graph.Posts.Count &&
                        (uint)bay.PostIndexB < (uint)graph.Posts.Count)
                    {
                        float localGroundY = MathF.Max(graph.Posts[bay.PostIndexA].GroundY, graph.Posts[bay.PostIndexB].GroundY);
                        bayBaseY = HousePlanGraph.Clamp(localGroundY, graph.BaseGroundY - 1.60f, graph.BaseGroundY + 0.20f);
                    }

                    int postDagA = GetPostDagForStory(bay.PostIndexA, story, postCount);
                    int postDagB = GetPostDagForStory(bay.PostIndexB, story, postCount);
                    int frameBeamDag = GetBayPlateDagId(bay.BayId);

                    Vector2 midLocal = (bay.LocalA + bay.LocalB) * 0.5f;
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
            float bayWallH = MathF.Max(0.68f, storyTopY - bayBaseY);
            float beamHalfH = (steel ? SteelBeamDiameterM : ConcreteBeamDiameterM) * 0.5f;

            WallOpeningKind opening = bay.Opening;
            if (bay.EdgeKind == ModularEdgeKind.OpenPortal)
            {
                opening = WallOpeningKind.WideArchPortal;
            }

            bool hasOpening = opening != WallOpeningKind.Solid;
            bool hasSplitOpening = false;
            float openT0 = 0f;
            float openT1 = 1f;
            float openSpanM = MathF.Max(0.60f, spanM - 2f * colHalfW);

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
                if (spanM >= 2.20f && (spanM * 0.5f - halfW > colHalfW + 0.12f))
                {
                    hasSplitOpening = true;
                    openT0 = 0.5f - halfW / spanM;
                    openT1 = 0.5f + halfW / spanM;
                    openSpanM = halfW * 2f;
                }
                else
                {
                    float inset = MathF.Min(colHalfW + 0.04f, spanM * 0.14f);
                    openT0 = inset / spanM;
                    openT1 = 1f - openT0;
                    openSpanM = MathF.Max(0.60f, spanM - 2f * inset);
                }
            }
            else if (opening == WallOpeningKind.WideArchPortal)
            {
                float inset = MathF.Min(colHalfW + 0.04f, spanM * 0.14f);
                openT0 = inset / spanM;
                openT1 = 1f - openT0;
                openSpanM = MathF.Max(0.60f, spanM - 2f * inset);
            }

            bool isWinOpening = opening == WallOpeningKind.SingleWindow || opening == WallOpeningKind.DoubleWindow;
            float groundDeckTopOffset = bay.StoryIndex == 0
                ? 0.0f
                : (beamHalfH + (steel ? SteelDeckThicknessM : ConcreteSlabThicknessM));
            float doorFloorTopY = MathF.Max(bayBaseY, storyBaseY + groundDeckTopOffset);
            float doorTopWorldY = doorFloorTopY + 2.30f;
            float winBottomY = doorFloorTopY + 0.85f;
            float winTopWorldY = doorFloorTopY + 1.85f;
            float ceilingBottomY = storyTopY - beamHalfH;

            if (hasOpening)
            {
                Vector2 midW = (bay.WorldA + bay.WorldB) * 0.5f;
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

            EmitModularMacroWallPanels(
                in bay, bayBaseY, storyTopY, doorFloorTopY, doorTopWorldY, winBottomY, winTopWorldY, dirW3,
                opening, hasSplitOpening, openT0, openT1, outMacroVolumes);

            float endInsetT = spanM > 0.85f ? (colHalfW / spanM) : 0.04f;
            float wallTMin = endInsetT;
            float wallTMax = 1f - endInsetT;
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

            float openingBotY = isWinOpening ? winBottomY : doorFloorTopY;
            float openingTopY = isWinOpening ? winTopWorldY : doorTopWorldY;
            const float lintelBearingExt = 0.24f;
            float lintelMinT = hasOpening ? MathF.Max(wallTMin, openT0 - lintelBearingExt / MathF.Max(0.25f, spanM)) : openT0;
            float lintelMaxT = hasOpening ? MathF.Min(wallTMax, openT1 + lintelBearingExt / MathF.Max(0.25f, spanM)) : openT1;
            float lintelLen = MathF.Max(0.40f, (lintelMaxT - lintelMinT) * spanM);
            float lintelBottomY = openingTopY;
            float lintelTopY = MathF.Min(ceilingBottomY, lintelBottomY + CourseHeightM * 0.88f);
            float lintelCenterY = 0.5f * (lintelBottomY + lintelTopY);
            float lintelHalfH = MathF.Max(0.08f, (lintelTopY - lintelBottomY) * 0.5f);

            int lintelDag = -1;
            bool emittedLintel = false;
            int prevCount = 0;
            int courseIdx = 0;
            int lastLeftJambDag = baySupportDagId;
            int lastRightJambDag = baySupportDagId;

            float courseBotY = bayBaseY;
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

            int subCount = segWorldLen > 3.20f ? System.Math.Max(2, (int)MathF.Ceiling(segWorldLen / 2.40f)) : 1;
            // Dalga Q2.3 (QA-AK-17): SteelFrame cephe dolgu dugumleri tugla+harc/cam kabul eder (celik kolon tuketmez!)
            DagRequiredTool wallTool = DagRequiredTool.MasonryBlockAndMortar;

            for (int s = 0; s < subCount; s++)
            {
                if (segCount >= _curWallSegDag.Length) break;
                float u0 = tStart + (tEnd - tStart) * ((float)s / subCount);
                float u1 = tStart + (tEnd - tStart) * ((float)(s + 1) / subCount);
                float lenM = (u1 - u0) * spanM;
                if (lenM < 0.10f) continue;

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
                    if (_prevWallSegT1[p] > u0 + 0.01f && _prevWallSegT0[p] < u1 - 0.01f)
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
            float bayBaseY,
            float storyTopY,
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
                AddMacroWallBox(in bay, 0f, 1f, bayBaseY, storyTopY, panelRot, halfThick, outMacroVolumes);
                return;
            }
            if (opening == WallOpeningKind.WideArchPortal)
            {
                if (doorFloorTopY > bayBaseY + 0.05f)
                    AddMacroWallBox(in bay, 0f, 1f, bayBaseY, doorFloorTopY, panelRot, halfThick, outMacroVolumes);
                AddMacroWallBox(in bay, 0f, 1f, doorTopWorldY, storyTopY, panelRot, halfThick, outMacroVolumes);
                return;
            }
            if (hasSplitOpening)
            {
                AddMacroWallBox(in bay, 0f, openT0, bayBaseY, storyTopY, panelRot, halfThick, outMacroVolumes);
                AddMacroWallBox(in bay, openT1, 1f, bayBaseY, storyTopY, panelRot, halfThick, outMacroVolumes);
            }
            if (opening == WallOpeningKind.Door)
            {
                if (doorFloorTopY > bayBaseY + 0.05f)
                    AddMacroWallBox(in bay, openT0, openT1, bayBaseY, doorFloorTopY, panelRot, halfThick, outMacroVolumes);
                AddMacroWallBox(in bay, openT0, openT1, doorTopWorldY, storyTopY, panelRot, halfThick, outMacroVolumes);
            }
            else
            {
                AddMacroWallBox(in bay, openT0, openT1, bayBaseY, winBottomY, panelRot, halfThick, outMacroVolumes);
                AddMacroWallBox(in bay, openT0, openT1, winTopWorldY, storyTopY, panelRot, halfThick, outMacroVolumes);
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

            // Betonarme Modunda (!steel): Doseme alti zorunlu TelescopicShoringProp dikme izgarasi!
            // Celik Iskelet Modunda (steel): Dikmesiz (0 TelescopicShoringProp).
            if (!steel)
            {
                float propLen = MathF.Max(0.80f, deckY - lowerFloorY);
                float propMidY = lowerFloorY + propLen * 0.5f;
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
                            _stairCutMask[(vz - 1) * GridDim + (vx - 1)] != 0 &&
                            _stairCutMask[vz * GridDim + vx] != 0;
                        if (inStairCut) continue;

                        Vector2 locXZ = new Vector2((vx + graph.GridOriginX) * cellM, (vz + graph.GridOriginZ) * cellM);
                        Vector3 worldPos = graph.LocalToWorld3D(new Vector3(locXZ.X, propMidY, locXZ.Y));
                        int lowerSupportDag = supportStory > 0
                            ? FindAnyNearestStoryBeamDag(supportStory - 1, locXZ)
                            : FindAnyNearestGroundPostDag(graph, locXZ);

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

            // Betonarme (6.40m / 4 hucre) ve Celik (8.00m / 5 hucre) ana kat kirisleri
            int maxBeamCells = steel ? 5 : 4;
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
                            parentA, parentB, beamDiam, steel,
                            outElements, outMacroVolumes, outDagEmits, outDagEdges);

                        if (!steel)
                        {
                            for (int vxShor = segA; vxShor <= segB; vxShor++)
                            {
                                if ((uint)vxShor < VertexDim && _shoringGridDag[vz * VertexDim + vxShor] >= 0)
                                {
                                    AddDagEdge(outDagEdges, _shoringGridDag[vz * VertexDim + vxShor], girderDag);
                                }
                            }
                        }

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
                            parentA, parentB, beamDiam, steel,
                            outElements, outMacroVolumes, outDagEmits, outDagEdges);

                        if (!steel)
                        {
                            for (int vzShor = segA; vzShor <= segB; vzShor++)
                            {
                                if ((uint)vzShor < VertexDim && _shoringGridDag[vzShor * VertexDim + vx] >= 0)
                                {
                                    AddDagEdge(outDagEdges, _shoringGridDag[vzShor * VertexDim + vx], joistDag);
                                }
                            }
                        }

                        for (int k = segA; k < segB; k++) _vertBeamDag[k * VertexDim + vx] = joistDag;
                        segA = segB;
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

            // Doseme plaklari (Betonarme tabliye / Oluklu celik deck panelleri — 1.60m moduler paneller)
            float deckThick = steel ? SteelDeckThicknessM : ConcreteSlabThicknessM;
            float slabY = deckY + beamDiam * 0.5f + deckThick * 0.5f;
            const float panelGap = 0.01f;
            Vector3 rightW = Vector3.Transform(Vector3.UnitX, qYaw);
            Vector3 fwdW = Vector3.Transform(Vector3.UnitZ, qYaw);
            Quaternion rotEdgeX = CreateBasisRotation(fwdW, rightW, Vector3.UnitY);
            Quaternion rotEdgeZ = CreateBasisRotation(rightW, fwdW, Vector3.UnitY);
            Quaternion rebarRotX = CreateFromToUp(rightW);
            Quaternion rebarRotZ = CreateFromToUp(fwdW);

            for (int gz = minGz; gz <= maxGz; gz++)
            {
                float z0 = (gz + graph.GridOriginZ) * cellM + panelGap * 0.5f;
                float z1 = z0 + cellM - panelGap;
                float zMid = (z0 + z1) * 0.5f;
                float panelDepth = z1 - z0;

                for (int gx = minGx; gx <= maxGx; gx++)
                {
                    int cIdx = gz * GridDim + gx;
                    if (_floorCellMask[cIdx] == 0 || _stairCutMask[cIdx] != 0) continue;

                    float bayLeftX = (gx + graph.GridOriginX) * cellM;
                    float bayRightX = bayLeftX + cellM;
                    ClipFloorCellForChamfer(_floorCellChamfer[cIdx], gz, graph.GridOriginZ, cellM, z0, z1, ref bayLeftX, ref bayRightX);
                    float panelW = (bayRightX - bayLeftX) - panelGap;
                    if (panelW < 0.20f) continue;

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
            List<DagEdgePair> outDagEdges)
        {
            Vector2 worldA = graph.LocalToWorldXZ(localA);
            Vector2 worldB = graph.LocalToWorldXZ(localB);
            Vector2 deltaW = worldB - worldA;
            float len = deltaW.Length();
            Vector3 dirW3 = len > 1e-4f ? new Vector3(deltaW.X / len, 0f, deltaW.Y / len) : Vector3.UnitX;
            Quaternion rot = CreateFromToUp(dirW3);

            float rad = beamDiam * 0.5f;
            Vector2 midW = (worldA + worldB) * 0.5f;
            Vector3 worldPos = new Vector3(midW.X, deckY, midW.Y);
            Vector3 he = new Vector3(rad, len * 0.5f, rad);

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

            if (!steel)
            {
                float propLen = MathF.Max(0.80f, terraceY - lowerFloorY);
                float propMidY = lowerFloorY + propLen * 0.5f;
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
                            : FindAnyNearestGroundPostDag(graph, locXZ);
                        if (lowerSupportDag < 0) lowerSupportDag = FindNearestFoundationSlabDag(graph, locXZ);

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

            // Ic teras tavan ana kirisleri (seyrek 4/5 hucre adimli)
            int maxBeamCells = steel ? 5 : 4;
            DagRequiredTool roofTool = steel ? DagRequiredTool.SteelBeamAndWrench : DagRequiredTool.ConcretePourBucket;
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
                            parentA, parentB, beamDiam, steel,
                            outElements, outMacroVolumes, outDagEmits, outDagEdges);
                        for (int k = segA; k < segB; k++) _horizBeamDag[vz * GridDim + k] = gDag;
                        segA = segB;
                    }
                }
            }

            // Enine teras cati tali kirisleri (3.20m / her cift vx hattinda -> tum 1.60m tabliyeler en az 1 kirise temas eder!)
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
                            parentA, parentB, beamDiam, steel,
                            outElements, outMacroVolumes, outDagEmits, outDagEdges);
                        for (int k = segA; k < segB; k++) _vertBeamDag[k * VertexDim + vx] = vDag;
                        segA = segB;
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

            // Monolitik teras plağı (ConcreteSlabDeck — 0 ahsap besik mertek)
            const float panelGap = 0.01f;
            Vector3 rightW = Vector3.Transform(Vector3.UnitX, qYaw);
            Vector3 fwdW = Vector3.Transform(Vector3.UnitZ, qYaw);
            Quaternion rotEdgeX = CreateBasisRotation(fwdW, rightW, Vector3.UnitY);
            Quaternion rotEdgeZ = CreateBasisRotation(rightW, fwdW, Vector3.UnitY);
            Quaternion rebarRotX = CreateFromToUp(rightW);
            Quaternion rebarRotZ = CreateFromToUp(fwdW);

            for (int gz = minGz; gz <= maxGz; gz++)
            {
                float z0 = (gz + graph.GridOriginZ) * cellM + panelGap * 0.5f;
                float z1 = z0 + cellM - panelGap;
                float zMid = (z0 + z1) * 0.5f;
                float panelDepth = z1 - z0;

                for (int gx = minGx; gx <= maxGx; gx++)
                {
                    int cIdx = gz * GridDim + gx;
                    if (_floorCellMask[cIdx] == 0 || _stairCutMask[cIdx] != 0) continue;
                    float x0 = (gx + graph.GridOriginX) * cellM + panelGap * 0.5f;
                    float x1 = x0 + cellM - panelGap;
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

                int pSegs = lenW > 3.20f ? System.Math.Max(2, (int)MathF.Ceiling(lenW / 3.20f)) : 1;
                float segLen = lenW / pSegs;
                int plateDag = GetBayPlateDagId(bay.BayId);
                if (plateDag < 0) plateDag = FindAnyNearestStoryBeamDag(topStory, (bay.LocalA + bay.LocalB) * 0.5f);

                for (int s = 0; s < pSegs; s++)
                {
                    Vector2 segMid = Vector2.Lerp(bay.WorldA, bay.WorldB, (s + 0.5f) / pSegs);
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
                int segCount = glog.LengthM > 2.60f
                    ? System.Math.Max(2, (int)MathF.Ceiling(glog.LengthM / 2.40f))
                    : 1;
                float segLen = glog.LengthM / segCount;
                Vector3 he = new Vector3(WallThicknessM * 0.45f, segLen * 0.5f, diam * 0.5f);

                int firstSegDag = -1;
                int lastSegDag = -1;
                for (int seg = 0; seg < segCount; seg++)
                {
                    float offsetAlong = ((seg + 0.5f) / segCount - 0.5f) * glog.LengthM;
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
            float tieDiam = steel ? beamDiam : DefaultTieBeamDiameterM;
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

            const int maxTieCells = 2;
            EmitAtticTieBeamAxisPass(graph, topStory, eaveY, minGx, maxGx, minGz, maxGz, tieDiam, tieRad, alongZ: false, maxSegCells: maxTieCells, outElements, outMacroVolumes, outDagEmits, outDagEdges);
            EmitAtticTieBeamAxisPass(graph, topStory, eaveY, minGx, maxGx, minGz, maxGz, tieDiam, tieRad, alongZ: true, maxSegCells: maxTieCells, outElements, outMacroVolumes, outDagEmits, outDagEdges);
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
            bool alongZ,
            int maxSegCells,
            List<PlanElementEmit> outElements,
            List<PlannerMacroVolume> outMacroVolumes,
            List<StructuredPlanEmit> outDagEmits,
            List<DagEdgePair> outDagEdges)
        {
            float cellM = ModularBuildingPlanGraph.HalfModuleM;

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
                                Quaternion rot = CreateFromToUp(new Vector3(dW.X / len, 0f, dW.Y / len));
                                Vector3 pos = new Vector3((wA.X + wB.X) * 0.5f, eaveY, (wA.Y + wB.Y) * 0.5f);
                                Vector3 he = new Vector3(tieRad, len * 0.5f, tieRad);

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
                                    DagLayer.L2b_FloorBeamOrPlate, DagRequiredTool.TimberLog, 0, 0f, false);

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
                                Quaternion rot = CreateFromToUp(new Vector3(dW.X / len, 0f, dW.Y / len));
                                Vector3 pos = new Vector3((wA.X + wB.X) * 0.5f, eaveY, (wA.Y + wB.Y) * 0.5f);
                                Vector3 he = new Vector3(tieRad, len * 0.5f, tieRad);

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
                                    DagLayer.L2b_FloorBeamOrPlate, DagRequiredTool.TimberLog, 0, 0f, false);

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

        // ==================== GERIYE DONUK LEGACY EMIT YARDIMCILARI ====================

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
            ref int bayIdCounter,
            List<PlanElementEmit> outElements,
            List<PlanOpeningEmit> outOpenings)
        {
            Vector2 delta = pB - pA;
            float totalLen = delta.Length();
            if (totalLen < 0.40f) return;

            Vector3 dir3 = new Vector3(delta.X / totalLen, 0f, delta.Y / totalLen);
            Vector3 normal = Vector3.Normalize(Vector3.Cross(dir3, Vector3.UnitY));
            Quaternion rot = CreateBasisRotation(normal, dir3, Vector3.UnitY);

            int bayId = bayIdCounter++;
            if (hasDoor)
            {
                float dSpan = HousePlanGraph.Clamp(doorWidthM > 0.2f ? doorWidthM : 1.32f, 1.24f, MathF.Max(1.24f, totalLen - 0.50f));
                Vector2 mid = (pA + pB) * 0.5f;
                outOpenings.Add(new PlanOpeningEmit
                {
                    WallBayId = bayId,
                    StoryIndex = storyIndex,
                    BaseCenter = new Vector3(mid.X, storyBaseY, mid.Y),
                    Rotation = rot,
                    SpanM = dSpan,
                    IsWindow = false
                });
            }
            else if (windowCount > 0 && totalLen >= 2.0f)
            {
                Vector2 mid = (pA + pB) * 0.5f;
                outOpenings.Add(new PlanOpeningEmit
                {
                    WallBayId = bayId,
                    StoryIndex = storyIndex,
                    BaseCenter = new Vector3(mid.X, storyBaseY + 0.85f, mid.Y),
                    Rotation = rot,
                    SpanM = 1.24f,
                    IsWindow = true
                });
            }

            int courses = System.Math.Max(2, (int)MathF.Floor((storyHeightM - 0.25f) / CourseHeightM));
            for (int c = 0; c < courses; c++)
            {
                float courseY = storyBaseY + (c + 0.5f) * CourseHeightM;
                float relY = courseY - storyBaseY;
                if (hasDoor && relY <= 2.26f) continue;

                int segs = totalLen > 3.40f ? System.Math.Max(2, (int)MathF.Ceiling(totalLen / 2.40f)) : 1;
                float segLen = totalLen / segs;
                for (int s = 0; s < segs; s++)
                {
                    Vector2 mid = Vector2.Lerp(pA, pB, (s + 0.5f) / segs);
                    outElements.Add(new PlanElementEmit
                    {
                        Kind = PlanElementKind.WallLog,
                        Stage = PlanBuildStage.Stage2_Walls,
                        StoryIndex = storyIndex,
                        WallBayId = bayId,
                        Position = new Vector3(mid.X, courseY, mid.Y),
                        Rotation = rot,
                        LengthM = segLen,
                        DiameterM = CourseHeightM,
                        HalfExtents = new Vector3(WallThicknessM * 0.5f, segLen * 0.5f, CourseHeightM * 0.5f),
                        IsGrounded = storyIndex == 0 && c == 0,
                        IsBuiltLocked = isLocked
                    });
                }
            }
        }

        private static void EmitSegmentedGirderBeam(
            Vector2 pA,
            Vector2 pB,
            float y,
            int storyIndex,
            bool isLocked,
            float beamDiam,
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
                    HalfExtents = new Vector3(beamDiam * 0.5f, segLen * 0.5f, beamDiam * 0.5f),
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
                        EmitSegmentedGirderBeam(clippedSegs[k].A, clippedSegs[k].B, deckY, s - 1, false, beamDiam, outElements);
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

            // HousePlanGraph.RoofRafters -> PlanRafterSpec alanlari: EavePos ve RidgePos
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
                ModularPostSpec post = graph.Posts[i];
                int vx = (int)MathF.Round(post.LocalXZ.X / cellM - graph.GridOriginX);
                int vz = (int)MathF.Round(post.LocalXZ.Y / cellM - graph.GridOriginZ);
                if ((uint)vx < VertexDim && (uint)vz < VertexDim)
                {
                    int dag = GetPostDagForStory(i, story, postCount);
                    if (dag >= 0)
                    {
                        _vertPostDag[vz * VertexDim + vx] = dag;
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
