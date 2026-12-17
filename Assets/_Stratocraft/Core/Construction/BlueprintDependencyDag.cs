#nullable enable
using System;
using System.Numerics;

namespace Stratocraft.Core.Construction
{
    public enum DagNodeState : byte
    {
        Locked = 0,
        ReadyToDig = 1,
        ReadyToBuild = 2,
        Built = 3
    }

    public enum DagLayer : byte
    {
        L0_FoundationPit = 0,
        L1_Post = 1,
        L2a_WallLog = 2,
        L2b_FloorBeamOrPlate = 3,
        L3_FloorDeckOrStair = 4,
        L4a_RidgeAndRafter = 5,
        L4b_RoofPlank = 6,
        L4c_RidgeCap = 7
    }

    public enum DagRequiredTool : byte
    {
        Shovel = 0,
        TimberLog = 1,
        AxeCarpentry = 2,
        TimberPlank = 3,
        MasonryBlockAndMortar = 4,
        ArchCenteringKit = 5,
        FormworkAndProps = 6,
        RebarBundle = 7,
        ConcretePourBucket = 8,
        SteelBeamAndWrench = 9,
        TrowelOrPlaster = 10
    }

    public struct StructuredPlanEmit
    {
        public int NodeId;
        public int BlueprintNodeIndex; // -1 for virtual L0_FoundationPit
        public uint SpecId;
        public DagLayer Layer;
        public PlanElementKind ElementKind;
        public DagRequiredTool PrimaryTool;
        public int StoryIndex;
        public int WallBayId;
        public int CourseIndex;
        public Vector3 WorldPosition;
        public float TargetLengthM;
        public float PlannedEmbedDepthM;
        public bool NeedsPostGrooveOrMortise;
    }

    public readonly struct DagEdgePair : IEquatable<DagEdgePair>
    {
        public readonly int ParentNodeId;
        public readonly int ChildNodeId;

        public DagEdgePair(int parentNodeId, int childNodeId)
        {
            ParentNodeId = parentNodeId;
            ChildNodeId = childNodeId;
        }

        public bool Equals(DagEdgePair other) =>
            ParentNodeId == other.ParentNodeId && ChildNodeId == other.ChildNodeId;

        public override bool Equals(object? obj) =>
            obj is DagEdgePair other && Equals(other);

        public override int GetHashCode() =>
            (ParentNodeId * 397) ^ ChildNodeId;
    }

    public struct BlueprintDagNode
    {
        public int NodeId;
        public int BlueprintNodeIndex;     // -1 ise sanal L0 FoundationPit dugumu
        public uint SpecId;
        public DagLayer Layer;
        public PlanElementKind ElementKind;
        public DagRequiredTool PrimaryTool;
        public DagNodeState State;
        public byte InitialInDegree;
        public byte RemainingInDegree;
        public int PrereqOffset;           // PrerequisiteIds[PrereqOffset .. +PrereqCount]
        public int PrereqCount;
        public int DepOffset;              // DependentIds[DepOffset .. +DepCount]
        public int DepCount;
        public int StoryIndex;
        public int WallBayId;
        public int CourseIndex;
        public Vector3 WorldPosition;
        public float TargetLengthM;
        public float PlannedEmbedDepthM;
        public bool NeedsPostGrooveOrMortise;
        public int UnlockedTick;
    }

    /// <summary>
    /// 0-GC CSR depolamali Kahn Topolojik Sinir insa bagimlilik grafi (Locked | ReadyToDig | ReadyToBuild | Built).
    /// On-tahsisli diziler yeterli kapasitede oldugunda BuildFromStructuredEmit, MarkBuilt, MarkUnbuilt ve
    /// SelectBestReadyTarget cagrilarinda sifir bellek tahsisi (0 B GC) yapar.
    /// </summary>
    public sealed class BlueprintDependencyDag
    {
        private const int DefaultNodeCapacity = 512;
        private const int DefaultEdgeCapacity = 1024;
        private const int DirectBlueprintMapLimit = 32768;

        private BlueprintDagNode[] _nodes;
        private int[] _prerequisiteIds;
        private int[] _dependentIds;
        private int[] _readyList;
        private int[] _readyIndexOf; // -1: ReadyList icinde degil

        // CSR kurulumu sirasinda duplike/gecersiz kenarlari O(E) 0-GC suzmek icin on-tahsisli tamponlar
        private DagEdgePair[] _filteredEdges;
        private long[] _dedupKeys;
        private int[] _dedupStamps;
        private int _dedupGeneration;

        // BlueprintNodeIndex -> DagNodeId O(1) arama haritasi (-1: eslesme yok)
        private int[] _blueprintToDagNodeId;
        private int _activeMaxBlueprintIndex = -1;

        public BlueprintDependencyDag(
            int initialNodeCapacity = DefaultNodeCapacity,
            int initialEdgeCapacity = DefaultEdgeCapacity)
        {
            int nodeCap = NextPowerOfTwo(System.Math.Max(16, initialNodeCapacity));
            int edgeCap = NextPowerOfTwo(System.Math.Max(32, initialEdgeCapacity));
            int dedupCap = NextPowerOfTwo(edgeCap * 2);

            _nodes = new BlueprintDagNode[nodeCap];
            _prerequisiteIds = new int[edgeCap];
            _dependentIds = new int[edgeCap];
            _readyList = new int[nodeCap];
            _readyIndexOf = new int[nodeCap];
            Array.Fill(_readyIndexOf, -1);

            _filteredEdges = new DagEdgePair[edgeCap];
            _dedupKeys = new long[dedupCap];
            _dedupStamps = new int[dedupCap];

            _blueprintToDagNodeId = new int[nodeCap];
            Array.Fill(_blueprintToDagNodeId, -1);
        }

        public int NodeCount { get; private set; }
        public int EdgeCount { get; private set; }
        public int ReadyCount { get; private set; }
        public int ReadyDigCount { get; private set; }
        public int ReadyBuildCount { get; private set; }
        public int BuiltCount { get; private set; }
        public int LockedCount => NodeCount - BuiltCount - ReadyCount;
        public int TickCounter { get; private set; }
        public int LastUnlockedCount { get; private set; }

        public ReadOnlySpan<BlueprintDagNode> Nodes => _nodes.AsSpan(0, NodeCount);
        public ReadOnlySpan<int> ReadyList => _readyList.AsSpan(0, ReadyCount);
        public ReadOnlySpan<int> PrerequisiteIds => _prerequisiteIds.AsSpan(0, EdgeCount);
        public ReadOnlySpan<int> DependentIds => _dependentIds.AsSpan(0, EdgeCount);

        public void Clear()
        {
            if (_activeMaxBlueprintIndex >= 0)
            {
                int clearLen = System.Math.Min(_activeMaxBlueprintIndex + 1, _blueprintToDagNodeId.Length);
                Array.Fill(_blueprintToDagNodeId, -1, 0, clearLen);
                _activeMaxBlueprintIndex = -1;
            }

            if (NodeCount > 0)
            {
                Array.Fill(_readyIndexOf, -1, 0, System.Math.Min(NodeCount, _readyIndexOf.Length));
            }

            NodeCount = 0;
            EdgeCount = 0;
            ReadyCount = 0;
            ReadyDigCount = 0;
            ReadyBuildCount = 0;
            BuiltCount = 0;
            TickCounter = 0;
            LastUnlockedCount = 0;
        }

        /// <summary>
        /// 2-gecisli O(N + E) CSR kurulumu (kapasite yeterliyken 0 B GC).
        /// Out-of-range, self-loop ve tekrarli kenarlari hata firlatmadan guvenle yoksayar.
        /// InitialInDegree == 0 olan dugumleri L0_FoundationPit ise ReadyToDig, digerlerini ReadyToBuild baslatir.
        /// </summary>
        public void BuildFromStructuredEmit(
            ReadOnlySpan<StructuredPlanEmit> emits,
            ReadOnlySpan<DagEdgePair> explicitEdges)
        {
            Clear();

            int n = emits.Length;
            if (n == 0)
            {
                return;
            }

            EnsureNodeCapacity(n);

            // emits icindeki NodeId'ler [0..n-1] araliginin gecerli bir permutasyonu mu kontrol et (_readyIndexOf gecici olarak kullanilir).
            Array.Fill(_readyIndexOf, -1, 0, n);
            bool useExplicitNodeIds = true;
            for (int i = 0; i < n; i++)
            {
                int id = emits[i].NodeId;
                if ((uint)id >= (uint)n || _readyIndexOf[id] != -1)
                {
                    useExplicitNodeIds = false;
                    break;
                }
                _readyIndexOf[id] = i;
            }

            int maxBpIdx = -1;
            for (int i = 0; i < n; i++)
            {
                ref readonly StructuredPlanEmit src = ref emits[i];
                int resolvedId = useExplicitNodeIds ? src.NodeId : i;

                _nodes[resolvedId] = new BlueprintDagNode
                {
                    NodeId = resolvedId,
                    BlueprintNodeIndex = src.BlueprintNodeIndex,
                    SpecId = src.SpecId,
                    Layer = src.Layer,
                    ElementKind = src.ElementKind,
                    PrimaryTool = src.PrimaryTool,
                    State = DagNodeState.Locked,
                    InitialInDegree = 0,
                    RemainingInDegree = 0,
                    PrereqOffset = 0,
                    PrereqCount = 0,
                    DepOffset = 0,
                    DepCount = 0,
                    StoryIndex = src.StoryIndex,
                    WallBayId = src.WallBayId,
                    CourseIndex = src.CourseIndex,
                    WorldPosition = src.WorldPosition,
                    TargetLengthM = src.TargetLengthM,
                    PlannedEmbedDepthM = src.PlannedEmbedDepthM,
                    NeedsPostGrooveOrMortise = src.NeedsPostGrooveOrMortise,
                    UnlockedTick = -1
                };

                if (src.BlueprintNodeIndex >= 0 &&
                    src.BlueprintNodeIndex <= DirectBlueprintMapLimit &&
                    src.BlueprintNodeIndex > maxBpIdx)
                {
                    maxBpIdx = src.BlueprintNodeIndex;
                }
            }

            if (maxBpIdx >= 0)
            {
                EnsureBlueprintMapCapacity(maxBpIdx + 1);
                for (int i = 0; i < n; i++)
                {
                    int bpIdx = _nodes[i].BlueprintNodeIndex;
                    if (bpIdx >= 0 && bpIdx <= maxBpIdx && _blueprintToDagNodeId[bpIdx] < 0)
                    {
                        _blueprintToDagNodeId[bpIdx] = i;
                    }
                }
                _activeMaxBlueprintIndex = maxBpIdx;
            }

            // Gecis 1: Kenar suzme (aralik disi, self-loop, duplike, >255 derece koruma) ve derece sayimi
            int rawEdgeCount = explicitEdges.Length;
            int validEdgeCount = 0;
            if (rawEdgeCount > 0)
            {
                EnsureFilteredEdgeAndDedupCapacity(rawEdgeCount);
                int stamp = NextDedupStamp();
                uint mask = (uint)(_dedupKeys.Length - 1);

                for (int e = 0; e < rawEdgeCount; e++)
                {
                    DagEdgePair edge = explicitEdges[e];
                    int p = edge.ParentNodeId;
                    int c = edge.ChildNodeId;

                    if ((uint)p >= (uint)n || (uint)c >= (uint)n || p == c)
                    {
                        continue;
                    }

                    if (_nodes[c].PrereqCount >= byte.MaxValue)
                    {
                        continue;
                    }

                    long key = ((long)p << 32) | (uint)c;
                    if (!TryRegisterUniqueEdgeKey(key, stamp, mask))
                    {
                        continue;
                    }

                    _filteredEdges[validEdgeCount++] = edge;
                    _nodes[c].PrereqCount++;
                    _nodes[p].DepCount++;
                }
            }

            // Prefix-sum ofset hesabi (_readyList ve _readyIndexOf gecici yazma imleci olarak 0-GC yeniden kullanilir)
            EnsureCsrEdgeCapacity(validEdgeCount);

            int prereqRunning = 0;
            int depRunning = 0;
            for (int i = 0; i < n; i++)
            {
                ref BlueprintDagNode node = ref _nodes[i];
                node.PrereqOffset = prereqRunning;
                node.DepOffset = depRunning;

                byte inDeg = (byte)node.PrereqCount;
                node.InitialInDegree = inDeg;
                node.RemainingInDegree = inDeg;

                _readyList[i] = prereqRunning;
                _readyIndexOf[i] = depRunning;

                prereqRunning += node.PrereqCount;
                depRunning += node.DepCount;
            }

            // Gecis 2: CSR komsuluk dizilerine dagitim
            for (int e = 0; e < validEdgeCount; e++)
            {
                DagEdgePair edge = _filteredEdges[e];
                int p = edge.ParentNodeId;
                int c = edge.ChildNodeId;

                int depSlot = _readyIndexOf[p];
                _dependentIds[depSlot] = c;
                _readyIndexOf[p] = depSlot + 1;

                int prereqSlot = _readyList[c];
                _prerequisiteIds[prereqSlot] = p;
                _readyList[c] = prereqSlot + 1;
            }

            // Kahn T0 baslangic sinirinin (InitialInDegree == 0) O(N) kurulmasi
            NodeCount = n;
            EdgeCount = validEdgeCount;
            Array.Fill(_readyIndexOf, -1, 0, n);

            for (int i = 0; i < n; i++)
            {
                ref BlueprintDagNode node = ref _nodes[i];
                if (node.InitialInDegree == 0)
                {
                    DagNodeState readyState = GetReadyStateForLayer(node.Layer);
                    node.State = readyState;
                    node.UnlockedTick = 0;
                    AddToReadyList(i, readyState);
                }
            }
        }

        /// <summary>
        /// Standart Kahn sinir gecisi: yalnizca ReadyToDig veya ReadyToBuild durumundaki dugumu Built yapar
        /// ve O(deg(u)) yayilimla RemainingInDegree == 0 olan cocuklari ReadyList'e ekler.
        /// </summary>
        public bool MarkBuilt(int nodeId) => MarkBuilt(nodeId, allowForceFromLocked: false);

        /// <summary>
        /// Dugumu Built durumuna gecirir. allowForceFromLocked == true ise dunya senkronu icin Locked dugumun de
        /// Built olarak isaretlenmesine izin verirken tum RemainingInDegree degismezlerini korur.
        /// </summary>
        public bool MarkBuilt(int nodeId, bool allowForceFromLocked)
        {
            if ((uint)nodeId >= (uint)NodeCount)
            {
                return false;
            }

            ref BlueprintDagNode u = ref _nodes[nodeId];
            if (u.State == DagNodeState.Built)
            {
                return false;
            }

            if (u.State == DagNodeState.Locked && !allowForceFromLocked)
            {
                return false;
            }

            if (u.State == DagNodeState.ReadyToDig || u.State == DagNodeState.ReadyToBuild)
            {
                RemoveFromReadyList(nodeId, u.State);
            }

            u.State = DagNodeState.Built;
            BuiltCount++;
            int tick = ++TickCounter;
            int unlockedNow = 0;

            int depEnd = u.DepOffset + u.DepCount;
            for (int k = u.DepOffset; k < depEnd; k++)
            {
                int childId = _dependentIds[k];
                ref BlueprintDagNode v = ref _nodes[childId];
                if (v.RemainingInDegree > 0)
                {
                    v.RemainingInDegree--;
                }

                if (v.RemainingInDegree == 0 && v.State == DagNodeState.Locked)
                {
                    DagNodeState childReadyState = GetReadyStateForLayer(v.Layer);
                    v.State = childReadyState;
                    v.UnlockedTick = tick;
                    AddToReadyList(childId, childReadyState);
                    unlockedNow++;
                }
            }

            LastUnlockedCount = unlockedNow;
            return true;
        }

        /// <summary>
        /// Simetrik O(deg(u)) geri alma (yikim / balta sokumu / cukur dolumu):
        /// Built dugumu RemainingInDegree == 0 ise Ready durumuna (degilse Locked durumuna) dondurur;
        /// henuz insa edilmemis Ready cocuklarin RemainingInDegree degerini artirip O(1) swap-remove ile tekrar Locked yapar.
        /// </summary>
        public bool MarkUnbuilt(int nodeId)
        {
            if ((uint)nodeId >= (uint)NodeCount)
            {
                return false;
            }

            ref BlueprintDagNode u = ref _nodes[nodeId];
            if (u.State != DagNodeState.Built)
            {
                return false;
            }

            BuiltCount--;
            int tick = ++TickCounter;
            LastUnlockedCount = 0;

            if (u.RemainingInDegree == 0)
            {
                DagNodeState revertedReadyState = GetReadyStateForLayer(u.Layer);
                u.State = revertedReadyState;
                u.UnlockedTick = tick;
                AddToReadyList(nodeId, revertedReadyState);
            }
            else
            {
                u.State = DagNodeState.Locked;
                u.UnlockedTick = -1;
            }

            int depEnd = u.DepOffset + u.DepCount;
            for (int k = u.DepOffset; k < depEnd; k++)
            {
                int childId = _dependentIds[k];
                ref BlueprintDagNode v = ref _nodes[childId];
                if (v.RemainingInDegree < v.InitialInDegree)
                {
                    v.RemainingInDegree++;
                }

                if (v.State == DagNodeState.ReadyToDig || v.State == DagNodeState.ReadyToBuild)
                {
                    RemoveFromReadyList(childId, v.State);
                    v.State = DagNodeState.Locked;
                    v.UnlockedTick = -1;
                }
            }

            return true;
        }

        /// <summary>
        /// Eldeki alete, bakis isinina ve vurus noktasina gore maxDistanceM icindeki en uygun Ready dugumu
        /// O(|ReadyList|) karmasiklik ve 0 B GC ile secer.
        /// </summary>
        public int SelectBestReadyTarget(
            Vector3 aimOrigin,
            Vector3 aimDir,
            Vector3 hitPoint,
            DagRequiredTool heldTool,
            bool allowNonMatchingFallback,
            float maxDistanceM,
            out bool isToolMatch)
        {
            if (ReadyCount == 0 || maxDistanceM <= 0f)
            {
                isToolMatch = false;
                return -1;
            }

            float maxDistSq = maxDistanceM * maxDistanceM;
            float dirLenSq = aimDir.LengthSquared();
            bool hasAimDir = dirLenSq > 1e-8f;
            Vector3 unitDir = hasAimDir ? (aimDir / MathF.Sqrt(dirLenSq)) : Vector3.Zero;

            int bestMatchNodeId = -1;
            float bestMatchCost = float.PositiveInfinity;

            int bestFallbackNodeId = -1;
            float bestFallbackCost = float.PositiveInfinity;

            for (int i = 0; i < ReadyCount; i++)
            {
                int candidateId = _readyList[i];
                ref readonly BlueprintDagNode node = ref _nodes[candidateId];

                Vector3 toNode = node.WorldPosition - aimOrigin;
                float distOriginSq = toNode.LengthSquared();
                if (distOriginSq > maxDistSq)
                {
                    continue;
                }

                bool matchesTool = IsNodeMatchingTool(in node, heldTool);
                if (!matchesTool)
                {
                    if (!allowNonMatchingFallback || bestMatchNodeId >= 0)
                    {
                        continue;
                    }
                }

                float distOrigin = MathF.Sqrt(distOriginSq);
                float hitDist = Vector3.Distance(node.WorldPosition, hitPoint);
                float rayCost = 0f;

                if (hasAimDir)
                {
                    float along = Vector3.Dot(toNode, unitDir);
                    float clampedAlong = along > 0f ? along : 0f;
                    Vector3 closestOnRay = aimOrigin + (unitDir * clampedAlong);
                    float rayDist = Vector3.Distance(node.WorldPosition, closestOnRay);
                    float backwardPenalty = along < 0f ? ((-along * 2.0f) + 2.0f) : 0f;
                    rayCost = (rayDist * 2.0f) + backwardPenalty;
                }

                float totalCost = rayCost + hitDist + (distOrigin * 0.35f);

                if (matchesTool)
                {
                    if (IsBetterCandidate(totalCost, candidateId, bestMatchCost, bestMatchNodeId))
                    {
                        bestMatchCost = totalCost;
                        bestMatchNodeId = candidateId;
                    }
                }
                else
                {
                    if (IsBetterCandidate(totalCost, candidateId, bestFallbackCost, bestFallbackNodeId))
                    {
                        bestFallbackCost = totalCost;
                        bestFallbackNodeId = candidateId;
                    }
                }
            }

            if (bestMatchNodeId >= 0)
            {
                isToolMatch = true;
                return bestMatchNodeId;
            }

            if (allowNonMatchingFallback && bestFallbackNodeId >= 0)
            {
                isToolMatch = false;
                return bestFallbackNodeId;
            }

            isToolMatch = false;
            return -1;
        }

        public ref readonly BlueprintDagNode GetNode(int nodeId)
        {
            if ((uint)nodeId >= (uint)NodeCount)
            {
                throw new ArgumentOutOfRangeException(nameof(nodeId));
            }
            return ref _nodes[nodeId];
        }

        public bool TryGetNode(int nodeId, out BlueprintDagNode node)
        {
            if ((uint)nodeId >= (uint)NodeCount)
            {
                node = default;
                return false;
            }
            node = _nodes[nodeId];
            return true;
        }

        public ReadOnlySpan<int> GetPrerequisites(int nodeId)
        {
            if ((uint)nodeId >= (uint)NodeCount)
            {
                return ReadOnlySpan<int>.Empty;
            }
            ref readonly BlueprintDagNode node = ref _nodes[nodeId];
            return _prerequisiteIds.AsSpan(node.PrereqOffset, node.PrereqCount);
        }

        public ReadOnlySpan<int> GetDependents(int nodeId)
        {
            if ((uint)nodeId >= (uint)NodeCount)
            {
                return ReadOnlySpan<int>.Empty;
            }
            ref readonly BlueprintDagNode node = ref _nodes[nodeId];
            return _dependentIds.AsSpan(node.DepOffset, node.DepCount);
        }

        public bool IsInReadyList(int nodeId) =>
            (uint)nodeId < (uint)NodeCount && _readyIndexOf[nodeId] >= 0;

        public bool TryFindNodeByBlueprintIndex(int blueprintNodeIndex, out int nodeId)
        {
            if (blueprintNodeIndex < 0 || NodeCount == 0)
            {
                nodeId = -1;
                return false;
            }

            if (blueprintNodeIndex <= _activeMaxBlueprintIndex &&
                blueprintNodeIndex < _blueprintToDagNodeId.Length)
            {
                int mapped = _blueprintToDagNodeId[blueprintNodeIndex];
                if (mapped >= 0)
                {
                    nodeId = mapped;
                    return true;
                }
                nodeId = -1;
                return false;
            }

            if (blueprintNodeIndex > DirectBlueprintMapLimit)
            {
                for (int i = 0; i < NodeCount; i++)
                {
                    if (_nodes[i].BlueprintNodeIndex == blueprintNodeIndex)
                    {
                        nodeId = i;
                        return true;
                    }
                }
            }

            nodeId = -1;
            return false;
        }

        public void SetPostNeedsCarpentry(int postDagNodeId, bool needsGroove)
        {
            if ((uint)postDagNodeId >= (uint)NodeCount)
            {
                return;
            }
            _nodes[postDagNodeId].NeedsPostGrooveOrMortise = needsGroove;
        }

        /// <summary>
        /// Verilen direk dugumunun bagimlilari arasinda su anda ReadyToBuild durumunda olan
        /// bir WallLog, FloorBeam veya RidgeOrTieBeam dugumu olup olmadigini O(deg) ve 0-GC ile denetler.
        /// </summary>
        public bool DoesPostHaveReadyCarpentryChild(int postNodeId) =>
            TryGetFirstReadyCarpentryChild(postNodeId, out _);

        public bool TryGetFirstReadyCarpentryChild(int postNodeId, out int childNodeId)
        {
            if ((uint)postNodeId >= (uint)NodeCount)
            {
                childNodeId = -1;
                return false;
            }

            ref readonly BlueprintDagNode post = ref _nodes[postNodeId];
            int depEnd = post.DepOffset + post.DepCount;
            for (int k = post.DepOffset; k < depEnd; k++)
            {
                int depId = _dependentIds[k];
                ref readonly BlueprintDagNode child = ref _nodes[depId];
                if (child.State != DagNodeState.ReadyToBuild)
                {
                    continue;
                }

                if (child.Layer == DagLayer.L2a_WallLog ||
                    child.Layer == DagLayer.L2b_FloorBeamOrPlate ||
                    child.ElementKind == PlanElementKind.WallLog ||
                    child.ElementKind == PlanElementKind.FloorBeam ||
                    child.ElementKind == PlanElementKind.RidgeOrTieBeam)
                {
                    childNodeId = depId;
                    return true;
                }
            }

            childNodeId = -1;
            return false;
        }

        private static DagNodeState GetReadyStateForLayer(DagLayer layer) =>
            layer == DagLayer.L0_FoundationPit ? DagNodeState.ReadyToDig : DagNodeState.ReadyToBuild;

        private static bool IsNodeMatchingTool(in BlueprintDagNode node, DagRequiredTool heldTool)
        {
            if (node.PrimaryTool == heldTool)
            {
                return true;
            }

            if (heldTool == DagRequiredTool.Shovel && node.State == DagNodeState.ReadyToDig)
            {
                return true;
            }

            if (heldTool == DagRequiredTool.AxeCarpentry &&
                (node.Layer == DagLayer.L1_Post || node.ElementKind == PlanElementKind.Post) &&
                node.NeedsPostGrooveOrMortise)
            {
                return true;
            }

            return false;
        }

        private static bool IsBetterCandidate(
            float candidateCost,
            int candidateNodeId,
            float currentBestCost,
            int currentBestNodeId)
        {
            if (currentBestNodeId < 0)
            {
                return true;
            }

            float diff = candidateCost - currentBestCost;
            if (diff < -1e-5f)
            {
                return true;
            }

            if (diff > 1e-5f)
            {
                return false;
            }

            return candidateNodeId < currentBestNodeId;
        }

        private void AddToReadyList(int nodeId, DagNodeState readyState)
        {
            if (_readyIndexOf[nodeId] >= 0)
            {
                return;
            }

            int idx = ReadyCount;
            _readyList[idx] = nodeId;
            _readyIndexOf[nodeId] = idx;
            ReadyCount = idx + 1;

            if (readyState == DagNodeState.ReadyToDig)
            {
                ReadyDigCount++;
            }
            else if (readyState == DagNodeState.ReadyToBuild)
            {
                ReadyBuildCount++;
            }
        }

        private void RemoveFromReadyList(int nodeId, DagNodeState previousReadyState)
        {
            int idx = _readyIndexOf[nodeId];
            if (idx < 0)
            {
                return;
            }

            int lastIdx = ReadyCount - 1;
            if (idx != lastIdx)
            {
                int movedNodeId = _readyList[lastIdx];
                _readyList[idx] = movedNodeId;
                _readyIndexOf[movedNodeId] = idx;
            }

            _readyList[lastIdx] = -1;
            _readyIndexOf[nodeId] = -1;
            ReadyCount = lastIdx;

            if (previousReadyState == DagNodeState.ReadyToDig)
            {
                ReadyDigCount--;
            }
            else if (previousReadyState == DagNodeState.ReadyToBuild)
            {
                ReadyBuildCount--;
            }
        }

        private void EnsureNodeCapacity(int requiredNodes)
        {
            if (requiredNodes <= _nodes.Length)
            {
                return;
            }

            int newCap = NextPowerOfTwo(requiredNodes);
            _nodes = new BlueprintDagNode[newCap];
            _readyList = new int[newCap];
            _readyIndexOf = new int[newCap];
            Array.Fill(_readyIndexOf, -1);
        }

        private void EnsureBlueprintMapCapacity(int requiredLength)
        {
            if (requiredLength <= _blueprintToDagNodeId.Length)
            {
                return;
            }

            int newCap = NextPowerOfTwo(requiredLength);
            _blueprintToDagNodeId = new int[newCap];
            Array.Fill(_blueprintToDagNodeId, -1);
        }

        private void EnsureFilteredEdgeAndDedupCapacity(int rawEdgeCount)
        {
            if (rawEdgeCount > _filteredEdges.Length)
            {
                _filteredEdges = new DagEdgePair[NextPowerOfTwo(rawEdgeCount)];
            }

            int minDedupCap = NextPowerOfTwo(System.Math.Max(16, rawEdgeCount * 2));
            if (minDedupCap > _dedupKeys.Length)
            {
                _dedupKeys = new long[minDedupCap];
                _dedupStamps = new int[minDedupCap];
                _dedupGeneration = 0;
            }
        }

        private void EnsureCsrEdgeCapacity(int validEdgeCount)
        {
            if (validEdgeCount <= _prerequisiteIds.Length)
            {
                return;
            }

            int newCap = NextPowerOfTwo(validEdgeCount);
            _prerequisiteIds = new int[newCap];
            _dependentIds = new int[newCap];
        }

        private int NextDedupStamp()
        {
            int next = ++_dedupGeneration;
            if (next <= 0)
            {
                Array.Clear(_dedupStamps, 0, _dedupStamps.Length);
                next = 1;
                _dedupGeneration = 1;
            }
            return next;
        }

        private bool TryRegisterUniqueEdgeKey(long key, int stamp, uint mask)
        {
            ulong h = (ulong)key * 11400714819323198485UL;
            uint slot = (uint)(h ^ (h >> 32)) & mask;

            while (true)
            {
                if (_dedupStamps[slot] != stamp)
                {
                    _dedupStamps[slot] = stamp;
                    _dedupKeys[slot] = key;
                    return true;
                }

                if (_dedupKeys[slot] == key)
                {
                    return false;
                }

                slot = (slot + 1U) & mask;
            }
        }

        private static int NextPowerOfTwo(int value)
        {
            if (value <= 16)
            {
                return 16;
            }

            uint v = (uint)(value - 1);
            v |= v >> 1;
            v |= v >> 2;
            v |= v >> 4;
            v |= v >> 8;
            v |= v >> 16;
            return (int)(v + 1U);
        }
    }
}
