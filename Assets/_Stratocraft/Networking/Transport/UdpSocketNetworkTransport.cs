#nullable enable
using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;

namespace Stratocraft.Networking.Transport
{
    /// <summary>
    /// Real non-blocking OS UDP socket transport supporting ephemeral ports (127.0.0.1:0), LAN/WAN IPv4,
    /// Windows SIO_UDP_CONNRESET protection, and zero steady-state GC allocations on .NET 8+/10+ via
    /// pre-allocated <see cref="SocketAddress"/> buffers (with full Unity 6 .NET Standard 2.1 compatibility).
    /// </summary>
    public sealed class UdpSocketNetworkTransport : INetworkTransport
    {
        private const int SioUdpConnReset = -1744830452; // 0x9800000C on Windows Winsock2
        private const int DefaultSocketBufferBytes = 1024 * 1024; // 1 MB OS kernel buffer for 200p bursts

        private Socket? _socket;
        private bool _isBound;
        private ushort _localPort;
        private uint _prngState = 0x9E3779B9u;

#if NET8_0_OR_GREATER
        private readonly SocketAddress _sendSocketAddress;
        private readonly SocketAddress _recvSocketAddress;
#else
        private readonly byte[] _sendScratchBuffer = new byte[2048];
        private readonly byte[] _recvScratchBuffer = new byte[2048];
        private readonly Dictionary<NetworkEndpoint, IPEndPoint> _endpointCache = new Dictionary<NetworkEndpoint, IPEndPoint>(256);
        private EndPoint _anyEndPoint = new IPEndPoint(IPAddress.Any, 0);
#endif

        /// <summary>Optional incoming packet drop simulator [0..1] for real-socket loss resilience testing.</summary>
        public float SimulatedPacketLossRate01 { get; set; }

        public long TotalSentDatagrams { get; private set; }
        public long TotalReceivedDatagrams { get; private set; }
        public long TotalSentBytes { get; private set; }
        public long TotalReceivedBytes { get; private set; }

        public UdpSocketNetworkTransport()
        {
#if NET8_0_OR_GREATER
            _sendSocketAddress = new IPEndPoint(IPAddress.Loopback, 7777).Serialize();
            _recvSocketAddress = new IPEndPoint(IPAddress.Any, 0).Serialize();
#endif
        }

        public bool IsBound => _isBound;
        public ushort LocalPort => _localPort;

        public bool TryBind(ushort port, int maxPeers)
        {
            _ = maxPeers;
            if (_isBound)
            {
                return false;
            }

            Socket? sock = null;
            try
            {
                sock = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
                sock.Blocking = false;
                sock.ReceiveBufferSize = DefaultSocketBufferBytes;
                sock.SendBufferSize = DefaultSocketBufferBytes;

                DisableWindowsUdpConnectionReset(sock);

                sock.Bind(new IPEndPoint(IPAddress.Any, port));
                if (sock.LocalEndPoint is IPEndPoint localEp)
                {
                    _localPort = (ushort)localEp.Port;
                }
                else
                {
                    _localPort = port;
                }

                _socket = sock;
                _isBound = true;
                return true;
            }
            catch (SocketException)
            {
                sock?.Dispose();
                return false;
            }
            catch (ObjectDisposedException)
            {
                sock?.Dispose();
                return false;
            }
        }

        public int SendDatagram(in NetworkEndpoint destination, ReadOnlySpan<byte> datagram)
        {
            Socket? sock = _socket;
            if (!_isBound || sock == null || datagram.Length == 0 || datagram.Length > 2048)
            {
                return -1;
            }

            if (!destination.TryGetIPv4Bytes(out byte ipA, out byte ipB, out byte ipC, out byte ipD) || destination.Port == 0)
            {
                return -1;
            }

            try
            {
#if NET8_0_OR_GREATER
                // Mutate pre-allocated 16-byte AF_INET SocketAddress in-place: 0 B GC!
                _sendSocketAddress[2] = (byte)(destination.Port >> 8);
                _sendSocketAddress[3] = (byte)(destination.Port & 0xFF);
                _sendSocketAddress[4] = ipA;
                _sendSocketAddress[5] = ipB;
                _sendSocketAddress[6] = ipC;
                _sendSocketAddress[7] = ipD;

                int sent = sock.SendTo(datagram, SocketFlags.None, _sendSocketAddress);
#else
                if (!_endpointCache.TryGetValue(destination, out IPEndPoint? cachedEp))
                {
                    cachedEp = destination.ToIPEndPoint();
                    _endpointCache[destination] = cachedEp;
                }

                datagram.CopyTo(_sendScratchBuffer.AsSpan(0, datagram.Length));
                int sent = sock.SendTo(_sendScratchBuffer, 0, datagram.Length, SocketFlags.None, cachedEp);
#endif
                if (sent > 0)
                {
                    TotalSentDatagrams++;
                    TotalSentBytes += sent;
                }

                return sent;
            }
            catch (SocketException ex) when (
                ex.SocketErrorCode == SocketError.WouldBlock ||
                ex.SocketErrorCode == SocketError.ConnectionReset ||
                ex.SocketErrorCode == SocketError.Interrupted)
            {
                return 0;
            }
            catch (SocketException)
            {
                return -1;
            }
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

            Socket? sock = _socket;
            if (!_isBound || sock == null)
            {
                return false;
            }

            while (true)
            {
                try
                {
                    if ( sock.Available == 0 && !sock.Poll(0, SelectMode.SelectRead))
                    {
                        return false;
                    }

#if NET8_0_OR_GREATER
                    int read = sock.ReceiveFrom(receiveBuffer, SocketFlags.None, _recvSocketAddress);
                    if (read <= 0)
                    {
                        return false;
                    }

                    ushort remotePort = (ushort)((_recvSocketAddress[2] << 8) | _recvSocketAddress[3]);
                    remotePeer = NetworkEndpoint.FromIPv4(
                        _recvSocketAddress[4],
                        _recvSocketAddress[5],
                        _recvSocketAddress[6],
                        _recvSocketAddress[7],
                        remotePort);
#else
                    EndPoint remoteEp = _anyEndPoint;
                    int read = sock.ReceiveFrom(_recvScratchBuffer, 0, _recvScratchBuffer.Length, SocketFlags.None, ref remoteEp);
                    if (read <= 0 || read > receiveBuffer.Length)
                    {
                        return false;
                    }

                    _recvScratchBuffer.AsSpan(0, read).CopyTo(receiveBuffer);
                    remotePeer = remoteEp is IPEndPoint ipEp
                        ? NetworkEndpoint.FromIPEndPoint(ipEp)
                        : default;
#endif

                    if (SimulatedPacketLossRate01 > 0.0f && NextRandom01() < SimulatedPacketLossRate01)
                    {
                        // Simulated packet drop; loop to check if another datagram is queued
                        remotePeer = default;
                        continue;
                    }

                    TotalReceivedDatagrams++;
                    TotalReceivedBytes += read;
                    bytesWritten = read;
                    eventKind = TransportEventKind.DataReceived;
                    return true;
                }
                catch (SocketException ex) when (ex.SocketErrorCode == SocketError.ConnectionReset)
                {
                    // Windows ICMP Port Unreachable from a departed UDP peer; ignore and continue polling
                    continue;
                }
                catch (SocketException ex) when (
                    ex.SocketErrorCode == SocketError.WouldBlock ||
                    ex.SocketErrorCode == SocketError.TryAgain)
                {
                    return false;
                }
                catch (SocketException)
                {
                    eventKind = TransportEventKind.SocketError;
                    return true;
                }
                catch (ObjectDisposedException)
                {
                    return false;
                }
            }
        }

        private static void DisableWindowsUdpConnectionReset(Socket sock)
        {
            try
            {
                sock.IOControl((IOControlCode)SioUdpConnReset, new byte[] { 0, 0, 0, 0 }, null);
            }
            catch
            {
                // Non-Windows platforms (Linux/macOS) do not need or support SIO_UDP_CONNRESET.
            }
        }

        private float NextRandom01()
        {
            uint x = _prngState;
            x ^= x << 13;
            x ^= x >> 17;
            x ^= x << 5;
            _prngState = x;
            return (x & 0x00FFFFFFu) * (1.0f / 16777216.0f);
        }

        public void Dispose()
        {
            _isBound = false;
            Socket? sock = _socket;
            _socket = null;
            if (sock != null)
            {
                try
                {
                    sock.Close();
                }
                catch
                {
                    // Ignore shutdown races.
                }
                sock.Dispose();
            }
        }
    }
}
