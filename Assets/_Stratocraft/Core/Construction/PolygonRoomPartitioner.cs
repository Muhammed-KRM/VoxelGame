#nullable enable
using System;
using System.Collections.Generic;
using System.Numerics;

namespace Stratocraft.Core.Construction
{
    /// <summary>
    /// K-4 & İP-4: Cokgen ev plani icine secilen duzene gore (Bos, Merkez Koridor, L-Salon, Atolye+Yasam, Elle)
    /// bolme duvarlari, otomatik oda baglanti kapilari ve katlar arasi merdiven boslugu uretir.
    /// </summary>
    public static class PolygonRoomPartitioner
    {
        public static void Partition(
            HousePlanGraph graph,
            List<PlanRoomCell> outRooms,
            List<PlanInteriorWall> outWalls,
            List<PlanStairwellSpec> outStairs)
        {
            outRooms.Clear();
            outWalls.Clear();
            outStairs.Clear();

            if (graph.Vertices.Count < 3) return;

            // 1. Elle cizilmis / kanat birlesiminden gelen ic duvarlari her zaman koru
            for (int i = 0; i < graph.ManualInteriorWalls.Count; i++)
            {
                var mw = graph.ManualInteriorWalls[i];
                if (mw.StoryIndex < graph.StoryCount)
                {
                    outWalls.Add(mw);
                }
            }

            Vector2 fAxis = new Vector2(MathF.Sin(graph.PrimaryYawRad), MathF.Cos(graph.PrimaryYawRad));
            Vector2 rAxis = new Vector2(fAxis.Y, -fAxis.X);
            ComputeLocalExtents(graph, fAxis, rAxis, out float minF, out float maxF, out float minR, out float maxR);
            float spanF = maxF - minF;
            float spanR = maxR - minR;

            // 2. Cok katli binalar icin her zaman merdiven boslugu uret (oda/duvarlarla cakismayan sag-arka bolge)
            if (graph.StoryCount >= 2)
            {
                Vector2 stairCand = graph.CentroidXZ + fAxis * (maxF * 0.42f) + rAxis * (maxR * 0.42f);
                if (!graph.ContainsPoint(stairCand, 0.85f))
                {
                    stairCand = Vector2.Lerp(graph.CentroidXZ, stairCand, 0.45f);
                }
                for (int s = 1; s < graph.StoryCount; s++)
                {
                    outStairs.Add(new PlanStairwellSpec
                    {
                        Center = stairCand,
                        SizeXZ = new Vector2(1.75f, 2.50f),
                        FromStory = s - 1,
                        YawRad = graph.PrimaryYawRad
                    });
                }
            }

            if (graph.InteriorLayout == InteriorLayoutPreset.EmptyOpenHall ||
                graph.InteriorLayout == InteriorLayoutPreset.ManualInteriorWalls)
            {
                for (int s = 0; s < graph.StoryCount; s++)
                {
                    outRooms.Add(new PlanRoomCell
                    {
                        RoleName = s == 0 ? "Ana Salon" : $"Üst Kat Holü ({s + 1}. Kat)",
                        Center = graph.CentroidXZ,
                        ApproxSizeXZ = new Vector2(spanR, spanF),
                        StoryIndex = s
                    });
                }
                return;
            }

            // Cok dar (< 4.8m) yapılarda odalari sikistirmamak icin tek salon kalir
            if (spanF < 4.8f && spanR < 4.8f)
            {
                outRooms.Add(new PlanRoomCell
                {
                    RoleName = "Tek Oda Salon",
                    Center = graph.CentroidXZ,
                    ApproxSizeXZ = new Vector2(spanR, spanF),
                    StoryIndex = 0
                });
                return;
            }

            for (int s = 0; s < graph.StoryCount; s++)
            {
                switch (graph.InteriorLayout)
                {
                    case InteriorLayoutPreset.CenterCorridorRooms:
                    {
                        // Ana eksen boyunca iki yanda oda + ortada 1.7m koridor
                        float corHalf = 0.85f;
                        if (spanR >= 5.6f)
                        {
                            EmitClippedPartitionWall(graph, fAxis, minF, maxF, rAxis, -corHalf, s, hasDoor: true, outWalls);
                            EmitClippedPartitionWall(graph, fAxis, minF, maxF, rAxis, +corHalf, s, hasDoor: true, outWalls);
                            if (spanF >= 6.4f)
                            {
                                float midF = (minF + maxF) * 0.5f;
                                EmitClippedPartitionWall(graph, rAxis, minR, -corHalf, fAxis, midF, s, hasDoor: false, outWalls);
                                EmitClippedPartitionWall(graph, rAxis, corHalf, maxR, fAxis, midF, s, hasDoor: false, outWalls);
                            }
                            outRooms.Add(new PlanRoomCell { RoleName = "Merkez Koridor", Center = graph.CentroidXZ, ApproxSizeXZ = new Vector2(1.7f, spanF), StoryIndex = s });
                            outRooms.Add(new PlanRoomCell { RoleName = "Sol Oda", Center = graph.CentroidXZ - rAxis * (spanR * 0.30f), ApproxSizeXZ = new Vector2(spanR * 0.35f, spanF * 0.5f), StoryIndex = s });
                            outRooms.Add(new PlanRoomCell { RoleName = "Sağ Oda", Center = graph.CentroidXZ + rAxis * (spanR * 0.30f), ApproxSizeXZ = new Vector2(spanR * 0.35f, spanF * 0.5f), StoryIndex = s });
                        }
                        else
                        {
                            float splitF = (minF + maxF) * 0.5f;
                            EmitClippedPartitionWall(graph, rAxis, minR, maxR, fAxis, splitF, s, hasDoor: true, outWalls);
                            outRooms.Add(new PlanRoomCell { RoleName = "Ön Hol", Center = graph.CentroidXZ - fAxis * (spanF * 0.25f), ApproxSizeXZ = new Vector2(spanR, spanF * 0.5f), StoryIndex = s });
                            outRooms.Add(new PlanRoomCell { RoleName = "Arka Oda", Center = graph.CentroidXZ + fAxis * (spanF * 0.25f), ApproxSizeXZ = new Vector2(spanR, spanF * 0.5f), StoryIndex = s });
                        }
                        break;
                    }
                    case InteriorLayoutPreset.LHallAndBedrooms:
                    {
                        float cutF = minF + spanF * 0.55f;
                        EmitClippedPartitionWall(graph, rAxis, minR, maxR, fAxis, cutF, s, hasDoor: true, outWalls);
                        if (spanR >= 5.2f)
                        {
                            float midR = (minR + maxR) * 0.5f;
                            EmitClippedPartitionWall(graph, fAxis, cutF, maxF, rAxis, midR, s, hasDoor: true, outWalls);
                        }
                        outRooms.Add(new PlanRoomCell { RoleName = s == 0 ? "L-Oturma Salonu" : "Üst Salon", Center = graph.CentroidXZ - fAxis * (spanF * 0.20f), ApproxSizeXZ = new Vector2(spanR, spanF * 0.55f), StoryIndex = s });
                        outRooms.Add(new PlanRoomCell { RoleName = "Yatak Odası", Center = graph.CentroidXZ + fAxis * (spanF * 0.28f) - rAxis * (spanR * 0.22f), ApproxSizeXZ = new Vector2(spanR * 0.5f, spanF * 0.45f), StoryIndex = s });
                        outRooms.Add(new PlanRoomCell { RoleName = "Kiler / Çalışma", Center = graph.CentroidXZ + fAxis * (spanF * 0.28f) + rAxis * (spanR * 0.22f), ApproxSizeXZ = new Vector2(spanR * 0.5f, spanF * 0.45f), StoryIndex = s });
                        break;
                    }
                    case InteriorLayoutPreset.WorkshopAndLiving:
                    {
                        float cutF = minF + spanF * 0.48f;
                        EmitClippedPartitionWall(graph, rAxis, minR, maxR, fAxis, cutF, s, hasDoor: true, outWalls);
                        outRooms.Add(new PlanRoomCell
                        {
                            RoleName = s == 0 ? "Atölye & Depo" : "Yatak Odası",
                            Center = graph.CentroidXZ - fAxis * (spanF * 0.22f),
                            ApproxSizeXZ = new Vector2(spanR, spanF * 0.48f),
                            StoryIndex = s
                        });
                        outRooms.Add(new PlanRoomCell
                        {
                            RoleName = s == 0 ? "Şömineli Yaşam Alanı" : "Üst Oda",
                            Center = graph.CentroidXZ + fAxis * (spanF * 0.24f),
                            ApproxSizeXZ = new Vector2(spanR, spanF * 0.52f),
                            StoryIndex = s
                        });
                        break;
                    }
                }
            }
        }

        private static void ComputeLocalExtents(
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
                Vector2 d = graph.Vertices[i].Position - graph.CentroidXZ;
                float pf = Vector2.Dot(d, fAxis);
                float pr = Vector2.Dot(d, rAxis);
                if (pf < minF) minF = pf;
                if (pf > maxF) maxF = pf;
                if (pr < minR) minR = pr;
                if (pr > maxR) maxR = pr;
            }
        }

        private static void EmitClippedPartitionWall(
            HousePlanGraph graph,
            Vector2 lineDir,
            float startProj,
            float endProj,
            Vector2 perpAxis,
            float perpOffset,
            int storyIndex,
            bool hasDoor,
            List<PlanInteriorWall> outWalls)
        {
            // Poligon sinirina kesismeyi ornekle (genel konveks/konkav poligon destegi!)
            Vector2 origin = graph.CentroidXZ + perpAxis * perpOffset;
            const int steps = 28;
            float firstInsideT = float.MaxValue;
            float lastInsideT = float.MinValue;

            for (int i = 0; i <= steps; i++)
            {
                float t = startProj + (endProj - startProj) * ((float)i / steps);
                Vector2 p = origin + lineDir * t;
                if (graph.ContainsPoint(p, 0.12f))
                {
                    if (t < firstInsideT) firstInsideT = t;
                    if (t > lastInsideT) lastInsideT = t;
                }
            }

            if (lastInsideT - firstInsideT < 1.8f) return;
            Vector2 pA = origin + lineDir * firstInsideT;
            Vector2 pB = origin + lineDir * lastInsideT;
            outWalls.Add(new PlanInteriorWall
            {
                Start = pA,
                End = pB,
                StoryIndex = storyIndex,
                HasDoor = hasDoor,
                DoorWidthM = 1.65f
            });
        }
    }
}
