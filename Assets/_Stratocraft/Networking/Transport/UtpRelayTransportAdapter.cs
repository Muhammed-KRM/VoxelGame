#nullable enable
using System;

namespace Stratocraft.Networking.Transport
{
    /// <summary>
    /// Pluggable relay driver contract allowing Unity Transport (UTP 2.x) + Unity Relay NAT-punchthrough
    /// allocations (or a mock relay server in standalone tests) to plug beneath <see cref="INetworkTransport"/>
    /// with zero gameplay or RUDP wire changes.
    /// </summary>
    public interface IRelayDatagramBackend : IDisposable
    {
        string AllocationJoinCode { get; }
        bool TryBindRelay(ushort localRelayId, int maxPeers);
        int SendRelayPayload(in NetworkEndpoint targetRelayPeer, ReadOnlySpan<byte> payload);
        bool TryDequeueRelayPayload(Span<byte> receiveBuffer, out NetworkEndpoint senderRelayPeer, out int bytesRead);
    }

    /// <summary>
    /// Adapter seam binding Unity Transport / Relay NAT traversal (for Invite-Code sessions behind carrier-grade NAT)
    /// directly onto <see cref="INetworkTransport"/>. Falls back gracefully to an inner transport (e.g. UDP or Loopback)
    /// when no external relay allocation backend is attached.
    /// </summary>
    public sealed class UtpRelayTransportAdapter : INetworkTransport
    {
        private readonly IRelayDatagramBackend? _relayBackend;
        private readonly INetworkTransport? _fallbackTransport;
        private bool _isBound;
        private ushort _localPort;

        public string ActiveRelayJoinCode => _relayBackend != null ? _relayBackend.AllocationJoinCode : string.Empty;
        public bool IsUsingRelayBackend => _relayBackend != null;
        public bool IsBound => _isBound;
        public ushort LocalPort => _localPort;

        public UtpRelayTransportAdapter(
            IRelayDatagramBackend? relayBackend = null,
            INetworkTransport? fallbackTransport = null)
        {
            _relayBackend = relayBackend;
            _fallbackTransport = fallbackTransport;
        }

        public bool TryBind(ushort port, int maxPeers)
        {
            if (_isBound)
            {
                return false;
            }

            if (_relayBackend != null)
            {
                ushort relayId = port == 0 ? (ushort)7777 : port;
                if (!_relayBackend.TryBindRelay(relayId, maxPeers))
                {
                    return false;
                }

                _localPort = relayId;
                _isBound = true;
                return true;
            }

            if (_fallbackTransport != null)
            {
                if (!_fallbackTransport.TryBind(port, maxPeers))
                {
                    return false;
                }

                _localPort = _fallbackTransport.LocalPort;
                _isBound = true;
                return true;
            }

            return false;
        }

        public int SendDatagram(in NetworkEndpoint destination, ReadOnlySpan<byte> datagram)
        {
            if (!_isBound)
            {
                return -1;
            }

            if (_relayBackend != null)
            {
                return _relayBackend.SendRelayPayload(in destination, datagram);
            }

            if (_fallbackTransport != null)
            {
                return _fallbackTransport.SendDatagram(in destination, datagram);
            }

            return -1;
        }

        public bool TryPollEvent(
            Span<byte> receiveBuffer,
            out TransportEventKind eventKind,
            out NetworkEndpoint remotePeer,
            out int bytesWritten)
        {
            eventKind = TransportEventKind.None;
            remotePeer = default;
            bytesWritten = 0;

            if (!_isBound)
            {
                return false;
            }

            if (_relayBackend != null)
            {
                if (_relayBackend.TryDequeueRelayPayload(receiveBuffer, out remotePeer, out bytesWritten))
                {
                    eventKind = TransportEventKind.DataReceived;
                    return true;
                }

                return false;
            }

            if (_fallbackTransport != null)
            {
                return _fallbackTransport.TryPollEvent(receiveBuffer, out eventKind, out remotePeer, out bytesWritten);
            }

            return false;
        }

        public void Dispose()
        {
            if (!_isBound)
            {
                return;
            }

            _isBound = false;
            _relayBackend?.Dispose();
            _fallbackTransport?.Dispose();
        }
    }
}
