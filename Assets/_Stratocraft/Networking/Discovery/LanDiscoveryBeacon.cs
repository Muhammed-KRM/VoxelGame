#nullable enable
using System;
using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Stratocraft.Networking.Transport;
using Stratocraft.Networking.Wire;

namespace Stratocraft.Networking.Discovery
{
    [Flags]
    public enum LanBeaconFlags : byte
    {
        None = 0,
        HasPassword = 1 << 0,
        IsModded = 1 << 1,
        PvpEnabled = 1 << 2,
        IsDedicated = 1 << 3
    }

    /// <summary>
    /// Decoded metadata from a 96-Byte UDP 47777 <c>SC_LAN_BEACON</c> broadcast packet.
    /// </summary>
    public readonly struct LanBeaconInfo
    {
        public readonly ushort NetcodePort;
        public readonly ushort CurrentPlayers;
        public readonly ushort MaxPlayers;
        public readonly ushort WorldDay;
        public readonly LanBeaconFlags Flags;
        public readonly uint RulesHash32;
        public readonly string RoomName;
        public readonly string HostName;
        public readonly string ModeAndRegionTag;
        public readonly NetworkEndpoint SenderEndpoint;

        public bool HasPassword => (Flags & LanBeaconFlags.HasPassword) != 0;
        public bool IsModded => (Flags & LanBeaconFlags.IsModded) != 0;
        public bool PvpEnabled => (Flags & LanBeaconFlags.PvpEnabled) != 0;
        public bool IsDedicated => (Flags & LanBeaconFlags.IsDedicated) != 0;

        public LanBeaconInfo(
            ushort netcodePort,
            ushort currentPlayers,
            ushort maxPlayers,
            ushort worldDay,
            LanBeaconFlags flags,
            uint rulesHash32,
            string roomName,
            string hostName,
            string modeAndRegionTag,
            NetworkEndpoint senderEndpoint = default)
        {
            NetcodePort = netcodePort;
            CurrentPlayers = currentPlayers;
            MaxPlayers = maxPlayers;
            WorldDay = worldDay;
            Flags = flags;
            RulesHash32 = rulesHash32;
            RoomName = roomName ?? string.Empty;
            HostName = hostName ?? string.Empty;
            ModeAndRegionTag = modeAndRegionTag ?? string.Empty;
            SenderEndpoint = senderEndpoint;
        }
    }

    /// <summary>
    /// Fixed 96-Byte UDP 47777 LAN discovery beacon encoder, decoder, non-blocking broadcaster, and listener.
    /// </summary>
    public sealed class LanDiscoveryBeacon : IDisposable
    {
        public const uint BeaconMagic = 0x53434C42u; // "SCLB"
        public const ushort DefaultLanPort = 47777;
        public const int BeaconByteSize = 96;

        private Socket? _socket;
        private ushort _boundPort;
        private readonly byte[] _scratch96 = new byte[BeaconByteSize];

        public bool IsBound => _socket != null;
        public ushort BoundPort => _boundPort;

        /// <summary>
        /// Encodes a fixed 96-Byte <c>SC_LAN_BEACON</c> datagram into <paramref name="dst96"/> (0 B GC).
        /// </summary>
        public static int EncodeBeacon(in LanBeaconInfo info, Span<byte> dst96)
        {
            if (dst96.Length < BeaconByteSize)
            {
                return -1;
            }

            dst96.Slice(0, BeaconByteSize).Clear();
            BinaryPrimitives.WriteUInt32LittleEndian(dst96.Slice(0, 4), BeaconMagic);
            dst96[4] = WirePacketHeader.CurrentProtocolVersion;
            dst96[5] = (byte)info.Flags;
            BinaryPrimitives.WriteUInt16LittleEndian(dst96.Slice(6, 2), info.NetcodePort);
            BinaryPrimitives.WriteUInt16LittleEndian(dst96.Slice(8, 2), info.CurrentPlayers);
            BinaryPrimitives.WriteUInt16LittleEndian(dst96.Slice(10, 2), info.MaxPlayers);
            BinaryPrimitives.WriteUInt16LittleEndian(dst96.Slice(12, 2), info.WorldDay);
            BinaryPrimitives.WriteUInt16LittleEndian(dst96.Slice(14, 2), 0); // Reserved alignment
            BinaryPrimitives.WriteUInt32LittleEndian(dst96.Slice(16, 4), info.RulesHash32);

            WriteFixedUtf8(info.RoomName, dst96.Slice(20, 32));
            WriteFixedUtf8(info.HostName, dst96.Slice(52, 16));
            WriteFixedUtf8(info.ModeAndRegionTag, dst96.Slice(68, 24));

            uint crc = StratocraftWireProtocol.ComputeXxh32(dst96.Slice(0, 92));
            BinaryPrimitives.WriteUInt32LittleEndian(dst96.Slice(92, 4), crc);
            return BeaconByteSize;
        }

        /// <summary>
        /// Verifies Magic + XXH32 and decodes a 96-Byte <c>SC_LAN_BEACON</c> datagram.
        /// </summary>
        public static bool TryDecodeBeacon(
            ReadOnlySpan<byte> datagram,
            NetworkEndpoint senderEndpoint,
            out LanBeaconInfo info)
        {
            info = default;
            if (datagram.Length < BeaconByteSize)
            {
                return false;
            }

            if (BinaryPrimitives.ReadUInt32LittleEndian(datagram.Slice(0, 4)) != BeaconMagic)
            {
                return false;
            }

            if (datagram[4] != WirePacketHeader.CurrentProtocolVersion)
            {
                return false;
            }

            uint expectedCrc = StratocraftWireProtocol.ComputeXxh32(datagram.Slice(0, 92));
            uint actualCrc = BinaryPrimitives.ReadUInt32LittleEndian(datagram.Slice(92, 4));
            if (expectedCrc != actualCrc)
            {
                return false;
            }

            LanBeaconFlags flags = (LanBeaconFlags)datagram[5];
            ushort netPort = BinaryPrimitives.ReadUInt16LittleEndian(datagram.Slice(6, 2));
            ushort curPlayers = BinaryPrimitives.ReadUInt16LittleEndian(datagram.Slice(8, 2));
            ushort maxPlayers = BinaryPrimitives.ReadUInt16LittleEndian(datagram.Slice(10, 2));
            ushort worldDay = BinaryPrimitives.ReadUInt16LittleEndian(datagram.Slice(12, 2));
            uint rulesHash = BinaryPrimitives.ReadUInt32LittleEndian(datagram.Slice(16, 4));

            string roomName = ReadFixedUtf8(datagram.Slice(20, 32));
            string hostName = ReadFixedUtf8(datagram.Slice(52, 16));
            string tag = ReadFixedUtf8(datagram.Slice(68, 24));

            NetworkEndpoint gameServerEp = senderEndpoint.TryGetIPv4Bytes(out byte a, out byte b, out byte c, out byte d)
                ? NetworkEndpoint.FromIPv4(a, b, c, d, netPort)
                : NetworkEndpoint.LocalhostIPv4(netPort);

            info = new LanBeaconInfo(
                netPort,
                curPlayers,
                maxPlayers,
                worldDay,
                flags,
                rulesHash,
                roomName,
                hostName,
                tag,
                gameServerEp);
            return true;
        }

        public bool TryBindListener(ushort port = DefaultLanPort, bool allowSharedAddressReuse = true)
        {
            if (_socket != null)
            {
                return false;
            }

            Socket? sock = null;
            try
            {
                sock = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
                sock.Blocking = false;
                sock.EnableBroadcast = true;
                if (allowSharedAddressReuse)
                {
                    sock.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                }

                sock.Bind(new IPEndPoint(IPAddress.Any, port));
                _boundPort = sock.LocalEndPoint is IPEndPoint ep ? (ushort)ep.Port : port;
                _socket = sock;
                return true;
            }
            catch (SocketException)
            {
                sock?.Dispose();
                return false;
            }
        }

        public bool TryBindBroadcaster()
        {
            return TryBindListener(0, allowSharedAddressReuse: false);
        }

        /// <summary>
        /// Broadcasts a 96-Byte LAN beacon to 127.0.0.1:<paramref name="targetPort"/> (and optionally 255.255.255.255).
        /// </summary>
        public int BroadcastBeacon(in LanBeaconInfo info, ushort targetPort = DefaultLanPort, bool includeSubnetBroadcast = false)
        {
            if (_socket == null && !TryBindBroadcaster())
            {
                return -1;
            }

            Socket sock = _socket!;
            EncodeBeacon(in info, _scratch96);

            int sentBytes = 0;
            try
            {
                sentBytes = sock.SendTo(_scratch96, 0, BeaconByteSize, SocketFlags.None, new IPEndPoint(IPAddress.Loopback, targetPort));
                if (includeSubnetBroadcast)
                {
                    sock.SendTo(_scratch96, 0, BeaconByteSize, SocketFlags.None, new IPEndPoint(IPAddress.Broadcast, targetPort));
                }
            }
            catch (SocketException)
            {
                // Ignore transient broadcast unreachable errors on isolated adapters.
            }

            return sentBytes;
        }

        public bool TryPollDiscoveredServer(out LanBeaconInfo discoveredInfo)
        {
            discoveredInfo = default;
            Socket? sock = _socket;
            if (sock == null)
            {
                return false;
            }

            try
            {
                if (sock.Available == 0 && !sock.Poll(0, SelectMode.SelectRead))
                {
                    return false;
                }

                EndPoint remote = new IPEndPoint(IPAddress.Any, 0);
                int read = sock.ReceiveFrom(_scratch96, 0, _scratch96.Length, SocketFlags.None, ref remote);
                if (read < BeaconByteSize)
                {
                    return false;
                }

                NetworkEndpoint sender = remote is IPEndPoint ipEp
                    ? NetworkEndpoint.FromIPEndPoint(ipEp)
                    : NetworkEndpoint.LocalhostIPv4(0);
                return TryDecodeBeacon(_scratch96.AsSpan(0, read), sender, out discoveredInfo);
            }
            catch (SocketException)
            {
                return false;
            }
        }

        internal static void WriteFixedUtf8(string? text, Span<byte> dstField)
        {
            dstField.Clear();
            if (string.IsNullOrEmpty(text))
            {
                return;
            }

            string src = text!;
            int maxChars = src.Length;
            while (maxChars > 0 && Encoding.UTF8.GetByteCount(src, 0, maxChars) > dstField.Length)
            {
                maxChars--;
            }

            if (maxChars > 0)
            {
                Span<byte> tmp = stackalloc byte[dstField.Length];
                int written = Encoding.UTF8.GetBytes(src.AsSpan(0, maxChars), tmp);
                tmp.Slice(0, written).CopyTo(dstField);
            }
        }

        internal static string ReadFixedUtf8(ReadOnlySpan<byte> srcField)
        {
            int len = srcField.IndexOf((byte)0);
            if (len < 0)
            {
                len = srcField.Length;
            }

            return len == 0 ? string.Empty : Encoding.UTF8.GetString(srcField.Slice(0, len));
        }

        public void Dispose()
        {
            Socket? sock = _socket;
            _socket = null;
            sock?.Dispose();
        }
    }
}
