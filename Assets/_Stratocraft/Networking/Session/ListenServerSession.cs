#nullable enable
using System;
using System.Numerics;
using Stratocraft.Networking.Config;
using Stratocraft.Networking.Discovery;
using Stratocraft.Networking.Transport;

namespace Stratocraft.Networking.Session
{
    /// <summary>
    /// Mode 1 (Singleplayer In-Memory Loopback) &amp; Mode 2 (Play with Friends UDP Listen-Server) host orchestrator.
    /// Wraps <see cref="AuthoritativeServerSession"/> with a local in-process Host player slot (<see cref="HostPlayerNetId"/>),
    /// automatic <c>STRT-XXXX-XXXX</c> invite code generation, periodic <c>UDP 47777</c> <see cref="LanDiscoveryBeacon"/>
    /// broadcasting, and 1-call room admin actions (Kick, Ban, Role, Password, MaxPlayers, TimeScale).
    /// </summary>
    public sealed class ListenServerSession : AuthoritativeServerSession
    {
        private readonly LanDiscoveryBeacon? _lanBeacon;
        private readonly ushort _inviteSalt;
        private double _nextBeaconBroadcastMs;

        public ushort HostPlayerNetId { get; private set; }
        public string ActiveInviteCode { get; private set; } = string.Empty;

        public ListenServerSession(
            WorldServerConfig config,
            INetworkTransport transport,
            NetworkTopologyMode topologyMode = NetworkTopologyMode.HostLoopback,
            bool enableLanBeacon = true,
            ushort inviteSalt = 0x24A7)
            : base(config, transport, topologyMode, ownsTransport: true)
        {
            _inviteSalt = inviteSalt;
            if (enableLanBeacon && topologyMode == NetworkTopologyMode.HostLoopback && config.Visibility != ServerVisibilityMode.InviteOnly)
            {
                _lanBeacon = new LanDiscoveryBeacon();
                _lanBeacon.TryBindBroadcaster();
            }
        }

        /// <summary>
        /// Factory for Mode 1 — Singleplayer authoritative local server over zero-GC <see cref="InMemoryLoopbackTransport"/>.
        /// </summary>
        public static ListenServerSession CreateSingleplayerLoopback(
            WorldServerConfig? config = null,
            InMemoryLoopbackHub? hub = null,
            string hostUuid = "local-singleplayer-uuid",
            string hostName = "Gezgin")
        {
            WorldServerConfig cfg = config ?? new WorldServerConfig
            {
                ServerName = "Tek Oyunculu Ada",
                MaxPlayers = 1,
                NetcodePort = 0,
                Visibility = ServerVisibilityMode.InviteOnly
            };
            cfg.MaxPlayers = Math.Max(2, cfg.MaxPlayers);

            var transport = new InMemoryLoopbackTransport(hub);
            var session = new ListenServerSession(cfg, transport, NetworkTopologyMode.Singleplayer, enableLanBeacon: false);
            session.StartHost(hostUuid, hostName, new Vector3(0f, 2f, 0f));
            return session;
        }

        /// <summary>
        /// Factory for Mode 2 — Play with Friends real UDP Listen-Server (supports ephemeral port 0 or default 7777).
        /// </summary>
        public static ListenServerSession CreateUdpFriendsHost(
            WorldServerConfig config,
            string hostUuid,
            string hostName,
            Vector3 hostSpawnPosition,
            bool enableLanBeacon = true)
        {
            var udp = new UdpSocketNetworkTransport();
            var session = new ListenServerSession(config, udp, NetworkTopologyMode.HostLoopback, enableLanBeacon);
            session.StartHost(hostUuid, hostName, hostSpawnPosition);
            return session;
        }

        public bool StartHost(string hostPlayerUuid, string hostDisplayName, Vector3 spawnPosition)
        {
            if (!StartServer())
            {
                return false;
            }

            Config.HostDisplayName = hostDisplayName;
            HostPlayerNetId = RegisterDirectSimulatedOrHostPlayer(
                hostPlayerUuid,
                hostDisplayName,
                spawnPosition,
                NetPlayerRole.Host,
                isLocalInProcessHost: true);

            RegenerateInviteCode(_inviteSalt);
            return HostPlayerNetId != 0;
        }

        public string RegenerateInviteCode(ushort newSalt)
        {
            NetworkEndpoint hostConnectEp = NetworkEndpoint.LocalhostIPv4(BoundPort);
            ActiveInviteCode = InviteCodeCodec.Encode(in hostConnectEp, newSalt);
            return ActiveInviteCode;
        }

        public void StepListenServerTick(float dtSeconds = DefaultTickDtSeconds, ushort lanBeaconTargetPort = 0)
        {
            StepAuthoritativeTick(dtSeconds);

            if (_lanBeacon != null && CurrentServerClockMs >= _nextBeaconBroadcastMs)
            {
                _nextBeaconBroadcastMs = CurrentServerClockMs + 1500.0;
                ushort targetBeaconPort = lanBeaconTargetPort != 0 ? lanBeaconTargetPort : Config.LanBeaconPort;
                EmitLanBeaconOnce(targetBeaconPort);
            }
        }

        public int EmitLanBeaconOnce(ushort targetPort = LanDiscoveryBeacon.DefaultLanPort)
        {
            if (_lanBeacon == null)
            {
                return 0;
            }

            LanBeaconFlags flags = LanBeaconFlags.None;
            if (Config.HasPassword) flags |= LanBeaconFlags.HasPassword;
            if (Config.IsModded) flags |= LanBeaconFlags.IsModded;
            if (Config.PvpEnabled) flags |= LanBeaconFlags.PvpEnabled;

            var info = new LanBeaconInfo(
                BoundPort,
                (ushort)Math.Max(1, ActiveOnlinePlayerCount),
                (ushort)Config.MaxPlayers,
                Config.CurrentWorldDay,
                flags,
                (uint)(Config.WorldRulesSummaryBitpack64 & 0xFFFFFFFFUL),
                Config.ServerName,
                Config.HostDisplayName,
                $"{Config.RegionCode}|{Config.GameModeTag}");

            return _lanBeacon.BroadcastBeacon(in info, targetPort);
        }

        public override void Dispose()
        {
            _lanBeacon?.Dispose();
            base.Dispose();
        }
    }
}
