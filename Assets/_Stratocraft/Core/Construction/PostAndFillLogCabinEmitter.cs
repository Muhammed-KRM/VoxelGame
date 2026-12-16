#nullable enable
using System;
using System.Collections.Generic;
using System.Numerics;

namespace Stratocraft.Core.Construction
{
    /// <summary>
    /// 1. Ekol: Sutunlu &amp; Oluklu Kutuk Ev (LogPostAndFill) plan ureticisi.
    /// Hem yeni ModularBuildingPlanGraph + ModularRoofFramingSolver + BlueprintDependencyDag (EmitModular)
    /// hem de geriye donuk uyumlu HousePlanGraph (Emit / EmitMacroPreviewVolumes) akislarini destekler.
    /// </summary>
    public sealed class PostAndFillLogCabinEmitter : IBuildingSchoolPlanEmitter
    {
        public const float DefaultPostDiameterM = CanonicalCarpentrySpec.PostDiameterM;
        public const float DefaultBeamDiameterM = CanonicalCarpentrySpec.BeamDiameterM;
        public const float DefaultTieBeamDiameterM = CanonicalCarpentrySpec.TieBeamDiameterM;
        public const float DefaultWallLogDiameterM = CanonicalCarpentrySpec.WallLogDiameterM;
        public const float DefaultRafterDiameterM = CanonicalCarpentrySpec.RafterDiameterM;
        public const float DefaultPostEmbedM = 0.50f;
        public const float CanonicalPlankWidthM = CanonicalCarpentrySpec.PlankWidthM;
        public const float CanonicalPlankThickM = CanonicalCarpentrySpec.PlankThicknessM;
        public const float CanonicalPlankPitchM = 0.242f;
        public const float CanonicalPlankLengthM = CanonicalCarpentrySpec.CanonicalPlankLengthM;

        private const int GridDim = ModularBuildingPlanGraph.GridDim;
        private const int VertexDim = ModularBuildingPlanGraph.VertexDim;
        private const int CellsPerStory = GridDim * GridDim;
        private const int HorizEdgesPerStory = GridDim * VertexDim;
        private const int VertEdgesPerStory = VertexDim * GridDim;
        private const int VerticesPerStory = VertexDim * VertexDim;
        private const int StairStepCount = 13;

        public BuildingSchoolPlanKind School => BuildingSchoolPlanKind.LogPostAndFill;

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

        /// <summary>
        /// Izometrik planlama modu icin ~35-110 temiz mimari hacim uretir (0-GC instanced hologram cizimi icin).
        /// Hem acik serbest poligonlar hem de kapali evler icin calisir.
        /// </summary>
        public void EmitMacroPreviewVolumes(HousePlanGraph graph, List<PlannerMacroVolume> outVolumes)
        {
            outVolumes.Clear();
            if (graph == null || graph.Vertices.Count == 0) return;

            // 1) Tasiyici direkler + kalkan dikmeleri
            for (int i = 0; i < graph.Columns.Count; i++)
            {
                var col = graph.Columns[i];
                float h = (col.TopY - col.BaseY) + DefaultPostEmbedM;
                float cy = (col.BaseY - DefaultPostEmbedM) + h * 0.5f;
                outVolumes.Add(new PlannerMacroVolume
                {
                    Position = new Vector3(col.PositionXZ.X, cy, col.PositionXZ.Y),
                    Rotation = Quaternion.Identity,
                    HalfExtents = new Vector3(DefaultPostDiameterM * 0.5f, h * 0.5f, DefaultPostDiameterM * 0.5f),
                    Kind = PlanElementKind.Post,
                    Stage = PlanBuildStage.Stage1_Posts,
                    StoryIndex = 0,
                    IsCylinder = true
                });
            }

            for (int i = 0; i < graph.RoofGablePosts.Count; i++)
            {
                var gp = graph.RoofGablePosts[i];
                float h = MathF.Max(0.55f, gp.TopY - gp.BaseY);
                outVolumes.Add(new PlannerMacroVolume
                {
                    Position = new Vector3(gp.PositionXZ.X, gp.BaseY + h * 0.5f, gp.PositionXZ.Y),
                    Rotation = Quaternion.Identity,
                    HalfExtents = new Vector3(0.14f, h * 0.5f, 0.14f),
                    Kind = PlanElementKind.Post,
                    Stage = PlanBuildStage.Stage1_Posts,
                    StoryIndex = graph.StoryCount - 1,
                    IsCylinder = true
                });
            }

            // 2) Surekli duvar panelleri (kapi ve pencere bosluklarina gore temiz bolunmus)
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
                    EmitMacroWallPanels(
                        pA, pB, storyBaseY, graph.StoryHeightM, s,
                        hasDoorOnStory, edge.DoorWidthM, edge.WindowCount, outVolumes);
                }
            }

            for (int iw = 0; iw < graph.InteriorWalls.Count; iw++)
            {
                var wall = graph.InteriorWalls[iw];
                if (wall.StoryIndex >= graph.StoryCount) continue;
                float baseY = graph.BaseGroundY + wall.StoryIndex * graph.StoryHeightM;
                EmitMacroWallPanels(
                    wall.Start, wall.End, baseY, graph.StoryHeightM, wall.StoryIndex,
                    wall.HasDoor, wall.DoorWidthM, 0, outVolumes);
            }

            if (!graph.IsPolygonClosed || graph.Vertices.Count < 3)
            {
                return;
            }

            // 3) Kat doseme plakalari (kapali cokgene analitik kirpilmis temiz seritler)
            Vector2 fAxis = new Vector2(MathF.Sin(graph.PrimaryYawRad), MathF.Cos(graph.PrimaryYawRad));
            Vector2 rAxis = new Vector2(fAxis.Y, -fAxis.X);
            ComputeLocalBounds(graph, fAxis, rAxis, out float minF, out float maxF, out float minR, out float maxR);
            float spanF = MathF.Max(0.5f, maxF - minF);
            Quaternion slabRot = CreateLookRotation(new Vector3(rAxis.X, 0f, rAxis.Y), Vector3.UnitY);

            var clippedSegs = AcquireClippedSegs();
            clippedSegs.Clear();
            int bandCount = graph.Preset == FootprintPreset.Rectangle4 ? 1 : 3;
            float bandStepF = spanF / bandCount;

            for (int s = 1; s < graph.StoryCount; s++)
            {
                float deckY = graph.BaseGroundY + s * graph.StoryHeightM + 0.14f;
                EmitMacroClippedSlabBands(
                    graph, fAxis, rAxis, minF, bandCount, bandStepF, deckY, slabRot,
                    PlanElementKind.FloorPlank, PlanBuildStage.Stage3_BeamsAndFloor, s, clippedSegs, outVolumes);
            }

            // 4) Cati yuzeyleri + mahya kirisleri (veya duz teras plakasi)
            float eaveY = graph.BaseGroundY + graph.StoryCount * graph.StoryHeightM;
            if (graph.RoofStyle == RoofStylePreset.FlatTerrace)
            {
                EmitMacroClippedSlabBands(
                    graph, fAxis, rAxis, minF, bandCount, bandStepF, eaveY + 0.14f, slabRot,
                    PlanElementKind.RoofSheathing, PlanBuildStage.Stage4_RaftersAndRoof, graph.StoryCount, clippedSegs, outVolumes);
                return;
            }

            for (int i = 0; i < graph.RoofRidgeBeams.Count; i++)
            {
                var rb = graph.RoofRidgeBeams[i];
                Vector3 d = rb.End - rb.Start;
                float len = d.Length();
                if (len < 0.25f) continue;
                outVolumes.Add(new PlannerMacroVolume
                {
                    Position = (rb.Start + rb.End) * 0.5f,
                    Rotation = CreateFromToUp(d / len),
                    HalfExtents = new Vector3(DefaultBeamDiameterM * 0.5f, len * 0.5f, DefaultBeamDiameterM * 0.5f),
                    Kind = PlanElementKind.RidgeOrTieBeam,
                    Stage = PlanBuildStage.Stage4_RaftersAndRoof,
                    StoryIndex = graph.StoryCount,
                    IsCylinder = true
                });
            }

            if (graph.RoofStyle == RoofStylePreset.Shed && graph.RoofFaces.Count > 0)
            {
                var face = graph.RoofFaces[0];
                float spanR = MathF.Max(0.5f, maxR - minR);
                float ridgeRise = MathF.Max(0.4f, face.RidgeA.Y - eaveY);
                Vector3 slopeUp = Vector3.Normalize(new Vector3(rAxis.X * spanR, ridgeRise, rAxis.Y * spanR));
                Vector3 slopeNrm = face.SlopeNormal.LengthSquared() > 1e-4f ? Vector3.Normalize(face.SlopeNormal) : Vector3.UnitY;
                Quaternion qShed = CreateLookRotation(slopeUp, slopeNrm);
                float cosPitch = MathF.Max(0.35f, spanR / MathF.Sqrt(spanR * spanR + ridgeRise * ridgeRise));

                int shedBands = graph.Preset == FootprintPreset.Rectangle4 ? 1 : 3;
                float sStepF = spanF / shedBands;
                for (int b = 0; b < shedBands; b++)
                {
                    float pf = minF + (b + 0.5f) * sStepF;
                    ClipLineInsidePolygonAnalytical(graph, graph.CentroidXZ + fAxis * pf, rAxis, clippedSegs);
                    for (int k = 0; k < clippedSegs.Count; k++)
                    {
                        Vector2 a2 = clippedSegs[k].A;
                        Vector2 b2 = clippedSegs[k].B;
                        float rLen = Vector2.Distance(a2, b2);
                        if (rLen < 0.4f) continue;
                        float yA = SampleShedRoofY(graph, a2, rAxis, minR, spanR, eaveY, ridgeRise);
                        float yB = SampleShedRoofY(graph, b2, rAxis, minR, spanR, eaveY, ridgeRise);
                        Vector3 mid3 = new Vector3((a2.X + b2.X) * 0.5f, (yA + yB) * 0.5f, (a2.Y + b2.Y) * 0.5f) + slopeNrm * 0.14f;
                        outVolumes.Add(new PlannerMacroVolume
                        {
                            Position = mid3,
                            Rotation = qShed,
                            HalfExtents = new Vector3(sStepF * 0.49f, 0.06f, (rLen / cosPitch) * 0.5f),
                            Kind = PlanElementKind.RoofSheathing,
                            Stage = PlanBuildStage.Stage4_RaftersAndRoof,
                            StoryIndex = graph.StoryCount,
                            IsCylinder = false
                        });
                    }
                }
                return;
            }

            for (int f = 0; f < graph.RoofFaces.Count; f++)
            {
                var face = graph.RoofFaces[f];
                if (face.IsGableWallFace)
                {
                    // Kalkan ucgenini 2 kademeli temiz duvar paneliyle doldur
                    Vector3 eaveVec = face.EaveB - face.EaveA;
                    float eLen = eaveVec.Length();
                    float gH = face.RidgeA.Y - face.EaveA.Y;
                    if (eLen < 0.4f || gH < 0.35f) continue;
                    Vector3 eDir = eaveVec / eLen;
                    Quaternion gRot = CreateLookRotation(eDir, Vector3.UnitY);
                    Vector3 eMid = (face.EaveA + face.EaveB) * 0.5f;
                    for (int tier = 0; tier < 2; tier++)
                    {
                        float tBot = tier * 0.5f;
                        float tTop = (tier + 1) * 0.5f;
                        float tMid = (tBot + tTop) * 0.5f;
                        float wTier = eLen * (1f - tMid);
                        if (wTier < 0.35f) continue;
                        outVolumes.Add(new PlannerMacroVolume
                        {
                            Position = new Vector3(eMid.X, face.EaveA.Y + gH * tMid, eMid.Z),
                            Rotation = gRot,
                            HalfExtents = new Vector3(DefaultWallLogDiameterM * 0.45f, gH * 0.25f, wTier * 0.5f),
                            Kind = PlanElementKind.WallLog,
                            Stage = PlanBuildStage.Stage2_Walls,
                            StoryIndex = graph.StoryCount - 1,
                            IsCylinder = false
                        });
                    }
                    continue;
                }

                Vector3 eaveMid = (face.EaveA + face.EaveB) * 0.5f;
                Vector3 ridgeMid = (face.RidgeA + face.RidgeB) * 0.5f;
                float slopeLen = Vector3.Distance(eaveMid, ridgeMid);
                float eaveLen = Vector3.Distance(face.EaveA, face.EaveB);
                float ridgeLen = Vector3.Distance(face.RidgeA, face.RidgeB);
                if (slopeLen < 0.35f || eaveLen < 0.35f) continue;

                Vector3 eaveDir = Vector3.Normalize(face.EaveB - face.EaveA);
                Quaternion qFace = CreateLookRotation(eaveDir, face.SlopeNormal);

                bool isTapered = MathF.Abs(eaveLen - ridgeLen) > 0.35f;
                int strips = isTapered ? 2 : 1;
                for (int st = 0; st < strips; st++)
                {
                    float tMid = (st + 0.5f) / strips;
                    Vector3 rowA = Vector3.Lerp(face.EaveA, face.RidgeA, tMid);
                    Vector3 rowB = Vector3.Lerp(face.EaveB, face.RidgeB, tMid);
                    float w = Vector3.Distance(rowA, rowB);
                    if (w < 0.30f) continue;
                    outVolumes.Add(new PlannerMacroVolume
                    {
                        Position = (rowA + rowB) * 0.5f + face.SlopeNormal * 0.14f,
                        Rotation = qFace,
                        HalfExtents = new Vector3((slopeLen / strips) * 0.5f, 0.06f, w * 0.5f),
                        Kind = PlanElementKind.RoofSheathing,
                        Stage = PlanBuildStage.Stage4_RaftersAndRoof,
                        StoryIndex = graph.StoryCount,
                        IsCylinder = false
                    });
                }
            }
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
            if (graph == null || graph.Vertices.Count == 0) return;

            int bayId = 1;
            var emittedPosts = new List<(Vector2 XZ, float BaseY, float TopY)>(64);

            // =========================================================================
            // ASAMA 1: Tasiyici Cevre Direkleri, Acikliga Gore Ic Sutunlar & Kalkan Dikmeleri
            // =========================================================================
            for (int i = 0; i < graph.Columns.Count; i++)
            {
                var col = graph.Columns[i];
                EmitUniqueVerticalPost(
                    col.PositionXZ,
                    col.BaseY,
                    col.TopY,
                    DefaultPostDiameterM,
                    PlanBuildStage.Stage1_Posts,
                    storyIndex: 0,
                    isGrounded: true,
                    emittedPosts,
                    outElements);
            }

            // Kalkan duvar uclarinda cati mahyasina cikan dis dikmeler
            for (int i = 0; i < graph.RoofGablePosts.Count; i++)
            {
                var gp = graph.RoofGablePosts[i];
                float h = gp.TopY - gp.BaseY;
                if (h < 0.25f) continue;
                EmitUniqueVerticalPost(
                    gp.PositionXZ,
                    gp.BaseY,
                    gp.TopY,
                    0.26f,
                    PlanBuildStage.Stage1_Posts,
                    storyIndex: graph.StoryCount - 1,
                    isGrounded: false,
                    emittedPosts,
                    outElements);
            }

            // =========================================================================
            // ASAMA 2: Dis Duvarlar + Kapi/Pencere Sove Direkleri + Ust Kirisler + Ic Duvarlar
            // =========================================================================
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
                    EmitWallWithOpenings(
                        pA,
                        pB,
                        storyBaseY,
                        graph.StoryHeightM,
                        s,
                        hasDoorOnStory,
                        edge.DoorWidthM,
                        edge.WindowCount,
                        edge.IsBuiltLocked,
                        isInteriorWall: false,
                        ref bayId,
                        emittedPosts,
                        outElements,
                        outOpenings);
                }

                // Kat kirisi / ust sacak kusagi (Asama 3: Kirisler)
                float topBeamY = storyBaseY + graph.StoryHeightM;
                for (int e = 0; e < graph.ExteriorEdges.Count; e++)
                {
                    var edge = graph.ExteriorEdges[e];
                    if (edge.VertexA < 0 || edge.VertexA >= graph.Vertices.Count ||
                        edge.VertexB < 0 || edge.VertexB >= graph.Vertices.Count) continue;

                    Vector2 pA = graph.Vertices[edge.VertexA].Position;
                    Vector2 pB = graph.Vertices[edge.VertexB].Position;
                    EmitSegmentedBeamLine(
                        pA,
                        pB,
                        topBeamY,
                        s,
                        PlanElementKind.FloorBeam,
                        PlanBuildStage.Stage3_BeamsAndFloor,
                        DefaultBeamDiameterM,
                        edge.IsBuiltLocked,
                        outElements);
                }
            }

            // Ic oda bolme duvarlari (Asama 2 + uc/ara tasiyici dikmeleri)
            for (int iw = 0; iw < graph.InteriorWalls.Count; iw++)
            {
                var wall = graph.InteriorWalls[iw];
                if (wall.StoryIndex >= graph.StoryCount) continue;
                float baseY = graph.BaseGroundY + wall.StoryIndex * graph.StoryHeightM;
                EmitWallWithOpenings(
                    wall.Start,
                    wall.End,
                    baseY,
                    graph.StoryHeightM,
                    wall.StoryIndex,
                    wall.HasDoor,
                    wall.DoorWidthM,
                    windowCount: 0,
                    isLocked: false,
                    isInteriorWall: true,
                    ref bayId,
                    emittedPosts,
                    outElements,
                    outOpenings);
            }

            if (!graph.IsPolygonClosed || graph.Vertices.Count < 3)
            {
                return;
            }

            // =========================================================================
            // ASAMA 3: Ic Kat Doseme Kirisleri + Cokgen Doseme Alanlari (Analitik Kirpma!)
            // =========================================================================
            EmitInteriorFloorBeamsAndPlanks(graph, outElements, outCoverageZones);

            // =========================================================================
            // ASAMA 4: Gergi Kirisleri + Segmentli Mahya + Mertekler + Cati Kaplamasi
            // =========================================================================
            EmitRoofStructureAndSheathing(graph, emittedPosts, outElements, outCoverageZones);
        }

        private static void EmitUniqueVerticalPost(
            Vector2 posXZ,
            float baseY,
            float topY,
            float diameterM,
            PlanBuildStage stage,
            int storyIndex,
            bool isGrounded,
            List<(Vector2 XZ, float BaseY, float TopY)> emittedPosts,
            List<PlanElementEmit> outElements)
        {
            float span = topY - baseY;
            if (span < 0.25f) return;

            for (int i = 0; i < emittedPosts.Count; i++)
            {
                var existing = emittedPosts[i];
                if (Vector2.Distance(existing.XZ, posXZ) <= 0.30f &&
                    existing.BaseY <= baseY + 0.20f &&
                    existing.TopY >= topY - 0.20f)
                {
                    return;
                }
            }

            float embed = isGrounded ? DefaultPostEmbedM : 0f;
            float totalH = span + embed;
            float cy = (baseY - embed) + totalH * 0.5f;

            emittedPosts.Add((posXZ, baseY - embed, topY));
            outElements.Add(new PlanElementEmit
            {
                Kind = PlanElementKind.Post,
                Stage = stage,
                StoryIndex = storyIndex,
                WallBayId = 0,
                Position = new Vector3(posXZ.X, cy, posXZ.Y),
                Rotation = Quaternion.Identity,
                LengthM = totalH,
                DiameterM = diameterM,
                HalfExtents = new Vector3(diameterM * 0.5f, totalH * 0.5f, diameterM * 0.5f),
                IsGrounded = isGrounded,
                IsBuiltLocked = false
            });
        }

        private static void EmitWallWithOpenings(
            Vector2 pA,
            Vector2 pB,
            float storyBaseY,
            float storyHeightM,
            int storyIndex,
            bool hasDoor,
            float doorWidthM,
            int windowCount,
            bool isLocked,
            bool isInteriorWall,
            ref int bayId,
            List<(Vector2 XZ, float BaseY, float TopY)> emittedPosts,
            List<PlanElementEmit> outElements,
            List<PlanOpeningEmit> outOpenings)
        {
            Vector2 delta = pB - pA;
            float totalLen = delta.Length();
            if (totalLen < 0.4f) return;

            int thisBay = bayId++;
            Vector2 dir = delta / totalLen;
            Quaternion wallRot = CreateFromToUp(new Vector3(dir.X, 0f, dir.Y));

            bool emitDoor = hasDoor && totalLen >= 2.2f;
            float doorCenterT = 0.5f;
            float doorHalfT = emitDoor ? MathF.Min(0.42f, (doorWidthM * 0.5f) / totalLen) : 0f;

            float winSpan = MathF.Min(1.55f, totalLen * 0.28f);
            float winHalfT = (winSpan * 0.5f) / totalLen;

            float storyTopY = storyBaseY + storyHeightM;

            // Ic duvarlarin uclarina ve ara acikliklarina tasiyici dikme ekle
            if (isInteriorWall)
            {
                int iBays = System.Math.Max(1, (int)MathF.Ceiling(totalLen / HousePlanGraph.DefaultMaxBaySpanM));
                for (int b = 0; b <= iBays; b++)
                {
                    Vector2 bp = Vector2.Lerp(pA, pB, (float)b / iBays);
                    EmitUniqueVerticalPost(
                        bp, storyBaseY, storyTopY, 0.24f,
                        PlanBuildStage.Stage1_Posts, storyIndex, isGrounded: storyIndex == 0,
                        emittedPosts, outElements);
                }
            }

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

                // Kapi sag/sol sove direkleri (yatay duvar kutuklerinin ucunu tasir!)
                float tL = HousePlanGraph.Clamp(doorCenterT - doorHalfT, 0.02f, 0.98f);
                float tR = HousePlanGraph.Clamp(doorCenterT + doorHalfT, 0.02f, 0.98f);
                EmitUniqueVerticalPost(
                    Vector2.Lerp(pA, pB, tL), storyBaseY, storyTopY, 0.24f,
                    PlanBuildStage.Stage1_Posts, storyIndex, isGrounded: storyIndex == 0,
                    emittedPosts, outElements);
                EmitUniqueVerticalPost(
                    Vector2.Lerp(pA, pB, tR), storyBaseY, storyTopY, 0.24f,
                    PlanBuildStage.Stage1_Posts, storyIndex, isGrounded: storyIndex == 0,
                    emittedPosts, outElements);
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

                    // Pencere sag/sol sove direkleri
                    float tL = HousePlanGraph.Clamp(wt - winHalfT, 0.02f, 0.98f);
                    float tR = HousePlanGraph.Clamp(wt + winHalfT, 0.02f, 0.98f);
                    EmitUniqueVerticalPost(
                        Vector2.Lerp(pA, pB, tL), storyBaseY, storyTopY, 0.22f,
                        PlanBuildStage.Stage1_Posts, storyIndex, isGrounded: storyIndex == 0,
                        emittedPosts, outElements);
                    EmitUniqueVerticalPost(
                        Vector2.Lerp(pA, pB, tR), storyBaseY, storyTopY, 0.22f,
                        PlanBuildStage.Stage1_Posts, storyIndex, isGrounded: storyIndex == 0,
                        emittedPosts, outElements);
                }
            }

            // Yatay duvar kutuk siralari (0.28m adim)
            int courses = System.Math.Max(1, (int)MathF.Floor((storyHeightM - 0.25f) / DefaultWallLogDiameterM));
            var holes = AcquireWallHoles();
            holes.Clear();
            for (int c = 0; c < courses; c++)
            {
                float logY = storyBaseY + 0.16f + c * DefaultWallLogDiameterM;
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
                        EmitSegmentedWallCourse(
                            Vector2.Lerp(pA, pB, cursorT),
                            Vector2.Lerp(pA, pB, segEndT),
                            logY,
                            wallRot,
                            storyIndex,
                            storyBaseY,
                            storyTopY,
                            thisBay,
                            isLocked,
                            emittedPosts,
                            outElements);
                    }
                    if (hi < holes.Count && holes[hi].t1 > cursorT)
                    {
                        cursorT = holes[hi].t1;
                    }
                }
            }
        }

        private static void EmitSegmentedWallCourse(
            Vector2 a,
            Vector2 b,
            float y,
            Quaternion wallRot,
            int storyIndex,
            float storyBaseY,
            float storyTopY,
            int bayId,
            bool isLocked,
            List<(Vector2 XZ, float BaseY, float TopY)> emittedPosts,
            List<PlanElementEmit> outElements)
        {
            float len = Vector2.Distance(a, b);
            if (len < 0.30f) return;
            int segs = System.Math.Max(1, (int)MathF.Ceiling(len / HousePlanGraph.DefaultMaxBaySpanM));
            float segLen = len / segs;
            if (segs >= 2)
            {
                // Uzun alt/ara duvar bolmesi (>3.2m) 2+ segmente ayrilirsa ek yerlerine tasiyici dikme dik (tek-tarafli konsolu onler!)
                for (int s = 1; s < segs; s++)
                {
                    Vector2 jointXZ = Vector2.Lerp(a, b, (float)s / segs);
                    EmitUniqueVerticalPost(
                        jointXZ, storyBaseY, storyTopY, 0.22f,
                        PlanBuildStage.Stage1_Posts, storyIndex, isGrounded: storyIndex == 0,
                        emittedPosts, outElements);
                }
            }
            for (int s = 0; s < segs; s++)
            {
                Vector2 mid = Vector2.Lerp(a, b, (s + 0.5f) / segs);
                outElements.Add(new PlanElementEmit
                {
                    Kind = PlanElementKind.WallLog,
                    Stage = PlanBuildStage.Stage2_Walls,
                    StoryIndex = storyIndex,
                    WallBayId = bayId,
                    Position = new Vector3(mid.X, y, mid.Y),
                    Rotation = wallRot,
                    LengthM = segLen,
                    DiameterM = DefaultWallLogDiameterM,
                    HalfExtents = new Vector3(DefaultWallLogDiameterM * 0.5f, segLen * 0.5f, DefaultWallLogDiameterM * 0.5f),
                    IsGrounded = false,
                    IsBuiltLocked = isLocked
                });
            }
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

        private static void EmitSegmentedBeamLine3D(
            Vector3 a,
            Vector3 b,
            int storyIndex,
            PlanElementKind kind,
            PlanBuildStage stage,
            float diameterM,
            List<PlanElementEmit> outElements)
        {
            Vector3 d = b - a;
            float len = d.Length();
            if (len < 0.30f) return;
            Quaternion q = CreateFromToUp(d / len);
            int segs = System.Math.Max(1, (int)MathF.Ceiling(len / HousePlanGraph.DefaultMaxBaySpanM));
            float segLen = len / segs;
            for (int s = 0; s < segs; s++)
            {
                Vector3 mid = Vector3.Lerp(a, b, (s + 0.5f) / segs);
                outElements.Add(new PlanElementEmit
                {
                    Kind = kind,
                    Stage = stage,
                    StoryIndex = storyIndex,
                    WallBayId = 0,
                    Position = mid,
                    Rotation = q,
                    LengthM = segLen,
                    DiameterM = diameterM,
                    HalfExtents = new Vector3(diameterM * 0.5f, segLen * 0.5f, diameterM * 0.5f),
                    IsGrounded = false,
                    IsBuiltLocked = false
                });
            }
        }

        private static void EmitInteriorFloorBeamsAndPlanks(
            HousePlanGraph graph,
            List<PlanElementEmit> outElements,
            List<PlanCoverageZoneSpec> outCoverageZones)
        {
            Vector2 fAxis = new Vector2(MathF.Sin(graph.PrimaryYawRad), MathF.Cos(graph.PrimaryYawRad));
            Vector2 rAxis = new Vector2(fAxis.Y, -fAxis.X);
            ComputeLocalBounds(graph, fAxis, rAxis, out float minF, out float maxF, out float minR, out float maxR);
            float spanF = maxF - minF;
            float spanR = maxR - minR;
            if (spanF < 0.5f || spanR < 0.5f) return;

            int startStory = graph.StoryCount >= 2 ? 1 : (graph.RoofStyle == RoofStylePreset.FlatTerrace ? 1 : 99);
            int endStory = graph.RoofStyle == RoofStylePreset.FlatTerrace ? graph.StoryCount : graph.StoryCount - 1;

            Quaternion plankRot = CreateLookRotation(
                new Vector3(fAxis.X, 0f, fAxis.Y),
                Vector3.UnitY);

            var clippedSegs = AcquireClippedSegs();
            clippedSegs.Clear();

            for (int s = startStory; s <= endStory; s++)
            {
                float deckY = graph.BaseGroundY + s * graph.StoryHeightM;
                int joistCount = System.Math.Max(2, (int)MathF.Ceiling(spanF / 1.80f));
                float bayLenF = spanF / joistCount;

                // 1. Analitik kirpilmis doseme kirisleri (0.000m hava boslugu -> dis kirislere tam oturur!)
                for (int j = 1; j < joistCount; j++)
                {
                    float pf = minF + bayLenF * j;
                    ClipLineInsidePolygonAnalytical(graph, graph.CentroidXZ + fAxis * pf, rAxis, clippedSegs);
                    for (int k = 0; k < clippedSegs.Count; k++)
                    {
                        Vector2 jA = clippedSegs[k].A;
                        Vector2 jB = clippedSegs[k].B;
                        if (Vector2.Distance(jA, jB) >= 0.80f)
                        {
                            EmitSegmentedBeamLine(
                                jA, jB, deckY, s,
                                PlanElementKind.FloorBeam, PlanBuildStage.Stage3_BeamsAndFloor,
                                DefaultBeamDiameterM, isLocked: false, outElements);
                        }
                    }
                }

                // 2. Kat doseme alan kapsama bolgesi
                Vector2 deckCenter2 = graph.CentroidXZ + fAxis * ((minF + maxF) * 0.5f) + rAxis * ((minR + maxR) * 0.5f);
                outCoverageZones.Add(new PlanCoverageZoneSpec
                {
                    Stage = PlanBuildStage.Stage3_BeamsAndFloor,
                    ElementKind = PlanElementKind.FloorPlank,
                    Center = new Vector3(deckCenter2.X, deckY + 0.16f, deckCenter2.Y),
                    Rotation = plankRot,
                    HalfExtents = new Vector3(spanR * 0.48f, 0.25f, spanF * 0.48f)
                });

                // 3. Doseme kalaslari: kiris araligi (bayLenF <= 1.80m) ile hizali + poligona analitik kirpilmis!
                // Her kalasin iki ucu da mutlaka bir doseme kirisine veya dis cevre kirisine oturur.
                int rows = System.Math.Max(1, (int)MathF.Floor(spanR / (CanonicalPlankPitchM * 2f)));
                float stepR = spanR / rows;
                float plankY = deckY + DefaultBeamDiameterM * 0.5f + CanonicalPlankThickM * 0.5f;

                for (int r = 0; r < rows; r++)
                {
                    float pr = minR + (r + 0.5f) * stepR;
                    Vector2 rowOrigin = graph.CentroidXZ + rAxis * pr;
                    ClipLineInsidePolygonAnalytical(graph, rowOrigin, fAxis, clippedSegs);

                    for (int k = 0; k < clippedSegs.Count; k++)
                    {
                        float f0 = Vector2.Dot(clippedSegs[k].A - graph.CentroidXZ, fAxis);
                        float f1 = Vector2.Dot(clippedSegs[k].B - graph.CentroidXZ, fAxis);
                        if (f1 < f0) { float tmp = f0; f0 = f1; f1 = tmp; }
                        if (f1 - f0 < 0.40f) continue;

                        // Joist kesme noktalarini topla
                        var cuts = new List<float>(joistCount + 2);
                        cuts.Add(f0);
                        for (int j = 1; j < joistCount; j++)
                        {
                            float pf = minF + bayLenF * j;
                            if (pf > f0 + 0.35f && pf < f1 - 0.35f)
                            {
                                cuts.Add(pf);
                            }
                        }
                        cuts.Add(f1);

                        for (int ci = 0; ci < cuts.Count - 1; ci++)
                        {
                            float segStart = cuts[ci];
                            float segEnd = cuts[ci + 1];
                            float segLen = segEnd - segStart;
                            if (segLen < 0.35f) continue;

                            // Eger birlesik parca 2.20m'den uzunsa ortadan bol
                            int subSegs = System.Math.Max(1, (int)MathF.Ceiling(segLen / CanonicalPlankLengthM));
                            float subLen = segLen / subSegs;
                            for (int sb = 0; sb < subSegs; sb++)
                            {
                                float pfMid = segStart + (sb + 0.5f) * subLen;
                                Vector2 p2 = graph.CentroidXZ + fAxis * pfMid + rAxis * pr;

                                bool inStair = false;
                                for (int st = 0; st < graph.Stairwells.Count; st++)
                                {
                                    if (graph.Stairwells[st].FromStory + 1 != s) continue;
                                    if (Vector2.Distance(p2, graph.Stairwells[st].Center) <= 1.15f)
                                    {
                                        inStair = true;
                                        break;
                                    }
                                }
                                if (inStair) continue;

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
        }

        private static void EmitRoofStructureAndSheathing(
            HousePlanGraph graph,
            List<(Vector2 XZ, float BaseY, float TopY)> emittedPosts,
            List<PlanElementEmit> outElements,
            List<PlanCoverageZoneSpec> outCoverageZones)
        {
            if (graph.RoofStyle == RoofStylePreset.FlatTerrace)
            {
                return;
            }

            Vector2 fAxis = new Vector2(MathF.Sin(graph.PrimaryYawRad), MathF.Cos(graph.PrimaryYawRad));
            Vector2 rAxis = new Vector2(fAxis.Y, -fAxis.X);
            ComputeLocalBounds(graph, fAxis, rAxis, out float minF, out float maxF, out float minR, out float maxR);
            float spanF = maxF - minF;
            float spanR = maxR - minR;
            float eaveY = graph.BaseGroundY + graph.StoryCount * graph.StoryHeightM;

            var clippedSegs = AcquireClippedSegs();
            clippedSegs.Clear();
            var tieStationsF = new List<float>(12);

            void AddTieStationUnique(float pf)
            {
                if (pf <= minF + 0.30f || pf >= maxF - 0.30f) return;
                for (int i = 0; i < tieStationsF.Count; i++)
                {
                    if (MathF.Abs(tieStationsF[i] - pf) < 0.40f) return;
                }
                tieStationsF.Add(pf);
            }

            // 1. Cati katina gergi kirisi (TieBeam) istasyonlarini planla:
            //    a) Duzenli araliklarla (<= 2.8m)
            int baseTieCount = System.Math.Max(2, (int)MathF.Ceiling(spanF / 2.80f));
            for (int t = 1; t < baseTieCount; t++)
            {
                AddTieStationUnique(minF + spanF * ((float)t / baseTieCount));
            }
            //    b) Ic kalkan dikmeleri, mahya bolumleme noktalari ve uzun mertek destek noktalari altina
            for (int i = 0; i < graph.RoofGablePosts.Count; i++)
            {
                float pf = Vector2.Dot(graph.RoofGablePosts[i].PositionXZ - graph.CentroidXZ, fAxis);
                AddTieStationUnique(pf);
            }
            for (int i = 0; i < graph.RoofRidgeBeams.Count; i++)
            {
                var rb = graph.RoofRidgeBeams[i];
                float len = Vector3.Distance(rb.Start, rb.End);
                int segs = System.Math.Max(1, (int)MathF.Ceiling(len / HousePlanGraph.DefaultMaxBaySpanM));
                for (int k = 0; k <= segs; k++)
                {
                    Vector3 pt = Vector3.Lerp(rb.Start, rb.End, (float)k / segs);
                    float pf = Vector2.Dot(new Vector2(pt.X, pt.Z) - graph.CentroidXZ, fAxis);
                    AddTieStationUnique(pf);
                }
            }
            for (int i = 0; i < graph.RoofRafters.Count; i++)
            {
                var rf = graph.RoofRafters[i];
                float len = Vector3.Distance(rf.EavePos, rf.RidgePos);
                if (len > 3.30f)
                {
                    int segs = System.Math.Max(2, (int)MathF.Ceiling(len / HousePlanGraph.DefaultMaxBaySpanM));
                    for (int k = 1; k < segs; k++)
                    {
                        Vector3 pt = Vector3.Lerp(rf.EavePos, rf.RidgePos, (float)k / segs);
                        float pf = Vector2.Dot(new Vector2(pt.X, pt.Z) - graph.CentroidXZ, fAxis);
                        AddTieStationUnique(pf);
                    }
                }
            }

            // Gergi kirislerini poligona analitik kirparak eaveY duzleminde uret (DiameterM = 0.22f -> TieBeam)
            for (int i = 0; i < tieStationsF.Count; i++)
            {
                float pf = tieStationsF[i];
                ClipLineInsidePolygonAnalytical(graph, graph.CentroidXZ + fAxis * pf, rAxis, clippedSegs);
                for (int k = 0; k < clippedSegs.Count; k++)
                {
                    Vector2 tA = clippedSegs[k].A;
                    Vector2 tB = clippedSegs[k].B;
                    if (Vector2.Distance(tA, tB) >= 0.75f)
                    {
                        EmitSegmentedBeamLine(
                            tA, tB, eaveY, graph.StoryCount - 1,
                            PlanElementKind.RidgeOrTieBeam, PlanBuildStage.Stage4_RaftersAndRoof,
                            DefaultTieBeamDiameterM, isLocked: false, outElements);
                    }
                }
            }

            // Tek egimli (Shed) cati ozel akisi: poligona tam analitik kirpilmis egimli mertek + asik + kaplama
            if (graph.RoofStyle == RoofStylePreset.Shed && graph.RoofFaces.Count > 0)
            {
                EmitShedRoofClipped(graph, fAxis, rAxis, minF, maxF, minR, maxR, eaveY, emittedPosts, outElements, outCoverageZones);
                return;
            }

            // 2. Mahya & kirma kirisleri (<= 3.2m segmentli + bolumleme/uc noktalarinda kral dikmeleriyle destekli!)
            for (int i = 0; i < graph.RoofRidgeBeams.Count; i++)
            {
                var rb = graph.RoofRidgeBeams[i];
                Vector3 d = rb.End - rb.Start;
                float len = d.Length();
                if (len < 0.25f) continue;

                int segs = System.Math.Max(1, (int)MathF.Ceiling(len / HousePlanGraph.DefaultMaxBaySpanM));
                // Cift bolumleme mahya ortasina (CentroidXZ) tam dikme koymasin -> tek sayiya yuvarla!
                if (segs >= 2 && (segs & 1) == 0)
                {
                    segs++;
                }
                float segLen = len / segs;
                Quaternion q = CreateFromToUp(d / len);

                for (int s = 0; s < segs; s++)
                {
                    Vector3 segMid = Vector3.Lerp(rb.Start, rb.End, (s + 0.5f) / segs);
                    outElements.Add(new PlanElementEmit
                    {
                        Kind = PlanElementKind.RidgeOrTieBeam,
                        Stage = PlanBuildStage.Stage4_RaftersAndRoof,
                        StoryIndex = graph.StoryCount,
                        WallBayId = 0,
                        Position = segMid,
                        Rotation = q,
                        LengthM = segLen,
                        DiameterM = DefaultBeamDiameterM,
                        HalfExtents = new Vector3(DefaultBeamDiameterM * 0.5f, segLen * 0.5f, DefaultBeamDiameterM * 0.5f),
                        IsGrounded = false,
                        IsBuiltLocked = false
                    });
                }

                // Her mahya ucu ve ara bolumleme noktasinda cati makas dikmesi veya merkezde V-payanda (T01: merkezde catiya cikan Post yasak!)
                for (int k = 0; k <= segs; k++)
                {
                    Vector3 pt = Vector3.Lerp(rb.Start, rb.End, (float)k / segs);
                    if (pt.Y - eaveY < 0.30f) continue;
                    Vector2 ptXZ = new Vector2(pt.X, pt.Z);
                    if (Vector2.Distance(ptXZ, graph.CentroidXZ) < 0.85f)
                    {
                        EmitAtticVStrutPair(pt, eaveY, rAxis, graph.StoryCount, outElements);
                    }
                    else
                    {
                        EmitUniqueVerticalPost(
                            ptXZ, eaveY, pt.Y, 0.24f,
                            PlanBuildStage.Stage4_RaftersAndRoof, graph.StoryCount, isGrounded: false,
                            emittedPosts, outElements);
                    }
                }
            }

            // 3. Egimli mertekler (> 3.30m uzun kirma/genis mertekleri <= 3.2m bol + ara dikme ile destekle)
            for (int i = 0; i < graph.RoofRafters.Count; i++)
            {
                var rf = graph.RoofRafters[i];
                Vector3 d = rf.RidgePos - rf.EavePos;
                float len = d.Length();
                if (len < 0.25f) continue;

                int segs = len > 3.30f
                    ? System.Math.Max(2, (int)MathF.Ceiling(len / HousePlanGraph.DefaultMaxBaySpanM))
                    : 1;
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

                for (int k = 1; k < segs; k++)
                {
                    Vector3 joint = Vector3.Lerp(rf.EavePos, rf.RidgePos, (float)k / segs);
                    if (joint.Y - eaveY >= 0.25f)
                    {
                        Vector2 jointXZ = new Vector2(joint.X, joint.Z);
                        if (Vector2.Distance(jointXZ, graph.CentroidXZ) < 0.85f)
                        {
                            EmitAtticVStrutPair(joint, eaveY, rAxis, graph.StoryCount, outElements);
                        }
                        else
                        {
                            EmitUniqueVerticalPost(
                                jointXZ, eaveY, joint.Y, 0.20f,
                                PlanBuildStage.Stage4_RaftersAndRoof, graph.StoryCount, isGrounded: false,
                                emittedPosts, outElements);
                        }
                    }
                }
            }

            // 4. Cati egim yuzeyleri uzerine kalas kapsama bolgeleri & merteklerle hizali cati kaplamasi
            for (int f = 0; f < graph.RoofFaces.Count; f++)
            {
                var face = graph.RoofFaces[f];
                if (face.IsGableWallFace) continue;

                Vector3 eaveMid = (face.EaveA + face.EaveB) * 0.5f;
                Vector3 ridgeMid = (face.RidgeA + face.RidgeB) * 0.5f;
                Vector3 upSlopeVec = ridgeMid - eaveMid;
                float slopeLen = upSlopeVec.Length();
                float eaveLen = Vector3.Distance(face.EaveA, face.EaveB);
                if (slopeLen < 0.35f || eaveLen < 0.35f) continue;

                Vector3 eaveDir = Vector3.Normalize(face.EaveB - face.EaveA);
                Quaternion qFace = CreateLookRotation(eaveDir, face.SlopeNormal);

                Vector3 faceCenter = (face.EaveA + face.EaveB + face.RidgeA + face.RidgeB) * 0.25f + face.SlopeNormal * 0.13f;
                outCoverageZones.Add(new PlanCoverageZoneSpec
                {
                    Stage = PlanBuildStage.Stage4_RaftersAndRoof,
                    ElementKind = PlanElementKind.RoofSheathing,
                    Center = faceCenter,
                    Rotation = qFace,
                    HalfExtents = new Vector3(slopeLen * 0.48f, 0.25f, eaveLen * 0.48f)
                });

                int rafterBays = System.Math.Max(1, (int)MathF.Ceiling(eaveLen / StraightSkeletonRoofSolver.DefaultRafterBaySpanM));
                int rows = System.Math.Max(1, (int)MathF.Ceiling(slopeLen / (CanonicalPlankPitchM * 2f)));
                float rowStepSlope = slopeLen / rows;

                for (int r = 0; r < rows; r++)
                {
                    float tSlope = (r + 0.5f) / rows;
                    Vector3 rowA = Vector3.Lerp(face.EaveA, face.RidgeA, tSlope);
                    Vector3 rowB = Vector3.Lerp(face.EaveB, face.RidgeB, tSlope);
                    float rowWidth = Vector3.Distance(rowA, rowB);
                    if (rowWidth < 0.35f) continue;

                    // Ucgen/kirma tepesinde daralan siralar iki kirma mertegi arasina tek tahta olarak oturur;
                    // genis siralarda her tahta dogrudan ardisik iki mertege oturacak sekilde bolunur!
                    int rSegs = rowWidth <= CanonicalPlankLengthM ? 1 : rafterBays;
                    while (rSegs > 1 && (rowWidth / rSegs) < 0.55f)
                    {
                        rSegs--;
                    }
                    float segLen = rowWidth / rSegs;
                    if (segLen > CanonicalPlankLengthM)
                    {
                        rSegs = System.Math.Max(1, (int)MathF.Ceiling(rowWidth / CanonicalPlankLengthM));
                        segLen = rowWidth / rSegs;
                    }

                    for (int s = 0; s < rSegs; s++)
                    {
                        float tAlong = (s + 0.5f) / rSegs;
                        Vector3 pos = Vector3.Lerp(rowA, rowB, tAlong) + face.SlopeNormal * 0.125f;
                        outElements.Add(new PlanElementEmit
                        {
                            Kind = PlanElementKind.RoofSheathing,
                            Stage = PlanBuildStage.Stage4_RaftersAndRoof,
                            StoryIndex = graph.StoryCount,
                            WallBayId = 0,
                            Position = pos,
                            Rotation = qFace,
                            LengthM = segLen,
                            DiameterM = CanonicalPlankWidthM,
                            HalfExtents = new Vector3(rowStepSlope * 0.48f, CanonicalPlankThickM * 0.5f, segLen * 0.5f),
                            IsGrounded = false,
                            IsBuiltLocked = false
                        });
                    }
                }
            }
        }

        private static void EmitShedRoofClipped(
            HousePlanGraph graph,
            Vector2 fAxis,
            Vector2 rAxis,
            float minF,
            float maxF,
            float minR,
            float maxR,
            float eaveY,
            List<(Vector2 XZ, float BaseY, float TopY)> emittedPosts,
            List<PlanElementEmit> outElements,
            List<PlanCoverageZoneSpec> outCoverageZones)
        {
            var face = graph.RoofFaces[0];
            float spanF = MathF.Max(0.5f, maxF - minF);
            float spanR = MathF.Max(0.5f, maxR - minR);
            float ridgeRise = MathF.Max(0.4f, face.RidgeA.Y - eaveY);
            Vector3 slopeNrm = face.SlopeNormal.LengthSquared() > 1e-4f ? Vector3.Normalize(face.SlopeNormal) : Vector3.UnitY;

            // 1. Dis cevre ustunde egimli cati duzlemine cikan duvar dikmeleri & egimli ust sacak kirisleri
            for (int e = 0; e < graph.ExteriorEdges.Count; e++)
            {
                var edge = graph.ExteriorEdges[e];
                Vector2 pA2 = graph.Vertices[edge.VertexA].Position;
                Vector2 pB2 = graph.Vertices[edge.VertexB].Position;
                float yA = SampleShedRoofY(graph, pA2, rAxis, minR, spanR, eaveY, ridgeRise);
                float yB = SampleShedRoofY(graph, pB2, rAxis, minR, spanR, eaveY, ridgeRise);

                float edgeLen = Vector2.Distance(pA2, pB2);
                int bays = System.Math.Max(1, (int)MathF.Ceiling(edgeLen / HousePlanGraph.DefaultMaxBaySpanM));
                for (int b = 0; b <= bays; b++)
                {
                    float t = (float)b / bays;
                    Vector2 p = Vector2.Lerp(pA2, pB2, t);
                    float yTop = yA + (yB - yA) * t;
                    if (yTop - eaveY >= 0.25f)
                    {
                        EmitUniqueVerticalPost(
                            p, eaveY, yTop, 0.24f,
                            PlanBuildStage.Stage4_RaftersAndRoof, graph.StoryCount, isGrounded: false,
                            emittedPosts, outElements);
                    }
                }

                if (yA > eaveY + 0.12f || yB > eaveY + 0.12f)
                {
                    EmitSegmentedBeamLine3D(
                        new Vector3(pA2.X, yA, pA2.Y),
                        new Vector3(pB2.X, yB, pB2.Y),
                        graph.StoryCount,
                        PlanElementKind.FloorBeam,
                        PlanBuildStage.Stage4_RaftersAndRoof,
                        DefaultBeamDiameterM,
                        outElements);
                }
            }

            // 2. Ara asik kirisleri (purlins) — mertek acikligini her zaman <= 3.0m tutar!
            var clippedSegs = AcquireClippedSegs();
            clippedSegs.Clear();
            float totalSlopeLen = MathF.Sqrt(spanR * spanR + ridgeRise * ridgeRise);
            int purlinBays = System.Math.Max(1, (int)MathF.Ceiling(totalSlopeLen / 2.90f));
            float purlinStepR = spanR / purlinBays;

            for (int p = 1; p < purlinBays; p++)
            {
                float pr = minR + purlinStepR * p;
                float pY = eaveY + ((pr - minR) / spanR) * ridgeRise;
                ClipLineInsidePolygonAnalytical(graph, graph.CentroidXZ + rAxis * pr, fAxis, clippedSegs);
                for (int k = 0; k < clippedSegs.Count; k++)
                {
                    Vector2 a2 = clippedSegs[k].A;
                    Vector2 b2 = clippedSegs[k].B;
                    float len = Vector2.Distance(a2, b2);
                    if (len < 0.50f) continue;

                    EmitSegmentedBeamLine(
                        a2, b2, pY, graph.StoryCount,
                        PlanElementKind.RidgeOrTieBeam, PlanBuildStage.Stage4_RaftersAndRoof,
                        DefaultBeamDiameterM, isLocked: false, outElements);

                    int segs = System.Math.Max(1, (int)MathF.Ceiling(len / HousePlanGraph.DefaultMaxBaySpanM));
                    for (int s = 1; s < segs; s++)
                    {
                        Vector2 jp = Vector2.Lerp(a2, b2, (float)s / segs);
                        if (pY - eaveY >= 0.25f)
                        {
                            if (Vector2.Distance(jp, graph.CentroidXZ) < 0.85f)
                            {
                                EmitAtticVStrutPair(new Vector3(jp.X, pY, jp.Y), eaveY, rAxis, graph.StoryCount, outElements);
                            }
                            else
                            {
                                EmitUniqueVerticalPost(
                                    jp, eaveY, pY, 0.22f,
                                    PlanBuildStage.Stage4_RaftersAndRoof, graph.StoryCount, isGrounded: false,
                                    emittedPosts, outElements);
                            }
                        }
                    }
                }
            }

            // 3. Analitik kirpilmis egimli mertekler (asik istasyonlarinda bolunmus <= 3.0m)
            int rafterBays = System.Math.Max(2, (int)MathF.Ceiling(spanF / 1.80f));
            float rafterStepF = spanF / rafterBays;
            for (int r = 0; r <= rafterBays; r++)
            {
                float pf = minF + rafterStepF * r;
                if (r == 0) pf += 0.04f;
                else if (r == rafterBays) pf -= 0.04f;

                ClipLineInsidePolygonAnalytical(graph, graph.CentroidXZ + fAxis * pf, rAxis, clippedSegs);
                for (int k = 0; k < clippedSegs.Count; k++)
                {
                    Vector2 a2 = clippedSegs[k].A;
                    Vector2 b2 = clippedSegs[k].B;
                    float r0 = Vector2.Dot(a2 - graph.CentroidXZ, rAxis);
                    float r1 = Vector2.Dot(b2 - graph.CentroidXZ, rAxis);
                    if (r1 < r0) { Vector2 tmp = a2; a2 = b2; b2 = tmp; float tf = r0; r0 = r1; r1 = tf; }
                    if (r1 - r0 < 0.40f) continue;

                    var rCuts = new List<float>(purlinBays + 2);
                    rCuts.Add(r0);
                    for (int p = 1; p < purlinBays; p++)
                    {
                        float pr = minR + purlinStepR * p;
                        if (pr > r0 + 0.30f && pr < r1 - 0.30f) rCuts.Add(pr);
                    }
                    rCuts.Add(r1);

                    for (int ci = 0; ci < rCuts.Count - 1; ci++)
                    {
                        Vector2 segA2 = graph.CentroidXZ + fAxis * pf + rAxis * rCuts[ci];
                        Vector2 segB2 = graph.CentroidXZ + fAxis * pf + rAxis * rCuts[ci + 1];
                        Vector3 segA3 = new Vector3(segA2.X, SampleShedRoofY(graph, segA2, rAxis, minR, spanR, eaveY, ridgeRise), segA2.Y);
                        Vector3 segB3 = new Vector3(segB2.X, SampleShedRoofY(graph, segB2, rAxis, minR, spanR, eaveY, ridgeRise), segB2.Y);
                        Vector3 d = segB3 - segA3;
                        float len = d.Length();
                        if (len < 0.30f) continue;
                        outElements.Add(new PlanElementEmit
                        {
                            Kind = PlanElementKind.Rafter,
                            Stage = PlanBuildStage.Stage4_RaftersAndRoof,
                            StoryIndex = graph.StoryCount,
                            WallBayId = 0,
                            Position = (segA3 + segB3) * 0.5f,
                            Rotation = CreateFromToUp(d / len),
                            LengthM = len,
                            DiameterM = DefaultRafterDiameterM,
                            HalfExtents = new Vector3(DefaultRafterDiameterM * 0.5f, len * 0.5f, DefaultRafterDiameterM * 0.5f),
                            IsGrounded = false,
                            IsBuiltLocked = false
                        });
                    }
                }
            }

            // 4. Kapsama bolgesi + poligona analitik kirpilmis cati kaplamasi
            Quaternion qFace = CreateLookRotation(new Vector3(fAxis.X, 0f, fAxis.Y), slopeNrm);
            Vector3 faceCenter = (face.EaveA + face.EaveB + face.RidgeA + face.RidgeB) * 0.25f + slopeNrm * 0.13f;
            outCoverageZones.Add(new PlanCoverageZoneSpec
            {
                Stage = PlanBuildStage.Stage4_RaftersAndRoof,
                ElementKind = PlanElementKind.RoofSheathing,
                Center = faceCenter,
                Rotation = qFace,
                HalfExtents = new Vector3(totalSlopeLen * 0.48f, 0.25f, spanF * 0.48f)
            });

            int rows = System.Math.Max(1, (int)MathF.Ceiling(totalSlopeLen / (CanonicalPlankPitchM * 2f)));
            float rowStepSlope = totalSlopeLen / rows;
            float rowStepR = spanR / rows;

            for (int r = 0; r < rows; r++)
            {
                float pr = minR + (r + 0.5f) * rowStepR;
                float rowY = eaveY + ((pr - minR) / spanR) * ridgeRise;
                ClipLineInsidePolygonAnalytical(graph, graph.CentroidXZ + rAxis * pr, fAxis, clippedSegs);

                for (int k = 0; k < clippedSegs.Count; k++)
                {
                    float f0 = Vector2.Dot(clippedSegs[k].A - graph.CentroidXZ, fAxis);
                    float f1 = Vector2.Dot(clippedSegs[k].B - graph.CentroidXZ, fAxis);
                    if (f1 < f0) { float tf = f0; f0 = f1; f1 = tf; }
                    if (f1 - f0 < 0.40f) continue;

                    var fCuts = new List<float>(rafterBays + 2);
                    fCuts.Add(f0);
                    for (int rb = 1; rb < rafterBays; rb++)
                    {
                        float pf = minF + rafterStepF * rb;
                        if (pf > f0 + 0.35f && pf < f1 - 0.35f) fCuts.Add(pf);
                    }
                    fCuts.Add(f1);

                    for (int ci = 0; ci < fCuts.Count - 1; ci++)
                    {
                        float segLen = fCuts[ci + 1] - fCuts[ci];
                        if (segLen < 0.35f) continue;
                        int subSegs = System.Math.Max(1, (int)MathF.Ceiling(segLen / CanonicalPlankLengthM));
                        float subLen = segLen / subSegs;
                        for (int sb = 0; sb < subSegs; sb++)
                        {
                            float pfMid = fCuts[ci] + (sb + 0.5f) * subLen;
                            Vector2 p2 = graph.CentroidXZ + fAxis * pfMid + rAxis * pr;
                            Vector3 pos = new Vector3(p2.X, rowY, p2.Y) + slopeNrm * 0.125f;
                            outElements.Add(new PlanElementEmit
                            {
                                Kind = PlanElementKind.RoofSheathing,
                                Stage = PlanBuildStage.Stage4_RaftersAndRoof,
                                StoryIndex = graph.StoryCount,
                                WallBayId = 0,
                                Position = pos,
                                Rotation = qFace,
                                LengthM = subLen,
                                DiameterM = CanonicalPlankWidthM,
                                HalfExtents = new Vector3(rowStepSlope * 0.48f, CanonicalPlankThickM * 0.5f, subLen * 0.5f),
                                IsGrounded = false,
                                IsBuiltLocked = false
                            });
                        }
                    }
                }
            }
        }

        private static void EmitMacroWallPanels(
            Vector2 pA,
            Vector2 pB,
            float storyBaseY,
            float storyHeightM,
            int storyIndex,
            bool hasDoor,
            float doorWidthM,
            int windowCount,
            List<PlannerMacroVolume> outVolumes)
        {
            Vector2 delta = pB - pA;
            float totalLen = delta.Length();
            if (totalLen < 0.35f) return;

            Vector2 dir = delta / totalLen;
            Quaternion panelRot = CreateLookRotation(new Vector3(dir.X, 0f, dir.Y), Vector3.UnitY);
            float halfThick = DefaultWallLogDiameterM * 0.48f;

            bool emitDoor = hasDoor && totalLen >= 2.2f;
            float doorCenterT = 0.5f;
            float doorHalfT = emitDoor ? MathF.Min(0.42f, (doorWidthM * 0.5f) / totalLen) : 0f;
            float winSpan = MathF.Min(1.55f, totalLen * 0.28f);
            float winHalfT = (winSpan * 0.5f) / totalLen;

            var openings = new List<(float t0, float t1, bool isDoor)>(4);
            if (emitDoor)
            {
                openings.Add((doorCenterT - doorHalfT, doorCenterT + doorHalfT, true));
            }
            if (windowCount > 0 && totalLen >= 2.6f)
            {
                for (int w = 0; w < windowCount; w++)
                {
                    float wt = windowCount == 1 ? (emitDoor ? 0.80f : 0.50f) : ((float)(w + 1) / (windowCount + 1));
                    if (emitDoor && MathF.Abs(wt - doorCenterT) < doorHalfT + 0.14f) continue;
                    openings.Add((wt - winHalfT, wt + winHalfT, false));
                }
            }
            openings.Sort((a, b) => a.t0.CompareTo(b.t0));

            float cursorT = 0f;
            for (int i = 0; i <= openings.Count; i++)
            {
                float solidEndT = i < openings.Count ? openings[i].t0 : 1f;
                if (solidEndT - cursorT > 0.02f)
                {
                    Vector2 sA = Vector2.Lerp(pA, pB, cursorT);
                    Vector2 sB = Vector2.Lerp(pA, pB, solidEndT);
                    float segLen = Vector2.Distance(sA, sB);
                    if (segLen >= 0.20f)
                    {
                        Vector2 mid = (sA + sB) * 0.5f;
                        outVolumes.Add(new PlannerMacroVolume
                        {
                            Position = new Vector3(mid.X, storyBaseY + storyHeightM * 0.5f, mid.Y),
                            Rotation = panelRot,
                            HalfExtents = new Vector3(halfThick, storyHeightM * 0.5f, segLen * 0.5f),
                            Kind = PlanElementKind.WallLog,
                            Stage = PlanBuildStage.Stage2_Walls,
                            StoryIndex = storyIndex,
                            IsCylinder = false
                        });
                    }
                }

                if (i < openings.Count)
                {
                    var op = openings[i];
                    Vector2 oA = Vector2.Lerp(pA, pB, op.t0);
                    Vector2 oB = Vector2.Lerp(pA, pB, op.t1);
                    float opLen = Vector2.Distance(oA, oB);
                    Vector2 oMid = (oA + oB) * 0.5f;

                    if (opLen >= 0.25f)
                    {
                        if (op.isDoor)
                        {
                            float headerH = storyHeightM - 2.26f;
                            if (headerH > 0.15f)
                            {
                                outVolumes.Add(new PlannerMacroVolume
                                {
                                    Position = new Vector3(oMid.X, storyBaseY + 2.26f + headerH * 0.5f, oMid.Y),
                                    Rotation = panelRot,
                                    HalfExtents = new Vector3(halfThick, headerH * 0.5f, opLen * 0.5f),
                                    Kind = PlanElementKind.WallLog,
                                    Stage = PlanBuildStage.Stage2_Walls,
                                    StoryIndex = storyIndex,
                                    IsCylinder = false
                                });
                            }
                        }
                        else
                        {
                            // Pencere alt parapet (0..0.85m) + ust lento (1.85m..storyHeightM)
                            outVolumes.Add(new PlannerMacroVolume
                            {
                                Position = new Vector3(oMid.X, storyBaseY + 0.425f, oMid.Y),
                                Rotation = panelRot,
                                HalfExtents = new Vector3(halfThick, 0.425f, opLen * 0.5f),
                                Kind = PlanElementKind.WallLog,
                                Stage = PlanBuildStage.Stage2_Walls,
                                StoryIndex = storyIndex,
                                IsCylinder = false
                            });
                            float winHeaderH = storyHeightM - 1.85f;
                            if (winHeaderH > 0.15f)
                            {
                                outVolumes.Add(new PlannerMacroVolume
                                {
                                    Position = new Vector3(oMid.X, storyBaseY + 1.85f + winHeaderH * 0.5f, oMid.Y),
                                    Rotation = panelRot,
                                    HalfExtents = new Vector3(halfThick, winHeaderH * 0.5f, opLen * 0.5f),
                                    Kind = PlanElementKind.WallLog,
                                    Stage = PlanBuildStage.Stage2_Walls,
                                    StoryIndex = storyIndex,
                                    IsCylinder = false
                                });
                            }
                        }
                    }

                    if (op.t1 > cursorT) cursorT = op.t1;
                }
            }
        }

        private static void EmitMacroClippedSlabBands(
            HousePlanGraph graph,
            Vector2 fAxis,
            Vector2 rAxis,
            float minF,
            int bandCount,
            float bandStepF,
            float slabY,
            Quaternion slabRot,
            PlanElementKind kind,
            PlanBuildStage stage,
            int storyIndex,
            List<(Vector2 A, Vector2 B)> clippedSegs,
            List<PlannerMacroVolume> outVolumes)
        {
            for (int b = 0; b < bandCount; b++)
            {
                float pf = minF + (b + 0.5f) * bandStepF;
                ClipLineInsidePolygonAnalytical(graph, graph.CentroidXZ + fAxis * pf, rAxis, clippedSegs);
                for (int k = 0; k < clippedSegs.Count; k++)
                {
                    Vector2 a2 = clippedSegs[k].A;
                    Vector2 b2 = clippedSegs[k].B;
                    float len = Vector2.Distance(a2, b2);
                    if (len < 0.35f) continue;
                    Vector2 mid = (a2 + b2) * 0.5f;
                    outVolumes.Add(new PlannerMacroVolume
                    {
                        Position = new Vector3(mid.X, slabY, mid.Y),
                        Rotation = slabRot,
                        HalfExtents = new Vector3(bandStepF * 0.49f, 0.08f, len * 0.5f),
                        Kind = kind,
                        Stage = stage,
                        StoryIndex = storyIndex,
                        IsCylinder = false
                    });
                }
            }
        }

        private static void EmitAtticVStrutPair(
            Vector3 apex,
            float eaveY,
            Vector2 rAxis,
            int storyCount,
            List<PlanElementEmit> outElements)
        {
            const float spread = 0.90f;
            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 foot = new Vector3(apex.X + rAxis.X * (spread * side), eaveY, apex.Z + rAxis.Y * (spread * side));
                Vector3 d = apex - foot;
                float len = d.Length();
                if (len < 0.30f) continue;
                outElements.Add(new PlanElementEmit
                {
                    Kind = PlanElementKind.Rafter,
                    Stage = PlanBuildStage.Stage4_RaftersAndRoof,
                    StoryIndex = storyCount,
                    WallBayId = 0,
                    Position = (foot + apex) * 0.5f,
                    Rotation = CreateFromToUp(d / len),
                    LengthM = len,
                    DiameterM = DefaultRafterDiameterM,
                    HalfExtents = new Vector3(DefaultRafterDiameterM * 0.5f, len * 0.5f, DefaultRafterDiameterM * 0.5f),
                    IsGrounded = false,
                    IsBuiltLocked = false
                });
            }
        }

        private static float SampleShedRoofY(
            HousePlanGraph graph,
            Vector2 ptXZ,
            Vector2 rAxis,
            float minR,
            float spanR,
            float eaveY,
            float ridgeRise)
        {
            float pr = Vector2.Dot(ptXZ - graph.CentroidXZ, rAxis);
            float frac = HousePlanGraph.Clamp((pr - minR) / MathF.Max(0.25f, spanR), 0f, 1f);
            return eaveY + frac * ridgeRise;
        }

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

        /// <summary>
        /// Tam analitik dogru-cokgen sinir kesisimi (0.000m hava boslugu).
        /// Hem konveks (4/5/6/8-gen) hem konkav (L-tipi / serbest cokgen) ayak izlerinde tum ic araliklari dondurur.
        /// </summary>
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
                    // Dogru kenara paralel: kenar uzerindeyse iki ucunu da ekle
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

            // Yakin kose kesisimlerini tekillestir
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

                // Bitisik ic araliklari birlestir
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

        // =========================================================================
        // KANONIK MODULER YAPI URETICISI (FAZ R2/R3/R4 — 0-GC, TEK GECIS, TAM DAG)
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

            if (graph.Posts.Count == 0 && graph.WallBays.Count == 0)
            {
                roofResult?.Clear();
                return;
            }

            // 0) Cati cercevesini coz (yalnizca dolu hucre varsa)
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

            // =========================================================================
            // ASAMA 1: TEK GECISLI DIREKLER (L0_FoundationPit + L1_Post — YALNIZCA graph.Posts!)
            // =========================================================================
            for (int i = 0; i < postCount; i++)
            {
                ModularPostSpec post = graph.Posts[i];
                float diam = ResolveModularPostDiameter(post.Roles);
                float totalH = MathF.Max(0.40f, post.TopY - post.BaseY);
                float cy = post.BaseY + totalH * 0.5f;
                Vector3 worldPos = new Vector3(post.WorldXZ.X, cy, post.WorldXZ.Y);
                Vector3 halfExt = new Vector3(diam * 0.5f, totalH * 0.5f, diam * 0.5f);

                int pitDagId = -1;
                if (post.IsGrounded)
                {
                    float embed = post.PlannedEmbedDepthM > 0f
                        ? post.PlannedEmbedDepthM
                        : CanonicalCarpentrySpec.DefaultPostEmbedDepthM;
                    Vector3 pitWorldPos = new Vector3(post.WorldXZ.X, post.GroundY, post.WorldXZ.Y);
                    pitDagId = AppendVirtualDagNode(
                        outDagEmits,
                        DagLayer.L0_FoundationPit,
                        PlanElementKind.Post,
                        DagRequiredTool.Shovel,
                        storyIndex: 0,
                        wallBayId: 0,
                        courseIndex: 0,
                        worldPosition: pitWorldPos,
                        targetLengthM: embed,
                        plannedEmbedDepthM: embed,
                        needsPostGrooveOrMortise: false);
                }
                _postPitDagIds[i] = pitDagId;

                int postDagId = AppendPhysicalElementAndDag(
                    outElements,
                    outDagEmits,
                    new PlanElementEmit
                    {
                        Kind = PlanElementKind.Post,
                        Stage = PlanBuildStage.Stage1_Posts,
                        StoryIndex = post.MinStory,
                        WallBayId = 0,
                        Position = worldPos,
                        Rotation = Quaternion.Identity,
                        LengthM = totalH,
                        DiameterM = diam,
                        HalfExtents = halfExt,
                        IsGrounded = post.IsGrounded,
                        IsBuiltLocked = post.IsBuiltLocked
                    },
                    DagLayer.L1_Post,
                    DagRequiredTool.TimberLog,
                    courseIndex: 0,
                    plannedEmbedDepthM: post.IsGrounded ? post.PlannedEmbedDepthM : 0f,
                    needsPostGrooveOrMortise: true);
                _postDagIds[i] = postDagId;

                outMacroVolumes.Add(new PlannerMacroVolume
                {
                    Position = worldPos,
                    Rotation = Quaternion.Identity,
                    HalfExtents = halfExt,
                    Kind = PlanElementKind.Post,
                    Stage = PlanBuildStage.Stage1_Posts,
                    StoryIndex = post.MinStory,
                    IsCylinder = true
                });

                if (pitDagId >= 0)
                {
                    AddDagEdge(outDagEdges, pitDagId, postDagId);
                }
            }

            // =========================================================================
            // ASAMA 2: DUVAR UST YASTIKLARI (L2b_FloorBeamOrPlate) & DUVAR KUTUKLERI (L2a_WallLog)
            // AK-15: WallPlate yalnizca [PostA, PostB]'ye baglidir; WallLog'a ASLA bagli degildir!
            // =========================================================================
            float beamDiam = CanonicalCarpentrySpec.BeamDiameterM;
            float beamRadius = beamDiam * 0.5f;

            for (int i = 0; i < graph.WallBays.Count; i++)
            {
                ModularWallBay bay = graph.WallBays[i];
                if (bay.SpanM < 0.30f) continue;

                int postDagA = (uint)bay.PostIndexA < (uint)postCount ? _postDagIds[bay.PostIndexA] : -1;
                int postDagB = (uint)bay.PostIndexB < (uint)postCount ? _postDagIds[bay.PostIndexB] : -1;

                float storyBaseY = graph.BaseGroundY + bay.StoryIndex * graph.StoryHeightM;
                float topBeamY = storyBaseY + graph.StoryHeightM;

                Vector2 deltaW = bay.WorldB - bay.WorldA;
                float lenW = deltaW.Length();
                if (lenW < 0.25f) continue;
                Vector2 dirW = deltaW / lenW;
                Vector3 dirW3 = new Vector3(dirW.X, 0f, dirW.Y);
                Quaternion cylRot = CreateFromToUp(dirW3);

                // 2A) Duvar ust yastigi / kat kirisi (L2b_FloorBeamOrPlate)
                Vector2 midW = (bay.WorldA + bay.WorldB) * 0.5f;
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

                AddDagEdge(outDagEdges, postDagA, plateDagId);
                AddDagEdge(outDagEdges, postDagB, plateDagId);

                if ((uint)bay.BayId < (uint)_bayPlateDagIds.Length)
                {
                    _bayPlateDagIds[bay.BayId] = plateDagId;
                }
                RecordStoryBeam(bay.StoryIndex, bay.BayId, plateDagId, bay.LocalA, bay.LocalB, topBeamY);

                // 2B) Acikliklara gore bolunmus duvar kutukleri (L2a_WallLog) + makro duvar panelleri + acikliklar
                EmitModularWallBayCourses(
                    graph,
                    in bay,
                    storyBaseY,
                    postDagA,
                    postDagB,
                    dirW3,
                    cylRot,
                    outElements,
                    outOpenings,
                    outMacroVolumes,
                    outDagEmits,
                    outDagEdges);
            }

            // =========================================================================
            // ASAMA 3: KAT DOSEME KIRISLERI (L2b), GERCEK 0.24m x 0.045m DOSEME KALASLARI
            //          VE 13-BASAMAKLI MERDIVEN KUYUSU (L3_FloorDeckOrStair)
            // =========================================================================
            if (hasOccupiedRoom && graph.StoryCount >= 2)
            {
                for (int deckStory = 1; deckStory < graph.StoryCount; deckStory++)
                {
                    EmitModularStoryFloorDeckAndStairs(
                        graph,
                        deckStory,
                        qYaw,
                        outElements,
                        outCoverageZones,
                        outMacroVolumes,
                        outDagEmits,
                        outDagEdges);
                }
            }

            // =========================================================================
            // ASAMA 4: ZEMINE GOMULU OLMAYAN UST KAT DIREKLERINI (JETTY VB.) ALT KIRISE BAGLA
            // =========================================================================
            for (int i = 0; i < postCount; i++)
            {
                ModularPostSpec post = graph.Posts[i];
                if (post.IsGrounded || post.MinStory == 0) continue;

                int supportBeamDag = FindSupportingStoryBeamDag(post.MinStory - 1, post.LocalXZ, 0.55f);
                if (supportBeamDag < 0)
                {
                    supportBeamDag = FindAnyNearestStoryBeamDag(post.MinStory - 1, post.LocalXZ);
                }
                AddDagEdge(outDagEdges, supportBeamDag, _postDagIds[i]);
            }

            // =========================================================================
            // ASAMA 5: KANONIK CATI CERCEVESI (GableKingPost -> GableLogs -> Ridge -> Rafter -> 0.24m RoofPlank -> RidgeCap)
            // =========================================================================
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

        private void EmitModularWallBayCourses(
            ModularBuildingPlanGraph graph,
            in ModularWallBay bay,
            float storyBaseY,
            int postDagA,
            int postDagB,
            Vector3 dirW3,
            Quaternion cylRot,
            List<PlanElementEmit> outElements,
            List<PlanOpeningEmit> outOpenings,
            List<PlannerMacroVolume> outMacroVolumes,
            List<StructuredPlanEmit> outDagEmits,
            List<DagEdgePair> outDagEdges)
        {
            float spanM = bay.SpanM;
            float storyH = graph.StoryHeightM;
            float storyTopY = storyBaseY + storyH;
            float logDiam = CanonicalCarpentrySpec.ModularWallLogDiameterM;
            float logRadius = logDiam * 0.5f;
            float coursePitch = CanonicalCarpentrySpec.WallCoursePitchM;
            float beamRadius = CanonicalCarpentrySpec.BeamDiameterM * 0.5f;

            // Zemin kat (StoryIndex == 0) dis/ic bolmeleri yamacta kendi yerel zemin kotuna oturur (1.0m havada kalmaz);
            // ust katlar (>= 1) yatay kat doseme kotuna (BaseGroundY + StoryIndex * StoryHeightM) hizalanir.
            float bayBaseY = storyBaseY;
            float postRadiusA = CanonicalCarpentrySpec.PostDiameterM * 0.5f;
            float postRadiusB = CanonicalCarpentrySpec.PostDiameterM * 0.5f;
            if ((uint)bay.PostIndexA < (uint)graph.Posts.Count)
            {
                postRadiusA = ResolveModularPostDiameter(graph.Posts[bay.PostIndexA].Roles) * 0.5f;
            }
            if ((uint)bay.PostIndexB < (uint)graph.Posts.Count)
            {
                postRadiusB = ResolveModularPostDiameter(graph.Posts[bay.PostIndexB].Roles) * 0.5f;
            }
            if (bay.StoryIndex == 0 &&
                (uint)bay.PostIndexA < (uint)graph.Posts.Count &&
                (uint)bay.PostIndexB < (uint)graph.Posts.Count)
            {
                float localGroundY = MathF.Max(graph.Posts[bay.PostIndexA].GroundY, graph.Posts[bay.PostIndexB].GroundY);
                bayBaseY = HousePlanGraph.Clamp(localGroundY, graph.BaseGroundY - 1.60f, graph.BaseGroundY + 0.20f);
            }
            float bayWallH = MathF.Max(0.40f, storyTopY - bayBaseY);

            WallOpeningKind opening = bay.Opening;
            if (bay.EdgeKind == ModularEdgeKind.OpenPortal)
            {
                opening = WallOpeningKind.WideArchPortal;
            }

            bool hasOpening = opening != WallOpeningKind.Solid;
            bool hasSeparateJambs = false;
            int jambDagL = postDagA;
            int jambDagR = postDagB;
            float jambRadiusL = postRadiusA;
            float jambRadiusR = postRadiusB;
            float openT0 = 0f;
            float openT1 = 1f;
            float openSpanM = MathF.Max(0.60f, spanM - (postRadiusA + postRadiusB));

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
                    Vector2 dirLocal = (bay.LocalB - bay.LocalA) / spanM;
                    Vector2 midLocal = (bay.LocalA + bay.LocalB) * 0.5f;
                    int jIdxL = FindPostIndexNearLocalXZ(graph, midLocal - dirLocal * halfW, 0.28f);
                    int jIdxR = FindPostIndexNearLocalXZ(graph, midLocal + dirLocal * halfW, 0.28f);
                    if (jIdxL >= 0 && jIdxR >= 0 && jIdxL != bay.PostIndexA && jIdxR != bay.PostIndexB)
                    {
                        hasSeparateJambs = true;
                        jambDagL = _postDagIds[jIdxL];
                        jambDagR = _postDagIds[jIdxR];
                        jambRadiusL = ResolveModularPostDiameter(graph.Posts[jIdxL].Roles) * 0.5f;
                        jambRadiusR = ResolveModularPostDiameter(graph.Posts[jIdxR].Roles) * 0.5f;
                        openT0 = 0.5f - halfW / spanM;
                        openT1 = 0.5f + halfW / spanM;
                        openSpanM = halfW * 2f;
                    }
                }
            }

            // PlanOpeningEmit yayimi
            if (hasOpening)
            {
                Vector2 midW = (bay.WorldA + bay.WorldB) * 0.5f;
                bool isWin = opening == WallOpeningKind.SingleWindow || opening == WallOpeningKind.DoubleWindow;
                float baseY = isWin ? (bayBaseY + 0.85f) : bayBaseY;
                outOpenings.Add(new PlanOpeningEmit
                {
                    WallBayId = bay.BayId,
                    StoryIndex = bay.StoryIndex,
                    BaseCenter = new Vector3(midW.X, baseY, midW.Y),
                    Rotation = cylRot,
                    SpanM = openSpanM,
                    IsWindow = isWin
                });
            }

            // Makro duvar panelleri (acikliklara ve yamac zemin kotuna tam uyan temiz izometrik duvar hacimleri)
            EmitModularMacroWallPanels(
                in bay,
                bayBaseY,
                bayWallH,
                dirW3,
                opening,
                hasSeparateJambs,
                openT0,
                openT1,
                outMacroVolumes);

            // Yatay duvar kutuk siralari (L2a_WallLog) — ASLA ara direk uretmez!
            float maxLogCenterY = storyTopY - beamRadius - logRadius * 0.85f;
            float firstCourseOffsetY = MathF.Max(0.16f, logRadius * 0.96f);
            int prevCount = 0;
            int courseIdx = 0;

            for (float logY = bayBaseY + firstCourseOffsetY; logY <= maxLogCenterY + 1e-4f; logY += coursePitch, courseIdx++)
            {
                float relY = logY - bayBaseY;
                bool inDoorHole = opening == WallOpeningKind.Door && relY < 2.26f;
                bool inPortalHole = opening == WallOpeningKind.WideArchPortal && relY < 2.26f;
                bool inWinHole = (opening == WallOpeningKind.SingleWindow || opening == WallOpeningKind.DoubleWindow) &&
                                 relY >= 0.85f && relY <= 1.85f;

                int curCount = 0;

                if (hasSeparateJambs)
                {
                    // Sol sove bolmesi [0 .. openT0]
                    EmitWallCourseSegment(
                        in bay, logY, cylRot, courseIdx,
                        0f, openT0, postDagA, jambDagL, postRadiusA, jambRadiusL,
                        prevCount, ref curCount,
                        outElements, outDagEmits, outDagEdges);

                    // Orta aciklik bolmesi [openT0 .. openT1] (yalnizca parapet veya lento sirasinda!)
                    if (!inDoorHole && !inWinHole)
                    {
                        EmitWallCourseSegment(
                            in bay, logY, cylRot, courseIdx,
                            openT0, openT1, jambDagL, jambDagR, jambRadiusL, jambRadiusR,
                            prevCount, ref curCount,
                            outElements, outDagEmits, outDagEdges);
                    }

                    // Sag sove bolmesi [openT1 .. 1]
                    EmitWallCourseSegment(
                        in bay, logY, cylRot, courseIdx,
                        openT1, 1f, jambDagR, postDagB, jambRadiusR, postRadiusB,
                        prevCount, ref curCount,
                        outElements, outDagEmits, outDagEdges);
                }
                else
                {
                    // Tek parca bolme [0 .. 1] (kapi/pencere/kemer boslugu haricinde tam boy)
                    if (!inDoorHole && !inWinHole && !inPortalHole)
                    {
                        EmitWallCourseSegment(
                            in bay, logY, cylRot, courseIdx,
                            0f, 1f, postDagA, postDagB, postRadiusA, postRadiusB,
                            prevCount, ref curCount,
                            outElements, outDagEmits, outDagEdges);
                    }
                }

                // Bir sonraki sira icin onceki sira segmentlerini kopyala (0-GC)
                for (int s = 0; s < curCount; s++)
                {
                    _prevWallSegT0[s] = _curWallSegT0[s];
                    _prevWallSegT1[s] = _curWallSegT1[s];
                    _prevWallSegDag[s] = _curWallSegDag[s];
                }
                prevCount = curCount;
            }
        }

        private void EmitWallCourseSegment(
            in ModularWallBay bay,
            float logY,
            Quaternion cylRot,
            int courseIdx,
            float t0,
            float t1,
            int leftPostDagId,
            int rightPostDagId,
            float leftPostRadiusM,
            float rightPostRadiusM,
            int prevCount,
            ref int curCount,
            List<PlanElementEmit> outElements,
            List<StructuredPlanEmit> outDagEmits,
            List<DagEdgePair> outDagEdges)
        {
            float segLen = (t1 - t0) * bay.SpanM;
            if (segLen < 0.25f) return;

            float logDiam = CanonicalCarpentrySpec.ModularWallLogDiameterM;
            float logRadius = logDiam * 0.5f;
            Vector2 midW = Vector2.Lerp(bay.WorldA, bay.WorldB, 0.5f * (t0 + t1));
            Vector3 worldPos = new Vector3(midW.X, logY, midW.Y);

            // Stage1RigidTimberBridge gercek oluklu zivana kesim boyu: clearLen + 0.14m (orn. 3.20m -> 2.86 + 0.14 = 3.00m)
            float postTrimSumM = leftPostRadiusM + rightPostRadiusM;
            if (postTrimSumM <= 0.01f) postTrimSumM = CanonicalCarpentrySpec.PostDiameterM;
            float netCutLengthM = MathF.Max(0.45f, segLen - postTrimSumM + 0.14f);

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
                    IsGrounded = false,
                    IsBuiltLocked = bay.IsBuiltLocked
                },
                DagLayer.L2a_WallLog,
                DagRequiredTool.TimberLog,
                courseIndex: courseIdx,
                plannedEmbedDepthM: 0f,
                needsPostGrooveOrMortise: false,
                targetLengthOverrideM: netCutLengthM);

            // DAG bagimliliklari:
            // - course == 0 ise [leftPostDag, rightPostDag]
            // - course > 0 ise altindaki ortusen WallLog(course-1) segmentleri;
            //   aciklik ustundeki ilk lento ise (altinda segment yoksa) [leftJamb/Post, rightJamb/Post]!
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
                AddDagEdge(outDagEdges, leftPostDagId, dagId);
                AddDagEdge(outDagEdges, rightPostDagId, dagId);
            }

            if (curCount < _curWallSegDag.Length)
            {
                _curWallSegT0[curCount] = t0;
                _curWallSegT1[curCount] = t1;
                _curWallSegDag[curCount] = dagId;
                curCount++;
            }
        }

        private static void EmitModularMacroWallPanels(
            in ModularWallBay bay,
            float storyBaseY,
            float storyH,
            Vector3 dirW3,
            WallOpeningKind opening,
            bool hasSeparateJambs,
            float openT0,
            float openT1,
            List<PlannerMacroVolume> outMacroVolumes)
        {
            Quaternion panelRot = CreateLookRotation(dirW3, Vector3.UnitY);
            float halfThick = CanonicalCarpentrySpec.ModularWallLogDiameterM * 0.48f;

            if (opening == WallOpeningKind.Solid)
            {
                AddMacroWallBox(in bay, 0f, 1f, storyBaseY, storyBaseY + storyH, panelRot, halfThick, outMacroVolumes);
                return;
            }

            if (opening == WallOpeningKind.WideArchPortal)
            {
                AddMacroWallBox(in bay, 0f, 1f, storyBaseY + 2.26f, storyBaseY + storyH, panelRot, halfThick, outMacroVolumes);
                return;
            }

            if (hasSeparateJambs)
            {
                AddMacroWallBox(in bay, 0f, openT0, storyBaseY, storyBaseY + storyH, panelRot, halfThick, outMacroVolumes);
                AddMacroWallBox(in bay, openT1, 1f, storyBaseY, storyBaseY + storyH, panelRot, halfThick, outMacroVolumes);
            }

            if (opening == WallOpeningKind.Door)
            {
                AddMacroWallBox(in bay, openT0, openT1, storyBaseY + 2.26f, storyBaseY + storyH, panelRot, halfThick, outMacroVolumes);
            }
            else // SingleWindow / DoubleWindow
            {
                AddMacroWallBox(in bay, openT0, openT1, storyBaseY, storyBaseY + 0.85f, panelRot, halfThick, outMacroVolumes);
                AddMacroWallBox(in bay, openT0, openT1, storyBaseY + 1.85f, storyBaseY + storyH, panelRot, halfThick, outMacroVolumes);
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
            Array.Fill(_vertPostDag, -1, 0, VerticesPerStory);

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

            // Merdiven kuyularini isaretle (1x2 Staircase13Step icin 2 hucre + orta kiris engeli; 1x1 VerticalLadderHatch icin tek hucre)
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

            // Alt kat direklerinin (deckY'ye ulasan) izgara dugum haritasini doldur
            for (int i = 0; i < graph.Posts.Count; i++)
            {
                ModularPostSpec p = graph.Posts[i];
                if (p.MinStory > supportStory || p.TopY < deckY - 0.15f) continue;

                float fx = p.LocalXZ.X / cellM - graph.GridOriginX;
                float fz = p.LocalXZ.Y / cellM - graph.GridOriginZ;
                int vx = (int)MathF.Round(fx);
                int vz = (int)MathF.Round(fz);
                if (MathF.Abs(fx - vx) <= 0.08f && MathF.Abs(fz - vz) <= 0.08f &&
                    (uint)vx < VertexDim && (uint)vz < VertexDim)
                {
                    _vertPostDag[vz * VertexDim + vx] = _postDagIds[i];
                }
            }

            // 1) Alt kattan zaten uretilmis ortogonal WallPlate kirislerini izgara haritasina isle (sifir duplike!)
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

            // 2) Yatay ana kirisler / kuyu baslik kirisleri (X boyunca, <= 3.20m) — L2b_FloorBeamOrPlate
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
                            if (_vertPostDag[vz * VertexDim + segB] >= 0) break;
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

            // 3) Dikey doseme kirisleri / kuyu yan kirisleri (Z boyunca her 1.60m'de, <= 3.20m) — L2b_FloorBeamOrPlate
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
                            if (_vertPostDag[segB * VertexDim + vx] >= 0 || HasHorizBeamTouchingVertex(vx, segB))
                            {
                                break;
                            }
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

            // 4) Kat doseme kapsama bolgesi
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

            // 5) Gercek 0.24m x 0.045m doseme kalaslari (FloorRowPitchM=0.246m, FloorBaySeamGapM=0.006m, AK-16)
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

                    ClipFloorCellForChamfer(
                        _floorCellChamfer[cLo], gzLo, graph.GridOriginZ, cellM, zLo, zHi,
                        ref bayLeftX, ref bayRightX);
                    if (gzHi != gzLo)
                    {
                        ClipFloorCellForChamfer(
                            _floorCellChamfer[cHi], gzHi, graph.GridOriginZ, cellM, zLo, zHi,
                            ref bayLeftX, ref bayRightX);
                    }

                    if (bayRightX - bayLeftX < 0.14f) continue;

                    CanonicalCarpentrySpec.ComputeClampedBayPlankInterval(
                        bayLeftX,
                        bayRightX,
                        isFirstBay: false,
                        isLastBay: false,
                        outerOverhangM: 0f,
                        seamGapM: bayGap,
                        out float centerX,
                        out float plankLen,
                        out _,
                        out _);

                    if (plankLen < 0.08f) continue;

                    int leftBeamDag = _vertBeamDag[gzMid * VertexDim + gx];
                    int rightBeamDag = _vertBeamDag[gzMid * VertexDim + (gx + 1)];
                    if (leftBeamDag < 0)
                    {
                        leftBeamDag = FindSupportingStoryBeamDag(supportStory, new Vector2(bayLeftX, zMid), 0.75f);
                    }
                    if (rightBeamDag < 0)
                    {
                        rightBeamDag = FindSupportingStoryBeamDag(supportStory, new Vector2(bayRightX, zMid), 0.75f);
                    }
                    if (leftBeamDag < 0) leftBeamDag = _horizBeamDag[gzMid * GridDim + gx];
                    if (rightBeamDag < 0) rightBeamDag = _horizBeamDag[(gzMid + 1) * GridDim + gx];
                    if (leftBeamDag < 0) leftBeamDag = FindAnyNearestStoryBeamDag(supportStory, new Vector2(centerX, zMid));
                    if (rightBeamDag < 0) rightBeamDag = leftBeamDag;

                    Vector3 worldPos = graph.LocalToWorld3D(new Vector3(centerX, plankY, zMid));
                    Vector3 halfExt = new Vector3(plankLen * 0.5f, plankThick * 0.5f, rowW * 0.5f);

                    int plankDag = AppendPhysicalElementAndDag(
                        outElements,
                        outDagEmits,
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

            // 6) 13-basamakli merdiven ve 1x1 dik merdiven uretimi (L3_FloorDeckOrStair)
            for (int i = 0; i < graph.Stairwells.Count; i++)
            {
                ModularStairwellSpec st = graph.Stairwells[i];
                if (!st.IsValid || st.FromStory != supportStory) continue;

                if (st.StairKind == ModularStairKind.VerticalLadderHatch)
                {
                    EmitModularVerticalLadderHatch(
                        graph,
                        in st,
                        deckY,
                        qYaw,
                        outElements,
                        outMacroVolumes,
                        outDagEmits,
                        outDagEdges);
                }
                else
                {
                    EmitModularStaircase13Step(
                        graph,
                        in st,
                        deckY,
                        qYaw,
                        outElements,
                        outMacroVolumes,
                        outDagEmits,
                        outDagEdges);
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
                outElements,
                outDagEmits,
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

            // Ust merdiven baslik kirisini (ve ust kat ise alt kat destegini) bul
            Vector2 headerMidLocal = c1Mid + flight2 * (ModularBuildingPlanGraph.HalfModuleM * 0.5f);
            int headerBeamDag = FindSupportingStoryBeamDag(st.FromStory, headerMidLocal, 0.75f);
            if (headerBeamDag < 0)
            {
                headerBeamDag = FindAnyNearestStoryBeamDag(st.FromStory, headerMidLocal);
            }

            int lowerSupportDag = -1;
            if (st.FromStory > 0)
            {
                lowerSupportDag = FindSupportingStoryBeamDag(st.FromStory - 1, botXZ, 1.20f);
                if (lowerSupportDag < 0) lowerSupportDag = FindAnyNearestStoryBeamDag(st.FromStory - 1, botXZ);
            }

            // Zemin katta baslangic ankraj taban basamagi (TimberBlueprintStructuralAnalyzer'da cift uclu mesnet!)
            Vector3 sideW3 = Vector3.Transform(new Vector3(side2.X, 0f, side2.Y), qYaw);
            Quaternion treadRot = CreateBasisRotation(sideW3, Vector3.UnitY, Vector3.Cross(sideW3, Vector3.UnitY));

            Vector3 strDeltaLocal = topLocal - botLocal;
            Vector3 strDeltaW = Vector3.Transform(strDeltaLocal, qYaw);
            float stringerLen = strDeltaW.Length();
            Quaternion stringerRot = CreateFromToUp(strDeltaW / MathF.Max(1e-4f, stringerLen));
            float stringerDiam = CanonicalCarpentrySpec.BeamDiameterM;
            const float stringerHalfOffset = 0.44f;

            // 2 yan merdiven limonu (stringer) — 0.36m duvar/kuyu bosluguyla yan duvar yuku cekmez!
            int leftStringerDag = -1;
            int rightStringerDag = -1;

            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 offLocal = new Vector3(side2.X * (side * stringerHalfOffset), 0f, side2.Y * (side * stringerHalfOffset));
                Vector3 midWorld = graph.LocalToWorld3D((botLocal + topLocal) * 0.5f + offLocal);
                Vector3 he = new Vector3(stringerDiam * 0.5f, stringerLen * 0.5f, stringerDiam * 0.5f);

                int strDag = AppendPhysicalElementAndDag(
                    outElements,
                    outDagEmits,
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

            // 13 basamak (0.24m derinlik x 0.045m kalinlik x 1.20m genislik)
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
                    outElements,
                    outDagEmits,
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
            if (headerBeamDag < 0)
            {
                headerBeamDag = FindAnyNearestStoryBeamDag(st.FromStory, headerMidLocal);
            }

            int lowerSupportDag = -1;
            if (st.FromStory > 0)
            {
                lowerSupportDag = FindSupportingStoryBeamDag(st.FromStory - 1, ladderXZ, 1.20f);
                if (lowerSupportDag < 0)
                {
                    lowerSupportDag = FindAnyNearestStoryBeamDag(st.FromStory - 1, ladderXZ);
                }
            }

            int leftRailDag = -1;
            int rightRailDag = -1;
            for (int side = -1; side <= 1; side += 2)
            {
                Vector2 railLocalXZ = ladderXZ + side2 * (side * railHalfSpan);
                Vector3 railWorld = graph.LocalToWorld3D(new Vector3(railLocalXZ.X, railMidY, railLocalXZ.Y));
                Vector3 he = new Vector3(railDiam * 0.5f, railLen * 0.5f, railDiam * 0.5f);

                int railDag = AppendPhysicalElementAndDag(
                    outElements,
                    outDagEmits,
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
                    outElements,
                    outDagEmits,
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

            // 5.0) Cati kati tasiyici ve gergi kirisleri (FlatTerrace dahil tum catilarda ic aciklik tasimasi ve yan itme dengesi)
            EmitModularAtticTieBeams(
                graph,
                topStory,
                roofResult.EaveY,
                outElements,
                outMacroVolumes,
                outDagEmits,
                outDagEdges);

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

            // 5A) GableKingPost (EG-2 kok duzeltmesi: IsGrounded=false, L0_FoundationPit ASLA yok,
            //     ebeveyn yalnizca alttaki WallPlate / TieBeam!)
            for (int i = 0; i < kingCount; i++)
            {
                GableKingPostSpec kp = roofResult.GableKingPosts[i];
                if (kp.IsGrounded || kp.SupportWallBayId < 0) continue;
                float h = kp.TopY - kp.BaseY;
                if (h < 0.20f) continue;

                int supportPlateDag = GetBayPlateDagId(kp.SupportWallBayId);
                if (supportPlateDag < 0)
                {
                    supportPlateDag = FindSupportingStoryBeamDag(topStory, kp.PositionLocalXZ, 0.55f);
                }
                if (supportPlateDag < 0) continue;

                float diam = kp.DiameterM > 0.05f ? kp.DiameterM : 0.24f;
                Vector3 worldPos = graph.LocalToWorld3D(new Vector3(kp.PositionLocalXZ.X, kp.BaseY + h * 0.5f, kp.PositionLocalXZ.Y));
                Vector3 he = new Vector3(diam * 0.5f, h * 0.5f, diam * 0.5f);

                int kingDag = AppendPhysicalElementAndDag(
                    outElements,
                    outDagEmits,
                    new PlanElementEmit
                    {
                        Kind = PlanElementKind.Post,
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
                    DagLayer.L1_Post,
                    DagRequiredTool.TimberLog,
                    courseIndex: 0,
                    plannedEmbedDepthM: 0f,
                    needsPostGrooveOrMortise: true);

                outMacroVolumes.Add(new PlannerMacroVolume
                {
                    Position = worldPos,
                    Rotation = Quaternion.Identity,
                    HalfExtents = he,
                    Kind = PlanElementKind.Post,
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

            // 5B) Kalkan ucgen kutukleri (GableTriangleLogs -> L2a_WallLog, > 3.60m ise kalkan babasindan 2 yarim bolme!)
            for (int i = 0; i < roofResult.GableTriangleLogs.Count; i++)
            {
                GableTriangleLogSpec glog = roofResult.GableTriangleLogs[i];
                if (glog.LengthM < 0.25f) continue;

                int plateDag = GetBayPlateDagId(glog.WallBayId);
                if (plateDag < 0)
                {
                    plateDag = FindSupportingStoryBeamDag(topStory, new Vector2(glog.CenterLocal.X, glog.CenterLocal.Z), 0.75f);
                }
                if (plateDag < 0)
                {
                    plateDag = FindAnyNearestStoryBeamDag(topStory, new Vector2(glog.CenterLocal.X, glog.CenterLocal.Z));
                }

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
                        DagLayer.L2a_WallLog, DagRequiredTool.TimberLog, glog.CourseIndex, 0f, false);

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
                        DagLayer.L2a_WallLog, DagRequiredTool.TimberLog, glog.CourseIndex, 0f, false);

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
                        DagLayer.L2a_WallLog, DagRequiredTool.TimberLog, glog.CourseIndex, 0f, false);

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

            // 5C) Mahya kirisleri (Ridges -> L4a_RidgeAndRafter, <= 3.60m segmentli)
            for (int i = 0; i < ridgeCount; i++)
            {
                RoofRidgeSpec ridge = roofResult.Ridges[i];
                Vector3 deltaLocal = ridge.EndLocal - ridge.StartLocal;
                float len = deltaLocal.Length();
                if (len < 0.20f) continue;

                int parentA = (uint)ridge.SupportKingPostIdA < (uint)kingCount
                    ? _kingPostDagIds[ridge.SupportKingPostIdA]
                    : -1;
                int parentB = (uint)ridge.SupportKingPostIdB < (uint)kingCount
                    ? _kingPostDagIds[ridge.SupportKingPostIdB]
                    : -1;

                if (parentA < 0)
                {
                    parentA = FindAnyNearestStoryBeamDag(topStory, new Vector2(ridge.StartLocal.X, ridge.StartLocal.Z));
                }
                if (parentB < 0)
                {
                    parentB = FindAnyNearestStoryBeamDag(topStory, new Vector2(ridge.EndLocal.X, ridge.EndLocal.Z));
                }

                float diam = ridge.DiameterM > 0.05f ? ridge.DiameterM : CanonicalCarpentrySpec.RidgeBeamDiameterM;
                Vector3 dirW = Vector3.Normalize(Vector3.Transform(deltaLocal / len, qYaw));
                Quaternion rotW = CreateFromToUp(dirW);

                int segs = len > 3.60f ? System.Math.Max(2, (int)MathF.Ceiling(len / ModularBuildingPlanGraph.FullBayM)) : 1;
                float segLen = len / segs;
                Vector3 he = new Vector3(diam * 0.5f, segLen * 0.5f, diam * 0.5f);

                int jointCap = System.Math.Min(segs, _ridgeJointDagScratch.Length - 1);
                _ridgeJointDagScratch[0] = parentA;
                _ridgeJointDagScratch[jointCap] = parentB;

                // Uzun mahya ek yerlerinde (> 3.60m, orn. 1 katli 6.4m x 6.4m orta direksiz acik kabin)
                // alttaki surekli makas gergi kirisinin (RidgeOrTieBeam) tam uzerine oturan cati arasi King-Post dikmesi uret!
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
                                outElements,
                                outDagEmits,
                                new PlanElementEmit
                                {
                                    Kind = PlanElementKind.Post,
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
                                DagLayer.L1_Post,
                                DagRequiredTool.TimberLog,
                                courseIndex: 0,
                                plannedEmbedDepthM: 0f,
                                needsPostGrooveOrMortise: true);

                            outMacroVolumes.Add(new PlannerMacroVolume
                            {
                                Position = kingWorldPos,
                                Rotation = Quaternion.Identity,
                                HalfExtents = kingHe,
                                Kind = PlanElementKind.Post,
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

            // 5D) Mertekler (L4a_RidgeAndRafter):
            //     1. Gecis: Hip & Valley diyagonal mertekler (Jack merteklere ebeveyn olabilsin -> 0 dongu!)
            //     2. Gecis: Common & Jack mertekler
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
                    if (plateDag < 0)
                    {
                        plateDag = FindSupportingStoryBeamDag(topStory, new Vector2(raf.BottomLocal.X, raf.BottomLocal.Z), 0.75f);
                    }
                    if (plateDag < 0)
                    {
                        plateDag = FindAnyNearestStoryBeamDag(topStory, new Vector2(raf.BottomLocal.X, raf.BottomLocal.Z));
                    }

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

            // 5E) Cati yuzey kapsama bolgeleri (PlanCoverageZoneSpec)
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

            // 5F) Gercek 0.24m x 0.045m cati tahtalari (L4b_RoofPlank — AK-16: [LeftRafter, RightRafter])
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
                    if (fallbackPlate < 0)
                    {
                        fallbackPlate = FindAnyNearestStoryBeamDag(topStory, new Vector2(rp.CenterLocal.X, rp.CenterLocal.Z));
                    }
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

            // 5G) Mahya kapak tahtalari (L4c_RidgeCap — 0.32m x 0.045m, 0.012m derz, [LeftTopPlank, RightTopPlank])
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

                int leftTopDag = (uint)cap.LeftTopPlankId < (uint)_roofPlankDagIds.Length
                    ? _roofPlankDagIds[cap.LeftTopPlankId]
                    : -1;
                int rightTopDag = (uint)cap.RightTopPlankId < (uint)_roofPlankDagIds.Length
                    ? _roofPlankDagIds[cap.RightTopPlankId]
                    : -1;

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
            Array.Fill(_vertPostDag, -1, 0, VerticesPerStory);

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

            for (int i = 0; i < graph.Posts.Count; i++)
            {
                ModularPostSpec p = graph.Posts[i];
                if (p.TopY < eaveY - 0.15f) continue;
                float fx = p.LocalXZ.X / cellM - graph.GridOriginX;
                float fz = p.LocalXZ.Y / cellM - graph.GridOriginZ;
                int vx = (int)MathF.Round(fx);
                int vz = (int)MathF.Round(fz);
                if (MathF.Abs(fx - vx) <= 0.08f && MathF.Abs(fz - vz) <= 0.08f &&
                    (uint)vx < VertexDim && (uint)vz < VertexDim)
                {
                    _vertPostDag[vz * VertexDim + vx] = _postDagIds[i];
                }
            }

            // Ust kat mevcut duvar yastiklarini isaretle (duplike gergi basma)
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

            // Ic 3.20m akslarinda yatay (X) ve dikey (Z) cati gergi kirisleri (TieBeam):
            // - Tek katli (StoryCount == 1) orta direksiz acik odalarda (<= 6.40m / 4 hucre):
            //   1. geciste sacak-duvarindan sacak-duvarina kesintisiz King-Post Truss alt gergi kirisleri (<= 6.40m) uretilir,
            //   2. geciste uzunlamasina baglanti gergileri bu ana makas kirislerine bolunerek oturur.
            if (graph.StoryCount <= 1)
            {
                bool emitZTrussFirst = (maxGx - minGx) >= (maxGz - minGz);
                if (emitZTrussFirst)
                {
                    EmitAtticTieBeamAxisPass(
                        graph, topStory, eaveY, minGx, maxGx, minGz, maxGz, tieDiam, tieRad,
                        alongZ: true, maxRunCellsFilter: 4, maxSegCells: 4,
                        outElements, outMacroVolumes, outDagEmits, outDagEdges);
                    EmitAtticTieBeamAxisPass(
                        graph, topStory, eaveY, minGx, maxGx, minGz, maxGz, tieDiam, tieRad,
                        alongZ: false, maxRunCellsFilter: 4, maxSegCells: 4,
                        outElements, outMacroVolumes, outDagEmits, outDagEdges);
                }
                else
                {
                    EmitAtticTieBeamAxisPass(
                        graph, topStory, eaveY, minGx, maxGx, minGz, maxGz, tieDiam, tieRad,
                        alongZ: false, maxRunCellsFilter: 4, maxSegCells: 4,
                        outElements, outMacroVolumes, outDagEmits, outDagEdges);
                    EmitAtticTieBeamAxisPass(
                        graph, topStory, eaveY, minGx, maxGx, minGz, maxGz, tieDiam, tieRad,
                        alongZ: true, maxRunCellsFilter: 4, maxSegCells: 4,
                        outElements, outMacroVolumes, outDagEmits, outDagEdges);
                }

                // > 6.40m kalan uzunlamasina hatlari <= 3.20m bolerek tamamla
                EmitAtticTieBeamAxisPass(
                    graph, topStory, eaveY, minGx, maxGx, minGz, maxGz, tieDiam, tieRad,
                    alongZ: false, maxRunCellsFilter: int.MaxValue, maxSegCells: 2,
                    outElements, outMacroVolumes, outDagEmits, outDagEdges);
                EmitAtticTieBeamAxisPass(
                    graph, topStory, eaveY, minGx, maxGx, minGz, maxGz, tieDiam, tieRad,
                    alongZ: true, maxRunCellsFilter: int.MaxValue, maxSegCells: 2,
                    outElements, outMacroVolumes, outDagEmits, outDagEdges);
            }
            else
            {
                EmitAtticTieBeamAxisPass(
                    graph, topStory, eaveY, minGx, maxGx, minGz, maxGz, tieDiam, tieRad,
                    alongZ: false, maxRunCellsFilter: int.MaxValue, maxSegCells: 2,
                    outElements, outMacroVolumes, outDagEmits, outDagEdges);
                EmitAtticTieBeamAxisPass(
                    graph, topStory, eaveY, minGx, maxGx, minGz, maxGz, tieDiam, tieRad,
                    alongZ: true, maxRunCellsFilter: int.MaxValue, maxSegCells: 2,
                    outElements, outMacroVolumes, outDagEmits, outDagEdges);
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
                                if (_vertPostDag[vz * VertexDim + segB] >= 0 || HasVertBeamTouchingVertex(segB, vz)) break;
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
                                if (_vertPostDag[segB * VertexDim + vx] >= 0 || HasHorizBeamTouchingVertex(vx, segB)) break;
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

        // ==================== EMITMODULAR YARDIMCILARI (0-GC) ====================

        private static float ResolveModularPostDiameter(PostRoleFlags roles)
        {
            if (roles == PostRoleFlags.OpeningJamb) return 0.24f;
            return CanonicalCarpentrySpec.PostDiameterM;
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

        private static int FindPostIndexNearLocalXZ(ModularBuildingPlanGraph graph, Vector2 localXZ, float maxDistM)
        {
            float bestSq = maxDistM * maxDistM;
            int bestIdx = -1;
            for (int i = 0; i < graph.Posts.Count; i++)
            {
                float dSq = Vector2.DistanceSquared(graph.Posts[i].LocalXZ, localXZ);
                if (dSq <= bestSq)
                {
                    bestSq = dSq;
                    bestIdx = i;
                }
            }
            return bestIdx;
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
            if (_storyBeamCount >= _storyBeams.Length)
            {
                Array.Resize(ref _storyBeams, _storyBeams.Length * 2);
            }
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
            if (_ridgeSegCount >= _ridgeSegs.Length)
            {
                Array.Resize(ref _ridgeSegs, _ridgeSegs.Length * 2);
            }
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
            if (_rafterSegCount >= _rafterSegs.Length)
            {
                Array.Resize(ref _rafterSegs, _rafterSegs.Length * 2);
            }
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
                int postDag = _vertPostDag[vz * VertexDim + vx];
                if (postDag >= 0) return postDag;
            }

            if (allowHoriz)
            {
                if (vx > 0 && _horizBeamDag[vz * GridDim + (vx - 1)] >= 0)
                    return _horizBeamDag[vz * GridDim + (vx - 1)];
                if (vx < GridDim && _horizBeamDag[vz * GridDim + vx] >= 0)
                    return _horizBeamDag[vz * GridDim + vx];
            }

            if (vz > 0 && _vertBeamDag[(vz - 1) * VertexDim + vx] >= 0)
                return _vertBeamDag[(vz - 1) * VertexDim + vx];
            if (vz < GridDim && _vertBeamDag[vz * VertexDim + vx] >= 0)
                return _vertBeamDag[vz * VertexDim + vx];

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

            if (raf.Role == RoofRafterRole.Jack)
            {
                if ((uint)id < (uint)roofResult.Rafters.Count)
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
            }

            if ((uint)id < (uint)roofResult.Ridges.Count)
            {
                int ridgeDag = ResolveRidgeSegmentDagNear(id, raf.TopLocal);
                if (ridgeDag >= 0) return ridgeDag;
            }

            // Shed / FlatTerrace / piramit Hip: ust uctaki en yakin duvar ust yastigina bagla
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
