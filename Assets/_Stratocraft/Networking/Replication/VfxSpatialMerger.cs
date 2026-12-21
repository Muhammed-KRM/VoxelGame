#nullable enable
using System;
using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Stratocraft.Networking.Replication
{
    /// <summary>
    /// Exact 16-Byte wire packet representing all VFX impacts coalesced inside a 4x4x4 m 3D Morton Z-Order bucket
    /// during a 50 ms (3-tick @ 60 Hz) server window with L3 cube-root volumetric radius conservation.
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public readonly struct MergedVfxMortonNetPacket
    {
        public const int ByteSize = 16;

        public readonly ulong MortonCellKey64;         // 8 B: 4x4x4 m 3D Z-Order cell key
        public readonly ushort VfxArchetypeId;         // 2 B
        public readonly ushort MergedCubeRootRadiusCm; // 2 B: R_merged = min(R_max, (sum r_i^3)^(1/3)) [cm]
        public readonly ushort MergedEnergyQuantized;  // 2 B
        public readonly byte CoalescedHitCount;        // 1 B: 1..255 impacts merged
        public readonly byte ElementHazardFlags;       // 1 B

        public MergedVfxMortonNetPacket(
            ulong mortonCellKey64,
            ushort vfxArchetypeId,
            ushort mergedCubeRootRadiusCm,
            ushort mergedEnergyQuantized,
            byte coalescedHitCount,
            byte elementHazardFlags)
        {
            MortonCellKey64 = mortonCellKey64;
            VfxArchetypeId = vfxArchetypeId;
            MergedCubeRootRadiusCm = mergedCubeRootRadiusCm;
            MergedEnergyQuantized = mergedEnergyQuantized;
            CoalescedHitCount = coalescedHitCount;
            ElementHazardFlags = elementHazardFlags;
        }

        public float MergedRadiusMeters => MergedCubeRootRadiusCm * 0.01f;

        public void WriteTo(Span<byte> dst16)
        {
            BinaryPrimitives.WriteUInt64LittleEndian(dst16.Slice(0, 8), MortonCellKey64);
            BinaryPrimitives.WriteUInt16LittleEndian(dst16.Slice(8, 2), VfxArchetypeId);
            BinaryPrimitives.WriteUInt16LittleEndian(dst16.Slice(10, 2), MergedCubeRootRadiusCm);
            BinaryPrimitives.WriteUInt16LittleEndian(dst16.Slice(12, 2), MergedEnergyQuantized);
            dst16[14] = CoalescedHitCount;
            dst16[15] = ElementHazardFlags;
        }

        public static bool TryReadFrom(ReadOnlySpan<byte> src, out MergedVfxMortonNetPacket packet)
        {
            if (src.Length < ByteSize)
            {
                packet = default;
                return false;
            }

            packet = new MergedVfxMortonNetPacket(
                mortonCellKey64: BinaryPrimitives.ReadUInt64LittleEndian(src.Slice(0, 8)),
                vfxArchetypeId: BinaryPrimitives.ReadUInt16LittleEndian(src.Slice(8, 2)),
                mergedCubeRootRadiusCm: BinaryPrimitives.ReadUInt16LittleEndian(src.Slice(10, 2)),
                mergedEnergyQuantized: BinaryPrimitives.ReadUInt16LittleEndian(src.Slice(12, 2)),
                coalescedHitCount: src[14],
                elementHazardFlags: src[15]);
            return true;
        }
    }

    /// <summary>
    /// Zero-GC 50 ms (3 ticks @ 60 Hz) x 4x4x4 m 3D Morton Z-Order VFX coalescer.
    /// Prevents siege spell/battery/catapult volley bursts (200-500 simultaneous impacts) from saturating
    /// client bandwidth or GPU fill-rate while preserving exact L3 volumetric energy:
    /// <c>R_merged = min(MaxRadius, cbrt(sum(r_i^3)))</c>.
    /// </summary>
    public sealed class VfxSpatialMerger
    {
        public const float BucketSideMeters = 4.0f;
        public const float InvBucketSideMeters = 1.0f / BucketSideMeters; // 0.25f
        public const float WindowDurationMs = 50.0f;
        public const int WindowDurationTicks60Hz = 3; // 3 * 16.666 ms = 50.0 ms
        public const float DefaultMaxMergedRadiusMeters = 24.0f;

        private const int CellCoordinateBias = 1 << 20; // Supports +-4,194,304 m world coordinates in 21 bits

        private struct BucketAccumulator
        {
            public bool Occupied;
            public ulong CompositeLookupKey;
            public ulong MortonKey64;
            public ushort VfxArchetypeId;
            public double SumRadiusCubedMeters3;
            public int SumEnergyQuantized;
            public int HitCount;
            public byte CombinedHazardFlags;
        }

        private readonly int _tableMask;
        private readonly BucketAccumulator[] _table;
        private readonly int[] _activeIndices;
        private int _activeBucketCount;
        private float _accumulatedWindowMs;
        private readonly float _maxMergedRadiusMeters;

        public long TotalRawImpactsSubmitted { get; private set; }
        public long TotalMergedPacketsEmitted { get; private set; }

        public int ActiveBucketCount => _activeBucketCount;

        public VfxSpatialMerger(int maxBucketsPowerOfTwo = 1024, float maxMergedRadiusMeters = DefaultMaxMergedRadiusMeters)
        {
            int cap = 64;
            while (cap < maxBucketsPowerOfTwo)
            {
                cap <<= 1;
            }

            _tableMask = cap - 1;
            _table = new BucketAccumulator[cap];
            _activeIndices = new int[cap];
            _maxMergedRadiusMeters = Math.Clamp(maxMergedRadiusMeters, 1.0f, 650.0f);
        }

        /// <summary>
        /// Quantizes a 3D world position into a 4x4x4 m cell and interleaves its 21-bit X, Y, Z coordinates
        /// into a 63-bit Z-Order Morton curve key in O(1) bit operations (0 B GC).
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static ulong EncodeMorton3DCellKey64(Vector3 worldPos)
        {
            int cx = FastFloor(worldPos.X * InvBucketSideMeters) + CellCoordinateBias;
            int cy = FastFloor(worldPos.Y * InvBucketSideMeters) + CellCoordinateBias;
            int cz = FastFloor(worldPos.Z * InvBucketSideMeters) + CellCoordinateBias;

            uint ux = (uint)Math.Clamp(cx, 0, (1 << 21) - 1);
            uint uy = (uint)Math.Clamp(cy, 0, (1 << 21) - 1);
            uint uz = (uint)Math.Clamp(cz, 0, (1 << 21) - 1);

            return SpreadBits3D_21(ux) | (SpreadBits3D_21(uy) << 1) | (SpreadBits3D_21(uz) << 2);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Vector3 DecodeMorton3DCellCenterWorld(ulong mortonKey64)
        {
            int cx = (int)CompactBits3D_21(mortonKey64) - CellCoordinateBias;
            int cy = (int)CompactBits3D_21(mortonKey64 >> 1) - CellCoordinateBias;
            int cz = (int)CompactBits3D_21(mortonKey64 >> 2) - CellCoordinateBias;

            return new Vector3(
                (cx + 0.5f) * BucketSideMeters,
                (cy + 0.5f) * BucketSideMeters,
                (cz + 0.5f) * BucketSideMeters);
        }

        /// <summary>
        /// Submits a raw spell/battery/siege VFX event into the current 50 ms Morton window (0 B GC).
        /// </summary>
        public bool SubmitVfxEvent(
            Vector3 worldPosition,
            ushort vfxArchetypeId,
            float radiusMeters,
            ushort energyQuantized,
            byte elementHazardFlags = 0)
        {
            TotalRawImpactsSubmitted++;

            ulong morton64 = EncodeMorton3DCellKey64(worldPosition);
            ulong lookupKey = morton64 ^ ((ulong)vfxArchetypeId * 0x9E3779B97F4A7C15UL);
            int startSlot = (int)((lookupKey ^ (lookupKey >> 32)) & (ulong)_tableMask);

            float clampedR = Math.Max(0.05f, radiusMeters);
            double rCubed = (double)clampedR * clampedR * clampedR;

            for (int probe = 0; probe <= _tableMask; probe++)
            {
                int slot = (startSlot + probe) & _tableMask;
                ref BucketAccumulator entry = ref _table[slot];

                if (!entry.Occupied)
                {
                    entry = new BucketAccumulator
                    {
                        Occupied = true,
                        CompositeLookupKey = lookupKey,
                        MortonKey64 = morton64,
                        VfxArchetypeId = vfxArchetypeId,
                        SumRadiusCubedMeters3 = rCubed,
                        SumEnergyQuantized = energyQuantized,
                        HitCount = 1,
                        CombinedHazardFlags = elementHazardFlags
                    };
                    _activeIndices[_activeBucketCount++] = slot;
                    return true;
                }

                if (entry.CompositeLookupKey == lookupKey &&
                    entry.MortonKey64 == morton64 &&
                    entry.VfxArchetypeId == vfxArchetypeId)
                {
                    entry.SumRadiusCubedMeters3 += rCubed;
                    entry.SumEnergyQuantized = Math.Min(ushort.MaxValue, entry.SumEnergyQuantized + energyQuantized);
                    entry.HitCount = Math.Min(byte.MaxValue, entry.HitCount + 1);
                    entry.CombinedHazardFlags |= elementHazardFlags;
                    return true;
                }
            }

            return false; // Table saturated
        }

        /// <summary>
        /// Advances the 50 ms merger clock; when &gt;= 50 ms has elapsed and at least one bucket is active,
        /// flushes all coalesced <see cref="MergedVfxMortonNetPacket"/> records into <paramref name="outPackets"/> (0 B GC).
        /// </summary>
        public int AdvanceWindowAndFlushIfReady(float deltaMs, Span<MergedVfxMortonNetPacket> outPackets)
        {
            _accumulatedWindowMs += Math.Max(0.0f, deltaMs);
            if (_accumulatedWindowMs < WindowDurationMs)
            {
                return 0;
            }

            return FlushCurrentWindow(outPackets);
        }

        /// <summary>
        /// Immediately flushes all active Morton buckets into <paramref name="outPackets"/> and resets the 50 ms window (0 B GC).
        /// </summary>
        public int FlushCurrentWindow(Span<MergedVfxMortonNetPacket> outPackets)
        {
            _accumulatedWindowMs = 0.0f;
            if (_activeBucketCount == 0)
            {
                return 0;
            }

            int emitted = 0;
            for (int i = 0; i < _activeBucketCount; i++)
            {
                int slot = _activeIndices[i];
                ref BucketAccumulator entry = ref _table[slot];
                if (entry.Occupied && emitted < outPackets.Length)
                {
                    float cubeRootRadiusM = MathF.Pow((float)entry.SumRadiusCubedMeters3, 1.0f / 3.0f);
                    float clampedRadiusM = Math.Min(_maxMergedRadiusMeters, cubeRootRadiusM);
                    ushort radiusCm = (ushort)Math.Clamp((int)MathF.Round(clampedRadiusM * 100.0f), 1, ushort.MaxValue);

                    outPackets[emitted++] = new MergedVfxMortonNetPacket(
                        entry.MortonKey64,
                        entry.VfxArchetypeId,
                        radiusCm,
                        (ushort)Math.Clamp(entry.SumEnergyQuantized, 0, ushort.MaxValue),
                        (byte)Math.Clamp(entry.HitCount, 1, byte.MaxValue),
                        entry.CombinedHazardFlags);
                }

                entry.Occupied = false;
            }

            _activeBucketCount = 0;
            TotalMergedPacketsEmitted += emitted;
            return emitted;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static ulong SpreadBits3D_21(uint x)
        {
            ulong v = x & 0x1FFFFFu;
            v = (v | (v << 32)) & 0x1F00000000FFFFUL;
            v = (v | (v << 16)) & 0x1F0000FF0000FFUL;
            v = (v | (v << 8)) & 0x100F00F00F00F00FUL;
            v = (v | (v << 4)) & 0x10C30C30C30C30C3UL;
            v = (v | (v << 2)) & 0x1249249249249249UL;
            return v;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static uint CompactBits3D_21(ulong v)
        {
            v &= 0x1249249249249249UL;
            v = (v ^ (v >> 2)) & 0x10C30C30C30C30C3UL;
            v = (v ^ (v >> 4)) & 0x100F00F00F00F00FUL;
            v = (v ^ (v >> 8)) & 0x1F0000FF0000FFUL;
            v = (v ^ (v >> 16)) & 0x1F00000000FFFFUL;
            v = (v ^ (v >> 32)) & 0x1FFFFFUL;
            return (uint)v;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static int FastFloor(float v)
        {
            int i = (int)v;
            return v < i ? i - 1 : i;
        }
    }

    /// <summary>
    /// Alias matching DOK4 naming convention (<c>VfxSpatialMortonMerger</c>) alongside <see cref="VfxSpatialMerger"/>.
    /// </summary>
    public sealed class VfxSpatialMortonMerger
    {
        public readonly VfxSpatialMerger Inner;

        public VfxSpatialMortonMerger(int maxBucketsPowerOfTwo = 1024)
        {
            Inner = new VfxSpatialMerger(maxBucketsPowerOfTwo);
        }
    }
}
