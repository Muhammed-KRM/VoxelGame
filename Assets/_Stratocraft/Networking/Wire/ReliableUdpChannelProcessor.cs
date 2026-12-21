#nullable enable
using System;
using System.Runtime.CompilerServices;
using Stratocraft.Networking.Transport;

namespace Stratocraft.Networking.Wire
{
    /// <summary>
    /// Zero-GC per-peer RUDP reliability, Glenn Fiedler 32-bit sliding ACK bitmask, selective ARQ retransmission,
    /// RTT/Jitter EWMA estimation, and ordered delivery queue for <see cref="TransportChannel.ReliableOrderedControl"/>
    /// and <see cref="TransportChannel.ReliableChunkStream"/> without blocking unreliable snapshot channels.
    /// </summary>
    public sealed class ReliableUdpChannelProcessor
    {
        public const int DefaultReliableWindowSlots = 128;
        public const int MaxReliablePayloadBytes = StratocraftWireProtocol.MaxUnfragmentedPayloadBytes; // 1184 B
        public const float InitialRtoMs = 85.0f;
        public const float MinRtoMs = 30.0f;
        public const float MaxRtoMs = 1000.0f;

        private struct PendingSendSlot
        {
            public bool Occupied;
            public bool Acked;
            public ushort ReliableSeq;
            public ushort LastDatagramSeq;
            public TransportChannel Channel;
            public WireMessageKind Kind;
            public WirePacketFlags Flags;
            public int PayloadLength;
            public double FirstSendTimeMs;
            public double LastSendTimeMs;
            public int TransmitAttempts;
        }

        private struct ReorderReceiveSlot
        {
            public bool Occupied;
            public ushort ReliableSeq;
            public TransportChannel Channel;
            public WireMessageKind Kind;
            public WirePacketFlags Flags;
            public int PayloadLength;
        }

        private struct SentDatagramRecord
        {
            public bool Active;
            public ushort DatagramSeq;
            public bool HasReliablePayload;
            public ushort ReliableSeq;
            public double SentTimeMs;
        }

        private readonly int _windowSlots;
        private readonly PendingSendSlot[] _sendSlots;
        private readonly byte[] _sendPayloadSlab;

        private readonly ReorderReceiveSlot[] _recvSlots;
        private readonly byte[] _recvPayloadSlab;

        private readonly SentDatagramRecord[] _sentDatagramHistory = new SentDatagramRecord[256];

        public ReliableUdpChannelProcessor(int windowSlots = DefaultReliableWindowSlots)
        {
            _windowSlots = Math.Clamp(windowSlots, 16, 256);
            _sendSlots = new PendingSendSlot[_windowSlots];
            _sendPayloadSlab = new byte[_windowSlots * MaxReliablePayloadBytes];
            _recvSlots = new ReorderReceiveSlot[_windowSlots];
            _recvPayloadSlab = new byte[_windowSlots * MaxReliablePayloadBytes];
        }

        private ushort _nextOutgoingDatagramSeq = 1;
        private ushort _nextOutgoingReliableSeq = 1;
        private ushort _oldestUnackedReliableSeq = 1;

        private bool _hasRemoteDatagramSeq;
        private ushort _remoteLatestDatagramSeq;
        private uint _remoteAckBitfield32;
        private bool _ackDirty;

        private ushort _expectedIncomingReliableSeq = 1;

        private bool _hasSequencedInput;
        private ushort _latestSequencedInputDatagramSeq;
        private bool _hasLatestSnapshot;
        private ushort _latestSnapshotDatagramSeq;

        public float SmoothedRttMs { get; private set; } = 35.0f;
        public float RttJitterMs { get; private set; } = 5.0f;
        public int TotalRetransmissions { get; private set; }
        public int TotalAckedReliablePackets { get; private set; }
        public int PendingUnackedCount { get; private set; }

        public ushort RemoteLatestAck => _remoteLatestDatagramSeq;
        public uint RemoteAckBitfield32 => _remoteAckBitfield32;
        public bool NeedsStandaloneAck => _ackDirty;

        public void Reset()
        {
            Array.Clear(_sendSlots, 0, _sendSlots.Length);
            Array.Clear(_recvSlots, 0, _recvSlots.Length);
            Array.Clear(_sentDatagramHistory, 0, _sentDatagramHistory.Length);
            _nextOutgoingDatagramSeq = 1;
            _nextOutgoingReliableSeq = 1;
            _oldestUnackedReliableSeq = 1;
            _hasRemoteDatagramSeq = false;
            _remoteLatestDatagramSeq = 0;
            _remoteAckBitfield32 = 0;
            _ackDirty = false;
            _expectedIncomingReliableSeq = 1;
            _hasSequencedInput = false;
            _hasLatestSnapshot = false;
            SmoothedRttMs = 35.0f;
            RttJitterMs = 5.0f;
            TotalRetransmissions = 0;
            TotalAckedReliablePackets = 0;
            PendingUnackedCount = 0;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool IsReliableChannel(TransportChannel channel)
        {
            return channel == TransportChannel.ReliableOrderedControl ||
                   channel == TransportChannel.ReliableChunkStream;
        }

        /// <summary>
        /// Encodes an unreliable datagram immediately with current Piggybacked Ack + AckBitfield32 (0 B GC).
        /// </summary>
        public int EncodeUnreliableDatagram(
            Span<byte> dstDatagram,
            TransportChannel channel,
            WireMessageKind kind,
            WirePacketFlags flags,
            ReadOnlySpan<byte> payload,
            double nowMs)
        {
            ushort dgramSeq = _nextOutgoingDatagramSeq++;
            RecordSentDatagram(dgramSeq, hasReliable: false, reliableSeq: 0, nowMs);
            _ackDirty = false;

            return StratocraftWireProtocol.EncodeDatagram(
                dstDatagram,
                flags,
                channel,
                kind,
                dgramSeq,
                _remoteLatestDatagramSeq,
                _remoteAckBitfield32,
                payload);
        }

        /// <summary>
        /// Queues a reliable message into the sliding window and immediately encodes its first transmission
        /// into <paramref name="dstDatagram"/> (0 B GC). ReliableSeq is prefixed in 2 bytes inside the wire body
        /// so retransmissions on new DatagramSeq numbers preserve exact ordered ReliableSeq identity!
        /// </summary>
        public int EnqueueAndEncodeReliable(
            Span<byte> dstDatagram,
            TransportChannel channel,
            WireMessageKind kind,
            WirePacketFlags flags,
            ReadOnlySpan<byte> payload,
            double nowMs)
        {
            if (payload.Length + 2 > MaxReliablePayloadBytes)
            {
                return -1;
            }

            int inFlightSpan = StratocraftWireProtocol.SequenceSignedDelta(_nextOutgoingReliableSeq, _oldestUnackedReliableSeq);
            if (inFlightSpan >= _windowSlots - 2)
            {
                return 0; // Window full; caller backpressures (e.g. chunk token bucket)
            }

            ushort rSeq = _nextOutgoingReliableSeq++;
            int slotIdx = rSeq % _windowSlots;
            if (_sendSlots[slotIdx].Occupied && !_sendSlots[slotIdx].Acked)
            {
                return 0;
            }

            Span<byte> slabSlice = _sendPayloadSlab.AsSpan(slotIdx * MaxReliablePayloadBytes, payload.Length + 2);
            slabSlice[0] = (byte)(rSeq & 0xFF);
            slabSlice[1] = (byte)(rSeq >> 8);
            payload.CopyTo(slabSlice.Slice(2));

            ushort dgramSeq = _nextOutgoingDatagramSeq++;
            _sendSlots[slotIdx] = new PendingSendSlot
            {
                Occupied = true,
                Acked = false,
                ReliableSeq = rSeq,
                LastDatagramSeq = dgramSeq,
                Channel = channel,
                Kind = kind,
                Flags = flags,
                PayloadLength = payload.Length + 2,
                FirstSendTimeMs = nowMs,
                LastSendTimeMs = nowMs,
                TransmitAttempts = 1
            };
            PendingUnackedCount++;

            RecordSentDatagram(dgramSeq, hasReliable: true, reliableSeq: rSeq, nowMs);
            _ackDirty = false;

            return StratocraftWireProtocol.EncodeDatagram(
                dstDatagram,
                flags,
                channel,
                kind,
                dgramSeq,
                _remoteLatestDatagramSeq,
                _remoteAckBitfield32,
                slabSlice);
        }

        /// <summary>
        /// Scans unacknowledged reliable packets and encodes the next overdue packet for selective retransmission,
        /// or emits a lightweight 16-Byte piggyback ACK datagram if <see cref="NeedsStandaloneAck"/> is true.
        /// </summary>
        public int TryEncodeNextRetransmissionOrAck(Span<byte> dstDatagram, double nowMs)
        {
            float adaptiveRto = Math.Clamp(SmoothedRttMs * 1.5f + (RttJitterMs * 2.0f), MinRtoMs, MaxRtoMs);

            ushort seq = _oldestUnackedReliableSeq;
            while (seq != _nextOutgoingReliableSeq)
            {
                int slotIdx = seq % _windowSlots;
                ref PendingSendSlot slot = ref _sendSlots[slotIdx];
                if (slot.Occupied && !slot.Acked)
                {
                    double elapsed = nowMs - slot.LastSendTimeMs;
                    double threshold = adaptiveRto * Math.Min(4, slot.TransmitAttempts);
                    if (elapsed >= threshold)
                    {
                        ushort newDgramSeq = _nextOutgoingDatagramSeq++;
                        slot.LastDatagramSeq = newDgramSeq;
                        slot.LastSendTimeMs = nowMs;
                        slot.TransmitAttempts++;
                        TotalRetransmissions++;

                        RecordSentDatagram(newDgramSeq, hasReliable: true, reliableSeq: slot.ReliableSeq, nowMs);
                        _ackDirty = false;

                        ReadOnlySpan<byte> body = _sendPayloadSlab.AsSpan(slotIdx * MaxReliablePayloadBytes, slot.PayloadLength);
                        return StratocraftWireProtocol.EncodeDatagram(
                            dstDatagram,
                            slot.Flags,
                            slot.Channel,
                            slot.Kind,
                            newDgramSeq,
                            _remoteLatestDatagramSeq,
                            _remoteAckBitfield32,
                            body);
                    }
                }
                seq++;
            }

            if (_ackDirty)
            {
                return EncodeUnreliableDatagram(
                    dstDatagram,
                    TransportChannel.UnreliableLatestSnapshot,
                    WireMessageKind.ReliableAckOnly,
                    WirePacketFlags.IsHandshakeOrKeepAlive,
                    ReadOnlySpan<byte>.Empty,
                    nowMs);
            }

            return 0;
        }

        /// <summary>
        /// Processes an incoming verified datagram header + payload:
        /// 1. Updates local sliding receive window (<see cref="RemoteLatestAck"/> &amp; <see cref="RemoteAckBitfield32"/>).
        /// 2. Marks any outgoing reliable packets acknowledged by <paramref name="header"/>'s Ack + AckBitfield32.
        /// 3. For unreliable channels, accepts immediately (enforcing sequenced freshness where required).
        /// 4. For reliable channels, buffers into the reorder ring so <see cref="TryDequeueOrderedReliable"/> yields strictly in-order messages.
        /// </summary>
        public bool ProcessIncomingVerifiedDatagram(
            in WirePacketHeader header,
            ReadOnlySpan<byte> rawPayload,
            double nowMs,
            out bool immediateUnreliableReady,
            out ReadOnlySpan<byte> immediateUnreliablePayload)
        {
            immediateUnreliableReady = false;
            immediateUnreliablePayload = default;

            UpdateIncomingDatagramAckWindow(header.Sequence);
            ProcessRemoteAcks(header.Ack, header.AckBitfield32, nowMs);

            if (header.Kind == WireMessageKind.ReliableAckOnly)
            {
                return true;
            }

            if (IsReliableChannel(header.Channel))
            {
                _ackDirty = true;
                if (rawPayload.Length < 2 || rawPayload.Length > MaxReliablePayloadBytes)
                {
                    return false;
                }

                ushort rSeq = (ushort)(rawPayload[0] | (rawPayload[1] << 8));
                int deltaFromExpected = StratocraftWireProtocol.SequenceSignedDelta(rSeq, _expectedIncomingReliableSeq);
                if (deltaFromExpected < 0 || deltaFromExpected >= _windowSlots)
                {
                    // Duplicate already-delivered reliable packet or outside window; ACK will be sent
                    return true;
                }

                int recvIdx = rSeq % _windowSlots;
                if (!_recvSlots[recvIdx].Occupied)
                {
                    ReadOnlySpan<byte> inner = rawPayload.Slice(2);
                    inner.CopyTo(_recvPayloadSlab.AsSpan(recvIdx * MaxReliablePayloadBytes, inner.Length));
                    _recvSlots[recvIdx] = new ReorderReceiveSlot
                    {
                        Occupied = true,
                        ReliableSeq = rSeq,
                        Channel = header.Channel,
                        Kind = header.Kind,
                        Flags = header.Flags,
                        PayloadLength = inner.Length
                    };
                }

                return true;
            }

            if (header.Channel == TransportChannel.UnreliableSequencedInput)
            {
                if (_hasSequencedInput && !StratocraftWireProtocol.SequenceGreaterThan(header.Sequence, _latestSequencedInputDatagramSeq))
                {
                    return true; // Stale out-of-order input dropped
                }

                _hasSequencedInput = true;
                _latestSequencedInputDatagramSeq = header.Sequence;
            }
            else if (header.Channel == TransportChannel.UnreliableLatestSnapshot &&
                     header.Kind == WireMessageKind.WorldDeltaSnapshot)
            {
                if (_hasLatestSnapshot && !StratocraftWireProtocol.SequenceGreaterThan(header.Sequence, _latestSnapshotDatagramSeq))
                {
                    return true; // Stale snapshot dropped
                }

                _hasLatestSnapshot = true;
                _latestSnapshotDatagramSeq = header.Sequence;
            }

            immediateUnreliableReady = true;
            immediateUnreliablePayload = rawPayload;
            return true;
        }

        /// <summary>
        /// Dequeues the next strictly ordered reliable message from the receive ring (0 B GC).
        /// </summary>
        public bool TryDequeueOrderedReliable(
            Span<byte> dstPayload,
            out TransportChannel channel,
            out WireMessageKind kind,
            out WirePacketFlags flags,
            out int payloadBytes)
        {
            int idx = _expectedIncomingReliableSeq % _windowSlots;
            ref ReorderReceiveSlot slot = ref _recvSlots[idx];
            if (!slot.Occupied || slot.ReliableSeq != _expectedIncomingReliableSeq)
            {
                channel = default;
                kind = default;
                flags = default;
                payloadBytes = 0;
                return false;
            }

            if (dstPayload.Length < slot.PayloadLength)
            {
                channel = default;
                kind = default;
                flags = default;
                payloadBytes = 0;
                return false;
            }

            _recvPayloadSlab.AsSpan(idx * MaxReliablePayloadBytes, slot.PayloadLength).CopyTo(dstPayload);
            channel = slot.Channel;
            kind = slot.Kind;
            flags = slot.Flags;
            payloadBytes = slot.PayloadLength;

            slot.Occupied = false;
            _expectedIncomingReliableSeq++;
            return true;
        }

        private void UpdateIncomingDatagramAckWindow(ushort incomingSeq)
        {
            if (!_hasRemoteDatagramSeq)
            {
                _hasRemoteDatagramSeq = true;
                _remoteLatestDatagramSeq = incomingSeq;
                _remoteAckBitfield32 = 0u;
                return;
            }

            if (incomingSeq == _remoteLatestDatagramSeq)
            {
                return;
            }

            if (StratocraftWireProtocol.SequenceGreaterThan(incomingSeq, _remoteLatestDatagramSeq))
            {
                int shift = StratocraftWireProtocol.SequenceSignedDelta(incomingSeq, _remoteLatestDatagramSeq);
                if (shift >= 33)
                {
                    _remoteAckBitfield32 = 0u;
                }
                else
                {
                    _remoteAckBitfield32 = (_remoteAckBitfield32 << shift) | (1u << (shift - 1));
                }

                _remoteLatestDatagramSeq = incomingSeq;
            }
            else
            {
                int behind = StratocraftWireProtocol.SequenceSignedDelta(_remoteLatestDatagramSeq, incomingSeq);
                if (behind >= 1 && behind <= 32)
                {
                    _remoteAckBitfield32 |= 1u << (behind - 1);
                }
            }
        }

        private void ProcessRemoteAcks(ushort ackSeq, uint ackBits32, double nowMs)
        {
            AckSingleDatagramSeq(ackSeq, updateRtt: true, nowMs);

            uint bits = ackBits32;
            int offset = 1;
            while (bits != 0u && offset <= 32)
            {
                if ((bits & 1u) != 0u)
                {
                    ushort pastSeq = (ushort)(ackSeq - offset);
                    AckSingleDatagramSeq(pastSeq, updateRtt: false, nowMs);
                }

                bits >>= 1;
                offset++;
            }

            while (_oldestUnackedReliableSeq != _nextOutgoingReliableSeq)
            {
                int idx = _oldestUnackedReliableSeq % _windowSlots;
                if (_sendSlots[idx].Occupied && !_sendSlots[idx].Acked)
                {
                    break;
                }

                _sendSlots[idx].Occupied = false;
                _oldestUnackedReliableSeq++;
            }
        }

        private void AckSingleDatagramSeq(ushort dgramSeq, bool updateRtt, double nowMs)
        {
            int histIdx = dgramSeq & 0xFF;
            ref SentDatagramRecord rec = ref _sentDatagramHistory[histIdx];
            if (!rec.Active || rec.DatagramSeq != dgramSeq)
            {
                return;
            }

            rec.Active = false;

            if (updateRtt)
            {
                float sampleMs = (float)Math.Max(0.05, nowMs - rec.SentTimeMs);
                if (sampleMs < 5000.0f)
                {
                    float diff = MathF.Abs(sampleMs - SmoothedRttMs);
                    RttJitterMs = (RttJitterMs * 0.85f) + (diff * 0.15f);
                    SmoothedRttMs = (SmoothedRttMs * 0.85f) + (sampleMs * 0.15f);
                }
            }

            if (rec.HasReliablePayload)
            {
                int slotIdx = rec.ReliableSeq % _windowSlots;
                ref PendingSendSlot slot = ref _sendSlots[slotIdx];
                if (slot.Occupied && !slot.Acked && slot.ReliableSeq == rec.ReliableSeq)
                {
                    slot.Acked = true;
                    TotalAckedReliablePackets++;
                    if (PendingUnackedCount > 0)
                    {
                        PendingUnackedCount--;
                    }
                }
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private void RecordSentDatagram(ushort dgramSeq, bool hasReliable, ushort reliableSeq, double nowMs)
        {
            int histIdx = dgramSeq & 0xFF;
            _sentDatagramHistory[histIdx] = new SentDatagramRecord
            {
                Active = true,
                DatagramSeq = dgramSeq,
                HasReliablePayload = hasReliable,
                ReliableSeq = reliableSeq,
                SentTimeMs = nowMs
            };
        }
    }
}
