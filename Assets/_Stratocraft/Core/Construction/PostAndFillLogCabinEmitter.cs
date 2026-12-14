#nullable enable
using System;
using System.Collections.Generic;
using System.Numerics;

namespace Stratocraft.Core.Construction
{
    public struct PlannerMacroVolume
    {
        public Vector3 Position;
        public Quaternion Rotation;
        public Vector3 HalfExtents;
        public PlanElementKind Kind;
        public PlanBuildStage Stage;
        public int StoryIndex;
        public bool IsCylinder;
    }

    /// <summary>
    /// 1. Ekol: Sutunlu &amp; Oluklu Kutuk Ev (LogPostAndFill) plan ureticisi.
    /// HousePlanGraph uzerindeki her turlu 4/5/6/8-gen, L veya serbest cokgeni 4 katmanli
    /// (Direk -> Duvar -> Kiris/Doseme -> Mertek/Cati) plan ogelerine, OBB kapsama bolgelerine
    /// ve izometrik mimar modu makro onizleme hacimlerine donusturur.
    /// </summary>
    public sealed class PostAndFillLogCabinEmitter : IBuildingSchoolPlanEmitter
    {
        public const float DefaultPostDiameterM = 0.34f;
        public const float DefaultBeamDiameterM = 0.30f;
        public const float DefaultTieBeamDiameterM = 0.22f;
        public const float DefaultWallLogDiameterM = 0.28f;
        public const float DefaultRafterDiameterM = 0.22f;
        public const float DefaultPostEmbedM = 0.50f;
        public const float CanonicalPlankWidthM = 0.24f;
        public const float CanonicalPlankThickM = 0.045f;
        public const float CanonicalPlankPitchM = 0.242f;
        public const float CanonicalPlankLengthM = 2.20f;

        public BuildingSchoolPlanKind School => BuildingSchoolPlanKind.LogPostAndFill;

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
                if (emitDoor && relY < 2.02f)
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
                            float headerH = storyHeightM - 2.02f;
                            if (headerH > 0.15f)
                            {
                                outVolumes.Add(new PlannerMacroVolume
                                {
                                    Position = new Vector3(oMid.X, storyBaseY + 2.02f + headerH * 0.5f, oMid.Y),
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
    }
}
