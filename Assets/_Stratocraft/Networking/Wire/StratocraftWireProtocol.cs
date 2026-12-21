#nullable enable
using System;
using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Stratocraft.Networking.Transport;

namespace Stratocraft.Networking.Wire
{
    [Flags]
    public enum WirePacketFlags : byte
    {
        None = 0x00,
        IsFragmented = 0x10,
        IsHandshakeOrKeepAlive = 0x20,
        IsCompressedLz4 = 0x40,
        HasCoalescedRecords = 0x80
    }

    public enum WireMessageKind : byte
    {
        KeepAlive = 0,
        HandshakeClientHello = 1,
        HandshakeServerChallenge = 2,
        HandshakeClientAuth = 3,
        HandshakeServerWelcome = 4,
        HandshakeReject = 5,
        DisconnectNotice = 6,
        ReconnectRequest = 7,
        ReconnectAccept = 8,
        PlayerInputCommand = 9,
        WorldDeltaSnapshot = 10,
        AtmosphereAoiDelta = 11,
        SwarmAnchorBatch = 12,
        VoxelChunkStream = 13,
        VoxelEditBatch = 14,
        StructureCollapseEvent = 15,
        StructurePieceDelta = 16,
        InventoryDelta = 17,
        RitualBatteryAction = 18,
        MergedVfxBatch = 19,
        TimeScaleCommand = 20,
        AdminSessionCommand = 21,
        ReliableAckOnly = 30,
        OutOfBandQuery = 31
    }

    /// <summary>
    /// Canonical 16-Byte binary UDP outer header (Magic 0x5343 "SC", Version+Flags, Channel+Kind,
    /// Sequence, Ack, AckBitfield32, Xxh32).
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public readonly struct WirePacketHeader
    {
        public const ushort ProtocolMagic = 0x5343;
        public const byte CurrentProtocolVersion = 1;
        public const int ByteSize = 16;

        public readonly ushort Magic;
        public readonly byte VersionAndFlags;
        public readonly byte ChannelAndKind;
        public readonly ushort Sequence;
        public readonly ushort Ack;
        public readonly uint AckBitfield32;
        public readonly uint ChecksumXxh32;

        public byte ProtocolVersion => (byte)(VersionAndFlags & 0x0F);
        public WirePacketFlags Flags => (WirePacketFlags)(VersionAndFlags & 0xF0);
        public TransportChannel Channel => (TransportChannel)(ChannelAndKind & 0x07);
        public WireMessageKind Kind => (WireMessageKind)((ChannelAndKind >> 3) & 0x1F);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public WirePacketHeader(
            byte protocolVersion,
            WirePacketFlags flags,
            TransportChannel channel,
            WireMessageKind kind,
            ushort sequence,
            ushort ack,
            uint ackBitfield32,
            uint checksumXxh32)
        {
            Magic = ProtocolMagic;
            VersionAndFlags = (byte)((protocolVersion & 0x0F) | ((byte)flags & 0xF0));
            ChannelAndKind = (byte)(((byte)channel & 0x07) | (((byte)kind & 0x1F) << 3));
            Sequence = sequence;
            Ack = ack;
            AckBitfield32 = ackBitfield32;
            ChecksumXxh32 = checksumXxh32;
        }
    }

    /// <summary>
    /// Optional 6-Byte sub-header present when <see cref="WirePacketFlags.IsFragmented"/> is set.
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public readonly struct FragmentHeader
    {
        public const int ByteSize = 6;

        public readonly uint MessageId;
        public readonly byte FragmentIndex;
        public readonly byte FragmentCount;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public FragmentHeader(uint messageId, byte fragmentIndex, byte fragmentCount)
        {
            MessageId = messageId;
            FragmentIndex = fragmentIndex;
            FragmentCount = fragmentCount;
        }
    }

    /// <summary>
    /// Exact 20-Byte 60 Hz client input command + 240 Hz Camera-Clutch directional blade swing summary.
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public readonly struct PlayerInputCommandPacket
    {
        public const int ByteSize = 20;

        public const ushort ButtonJump = 1 << 0;
        public const ushort ButtonSprint = 1 << 1;
        public const ushort ButtonCrouch = 1 << 2;
        public const ushort ButtonProne = 1 << 3;
        public const ushort ButtonAttack = 1 << 4;
        public const ushort ButtonParry = 1 << 5;
        public const ushort ButtonInteract = 1 << 6;
        public const ushort ButtonDodge = 1 << 7;

        public readonly uint ClientCommandTick;
        public readonly uint ObservedServerRenderTick;
        public readonly sbyte MoveForwardQ7;
        public readonly sbyte MoveStrafeQ7;
        public readonly ushort LookYaw16;
        public readonly short LookPitch16;
        public readonly ushort ActionButtonsMask;
        public readonly byte ActiveHotbarSlotAndStance;
        public readonly sbyte SwordSwingDirOctantX;
        public readonly sbyte SwordSwingDirOctantY;
        public readonly byte SwordSwingVelocityQ8;

        public PlayerInputCommandPacket(
            uint clientCommandTick,
            uint observedServerRenderTick,
            sbyte moveForwardQ7,
            sbyte moveStrafeQ7,
            ushort lookYaw16,
            short lookPitch16,
            ushort actionButtonsMask,
            byte activeHotbarSlotAndStance,
            sbyte swordSwingDirOctantX,
            sbyte swordSwingDirOctantY,
            byte swordSwingVelocityQ8)
        {
            ClientCommandTick = clientCommandTick;
            ObservedServerRenderTick = observedServerRenderTick;
            MoveForwardQ7 = moveForwardQ7;
            MoveStrafeQ7 = moveStrafeQ7;
            LookYaw16 = lookYaw16;
            LookPitch16 = lookPitch16;
            ActionButtonsMask = actionButtonsMask;
            ActiveHotbarSlotAndStance = activeHotbarSlotAndStance;
            SwordSwingDirOctantX = swordSwingDirOctantX;
            SwordSwingDirOctantY = swordSwingDirOctantY;
            SwordSwingVelocityQ8 = swordSwingVelocityQ8;
        }

        public float MoveForwardNormalized => Math.Clamp(MoveForwardQ7 / 127.0f, -1.0f, 1.0f);
        public float MoveStrafeNormalized => Math.Clamp(MoveStrafeQ7 / 127.0f, -1.0f, 1.0f);
        public float LookYawDegrees => (LookYaw16 / 65535.0f) * 360.0f;
        public float LookPitchDegrees => (LookPitch16 / 32767.0f) * 90.0f;

        public void WriteTo(Span<byte> dst)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(dst.Slice(0, 4), ClientCommandTick);
            BinaryPrimitives.WriteUInt32LittleEndian(dst.Slice(4, 4), ObservedServerRenderTick);
            dst[8] = (byte)MoveForwardQ7;
            dst[9] = (byte)MoveStrafeQ7;
            BinaryPrimitives.WriteUInt16LittleEndian(dst.Slice(10, 2), LookYaw16);
            BinaryPrimitives.WriteInt16LittleEndian(dst.Slice(12, 2), LookPitch16);
            BinaryPrimitives.WriteUInt16LittleEndian(dst.Slice(14, 2), ActionButtonsMask);
            dst[16] = ActiveHotbarSlotAndStance;
            dst[17] = (byte)SwordSwingDirOctantX;
            dst[18] = (byte)SwordSwingDirOctantY;
            dst[19] = SwordSwingVelocityQ8;
        }

        public static bool TryReadFrom(ReadOnlySpan<byte> src, out PlayerInputCommandPacket cmd)
        {
            if (src.Length < ByteSize)
            {
                cmd = default;
                return false;
            }

            cmd = new PlayerInputCommandPacket(
                clientCommandTick: BinaryPrimitives.ReadUInt32LittleEndian(src.Slice(0, 4)),
                observedServerRenderTick: BinaryPrimitives.ReadUInt32LittleEndian(src.Slice(4, 4)),
                moveForwardQ7: (sbyte)src[8],
                moveStrafeQ7: (sbyte)src[9],
                lookYaw16: BinaryPrimitives.ReadUInt16LittleEndian(src.Slice(10, 2)),
                lookPitch16: BinaryPrimitives.ReadInt16LittleEndian(src.Slice(12, 2)),
                actionButtonsMask: BinaryPrimitives.ReadUInt16LittleEndian(src.Slice(14, 2)),
                activeHotbarSlotAndStance: src[16],
                swordSwingDirOctantX: (sbyte)src[17],
                swordSwingDirOctantY: (sbyte)src[18],
                swordSwingVelocityQ8: src[19]);
            return true;
        }
    }

    /// <summary>
    /// Zero-GC binary packet framing, canonical XXH32 integrity sealing, and 1,200-Byte MTU record coalescing.
    /// </summary>
    public static class StratocraftWireProtocol
    {
        public const int SafeUdpMtuBytes = 1200;
        public const int MaxUnfragmentedPayloadBytes = SafeUdpMtuBytes - WirePacketHeader.ByteSize; // 1184 B
        public const int MaxFragmentSlicePayloadBytes = SafeUdpMtuBytes - WirePacketHeader.ByteSize - FragmentHeader.ByteSize; // 1178 B

        private const uint Prime32_1 = 2654435761U;
        private const uint Prime32_2 = 2246822519U;
        private const uint Prime32_3 = 3266489917U;
        private const uint Prime32_4 = 668265263U;
        private const uint Prime32_5 = 374761393U;

        /// <summary>
        /// Wraps <paramref name="payload"/> with the 16-Byte <see cref="WirePacketHeader"/> and seals
        /// bytes [0..11] + payload with canonical XXH32 in bytes [12..15]. Returns total datagram byte length.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int EncodeDatagram(
            Span<byte> dstDatagram,
            WirePacketFlags flags,
            TransportChannel channel,
            WireMessageKind kind,
            ushort sequence,
            ushort ack,
            uint ackBitfield32,
            ReadOnlySpan<byte> payload,
            byte protocolVersion = WirePacketHeader.CurrentProtocolVersion)
        {
            int totalLen = WirePacketHeader.ByteSize + payload.Length;
            if (dstDatagram.Length < totalLen)
            {
                return -1;
            }

            BinaryPrimitives.WriteUInt16LittleEndian(dstDatagram.Slice(0, 2), WirePacketHeader.ProtocolMagic);
            dstDatagram[2] = (byte)((protocolVersion & 0x0F) | ((byte)flags & 0xF0));
            dstDatagram[3] = (byte)(((byte)channel & 0x07) | (((byte)kind & 0x1F) << 3));
            BinaryPrimitives.WriteUInt16LittleEndian(dstDatagram.Slice(4, 2), sequence);
            BinaryPrimitives.WriteUInt16LittleEndian(dstDatagram.Slice(6, 2), ack);
            BinaryPrimitives.WriteUInt32LittleEndian(dstDatagram.Slice(8, 4), ackBitfield32);
            BinaryPrimitives.WriteUInt32LittleEndian(dstDatagram.Slice(12, 4), 0u);

            if (payload.Length > 0)
            {
                payload.CopyTo(dstDatagram.Slice(WirePacketHeader.ByteSize, payload.Length));
            }

            uint xxh32 = ComputePacketChecksumXxh32(dstDatagram.Slice(0, 12), dstDatagram.Slice(WirePacketHeader.ByteSize, payload.Length));
            BinaryPrimitives.WriteUInt32LittleEndian(dstDatagram.Slice(12, 4), xxh32);
            return totalLen;
        }

        /// <summary>
        /// Validates Magic (0x5343) and XXH32 checksum in O(N) with 0 B GC, returning header and payload slice.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool TryDecodeAndVerifyDatagram(
            ReadOnlySpan<byte> datagram,
            out WirePacketHeader header,
            out ReadOnlySpan<byte> payload)
        {
            if (datagram.Length < WirePacketHeader.ByteSize)
            {
                header = default;
                payload = default;
                return false;
            }

            ushort magic = BinaryPrimitives.ReadUInt16LittleEndian(datagram.Slice(0, 2));
            if (magic != WirePacketHeader.ProtocolMagic)
            {
                header = default;
                payload = default;
                return false;
            }

            byte verAndFlags = datagram[2];
            byte chanAndKind = datagram[3];
            ushort seq = BinaryPrimitives.ReadUInt16LittleEndian(datagram.Slice(4, 2));
            ushort ack = BinaryPrimitives.ReadUInt16LittleEndian(datagram.Slice(6, 2));
            uint ackBits = BinaryPrimitives.ReadUInt32LittleEndian(datagram.Slice(8, 4));
            uint receivedHash = BinaryPrimitives.ReadUInt32LittleEndian(datagram.Slice(12, 4));

            ReadOnlySpan<byte> body = datagram.Slice(WirePacketHeader.ByteSize);
            uint expectedHash = ComputePacketChecksumXxh32(datagram.Slice(0, 12), body);
            if (receivedHash != expectedHash)
            {
                header = default;
                payload = default;
                return false;
            }

            header = new WirePacketHeader(
                protocolVersion: (byte)(verAndFlags & 0x0F),
                flags: (WirePacketFlags)(verAndFlags & 0xF0),
                channel: (TransportChannel)(chanAndKind & 0x07),
                kind: (WireMessageKind)((chanAndKind >> 3) & 0x1F),
                sequence: seq,
                ack: ack,
                ackBitfield32: ackBits,
                checksumXxh32: receivedHash);
            payload = body;
            return true;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void WriteFragmentHeader(Span<byte> dst, in FragmentHeader frag)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(dst.Slice(0, 4), frag.MessageId);
            dst[4] = frag.FragmentIndex;
            dst[5] = frag.FragmentCount;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool TryReadFragmentHeader(ReadOnlySpan<byte> src, out FragmentHeader frag)
        {
            if (src.Length < FragmentHeader.ByteSize)
            {
                frag = default;
                return false;
            }

            frag = new FragmentHeader(
                messageId: BinaryPrimitives.ReadUInt32LittleEndian(src.Slice(0, 4)),
                fragmentIndex: src[4],
                fragmentCount: src[5]);
            return frag.FragmentCount > 0 && frag.FragmentIndex < frag.FragmentCount;
        }

        /// <summary>
        /// Appends a sub-record [Kind:1B][RecordLen:2B][RecordBytes] into an MTU coalescing buffer (0 B GC).
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool TryAppendCoalescedRecord(
            Span<byte> coalescingPayloadBuffer,
            ref int cursor,
            WireMessageKind subKind,
            ReadOnlySpan<byte> recordBytes)
        {
            int needed = 3 + recordBytes.Length;
            if (cursor + needed > coalescingPayloadBuffer.Length || recordBytes.Length > ushort.MaxValue)
            {
                return false;
            }

            coalescingPayloadBuffer[cursor] = (byte)subKind;
            BinaryPrimitives.WriteUInt16LittleEndian(coalescingPayloadBuffer.Slice(cursor + 1, 2), (ushort)recordBytes.Length);
            recordBytes.CopyTo(coalescingPayloadBuffer.Slice(cursor + 3, recordBytes.Length));
            cursor += needed;
            return true;
        }

        /// <summary>
        /// Iterates sub-records inside a <see cref="WirePacketFlags.HasCoalescedRecords"/> payload (0 B GC).
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool TryReadNextCoalescedRecord(
            ReadOnlySpan<byte> coalescedPayload,
            ref int cursor,
            out WireMessageKind subKind,
            out ReadOnlySpan<byte> recordBytes)
        {
            if (cursor + 3 > coalescedPayload.Length)
            {
                subKind = WireMessageKind.KeepAlive;
                recordBytes = default;
                return false;
            }

            subKind = (WireMessageKind)coalescedPayload[cursor];
            ushort len = BinaryPrimitives.ReadUInt16LittleEndian(coalescedPayload.Slice(cursor + 1, 2));
            if (cursor + 3 + len > coalescedPayload.Length)
            {
                recordBytes = default;
                return false;
            }

            recordBytes = coalescedPayload.Slice(cursor + 3, len);
            cursor += 3 + len;
            return true;
        }

        /// <summary>
        /// Wrap-around-safe 16-bit sequence comparison (Glenn Fiedler RUDP convention).
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool SequenceGreaterThan(ushort s1, ushort s2)
        {
            return ((s1 > s2) && (s1 - s2 <= 32768)) ||
                   ((s1 < s2) && (s2 - s1 > 32768));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int SequenceSignedDelta(ushort newerSeq, ushort olderSeq)
        {
            short diff = (short)(newerSeq - olderSeq);
            return diff;
        }

        /// <summary>
        /// Pure-C# deterministic XXH32 checksum over arbitrary byte span (0 B GC, portable across .NET 10 &amp; IL2CPP).
        /// </summary>
        public static uint ComputeXxh32(ReadOnlySpan<byte> data, uint seed = 0x53435246u)
        {
            int len = data.Length;
            int idx = 0;
            uint h32;

            if (len >= 16)
            {
                uint v1 = seed + Prime32_1 + Prime32_2;
                uint v2 = seed + Prime32_2;
                uint v3 = seed;
                uint v4 = seed - Prime32_1;

                int limit = len - 16;
                do
                {
                    v1 = Round32(v1, BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(idx, 4)));
                    v2 = Round32(v2, BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(idx + 4, 4)));
                    v3 = Round32(v3, BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(idx + 8, 4)));
                    v4 = Round32(v4, BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(idx + 12, 4)));
                    idx += 16;
                }
                while (idx <= limit);

                h32 = RotateLeft32(v1, 1) + RotateLeft32(v2, 7) + RotateLeft32(v3, 12) + RotateLeft32(v4, 18);
            }
            else
            {
                h32 = seed + Prime32_5;
            }

            h32 += (uint)len;

            while (idx + 4 <= len)
            {
                h32 += BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(idx, 4)) * Prime32_3;
                h32 = RotateLeft32(h32, 17) * Prime32_4;
                idx += 4;
            }

            while (idx < len)
            {
                h32 += data[idx] * Prime32_5;
                h32 = RotateLeft32(h32, 11) * Prime32_1;
                idx++;
            }

            h32 ^= h32 >> 15;
            h32 *= Prime32_2;
            h32 ^= h32 >> 13;
            h32 *= Prime32_3;
            h32 ^= h32 >> 16;
            return h32;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static uint ComputePacketChecksumXxh32(ReadOnlySpan<byte> headerFirst12, ReadOnlySpan<byte> payload)
        {
            uint seedHeader = ComputeXxh32(headerFirst12, 0x53435246u);
            return ComputeXxh32(payload, seedHeader);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static uint Round32(uint acc, uint input)
        {
            acc += input * Prime32_2;
            acc = RotateLeft32(acc, 13);
            acc *= Prime32_1;
            return acc;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static uint RotateLeft32(uint value, int count)
        {
            return (value << count) | (value >> (32 - count));
        }
    }
}
