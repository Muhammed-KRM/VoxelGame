#nullable enable
using System;
using System.Collections.Generic;
using System.Numerics;

namespace Stratocraft.Core.Construction
{
    /// <summary>
    /// 1. Ekol: Sutunlu & Oluklu Kutuk Ev (LogPostAndFill) plan ureticisi.
    /// HousePlanGraph uzerindeki her turlu 4/5/6/8-gen veya L cokgeni 4 katmanli (Direk -> Duvar -> Kiris/Doseme -> Mertek/Cati)
    /// plan ogelerine ve OBB alan kapsama bolgelerine donusturur. Asla 7.4m garip orta cati diregi uretmez.
    /// </summary>
    public sealed class PostAndFillLogCabinEmitter : IBuildingSchoolPlanEmitter
    {
        public const float DefaultPostDiameterM = 0.34f;
        public const float DefaultBeamDiameterM = 0.30f;
        public const float DefaultWallLogDiameterM = 0.28f;
        public const float DefaultRafterDiameterM = 0.22f;
        public const float DefaultPostEmbedM = 0.50f;
        public const float CanonicalPlankWidthM = 0.24f;
        public const float CanonicalPlankThickM = 0.045f;
        public const float CanonicalPlankPitchM = 0.242f;
        public const float CanonicalPlankLengthM = 2.20f;

        public BuildingSchoolPlanKind School => BuildingSchoolPlanKind.LogPostAndFill;

        public void Emit(
            HousePlanGraph graph,
            List<PlanElementEmit> outElements,
            List<PlanCoverageZoneSpec> outCoverageZones,
            List<PlanOpeningEmit> outOpenings)
        {
            outElements.Clear();
            outCoverageZones.Clear();
            outOpenings.Clear();
            if (graph == null || graph.Vertices.Count < 3) return;

            int bayId = 1;

            // =========================================================================
            // ASAMA 1: Tasiyici Cevre Direkleri, Acikliga Gore Ic Sutunlar & Kalkan Dikmeleri
            // =========================================================================
            for (int i = 0; i < graph.Columns.Count; i++)
            {
                var col = graph.Columns[i];
                float h = (col.TopY - col.BaseY) + DefaultPostEmbedM;
                float cy = (col.BaseY - DefaultPostEmbedM) + h * 0.5f;
                outElements.Add(new PlanElementEmit
                {
                    Kind = PlanElementKind.Post,
                    Stage = PlanBuildStage.Stage1_Posts,
                    StoryIndex = 0,
                    WallBayId = 0,
                    Position = new Vector3(col.PositionXZ.X, cy, col.PositionXZ.Y),
                    Rotation = Quaternion.Identity,
                    LengthM = h,
                    DiameterM = DefaultPostDiameterM,
                    HalfExtents = new Vector3(DefaultPostDiameterM * 0.5f, h * 0.5f, DefaultPostDiameterM * 0.5f),
                    IsGrounded = true,
                    IsBuiltLocked = false
                });
            }

            // Kalkan duvar uclarinda cati mahyasina cikan dis dikmeler (ic odaya asla degil!)
            for (int i = 0; i < graph.RoofGablePosts.Count; i++)
            {
                var gp = graph.RoofGablePosts[i];
                float h = MathF.Max(0.85f, gp.TopY - gp.BaseY);
                outElements.Add(new PlanElementEmit
                {
                    Kind = PlanElementKind.Post,
                    Stage = PlanBuildStage.Stage1_Posts,
                    StoryIndex = graph.StoryCount - 1,
                    WallBayId = 0,
                    Position = new Vector3(gp.PositionXZ.X, gp.BaseY + h * 0.5f, gp.PositionXZ.Y),
                    Rotation = Quaternion.Identity,
                    LengthM = h,
                    DiameterM = 0.28f,
                    HalfExtents = new Vector3(0.14f, h * 0.5f, 0.14f),
                    IsGrounded = false,
                    IsBuiltLocked = false
                });
            }

            // =========================================================================
            // ASAMA 2: Dis Duvarlar + Ic Oda Bolme Duvarlari + Kapi/Pencere Bosluklari
            // =========================================================================
            for (int s = 0; s < graph.StoryCount; s++)
            {
                float storyBaseY = graph.BaseGroundY + s * graph.StoryHeightM;
                for (int e = 0; e < graph.ExteriorEdges.Count; e++)
                {
                    var edge = graph.ExteriorEdges[e];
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
                        ref bayId,
                        outElements,
                        outOpenings);
                }

                // Kat kirisi / ust sacak kusagi (Asama 3: Kirisler)
                float topBeamY = storyBaseY + graph.StoryHeightM;
                for (int e = 0; e < graph.ExteriorEdges.Count; e++)
                {
                    var edge = graph.ExteriorEdges[e];
                    Vector2 pA = graph.Vertices[edge.VertexA].Position;
                    Vector2 pB = graph.Vertices[edge.VertexB].Position;
                    EmitSegmentedBeamLine(
                        pA,
                        pB,
                        topBeamY,
                        s,
                        PlanElementKind.FloorBeam,
                        PlanBuildStage.Stage3_BeamsAndFloor,
                        edge.IsBuiltLocked,
                        outElements);
                }
            }

            // Ic oda bolme duvarlari (Asama 2)
            for (int iw = 0; iw < graph.InteriorWalls.Count; iw++)
            {
                var wall = graph.InteriorWalls[iw];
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
                    ref bayId,
                    outElements,
                    outOpenings);
            }

            // =========================================================================
            // ASAMA 3: Ic Kat Doseme Kirisleri + Cokgen Doseme Alanlari (Merdiven Boslugu Haric)
            // =========================================================================
            EmitInteriorFloorBeamsAndPlanks(graph, outElements, outCoverageZones);

            // =========================================================================
            // ASAMA 4: Mertekler + Mahya/Kirma Kirisleri + Cati Kalaslari
            // =========================================================================
            EmitRoofStructureAndSheathing(graph, outElements, outCoverageZones);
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

            float doorCenterT = 0.5f;
            float doorHalfT = hasDoor ? MathF.Min(0.42f, (doorWidthM * 0.5f) / totalLen) : 0f;

            // Pencere bolgeleri
            float winSpan = MathF.Min(1.55f, totalLen * 0.28f);
            float winHalfT = (winSpan * 0.5f) / totalLen;

            if (hasDoor && totalLen >= 2.2f)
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
            }

            if (windowCount > 0 && totalLen >= 2.6f)
            {
                for (int w = 0; w < windowCount; w++)
                {
                    float wt = windowCount == 1 ? (hasDoor ? 0.80f : 0.50f) : ((float)(w + 1) / (windowCount + 1));
                    if (hasDoor && MathF.Abs(wt - doorCenterT) < doorHalfT + 0.14f) continue;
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
                }
            }

            // Yatay duvar kutuk siralari (0.28m adim)
            int courses = System.Math.Max(1, (int)MathF.Floor((storyHeightM - 0.25f) / DefaultWallLogDiameterM));
            for (int c = 0; c < courses; c++)
            {
                float logY = storyBaseY + 0.16f + c * DefaultWallLogDiameterM;
                float relY = logY - storyBaseY;

                // Bosluk araliklarini (t0..t1) hesapla ve dolgu parcalarini uret
                var holes = new List<(float t0, float t1)>(3);
                if (hasDoor && relY < 2.02f)
                {
                    holes.Add((doorCenterT - doorHalfT, doorCenterT + doorHalfT));
                }
                if (windowCount > 0 && totalLen >= 2.6f && relY >= 0.85f && relY <= 1.85f)
                {
                    for (int w = 0; w < windowCount; w++)
                    {
                        float wt = windowCount == 1 ? (hasDoor ? 0.80f : 0.50f) : ((float)(w + 1) / (windowCount + 1));
                        if (hasDoor && MathF.Abs(wt - doorCenterT) < doorHalfT + 0.14f) continue;
                        holes.Add((wt - winHalfT, wt + winHalfT));
                    }
                }

                holes.Sort((x, y) => x.t0.CompareTo(y.t0));
                float cursorT = 0f;
                for (int hi = 0; hi <= holes.Count; hi++)
                {
                    float segEndT = hi < holes.Count ? holes[hi].t0 : 1f;
                    if (segEndT - cursorT > 0.05f)
                    {
                        EmitSegmentedWallCourse(
                            Vector2.Lerp(pA, pB, cursorT),
                            Vector2.Lerp(pA, pB, segEndT),
                            logY,
                            wallRot,
                            storyIndex,
                            thisBay,
                            isLocked,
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
            int bayId,
            bool isLocked,
            List<PlanElementEmit> outElements)
        {
            float len = Vector2.Distance(a, b);
            if (len < 0.35f) return;
            int segs = System.Math.Max(1, (int)MathF.Ceiling(len / HousePlanGraph.DefaultMaxBaySpanM));
            float segLen = len / segs;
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
            bool isLocked,
            List<PlanElementEmit> outElements)
        {
            Vector2 d = b - a;
            float len = d.Length();
            if (len < 0.35f) return;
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
                    DiameterM = DefaultBeamDiameterM,
                    HalfExtents = new Vector3(DefaultBeamDiameterM * 0.5f, segLen * 0.5f, DefaultBeamDiameterM * 0.5f),
                    IsGrounded = false,
                    IsBuiltLocked = isLocked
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
            float spanF = maxF - minF;
            float spanR = maxR - minR;

            int startStory = graph.StoryCount >= 2 ? 1 : (graph.RoofStyle == RoofStylePreset.FlatTerrace ? 1 : 99);
            int endStory = graph.RoofStyle == RoofStylePreset.FlatTerrace ? graph.StoryCount : graph.StoryCount - 1;

            Quaternion plankRot = CreateLookRotation(
                new Vector3(fAxis.X, 0f, fAxis.Y),
                Vector3.UnitY);

            for (int s = startStory; s <= endStory; s++)
            {
                float deckY = graph.BaseGroundY + s * graph.StoryHeightM;
                int joistCount = System.Math.Max(2, (int)MathF.Ceiling(spanF / 1.80f));
                for (int j = 1; j < joistCount; j++)
                {
                    float pf = minF + spanF * ((float)j / joistCount);
                    ClipSegmentInsidePolygon(graph, graph.CentroidXZ + fAxis * pf, rAxis, minR, maxR, out Vector2 jA, out Vector2 jB);
                    if (Vector2.Distance(jA, jB) >= 1.2f)
                    {
                        EmitSegmentedBeamLine(jA, jB, deckY, s, PlanElementKind.FloorBeam, PlanBuildStage.Stage3_BeamsAndFloor, false, outElements);
                    }
                }

                // Kat doseme alan kapsama bolgesi
                Vector2 deckCenter2 = graph.CentroidXZ + fAxis * ((minF + maxF) * 0.5f) + rAxis * ((minR + maxR) * 0.5f);
                outCoverageZones.Add(new PlanCoverageZoneSpec
                {
                    Stage = PlanBuildStage.Stage3_BeamsAndFloor,
                    ElementKind = PlanElementKind.FloorPlank,
                    Center = new Vector3(deckCenter2.X, deckY + 0.16f, deckCenter2.Y),
                    Rotation = plankRot,
                    HalfExtents = new Vector3(spanR * 0.48f, 0.25f, spanF * 0.48f)
                });

                // Poligon ici bireysel kalas yuvalari (merdiven boslugunu atlayarak!)
                int rows = System.Math.Max(1, (int)MathF.Floor(spanR / (CanonicalPlankPitchM * 2f)));
                float stepR = spanR / rows;
                int segs = System.Math.Max(1, (int)MathF.Ceiling(spanF / CanonicalPlankLengthM));
                float segLenF = spanF / segs;

                for (int r = 0; r < rows; r++)
                {
                    float pr = minR + (r + 0.5f) * stepR;
                    for (int sg = 0; sg < segs; sg++)
                    {
                        float pf = minF + (sg + 0.5f) * segLenF;
                        Vector2 p2 = graph.CentroidXZ + fAxis * pf + rAxis * pr;
                        if (!graph.ContainsPoint(p2, 0.15f)) continue;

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
                            Position = new Vector3(p2.X, deckY + 0.17f, p2.Y),
                            Rotation = plankRot,
                            LengthM = segLenF,
                            DiameterM = CanonicalPlankWidthM,
                            HalfExtents = new Vector3(stepR * 0.48f, CanonicalPlankThickM * 0.5f, segLenF * 0.5f),
                            IsGrounded = false,
                            IsBuiltLocked = false
                        });
                    }
                }
            }
        }

        private static void EmitRoofStructureAndSheathing(
            HousePlanGraph graph,
            List<PlanElementEmit> outElements,
            List<PlanCoverageZoneSpec> outCoverageZones)
        {
            // 1. Mahya & kirma kirisleri
            for (int i = 0; i < graph.RoofRidgeBeams.Count; i++)
            {
                var rb = graph.RoofRidgeBeams[i];
                Vector3 d = rb.End - rb.Start;
                float len = d.Length();
                if (len < 0.25f) continue;
                Quaternion q = CreateFromToUp(d / len);
                outElements.Add(new PlanElementEmit
                {
                    Kind = PlanElementKind.RidgeOrTieBeam,
                    Stage = PlanBuildStage.Stage4_RaftersAndRoof,
                    StoryIndex = graph.StoryCount,
                    WallBayId = 0,
                    Position = (rb.Start + rb.End) * 0.5f,
                    Rotation = q,
                    LengthM = len,
                    DiameterM = DefaultBeamDiameterM,
                    HalfExtents = new Vector3(DefaultBeamDiameterM * 0.5f, len * 0.5f, DefaultBeamDiameterM * 0.5f),
                    IsGrounded = false,
                    IsBuiltLocked = false
                });
            }

            // 2. Egimli mertekler
            for (int i = 0; i < graph.RoofRafters.Count; i++)
            {
                var rf = graph.RoofRafters[i];
                Vector3 d = rf.RidgePos - rf.EavePos;
                float len = d.Length();
                if (len < 0.25f) continue;
                Quaternion q = CreateFromToUp(d / len);
                outElements.Add(new PlanElementEmit
                {
                    Kind = PlanElementKind.Rafter,
                    Stage = PlanBuildStage.Stage4_RaftersAndRoof,
                    StoryIndex = graph.StoryCount,
                    WallBayId = 0,
                    Position = (rf.EavePos + rf.RidgePos) * 0.5f,
                    Rotation = q,
                    LengthM = len,
                    DiameterM = DefaultRafterDiameterM,
                    HalfExtents = new Vector3(DefaultRafterDiameterM * 0.5f, len * 0.5f, DefaultRafterDiameterM * 0.5f),
                    IsGrounded = false,
                    IsBuiltLocked = false
                });
            }

            // 3. Cati egim yuzeyleri uzerine kalas kapsama bolgeleri & ornek tahta yuvalari
            for (int f = 0; f < graph.RoofFaces.Count; f++)
            {
                var face = graph.RoofFaces[f];
                if (face.IsGableWallFace) continue;

                Vector3 eaveMid = (face.EaveA + face.EaveB) * 0.5f;
                Vector3 ridgeMid = (face.RidgeA + face.RidgeB) * 0.5f;
                Vector3 upSlopeVec = ridgeMid - eaveMid;
                float slopeLen = upSlopeVec.Length();
                if (slopeLen < 0.35f) continue;

                Vector3 eaveDir = Vector3.Normalize(face.EaveB - face.EaveA);
                float eaveLen = Vector3.Distance(face.EaveA, face.EaveB);
                Quaternion qFace = CreateLookRotation(eaveDir, face.SlopeNormal);

                Vector3 faceCenter = (face.EaveA + face.EaveB + face.RidgeA + face.RidgeB) * 0.25f + face.SlopeNormal * 0.14f;
                outCoverageZones.Add(new PlanCoverageZoneSpec
                {
                    Stage = PlanBuildStage.Stage4_RaftersAndRoof,
                    ElementKind = PlanElementKind.RoofSheathing,
                    Center = faceCenter,
                    Rotation = qFace,
                    HalfExtents = new Vector3(slopeLen * 0.48f, 0.25f, eaveLen * 0.48f)
                });

                int rows = System.Math.Max(1, (int)MathF.Ceiling(slopeLen / (CanonicalPlankPitchM * 2f)));
                int segs = System.Math.Max(1, (int)MathF.Ceiling(eaveLen / CanonicalPlankLengthM));
                for (int r = 0; r < rows; r++)
                {
                    float tSlope = (r + 0.5f) / rows;
                    Vector3 rowA = Vector3.Lerp(face.EaveA, face.RidgeA, tSlope);
                    Vector3 rowB = Vector3.Lerp(face.EaveB, face.RidgeB, tSlope);
                    float rowWidth = Vector3.Distance(rowA, rowB);
                    if (rowWidth < 0.35f) continue;
                    int rSegs = System.Math.Max(1, (int)MathF.Ceiling(rowWidth / CanonicalPlankLengthM));
                    float segLen = rowWidth / rSegs;
                    for (int s = 0; s < rSegs; s++)
                    {
                        float tAlong = (s + 0.5f) / rSegs;
                        Vector3 pos = Vector3.Lerp(rowA, rowB, tAlong) + face.SlopeNormal * 0.15f;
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
                            HalfExtents = new Vector3(slopeLen / rows * 0.48f, CanonicalPlankThickM * 0.5f, segLen * 0.5f),
                            IsGrounded = false,
                            IsBuiltLocked = false
                        });
                    }
                }
            }
        }

        private static void ClipSegmentInsidePolygon(
            HousePlanGraph graph,
            Vector2 lineOrigin,
            Vector2 dir,
            float minT,
            float maxT,
            out Vector2 a,
            out Vector2 b)
        {
            const int steps = 20;
            float firstT = float.MaxValue, lastT = float.MinValue;
            for (int i = 0; i <= steps; i++)
            {
                float t = minT + (maxT - minT) * ((float)i / steps);
                Vector2 p = lineOrigin + dir * t;
                if (graph.ContainsPoint(p, 0.05f))
                {
                    if (t < firstT) firstT = t;
                    if (t > lastT) lastT = t;
                }
            }
            if (lastT <= firstT)
            {
                a = lineOrigin;
                b = lineOrigin;
                return;
            }
            a = lineOrigin + dir * firstT;
            b = lineOrigin + dir * lastT;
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
