#nullable enable
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Text;
using Stratocraft.Core.Constants;
using Stratocraft.Core.Math;
using Stratocraft.Core.Weather;
using Stratocraft.Networking.Config;
using Stratocraft.Networking.Discovery;
using Stratocraft.Networking.Replication;
using Stratocraft.Networking.Transport;
using Stratocraft.Networking.Wire;

namespace Stratocraft.Networking.Session
{
    /// <summary>
    /// Compact 27-Byte authoritative rigid structure piece placement/state delta record.
    /// </summary>
    public struct NetStructurePieceDelta
    {
        public const int ByteSize = 27;

        public uint PieceId;
        public ushort MaterialAndKind;
        public ushort StateFlags;
        public FixedQ20_12 PosX;
        public FixedQ20_12 PosY;
        public FixedQ20_12 PosZ;
        public ushort QuantizedYaw16;
        public short QuantizedPitch16;
        public byte HealthPercent;
        public ushort AuthorPlayerNetId;

        public void WriteTo(Span<byte> dst)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(dst.Slice(0, 4), PieceId);
            BinaryPrimitives.WriteUInt16LittleEndian(dst.Slice(4, 2), MaterialAndKind);
            BinaryPrimitives.WriteUInt16LittleEndian(dst.Slice(6, 2), StateFlags);
            BinaryPrimitives.WriteInt32LittleEndian(dst.Slice(8, 4), PosX.Raw);
            BinaryPrimitives.WriteInt32LittleEndian(dst.Slice(12, 4), PosY.Raw);
            BinaryPrimitives.WriteInt32LittleEndian(dst.Slice(16, 4), PosZ.Raw);
            BinaryPrimitives.WriteUInt16LittleEndian(dst.Slice(20, 2), QuantizedYaw16);
            BinaryPrimitives.WriteInt16LittleEndian(dst.Slice(22, 2), QuantizedPitch16);
            dst[24] = HealthPercent;
            BinaryPrimitives.WriteUInt16LittleEndian(dst.Slice(25, 2), AuthorPlayerNetId);
        }

        public static bool TryReadFrom(ReadOnlySpan<byte> src, out NetStructurePieceDelta delta)
        {
            if (src.Length < ByteSize)
            {
                delta = default;
                return false;
            }

            delta = new NetStructurePieceDelta
            {
                PieceId = BinaryPrimitives.ReadUInt32LittleEndian(src.Slice(0, 4)),
                MaterialAndKind = BinaryPrimitives.ReadUInt16LittleEndian(src.Slice(4, 2)),
                StateFlags = BinaryPrimitives.ReadUInt16LittleEndian(src.Slice(6, 2)),
                PosX = new FixedQ20_12(BinaryPrimitives.ReadInt32LittleEndian(src.Slice(8, 4))),
                PosY = new FixedQ20_12(BinaryPrimitives.ReadInt32LittleEndian(src.Slice(12, 4))),
                PosZ = new FixedQ20_12(BinaryPrimitives.ReadInt32LittleEndian(src.Slice(16, 4))),
                QuantizedYaw16 = BinaryPrimitives.ReadUInt16LittleEndian(src.Slice(20, 2)),
                QuantizedPitch16 = BinaryPrimitives.ReadInt16LittleEndian(src.Slice(22, 2)),
                HealthPercent = src[24],
                AuthorPlayerNetId = BinaryPrimitives.ReadUInt16LittleEndian(src.Slice(25, 2))
            };
            return true;
        }
    }

    /// <summary>
    /// Compact 16-Byte authoritative player/container inventory slot delta record.
    /// </summary>
    public struct NetInventorySlotDelta
    {
        public const int ByteSize = 16;

        public ushort OwnerPlayerNetId;
        public ushort SlotIndex;
        public uint ItemCanonicalId;
        public int Quantity;
        public ushort DurabilityQ16;
        public ushort RevisionVersion;

        public void WriteTo(Span<byte> dst)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(dst.Slice(0, 2), OwnerPlayerNetId);
            BinaryPrimitives.WriteUInt16LittleEndian(dst.Slice(2, 2), SlotIndex);
            BinaryPrimitives.WriteUInt32LittleEndian(dst.Slice(4, 4), ItemCanonicalId);
            BinaryPrimitives.WriteInt32LittleEndian(dst.Slice(8, 4), Quantity);
            BinaryPrimitives.WriteUInt16LittleEndian(dst.Slice(12, 2), DurabilityQ16);
            BinaryPrimitives.WriteUInt16LittleEndian(dst.Slice(14, 2), RevisionVersion);
        }

        public static bool TryReadFrom(ReadOnlySpan<byte> src, out NetInventorySlotDelta delta)
        {
            if (src.Length < ByteSize)
            {
                delta = default;
                return false;
            }

            delta = new NetInventorySlotDelta
            {
                OwnerPlayerNetId = BinaryPrimitives.ReadUInt16LittleEndian(src.Slice(0, 2)),
                SlotIndex = BinaryPrimitives.ReadUInt16LittleEndian(src.Slice(2, 2)),
                ItemCanonicalId = BinaryPrimitives.ReadUInt32LittleEndian(src.Slice(4, 4)),
                Quantity = BinaryPrimitives.ReadInt32LittleEndian(src.Slice(8, 4)),
                DurabilityQ16 = BinaryPrimitives.ReadUInt16LittleEndian(src.Slice(12, 2)),
                RevisionVersion = BinaryPrimitives.ReadUInt16LittleEndian(src.Slice(14, 2))
            };
            return true;
        }
    }

    /// <summary>
    /// Server-side authoritative player slot state (supports online players, 30 s reconnect token window,
    /// and persistent <see cref="PlayerLifecycleNetState.STATE_OFFLINE_SLEEPING"/> sleeper bodies).
    /// </summary>
    public sealed class ServerPlayerSlot
    {
        public const int MaxSyncedInventorySlots = 16;

        public ushort PlayerNetId;
        public PlayerLifecycleNetState LifecycleState;
        public NetPlayerRole Role;
        public bool IsLocalInProcessHost;
        public string PlayerUuid = string.Empty;
        public string DisplayName = string.Empty;
        public NetworkEndpoint Endpoint;
        public SessionResumeToken128 ResumeToken;

        public double LastPacketReceivedTimeMs;
        public double LastPacketSentTimeMs;
        public double DisconnectStartTimeMs;
        public uint LastProcessedClientCommandTick;

        public NetEntityStateSnapshot EntityState;
        public readonly NetInventorySlotDelta[] InventorySlots = new NetInventorySlotDelta[MaxSyncedInventorySlots];
        public readonly AtmosphereAoiCellSample[] AtmosphereBaseline81 = new AtmosphereAoiCellSample[AtmosphereAoiSyncPacket.AoiCellCount];
        public bool HasValidAtmosphereBaseline;

        public readonly ReliableUdpChannelProcessor Rudp = new ReliableUdpChannelProcessor(windowSlots: 32);
        public readonly PacketFragmentAssembler FragmentAssembler = new PacketFragmentAssembler(maxConcurrentMessages: 2, maxBytesPerSlot: 4096);

        public long BytesSentThisSession;
        public long PacketsSentThisSession;
    }

    /// <summary>
    /// Pure-C# zero-steady-state-GC authoritative server simulation &amp; replication session running identically
    /// over <see cref="InMemoryLoopbackTransport"/> (Singleplayer), <see cref="UdpSocketNetworkTransport"/>
    /// (Listen-Server &amp; Dedicated Server), <see cref="UtpRelayTransportAdapter"/>, and <see cref="ZoneTileRouterTransport"/>.
    /// </summary>
    public class AuthoritativeServerSession : IDisposable
    {
        public const float DefaultTickRateHz = 60.0f;
        public const float DefaultTickDtSeconds = 1.0f / DefaultTickRateHz;
        private const byte MotionModeOfflineSleeping = 15;

        private readonly INetworkTransport _transport;
        private readonly bool _ownsTransport;
        private readonly WorldServerConfig _config;
        private readonly NetworkTopologyMode _topologyMode;
        private readonly ConnectionHandshakeManager _handshake;

        private readonly int _slotCapacity; // MaxPlayers + 2 (1-based NetIds)
        private readonly ServerPlayerSlot[] _slots;
        private readonly Dictionary<NetworkEndpoint, ushort> _endpointToSlot;
        private readonly Dictionary<string, ushort> _uuidToSlot;

        // Per-observer-per-target delta snapshot baseline matrix (flat 1D array, 0 B GC)
        private readonly NetEntityStateSnapshot[] _observerEntityBaselines;
        private readonly int _baselineWordsPerObserver;
        private readonly ulong[] _observerHasEntityBaselineBits;

        // Core scalability subsystems (0 B/tick steady-state GC)
        private readonly SpatialAoiGrid _aoiGrid;
        private readonly MeleeLagCompensationHistory _meleeHistory;
        private readonly VoxelChunkDeltaStreamer _chunkStreamer;
        private readonly CasRitualBatteryArbiter _batteryArbiter;
        private readonly VfxSpatialMerger _vfxMerger;

        // Authoritative world state caches
        private readonly AtmosphereAoiCellSample[] _serverAtmosphereWindow81 = new AtmosphereAoiCellSample[AtmosphereAoiSyncPacket.AoiCellCount];
        private readonly Dictionary<uint, NetStructurePieceDelta> _authoritativeStructures = new Dictionary<uint, NetStructurePieceDelta>(256);
        private SwarmAnchorNetPacket[] _activeSwarmGroups = new SwarmAnchorNetPacket[512];
        private int _activeSwarmGroupCount;

        // Pre-allocated zero-GC hot-path scratch buffers
        private readonly byte[] _recvDatagramScratch = new byte[2048];
        private readonly byte[] _sendDatagramScratch = new byte[2048];
        private readonly byte[] _reliableDequeueScratch = new byte[2048];
        private readonly byte[] _coalescePayloadScratch = new byte[StratocraftWireProtocol.MaxUnfragmentedPayloadBytes];
        private readonly byte[] _entityDeltaScratch = new byte[64];
        private readonly byte[] _atmosWireScratch = new byte[AtmosphereAoiSyncPacket.MaxWirePacketBytes + 16];
        private readonly byte[] _fragmentSliceScratch = new byte[StratocraftWireProtocol.MaxUnfragmentedPayloadBytes];
        private readonly ushort[] _aoiTargetIdsScratch;
        private readonly AoiReplicationTier[] _aoiTargetTiersScratch;
        private readonly SwarmAnchorNetPacket[] _swarmQueryScratch = new SwarmAnchorNetPacket[64];
        private readonly MergedVfxMortonNetPacket[] _vfxFlushScratch = new MergedVfxMortonNetPacket[128];

        private uint _serverTick;
        private double _serverClockMs;
        private float _authoritativeTimeScale = 1.0f;
        private float _ensoAnomalyK;
        private int _activeOnlinePlayerCount;
        private int _sleepingBodyCount;

        public WorldServerConfig Config => _config;
        public INetworkTransport Transport => _transport;
        public NetworkTopologyMode TopologyMode => _topologyMode;
        public SpatialAoiGrid AoiGrid => _aoiGrid;
        public MeleeLagCompensationHistory MeleeHistory => _meleeHistory;
        public VoxelChunkDeltaStreamer ChunkStreamer => _chunkStreamer;
        public CasRitualBatteryArbiter BatteryArbiter => _batteryArbiter;
        public VfxSpatialMerger VfxMerger => _vfxMerger;

        public uint CurrentServerTick => _serverTick;
        public double CurrentServerClockMs => _serverClockMs;
        public float AuthoritativeTimeScale => _authoritativeTimeScale;
        public int ActiveOnlinePlayerCount => _activeOnlinePlayerCount;
        public int OfflineSleepingBodyCount => _sleepingBodyCount;
        public ushort BoundPort => _transport.LocalPort;
        public long LastTickBytesSentTotal { get; private set; }
        public long TotalBytesSentAllTime { get; private set; }

        public AuthoritativeServerSession(
            WorldServerConfig config,
            INetworkTransport transport,
            NetworkTopologyMode topologyMode = NetworkTopologyMode.DedicatedServer,
            bool ownsTransport = true)
        {
            _config = config ?? throw new ArgumentNullException(nameof(config));
            _config.ClampAndSanitize();
            _transport = transport ?? throw new ArgumentNullException(nameof(transport));
            _ownsTransport = ownsTransport;
            _topologyMode = topologyMode;
            _handshake = new ConnectionHandshakeManager();

            _slotCapacity = _config.MaxPlayers + 2;
            _slots = new ServerPlayerSlot[_slotCapacity];
            for (int i = 0; i < _slotCapacity; i++)
            {
                _slots[i] = new ServerPlayerSlot { PlayerNetId = (ushort)i };
            }

            _endpointToSlot = new Dictionary<NetworkEndpoint, ushort>(_slotCapacity * 2);
            _uuidToSlot = new Dictionary<string, ushort>(_slotCapacity * 2, StringComparer.OrdinalIgnoreCase);

            _observerEntityBaselines = new NetEntityStateSnapshot[_slotCapacity * _slotCapacity];
            _baselineWordsPerObserver = (_slotCapacity + 63) >> 6;
            _observerHasEntityBaselineBits = new ulong[_slotCapacity * _baselineWordsPerObserver];

            _aoiGrid = new SpatialAoiGrid(maxEntities: _slotCapacity + 4, maxSwarmGroups: 512);
            _meleeHistory = new MeleeLagCompensationHistory(maxCombatants: _slotCapacity + 4);
            _chunkStreamer = new VoxelChunkDeltaStreamer(maxClients: _slotCapacity + 4, maxBytesPerSecondPerClient: _config.MaxChunkStreamBytesPerSecondPerClient);
            _batteryArbiter = new CasRitualBatteryArbiter(maxActiveWorldBatteries: 512);
            _vfxMerger = new VfxSpatialMerger(maxBucketsPowerOfTwo: 512);

            _aoiTargetIdsScratch = new ushort[_slotCapacity];
            _aoiTargetTiersScratch = new AoiReplicationTier[_slotCapacity];

            InitializeDefaultAtmosphereWindow();
        }

        public bool StartServer()
        {
            if (!_transport.IsBound)
            {
                if (!_transport.TryBind(_config.NetcodePort, _config.MaxPlayers))
                {
                    return false;
                }
            }

            _config.NetcodePort = _transport.LocalPort;
            return true;
        }

        /// <summary>
        /// Registers a direct in-process player slot (used by Mode 1 Singleplayer or Mode 2 Listen-Server local Host,
        /// and also available for headless 200-1000p synthetic benchmark injection without OS socket bottleneck).
        /// </summary>
        public ushort RegisterDirectSimulatedOrHostPlayer(
            string playerUuid,
            string displayName,
            Vector3 spawnPosition,
            NetPlayerRole role = NetPlayerRole.Player,
            bool isLocalInProcessHost = false,
            NetworkEndpoint? virtualEndpoint = null)
        {
            ushort slotId = FindOrAllocateSlotForUuid(playerUuid);
            if (slotId == 0)
            {
                return 0;
            }

            ServerPlayerSlot slot = _slots[slotId];
            if (slot.LifecycleState == PlayerLifecycleNetState.STATE_OFFLINE_SLEEPING)
            {
                _sleepingBodyCount = Math.Max(0, _sleepingBodyCount - 1);
            }
            if (slot.LifecycleState != PlayerLifecycleNetState.ActiveOnline)
            {
                _activeOnlinePlayerCount++;
            }

            NetworkEndpoint ep = virtualEndpoint ?? default;
            slot.LifecycleState = PlayerLifecycleNetState.ActiveOnline;
            slot.Role = role;
            slot.IsLocalInProcessHost = isLocalInProcessHost;
            slot.PlayerUuid = playerUuid;
            slot.DisplayName = displayName;
            slot.Endpoint = ep;
            slot.ResumeToken = _handshake.IssueResumeToken(playerUuid, slotId);
            slot.LastPacketReceivedTimeMs = _serverClockMs;
            slot.LastPacketSentTimeMs = _serverClockMs;
            slot.Rudp.Reset();
            ClearAllBaselinesForObserver(slotId);
            _aoiGrid.ClearObserverVisibility(slotId);

            slot.EntityState = NetEntityStateSnapshot.FromWorldFloats(
                slotId,
                spawnPosition.X,
                spawnPosition.Y,
                spawnPosition.Z,
                yawDegrees: 0.0f,
                pitchDegrees: 0.0f);

            if (ep.IsValid)
            {
                _endpointToSlot[ep] = slotId;
            }
            _uuidToSlot[playerUuid] = slotId;
            return slotId;
        }

        public ServerPlayerSlot? TryGetPlayerSlot(ushort playerNetId)
        {
            if (playerNetId == 0 || playerNetId >= _slotCapacity)
            {
                return null;
            }

            ServerPlayerSlot s = _slots[playerNetId];
            return s.LifecycleState == PlayerLifecycleNetState.Empty ? null : s;
        }

        public bool TryGetSlotByUuid(string playerUuid, out ServerPlayerSlot? slot)
        {
            if (_uuidToSlot.TryGetValue(playerUuid, out ushort id) && id > 0 && id < _slotCapacity)
            {
                slot = _slots[id];
                return slot.LifecycleState != PlayerLifecycleNetState.Empty;
            }

            slot = null;
            return false;
        }

        public int CopyActivePlayers(List<NetEntityStateSnapshot> destination)
        {
            if (destination == null)
            {
                return 0;
            }

            destination.Clear();
            for (int i = 1; i < _slotCapacity; i++)
            {
                ServerPlayerSlot slot = _slots[i];
                if (slot != null && slot.LifecycleState == PlayerLifecycleNetState.ActiveOnline)
                {
                    destination.Add(slot.EntityState);
                }
            }
            return destination.Count;
        }

        public void SetAuthoritativePlayerPose(
            ushort playerNetId,
            Vector3 worldPos,
            float yawDegrees,
            float pitchDegrees = 0.0f,
            byte motionMode4 = 1,
            byte combatDir4 = 0,
            byte combatPhase8 = 0,
            bool isParrying = false,
            ulong equipmentMask64 = 0UL)
        {
            if (playerNetId == 0 || playerNetId >= _slotCapacity)
            {
                return;
            }

            ServerPlayerSlot slot = _slots[playerNetId];
            if (slot.LifecycleState != PlayerLifecycleNetState.ActiveOnline &&
                slot.LifecycleState != PlayerLifecycleNetState.STATE_OFFLINE_SLEEPING)
            {
                return;
            }

            slot.EntityState = NetEntityStateSnapshot.FromWorldFloats(
                playerNetId,
                worldPos.X,
                worldPos.Y,
                worldPos.Z,
                yawDegrees,
                pitchDegrees,
                motionMode4,
                combatDir4,
                combatPhase8,
                slot.EntityState.HpPercent == 0 ? (byte)100 : slot.EntityState.HpPercent,
                slot.EntityState.StaminaPercent == 0 ? (byte)100 : slot.EntityState.StaminaPercent,
                equipmentMask64 != 0UL ? equipmentMask64 : slot.EntityState.EquipmentMask64);

            _meleeHistory.RecordPoseAtTick(
                playerNetId,
                _serverTick,
                worldPos,
                yawDegrees * (MathF.PI / 180.0f),
                isParrying,
                (byte)(combatDir4 & 0x07));
        }

        public void SetSwarmGroups(ReadOnlySpan<SwarmAnchorNetPacket> swarmGroups)
        {
            int count = Math.Min(_activeSwarmGroups.Length, swarmGroups.Length);
            swarmGroups.Slice(0, count).CopyTo(_activeSwarmGroups.AsSpan(0, count));
            _activeSwarmGroupCount = count;
        }

        public void SetServerAtmosphereCell(int index0To80, in AtmosphereAoiCellSample sample)
        {
            if ((uint)index0To80 < (uint)_serverAtmosphereWindow81.Length)
            {
                _serverAtmosphereWindow81[index0To80] = sample;
            }
        }

        public void SetServerEnsoAnomalyK(float ensoTeAnomalyK)
        {
            _ensoAnomalyK = ensoTeAnomalyK;
        }

        /// <summary>
        /// Enforces Anayasa time-scale authority: Singleplayer &amp; Host/Admin (when enabled in rules) may change
        /// time scale (1x..600x); remote regular clients are strictly rejected!
        /// </summary>
        public bool TryRequestTimeScaleChange(ushort requesterPlayerNetId, float requestedMultiplier)
        {
            if (!_config.AllowHostTimeScaleControl && _topologyMode != NetworkTopologyMode.Singleplayer)
            {
                return false;
            }

            ServerPlayerSlot? slot = TryGetPlayerSlot(requesterPlayerNetId);
            if (slot == null)
            {
                return false;
            }

            bool isAuthorized = slot.IsLocalInProcessHost ||
                                slot.Role == NetPlayerRole.Host ||
                                slot.Role == NetPlayerRole.Admin;

            if (!SpatialAoiAndSwarmNetSystem.CanModifyTimeScale(_topologyMode, isAuthorized))
            {
                return false;
            }

            _authoritativeTimeScale = Math.Clamp(
                requestedMultiplier,
                StratocraftConstants.MinTimeAccelerationMultiplier,
                StratocraftConstants.MaxTimeAccelerationMultiplier);
            return true;
        }

        public bool KickPlayer(ushort actorNetId, ushort targetNetId, string reason = "Host tarafindan cikarildiniz.")
        {
            if (!HasModeratorOrAdminAuthority(actorNetId) || targetNetId == 0 || targetNetId >= _slotCapacity)
            {
                return false;
            }

            ServerPlayerSlot target = _slots[targetNetId];
            if (target.LifecycleState != PlayerLifecycleNetState.ActiveOnline || target.IsLocalInProcessHost)
            {
                return false;
            }

            SendDisconnectNoticeToPeer(target, NetErrorCode.KickedOrBanned, reason);
            TransitionSlotToSleepingOrEmpty(target, immediateLogoutOrKick: true);
            return true;
        }

        public bool BanPlayer(ushort actorNetId, string targetPlayerUuid, string reason = "Yasaklandiniz.")
        {
            if (!HasAdminOrHostAuthority(actorNetId) || string.IsNullOrWhiteSpace(targetPlayerUuid))
            {
                return false;
            }

            _config.BannedPlayerUuids.Add(targetPlayerUuid);
            if (_uuidToSlot.TryGetValue(targetPlayerUuid, out ushort slotId) && slotId > 0)
            {
                ServerPlayerSlot target = _slots[slotId];
                if (target.LifecycleState == PlayerLifecycleNetState.ActiveOnline && !target.IsLocalInProcessHost)
                {
                    SendDisconnectNoticeToPeer(target, NetErrorCode.KickedOrBanned, reason);
                    TransitionSlotToSleepingOrEmpty(target, immediateLogoutOrKick: true);
                }
            }

            return true;
        }

        public bool SetPlayerRole(ushort actorNetId, ushort targetNetId, NetPlayerRole newRole)
        {
            if (!HasAdminOrHostAuthority(actorNetId))
            {
                return false;
            }

            ServerPlayerSlot? target = TryGetPlayerSlot(targetNetId);
            if (target == null || target.Role == NetPlayerRole.Host)
            {
                return false;
            }

            target.Role = newRole == NetPlayerRole.Host ? NetPlayerRole.Admin : newRole;
            return true;
        }

        /// <summary>
        /// Broadcasts an authoritative structure piece placement/damage delta to all active clients (0 B GC).
        /// </summary>
        public void ApplyAndBroadcastStructurePieceDelta(in NetStructurePieceDelta delta)
        {
            _authoritativeStructures[delta.PieceId] = delta;
            Span<byte> payload = stackalloc byte[NetStructurePieceDelta.ByteSize];
            delta.WriteTo(payload);
            BroadcastReliableToAllOnline(TransportChannel.ReliableOrderedControl, WireMessageKind.StructurePieceDelta, payload);
        }

        /// <summary>
        /// Updates a player's authoritative inventory slot and replicates the 16-Byte delta to clients (0 B GC).
        /// </summary>
        public bool ApplyAndReplicateInventoryDelta(in NetInventorySlotDelta delta)
        {
            ServerPlayerSlot? owner = TryGetPlayerSlot(delta.OwnerPlayerNetId);
            if (owner == null || delta.SlotIndex >= ServerPlayerSlot.MaxSyncedInventorySlots)
            {
                return false;
            }

            NetInventorySlotDelta updated = delta;
            updated.RevisionVersion = (ushort)(owner.InventorySlots[delta.SlotIndex].RevisionVersion + 1);
            owner.InventorySlots[delta.SlotIndex] = updated;

            Span<byte> payload = stackalloc byte[NetInventorySlotDelta.ByteSize];
            updated.WriteTo(payload);
            BroadcastReliableToAllOnline(TransportChannel.ReliableOrderedControl, WireMessageKind.InventoryDelta, payload);
            return true;
        }

        /// <summary>
        /// Broadcasts a 64-Byte deterministic <see cref="StructureCollapseNetEvent"/> to all online clients (0 B GC).
        /// </summary>
        public int BroadcastDeterministicStructureCollapse(
            uint structureGroupId,
            uint deterministicImpulseSeed,
            Vector3 epicenterWorld,
            Vector3 impulseDirection,
            ReadOnlySpan<ushort> severedPieceIds)
        {
            Span<byte> collapseBuf = stackalloc byte[StructureCollapseNetHeader.ByteSize + (Math.Min(128, severedPieceIds.Length) * 2)];
            int len = StructureCollapseNetEvent.Encode(
                structureGroupId,
                _serverTick,
                deterministicImpulseSeed,
                epicenterWorld,
                impulseDirection,
                severedPieceIds,
                collapseBuf);

            if (len > 0)
            {
                BroadcastReliableToAllOnline(TransportChannel.ReliableOrderedControl, WireMessageKind.StructureCollapseEvent, collapseBuf.Slice(0, len));
            }
            return len;
        }

        /// <summary>
        /// Streams a compressed LZ4/RLE voxel Sub-Chunk to a specific client over MTU-safe 1,200 B fragments
        /// governed by the per-client 128 KB/s token bucket (0 B steady-state GC).
        /// </summary>
        public int StreamCompressedVoxelSubChunkToClient(
            ushort targetPlayerNetId,
            short chunkX,
            short chunkZ,
            byte subChunkY,
            ReadOnlySpan<uint> currentVoxels4096,
            ReadOnlySpan<uint> seedBaselineVoxels4096,
            Span<byte> callerScratchBuffer20KB)
        {
            ServerPlayerSlot? slot = TryGetPlayerSlot(targetPlayerNetId);
            if (slot == null || slot.LifecycleState != PlayerLifecycleNetState.ActiveOnline || slot.IsLocalInProcessHost)
            {
                return -1;
            }

            int encodedLen = _chunkStreamer.EncodeSubChunkSeedDeltaLz4(
                chunkX,
                chunkZ,
                subChunkY,
                currentVoxels4096,
                seedBaselineVoxels4096,
                callerScratchBuffer20KB);

            if (encodedLen <= 0)
            {
                return -1;
            }

            if (!_chunkStreamer.TryConsumeClientStreamBudget(targetPlayerNetId, encodedLen))
            {
                return 0; // Rate-limited this tick
            }

            SendReliablePossiblyFragmented(
                slot,
                TransportChannel.ReliableChunkStream,
                WireMessageKind.VoxelChunkStream,
                callerScratchBuffer20KB.Slice(0, encodedLen));
            return encodedLen;
        }

        /// <summary>
        /// Advances one authoritative 60 Hz server tick:
        /// 1. Drains non-blocking transport datagrams (stateless SC_PING/SC_PONG, 4-way Cookie Handshake, 30s Resume, RUDP channels).
        /// 2. Processes heartbeats, 10s timeouts, 30s reconnect token expiry -&gt; <c>STATE_OFFLINE_SLEEPING</c>.
        /// 3. Rebuilds 32x32 m <see cref="SpatialAoiGrid"/> (with dynamic siege contraction &gt; 96 players).
        /// 4. Flushes 50 ms <see cref="VfxSpatialMerger"/> Morton buckets.
        /// 5. Emits coalesced bit-packed player deltas (60/20/5/0 Hz), 14 B SwarmAnchors (5 Hz), and 1 Hz Atmosphere AOI (&lt;= 456 B).
        /// Steady-state managed heap allocation: 0 Bytes / tick!
        /// </summary>
        public void StepAuthoritativeTick(float dtSeconds = DefaultTickDtSeconds)
        {
            _serverTick++;
            float clampedDt = Math.Clamp(dtSeconds, 0.001f, 0.25f);
            float dtMs = clampedDt * 1000.0f;
            _serverClockMs += dtMs;
            LastTickBytesSentTotal = 0;

            _chunkStreamer.RefillClientTokenBuckets(clampedDt);

            // 1. Poll incoming datagrams from transport
            PollAllIncomingDatagrams();

            // 2. Lifecycle, RUDP selective retransmissions, heartbeats, timeouts & 30s grace -> STATE_OFFLINE_SLEEPING
            UpdatePeerLifecyclesAndRetransmissions();

            // 3. Rebuild O(1) SpatialAoiGrid across all active + sleeping bodies & swarm groups
            _aoiGrid.BeginTickRebuild();
            for (int id = 1; id < _slotCapacity; id++)
            {
                ServerPlayerSlot s = _slots[id];
                if (s.LifecycleState == PlayerLifecycleNetState.ActiveOnline ||
                    s.LifecycleState == PlayerLifecycleNetState.STATE_OFFLINE_SLEEPING)
                {
                    _aoiGrid.InsertEntity(
                        (ushort)id,
                        s.EntityState.WorldX,
                        s.EntityState.WorldY,
                        s.EntityState.WorldZ);
                }
            }

            for (int g = 0; g < _activeSwarmGroupCount; g++)
            {
                _aoiGrid.InsertSwarmGroup(g, in _activeSwarmGroups[g]);
            }

            // 4. Advance 50 ms VFX Spatial Morton Merger window
            int mergedVfxCount = _vfxMerger.AdvanceWindowAndFlushIfReady(dtMs, _vfxFlushScratch);

            // 5. Replicate AOI-filtered world deltas to each active remote client (coalesced into <= 1,200 B MTU datagrams!)
            for (int observerId = 1; observerId < _slotCapacity; observerId++)
            {
                ServerPlayerSlot observer = _slots[observerId];
                if (observer.LifecycleState != PlayerLifecycleNetState.ActiveOnline || observer.IsLocalInProcessHost)
                {
                    continue;
                }

                ReplicateTickForObserver(observer, mergedVfxCount);
            }
        }

        public void GracefulShutdown(string message = "Sunucu guvenli sekilde kapatiliyor.")
        {
            for (int id = 1; id < _slotCapacity; id++)
            {
                ServerPlayerSlot s = _slots[id];
                if (s.LifecycleState == PlayerLifecycleNetState.ActiveOnline && !s.IsLocalInProcessHost)
                {
                    SendDisconnectNoticeToPeer(s, NetErrorCode.ConnectionLost, message);
                    TransitionSlotToSleepingOrEmpty(s, immediateLogoutOrKick: true);
                }
            }
        }

        private void PollAllIncomingDatagrams()
        {
            int safetyBudget = 4096;
            while (safetyBudget-- > 0 &&
                   _transport.TryPollEvent(_recvDatagramScratch, out TransportEventKind evKind, out NetworkEndpoint remotePeer, out int bytesRead))
            {
                if (evKind != TransportEventKind.DataReceived || bytesRead <= 0)
                {
                    continue;
                }

                ReadOnlySpan<byte> datagram = _recvDatagramScratch.AsSpan(0, bytesRead);

                // Fast-path 1: Out-of-band 24 B SC_PING server browser query (0 session state allocated!)
                if (ServerBrowserQueryProbe.IsStatelessPingDatagram(datagram))
                {
                    if (ServerBrowserQueryProbe.TryDecodePing(datagram, out long clientTs, out uint nonce))
                    {
                        int pongLen = ServerBrowserQueryProbe.EncodePongFromConfig(
                            _config,
                            (ushort)Math.Max(0, _activeOnlinePlayerCount),
                            queueCount: 0,
                            clientTs,
                            nonce,
                            _sendDatagramScratch);
                        if (pongLen > 0)
                        {
                            SendRawToTransport(in remotePeer, _sendDatagramScratch.AsSpan(0, pongLen), null);
                        }
                    }
                    continue;
                }

                // Fast-path 2: Verify 16 B Stratocraft RUDP header + XXH32
                if (!StratocraftWireProtocol.TryDecodeAndVerifyDatagram(datagram, out WirePacketHeader header, out ReadOnlySpan<byte> payload))
                {
                    continue;
                }

                // Handshake & Fast Reconnect packets (may come from new/unbound endpoints)
                if (header.Kind == WireMessageKind.HandshakeClientHello)
                {
                    HandleClientHello(in remotePeer, in header, payload);
                    continue;
                }

                if (header.Kind == WireMessageKind.HandshakeClientAuth)
                {
                    HandleClientAuth(in remotePeer, in header, payload);
                    continue;
                }

                if (header.Kind == WireMessageKind.ReconnectRequest)
                {
                    HandleReconnectRequest(in remotePeer, in header, payload);
                    continue;
                }

                // Authenticated session traffic
                if (!_endpointToSlot.TryGetValue(remotePeer, out ushort slotId) || slotId == 0 || slotId >= _slotCapacity)
                {
                    continue;
                }

                ServerPlayerSlot slot = _slots[slotId];
                if (slot.LifecycleState != PlayerLifecycleNetState.ActiveOnline)
                {
                    continue;
                }

                slot.LastPacketReceivedTimeMs = _serverClockMs;

                if (!slot.Rudp.ProcessIncomingVerifiedDatagram(
                        in header,
                        payload,
                        _serverClockMs,
                        out bool unreliableReady,
                        out ReadOnlySpan<byte> unreliablePayload))
                {
                    continue;
                }

                if (unreliableReady)
                {
                    DispatchAuthenticatedMessage(slot, header.Channel, header.Kind, header.Flags, unreliablePayload);
                }

                while (slot.Rudp.TryDequeueOrderedReliable(
                           _reliableDequeueScratch,
                           out TransportChannel relChan,
                           out WireMessageKind relKind,
                           out WirePacketFlags relFlags,
                           out int relLen))
                {
                    DispatchAuthenticatedMessage(slot, relChan, relKind, relFlags, _reliableDequeueScratch.AsSpan(0, relLen));
                }
            }
        }

        private void HandleClientHello(in NetworkEndpoint remotePeer, in WirePacketHeader header, ReadOnlySpan<byte> payload)
        {
            if (!ConnectionHandshakeManager.TryDecodeClientHello(payload, out byte clientProto, out ulong clientNonce))
            {
                return;
            }

            if (clientProto != WirePacketHeader.CurrentProtocolVersion)
            {
                SendUnconnectedReply(in remotePeer, header.Sequence, WireMessageKind.HandshakeReject, NetErrorCode.VersionMismatch, "Protocol version mismatch.");
                return;
            }

            Span<byte> challengeBuf = stackalloc byte[32];
            int cLen = _handshake.CreateStatelessServerChallenge(in remotePeer, clientNonce, _config.HasPassword, challengeBuf);
            if (cLen > 0)
            {
                int dgramLen = StratocraftWireProtocol.EncodeDatagram(
                    _sendDatagramScratch,
                    WirePacketFlags.IsHandshakeOrKeepAlive,
                    TransportChannel.UnreliableLatestSnapshot,
                    WireMessageKind.HandshakeServerChallenge,
                    sequence: 1,
                    ack: header.Sequence,
                    ackBitfield32: 0u,
                    challengeBuf.Slice(0, cLen));
                if (dgramLen > 0)
                {
                    SendRawToTransport(in remotePeer, _sendDatagramScratch.AsSpan(0, dgramLen), null);
                }
            }
        }

        private void HandleClientAuth(in NetworkEndpoint remotePeer, in WirePacketHeader header, ReadOnlySpan<byte> payload)
        {
            // Idempotent re-send check if client already authenticated from this endpoint
            if (_endpointToSlot.TryGetValue(remotePeer, out ushort existingId) &&
                existingId > 0 &&
                !_slots[existingId].IsLocalInProcessHost &&
                _slots[existingId].LifecycleState == PlayerLifecycleNetState.ActiveOnline)
            {
                ServerPlayerSlot existing = _slots[existingId];
                SendServerWelcomePacket(existing, header.Sequence, WireMessageKind.HandshakeServerWelcome);
                return;
            }

            if (!_handshake.ValidateClientAuth(
                    in remotePeer,
                    payload,
                    _config,
                    _activeOnlinePlayerCount,
                    out AuthenticatedClientClaims claims,
                    out NetErrorCode errCode,
                    out string detail))
            {
                SendUnconnectedReply(in remotePeer, header.Sequence, WireMessageKind.HandshakeReject, errCode, detail);
                return;
            }

            ushort slotId = FindOrAllocateSlotForUuid(claims.PlayerUuid);
            if (slotId == 0)
            {
                SendUnconnectedReply(in remotePeer, header.Sequence, WireMessageKind.HandshakeReject, NetErrorCode.ServerFull, "No free player slots.");
                return;
            }

            ServerPlayerSlot slot = _slots[slotId];
            bool wasSleeping = slot.LifecycleState == PlayerLifecycleNetState.STATE_OFFLINE_SLEEPING;
            bool wasGrace = slot.LifecycleState == PlayerLifecycleNetState.DisconnectedReconnectGrace;

            if (slot.Endpoint.IsValid)
            {
                _endpointToSlot.Remove(slot.Endpoint);
            }

            if (wasSleeping)
            {
                _sleepingBodyCount = Math.Max(0, _sleepingBodyCount - 1);
            }
            if (slot.LifecycleState != PlayerLifecycleNetState.ActiveOnline)
            {
                _activeOnlinePlayerCount++;
            }

            NetPlayerRole assignedRole = _config.AdminPlayerUuids.Contains(claims.PlayerUuid)
                ? NetPlayerRole.Admin
                : NetPlayerRole.Player;

            slot.LifecycleState = PlayerLifecycleNetState.ActiveOnline;
            slot.Role = assignedRole;
            slot.IsLocalInProcessHost = false;
            slot.PlayerUuid = claims.PlayerUuid;
            slot.DisplayName = claims.PlayerDisplayName;
            slot.Endpoint = remotePeer;
            slot.ResumeToken = _handshake.IssueResumeToken(claims.PlayerUuid, slotId);
            slot.LastPacketReceivedTimeMs = _serverClockMs;
            slot.LastPacketSentTimeMs = _serverClockMs;
            slot.Rudp.Reset();
            slot.HasValidAtmosphereBaseline = false;
            ClearAllBaselinesForObserver(slotId);
            _aoiGrid.ClearObserverVisibility(slotId);

            if (!wasSleeping && !wasGrace)
            {
                // Fresh spawn near world origin with slight deterministic offset
                float spawnX = ((slotId % 8) - 4) * 2.0f;
                float spawnZ = ((slotId / 8) % 8) * 2.0f;
                slot.EntityState = NetEntityStateSnapshot.FromWorldFloats(slotId, spawnX, 2.0f, spawnZ, 0f, 0f);
            }
            else
            {
                // Wake up persistent sleeper body at its exact saved world position!
                slot.EntityState.MotionMode4 = 0;
            }

            _endpointToSlot[remotePeer] = slotId;
            _uuidToSlot[claims.PlayerUuid] = slotId;

            SendServerWelcomePacket(slot, header.Sequence, WireMessageKind.HandshakeServerWelcome);
        }

        private void HandleReconnectRequest(in NetworkEndpoint remotePeer, in WirePacketHeader header, ReadOnlySpan<byte> payload)
        {
            if (!ConnectionHandshakeManager.TryDecodeReconnectRequest(payload, out string uuid, out SessionResumeToken128 token, out _))
            {
                SendUnconnectedReply(in remotePeer, header.Sequence, WireMessageKind.HandshakeReject, NetErrorCode.ConnectionLost, "Invalid reconnect packet.");
                return;
            }

            if (!_uuidToSlot.TryGetValue(uuid, out ushort slotId) || slotId == 0 || slotId >= _slotCapacity)
            {
                SendUnconnectedReply(in remotePeer, header.Sequence, WireMessageKind.HandshakeReject, NetErrorCode.Timeout, "Session expired.");
                return;
            }

            ServerPlayerSlot slot = _slots[slotId];
            bool inValidWindow = slot.LifecycleState == PlayerLifecycleNetState.DisconnectedReconnectGrace ||
                                 slot.LifecycleState == PlayerLifecycleNetState.ActiveOnline;

            if (!inValidWindow || !slot.ResumeToken.ConstantTimeEquals(in token))
            {
                SendUnconnectedReply(in remotePeer, header.Sequence, WireMessageKind.HandshakeReject, NetErrorCode.Timeout, "Resume token expired (30s grace exceeded).");
                return;
            }

            double disconnectedElapsedSec = (_serverClockMs - slot.DisconnectStartTimeMs) * 0.001;
            if (slot.LifecycleState == PlayerLifecycleNetState.DisconnectedReconnectGrace &&
                disconnectedElapsedSec > _config.ReconnectGraceSeconds)
            {
                TransitionSlotToSleepingOrEmpty(slot, immediateLogoutOrKick: false);
                SendUnconnectedReply(in remotePeer, header.Sequence, WireMessageKind.HandshakeReject, NetErrorCode.Timeout, "Resume window elapsed.");
                return;
            }

            if (slot.Endpoint.IsValid && slot.Endpoint != remotePeer)
            {
                _endpointToSlot.Remove(slot.Endpoint);
            }

            if (slot.LifecycleState != PlayerLifecycleNetState.ActiveOnline)
            {
                _activeOnlinePlayerCount++;
            }

            slot.LifecycleState = PlayerLifecycleNetState.ActiveOnline;
            slot.Endpoint = remotePeer;
            slot.LastPacketReceivedTimeMs = _serverClockMs;
            slot.LastPacketSentTimeMs = _serverClockMs;
            slot.EntityState.MotionMode4 = 0;
            // Reset transport sequence counters for new ephemeral port while keeping world/chunk/inventory state intact!
            slot.Rudp.Reset();
            _endpointToSlot[remotePeer] = slotId;

            SendServerWelcomePacket(slot, header.Sequence, WireMessageKind.ReconnectAccept);
        }

        private void DispatchAuthenticatedMessage(
            ServerPlayerSlot sender,
            TransportChannel channel,
            WireMessageKind kind,
            WirePacketFlags flags,
            ReadOnlySpan<byte> payload)
        {
            if ((flags & WirePacketFlags.IsFragmented) != 0)
            {
                if (!sender.FragmentAssembler.TryPushFragment(payload, channel, kind, _serverClockMs, out ReadOnlySpan<byte> reassembled))
                {
                    return;
                }
                payload = reassembled;
            }

            if ((flags & WirePacketFlags.HasCoalescedRecords) != 0)
            {
                int cursor = 0;
                while (StratocraftWireProtocol.TryReadNextCoalescedRecord(payload, ref cursor, out WireMessageKind subKind, out ReadOnlySpan<byte> subRec))
                {
                    DispatchSingleRecord(sender, subKind, subRec);
                }
                return;
            }

            DispatchSingleRecord(sender, kind, payload);
        }

        private void DispatchSingleRecord(ServerPlayerSlot sender, WireMessageKind kind, ReadOnlySpan<byte> payload)
        {
            switch (kind)
            {
                case WireMessageKind.KeepAlive:
                    break;

                case WireMessageKind.DisconnectNotice:
                    // Clean client disconnect -> enter 30s grace or sleeping body depending on flag
                    if (payload.Length >= 1 && payload[0] == (byte)NetErrorCode.None)
                    {
                        // Explicit clean logout -> immediately persist STATE_OFFLINE_SLEEPING
                        TransitionSlotToSleepingOrEmpty(sender, immediateLogoutOrKick: true);
                    }
                    else
                    {
                        EnterReconnectGraceWindow(sender);
                    }
                    break;

                case WireMessageKind.PlayerInputCommand:
                    if (PlayerInputCommandPacket.TryReadFrom(payload, out PlayerInputCommandPacket cmd))
                    {
                        ApplyAuthoritativePlayerInput(sender, in cmd);
                    }
                    break;

                case WireMessageKind.StructurePieceDelta:
                    if (NetStructurePieceDelta.TryReadFrom(payload, out NetStructurePieceDelta pieceDelta))
                    {
                        pieceDelta.AuthorPlayerNetId = sender.PlayerNetId;
                        ApplyAndBroadcastStructurePieceDelta(in pieceDelta);
                    }
                    break;

                case WireMessageKind.InventoryDelta:
                    if (NetInventorySlotDelta.TryReadFrom(payload, out NetInventorySlotDelta invDelta))
                    {
                        invDelta.OwnerPlayerNetId = sender.PlayerNetId;
                        ApplyAndReplicateInventoryDelta(in invDelta);
                    }
                    break;

                case WireMessageKind.VoxelEditBatch:
                    if (payload.Length >= 6 && payload.Length <= 1152)
                    {
                        BroadcastReliableToAllOnline(TransportChannel.ReliableOrderedControl, WireMessageKind.VoxelEditBatch, payload);
                    }
                    break;

                case WireMessageKind.TimeScaleCommand:
                    if (payload.Length >= 4)
                    {
                        int milliScale = BinaryPrimitives.ReadInt32LittleEndian(payload.Slice(0, 4));
                        TryRequestTimeScaleChange(sender.PlayerNetId, milliScale * 0.001f);
                    }
                    break;
            }
        }

        private void ApplyAuthoritativePlayerInput(ServerPlayerSlot sender, in PlayerInputCommandPacket cmd)
        {
            if (cmd.ClientCommandTick <= sender.LastProcessedClientCommandTick && sender.LastProcessedClientCommandTick != 0)
            {
                return;
            }

            sender.LastProcessedClientCommandTick = cmd.ClientCommandTick;

            bool sprinting = (cmd.ActionButtonsMask & PlayerInputCommandPacket.ButtonSprint) != 0;
            bool crouching = (cmd.ActionButtonsMask & PlayerInputCommandPacket.ButtonCrouch) != 0;
            bool prone = (cmd.ActionButtonsMask & PlayerInputCommandPacket.ButtonProne) != 0;
            bool parrying = (cmd.ActionButtonsMask & PlayerInputCommandPacket.ButtonParry) != 0;
            bool attacking = (cmd.ActionButtonsMask & PlayerInputCommandPacket.ButtonAttack) != 0;

            float speedMps = prone
                ? StratocraftConstants.ProneSpeedMps
                : (crouching
                    ? StratocraftConstants.CrouchSpeedMps
                    : (sprinting ? StratocraftConstants.SprintSpeedMps : StratocraftConstants.WalkSpeedMps));

            float yawDeg = cmd.LookYawDegrees;
            float pitchDeg = cmd.LookPitchDegrees;
            float yawRad = yawDeg * (MathF.PI / 180.0f);

            float fwd = cmd.MoveForwardNormalized;
            float str = cmd.MoveStrafeNormalized;
            float inputMagSq = (fwd * fwd) + (str * str);
            if (inputMagSq > 1.0f)
            {
                float inv = 1.0f / MathF.Sqrt(inputMagSq);
                fwd *= inv;
                str *= inv;
            }

            float sinY = MathF.Sin(yawRad);
            float cosY = MathF.Cos(yawRad);
            float worldVelX = ((fwd * sinY) + (str * cosY)) * speedMps;
            float worldVelZ = ((fwd * cosY) - (str * sinY)) * speedMps;

            float newX = sender.EntityState.WorldX + (worldVelX * DefaultTickDtSeconds);
            float newY = sender.EntityState.WorldY;
            float newZ = sender.EntityState.WorldZ + (worldVelZ * DefaultTickDtSeconds);

            byte motionMode = inputMagSq < 0.01f
                ? (byte)0
                : (sprinting ? (byte)2 : (crouching ? (byte)3 : (prone ? (byte)4 : (byte)1)));
            byte combatDir = (byte)(((cmd.SwordSwingDirOctantX + 1) & 0x03) | (((cmd.SwordSwingDirOctantY + 1) & 0x03) << 2));
            byte combatPhase = attacking ? (byte)Math.Max((byte)1, cmd.SwordSwingVelocityQ8) : (parrying ? (byte)255 : (byte)0);

            SetAuthoritativePlayerPose(
                sender.PlayerNetId,
                new Vector3(newX, newY, newZ),
                yawDeg,
                pitchDeg,
                motionMode,
                combatDir,
                combatPhase,
                isParrying: parrying);
        }

        private void UpdatePeerLifecyclesAndRetransmissions()
        {
            double heartbeatMs = _config.HeartbeatIntervalSeconds * 1000.0;
            double timeoutMs = _config.ConnectionTimeoutSeconds * 1000.0;
            double graceMs = _config.ReconnectGraceSeconds * 1000.0;

            for (int id = 1; id < _slotCapacity; id++)
            {
                ServerPlayerSlot s = _slots[id];
                if (s.LifecycleState == PlayerLifecycleNetState.ActiveOnline && !s.IsLocalInProcessHost)
                {
                    if ((_serverClockMs - s.LastPacketReceivedTimeMs) >= timeoutMs)
                    {
                        EnterReconnectGraceWindow(s);
                        continue;
                    }

                    // Selective ARQ retransmission & piggyback ACKs
                    int retransmitBudget = 8;
                    while (retransmitBudget-- > 0)
                    {
                        int rLen = s.Rudp.TryEncodeNextRetransmissionOrAck(_sendDatagramScratch, _serverClockMs);
                        if (rLen <= 0)
                        {
                            break;
                        }
                        SendRawToTransport(in s.Endpoint, _sendDatagramScratch.AsSpan(0, rLen), s);
                    }

                    // 1.0 s Heartbeat KeepAlive when idle
                    if ((_serverClockMs - s.LastPacketSentTimeMs) >= heartbeatMs)
                    {
                        int kaLen = s.Rudp.EncodeUnreliableDatagram(
                            _sendDatagramScratch,
                            TransportChannel.UnreliableLatestSnapshot,
                            WireMessageKind.KeepAlive,
                            WirePacketFlags.IsHandshakeOrKeepAlive,
                            ReadOnlySpan<byte>.Empty,
                            _serverClockMs);
                        if (kaLen > 0)
                        {
                            SendRawToTransport(in s.Endpoint, _sendDatagramScratch.AsSpan(0, kaLen), s);
                        }
                    }
                }
                else if (s.LifecycleState == PlayerLifecycleNetState.DisconnectedReconnectGrace)
                {
                    if ((_serverClockMs - s.DisconnectStartTimeMs) >= graceMs)
                    {
                        TransitionSlotToSleepingOrEmpty(s, immediateLogoutOrKick: false);
                    }
                }
            }
        }

        public void SimulateAbruptPeerDrop(ushort playerNetId)
        {
            ServerPlayerSlot? slot = TryGetPlayerSlot(playerNetId);
            if (slot != null && slot.LifecycleState == PlayerLifecycleNetState.ActiveOnline)
            {
                EnterReconnectGraceWindow(slot);
            }
        }

        private void EnterReconnectGraceWindow(ServerPlayerSlot slot)
        {
            if (slot.LifecycleState == PlayerLifecycleNetState.ActiveOnline)
            {
                _activeOnlinePlayerCount = Math.Max(0, _activeOnlinePlayerCount - 1);
            }

            if (slot.Endpoint.IsValid)
            {
                _endpointToSlot.Remove(slot.Endpoint);
            }

            slot.LifecycleState = PlayerLifecycleNetState.DisconnectedReconnectGrace;
            slot.DisconnectStartTimeMs = _serverClockMs;
        }

        private void TransitionSlotToSleepingOrEmpty(ServerPlayerSlot slot, bool immediateLogoutOrKick)
        {
            _ = immediateLogoutOrKick;
            if (slot.LifecycleState == PlayerLifecycleNetState.ActiveOnline)
            {
                _activeOnlinePlayerCount = Math.Max(0, _activeOnlinePlayerCount - 1);
            }

            if (slot.Endpoint.IsValid)
            {
                _endpointToSlot.Remove(slot.Endpoint);
                slot.Endpoint = default;
            }

            // Expire fast resume token once 30s grace window closes or clean logout completes
            slot.ResumeToken = default;

            if (_config.OfflineSleeperMode == OfflineSleeperPolicy.DespawnOnLogout)
            {
                if (!string.IsNullOrEmpty(slot.PlayerUuid))
                {
                    _uuidToSlot.Remove(slot.PlayerUuid);
                }
                slot.LifecycleState = PlayerLifecycleNetState.Empty;
            }
            else
            {
                if (slot.LifecycleState != PlayerLifecycleNetState.STATE_OFFLINE_SLEEPING)
                {
                    _sleepingBodyCount++;
                }
                slot.LifecycleState = PlayerLifecycleNetState.STATE_OFFLINE_SLEEPING;
                slot.EntityState.MotionMode4 = MotionModeOfflineSleeping;

                if (_config.EnableDiskSleeperPersistence)
                {
                    PersistOfflineSleeperJson(slot);
                }
            }
        }

        private void PersistOfflineSleeperJson(ServerPlayerSlot slot)
        {
            try
            {
                string playersDir = Path.Combine(_config.SaveDirectory, "players");
                Directory.CreateDirectory(playersDir);
                string safeId = SanitizeFileName(slot.PlayerUuid);
                string targetPath = Path.Combine(playersDir, safeId + ".json");
                string tmpPath = targetPath + ".tmp";

                string json =
                    "{\n" +
                    $"  \"playerUuid\": \"{slot.PlayerUuid}\",\n" +
                    $"  \"displayName\": \"{slot.DisplayName}\",\n" +
                    "  \"state\": \"STATE_OFFLINE_SLEEPING\",\n" +
                    $"  \"posXRawQ20_12\": {slot.EntityState.PosX.Raw},\n" +
                    $"  \"posYRawQ20_12\": {slot.EntityState.PosY.Raw},\n" +
                    $"  \"posZRawQ20_12\": {slot.EntityState.PosZ.Raw}\n" +
                    "}";

                File.WriteAllText(tmpPath, json, Encoding.UTF8);
                if (File.Exists(targetPath))
                {
                    File.Delete(targetPath);
                }
                File.Move(tmpPath, targetPath);
            }
            catch
            {
                // Non-fatal in read-only sandbox environments.
            }
        }

        private void ReplicateTickForObserver(ServerPlayerSlot observer, int mergedVfxCount)
        {
            ushort obsId = observer.PlayerNetId;
            int coalesceCursor = 0;

            // A. Always include the observer's own authoritative reconciliation state if changed
            EncodeAndCoalesceSingleEntityDelta(observer, obsId, ref coalesceCursor);

            // B. Query concentric 60/20/5/0 Hz SpatialAoiGrid (+12m hysteresis + siege contraction)
            int targetCount = _aoiGrid.QueryEntitiesToReplicateForObserver(
                obsId,
                _serverTick,
                _aoiTargetIdsScratch,
                _aoiTargetTiersScratch);

            // Evict baselines for entities that left AOI hysteresis in O(words) 64-bit SIMD-friendly bitwise AND!
            _aoiGrid.MaskObserverBaselinesWithVisibility(
                obsId,
                _observerHasEntityBaselineBits.AsSpan(obsId * _baselineWordsPerObserver, _baselineWordsPerObserver));

            for (int i = 0; i < targetCount; i++)
            {
                ushort targetId = _aoiTargetIdsScratch[i];
                EncodeAndCoalesceSingleEntityDelta(observer, targetId, ref coalesceCursor);
            }

            // C. 14-Byte SwarmAnchorNetPacket batches (5 Hz inside AOI)
            int swarmCount = _aoiGrid.QuerySwarmAnchorsForObserver(obsId, _serverTick, _swarmQueryScratch);
            if (swarmCount > 0)
            {
                // Pack up to 16 swarm anchors per record (1 + 16*14 = 225 B)
                int idx = 0;
                Span<byte> swarmRec = stackalloc byte[1 + (16 * 14)];
                while (idx < swarmCount)
                {
                    int batch = Math.Min(16, swarmCount - idx);
                    int recLen = 1 + (batch * 14);
                    swarmRec[0] = (byte)batch;
                    for (int k = 0; k < batch; k++)
                    {
                        WriteSwarmAnchor14(in _swarmQueryScratch[idx + k], swarmRec.Slice(1 + (k * 14), 14));
                    }
                    idx += batch;

                    AppendOrFlushCoalescedUnreliable(
                        observer,
                        ref coalesceCursor,
                        WireMessageKind.SwarmAnchorBatch,
                        swarmRec.Slice(0, recLen));
                }
            }

            // D. 50 ms Merged VFX Morton packets (16 B each)
            if (mergedVfxCount > 0)
            {
                int batch = Math.Min(32, mergedVfxCount);
                Span<byte> vfxRec = stackalloc byte[1 + (32 * MergedVfxMortonNetPacket.ByteSize)];
                vfxRec[0] = (byte)batch;
                for (int k = 0; k < batch; k++)
                {
                    _vfxFlushScratch[k].WriteTo(vfxRec.Slice(1 + (k * MergedVfxMortonNetPacket.ByteSize), MergedVfxMortonNetPacket.ByteSize));
                }

                AppendOrFlushCoalescedUnreliable(
                    observer,
                    ref coalesceCursor,
                    WireMessageKind.MergedVfxBatch,
                    vfxRec.Slice(0, 1 + (batch * MergedVfxMortonNetPacket.ByteSize)));
            }

            // E. 1 Hz Atmosphere 9x9 AOI Delta Packet (<= 456 B/s guaranteed)
            if (SpatialAoiAndSwarmNetSystem.ShouldReplicateAtmosphereAoiAtTick(_serverTick, obsId))
            {
                int atmosBytes = AtmosphereAoiSyncPacket.EncodeDeltaPacket(
                    centerCellX: (short)(observer.EntityState.PosX.FloorToInt() / StratocraftConstants.AtmosphereCellSizeMeters),
                    centerCellZ: (short)(observer.EntityState.PosZ.FloorToInt() / StratocraftConstants.AtmosphereCellSizeMeters),
                    serverTimeScale: _authoritativeTimeScale,
                    ensoTeAnomalyK: _ensoAnomalyK,
                    currentWindow81: _serverAtmosphereWindow81,
                    clientBaseline81: observer.AtmosphereBaseline81,
                    hasValidBaseline: ref observer.HasValidAtmosphereBaseline,
                    outWireBuffer: _atmosWireScratch);

                if (atmosBytes > 0)
                {
                    AppendOrFlushCoalescedUnreliable(
                        observer,
                        ref coalesceCursor,
                        WireMessageKind.AtmosphereAoiDelta,
                        _atmosWireScratch.AsSpan(0, atmosBytes));
                }
            }

            // Flush remaining coalesced MTU datagram
            FlushCoalescedUnreliableBuffer(observer, ref coalesceCursor);
        }

        private void EncodeAndCoalesceSingleEntityDelta(ServerPlayerSlot observer, ushort targetId, ref int coalesceCursor)
        {
            ushort obsId = observer.PlayerNetId;
            int matrixIdx = (obsId * _slotCapacity) + targetId;
            bool hasBase = IsObserverBaselineBitSet(obsId, targetId);

            int deltaBytes = DeltaSnapshotEncoder.EncodeDelta(
                in _slots[targetId].EntityState,
                ref _observerEntityBaselines[matrixIdx],
                ref hasBase,
                _entityDeltaScratch);

            if (hasBase)
            {
                SetObserverBaselineBit(obsId, targetId);
            }

            if (deltaBytes > 0)
            {
                AppendOrFlushCoalescedUnreliable(
                    observer,
                    ref coalesceCursor,
                    WireMessageKind.WorldDeltaSnapshot,
                    _entityDeltaScratch.AsSpan(0, deltaBytes));
            }
        }

        private void AppendOrFlushCoalescedUnreliable(
            ServerPlayerSlot observer,
            ref int coalesceCursor,
            WireMessageKind subKind,
            ReadOnlySpan<byte> record)
        {
            if (!StratocraftWireProtocol.TryAppendCoalescedRecord(_coalescePayloadScratch, ref coalesceCursor, subKind, record))
            {
                FlushCoalescedUnreliableBuffer(observer, ref coalesceCursor);
                StratocraftWireProtocol.TryAppendCoalescedRecord(_coalescePayloadScratch, ref coalesceCursor, subKind, record);
            }
        }

        private void FlushCoalescedUnreliableBuffer(ServerPlayerSlot observer, ref int coalesceCursor)
        {
            if (coalesceCursor <= 0)
            {
                return;
            }

            int dgramLen = observer.Rudp.EncodeUnreliableDatagram(
                _sendDatagramScratch,
                TransportChannel.UnreliableLatestSnapshot,
                WireMessageKind.WorldDeltaSnapshot,
                WirePacketFlags.HasCoalescedRecords,
                _coalescePayloadScratch.AsSpan(0, coalesceCursor),
                _serverClockMs);

            coalesceCursor = 0;
            if (dgramLen > 0)
            {
                SendRawToTransport(in observer.Endpoint, _sendDatagramScratch.AsSpan(0, dgramLen), observer);
            }
        }

        private void BroadcastReliableToAllOnline(TransportChannel channel, WireMessageKind kind, ReadOnlySpan<byte> payload)
        {
            for (int id = 1; id < _slotCapacity; id++)
            {
                ServerPlayerSlot s = _slots[id];
                if (s.LifecycleState == PlayerLifecycleNetState.ActiveOnline && !s.IsLocalInProcessHost)
                {
                    SendReliablePossiblyFragmented(s, channel, kind, payload);
                }
            }
        }

        private void SendReliablePossiblyFragmented(
            ServerPlayerSlot target,
            TransportChannel channel,
            WireMessageKind kind,
            ReadOnlySpan<byte> payload)
        {
            int maxSingle = ReliableUdpChannelProcessor.MaxReliablePayloadBytes - 2;
            if (payload.Length <= maxSingle)
            {
                int dgramLen = target.Rudp.EnqueueAndEncodeReliable(
                    _sendDatagramScratch,
                    channel,
                    kind,
                    WirePacketFlags.None,
                    payload,
                    _serverClockMs);
                if (dgramLen > 0)
                {
                    SendRawToTransport(in target.Endpoint, _sendDatagramScratch.AsSpan(0, dgramLen), target);
                }
                return;
            }

            int maxFragSlice = PacketFragmentAssembler.MaxFragmentDataBytes - 2;
            int fragCount = PacketFragmentAssembler.ComputeFragmentCount(payload.Length, maxFragSlice);
            if (fragCount <= 0)
            {
                return;
            }

            uint msgId = target.FragmentAssembler.AllocateNextMessageId();
            for (int f = 0; f < fragCount; f++)
            {
                int fragBodyLen = target.FragmentAssembler.EncodeSingleFragmentPayload(
                    msgId,
                    (byte)f,
                    (byte)fragCount,
                    payload,
                    _fragmentSliceScratch,
                    maxFragSlice);

                if (fragBodyLen > 0)
                {
                    int dgramLen = target.Rudp.EnqueueAndEncodeReliable(
                        _sendDatagramScratch,
                        channel,
                        kind,
                        WirePacketFlags.IsFragmented,
                        _fragmentSliceScratch.AsSpan(0, fragBodyLen),
                        _serverClockMs);
                    if (dgramLen > 0)
                    {
                        SendRawToTransport(in target.Endpoint, _sendDatagramScratch.AsSpan(0, dgramLen), target);
                    }
                }
            }
        }

        private void SendServerWelcomePacket(ServerPlayerSlot slot, ushort ackSeq, WireMessageKind welcomeOrReconnectKind)
        {
            Span<byte> welcome = stackalloc byte[36];
            int wLen = ConnectionHandshakeManager.EncodeServerWelcome(
                slot.PlayerNetId,
                slot.Role,
                _config.WorldSeed,
                _serverTick,
                in slot.ResumeToken,
                _config.WorldRulesSummaryBitpack64,
                welcome);

            if (wLen > 0)
            {
                int dgramLen = StratocraftWireProtocol.EncodeDatagram(
                    _sendDatagramScratch,
                    WirePacketFlags.IsHandshakeOrKeepAlive,
                    TransportChannel.UnreliableLatestSnapshot,
                    welcomeOrReconnectKind,
                    sequence: 1,
                    ack: ackSeq,
                    ackBitfield32: 0u,
                    welcome.Slice(0, wLen));
                if (dgramLen > 0)
                {
                    SendRawToTransport(in slot.Endpoint, _sendDatagramScratch.AsSpan(0, dgramLen), slot);
                }
            }
        }

        private void SendDisconnectNoticeToPeer(ServerPlayerSlot slot, NetErrorCode code, string detail)
        {
            Span<byte> body = stackalloc byte[97];
            int len = ConnectionHandshakeManager.EncodeRejectOrDisconnect(code, detail, body);
            if (len > 0)
            {
                int dgramLen = StratocraftWireProtocol.EncodeDatagram(
                    _sendDatagramScratch,
                    WirePacketFlags.IsHandshakeOrKeepAlive,
                    TransportChannel.UnreliableLatestSnapshot,
                    WireMessageKind.DisconnectNotice,
                    sequence: 1,
                    ack: slot.Rudp.RemoteLatestAck,
                    ackBitfield32: slot.Rudp.RemoteAckBitfield32,
                    body.Slice(0, len));
                if (dgramLen > 0)
                {
                    SendRawToTransport(in slot.Endpoint, _sendDatagramScratch.AsSpan(0, dgramLen), slot);
                }
            }
        }

        private void SendUnconnectedReply(
            in NetworkEndpoint destination,
            ushort ackSeq,
            WireMessageKind kind,
            NetErrorCode errCode,
            string detail)
        {
            Span<byte> body = stackalloc byte[97];
            int len = ConnectionHandshakeManager.EncodeRejectOrDisconnect(errCode, detail, body);
            if (len > 0)
            {
                int dgramLen = StratocraftWireProtocol.EncodeDatagram(
                    _sendDatagramScratch,
                    WirePacketFlags.IsHandshakeOrKeepAlive,
                    TransportChannel.UnreliableLatestSnapshot,
                    kind,
                    sequence: 1,
                    ack: ackSeq,
                    ackBitfield32: 0u,
                    body.Slice(0, len));
                if (dgramLen > 0)
                {
                    SendRawToTransport(in destination, _sendDatagramScratch.AsSpan(0, dgramLen), null);
                }
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private void SendRawToTransport(in NetworkEndpoint destination, ReadOnlySpan<byte> datagram, ServerPlayerSlot? targetSlot)
        {
            int sent = _transport.SendDatagram(in destination, datagram);
            if (sent > 0)
            {
                LastTickBytesSentTotal += sent;
                TotalBytesSentAllTime += sent;
                if (targetSlot != null)
                {
                    targetSlot.LastPacketSentTimeMs = _serverClockMs;
                    targetSlot.BytesSentThisSession += sent;
                    targetSlot.PacketsSentThisSession++;
                }
            }
        }

        internal static void WriteSwarmAnchor14(in SwarmAnchorNetPacket p, Span<byte> dst14)
        {
            BinaryPrimitives.WriteInt16LittleEndian(dst14.Slice(0, 2), p.QuantizedAnchorX);
            BinaryPrimitives.WriteInt16LittleEndian(dst14.Slice(2, 2), p.QuantizedAnchorY);
            BinaryPrimitives.WriteInt16LittleEndian(dst14.Slice(4, 2), p.QuantizedAnchorZ);
            BinaryPrimitives.WriteUInt16LittleEndian(dst14.Slice(6, 2), p.SwarmSeed);
            BinaryPrimitives.WriteUInt16LittleEndian(dst14.Slice(8, 2), p.AliveMemberBitmask16);
            dst14[10] = p.ArchetypeId;
            dst14[11] = p.ActiveCount;
            BinaryPrimitives.WriteUInt16LittleEndian(dst14.Slice(12, 2), (ushort)(p.TargetEntityId & 0xFFFFu));
        }

        internal static SwarmAnchorNetPacket ReadSwarmAnchor14(ReadOnlySpan<byte> src14)
        {
            float ax = BinaryPrimitives.ReadInt16LittleEndian(src14.Slice(0, 2)) * 0.125f;
            float ay = BinaryPrimitives.ReadInt16LittleEndian(src14.Slice(2, 2)) * 0.125f;
            float az = BinaryPrimitives.ReadInt16LittleEndian(src14.Slice(4, 2)) * 0.125f;
            ushort seed = BinaryPrimitives.ReadUInt16LittleEndian(src14.Slice(6, 2));
            ushort alive = BinaryPrimitives.ReadUInt16LittleEndian(src14.Slice(8, 2));
            byte arch = src14[10];
            byte count = src14[11];
            uint target = BinaryPrimitives.ReadUInt16LittleEndian(src14.Slice(12, 2));
            return new SwarmAnchorNetPacket(ax, ay, az, seed, alive, arch, count, target);
        }

        private ushort FindOrAllocateSlotForUuid(string playerUuid)
        {
            if (_uuidToSlot.TryGetValue(playerUuid, out ushort existingId) &&
                existingId > 0 &&
                existingId < _slotCapacity &&
                _slots[existingId].LifecycleState != PlayerLifecycleNetState.Empty)
            {
                return existingId;
            }

            for (ushort id = 1; id < _slotCapacity; id++)
            {
                if (_slots[id].LifecycleState == PlayerLifecycleNetState.Empty)
                {
                    return id;
                }
            }

            return 0;
        }

        private bool HasAdminOrHostAuthority(ushort actorNetId)
        {
            ServerPlayerSlot? s = TryGetPlayerSlot(actorNetId);
            return s != null && (s.IsLocalInProcessHost || s.Role == NetPlayerRole.Host || s.Role == NetPlayerRole.Admin);
        }

        private bool HasModeratorOrAdminAuthority(ushort actorNetId)
        {
            ServerPlayerSlot? s = TryGetPlayerSlot(actorNetId);
            return s != null && (s.IsLocalInProcessHost || s.Role >= NetPlayerRole.Moderator);
        }

        private void InitializeDefaultAtmosphereWindow()
        {
            for (int i = 0; i < _serverAtmosphereWindow81.Length; i++)
            {
                _serverAtmosphereWindow81[i] = new AtmosphereAoiCellSample
                {
                    AirTempDeciC = 180,             // 18.0 C
                    StationPressureDeciHpa = 5132,  // 1013.2 hPa
                    CloudWaterCentiKgPerM2 = 45,
                    PrecipDeciMmPerHour = 0,
                    WindXCentiMps = 250,
                    WindZCentiMps = 100,
                    CloudBase16m = 75,
                    CloudThickness32m = 12,
                    ActiveKindRaw = (byte)PrecipitationKind.None,
                    HazardFlagsLowByte = 0
                };
            }
        }

        private void ClearAllBaselinesForObserver(ushort observerId)
        {
            Array.Clear(_observerHasEntityBaselineBits, observerId * _baselineWordsPerObserver, _baselineWordsPerObserver);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private bool IsObserverBaselineBitSet(ushort observerId, ushort targetId)
        {
            int idx = (observerId * _baselineWordsPerObserver) + (targetId >> 6);
            return (_observerHasEntityBaselineBits[idx] & (1UL << (targetId & 63))) != 0UL;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private void SetObserverBaselineBit(ushort observerId, ushort targetId)
        {
            int idx = (observerId * _baselineWordsPerObserver) + (targetId >> 6);
            _observerHasEntityBaselineBits[idx] |= 1UL << (targetId & 63);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private void ClearObserverBaselineBit(ushort observerId, ushort targetId)
        {
            int idx = (observerId * _baselineWordsPerObserver) + (targetId >> 6);
            _observerHasEntityBaselineBits[idx] &= ~(1UL << (targetId & 63));
        }

        private static string SanitizeFileName(string input)
        {
            var sb = new StringBuilder(input.Length);
            for (int i = 0; i < input.Length; i++)
            {
                char ch = input[i];
                if (char.IsLetterOrDigit(ch) || ch == '-' || ch == '_')
                {
                    sb.Append(ch);
                }
            }
            return sb.Length == 0 ? "player" : sb.ToString();
        }

        public virtual void Dispose()
        {
            if (_ownsTransport)
            {
                _transport.Dispose();
            }
        }
    }
}
