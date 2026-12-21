#nullable enable
using System;
using System.Threading;

namespace Stratocraft.Networking.Transport
{
    /// <summary>
    /// Shared zero-allocation in-memory virtual switch connecting multiple <see cref="InMemoryLoopbackTransport"/>
    /// endpoints for Mode 1 (Singleplayer authoritative local tick loop) and deterministic packet-loss tests.
    /// </summary>
    public sealed class InMemoryLoopbackHub
    {
        private readonly object _gate = new object();
        private readonly InMemoryLoopbackTransport?[] _portToNode = new InMemoryLoopbackTransport?[65536];
        private int _nextEphemeralPort = 30000;

        public InMemoryLoopbackHub(int maxNodes = 1280)
        {
            _ = maxNodes;
        }

        public static InMemoryLoopbackHub Shared { get; } = new InMemoryLoopbackHub(1280);

        internal ushort BindNode(InMemoryLoopbackTransport transport, ushort requestedPort)
        {
            lock (_gate)
            {
                ushort assignedPort = requestedPort;
                if (assignedPort == 0)
                {
                    for (int attempt = 0; attempt < 32768; attempt++)
                    {
                        int next = Interlocked.Increment(ref _nextEphemeralPort);
                        ushort candidatePort = (ushort)(10000 + ((uint)next % 50000u));
                        if (_portToNode[candidatePort] == null)
                        {
                            assignedPort = candidatePort;
                            break;
                        }
                    }

                    if (assignedPort == 0)
                    {
                        return 0;
                    }
                }
                else if (_portToNode[assignedPort] != null && !ReferenceEquals(_portToNode[assignedPort], transport))
                {
                    return 0;
                }

                Volatile.Write(ref _portToNode[assignedPort], transport);
                return assignedPort;
            }
        }

        internal void UnbindNode(InMemoryLoopbackTransport transport)
        {
            lock (_gate)
            {
                ushort p = transport.LocalPort;
                if (ReferenceEquals(_portToNode[p], transport))
                {
                    Volatile.Write(ref _portToNode[p], null);
                }
            }
        }

        internal bool RouteDatagram(
            in NetworkEndpoint sender,
            in NetworkEndpoint destination,
            ReadOnlySpan<byte> payload)
        {
            ushort targetPort = destination.Port;
            InMemoryLoopbackTransport? target = Volatile.Read(ref _portToNode[targetPort]);
            if (target == null || !target.IsBound)
            {
                return false;
            }

            return target.EnqueueIncoming(in sender, payload);
        }
    }

    /// <summary>
    /// Zero-GC ring-buffered in-memory transport for Mode 1 Singleplayer authoritative server+client
    /// and deterministic packet loss / reorder simulation.
    /// </summary>
    public sealed class InMemoryLoopbackTransport : INetworkTransport
    {
        public const int MaxDatagramBytes = 2048;

        private struct QueuedDatagramMeta
        {
            public NetworkEndpoint Sender;
            public int Length;
        }

        private readonly InMemoryLoopbackHub _hub;
        private readonly object _ringLock = new object();
        private readonly int _ringCapacity;
        private readonly byte[] _ringPayloadSlab;
        private readonly QueuedDatagramMeta[] _ringMeta;
        private int _head;
        private int _tail;
        private int _count;

        private bool _isBound;
        private ushort _localPort;
        private NetworkEndpoint _localEndpoint;
        private uint _prngState;

        /// <summary>Simulated incoming packet drop probability in [0.0 .. 1.0] (0.0 in production).</summary>
        public float SimulatedPacketLossRate01 { get; set; }

        /// <summary>Simulated adjacent packet swap/reorder probability in [0.0 .. 1.0] (0.0 in production).</summary>
        public float SimulatedReorderRate01 { get; set; }

        public long TotalSentDatagrams { get; private set; }
        public long TotalReceivedDatagrams { get; private set; }
        public long TotalSimulatedDrops { get; private set; }

        public InMemoryLoopbackTransport(
            InMemoryLoopbackHub? hub = null,
            int ringCapacity = 512,
            uint deterministicPrngSeed = 0x53431453u)
        {
            _hub = hub ?? InMemoryLoopbackHub.Shared;
            _ringCapacity = Math.Max(16, ringCapacity);
            _ringPayloadSlab = new byte[_ringCapacity * MaxDatagramBytes];
            _ringMeta = new QueuedDatagramMeta[_ringCapacity];
            _prngState = deterministicPrngSeed == 0 ? 0x53431453u : deterministicPrngSeed;
        }

        public bool IsBound => _isBound;
        public ushort LocalPort => _localPort;
        public NetworkEndpoint LocalEndpoint => _localEndpoint;

        public bool TryBind(ushort port, int maxPeers)
        {
            _ = maxPeers;
            if (_isBound)
            {
                return false;
            }

            ushort assigned = _hub.BindNode(this, port);
            if (assigned == 0)
            {
                return false;
            }

            _localPort = assigned;
            _localEndpoint = NetworkEndpoint.Loopback(assigned);
            _isBound = true;
            return true;
        }

        public int SendDatagram(in NetworkEndpoint destination, ReadOnlySpan<byte> datagram)
        {
            if (!_isBound || datagram.Length == 0 || datagram.Length > MaxDatagramBytes)
            {
                return -1;
            }

            TotalSentDatagrams++;
            bool delivered = _hub.RouteDatagram(in _localEndpoint, in destination, datagram);
            return delivered ? datagram.Length : 0;
        }

        internal bool EnqueueIncoming(in NetworkEndpoint sender, ReadOnlySpan<byte> datagram)
        {
            if (!_isBound || datagram.Length > MaxDatagramBytes)
            {
                return false;
            }

            lock (_ringLock)
            {
                if (SimulatedPacketLossRate01 > 0.0f)
                {
                    float roll = NextRandom01Unlocked();
                    if (roll < SimulatedPacketLossRate01)
                    {
                        TotalSimulatedDrops++;
                        return true;
                    }
                }

                if (_count >= _ringCapacity)
                {
                    // Drop oldest on ring saturation (UDP tail-drop equivalent, 0 B GC)
                    _head = (_head + 1) % _ringCapacity;
                    _count--;
                }

                int writeSlot = _tail;
                _tail = (_tail + 1) % _ringCapacity;
                _count++;

                datagram.CopyTo(_ringPayloadSlab.AsSpan(writeSlot * MaxDatagramBytes, datagram.Length));
                _ringMeta[writeSlot] = new QueuedDatagramMeta
                {
                    Sender = sender,
                    Length = datagram.Length
                };

                if (SimulatedReorderRate01 > 0.0f && _count >= 2 && NextRandom01Unlocked() < SimulatedReorderRate01)
                {
                    int prevSlot = (writeSlot - 1 + _ringCapacity) % _ringCapacity;
                    SwapSlotsUnlocked(prevSlot, writeSlot);
                }

                return true;
            }
        }

        public bool TryPollEvent(
            Span<byte> receiveBuffer,
            out TransportEventKind eventKind,
            out NetworkEndpoint remotePeer,
            out int bytesWritten)
        {
            if (!_isBound)
            {
                eventKind = TransportEventKind.None;
                remotePeer = default;
                bytesWritten = 0;
                return false;
            }

            lock (_ringLock)
            {
                if (_count == 0)
                {
                    eventKind = TransportEventKind.None;
                    remotePeer = default;
                    bytesWritten = 0;
                    return false;
                }

                int readSlot = _head;
                QueuedDatagramMeta meta = _ringMeta[readSlot];
                if (receiveBuffer.Length < meta.Length)
                {
                    eventKind = TransportEventKind.SocketError;
                    remotePeer = meta.Sender;
                    bytesWritten = 0;
                    _head = (_head + 1) % _ringCapacity;
                    _count--;
                    return true;
                }

                _ringPayloadSlab.AsSpan(readSlot * MaxDatagramBytes, meta.Length).CopyTo(receiveBuffer);
                _head = (_head + 1) % _ringCapacity;
                _count--;

                TotalReceivedDatagrams++;
                eventKind = TransportEventKind.DataReceived;
                remotePeer = meta.Sender;
                bytesWritten = meta.Length;
                return true;
            }
        }

        private float NextRandom01Unlocked()
        {
            uint x = _prngState;
            x ^= x << 13;
            x ^= x >> 17;
            x ^= x << 5;
            _prngState = x;
            return (x & 0x00FFFFFFu) * (1.0f / 16777216.0f);
        }

        private void SwapSlotsUnlocked(int slotA, int slotB)
        {
            Span<byte> temp = stackalloc byte[MaxDatagramBytes];
            int lenA = _ringMeta[slotA].Length;
            int lenB = _ringMeta[slotB].Length;

            _ringPayloadSlab.AsSpan(slotA * MaxDatagramBytes, lenA).CopyTo(temp);
            _ringPayloadSlab.AsSpan(slotB * MaxDatagramBytes, lenB)
                .CopyTo(_ringPayloadSlab.AsSpan(slotA * MaxDatagramBytes, lenB));
            temp.Slice(0, lenA).CopyTo(_ringPayloadSlab.AsSpan(slotB * MaxDatagramBytes, lenA));

            QueuedDatagramMeta metaTmp = _ringMeta[slotA];
            _ringMeta[slotA] = _ringMeta[slotB];
            _ringMeta[slotB] = metaTmp;
        }

        public void Dispose()
        {
            if (_isBound)
            {
                _isBound = false;
                _hub.UnbindNode(this);
            }
        }
    }
}
