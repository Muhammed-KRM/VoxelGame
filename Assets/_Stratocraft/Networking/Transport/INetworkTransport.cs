#nullable enable
using System;
using System.Buffers.Binary;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Runtime.CompilerServices;

namespace Stratocraft.Networking.Transport
{
    /// <summary>
    /// Logical delivery semantics multiplexed over a single UDP / Loopback transport datagram.
    /// </summary>
    public enum TransportChannel : byte
    {
        /// <summary>Latest-wins entity transform delta snapshots (no retransmit, no head-of-line blocking).</summary>
        UnreliableLatestSnapshot = 0,

        /// <summary>60 Hz authoritative client input command stream (drops out-of-order older commands).</summary>
        UnreliableSequencedInput = 1,

        /// <summary>Reliable ordered control stream (handshake, collapse seeds, CAS battery results, permissions).</summary>
        ReliableOrderedControl = 2,

        /// <summary>Reliable fragmented bulk stream (1200 B MTU LZ4 voxel chunks, rules &amp; mod manifests).</summary>
        ReliableChunkStream = 3,

        /// <summary>50 ms Morton-merged VFX packets and 14 B SwarmAnchorNetPacket batches.</summary>
        UnreliableVfxAndSwarm = 4
    }

    /// <summary>
    /// Zero-allocation transport poll event type.
    /// </summary>
    public enum TransportEventKind : byte
    {
        None = 0,
        DataReceived = 1,
        PeerDisconnected = 2,
        SocketError = 3
    }

    /// <summary>
    /// Value-type 20-byte endpoint identifier representing IPv4, IPv6, or virtual In-Memory Loopback peers
    /// with zero steady-state heap allocations.
    /// </summary>
    public readonly struct NetworkEndpoint : IEquatable<NetworkEndpoint>
    {
        private const ulong LoopbackTagHi = 0x5343_4C4F_4F50_0000UL;
        private const ulong IPv4MappedTagHi = 0x0000_0000_0000_FFFFUL;

        public readonly ulong PackedAddressHi;
        public readonly ulong PackedAddressLo;
        public readonly ushort Port;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public NetworkEndpoint(ulong packedAddressHi, ulong packedAddressLo, ushort port)
        {
            PackedAddressHi = packedAddressHi;
            PackedAddressLo = packedAddressLo;
            Port = port;
        }

        public bool IsValid => Port != 0 || PackedAddressHi != 0UL || PackedAddressLo != 0UL;
        public bool IsVirtualLoopback => PackedAddressHi == LoopbackTagHi;
        public bool IsIPv4 => PackedAddressHi == IPv4MappedTagHi;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static NetworkEndpoint Loopback(ushort virtualPeerId)
        {
            return new NetworkEndpoint(LoopbackTagHi, virtualPeerId, virtualPeerId == 0 ? (ushort)7777 : virtualPeerId);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static NetworkEndpoint FromIPv4(byte a, byte b, byte c, byte d, ushort port)
        {
            uint packed = ((uint)a << 24) | ((uint)b << 16) | ((uint)c << 8) | d;
            return new NetworkEndpoint(IPv4MappedTagHi, packed, port);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static NetworkEndpoint FromIPv4HostUInt32(uint ipv4BigEndianOrder, ushort port)
        {
            return new NetworkEndpoint(IPv4MappedTagHi, ipv4BigEndianOrder, port);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static NetworkEndpoint LocalhostIPv4(ushort port)
        {
            return FromIPv4(127, 0, 0, 1, port);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool TryGetIPv4Bytes(out byte a, out byte b, out byte c, out byte d)
        {
            if (PackedAddressHi == IPv4MappedTagHi)
            {
                uint v = (uint)PackedAddressLo;
                a = (byte)(v >> 24);
                b = (byte)(v >> 16);
                c = (byte)(v >> 8);
                d = (byte)v;
                return true;
            }

            if (PackedAddressHi == LoopbackTagHi)
            {
                a = 127;
                b = 0;
                c = 0;
                d = 1;
                return true;
            }

            a = 0;
            b = 0;
            c = 0;
            d = 0;
            return false;
        }

        public uint GetIPv4BigEndianUInt32()
        {
            if (PackedAddressHi == IPv4MappedTagHi)
            {
                return (uint)PackedAddressLo;
            }

            if (PackedAddressHi == LoopbackTagHi)
            {
                return 0x7F000001u;
            }

            return 0u;
        }

        public static NetworkEndpoint FromIPEndPoint(IPEndPoint endPoint)
        {
            if (endPoint == null)
            {
                throw new ArgumentNullException(nameof(endPoint));
            }

            IPAddress addr = endPoint.Address;
            if (addr.AddressFamily == AddressFamily.InterNetworkV6 && addr.IsIPv4MappedToIPv6)
            {
                addr = addr.MapToIPv4();
            }

            if (addr.AddressFamily == AddressFamily.InterNetwork)
            {
                Span<byte> b = stackalloc byte[4];
#if NET8_0_OR_GREATER
                addr.TryWriteBytes(b, out _);
#else
                byte[] raw = addr.GetAddressBytes();
                b[0] = raw[0];
                b[1] = raw[1];
                b[2] = raw[2];
                b[3] = raw[3];
#endif
                return FromIPv4(b[0], b[1], b[2], b[3], (ushort)endPoint.Port);
            }

            Span<byte> v6 = stackalloc byte[16];
#if NET8_0_OR_GREATER
            addr.TryWriteBytes(v6, out _);
#else
            byte[] raw6 = addr.GetAddressBytes();
            raw6.AsSpan(0, 16).CopyTo(v6);
#endif
            ulong hi = BinaryPrimitives.ReadUInt64BigEndian(v6.Slice(0, 8));
            ulong lo = BinaryPrimitives.ReadUInt64BigEndian(v6.Slice(8, 8));
            return new NetworkEndpoint(hi, lo, (ushort)endPoint.Port);
        }

        public IPEndPoint ToIPEndPoint()
        {
            if (TryGetIPv4Bytes(out byte a, out byte b, out byte c, out byte d))
            {
                long ipLong = a | ((long)b << 8) | ((long)c << 16) | ((long)d << 24);
                return new IPEndPoint(new IPAddress(ipLong), Port);
            }

            byte[] v6 = new byte[16];
            BinaryPrimitives.WriteUInt64BigEndian(v6.AsSpan(0, 8), PackedAddressHi);
            BinaryPrimitives.WriteUInt64BigEndian(v6.AsSpan(8, 8), PackedAddressLo);
            return new IPEndPoint(new IPAddress(v6), Port);
        }

        public static bool TryParse(string ipOrHostPort, ushort defaultPort, out NetworkEndpoint endpoint)
        {
            endpoint = default;
            if (string.IsNullOrWhiteSpace(ipOrHostPort))
            {
                return false;
            }

            string trimmed = ipOrHostPort.Trim();
            if (trimmed.StartsWith("loopback:", StringComparison.OrdinalIgnoreCase))
            {
                string idPart = trimmed.Substring("loopback:".Length);
                if (ushort.TryParse(idPart, NumberStyles.Integer, CultureInfo.InvariantCulture, out ushort peerId))
                {
                    endpoint = Loopback(peerId);
                    return true;
                }
                return false;
            }

            string hostPart = trimmed;
            ushort port = defaultPort;

            if (trimmed[0] == '[')
            {
                int closeBracket = trimmed.IndexOf(']');
                if (closeBracket <= 1)
                {
                    return false;
                }

                hostPart = trimmed.Substring(1, closeBracket - 1);
                if (closeBracket + 1 < trimmed.Length)
                {
                    if (trimmed[closeBracket + 1] != ':')
                    {
                        return false;
                    }

                    string portStr = trimmed.Substring(closeBracket + 2);
                    if (!ushort.TryParse(portStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out port) || port == 0)
                    {
                        return false;
                    }
                }
            }
            else
            {
                int firstColon = trimmed.IndexOf(':');
                int lastColon = trimmed.LastIndexOf(':');
                if (firstColon > 0 && firstColon == lastColon)
                {
                    hostPart = trimmed.Substring(0, firstColon);
                    string portStr = trimmed.Substring(firstColon + 1);
                    if (!ushort.TryParse(portStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out port) || port == 0)
                    {
                        return false;
                    }
                }
            }

            if (string.Equals(hostPart, "localhost", StringComparison.OrdinalIgnoreCase))
            {
                endpoint = LocalhostIPv4(port);
                return true;
            }

            if (IPAddress.TryParse(hostPart, out IPAddress? parsedIp))
            {
                endpoint = FromIPEndPoint(new IPEndPoint(parsedIp, port));
                return true;
            }

            return false;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool Equals(NetworkEndpoint other)
        {
            return PackedAddressHi == other.PackedAddressHi &&
                   PackedAddressLo == other.PackedAddressLo &&
                   Port == other.Port;
        }

        public override bool Equals(object? obj) => obj is NetworkEndpoint other && Equals(other);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public override int GetHashCode()
        {
            ulong mix = PackedAddressHi ^ (PackedAddressLo * 0x9E3779B97F4A7C15UL) ^ Port;
            return (int)(mix ^ (mix >> 32));
        }

        public static bool operator ==(NetworkEndpoint left, NetworkEndpoint right) => left.Equals(right);
        public static bool operator !=(NetworkEndpoint left, NetworkEndpoint right) => !left.Equals(right);

        public override string ToString()
        {
            if (IsVirtualLoopback)
            {
                return $"loopback:{PackedAddressLo}";
            }

            if (TryGetIPv4Bytes(out byte a, out byte b, out byte c, out byte d))
            {
                return $"{a}.{b}.{c}.{d}:{Port}";
            }

            return $"[{PackedAddressHi:x16}:{PackedAddressLo:x16}]:{Port}";
        }
    }

    /// <summary>
    /// Zero-GC Span-based datagram transport abstraction decoupling authoritative gameplay/protocol logic
    /// from Singleplayer Loopback, OS UDP sockets, Unity Transport/Relay, and ZoneTile Shard Routers.
    /// </summary>
    public interface INetworkTransport : IDisposable
    {
        bool IsBound { get; }
        ushort LocalPort { get; }
        bool TryBind(ushort port, int maxPeers);
        int SendDatagram(in NetworkEndpoint destination, ReadOnlySpan<byte> datagram);
        bool TryPollEvent(
            Span<byte> receiveBuffer,
            out TransportEventKind eventKind,
            out NetworkEndpoint remotePeer,
            out int bytesWritten);
    }
}
