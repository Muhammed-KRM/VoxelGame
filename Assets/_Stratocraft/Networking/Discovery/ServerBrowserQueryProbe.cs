#nullable enable
using System;
using System.Buffers.Binary;
using System.Diagnostics;
using Stratocraft.Networking.Config;
using Stratocraft.Networking.Transport;
using Stratocraft.Networking.Wire;

namespace Stratocraft.Networking.Discovery
{
    [Flags]
    public enum ServerPongFlags : byte
    {
        None = 0,
        HasPassword = 1 << 0,
        IsModded = 1 << 1,
        PvpEnabled = 1 << 2,
        IsDedicated = 1 << 3,
        IsOfficial = 1 << 4
    }

    /// <summary>
    /// Decoded 160-Byte <c>SC_PONG</c> server browser status response with measured RTT in milliseconds.
    /// </summary>
    public readonly struct ServerBrowserPongInfo
    {
        public readonly NetworkEndpoint ServerEndpoint;
        public readonly byte ProtocolVersion;
        public readonly ServerPongFlags Flags;
        public readonly long EchoTimestampTicks;
        public readonly uint Nonce32;
        public readonly ushort CurrentPlayers;
        public readonly ushort MaxPlayers;
        public readonly ushort QueueCount;
        public readonly ushort WorldDay;
        public readonly byte SeasonId;
        public readonly ulong ModManifestSha256Trunc64;
        public readonly ulong WorldRulesSummaryBitpack64;
        public readonly string ServerName;
        public readonly string RegionCode;
        public readonly string MapAndModeTags;
        public readonly float PingMs;

        public bool HasPassword => (Flags & ServerPongFlags.HasPassword) != 0;
        public bool IsModded => (Flags & ServerPongFlags.IsModded) != 0;
        public bool PvpEnabled => (Flags & ServerPongFlags.PvpEnabled) != 0;
        public bool IsDedicated => (Flags & ServerPongFlags.IsDedicated) != 0;
        public bool IsOfficial => (Flags & ServerPongFlags.IsOfficial) != 0;

        public ServerBrowserPongInfo(
            NetworkEndpoint serverEndpoint,
            byte protocolVersion,
            ServerPongFlags flags,
            long echoTimestampTicks,
            uint nonce32,
            ushort currentPlayers,
            ushort maxPlayers,
            ushort queueCount,
            ushort worldDay,
            byte seasonId,
            ulong modManifestSha256Trunc64,
            ulong worldRulesSummaryBitpack64,
            string serverName,
            string regionCode,
            string mapAndModeTags,
            float pingMs)
        {
            ServerEndpoint = serverEndpoint;
            ProtocolVersion = protocolVersion;
            Flags = flags;
            EchoTimestampTicks = echoTimestampTicks;
            Nonce32 = nonce32;
            CurrentPlayers = currentPlayers;
            MaxPlayers = maxPlayers;
            QueueCount = queueCount;
            WorldDay = worldDay;
            SeasonId = seasonId;
            ModManifestSha256Trunc64 = modManifestSha256Trunc64;
            WorldRulesSummaryBitpack64 = worldRulesSummaryBitpack64;
            ServerName = serverName;
            RegionCode = regionCode;
            MapAndModeTags = mapAndModeTags;
            PingMs = pingMs;
        }
    }

    /// <summary>
    /// Stateless DoS-resistant 24-Byte <c>SC_PING</c> / 160-Byte <c>SC_PONG</c> query probe for the
    /// Public &amp; LAN Server Browser (name, region, map/mode tags, players/max, ping ms, password flag,
    /// Zero-Trust mod SHA-256 summary, and WorldRules bitpack).
    /// </summary>
    public sealed class ServerBrowserQueryProbe : IDisposable
    {
        public const uint PingMagic = 0x53435047u; // "SCPG"
        public const uint PongMagic = 0x5343504Eu; // "SCPN"
        public const int PingByteSize = 24;
        public const int PongByteSize = 160;

        private readonly INetworkTransport _transport;
        private readonly bool _ownsTransport;
        private readonly byte[] _ioBuffer = new byte[256];
        private uint _nonceCounter = 0x10203040u;

        public ServerBrowserQueryProbe(INetworkTransport? customTransport = null)
        {
            if (customTransport != null)
            {
                _transport = customTransport;
                _ownsTransport = false;
            }
            else
            {
                var udp = new UdpSocketNetworkTransport();
                udp.TryBind(0, 64);
                _transport = udp;
                _ownsTransport = true;
            }
        }

        public ushort LocalPort => _transport.LocalPort;

        public static bool IsStatelessPingDatagram(ReadOnlySpan<byte> datagram)
        {
            return datagram.Length == PingByteSize &&
                   BinaryPrimitives.ReadUInt32LittleEndian(datagram.Slice(0, 4)) == PingMagic;
        }

        public static bool IsStatelessPongDatagram(ReadOnlySpan<byte> datagram)
        {
            return datagram.Length == PongByteSize &&
                   BinaryPrimitives.ReadUInt32LittleEndian(datagram.Slice(0, 4)) == PongMagic;
        }

        public static int EncodePing(long clientTimestampTicks, uint nonce32, Span<byte> dst24)
        {
            if (dst24.Length < PingByteSize)
            {
                return -1;
            }

            dst24.Slice(0, PingByteSize).Clear();
            BinaryPrimitives.WriteUInt32LittleEndian(dst24.Slice(0, 4), PingMagic);
            dst24[4] = WirePacketHeader.CurrentProtocolVersion;
            BinaryPrimitives.WriteInt64LittleEndian(dst24.Slice(8, 8), clientTimestampTicks);
            BinaryPrimitives.WriteUInt32LittleEndian(dst24.Slice(16, 4), nonce32);
            uint crc = StratocraftWireProtocol.ComputeXxh32(dst24.Slice(0, 20));
            BinaryPrimitives.WriteUInt32LittleEndian(dst24.Slice(20, 4), crc);
            return PingByteSize;
        }

        public static bool TryDecodePing(ReadOnlySpan<byte> datagram, out long clientTimestampTicks, out uint nonce32)
        {
            clientTimestampTicks = 0;
            nonce32 = 0;
            if (!IsStatelessPingDatagram(datagram))
            {
                return false;
            }

            uint expectedCrc = StratocraftWireProtocol.ComputeXxh32(datagram.Slice(0, 20));
            if (BinaryPrimitives.ReadUInt32LittleEndian(datagram.Slice(20, 4)) != expectedCrc)
            {
                return false;
            }

            clientTimestampTicks = BinaryPrimitives.ReadInt64LittleEndian(datagram.Slice(8, 8));
            nonce32 = BinaryPrimitives.ReadUInt32LittleEndian(datagram.Slice(16, 4));
            return true;
        }

        /// <summary>
        /// Encodes a stateless 160-Byte <c>SC_PONG</c> response directly from <see cref="WorldServerConfig"/> (0 B GC).
        /// </summary>
        public static int EncodePongFromConfig(
            WorldServerConfig config,
            ushort currentPlayers,
            ushort queueCount,
            long echoTimestampTicks,
            uint nonce32,
            Span<byte> dst160)
        {
            if (dst160.Length < PongByteSize)
            {
                return -1;
            }

            dst160.Slice(0, PongByteSize).Clear();
            ServerPongFlags flags = ServerPongFlags.None;
            if (config.HasPassword) flags |= ServerPongFlags.HasPassword;
            if (config.IsModded) flags |= ServerPongFlags.IsModded;
            if (config.PvpEnabled) flags |= ServerPongFlags.PvpEnabled;
            if (config.IsDedicatedServer) flags |= ServerPongFlags.IsDedicated;
            if (config.IsOfficialServer) flags |= ServerPongFlags.IsOfficial;

            BinaryPrimitives.WriteUInt32LittleEndian(dst160.Slice(0, 4), PongMagic);
            dst160[4] = WirePacketHeader.CurrentProtocolVersion;
            dst160[5] = (byte)flags;
            dst160[6] = config.CurrentSeasonId;
            dst160[7] = 0;
            BinaryPrimitives.WriteInt64LittleEndian(dst160.Slice(8, 8), echoTimestampTicks);
            BinaryPrimitives.WriteUInt32LittleEndian(dst160.Slice(16, 4), nonce32);
            BinaryPrimitives.WriteUInt16LittleEndian(dst160.Slice(20, 2), currentPlayers);
            BinaryPrimitives.WriteUInt16LittleEndian(dst160.Slice(22, 2), (ushort)Math.Clamp(config.MaxPlayers, 1, ushort.MaxValue));
            BinaryPrimitives.WriteUInt16LittleEndian(dst160.Slice(24, 2), queueCount);
            BinaryPrimitives.WriteUInt16LittleEndian(dst160.Slice(26, 2), config.CurrentWorldDay);
            BinaryPrimitives.WriteUInt64LittleEndian(dst160.Slice(28, 8), config.ComputeModManifestSummaryHash64());
            BinaryPrimitives.WriteUInt64LittleEndian(dst160.Slice(36, 8), config.WorldRulesSummaryBitpack64);

            // Offset 44..91: ServerName (48 B), 92..103: RegionCode (12 B), 104..155: Map+Mode+Tags (52 B), 156..159: XXH32 (4 B)
            LanDiscoveryBeacon.WriteFixedUtf8(config.ServerName, dst160.Slice(44, 48));
            LanDiscoveryBeacon.WriteFixedUtf8(config.RegionCode, dst160.Slice(92, 12));
            string combinedTags = $"{config.MapName}|{config.GameModeTag}|{config.RuleTags}";
            LanDiscoveryBeacon.WriteFixedUtf8(combinedTags, dst160.Slice(104, 52));

            uint crc = StratocraftWireProtocol.ComputeXxh32(dst160.Slice(0, 156));
            BinaryPrimitives.WriteUInt32LittleEndian(dst160.Slice(156, 4), crc);
            return PongByteSize;
        }

        public static bool TryDecodePong(
            ReadOnlySpan<byte> datagram,
            NetworkEndpoint senderEndpoint,
            long nowStopwatchTicks,
            out ServerBrowserPongInfo pong)
        {
            pong = default;
            if (!IsStatelessPongDatagram(datagram))
            {
                return false;
            }

            uint expectedCrc = StratocraftWireProtocol.ComputeXxh32(datagram.Slice(0, 156));
            if (BinaryPrimitives.ReadUInt32LittleEndian(datagram.Slice(156, 4)) != expectedCrc)
            {
                return false;
            }

            byte proto = datagram[4];
            ServerPongFlags flags = (ServerPongFlags)datagram[5];
            byte season = datagram[6];
            long echoTicks = BinaryPrimitives.ReadInt64LittleEndian(datagram.Slice(8, 8));
            uint nonce = BinaryPrimitives.ReadUInt32LittleEndian(datagram.Slice(16, 4));
            ushort curPlayers = BinaryPrimitives.ReadUInt16LittleEndian(datagram.Slice(20, 2));
            ushort maxPlayers = BinaryPrimitives.ReadUInt16LittleEndian(datagram.Slice(22, 2));
            ushort queueCount = BinaryPrimitives.ReadUInt16LittleEndian(datagram.Slice(24, 2));
            ushort worldDay = BinaryPrimitives.ReadUInt16LittleEndian(datagram.Slice(26, 2));
            ulong modHash = BinaryPrimitives.ReadUInt64LittleEndian(datagram.Slice(28, 8));
            ulong rulesPack = BinaryPrimitives.ReadUInt64LittleEndian(datagram.Slice(36, 8));

            string serverName = LanDiscoveryBeacon.ReadFixedUtf8(datagram.Slice(44, 48));
            string regionCode = LanDiscoveryBeacon.ReadFixedUtf8(datagram.Slice(92, 12));
            string mapAndMode = LanDiscoveryBeacon.ReadFixedUtf8(datagram.Slice(104, 52));

            long elapsedTicks = Math.Max(0L, nowStopwatchTicks - echoTicks);
            float rttMs = (float)((elapsedTicks * 1000.0) / Stopwatch.Frequency);

            pong = new ServerBrowserPongInfo(
                senderEndpoint,
                proto,
                flags,
                echoTicks,
                nonce,
                curPlayers,
                maxPlayers,
                queueCount,
                worldDay,
                season,
                modHash,
                rulesPack,
                serverName,
                regionCode,
                mapAndMode,
                rttMs);
            return true;
        }

        public uint SendPing(in NetworkEndpoint targetServer)
        {
            if (!_transport.IsBound)
            {
                _transport.TryBind(0, 64);
            }

            uint nonce = ++_nonceCounter;
            EncodePing(Stopwatch.GetTimestamp(), nonce, _ioBuffer.AsSpan(0, PingByteSize));
            _transport.SendDatagram(in targetServer, _ioBuffer.AsSpan(0, PingByteSize));
            return nonce;
        }

        public bool TryPollPong(out ServerBrowserPongInfo pongInfo)
        {
            pongInfo = default;
            while (_transport.TryPollEvent(_ioBuffer, out TransportEventKind kind, out NetworkEndpoint remote, out int bytes))
            {
                if (kind == TransportEventKind.DataReceived &&
                    bytes == PongByteSize &&
                    TryDecodePong(_ioBuffer.AsSpan(0, bytes), remote, Stopwatch.GetTimestamp(), out pongInfo))
                {
                    return true;
                }
            }

            return false;
        }

        public void Dispose()
        {
            if (_ownsTransport)
            {
                _transport.Dispose();
            }
        }
    }

    /// <summary>
    /// Alias matching DOK4 naming convention (<c>ServerBrowserPingProbe</c>) alongside <see cref="ServerBrowserQueryProbe"/>.
    /// </summary>
    public sealed class ServerBrowserPingProbe : IDisposable
    {
        private readonly ServerBrowserQueryProbe _inner;

        public ServerBrowserPingProbe(INetworkTransport? customTransport = null)
        {
            _inner = new ServerBrowserQueryProbe(customTransport);
        }

        public uint SendPing(in NetworkEndpoint targetServer) => _inner.SendPing(in targetServer);
        public bool TryPollPong(out ServerBrowserPongInfo pongInfo) => _inner.TryPollPong(out pongInfo);
        public void Dispose() => _inner.Dispose();
    }
}
