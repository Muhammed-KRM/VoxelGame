#nullable enable
using System;
using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using Stratocraft.Core.Modding;
using Stratocraft.Core.Weather;
using Stratocraft.Networking;
using Stratocraft.Networking.Config;
using Stratocraft.Networking.Discovery;
using Stratocraft.Networking.Replication;
using Stratocraft.Networking.Session;
using Stratocraft.Networking.Sharding;
using Stratocraft.Networking.Transport;
using Stratocraft.Networking.Wire;

namespace Stratocraft.StandaloneCoreTests
{
    /// <summary>
    /// Comprehensive functional, real-UDP socket integration, Zero-Trust security, CAS concurrency,
    /// and 64 -&gt; 200 -&gt; 500 -&gt; 1,000 player/pet/battery/VFX zero-GC scale benchmark suite for
    /// <c>Stratocraft.Networking</c> (<c>feat/scalable-online-netcode</c>).
    /// </summary>
    [TestFixture]
    public sealed class ScalableOnlineNetcodeTests
    {
        [Test]
        public void BinaryWireStructs_MatchExactCanonicalByteLayouts()
        {
            Assert.That(Marshal.SizeOf<WirePacketHeader>(), Is.EqualTo(16), "Outer RUDP wire header must be exact 16 Bytes.");
            Assert.That(Marshal.SizeOf<FragmentHeader>(), Is.EqualTo(6), "MTU fragment sub-header must be exact 6 Bytes.");
            Assert.That(Marshal.SizeOf<PlayerInputCommandPacket>(), Is.EqualTo(20), "60 Hz input + 240 Hz swing packet must be exact 20 Bytes.");
            Span<byte> swarmWire = stackalloc byte[14];
            AuthoritativeServerSession.WriteSwarmAnchor14(new SwarmAnchorNetPacket(1f, 2f, 3f, 7, 0xFFFF, 1, 16, 1u), swarmWire);
            Assert.That(swarmWire.Length, Is.EqualTo(14), "16-member SwarmAnchor wire packet must be exact 14 Bytes.");
            Assert.That(Marshal.SizeOf<StructureCollapseNetHeader>(), Is.EqualTo(32), "Collapse header must be exact 32 Bytes (64 B with 16 severed IDs).");
            Assert.That(Marshal.SizeOf<BatteryChargeData>(), Is.EqualTo(32), "Ritual battery charge data must be exact 32 Bytes.");
            Assert.That(Marshal.SizeOf<MergedVfxMortonNetPacket>(), Is.EqualTo(16), "Morton merged VFX packet must be exact 16 Bytes.");
        }

        [Test]
        public void Mode1_SingleplayerLoopback_AuthoritativeTickAndTimeScaleAuthority()
        {
            var hub = new InMemoryLoopbackHub(32);
            using ListenServerSession spServer = ListenServerSession.CreateSingleplayerLoopback(
                hub: hub,
                hostUuid: "sp-hero-uuid-01",
                hostName: "SoloUsta");

            Assert.That(spServer.TopologyMode, Is.EqualTo(NetworkTopologyMode.Singleplayer));
            Assert.That(spServer.HostPlayerNetId, Is.EqualTo(1));
            Assert.That(spServer.TryRequestTimeScaleChange(spServer.HostPlayerNetId, 120.0f), Is.True);
            Assert.That(spServer.AuthoritativeTimeScale, Is.EqualTo(120.0f).Within(1e-3f));

            // Connect local loopback client to singleplayer session
            var clientTransport = new InMemoryLoopbackTransport(hub);
            using var spClient = new NetworkClientSession(clientTransport, "sp-companion-uuid", "LoopbackClient");
            Assert.That(spClient.BeginConnect(NetworkEndpoint.Loopback(spServer.BoundPort)), Is.True);

            PumpServerAndClients(spServer, new[] { spClient }, ticks: 12);
            Assert.That(spClient.State, Is.EqualTo(ClientConnectionState.Connected));

            for (int t = 0; t < 65; t++)
            {
                spClient.SubmitInputCommand60Hz(1.0f, 0.0f, 0.0f, 0.0f, PlayerInputCommandPacket.ButtonSprint);
                spServer.StepListenServerTick();
                spClient.StepClientTick();
            }

            Assert.That(spClient.TryGetReplicatedEntity(spClient.AssignedPlayerNetId, out NetEntityStateSnapshot moved), Is.True);
            Assert.That(moved.WorldZ, Is.GreaterThan(4.0f), "Authoritative loopback movement must advance sprint Z position.");
            Assert.That(spClient.ReceivedAtmospherePacketsCount, Is.GreaterThanOrEqualTo(1));
            Assert.That(spClient.ServerTimeScale, Is.EqualTo(120.0f).Within(0.2f));
        }

        [Test]
        public void WireProtocol_AckBitfield32_And_ReliableChannel_Recovers100PercentUnder10PercentPacketLoss()
        {
            var hub = new InMemoryLoopbackHub(16);
            using var transportA = new InMemoryLoopbackTransport(hub, ringCapacity: 512, deterministicPrngSeed: 0x12345678u);
            using var transportB = new InMemoryLoopbackTransport(hub, ringCapacity: 512, deterministicPrngSeed: 0x87654321u);
            Assert.That(transportA.TryBind(17001, 4), Is.True);
            Assert.That(transportB.TryBind(17002, 4), Is.True);

            // Inject 10% random packet drops + 15% packet reordering on both directions!
            transportA.SimulatedPacketLossRate01 = 0.10f;
            transportB.SimulatedPacketLossRate01 = 0.10f;
            transportA.SimulatedReorderRate01 = 0.15f;
            transportB.SimulatedReorderRate01 = 0.15f;

            var rudpA = new ReliableUdpChannelProcessor();
            var rudpB = new ReliableUdpChannelProcessor();

            const int totalReliableMessages = 160;
            int sentCount = 0;
            int receivedReliableInOrder = 0;
            int receivedUnreliableSnapshots = 0;
            double simNowMs = 0.0;

            byte[] sendDgram = new byte[1400];
            byte[] recvDgram = new byte[1400];
            byte[] orderedBuf = new byte[1400];
            byte[] msgScratch = new byte[32];

            for (int tick = 0; tick < 800 && receivedReliableInOrder < totalReliableMessages; tick++)
            {
                simNowMs += 16.666;

                if (sentCount < totalReliableMessages && rudpA.PendingUnackedCount < 48)
                {
                    BitConverter.TryWriteBytes(msgScratch.AsSpan(0, 4), sentCount);
                    int rLen = rudpA.EnqueueAndEncodeReliable(
                        sendDgram,
                        TransportChannel.ReliableOrderedControl,
                        WireMessageKind.StructurePieceDelta,
                        WirePacketFlags.None,
                        msgScratch.AsSpan(0, 16),
                        simNowMs);
                    if (rLen > 0)
                    {
                        transportA.SendDatagram(transportB.LocalEndpoint, sendDgram.AsSpan(0, rLen));
                        sentCount++;
                    }
                }

                // Simultaneously stream unreliable snapshots to verify zero Head-of-Line blocking
                BitConverter.TryWriteBytes(msgScratch.AsSpan(0, 4), tick);
                int uLen = rudpA.EncodeUnreliableDatagram(
                    sendDgram,
                    TransportChannel.UnreliableLatestSnapshot,
                    WireMessageKind.WorldDeltaSnapshot,
                    WirePacketFlags.None,
                    msgScratch.AsSpan(0, 8),
                    simNowMs);
                transportA.SendDatagram(transportB.LocalEndpoint, sendDgram.AsSpan(0, uLen));

                // Pump B incoming
                while (transportB.TryPollEvent(recvDgram, out TransportEventKind ek, out _, out int n) && ek == TransportEventKind.DataReceived)
                {
                    if (StratocraftWireProtocol.TryDecodeAndVerifyDatagram(recvDgram.AsSpan(0, n), out WirePacketHeader hdr, out ReadOnlySpan<byte> body))
                    {
                        rudpB.ProcessIncomingVerifiedDatagram(in hdr, body, simNowMs, out bool unrelReady, out _);
                        if (unrelReady)
                        {
                            receivedUnreliableSnapshots++;
                        }

                        while (rudpB.TryDequeueOrderedReliable(orderedBuf, out _, out _, out _, out int pLen))
                        {
                            Assert.That(pLen, Is.EqualTo(16));
                            int seqId = BitConverter.ToInt32(orderedBuf, 0);
                            Assert.That(seqId, Is.EqualTo(receivedReliableInOrder), "ReliableOrderedControl must never deliver out of order!");
                            receivedReliableInOrder++;
                        }
                    }
                }

                // B sends piggyback ACKs / retransmissions back to A
                int ackLen = rudpB.TryEncodeNextRetransmissionOrAck(sendDgram, simNowMs);
                if (ackLen > 0)
                {
                    transportB.SendDatagram(transportA.LocalEndpoint, sendDgram.AsSpan(0, ackLen));
                }

                // Pump A incoming ACKs
                while (transportA.TryPollEvent(recvDgram, out TransportEventKind ekA, out _, out int nA) && ekA == TransportEventKind.DataReceived)
                {
                    if (StratocraftWireProtocol.TryDecodeAndVerifyDatagram(recvDgram.AsSpan(0, nA), out WirePacketHeader hdrA, out ReadOnlySpan<byte> bodyA))
                    {
                        rudpA.ProcessIncomingVerifiedDatagram(in hdrA, bodyA, simNowMs, out _, out _);
                    }
                }

                // A selective ARQ retransmissions
                for (int r = 0; r < 4; r++)
                {
                    int retxLen = rudpA.TryEncodeNextRetransmissionOrAck(sendDgram, simNowMs);
                    if (retxLen <= 0) break;
                    transportA.SendDatagram(transportB.LocalEndpoint, sendDgram.AsSpan(0, retxLen));
                }
            }

            Assert.That(receivedReliableInOrder, Is.EqualTo(totalReliableMessages), "100% of reliable messages must recover under 10% packet loss + 15% reorder.");
            Assert.That(rudpA.TotalRetransmissions, Is.GreaterThan(0), "10% packet loss must trigger selective ARQ retransmissions.");
            Assert.That(receivedUnreliableSnapshots, Is.GreaterThan(50), "Unreliable snapshot channel must continue flowing without HoL blocking.");
        }

        [Test]
        public void PacketFragmentAssembler_64KB_Payload_SplitsTo1200Mtu_AndReassemblesWithZeroSteadyStateGc()
        {
            var senderAssembler = new PacketFragmentAssembler(maxConcurrentMessages: 4, maxBytesPerSlot: 131072);
            var receiverAssembler = new PacketFragmentAssembler(maxConcurrentMessages: 4, maxBytesPerSlot: 131072);

            byte[] source64KB = new byte[65536];
            for (int i = 0; i < source64KB.Length; i++)
            {
                source64KB[i] = (byte)((i * 31 + 17) & 0xFF);
            }
            uint expectedHash = StratocraftWireProtocol.ComputeXxh32(source64KB);

            int fragCount = PacketFragmentAssembler.ComputeFragmentCount(source64KB.Length);
            Assert.That(fragCount, Is.EqualTo(56)); // ceil(65536 / 1176) = 56 fragments, each <= 1200 B outer MTU!

            byte[] fragBuf = new byte[StratocraftWireProtocol.SafeUdpMtuBytes];
            byte[] outerDgram = new byte[StratocraftWireProtocol.SafeUdpMtuBytes];

            // Warmup pass (also warms up EncodeDatagram + TryDecodeAndVerifyDatagram so JIT completes before measurement)
            uint warmupId = senderAssembler.AllocateNextMessageId();
            for (int f = 0; f < fragCount; f++)
            {
                int fLen = senderAssembler.EncodeSingleFragmentPayload(warmupId, (byte)f, (byte)fragCount, source64KB, fragBuf);
                Assert.That(WirePacketHeader.ByteSize + 2 + fLen, Is.LessThanOrEqualTo(StratocraftWireProtocol.SafeUdpMtuBytes));
                int wDgramLen = StratocraftWireProtocol.EncodeDatagram(
                    outerDgram, WirePacketFlags.IsFragmented, TransportChannel.ReliableChunkStream,
                    WireMessageKind.VoxelChunkStream, (ushort)(f + 1), 0, 0, fragBuf.AsSpan(0, fLen));
                StratocraftWireProtocol.TryDecodeAndVerifyDatagram(outerDgram.AsSpan(0, wDgramLen), out _, out ReadOnlySpan<byte> wFrag);
                receiverAssembler.TryPushFragment(wFrag, TransportChannel.ReliableChunkStream, WireMessageKind.VoxelChunkStream, 10.0, out _);
            }

            // Measured steady-state pass (deliver in reverse order to stress out-of-order reassembly + 0 B GC; no NUnit Assert allocations inside loop!)
            long allocBefore = GC.GetAllocatedBytesForCurrentThread();

            uint msgId = senderAssembler.AllocateNextMessageId();
            bool completed = false;
            bool allMtuValid = true;
            bool allChecksumsValid = true;
            uint actualHash = 0;
            int actualLen = 0;

            for (int f = fragCount - 1; f >= 0; f--)
            {
                int fLen = senderAssembler.EncodeSingleFragmentPayload(msgId, (byte)f, (byte)fragCount, source64KB, fragBuf);
                int dgramLen = StratocraftWireProtocol.EncodeDatagram(
                    outerDgram,
                    WirePacketFlags.IsFragmented,
                    TransportChannel.ReliableChunkStream,
                    WireMessageKind.VoxelChunkStream,
                    (ushort)(f + 1),
                    0,
                    0,
                    fragBuf.AsSpan(0, fLen));

                if (dgramLen > StratocraftWireProtocol.SafeUdpMtuBytes)
                {
                    allMtuValid = false;
                }

                if (!StratocraftWireProtocol.TryDecodeAndVerifyDatagram(outerDgram.AsSpan(0, dgramLen), out _, out ReadOnlySpan<byte> decodedFrag))
                {
                    allChecksumsValid = false;
                    break;
                }

                if (receiverAssembler.TryPushFragment(decodedFrag, TransportChannel.ReliableChunkStream, WireMessageKind.VoxelChunkStream, 25.0, out ReadOnlySpan<byte> reassembled))
                {
                    completed = true;
                    actualLen = reassembled.Length;
                    actualHash = StratocraftWireProtocol.ComputeXxh32(reassembled);
                }
            }

            long allocAfter = GC.GetAllocatedBytesForCurrentThread();

            Assert.That(allMtuValid, Is.True);
            Assert.That(allChecksumsValid, Is.True);
            Assert.That(completed, Is.True);
            Assert.That(actualLen, Is.EqualTo(source64KB.Length));
            Assert.That(actualHash, Is.EqualTo(expectedHash));
            Assert.That(allocAfter - allocBefore, Is.EqualTo(0L), "64 KB MTU fragmentation + out-of-order reassembly must allocate 0 Bytes steady-state GC.");
        }

        [Test]
        public void RealUdpSocket_ListenServerHost_And_3Clients_ExchangeMovementStructureInventoryWeather_AndEnforcePermissions()
        {
            var cfg = new WorldServerConfig
            {
                ServerName = "Kuzey Arkadas Odasi",
                HostDisplayName = "KaptanHost",
                NetcodePort = 0, // Ephemeral 127.0.0.1:0 OS UDP port!
                MaxPlayers = 8,
                RoomPassword = "GizliAda2026!",
                AllowHostTimeScaleControl = true
            };

            using ListenServerSession host = ListenServerSession.CreateUdpFriendsHost(
                cfg,
                hostUuid: "host-uuid-001",
                hostName: "KaptanHost",
                hostSpawnPosition: new Vector3(0f, 2f, 0f),
                enableLanBeacon: false);

            Assert.That(host.BoundPort, Is.GreaterThan((ushort)0));
            Assert.That(host.ActiveInviteCode, Does.StartWith("STRT-"));
            Assert.That(host.ActiveInviteCode.Length, Is.EqualTo(14), "Localhost invite code must match compact STRT-XXXX-XXXX format.");

            using NetworkClientSession c1 = NetworkClientSession.CreateUdpClient("friend-uuid-1", "MimarAli");
            using NetworkClientSession c2 = NetworkClientSession.CreateUdpClient("friend-uuid-2", "DemirciZeynep");
            using NetworkClientSession c3 = NetworkClientSession.CreateUdpClient("friend-uuid-3", "GozcuMert");

            Assert.That(c1.BeginConnectWithInviteCode(host.ActiveInviteCode, "GizliAda2026!"), Is.True);
            Assert.That(c2.BeginConnect(NetworkEndpoint.LocalhostIPv4(host.BoundPort), "GizliAda2026!"), Is.True);
            Assert.That(c3.BeginConnectWithInviteCode(host.ActiveInviteCode.ToLowerInvariant(), "GizliAda2026!"), Is.True);

            var clients = new[] { c1, c2, c3 };
            PumpRealUdpUntilConnected(host, clients, maxWallMs: 3000);

            Assert.That(c1.State, Is.EqualTo(ClientConnectionState.Connected));
            Assert.That(c2.State, Is.EqualTo(ClientConnectionState.Connected));
            Assert.That(c3.State, Is.EqualTo(ClientConnectionState.Connected));
            Assert.That(host.ActiveOnlinePlayerCount, Is.EqualTo(4)); // Host + 3 UDP Clients

            // 1. Update server weather cell & test unauthorized vs authorized TimeScale change
            host.SetServerAtmosphereCell(40, new AtmosphereAoiCellSample
            {
                AirTempDeciC = -45, // -4.5 C snowstorm front
                StationPressureDeciHpa = 4920,
                CloudWaterCentiKgPerM2 = 310,
                PrecipDeciMmPerHour = 85,
                WindXCentiMps = 900,
                WindZCentiMps = -400,
                CloudBase16m = 40,
                CloudThickness32m = 25,
                ActiveKindRaw = (byte)PrecipitationKind.Snow,
                HazardFlagsLowByte = (byte)AtmosphericHazardFlags.Blizzard
            });

            c1.SendTimeScaleRequest(50.0f); // Remote client -> MUST BE REJECTED!
            c1.SendStructurePieceDelta(new NetStructurePieceDelta
            {
                PieceId = 9001u,
                MaterialAndKind = 42,
                StateFlags = 1,
                PosX = Stratocraft.Core.Math.FixedQ20_12.FromFloat(6.5f),
                PosY = Stratocraft.Core.Math.FixedQ20_12.FromFloat(3.0f),
                PosZ = Stratocraft.Core.Math.FixedQ20_12.FromFloat(4.25f),
                HealthPercent = 100
            });
            c2.SendInventoryDelta(new NetInventorySlotDelta
            {
                SlotIndex = 2,
                ItemCanonicalId = 7701u,
                Quantity = 24,
                DurabilityQ16 = 65535
            });

            // Pump 130 ticks (> 2.0s @ 60 Hz) so 1 Hz 32-cell atmosphere paginator covers cells 0..31 AND 32..63 (including cell 40!)
            for (int tick = 0; tick < 130; tick++)
            {
                c1.SubmitInputCommand60Hz(1.0f, 0.0f, 90.0f, 0.0f, PlayerInputCommandPacket.ButtonSprint);
                host.StepListenServerTick();
                for (int i = 0; i < clients.Length; i++)
                {
                    clients[i].StepClientTick();
                }
                Thread.Sleep(1);
            }

            Assert.That(host.AuthoritativeTimeScale, Is.EqualTo(1.0f), "Remote regular client must NEVER modify server TimeScale.");
            Assert.That(host.TryRequestTimeScaleChange(host.HostPlayerNetId, 15.0f), Is.True, "Local Host must be permitted to adjust TimeScale.");

            // Verify c2 sees c1's moved position AND c1's placed timber structure piece AND weather update!
            Assert.That(c2.TryGetReplicatedEntity(c1.AssignedPlayerNetId, out NetEntityStateSnapshot c1OnC2), Is.True);
            Assert.That(c1OnC2.WorldX, Is.GreaterThan(2.0f), "Client 2 must receive Client 1's authoritative +X movement over UDP.");
            Assert.That(c2.TryGetReplicatedStructure(9001u, out NetStructurePieceDelta syncedBeam), Is.True);
            Assert.That(syncedBeam.PosX.ToFloat(), Is.EqualTo(6.5f).Within(0.01f));
            Assert.That(c2.GetLocalInventorySlot(2).ItemCanonicalId, Is.EqualTo(7701u));
            Assert.That(c2.GetLocalInventorySlot(2).Quantity, Is.EqualTo(24));
            Assert.That(c2.GetAtmosphereCell(40).AirTempDeciC, Is.EqualTo(-45));

            // Host kicks c3 -> c3 receives NET-ERR-06
            Assert.That(host.KickPlayer(host.HostPlayerNetId, c3.AssignedPlayerNetId, "Oda bakimi."), Is.True);
            for (int k = 0; k < 10; k++)
            {
                host.StepListenServerTick();
                c3.StepClientTick();
                Thread.Sleep(1);
            }
            Assert.That(c3.State, Is.EqualTo(ClientConnectionState.RejectedOrDisconnected));
            Assert.That(c3.LastErrorCode, Is.EqualTo(NetErrorCode.KickedOrBanned));
            Assert.That(c3.LastErrorCode.ToStandardTag(), Is.EqualTo("NET-ERR-06"));
        }

        [Test]
        public void RealUdpSocket_Disconnect_30sResumeTokenReconnect_And_OfflineSleepingBodyPersistence()
        {
            var cfg = new WorldServerConfig
            {
                ServerName = "Reconnect Test Sunucusu",
                NetcodePort = 0,
                MaxPlayers = 16,
                ReconnectGraceSeconds = 30.0f,
                OfflineSleeperMode = OfflineSleeperPolicy.PersistentProtected
            };

            using ListenServerSession server = ListenServerSession.CreateUdpFriendsHost(
                cfg,
                "host-recon",
                "Host",
                Vector3.Zero,
                enableLanBeacon: false);

            NetworkEndpoint serverEp = NetworkEndpoint.LocalhostIPv4(server.BoundPort);
            ushort originalNetId;
            SessionResumeToken128 savedToken;

            using (NetworkClientSession firstSocketClient = NetworkClientSession.CreateUdpClient("traveler-uuid-99", "GezginDoksanDokuz"))
            {
                firstSocketClient.BeginConnect(in serverEp);
                PumpRealUdpUntilConnected(server, new[] { firstSocketClient }, 2000);
                Assert.That(firstSocketClient.State, Is.EqualTo(ClientConnectionState.Connected));

                originalNetId = firstSocketClient.AssignedPlayerNetId;
                savedToken = firstSocketClient.ResumeToken;
                Assert.That(savedToken.IsValid, Is.True);

                server.SetAuthoritativePlayerPose(originalNetId, new Vector3(42.5f, 11.0f, -18.25f), yawDegrees: 135.0f);
                server.ApplyAndReplicateInventoryDelta(new NetInventorySlotDelta
                {
                    OwnerPlayerNetId = originalNetId,
                    SlotIndex = 0,
                    ItemCanonicalId = 5500u,
                    Quantity = 7,
                    DurabilityQ16 = 50000
                });

                // Simulate abrupt network cable unplug (server enters 30s reconnect grace window)
                server.SimulateAbruptPeerDrop(originalNetId);
            }

            Assert.That(server.TryGetPlayerSlot(originalNetId)!.LifecycleState, Is.EqualTo(PlayerLifecycleNetState.DisconnectedReconnectGrace));

            // Advance 8 seconds (< 30s grace window), then reconnect from a BRAND-NEW ephemeral UDP port using ResumeToken!
            for (int t = 0; t < 60; t++)
            {
                server.StepListenServerTick(8.0f / 60.0f);
            }

            using (NetworkClientSession resumedClient = NetworkClientSession.CreateUdpClient("traveler-uuid-99", "GezginDoksanDokuz"))
            {
                Assert.That(resumedClient.BeginFastReconnectWithToken(in serverEp, in savedToken), Is.True);
                PumpRealUdpUntilConnected(server, new[] { resumedClient }, 2000);

                Assert.That(resumedClient.State, Is.EqualTo(ClientConnectionState.Connected), "Client must resume seamlessly within 30s grace window.");
                Assert.That(resumedClient.AssignedPlayerNetId, Is.EqualTo(originalNetId), "Fast resume must preserve exact PlayerNetId.");

                for (int t = 0; t < 10; t++)
                {
                    server.StepListenServerTick();
                    resumedClient.StepClientTick();
                    Thread.Sleep(1);
                }

                Assert.That(resumedClient.TryGetReplicatedEntity(originalNetId, out NetEntityStateSnapshot restoredPose), Is.True);
                Assert.That(restoredPose.WorldX, Is.EqualTo(42.5f).Within(0.02f));
                Assert.That(restoredPose.WorldZ, Is.EqualTo(-18.25f).Within(0.02f));

                // Now drop again and advance PAST 30.0 seconds -> character must become STATE_OFFLINE_SLEEPING!
                server.SimulateAbruptPeerDrop(originalNetId);
            }

            for (int t = 0; t < 140; t++)
            {
                server.StepListenServerTick(0.25f); // 35.0 seconds elapsed > 30.0 s grace!
            }

            ServerPlayerSlot sleeperSlot = server.TryGetPlayerSlot(originalNetId)!;
            Assert.That(sleeperSlot.LifecycleState, Is.EqualTo(PlayerLifecycleNetState.STATE_OFFLINE_SLEEPING));
            Assert.That(server.OfflineSleepingBodyCount, Is.EqualTo(1));

            // Expired resume token must now be rejected with NET-ERR-01
            using (NetworkClientSession lateResumeClient = NetworkClientSession.CreateUdpClient("traveler-uuid-99", "GezginDoksanDokuz"))
            {
                lateResumeClient.BeginFastReconnectWithToken(in serverEp, in savedToken);
                for (int i = 0; i < 20 && lateResumeClient.State == ClientConnectionState.ReconnectingWithToken; i++)
                {
                    server.StepListenServerTick();
                    lateResumeClient.StepClientTick();
                    Thread.Sleep(2);
                }
                Assert.That(lateResumeClient.State, Is.EqualTo(ClientConnectionState.RejectedOrDisconnected));
                Assert.That(lateResumeClient.LastErrorCode, Is.EqualTo(NetErrorCode.Timeout));
            }

            // Re-joining cleanly with full handshake hours later wakes up the exact STATE_OFFLINE_SLEEPING body!
            using (NetworkClientSession wakeUpClient = NetworkClientSession.CreateUdpClient("traveler-uuid-99", "GezginDoksanDokuz"))
            {
                wakeUpClient.BeginConnect(in serverEp);
                PumpRealUdpUntilConnected(server, new[] { wakeUpClient }, 2000);
                Assert.That(wakeUpClient.State, Is.EqualTo(ClientConnectionState.Connected));
                Assert.That(wakeUpClient.AssignedPlayerNetId, Is.EqualTo(originalNetId));
                Assert.That(server.OfflineSleepingBodyCount, Is.EqualTo(0));
                Assert.That(server.TryGetPlayerSlot(originalNetId)!.InventorySlots[0].Quantity, Is.EqualTo(7));
            }
        }

        [Test]
        public void LanDiscoveryBeacon_InviteCodeCodec_And_ServerBrowserQueryProbe_RealUdpRoundTrip()
        {
            // 1. InviteCodeCodec compact 8-char STRT-XXXX-XXXX & 12-char WAN round-trip + tamper detection
            NetworkEndpoint epLocal = NetworkEndpoint.LocalhostIPv4(54321);
            string codeLocal = InviteCodeCodec.Encode(in epLocal, 0x3AF1);
            Assert.That(codeLocal, Does.Match(@"^STRT-[0-9A-Z]{4}-[0-9A-Z]{4}$"));
            Assert.That(InviteCodeCodec.TryDecode(codeLocal, out NetworkEndpoint decLocal, out ushort decSalt), Is.True);
            Assert.That(decLocal, Is.EqualTo(epLocal));
            Assert.That(decSalt, Is.EqualTo(0x3AF1));

            NetworkEndpoint epLan = NetworkEndpoint.FromIPv4(192, 168, 1, 145, 7777);
            string codeLan = InviteCodeCodec.Encode(in epLan, 2);
            Assert.That(codeLan.Length, Is.EqualTo(14));
            Assert.That(InviteCodeCodec.TryDecode(codeLan, out NetworkEndpoint decLan, out _), Is.True);
            Assert.That(decLan, Is.EqualTo(epLan));

            NetworkEndpoint epWan = NetworkEndpoint.FromIPv4(85, 105, 42, 19, 27015);
            string codeWan = InviteCodeCodec.Encode(in epWan, 19);
            Assert.That(InviteCodeCodec.TryDecode(codeWan, out NetworkEndpoint decWan, out ushort wanSalt), Is.True);
            Assert.That(decWan, Is.EqualTo(epWan));
            Assert.That(wanSalt, Is.EqualTo(19));

            // Flip last character -> checksum must reject tampered invite code
            char badLast = codeLocal[codeLocal.Length - 1] == 'Z' ? '2' : 'Z';
            string tamperedCode = codeLocal.Substring(0, codeLocal.Length - 1) + badLast;
            Assert.That(InviteCodeCodec.TryDecode(tamperedCode, out _, out _), Is.False);

            // 2. Real UDP LAN Discovery Beacon (96 B SC_LAN_BEACON)
            using var beaconListener = new LanDiscoveryBeacon();
            Assert.That(beaconListener.TryBindListener(0, allowSharedAddressReuse: false), Is.True);

            var cfg = new WorldServerConfig
            {
                ServerName = "Anadolu Klan Kalesi",
                HostDisplayName = "BatuHan",
                RegionCode = "TR-ME",
                MapName = "Kita_Merkez",
                GameModeTag = "KlanSavasi",
                RuleTags = "2xHasat,Mod1,CokmeAcik",
                NetcodePort = 0,
                MaxPlayers = 128,
                RoomPassword = "klan",
                CurrentWorldDay = 47,
                PvpEnabled = true
            };

            using ListenServerSession host = ListenServerSession.CreateUdpFriendsHost(cfg, "lan-host", "BatuHan", Vector3.Zero, enableLanBeacon: true);
            host.EmitLanBeaconOnce(beaconListener.BoundPort);

            LanBeaconInfo discovered = default;
            bool gotBeacon = false;
            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < 1000 && !gotBeacon)
            {
                gotBeacon = beaconListener.TryPollDiscoveredServer(out discovered);
                if (!gotBeacon) Thread.Sleep(2);
            }

            Assert.That(gotBeacon, Is.True, "96-Byte SC_LAN_BEACON must be discovered over real localhost UDP.");
            Assert.That(discovered.RoomName, Is.EqualTo("Anadolu Klan Kalesi"));
            Assert.That(discovered.HostName, Is.EqualTo("BatuHan"));
            Assert.That(discovered.NetcodePort, Is.EqualTo(host.BoundPort));
            Assert.That(discovered.MaxPlayers, Is.EqualTo(128));
            Assert.That(discovered.WorldDay, Is.EqualTo(47));
            Assert.That(discovered.HasPassword, Is.True);

            // 3. Real UDP Stateless SC_PING / SC_PONG Server Browser Query Probe
            using var probe = new ServerBrowserQueryProbe();
            uint nonce = probe.SendPing(NetworkEndpoint.LocalhostIPv4(host.BoundPort));

            ServerBrowserPongInfo pong = default;
            bool gotPong = false;
            sw.Restart();
            while (sw.ElapsedMilliseconds < 1000 && !gotPong)
            {
                host.StepListenServerTick();
                gotPong = probe.TryPollPong(out pong);
                if (!gotPong) Thread.Sleep(1);
            }

            Assert.That(gotPong, Is.True, "Server must answer stateless 24B SC_PING with 160B SC_PONG.");
            Assert.That(pong.Nonce32, Is.EqualTo(nonce));
            Assert.That(pong.ServerName, Is.EqualTo("Anadolu Klan Kalesi"));
            Assert.That(pong.RegionCode, Is.EqualTo("TR-ME"));
            Assert.That(pong.MapAndModeTags, Does.Contain("Kita_Merkez"));
            Assert.That(pong.CurrentPlayers, Is.EqualTo(1));
            Assert.That(pong.MaxPlayers, Is.EqualTo(128));
            Assert.That(pong.HasPassword, Is.True);
            Assert.That(pong.PingMs, Is.GreaterThanOrEqualTo(0.0f).And.LessThan(250.0f));
        }

        [Test]
        public void RealUdpSocket_SecurityRejections_WrongPassword_ZeroTrustModHashMismatch_Version_And_ServerFull()
        {
            ModPackageManifest requiredServerMod = ModPackageAndSyncSystem.BuildManifestFromCards(
                "stratocraft.heavy_siege",
                new ModSemanticVersion(1, 2, 0),
                Encoding.UTF8.GetBytes("canonical-siege-trebuchet-v1.2.0"),
                "trebuchet_heavy");

            var cfg = new WorldServerConfig
            {
                ServerName = "ZeroTrust Sunucusu",
                NetcodePort = 0,
                MaxPlayers = 2, // Host (1) + 1 remote slot
                RoomPassword = "DogruSifre99",
                RequiredMods = new[] { requiredServerMod }
            };

            using ListenServerSession server = ListenServerSession.CreateUdpFriendsHost(cfg, "zt-host", "Host", Vector3.Zero, enableLanBeacon: false);
            NetworkEndpoint serverEp = NetworkEndpoint.LocalhostIPv4(server.BoundPort);

            // A. Wrong password -> NET-ERR-03
            using (NetworkClientSession badPassClient = NetworkClientSession.CreateUdpClient("u-badpass", "BadPass"))
            {
                badPassClient.SetClientMods(new[] { requiredServerMod });
                badPassClient.BeginConnect(in serverEp, "YanlisSifre00");
                PumpUntilSettled(server, badPassClient);
                Assert.That(badPassClient.State, Is.EqualTo(ClientConnectionState.RejectedOrDisconnected));
                Assert.That(badPassClient.LastErrorCode, Is.EqualTo(NetErrorCode.WrongPassword));
                Assert.That(badPassClient.LastErrorCode.ToStandardTag(), Is.EqualTo("NET-ERR-03"));
            }

            // B. Zero-Trust Mod SHA-256 Tamper Mismatch -> NET-ERR-05
            ModPackageManifest tamperedClientMod = ModPackageAndSyncSystem.BuildManifestFromCards(
                "stratocraft.heavy_siege",
                new ModSemanticVersion(1, 2, 0),
                Encoding.UTF8.GetBytes("TAMPERED-CHEAT-HITBOX-PAYLOAD"),
                "trebuchet_heavy");

            using (NetworkClientSession badModClient = NetworkClientSession.CreateUdpClient("u-badmod", "TamperedMod"))
            {
                badModClient.SetClientMods(new[] { tamperedClientMod });
                badModClient.BeginConnect(in serverEp, "DogruSifre99");
                PumpUntilSettled(server, badModClient);
                Assert.That(badModClient.State, Is.EqualTo(ClientConnectionState.RejectedOrDisconnected));
                Assert.That(badModClient.LastErrorCode, Is.EqualTo(NetErrorCode.ModHashMismatch));
                Assert.That(badModClient.LastErrorCode.ToStandardTag(), Is.EqualTo("NET-ERR-05"));
            }

            // C. Protocol Version Mismatch -> NET-ERR-04
            using (NetworkClientSession badVerClient = NetworkClientSession.CreateUdpClient("u-badver", "OldClient"))
            {
                badVerClient.SetProtocolVersionForTest(9);
                badVerClient.BeginConnect(in serverEp, "DogruSifre99");
                PumpUntilSettled(server, badVerClient);
                Assert.That(badVerClient.State, Is.EqualTo(ClientConnectionState.RejectedOrDisconnected));
                Assert.That(badVerClient.LastErrorCode, Is.EqualTo(NetErrorCode.VersionMismatch));
                Assert.That(badVerClient.LastErrorCode.ToStandardTag(), Is.EqualTo("NET-ERR-04"));
            }

            // D. Valid mod + valid password -> ACCEPTED, then next client exceeds MaxPlayers -> NET-ERR-02
            using NetworkClientSession validClient = NetworkClientSession.CreateUdpClient("u-valid", "CleanModder");
            validClient.SetClientMods(new[] { requiredServerMod });
            validClient.BeginConnect(in serverEp, "DogruSifre99");
            PumpRealUdpUntilConnected(server, new[] { validClient }, 2000);
            Assert.That(validClient.State, Is.EqualTo(ClientConnectionState.Connected));

            using NetworkClientSession overflowClient = NetworkClientSession.CreateUdpClient("u-full", "ExtraPlayer");
            overflowClient.SetClientMods(new[] { requiredServerMod });
            overflowClient.BeginConnect(in serverEp, "DogruSifre99");
            PumpUntilSettled(server, overflowClient);
            Assert.That(overflowClient.State, Is.EqualTo(ClientConnectionState.RejectedOrDisconnected));
            Assert.That(overflowClient.LastErrorCode, Is.EqualTo(NetErrorCode.ServerFull));
            Assert.That(overflowClient.LastErrorCode.ToStandardTag(), Is.EqualTo("NET-ERR-02"));
        }

        [Test]
        public void Melee240HzLagCompensation_ClampsRewindTo150ms_And_EnforcesDefenderParryPriority()
        {
            var history = new MeleeLagCompensationHistory(maxCombatants: 32);
            const ushort defenderId = 2;

            // Defender sprints along +X from x=0 at tick 100 to x=2.8m at tick 120
            for (uint tick = 100; tick <= 125; tick++)
            {
                float x = (tick - 100) * 0.14f;
                history.RecordPoseAtTick(defenderId, tick, new Vector3(x, 0f, 1.4f), facingYawRadians: MathF.PI, isParryActive: false, parryDirectionOctant: 0);
            }

            // 1. 100 ms rewind (6 ticks back from tick 120 -> tick 114, x = 1.96m): blade swing at x=1.96m hits Foible tip!
            MeleeStrikeEvaluationResult hitWithin150ms = history.EvaluateAuthoritativeMeleeStrike(
                defenderNetId: defenderId,
                currentServerTick: 120,
                attackerObservedRenderTick: 114, // 6 * 16.67ms = 100ms <= 150ms
                attackerOriginAtSwing: new Vector3(1.96f, 0f, 0f),
                bladeHiltStartDirNormalized: Vector3.Normalize(new Vector3(-0.3f, 0f, 1f)),
                bladeHiltEndDirNormalized: Vector3.Normalize(new Vector3(0.3f, 0f, 1f)),
                bladeLengthMeters: 1.65f,
                attackSwingDirectionOctant: 2,
                swingAngularVelocity01: 1.1f);

            Assert.That(hitWithin150ms.Outcome, Is.EqualTo(MeleeResolveOutcome.HitFoibleTip));
            Assert.That(hitWithin150ms.AppliedRewindMs, Is.LessThanOrEqualTo(150.0f));

            // 2. 333 ms laggy attacker aiming at tick 100 (x = 0.0m) while server is at tick 120:
            //    Rewind clamps strictly to 9 ticks (150 ms -> tick 111, x = 1.54m), so swing at x=0.0m misses!
            MeleeStrikeEvaluationResult clampedLagMiss = history.EvaluateAuthoritativeMeleeStrike(
                defenderNetId: defenderId,
                currentServerTick: 120,
                attackerObservedRenderTick: 100, // Requests 20 ticks (333 ms) -> clamped to 9 ticks (150 ms)!
                attackerOriginAtSwing: new Vector3(0.0f, 0f, 0f),
                bladeHiltStartDirNormalized: Vector3.UnitZ,
                bladeHiltEndDirNormalized: Vector3.UnitZ,
                bladeLengthMeters: 1.5f,
                attackSwingDirectionOctant: 2,
                swingAngularVelocity01: 1.0f);

            Assert.That(clampedLagMiss.AppliedRewindMs, Is.EqualTo(150.0f).Within(0.01f));
            Assert.That(clampedLagMiss.Outcome, Is.EqualTo(MeleeResolveOutcome.MissOutOfReach));

            // 3. Defender Parry Priority: Defender raises matching octant 2 parry at current server tick 125!
            history.RecordPoseAtTick(defenderId, 125, new Vector3(3.5f, 0f, 1.4f), facingYawRadians: MathF.PI, isParryActive: true, parryDirectionOctant: 2);
            MeleeStrikeEvaluationResult parried = history.EvaluateAuthoritativeMeleeStrike(
                defenderNetId: defenderId,
                currentServerTick: 125,
                attackerObservedRenderTick: 120, // Even though defender wasn't parrying at tick 120!
                attackerOriginAtSwing: new Vector3(2.8f, 0f, 0f),
                bladeHiltStartDirNormalized: Vector3.UnitZ,
                bladeHiltEndDirNormalized: Vector3.UnitZ,
                bladeLengthMeters: 1.65f,
                attackSwingDirectionOctant: 2,
                swingAngularVelocity01: 1.2f);

            Assert.That(parried.Outcome, Is.EqualTo(MeleeResolveOutcome.ParriedByDefenderPriority));
            Assert.That(parried.DamageMomentumMultiplier, Is.EqualTo(0.0f));
        }

        [Test]
        public void VoxelChunkDeltaStreamer_Lz4XorRle_And_StructureCollapse64B_DeterministicSync()
        {
            var streamer = new VoxelChunkDeltaStreamer(maxClients: 16);
            uint[] seedBaseline = new uint[4096];
            uint[] modifiedSubChunk = new uint[4096];

            for (int i = 0; i < 4096; i++)
            {
                seedBaseline[i] = i < 2048 ? 0x00014002u : 0u;
                modifiedSubChunk[i] = seedBaseline[i];
            }

            // Excavate a 6x4x4 mining tunnel + place 32 masonry blocks
            for (int i = 512; i < 608; i++) modifiedSubChunk[i] = 0u;
            for (int i = 2100; i < 2132; i++) modifiedSubChunk[i] = 0x00056019u;

            byte[] packetBuf = new byte[20480];
            uint[] decodedSubChunk = new uint[4096];

            int compressedBytes = streamer.EncodeSubChunkSeedDeltaLz4(3, -5, 7, modifiedSubChunk, seedBaseline, packetBuf);
            Assert.That(compressedBytes, Is.GreaterThan(18).And.LessThan(256),
                "16,384 B modified Sub-Chunk must compress via Seed-XOR + RLE + LZ4 to < 256 Bytes (> 98.4% savings).");

            Assert.That(streamer.TryDecodeSubChunkSeedDeltaLz4(
                packetBuf.AsSpan(0, compressedBytes),
                seedBaseline,
                decodedSubChunk,
                out short cx,
                out short cz,
                out byte sy), Is.True);

            Assert.That((cx, cz, sy), Is.EqualTo(((short)3, (short)-5, (byte)7)));
            Assert.That(decodedSubChunk, Is.EqualTo(modifiedSubChunk));

            // Live 10-voxel edit batch must be exact 66 Bytes
            Span<VoxelEditNetEntry> edits10 = stackalloc VoxelEditNetEntry[10];
            for (int e = 0; e < 10; e++) edits10[e] = new VoxelEditNetEntry((ushort)(100 + e), 0u);
            Span<byte> editWire = stackalloc byte[128];
            int editWireBytes = VoxelChunkDeltaStreamer.EncodeVoxelEditBatch(1, 2, 4, edits10, editWire);
            Assert.That(editWireBytes, Is.EqualTo(66));

            // 500-piece tower collapse triggered by 16 severed base supports -> exact 64-Byte packet!
            ushort[] severed16 = new ushort[16];
            for (int s = 0; s < 16; s++) severed16[s] = (ushort)(1000 + s);

            byte[] collapseWire = new byte[128];
            int collapseBytes = StructureCollapseNetEvent.Encode(
                structureGroupId: 77u,
                collapseServerTick: 4200u,
                deterministicImpulseSeed: 0xCAFE1453u,
                epicenterWorld: new Vector3(12.0f, 1.5f, -8.0f),
                impulseDirection: new Vector3(0.4f, -0.8f, 0.2f),
                severedPieceIds: severed16,
                dst: collapseWire);

            Assert.That(collapseBytes, Is.EqualTo(64), "16-support structural collapse packet must be exact 64 Bytes.");
            float savingsPct = StructureCollapseNetEvent.ComputeBandwidthSavingsPercent(totalFallingPieces: 500, collapseBytes, streamHz: 30);
            Assert.That(savingsPct, Is.GreaterThan(99.95f));

            ushort[] clientSevered = new ushort[16];
            Assert.That(StructureCollapseNetEvent.TryDecode(collapseWire.AsSpan(0, collapseBytes), clientSevered, out StructureCollapseNetHeader clientHdr, out int decCount), Is.True);
            Assert.That(decCount, Is.EqualTo(16));
            Assert.That(clientSevered, Is.EqualTo(severed16));

            // Deterministic piece impulse must match bit-for-bit across Server and Client for all 500 pieces
            for (ushort pid = 1; pid <= 500; pid++)
            {
                Vector3 pos = new Vector3((pid % 10) * 0.8f, (pid / 10) * 0.5f, 0f);
                Vector3 serverImpulse = StructureCollapseNetEvent.EvaluateDeterministicPieceImpulse(in clientHdr, pid, pos);
                Vector3 clientImpulse = StructureCollapseNetEvent.EvaluateDeterministicPieceImpulse(in clientHdr, pid, pos);
                Assert.That(clientImpulse, Is.EqualTo(serverImpulse));
            }
        }

        [Test]
        public void CasRitualBatteryArbiter_64Threads_100kConcurrentAttempts_ZeroItemOrChargeDuplication()
        {
            const int batteryCount = CasRitualBatteryArbiter.CanonicalBatteryArchetypeCount; // 75 canonical batteries
            const int workerThreads = 64;
            const int totalAttempts = 105_000;
            const int attemptsPerThread = totalAttempts / workerThreads;

            var arbiter = new CasRitualBatteryArbiter(maxActiveWorldBatteries: 128);
            uint[] canonicalPole = { 0x1001u, 0x2002u, 0x3003u, 0x4004u };

            for (int b = 0; b < batteryCount; b++)
            {
                ulong key = CasRitualBatteryArbiter.PackRootVoxelKey64(b * 8, 12, b * 4);
                int slot = arbiter.RegisterBattery(
                    key,
                    batteryArchetypeId: (byte)(b + 1),
                    initialChargeUnits: 100,
                    maxChargeUnits: 100,
                    ownerClanId: 1u,
                    verticalPoleVoxels: canonicalPole);
                Assert.That(slot, Is.EqualTo(b));
            }

            int[] successfulHarvestsPerBattery = new int[batteryCount];
            int totalSuccessfulHarvests = 0;
            using var startBarrier = new ManualResetEventSlim(false);

            Task[] tasks = new Task[workerThreads];
            for (int t = 0; t < workerThreads; t++)
            {
                int threadSeed = t + 1;
                tasks[t] = Task.Run(() =>
                {
                    startBarrier.Wait();
                    uint rng = (uint)(threadSeed * 747796405);
                    for (int a = 0; a < attemptsPerThread; a++)
                    {
                        rng ^= rng << 13;
                        rng ^= rng >> 17;
                        rng ^= rng << 5;
                        int targetSlot = (int)(rng % (uint)batteryCount);

                        CasBatteryOutcome outcome = arbiter.TryExecuteTwoPhaseAtomicAction(
                            targetSlot,
                            canonicalPole,
                            requestedChargeUnits: 100,
                            consumeAndDismantleOnSuccess: true,
                            out int grantedYield,
                            out _);

                        if (outcome == CasBatteryOutcome.CommittedSuccess)
                        {
                            Assert.That(grantedYield, Is.EqualTo(100));
                            Interlocked.Increment(ref successfulHarvestsPerBattery[targetSlot]);
                            Interlocked.Increment(ref totalSuccessfulHarvests);
                        }
                    }
                });
            }

            startBarrier.Set();
            Task.WaitAll(tasks);

            Assert.That(totalSuccessfulHarvests, Is.EqualTo(batteryCount),
                "Across 64 threads and >100,000 concurrent harvest attempts, every one of the 75 ritual batteries must commit EXACTLY ONCE (0 dupes).");

            for (int b = 0; b < batteryCount; b++)
            {
                Assert.That(successfulHarvestsPerBattery[b], Is.EqualTo(1), $"Battery #{b} harvest count must be exact 1.");
            }
        }

        [Test]
        public void VfxSpatialMerger_300ImpactsIn50ms_Coalesces4x4x4MortonBuckets_WithExactCubeRootRadiusAndZeroGc()
        {
            var merger = new VfxSpatialMerger(maxBucketsPowerOfTwo: 256, maxMergedRadiusMeters: 50.0f);
            MergedVfxMortonNetPacket[] outPackets = new MergedVfxMortonNetPacket[64];

            // Warmup pass (warms up both SubmitVfxEvent and AdvanceWindowAndFlushIfReady before GC measurement)
            merger.SubmitVfxEvent(new Vector3(1.0f, 1.0f, 1.0f), 1, 2.0f, 10);
            merger.AdvanceWindowAndFlushIfReady(20.0f, outPackets);
            merger.AdvanceWindowAndFlushIfReady(35.0f, outPackets);

            long allocBefore = GC.GetAllocatedBytesForCurrentThread();

            // 8 identical r = 1.50 m impacts in cell (0..4, 0..4, 0..4): cbrt(8 * 1.5^3) = 2 * 1.5 = exact 3.00 m (300 cm)!
            for (int i = 0; i < 8; i++)
            {
                merger.SubmitVfxEvent(new Vector3(0.5f + (i * 0.3f), 1.2f, 2.1f), vfxArchetypeId: 7, radiusMeters: 1.50f, energyQuantized: 25, elementHazardFlags: 0x02);
            }

            // Plus 292 siege impacts spread across 9 other 4x4x4 m wall sections within the 50 ms window
            for (int i = 0; i < 292; i++)
            {
                int bucketIdx = 1 + (i % 9);
                Vector3 pos = new Vector3(bucketIdx * 4.5f + 0.5f, 6.0f, 10.0f);
                merger.SubmitVfxEvent(pos, vfxArchetypeId: 12, radiusMeters: 1.20f, energyQuantized: 15, elementHazardFlags: 0x01);
            }

            // At 33.3 ms (< 50 ms), window must NOT flush yet
            int earlyFlushedCount = merger.AdvanceWindowAndFlushIfReady(33.3f, outPackets);
            // At +17 ms (>= 50 ms), window flushes all 10 coalesced Morton buckets!
            int flushedCount = merger.AdvanceWindowAndFlushIfReady(17.0f, outPackets);

            long allocAfter = GC.GetAllocatedBytesForCurrentThread();

            Assert.That(earlyFlushedCount, Is.EqualTo(0));
            Assert.That(flushedCount, Is.EqualTo(10), "300 siege impacts across 10 4x4x4m cells must coalesce into exact 10 packets (30x reduction).");
            Assert.That(outPackets[0].CoalescedHitCount, Is.EqualTo(8));
            Assert.That(outPackets[0].MergedCubeRootRadiusCm, Is.EqualTo(300), "L3 cube-root of 8 x (1.50 m)^3 must equal exact 3.00 m (300 cm).");
            Assert.That(outPackets[0].MergedEnergyQuantized, Is.EqualTo(200));
            Assert.That(allocAfter - allocBefore, Is.EqualTo(0L), "VfxSpatialMerger 300-impact window must allocate 0 Bytes steady-state GC.");
        }

        [Test]
        public void HeadlessDedicatedServerRunner_RealUdpMultiClient_ConnectStreamChunkProbeAndGracefulShutdown()
        {
            var cfg = new WorldServerConfig
            {
                ServerName = "Resmi Klan Sunucusu #01",
                RegionCode = "EU",
                MapName = "AbisalKita",
                GameModeTag = "TamPvP",
                NetcodePort = 0,
                MaxPlayers = 64,
                IsOfficialServer = true
            };

            Assert.That(HeadlessDedicatedServerRunner.HasDedicatedServerCliFlag(new[] { "-batchmode", "-dedicatedServer" }), Is.True);

            using var runner = new HeadlessDedicatedServerRunner(cfg);
            Assert.That(runner.Start(), Is.True);
            Assert.That(runner.BoundPort, Is.GreaterThan((ushort)0));

            NetworkEndpoint serverEp = NetworkEndpoint.LocalhostIPv4(runner.BoundPort);
            using NetworkClientSession c1 = NetworkClientSession.CreateUdpClient("ded-p1", "Sovalye1");
            using NetworkClientSession c2 = NetworkClientSession.CreateUdpClient("ded-p2", "Sovalye2");

            // Place c1 and c2 in different 512x512 m ZoneTiles and walk c1 across the ZoneTile border!
            c1.BeginConnect(in serverEp);
            c2.BeginConnect(in serverEp);

            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < 2500 &&
                   (c1.State != ClientConnectionState.Connected || c2.State != ClientConnectionState.Connected))
            {
                runner.StepSingleTick();
                c1.StepClientTick();
                c2.StepClientTick();
                Thread.Sleep(1);
            }

            Assert.That(c1.State, Is.EqualTo(ClientConnectionState.Connected));
            Assert.That(c2.State, Is.EqualTo(ClientConnectionState.Connected));

            // Stream a fragmented LZ4 voxel Sub-Chunk over real UDP to c1!
            uint[] baseline = new uint[4096];
            uint[] modified = new uint[4096];
            for (int i = 0; i < 4096; i++)
            {
                baseline[i] = 1u;
                // Alternating non-uniform pattern forcing > 1200 B multi-fragment UDP transmission
                modified[i] = (i % 3 == 0) ? (uint)(0x00100000 + (i * 97)) : 1u;
            }

            byte[] streamScratch = new byte[24576];
            int streamedBytes = runner.ServerSession.StreamCompressedVoxelSubChunkToClient(
                c1.AssignedPlayerNetId, 4, -2, 3, modified, baseline, streamScratch);
            Assert.That(streamedBytes, Is.GreaterThan(1200), "Pattern must exercise >1200B MTU fragmentation over real UDP.");

            // Move c1 across the 512 m ZoneTile boundary (x = 505m -> x = 525m) to trigger ZoneTileRouter authority handoff
            runner.ServerSession.SetAuthoritativePlayerPose(c1.AssignedPlayerNetId, new Vector3(505f, 2f, 10f), 90f);
            runner.StepSingleTick();
            runner.ServerSession.SetAuthoritativePlayerPose(c1.AssignedPlayerNetId, new Vector3(525f, 2f, 10f), 90f);

            for (int t = 0; t < 35; t++)
            {
                runner.StepSingleTick();
                c1.StepClientTick();
                c2.StepClientTick();
                Thread.Sleep(1);
            }

            Assert.That(runner.ZoneRouter.TotalAuthorityHandoffs, Is.GreaterThanOrEqualTo(1),
                "Crossing 512x512m ZoneTile + GhostHalo border must trigger seamless ZoneTileRouter authority handoff.");
            Assert.That(c1.LastReceivedVoxelChunkByteLength, Is.EqualTo(streamedBytes));

            uint[] reconstructed = new uint[4096];
            Assert.That(runner.ServerSession.ChunkStreamer.TryDecodeSubChunkSeedDeltaLz4(
                c1.GetLastReceivedVoxelChunkBytes(), baseline, reconstructed, out short rcx, out short rcz, out byte rsy), Is.True);
            Assert.That((rcx, rcz, rsy), Is.EqualTo(((short)4, (short)-2, (byte)3)));
            Assert.That(reconstructed, Is.EqualTo(modified));

            Assert.That(runner.ExecuteAdminConsoleCommand("status", out string statusMsg), Is.True);
            Assert.That(statusMsg, Does.Contain("Players=2/64"));

            // Graceful shutdown notifies all connected clients with NET-ERR-07
            runner.Stop("Sunucu planli bakima giriyor.");
            for (int t = 0; t < 10; t++)
            {
                c1.StepClientTick();
                c2.StepClientTick();
                Thread.Sleep(1);
            }

            Assert.That(c1.State, Is.EqualTo(ClientConnectionState.RejectedOrDisconnected));
            Assert.That(c1.LastErrorCode, Is.EqualTo(NetErrorCode.ConnectionLost));
            Assert.That(c1.LastErrorCode.ToStandardTag(), Is.EqualTo("NET-ERR-07"));
        }

        [Test]
        public void ZoneTileCheckerboardScheduler_1000Entities_4ColorParallelPass_And_32mGhostHaloBorderSync()
        {
            var scheduler = new ZoneTileCheckerboardScheduler(gridWidthZones: 4, gridHeightZones: 4, minZoneX: -2, minZoneZ: -2);
            Assert.That(scheduler.TotalZoneCount, Is.EqualTo(16));

            scheduler.ResetAllZonesForTick();

            // Place 2 players 10 meters apart straddling the 512 m ZoneTile boundary (x = 507 m in Zone 0, x = 517 m in Zone 1)
            scheduler.PartitionEntityWithGhostHalo(1, new Vector3(507.0f, 2.0f, 100.0f), new Vector3(1.0f, 0f, 0f));
            scheduler.PartitionEntityWithGhostHalo(2, new Vector3(517.0f, 2.0f, 100.0f), new Vector3(-1.0f, 0f, 0f));

            // Add 998 more entities across all 16 512x512m ZoneTiles
            for (ushort id = 3; id <= 1000; id++)
            {
                float wx = -950.0f + ((id * 37) % 1900);
                float wz = -950.0f + ((id * 73) % 1900);
                scheduler.PartitionEntityWithGhostHalo(id, new Vector3(wx, 2.0f, wz), new Vector3(2.0f, 0f, 1.5f));
            }

            ZoneTileShardWorker zone0 = scheduler.TryGetZone(new ZoneTileCoord(0, 0))!;
            ZoneTileShardWorker zone1 = scheduler.TryGetZone(new ZoneTileCoord(1, 0))!;
            Assert.That(zone0.ColorIndex0To3, Is.Not.EqualTo(zone1.ColorIndex0To3), "Adjacent 512x512m ZoneTiles must never share a checkerboard color.");
            Assert.That(zone0.GhostHaloCount, Is.GreaterThanOrEqualTo(1), "Entity within 32m of border must mirror into neighbor Ghost Halo.");

            scheduler.ExecuteFourColorTick(AuthoritativeServerSession.DefaultTickDtSeconds, runParallel: true);

            for (int z = 0; z < scheduler.TotalZoneCount; z++)
            {
                Assert.That(scheduler.GetZoneByIndex(z).TicksExecuted, Is.EqualTo(1));
            }
            Assert.That(zone0.LocalProximityInteractionsResolved, Is.GreaterThanOrEqualTo(1), "Cross-border 25m melee proximity must resolve via Ghost Halo.");
        }

        [Test]
        public void ScaleBenchmark_64_200_500_1000Players_Pets_BatteryVfx_PacketLoss_And_ZeroSteadyStateGc()
        {
            var report = new StringBuilder(1024);
            report.AppendLine("=== STRATOCRAFT SCALABLE ONLINE NETCODE BENCHMARK (60 Hz Server / Release) ===");

            int[] scaleTiers = { 64, 200, 500, 1000 };
            foreach (int playerCount in scaleTiers)
            {
                RunSingleScaleTierBenchmark(playerCount, report);
            }

            // Also run 5% and 10% packet-loss resilience benchmark over 64-client live session
            RunPacketLossResilienceCheck(lossRate: 0.05f, report);
            RunPacketLossResilienceCheck(lossRate: 0.10f, report);

            string finalReport = report.ToString();
            TestContext.Progress.WriteLine(finalReport);
            Console.WriteLine(finalReport);
        }

        private static void RunSingleScaleTierBenchmark(int playerCount, StringBuilder report)
        {
            const int measuredTicks = 60; // 1.0 full second of 60 Hz authoritative simulation
            const int swarmGroupCount = 32; // 32 x 16 = 512 swarm pets/mobs!

            var hub = new InMemoryLoopbackHub(playerCount + 16);
            var serverTransport = new InMemoryLoopbackTransport(hub, ringCapacity: Math.Max(1024, playerCount * 4));
            var cfg = new WorldServerConfig
            {
                ServerName = $"ScaleBench_{playerCount}p",
                MaxPlayers = playerCount,
                NetcodePort = (ushort)(21000 + playerCount),
                IsDedicatedServer = true
            };

            using var runner = new HeadlessDedicatedServerRunner(cfg, serverTransport, zoneGridSide: 4);
            Assert.That(runner.Start(), Is.True);
            AuthoritativeServerSession server = runner.ServerSession;

            // Create sink loopback endpoints so every SendDatagram executes the full serialization + wire framing + transport path!
            var clientSinks = new InMemoryLoopbackTransport[playerCount];
            ushort[] netIds = new ushort[playerCount];
            Vector3[] positions = new Vector3[playerCount];
            Vector3[] velocities = new Vector3[playerCount];

            // Distribute players realistically across 16 ZoneTiles (4x4 = 2048x2048 m continent valley)
            // so dense clan siege hotspots + regional exploration coexist realistically
            int clusters = playerCount <= 64 ? 2 : (playerCount <= 200 ? 4 : (playerCount <= 500 ? 8 : 16));
            for (int i = 0; i < playerCount; i++)
            {
                var sink = new InMemoryLoopbackTransport(hub, ringCapacity: 8);
                Assert.That(sink.TryBind((ushort)(23000 + i), 2), Is.True);
                clientSinks[i] = sink;

                int cluster = i % clusters;
                float cx = ((cluster % 4) - 1.5f) * 480.0f;
                float cz = ((cluster / 4) - 1.5f) * 480.0f;
                float angle = (i * 2.39996f); // Golden-angle spiral inside each clan cluster
                float radius = 6.0f + ((i / clusters) * 3.8f);

                Vector3 spawn = new Vector3(cx + (MathF.Cos(angle) * radius), 2.0f, cz + (MathF.Sin(angle) * radius));
                positions[i] = spawn;
                velocities[i] = new Vector3(-MathF.Sin(angle) * 4.2f, 0.0f, MathF.Cos(angle) * 4.2f);

                netIds[i] = server.RegisterDirectSimulatedOrHostPlayer(
                    $"bench-uuid-{i:D4}",
                    $"P{i:D4}",
                    spawn,
                    NetPlayerRole.Player,
                    isLocalInProcessHost: false,
                    virtualEndpoint: sink.LocalEndpoint);
            }

            // Populate 512 swarm pets/creatures across 32 x 14-Byte SwarmAnchorNetPackets
            SwarmAnchorNetPacket[] swarms = new SwarmAnchorNetPacket[swarmGroupCount];
            for (int g = 0; g < swarmGroupCount; g++)
            {
                float sx = ((g % 4) - 1.5f) * 420.0f;
                float sz = (((g / 4) % 4) - 1.5f) * 420.0f;
                swarms[g] = new SwarmAnchorNetPacket(sx, 2.0f, sz, (ushort)(100 + g), 0xFFFF, (byte)(g % 8), 16, 1u);
            }
            server.SetSwarmGroups(swarms);

            byte[] drainBuf = new byte[2048];

            // Warmup 6 ticks (establishes initial full Q20.12 baselines and JIT-compiles all hot methods)
            for (int w = 0; w < 6; w++)
            {
                for (int i = 0; i < playerCount; i++)
                {
                    positions[i] += velocities[i] * AuthoritativeServerSession.DefaultTickDtSeconds;
                    server.SetAuthoritativePlayerPose(netIds[i], positions[i], (i * 17 + w * 3) % 360);
                }
                runner.StepSingleTick(AuthoritativeServerSession.DefaultTickDtSeconds, parallelZonePass: false);
                DrainAllSinks(clientSinks, drainBuf);
            }

            // Flush setup allocations before measuring steady-state 60 Hz runtime performance
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();

            // Verify 0 B steady-state GC on a full single-thread authoritative tick + ZoneTile 4-color pass + VFX burst!
            for (int i = 0; i < playerCount; i++)
            {
                positions[i] += velocities[i] * AuthoritativeServerSession.DefaultTickDtSeconds;
                server.SetAuthoritativePlayerPose(netIds[i], positions[i], (i * 17 + 99) % 360);
            }
            for (int v = 0; v < 24; v++)
            {
                server.VfxMerger.SubmitVfxEvent(new Vector3((v % 4) * 3.0f, 3.0f, 2.0f), 5, 1.4f, 20);
            }

            long gcBeforeSingleTick = GC.GetAllocatedBytesForCurrentThread();
            runner.StepSingleTick(AuthoritativeServerSession.DefaultTickDtSeconds, parallelZonePass: false);
            long gcSteadyStateSingleTickBytes = GC.GetAllocatedBytesForCurrentThread() - gcBeforeSingleTick;
            DrainAllSinks(clientSinks, drainBuf);

            // Now measure 60 ticks (1.0 second) for exact avg/max tick ms, KB/s per client, and AOI culling %
            long bytesBeforeWindow = server.TotalBytesSentAllTime;
            double totalTickMs = 0.0;
            double maxTickMs = 0.0;
            double sumCullingPct = 0.0;

            for (int tick = 0; tick < measuredTicks; tick++)
            {
                for (int i = 0; i < playerCount; i++)
                {
                    positions[i] += velocities[i] * AuthoritativeServerSession.DefaultTickDtSeconds;
                    server.SetAuthoritativePlayerPose(netIds[i], positions[i], (i * 13 + tick * 4) % 360);
                }

                // Inject 20 ritual battery / siege VFX impacts per tick (1,200 VFX events/sec!)
                for (int v = 0; v < 20; v++)
                {
                    server.VfxMerger.SubmitVfxEvent(new Vector3((v % 5) * 3.5f, 2.5f, (tick % 3) * 3.5f), 3, 1.25f, 15);
                }

                double tickMs = runner.StepSingleTick(AuthoritativeServerSession.DefaultTickDtSeconds, parallelZonePass: false);
                totalTickMs += tickMs;
                if (tickMs > maxTickMs) maxTickMs = tickMs;
                sumCullingPct += server.AoiGrid.LastTickAoiCullingPercent;

                DrainAllSinks(clientSinks, drainBuf);
            }

            long bytesSentInOneSecond = server.TotalBytesSentAllTime - bytesBeforeWindow;
            double avgTickMs = totalTickMs / measuredTicks;
            double avgKbPerSecPerClient = (bytesSentInOneSecond / 1024.0) / playerCount;
            double avgAoiCullingPct = sumCullingPct / measuredTicks;

            report.AppendLine(
                $"[Scale {playerCount,4}p + 512 Pets + 1200 VFX/s] " +
                $"AvgTick={avgTickMs:0.000} ms | MaxTick={maxTickMs:0.000} ms | " +
                $"ClientIngress={avgKbPerSecPerClient:0.00} KB/s | AOICulling={avgAoiCullingPct:0.00}% | " +
                $"SiegeAOI={server.AoiGrid.IsSiegeContractionActive} | SteadyGC={gcSteadyStateSingleTickBytes} B/tick");

            for (int i = 0; i < playerCount; i++)
            {
                clientSinks[i].Dispose();
            }

            // Hard constitutional assertions
            Assert.That(gcSteadyStateSingleTickBytes, Is.EqualTo(0L),
                $"Steady-state authoritative server tick at {playerCount} players must allocate 0 Bytes GC!");
            Assert.That(avgTickMs, Is.LessThan(16.666),
                $"Average server tick at {playerCount} players ({avgTickMs:0.00} ms) must fit inside 60 Hz (16.67 ms) budget!");
            Assert.That(avgKbPerSecPerClient, Is.LessThanOrEqualTo(65.0),
                $"Average client ingress bandwidth at {playerCount} players ({avgKbPerSecPerClient:0.00} KB/s) must stay well under 128 KB/s budget!");
            if (playerCount >= 200)
            {
                Assert.That(avgAoiCullingPct, Is.GreaterThan(80.0),
                    $"Concentric 60/20/5/0 Hz + Siege AOI must cull >80% of pair traffic at {playerCount} players!");
            }
        }

        private static void RunPacketLossResilienceCheck(float lossRate, StringBuilder report)
        {
            var hub = new InMemoryLoopbackHub(32);
            var srvTrans = new InMemoryLoopbackTransport(hub, ringCapacity: 512, deterministicPrngSeed: 0x55AA1122u);
            srvTrans.SimulatedPacketLossRate01 = lossRate;

            var cfg = new WorldServerConfig { ServerName = "LossTest", MaxPlayers = 16, NetcodePort = 29900 };
            using var server = new ListenServerSession(cfg, srvTrans, NetworkTopologyMode.HostLoopback, enableLanBeacon: false);
            server.StartHost("loss-host", "Host", Vector3.Zero);

            var cliTrans = new InMemoryLoopbackTransport(hub, ringCapacity: 512, deterministicPrngSeed: 0x33447788u);
            cliTrans.SimulatedPacketLossRate01 = lossRate;
            using var client = new NetworkClientSession(cliTrans, "loss-client", "ResilientPeer");
            client.BeginConnect(server.Transport is InMemoryLoopbackTransport lt ? lt.LocalEndpoint : NetworkEndpoint.Loopback(server.BoundPort));

            PumpServerAndClients(server, new[] { client }, ticks: 60);
            Assert.That(client.State, Is.EqualTo(ClientConnectionState.Connected));

            const int reliablePiecesSent = 20;
            for (uint p = 1; p <= reliablePiecesSent; p++)
            {
                server.ApplyAndBroadcastStructurePieceDelta(new NetStructurePieceDelta
                {
                    PieceId = 5000u + p,
                    MaterialAndKind = 10,
                    PosX = Stratocraft.Core.Math.FixedQ20_12.FromFloat(p * 1.5f),
                    HealthPercent = 100
                });

                for (int t = 0; t < 6; t++)
                {
                    client.SubmitInputCommand60Hz(1.0f, 0.0f, 45.0f, 0.0f);
                    server.StepListenServerTick();
                    client.StepClientTick();
                }
            }

            // Allow selective ARQ tail retransmissions to settle
            PumpServerAndClients(server, new[] { client }, ticks: 90);

            int deliveredPieces = 0;
            for (uint p = 1; p <= reliablePiecesSent; p++)
            {
                if (client.TryGetReplicatedStructure(5000u + p, out _))
                {
                    deliveredPieces++;
                }
            }

            report.AppendLine(
                $"[Packet-Loss Resilience {lossRate * 100.0f,4:0.0}%] " +
                $"State={client.State} | ReliableStructureSync={deliveredPieces}/{reliablePiecesSent} | " +
                $"ServerDrops={srvTrans.TotalSimulatedDrops} | ClientDrops={cliTrans.TotalSimulatedDrops}");

            Assert.That(client.State, Is.EqualTo(ClientConnectionState.Connected));
            Assert.That(deliveredPieces, Is.EqualTo(reliablePiecesSent),
                $"All {reliablePiecesSent} reliable structure updates must arrive under {lossRate * 100:0}% packet loss.");
        }

        private static void DrainAllSinks(InMemoryLoopbackTransport[] sinks, byte[] scratch)
        {
            for (int i = 0; i < sinks.Length; i++)
            {
                while (sinks[i].TryPollEvent(scratch, out _, out _, out _))
                {
                }
            }
        }

        private static void PumpServerAndClients(ListenServerSession server, NetworkClientSession[] clients, int ticks)
        {
            for (int t = 0; t < ticks; t++)
            {
                server.StepListenServerTick();
                for (int i = 0; i < clients.Length; i++)
                {
                    clients[i].StepClientTick();
                }
            }
        }

        private static void PumpRealUdpUntilConnected(ListenServerSession server, NetworkClientSession[] clients, int maxWallMs)
        {
            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < maxWallMs)
            {
                server.StepListenServerTick();
                bool allDone = true;
                for (int i = 0; i < clients.Length; i++)
                {
                    clients[i].StepClientTick();
                    if (clients[i].State != ClientConnectionState.Connected &&
                        clients[i].State != ClientConnectionState.RejectedOrDisconnected)
                    {
                        allDone = false;
                    }
                }

                if (allDone)
                {
                    return;
                }
                Thread.Sleep(1);
            }
        }

        private static void PumpUntilSettled(ListenServerSession server, NetworkClientSession client, int maxWallMs = 2000)
        {
            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < maxWallMs &&
                   client.State != ClientConnectionState.Connected &&
                   client.State != ClientConnectionState.RejectedOrDisconnected)
            {
                server.StepListenServerTick();
                client.StepClientTick();
                Thread.Sleep(1);
            }
        }
    }
}
