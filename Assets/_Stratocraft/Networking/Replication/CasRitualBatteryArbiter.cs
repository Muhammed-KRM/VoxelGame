#nullable enable
using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;

namespace Stratocraft.Networking.Replication
{
    public enum CasBatteryOutcome : byte
    {
        CommittedSuccess = 0,
        NotFound = 1,
        BusyConcurrentContention = 2,
        AlreadyConsumedOrDismantled = 3,
        TopologyTamperedMismatch = 4,
        InsufficientCharge = 5
    }

    /// <summary>
    /// Exact 32-Byte authoritative charge &amp; Vertical Pole Lock topology record for the 75 physical ritual batteries
    /// (Anayasa Bolum 10.2-10.4).
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct BatteryChargeData
    {
        public const int ByteSize = 32;

        public ulong RootVoxelKey64;      // 8 B
        public ulong PoleTopologyHash64;  // 8 B (< 500 ns FNV-1a signature)
        public int CurrentChargeUnits;    // 4 B
        public int MaxChargeUnits;        // 4 B
        public uint OwnerClanId;          // 4 B
        public byte BatteryArchetypeId;   // 1 B (1..75 canonical ritual batteries)
        public byte TierLevel;            // 1 B
        public ushort CommitVersion16;    // 2 B
    }

    /// <summary>
    /// Two-Phase <see cref="Interlocked.CompareExchange(ref int, int, int)"/> Zero-Trust arbiter over the 75 physical
    /// ritual batteries. Eliminates multiplayer charge/item duplication exploits under concurrent multi-threaded
    /// or simultaneous multi-client discharge and dismantle attempts with 0 B steady-state GC.
    /// </summary>
    public sealed class CasRitualBatteryArbiter
    {
        public const int CanonicalBatteryArchetypeCount = 75;

        private const int LockStateFree = 0;
        private const int LockStateConsumed = -1;

        private readonly int _capacity;
        private readonly bool[] _occupied;
        private readonly int[] _lockStates;
        private readonly BatteryChargeData[] _records;
        private readonly object _registrationLock = new object();
        private int _nextTxCounter = 1;

        public long TotalCommittedDischarges { get; private set; }
        public long TotalCommittedDismantles { get; private set; }
        public long TotalContentionRejections { get; private set; }

        public CasRitualBatteryArbiter(int maxActiveWorldBatteries = 1024)
        {
            _capacity = Math.Max(CanonicalBatteryArchetypeCount, maxActiveWorldBatteries);
            _occupied = new bool[_capacity];
            _lockStates = new int[_capacity];
            _records = new BatteryChargeData[_capacity];
        }

        /// <summary>
        /// Sub-500 ns 64-bit FNV-1a Vertical Pole Lock topology hash over multiblock voxel values (0 B GC).
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static ulong ComputeVerticalPoleFnv1aHash64(ReadOnlySpan<uint> verticalPoleVoxels, byte batteryArchetypeId)
        {
            ulong hash = 14695981039346656037UL;
            hash ^= batteryArchetypeId;
            hash *= 1099511628211UL;

            for (int i = 0; i < verticalPoleVoxels.Length; i++)
            {
                uint v = verticalPoleVoxels[i];
                hash ^= (byte)v;
                hash *= 1099511628211UL;
                hash ^= (byte)(v >> 8);
                hash *= 1099511628211UL;
                hash ^= (byte)(v >> 16);
                hash *= 1099511628211UL;
                hash ^= (byte)(v >> 24);
                hash *= 1099511628211UL;
            }

            return hash == 0UL ? 1UL : hash;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static ulong PackRootVoxelKey64(int worldVoxelX, int worldVoxelY, int worldVoxelZ)
        {
            ulong ux = (ulong)(worldVoxelX & 0x1FFFFF); // 21 bits
            ulong uy = (ulong)(worldVoxelY & 0xFFFF);   // 16 bits
            ulong uz = (ulong)(worldVoxelZ & 0x1FFFFF); // 21 bits
            return ux | (uy << 21) | (uz << 37) | (1UL << 62);
        }

        /// <summary>
        /// Registers or resets a physical ritual battery slot on the authoritative server.
        /// </summary>
        public int RegisterBattery(
            ulong rootVoxelKey64,
            byte batteryArchetypeId,
            int initialChargeUnits,
            int maxChargeUnits,
            uint ownerClanId,
            ReadOnlySpan<uint> verticalPoleVoxels,
            byte tierLevel = 1)
        {
            byte clampedArchetype = (byte)Math.Clamp((int)batteryArchetypeId, 1, CanonicalBatteryArchetypeCount);
            ulong topoHash = ComputeVerticalPoleFnv1aHash64(verticalPoleVoxels, clampedArchetype);

            lock (_registrationLock)
            {
                int freeSlot = -1;
                for (int i = 0; i < _capacity; i++)
                {
                    if (_occupied[i] && _records[i].RootVoxelKey64 == rootVoxelKey64)
                    {
                        freeSlot = i;
                        break;
                    }
                    if (!_occupied[i] && freeSlot < 0)
                    {
                        freeSlot = i;
                    }
                }

                if (freeSlot < 0)
                {
                    return -1;
                }

                _records[freeSlot] = new BatteryChargeData
                {
                    RootVoxelKey64 = rootVoxelKey64,
                    PoleTopologyHash64 = topoHash,
                    CurrentChargeUnits = Math.Clamp(initialChargeUnits, 0, maxChargeUnits),
                    MaxChargeUnits = Math.Max(1, maxChargeUnits),
                    OwnerClanId = ownerClanId,
                    BatteryArchetypeId = clampedArchetype,
                    TierLevel = tierLevel,
                    CommitVersion16 = 1
                };
                Volatile.Write(ref _lockStates[freeSlot], LockStateFree);
                _occupied[freeSlot] = true;
                return freeSlot;
            }
        }

        /// <summary>
        /// Executes a Two-Phase atomic CAS transaction (<c>Phase 1: Interlocked.CompareExchange reservation</c> -&gt;
        /// <c>Phase 2: FNV-1a topology &amp; charge check + atomic commit/consume</c>) so concurrent players/threads
        /// can NEVER duplicate a one-shot dismantle harvest or over-drain battery energy!
        /// </summary>
        public CasBatteryOutcome TryExecuteTwoPhaseAtomicAction(
            int batterySlotIndex,
            ReadOnlySpan<uint> liveVerticalPoleVoxels,
            int requestedChargeUnits,
            bool consumeAndDismantleOnSuccess,
            out int grantedChargeOrItemYield,
            out ushort newCommitVersion)
        {
            grantedChargeOrItemYield = 0;
            newCommitVersion = 0;

            if ((uint)batterySlotIndex >= (uint)_capacity || !_occupied[batterySlotIndex])
            {
                return CasBatteryOutcome.NotFound;
            }

            // Allocate positive non-zero transaction token
            int txId = Interlocked.Increment(ref _nextTxCounter) & 0x7FFFFFFF;
            if (txId == 0)
            {
                txId = 1;
            }

            // PHASE 1: Lock-Free Atomic Reservation via Interlocked.CompareExchange
            int priorState = Interlocked.CompareExchange(ref _lockStates[batterySlotIndex], txId, LockStateFree);
            if (priorState == LockStateConsumed)
            {
                return CasBatteryOutcome.AlreadyConsumedOrDismantled;
            }
            if (priorState != LockStateFree)
            {
                TotalContentionRejections++;
                return CasBatteryOutcome.BusyConcurrentContention;
            }

            // PHASE 2: Exclusive Ownership Section — Validate FNV-1a Vertical Pole Topology & Charge, then Commit or Rollback
            int releaseState = LockStateFree;
            try
            {
                ref BatteryChargeData rec = ref _records[batterySlotIndex];
                ulong liveHash = ComputeVerticalPoleFnv1aHash64(liveVerticalPoleVoxels, rec.BatteryArchetypeId);
                if (liveHash != rec.PoleTopologyHash64)
                {
                    return CasBatteryOutcome.TopologyTamperedMismatch;
                }

                if (consumeAndDismantleOnSuccess)
                {
                    if (rec.CurrentChargeUnits < requestedChargeUnits)
                    {
                        return CasBatteryOutcome.InsufficientCharge;
                    }

                    grantedChargeOrItemYield = Math.Max(1, rec.CurrentChargeUnits);
                    rec.CurrentChargeUnits = 0;
                    rec.CommitVersion16++;
                    newCommitVersion = rec.CommitVersion16;
                    releaseState = LockStateConsumed; // Permanently terminal: no second thread can ever harvest!
                    TotalCommittedDismantles++;
                    return CasBatteryOutcome.CommittedSuccess;
                }
                else
                {
                    if (requestedChargeUnits <= 0 || rec.CurrentChargeUnits < requestedChargeUnits)
                    {
                        return CasBatteryOutcome.InsufficientCharge;
                    }

                    rec.CurrentChargeUnits -= requestedChargeUnits;
                    rec.CommitVersion16++;
                    newCommitVersion = rec.CommitVersion16;
                    grantedChargeOrItemYield = requestedChargeUnits;
                    releaseState = rec.CurrentChargeUnits == 0 && requestedChargeUnits == rec.MaxChargeUnits
                        ? LockStateFree
                        : LockStateFree;
                    TotalCommittedDischarges++;
                    return CasBatteryOutcome.CommittedSuccess;
                }
            }
            finally
            {
                Volatile.Write(ref _lockStates[batterySlotIndex], releaseState);
            }
        }

        public bool TryReadSnapshot(int batterySlotIndex, out BatteryChargeData snapshot, out bool isConsumed)
        {
            if ((uint)batterySlotIndex >= (uint)_capacity || !_occupied[batterySlotIndex])
            {
                snapshot = default;
                isConsumed = false;
                return false;
            }

            isConsumed = Volatile.Read(ref _lockStates[batterySlotIndex]) == LockStateConsumed;
            snapshot = _records[batterySlotIndex];
            return true;
        }
    }

    /// <summary>
    /// Alias matching DOK4 naming convention (<c>RitualBatteryCasLockTable</c>) alongside <see cref="CasRitualBatteryArbiter"/>.
    /// </summary>
    public sealed class RitualBatteryCasLockTable
    {
        public readonly CasRitualBatteryArbiter Inner;

        public RitualBatteryCasLockTable(int maxActiveWorldBatteries = 1024)
        {
            Inner = new CasRitualBatteryArbiter(maxActiveWorldBatteries);
        }
    }
}
