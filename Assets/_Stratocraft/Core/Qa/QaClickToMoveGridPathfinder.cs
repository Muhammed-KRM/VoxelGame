#nullable enable
using System;
using System.Numerics;

namespace Stratocraft.Core.Qa
{
    public enum QaMoveResult : byte
    {
        Moving = 0,
        Arrived = 1,
        BlockedByWallOrClosedDoor = 2,
        Unreachable = 3,
        Stuck = 4,
        TimedOut = 5
    }

    public readonly struct QaNavWaypoint
    {
        public readonly Vector3 Position;
        public readonly bool RequiresJump;

        public QaNavWaypoint(Vector3 position, bool requiresJump)
        {
            Position = position;
            RequiresJump = requiresJump;
        }
    }

    /// <summary>
    /// Saf C# 0-GC 2.5B 0.50m yerel ızgara A* yol bulucu (PoE / LoL tarzı MoveTo çekirdeği).
    /// Aynı (gx, gz) sütununda birden fazla kat (ör. zemin ve 2. kat tabliyesi) desteklenir.
    /// Unity bağımlılığı yoktur; doğrudan .NET 10 testlerinde doğrulanır.
    /// </summary>
    public sealed class QaClickToMoveGridPathfinder
    {
        public const int GridDim = 40;
        public const int MaxLayersPerColumn = 2;
        public const int MaxNodes = GridDim * GridDim * MaxLayersPerColumn;
        public const float CellSizeM = 0.50f;
        public const float MaxStepHeightM = 0.55f;
        public const float MaxJumpHeightM = 1.25f;

        /// <summary>
        /// Verilen (x, z) sütunundaki yürünebilir yüzey yüksekliklerini outHeights içine yazar (0..MaxLayersPerColumn).
        /// Kapalı kapı veya duvar nedeniyle geçiş yoksa isBlocked true döner.
        /// </summary>
        public delegate int ColumnSurfaceSampler(
            float worldX,
            float worldZ,
            float refY,
            Span<float> outHeights,
            out bool isBlocked);

        public delegate bool EdgePassablePredicate(Vector3 fromWorld, Vector3 toWorld, out bool isClosedDoor);

        private readonly bool[] _nodeValid = new bool[MaxNodes];
        private readonly bool[] _nodeBlocked = new bool[MaxNodes];
        private readonly float[] _nodeY = new float[MaxNodes];
        private readonly float[] _gScore = new float[MaxNodes];
        private readonly float[] _fScore = new float[MaxNodes];
        private readonly int[] _parent = new int[MaxNodes];
        private readonly bool[] _closed = new bool[MaxNodes];
        private readonly bool[] _inOpen = new bool[MaxNodes];
        private readonly int[] _openHeap = new int[MaxNodes];
        private readonly int[] _rawPathScratch = new int[MaxNodes];

        private static readonly int[] s_Dx = { 1, -1, 0, 0, 1, 1, -1, -1 };
        private static readonly int[] s_Dz = { 0, 0, 1, -1, 1, -1, 1, -1 };
        private static readonly float[] s_StepCost = { 1f, 1f, 1f, 1f, 1.4142135f, 1.4142135f, 1.4142135f, 1.4142135f };

        public QaMoveResult FindPath(
            Vector3 startWorld,
            Vector3 goalWorld,
            ColumnSurfaceSampler surfaceSampler,
            EdgePassablePredicate? edgePredicate,
            Span<QaNavWaypoint> outWaypoints,
            out int waypointCount)
        {
            waypointCount = 0;
            if (outWaypoints.Length == 0 || surfaceSampler == null)
            {
                return QaMoveResult.Unreachable;
            }

            Vector3 mid = (startWorld + goalWorld) * 0.5f;
            float originX = mid.X - (GridDim * 0.5f) * CellSizeM;
            float originZ = mid.Z - (GridDim * 0.5f) * CellSizeM;

            Span<float> heights = stackalloc float[MaxLayersPerColumn];
            Array.Clear(_nodeValid, 0, MaxNodes);
            Array.Clear(_nodeBlocked, 0, MaxNodes);
            Array.Clear(_closed, 0, MaxNodes);
            Array.Clear(_inOpen, 0, MaxNodes);

            for (int gz = 0; gz < GridDim; gz++)
            {
                float wx = 0f;
                float wz = originZ + (gz + 0.5f) * CellSizeM;
                for (int gx = 0; gx < GridDim; gx++)
                {
                    wx = originX + (gx + 0.5f) * CellSizeM;
                    int hCount = System.Math.Min(MaxLayersPerColumn, surfaceSampler(wx, wz, startWorld.Y, heights, out bool blocked));
                    for (int l = 0; l < hCount; l++)
                    {
                        int n = NodeIndex(gx, gz, l);
                        _nodeValid[n] = true;
                        _nodeBlocked[n] = blocked;
                        _nodeY[n] = heights[l];
                        _gScore[n] = float.PositiveInfinity;
                        _fScore[n] = float.PositiveInfinity;
                        _parent[n] = -1;
                    }
                }
            }

            int startNode = FindClosestNode(startWorld, originX, originZ, allowBlocked: true);
            int goalNode = FindClosestNode(goalWorld, originX, originZ, allowBlocked: false);
            if (startNode < 0 || goalNode < 0)
            {
                return QaMoveResult.Unreachable;
            }
            if (startNode == goalNode)
            {
                outWaypoints[0] = new QaNavWaypoint(goalWorld, false);
                waypointCount = 1;
                return QaMoveResult.Arrived;
            }

            bool sawClosedDoor = false;
            int openCount = 0;
            _gScore[startNode] = 0f;
            _fScore[startNode] = Heuristic(startNode, goalNode, originX, originZ);
            _openHeap[openCount++] = startNode;
            _inOpen[startNode] = true;

            int bestExpanded = startNode;
            float bestGoalDist = Heuristic(startNode, goalNode, originX, originZ);
            bool found = false;

            while (openCount > 0)
            {
                int cur = PopLowestF(ref openCount);
                if (cur == goalNode)
                {
                    found = true;
                    break;
                }
                _closed[cur] = true;

                float curH = Heuristic(cur, goalNode, originX, originZ);
                if (curH < bestGoalDist)
                {
                    bestGoalDist = curH;
                    bestExpanded = cur;
                }

                DecodeNode(cur, out int cx, out int cz, out _);
                Vector3 curPos = NodeToWorld(cur, originX, originZ);

                for (int d = 0; d < 8; d++)
                {
                    int nx = cx + s_Dx[d];
                    int nz = cz + s_Dz[d];
                    if ((uint)nx >= GridDim || (uint)nz >= GridDim) continue;

                    for (int nl = 0; nl < MaxLayersPerColumn; nl++)
                    {
                        int nIdx = NodeIndex(nx, nz, nl);
                        if (!_nodeValid[nIdx] || _closed[nIdx]) continue;
                        if (_nodeBlocked[nIdx])
                        {
                            sawClosedDoor = true;
                            continue;
                        }

                        float dy = _nodeY[nIdx] - curPos.Y;
                        if (dy > MaxJumpHeightM || dy < -2.60f) continue;

                        Vector3 nextPos = NodeToWorld(nIdx, originX, originZ);
                        if (edgePredicate != null && !edgePredicate(curPos, nextPos, out bool isDoor))
                        {
                            if (isDoor) sawClosedDoor = true;
                            continue;
                        }

                        float jumpPenalty = dy > MaxStepHeightM ? 0.85f : 0f;
                        float tentativeG = _gScore[cur] + s_StepCost[d] * CellSizeM + MathF.Abs(dy) * 0.35f + jumpPenalty;
                        if (tentativeG < _gScore[nIdx])
                        {
                            _parent[nIdx] = cur;
                            _gScore[nIdx] = tentativeG;
                            _fScore[nIdx] = tentativeG + Heuristic(nIdx, goalNode, originX, originZ);
                            if (!_inOpen[nIdx])
                            {
                                _openHeap[openCount++] = nIdx;
                                _inOpen[nIdx] = true;
                            }
                        }
                    }
                }
            }

            if (!found)
            {
                return sawClosedDoor || bestExpanded != startNode
                    ? QaMoveResult.BlockedByWallOrClosedDoor
                    : QaMoveResult.Unreachable;
            }

            // Ters izleme -> _rawPathScratch
            int rawLen = 0;
            int trace = goalNode;
            while (trace >= 0 && rawLen < MaxNodes)
            {
                _rawPathScratch[rawLen++] = trace;
                trace = _parent[trace];
            }
            Array.Reverse(_rawPathScratch, 0, rawLen);

            // Yol düzleştirme (string-pulling / Line-of-Sight smoothing)
            int anchorIdx = 0;
            while (anchorIdx < rawLen - 1 && waypointCount < outWaypoints.Length)
            {
                int farthest = anchorIdx + 1;
                Vector3 anchorPos = NodeToWorld(_rawPathScratch[anchorIdx], originX, originZ);

                for (int probe = rawLen - 1; probe > anchorIdx + 1; probe--)
                {
                    Vector3 probePos = NodeToWorld(_rawPathScratch[probe], originX, originZ);
                    if (HasLineOfSight(anchorPos, probePos, originX, originZ, edgePredicate))
                    {
                        farthest = probe;
                        break;
                    }
                }

                Vector3 wpPos = NodeToWorld(_rawPathScratch[farthest], originX, originZ);
                bool needJump = wpPos.Y - anchorPos.Y > MaxStepHeightM;
                outWaypoints[waypointCount++] = new QaNavWaypoint(wpPos, needJump);
                anchorIdx = farthest;
            }

            if (waypointCount == 0)
            {
                outWaypoints[waypointCount++] = new QaNavWaypoint(goalWorld, false);
            }
            return QaMoveResult.Moving;
        }

        private bool HasLineOfSight(
            Vector3 fromWorld,
            Vector3 toWorld,
            float originX,
            float originZ,
            EdgePassablePredicate? edgePredicate)
        {
            float dist = Vector3.Distance(new Vector3(fromWorld.X, 0f, fromWorld.Z), new Vector3(toWorld.X, 0f, toWorld.Z));
            int steps = System.Math.Max(2, (int)MathF.Ceiling(dist / (CellSizeM * 0.5f)));
            Vector3 prev = fromWorld;

            for (int s = 1; s <= steps; s++)
            {
                float t = (float)s / steps;
                Vector3 cur = Vector3.Lerp(fromWorld, toWorld, t);
                int gx = (int)MathF.Floor((cur.X - originX) / CellSizeM);
                int gz = (int)MathF.Floor((cur.Z - originZ) / CellSizeM);
                if ((uint)gx >= GridDim || (uint)gz >= GridDim) return false;

                bool layerOk = false;
                for (int l = 0; l < MaxLayersPerColumn; l++)
                {
                    int n = NodeIndex(gx, gz, l);
                    if (!_nodeValid[n] || _nodeBlocked[n]) continue;
                    if (MathF.Abs(_nodeY[n] - cur.Y) <= MaxStepHeightM)
                    {
                        layerOk = true;
                        cur.Y = _nodeY[n];
                        break;
                    }
                }
                if (!layerOk) return false;

                if (edgePredicate != null && !edgePredicate(prev, cur, out _))
                    return false;
                prev = cur;
            }
            return true;
        }

        private int FindClosestNode(Vector3 worldPos, float originX, float originZ, bool allowBlocked)
        {
            int best = -1;
            float bestDistSq = float.PositiveInfinity;
            for (int i = 0; i < MaxNodes; i++)
            {
                if (!_nodeValid[i]) continue;
                if (!allowBlocked && _nodeBlocked[i]) continue;
                Vector3 p = NodeToWorld(i, originX, originZ);
                float dx = p.X - worldPos.X;
                float dy = (p.Y - worldPos.Y) * 1.6f;
                float dz = p.Z - worldPos.Z;
                float dSq = dx * dx + dy * dy + dz * dz;
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    best = i;
                }
            }
            return best;
        }

        private int PopLowestF(ref int openCount)
        {
            int bestIdx = 0;
            float bestF = _fScore[_openHeap[0]];
            for (int i = 1; i < openCount; i++)
            {
                float f = _fScore[_openHeap[i]];
                if (f < bestF)
                {
                    bestF = f;
                    bestIdx = i;
                }
            }
            int node = _openHeap[bestIdx];
            _openHeap[bestIdx] = _openHeap[--openCount];
            _inOpen[node] = false;
            return node;
        }

        private float Heuristic(int nodeA, int nodeB, float originX, float originZ)
        {
            Vector3 a = NodeToWorld(nodeA, originX, originZ);
            Vector3 b = NodeToWorld(nodeB, originX, originZ);
            float dx = a.X - b.X;
            float dy = a.Y - b.Y;
            float dz = a.Z - b.Z;
            return MathF.Sqrt(dx * dx + dy * dy + dz * dz);
        }

        private Vector3 NodeToWorld(int nodeIdx, float originX, float originZ)
        {
            DecodeNode(nodeIdx, out int gx, out int gz, out _);
            return new Vector3(
                originX + (gx + 0.5f) * CellSizeM,
                _nodeY[nodeIdx],
                originZ + (gz + 0.5f) * CellSizeM);
        }

        private static int NodeIndex(int gx, int gz, int layer)
            => (layer * GridDim + gz) * GridDim + gx;

        private static void DecodeNode(int idx, out int gx, out int gz, out int layer)
        {
            gx = idx % GridDim;
            int t = idx / GridDim;
            gz = t % GridDim;
            layer = t / GridDim;
        }
    }
}
