#nullable enable
using System;
using System.Runtime.CompilerServices;

namespace Stratocraft.Networking.Replication
{
    public enum AoiReplicationTier : byte
    {
        Tier0Melee60Hz = 0,
        Tier1Medium20Hz = 1,
        Tier2Far5Hz = 2,
        Tier3Culled0Hz = 3
    }

    /// <summary>
    /// Concentric 60 / 20 / 5 / 0 Hz Spatial Area-of-Interest (AOI) 32x32 m hash grid index with:
    /// - +12 m exit hysteresis buffer preventing boundary Spawn/Despawn thrashing,
    /// - Dynamic Siege AOI Contraction when &gt; 96 players are active (160 m -&gt; 96 m outer ring),
    /// - 14 B <see cref="SwarmAnchorNetPacket"/> pet/mob army indexing,
    /// - 1 Hz <see cref="AtmosphereAoiSyncPacket"/> phase-shifted scheduling,
    /// - Zero steady-state GC allocations (flat SoA bucket linked lists + bitmask visibility matrix).
    /// </summary>
    public sealed class SpatialAoiGrid
    {
        public const float CellSideMeters = 32.0f;
        public const float InvCellSideMeters = 1.0f / CellSideMeters;

        // Normal radii (<= 96 online players)
        public const float NormalTier0RadiusM = 25.0f;
        public const float NormalTier1RadiusM = 64.0f;
        public const float NormalTier2EnterRadiusM = 160.0f;
        public const float HysteresisMarginM = 12.0f;
        public const float NormalTier2ExitRadiusM = NormalTier2EnterRadiusM + HysteresisMarginM; // 172 m

        // Dynamic Siege Contraction radii (> 96 online players)
        public const int SiegePlayerThreshold = 96;
        public const float SiegeTier0RadiusM = 20.0f;
        public const float SiegeTier1RadiusM = 48.0f;
        public const float SiegeTier2EnterRadiusM = 96.0f;
        public const float SiegeTier2ExitRadiusM = SiegeTier2EnterRadiusM + HysteresisMarginM; // 108 m

        private readonly int _maxEntities;
        private readonly int _hashBucketMask;
        private readonly int[] _bucketHeads;
        private readonly int[] _nextInBucket;

        private readonly bool[] _entityActive;
        private readonly float[] _posX;
        private readonly float[] _posY;
        private readonly float[] _posZ;
        private readonly int[] _entityCellX;
        private readonly int[] _entityCellZ;

        // Bitset tracking whether Observer i currently considers Target j inside its AOI (for +12 m hysteresis)
        private readonly int _wordsPerObserver;
        private readonly ulong[] _observerVisibilityBitset;

        // Swarm anchors (pets / Blood Moon hordes) indexed separately in same 32x32 m hash grid
        private readonly int _maxSwarmGroups;
        private readonly int[] _swarmBucketHeads;
        private readonly int[] _swarmNextInBucket;
        private readonly bool[] _swarmActive;
        private readonly SwarmAnchorNetPacket[] _swarmPackets;
        private readonly float[] _swarmWorldX;
        private readonly float[] _swarmWorldY;
        private readonly float[] _swarmWorldZ;
        private readonly int[] _swarmCellX;
        private readonly int[] _swarmCellZ;
        private readonly int[] _activeSwarmIndices;

        public int ActivePlayerCount { get; private set; }
        public int ActiveSwarmGroupCount { get; private set; }
        public bool IsSiegeContractionActive => ActivePlayerCount > SiegePlayerThreshold;

        // Telemetry counters updated during AOI queries (0 B GC)
        public long LastTickTotalCandidatePairs { get; private set; }
        public long LastTickCulledOutsideAoiPairs { get; private set; }
        public long LastTickCulledByFrequencyPairs { get; private set; }
        public long LastTickEmittedPairs { get; private set; }

        public float LastTickAoiCullingPercent
        {
            get
            {
                long total = LastTickTotalCandidatePairs;
                if (total <= 0)
                {
                    return 0.0f;
                }
                long culled = LastTickCulledOutsideAoiPairs + LastTickCulledByFrequencyPairs;
                return (float)((culled * 100.0) / total);
            }
        }

        public SpatialAoiGrid(int maxEntities = 1280, int maxSwarmGroups = 512, int hashBucketPowerOfTwo = 4096)
        {
            _maxEntities = Math.Max(32, maxEntities);
            int buckets = 256;
            while (buckets < hashBucketPowerOfTwo)
            {
                buckets <<= 1;
            }
            _hashBucketMask = buckets - 1;

            _bucketHeads = new int[buckets];
            Array.Fill(_bucketHeads, -1);
            _nextInBucket = new int[_maxEntities];

            _entityActive = new bool[_maxEntities];
            _posX = new float[_maxEntities];
            _posY = new float[_maxEntities];
            _posZ = new float[_maxEntities];
            _entityCellX = new int[_maxEntities];
            _entityCellZ = new int[_maxEntities];

            _wordsPerObserver = (_maxEntities + 63) >> 6;
            _observerVisibilityBitset = new ulong[_maxEntities * _wordsPerObserver];

            _maxSwarmGroups = Math.Max(16, maxSwarmGroups);
            _swarmBucketHeads = new int[buckets];
            Array.Fill(_swarmBucketHeads, -1);
            _swarmNextInBucket = new int[_maxSwarmGroups];
            _swarmActive = new bool[_maxSwarmGroups];
            _swarmPackets = new SwarmAnchorNetPacket[_maxSwarmGroups];
            _swarmWorldX = new float[_maxSwarmGroups];
            _swarmWorldY = new float[_maxSwarmGroups];
            _swarmWorldZ = new float[_maxSwarmGroups];
            _swarmCellX = new int[_maxSwarmGroups];
            _swarmCellZ = new int[_maxSwarmGroups];
            _activeSwarmIndices = new int[_maxSwarmGroups];
        }

        public void BeginTickRebuild()
        {
            Array.Fill(_bucketHeads, -1);
            Array.Clear(_entityActive, 0, _maxEntities);
            ActivePlayerCount = 0;

            Array.Fill(_swarmBucketHeads, -1);
            Array.Clear(_swarmActive, 0, _maxSwarmGroups);
            ActiveSwarmGroupCount = 0;

            LastTickTotalCandidatePairs = 0;
            LastTickCulledOutsideAoiPairs = 0;
            LastTickCulledByFrequencyPairs = 0;
            LastTickEmittedPairs = 0;
        }

        public void ResetTelemetryCounters()
        {
            LastTickTotalCandidatePairs = 0;
            LastTickCulledOutsideAoiPairs = 0;
            LastTickCulledByFrequencyPairs = 0;
            LastTickEmittedPairs = 0;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void InsertEntity(ushort entityNetId, float worldX, float worldY, float worldZ)
        {
            if (entityNetId >= _maxEntities)
            {
                return;
            }

            _entityActive[entityNetId] = true;
            _posX[entityNetId] = worldX;
            _posY[entityNetId] = worldY;
            _posZ[entityNetId] = worldZ;
            ActivePlayerCount++;

            int cellX = FastFloor(worldX * InvCellSideMeters);
            int cellZ = FastFloor(worldZ * InvCellSideMeters);
            _entityCellX[entityNetId] = cellX;
            _entityCellZ[entityNetId] = cellZ;
            int bucket = HashCell(cellX, cellZ);

            _nextInBucket[entityNetId] = _bucketHeads[bucket];
            _bucketHeads[bucket] = entityNetId;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void InsertSwarmGroup(int swarmGroupIndex, in SwarmAnchorNetPacket packet)
        {
            if ((uint)swarmGroupIndex >= (uint)_maxSwarmGroups)
            {
                return;
            }

            (float wx, float wy, float wz) = packet.DecodeWorldAnchor();
            _swarmActive[swarmGroupIndex] = true;
            _swarmPackets[swarmGroupIndex] = packet;
            _swarmWorldX[swarmGroupIndex] = wx;
            _swarmWorldY[swarmGroupIndex] = wy;
            _swarmWorldZ[swarmGroupIndex] = wz;
            _activeSwarmIndices[ActiveSwarmGroupCount] = swarmGroupIndex;
            ActiveSwarmGroupCount++;

            int cellX = FastFloor(wx * InvCellSideMeters);
            int cellZ = FastFloor(wz * InvCellSideMeters);
            _swarmCellX[swarmGroupIndex] = cellX;
            _swarmCellZ[swarmGroupIndex] = cellZ;
            int bucket = HashCell(cellX, cellZ);

            _swarmNextInBucket[swarmGroupIndex] = _swarmBucketHeads[bucket];
            _swarmBucketHeads[bucket] = swarmGroupIndex;
        }

        public void ClearObserverVisibility(ushort observerNetId)
        {
            if (observerNetId >= _maxEntities)
            {
                return;
            }

            Array.Clear(_observerVisibilityBitset, observerNetId * _wordsPerObserver, _wordsPerObserver);
        }

        /// <summary>
        /// Evaluates concentric tier + +12 m hysteresis + dynamic siege contraction for a single pair.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public AoiReplicationTier EvaluatePairTierAndUpdateHysteresis(
            ushort observerNetId,
            ushort targetNetId,
            float distanceSq,
            bool siegeContraction)
        {
            float r0 = siegeContraction ? SiegeTier0RadiusM : NormalTier0RadiusM;
            float r1 = siegeContraction ? SiegeTier1RadiusM : NormalTier1RadiusM;
            float r2Enter = siegeContraction ? SiegeTier2EnterRadiusM : NormalTier2EnterRadiusM;
            float r2Exit = siegeContraction ? SiegeTier2ExitRadiusM : NormalTier2ExitRadiusM;

            bool wasVisible = IsVisibilityBitSet(observerNetId, targetNetId);
            float outerCutoff = wasVisible ? r2Exit : r2Enter;

            if (distanceSq > outerCutoff * outerCutoff)
            {
                if (wasVisible)
                {
                    ClearVisibilityBit(observerNetId, targetNetId);
                }
                return AoiReplicationTier.Tier3Culled0Hz;
            }

            if (!wasVisible)
            {
                SetVisibilityBit(observerNetId, targetNetId);
            }

            if (distanceSq <= r0 * r0)
            {
                return AoiReplicationTier.Tier0Melee60Hz;
            }

            if (distanceSq <= r1 * r1)
            {
                return AoiReplicationTier.Tier1Medium20Hz;
            }

            return AoiReplicationTier.Tier2Far5Hz;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool ShouldEmitForTierAtTick(AoiReplicationTier tier, uint serverTick60Hz, ushort targetNetId)
        {
            if (tier == AoiReplicationTier.Tier3Culled0Hz)
            {
                return false;
            }

            if (tier == AoiReplicationTier.Tier0Melee60Hz)
            {
                return true;
            }

            uint phase = serverTick60Hz + (targetNetId * 7u);
            if (tier == AoiReplicationTier.Tier1Medium20Hz)
            {
                return (phase % 3u) == 0u;
            }

            return (phase % 12u) == 0u;
        }

        /// <summary>
        /// Collects all target entity NetIds that must replicate to <paramref name="observerNetId"/> on
        /// <paramref name="serverTick60Hz"/> using O(local_cells) 32x32 m neighborhood lookup (0 B GC).
        /// Also updates exact culling metrics against total online population!
        /// </summary>
        public int QueryEntitiesToReplicateForObserver(
            ushort observerNetId,
            uint serverTick60Hz,
            Span<ushort> outTargetNetIds,
            Span<AoiReplicationTier> outTargetTiers)
        {
            if (observerNetId >= _maxEntities || !_entityActive[observerNetId])
            {
                return 0;
            }

            int candidateOthers = Math.Max(0, ActivePlayerCount - 1);
            LastTickTotalCandidatePairs += candidateOthers;

            bool siege = IsSiegeContractionActive;
            float maxSearchRadius = siege ? SiegeTier2ExitRadiusM : NormalTier2ExitRadiusM;
            int cellRadius = (int)MathF.Ceiling(maxSearchRadius * InvCellSideMeters);

            float ox = _posX[observerNetId];
            float oy = _posY[observerNetId];
            float oz = _posZ[observerNetId];
            int centerCellX = FastFloor(ox * InvCellSideMeters);
            int centerCellZ = FastFloor(oz * InvCellSideMeters);

            int emitted = 0;
            int inAoiNotEmitted = 0;
            int maxOut = Math.Min(outTargetNetIds.Length, outTargetTiers.Length);

            for (int dz = -cellRadius; dz <= cellRadius; dz++)
            {
                int cz = centerCellZ + dz;
                for (int dx = -cellRadius; dx <= cellRadius; dx++)
                {
                    int cx = centerCellX + dx;
                    int bucket = HashCell(cx, cz);
                    int cur = _bucketHeads[bucket];

                    while (cur >= 0)
                    {
                        ushort targetId = (ushort)cur;
                        cur = _nextInBucket[cur];

                        if (targetId == observerNetId || !_entityActive[targetId])
                        {
                            continue;
                        }

                        // Guard against hash collisions from distant cells sharing the same bucket index
                        if (_entityCellX[targetId] != cx || _entityCellZ[targetId] != cz)
                        {
                            continue;
                        }

                        float ddx = _posX[targetId] - ox;
                        float ddy = _posY[targetId] - oy;
                        float ddz = _posZ[targetId] - oz;
                        float distSq = (ddx * ddx) + (ddy * ddy) + (ddz * ddz);

                        AoiReplicationTier tier = EvaluatePairTierAndUpdateHysteresis(observerNetId, targetId, distSq, siege);
                        if (tier == AoiReplicationTier.Tier3Culled0Hz)
                        {
                            continue;
                        }

                        if (ShouldEmitForTierAtTick(tier, serverTick60Hz, targetId))
                        {
                            if (emitted < maxOut)
                            {
                                outTargetNetIds[emitted] = targetId;
                                outTargetTiers[emitted] = tier;
                                emitted++;
                            }
                        }
                        else
                        {
                            inAoiNotEmitted++;
                        }
                    }
                }
            }

            int totalInAoi = emitted + inAoiNotEmitted;
            int outsideAoi = Math.Max(0, candidateOthers - totalInAoi);
            LastTickCulledOutsideAoiPairs += outsideAoi;
            LastTickCulledByFrequencyPairs += inAoiNotEmitted;
            LastTickEmittedPairs += emitted;

            return emitted;
        }

        /// <summary>
        /// Collects 14-Byte <see cref="SwarmAnchorNetPacket"/> records within the observer's AOI at 5 Hz (0 B GC).
        /// </summary>
        public int QuerySwarmAnchorsForObserver(
            ushort observerNetId,
            uint serverTick60Hz,
            Span<SwarmAnchorNetPacket> outSwarmPackets)
        {
            if (observerNetId >= _maxEntities || !_entityActive[observerNetId] || ActiveSwarmGroupCount == 0)
            {
                return 0;
            }

            // Fast-path when total active swarm groups <= 64: phase-filter first (~2-5 groups active on this 5 Hz tick!),
            // avoiding 81 hash-bucket probes per observer!
            if (ActiveSwarmGroupCount <= 64)
            {
                bool siegeFast = IsSiegeContractionActive;
                float maxR = siegeFast ? SiegeTier2EnterRadiusM : NormalTier2EnterRadiusM;
                float maxRSq = maxR * maxR;
                float obsX = _posX[observerNetId];
                float obsY = _posY[observerNetId];
                float obsZ = _posZ[observerNetId];
                int outCount = 0;

                for (int i = 0; i < ActiveSwarmGroupCount; i++)
                {
                    int sIdx = _activeSwarmIndices[i];
                    if (((serverTick60Hz + ((uint)sIdx * 11u)) % 12u) != 0u)
                    {
                        continue;
                    }

                    float dx = _swarmWorldX[sIdx] - obsX;
                    float dy = _swarmWorldY[sIdx] - obsY;
                    float dz = _swarmWorldZ[sIdx] - obsZ;
                    if ((dx * dx) + (dy * dy) + (dz * dz) <= maxRSq && outCount < outSwarmPackets.Length)
                    {
                        outSwarmPackets[outCount++] = _swarmPackets[sIdx];
                    }
                }

                return outCount;
            }

            bool siege = IsSiegeContractionActive;
            float maxRadius = siege ? SiegeTier2EnterRadiusM : NormalTier2EnterRadiusM;
            float maxRadiusSq = maxRadius * maxRadius;
            int cellRadius = (int)MathF.Ceiling(maxRadius * InvCellSideMeters);

            float ox = _posX[observerNetId];
            float oy = _posY[observerNetId];
            float oz = _posZ[observerNetId];
            int centerCellX = FastFloor(ox * InvCellSideMeters);
            int centerCellZ = FastFloor(oz * InvCellSideMeters);

            int written = 0;
            for (int dz = -cellRadius; dz <= cellRadius; dz++)
            {
                int cz = centerCellZ + dz;
                for (int dx = -cellRadius; dx <= cellRadius; dx++)
                {
                    int cx = centerCellX + dx;
                    int bucket = HashCell(cx, cz);
                    int cur = _swarmBucketHeads[bucket];

                    while (cur >= 0)
                    {
                        int swarmIdx = cur;
                        cur = _swarmNextInBucket[cur];
                        if (!_swarmActive[swarmIdx])
                        {
                            continue;
                        }

                        if (((serverTick60Hz + ((uint)swarmIdx * 11u)) % 12u) != 0u)
                        {
                            continue;
                        }

                        if (_swarmCellX[swarmIdx] != cx || _swarmCellZ[swarmIdx] != cz)
                        {
                            continue;
                        }

                        float ddx = _swarmWorldX[swarmIdx] - ox;
                        float ddy = _swarmWorldY[swarmIdx] - oy;
                        float ddz = _swarmWorldZ[swarmIdx] - oz;
                        if ((ddx * ddx) + (ddy * ddy) + (ddz * ddz) <= maxRadiusSq && written < outSwarmPackets.Length)
                        {
                            outSwarmPackets[written++] = _swarmPackets[swarmIdx];
                        }
                    }
                }
            }

            return written;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool IsEntityCurrentlyVisibleTo(ushort observerNetId, ushort targetNetId)
        {
            return IsVisibilityBitSet(observerNetId, targetNetId);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void MaskObserverBaselinesWithVisibility(ushort observerNetId, Span<ulong> observerBaselineWords)
        {
            if (observerNetId >= _maxEntities)
            {
                return;
            }

            int baseIdx = observerNetId * _wordsPerObserver;
            int count = Math.Min(_wordsPerObserver, observerBaselineWords.Length);
            for (int w = 0; w < count; w++)
            {
                ulong visMask = _observerVisibilityBitset[baseIdx + w];
                if (w == (observerNetId >> 6))
                {
                    visMask |= 1UL << (observerNetId & 63); // Keep observer's own self-reconciliation baseline bit!
                }
                observerBaselineWords[w] &= visMask;
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private bool IsVisibilityBitSet(ushort observerNetId, ushort targetNetId)
        {
            int idx = (observerNetId * _wordsPerObserver) + (targetNetId >> 6);
            return (_observerVisibilityBitset[idx] & (1UL << (targetNetId & 63))) != 0UL;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private void SetVisibilityBit(ushort observerNetId, ushort targetNetId)
        {
            int idx = (observerNetId * _wordsPerObserver) + (targetNetId >> 6);
            _observerVisibilityBitset[idx] |= 1UL << (targetNetId & 63);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private void ClearVisibilityBit(ushort observerNetId, ushort targetNetId)
        {
            int idx = (observerNetId * _wordsPerObserver) + (targetNetId >> 6);
            _observerVisibilityBitset[idx] &= ~(1UL << (targetNetId & 63));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private int HashCell(int cellX, int cellZ)
        {
            unchecked
            {
                uint h = ((uint)cellX * 73856093u) ^ ((uint)cellZ * 19349663u);
                return (int)(h & (uint)_hashBucketMask);
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static int FastFloor(float v)
        {
            int i = (int)v;
            return v < i ? i - 1 : i;
        }
    }

    /// <summary>
    /// Alias matching DOK4 naming convention (<c>SpatialAoiGridIndex</c>) alongside <see cref="SpatialAoiGrid"/>.
    /// </summary>
    public sealed class SpatialAoiGridIndex
    {
        public readonly SpatialAoiGrid Inner;

        public SpatialAoiGridIndex(int maxEntities = 1280, int maxSwarmGroups = 512)
        {
            Inner = new SpatialAoiGrid(maxEntities, maxSwarmGroups);
        }
    }
}
