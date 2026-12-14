#nullable enable
using System;
using System.Collections.Generic;
using System.Numerics;

namespace Stratocraft.Core.Construction
{
    public struct PlanRoofFace
    {
        public Vector3 EaveA;
        public Vector3 EaveB;
        public Vector3 RidgeA;
        public Vector3 RidgeB;
        public Vector3 SlopeNormal;
        public float PitchDeg;
        public bool IsGableWallFace;
    }

    public struct PlanRoofRidgeBeam
    {
        public Vector3 Start;
        public Vector3 End;
    }

    public struct PlanRafterSpec
    {
        public Vector3 EavePos;
        public Vector3 RidgePos;
    }

    public struct PlanGablePostSpec
    {
        public Vector2 PositionXZ;
        public float BaseY;
        public float TopY;
    }

    /// <summary>
    /// 4/5/6/Uzatilmis-6/8-gen ve L-tipi cokgen ayak izleri icin 2D Straight Skeleton / Gable / Hip / Shed cati cozucu.
    /// Dis cevre disindaki oda ortasina asla dikey mahya diregi koymaz.
    /// </summary>
    public static class StraightSkeletonRoofSolver
    {
        public const float DefaultRafterBaySpanM = 1.80f;

        public static void Solve(
            HousePlanGraph graph,
            float eaveY,
            List<PlanRoofFace> outFaces,
            List<PlanRoofRidgeBeam> outRidges,
            List<PlanRafterSpec> outRafters,
            List<PlanGablePostSpec> outGablePosts)
        {
            outFaces.Clear();
            outRidges.Clear();
            outRafters.Clear();
            outGablePosts.Clear();

            int n = graph.Vertices.Count;
            if (n < 3) return;

            float pitchRad = HousePlanGraph.Clamp(graph.RoofPitchDeg, 12f, 52f) * (MathF.PI / 180f);
            float tanPitch = MathF.Tan(pitchRad);

            if (graph.RoofStyle == RoofStylePreset.FlatTerrace)
            {
                // Duz teras: egim yok, yalnizca cevre yatay kirisleri + teras kaplamasi
                return;
            }

            // Cokgen eksenleri: PrimaryYawRad uzerinden uzunluk/genislik hizalama
            Vector2 fAxis = new Vector2(MathF.Sin(graph.PrimaryYawRad), MathF.Cos(graph.PrimaryYawRad));
            Vector2 rAxis = new Vector2(fAxis.Y, -fAxis.X);

            float minF = float.MaxValue, maxF = float.MinValue;
            float minR = float.MaxValue, maxR = float.MinValue;
            for (int i = 0; i < n; i++)
            {
                Vector2 d = graph.Vertices[i].Position - graph.CentroidXZ;
                float pf = Vector2.Dot(d, fAxis);
                float pr = Vector2.Dot(d, rAxis);
                if (pf < minF) minF = pf;
                if (pf > maxF) maxF = pf;
                if (pr < minR) minR = pr;
                if (pr > maxR) maxR = pr;
            }

            float spanF = MathF.Max(2.6f, maxF - minF);
            float spanR = MathF.Max(2.6f, maxR - minR);
            float ridgeRise = HousePlanGraph.Clamp((spanR * 0.5f) * tanPitch, 0.95f, 3.10f);

            if (graph.RoofStyle == RoofStylePreset.Shed)
            {
                SolveShedRoof(graph, eaveY, fAxis, rAxis, minF, maxF, minR, maxR, ridgeRise, outFaces, outRafters, outGablePosts);
                return;
            }

            if (graph.RoofStyle == RoofStylePreset.Gable && (n == 4 || graph.Preset == FootprintPreset.ElongatedHexagon6))
            {
                SolveGableRoof(graph, eaveY, fAxis, rAxis, minF, maxF, minR, maxR, ridgeRise, outFaces, outRidges, outRafters, outGablePosts);
                return;
            }

            // Hip veya genel cokgen (Pentagon5, Hexagon6, Octagon8, LShape, FreePolygon): 2D Straight Skeleton!
            SolvePolygonStraightSkeletonHip(graph, eaveY, tanPitch, ridgeRise, outFaces, outRidges, outRafters);
        }

        private static void SolveGableRoof(
            HousePlanGraph graph,
            float eaveY,
            Vector2 fAxis,
            Vector2 rAxis,
            float minF,
            float maxF,
            float minR,
            float maxR,
            float ridgeRise,
            List<PlanRoofFace> outFaces,
            List<PlanRoofRidgeBeam> outRidges,
            List<PlanRafterSpec> outRafters,
            List<PlanGablePostSpec> outGablePosts)
        {
            Vector2 center = graph.CentroidXZ;
            float midR = (minR + maxR) * 0.5f;
            float ridgeLenShrink = graph.Preset == FootprintPreset.ElongatedHexagon6 ? (maxF - minF) * 0.18f : 0f;
            float ridgeMinF = minF + ridgeLenShrink;
            float ridgeMaxF = maxF - ridgeLenShrink;

            Vector2 ridgeA2 = center + fAxis * ridgeMinF + rAxis * midR;
            Vector2 ridgeB2 = center + fAxis * ridgeMaxF + rAxis * midR;
            Vector3 ridgeA3 = new Vector3(ridgeA2.X, eaveY + ridgeRise, ridgeA2.Y);
            Vector3 ridgeB3 = new Vector3(ridgeB2.X, eaveY + ridgeRise, ridgeB2.Y);

            outRidges.Add(new PlanRoofRidgeBeam { Start = ridgeA3, End = ridgeB3 });

            // Sadece DIS kalkan duvarinin orta noktasina mahya dikmesi konur (ic odaya ASLA konmaz!)
            outGablePosts.Add(new PlanGablePostSpec { PositionXZ = ridgeA2, BaseY = eaveY, TopY = ridgeA3.Y });
            outGablePosts.Add(new PlanGablePostSpec { PositionXZ = ridgeB2, BaseY = eaveY, TopY = ridgeB3.Y });

            int n = graph.Vertices.Count;
            for (int i = 0; i < n; i++)
            {
                Vector2 a2 = graph.Vertices[i].Position;
                Vector2 b2 = graph.Vertices[(i + 1) % n].Position;
                Vector2 eDir = b2 - a2;
                float eLen = eDir.Length();
                if (eLen < 0.25f) continue;

                Vector3 eaveA = new Vector3(a2.X, eaveY, a2.Y);
                Vector3 eaveB = new Vector3(b2.X, eaveY, b2.Y);

                // Bu kenar kalkan kenari mi yoksa sacak egim kenari mi?
                Vector2 normDir = eDir / eLen;
                float alignWithF = MathF.Abs(Vector2.Dot(normDir, fAxis));
                bool isUserGable = i < graph.ExteriorEdges.Count && graph.ExteriorEdges[i].IsGableEnd;

                if (alignWithF < 0.45f || isUserGable)
                {
                    // Kalkan ucu ucgeni (yalnizca mertekler uclara iner)
                    Vector2 mid2 = (a2 + b2) * 0.5f;
                    Vector3 apex = Vector2.Distance(mid2, ridgeA2) <= Vector2.Distance(mid2, ridgeB2) ? ridgeA3 : ridgeB3;
                    outFaces.Add(new PlanRoofFace
                    {
                        EaveA = eaveA,
                        EaveB = eaveB,
                        RidgeA = apex,
                        RidgeB = apex,
                        SlopeNormal = Vector3.UnitY,
                        PitchDeg = graph.RoofPitchDeg,
                        IsGableWallFace = true
                    });
                    continue;
                }

                // Sacak kenari -> mahyaya cikis yamaci
                float ta = HousePlanGraph.Clamp((Vector2.Dot(a2 - center, fAxis) - ridgeMinF) / MathF.Max(0.2f, ridgeMaxF - ridgeMinF), 0f, 1f);
                float tb = HousePlanGraph.Clamp((Vector2.Dot(b2 - center, fAxis) - ridgeMinF) / MathF.Max(0.2f, ridgeMaxF - ridgeMinF), 0f, 1f);
                Vector3 rA = Vector3.Lerp(ridgeA3, ridgeB3, ta);
                Vector3 rB = Vector3.Lerp(ridgeA3, ridgeB3, tb);

                Vector3 nrm = Vector3.Normalize(Vector3.Cross(eaveB - eaveA, rA - eaveA));
                if (nrm.Y < 0f) nrm = -nrm;

                outFaces.Add(new PlanRoofFace
                {
                    EaveA = eaveA,
                    EaveB = eaveB,
                    RidgeA = rA,
                    RidgeB = rB,
                    SlopeNormal = nrm,
                    PitchDeg = graph.RoofPitchDeg,
                    IsGableWallFace = false
                });

                int rafters = System.Math.Max(2, (int)MathF.Ceiling(eLen / DefaultRafterBaySpanM) + 1);
                for (int r = 0; r < rafters; r++)
                {
                    float t = (float)r / (rafters - 1);
                    outRafters.Add(new PlanRafterSpec
                    {
                        EavePos = Vector3.Lerp(eaveA, eaveB, t),
                        RidgePos = Vector3.Lerp(rA, rB, t)
                    });
                }
            }
        }

        private static void SolveShedRoof(
            HousePlanGraph graph,
            float eaveY,
            Vector2 fAxis,
            Vector2 rAxis,
            float minF,
            float maxF,
            float minR,
            float maxR,
            float ridgeRise,
            List<PlanRoofFace> outFaces,
            List<PlanRafterSpec> outRafters,
            List<PlanGablePostSpec> outGablePosts)
        {
            Vector2 center = graph.CentroidXZ;
            float spanR = MathF.Max(1.0f, maxR - minR);

            Vector2 lowA2 = center + fAxis * minF + rAxis * minR;
            Vector2 lowB2 = center + fAxis * maxF + rAxis * minR;
            Vector2 highA2 = center + fAxis * minF + rAxis * maxR;
            Vector2 highB2 = center + fAxis * maxF + rAxis * maxR;

            Vector3 eA = new Vector3(lowA2.X, eaveY, lowA2.Y);
            Vector3 eB = new Vector3(lowB2.X, eaveY, lowB2.Y);
            Vector3 rA = new Vector3(highA2.X, eaveY + ridgeRise, highA2.Y);
            Vector3 rB = new Vector3(highB2.X, eaveY + ridgeRise, highB2.Y);
            Vector3 nrm = Vector3.Normalize(Vector3.Cross(eB - eA, rA - eA));
            if (nrm.Y < 0f) nrm = -nrm;

            outFaces.Add(new PlanRoofFace
            {
                EaveA = eA,
                EaveB = eB,
                RidgeA = rA,
                RidgeB = rB,
                SlopeNormal = nrm,
                PitchDeg = graph.RoofPitchDeg,
                IsGableWallFace = false
            });

            int n = graph.Vertices.Count;
            for (int i = 0; i < n; i++)
            {
                Vector2 p = graph.Vertices[i].Position;
                float pr = Vector2.Dot(p - center, rAxis);
                float hFrac = HousePlanGraph.Clamp((pr - minR) / spanR, 0f, 1f);
                if (hFrac > 0.15f)
                {
                    outGablePosts.Add(new PlanGablePostSpec
                    {
                        PositionXZ = p,
                        BaseY = eaveY,
                        TopY = eaveY + hFrac * ridgeRise
                    });
                }
            }

            float lenF = Vector2.Distance(lowA2, lowB2);
            int rafters = System.Math.Max(2, (int)MathF.Ceiling(lenF / DefaultRafterBaySpanM) + 1);
            for (int r = 0; r < rafters; r++)
            {
                float t = (float)r / (rafters - 1);
                outRafters.Add(new PlanRafterSpec
                {
                    EavePos = Vector3.Lerp(eA, eB, t),
                    RidgePos = Vector3.Lerp(rA, rB, t)
                });
            }
        }

        private static void SolvePolygonStraightSkeletonHip(
            HousePlanGraph graph,
            float eaveY,
            float tanPitch,
            float maxRidgeRise,
            List<PlanRoofFace> outFaces,
            List<PlanRoofRidgeBeam> outRidges,
            List<PlanRafterSpec> outRafters)
        {
            int n = graph.Vertices.Count;
            if (n < 3) return;

            // Adim 1: Her kosenin ic aciortayi yonunde ice oteleme + min inradius hesabi
            var inwardEdges = new Vector2[n];
            var innerVerts = new Vector2[n];
            float minOffsetAllowed = float.MaxValue;

            for (int i = 0; i < n; i++)
            {
                Vector2 a = graph.Vertices[i].Position;
                Vector2 b = graph.Vertices[(i + 1) % n].Position;
                Vector2 d = b - a;
                float l = d.Length();
                inwardEdges[i] = l > 1e-4f ? new Vector2(-d.Y / l, d.X / l) : new Vector2(0f, 1f);
                float distToCent = MathF.Max(0.8f, Vector2.Dot(graph.CentroidXZ - a, inwardEdges[i]));
                if (distToCent < minOffsetAllowed) minOffsetAllowed = distToCent;
            }

            float ridgeOffset = MathF.Min(minOffsetAllowed * 0.72f, maxRidgeRise / MathF.Max(0.15f, tanPitch));
            float ridgeY = eaveY + MathF.Min(maxRidgeRise, ridgeOffset * tanPitch);

            // Adim 2: Kose bisektor otelemesi + merkez omurgaya indirgeme (Straight Skeleton yakinsama omurgasi)
            for (int i = 0; i < n; i++)
            {
                int prev = (i - 1 + n) % n;
                Vector2 n1 = inwardEdges[prev];
                Vector2 n2 = inwardEdges[i];
                Vector2 bisector = n1 + n2;
                float bLen = bisector.Length();
                Vector2 vPos = graph.Vertices[i].Position;

                if (bLen > 0.15f)
                {
                    bisector /= bLen;
                    float cosHalf = HousePlanGraph.Clamp(Vector2.Dot(bisector, n2), 0.35f, 1.0f);
                    float moveDist = MathF.Min(ridgeOffset / cosHalf, Vector2.Distance(vPos, graph.CentroidXZ) * 0.85f);
                    innerVerts[i] = vPos + bisector * moveDist;
                }
                else
                {
                    innerVerts[i] = Vector2.Lerp(vPos, graph.CentroidXZ, 0.7f);
                }
            }

            // Uzatilmis veya dikdortgen-benzeri cokgenlerde ice cokup kesisen uclari omurga cizgisine cek
            Vector2 fAxis = new Vector2(MathF.Sin(graph.PrimaryYawRad), MathF.Cos(graph.PrimaryYawRad));
            float fSpan = 0f;
            float rSpan = 0f;
            Vector2 rAxis = new Vector2(fAxis.Y, -fAxis.X);
            for (int i = 0; i < n; i++)
            {
                Vector2 dv = innerVerts[i] - graph.CentroidXZ;
                fSpan = MathF.Max(fSpan, MathF.Abs(Vector2.Dot(dv, fAxis)));
                rSpan = MathF.Max(rSpan, MathF.Abs(Vector2.Dot(dv, rAxis)));
            }

            bool collapseToSingleSpine = (fSpan > rSpan * 1.15f && n <= 6);
            if (collapseToSingleSpine)
            {
                float halfRidge = MathF.Max(0.4f, fSpan * 0.78f);
                for (int i = 0; i < n; i++)
                {
                    float pf = HousePlanGraph.Clamp(Vector2.Dot(innerVerts[i] - graph.CentroidXZ, fAxis), -halfRidge, halfRidge);
                    innerVerts[i] = graph.CentroidXZ + fAxis * pf;
                }
            }

            // Adim 3: Yuzeyleri, omurga kirislerini ve kirma/normal mertekleri uret
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                Vector2 eA2 = graph.Vertices[i].Position;
                Vector2 eB2 = graph.Vertices[j].Position;
                Vector2 rA2 = innerVerts[i];
                Vector2 rB2 = innerVerts[j];

                Vector3 eA = new Vector3(eA2.X, eaveY, eA2.Y);
                Vector3 eB = new Vector3(eB2.X, eaveY, eB2.Y);
                Vector3 rA = new Vector3(rA2.X, ridgeY, rA2.Y);
                Vector3 rB = new Vector3(rB2.X, ridgeY, rB2.Y);

                Vector3 cross = Vector3.Cross(eB - eA, rA - eA);
                Vector3 nrm = cross.LengthSquared() > 1e-5f ? Vector3.Normalize(cross) : Vector3.UnitY;
                if (nrm.Y < 0f) nrm = -nrm;

                outFaces.Add(new PlanRoofFace
                {
                    EaveA = eA,
                    EaveB = eB,
                    RidgeA = rA,
                    RidgeB = rB,
                    SlopeNormal = nrm,
                    PitchDeg = graph.RoofPitchDeg,
                    IsGableWallFace = false
                });

                // Kose kirma mertegi (Hip rafter)
                outRafters.Add(new PlanRafterSpec { EavePos = eA, RidgePos = rA });

                // Ara mertekler
                float edgeLen = Vector2.Distance(eA2, eB2);
                int innerSteps = System.Math.Max(1, (int)MathF.Ceiling(edgeLen / DefaultRafterBaySpanM));
                for (int s = 1; s < innerSteps; s++)
                {
                    float t = (float)s / innerSteps;
                    outRafters.Add(new PlanRafterSpec
                    {
                        EavePos = Vector3.Lerp(eA, eB, t),
                        RidgePos = Vector3.Lerp(rA, rB, t)
                    });
                }

                // Ust omurga/mahya kirisi
                if (Vector2.Distance(rA2, rB2) >= 0.35f)
                {
                    outRidges.Add(new PlanRoofRidgeBeam { Start = rA, End = rB });
                }
            }
        }
    }
}
