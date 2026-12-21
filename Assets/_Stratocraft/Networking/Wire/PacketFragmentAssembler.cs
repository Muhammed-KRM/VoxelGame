#nullable enable
using System;
using Stratocraft.Networking.Transport;

namespace Stratocraft.Networking.Wire
{
    /// <summary>
    /// Zero-GC MTU-safe (1,200 Byte) payload fragmentation and pre-allocated slot reassembly engine
    /// supporting payloads up to ~299 KB (254 fragments x 1,178 B) for LZ4 voxel chunks, WorldRulesConfig,
    /// and Zero-Trust mod manifests.
    /// </summary>
    public sealed class PacketFragmentAssembler
    {
        public const int MaxFragmentsPerMessage = 254;
        public const int MaxFragmentDataBytes = StratocraftWireProtocol.MaxFragmentSlicePayloadBytes; // 1178 B
        public const int MaxReassembledBytes = MaxFragmentsPerMessage * MaxFragmentDataBytes; // 299,212 B

        private struct ReassemblySlot
        {
            public bool Active;
            public uint MessageId;
            public WireMessageKind Kind;
            public TransportChannel Channel;
            public byte FragmentCount;
            public int ReceivedFragmentCount;
            public int TotalAccumulatedBytes;
            public int LastFragmentByteLength;
            public bool HasLastFragment;
            public double LastTouchTimeMs;
            public ulong ReceivedMask0; // Fragments 0..63
            public ulong ReceivedMask1; // Fragments 64..127
            public ulong ReceivedMask2; // Fragments 128..191
            public ulong ReceivedMask3; // Fragments 192..255
        }

        private readonly int _maxConcurrentMessages;
        private readonly int _maxBytesPerSlot;
        private readonly ReassemblySlot[] _slots;
        private readonly byte[] _reassemblySlab;
        private uint _nextMessageId = 1;

        public long TotalFragmentsEmitted { get; private set; }
        public long TotalMessagesReassembled { get; private set; }

        public PacketFragmentAssembler(int maxConcurrentMessages = 8, int maxBytesPerSlot = 131072)
        {
            _maxConcurrentMessages = Math.Max(2, maxConcurrentMessages);
            _maxBytesPerSlot = Math.Clamp(maxBytesPerSlot, 4096, MaxReassembledBytes);
            _slots = new ReassemblySlot[_maxConcurrentMessages];
            _reassemblySlab = new byte[_maxConcurrentMessages * _maxBytesPerSlot];
        }

        public uint AllocateNextMessageId()
        {
            uint id = _nextMessageId++;
            if (_nextMessageId == 0)
            {
                _nextMessageId = 1;
            }
            return id;
        }

        /// <summary>
        /// Computes how many MTU-safe (&lt;= 1,200 B outer datagram) fragments are needed for <paramref name="totalPayloadBytes"/>.
        /// Note: Reliable channel prefixes 2 bytes for ReliableSeq, so effective fragment body slice is 1,176 B.
        /// </summary>
        public static int ComputeFragmentCount(int totalPayloadBytes, int maxSliceBytes = MaxFragmentDataBytes - 2)
        {
            if (totalPayloadBytes <= 0 || maxSliceBytes <= 0)
            {
                return 0;
            }

            int count = (totalPayloadBytes + maxSliceBytes - 1) / maxSliceBytes;
            return count <= MaxFragmentsPerMessage ? count : -1;
        }

        /// <summary>
        /// Writes a single fragment [FragmentHeader: 6B][SliceBytes] into <paramref name="dstFragmentPayload"/> (0 B GC).
        /// </summary>
        public int EncodeSingleFragmentPayload(
            uint messageId,
            byte fragmentIndex,
            byte fragmentCount,
            ReadOnlySpan<byte> fullMessage,
            Span<byte> dstFragmentPayload,
            int maxSliceBytes = MaxFragmentDataBytes - 2)
        {
            if (fragmentCount == 0 || fragmentIndex >= fragmentCount || maxSliceBytes <= 0)
            {
                return -1;
            }

            int sliceOffset = fragmentIndex * maxSliceBytes;
            if (sliceOffset >= fullMessage.Length)
            {
                return -1;
            }

            int sliceLen = Math.Min(maxSliceBytes, fullMessage.Length - sliceOffset);
            int totalOut = FragmentHeader.ByteSize + sliceLen;
            if (dstFragmentPayload.Length < totalOut)
            {
                return -1;
            }

            var fHeader = new FragmentHeader(messageId, fragmentIndex, fragmentCount);
            StratocraftWireProtocol.WriteFragmentHeader(dstFragmentPayload, in fHeader);
            fullMessage.Slice(sliceOffset, sliceLen).CopyTo(dstFragmentPayload.Slice(FragmentHeader.ByteSize, sliceLen));
            TotalFragmentsEmitted++;
            return totalOut;
        }

        /// <summary>
        /// Pushes an incoming fragment payload ([FragmentHeader: 6B][SliceBytes]) into the zero-GC reassembly pool.
        /// When all fragments arrive, returns <c>true</c> and exposes a zero-copy <see cref="ReadOnlySpan{T}"/>
        /// view of the reassembled payload valid until the next call on this instance.
        /// </summary>
        public bool TryPushFragment(
            ReadOnlySpan<byte> fragmentPayloadWithHeader,
            TransportChannel channel,
            WireMessageKind kind,
            double nowMs,
            out ReadOnlySpan<byte> completedMessage,
            int maxSliceBytes = MaxFragmentDataBytes - 2)
        {
            completedMessage = default;
            if (!StratocraftWireProtocol.TryReadFragmentHeader(fragmentPayloadWithHeader, out FragmentHeader fh))
            {
                return false;
            }

            ReadOnlySpan<byte> slice = fragmentPayloadWithHeader.Slice(FragmentHeader.ByteSize);
            int writeOffsetInMessage = fh.FragmentIndex * maxSliceBytes;
            if (writeOffsetInMessage + slice.Length > _maxBytesPerSlot)
            {
                return false;
            }

            int slotIndex = FindOrAllocateSlot(fh.MessageId, fh.FragmentCount, channel, kind, nowMs);
            if (slotIndex < 0)
            {
                return false;
            }

            ref ReassemblySlot slot = ref _slots[slotIndex];
            if (slot.FragmentCount != fh.FragmentCount)
            {
                return false;
            }

            if (IsFragmentBitSet(in slot, fh.FragmentIndex))
            {
                return false; // Duplicate fragment already stored
            }

            SetFragmentBit(ref slot, fh.FragmentIndex);
            slot.LastTouchTimeMs = nowMs;
            slot.ReceivedFragmentCount++;
            slot.TotalAccumulatedBytes += slice.Length;

            if (fh.FragmentIndex == fh.FragmentCount - 1)
            {
                slot.HasLastFragment = true;
                slot.LastFragmentByteLength = slice.Length;
            }

            int slabBase = slotIndex * _maxBytesPerSlot;
            slice.CopyTo(_reassemblySlab.AsSpan(slabBase + writeOffsetInMessage, slice.Length));

            if (slot.ReceivedFragmentCount == slot.FragmentCount && slot.HasLastFragment)
            {
                int exactTotalLength = ((slot.FragmentCount - 1) * maxSliceBytes) + slot.LastFragmentByteLength;
                slot.Active = false;
                TotalMessagesReassembled++;
                completedMessage = _reassemblySlab.AsSpan(slabBase, exactTotalLength);
                return true;
            }

            return false;
        }

        private int FindOrAllocateSlot(
            uint messageId,
            byte fragmentCount,
            TransportChannel channel,
            WireMessageKind kind,
            double nowMs)
        {
            int freeIdx = -1;
            int oldestIdx = 0;
            double oldestTouch = double.MaxValue;

            for (int i = 0; i < _maxConcurrentMessages; i++)
            {
                if (_slots[i].Active)
                {
                    if (_slots[i].MessageId == messageId)
                    {
                        return i;
                    }

                    if (_slots[i].LastTouchTimeMs < oldestTouch)
                    {
                        oldestTouch = _slots[i].LastTouchTimeMs;
                        oldestIdx = i;
                    }
                }
                else if (freeIdx < 0)
                {
                    freeIdx = i;
                }
            }

            int targetIdx = freeIdx >= 0 ? freeIdx : oldestIdx;
            _slots[targetIdx] = new ReassemblySlot
            {
                Active = true,
                MessageId = messageId,
                Kind = kind,
                Channel = channel,
                FragmentCount = fragmentCount,
                ReceivedFragmentCount = 0,
                TotalAccumulatedBytes = 0,
                LastFragmentByteLength = 0,
                HasLastFragment = false,
                LastTouchTimeMs = nowMs,
                ReceivedMask0 = 0UL,
                ReceivedMask1 = 0UL,
                ReceivedMask2 = 0UL,
                ReceivedMask3 = 0UL
            };
            return targetIdx;
        }

        private static bool IsFragmentBitSet(in ReassemblySlot slot, byte index)
        {
            int word = index >> 6;
            ulong mask = 1UL << (index & 63);
            return word switch
            {
                0 => (slot.ReceivedMask0 & mask) != 0UL,
                1 => (slot.ReceivedMask1 & mask) != 0UL,
                2 => (slot.ReceivedMask2 & mask) != 0UL,
                _ => (slot.ReceivedMask3 & mask) != 0UL
            };
        }

        private static void SetFragmentBit(ref ReassemblySlot slot, byte index)
        {
            int word = index >> 6;
            ulong mask = 1UL << (index & 63);
            switch (word)
            {
                case 0: slot.ReceivedMask0 |= mask; break;
                case 1: slot.ReceivedMask1 |= mask; break;
                case 2: slot.ReceivedMask2 |= mask; break;
                default: slot.ReceivedMask3 |= mask; break;
            }
        }
    }
}
