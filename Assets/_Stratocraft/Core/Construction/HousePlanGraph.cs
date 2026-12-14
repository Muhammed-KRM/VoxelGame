#nullable enable
using System;
using System.Collections.Generic;
using System.Numerics;

namespace Stratocraft.Core.Construction
{
    public enum FootprintPreset : byte
    {
        Rectangle4 = 0,
        Pentagon5 = 1,
        Hexagon6 = 2,
        ElongatedHexagon6 = 3,
        Octagon8 = 4,
        LShape = 5,
        FreePolygon = 6
    }

    public enum RoofStylePreset : byte
    {
        Gable = 0,
        Hip = 1,
        Shed = 2,
        FlatTerrace = 3
    }

    public enum InteriorLayoutPreset : byte
    {
        EmptyOpenHall = 0,
        CenterCorridorRooms = 1,
        LHallAndBedrooms = 2,
        WorkshopAndLiving = 3,
        ManualInteriorWalls = 4
    }

    public enum BuildingSchoolPlanKind : byte
    {
        LogPostAndFill = 0,
        LogCabinNotched = 1,
        StoneMasonry = 2,
        ReinforcedConcrete = 3
    }

    public enum PlanBuildStage : byte
    {
        Stage1_Posts = 1,
        Stage2_Walls = 2,
        Stage3_BeamsAndFloor = 3,
        Stage4_RaftersAndRoof = 4
    }

    public struct PlanVertex2D
    {
        public Vector2 Position;
        public bool IsLocked;

        public PlanVertex2D(Vector2 position, bool isLocked = false)
        {
            Position = position;
            IsLocked = isLocked;
        }
    }

    public struct PlanWallEdge
    {
        public int VertexA;
        public int VertexB;
        public bool IsExterior;
        public bool IsBuiltLocked;
        public bool HasDoor;
        public float DoorWidthM;
        public int WindowCount;
        public bool IsGableEnd;
    }

    public struct PlanInteriorWall
    {
        public Vector2 Start;
        public Vector2 End;
        public int StoryIndex;
        public bool HasDoor;
        public float DoorWidthM;
    }

    public struct PlanStairwellSpec
    {
        public Vector2 Center;
        public Vector2 SizeXZ;
        public int FromStory;
        public float YawRad;
    }

    public struct PlanColumnSpec
    {
        public Vector2 PositionXZ;
        public float BaseY;
        public float TopY;
        public bool IsExteriorPerimeter;
    }

    public struct PlanRoomCell
    {
        public string RoleName;
        public Vector2 Center;
        public Vector2 ApproxSizeXZ;
        public int StoryIndex;
    }

    public struct BuiltWallSegment
    {
        public Vector2 A;
        public Vector2 B;
        public float BaseY;
        public float TopY;

        public BuiltWallSegment(Vector2 a, Vector2 b, float baseY, float topY)
        {
            A = a;
            B = b;
            BaseY = baseY;
            TopY = topY;
        }
    }

    /// <summary>
    /// Tek kaynakli saf C# parametrik ev plan grafi (.NET Standard 2.1 + .NET 10 ortak).
    /// Cokgen ayak izi, canli kose/duvar surukleme, katmanli oda bolucu, cati cozucu ve iki plan birlestirme icerir.
    /// </summary>
    public sealed class HousePlanGraph
    {
        public const float DefaultStoryHeightM = 2.95f;
        public const float DefaultMaxBaySpanM = 3.20f;
        public const float InteriorColumnTriggerSpanM = 4.20f;
        public const float MinEdgeLengthM = 1.60f;
        public const float MinPolygonExtentM = 2.60f;

        public FootprintPreset Preset { get; private set; } = FootprintPreset.Rectangle4;
        public RoofStylePreset RoofStyle { get; private set; } = RoofStylePreset.Gable;
        public InteriorLayoutPreset InteriorLayout { get; private set; } = InteriorLayoutPreset.EmptyOpenHall;
        public BuildingSchoolPlanKind School { get; set; } = BuildingSchoolPlanKind.LogPostAndFill;

        public bool IsFreePolygonMode { get; set; }
        public bool IsPolygonClosed { get; private set; }

        public float BaseGroundY { get; private set; }
        public float StoryHeightM { get; private set; } = DefaultStoryHeightM;
        public int StoryCount { get; private set; } = 1;
        public float RoofPitchDeg { get; private set; } = 30f;
        public bool IncludeFireplaceHint { get; set; } = true;
        public Vector2 FireplacePosXZ { get; private set; }

        public readonly List<PlanVertex2D> Vertices = new(16);
        public readonly List<PlanWallEdge> ExteriorEdges = new(16);
        public readonly List<PlanInteriorWall> InteriorWalls = new(16);
        public readonly List<PlanInteriorWall> ManualInteriorWalls = new(8);
        public readonly List<PlanStairwellSpec> Stairwells = new(4);
        public readonly List<PlanColumnSpec> Columns = new(32);
        public readonly List<PlanRoomCell> Rooms = new(16);

        public readonly List<PlanRoofFace> RoofFaces = new(16);
        public readonly List<PlanRoofRidgeBeam> RoofRidgeBeams = new(8);
        public readonly List<PlanRafterSpec> RoofRafters = new(32);
        public readonly List<PlanGablePostSpec> RoofGablePosts = new(16);

        public Vector2 BoundsMinXZ { get; private set; }
        public Vector2 BoundsMaxXZ { get; private set; }
        public Vector2 CentroidXZ { get; private set; }
        public float PrimaryYawRad { get; private set; }

        public static float Clamp(float v, float min, float max) => v < min ? min : (v > max ? max : v);

        public void Clear()
        {
            Vertices.Clear();
            ExteriorEdges.Clear();
            InteriorWalls.Clear();
            ManualInteriorWalls.Clear();
            Stairwells.Clear();
            Columns.Clear();
            Rooms.Clear();
            RoofFaces.Clear();
            RoofRidgeBeams.Clear();
            RoofRafters.Clear();
            RoofGablePosts.Clear();
            IsPolygonClosed = false;
            BoundsMinXZ = Vector2.Zero;
            BoundsMaxXZ = Vector2.Zero;
            CentroidXZ = Vector2.Zero;
        }

        public void StartFreePolygon(
            Vector2 firstVertexXZ,
            float baseGroundY = 0f,
            int storyCount = 1,
            RoofStylePreset roofStyle = RoofStylePreset.Gable)
        {
            Clear();
            Preset = FootprintPreset.FreePolygon;
            IsFreePolygonMode = true;
            IsPolygonClosed = false;
            BaseGroundY = baseGroundY;
            StoryCount = storyCount < 1 ? 1 : (storyCount > 4 ? 4 : storyCount);
            RoofStyle = roofStyle;
            PrimaryYawRad = 0f;
            AddVertex(firstVertexXZ);
            RebuildOpenPolygonLayout();
        }

        public bool TryAppendFreeVertex(Vector2 pointXZ, float closeSnapRadiusM, out bool closedLoop)
        {
            closedLoop = false;
            if (IsPolygonClosed) return false;

            if (Vertices.Count == 0)
            {
                Preset = FootprintPreset.FreePolygon;
                IsFreePolygonMode = true;
                AddVertex(pointXZ);
                RebuildOpenPolygonLayout();
                return true;
            }

            float snapR = MathF.Max(0.15f, closeSnapRadiusM);
            if (Vertices.Count >= 3 && Vector2.Distance(pointXZ, Vertices[0].Position) <= snapR)
            {
                if (Vector2.Distance(Vertices[Vertices.Count - 1].Position, Vertices[0].Position) < 0.40f)
                {
                    return false;
                }
                IsPolygonClosed = true;
                closedLoop = true;
                BuildDefaultExteriorEdges();
                RebuildDerivedLayout();
                return true;
            }

            Vector2 lastPos = Vertices[Vertices.Count - 1].Position;
            if (Vector2.Distance(pointXZ, lastPos) < 0.80f)
            {
                return false;
            }

            int prevIdx = Vertices.Count - 1;
            int newIdx = Vertices.Count;
            AddVertex(pointXZ);
            float segLen = Vector2.Distance(lastPos, pointXZ);
            bool isFirstEdge = ExteriorEdges.Count == 0;
            ExteriorEdges.Add(new PlanWallEdge
            {
                VertexA = prevIdx,
                VertexB = newIdx,
                IsExterior = true,
                IsBuiltLocked = false,
                HasDoor = isFirstEdge,
                DoorWidthM = 1.95f,
                WindowCount = (!isFirstEdge && segLen >= 3.0f) ? (segLen >= 7.5f ? 2 : 1) : 0,
                IsGableEnd = false
            });
            RebuildOpenPolygonLayout();
            return true;
        }

        public bool TryUndoLastFreeVertex()
        {
            if (Vertices.Count == 0) return false;

            if (IsPolygonClosed && IsFreePolygonMode)
            {
                IsPolygonClosed = false;
                int lastIdx = Vertices.Count - 1;
                int closingEdgeIdx = -1;
                for (int i = ExteriorEdges.Count - 1; i >= 0; i--)
                {
                    var e = ExteriorEdges[i];
                    if ((e.VertexA == lastIdx && e.VertexB == 0) || (e.VertexA == 0 && e.VertexB == lastIdx))
                    {
                        closingEdgeIdx = i;
                        break;
                    }
                }
                if (closingEdgeIdx >= 0)
                {
                    ExteriorEdges.RemoveAt(closingEdgeIdx);
                }
                else if (ExteriorEdges.Count > 0)
                {
                    ExteriorEdges.RemoveAt(ExteriorEdges.Count - 1);
                }
                RebuildOpenPolygonLayout();
                return true;
            }

            int removedIdx = Vertices.Count - 1;
            Vertices.RemoveAt(removedIdx);
            for (int i = ExteriorEdges.Count - 1; i >= 0; i--)
            {
                if (ExteriorEdges[i].VertexA == removedIdx || ExteriorEdges[i].VertexB == removedIdx)
                {
                    ExteriorEdges.RemoveAt(i);
                }
            }
            IsPolygonClosed = false;

            if (Vertices.Count == 0)
            {
                bool keepFree = IsFreePolygonMode;
                Clear();
                IsFreePolygonMode = keepFree;
            }
            else
            {
                RebuildOpenPolygonLayout();
            }
            return true;
        }

        public bool TryConnectVertices(int vertexA, int vertexB)
        {
            if (vertexA < 0 || vertexA >= Vertices.Count || vertexB < 0 || vertexB >= Vertices.Count || vertexA == vertexB)
            {
                return false;
            }

            Vector2 posA = Vertices[vertexA].Position;
            Vector2 posB = Vertices[vertexB].Position;
            float len = Vector2.Distance(posA, posB);
            if (len < 0.40f) return false;

            for (int i = 0; i < ExteriorEdges.Count; i++)
            {
                var e = ExteriorEdges[i];
                if ((e.VertexA == vertexA && e.VertexB == vertexB) ||
                    (e.VertexA == vertexB && e.VertexB == vertexA))
                {
                    return false;
                }
            }

            for (int i = 0; i < ManualInteriorWalls.Count; i++)
            {
                var mw = ManualInteriorWalls[i];
                if (mw.StoryIndex != 0) continue;
                bool sameDir = Vector2.Distance(mw.Start, posA) < 0.15f && Vector2.Distance(mw.End, posB) < 0.15f;
                bool revDir = Vector2.Distance(mw.Start, posB) < 0.15f && Vector2.Distance(mw.End, posA) < 0.15f;
                if (sameDir || revDir) return false;
            }

            if (!IsPolygonClosed)
            {
                bool isFirstEdge = ExteriorEdges.Count == 0;
                ExteriorEdges.Add(new PlanWallEdge
                {
                    VertexA = vertexA,
                    VertexB = vertexB,
                    IsExterior = true,
                    IsBuiltLocked = false,
                    HasDoor = isFirstEdge,
                    DoorWidthM = 1.95f,
                    WindowCount = (!isFirstEdge && len >= 3.0f) ? (len >= 7.5f ? 2 : 1) : 0,
                    IsGableEnd = false
                });

                if (Vertices.Count >= 3 && FormsSingleClosedLoop())
                {
                    IsPolygonClosed = true;
                    RebuildDerivedLayout();
                }
                else
                {
                    RebuildOpenPolygonLayout();
                }
                return true;
            }

            // Kapali poligonda iki koseyi baglamak ic bolme duvari ekler
            for (int s = 0; s < StoryCount; s++)
            {
                ManualInteriorWalls.Add(new PlanInteriorWall
                {
                    Start = posA,
                    End = posB,
                    StoryIndex = s,
                    HasDoor = s == 0 && len >= 2.0f,
                    DoorWidthM = 1.65f
                });
            }
            RebuildDerivedLayout();
            return true;
        }

        public bool TryDeleteWallEdge(int edgeIndex)
        {
            if (edgeIndex < 0) return false;

            if (edgeIndex < ExteriorEdges.Count)
            {
                if (ExteriorEdges[edgeIndex].IsBuiltLocked) return false;
                ExteriorEdges.RemoveAt(edgeIndex);
                IsPolygonClosed = false;
                RebuildOpenPolygonLayout();
                return true;
            }

            int interiorIdx = edgeIndex - ExteriorEdges.Count;
            if (interiorIdx < ManualInteriorWalls.Count)
            {
                ManualInteriorWalls.RemoveAt(interiorIdx);
                if (IsPolygonClosed && Vertices.Count >= 3)
                    RebuildDerivedLayout();
                else
                    RebuildOpenPolygonLayout();
                return true;
            }

            if (interiorIdx < InteriorWalls.Count)
            {
                InteriorWalls.RemoveAt(interiorIdx);
                return true;
            }

            return false;
        }

        public bool ScaleUniformAroundCentroid(
            float uniformScaleFactor,
            float minExtentM = 2.4f,
            float maxExtentM = 28.0f)
        {
            if (Vertices.Count < 2 || !float.IsFinite(uniformScaleFactor) || uniformScaleFactor <= 0.05f)
            {
                return false;
            }

            for (int i = 0; i < Vertices.Count; i++)
            {
                if (Vertices[i].IsLocked) return false;
            }

            ComputeBoundsAndCentroid();
            float spanX = BoundsMaxXZ.X - BoundsMinXZ.X;
            float spanZ = BoundsMaxXZ.Y - BoundsMinXZ.Y;
            float maxSpan = MathF.Max(spanX, spanZ);
            float minSpan = MathF.Min(spanX, spanZ);
            if (maxSpan < 0.05f) return false;

            float scale = uniformScaleFactor;
            if (minSpan > 0.10f && minSpan * scale < minExtentM)
            {
                scale = minExtentM / minSpan;
            }
            else if (minSpan <= 0.10f && maxSpan * scale < minExtentM)
            {
                scale = minExtentM / maxSpan;
            }

            if (maxSpan * scale > maxExtentM)
            {
                scale = maxExtentM / maxSpan;
            }

            if (scale <= 0.05f || MathF.Abs(scale - 1f) < 1e-5f)
            {
                return false;
            }

            Vector2 pivot = CentroidXZ;
            for (int i = 0; i < Vertices.Count; i++)
            {
                var v = Vertices[i];
                v.Position = pivot + (v.Position - pivot) * scale;
                Vertices[i] = v;
            }

            for (int i = 0; i < ManualInteriorWalls.Count; i++)
            {
                var mw = ManualInteriorWalls[i];
                mw.Start = pivot + (mw.Start - pivot) * scale;
                mw.End = pivot + (mw.End - pivot) * scale;
                ManualInteriorWalls[i] = mw;
            }

            if (IsPolygonClosed && Vertices.Count >= 3)
            {
                RebuildDerivedLayout();
            }
            else
            {
                RebuildOpenPolygonLayout();
            }
            return true;
        }

        public bool ScaleUniformFromCornerDrag(
            int vertexIndex,
            Vector2 targetPointXZ,
            float minExtentM = 2.4f,
            float maxExtentM = 28.0f)
        {
            if (vertexIndex < 0 || vertexIndex >= Vertices.Count) return false;
            if (Vertices[vertexIndex].IsLocked) return false;

            ComputeBoundsAndCentroid();
            Vector2 pivot = CentroidXZ;
            float oldRadius = Vector2.Distance(Vertices[vertexIndex].Position, pivot);
            if (oldRadius < 0.15f) return false;

            float newRadius = Vector2.Distance(targetPointXZ, pivot);
            if (newRadius < 0.20f) newRadius = 0.20f;

            float scaleFactor = newRadius / oldRadius;
            return ScaleUniformAroundCentroid(scaleFactor, minExtentM, maxExtentM);
        }

        public void CreateFromTwoCorners(
            Vector2 cornerA,
            Vector2 cornerB,
            FootprintPreset preset,
            float baseGroundY,
            float yawRad = 0f,
            float sideRatio = 0.55f)
        {
            Vector2 forward = new Vector2(MathF.Sin(yawRad), MathF.Cos(yawRad));
            Vector2 right = new Vector2(forward.Y, -forward.X);
            Vector2 delta = cornerB - cornerA;

            float spanF = MathF.Abs(Vector2.Dot(delta, forward));
            float spanR = MathF.Abs(Vector2.Dot(delta, right));
            Vector2 center = (cornerA + cornerB) * 0.5f;

            Vector2 size = new Vector2(MathF.Max(3.6f, spanR), MathF.Max(3.2f, spanF));
            CreateFromPreset(center, size, yawRad, preset, baseGroundY, sideRatio);
        }

        public void CreateFromPreset(
            Vector2 centerXZ,
            Vector2 widthDepthXZ,
            float yawRad,
            FootprintPreset preset,
            float baseGroundY,
            float sideRatio = 0.55f)
        {
            Clear();
            Preset = preset;
            IsFreePolygonMode = preset == FootprintPreset.FreePolygon;
            IsPolygonClosed = true;
            BaseGroundY = baseGroundY;
            PrimaryYawRad = yawRad;

            float w = MathF.Max(3.4f, widthDepthXZ.X);
            float d = MathF.Max(3.2f, widthDepthXZ.Y);
            float hw = w * 0.5f;
            float hd = d * 0.5f;
            float sr = Clamp(sideRatio, 0.28f, 0.85f);

            Vector2 f = new Vector2(MathF.Sin(yawRad), MathF.Cos(yawRad));
            Vector2 r = new Vector2(f.Y, -f.X);
            Vector2 ToWorld(float lx, float lz) => centerXZ + r * lx + f * lz;

            switch (preset)
            {
                case FootprintPreset.Pentagon5:
                {
                    // On cephe duz, sag/sol yan duvarlar ve ucgenimsi arka birlesim (asimetrik sekillendirilebilir)
                    float shoulderZ = hd * 0.32f;
                    AddVertex(ToWorld(-hw, -hd));
                    AddVertex(ToWorld(hw, -hd));
                    AddVertex(ToWorld(hw * 0.92f, shoulderZ));
                    AddVertex(ToWorld(0f, hd * 1.08f));
                    AddVertex(ToWorld(-hw * 0.92f, shoulderZ));
                    break;
                }
                case FootprintPreset.Hexagon6:
                {
                    float rx = hw;
                    float rz = hd;
                    // Duzgun/olcekli 6-gen (on/arka kisa kenarlar)
                    for (int i = 0; i < 6; i++)
                    {
                        float ang = (-MathF.PI * 0.5f) + (i * MathF.PI / 3f);
                        // Alt kenari yatay yapmak icin +pi/6 kaydirma
                        float a = ang + MathF.PI / 6f;
                        AddVertex(ToWorld(MathF.Cos(a) * rx, MathF.Sin(a) * rz));
                    }
                    break;
                }
                case FootprintPreset.ElongatedHexagon6:
                {
                    // Ortadaki iki paralel duvar uzun (len * sr), iki uc sivri/konik altıgen!
                    float totalLen = MathF.Max(w, d);
                    float crossW = MathF.Min(w, d);
                    float hc = crossW * 0.5f;
                    float midHalf = MathF.Max(1.2f, totalLen * 0.5f * sr);
                    float tipHalf = MathF.Max(midHalf + 1.4f, totalLen * 0.5f);
                    bool alongZ = d >= w;
                    if (alongZ)
                    {
                        AddVertex(ToWorld(-hc, -midHalf));
                        AddVertex(ToWorld(0f, -tipHalf));
                        AddVertex(ToWorld(hc, -midHalf));
                        AddVertex(ToWorld(hc, midHalf));
                        AddVertex(ToWorld(0f, tipHalf));
                        AddVertex(ToWorld(-hc, midHalf));
                    }
                    else
                    {
                        AddVertex(ToWorld(-midHalf, -hc));
                        AddVertex(ToWorld(midHalf, -hc));
                        AddVertex(ToWorld(tipHalf, 0f));
                        AddVertex(ToWorld(midHalf, hc));
                        AddVertex(ToWorld(-midHalf, hc));
                        AddVertex(ToWorld(-tipHalf, 0f));
                    }
                    break;
                }
                case FootprintPreset.Octagon8:
                {
                    float cutX = hw * 0.42f;
                    float cutZ = hd * 0.42f;
                    AddVertex(ToWorld(-hw + cutX, -hd));
                    AddVertex(ToWorld(hw - cutX, -hd));
                    AddVertex(ToWorld(hw, -hd + cutZ));
                    AddVertex(ToWorld(hw, hd - cutZ));
                    AddVertex(ToWorld(hw - cutX, hd));
                    AddVertex(ToWorld(-hw + cutX, hd));
                    AddVertex(ToWorld(-hw, hd - cutZ));
                    AddVertex(ToWorld(-hw, -hd + cutZ));
                    break;
                }
                case FootprintPreset.LShape:
                {
                    float wingW = MathF.Max(3.0f, w * 0.52f);
                    float wingD = MathF.Max(3.0f, d * 0.52f);
                    AddVertex(ToWorld(-hw, -hd));
                    AddVertex(ToWorld(hw, -hd));
                    AddVertex(ToWorld(hw, -hd + wingD));
                    AddVertex(ToWorld(-hw + wingW, -hd + wingD));
                    AddVertex(ToWorld(-hw + wingW, hd));
                    AddVertex(ToWorld(-hw, hd));
                    break;
                }
                default:
                {
                    AddVertex(ToWorld(-hw, -hd));
                    AddVertex(ToWorld(hw, -hd));
                    AddVertex(ToWorld(hw, hd));
                    AddVertex(ToWorld(-hw, hd));
                    break;
                }
            }

            BuildDefaultExteriorEdges();
            RebuildDerivedLayout();
        }

        private void AddVertex(Vector2 pos) => Vertices.Add(new PlanVertex2D(pos));

        private void BuildDefaultExteriorEdges()
        {
            ExteriorEdges.Clear();
            EnsureCounterClockwise();
            int n = Vertices.Count;
            if (n < 3) return;

            // En uzun iki kenari secip besik cati icin kalkan degil sacak isaretle
            int longestIdx = 0;
            float longestLen = -1f;
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                float len = Vector2.Distance(Vertices[i].Position, Vertices[j].Position);
                if (len > longestLen)
                {
                    longestLen = len;
                    longestIdx = i;
                }
            }

            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                float len = Vector2.Distance(Vertices[i].Position, Vertices[j].Position);
                bool isFrontDoorEdge = i == 0;
                int wins = (!isFrontDoorEdge && len >= 3.0f) ? (len >= 7.5f ? 2 : 1) : 0;
                bool isShortEnd = (n == 4) && (i % 2 != longestIdx % 2);
                ExteriorEdges.Add(new PlanWallEdge
                {
                    VertexA = i,
                    VertexB = j,
                    IsExterior = true,
                    IsBuiltLocked = false,
                    HasDoor = isFrontDoorEdge,
                    DoorWidthM = 1.95f,
                    WindowCount = wins,
                    IsGableEnd = isShortEnd
                });
            }
        }

        public bool MoveVertex(int vertexIdx, Vector2 newPosXZ, bool orthoSnap)
        {
            if (vertexIdx < 0 || vertexIdx >= Vertices.Count) return false;
            if (Vertices[vertexIdx].IsLocked) return false;

            int firstNeighbor = -1;
            int secondNeighbor = -1;
            for (int e = 0; e < ExteriorEdges.Count; e++)
            {
                var edge = ExteriorEdges[e];
                int other = -1;
                if (edge.VertexA == vertexIdx) other = edge.VertexB;
                else if (edge.VertexB == vertexIdx) other = edge.VertexA;
                if (other < 0 || other >= Vertices.Count) continue;
                if (firstNeighbor < 0) firstNeighbor = other;
                else if (secondNeighbor < 0 && other != firstNeighbor) secondNeighbor = other;
            }

            if (orthoSnap && firstNeighbor >= 0)
            {
                Vector2 refPos = Vertices[firstNeighbor].Position;
                Vector2 f = new Vector2(MathF.Sin(PrimaryYawRad), MathF.Cos(PrimaryYawRad));
                Vector2 r = new Vector2(f.Y, -f.X);
                Vector2 dRef = newPosXZ - refPos;
                float pF = Vector2.Dot(dRef, f);
                float pR = Vector2.Dot(dRef, r);
                if (MathF.Abs(pF) >= MathF.Abs(pR))
                    newPosXZ = refPos + f * pF;
                else
                    newPosXZ = refPos + r * pR;
            }

            float minSeg = (IsFreePolygonMode && !IsPolygonClosed) ? 0.80f : MinEdgeLengthM;
            for (int e = 0; e < ExteriorEdges.Count; e++)
            {
                var edge = ExteriorEdges[e];
                int other = -1;
                if (edge.VertexA == vertexIdx) other = edge.VertexB;
                else if (edge.VertexB == vertexIdx) other = edge.VertexA;
                if (other < 0 || other >= Vertices.Count) continue;
                if (Vector2.Distance(newPosXZ, Vertices[other].Position) < minSeg)
                {
                    return false;
                }
            }

            var v = Vertices[vertexIdx];
            v.Position = newPosXZ;
            Vertices[vertexIdx] = v;
            if (IsPolygonClosed && Vertices.Count >= 3)
            {
                RebuildDerivedLayout();
            }
            else
            {
                RebuildOpenPolygonLayout();
            }
            return true;
        }

        public bool DragWallEdgeNormal(int edgeIdx, float normalDeltaM, bool preserveParallel = true)
        {
            if (edgeIdx < 0 || edgeIdx >= ExteriorEdges.Count) return false;
            var edge = ExteriorEdges[edgeIdx];
            if (edge.IsBuiltLocked) return false;

            int iA = edge.VertexA;
            int iB = edge.VertexB;
            if (iA < 0 || iA >= Vertices.Count || iB < 0 || iB >= Vertices.Count) return false;
            if (Vertices[iA].IsLocked || Vertices[iB].IsLocked) return false;

            Vector2 a = Vertices[iA].Position;
            Vector2 b = Vertices[iB].Position;
            Vector2 dir = b - a;
            float len = dir.Length();
            if (len < 0.1f) return false;

            dir /= len;
            // CCW cokgende dis normal = (dir.Y, -dir.X)
            Vector2 outwardNormal = new Vector2(dir.Y, -dir.X);
            ComputeBoundsAndCentroid();
            Vector2 mid = (a + b) * 0.5f;
            if (!IsPolygonClosed && Vector2.Dot(mid - CentroidXZ, outwardNormal) < 0f)
            {
                outwardNormal = -outwardNormal;
            }

            if (preserveParallel)
            {
                float edgeDist = MathF.Abs(Vector2.Dot(mid - CentroidXZ, outwardNormal));
                if (edgeDist < 0.25f)
                {
                    edgeDist = MathF.Max(0.25f, Vector2.Distance(mid, CentroidXZ));
                }
                float scale = (edgeDist + normalDeltaM) / MathF.Max(0.25f, edgeDist);
                if (scale <= 0.10f) return false;
                return ScaleUniformAroundCentroid(scale);
            }

            Vector2 shift = outwardNormal * normalDeltaM;
            Vector2 candA = a + shift;
            Vector2 candB = b + shift;

            float minSeg = (IsFreePolygonMode && !IsPolygonClosed) ? 0.80f : MinEdgeLengthM;
            for (int e = 0; e < ExteriorEdges.Count; e++)
            {
                if (e == edgeIdx) continue;
                var oe = ExteriorEdges[e];
                if (oe.VertexA == iA && oe.VertexB != iB && Vector2.Distance(candA, Vertices[oe.VertexB].Position) < minSeg) return false;
                if (oe.VertexB == iA && oe.VertexA != iB && Vector2.Distance(candA, Vertices[oe.VertexA].Position) < minSeg) return false;
                if (oe.VertexA == iB && oe.VertexB != iA && Vector2.Distance(candB, Vertices[oe.VertexB].Position) < minSeg) return false;
                if (oe.VertexB == iB && oe.VertexA != iA && Vector2.Distance(candB, Vertices[oe.VertexA].Position) < minSeg) return false;
            }

            Vector2 prevA = a, prevB = b;
            var vA = Vertices[iA];
            var vB = Vertices[iB];
            vA.Position = candA;
            vB.Position = candB;
            Vertices[iA] = vA;
            Vertices[iB] = vB;

            if (IsPolygonClosed && Vertices.Count >= 3)
            {
                RebuildDerivedLayout();
                float spanX = BoundsMaxXZ.X - BoundsMinXZ.X;
                float spanZ = BoundsMaxXZ.Y - BoundsMinXZ.Y;
                if (spanX < MinPolygonExtentM || spanZ < MinPolygonExtentM)
                {
                    vA.Position = prevA;
                    vB.Position = prevB;
                    Vertices[iA] = vA;
                    Vertices[iB] = vB;
                    RebuildDerivedLayout();
                    return false;
                }
            }
            else
            {
                RebuildOpenPolygonLayout();
            }
            return true;
        }

        public bool SetWallEdgeLength(int edgeIdx, float targetLengthM)
        {
            if (edgeIdx < 0 || edgeIdx >= ExteriorEdges.Count) return false;
            var edge = ExteriorEdges[edgeIdx];
            if (edge.IsBuiltLocked) return false;

            targetLengthM = Clamp(targetLengthM, MinEdgeLengthM, 28.0f);
            int iA = edge.VertexA;
            int iB = edge.VertexB;
            Vector2 a = Vertices[iA].Position;
            Vector2 b = Vertices[iB].Position;
            Vector2 d = b - a;
            float curLen = d.Length();
            if (curLen < 0.05f) return false;

            Vector2 dir = d / curLen;
            if (!Vertices[iA].IsLocked && !Vertices[iB].IsLocked)
            {
                Vector2 mid = (a + b) * 0.5f;
                var vA = Vertices[iA];
                var vB = Vertices[iB];
                vA.Position = mid - dir * (targetLengthM * 0.5f);
                vB.Position = mid + dir * (targetLengthM * 0.5f);
                Vertices[iA] = vA;
                Vertices[iB] = vB;
            }
            else if (!Vertices[iB].IsLocked)
            {
                var vB = Vertices[iB];
                vB.Position = a + dir * targetLengthM;
                Vertices[iB] = vB;
            }
            else if (!Vertices[iA].IsLocked)
            {
                var vA = Vertices[iA];
                vA.Position = b - dir * targetLengthM;
                Vertices[iA] = vA;
            }
            else
            {
                return false;
            }

            RebuildDerivedLayout();
            return true;
        }

        public bool SetWallEdgeOpenings(int edgeIdx, bool hasDoor, int windowCount, bool isGableEnd)
        {
            if (edgeIdx < 0 || edgeIdx >= ExteriorEdges.Count) return false;
            var e = ExteriorEdges[edgeIdx];
            e.HasDoor = hasDoor;
            e.WindowCount = windowCount < 0 ? 0 : (windowCount > 4 ? 4 : windowCount);
            e.IsGableEnd = isGableEnd;
            ExteriorEdges[edgeIdx] = e;
            RebuildDerivedLayout();
            return true;
        }

        public void SetStoryCount(int stories)
        {
            int clamped = stories < 1 ? 1 : (stories > 4 ? 4 : stories);
            if (clamped == StoryCount) return;
            StoryCount = clamped;
            RebuildDerivedLayout();
        }

        public void SetRoofStyle(RoofStylePreset style, float pitchDeg = 30f)
        {
            RoofStyle = style;
            RoofPitchDeg = Clamp(pitchDeg, 12f, 52f);
            RebuildDerivedLayout();
        }

        public void SetInteriorLayout(InteriorLayoutPreset preset)
        {
            InteriorLayout = preset;
            RebuildDerivedLayout();
        }

        public void AddManualInteriorWall(Vector2 start, Vector2 end, int storyIndex, bool hasDoor = true)
        {
            if (Vector2.Distance(start, end) < 1.0f) return;
            ManualInteriorWalls.Add(new PlanInteriorWall
            {
                Start = start,
                End = end,
                StoryIndex = storyIndex < 0 ? 0 : storyIndex,
                HasDoor = hasDoor,
                DoorWidthM = 1.65f
            });
            InteriorLayout = InteriorLayoutPreset.ManualInteriorWalls;
            RebuildDerivedLayout();
        }

        /// <summary>
        /// K-4: Disi daha once insa edilmis duvarlarin icinde [N] acildiginda kilitli dis siniri otomatik alir.
        /// </summary>
        public bool ImportBuiltBoundary(IReadOnlyList<BuiltWallSegment> builtWalls, float baseGroundY)
        {
            if (builtWalls == null || builtWalls.Count < 3) return false;
            Clear();
            BaseGroundY = baseGroundY;
            Preset = FootprintPreset.FreePolygon;

            // Basit kapali poligon siralamasi (uc nokta zincirleme)
            var remaining = new List<BuiltWallSegment>(builtWalls);
            var ordered = new List<Vector2>(builtWalls.Count);

            ordered.Add(remaining[0].A);
            Vector2 curEnd = remaining[0].B;
            remaining.RemoveAt(0);

            while (remaining.Count > 0)
            {
                int bestIdx = 0;
                float bestDist = float.MaxValue;
                bool flip = false;
                for (int i = 0; i < remaining.Count; i++)
                {
                    float dA = Vector2.Distance(curEnd, remaining[i].A);
                    float dB = Vector2.Distance(curEnd, remaining[i].B);
                    if (dA < bestDist) { bestDist = dA; bestIdx = i; flip = false; }
                    if (dB < bestDist) { bestDist = dB; bestIdx = i; flip = true; }
                }

                var seg = remaining[bestIdx];
                remaining.RemoveAt(bestIdx);
                ordered.Add(curEnd);
                curEnd = flip ? seg.A : seg.B;
            }

            // Yakin kose birlestirme
            for (int i = 0; i < ordered.Count; i++)
            {
                bool dup = false;
                for (int j = 0; j < Vertices.Count; j++)
                {
                    if (Vector2.Distance(ordered[i], Vertices[j].Position) < 0.65f)
                    {
                        dup = true;
                        break;
                    }
                }
                if (!dup) Vertices.Add(new PlanVertex2D(ordered[i], isLocked: true));
            }

            if (Vertices.Count < 3) return false;
            IsPolygonClosed = true;
            EnsureCounterClockwise();
            for (int i = 0; i < Vertices.Count; i++)
            {
                ExteriorEdges.Add(new PlanWallEdge
                {
                    VertexA = i,
                    VertexB = (i + 1) % Vertices.Count,
                    IsExterior = true,
                    IsBuiltLocked = true,
                    HasDoor = false,
                    DoorWidthM = 1.95f,
                    WindowCount = 0,
                    IsGableEnd = false
                });
            }

            RebuildDerivedLayout();
            return true;
        }

        /// <summary>
        /// K-4: Yeni bir oda/kanat planini mevcut plana <= snapRadiusM icinde miknatisla birlestirir.
        /// Ortak duvar ic duvara doner, dis cokgen kaynasir ve StraightSkeleton birlesik L/T cati uretir.
        /// </summary>
        public bool TrySnapAndMergeWing(HousePlanGraph incomingWing, float snapRadiusM = 0.55f, bool openConnectingDoor = true)
        {
            if (incomingWing == null || Vertices.Count < 3 || incomingWing.Vertices.Count < 3) return false;

            int bestHostEdge = -1;
            int bestWingEdge = -1;
            float bestDist = snapRadiusM;
            Vector2 bestSnapShift = Vector2.Zero;

            for (int hi = 0; hi < ExteriorEdges.Count; hi++)
            {
                Vector2 ha = Vertices[ExteriorEdges[hi].VertexA].Position;
                Vector2 hb = Vertices[ExteriorEdges[hi].VertexB].Position;
                Vector2 hDir = hb - ha;
                float hLen = hDir.Length();
                if (hLen < 0.2f) continue;
                hDir /= hLen;
                Vector2 hOut = new Vector2(hDir.Y, -hDir.X);

                for (int wi = 0; wi < incomingWing.ExteriorEdges.Count; wi++)
                {
                    Vector2 wa = incomingWing.Vertices[incomingWing.ExteriorEdges[wi].VertexA].Position;
                    Vector2 wb = incomingWing.Vertices[incomingWing.ExteriorEdges[wi].VertexB].Position;
                    Vector2 wDir = wb - wa;
                    float wLen = wDir.Length();
                    if (wLen < 0.2f) continue;
                    wDir /= wLen;
                    Vector2 wOut = new Vector2(wDir.Y, -wDir.X);

                    // Karsi yuzeyler paralel ve zit yonlu olmali
                    if (Vector2.Dot(hOut, wOut) > -0.82f) continue;

                    Vector2 wMid = (wa + wb) * 0.5f;
                    Vector2 hMid = (ha + hb) * 0.5f;
                    float perpDist = MathF.Abs(Vector2.Dot(wMid - ha, hOut));
                    float alongProj = Vector2.Dot(wMid - ha, hDir);
                    if (perpDist <= bestDist && alongProj >= -1.2f && alongProj <= hLen + 1.2f)
                    {
                        bestDist = perpDist;
                        bestHostEdge = hi;
                        bestWingEdge = wi;
                        float signedPerp = Vector2.Dot(wMid - ha, hOut);
                        bestSnapShift = -hOut * signedPerp;
                    }
                }
            }

            if (bestHostEdge < 0 || bestWingEdge < 0) return false;

            // Wing koselerini snapShift kadar kaydir ve ortak siniri ic duvara cevir
            var wVerts = new List<Vector2>(incomingWing.Vertices.Count);
            for (int i = 0; i < incomingWing.Vertices.Count; i++)
            {
                wVerts.Add(incomingWing.Vertices[i].Position + bestSnapShift);
            }

            var hostEdge = ExteriorEdges[bestHostEdge];
            Vector2 sharedA = wVerts[incomingWing.ExteriorEdges[bestWingEdge].VertexA];
            Vector2 sharedB = wVerts[incomingWing.ExteriorEdges[bestWingEdge].VertexB];

            // Ortak duvari her kat icin ic duvar olarak ekle (acilan baglanti kapisiyla)
            for (int s = 0; s < StoryCount; s++)
            {
                ManualInteriorWalls.Add(new PlanInteriorWall
                {
                    Start = sharedA,
                    End = sharedB,
                    StoryIndex = s,
                    HasDoor = openConnectingDoor && s == 0,
                    DoorWidthM = 1.90f
                });
            }

            // Bilesik dis poligonu olustur (host edge yerine kanat cevresini yerlestir)
            var mergedVerts = new List<PlanVertex2D>(Vertices.Count + wVerts.Count);
            int insertAfterIdx = hostEdge.VertexA;
            for (int i = 0; i < Vertices.Count; i++)
            {
                mergedVerts.Add(Vertices[i]);
                if (i == insertAfterIdx)
                {
                    // bestWingEdge'den sonraki wing koselerini ters sirada/dis cevre boyunca ekle
                    int wn = wVerts.Count;
                    int startW = (incomingWing.ExteriorEdges[bestWingEdge].VertexB) % wn;
                    for (int step = 1; step < wn - 1; step++)
                    {
                        int wi = (startW + step) % wn;
                        Vector2 cand = wVerts[wi];
                        if (Vector2.Distance(cand, Vertices[i].Position) > 0.35f &&
                            Vector2.Distance(cand, Vertices[hostEdge.VertexB].Position) > 0.35f)
                        {
                            mergedVerts.Add(new PlanVertex2D(cand));
                        }
                    }
                }
            }

            // Ayni noktadaki ardisik/tekrar koseleri temizle
            Vertices.Clear();
            for (int i = 0; i < mergedVerts.Count; i++)
            {
                Vector2 p = mergedVerts[i].Position;
                if (Vertices.Count == 0 || Vector2.Distance(Vertices[Vertices.Count - 1].Position, p) > 0.35f)
                {
                    Vertices.Add(mergedVerts[i]);
                }
            }
            if (Vertices.Count >= 3 && Vector2.Distance(Vertices[Vertices.Count - 1].Position, Vertices[0].Position) <= 0.35f)
            {
                Vertices.RemoveAt(Vertices.Count - 1);
            }

            Preset = FootprintPreset.FreePolygon;
            IsPolygonClosed = true;
            BuildDefaultExteriorEdges();
            RebuildDerivedLayout();
            return true;
        }

        public void RebuildDerivedLayout()
        {
            if (Vertices.Count < 3 || !IsPolygonClosed)
            {
                RebuildOpenPolygonLayout();
                return;
            }
            EnsureCounterClockwise();
            ComputeBoundsAndCentroid();
            ComputePrimaryYawFromLongestEdge();

            // 1. Dis cevre direkleri + boyut > 4.2m ise ic tasiyici ara sutunlar (catidan asla gecmez!)
            RebuildColumns();

            // 2. Ic oda bolumleme + merdiven boslugu
            PolygonRoomPartitioner.Partition(
                this,
                Rooms,
                InteriorWalls,
                Stairwells);

            // 3. Cokgen StraightSkeleton / Gable / Hip / Shed cati cozumu
            float eaveY = BaseGroundY + StoryCount * StoryHeightM;
            StraightSkeletonRoofSolver.Solve(
                this,
                eaveY,
                RoofFaces,
                RoofRidgeBeams,
                RoofRafters,
                RoofGablePosts);

            // Somine kosesi (iceride sol-arka dis duvara yakin, merdiven boslugundan uzak)
            Vector2 diag = CentroidXZ + (Vertices[Vertices.Count - 1].Position - CentroidXZ) * 0.55f;
            FireplacePosXZ = diag;
        }

        private void RebuildOpenPolygonLayout()
        {
            InteriorWalls.Clear();
            for (int i = 0; i < ManualInteriorWalls.Count; i++)
            {
                if (ManualInteriorWalls[i].StoryIndex < StoryCount)
                {
                    InteriorWalls.Add(ManualInteriorWalls[i]);
                }
            }
            Stairwells.Clear();
            Rooms.Clear();
            RoofFaces.Clear();
            RoofRidgeBeams.Clear();
            RoofRafters.Clear();
            RoofGablePosts.Clear();

            if (Vertices.Count == 0)
            {
                Columns.Clear();
                BoundsMinXZ = Vector2.Zero;
                BoundsMaxXZ = Vector2.Zero;
                CentroidXZ = Vector2.Zero;
                return;
            }

            ComputeBoundsAndCentroid();
            if (ExteriorEdges.Count > 0)
            {
                ComputePrimaryYawFromLongestEdge();
            }
            RebuildColumns();
        }

        private bool FormsSingleClosedLoop()
        {
            int n = Vertices.Count;
            if (n < 3 || ExteriorEdges.Count != n) return false;
            int[] deg = new int[n];
            for (int i = 0; i < ExteriorEdges.Count; i++)
            {
                int a = ExteriorEdges[i].VertexA;
                int b = ExteriorEdges[i].VertexB;
                if (a < 0 || a >= n || b < 0 || b >= n || a == b) return false;
                deg[a]++;
                deg[b]++;
            }
            for (int i = 0; i < n; i++)
            {
                if (deg[i] != 2) return false;
            }

            // Tek bagli dongu oldugunu dogrula ve koseleri dongu sirasina diz
            var orderedVerts = new List<PlanVertex2D>(n);
            bool[] visited = new bool[n];
            int cur = 0;
            int prev = -1;
            for (int step = 0; step < n; step++)
            {
                if (visited[cur]) return false;
                visited[cur] = true;
                orderedVerts.Add(Vertices[cur]);

                int next = -1;
                for (int i = 0; i < ExteriorEdges.Count; i++)
                {
                    var e = ExteriorEdges[i];
                    int cand = -1;
                    if (e.VertexA == cur) cand = e.VertexB;
                    else if (e.VertexB == cur) cand = e.VertexA;
                    if (cand >= 0 && cand != prev)
                    {
                        next = cand;
                        break;
                    }
                }
                if (next < 0) return false;
                prev = cur;
                cur = next;
            }
            if (cur != 0) return false;

            Vertices.Clear();
            Vertices.AddRange(orderedVerts);
            BuildDefaultExteriorEdges();
            return true;
        }

        private void RebuildColumns()
        {
            Columns.Clear();
            float eaveY = BaseGroundY + StoryCount * StoryHeightM;

            // Dis cevre kose ve ara direkleri
            for (int e = 0; e < ExteriorEdges.Count; e++)
            {
                var edge = ExteriorEdges[e];
                if (edge.VertexA < 0 || edge.VertexA >= Vertices.Count ||
                    edge.VertexB < 0 || edge.VertexB >= Vertices.Count) continue;

                Vector2 a = Vertices[edge.VertexA].Position;
                Vector2 b = Vertices[edge.VertexB].Position;
                float len = Vector2.Distance(a, b);
                int bays = System.Math.Max(1, (int)MathF.Ceiling(len / DefaultMaxBaySpanM));

                for (int s = 0; s <= bays; s++)
                {
                    Vector2 p = Vector2.Lerp(a, b, (float)s / bays);
                    AddColumnUnique(p, BaseGroundY, eaveY, isPerimeter: true);
                }
            }

            // Kenarsiz tek/serbest koseler de temel diregi alsin
            for (int i = 0; i < Vertices.Count; i++)
            {
                AddColumnUnique(Vertices[i].Position, BaseGroundY, eaveY, isPerimeter: true);
            }

            if (!IsPolygonClosed || Vertices.Count < 3)
            {
                return;
            }

            // Acikliga bagli otomatik ic destek kolonu:
            // Yalnizca cok genis (> 4.2m hem en hem boyda) yapılarda kat doseme kiris dugumune kadar ic direk eklenir!
            // ASLA odanin ortasina 7.4m cati mahya diregi konmaz!
            float spanX = BoundsMaxXZ.X - BoundsMinXZ.X;
            float spanZ = BoundsMaxXZ.Y - BoundsMinXZ.Y;
            if (spanX > InteriorColumnTriggerSpanM && spanZ > InteriorColumnTriggerSpanM)
            {
                float colTopY = (StoryCount >= 2 && RoofStyle != RoofStylePreset.FlatTerrace)
                    ? (BaseGroundY + (StoryCount - 1) * StoryHeightM)
                    : eaveY;
                int colsX = System.Math.Max(1, (int)MathF.Ceiling(spanX / 4.2f)) - 1;
                int colsZ = System.Math.Max(1, (int)MathF.Ceiling(spanZ / 4.2f)) - 1;
                for (int ix = 1; ix <= colsX; ix++)
                {
                    float px = BoundsMinXZ.X + spanX * ((float)ix / (colsX + 1));
                    for (int iz = 1; iz <= colsZ; iz++)
                    {
                        float pz = BoundsMinXZ.Y + spanZ * ((float)iz / (colsZ + 1));
                        Vector2 pt = new Vector2(px, pz);
                        if (ContainsPoint(pt, marginM: 1.15f))
                        {
                            AddColumnUnique(pt, BaseGroundY, colTopY, isPerimeter: false);
                        }
                    }
                }
            }
        }

        private void AddColumnUnique(Vector2 posXZ, float baseY, float topY, bool isPerimeter)
        {
            for (int i = 0; i < Columns.Count; i++)
            {
                if (Vector2.Distance(Columns[i].PositionXZ, posXZ) <= 0.35f) return;
            }
            Columns.Add(new PlanColumnSpec
            {
                PositionXZ = posXZ,
                BaseY = baseY,
                TopY = topY,
                IsExteriorPerimeter = isPerimeter
            });
        }

        private void EnsureCounterClockwise()
        {
            int n = Vertices.Count;
            if (n < 3) return;
            float signedArea2 = 0f;
            for (int i = 0; i < n; i++)
            {
                Vector2 a = Vertices[i].Position;
                Vector2 b = Vertices[(i + 1) % n].Position;
                signedArea2 += (a.X * b.Y - b.X * a.Y);
            }
            if (signedArea2 < 0f)
            {
                Vertices.Reverse();
                for (int i = 0; i < ExteriorEdges.Count; i++)
                {
                    var e = ExteriorEdges[i];
                    int oldA = e.VertexA;
                    int oldB = e.VertexB;
                    e.VertexA = (n - 1) - oldB;
                    e.VertexB = (n - 1) - oldA;
                    ExteriorEdges[i] = e;
                }
            }
        }

        private void ComputeBoundsAndCentroid()
        {
            Vector2 min = new Vector2(float.MaxValue, float.MaxValue);
            Vector2 max = new Vector2(float.MinValue, float.MinValue);
            Vector2 sum = Vector2.Zero;
            for (int i = 0; i < Vertices.Count; i++)
            {
                Vector2 p = Vertices[i].Position;
                if (p.X < min.X) min.X = p.X;
                if (p.Y < min.Y) min.Y = p.Y;
                if (p.X > max.X) max.X = p.X;
                if (p.Y > max.Y) max.Y = p.Y;
                sum += p;
            }
            BoundsMinXZ = min;
            BoundsMaxXZ = max;
            CentroidXZ = Vertices.Count > 0 ? sum / Vertices.Count : Vector2.Zero;
        }

        private void ComputePrimaryYawFromLongestEdge()
        {
            if (Vertices.Count < 2) return;
            float maxLenSq = -1f;
            Vector2 bestDir = new Vector2(0f, 1f);
            if (ExteriorEdges.Count > 0)
            {
                for (int i = 0; i < ExteriorEdges.Count; i++)
                {
                    var e = ExteriorEdges[i];
                    if (e.VertexA < 0 || e.VertexA >= Vertices.Count || e.VertexB < 0 || e.VertexB >= Vertices.Count) continue;
                    Vector2 d = Vertices[e.VertexB].Position - Vertices[e.VertexA].Position;
                    float lsq = d.LengthSquared();
                    if (lsq > maxLenSq && lsq > 1e-4f)
                    {
                        maxLenSq = lsq;
                        bestDir = d / MathF.Sqrt(lsq);
                    }
                }
            }
            else
            {
                for (int i = 0; i < Vertices.Count; i++)
                {
                    Vector2 a = Vertices[i].Position;
                    Vector2 b = Vertices[(i + 1) % Vertices.Count].Position;
                    Vector2 d = b - a;
                    float lsq = d.LengthSquared();
                    if (lsq > maxLenSq && lsq > 1e-4f)
                    {
                        maxLenSq = lsq;
                        bestDir = d / MathF.Sqrt(lsq);
                    }
                }
            }
            PrimaryYawRad = MathF.Atan2(bestDir.X, bestDir.Y);
        }

        public bool ContainsPoint(Vector2 pt, float marginM = 0f)
        {
            int n = Vertices.Count;
            if (n < 3) return false;
            bool inside = false;
            for (int i = 0, j = n - 1; i < n; j = i++)
            {
                Vector2 pi = Vertices[i].Position;
                Vector2 pj = Vertices[j].Position;
                if (((pi.Y > pt.Y) != (pj.Y > pt.Y)) &&
                    (pt.X < (pj.X - pi.X) * (pt.Y - pi.Y) / ((pj.Y - pi.Y) + 1e-6f) + pi.X))
                {
                    inside = !inside;
                }
            }
            if (!inside || marginM <= 0f) return inside;

            for (int i = 0; i < n; i++)
            {
                Vector2 a = Vertices[i].Position;
                Vector2 b = Vertices[(i + 1) % n].Position;
                if (DistancePointToSegment(pt, a, b) < marginM) return false;
            }
            return true;
        }

        public static float DistancePointToSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float lsq = ab.LengthSquared();
            if (lsq < 1e-6f) return Vector2.Distance(p, a);
            float t = Clamp(Vector2.Dot(p - a, ab) / lsq, 0f, 1f);
            return Vector2.Distance(p, a + ab * t);
        }
    }
}
