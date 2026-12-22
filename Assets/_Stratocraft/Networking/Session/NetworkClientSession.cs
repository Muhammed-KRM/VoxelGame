#nullable enable
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Numerics;
using Stratocraft.Core.Constants;
using Stratocraft.Core.Modding;
using Stratocraft.Core.Weather;
using Stratocraft.Networking.Config;
using Stratocraft.Networking.Discovery;
using Stratocraft.Networking.Replication;
using Stratocraft.Networking.Transport;
using Stratocraft.Networking.Wire;

namespace Stratocraft.Networking.Session
{
    public enum ClientConnectionState : byte
    {
        Disconnected = 0,
        SendingClientHello = 1,
        SendingClientAuth = 2,
        Connected = 3,
        ReconnectingWithToken = 4,
        RejectedOrDisconnected = 5
    }

    /// <summary>
    /// Pure-C# zero-steady-state-GC authoritative network client session supporting:
    /// - 4-way DoS cookie handshake + salted SHA-256 room password + Zero-Trust mod SHA-256 check,
    /// - Direct <c>IP:Port</c>, <c>STRT-XXXX-XXXX</c> Invite Code, and Singleplayer Loopback connection,
    /// - 60 Hz <see cref="PlayerInputCommandPacket"/> ring buffer with Client-Side Prediction &amp; Server Reconciliation,
    /// - Exponential backoff (2 s -&gt; 4 s -&gt; 8 s) automatic fast reconnect using 30-second <see cref="SessionResumeToken128"/>,
    /// - Reception of bit-packed player deltas, structure deltas, collapse events, inventory deltas,
    ///   1 Hz 9x9 Atmosphere AOI weather window, 14 B SwarmAnchors, 16 B Merged VFX, and fragmented LZ4 voxel chunks.
    /// </summary>
    public sealed class NetworkClientSession : IDisposable
    {
        private const int PredictionHistorySlots = 128;

        private struct PredictedInputFrame
        {
            public uint CommandTick;
            public PlayerInputCommandPacket Command;
            public Vector3 PredictedEndPosition;
        }

        private readonly INetworkTransport _transport;
        private readonly bool _ownsTransport;
        private readonly ReliableUdpChannelProcessor _rudp = new ReliableUdpChannelProcessor();
        private readonly PacketFragmentAssembler _fragmentAssembler = new PacketFragmentAssembler(maxConcurrentMessages: 8, maxBytesPerSlot: 131072);

        private readonly PredictedInputFrame[] _predictionRing = new PredictedInputFrame[PredictionHistorySlots];
        private readonly Dictionary<ushort, NetEntityStateSnapshot> _replicatedEntities = new Dictionary<ushort, NetEntityStateSnapshot>(256);
        private readonly Dictionary<uint, NetStructurePieceDelta> _replicatedStructures = new Dictionary<uint, NetStructurePieceDelta>(256);
        private readonly NetInventorySlotDelta[] _localInventory = new NetInventorySlotDelta[ServerPlayerSlot.MaxSyncedInventorySlots];
        private readonly AtmosphereAoiCellSample[] _clientAtmosphereWindow81 = new AtmosphereAoiCellSample[AtmosphereAoiSyncPacket.AoiCellCount];
        private readonly SwarmAnchorNetPacket[] _latestSwarmAnchors = new SwarmAnchorNetPacket[128];
        private readonly MergedVfxMortonNetPacket[] _latestMergedVfx = new MergedVfxMortonNetPacket[128];
        private readonly byte[] _lastReceivedVoxelChunkPacket = new byte[32768];
        private readonly VoxelEditNetEntry[] _lastReceivedVoxelEdits = new VoxelEditNetEntry[190];
        private readonly ushort[] _lastCollapseSeveredPieces = new ushort[256];

        private readonly byte[] _recvScratch = new byte[2048];
        private readonly byte[] _sendScratch = new byte[2048];
        private readonly byte[] _reliableDequeueScratch = new byte[2048];

        private NetworkEndpoint _serverEndpoint;
        private string _playerUuid;
        private string _playerDisplayName;
        private string _roomPassword = string.Empty;
        private ModPackageManifest[] _clientMods = Array.Empty<ModPackageManifest>();
        private byte _overrideProtocolVersion = WirePacketHeader.CurrentProtocolVersion;

        private ulong _clientNonce64;
        private ulong _challengeCookie64;
        private ulong _challengeSalt64;
        private double _clientClockMs;
        private double _lastHandshakeSendMs;
        private double _lastPacketReceivedMs;
        private double _lastPacketSentMs;

        private int _autoReconnectAttempt;
        private double _nextReconnectAttemptAtMs;

        private uint _clientCommandTick;
        private uint _latestObservedServerTick;

        public ClientConnectionState State { get; private set; } = ClientConnectionState.Disconnected;
        public NetErrorCode LastErrorCode { get; private set; } = NetErrorCode.None;
        public string LastRejectOrDisconnectDetail { get; private set; } = string.Empty;

        public ushort AssignedPlayerNetId { get; private set; }
        public NetPlayerRole AssignedRole { get; private set; }
        public int WorldSeed { get; private set; }
        public ulong WorldRulesSummaryBitpack64 { get; private set; }
        public SessionResumeToken128 ResumeToken { get; private set; }
        public float ServerTimeScale { get; private set; } = 1.0f;
        public float SmoothedRttMs => _rudp.SmoothedRttMs;

        public Vector3 PredictedLocalPosition { get; private set; }
        public int LatestSwarmAnchorCount { get; private set; }
        public int LatestMergedVfxCount { get; private set; }
        public int ReceivedAtmospherePacketsCount { get; private set; }
        public int LastReceivedVoxelChunkByteLength { get; private set; }
        public int LastReceivedVoxelEditCount { get; private set; }
        public StructureCollapseNetHeader LastReceivedCollapseHeader { get; private set; }
        public int LastReceivedCollapseSeveredCount { get; private set; }

        public long TotalBytesReceived { get; private set; }
        public long TotalBytesSent { get; private set; }
        public long TotalPacketsReceived { get; private set; }

        public NetworkClientSession(
            INetworkTransport transport,
            string playerUuid,
            string playerDisplayName,
            bool ownsTransport = true)
        {
            _transport = transport ?? throw new ArgumentNullException(nameof(transport));
            _ownsTransport = ownsTransport;
            _playerUuid = string.IsNullOrWhiteSpace(playerUuid) ? Guid.NewGuid().ToString("D") : playerUuid;
            _playerDisplayName = string.IsNullOrWhiteSpace(playerDisplayName) ? "Gezgin" : playerDisplayName;
            _clientNonce64 = (ulong)System.Diagnostics.Stopwatch.GetTimestamp() ^ ((ulong)_playerUuid.GetHashCode() << 19) ^ 0x5343_2026_9E37UL;
        }

        public static NetworkClientSession CreateUdpClient(string playerUuid, string playerDisplayName)
        {
            var udp = new UdpSocketNetworkTransport();
            udp.TryBind(0, 4);
            return new NetworkClientSession(udp, playerUuid, playerDisplayName, ownsTransport: true);
        }

        public void SetClientMods(ModPackageManifest[]? mods)
        {
            _clientMods = mods ?? Array.Empty<ModPackageManifest>();
        }

        public void SetProtocolVersionForTest(byte protocolVersion)
        {
            _overrideProtocolVersion = protocolVersion;
        }

        public bool BeginConnect(in NetworkEndpoint serverEndpoint, string roomPassword = "")
        {
            if (!_transport.IsBound && !_transport.TryBind(0, 4))
            {
                return false;
            }

            _serverEndpoint = serverEndpoint;
            _roomPassword = roomPassword ?? string.Empty;
            _rudp.Reset();
            LastErrorCode = NetErrorCode.None;
            LastRejectOrDisconnectDetail = string.Empty;
            _autoReconnectAttempt = 0;
            State = ClientConnectionState.SendingClientHello;
            _lastHandshakeSendMs = -10000.0;
            _lastPacketReceivedMs = _clientClockMs;
            SendHandshakeStepIfDue(forceNow: true);
            return true;
        }

        public bool BeginConnectWithInviteCode(string inviteCode, string roomPassword = "")
        {
            if (!InviteCodeCodec.TryDecode(inviteCode, out NetworkEndpoint ep, out _))
            {
                LastErrorCode = NetErrorCode.ConnectionLost;
                LastRejectOrDisconnectDetail = "Invalid STRT invite code.";
                State = ClientConnectionState.RejectedOrDisconnected;
                return false;
            }

            return BeginConnect(in ep, roomPassword);
        }

        /// <summary>
        /// Initiates fast reconnect within the 30-second server grace window using <see cref="ResumeToken"/>
        /// (exponential backoff schedule: 2 s -&gt; 4 s -&gt; 8 s).
        /// </summary>
        public bool BeginFastReconnect(INetworkTransport? replacementTransportEndpointCheck = null)
        {
            _ = replacementTransportEndpointCheck;
            if (!ResumeToken.IsValid || !_serverEndpoint.IsValid)
            {
                return false;
            }

            if (!_transport.IsBound && !_transport.TryBind(0, 4))
            {
                return false;
            }

            _rudp.Reset();
            LastErrorCode = NetErrorCode.None;
            State = ClientConnectionState.ReconnectingWithToken;
            _lastHandshakeSendMs = -10000.0;
            _lastPacketReceivedMs = _clientClockMs;
            SendHandshakeStepIfDue(forceNow: true);
            return true;
        }

        public bool BeginFastReconnectWithToken(in NetworkEndpoint serverEndpoint, in SessionResumeToken128 token)
        {
            if (!token.IsValid)
            {
                return false;
            }

            if (!_transport.IsBound && !_transport.TryBind(0, 4))
            {
                return false;
            }

            _serverEndpoint = serverEndpoint;
            ResumeToken = token;
            _rudp.Reset();
            LastErrorCode = NetErrorCode.None;
            State = ClientConnectionState.ReconnectingWithToken;
            _lastHandshakeSendMs = -10000.0;
            _lastPacketReceivedMs = _clientClockMs;
            SendHandshakeStepIfDue(forceNow: true);
            return true;
        }

        /// <summary>
        /// Computes exponential backoff delay (2 s -&gt; 4 s -&gt; 8 s, max 3 attempts within 30 s grace window).
        /// </summary>
        public static float GetReconnectBackoffSeconds(int attemptZeroBased)
        {
            int clamped = Math.Clamp(attemptZeroBased, 0, 2);
            return 2.0f * (1 << clamped); // 2s, 4s, 8s
        }

        /// <summary>
        /// Samples &amp; sends a 20-Byte 60 Hz <see cref="PlayerInputCommandPacket"/>, immediately applying
        /// Client-Side Prediction locally and storing the command in the 128-slot reconciliation ring (0 B GC).
        /// </summary>
        public void SubmitInputCommand60Hz(
            float moveForwardNeg1To1,
            float moveStrafeNeg1To1,
            float lookYawDegrees,
            float lookPitchDegrees,
            ushort actionButtonsMask = 0,
            byte hotbarSlotAndStance = 0,
            sbyte swordDirX = 0,
            sbyte swordDirY = 0,
            byte swordVelQ8 = 0)
        {
            if (State != ClientConnectionState.Connected)
            {
                return;
            }

            _clientCommandTick++;
            float wrappedYaw = lookYawDegrees % 360.0f;
            if (wrappedYaw < 0.0f) wrappedYaw += 360.0f;

            var cmd = new PlayerInputCommandPacket(
                clientCommandTick: _clientCommandTick,
                observedServerRenderTick: _latestObservedServerTick,
                moveForwardQ7: (sbyte)Math.Clamp((int)MathF.Round(moveForwardNeg1To1 * 127.0f), -127, 127),
                moveStrafeQ7: (sbyte)Math.Clamp((int)MathF.Round(moveStrafeNeg1To1 * 127.0f), -127, 127),
                lookYaw16: (ushort)Math.Clamp((int)MathF.Round((wrappedYaw / 360.0f) * 65535.0f), 0, 65535),
                lookPitch16: (short)Math.Clamp((int)MathF.Round((Math.Clamp(lookPitchDegrees, -90f, 90f) / 90.0f) * 32767.0f), -32767, 32767),
                actionButtonsMask: actionButtonsMask,
                activeHotbarSlotAndStance: hotbarSlotAndStance,
                swordSwingDirOctantX: swordDirX,
                swordSwingDirOctantY: swordDirY,
                swordSwingVelocityQ8: swordVelQ8);

            PredictedLocalPosition = IntegrateMovementStep(PredictedLocalPosition, in cmd);
            _predictionRing[_clientCommandTick % PredictionHistorySlots] = new PredictedInputFrame
            {
                CommandTick = _clientCommandTick,
                Command = cmd,
                PredictedEndPosition = PredictedLocalPosition
            };

            Span<byte> payload = stackalloc byte[PlayerInputCommandPacket.ByteSize];
            cmd.WriteTo(payload);

            int dgramLen = _rudp.EncodeUnreliableDatagram(
                _sendScratch,
                TransportChannel.UnreliableSequencedInput,
                WireMessageKind.PlayerInputCommand,
                WirePacketFlags.None,
                payload,
                _clientClockMs);

            if (dgramLen > 0)
            {
                SendRaw(_sendScratch.AsSpan(0, dgramLen));
            }
        }

        public void SendStructurePieceDelta(in NetStructurePieceDelta delta)
        {
            if (State != ClientConnectionState.Connected)
            {
                return;
            }

            Span<byte> payload = stackalloc byte[NetStructurePieceDelta.ByteSize];
            delta.WriteTo(payload);
            SendReliableControl(WireMessageKind.StructurePieceDelta, payload);
        }

        public void SendInventoryDelta(in NetInventorySlotDelta delta)
        {
            if (State != ClientConnectionState.Connected)
            {
                return;
            }

            Span<byte> payload = stackalloc byte[NetInventorySlotDelta.ByteSize];
            delta.WriteTo(payload);
            SendReliableControl(WireMessageKind.InventoryDelta, payload);
        }

        public void SendTimeScaleRequest(float requestedTimeScale)
        {
            if (State != ClientConnectionState.Connected)
            {
                return;
            }

            Span<byte> payload = stackalloc byte[4];
            int milli = (int)MathF.Round(requestedTimeScale * 1000.0f);
            BinaryPrimitives.WriteInt32LittleEndian(payload, milli);
            SendReliableControl(WireMessageKind.TimeScaleCommand, payload);
        }

        public void SendCleanLogout()
        {
            if (State == ClientConnectionState.Connected)
            {
                Span<byte> body = stackalloc byte[97];
                int len = ConnectionHandshakeManager.EncodeRejectOrDisconnect(NetErrorCode.None, "Client logout", body);
                SendReliableControl(WireMessageKind.DisconnectNotice, body.Slice(0, len));
            }

            State = ClientConnectionState.Disconnected;
        }

        /// <summary>
        /// Advances the client network state machine, polling transport datagrams, reassembling fragments,
        /// driving handshake / exponential backoff reconnect, and flushing RUDP ACKs/retransmissions (0 B steady-state GC).
        /// </summary>
        public void StepClientTick(float dtSeconds = AuthoritativeServerSession.DefaultTickDtSeconds, bool enableAutoReconnect = false)
        {
            float clampedDt = Math.Clamp(dtSeconds, 0.001f, 0.25f);
            _clientClockMs += clampedDt * 1000.0f;

            PollIncomingDatagrams();

            if (State == ClientConnectionState.SendingClientHello ||
                State == ClientConnectionState.SendingClientAuth ||
                State == ClientConnectionState.ReconnectingWithToken)
            {
                if ((_clientClockMs - _lastPacketReceivedMs) > 10000.0)
                {
                    LastErrorCode = NetErrorCode.Timeout;
                    LastRejectOrDisconnectDetail = NetErrorCode.Timeout.ToTurkishSummary();
                    State = ClientConnectionState.RejectedOrDisconnected;
                }
                else
                {
                    SendHandshakeStepIfDue(forceNow: false);
                }
                return;
            }

            if (State == ClientConnectionState.Connected)
            {
                if ((_clientClockMs - _lastPacketReceivedMs) > 10000.0)
                {
                    LastErrorCode = NetErrorCode.ConnectionLost;
                    LastRejectOrDisconnectDetail = NetErrorCode.ConnectionLost.ToTurkishSummary();
                    if (enableAutoReconnect && ResumeToken.IsValid && _autoReconnectAttempt < 3)
                    {
                        float delaySec = GetReconnectBackoffSeconds(_autoReconnectAttempt++);
                        _nextReconnectAttemptAtMs = _clientClockMs + (delaySec * 1000.0);
                        State = ClientConnectionState.RejectedOrDisconnected;
                    }
                    else
                    {
                        State = ClientConnectionState.RejectedOrDisconnected;
                    }
                    return;
                }

                int budget = 8;
                while (budget-- > 0)
                {
                    int rLen = _rudp.TryEncodeNextRetransmissionOrAck(_sendScratch, _clientClockMs);
                    if (rLen <= 0)
                    {
                        break;
                    }
                    SendRaw(_sendScratch.AsSpan(0, rLen));
                }

                if ((_clientClockMs - _lastPacketSentMs) >= 1000.0)
                {
                    int kaLen = _rudp.EncodeUnreliableDatagram(
                        _sendScratch,
                        TransportChannel.UnreliableLatestSnapshot,
                        WireMessageKind.KeepAlive,
                        WirePacketFlags.IsHandshakeOrKeepAlive,
                        ReadOnlySpan<byte>.Empty,
                        _clientClockMs);
                    if (kaLen > 0)
                    {
                        SendRaw(_sendScratch.AsSpan(0, kaLen));
                    }
                }
            }
            else if (State == ClientConnectionState.RejectedOrDisconnected &&
                     enableAutoReconnect &&
                     LastErrorCode == NetErrorCode.ConnectionLost &&
                     ResumeToken.IsValid &&
                     _autoReconnectAttempt <= 3 &&
                     _clientClockMs >= _nextReconnectAttemptAtMs)
            {
                BeginFastReconnect();
            }
        }

        public bool TryGetReplicatedEntity(ushort entityNetId, out NetEntityStateSnapshot snapshot)
        {
            return _replicatedEntities.TryGetValue(entityNetId, out snapshot);
        }

        public int CopyReplicatedEntities(List<NetEntityStateSnapshot> destination)
        {
            if (destination == null)
            {
                return 0;
            }

            destination.Clear();
            foreach (KeyValuePair<ushort, NetEntityStateSnapshot> kvp in _replicatedEntities)
            {
                destination.Add(kvp.Value);
            }
            return destination.Count;
        }

        public bool TryGetReplicatedStructure(uint pieceId, out NetStructurePieceDelta piece)
        {
            return _replicatedStructures.TryGetValue(pieceId, out piece);
        }

        public NetInventorySlotDelta GetLocalInventorySlot(int slotIndex)
        {
            if ((uint)slotIndex >= (uint)_localInventory.Length)
            {
                return default;
            }
            return _localInventory[slotIndex];
        }

        public AtmosphereAoiCellSample GetAtmosphereCell(int index0To80)
        {
            if ((uint)index0To80 >= (uint)_clientAtmosphereWindow81.Length)
            {
                return default;
            }
            return _clientAtmosphereWindow81[index0To80];
        }

        public ReadOnlySpan<byte> GetLastReceivedVoxelChunkBytes()
        {
            return _lastReceivedVoxelChunkPacket.AsSpan(0, LastReceivedVoxelChunkByteLength);
        }

        public ReadOnlySpan<ushort> GetLastCollapseSeveredPieces()
        {
            return _lastCollapseSeveredPieces.AsSpan(0, LastReceivedCollapseSeveredCount);
        }

        private void PollIncomingDatagrams()
        {
            int budget = 1024;
            while (budget-- > 0 &&
                   _transport.TryPollEvent(_recvScratch, out TransportEventKind evKind, out NetworkEndpoint sender, out int bytes))
            {
                if (evKind != TransportEventKind.DataReceived || bytes <= 0)
                {
                    continue;
                }

                if (_serverEndpoint.IsValid && sender != _serverEndpoint)
                {
                    continue;
                }

                ReadOnlySpan<byte> datagram = _recvScratch.AsSpan(0, bytes);
                if (!StratocraftWireProtocol.TryDecodeAndVerifyDatagram(datagram, out WirePacketHeader header, out ReadOnlySpan<byte> payload))
                {
                    continue;
                }

                TotalBytesReceived += bytes;
                TotalPacketsReceived++;
                _lastPacketReceivedMs = _clientClockMs;

                if (header.Kind == WireMessageKind.HandshakeServerChallenge)
                {
                    if (State == ClientConnectionState.SendingClientHello &&
                        ConnectionHandshakeManager.TryDecodeServerChallenge(payload, out _challengeCookie64, out _challengeSalt64, out _))
                    {
                        State = ClientConnectionState.SendingClientAuth;
                        SendHandshakeStepIfDue(forceNow: true);
                    }
                    continue;
                }

                if (header.Kind == WireMessageKind.HandshakeServerWelcome ||
                    header.Kind == WireMessageKind.ReconnectAccept)
                {
                    if (ConnectionHandshakeManager.TryDecodeServerWelcome(
                            payload,
                            out ushort assignedId,
                            out NetPlayerRole role,
                            out int seed,
                            out uint srvTick,
                            out SessionResumeToken128 token,
                            out ulong rulesPack))
                    {
                        AssignedPlayerNetId = assignedId;
                        AssignedRole = role;
                        WorldSeed = seed;
                        _latestObservedServerTick = srvTick;
                        ResumeToken = token;
                        WorldRulesSummaryBitpack64 = rulesPack;
                        LastErrorCode = NetErrorCode.None;
                        _autoReconnectAttempt = 0;
                        State = ClientConnectionState.Connected;
                    }
                    continue;
                }

                if (header.Kind == WireMessageKind.HandshakeReject ||
                    header.Kind == WireMessageKind.DisconnectNotice)
                {
                    if (ConnectionHandshakeManager.TryDecodeRejectOrDisconnect(payload, out NetErrorCode err, out string detail))
                    {
                        LastErrorCode = err;
                        LastRejectOrDisconnectDetail = detail;
                        State = ClientConnectionState.RejectedOrDisconnected;
                    }
                    continue;
                }

                if (State != ClientConnectionState.Connected)
                {
                    continue;
                }

                if (!_rudp.ProcessIncomingVerifiedDatagram(
                        in header,
                        payload,
                        _clientClockMs,
                        out bool unreliableReady,
                        out ReadOnlySpan<byte> unreliablePayload))
                {
                    continue;
                }

                if (unreliableReady)
                {
                    ProcessAuthenticatedPayload(header.Channel, header.Kind, header.Flags, unreliablePayload);
                }

                while (_rudp.TryDequeueOrderedReliable(
                           _reliableDequeueScratch,
                           out TransportChannel relChan,
                           out WireMessageKind relKind,
                           out WirePacketFlags relFlags,
                           out int relLen))
                {
                    ProcessAuthenticatedPayload(relChan, relKind, relFlags, _reliableDequeueScratch.AsSpan(0, relLen));
                }
            }
        }

        private void ProcessAuthenticatedPayload(
            TransportChannel channel,
            WireMessageKind kind,
            WirePacketFlags flags,
            ReadOnlySpan<byte> payload)
        {
            if ((flags & WirePacketFlags.IsFragmented) != 0)
            {
                if (!_fragmentAssembler.TryPushFragment(payload, channel, kind, _clientClockMs, out ReadOnlySpan<byte> full))
                {
                    return;
                }
                payload = full;
            }

            if ((flags & WirePacketFlags.HasCoalescedRecords) != 0)
            {
                int cursor = 0;
                while (StratocraftWireProtocol.TryReadNextCoalescedRecord(payload, ref cursor, out WireMessageKind subKind, out ReadOnlySpan<byte> rec))
                {
                    ApplySingleRecord(subKind, rec);
                }
                return;
            }

            ApplySingleRecord(kind, payload);
        }

        private void ApplySingleRecord(WireMessageKind kind, ReadOnlySpan<byte> rec)
        {
            switch (kind)
            {
                case WireMessageKind.WorldDeltaSnapshot:
                {
                    if (rec.Length < 3)
                    {
                        break;
                    }

                    ushort targetId = BinaryPrimitives.ReadUInt16LittleEndian(rec.Slice(0, 2));
                    _replicatedEntities.TryGetValue(targetId, out NetEntityStateSnapshot state);

                    int offset = 0;
                    if (DeltaSnapshotEncoder.TryDecodeAndApplyDelta(rec, ref offset, ref state, out _, out _))
                    {
                        _replicatedEntities[targetId] = state;
                        _latestObservedServerTick++;

                        if (targetId == AssignedPlayerNetId)
                        {
                            Vector3 authPos = new Vector3(state.WorldX, state.WorldY, state.WorldZ);
                            // Smooth server reconciliation if prediction drifted beyond 0.25 m
                            if (Vector3.DistanceSquared(PredictedLocalPosition, authPos) > 0.0625f)
                            {
                                PredictedLocalPosition = authPos;
                            }
                        }
                    }
                    break;
                }

                case WireMessageKind.AtmosphereAoiDelta:
                {
                    if (AtmosphereAoiSyncPacket.TryDecodeAndApplyDeltaPacket(rec, _clientAtmosphereWindow81, out AtmosphereAoiPacketHeader hdr))
                    {
                        ServerTimeScale = hdr.TimeScaleMultiplier;
                        ReceivedAtmospherePacketsCount++;
                    }
                    break;
                }

                case WireMessageKind.SwarmAnchorBatch:
                {
                    if (rec.Length >= 1)
                    {
                        int count = Math.Min(_latestSwarmAnchors.Length, (int)rec[0]);
                        if (rec.Length >= 1 + (count * 14))
                        {
                            for (int i = 0; i < count; i++)
                            {
                                _latestSwarmAnchors[i] = AuthoritativeServerSession.ReadSwarmAnchor14(rec.Slice(1 + (i * 14), 14));
                            }
                            LatestSwarmAnchorCount = count;
                        }
                    }
                    break;
                }

                case WireMessageKind.MergedVfxBatch:
                {
                    if (rec.Length >= 1)
                    {
                        int count = Math.Min(_latestMergedVfx.Length, (int)rec[0]);
                        if (rec.Length >= 1 + (count * MergedVfxMortonNetPacket.ByteSize))
                        {
                            for (int i = 0; i < count; i++)
                            {
                                MergedVfxMortonNetPacket.TryReadFrom(
                                    rec.Slice(1 + (i * MergedVfxMortonNetPacket.ByteSize), MergedVfxMortonNetPacket.ByteSize),
                                    out _latestMergedVfx[i]);
                            }
                            LatestMergedVfxCount = count;
                        }
                    }
                    break;
                }

                case WireMessageKind.StructurePieceDelta:
                {
                    if (NetStructurePieceDelta.TryReadFrom(rec, out NetStructurePieceDelta piece))
                    {
                        _replicatedStructures[piece.PieceId] = piece;
                    }
                    break;
                }

                case WireMessageKind.InventoryDelta:
                {
                    if (NetInventorySlotDelta.TryReadFrom(rec, out NetInventorySlotDelta inv))
                    {
                        if (inv.OwnerPlayerNetId == AssignedPlayerNetId && inv.SlotIndex < _localInventory.Length)
                        {
                            _localInventory[inv.SlotIndex] = inv;
                        }
                    }
                    break;
                }

                case WireMessageKind.VoxelChunkStream:
                {
                    if (rec.Length <= _lastReceivedVoxelChunkPacket.Length)
                    {
                        rec.CopyTo(_lastReceivedVoxelChunkPacket);
                        LastReceivedVoxelChunkByteLength = rec.Length;
                    }
                    break;
                }

                case WireMessageKind.VoxelEditBatch:
                {
                    if (VoxelChunkDeltaStreamer.TryDecodeVoxelEditBatch(rec, _lastReceivedVoxelEdits, out _, out _, out _, out int editCount))
                    {
                        LastReceivedVoxelEditCount = editCount;
                    }
                    break;
                }

                case WireMessageKind.StructureCollapseEvent:
                {
                    if (StructureCollapseNetEvent.TryDecode(rec, _lastCollapseSeveredPieces, out StructureCollapseNetHeader hdr, out int sevCount))
                    {
                        LastReceivedCollapseHeader = hdr;
                        LastReceivedCollapseSeveredCount = sevCount;
                    }
                    break;
                }
            }
        }

        private void SendHandshakeStepIfDue(bool forceNow)
        {
            if (!forceNow && (_clientClockMs - _lastHandshakeSendMs) < 120.0)
            {
                return;
            }

            _lastHandshakeSendMs = _clientClockMs;

            if (State == ClientConnectionState.SendingClientHello)
            {
                Span<byte> hello = stackalloc byte[16];
                int hLen = ConnectionHandshakeManager.EncodeClientHello(_clientNonce64, hello, _overrideProtocolVersion);
                int dLen = StratocraftWireProtocol.EncodeDatagram(
                    _sendScratch,
                    WirePacketFlags.IsHandshakeOrKeepAlive,
                    TransportChannel.UnreliableLatestSnapshot,
                    WireMessageKind.HandshakeClientHello,
                    sequence: 1,
                    ack: 0,
                    ackBitfield32: 0u,
                    hello.Slice(0, hLen),
                    _overrideProtocolVersion);
                if (dLen > 0)
                {
                    SendRaw(_sendScratch.AsSpan(0, dLen));
                }
            }
            else if (State == ClientConnectionState.SendingClientAuth)
            {
                Span<byte> auth = stackalloc byte[1400];
                int aLen = ConnectionHandshakeManager.EncodeClientAuth(
                    _clientNonce64,
                    _challengeCookie64,
                    _challengeSalt64,
                    _roomPassword,
                    _playerUuid,
                    _playerDisplayName,
                    _clientMods,
                    auth,
                    _overrideProtocolVersion);

                if (aLen > 0)
                {
                    int dLen = StratocraftWireProtocol.EncodeDatagram(
                        _sendScratch,
                        WirePacketFlags.IsHandshakeOrKeepAlive,
                        TransportChannel.UnreliableLatestSnapshot,
                        WireMessageKind.HandshakeClientAuth,
                        sequence: 2,
                        ack: 1,
                        ackBitfield32: 0u,
                        auth.Slice(0, aLen),
                        _overrideProtocolVersion);
                    if (dLen > 0)
                    {
                        SendRaw(_sendScratch.AsSpan(0, dLen));
                    }
                }
            }
            else if (State == ClientConnectionState.ReconnectingWithToken)
            {
                Span<byte> recon = stackalloc byte[64];
                int rLen = ConnectionHandshakeManager.EncodeReconnectRequest(_playerUuid, ResumeToken, _latestObservedServerTick, recon);
                int dLen = StratocraftWireProtocol.EncodeDatagram(
                    _sendScratch,
                    WirePacketFlags.IsHandshakeOrKeepAlive,
                    TransportChannel.UnreliableLatestSnapshot,
                    WireMessageKind.ReconnectRequest,
                    sequence: 1,
                    ack: 0,
                    ackBitfield32: 0u,
                    recon.Slice(0, rLen));
                if (dLen > 0)
                {
                    SendRaw(_sendScratch.AsSpan(0, dLen));
                }
            }
        }

        private void SendReliableControl(WireMessageKind kind, ReadOnlySpan<byte> payload)
        {
            int dgramLen = _rudp.EnqueueAndEncodeReliable(
                _sendScratch,
                TransportChannel.ReliableOrderedControl,
                kind,
                WirePacketFlags.None,
                payload,
                _clientClockMs);
            if (dgramLen > 0)
            {
                SendRaw(_sendScratch.AsSpan(0, dgramLen));
            }
        }

        private void SendRaw(ReadOnlySpan<byte> datagram)
        {
            int sent = _transport.SendDatagram(in _serverEndpoint, datagram);
            if (sent > 0)
            {
                TotalBytesSent += sent;
                _lastPacketSentMs = _clientClockMs;
            }
        }

        private static Vector3 IntegrateMovementStep(Vector3 currentPos, in PlayerInputCommandPacket cmd)
        {
            bool sprinting = (cmd.ActionButtonsMask & PlayerInputCommandPacket.ButtonSprint) != 0;
            bool crouching = (cmd.ActionButtonsMask & PlayerInputCommandPacket.ButtonCrouch) != 0;
            bool prone = (cmd.ActionButtonsMask & PlayerInputCommandPacket.ButtonProne) != 0;

            float speedMps = prone
                ? StratocraftConstants.ProneSpeedMps
                : (crouching
                    ? StratocraftConstants.CrouchSpeedMps
                    : (sprinting ? StratocraftConstants.SprintSpeedMps : StratocraftConstants.WalkSpeedMps));

            float yawRad = cmd.LookYawDegrees * (MathF.PI / 180.0f);
            float fwd = cmd.MoveForwardNormalized;
            float str = cmd.MoveStrafeNormalized;
            float magSq = (fwd * fwd) + (str * str);
            if (magSq > 1.0f)
            {
                float inv = 1.0f / MathF.Sqrt(magSq);
                fwd *= inv;
                str *= inv;
            }

            float sinY = MathF.Sin(yawRad);
            float cosY = MathF.Cos(yawRad);
            float vx = ((fwd * sinY) + (str * cosY)) * speedMps;
            float vz = ((fwd * cosY) - (str * sinY)) * speedMps;

            return new Vector3(
                currentPos.X + (vx * AuthoritativeServerSession.DefaultTickDtSeconds),
                currentPos.Y,
                currentPos.Z + (vz * AuthoritativeServerSession.DefaultTickDtSeconds));
        }

        public void Dispose()
        {
            if (_ownsTransport)
            {
                _transport.Dispose();
            }
        }
    }
}
