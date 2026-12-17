#nullable enable
using System;
using System.Collections.Generic;
using System.Numerics;
using Math = System.Math;

namespace Stratocraft.Core.Construction
{
    /// <summary>
    /// 3. Ekol: Tas &amp; Tugla Yigma Kagir (StoneMasonry) plan ureticisi (Faz 3.3 / Paket 3B).
    /// - >= 0.60m derin temel hendegi (DagLayer.L0_FoundationPit, PlannedEmbedDepthM = 0.65m) + zemine oturan tas taban pabucu &amp; Quoin kose kilit bloklari (IsGrounded = true).
    /// - RunningBond sasirtmali moduler tas/tugla duvar siralari (~0.80m x 0.34m x 0.36m).
    /// - Genis acikliklarda (> 1.60m veya > 2.20m genis kemer portal): once gecici WoodenArchCentering kemer kalibi,
    ///   ustunde kavisli ArchVoussoir kemer taslari ve tepe noktasinda ArchKeystone kilit tasi.
    /// - Kat ustu RingBeam hatil, cok katli doseme, 1x2 Staircase13Step &amp; 1x1 VerticalLadderHatch ve kiremit/ahsap cati (0 B GC).
    /// </summary>
    public sealed class MasonryPlanEmitter : IBuildingSchoolPlanEmitter
    {
        public const float FoundationTrenchDepthM = 0.65f;
        public const float BlockLengthM = 0.80f;
        public const float HalfBlockLengthM = 0.40f;
        public const float CourseHeightM = 0.33f;
        public const float WallThicknessM = 0.40f;
        public const float QuoinHalfWidthM = 0.20f;
        public const float ArchMinSpanM = 1.60f;
        public const float WideArchThresholdM = 2.20f;
        public const float CenteringFrameDiameterM = 0.14f;
        public const float DefaultBeamDiameterM = CanonicalCarpentrySpec.BeamDiameterM;
        public const float DefaultTieBeamDiameterM = CanonicalCarpentrySpec.TieBeamDiameterM;
        public const float DefaultRafterDiameterM = CanonicalCarpentrySpec.RafterDiameterM;

        private const int GridDim = ModularBuildingPlanGraph.GridDim;
        private const int VertexDim = ModularBuildingPlanGraph.VertexDim;
        private const int CellsPerStory = GridDim * GridDim;
        private const int HorizEdgesPerStory = GridDim * VertexDim;
        private const int VertEdgesPerStory = VertexDim * GridDim;
        private const int VerticesPerStory = VertexDim * VertexDim;
        private const int StairStepCount = 13;

        public BuildingSchoolPlanKind School => BuildingSchoolPlanKind.StoneMasonry;

        // ==================== EMITMODULAR 0-GC ON-TAHSISLI TAMPONLAR ====================
        private int[] _postDagIds = new int[128];
        private int[] _postPitDagIds = new int[128];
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
        // GERIYE DONUK UYUMLU HOUSEPLANGRAPH YAYIMI (YIGMA KAGIR)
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
            if (graph == null || graph.Vertices.Count == 0) return;

            for (int i = 0; i < graph.Columns.Count; i++)
            {
                var col = graph.Columns[i];
                float h = (col.TopY - col.BaseY) + FoundationTrenchDepthM;
                float cy = (col.BaseY - FoundationTrenchDepthM) + h * 0.5f;
                outElements.Add(new PlanElementEmit
                {
                    Kind = PlanElementKind.Post,
                    Stage = PlanBuildStage.Stage1_Posts,
                    StoryIndex = 0,
                    WallBayId = 0,
                    Position = new Vector3(col.PositionXZ.X, cy, col.PositionXZ.Y),
                    Rotation = Quaternion.Identity,
                    LengthM = h,
                    DiameterM = QuoinHalfWidthM * 2f,
                    HalfExtents = new Vector3(QuoinHalfWidthM, h * 0.5f, QuoinHalfWidthM),
                    IsGrounded = true,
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
                    var edge = graph.ExteriorEdges[e];
                    if (edge.VertexA < 0 || edge.VertexA >= graph.Vertices.Count ||
                        edge.VertexB < 0 || edge.VertexB >= graph.Vertices.Count) continue;

                    Vector2 pA = graph.Vertices[edge.VertexA].Position;
                    Vector2 pB = graph.Vertices[edge.VertexB].Position;
                    bool hasDoorOnStory = (s == 0) && edge.HasDoor;
                    EmitLegacyMasonryWallWithOpenings(
                        pA, pB,
                        storyBaseY, graph.StoryHeightM, s,
                        hasDoorOnStory, edge.DoorWidthM, edge.WindowCount,
                        edge.IsBuiltLocked, ref bayId, outElements, outOpenings);
                }

                float topBeamY = storyBaseY + graph.StoryHeightM;
                for (int e = 0; e < graph.ExteriorEdges.Count; e++)
                {
                    var edge = graph.ExteriorEdges[e];
                    if (edge.VertexA < 0 || edge.VertexA >= graph.Vertices.Count ||
                        edge.VertexB < 0 || edge.VertexB >= graph.Vertices.Count) continue;

                    EmitSegmentedRingBeam(
                        graph.Vertices[edge.VertexA].Position,
                        graph.Vertices[edge.VertexB].Position,
                        topBeamY, s, edge.IsBuiltLocked, outElements);
                }
            }

            for (int iw = 0; iw < graph.InteriorWalls.Count; iw++)
            {
                var wall = graph.InteriorWalls[iw];
                if (wall.StoryIndex >= graph.StoryCount) continue;
                float baseY = graph.BaseGroundY + wall.StoryIndex * graph.StoryHeightM;
                EmitLegacyMasonryWallWithOpenings(
                    wall.Start, wall.End,
                    baseY, graph.StoryHeightM, wall.StoryIndex,
                    wall.HasDoor, wall.DoorWidthM, windowCount: 0,
                    isLocked: false, ref bayId, outElements, outOpenings);
            }

            if (!graph.IsPolygonClosed || graph.Vertices.Count < 3)
            {
                return;
            }

            EmitLegacyInteriorFloorAndRoof(graph, fAxis, rAxis, outElements, outCoverageZones);
        }

        // =========================================================================
        // KANONIK MODULER TAS & TUGLA YIGMA URETICISI (FAZ 3.3 — 0-GC, TAM DAG)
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

            Quaternion qYaw = Quaternion.CreateFromAxisAngle(Vector3.UnitY, graph.PrimaryYawRad);
            _storyBeamCount = 0;
            _ridgeSegCount = 0;
            _rafterSegCount = 0;

            int postCount = graph.Posts.Count;
            EnsureIntCapacity(ref _postDagIds, postCount);
            EnsureIntCapacity(ref _postPitDagIds, postCount);
            Array.Fill(_postDagIds, -1, 0, postCount);
            Array.Fill(_postPitDagIds, -1, 0, postCount);
            Array.Fill(_vertPostDag, -1, 0, VerticesPerStory);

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

            // 1) Yigma kagirde duvar kose diregi (Post) YOKTUR; yalnizca genis salon/veranda payandalari (MasonryPier) temel + ayak alir
            for (int i = 0; i < postCount; i++)
            {
                ModularPostSpec post = graph.Posts[i];
                if ((post.Roles & (PostRoleFlags.InteriorGridSupport | PostRoleFlags.PorchColumn)) == 0)
                {
                    _postPitDagIds[i] = -1;
                    _postDagIds[i] = -1;
                    continue;
                }

                float embedDepth = post.IsGrounded
                    ? MathF.Max(FoundationTrenchDepthM, post.PlannedEmbedDepthM)
                    : 0f;

                int pitDagId = -1;
                if (post.IsGrounded)
                {
                    pitDagId = AppendVirtualDagNode(
                        outDagEmits,
                        DagLayer.L0_FoundationPit,
                        PlanElementKind.MasonryPier,
                        DagRequiredTool.Shovel,
                        storyIndex: post.MinStory,
                        wallBayId: 0,
                        courseIndex: 0,
                        worldPosition: new Vector3(post.WorldXZ.X, post.GroundY, post.WorldXZ.Y),
                        targetLengthM: embedDepth,
                        plannedEmbedDepthM: embedDepth,
                        needsPostGrooveOrMortise: false);
                }

                float topY = post.TopY;
                float baseY = post.IsGrounded ? (post.GroundY - embedDepth) : post.BaseY;
                float len = MathF.Max(0.50f, topY - baseY);
                float midY = baseY + len * 0.5f;
                Vector3 pierPos = new Vector3(post.WorldXZ.X, midY, post.WorldXZ.Y);
                Vector3 pierHe = new Vector3(QuoinHalfWidthM, len * 0.5f, QuoinHalfWidthM);

                int pierDagId = AppendPhysicalElementAndDag(
                    outElements,
                    outDagEmits,
                    new PlanElementEmit
                    {
                        Kind = PlanElementKind.MasonryPier,
                        Stage = PlanBuildStage.Stage1_Posts,
                        StoryIndex = post.MinStory,
                        WallBayId = 0,
                        Position = pierPos,
                        Rotation = qYaw,
                        LengthM = len,
                        DiameterM = QuoinHalfWidthM * 2f,
                        HalfExtents = pierHe,
                        IsGrounded = post.IsGrounded,
                        IsBuiltLocked = post.IsBuiltLocked
                    },
                    DagLayer.L1_Post,
                    DagRequiredTool.MasonryBlockAndMortar,
                    courseIndex: 0,
                    plannedEmbedDepthM: embedDepth,
                    needsPostGrooveOrMortise: false);

                outMacroVolumes.Add(new PlannerMacroVolume
                {
                    Position = pierPos,
                    Rotation = qYaw,
                    HalfExtents = pierHe,
                    Kind = PlanElementKind.MasonryPier,
                    Stage = PlanBuildStage.Stage1_Posts,
                    StoryIndex = post.MinStory,
                    IsCylinder = false
                });

                if (pitDagId >= 0)
                {
                    AddDagEdge(outDagEdges, pitDagId, pierDagId);
                }

                _postPitDagIds[i] = pitDagId;
                _postDagIds[i] = pierDagId;

                int vx = (int)MathF.Round(post.LocalXZ.X / cellM - graph.GridOriginX);
                int vz = (int)MathF.Round(post.LocalXZ.Y / cellM - graph.GridOriginZ);
                if ((uint)vx < VertexDim && (uint)vz < VertexDim)
                {
                    _vertPostDag[vz * VertexDim + vx] = pierDagId;
                }
            }

            // 2) Kat kat bottom-up insa: Yigma kagir duvar siralari + kemer + hatil + doseme/merdiven
            int maxStoryLoop = graph.StoryCount;
            for (int i = 0; i < graph.WallBays.Count; i++)
            {
                if (graph.WallBays[i].StoryIndex + 1 > maxStoryLoop)
                {
                    maxStoryLoop = graph.WallBays[i].StoryIndex + 1;
                }
            }

            for (int story = 0; story < maxStoryLoop; story++)
            {
                if (hasOccupiedRoom && story >= 1 && story < graph.StoryCount)
                {
                    EmitModularStoryFloorDeckAndStairs(
                        graph, story, qYaw,
                        outElements, outCoverageZones, outMacroVolumes, outDagEmits, outDagEdges);
                }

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

                    int postDagA = (uint)bay.PostIndexA < (uint)postCount ? _postDagIds[bay.PostIndexA] : -1;
                    int postDagB = (uint)bay.PostIndexB < (uint)postCount ? _postDagIds[bay.PostIndexB] : -1;

                    Vector2 midW = (bay.WorldA + bay.WorldB) * 0.5f;
                    int baySupportDagId;
                    if (bay.StoryIndex == 0)
                    {
                        // >= 0.60m derin temel hendegi (Stage0_DigPit, L0_FoundationPit)
                        baySupportDagId = AppendVirtualDagNode(
                            outDagEmits,
                            DagLayer.L0_FoundationPit,
                            PlanElementKind.MasonryWallBlock,
                            DagRequiredTool.Shovel,
                            storyIndex: 0,
                            wallBayId: bay.BayId,
                            courseIndex: 0,
                            worldPosition: new Vector3(midW.X, bayBaseY, midW.Y),
                            targetLengthM: lenW,
                            plannedEmbedDepthM: FoundationTrenchDepthM,
                            needsPostGrooveOrMortise: false);
                    }
                    else
                    {
                        Vector2 midLocal = (bay.LocalA + bay.LocalB) * 0.5f;
                        baySupportDagId = FindSupportingStoryBeamDag(bay.StoryIndex - 1, midLocal, 0.75f);
                        if (baySupportDagId < 0)
                        {
                            baySupportDagId = FindAnyNearestStoryBeamDag(bay.StoryIndex - 1, midLocal);
                        }
                    }

                    int topSegCount = EmitMasonryWallBayCoursesAndArches(
                        in bay,
                        storyBaseY,
                        graph.StoryHeightM,
                        bayBaseY,
                        baySupportDagId,
                        postDagA,
                        postDagB,
                        dirW2,
                        dirW3,
                        wallNormal,
                        blockRot,
                        outElements,
                        outOpenings,
                        outMacroVolumes,
                        outDagEmits,
                        outDagEdges);

                    // Kat ustu ahsap/demir RingBeam hatil (L2b_FloorBeamOrPlate)
                    float clearSpan = MathF.Max(0.30f, lenW - (QuoinHalfWidthM * 2f));
                    Vector3 platePos = new Vector3(midW.X, topBeamY, midW.Y);
                    Vector3 plateHe = new Vector3(WallThicknessM * 0.44f, lenW * 0.5f, 0.11f);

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
                            LengthM = clearSpan > 0.30f ? lenW : 0.30f,
                            DiameterM = DefaultBeamDiameterM,
                            HalfExtents = plateHe,
                            IsGrounded = false,
                            IsBuiltLocked = bay.IsBuiltLocked
                        },
                        DagLayer.L2b_FloorBeamOrPlate,
                        DagRequiredTool.TimberLog,
                        courseIndex: 0,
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

                    AddDagEdge(outDagEdges, postDagA, plateDagId);
                    AddDagEdge(outDagEdges, postDagB, plateDagId);
                    if (topSegCount > 0)
                    {
                        for (int k = 0; k < topSegCount; k++)
                        {
                            AddDagEdge(outDagEdges, _prevWallSegDag[k], plateDagId);
                        }
                    }
                    else
                    {
                        AddDagEdge(outDagEdges, baySupportDagId, plateDagId);
                    }

                    if ((uint)bay.BayId < (uint)_bayPlateDagIds.Length)
                    {
                        _bayPlateDagIds[bay.BayId] = plateDagId;
                    }
                    RecordStoryBeam(bay.StoryIndex, bay.BayId, plateDagId, bay.LocalA, bay.LocalB, topBeamY);
                }

                if (hasOccupiedRoom && story == 0)
                {
                    EmitModularGroundFloorDeck(
                        graph, qYaw,
                        outElements, outCoverageZones, outMacroVolumes, outDagEmits, outDagEdges);
                }
            }

            // 3) Cati cercevesi (Attic TieBeams -> KingPosts -> Ridge -> Rafter -> Kiremit/Ahsap RoofPlank -> RidgeCap)
            if (hasOccupiedRoom && roofResult != null)
            {
                EmitModularRoofFraming(
                    graph, roofResult, qYaw,
                    outElements, outCoverageZones, outMacroVolumes, outDagEmits, outDagEdges);
            }
        }

        private int EmitMasonryWallBayCoursesAndArches(
            in ModularWallBay bay,
            float storyBaseY,
            float storyHeightM,
            float bayBaseY,
            int baySupportDagId,
            int postDagA,
            int postDagB,
            Vector2 dirW2,
            Vector3 dirW3,
            Vector3 wallNormal,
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
            const float beamHalfH = 0.11f;

            WallOpeningKind opening = bay.Opening;
            if (bay.EdgeKind == ModularEdgeKind.OpenPortal)
            {
                opening = WallOpeningKind.WideArchPortal;
            }

            bool hasOpening = opening != WallOpeningKind.Solid;
            bool hasSplitOpening = false;
            float openT0 = 0f;
            float openT1 = 1f;
            float openSpanM = MathF.Max(0.60f, spanM - 2f * QuoinHalfWidthM);

            if (opening == WallOpeningKind.Door ||
                opening == WallOpeningKind.SingleWindow ||
                opening == WallOpeningKind.DoubleWindow)
            {
                float halfW = opening switch
                {
                    WallOpeningKind.DoubleWindow => 1.00f, // 2.00m (> 1.60m -> Kemer!)
                    WallOpeningKind.Door => 0.74f,         // 1.48m kapi
                    _ => 0.62f                             // 1.24m pencere
                };
                if (spanM >= 2.20f && (spanM * 0.5f - halfW > QuoinHalfWidthM + 0.12f))
                {
                    hasSplitOpening = true;
                    openT0 = 0.5f - halfW / spanM;
                    openT1 = 0.5f + halfW / spanM;
                    openSpanM = halfW * 2f;
                }
                else
                {
                    float inset = MathF.Min(QuoinHalfWidthM + 0.04f, spanM * 0.14f);
                    openT0 = inset / spanM;
                    openT1 = 1f - openT0;
                    openSpanM = MathF.Max(0.60f, spanM - 2f * inset);
                }
            }
            else if (opening == WallOpeningKind.WideArchPortal)
            {
                float inset = MathF.Min(QuoinHalfWidthM + 0.04f, spanM * 0.14f);
                openT0 = inset / spanM;
                openT1 = 1f - openT0;
                openSpanM = MathF.Max(0.60f, spanM - 2f * inset);
            }

            bool isWinOpening = opening == WallOpeningKind.SingleWindow || opening == WallOpeningKind.DoubleWindow;
            bool isArchOpening = hasOpening && (opening == WallOpeningKind.WideArchPortal || openSpanM > ArchMinSpanM);
            float groundDeckTopOffset = bay.StoryIndex == 0
                ? 0.16f
                : (DefaultBeamDiameterM * 0.5f + CanonicalCarpentrySpec.PlankThicknessM);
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
                in bay, bayBaseY, storyTopY, doorFloorTopY, doorTopWorldY, winBottomY, winTopWorldY, dirW3, wallNormal,
                opening, hasSplitOpening, openT0, openT1, outMacroVolumes);

            // Duvar uclari kose direksiz koselerde tam birlesir; sadece ic payanda varsa payanda eni kadar iceriden baslar
            float insetA = (postDagA >= 0 && spanM > 0.85f) ? (QuoinHalfWidthM / spanM) : 0f;
            float insetB = (postDagB >= 0 && spanM > 0.85f) ? (QuoinHalfWidthM / spanM) : 0f;
            float wallTMin = insetA;
            float wallTMax = 1f - insetB;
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
            float archRadius = openSpanM * 0.5f;
            float archRise = isArchOpening ? MathF.Min(0.68f, MathF.Max(0.36f, archRadius * 0.48f)) : 0f;
            float archSpringY = isArchOpening
                ? MathF.Max(isWinOpening ? (doorFloorTopY + 1.35f) : (doorFloorTopY + 1.82f), openingTopY - archRise)
                : openingTopY;
            float archCrownTopY = isArchOpening
                ? MathF.Min(ceilingBottomY - 0.04f, archSpringY + archRise + CourseHeightM * 0.55f)
                : openingTopY;

            const float lintelBearingExt = 0.20f;
            float lintelMinT = hasOpening ? MathF.Max(wallTMin, openT0 - lintelBearingExt / MathF.Max(0.25f, spanM)) : openT0;
            float lintelMaxT = hasOpening ? MathF.Min(wallTMax, openT1 + lintelBearingExt / MathF.Max(0.25f, spanM)) : openT1;
            float lintelSpanM = MathF.Max(0.40f, (lintelMaxT - lintelMinT) * spanM);
            float lintelBottomY = openingTopY;
            float lintelTopY = MathF.Min(ceilingBottomY, lintelBottomY + CourseHeightM * 0.88f);
            float lintelCenterY = 0.5f * (lintelBottomY + lintelTopY);
            float lintelHalfH = MathF.Max(0.08f, (lintelTopY - lintelBottomY) * 0.5f);

            int centeringDag = -1;
            int keystoneDag = -1;
            bool emittedOpeningSupport = false;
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

                bool isGroundCourse = bay.StoryIndex == 0 && courseIdx == 0;
                bool staggerOdd = (courseIdx & 1) == 1;

                // Acikligin kemer / lento yuksekligine gelindiginde kalip + voussoir + kilit tasi (veya duz lento) uret
                if (hasOpening && !emittedOpeningSupport &&
                    courseTopY >= (isArchOpening ? archSpringY : lintelBottomY) - 0.005f)
                {
                    if (isArchOpening)
                    {
                        EmitArchAssembly(
                            in bay,
                            archSpringY,
                            openT0,
                            openT1,
                            openSpanM,
                            archRise,
                            dirW2,
                            dirW3,
                            wallNormal,
                            blockRot,
                            lastLeftJambDag >= 0 ? lastLeftJambDag : baySupportDagId,
                            lastRightJambDag >= 0 ? lastRightJambDag : baySupportDagId,
                            out centeringDag,
                            out keystoneDag,
                            outElements,
                            outMacroVolumes,
                            outDagEmits,
                            outDagEdges);
                    }
                    else
                    {
                        EmitFlatStoneLintel(
                            in bay,
                            lintelCenterY,
                            lintelHalfH,
                            lintelMinT,
                            lintelMaxT,
                            lintelSpanM,
                            blockRot,
                            lastLeftJambDag >= 0 ? lastLeftJambDag : baySupportDagId,
                            lastRightJambDag >= 0 ? lastRightJambDag : baySupportDagId,
                            out keystoneDag,
                            outElements,
                            outMacroVolumes,
                            outDagEmits,
                            outDagEdges);
                    }
                    emittedOpeningSupport = true;
                }

                bool overlapsFlatLintel = hasOpening && !isArchOpening &&
                    courseTopY > lintelBottomY + 0.001f &&
                    courseBotY < lintelTopY - 0.001f;
                bool inHoleY = hasOpening && !overlapsFlatLintel &&
                    courseTopY > openingBotY + 0.001f &&
                    courseBotY < (isArchOpening ? archCrownTopY : lintelBottomY) - 0.001f;

                int curCount = 0;
                if (overlapsFlatLintel)
                {
                    if (lintelMinT - wallTMin >= 0.03f)
                    {
                        EmitRunningBondInterval(
                            in bay, courseY, courseH, blockRot, courseIdx, staggerOdd,
                            wallTMin, lintelMinT, isGroundCourse,
                            baySupportDagId, postDagA, postDagB, centeringDag, keystoneDag,
                            prevCount, ref curCount,
                            out int lastLeftBlockDag, outElements, outDagEmits, outDagEdges);
                        if (lastLeftBlockDag >= 0) lastLeftJambDag = lastLeftBlockDag;
                    }

                    if (wallTMax - lintelMaxT >= 0.03f)
                    {
                        EmitRunningBondInterval(
                            in bay, courseY, courseH, blockRot, courseIdx, staggerOdd,
                            lintelMaxT, wallTMax, isGroundCourse,
                            baySupportDagId, postDagA, postDagB, centeringDag, keystoneDag,
                            prevCount, ref curCount,
                            out int lastRightBlockDag, outElements, outDagEmits, outDagEdges);
                        if (lastRightBlockDag >= 0) lastRightJambDag = lastRightBlockDag;
                    }

                    // Lento ustunde ayni siranin kalan ust bandini ([lintelTopY..courseTopY]) [lintelMinT..lintelMaxT] uzerinde kapat
                    if (courseTopY > lintelTopY + 0.015f)
                    {
                        float aboveBotY = MathF.Max(courseBotY, lintelTopY);
                        float fillH = courseTopY - aboveBotY;
                        float fillY = aboveBotY + fillH * 0.5f;
                        EmitRunningBondInterval(
                            in bay, fillY, fillH, blockRot, courseIdx + 1, !staggerOdd,
                            lintelMinT, lintelMaxT, isGroundCourse: false,
                            baySupportDagId, postDagA, postDagB, centeringDag, keystoneDag,
                            prevCount, ref curCount,
                            out _, outElements, outDagEmits, outDagEdges);
                    }
                }
                else if (inHoleY)
                {
                    if (hasSplitOpening)
                    {
                        EmitRunningBondInterval(
                            in bay, courseY, courseH, blockRot, courseIdx, staggerOdd,
                            wallTMin, openT0, isGroundCourse,
                            baySupportDagId, postDagA, postDagB, centeringDag, keystoneDag,
                            prevCount, ref curCount,
                            out int lastLeftBlockDag, outElements, outDagEmits, outDagEdges);
                        if (lastLeftBlockDag >= 0) lastLeftJambDag = lastLeftBlockDag;

                        EmitRunningBondInterval(
                            in bay, courseY, courseH, blockRot, courseIdx, staggerOdd,
                            openT1, wallTMax, isGroundCourse,
                            baySupportDagId, postDagA, postDagB, centeringDag, keystoneDag,
                            prevCount, ref curCount,
                            out int lastRightBlockDag, outElements, outDagEmits, outDagEdges);
                        if (lastRightBlockDag >= 0) lastRightJambDag = lastRightBlockDag;
                    }

                    if (isWinOpening && openingBotY - courseBotY >= 0.04f)
                    {
                        float sillH = MathF.Min(courseTopY, openingBotY) - courseBotY;
                        float sillY = courseBotY + sillH * 0.5f;
                        EmitRunningBondInterval(
                            in bay, sillY, sillH, blockRot, courseIdx, staggerOdd,
                            openT0, openT1, isGroundCourse,
                            baySupportDagId, postDagA, postDagB, centeringDag, keystoneDag,
                            prevCount, ref curCount,
                            out _, outElements, outDagEmits, outDagEdges);
                    }
                }
                else
                {
                    EmitRunningBondInterval(
                        in bay, courseY, courseH, blockRot, courseIdx, staggerOdd,
                        wallTMin, wallTMax, isGroundCourse,
                        baySupportDagId, postDagA, postDagB, centeringDag, keystoneDag,
                        prevCount, ref curCount,
                        out int lastFullDag, outElements, outDagEmits, outDagEdges);
                    if (lastFullDag >= 0 && courseTopY <= openingBotY + 0.01f)
                    {
                        lastLeftJambDag = lastFullDag;
                        lastRightJambDag = lastFullDag;
                    }
                }

                for (int s = 0; s < curCount; s++)
                {
                    _prevWallSegT0[s] = _curWallSegT0[s];
                    _prevWallSegT1[s] = _curWallSegT1[s];
                    _prevWallSegDag[s] = _curWallSegDag[s];
                }
                prevCount = curCount;
                courseBotY = courseTopY;
                courseIdx++;
            }

            if (hasOpening && !emittedOpeningSupport)
            {
                if (isArchOpening)
                {
                    EmitArchAssembly(
                        in bay,
                        archSpringY,
                        openT0, openT1, openSpanM, archRise,
                        dirW2, dirW3, wallNormal, blockRot,
                        lastLeftJambDag >= 0 ? lastLeftJambDag : baySupportDagId,
                        lastRightJambDag >= 0 ? lastRightJambDag : baySupportDagId,
                        out centeringDag, out keystoneDag,
                        outElements, outMacroVolumes, outDagEmits, outDagEdges);
                }
                else
                {
                    EmitFlatStoneLintel(
                        in bay,
                        lintelCenterY,
                        lintelHalfH,
                        lintelMinT, lintelMaxT, lintelSpanM, blockRot,
                        lastLeftJambDag >= 0 ? lastLeftJambDag : baySupportDagId,
                        lastRightJambDag >= 0 ? lastRightJambDag : baySupportDagId,
                        out keystoneDag,
                        outElements, outMacroVolumes, outDagEmits, outDagEdges);
                }
                if (prevCount == 0 && keystoneDag >= 0)
                {
                    _prevWallSegDag[0] = keystoneDag;
                    _prevWallSegT0[0] = lintelMinT;
                    _prevWallSegT1[0] = lintelMaxT;
                    prevCount = 1;
                }
            }

            return prevCount;
        }

        private void EmitRunningBondInterval(
            in ModularWallBay bay,
            float courseY,
            float courseHeightM,
            Quaternion blockRot,
            int courseIdx,
            bool staggerOdd,
            float tStart,
            float tEnd,
            bool isGroundCourse,
            int baySupportDagId,
            int postDagA,
            int postDagB,
            int centeringDag,
            int keystoneDag,
            int prevCount,
            ref int curCount,
            out int lastEmittedDag,
            List<PlanElementEmit> outElements,
            List<StructuredPlanEmit> outDagEmits,
            List<DagEdgePair> outDagEdges)
        {
            lastEmittedDag = -1;
            float distStartM = tStart * bay.SpanM;
            float distEndM = tEnd * bay.SpanM;
            float intervalLenM = distEndM - distStartM;
            if (intervalLenM < 0.12f) return;

            float cursorM = distStartM;
            int blockIdx = 0;

            while (cursorM < distEndM - 0.10f)
            {
                float targetStep = (staggerOdd && blockIdx == 0) ? HalfBlockLengthM : BlockLengthM;
                float nextCursorM = cursorM + targetStep;
                if (nextCursorM > distEndM || (distEndM - nextCursorM) < 0.22f)
                {
                    nextCursorM = distEndM;
                }

                float segLen = nextCursorM - cursorM;
                if (segLen < 0.12f) break;

                float segT0 = cursorM / bay.SpanM;
                float segT1 = nextCursorM / bay.SpanM;
                Vector2 wA = Vector2.Lerp(bay.WorldA, bay.WorldB, segT0);
                Vector2 wB = Vector2.Lerp(bay.WorldA, bay.WorldB, segT1);
                Vector2 midW = (wA + wB) * 0.5f;
                Vector3 worldPos = new Vector3(midW.X, courseY, midW.Y);
                Vector3 he = new Vector3(WallThicknessM * 0.5f, segLen * 0.5f, courseHeightM * 0.5f);

                int dagId = AppendPhysicalElementAndDag(
                    outElements,
                    outDagEmits,
                    new PlanElementEmit
                    {
                        Kind = PlanElementKind.MasonryWallBlock,
                        Stage = PlanBuildStage.Stage2_Walls,
                        StoryIndex = bay.StoryIndex,
                        WallBayId = bay.BayId,
                        Position = worldPos,
                        Rotation = blockRot,
                        LengthM = segLen,
                        DiameterM = courseHeightM,
                        HalfExtents = he,
                        IsGrounded = isGroundCourse,
                        IsBuiltLocked = bay.IsBuiltLocked
                    },
                    DagLayer.L2a_WallLog,
                    DagRequiredTool.MasonryBlockAndMortar,
                    courseIndex: courseIdx,
                    plannedEmbedDepthM: isGroundCourse ? FoundationTrenchDepthM : 0f,
                    needsPostGrooveOrMortise: false,
                    targetLengthOverrideM: segLen);

                bool linkedLower = false;
                if (courseIdx > 0 && prevCount > 0)
                {
                    for (int p = 0; p < prevCount; p++)
                    {
                        float ov0 = MathF.Max(segT0, _prevWallSegT0[p]);
                        float ov1 = MathF.Min(segT1, _prevWallSegT1[p]);
                        if (ov1 - ov0 > 0.03f)
                        {
                            AddDagEdge(outDagEdges, _prevWallSegDag[p], dagId);
                            linkedLower = true;
                        }
                    }
                }

                if (!linkedLower)
                {
                    if (keystoneDag >= 0)
                    {
                        AddDagEdge(outDagEdges, keystoneDag, dagId);
                    }
                    if (centeringDag >= 0 && keystoneDag < 0)
                    {
                        AddDagEdge(outDagEdges, centeringDag, dagId);
                    }
                    if (keystoneDag < 0 && centeringDag < 0)
                    {
                        AddDagEdge(outDagEdges, baySupportDagId, dagId);
                    }
                }

                if (blockIdx == 0 && postDagA >= 0 && segT0 <= 0.12f)
                {
                    AddDagEdge(outDagEdges, postDagA, dagId);
                }
                if (nextCursorM >= distEndM - 0.01f && postDagB >= 0 && segT1 >= 0.88f)
                {
                    AddDagEdge(outDagEdges, postDagB, dagId);
                }

                if (curCount < _curWallSegDag.Length)
                {
                    _curWallSegT0[curCount] = segT0;
                    _curWallSegT1[curCount] = segT1;
                    _curWallSegDag[curCount] = dagId;
                    curCount++;
                }

                lastEmittedDag = dagId;
                cursorM = nextCursorM;
                blockIdx++;
            }
        }

        private void EmitArchAssembly(
            in ModularWallBay bay,
            float springingY,
            float openT0,
            float openT1,
            float openSpanM,
            float archRiseM,
            Vector2 dirW2,
            Vector3 dirW3,
            Vector3 wallNormal,
            Quaternion blockRot,
            int leftJambDag,
            int rightJambDag,
            out int centeringDag,
            out int keystoneDag,
            List<PlanElementEmit> outElements,
            List<PlannerMacroVolume> outMacroVolumes,
            List<StructuredPlanEmit> outDagEmits,
            List<DagEdgePair> outDagEdges)
        {
            Vector2 openMidW = Vector2.Lerp(bay.WorldA, bay.WorldB, 0.5f * (openT0 + openT1));

            // 1) Gecici WoodenArchCentering ahsap kemer kalibi (ArchCenteringFrame, IsGrounded = false)
            Vector3 centeringPos = new Vector3(openMidW.X, springingY - 0.06f, openMidW.Y);
            Vector3 centeringHe = new Vector3(CenteringFrameDiameterM * 0.5f, openSpanM * 0.5f, 0.10f);

            centeringDag = AppendPhysicalElementAndDag(
                outElements,
                outDagEmits,
                new PlanElementEmit
                {
                    Kind = PlanElementKind.ArchCenteringFrame,
                    Stage = PlanBuildStage.Stage2_Walls,
                    StoryIndex = bay.StoryIndex,
                    WallBayId = bay.BayId,
                    Position = centeringPos,
                    Rotation = blockRot,
                    LengthM = openSpanM,
                    DiameterM = CenteringFrameDiameterM,
                    HalfExtents = centeringHe,
                    IsGrounded = false,
                    IsBuiltLocked = bay.IsBuiltLocked
                },
                DagLayer.L2a_WallLog,
                DagRequiredTool.ArchCenteringKit,
                courseIndex: 0,
                plannedEmbedDepthM: 0f,
                needsPostGrooveOrMortise: false);

            outMacroVolumes.Add(new PlannerMacroVolume
            {
                Position = centeringPos,
                Rotation = blockRot,
                HalfExtents = centeringHe,
                Kind = PlanElementKind.ArchCenteringFrame,
                Stage = PlanBuildStage.Stage2_Walls,
                StoryIndex = bay.StoryIndex,
                IsCylinder = false
            });

            AddDagEdge(outDagEdges, leftJambDag, centeringDag);
            AddDagEdge(outDagEdges, rightJambDag, centeringDag);

            // 2) Kavisli ArchVoussoir kemer taslari + tepe noktasinda ArchKeystone kilit tasi
            int halfCount = openSpanM >= WideArchThresholdM ? 3 : 2;
            int totalStones = halfCount * 2 + 1;
            float radius = openSpanM * 0.5f;

            int prevLeftVoussoirDag = leftJambDag;
            for (int k = 0; k < halfCount; k++)
            {
                int vDag = EmitSingleArchStone(
                    in bay, springingY, openMidW, dirW2, dirW3, wallNormal,
                    radius, archRiseM, k, totalStones, isKeystone: false,
                    centeringDag, prevLeftVoussoirDag, -1,
                    outElements, outMacroVolumes, outDagEmits, outDagEdges);
                if (vDag >= 0) prevLeftVoussoirDag = vDag;
            }

            int prevRightVoussoirDag = rightJambDag;
            for (int k = totalStones - 1; k > halfCount; k--)
            {
                int vDag = EmitSingleArchStone(
                    in bay, springingY, openMidW, dirW2, dirW3, wallNormal,
                    radius, archRiseM, k, totalStones, isKeystone: false,
                    centeringDag, prevRightVoussoirDag, -1,
                    outElements, outMacroVolumes, outDagEmits, outDagEdges);
                if (vDag >= 0) prevRightVoussoirDag = vDag;
            }

            // 3) Tepe noktasinda ArchKeystone (her iki yan voussoir + kalip tamamlaninca kilitlenir!)
            keystoneDag = EmitSingleArchStone(
                in bay, springingY, openMidW, dirW2, dirW3, wallNormal,
                radius, archRiseM, halfCount, totalStones, isKeystone: true,
                centeringDag, prevLeftVoussoirDag, prevRightVoussoirDag,
                outElements, outMacroVolumes, outDagEmits, outDagEdges);
        }

        private static int EmitSingleArchStone(
            in ModularWallBay bay,
            float springingY,
            Vector2 openMidW,
            Vector2 dirW2,
            Vector3 dirW3,
            Vector3 wallNormal,
            float radius,
            float archRiseM,
            int stoneIdx,
            int totalStones,
            bool isKeystone,
            int centeringDag,
            int parentDagA,
            int parentDagB,
            List<PlanElementEmit> outElements,
            List<PlannerMacroVolume> outMacroVolumes,
            List<StructuredPlanEmit> outDagEmits,
            List<DagEdgePair> outDagEdges)
        {
            float theta0 = MathF.PI * (1f - (float)stoneIdx / totalStones);
            float theta1 = MathF.PI * (1f - (float)(stoneIdx + 1) / totalStones);
            float thetaMid = 0.5f * (theta0 + theta1);

            float u0 = radius * MathF.Cos(theta0);
            float v0 = archRiseM * MathF.Sin(theta0);
            float u1 = radius * MathF.Cos(theta1);
            float v1 = archRiseM * MathF.Sin(theta1);
            float segArcLen = MathF.Max(0.28f, MathF.Sqrt((u1 - u0) * (u1 - u0) + (v1 - v0) * (v1 - v0)));

            float uMid = radius * MathF.Cos(thetaMid);
            float vMid = archRiseM * MathF.Sin(thetaMid);
            Vector2 posXZ = openMidW + dirW2 * uMid;
            Vector3 stonePos = new Vector3(posXZ.X, springingY + vMid + (isKeystone ? 0.04f : 0f), posXZ.Y);

            Vector3 tangent = Vector3.Normalize(
                dirW3 * (radius * MathF.Sin(thetaMid)) +
                Vector3.UnitY * (-archRiseM * MathF.Cos(thetaMid)));
            Vector3 radialUp = Vector3.Normalize(Vector3.Cross(wallNormal, tangent));
            Quaternion stoneRot = CreateBasisRotation(wallNormal, tangent, radialUp);

            float stoneThickHalf = isKeystone ? (WallThicknessM * 0.54f) : (WallThicknessM * 0.50f);
            float stoneHeightHalf = isKeystone ? (CourseHeightM * 0.62f) : (CourseHeightM * 0.50f);
            Vector3 he = new Vector3(stoneThickHalf, segArcLen * 0.5f, stoneHeightHalf);

            PlanElementKind stoneKind = isKeystone ? PlanElementKind.ArchKeystone : PlanElementKind.ArchVoussoirStone;
            int dagId = AppendPhysicalElementAndDag(
                outElements,
                outDagEmits,
                new PlanElementEmit
                {
                    Kind = stoneKind,
                    Stage = PlanBuildStage.Stage2_Walls,
                    StoryIndex = bay.StoryIndex,
                    WallBayId = bay.BayId,
                    Position = stonePos,
                    Rotation = stoneRot,
                    LengthM = segArcLen,
                    DiameterM = stoneHeightHalf * 2f,
                    HalfExtents = he,
                    IsGrounded = false,
                    IsBuiltLocked = bay.IsBuiltLocked
                },
                DagLayer.L2a_WallLog,
                DagRequiredTool.MasonryBlockAndMortar,
                courseIndex: isKeystone ? 99 : (80 + stoneIdx),
                plannedEmbedDepthM: 0f,
                needsPostGrooveOrMortise: false,
                targetLengthOverrideM: segArcLen);

            outMacroVolumes.Add(new PlannerMacroVolume
            {
                Position = stonePos,
                Rotation = stoneRot,
                HalfExtents = he,
                Kind = stoneKind,
                Stage = PlanBuildStage.Stage2_Walls,
                StoryIndex = bay.StoryIndex,
                IsCylinder = false
            });

            AddDagEdge(outDagEdges, centeringDag, dagId);
            AddDagEdge(outDagEdges, parentDagA, dagId);
            if (parentDagB >= 0) AddDagEdge(outDagEdges, parentDagB, dagId);
            return dagId;
        }

        private static void EmitFlatStoneLintel(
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
                    Kind = PlanElementKind.MasonryWallBlock,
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
                DagRequiredTool.MasonryBlockAndMortar,
                courseIndex: 50,
                plannedEmbedDepthM: 0f,
                needsPostGrooveOrMortise: false);

            outMacroVolumes.Add(new PlannerMacroVolume
            {
                Position = pos,
                Rotation = blockRot,
                HalfExtents = he,
                Kind = PlanElementKind.MasonryWallBlock,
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
            Vector3 wallNormal,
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

        private void EmitModularGroundFloorDeck(
            ModularBuildingPlanGraph graph,
            Quaternion qYaw,
            List<PlanElementEmit> outElements,
            List<PlanCoverageZoneSpec> outCoverageZones,
            List<PlannerMacroVolume> outMacroVolumes,
            List<StructuredPlanEmit> outDagEmits,
            List<DagEdgePair> outDagEdges)
        {
            float storyBaseY = graph.BaseGroundY;
            float cellM = ModularBuildingPlanGraph.HalfModuleM;

            Array.Clear(_floorCellMask, 0, CellsPerStory);
            Array.Clear(_floorCellChamfer, 0, CellsPerStory);
            Array.Fill(_horizBeamDag, -1, 0, HorizEdgesPerStory);
            Array.Fill(_vertBeamDag, -1, 0, VertEdgesPerStory);

            int minGx = GridDim, maxGx = -1, minGz = GridDim, maxGz = -1;
            for (int gz = 0; gz < GridDim; gz++)
            {
                for (int gx = 0; gx < GridDim; gx++)
                {
                    if (!graph.IsCellOccupiedLocalIndex(0, gx, gz)) continue;
                    int cIdx = gz * GridDim + gx;
                    _floorCellMask[cIdx] = 1;
                    _floorCellChamfer[cIdx] = graph.GetCellChamferLocalIndex(0, gx, gz);
                    if (gx < minGx) minGx = gx;
                    if (gx > maxGx) maxGx = gx;
                    if (gz < minGz) minGz = gz;
                    if (gz > maxGz) maxGz = gz;
                }
            }
            if (maxGx < minGx) return;

            const float sleeperDiam = 0.16f;
            float sleeperCenterY = storyBaseY + 0.035f;

            for (int vz = minGz; vz <= maxGz + 1; vz++)
            {
                bool isBoundaryOrGirder = vz == minGz || vz == maxGz + 1 || ((vz - minGz) & 1) == 0;
                if (!isBoundaryOrGirder) continue;
                int gx = minGx;
                while (gx <= maxGx)
                {
                    bool southOcc = vz > 0 && _floorCellMask[(vz - 1) * GridDim + gx] != 0;
                    bool northOcc = vz < GridDim && _floorCellMask[vz * GridDim + gx] != 0;
                    if (!(southOcc || northOcc)) { gx++; continue; }

                    int runStart = gx;
                    while (gx <= maxGx &&
                           ((vz > 0 && _floorCellMask[(vz - 1) * GridDim + gx] != 0) ||
                            (vz < GridDim && _floorCellMask[vz * GridDim + gx] != 0)))
                    {
                        gx++;
                    }
                    int runEnd = gx;

                    int segA = runStart;
                    while (segA < runEnd)
                    {
                        int segB = segA + 1;
                        Vector2 locA = new Vector2((segA + graph.GridOriginX) * cellM, (vz + graph.GridOriginZ) * cellM);
                        Vector2 locB = new Vector2((segB + graph.GridOriginX) * cellM, (vz + graph.GridOriginZ) * cellM);
                        Vector2 worldA = graph.LocalToWorldXZ(locA);
                        Vector2 worldB = graph.LocalToWorldXZ(locB);
                        Vector2 deltaW = worldB - worldA;
                        float len = deltaW.Length();
                        Vector3 dirW3 = len > 1e-4f ? new Vector3(deltaW.X / len, 0f, deltaW.Y / len) : Vector3.UnitX;
                        Quaternion rot = CreateFromToUp(dirW3);
                        Vector3 worldPos = new Vector3((worldA.X + worldB.X) * 0.5f, sleeperCenterY, (worldA.Y + worldB.Y) * 0.5f);
                        Vector3 he = new Vector3(sleeperDiam * 0.5f, len * 0.5f, sleeperDiam * 0.5f);

                        int beamDag = AppendPhysicalElementAndDag(
                            outElements, outDagEmits,
                            new PlanElementEmit
                            {
                                Kind = PlanElementKind.FloorBeam,
                                Stage = PlanBuildStage.Stage3_BeamsAndFloor,
                                StoryIndex = 0,
                                WallBayId = 0,
                                Position = worldPos,
                                Rotation = rot,
                                LengthM = len,
                                DiameterM = sleeperDiam,
                                HalfExtents = he,
                                IsGrounded = false,
                                IsBuiltLocked = false
                            },
                            DagLayer.L2b_FloorBeamOrPlate,
                            DagRequiredTool.TimberLog,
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
                            StoryIndex = 0,
                            IsCylinder = false
                        });

                        for (int k = segA; k < segB; k++) _horizBeamDag[vz * GridDim + k] = beamDag;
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
                    if (!(westOcc || eastOcc)) { gz++; continue; }

                    int runStart = gz;
                    while (gz <= maxGz &&
                           ((vx > 0 && _floorCellMask[gz * GridDim + (vx - 1)] != 0) ||
                            (vx < GridDim && _floorCellMask[gz * GridDim + vx] != 0)))
                    {
                        gz++;
                    }
                    int runEnd = gz;

                    int segA = runStart;
                    while (segA < runEnd)
                    {
                        int segB = segA + 1;
                        Vector2 locA = new Vector2((vx + graph.GridOriginX) * cellM, (segA + graph.GridOriginZ) * cellM);
                        Vector2 locB = new Vector2((vx + graph.GridOriginX) * cellM, (segB + graph.GridOriginZ) * cellM);
                        Vector2 worldA = graph.LocalToWorldXZ(locA);
                        Vector2 worldB = graph.LocalToWorldXZ(locB);
                        Vector2 deltaW = worldB - worldA;
                        float len = deltaW.Length();
                        Vector3 dirW3 = len > 1e-4f ? new Vector3(deltaW.X / len, 0f, deltaW.Y / len) : Vector3.UnitZ;
                        Quaternion rot = CreateFromToUp(dirW3);
                        Vector3 worldPos = new Vector3((worldA.X + worldB.X) * 0.5f, sleeperCenterY, (worldA.Y + worldB.Y) * 0.5f);
                        Vector3 he = new Vector3(sleeperDiam * 0.5f, len * 0.5f, sleeperDiam * 0.5f);

                        int beamDag = AppendPhysicalElementAndDag(
                            outElements, outDagEmits,
                            new PlanElementEmit
                            {
                                Kind = PlanElementKind.FloorBeam,
                                Stage = PlanBuildStage.Stage3_BeamsAndFloor,
                                StoryIndex = 0,
                                WallBayId = 0,
                                Position = worldPos,
                                Rotation = rot,
                                LengthM = len,
                                DiameterM = sleeperDiam,
                                HalfExtents = he,
                                IsGrounded = false,
                                IsBuiltLocked = false
                            },
                            DagLayer.L2b_FloorBeamOrPlate,
                            DagRequiredTool.TimberLog,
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
                            StoryIndex = 0,
                            IsCylinder = false
                        });

                        if (segA < GridDim && _horizBeamDag[segA * GridDim + System.Math.Min(vx, GridDim - 1)] >= 0)
                        {
                            AddDagEdge(outDagEdges, _horizBeamDag[segA * GridDim + System.Math.Min(vx, GridDim - 1)], beamDag);
                        }
                        for (int k = segA; k < segB; k++) _vertBeamDag[k * VertexDim + vx] = beamDag;
                        segA = segB;
                    }
                }
            }

            float xOrigin = (minGx + graph.GridOriginX) * cellM;
            float zOrigin = (minGz + graph.GridOriginZ) * cellM;
            float spanX = (maxGx - minGx + 1) * cellM;
            float spanZ = (maxGz - minGz + 1) * cellM;
            float plankWidth = CanonicalCarpentrySpec.PlankWidthM;
            float plankThick = CanonicalCarpentrySpec.PlankThicknessM;
            float rowPitch = CanonicalCarpentrySpec.FloorRowPitchM;
            float bayGap = CanonicalCarpentrySpec.FloorBaySeamGapM;
            float plankY = storyBaseY + 0.16f - plankThick * 0.5f;

            outCoverageZones.Add(new PlanCoverageZoneSpec
            {
                Stage = PlanBuildStage.Stage3_BeamsAndFloor,
                ElementKind = PlanElementKind.FloorPlank,
                Center = graph.LocalToWorld3D(new Vector3(xOrigin + spanX * 0.5f, plankY + 0.05f, zOrigin + spanZ * 0.5f)),
                Rotation = qYaw,
                HalfExtents = new Vector3(spanX * 0.48f, 0.20f, spanZ * 0.48f)
            });

            for (int row = 0; ; row++)
            {
                float sStart = row * rowPitch;
                float remain = spanZ - sStart;
                if (remain < 0.04f) break;

                float rowW = remain >= plankWidth ? plankWidth : remain;
                float zLo = zOrigin + sStart;
                float zHi = zLo + rowW;
                float zMid = zLo + rowW * 0.5f;

                int gzLo = System.Math.Clamp(minGz + (int)MathF.Floor((sStart + 1e-4f) / cellM), minGz, maxGz);
                int gzHi = System.Math.Clamp(minGz + (int)MathF.Floor((sStart + rowW - 1e-4f) / cellM), minGz, maxGz);
                int gzMid = System.Math.Clamp(minGz + (int)MathF.Floor((sStart + rowW * 0.5f) / cellM), minGz, maxGz);

                for (int gx = minGx; gx <= maxGx; gx++)
                {
                    int cLo = gzLo * GridDim + gx;
                    int cHi = gzHi * GridDim + gx;
                    if (_floorCellMask[cLo] == 0 || _floorCellMask[cHi] == 0) continue;

                    float bayLeftX = (gx + graph.GridOriginX) * cellM;
                    float bayRightX = bayLeftX + cellM;
                    ClipFloorCellForChamfer(_floorCellChamfer[cLo], gzLo, graph.GridOriginZ, cellM, zLo, zHi, ref bayLeftX, ref bayRightX);
                    if (gzHi != gzLo)
                    {
                        ClipFloorCellForChamfer(_floorCellChamfer[cHi], gzHi, graph.GridOriginZ, cellM, zLo, zHi, ref bayLeftX, ref bayRightX);
                    }
                    if (bayRightX - bayLeftX < 0.14f) continue;

                    CanonicalCarpentrySpec.ComputeClampedBayPlankInterval(
                        bayLeftX, bayRightX,
                        isFirstBay: false, isLastBay: false,
                        outerOverhangM: 0f, seamGapM: bayGap,
                        out float centerX, out float plankLen, out _, out _);
                    if (plankLen < 0.08f) continue;

                    int leftBeamDag = _vertBeamDag[gzMid * VertexDim + gx];
                    int rightBeamDag = _vertBeamDag[gzMid * VertexDim + (gx + 1)];
                    Vector3 worldPos = graph.LocalToWorld3D(new Vector3(centerX, plankY, zMid));
                    Vector3 halfExt = new Vector3(plankLen * 0.5f, plankThick * 0.5f, rowW * 0.5f);

                    int plankDag = AppendPhysicalElementAndDag(
                        outElements, outDagEmits,
                        new PlanElementEmit
                        {
                            Kind = PlanElementKind.FloorPlank,
                            Stage = PlanBuildStage.Stage3_BeamsAndFloor,
                            StoryIndex = 0,
                            WallBayId = 0,
                            Position = worldPos,
                            Rotation = qYaw,
                            LengthM = plankLen,
                            DiameterM = rowW,
                            HalfExtents = halfExt,
                            IsGrounded = false,
                            IsBuiltLocked = false
                        },
                        DagLayer.L3_FloorDeckOrStair,
                        DagRequiredTool.TimberPlank,
                        courseIndex: row,
                        plannedEmbedDepthM: 0f,
                        needsPostGrooveOrMortise: false);

                    outMacroVolumes.Add(new PlannerMacroVolume
                    {
                        Position = worldPos,
                        Rotation = qYaw,
                        HalfExtents = halfExt,
                        Kind = PlanElementKind.FloorPlank,
                        Stage = PlanBuildStage.Stage3_BeamsAndFloor,
                        StoryIndex = 0,
                        IsCylinder = false
                    });

                    AddDagEdge(outDagEdges, leftBeamDag, plankDag);
                    AddDagEdge(outDagEdges, rightBeamDag, plankDag);
                }
            }
        }

        private void EmitModularStoryFloorDeckAndStairs(
            ModularBuildingPlanGraph graph,
            int deckStory,
            Quaternion qYaw,
            List<PlanElementEmit> outElements,
            List<PlanCoverageZoneSpec> outCoverageZones,
            List<PlannerMacroVolume> outMacroVolumes,
            List<StructuredPlanEmit> outDagEmits,
            List<DagEdgePair> outDagEdges)
        {
            int supportStory = deckStory - 1;
            float deckY = graph.BaseGroundY + deckStory * graph.StoryHeightM;
            float cellM = ModularBuildingPlanGraph.HalfModuleM;

            Array.Clear(_floorCellMask, 0, CellsPerStory);
            Array.Clear(_floorCellChamfer, 0, CellsPerStory);
            Array.Clear(_stairCutMask, 0, CellsPerStory);
            Array.Fill(_horizBeamDag, -1, 0, HorizEdgesPerStory);
            Array.Fill(_vertBeamDag, -1, 0, VertEdgesPerStory);
            Array.Clear(_horizBeamBlockedByStair, 0, HorizEdgesPerStory);
            Array.Clear(_vertBeamBlockedByStair, 0, VertEdgesPerStory);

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
                    if (occCur && occBelow)
                    {
                        _floorCellChamfer[cIdx] = (chCur == chBelow) ? chCur : CornerChamferMask.None;
                    }
                    else
                    {
                        _floorCellChamfer[cIdx] = occCur ? chCur : chBelow;
                    }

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
                        {
                            _horizBeamBlockedByStair[sharedVz * GridDim + gx0] = 1;
                        }
                    }
                    else if (gz0 == gz1)
                    {
                        int sharedVx = gx0 > gx1 ? gx0 : gx1;
                        if ((uint)sharedVx < VertexDim && (uint)gz0 < GridDim)
                        {
                            _vertBeamBlockedByStair[gz0 * VertexDim + sharedVx] = 1;
                        }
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
                    {
                        if ((uint)gx < GridDim) _horizBeamDag[vzA * GridDim + gx] = plateDag;
                    }
                }
                else if (vxA == vxB && (uint)vxA < VertexDim)
                {
                    int z0 = vzA < vzB ? vzA : vzB;
                    int z1 = vzA < vzB ? vzB : vzA;
                    for (int gz = z0; gz < z1; gz++)
                    {
                        if ((uint)gz < GridDim) _vertBeamDag[gz * VertexDim + vxA] = plateDag;
                    }
                }
            }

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

                    if (!needHoriz)
                    {
                        gx++;
                        continue;
                    }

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
                        while (segB < runEnd && (segB - segA) < 2)
                        {
                            segB++;
                        }

                        Vector2 locA = new Vector2((segA + graph.GridOriginX) * cellM, (vz + graph.GridOriginZ) * cellM);
                        Vector2 locB = new Vector2((segB + graph.GridOriginX) * cellM, (vz + graph.GridOriginZ) * cellM);

                        int parentA = ResolveGridVertexFloorBeamParent(supportStory, segA, vz, locA, allowHoriz: false);
                        int parentB = ResolveGridVertexFloorBeamParent(supportStory, segB, vz, locB, allowHoriz: false);

                        int girderDag = EmitModularFloorBeamSegment(
                            graph, supportStory, deckY, locA, locB,
                            parentA, parentB,
                            outElements, outMacroVolumes, outDagEmits, outDagEdges);

                        for (int k = segA; k < segB; k++)
                        {
                            _horizBeamDag[vz * GridDim + k] = girderDag;
                        }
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
                    if (!needVert)
                    {
                        gz++;
                        continue;
                    }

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
                            _vertBeamBlockedByStair[gz * VertexDim + vx] != 0)
                        {
                            break;
                        }
                        gz++;
                    }
                    int runEnd = gz;

                    int segA = runStart;
                    while (segA < runEnd)
                    {
                        int segB = segA + 1;
                        while (segB < runEnd && (segB - segA) < 2)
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
                            parentA, parentB,
                            outElements, outMacroVolumes, outDagEmits, outDagEdges);

                        for (int k = segA; k < segB; k++)
                        {
                            _vertBeamDag[k * VertexDim + vx] = joistDag;
                        }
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

            float plankWidth = CanonicalCarpentrySpec.PlankWidthM;
            float plankThick = CanonicalCarpentrySpec.PlankThicknessM;
            float rowPitch = CanonicalCarpentrySpec.FloorRowPitchM;
            float bayGap = CanonicalCarpentrySpec.FloorBaySeamGapM;
            float plankY = deckY + DefaultBeamDiameterM * 0.5f + plankThick * 0.5f;

            for (int row = 0; ; row++)
            {
                float sStart = row * rowPitch;
                float remain = spanZ - sStart;
                if (remain < 0.04f) break;

                float rowW = remain >= plankWidth ? plankWidth : remain;
                float zLo = zOrigin + sStart;
                float zHi = zLo + rowW;
                float zMid = zLo + rowW * 0.5f;

                int gzLo = System.Math.Clamp(minGz + (int)MathF.Floor((sStart + 1e-4f) / cellM), minGz, maxGz);
                int gzHi = System.Math.Clamp(minGz + (int)MathF.Floor((sStart + rowW - 1e-4f) / cellM), minGz, maxGz);
                int gzMid = System.Math.Clamp(minGz + (int)MathF.Floor((sStart + rowW * 0.5f) / cellM), minGz, maxGz);

                for (int gx = minGx; gx <= maxGx; gx++)
                {
                    int cLo = gzLo * GridDim + gx;
                    int cHi = gzHi * GridDim + gx;
                    if (_floorCellMask[cLo] == 0 || _floorCellMask[cHi] == 0) continue;
                    if (_stairCutMask[cLo] != 0 || _stairCutMask[cHi] != 0) continue;

                    float bayLeftX = (gx + graph.GridOriginX) * cellM;
                    float bayRightX = bayLeftX + cellM;

                    ClipFloorCellForChamfer(_floorCellChamfer[cLo], gzLo, graph.GridOriginZ, cellM, zLo, zHi, ref bayLeftX, ref bayRightX);
                    if (gzHi != gzLo)
                    {
                        ClipFloorCellForChamfer(_floorCellChamfer[cHi], gzHi, graph.GridOriginZ, cellM, zLo, zHi, ref bayLeftX, ref bayRightX);
                    }
                    if (bayRightX - bayLeftX < 0.14f) continue;

                    CanonicalCarpentrySpec.ComputeClampedBayPlankInterval(
                        bayLeftX, bayRightX,
                        isFirstBay: false, isLastBay: false,
                        outerOverhangM: 0f, seamGapM: bayGap,
                        out float centerX, out float plankLen, out _, out _);
                    if (plankLen < 0.08f) continue;

                    int leftBeamDag = _vertBeamDag[gzMid * VertexDim + gx];
                    int rightBeamDag = _vertBeamDag[gzMid * VertexDim + (gx + 1)];
                    if (leftBeamDag < 0) leftBeamDag = FindSupportingStoryBeamDag(supportStory, new Vector2(bayLeftX, zMid), 0.75f);
                    if (rightBeamDag < 0) rightBeamDag = FindSupportingStoryBeamDag(supportStory, new Vector2(bayRightX, zMid), 0.75f);
                    if (leftBeamDag < 0) leftBeamDag = _horizBeamDag[gzMid * GridDim + gx];
                    if (rightBeamDag < 0) rightBeamDag = _horizBeamDag[(gzMid + 1) * GridDim + gx];
                    if (leftBeamDag < 0) leftBeamDag = FindAnyNearestStoryBeamDag(supportStory, new Vector2(centerX, zMid));
                    if (rightBeamDag < 0) rightBeamDag = leftBeamDag;

                    Vector3 worldPos = graph.LocalToWorld3D(new Vector3(centerX, plankY, zMid));
                    Vector3 halfExt = new Vector3(plankLen * 0.5f, plankThick * 0.5f, rowW * 0.5f);

                    int plankDag = AppendPhysicalElementAndDag(
                        outElements, outDagEmits,
                        new PlanElementEmit
                        {
                            Kind = PlanElementKind.FloorPlank,
                            Stage = PlanBuildStage.Stage3_BeamsAndFloor,
                            StoryIndex = deckStory,
                            WallBayId = 0,
                            Position = worldPos,
                            Rotation = qYaw,
                            LengthM = plankLen,
                            DiameterM = rowW,
                            HalfExtents = halfExt,
                            IsGrounded = false,
                            IsBuiltLocked = false
                        },
                        DagLayer.L3_FloorDeckOrStair,
                        DagRequiredTool.TimberPlank,
                        courseIndex: row,
                        plannedEmbedDepthM: 0f,
                        needsPostGrooveOrMortise: false);

                    outMacroVolumes.Add(new PlannerMacroVolume
                    {
                        Position = worldPos,
                        Rotation = qYaw,
                        HalfExtents = halfExt,
                        Kind = PlanElementKind.FloorPlank,
                        Stage = PlanBuildStage.Stage3_BeamsAndFloor,
                        StoryIndex = deckStory,
                        IsCylinder = false
                    });

                    AddDagEdge(outDagEdges, leftBeamDag, plankDag);
                    AddDagEdge(outDagEdges, rightBeamDag, plankDag);
                }
            }

            for (int i = 0; i < graph.Stairwells.Count; i++)
            {
                ModularStairwellSpec st = graph.Stairwells[i];
                if (!st.IsValid || st.FromStory != supportStory) continue;

                if (st.StairKind == ModularStairKind.VerticalLadderHatch)
                {
                    EmitModularVerticalLadderHatch(
                        graph, in st, deckY, qYaw,
                        outElements, outMacroVolumes, outDagEmits, outDagEdges);
                }
                else
                {
                    EmitModularStaircase13Step(
                        graph, in st, deckY, qYaw,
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

            float diam = DefaultBeamDiameterM;
            float rad = diam * 0.5f;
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
                    DiameterM = diam,
                    HalfExtents = he,
                    IsGrounded = false,
                    IsBuiltLocked = false
                },
                DagLayer.L2b_FloorBeamOrPlate,
                DagRequiredTool.TimberLog,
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
            float stringerDiam = DefaultBeamDiameterM;
            const float stringerHalfOffset = 0.44f;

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
                    DagRequiredTool.TimberLog,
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
            float treadThickM = CanonicalCarpentrySpec.PlankThicknessM;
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
                        Kind = PlanElementKind.FloorPlank,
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
                    DagRequiredTool.TimberPlank,
                    courseIndex: step,
                    plannedEmbedDepthM: 0f,
                    needsPostGrooveOrMortise: false);

                outMacroVolumes.Add(new PlannerMacroVolume
                {
                    Position = posWorld,
                    Rotation = treadRot,
                    HalfExtents = treadHe,
                    Kind = PlanElementKind.FloorPlank,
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
            const float railDiam = 0.11f;

            Vector2 headerMidLocal = c0Mid + wallDir2 * (ModularBuildingPlanGraph.HalfModuleM * 0.5f);
            int headerBeamDag = FindSupportingStoryBeamDag(st.FromStory, headerMidLocal, 0.90f);
            if (headerBeamDag < 0) headerBeamDag = FindAnyNearestStoryBeamDag(st.FromStory, headerMidLocal);

            int lowerSupportDag = -1;
            if (st.FromStory > 0)
            {
                lowerSupportDag = FindSupportingStoryBeamDag(st.FromStory - 1, ladderXZ, 1.20f);
                if (lowerSupportDag < 0) lowerSupportDag = FindAnyNearestStoryBeamDag(st.FromStory - 1, ladderXZ);
            }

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
                    DagRequiredTool.TimberLog,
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
                    DagRequiredTool.TimberPlank,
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

        private void EmitModularRoofFraming(
            ModularBuildingPlanGraph graph,
            ModularRoofFramingResult roofResult,
            Quaternion qYaw,
            List<PlanElementEmit> outElements,
            List<PlanCoverageZoneSpec> outCoverageZones,
            List<PlannerMacroVolume> outMacroVolumes,
            List<StructuredPlanEmit> outDagEmits,
            List<DagEdgePair> outDagEdges)
        {
            int topStory = FindTopOccupiedStoryIndex(graph);
            if (topStory < 0) return;

            EmitModularAtticTieBeams(
                graph, topStory, roofResult.EaveY,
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
                    DagRequiredTool.TimberLog,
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

            // Kalkan ucgen tas siralari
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
                int segCount = glog.LengthM > 0.95f
                    ? System.Math.Max(2, (int)MathF.Ceiling(glog.LengthM / BlockLengthM))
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
                    if (lastSegDag >= 0)
                    {
                        AddDagEdge(outDagEdges, lastSegDag, gDag);
                    }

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
                                DagLayer.L4a_RidgeAndRafter, DagRequiredTool.TimberLog, 0, 0f, false);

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
                        DagLayer.L4a_RidgeAndRafter, DagRequiredTool.TimberLog, s, 0f, false);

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

            // Mertekler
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

                    int segs = len > 4.00f ? System.Math.Max(2, (int)MathF.Ceiling(len / ModularBuildingPlanGraph.FullBayM)) : 1;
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
                            DagLayer.L4a_RidgeAndRafter, DagRequiredTool.TimberLog, s, 0f, false);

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

            // Cati kiremit / kaplama siralari (L4b_RoofPlank)
            for (int i = 0; i < plankCount; i++)
            {
                RoofPlankSpec rp = roofResult.Planks[i];
                if (rp.LengthM < 0.05f || rp.WidthM < 0.02f) continue;

                Vector3 worldPos = graph.LocalToWorld3D(rp.CenterLocal);
                Quaternion worldRot = Quaternion.Normalize(qYaw * rp.RotationLocal);
                Vector3 halfExt = new Vector3(rp.LengthM * 0.5f, rp.ThicknessM * 0.5f, rp.WidthM * 0.5f);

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
                    DagRequiredTool.TimberPlank,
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

            // Mahya kapak kiremitleri (L4c_RidgeCap)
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
                    DagRequiredTool.TimberPlank,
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
            List<PlanElementEmit> outElements,
            List<PlannerMacroVolume> outMacroVolumes,
            List<StructuredPlanEmit> outDagEmits,
            List<DagEdgePair> outDagEdges)
        {
            float cellM = ModularBuildingPlanGraph.HalfModuleM;
            float tieDiam = DefaultTieBeamDiameterM;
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
                    {
                        if ((uint)gx < GridDim) _horizBeamDag[vzA * GridDim + gx] = plateDag;
                    }
                }
                else if (vxA == vxB && (uint)vxA < VertexDim)
                {
                    int z0 = vzA < vzB ? vzA : vzB;
                    int z1 = vzA < vzB ? vzB : vzA;
                    for (int gz = z0; gz < z1; gz++)
                    {
                        if ((uint)gz < GridDim) _vertBeamDag[gz * VertexDim + vxA] = plateDag;
                    }
                }
            }

            EmitAtticTieBeamAxisPass(graph, topStory, eaveY, minGx, maxGx, minGz, maxGz, tieDiam, tieRad, alongZ: false, maxSegCells: 2, outElements, outMacroVolumes, outDagEmits, outDagEdges);
            EmitAtticTieBeamAxisPass(graph, topStory, eaveY, minGx, maxGx, minGz, maxGz, tieDiam, tieRad, alongZ: true, maxSegCells: 2, outElements, outMacroVolumes, outDagEmits, outDagEdges);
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

        // ==================== LEGACY HOUSEPLANGRAPH YARDIMCILARI ====================

        private static void EmitLegacyMasonryWallWithOpenings(
            Vector2 pA,
            Vector2 pB,
            float storyBaseY,
            float storyHeightM,
            int storyIndex,
            bool hasDoor,
            float doorWidthM,
            int windowCount,
            bool isLocked,
            ref int bayId,
            List<PlanElementEmit> outElements,
            List<PlanOpeningEmit> outOpenings)
        {
            Vector2 delta = pB - pA;
            float totalLen = delta.Length();
            if (totalLen < 0.30f) return;

            Vector2 dir2 = delta / totalLen;
            Vector3 dir3 = new Vector3(dir2.X, 0f, dir2.Y);
            Vector3 normal = Vector3.Normalize(Vector3.Cross(dir3, Vector3.UnitY));
            Quaternion rot = CreateBasisRotation(normal, dir3, Vector3.UnitY);

            int curBayId = bayId++;
            bool hasWin = !hasDoor && windowCount > 0;
            bool hasOpening = hasDoor || hasWin;
            float openW = hasDoor
                ? System.Math.Clamp(doorWidthM > 0.4f ? doorWidthM : 1.48f, 1.24f, MathF.Max(1.24f, totalLen - 0.60f))
                : (hasWin ? System.Math.Clamp(windowCount >= 2 ? 2.00f : 1.24f, 1.00f, MathF.Max(1.00f, totalLen - 0.60f)) : 0f);
            float openT0 = 0.5f - (openW * 0.5f) / totalLen;
            float openT1 = 0.5f + (openW * 0.5f) / totalLen;
            bool isArch = hasOpening && openW > ArchMinSpanM;

            if (hasOpening)
            {
                Vector2 mid = (pA + pB) * 0.5f;
                outOpenings.Add(new PlanOpeningEmit
                {
                    WallBayId = curBayId,
                    StoryIndex = storyIndex,
                    BaseCenter = new Vector3(mid.X, hasWin ? (storyBaseY + 0.85f) : storyBaseY, mid.Y),
                    Rotation = rot,
                    SpanM = openW,
                    IsWindow = hasWin
                });
            }

            float maxY = storyBaseY + storyHeightM - CourseHeightM * 0.45f;
            int courseIdx = 0;
            for (float y = storyBaseY + CourseHeightM * 0.5f; y <= maxY; y += CourseHeightM, courseIdx++)
            {
                float relY = y - storyBaseY;
                bool isGround = storyIndex == 0 && courseIdx == 0;
                bool inHole = hasOpening && (hasDoor ? relY < 2.26f : (relY >= 0.85f && relY <= 1.85f));
                if (inHole)
                {
                    EmitLegacyRunningBondInterval(pA, pB, totalLen, y, rot, storyIndex, curBayId, courseIdx, 0f, openT0, isGround, isLocked, outElements);
                    EmitLegacyRunningBondInterval(pA, pB, totalLen, y, rot, storyIndex, curBayId, courseIdx, openT1, 1f, isGround, isLocked, outElements);
                }
                else
                {
                    EmitLegacyRunningBondInterval(pA, pB, totalLen, y, rot, storyIndex, curBayId, courseIdx, 0f, 1f, isGround, isLocked, outElements);
                }
            }

            if (isArch)
            {
                Vector2 mid = (pA + pB) * 0.5f;
                outElements.Add(new PlanElementEmit
                {
                    Kind = PlanElementKind.FloorBeam,
                    Stage = PlanBuildStage.Stage2_Walls,
                    StoryIndex = storyIndex,
                    WallBayId = curBayId,
                    Position = new Vector3(mid.X, storyBaseY + (hasWin ? 1.55f : 1.90f), mid.Y),
                    Rotation = rot,
                    LengthM = openW,
                    DiameterM = CenteringFrameDiameterM,
                    HalfExtents = new Vector3(CenteringFrameDiameterM * 0.5f, openW * 0.5f, 0.10f),
                    IsGrounded = false,
                    IsBuiltLocked = isLocked
                });
            }
        }

        private static void EmitLegacyRunningBondInterval(
            Vector2 pA,
            Vector2 pB,
            float totalLen,
            float y,
            Quaternion rot,
            int storyIndex,
            int bayId,
            int courseIdx,
            float tStart,
            float tEnd,
            bool isGround,
            bool isLocked,
            List<PlanElementEmit> outElements)
        {
            float d0 = tStart * totalLen;
            float d1 = tEnd * totalLen;
            if (d1 - d0 < 0.24f) return;

            bool stagger = (courseIdx & 1) == 1;
            float cursor = d0;
            int bi = 0;
            while (cursor < d1 - 0.14f)
            {
                float step = (stagger && bi == 0) ? HalfBlockLengthM : BlockLengthM;
                float next = cursor + step;
                if (next > d1 || (d1 - next) < 0.22f) next = d1;
                float len = next - cursor;
                if (len < 0.20f) break;

                Vector2 mid = Vector2.Lerp(pA, pB, 0.5f * ((cursor + next) / totalLen));
                outElements.Add(new PlanElementEmit
                {
                    Kind = PlanElementKind.WallLog,
                    Stage = PlanBuildStage.Stage2_Walls,
                    StoryIndex = storyIndex,
                    WallBayId = bayId,
                    Position = new Vector3(mid.X, y, mid.Y),
                    Rotation = rot,
                    LengthM = len,
                    DiameterM = CourseHeightM,
                    HalfExtents = new Vector3(WallThicknessM * 0.5f, len * 0.5f, CourseHeightM * 0.5f),
                    IsGrounded = isGround,
                    IsBuiltLocked = isLocked
                });
                cursor = next;
                bi++;
            }
        }

        private static void EmitSegmentedRingBeam(
            Vector2 pA,
            Vector2 pB,
            float y,
            int storyIndex,
            bool isLocked,
            List<PlanElementEmit> outElements)
        {
            Vector2 delta = pB - pA;
            float totalLen = delta.Length();
            if (totalLen < 0.30f) return;

            Vector3 dir3 = new Vector3(delta.X / totalLen, 0f, delta.Y / totalLen);
            Vector3 normal = Vector3.Normalize(Vector3.Cross(dir3, Vector3.UnitY));
            Quaternion rot = CreateBasisRotation(normal, dir3, Vector3.UnitY);

            int segs = totalLen > 3.60f ? System.Math.Max(2, (int)MathF.Ceiling(totalLen / 3.20f)) : 1;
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
                    DiameterM = DefaultBeamDiameterM,
                    HalfExtents = new Vector3(WallThicknessM * 0.44f, segLen * 0.5f, 0.11f),
                    IsGrounded = false,
                    IsBuiltLocked = isLocked
                });
            }
        }

        private static void EmitLegacyInteriorFloorAndRoof(
            HousePlanGraph graph,
            Vector2 fAxis,
            Vector2 rAxis,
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
                int joistCount = System.Math.Max(1, (int)MathF.Floor((maxF - minF) / 1.55f));
                float stepF = (maxF - minF) / (joistCount + 1);
                for (int j = 1; j <= joistCount; j++)
                {
                    float pf = minF + j * stepF;
                    ClipLineInsidePolygonAnalytical(graph, graph.CentroidXZ + fAxis * pf, rAxis, clippedSegs);
                    for (int k = 0; k < clippedSegs.Count; k++)
                    {
                        EmitSegmentedRingBeam(clippedSegs[k].A, clippedSegs[k].B, deckY, s - 1, false, outElements);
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
                var rb = graph.RoofRidgeBeams[i];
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
                var rf = graph.RoofRafters[i];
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
                    var face = graph.RoofFaces[f];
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
            else if (graph.RoofStyle == RoofStylePreset.FlatTerrace)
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
            {
                if (graph.GetOccupiedCellCount(s) > 0) return s;
            }
            for (int s = ModularBuildingPlanGraph.MaxStories - 1; s >= 0; s--)
            {
                if (graph.GetOccupiedCellCount(s) > 0) return s;
            }
            return -1;
        }

        private int GetBayPlateDagId(int bayId)
        {
            return (uint)bayId < (uint)_bayPlateDagIds.Length ? _bayPlateDagIds[bayId] : -1;
        }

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
