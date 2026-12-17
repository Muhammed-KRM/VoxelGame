#nullable enable
using System;
using System.Collections.Generic;
using System.Numerics;

namespace Stratocraft.Core.Construction
{
    /// <summary>
    /// 2. Ekol: Sutunsuz Kurtbogazi Yigma Kutuk / Canti Ev (LogCabinNotched) plan ureticisi (Faz 3.2 / Paket 3A).
    /// - Duvar koselerinde dikey sutun (PlanElementKind.Post / L1_Post) URETMEZ.
    /// - Zemin katin ilk sirasi (SillLog) yatay olarak zemine oturur (IsGrounded = true) ve L0_FoundationPit zemin tesviyesine baglanir.
    /// - Dis duvarlarda iki ucta 0.30m kose cikintisi (LogCrownOverhangM) ve X/Z eksenleri arasinda yarim sira (coursePitch * 0.5f) stagger uygular.
    /// - Kapi/pencere acikliklarinda kose diregi yerine kayar BuckFrame kasa ve uste boydan boya lento kutugu yerlestirir.
    /// </summary>
    public sealed class NotchedLogCabinEmitter : IBuildingSchoolPlanEmitter
    {
        public const float LogCrownOverhangM = 0.30f;
        public const float DefaultBeamDiameterM = CanonicalCarpentrySpec.BeamDiameterM;
        public const float DefaultTieBeamDiameterM = CanonicalCarpentrySpec.TieBeamDiameterM;
        public const float DefaultWallLogDiameterM = CanonicalCarpentrySpec.WallLogDiameterM;
        public const float DefaultRafterDiameterM = CanonicalCarpentrySpec.RafterDiameterM;
        public const float DefaultBuckFrameDiameterM = 0.16f;
        public const float CanonicalPlankWidthM = CanonicalCarpentrySpec.PlankWidthM;
        public const float CanonicalPlankThickM = CanonicalCarpentrySpec.PlankThicknessM;
        public const float CanonicalPlankPitchM = 0.242f;
        public const float CanonicalPlankLengthM = CanonicalCarpentrySpec.CanonicalPlankLengthM;

        private const int GridDim = ModularBuildingPlanGraph.GridDim;
        private const int VertexDim = ModularBuildingPlanGraph.VertexDim;
        private const int CellsPerStory = GridDim * GridDim;
        private const int HorizEdgesPerStory = GridDim * VertexDim;
        private const int VertEdgesPerStory = VertexDim * GridDim;
        private const int StairStepCount = 13;

        public BuildingSchoolPlanKind School => BuildingSchoolPlanKind.LogCabinNotched;

        // ==================== EMITMODULAR 0-GC ON-TAHSISLI TAMPONLAR ====================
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

        private readonly float[] _prevWallSegT0 = new float[16];
        private readonly float[] _prevWallSegT1 = new float[16];
        private readonly int[] _prevWallSegDag = new int[16];
        private readonly float[] _curWallSegT0 = new float[16];
        private readonly float[] _curWallSegT1 = new float[16];
        private readonly int[] _curWallSegDag = new int[16];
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
        [ThreadStatic] private static List<(float t0, float t1)>? _tsWallHoles;
        [ThreadStatic] private static List<float>? _tsClipHits;
        [ThreadStatic] private static List<float>? _tsClipUniq;

        private static List<(Vector2 A, Vector2 B)> AcquireClippedSegs() => _tsClippedSegs ??= new List<(Vector2 A, Vector2 B)>(8);
        private static List<(float t0, float t1)> AcquireWallHoles() => _tsWallHoles ??= new List<(float t0, float t1)>(8);
        private static List<float> AcquireClipHits() => _tsClipHits ??= new List<float>(16);
        private static List<float> AcquireClipUniq() => _tsClipUniq ??= new List<float>(16);

        // =========================================================================
        // GERIYE DONUK UYUMLU HOUSEPLANGRAPH YAYIMI (SUTUNSUZ YIGMA CANTI)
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
                    EmitLegacyNotchedWallWithOpenings(
                        pA, pB, fAxis, rAxis,
                        storyBaseY, graph.StoryHeightM, s,
                        hasDoorOnStory, edge.DoorWidthM, edge.WindowCount,
                        edge.IsBuiltLocked, isExteriorWall: true,
                        ref bayId, outElements, outOpenings);
                }

                float topBeamY = storyBaseY + graph.StoryHeightM;
                for (int e = 0; e < graph.ExteriorEdges.Count; e++)
                {
                    var edge = graph.ExteriorEdges[e];
                    if (edge.VertexA < 0 || edge.VertexA >= graph.Vertices.Count ||
                        edge.VertexB < 0 || edge.VertexB >= graph.Vertices.Count) continue;

                    EmitSegmentedBeamLine(
                        graph.Vertices[edge.VertexA].Position,
                        graph.Vertices[edge.VertexB].Position,
                        topBeamY, s,
                        PlanElementKind.FloorBeam, PlanBuildStage.Stage3_BeamsAndFloor,
                        DefaultBeamDiameterM, edge.IsBuiltLocked, outElements);
                }
            }

            for (int iw = 0; iw < graph.InteriorWalls.Count; iw++)
            {
                var wall = graph.InteriorWalls[iw];
                if (wall.StoryIndex >= graph.StoryCount) continue;
                float baseY = graph.BaseGroundY + wall.StoryIndex * graph.StoryHeightM;
                EmitLegacyNotchedWallWithOpenings(
                    wall.Start, wall.End, fAxis, rAxis,
                    baseY, graph.StoryHeightM, wall.StoryIndex,
                    wall.HasDoor, wall.DoorWidthM, windowCount: 0,
                    isLocked: false, isExteriorWall: false,
                    ref bayId, outElements, outOpenings);
            }

            if (!graph.IsPolygonClosed || graph.Vertices.Count < 3)
            {
                return;
            }

            EmitLegacyInteriorFloorBeamsAndPlanks(graph, fAxis, rAxis, outElements, outCoverageZones);
            EmitLegacyRoofStructureAndSheathing(graph, fAxis, rAxis, outElements, outCoverageZones);
        }

        // =========================================================================
        // KANONIK MODULER YAPI URETICISI (FAZ 3.2 — 0-GC, SUTUNSUZ CANTI + TAM DAG)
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

            float beamDiam = CanonicalCarpentrySpec.BeamDiameterM;
            float beamRadius = beamDiam * 0.5f;

            // Kat kat bottom-up yayim:
            // Sutunsuz yigma cantida ust kat duvar kutukleri alt kat WallPlate/kirislerine oturdugu icin
            // once alt kat duvarlari + WallPlate, sonra ust kat doseme + merdiven, sonra ust kat duvarlari uretilir.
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
                // 1) Ust katlara cikista ara kat doseme kirisleri, kalaslar ve merdiven/dik merdiven (L3_FloorDeckOrStair)
                if (hasOccupiedRoom && story >= 1 && story < graph.StoryCount)
                {
                    EmitModularStoryFloorDeckAndStairs(
                        graph,
                        story,
                        qYaw,
                        outElements,
                        outCoverageZones,
                        outMacroVolumes,
                        outDagEmits,
                        outDagEdges);
                }

                // 2) Bu kattaki tum duvar bolmeleri (L0_FoundationPit tesviye -> L2a_WallLog + BuckFrame -> L2b WallPlate)
                for (int i = 0; i < graph.WallBays.Count; i++)
                {
                    ModularWallBay bay = graph.WallBays[i];
                    if (bay.StoryIndex != story || bay.SpanM < 0.30f) continue;

                    Vector2 deltaW = bay.WorldB - bay.WorldA;
                    float lenW = deltaW.Length();
                    if (lenW < 0.25f) continue;

                    Vector2 dirW = deltaW / lenW;
                    Vector3 dirW3 = new Vector3(dirW.X, 0f, dirW.Y);
                    Quaternion cylRot = CreateFromToUp(dirW3);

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

                    Vector2 midW = (bay.WorldA + bay.WorldB) * 0.5f;
                    int baySupportDagId;
                    if (bay.StoryIndex == 0)
                    {
                        // Sutun cukuru yerine yalnizca temel izi zemin tesviyesi / tas pabuc destek noktasi
                        baySupportDagId = AppendVirtualDagNode(
                            outDagEmits,
                            DagLayer.L0_FoundationPit,
                            PlanElementKind.WallLog,
                            DagRequiredTool.Shovel,
                            storyIndex: 0,
                            wallBayId: bay.BayId,
                            courseIndex: 0,
                            worldPosition: new Vector3(midW.X, bayBaseY, midW.Y),
                            targetLengthM: lenW,
                            plannedEmbedDepthM: 0.25f,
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

                    // 2A) Yigma duvar siralari + aciklik BuckFrame kasalari
                    int topSegCount = EmitNotchedModularWallBayCourses(
                        graph,
                        in bay,
                        storyBaseY,
                        bayBaseY,
                        baySupportDagId,
                        dirW,
                        dirW3,
                        cylRot,
                        outElements,
                        outOpenings,
                        outMacroVolumes,
                        outDagEmits,
                        outDagEdges);

                    // 2B) Duvar ust yastigi / hatil kirisi (L2b_FloorBeamOrPlate):
                    //     Sutun olmadigi icin dogrudan en ust duvar kutuk sirasi (+ kasa) uzerine oturur!
                    Vector3 platePos = new Vector3(midW.X, topBeamY, midW.Y);
                    Vector3 plateHe = new Vector3(beamRadius, lenW * 0.5f, beamRadius);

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
                            Rotation = cylRot,
                            LengthM = lenW,
                            DiameterM = beamDiam,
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
                        Rotation = cylRot,
                        HalfExtents = plateHe,
                        Kind = PlanElementKind.FloorBeam,
                        Stage = PlanBuildStage.Stage3_BeamsAndFloor,
                        StoryIndex = bay.StoryIndex,
                        IsCylinder = true
                    });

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

                // Zemin kat (story == 0) taban kirisleri & FloorPlank doseme (duvar sill kutukleri uzerinden)
                if (hasOccupiedRoom && story == 0)
                {
                    EmitModularGroundFloorDeck(
                        graph,
                        qYaw,
                        outElements,
                        outCoverageZones,
                        outMacroVolumes,
                        outDagEmits,
                        outDagEdges);
                }
            }

            // 3) Kanonik cati cercevesi (GableLogs -> TieBeam -> Ridge -> Rafter -> RoofPlank -> RidgeCap)
            if (hasOccupiedRoom && roofResult != null)
            {
                EmitModularRoofFraming(
                    graph,
                    roofResult,
                    qYaw,
                    outElements,
                    outCoverageZones,
                    outMacroVolumes,
                    outDagEmits,
                    outDagEdges);
            }
        }

        private int EmitNotchedModularWallBayCourses(
            ModularBuildingPlanGraph graph,
            in ModularWallBay bay,
            float storyBaseY,
            float bayBaseY,
            int baySupportDagId,
            Vector2 dirW2,
            Vector3 dirW3,
            Quaternion cylRot,
            List<PlanElementEmit> outElements,
            List<PlanOpeningEmit> outOpenings,
            List<PlannerMacroVolume> outMacroVolumes,
            List<StructuredPlanEmit> outDagEmits,
            List<DagEdgePair> outDagEdges)
        {
            float spanM = bay.SpanM;
            float storyTopY = storyBaseY + graph.StoryHeightM;
            float bayWallH = MathF.Max(0.40f, storyTopY - bayBaseY);
            float logDiam = CanonicalCarpentrySpec.ModularWallLogDiameterM;
            float logRadius = logDiam * 0.5f;
            float coursePitch = CanonicalCarpentrySpec.WallCoursePitchM;
            float beamRadius = CanonicalCarpentrySpec.BeamDiameterM * 0.5f;

            bool isExteriorWall =
                bay.EdgeKind == ModularEdgeKind.Exterior ||
                bay.EdgeKind == ModularEdgeKind.ChamferExterior45 ||
                bay.EdgeKind == ModularEdgeKind.OpenFreestandingWall;

            bool cornerOverhangA = isExteriorWall && IsCrownOverhangCorner(graph, bay.PostIndexA);
            bool cornerOverhangB = isExteriorWall && IsCrownOverhangCorner(graph, bay.PostIndexB);

            // Kurtbogazi yarim-sira stagger: X duvarlari (|dx| >= |dz|) tabanda, Z duvarlari +coursePitch * 0.5f
            bool isAxisX = MathF.Abs(bay.LocalB.X - bay.LocalA.X) >= MathF.Abs(bay.LocalB.Y - bay.LocalA.Y);
            float staggerY = isAxisX ? 0f : (coursePitch * 0.5f);

            WallOpeningKind opening = bay.Opening;
            if (bay.EdgeKind == ModularEdgeKind.OpenPortal)
            {
                opening = WallOpeningKind.WideArchPortal;
            }

            bool hasOpening = opening != WallOpeningKind.Solid;
            bool hasSplitOpening = false;
            float openT0 = 0f;
            float openT1 = 1f;
            float openSpanM = MathF.Max(0.60f, spanM - 0.24f);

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
                if (spanM >= 2.20f && (spanM * 0.5f - halfW > ModularBuildingPlanGraph.PostMergeToleranceM + 0.05f))
                {
                    hasSplitOpening = true;
                    openT0 = 0.5f - halfW / spanM;
                    openT1 = 0.5f + halfW / spanM;
                    openSpanM = halfW * 2f;
                }
                else
                {
                    float inset = MathF.Min(0.14f, spanM * 0.12f);
                    openT0 = inset / spanM;
                    openT1 = 1f - openT0;
                    openSpanM = MathF.Max(0.60f, spanM - 2f * inset);
                }
            }
            else if (opening == WallOpeningKind.WideArchPortal)
            {
                float inset = MathF.Min(0.14f, spanM * 0.12f);
                openT0 = inset / spanM;
                openT1 = 1f - openT0;
                openSpanM = MathF.Max(0.60f, spanM - 2f * inset);
            }

            bool isWinOpening = opening == WallOpeningKind.SingleWindow || opening == WallOpeningKind.DoubleWindow;
            float groundDeckTopOffset = bay.StoryIndex == 0
                ? 0.16f
                : (CanonicalCarpentrySpec.BeamDiameterM * 0.5f + CanonicalCarpentrySpec.PlankThicknessM);
            float doorFloorTopY = MathF.Max(bayBaseY, storyBaseY + groundDeckTopOffset);
            float doorTopWorldY = doorFloorTopY + 2.30f;
            float winBottomY = doorFloorTopY + 0.85f;
            float winTopWorldY = doorFloorTopY + 1.85f;
            float ceilingBottomY = storyTopY - beamRadius;

            if (hasOpening)
            {
                Vector2 midW = (bay.WorldA + bay.WorldB) * 0.5f;
                float openingBaseY = isWinOpening ? winBottomY : doorFloorTopY;
                outOpenings.Add(new PlanOpeningEmit
                {
                    WallBayId = bay.BayId,
                    StoryIndex = bay.StoryIndex,
                    BaseCenter = new Vector3(midW.X, openingBaseY, midW.Y),
                    Rotation = cylRot,
                    SpanM = openSpanM,
                    IsWindow = isWinOpening
                });
            }

            EmitModularMacroWallPanels(
                in bay,
                bayBaseY,
                storyTopY,
                doorFloorTopY,
                doorTopWorldY,
                winBottomY,
                winTopWorldY,
                dirW3,
                opening,
                hasSplitOpening,
                openT0,
                openT1,
                outMacroVolumes);

            // Aciklik kenarlarina kayar BuckFrame kasasi (kisa dikme degil, kapi/pencere yan kasasi!)
            int buckDagL = -1;
            int buckDagR = -1;
            float buckTopWorldY = isWinOpening
                ? MathF.Min(ceilingBottomY, winTopWorldY + 0.03f)
                : MathF.Min(ceilingBottomY, doorTopWorldY);

            float maxLogCenterY = ceilingBottomY - logRadius * 0.72f;
            float firstCourseOffsetY = MathF.Max(0.16f, logRadius * 0.96f);
            int prevCount = 0;
            int courseIdx = 0;
            int firstLeftSillDag = -1;
            int firstRightSillDag = -1;
            int lastWindowSillDag = -1;
            bool emittedBuckFrames = false;
            float lastLogTopY = bayBaseY;

            for (float logY = bayBaseY + firstCourseOffsetY + staggerY; logY <= maxLogCenterY + 1e-4f; logY += coursePitch, courseIdx++)
            {
                bool isGroundSill = bay.StoryIndex == 0 && courseIdx == 0;
                bool inDoorHole = (opening == WallOpeningKind.Door || opening == WallOpeningKind.WideArchPortal) &&
                                  (logY - logRadius < doorTopWorldY - 0.005f) &&
                                  (logY + logRadius > doorFloorTopY + 0.005f);
                bool inWinHole = isWinOpening &&
                                 (logY + logRadius > winBottomY + 0.005f) &&
                                 (logY - logRadius < winTopWorldY - 0.005f);

                // Aciklik bolgesine girildiginde (veya kapi tabaninda) BuckFrame yan kasalarini uret
                if (hasOpening && !emittedBuckFrames && ((!isWinOpening && logY + logRadius > doorFloorTopY) || logY >= winBottomY))
                {
                    int buckParentL = isWinOpening
                        ? (lastWindowSillDag >= 0 ? lastWindowSillDag : baySupportDagId)
                        : (firstLeftSillDag >= 0 ? firstLeftSillDag : baySupportDagId);
                    int buckParentR = isWinOpening
                        ? (lastWindowSillDag >= 0 ? lastWindowSillDag : baySupportDagId)
                        : (firstRightSillDag >= 0 ? firstRightSillDag : baySupportDagId);

                    EmitBuckFramePair(
                        in bay,
                        doorFloorTopY,
                        winBottomY,
                        buckTopWorldY,
                        isWinOpening,
                        openT0,
                        openT1,
                        buckParentL,
                        buckParentR,
                        out buckDagL,
                        out buckDagR,
                        outElements,
                        outMacroVolumes,
                        outDagEmits,
                        outDagEdges);
                    emittedBuckFrames = true;
                }

                int curCount = 0;
                if (inDoorHole || inWinHole)
                {
                    if (hasSplitOpening)
                    {
                        int segLeftDag = EmitNotchedWallCourseSegment(
                            in bay, logY, logDiam, dirW2, cylRot, courseIdx,
                            0f, openT0,
                            cornerOverhangA ? LogCrownOverhangM : 0f, 0f,
                            baySupportDagId, buckDagL, buckDagR,
                            isGroundSill,
                            prevCount, ref curCount,
                            outElements, outDagEmits, outDagEdges);
                        if (courseIdx == 0 && segLeftDag >= 0) firstLeftSillDag = segLeftDag;

                        int segRightDag = EmitNotchedWallCourseSegment(
                            in bay, logY, logDiam, dirW2, cylRot, courseIdx,
                            openT1, 1f,
                            0f, cornerOverhangB ? LogCrownOverhangM : 0f,
                            baySupportDagId, buckDagL, buckDagR,
                            isGroundSill,
                            prevCount, ref curCount,
                            outElements, outDagEmits, outDagEdges);
                        if (courseIdx == 0 && segRightDag >= 0) firstRightSillDag = segRightDag;
                    }
                }
                else
                {
                    // Aciklik altindaki esik/parapet ve aciklik ustundeki lento siralarinda boydan boya tek parca kutuk
                    int segDag = EmitNotchedWallCourseSegment(
                        in bay, logY, logDiam, dirW2, cylRot, courseIdx,
                        0f, 1f,
                        cornerOverhangA ? LogCrownOverhangM : 0f,
                        cornerOverhangB ? LogCrownOverhangM : 0f,
                        baySupportDagId, buckDagL, buckDagR,
                        isGroundSill,
                        prevCount, ref curCount,
                        outElements, outDagEmits, outDagEdges);
                    if (courseIdx == 0 && segDag >= 0)
                    {
                        firstLeftSillDag = segDag;
                        firstRightSillDag = segDag;
                    }
                    if (isWinOpening && logY < winBottomY && segDag >= 0)
                    {
                        lastWindowSillDag = segDag;
                    }
                }

                // Lento sirasi aciklik ustunu kapatiyorsa BuckFrame kasalarina da DAG bagi ekle
                if (hasOpening && emittedBuckFrames && logY >= buckTopWorldY - 0.05f && logY < buckTopWorldY + coursePitch)
                {
                    for (int s = 0; s < curCount; s++)
                    {
                        if (_curWallSegT0[s] < openT1 - 0.02f && _curWallSegT1[s] > openT0 + 0.02f)
                        {
                            AddDagEdge(outDagEdges, buckDagL, _curWallSegDag[s]);
                            AddDagEdge(outDagEdges, buckDagR, _curWallSegDag[s]);
                        }
                    }
                }

                if (curCount > 0)
                {
                    lastLogTopY = logY + logRadius;
                }

                for (int s = 0; s < curCount; s++)
                {
                    _prevWallSegT0[s] = _curWallSegT0[s];
                    _prevWallSegT1[s] = _curWallSegT1[s];
                    _prevWallSegDag[s] = _curWallSegDag[s];
                }
                prevCount = curCount;
            }

            if (hasOpening && !emittedBuckFrames)
            {
                EmitBuckFramePair(
                    in bay,
                    doorFloorTopY,
                    winBottomY,
                    buckTopWorldY,
                    isWinOpening,
                    openT0,
                    openT1,
                    baySupportDagId,
                    baySupportDagId,
                    out buckDagL,
                    out buckDagR,
                    outElements,
                    outMacroVolumes,
                    outDagEmits,
                    outDagEdges);
                emittedBuckFrames = true;
                if (prevCount == 0 && buckDagL >= 0)
                {
                    _prevWallSegDag[0] = buckDagL;
                    _prevWallSegDag[1] = buckDagR;
                    prevCount = buckDagR >= 0 ? 2 : 1;
                }
            }

            // 1.-2. kat birlesim ve X/Z stagger kaynakli ust bosluk icin yarim-kutuk / kapama kirisi (gap <= 0.02m)
            float remTopGap = ceilingBottomY - lastLogTopY;
            if (remTopGap >= 0.025f)
            {
                float closureY = ceilingBottomY - 0.045f;
                float closureDiam = MathF.Min(0.26f, MathF.Max(0.16f, (closureY - lastLogTopY) * 2f));
                float closureRad = closureDiam * 0.5f;
                bool closureInHole =
                    ((opening == WallOpeningKind.Door || opening == WallOpeningKind.WideArchPortal) &&
                     (closureY - closureRad < doorTopWorldY - 0.005f) &&
                     (closureY + closureRad > doorFloorTopY + 0.005f)) ||
                    (isWinOpening &&
                     (closureY + closureRad > winBottomY + 0.005f) &&
                     (closureY - closureRad < winTopWorldY - 0.005f));

                int curCount = 0;
                if (closureInHole)
                {
                    if (hasSplitOpening)
                    {
                        EmitNotchedWallCourseSegment(
                            in bay, closureY, closureDiam, dirW2, cylRot, courseIdx,
                            0f, openT0,
                            cornerOverhangA ? LogCrownOverhangM : 0f, 0f,
                            baySupportDagId, buckDagL, buckDagR,
                            isGroundSill: false,
                            prevCount, ref curCount,
                            outElements, outDagEmits, outDagEdges);
                        EmitNotchedWallCourseSegment(
                            in bay, closureY, closureDiam, dirW2, cylRot, courseIdx,
                            openT1, 1f,
                            0f, cornerOverhangB ? LogCrownOverhangM : 0f,
                            baySupportDagId, buckDagL, buckDagR,
                            isGroundSill: false,
                            prevCount, ref curCount,
                            outElements, outDagEmits, outDagEdges);
                    }
                }
                else
                {
                    EmitNotchedWallCourseSegment(
                        in bay, closureY, closureDiam, dirW2, cylRot, courseIdx,
                        0f, 1f,
                        cornerOverhangA ? LogCrownOverhangM : 0f,
                        cornerOverhangB ? LogCrownOverhangM : 0f,
                        baySupportDagId, buckDagL, buckDagR,
                        isGroundSill: false,
                        prevCount, ref curCount,
                        outElements, outDagEmits, outDagEdges);
                    if (hasOpening && emittedBuckFrames)
                    {
                        for (int s = 0; s < curCount; s++)
                        {
                            if (_curWallSegT0[s] < openT1 - 0.02f && _curWallSegT1[s] > openT0 + 0.02f)
                            {
                                AddDagEdge(outDagEdges, buckDagL, _curWallSegDag[s]);
                                AddDagEdge(outDagEdges, buckDagR, _curWallSegDag[s]);
                            }
                        }
                    }
                }

                if (curCount > 0)
                {
                    for (int s = 0; s < curCount; s++)
                    {
                        _prevWallSegT0[s] = _curWallSegT0[s];
                        _prevWallSegT1[s] = _curWallSegT1[s];
                        _prevWallSegDag[s] = _curWallSegDag[s];
                    }
                    prevCount = curCount;
                }
            }

            return prevCount;
        }

        private void EmitBuckFramePair(
            in ModularWallBay bay,
            float doorFloorTopY,
            float winBottomY,
            float maxTopY,
            bool isWindow,
            float openT0,
            float openT1,
            int parentDagL,
            int parentDagR,
            out int buckDagL,
            out int buckDagR,
            List<PlanElementEmit> outElements,
            List<PlannerMacroVolume> outMacroVolumes,
            List<StructuredPlanEmit> outDagEmits,
            List<DagEdgePair> outDagEdges)
        {
            float botY = isWindow ? winBottomY : doorFloorTopY;
            float buckH = isWindow
                ? MathF.Max(0.95f, maxTopY - botY)
                : MathF.Max(2.20f, maxTopY - botY);
            float midY = botY + buckH * 0.5f;
            float rad = DefaultBuckFrameDiameterM * 0.5f;
            Vector3 he = new Vector3(rad, buckH * 0.5f, rad);

            Vector2 posL2 = Vector2.Lerp(bay.WorldA, bay.WorldB, openT0);
            Vector2 posR2 = Vector2.Lerp(bay.WorldA, bay.WorldB, openT1);
            Vector3 posL = new Vector3(posL2.X, midY, posL2.Y);
            Vector3 posR = new Vector3(posR2.X, midY, posR2.Y);

            buckDagL = AppendPhysicalElementAndDag(
                outElements,
                outDagEmits,
                new PlanElementEmit
                {
                    Kind = PlanElementKind.FloorBeam,
                    Stage = PlanBuildStage.Stage2_Walls,
                    StoryIndex = bay.StoryIndex,
                    WallBayId = bay.BayId,
                    Position = posL,
                    Rotation = Quaternion.Identity,
                    LengthM = buckH,
                    DiameterM = DefaultBuckFrameDiameterM,
                    HalfExtents = he,
                    IsGrounded = false,
                    IsBuiltLocked = bay.IsBuiltLocked
                },
                DagLayer.L2a_WallLog,
                DagRequiredTool.TimberLog,
                courseIndex: 0,
                plannedEmbedDepthM: 0f,
                needsPostGrooveOrMortise: false);

            buckDagR = AppendPhysicalElementAndDag(
                outElements,
                outDagEmits,
                new PlanElementEmit
                {
                    Kind = PlanElementKind.FloorBeam,
                    Stage = PlanBuildStage.Stage2_Walls,
                    StoryIndex = bay.StoryIndex,
                    WallBayId = bay.BayId,
                    Position = posR,
                    Rotation = Quaternion.Identity,
                    LengthM = buckH,
                    DiameterM = DefaultBuckFrameDiameterM,
                    HalfExtents = he,
                    IsGrounded = false,
                    IsBuiltLocked = bay.IsBuiltLocked
                },
                DagLayer.L2a_WallLog,
                DagRequiredTool.TimberLog,
                courseIndex: 0,
                plannedEmbedDepthM: 0f,
                needsPostGrooveOrMortise: false);

            outMacroVolumes.Add(new PlannerMacroVolume
            {
                Position = posL,
                Rotation = Quaternion.Identity,
                HalfExtents = he,
                Kind = PlanElementKind.FloorBeam,
                Stage = PlanBuildStage.Stage2_Walls,
                StoryIndex = bay.StoryIndex,
                IsCylinder = false
            });
            outMacroVolumes.Add(new PlannerMacroVolume
            {
                Position = posR,
                Rotation = Quaternion.Identity,
                HalfExtents = he,
                Kind = PlanElementKind.FloorBeam,
                Stage = PlanBuildStage.Stage2_Walls,
                StoryIndex = bay.StoryIndex,
                IsCylinder = false
            });

            AddDagEdge(outDagEdges, parentDagL, buckDagL);
            AddDagEdge(outDagEdges, parentDagR, buckDagR);
        }

        private int EmitNotchedWallCourseSegment(
            in ModularWallBay bay,
            float logY,
            float logDiam,
            Vector2 dirW2,
            Quaternion cylRot,
            int courseIdx,
            float t0,
            float t1,
            float extA,
            float extB,
            int baySupportDagId,
            int buckDagL,
            int buckDagR,
            bool isGroundSill,
            int prevCount,
            ref int curCount,
            List<PlanElementEmit> outElements,
            List<StructuredPlanEmit> outDagEmits,
            List<DagEdgePair> outDagEdges)
        {
            float baseSegLen = (t1 - t0) * bay.SpanM;
            float segLen = baseSegLen + extA + extB;
            if (segLen < 0.25f) return -1;

            float logRadius = logDiam * 0.5f;
            Vector2 wA = Vector2.Lerp(bay.WorldA, bay.WorldB, t0) - dirW2 * extA;
            Vector2 wB = Vector2.Lerp(bay.WorldA, bay.WorldB, t1) + dirW2 * extB;
            Vector2 midW = (wA + wB) * 0.5f;
            Vector3 worldPos = new Vector3(midW.X, logY, midW.Y);

            int dagId = AppendPhysicalElementAndDag(
                outElements,
                outDagEmits,
                new PlanElementEmit
                {
                    Kind = PlanElementKind.WallLog,
                    Stage = PlanBuildStage.Stage2_Walls,
                    StoryIndex = bay.StoryIndex,
                    WallBayId = bay.BayId,
                    Position = worldPos,
                    Rotation = cylRot,
                    LengthM = segLen,
                    DiameterM = logDiam,
                    HalfExtents = new Vector3(logRadius, segLen * 0.5f, logRadius),
                    IsGrounded = isGroundSill,
                    IsBuiltLocked = bay.IsBuiltLocked
                },
                DagLayer.L2a_WallLog,
                DagRequiredTool.TimberLog,
                courseIndex: courseIdx,
                plannedEmbedDepthM: 0f,
                needsPostGrooveOrMortise: true,
                targetLengthOverrideM: segLen);

            bool linkedPrevCourse = false;
            if (courseIdx > 0 && prevCount > 0)
            {
                for (int p = 0; p < prevCount; p++)
                {
                    float ov0 = MathF.Max(t0, _prevWallSegT0[p]);
                    float ov1 = MathF.Min(t1, _prevWallSegT1[p]);
                    if (ov1 - ov0 > 0.04f)
                    {
                        AddDagEdge(outDagEdges, _prevWallSegDag[p], dagId);
                        linkedPrevCourse = true;
                    }
                }
            }

            if (!linkedPrevCourse)
            {
                if (courseIdx > 0 && (buckDagL >= 0 || buckDagR >= 0))
                {
                    AddDagEdge(outDagEdges, buckDagL, dagId);
                    AddDagEdge(outDagEdges, buckDagR, dagId);
                }
                else
                {
                    AddDagEdge(outDagEdges, baySupportDagId, dagId);
                }
            }

            if (curCount < _curWallSegDag.Length)
            {
                _curWallSegT0[curCount] = t0;
                _curWallSegT1[curCount] = t1;
                _curWallSegDag[curCount] = dagId;
                curCount++;
            }

            return dagId;
        }

        private static bool IsCrownOverhangCorner(ModularBuildingPlanGraph graph, int postIndex)
        {
            if ((uint)postIndex >= (uint)graph.Posts.Count) return true;
            PostRoleFlags roles = graph.Posts[postIndex].Roles;
            if ((roles & PostRoleFlags.ExteriorCorner) != 0) return true;
            // Duz duvar ara ek yeri (BaySubdivision tek basina) ise komsu kutukle cakismamasi icin tasma ekleme
            if ((roles & PostRoleFlags.BaySubdivision) != 0) return false;
            return true;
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
            float halfThick = CanonicalCarpentrySpec.ModularWallLogDiameterM * 0.48f;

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
                Kind = PlanElementKind.WallLog,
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

            // Zemin nem kesen taban yastik kirisleri (diam = 0.16f >= 0.14f, cevre X/Z + ic izgaralar)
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
                            IsCylinder = true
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
                            IsCylinder = true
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
            float plankY = storyBaseY + 0.16f - plankThick * 0.5f; // Bitmis ust kot: storyBaseY + 0.16m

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

            // Yatay ana kirisler (X boyunca, <= 3.20m)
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

            // Dikey doseme kirisleri (Z boyunca her 1.60m'de, <= 3.20m)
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
            float plankY = deckY + CanonicalCarpentrySpec.BeamDiameterM * 0.5f + plankThick * 0.5f;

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

            float diam = CanonicalCarpentrySpec.BeamDiameterM;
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
                IsCylinder = true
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
            float stringerDiam = CanonicalCarpentrySpec.BeamDiameterM;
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
                    IsCylinder = true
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
                    IsCylinder = true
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

            // Cati kalkan dikmesi gerekirse duvar sutunu (Post/L1_Post) yerine cati katmaninda RidgeOrTieBeam makas dikmesi olarak yay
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
                    IsCylinder = true
                });

                AddDagEdge(outDagEdges, supportPlateDag, kingDag);
                if ((uint)kp.KingPostId < (uint)_kingPostDagIds.Length)
                {
                    _kingPostDagIds[kp.KingPostId] = kingDag;
                }
            }

            // Kalkan ucgen kutukleri (GableTriangleLogs -> L2a_WallLog, kertikli)
            for (int i = 0; i < roofResult.GableTriangleLogs.Count; i++)
            {
                GableTriangleLogSpec glog = roofResult.GableTriangleLogs[i];
                if (glog.LengthM < 0.25f) continue;

                int plateDag = GetBayPlateDagId(glog.WallBayId);
                if (plateDag < 0) plateDag = FindSupportingStoryBeamDag(topStory, new Vector2(glog.CenterLocal.X, glog.CenterLocal.Z), 0.75f);
                if (plateDag < 0) plateDag = FindAnyNearestStoryBeamDag(topStory, new Vector2(glog.CenterLocal.X, glog.CenterLocal.Z));

                float diam = glog.DiameterM > 0.05f ? glog.DiameterM : CanonicalCarpentrySpec.WallLogDiameterM;
                Quaternion worldRot = Quaternion.Normalize(qYaw * glog.RotationLocal);
                bool hasBaySlot = (uint)glog.WallBayId < (uint)_gableLastCourseDagByBay.Length;

                if (glog.LengthM > 3.60f)
                {
                    float halfLen = glog.LengthM * 0.5f;
                    Vector3 axisLocal = Vector3.Normalize(Vector3.Transform(Vector3.UnitY, glog.RotationLocal));
                    Vector3 heHalf = new Vector3(diam * 0.5f, halfLen * 0.5f, diam * 0.5f);

                    Vector3 leftW = graph.LocalToWorld3D(glog.CenterLocal - axisLocal * (halfLen * 0.5f));
                    int leftDag = AppendPhysicalElementAndDag(
                        outElements, outDagEmits,
                        new PlanElementEmit
                        {
                            Kind = PlanElementKind.WallLog,
                            Stage = PlanBuildStage.Stage4_RaftersAndRoof,
                            StoryIndex = topStory,
                            WallBayId = glog.WallBayId,
                            Position = leftW,
                            Rotation = worldRot,
                            LengthM = halfLen,
                            DiameterM = diam,
                            HalfExtents = heHalf,
                            IsGrounded = false,
                            IsBuiltLocked = false
                        },
                        DagLayer.L2a_WallLog, DagRequiredTool.TimberLog, glog.CourseIndex, 0f, true);

                    outMacroVolumes.Add(new PlannerMacroVolume
                    {
                        Position = leftW,
                        Rotation = worldRot,
                        HalfExtents = heHalf,
                        Kind = PlanElementKind.WallLog,
                        Stage = PlanBuildStage.Stage4_RaftersAndRoof,
                        StoryIndex = topStory,
                        IsCylinder = true
                    });

                    int prevLeft = (glog.CourseIndex > 0 && hasBaySlot) ? _gableLastCourseDagByBay[glog.WallBayId] : -1;
                    AddDagEdge(outDagEdges, prevLeft >= 0 ? prevLeft : plateDag, leftDag);

                    Vector3 rightW = graph.LocalToWorld3D(glog.CenterLocal + axisLocal * (halfLen * 0.5f));
                    int rightDag = AppendPhysicalElementAndDag(
                        outElements, outDagEmits,
                        new PlanElementEmit
                        {
                            Kind = PlanElementKind.WallLog,
                            Stage = PlanBuildStage.Stage4_RaftersAndRoof,
                            StoryIndex = topStory,
                            WallBayId = glog.WallBayId,
                            Position = rightW,
                            Rotation = worldRot,
                            LengthM = halfLen,
                            DiameterM = diam,
                            HalfExtents = heHalf,
                            IsGrounded = false,
                            IsBuiltLocked = false
                        },
                        DagLayer.L2a_WallLog, DagRequiredTool.TimberLog, glog.CourseIndex, 0f, true);

                    outMacroVolumes.Add(new PlannerMacroVolume
                    {
                        Position = rightW,
                        Rotation = worldRot,
                        HalfExtents = heHalf,
                        Kind = PlanElementKind.WallLog,
                        Stage = PlanBuildStage.Stage4_RaftersAndRoof,
                        StoryIndex = topStory,
                        IsCylinder = true
                    });

                    int prevRight = (glog.CourseIndex > 0 && hasBaySlot) ? _gableLastCourseDagRightByBay[glog.WallBayId] : -1;
                    if (prevRight < 0) prevRight = prevLeft;
                    AddDagEdge(outDagEdges, prevRight >= 0 ? prevRight : plateDag, rightDag);

                    if (hasBaySlot)
                    {
                        _gableLastCourseDagByBay[glog.WallBayId] = leftDag;
                        _gableLastCourseDagRightByBay[glog.WallBayId] = rightDag;
                    }
                }
                else
                {
                    Vector3 worldPos = graph.LocalToWorld3D(glog.CenterLocal);
                    Vector3 he = new Vector3(diam * 0.5f, glog.LengthM * 0.5f, diam * 0.5f);

                    int gDag = AppendPhysicalElementAndDag(
                        outElements, outDagEmits,
                        new PlanElementEmit
                        {
                            Kind = PlanElementKind.WallLog,
                            Stage = PlanBuildStage.Stage4_RaftersAndRoof,
                            StoryIndex = topStory,
                            WallBayId = glog.WallBayId,
                            Position = worldPos,
                            Rotation = worldRot,
                            LengthM = glog.LengthM,
                            DiameterM = diam,
                            HalfExtents = he,
                            IsGrounded = false,
                            IsBuiltLocked = false
                        },
                        DagLayer.L2a_WallLog, DagRequiredTool.TimberLog, glog.CourseIndex, 0f, true);

                    outMacroVolumes.Add(new PlannerMacroVolume
                    {
                        Position = worldPos,
                        Rotation = worldRot,
                        HalfExtents = he,
                        Kind = PlanElementKind.WallLog,
                        Stage = PlanBuildStage.Stage4_RaftersAndRoof,
                        StoryIndex = topStory,
                        IsCylinder = true
                    });

                    int prevL = (glog.CourseIndex > 0 && hasBaySlot) ? _gableLastCourseDagByBay[glog.WallBayId] : -1;
                    int prevR = (glog.CourseIndex > 0 && hasBaySlot) ? _gableLastCourseDagRightByBay[glog.WallBayId] : -1;
                    if (prevL >= 0)
                    {
                        AddDagEdge(outDagEdges, prevL, gDag);
                        if (prevR >= 0 && prevR != prevL) AddDagEdge(outDagEdges, prevR, gDag);
                    }
                    else
                    {
                        AddDagEdge(outDagEdges, plateDag, gDag);
                    }

                    if (hasBaySlot)
                    {
                        _gableLastCourseDagByBay[glog.WallBayId] = gDag;
                        _gableLastCourseDagRightByBay[glog.WallBayId] = gDag;
                    }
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
                                DagLayer.L4a_RidgeAndRafter,
                                DagRequiredTool.TimberLog,
                                courseIndex: 0,
                                plannedEmbedDepthM: 0f,
                                needsPostGrooveOrMortise: false);

                            outMacroVolumes.Add(new PlannerMacroVolume
                            {
                                Position = kingWorldPos,
                                Rotation = Quaternion.Identity,
                                HalfExtents = kingHe,
                                Kind = PlanElementKind.RidgeOrTieBeam,
                                Stage = PlanBuildStage.Stage4_RaftersAndRoof,
                                StoryIndex = topStory,
                                IsCylinder = true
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
                        IsCylinder = true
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

                    float diam = raf.DiameterM > 0.05f ? raf.DiameterM : CanonicalCarpentrySpec.RafterDiameterM;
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
                            IsCylinder = true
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

            // Cati kaplama tahtalari (L4b_RoofPlank)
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

            // Mahya kapak tahtalari (L4c_RidgeCap)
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
            float tieDiam = CanonicalCarpentrySpec.TieBeamDiameterM;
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

            if (graph.StoryCount <= 1)
            {
                bool emitZTrussFirst = (maxGx - minGx) >= (maxGz - minGz);
                if (emitZTrussFirst)
                {
                    EmitAtticTieBeamAxisPass(graph, topStory, eaveY, minGx, maxGx, minGz, maxGz, tieDiam, tieRad, alongZ: true, maxRunCellsFilter: 4, maxSegCells: 4, outElements, outMacroVolumes, outDagEmits, outDagEdges);
                    EmitAtticTieBeamAxisPass(graph, topStory, eaveY, minGx, maxGx, minGz, maxGz, tieDiam, tieRad, alongZ: false, maxRunCellsFilter: 4, maxSegCells: 4, outElements, outMacroVolumes, outDagEmits, outDagEdges);
                }
                else
                {
                    EmitAtticTieBeamAxisPass(graph, topStory, eaveY, minGx, maxGx, minGz, maxGz, tieDiam, tieRad, alongZ: false, maxRunCellsFilter: 4, maxSegCells: 4, outElements, outMacroVolumes, outDagEmits, outDagEdges);
                    EmitAtticTieBeamAxisPass(graph, topStory, eaveY, minGx, maxGx, minGz, maxGz, tieDiam, tieRad, alongZ: true, maxRunCellsFilter: 4, maxSegCells: 4, outElements, outMacroVolumes, outDagEmits, outDagEdges);
                }
                EmitAtticTieBeamAxisPass(graph, topStory, eaveY, minGx, maxGx, minGz, maxGz, tieDiam, tieRad, alongZ: false, maxRunCellsFilter: int.MaxValue, maxSegCells: 2, outElements, outMacroVolumes, outDagEmits, outDagEdges);
                EmitAtticTieBeamAxisPass(graph, topStory, eaveY, minGx, maxGx, minGz, maxGz, tieDiam, tieRad, alongZ: true, maxRunCellsFilter: int.MaxValue, maxSegCells: 2, outElements, outMacroVolumes, outDagEmits, outDagEdges);
            }
            else
            {
                EmitAtticTieBeamAxisPass(graph, topStory, eaveY, minGx, maxGx, minGz, maxGz, tieDiam, tieRad, alongZ: false, maxRunCellsFilter: int.MaxValue, maxSegCells: 2, outElements, outMacroVolumes, outDagEmits, outDagEdges);
                EmitAtticTieBeamAxisPass(graph, topStory, eaveY, minGx, maxGx, minGz, maxGz, tieDiam, tieRad, alongZ: true, maxRunCellsFilter: int.MaxValue, maxSegCells: 2, outElements, outMacroVolumes, outDagEmits, outDagEdges);
            }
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
            int maxRunCellsFilter,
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
                        if (runEnd - runStart > maxRunCellsFilter) continue;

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
                                    IsCylinder = true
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
                        if (runEnd - runStart > maxRunCellsFilter) continue;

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
                                    IsCylinder = true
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

        private static void EmitLegacyNotchedWallWithOpenings(
            Vector2 pA,
            Vector2 pB,
            Vector2 fAxis,
            Vector2 rAxis,
            float storyBaseY,
            float storyHeightM,
            int storyIndex,
            bool hasDoor,
            float doorWidthM,
            int windowCount,
            bool isLocked,
            bool isExteriorWall,
            ref int bayId,
            List<PlanElementEmit> outElements,
            List<PlanOpeningEmit> outOpenings)
        {
            Vector2 delta = pB - pA;
            float totalLen = delta.Length();
            if (totalLen < 0.4f) return;

            int thisBay = bayId++;
            Vector2 dir = delta / totalLen;
            Quaternion wallRot = CreateFromToUp(new Vector3(dir.X, 0f, dir.Y));

            bool isAxisX = MathF.Abs(Vector2.Dot(delta, rAxis)) >= MathF.Abs(Vector2.Dot(delta, fAxis));
            float coursePitch = CanonicalCarpentrySpec.WallCoursePitchM;
            float staggerY = isAxisX ? 0f : (coursePitch * 0.5f);

            bool emitDoor = hasDoor && totalLen >= 2.2f;
            float doorCenterT = 0.5f;
            float doorHalfT = emitDoor ? MathF.Min(0.42f, (doorWidthM * 0.5f) / totalLen) : 0f;
            float winSpan = MathF.Min(1.55f, totalLen * 0.28f);
            float winHalfT = (winSpan * 0.5f) / totalLen;

            if (emitDoor)
            {
                Vector2 dc = Vector2.Lerp(pA, pB, doorCenterT);
                outOpenings.Add(new PlanOpeningEmit
                {
                    WallBayId = thisBay,
                    StoryIndex = storyIndex,
                    BaseCenter = new Vector3(dc.X, storyBaseY, dc.Y),
                    Rotation = wallRot,
                    SpanM = doorWidthM,
                    IsWindow = false
                });
                EmitLegacyBuckFrame(Vector2.Lerp(pA, pB, doorCenterT - doorHalfT), storyBaseY, 2.26f, storyIndex, thisBay, isLocked, outElements);
                EmitLegacyBuckFrame(Vector2.Lerp(pA, pB, doorCenterT + doorHalfT), storyBaseY, 2.26f, storyIndex, thisBay, isLocked, outElements);
            }

            if (windowCount > 0 && totalLen >= 2.6f)
            {
                for (int w = 0; w < windowCount; w++)
                {
                    float wt = windowCount == 1 ? (emitDoor ? 0.80f : 0.50f) : ((float)(w + 1) / (windowCount + 1));
                    if (emitDoor && MathF.Abs(wt - doorCenterT) < doorHalfT + 0.14f) continue;
                    Vector2 wc = Vector2.Lerp(pA, pB, wt);
                    outOpenings.Add(new PlanOpeningEmit
                    {
                        WallBayId = thisBay,
                        StoryIndex = storyIndex,
                        BaseCenter = new Vector3(wc.X, storyBaseY + 0.85f, wc.Y),
                        Rotation = wallRot,
                        SpanM = winSpan,
                        IsWindow = true
                    });
                    EmitLegacyBuckFrame(Vector2.Lerp(pA, pB, wt - winHalfT), storyBaseY + 0.85f, 1.05f, storyIndex, thisBay, isLocked, outElements);
                    EmitLegacyBuckFrame(Vector2.Lerp(pA, pB, wt + winHalfT), storyBaseY + 0.85f, 1.05f, storyIndex, thisBay, isLocked, outElements);
                }
            }

            float logDiam = DefaultWallLogDiameterM;
            float maxLogCenterY = storyBaseY + storyHeightM - (DefaultBeamDiameterM * 0.5f) - (logDiam * 0.40f);
            float firstCourseOffsetY = MathF.Max(0.16f, logDiam * 0.5f * 0.96f);
            var holes = AcquireWallHoles();
            int courseIdx = 0;

            for (float logY = storyBaseY + firstCourseOffsetY + staggerY; logY <= maxLogCenterY + 1e-4f; logY += coursePitch, courseIdx++)
            {
                float relY = logY - storyBaseY;
                holes.Clear();
                if (emitDoor && relY < 2.26f)
                {
                    holes.Add((doorCenterT - doorHalfT, doorCenterT + doorHalfT));
                }
                if (windowCount > 0 && totalLen >= 2.6f && relY >= 0.85f && relY <= 1.85f)
                {
                    for (int w = 0; w < windowCount; w++)
                    {
                        float wt = windowCount == 1 ? (emitDoor ? 0.80f : 0.50f) : ((float)(w + 1) / (windowCount + 1));
                        if (emitDoor && MathF.Abs(wt - doorCenterT) < doorHalfT + 0.14f) continue;
                        holes.Add((wt - winHalfT, wt + winHalfT));
                    }
                }

                holes.Sort((x, y) => x.t0.CompareTo(y.t0));
                float cursorT = 0f;
                for (int hi = 0; hi <= holes.Count; hi++)
                {
                    float segEndT = hi < holes.Count ? holes[hi].t0 : 1f;
                    if (segEndT - cursorT > 0.03f)
                    {
                        float extA = (isExteriorWall && cursorT <= 1e-4f) ? LogCrownOverhangM : 0f;
                        float extB = (isExteriorWall && segEndT >= 1f - 1e-4f) ? LogCrownOverhangM : 0f;
                        Vector2 segA = Vector2.Lerp(pA, pB, cursorT) - dir * extA;
                        Vector2 segB = Vector2.Lerp(pA, pB, segEndT) + dir * extB;
                        float segLen = Vector2.Distance(segA, segB);
                        if (segLen >= 0.30f)
                        {
                            Vector2 mid = (segA + segB) * 0.5f;
                            outElements.Add(new PlanElementEmit
                            {
                                Kind = PlanElementKind.WallLog,
                                Stage = PlanBuildStage.Stage2_Walls,
                                StoryIndex = storyIndex,
                                WallBayId = thisBay,
                                Position = new Vector3(mid.X, logY, mid.Y),
                                Rotation = wallRot,
                                LengthM = segLen,
                                DiameterM = logDiam,
                                HalfExtents = new Vector3(logDiam * 0.5f, segLen * 0.5f, logDiam * 0.5f),
                                IsGrounded = storyIndex == 0 && courseIdx == 0,
                                IsBuiltLocked = isLocked
                            });
                        }
                    }
                    if (hi < holes.Count && holes[hi].t1 > cursorT) cursorT = holes[hi].t1;
                }
            }
        }

        private static void EmitLegacyBuckFrame(
            Vector2 posXZ,
            float baseY,
            float heightM,
            int storyIndex,
            int bayId,
            bool isLocked,
            List<PlanElementEmit> outElements)
        {
            outElements.Add(new PlanElementEmit
            {
                Kind = PlanElementKind.FloorBeam,
                Stage = PlanBuildStage.Stage2_Walls,
                StoryIndex = storyIndex,
                WallBayId = bayId,
                Position = new Vector3(posXZ.X, baseY + heightM * 0.5f, posXZ.Y),
                Rotation = Quaternion.Identity,
                LengthM = heightM,
                DiameterM = DefaultBuckFrameDiameterM,
                HalfExtents = new Vector3(DefaultBuckFrameDiameterM * 0.5f, heightM * 0.5f, DefaultBuckFrameDiameterM * 0.5f),
                IsGrounded = false,
                IsBuiltLocked = isLocked
            });
        }

        private static void EmitSegmentedBeamLine(
            Vector2 a,
            Vector2 b,
            float y,
            int storyIndex,
            PlanElementKind kind,
            PlanBuildStage stage,
            float diameterM,
            bool isLocked,
            List<PlanElementEmit> outElements)
        {
            Vector2 d = b - a;
            float len = d.Length();
            if (len < 0.30f) return;
            Quaternion q = CreateFromToUp(new Vector3(d.X / len, 0f, d.Y / len));
            int segs = System.Math.Max(1, (int)MathF.Ceiling(len / HousePlanGraph.DefaultMaxBaySpanM));
            float segLen = len / segs;
            for (int s = 0; s < segs; s++)
            {
                Vector2 mid = Vector2.Lerp(a, b, (s + 0.5f) / segs);
                outElements.Add(new PlanElementEmit
                {
                    Kind = kind,
                    Stage = stage,
                    StoryIndex = storyIndex,
                    WallBayId = 0,
                    Position = new Vector3(mid.X, y, mid.Y),
                    Rotation = q,
                    LengthM = segLen,
                    DiameterM = diameterM,
                    HalfExtents = new Vector3(diameterM * 0.5f, segLen * 0.5f, diameterM * 0.5f),
                    IsGrounded = false,
                    IsBuiltLocked = isLocked
                });
            }
        }

        private static void EmitLegacyInteriorFloorBeamsAndPlanks(
            HousePlanGraph graph,
            Vector2 fAxis,
            Vector2 rAxis,
            List<PlanElementEmit> outElements,
            List<PlanCoverageZoneSpec> outCoverageZones)
        {
            ComputeLocalBounds(graph, fAxis, rAxis, out float minF, out float maxF, out float minR, out float maxR);
            float spanF = maxF - minF;
            float spanR = maxR - minR;
            if (spanF < 0.5f || spanR < 0.5f) return;

            int startStory = graph.StoryCount >= 2 ? 1 : (graph.RoofStyle == RoofStylePreset.FlatTerrace ? 1 : 99);
            int endStory = graph.RoofStyle == RoofStylePreset.FlatTerrace ? graph.StoryCount : graph.StoryCount - 1;
            Quaternion plankRot = CreateLookRotation(new Vector3(fAxis.X, 0f, fAxis.Y), Vector3.UnitY);
            var clippedSegs = AcquireClippedSegs();
            clippedSegs.Clear();

            for (int s = startStory; s <= endStory; s++)
            {
                float deckY = graph.BaseGroundY + s * graph.StoryHeightM;
                int joistCount = System.Math.Max(2, (int)MathF.Ceiling(spanF / 1.80f));
                float bayLenF = spanF / joistCount;

                for (int j = 1; j < joistCount; j++)
                {
                    float pf = minF + bayLenF * j;
                    ClipLineInsidePolygonAnalytical(graph, graph.CentroidXZ + fAxis * pf, rAxis, clippedSegs);
                    for (int k = 0; k < clippedSegs.Count; k++)
                    {
                        if (Vector2.Distance(clippedSegs[k].A, clippedSegs[k].B) >= 0.80f)
                        {
                            EmitSegmentedBeamLine(clippedSegs[k].A, clippedSegs[k].B, deckY, s, PlanElementKind.FloorBeam, PlanBuildStage.Stage3_BeamsAndFloor, DefaultBeamDiameterM, false, outElements);
                        }
                    }
                }

                Vector2 deckCenter2 = graph.CentroidXZ + fAxis * ((minF + maxF) * 0.5f) + rAxis * ((minR + maxR) * 0.5f);
                outCoverageZones.Add(new PlanCoverageZoneSpec
                {
                    Stage = PlanBuildStage.Stage3_BeamsAndFloor,
                    ElementKind = PlanElementKind.FloorPlank,
                    Center = new Vector3(deckCenter2.X, deckY + 0.16f, deckCenter2.Y),
                    Rotation = plankRot,
                    HalfExtents = new Vector3(spanR * 0.48f, 0.25f, spanF * 0.48f)
                });

                int rows = System.Math.Max(1, (int)MathF.Floor(spanR / (CanonicalPlankPitchM * 2f)));
                float stepR = spanR / rows;
                float plankY = deckY + DefaultBeamDiameterM * 0.5f + CanonicalPlankThickM * 0.5f;

                for (int r = 0; r < rows; r++)
                {
                    float pr = minR + (r + 0.5f) * stepR;
                    ClipLineInsidePolygonAnalytical(graph, graph.CentroidXZ + rAxis * pr, fAxis, clippedSegs);
                    for (int k = 0; k < clippedSegs.Count; k++)
                    {
                        float f0 = Vector2.Dot(clippedSegs[k].A - graph.CentroidXZ, fAxis);
                        float f1 = Vector2.Dot(clippedSegs[k].B - graph.CentroidXZ, fAxis);
                        if (f1 < f0) { float tmp = f0; f0 = f1; f1 = tmp; }
                        if (f1 - f0 < 0.40f) continue;

                        int subSegs = System.Math.Max(1, (int)MathF.Ceiling((f1 - f0) / CanonicalPlankLengthM));
                        float subLen = (f1 - f0) / subSegs;
                        for (int sb = 0; sb < subSegs; sb++)
                        {
                            float pfMid = f0 + (sb + 0.5f) * subLen;
                            Vector2 p2 = graph.CentroidXZ + fAxis * pfMid + rAxis * pr;
                            outElements.Add(new PlanElementEmit
                            {
                                Kind = PlanElementKind.FloorPlank,
                                Stage = PlanBuildStage.Stage3_BeamsAndFloor,
                                StoryIndex = s,
                                WallBayId = 0,
                                Position = new Vector3(p2.X, plankY, p2.Y),
                                Rotation = plankRot,
                                LengthM = subLen,
                                DiameterM = CanonicalPlankWidthM,
                                HalfExtents = new Vector3(stepR * 0.48f, CanonicalPlankThickM * 0.5f, subLen * 0.5f),
                                IsGrounded = false,
                                IsBuiltLocked = false
                            });
                        }
                    }
                }
            }
        }

        private static void EmitLegacyRoofStructureAndSheathing(
            HousePlanGraph graph,
            Vector2 fAxis,
            Vector2 rAxis,
            List<PlanElementEmit> outElements,
            List<PlanCoverageZoneSpec> outCoverageZones)
        {
            if (graph.RoofStyle == RoofStylePreset.FlatTerrace) return;

            ComputeLocalBounds(graph, fAxis, rAxis, out float minF, out float maxF, out float minR, out float maxR);
            float spanF = maxF - minF;
            float eaveY = graph.BaseGroundY + graph.StoryCount * graph.StoryHeightM;
            var clippedSegs = AcquireClippedSegs();
            clippedSegs.Clear();

            int baseTieCount = System.Math.Max(2, (int)MathF.Ceiling(spanF / 2.80f));
            for (int t = 1; t < baseTieCount; t++)
            {
                float pf = minF + spanF * ((float)t / baseTieCount);
                ClipLineInsidePolygonAnalytical(graph, graph.CentroidXZ + fAxis * pf, rAxis, clippedSegs);
                for (int k = 0; k < clippedSegs.Count; k++)
                {
                    if (Vector2.Distance(clippedSegs[k].A, clippedSegs[k].B) >= 0.75f)
                    {
                        EmitSegmentedBeamLine(clippedSegs[k].A, clippedSegs[k].B, eaveY, graph.StoryCount - 1, PlanElementKind.RidgeOrTieBeam, PlanBuildStage.Stage4_RaftersAndRoof, DefaultTieBeamDiameterM, false, outElements);
                    }
                }
            }

            for (int i = 0; i < graph.RoofRidgeBeams.Count; i++)
            {
                var rb = graph.RoofRidgeBeams[i];
                Vector3 d = rb.End - rb.Start;
                float len = d.Length();
                if (len < 0.25f) continue;
                int segs = System.Math.Max(1, (int)MathF.Ceiling(len / HousePlanGraph.DefaultMaxBaySpanM));
                float segLen = len / segs;
                Quaternion q = CreateFromToUp(d / len);
                for (int s = 0; s < segs; s++)
                {
                    Vector3 mid = Vector3.Lerp(rb.Start, rb.End, (s + 0.5f) / segs);
                    outElements.Add(new PlanElementEmit
                    {
                        Kind = PlanElementKind.RidgeOrTieBeam,
                        Stage = PlanBuildStage.Stage4_RaftersAndRoof,
                        StoryIndex = graph.StoryCount,
                        WallBayId = 0,
                        Position = mid,
                        Rotation = q,
                        LengthM = segLen,
                        DiameterM = DefaultBeamDiameterM,
                        HalfExtents = new Vector3(DefaultBeamDiameterM * 0.5f, segLen * 0.5f, DefaultBeamDiameterM * 0.5f),
                        IsGrounded = false,
                        IsBuiltLocked = false
                    });
                }
            }

            for (int i = 0; i < graph.RoofRafters.Count; i++)
            {
                var rf = graph.RoofRafters[i];
                Vector3 d = rf.RidgePos - rf.EavePos;
                float len = d.Length();
                if (len < 0.25f) continue;
                int segs = len > 3.30f ? System.Math.Max(2, (int)MathF.Ceiling(len / HousePlanGraph.DefaultMaxBaySpanM)) : 1;
                float segLen = len / segs;
                Quaternion q = CreateFromToUp(d / len);
                for (int s = 0; s < segs; s++)
                {
                    Vector3 mid = Vector3.Lerp(rf.EavePos, rf.RidgePos, (s + 0.5f) / segs);
                    outElements.Add(new PlanElementEmit
                    {
                        Kind = PlanElementKind.Rafter,
                        Stage = PlanBuildStage.Stage4_RaftersAndRoof,
                        StoryIndex = graph.StoryCount,
                        WallBayId = 0,
                        Position = mid,
                        Rotation = q,
                        LengthM = segLen,
                        DiameterM = DefaultRafterDiameterM,
                        HalfExtents = new Vector3(DefaultRafterDiameterM * 0.5f, segLen * 0.5f, DefaultRafterDiameterM * 0.5f),
                        IsGrounded = false,
                        IsBuiltLocked = false
                    });
                }
            }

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

        private static void ComputeLocalBounds(
            HousePlanGraph graph,
            Vector2 fAxis,
            Vector2 rAxis,
            out float minF,
            out float maxF,
            out float minR,
            out float maxR)
        {
            minF = float.MaxValue;
            maxF = float.MinValue;
            minR = float.MaxValue;
            maxR = float.MinValue;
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
        }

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

        private bool HasVertBeamTouchingVertex(int vx, int vz)
        {
            if ((uint)vx >= VertexDim) return false;
            if (vz > 0 && _vertBeamDag[(vz - 1) * VertexDim + vx] >= 0) return true;
            if (vz < GridDim && _vertBeamDag[vz * VertexDim + vx] >= 0) return true;
            return false;
        }
    }
}
