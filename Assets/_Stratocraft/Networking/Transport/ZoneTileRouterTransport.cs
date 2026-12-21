#nullable enable
using System;
using System.Runtime.CompilerServices;

namespace Stratocraft.Networking.Transport
{
    /// <summary>
    /// Canonical 512x512 m (32x32 chunk) ZoneTile coordinate with 4-color checkerboard color index (0..3)
    /// ensuring same-color tiles never touch orthogonally or diagonally (Anayasa Bolum 2.6 &amp; 17 #11).
    /// </summary>
    public readonly struct ZoneTileCoord : IEquatable<ZoneTileCoord>
    {
        public const int ZoneSideMeters = 512;
        public const int GhostHaloMeters = 32; // 2 chunks (32 m entity halo / 2-voxel fluid/voxel border seam)

        public readonly short ZoneX;
        public readonly short ZoneZ;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public ZoneTileCoord(short zoneX, short zoneZ)
        {
            ZoneX = zoneX;
            ZoneZ = zoneZ;
        }

        /// <summary>4-color checkerboard pass index in [0..3]: ((ZoneX &amp; 1) | ((ZoneZ &amp; 1) &lt;&lt; 1)).</summary>
        public int CheckerboardColor => (ZoneX & 1) | ((ZoneZ & 1) << 1);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static ZoneTileCoord FromWorldXZ(float worldX, float worldZ)
        {
            int zx = (int)MathF.Floor(worldX * (1.0f / ZoneSideMeters));
            int zz = (int)MathF.Floor(worldZ * (1.0f / ZoneSideMeters));
            return new ZoneTileCoord((short)zx, (short)zz);
        }

        public bool Equals(ZoneTileCoord other) => ZoneX == other.ZoneX && ZoneZ == other.ZoneZ;
        public override bool Equals(object? obj) => obj is ZoneTileCoord other && Equals(other);
        public override int GetHashCode() => ((ushort)ZoneX << 16) | (ushort)ZoneZ;
        public override string ToString() => $"Zone({ZoneX},{ZoneZ}|C{CheckerboardColor})";
    }

    /// <summary>
    /// Records an atomic cross-border authority handoff when a player crosses a 512x512 m ZoneTile boundary.
    /// </summary>
    public readonly struct ZoneAuthorityHandoffRecord
    {
        public readonly ushort PlayerNetId;
        public readonly ZoneTileCoord FromZone;
        public readonly ZoneTileCoord ToZone;
        public readonly uint ServerTick;

        public ZoneAuthorityHandoffRecord(ushort playerNetId, ZoneTileCoord fromZone, ZoneTileCoord toZone, uint serverTick)
        {
            PlayerNetId = playerNetId;
            FromZone = fromZone;
            ToZone = toZone;
            ServerTick = serverTick;
        }
    }

    /// <summary>
    /// Server-meshing gateway transport seam (<see cref="INetworkTransport"/>) that decouples client UDP/loopback
    /// connections from individual 512x512 m <see cref="ZoneTileCoord"/> simulation workers, allowing 1,000+ player
    /// worlds to hand off player authority across shards without disconnecting the client.
    /// </summary>
    public sealed class ZoneTileRouterTransport : INetworkTransport
    {
        private readonly INetworkTransport _clientFacingTransport;
        private readonly ZoneTileCoord[] _peerAssignedZones;
        private readonly NetworkEndpoint[] _peerEndpoints;
        private readonly bool[] _peerOccupied;
        private readonly ZoneAuthorityHandoffRecord[] _recentHandoffs;
        private int _handoffWriteCursor;
        private int _totalHandoffCount;

        public ZoneTileRouterTransport(INetworkTransport clientFacingTransport, int maxRoutedPeers = 1280)
        {
            _clientFacingTransport = clientFacingTransport ?? throw new ArgumentNullException(nameof(clientFacingTransport));
            int cap = Math.Max(16, maxRoutedPeers);
            _peerAssignedZones = new ZoneTileCoord[cap + 1];
            _peerEndpoints = new NetworkEndpoint[cap + 1];
            _peerOccupied = new bool[cap + 1];
            _recentHandoffs = new ZoneAuthorityHandoffRecord[256];
        }

        public bool IsBound => _clientFacingTransport.IsBound;
        public ushort LocalPort => _clientFacingTransport.LocalPort;
        public int TotalAuthorityHandoffs => _totalHandoffCount;

        public bool TryBind(ushort port, int maxPeers)
        {
            return _clientFacingTransport.TryBind(port, maxPeers);
        }

        public void RegisterPeerZone(ushort playerNetId, in NetworkEndpoint endpoint, ZoneTileCoord initialZone)
        {
            if (playerNetId == 0 || playerNetId >= _peerOccupied.Length)
            {
                return;
            }

            _peerOccupied[playerNetId] = true;
            _peerEndpoints[playerNetId] = endpoint;
            _peerAssignedZones[playerNetId] = initialZone;
        }

        public bool TryGetAssignedZone(ushort playerNetId, out ZoneTileCoord zone)
        {
            if (playerNetId > 0 && playerNetId < _peerOccupied.Length && _peerOccupied[playerNetId])
            {
                zone = _peerAssignedZones[playerNetId];
                return true;
            }

            zone = default;
            return false;
        }

        /// <summary>
        /// Updates a player's world position and executes a zero-disconnect authority handoff if they crossed
        /// past the Ghost Halo hysteretic border of their owning 512x512 m ZoneTile.
        /// </summary>
        public bool EvaluatePositionAndHandoffIfCrossed(
            ushort playerNetId,
            float worldX,
            float worldZ,
            uint serverTick,
            out ZoneAuthorityHandoffRecord handoff)
        {
            handoff = default;
            if (playerNetId == 0 || playerNetId >= _peerOccupied.Length || !_peerOccupied[playerNetId])
            {
                return false;
            }

            ZoneTileCoord current = _peerAssignedZones[playerNetId];
            float minX = current.ZoneX * ZoneTileCoord.ZoneSideMeters - (ZoneTileCoord.GhostHaloMeters * 0.25f);
            float maxX = (current.ZoneX + 1) * ZoneTileCoord.ZoneSideMeters + (ZoneTileCoord.GhostHaloMeters * 0.25f);
            float minZ = current.ZoneZ * ZoneTileCoord.ZoneSideMeters - (ZoneTileCoord.GhostHaloMeters * 0.25f);
            float maxZ = (current.ZoneZ + 1) * ZoneTileCoord.ZoneSideMeters + (ZoneTileCoord.GhostHaloMeters * 0.25f);

            if (worldX >= minX && worldX <= maxX && worldZ >= minZ && worldZ <= maxZ)
            {
                return false;
            }

            ZoneTileCoord next = ZoneTileCoord.FromWorldXZ(worldX, worldZ);
            if (next.Equals(current))
            {
                return false;
            }

            _peerAssignedZones[playerNetId] = next;
            handoff = new ZoneAuthorityHandoffRecord(playerNetId, current, next, serverTick);
            _recentHandoffs[_handoffWriteCursor] = handoff;
            _handoffWriteCursor = (_handoffWriteCursor + 1) % _recentHandoffs.Length;
            _totalHandoffCount++;
            return true;
        }

        public int SendDatagram(in NetworkEndpoint destination, ReadOnlySpan<byte> datagram)
        {
            return _clientFacingTransport.SendDatagram(in destination, datagram);
        }

        public bool TryPollEvent(
            Span<byte> receiveBuffer,
            out TransportEventKind eventKind,
            out NetworkEndpoint remotePeer,
            out int bytesWritten)
        {
            return _clientFacingTransport.TryPollEvent(receiveBuffer, out eventKind, out remotePeer, out bytesWritten);
        }

        public void Dispose()
        {
            _clientFacingTransport.Dispose();
        }
    }
}
