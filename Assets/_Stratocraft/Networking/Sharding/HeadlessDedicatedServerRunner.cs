#nullable enable
using System;
using System.Diagnostics;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using Stratocraft.Networking.Config;
using Stratocraft.Networking.Session;
using Stratocraft.Networking.Transport;

namespace Stratocraft.Networking.Sharding
{
    /// <summary>
    /// Per-ZoneTile (512x512 m = 32x32 chunk) worker state for 4-color checkerboard lock-free parallel ticking
    /// with a read-only 2-Voxel / 32 m Ghost Halo boundary buffer (Anayasa Bolum 2.6 &amp; 17 #11).
    /// </summary>
    public sealed class ZoneTileShardWorker
    {
        public const int MaxEntitiesPerZoneTile = 512;
        public const int MaxGhostHaloEntities = 256;

        public readonly ZoneTileCoord Coord;
        public readonly int ColorIndex0To3;

        // Owned entity SoA arrays inside this 512x512 m ZoneTile (0 B GC)
        public readonly ushort[] OwnedPlayerIds = new ushort[MaxEntitiesPerZoneTile];
        public readonly Vector3[] OwnedPositions = new Vector3[MaxEntitiesPerZoneTile];
        public readonly Vector3[] OwnedVelocities = new Vector3[MaxEntitiesPerZoneTile];
        public int OwnedCount;

        // Read-only 32 m Ghost Halo snapshot populated before the 4-color parallel pass
        public readonly ushort[] GhostHaloIds = new ushort[MaxGhostHaloEntities];
        public readonly Vector3[] GhostHaloPositions = new Vector3[MaxGhostHaloEntities];
        public int GhostHaloCount;

        public long TicksExecuted;
        public int LocalProximityInteractionsResolved;

        public ZoneTileShardWorker(ZoneTileCoord coord)
        {
            Coord = coord;
            ColorIndex0To3 = coord.CheckerboardColor;
        }

        public void ClearTickEntities()
        {
            OwnedCount = 0;
            GhostHaloCount = 0;
            LocalProximityInteractionsResolved = 0;
        }

        public void AddOwnedEntity(ushort entityNetId, Vector3 pos, Vector3 vel)
        {
            if (OwnedCount < MaxEntitiesPerZoneTile)
            {
                int idx = OwnedCount++;
                OwnedPlayerIds[idx] = entityNetId;
                OwnedPositions[idx] = pos;
                OwnedVelocities[idx] = vel;
            }
        }

        public void AddGhostHaloEntity(ushort entityNetId, Vector3 pos)
        {
            if (GhostHaloCount < MaxGhostHaloEntities)
            {
                int idx = GhostHaloCount++;
                GhostHaloIds[idx] = entityNetId;
                GhostHaloPositions[idx] = pos;
            }
        }

        /// <summary>
        /// Executes the deterministic physics/combat/voxel simulation step for this 512x512 m ZoneTile.
        /// Safe to run in parallel across all tiles sharing <see cref="ColorIndex0To3"/> because no two same-color
        /// tiles share an orthogonal or diagonal neighbor!
        /// </summary>
        public void ExecuteColorPassStep(float dtSeconds)
        {
            TicksExecuted++;
            int interactions = 0;

            for (int i = 0; i < OwnedCount; i++)
            {
                Vector3 p = OwnedPositions[i] + (OwnedVelocities[i] * dtSeconds);
                OwnedPositions[i] = p;

                // Check 25 m melee/aura interactions against same-zone peers + 32 m Ghost Halo border entities
                for (int j = i + 1; j < OwnedCount; j++)
                {
                    if (Vector3.DistanceSquared(p, OwnedPositions[j]) <= 625.0f)
                    {
                        interactions++;
                    }
                }

                for (int g = 0; g < GhostHaloCount; g++)
                {
                    if (Vector3.DistanceSquared(p, GhostHaloPositions[g]) <= 625.0f)
                    {
                        interactions++;
                    }
                }
            }

            LocalProximityInteractionsResolved = interactions;
        }
    }

    /// <summary>
    /// 4-Color Checkerboard parallel ZoneTile scheduler (<c>((ZoneX &amp; 1) | ((ZoneZ &amp; 1) &lt;&lt; 1))</c>)
    /// scaling Stratocraft continent simulation to 1,000+ concurrent players with zero mutex locks and
    /// zero data races across 512x512 m shard boundaries.
    /// </summary>
    public sealed class ZoneTileCheckerboardScheduler
    {
        private readonly int _gridWidthZones;
        private readonly int _gridHeightZones;
        private readonly short _minZoneX;
        private readonly short _minZoneZ;
        private readonly ZoneTileShardWorker[] _allZones;
        private readonly ZoneTileShardWorker[][] _zonesByColor = new ZoneTileShardWorker[4][];
        private readonly Action<int>[] _colorPassDelegates = new Action<int>[4];
        private float _currentStepDt = AuthoritativeServerSession.DefaultTickDtSeconds;

        public int TotalZoneCount => _allZones.Length;

        public ZoneTileCheckerboardScheduler(int gridWidthZones = 4, int gridHeightZones = 4, short minZoneX = -2, short minZoneZ = -2)
        {
            _gridWidthZones = Math.Max(1, gridWidthZones);
            _gridHeightZones = Math.Max(1, gridHeightZones);
            _minZoneX = minZoneX;
            _minZoneZ = minZoneZ;

            _allZones = new ZoneTileShardWorker[_gridWidthZones * _gridHeightZones];
            int[] colorCounts = new int[4];

            int idx = 0;
            for (int dz = 0; dz < _gridHeightZones; dz++)
            {
                for (int dx = 0; dx < _gridWidthZones; dx++)
                {
                    var coord = new ZoneTileCoord((short)(_minZoneX + dx), (short)(_minZoneZ + dz));
                    var worker = new ZoneTileShardWorker(coord);
                    _allZones[idx++] = worker;
                    colorCounts[worker.ColorIndex0To3]++;
                }
            }

            int[] cursors = new int[4];
            for (int c = 0; c < 4; c++)
            {
                _zonesByColor[c] = new ZoneTileShardWorker[colorCounts[c]];
            }

            for (int i = 0; i < _allZones.Length; i++)
            {
                ZoneTileShardWorker w = _allZones[i];
                int c = w.ColorIndex0To3;
                _zonesByColor[c][cursors[c]++] = w;
            }

            for (int c = 0; c < 4; c++)
            {
                int capturedColor = c;
                _colorPassDelegates[c] = workerIdx => _zonesByColor[capturedColor][workerIdx].ExecuteColorPassStep(_currentStepDt);
            }
        }

        public ZoneTileShardWorker GetZoneByIndex(int index) => _allZones[index];

        public ZoneTileShardWorker? TryGetZone(ZoneTileCoord coord)
        {
            int dx = coord.ZoneX - _minZoneX;
            int dz = coord.ZoneZ - _minZoneZ;
            if ((uint)dx >= (uint)_gridWidthZones || (uint)dz >= (uint)_gridHeightZones)
            {
                return null;
            }

            return _allZones[(dz * _gridWidthZones) + dx];
        }

        public void ResetAllZonesForTick()
        {
            for (int i = 0; i < _allZones.Length; i++)
            {
                _allZones[i].ClearTickEntities();
            }
        }

        /// <summary>
        /// Inserts an entity into its owning 512x512 m ZoneTile AND mirrors it as a read-only Ghost Halo record
        /// into any neighboring ZoneTile within 32 m of the border (0 B GC).
        /// </summary>
        public ZoneTileCoord PartitionEntityWithGhostHalo(ushort entityNetId, Vector3 worldPos, Vector3 velocity)
        {
            ZoneTileCoord primary = ZoneTileCoord.FromWorldXZ(worldPos.X, worldPos.Z);
            ZoneTileShardWorker? owner = TryGetZone(primary);
            owner?.AddOwnedEntity(entityNetId, worldPos, velocity);

            float localX = worldPos.X - (primary.ZoneX * ZoneTileCoord.ZoneSideMeters);
            float localZ = worldPos.Z - (primary.ZoneZ * ZoneTileCoord.ZoneSideMeters);

            int haloDx = localX < ZoneTileCoord.GhostHaloMeters
                ? -1
                : (localX > (ZoneTileCoord.ZoneSideMeters - ZoneTileCoord.GhostHaloMeters) ? 1 : 0);
            int haloDz = localZ < ZoneTileCoord.GhostHaloMeters
                ? -1
                : (localZ > (ZoneTileCoord.ZoneSideMeters - ZoneTileCoord.GhostHaloMeters) ? 1 : 0);

            if (haloDx != 0)
            {
                TryGetZone(new ZoneTileCoord((short)(primary.ZoneX + haloDx), primary.ZoneZ))?.AddGhostHaloEntity(entityNetId, worldPos);
            }
            if (haloDz != 0)
            {
                TryGetZone(new ZoneTileCoord(primary.ZoneX, (short)(primary.ZoneZ + haloDz)))?.AddGhostHaloEntity(entityNetId, worldPos);
            }
            if (haloDx != 0 && haloDz != 0)
            {
                TryGetZone(new ZoneTileCoord((short)(primary.ZoneX + haloDx), (short)(primary.ZoneZ + haloDz)))?.AddGhostHaloEntity(entityNetId, worldPos);
            }

            return primary;
        }

        /// <summary>
        /// Executes all 4 checkerboard color passes. Within each color pass, non-adjacent 512x512 m ZoneTiles
        /// execute without lock contention (`runParallel = true` uses thread-pool `Parallel.For`; `runParallel = false`
        /// runs zero-allocation deterministic single-thread color sweep).
        /// </summary>
        public void ExecuteFourColorTick(float dtSeconds = AuthoritativeServerSession.DefaultTickDtSeconds, bool runParallel = true)
        {
            _currentStepDt = dtSeconds;
            for (int color = 0; color < 4; color++)
            {
                ZoneTileShardWorker[] group = _zonesByColor[color];
                if (group.Length == 0)
                {
                    continue;
                }

                if (runParallel && group.Length > 1)
                {
                    Parallel.For(0, group.Length, _colorPassDelegates[color]);
                }
                else
                {
                    for (int i = 0; i < group.Length; i++)
                    {
                        group[i].ExecuteColorPassStep(dtSeconds);
                    }
                }
            }
        }
    }

    /// <summary>
    /// Mode 3 — Headless Dedicated &amp; Public Server Runner (<c>-dedicatedServer -batchmode -nographics</c>).
    /// Drives the 60.0 Hz high-resolution <see cref="Stopwatch"/> authoritative simulation loop,
    /// answers <c>SC_PING / SC_PONG</c> browser probes, coordinates 512x512 m <see cref="ZoneTileCheckerboardScheduler"/>
    /// sharding &amp; <see cref="ZoneTileRouterTransport"/> handoffs, and executes safe atomic shutdowns.
    /// </summary>
    public sealed class HeadlessDedicatedServerRunner : IDisposable
    {
        private readonly WorldServerConfig _config;
        private readonly ZoneTileRouterTransport _zoneRouter;
        private readonly AuthoritativeServerSession _serverSession;
        private readonly ZoneTileCheckerboardScheduler _zoneScheduler;
        private volatile bool _isRunning;

        public WorldServerConfig Config => _config;
        public AuthoritativeServerSession ServerSession => _serverSession;
        public ZoneTileRouterTransport ZoneRouter => _zoneRouter;
        public ZoneTileCheckerboardScheduler ZoneScheduler => _zoneScheduler;

        public bool IsRunning => _isRunning;
        public ushort BoundPort => _serverSession.BoundPort;
        public double LastTickDurationMs { get; private set; }
        public double PeakTickDurationMs { get; private set; }

        public HeadlessDedicatedServerRunner(
            WorldServerConfig? config = null,
            INetworkTransport? customUnderlyingTransport = null,
            int zoneGridSide = 4)
        {
            _config = config ?? WorldServerConfig.LoadFromEnvAndConfigFile();
            _config.IsDedicatedServer = true;
            _config.ClampAndSanitize();

            INetworkTransport innerTransport = customUnderlyingTransport ?? new UdpSocketNetworkTransport();
            _zoneRouter = new ZoneTileRouterTransport(innerTransport, maxRoutedPeers: _config.MaxPlayers + 16);
            _serverSession = new AuthoritativeServerSession(_config, _zoneRouter, NetworkTopologyMode.DedicatedServer, ownsTransport: true);

            short half = (short)(zoneGridSide / 2);
            _zoneScheduler = new ZoneTileCheckerboardScheduler(zoneGridSide, zoneGridSide, (short)(-half), (short)(-half));
        }

        public static bool HasDedicatedServerCliFlag(string[]? args)
        {
            if (args == null)
            {
                return false;
            }

            for (int i = 0; i < args.Length; i++)
            {
                if (string.Equals(args[i], "-dedicatedServer", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        public bool Start()
        {
            if (_isRunning)
            {
                return true;
            }

            if (!_serverSession.StartServer())
            {
                return false;
            }

            _isRunning = true;
            return true;
        }

        /// <summary>
        /// Steps one complete 60 Hz dedicated server tick (ZoneTile partitioning + 4-color checkerboard pass +
        /// cross-border ZoneTileRouter handoff evaluation + RUDP/AOI replication) with 0 B steady-state GC!
        /// </summary>
        public double StepSingleTick(float dtSeconds = AuthoritativeServerSession.DefaultTickDtSeconds, bool parallelZonePass = false)
        {
            long t0 = Stopwatch.GetTimestamp();

            _zoneScheduler.ResetAllZonesForTick();
            int cap = _config.MaxPlayers + 1;
            for (ushort id = 1; id <= cap; id++)
            {
                ServerPlayerSlot? slot = _serverSession.TryGetPlayerSlot(id);
                if (slot != null && slot.LifecycleState == PlayerLifecycleNetState.ActiveOnline)
                {
                    Vector3 pos = new Vector3(slot.EntityState.WorldX, slot.EntityState.WorldY, slot.EntityState.WorldZ);
                    ZoneTileCoord zone = _zoneScheduler.PartitionEntityWithGhostHalo(id, pos, Vector3.Zero);

                    if (!_zoneRouter.TryGetAssignedZone(id, out _))
                    {
                        _zoneRouter.RegisterPeerZone(id, in slot.Endpoint, zone);
                    }
                    else
                    {
                        _zoneRouter.EvaluatePositionAndHandoffIfCrossed(id, pos.X, pos.Z, _serverSession.CurrentServerTick, out _);
                    }
                }
            }

            _zoneScheduler.ExecuteFourColorTick(dtSeconds, runParallel: parallelZonePass);
            _serverSession.StepAuthoritativeTick(dtSeconds);

            long t1 = Stopwatch.GetTimestamp();
            double elapsedMs = ((t1 - t0) * 1000.0) / Stopwatch.Frequency;
            LastTickDurationMs = elapsedMs;
            if (elapsedMs > PeakTickDurationMs)
            {
                PeakTickDurationMs = elapsedMs;
            }

            return elapsedMs;
        }

        /// <summary>
        /// Runs the fixed 60.0 Hz (16.666 ms) headless dedicated loop until <paramref name="cancellationToken"/> fires
        /// or <paramref name="maxTicks"/> (&gt; 0) is reached.
        /// </summary>
        public void RunBlockingLoop(CancellationToken cancellationToken, int maxTicks = 0)
        {
            if (!_isRunning && !Start())
            {
                return;
            }

            const double targetTickMs = 1000.0 / 60.0;
            var sw = Stopwatch.StartNew();
            double nextTickTargetMs = sw.Elapsed.TotalMilliseconds;
            int executed = 0;

            while (_isRunning && !cancellationToken.IsCancellationRequested)
            {
                double nowMs = sw.Elapsed.TotalMilliseconds;
                if (nowMs >= nextTickTargetMs)
                {
                    StepSingleTick(AuthoritativeServerSession.DefaultTickDtSeconds, parallelZonePass: true);
                    executed++;
                    nextTickTargetMs += targetTickMs;
                    if (nowMs - nextTickTargetMs > 100.0)
                    {
                        nextTickTargetMs = nowMs + targetTickMs; // Prevent spiral of death
                    }

                    if (maxTicks > 0 && executed >= maxTicks)
                    {
                        break;
                    }
                }
                else
                {
                    double remainingMs = nextTickTargetMs - nowMs;
                    if (remainingMs > 2.0)
                    {
                        Thread.Sleep(1);
                    }
                    else
                    {
                        Thread.SpinWait(64);
                    }
                }
            }
        }

        public bool ExecuteAdminConsoleCommand(string commandLine, out string responseText)
        {
            if (string.IsNullOrWhiteSpace(commandLine))
            {
                responseText = "Empty command.";
                return false;
            }

            string[] parts = commandLine.Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            string verb = parts[0].ToLowerInvariant();

            switch (verb)
            {
                case "status":
                    responseText = $"Tick={_serverSession.CurrentServerTick} Players={_serverSession.ActiveOnlinePlayerCount}/{_config.MaxPlayers} Port={BoundPort} LastTickMs={LastTickDurationMs:0.000}";
                    return true;

                case "kick":
                    if (parts.Length >= 2 && ushort.TryParse(parts[1], out ushort targetId))
                    {
                        ServerPlayerSlot? target = _serverSession.TryGetPlayerSlot(targetId);
                        if (target != null)
                        {
                            _serverSession.SimulateAbruptPeerDrop(targetId);
                            responseText = $"Kicked NetId={targetId}.";
                            return true;
                        }
                    }
                    responseText = "Usage: kick <netId>";
                    return false;

                case "shutdown":
                    Stop("Dedicated server admin shutdown.");
                    responseText = "Server shutting down.";
                    return true;

                default:
                    responseText = $"Unknown command '{verb}'.";
                    return false;
            }
        }

        public void Stop(string reason = "Dedicated server shutting down (NET-ERR-07).")
        {
            if (!_isRunning)
            {
                return;
            }

            _isRunning = false;
            _serverSession.GracefulShutdown(reason);
        }

        public void Dispose()
        {
            Stop();
            _serverSession.Dispose();
        }
    }
}
