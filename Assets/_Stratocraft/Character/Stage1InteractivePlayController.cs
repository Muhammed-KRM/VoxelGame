#if UNITY_5_3_OR_NEWER
#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using Stratocraft.Character.Data;
using Stratocraft.Character.Diagnostics;
using Stratocraft.Character.Systems;
using Stratocraft.Core.Constants;
using Stratocraft.Core.Construction;
using Stratocraft.Core.Logging;
using Stratocraft.Core.Modding;
using Stratocraft.Core.Persistence;
using Stratocraft.Core.Structures;
using Stratocraft.Core.Weather;
using Stratocraft.CreaturesAI.OffScreen;
using Stratocraft.Inventory.Data;
using Stratocraft.Inventory.Rendering;
using Stratocraft.Inventory.Systems;
using Stratocraft.Networking;
using Stratocraft.Physics.Data;
using Stratocraft.Physics.Diagnostics;
using Stratocraft.Physics.Jobs;
using Stratocraft.Physics.RigidTimber;
using Stratocraft.Physics.Systems;
using Stratocraft.Rendering;
using Stratocraft.Voxel.Data;
using Stratocraft.Voxel.Jobs;
using Stratocraft.Voxel.Systems;
using Stratocraft.WorldGen;
using Stratocraft.WorldGen.Generators;
using Input = Stratocraft.Character.StratocraftDualInput;
using UnityEngine;
using UnityEngine.Rendering;
using SysVec3 = System.Numerics.Vector3;

namespace Stratocraft.Character
{
    /// <summary>
    /// Faz 1 ve Faz 2 canli oyun orkestratoru (SOLID / SRP temiz mimari):
    /// 7 bagimsiz uzman kopru sinifini (<see cref="Stage1PlayerMovementBridge"/>,
    /// <see cref="Stage1StructuralCollapseBridge"/>, <see cref="Stage1MatterCrystalAndMiningController"/>,
    /// <see cref="Stage1HolsterAndBackpackController"/>, <see cref="Stage1ArticulatedRigAnimator"/>,
    /// <see cref="Stage1DirectionalCombatBridge"/>, <see cref="Stage1CreatureSimulationBridge"/>) ve Paket 8
    /// (.sregion F6/F9 Kayit, FloatingOrigin, SQLite WAL Telemetri, Kapali Hacim Oksijen BFS) sistemlerini yonetir.
    /// </summary>
    public sealed class Stage1InteractivePlayController : MonoBehaviour
    {
        /// <summary>Interaktif voksel duzenleme ve Domino analizi icin maksimum Y dilimi (160m dikey kesit).</summary>
        public const int MaxEditableVoxelY = StratocraftFloatingIslandWorldGen.MaxEditableVoxelY;

        [Header("Scene & Tool References")]
        public UnityEngine.Camera? PlayerCamera;
        public Transform? WeaponPivot, LeftWristCrystalTransform, TacticalBackpackMatRoot, ChestLidTransform, AnvilTransform;
        public GameObject? PickaxeVisualRoot, AxeVisualRoot, PlayerBodyRoot;
        public Material? SharedVoxelMaterial;

        private sealed class PooledChunkSlot
        {
            public GameObject ChunkGo = null!;
            public MeshFilter SolidMf = null!;
            public MeshRenderer SolidMr = null!;
            public MeshCollider SolidMc = null!;
            public GameObject FluidGo = null!;
            public MeshFilter FluidMf = null!;
            public MeshRenderer FluidMr = null!;
            public uint[] Voxels = null!;
            public ushort[] Fluids = null!;
            public MicroVoxelPool4096?[] MicroPools = null!;
        }

        private sealed class ChunkSubMeshEntry
        {
            public readonly List<FacetedVoxelTriangle>[] SubChunkTriangles = new List<FacetedVoxelTriangle>[SubChunkCountY];
            public ushort BuiltSubChunkMask;
            public ushort DirtySubChunkMask = AllSubChunksMask;
            public ushort LastAppliedVisibleMask;
            public bool IsConsolidatedFullPass;
            public bool IsSubChunkCacheTrimmed;

            public List<FacetedVoxelTriangle> EnsureSubChunkList(int s, int initialCapacity = 512)
            {
                List<FacetedVoxelTriangle>? list = SubChunkTriangles[s];
                if (list == null)
                {
                    list = new List<FacetedVoxelTriangle>(initialCapacity);
                    SubChunkTriangles[s] = list;
                }
                return list;
            }

            public void TrimSubChunkCache()
            {
                for (int s = 0; s < SubChunkCountY; s++)
                {
                    List<FacetedVoxelTriangle>? list = SubChunkTriangles[s];
                    if (list != null)
                    {
                        list.Clear();
                        SubChunkTriangles[s] = null!;
                    }
                }
                IsSubChunkCacheTrimmed = true;
            }

            public void ResetAllDirty(bool releaseLists = false)
            {
                BuiltSubChunkMask = 0;
                DirtySubChunkMask = AllSubChunksMask;
                LastAppliedVisibleMask = 0;
                IsConsolidatedFullPass = false;
                IsSubChunkCacheTrimmed = false;
                for (int s = 0; s < SubChunkCountY; s++)
                {
                    List<FacetedVoxelTriangle>? list = SubChunkTriangles[s];
                    if (list != null)
                    {
                        list.Clear();
                        if (releaseLists || list.Capacity > 1024)
                        {
                            SubChunkTriangles[s] = null!;
                        }
                    }
                }
            }
        }

        public const int SubChunkCountY = 16; // 16 x 16m = 256m dikey (PT-08 devasa daglar & derin magaralar)
        public const ushort AllSubChunksMask = 0xFFFF; // 16 bit (0..15)
        public const ushort SurfaceAndUpperCaveSubChunksMask = 0xFFF0; // subY = 4..15 (Y = 64m..256m)
        public const ushort NearCaveEntranceSubChunksMask = 0xFFF8;    // subY = 3..15 (Y = 48m..256m)

        private static Stage1InteractivePlayController? _activeInstance;

        private static int ActiveChunkRadius => Stage1GameSettings.RenderDistanceChunks;
        private static readonly int NearPhysicsColliderRadius = 1;
        private static int s_VoxelTerrainLayerCached = -2;

        private static void ApplyVoxelTerrainLayer(GameObject go)
        {
            if (s_VoxelTerrainLayerCached == -2)
            {
                int resolved = LayerMask.NameToLayer("VoxelTerrain");
                s_VoxelTerrainLayerCached = resolved >= 0 ? resolved : 0;
            }
            go.layer = s_VoxelTerrainLayerCached;
        }
        private const int MaxStreamSpawnBatch = 48;
        private const int BackgroundStreamSlotCount = 4;
        private const int MaxChunksPerBgStreamSlot = 8;
        private const int MaxRuntimeStreamIntegratePerFrame = 4;
        private const int MaxHighSpeedStreamIntegratePerFrame = 8;
        private const float HighSpeedFlightThresholdMps = 20.0f;
        private const float VelocityProjectionLeadSeconds = 1.5f;
        private const int MaxParallelMeshBatch = 24;
        private const int MaxRuntimeParallelMeshPerFrame = 1;
        private const int MaxBgDistantMeshBatch = 16;
        private const int MaxBgDistantMeshIntegratePerFrame = 2;
        private const int MaxRuntimeUnloadsPerFrame = 8;
        private const double MaxMeshingBudgetMsPerFrame = 1.5;
        private const double MaxStreamIntegrateBudgetMsPerFrame = 1.5;

        private readonly Dictionary<(int cx, int cz), uint[]> _worldChunks = new();
        private readonly Dictionary<(int cx, int cz), ushort[]> _fluidChunks = new();
        private readonly Dictionary<(int cx, int cz), MicroVoxelPool4096?[]> _worldMicroPools = new();
        public IReadOnlyDictionary<(int cx, int cz), MicroVoxelPool4096?[]> WorldMicroPools => _worldMicroPools;
        private readonly Dictionary<(int cx, int cz), MeshFilter> _chunkMeshFilters = new();
        private readonly Dictionary<(int cx, int cz), MeshFilter> _fluidMeshFilters = new();
        private readonly Dictionary<(int cx, int cz), MeshRenderer> _chunkMeshRenderers = new();
        private readonly Dictionary<(int cx, int cz), MeshRenderer> _fluidMeshRenderers = new();
        private readonly Dictionary<(int cx, int cz), MeshCollider> _chunkColliders = new();
        private readonly Dictionary<(int cx, int cz), ChunkSubMeshEntry> _chunkSubMeshCache = new();
        private GameObject? _distantHorizonSolidGo;
        private MeshFilter? _distantHorizonSolidMf;
        private MeshRenderer? _distantHorizonSolidMr;
        private GameObject? _distantHorizonFluidGo;
        private MeshFilter? _distantHorizonFluidMf;
        private MeshRenderer? _distantHorizonFluidMr;
        private int _lastHorizonPlayerCx = int.MinValue;
        private int _lastHorizonPlayerCz = int.MinValue;
        private int _lastHorizonRadius = -1;
        private List<FacetedVoxelTriangle> _distantHorizonSolidTris = new(16384);
        private List<FacetedVoxelTriangle> _distantHorizonFluidTris = new(8192);
        private List<FacetedVoxelTriangle> _bgHorizonSolidTris = new(16384);
        private List<FacetedVoxelTriangle> _bgHorizonFluidTris = new(8192);
        private readonly float[] _bgHorizonCornerScratch = new float[16384];
        private System.Threading.Tasks.Task? _pendingHorizonBuildTask;
        private volatile bool _hasReadyBgHorizonMesh;
        private bool _hasPendingHorizonFluidUpload;
        private int _bgHorizonReqCx;
        private int _bgHorizonReqCz;
        private int _bgHorizonReqInner;
        private int _bgHorizonReqOuter;
        private int _bgHorizonReqMaskR;
        private Func<float, float, float, byte, byte>? _bgHorizonReqClimateSampler;
        private Action? _runBackgroundHorizonBuildActionCached;
        private static System.Threading.Tasks.ParallelOptions? s_halfCoreParallelOptions;
        private static Func<float, float, float>? s_sampleIslandTopSurfaceYCached;
        private static Func<float, float, float, (float r, float g, float b, byte matId)>? s_sampleBiomeColorCached;
        private static readonly Func<int, int, float> s_sampleHorizonSurfaceHeightCached = SampleHorizonSurfaceHeight;
        private float _nextBgStreamFaultWarnTime;
        private float _nextBgMeshFaultWarnTime;
        private int _recipeBookConsumedHotkeyFrame = -1;
        private bool _initialStreamCompleted;
        private readonly HashSet<(int cx, int cz)> _dirtyChunks = new();
        private readonly HashSet<(int cx, int cz)> _dirtyFluidChunks = new();
        private readonly HashSet<(int cx, int cz)> _activeFluidChunks = new();
        private readonly List<(int cx, int cz)> _activeFluidScratch = new(32);
        private readonly List<(int cx, int cz)> _sortedDirtyChunks = new(64);
        private readonly List<(int cx, int cz)> _chunksToSpawnScratch = new(MaxStreamSpawnBatch);
        private readonly uint[][] _spawnBatchVoxels = new uint[MaxStreamSpawnBatch][];
        private readonly ushort[][] _spawnBatchFluids = new ushort[MaxStreamSpawnBatch][];
        private readonly MicroVoxelPool4096?[][] _spawnBatchMicroPools = new MicroVoxelPool4096?[MaxStreamSpawnBatch][];
        private readonly PooledChunkSlot?[] _spawnBatchPooled = new PooledChunkSlot?[MaxStreamSpawnBatch];
        private sealed class BackgroundStreamSlot
        {
            public readonly (int cx, int cz)[] Coords = new (int cx, int cz)[MaxChunksPerBgStreamSlot];
            public readonly uint[][] Voxels = new uint[MaxChunksPerBgStreamSlot][];
            public readonly ushort[][] Fluids = new ushort[MaxChunksPerBgStreamSlot][];
            public readonly MicroVoxelPool4096?[][] MicroPools = new MicroVoxelPool4096?[MaxChunksPerBgStreamSlot][];
            public readonly PooledChunkSlot?[] Pooled = new PooledChunkSlot?[MaxChunksPerBgStreamSlot];
            public readonly ChunkAuxRestoreData[] AuxRestore = new ChunkAuxRestoreData[MaxChunksPerBgStreamSlot];
            public System.Threading.Tasks.Task? Task;
            public int BatchCount;
            public int IntegrateCursor;
            public int CapturedCount;
            public ChunkPersistencePipeline? PersistenceRef;
            public Action? RunBatchActionCached;
        }

        private struct PendingColliderBake
        {
            public Unity.Jobs.JobHandle Handle;
            public Mesh BakedMesh;
        }

        private readonly BackgroundStreamSlot[] _bgStreamSlots = new BackgroundStreamSlot[BackgroundStreamSlotCount];
        private readonly HashSet<(int cx, int cz)> _inFlightStreamCoords = new(64);
        private readonly HashSet<(int cx, int cz)> _chunksToSpawnDedupScratch = new(64);
        private readonly List<(int cx, int cz)> _viewConeSpawnScratch = new(MaxStreamSpawnBatch);
        private Vector3 _prevStreamPlayerPos;
        private bool _hasPrevStreamPlayerPos;
        private Vector2 _smoothedPlayerVelXZ;
        private float _cachedPlayerHorizSpeedMps;
        private GameObject? _analyticalSafetyFloorGo;
        private bool _analyticalSafetyFloorActive;
        private readonly Dictionary<(int cx, int cz), PendingColliderBake> _pendingColliderBakes = new(32);
        private readonly List<(int cx, int cz)> _completedColliderBakeKeysScratch = new(16);
        private Action<int>? _runParallelSolidMeshItemCached;
        private Action<int>? _runParallelFluidOnlyItemCached;
        private int _parallelFluidMinY;
        private Action? _runBgDistantMeshBatchCached;
        private Action<int>? _runBgDistantMeshItemCached;
        private int _bgDistantMeshCapturedCount;
        private readonly (int cx, int cz)[] _parallelMeshKeys = new (int cx, int cz)[MaxParallelMeshBatch];
        private readonly ChunkSubMeshEntry[] _parallelMeshEntries = new ChunkSubMeshEntry[MaxParallelMeshBatch];
        private readonly ushort[] _parallelMeshVisibleMasks = new ushort[MaxParallelMeshBatch];
        public const float FluidFixedTickSeconds = FluidSimulationSystem.FixedTickIntervalSeconds;
        public const int MaxFluidMeshRebuildsPerFrame = 3;
        private const double MaxFluidGpuUploadBudgetMsPerFrame = 0.85;

        private readonly (int cx, int cz)[] _parallelFluidOnlyKeys = new (int cx, int cz)[MaxFluidMeshRebuildsPerFrame];
        private readonly List<FluidRichTriangle>[] _parallelFluidOnlyTris = new List<FluidRichTriangle>[MaxFluidMeshRebuildsPerFrame];
        private readonly Dictionary<(int cx, int cz), uint> _lastUploadedFluidVisualHash = new(128);

        private readonly int[] _parallelMeshChebDists = new int[MaxParallelMeshBatch];
        private readonly List<FacetedVoxelTriangle>[] _parallelSolidTrisScratch = new List<FacetedVoxelTriangle>[MaxParallelMeshBatch];
        private readonly List<FluidRichTriangle>[] _parallelFluidRichTrisScratch = new List<FluidRichTriangle>[MaxParallelMeshBatch];
        private readonly (int cx, int cz)[] _bgDistantMeshKeys = new (int cx, int cz)[MaxBgDistantMeshBatch];
        private readonly ushort[] _bgDistantMeshVisibleMasks = new ushort[MaxBgDistantMeshBatch];
        private readonly bool[] _bgDistantMeshDistantExteriorOnly = new bool[MaxBgDistantMeshBatch];
        private readonly List<FacetedVoxelTriangle>[] _bgDistantMeshSolidTris = new List<FacetedVoxelTriangle>[MaxBgDistantMeshBatch];
        private readonly List<FluidRichTriangle>[] _bgDistantMeshFluidRichTris = new List<FluidRichTriangle>[MaxBgDistantMeshBatch];
        private readonly Dictionary<(int cx, int cz), uint[]> _bgDistantMeshSolidMap = new(64);
        private readonly Dictionary<(int cx, int cz), ushort[]> _bgDistantMeshFluidMap = new(64);
        private readonly Dictionary<(int cx, int cz), MicroVoxelPool4096?[]> _bgDistantMeshMicroMap = new(64);
        private readonly List<ushort[]> _bgDistantFluidSnapshotPool = new(64);
        private int _bgDistantFluidSnapshotUsedCount;
        private readonly Dictionary<(int cx, int cz), byte[]> _bgDistantMeshSoilMap = new(64);
        private readonly Dictionary<(int cx, int cz), ulong[]> _bgDistantMeshSalinityMap = new(32);
        private readonly Dictionary<(int cx, int cz), byte[]> _bgDistantMeshSnowMap = new(64);
        private readonly Dictionary<(int cx, int cz), ChunkSkyOcclusionMap256> _bgDistantMeshSkyMap = new(64);
        private readonly HashSet<(int cx, int cz)> _inFlightDistantMeshKeys = new();
        private System.Threading.Tasks.Task? _pendingDistantMeshTask;
        private int _bgDistantMeshBatchCount;
        private int _bgDistantMeshIntegrateCursor;
        private readonly HashSet<(int cx, int cz)> _meshedWithAll8Neighbors = new();
        private const int MaxPooledChunkSlots = 384;
        private readonly Stack<PooledChunkSlot> _chunkPool = new(MaxPooledChunkSlots);
        private readonly Stack<PooledChunkSlot> _pooledSlotWrapperPool = new(MaxPooledChunkSlots);
        private readonly Stack<ChunkSubMeshEntry> _subMeshEntryPool = new(MaxPooledChunkSlots);
        private readonly Stack<ChunkSkyOcclusionMap256> _skyOcclusionPool = new(MaxPooledChunkSlots);
        private int _lastUnloadScanPlayerCx = int.MinValue;
        private int _lastUnloadScanPlayerCz = int.MinValue;
        private int _lastUnloadScanRadius = -1;
        private bool _hasPendingUnloadLeftovers;
        private readonly ViewConeChunkStreamingPolicy _viewConePolicy = new();
        private RegionFileStore? _sessionStreamingStore;
        private ChunkPersistencePipeline? _persistencePipeline;
        private readonly Dictionary<(int cx, int cz), ChunkDirtyFlags> _chunkDirtyFlags = new(256);
        private readonly ulong[] _bgHorizonMeshedMask = new ulong[28];
        private float _lastHorizonCamYaw = float.MinValue;
        private int _horizonMeshedDeltaCount;
        private bool _horizonUnloadDirty;
        private float _lastHorizonBuildTime = -10f;
        private readonly ChunkAuxRestoreData[] _spawnBatchAuxRestore = new ChunkAuxRestoreData[MaxStreamSpawnBatch];
        private float _nextDryMoisturePruneTime;
        private Func<int, int, bool>? _isChunkLoadedDelegateCached;
        private Func<int, int, bool>? _isChunkLoadedOrInFlightDelegateCached;
        private Func<int, int, bool>? _isChunkInFlightDelegateCached;
        private Func<(int cx, int cz), bool>? _isTerrainChunkLoadedTupleCached;

        // Paket 4C-1: Dunya-sabit makro hidroloji defteri, 2-halkali butceli hidroloji ve uzak ufuk iklim senkronu
        private static readonly AtmosphereTerrainSamplerDelegate s_sampleMacroAtmosphereTerrainDelegate =
            StratocraftFloatingIslandWorldGen.SampleMacroAtmosphereTerrain;
        private readonly WorldHydrologyLedger _worldHydrologyLedger = new(s_sampleMacroAtmosphereTerrainDelegate);
        private readonly WorldHydrologyHorizonSnapshot _bgHorizonClimateSnapshot = new();
        private Func<float, float, float, byte, byte>? _sampleBgHorizonClimateTempCached;
        private uint _lastHorizonClimateRevision = uint.MaxValue;
        private float _nextAllowedHorizonClimateRebuildTime;
        private int _worldHydrologyLedgerSliceCursor;
        private struct ChunkHydrologyClock { public double LastStepGameSec; public double LastStepRealSec; }
        private readonly Dictionary<(int cx, int cz), ChunkHydrologyClock> _chunkHydrologyClocks = new(256);
        private readonly List<(int cx, int cz)> _nearHydroQueueScratch = new(64);
        private readonly List<(int cx, int cz)> _farHydroQueueScratch = new(256);
        private int _nearHydroCursor;
        private int _farHydroCursor;
        private int _hydroQueueChunkCount = -1;
        private int _hydroQueuePlayerCx = int.MinValue;
        private int _hydroQueuePlayerCz = int.MinValue;
        private float _atmoHydroAccumDt = 0.20f;
        private readonly System.Diagnostics.Stopwatch _hydroBudgetSw = new();

        // Paket 4C-3: Birlesik ChunkDeltaLog ve Gercek Ekran-Disi DES Simulasyon Servisi
        private readonly ChunkDeltaLog _chunkDeltaLog = new();
        private OffScreenWorldSimulationService? _offScreenSim;
        private readonly List<(int cx, int cz)> _loadedDeltaKeysScratch = new(32);
        private readonly List<OffScreenLootDropRecord> _chunkLootDropScratch = new(16);
        private float _offScreenClimateStampTimer;
        private int _offScreenClimateRingCursor;
        private readonly Plane[] _frustumPlanes = new Plane[6];
        private Comparison<(int cx, int cz)>? _dirtyChunkSortComparison;
        private Comparison<(int cx, int cz)>? _dirtyFluidDistanceSortComparison;
        private int _sortPlayerCx;
        private int _sortPlayerCz;
        private Vector2 _sortCamFwd2D;
        private Vector3 _fluidSortCamPos;
        private Vector3 _lastFrustumCamPos = new(float.MinValue, float.MinValue, float.MinValue);
        private Quaternion _lastFrustumCamRot = Quaternion.identity;
        private int _lastFrustumChunkCount = -1;
        private int _lastFrustumPlayerCx = int.MinValue;
        private int _lastFrustumPlayerCz = int.MinValue;
        private int _lastFrustumActiveRadius = -1;
        private float _lastFrustumScanTime = float.MinValue;
        private const float FrustumThrottleIntervalSeconds = 0.08f; // 12.5 Hz
        private bool _forceFrustumRefreshNextFrame = true;
        private int _telemetrySampleFrameCounter;
        private readonly System.Diagnostics.Stopwatch _meshRebuildStopwatch = new();
        private readonly System.Diagnostics.Stopwatch _streamIntegrateStopwatch = new();
        private readonly List<FacetedVoxelTriangle> _reusableTris = new(8192);
        private readonly List<FluidRichTriangle> _reusableFluidRichTris = new(4096);
        private readonly DistantHorizonLodSystem _distantHorizonSystem = new();
        private int _lastColliderRingPlayerCx = int.MinValue;
        private int _lastColliderRingPlayerCz = int.MinValue;
        public int VisibleChunkCount { get; private set; }
        public int CulledUndergroundSubChunkCount { get; private set; }
        public float LastChunkRebuildMilliseconds { get; private set; }
        public LavaSolidificationAndCoolingSystem LavaSolidificationSystem => _lavaSolidificationSystem;
        public Stage1CaveAcousticTelegraphController CaveAcousticTelegraphController => _caveAcousticTelegraphCtrl;
        private float _nextHudStringRefreshTime;
        private string _cachedMainHudString = string.Empty;
        private string _cachedRightHudString = string.Empty;
        private string _cachedSwordBannerString = string.Empty;
        private readonly FluidSimulationSystem _fluidSystem = new();
        private readonly ActiveChunkFluidKinematicsPool _fluidKinematicsPool = new(
            ActiveChunkFluidKinematicsPool.DefaultPrewarmSlices,
            16 * MaxEditableVoxelY * 16);
        private readonly Dictionary<(int cx, int cz), IFluidKinematicsSlice> _fluidKinematicsViewMap = new(
            ActiveChunkFluidKinematicsPool.HardMaxSlices);
        private readonly Dictionary<(int cx, int cz), ChunkSkyOcclusionMap256> _skyOcclusionMaps = new(256);
        private readonly LavaSolidificationAndCoolingSystem _lavaSolidificationSystem = new LavaSolidificationAndCoolingSystem();
        private static readonly Func<int, int, int, float> s_sampleLocalAmbientTempDelegate = SampleLocalVoxelAmbientTemperatureCelsius;
        private readonly FluidTraceRecorder _fluidTraceRecorder = new();
        private readonly SoilMoistureAndMudSystem _soilMoistureSystem = new();
        private readonly UnderwaterCameraEffect _underwaterCameraEffect = new();
        private static readonly int ShaderSwimmerPosId = Shader.PropertyToID("_StratocraftSwimmerPos");
        private static readonly int ShaderSwimmerVelId = Shader.PropertyToID("_StratocraftSwimmerVel");
        private static readonly int ShaderCameraSubmergedId = Shader.PropertyToID("_StratocraftCameraSubmerged");
        private static readonly int ShaderFluidSubTickAlphaId = Shader.PropertyToID("_FluidSubTickAlpha");
        private static readonly int ShaderGlobalWindBeaufortId = Shader.PropertyToID("_GlobalWindBeaufort");
        private readonly List<(int cx, int cz)> _allActiveFluidKeysScratch = new(64);
        private readonly List<(int cx, int cz)> _nearRing2To4FluidKeysScratch = new(96);
        private int _fluidRoundRobinCursor;
        private int _fluidNearRoundRobinCursor;
        private int _fluidTickIndex;
        private float _fluidTickAccumulator;
        private float _fluidSubTickAlpha01;
        private readonly Stage1PlayerMovementBridge _movementBridge = new();
        private readonly Stage1StructuralCollapseBridge _collapseBridge = new();
        private readonly Stage1MatterCrystalAndMiningController _miningCtrl = new();
        private readonly Stage1HolsterAndBackpackController _holsterCtrl = new();
        private readonly Stage1StoneKnappingController _stoneKnappingCtrl = new();
        private readonly WorldLooseBuildSystem _looseBuildSystem = new();
        private ClanBoundaryBreachCallback? _clanBreachCallbackCached;
        private readonly OrganicTreeCanopyVisualSystem _organicTreeCanopySystem = new();
        private Func<int, int, int, bool>? _hasGroundedTimberSupportDelegateCached;
        private Func<int, int, int, int, int, int, byte[], bool, bool>? _rasterizeTimberSupportDelegateCached;
        private Action? _applySelectedHotbarSlotCached;
        private float _nextTreeVisibilityCullTime;
        private int _lastModularDamageSwingId = -1;
        private readonly Stage1CampfireAndCookingController _campfireCtrl = new();
        private readonly Stage1BloomeryAndForgingController _bloomeryCtrl = new();
        private readonly Stage1WheelbarrowController _wheelbarrowCtrl = new();
        private readonly Stage1LogArchCartController _logArchCartCtrl = new();
        private readonly Stage1RigidTimberBridge _rigidTimberBridge = new();
        private readonly Stage1TimberSiteRigController _timberSiteRigCtrl = new();
        private readonly Stage1TimberInteriorController _timberInteriorCtrl = new();
        private readonly Stage1TimberPlacementPreviewController _timberPreviewCtrl = new();
        private readonly WorldTargetDualHandIkSequencer _dualHandIkSequencer = new();
        private readonly Stage1TimberBlueprintPlannerController _blueprintPlannerCtrl = new();
        private readonly ArchitectSiteCameraController _architectSiteCamera = new();
        private bool _wasBlueprintDrawingActive;
        private readonly UniversalWorldSurfaceResolver _worldSurfaceResolver = new();
        public IWorldSupportSurfaceQuery WorldSurfaceQuery => _worldSurfaceResolver;
        private bool _modRegistryAndSurfaceWired;
        private UniversalWorldSurfaceResolver.ExternalSupportSurfaceDelegate? _timberSurfaceQueryCached;
        private UniversalWorldSurfaceResolver.ExternalHorizontalCollisionDelegate? _timberHorizColCached;
        private UniversalWorldSurfaceResolver.ExternalSupportSurfaceDelegate? _fixtureSurfaceQueryCached;
        private UniversalWorldSurfaceResolver.ExternalHorizontalCollisionDelegate? _fixtureHorizColCached;
        private Func<int>? _structureGenProviderCached;
        private readonly UnifiedSettlementStructureSpawner _settlementSpawner = new();
        private readonly List<SettlementHorizonLodEntry> _horizonLodBuffer = new(64);
        private RuntimeSettlementBridgeSink? _settlementBridgeSink;
        private int _lastSettlementSyncCx = int.MinValue;
        private int _lastSettlementSyncCz = int.MinValue;

        // Kapsamli 0-GC Stopwatch kare profilleyicisi (30 karelik pencereyle darbogaz tespiti)
        private const int ProfSlotCount = 20;
        private static readonly double ProfTicksToMs = 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        private static readonly string[] ProfSlotNames =
        {
            "Hotkeys", "AtmoSolarHydro", "ConsumablesArmor", "ChunkStreaming",
            "MoveOxygen", "HolsterMining", "CombatCreaturesRig", "CrosshairHud",
            "WakeDirtyFluid", "FluidSim", "SoilDrying", "UnderwaterRipples",
            "FrustumVis", "TreeCull", "RebuildDirtyChunks", "UpdateTotal",
            "LateCloudsRain", "LateRecipePreview", "OnGUI", "OutsideScripts(Render/Phys/Editor)"
        };
        private readonly double[] _profAccumMs = new double[ProfSlotCount];
        private readonly double[] _profMaxMs = new double[ProfSlotCount];
        private const int ProfMoveSubCount = 13;
        private static readonly string[] ProfMoveSubNames =
        {
            "M0_RadialWheel", "M1_BlueprintStep", "M2_BindSurfaceObbs", "M3_PlankGridPreview",
            "M4_TimberPreview", "M5_HandAssembly", "M6_TimberBridgeTick", "M7_CharPhysics",
            "M8_TimberPlayerCol", "M9_DoorScaffoldCol", "M10_SmokeAirflow", "M11_ThermalShelter",
            "M12_OxygenTail"
        };
        private readonly double[] _profMoveSubAccumMs = new double[ProfMoveSubCount];
        private readonly double[] _profMoveSubMaxMs = new double[ProfMoveSubCount];
        private const int ProfHolsterSubCount = 6;
        private static readonly string[] ProfHolsterSubNames =
        {
            "H0_HolsterInteract", "H1_MiningAim", "H2_StationsStep",
            "H3_LooseBuildStep", "H4_MiningExec", "H5_ScoopAndDrops"
        };
        private readonly double[] _profHolsterSubAccumMs = new double[ProfHolsterSubCount];
        private readonly double[] _profHolsterSubMaxMs = new double[ProfHolsterSubCount];
        private string _profCachedSceneRenderBreakdown = string.Empty;
        private int _profLastSceneBreakdownPieces = -1;
        private readonly System.Text.StringBuilder _profSb = new(4096);
        private int _profFrames;
        private int _profDumpCount;
        private double _profFrameDtAccumMs;
        private double _profFrameDtMaxMs;
        private double _profPrevUpdateMs;
        private double _profLateCloudsThisFrameMs;
        private double _profLateRecipeThisFrameMs;
        private double _profOnGuiThisFrameMs;
        private int _profLastGen0;
        private int _profLastGen1;
        private int _profLastGen2;
        public static string LastPerfProfileReport { get; private set; } = string.Empty;
        public static double LastAvgFrameMs { get; private set; }
        public static double LastAvgFps { get; private set; }

        private sealed class RuntimeSettlementBridgeSink : ISettlementPhysicalSink, ISettlementUnloadSink
        {
            private readonly Stage1InteractivePlayController _owner;
            public RuntimeSettlementBridgeSink(Stage1InteractivePlayController owner) => _owner = owner;

            public int AllocateStructureIslandId() => _owner._rigidTimberBridge.AllocateStructureIslandId();

            public int SpawnAnchoredCylinderPiece(
                RigidTimberPieceKind kind,
                TimberWoodSpecies species,
                float lengthM,
                float diameterM,
                SysVec3 worldPos,
                System.Numerics.Quaternion worldRot,
                int islandId,
                byte materialId,
                float postEmbedDepthM = 0f,
                bool hasStoneCollar = false)
            {
                return _owner._rigidTimberBridge.SpawnAnchoredCylinderPiece(
                    kind,
                    species,
                    lengthM,
                    diameterM,
                    new Vector3(worldPos.X, worldPos.Y, worldPos.Z),
                    new Quaternion(worldRot.X, worldRot.Y, worldRot.Z, worldRot.W),
                    islandId,
                    materialId,
                    _owner.SharedVoxelMaterial,
                    postEmbedDepthM,
                    hasStoneCollar);
            }

            public int SpawnAnchoredBoxPiece(
                RigidTimberPieceKind kind,
                TimberWoodSpecies species,
                SysVec3 fullSize,
                SysVec3 worldPos,
                System.Numerics.Quaternion worldRot,
                int islandId,
                byte materialId,
                int visibleNailPairs = 0)
            {
                return _owner._rigidTimberBridge.SpawnAnchoredBoxPiece(
                    kind,
                    species,
                    new Vector3(fullSize.X, fullSize.Y, fullSize.Z),
                    new Vector3(worldPos.X, worldPos.Y, worldPos.Z),
                    new Quaternion(worldRot.X, worldRot.Y, worldRot.Z, worldRot.W),
                    islandId,
                    materialId,
                    _owner.SharedVoxelMaterial,
                    visibleNailPairs);
            }

            public void SpawnStructuralBond(
                int pieceIdxA,
                int pieceIdxB,
                TimberJoineryKind joinery,
                float contactDiameterM,
                SysVec3 worldContactPos,
                bool isLoadBearingVerticalOrSeat = true)
            {
                _owner._rigidTimberBridge.SpawnStructuralBond(
                    pieceIdxA,
                    pieceIdxB,
                    joinery,
                    contactDiameterM,
                    new Vector3(worldContactPos.X, worldContactPos.Y, worldContactPos.Z),
                    isLoadBearingVerticalOrSeat
                        ? StructuralBondLoadRole.LoadBearingVerticalOrSeat
                        : StructuralBondLoadRole.LateralStitchOnly);
            }

            public void SpawnInteriorFixture(in SettlementFixtureSpawnSpec fixture)
            {
                _owner._timberInteriorCtrl.SpawnSettlementFixtureDirect(
                    fixture.Kind,
                    new Vector3(fixture.WorldPosition.X, fixture.WorldPosition.Y, fixture.WorldPosition.Z),
                    fixture.YawDegrees,
                    _owner.SharedVoxelMaterial);
            }

            public int UnloadSettlementIsland(ulong siteKey, int islandId)
            {
                return _owner._rigidTimberBridge.UnloadSettlementIsland(islandId);
            }

            public int UnloadSettlementChunk(int cx, int cz)
            {
                return _owner._rigidTimberBridge.UnloadSettlementChunk(cx, cz);
            }

            public void RebuildIslandEquilibrium()
            {
                _owner._rigidTimberBridge.RebuildIslandEquilibrium(_owner._worldChunks);
            }
        }

        // Ilke 6: Opsiyonel coklu kalas/saz sira onizleme oturumu ([Tab] veya [V] -> [Enter] onay / [ESC] iptal)
        private readonly OptionalPlankGridPreviewSession _optionalPlankPreview = new();
        private readonly OptionalPlankGhostSlot[] _confirmedPlankSlotScratch = new OptionalPlankGhostSlot[OptionalPlankGridPreviewSession.MaxGhostSlots];
        private readonly List<GameObject> _optionalPlankGhostGos = new(32);
        private Material? _optionalPlankGhostMat;
        private float _optionalPlankRowWidthM = 1.92f;
        private float _optionalPlankSpanLenM = 2.20f;
        private float _optionalPlankYawOffsetDeg;

        // DU-02: Kagir sira ve toplu beton dokum hizli yardim oturumu ([Tab]/[V] -> [Enter] onay / [ESC] iptal)
        private readonly CourseAssistPreviewSession _courseAssistPreview = new();
        private readonly CourseAssistGhostSlot[] _confirmedCourseSlotScratch = new CourseAssistGhostSlot[CourseAssistPreviewSession.MaxGhostSlots];
        private readonly List<GameObject> _courseAssistGhostGos = new(32);
        private Material? _courseAssistGhostMat;
        private int _courseAssistBlockCount = 6;
        private float _courseAssistYawOffsetDeg;
        private byte _selectedWallPaintColorId; // 0 = Siva/Badana, 1..8 = PlasterPaintWhite..PlasterPaintBurgundy
        private int _pendingEarlyStripPieceIdx = -1;
        private float _pendingEarlyStripExpiresAt = -1f;
        private int _freeMasonryMortarChargesRemaining;
        private RoofStylePreset? _pendingF2RoofOverride;
        private int _f2PreviewOpenedFrame = -1;

        private enum F2BuildingPresetSchool : byte
        {
            LogPostAndFill = 0,
            LogCabinNotched = 1,
            StoneMasonry = 2,
            ReinforcedConcrete = 3,
            SteelFrame = 4
        }

        // [F2] Ev Asamalari hayalet onizleme -> [Enter]/Sol Tik onay gecidi ([Shift+F2] & testler dogrudan uygular)
        private bool _hasPendingF2StagePreview;
        private int _pendingF2StageNumber;
        private F2BuildingPresetSchool _pendingF2BuildingSchool = F2BuildingPresetSchool.LogPostAndFill;
        private string _lastTimberPreviewHudHint = string.Empty;
        private bool _timberPreviewConsumedClickThisFrame;
        private bool _cartConsumedKeyQThisFrame;
        private bool _stationOrBuildConsumedClickThisFrame;
        public enum SoilPlacementMode : byte
        {
            FlushLevelWithGround = 0, // Cukuru cevre zeminle duz kapat (tumsek yapmaz)
            NaturalMound = 1,         // Serbest tepecik / set yigma
            SlopeBlend = 2,           // Egimli yamac / rampa doldurma
            LooseClod = 3             // Serbest 3B topak birak
        }

        private SoilPlacementMode _soilPlacementMode = SoilPlacementMode.NaturalMound;
        private bool _suppressCartHoldUntilReleaseE;
        private GameObject? _soilVoxelGhostGo;
        private Material? _soilVoxelGhostMat;
        private bool _soilVoxelGhostLastValid;
        private bool _soilVoxelGhostHasColor;
        private readonly UnifiedRadialWheelController _unifiedRadialWheel = new();
        private bool _unifiedRadialWheelWired;
        private uint _nextValidatedStationId = 1u;
        private readonly Stage1WindmillController _windmillCtrl = new();
        private readonly Stage1ArticulatedRigAnimator _rigAnimator = new();
        private static readonly Func<int, byte, Mesh?> ResolveArmorSlotGlbMeshCached = static (hitZoneIndex, tier) =>
            GlbHierarchyLoader.LoadArmorSlotMeshCached(GlbHierarchyLoader.ResolveArmorSlotGlbFileName(hitZoneIndex, tier));
        private readonly Stage1DirectionalCombatBridge _combatBridge = new();
        private readonly Stage1CreatureSimulationBridge _creatureBridge = new();
        private readonly Stage1CaveAcousticTelegraphController _caveAcousticTelegraphCtrl = new Stage1CaveAcousticTelegraphController();
        private readonly Stage1CombatFeedbackAndArenaBridge _feedbackArenaBridge = new();
        private readonly Stage1EscapeMenuAndSettingsController _escapeMenuCtrl = new();
        private readonly Stage1SurvivalRecipeBookUi _recipeBookUi = new Stage1SurvivalRecipeBookUi();
        private readonly InGameModStudioController _modStudioCtrl = new InGameModStudioController();
        private readonly EnclosedOxygenFloodFillSystem _oxygenSystem = new();
        private readonly ThermalAndBiologySystem _thermalSystem = new();
        private readonly SeasonAndWeatherSystem _seasonWeatherSystem = new();
        private readonly ChunkSnappedFloatingOriginSystem _floatingOriginSystem = new();
        private readonly RegionalAtmosphereSimulationSystem _regionalAtmosphereSystem = new(StratocraftFloatingIslandWorldGen.ActiveWorldSeed);
        private readonly WaterCycleAndEvaporationSystem _waterCycleSystem = new();
        private readonly ChunkSalinityBitset _salinityBitset = new();
        private readonly KarstHydrologyAndAquiferSystem _karstAquiferSystem = new();
        private readonly ConvectiveLightningAndRodSystem _convectiveLightningSystem = new();
        private readonly SnowAccumulationAndMeltSystem _snowSystem = new();
        private readonly Stage1AtmosphereCloudAndRainRenderer _cloudAndRainRenderer = new();
        private readonly PlacedWeatherInstrumentsSystem _placedWeatherInstruments = new();
        private VoxelSolidProbeDelegate? _isWorldVoxelSolidCached;
        private LocalWindSample3D _currentPlayerLocalWind3D;
        private System.Numerics.Vector3 _currentPlayerWindDragForceN;
        private byte _currentWindBeaufortScale;
        private float _lastPlayerSnowColumnSweMm;
        private readonly AtmosphereAoiCellSample[] _aoiCurrentWindow81 = new AtmosphereAoiCellSample[AtmosphereAoiSyncPacket.AoiCellCount];
        private readonly AtmosphereAoiCellSample[] _aoiClientBaseline81 = new AtmosphereAoiCellSample[AtmosphereAoiSyncPacket.AoiCellCount];
        private readonly byte[] _aoiWirePacketBuffer = new byte[AtmosphereAoiSyncPacket.MaxWirePacketBytes];
        private readonly CloudCellRenderSample[] _cloudRenderSamplesScratch = new CloudCellRenderSample[AtmosphereAoiSyncPacket.AoiCellCount];
        private readonly OpenRainContainerRecord[] _openRainContainersScratch = new OpenRainContainerRecord[16];
        private int _activeOpenContainerCount = 2;
        private bool _hasValidAoiBaseline;
        private uint _atmosphereNetTickCounter;
        private int _lastAoiPacketBytes;
        private double _totalSimulatedGameSeconds = 8.5 * 3600.0;
        private SolarEphemState _currentSolarEphem;
        private AtmosphereCellState _currentPlayerAtmosphereCell;
        private AtmosphereCycleTelemetry _currentAtmosphereTelemetry;
        private BiomeVisualProfile _smoothedBiomeProfile = BiomeVisualPaletteCatalog.EmeraldSunForestProfile;
        private bool _hasInitializedBiomeProfile;
        private float _lastCloudVisualBaseY = Stage1AtmosphereCloudAndRainRenderer.DefaultCloudBaseWorldY;
        private float _lastCloudVisualTopY = Stage1AtmosphereCloudAndRainRenderer.DefaultCloudTopWorldY;
        private float _currentCloudImmersion01;
        private Light? _directionalSunLight;
        private readonly Stage1SkyDayNightController _skyDayNightCtrl = new Stage1SkyDayNightController();
        private readonly Stage1RecipeBookPreviewRenderer _recipeBookPreviewRenderer = new Stage1RecipeBookPreviewRenderer();
        private readonly float[] _aoiRenderWater81 = new float[81];
        private readonly float[] _aoiRenderPrecip81 = new float[81];
        private float _hydrologyStepTimer;
        private float _hydrologyAccumGameSeconds;
        private float _hydrologyAccumRealSeconds;
        private float _lastMaxWindmillOmega;
        private int _testWeatherOverrideMode; // 0=Auto, 1=Rain, 2=Storm, 3=Snow, 4=Blizzard, 5=Clear
        private float _pendingThunderTimerSec = -1.0f;
        private float _pendingThunderDistanceMeters;
        private float _lightningSkyFlashIntensity01;
        private float _playerUnderRoof01;
        private GameObject? _lightningBoltGo;
        private LineRenderer? _lightningBoltLine;
        private GameObject? _lightningSparkGo;
        private LineRenderer? _lightningSparkLine;
        private Material? _lightningBoltMat;
        private float _lightningBoltRemainingSec;
        private float _lightningSparkRemainingSec;
        private readonly Vector3[] _lightningBoltPoints = new Vector3[8];
        private readonly Vector3[] _lightningSparkPoints = new Vector3[6];
        private AudioSource? _weatherAudioSource;
        private AudioClip? _thunderRumbleClip;
        private CampfireStationData _openSkyCampfireRainState;
        private BloomeryFurnaceState _openSkyBloomeryRainState;
        private readonly List<PlacedWeatherInstrumentVisualEntry> _weatherInstrumentVisuals = new(32);
        private Transform? _weatherInstrumentsContainer;
        private PrimitiveCraftOutputId _heldWeatherInstrumentForPlacement = PrimitiveCraftOutputId.None;
        private PhysicalItemShapeDna _heldWeatherInstrumentDna;
        [NonSerialized] private GUIStyle? _timeScaleBadgeStyle;
        [NonSerialized] private GUIStyle? _weatherInstrumentBannerBoxStyle;
        [NonSerialized] private GUIStyle? _weatherInstrumentBannerTitleStyle;
        [NonSerialized] private GUIStyle? _weatherInstrumentBannerSubStyle;
        private string _cachedCalendarHudLine = string.Empty;
        private string _cachedTimeScaleBadgeText = string.Empty;
        private string _cachedWaveABadgeText = string.Empty;
        private float _waveAVitalsProbeNextSampleTime;
        // Faz A.4 & A.5: Yatak SpawnPoint, 0 HP Olum Ekrani ve Tatli Su Icme durumu
        private readonly BedSpawnPointService _bedSpawnService = new();
        private bool _isPlayerDeathScreenOpen;
        private bool _isBodyInspectMode;
        private float _bodyInspectOrbitYawOffset = 158f;
        private int _hoveredBodyArmorSlot = -1;
        private string _lastDeathReasonText = "Ağır Yaralanma / Kanama";
        private float _freshwaterDrinkCooldownSec;
        private Vector3 _initialWorldSpawnPos;
        private bool _hasCapturedInitialSpawnPos;
        private float _lastCachedTimeScaleVal = -1.0f;

        // R1 (F3/F4): 0-GC Update/OnGUI caches, crosshair scan state, and F3 right-panel bottom Y
        private Action? _toggleBackpackMatCallbackCached;
        private Action? _saveAllChunksCached;
        private Action? _loadAllChunksCached;
        private readonly GUIContent _mainHudGuiContent = new();
        private readonly GUIContent _rightHudGuiContent = new();
        private string? _lastCalcLeftHudStr;
        private string? _lastCalcRightHudStr;
        private float _lastCalcLeftHudW;
        private float _lastCalcRightHudW;
        private int _lastCalcLeftHudFontSz = -1;
        private int _lastCalcRightHudFontSz = -1;
        private float _cachedLeftHudHeight = 148f;
        private float _cachedRightHudHeight = 104f;
        private float _cachedF3RightPanelBottomY;

        private const string CreativeBannerFlyingText =
            "★ [F4 YARATICI MOD: ∞ CAN/EP | 🕊️ UÇUŞ AKTİF ([Space]/[Ctrl]) | [C] Kristal | [Tab] Katalog] ★";
        private const string CreativeBannerWalkingText =
            "★ [F4 YARATICI MOD: ∞ CAN/EP | Çift [Space]: Uç | [C] Kristal | [Tab] Katalog] ★";
        private const string PromptBushBerries = "[Sol Tık / E] Böğürtlenli Yabani Çalı Topla";
        private const string PromptBushDryDesert = "[Sol Tık / E] Kuru Çöl Çalısı Topla";
        private const string PromptBushSwampReed = "[Sol Tık / E] Bataklık Sazlığı Topla";
        private const string PromptBushWild = "[Sol Tık / E] Yabani Çalı Topla";
        private const string PromptKnapGroundStone = "🪨 [R] Çakmaktaşı ile Kayayı Yont";
        private const string WeatherHeldLine2Text = "Zemine veya duvara bakıp [Sağ Tık] ile yerleştirin";

        private enum CrosshairPromptKind : byte
        {
            None = 0,
            HandScoop = 1,
            WorldDrop = 2,
            PlayerDrop = 3,
            Bush = 4,
            GroundStone = 5,
            QuartzFeed = 6
        }

        private enum WeatherPromptMode : byte
        {
            None = 0,
            Placed = 1,
            Held = 2
        }

        private int _lastReticleEdgePct = -1;
        private string _cachedSwingReticleString = "✦ (0%)";
        private int _lastBleedOutTenths = -1;
        private string _cachedBleedOutBoxText = string.Empty;
        private byte _lastThermalAlertKind; // 0=none, 1=freeze, 2=heat
        private int _lastThermalCoreTenths = int.MinValue;
        private int _lastThermalAmbTenths = int.MinValue;
        private string _cachedThermalAlertText = string.Empty;

        private int _cachedAimedDroppedWorldItemIdx = -1;
        private int _cachedAimedPlayerDroppedItemIdx = -1;
        private int _cachedAimedBushIdx = -1;
        private int _cachedAimedWeatherInstrumentIdx = -1;

        private CrosshairPromptKind _lastPromptKind = CrosshairPromptKind.None;
        private int _lastPromptScalarA = int.MinValue;
        private bool _lastPromptHasGroundStone;
        private string _lastPromptLabel = string.Empty;
        private string _cachedInteractionPromptString = string.Empty;
        private bool _wsHudVisible;
        private string _wsHudTitle = string.Empty;
        private string _wsHudDetail = string.Empty;
        private string _wsHudControls = string.Empty;
        private GUIStyle? _wsHudBoxStyle;
        private GUIStyle? _wsHudTitleStyle;
        private GUIStyle? _wsHudDetailStyle;
        private GUIStyle? _wsHudCtrlStyle;

        private WeatherPromptMode _lastWeatherMode = WeatherPromptMode.None;
        private uint _lastWeatherInstId;
        private PrimitiveCraftOutputId _lastWeatherKind = PrimitiveCraftOutputId.None;
        private int _lastWeatherQ1 = int.MinValue;
        private int _lastWeatherQ2 = int.MinValue;
        private int _lastWeatherQ3 = int.MinValue;
        private int _lastWeatherQ4 = int.MinValue;
        private byte _lastWeatherB1 = byte.MaxValue;
        private char _lastWeatherC1;
        private string _lastWeatherS1 = string.Empty;
        private string _lastWeatherS2 = string.Empty;
        private string _cachedWeatherLine1 = string.Empty;
        private string _cachedWeatherLine2 = string.Empty;

        public RegionalAtmosphereSimulationSystem RegionalAtmosphereSystem => _regionalAtmosphereSystem;
        public KarstHydrologyAndAquiferSystem KarstAquiferSystem => _karstAquiferSystem;
        public ConvectiveLightningAndRodSystem ConvectiveLightningSystem => _convectiveLightningSystem;
        public Stage1AtmosphereCloudAndRainRenderer CloudAndRainRenderer => _cloudAndRainRenderer;
        public PlacedWeatherInstrumentsSystem PlacedWeatherInstruments => _placedWeatherInstruments;
        public SolarEphemState CurrentSolarEphem => _currentSolarEphem;
        public ActiveChunkFluidKinematicsPool FluidKinematicsPool => _fluidKinematicsPool;
        public Stage1WindmillController WindmillController => _windmillCtrl;
        public SnowAccumulationAndMeltSystem SnowSystem => _snowSystem;
        public LocalWindSample3D CurrentPlayerLocalWind3D => _currentPlayerLocalWind3D;

        private sealed class PlacedWeatherInstrumentVisualEntry
        {
            public uint InstanceId;
            public PrimitiveCraftOutputId OutputKind;
            public GameObject RootGo = null!;
            public MeshFilter MainMf = null!;
            public Transform? RotatingVanePivot;
            public Transform? RotatingCupsPivot;
            public Transform? RotatingNeedlePivot;
            public byte LastRenderedStageByte;
            public byte LastRenderedTempByte;
        }
        private RegionFileStore? _regionStore;
        private SqliteTelemetryLogger? _telemetryLogger;
        private VoxelChunkComponent? _oxygenScratchChunk;
        private Transform? _chunkContainerParent;
        private Material? _sharedFluidMaterial;
        private bool _isFirstPersonMode = true;
        private bool _isUserProneToggled;
        private bool _showDebugHudText = false;
        private bool _showAllHud = true;
        private int _playerDismembermentTestStep;
        private int _thermalTestMode; // 0: Dogal Biyom Iklimi, 1: -28C Dondurucu Kis Firtinasi (Usume Testi), 2: +68C Volkanik Sicak Dalgasi
        private int _biomeTeleportIndex;
        private float _cameraYaw, _cameraPitch, _pitchBeforeBackpack, _oxygenSampleTimer;
        private float _ambientTempCelsius = 21.5f;
        private int _lastConnectedAirVoxels = EnclosedOxygenFloodFillSystem.OpenAtmosphereThresholdVoxels;
        private Vector3 _weaponBaseLocalPos = new Vector3(0.32f, -0.24f, 0.52f);
        private Quaternion _weaponBaseLocalRot = Quaternion.Euler(18f, -14f, -10f);
        [NonSerialized] private GUIStyle? _hudBoxStyle, _hudRightBoxStyle, _crosshairStyle, _tooltipStyle, _hotbarStyle, _thermalAlertStyle, _interactionPromptStyle;
        [NonSerialized] private GUIStyle? _deathTitleStyle, _deathBodyStyle, _bleedCardStyle;
        [NonSerialized] private Texture2D? _hudBackdropTex, _bleedCardTex, _deathCardTex;
        private readonly List<(int cx, int cz)> _chunksToUnloadScratch = new(32);
        private readonly HashSet<(int cx, int cz)> _spawnedForageChunks = new();
        private readonly HashSet<(int cx, int cz)> _spawnedBushChunks = new();
        private readonly List<WorldBushInstance> _worldBushes = new(96);
        private Transform? _worldFloraContainer;
        private readonly List<Vector3Int> _placedThermalStations = new(16);

        private sealed class WorldBushInstance
        {
            public GameObject? RootGo;
            public MeshFilter? MeshFilter;
            public Vector3 WorldCenter;
            public PhysicalItemShapeDna ShapeDna;
            public int ChunkX;
            public int ChunkZ;
            public byte SubMaterialId;
            public bool HasBerries;
            public bool IsDryDesert;
            public bool IsSwampReed;
            public bool IsHarvested;
        }

        private static MicroVoxelPool4096?[] EnsureAndResetChunkMicroPools(MicroVoxelPool4096?[]? existing)
        {
            if (existing == null || existing.Length != SubChunkCountY)
            {
                return new MicroVoxelPool4096?[SubChunkCountY];
            }
            Array.Clear(existing, 0, existing.Length);
            return existing;
        }

        /// <summary>
        /// Chunk voksel, akiskan ve 16 dikey alt-chunk MicroVoxelPool4096?[16] verisini tek noktadan uretir.
        /// v-integrator birlestirmesinde PopulateArchitecturalStructuresForChunk(..., microPools) dogrudan buradan beslenir.
        /// </summary>
        public static void PopulateChunkVoxelsFluidsAndMicroPools(
            int cx,
            int cz,
            uint[] voxels,
            ushort[] fluids,
            MicroVoxelPool4096?[]? microPools)
        {
            if (microPools != null)
            {
                Array.Clear(microPools, 0, microPools.Length);
            }
            StratocraftFloatingIslandWorldGen.PopulateVolumetricFloatingIslandChunkInto(
                cx, cz, voxels, fluids, microPools: microPools);
        }

        /// <summary>Sahnedeki bir voksel chunk'ini canli CSG, Domino, MicroVoxelPool4096 ve .sregion sistemlerine kaydeder.</summary>
        public void RegisterEditableChunk(
            Vector2Int chunkCoord, uint[] voxels65536, MeshFilter mf, MeshCollider mc,
            ushort[]? fluids65536 = null, MeshFilter? fluidMf = null,
            MicroVoxelPool4096?[]? microPools = null)
        {
            var key = (chunkCoord.x, chunkCoord.y);
            _worldChunks[key] = voxels65536; _chunkMeshFilters[key] = mf; _chunkColliders[key] = mc;
            if (microPools != null)
            {
                _worldMicroPools[key] = microPools;
            }
            else if (!_worldMicroPools.ContainsKey(key))
            {
                _worldMicroPools[key] = new MicroVoxelPool4096?[SubChunkCountY];
            }
            if (mf != null && mf.TryGetComponent<MeshRenderer>(out var mr)) _chunkMeshRenderers[key] = mr;
            RebuildChunkSkyOcclusionMap(key.x, key.y, voxels65536);
            if (fluids65536 != null)
            {
                _fluidChunks[key] = fluids65536;
                SeedCoastalOceanSalinityIfApplicable(key.x, key.y, fluids65536);
                CaveChamberHydrologyEvaluation karstEval = KarstHydrologyAndAquiferSystem.EvaluateCaveChamberHydrology(
                    key.x * 16 + 8,
                    key.y * 16 + 8,
                    StratocraftFloatingIslandWorldGen.ActiveWorldSeed);
                _karstAquiferSystem.RegisterBasinFromChunkFluids(
                    key.x,
                    key.y,
                    fluids65536,
                    karstEval.IsImpermeableDryRoof,
                    karstEval.OverburdenPermeability01,
                    karstEval.HasMajorKarstAquiferLake);
            }
            if (fluidMf != null)
            {
                _fluidMeshFilters[key] = fluidMf;
                if (fluidMf.TryGetComponent<MeshRenderer>(out var fmr)) _fluidMeshRenderers[key] = fmr;
            }
            _organicTreeCanopySystem.SpawnOrSyncChunkTrees(key.x, key.y, SharedVoxelMaterial, _worldChunks);
        }

        private void RebuildChunkSkyOcclusionMap(int cx, int cz, uint[] voxels)
        {
            if (voxels == null) return;
            if (!_skyOcclusionMaps.TryGetValue((cx, cz), out ChunkSkyOcclusionMap256? skyMap) || skyMap == null)
            {
                skyMap = _skyOcclusionPool.Count > 0 ? _skyOcclusionPool.Pop() : new ChunkSkyOcclusionMap256();
                _skyOcclusionMaps[(cx, cz)] = skyMap;
            }
            int sliceLen = Math.Min(voxels.Length, 16 * MaxEditableVoxelY * 16);
            skyMap.RebuildAllColumns(voxels.AsSpan(0, sliceLen));
        }

        private static float SampleHorizonSurfaceHeight(int wx, int wz)
            => StratocraftFloatingIslandWorldGen.SampleIslandTopSurfaceY(wx, wz);

        private bool IsChunkLoadedPredicate(int cx, int cz) => _worldChunks.ContainsKey((cx, cz));
        private bool IsTerrainChunkLoadedTuplePredicate((int cx, int cz) coord) => _worldChunks.ContainsKey(coord);
        private bool IsChunkLoadedOrInFlightPredicate(int cx, int cz) => _worldChunks.ContainsKey((cx, cz)) || _inFlightStreamCoords.Contains((cx, cz));
        private bool IsChunkInFlightPredicate(int cx, int cz) => _inFlightDistantMeshKeys.Contains((cx, cz)) || _inFlightStreamCoords.Contains((cx, cz));

        private void MarkChunkDirtyFlag((int cx, int cz) key, ChunkDirtyFlags flag)
        {
            if (flag == ChunkDirtyFlags.None || !_worldChunks.ContainsKey(key)) return;
            if (_chunkDirtyFlags.TryGetValue(key, out ChunkDirtyFlags prev))
            {
                _chunkDirtyFlags[key] = prev | flag;
            }
            else
            {
                _chunkDirtyFlags[key] = flag;
            }
        }

        private Vector2 ResolveCameraForward2D()
        {
            Transform src = PlayerCamera != null ? PlayerCamera.transform : transform;
            Vector3 f = src.forward;
            Vector2 f2 = new Vector2(f.x, f.z);
            return f2.sqrMagnitude > 0.0001f ? f2.normalized : Vector2.up;
        }

        private ViewConeConfig BuildActiveViewConeConfig()
        {
            float vFov = PlayerCamera != null ? PlayerCamera.fieldOfView : Stage1GameSettings.CameraFieldOfView;
            float aspect = PlayerCamera != null && PlayerCamera.aspect > 0.5f ? PlayerCamera.aspect : (16.0f / 9.0f);
            return ViewConeConfig.CreateDefault(
                activeOuterRadiusChunks: ActiveChunkRadius,
                verticalFovDegrees: vFov,
                aspectRatio: aspect,
                protectOriginWorkshopCore: true);
        }

        private void SeedCoastalOceanSalinityIfApplicable(int cx, int cz, ushort[] fluids)
        {
            int seaLevelY = (int)StratocraftFloatingIslandWorldGen.DefaultSurfaceBaseY - 6;
            float centerX = cx * 16f + 8f;
            float centerZ = cz * 16f + 8f;
            if (StratocraftFloatingIslandWorldGen.SampleIslandTopSurfaceY(centerX, centerZ) > seaLevelY + 1.5f)
            {
                return;
            }

            _skyOcclusionMaps.TryGetValue((cx, cz), out ChunkSkyOcclusionMap256? skyMap);
            int minOceanY = Math.Max(1, seaLevelY - 14);
            int maxOceanY = Math.Min(seaLevelY, (fluids.Length >> 8) - 1);
            for (int lz = 0; lz < 16; lz++)
            {
                for (int lx = 0; lx < 16; lx++)
                {
                    if (skyMap != null && !skyMap.HasOpenSkyAbove(lx, maxOceanY, lz))
                    {
                        continue;
                    }

                    int col = (lz << 4) | lx;
                    // Paket 4B.2 SeaLevelY (90.000m) Duzlemi: Sig sahil y=90'da, derin deniz y=89'da biter; ikisini de tohumla!
                    int startY = maxOceanY;
                    ushort topRaw = fluids[(startY << 8) | col];
                    if ((topRaw & 0xFFu) == 0u && startY > minOceanY)
                    {
                        startY = maxOceanY - 1;
                        topRaw = fluids[(startY << 8) | col];
                    }

                    if ((topRaw & 0xFFu) == 0u || ((topRaw >> 8) & 0x03u) != (uint)FluidType.Water)
                    {
                        continue;
                    }

                    for (int y = startY; y >= minOceanY; y--)
                    {
                        int idx = (y << 8) | col;
                        ushort raw = fluids[idx];
                        if ((raw & 0xFFu) == 0u || ((raw >> 8) & 0x03u) != (uint)FluidType.Water)
                        {
                            break;
                        }
                        _salinityBitset.SetSaltWaterFlat(cx, cz, idx, true);
                    }
                }
            }
        }

        /// <summary>Kazi, insa veya yikim olan bir chunk'i ve 8 komsusunu aktif akiskan simulasyon kumesine (_activeFluidChunks) uyandirir.</summary>
        public void WakeChunkAndNeighborsFluid((int cx, int cz) key)
        {
            for (int dz = -1; dz <= 1; dz++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    WakeSingleFluidChunk((key.cx + dx, key.cz + dz));
                }
            }
        }

        private void WakeSingleFluidChunk((int cx, int cz) k)
        {
            if (_worldChunks.ContainsKey(k))
            {
                _activeFluidChunks.Add(k);
                _fluidSystem.InvalidateChunkActivityMask(k.cx, k.cz);
            }
        }

        public static void WakeFluidChunkAndNeighborsStatic(int cx, int cz)
        {
            _activeInstance?.WakeChunkAndNeighborsFluid((cx, cz));
        }

        public static void RecordFluidFlaskEventStatic(string actionTag, int wx, int wy, int wz, int deltaMass)
        {
            _activeInstance?.RecordFluidFlaskEventInternal(actionTag, wx, wy, wz, deltaMass);
        }

        private void RecordFluidFlaskEventInternal(string actionTag, int wx, int wy, int wz, int deltaMass)
        {
            int cx = wx >= 0 ? (wx >> 4) : -(((-wx) + 15) >> 4);
            int cz = wz >= 0 ? (wz >> 4) : -(((-wz) + 15) >> 4);
            MarkChunkDirtyFlag((cx, cz), ChunkDirtyFlags.PlayerFluid);
            if (FluidDeepDiagnosticProbe.Enabled)
            {
                FluidDeepDiagnosticProbe.SetWatchCenter(wx, wy, wz, 4);
            }
            if (!_fluidTraceRecorder.IsEnabled) return;
            bool hasRenderer = _fluidMeshFilters.TryGetValue((cx, cz), out MeshFilter? fmf) && fmf != null;
            int builtVerts = (fmf != null && fmf.sharedMesh != null) ? fmf.sharedMesh.vertexCount : 0;

            long chunkTotalMass = 0;
            if (_fluidChunks.TryGetValue((cx, cz), out ushort[]? fluids) && fluids != null)
            {
                int limit = Mathf.Min(16 * MaxEditableVoxelY * 16, fluids.Length);
                for (int i = 256; i < limit; i++)
                {
                    if (fluids[i] != 0) chunkTotalMass += new FluidCell16(fluids[i]).Mass;
                }
            }

            _fluidTraceRecorder.RecordInteractionEvent(
                Path.Combine(Directory.GetCurrentDirectory(), "Logs"),
                actionTag,
                wx,
                wy,
                wz,
                cx,
                cz,
                deltaMass,
                chunkTotalMass,
                hasRenderer,
                builtVerts);
        }

        private MeshFilter EnsureChunkFluidSurfaceChild(GameObject chunkGo, int cx, int cz, Material? fallbackFluidMat)
        {
            var childMf = chunkGo.GetComponentsInChildren<MeshFilter>(true);
            for (int c = 0; c < childMf.Length; c++)
            {
                if (childMf[c].gameObject != chunkGo &&
                    childMf[c].gameObject.name.StartsWith("FluidSurface_", StringComparison.Ordinal))
                {
                    MeshFilter existingMf = childMf[c];
                    if (existingMf.TryGetComponent<MeshRenderer>(out var existingMr))
                    {
                        if (_sharedFluidMaterial == null && existingMr.sharedMaterial != null && existingMr.sharedMaterial != SharedVoxelMaterial)
                        {
                            _sharedFluidMaterial = existingMr.sharedMaterial;
                        }
                        else if (existingMr.sharedMaterial == null || existingMr.sharedMaterial == SharedVoxelMaterial)
                        {
                            Material? resolved = fallbackFluidMat != null ? fallbackFluidMat : ResolveFluidSurfaceMaterial();
                            if (resolved != null) existingMr.sharedMaterial = resolved;
                        }
                    }
                    return existingMf;
                }
            }

            GameObject fluidGo = new GameObject($"FluidSurface_{cx}_{cz}");
            fluidGo.transform.SetParent(chunkGo.transform, false);
            fluidGo.transform.localPosition = Vector3.zero;
            MeshFilter createdMf = fluidGo.AddComponent<MeshFilter>();
            MeshRenderer createdMr = fluidGo.AddComponent<MeshRenderer>();
            createdMr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            Material? matToUse = fallbackFluidMat != null ? fallbackFluidMat : ResolveFluidSurfaceMaterial();
            if (matToUse != null) createdMr.sharedMaterial = matToUse;
            createdMr.enabled = false;
            return createdMf;
        }

        /// <summary>
        /// Bir voksel (wx, wy, wz) kirildiginda, konuldugunda veya hasar aldiginda YALNIZCA ilgili
        /// 16x16x16 Kubik Alt-Chunk dilimini (subY = wy &gt;&gt; 4) kirli isaretler (10x daha hizli kismi orme!).
        /// Ayrica ChunkSkyOcclusionMap256 ve SnowAccumulationAndMeltSystem sutun durumunu O(1) gunceller.
        /// </summary>
        public static void NotifyWorldVoxelEdited(int cx, int cz, int wy, int lx, int lz, bool includeNeighbors = true, bool checkTreeFell = true)
        {
            if (_activeInstance == null) return;
            _activeInstance.MarkSubChunkDirtyInternal(cx, cz, wy, lx, lz, includeNeighbors, checkTreeFell);
        }

        private void MarkSubChunkDirtyInternal(int cx, int cz, int wy, int lx, int lz, bool includeNeighbors, bool checkTreeFell = true)
        {
            MarkChunkDirtyFlag((cx, cz), ChunkDirtyFlags.Terrain);
            int subY = Mathf.Clamp(wy >> 4, 0, SubChunkCountY - 1);
            ushort mask = (ushort)(1 << subY);
            int localSubY = wy & 15;
            if (localSubY <= 1 && subY > 0) mask |= (ushort)(1 << (subY - 1));
            if (localSubY >= 14 && subY + 1 < SubChunkCountY) mask |= (ushort)(1 << (subY + 1));

            if (_worldChunks.TryGetValue((cx, cz), out uint[]? editedVoxels) && editedVoxels != null)
            {
                int sliceLen = Math.Min(editedVoxels.Length, 16 * MaxEditableVoxelY * 16);
                if ((uint)lx < 16u && (uint)lz < 16u && (uint)wy < (uint)MaxEditableVoxelY)
                {
                    int cellIdx = (wy << 8) | (lz << 4) | lx;
                    if ((uint)cellIdx < (uint)editedVoxels.Length)
                    {
                        if (!_skyOcclusionMaps.TryGetValue((cx, cz), out ChunkSkyOcclusionMap256? skyMap) || skyMap == null)
                        {
                            skyMap = new ChunkSkyOcclusionMap256();
                            skyMap.RebuildAllColumns(editedVoxels.AsSpan(0, sliceLen));
                            _skyOcclusionMaps[(cx, cz)] = skyMap;
                        }
                        else
                        {
                            skyMap.UpdateOnCellChanged(editedVoxels.AsSpan(0, sliceLen), lx, wy, lz, editedVoxels[cellIdx]);
                        }

                        if (checkTreeFell && editedVoxels[cellIdx] == 0u)
                        {
                            _organicTreeCanopySystem.NotifyTreeTruncatedOrFelledAt((cx << 4) + lx, wy, (cz << 4) + lz);
                        }
                    }

                    if (_fluidChunks.TryGetValue((cx, cz), out ushort[]? editedFluids) && editedFluids != null)
                    {
                        _snowSystem.OnColumnVoxelEdited(
                            cx,
                            cz,
                            lx,
                            lz,
                            editedVoxels.AsSpan(0, sliceLen),
                            editedFluids.AsSpan(0, Math.Min(editedFluids.Length, sliceLen)),
                            _soilMoistureSystem,
                            MaxEditableVoxelY,
                            out ushort snowDirtyMask);
                        mask |= snowDirtyMask;
                    }
                }
            }

            AddSubChunkDirtyMask((cx, cz), mask);
            if (!includeNeighbors) return;

            bool west = lx <= 1;
            bool east = lx >= 14;
            bool south = lz <= 1;
            bool north = lz >= 14;

            if (west && _worldChunks.ContainsKey((cx - 1, cz))) AddSubChunkDirtyMask((cx - 1, cz), mask);
            if (east && _worldChunks.ContainsKey((cx + 1, cz))) AddSubChunkDirtyMask((cx + 1, cz), mask);
            if (south && _worldChunks.ContainsKey((cx, cz - 1))) AddSubChunkDirtyMask((cx, cz - 1), mask);
            if (north && _worldChunks.ContainsKey((cx, cz + 1))) AddSubChunkDirtyMask((cx, cz + 1), mask);

            // 4-Chunk Kose (Diagonal) Komsu Bildirimi: Kose vokseli (lx <= 1 / >= 14 ve lz <= 1 / >= 14) degistiginde
            // capraz komsunun 18x18 apron kosesi de bu vokseli okudugu icin capraz komsuyu da kirli isaretle!
            if (west && south && _worldChunks.ContainsKey((cx - 1, cz - 1))) AddSubChunkDirtyMask((cx - 1, cz - 1), mask);
            if (east && south && _worldChunks.ContainsKey((cx + 1, cz - 1))) AddSubChunkDirtyMask((cx + 1, cz - 1), mask);
            if (west && north && _worldChunks.ContainsKey((cx - 1, cz + 1))) AddSubChunkDirtyMask((cx - 1, cz + 1), mask);
            if (east && north && _worldChunks.ContainsKey((cx + 1, cz + 1))) AddSubChunkDirtyMask((cx + 1, cz + 1), mask);
        }

        private ChunkSubMeshEntry PopSubMeshEntry()
        {
            ChunkSubMeshEntry entry = _subMeshEntryPool.Count > 0 ? _subMeshEntryPool.Pop() : new ChunkSubMeshEntry();
            entry.ResetAllDirty();
            return entry;
        }

        private void AddSubChunkDirtyMask((int cx, int cz) key, ushort mask)
        {
            if (!_chunkSubMeshCache.TryGetValue(key, out ChunkSubMeshEntry? entry) || entry == null)
            {
                entry = PopSubMeshEntry();
                _chunkSubMeshCache[key] = entry;
            }
            entry.DirtySubChunkMask |= mask;
            if (_worldChunks.ContainsKey(key))
            {
                _dirtyChunks.Add(key);
            }
        }

        private void WakeAllDirtyChunksFluid()
        {
            if (_dirtyFluidChunks.Count == 0) return;
            int pCx = Mathf.FloorToInt(transform.position.x / 16f);
            int pCz = Mathf.FloorToInt(transform.position.z / 16f);
            int wakeRadius = NearPhysicsColliderRadius < 0 ? 4 : (NearPhysicsColliderRadius + 2);
            foreach (var k in _dirtyFluidChunks)
            {
                // Yalnizca oyuncunun yakin cevresindeki (r <= 4) ve henuz aktif olmayan chunk/komsularini uyandir;
                // zaten aktif listede olan chunk'larin 65.536 hucrelik maskesini her kare bosuna gecersiz kilma (AIMD korumasi)!
                if (Mathf.Abs(k.cx - pCx) <= wakeRadius &&
                    Mathf.Abs(k.cz - pCz) <= wakeRadius)
                {
                    for (int dz = -1; dz <= 1; dz++)
                    {
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            (int cx, int cz) nk = (k.cx + dx, k.cz + dz);
                            if (_worldChunks.ContainsKey(nk) && _activeFluidChunks.Add(nk))
                            {
                                _fluidSystem.InvalidateChunkActivityMask(nk.cx, nk.cz);
                            }
                        }
                    }
                }
            }
        }

        /// <summary>Sahnedeki bir yaratigi canli AI, HP, Uzuv Kopmasi ve Sutun Yikma koprusune kaydeder.</summary>
        public void RegisterPatrollingCreature(Transform creatureRoot, Vector3 anchorPos, float phaseOffset, bool isFlyingBoss = false)
            => _creatureBridge.RegisterCreature(creatureRoot, anchorPos, phaseOffset, isFlyingBoss);

        private static void DestroyEditorVillagePreviewIfPresent()
        {
            var prev = GameObject.Find("09_EditorVillagePreviewRoot");
            if (prev != null)
            {
                prev.SetActive(false);
                Destroy(prev);
            }
        }

        private void Awake()
        {
            DestroyEditorVillagePreviewIfPresent();
            GlbVoxelKitTemplateBank.PrewarmOnMainThread();
            EnsureModRegistryAndSurfaceResolverWired();
        }

        private void EnsureModRegistryAndSurfaceResolverWired()
        {
            InitializeModRegistryAndSurfaceResolver();
        }

        private void InitializeModRegistryAndSurfaceResolver()
        {
            if (_modRegistryAndSurfaceWired) return;
            _modRegistryAndSurfaceWired = true;

            var registry = new ModRegistry();
            VanillaCoreCardsBootstrap.RegisterCoreCards(registry);
            registry.Compile();
            ModRegistry.SetShared(registry);

            _timberSurfaceQueryCached ??= TrySampleTimberBridgeSupportForResolver;
            _timberHorizColCached ??= TryResolveTimberBridgeHorizontalForResolver;
            _fixtureSurfaceQueryCached ??= _timberInteriorCtrl.TrySampleHighestFixtureTopNumerics;
            _fixtureHorizColCached ??= _timberInteriorCtrl.TryResolveHorizontalFixtureCollision;
            _structureGenProviderCached ??= ResolveCombinedStructureDirtyGeneration;

            _worldSurfaceResolver.BindWorldChunks(_worldChunks);
            _worldSurfaceResolver.BindSpatialIndex(_rigidTimberBridge.SpatialIndex);
            _worldSurfaceResolver.BindPieces(
                _rigidTimberBridge.RawPiecesBuffer,
                _rigidTimberBridge.ActivePieceCount,
                _rigidTimberBridge.RawPieceRemovedFlags);
            _worldSurfaceResolver.BindExternalCallbacks(
                _timberSurfaceQueryCached,
                _timberHorizColCached,
                _fixtureSurfaceQueryCached,
                _fixtureHorizColCached,
                _structureGenProviderCached);

            _rigidTimberBridge.ActiveIkSequencerRef = _dualHandIkSequencer;
            _rigidTimberBridge.PlayerTransformRef = transform;
            _rigidTimberBridge.InteriorControllerRef = _timberInteriorCtrl;

            _holsterCtrl.WorldSurfaceQuery = _worldSurfaceResolver;
            _miningCtrl.WorldSurfaceQuery = _worldSurfaceResolver;
            _miningCtrl.BoundRigidTimberBridge = _rigidTimberBridge;
            _timberInteriorCtrl.SurfaceQueryRef = _worldSurfaceResolver;
        }

        private int ResolveCombinedStructureDirtyGeneration()
        {
            return _timberInteriorCtrl.FixtureDirtyGeneration
                 + _rigidTimberBridge.StructureDirtyGeneration * 13
                 + _rigidTimberBridge.ActivePieceCount * 7
                 + (_rigidTimberBridge.HasDynamicPieces ? 100000 : 0);
        }

        public int SyncVisibleSettlementsAtFocus(Vector3 focusWorldPos, bool timeSliceSpawns = false)
        {
            _settlementBridgeSink ??= new RuntimeSettlementBridgeSink(this);
            _isTerrainChunkLoadedTupleCached ??= IsTerrainChunkLoadedTuplePredicate;
            SysVec3 focusSysPos = new SysVec3(focusWorldPos.x, focusWorldPos.y, focusWorldPos.z);
            int structGenBefore = _rigidTimberBridge.StructureDirtyGeneration;

            int unloadedSettlements = 0;
            if (!timeSliceSpawns)
            {
                // Start() veya zorunlu senkronizasyonda once 112m disindaki eski binalari bosalt ki
                // Phase 2 HLOD siluet listesi eksiksiz ve 112m fiziksel menzille %100 tutarli olsun.
                unloadedSettlements = _settlementSpawner.UnloadSettlementsBeyondRadius(
                    focusSysPos,
                    UnifiedSettlementStructureSpawner.DefaultUnloadRadiusMeters,
                    _settlementBridgeSink);
            }

            float lod0Radius = timeSliceSpawns
                ? UnifiedSettlementStructureSpawner.Tier1PhysicalShellRadiusMeters
                : UnifiedSettlementStructureSpawner.DefaultUnloadRadiusMeters;
            int spawned = _settlementSpawner.SyncVisibleSettlements(
                _settlementBridgeSink,
                focusSysPos,
                outDistantHorizonEntries: _horizonLodBuffer,
                lod0RadiusMeters: lod0Radius,
                lod2RadiusMeters: UnifiedSettlementStructureSpawner.Tier2HorizonMaxRadiusMeters,
                timeSliceSpawns: timeSliceSpawns,
                isTerrainChunkLoaded: _isTerrainChunkLoadedTupleCached);
            _timberInteriorCtrl.UnloadFixturesBeyondRadius(focusWorldPos, 64.0f);
            _rigidTimberBridge.SetHorizonLodEntries(_horizonLodBuffer);
            if (spawned > 0 || unloadedSettlements > 0 || _rigidTimberBridge.StructureDirtyGeneration != structGenBefore)
            {
                _worldSurfaceResolver.BindSpatialIndex(_rigidTimberBridge.SpatialIndex);
                _worldSurfaceResolver.BindPieces(
                    _rigidTimberBridge.RawPiecesBuffer,
                    _rigidTimberBridge.ActivePieceCount,
                    _rigidTimberBridge.RawPieceRemovedFlags);
                _worldSurfaceResolver.NotifyStructureChanged();
            }
            return spawned;
        }

        private void SyncVisibleSettlementsIfChunkChanged(int pCx, int pCz, bool force)
        {
            if (!force)
            {
                bool chunkChanged = pCx != _lastSettlementSyncCx || pCz != _lastSettlementSyncCz;
                if (!chunkChanged && (!_settlementSpawner.HasPendingBuildingSpawns || (Time.frameCount % 3) != 0))
                {
                    return;
                }
            }
            _lastSettlementSyncCx = pCx;
            _lastSettlementSyncCz = pCz;
            SyncVisibleSettlementsAtFocus(transform.position, timeSliceSpawns: !force);
        }

        private bool TrySampleTimberBridgeSupportForResolver(
            SysVec3 probePos,
            float searchCeilingY,
            float itemRadiusM,
            out float surfaceY,
            out SysVec3 normal,
            out byte matId,
            out int supportIdx)
        {
            surfaceY = float.NegativeInfinity;
            normal = SysVec3.UnitY;
            matId = MaterialIdCatalog.WoodPlank;
            supportIdx = 0;
            bool found = false;

            if (_rigidTimberBridge.ActivePieceCount <= 0)
            {
                surfaceY = 0f;
                return false;
            }

            if (_rigidTimberBridge.TrySampleSupportingFloorTopY(probePos.X, probePos.Z, searchCeilingY + 1e-3f, out float floorTopY) &&
                floorTopY <= searchCeilingY + 1e-3f)
            {
                found = true;
                surfaceY = floorTopY;
                normal = SysVec3.UnitY;
                matId = MaterialIdCatalog.WoodPlank;
                supportIdx = 0;
            }

            Vector3 rayOrigin = new Vector3(probePos.X, searchCeilingY + 0.04f, probePos.Z);
            if (_rigidTimberBridge.TryRaycastAnyPiece(rayOrigin, Vector3.down, 48f, out int hitIdx, out Vector3 hitPt, out Vector3 hitNrm, out _) &&
                hitPt.y <= searchCeilingY + 1e-3f && (!found || hitPt.y > surfaceY))
            {
                found = true;
                surfaceY = hitPt.y;
                normal = hitNrm.sqrMagnitude > 1e-5f
                    ? new SysVec3(hitNrm.x, hitNrm.y, hitNrm.z)
                    : SysVec3.UnitY;
                matId = MaterialIdCatalog.OakWood;
                supportIdx = hitIdx;
            }

            if (!found) surfaceY = 0f;
            _ = itemRadiusM;
            return found;
        }

        private bool TryResolveTimberBridgeHorizontalForResolver(
            SysVec3 prevPos,
            ref SysVec3 nextPos,
            ref SysVec3 velocity,
            float itemRadiusM)
        {
            if (_rigidTimberBridge.ActivePieceCount <= 0) return false;
            SysVec3 delta = nextPos - prevPos;
            if (delta.X * delta.X + delta.Z * delta.Z <= 1e-8f) return false;

            float r = Mathf.Max(0.03f, itemRadiusM);
            Vector3 probeCenter = new Vector3(nextPos.X, nextPos.Y, nextPos.Z);
            if (!_rigidTimberBridge.TryCheckUniversal3DSatCollision(
                    probeCenter,
                    Quaternion.identity,
                    new Vector3(r, r, r),
                    ignorePieceIdx: -1,
                    ignoreFlatDecksAndRoof: false,
                    out Vector3 mtv,
                    out _,
                    out _,
                    ignoreDynamicPieces: true))
            {
                return false;
            }

            Vector3 horizMtv = new Vector3(mtv.x, 0f, mtv.z);
            if (horizMtv.sqrMagnitude <= 1e-7f) return false;

            Vector3 nrmU = horizMtv.normalized;
            SysVec3 nrm = new SysVec3(nrmU.x, 0f, nrmU.z);
            nextPos = new SysVec3(nextPos.X + horizMtv.x + nrm.X * 0.006f, nextPos.Y, nextPos.Z + horizMtv.z + nrm.Z * 0.006f);
            float vn = SysVec3.Dot(velocity, nrm);
            if (vn < 0f)
            {
                velocity -= (1.0f + UniversalWorldSurfaceResolver.DefaultHorizontalRestitution) * vn * nrm;
            }
            return true;
        }

        private void Start()
        {
            _activeInstance = this;
            DestroyEditorVillagePreviewIfPresent();
            GlbVoxelKitTemplateBank.PrewarmOnMainThread();
            EnsureModRegistryAndSurfaceResolverWired();
            Stage1GameSettings.EnsureLoaded();
            SuppressUnusedNetCodeWarnings();
            EnsureCameraAndSceneReferences();
            // Paket 4C: Kalicilik (.sregion V3), Gercek Arazi Atmosferi, WorldHydrologyLedger ve Off-Screen DES'i
            // ilk chunk'lar uretilip mesh'lenmeden ONCE baslat!
            InitializePersistenceAndTelemetry();
            InitializeRegionalTerrainAndOffScreenSystems();
            EnsureChunksInitialized();
            EnsureDistantHorizonShellsInitialized();
            EnsureElevatedSceneObjectsAlignedToSurface();
            SyncVisibleSettlementsIfChunkChanged(
                Mathf.FloorToInt(transform.position.x / 16f),
                Mathf.FloorToInt(transform.position.z / 16f),
                force: true);
            _caveAcousticTelegraphCtrl.SharedVoxelMaterial = SharedVoxelMaterial;
            _caveAcousticTelegraphCtrl.InitializeProceduralClipsOnce();
            _creatureBridge.AcousticTelegraphController = _caveAcousticTelegraphCtrl;
            _creatureBridge.OnCaveAmbushTelegraphTriggered ??= OnCaveAmbushTelegraphTriggered;
            _creatureBridge.OnSiegeStructureImpact ??= HandleSiegeModularStructureImpact;
            EnsureCreaturesInitialized();
            _collapseBridge.MiningControllerForItemDrops = _miningCtrl;
            _clanBreachCallbackCached ??= HandleClanBoundaryBreach;
            _collapseBridge.OnClanBoundaryBreach ??= _clanBreachCallbackCached;
            _hasGroundedTimberSupportDelegateCached ??= _looseBuildSystem.HasGroundedTimberSupportAtVoxel;
            _collapseBridge.ExternalTimberSupportLookup = _hasGroundedTimberSupportDelegateCached;
            _rasterizeTimberSupportDelegateCached ??= _looseBuildSystem.TryRasterizeGroundedTimberSupportInWindow;
            _collapseBridge.ExternalTimberSupportWindowRasterizer = _rasterizeTimberSupportDelegateCached;
            _collapseBridge.WorldMicroPools = _worldMicroPools;
            _creatureBridge.MiningControllerForLootDrops = _miningCtrl;
            _movementBridge.BoundRigidTimberBridge = _rigidTimberBridge;
            _movementBridge.BoundInteriorController = _timberInteriorCtrl;
            _movementBridge.SetSafeSpawnPosition(transform.position);
            // Anayasa Bolum 3.1: Ana kameramiz varsayilan olarak FPS'tir ([F5] ile Omuz Ustu TPS'e gecilir).
            _isFirstPersonMode = true;
            _cameraYaw = transform.eulerAngles.y;
            _cameraPitch = 0f;
            ApplyFirstPersonVisibility();
            InitializeAtmosphereHydrologyAndWeatherInstruments();
            UpdateFrustumVisibility();
            if (Time.unscaledTime >= _nextTreeVisibilityCullTime)
            {
                _nextTreeVisibilityCullTime = Time.unscaledTime + 0.25f;
                Vector3 cullCamPos = PlayerCamera != null ? PlayerCamera.transform.position : transform.position;
                bool camUnderground = cullCamPos.y < StratocraftFloatingIslandWorldGen.SampleIslandTopSurfaceY(cullCamPos.x, cullCamPos.z) - 10.0f;
                _organicTreeCanopySystem.UpdateTreeVisibilityAndShadowCulling(cullCamPos, camUnderground);
            }
            RebuildAllDirtyChunks(forceImmediateAll: false);
            Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false;
        }

        private void InitializeRegionalTerrainAndOffScreenSystems()
        {
            _isChunkLoadedDelegateCached ??= IsChunkLoadedPredicate;
            _isChunkInFlightDelegateCached ??= IsChunkInFlightPredicate;
            _sampleBgHorizonClimateTempCached ??= _bgHorizonClimateSnapshot.SampleEncodedClimateTempByte;

            _regionalAtmosphereSystem.BindRealTerrainSampler(s_sampleMacroAtmosphereTerrainDelegate, refreshNow: false);
            _regionalAtmosphereSystem.RecenterAroundWorldXZ(transform.position.x, transform.position.z);
            _regionalAtmosphereSystem.RefreshAllTerrainFromSampler(
                reinitializeAtmosphere: true,
                totalWorldSeconds: _totalSimulatedGameSeconds);
            _seasonWeatherSystem.BindRegionalAtmosphere(_regionalAtmosphereSystem);
            _worldHydrologyLedger.SetTerrainSampler(s_sampleMacroAtmosphereTerrainDelegate, clearExisting: false);
            _blueprintPlannerCtrl.SiteRigControllerRef ??= _timberSiteRigCtrl;
            _rigidTimberBridge.SiteRigControllerRef ??= _timberSiteRigCtrl;

            if (_offScreenSim == null)
            {
                _offScreenSim = new OffScreenWorldSimulationService(_chunkDeltaLog);
                _creatureBridge.BindOffScreenSimulation(_offScreenSim);
                _offScreenSim.SeedDistantOffScreenEcosystem(
                    StratocraftFloatingIslandWorldGen.ActiveWorldSeed,
                    transform.position.x,
                    transform.position.z,
                    _totalSimulatedGameSeconds,
                    count: 24);
            }
        }

        private void EnsureElevatedSceneObjectsAlignedToSurface()
        {
            float surfY = StratocraftFloatingIslandWorldGen.SampleIslandTopSurfaceY(transform.position.x, transform.position.z);
            float deltaY = surfY - transform.position.y;
            if (deltaY < 35.0f) return;

            string[] rootNamesToShift =
            {
                "02_Faz2_Workshop_Anvil_CASChest_And_ClanCrystal",
                "03_Faz2_PlayerCharacter_15PieceArmor_And_Weapons",
                "04_Faz2_Creatures_VAT_Siege_And_PhoenixBoss",
                "05_Faz2_TheForest_3DBackpackClothMat"
            };

            bool playerShiftedViaParent = false;
            Vector3 shiftVec = new Vector3(0f, StratocraftFloatingIslandWorldGen.DefaultSurfaceBaseY - 9.0f, 0f);
            for (int i = 0; i < rootNamesToShift.Length; i++)
            {
                GameObject? go = GameObject.Find(rootNamesToShift[i]);
                if (go != null && go.transform.position.y < 45.0f)
                {
                    go.transform.position += shiftVec;
                    if (transform.IsChildOf(go.transform)) playerShiftedViaParent = true;
                }
            }

            if (!playerShiftedViaParent && transform.position.y < 45.0f)
            {
                transform.position = new Vector3(transform.position.x, surfY + 0.15f, transform.position.z);
            }
        }

        private void ApplySelectedHotbarSlotCallback()
        {
            _holsterCtrl.ApplySelectedInventoryHotbarSlot(_miningCtrl, _combatBridge);
        }

        private void ToggleBackpackMatCallback()
        {
            GameObject? swordGo = WeaponPivot != null ? WeaponPivot.gameObject : null;
            _holsterCtrl.ToggleBackpackMat(
                transform, TacticalBackpackMatRoot, swordGo, PickaxeVisualRoot, AxeVisualRoot,
                SharedVoxelMaterial, ref _movementBridge.MovementState, ref _cameraPitch, ref _pitchBeforeBackpack, _miningCtrl);
        }

        private static readonly List<Unity.Entities.World> s_netCodeWorldsSnapshot = new(4);

        private static System.Threading.Tasks.ParallelOptions GetHalfCoreParallelOptions()
        {
            return s_halfCoreParallelOptions ??= new System.Threading.Tasks.ParallelOptions
            {
                MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount / 3, 1, 4)
            };
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticCachesForDomainReloadDisabled()
        {
            _activeInstance = null;
            s_netCodeWorldsSnapshot.Clear();
            s_halfCoreParallelOptions = null;
            s_sampleIslandTopSurfaceYCached = null;
            s_sampleBiomeColorCached = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void SuppressUnusedNetCodeWarnings()
        {
#if UNITY_SERVER
            return;
#else
            if (SinglePlayerNetCodePolicy.ShouldUseNetCodeClientServerWorlds())
            {
                return;
            }

            try
            {
                s_netCodeWorldsSnapshot.Clear();
                var allWorlds = Unity.Entities.World.All;
                for (int i = 0; i < allWorlds.Count; i++)
                {
                    Unity.Entities.World? world = allWorlds[i];
                    if (world != null && world.IsCreated)
                    {
                        s_netCodeWorldsSnapshot.Add(world);
                    }
                }

                if (s_netCodeWorldsSnapshot.Count == 0)
                {
                    return;
                }

                Unity.Entities.World? currentDefaultWorld = Unity.Entities.World.DefaultGameObjectInjectionWorld;
                Unity.Entities.World? fallbackLocalWorld = null;
                bool disposedDefaultInjectionWorld = false;

                for (int i = 0; i < s_netCodeWorldsSnapshot.Count; i++)
                {
                    Unity.Entities.World w = s_netCodeWorldsSnapshot[i];
                    if (!w.IsCreated) continue;

                    Unity.Entities.WorldFlags flags = w.Flags;
                    bool hasNetCodeFlags =
                        (flags & Unity.Entities.WorldFlags.GameServer) == Unity.Entities.WorldFlags.GameServer ||
                        (flags & Unity.Entities.WorldFlags.GameClient) == Unity.Entities.WorldFlags.GameClient ||
                        (flags & Unity.Entities.WorldFlags.GameThinClient) == Unity.Entities.WorldFlags.GameThinClient;

                    string worldName = w.Name ?? string.Empty;
                    bool hasNetCodeName =
                        worldName.IndexOf("Server", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        worldName.IndexOf("Client", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        string.Equals(worldName, "HostWorld", StringComparison.OrdinalIgnoreCase) ||
                        worldName.StartsWith("Host", StringComparison.OrdinalIgnoreCase) ||
                        worldName.IndexOf("ThinClient", StringComparison.OrdinalIgnoreCase) >= 0;

                    bool isEditorWorld = (flags & Unity.Entities.WorldFlags.Editor) == Unity.Entities.WorldFlags.Editor;
                    bool isNetCodeWorld = hasNetCodeFlags || (!isEditorWorld && hasNetCodeName);

                    if (!isNetCodeWorld)
                    {
                        if ((flags & Unity.Entities.WorldFlags.Game) == Unity.Entities.WorldFlags.Game)
                        {
                            if (fallbackLocalWorld == null ||
                                (fallbackLocalWorld.Flags & Unity.Entities.WorldFlags.Game) != Unity.Entities.WorldFlags.Game)
                            {
                                fallbackLocalWorld = w;
                            }
                        }
                        else if (!isEditorWorld)
                        {
                            fallbackLocalWorld ??= w;
                        }
                        continue;
                    }

                    if (ReferenceEquals(w, currentDefaultWorld))
                    {
                        disposedDefaultInjectionWorld = true;
                    }

                    try
                    {
                        var simGroup = w.GetExistingSystemManaged<Unity.Entities.SimulationSystemGroup>();
                        if (simGroup != null) simGroup.Enabled = false;

                        var initGroup = w.GetExistingSystemManaged<Unity.Entities.InitializationSystemGroup>();
                        if (initGroup != null) initGroup.Enabled = false;

                        var presGroup = w.GetExistingSystemManaged<Unity.Entities.PresentationSystemGroup>();
                        if (presGroup != null) presGroup.Enabled = false;
                    }
                    catch
                    {
                        // Ignore system group disable failures during world teardown.
                    }

                    try
                    {
                        Unity.Entities.ScriptBehaviourUpdateOrder.RemoveWorldFromCurrentPlayerLoop(w);
                    }
                    catch
                    {
                        // Ignore PlayerLoop removal failures.
                    }

                    try
                    {
                        if (w.IsCreated)
                        {
                            w.Dispose();
                        }
                    }
                    catch
                    {
                        // Ignore disposal errors if already destroyed.
                    }
                }

                if ((disposedDefaultInjectionWorld || Unity.Entities.World.DefaultGameObjectInjectionWorld == null) &&
                    fallbackLocalWorld != null &&
                    fallbackLocalWorld.IsCreated)
                {
                    Unity.Entities.World.DefaultGameObjectInjectionWorld = fallbackLocalWorld;
                }
            }
            catch
            {
                // Tek oyunculu modda NetCode sistemi mevcut degilse sessizce gec.
            }
            finally
            {
                s_netCodeWorldsSnapshot.Clear();
            }
#endif
        }

        private void OnDestroy()
        {
            FlushPendingBackgroundStreamBatch(returnUnusedToPool: false);
            FlushPendingBackgroundDistantMeshBatch();
            CompleteAllPendingColliderBakes();
            if (_soilVoxelGhostGo != null)
            {
                Destroy(_soilVoxelGhostGo);
                _soilVoxelGhostGo = null;
            }
            if (_soilVoxelGhostMat != null)
            {
                Destroy(_soilVoxelGhostMat);
                _soilVoxelGhostMat = null;
            }
            if (_analyticalSafetyFloorGo != null)
            {
                Destroy(_analyticalSafetyFloorGo);
                _analyticalSafetyFloorGo = null;
                _analyticalSafetyFloorActive = false;
            }
            if (_pendingHorizonBuildTask != null && !_pendingHorizonBuildTask.IsCompleted)
            {
                _pendingHorizonBuildTask.GetAwaiter().GetResult();
            }
            if (_activeInstance == this)
            {
                _activeInstance = null;
            }
            if (_suffocationBlockGrainTex != null)
            {
                Destroy(_suffocationBlockGrainTex);
                _suffocationBlockGrainTex = null;
            }
            if (_lightningBoltGo != null)
            {
                Destroy(_lightningBoltGo);
                _lightningBoltGo = null;
                _lightningBoltLine = null;
            }
            if (_lightningSparkGo != null)
            {
                Destroy(_lightningSparkGo);
                _lightningSparkGo = null;
                _lightningSparkLine = null;
            }
            if (_lightningBoltMat != null)
            {
                Destroy(_lightningBoltMat);
                _lightningBoltMat = null;
            }
            _underwaterCameraEffect.Dispose();
            _cloudAndRainRenderer.Dispose();
            _skyDayNightCtrl.Dispose();
            BiomeVisualPaletteCatalog.ResetGlobalBiomePaletteUniforms();
            _recipeBookPreviewRenderer.Dispose();
            _blueprintPlannerCtrl.Dispose();
            _organicTreeCanopySystem.ClearAllTrees();
            Shader.SetGlobalVector(ShaderSwimmerPosId, Vector4.zero);
            Shader.SetGlobalVector(ShaderSwimmerVelId, Vector4.zero);
            Shader.SetGlobalFloat(ShaderCameraSubmergedId, 0.0f);
            Shader.SetGlobalFloat(ShaderFluidSubTickAlphaId, 1.0f);
            Shader.SetGlobalFloat(ShaderGlobalWindBeaufortId, 0.0f);
            if (_fluidTraceRecorder.IsEnabled)
            {
                _fluidTraceRecorder.Flush(Path.Combine(Directory.GetCurrentDirectory(), "Logs"));
            }
            if (FluidDeepDiagnosticProbe.Enabled)
            {
                FluidDeepDiagnosticProbe.EndSession(flushToDisk: true);
            }
            if (WaveADeepDiagnosticProbe.Enabled)
            {
                WaveADeepDiagnosticProbe.EndSession(flushToDisk: true);
            }
            Stratocraft.Physics.Diagnostics.RigidTimberPhysicsTraceRecorder.Shared.FlushToJsonl(
                Path.Combine(Directory.GetCurrentDirectory(), "Logs"));
            _persistencePipeline?.Dispose();
            _telemetryLogger?.Dispose();
        }

        private void OnRenderObject()
        {
            SwingTraceGizmoRenderer.DrawTrails(_combatBridge.TraceRecorder);
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        private void RecordProfSpan(int slot, double elapsedMs)
        {
            _profAccumMs[slot] += elapsedMs;
            if (elapsedMs > _profMaxMs[slot])
            {
                _profMaxMs[slot] = elapsedMs;
            }
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        private void RecordMoveSubSpan(int slot, long tStart, out long tEnd)
        {
            tEnd = System.Diagnostics.Stopwatch.GetTimestamp();
            double ms = (tEnd - tStart) * ProfTicksToMs;
            _profMoveSubAccumMs[slot] += ms;
            if (ms > _profMoveSubMaxMs[slot]) _profMoveSubMaxMs[slot] = ms;
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        private void RecordHolsterSubSpan(int slot, long tStart, out long tEnd)
        {
            tEnd = System.Diagnostics.Stopwatch.GetTimestamp();
            double ms = (tEnd - tStart) * ProfTicksToMs;
            _profHolsterSubAccumMs[slot] += ms;
            if (ms > _profHolsterSubMaxMs[slot]) _profHolsterSubMaxMs[slot] = ms;
        }

        private string BuildSceneRenderBreakdownOnce()
        {
            var mrs = UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include);
            int cVoxel = 0, sVoxel = 0, tVoxel = 0;
            int cFluid = 0, tFluid = 0;
            int cInterior = 0, sInterior = 0, tInterior = 0;
            int cBaked = 0, sBaked = 0, tBaked = 0;
            int cTree = 0, sTree = 0, tTree = 0;
            int cOther = 0, sOther = 0, tOther = 0;
            for (int i = 0; i < mrs.Length; i++)
            {
                MeshRenderer mr = mrs[i];
                if (mr == null || !mr.enabled || !mr.gameObject.activeInHierarchy) continue;
                MeshFilter mf = mr.GetComponent<MeshFilter>();
                int tris = (mf != null && mf.sharedMesh != null) ? (int)(mf.sharedMesh.GetIndexCount(0) / 3) : 0;
                bool sh = mr.shadowCastingMode != UnityEngine.Rendering.ShadowCastingMode.Off;
                string n = mr.gameObject.name;
                if (n.StartsWith("VoxelChunk_", StringComparison.Ordinal)) { cVoxel++; if (sh) sVoxel++; tVoxel += tris; }
                else if (n.StartsWith("FluidSurface_", StringComparison.Ordinal)) { cFluid++; tFluid += tris; }
                else if (n.StartsWith("Interior_", StringComparison.Ordinal)) { cInterior++; if (sh) sInterior++; tInterior += tris; }
                else if (n.StartsWith("BakedTimberChunk_", StringComparison.Ordinal) || n.StartsWith("ChunkStaticTimber_", StringComparison.Ordinal) || n.StartsWith("RigidTimber_", StringComparison.Ordinal)) { cBaked++; if (sh) sBaked++; tBaked += tris; }
                else if (n.IndexOf("Tree", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Leaf", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Trunk", StringComparison.OrdinalIgnoreCase) >= 0) { cTree++; if (sh) sTree++; tTree += tris; }
                else { cOther++; if (sh) sOther++; tOther += tris; }
            }
            var mcs = UnityEngine.Object.FindObjectsByType<MeshCollider>(FindObjectsInactive.Include);
            int mcsOn = 0;
            for (int i = 0; i < mcs.Length; i++) if (mcs[i] != null && mcs[i].enabled && mcs[i].gameObject.activeInHierarchy) mcsOn++;
            return $"  RenderCat: Voxel={cVoxel}(sh={sVoxel},tris={tVoxel}) Fluid={cFluid}(tris={tFluid}) BakedTimber={cBaked}(sh={sBaked},tris={tBaked}) Interior={cInterior}(sh={sInterior},tris={tInterior}) Tree={cTree}(sh={sTree},tris={tTree}) Other={cOther}(sh={sOther},tris={tOther}) | ActiveMeshCol={mcsOn}/{mcs.Length}\n";
        }

        private void FlushOrSampleFrameProfiler(float rawUnscaledDt)
        {
            if (_profFrames == 0 && _profDumpCount == 0 && _profLastGen0 == 0)
            {
                _profLastGen0 = GC.CollectionCount(0);
                _profLastGen1 = GC.CollectionCount(1);
                _profLastGen2 = GC.CollectionCount(2);
            }

            if (_profPrevUpdateMs > 0.0 || _profOnGuiThisFrameMs > 0.0 || _profLateCloudsThisFrameMs > 0.0)
            {
                double dtMs = Math.Clamp(rawUnscaledDt * 1000.0, 0.01, 5000.0);
                _profFrameDtAccumMs += dtMs;
                if (dtMs > _profFrameDtMaxMs) _profFrameDtMaxMs = dtMs;

                RecordProfSpan(15, _profPrevUpdateMs);
                RecordProfSpan(16, _profLateCloudsThisFrameMs);
                RecordProfSpan(17, _profLateRecipeThisFrameMs);
                RecordProfSpan(18, _profOnGuiThisFrameMs);
                double outsideMs = Math.Max(0.0, dtMs - (_profPrevUpdateMs + _profLateCloudsThisFrameMs + _profLateRecipeThisFrameMs + _profOnGuiThisFrameMs));
                RecordProfSpan(19, outsideMs);
                _profFrames++;
            }

            _profLateCloudsThisFrameMs = 0.0;
            _profLateRecipeThisFrameMs = 0.0;
            _profOnGuiThisFrameMs = 0.0;

            if (_profFrames < 30)
            {
                return;
            }

            int gen0 = GC.CollectionCount(0);
            int gen1 = GC.CollectionCount(1);
            int gen2 = GC.CollectionCount(2);
            int dGen0 = gen0 - _profLastGen0;
            int dGen1 = gen1 - _profLastGen1;
            int dGen2 = gen2 - _profLastGen2;
            _profLastGen0 = gen0;
            _profLastGen1 = gen1;
            _profLastGen2 = gen2;

            double avgFrameMs = _profFrameDtAccumMs / _profFrames;
            double avgFps = avgFrameMs > 0.001 ? 1000.0 / avgFrameMs : 0.0;
            LastAvgFrameMs = avgFrameMs;
            LastAvgFps = avgFps;

            int enabledLights = 0, shadowLights = 0, totalLights = 0;
            var allLights = UnityEngine.Object.FindObjectsByType<Light>(FindObjectsInactive.Include);
            totalLights = allLights.Length;
            for (int i = 0; i < allLights.Length; i++)
            {
                Light l = allLights[i];
                if (l != null && l.enabled && l.gameObject.activeInHierarchy)
                {
                    enabledLights++;
                    if (l.shadows != LightShadows.None) shadowLights++;
                }
            }

            _profSb.Clear();
            _profSb.Append($"[PERF-30F #{++_profDumpCount}] FPS={avgFps:F1} avg={avgFrameMs:F2}ms max={_profFrameDtMaxMs:F2}ms | GC=+{dGen0}/+{dGen1}/+{dGen2} heap={GC.GetTotalMemory(false) / (1024.0 * 1024.0):F1}MB | ");
            _profSb.Append($"chunks={_worldChunks.Count} dirty={_dirtyChunks.Count} dirtyFluid={_dirtyFluidChunks.Count} pieces={_rigidTimberBridge.ActivePieceCount} dyn={_rigidTimberBridge.HasDynamicPieces} vis={_rigidTimberBridge.ActiveIndividualVisualCount} baked={_rigidTimberBridge.ActiveBakedChunkMeshCount} fix={_timberInteriorCtrl.FixtureCount} lights={enabledLights}/{totalLights}(sh={shadowLights})\n");

            for (int i = 0; i < ProfSlotCount; i++)
            {
                double avg = _profAccumMs[i] / _profFrames;
                if (avg >= 0.05 || _profMaxMs[i] >= 0.5 || i >= 14)
                {
                    _profSb.Append($"  {ProfSlotNames[i]}: avg={avg:F2}ms max={_profMaxMs[i]:F2}ms\n");
                }
                _profAccumMs[i] = 0.0;
                _profMaxMs[i] = 0.0;
            }

            _profSb.Append("  -- MoveSub --\n");
            for (int i = 0; i < ProfMoveSubCount; i++)
            {
                double avg = _profMoveSubAccumMs[i] / _profFrames;
                if (avg >= 0.05 || _profMoveSubMaxMs[i] >= 0.5)
                {
                    _profSb.Append($"    {ProfMoveSubNames[i]}: avg={avg:F2}ms max={_profMoveSubMaxMs[i]:F2}ms\n");
                }
                _profMoveSubAccumMs[i] = 0.0;
                _profMoveSubMaxMs[i] = 0.0;
            }

            _profSb.Append("  -- HolsterSub --\n");
            for (int i = 0; i < ProfHolsterSubCount; i++)
            {
                double avg = _profHolsterSubAccumMs[i] / _profFrames;
                if (avg >= 0.05 || _profHolsterSubMaxMs[i] >= 0.5)
                {
                    _profSb.Append($"    {ProfHolsterSubNames[i]}: avg={avg:F2}ms max={_profHolsterSubMaxMs[i]:F2}ms\n");
                }
                _profHolsterSubAccumMs[i] = 0.0;
                _profHolsterSubMaxMs[i] = 0.0;
            }

            if (_profCachedSceneRenderBreakdown.Length == 0 ||
                (_profLastSceneBreakdownPieces == 0 && _rigidTimberBridge.ActivePieceCount > 0))
            {
                _profLastSceneBreakdownPieces = _rigidTimberBridge.ActivePieceCount;
                _profCachedSceneRenderBreakdown = BuildSceneRenderBreakdownOnce();
            }
            _profSb.Append(_profCachedSceneRenderBreakdown);

            _profFrames = 0;
            _profFrameDtAccumMs = 0.0;
            _profFrameDtMaxMs = 0.0;
            LastPerfProfileReport = _profSb.ToString();

            try
            {
                System.IO.Directory.CreateDirectory("Logs");
                System.IO.File.WriteAllText(System.IO.Path.Combine("Logs", "perf_profile.log"), LastPerfProfileReport);
            }
            catch
            {
            }

            if (_profDumpCount <= 5 || avgFrameMs > 25.0)
            {
                Debug.Log(LastPerfProfileReport);
            }
        }

        private void LateUpdate()
        {
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            UnityEngine.Camera? activeCam = PlayerCamera != null ? PlayerCamera : UnityEngine.Camera.main;
            Vector3 roofProbePos = activeCam != null ? activeCam.transform.position : (transform.position + new Vector3(0f, 1.52f, 0f));
            bool openVoxelSky = HasOpenSkyAboveWorldCoord(
                Mathf.FloorToInt(roofProbePos.x),
                Mathf.Clamp(Mathf.FloorToInt(roofProbePos.y) + 1, 1, MaxEditableVoxelY - 1),
                Mathf.FloorToInt(roofProbePos.z));
            bool underTimberRoof = _rigidTimberBridge.ActivePieceCount > 0 &&
                _rigidTimberBridge.TryRaycastAnyPiece(roofProbePos, Vector3.up, 24.0f, out _, out _, out _, out _);
            float targetUnderRoof01 = (!openVoxelSky || underTimberRoof || _lastConnectedAirVoxels < EnclosedOxygenFloodFillSystem.OpenAtmosphereThresholdVoxels)
                ? 1.0f
                : 0.0f;
            _playerUnderRoof01 = Mathf.MoveTowards(_playerUnderRoof01, targetUnderRoof01, Time.deltaTime * 10.0f);
            _cloudAndRainRenderer.SetPlayerUnderRoof01(_playerUnderRoof01);

            // DUZELTME: Graphics.DrawMeshInstanced kare icinde kamera culling'inden ONCE cagrilmalidir;
            // OnRenderObject (render sirasinda) cagrildiginda URP bulut/yagmur orneklerini hic cizmiyordu.
            _cloudAndRainRenderer.RenderProceduralCloudsAndLocalRain(StratocraftFloatingIslandWorldGen.DefaultSurfaceBaseY);
            // Faz M4: GPU-Instanced agac/yaprak/impostor cizimi (0 B GC; OrganicTreeCanopyVisualSystem MonoBehaviour degildir)
            Vector3 focusPos = transform.position;
            _organicTreeCanopySystem.RenderInstancedTrees(activeCam, focusPos);
            // Faz M2: Yakin fiziksel parca yokken (ActivePieceCount == 0) uzak 96m-280m Metropol HLOD proxy'leri yine cizilsin
            if (_rigidTimberBridge.ActivePieceCount == 0 && _rigidTimberBridge.HorizonLodEntryCount > 0)
            {
                _rigidTimberBridge.RenderHorizonLodProxies(focusPos, SharedVoxelMaterial);
            }
            if (_architectSiteCamera.IsOverheadActive)
            {
                _architectSiteCamera.ApplyToCamera(activeCam, Time.deltaTime);
            }
            _blueprintPlannerCtrl.RenderHologramInLateUpdate(activeCam, _architectSiteCamera);
            long t1 = System.Diagnostics.Stopwatch.GetTimestamp();
            // [B] tarif kitabi / yaratici katalog 3B onizlemeleri (kare basina en fazla 1 kucuk cizim)
            _recipeBookPreviewRenderer.Step();
            long t2 = System.Diagnostics.Stopwatch.GetTimestamp();
            _profLateCloudsThisFrameMs = (t1 - t0) * ProfTicksToMs;
            _profLateRecipeThisFrameMs = (t2 - t1) * ProfTicksToMs;
        }

        private void Update()
        {
            float rawUnscaledDt = Time.unscaledDeltaTime;
            FlushOrSampleFrameProfiler(rawUnscaledDt);
            long tUpdateStart = System.Diagnostics.Stopwatch.GetTimestamp();

            float dt = Mathf.Clamp(Time.deltaTime, 0.0005f, 0.05f);
            bool sampleTelemetryThisFrame = ((_telemetrySampleFrameCounter++ & 255) == 0) || rawUnscaledDt > 0.045f;
            long spanId = sampleTelemetryThisFrame
                ? (_telemetryLogger?.LogPipelineStart(1UL, nameof(Stage1InteractivePlayController), "Update") ?? -1L)
                : -1L;

            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            HandleCameraModeAndPersistenceHotkeys();
            if (_holsterCtrl.IsCreativeMode)
            {
                _movementBridge.Vitals.CurrentHp = _movementBridge.Vitals.MaxHp;
                _movementBridge.Vitals.Stamina = _movementBridge.Vitals.MaxStamina;
                _movementBridge.Vitals.LungOxygenPercent = 100f;
                _movementBridge.MovementState.IsExhaustedStaminaLock = 0;
                _miningCtrl.CurrentToolDurability = _miningCtrl.MaxToolDurability;
            }
            long t1 = System.Diagnostics.Stopwatch.GetTimestamp();
            RecordProfSpan(0, (t1 - t0) * ProfTicksToMs);

            StepAtmosphereSolarCloudsAndHydrology(dt);
            StepActiveLightningVisuals(dt);
            long t2 = System.Diagnostics.Stopwatch.GetTimestamp();
            RecordProfSpan(1, (t2 - t1) * ProfTicksToMs);

            StepConsumablesAndArmor(dt);
            long t3 = System.Diagnostics.Stopwatch.GetTimestamp();
            RecordProfSpan(2, (t3 - t2) * ProfTicksToMs);

            StepDynamicContinentChunkStreaming();
            long t4 = System.Diagnostics.Stopwatch.GetTimestamp();
            RecordProfSpan(3, (t4 - t3) * ProfTicksToMs);

            StepMovementAndOxygen(dt);
            long t5 = System.Diagnostics.Stopwatch.GetTimestamp();
            RecordProfSpan(4, (t5 - t4) * ProfTicksToMs);

            StepHolsterBackpackAndMining(dt);
            long t6 = System.Diagnostics.Stopwatch.GetTimestamp();
            RecordProfSpan(5, (t6 - t5) * ProfTicksToMs);

            StepCombatCreaturesAndRig(dt);
            long t7 = System.Diagnostics.Stopwatch.GetTimestamp();
            RecordProfSpan(6, (t7 - t6) * ProfTicksToMs);

            UpdateCachedCrosshairHudState();
            long t8 = System.Diagnostics.Stopwatch.GetTimestamp();
            RecordProfSpan(7, (t8 - t7) * ProfTicksToMs);

            WakeAllDirtyChunksFluid();
            long t9 = System.Diagnostics.Stopwatch.GetTimestamp();
            RecordProfSpan(8, (t9 - t8) * ProfTicksToMs);

            StepFluidSimulation(dt);
            long t10 = System.Diagnostics.Stopwatch.GetTimestamp();
            RecordProfSpan(9, (t10 - t9) * ProfTicksToMs);

            StepSoilSolarDrying(dt);
            long t11 = System.Diagnostics.Stopwatch.GetTimestamp();
            RecordProfSpan(10, (t11 - t10) * ProfTicksToMs);

            StepUnderwaterCameraAndSwimmerRipples(dt);
            long t12 = System.Diagnostics.Stopwatch.GetTimestamp();
            RecordProfSpan(11, (t12 - t11) * ProfTicksToMs);

            UpdateFrustumVisibility();
            long t13 = System.Diagnostics.Stopwatch.GetTimestamp();
            RecordProfSpan(12, (t13 - t12) * ProfTicksToMs);

            if (Time.unscaledTime >= _nextTreeVisibilityCullTime)
            {
                _nextTreeVisibilityCullTime = Time.unscaledTime + 0.25f;
                Vector3 cullCamPos = PlayerCamera != null ? PlayerCamera.transform.position : transform.position;
                bool camUnderground = cullCamPos.y < StratocraftFloatingIslandWorldGen.SampleIslandTopSurfaceY(cullCamPos.x, cullCamPos.z) - 10.0f;
                _organicTreeCanopySystem.UpdateTreeVisibilityAndShadowCulling(cullCamPos, camUnderground);
            }
            long t14 = System.Diagnostics.Stopwatch.GetTimestamp();
            RecordProfSpan(13, (t14 - t13) * ProfTicksToMs);

            RebuildAllDirtyChunks(forceImmediateAll: false);
            long t15 = System.Diagnostics.Stopwatch.GetTimestamp();
            RecordProfSpan(14, (t15 - t14) * ProfTicksToMs);

            if (spanId >= 0L) _telemetryLogger?.LogPipelineEnd(spanId, "OK");
            _profPrevUpdateMs = (System.Diagnostics.Stopwatch.GetTimestamp() - tUpdateStart) * ProfTicksToMs;
        }

        private void UnloadChunk((int cx, int cz) key, bool persistIfDirty = true)
        {
            if (!_worldChunks.TryGetValue(key, out uint[]? voxArr))
            {
                return;
            }
            _fluidChunks.TryGetValue(key, out ushort[]? flArr);
            _worldMicroPools.TryGetValue(key, out MicroVoxelPool4096?[]? mpArr);

            const ChunkDirtyFlags PersistentUserOrSimMask =
                ChunkDirtyFlags.Terrain | ChunkDirtyFlags.MicroPool | ChunkDirtyFlags.PlayerFluid | ChunkDirtyFlags.Structures;
            StructureGraphSection? structGraph = null;
            _chunkDirtyFlags.TryGetValue(key, out ChunkDirtyFlags dirtyFlags);
            bool hasStructuralOrPlayerEdits = (dirtyFlags & PersistentUserOrSimMask) != 0;

            // 1) Paket 4C-3: Yalnizca blok/yapi degisikligi olan chunk'larda 32k voksel NavSpan taramasi yap;
            // temiz chunk'larda OffScreenNavSpanCache zaten O(1) deterministik WorldGen yuzeyini kullanir!
            if (hasStructuralOrPlayerEdits && _offScreenSim != null && voxArr != null)
            {
                _offScreenSim.NavSpanCache.CaptureFromLoadedChunk(
                    key.cx,
                    key.cz,
                    voxArr.AsSpan(0, Math.Min(voxArr.Length, 16 * MaxEditableVoxelY * 16)),
                    flArr != null ? flArr.AsSpan(0, Math.Min(flArr.Length, 16 * MaxEditableVoxelY * 16)) : ReadOnlySpan<ushort>.Empty,
                    MaxEditableVoxelY);
            }
            _chunkDeltaLog.MarkChunkUnloaded(key.cx, key.cz, _totalSimulatedGameSeconds);
            _creatureBridge.DemoteCreaturesInChunk(key.cx, key.cz, _totalSimulatedGameSeconds);
            _organicTreeCanopySystem.ReleaseChunkTrees(key.cx, key.cz);
            if (_settlementBridgeSink != null)
            {
                _settlementSpawner.UnloadSettlementChunk(key.cx, key.cz, _settlementBridgeSink);
            }
            else
            {
                _rigidTimberBridge.UnloadSettlementChunk(key.cx, key.cz);
            }
            _timberInteriorCtrl.UnloadFixturesInChunk(key.cx, key.cz);

            // 2) Paket 4C-2: Yalnizca oyuncu/yaratik tarafindan gercekten degistirilmis chunk'lari RLE/.sregion'a al!
            // Dogal yagmur nemi/kar/golet zaten 0.6 MB WorldHydrologyLedger icinde tutuldugu icin 500+ temiz chunk bosuna sikistirilmaz!
            if (persistIfDirty && hasStructuralOrPlayerEdits && _persistencePipeline != null && voxArr != null)
            {
                bool hasPlayerStruct = ((dirtyFlags & ChunkDirtyFlags.Terrain) != 0 && ChunkContainsPlayerPlacedBlocks(voxArr)) ||
                                       (structGraph != null && !structGraph.IsEmpty);
                (ushort FlatIndex, byte Moisture)[] sparseMoist = _soilMoistureSystem.ExportSparseMoisture(key.cx, key.cz);
                byte[]? snowSwe256 = _snowSystem.ExportSweUnits256OrNull(key.cx, key.cz);
                ulong[]? salinityBits = (dirtyFlags & (ChunkDirtyFlags.Fluid | ChunkDirtyFlags.PlayerFluid)) != 0
                    ? _salinityBitset.ExportChunkBitsCopyOrNull(key.cx, key.cz)
                    : null;
                uint curDay = (uint)Math.Max(0, _currentSolarEphem.YearIndex * 364 + _currentSolarEphem.DayOfYear);
                _persistencePipeline.EnqueueDirtyChunkOnUnload(
                    key.cx,
                    key.cz,
                    voxArr,
                    flArr != null ? flArr.AsSpan() : ReadOnlySpan<ushort>.Empty,
                    _totalSimulatedGameSeconds,
                    dirtyFlags,
                    currentGameDay: curDay,
                    isInsideClan: false,
                    hasActiveStructures: hasPlayerStruct,
                    sparseSoilMoisture: sparseMoist,
                    snowSwe256: snowSwe256,
                    salinityBits1024: salinityBits,
                    structureGraph: structGraph);
            }

            // 3) Unity Mesh/GameObject havuzlama (tavan MaxPooledChunkSlots = 384 -> hizli ucusta sifir havuz calkantisi)
            CompleteAndRemovePendingColliderBake(key);
            if (_chunkMeshFilters.TryGetValue(key, out MeshFilter? mf) && mf != null)
            {
                _chunkMeshRenderers.TryGetValue(key, out MeshRenderer? mr);
                _chunkColliders.TryGetValue(key, out MeshCollider? mc);
                _fluidMeshFilters.TryGetValue(key, out MeshFilter? fmf);
                _fluidMeshRenderers.TryGetValue(key, out MeshRenderer? fmr);

                if (mc != null) mc.enabled = false;
                if (mf.sharedMesh != null)
                {
                    if (mf.sharedMesh.name.StartsWith("DynamicSeamlessChunk_", StringComparison.Ordinal))
                    {
                        mf.sharedMesh.Clear(keepVertexLayout: true);
                    }
                    else
                    {
                        mf.sharedMesh = null;
                    }
                }
                if (fmf != null && fmf.sharedMesh != null)
                {
                    if (fmf.sharedMesh.name.StartsWith("DynamicFluidSurface_", StringComparison.Ordinal))
                    {
                        fmf.sharedMesh.Clear(keepVertexLayout: true);
                    }
                    else
                    {
                        fmf.sharedMesh = null;
                    }
                }
                mf.gameObject.SetActive(false);

                if (_chunkPool.Count < MaxPooledChunkSlots &&
                    mr != null && mc != null && fmf != null && fmr != null && flArr != null && voxArr != null)
                {
                    PooledChunkSlot pooledSlot = _pooledSlotWrapperPool.Count > 0
                        ? _pooledSlotWrapperPool.Pop()
                        : new PooledChunkSlot();
                    pooledSlot.ChunkGo = mf.gameObject;
                    pooledSlot.SolidMf = mf;
                    pooledSlot.SolidMr = mr;
                    pooledSlot.SolidMc = mc;
                    pooledSlot.FluidGo = fmf.gameObject;
                    pooledSlot.FluidMf = fmf;
                    pooledSlot.FluidMr = fmr;
                    pooledSlot.Voxels = voxArr;
                    pooledSlot.Fluids = flArr;
                    pooledSlot.MicroPools = EnsureAndResetChunkMicroPools(mpArr);
                    _chunkPool.Push(pooledSlot);
                }
                else
                {
                    if (mf.sharedMesh != null && mf.sharedMesh.name.StartsWith("DynamicSeamlessChunk_", StringComparison.Ordinal))
                    {
                        Destroy(mf.sharedMesh);
                        mf.sharedMesh = null;
                    }
                    if (fmf != null && fmf.sharedMesh != null && fmf.sharedMesh.name.StartsWith("DynamicFluidSurface_", StringComparison.Ordinal))
                    {
                        Destroy(fmf.sharedMesh);
                        fmf.sharedMesh = null;
                    }
                    Destroy(mf.gameObject);
                }
            }

            if (_chunkSubMeshCache.TryGetValue(key, out ChunkSubMeshEntry? subEntry) && subEntry != null && _subMeshEntryPool.Count < MaxPooledChunkSlots)
            {
                subEntry.ResetAllDirty(releaseLists: true);
                _subMeshEntryPool.Push(subEntry);
            }
            if (_skyOcclusionMaps.TryGetValue(key, out ChunkSkyOcclusionMap256? skyMap) && skyMap != null && _skyOcclusionPool.Count < MaxPooledChunkSlots)
            {
                _skyOcclusionPool.Push(skyMap);
            }

            // 4) Paket 4C-2 Tam Bellek Sizintisi Temizligi (64 KB SoilMoisture + WaterCycle + FluidMask + Snow + Salinity + MicroPools)
            _worldChunks.Remove(key);
            _fluidChunks.Remove(key);
            _worldMicroPools.Remove(key);
            _salinityBitset.ClearChunk(key.cx, key.cz);
            _soilMoistureSystem.ReleaseChunk(key.cx, key.cz);
            _waterCycleSystem.ReleaseChunk(key.cx, key.cz);
            _fluidSystem.InvalidateChunkActivityMask(key.cx, key.cz);
            _skyOcclusionMaps.Remove(key);
            _snowSystem.ReleaseChunk(key.cx, key.cz);
            _fluidKinematicsPool.ReleaseChunk(key.cx, key.cz);
            _fluidKinematicsViewMap.Remove(key);
            _chunkMeshFilters.Remove(key);
            _fluidMeshFilters.Remove(key);
            _chunkMeshRenderers.Remove(key);
            _fluidMeshRenderers.Remove(key);
            _chunkColliders.Remove(key);
            _chunkSubMeshCache.Remove(key);
            _meshedWithAll8Neighbors.Remove(key);
            _dirtyChunks.Remove(key);
            _dirtyFluidChunks.Remove(key);
            _activeFluidChunks.Remove(key);
            _lastUploadedFluidVisualHash.Remove(key);
            _chunkDirtyFlags.Remove(key);
            _chunkHydrologyClocks.Remove(key);
            _viewConePolicy.NotifyChunkUnloaded(key.cx, key.cz);
            _spawnedForageChunks.Remove(key);
            _horizonMeshedDeltaCount++;
            _horizonUnloadDirty = true;
        }

        private void DeactivateAnalyticalSafetyFloor()
        {
            if (_analyticalSafetyFloorActive && _analyticalSafetyFloorGo != null)
            {
                _analyticalSafetyFloorGo.SetActive(false);
                _analyticalSafetyFloorActive = false;
            }
        }

        private void EnsurePlayerImmediateSupportChunksLoaded(int pCx, int pCz)
        {
            // Faz M1: Ana thread'de senkron 3x3 chunk uretimi TAMAMEN kaldirildi!
            // Oyuncunun altindaki chunk henuz arka plan iscilerinden gelmediyse veya collider'i pisiriliyorsa
            // SampleIslandTopSurfaceY tabanli hafif bir analitik guvenlik tabani (BoxCollider) acilir;
            // gercek chunk & collider hazir olunca otomatik serbest birakilir.
            var centerKey = (pCx, pCz);
            bool chunkLoaded = _worldChunks.ContainsKey(centerKey);
            bool realColliderReady = chunkLoaded &&
                                     _chunkColliders.TryGetValue(centerKey, out MeshCollider? centerMc) &&
                                     centerMc != null &&
                                     centerMc.enabled &&
                                     centerMc.sharedMesh != null &&
                                     centerMc.sharedMesh.vertexCount >= 3;
            if (realColliderReady)
            {
                DeactivateAnalyticalSafetyFloor();
                return;
            }

            if (_analyticalSafetyFloorGo == null)
            {
                var floorGo = new GameObject("AnalyticalSafetyFloor_Temp");
                ApplyVoxelTerrainLayer(floorGo);
                BoxCollider bc = floorGo.AddComponent<BoxCollider>();
                bc.size = new Vector3(16.0f, 2.0f, 16.0f);
                bc.center = Vector3.zero;
                _analyticalSafetyFloorGo = floorGo;
            }

            float surfY = StratocraftFloatingIslandWorldGen.SampleIslandTopSurfaceY(transform.position.x, transform.position.z);
            _analyticalSafetyFloorGo.transform.position = new Vector3(pCx * 16.0f + 8.0f, surfY - 1.0f, pCz * 16.0f + 8.0f);
            if (!_analyticalSafetyFloorActive)
            {
                _analyticalSafetyFloorGo.SetActive(true);
                _analyticalSafetyFloorActive = true;
            }
        }

        private void UpdatePlayerFlightVelocityEstimate()
        {
            Vector3 currPos = transform.position;
            float dt = Mathf.Max(Time.deltaTime, 0.001f);
            if (_hasPrevStreamPlayerPos)
            {
                float dx = currPos.x - _prevStreamPlayerPos.x;
                float dz = currPos.z - _prevStreamPlayerPos.z;
                float distSq = dx * dx + dz * dz;
                // Isinlanma (teleport) ziplamalarinda hiz tahminini bozma
                if (distSq < 250.0f * 250.0f)
                {
                    Vector2 instVel = new Vector2(dx / dt, dz / dt);
                    Vector2 bridgeVel = new Vector2(_movementBridge.MovementState.VelocityX, _movementBridge.MovementState.VelocityZ);
                    if (bridgeVel.sqrMagnitude > instVel.sqrMagnitude)
                    {
                        instVel = bridgeVel;
                    }
                    _smoothedPlayerVelXZ = Vector2.Lerp(_smoothedPlayerVelXZ, instVel, Mathf.Clamp01(dt * 10.0f));
                }
                else
                {
                    _smoothedPlayerVelXZ = Vector2.zero;
                }
            }
            else
            {
                _smoothedPlayerVelXZ = new Vector2(_movementBridge.MovementState.VelocityX, _movementBridge.MovementState.VelocityZ);
                _hasPrevStreamPlayerPos = true;
            }
            _prevStreamPlayerPos = currPos;
            _cachedPlayerHorizSpeedMps = _smoothedPlayerVelXZ.magnitude;
        }

        private BackgroundStreamSlot EnsureBackgroundStreamSlot(int slotIndex)
        {
            BackgroundStreamSlot? slot = _bgStreamSlots[slotIndex];
            if (slot == null)
            {
                slot = new BackgroundStreamSlot();
                int capturedSlotIndex = slotIndex;
                slot.RunBatchActionCached = () => RunBgStreamSpawnSlotBatch(_bgStreamSlots[capturedSlotIndex]);
                _bgStreamSlots[slotIndex] = slot;
            }
            return slot;
        }

        private void CollectVelocityPredictiveSpawnCandidates(
            int pCx,
            int pCz,
            Vector2 camFwd2D,
            in ViewConeConfig vcCfg,
            int spawnBudget,
            bool infinite,
            int minCoord,
            int maxCoord)
        {
            _chunksToSpawnScratch.Clear();
            _chunksToSpawnDedupScratch.Clear();
            if (spawnBudget <= 0) return;

            // 1) Mutlak oncelik: oyuncunun altindaki 3x3 destek chunklari (arka planda aninda uretilsin)
            for (int r = 0; r <= 1 && _chunksToSpawnScratch.Count < spawnBudget; r++)
            {
                for (int dz = -r; dz <= r && _chunksToSpawnScratch.Count < spawnBudget; dz++)
                {
                    for (int dx = -r; dx <= r && _chunksToSpawnScratch.Count < spawnBudget; dx++)
                    {
                        if (Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dz)) != r) continue;
                        int cx = infinite ? pCx + dx : Mathf.Clamp(pCx + dx, minCoord, maxCoord);
                        int cz = infinite ? pCz + dz : Mathf.Clamp(pCz + dz, minCoord, maxCoord);
                        var k = (cx, cz);
                        if (_worldChunks.ContainsKey(k) || _inFlightStreamCoords.Contains(k) || !_chunksToSpawnDedupScratch.Add(k)) continue;
                        _chunksToSpawnScratch.Add(k);
                    }
                }
            }

            if (_chunksToSpawnScratch.Count >= spawnBudget) return;

            // 2) Hiz-ongorulu (pos + vel * 1.5s) projeksiyon merkezi & yon vektoru
            float speed = _cachedPlayerHorizSpeedMps;
            Vector2 leadDir2D = speed > 2.0f ? (_smoothedPlayerVelXZ / speed) : camFwd2D;
            int maxDataRadius = ActiveChunkRadius + 1;
            int predCx = pCx;
            int predCz = pCz;
            if (speed > 2.0f)
            {
                float projX = transform.position.x + _smoothedPlayerVelXZ.x * VelocityProjectionLeadSeconds;
                float projZ = transform.position.z + _smoothedPlayerVelXZ.y * VelocityProjectionLeadSeconds;
                int rawPredCx = Mathf.FloorToInt(projX / 16f);
                int rawPredCz = Mathf.FloorToInt(projZ / 16f);
                int maxLeadChunks = Math.Max(2, maxDataRadius);
                predCx = pCx + Mathf.Clamp(rawPredCx - pCx, -maxLeadChunks, maxLeadChunks);
                predCz = pCz + Mathf.Clamp(rawPredCz - pCz, -maxLeadChunks, maxLeadChunks);
                if (!infinite)
                {
                    predCx = Mathf.Clamp(predCx, minCoord, maxCoord);
                    predCz = Mathf.Clamp(predCz, minCoord, maxCoord);
                }

                // Ucus dogrultusundaki koridor (pCx,pCz) -> (predCx,predCz) boyunca ilerideki chunklari ilk siraya al
                int steps = Math.Max(1, Mathf.Max(Mathf.Abs(predCx - pCx), Mathf.Abs(predCz - pCz)));
                for (int s = 1; s <= steps && _chunksToSpawnScratch.Count < spawnBudget; s++)
                {
                    float t = (float)s / steps;
                    int scx = Mathf.RoundToInt(Mathf.Lerp(pCx, predCx, t));
                    int scz = Mathf.RoundToInt(Mathf.Lerp(pCz, predCz, t));
                    for (int oz = -1; oz <= 1 && _chunksToSpawnScratch.Count < spawnBudget; oz++)
                    {
                        for (int ox = -1; ox <= 1 && _chunksToSpawnScratch.Count < spawnBudget; ox++)
                        {
                            int cx = infinite ? scx + ox : Mathf.Clamp(scx + ox, minCoord, maxCoord);
                            int cz = infinite ? scz + oz : Mathf.Clamp(scz + oz, minCoord, maxCoord);
                            if (Mathf.Max(Mathf.Abs(cx - pCx), Mathf.Abs(cz - pCz)) > maxDataRadius + 2) continue;
                            var k = (cx, cz);
                            if (_worldChunks.ContainsKey(k) || _inFlightStreamCoords.Contains(k) || !_chunksToSpawnDedupScratch.Add(k)) continue;
                            _chunksToSpawnScratch.Add(k);
                        }
                    }
                }
            }

            if (_chunksToSpawnScratch.Count >= spawnBudget) return;

            if (Stage1GameSettings.EnableViewConeChunkStreaming)
            {
                _isChunkLoadedOrInFlightDelegateCached ??= IsChunkLoadedOrInFlightPredicate;
                int remaining = spawnBudget - _chunksToSpawnScratch.Count;
                _viewConePolicy.CollectPrioritizedSpawnCandidates(
                    predCx,
                    predCz,
                    leadDir2D.x,
                    leadDir2D.y,
                    in vcCfg,
                    _isChunkLoadedOrInFlightDelegateCached,
                    _viewConeSpawnScratch,
                    remaining,
                    minCoord,
                    maxCoord);
                for (int i = 0; i < _viewConeSpawnScratch.Count && _chunksToSpawnScratch.Count < spawnBudget; i++)
                {
                    var k = _viewConeSpawnScratch[i];
                    if (_chunksToSpawnDedupScratch.Add(k))
                    {
                        _chunksToSpawnScratch.Add(k);
                    }
                }
                return;
            }

            // 3) Kalan aktif yaricapi oncelikle ucus/bakis onundeki koni, sonra 360 derece olarak doldur
            for (int r = 2; r <= maxDataRadius && _chunksToSpawnScratch.Count < spawnBudget; r++)
            {
                for (int pass = 0; pass < 2 && _chunksToSpawnScratch.Count < spawnBudget; pass++)
                {
                    for (int dz = -r; dz <= r && _chunksToSpawnScratch.Count < spawnBudget; dz++)
                    {
                        for (int dx = -r; dx <= r && _chunksToSpawnScratch.Count < spawnBudget; dx++)
                        {
                            if (Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dz)) != r) continue;
                            int cx = infinite
                                ? pCx + dx
                                : Mathf.Clamp(pCx + dx, minCoord, maxCoord);
                            int cz = infinite
                                ? pCz + dz
                                : Mathf.Clamp(pCz + dz, minCoord, maxCoord);
                            var k = (cx, cz);
                            if (_worldChunks.ContainsKey(k) || _inFlightStreamCoords.Contains(k)) continue;

                            if (pass == 0)
                            {
                                Vector2 dir = new Vector2(dx, dz).normalized;
                                if (Vector2.Dot(leadDir2D, dir) < -0.15f) continue;
                            }

                            if (!_chunksToSpawnDedupScratch.Add(k)) continue;
                            _chunksToSpawnScratch.Add(k);
                        }
                    }
                }
            }
        }

        private void StepDynamicContinentChunkStreaming()
        {
            _streamIntegrateStopwatch.Restart();
            UpdatePlayerFlightVelocityEstimate();
            int pCx = Mathf.FloorToInt(transform.position.x / 16f);
            int pCz = Mathf.FloorToInt(transform.position.z / 16f);
            EnsurePlayerImmediateSupportChunksLoaded(pCx, pCz);
            PollCompletedAsyncColliderBakes(pCx, pCz);
            UpdateNearPlayerColliderRing(pCx, pCz);
            SyncVisibleSettlementsIfChunkChanged(pCx, pCz, force: false);
            PopulateNearbySurfaceForagePickups(pCx, pCz);

            double nowUnscaled = Time.unscaledTimeAsDouble;
            _persistencePipeline?.TickAsyncFlush(nowUnscaled);

            bool bgDistantMeshIdle = _pendingDistantMeshTask == null || _pendingDistantMeshTask.IsCompleted;
            if (bgDistantMeshIdle && Time.unscaledTime >= _nextDryMoisturePruneTime)
            {
                _nextDryMoisturePruneTime = Time.unscaledTime + 8.0f;
                _soilMoistureSystem.PruneCompletelyDryChunks();
            }

            Vector2 camFwd2D = ResolveCameraForward2D();
            ViewConeConfig vcCfg = BuildActiveViewConeConfig();
            _isChunkLoadedDelegateCached ??= IsChunkLoadedPredicate;
            _isChunkInFlightDelegateCached ??= IsChunkInFlightPredicate;

            // 1. Tahliye: Yuklu chunk sayisi beklenen %75 esiginin altina dusmusse karede en fazla 2 chunk bosalt
            //    (8:1 tahliye-entegrasyon asimetrisinin aktif alani 0/93'e eritmesini engeller!).
            if (bgDistantMeshIdle)
            {
                int expectedSide = 2 * ActiveChunkRadius + 1;
                int expectedLoadedThreshold = (expectedSide * expectedSide * 3) / 4;
                int maxUnloadsThisFrame = _worldChunks.Count < expectedLoadedThreshold
                    ? 2
                    : MaxRuntimeUnloadsPerFrame;

                if (Stage1GameSettings.EnableViewConeChunkStreaming)
                {
                    _viewConePolicy.EvaluateUnloadsWithGraceTimer(
                        _worldChunks.Keys,
                        pCx,
                        pCz,
                        camFwd2D.x,
                        camFwd2D.y,
                        in vcCfg,
                        nowUnscaled,
                        _chunksToUnloadScratch,
                        maxUnloadsThisFrame: maxUnloadsThisFrame,
                        isBlockedByInFlightJob: _isChunkInFlightDelegateCached);

                    for (int i = 0; i < _chunksToUnloadScratch.Count; i++)
                    {
                        UnloadChunk(_chunksToUnloadScratch[i], persistIfDirty: true);
                    }
                }
                else
                {
                    int unloadRadius = ActiveChunkRadius + 2;
                    if (pCx != _lastUnloadScanPlayerCx ||
                        pCz != _lastUnloadScanPlayerCz ||
                        ActiveChunkRadius != _lastUnloadScanRadius ||
                        _hasPendingUnloadLeftovers)
                    {
                        _chunksToUnloadScratch.Clear();
                        bool hasLeftovers = false;
                        foreach (var kv in _worldChunks)
                        {
                            int cx = kv.Key.cx, cz = kv.Key.cz;
                            if (cx >= -2 && cx <= 1 && cz >= -2 && cz <= 1) continue;
                            if (Mathf.Abs(cx - pCx) > unloadRadius || Mathf.Abs(cz - pCz) > unloadRadius)
                            {
                                if (_inFlightDistantMeshKeys.Contains(kv.Key) || _inFlightStreamCoords.Contains(kv.Key))
                                {
                                    hasLeftovers = true;
                                    continue;
                                }
                                if (_chunksToUnloadScratch.Count >= maxUnloadsThisFrame)
                                {
                                    hasLeftovers = true;
                                    break;
                                }
                                _chunksToUnloadScratch.Add(kv.Key);
                            }
                        }

                        for (int i = 0; i < _chunksToUnloadScratch.Count; i++)
                        {
                            UnloadChunk(_chunksToUnloadScratch[i], persistIfDirty: true);
                        }

                        _lastUnloadScanPlayerCx = pCx;
                        _lastUnloadScanPlayerCz = pCz;
                        _lastUnloadScanRadius = ActiveChunkRadius;
                        _hasPendingUnloadLeftovers = hasLeftovers;
                    }
                }
            }

            // 2. Faz M1: Cok-slotlu arka plan chunk akisi (4 eszamanli slot).
            // Menzil disi (bayat) chunklari zaman harcamadan at; yakin 5x5 eksikse butceyi 3.5 ms'ye cikar!
            bool infinite = StratocraftFloatingIslandWorldGen.InfiniteProceduralWorldMode;
            int minCoord = infinite ? int.MinValue : StratocraftFloatingIslandWorldGen.ContinentChunkMin;
            int maxCoord = infinite ? int.MaxValue : StratocraftFloatingIslandWorldGen.ContinentChunkMax;

            bool missingNearChunks = false;
            for (int ndz = -2; ndz <= 2 && !missingNearChunks; ndz++)
            {
                int ncz = pCz + ndz;
                if (!infinite && (ncz < minCoord || ncz > maxCoord)) continue;
                for (int ndx = -2; ndx <= 2; ndx++)
                {
                    int ncx = pCx + ndx;
                    if (!infinite && (ncx < minCoord || ncx > maxCoord)) continue;
                    if (!_worldChunks.ContainsKey((ncx, ncz)))
                    {
                        missingNearChunks = true;
                        break;
                    }
                }
            }

            double streamIntegrateBudgetMs = missingNearChunks
                ? 3.5
                : MaxStreamIntegrateBudgetMsPerFrame;
            int maxIntegrateThisFrame = (_cachedPlayerHorizSpeedMps > HighSpeedFlightThresholdMps || missingNearChunks)
                ? MaxHighSpeedStreamIntegratePerFrame
                : MaxRuntimeStreamIntegratePerFrame;
            int maxKeepRadius = ActiveChunkRadius + 1;
            int integratedThisFrame = 0;
            int freeSlotCount = 0;
            _streamIntegrateStopwatch.Restart();

            for (int s = 0; s < BackgroundStreamSlotCount; s++)
            {
                BackgroundStreamSlot slot = EnsureBackgroundStreamSlot(s);
                if (slot.Task == null)
                {
                    freeSlotCount++;
                    continue;
                }

                if (!slot.Task.IsCompleted)
                {
                    continue;
                }

                if (slot.Task.IsFaulted)
                {
                    Exception? faultEx = slot.Task.Exception?.GetBaseException() ?? slot.Task.Exception;
                    if (Time.unscaledTime >= _nextBgStreamFaultWarnTime)
                    {
                        _nextBgStreamFaultWarnTime = Time.unscaledTime + 5.0f;
                        Debug.LogWarning($"[WorldStream] Background chunk stream slot {s} faulted (batch={slot.BatchCount}): {faultEx}");
                    }
                    FlushSingleBackgroundStreamSlot(slot, returnUnusedToPool: true);
                    freeSlotCount++;
                    continue;
                }

                while (slot.IntegrateCursor < slot.BatchCount &&
                       integratedThisFrame < maxIntegrateThisFrame)
                {
                    if (integratedThisFrame >= 1 &&
                        _streamIntegrateStopwatch.Elapsed.TotalMilliseconds >= streamIntegrateBudgetMs)
                    {
                        break;
                    }

                    int idx = slot.IntegrateCursor++;
                    var coord = slot.Coords[idx];
                    int cx = coord.cx;
                    int cz = coord.cz;
                    PooledChunkSlot? pooled = slot.Pooled[idx];
                    uint[] voxArr = slot.Voxels[idx];
                    ushort[] flArr = slot.Fluids[idx];
                    MicroVoxelPool4096?[] mpArr = slot.MicroPools[idx];
                    slot.Pooled[idx] = null;
                    slot.Voxels[idx] = null!;
                    slot.Fluids[idx] = null!;
                    slot.MicroPools[idx] = null!;
                    _inFlightStreamCoords.Remove(coord);

                    int chebToPlayer = Mathf.Max(Mathf.Abs(cx - pCx), Mathf.Abs(cz - pCz));
                    if (chebToPlayer <= maxKeepRadius && !_worldChunks.ContainsKey(coord) && voxArr != null && flArr != null)
                    {
                        RegisterPrepopulatedDynamicContinentChunk(
                            cx, cz, voxArr, flArr, pooled, in slot.AuxRestore[idx], mpArr);
                        integratedThisFrame++;
                    }
                    else if (pooled != null)
                    {
                        if (_chunkPool.Count < MaxPooledChunkSlots)
                        {
                            _chunkPool.Push(pooled);
                        }
                        else
                        {
                            DestroyUnusedPooledChunkSlot(pooled);
                        }
                    }
                }

                if (slot.IntegrateCursor >= slot.BatchCount)
                {
                    slot.Task = null;
                    slot.BatchCount = 0;
                    slot.IntegrateCursor = 0;
                    freeSlotCount++;
                }
            }

            if (freeSlotCount <= 0)
            {
                return;
            }

            int totalSpawnBudget = (_initialStreamCompleted || _worldChunks.Count >= 49)
                ? Math.Min(MaxStreamSpawnBatch, freeSlotCount * MaxChunksPerBgStreamSlot)
                : Math.Min(8, MaxStreamSpawnBatch);

            CollectVelocityPredictiveSpawnCandidates(
                pCx,
                pCz,
                camFwd2D,
                in vcCfg,
                totalSpawnBudget,
                infinite,
                minCoord,
                maxCoord);

            if (_chunksToSpawnScratch.Count > 0)
            {
                if (_initialStreamCompleted || _worldChunks.Count >= 49)
                {
                    _initialStreamCompleted = true;
                    int cursor = 0;
                    for (int s = 0; s < BackgroundStreamSlotCount && cursor < _chunksToSpawnScratch.Count; s++)
                    {
                        BackgroundStreamSlot slot = EnsureBackgroundStreamSlot(s);
                        if (slot.Task != null) continue;
                        int take = Math.Min(MaxChunksPerBgStreamSlot, _chunksToSpawnScratch.Count - cursor);
                        StartBackgroundContinentChunkBatchOnSlot(slot, _chunksToSpawnScratch, cursor, take);
                        cursor += take;
                    }
                }
                else
                {
                    if (_chunksToSpawnScratch.Count > 8)
                    {
                        _chunksToSpawnScratch.RemoveRange(8, _chunksToSpawnScratch.Count - 8);
                    }
                    SpawnDynamicContinentChunksBatchParallel(_chunksToSpawnScratch);
                }
            }
            else if (_inFlightStreamCoords.Count == 0)
            {
                _initialStreamCompleted = true;
            }
        }

        private static void DestroyUnusedPooledChunkSlot(PooledChunkSlot slot)
        {
            if (slot.SolidMf != null && slot.SolidMf.sharedMesh != null &&
                slot.SolidMf.sharedMesh.name.StartsWith("DynamicSeamlessChunk_", StringComparison.Ordinal))
            {
                Destroy(slot.SolidMf.sharedMesh);
                slot.SolidMf.sharedMesh = null;
            }
            if (slot.FluidMf != null && slot.FluidMf.sharedMesh != null &&
                slot.FluidMf.sharedMesh.name.StartsWith("DynamicFluidSurface_", StringComparison.Ordinal))
            {
                Destroy(slot.FluidMf.sharedMesh);
                slot.FluidMf.sharedMesh = null;
            }
            if (slot.ChunkGo != null)
            {
                Destroy(slot.ChunkGo);
            }
        }

        private void RunBgStreamSpawnSlotItem(BackgroundStreamSlot slot, int i)
        {
            var (cx, cz) = slot.Coords[i];
            ChunkPersistencePipeline? persistenceRef = slot.PersistenceRef;
            if (persistenceRef != null &&
                persistenceRef.TryRestoreChunkIntoBuffers(cx, cz, slot.Voxels[i], slot.Fluids[i], out ChunkAuxRestoreData aux))
            {
                slot.AuxRestore[i] = aux;
                if (slot.MicroPools[i] != null)
                {
                    Array.Clear(slot.MicroPools[i], 0, slot.MicroPools[i].Length);
                }
            }
            else
            {
                slot.AuxRestore[i] = default;
                PopulateChunkVoxelsFluidsAndMicroPools(cx, cz, slot.Voxels[i], slot.Fluids[i], slot.MicroPools[i]);
            }
        }

        private void RunBgStreamSpawnSlotBatch(BackgroundStreamSlot slot)
        {
            int capturedCount = slot.CapturedCount;
            for (int i = 0; i < capturedCount; i++)
            {
                RunBgStreamSpawnSlotItem(slot, i);
            }
        }

        private void StartBackgroundContinentChunkBatchOnSlot(
            BackgroundStreamSlot slot,
            List<(int cx, int cz)> batchCoords,
            int offset,
            int count)
        {
            int clampedCount = Mathf.Min(count, MaxChunksPerBgStreamSlot);
            if (clampedCount <= 0) return;

            for (int i = 0; i < clampedCount; i++)
            {
                var coord = batchCoords[offset + i];
                slot.Coords[i] = coord;
                slot.AuxRestore[i] = default;
                _inFlightStreamCoords.Add(coord);
                if (_chunkPool.Count > 0)
                {
                    PooledChunkSlot pooled = _chunkPool.Pop();
                    slot.Pooled[i] = pooled;
                    slot.Voxels[i] = pooled.Voxels;
                    slot.Fluids[i] = pooled.Fluids;
                    slot.MicroPools[i] = EnsureAndResetChunkMicroPools(pooled.MicroPools);
                }
                else
                {
                    // KRITIK: ASLA ??= kullanma! Aksi halde _worldChunks'taki canli bir chunk'in dizisi ezilir!
                    slot.Pooled[i] = null;
                    slot.Voxels[i] = new uint[65536];
                    slot.Fluids[i] = new ushort[65536];
                    slot.MicroPools[i] = new MicroVoxelPool4096?[SubChunkCountY];
                }
            }

            slot.BatchCount = clampedCount;
            slot.IntegrateCursor = 0;
            slot.CapturedCount = clampedCount;
            slot.PersistenceRef = _persistencePipeline;
            slot.Task = System.Threading.Tasks.Task.Run(slot.RunBatchActionCached!);
        }

        private void FlushSingleBackgroundStreamSlot(BackgroundStreamSlot slot, bool returnUnusedToPool)
        {
            if (slot.Task != null)
            {
                try
                {
                    slot.Task.GetAwaiter().GetResult();
                }
                catch
                {
                    // Kapatma / tohum yenileme sirasinda gorev hatasini yut
                }
                slot.Task = null;
            }

            for (int i = slot.IntegrateCursor; i < slot.BatchCount; i++)
            {
                _inFlightStreamCoords.Remove(slot.Coords[i]);
                if (returnUnusedToPool)
                {
                    PooledChunkSlot? pooled = slot.Pooled[i];
                    if (pooled != null)
                    {
                        if (_chunkPool.Count < MaxPooledChunkSlots)
                        {
                            _chunkPool.Push(pooled);
                        }
                        else
                        {
                            DestroyUnusedPooledChunkSlot(pooled);
                        }
                        slot.Pooled[i] = null;
                    }
                }
            }

            for (int i = 0; i < slot.Voxels.Length; i++)
            {
                slot.Pooled[i] = null;
                slot.Voxels[i] = null!;
                slot.Fluids[i] = null!;
                slot.MicroPools[i] = null!;
            }

            slot.BatchCount = 0;
            slot.IntegrateCursor = 0;
            slot.CapturedCount = 0;
        }

        private void FlushPendingBackgroundStreamBatch(bool returnUnusedToPool)
        {
            for (int s = 0; s < BackgroundStreamSlotCount; s++)
            {
                BackgroundStreamSlot? slot = _bgStreamSlots[s];
                if (slot != null)
                {
                    FlushSingleBackgroundStreamSlot(slot, returnUnusedToPool);
                }
            }
            _inFlightStreamCoords.Clear();
        }

        private void FlushPendingBackgroundDistantMeshBatch()
        {
            if (_pendingDistantMeshTask != null)
            {
                try
                {
                    _pendingDistantMeshTask.GetAwaiter().GetResult();
                }
                catch
                {
                    // Kapatma / tohum yenileme sirasinda gorev hatasini yut
                }
                _pendingDistantMeshTask = null;
            }

            _inFlightDistantMeshKeys.Clear();
            _bgDistantMeshSolidMap.Clear();
            _bgDistantMeshFluidMap.Clear();
            _bgDistantMeshMicroMap.Clear();
            _bgDistantFluidSnapshotUsedCount = 0;
            _bgDistantMeshSoilMap.Clear();
            _bgDistantMeshSalinityMap.Clear();
            _bgDistantMeshSnowMap.Clear();
            _bgDistantMeshSkyMap.Clear();
            _bgDistantMeshBatchCount = 0;
            _bgDistantMeshIntegrateCursor = 0;
        }

        private void SpawnDynamicContinentChunksBatchParallel(List<(int cx, int cz)> batchCoords)
        {
            int count = Mathf.Min(batchCoords.Count, MaxStreamSpawnBatch);
            for (int i = 0; i < count; i++)
            {
                _spawnBatchAuxRestore[i] = default;
                if (_chunkPool.Count > 0)
                {
                    PooledChunkSlot slot = _chunkPool.Pop();
                    _spawnBatchPooled[i] = slot;
                    _spawnBatchVoxels[i] = slot.Voxels;
                    _spawnBatchFluids[i] = slot.Fluids;
                    _spawnBatchMicroPools[i] = EnsureAndResetChunkMicroPools(slot.MicroPools);
                }
                else
                {
                    _spawnBatchPooled[i] = null;
                    _spawnBatchVoxels[i] = new uint[65536];
                    _spawnBatchFluids[i] = new ushort[65536];
                    _spawnBatchMicroPools[i] = new MicroVoxelPool4096?[SubChunkCountY];
                }
            }

            // Paket 4C-2: Once kaliciliktan (RAM LRU / .sregion V3) geri yukle, yoksa paralel prosedurel uret
            ChunkPersistencePipeline? persistenceRef = _persistencePipeline;
            if (count == 1)
            {
                var (cx, cz) = batchCoords[0];
                if (persistenceRef != null &&
                    persistenceRef.TryRestoreChunkIntoBuffers(cx, cz, _spawnBatchVoxels[0], _spawnBatchFluids[0], out ChunkAuxRestoreData aux))
                {
                    _spawnBatchAuxRestore[0] = aux;
                }
                else
                {
                    _spawnBatchAuxRestore[0] = default;
                    PopulateChunkVoxelsFluidsAndMicroPools(cx, cz, _spawnBatchVoxels[0], _spawnBatchFluids[0], _spawnBatchMicroPools[0]);
                }
            }
            else if (count > 1)
            {
                System.Threading.Tasks.Parallel.For(0, count, GetHalfCoreParallelOptions(), i =>
                {
                    var (cx, cz) = batchCoords[i];
                    if (persistenceRef != null &&
                        persistenceRef.TryRestoreChunkIntoBuffers(cx, cz, _spawnBatchVoxels[i], _spawnBatchFluids[i], out ChunkAuxRestoreData aux))
                    {
                        _spawnBatchAuxRestore[i] = aux;
                    }
                    else
                    {
                        _spawnBatchAuxRestore[i] = default;
                        PopulateChunkVoxelsFluidsAndMicroPools(cx, cz, _spawnBatchVoxels[i], _spawnBatchFluids[i], _spawnBatchMicroPools[i]);
                    }
                });
            }

            for (int i = 0; i < count; i++)
            {
                var (cx, cz) = batchCoords[i];
                uint[] voxArr = _spawnBatchVoxels[i];
                ushort[] flArr = _spawnBatchFluids[i];
                MicroVoxelPool4096?[] mpArr = _spawnBatchMicroPools[i];
                PooledChunkSlot? slot = _spawnBatchPooled[i];
                _spawnBatchVoxels[i] = null!;
                _spawnBatchFluids[i] = null!;
                _spawnBatchMicroPools[i] = null!;
                _spawnBatchPooled[i] = null;
                RegisterPrepopulatedDynamicContinentChunk(cx, cz, voxArr, flArr, slot, in _spawnBatchAuxRestore[i], mpArr);
            }
            _forceFrustumRefreshNextFrame = true;
        }

        private Material? ResolveFluidSurfaceMaterial()
        {
            if (_sharedFluidMaterial != null) return _sharedFluidMaterial;
            Shader? fluidShader = Shader.Find("Stratocraft/FluidSurface");
            if (fluidShader != null)
            {
                _sharedFluidMaterial = new Material(fluidShader) { name = "Mat_Stratocraft_FluidSurface_Runtime" };
                return _sharedFluidMaterial;
            }
            return SharedVoxelMaterial;
        }

        private void CreateAndRegisterDynamicContinentChunk(int cx, int cz)
        {
            ChunkAuxRestoreData aux = default;
            if (_chunkPool.Count > 0)
            {
                PooledChunkSlot slot = _chunkPool.Pop();
                MicroVoxelPool4096?[] mp = EnsureAndResetChunkMicroPools(slot.MicroPools);
                if (_persistencePipeline == null ||
                    !_persistencePipeline.TryRestoreChunkIntoBuffers(cx, cz, slot.Voxels, slot.Fluids, out aux))
                {
                    aux = default;
                    PopulateChunkVoxelsFluidsAndMicroPools(cx, cz, slot.Voxels, slot.Fluids, mp);
                }
                RegisterPrepopulatedDynamicContinentChunk(cx, cz, slot.Voxels, slot.Fluids, slot, in aux, mp);
            }
            else
            {
                uint[] voxels = new uint[65536];
                ushort[] fluids = new ushort[65536];
                var mp = new MicroVoxelPool4096?[SubChunkCountY];
                if (_persistencePipeline == null ||
                    !_persistencePipeline.TryRestoreChunkIntoBuffers(cx, cz, voxels, fluids, out aux))
                {
                    aux = default;
                    PopulateChunkVoxelsFluidsAndMicroPools(cx, cz, voxels, fluids, mp);
                }
                RegisterPrepopulatedDynamicContinentChunk(cx, cz, voxels, fluids, null, in aux, mp);
            }
        }

        private void ApplyChunkRestoreMaterializationAndDeltasBeforeMeshing(
            int cx,
            int cz,
            uint[] voxels,
            ushort[] fluids,
            in ChunkAuxRestoreData auxRestore)
        {
            var key = (cx, cz);
            _skyOcclusionMaps.TryGetValue(key, out ChunkSkyOcclusionMap256? skyMap);
            int sliceLen = Math.Min(voxels.Length, 16 * MaxEditableVoxelY * 16);

            if (auxRestore.RestoredFromPersistence)
            {
                if (auxRestore.SparseSoilMoisture != null && auxRestore.SparseSoilMoisture.Length > 0)
                {
                    _soilMoistureSystem.ImportSparseMoisture(cx, cz, auxRestore.SparseSoilMoisture);
                }
                if (auxRestore.SnowSwe256 != null)
                {
                    _snowSystem.ImportSweUnits256(cx, cz, auxRestore.SnowSwe256);
                }
                if (auxRestore.SalinityBits1024 != null)
                {
                    _salinityBitset.ImportChunkBits(cx, cz, auxRestore.SalinityBits1024);
                }
                if (auxRestore.DirtyFlags != ChunkDirtyFlags.None)
                {
                    _chunkDirtyFlags[key] = auxRestore.DirtyFlags;
                }

                // Ekran-disi biriken iklim catch-up damgasi varsa kisa/hizli yakalama uygula
                if (_chunkDeltaLog.TryConsumeClimateCatchUpStamp(cx, cz, out ChunkClimateCatchUpStamp stamp) && skyMap != null)
                {
                    ApplyOffScreenClimateCatchUpToChunk(cx, cz, voxels, fluids, skyMap, in stamp);
                }
            }
            else if (skyMap != null)
            {
                // Pristine prosedurel chunk: ilk mesh'lenmeden ONCE WorldHydrologyLedger birikimini (islak toprak, kar, canak golet) materyalize et!
                ChunkHydrologyMaterializer.MaterializationResult matRes = ChunkHydrologyMaterializer.MaterializeChunkFromLedger(
                    cx,
                    cz,
                    voxels.AsSpan(0, sliceLen),
                    fluids.AsSpan(0, Math.Min(fluids.Length, sliceLen)),
                    skyMap,
                    _worldHydrologyLedger,
                    _soilMoistureSystem,
                    _snowSystem,
                    _salinityBitset,
                    MaxEditableVoxelY,
                    StratocraftFloatingIslandWorldGen.SeaLevelY,
                    spawnSettledPonding: true);
                if (matRes.AppliedMoisture) MarkChunkDirtyFlag(key, ChunkDirtyFlags.Moisture);
                if (matRes.AppliedSnow) MarkChunkDirtyFlag(key, ChunkDirtyFlags.Snow);
                if (matRes.AppliedPonding) MarkChunkDirtyFlag(key, ChunkDirtyFlags.Fluid);
            }

            // Paket 4C-3: Ekran-disi yaratik/savas/yikim deltalarini MESH'LEMEDEN ONCE uygula!
            _chunkLootDropScratch.Clear();
            int appliedDeltas = _chunkDeltaLog.DrainAndApply(
                cx,
                cz,
                voxels.AsSpan(0, sliceLen),
                fluids.AsSpan(0, Math.Min(fluids.Length, sliceLen)),
                MaxEditableVoxelY,
                out ushort deltaDirtyMask,
                out bool deltaFluidMutated,
                _chunkLootDropScratch,
                retainVoxelReplayOverlay: !auxRestore.RestoredFromPersistence,
                replayProceduralOverlay: !auxRestore.RestoredFromPersistence);

            if (appliedDeltas > 0 || deltaDirtyMask != 0)
            {
                RebuildChunkSkyOcclusionMap(cx, cz, voxels);
                MarkChunkDirtyFlag(key, ChunkDirtyFlags.Terrain);
            }
            if (deltaFluidMutated)
            {
                MarkChunkDirtyFlag(key, ChunkDirtyFlags.Fluid);
                WakeChunkAndNeighborsFluid(key);
            }
            if (_chunkLootDropScratch.Count > 0)
            {
                SpawnOffScreenLootDropsFromScratch();
            }

            _chunkHydrologyClocks[key] = new ChunkHydrologyClock
            {
                LastStepGameSec = _totalSimulatedGameSeconds,
                LastStepRealSec = Time.unscaledTimeAsDouble
            };
        }

        private void ApplyOffScreenClimateCatchUpToChunk(
            int cx,
            int cz,
            uint[] voxels,
            ushort[] fluids,
            ChunkSkyOcclusionMap256 skyMap,
            in ChunkClimateCatchUpStamp stamp)
        {
            int sliceLen = Math.Min(voxels.Length, 16 * MaxEditableVoxelY * 16);
            if (stamp.AccumulatedSnowSweMm > 0.25f)
            {
                float simSec = 3600.0f;
                float eqSnowMmHr = Mathf.Clamp(stamp.AccumulatedSnowSweMm, 0.25f, 40.0f);
                _snowSystem.StepChunkSnowAccumulationDriftAndMelt(
                    cx, cz, voxels.AsSpan(0, sliceLen), fluids.AsSpan(0, Math.Min(fluids.Length, sliceLen)),
                    skyMap, _soilMoistureSystem, _salinityBitset, MaxEditableVoxelY,
                    eqSnowMmHr, 1.0f, Mathf.Min(-1.0f, stamp.LastAirTempCelsius), 0f,
                    new System.Numerics.Vector2(stamp.LastWindX, stamp.LastWindZ),
                    ReadOnlySpan<ThermalHeatSourcePoint>.Empty, simSec,
                    out ushort snowDirty, out bool meltFluid);
                if (snowDirty != 0) MarkChunkDirtyFlag((cx, cz), ChunkDirtyFlags.Snow);
                if (meltFluid) MarkChunkDirtyFlag((cx, cz), ChunkDirtyFlags.Fluid);
            }
            if (stamp.AccumulatedRainMm > 0.25f)
            {
                float eqRainMmHr = Mathf.Clamp(stamp.AccumulatedRainMm, 0.25f, 45.0f);
                _waterCycleSystem.StepRainSurfaceWettingAndPonding(
                    cx, cz, voxels.AsSpan(0, sliceLen), fluids.AsSpan(0, Math.Min(fluids.Length, sliceLen)),
                    _soilMoistureSystem, MaxEditableVoxelY, eqRainMmHr, stamp.LastAirTempCelsius, 3600.0f,
                    out ushort rainDirty, out bool rainFluid, skyMap, _salinityBitset);
                if (rainDirty != 0) MarkChunkDirtyFlag((cx, cz), ChunkDirtyFlags.Moisture);
                if (rainFluid) MarkChunkDirtyFlag((cx, cz), ChunkDirtyFlags.Fluid);
            }
        }

        private void SpawnOffScreenLootDropsFromScratch()
        {
            for (int i = 0; i < _chunkLootDropScratch.Count; i++)
            {
                if (_miningCtrl.ActiveDroppedWorldItemCount >= 220) break;
                OffScreenLootDropRecord rec = _chunkLootDropScratch[i];
                float wy = rec.WorldY > 1.0f
                    ? rec.WorldY
                    : (StratocraftFloatingIslandWorldGen.SampleIslandTopSurfaceY(rec.WorldX, rec.WorldZ) + 0.35f);
                if (VoxelSurfaceNetsGroundSampler.TrySampleSurfaceHeightAndNormal(
                        rec.WorldX, rec.WorldZ, wy + 1.5f, 4.5f, _worldChunks, out float exactY, out _))
                {
                    wy = exactY + 0.22f;
                }
                string? label = rec.ReasonCode switch
                {
                    1 => "Savas Kalintisi (Ekran-Disi)",
                    2 => "Kesilmis Kutuk (Ekran-Disi)",
                    3 => "Kazilmis Kaya (Ekran-Disi)",
                    _ => null
                };
                _miningCtrl.SpawnDroppedWorldItem(
                    new Vector3(rec.WorldX, wy, rec.WorldZ),
                    rec.MaterialId,
                    shape: 1,
                    count: Math.Max(1, (int)rec.Quantity),
                    SharedVoxelMaterial,
                    label);
            }
            _chunkLootDropScratch.Clear();
        }

        private void DrainOffScreenDeltasForLoadedChunks()
        {
            if (_chunkDeltaLog.PendingDeltaChunkCount == 0) return;
            _chunkDeltaLog.CopyPendingChunkKeys(_loadedDeltaKeysScratch);
            for (int i = 0; i < _loadedDeltaKeysScratch.Count; i++)
            {
                var key = _loadedDeltaKeysScratch[i];
                if (!_worldChunks.TryGetValue(key, out uint[]? vox) || vox == null ||
                    !_fluidChunks.TryGetValue(key, out ushort[]? fl) || fl == null)
                {
                    continue;
                }

                int sliceLen = Math.Min(vox.Length, 16 * MaxEditableVoxelY * 16);
                _chunkLootDropScratch.Clear();
                int applied = _chunkDeltaLog.DrainAndApply(
                    key.cx,
                    key.cz,
                    vox.AsSpan(0, sliceLen),
                    fl.AsSpan(0, Math.Min(fl.Length, sliceLen)),
                    MaxEditableVoxelY,
                    out ushort dirtySubMask,
                    out bool fluidMutated,
                    _chunkLootDropScratch,
                    retainVoxelReplayOverlay: false,
                    replayProceduralOverlay: false);

                if (applied > 0 || dirtySubMask != 0)
                {
                    RebuildChunkSkyOcclusionMap(key.cx, key.cz, vox);
                    AddSubChunkDirtyMask(key, dirtySubMask != 0 ? dirtySubMask : AllSubChunksMask);
                    MarkChunkDirtyFlag(key, ChunkDirtyFlags.Terrain);
                }
                if (fluidMutated)
                {
                    _dirtyFluidChunks.Add(key);
                    WakeChunkAndNeighborsFluid(key);
                    MarkChunkDirtyFlag(key, ChunkDirtyFlags.Fluid);
                }
                if (_chunkLootDropScratch.Count > 0)
                {
                    SpawnOffScreenLootDropsFromScratch();
                }
            }
        }

        private void RegisterPrepopulatedDynamicContinentChunk(
            int cx, int cz, uint[] voxels, ushort[] fluids, PooledChunkSlot? pooledSlot,
            in ChunkAuxRestoreData auxRestore = default,
            MicroVoxelPool4096?[]? microPools = null)
        {
            if (_chunkContainerParent == null)
            {
                GameObject? existingParent = GameObject.Find("01_Faz1_VoxelTerrain_And_DominoWorld");
                if (existingParent == null)
                {
                    existingParent = GameObject.Find("01_Faz1_VoxelTerrain_And_DominoStructures");
                }
                _chunkContainerParent = existingParent != null ? existingParent.transform : transform.parent;
            }

            int pCx = Mathf.FloorToInt(transform.position.x / 16f);
            int pCz = Mathf.FloorToInt(transform.position.z / 16f);
            bool inNearPhysics = Mathf.Abs(cx - pCx) <= NearPhysicsColliderRadius && Mathf.Abs(cz - pCz) <= NearPhysicsColliderRadius;
            Material? fluidMat = ResolveFluidSurfaceMaterial();

            if (pooledSlot != null)
            {
                PooledChunkSlot slot = pooledSlot;
                slot.ChunkGo.name = $"VoxelChunk_{cx}_{cz}";
                ApplyVoxelTerrainLayer(slot.ChunkGo);
                slot.ChunkGo.transform.position = new Vector3(cx * 16f, 0f, cz * 16f);
                slot.FluidGo.name = $"FluidSurface_{cx}_{cz}";
                if (fluidMat != null) slot.FluidMr.sharedMaterial = fluidMat;
                slot.SolidMc.enabled = false;
                if (slot.SolidMf.sharedMesh != null)
                {
                    if (slot.SolidMf.sharedMesh.name.StartsWith("DynamicSeamlessChunk_", StringComparison.Ordinal))
                    {
                        slot.SolidMf.sharedMesh.Clear(keepVertexLayout: true);
                        slot.SolidMf.sharedMesh.name = $"DynamicSeamlessChunk_{cx}_{cz}";
                    }
                    else
                    {
                        slot.SolidMf.sharedMesh = null;
                    }
                }
                if (slot.FluidMf.sharedMesh != null)
                {
                    if (slot.FluidMf.sharedMesh.name.StartsWith("DynamicFluidSurface_", StringComparison.Ordinal))
                    {
                        slot.FluidMf.sharedMesh.Clear(keepVertexLayout: true);
                        slot.FluidMf.sharedMesh.name = $"DynamicFluidSurface_{cx}_{cz}";
                    }
                    else
                    {
                        slot.FluidMf.sharedMesh = null;
                    }
                }
                slot.SolidMr.enabled = true;
                slot.FluidMr.enabled = false;
                slot.ChunkGo.SetActive(true);

                RegisterEditableChunk(new Vector2Int(cx, cz), voxels, slot.SolidMf, slot.SolidMc, fluids, slot.FluidMf, microPools);

                if (_pooledSlotWrapperPool.Count < MaxPooledChunkSlots)
                {
                    slot.ChunkGo = null!;
                    slot.SolidMf = null!;
                    slot.SolidMr = null!;
                    slot.SolidMc = null!;
                    slot.FluidGo = null!;
                    slot.FluidMf = null!;
                    slot.FluidMr = null!;
                    slot.Voxels = null!;
                    slot.Fluids = null!;
                    slot.MicroPools = null!;
                    _pooledSlotWrapperPool.Push(slot);
                }
            }
            else
            {
                GameObject chunkGo = new GameObject($"VoxelChunk_{cx}_{cz}");
                ApplyVoxelTerrainLayer(chunkGo);
                if (_chunkContainerParent != null) chunkGo.transform.SetParent(_chunkContainerParent, false);
                chunkGo.transform.position = new Vector3(cx * 16f, 0f, cz * 16f);

                MeshFilter mf = chunkGo.AddComponent<MeshFilter>();
                MeshRenderer mr = chunkGo.AddComponent<MeshRenderer>();
                if (SharedVoxelMaterial != null) mr.sharedMaterial = SharedVoxelMaterial;
                MeshCollider mc = chunkGo.AddComponent<MeshCollider>();
                mc.enabled = inNearPhysics;

                GameObject fluidGo = new GameObject($"FluidSurface_{cx}_{cz}");
                fluidGo.transform.SetParent(chunkGo.transform, false);
                fluidGo.transform.localPosition = Vector3.zero;
                MeshFilter fluidMf = fluidGo.AddComponent<MeshFilter>();
                MeshRenderer fluidMr = fluidGo.AddComponent<MeshRenderer>();
                if (fluidMat != null) fluidMr.sharedMaterial = fluidMat;

                RegisterEditableChunk(new Vector2Int(cx, cz), voxels, mf, mc, fluids, fluidMf, microPools);
            }

            ApplyChunkRestoreMaterializationAndDeltasBeforeMeshing(cx, cz, voxels, fluids, in auxRestore);

            if (!_chunkSubMeshCache.TryGetValue((cx, cz), out var selfSub) || selfSub == null)
            {
                selfSub = PopSubMeshEntry();
                _chunkSubMeshCache[(cx, cz)] = selfSub;
            }
            else
            {
                selfSub.ResetAllDirty();
            }
            _meshedWithAll8Neighbors.Remove((cx, cz));

            bool shouldMeshSelf = Mathf.Max(Mathf.Abs(cx - pCx), Mathf.Abs(cz - pCz)) <= ActiveChunkRadius;
            if (shouldMeshSelf)
            {
                // DK-07 Cozumu: Aktif menzil icindeki chunk'lari HasAll8NeighborVoxels kilitlenmesine takilmadan ANINDA orme kuyruguna al;
                // 8 komsusu sonradan tamamlandiginda asagidaki dongu 0.000m sinir dikisi icin tek sefer yeniler!
                _dirtyChunks.Add((cx, cz));
                _dirtyFluidChunks.Add((cx, cz));
            }

            // Komsu chunk'larin 8 komsusu tamamlandiginda eger daha once tam komsulukla orulmemisse TEK SEFER kirli isaretle!
            for (int ndz = -1; ndz <= 1; ndz++)
            {
                for (int ndx = -1; ndx <= 1; ndx++)
                {
                    if (ndx == 0 && ndz == 0) continue;
                    (int cx, int cz) nKey = (cx + ndx, cz + ndz);
                    if (_worldChunks.ContainsKey(nKey) && !_meshedWithAll8Neighbors.Contains(nKey))
                    {
                        if (HasAll8NeighborVoxels(nKey.cx, nKey.cz))
                        {
                            bool shouldMeshNeighbor = Mathf.Max(Mathf.Abs(nKey.cx - pCx), Mathf.Abs(nKey.cz - pCz)) <= ActiveChunkRadius;
                            if (shouldMeshNeighbor)
                            {
                                if (_chunkSubMeshCache.TryGetValue(nKey, out var nSub) && nSub.BuiltSubChunkMask != 0)
                                {
                                    // KRITIK: BuiltSubChunkMask'i sifirlama (eski 3B mesh hâlâ ekranda); yalnizca tam remesh isaretle!
                                    nSub.DirtySubChunkMask = AllSubChunksMask;
                                }
                                _dirtyChunks.Add(nKey);
                                _dirtyFluidChunks.Add(nKey);
                            }
                        }
                    }
                }
            }

            RefreshSingleChunkVisibility((cx, cz), pCx, pCz);
        }

        private void StepFluidSimulation(float dt)
        {
            if (_lavaSolidificationSystem.ActiveCoolingRockCount > 0)
            {
                _lavaSolidificationSystem.StepCoolingVolcanicRocks(dt, _worldChunks, _dirtyChunks);
            }

            if (_activeFluidChunks.Count == 0)
            {
                _fluidTickAccumulator = 0f;
                _fluidSubTickAlpha01 = 1.0f;
                _fluidSystem.ResetFixedStepAccumulator();
                Shader.SetGlobalFloat(ShaderFluidSubTickAlphaId, 1.0f);
                return;
            }

            const int maxSubSteps = FluidSimulationSystem.MaxCatchupTicksPerFrame;
            int subStepsToRun = _fluidSystem.AdvanceFixedStepAccumulator(dt);
            _fluidTickAccumulator = _fluidSystem.SubTickAccumulatorSeconds;
            _fluidSubTickAlpha01 = _fluidSystem.SubTickAlpha01;
            Shader.SetGlobalFloat(ShaderFluidSubTickAlphaId, _fluidSubTickAlpha01);

            if (subStepsToRun <= 0)
            {
                return;
            }

            int clampedSubSteps = Time.unscaledDeltaTime > 0.030f ? 1 : Math.Min(subStepsToRun, maxSubSteps);
            int sliceVolume = 16 * MaxEditableVoxelY * 16;

            for (int subStep = 0; subStep < clampedSubSteps && _activeFluidChunks.Count > 0; subStep++)
            {
                int budgetChunks = Mathf.Clamp(_fluidSystem.MaxChunksPerTick, 6, 10);
                long fluidBatchStartTicks = System.Diagnostics.Stopwatch.GetTimestamp();
                int pSimCx = Mathf.FloorToInt(transform.position.x / 16f);
                int pSimCz = Mathf.FloorToInt(transform.position.z / 16f);

                // Paket 4B.4-A: 3-Kademeli Acliksiz (Starvation-Free) Secim:
                // dist <= 1 (oyuncunun 3x3 = 9 chunk'i) HER TIKTE %100 kosulsuz calisir; dist 2..4 dairesel adil paylasir!
                FluidSimulationSystem.SelectActiveChunksStarvationFree(
                    _activeFluidChunks,
                    pSimCx,
                    pSimCz,
                    budgetChunks,
                    _activeFluidScratch,
                    _nearRing2To4FluidKeysScratch,
                    _allActiveFluidKeysScratch,
                    ref _fluidNearRoundRobinCursor,
                    ref _fluidRoundRobinCursor,
                    out int diagNearActiveCount,
                    out int diagNearSelectedCount);

                bool anyActiveStepped = false;
                int tickParity = _fluidSystem.AdvanceTickParity();
                _fluidTickIndex++;
                if (FluidDeepDiagnosticProbe.Enabled) FluidDeepDiagnosticProbe.CurrentTickIndex = _fluidTickIndex;
                bool diagWatchStepped = false;
                int steppedCount = 0;
                long totalRemainingAcrossStepped = 0;
                int totalObsidian = 0;
                int totalSteam = 0;
                int totalSiphonTransfers = 0;

                _fluidSystem.BeginFluidTickBatch();

                for (int i = 0; i < _activeFluidScratch.Count; i++)
                {
                    var key = _activeFluidScratch[i];
                    if (!_worldChunks.TryGetValue(key, out uint[]? voxels) || voxels == null ||
                        !_fluidChunks.TryGetValue(key, out ushort[]? fluids) || fluids == null)
                    {
                        _activeFluidChunks.Remove(key);
                        _fluidSystem.InvalidateChunkActivityMask(key.cx, key.cz);
                        _fluidKinematicsPool.ReleaseChunk(key.cx, key.cz);
                        _fluidKinematicsViewMap.Remove(key);
                        continue;
                    }

                    // 1) Onbellekli 192-bit Y-katman maskesini O(1) oku (yalnizca disaridan yeni uyandirilmissa 1 kez insa edilir!)
                    ChunkFluidActivityMask activityMask = _fluidSystem.GetOrBuildActivityMask(
                        key.cx,
                        key.cz,
                        fluids.AsSpan(0, sliceVolume),
                        MaxEditableVoxelY);

                    int chebDist = Math.Max(Math.Abs(key.cx - pSimCx), Math.Abs(key.cz - pSimCz));
                    if (!_fluidSystem.ShouldStepChunkAtDistance(chebDist, _fluidTickIndex))
                    {
                        if (activityMask.HasAnyWetLayer() &&
                            _fluidKinematicsViewMap.TryGetValue(key, out IFluidKinematicsSlice? skippedKin) &&
                            skippedKin is ActiveChunkFluidKinematicsSlice skippedSlice)
                        {
                            int winStart = Math.Clamp(activityMask.MinWetY * 256, 0, sliceVolume);
                            int winEnd = Math.Clamp((activityMask.MaxWetY + 1) * 256, winStart, sliceVolume);
                            skippedSlice.SnapshotPrevMassWindow(fluids.AsSpan(0, sliceVolume), winStart, winEnd);
                        }
                        continue;
                    }

                    // 2) Toprak emilimini yalnizca islak Y-penceresinde ([MinWetY-1..MaxWetY+1]) ve 4 tikte 1 (~3.1 Hz) calistir:
                    //    40.960 hucre yerine ~256..512 hucre taranir (~100x hizlanma) ve hemen ardindan ayni tikte StepFluidGridVolumeConservative kosar!
                    bool soilChangedFluid = false;
                    if (activityMask.HasAnyWetLayer() && (((_fluidTickIndex + key.cx * 3 + key.cz * 7) & 3) == 0))
                    {
                        int soilMinY = Math.Max(1, activityMask.MinWetY - 1);
                        int soilMaxY = Math.Min(MaxEditableVoxelY - 1, activityMask.MaxWetY + 1);
                        _soilMoistureSystem.StepChunkSoilInfiltration(
                            key.cx, key.cz,
                            voxels.AsSpan(0, sliceVolume),
                            fluids.AsSpan(0, sliceVolume),
                            MaxEditableVoxelY,
                            out ushort soilVisualDirtyMask,
                            out soilChangedFluid,
                            minY: soilMinY,
                            maxYInclusive: soilMaxY);
                        if (soilVisualDirtyMask != 0)
                        {
                            AddSubChunkDirtyMask(key, soilVisualDirtyMask);
                        }
                        if (soilChangedFluid)
                        {
                            for (int wy = soilMinY; wy <= soilMaxY; wy++)
                            {
                                activityMask.MarkLayerWetAndActive(wy);
                            }
                            WakeSingleFluidChunk((key.cx - 1, key.cz));
                            WakeSingleFluidChunk((key.cx + 1, key.cz));
                            WakeSingleFluidChunk((key.cx, key.cz - 1));
                            WakeSingleFluidChunk((key.cx, key.cz + 1));
                        }
                    }

                    bool hasUnsettled = activityMask.HasAnyActiveLayer() || soilChangedFluid;
                    long remaining = 0L;
                    int obsidianCount = 0;
                    int steamCount = 0;
                    ActiveChunkFluidKinematicsSlice? kinSlice = null;

                    if (hasUnsettled)
                    {
                        anyActiveStepped = true;
                        steppedCount++;

                        kinSlice = _fluidKinematicsPool.RentOrGetAndSyncBaseline(
                            key.cx,
                            key.cz,
                            fluids.AsSpan(0, sliceVolume),
                            sliceVolume,
                            _fluidTickIndex);
                        if (kinSlice != null)
                        {
                            _fluidKinematicsViewMap[key] = kinSlice;
                        }
                        _salinityBitset.TryGetChunkBits(key.cx, key.cz, out ulong[]? salBits);

                        if (FluidDeepDiagnosticProbe.Enabled)
                        {
                            FluidCellularAutomataJob.SetDiagnosticChunkContext(key.cx, key.cz);
                            if (key.cx == FluidDeepDiagnosticProbe.WatchChunkX && key.cz == FluidDeepDiagnosticProbe.WatchChunkZ)
                                diagWatchStepped = true;
                        }
                        remaining = FluidCellularAutomataJob.StepFluidGridVolumeConservative(
                            voxels.AsSpan(0, sliceVolume),
                            fluids.AsSpan(0, sliceVolume),
                            16,
                            MaxEditableVoxelY,
                            16,
                            out obsidianCount,
                            out steamCount,
                            stepParity: tickParity,
                            salinityBits: salBits,
                            kinematicsSlice: kinSlice,
                            ref activityMask);
                        _fluidSystem.SetActivityMask(key.cx, key.cz, in activityMask);
                        MarkChunkDirtyFlag(key, ChunkDirtyFlags.Fluid);

                        totalRemainingAcrossStepped += remaining;
                        totalObsidian += obsidianCount;
                        totalSteam += steamCount;
                        totalSiphonTransfers += FluidCellularAutomataJob.LastStepSiphonTransfers;
                    }
                    else
                    {
                        remaining = activityMask.TotalWetCellCount > 0 ? 1L : 0L;
                    }

                    // 3) Faz 3.3: Serin ortamda kenar-oncelikli lav kabuklasmasi (chunk'ta lav yoksa O(1) 0.000 ms doner!)
                    int solidifiedLavaCount = _lavaSolidificationSystem.StepChunkLavaCrusting(
                        key.cx,
                        key.cz,
                        voxels.AsSpan(0, sliceVolume),
                        fluids.AsSpan(0, sliceVolume),
                        MaxEditableVoxelY,
                        FluidFixedTickSeconds,
                        s_sampleLocalAmbientTempDelegate,
                        out ushort lavaDirtySubMask,
                        skipIfKnownLavaFree: activityMask.IsInitialized != 0 && activityMask.HasAnyLava == 0);
                    int coolingLavaCells = _lavaSolidificationSystem.LastStepCoolingLavaCells;
                    if (lavaDirtySubMask != 0)
                    {
                        AddSubChunkDirtyMask(key, lavaDirtySubMask);
                        _dirtyChunks.Add(key);
                        _dirtyFluidChunks.Add(key);
                        WakeChunkAndNeighborsFluid(key);
                        anyActiveStepped = true;
                    }

                    if (obsidianCount > 0 || steamCount > 0)
                    {
                        _dirtyChunks.Add(key);
                        _dirtyFluidChunks.Add(key);
                        WakeChunkAndNeighborsFluid(key);
                        _miningCtrl.LastFeedbackText = obsidianCount > 0
                            ? $"STOKIYOMETRIK REAKSIYON: Su + Lav (>=128) -> +{obsidianCount} Dogal Obsidyen olustu!"
                            : $"BUHARLASMA: Dusuk hacimli (<128) Su + Lav temas etti, +{steamCount} hucre buharlasti!";
                    }
                    else if (solidifiedLavaCount > 0)
                    {
                        _miningCtrl.LastFeedbackText =
                            $"🔥 LAV KABUKLAŞMASI: Serin ortamda +{solidifiedLavaCount} kenar lav hücresi Sıcak Volkanik Kaya (MagmaBlock) oldu!";
                    }
                    else if (!activityMask.HasAnyActiveLayer() && coolingLavaCells <= 0)
                    {
                        // Chunk tamamen durgunlasti: aktif listeden cikar, kinematik dilimi iade et ve son durgun mesh'i muhurle!
                        _activeFluidChunks.Remove(key);
                        _fluidKinematicsPool.ReleaseChunk(key.cx, key.cz);
                        bool hadKin = _fluidKinematicsViewMap.Remove(key);
                        uint settledHash = activityMask.ComputeFastSurfaceVisualHash(fluids.AsSpan(0, sliceVolume), MaxEditableVoxelY, null);
                        if (hadKin || soilChangedFluid || !_lastUploadedFluidVisualHash.TryGetValue(key, out uint prevH) || prevH != settledHash)
                        {
                            _lastUploadedFluidVisualHash[key] = settledHash;
                            _dirtyFluidChunks.Add(key);
                            MarkFluidBorderNeighborsDirty(key, fluids, in activityMask, sliceVolume);
                        }
                    }
                    else if (remaining > 0 || soilChangedFluid)
                    {
                        // Paket 4B.2 Kosulsuz Kirletme Tamiri (#L1483): YALNIZCA gorunur ust yuzey ozeti degistiginde dirty isaretle!
                        uint nextVisualHash = activityMask.ComputeFastSurfaceVisualHash(fluids.AsSpan(0, sliceVolume), MaxEditableVoxelY, kinSlice);
                        if (soilChangedFluid || !_lastUploadedFluidVisualHash.TryGetValue(key, out uint prevHash) || prevHash != nextVisualHash)
                        {
                            _lastUploadedFluidVisualHash[key] = nextVisualHash;
                            _dirtyFluidChunks.Add(key);
                            MarkFluidBorderNeighborsDirty(key, fluids, in activityMask, sliceVolume);
                        }
                    }

                    if (steppedCount >= 4 && (System.Diagnostics.Stopwatch.GetTimestamp() - fluidBatchStartTicks) * ProfTicksToMs >= 1.5)
                    {
                        break;
                    }
                }

                _fluidSystem.EndFluidTickBatch(steppedCount);

                int seamTransfers = 0;
                if (anyActiveStepped)
                {
                    seamTransfers = FluidCellularAutomataJob.ExchangeChunkBorderFluids(
                        _worldChunks,
                        _fluidChunks,
                        MaxEditableVoxelY,
                        _dirtyFluidChunks,
                        _dirtyChunks,
                        _activeFluidScratch,
                        _activeFluidChunks,
                        _salinityBitset,
                        _fluidKinematicsPool);

                    if (seamTransfers > 0)
                    {
                        foreach (var dk in _dirtyFluidChunks)
                        {
                            _fluidSystem.InvalidateChunkActivityMask(dk.cx, dk.cz);
                            _lastUploadedFluidVisualHash.Remove(dk);
                            if (_fluidKinematicsPool.TryGetLeased(dk.cx, dk.cz, out ActiveChunkFluidKinematicsSlice? seamSlice) &&
                                seamSlice != null)
                            {
                                _fluidKinematicsViewMap[dk] = seamSlice;
                            }
                        }
                    }
                }

                if (FluidDeepDiagnosticProbe.Enabled)
                {
                    int solidBlocked = 0;
                    foreach (var df in _dirtyFluidChunks)
                    {
                        if (_dirtyChunks.Contains(df)) solidBlocked++;
                    }
                    FluidDeepDiagnosticProbe.RecordControllerTick(new FluidControllerTickRecord
                    {
                        TickIndex = _fluidTickIndex,
                        ActiveFluidChunkCount = _activeFluidChunks.Count,
                        BudgetChunks = budgetChunks,
                        NearActiveCount = diagNearActiveCount,
                        NearSelectedCount = diagNearSelectedCount,
                        NearStarvedCount = Math.Max(0, diagNearActiveCount - diagNearSelectedCount),
                        WatchChunkStepped = diagWatchStepped,
                        SeamTransfers = seamTransfers,
                        DirtyFluidCount = _dirtyFluidChunks.Count,
                        DirtySolidBlockedFluidCount = solidBlocked,
                        WakeAllDirtyCalls = 0
                    });
                }

                if (_fluidTraceRecorder.IsEnabled && steppedCount > 0 && (_fluidTickIndex & 15) == 0)
                {
                    ComputeFluidTelemetryDiagnostics(
                        sliceVolume,
                        out long globalActiveMass,
                        out int missingRenderers,
                        out int zeroMeshChunks);

                    _fluidTraceRecorder.RecordTick(
                        Path.Combine(Directory.GetCurrentDirectory(), "Logs"),
                        _activeFluidChunks.Count,
                        steppedCount,
                        totalRemainingAcrossStepped,
                        totalObsidian,
                        totalSteam,
                        tickParity,
                        globalActiveMass,
                        missingRenderers,
                        zeroMeshChunks,
                        seamTransfers,
                        totalSiphonTransfers,
                        subTickAlpha01: _fluidSubTickAlpha01,
                        leasedKinematicsSlices: _fluidKinematicsPool.LeasedCount,
                        poolCapacitySlices: ActiveChunkFluidKinematicsPool.HardMaxSlices,
                        meanFlowSpeedMps: 0f,
                        massFluxUnits: seamTransfers,
                        currentTickStride: _fluidSystem.CurrentTickStride,
                        batchMicroseconds: _fluidSystem.LastBatchMicroseconds);
                }
            }
        }

        private void StepSoilSolarDrying(float dt)
        {
            // Paket 4C-1: Kuruma artik tum haritadaki tek oyuncu hucresine gore degil,
            // StepAtmosphereSolarCloudsAndHydrology icindeki 2-halkali bulut-izdusumu hidroloji zamanlayicisinda
            // her chunk'in kendi yerel gokyuzu/yagis/sicaklik degerine gore gerceklesir.
            _ = dt;
        }

        private void StepUnderwaterCameraAndSwimmerRipples(float dt)
        {
            // 1) Oyuncu suya girdiginde/yuzdugunde shader'in 3B dalga ve kopuk halkalarini guncelle (0 B GC)
            Vector3 swimPos = _movementBridge.WaterInteractionWorldPos;
            Shader.SetGlobalVector(
                ShaderSwimmerPosId,
                new Vector4(swimPos.x, swimPos.y, swimPos.z, _movementBridge.WaterInteractionStrength01));
            Shader.SetGlobalVector(
                ShaderSwimmerVelId,
                new Vector4(
                    _movementBridge.MovementState.VelocityX,
                    _movementBridge.VerticalVelocity,
                    _movementBridge.MovementState.VelocityZ,
                    _movementBridge.WaterSplashPulse01));

            // 2) Kamera su yuzeyinin altindaysa mavi-turkuaz su alti sisi + hafif kirilma bulanikligini uygula
            float camSubmersion01 = 0f;
            byte camFluidType = 0;
            if (PlayerCamera != null)
            {
                if (PlayerCamera.nearClipPlane > 0.03f)
                {
                    PlayerCamera.nearClipPlane = 0.03f;
                }

                Vector3 camPos = PlayerCamera.transform.position;
                _movementBridge.EvaluateCameraSolidBlockShield(_worldChunks, camPos);
                int wx = Mathf.FloorToInt(camPos.x);
                int wz = Mathf.FloorToInt(camPos.z);
                int cx = wx >= 0 ? (wx >> 4) : -(((-wx) + 15) >> 4);
                int cz = wz >= 0 ? (wz >> 4) : -(((-wz) + 15) >> 4);
                int wy = Mathf.Clamp(Mathf.FloorToInt(camPos.y), 1, MaxEditableVoxelY - 2);

                if (_fluidChunks.TryGetValue((cx, cz), out ushort[]? fl) && fl != null &&
                    _worldChunks.TryGetValue((cx, cz), out uint[]? vox) && vox != null)
                {
                    int lx = wx - cx * 16;
                    int lz = wz - cz * 16;
                    int col = (lz << 4) | lx;
                    FluidCell16 curCell = new FluidCell16(fl[(wy << 8) | col]);
                    FluidCell16 aboveCell = new FluidCell16(fl[((wy + 1) << 8) | col]);

                    if (aboveCell.Type != FluidType.None && aboveCell.Mass >= 16)
                    {
                        camSubmersion01 = 1.0f;
                        camFluidType = (byte)aboveCell.Type;
                    }
                    else if (curCell.Type != FluidType.None && curCell.Mass > 0)
                    {
                        Stage1PlayerMovementBridge.ComputeEffectiveFluidSurfaceAndBed(fl.AsSpan(), vox.AsSpan(), col, wy, out _, out float surfY);
                        if (camPos.y < surfY + 0.05f)
                        {
                            camSubmersion01 = Mathf.Clamp01((surfY + 0.05f - camPos.y) / 0.22f);
                            camFluidType = (byte)curCell.Type;
                        }
                    }
                }
            }

            Shader.SetGlobalFloat(ShaderCameraSubmergedId, camSubmersion01);
            _underwaterCameraEffect.Step(PlayerCamera, camSubmersion01, camFluidType, dt);
        }

        private void MarkFluidBorderNeighborsDirty(
            (int cx, int cz) key,
            ushort[] fluids,
            in ChunkFluidActivityMask activityMask,
            int sliceVolume)
        {
            if (fluids == null)
            {
                return;
            }

            // Tamamen kuruyan (HasAnyWetLayer == false) chunk sinirindaki komsularin eski hayalet kose yuksekliklerini
            // temizlemek icin 8 komsuyu (4 kardinal + 4 capraz kose) guvenle kirlet (Devir #069 P1-2B)!
            if (!activityMask.HasAnyWetLayer())
            {
                for (int dz = -1; dz <= 1; dz++)
                {
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        if (dx == 0 && dz == 0) continue;
                        var nk = (key.cx + dx, key.cz + dz);
                        if (_fluidChunks.ContainsKey(nk))
                        {
                            _dirtyFluidChunks.Add(nk);
                        }
                    }
                }
                return;
            }

            int minY = Math.Max(0, (int)activityMask.MinWetY);
            int maxY = Math.Min(MaxEditableVoxelY - 1, (int)activityMask.MaxWetY);
            bool westWet = false;
            bool eastWet = false;
            bool southWet = false;
            bool northWet = false;

            for (int y = minY; y <= maxY; y++)
            {
                if (!activityMask.IsWetLayer(y)) continue;
                int yBase = y << 8;
                if (yBase + 256 > sliceVolume) break;

                for (int i = 0; i < 16; i++)
                {
                    // Kose normali 2-hucrelik (lx = 0..1 / 14..15) sablon okudugu icin her iki sinir sutununu da tara!
                    if (!westWet && ((fluids[yBase | (i << 4)] & 0xFFu) != 0u || (fluids[yBase | (i << 4) | 1] & 0xFFu) != 0u)) westWet = true;
                    if (!eastWet && ((fluids[yBase | (i << 4) | 15] & 0xFFu) != 0u || (fluids[yBase | (i << 4) | 14] & 0xFFu) != 0u)) eastWet = true;
                    if (!southWet && ((fluids[yBase | i] & 0xFFu) != 0u || (fluids[yBase | (1 << 4) | i] & 0xFFu) != 0u)) southWet = true;
                    if (!northWet && ((fluids[yBase | (15 << 4) | i] & 0xFFu) != 0u || (fluids[yBase | (14 << 4) | i] & 0xFFu) != 0u)) northWet = true;
                }

                if (westWet && eastWet && southWet && northWet)
                {
                    break;
                }
            }

            if (westWet && _fluidChunks.ContainsKey((key.cx - 1, key.cz))) _dirtyFluidChunks.Add((key.cx - 1, key.cz));
            if (eastWet && _fluidChunks.ContainsKey((key.cx + 1, key.cz))) _dirtyFluidChunks.Add((key.cx + 1, key.cz));
            if (southWet && _fluidChunks.ContainsKey((key.cx, key.cz - 1))) _dirtyFluidChunks.Add((key.cx, key.cz - 1));
            if (northWet && _fluidChunks.ContainsKey((key.cx, key.cz + 1))) _dirtyFluidChunks.Add((key.cx, key.cz + 1));
            // 4-chunk kose dikisleri (3x3 FluidNeighborhood3x3Cache + Marching Squares capraz kose):
            if (westWet && southWet && _fluidChunks.ContainsKey((key.cx - 1, key.cz - 1))) _dirtyFluidChunks.Add((key.cx - 1, key.cz - 1));
            if (eastWet && southWet && _fluidChunks.ContainsKey((key.cx + 1, key.cz - 1))) _dirtyFluidChunks.Add((key.cx + 1, key.cz - 1));
            if (westWet && northWet && _fluidChunks.ContainsKey((key.cx - 1, key.cz + 1))) _dirtyFluidChunks.Add((key.cx - 1, key.cz + 1));
            if (eastWet && northWet && _fluidChunks.ContainsKey((key.cx + 1, key.cz + 1))) _dirtyFluidChunks.Add((key.cx + 1, key.cz + 1));
        }

        private void ComputeFluidTelemetryDiagnostics(
            int sliceVolume,
            out long globalActiveMass,
            out int missingRenderers,
            out int zeroMeshChunks)
        {
            globalActiveMass = 0;
            missingRenderers = 0;
            zeroMeshChunks = 0;

            foreach (var key in _activeFluidChunks)
            {
                if (!_fluidChunks.TryGetValue(key, out ushort[]? fluids) || fluids == null) continue;
                int limit = Mathf.Min(sliceVolume, fluids.Length);
                ChunkFluidActivityMask mask = _fluidSystem.GetOrBuildActivityMask(
                    key.cx, key.cz, fluids.AsSpan(0, limit), MaxEditableVoxelY);
                if (!mask.HasAnyWetLayer()) continue;

                int startIdx = Math.Clamp(Math.Max(1, (int)mask.MinWetY) * 256, 256, limit);
                int endIdx = Math.Clamp(((int)mask.MaxWetY + 1) * 256, startIdx, limit);
                long chunkMass = 0;
                for (int i = startIdx; i < endIdx; i++)
                {
                    ushort raw = fluids[i];
                    if (raw != 0)
                    {
                        chunkMass += new FluidCell16(raw).Mass;
                    }
                }

                if (chunkMass <= 0) continue;
                globalActiveMass += chunkMass;

                if (!_fluidMeshFilters.TryGetValue(key, out MeshFilter? fmf) || fmf == null)
                {
                    missingRenderers++;
                }
                else if (!_dirtyFluidChunks.Contains(key) &&
                         (fmf.sharedMesh == null || fmf.sharedMesh.vertexCount == 0))
                {
                    zeroMeshChunks++;
                }
            }
        }

        private static bool HasUnsettledFluidCells(ushort[] fluids, int length)
        {
            for (int i = 256; i < length; i++)
            {
                ushort raw = fluids[i];
                if (raw != 0 && !new FluidCell16(raw).IsSettled) return true;
            }
            return false;
        }

        /// <summary>
        /// Faz 3.2 &amp; 3.3: Voksel koordinatindaki (wx, wy, wz) yerel ortam sicakligini 0 B/kare GC ile ornekler.
        /// Yuzey biyom taban sicakligini, C1-surekli Jeotermal U-Egrisini ve derin magma tabani (wy &lt;= 24 -&gt; &gt;= 65C) kuralini birlestirir.
        /// </summary>
        public static float SampleLocalVoxelAmbientTemperatureCelsius(int wx, int wy, int wz)
        {
            float surfaceBiomeTemp = StratocraftFloatingIslandWorldGen.SampleSurfaceBiomeBaseTemperatureCelsius(wx, wz);
            if (wy <= 24)
            {
                return MathF.Max(
                    65.0f,
                    ThermalAndBiologySystem.EvaluateUndergroundGeothermalTemperatureCelsius(
                        surfaceBiomeTemp,
                        StratocraftFloatingIslandWorldGen.DefaultSurfaceBaseY - wy,
                        wy));
            }

            float surfaceTopY = StratocraftFloatingIslandWorldGen.SampleIslandTopSurfaceY(wx, wz);
            float signedRelAlt = wy - surfaceTopY;
            if (signedRelAlt < -4.5f)
            {
                float geoTemp = ThermalAndBiologySystem.EvaluateUndergroundGeothermalTemperatureCelsius(
                    surfaceBiomeTemp,
                    -signedRelAlt,
                    wy);
                return surfaceBiomeTemp >= LavaSolidificationAndCoolingSystem.LavaLiquidRetentionMinAmbientCelsius
                    ? MathF.Max(surfaceBiomeTemp, geoTemp)
                    : geoTemp;
            }

            return ThermalAndBiologySystem.EvaluateAmbientTemperatureCelsius(
                baseSeasonTempCelsius: surfaceBiomeTemp,
                worldAltitudeMeters: signedRelAlt,
                isUndergroundEnclosed: false,
                isNightTime: false,
                windSpeedMetersPerSec: 0f,
                nearbyHeatSourceBonusCelsius: 0f,
                absoluteWorldY: wy);
        }

        private bool IsWorldVoxelSolidAt(int wx, int wy, int wz)
        {
            if ((uint)wy >= (uint)MaxEditableVoxelY)
            {
                return false;
            }

            int cx = wx >= 0 ? (wx >> 4) : -(((-wx) + 15) >> 4);
            int cz = wz >= 0 ? (wz >> 4) : -(((-wz) + 15) >> 4);
            if (!_worldChunks.TryGetValue((cx, cz), out uint[]? vox) || vox == null)
            {
                return false;
            }

            int idx = (wy << 8) | ((wz - cz * 16) << 4) | (wx - cx * 16);
            return (uint)idx < (uint)vox.Length && VoxelBitUtility.IsPhysicallySolid(vox[idx]);
        }

        /// <summary>
        /// Paket 4B (IP-4 / AK-7): Sahnedeki ok (0.045 kg), mizrak (1.8 kg) ve firlatilan cisimlerin
        /// anlik 3B ruzgar alaninda (engel golgesi + irtifa profili + bora) hiz sapmasini ilerletir (0 B GC).
        /// </summary>
        public Vector3 StepProjectileVelocityWithLocalWind(
            Vector3 worldPos,
            Vector3 currentVelocity,
            float projectileMassKg,
            float dtSeconds)
        {
            if (dtSeconds <= 0.0f) return currentVelocity;
            _isWorldVoxelSolidCached ??= IsWorldVoxelSolidAt;
            float groundY = StratocraftFloatingIslandWorldGen.SampleIslandTopSurfaceY(worldPos.x, worldPos.z);
            bool isIndoor = !HasOpenSkyAboveWorldCoord(
                Mathf.FloorToInt(worldPos.x),
                Mathf.Clamp(Mathf.FloorToInt(worldPos.y), 1, MaxEditableVoxelY - 1),
                Mathf.FloorToInt(worldPos.z));
            LocalWindSample3D sample = DynamicWindFieldSystem.EvaluateLocal3DWind(
                _regionalAtmosphereSystem,
                new System.Numerics.Vector3(worldPos.x, worldPos.y, worldPos.z),
                groundY,
                _totalSimulatedGameSeconds,
                isIndoor,
                _isWorldVoxelSolidCached);
            System.Numerics.Vector3 nextVel = DynamicWindFieldSystem.StepProjectileWindDeflectionVelocity(
                new System.Numerics.Vector3(currentVelocity.x, currentVelocity.y, currentVelocity.z),
                in sample,
                projectileMassKg,
                dtSeconds);
            return new Vector3(nextVel.X, nextVel.Y, nextVel.Z);
        }

        private void StepMovementAndOxygen(float dt)
        {
            bool menuOpen = _escapeMenuCtrl.IsMenuOpen || _stoneKnappingCtrl.IsBusy || _recipeBookUi.IsOpen || _modStudioCtrl.IsOpen;
            Vector2 moveInput = menuOpen ? Vector2.zero : new Vector2(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical"));
            bool wantSprint = !menuOpen && Input.GetKey(KeyCode.LeftShift);
            bool wantCrouch = _stoneKnappingCtrl.ForcePlayerCrouch ||
                              _looseBuildSystem.IsKneeSnapAnimActive ||
                              (!menuOpen && !_blueprintPlannerCtrl.IsDrawingModeActive && Input.GetKey(KeyCode.LeftControl));
            if (!menuOpen && !_blueprintPlannerCtrl.IsDrawingModeActive && (Input.GetKeyDown(Stage1GameSettings.KeyProne) || Input.GetKeyDown(KeyCode.Z)))
            {
                _isUserProneToggled = !_isUserProneToggled;
            }
            if (wantSprint || (!menuOpen && Input.GetKeyDown(KeyCode.Space)) || (!menuOpen && Input.GetKeyDown(KeyCode.LeftControl)))
            {
                _isUserProneToggled = false;
            }
            bool wantProne = _isUserProneToggled;
            if (_wheelbarrowCtrl.IsPushingWheelbarrow)
            {
                moveInput *= _wheelbarrowCtrl.CurrentPushMoveInputScale;
                if (_wheelbarrowCtrl.CurrentPushMoveInputScale < 0.96f)
                {
                    wantSprint = false;
                }
                _isUserProneToggled = false;
                wantProne = false;
            }
            // Evrensel ARK Pasta-Dilimli Radyal Cark (14 tikla-gec sisteminin tek merkezi!)
            long mt0 = System.Diagnostics.Stopwatch.GetTimestamp();
            StepUnifiedRadialWheelAndTrigger(menuOpen);
            RecordMoveSubSpan(0, mt0, out long mt1);

            // [N] 3B Mimari Ev Plani: [N] gecisini ve Mimar Kamerasini Step() ONCESINDE isle (0. kare FPS WallLine sizintisini onler!)
            bool plannerInputBlocked = menuOpen || _unifiedRadialWheel.IsBlockingWorldInput;
            if (!plannerInputBlocked && !_miningCtrl.IsCrystalActive && StratocraftDualInput.ConsumeKeyDown(KeyCode.N))
            {
                _blueprintPlannerCtrl.ToggleIsometricPlannerMode(transform, PlayerCamera, _miningCtrl, _architectSiteCamera);
            }
            bool preBlueprintDrawing = _blueprintPlannerCtrl.IsDrawingModeActive && !menuOpen;
            if (preBlueprintDrawing != _wasBlueprintDrawingActive)
            {
                _wasBlueprintDrawingActive = preBlueprintDrawing;
                if (preBlueprintDrawing)
                {
                    if (!_architectSiteCamera.IsActive)
                    {
                        float startYaw = PlayerCamera != null ? PlayerCamera.transform.eulerAngles.y : transform.eulerAngles.y;
                        _architectSiteCamera.Enter(transform.position, startYaw);
                    }
                }
                else if (_architectSiteCamera.IsActive)
                {
                    _architectSiteCamera.Exit();
                }
            }
            if (_architectSiteCamera.IsActive)
            {
                _architectSiteCamera.StepInput(
                    transform.position,
                    _holsterCtrl.IsCreativeMode,
                    dt,
                    _blueprintPlannerCtrl.IsPointerOverPlannerUi);
                if (_architectSiteCamera.IsOverheadActive)
                {
                    moveInput = Vector2.zero;
                    wantSprint = false;
                }
            }
            _blueprintPlannerCtrl.Step(
                plannerInputBlocked,
                PlayerCamera,
                transform,
                _miningCtrl,
                _rigidTimberBridge,
                _holsterCtrl,
                _worldChunks,
                _timberInteriorCtrl,
                _architectSiteCamera,
                toggleHandledExternally: true);
            bool nowBlueprintDrawing = _blueprintPlannerCtrl.IsDrawingModeActive && !menuOpen;
            if (nowBlueprintDrawing != _wasBlueprintDrawingActive)
            {
                _wasBlueprintDrawingActive = nowBlueprintDrawing;
                if (nowBlueprintDrawing)
                {
                    if (!_architectSiteCamera.IsActive)
                    {
                        float startYaw = PlayerCamera != null ? PlayerCamera.transform.eulerAngles.y : transform.eulerAngles.y;
                        _architectSiteCamera.Enter(transform.position, startYaw);
                    }
                }
                else if (_architectSiteCamera.IsActive)
                {
                    _architectSiteCamera.Exit();
                }
            }
            RecordMoveSubSpan(1, mt1, out long mt2);

            // Wave 3A/3B: Evrensel yuzey cozucusune guncel yapi parcalarini ve mobilya OBB'lerini 0 B GC ile bagla
            _worldSurfaceResolver.BindPieces(
                _rigidTimberBridge.RawPiecesBuffer,
                _rigidTimberBridge.ActivePieceCount,
                _rigidTimberBridge.RawPieceRemovedFlags);
            _timberInteriorCtrl.SyncFixtureObbCache(out OrientedBox3D[] fxObbs, out byte[] fxMats, out int fxObbCount);
            _worldSurfaceResolver.BindFixtureObbs(fxObbs, fxObbCount, fxMats);
            RecordMoveSubSpan(2, mt2, out long mt3);

            // [F2] Ev Asamasi Hayalet Onizleme -> [Enter] / [Sol Tik] Onay Gecidi ([ESC]/[Sag Tik] Iptal)
            if (_hasPendingF2StagePreview)
            {
                bool canAcceptF2Input = Time.frameCount > _f2PreviewOpenedFrame &&
                                        !_unifiedRadialWheel.IsOpen &&
                                        !_unifiedRadialWheel.IsBlockingWorldInput &&
                                        Time.frameCount > _unifiedRadialWheel.SuppressMouseActionUntilFrame;
                bool confirmF2 = !menuOpen && canAcceptF2Input &&
                    (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter) || Input.GetMouseButtonDown(0));
                bool cancelF2 = canAcceptF2Input && (Input.GetKeyDown(KeyCode.Escape) || Input.GetMouseButtonDown(1));
                if (confirmF2)
                {
                    int stageToApply = _pendingF2StageNumber;
                    F2BuildingPresetSchool schoolToApply = _pendingF2BuildingSchool;
                    _hasPendingF2StagePreview = false;
                    ExecuteHouseStagingPreset(schoolToApply, stageToApply);
                    _pendingF2RoofOverride = null;
                    _timberPreviewConsumedClickThisFrame = true;
                }
                else if (cancelF2)
                {
                    _hasPendingF2StagePreview = false;
                    _pendingF2RoofOverride = null;
                    _blueprintPlannerCtrl.ClearAllNodes(keepUndoHistory: false);
                    _miningCtrl.LastFeedbackText = "🏗️ [F2] Ev aşaması hayalet önizlemesi iptal edildi.";
                    _timberPreviewConsumedClickThisFrame = true;
                }
                else if ((_pendingF2BuildingSchool == F2BuildingPresetSchool.ReinforcedConcrete ||
                          _pendingF2BuildingSchool == F2BuildingPresetSchool.SteelFrame) &&
                         Input.GetKeyDown(KeyCode.R))
                {
                    _pendingF2RoofOverride = _pendingF2RoofOverride == RoofStylePreset.Gable
                        ? RoofStylePreset.FlatTerrace
                        : RoofStylePreset.Gable;
                    BeginF2StageGhostPreview(_pendingF2BuildingSchool, _pendingF2StageNumber);
                }
                else
                {
                    string roofHint = (_pendingF2BuildingSchool == F2BuildingPresetSchool.ReinforcedConcrete ||
                                       _pendingF2BuildingSchool == F2BuildingPresetSchool.SteelFrame)
                        ? " | [R] Teras/Kiremit Çatı"
                        : string.Empty;
                    _lastTimberPreviewHudHint =
                        $"🏗️ [F2 {GetF2SchoolDisplayNameTr(_pendingF2BuildingSchool)} · Aşama {_pendingF2StageNumber}/10 HAYALET ÖNİZLEME] — [Enter] / [Sol Tık] Kur{roofHint} | [ESC] / [Sağ Tık] İptal | ([Shift] Doğrudan Kur)";
                }
            }

            long mt3b = System.Diagnostics.Stopwatch.GetTimestamp();
            bool optionalPlankHandled = StepOptionalPlankGridPreviewSession(menuOpen || _unifiedRadialWheel.IsBlockingWorldInput);
            bool courseAssistHandled = !optionalPlankHandled && StepCourseAssistPreviewSession(menuOpen || _unifiedRadialWheel.IsBlockingWorldInput);
            RecordMoveSubSpan(3, mt3b, out long mt4);

            if (_blueprintPlannerCtrl.IsDrawingModeActive)
            {
                _timberPreviewConsumedClickThisFrame = _blueprintPlannerCtrl.ConsumedClickThisFrame;
                _lastTimberPreviewHudHint = _blueprintPlannerCtrl.LastHudHint;
            }
            else if (optionalPlankHandled || courseAssistHandled)
            {
                _timberPreviewConsumedClickThisFrame = true;
            }
            else
            {
                _rigidTimberBridge.InteriorControllerRef ??= _timberInteriorCtrl;
                _timberPreviewCtrl.DualHandIkSequencer ??= _dualHandIkSequencer;
                _rigAnimator.DualHandIkSequencer ??= _dualHandIkSequencer;
                // Gercek 1:1 3B Hayalet Onizleme & Yerlestirme:
                _timberPreviewConsumedClickThisFrame = _timberPreviewCtrl.StepPreviewAndPlacement(
                    menuOpen || _unifiedRadialWheel.IsBlockingWorldInput,
                    PlayerCamera,
                    transform,
                    _miningCtrl,
                    _looseBuildSystem,
                    _logArchCartCtrl,
                    _rigidTimberBridge,
                    _collapseBridge,
                    _timberSiteRigCtrl,
                    _timberInteriorCtrl,
                    _holsterCtrl,
                    _worldChunks,
                    SharedVoxelMaterial,
                    out _lastTimberPreviewHudHint,
                    _blueprintPlannerCtrl);
                if (string.IsNullOrEmpty(_lastTimberPreviewHudHint) &&
                    !_blueprintPlannerCtrl.IsDrawingModeActive &&
                    PlayerCamera != null &&
                    _rigidTimberBridge.TryInspectAimedPostGeotechHud(
                        PlayerCamera.transform.position, PlayerCamera.transform.forward, 5.5f, out string aimedPostHud))
                {
                    _lastTimberPreviewHudHint = aimedPostHud;
                }
                if (string.IsNullOrEmpty(_lastTimberPreviewHudHint) && !string.IsNullOrEmpty(_blueprintPlannerCtrl.LastHudHint))
                {
                    _lastTimberPreviewHudHint = _blueprintPlannerCtrl.LastHudHint;
                }
            }
            if (string.IsNullOrEmpty(_lastTimberPreviewHudHint) && !menuOpen && !_miningCtrl.IsCrystalActive)
            {
                var heldForHole = _holsterCtrl.InventoryUi.GetActiveHotbarSlot();
                if (!heldForHole.IsEmpty &&
                    (heldForHole.Kind == InventoryItemKind.RoughStoneChunk ||
                     heldForHole.Kind == InventoryItemKind.LooseDirtClod ||
                     heldForHole.Kind == InventoryItemKind.ClayLump) &&
                    _rigidTimberBridge.HasUnwedgedHolePostNear(transform.position, 3.5f))
                {
                    _lastTimberPreviewHudHint = "🪨 DİREK ÇUKURU AÇIK — [Sol Tık], [Sağ Tık] veya [E] ile Taş/Toprak Doldurup Direği Kalıcı Kilitle!";
                }
                else if (PlayerCamera != null && _rigidTimberBridge.TryInspectAimedPostGeotechHud(
                             PlayerCamera.transform.position, PlayerCamera.transform.forward, 5.5f, out string geotechHud))
                {
                    _lastTimberPreviewHudHint = geotechHud;
                }
                else if (_timberSiteRigCtrl.TryGetNearestStationHudHint(transform.position, out string stationHud))
                {
                    _lastTimberPreviewHudHint = stationHud;
                }
                else if (!heldForHole.IsEmpty &&
                         (heldForHole.Kind == InventoryItemKind.ToolTrowel ||
                          heldForHole.Kind == InventoryItemKind.SlakedLimePaste ||
                          heldForHole.Kind == InventoryItemKind.QuicklimePowder))
                {
                    if (_selectedWallPaintColorId >= 1 && _selectedWallPaintColorId <= 8)
                    {
                        string colName = MaterialIdCatalog.GetDisplayName((byte)(MaterialIdCatalog.PlasterPaintWhite + (_selectedWallPaintColorId - 1)));
                        _lastTimberPreviewHudHint = $"🎨 BOYA ({_selectedWallPaintColorId}/8: {colName}) — [Sağ Tık] Boya | [Shift+Tık] Tüm Duvar Yüzü | [R] Renk Seç";
                    }
                    else
                    {
                        _lastTimberPreviewHudHint = "🧱 EVRENSEL SIVA & BADANA — [Sağ Tık] Sıva | [Shift+Tık] Tüm Duvar Yüzü | [R] 8 Renk Boya Seç";
                    }
                }
                else if (!heldForHole.IsEmpty &&
                         (heldForHole.Kind == InventoryItemKind.FiredBrick ||
                          heldForHole.Kind == InventoryItemKind.AshlarBlock ||
                          heldForHole.Kind == InventoryItemKind.FreshConcreteBucket))
                {
                    _lastTimberPreviewHudHint = heldForHole.Kind == InventoryItemKind.FreshConcreteBucket
                        ? "🪣 TAZE BETON — [Sağ Tık] Dök (%25..%100) | [Tab]/[V] Toplu Döküm Önizleme"
                        : "🧱 KÂGİR ÖRGÜ — [Sağ Tık] Tekil Ör | [Tab]/[V] Sıra Önizleme (Running Bond)";
                }
            }
            RecordMoveSubSpan(4, mt4, out long mt5);
            if (_timberPreviewCtrl.StepHandAssembly(
                    dt,
                    _looseBuildSystem,
                    _logArchCartCtrl,
                    _timberSiteRigCtrl,
                    _timberInteriorCtrl,
                    _rigidTimberBridge,
                    _holsterCtrl,
                    _worldChunks,
                    SharedVoxelMaterial,
                    out string handAsmMsg) &&
                !string.IsNullOrEmpty(handAsmMsg))
            {
                _miningCtrl.LastFeedbackText = handAsmMsg;
            }
            RecordMoveSubSpan(5, mt5, out _);

            if (!menuOpen && _timberSiteRigCtrl.RigCount > 0 && Input.GetKey(KeyCode.E) &&
                !Input.GetKey(KeyCode.LeftShift) && !Input.GetKey(KeyCode.RightShift))
            {
                if (_timberSiteRigCtrl.TryInteractWithRig(
                        transform.position, shiftHeld: false, eHeldContinuous: true, dt,
                        _holsterCtrl, _miningCtrl, SharedVoxelMaterial,
                        _logArchCartCtrl, _collapseBridge, _rigidTimberBridge, _worldChunks,
                        out string pullMsg) &&
                    !string.IsNullOrEmpty(pullMsg))
                {
                    _miningCtrl.LastFeedbackText = pullMsg;
                }
            }
            if (_logArchCartCtrl.CartCount > 0)
            {
                _logArchCartCtrl.TickIdleCartsGravity(dt, _worldChunks);
            }
            if (!menuOpen && Input.GetKeyDown(KeyCode.L))
            {
                bool shiftHeld = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
                bool ctrlHeld = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
                Vector3 fwdFlat = PlayerCamera != null ? new Vector3(PlayerCamera.transform.forward.x, 0f, PlayerCamera.transform.forward.z).normalized : Vector3.forward;
                if (fwdFlat.sqrMagnitude < 1e-4f) fwdFlat = Vector3.forward;

                if (ctrlHeld && shiftHeld)
                {
                    _rigidTimberBridge.ClearAllLooseDebris(out string clearMsg);
                    _miningCtrl.LastFeedbackText = clearMsg;
                }
                else if (_holsterCtrl.IsCreativeMode && !shiftHeld)
                {
                    Vector3 postPos = _miningCtrl.HasAimHit && _miningCtrl.AimHit.distance <= 6.5f
                        ? _miningCtrl.AimHit.point
                        : transform.position + fwdFlat * 2.5f;
                    _rigidTimberBridge.PlaceVerticalTimberPost(postPos, 4.5f, 0.30f, Stratocraft.Physics.RigidTimber.TimberWoodSpecies.Oak, SharedVoxelMaterial, _worldChunks, out string postMsg);
                    _miningCtrl.LastFeedbackText = postMsg;
                }
            }
            long mt6 = System.Diagnostics.Stopwatch.GetTimestamp();
            if (_rigidTimberBridge.ActivePieceCount > 0)
            {
                _miningCtrl.OnTerrainVoxelModified ??= (wx, wy, wz) => _rigidTimberBridge.OnTerrainVoxelChanged(wx, wy, wz, _worldChunks);
                _rigidTimberBridge.Tick(dt, _worldChunks);
            }
            RecordMoveSubSpan(6, mt6, out _);
            _cartConsumedKeyQThisFrame = false;
            if (_logArchCartCtrl.IsPullingCart)
            {
                bool brakeHeld = !menuOpen && Input.GetKey(KeyCode.Space);
                if (!menuOpen && Input.GetKeyDown(KeyCode.Q) && _logArchCartCtrl.TryReleaseCart(out string releaseMsg))
                {
                    _cartConsumedKeyQThisFrame = true;
                    _miningCtrl.LastFeedbackText = releaseMsg;
                }
                else
                {
                    moveInput *= _logArchCartCtrl.ActiveSpeedMultiplier;
                    wantSprint = false;
                    _isUserProneToggled = false;
                    wantProne = false;
                    Vector3 fwdFlat = PlayerCamera != null ? new Vector3(PlayerCamera.transform.forward.x, 0f, PlayerCamera.transform.forward.z) : transform.forward;
                    _logArchCartCtrl.TickPulling(transform.position, fwdFlat, brakeHeld, dt, _worldChunks);
                }
            }

            float stiffnessPenalty01 = Mathf.Clamp(_holsterCtrl.InventoryUi.LastThermalGearSummary.MovementStiffnessPenalty01, 0f, 0.15f);
            if (stiffnessPenalty01 > 0.001f && Stage1GameSettings.EnableEnvironmentalEffects)
            {
                moveInput *= (1.0f - stiffnessPenalty01);
            }

            float activeHandheldMass = _holsterCtrl.ActiveHolsterSlot == 0
                ? 0f
                : _holsterCtrl.HolsterMachine.GetHolsteredWeapon((HolsterSlotIndex)_holsterCtrl.ActiveHolsterSlot).MassKg;
            float holsteredMass = 4.2f;
            float backpackMass = _holsterCtrl.BackpackSystem.StoredEquipment.Count * 2.5f;
            float wetMult = 1.0f + _movementBridge.Vitals.Wetness01 * 0.10f;
            float equippedMass = (activeHandheldMass + holsteredMass * 0.55f + backpackMass * 0.65f + _holsterCtrl.ShoulderLogMassKg) * wetMult;

            if (!_hasCapturedInitialSpawnPos && transform.position.y > 5f)
            {
                _initialWorldSpawnPos = transform.position;
                _hasCapturedInitialSpawnPos = true;
            }
            if (_freshwaterDrinkCooldownSec > 0f) _freshwaterDrinkCooldownSec = Mathf.Max(0f, _freshwaterDrinkCooldownSec - dt);
            if (_isPlayerDeathScreenOpen)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                if (!menuOpen && (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter) || Input.GetKeyDown(KeyCode.Space)))
                {
                    RespawnPlayerFromDeathScreen();
                }
                return;
            }

            float hpBefore = _movementBridge.Vitals.CurrentHp;
            bool flyAscendHeld = !menuOpen && Input.GetKey(KeyCode.Space);
            bool flyDescendHeld = !menuOpen && (Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl));
            bool jumpKeyPressed = !menuOpen && Input.GetKeyDown(KeyCode.Space);
            bool wasHoldingOnLadder = !_movementBridge.IsCreativeFlying && _timberSiteRigCtrl.IsHoldingOnLadder;
            float ladderPreStepY = transform.position.y;
            long mt7 = System.Diagnostics.Stopwatch.GetTimestamp();
            _movementBridge.StepCharacterPhysics(
                transform, _worldChunks, moveInput, wantSprint, wantCrouch, wantProne,
                jumpKeyPressed,
                _holsterCtrl.IsBackpackOpen || menuOpen, equippedMass, dt, out string moveFeedback,
                _fluidChunks, _soilMoistureSystem, _dirtyFluidChunks, _activeFluidChunks,
                isCreativeMode: _holsterCtrl.IsCreativeMode,
                ascendFlyHeld: flyAscendHeld,
                descendFlyHeld: flyDescendHeld,
                suppressAltDodge: _miningCtrl.IsCrystalActive ||
                                  _holsterCtrl.IsCarryingShoulderLog ||
                                  _looseBuildSystem.HasValidGhostPlacement);
            if (wasHoldingOnLadder && !jumpKeyPressed && !_movementBridge.IsCreativeFlying)
            {
                if (transform.position.y < ladderPreStepY && _movementBridge.VerticalVelocity <= 0f)
                {
                    Vector3 ladderHoldPos = transform.position;
                    ladderHoldPos.y = ladderPreStepY;
                    transform.position = ladderHoldPos;
                }
                if (_movementBridge.VerticalVelocity < 0f)
                {
                    _movementBridge.VerticalVelocity = 0f;
                }
                _movementBridge.MovementState.IsGrounded = 1;
            }
            RecordMoveSubSpan(7, mt7, out long mt8);
            if (!_movementBridge.IsCreativeFlying)
            {
                Vector3 pSafetyPos = transform.position;
                int safetyCx = Mathf.FloorToInt(pSafetyPos.x / 16f);
                int safetyCz = Mathf.FloorToInt(pSafetyPos.z / 16f);
                if (!_worldChunks.ContainsKey((safetyCx, safetyCz)))
                {
                    float analyticalFloorY = StratocraftFloatingIslandWorldGen.SampleIslandTopSurfaceY(pSafetyPos.x, pSafetyPos.z) + 0.05f;
                    if (pSafetyPos.y <= analyticalFloorY && _movementBridge.VerticalVelocity <= 0.0f)
                    {
                        pSafetyPos.y = analyticalFloorY;
                        transform.position = pSafetyPos;
                        _movementBridge.VerticalVelocity = 0.0f;
                        _movementBridge.MovementState.IsGrounded = 1;
                    }
                }
            }
            bool isCreativeFlying = _movementBridge.IsCreativeFlying;
            if (_rigidTimberBridge.ActivePieceCount > 0 || _timberSiteRigCtrl.RigCount > 0 || _timberSiteRigCtrl.ActiveArchLadderCount > 0 || _collapseBridge.ActiveFallenTreeLogCount > 0 || _timberInteriorCtrl.FixtureCount > 0)
            {
                float playerH = wantProne ? 0.45f : (wantCrouch ? 1.05f : 1.75f);
                float playerR = wantProne ? 0.20f : StratocraftConstants.StandingCapsuleRadiusMeters;
                float vertVel = _movementBridge.VerticalVelocity;
                float colVertVel = (isCreativeFlying && flyAscendHeld && vertVel >= 0f)
                    ? Mathf.Max(vertVel, 1.0f)
                    : vertVel;
                byte groundedOnTimber = 0;
                if (_rigidTimberBridge.ActivePieceCount > 0)
                {
                    _rigidTimberBridge.ResolvePlayerCollision(
                        transform,
                        playerR,
                        playerH,
                        ref colVertVel,
                        ref groundedOnTimber);
                }
                RecordMoveSubSpan(8, mt8, out long mt9);
                if (_collapseBridge.ActiveFallenTreeLogCount > 0)
                {
                    Vector3 pPos = transform.position;
                    _collapseBridge.ResolvePlayerFallenTreeCollision(
                        ref pPos,
                        playerR,
                        playerH,
                        ref colVertVel,
                        ref groundedOnTimber);
                    transform.position = pPos;
                }
                if (_timberInteriorCtrl.FixtureCount > 0)
                {
                    Vector3 dPos = transform.position;
                    _timberInteriorCtrl.ResolvePlayerDoorCollision(ref dPos, playerR, playerH);
                    transform.position = dPos;
                }
                if ((_timberSiteRigCtrl.RigCount > 0 || _timberSiteRigCtrl.ActiveArchLadderCount > 0) && !isCreativeFlying)
                {
                    _timberSiteRigCtrl.ResolvePlayerScaffoldCollision(
                        transform,
                        playerR,
                        ref colVertVel,
                        ref groundedOnTimber);
                    if (_timberSiteRigCtrl.IsHoldingOnLadder)
                    {
                        colVertVel = 0f;
                        groundedOnTimber = 1;
                        _movementBridge.VerticalVelocity = 0f;
                        _movementBridge.MovementState.IsGrounded = 1;
                    }
                }
                if (!isCreativeFlying)
                {
                    vertVel = colVertVel;
                    if (groundedOnTimber != 0)
                    {
                        _movementBridge.MovementState.IsGrounded = 1;
                        // Evin 1./2./3. kat dosemesinde, merdivende ve iskelede [Space] ile aninda ziplama!
                        if (!menuOpen && Input.GetKeyDown(KeyCode.Space))
                        {
                            vertVel = 6.2f;
                            _movementBridge.MovementState.IsGrounded = 0;
                        }
                    }
                    _movementBridge.VerticalVelocity = vertVel;
                }
                else if (colVertVel == 0f)
                {
                    _movementBridge.VerticalVelocity = 0f;
                }
                RecordMoveSubSpan(9, mt9, out _);
            }
            if (_movementBridge.WaterSplashPulse01 >= 0.98f)
            {
                WakeChunkAndNeighborsFluid((Mathf.FloorToInt(transform.position.x / 16f), Mathf.FloorToInt(transform.position.z / 16f)));
            }
            while (_organicTreeCanopySystem.TryConsumeBrokenBranchDrop(out BrokenTreeBranchDropEvent branchDrop))
            {
                if (_miningCtrl.ActiveDroppedWorldItemCount < 220)
                {
                    _miningCtrl.SpawnDroppedWorldItem(
                        new Vector3(branchDrop.WorldX, branchDrop.WorldY, branchDrop.WorldZ),
                        branchDrop.WoodMaterialId != 0 ? branchDrop.WoodMaterialId : MaterialIdCatalog.OakWood,
                        shape: 2,
                        count: Math.Max(1, (int)branchDrop.DroppedWoodCount),
                        SharedVoxelMaterial,
                        "Kirilan Agac Dali");
                }
            }
            if (!string.IsNullOrEmpty(moveFeedback)) _miningCtrl.LastFeedbackText = moveFeedback;

            // Faz M5: Oyuncunun gercekten ordugu kutuk evin icindeyken firtina ruzgarini kes ve yanan somineyle isit/kurut!
            bool cabinBlocksWind = false;
            long mt10 = System.Diagnostics.Stopwatch.GetTimestamp();
            if (_rigidTimberBridge.ActivePieceCount > 0 || _timberInteriorCtrl.FixtureCount > 0)
            {
                bool isRainingNow = _currentPlayerAtmosphereCell.ActiveKind == PrecipitationKind.Rain &&
                                    _currentPlayerAtmosphereCell.SurfacePrecipMmPerHour > 0.1f;
                _timberInteriorCtrl.StepFireplaceSmokeAndAirflow(
                    dt,
                    _rigidTimberBridge,
                    _worldChunks,
                    new Vector3(_currentPlayerLocalWind3D.VelocityMps.X, _currentPlayerLocalWind3D.VelocityMps.Y, _currentPlayerLocalWind3D.VelocityMps.Z),
                    SharedVoxelMaterial,
                    out string? chimneyHazardAlert,
                    isRaining: isRainingNow,
                    playerPos: transform.position);
                if (!string.IsNullOrEmpty(chimneyHazardAlert))
                {
                    _miningCtrl.LastFeedbackText = chimneyHazardAlert;
                }
                RecordMoveSubSpan(10, mt10, out long mt11);

                var shelter = _timberInteriorCtrl.EvaluatePlayerThermalShelter(transform.position + Vector3.up * 0.9f, _rigidTimberBridge, out cabinBlocksWind);
                if (cabinBlocksWind)
                {
                    _movementBridge.Vitals.Wetness01 = Mathf.Max(0f, _movementBridge.Vitals.Wetness01 - dt * (shelter.HasLitFireplace != 0 ? 0.045f : 0.012f));
                    if (shelter.IndoorTempDeltaC > 0.5f && _movementBridge.Vitals.CoreBodyTempCelsius < 37.0f)
                    {
                        _movementBridge.Vitals.CoreBodyTempCelsius = Mathf.Min(37.0f, _movementBridge.Vitals.CoreBodyTempCelsius + dt * 0.18f);
                    }
                }
                RecordMoveSubSpan(11, mt11, out _);
            }
            long mt12 = System.Diagnostics.Stopwatch.GetTimestamp();

            // Paket 4B (IP-6 / AK-10): Firtinada ([Sol Ctrl] comelme ve duvar siperi duyarli) aerodinamik oyuncu suruklemesi
            _currentPlayerWindDragForceN = cabinBlocksWind
                ? System.Numerics.Vector3.Zero
                : DynamicWindFieldSystem.ComputePlayerAerodynamicDragForce(
                    in _currentPlayerLocalWind3D,
                    isCrouching: wantCrouch || wantProne);
            if (!menuOpen &&
                Stage1GameSettings.EnableEnvironmentalEffects &&
                !_holsterCtrl.IsCreativeMode &&
                _currentPlayerWindDragForceN.LengthSquared() > 0.05f)
            {
                Vector3 windPushSpeed = new Vector3(
                    _currentPlayerWindDragForceN.X / 85.0f,
                    0.0f,
                    _currentPlayerWindDragForceN.Z / 85.0f);
                if (windPushSpeed.sqrMagnitude > 2.60f * 2.60f)
                {
                    windPushSpeed = windPushSpeed.normalized * 2.60f;
                }
                _movementBridge.ApplyWeaponMomentumHorizontalStep(transform, _worldChunks, windPushSpeed * dt, dt);
            }
            if (_combatBridge.IsWeaponLodged)
            {
                if (moveInput.y < -0.1f)
                {
                    _combatBridge.ApplyBackstepPullAssist(dt);
                }
                if (_combatBridge.IsWeaponLodged &&
                    Vector3.Distance(transform.position + Vector3.up * 1.05f, _combatBridge.LodgedWorldAnchorPoint) > 2.35f)
                {
                    _combatBridge.ForceReleaseLodgedWeapon(transitionToRechamber: true);
                    PhysicalCharacterControllerSystem.ConsumeStamina(
                        ref _movementBridge.Vitals,
                        ref _movementBridge.MovementState,
                        8.0f * Stage1GameSettings.StaminaDrainMultiplier);
                    _miningCtrl.LastFeedbackText = "⚡ SİLAH GERİ ADIMLA SÖKÜLDÜ (-8 EP)! Tekrar savurmaya hazır!";
                }
            }
            _collapseBridge.StepFallingClusters(
                dt, MaxEditableVoxelY, _worldChunks, _dirtyChunks, transform, ref _movementBridge.Vitals, out string? collapseNote);
            if (!string.IsNullOrEmpty(collapseNote)) _miningCtrl.LastFeedbackText = collapseNote!;
            if (_holsterCtrl.IsCreativeMode)
            {
                _movementBridge.Vitals.CurrentHp = _movementBridge.Vitals.MaxHp;
                _movementBridge.Vitals.Stamina = _movementBridge.Vitals.MaxStamina;
                _movementBridge.Vitals.LungOxygenPercent = 100f;
                _movementBridge.MovementState.IsExhaustedStaminaLock = 0;
            }
            else
            {
                _movementBridge.Vitals.CurrentHp = Mathf.Max(0.0f, _movementBridge.Vitals.CurrentHp);
                if (_movementBridge.Vitals.CurrentHp < hpBefore - 0.1f) _holsterCtrl.NotifyPlayerDamaged(_miningCtrl);
                if (_movementBridge.Vitals.CurrentHp <= 0.0f)
                {
                    _movementBridge.MovementState.Stance = CharacterStance.BleedOutCrawl;
                    if (!menuOpen && Input.GetKeyDown(KeyCode.R))
                    {
                        _movementBridge.Vitals.BleedOutTimerSeconds = 0.0f;
                        _lastDeathReasonText = "Pes Edildi (Kan Kaybı)";
                    }
                    if (_movementBridge.Vitals.IsDead)
                    {
                        _isPlayerDeathScreenOpen = true;
                        Cursor.lockState = CursorLockMode.None;
                        Cursor.visible = true;
                    }
                }
            }
            UpdateOxygenAndFloatingOrigin(dt);
            if (!_holsterCtrl.IsCreativeMode && _movementBridge.Vitals.IsDead && !_isPlayerDeathScreenOpen)
            {
                _isPlayerDeathScreenOpen = true;
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
            RecordMoveSubSpan(12, mt12, out _);
        }

        private void RespawnPlayerFromDeathScreen()
        {
            Vector3 fallbackOrigin = _hasCapturedInitialSpawnPos
                ? _initialWorldSpawnPos
                : new Vector3(0.5f, StratocraftFloatingIslandWorldGen.DefaultSurfaceBaseY + 2.0f, 0.5f);
            var resolvedNum = _bedSpawnService.ResolveRespawnPosition(
                (wx, wy, wz) => Stage1PlayerMovementBridge.ReadWorldVoxelRaw(_worldChunks, wx, wy, wz),
                new System.Numerics.Vector3(fallbackOrigin.x, fallbackOrigin.y, fallbackOrigin.z),
                out _,
                out string spawnMsg,
                id => _timberInteriorCtrl.HasIntactWoodBed(id));
            transform.position = new Vector3(resolvedNum.X, resolvedNum.Y, resolvedNum.Z);
            _movementBridge.Vitals.CurrentHp = _movementBridge.Vitals.MaxHp;
            _movementBridge.Vitals.Stamina = _movementBridge.Vitals.MaxStamina;
            _movementBridge.Vitals.HungerKcal = 2000f;
            _movementBridge.Vitals.ThirstHydration = 85f;
            _movementBridge.Vitals.BleedOutTimerSeconds = 30.0f;
            _movementBridge.Vitals.CoreBodyTempCelsius = 37.0f;
            _movementBridge.Vitals.LungOxygenPercent = 100f;
            ThermalAndBiologySystem.ClearHeavyBleeding(ref _movementBridge.Vitals, _thermalSystem);
            _movementBridge.Vitals.ActiveDiseaseFlags = 0;
            _movementBridge.MovementState.Stance = CharacterStance.Standing;
            _isPlayerDeathScreenOpen = false;
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
            _miningCtrl.LastFeedbackText = spawnMsg;
        }

        private void StepConsumablesAndArmor(float dt)
        {
            if (_holsterCtrl.IsBackpackOpen || _escapeMenuCtrl.IsMenuOpen || _holsterCtrl.InventoryUi.IsCreativeCatalogOpen || _recipeBookUi.IsOpen) return;

            if (_isPlayerDeathScreenOpen) return;

            VisualInventorySlot activeScrollSlot = _holsterCtrl.InventoryUi.GetActiveHotbarSlot();
            if (activeScrollSlot.Kind == InventoryItemKind.ScrollMartialStance &&
                (Input.GetMouseButtonDown(0) || Input.GetMouseButtonDown(1)))
            {
                CombatMartialStance targetStance = Stage1VisualHotbarAndInventoryUi.ResolveScrollMartialStance(activeScrollSlot.SubId);
                if (_combatBridge.UnlockMartialStance(targetStance, out string unlockMessage))
                {
                    if (!_holsterCtrl.IsCreativeMode)
                    {
                        _holsterCtrl.TryConsumeActiveMartialStanceScroll(_miningCtrl, out _);
                    }
                    _miningCtrl.LastFeedbackText = unlockMessage;
                }
                else
                {
                    _miningCtrl.LastFeedbackText = unlockMessage;
                }
                return;
            }

            // Faz A.4 & A.5: [E] ile Yatak (SpawnPoint) kaydetme, Tatli Su vokselinden dogrudan icme ve su dolu Mataradan icme
            if (Input.GetKeyDown(KeyCode.E))
            {
                if (_miningCtrl.HasAimHit && _miningCtrl.AimHit.distance <= 3.8f && _miningCtrl.AimMaterialId == MaterialIdCatalog.BedBlock)
                {
                    _bedSpawnService.SetBedSpawnPoint(_miningCtrl.AimVoxelCoord.x, _miningCtrl.AimVoxelCoord.y, _miningCtrl.AimVoxelCoord.z);
                    _miningCtrl.LastFeedbackText =
                        $"🛏️ YENİDEN DOĞMA NOKTASI KAYDEDİLDİ! ({_miningCtrl.AimVoxelCoord.x}, {_miningCtrl.AimVoxelCoord.y}, {_miningCtrl.AimVoxelCoord.z}) — Yatak kırılmazsa burada doğacaksınız.";
                    return;
                }

                VisualInventorySlot eSlot = _holsterCtrl.InventoryUi.GetActiveHotbarSlot();
                if (eSlot.Kind == InventoryItemKind.ToolFluidFlask &&
                    eSlot.SubId == 1 &&
                    _freshwaterDrinkCooldownSec <= 0f &&
                    !_timberInteriorCtrl.IsAimingWaterReceiver(PlayerCamera, transform.position, 3.3f))
                {
                    _movementBridge.Vitals.ThirstHydration = Mathf.Min(100f, _movementBridge.Vitals.ThirstHydration + 30f);
                    _movementBridge.Vitals.Stamina = Mathf.Min(_movementBridge.Vitals.MaxStamina, _movementBridge.Vitals.Stamina + 15f);
                    _movementBridge.Vitals.CoreBodyTempCelsius = Mathf.Max(37.0f, _movementBridge.Vitals.CoreBodyTempCelsius - 0.4f);
                    if (!_holsterCtrl.IsCreativeMode)
                    {
                        int hIdx = _holsterCtrl.InventoryUi.SelectedHotbarIndex;
                        var updatedFlask = _holsterCtrl.InventoryUi.HotbarSlots[hIdx];
                        float remain = (updatedFlask.Durability01 <= 0.01f ? 1.0f : updatedFlask.Durability01) - 0.25f;
                        if (remain <= 0.02f)
                        {
                            updatedFlask.SubId = 0;
                            updatedFlask.Durability01 = 1.0f;
                        }
                        else
                        {
                            updatedFlask.Durability01 = remain;
                        }
                        _holsterCtrl.InventoryUi.HotbarSlots[hIdx] = updatedFlask;
                    }
                    _freshwaterDrinkCooldownSec = 1.2f;
                    _miningCtrl.LastFeedbackText = $"💧 Mataradan Temiz Su İçildi (+%30 Hidrasyon | Su: %{_movementBridge.Vitals.ThirstHydration:0})";
                    return;
                }

                if (_freshwaterDrinkCooldownSec <= 0f && eSlot.Kind != InventoryItemKind.ToolFluidFlask && TryDetectNearbyFreshwaterForDrinking())
                {
                    _movementBridge.Vitals.ThirstHydration = Mathf.Min(100f, _movementBridge.Vitals.ThirstHydration + 25f);
                    _movementBridge.Vitals.CoreBodyTempCelsius = Mathf.Max(37.0f, _movementBridge.Vitals.CoreBodyTempCelsius - 0.3f);
                    _freshwaterDrinkCooldownSec = 1.5f;
                    _miningCtrl.LastFeedbackText = $"💧 Doğal Tatlı Sudan Avuçla İçildi (+%25 Hidrasyon | Su: %{_movementBridge.Vitals.ThirstHydration:0})";
                    return;
                }
            }

            // Faz A.5 (SS #13 Onarimi): ActiveHolsterSlot == 8 kilidi kaldirildi!
            // Oyuncu hotbar 0..9 hangi slotta olursa olsun elinde tuketilebilir esya varsa sol/sag tikla tuketebilir!
            VisualInventorySlot activeConsumableSlot = _holsterCtrl.InventoryUi.GetActiveHotbarSlot();
            bool isConsumableInHand = !activeConsumableSlot.IsEmpty &&
                                      (activeConsumableSlot.Kind == InventoryItemKind.PotionHealth ||
                                       activeConsumableSlot.Kind == InventoryItemKind.PotionStamina ||
                                       activeConsumableSlot.Kind == InventoryItemKind.MedicalBandage ||
                                       activeConsumableSlot.Kind == InventoryItemKind.FoodCookedMeat ||
                                       activeConsumableSlot.Kind == InventoryItemKind.FoodRawMeat ||
                                       activeConsumableSlot.Kind == InventoryItemKind.FoodBurntMeat ||
                                       activeConsumableSlot.Kind == InventoryItemKind.FoodWildBerries ||
                                       activeConsumableSlot.Kind == InventoryItemKind.FoodCleanWater);
            if (isConsumableInHand && !_miningCtrl.IsCrystalActive)
            {
                if (Input.GetMouseButtonDown(1) || Input.GetMouseButtonDown(0))
                {
                    VisualInventorySlot slot = activeConsumableSlot;
                    if ((slot.Kind == InventoryItemKind.FoodCleanWater || slot.Kind == InventoryItemKind.FoodRawMeat) &&
                        Input.GetMouseButtonDown(1) &&
                        (_campfireCtrl.FindAimedCampfireIndex(PlayerCamera, transform.position, 3.25f) >= 0 ||
                         _bloomeryCtrl.HasAimedInteractiveTarget(PlayerCamera, transform.position, AnvilTransform)))
                    {
                        return;
                    }
                    bool consumed = false;
                    string feedback = "";
                    switch (slot.Kind)
                    {
                        case InventoryItemKind.PotionHealth:
                            if (_movementBridge.Vitals.CurrentHp < _movementBridge.Vitals.MaxHp || _holsterCtrl.IsCreativeMode)
                            {
                                _movementBridge.Vitals.CurrentHp = Mathf.Min(_movementBridge.Vitals.MaxHp, _movementBridge.Vitals.CurrentHp + 45f);
                                if (_movementBridge.MovementState.Stance == CharacterStance.BleedOutCrawl)
                                {
                                    _movementBridge.MovementState.Stance = CharacterStance.Standing;
                                    _movementBridge.Vitals.BleedOutTimerSeconds = 30f;
                                }
                                feedback = "🧪 Şifalı Can İksiri İçildi (+45 Can!)";
                                consumed = true;
                            }
                            else
                            {
                                _miningCtrl.LastFeedbackText = "Can zaten tam dolu!";
                            }
                            break;

                        case InventoryItemKind.PotionStamina:
                            if (_movementBridge.Vitals.Stamina < _movementBridge.Vitals.MaxStamina || _holsterCtrl.IsCreativeMode)
                            {
                                _movementBridge.Vitals.Stamina = Mathf.Min(_movementBridge.Vitals.MaxStamina, _movementBridge.Vitals.Stamina + 60f);
                                _movementBridge.MovementState.IsExhaustedStaminaLock = 0;
                                feedback = "⚡ Dayanıklılık İksiri İçildi (+60 Enerji, Yorgunluk Silindi!)";
                                consumed = true;
                            }
                            else
                            {
                                _miningCtrl.LastFeedbackText = "Dayanıklılık (Stamina) zaten tam dolu!";
                            }
                            break;

                        case InventoryItemKind.MedicalBandage:
                        {
                            bool isBleeding = (_movementBridge.Vitals.ActiveDiseaseFlags & (byte)BiologicalAfflictionFlags.HeavyBleeding) != 0;
                            bool isDowned = _movementBridge.MovementState.Stance == CharacterStance.BleedOutCrawl || _movementBridge.Vitals.CurrentHp <= 0f;
                            if (_movementBridge.Vitals.CurrentHp < _movementBridge.Vitals.MaxHp || isBleeding || isDowned || _holsterCtrl.IsCreativeMode)
                            {
                                _movementBridge.Vitals.CurrentHp = Mathf.Min(_movementBridge.Vitals.MaxHp, _movementBridge.Vitals.CurrentHp + 25f);
                                ThermalAndBiologySystem.ClearHeavyBleeding(ref _movementBridge.Vitals, _thermalSystem);
                                if (isDowned)
                                {
                                    _movementBridge.MovementState.Stance = CharacterStance.Standing;
                                    _movementBridge.Vitals.BleedOutTimerSeconds = 30.0f;
                                    feedback = "🩹 ACİL BANDAJ! Kanama durduruldu ve ayağa kalktınız (+25 Can)!";
                                }
                                else
                                {
                                    feedback = "🩹 Tıbbi Bandaj Sarıldı (+25 Can, Ağır Kanama Temizlendi!)";
                                }
                                consumed = true;
                            }
                            else
                            {
                                _miningCtrl.LastFeedbackText = "Can dolu ve aktif kanama yok!";
                            }
                            break;
                        }

                        case InventoryItemKind.FoodCookedMeat:
                            _movementBridge.Vitals.CurrentHp = Mathf.Min(_movementBridge.Vitals.MaxHp, _movementBridge.Vitals.CurrentHp + 35f);
                            _movementBridge.Vitals.Stamina = Mathf.Min(_movementBridge.Vitals.MaxStamina, _movementBridge.Vitals.Stamina + 40f);
                            _movementBridge.Vitals.HungerKcal = Mathf.Min(2500f, _movementBridge.Vitals.HungerKcal + 650f);
                            _movementBridge.Vitals.CoreBodyTempCelsius = Mathf.Min(37.0f, _movementBridge.Vitals.CoreBodyTempCelsius + 0.8f);
                            feedback = $"🍖 Pişmiş Et Yendi (+35 Can, +40 EP, +650 kcal | Tokluk: %{_movementBridge.Vitals.HungerKcal / 25f:0})";
                            consumed = true;
                            break;

                        case InventoryItemKind.FoodRawMeat:
                            _movementBridge.Vitals.HungerKcal = Mathf.Min(2500f, _movementBridge.Vitals.HungerKcal + 220f);
                            if (!_holsterCtrl.IsCreativeMode)
                            {
                                ThermalAndBiologySystem.ApplyFoodPoisoning(ref _movementBridge.Vitals, _thermalSystem, 45.0f);
                            }
                            feedback = "🤢 ÇİĞ ET YENDİ (+220 kcal, ⚠️ GIDA ZEHİRLENMESİ 45sn! Temiz su iç!)";
                            consumed = true;
                            break;

                        case InventoryItemKind.FoodBurntMeat:
                            _movementBridge.Vitals.HungerKcal = Mathf.Min(2500f, _movementBridge.Vitals.HungerKcal + 110f);
                            if (!_holsterCtrl.IsCreativeMode)
                            {
                                ThermalAndBiologySystem.ApplyFoodPoisoning(ref _movementBridge.Vitals, _thermalSystem, 25.0f);
                            }
                            feedback = "🤢 YANMIŞ ET YENDİ (+110 kcal, ⚠️ HAFİF GIDA ZEHİRLENMESİ 25sn!)";
                            consumed = true;
                            break;

                        case InventoryItemKind.FoodWildBerries:
                            _movementBridge.Vitals.CurrentHp = Mathf.Min(_movementBridge.Vitals.MaxHp, _movementBridge.Vitals.CurrentHp + 12f);
                            _movementBridge.Vitals.Stamina = Mathf.Min(_movementBridge.Vitals.MaxStamina, _movementBridge.Vitals.Stamina + 20f);
                            _movementBridge.Vitals.HungerKcal = Mathf.Min(2500f, _movementBridge.Vitals.HungerKcal + 180f);
                            _movementBridge.Vitals.ThirstHydration = Mathf.Min(100f, _movementBridge.Vitals.ThirstHydration + 8f);
                            feedback = $"🫐 Yabani Meyve Yendi (+12 Can, +180 kcal, +%8 Su)";
                            consumed = true;
                            break;

                        case InventoryItemKind.FoodCleanWater:
                            _movementBridge.Vitals.ThirstHydration = Mathf.Min(100f, _movementBridge.Vitals.ThirstHydration + 35f);
                            _movementBridge.Vitals.Stamina = Mathf.Min(_movementBridge.Vitals.MaxStamina, _movementBridge.Vitals.Stamina + 20f);
                            _movementBridge.Vitals.CoreBodyTempCelsius = Mathf.Max(37.0f, _movementBridge.Vitals.CoreBodyTempCelsius - 0.5f);
                            ThermalAndBiologySystem.ReduceInfections(ref _movementBridge.Vitals, _thermalSystem, 30.0f);
                            feedback = $"💧 Temiz Kaynak Suyu İçildi (+%35 Hidrasyon, +20 EP | Su: %{_movementBridge.Vitals.ThirstHydration:0})";
                            consumed = true;
                            break;
                    }

                    if (consumed)
                    {
                        if (WaveADeepDiagnosticProbe.Enabled)
                        {
                            WaveADeepDiagnosticProbe.RecordPlayerVitals(new WaveAPlayerVitalsRecord
                            {
                                FrameIndex = Time.frameCount,
                                TimeSec = Time.time,
                                CurrentHp = _movementBridge.Vitals.CurrentHp,
                                MaxHp = _movementBridge.Vitals.MaxHp,
                                Stamina = _movementBridge.Vitals.Stamina,
                                HungerKcal = _movementBridge.Vitals.HungerKcal,
                                ThirstHydration = _movementBridge.Vitals.ThirstHydration,
                                HungerForcedReset = false,
                                ThirstForcedReset = false,
                                CoreTempC = _movementBridge.Vitals.CoreBodyTempCelsius,
                                AmbientTempC = _ambientTempCelsius,
                                Wetness01 = _movementBridge.Vitals.Wetness01,
                                LungOxygenPct = _movementBridge.Vitals.LungOxygenPercent,
                                BleedRateHpPerSec = (_movementBridge.Vitals.ActiveDiseaseFlags & (byte)BiologicalAfflictionFlags.HeavyBleeding) != 0 ? 1.5f : 0f,
                                Stance = (int)_movementBridge.MovementState.Stance,
                                BleedOutTimerSec = _movementBridge.Vitals.BleedOutTimerSeconds,
                                IsCreativeMode = _holsterCtrl.IsCreativeMode,
                                ConsumableEventTag = slot.Kind.ToString()
                            });
                        }
                        if (!_holsterCtrl.IsCreativeMode)
                        {
                            _holsterCtrl.InventoryUi.TryConsumeActiveHotbarSlot(1);
                        }
                        _miningCtrl.LastFeedbackText = feedback;
                    }
                }
            }
            else if (_holsterCtrl.ActiveHolsterSlot == 9 || Stage1VisualHotbarAndInventoryUi.IsArmorKind(_holsterCtrl.InventoryUi.GetActiveHotbarSlot().Kind))
            {
                if (Input.GetMouseButtonDown(1))
                {
                    if (_holsterCtrl.InventoryUi.TryEquipActiveHotbarArmor(ref _movementBridge.Vitals, out string feedback))
                    {
                        _miningCtrl.LastFeedbackText = feedback;
                        _holsterCtrl.ApplySelectedInventoryHotbarSlot(_miningCtrl, _combatBridge);
                    }
                }
            }
            else if (_holsterCtrl.ActiveHolsterSlot == 10 || _holsterCtrl.ActiveHolsterSlot == 11)
            {
                if (Input.GetMouseButtonDown(1) && _miningCtrl.HasAimHit && _miningCtrl.AimHit.distance <= 4.5f)
                {
                    bool isKiln = _holsterCtrl.ActiveHolsterSlot == 11;
                    Vector3Int placeCoord = _miningCtrl.PlacementVoxelCoord;
                    int wx = placeCoord.x, wy = placeCoord.y, wz = placeCoord.z;
                    if (wy <= 1 || wy >= MaxEditableVoxelY - 1)
                    {
                        _miningCtrl.LastFeedbackText = "Yükseklik sınırı dışında kurulum yapılamaz!";
                        return;
                    }

                    if (!Stage1PlayerMovementBridge.CanPlaceBlockOutsidePlayerCapsule(
                            wx, wy, wz,
                            transform.position.x, transform.position.y, transform.position.z,
                            _movementBridge.MovementState.CapsuleHeightMeters))
                    {
                        _miningCtrl.LastFeedbackText = "KENDİ GÖVDENİZİN İÇİNE İSTASYON KURAMAZSINIZ! Bir adım geri çekilin.";
                        return;
                    }

                    int cx = wx >= 0 ? (wx >> 4) : -(((-wx) + 15) >> 4);
                    int cz = wz >= 0 ? (wz >> 4) : -(((-wz) + 15) >> 4);
                    int lx = wx - cx * 16;
                    int lz = wz - cz * 16;
                    if (_worldChunks.TryGetValue((cx, cz), out uint[]? vox) && vox != null)
                    {
                        int cellIdx = (wy << 8) | (lz << 4) | lx;
                        if (VoxelBitUtility.GetMaterialId(vox[cellIdx]) != MaterialIdCatalog.Air)
                        {
                            _miningCtrl.LastFeedbackText = "Hedef hücre dolu! Açık bir zemin üstüne sağ tıklayın.";
                            return;
                        }

                        byte stationMat = isKiln ? MaterialIdCatalog.PrimitiveStoneKilnBlock : MaterialIdCatalog.CampfireBlock;
                        byte stationShape = isKiln ? (byte)1 : (byte)6;
                        vox[cellIdx] = VoxelBitUtility.PackStandard(
                            stationMat, VoxelBitUtility.FullDensity, stationShape, 0, BlokKokenDurumu.OyuncuItemBlogu, 0);

                        MarkSubChunkDirtyInternal(cx, cz, wy, lx, lz, includeNeighbors: true);
                        _dirtyChunks.Add((cx, cz));
                        if (lx == 0) _dirtyChunks.Add((cx - 1, cz));
                        if (lx == 15) _dirtyChunks.Add((cx + 1, cz));
                        if (lz == 0) _dirtyChunks.Add((cx, cz - 1));
                        if (lz == 15) _dirtyChunks.Add((cx, cz + 1));
                        WakeChunkAndNeighborsFluid((cx, cz));

                        Vector3Int coord = new Vector3Int(wx, wy, wz);
                        if (!_placedThermalStations.Contains(coord))
                        {
                            _placedThermalStations.Add(coord);
                        }

                        if (!_holsterCtrl.IsCreativeMode)
                        {
                            _holsterCtrl.InventoryUi.TryConsumeActiveHotbarSlot(1);
                            _holsterCtrl.ApplySelectedInventoryHotbarSlot(_miningCtrl, _combatBridge);
                        }

                        _miningCtrl.LastFeedbackText = isKiln
                            ? "🔥 İLKEL TAŞ İZABE FIRINI KURULDU! (+24°C Isı | Yanında [E] ile 2x Bakır/Demir Cevheri + Yakıt eritin!)"
                            : "🔥 KAMP ATEŞİ KURULDU! (+18°C Termal Koruma ve Kurutma Alanı Aktif!)";
                    }
                }
            }
        }

        private void StepHolsterBackpackAndMining(float dt)
        {
            bool externalUiBlocked = _holsterCtrl.IsBackpackOpen ||
                                     _escapeMenuCtrl.IsMenuOpen ||
                                     _holsterCtrl.InventoryUi.IsCreativeCatalogOpen ||
                                     _stoneKnappingCtrl.IsBusy ||
                                     _recipeBookUi.IsOpen ||
                                     _modStudioCtrl.IsOpen;

            bool uiBlocked = externalUiBlocked || _unifiedRadialWheel.IsBlockingWorldInput;

            // [T] OYNANIS KUME DOGRULAMA / ISKELE-VINC KITI / ZIHIN INSA SEKME ACMA:
            bool tModifiersHeld = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl) ||
                                  Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift) ||
                                  Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt);
            if (!uiBlocked &&
                !tModifiersHeld &&
                !_isBodyInspectMode &&
                !_isPlayerDeathScreenOpen &&
                !_miningCtrl.IsCrystalActive &&
                !_blueprintPlannerCtrl.IsDrawingModeActive &&
                !_architectSiteCamera.IsOverheadActive &&
                Time.frameCount != _recipeBookConsumedHotkeyFrame &&
                StratocraftDualInput.ConsumeKeyDown(KeyCode.T))
            {
                HandleGameplayKeyTAction();
                if (_recipeBookUi.IsOpen)
                {
                    uiBlocked = true;
                }
            }

            // [K] BIRLESIK SOKUM / KALDIRMA TUSU (Once gecici kalip/dikme/kemer/gergi sokumu, sonra direk/kutuk geri alma!)
            if (!uiBlocked && !_miningCtrl.IsCrystalActive && !_timberPreviewConsumedClickThisFrame &&
                !_blueprintPlannerCtrl.IsDrawingModeActive && !_blueprintPlannerCtrl.ConsumedKeyKThisFrame &&
                Input.GetKeyDown(KeyCode.K))
            {
                bool handledTempSupportStrip = false;
                if (PlayerCamera != null &&
                    _rigidTimberBridge.TryRaycastAimedPiece(
                        new Ray(PlayerCamera.transform.position, PlayerCamera.transform.forward),
                        6.2f,
                        out int aimedSupportIdx,
                        out _))
                {
                    _rigidTimberBridge.TryGetPieceStructuralMetadata(aimedSupportIdx, out byte supportRoleRaw, out _, out _, out _, out _);
                    StructuralElementRole supportRole = (StructuralElementRole)supportRoleRaw;
                    bool forceEarlyStrip = _pendingEarlyStripPieceIdx == aimedSupportIdx &&
                                           Time.unscaledTime <= _pendingEarlyStripExpiresAt;
                    if (_rigidTimberBridge.TryStripTemporarySupportPiece(
                            aimedSupportIdx,
                            _holsterCtrl.IsCreativeMode,
                            forceEarlyStrip,
                            out byte refundMatId,
                            out int refundCount,
                            out _,
                            out string stripMsg))
                    {
                        _pendingEarlyStripPieceIdx = -1;
                        _pendingEarlyStripExpiresAt = -1f;
                        if (refundCount > 0 && refundMatId != 0 && !_holsterCtrl.IsCreativeMode)
                        {
                            InventoryItemKind refundKind = supportRole switch
                            {
                                StructuralElementRole.WoodenArchCentering => InventoryItemKind.WoodenArchCentering,
                                StructuralElementRole.TelescopicShoringProp => InventoryItemKind.TelescopicShoringProp,
                                StructuralElementRole.SteelGuyWireBrace => InventoryItemKind.SteelGuyWireBrace,
                                _ => refundMatId == MaterialIdCatalog.Steel
                                    ? InventoryItemKind.TelescopicShoringProp
                                    : InventoryItemKind.PlywoodSheathingPanel
                            };
                            _holsterCtrl.InventoryUi.TryAddHarvestedWorldItem(refundKind, 0, refundCount, _miningCtrl);
                        }
                        _blueprintPlannerCtrl.SyncBuiltNodesFromWorld(_rigidTimberBridge, _timberInteriorCtrl, _miningCtrl);
                        _miningCtrl.LastFeedbackText = stripMsg;
                        handledTempSupportStrip = true;
                    }
                    else if (!string.IsNullOrEmpty(stripMsg) && stripMsg.IndexOf("[K]", StringComparison.Ordinal) >= 0)
                    {
                        _pendingEarlyStripPieceIdx = aimedSupportIdx;
                        _pendingEarlyStripExpiresAt = Time.unscaledTime + 4.5f;
                        _miningCtrl.LastFeedbackText = stripMsg;
                        handledTempSupportStrip = true;
                    }
                }

                string retrieveTimberMsg = string.Empty;
                if (!handledTempSupportStrip && PlayerCamera != null)
                {
                    _rigidTimberBridge.PrepareAimedPieceDismantleSalvage(PlayerCamera.transform.position, PlayerCamera.transform.forward, 6.2f);
                }
                if (!handledTempSupportStrip && PlayerCamera != null && _rigidTimberBridge.TryRetrieveAimedTimberPiece(
                        PlayerCamera.transform.position,
                        PlayerCamera.transform.forward,
                        6.0f,
                        out float retrievedLenM,
                        out float retrievedDiamM,
                        out byte retrievedWoodMat,
                        out retrieveTimberMsg,
                        _timberInteriorCtrl))
                {
                    if (!_holsterCtrl.IsCarryingShoulderLog && !_logArchCartCtrl.IsPullingCart && retrievedLenM <= 7.0f)
                    {
                        _holsterCtrl.IsCarryingShoulderLog = true;
                        _holsterCtrl.ShoulderLogMaterialId = retrievedWoodMat;
                        _holsterCtrl.ShoulderLogExactLengthM = retrievedLenM;
                        _holsterCtrl.ShoulderLogDiameterM = retrievedDiamM;
                        _miningCtrl.LastFeedbackText = $"🪵 {retrievedLenM:F2}m kütük sökülüp OMUZUNA geri alındı! Doğru yere [Sol Tık] ile dik!";
                    }
                    else
                    {
                        Vector3 fwdDrop = new Vector3(PlayerCamera.transform.forward.x, 0f, PlayerCamera.transform.forward.z).normalized;
                        if (fwdDrop.sqrMagnitude < 1e-4f) fwdDrop = Vector3.forward;
                        Vector3 dropPt = transform.position + fwdDrop * 1.6f + Vector3.up * 0.45f;
                        _collapseBridge.SpawnExactLengthFallenLog(dropPt, fwdDrop, retrievedWoodMat, retrievedLenM, retrievedDiamM, SharedVoxelMaterial);
                        _miningCtrl.LastFeedbackText = $"{retrieveTimberMsg} Önüne bırakıldı — [E] ile omuzlayabilir veya el arabasına yükleyebilirsin!";
                    }

                    int salIntact = _rigidTimberBridge.LastDismantleIntactNails;
                    int salBent = _rigidTimberBridge.LastDismantleBentNails;
                    int salShattered = _rigidTimberBridge.LastDismantleShatteredPegs;
                    if (salIntact > 0)
                        _holsterCtrl.InventoryUi.TryAddHarvestedWorldItem(InventoryItemKind.WroughtIronNail, 0, salIntact, _miningCtrl);
                    if (salBent > 0)
                        _holsterCtrl.InventoryUi.TryAddHarvestedWorldItem(InventoryItemKind.BentIronNail, 0, salBent, _miningCtrl);
                    if (salIntact > 0 || salBent > 0 || salShattered > 0)
                    {
                        _miningCtrl.LastFeedbackText += $" | Söküm: +{salIntact} Çivi, +{salBent} Eğik Çivi, {salShattered} Kavela Kırıldı";
                    }
                    _rigidTimberBridge.WakeUnsupportedRestingPieces(_worldChunks);
                }
                else if (!string.IsNullOrEmpty(retrieveTimberMsg))
                {
                    _miningCtrl.LastFeedbackText = retrieveTimberMsg;
                }
                else if (handledTempSupportStrip)
                {
                    // Temporary support strip or early warning already handled
                }
                else if (_timberPreviewCtrl.TryRemoveAimedBlueprint(PlayerCamera, transform, out string bpRemoveMsg))
                {
                    _miningCtrl.LastFeedbackText = bpRemoveMsg;
                }
                else if (_logArchCartCtrl.TryDismantleNearestIdleCart(transform.position, out string dismantleCartMsg))
                {
                    _miningCtrl.LastFeedbackText = dismantleCartMsg;
                }
                else if (_timberSiteRigCtrl.TryDismantleNearestRigKeyK(transform.position, _holsterCtrl, _miningCtrl, out string dismantleRigMsg))
                {
                    _miningCtrl.LastFeedbackText = dismantleRigMsg;
                }
                else if (_timberInteriorCtrl.TryDismantleNearestFixtureKeyK(
                             transform.position, _holsterCtrl.IsCreativeMode, _holsterCtrl, _miningCtrl, _rigidTimberBridge, out string dismantleFixMsg))
                {
                    _miningCtrl.LastFeedbackText = dismantleFixMsg;
                }
            }

            bool shiftHeldNow = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            if (!uiBlocked &&
                !_isBodyInspectMode &&
                !_isPlayerDeathScreenOpen &&
                !_miningCtrl.IsCrystalActive &&
                !_blueprintPlannerCtrl.IsDrawingModeActive &&
                !_timberPreviewCtrl.IsConsumingKeyR &&
                !_optionalPlankPreview.IsActive &&
                !_courseAssistPreview.IsActive &&
                !_hasPendingF2StagePreview &&
                Input.GetKeyDown(KeyCode.R))
            {
                VisualInventorySlot rHeld = _holsterCtrl.InventoryUi.GetActiveHotbarSlot();
                if (!rHeld.IsEmpty &&
                    (rHeld.Kind == InventoryItemKind.ToolTrowel ||
                     rHeld.Kind == InventoryItemKind.SlakedLimePaste ||
                     rHeld.Kind == InventoryItemKind.QuicklimePowder))
                {
                    _selectedWallPaintColorId = shiftHeldNow
                        ? (byte)((_selectedWallPaintColorId + 8) % 9)
                        : (byte)((_selectedWallPaintColorId + 1) % 9);
                    if (_selectedWallPaintColorId == 0)
                    {
                        _miningCtrl.LastFeedbackText = "🧱 Sıva & Kireç Badana Modu aktif ([R] ile 8 renk boya seçebilirsin).";
                    }
                    else
                    {
                        string colorName = MaterialIdCatalog.GetDisplayName((byte)(MaterialIdCatalog.PlasterPaintWhite + (_selectedWallPaintColorId - 1)));
                        _miningCtrl.LastFeedbackText = $"🎨 Mineral Boya Seçildi ({_selectedWallPaintColorId}/8): {colorName} — [Sağ Tık] Boya | [Shift+Tık] Duvar Yüzü";
                    }
                }
                else if (_timberSiteRigCtrl.TryCycleNearestStationProfile(transform.position, out string stationCycleFb))
                {
                    _miningCtrl.LastFeedbackText = stationCycleFb;
                }
            }

            bool keyEJustPressed = !uiBlocked && (Input.GetKeyDown(Stage1GameSettings.KeyInteract) || Input.GetKeyDown(KeyCode.E));
            bool eKeyHeld = !uiBlocked &&
                            (Input.GetKey(Stage1GameSettings.KeyInteract) || Input.GetKey(KeyCode.E)) &&
                            !Input.GetKeyUp(Stage1GameSettings.KeyInteract) &&
                            !Input.GetKeyUp(KeyCode.E);
            if (!eKeyHeld)
            {
                _suppressCartHoldUntilReleaseE = false;
            }

            bool consumedEarlyInteract = false;
            if (keyEJustPressed)
            {
                if (TryHandleWeatherInstrumentInteractKeyE(shiftHeldNow))
                {
                    consumedEarlyInteract = true;
                }
                else if (!shiftHeldNow && _windmillCtrl.HasAimedWindmill(PlayerCamera, transform.position, out int aimedWindmillIdx))
                {
                    if (_timberSiteRigCtrl.StationsAndPiles.TryCollectWindmillCement(aimedWindmillIdx, out int cementBags) && cementBags > 0)
                    {
                        _holsterCtrl.InventoryUi.TryAddHarvestedWorldItem(InventoryItemKind.PortlandCementBag, 0, cementBags, _miningCtrl);
                        _miningCtrl.LastFeedbackText = $"🌬️ Yel Değirmeninden +{cementBags}× Portland Çimentosu Torbası toplandı!";
                        consumedEarlyInteract = true;
                    }
                    else
                    {
                        VisualInventorySlot wmHeld = _holsterCtrl.InventoryUi.GetActiveHotbarSlot();
                        if (!wmHeld.IsEmpty && wmHeld.Kind == InventoryItemKind.PortlandCementBag && wmHeld.SubId == 1)
                        {
                            if (_holsterCtrl.IsCreativeMode || _holsterCtrl.InventoryUi.TryConsumeActiveHotbarSlot(1))
                            {
                                if (_timberSiteRigCtrl.StationsAndPiles.TryLoadWindmillClinker(aimedWindmillIdx, 1, out int totalQueued))
                                {
                                    _miningCtrl.LastFeedbackText = $"🌬️ Yel Değirmenine Çimento Klinkeri yüklendi (Sırada: {totalQueued} parti → Portland Çimentosu)!";
                                    consumedEarlyInteract = true;
                                }
                            }
                        }
                    }
                    if (!consumedEarlyInteract &&
                        _windmillCtrl.TryHandleInteractKeyE(shiftHeldNow, PlayerCamera, transform, _miningCtrl, _holsterCtrl, _combatBridge))
                    {
                        consumedEarlyInteract = true;
                    }
                }
                else if (_windmillCtrl.TryHandleInteractKeyE(shiftHeldNow, PlayerCamera, transform, _miningCtrl, _holsterCtrl, _combatBridge))
                {
                    consumedEarlyInteract = true;
                }
                if (shiftHeldNow)
                {
                    if (_bloomeryCtrl.TryHandleInteractKeyE(PlayerCamera, transform.position, AnvilTransform, _miningCtrl, _holsterCtrl, _combatBridge, _looseBuildSystem, SharedVoxelMaterial))
                    {
                        consumedEarlyInteract = true;
                    }
                    else if (_campfireCtrl.TryHandleInteractKeyE(PlayerCamera, transform.position, _miningCtrl, _holsterCtrl, _combatBridge, _looseBuildSystem) ||
                             _campfireCtrl.TryExtinguishTargetedCampfire(PlayerCamera, transform.position, _miningCtrl, _looseBuildSystem, 3.25f))
                    {
                        consumedEarlyInteract = true;
                    }
                    else if (_campfireCtrl.FindAimedCampfireIndex(PlayerCamera, transform.position, 3.25f) >= 0)
                    {
                        _miningCtrl.LastFeedbackText = "Kamp ateşi zaten sönük.";
                        consumedEarlyInteract = true;
                    }
                }
                if (!consumedEarlyInteract && TryBuryOrWedgeOpenPostInteractive(fromKeyE: true))
                {
                    consumedEarlyInteract = true;
                }
                if (consumedEarlyInteract)
                {
                    _suppressCartHoldUntilReleaseE = true;
                }
            }

            bool allowCartHold = eKeyHeld && !shiftHeldNow && !consumedEarlyInteract && !_suppressCartHoldUntilReleaseE;
            Vector3 cartAimOrig = PlayerCamera != null ? PlayerCamera.transform.position : (transform.position + Vector3.up * 1.55f);
            Vector3 cartAimDir = PlayerCamera != null ? PlayerCamera.transform.forward : transform.forward;
            bool cartHoldActive = _logArchCartCtrl.StepHoldInteract(
                holdE: allowCartHold,
                keyEJustPressed: keyEJustPressed && allowCartHold,
                dt: dt,
                playerPos: transform.position,
                aimOrigin: cartAimOrig,
                aimDir: cartAimDir,
                collapseBridge: _collapseBridge,
                rigidTimberBridge: _rigidTimberBridge,
                sharedVoxelMat: SharedVoxelMaterial,
                out string cartHoldMsg);
            if (!string.IsNullOrEmpty(cartHoldMsg))
            {
                _miningCtrl.LastFeedbackText = cartHoldMsg;
            }
            if (cartHoldActive)
            {
                consumedEarlyInteract = true;
            }

            if (keyEJustPressed)
            {
                if (!consumedEarlyInteract && _timberSiteRigCtrl.TryInteractWithRig(
                             transform.position,
                             shiftHeldNow,
                             eHeldContinuous: false,
                             dt,
                             _holsterCtrl,
                             _miningCtrl,
                             SharedVoxelMaterial,
                             _logArchCartCtrl,
                             _collapseBridge,
                             _rigidTimberBridge,
                             _worldChunks,
                             out string rigInteractMsg))
                {
                    _miningCtrl.LastFeedbackText = rigInteractMsg;
                    consumedEarlyInteract = true;
                }
                if (!consumedEarlyInteract && _timberInteriorCtrl.TryInteract(
                             transform.position,
                             shiftHeldNow,
                             _holsterCtrl.IsCreativeMode,
                             _holsterCtrl,
                             _miningCtrl,
                             out string interiorMsg,
                             _rigidTimberBridge,
                             _windmillCtrl.GetMaxOmegaNear(transform.position, 14.0f),
                             _currentPlayerAtmosphereCell.ActiveKind == PrecipitationKind.Rain && _currentPlayerAtmosphereCell.SurfacePrecipMmPerHour > 0.1f,
                             bedSpawnService: _bedSpawnService,
                             aimOrigin: PlayerCamera != null ? PlayerCamera.transform.position : (transform.position + Vector3.up * 1.65f),
                             aimForward: PlayerCamera != null ? PlayerCamera.transform.forward : transform.forward,
                             collapseBridge: _collapseBridge))
                {
                    _miningCtrl.LastFeedbackText = interiorMsg;
                    consumedEarlyInteract = true;
                }
                if (!consumedEarlyInteract && PlayerCamera != null && _rigidTimberBridge.TrySalvageAimedDebris(
                             PlayerCamera.transform.position,
                             PlayerCamera.transform.forward,
                             4.8f,
                             out byte salvagedMat,
                             out int salvagedCnt,
                             out string salvageMsg))
                {
                    if (salvagedCnt > 0)
                    {
                        InventoryItemKind outKind = salvagedMat == MaterialIdCatalog.WoodPlank
                            ? InventoryItemKind.TimberPlank
                            : InventoryItemKind.SplitFirewood;
                        _holsterCtrl.InventoryUi.TryAddHarvestedWorldItem(outKind, salvagedMat, salvagedCnt, _miningCtrl);
                    }
                    _miningCtrl.LastFeedbackText = salvageMsg;
                    consumedEarlyInteract = true;
                }
                if (!consumedEarlyInteract && _wheelbarrowCtrl.TryHandleInteractKeyE(PlayerCamera, transform, _miningCtrl, _holsterCtrl, _combatBridge))
                {
                    consumedEarlyInteract = true;
                }
                if (!consumedEarlyInteract && _bloomeryCtrl.TryHandleInteractKeyE(PlayerCamera, transform.position, AnvilTransform, _miningCtrl, _holsterCtrl, _combatBridge, _looseBuildSystem, SharedVoxelMaterial))
                {
                    consumedEarlyInteract = true;
                }
                if (!consumedEarlyInteract && _campfireCtrl.TryHandleInteractKeyE(PlayerCamera, transform.position, _miningCtrl, _holsterCtrl, _combatBridge, _looseBuildSystem))
                {
                    consumedEarlyInteract = true;
                }
                else if (!consumedEarlyInteract && _looseBuildSystem.TryPickupAimedUnboundPart(PlayerCamera, transform.position, _miningCtrl, _holsterCtrl, _combatBridge))
                {
                    consumedEarlyInteract = true;
                }
                else if (!consumedEarlyInteract && TryToggleAimedStructureDoorOrWindow(shiftHeldNow))
                {
                    consumedEarlyInteract = true;
                }
                else if (!consumedEarlyInteract && _miningCtrl.FindBestAimedDroppedWorldItemIndex(PlayerCamera, transform.position, 2.95f) < 0)
                {
                    consumedEarlyInteract = TryHarvestAimedWorldBush();
                }
            }

            long ht0 = System.Diagnostics.Stopwatch.GetTimestamp();
            GameObject? swordGo = WeaponPivot != null ? WeaponPivot.gameObject : null;
            bool skipHolsterThisFrame = consumedEarlyInteract && keyEJustPressed;
            if (!_escapeMenuCtrl.IsMenuOpen && !_stoneKnappingCtrl.IsBusy && !_recipeBookUi.IsOpen && !skipHolsterThisFrame)
            {
                _holsterCtrl.StepHolsterBackpackAndWorldInteraction(
                    dt, transform, PlayerBodyRoot, PlayerCamera, TacticalBackpackMatRoot, ChestLidTransform, AnvilTransform,
                    swordGo, PickaxeVisualRoot, AxeVisualRoot, SharedVoxelMaterial,
                    ref _movementBridge.MovementState, ref _cameraPitch, ref _pitchBeforeBackpack, _miningCtrl, _combatBridge, _collapseBridge,
                    _worldChunks, _looseBuildSystem,
                    externalConsumedKeyQ: _cartConsumedKeyQThisFrame || _timberPreviewCtrl.ConsumedKeyQThisFrame || _blueprintPlannerCtrl.ConsumedKeyQThisFrame,
                    externalConsumedScrollWheel: _timberPreviewCtrl.IsConsumingScrollWheelThisFrame,
                    suppressShoulderTimberPickup: _logArchCartCtrl.IsPullingCart || cartHoldActive);
            }
            RecordHolsterSubSpan(0, ht0, out long ht1);
            _holsterCtrl.InventoryUi.UpdateSelectedToolDurability(_miningCtrl.ToolDurability01);
            _miningCtrl.HandleHotkeysAndAim(dt, PlayerCamera, uiBlocked, _holsterCtrl.ActiveHolsterSlot, _worldChunks, SharedVoxelMaterial, _holsterCtrl, _fluidChunks);
            RecordHolsterSubSpan(1, ht1, out long ht2);

            _campfireCtrl.Step(
                dt, PlayerCamera, transform, uiBlocked,
                _miningCtrl, _holsterCtrl, _combatBridge, _looseBuildSystem, SharedVoxelMaterial,
                out bool campfireConsumedClick);
            float fireStam = _campfireCtrl.ConsumePendingStaminaDrain() * Stage1GameSettings.StaminaDrainMultiplier;
            if (fireStam > 0f)
            {
                PhysicalCharacterControllerSystem.ConsumeStamina(
                    ref _movementBridge.Vitals,
                    ref _movementBridge.MovementState,
                    fireStam);
            }

            _bloomeryCtrl.Step(
                dt, PlayerCamera, transform, AnvilTransform, uiBlocked,
                _miningCtrl, _holsterCtrl, _combatBridge, _looseBuildSystem, SharedVoxelMaterial,
                out bool bloomeryConsumedClick);
            float bloomeryStam = _bloomeryCtrl.ConsumePendingStaminaDrain() * Stage1GameSettings.StaminaDrainMultiplier;
            if (bloomeryStam > 0f)
            {
                PhysicalCharacterControllerSystem.ConsumeStamina(
                    ref _movementBridge.Vitals,
                    ref _movementBridge.MovementState,
                    bloomeryStam);
            }

            _wheelbarrowCtrl.Step(
                dt, PlayerCamera, transform, uiBlocked,
                _miningCtrl, _holsterCtrl, _combatBridge, _worldChunks, SharedVoxelMaterial,
                out bool wheelbarrowConsumedClick);

            _isWorldVoxelSolidCached ??= IsWorldVoxelSolidAt;
            _windmillCtrl.Step(
                dt,
                PlayerCamera,
                transform,
                uiBlocked,
                _miningCtrl,
                _holsterCtrl,
                _combatBridge,
                _regionalAtmosphereSystem,
                _totalSimulatedGameSeconds,
                _isWorldVoxelSolidCached,
                Mathf.Clamp(Stage1GameSettings.TimeScaleMultiplier, 1.0f, 20.0f),
                out bool windmillConsumedClick);

            // Toprak ve istasyon [V] mod gecisleri artik StepUnifiedRadialWheelAndTrigger icindeki ARK Carkindan yonetilir.
            float maxWindmillOmega = 0f;
            ReadOnlySpan<WindmillInstanceState> wmSpan = _windmillCtrl.ActiveWindmillStates;
            for (int wi = 0; wi < wmSpan.Length; wi++)
            {
                if (wmSpan[wi].AngularVelocityRadSec > maxWindmillOmega)
                {
                    maxWindmillOmega = wmSpan[wi].AngularVelocityRadSec;
                }
            }
            _lastMaxWindmillOmega = maxWindmillOmega;
            if (_timberSiteRigCtrl.StationsAndPiles.ActiveArchitecturalStationCount > 0 ||
                _timberSiteRigCtrl.StationsAndPiles.ActiveSitePileCount > 0 ||
                _windmillCtrl.ActiveWindmillCount > 0)
            {
                _timberSiteRigCtrl.StepStationsAndPiles(dt, maxWindmillOmega, _holsterCtrl.IsCreativeMode);
            }
            RecordHolsterSubSpan(2, ht2, out long ht3);

            bool holdingSoilTerrainMode = !_miningCtrl.IsCrystalActive &&
                                          TryResolveHeldSoilBackfillMaterial(out _) &&
                                          _soilPlacementMode != SoilPlacementMode.LooseClod;
            _looseBuildSystem.SuppressSoilLoosePreview = holdingSoilTerrainMode;
            UpdateSoilVoxelPreviewGhost(uiBlocked, holdingSoilTerrainMode);

            bool shovelConsumedClick = !uiBlocked &&
                                       !_miningCtrl.IsCrystalActive &&
                                       Input.GetMouseButtonDown(0) &&
                                       TryExcavateFoundationSoilWithShovel();

            bool postholeClickWedge = false;
            if (!uiBlocked && !shovelConsumedClick &&
                !_miningCtrl.IsCrystalActive &&
                (Input.GetMouseButtonDown(0) || Input.GetMouseButtonDown(1)))
            {
                postholeClickWedge = TryBuryOrWedgeOpenPostInteractive(fromKeyE: false);
            }

            bool weatherInstConsumedClick = TryPlaceHeldWeatherInstrumentOnRightClick(uiBlocked);
            bool toolOrMasonryConsumedClick = !uiBlocked && !weatherInstConsumedClick && !_miningCtrl.IsCrystalActive &&
                !_blueprintPlannerCtrl.IsDrawingModeActive &&
                (Input.GetMouseButtonDown(1) || Input.GetMouseButtonDown(0)) &&
                TryHandleSurvivalConstructionToolOrMaterialClick(isRightClick: Input.GetMouseButtonDown(1));
            bool schoolPieceConsumedClick = !uiBlocked && !weatherInstConsumedClick && !toolOrMasonryConsumedClick &&
                !_miningCtrl.IsCrystalActive &&
                Input.GetMouseButtonDown(1) && TryPlaceHeldSchoolMaterialOnBlueprintDagRightClick();
            bool freeWorldSchoolConsumedClick = !uiBlocked && !weatherInstConsumedClick && !toolOrMasonryConsumedClick &&
                !schoolPieceConsumedClick && !_miningCtrl.IsCrystalActive && !_blueprintPlannerCtrl.IsDrawingModeActive &&
                Input.GetMouseButtonDown(1) && TryPlaceFreeWorldConstructionMaterialRightClick();
            bool anyOtherClickConsumed = campfireConsumedClick || bloomeryConsumedClick || wheelbarrowConsumedClick || windmillConsumedClick || weatherInstConsumedClick || toolOrMasonryConsumedClick || schoolPieceConsumedClick || freeWorldSchoolConsumedClick || shovelConsumedClick || postholeClickWedge || _timberPreviewConsumedClickThisFrame || _timberPreviewCtrl.IsHoldingPlankAtTarget;
            bool soilBackfillConsumedClick = !uiBlocked &&
                                             !anyOtherClickConsumed &&
                                             holdingSoilTerrainMode &&
                                             Input.GetMouseButtonDown(1) &&
                                             TryPlaceCrystalImmuneSoilVoxelFromHand();

            bool stationConsumedClick = anyOtherClickConsumed || soilBackfillConsumedClick;
            bool suppressLooseBuild = stationConsumedClick ||
                                      holdingSoilTerrainMode ||
                                      _wheelbarrowCtrl.IsPushingWheelbarrow ||
                                      _wheelbarrowCtrl.HasAimedWheelbarrow(PlayerCamera, transform.position, out _, out _) ||
                                      _windmillCtrl.HasAimedWindmill(PlayerCamera, transform.position, out _) ||
                                      _bloomeryCtrl.HasAimedInteractiveTarget(PlayerCamera, transform.position, AnvilTransform) ||
                                      _campfireCtrl.FindAimedCampfireIndex(PlayerCamera, transform.position, 3.25f) >= 0 ||
                                      FindAimedWeatherInstrumentIndex(3.6f) >= 0;
            _looseBuildSystem.Step(
                dt, PlayerCamera, transform, uiBlocked,
                _miningCtrl, _holsterCtrl, _combatBridge, _worldChunks, SharedVoxelMaterial,
                rightClickConsumedExternally: suppressLooseBuild);
            RecordHolsterSubSpan(3, ht3, out long ht4);
            bool looseConsumedClick = _looseBuildSystem.ConsumedRightClickCancelThisFrame ||
                                      (!suppressLooseBuild && Input.GetMouseButtonDown(1) && _looseBuildSystem.HasValidGhostPlacement);
            _stationOrBuildConsumedClickThisFrame = stationConsumedClick || looseConsumedClick;

            bool radialBlocked = _unifiedRadialWheel.IsOpen || Time.frameCount <= _unifiedRadialWheel.SuppressMouseActionUntilFrame;
            bool axeInCarpentryOnlyMode =
                _holsterCtrl.InventoryUi.GetActiveHotbarSlot().Kind == InventoryItemKind.ToolAxe &&
                _timberPreviewCtrl.ActiveAxeCarpentryMode != Stage1RigidTimberBridge.AxeCarpentryToolMode.TreeAndLooseChop;

            _miningCtrl.ExecuteMiningOrBuilding(
                dt, _holsterCtrl.ActiveHolsterSlot, uiBlocked, MaxEditableVoxelY,
                transform.position, _movementBridge.MovementState.CapsuleHeightMeters,
                _worldChunks, _dirtyChunks, _collapseBridge, SharedVoxelMaterial,
                _fluidChunks, _dirtyFluidChunks, LeftWristCrystalTransform, _combatBridge, _holsterCtrl,
                externalMouseConsumed: stationConsumedClick || looseConsumedClick || axeInCarpentryOnlyMode || radialBlocked);
            RecordHolsterSubSpan(4, ht4, out long ht5);
            if (!uiBlocked)
            {
                _miningCtrl.StepHandSoilScooping(
                    dt, PlayerCamera, transform.position,
                    _movementBridge.MovementState.Stance == CharacterStance.Crouching,
                    _worldChunks, _fluidChunks, _dirtyChunks, _holsterCtrl, _combatBridge);
            }
            _miningCtrl.StepDroppedWorldItems(dt, transform.position, _worldChunks, _holsterCtrl);
            RecordHolsterSubSpan(5, ht5, out _);
        }

        private void StepCombatCreaturesAndRig(float dt)
        {
            if (PlayerCamera != null)
            {
                if (Mathf.Abs(PlayerCamera.fieldOfView - Stage1GameSettings.CameraFieldOfView) > 0.1f)
                {
                    PlayerCamera.fieldOfView = Stage1GameSettings.CameraFieldOfView;
                }
                float targetFogEnd;
                float targetFogStart;
                if (Stage1GameSettings.EnableDistantHorizonLod)
                {
                    float horizonOuterM = Mathf.Clamp(Stage1GameSettings.RenderDistanceChunks + 36, 36, 48) * 16f;
                    targetFogEnd = horizonOuterM * 0.96f;
                    targetFogStart = targetFogEnd * 0.48f;
                }
                else
                {
                    targetFogEnd = Stage1GameSettings.RenderDistanceChunks * 16f * 1.15f;
                    targetFogStart = targetFogEnd * 0.65f;
                }
                if (RenderSettings.fog && _underwaterCameraEffect.CurrentBlend01 <= 0.001f)
                {
                    RenderSettings.fogEndDistance = Mathf.MoveTowards(RenderSettings.fogEndDistance, targetFogEnd, dt * 150f);
                    RenderSettings.fogStartDistance = Mathf.MoveTowards(RenderSettings.fogStartDistance, targetFogStart, dt * 150f);
                }
            }

            int slot = _holsterCtrl.ActiveHolsterSlot;
            bool isBlueprintDrawingActive = _blueprintPlannerCtrl != null && _blueprintPlannerCtrl.IsDrawingModeActive;
            bool radialBlockCombatOrAim = _unifiedRadialWheel.IsOpen || Time.frameCount <= _unifiedRadialWheel.SuppressMouseActionUntilFrame;
            bool canCombat = !isBlueprintDrawingActive &&
                             !_miningCtrl.IsCrystalActive &&
                             !_holsterCtrl.IsBackpackOpen && !_escapeMenuCtrl.IsMenuOpen &&
                             !_recipeBookUi.IsOpen && !_holsterCtrl.IsCarryingShoulderLog &&
                             !_isBodyInspectMode && !radialBlockCombatOrAim &&
                             _holsterCtrl.HolsterTransitionRemaining <= 0.01f && (slot >= 1 && slot <= 3);
            float massScale = slot == 2 ? 1.45f : (slot == 3 ? 1.25f : 1.0f);
            bool isPlayerAirborne = _movementBridge.MovementState.IsGrounded == 0 || Mathf.Abs(_movementBridge.VerticalVelocity) > 1.2f;
            _combatBridge.IsPlayerExhaustedLock = _movementBridge.MovementState.IsExhaustedStaminaLock != 0;
            _combatBridge.IsPlayerHypothermic = Stage1GameSettings.EnableEnvironmentalEffects &&
                                                _movementBridge.Vitals.CoreBodyTempCelsius < ThermalAndBiologySystem.HypothermiaThresholdCelsius;
            bool crystalAltPaletteOpen = _miningCtrl.IsCrystalActive &&
                                         (Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt));
            bool isArchitectOverhead = _architectSiteCamera != null && _architectSiteCamera.IsOverheadActive;
            bool anyModalOpen = _holsterCtrl.IsBackpackOpen || _holsterCtrl.InventoryUi.IsChestWindowOpen ||
                                _escapeMenuCtrl.IsMenuOpen || _holsterCtrl.InventoryUi.IsCreativeCatalogOpen ||
                                _stoneKnappingCtrl.IsBusy ||
                                _recipeBookUi.IsOpen || _modStudioCtrl.IsOpen || _isBodyInspectMode ||
                                _unifiedRadialWheel.IsOpen || isArchitectOverhead;
            bool plankNailCursorOpen = _timberPreviewCtrl.IsLockingCameraForPlankNailMode && !anyModalOpen;
            if ((crystalAltPaletteOpen || plankNailCursorOpen) && !anyModalOpen)
            {
                _wasCrystalAltPaletteCursorOpen = true;
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
            else if (_wasCrystalAltPaletteCursorOpen)
            {
                _wasCrystalAltPaletteCursorOpen = false;
                if (!anyModalOpen && !_isPlayerDeathScreenOpen)
                {
                    Cursor.lockState = CursorLockMode.Locked;
                    Cursor.visible = false;
                }
            }
            bool lockCamForUi = anyModalOpen || crystalAltPaletteOpen || plankNailCursorOpen || (_blueprintPlannerCtrl != null && _blueprintPlannerCtrl.IsPointerOverPlannerUi);
            if (!lockCamForUi && !isBlueprintDrawingActive && !radialBlockCombatOrAim && !_miningCtrl.IsCrystalActive &&
                !_holsterCtrl.IsCarryingShoulderLog && !_stationOrBuildConsumedClickThisFrame &&
                !_timberPreviewConsumedClickThisFrame && !(_blueprintPlannerCtrl != null && _blueprintPlannerCtrl.ConsumedClickThisFrame) &&
                _holsterCtrl.HolsterTransitionRemaining <= 0.01f && Input.GetMouseButtonDown(0))
            {
                if (slot == 0)
                {
                    if (!TryHarvestAimedWorldBush())
                    {
                        _combatBridge.TryTriggerBareFistPunch(_rigAnimator.PlayerLeftArmSevered);
                    }
                }
                else if (slot == 1 || slot == 3)
                {
                    TryHarvestAimedWorldBush();
                }
            }
            float sens = Stage1GameSettings.MouseSensitivity;
            float ySign = Stage1GameSettings.InvertMouseY ? -1.0f : 1.0f;
            float rawMouseX = lockCamForUi ? 0f : Input.GetAxis("Mouse X");
            float rawMouseY = lockCamForUi ? 0f : Input.GetAxis("Mouse Y") * ySign;
            float mouseX = rawMouseX * sens;
            float mouseY = rawMouseY * sens;
            // Faz A.2: Biyomekanik cozucu durus ve hareket hizini her kare kullanir (0-GC)
            _combatBridge.ProbePlayerStance = (int)_movementBridge.MovementState.Stance;
            float pvx = _movementBridge.MovementState.VelocityX;
            float pvz = _movementBridge.MovementState.VelocityZ;
            _combatBridge.ProbePlayerSpeedMps = Mathf.Sqrt(pvx * pvx + pvz * pvz);
            if (_holsterCtrl.TryResolveEquippedSwordArchetype(out CombatWeaponArchetype equippedSwordArchetype) &&
                _combatBridge.ActiveWeaponArchetype != equippedSwordArchetype)
            {
                _combatBridge.SetWeaponArchetype(equippedSwordArchetype, WeaponPivot);
            }
            _combatBridge.WeaponViewDistanceOffsetMeters = Stage1GameSettings.WeaponViewDistanceOffset;

            bool axeInCarpentryOnlyModeCombat =
                _holsterCtrl.InventoryUi.GetActiveHotbarSlot().Kind == InventoryItemKind.ToolAxe &&
                _timberPreviewCtrl.ActiveAxeCarpentryMode != Stage1RigidTimberBridge.AxeCarpentryToolMode.TreeAndLooseChop;
            bool blockCombatMouseThisFrame = lockCamForUi || isBlueprintDrawingActive || _stationOrBuildConsumedClickThisFrame || _timberPreviewConsumedClickThisFrame || (_blueprintPlannerCtrl != null && _blueprintPlannerCtrl.ConsumedClickThisFrame) || axeInCarpentryOnlyModeCombat;
            _combatBridge.ExternalSuppressKeyFKick = _timberPreviewCtrl.ConsumedKeyFThisFrame || isBlueprintDrawingActive;
            _combatBridge.StepCombatAndCameraInput(
                mouseX, mouseY,
                !blockCombatMouseThisFrame && Input.GetMouseButton(0), !blockCombatMouseThisFrame && Input.GetMouseButton(1), !lockCamForUi && Input.GetMouseButtonUp(0),
                canCombat, massScale, dt, ref _cameraYaw, ref _cameraPitch,
                out _, out _, out _, _rigAnimator.PlayerLeftArmSevered,
                isPlayerAirborne, _movementBridge.VerticalVelocity,
                activeHolsterSlot: slot,
                unscaledGestureMouseX: rawMouseX,
                unscaledGestureMouseY: rawMouseY);
            _holsterCtrl.InventoryUi.CurrentPosture01 = _combatBridge.PlayerPosture01;
            _holsterCtrl.InventoryUi.ShowPostureBar = canCombat && (slot == 1 || _combatBridge.IsParryStance || _combatBridge.IsBoundInClash || _combatBridge.IsPostureBroken);
            float combatStaminaDrain = (_combatBridge.ConsumePendingStaminaDrain() + _miningCtrl.ConsumePendingMiningStaminaDrain()) *
                                       Stage1GameSettings.StaminaDrainMultiplier;
            if (combatStaminaDrain > 0f)
            {
                float stamBefore = _movementBridge.Vitals.Stamina;
                PhysicalCharacterControllerSystem.ConsumeStamina(
                    ref _movementBridge.Vitals,
                    ref _movementBridge.MovementState,
                    combatStaminaDrain);
                if (WaveADeepDiagnosticProbe.Enabled)
                {
                    WaveADeepDiagnosticProbe.RecordCombatHitEvent(new WaveACombatHitEventRecord
                    {
                        FrameIndex = Time.frameCount,
                        TimeSec = Time.time,
                        EventTag = "StaminaDrain_PlayController",
                        TargetType = "Player",
                        TargetId = slot,
                        SwingId = _combatBridge.CurrentSwingId,
                        FinalDamage = combatStaminaDrain,
                        StaminaBefore = stamBefore,
                        StaminaAfter = _movementBridge.Vitals.Stamina,
                        NoteTag = "PlayController"
                    });
                }
            }
            if (_combatBridge.IsFeintTriggeredLastFrame || _combatBridge.IsMorphTriggeredLastFrame || _combatBridge.IsKickOrBashActive)
            {
                _miningCtrl.LastFeedbackText = _combatBridge.LastCombatActionText;
            }
            // Head-First Turn-in-Place: Dururken once kafa/boyun ve omuzlar doner; +-52° asilinca veya yuruyunce/savurunca govde doner!
            bool intendingWalk = !_isBodyInspectMode && !lockCamForUi &&
                (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.D));
            float effSpeedForTurn = intendingWalk ? Mathf.Max(1.0f, _movementBridge.MovementState.CurrentSpeedMetersPerSec) : _movementBridge.MovementState.CurrentSpeedMetersPerSec;
            float bodyYawDeg = _rigAnimator.ResolveHeadFirstBodyYaw(
                _cameraYaw,
                effSpeedForTurn,
                _combatBridge.IsChamberingOrSwinging || _combatBridge.IsParryStance,
                _isBodyInspectMode,
                dt,
                _isFirstPersonMode);
            transform.rotation = Quaternion.Euler(0f, bodyYawDeg, 0f);
            _combatBridge.NearestEnemyHorizontalDistanceMeters = _creatureBridge.GetNearestAliveHostileHorizontalDistance(transform.position);
            Vector3 weaponMomentumDelta = _combatBridge.ConsumePendingBodyMomentumWorldDelta(transform, dt);
            if (weaponMomentumDelta.sqrMagnitude > 0.000001f)
            {
                _movementBridge.ApplyWeaponMomentumHorizontalStep(transform, _worldChunks, weaponMomentumDelta, dt);
            }
            if (_combatBridge.TryConsumeImmediateFootworkImpulse(transform, out Vector3 lungeVel, out float lungeDecay, out bool lungeKb, out float lungeDip))
            {
                _movementBridge.AddCombatFootworkImpulse(lungeVel, lungeDecay, lungeKb, lungeDip);
            }

            // Faz A.2: 1 kare bayat FPS kamerasi giderildi — StepRigAnimation (UpdateCameraPose) silah transformundan ONCE calisir!
            UnityEngine.Camera? rigCam = (_stoneKnappingCtrl.IsBusy && _stoneKnappingCtrl.Phase != Stage1StoneKnappingController.KnappingSessionPhase.RadialTemplateMenu)
                ? null
                : PlayerCamera;
            bool hideFpsPlannerArms = _blueprintPlannerCtrl != null &&
                                      _blueprintPlannerCtrl.IsDrawingModeActive &&
                                      _architectSiteCamera != null &&
                                      _architectSiteCamera.IsFpsPreviewMode;
            _rigAnimator.HideFirstPersonArmsAndTools = hideFpsPlannerArms;
            _rigAnimator.StepRigAnimation(
                transform, PlayerBodyRoot, rigCam, LeftWristCrystalTransform,
                in _movementBridge.MovementState, _isFirstPersonMode, _miningCtrl.IsCrystalActive, _cameraPitch,
                _combatBridge.CurrentSwingYawRad, _combatBridge.CurrentSwingPitchRad,
                _combatBridge.CurrentThrustExtensionMeters, SharedVoxelMaterial, dt, _worldChunks,
                _combatBridge.CurrentRightFistExtend01, _combatBridge.CurrentLeftFistExtend01,
                cameraYawDeg: _cameraYaw,
                isBodyInspectMode: _isBodyInspectMode,
                combatVerticalDipMeters: _movementBridge.CurrentCombatVerticalDipMeters);
            _rigAnimator.RuntimeArmorMeshResolver ??= ResolveArmorSlotGlbMeshCached;
            _rigAnimator.SyncEquipped3DArmorVisuals(
                in _movementBridge.Vitals, _isFirstPersonMode, _isBodyInspectMode, SharedVoxelMaterial,
                armorGlbMeshResolver: ResolveArmorSlotGlbMeshCached);
            if (_isBodyInspectMode && PlayerCamera != null)
            {
                StepBodyInspectionCameraAndInput(dt);
            }

            Transform? combatTool = slot == 2 && PickaxeVisualRoot != null
                ? PickaxeVisualRoot.transform
                : (slot == 3 && AxeVisualRoot != null
                    ? AxeVisualRoot.transform
                    : (slot == 1 ? WeaponPivot : null));
            _combatBridge.ApplyInertialWeaponTransform(
                combatTool, PlayerCamera, _weaponBaseLocalPos, _weaponBaseLocalRot, _isFirstPersonMode, _worldChunks, slot);
            if (hideFpsPlannerArms && combatTool != null)
            {
                combatTool.position = new Vector3(0f, -500f, 0f);
            }

            Transform? activeHeldForRig = combatTool != null
                ? combatTool
                : (slot >= 4 && _holsterCtrl.HeldMaterialBlockTransform != null
                    ? _holsterCtrl.HeldMaterialBlockTransform
                    : null);

            // Faz K.1 + F5: Dunya-hedefli cift-el IK cekicleme/mala sekanseri + kolları aktif esyaya kilitle!
            _dualHandIkSequencer.Tick(dt);
            bool isPlayerProne = _movementBridge.MovementState.Stance == CharacterStance.ProneCrawling ||
                                 _movementBridge.MovementState.Stance == CharacterStance.BleedOutCrawl;
            VisualInventorySlot activeHotbarItem = _holsterCtrl.InventoryUi.GetActiveHotbarSlot();
            _rigAnimator.DualHandIkSequencer = _dualHandIkSequencer;
            _rigAnimator.SolveRealArmsToActiveItem(
                transform,
                PlayerCamera,
                _isFirstPersonMode,
                slot,
                activeHeldForRig,
                _combatBridge,
                in activeHotbarItem,
                _miningCtrl.IsCrystalActive,
                SharedVoxelMaterial,
                _combatBridge.CurrentRightFistExtend01,
                _combatBridge.CurrentLeftFistExtend01,
                isPlayerProne);
            // Eski sahte ucan yumruk kutularini her zaman kapali tut (gercek insan kollari yumruk atiyor)
            _combatBridge.StepFirstPersonBareFistVisuals(
                PlayerCamera, SharedVoxelMaterial, isFirstPersonMode: false, activeHolsterSlot: 1, isCrystalActive: false);
            if (WaveADeepDiagnosticProbe.Enabled && PlayerCamera != null &&
                (_combatBridge.IsActiveAttackSwing || _combatBridge.IsChamberingOrSwinging || _combatBridge.IsParryStance))
            {
                Vector3 camPosBeforeRig = PlayerCamera.transform.position;
                Vector3 camEulerBeforeRig = PlayerCamera.transform.eulerAngles;
                Vector3 hiltW = combatTool != null ? combatTool.position : Vector3.zero;
                Vector3 tipW = _combatBridge.AreBladePointsValid ? _combatBridge.CurrBladeWorldPoints[Stage1DirectionalCombatBridge.BladeSamplePointCount - 1] : hiltW;
                WaveADeepDiagnosticProbe.BeginTransformLagSample(new WaveACombatTransformLagRecord
                {
                    FrameIndex = Time.frameCount,
                    TimeSec = Time.time,
                    IsFirstPerson = _isFirstPersonMode,
                    CamYawAtWeapon = camEulerBeforeRig.y,
                    CamPitchAtWeapon = camEulerBeforeRig.x > 180f ? camEulerBeforeRig.x - 360f : camEulerBeforeRig.x,
                    CamPosAtWeaponX = camPosBeforeRig.x,
                    CamPosAtWeaponY = camPosBeforeRig.y,
                    CamPosAtWeaponZ = camPosBeforeRig.z,
                    BladeSpeedMps = _combatBridge.BladeLocalSwingSpeedMetersPerSec,
                    TipWorldX = tipW.x,
                    TipWorldY = tipW.y,
                    TipWorldZ = tipW.z,
                    HiltWorldX = hiltW.x,
                    HiltWorldY = hiltW.y,
                    HiltWorldZ = hiltW.z,
                    GroundSkimTriggered = _combatBridge.LastFrameGroundSkimTriggered,
                    WallPushTriggered = _combatBridge.LastFrameWallPushTriggered
                });
            }
            _creatureBridge.EvaluateBareFistPunch(
                _combatBridge, PlayerCamera, transform,
                ref _movementBridge.Vitals, ref _movementBridge.MovementState,
                _miningCtrl, _worldChunks, SharedVoxelMaterial, _feedbackArenaBridge);

            if (canCombat)
            {
                _creatureBridge.EvaluateSweptBladeCombat(_combatBridge, dt, SharedVoxelMaterial, _feedbackArenaBridge);
                if (_combatBridge.IsActiveAttackSwing && _combatBridge.AreBladePointsValid &&
                    _combatBridge.CurrentSwingId != _lastModularDamageSwingId)
                {
                    Vector3 bladeTipWorld = _combatBridge.CurrBladeWorldPoints[Stage1DirectionalCombatBridge.BladeSamplePointCount - 1];
                    Vector3 bladeMidWorld = _combatBridge.CurrBladeWorldPoints[Stage1DirectionalCombatBridge.BladeSamplePointCount / 2];
                    if (slot == 2 || slot == 3 || _holsterCtrl.InventoryUi.GetActiveHotbarSlot().Kind == InventoryItemKind.ToolAxe)
                    {
                        byte choppedMat = 0;
                        int choppedCnt = 0;
                        string chopMsg = string.Empty;
                        var curAxeMode = _timberPreviewCtrl.ActiveAxeCarpentryMode;
                        bool hitCarpentry = false;

                        // Kip 1, 2, 3 dogrudan tiklama aninda milimetrik islenir; savurma yayi yalnizca Kip 0'da (Yapi Korumali Serbest Kesim!) calisir!
                        if (!_timberPreviewConsumedClickThisFrame &&
                            curAxeMode == Stage1RigidTimberBridge.AxeCarpentryToolMode.TreeAndLooseChop)
                        {
                            hitCarpentry =
                                (PlayerCamera != null && _rigidTimberBridge.TryExecuteAxeCarpentryAction(
                                    Stage1RigidTimberBridge.AxeCarpentryToolMode.TreeAndLooseChop,
                                    0,
                                    false,
                                    PlayerCamera.transform.position,
                                    PlayerCamera.transform.forward,
                                    3.60f,
                                    _worldChunks,
                                    out choppedMat,
                                    out choppedCnt,
                                    out chopMsg)) ||
                                _rigidTimberBridge.TryPhysicalBladeSwingHitDebris(
                                    bladeMidWorld, bladeTipWorld, 0.44f, _worldChunks, out choppedMat, out choppedCnt, out chopMsg);
                        }
                        else if (_timberPreviewConsumedClickThisFrame)
                        {
                            _lastModularDamageSwingId = _combatBridge.CurrentSwingId;
                        }

                        if (hitCarpentry)
                        {
                            _lastModularDamageSwingId = _combatBridge.CurrentSwingId;
                            if (choppedCnt > 0)
                            {
                                InventoryItemKind outKind = choppedMat == MaterialIdCatalog.WoodPlank
                                    ? InventoryItemKind.TimberPlank
                                    : InventoryItemKind.SplitFirewood;
                                _holsterCtrl.InventoryUi.TryAddHarvestedWorldItem(outKind, choppedMat, choppedCnt, _miningCtrl);
                            }
                            _miningCtrl.LastFeedbackText = chopMsg;
                        }
                    }
                }
            }

            bool isParrying = canCombat && _combatBridge.IsParrying;
            float hpBeforeAi = _movementBridge.Vitals.CurrentHp;
            _isChunkLoadedDelegateCached ??= IsChunkLoadedPredicate;
            Vector2 aiCamFwd = ResolveCameraForward2D();
            _creatureBridge.StepCreaturesAi(
                transform.position, isParrying, ref _movementBridge.Vitals,
                _worldChunks, _dirtyChunks, _collapseBridge, Time.time, dt, _combatBridge,
                SharedVoxelMaterial, _chunkContainerParent,
                simWorldTimeSec: _totalSimulatedGameSeconds,
                cameraForwardXZ: aiCamFwd,
                isChunkLoadedPredicate: _isChunkLoadedDelegateCached);
            DrainOffScreenDeltasForLoadedChunks();
            _feedbackArenaBridge.StepFeedbackAndArena(
                dt, transform, _combatBridge, ref _movementBridge.Vitals,
                SharedVoxelMaterial, _worldChunks, _rigAnimator.PlayerLeftArmSevered);
            // Faz K.3: Yaratik ve Duellocu bloklarindan dogan geri savrulmayi ayni karede (0-kare gecikme) uygula!
            if (_combatBridge.TryConsumeImmediateFootworkImpulse(transform, out Vector3 blockVel, out float blockDecay, out bool blockKb, out float blockDip))
            {
                _movementBridge.AddCombatFootworkImpulse(blockVel, blockDecay, blockKb, blockDip);
            }
            _movementBridge.FlushCombatFootworkImpulses(transform, _worldChunks, dt);
            if (_holsterCtrl.IsCreativeMode)
            {
                _movementBridge.Vitals.CurrentHp = _movementBridge.Vitals.MaxHp;
                _movementBridge.Vitals.Stamina = _movementBridge.Vitals.MaxStamina;
                _movementBridge.Vitals.LungOxygenPercent = 100f;
                _movementBridge.MovementState.IsExhaustedStaminaLock = 0;
            }
            else
            {
                _movementBridge.Vitals.CurrentHp = Mathf.Max(0.0f, _movementBridge.Vitals.CurrentHp);
                if (_movementBridge.Vitals.CurrentHp < hpBeforeAi - 0.1f)
                {
                    _holsterCtrl.NotifyPlayerDamaged(_miningCtrl);
                }
            }

            if (WaveADeepDiagnosticProbe.Enabled && PlayerCamera != null)
            {
                Vector3 camPosAfterRig = PlayerCamera.transform.position;
                Vector3 camEulerAfterRig = PlayerCamera.transform.eulerAngles;
                WaveADeepDiagnosticProbe.CompleteTransformLagSample(
                    Time.frameCount,
                    camEulerAfterRig.y,
                    camEulerAfterRig.x > 180f ? camEulerAfterRig.x - 360f : camEulerAfterRig.x,
                    camPosAfterRig.x,
                    camPosAfterRig.y,
                    camPosAfterRig.z);
            }

            if (!_escapeMenuCtrl.IsMenuOpen && !_holsterCtrl.InventoryUi.IsCreativeCatalogOpen &&
                !_recipeBookUi.IsOpen && !_isBodyInspectMode)
            {
                bool buildPlacementActive = _looseBuildSystem.HasValidGhostPlacement ||
                                            _timberPreviewCtrl.HasActiveToolPreview ||
                                            _timberPreviewCtrl.IsConsumingKeyR ||
                                            (_blueprintPlannerCtrl != null && _blueprintPlannerCtrl.IsConsumingKeyR) ||
                                            _logArchCartCtrl.IsPullingCart ||
                                            _holsterCtrl.IsCarryingShoulderLog;
                _stoneKnappingCtrl.Step(
                    dt, PlayerCamera, transform, _miningCtrl, _holsterCtrl, _combatBridge,
                    _worldChunks, _dirtyChunks, isBuildPlacementActive: buildPlacementActive);
                float knapStam = _stoneKnappingCtrl.ConsumePendingStaminaDrain() * Stage1GameSettings.StaminaDrainMultiplier;
                if (knapStam > 0f)
                {
                    PhysicalCharacterControllerSystem.ConsumeStamina(
                        ref _movementBridge.Vitals,
                        ref _movementBridge.MovementState,
                        knapStam);
                }
            }
        }

        /// <summary>FPS modunda kask/basi ShadowsOnly yapar, TPS modunda (F5) tam gorunur kilar; eklemli rig kuruldugunda statik kok heykeli gizler.</summary>
        public void ApplyFirstPersonVisibility()
        {
            if (PlayerBodyRoot == null) return;
            if (Application.isPlaying && SharedVoxelMaterial != null)
            {
                _rigAnimator.EnsureArticulatedLimbPivots(PlayerBodyRoot.transform, SharedVoxelMaterial);
            }

            bool hasArticulatedRig = PlayerBodyRoot.transform.Find("RigIK_PelvisRoot") != null;
            var rootMr = PlayerBodyRoot.GetComponent<MeshRenderer>();
            if (rootMr != null)
            {
                rootMr.enabled = !hasArticulatedRig;
            }

            bool isProne = _movementBridge.MovementState.Stance == CharacterStance.ProneCrawling;
            _rigAnimator.ApplyFirstPersonShadowPolicy(PlayerBodyRoot.transform, _isFirstPersonMode, isProne);
        }

        private bool _wasCrystalAltPaletteCursorOpen;

        private void HandleGameplayKeyTAction()
        {
            // 1) Nisangah veya yakinindaki sabitlenmis tel-kafes plan varsa (orn. 5/5 Kutuk El Arabasi, Iskele, Rampa, Vinc) dogrula ve el montajini baslat!
            if (_timberPreviewCtrl.PinnedBlueprintCount > 0)
            {
                UnityEngine.Camera? bpMatchCam = PlayerCamera;
                bool foundBp = _timberPreviewCtrl.TryFindAimedBlueprint(PlayerCamera, transform, out int bpIdx, out _);
                if (!foundBp && PlayerCamera != null)
                {
                    bpMatchCam = null;
                    foundBp = _timberPreviewCtrl.TryFindAimedBlueprint(null, transform, out bpIdx, out _);
                }
                if (foundBp && _timberPreviewCtrl.TryGetBlueprintKindAt(bpIdx, out TimberBuildPreviewKind bpKind))
                {
                    _timberPreviewCtrl.TryValidateGroundClusterAndStartAssembly(
                        bpKind, bpMatchCam, transform, _looseBuildSystem, out string valFb);
                    if (!string.IsNullOrEmpty(valFb))
                    {
                        _miningCtrl.LastFeedbackText = valFb;
                    }
                    return;
                }
            }

            // 2) Elde Moduler Iskele Kiti veya Makarali Santiye Vinci Kiti varsa yerlestirme onizlemesini temiz tut ve ipucu goster
            VisualInventorySlot heldSlot = _holsterCtrl.InventoryUi.GetActiveHotbarSlot();
            if (!heldSlot.IsEmpty &&
                (heldSlot.Kind == InventoryItemKind.ModularScaffoldingKit ||
                 heldSlot.Kind == InventoryItemKind.PulleyCraneKit))
            {
                _looseBuildSystem.CancelActiveBuildPlacement(_holsterCtrl, _miningCtrl, emptyHotbarSelectionIfHammer: false);
                if (_timberPreviewCtrl.HasActiveToolPreview)
                {
                    _timberPreviewCtrl.CancelPreview();
                }
                _miningCtrl.LastFeedbackText = heldSlot.Kind == InventoryItemKind.ModularScaffoldingKit
                    ? "🪜 Modüler İskele Kiti aktif: [Sol Tık] ile kur (mevcut iskele üstüne 2.04m istiflenebilir!) | [R] Döndür"
                    : "🏗️ Makaralı Şantiye Vinci Kiti aktif: [Sol Tık] ile kur (14.0m kaldırma yüksekliği!) | [R] Döndür";
                return;
            }

            // 3) Diger durumlarda Ilkel & Santiye (Zihin Insa / Hub Sekme 1) menusunu ac
            _looseBuildSystem.CancelActiveBuildPlacement(_holsterCtrl, _miningCtrl, emptyHotbarSelectionIfHammer: false);
            _recipeBookUi.OpenHub(1);
        }

        private void HandleCameraModeAndPersistenceHotkeys()
        {
            if (_stoneKnappingCtrl.IsBusy) return;

            // PT-03 & PT-04: Tekil [ESC] oncelik merdiveni (Acik modal pencereler ve aktif insa modu once kapanir; ESC menusune sizmaz!)
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                if (_blueprintPlannerCtrl.IsDrawingModeActive && !_escapeMenuCtrl.IsMenuOpen)
                {
                    // [ESC] kademeli planlayici iptali Step() icinde ConsumeKeyDown(KeyCode.Escape) ile islenir; Pause menusu acilmasin!
                    return;
                }
                if (_modStudioCtrl.IsOpen)
                {
                    _modStudioCtrl.SetOpen(false);
                    return;
                }
                if (_recipeBookUi.IsOpen)
                {
                    _recipeBookUi.Close(restoreCursorLock: true);
                    return;
                }
                if (_holsterCtrl.InventoryUi.IsCreativeCatalogOpen)
                {
                    _holsterCtrl.InventoryUi.IsCreativeCatalogOpen = false;
                    Cursor.lockState = CursorLockMode.Locked;
                    Cursor.visible = false;
                    return;
                }
                if (_isBodyInspectMode)
                {
                    _isBodyInspectMode = false;
                    _hoveredBodyArmorSlot = -1;
                    Cursor.lockState = CursorLockMode.Locked;
                    Cursor.visible = false;
                    return;
                }
                if (_wheelbarrowCtrl.IsPushingWheelbarrow)
                {
                    _wheelbarrowCtrl.TryHandleInteractKeyE(PlayerCamera, transform, _miningCtrl, _holsterCtrl, _combatBridge);
                    return;
                }
                if (_looseBuildSystem.HasValidGhostPlacement)
                {
                    _looseBuildSystem.CancelActiveBuildPlacement(
                        _holsterCtrl,
                        _miningCtrl,
                        emptyHotbarSelectionIfHammer: true,
                        customFeedback: "🔨 İnşa modu kapatıldı — el boşaltıldı.");
                    return;
                }
            }

            bool isBagOpen = _holsterCtrl.IsBackpackOpen;
            _toggleBackpackMatCallbackCached ??= ToggleBackpackMatCallback;
            _escapeMenuCtrl.StepEscapeKeyAndRebind(
                ref isBagOpen,
                _toggleBackpackMatCallbackCached,
                _creatureBridge,
                PlayerCamera);
            if (_escapeMenuCtrl.IsWaitingForKeyRebind) return;

            bool externalUiBlockingRecipeBook = _escapeMenuCtrl.IsMenuOpen ||
                                                _holsterCtrl.IsBackpackOpen ||
                                                _holsterCtrl.InventoryUi.IsCreativeCatalogOpen ||
                                                _stoneKnappingCtrl.IsBusy ||
                                                _isBodyInspectMode;
            bool recipeBookHandledHotkey = _recipeBookUi.StepHotkeys(externalUiBlockingRecipeBook);
            if (recipeBookHandledHotkey)
            {
                _recipeBookConsumedHotkeyFrame = Time.frameCount;
                if (Input.GetKeyDown(KeyCode.T))
                {
                    StratocraftDualInput.ConsumeKeyDown(KeyCode.T);
                }
            }
            if (_recipeBookUi.IsOpen)
            {
                _looseBuildSystem.CancelActiveBuildPlacement(_holsterCtrl, _miningCtrl, emptyHotbarSelectionIfHammer: false);
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }

            if (Input.GetKeyDown(KeyCode.F1))
            {
                _showAllHud = !_showAllHud;
                _miningCtrl.LastFeedbackText = _showAllHud ? "[F1] Arayuz (HUD) Acildi" : "[F1] Sinematik Mod: Tum Arayuz Gizlendi";
            }
            if (Input.GetKeyDown(KeyCode.F3))
            {
                _showDebugHudText = !_showDebugHudText;
                _miningCtrl.LastFeedbackText = _showDebugHudText ? "[F3] Gelistirici & Simulasyon Bilgi Yazilari Acildi" : "[F3] Ekran Bilgi Yazilari Gizlendi (Temiz Ekran)";
            }
            if (Input.GetKeyDown(KeyCode.F4))
            {
                if (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift))
                {
                    _timberPreviewCtrl.FreezePhysicsMode = !_timberPreviewCtrl.FreezePhysicsMode;
                    _miningCtrl.LastFeedbackText = _timberPreviewCtrl.FreezePhysicsMode
                        ? "❄️ FİZİK DONDURMA [Shift+F4] AÇIK (Test): Sabitsiz koyulan parçalar kaymaz/devrilmez!"
                        : "🌍 FİZİK DONDURMA [Shift+F4] KAPALI: Gerçek yerçekimi, devrilme ve eğim kayması aktif!";
                }
                else
                {
                    _holsterCtrl.ToggleCreativeMode(_miningCtrl);
                }
            }
            if (Input.GetKeyDown(KeyCode.Tab) && !_escapeMenuCtrl.IsMenuOpen && !_recipeBookUi.IsOpen)
            {
                VisualInventorySlot tabHeld = _holsterCtrl.InventoryUi.GetActiveHotbarSlot();
                bool holdingPlankOrThatch = !tabHeld.IsEmpty &&
                    (tabHeld.Kind == InventoryItemKind.TimberPlank || tabHeld.Kind == InventoryItemKind.ThatchBundle);
                bool holdingCourseAssist = !tabHeld.IsEmpty &&
                    (tabHeld.Kind == InventoryItemKind.FiredBrick ||
                     tabHeld.Kind == InventoryItemKind.AshlarBlock ||
                     tabHeld.Kind == InventoryItemKind.FreshConcreteBucket);
                if (holdingPlankOrThatch &&
                    !_holsterCtrl.InventoryUi.IsCreativeCatalogOpen &&
                    !_holsterCtrl.IsBackpackOpen &&
                    !_holsterCtrl.IsCreativeMode &&
                    !_blueprintPlannerCtrl.IsDrawingModeActive)
                {
                    ToggleOptionalPlankGridPreview(tabHeld.Kind);
                }
                else if ((holdingCourseAssist || _courseAssistPreview.IsActive) &&
                         !_holsterCtrl.InventoryUi.IsCreativeCatalogOpen &&
                         !_holsterCtrl.IsBackpackOpen &&
                         !_holsterCtrl.IsCreativeMode &&
                         !_blueprintPlannerCtrl.IsDrawingModeActive)
                {
                    ToggleCourseAssistPreview(tabHeld.Kind);
                }
                else
                {
                    _looseBuildSystem.CancelActiveBuildPlacement(_holsterCtrl, _miningCtrl, emptyHotbarSelectionIfHammer: false);
                    if (_holsterCtrl.IsCreativeMode)
                    {
                        _holsterCtrl.InventoryUi.IsCreativeCatalogOpen = !_holsterCtrl.InventoryUi.IsCreativeCatalogOpen;
                        if (_holsterCtrl.InventoryUi.IsCreativeCatalogOpen)
                        {
                            Cursor.lockState = CursorLockMode.None;
                            Cursor.visible = true;
                        }
                        else
                        {
                            Cursor.lockState = CursorLockMode.Locked;
                            Cursor.visible = false;
                        }
                    }
                    else
                    {
                        GameObject? swordGo = WeaponPivot != null ? WeaponPivot.gameObject : null;
                        _holsterCtrl.ToggleBackpackMat(
                            transform, TacticalBackpackMatRoot, swordGo, PickaxeVisualRoot, AxeVisualRoot,
                            SharedVoxelMaterial, ref _movementBridge.MovementState, ref _cameraPitch, ref _pitchBeforeBackpack, _miningCtrl);
                    }
                }
            }
            if (Input.GetKeyDown(KeyCode.U) && !_escapeMenuCtrl.IsMenuOpen && !_holsterCtrl.IsBackpackOpen &&
                !_holsterCtrl.InventoryUi.IsCreativeCatalogOpen && !_recipeBookUi.IsOpen && !_isPlayerDeathScreenOpen)
            {
                _looseBuildSystem.CancelActiveBuildPlacement(_holsterCtrl, _miningCtrl, emptyHotbarSelectionIfHammer: false);
                _isBodyInspectMode = !_isBodyInspectMode;
                _hoveredBodyArmorSlot = -1;
                if (_isBodyInspectMode)
                {
                    _bodyInspectOrbitYawOffset = 160f;
                    Cursor.lockState = CursorLockMode.None;
                    Cursor.visible = true;
                    _miningCtrl.LastFeedbackText = "🧍 CANLI 3B BEDEN İNCELEME [U]: Üzerindeki zırha tıkla çıkar/tak | [Sağ Tık Sürükle] Etrafında dön | [U/ESC] Çık";
                }
                else
                {
                    Cursor.lockState = CursorLockMode.Locked;
                    Cursor.visible = false;
                }
            }
            if ((Input.GetKeyDown(Stage1GameSettings.KeyCameraToggle) || Input.GetKeyDown(KeyCode.F5)) &&
                !_architectSiteCamera.IsActive)
            {
                _isFirstPersonMode = !_isFirstPersonMode;
                ApplyFirstPersonVisibility();
            }
            bool crystalAltPaletteHeldNow = _miningCtrl.IsCrystalActive && (Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt));
            if (Input.GetMouseButtonDown(0) && !_holsterCtrl.IsBackpackOpen && !_escapeMenuCtrl.IsMenuOpen &&
                !_holsterCtrl.InventoryUi.IsCreativeCatalogOpen &&
                !_recipeBookUi.IsOpen && !_isBodyInspectMode && !crystalAltPaletteHeldNow &&
                !_architectSiteCamera.IsOverheadActive && !_unifiedRadialWheel.IsOpen && !_unifiedRadialWheel.IsBlockingWorldInput &&
                Cursor.lockState != CursorLockMode.Locked)
            {
                Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false;
            }
            if (_escapeMenuCtrl.IsMenuOpen || _recipeBookUi.IsOpen) return;

            if (Input.GetKeyDown(KeyCode.LeftBracket))
            {
                HandleTimeScaleHotkeyStep(-1, resetToOne: false);
            }
            else if (Input.GetKeyDown(KeyCode.RightBracket))
            {
                HandleTimeScaleHotkeyStep(+1, resetToOne: false);
            }
            else if (Input.GetKeyDown(KeyCode.Backspace) && !_blueprintPlannerCtrl.IsDrawingModeActive)
            {
                HandleTimeScaleHotkeyStep(0, resetToOne: true);
            }

            bool ctrlHeld = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
            bool altHeld = Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt);
            bool shiftHeld = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);

            if ((Input.GetKeyDown(Stage1GameSettings.KeyMartialStance) || Input.GetKeyDown(KeyCode.G)) &&
                !_unifiedRadialWheel.IsBlockingWorldInput &&
                Time.frameCount != _unifiedRadialWheel.LastClosedFrame &&
                !shiftHeld && !ctrlHeld && !altHeld)
            {
                if (_holsterCtrl.ActiveHolsterSlot == 1 || _holsterCtrl.TryDrawOwnedSwordFromHotbar(_miningCtrl))
                {
                    KeyCode pressedKey = Input.GetKeyDown(Stage1GameSettings.KeyMartialStance)
                        ? Stage1GameSettings.KeyMartialStance
                        : KeyCode.G;
                    OpenSwordStanceRadialWheel(pressedKey);
                }
                else
                {
                    _miningCtrl.LastFeedbackText = "Dövüş duruşu çarkı için elinizde veya kemerinizde [1..9] bir Kılıç olmalı!";
                }
            }
            if (Input.GetKeyDown(KeyCode.X) &&
                !shiftHeld && !ctrlHeld && !altHeld &&
                !_holsterCtrl.IsBackpackOpen &&
                !_holsterCtrl.InventoryUi.IsCreativeCatalogOpen &&
                !_stoneKnappingCtrl.IsBusy &&
                !_isBodyInspectMode)
            {
                if (_holsterCtrl.ActiveHolsterSlot == 1 || _holsterCtrl.TryDrawOwnedSwordFromHotbar(_miningCtrl))
                {
                    _combatBridge.ToggleHalfSwordMode(_rigAnimator.PlayerLeftArmSevered);
                    _miningCtrl.LastFeedbackText = _combatBridge.LastCombatActionText;
                }
                else
                {
                    _miningCtrl.LastFeedbackText = "Yarı-Kılıç (Halbschwert) tutuşu için elinizde bir Kılıç olmalı!";
                }
            }
            if (Input.GetKeyDown(KeyCode.F8))
            {
                bool shiftF8 = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
                if (shiftF8 || _modStudioCtrl.IsOpen)
                {
                    _modStudioCtrl.ToggleStudio();
                    _miningCtrl.LastFeedbackText = _modStudioCtrl.IsOpen
                        ? "🛠️ Mod Stüdyosu açıldı ([Shift+F8] / [ESC] kapat)!"
                        : "🛠️ Mod Stüdyosu kapatıldı.";
                }
                else
                {
                    bool hasSwordReady = _holsterCtrl.ActiveHolsterSlot == 1 || _holsterCtrl.TryDrawOwnedSwordFromHotbar(_miningCtrl);
                    if (hasSwordReady)
                    {
                        _combatBridge.CycleWeaponArchetype(WeaponPivot);
                        _miningCtrl.LastFeedbackText = _combatBridge.LastCombatActionText;
                    }
                    else
                    {
                        _modStudioCtrl.ToggleStudio();
                        _miningCtrl.LastFeedbackText = "🛠️ Mod Stüdyosu açıldı (Kılıç eldeyken [F8] kılıç türünü değiştirir, [Shift+F8] her zaman Stüdyoyu açar).";
                    }
                }
            }
            if (Input.GetKeyDown(KeyCode.F10))
            {
                _holsterCtrl.ForceDrawSwordSlot1(_miningCtrl);
                _feedbackArenaBridge.CycleDuelistModeAndSummonArena(transform, SharedVoxelMaterial, _worldChunks);
                _miningCtrl.LastFeedbackText = _feedbackArenaBridge.ArenaStatusSummary;
            }
            if (Input.GetKeyDown(KeyCode.F11))
            {
                if (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift))
                {
                    CycleTestWeatherOverrideMode();
                }
                else
                {
                    CycleThermalAndFreezingTestMode();
                }
            }
            if (Input.GetKeyDown(KeyCode.F12)) CycleContinentBiomeAndCaveTeleport();
            if (Input.GetKeyDown(KeyCode.F6)) SaveAllChunksToRegionStore();
            if (Input.GetKeyDown(KeyCode.F9))
            {
                if (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift)) LoadAllChunksFromRegionStore();
                else CyclePlayerLimbDismembermentTest();
            }
            if (Input.GetKeyDown(KeyCode.F7)) RegenerateWorldWithNewRandomSeed();
            if (Input.GetKeyDown(KeyCode.Insert))
            {
                bool nextTraceState = !_combatBridge.TraceRecorder.ShowVisualGizmos;
                _combatBridge.TraceRecorder.ShowVisualGizmos = nextTraceState;
                _fluidTraceRecorder.IsEnabled = nextTraceState;
                if (nextTraceState)
                {
                    string probePath = Path.Combine(
                        Directory.GetCurrentDirectory(),
                        "Logs",
                        $"fluid_deep_probe_{DateTime.Now:yyyyMMdd_HHmmss}.jsonl");
                    int px = Mathf.FloorToInt(transform.position.x);
                    int py = Mathf.FloorToInt(transform.position.y);
                    int pz = Mathf.FloorToInt(transform.position.z);
                    FluidDeepDiagnosticProbe.BeginSession("PlayMode", probePath, enableWatch: true, px, py, pz, watchRadius: 5);
                }
                else
                {
                    FluidDeepDiagnosticProbe.EndSession(flushToDisk: true);
                }
                _miningCtrl.LastFeedbackText = nextTraceState
                    ? "[INSERT] DERIN SIVI TESHIS PROBU + TELEMETRI KAYDI ACIK (Logs/fluid_deep_probe_*.jsonl)!"
                    : "[INSERT] DERIN SIVI TESHIS PROBU KAYDEDILDI & KAPATILDI";
            }
            if (Input.GetKeyDown(KeyCode.Home))
            {
                if (!WaveADeepDiagnosticProbe.Enabled)
                {
                    string waveAPath = Path.Combine(
                        Directory.GetCurrentDirectory(),
                        "Logs",
                        $"waveA_deep_probe_{DateTime.Now:yyyyMMdd_HHmmss}.jsonl");
                    WaveADeepDiagnosticProbe.BeginSession("PlayMode_WaveA", waveAPath);
                    _miningCtrl.LastFeedbackText =
                        "[HOME] DALGA-A DERIN TESHIS PROBU ACIK! (Kilic/Canli/Biyoloji/Mimari -> Logs/waveA_deep_probe_*.jsonl)";
                }
                else
                {
                    WaveADeepDiagnosticProbe.EndSession(flushToDisk: true);
                    _miningCtrl.LastFeedbackText =
                        "[HOME] DALGA-A DERIN TESHIS PROBU KAYDEDILDI & KAPATILDI (Logs/waveA_deep_probe_*_summary.txt)";
                }
            }
        }

        private void CycleThermalAndFreezingTestMode()
        {
            _thermalTestMode = (_thermalTestMode + 1) % 3;
            if (_thermalTestMode == 1)
            {
                _movementBridge.Vitals.CoreBodyTempCelsius = 34.6f; _ambientTempCelsius = -28.0f;
                _miningCtrl.LastFeedbackText = "[F11 IKLIM TESTI 1/2: DONDURUCU KIS FIRTINASI (-28°C)] Usume & Hipotermi Basladi! (Vucut: 34.6°C -> Dayaniklilik Tuketimi +%45 Artar, HP Azalir!)";
            }
            else if (_thermalTestMode == 2)
            {
                _movementBridge.Vitals.CoreBodyTempCelsius = 39.4f; _ambientTempCelsius = 68.0f;
                _miningCtrl.LastFeedbackText = "[F11 IKLIM TESTI 2/2: VOLKANIK SICAK DALGASI (+68°C)] Asiri Isinma & Hipertermi Basladi! (Vucut: 39.4°C -> Su Havuzuna Girin veya [5] Matara Icin!)";
            }
            else
            {
                _movementBridge.Vitals.CoreBodyTempCelsius = 37.0f; _movementBridge.Vitals.Wetness01 = 0f;
                _miningCtrl.LastFeedbackText = "[F11 IKLIM TESTI SIFIRLANDI] Dogal Biyom Iklimine Donuldu (Vucut Isisi: 37.0°C Normal)";
            }
        }

        private void CycleContinentBiomeAndCaveTeleport()
        {
            _biomeTeleportIndex = (_biomeTeleportIndex + 1) % 10;
            float baseSurf = StratocraftFloatingIslandWorldGen.DefaultSurfaceBaseY;
            (Vector3 targetPos, bool isExplicitAlt, string label) = _biomeTeleportIndex switch
            {
                1 => (new Vector3(-8.2f, 75.0f, 8.2f), true, "[F12 KESIF 1/9] Yeralti Katman 1 — Sig Magara, Yeralti Nehri & Kadim Zindan Odasi (Y=75m | -21m Derinlik)"),
                2 => (new Vector3(-8.2f, 54.0f, 18.0f), true, "[F12 KESIF 2/9] Yeralti Katman 2 — Orta Kristal & Voronoi Stalagnate Sutunlu Magara Odasi (Y=54m | -42m Derinlik)"),
                3 => (new Vector3(12.0f, 12.2f, 18.0f), true, "[F12 KESIF 3/9] Yeralti Katman 4 — Kaynayan Magma Denizi & Obsidyen Kubbe Terasi (Y=12.2m | -84m Derinlik!)"),
                4 => (new Vector3(-96.0f, baseSurf + 2.0f, 96.0f), false, "[F12 KESIF 4/9] Biyom 1 — Demir Agaci ve Sisli Orman (X=-96m, Z=+96m | Dev Yikilabilir Demir Agaclari)"),
                5 => (new Vector3(96.0f, baseSurf + 2.0f, -96.0f), false, "[F12 KESIF 5/9] Biyom 3 — Zehirli Turba Batakligi ve Korozyon Asit Golleri (X=+96m, Z=-96m | +25°C Bataklik)"),
                6 => (new Vector3(0.0f, baseSurf + 18.0f, 650.0f), false, "[F12 KESIF 6/9] Biyom 4 — Kuzey Buzul Siradaglari (X=0m, Z=+650m | -26°C Dogal Usume & Hipotermi Zirvesi!)"),
                7 => (new Vector3(-950.0f, baseSurf + 8.0f, -650.0f), false, "[F12 KESIF 7/9] Biyom 6 — Kizil Kumtasi Kanyonu (X=-950m, Z=-650m | +44°C Kurak Kanyon Platosu)"),
                8 => (new Vector3(-24.0f, 136.5f, 24.0f), true, "[F12 KESIF 8/9] Biyom 10 — Ucan Gokyuzu Adalari Takimadasi (X=-24m, Y=136.5m, Z=+24m | Floatstone & Selale Adasi!)"),
                9 => (new Vector3(148500.0f, baseSurf + 4.0f, 0.0f), false, "[F12 KESIF 9/9] Biyom 11 — 150.000m (300km) Kita Siniri & Astral Hiclik Ucurumu (X=+148.500m | -35°C!)"),
                _ => (new Vector3(-1.4f, baseSurf + 2.0f, -5.2f), false, "[F12 KESIF SIFIRLANDI] Biyom 0 — Zumrut Baslangic Vadisi Meydani (X=-1.4m, Z=-5.2m | +20°C Iliman Vadi)")
            };

            int tCx = Mathf.FloorToInt(targetPos.x / 16f), tCz = Mathf.FloorToInt(targetPos.z / 16f);
            for (int dz = -1; dz <= 1; dz++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    int cx = StratocraftFloatingIslandWorldGen.InfiniteProceduralWorldMode
                        ? tCx + dx
                        : Mathf.Clamp(tCx + dx, StratocraftFloatingIslandWorldGen.ContinentChunkMin, StratocraftFloatingIslandWorldGen.ContinentChunkMax);
                    int cz = StratocraftFloatingIslandWorldGen.InfiniteProceduralWorldMode
                        ? tCz + dz
                        : Mathf.Clamp(tCz + dz, StratocraftFloatingIslandWorldGen.ContinentChunkMin, StratocraftFloatingIslandWorldGen.ContinentChunkMax);
                    if (!_worldChunks.ContainsKey((cx, cz))) CreateAndRegisterDynamicContinentChunk(cx, cz);
                }
            }
            if (!isExplicitAlt) targetPos.y = StratocraftFloatingIslandWorldGen.SampleIslandTopSurfaceY(targetPos.x, targetPos.z) + 1.25f;
            FlushPendingBackgroundDistantMeshBatch();
            transform.position = targetPos;
            UpdateNearPlayerColliderRing(tCx, tCz);
            UpdateFrustumVisibility();
            RebuildAllDirtyChunks(forceImmediateAll: true);
            _movementBridge.VerticalVelocity = 0f;
            _movementBridge.ResolveVoxelAndColliderDepenetration(transform, _worldChunks);
            _oxygenSampleTimer = 0f;
            if ((targetPos.x * targetPos.x + targetPos.z * targetPos.z) >= 75.0f * 75.0f)
            {
                _creatureBridge.SpawnBiomeCreaturesNearPosition(targetPos, _chunkContainerParent, SharedVoxelMaterial, _worldChunks);
            }
            _miningCtrl.LastFeedbackText = label;
        }

        private void CyclePlayerLimbDismembermentTest()
        {
            _playerDismembermentTestStep = (_playerDismembermentTestStep + 1) % 3;
            if (_playerDismembermentTestStep == 1)
            {
                _isFirstPersonMode = false;
                ApplyFirstPersonVisibility();
                _rigAnimator.PlayerLeftArmSevered = true;
                Transform stumpParent = _rigAnimator.LeftArmShoulderPivot != null
                    ? _rigAnimator.LeftArmShoulderPivot
                    : (PlayerBodyRoot != null ? PlayerBodyRoot.transform : transform);
                _creatureBridge.AttachGoreCapAndThrowLimb(
                    stumpParent, Vector3.zero, new Vector3(0.16f, 0.44f, 0.16f),
                    -transform.right * 3.5f + Vector3.up * 1.4f, SharedVoxelMaterial, "PlayerLeftArm");
                _miningCtrl.LastFeedbackText =
                    "[F9 OYUNCU UZUV KOPMASI TESTI 1/2] SOL KOL KOPTU! (Kanli GoreCap + Firlatilan Kol + Agir Silahlarda Tek El Cezasi Aktif!)";
            }
            else if (_playerDismembermentTestStep == 2)
            {
                _isFirstPersonMode = false;
                ApplyFirstPersonVisibility();
                _rigAnimator.PlayerRightLegSevered = true;
                Transform legParent = _rigAnimator.RightLegPivot != null
                    ? _rigAnimator.RightLegPivot
                    : (PlayerBodyRoot != null ? PlayerBodyRoot.transform : transform);
                _creatureBridge.AttachGoreCapAndThrowLimb(
                    legParent, new Vector3(0f, -0.25f, 0f), new Vector3(0.18f, 0.48f, 0.18f),
                    transform.right * 3.5f + Vector3.up * 1.2f, SharedVoxelMaterial, "PlayerRightLeg");
                _miningCtrl.LastFeedbackText =
                    "[F9 OYUNCU UZUV KOPMASI TESTI 2/2] SAG BACAK KOPTU! (Kanli GoreCap + Firlatilan Bacak + Topallama Yuruyusu Aktif!)";
            }
            else
            {
                _rigAnimator.PlayerLeftArmSevered = false;
                _rigAnimator.PlayerRightLegSevered = false;
                _miningCtrl.LastFeedbackText =
                    "[F9 OYUNCU UZUV KOPMASI TESTI SIFIRLANDI] Tum Oyuncu Uzuvlari (Sol Kol & Sag Bacak) Iyilesti!";
            }
        }

        private void RegenerateWorldWithNewRandomSeed()
        {
            FlushPendingBackgroundStreamBatch(returnUnusedToPool: true);
            FlushPendingBackgroundDistantMeshBatch();
            CompleteAllPendingColliderBakes();
            int nextSeed = UnityEngine.Random.Range(1000, 99999);
            StratocraftFloatingIslandWorldGen.ActiveWorldSeed = nextSeed;
            var keys = new List<(int cx, int cz)>(_worldChunks.Keys);
            if (keys.Count == 1)
            {
                var key = keys[0];
                _worldMicroPools.TryGetValue(key, out MicroVoxelPool4096?[]? mp);
                mp = EnsureAndResetChunkMicroPools(mp);
                _worldMicroPools[key] = mp;
                if (_fluidChunks.TryGetValue(key, out ushort[]? fl) && fl != null)
                {
                    PopulateChunkVoxelsFluidsAndMicroPools(key.cx, key.cz, _worldChunks[key], fl, mp);
                }
                else
                {
                    var tmpFl = new ushort[65536];
                    PopulateChunkVoxelsFluidsAndMicroPools(key.cx, key.cz, _worldChunks[key], tmpFl, mp);
                }
            }
            else if (keys.Count > 1)
            {
                for (int i = 0; i < keys.Count; i++)
                {
                    var key = keys[i];
                    _worldMicroPools.TryGetValue(key, out MicroVoxelPool4096?[]? mp);
                    _worldMicroPools[key] = EnsureAndResetChunkMicroPools(mp);
                }
                System.Threading.Tasks.Parallel.For(0, keys.Count, GetHalfCoreParallelOptions(), i =>
                {
                    var key = keys[i];
                    _worldMicroPools.TryGetValue(key, out MicroVoxelPool4096?[]? mp);
                    if (_fluidChunks.TryGetValue(key, out ushort[]? fl) && fl != null)
                    {
                        PopulateChunkVoxelsFluidsAndMicroPools(key.cx, key.cz, _worldChunks[key], fl, mp);
                    }
                    else
                    {
                        var tmpFl = new ushort[65536];
                        PopulateChunkVoxelsFluidsAndMicroPools(key.cx, key.cz, _worldChunks[key], tmpFl, mp);
                    }
                });
            }
            _salinityBitset.ClearAll();
            _soilMoistureSystem.ClearAll();
            _waterCycleSystem.ClearAll();
            _snowSystem.ClearAll();
            _fluidSystem.ClearAllActivityMasks();
            _chunkDirtyFlags.Clear();
            _chunkHydrologyClocks.Clear();
            _worldHydrologyLedger.ClearAll();
            _viewConePolicy.ClearTimers();
            _lastUploadedFluidVisualHash.Clear();
            if (_regionStore != null)
            {
                string saveRoot = Path.Combine(Application.persistentDataPath, "StratocraftStage1Save");
                _regionStore = new RegionFileStore(
                    saveRoot,
                    _telemetryLogger,
                    worldSeedForDelta: nextSeed,
                    customBaselineGenerator: PopulateRegionStoreSeedBaseline);
                _sessionStreamingStore = CreateFreshSessionStreamingStore(saveRoot, nextSeed);
                _persistencePipeline?.ResetForNewSeed(_sessionStreamingStore);
            }
            _regionalAtmosphereSystem.BindRealTerrainSampler(s_sampleMacroAtmosphereTerrainDelegate, refreshNow: false);
            _regionalAtmosphereSystem.RefreshAllTerrainFromSampler(
                reinitializeAtmosphere: true,
                totalWorldSeconds: _totalSimulatedGameSeconds);
            _seasonWeatherSystem.BindRegionalAtmosphere(_regionalAtmosphereSystem);
            _creatureBridge.ResetOffScreenSimulation(nextSeed, transform.position, _totalSimulatedGameSeconds);
            for (int i = 0; i < keys.Count; i++)
            {
                var k = keys[i];
                if (_chunkSubMeshCache.TryGetValue(k, out var subEntry))
                {
                    subEntry.ResetAllDirty();
                }
                RebuildChunkSkyOcclusionMap(k.cx, k.cz, _worldChunks[k]);
                if (_fluidChunks.TryGetValue(k, out ushort[]? fl) && fl != null)
                {
                    SeedCoastalOceanSalinityIfApplicable(k.cx, k.cz, fl);
                }
                _fluidKinematicsPool.ReleaseChunk(k.cx, k.cz);
                _fluidKinematicsViewMap.Remove(k);
                _organicTreeCanopySystem.ReleaseChunkTrees(k.cx, k.cz);
                _organicTreeCanopySystem.SpawnOrSyncChunkTrees(k.cx, k.cz, SharedVoxelMaterial, _worldChunks);
                _dirtyChunks.Add(k);
                _dirtyFluidChunks.Add(k);
            }
            RebuildDistantHorizonShellsForCurrentCenter(0, 0);
            _spawnedForageChunks.Clear();
            _spawnedBushChunks.Clear();
            ClearAllWorldBushes();
            _looseBuildSystem.ClearAllLooseParts();
            _campfireCtrl.ClearAllStations();
            _bloomeryCtrl.ClearAll();
            _wheelbarrowCtrl.ClearAll();
            _logArchCartCtrl.DisposeAll();
            _rigidTimberBridge.DisposeAll();
            _timberSiteRigCtrl.DisposeAll();
            _timberInteriorCtrl.DisposeAll();
            _timberPreviewCtrl.Dispose();
            _windmillCtrl.ClearAll();
            _miningCtrl.ClearAllDroppedWorldItems();
            ClearAllWeatherInstrumentVisuals();
            InitializeAtmosphereHydrologyAndWeatherInstruments();
            _lastUnloadScanPlayerCx = int.MinValue;
            _hasPendingUnloadLeftovers = false;
            _forceFrustumRefreshNextFrame = true;
            _miningCtrl.LastFeedbackText = $"[F7] YENI RASTGELE HARITA TOHUMU URETILDI (Seed={nextSeed} | {keys.Count} Gercek 3B VoxelChunk + Biyom Florasi Guncellendi)";
        }

        private void SaveAllChunksToRegionStore()
        {
            if (_regionStore == null) return;
            _persistencePipeline?.FlushAllPendingSync();
            uint curDay = (uint)Math.Max(0, _currentSolarEphem.YearIndex * 364 + _currentSolarEphem.DayOfYear);
            var batch = new List<ChunkSerializationSnapshot>(_worldChunks.Count);
            foreach (var kv in _worldChunks)
            {
                ushort[] fluids = _fluidChunks.TryGetValue(kv.Key, out ushort[]? f) && f != null ? f : new ushort[65536];
                StructureGraphSection? structGraph = null;
                bool hasPlayerStruct = ChunkContainsPlayerPlacedBlocks(kv.Value);
                _chunkDirtyFlags.TryGetValue(kv.Key, out ChunkDirtyFlags dFlags);
                if (dFlags == ChunkDirtyFlags.None) dFlags = ChunkDirtyFlags.Terrain;
                var sparseMoist = _soilMoistureSystem.ExportSparseMoisture(kv.Key.cx, kv.Key.cz);
                byte[]? snowSwe = _snowSystem.ExportSweUnits256OrNull(kv.Key.cx, kv.Key.cz);
                ulong[]? salBits = _salinityBitset.ExportChunkBitsCopyOrNull(kv.Key.cx, kv.Key.cz);
                batch.Add(new ChunkSerializationSnapshot(
                    kv.Key.cx,
                    kv.Key.cz,
                    kv.Value,
                    fluids,
                    lastVisitedGameDay: curDay,
                    isInsideClan: false,
                    hasActiveStructures: hasPlayerStruct,
                    lastSimulatedGameSeconds: _totalSimulatedGameSeconds,
                    dirtyFlags: dFlags,
                    sparseSoilMoisture: sparseMoist,
                    snowSwe256: snowSwe,
                    salinityBits1024: salBits,
                    structureGraph: structGraph));
            }
            _regionStore.SaveDirtyChunksBatchAsync(batch.ToArray()).GetAwaiter().GetResult();
            for (int i = 0; i < batch.Count; i++)
            {
                _chunkDeltaLog.ClearAppliedOverlayForSavedChunk(batch[i].ChunkX, batch[i].ChunkZ);
            }
            bool savedTimber = SaveTimberWorldStateSidecar();
            _miningCtrl.LastFeedbackText = savedTimber
                ? $"[F6] .sregion V3 + Ahşap Ev & Plan Kaydedildi ({batch.Count} chunk Voxel+Fluid+Nem+Kar + timber_cabin_state_v1.bin)"
                : $"[F6] .sregion V3 Kaydedildi ({batch.Count} chunk Voxel+Fluid+Nem+Kar -> Seed-Delta XOR + Zstd + XXH64)";
        }

        private static bool ChunkContainsPlayerPlacedBlocks(uint[] voxels)
        {
            int limit = Math.Min(voxels.Length, 16 * MaxEditableVoxelY * 16);
            for (int i = 256; i < limit; i += 4)
            {
                uint raw = voxels[i];
                if (raw != 0u && VoxelBitUtility.GetOriginState(raw) == BlokKokenDurumu.OyuncuItemBlogu)
                {
                    return true;
                }
            }
            return false;
        }

        private void LoadAllChunksFromRegionStore()
        {
            if (_regionStore == null) return;
            FlushPendingBackgroundDistantMeshBatch();
            int loadedCount = 0;
            foreach (var key in new List<(int cx, int cz)>(_worldChunks.Keys))
            {
                ChunkSerializationSnapshot? snap = _regionStore.TryLoadChunkAsync(key.cx, key.cz).GetAwaiter().GetResult();
                if (snap != null && snap.VoxelCells.Length == 65536)
                {
                    Array.Copy(snap.VoxelCells, _worldChunks[key], 65536);
                    RebuildChunkSkyOcclusionMap(key.cx, key.cz, _worldChunks[key]);
                    _dirtyChunks.Add(key);
                    if (snap.FluidCells != null && snap.FluidCells.Length == 65536 && _fluidChunks.TryGetValue(key, out ushort[]? fl))
                    {
                        Array.Copy(snap.FluidCells, fl, 65536);
                        _fluidKinematicsPool.ReleaseChunk(key.cx, key.cz);
                        _fluidKinematicsViewMap.Remove(key);
                        _lastUploadedFluidVisualHash.Remove(key);
                        _dirtyFluidChunks.Add(key);
                    }
                    _soilMoistureSystem.ReleaseChunk(key.cx, key.cz);
                    if (snap.SparseSoilMoisture != null && snap.SparseSoilMoisture.Length > 0)
                    {
                        _soilMoistureSystem.ImportSparseMoisture(key.cx, key.cz, snap.SparseSoilMoisture);
                    }
                    _snowSystem.ReleaseChunk(key.cx, key.cz);
                    if (snap.SnowSwe256 != null)
                    {
                        _snowSystem.ImportSweUnits256(key.cx, key.cz, snap.SnowSwe256);
                    }
                    if (snap.SalinityBits1024 != null)
                    {
                        _salinityBitset.ImportChunkBits(key.cx, key.cz, snap.SalinityBits1024);
                    }
                    if (snap.DirtyFlags != ChunkDirtyFlags.None)
                    {
                        _chunkDirtyFlags[key] = snap.DirtyFlags;
                    }
                    loadedCount++;
                }
            }
            bool loadedTimber = TryLoadTimberWorldStateSidecar();
            _miningCtrl.LastFeedbackText = loadedTimber
                ? $"[F9] .sregion + Ahşap Ev & Plan Yüklendi ({loadedCount} chunk + timber_cabin_state_v1.bin geri yüklendi)"
                : $"[F9] .sregion Yuklendi ({loadedCount} chunk Voxel+Fluid geri yuklendi)";
        }

        private string GetTimberSidecarPath()
        {
            string dir = System.IO.Path.Combine(Application.persistentDataPath, "StratocraftStage1Save");
            return System.IO.Path.Combine(dir, "timber_cabin_state_v1.bin");
        }

        public bool SaveTimberWorldStateSidecar()
        {
            try
            {
                string path = GetTimberSidecarPath();
                string? dir = System.IO.Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir)) System.IO.Directory.CreateDirectory(dir);
                string tmp = path + ".tmp";
                using (var fs = new System.IO.FileStream(tmp, System.IO.FileMode.Create, System.IO.FileAccess.Write, System.IO.FileShare.None))
                using (var bw = new System.IO.BinaryWriter(fs))
                {
                    bw.Write(0x53435442u); // 'SCTB'
                    bw.Write(1);           // Version
                    bw.Write(StratocraftFloatingIslandWorldGen.ActiveWorldSeed);

                    bw.Write(_bedSpawnService.HasBedSpawn);
                    bw.Write(_bedSpawnService.BedX);
                    bw.Write(_bedSpawnService.BedY);
                    bw.Write(_bedSpawnService.BedZ);
                    bw.Write(_bedSpawnService.InteriorBedFixtureId);
                    bw.Write(_bedSpawnService.InteriorBedWorldPos.X);
                    bw.Write(_bedSpawnService.InteriorBedWorldPos.Y);
                    bw.Write(_bedSpawnService.InteriorBedWorldPos.Z);

                    _rigidTimberBridge.WriteBinaryState(bw);
                    _timberInteriorCtrl.WriteBinaryState(bw);
                    _blueprintPlannerCtrl.WriteBinaryState(bw);
                }
                if (System.IO.File.Exists(path))
                {
                    System.IO.File.Delete(path);
                }
                System.IO.File.Move(tmp, path);
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[Stratocraft] Timber sidecar kaydedilemedi: {ex.Message}");
                return false;
            }
        }

        public bool TryLoadTimberWorldStateSidecar()
        {
            try
            {
                string path = GetTimberSidecarPath();
                if (!System.IO.File.Exists(path)) return false;
                using var fs = new System.IO.FileStream(path, System.IO.FileMode.Open, System.IO.FileAccess.Read, System.IO.FileShare.Read);
                using var br = new System.IO.BinaryReader(fs);
                uint magic = br.ReadUInt32();
                int version = br.ReadInt32();
                int savedSeed = br.ReadInt32();
                if (magic != 0x53435442u || version != 1 || savedSeed != StratocraftFloatingIslandWorldGen.ActiveWorldSeed)
                    return false;

                bool hasBed = br.ReadBoolean();
                int bx = br.ReadInt32();
                int by = br.ReadInt32();
                int bz = br.ReadInt32();
                uint bedFixId = br.ReadUInt32();
                var bedWPos = new System.Numerics.Vector3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle());
                if (!hasBed) _bedSpawnService.ClearBedSpawnPoint();
                else if (bedFixId != 0) _bedSpawnService.SetInteriorWoodBedSpawnPoint(bedFixId, bedWPos);
                else _bedSpawnService.SetBedSpawnPoint(bx, by, bz);

                _rigidTimberBridge.ReadBinaryState(br, SharedVoxelMaterial);
                _timberInteriorCtrl.ReadBinaryState(br, SharedVoxelMaterial, _bedSpawnService, _rigidTimberBridge);
                _blueprintPlannerCtrl.ReadBinaryState(br, _rigidTimberBridge);
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[Stratocraft] Timber sidecar yüklenemedi: {ex.Message}");
                return false;
            }
        }

        private void UpdateOxygenAndFloatingOrigin(float dt)
        {
            _oxygenSampleTimer -= dt;
            if (_oxygenSampleTimer <= 0f)
            {
                _oxygenSampleTimer = 0.30f;
                Vector3 head = transform.position + Vector3.up * 1.52f;
                int wx = Mathf.FloorToInt(head.x);
                int wy = _movementBridge.LastBreathAirVoxelY > 0
                    ? Mathf.Clamp(_movementBridge.LastBreathAirVoxelY, 0, 255)
                    : Mathf.Clamp(Mathf.FloorToInt(head.y), 0, 255);
                int wz = Mathf.FloorToInt(head.z);
                int cx = wx >= 0 ? (wx >> 4) : -(((-wx) + 15) >> 4), cz = wz >= 0 ? (wz >> 4) : -(((-wz) + 15) >> 4);
                if (_worldChunks.TryGetValue((cx, cz), out uint[]? raw))
                {
                    int lx = wx - cx * 16;
                    int lz = wz - cz * 16;
                    bool hasOverheadRoof = false;
                    if (_skyOcclusionMaps.TryGetValue((cx, cz), out ChunkSkyOcclusionMap256? headSkyMap) && headSkyMap != null)
                    {
                        hasOverheadRoof = !headSkyMap.HasOpenSkyAbove(lx, wy, lz);
                    }
                    else
                    {
                        int colBase = (lz << 4) | lx;
                        for (int sy = wy + 1; sy < MaxEditableVoxelY; sy++)
                        {
                            if (VoxelBitUtility.IsPhysicallySolid(raw[(sy << 8) | colBase]))
                            {
                                hasOverheadRoof = true;
                                break;
                            }
                        }
                    }

                    if (!hasOverheadRoof)
                    {
                        // Oyuncu acik gokyuzu altindaysa 384 KB kopyalama ve 65.536 voksel SkyOcclusion taramasi yapmadan O(1) acik atmosfer don!
                        _lastConnectedAirVoxels = 600;
                    }
                    else
                    {
                        _oxygenScratchChunk ??= new VoxelChunkComponent(cx, cz);
                        _fluidChunks.TryGetValue((cx, cz), out ushort[]? rawFluids);
                        EnclosedOxygenFloodFillSystem.PrepareScratchChunkForOxygenBfs(_oxygenScratchChunk, raw, rawFluids);
                        _lastConnectedAirVoxels = _oxygenSystem.MeasureConnectedAirVolume(_oxygenScratchChunk, lx, wy, lz, 600);
                    }
                }
                // DIKKAT: 256m'de transform.position ve chunk pozisyonlarini (0,0)'a geri kaydirma!
                // Aksi halde oyuncu (0,0)'daki sahne nesnelerinin (Klan Kristali / NPC) uzerine geri isinlanir ve pCx/pCz sifirlanip
                // etraftaki chunk'lar gizlenir. Gercek dunya koordinatlari (cx*16, 0, cz*16) kesintisiz sonsuz akis icin dogrudan korunur.
                _ = _floatingOriginSystem;
            }

            if (!Stage1GameSettings.EnableEnvironmentalEffects)
            {
                _movementBridge.Vitals.CoreBodyTempCelsius = 37.0f;
                _movementBridge.Vitals.Wetness01 = 0f;
                _movementBridge.Vitals.LungOxygenPercent = 100f;
                _ambientTempCelsius = StratocraftFloatingIslandWorldGen.SampleSurfaceBiomeBaseTemperatureCelsius(
                    transform.position.x, transform.position.z);
                _thermalSystem.SyncWindChillFallbackCelsius(_ambientTempCelsius);
                // Zehirli Turba Batakligi (Biyom 3) + yuksek islaklikta spor enfeksiyonu tetiklenir:
                if (!_holsterCtrl.IsCreativeMode &&
                    _movementBridge.Vitals.Wetness01 > 0.72f &&
                    StratocraftFloatingIslandWorldGen.GetBiomeId((int)transform.position.x, (int)transform.position.z) == 3)
                {
                    ThermalAndBiologySystem.ApplySporeInfection(ref _movementBridge.Vitals, _thermalSystem, 50.0f);
                }
                // Faz A.4 & A.5: Cevresel sicaklik efektleri kapali olsa da Hayatta Kalma aclik/susuzluk & 30sn BleedOut calisir!
                bool activeEffort = _movementBridge.MovementState.CurrentSpeedMetersPerSec > 4.2f || _combatBridge.IsActiveAttackSwing;
                ThermalAndBiologySystem.StepSurvivalMetabolismAndBleedOut(
                    ref _movementBridge.Vitals, dt, _holsterCtrl.IsCreativeMode, activeEffort);
                if (WaveADeepDiagnosticProbe.Enabled && Time.time >= _waveAVitalsProbeNextSampleTime)
                {
                    _waveAVitalsProbeNextSampleTime = Time.time + 0.5f;
                    WaveADeepDiagnosticProbe.RecordPlayerVitals(new WaveAPlayerVitalsRecord
                    {
                        FrameIndex = Time.frameCount, TimeSec = Time.time,
                        CurrentHp = _movementBridge.Vitals.CurrentHp, MaxHp = _movementBridge.Vitals.MaxHp,
                        Stamina = _movementBridge.Vitals.Stamina, HungerKcal = _movementBridge.Vitals.HungerKcal,
                        ThirstHydration = _movementBridge.Vitals.ThirstHydration,
                        HungerForcedReset = false, ThirstForcedReset = false,
                        CoreTempC = _movementBridge.Vitals.CoreBodyTempCelsius, AmbientTempC = _ambientTempCelsius,
                        Wetness01 = _movementBridge.Vitals.Wetness01, LungOxygenPct = _movementBridge.Vitals.LungOxygenPercent,
                        BleedRateHpPerSec = (_movementBridge.Vitals.ActiveDiseaseFlags & (byte)BiologicalAfflictionFlags.HeavyBleeding) != 0 ? 1.5f : 0f,
                        Stance = (int)_movementBridge.MovementState.Stance, BleedOutTimerSec = _movementBridge.Vitals.BleedOutTimerSeconds,
                        IsCreativeMode = _holsterCtrl.IsCreativeMode, ConsumableEventTag = string.Empty
                    });
                }
                return;
            }

            bool holdingTorch = _holsterCtrl.ActiveHolsterSlot == 4 && !_miningCtrl.IsCrystalActive;
            int effectiveAir = _movementBridge.Vitals.SubmergedDepthMeters > 0.1f ? 0 : _lastConnectedAirVoxels;
            _oxygenSystem.StepOxygen(ref _movementBridge.Vitals, effectiveAir, holdingTorch, dt);

            // Paket 4: A-Kararli Analitik Ustel (Exponential) Vucut Cekirdek Isisi & Islaklik (ThermalAndBiologySystem)
            float lavaDist = Mathf.Abs(transform.position.y - StratocraftFloatingIslandWorldGen.DefaultSurfaceBaseY) < 8.0f
                ? Vector2.Distance(new Vector2(transform.position.x, transform.position.z), new Vector2(8.5f, -7.2f))
                : 999f;
            float heatBonus = lavaDist < 7.5f ? (1f - lavaDist / 7.5f) * 26f : 0f;
            float physicalCampfireHeat = _campfireCtrl.EvaluateThermalBonusAndDrying(
                transform.position + Vector3.up * 0.8f,
                dt,
                _movementBridge.Vitals.SubmergedDepthMeters <= 0.05f,
                ref _movementBridge.Vitals.Wetness01);
            if (physicalCampfireHeat > heatBonus)
            {
                heatBonus = physicalCampfireHeat;
            }
            float bloomeryHeat = _bloomeryCtrl.EvaluateThermalBonus(transform.position + Vector3.up * 0.8f);
            if (bloomeryHeat > heatBonus)
            {
                heatBonus = bloomeryHeat;
            }
            if (_placedThermalStations.Count > 0)
            {
                Vector3 pPos = transform.position + Vector3.up * 0.8f;
                for (int i = _placedThermalStations.Count - 1; i >= 0; i--)
                {
                    Vector3Int st = _placedThermalStations[i];
                    int scx = st.x >= 0 ? (st.x >> 4) : -(((-st.x) + 15) >> 4);
                    int scz = st.z >= 0 ? (st.z >> 4) : -(((-st.z) + 15) >> 4);
                    if (_worldChunks.TryGetValue((scx, scz), out uint[]? stVox) && stVox != null)
                    {
                        byte stMat = VoxelBitUtility.GetMaterialId(stVox[(st.y << 8) | ((st.z - scz * 16) << 4) | (st.x - scx * 16)]);
                        if (stMat != MaterialIdCatalog.CampfireBlock && stMat != MaterialIdCatalog.PrimitiveStoneKilnBlock)
                        {
                            _placedThermalStations.RemoveAt(i);
                            continue;
                        }

                        float dist = Vector3.Distance(pPos, new Vector3(st.x + 0.5f, st.y + 0.5f, st.z + 0.5f));
                        if (dist < 5.8f)
                        {
                            float peak = stMat == MaterialIdCatalog.PrimitiveStoneKilnBlock ? 24.0f : 18.0f;
                            float bonus = (1f - dist / 5.8f) * peak;
                            if (bonus > heatBonus) heatBonus = bonus;
                            if (dist < 3.5f && _movementBridge.Vitals.SubmergedDepthMeters <= 0.05f)
                            {
                                _movementBridge.Vitals.Wetness01 = Mathf.Max(0f, _movementBridge.Vitals.Wetness01 - 0.14f * dt);
                            }
                        }
                    }
                }
            }

            // Faz 3.3: 3.5m Sicak Volkanik Kaya (MagmaBlock) Radyal Isi Yayilimi (+22C tepe) ve Islaklik Kurutma (0 B/kare GC)
            float hotRockBonus = _lavaSolidificationSystem.EvaluateNearbyHotRockThermalBonus(
                transform.position.x,
                transform.position.y,
                transform.position.z,
                _worldChunks,
                out bool hotRockDrying);
            if (hotRockBonus > 0f)
            {
                heatBonus += hotRockBonus;
            }
            if (hotRockDrying && _movementBridge.Vitals.SubmergedDepthMeters <= 0.05f)
            {
                _movementBridge.Vitals.Wetness01 = Mathf.Max(0f, _movementBridge.Vitals.Wetness01 - 0.16f * dt);
            }

            // Faz 3.2: Negatif alt-kot duzeltmesi ve C1-surekli Jeotermal U-Egrisi (-6..+4C sig magara -> +65..+110C derin magma)
            float surfaceTopY = StratocraftFloatingIslandWorldGen.SampleIslandTopSurfaceY(
                transform.position.x, transform.position.z);
            float signedRelAltitudeMeters = transform.position.y - surfaceTopY;
            bool isEnclosedCave = _lastConnectedAirVoxels < EnclosedOxygenFloodFillSystem.OpenAtmosphereThresholdVoxels ||
                                  signedRelAltitudeMeters < -4.5f;
            float biomeBaseTemp = StratocraftFloatingIslandWorldGen.SampleSurfaceBiomeBaseTemperatureCelsius(
                transform.position.x, transform.position.z);

            if (_thermalTestMode == 1)
            {
                _ambientTempCelsius = -28.0f + heatBonus;
            }
            else if (_thermalTestMode == 2)
            {
                _ambientTempCelsius = 68.0f;
            }
            else
            {
                _seasonWeatherSystem.EvaluateAtWorldTime(
                    _totalSimulatedGameSeconds,
                    StratocraftFloatingIslandWorldGen.GetBiomeRingIndex(transform.position.x, transform.position.z),
                    transform.position.y,
                    _regionalAtmosphereSystem,
                    transform.position.x,
                    transform.position.z);
                float atmoAirTempC = float.IsFinite(_currentPlayerAtmosphereCell.AirTempCelsius)
                    ? _currentPlayerAtmosphereCell.AirTempCelsius
                    : 17.5f;
                float synopticDelta = atmoAirTempC - 17.5f;
                float combinedBaseTemp = biomeBaseTemp + synopticDelta * 0.55f;
                // Paket 4B (IP-8): Hissedilen ruzgar sogugu (JAG/TI Wind Chill) StepBiologyWithThermalGear icinde
                // giysi ruzgar-kesiciligine (AggregateWindBlock01) gore hesaplandigi icin kuru hazne hava sicakligi baz alinir.
                // Gece sogumasi zaten _currentPlayerAtmosphereCell.AirTempCelsius icinde oldugu icin isNightTime: false gecilir.
                _ambientTempCelsius = ThermalAndBiologySystem.EvaluateAmbientTemperatureCelsius(
                    baseSeasonTempCelsius: combinedBaseTemp,
                    worldAltitudeMeters: signedRelAltitudeMeters,
                    isUndergroundEnclosed: isEnclosedCave,
                    isNightTime: false,
                    windSpeedMetersPerSec: 0f,
                    nearbyHeatSourceBonusCelsius: heatBonus,
                    absoluteWorldY: transform.position.y);
            }

            var cabinShelter = _timberInteriorCtrl.EvaluatePlayerThermalShelter(transform.position, _rigidTimberBridge, out bool cabinBlocksWind);
            if (cabinShelter.IsEnclosedWarmRoom || cabinShelter.IndoorTempDeltaC > 0.1f)
            {
                _ambientTempCelsius += cabinShelter.IndoorTempDeltaC;
            }
            if (cabinShelter.SmokeHazardWarning != 0 && !_holsterCtrl.IsCreativeMode)
            {
                _movementBridge.Vitals.LungOxygenPercent = Mathf.Max(0f, _movementBridge.Vitals.LungOxygenPercent - dt * 4.5f);
                _miningCtrl.LastFeedbackText =
                    "⚠️ BACA TIKANIK / DUMAN ZEHİRLENMESİ! Çatı üstü baca şaftı kurun!";
            }

            bool hasOpenSkyAbovePlayer = !isEnclosedCave &&
                                         cabinShelter.HasRoofOverhead == 0 &&
                                         _lastConnectedAirVoxels >= EnclosedOxygenFloodFillSystem.OpenAtmosphereThresholdVoxels;
            bool underLocalPrecipCloud = hasOpenSkyAbovePlayer &&
                                         (_cloudAndRainRenderer.IsWorldPointUnderActiveRain(
                                              transform.position.x, transform.position.y + 1.5f, transform.position.z, 0) ||
                                          _currentPlayerAtmosphereCell.SurfacePrecipMmPerHour > 0.1f);
            float effectivePlayerPrecipMmHr = underLocalPrecipCloud ? _currentPlayerAtmosphereCell.SurfacePrecipMmPerHour : 0.0f;
            float openSkyLiquidEquivalentMmHr = _currentPlayerAtmosphereCell.ActiveKind == PrecipitationKind.Snow
                ? (effectivePlayerPrecipMmHr * 0.45f)
                : effectivePlayerPrecipMmHr;
            float localWindForThermal = isEnclosedCave
                ? 0.0f
                : (_thermalTestMode == 1 ? Mathf.Max(18.0f, _currentPlayerLocalWind3D.SpeedMps) : _currentPlayerLocalWind3D.SpeedMps);
            if (cabinBlocksWind)
            {
                localWindForThermal *= (1.0f - Mathf.Clamp01(cabinShelter.SealFactor01));
            }
            float nearbyFireRadiantFluxKwM2 = heatBonus * 0.35f;

            PlayerThermalGearSummary gearSummary = _holsterCtrl.InventoryUi.StepEquippedClothingThermalState(
                _ambientTempCelsius,
                localWindForThermal,
                hasOpenSkyAbovePlayer ? openSkyLiquidEquivalentMmHr : 0.0f,
                _movementBridge.Vitals.SubmergedDepthMeters,
                nearbyFireRadiantFluxKwM2,
                dt);

            VisualInventorySlot heldSlot = _holsterCtrl.InventoryUi.GetActiveHotbarSlot();
            bool heldToolIsConductiveMetal = !heldSlot.IsEmpty &&
                ((heldSlot.Kind == InventoryItemKind.WeaponSword ||
                  heldSlot.Kind == InventoryItemKind.ToolPickaxe ||
                  heldSlot.Kind == InventoryItemKind.ToolAxe) && heldSlot.SubId == 0 ||
                 heldSlot.Kind == InventoryItemKind.MetalIngot ||
                 heldSlot.Kind == InventoryItemKind.WroughtIronBar);
            if (heldToolIsConductiveMetal)
            {
                gearSummary.ConductiveMetalLoad01 = Mathf.Clamp01(gearSummary.ConductiveMetalLoad01 + 0.30f);
                _holsterCtrl.InventoryUi.LastThermalGearSummary = gearSummary;
            }

            // Faz A.4 & A.5: Zorla 2000/100 sifirlama ve 20 HP taban kilidi kaldirildi!
            _holsterCtrl.InventoryUi.SyncEquippedArmorToVitals(ref _movementBridge.Vitals);
            if (_holsterCtrl.IsCreativeMode)
            {
                _movementBridge.Vitals.HungerKcal = 2500f;
                _movementBridge.Vitals.ThirstHydration = 100f;
                _movementBridge.Vitals.CurrentHp = _movementBridge.Vitals.MaxHp;
                _movementBridge.Vitals.BleedOutTimerSeconds = 30.0f;
            }
            else
            {
                _thermalSystem.StepBiologyWithThermalGear(
                    ref _movementBridge.Vitals,
                    airTempCelsius: _ambientTempCelsius,
                    localWindSpeedMps: localWindForThermal,
                    in gearSummary,
                    deltaTime: dt,
                    isSubmergedOrInRain: _movementBridge.Vitals.SubmergedDepthMeters > 0.05f ||
                                         (hasOpenSkyAbovePlayer && openSkyLiquidEquivalentMmHr > 0.25f));
                if (_movementBridge.Vitals.CurrentHp > 0.0f)
                {
                    _movementBridge.Vitals.BleedOutTimerSeconds = 30.0f;
                }
            }
            _holsterCtrl.InventoryUi.LastEffectiveWindChillCelsius = _thermalSystem.EffectiveWindChillCelsius;

            if (WaveADeepDiagnosticProbe.Enabled && Time.time >= _waveAVitalsProbeNextSampleTime)
            {
                _waveAVitalsProbeNextSampleTime = Time.time + 0.5f;
                WaveADeepDiagnosticProbe.RecordPlayerVitals(new WaveAPlayerVitalsRecord
                {
                    FrameIndex = Time.frameCount,
                    TimeSec = Time.time,
                    CurrentHp = _movementBridge.Vitals.CurrentHp,
                    MaxHp = _movementBridge.Vitals.MaxHp,
                    Stamina = _movementBridge.Vitals.Stamina,
                    HungerKcal = _movementBridge.Vitals.HungerKcal,
                    ThirstHydration = _movementBridge.Vitals.ThirstHydration,
                    HungerForcedReset = false,
                    ThirstForcedReset = false,
                    CoreTempC = _movementBridge.Vitals.CoreBodyTempCelsius,
                    AmbientTempC = _ambientTempCelsius,
                    Wetness01 = _movementBridge.Vitals.Wetness01,
                    LungOxygenPct = _movementBridge.Vitals.LungOxygenPercent,
                    BleedRateHpPerSec = (_movementBridge.Vitals.ActiveDiseaseFlags & (byte)BiologicalAfflictionFlags.HeavyBleeding) != 0 ? 1.5f : 0f,
                    Stance = (int)_movementBridge.MovementState.Stance,
                    BleedOutTimerSec = _movementBridge.Vitals.BleedOutTimerSeconds,
                    IsCreativeMode = _holsterCtrl.IsCreativeMode,
                    ConsumableEventTag = string.Empty
                });
            }
        }

        private bool TryDetectNearbyFreshwaterForDrinking()
        {
            if (_movementBridge.Vitals.SubmergedDepthMeters > 0.05f) return true;
            if (PlayerCamera == null) return false;
            Vector3 origin = PlayerCamera.transform.position;
            Vector3 dir = PlayerCamera.transform.forward;
            for (float d = 0.5f; d <= 3.6f; d += 0.35f)
            {
                Vector3 p = origin + dir * d;
                int wx = Mathf.FloorToInt(p.x), wy = Mathf.FloorToInt(p.y), wz = Mathf.FloorToInt(p.z);
                if (wy < 1 || wy >= MaxEditableVoxelY) continue;
                int cx = wx >= 0 ? (wx >> 4) : -(((-wx) + 15) >> 4);
                int cz = wz >= 0 ? (wz >> 4) : -(((-wz) + 15) >> 4);
                if (_fluidChunks.TryGetValue((cx, cz), out ushort[]? f) && f != null)
                {
                    var fc = new FluidCell16(f[(wy << 8) | ((wz - cz * 16) << 4) | (wx - cx * 16)]);
                    if (fc.Type == FluidType.Water && fc.Mass >= 8)
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        private void ClearAllWorldBushes()
        {
            for (int i = 0; i < _worldBushes.Count; i++)
            {
                if (_worldBushes[i].RootGo != null)
                {
                    UnityEngine.Object.Destroy(_worldBushes[i].RootGo);
                }
            }
            _worldBushes.Clear();
        }

        private void PopulateNearbySurfaceForagePickups(int pCx, int pCz)
        {
            int seed = StratocraftFloatingIslandWorldGen.ActiveWorldSeed;

            // Uzakta kalan (> 7 chunk) çalıları temizle ki bellek sabit kalsın ve geri dönüldüğünde yenilenebilsin
            for (int i = _worldBushes.Count - 1; i >= 0; i--)
            {
                WorldBushInstance b = _worldBushes[i];
                if (Mathf.Abs(b.ChunkX - pCx) > 7 || Mathf.Abs(b.ChunkZ - pCz) > 7)
                {
                    if (b.RootGo != null) UnityEngine.Object.Destroy(b.RootGo);
                    _spawnedBushChunks.Remove((b.ChunkX, b.ChunkZ));
                    _worldBushes.RemoveAt(i);
                }
            }

            if (_worldFloraContainer == null)
            {
                var containerGo = GameObject.Find("01_Faz2_BiomeFlora_And_WildBushes");
                if (containerGo == null) containerGo = new GameObject("01_Faz2_BiomeFlora_And_WildBushes");
                _worldFloraContainer = containerGo.transform;
            }

            int spawnedForageChunksThisFrame = 0;
            for (int dz = -2; dz <= 2; dz++)
            {
                for (int dx = -2; dx <= 2; dx++)
                {
                    if (spawnedForageChunksThisFrame >= 2) break;
                    int cx = pCx + dx;
                    int cz = pCz + dz;
                    if (!_worldChunks.ContainsKey((cx, cz))) continue;

                    bool chunkSpawnedAny = false;
                    // 1) Yüzey Doğal Fiziksel Eşyaları (Taş, Çakmaktaşı, Dal, Yaprak, Lif, Kil, Kum, Kuvars)
                    if (!_spawnedForageChunks.Contains((cx, cz)) && _miningCtrl.ActiveDroppedWorldItemCount < 168)
                    {
                        chunkSpawnedAny = true;
                        _spawnedForageChunks.Add((cx, cz));
                        for (int slot = 0; slot < 5; slot++)
                        {
                            if (_miningCtrl.ActiveDroppedWorldItemCount >= 176) break;
                            if (!StratocraftFloatingIslandWorldGen.TryGetBiomeForageNode(
                                    cx, cz, seed, slot, out int wx, out int wz,
                                    out StratocraftFloatingIslandWorldGen.BiomeForageDropKind dropKind))
                            {
                                continue;
                            }

                            float estY = StratocraftFloatingIslandWorldGen.SampleIslandTopSurfaceY(wx, wz);
                            float spawnY = estY + 0.18f;
                            if (VoxelSurfaceNetsGroundSampler.TrySampleSurfaceHeightAndNormal(
                                    wx + 0.5f, wz + 0.5f, estY + 0.6f, 3.8f, _worldChunks, out float exactSurfY, out _))
                            {
                                spawnY = exactSurfY + 0.10f;
                            }

                            (InventoryItemKind kind, byte subMat, int count) = dropKind switch
                            {
                                StratocraftFloatingIslandWorldGen.BiomeForageDropKind.FlintStone =>
                                    (InventoryItemKind.FlintStone, MaterialIdCatalog.Basalt, 1),
                                StratocraftFloatingIslandWorldGen.BiomeForageDropKind.Stick =>
                                    (InventoryItemKind.Stick, MaterialIdCatalog.OakWood, 1),
                                StratocraftFloatingIslandWorldGen.BiomeForageDropKind.LeafPile =>
                                    (InventoryItemKind.LeafPile, MaterialIdCatalog.Grass, 1),
                                StratocraftFloatingIslandWorldGen.BiomeForageDropKind.PlantFiber =>
                                    (InventoryItemKind.PlantFiber, MaterialIdCatalog.GlowingMoss, 1),
                                StratocraftFloatingIslandWorldGen.BiomeForageDropKind.RoughStone =>
                                    (InventoryItemKind.RoughStoneChunk, MaterialIdCatalog.Stone, 1),
                                StratocraftFloatingIslandWorldGen.BiomeForageDropKind.BasaltStone =>
                                    (InventoryItemKind.RoughStoneChunk, MaterialIdCatalog.Basalt, 1),
                                StratocraftFloatingIslandWorldGen.BiomeForageDropKind.ClayLump =>
                                    (InventoryItemKind.ClayLump, MaterialIdCatalog.Clay, 1),
                                StratocraftFloatingIslandWorldGen.BiomeForageDropKind.SandPile =>
                                    (InventoryItemKind.SandPile, MaterialIdCatalog.Sand, 1),
                                StratocraftFloatingIslandWorldGen.BiomeForageDropKind.QuartzCluster =>
                                    (InventoryItemKind.OreChunk, MaterialIdCatalog.QuartzGem, 1),
                                _ => (InventoryItemKind.Empty, (byte)0, 0)
                            };
                            if (kind == InventoryItemKind.Empty) continue;

                            PhysicalItemShapeDna dna = PhysicalItemShapeDna.CreateFromWorldCoord(
                                wx, Mathf.RoundToInt(spawnY * 2f), wz, (uint)(seed ^ (slot * 7919)));
                            float jitterX = ((dna.EffectiveSeed & 0x3Fu) / 63f - 0.5f) * 0.45f;
                            float jitterZ = (((dna.EffectiveSeed >> 6) & 0x3Fu) / 63f - 0.5f) * 0.45f;
                            _miningCtrl.SpawnPhysicalWorldItem(
                                new Vector3(wx + 0.5f + jitterX, spawnY, wz + 0.5f + jitterZ),
                                kind,
                                subMat,
                                count,
                                dna,
                                SharedVoxelMaterial,
                                customLabel: null,
                                isNaturalRestingSpawn: true);
                        }
                    }

                    // 2) Kırılabilir 3B Yabani Çalılar (Çorak Biyomlarda 0 Adet!)
                    if (!_spawnedBushChunks.Contains((cx, cz)) && _worldBushes.Count < 88)
                    {
                        chunkSpawnedAny = true;
                        _spawnedBushChunks.Add((cx, cz));
                        for (int bushSlot = 0; bushSlot < 3; bushSlot++)
                        {
                            if (_worldBushes.Count >= 92) break;
                            if (!StratocraftFloatingIslandWorldGen.TryGetBiomeBushNode(
                                    cx, cz, seed, bushSlot, out int bwx, out int bwz,
                                    out bool hasBerries, out bool isDryDesert, out bool isSwampReed))
                            {
                                continue;
                            }

                            float estY = StratocraftFloatingIslandWorldGen.SampleIslandTopSurfaceY(bwx, bwz);
                            float surfY = estY;
                            Vector3 surfNormal = Vector3.up;
                            if (VoxelSurfaceNetsGroundSampler.TrySampleSurfaceHeightAndNormal(
                                    bwx + 0.5f, bwz + 0.5f, estY + 0.6f, 4.0f, _worldChunks, out float exactY, out Vector3 exactN))
                            {
                                surfY = exactY;
                                surfNormal = exactN;
                            }

                            byte bushSubMat = isDryDesert
                                ? MaterialIdCatalog.OakWood
                                : (isSwampReed ? MaterialIdCatalog.GlowingMoss : MaterialIdCatalog.Grass);
                            uint flags = hasBerries ? PhysicalItemShapeDna.FlagHasBerries : 0u;
                            var bushDna = new PhysicalItemShapeDna(
                                (uint)Mathf.Abs((bwx * 73856093) ^ (bwz * 19349663) ^ seed ^ (bushSlot * 12582917)) | 1u,
                                0UL,
                                1.0f,
                                20,
                                flags);

                            Mesh bushMesh = PhysicalItemMeshFactory.GetOrCreateMesh(
                                PhysicalItemArchetype.WildBushFoliage, bushSubMat, in bushDna, out Vector3 bushScale);
                            if (isDryDesert) bushScale *= 0.78f;
                            else if (isSwampReed) bushScale = new Vector3(bushScale.x * 0.72f, bushScale.y * 1.28f, bushScale.z * 0.72f);

                            Vector3 pos = new Vector3(bwx + 0.5f, surfY + bushScale.y * 0.36f, bwz + 0.5f);
                            var bushGo = new GameObject($"WildBush_{cx}_{cz}_{bushSlot}");
                            bushGo.transform.SetParent(_worldFloraContainer, false);
                            var mf = bushGo.AddComponent<MeshFilter>();
                            mf.sharedMesh = bushMesh;
                            var mr = bushGo.AddComponent<MeshRenderer>();
                            mr.shadowCastingMode = ShadowCastingMode.Off;
                            if (SharedVoxelMaterial != null) mr.sharedMaterial = SharedVoxelMaterial;

                            float yaw = bushDna.EffectiveSeed % 360u;
                            Quaternion slopeAlign = Quaternion.FromToRotation(Vector3.up, Vector3.Slerp(Vector3.up, surfNormal, 0.45f));
                            bushGo.transform.SetPositionAndRotation(pos, slopeAlign * Quaternion.Euler(0f, yaw, 0f));
                            bushGo.transform.localScale = bushScale;

                            _worldBushes.Add(new WorldBushInstance
                            {
                                RootGo = bushGo,
                                MeshFilter = mf,
                                WorldCenter = pos,
                                ShapeDna = bushDna,
                                ChunkX = cx,
                                ChunkZ = cz,
                                SubMaterialId = bushSubMat,
                                HasBerries = hasBerries,
                                IsDryDesert = isDryDesert,
                                IsSwampReed = isSwampReed,
                                IsHarvested = false
                            });
                        }
                    }

                    if (chunkSpawnedAny) spawnedForageChunksThisFrame++;
                }
                if (spawnedForageChunksThisFrame >= 2) break;
            }
        }

        private int FindAimedUnharvestedBushIndex(float maxReach = 2.75f)
        {
            if (_worldBushes.Count == 0) return -1;
            Vector3 rayOrigin = PlayerCamera != null ? PlayerCamera.transform.position : transform.position + new Vector3(0f, 1.52f, 0f);
            Vector3 rayDir = PlayerCamera != null ? PlayerCamera.transform.forward : transform.forward;
            if (rayDir.sqrMagnitude < 0.001f) rayDir = Vector3.forward;
            rayDir.Normalize();

            int bestIdx = -1;
            float bestScore = float.MaxValue;
            Vector3 playerChest = transform.position + new Vector3(0f, 0.9f, 0f);

            for (int i = 0; i < _worldBushes.Count; i++)
            {
                WorldBushInstance b = _worldBushes[i];
                if (b.IsHarvested || b.RootGo == null) continue;

                float distPlayer = Vector3.Distance(playerChest, b.WorldCenter);
                float distCam = Vector3.Distance(rayOrigin, b.WorldCenter);
                if (distPlayer > maxReach && distCam > maxReach + 0.45f) continue;

                Vector3 toBush = b.WorldCenter - rayOrigin;
                float along = Vector3.Dot(toBush, rayDir);
                if (along < -0.1f || along > maxReach + 0.55f) continue;

                Vector3 closest = rayOrigin + rayDir * Mathf.Max(0f, along);
                float perp = Vector3.Distance(closest, b.WorldCenter);
                if (perp > 0.72f) continue;

                float score = perp * 2.1f + along * 0.35f;
                if (score < bestScore)
                {
                    bestScore = score;
                    bestIdx = i;
                }
            }

            return bestIdx;
        }

        private bool TryHarvestAimedWorldBush()
        {
            int idx = FindAimedUnharvestedBushIndex(2.75f);
            if (idx < 0) return false;

            WorldBushInstance bush = _worldBushes[idx];
            bush.IsHarvested = true;
            if (bush.MeshFilter != null && bush.RootGo != null)
            {
                Mesh bareMesh = PhysicalItemMeshFactory.GetOrCreateMesh(
                    PhysicalItemArchetype.WildBushBareRoots, MaterialIdCatalog.OakWood, in bush.ShapeDna, out Vector3 rootScale);
                bush.MeshFilter.sharedMesh = bareMesh;
                bush.RootGo.transform.localScale = rootScale;
                bush.RootGo.transform.position = new Vector3(
                    bush.WorldCenter.x,
                    bush.WorldCenter.y - 0.16f,
                    bush.WorldCenter.z);
            }

            PhysicalCharacterControllerSystem.ConsumeStamina(
                ref _movementBridge.Vitals,
                ref _movementBridge.MovementState,
                1.5f * Stage1GameSettings.StaminaDrainMultiplier);

            Vector3 baseSpawn = bush.WorldCenter + new Vector3(0f, 0.18f, 0f);
            int wx = Mathf.RoundToInt(baseSpawn.x);
            int wy = Mathf.RoundToInt(baseSpawn.y);
            int wz = Mathf.RoundToInt(baseSpawn.z);
            uint s = bush.ShapeDna.EffectiveSeed;

            if (bush.IsDryDesert)
            {
                var stickDna = PhysicalItemShapeDna.CreateFromWorldCoord(wx, wy, wz, s ^ 0x11u);
                _miningCtrl.SpawnPhysicalWorldItem(baseSpawn, InventoryItemKind.Stick, MaterialIdCatalog.OakWood, 1, stickDna, SharedVoxelMaterial);
                _miningCtrl.LastFeedbackText = "🌿 KURU ÇALI KIRILDI (-1.5 EP): Yere 1x Kuru Dal düştü ([E] ile al)!";
            }
            else if (bush.IsSwampReed)
            {
                for (int k = 0; k < 2; k++)
                {
                    var fibDna = PhysicalItemShapeDna.CreateFromWorldCoord(wx + k, wy, wz, s ^ (uint)(0x21 + k * 17));
                    _miningCtrl.SpawnPhysicalWorldItem(
                        baseSpawn + new Vector3((k - 0.5f) * 0.18f, 0.05f, 0f),
                        InventoryItemKind.PlantFiber, MaterialIdCatalog.GlowingMoss, 1, fibDna, SharedVoxelMaterial);
                }
                var stickDna = PhysicalItemShapeDna.CreateFromWorldCoord(wx, wy, wz + 1, s ^ 0x55u);
                _miningCtrl.SpawnPhysicalWorldItem(baseSpawn, InventoryItemKind.Stick, MaterialIdCatalog.OakWood, 1, stickDna, SharedVoxelMaterial);
                _miningCtrl.LastFeedbackText = "🌿 SAZLIK ÇALISI YOLUNDU (-1.5 EP): Yere 2x Bitki Lifi + 1x Dal düştü ([E] ile al)!";
            }
            else
            {
                for (int k = 0; k < 2; k++)
                {
                    var stickDna = PhysicalItemShapeDna.CreateFromWorldCoord(wx + k, wy, wz, s ^ (uint)(0x31 + k * 19));
                    _miningCtrl.SpawnPhysicalWorldItem(
                        baseSpawn + new Vector3((k - 0.5f) * 0.20f, 0.04f, 0.06f),
                        InventoryItemKind.Stick, MaterialIdCatalog.OakWood, 1, stickDna, SharedVoxelMaterial);

                    var leafDna = PhysicalItemShapeDna.CreateFromWorldCoord(wx, wy + k, wz + k, s ^ (uint)(0x71 + k * 23));
                    _miningCtrl.SpawnPhysicalWorldItem(
                        baseSpawn + new Vector3(0.06f, 0.06f, (k - 0.5f) * 0.20f),
                        InventoryItemKind.LeafPile, MaterialIdCatalog.Grass, 1, leafDna, SharedVoxelMaterial);
                }

                var fiberDna = PhysicalItemShapeDna.CreateFromWorldCoord(wx - 1, wy, wz, s ^ 0x99u);
                _miningCtrl.SpawnPhysicalWorldItem(baseSpawn, InventoryItemKind.PlantFiber, MaterialIdCatalog.GlowingMoss, 1, fiberDna, SharedVoxelMaterial);

                if (bush.HasBerries)
                {
                    var berryDna = PhysicalItemShapeDna.CreateFromWorldCoord(wx, wy + 1, wz - 1, s ^ 0xBBu);
                    _miningCtrl.SpawnPhysicalWorldItem(
                        baseSpawn + new Vector3(0f, 0.10f, 0f),
                        InventoryItemKind.FoodWildBerries, MaterialIdCatalog.Grass, 1, berryDna, SharedVoxelMaterial);
                    _miningCtrl.LastFeedbackText = "🍓 BÖĞÜRTLENLİ ÇALI YOLUNDU (-1.5 EP): Dal, Yaprak, Lif ve Yabani Böğürtlen yere saçıldı ([E] ile al)!";
                }
                else
                {
                    _miningCtrl.LastFeedbackText = "🌿 YABANİ ÇALI YOLUNDU (-1.5 EP): Kuru Dal, Yaprak Demeti ve Bitki Lifi yere saçıldı ([E] ile al)!";
                }
            }

            return true;
        }

        private void CompleteAndRemovePendingColliderBake((int cx, int cz) key)
        {
            if (_pendingColliderBakes.TryGetValue(key, out PendingColliderBake pending))
            {
                pending.Handle.Complete();
                _pendingColliderBakes.Remove(key);
            }
        }

        private void CompleteAllPendingColliderBakes()
        {
            if (_pendingColliderBakes.Count == 0) return;
            foreach (var kv in _pendingColliderBakes)
            {
                kv.Value.Handle.Complete();
            }
            _pendingColliderBakes.Clear();
        }

        private void ScheduleOrQueueAsyncColliderBake((int cx, int cz) key, Mesh mesh, MeshCollider mc)
        {
            if (mesh == null || mesh.vertexCount < 3)
            {
                CompleteAndRemovePendingColliderBake(key);
                mc.enabled = false;
                return;
            }

            if (!Stage1GameSettings.EnableBurstAndAsyncBakeMesh)
            {
                CompleteAndRemovePendingColliderBake(key);
                mc.sharedMesh = null;
                mc.sharedMesh = mesh;
                mc.enabled = true;
                return;
            }

            if (_pendingColliderBakes.TryGetValue(key, out PendingColliderBake existing))
            {
                if (existing.BakedMesh == mesh)
                {
                    return;
                }
                existing.Handle.Complete();
                _pendingColliderBakes.Remove(key);
            }

            Unity.Jobs.JobHandle handle = HybridSurfaceNetsAndShapeMesher.ScheduleAsyncColliderBake(mesh);
            _pendingColliderBakes[key] = new PendingColliderBake
            {
                Handle = handle,
                BakedMesh = mesh
            };
        }

        private void PollCompletedAsyncColliderBakes(int pCx, int pCz)
        {
            if (_pendingColliderBakes.Count == 0) return;
            _completedColliderBakeKeysScratch.Clear();
            foreach (var kv in _pendingColliderBakes)
            {
                if (kv.Value.Handle.IsCompleted)
                {
                    _completedColliderBakeKeysScratch.Add(kv.Key);
                }
            }

            for (int i = 0; i < _completedColliderBakeKeysScratch.Count; i++)
            {
                var key = _completedColliderBakeKeysScratch[i];
                if (!_pendingColliderBakes.TryGetValue(key, out PendingColliderBake pending)) continue;
                _pendingColliderBakes.Remove(key);
                pending.Handle.Complete();

                if (pending.BakedMesh != null &&
                    pending.BakedMesh.vertexCount >= 3 &&
                    _chunkColliders.TryGetValue(key, out MeshCollider? mc) && mc != null &&
                    _chunkMeshFilters.TryGetValue(key, out MeshFilter? mf) && mf != null &&
                    mf.sharedMesh == pending.BakedMesh)
                {
                    bool stillNear = Mathf.Abs(key.cx - pCx) <= NearPhysicsColliderRadius &&
                                     Mathf.Abs(key.cz - pCz) <= NearPhysicsColliderRadius;
                    if (stillNear)
                    {
                        mc.sharedMesh = null;
                        mc.sharedMesh = pending.BakedMesh;
                        mc.enabled = true;
                    }
                    else
                    {
                        mc.enabled = false;
                    }
                }
            }
        }

        private void SyncSingleChunkColliderIfNear((int cx, int cz) key, MeshFilter mf, int pCx, int pCz)
        {
            if (NearPhysicsColliderRadius < 0) return;
            if (Mathf.Abs(key.cx - pCx) > NearPhysicsColliderRadius || Mathf.Abs(key.cz - pCz) > NearPhysicsColliderRadius)
                return;
            if (!_chunkColliders.TryGetValue(key, out MeshCollider? mc) || mc == null) return;
            if (mf.sharedMesh == null || mf.sharedMesh.vertexCount < 3)
            {
                CompleteAndRemovePendingColliderBake(key);
                mc.enabled = false;
                return;
            }
            // Faz M1: Ayni karede .Complete() CAĞIRMA! Arka plan Physics.BakeMesh isini kuyruga al;
            // PollCompletedAsyncColliderBakes sonraki karede handle.IsCompleted olunca sharedMesh atamasini yapar.
            ScheduleOrQueueAsyncColliderBake(key, mf.sharedMesh, mc);
        }

        private void UpdateNearPlayerColliderRing(int pCx, int pCz)
        {
            if (NearPhysicsColliderRadius < 0) return;
            if (pCx == _lastColliderRingPlayerCx && pCz == _lastColliderRingPlayerCz) return;

            // Faz M1: Merkez ve komsu chunk collider'larini ayni karede .Complete() ile bloklamadan
            // gercek cok-kare asenkron Physics.BakeMesh kuyruguna al (pisirme biterken analitik guvenlik tabani aktif kalir).
            var centerKey = (pCx, pCz);
            if (_chunkColliders.TryGetValue(centerKey, out MeshCollider? centerMc) && centerMc != null &&
                _chunkMeshFilters.TryGetValue(centerKey, out MeshFilter? centerMf) && centerMf != null &&
                centerMf.sharedMesh != null && centerMf.sharedMesh.vertexCount >= 3)
            {
                if (centerMc.sharedMesh != centerMf.sharedMesh)
                {
                    ScheduleOrQueueAsyncColliderBake(centerKey, centerMf.sharedMesh, centerMc);
                }
                else
                {
                    centerMc.enabled = true;
                }
            }

            int neighborScheduledThisFrame = 0;
            bool anyDeferred = false;
            int scanRad = NearPhysicsColliderRadius + 2;
            for (int dz = -scanRad; dz <= scanRad; dz++)
            {
                for (int dx = -scanRad; dx <= scanRad; dx++)
                {
                    if (dx == 0 && dz == 0) continue;
                    var key = (pCx + dx, pCz + dz);
                    if (!_chunkColliders.TryGetValue(key, out MeshCollider? mc) || mc == null) continue;
                    bool near = Mathf.Abs(dx) <= NearPhysicsColliderRadius && Mathf.Abs(dz) <= NearPhysicsColliderRadius;
                    if (near)
                    {
                        if (_chunkMeshFilters.TryGetValue(key, out MeshFilter? mf) && mf != null &&
                            mf.sharedMesh != null && mf.sharedMesh.vertexCount >= 3)
                        {
                            if (mc.sharedMesh != mf.sharedMesh)
                            {
                                if (_pendingColliderBakes.ContainsKey(key))
                                {
                                    continue;
                                }
                                if (neighborScheduledThisFrame >= 2)
                                {
                                    anyDeferred = true;
                                    continue;
                                }
                                ScheduleOrQueueAsyncColliderBake(key, mf.sharedMesh, mc);
                                neighborScheduledThisFrame++;
                            }
                            else
                            {
                                mc.enabled = true;
                            }
                        }
                    }
                    else if (mc.enabled)
                    {
                        mc.enabled = false;
                    }
                }
            }

            if (!anyDeferred)
            {
                _lastColliderRingPlayerCx = pCx;
                _lastColliderRingPlayerCz = pCz;
            }
        }

        /// <summary>
        /// Faz P1 + P3: Aktif yaricap icindeki chunk'lari gosterir, uzaktaki chunk'lar icin Distant Horizons (ColumnLod64)
        /// kabuklarini devreye sokar ve oyuncu yuzeydeyken uzaktaki chunk'larin derin magara (Sub-Chunk 0..3) katmanlarini ayiklar.
        /// </summary>
        private void UpdateFrustumVisibility()
        {
            Vector3 playerPos = transform.position;
            int pCx = Mathf.FloorToInt(playerPos.x / 16f);
            int pCz = Mathf.FloorToInt(playerPos.z / 16f);

            bool hasFrustum = PlayerCamera != null;
            Vector3 camPos = hasFrustum ? PlayerCamera!.transform.position : playerPos;
            Quaternion camRot = hasFrustum ? PlayerCamera!.transform.rotation : Quaternion.identity;
            int chunkCount = _chunkMeshRenderers.Count;
            int activeRadius = ActiveChunkRadius;
            float nowUnscaled = Time.unscaledTime;
            bool radiusChangedForFrustum = activeRadius != _lastFrustumActiveRadius;
            bool playerCrossedChunkOrRadius = pCx != _lastFrustumPlayerCx ||
                                              pCz != _lastFrustumPlayerCz ||
                                              radiusChangedForFrustum;
            bool cameraOrCountChanged = chunkCount != _lastFrustumChunkCount ||
                                        (camPos - _lastFrustumCamPos).sqrMagnitude >= 0.16f ||
                                        Quaternion.Angle(camRot, _lastFrustumCamRot) >= 1.0f;
            float elapsedSinceScan = nowUnscaled - _lastFrustumScanTime;
            bool highSpeedThrottleSkip = _cachedPlayerHorizSpeedMps > HighSpeedFlightThresholdMps &&
                                         !radiusChangedForFrustum &&
                                         elapsedSinceScan < 0.06f;

            if (!_forceFrustumRefreshNextFrame &&
                (highSpeedThrottleSkip ||
                 (!playerCrossedChunkOrRadius &&
                  (!cameraOrCountChanged || elapsedSinceScan < FrustumThrottleIntervalSeconds))))
            {
                UpdateDistantHorizonShellsVisibility(pCx, pCz);
                return;
            }

            _forceFrustumRefreshNextFrame = false;
            _lastFrustumCamPos = camPos;
            _lastFrustumCamRot = camRot;
            _lastFrustumChunkCount = chunkCount;
            _lastFrustumPlayerCx = pCx;
            _lastFrustumPlayerCz = pCz;
            _lastFrustumActiveRadius = activeRadius;
            _lastFrustumScanTime = nowUnscaled;

            int visCount = 0;
            if (hasFrustum)
            {
                GeometryUtility.CalculateFrustumPlanes(PlayerCamera!, _frustumPlanes);
            }

            Vector2 vcFwd2D = ResolveCameraForward2D();
            ViewConeConfig vcCfg = BuildActiveViewConeConfig();
            bool useViewCone = Stage1GameSettings.EnableViewConeChunkStreaming;

            foreach (var kv in _chunkMeshRenderers)
            {
                MeshRenderer? mr = kv.Value;
                if (mr == null) continue;
                int cx = kv.Key.cx, cz = kv.Key.cz;
                int chebDist = Mathf.Max(Mathf.Abs(cx - pCx), Mathf.Abs(cz - pCz));
                bool inRange = chebDist <= ActiveChunkRadius;
                bool allowMeshForChunk = inRange;

                // Yuklu in-range 3B chunk'lari Unity'nin yerel C++ kamera-basina frustum elemesine birak:
                // Game View arkasindaki chunk'lar zaten 0 draw call elenir; Scene View ve hizli donuslerde
                // uzak ufuk deligi (183 gizli chunk boslugu) ve 1-kare pop-in tamamen ortadan kalkar!
                if (mr.enabled != inRange) mr.enabled = inRange;
                if (inRange)
                {
                    ShadowCastingMode targetShadow = chebDist <= 1 ? ShadowCastingMode.On : ShadowCastingMode.Off;
                    if (mr.shadowCastingMode != targetShadow) mr.shadowCastingMode = targetShadow;
                }

                if (_fluidMeshRenderers.TryGetValue(kv.Key, out MeshRenderer? fmr) && fmr != null)
                {
                    bool hasFluidTris = inRange &&
                                        _fluidMeshFilters.TryGetValue(kv.Key, out MeshFilter? fmf) &&
                                        fmf != null &&
                                        fmf.sharedMesh != null &&
                                        fmf.sharedMesh.vertexCount >= 3;
                    if (fmr.enabled != hasFluidTris) fmr.enabled = hasFluidTris;
                    if (hasFluidTris && fmr.shadowCastingMode != ShadowCastingMode.Off)
                    {
                        fmr.shadowCastingMode = ShadowCastingMode.Off;
                    }
                }

                bool hasBuiltMesh = inRange &&
                                    _chunkMeshFilters.TryGetValue(kv.Key, out MeshFilter? cmf) &&
                                    cmf != null &&
                                    cmf.sharedMesh != null &&
                                    cmf.sharedMesh.vertexCount >= 3;
                if (hasBuiltMesh)
                {
                    visCount++;
                }

                if (allowMeshForChunk && !_inFlightDistantMeshKeys.Contains(kv.Key))
                {
                    ushort targetMask = ComputeVisibleSubChunkMask(cx, cz, pCx, pCz, playerPos);
                    bool hasSubEntry = _chunkSubMeshCache.TryGetValue(kv.Key, out var subEntry) && subEntry != null;
                    bool needsInitialBuild = !hasSubEntry || subEntry!.BuiltSubChunkMask == 0;
                    bool needsMaskChange = false;
                    if (!needsInitialBuild && hasSubEntry && subEntry!.LastAppliedVisibleMask != targetMask)
                    {
                        bool inFrustum = true;
                        if (chebDist > 2 && hasFrustum)
                        {
                            Bounds chunkBounds = new Bounds(
                                new Vector3(cx * 16f + 8f, 96f, cz * 16f + 8f),
                                new Vector3(22f, 136f, 22f));
                            inFrustum = GeometryUtility.TestPlanesAABB(_frustumPlanes, chunkBounds);
                        }
                        needsMaskChange = inFrustum;
                    }
                    if (needsInitialBuild || needsMaskChange)
                    {
                        _dirtyChunks.Add(kv.Key);
                        _dirtyFluidChunks.Add(kv.Key);
                    }
                }
            }

            UpdateDistantHorizonShellsVisibility(pCx, pCz);
            VisibleChunkCount = visCount;
        }

        private void RefreshSingleChunkVisibility((int cx, int cz) key, int pCx, int pCz)
        {
            int chebDist = Mathf.Max(Mathf.Abs(key.cx - pCx), Mathf.Abs(key.cz - pCz));
            bool inRange = chebDist <= ActiveChunkRadius;
            if (_chunkMeshRenderers.TryGetValue(key, out MeshRenderer? mr) && mr != null)
            {
                if (mr.enabled != inRange) mr.enabled = inRange;
                if (inRange)
                {
                    ShadowCastingMode targetShadow = chebDist <= 1 ? ShadowCastingMode.On : ShadowCastingMode.Off;
                    if (mr.shadowCastingMode != targetShadow) mr.shadowCastingMode = targetShadow;
                }
            }
            if (_fluidMeshRenderers.TryGetValue(key, out MeshRenderer? fmr) && fmr != null)
            {
                bool hasFluidTris = inRange &&
                                    _fluidMeshFilters.TryGetValue(key, out MeshFilter? fmf) &&
                                    fmf != null &&
                                    fmf.sharedMesh != null &&
                                    fmf.sharedMesh.vertexCount >= 3;
                if (fmr.enabled != hasFluidTris) fmr.enabled = hasFluidTris;
                if (hasFluidTris && fmr.shadowCastingMode != ShadowCastingMode.Off)
                {
                    fmr.shadowCastingMode = ShadowCastingMode.Off;
                }
            }
            _forceFrustumRefreshNextFrame = true;
        }

        private static ushort ComputeVisibleSubChunkMask(int cx, int cz, int pCx, int pCz, Vector3 playerPos)
        {
            if (!Stage1GameSettings.EnableUndergroundCaveCulling)
            {
                return AllSubChunksMask;
            }

            int chebDist = Mathf.Max(Mathf.Abs(cx - pCx), Mathf.Abs(cz - pCz));
            if (playerPos.y < 86.0f && chebDist <= 4)
            {
                return AllSubChunksMask;
            }
            if (StratocraftFloatingIslandWorldGen.IsChunkNearSurfaceCaveEntrance(cx, cz))
            {
                return NearCaveEntranceSubChunksMask;
            }
            return SurfaceAndUpperCaveSubChunksMask;
        }

        private void EnsureDistantHorizonShellsInitialized()
        {
            if (_distantHorizonSolidGo != null && _distantHorizonFluidGo != null)
            {
                return;
            }

            if (_chunkContainerParent == null)
            {
                GameObject? existingParent = GameObject.Find("01_Faz1_VoxelTerrain_And_DominoWorld");
                if (existingParent != null) _chunkContainerParent = existingParent.transform;
            }

            // Sahnede farkli boyutta (64m/256m) cakisan eski makro shell objeleri varsa temizle
            if (_chunkContainerParent != null)
            {
                var existingRenderers = _chunkContainerParent.GetComponentsInChildren<MeshRenderer>(true);
                for (int i = 0; i < existingRenderers.Length; i++)
                {
                    if (existingRenderers[i] == null) continue;
                    string n = existingRenderers[i].gameObject.name;
                    if (n.StartsWith("DistantHorizonShell_", StringComparison.Ordinal) ||
                        n.StartsWith("DistantHorizonMega_", StringComparison.Ordinal))
                    {
                        Destroy(existingRenderers[i].gameObject);
                    }
                }
            }

            if (_distantHorizonSolidGo == null)
            {
                Transform? parent = _chunkContainerParent;
                Transform? existingSolid = parent != null ? parent.Find("DistantHorizon_ClipmapRing_Solid") : null;
                if (existingSolid != null)
                {
                    _distantHorizonSolidGo = existingSolid.gameObject;
                    _distantHorizonSolidMf = _distantHorizonSolidGo.GetComponent<MeshFilter>();
                    _distantHorizonSolidMr = _distantHorizonSolidGo.GetComponent<MeshRenderer>();
                }
                else
                {
                    _distantHorizonSolidGo = new GameObject("DistantHorizon_ClipmapRing_Solid");
                    if (parent != null) _distantHorizonSolidGo.transform.SetParent(parent, false);
                    _distantHorizonSolidGo.transform.position = Vector3.zero;
                    _distantHorizonSolidMf = _distantHorizonSolidGo.AddComponent<MeshFilter>();
                    _distantHorizonSolidMr = _distantHorizonSolidGo.AddComponent<MeshRenderer>();
                    _distantHorizonSolidMr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
            }

            if (_distantHorizonFluidGo == null)
            {
                Transform? parent = _chunkContainerParent;
                Transform? existingFluid = parent != null ? parent.Find("DistantHorizon_ClipmapRing_Fluid") : null;
                if (existingFluid != null)
                {
                    _distantHorizonFluidGo = existingFluid.gameObject;
                    _distantHorizonFluidMf = _distantHorizonFluidGo.GetComponent<MeshFilter>();
                    _distantHorizonFluidMr = _distantHorizonFluidGo.GetComponent<MeshRenderer>();
                }
                else
                {
                    _distantHorizonFluidGo = new GameObject("DistantHorizon_ClipmapRing_Fluid");
                    if (parent != null) _distantHorizonFluidGo.transform.SetParent(parent, false);
                    _distantHorizonFluidGo.transform.position = Vector3.zero;
                    _distantHorizonFluidMf = _distantHorizonFluidGo.AddComponent<MeshFilter>();
                    _distantHorizonFluidMr = _distantHorizonFluidGo.AddComponent<MeshRenderer>();
                    _distantHorizonFluidMr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
            }

            if (_distantHorizonSolidMr != null && SharedVoxelMaterial != null)
            {
                _distantHorizonSolidMr.sharedMaterial = SharedVoxelMaterial;
            }

            if (_distantHorizonFluidMr != null)
            {
                Material? fluidMat = ResolveFluidSurfaceMaterial();
                if (fluidMat != null) _distantHorizonFluidMr.sharedMaterial = fluidMat;
            }
        }

        private void RebuildDistantHorizonShellsForCurrentCenter(int centerMegaX, int centerMegaZ)
        {
            _ = centerMegaX;
            _ = centerMegaZ;
            _lastHorizonPlayerCx = int.MinValue;
            _lastHorizonPlayerCz = int.MinValue;
        }

        private void PopulateHorizonMeshedChunkBitmask(int centerCx, int centerCz, int maskRadius)
        {
            Array.Clear(_bgHorizonMeshedMask, 0, _bgHorizonMeshedMask.Length);
            if (maskRadius <= 0) return;

            int maskSide = maskRadius * 2 + 1;
            foreach (var kv in _chunkMeshFilters)
            {
                MeshFilter? mf = kv.Value;
                if (mf == null || mf.sharedMesh == null || mf.sharedMesh.vertexCount < 3)
                {
                    continue;
                }
                if (!_chunkMeshRenderers.TryGetValue(kv.Key, out MeshRenderer? mr) ||
                    mr == null || !mr.enabled || !mr.gameObject.activeInHierarchy)
                {
                    continue;
                }

                int dx = kv.Key.cx - centerCx;
                int dz = kv.Key.cz - centerCz;
                if (Mathf.Abs(dx) > maskRadius || Mathf.Abs(dz) > maskRadius) continue;

                int bitIdx = (dz + maskRadius) * maskSide + (dx + maskRadius);
                int word = bitIdx >> 6;
                if ((uint)word < (uint)_bgHorizonMeshedMask.Length)
                {
                    _bgHorizonMeshedMask[word] |= 1UL << (bitIdx & 63);
                }
            }
        }

        private void UpdateDistantHorizonShellsVisibility(int pCx, int pCz)
        {
            EnsureDistantHorizonShellsInitialized();
            if (_distantHorizonSolidMf == null) return;

            int currentRadius = ActiveChunkRadius;
            int outerRadius = Mathf.Clamp(currentRadius + 36, 36, 48); // 36-48 chunks = 576m-768m kesintisiz ufuk
            if (Stage1GameSettings.EnableDistantHorizonLod)
            {
                _organicTreeCanopySystem.SyncDistantHorizonForestRing(
                    transform.position,
                    currentRadius,
                    outerRadius,
                    s_sampleHorizonSurfaceHeightCached);
            }

            if (_pendingHorizonBuildTask != null && _pendingHorizonBuildTask.IsFaulted)
            {
                Exception? horizonEx = _pendingHorizonBuildTask.Exception?.GetBaseException() ?? _pendingHorizonBuildTask.Exception;
                if (Time.unscaledTime >= _nextBgMeshFaultWarnTime)
                {
                    _nextBgMeshFaultWarnTime = Time.unscaledTime + 5.0f;
                    Debug.LogWarning($"[DistantHorizon] Background horizon ring build faulted: {horizonEx}");
                }
                _pendingHorizonBuildTask = null;
                _hasReadyBgHorizonMesh = false;
            }

            // Faz M1/M3: Kati ve sivi ufuk mesh yuklemelerini 2 ayri kareye bol + Burst MeshDataArray ile paketle (<1ms)
            if (_hasPendingHorizonFluidUpload)
            {
                _hasPendingHorizonFluidUpload = false;
                if (_distantHorizonFluidMf != null)
                {
                    if (_distantHorizonFluidTris.Count > 0)
                    {
                        _distantHorizonFluidMf.sharedMesh = FluidSurfaceSkirtMesher.BuildDistantHorizonFluidMeshZeroGc(
                            _distantHorizonFluidTris, "Mesh_DistantHorizon_Fluid", _distantHorizonFluidMf.sharedMesh);
                        if (_distantHorizonFluidGo != null && !_distantHorizonFluidGo.activeSelf) _distantHorizonFluidGo.SetActive(true);
                    }
                    else
                    {
                        if (_distantHorizonFluidGo != null && _distantHorizonFluidGo.activeSelf) _distantHorizonFluidGo.SetActive(false);
                    }
                }
                return;
            }

            // Arka planda uretimi tamamlanan ufuk halkasini Ana Thread'de sifir-GC + Burst ile GPU'ya yukle
            if (_hasReadyBgHorizonMesh && (_pendingHorizonBuildTask == null || _pendingHorizonBuildTask.IsCompleted))
            {
                _hasReadyBgHorizonMesh = false;
                _pendingHorizonBuildTask = null;

                (_distantHorizonSolidTris, _bgHorizonSolidTris) = (_bgHorizonSolidTris, _distantHorizonSolidTris);
                (_distantHorizonFluidTris, _bgHorizonFluidTris) = (_bgHorizonFluidTris, _distantHorizonFluidTris);

                if (Stage1GameSettings.EnableBurstAndAsyncBakeMesh && _distantHorizonSolidTris.Count > 0)
                {
                    var horizonPack = HybridSurfaceNetsAndShapeMesher.SchedulePackChunkMeshDataJob(_distantHorizonSolidTris);
                    _distantHorizonSolidMf.sharedMesh = HybridSurfaceNetsAndShapeMesher.ApplyWritableMeshDataToMesh(
                        ref horizonPack, "Mesh_DistantHorizon_Solid", _distantHorizonSolidMf.sharedMesh);
                }
                else
                {
                    _distantHorizonSolidMf.sharedMesh = HybridSurfaceNetsAndShapeMesher.BuildUnityMeshZeroGc(
                        _distantHorizonSolidTris, "Mesh_DistantHorizon_Solid", _distantHorizonSolidMf.sharedMesh);
                }

                _hasPendingHorizonFluidUpload = true;
                return;
            }

            if (_pendingHorizonBuildTask != null && !_pendingHorizonBuildTask.IsCompleted)
            {
                return;
            }

            float nowUnscaled = Time.unscaledTime;
            bool useViewCone = Stage1GameSettings.EnableViewConeChunkStreaming;
            float camYaw = PlayerCamera != null ? PlayerCamera.transform.eulerAngles.y : _cameraYaw;
            float sinceLastHorizonBuild = nowUnscaled - _lastHorizonBuildTime;
            bool isHighSpeedFlight = _cachedPlayerHorizSpeedMps > HighSpeedFlightThresholdMps;

            int moveThresholdChunks = isHighSpeedFlight ? 6 : 3;
            float moveMinCooldownSec = isHighSpeedFlight ? 1.25f : 0.40f;
            bool movedChunks = sinceLastHorizonBuild >= moveMinCooldownSec &&
                               (Mathf.Abs(pCx - _lastHorizonPlayerCx) >= moveThresholdChunks ||
                                Mathf.Abs(pCz - _lastHorizonPlayerCz) >= moveThresholdChunks);
            bool radiusChanged = currentRadius != _lastHorizonRadius;
            bool needsInitial = _distantHorizonSolidMf.sharedMesh == null;
            bool climateDirty = !isHighSpeedFlight &&
                                _worldHydrologyLedger.VisualClimateRevision != _lastHorizonClimateRevision &&
                                nowUnscaled >= _nextAllowedHorizonClimateRebuildTime;
            bool viewConeMaskDirty = !isHighSpeedFlight && (useViewCone
                ? ((_horizonUnloadDirty && sinceLastHorizonBuild >= 0.35f) ||
                   (_horizonMeshedDeltaCount >= 16 && sinceLastHorizonBuild >= 0.75f) ||
                   (_horizonMeshedDeltaCount > 0 && sinceLastHorizonBuild >= 1.50f) ||
                   (Mathf.Abs(Mathf.DeltaAngle(camYaw, _lastHorizonCamYaw)) >= 30.0f && sinceLastHorizonBuild >= 0.50f))
                : ((_horizonMeshedDeltaCount >= 24 && sinceLastHorizonBuild >= 2.00f) ||
                   (_horizonMeshedDeltaCount > 0 && sinceLastHorizonBuild >= 3.50f)));

            if (!needsInitial && !movedChunks && !radiusChanged && !climateDirty && !viewConeMaskDirty)
            {
                return;
            }

            _lastHorizonPlayerCx = pCx;
            _lastHorizonPlayerCz = pCz;
            _lastHorizonRadius = currentRadius;
            _lastHorizonCamYaw = camYaw;
            _lastHorizonBuildTime = nowUnscaled;
            _horizonMeshedDeltaCount = 0;
            _horizonUnloadDirty = false;
            _lastHorizonClimateRevision = _worldHydrologyLedger.VisualClimateRevision;
            if (climateDirty)
            {
                _nextAllowedHorizonClimateRebuildTime = nowUnscaled + 3.0f;
            }

            int innerRadius = useViewCone ? 3 : Mathf.Max(3, currentRadius - 3);
            int maskRadius = Mathf.Clamp(currentRadius, 4, 20);

            _worldHydrologyLedger.ExportHorizonSnapshot(
                _regionalAtmosphereSystem.OriginWorldX,
                _regionalAtmosphereSystem.OriginWorldZ,
                _bgHorizonClimateSnapshot);
            _sampleBgHorizonClimateTempCached ??= _bgHorizonClimateSnapshot.SampleEncodedClimateTempByte;
            s_sampleIslandTopSurfaceYCached ??= StratocraftFloatingIslandWorldGen.SampleIslandTopSurfaceY;
            s_sampleBiomeColorCached ??= StratocraftFloatingIslandWorldGen.SampleBiomeColor;
            PopulateHorizonMeshedChunkBitmask(pCx, pCz, maskRadius);

            if (needsInitial)
            {
                // Ilk sahne acilisinda aninda ciz (iklim + meshed bitmask ile sifir Z-fighting, sifir arka bosluk!)
                DistantHorizonLodSystem.BuildHorizonClipmapRingMesh(
                    pCx, pCz, innerRadius, outerRadius,
                    _distantHorizonSolidTris, _distantHorizonFluidTris,
                    s_sampleIslandTopSurfaceYCached,
                    s_sampleBiomeColorCached,
                    _bgHorizonCornerScratch,
                    _sampleBgHorizonClimateTempCached,
                    _bgHorizonMeshedMask,
                    maskRadius);

                _distantHorizonSolidMf.sharedMesh = HybridSurfaceNetsAndShapeMesher.BuildUnityMeshZeroGc(
                    _distantHorizonSolidTris, "Mesh_DistantHorizon_Solid", _distantHorizonSolidMf.sharedMesh);
                if (_distantHorizonFluidMf != null && _distantHorizonFluidTris.Count > 0)
                {
                    _distantHorizonFluidMf.sharedMesh = FluidSurfaceSkirtMesher.BuildDistantHorizonFluidMeshZeroGc(
                        _distantHorizonFluidTris, "Mesh_DistantHorizon_Fluid", _distantHorizonFluidMf.sharedMesh);
                    if (_distantHorizonFluidGo != null && !_distantHorizonFluidGo.activeSelf) _distantHorizonFluidGo.SetActive(true);
                }
                return;
            }

            // Yuruyus/donus/iklim gecislerinde gurultu + biyom + iklim hesabini arka plan gorevinde calistir (0 ms Ana Thread takilmasi!)
            _bgHorizonReqCx = pCx;
            _bgHorizonReqCz = pCz;
            _bgHorizonReqInner = innerRadius;
            _bgHorizonReqOuter = outerRadius;
            _bgHorizonReqMaskR = maskRadius;
            _bgHorizonReqClimateSampler = _sampleBgHorizonClimateTempCached;
            _runBackgroundHorizonBuildActionCached ??= RunBackgroundHorizonBuild;
            _pendingHorizonBuildTask = System.Threading.Tasks.Task.Run(_runBackgroundHorizonBuildActionCached);
        }

        private void RunBackgroundHorizonBuild()
        {
            DistantHorizonLodSystem.BuildHorizonClipmapRingMesh(
                _bgHorizonReqCx,
                _bgHorizonReqCz,
                _bgHorizonReqInner,
                _bgHorizonReqOuter,
                _bgHorizonSolidTris,
                _bgHorizonFluidTris,
                s_sampleIslandTopSurfaceYCached,
                s_sampleBiomeColorCached,
                _bgHorizonCornerScratch,
                _bgHorizonReqClimateSampler,
                _bgHorizonMeshedMask,
                _bgHorizonReqMaskR);
            _hasReadyBgHorizonMesh = true;
        }

        private int CompareDirtyChunksZeroGc((int cx, int cz) a, (int cx, int cz) b)
        {
            int chebA = Mathf.Max(Mathf.Abs(a.cx - _sortPlayerCx), Mathf.Abs(a.cz - _sortPlayerCz));
            int chebB = Mathf.Max(Mathf.Abs(b.cx - _sortPlayerCx), Mathf.Abs(b.cz - _sortPlayerCz));
            bool urgentA = chebA <= 1;
            bool urgentB = chebB <= 1;
            if (urgentA != urgentB) return urgentA ? -1 : 1;

            bool nearA = chebA <= 2;
            bool nearB = chebB <= 2;
            if (nearA != nearB) return nearA ? -1 : 1;

            bool unmeshedA = !_chunkSubMeshCache.TryGetValue(a, out var subA) || subA.BuiltSubChunkMask == 0;
            bool unmeshedB = !_chunkSubMeshCache.TryGetValue(b, out var subB) || subB.BuiltSubChunkMask == 0;
            if (unmeshedA != unmeshedB) return unmeshedA ? -1 : 1;

            float dotA = (a.cx - _sortPlayerCx) * _sortCamFwd2D.x + (a.cz - _sortPlayerCz) * _sortCamFwd2D.y;
            float dotB = (b.cx - _sortPlayerCx) * _sortCamFwd2D.x + (b.cz - _sortPlayerCz) * _sortCamFwd2D.y;
            bool frontA = dotA >= -1.5f;
            bool frontB = dotB >= -1.5f;
            if (frontA != frontB) return frontA ? -1 : 1;

            int da = Mathf.Abs(a.cx - _sortPlayerCx) + Mathf.Abs(a.cz - _sortPlayerCz);
            int db = Mathf.Abs(b.cx - _sortPlayerCx) + Mathf.Abs(b.cz - _sortPlayerCz);
            if (da != db) return da.CompareTo(db);
            return dotB.CompareTo(dotA);
        }

        private int CompareDirtyFluidChunksByCamDistSqZeroGc((int cx, int cz) a, (int cx, int cz) b)
        {
            float ax = (a.cx * 16f + 8f) - _fluidSortCamPos.x;
            float az = (a.cz * 16f + 8f) - _fluidSortCamPos.z;
            float bx = (b.cx * 16f + 8f) - _fluidSortCamPos.x;
            float bz = (b.cz * 16f + 8f) - _fluidSortCamPos.z;
            float distSqA = (ax * ax) + (az * az);
            float distSqB = (bx * bx) + (bz * bz);
            return distSqA.CompareTo(distSqB);
        }

        private void ApplyRichFluidMeshToChunkZeroGc(
            MeshFilter fmf,
            (int cx, int cz) key,
            List<FluidRichTriangle> richTris)
        {
            if (_fluidMeshRenderers.TryGetValue(key, out MeshRenderer? fmrCheck) && fmrCheck != null)
            {
                if (fmrCheck.sharedMaterial == null || fmrCheck.sharedMaterial == SharedVoxelMaterial)
                {
                    Material? fluidMat = ResolveFluidSurfaceMaterial();
                    if (fluidMat != null) fmrCheck.sharedMaterial = fluidMat;
                }
            }

            if (richTris.Count == 0)
            {
                if (fmf.sharedMesh != null && fmf.sharedMesh.name.StartsWith("DynamicFluidSurface_", StringComparison.Ordinal))
                {
                    fmf.sharedMesh.Clear(keepVertexLayout: true);
                }
                else
                {
                    fmf.sharedMesh = null;
                }
                if (_fluidMeshRenderers.TryGetValue(key, out MeshRenderer? fmrEmpty) && fmrEmpty != null)
                {
                    fmrEmpty.enabled = false;
                }
                return;
            }

            Mesh? targetMesh = fmf.sharedMesh != null &&
                               fmf.sharedMesh.name.StartsWith("DynamicFluidSurface_", StringComparison.Ordinal)
                ? fmf.sharedMesh
                : null;
            if (targetMesh == null)
            {
                targetMesh = new Mesh
                {
                    name = $"DynamicFluidSurface_{key.cx}_{key.cz}",
                    indexFormat = IndexFormat.UInt32
                };
                targetMesh.MarkDynamic();
                fmf.sharedMesh = targetMesh;
            }

            FluidSurfaceSkirtMesher.BuildFluidUnityMeshZeroGc(richTris, targetMesh);
            if (_fluidMeshRenderers.TryGetValue(key, out MeshRenderer? fmr) && fmr != null)
            {
                fmr.enabled = true;
            }
        }

        private void StepBackgroundDistantMeshIntegration()
        {
            if (_pendingDistantMeshTask == null || !_pendingDistantMeshTask.IsCompleted)
            {
                return;
            }

            if (_pendingDistantMeshTask.IsFaulted)
            {
                Exception? faultEx = _pendingDistantMeshTask.Exception?.GetBaseException() ?? _pendingDistantMeshTask.Exception;
                if (Time.unscaledTime >= _nextBgMeshFaultWarnTime)
                {
                    _nextBgMeshFaultWarnTime = Time.unscaledTime + 5.0f;
                    Debug.LogWarning($"[WorldMesh] Background distant mesh batch faulted (batch={_bgDistantMeshBatchCount}): {faultEx}");
                }
                FlushPendingBackgroundDistantMeshBatch();
                return;
            }

            int pCx = Mathf.FloorToInt(transform.position.x / 16f);
            int pCz = Mathf.FloorToInt(transform.position.z / 16f);
            int integrated = 0;
            while (_bgDistantMeshIntegrateCursor < _bgDistantMeshBatchCount &&
                   integrated < MaxBgDistantMeshIntegratePerFrame)
            {
                if (integrated >= 1 &&
                    _meshRebuildStopwatch.Elapsed.TotalMilliseconds >= MaxMeshingBudgetMsPerFrame)
                {
                    break;
                }

                int idx = _bgDistantMeshIntegrateCursor++;
                var key = _bgDistantMeshKeys[idx];
                ushort visibleMask = _bgDistantMeshVisibleMasks[idx];
                _inFlightDistantMeshKeys.Remove(key);

                if (!_worldChunks.ContainsKey(key) ||
                    !_chunkMeshFilters.TryGetValue(key, out MeshFilter? mf) ||
                    mf == null)
                {
                    continue;
                }

                if (!_chunkSubMeshCache.TryGetValue(key, out ChunkSubMeshEntry? entry) || entry == null)
                {
                    entry = PopSubMeshEntry();
                    _chunkSubMeshCache[key] = entry;
                }

                bool editedWhileInFlight = _dirtyChunks.Contains(key);
                if (!editedWhileInFlight || entry.BuiltSubChunkMask == 0 || entry.IsSubChunkCacheTrimmed)
                {
                    CompleteAndRemovePendingColliderBake(key);
                    int distCheb = Mathf.Max(Mathf.Abs(key.cx - pCx), Mathf.Abs(key.cz - pCz));
                    Mesh? existingDynamicMesh = mf.sharedMesh != null &&
                                                mf.sharedMesh.name.StartsWith("DynamicSeamlessChunk_", StringComparison.Ordinal)
                        ? mf.sharedMesh
                        : null;

                    if (distCheb >= 4)
                    {
                        List<FacetedVoxelTriangle> bgSolidTris = _bgDistantMeshSolidTris[idx];
                        string chunkMeshName = $"DynamicSeamlessChunk_{key.cx}_{key.cz}";
                        if (Stage1GameSettings.EnableBurstAndAsyncBakeMesh && bgSolidTris.Count > 0)
                        {
                            var pendingPack = HybridSurfaceNetsAndShapeMesher.SchedulePackChunkMeshDataJob(bgSolidTris);
                            mf.sharedMesh = HybridSurfaceNetsAndShapeMesher.ApplyWritableMeshDataToMesh(
                                ref pendingPack,
                                chunkMeshName,
                                existingDynamicMesh);
                        }
                        else
                        {
                            mf.sharedMesh = HybridSurfaceNetsAndShapeMesher.BuildUnityMeshZeroGc(
                                bgSolidTris,
                                chunkMeshName,
                                existingDynamicMesh);
                        }
                        entry.TrimSubChunkCache();
                        entry.BuiltSubChunkMask = visibleMask;
                        entry.LastAppliedVisibleMask = visibleMask;
                        entry.IsConsolidatedFullPass = false;
                        if (!editedWhileInFlight)
                        {
                            entry.DirtySubChunkMask = 0;
                        }
                    }
                    else
                    {
                        DistributeConsolidatedTrianglesIntoSubChunks(_bgDistantMeshSolidTris[idx], entry.SubChunkTriangles);
                        entry.BuiltSubChunkMask = visibleMask;
                        entry.LastAppliedVisibleMask = visibleMask;
                        entry.IsConsolidatedFullPass = false;
                        entry.IsSubChunkCacheTrimmed = false;
                        if (!editedWhileInFlight)
                        {
                            entry.DirtySubChunkMask = 0;
                        }

                        mf.sharedMesh = HybridSurfaceNetsAndShapeMesher.BuildUnityMeshFromSubChunksZeroGc(
                            entry.SubChunkTriangles,
                            visibleMask,
                            $"DynamicSeamlessChunk_{key.cx}_{key.cz}",
                            existingDynamicMesh,
                            out _,
                            out int culledSubCount);
                        CulledUndergroundSubChunkCount = culledSubCount;
                    }

                    if ((!_fluidMeshFilters.TryGetValue(key, out MeshFilter? fmf) || fmf == null) &&
                        _chunkMeshFilters.TryGetValue(key, out MeshFilter? parentChunkMf) && parentChunkMf != null)
                    {
                        fmf = EnsureChunkFluidSurfaceChild(parentChunkMf.gameObject, key.cx, key.cz, _sharedFluidMaterial);
                        _fluidMeshFilters[key] = fmf;
                        if (fmf.TryGetComponent<MeshRenderer>(out var boundFmr)) _fluidMeshRenderers[key] = boundFmr;
                    }

                    if (fmf != null)
                    {
                        ApplyRichFluidMeshToChunkZeroGc(fmf, key, _bgDistantMeshFluidRichTris[idx]);
                    }

                    SyncSingleChunkColliderIfNear(key, mf, pCx, pCz);
                    if (HasAll8NeighborVoxels(key.cx, key.cz))
                    {
                        _meshedWithAll8Neighbors.Add(key);
                    }
                    _horizonMeshedDeltaCount++;
                    integrated++;
                    RefreshSingleChunkVisibility(key, pCx, pCz);
                }
            }

            if (_bgDistantMeshIntegrateCursor >= _bgDistantMeshBatchCount)
            {
                _pendingDistantMeshTask = null;
                _bgDistantMeshSolidMap.Clear();
                _bgDistantMeshFluidMap.Clear();
                _bgDistantMeshMicroMap.Clear();
                _bgDistantFluidSnapshotUsedCount = 0;
                _bgDistantMeshSoilMap.Clear();
                _bgDistantMeshSalinityMap.Clear();
                _bgDistantMeshSnowMap.Clear();
                _bgDistantMeshSkyMap.Clear();
                _bgDistantMeshBatchCount = 0;
                _bgDistantMeshIntegrateCursor = 0;
            }
        }

        private void RunBgDistantMeshItem(int idx)
        {
            var key = _bgDistantMeshKeys[idx];
            ushort visibleMask = _bgDistantMeshVisibleMasks[idx];
            int consolidatedMinY = visibleMask == SurfaceAndUpperCaveSubChunksMask
                ? 64
                : (visibleMask == NearCaveEntranceSubChunksMask ? 48 : 0);

            if (_bgDistantMeshFluidMap.TryGetValue(key, out ushort[]? centerFluidSnap) && centerFluidSnap != null)
            {
                FluidSurfaceSkirtMesher.GenerateChunkFluidRichSurfaceMesh(
                    key.cx, key.cz, MaxEditableVoxelY,
                    _bgDistantMeshSolidMap, _bgDistantMeshFluidMap,
                    _bgDistantMeshFluidRichTris[idx],
                    minY: consolidatedMinY,
                    kinematicsChunks: null,
                    salinityChunkBitsMap: _bgDistantMeshSalinityMap);
            }

            HybridSurfaceNetsAndShapeMesher.GenerateSeamlessHybridChunkMesh(
                key.cx, key.cz, MaxEditableVoxelY,
                _bgDistantMeshSolidMap, _bgDistantMeshSolidTris[idx],
                worldMicroPools: _bgDistantMeshMicroMap,
                minY: consolidatedMinY,
                soilMoistureChunks: _bgDistantMeshSoilMap,
                snowSweChunks256: _bgDistantMeshSnowMap,
                skyOcclusionMaps: _bgDistantMeshSkyMap,
                distantExteriorOnly: _bgDistantMeshDistantExteriorOnly[idx]);
        }

        private void RunBgDistantMeshBatch()
        {
            int capturedCount = _bgDistantMeshCapturedCount;
            if (capturedCount == 1)
            {
                RunBgDistantMeshItem(0);
            }
            else if (capturedCount > 1)
            {
                _runBgDistantMeshItemCached ??= RunBgDistantMeshItem;
                System.Threading.Tasks.Parallel.For(0, capturedCount, GetHalfCoreParallelOptions(), _runBgDistantMeshItemCached);
            }
        }

        private void StartBackgroundDistantMeshBatch(int count)
        {
            if (count <= 0) return;

            _bgDistantMeshSolidMap.Clear();
            _bgDistantMeshFluidMap.Clear();
            _bgDistantMeshMicroMap.Clear();
            _bgDistantFluidSnapshotUsedCount = 0;
            _bgDistantMeshSoilMap.Clear();
            _bgDistantMeshSalinityMap.Clear();
            _bgDistantMeshSnowMap.Clear();
            _bgDistantMeshSkyMap.Clear();
            var soilMap = _soilMoistureSystem.SoilMoistureChunks;
            var salinityMap = _salinityBitset.ChunkBitsMap;
            var snowMap = _snowSystem.SnowSweChunks256;

            for (int i = 0; i < count; i++)
            {
                _bgDistantMeshSolidTris[i] ??= new List<FacetedVoxelTriangle>(4096);
                _bgDistantMeshFluidRichTris[i] ??= new List<FluidRichTriangle>(512);
                _bgDistantMeshSolidTris[i].Clear();
                _bgDistantMeshFluidRichTris[i].Clear();

                var key = _bgDistantMeshKeys[i];
                for (int ndz = -1; ndz <= 1; ndz++)
                {
                    for (int ndx = -1; ndx <= 1; ndx++)
                    {
                        var nKey = (key.cx + ndx, key.cz + ndz);
                        if (!_bgDistantMeshSolidMap.ContainsKey(nKey) &&
                            _worldChunks.TryGetValue(nKey, out uint[]? sArr) && sArr != null)
                        {
                            _bgDistantMeshSolidMap[nKey] = sArr;
                        }
                        if (!_bgDistantMeshMicroMap.ContainsKey(nKey) &&
                            _worldMicroPools.TryGetValue(nKey, out MicroVoxelPool4096?[]? mpArr) && mpArr != null)
                        {
                            _bgDistantMeshMicroMap[nKey] = mpArr;
                        }
                        if (!_bgDistantMeshFluidMap.ContainsKey(nKey) &&
                            _fluidChunks.TryGetValue(nKey, out ushort[]? fArr) && fArr != null)
                        {
                            // Faz M3: Kuru chunk'lar (TotalWetCellCount == 0) icin 128 KB Buffer.BlockCopy tamamen atlanir (null snapshot)!
                            int fluidSliceLimit = Mathf.Min(16 * MaxEditableVoxelY * 16, fArr.Length);
                            ChunkFluidActivityMask fluidMask = _fluidSystem.GetOrBuildActivityMask(
                                nKey.Item1, nKey.Item2, fArr.AsSpan(0, fluidSliceLimit), MaxEditableVoxelY);
                            if (fluidMask.TotalWetCellCount == 0)
                            {
                                _bgDistantMeshFluidMap[nKey] = null!;
                            }
                            else
                            {
                                // Faz 4B.4-E: Canli _fluidChunks referansi yerine 0-GC havuzlu snapshot kopyasi ver (0 veri yarisi!)
                                ushort[] snap;
                                if (_bgDistantFluidSnapshotUsedCount < _bgDistantFluidSnapshotPool.Count)
                                {
                                    snap = _bgDistantFluidSnapshotPool[_bgDistantFluidSnapshotUsedCount];
                                    if (snap.Length != fArr.Length)
                                    {
                                        snap = new ushort[fArr.Length];
                                        _bgDistantFluidSnapshotPool[_bgDistantFluidSnapshotUsedCount] = snap;
                                    }
                                }
                                else
                                {
                                    snap = new ushort[fArr.Length];
                                    _bgDistantFluidSnapshotPool.Add(snap);
                                }
                                _bgDistantFluidSnapshotUsedCount++;
                                Buffer.BlockCopy(fArr, 0, snap, 0, fArr.Length * sizeof(ushort));
                                _bgDistantMeshFluidMap[nKey] = snap;
                            }
                        }
                        if (soilMap != null && soilMap.Count > 0 &&
                            !_bgDistantMeshSoilMap.ContainsKey(nKey) &&
                            soilMap.TryGetValue(nKey, out byte[]? mArr) && mArr != null)
                        {
                            _bgDistantMeshSoilMap[nKey] = mArr;
                        }
                        if (salinityMap != null && salinityMap.Count > 0 &&
                            !_bgDistantMeshSalinityMap.ContainsKey(nKey) &&
                            salinityMap.TryGetValue(nKey, out ulong[]? salArr) && salArr != null)
                        {
                            _bgDistantMeshSalinityMap[nKey] = salArr;
                        }
                        if (snowMap != null && snowMap.Count > 0 &&
                            !_bgDistantMeshSnowMap.ContainsKey(nKey) &&
                            snowMap.TryGetValue(nKey, out byte[]? snArr) && snArr != null)
                        {
                            _bgDistantMeshSnowMap[nKey] = snArr;
                        }
                        if (_skyOcclusionMaps.Count > 0 &&
                            !_bgDistantMeshSkyMap.ContainsKey(nKey) &&
                            _skyOcclusionMaps.TryGetValue(nKey, out ChunkSkyOcclusionMap256? skyOcc) && skyOcc != null)
                        {
                            _bgDistantMeshSkyMap[nKey] = skyOcc;
                        }
                    }
                }
            }

            _bgDistantMeshBatchCount = count;
            _bgDistantMeshIntegrateCursor = 0;
            _bgDistantMeshCapturedCount = count;
            _runBgDistantMeshBatchCached ??= RunBgDistantMeshBatch;
            _pendingDistantMeshTask = System.Threading.Tasks.Task.Run(_runBgDistantMeshBatchCached);
        }

        private void RunParallelSolidMeshItem(int idx)
        {
            var key = _parallelMeshKeys[idx];
            var entry = _parallelMeshEntries[idx];
            ushort visibleMask = _parallelMeshVisibleMasks[idx];
            int dist = _parallelMeshChebDists[idx];
            var fList = _parallelFluidRichTrisScratch[idx];
            fList.Clear();

            int consolidatedMinY = visibleMask == SurfaceAndUpperCaveSubChunksMask
                ? 64
                : (visibleMask == NearCaveEntranceSubChunksMask ? 48 : 0);
            FluidSurfaceSkirtMesher.GenerateChunkFluidRichSurfaceMesh(
                key.cx, key.cz, MaxEditableVoxelY,
                _worldChunks, _fluidChunks, fList,
                minY: consolidatedMinY,
                kinematicsChunks: _fluidKinematicsViewMap,
                salinityChunkBitsMap: _salinityBitset.ChunkBitsMap);

            if (dist >= 4)
            {
                var sList = _parallelSolidTrisScratch[idx];
                sList.Clear();
                HybridSurfaceNetsAndShapeMesher.GenerateSeamlessHybridChunkMesh(
                    key.cx, key.cz, MaxEditableVoxelY, _worldChunks, sList,
                    worldMicroPools: _worldMicroPools,
                    minY: consolidatedMinY,
                    soilMoistureChunks: _soilMoistureSystem.SoilMoistureChunks,
                    snowSweChunks256: _snowSystem.SnowSweChunks256,
                    skyOcclusionMaps: _skyOcclusionMaps,
                    distantExteriorOnly: true);
            }
            else if (dist == 3)
            {
                var sList = _parallelSolidTrisScratch[idx];
                sList.Clear();
                HybridSurfaceNetsAndShapeMesher.GenerateSeamlessHybridChunkMesh(
                    key.cx, key.cz, MaxEditableVoxelY, _worldChunks, sList,
                    worldMicroPools: _worldMicroPools,
                    minY: consolidatedMinY,
                    soilMoistureChunks: _soilMoistureSystem.SoilMoistureChunks,
                    snowSweChunks256: _snowSystem.SnowSweChunks256,
                    skyOcclusionMaps: _skyOcclusionMaps);
                DistributeConsolidatedTrianglesIntoSubChunks(sList, entry.SubChunkTriangles);
                entry.BuiltSubChunkMask = visibleMask;
                entry.DirtySubChunkMask = 0;
                entry.LastAppliedVisibleMask = visibleMask;
                entry.IsConsolidatedFullPass = false;
                entry.IsSubChunkCacheTrimmed = false;
            }
            else
            {
                for (int s = 0; s < SubChunkCountY; s++)
                {
                    if ((visibleMask & (1 << s)) == 0)
                    {
                        List<FacetedVoxelTriangle>? unusedList = entry.SubChunkTriangles[s];
                        unusedList?.Clear();
                        continue;
                    }
                    List<FacetedVoxelTriangle> subList = entry.EnsureSubChunkList(s);
                    subList.Clear();
                    HybridSurfaceNetsAndShapeMesher.GenerateSeamlessHybridChunkMesh(
                        key.cx, key.cz, (s + 1) * 16, _worldChunks, subList,
                        worldMicroPools: _worldMicroPools,
                        minY: s * 16,
                        soilMoistureChunks: _soilMoistureSystem.SoilMoistureChunks,
                        snowSweChunks256: _snowSystem.SnowSweChunks256,
                        skyOcclusionMaps: _skyOcclusionMaps);
                }
                entry.BuiltSubChunkMask = visibleMask;
                entry.DirtySubChunkMask = 0;
                entry.LastAppliedVisibleMask = visibleMask;
                entry.IsConsolidatedFullPass = false;
                entry.IsSubChunkCacheTrimmed = false;
            }
        }

        private void RunParallelFluidOnlyItem(int bIdx)
        {
            var bk = _parallelFluidOnlyKeys[bIdx];
            FluidSurfaceSkirtMesher.GenerateChunkFluidRichSurfaceMesh(
                bk.cx, bk.cz, MaxEditableVoxelY,
                _worldChunks, _fluidChunks, _parallelFluidOnlyTris[bIdx],
                minY: _parallelFluidMinY,
                kinematicsChunks: _fluidKinematicsViewMap,
                salinityChunkBitsMap: _salinityBitset.ChunkBitsMap);
        }

        private void RebuildAllDirtyChunks(bool forceImmediateAll = false)
        {
            _meshRebuildStopwatch.Restart();
            if (!forceImmediateAll)
            {
                StepBackgroundDistantMeshIntegration();
            }

            if (_dirtyChunks.Count == 0 && _dirtyFluidChunks.Count == 0)
            {
                LastChunkRebuildMilliseconds = (float)_meshRebuildStopwatch.Elapsed.TotalMilliseconds;
                return;
            }

            Vector3 playerPos = transform.position;
            int pCx = Mathf.FloorToInt(playerPos.x / 16f);
            int pCz = Mathf.FloorToInt(playerPos.z / 16f);
            Vector2 camFwd2D = Vector2.up;
            if (PlayerCamera != null)
            {
                Vector3 f = PlayerCamera.transform.forward;
                Vector2 f2 = new Vector2(f.x, f.z);
                if (f2.sqrMagnitude > 0.001f) camFwd2D = f2.normalized;
            }

            bool anyNearRebuilt = false;

            if (_dirtyChunks.Count > 0)
            {
                _sortedDirtyChunks.Clear();
                foreach (var k in _dirtyChunks) _sortedDirtyChunks.Add(k);
                if (_sortedDirtyChunks.Count > 1)
                {
                    _sortPlayerCx = pCx;
                    _sortPlayerCz = pCz;
                    _sortCamFwd2D = camFwd2D;
                    _dirtyChunkSortComparison ??= CompareDirtyChunksZeroGc;
                    _sortedDirtyChunks.Sort(_dirtyChunkSortComparison);
                }

                bool hasUrgentNearDirty = false;
                for (int u = 0; u < _sortedDirtyChunks.Count; u++)
                {
                    var uk = _sortedDirtyChunks[u];
                    int uCheb = Mathf.Max(Mathf.Abs(uk.cx - pCx), Mathf.Abs(uk.cz - pCz));
                    if (uCheb > 1) break;
                    if (_chunkMeshFilters.TryGetValue(uk, out MeshFilter? umf) && umf != null)
                    {
                        hasUrgentNearDirty = true;
                        break;
                    }
                }

                int maxParallelThisFrame = (_initialStreamCompleted && !forceImmediateAll)
                    ? MaxRuntimeParallelMeshPerFrame
                    : MaxParallelMeshBatch;
                if (!forceImmediateAll && !hasUrgentNearDirty && _meshRebuildStopwatch.Elapsed.TotalMilliseconds >= MaxMeshingBudgetMsPerFrame)
                {
                    maxParallelThisFrame = 0;
                }
                int parallelBatchCount = 0;
                int bgDistantBatchCount = 0;
                bool canLaunchBgDistantThisFrame = _initialStreamCompleted &&
                                                   !forceImmediateAll &&
                                                   _pendingDistantMeshTask == null;
                int partialProcessed = 0;

                for (int i = 0; i < _sortedDirtyChunks.Count; i++)
                {
                    var key = _sortedDirtyChunks[i];
                    int chebDist = Mathf.Max(Mathf.Abs(key.cx - pCx), Mathf.Abs(key.cz - pCz));

                    if (!forceImmediateAll && chebDist > ActiveChunkRadius)
                    {
                        _dirtyChunks.Remove(key);
                        _dirtyFluidChunks.Remove(key);
                        continue;
                    }

                    if (!_chunkMeshFilters.TryGetValue(key, out MeshFilter? mf) || mf == null)
                    {
                        _dirtyChunks.Remove(key);
                        _dirtyFluidChunks.Remove(key);
                        continue;
                    }

                    if (!_chunkSubMeshCache.TryGetValue(key, out ChunkSubMeshEntry? entry) || entry == null)
                    {
                        entry = PopSubMeshEntry();
                        _chunkSubMeshCache[key] = entry;
                    }

                    ushort visibleMask = ComputeVisibleSubChunkMask(key.cx, key.cz, pCx, pCz, playerPos);
                    bool isFullPass = Stage1GameSettings.EnableSubChunkPartialMeshing &&
                                      (entry.IsSubChunkCacheTrimmed ||
                                       entry.BuiltSubChunkMask == 0 ||
                                       (entry.BuiltSubChunkMask & visibleMask) != visibleMask ||
                                       entry.DirtySubChunkMask == AllSubChunksMask ||
                                       (entry.DirtySubChunkMask == 0 && entry.LastAppliedVisibleMask == visibleMask));

                    if (!forceImmediateAll && _initialStreamCompleted)
                    {
                        // Faz M1/M3: Yalnizca dist >= 2 kirli voksel chunklari arka plan meshing kuyruguna gider;
                        // chebDist <= 1 (oyuncunun altindaki 3x3 destek halkasi) yuksek hizli ucusta bile daima Ana Thread'de aninda mesh'lenir!
                        bool routeToBgMesh = chebDist >= 2;
                        if (routeToBgMesh)
                        {
                            if (canLaunchBgDistantThisFrame && bgDistantBatchCount < MaxBgDistantMeshBatch)
                            {
                                _dirtyChunks.Remove(key);
                                _dirtyFluidChunks.Remove(key);
                                _inFlightDistantMeshKeys.Add(key);
                                _bgDistantMeshKeys[bgDistantBatchCount] = key;
                                _bgDistantMeshVisibleMasks[bgDistantBatchCount] = visibleMask;
                                _bgDistantMeshDistantExteriorOnly[bgDistantBatchCount] = chebDist >= 3;
                                bgDistantBatchCount++;
                            }
                            continue;
                        }
                    }

                    if (isFullPass && !forceImmediateAll)
                    {
                        if (parallelBatchCount < maxParallelThisFrame &&
                            partialProcessed == 0 &&
                            (chebDist <= 1 || (!_initialStreamCompleted && entry.BuiltSubChunkMask == 0)))
                        {
                            _dirtyChunks.Remove(key);
                            _dirtyFluidChunks.Remove(key);
                            _parallelMeshKeys[parallelBatchCount] = key;
                            _parallelMeshEntries[parallelBatchCount] = entry;
                            _parallelMeshVisibleMasks[parallelBatchCount] = visibleMask;
                            _parallelMeshChebDists[parallelBatchCount] = chebDist;
                            parallelBatchCount++;
                            if (chebDist <= 1) anyNearRebuilt = true;
                        }
                        continue;
                    }

                    if (!forceImmediateAll &&
                        (partialProcessed >= 1 || parallelBatchCount >= 1 ||
                         (chebDist > 1 && _meshRebuildStopwatch.Elapsed.TotalMilliseconds >= MaxMeshingBudgetMsPerFrame)))
                    {
                        continue;
                    }

                    _dirtyChunks.Remove(key);
                    CompleteAndRemovePendingColliderBake(key);
                    Mesh updated = RebuildSingleChunkWithSubMeshCache(key, mf, pCx, pCz, playerPos, out _);
                    mf.sharedMesh = updated;
                    SyncSingleChunkColliderIfNear(key, mf, pCx, pCz);
                    RefreshSingleChunkVisibility(key, pCx, pCz);
                    if (HasAll8NeighborVoxels(key.cx, key.cz)) _meshedWithAll8Neighbors.Add(key);
                    if (chebDist <= 1) anyNearRebuilt = true;
                    partialProcessed++;
                    if (!forceImmediateAll && (partialProcessed >= 1 || _meshRebuildStopwatch.Elapsed.TotalMilliseconds >= MaxMeshingBudgetMsPerFrame))
                    {
                        continue;
                    }
                }

                if (bgDistantBatchCount > 0)
                {
                    StartBackgroundDistantMeshBatch(bgDistantBatchCount);
                }

                if (parallelBatchCount > 0)
                {
                    for (int idx = 0; idx < parallelBatchCount; idx++)
                    {
                        _parallelSolidTrisScratch[idx] ??= new List<FacetedVoxelTriangle>(4096);
                        _parallelFluidRichTrisScratch[idx] ??= new List<FluidRichTriangle>(512);
                    }

                    // Tum yeni / tam-gecis chunk meshlerini dogrudan 16m alt-chunk dilimleri halinde yari-cekirdek limiti ile PARALEL uret!
                    if (parallelBatchCount == 1)
                    {
                        RunParallelSolidMeshItem(0);
                    }
                    else
                    {
                        _runParallelSolidMeshItemCached ??= RunParallelSolidMeshItem;
                        System.Threading.Tasks.Parallel.For(0, parallelBatchCount, GetHalfCoreParallelOptions(), _runParallelSolidMeshItemCached);
                    }

                    for (int idx = 0; idx < parallelBatchCount; idx++)
                    {
                        var key = _parallelMeshKeys[idx];
                        var entry = _parallelMeshEntries[idx];
                        ushort visibleMask = _parallelMeshVisibleMasks[idx];
                        if (_chunkMeshFilters.TryGetValue(key, out MeshFilter? mf) && mf != null)
                        {
                            CompleteAndRemovePendingColliderBake(key);
                            Mesh? existingDynamicMesh = mf.sharedMesh != null &&
                                                        mf.sharedMesh.name.StartsWith("DynamicSeamlessChunk_", StringComparison.Ordinal)
                                ? mf.sharedMesh
                                : null;
                            if (_parallelMeshChebDists[idx] >= 4)
                            {
                                List<FacetedVoxelTriangle> parSolidTris = _parallelSolidTrisScratch[idx];
                                string chunkMeshName = $"DynamicSeamlessChunk_{key.cx}_{key.cz}";
                                if (Stage1GameSettings.EnableBurstAndAsyncBakeMesh && parSolidTris.Count > 0)
                                {
                                    var pendingPack = HybridSurfaceNetsAndShapeMesher.SchedulePackChunkMeshDataJob(parSolidTris);
                                    mf.sharedMesh = HybridSurfaceNetsAndShapeMesher.ApplyWritableMeshDataToMesh(
                                        ref pendingPack,
                                        chunkMeshName,
                                        existingDynamicMesh);
                                }
                                else
                                {
                                    mf.sharedMesh = HybridSurfaceNetsAndShapeMesher.BuildUnityMeshZeroGc(
                                        parSolidTris,
                                        chunkMeshName,
                                        existingDynamicMesh);
                                }
                                entry.TrimSubChunkCache();
                                entry.BuiltSubChunkMask = visibleMask;
                                entry.DirtySubChunkMask = 0;
                                entry.LastAppliedVisibleMask = visibleMask;
                                entry.IsConsolidatedFullPass = false;
                            }
                            else
                            {
                                mf.sharedMesh = HybridSurfaceNetsAndShapeMesher.BuildUnityMeshFromSubChunksZeroGc(
                                    entry.SubChunkTriangles,
                                    visibleMask,
                                    $"DynamicSeamlessChunk_{key.cx}_{key.cz}",
                                    existingDynamicMesh,
                                    out _,
                                    out int culledSubCount);
                                CulledUndergroundSubChunkCount = culledSubCount;
                            }
                            SyncSingleChunkColliderIfNear(key, mf, pCx, pCz);
                        }

                        if ((!_fluidMeshFilters.TryGetValue(key, out MeshFilter? fmf) || fmf == null) &&
                            _chunkMeshFilters.TryGetValue(key, out MeshFilter? parentChunkMf) && parentChunkMf != null)
                        {
                            fmf = EnsureChunkFluidSurfaceChild(parentChunkMf.gameObject, key.cx, key.cz, _sharedFluidMaterial);
                            _fluidMeshFilters[key] = fmf;
                            if (fmf.TryGetComponent<MeshRenderer>(out var boundFmr)) _fluidMeshRenderers[key] = boundFmr;
                        }

                        if (fmf != null)
                        {
                            ApplyRichFluidMeshToChunkZeroGc(fmf, key, _parallelFluidRichTrisScratch[idx]);
                        }

                        RefreshSingleChunkVisibility(key, pCx, pCz);
                        if (HasAll8NeighborVoxels(key.cx, key.cz))
                        {
                            _meshedWithAll8Neighbors.Add(key);
                        }
                        _horizonMeshedDeltaCount++;
                    }
                }
            }

            if (_dirtyFluidChunks.Count > 0)
            {
                _sortedDirtyChunks.Clear();
                foreach (var k in _dirtyFluidChunks) _sortedDirtyChunks.Add(k);
                if (_sortedDirtyChunks.Count > 1)
                {
                    _fluidSortCamPos = PlayerCamera != null ? PlayerCamera.transform.position : playerPos;
                    _dirtyFluidDistanceSortComparison ??= CompareDirtyFluidChunksByCamDistSqZeroGc;
                    _sortedDirtyChunks.Sort(_dirtyFluidDistanceSortComparison);
                }

                int fluidMinY = (Stage1GameSettings.EnableUndergroundCaveCulling && playerPos.y >= 70.0f) ? 64 : 0;

                if (forceImmediateAll)
                {
                    for (int i = 0; i < _sortedDirtyChunks.Count; i++)
                    {
                        var key = _sortedDirtyChunks[i];
                        _dirtyFluidChunks.Remove(key);
                        if ((!_fluidMeshFilters.TryGetValue(key, out MeshFilter? fmf) || fmf == null) &&
                            _chunkMeshFilters.TryGetValue(key, out MeshFilter? parentChunkMf) && parentChunkMf != null)
                        {
                            fmf = EnsureChunkFluidSurfaceChild(parentChunkMf.gameObject, key.cx, key.cz, _sharedFluidMaterial);
                            _fluidMeshFilters[key] = fmf;
                            if (fmf.TryGetComponent<MeshRenderer>(out var boundFmr)) _fluidMeshRenderers[key] = boundFmr;
                        }
                        if (fmf == null) continue;
                        _reusableFluidRichTris.Clear();
                        FluidSurfaceSkirtMesher.GenerateChunkFluidRichSurfaceMesh(
                            key.cx, key.cz, MaxEditableVoxelY,
                            _worldChunks, _fluidChunks, _reusableFluidRichTris,
                            minY: fluidMinY,
                            kinematicsChunks: _fluidKinematicsViewMap,
                            salinityChunkBitsMap: _salinityBitset.ChunkBitsMap);
                        ApplyRichFluidMeshToChunkZeroGc(fmf, key, _reusableFluidRichTris);
                        RefreshSingleChunkVisibility(key, pCx, pCz);
                    }
                }
                else
                {
                    // Paket 4B.2 Cok-Cekirdekli Paralel Sivi Mesleme + Birlesik Ana Thread Sure Butcesi:
                    // 1) Aday kirli sivi chunk'larini topla (<= MaxFluidMeshRebuildsPerFrame = 6; butce doluysa yalnizca 1 acil chebDist <= 1)
                    bool budgetExceededBeforeFluid = _meshRebuildStopwatch.Elapsed.TotalMilliseconds >= MaxMeshingBudgetMsPerFrame;
                    int maxFluidThisFrame = budgetExceededBeforeFluid ? 1 : MaxFluidMeshRebuildsPerFrame;
                    int batchCount = 0;
                    for (int i = 0; i < _sortedDirtyChunks.Count && batchCount < maxFluidThisFrame; i++)
                    {
                        var key = _sortedDirtyChunks[i];
                        int chebDist = Mathf.Max(Mathf.Abs(key.cx - pCx), Mathf.Abs(key.cz - pCz));
                        if (chebDist > ActiveChunkRadius)
                        {
                            _dirtyFluidChunks.Remove(key);
                            continue;
                        }

                        if (budgetExceededBeforeFluid && chebDist > 1)
                        {
                            continue;
                        }

                        // Paket 4B.4-A: Toprak nemi/solid-dirty kuyrugu sivi mesh guncellemesini ASLA ertelememelidir;
                        // yalnizca arka plan uzak mesh gorevi ucus halindeyse bekle!
                        if (_inFlightDistantMeshKeys.Contains(key))
                        {
                            continue;
                        }

                        _parallelFluidOnlyKeys[batchCount] = key;
                        _parallelFluidOnlyTris[batchCount] ??= new List<FluidRichTriangle>(512);
                        _parallelFluidOnlyTris[batchCount].Clear();
                        batchCount++;
                    }

                    if (batchCount > 0)
                    {
                        // 2) Geometri uretimini yari-cekirdek limiti ile paralel yurut
                        _parallelFluidMinY = fluidMinY;
                        if (batchCount == 1)
                        {
                            RunParallelFluidOnlyItem(0);
                        }
                        else
                        {
                            _runParallelFluidOnlyItemCached ??= RunParallelFluidOnlyItem;
                            System.Threading.Tasks.Parallel.For(0, batchCount, GetHalfCoreParallelOptions(), _runParallelFluidOnlyItemCached);
                        }

                        // 3) Ana Thread'de hazir MeshData'yi birlesik 1.5 ms sure butcesi dahilinde yukle
                        double uploadStartMs = _meshRebuildStopwatch.Elapsed.TotalMilliseconds;
                        for (int bIdx = 0; bIdx < batchCount; bIdx++)
                        {
                            var key = _parallelFluidOnlyKeys[bIdx];
                            _dirtyFluidChunks.Remove(key);

                            if ((!_fluidMeshFilters.TryGetValue(key, out MeshFilter? fmf) || fmf == null) &&
                                _chunkMeshFilters.TryGetValue(key, out MeshFilter? parentChunkMf) && parentChunkMf != null)
                            {
                                fmf = EnsureChunkFluidSurfaceChild(parentChunkMf.gameObject, key.cx, key.cz, _sharedFluidMaterial);
                                _fluidMeshFilters[key] = fmf;
                                if (fmf.TryGetComponent<MeshRenderer>(out var boundFmr)) _fluidMeshRenderers[key] = boundFmr;
                            }
                            if (fmf != null)
                            {
                                ApplyRichFluidMeshToChunkZeroGc(fmf, key, _parallelFluidOnlyTris[bIdx]);
                                RefreshSingleChunkVisibility(key, pCx, pCz);
                            }

                            int uploadChebDist = Mathf.Max(Mathf.Abs(key.cx - pCx), Mathf.Abs(key.cz - pCz));
                            double totalElapsedMs = _meshRebuildStopwatch.Elapsed.TotalMilliseconds;
                            if (totalElapsedMs >= MaxMeshingBudgetMsPerFrame ||
                                (uploadChebDist > 3 && (totalElapsedMs - uploadStartMs) >= MaxFluidGpuUploadBudgetMsPerFrame))
                            {
                                break;
                            }
                        }
                    }
                }
            }

            LastChunkRebuildMilliseconds = (float)_meshRebuildStopwatch.Elapsed.TotalMilliseconds;
            if (anyNearRebuilt || forceImmediateAll)
            {
                _movementBridge.ResolveVoxelAndColliderDepenetration(transform, _worldChunks);
            }
        }

        private bool HasAll8NeighborVoxels(int cx, int cz)
        {
            bool infinite = StratocraftFloatingIslandWorldGen.InfiniteProceduralWorldMode;
            for (int ndz = -1; ndz <= 1; ndz++)
            {
                for (int ndx = -1; ndx <= 1; ndx++)
                {
                    if (ndx == 0 && ndz == 0) continue;
                    int ncx = cx + ndx;
                    int ncz = cz + ndz;
                    if (!infinite && (ncx < StratocraftFloatingIslandWorldGen.ContinentChunkMin ||
                                      ncx > StratocraftFloatingIslandWorldGen.ContinentChunkMax ||
                                      ncz < StratocraftFloatingIslandWorldGen.ContinentChunkMin ||
                                      ncz > StratocraftFloatingIslandWorldGen.ContinentChunkMax))
                    {
                        continue;
                    }
                    if (!_worldChunks.ContainsKey((ncx, ncz))) return false;
                }
            }
            return true;
        }

        /// <summary>
        /// Tek geciste (konsolide) uretilen ucgen listesini, kismi alt-chunk gecisiyle (minY = s*16, maxY = (s+1)*16)
        /// birebir ayni sepetlere (0..SubChunkCountY-1) sifir kayip ve sifir ciftleme ile dagitir.
        /// </summary>
        public static void DistributeConsolidatedTrianglesIntoSubChunks(
            IReadOnlyList<FacetedVoxelTriangle> sourceTris,
            List<FacetedVoxelTriangle>[] subChunkBuckets)
        {
            for (int s = 0; s < SubChunkCountY; s++)
            {
                List<FacetedVoxelTriangle>? bucketToClear = subChunkBuckets[s];
                if (bucketToClear != null)
                {
                    bucketToClear.Clear();
                }
            }

            int count = sourceTris.Count;
            for (int t = 0; t < count; t++)
            {
                FacetedVoxelTriangle tri = sourceTris[t];
                float minVertY = Mathf.Min(tri.V0.Y, Mathf.Min(tri.V1.Y, tri.V2.Y));
                float maxVertY = Mathf.Max(tri.V0.Y, Mathf.Max(tri.V1.Y, tri.V2.Y));
                float classifyY = (maxVertY - minVertY < 0.0005f && tri.Normal.Y < -0.1f)
                    ? (maxVertY + 0.002f)
                    : (maxVertY - 0.002f);
                int sIdx = Mathf.Clamp(Mathf.FloorToInt(classifyY) >> 4, 0, SubChunkCountY - 1);
                List<FacetedVoxelTriangle>? bucket = subChunkBuckets[sIdx];
                if (bucket == null)
                {
                    bucket = new List<FacetedVoxelTriangle>(256);
                    subChunkBuckets[sIdx] = bucket;
                }
                bucket.Add(tri);
            }
        }

        private Mesh RebuildSingleChunkWithSubMeshCache(
            (int cx, int cz) key,
            MeshFilter mf,
            int pCx,
            int pCz,
            Vector3 playerPos,
            out int totalTriCount)
        {
            Mesh? existingDynamicMesh = mf.sharedMesh != null &&
                                        mf.sharedMesh.name.StartsWith("DynamicSeamlessChunk_", StringComparison.Ordinal)
                ? mf.sharedMesh
                : null;
            ushort visibleMask = ComputeVisibleSubChunkMask(key.cx, key.cz, pCx, pCz, playerPos);

            if (!Stage1GameSettings.EnableSubChunkPartialMeshing)
            {
                _reusableTris.Clear();
                int meshMinY = visibleMask == SurfaceAndUpperCaveSubChunksMask ? 64 : 0;
                HybridSurfaceNetsAndShapeMesher.GenerateSeamlessHybridChunkMesh(
                    key.cx, key.cz, MaxEditableVoxelY, _worldChunks, _reusableTris,
                    worldMicroPools: _worldMicroPools,
                    minY: meshMinY,
                    soilMoistureChunks: _soilMoistureSystem.SoilMoistureChunks,
                    snowSweChunks256: _snowSystem.SnowSweChunks256,
                    skyOcclusionMaps: _skyOcclusionMaps);
                totalTriCount = _reusableTris.Count;
                return HybridSurfaceNetsAndShapeMesher.BuildUnityMeshZeroGc(
                    _reusableTris, $"DynamicSeamlessChunk_{key.cx}_{key.cz}", existingDynamicMesh);
            }

            if (!_chunkSubMeshCache.TryGetValue(key, out ChunkSubMeshEntry? entry) || entry == null)
            {
                entry = PopSubMeshEntry();
                _chunkSubMeshCache[key] = entry;
            }

            ushort dirtyMask = entry.DirtySubChunkMask;
            if (entry.IsSubChunkCacheTrimmed || (entry.BuiltSubChunkMask & visibleMask) != visibleMask)
            {
                dirtyMask = AllSubChunksMask;
                entry.BuiltSubChunkMask = 0;
            }
            else if (dirtyMask == 0 && entry.LastAppliedVisibleMask == visibleMask)
            {
                dirtyMask = AllSubChunksMask;
                entry.BuiltSubChunkMask = 0;
            }
            else if (dirtyMask == AllSubChunksMask)
            {
                entry.BuiltSubChunkMask = 0;
            }

            if (dirtyMask == AllSubChunksMask && entry.BuiltSubChunkMask == 0)
            {
                // Yeni akis chunk'i veya komsu sinir guncellemesi: 10 ayri alt-chunk gecisi yerine TEK GECISTE (8x daha hizli) or
                // ve uretilen ucgenleri dogrudan 0..9 alt-chunk dilimlerine birebir sinir eslesmesiyle dagit!
                _reusableTris.Clear();
                int consolidatedMinY = visibleMask == SurfaceAndUpperCaveSubChunksMask
                    ? 64
                    : (visibleMask == NearCaveEntranceSubChunksMask ? 48 : 0);
                HybridSurfaceNetsAndShapeMesher.GenerateSeamlessHybridChunkMesh(
                    key.cx, key.cz, MaxEditableVoxelY, _worldChunks, _reusableTris,
                    worldMicroPools: _worldMicroPools,
                    minY: consolidatedMinY,
                    soilMoistureChunks: _soilMoistureSystem.SoilMoistureChunks,
                    snowSweChunks256: _snowSystem.SnowSweChunks256,
                    skyOcclusionMaps: _skyOcclusionMaps);
                DistributeConsolidatedTrianglesIntoSubChunks(_reusableTris, entry.SubChunkTriangles);
                entry.BuiltSubChunkMask = visibleMask;
                entry.IsConsolidatedFullPass = false;
                entry.IsSubChunkCacheTrimmed = false;
            }
            else
            {
                entry.IsConsolidatedFullPass = false;
                for (int subY = 0; subY < SubChunkCountY; subY++)
                {
                    if ((dirtyMask & (1 << subY)) == 0) continue;
                    if ((visibleMask & (1 << subY)) == 0)
                    {
                        List<FacetedVoxelTriangle>? hiddenList = entry.SubChunkTriangles[subY];
                        hiddenList?.Clear();
                        entry.BuiltSubChunkMask &= (ushort)~(1 << subY);
                        continue;
                    }
                    List<FacetedVoxelTriangle> subList = entry.EnsureSubChunkList(subY);
                    subList.Clear();
                    int minY = subY * 16;
                    int maxY = (subY + 1) * 16;
                    HybridSurfaceNetsAndShapeMesher.GenerateSeamlessHybridChunkMesh(
                        key.cx, key.cz, maxY, _worldChunks, subList,
                        worldMicroPools: _worldMicroPools,
                        minY: minY,
                        soilMoistureChunks: _soilMoistureSystem.SoilMoistureChunks,
                        snowSweChunks256: _snowSystem.SnowSweChunks256,
                        skyOcclusionMaps: _skyOcclusionMaps);
                    entry.BuiltSubChunkMask |= (ushort)(1 << subY);
                }
            }

            entry.DirtySubChunkMask = 0;
            entry.LastAppliedVisibleMask = visibleMask;

            Mesh combinedMesh = HybridSurfaceNetsAndShapeMesher.BuildUnityMeshFromSubChunksZeroGc(
                entry.SubChunkTriangles,
                visibleMask,
                $"DynamicSeamlessChunk_{key.cx}_{key.cz}",
                existingDynamicMesh,
                out totalTriCount,
                out int culledSubCount);
            CulledUndergroundSubChunkCount = culledSubCount;
            return combinedMesh;
        }

        private void EnsureCameraAndSceneReferences()
        {
            if (PlayerCamera == null)
            {
                var mainCam = UnityEngine.Camera.main;
                PlayerCamera = mainCam != null ? mainCam : FindAnyObjectByType<UnityEngine.Camera>(FindObjectsInactive.Exclude);
            }
            if (PlayerCamera != null)
            {
                if (PlayerCamera.farClipPlane < 4500f) PlayerCamera.farClipPlane = 4500f;
                if (PlayerCamera.nearClipPlane > 0.08f) PlayerCamera.nearClipPlane = 0.08f;
            }
            if (WeaponPivot != null) { _weaponBaseLocalPos = WeaponPivot.localPosition; _weaponBaseLocalRot = WeaponPivot.localRotation; }
            if (TacticalBackpackMatRoot != null) TacticalBackpackMatRoot.gameObject.SetActive(false);
        }

        private void EnsureChunksInitialized()
        {
            if (_worldChunks.Count > 0) return;
            int pCx = Mathf.FloorToInt(transform.position.x / 16f);
            int pCz = Mathf.FloorToInt(transform.position.z / 16f);
            bool useViewCone = Stage1GameSettings.EnableViewConeChunkStreaming;
            Vector2 initCamFwd = ResolveCameraForward2D();
            ViewConeConfig initVcCfg = BuildActiveViewConeConfig();

            var filters = FindObjectsByType<MeshFilter>(FindObjectsInactive.Exclude);
            var chunkEntries = new List<(int cx, int cz, MeshFilter mf)>(320);
            var existingCoords = new HashSet<(int cx, int cz)>();
            Material? fluidMat = ResolveFluidSurfaceMaterial();

            for (int i = 0; i < filters.Length; i++)
            {
                string n = filters[i].gameObject.name;
                if (!n.StartsWith("VoxelChunk_", StringComparison.Ordinal)) continue;
                ApplyVoxelTerrainLayer(filters[i].gameObject);
                if (_chunkContainerParent == null && filters[i].transform.parent != null)
                {
                    _chunkContainerParent = filters[i].transform.parent;
                }
                string[] p = n.Split('_');
                if (p.Length >= 3 && int.TryParse(p[1], out int cx) && int.TryParse(p[2], out int cz))
                {
                    if (useViewCone &&
                        ViewConeChunkStreamingPolicy.ClassifyForLoad(cx, cz, pCx, pCz, initCamFwd.x, initCamFwd.y, in initVcCfg) == ChunkConeMembership.Outside)
                    {
                        // Gorus konisi disindaki sahne chunk'larini 0-GC havuza aktar (128 ustunu temizle)
                        MeshFilter unusedMf = filters[i];
                        if (_chunkPool.Count < MaxPooledChunkSlots &&
                            unusedMf.TryGetComponent<MeshRenderer>(out var uMr))
                        {
                            if (!unusedMf.TryGetComponent<MeshCollider>(out var uMc)) uMc = unusedMf.gameObject.AddComponent<MeshCollider>();
                            uMc.enabled = false;
                            MeshFilter uFluidMf = EnsureChunkFluidSurfaceChild(unusedMf.gameObject, cx, cz, fluidMat);
                            if (uFluidMf.TryGetComponent<MeshRenderer>(out var uFluidMr))
                            {
                                unusedMf.sharedMesh = new Mesh { name = $"DynamicSeamlessChunk_Pool_{_chunkPool.Count}", indexFormat = IndexFormat.UInt32 };
                                unusedMf.sharedMesh.MarkDynamic();
                                uFluidMf.sharedMesh = new Mesh { name = $"DynamicFluidSurface_Pool_{_chunkPool.Count}", indexFormat = IndexFormat.UInt32 };
                                uFluidMf.sharedMesh.MarkDynamic();
                                unusedMf.gameObject.SetActive(false);
                                _chunkPool.Push(new PooledChunkSlot
                                {
                                    ChunkGo = unusedMf.gameObject,
                                    SolidMf = unusedMf,
                                    SolidMr = uMr,
                                    SolidMc = uMc,
                                    FluidGo = uFluidMf.gameObject,
                                    FluidMf = uFluidMf,
                                    FluidMr = uFluidMr,
                                    Voxels = new uint[65536],
                                    Fluids = new ushort[65536],
                                    MicroPools = new MicroVoxelPool4096?[SubChunkCountY]
                                });
                            }
                            else
                            {
                                Destroy(unusedMf.gameObject);
                            }
                        }
                        else
                        {
                            Destroy(unusedMf.gameObject);
                        }
                        continue;
                    }

                    if (existingCoords.Add((cx, cz)))
                    {
                        chunkEntries.Add((cx, cz, filters[i]));
                    }
                }
            }

            if (_chunkContainerParent == null)
            {
                GameObject? existingParent = GameObject.Find("01_Faz1_VoxelTerrain_And_DominoWorld")
                                          ?? GameObject.Find("01_Faz1_VoxelTerrain_And_DominoStructures");
                _chunkContainerParent = existingParent != null ? existingParent.transform : transform.parent;
            }

            int initRadius = ActiveChunkRadius + 1;
            for (int dz = -initRadius; dz <= initRadius; dz++)
            {
                for (int dx = -initRadius; dx <= initRadius; dx++)
                {
                    int cx = pCx + dx;
                    int cz = pCz + dz;
                    if (existingCoords.Contains((cx, cz))) continue;
                    if (useViewCone &&
                        ViewConeChunkStreamingPolicy.ClassifyForLoad(cx, cz, pCx, pCz, initCamFwd.x, initCamFwd.y, in initVcCfg) == ChunkConeMembership.Outside)
                    {
                        continue;
                    }
                    existingCoords.Add((cx, cz));

                    GameObject chunkGo = new GameObject($"VoxelChunk_{cx}_{cz}");
                    ApplyVoxelTerrainLayer(chunkGo);
                    if (_chunkContainerParent != null) chunkGo.transform.SetParent(_chunkContainerParent, false);
                    chunkGo.transform.position = new Vector3(cx * 16f, 0f, cz * 16f);

                    MeshFilter mf = chunkGo.AddComponent<MeshFilter>();
                    MeshRenderer mr = chunkGo.AddComponent<MeshRenderer>();
                    if (SharedVoxelMaterial != null) mr.sharedMaterial = SharedVoxelMaterial;
                    MeshCollider mc = chunkGo.AddComponent<MeshCollider>();
                    mc.enabled = false;

                    GameObject fluidGo = new GameObject($"FluidSurface_{cx}_{cz}");
                    fluidGo.transform.SetParent(chunkGo.transform, false);
                    fluidGo.transform.localPosition = Vector3.zero;
                    fluidGo.AddComponent<MeshFilter>();
                    MeshRenderer fluidMr = fluidGo.AddComponent<MeshRenderer>();
                    if (fluidMat != null) fluidMr.sharedMaterial = fluidMat;

                    chunkEntries.Add((cx, cz, mf));
                }
            }

            // Yurutme / Kosma sirasinda 0 GameObject / 0 Mesh / 0 LOH Dizi tahsisi icin _chunkPool'u baslangicta 96 hazir slotla isit!
            for (int pIdx = _chunkPool.Count; pIdx < 96; pIdx++)
            {
                GameObject poolGo = new GameObject($"VoxelChunk_Pooled_{pIdx}");
                ApplyVoxelTerrainLayer(poolGo);
                if (_chunkContainerParent != null) poolGo.transform.SetParent(_chunkContainerParent, false);
                MeshFilter poolMf = poolGo.AddComponent<MeshFilter>();
                MeshRenderer poolMr = poolGo.AddComponent<MeshRenderer>();
                if (SharedVoxelMaterial != null) poolMr.sharedMaterial = SharedVoxelMaterial;
                MeshCollider poolMc = poolGo.AddComponent<MeshCollider>();
                poolMc.enabled = false;
                poolMf.sharedMesh = new Mesh { name = $"DynamicSeamlessChunk_Pool_{pIdx}", indexFormat = IndexFormat.UInt32 };
                poolMf.sharedMesh.MarkDynamic();

                GameObject poolFluidGo = new GameObject($"FluidSurface_Pooled_{pIdx}");
                poolFluidGo.transform.SetParent(poolGo.transform, false);
                poolFluidGo.transform.localPosition = Vector3.zero;
                MeshFilter poolFluidMf = poolFluidGo.AddComponent<MeshFilter>();
                MeshRenderer poolFluidMr = poolFluidGo.AddComponent<MeshRenderer>();
                if (fluidMat != null) poolFluidMr.sharedMaterial = fluidMat;
                poolFluidMf.sharedMesh = new Mesh { name = $"DynamicFluidSurface_Pool_{pIdx}", indexFormat = IndexFormat.UInt32 };
                poolFluidMf.sharedMesh.MarkDynamic();
                poolGo.SetActive(false);

                _chunkPool.Push(new PooledChunkSlot
                {
                    ChunkGo = poolGo,
                    SolidMf = poolMf,
                    SolidMr = poolMr,
                    SolidMc = poolMc,
                    FluidGo = poolFluidGo,
                    FluidMf = poolFluidMf,
                    FluidMr = poolFluidMr,
                    Voxels = new uint[65536],
                    Fluids = new ushort[65536],
                    MicroPools = new MicroVoxelPool4096?[SubChunkCountY]
                });
            }

            // Tum baslangic chunk'larini paralel uret (oturumda onceden kaydedilmis sicak kayit varsa aninda geri yukle)
            var popResults = new (uint[] voxels, ushort[] fluids, MicroVoxelPool4096?[] microPools, ChunkAuxRestoreData aux)[chunkEntries.Count];
            ChunkPersistencePipeline? persistenceRef = _persistencePipeline;
            if (chunkEntries.Count == 1)
            {
                var entry = chunkEntries[0];
                uint[] vox = new uint[65536];
                ushort[] fl = new ushort[65536];
                var mp = new MicroVoxelPool4096?[SubChunkCountY];
                if (persistenceRef != null &&
                    persistenceRef.HasStoredOrHotChunk(entry.cx, entry.cz) &&
                    persistenceRef.TryRestoreChunkIntoBuffers(entry.cx, entry.cz, vox, fl, out ChunkAuxRestoreData aux))
                {
                    popResults[0] = (vox, fl, mp, aux);
                }
                else
                {
                    PopulateChunkVoxelsFluidsAndMicroPools(entry.cx, entry.cz, vox, fl, mp);
                    popResults[0] = (vox, fl, mp, default);
                }
            }
            else if (chunkEntries.Count > 1)
            {
                System.Threading.Tasks.Parallel.For(0, chunkEntries.Count, GetHalfCoreParallelOptions(), idx =>
                {
                    var entry = chunkEntries[idx];
                    uint[] vox = new uint[65536];
                    ushort[] fl = new ushort[65536];
                    var mp = new MicroVoxelPool4096?[SubChunkCountY];
                    if (persistenceRef != null &&
                        persistenceRef.HasStoredOrHotChunk(entry.cx, entry.cz) &&
                        persistenceRef.TryRestoreChunkIntoBuffers(entry.cx, entry.cz, vox, fl, out ChunkAuxRestoreData aux))
                    {
                        popResults[idx] = (vox, fl, mp, aux);
                    }
                    else
                    {
                        PopulateChunkVoxelsFluidsAndMicroPools(entry.cx, entry.cz, vox, fl, mp);
                        popResults[idx] = (vox, fl, mp, default);
                    }
                });
            }

            if (_sharedFluidMaterial == null)
            {
                for (int idx = 0; idx < chunkEntries.Count && _sharedFluidMaterial == null; idx++)
                {
                    var childMf = chunkEntries[idx].mf.GetComponentsInChildren<MeshFilter>(true);
                    for (int c = 0; c < childMf.Length; c++)
                    {
                        if (childMf[c] != chunkEntries[idx].mf &&
                            childMf[c].gameObject.name.StartsWith("FluidSurface_", StringComparison.Ordinal) &&
                            childMf[c].TryGetComponent<MeshRenderer>(out var fmr) &&
                            fmr.sharedMaterial != null &&
                            fmr.sharedMaterial != SharedVoxelMaterial)
                        {
                            _sharedFluidMaterial = fmr.sharedMaterial;
                            break;
                        }
                    }
                }
            }
            if (fluidMat == null) fluidMat = ResolveFluidSurfaceMaterial();

            for (int idx = 0; idx < chunkEntries.Count; idx++)
            {
                var (cx, cz, mf) = chunkEntries[idx];
                var (voxels, fluids, microPools, aux) = popResults[idx];

                if (!mf.TryGetComponent<MeshCollider>(out var mc))
                {
                    mc = mf.gameObject.AddComponent<MeshCollider>();
                }
                mc.enabled = false;

                MeshFilter fluidMf = EnsureChunkFluidSurfaceChild(mf.gameObject, cx, cz, fluidMat);
                RegisterEditableChunk(new Vector2Int(cx, cz), voxels, mf, mc, fluids, fluidMf, microPools);
                ApplyChunkRestoreMaterializationAndDeltasBeforeMeshing(cx, cz, voxels, fluids, in aux);
                if (cx == 0 && cz == -1)
                {
                    _activeFluidChunks.Add((cx, cz));
                }
            }

            // Aktif alan (View-Cone Zone1+Zone2 veya kare <= activeR) icindeki baslangic chunk'larini paralel olarak or;
            // +1 Veri Apron chunk'lari yalnizca veri olarak kalir (0 mesh)!
            int startupFluidMinY = Stage1GameSettings.EnableUndergroundCaveCulling ? 64 : 0;
            ushort startupMask = Stage1GameSettings.EnableUndergroundCaveCulling ? SurfaceAndUpperCaveSubChunksMask : AllSubChunksMask;
            int activeR = ActiveChunkRadius;

            if (chunkEntries.Count > 0)
            {
                var builtSubEntries = new ChunkSubMeshEntry?[chunkEntries.Count];
                var builtDistantTris = new List<FacetedVoxelTriangle>?[chunkEntries.Count];
                var builtFluidTris = new List<FluidRichTriangle>?[chunkEntries.Count];
                void BuildStartupChunkItem(int k)
                {
                    var (cx, cz, _) = chunkEntries[k];
                    bool shouldMesh = useViewCone
                        ? (ViewConeChunkStreamingPolicy.ClassifyForLoad(cx, cz, pCx, pCz, initCamFwd.x, initCamFwd.y, in initVcCfg) >= ChunkConeMembership.Zone2ViewCone)
                        : (Mathf.Max(Mathf.Abs(cx - pCx), Mathf.Abs(cz - pCz)) <= activeR);
                    if (!shouldMesh) return;
                    int chebDist = Mathf.Max(Mathf.Abs(cx - pCx), Mathf.Abs(cz - pCz));
                    if (chebDist >= 4)
                    {
                        var dList = new List<FacetedVoxelTriangle>(2048);
                        HybridSurfaceNetsAndShapeMesher.GenerateSeamlessHybridChunkMesh(
                            cx, cz, MaxEditableVoxelY, _worldChunks, dList,
                            worldMicroPools: _worldMicroPools,
                            minY: startupFluidMinY,
                            soilMoistureChunks: _soilMoistureSystem.SoilMoistureChunks,
                            snowSweChunks256: _snowSystem.SnowSweChunks256,
                            skyOcclusionMaps: _skyOcclusionMaps,
                            distantExteriorOnly: true);
                        builtDistantTris[k] = dList;
                        builtSubEntries[k] = new ChunkSubMeshEntry
                        {
                            BuiltSubChunkMask = startupMask,
                            DirtySubChunkMask = 0,
                            LastAppliedVisibleMask = startupMask,
                            IsConsolidatedFullPass = false,
                            IsSubChunkCacheTrimmed = true
                        };
                    }
                    else
                    {
                        var subEntry = new ChunkSubMeshEntry
                        {
                            BuiltSubChunkMask = startupMask,
                            DirtySubChunkMask = 0,
                            LastAppliedVisibleMask = startupMask,
                            IsConsolidatedFullPass = false
                        };
                        for (int s = 0; s < SubChunkCountY; s++)
                        {
                            if ((startupMask & (1 << s)) == 0) continue;
                            List<FacetedVoxelTriangle> subList = subEntry.EnsureSubChunkList(s);
                            HybridSurfaceNetsAndShapeMesher.GenerateSeamlessHybridChunkMesh(
                                cx, cz, (s + 1) * 16, _worldChunks, subList,
                                worldMicroPools: _worldMicroPools,
                                minY: s * 16,
                                soilMoistureChunks: _soilMoistureSystem.SoilMoistureChunks,
                                snowSweChunks256: _snowSystem.SnowSweChunks256,
                                skyOcclusionMaps: _skyOcclusionMaps);
                        }
                        builtSubEntries[k] = subEntry;
                    }
                    var fList = new List<FluidRichTriangle>(256);
                    FluidSurfaceSkirtMesher.GenerateChunkFluidRichSurfaceMesh(
                        cx,
                        cz,
                        MaxEditableVoxelY,
                        _worldChunks,
                        _fluidChunks,
                        fList,
                        minY: startupFluidMinY,
                        kinematicsChunks: _fluidKinematicsViewMap,
                        salinityChunkBitsMap: _salinityBitset.ChunkBitsMap);
                    builtFluidTris[k] = fList;
                }

                if (chunkEntries.Count == 1)
                {
                    BuildStartupChunkItem(0);
                }
                else
                {
                    System.Threading.Tasks.Parallel.For(0, chunkEntries.Count, GetHalfCoreParallelOptions(), BuildStartupChunkItem);
                }

                for (int k = 0; k < chunkEntries.Count; k++)
                {
                    var (cx, cz, mf) = chunkEntries[k];
                    var subEntry = builtSubEntries[k];
                    if (subEntry == null)
                    {
                        // Dis +1 voksel apron halkasi: voksel verisi hazir, oyuncu yaklastiginda aninda orulecek
                        mf.sharedMesh = new Mesh { name = $"DynamicSeamlessChunk_{cx}_{cz}", indexFormat = IndexFormat.UInt32 };
                        mf.sharedMesh.MarkDynamic();
                        _chunkSubMeshCache[(cx, cz)] = new ChunkSubMeshEntry();
                        if (_fluidMeshFilters.TryGetValue((cx, cz), out MeshFilter? apronFmf) && apronFmf != null)
                        {
                            apronFmf.sharedMesh = new Mesh { name = $"DynamicFluidSurface_{cx}_{cz}", indexFormat = IndexFormat.UInt32 };
                            apronFmf.sharedMesh.MarkDynamic();
                            if (_fluidMeshRenderers.TryGetValue((cx, cz), out MeshRenderer? apronFmr) && apronFmr != null) apronFmr.enabled = false;
                        }
                        continue;
                    }

                    List<FacetedVoxelTriangle>? distantTris = builtDistantTris[k];
                    if (distantTris != null)
                    {
                        mf.sharedMesh = HybridSurfaceNetsAndShapeMesher.BuildUnityMeshZeroGc(
                            distantTris,
                            $"DynamicSeamlessChunk_{cx}_{cz}",
                            null);
                        builtDistantTris[k] = null;
                    }
                    else
                    {
                        Mesh m = HybridSurfaceNetsAndShapeMesher.BuildUnityMeshFromSubChunksZeroGc(
                            subEntry.SubChunkTriangles,
                            startupMask,
                            $"DynamicSeamlessChunk_{cx}_{cz}",
                            null,
                            out _,
                            out int culledSubCount);
                        CulledUndergroundSubChunkCount = culledSubCount;
                        mf.sharedMesh = m;
                    }
                    if (HasAll8NeighborVoxels(cx, cz)) _meshedWithAll8Neighbors.Add((cx, cz));
                    _chunkSubMeshCache[(cx, cz)] = subEntry;

                    var fList = builtFluidTris[k];
                    if (_fluidMeshFilters.TryGetValue((cx, cz), out MeshFilter? fmf) && fmf != null)
                    {
                        if (fList != null && fList.Count > 0)
                        {
                            ApplyRichFluidMeshToChunkZeroGc(fmf, (cx, cz), fList);
                        }
                        else
                        {
                            fmf.sharedMesh = new Mesh { name = $"DynamicFluidSurface_{cx}_{cz}", indexFormat = IndexFormat.UInt32 };
                            fmf.sharedMesh.MarkDynamic();
                            if (_fluidMeshRenderers.TryGetValue((cx, cz), out MeshRenderer? fmr) && fmr != null) fmr.enabled = false;
                        }
                    }
                }
            }

            _lastColliderRingPlayerCx = int.MinValue;
            _lastColliderRingPlayerCz = int.MinValue;
            UpdateNearPlayerColliderRing(pCx, pCz);
        }

        private void EnsureCreaturesInitialized()
        {
            _caveAcousticTelegraphCtrl.SharedVoxelMaterial = SharedVoxelMaterial;
            _caveAcousticTelegraphCtrl.InitializeProceduralClipsOnce();
            _creatureBridge.AcousticTelegraphController = _caveAcousticTelegraphCtrl;
            _creatureBridge.OnCaveAmbushTelegraphTriggered ??= OnCaveAmbushTelegraphTriggered;
            if (_creatureBridge.AgentCount > 0) return;
            var creaturesParent = GameObject.Find("04_Faz2_Creatures_VAT_Siege_And_PhoenixBoss");
            if (creaturesParent != null)
            {
                float phase = 0f;
                int relocatedCreatureIdx = 0;
                foreach (Transform child in creaturesParent.transform)
                {
                    bool isBoss = child.name.StartsWith("Boss_", StringComparison.OrdinalIgnoreCase);
                    bool isCreature = child.name.StartsWith("Creature_", StringComparison.OrdinalIgnoreCase);
                    if (isBoss)
                    {
                        // Ucan Anka Boss oyun basinda merkezde oyuncunun yaninda olmasin; uzaktaki volkanik bolgeye tasi ve pasif tut!
                        Vector3 farBossPos = new Vector3(
                            128.0f,
                            StratocraftFloatingIslandWorldGen.SampleIslandTopSurfaceY(128.0f, -118.0f) + 2.8f,
                            -118.0f);
                        child.position = farBossPos;
                        child.gameObject.SetActive(false);
                        continue;
                    }
                    if (isCreature)
                    {
                        Vector3 pos = child.position;
                        if (new Vector2(pos.x, pos.z).magnitude < 75.0f)
                        {
                            // Merkezde egitmen botu (MasterSwordDuelist_NPC) disinda hicbir canli olmasin; dis biyoma tasi!
                            float targetX = -92.0f - relocatedCreatureIdx * 5.5f;
                            float targetZ = -78.0f - relocatedCreatureIdx * 4.5f;
                            pos = new Vector3(
                                targetX,
                                StratocraftFloatingIslandWorldGen.SampleIslandTopSurfaceY(targetX, targetZ),
                                targetZ);
                            child.position = pos;
                            relocatedCreatureIdx++;
                        }
                        RegisterPatrollingCreature(child, pos, phase, isFlyingBoss: false);
                        phase += 1.35f;
                    }
                }
            }
        }

        private void HandleSiegeModularStructureImpact(Vector3 worldPoint, float radius, float damage)
        {
            _ = radius;
            _ = damage;
            if (_rigidTimberBridge.ActivePieceCount > 0 &&
                _rigidTimberBridge.TrySplitPieceAtWorldPoint(worldPoint, _worldChunks, out string siegeSplitMsg))
            {
                _miningCtrl.LastFeedbackText = $"💥 KUŞATMA DARBESİ! {siegeSplitMsg}";
            }
        }

        private void HandleClanBoundaryBreach(in ClanBoundaryBreachNotification breach)
        {
            _miningCtrl.LastFeedbackText =
                $"🛡️ KLAN SINIRI GEDİĞİ (Klan #{breach.OwnerClanId}): {breach.BreachRadiusMeters:0.0}m gedik açıldı!";
        }

        /// <summary>
        /// DK-02: 4x4x4 mikro-voksel (ShapeID == 63) kapi/kepenk maskesini XZ duzleminde 90 derece mentese
        /// ekseni etrafinda (mx &lt;-&gt; mz transpozisyonu) dondurur. Involusyon (T(T(m)) == m) oldugu icin
        /// birinci [E] basista 90° acar, ikinci [E] basista %100 kayipsiz kapali konuma dondurur.
        /// </summary>
        public static ulong TransposeMicroVoxelDoorMaskXZ(ulong mask64)
        {
            if (mask64 == 0UL || mask64 == MicroVoxelPool4096.FullCubeMask)
            {
                return mask64;
            }

            ulong result = 0UL;
            for (int my = 0; my < 4; my++)
            {
                int yShift = my << 4;
                for (int mz = 0; mz < 4; mz++)
                {
                    for (int mx = 0; mx < 4; mx++)
                    {
                        int srcBit = yShift | (mz << 2) | mx;
                        if (((mask64 >> srcBit) & 1UL) != 0UL)
                        {
                            int dstBit = yShift | (mx << 2) | mz;
                            result |= 1UL << dstBit;
                        }
                    }
                }
            }
            return result;
        }

        public static bool IsVoxelDoorCandidateMaterial(byte materialId)
        {
            return materialId is
                MaterialIdCatalog.WoodPlank or
                MaterialIdCatalog.IronGrating or
                MaterialIdCatalog.TreatedTimberBeam or
                MaterialIdCatalog.OakWood or
                MaterialIdCatalog.Ironwood or
                MaterialIdCatalog.SpiritWood or
                MaterialIdCatalog.ChinkedLogBlock or
                MaterialIdCatalog.IronTieBeamBlock or
                MaterialIdCatalog.StructuralSteelHBeam;
        }

        public bool TryToggleVoxelDoorAtWorldCoord(int wx, int wy, int wz)
        {
            if (wy < 1 || wy >= MaxEditableVoxelY) return false;
            int cx = wx >= 0 ? (wx >> 4) : -(((-wx) + 15) >> 4);
            int cz = wz >= 0 ? (wz >> 4) : -(((-wz) + 15) >> 4);
            if (!_worldChunks.TryGetValue((cx, cz), out uint[]? voxels) || voxels == null)
            {
                return false;
            }

            int lx = wx - (cx << 4);
            int lz = wz - (cz << 4);
            int idx = (wy << 8) | (lz << 4) | lx;
            uint raw = voxels[idx];
            if (raw == 0u)
            {
                return false;
            }

            byte rawShape = VoxelBitUtility.GetShapeId(raw);
            if (rawShape == ArchitecturalShapeCatalog.KitHingedDoorClosed ||
                rawShape == ArchitecturalShapeCatalog.KitHingedDoorOpen)
            {
                bool targetOpen = rawShape == ArchitecturalShapeCatalog.KitHingedDoorClosed;
                byte nextDoorShape = targetOpen
                    ? ArchitecturalShapeCatalog.KitHingedDoorOpen
                    : ArchitecturalShapeCatalog.KitHingedDoorClosed;

                // Tum bagli 2x3m cift/tek 3B kapi kanadi hucrelerini (wx-1..wx+1, wy-2..wy+2, wz-1..wz+1) birlikte ac/kapat!
                for (int dz = -1; dz <= 1; dz++)
                {
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int nWx = wx + dx;
                        int nWz = wz + dz;
                        int nCx = nWx >= 0 ? (nWx >> 4) : -(((-nWx) + 15) >> 4);
                        int nCz = nWz >= 0 ? (nWz >> 4) : -(((-nWz) + 15) >> 4);
                        if (!_worldChunks.TryGetValue((nCx, nCz), out uint[]? nVox) || nVox == null) continue;
                        int nLx = nWx - (nCx << 4);
                        int nLz = nWz - (nCz << 4);

                        for (int dy = -2; dy <= 2; dy++)
                        {
                            int nWy = wy + dy;
                            if (nWy < 1 || nWy >= MaxEditableVoxelY) continue;
                            int nIdx = (nWy << 8) | (nLz << 4) | nLx;
                            uint nRaw = nVox[nIdx];
                            byte nShp = VoxelBitUtility.GetShapeId(nRaw);
                            if (nShp == ArchitecturalShapeCatalog.KitHingedDoorClosed ||
                                nShp == ArchitecturalShapeCatalog.KitHingedDoorOpen)
                            {
                                nVox[nIdx] = VoxelBitUtility.PackStandard(
                                    VoxelBitUtility.GetMaterialId(nRaw),
                                    VoxelBitUtility.FullDensity,
                                    nextDoorShape,
                                    VoxelBitUtility.GetRotationState(nRaw),
                                    VoxelBitUtility.GetOriginState(nRaw),
                                    VoxelBitUtility.GetDamageState(nRaw));
                                MarkSubChunkDirtyInternal(nCx, nCz, nWy, nLx, nLz, includeNeighbors: true);
                                MarkChunkDirtyFlag((nCx, nCz), ChunkDirtyFlags.Structures);
                                _dirtyChunks.Add((nCx, nCz));
                            }
                        }
                    }
                }

                _miningCtrl.LastFeedbackText = targetOpen
                    ? "🚪 3B Kapı açıldı."
                    : "🚪 3B Kapı kapatıldı.";
                return true;
            }

            if (rawShape != VoxelBitUtility.ChiseledMicroVoxelShapeId)
            {
                return false;
            }

            byte mat = VoxelBitUtility.GetMaterialId(raw);
            if (!IsVoxelDoorCandidateMaterial(mat))
            {
                return false;
            }

            if (!_worldMicroPools.TryGetValue((cx, cz), out MicroVoxelPool4096?[]? chunkPools) || chunkPools == null)
            {
                chunkPools = new MicroVoxelPool4096?[SubChunkCountY];
                _worldMicroPools[(cx, cz)] = chunkPools;
            }

            // Wave 4B: Eski VoxelMicroFurnitureTemplates.TryToggleDoorMicroVoxel kaldirildi;
            // gercek menteseli kapilar Stage1TimberInteriorController (HingedDoor) uzerinden calisir.
            MicroVoxelPool4096 subPool = chunkPools[wy >> 4] ??= new MicroVoxelPool4096();
            ushort slot12 = VoxelBitUtility.GetMicroPoolIndex(raw);
            ulong curMask = subPool.IsAllocated ? subPool.GetMask(slot12) : 0UL;
            if (curMask == 0UL)
            {
                curMask = MicroVoxelPool4096.FaceNegZMask;
            }

            bool isThinPanelMask =
                curMask == MicroVoxelPool4096.FaceNegZMask ||
                curMask == MicroVoxelPool4096.FacePosZMask ||
                curMask == MicroVoxelPool4096.FaceNegXMask ||
                curMask == MicroVoxelPool4096.FacePosXMask;
            if (!isThinPanelMask)
            {
                return false;
            }

            ulong toggledMask = TransposeMicroVoxelDoorMaskXZ(curMask);
            if (toggledMask == curMask)
            {
                return false;
            }

            subPool.AllocateSlot(slot12, toggledMask);
            MarkSubChunkDirtyInternal(cx, cz, wy, lx, lz, includeNeighbors: true);

            // Ayni dikey sutundaki (wy-2..wy+2) cok-bloklu kapi kanatlarini birlikte 90° dondur
            for (int dy = -2; dy <= 2; dy++)
            {
                if (dy == 0) continue;
                int adjY = wy + dy;
                if (adjY < 1 || adjY >= MaxEditableVoxelY) continue;
                int adjIdx = (adjY << 8) | (lz << 4) | lx;
                uint adjRaw = voxels[adjIdx];
                if (adjRaw == 0u || VoxelBitUtility.GetShapeId(adjRaw) != VoxelBitUtility.ChiseledMicroVoxelShapeId)
                {
                    continue;
                }
                if (!IsVoxelDoorCandidateMaterial(VoxelBitUtility.GetMaterialId(adjRaw)))
                {
                    continue;
                }

                MicroVoxelPool4096 adjSubPool = chunkPools[adjY >> 4] ??= new MicroVoxelPool4096();
                ushort adjSlot12 = VoxelBitUtility.GetMicroPoolIndex(adjRaw);
                ulong adjCurMask = adjSubPool.IsAllocated ? adjSubPool.GetMask(adjSlot12) : curMask;
                if (adjCurMask == 0UL) adjCurMask = curMask;
                ulong adjNextMask = TransposeMicroVoxelDoorMaskXZ(adjCurMask);
                if (adjNextMask != adjCurMask)
                {
                    adjSubPool.AllocateSlot(adjSlot12, adjNextMask);
                    MarkSubChunkDirtyInternal(cx, cz, adjY, lx, lz, includeNeighbors: true);
                }
            }

            MarkChunkDirtyFlag((cx, cz), ChunkDirtyFlags.MicroPool | ChunkDirtyFlags.Structures);
            _dirtyChunks.Add((cx, cz));
            if (lx == 0) _dirtyChunks.Add((cx - 1, cz));
            if (lx == 15) _dirtyChunks.Add((cx + 1, cz));
            if (lz == 0) _dirtyChunks.Add((cx, cz - 1));
            if (lz == 15) _dirtyChunks.Add((cx, cz + 1));

            bool isNowAlignedX = (toggledMask & (MicroVoxelPool4096.FaceNegXMask | MicroVoxelPool4096.FacePosXMask)) != 0UL &&
                                 (curMask & (MicroVoxelPool4096.FaceNegZMask | MicroVoxelPool4096.FacePosZMask)) != 0UL;
            _miningCtrl.LastFeedbackText = isNowAlignedX
                ? "🚪 Voksel Kapı/Kepenk açıldı."
                : "🚪 Voksel Kapı/Kepenk kapatıldı.";
            return true;
        }

        private bool TryToggleAimedVoxelDoor(bool shiftHeld)
        {
            _ = shiftHeld;
            if (_miningCtrl.HasAimHit && _miningCtrl.AimHit.distance <= 3.85f)
            {
                Vector3Int c = _miningCtrl.AimVoxelCoord;
                if (TryToggleVoxelDoorAtWorldCoord(c.x, c.y, c.z))
                {
                    return true;
                }
            }

            if (PlayerCamera == null) return false;
            Ray ray = PlayerCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            Vector3Int lastChecked = new Vector3Int(int.MinValue, int.MinValue, int.MinValue);
            for (float d = 0.35f; d <= 3.65f; d += 0.20f)
            {
                Vector3 pt = ray.origin + ray.direction * d;
                Vector3Int cell = new Vector3Int(Mathf.FloorToInt(pt.x), Mathf.FloorToInt(pt.y), Mathf.FloorToInt(pt.z));
                if (cell == lastChecked) continue;
                lastChecked = cell;
                if (TryToggleVoxelDoorAtWorldCoord(cell.x, cell.y, cell.z))
                {
                    return true;
                }
            }

            return false;
        }

        private bool TryToggleAimedStructureDoorOrWindow(bool shiftHeld) =>
            TryToggleAimedVoxelDoor(shiftHeld);

        private bool TryBuryOrWedgeOpenPostInteractive(bool fromKeyE)
        {
            var inv = _holsterCtrl.InventoryUi;
            VisualInventorySlot active = inv.GetActiveHotbarSlot();

            bool heldIsStone = !active.IsEmpty &&
                (active.Kind == InventoryItemKind.RoughStoneChunk ||
                 (active.Kind == InventoryItemKind.VoxelBlock &&
                  (active.SubId == MaterialIdCatalog.Stone || active.SubId == MaterialIdCatalog.Cobblestone ||
                   active.SubId == MaterialIdCatalog.Gravel || active.SubId == MaterialIdCatalog.LooseRubble)));
            bool heldIsSoil = !active.IsEmpty &&
                (active.Kind == InventoryItemKind.LooseDirtClod ||
                 active.Kind == InventoryItemKind.ClayLump ||
                 (active.Kind == InventoryItemKind.VoxelBlock &&
                  (active.SubId == MaterialIdCatalog.Dirt || active.SubId == MaterialIdCatalog.Grass ||
                   active.SubId == MaterialIdCatalog.Clay || active.SubId == MaterialIdCatalog.Sand)));

            int aimedPostIdx = -1;
            bool aimedAtUnwedgedPost = PlayerCamera != null &&
                _rigidTimberBridge.TryRaycastUnwedgedHolePost(
                    PlayerCamera.transform.position,
                    PlayerCamera.transform.forward,
                    4.8f,
                    out aimedPostIdx);

            // Sag/Sol tik ile toprak/tas yerlestirilirken yalnizca oyuncu GERCEKTEN direge bakiyorsa gomme yapilir!
            if (!fromKeyE && aimedPostIdx < 0)
            {
                return false;
            }

            // Sol/Sag tik yalnizca elde Tas veya Toprak varken tetiklenir; [E] tusu ise acik cukurdaki direge bakildiginda
            // elde baska alet (Kurek/Balta/Bos El) olsa dahi envanterdeki Tas/Topragi otomatik kullanarak diregi gomer!
            if (!heldIsStone && !heldIsSoil)
            {
                if (!fromKeyE || !aimedAtUnwedgedPost) return false;
            }

            bool useStoneWedge = false;
            bool consumeFromActiveSlot = false;
            InventoryItemKind invConsumeKind = InventoryItemKind.Empty;
            byte invConsumeSub = 0;

            if (heldIsStone)
            {
                useStoneWedge = true;
                consumeFromActiveSlot = true;
            }
            else if (heldIsSoil)
            {
                useStoneWedge = false;
                consumeFromActiveSlot = true;
            }
            else if (_holsterCtrl.IsCreativeMode)
            {
                useStoneWedge = true;
            }
            else if (inv.CountItemInInventory(InventoryItemKind.RoughStoneChunk, 0, ignoreSubId: true) > 0)
            {
                useStoneWedge = true;
                invConsumeKind = InventoryItemKind.RoughStoneChunk;
            }
            else if (inv.CountItemInInventory(InventoryItemKind.LooseDirtClod, 0, ignoreSubId: true) > 0)
            {
                useStoneWedge = false;
                invConsumeKind = InventoryItemKind.LooseDirtClod;
            }
            else if (inv.CountItemInInventory(InventoryItemKind.ClayLump, 0, ignoreSubId: true) > 0)
            {
                useStoneWedge = false;
                invConsumeKind = InventoryItemKind.ClayLump;
            }
            else if (inv.CountItemInInventory(InventoryItemKind.VoxelBlock, MaterialIdCatalog.Dirt) > 0)
            {
                useStoneWedge = false;
                invConsumeKind = InventoryItemKind.VoxelBlock;
                invConsumeSub = MaterialIdCatalog.Dirt;
            }
            else
            {
                _miningCtrl.LastFeedbackText = "⚠️ Direği gömmek için envanterde Kaba Taş veya Toprak yok! Kürekle yerden toprak kazabilirsin.";
                return true;
            }

            int targetPostIdx = aimedPostIdx;
            if (targetPostIdx < 0)
            {
                RigidStructurePiece[] piecesBuf = _rigidTimberBridge.RawPiecesBuffer;
                byte[] removedBuf = _rigidTimberBridge.RawPieceRemovedFlags;
                int pieceCount = _rigidTimberBridge.ActivePieceCount;
                float bestPostDistSq = 4.2f * 4.2f;
                for (int i = 0; i < pieceCount; i++)
                {
                    if (removedBuf[i] != 0 || piecesBuf[i].Kind != RigidTimberPieceKind.Post) continue;
                    SysVec3 up = SysVec3.Transform(SysVec3.UnitY, piecesBuf[i].Rotation);
                    if (up.Y < 0.85f) continue;
                    if ((piecesBuf[i].Flags & 2) == 0 && piecesBuf[i].State == RigidTimberState.StaticAnchored) continue;

                    float dx = piecesBuf[i].Position.X - transform.position.x;
                    float dz = piecesBuf[i].Position.Z - transform.position.z;
                    float dSq = dx * dx + dz * dz;
                    if (dSq <= bestPostDistSq)
                    {
                        bestPostDistSq = dSq;
                        targetPostIdx = i;
                    }
                }
            }

            if (!_rigidTimberBridge.TryWedgeOrTampNearestHolePost(
                    transform.position,
                    isStoneWedge: useStoneWedge,
                    out string wedgeMsg,
                    _worldChunks,
                    _dirtyChunks,
                    preferredPostIdx: aimedPostIdx))
            {
                return false;
            }

            if (_blueprintPlannerCtrl.DependencyDag.NodeCount > 0)
            {
                RigidStructurePiece[] piecesBuf = _rigidTimberBridge.RawPiecesBuffer;
                byte[] removedBuf = _rigidTimberBridge.RawPieceRemovedFlags;
                int pieceCount = _rigidTimberBridge.ActivePieceCount;
                int lockedIdx = -1;
                if ((uint)targetPostIdx < (uint)pieceCount &&
                    removedBuf[targetPostIdx] == 0 &&
                    piecesBuf[targetPostIdx].Kind == RigidTimberPieceKind.Post &&
                    piecesBuf[targetPostIdx].State == RigidTimberState.StaticAnchored)
                {
                    lockedIdx = targetPostIdx;
                }
                else
                {
                    float bestAnchoredDistSq = 5.2f * 5.2f;
                    for (int i = 0; i < pieceCount; i++)
                    {
                        if (removedBuf[i] != 0 ||
                            piecesBuf[i].Kind != RigidTimberPieceKind.Post ||
                            piecesBuf[i].State != RigidTimberState.StaticAnchored) continue;

                        float dx = piecesBuf[i].Position.X - transform.position.x;
                        float dz = piecesBuf[i].Position.Z - transform.position.z;
                        float dSq = dx * dx + dz * dz;
                        if (dSq <= bestAnchoredDistSq)
                        {
                            bestAnchoredDistSq = dSq;
                            lockedIdx = i;
                        }
                    }
                }

                if (lockedIdx >= 0)
                {
                    ref readonly RigidStructurePiece lockedPost = ref piecesBuf[lockedIdx];
                    Vector3 piecePos = new Vector3(lockedPost.Position.X, lockedPost.Position.Y, lockedPost.Position.Z);
                    _blueprintPlannerCtrl.NotifyWorldPieceBuilt(piecePos, BlueprintPieceKind.Post);
                }
            }

            if (!_holsterCtrl.IsCreativeMode)
            {
                if (consumeFromActiveSlot)
                {
                    inv.TryConsumeActiveHotbarSlot(1);
                    _holsterCtrl.ApplySelectedInventoryHotbarSlot(_miningCtrl, _combatBridge);
                }
                else if (invConsumeKind != InventoryItemKind.Empty)
                {
                    inv.TryConsumeItemFromInventory(invConsumeKind, invConsumeSub, 1, _miningCtrl, ignoreSubId: invConsumeSub == 0);
                }
            }

            foreach (var ck in _dirtyChunks)
            {
                MarkChunkDirtyFlag(ck, ChunkDirtyFlags.Terrain);
            }
            RebuildAllDirtyChunks(forceImmediateAll: true);
            _miningCtrl.LastFeedbackText = wedgeMsg;
            return true;
        }

        private bool TryExcavateFoundationSoilWithShovel()
        {
            VisualInventorySlot active = _holsterCtrl.InventoryUi.GetActiveHotbarSlot();
            if (active.IsEmpty || active.Kind != InventoryItemKind.ToolShovel || !_miningCtrl.HasAimHit || _miningCtrl.AimHit.distance > 5.2f)
            {
                return false;
            }

            // Smooth Surface Nets yuzeyinde tam bakilan noktayi veya mavi plan direginin tam merkezini baz al:
            Vector3 probe = _miningCtrl.AimHit.point - _miningCtrl.AimHit.normal * 0.35f;
            bool snappedToPlanPostHole = false;
            Vector3 snappedPitBase = probe;
            float rimSurfaceY = _rigidTimberBridge.SampleSurroundingRimSurfaceY(probe.x, probe.z, probe.y + 1.8f);

            Vector3 aimDir = PlayerCamera != null ? PlayerCamera.transform.forward : transform.forward;
            if ((_blueprintPlannerCtrl.DependencyDag.NodeCount > 0 || _blueprintPlannerCtrl.NodeCount > 0) &&
                _blueprintPlannerCtrl.TryFindBestReadyDigPit(_miningCtrl.AimHit.point, aimDir, 1.65f, out _, out Vector3 bpPostBase, out _))
            {
                probe = new Vector3(bpPostBase.x, bpPostBase.y, bpPostBase.z);
                snappedPitBase = bpPostBase;
                rimSurfaceY = Mathf.Max(bpPostBase.y, _rigidTimberBridge.SampleSurroundingRimSurfaceY(bpPostBase.x, bpPostBase.z, bpPostBase.y + 1.8f));
                snappedToPlanPostHole = true;
            }

            // Surface Nets'te tek 1 voksel kazmak 0.0m tabanli dar V-huni uretir ve 0.40m direk dibine oturamaz!
            // (baseWx..baseWx+1) x (baseWz..baseWz+1) 2x2 hucre kazildiginda tam (baseWx+0.5, baseWz+0.5) merkezli
            // 1.0m genisliginde DUZ TABANLI gercek bir direk cukuru acilir: 1. tik = 1.0m, 2. tik = 2.0m derinlik!
            int baseWx = Mathf.RoundToInt(probe.x - 0.5f);
            int baseWz = Mathf.RoundToInt(probe.z - 0.5f);
            int scanTopWy = Mathf.Clamp(Mathf.FloorToInt(rimSurfaceY) + 1, 2, MaxEditableVoxelY);
            int scanMinWy = Mathf.Max(2, Mathf.FloorToInt(rimSurfaceY) - 3);

            int targetWy = -1;
            byte sampleDugMat = MaterialIdCatalog.Dirt;
            for (int ox = 0; ox <= 1; ox++)
            for (int oz = 0; oz <= 1; oz++)
            {
                int wx = baseWx + ox;
                int wz = baseWz + oz;
                int cx = wx >> 4, cz = wz >> 4;
                if (!_worldChunks.TryGetValue((cx, cz), out uint[]? vox) || vox == null) continue;
                int lx = wx - (cx << 4), lz = wz - (cz << 4);
                int col = (lz << 4) | lx;
                for (int sy = scanTopWy; sy >= scanMinWy; sy--)
                {
                    byte m = VoxelBitUtility.GetMaterialId(vox[(sy << 8) | col]);
                    if (m == MaterialIdCatalog.Air || m == MaterialIdCatalog.FiniteWaterSurface || m == MaterialIdCatalog.FiniteLavaSurface)
                        continue;
                    if (m == MaterialIdCatalog.Dirt || m == MaterialIdCatalog.Grass || m == MaterialIdCatalog.Sand ||
                        m == MaterialIdCatalog.Clay || m == MaterialIdCatalog.Gravel)
                    {
                        if (sy > targetWy)
                        {
                            targetWy = sy;
                            sampleDugMat = m;
                        }
                    }
                    break;
                }
            }

            if (targetWy < 2) return false;

            // Ilkel Tas Kurek (SubId == 1) ile derin 2m+ katli temel kazilamaz; en fazla 1.0m sig kulube cukuru acar!
            if (active.SubId == 1 && targetWy <= Mathf.FloorToInt(rimSurfaceY) - 1)
            {
                _miningCtrl.LastFeedbackText = "🪨 İlkel Taş Kürek en fazla 1.0 m sığ temel kazabilir! 2-3 katlı derin temel için Demir Kürek gerekir.";
                return true;
            }

            int excavatedCells = 0;
            for (int ox = 0; ox <= 1; ox++)
            for (int oz = 0; oz <= 1; oz++)
            {
                int wx = baseWx + ox;
                int wz = baseWz + oz;
                int cx = wx >> 4, cz = wz >> 4;
                if (!_worldChunks.TryGetValue((cx, cz), out uint[]? vox) || vox == null) continue;
                int lx = wx - (cx << 4), lz = wz - (cz << 4);
                int vIdx = (targetWy << 8) | (lz << 4) | lx;
                byte m = VoxelBitUtility.GetMaterialId(vox[vIdx]);
                if (m != MaterialIdCatalog.Dirt && m != MaterialIdCatalog.Grass && m != MaterialIdCatalog.Sand &&
                    m != MaterialIdCatalog.Clay && m != MaterialIdCatalog.Gravel)
                {
                    continue;
                }

                vox[vIdx] = 0u;
                excavatedCells++;
                MarkChunkDirtyFlag((cx, cz), ChunkDirtyFlags.Terrain);
                _dirtyChunks.Add((cx, cz));
                if (lx <= 1) _dirtyChunks.Add((cx - 1, cz));
                if (lx >= 14) _dirtyChunks.Add((cx + 1, cz));
                if (lz <= 1) _dirtyChunks.Add((cx, cz - 1));
                if (lz >= 14) _dirtyChunks.Add((cx, cz + 1));
            }

            if (excavatedCells == 0) return false;

            RebuildAllDirtyChunks(forceImmediateAll: true);
            _rigidTimberBridge.OnTerrainVoxelChanged(baseWx, targetWy, baseWz, _worldChunks);
            if (_blueprintPlannerCtrl.DependencyDag.NodeCount > 0)
            {
                Vector3 excavatedPitPos = snappedToPlanPostHole
                    ? snappedPitBase
                    : new Vector3(baseWx + 0.5f, rimSurfaceY, baseWz + 0.5f);
                _blueprintPlannerCtrl.OnTerrainPitExcavated(excavatedPitPos, _worldChunks, _rigidTimberBridge);
            }

            InventoryItemKind harvestedKind = sampleDugMat == MaterialIdCatalog.Clay
                ? InventoryItemKind.ClayLump
                : InventoryItemKind.LooseDirtClod;
            _holsterCtrl.InventoryUi.TryAddHarvestedWorldItem(harvestedKind, 0, 2, _miningCtrl);

            int rimTopWy = targetWy;
            ReadOnlySpan<int> rimOff = stackalloc int[8] { -2, 0, 3, 0, 0, -2, 0, 3 };
            for (int r = 0; r < 4; r++)
            {
                int rwx = baseWx + rimOff[r * 2], rwz = baseWz + rimOff[r * 2 + 1];
                int rcx = rwx >> 4, rcz = rwz >> 4;
                if (!_worldChunks.TryGetValue((rcx, rcz), out uint[]? rvox) || rvox == null) continue;
                int rcol = ((rwz - (rcz << 4)) << 4) | (rwx - (rcx << 4));
                for (int sy = Mathf.Min(MaxEditableVoxelY, targetWy + 3); sy >= scanMinWy; sy--)
                {
                    byte rm = VoxelBitUtility.GetMaterialId(rvox[(sy << 8) | rcol]);
                    if (rm != MaterialIdCatalog.Air && rm != MaterialIdCatalog.FiniteWaterSurface && rm != MaterialIdCatalog.FiniteLavaSurface &&
                        !Stage1LogArchCartController.IsTreeOrVerticalObstacleVoxel(rvox[(sy << 8) | rcol]))
                    {
                        if (sy > rimTopWy) rimTopWy = sy;
                        break;
                    }
                }
            }

            float dugDepthM = Mathf.Max(1.0f, rimTopWy - (targetWy - 1));
            string depthAdvice = dugDepthM >= 1.8f
                ? "✅ 2-3 Katlı Ağır Ev için İDEAL 2.0m Derinlik! Şimdi 8.5m direği dik ve [E] ile Taş Kama göm!"
                : "🟡 1.0m Sığ Çukur (1 kat için yeterli; 2-3 katlı ev için 1 kez daha kaz -> 2.0m)!";
            _miningCtrl.LastFeedbackText = snappedToPlanPostHole
                ? $"🪏 PLAN DİREĞİ ÇUKURU ({dugDepthM:F1}m): {depthAdvice}"
                : $"🪏 Direk çukuru kazıldı (Derinlik: {dugDepthM:F1}m) — {depthAdvice}";
            return true;
        }

        private bool TryResolveHeldSoilBackfillMaterial(out byte soilMat)
        {
            soilMat = MaterialIdCatalog.Air;
            VisualInventorySlot active = _holsterCtrl.InventoryUi.GetActiveHotbarSlot();
            if (active.IsEmpty) return false;

            if (active.Kind == InventoryItemKind.LooseDirtClod)
            {
                soilMat = MaterialIdCatalog.Dirt;
                return true;
            }
            if (active.Kind == InventoryItemKind.ClayLump)
            {
                soilMat = MaterialIdCatalog.Clay;
                return true;
            }
            PhysicalItemArchetype arch = active.MapToPhysicalArchetype();
            if (arch == PhysicalItemArchetype.SandMound)
            {
                soilMat = MaterialIdCatalog.Sand;
                return true;
            }
            if (arch == PhysicalItemArchetype.ClayLump)
            {
                soilMat = MaterialIdCatalog.Clay;
                return true;
            }
            if (active.Kind == InventoryItemKind.VoxelBlock &&
                (active.SubId == MaterialIdCatalog.Dirt ||
                 active.SubId == MaterialIdCatalog.Grass ||
                 active.SubId == MaterialIdCatalog.Sand ||
                 active.SubId == MaterialIdCatalog.Clay ||
                 active.SubId == MaterialIdCatalog.Gravel))
            {
                soilMat = active.SubId;
                return true;
            }
            return false;
        }

        private bool TrySampleColumnSolidTopY(int wx, int wz, int maxSearchY, out int topSolidY)
        {
            topSolidY = 0;
            int cx = wx >= 0 ? (wx >> 4) : -(((-wx) + 15) >> 4);
            int cz = wz >= 0 ? (wz >> 4) : -(((-wz) + 15) >> 4);
            if (!_worldChunks.TryGetValue((cx, cz), out uint[]? voxels) || voxels == null) return false;
            int lx = wx - (cx << 4), lz = wz - (cz << 4);
            int startY = Mathf.Clamp(maxSearchY, 1, MaxEditableVoxelY - 1);
            for (int y = startY; y >= 1; y--)
            {
                byte mat = VoxelBitUtility.GetMaterialId(voxels[(y << 8) | (lz << 4) | lx]);
                if (mat != MaterialIdCatalog.Air && mat != MaterialIdCatalog.FiniteWaterSurface)
                {
                    topSolidY = y;
                    return true;
                }
            }
            return false;
        }

        private bool TryPeekVoxelMaterialAt(int wx, int wy, int wz, out byte matId)
        {
            matId = MaterialIdCatalog.Air;
            if (wy < 1 || wy >= MaxEditableVoxelY) return false;
            int cx = wx >= 0 ? (wx >> 4) : -(((-wx) + 15) >> 4);
            int cz = wz >= 0 ? (wz >> 4) : -(((-wz) + 15) >> 4);
            if (!_worldChunks.TryGetValue((cx, cz), out uint[]? voxels) || voxels == null) return false;
            int lx = wx - (cx << 4);
            int lz = wz - (cz << 4);
            matId = VoxelBitUtility.GetMaterialId(voxels[(wy << 8) | (lz << 4) | lx]);
            return true;
        }

        private void UpdateSoilVoxelPreviewGhost(bool uiBlocked, bool holdingSoilTerrainMode)
        {
            if (uiBlocked || !holdingSoilTerrainMode || !_miningCtrl.HasAimHit || _miningCtrl.AimHit.distance > 12.0f)
            {
                if (_soilVoxelGhostGo != null && _soilVoxelGhostGo.activeSelf)
                {
                    _soilVoxelGhostGo.SetActive(false);
                }
                return;
            }

            Vector3 placePt = _miningCtrl.AimHit.point + _miningCtrl.AimHit.normal * 0.52f;
            int wx = Mathf.FloorToInt(placePt.x);
            int wy = Mathf.Clamp(Mathf.FloorToInt(placePt.y), 1, MaxEditableVoxelY - 1);
            int wz = Mathf.FloorToInt(placePt.z);

            bool inRange = _miningCtrl.AimHit.distance <= 5.0f;
            bool outsideCapsule = Stage1PlayerMovementBridge.CanPlaceBlockOutsidePlayerCapsule(
                wx, wy, wz,
                transform.position.x, transform.position.y, transform.position.z,
                _movementBridge.MovementState.CapsuleHeightMeters);
            bool cellEmpty = TryPeekVoxelMaterialAt(wx, wy, wz, out byte exMat) &&
                             (exMat == MaterialIdCatalog.Air || exMat == MaterialIdCatalog.FiniteWaterSurface);
            bool isValid = inRange && outsideCapsule && cellEmpty;

            if (_soilVoxelGhostGo == null)
            {
                Shader? sh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default") ?? Shader.Find("Unlit/Color");
                if (sh == null) return;

                _soilVoxelGhostMat = new Material(sh);
                if (_soilVoxelGhostMat.HasProperty("_Surface")) _soilVoxelGhostMat.SetFloat("_Surface", 1f);
                if (_soilVoxelGhostMat.HasProperty("_Blend")) _soilVoxelGhostMat.SetFloat("_Blend", 0f);
                if (_soilVoxelGhostMat.HasProperty("_SrcBlend")) _soilVoxelGhostMat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                if (_soilVoxelGhostMat.HasProperty("_DstBlend")) _soilVoxelGhostMat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                if (_soilVoxelGhostMat.HasProperty("_ZWrite")) _soilVoxelGhostMat.SetInt("_ZWrite", 0);
                _soilVoxelGhostMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                _soilVoxelGhostMat.renderQueue = 3250;

                _soilVoxelGhostGo = new GameObject("SoilVoxelPlacementGhost");
                MeshFilter mf = _soilVoxelGhostGo.AddComponent<MeshFilter>();
                MeshRenderer mr = _soilVoxelGhostGo.AddComponent<MeshRenderer>();
                mr.sharedMaterial = _soilVoxelGhostMat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;

                var tris = new List<FacetedVoxelTriangle>(192);
                const float half = 0.502f;
                const float t = 0.028f;
                EmitSoilGhostBox(tris, new Vector3(-half, -half, -half), new Vector3(-half + t, half, -half + t));
                EmitSoilGhostBox(tris, new Vector3(half - t, -half, -half), new Vector3(half, half, -half + t));
                EmitSoilGhostBox(tris, new Vector3(-half, -half, half - t), new Vector3(-half + t, half, half));
                EmitSoilGhostBox(tris, new Vector3(half - t, -half, half - t), new Vector3(half, half, half));

                EmitSoilGhostBox(tris, new Vector3(-half, -half, -half), new Vector3(half, -half + t, -half + t));
                EmitSoilGhostBox(tris, new Vector3(-half, -half, half - t), new Vector3(half, -half + t, half));
                EmitSoilGhostBox(tris, new Vector3(-half, -half, -half), new Vector3(-half + t, -half + t, half));
                EmitSoilGhostBox(tris, new Vector3(half - t, -half, -half), new Vector3(half, -half + t, half));

                EmitSoilGhostBox(tris, new Vector3(-half, half - t, -half), new Vector3(half, half, -half + t));
                EmitSoilGhostBox(tris, new Vector3(-half, half - t, half - t), new Vector3(half, half, half));
                EmitSoilGhostBox(tris, new Vector3(-half, half - t, -half), new Vector3(-half + t, half, half));
                EmitSoilGhostBox(tris, new Vector3(half - t, half - t, -half), new Vector3(half, half, half));
                mf.sharedMesh = HybridSurfaceNetsAndShapeMesher.BuildUnityMeshZeroGc(tris, "Mesh_SoilVoxelGhost");
                _soilVoxelGhostHasColor = false;
            }

            if (_soilVoxelGhostMat != null && (!_soilVoxelGhostHasColor || _soilVoxelGhostLastValid != isValid))
            {
                Color col = isValid ? new Color(0.24f, 0.96f, 0.44f, 0.72f) : new Color(0.96f, 0.24f, 0.20f, 0.72f);
                _soilVoxelGhostMat.color = col;
                if (_soilVoxelGhostMat.HasProperty("_BaseColor")) _soilVoxelGhostMat.SetColor("_BaseColor", col);
                _soilVoxelGhostLastValid = isValid;
                _soilVoxelGhostHasColor = true;
            }

            _soilVoxelGhostGo.transform.SetPositionAndRotation(new Vector3(wx + 0.5f, wy + 0.5f, wz + 0.5f), Quaternion.identity);
            if (!_soilVoxelGhostGo.activeSelf)
            {
                _soilVoxelGhostGo.SetActive(true);
            }
        }

        private static void EmitSoilGhostBox(List<FacetedVoxelTriangle> dst, Vector3 min, Vector3 max)
        {
            EmitSoilGhostQuad(dst, new Vector3(min.x, min.y, min.z), new Vector3(min.x, max.y, min.z), new Vector3(max.x, max.y, min.z), new Vector3(max.x, min.y, min.z), Vector3.back);
            EmitSoilGhostQuad(dst, new Vector3(max.x, min.y, max.z), new Vector3(max.x, max.y, max.z), new Vector3(min.x, max.y, max.z), new Vector3(min.x, min.y, max.z), Vector3.forward);
            EmitSoilGhostQuad(dst, new Vector3(min.x, min.y, max.z), new Vector3(min.x, max.y, max.z), new Vector3(min.x, max.y, min.z), new Vector3(min.x, min.y, min.z), Vector3.left);
            EmitSoilGhostQuad(dst, new Vector3(max.x, min.y, min.z), new Vector3(max.x, max.y, min.z), new Vector3(max.x, max.y, max.z), new Vector3(max.x, min.y, max.z), Vector3.right);
            EmitSoilGhostQuad(dst, new Vector3(min.x, max.y, min.z), new Vector3(min.x, max.y, max.z), new Vector3(max.x, max.y, max.z), new Vector3(max.x, max.y, min.z), Vector3.up);
            EmitSoilGhostQuad(dst, new Vector3(min.x, min.y, max.z), new Vector3(min.x, min.y, min.z), new Vector3(max.x, min.y, min.z), new Vector3(max.x, min.y, max.z), Vector3.down);
        }

        private static void EmitSoilGhostQuad(List<FacetedVoxelTriangle> dst, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n)
        {
            var va = new SysVec3(a.x, a.y, a.z);
            var vb = new SysVec3(b.x, b.y, b.z);
            var vc = new SysVec3(c.x, c.y, c.z);
            var vd = new SysVec3(d.x, d.y, d.z);
            var vn = new SysVec3(n.x, n.y, n.z);
            dst.Add(new FacetedVoxelTriangle { V0 = va, V1 = vb, V2 = vc, Normal = vn, MaterialId = MaterialIdCatalog.Grass, FacetShade = 255, AmbientOcclusion = 255 });
            dst.Add(new FacetedVoxelTriangle { V0 = va, V1 = vc, V2 = vd, Normal = vn, MaterialId = MaterialIdCatalog.Grass, FacetShade = 255, AmbientOcclusion = 255 });
        }

        private bool TryPlaceCrystalImmuneSoilVoxelFromHand()
        {
            if (_soilPlacementMode == SoilPlacementMode.LooseClod) return false;
            if (!TryResolveHeldSoilBackfillMaterial(out byte soilMat))
            {
                return false;
            }
            if (!_miningCtrl.HasAimHit || _miningCtrl.AimHit.distance > 5.0f)
            {
                _miningCtrl.LastFeedbackText = "⚠️ Toprak koymak için 5.0m içinde bir zemine veya yüzeye nişan alın!";
                return true;
            }

            Vector3 placePt = _miningCtrl.AimHit.point + _miningCtrl.AimHit.normal * 0.52f;
            int wx = Mathf.FloorToInt(placePt.x);
            int wy = Mathf.Clamp(Mathf.FloorToInt(placePt.y), 1, MaxEditableVoxelY - 1);
            int wz = Mathf.FloorToInt(placePt.z);

            if (!Stage1PlayerMovementBridge.CanPlaceBlockOutsidePlayerCapsule(
                    wx, wy, wz,
                    transform.position.x, transform.position.y, transform.position.z,
                    _movementBridge.MovementState.CapsuleHeightMeters))
            {
                _miningCtrl.LastFeedbackText = "⚠️ Kendi ayağının altına/içine toprak koyamazsın — yarım adım geri çekilip hedef noktaya bak!";
                return true;
            }

            int cx = wx >= 0 ? (wx >> 4) : -(((-wx) + 15) >> 4);
            int cz = wz >= 0 ? (wz >> 4) : -(((-wz) + 15) >> 4);
            int lx = wx - (cx << 4), lz = wz - (cz << 4);
            if (!_worldChunks.TryGetValue((cx, cz), out uint[]? voxels) || voxels == null)
            {
                _miningCtrl.LastFeedbackText = "⚠️ Hedef bölge henüz yüklenmedi!";
                return true;
            }

            int idx = (wy << 8) | (lz << 4) | lx;
            byte existing = VoxelBitUtility.GetMaterialId(voxels[idx]);
            if (existing != MaterialIdCatalog.Air && existing != MaterialIdCatalog.FiniteWaterSurface)
            {
                _miningCtrl.LastFeedbackText = "⚠️ Hedef voksel zaten dolu — boş bir yüzeye nişan alın!";
                return true;
            }

            if (!_holsterCtrl.IsCreativeMode && !_holsterCtrl.InventoryUi.TryConsumeActiveHotbarSlot(1))
            {
                return true;
            }

            voxels[idx] = Stratocraft.Physics.RigidTimber.CrystalTerrainFlattenUtility.PackCrystalImmuneBackfillSoilVoxel(soilMat);
            MarkChunkDirtyFlag((cx, cz), ChunkDirtyFlags.Terrain);
            _dirtyChunks.Add((cx, cz));
            if (lx == 0) _dirtyChunks.Add((cx - 1, cz));
            if (lx == 15) _dirtyChunks.Add((cx + 1, cz));
            if (lz == 0) _dirtyChunks.Add((cx, cz - 1));
            if (lz == 15) _dirtyChunks.Add((cx, cz + 1));

            _rigidTimberBridge.OnTerrainVoxelChanged(wx, wy, wz, _worldChunks);
            string soilName = Stage1MatterCrystalAndMiningController.GetMaterialDisplayName(soilMat);
            _miningCtrl.LastFeedbackText = $"⛰️ {soilName} konuldu ([V Basılı Tut] Toprak Yığ / Serbest Topak)!";
            return true;
        }

        private void OnCaveAmbushTelegraphTriggered(
            Stratocraft.CreaturesAI.CreaturesAndBosses.CaveCreatureVariantKind variant,
            Vector3 worldCeilingPos,
            Vector3 playerPos)
        {
            _ = variant;
            _ = worldCeilingPos;
            _ = playerPos;
            if (!string.IsNullOrEmpty(_caveAcousticTelegraphCtrl.LastTelegraphStatusText))
            {
                _miningCtrl.LastFeedbackText = _caveAcousticTelegraphCtrl.LastTelegraphStatusText;
            }
        }

        private static void PopulateRegionStoreSeedBaseline(int worldSeed, int cx, int cz, uint[] outVoxels, ushort[] outFluids)
        {
            _ = worldSeed;
            StratocraftFloatingIslandWorldGen.PopulateVolumetricFloatingIslandChunkInto(cx, cz, outVoxels, outFluids);
        }

        private RegionFileStore CreateFreshSessionStreamingStore(string saveRoot, int worldSeed)
        {
            string sessionDir = Path.Combine(saveRoot, "session_streaming_v3");
            try
            {
                if (Directory.Exists(sessionDir))
                {
                    Directory.Delete(sessionDir, recursive: true);
                }
            }
            catch
            {
                // Eski gecici dizin kilitliyse yeni benzersiz oturum klasoru ac
                sessionDir = Path.Combine(saveRoot, $"session_streaming_v3_{DateTime.UtcNow.Ticks}");
            }

            return new RegionFileStore(
                sessionDir,
                _telemetryLogger,
                worldSeedForDelta: worldSeed,
                customBaselineGenerator: PopulateRegionStoreSeedBaseline);
        }

        private void InitializePersistenceAndTelemetry()
        {
            if (_regionStore != null && _persistencePipeline != null) return;
            string saveRoot = Path.Combine(Application.persistentDataPath, "StratocraftStage1Save");
            _telemetryLogger ??= new SqliteTelemetryLogger(saveRoot);
            // Manuel [F6]/[F9] kayit deposu (eski kayitlari korur, baslangicta otomatik ezmez)
            _regionStore = new RegionFileStore(
                saveRoot,
                _telemetryLogger,
                worldSeedForDelta: StratocraftFloatingIslandWorldGen.ActiveWorldSeed,
                customBaselineGenerator: PopulateRegionStoreSeedBaseline);
            // Oturum ici View-Cone otomatik unload/reload kalicilik boru hatti (taze acilis <1sn, sifir eski-kayit cakismasi!)
            _sessionStreamingStore = CreateFreshSessionStreamingStore(saveRoot, StratocraftFloatingIslandWorldGen.ActiveWorldSeed);
            _persistencePipeline = new ChunkPersistencePipeline(_sessionStreamingStore, _chunkDeltaLog);
        }

        [NonSerialized] private Texture2D? _suffocationBlockGrainTex;
        [NonSerialized] private GUIStyle? _suffocationBannerStyle;

        private Texture2D EnsureSuffocationBlockGrainTexture()
        {
            if (_suffocationBlockGrainTex != null) return _suffocationBlockGrainTex;

            const int size = 16;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, mipChain: false)
            {
                name = "ProceduralSuffocationBlockGrain16",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Repeat
            };

            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    uint h = (uint)(x * 374761393 + y * 668265263) ^ 0x5BD1E995u;
                    h ^= h >> 13;
                    h *= 1274126177u;
                    h ^= h >> 16;

                    // Minecraft tarzi piksel tanecik kontrast degeri (176..255 -> tamamen opak alpha = 255!)
                    byte lum = (byte)(180 + (h % 76u));
                    if (((x + y * 3) & 7) == 0) lum = (byte)Mathf.Max(148, lum - 28);
                    pixels[y * size + x] = new Color32(lum, lum, lum, 255);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(updateMipmaps: false, makeNoLongerReadable: true);
            _suffocationBlockGrainTex = tex;
            return tex;
        }

        private static Color ResolveSuffocationBlockOverlayColor(byte materialId)
        {
            return materialId switch
            {
                MaterialIdCatalog.Dirt or MaterialIdCatalog.Grass or MaterialIdCatalog.Clay or MaterialIdCatalog.LooseRubble
                    => new Color(0.38f, 0.24f, 0.13f, 1.0f), // Zengin kahverengi toprak dokusu
                MaterialIdCatalog.Sand or MaterialIdCatalog.ThatchTile
                    => new Color(0.72f, 0.61f, 0.38f, 1.0f), // Sicak kum dokusu
                MaterialIdCatalog.PackedIce
                    => new Color(0.56f, 0.76f, 0.90f, 1.0f), // Buzul mavisi
                MaterialIdCatalog.Marble or MaterialIdCatalog.QuartzGem or MaterialIdCatalog.BoneIvory
                    => new Color(0.78f, 0.77f, 0.74f, 1.0f), // Mermer / kuvars
                MaterialIdCatalog.Basalt or MaterialIdCatalog.Bedrock or MaterialIdCatalog.Coal or
                MaterialIdCatalog.NaturalObsidian or MaterialIdCatalog.ObsidianBrick
                    => new Color(0.18f, 0.17f, 0.21f, 1.0f), // Koyu bazalt / obsidyen
                MaterialIdCatalog.MagmaBlock or MaterialIdCatalog.CampfireBlock or MaterialIdCatalog.PrimitiveStoneKilnBlock
                    => new Color(0.56f, 0.21f, 0.09f, 1.0f), // Kor volkanik kaya
                MaterialIdCatalog.OakWood or MaterialIdCatalog.Ironwood or MaterialIdCatalog.SpiritWood or
                MaterialIdCatalog.YggdrasilBranch or MaterialIdCatalog.WoodPlank
                    => new Color(0.44f, 0.29f, 0.16f, 1.0f), // Ahsap / agac govdesi
                _ => new Color(0.39f, 0.40f, 0.42f, 1.0f)    // Kaya / maden tasi grisi
            };
        }

        private void DrawSolidBlockSuffocationOverlayOnGui()
        {
            float alpha = Mathf.Clamp01(_movementBridge.SuffocationOverlayAlpha01);
            if (alpha <= 0.001f) return;

            Color prevColor = GUI.color;
            Rect fullRect = new Rect(0f, 0f, Screen.width, Screen.height);
            Color blockTint = ResolveSuffocationBlockOverlayColor(_movementBridge.SuffocatingBlockMaterialId);

            // 1) %100 opak taban katman (dunya icindeki hicbir bosluk/ucgen arka yuzu ASLA gorunemez!)
            GUI.color = new Color(blockTint.r * 0.78f, blockTint.g * 0.78f, blockTint.b * 0.78f, alpha);
            GUI.DrawTexture(fullRect, Texture2D.whiteTexture);

            // 2) Minecraft tarzi keskin pikselli (16x16 Point) blok yuzey tanecik dokusu
            Texture2D grainTex = EnsureSuffocationBlockGrainTexture();
            GUI.color = new Color(blockTint.r, blockTint.g, blockTint.b, alpha);
            float tilesX = Mathf.Max(2f, Screen.width / 192f);
            float tilesY = Mathf.Max(2f, Screen.height / 192f);
            GUI.DrawTextureWithTexCoords(fullRect, grainTex, new Rect(0f, 0f, tilesX, tilesY));

            // 3) Kafa kati blok icinde bogulurken kirmizi hasar cercevesi ve net uyari etiketi
            if (_movementBridge.IsHeadSuffocatingInSolidBlock)
            {
                float pulse = 0.28f + 0.18f * Mathf.Abs(Mathf.Sin(Time.unscaledTime * 5.5f));
                float border = Mathf.Max(18f, Mathf.Min(Screen.width, Screen.height) * 0.035f);
                GUI.color = new Color(0.78f, 0.06f, 0.05f, pulse * alpha);
                GUI.DrawTexture(new Rect(0f, 0f, Screen.width, border), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(0f, Screen.height - border, Screen.width, border), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(0f, border, border, Screen.height - border * 2f), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(Screen.width - border, border, border, Screen.height - border * 2f), Texture2D.whiteTexture);

                if (_showAllHud)
                {
                    if (IsHudStyleBroken(_suffocationBannerStyle, requiresBackground: true))
                    {
                        _suffocationBannerStyle = new GUIStyle(GUI.skin.box)
                        {
                            alignment = TextAnchor.MiddleCenter,
                            fontSize = 15,
                            fontStyle = FontStyle.Bold,
                            normal = { textColor = new Color(1f, 0.88f, 0.76f, 1f) }
                        };
                    }
                    GUI.color = new Color(1f, 1f, 1f, alpha);
                    GUI.Box(
                        new Rect(Screen.width * 0.5f - 280f, Screen.height * 0.22f, 560f, 38f),
                        "⚠ BLOK İÇİNDE SIKIŞMA / BOĞULMA! (-6 CAN/sn) — Kazarak veya çıkıp nefes alın!",
                        _suffocationBannerStyle);
                }
            }

            GUI.color = prevColor;
        }

        private static bool IsHudStyleBroken(GUIStyle? style, bool requiresBackground, Texture2D? expectedBackground = null)
        {
            if (style == null) return true;
            Color tc = style.normal.textColor;
            if (tc.a < 0.05f || (tc.r + tc.g + tc.b) < 0.15f) return true;
            if (expectedBackground != null && style.normal.background != expectedBackground) return true;
            if (requiresBackground && style.normal.background == null) return true;
            return false;
        }

        private void EnsureHudSolidBackdropTextures()
        {
            if (_hudBackdropTex == null)
            {
                _hudBackdropTex = new Texture2D(1, 1, TextureFormat.RGBA32, false)
                {
                    name = "HudDarkBackdrop1x1",
                    hideFlags = HideFlags.HideAndDontSave
                };
                _hudBackdropTex.SetPixel(0, 0, new Color(0.04f, 0.06f, 0.10f, 0.80f));
                _hudBackdropTex.Apply(false, true);
            }
            if (_bleedCardTex == null)
            {
                _bleedCardTex = new Texture2D(1, 1, TextureFormat.RGBA32, false)
                {
                    name = "BleedCardBackdrop1x1",
                    hideFlags = HideFlags.HideAndDontSave
                };
                _bleedCardTex.SetPixel(0, 0, new Color(0.28f, 0.03f, 0.04f, 0.94f));
                _bleedCardTex.Apply(false, true);
            }
            if (_deathCardTex == null)
            {
                _deathCardTex = new Texture2D(1, 1, TextureFormat.RGBA32, false)
                {
                    name = "DeathCardBackdrop1x1",
                    hideFlags = HideFlags.HideAndDontSave
                };
                _deathCardTex.SetPixel(0, 0, new Color(0.10f, 0.03f, 0.04f, 0.96f));
                _deathCardTex.Apply(false, true);
            }
        }

        private void UpdateCachedCrosshairHudState()
        {
            bool hudVisible = !_isPlayerDeathScreenOpen && _showAllHud;
            bool mainPromptAllowed = hudVisible &&
                                     !_holsterCtrl.IsBackpackOpen &&
                                     !_escapeMenuCtrl.IsMenuOpen &&
                                     !_holsterCtrl.InventoryUi.IsCreativeCatalogOpen &&
                                     !_stoneKnappingCtrl.IsBusy &&
                                     !_recipeBookUi.IsOpen;
            bool weatherPromptAllowed = mainPromptAllowed;

            if (!mainPromptAllowed)
            {
                _cachedAimedDroppedWorldItemIdx = -1;
                _cachedAimedPlayerDroppedItemIdx = -1;
                _cachedAimedBushIdx = -1;
                if (_lastPromptKind != CrosshairPromptKind.None)
                {
                    _lastPromptKind = CrosshairPromptKind.None;
                    _lastPromptScalarA = int.MinValue;
                    _lastPromptHasGroundStone = false;
                    _lastPromptLabel = string.Empty;
                    _cachedInteractionPromptString = string.Empty;
                }
            }
            else if (_miningCtrl.HandScoopProgress01 > 0.02f)
            {
                _cachedAimedDroppedWorldItemIdx = -1;
                _cachedAimedPlayerDroppedItemIdx = -1;
                _cachedAimedBushIdx = -1;
                int scoopPct = Mathf.Clamp(Mathf.RoundToInt(_miningCtrl.HandScoopProgress01 * 100f), 0, 100);
                if (_lastPromptKind != CrosshairPromptKind.HandScoop || _lastPromptScalarA != scoopPct)
                {
                    _lastPromptKind = CrosshairPromptKind.HandScoop;
                    _lastPromptScalarA = scoopPct;
                    _lastPromptHasGroundStone = false;
                    _lastPromptLabel = string.Empty;
                    _cachedInteractionPromptString = $"🤲 Avuçla Toprak Kazılıyor: %{scoopPct} ([E] Basılı Tutun)";
                }
            }
            else
            {
                _cachedAimedDroppedWorldItemIdx = _miningCtrl.FindBestAimedDroppedWorldItemIndex(PlayerCamera, transform.position, 3.15f);
                _cachedAimedPlayerDroppedItemIdx = _cachedAimedDroppedWorldItemIdx < 0
                    ? _holsterCtrl.FindAimedPlayerDroppedItemIndex(PlayerCamera, transform.position, 3.15f)
                    : -1;
                bool hasGroundStone = _stoneKnappingCtrl.HasAimedGroundStone;

                if (_cachedAimedDroppedWorldItemIdx >= 0 &&
                    _miningCtrl.TryGetDroppedWorldItemLabel(_cachedAimedDroppedWorldItemIdx, out string dropLabel, out int dropCnt))
                {
                    _cachedAimedBushIdx = -1;
                    if (_lastPromptKind != CrosshairPromptKind.WorldDrop ||
                        _lastPromptScalarA != dropCnt ||
                        _lastPromptHasGroundStone != hasGroundStone ||
                        !string.Equals(_lastPromptLabel, dropLabel, StringComparison.Ordinal))
                    {
                        _lastPromptKind = CrosshairPromptKind.WorldDrop;
                        _lastPromptScalarA = dropCnt;
                        _lastPromptHasGroundStone = hasGroundStone;
                        _lastPromptLabel = dropLabel;
                        string baseTake = dropCnt > 1 ? $"[E] Al: {dropLabel} (x{dropCnt})" : $"[E] Al: {dropLabel}";
                        _cachedInteractionPromptString = hasGroundStone
                            ? $"🪨 [R] Çakmaktaşı ile Taşı Yont   |   {baseTake}"
                            : baseTake;
                    }
                }
                else if (_cachedAimedPlayerDroppedItemIdx >= 0 &&
                         _holsterCtrl.TryGetPlayerDroppedItemLabel(_cachedAimedPlayerDroppedItemIdx, out string pDropLabel, out int pDropCnt))
                {
                    _cachedAimedBushIdx = -1;
                    if (_lastPromptKind != CrosshairPromptKind.PlayerDrop ||
                        _lastPromptScalarA != pDropCnt ||
                        _lastPromptHasGroundStone != hasGroundStone ||
                        !string.Equals(_lastPromptLabel, pDropLabel, StringComparison.Ordinal))
                    {
                        _lastPromptKind = CrosshairPromptKind.PlayerDrop;
                        _lastPromptScalarA = pDropCnt;
                        _lastPromptHasGroundStone = hasGroundStone;
                        _lastPromptLabel = pDropLabel;
                        string baseTake = pDropCnt > 1 ? $"[E] Al: {pDropLabel} (x{pDropCnt})" : $"[E] Al: {pDropLabel}";
                        _cachedInteractionPromptString = hasGroundStone
                            ? $"🪨 [R] Çakmaktaşı ile Taşı Yont   |   {baseTake}"
                            : baseTake;
                    }
                }
                else
                {
                    _cachedAimedBushIdx = FindAimedUnharvestedBushIndex(2.75f);
                    if (_cachedAimedBushIdx >= 0)
                    {
                        WorldBushInstance b = _worldBushes[_cachedAimedBushIdx];
                        int bushVariant = b.HasBerries ? 1 : (b.IsDryDesert ? 2 : (b.IsSwampReed ? 3 : 0));
                        if (_lastPromptKind != CrosshairPromptKind.Bush || _lastPromptScalarA != bushVariant)
                        {
                            _lastPromptKind = CrosshairPromptKind.Bush;
                            _lastPromptScalarA = bushVariant;
                            _lastPromptHasGroundStone = false;
                            _lastPromptLabel = string.Empty;
                            _cachedInteractionPromptString = bushVariant switch
                            {
                                1 => PromptBushBerries,
                                2 => PromptBushDryDesert,
                                3 => PromptBushSwampReed,
                                _ => PromptBushWild
                            };
                        }
                    }
                    else if (hasGroundStone)
                    {
                        if (_lastPromptKind != CrosshairPromptKind.GroundStone)
                        {
                            _lastPromptKind = CrosshairPromptKind.GroundStone;
                            _lastPromptScalarA = 0;
                            _lastPromptHasGroundStone = true;
                            _lastPromptLabel = string.Empty;
                            _cachedInteractionPromptString = PromptKnapGroundStone;
                        }
                    }
                    else
                    {
                        bool showQuartzPrompt = false;
                        if (_miningCtrl.CurrentCrystalTier == 0)
                        {
                            int sel = _holsterCtrl.InventoryUi.SelectedHotbarIndex;
                            if (sel >= 0 && sel < Stage1VisualHotbarAndInventoryUi.HotbarSlotCount)
                            {
                                VisualInventorySlot hs = _holsterCtrl.InventoryUi.HotbarSlots[sel];
                                if ((hs.Kind == InventoryItemKind.OreChunk || hs.Kind == InventoryItemKind.VoxelBlock) &&
                                    hs.SubId == MaterialIdCatalog.QuartzGem && hs.Count > 0)
                                {
                                    showQuartzPrompt = true;
                                    int fed = _miningCtrl.FedAwakeningQuartzCount;
                                    if (_lastPromptKind != CrosshairPromptKind.QuartzFeed || _lastPromptScalarA != fed)
                                    {
                                        _lastPromptKind = CrosshairPromptKind.QuartzFeed;
                                        _lastPromptScalarA = fed;
                                        _lastPromptHasGroundStone = false;
                                        _lastPromptLabel = string.Empty;
                                        _cachedInteractionPromptString =
                                            $"[C / Sağ Tık] Madde Kristaline Kuvars Yedir ({fed}/{Stage1MatterCrystalAndMiningController.RequiredQuartzToAwaken})";
                                    }
                                }
                            }
                        }

                        if (!showQuartzPrompt && _lastPromptKind != CrosshairPromptKind.None)
                        {
                            _lastPromptKind = CrosshairPromptKind.None;
                            _lastPromptScalarA = int.MinValue;
                            _lastPromptHasGroundStone = false;
                            _lastPromptLabel = string.Empty;
                            _cachedInteractionPromptString = string.Empty;
                        }
                    }
                }
            }

            if (!weatherPromptAllowed)
            {
                _cachedAimedWeatherInstrumentIdx = -1;
                if (_lastWeatherMode != WeatherPromptMode.None)
                {
                    _lastWeatherMode = WeatherPromptMode.None;
                    _lastWeatherInstId = 0;
                    _lastWeatherKind = PrimitiveCraftOutputId.None;
                    _lastWeatherQ1 = int.MinValue;
                    _lastWeatherQ2 = int.MinValue;
                    _lastWeatherQ3 = int.MinValue;
                    _lastWeatherQ4 = int.MinValue;
                    _lastWeatherB1 = byte.MaxValue;
                    _lastWeatherC1 = '\0';
                    _lastWeatherS1 = string.Empty;
                    _lastWeatherS2 = string.Empty;
                    _cachedWeatherLine1 = string.Empty;
                    _cachedWeatherLine2 = string.Empty;
                }
            }
            else
            {
                _cachedAimedWeatherInstrumentIdx = FindAimedWeatherInstrumentIndex(3.6f);
                RefreshCachedWeatherInstrumentPrompt(_cachedAimedWeatherInstrumentIdx);
            }
        }

        private void RefreshCachedWeatherInstrumentPrompt(int aimedIdx)
        {
            if (aimedIdx >= 0)
            {
                PlacedWeatherInstrumentRecord rec = _placedWeatherInstruments.GetRecordAt(aimedIdx);
                int q1 = 0, q2 = 0, q3 = 0, q4 = 0;
                byte b1 = 0;
                char c1 = '\0';
                string s1 = string.Empty;
                string s2 = string.Empty;

                switch (rec.OutputKind)
                {
                    case PrimitiveCraftOutputId.WeatherBarometer:
                        q1 = Mathf.RoundToInt(rec.SeaLevelPressureHpa * 10f);
                        q2 = Mathf.RoundToInt(rec.StationPressureHpa * 10f);
                        q3 = Mathf.RoundToInt(rec.ThreeHourDeltaHpa * 10f);
                        c1 = rec.LastZambrettiLetter;
                        s1 = rec.LastZambrettiForecastLabel ?? string.Empty;
                        break;
                    case PrimitiveCraftOutputId.WeatherThermometer:
                        q1 = Mathf.RoundToInt(rec.CurrentTempCelsius * 10f);
                        q2 = Mathf.RoundToInt(rec.DailyMinTempCelsius * 10f);
                        q3 = Mathf.RoundToInt(rec.DailyMaxTempCelsius * 10f);
                        b1 = (byte)((rec.CurrentTempCelsius <= 0.0f ? 1 : 0) | (rec.CurrentTempCelsius >= 35.0f ? 2 : 0));
                        break;
                    case PrimitiveCraftOutputId.WeatherHygrometer:
                        q1 = Mathf.RoundToInt(rec.RelativeHumidity01 * 100f);
                        q2 = Mathf.RoundToInt(rec.DewPointCelsius * 10f);
                        q3 = Mathf.RoundToInt(rec.EstimatedCloudBaseWorldY);
                        q4 = Mathf.RoundToInt(rec.FogRisk01 * 100f);
                        break;
                    case PrimitiveCraftOutputId.WeatherWindVaneAnemometer:
                        q1 = Mathf.RoundToInt(rec.WindSpeedMps * 10f);
                        q2 = Mathf.RoundToInt(rec.WindFromDegrees);
                        b1 = rec.BeaufortScale;
                        s1 = rec.LastWindCompassFullName ?? string.Empty;
                        s2 = rec.LastBeaufortMaritimeLabel ?? string.Empty;
                        break;
                    case PrimitiveCraftOutputId.WeatherRainGauge:
                        q1 = Mathf.RoundToInt(rec.CurrentStormAccumulatedMm * 10f);
                        q2 = Mathf.RoundToInt(rec.Rolling24hAccumulatedMm * 10f);
                        b1 = (byte)(rec.HasOpenSkyAbove ? 1 : 0);
                        break;
                    default:
                        q1 = rec.InterceptedStrikeCount;
                        q2 = _currentPlayerAtmosphereCell.CapeJPerKg;
                        break;
                }

                if (_lastWeatherMode != WeatherPromptMode.Placed ||
                    _lastWeatherInstId != rec.InstanceId ||
                    _lastWeatherKind != rec.OutputKind ||
                    _lastWeatherQ1 != q1 ||
                    _lastWeatherQ2 != q2 ||
                    _lastWeatherQ3 != q3 ||
                    _lastWeatherQ4 != q4 ||
                    _lastWeatherB1 != b1 ||
                    _lastWeatherC1 != c1 ||
                    !string.Equals(_lastWeatherS1, s1, StringComparison.Ordinal) ||
                    !string.Equals(_lastWeatherS2, s2, StringComparison.Ordinal) ||
                    string.IsNullOrEmpty(_cachedWeatherLine1))
                {
                    _lastWeatherMode = WeatherPromptMode.Placed;
                    _lastWeatherInstId = rec.InstanceId;
                    _lastWeatherKind = rec.OutputKind;
                    _lastWeatherQ1 = q1;
                    _lastWeatherQ2 = q2;
                    _lastWeatherQ3 = q3;
                    _lastWeatherQ4 = q4;
                    _lastWeatherB1 = b1;
                    _lastWeatherC1 = c1;
                    _lastWeatherS1 = s1;
                    _lastWeatherS2 = s2;
                    FormatWeatherInstrumentHudText(in rec, out _cachedWeatherLine1, out _cachedWeatherLine2);
                }
                return;
            }

            if (_heldWeatherInstrumentForPlacement != PrimitiveCraftOutputId.None)
            {
                if (_lastWeatherMode != WeatherPromptMode.Held ||
                    _lastWeatherKind != _heldWeatherInstrumentForPlacement ||
                    string.IsNullOrEmpty(_cachedWeatherLine1))
                {
                    _lastWeatherMode = WeatherPromptMode.Held;
                    _lastWeatherInstId = 0;
                    _lastWeatherKind = _heldWeatherInstrumentForPlacement;
                    _lastWeatherQ1 = int.MinValue;
                    _lastWeatherQ2 = int.MinValue;
                    _lastWeatherQ3 = int.MinValue;
                    _lastWeatherQ4 = int.MinValue;
                    _lastWeatherB1 = byte.MaxValue;
                    _lastWeatherC1 = '\0';
                    _lastWeatherS1 = string.Empty;
                    _lastWeatherS2 = string.Empty;
                    _cachedWeatherLine1 = $"🔧 Elde Taşınan Alet: {GetWeatherInstrumentDisplayName(_heldWeatherInstrumentForPlacement)}";
                    _cachedWeatherLine2 = WeatherHeldLine2Text;
                }
                return;
            }

            if (_lastWeatherMode != WeatherPromptMode.None)
            {
                _lastWeatherMode = WeatherPromptMode.None;
                _lastWeatherInstId = 0;
                _lastWeatherKind = PrimitiveCraftOutputId.None;
                _lastWeatherQ1 = int.MinValue;
                _lastWeatherQ2 = int.MinValue;
                _lastWeatherQ3 = int.MinValue;
                _lastWeatherQ4 = int.MinValue;
                _lastWeatherB1 = byte.MaxValue;
                _lastWeatherC1 = '\0';
                _lastWeatherS1 = string.Empty;
                _lastWeatherS2 = string.Empty;
                _cachedWeatherLine1 = string.Empty;
                _cachedWeatherLine2 = string.Empty;
            }
        }

        private static readonly Color HudLeftTextColor = new(0.96f, 0.98f, 1.0f, 1.0f);
        private static readonly Color HudRightTextColor = new(0.95f, 0.98f, 1.0f, 1.0f);

        private void OnGUI()
        {
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            try
            {
                OnGUIInner();
            }
            finally
            {
                _profOnGuiThisFrameMs += (System.Diagnostics.Stopwatch.GetTimestamp() - t0) * ProfTicksToMs;
            }
        }

        private void OnGUIInner()
        {
            bool anyInteractiveModalOpen =
                _isPlayerDeathScreenOpen ||
                _unifiedRadialWheel.IsOpen ||
                _recipeBookUi.IsOpen ||
                _modStudioCtrl.IsOpen ||
                _escapeMenuCtrl.IsMenuOpen ||
                _holsterCtrl.InventoryUi.IsCreativeCatalogOpen ||
                _holsterCtrl.IsBackpackOpen ||
                _blueprintPlannerCtrl.IsDrawingModeActive ||
                (_architectSiteCamera != null && _architectSiteCamera.IsOverheadActive) ||
                (_blueprintPlannerCtrl.NodeCount > 0 && Cursor.lockState == CursorLockMode.None);
            if (!anyInteractiveModalOpen && Event.current != null && Event.current.type != EventType.Repaint)
            {
                return;
            }

            EnsureHudSolidBackdropTextures();
            GUI.color = Color.white;
            GUI.contentColor = Color.white;
            GUI.backgroundColor = Color.white;
            _saveAllChunksCached ??= SaveAllChunksToRegionStore;
            _loadAllChunksCached ??= LoadAllChunksFromRegionStore;
            DrawSolidBlockSuffocationOverlayOnGui();
            _underwaterCameraEffect.DrawUnderwaterScreenOverlayGui();

            // Faz A.4: Tam Olum & Yeniden Dogma Ekrani (F1/HUD gizli olsa dahi her zaman ustte gorunur!)
            if (_isPlayerDeathScreenOpen)
            {
                _cachedF3RightPanelBottomY = 0f;
                float dcx = Screen.width * 0.5f;
                float dcy = Screen.height * 0.5f;
                Color prevC = GUI.color;

                GUI.color = new Color(0.07f, 0.01f, 0.01f, 0.84f);
                GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture);

                if (IsHudStyleBroken(_deathTitleStyle, requiresBackground: false))
                {
                    _deathTitleStyle = new GUIStyle(GUI.skin.label)
                    {
                        fontSize = 26,
                        alignment = TextAnchor.MiddleCenter,
                        fontStyle = FontStyle.Bold,
                        normal = { textColor = new Color(1.0f, 0.28f, 0.26f, 1.0f) }
                    };
                }
                if (IsHudStyleBroken(_deathBodyStyle, requiresBackground: true, _deathCardTex))
                {
                    _deathBodyStyle = new GUIStyle(GUI.skin.box)
                    {
                        fontSize = 14,
                        alignment = TextAnchor.UpperCenter,
                        wordWrap = true,
                        padding = new RectOffset(18, 18, 56, 16),
                        normal = { textColor = new Color(0.96f, 0.94f, 0.92f, 1.0f), background = _deathCardTex }
                    };
                }

                float cardW = Mathf.Clamp(Screen.width * 0.52f, 380f, 520f);
                float cardH = 228f;
                Rect cardRect = new Rect(dcx - cardW * 0.5f, dcy - cardH * 0.5f, cardW, cardH);

                GUI.color = new Color(0.85f, 0.16f, 0.16f, 0.95f);
                GUI.DrawTexture(new Rect(cardRect.x - 2f, cardRect.y - 2f, cardRect.width + 4f, cardRect.height + 4f), Texture2D.whiteTexture);

                GUI.color = Color.white;
                string spawnInfo = _bedSpawnService.HasBedSpawn
                    ? $"Kayıtlı Yatak Noktası: ({_bedSpawnService.BedX}, {_bedSpawnService.BedY}, {_bedSpawnService.BedZ})"
                    : "Kayıtlı Yatak Yok (Dünya Başlangıç Noktasında Doğulacak)";
                GUI.Box(cardRect, $"Ölüm Sebebi: {_lastDeathReasonText}\n{spawnInfo}\n\n[Enter] veya [Space] ile hemen yeniden doğabilirsiniz.", _deathBodyStyle);
                GUI.Label(new Rect(cardRect.x, cardRect.y + 10f, cardRect.width, 38f), "☠️  ÖLDÜNÜZ  ☠️", _deathTitleStyle);

                GUI.color = new Color(0.28f, 0.90f, 0.45f, 1.0f);
                if (GUI.Button(new Rect(dcx - 165f, cardRect.yMax - 82f, 330f, 36f),
                    _bedSpawnService.HasBedSpawn ? "🛏️ YATAKTA YENİDEN DOĞ ([Enter])" : "🏠 BAŞLANGIÇTA YENİDEN DOĞ ([Enter])"))
                {
                    RespawnPlayerFromDeathScreen();
                }

                GUI.color = new Color(0.82f, 0.86f, 0.95f, 1.0f);
                if (GUI.Button(new Rect(dcx - 110f, cardRect.yMax - 40f, 220f, 28f), "⚙️ AYARLAR MENÜSÜ ([ESC])"))
                {
                    _escapeMenuCtrl.ToggleMenu();
                }

                GUI.color = prevC;
                _escapeMenuCtrl.DrawEscapeMenuOnGui(_creatureBridge, _miningCtrl, _saveAllChunksCached, _loadAllChunksCached);
                return;
            }

            if (!_showAllHud)
            {
                _cachedF3RightPanelBottomY = 0f;
                _escapeMenuCtrl.DrawEscapeMenuOnGui(_creatureBridge, _miningCtrl, _saveAllChunksCached, _loadAllChunksCached);
                return;
            }

            if (IsHudStyleBroken(_hudBoxStyle, requiresBackground: true, _hudBackdropTex))
            {
                _hudBoxStyle = new GUIStyle(GUI.skin.box)
                {
                    fontSize = 12,
                    alignment = TextAnchor.UpperLeft,
                    wordWrap = true,
                    padding = new RectOffset(8, 8, 6, 6),
                    normal = { textColor = HudLeftTextColor, background = _hudBackdropTex }
                };
            }
            if (IsHudStyleBroken(_crosshairStyle, requiresBackground: false))
            {
                _crosshairStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 18,
                    alignment = TextAnchor.MiddleCenter,
                    fontStyle = FontStyle.Bold,
                    normal = { textColor = new Color(0.9f, 0.95f, 1f, 0.9f) }
                };
            }
            if (IsHudStyleBroken(_tooltipStyle, requiresBackground: true))
            {
                _tooltipStyle = new GUIStyle(GUI.skin.box)
                {
                    fontSize = 12,
                    alignment = TextAnchor.MiddleCenter,
                    fontStyle = FontStyle.Bold,
                    normal = { textColor = new Color(1f, 0.92f, 0.45f, 1f), background = GUI.skin.box.normal.background ?? _hudBackdropTex }
                };
            }
            if (IsHudStyleBroken(_hotbarStyle, requiresBackground: true))
            {
                _hotbarStyle = new GUIStyle(GUI.skin.box)
                {
                    fontSize = 13,
                    alignment = TextAnchor.MiddleCenter,
                    fontStyle = FontStyle.Bold,
                    normal = { textColor = new Color(0.75f, 1f, 0.85f, 1f), background = GUI.skin.box.normal.background ?? _hudBackdropTex }
                };
            }

            float cx = Screen.width * 0.5f, cy = Screen.height * 0.5f;
            float nowUnscaled = Time.unscaledTime;
            bool refreshPeriodicStrings = nowUnscaled >= _nextHudStringRefreshTime;
            if (refreshPeriodicStrings)
            {
                _nextHudStringRefreshTime = nowUnscaled + 0.10f;
            }

            bool isArchitectOverhead = _architectSiteCamera != null && _architectSiteCamera.IsOverheadActive;
            bool isArchitectPlannerHud = isArchitectOverhead || (_blueprintPlannerCtrl != null && _blueprintPlannerCtrl.IsDrawingModeActive);
            if (!isArchitectPlannerHud && !_holsterCtrl.IsBackpackOpen && !_escapeMenuCtrl.IsMenuOpen && !_holsterCtrl.InventoryUi.IsCreativeCatalogOpen && !_stoneKnappingCtrl.IsBusy && !_recipeBookUi.IsOpen)
            {
                string reticle;
                if (_miningCtrl.IsCrystalActive)
                {
                    reticle = "◎";
                }
                else if (_combatBridge.IsChamberingOrSwinging)
                {
                    int edgePct = Mathf.Clamp(Mathf.RoundToInt(_combatBridge.EdgeAlignment01 * 100f), 0, 100);
                    if (edgePct != _lastReticleEdgePct)
                    {
                        _lastReticleEdgePct = edgePct;
                        _cachedSwingReticleString = $"✦ ({edgePct}%)";
                    }
                    reticle = _cachedSwingReticleString;
                }
                else
                {
                    reticle = "+";
                }
                GUI.Label(new Rect(cx - 45f, cy - 15f, 90f, 30f), reticle, _crosshairStyle);

                if (IsHudStyleBroken(_interactionPromptStyle, requiresBackground: false))
                {
                    _interactionPromptStyle = new GUIStyle(GUI.skin.label)
                    {
                        alignment = TextAnchor.UpperCenter,
                        fontSize = 13,
                        fontStyle = FontStyle.Bold,
                        normal = { textColor = new Color(0.96f, 0.94f, 0.72f, 0.96f) }
                    };
                }

                if (!string.IsNullOrEmpty(_cachedInteractionPromptString))
                {
                    GUI.Label(new Rect(cx - 260f, cy + 18f, 520f, 28f), _cachedInteractionPromptString, _interactionPromptStyle);
                }

                if (_logArchCartCtrl.TryPeekActiveCartHoldHud(out float cartHold01, out string cartHoldLabel) && cartHold01 > 0.01f)
                {
                    const float barW = 210f;
                    const float barH = 12f;
                    float barX = cx - barW * 0.5f;
                    float barY = cy + 28f;
                    Color prevHudCol = GUI.color;
                    GUI.color = new Color(0.08f, 0.09f, 0.12f, 0.88f);
                    GUI.DrawTexture(new Rect(barX - 2f, barY - 2f, barW + 4f, barH + 4f), Texture2D.whiteTexture);
                    GUI.color = new Color(0.95f, 0.72f, 0.20f, 0.96f);
                    GUI.DrawTexture(new Rect(barX, barY, barW * Mathf.Clamp01(cartHold01), barH), Texture2D.whiteTexture);
                    GUI.color = prevHudCol;
                    if (!string.IsNullOrEmpty(cartHoldLabel))
                    {
                        GUI.Label(new Rect(cx - 180f, barY + barH + 2f, 360f, 24f), cartHoldLabel, _interactionPromptStyle);
                    }
                }

                if (refreshPeriodicStrings)
                {
                    UnityEngine.Camera? wsCam = PlayerCamera != null ? PlayerCamera : UnityEngine.Camera.main;
                    Vector3 camP = wsCam != null ? wsCam.transform.position : transform.position + Vector3.up * 1.65f;
                    Vector3 camF = wsCam != null ? wsCam.transform.forward : transform.forward;
                    _wsHudVisible = _timberInteriorCtrl.TryBuildCrosshairOrProximityPrompt(
                        transform.position, camP, camF, _holsterCtrl, _windmillCtrl.GetMaxOmegaNear(transform.position, 14.0f),
                        out _wsHudTitle, out _wsHudDetail, out _wsHudControls);
                }

                if (_wsHudVisible && !_unifiedRadialWheel.IsOpen)
                {
                    if (IsHudStyleBroken(_wsHudBoxStyle, requiresBackground: true, _hudBackdropTex))
                    {
                        _wsHudBoxStyle = new GUIStyle(GUI.skin.box)
                        {
                            normal = { background = _hudBackdropTex }
                        };
                    }
                    if (IsHudStyleBroken(_wsHudTitleStyle, requiresBackground: false))
                    {
                        _wsHudTitleStyle = new GUIStyle(GUI.skin.label)
                        {
                            alignment = TextAnchor.MiddleCenter,
                            fontSize = 13,
                            fontStyle = FontStyle.Bold,
                            normal = { textColor = new Color(1.0f, 0.88f, 0.45f, 1.0f) }
                        };
                    }
                    if (IsHudStyleBroken(_wsHudDetailStyle, requiresBackground: false))
                    {
                        _wsHudDetailStyle = new GUIStyle(GUI.skin.label)
                        {
                            alignment = TextAnchor.MiddleCenter,
                            fontSize = 12,
                            normal = { textColor = new Color(0.95f, 0.96f, 0.98f, 0.98f) }
                        };
                    }
                    if (IsHudStyleBroken(_wsHudCtrlStyle, requiresBackground: false))
                    {
                        _wsHudCtrlStyle = new GUIStyle(GUI.skin.label)
                        {
                            alignment = TextAnchor.MiddleCenter,
                            fontSize = 11,
                            fontStyle = FontStyle.Bold,
                            normal = { textColor = new Color(0.55f, 0.92f, 1.0f, 0.98f) }
                        };
                    }

                    const float wsW = 640f;
                    const float wsH = 74f;
                    float wsX = cx - wsW * 0.5f;
                    float wsY = Mathf.Max(cy + 48f, Screen.height - 230f);
                    GUI.Box(new Rect(wsX, wsY, wsW, wsH), GUIContent.none, _wsHudBoxStyle);
                    GUI.Label(new Rect(wsX + 8f, wsY + 4f, wsW - 16f, 22f), _wsHudTitle, _wsHudTitleStyle);
                    GUI.Label(new Rect(wsX + 8f, wsY + 26f, wsW - 16f, 20f), _wsHudDetail, _wsHudDetailStyle);
                    GUI.Label(new Rect(wsX + 8f, wsY + 48f, wsW - 16f, 20f), _wsHudControls, _wsHudCtrlStyle);
                }
            }

            if (!_showDebugHudText)
            {
                _cachedF3RightPanelBottomY = 0f;
            }

            // Paket 1: Minecraft/ARK Tarzi 9'lu Kare Hotbar + 24-Slot Envanter ([I]/Tab) + 16-Slot Sandik ([E]) + Canli Vitals HUD Barlari
            if (!isArchitectPlannerHud)
            {
                _applySelectedHotbarSlotCached ??= ApplySelectedHotbarSlotCallback;
                _holsterCtrl.InventoryUi.DrawHotbarAndInventoryOnGui(
                    _holsterCtrl.IsBackpackOpen,
                    _miningCtrl,
                    _combatBridge,
                    _applySelectedHotbarSlotCached,
                    currentHp: _movementBridge.Vitals.CurrentHp,
                    maxHp: _movementBridge.Vitals.MaxHp,
                    stamina: _movementBridge.Vitals.Stamina,
                    maxStamina: _movementBridge.Vitals.MaxStamina,
                    isExhaustedLock: _movementBridge.MovementState.IsExhaustedStaminaLock != 0,
                    lungOxygenPercent: _movementBridge.Vitals.LungOxygenPercent,
                    isSubmerged: _movementBridge.Vitals.SubmergedDepthMeters > 0.1f,
                    coreBodyTemp: _movementBridge.Vitals.CoreBodyTempCelsius,
                    showDebugHints: _showDebugHudText,
                    isCreativeMode: _holsterCtrl.IsCreativeMode,
                    hungerKcal: _movementBridge.Vitals.HungerKcal,
                    thirstHydration: _movementBridge.Vitals.ThirstHydration,
                    f3RightPanelBottomY: _cachedF3RightPanelBottomY);
            }

            // Faz A.4: BleedOutCrawl kenar kirmizi vinyeti ve F3'ten tamamen ayri alt-orta uyari karti
            if (!_holsterCtrl.IsCreativeMode && _movementBridge.Vitals.IsDownedBleedOut && !_isPlayerDeathScreenOpen)
            {
                Color prevC = GUI.color;
                float pulse = 0.22f + 0.14f * Mathf.Abs(Mathf.Sin(Time.unscaledTime * 3.8f));
                GUI.color = new Color(0.85f, 0.04f, 0.04f, pulse);
                GUI.DrawTexture(new Rect(0f, 0f, Screen.width, 16f), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(0f, Screen.height - 16f, Screen.width, 16f), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(0f, 0f, 16f, Screen.height), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(Screen.width - 16f, 0f, 16f, Screen.height), Texture2D.whiteTexture);

                if (IsHudStyleBroken(_bleedCardStyle, requiresBackground: true, _bleedCardTex))
                {
                    _bleedCardStyle = new GUIStyle(GUI.skin.box)
                    {
                        fontSize = 13,
                        alignment = TextAnchor.UpperCenter,
                        fontStyle = FontStyle.Bold,
                        wordWrap = true,
                        padding = new RectOffset(12, 12, 8, 8),
                        normal = { textColor = new Color(1.0f, 0.92f, 0.88f, 1.0f), background = _bleedCardTex }
                    };
                }

                float bw = Mathf.Clamp(Screen.width * 0.56f, 380f, 540f);
                float bh = 74f;
                float by = Mathf.Max(220f, Screen.height - 216f);
                Rect bleedRect = new Rect(cx - bw * 0.5f, by, bw, bh);

                GUI.color = new Color(1.0f, 0.20f, 0.20f, 0.95f);
                GUI.DrawTexture(new Rect(bleedRect.x - 2f, bleedRect.y - 2f, bleedRect.width + 4f, bleedRect.height + 4f), Texture2D.whiteTexture);
                GUI.color = Color.white;
                int bleedTenths = Mathf.Max(0, Mathf.RoundToInt(_movementBridge.Vitals.BleedOutTimerSeconds * 10f));
                if (bleedTenths != _lastBleedOutTenths || string.IsNullOrEmpty(_cachedBleedOutBoxText))
                {
                    _lastBleedOutTenths = bleedTenths;
                    _cachedBleedOutBoxText =
                        $"🩸 AĞIR YARALISINIZ — KAN KAYBI: {bleedTenths * 0.1f:0.0} sn\n" +
                        "Bandaj kullanarak ayağa kalkın veya [R] tuşu ile hemen pes edin!";
                }
                GUI.Box(bleedRect, _cachedBleedOutBoxText, _bleedCardStyle);
                GUI.color = new Color(1.0f, 0.36f, 0.32f, 1.0f);
                if (GUI.Button(new Rect(cx - 115f, bleedRect.yMax - 26f, 230f, 22f), "☠️ [R] PES ET (ÖLÜM EKRANI)"))
                {
                    _movementBridge.Vitals.BleedOutTimerSeconds = 0.0f;
                    _lastDeathReasonText = "Pes Edildi (Kan Kaybı)";
                    _isPlayerDeathScreenOpen = true;
                    Cursor.lockState = CursorLockMode.None;
                    Cursor.visible = true;
                }
                GUI.color = prevC;
            }

            if (_isBodyInspectMode && PlayerCamera != null)
            {
                DrawDiegeticBodyInspectionOverlayGui(cx);
            }

            if (_holsterCtrl.IsCreativeMode && !isArchitectPlannerHud)
            {
                GUI.Box(
                    new Rect(cx - 275f, 8f, 550f, 24f),
                    _movementBridge.IsCreativeFlying ? CreativeBannerFlyingText : CreativeBannerWalkingText,
                    _tooltipStyle);
            }
            if (_holsterCtrl.InventoryUi.IsCreativeCatalogOpen)
            {
                _holsterCtrl.InventoryUi.DrawCreativeCatalogGUI(Screen.width, Screen.height, _miningCtrl);
            }

            if (_stoneKnappingCtrl.IsBusy || _stoneKnappingCtrl.HasVisibleToast)
            {
                _stoneKnappingCtrl.DrawOnGui(_miningCtrl, _holsterCtrl, _combatBridge);
            }

            bool hudInteractionBlocked = isArchitectPlannerHud ||
                                         _holsterCtrl.IsBackpackOpen ||
                                         _escapeMenuCtrl.IsMenuOpen ||
                                         _holsterCtrl.InventoryUi.IsCreativeCatalogOpen ||
                                         _stoneKnappingCtrl.IsBusy ||
                                         _recipeBookUi.IsOpen;
            _campfireCtrl.DrawCrosshairPromptGui(
                PlayerCamera, transform.position, _showAllHud, hudInteractionBlocked, _holsterCtrl, _looseBuildSystem);
            _bloomeryCtrl.DrawCrosshairPromptGui(
                PlayerCamera, transform.position, AnvilTransform, _showAllHud, hudInteractionBlocked);
            _wheelbarrowCtrl.DrawCrosshairPromptGui(
                PlayerCamera, transform.position, _showAllHud, hudInteractionBlocked);
            _windmillCtrl.DrawGui(
                _showAllHud && !hudInteractionBlocked, PlayerCamera, transform);
            DrawWeatherInstrumentCrosshairPromptGui(_showAllHud, hudInteractionBlocked);
            if (!string.IsNullOrEmpty(_lastTimberPreviewHudHint) && !_isPlayerDeathScreenOpen && !_escapeMenuCtrl.IsMenuOpen && !hudInteractionBlocked)
            {
                float bw = Mathf.Min(Screen.width - 40f, 920f);
                GUI.Box(new Rect((Screen.width - bw) * 0.5f, 118f, bw, 30f), _lastTimberPreviewHudHint);
            }
            bool modalOverlayBlocksPlannerHud = _holsterCtrl.IsBackpackOpen ||
                                              _holsterCtrl.InventoryUi.IsCreativeCatalogOpen ||
                                              _stoneKnappingCtrl.IsBusy ||
                                              _recipeBookUi.IsOpen;
            if (!_isPlayerDeathScreenOpen && !_escapeMenuCtrl.IsMenuOpen && _showAllHud && !modalOverlayBlocksPlannerHud)
            {
                _blueprintPlannerCtrl?.DrawBlueprintStabilityHud(_architectSiteCamera, PlayerCamera);
            }
            if (!isArchitectPlannerHud)
            {
                DrawTimeScaleBadgeAndCalendarHudGui(_showAllHud, hudInteractionBlocked, refreshPeriodicStrings);
            }

            if (_showDebugHudText)
            {
                _feedbackArenaBridge.DrawCombatFeedbackAndArenaHud(PlayerCamera);
            }

            if (_combatBridge.StatusBannerHighlightTimer > 0f &&
                !hudInteractionBlocked &&
                _holsterCtrl.ActiveHolsterSlot == 1)
            {
                if (refreshPeriodicStrings || string.IsNullOrEmpty(_cachedSwordBannerString))
                {
                    int wIdx = (int)_combatBridge.ActiveWeaponArchetype + 1;
                    int sIdx = (int)_combatBridge.ActiveMartialStance + 1;
                    _combatBridge.EvaluateWeaponStanceCompatibility(
                        _rigAnimator.PlayerLeftArmSevered, out float spdM, out float dmgM, out _, out bool misM);
                    string compatStr = misM
                        ? "UYUMSUZ (Agir Silah Cezasi!)"
                        : $"Hiz {spdM:0.00}x | Hasar {dmgM:0.00}x";
                    string specialSummary = Stage1DirectionalCombatBridge.GetStanceSpecialAbilitySummary(_combatBridge.ActiveMartialStance);
                    _cachedSwordBannerString =
                        $"[1/F8] KILIC ({wIdx}/4): {_combatBridge.GetWeaponDisplayName()} | [G] STIL ({sIdx}/4): {_combatBridge.GetStanceDisplayName()} ({compatStr})\n" +
                        $"Ozel Yetenek: {specialSummary}";
                }
                GUI.Box(new Rect(cx - 420f, Screen.height - 174f, 840f, 44f), _cachedSwordBannerString, _tooltipStyle);
            }

            ref var st = ref _movementBridge.MovementState;
            ref var vt = ref _movementBridge.Vitals;

            // Usume (Hipotermi < 36.2C veya Ortam < 0C) ve Asiri Isinma (Hipertermi > 37.8C veya Ortam > 38C) Gorsel Uyari Cizimi
            bool isFreezingAlert = Stage1GameSettings.EnableEnvironmentalEffects && (vt.CoreBodyTempCelsius < 36.2f || _ambientTempCelsius <= 0.0f);
            bool isOverheatAlert = Stage1GameSettings.EnableEnvironmentalEffects && (vt.CoreBodyTempCelsius > 37.8f || _ambientTempCelsius >= 38.0f);
            if (_showDebugHudText && (isFreezingAlert || isOverheatAlert))
            {
                if (_thermalAlertStyle == null || _thermalAlertStyle.normal.background == null)
                {
                    _thermalAlertStyle = new GUIStyle(GUI.skin.box)
                    {
                        fontSize = 13,
                        alignment = TextAnchor.MiddleCenter,
                        fontStyle = FontStyle.Bold,
                        normal = { textColor = new Color(0.75f, 0.96f, 1.0f, 1.0f), background = GUI.skin.box.normal.background ?? _hudBackdropTex }
                    };
                }
                byte alertKind = isFreezingAlert ? (byte)1 : (byte)2;
                int coreTenths = Mathf.RoundToInt(vt.CoreBodyTempCelsius * 10f);
                int ambTenths = Mathf.RoundToInt(_ambientTempCelsius * 10f);
                if (alertKind != _lastThermalAlertKind ||
                    coreTenths != _lastThermalCoreTenths ||
                    ambTenths != _lastThermalAmbTenths ||
                    string.IsNullOrEmpty(_cachedThermalAlertText))
                {
                    _lastThermalAlertKind = alertKind;
                    _lastThermalCoreTenths = coreTenths;
                    _lastThermalAmbTenths = ambTenths;
                    _cachedThermalAlertText = isFreezingAlert
                        ? $"❄ HİPOTERMİ! Vücut: {coreTenths * 0.1f:0.0}°C | Ortam: {ambTenths * 0.1f:0.0}°C ([ESC]/[F11])"
                        : $"🔥 HİPERTERMİ! Vücut: {coreTenths * 0.1f:0.0}°C | Ortam: {ambTenths * 0.1f:0.0}°C (Su/[ESC])";
                }

                Color prevColor = GUI.color;
                float alertW = Mathf.Min(Screen.width - 24f, 580f);
                float alertY = _miningCtrl.IsCrystalActive ? Screen.height - 230f : Screen.height - 178f;
                if (isFreezingAlert)
                {
                    GUI.color = new Color(0.28f, 0.72f, 1.0f, 0.25f);
                    GUI.DrawTexture(new Rect(0f, 0f, Screen.width, 10f), Texture2D.whiteTexture);
                    GUI.DrawTexture(new Rect(0f, Screen.height - 10f, Screen.width, 10f), Texture2D.whiteTexture);
                    GUI.DrawTexture(new Rect(0f, 0f, 10f, Screen.height), Texture2D.whiteTexture);
                    GUI.DrawTexture(new Rect(Screen.width - 10f, 0f, 10f, Screen.height), Texture2D.whiteTexture);
                    GUI.color = new Color(0.65f, 0.92f, 1.0f, 1.0f);
                    _thermalAlertStyle.normal.textColor = new Color(0.75f, 0.96f, 1.0f, 1.0f);
                    GUI.Box(new Rect(cx - alertW * 0.5f, alertY, alertW, 26f), _cachedThermalAlertText, _thermalAlertStyle);
                }
                else
                {
                    GUI.color = new Color(1.0f, 0.35f, 0.08f, 0.25f);
                    GUI.DrawTexture(new Rect(0f, 0f, Screen.width, 10f), Texture2D.whiteTexture);
                    GUI.DrawTexture(new Rect(0f, Screen.height - 10f, Screen.width, 10f), Texture2D.whiteTexture);
                    GUI.DrawTexture(new Rect(0f, 0f, 10f, Screen.height), Texture2D.whiteTexture);
                    GUI.DrawTexture(new Rect(Screen.width - 10f, 0f, 10f, Screen.height), Texture2D.whiteTexture);
                    GUI.color = new Color(1.0f, 0.78f, 0.35f, 1.0f);
                    _thermalAlertStyle.normal.textColor = new Color(1.0f, 0.85f, 0.45f, 1.0f);
                    GUI.Box(new Rect(cx - alertW * 0.5f, alertY, alertW, 26f), _cachedThermalAlertText, _thermalAlertStyle);
                }
                GUI.color = prevColor;
            }

            if (_showDebugHudText)
            {
                int hudFontSz = Screen.width < 1080 ? 11 : 12;
                if (IsHudStyleBroken(_hudRightBoxStyle, requiresBackground: true, _hudBackdropTex))
                {
                    _hudRightBoxStyle = new GUIStyle(GUI.skin.box)
                    {
                        fontSize = hudFontSz,
                        alignment = TextAnchor.UpperRight,
                        wordWrap = true,
                        normal = { textColor = HudRightTextColor, background = _hudBackdropTex },
                        padding = new RectOffset(8, 8, 6, 6)
                    };
                }
                _hudBoxStyle!.fontSize = hudFontSz;
                _hudBoxStyle.normal.background = _hudBackdropTex;
                _hudBoxStyle.normal.textColor = HudLeftTextColor;
                _hudRightBoxStyle!.fontSize = hudFontSz;
                _hudRightBoxStyle.normal.background = _hudBackdropTex;
                _hudRightBoxStyle.normal.textColor = HudRightTextColor;

                if (refreshPeriodicStrings || string.IsNullOrEmpty(_cachedMainHudString))
                {
                    int fps = Mathf.Clamp(Mathf.RoundToInt(1.0f / Mathf.Max(0.001f, Time.smoothDeltaTime)), 1, 999);
                    Vector3 pos = transform.position;
                    int pCx = Mathf.FloorToInt(pos.x / 16f);
                    int pCz = Mathf.FloorToInt(pos.z / 16f);
                    float normYaw = Mathf.Repeat(_cameraYaw, 360f);
                    string compass = normYaw switch
                    {
                        >= 315f or < 45f => "Kuzey (+Z)",
                        >= 45f and < 135f => "Dogu (+X)",
                        >= 135f and < 225f => "Guney (-Z)",
                        _ => "Bati (-X)"
                    };
                    string biomeLabel = StratocraftFloatingIslandWorldGen.GetBiomeDisplayName(pos.x, pos.z);

                    // SOL-UST KUTU (Minecraft F3 Sol Sutun: FPS, XYZ, Chunk, Yon, Biyom, Hareket, Takvim, 3B Ruzgar, Kar, Degirmen & Giysi clo)
                    var gear = _holsterCtrl.InventoryUi.LastThermalGearSummary;
                    string windmillSummary = _windmillCtrl.ActiveWindmillCount > 0
                        ? $"{_windmillCtrl.ActiveWindmillCount} aktif ({_windmillCtrl.GetWindmillState(0).LastMechanicalPowerWatts:0}W)"
                        : "0 aktif ([T]->[5])";
                    PrecipitationKind hudPrecipKind = (_currentPlayerAtmosphereCell.ActiveKind == PrecipitationKind.Snow && _ambientTempCelsius > 3.0f)
                        ? (_currentPlayerAtmosphereCell.SurfacePrecipMmPerHour > 0.1f ? PrecipitationKind.Rain : PrecipitationKind.None)
                        : _currentPlayerAtmosphereCell.ActiveKind;
                    _cachedMainHudString =
                        $"Stratocraft (Paket 4B) | {fps} FPS | Seed: {StratocraftFloatingIslandWorldGen.ActiveWorldSeed}\n" +
                        $"XYZ: {pos.x:0.0} / {pos.y:0.0} / {pos.z:0.0}  [Chunk: {pCx}, {pCz}]\n" +
                        $"Yon: {compass} ({normYaw:0}°) | Kamera: {(_isFirstPersonMode ? "FPS" : "TPS")} [F5]\n" +
                        $"{biomeLabel} | Hava: {_ambientTempCelsius:0.0}°C | WindChill: {_thermalSystem.EffectiveWindChillCelsius:0.0}°C (Vucut: {vt.CoreBodyTempCelsius:0.0}°C)\n" +
                        $"Giysi: {_thermalSystem.TotalEffectiveClo:0.00} clo | Kopru: -{_thermalSystem.ThermalBridgePenaltyWatts:0}W | Islak: %{gear.AverageWetness01 * 100f:0} | Tok: %{vt.HungerKcal / 25f:0} | Su: %{vt.ThirstHydration:0}\n" +
                        $"{_cachedCalendarHudLine} | Basinc: {_currentPlayerAtmosphereCell.StationPressureHpa:0.0} hPa | Faz: {hudPrecipKind} ({_currentPlayerAtmosphereCell.SurfacePrecipMmPerHour:0.0} mm/s)\n" +
                        $"Atmosfer: Buhar {_currentAtmosphereTelemetry.EvaporationMmPerHour:0.00} mm/s | Nem %{_currentAtmosphereTelemetry.RelativeHumidity01 * 100f:0} | Bulut %{_currentAtmosphereTelemetry.CloudCover01 * 100f:0} (Y:{_lastCloudVisualBaseY:0}-{_lastCloudVisualTopY:0}m) | ENSO: {_currentAtmosphereTelemetry.EnsoPhaseLabel} ({_currentAtmosphereTelemetry.EnsoTeAnomalyK:+0.00;-0.00;0.00}K)\n" +
                        $"Ruzgar 3B: {_currentPlayerLocalWind3D.SpeedMps:0.0} m/s (Bft {_currentWindBeaufortScale}, Siper: %{(1f - _currentPlayerLocalWind3D.UpwindExposure01) * 100f:0}, Bora: +{_currentPlayerLocalWind3D.InstantGustBonusMps:0.0})\n" +
                        $"Kar SWE: {_lastPlayerSnowColumnSweMm:0} mm ({_snowSystem.ActiveSnowChunkCount} chunk) | Degirmen: {windmillSummary} | Su a={_fluidSubTickAlpha01:0.00} ({_fluidKinematicsPool.LeasedCount}/{ActiveChunkFluidKinematicsPool.HardMaxSlices})\n" +
                        $"Chunk: {VisibleChunkCount}/{_worldChunks.Count} (Menzil: {ActiveChunkRadius}) | Hareket: {st.Stance} ({st.CurrentSpeedMetersPerSec:0.0} m/s)";

                    // SAG-UST KUTU (Minecraft F3 Sag Sutun: Hedef Blok + Yogunluk/Hasar/Mesafe, Silah/Stil, Kristal, Kisa Tuslar)
                    string targetLine = _miningCtrl.HasAimHit
                        ? $"Hedef: {_miningCtrl.AimVoxelCoord.x},{_miningCtrl.AimVoxelCoord.y},{_miningCtrl.AimVoxelCoord.z} {Stage1MatterCrystalAndMiningController.GetMaterialDisplayName(_miningCtrl.AimMaterialId)} (Y:{_miningCtrl.AimDensity} H:{_miningCtrl.AimDamageState}/15) [{_miningCtrl.AimHit.distance:0.0}m]"
                        : "Hedef Blok: Yok";
                    string crystalLine = $"Kristal [C]: {(_miningCtrl.IsCrystalActive ? "ACIK" : "KAPALI")} | Secili [Shift+B]: {Stage1MatterCrystalAndMiningController.GetMaterialDisplayName(_miningCtrl.SelectedMaterialId)} | [B] Rehber";
                    string combatLine = $"Silah [F8]: {_combatBridge.GetWeaponDisplayName()} | Stil [G]: {_combatBridge.GetStanceDisplayName()}";
                    string paket4CLine =
                        $"4C ViewCone:{(Stage1GameSettings.EnableViewConeChunkStreaming ? "ACIK" : "KARE")} ({_worldChunks.Count} veri) | " +
                        $"Hidroloji:{_worldHydrologyLedger.OccupiedCellCount} | Delta:{_chunkDeltaLog.PendingDeltaEntryCount} | " +
                        $"LRU:{(_persistencePipeline != null ? _persistencePipeline.HotRecordCount : 0)}";
                    _cachedRightHudString =
                        $"{targetLine}\n" +
                        $"{combatLine}\n" +
                        $"{crystalLine}\n" +
                        $"{_creatureBridge.NearestCreatureHudSummary}\n" +
                        $"{paket4CLine}\n" +
                        $"[F3] Gizle | [Shift+F11] Hava/Kar/Tipi | [HOME] Dalga-A Log | [ESC] Ayarlar";
                    _mainHudGuiContent.text = _cachedMainHudString;
                    _rightHudGuiContent.text = _cachedRightHudString;
                }

                float f3TopY = _holsterCtrl.IsCreativeMode ? 62f : 34f;
                if (_showAllHud && !hudInteractionBlocked)
                {
                    bool hasTimeScaleBadge = Stage1GameSettings.TimeScaleMultiplier > 1.01f;
                    bool hasWaveABadge = WaveADeepDiagnosticProbe.Enabled;
                    if (hasWaveABadge)
                    {
                        f3TopY = _holsterCtrl.IsCreativeMode
                            ? (hasTimeScaleBadge ? 112f : 88f)
                            : (hasTimeScaleBadge ? 84f : 60f);
                    }
                    else if (hasTimeScaleBadge)
                    {
                        f3TopY = _holsterCtrl.IsCreativeMode ? 88f : 60f;
                    }
                }
                float availW = Mathf.Max(500f, Screen.width - 36f);
                float leftW = Mathf.Clamp(availW * 0.54f, 260f, 510f);
                float rightW = Mathf.Clamp(availW * 0.44f, 220f, 420f);
                if (leftW + rightW + 16f > availW)
                {
                    float scale = (availW - 16f) / (leftW + rightW);
                    leftW *= scale;
                    rightW *= scale;
                }
                if (!ReferenceEquals(_lastCalcLeftHudStr, _mainHudGuiContent.text) ||
                    Mathf.Abs(_lastCalcLeftHudW - leftW) > 0.5f ||
                    _lastCalcLeftHudFontSz != _hudBoxStyle.fontSize)
                {
                    _lastCalcLeftHudStr = _mainHudGuiContent.text;
                    _lastCalcLeftHudW = leftW;
                    _lastCalcLeftHudFontSz = _hudBoxStyle.fontSize;
                    _cachedLeftHudHeight = Mathf.Max(148f, _hudBoxStyle.CalcHeight(_mainHudGuiContent, leftW) + 6f);
                }
                if (!ReferenceEquals(_lastCalcRightHudStr, _rightHudGuiContent.text) ||
                    Mathf.Abs(_lastCalcRightHudW - rightW) > 0.5f ||
                    _lastCalcRightHudFontSz != _hudRightBoxStyle.fontSize)
                {
                    _lastCalcRightHudStr = _rightHudGuiContent.text;
                    _lastCalcRightHudW = rightW;
                    _lastCalcRightHudFontSz = _hudRightBoxStyle.fontSize;
                    _cachedRightHudHeight = Mathf.Max(104f, _hudRightBoxStyle.CalcHeight(_rightHudGuiContent, rightW) + 6f);
                }
                float leftH = _cachedLeftHudHeight;
                float rightH = _cachedRightHudHeight;
                _cachedF3RightPanelBottomY = f3TopY + rightH;
                GUI.Box(new Rect(10f, f3TopY, leftW, leftH), _mainHudGuiContent, _hudBoxStyle);
                GUI.Box(new Rect(Screen.width - rightW - 10f, f3TopY, rightW, rightH), _rightHudGuiContent, _hudRightBoxStyle);
            }
            else
            {
                _cachedF3RightPanelBottomY = 0f;
            }

            _unifiedRadialWheel.DrawOnGui(Screen.width, Screen.height);
            _recipeBookUi.DrawOnGui(Screen.width, Screen.height);
            _modStudioCtrl.DrawOnGui(Screen.width, Screen.height);
            _escapeMenuCtrl.DrawEscapeMenuOnGui(_creatureBridge, _miningCtrl, _saveAllChunksCached, _loadAllChunksCached);
        }

        private void StepBodyInspectionCameraAndInput(float dt)
        {
            if (PlayerCamera == null) return;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            // Sag tik surukleyerek kendi 3B bedeninin etrafinda serbestce don!
            if (Input.GetMouseButton(1))
            {
                _bodyInspectOrbitYawOffset += Input.GetAxis("Mouse X") * 4.5f;
            }

            float orbitWorldYaw = transform.eulerAngles.y + _bodyInspectOrbitYawOffset;
            Quaternion orbitQ = Quaternion.Euler(10f, orbitWorldYaw, 0f);
            Vector3 lookTarget = transform.position + Vector3.up * 1.08f;
            Vector3 desiredCamPos = lookTarget - (orbitQ * Vector3.forward) * 1.92f + Vector3.up * 0.16f;
            PlayerCamera.transform.position = Vector3.Lerp(PlayerCamera.transform.position, desiredCamPos, Mathf.Clamp01(dt * 12f));
            PlayerCamera.transform.rotation = Quaternion.Slerp(
                PlayerCamera.transform.rotation,
                Quaternion.LookRotation((lookTarget - PlayerCamera.transform.position).normalized, Vector3.up),
                Mathf.Clamp01(dt * 14f));

            // Fare altindaki en yakin 3B vucut bolgesini (0:Baslik, 1:Gogusluk, 2:Kolcak, 3:Dizlik) belirle
            Vector2 mouseGui = new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y);
            int bestSlot = -1;
            float bestDistPx = 76f;
            for (int s = 0; s < Stage1VisualHotbarAndInventoryUi.ArmorSlotCount; s++)
            {
                Vector3 wp = _rigAnimator.GetBodyArmorZoneWorldPosition(transform, s);
                Vector3 sp = PlayerCamera.WorldToScreenPoint(wp);
                if (sp.z <= 0.1f) continue;
                Vector2 guiPt = new Vector2(sp.x, Screen.height - sp.y);
                float d = Vector2.Distance(mouseGui, guiPt);
                if (d < bestDistPx)
                {
                    bestDistPx = d;
                    bestSlot = s;
                }
            }
            _hoveredBodyArmorSlot = bestSlot;

            // Dogrudan 3B vucut parcasina Sol Tik: Giyili zirhi cikar veya eldeki uygun zirhi tak!
            if (_hoveredBodyArmorSlot >= 0 && Input.GetMouseButtonDown(0))
            {
                ref VisualInventorySlot equipped = ref _holsterCtrl.InventoryUi.EquippedArmorSlots[_hoveredBodyArmorSlot];
                if (!equipped.IsEmpty)
                {
                    if (_holsterCtrl.InventoryUi.TryUnequipArmor(_hoveredBodyArmorSlot, out VisualInventorySlot removed))
                    {
                        _holsterCtrl.InventoryUi.TryAddHarvestedWorldItem(
                            removed.Kind, removed.SubId, 1, _miningCtrl, removed.ShapeDna, autoEquipIfHandEmpty: false);
                        _holsterCtrl.InventoryUi.SyncEquippedArmorToVitals(ref _movementBridge.Vitals);
                        _rigAnimator.SyncEquipped3DArmorVisuals(in _movementBridge.Vitals, _isFirstPersonMode, _isBodyInspectMode, SharedVoxelMaterial, armorGlbMeshResolver: ResolveArmorSlotGlbMeshCached);
                        _miningCtrl.LastFeedbackText =
                            $"🧥 ÇIKARILDI: {Stage1VisualHotbarAndInventoryUi.GetArmorSlotName(_hoveredBodyArmorSlot)} çantaya/kemere alındı!";
                    }
                }
                else
                {
                    VisualInventorySlot held = _holsterCtrl.InventoryUi.GetActiveHotbarSlot();
                    if (!held.IsEmpty &&
                        Stage1VisualHotbarAndInventoryUi.GetArmorSlotIndexForItemKind(held.Kind) == _hoveredBodyArmorSlot &&
                        _holsterCtrl.InventoryUi.TryEquipActiveHotbarArmor(ref _movementBridge.Vitals, out string equipMsg))
                    {
                        _rigAnimator.SyncEquipped3DArmorVisuals(in _movementBridge.Vitals, _isFirstPersonMode, _isBodyInspectMode, SharedVoxelMaterial, armorGlbMeshResolver: ResolveArmorSlotGlbMeshCached);
                        _miningCtrl.LastFeedbackText = equipMsg;
                    }
                    else
                    {
                        _miningCtrl.LastFeedbackText =
                            $"ℹ️ {Stage1VisualHotbarAndInventoryUi.GetArmorSlotName(_hoveredBodyArmorSlot)} bölgesi boş — giymek için bu bölgenin zırhını eline alıp [Sağ Tık] yap veya burada tıkla.";
                    }
                }
            }
        }

        private void DrawDiegeticBodyInspectionOverlayGui(float cx)
        {
            if (PlayerCamera == null) return;
            VisualInventorySlot held = _holsterCtrl.InventoryUi.GetActiveHotbarSlot();
            int heldArmorTarget = !held.IsEmpty ? Stage1VisualHotbarAndInventoryUi.GetArmorSlotIndexForItemKind(held.Kind) : -1;

            Color prevC = GUI.color;
            for (int s = 0; s < Stage1VisualHotbarAndInventoryUi.ArmorSlotCount; s++)
            {
                Vector3 wp = _rigAnimator.GetBodyArmorZoneWorldPosition(transform, s);
                Vector3 sp = PlayerCamera.WorldToScreenPoint(wp);
                if (sp.z <= 0.1f) continue;

                float gx = sp.x;
                float gy = Screen.height - sp.y;
                VisualInventorySlot eq = _holsterCtrl.InventoryUi.EquippedArmorSlots[s];
                bool isHovered = _hoveredBodyArmorSlot == s;
                bool canEquipHere = eq.IsEmpty && heldArmorTarget == s;

                // Dogrudan 3B zırh/beden parcasinin yanina kucuk dokunsal nokta + etiket (sifir kutu menu!)
                GUI.color = !eq.IsEmpty
                    ? (isHovered ? new Color(1.0f, 0.45f, 0.35f, 0.98f) : new Color(0.45f, 0.88f, 1.0f, 0.92f))
                    : (canEquipHere ? new Color(0.35f, 0.96f, 0.48f, 0.98f) : new Color(0.75f, 0.78f, 0.84f, 0.72f));
                GUI.DrawTexture(new Rect(gx - 5f, gy - 5f, 10f, 10f), Texture2D.whiteTexture);

                string slotName = Stage1VisualHotbarAndInventoryUi.GetArmorSlotName(s);
                string tag = !eq.IsEmpty
                    ? (isHovered ? $"🛡️ {slotName}: T{eq.SubId}  [Sol Tık: ÇIKAR]" : $"🛡️ {slotName}: T{eq.SubId}")
                    : (canEquipHere ? $"+ {slotName}: Boş  [Sol Tık: TAK]" : $"{slotName}: Boş");

                float offsetX = (s == 0 || s == 2) ? 14f : -198f;
                GUI.color = Color.white;
                GUI.Box(new Rect(Mathf.Clamp(gx + offsetX, 8f, Screen.width - 196f), Mathf.Clamp(gy - 12f, 38f, Screen.height - 150f), 188f, 24f), tag, _hudBoxStyle);
            }

            GUI.color = new Color(0.95f, 0.92f, 0.70f, 0.96f);
            float hintW = Mathf.Min(Screen.width - 24f, 680f);
            GUI.Box(
                new Rect(cx - hintW * 0.5f, 38f, hintW, 26f),
                "🧍 CANLI 3B BEDEN İNCELEME [U] (Menüsüz) — Zırhın üstüne [Sol Tık]: Çıkar/Tak | [Sağ Tık Sürükle]: Etrafında Dön | [U / ESC]: Çık",
                _hudBoxStyle);
            GUI.color = prevC;
        }

        // ============================================================================================================
        // PAKET 4A: GUNES TAKVIMI, ZAMAN AKIS HIZI (1x..600x), FIZIKSEL ATMOSFER, HIDROLOJI VE 5 METEOROLOJI ALETI
        // ============================================================================================================

        private void HandleTimeScaleHotkeyStep(int stepDirection, bool resetToOne)
        {
            bool canModify = SpatialAoiAndSwarmNetSystem.CanModifyTimeScale(
                Stage1GameSettings.ActiveNetworkTopology,
                Stage1GameSettings.IsLocalServerOrHostAuthority);

            if (!canModify)
            {
                _miningCtrl.LastFeedbackText =
                    "🔒 İstemci modunda Zaman Akış Hızı değiştirilemez (Salt-Okunur — Sunucu/Host yetkisi gerekir).";
                return;
            }

            float nextScale = resetToOne
                ? 1.0f
                : SolarCalendarAndTimeScaleSystem.StepTimeScaleHotkeyStep(Stage1GameSettings.TimeScaleMultiplier, stepDirection);
            Stage1GameSettings.SetTimeScaleMultiplier(nextScale);
            Stage1GameSettings.SaveToPrefs();

            _miningCtrl.LastFeedbackText = resetToOne
                ? "⏱️ Zaman Akış Hızı 1x (Gerçek Zamanlı: 1 Gün = 60 Dk) olarak sıfırlandı."
                : $"⏩ Zaman Akış Hızı: {Stage1GameSettings.TimeScaleMultiplier:0}x ([ Azalt | ] Artır | Backspace: 1x)";
        }

        private void StepSimulation(double worldTimeSeconds, float gameDeltaSeconds)
        {
            _regionalAtmosphereSystem.StepAtmosphere(worldTimeSeconds, gameDeltaSeconds);
        }

        private void InitializeAtmosphereHydrologyAndWeatherInstruments()
        {
            // Yaratici katalog [Tab] -> "Hava Aletleri" sekmesi: secilen alet ele alinir, [Sag Tik] ile yerlestirilir.
            _recipeBookPreviewRenderer.Initialize(SharedVoxelMaterial, _campfireCtrl, _bloomeryCtrl, _wheelbarrowCtrl);
            _recipeBookUi.PreviewRenderer = _recipeBookPreviewRenderer;
            _recipeBookUi.OnBlueprintToolAction = actionId =>
            {
                if (actionId == 99)
                {
                    _blueprintPlannerCtrl.ClearAllNodes(keepUndoHistory: true);
                    _miningCtrl.LastFeedbackText = "🗑️ Tüm ev planı temizlendi.";
                }
                else if (actionId == 30)
                {
                    _timberPreviewCtrl.SetAxeAutoAssist(true);
                    _blueprintPlannerCtrl.TryAutoPlanGableRoofOverStandingPosts(transform.position, _rigidTimberBridge, _worldChunks, out string autoRoofMsg);
                    _miningCtrl.LastFeedbackText = autoRoofMsg;
                }
                else if (actionId == 31)
                {
                    _timberPreviewCtrl.SetAxeAutoAssist(true);
                    _blueprintPlannerCtrl.TryAutoPlanHipRoofOverStandingPosts(transform.position, _rigidTimberBridge, _worldChunks, out string hipRoofMsg);
                    _miningCtrl.LastFeedbackText = hipRoofMsg;
                }
                else if (actionId == 98)
                {
                    _blueprintPlannerCtrl.ExitDrawingMode();
                    _miningCtrl.LastFeedbackText = "📐 Plan çiziminden çıkıldı — plan dünyada rehber olarak kalır.";
                }
                else if (actionId >= 10 && actionId <= 12)
                {
                    _blueprintPlannerCtrl.SetStoryIndex(actionId - 10, _miningCtrl);
                }
                else
                {
                    BlueprintDrawTool tool = actionId switch
                    {
                        1 => BlueprintDrawTool.RectangleRoom,
                        2 => BlueprintDrawTool.FloorDeckArea,
                        3 => BlueprintDrawTool.GableRoofArea,
                        4 => BlueprintDrawTool.DoorOrWindowCut,
                        5 => BlueprintDrawTool.DoorOrWindowCut,
                        6 => BlueprintDrawTool.HipRoofArea,
                        7 => BlueprintDrawTool.AutoHouseShell,
                        _ => BlueprintDrawTool.WallLine
                    };
                    _blueprintPlannerCtrl.OpenDrawingWithTool(tool, -1, windowCut: actionId == 5, _miningCtrl);
                }
            };
            _recipeBookUi.OnSiteOrFixtureAction = (kind, validateCluster) =>
            {
                if (validateCluster)
                {
                    _timberPreviewCtrl.TryValidateGroundClusterAndStartAssembly(kind, PlayerCamera, transform, _looseBuildSystem, out string valMsg);
                    _miningCtrl.LastFeedbackText = valMsg;
                }
                else
                {
                    float yawDeg = PlayerCamera != null ? PlayerCamera.transform.eulerAngles.y : transform.eulerAngles.y;
                    _looseBuildSystem.CancelActiveBuildPlacement(_holsterCtrl, miningCtrl: _miningCtrl, emptyHotbarSelectionIfHammer: false);
                    _timberPreviewCtrl.StartToolPreview(kind, yawDeg, out string prevMsg);
                    _miningCtrl.LastFeedbackText = prevMsg;
                }
            };
            _recipeBookUi.OnValidateMindClusterAction = bp =>
            {
                Vector3 fwdFlat = PlayerCamera != null
                    ? new Vector3(PlayerCamera.transform.forward.x, 0f, PlayerCamera.transform.forward.z).normalized
                    : transform.forward;
                Vector3 probe = _miningCtrl.HasAimHit && _miningCtrl.AimHit.distance <= 3.6f
                    ? _miningCtrl.AimHit.point
                    : (transform.position + fwdFlat * 1.65f);
                Span<int> matched = stackalloc int[64];
                MindValidationResult res = MindStructureClusterValidator.ValidateCluster(
                    bp,
                    new System.Numerics.Vector3(probe.x, probe.y, probe.z),
                    _looseBuildSystem.SnapshotPointCloud(),
                    matched);
                if (!res.IsValid)
                {
                    _miningCtrl.LastFeedbackText = res.FeedbackMessage;
                    return;
                }

                uint stId = _nextValidatedStationId++;
                _looseBuildSystem.BindPartsToStation(matched.Slice(0, Math.Min(res.MatchedPartCount, matched.Length)), stId);
                switch (bp)
                {
                    case MindStructureBlueprintId.Campfire:
                        _campfireCtrl.RegisterUnlitCampfire(stId, in res, SharedVoxelMaterial);
                        break;
                    case MindStructureBlueprintId.CharcoalPit:
                        _bloomeryCtrl.RegisterCharcoalPit(stId, in res, _looseBuildSystem, SharedVoxelMaterial);
                        break;
                    case MindStructureBlueprintId.BloomeryFurnace:
                        _bloomeryCtrl.RegisterBloomeryFurnace(stId, in res, _looseBuildSystem, SharedVoxelMaterial);
                        break;
                    case MindStructureBlueprintId.WoodenWheelbarrow:
                        _wheelbarrowCtrl.RegisterWheelbarrowStation(stId, in res, _looseBuildSystem, SharedVoxelMaterial);
                        break;
                    case MindStructureBlueprintId.Windmill:
                        _windmillCtrl.RegisterWindmillStation(stId, in res, _looseBuildSystem, SharedVoxelMaterial);
                        break;
                }
                _miningCtrl.LastFeedbackText = res.FeedbackMessage;
            };
            _recipeBookUi.OnSelectSawhorseRecipeAction = recIdx =>
            {
                _timberInteriorCtrl.SetSawhorseRecipeNear(transform.position, recIdx, out string sMsg);
                _miningCtrl.LastFeedbackText = sMsg;
            };
            _recipeBookUi.OnOpenAdvanced9SchoolMenuAction = () =>
            {
                _recipeBookUi.OpenHub(1);
            };
            _recipeBookUi.OnBuildArchitecturalStationAction = HandleBuildArchitecturalStation;
            _holsterCtrl.InventoryUi.OnCreativeWeatherInstrumentRequested = GrantCreativeWeatherInstrumentForPlacement;
            _holsterCtrl.InventoryUi.RecipePreviewTextureProvider = id => _recipeBookPreviewRenderer.GetWeatherInstrumentPreview(id);

            if (_directionalSunLight == null)
            {
                var lights = FindObjectsByType<Light>(FindObjectsInactive.Exclude);
                for (int i = 0; i < lights.Length; i++)
                {
                    if (lights[i] != null && lights[i].type == LightType.Directional)
                    {
                        _directionalSunLight = lights[i];
                        break;
                    }
                }
            }

            // DUZELTME: Sahnede yonlu isik yoksa (Stage1 sahnesi yalnizca ortam isigiyla aydinlaniyordu ->
            // "gunes yok, gece-gunduz yok") calisma zamaninda Gunes/Ay isigini olustur.
            if (_directionalSunLight == null)
            {
                GameObject sunGo = new GameObject("00_Paket4A_Sun_And_Moon_DirectionalLight");
                sunGo.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
                Light sun = sunGo.AddComponent<Light>();
                sun.type = LightType.Directional;
                sun.color = new Color(1.0f, 0.96f, 0.90f);
                sun.intensity = 1.2f;
                sun.shadows = LightShadows.Soft;
                sun.shadowStrength = 0.75f;
                sun.shadowBias = 0.04f;
                sun.shadowNormalBias = 0.35f;
                _directionalSunLight = sun;
            }

            if (RenderSettings.sun == null && _directionalSunLight != null)
            {
                RenderSettings.sun = _directionalSunLight;
            }

            _openSkyCampfireRainState = CampfireSimulationLogic.CreateUnlitStation(
                9001u,
                new System.Numerics.Vector3(transform.position.x, transform.position.y, transform.position.z),
                transform.position.y,
                1.0f,
                hasStoneRing: true);
            _openSkyBloomeryRainState = BloomeryThermodynamicsSystem.CreateBloomeryFurnace(
                9002u,
                new System.Numerics.Vector3(transform.position.x, transform.position.y, transform.position.z),
                transform.position.y,
                hasTuyere: true,
                hasBellows: true,
                hasCrucible: false);

            // Acik su varili / kazan yagmur dolumu testi ve simulasyonu icin baslangic kayitlari (0 B GC)
            int baseWx = Mathf.RoundToInt(transform.position.x) + 3;
            int baseWz = Mathf.RoundToInt(transform.position.z) + 2;
            int baseWy = Mathf.RoundToInt(StratocraftFloatingIslandWorldGen.SampleIslandTopSurfaceY(baseWx, baseWz));
            _openRainContainersScratch[0] = new OpenRainContainerRecord
            {
                WorldX = baseWx,
                WorldY = baseWy,
                WorldZ = baseWz,
                ApertureAreaM2 = 1.0f,
                MaxCapacityLiters = 100.0f,
                StoredWaterLiters = 5.0f,
                IsSaltWater = false
            };
            _openRainContainersScratch[1] = new OpenRainContainerRecord
            {
                WorldX = baseWx + 1,
                WorldY = baseWy,
                WorldZ = baseWz,
                ApertureAreaM2 = 1.25f,
                MaxCapacityLiters = 150.0f,
                StoredWaterLiters = 12.0f,
                IsSaltWater = false
            };
            _activeOpenContainerCount = 2;

            _currentSolarEphem = SolarCalendarAndTimeScaleSystem.EvaluateSolarEphem(_totalSimulatedGameSeconds);
            _regionalAtmosphereSystem.RecenterAroundWorldXZ(transform.position.x, transform.position.z);
            _currentPlayerAtmosphereCell = _regionalAtmosphereSystem.SampleBilinearAtWorldXZ(transform.position.x, transform.position.z);

            EnsureDefaultWeatherObservatoryPlaced();
        }

        private void EnsureDefaultWeatherObservatoryPlaced()
        {
            if (_placedWeatherInstruments.Count > 0) return;

            if (_weatherInstrumentsContainer == null)
            {
                GameObject? existing = GameObject.Find("06_Faz4A_MeteorologyInstruments_And_LightningRods");
                if (existing == null) existing = new GameObject("06_Faz4A_MeteorologyInstruments_And_LightningRods");
                _weatherInstrumentsContainer = existing.transform;
            }

            Vector3 baseAnchor = AnvilTransform != null
                ? AnvilTransform.position + new Vector3(2.4f, 0f, -1.6f)
                : new Vector3(2.8f, StratocraftFloatingIslandWorldGen.DefaultSurfaceBaseY, -3.5f);

            PrimitiveCraftOutputId[] defaultInstruments =
            {
                PrimitiveCraftOutputId.WeatherBarometer,
                PrimitiveCraftOutputId.WeatherThermometer,
                PrimitiveCraftOutputId.WeatherHygrometer,
                PrimitiveCraftOutputId.WeatherWindVaneAnemometer,
                PrimitiveCraftOutputId.WeatherRainGauge,
                PrimitiveCraftOutputId.MetalLightningRod
            };

            for (int i = 0; i < defaultInstruments.Length; i++)
            {
                float wx = baseAnchor.x + i * 0.82f;
                float wz = baseAnchor.z + ((i & 1) * 0.28f);
                float surfY = StratocraftFloatingIslandWorldGen.SampleIslandTopSurfaceY(wx, wz);
                if (VoxelSurfaceNetsGroundSampler.TrySampleSurfaceHeightAndNormal(
                        wx, wz, surfY + 0.8f, 4.0f, _worldChunks, out float exactY, out _))
                {
                    surfY = exactY;
                }

                var dna = PhysicalItemShapeDna.CreateNatural((uint)(0x4A100 + i * 997));
                PlaceWeatherInstrumentInWorld(
                    defaultInstruments[i],
                    new Vector3(wx, surfY + 0.22f, wz),
                    Quaternion.Euler(0f, 180f, 0f),
                    in dna);
            }
        }

        public bool PlaceWeatherInstrumentInWorld(
            PrimitiveCraftOutputId outputKind,
            Vector3 worldPos,
            Quaternion worldRot,
            in PhysicalItemShapeDna dna)
        {
            bool openSky = HasOpenSkyAboveWorldCoord(
                Mathf.FloorToInt(worldPos.x),
                Mathf.Clamp(Mathf.FloorToInt(worldPos.y) + 1, 1, MaxEditableVoxelY - 1),
                Mathf.FloorToInt(worldPos.z));

            if (!_placedWeatherInstruments.TryPlaceInstrument(
                    outputKind,
                    new System.Numerics.Vector3(worldPos.x, worldPos.y, worldPos.z),
                    new System.Numerics.Quaternion(worldRot.x, worldRot.y, worldRot.z, worldRot.w),
                    in dna,
                    out uint instanceId,
                    hasOpenSkyAbove: openSky,
                    initialGameSeconds: _totalSimulatedGameSeconds))
            {
                return false;
            }

            if (outputKind == PrimitiveCraftOutputId.MetalLightningRod)
            {
                PlacedWeatherInstrumentRecord placedRec = _placedWeatherInstruments.GetRecordAt(_placedWeatherInstruments.Count - 1);
                _convectiveLightningSystem.RegisterLightningRod(
                    placedRec.RegisteredRodWorldX,
                    placedRec.RegisteredRodWorldYTop,
                    placedRec.RegisteredRodWorldZ);
            }

            if (_weatherInstrumentsContainer == null)
            {
                GameObject? existing = GameObject.Find("06_Faz4A_MeteorologyInstruments_And_LightningRods");
                if (existing == null) existing = new GameObject("06_Faz4A_MeteorologyInstruments_And_LightningRods");
                _weatherInstrumentsContainer = existing.transform;
            }

            PhysicalItemArchetype archetype = MapWeatherOutputToArchetype(outputKind);
            Mesh mainMesh = PhysicalItemMeshFactory.GetOrCreateMesh(archetype, 0, in dna, out Vector3 natSize);
            Vector3 worldScale = PhysicalItemMeshFactory.GetWorldGroundScale(archetype, natSize);

            GameObject rootGo = new GameObject($"WeatherInstrument_{outputKind}_{instanceId}");
            rootGo.transform.SetParent(_weatherInstrumentsContainer, false);
            rootGo.transform.SetPositionAndRotation(worldPos, worldRot);
            rootGo.transform.localScale = worldScale;

            MeshFilter mf = rootGo.AddComponent<MeshFilter>();
            mf.sharedMesh = mainMesh;
            MeshRenderer mr = rootGo.AddComponent<MeshRenderer>();
            if (SharedVoxelMaterial != null) mr.sharedMaterial = SharedVoxelMaterial;

            Transform? vanePivot = null;
            Transform? cupsPivot = null;
            Transform? needlePivot = null;

            if (outputKind == PrimitiveCraftOutputId.WeatherWindVaneAnemometer)
            {
                GameObject vaneGo = new GameObject("WindVane_LiveRotorPivot");
                vaneGo.transform.SetParent(rootGo.transform, false);
                vaneGo.transform.localPosition = new Vector3(0f, 0.25f, 0f);
                vanePivot = vaneGo.transform;

                GameObject cupsGo = new GameObject("Anemometer_LiveCupsPivot");
                cupsGo.transform.SetParent(rootGo.transform, false);
                cupsGo.transform.localPosition = new Vector3(0f, 0.12f, 0f);
                cupsPivot = cupsGo.transform;
            }
            else if (outputKind == PrimitiveCraftOutputId.WeatherBarometer ||
                     outputKind == PrimitiveCraftOutputId.WeatherHygrometer)
            {
                GameObject needleGo = new GameObject("Dial_LiveNeedlePivot");
                needleGo.transform.SetParent(rootGo.transform, false);
                needleGo.transform.localPosition = new Vector3(0f, 0f, 0.045f);
                needlePivot = needleGo.transform;
            }

            _weatherInstrumentVisuals.Add(new PlacedWeatherInstrumentVisualEntry
            {
                InstanceId = instanceId,
                OutputKind = outputKind,
                RootGo = rootGo,
                MainMf = mf,
                RotatingVanePivot = vanePivot,
                RotatingCupsPivot = cupsPivot,
                RotatingNeedlePivot = needlePivot,
                LastRenderedStageByte = dna.StageByte,
                LastRenderedTempByte = dna.ThermalTempByte
            });

            return true;
        }

        private static PhysicalItemArchetype MapWeatherOutputToArchetype(PrimitiveCraftOutputId outputKind) =>
            PhysicalItemMeshFactory.MapCraftOutputToArchetype(outputKind);

        private void ClearAllWeatherInstrumentVisuals()
        {
            for (int i = 0; i < _weatherInstrumentVisuals.Count; i++)
            {
                if (_weatherInstrumentVisuals[i].RootGo != null)
                {
                    Destroy(_weatherInstrumentVisuals[i].RootGo);
                }
            }
            _weatherInstrumentVisuals.Clear();
            _convectiveLightningSystem.ClearRegisteredRods();
            _placedWeatherInstruments.ClearAll();
        }

        private void CycleTestWeatherOverrideMode()
        {
            _testWeatherOverrideMode = (_testWeatherOverrideMode + 1) % 6;
            _miningCtrl.LastFeedbackText = _testWeatherOverrideMode switch
            {
                1 => "[Shift+F11] TEST HAVA DURUMU (1/5): YAĞMUR BAŞLATILDI (14 mm/sa | Bulutlu | Çukur & Göl Dolar)",
                2 => "[Shift+F11] TEST HAVA DURUMU (2/5): SAĞANAK FIRTINA (28 mm/sa | Şimşek & CAPE 1400)",
                3 => "[Shift+F11] TEST HAVA DURUMU (3/5): KAR YAĞIŞI (-3.0°C | 6.5 mm/sa | Zemin Kar Örtüsü Birikir)",
                4 => "[Shift+F11] TEST HAVA DURUMU (4/5): TİPİ / BORA FIRTINASI (-9.0°C | ~21 m/s Rüzgâr | Thundersnow & Wind Chill)",
                5 => "[Shift+F11] TEST HAVA DURUMU (5/5): AÇIK GÜNEŞLİ HAVA (0 mm/sa | Kar Erir & Toprak Kurur)",
                _ => "[Shift+F11] TEST HAVA DURUMU: OTOMATİK İKLİM SİSTEMİ"
            };
        }

        private void ApplyTestWeatherOverrideIfActive()
        {
            if (_testWeatherOverrideMode == 0)
            {
                return;
            }

            // Paket 4C-1: Tum 32x32 (2048m x 2048m) atmosfer izgarasina test hava durumunu uygula ki
            // uzak bulutlar ve tum yuklu/ekran-disi chunk'lar esit sekilde yagis/gunes alsin.
            int side = RegionalAtmosphereSimulationSystem.GridSideCells;
            for (int cz = 0; cz < side; cz++)
            {
                for (int cx = 0; cx < side; cx++)
                {
                    AtmosphereCellState c = _regionalAtmosphereSystem.GetCell(cx, cz);
                    switch (_testWeatherOverrideMode)
                    {
                        case 1: // Yağmur
                        {
                            c.AirTempCelsius = Mathf.Max(14.0f, c.AirTempCelsius);
                            c.SurfaceTempCelsius = Mathf.Max(14.5f, c.SurfaceTempCelsius);
                            float sat = RegionalAtmosphereSimulationSystem.ComputeTetensSaturationVaporHpa(c.AirTempCelsius);
                            c.CloudWaterKgPerM2 = 1.45f;
                            c.SurfacePrecipMmPerHour = 14.0f;
                            c.VaporPressureHpa = Mathf.Max(c.VaporPressureHpa, sat * 0.98f);
                            c.StationPressureHpa = 998.0f;
                            c.CapeJPerKg = 450;
                            c.ActiveKind = PrecipitationKind.Rain;
                            c.Hazards = AtmosphericHazardFlags.None;
                            break;
                        }
                        case 2: // Sağanak Fırtına
                        {
                            c.AirTempCelsius = Mathf.Max(15.0f, c.AirTempCelsius);
                            c.SurfaceTempCelsius = Mathf.Max(16.0f, c.SurfaceTempCelsius);
                            float sat = RegionalAtmosphereSimulationSystem.ComputeTetensSaturationVaporHpa(c.AirTempCelsius);
                            c.CloudWaterKgPerM2 = 2.40f;
                            c.SurfacePrecipMmPerHour = 28.0f;
                            c.VaporPressureHpa = Mathf.Max(c.VaporPressureHpa, sat * 1.0f);
                            c.StationPressureHpa = 986.0f;
                            c.CapeJPerKg = 1400;
                            c.WindVelX = 13.5f;
                            c.WindVelZ = 5.5f;
                            c.ActiveKind = PrecipitationKind.Rain;
                            c.Hazards = AtmosphericHazardFlags.ThunderLightning;
                            break;
                        }
                        case 3: // Kar Yağışı (-3°C, 6.5 mm/sa)
                        {
                            c.AirTempCelsius = -3.0f;
                            c.SurfaceTempCelsius = -2.5f;
                            float sat = RegionalAtmosphereSimulationSystem.ComputeTetensSaturationVaporHpa(c.AirTempCelsius);
                            c.CloudWaterKgPerM2 = 1.35f;
                            c.SurfacePrecipMmPerHour = 6.5f;
                            c.VaporPressureHpa = sat * 0.88f;
                            c.StationPressureHpa = 1004.0f;
                            c.WindVelX = 5.5f;
                            c.WindVelZ = 2.0f;
                            c.CapeJPerKg = 120;
                            c.ActiveKind = PrecipitationKind.Snow;
                            c.Hazards = AtmosphericHazardFlags.None;
                            break;
                        }
                        case 4: // Tipi / Bora Fırtınası (-9°C, ~21.3 m/s <= 35 m/s, Thundersnow CAPE=520)
                        {
                            c.AirTempCelsius = -9.0f;
                            c.SurfaceTempCelsius = -8.5f;
                            float sat = RegionalAtmosphereSimulationSystem.ComputeTetensSaturationVaporHpa(c.AirTempCelsius);
                            c.CloudWaterKgPerM2 = 2.15f;
                            c.SurfacePrecipMmPerHour = 12.0f;
                            c.VaporPressureHpa = sat * 0.92f;
                            c.StationPressureHpa = 978.0f - ((cx - 16) * 0.65f);
                            c.WindVelX = 19.5f;
                            c.WindVelZ = 8.5f;
                            c.CapeJPerKg = 520;
                            c.ActiveKind = PrecipitationKind.Snow;
                            c.Hazards = AtmosphericHazardFlags.Blizzard | AtmosphericHazardFlags.ThunderLightning;
                            break;
                        }
                        case 5: // Açık Güneşli Hava
                        {
                            c.AirTempCelsius = Mathf.Max(18.0f, c.AirTempCelsius);
                            c.SurfaceTempCelsius = Mathf.Max(20.0f, c.SurfaceTempCelsius);
                            float sat = RegionalAtmosphereSimulationSystem.ComputeTetensSaturationVaporHpa(c.AirTempCelsius);
                            c.CloudWaterKgPerM2 = 0.0f;
                            c.SurfacePrecipMmPerHour = 0.0f;
                            c.VaporPressureHpa = sat * 0.40f;
                            c.StationPressureHpa = 1018.0f;
                            c.WindVelX = 4.0f;
                            c.WindVelZ = 1.0f;
                            c.CapeJPerKg = 0;
                            c.ActiveKind = PrecipitationKind.None;
                            c.Hazards = AtmosphericHazardFlags.None;
                            break;
                        }
                    }
                    _regionalAtmosphereSystem.SetCell(cx, cz, in c);
                }
            }
        }

        private void StepSingleChunkCloudHydrology(
            int hCx,
            int hCz,
            int chebDist,
            ReadOnlySpan<ThermalHeatSourcePoint> activeHeatSpan,
            int heatPointCount,
            double nowRealSec)
        {
            var key = (hCx, hCz);
            if (!_worldChunks.TryGetValue(key, out uint[]? chunkVox) || chunkVox == null ||
                !_fluidChunks.TryGetValue(key, out ushort[]? chunkFluids) || chunkFluids == null)
            {
                return;
            }

            if (!_chunkHydrologyClocks.TryGetValue(key, out ChunkHydrologyClock clk))
            {
                clk = new ChunkHydrologyClock
                {
                    LastStepGameSec = Math.Max(0.0, _totalSimulatedGameSeconds - 0.35),
                    LastStepRealSec = nowRealSec - 0.35
                };
            }

            float chunkGameDt = Mathf.Clamp((float)(_totalSimulatedGameSeconds - clk.LastStepGameSec), 0.05f, 3600.0f);
            float chunkRealDt = Mathf.Clamp((float)(nowRealSec - clk.LastStepRealSec), 0.05f, 15.0f);
            clk.LastStepGameSec = _totalSimulatedGameSeconds;
            clk.LastStepRealSec = nowRealSec;
            _chunkHydrologyClocks[key] = clk;

            ChunkPrecipCornerField field = ChunkPrecipCornerField.SampleFromAtmosphere(_regionalAtmosphereSystem, hCx, hCz);
            bool hasLocalPrecip = field.MaxLiquidRainMmHr > 0.01f || field.MaxSnowPrecipMmHr > 0.01f;
            bool hasActiveSnow = _snowSystem.SnowSweChunks256.ContainsKey(key);
            bool hasActiveSoilMoist = _soilMoistureSystem.ActiveMoistChunks.Contains(key);
            bool hasKnownDryFluid = _fluidSystem.TryGetCachedActivityMask(hCx, hCz, out ChunkFluidActivityMask cachedMask) &&
                                    cachedMask.IsInitialized != 0 &&
                                    !cachedMask.HasAnyWetLayer();

            // O(1) tam kuru / karsiz / yagissiz erken cikis (uzak chunk'lari ~40 ns'de gecer!)
            if (!hasLocalPrecip && !hasActiveSnow && !hasActiveSoilMoist && hasKnownDryFluid)
            {
                return;
            }

            _skyOcclusionMaps.TryGetValue(key, out ChunkSkyOcclusionMap256? chunkSkyMap);
            float pondingDt = Mathf.Max(chunkGameDt * 12.0f, chunkRealDt * 96.0f);
            float evapDt = Mathf.Max(chunkGameDt * 1.5f, chunkRealDt * 3.0f);
            ReadOnlySpan<ThermalHeatSourcePoint> localHeatSpan = chebDist <= 2 ? activeHeatSpan : ReadOnlySpan<ThermalHeatSourcePoint>.Empty;
            bool spawnSettledPondingOnly = chebDist > 5;

            bool spawnedMeltRunoffFluid = false;
            bool rainFluidChanged = false;

            // 1) 4-Koseli Gradyan Kar Birikimi / Savrulmasi / Erimesi (kar yagmiyorken erime dogal gunes evapDt hizinda calisir!)
            if (field.MaxSnowPrecipMmHr > 0.01f || hasActiveSnow)
            {
                float snowStepDt = field.MaxSnowPrecipMmHr > 0.01f ? pondingDt : evapDt;
                _snowSystem.StepChunkSnowWithGradient(
                    hCx,
                    hCz,
                    chunkVox,
                    chunkFluids,
                    chunkSkyMap,
                    _soilMoistureSystem,
                    _salinityBitset,
                    MaxEditableVoxelY,
                    in field,
                    _currentSolarEphem.ClearSkyInsolationWm2,
                    localHeatSpan,
                    snowStepDt,
                    out ushort snowDirtySubMask,
                    out spawnedMeltRunoffFluid);

                if (snowDirtySubMask != 0)
                {
                    AddSubChunkDirtyMask(key, snowDirtySubMask);
                    MarkChunkDirtyFlag(key, ChunkDirtyFlags.Snow);
                }
                if (spawnedMeltRunoffFluid)
                {
                    _dirtyFluidChunks.Add(key);
                    MarkChunkDirtyFlag(key, ChunkDirtyFlags.Fluid);
                    if (!spawnSettledPondingOnly) WakeChunkAndNeighborsFluid(key);
                }
            }

            // 2) 4-Koseli Gradyan Sivi Yagmur Islatmasi / Camur / Canak Gollenmesi + Yerel Gunesli Toprak Kurumasi
            bool allowLocalSolarDry =
                field.MaxLiquidRainMmHr <= 0.05f &&
                field.MaxSnowPrecipMmHr <= 0.05f &&
                ((!_seasonWeatherSystem.IsNight && _currentSolarEphem.ClearSkyInsolationWm2 > 60.0f && field.MeanCloudWaterKgPerM2 < 0.80f) ||
                 field.MeanAirTempCelsius >= 24.0f);

            if (field.MaxLiquidRainMmHr > 0.01f || (hasActiveSoilMoist && allowLocalSolarDry))
            {
                _waterCycleSystem.StepRainSurfaceWettingAndPondingGradient(
                    hCx,
                    hCz,
                    chunkVox,
                    chunkFluids,
                    _soilMoistureSystem,
                    MaxEditableVoxelY,
                    in field,
                    pondingDt,
                    allowSolarDrying: allowLocalSolarDry,
                    spawnSettledPondingOnly: spawnSettledPondingOnly,
                    out ushort rainDirtySubMask,
                    out rainFluidChanged,
                    skyMap: chunkSkyMap,
                    salinityBitset: _salinityBitset);

                if (rainDirtySubMask != 0)
                {
                    AddSubChunkDirtyMask(key, rainDirtySubMask);
                    MarkChunkDirtyFlag(key, ChunkDirtyFlags.Moisture);
                }
                if (rainFluidChanged)
                {
                    _dirtyFluidChunks.Add(key);
                    MarkChunkDirtyFlag(key, ChunkDirtyFlags.Fluid);
                    if (!spawnSettledPondingOnly) WakeChunkAndNeighborsFluid(key);
                }
            }

            // 3) Dalton Yuzey Buharlasmasi (yalnizca yerel acik gunes/sicaklik/yakin ates varken ve kuru olmayan chunk'larda)
            if (!hasKnownDryFluid)
            {
                bool sunOrHeatAvailableForEvap =
                    (!_seasonWeatherSystem.IsNight && _currentSolarEphem.ClearSkyInsolationWm2 > 45.0f && field.MeanCloudWaterKgPerM2 < 0.90f) ||
                    field.MeanAirTempCelsius >= 20.0f;
                bool localHeatPresent = chebDist <= 2 && heatPointCount > 0;
                if (((field.MaxLiquidRainMmHr + field.MaxSnowPrecipMmHr) <= 0.25f && sunOrHeatAvailableForEvap) || localHeatPresent)
                {
                    float chunkWindMps = Mathf.Sqrt(field.MeanWindVelX * field.MeanWindVelX + field.MeanWindVelZ * field.MeanWindVelZ);
                    float effectiveRhForEvap = field.MaxLiquidRainMmHr > 0.25f ? Mathf.Max(field.MeanRelativeHumidity01, 0.98f) : field.MeanRelativeHumidity01;
                    bool canUseCachedWaterMask = !spawnedMeltRunoffFluid && !rainFluidChanged && cachedMask.IsInitialized != 0 && cachedMask.HasAnyLava == 0;
                    int knownMaxWaterY = canUseCachedWaterMask ? (cachedMask.TotalWetCellCount > 0 ? cachedMask.MaxWetY : 0) : -1;
                    float evapKgPerM2 = _waterCycleSystem.StepSurfaceWaterEvaporation(
                        hCx,
                        hCz,
                        chunkVox,
                        chunkFluids,
                        MaxEditableVoxelY,
                        field.MeanAirTempCelsius,
                        effectiveRhForEvap,
                        chunkWindMps,
                        evapDt,
                        out _,
                        out bool evapFluidChanged,
                        skyMap: chunkSkyMap,
                        salinityBitset: _salinityBitset,
                        maintainOceanMacroBalance: true,
                        seaLevelY: StratocraftFloatingIslandWorldGen.SeaLevelY,
                        knownMaxWaterY: knownMaxWaterY,
                        knownHeatSourcePresent: chebDist <= 2);

                    if (evapFluidChanged)
                    {
                        _dirtyFluidChunks.Add(key);
                        MarkChunkDirtyFlag(key, ChunkDirtyFlags.Fluid);
                        if (chebDist <= 5) WakeChunkAndNeighborsFluid(key);
                    }
                    if (evapKgPerM2 > 0.0f)
                    {
                        float atmosEvapScale = Mathf.Clamp01(chunkGameDt / Mathf.Max(0.001f, evapDt));
                        _regionalAtmosphereSystem.InjectSurfaceEvaporationMassAtWorldXZ(
                            hCx * 16.0f + 8.0f,
                            hCz * 16.0f + 8.0f,
                            evapKgPerM2 * atmosEvapScale);
                    }
                }
            }
        }

        private void StepAtmosphereSolarCloudsAndHydrology(float rawDt)
        {
            _atmoHydroAccumDt += rawDt;
            if (_atmoHydroAccumDt < 0.20f)
            {
                return;
            }
            float dt = _atmoHydroAccumDt;
            _atmoHydroAccumDt = 0.0f;

            EnsureDefaultWeatherObservatoryPlaced();

            // 1) Kararli Alt-Adimlama (ComputeStableSubsteps: 600x hizda dahi Courant/CFL asimi olmadan kararli simulasyon!)
            bool canModify = Stage1GameSettings.CanLocalPlayerModifyTimeScale();
            float effectiveTimeScale = SolarCalendarAndTimeScaleSystem.ClampTimeScale(
                Stage1GameSettings.TimeScaleMultiplier,
                isServerOrHostAuthority: canModify || Stage1GameSettings.ActiveNetworkTopology == NetworkTopologyMode.RemoteClient);
            SolarCalendarAndTimeScaleSystem.ComputeStableSubsteps(
                dt, effectiveTimeScale, out int substepCount, out float substepGameSeconds);

            Vector3 playerPos = transform.position;
            _regionalAtmosphereSystem.RecenterAroundWorldXZ(playerPos.x, playerPos.z);

            for (int s = 0; s < substepCount; s++)
            {
                _totalSimulatedGameSeconds += substepGameSeconds;
                StepSimulation(_totalSimulatedGameSeconds, substepGameSeconds);
            }

            ApplyTestWeatherOverrideIfActive();

            float totalGameDeltaThisFrame = substepCount * substepGameSeconds;

            // 2) Gunes Efemerisi + 3B Yerel Dinamik Ruzgar Alani + Rayleigh Gun Dogumu/Batimi Renk Kaymasi
            _currentSolarEphem = SolarCalendarAndTimeScaleSystem.EvaluateSolarEphem(_totalSimulatedGameSeconds);
            _currentPlayerAtmosphereCell = _regionalAtmosphereSystem.SampleBilinearAtWorldXZ(playerPos.x, playerPos.z);

            _isWorldVoxelSolidCached ??= IsWorldVoxelSolidAt;
            float playerGroundY = StratocraftFloatingIslandWorldGen.SampleIslandTopSurfaceY(playerPos.x, playerPos.z);
            bool isPlayerIndoor = _lastConnectedAirVoxels < EnclosedOxygenFloodFillSystem.OpenAtmosphereThresholdVoxels ||
                                  (playerPos.y - playerGroundY) < -4.5f;
            _currentPlayerLocalWind3D = DynamicWindFieldSystem.EvaluateLocal3DWind(
                _regionalAtmosphereSystem,
                new System.Numerics.Vector3(playerPos.x, playerPos.y + 1.25f, playerPos.z),
                playerGroundY,
                _totalSimulatedGameSeconds,
                isPlayerIndoor,
                _isWorldVoxelSolidCached);
            _currentWindBeaufortScale = WeatherForecastInstrumentsSystem.EvaluateBeaufortScale0To12(
                _currentPlayerLocalWind3D.SpeedMps, out _, out _);
            Shader.SetGlobalFloat(ShaderGlobalWindBeaufortId, _currentWindBeaufortScale);

            AtmosphereCellState westCell = _regionalAtmosphereSystem.SampleBilinearAtWorldXZ(playerPos.x - 192.0f, playerPos.z);
            AtmosphereCellState eastCell = _regionalAtmosphereSystem.SampleBilinearAtWorldXZ(playerPos.x + 192.0f, playerPos.z);
            float westSat = RegionalAtmosphereSimulationSystem.ComputeTetensSaturationVaporHpa(westCell.AirTempCelsius);
            float eastSat = RegionalAtmosphereSimulationSystem.ComputeTetensSaturationVaporHpa(eastCell.AirTempCelsius);
            float westRh01 = Mathf.Clamp01(westCell.VaporPressureHpa / Mathf.Max(0.1f, westSat));
            float eastRh01 = Mathf.Clamp01(eastCell.VaporPressureHpa / Mathf.Max(0.1f, eastSat));

            RayleighHorizonTint rayleighTint = Stage1AtmosphereCloudAndRainRenderer.ComputeRayleighSunriseSunsetTint(
                _currentSolarEphem.SunDirY,
                westRh01,
                eastRh01,
                _currentPlayerAtmosphereCell.StationPressureHpa);

            float playerCloudCover01 = Mathf.Clamp01(_currentPlayerAtmosphereCell.CloudWaterKgPerM2 / 1.6f);
            float playerStorm01 = Mathf.Clamp01(_currentPlayerAtmosphereCell.SurfacePrecipMmPerHour / 12.0f);
            _currentAtmosphereTelemetry = _regionalAtmosphereSystem.SampleCycleTelemetryAtWorldXZ(playerPos.x, playerPos.z);

            // PT-10: 6 Bolge renk paleti 40-80m gurultulu harman + 3 saniyelik yumusak atmosfer/golge gecisi
            BiomeVisualProfile targetBiomeProfile = BiomeVisualPaletteCatalog.SampleBlendedBiomeVisualProfile(playerPos.x, playerPos.z);
            if (!_hasInitializedBiomeProfile)
            {
                _smoothedBiomeProfile = targetBiomeProfile;
                _hasInitializedBiomeProfile = true;
            }
            else
            {
                _smoothedBiomeProfile = BiomeVisualProfile.SmoothTransitionStep(in _smoothedBiomeProfile, in targetBiomeProfile, dt, 3.0f);
            }
            BiomeVisualPaletteCatalog.ApplyGlobalBiomePaletteUniforms(in _smoothedBiomeProfile, 1.0f);

            // PT-09: Bulut katmaninin icinde ucus/zirve sis hissiyati (kamera Y vs gorsel bulut katmani)
            UnityEngine.Camera? activeSkyCam = PlayerCamera != null ? PlayerCamera : UnityEngine.Camera.main;
            float camWorldY = activeSkyCam != null ? activeSkyCam.transform.position.y : (playerPos.y + 1.5f);
            _currentCloudImmersion01 = Stage1AtmosphereCloudAndRainRenderer.ComputeCloudImmersionFactor01(
                camWorldY,
                _lastCloudVisualBaseY,
                _lastCloudVisualTopY,
                _currentPlayerAtmosphereCell.CloudWaterKgPerM2);

            _skyDayNightCtrl.Apply(
                activeSkyCam,
                _directionalSunLight,
                in _currentSolarEphem,
                rayleighTint,
                playerCloudCover01,
                playerStorm01,
                _lightningSkyFlashIntensity01,
                allowFogColorWrite: _underwaterCameraEffect.CurrentBlend01 <= 0.001f,
                biomeProfile: _smoothedBiomeProfile,
                cloudImmersion01: _currentCloudImmersion01);

            // 3) 9x9 Atmosfer AOI Penceresi, 1 Hz Delta Senkron Paketi (AtmosphereAoiSyncPacket) ve 3B Bulut/Yagmur/Kar Cizici
            _regionalAtmosphereSystem.ExtractAoiWindow9x9(
                playerPos.x,
                playerPos.z,
                _aoiCurrentWindow81,
                out short centerCellX,
                out short centerCellZ);

            if (SpatialAoiAndSwarmNetSystem.ShouldReplicateAtmosphereAoiAtTick(_atmosphereNetTickCounter++, 0u))
            {
                _lastAoiPacketBytes = AtmosphereAoiSyncPacket.EncodeDeltaPacket(
                    centerCellX,
                    centerCellZ,
                    effectiveTimeScale,
                    _regionalAtmosphereSystem.EnsoState.TeAnomalyK,
                    _aoiCurrentWindow81,
                    _aoiClientBaseline81,
                    ref _hasValidAoiBaseline,
                    _aoiWirePacketBuffer);

                if (Stage1GameSettings.ActiveNetworkTopology == NetworkTopologyMode.RemoteClient && _lastAoiPacketBytes > 0)
                {
                    if (AtmosphereAoiSyncPacket.TryDecodeAndApplyDeltaPacket(
                            _aoiWirePacketBuffer.AsSpan(0, _lastAoiPacketBytes),
                            _aoiClientBaseline81,
                            out AtmosphereAoiPacketHeader decodedHeader))
                    {
                        Stage1GameSettings.TimeScaleMultiplier = decodedHeader.TimeScaleMultiplier;
                    }
                }
            }

            int cloudCount = 0;
            float visualBaseSum = 0.0f;
            float visualTopSum = 0.0f;
            int visualCount = 0;
            for (int dz = -4; dz <= 4; dz++)
            {
                for (int dx = -4; dx <= 4; dx++)
                {
                    int wIdx = (dz + 4) * 9 + (dx + 4);
                    ref readonly AtmosphereAoiCellSample sample = ref _aoiCurrentWindow81[wIdx];
                    float cloudWater = sample.CloudWaterCentiKgPerM2 * 0.01f;
                    float precip = sample.PrecipDeciMmPerHour * 0.1f;
                    _aoiRenderWater81[wIdx] = cloudWater;
                    _aoiRenderPrecip81[wIdx] = precip;
                    if (cloudWater <= 0.08f && precip <= 0.05f) continue;

                    int gx = Mathf.Clamp(centerCellX + dx, 0, RegionalAtmosphereSimulationSystem.GridSideCells - 1);
                    int gz = Mathf.Clamp(centerCellZ + dz, 0, RegionalAtmosphereSimulationSystem.GridSideCells - 1);
                    PrecipitationKind cellPrecipKind = _regionalAtmosphereSystem.GetCell(gx, gz).ActiveKind;

                    float cellCenterX = _regionalAtmosphereSystem.OriginWorldX + (centerCellX + dx + 0.5f) * RegionalAtmosphereSimulationSystem.CellSizeMeters;
                    float cellCenterZ = _regionalAtmosphereSystem.OriginWorldZ + (centerCellZ + dz + 0.5f) * RegionalAtmosphereSimulationSystem.CellSizeMeters;
                    float physBaseY = sample.CloudBase16m * 16.0f;
                    float physThickness = sample.CloudThickness32m * 32.0f;
                    Stage1AtmosphereCloudAndRainRenderer.ComputeVisualCloudLayerBounds(
                        physBaseY, physThickness, out float baseY, out float topY);
                    visualBaseSum += baseY;
                    visualTopSum += topY;
                    visualCount++;

                    _cloudRenderSamplesScratch[cloudCount++] = new CloudCellRenderSample(
                        cellCenterX,
                        cellCenterZ,
                        cloudWater,
                        baseY,
                        topY,
                        precip,
                        sample.WindXCentiMps * 0.01f,
                        sample.WindZCentiMps * 0.01f,
                        cellPrecipKind);
                }
            }
            _cloudAndRainRenderer.UpdateActiveCloudCells(_cloudRenderSamplesScratch.AsSpan(0, cloudCount));
            float blizzardOverride = (_currentPlayerAtmosphereCell.Hazards & AtmosphericHazardFlags.Blizzard) != 0 ? 1.0f : -1.0f;
            PrecipitationKind? precipOverride = _currentPlayerAtmosphereCell.ActiveKind != PrecipitationKind.None
                ? _currentPlayerAtmosphereCell.ActiveKind
                : null;
            _cloudAndRainRenderer.ApplyGlobalAtmosphereShaderUniforms(
                _currentSolarEphem.SunDirY,
                westRh01,
                eastRh01,
                _currentPlayerAtmosphereCell.StationPressureHpa,
                activePrecipKindOverride: precipOverride,
                blizzardFactor01Override: blizzardOverride);

            float avgVisualBase = visualCount > 0 ? visualBaseSum / visualCount : Stage1AtmosphereCloudAndRainRenderer.DefaultCloudBaseWorldY;
            float avgVisualTop = visualCount > 0 ? visualTopSum / visualCount : Stage1AtmosphereCloudAndRainRenderer.DefaultCloudTopWorldY;
            _lastCloudVisualBaseY = avgVisualBase;
            _lastCloudVisualTopY = avgVisualTop;
            _cloudAndRainRenderer.SetAoiRenderGrid(
                _regionalAtmosphereSystem.OriginWorldX + (centerCellX - 4) * RegionalAtmosphereSimulationSystem.CellSizeMeters,
                _regionalAtmosphereSystem.OriginWorldZ + (centerCellZ - 4) * RegionalAtmosphereSimulationSystem.CellSizeMeters,
                _aoiRenderWater81,
                _aoiRenderPrecip81,
                avgVisualBase,
                avgVisualTop);

            // 4) Konvektif Yildirim (CAPE > 1000 J/kg veya Thundersnow), Metal Ekipman Riski ve 24m Paratoner Kalkanı
            if (_lightningSkyFlashIntensity01 > 0.001f)
            {
                _lightningSkyFlashIntensity01 = Mathf.Max(0f, _lightningSkyFlashIntensity01 - dt * 4.5f);
            }
            if (_pendingThunderTimerSec >= 0.0f)
            {
                _pendingThunderTimerSec -= dt;
                if (_pendingThunderTimerSec <= 0.0f)
                {
                    _pendingThunderTimerSec = -1.0f;
                    PlayDelayedThunderRumble(_pendingThunderDistanceMeters);
                }
            }

            bool readyToStrike = _convectiveLightningSystem.StepConvectiveCharge(
                in _currentPlayerAtmosphereCell,
                totalGameDeltaThisFrame,
                out bool isThundersnow);

            if (readyToStrike && ConvectiveLightningAndRodSystem.IsCellEligibleForLightning(in _currentPlayerAtmosphereCell))
            {
                float boltOriginX = playerPos.x + ((int)(_atmosphereNetTickCounter % 17u) - 8) * 2.0f;
                float boltOriginZ = playerPos.z + ((int)((_atmosphereNetTickCounter >> 3) % 17u) - 8) * 2.0f;

                if (_convectiveLightningSystem.TryStrikeWorldAtStormColumn(
                        _currentPlayerAtmosphereCell.CapeJPerKg,
                        boltOriginX,
                        boltOriginZ,
                        _worldChunks,
                        _fluidChunks,
                        skyOcclusionMaps: _skyOcclusionMaps,
                        listenerX: playerPos.x,
                        listenerY: playerPos.y + 1.5f,
                        listenerZ: playerPos.z,
                        out LightningStrikeResult strikeResult,
                        searchRadiusBlocks: 24,
                        isThundersnow: isThundersnow))
                {
                    _lightningSkyFlashIntensity01 = 1.0f;
                    float playerMetalLoad01 = _holsterCtrl.InventoryUi.LastThermalGearSummary.ConductiveMetalLoad01;
                    bool playerExposedToSky = !isPlayerIndoor && HasOpenSkyAboveWorldCoord(
                        Mathf.FloorToInt(playerPos.x),
                        Mathf.Clamp(Mathf.FloorToInt(playerPos.y) + 2, 1, MaxEditableVoxelY - 1),
                        Mathf.FloorToInt(playerPos.z));

                    // Paratoner menzili disindayken metal zirhli/silahli oyuncu yildirim hedef skorunu yukseltir (IP-6 / AK-10)
                    bool struckMetalPlayerDirectly = false;
                    if (!strikeResult.HitLightningRod && playerExposedToSky && playerMetalLoad01 > 0.05f)
                    {
                        float bDx = playerPos.x - boltOriginX;
                        float bDz = playerPos.z - boltOriginZ;
                        float playerHorizDist = Mathf.Sqrt(bDx * bDx + bDz * bDz);
                        if (playerHorizDist <= 24.0f)
                        {
                            float playerScore = ConvectiveLightningAndRodSystem.ComputeTargetScore(
                                playerPos.y + 1.75f,
                                isRod: false,
                                isWater: _movementBridge.Vitals.SubmergedDepthMeters > 0.05f,
                                horizDist: playerHorizDist,
                                conductiveMetalLoad01: playerMetalLoad01);
                            if (playerScore >= strikeResult.SelectionScore)
                            {
                                struckMetalPlayerDirectly = true;
                            }
                        }
                    }

                    _pendingThunderTimerSec = struckMetalPlayerDirectly ? 0.02f : strikeResult.ThunderAudioDelaySeconds;
                    float dx = strikeResult.TargetWorldX - playerPos.x;
                    float dy = strikeResult.TargetWorldY - (playerPos.y + 1.5f);
                    float dz = strikeResult.TargetWorldZ - playerPos.z;
                    _pendingThunderDistanceMeters = struckMetalPlayerDirectly
                        ? 0.5f
                        : Mathf.Sqrt(dx * dx + dy * dy + dz * dz);

                    float boltImpactX = struckMetalPlayerDirectly ? playerPos.x : (strikeResult.TargetWorldX + 0.5f);
                    float boltImpactY = struckMetalPlayerDirectly ? (playerPos.y + 1.15f) : strikeResult.TargetWorldY;
                    float boltImpactZ = struckMetalPlayerDirectly ? playerPos.z : (strikeResult.TargetWorldZ + 0.5f);
                    TriggerLightningBoltVisual(boltImpactX, boltImpactY, boltImpactZ, strikeResult.IsThundersnow, strikeResult.HitLightningRod);

                    if (strikeResult.HitLightningRod)
                    {
                        string tsTag = strikeResult.IsThundersnow ? " [Kış Yıldırımı / Thundersnow]" : string.Empty;
                        _placedWeatherInstruments.NotifyLightningInterceptedNear(
                            strikeResult.TargetWorldX,
                            strikeResult.TargetWorldZ);
                        _miningCtrl.LastFeedbackText =
                            $"⚡ METAL PARATONER YILDIRIMI YAKALADI!{tsTag} (24m Koruma Konisi | Gök Gürültüsü Gecikmesi: {strikeResult.ThunderAudioDelaySeconds:0.0} sn)";
                    }
                    else if ((struckMetalPlayerDirectly || _pendingThunderDistanceMeters <= 3.5f) && Stage1GameSettings.EnableEnvironmentalEffects)
                    {
                        _movementBridge.Vitals.CurrentHp = Mathf.Max(
                            20.0f,
                            _movementBridge.Vitals.CurrentHp - 35.0f);
                        if (struckMetalPlayerDirectly)
                        {
                            _miningCtrl.LastFeedbackText =
                                $"⚡ İLETKEN METAL ZIRH/SİLAH YILDIRIMI ÇEKTİ! (-35 Can | Metal Yükü: %{playerMetalLoad01 * 100f:0} — Paratoner kurun veya metali çıkarın!)";
                        }
                    }

                    if (strikeResult.IgnitedTarget)
                    {
                        TriggerLightningSparkVisual(
                            strikeResult.TargetWorldX + 0.5f,
                            strikeResult.TargetWorldY + 0.35f,
                            strikeResult.TargetWorldZ + 0.5f);
                        Debug.Log($"[Stratocraft] Yildirim yanici hedefi tutusturdu: ({strikeResult.TargetWorldX}, {strikeResult.TargetWorldY}, {strikeResult.TargetWorldZ})");
                        if (!struckMetalPlayerDirectly && _pendingThunderDistanceMeters <= 32.0f)
                        {
                            _miningCtrl.LastFeedbackText =
                                $"⚡🔥 YILDIRIM YAKINDAKİ AĞAÇ/ZEMİNİ TUTUŞTURDU! ({_pendingThunderDistanceMeters:0}m | Gök Gürültüsü: {strikeResult.ThunderAudioDelaySeconds:0.0} sn)";
                        }
                    }
                }
            }

            // 5) Paket 4C-1: Dunya-Capi Bulut Izdusumu Hidrolojisi + WorldHydrologyLedger + 2-Halkali 0.35ms Butceli Zamanlayici
            // (Eski sabit 5x5 kutu kaldirildi: bulut neredeyse o bolgedeki TUM yuklu chunk'lar 4-koseli gradyanla islanir,
            //  yuklu olmayan chunk'lar ise WorldHydrologyLedger 0.625 MB defterinde birikerek yuklendiginde aninda materyalize olur!)
            _hydrologyStepTimer += dt;
            _hydrologyAccumGameSeconds += totalGameDeltaThisFrame;
            _hydrologyAccumRealSeconds += dt;
            const int HydrologySlicesCount = 8;
            if (_hydrologyStepTimer >= 0.04375f)
            {
                float sliceGameDt = _hydrologyAccumGameSeconds * HydrologySlicesCount;
                float sliceRealDt = _hydrologyAccumRealSeconds * HydrologySlicesCount;
                float rawStepGameDt = _hydrologyAccumGameSeconds;
                _hydrologyStepTimer = 0.0f;
                _hydrologyAccumGameSeconds = 0.0f;
                _hydrologyAccumRealSeconds = 0.0f;

                int pCx = Mathf.FloorToInt(playerPos.x / 16f);
                int pCz = Mathf.FloorToInt(playerPos.z / 16f);
                float localPrecipMmHr = _currentPlayerAtmosphereCell.SurfacePrecipMmPerHour;
                float pondingDt = Mathf.Max(sliceGameDt * 12.0f, sliceRealDt * 96.0f);
                float evapDt = Mathf.Max(sliceGameDt * 1.5f, sliceRealDt * 3.0f);

                // 5.0) 2048m x 2048m WorldHydrologyLedger arka plan makro defterinin 1/8 dilimini ilerlet (~0.07 ms, 0 B GC)
                int ledgerSlice = _worldHydrologyLedgerSliceCursor++ % HydrologySlicesCount;
                _worldHydrologyLedger.StepActiveDomainSliced(
                    _regionalAtmosphereSystem,
                    _totalSimulatedGameSeconds,
                    pondingDt,
                    evapDt,
                    _currentSolarEphem.ClearSkyInsolationWm2,
                    _seasonWeatherSystem.IsNight,
                    ledgerSlice,
                    HydrologySlicesCount);

                // 5.0b) Ekran-disi yuklu-olmayan yakin dis halka (r = ActiveChunkRadius+2..+8) icin hafif iklim catch-up damgalamasi
                _offScreenClimateStampTimer += sliceRealDt / HydrologySlicesCount;
                if (_offScreenClimateStampTimer >= 1.0f)
                {
                    float stampRealSec = _offScreenClimateStampTimer;
                    _offScreenClimateStampTimer = 0.0f;
                    int ringR = ActiveChunkRadius + 3 + (_offScreenClimateRingCursor % 5);
                    int stepAngle = (_offScreenClimateRingCursor++) & 7;
                    for (int s = 0; s < 4; s++)
                    {
                        float ang = ((stepAngle * 4 + s) / 32.0f) * Mathf.PI * 2.0f;
                        int ocx = pCx + Mathf.RoundToInt(Mathf.Cos(ang) * ringR);
                        int ocz = pCz + Mathf.RoundToInt(Mathf.Sin(ang) * ringR);
                        if (_worldChunks.ContainsKey((ocx, ocz))) continue;
                        AtmosphereCellState oCell = _regionalAtmosphereSystem.SampleBilinearAtWorldXZ(ocx * 16.0f + 8.0f, ocz * 16.0f + 8.0f);
                        if (oCell.SurfacePrecipMmPerHour <= 0.10f) continue;
                        float oHours = (stampRealSec * 12.0f) / 3600.0f;
                        bool oIsSnow = oCell.ActiveKind == PrecipitationKind.Snow || oCell.AirTempCelsius <= 0.5f;
                        _chunkDeltaLog.RecordClimateCatchUpDelta(
                            ocx,
                            ocz,
                            rainMm: oIsSnow ? 0f : oCell.SurfacePrecipMmPerHour * oHours,
                            snowSweMm: oIsSnow ? oCell.SurfacePrecipMmPerHour * oHours : 0f,
                            meltGameSec: 0f,
                            dryGameSec: 0f,
                            airTempC: oCell.AirTempCelsius,
                            windX: oCell.WindVelX,
                            windZ: oCell.WindVelZ,
                            simWorldTimeSec: _totalSimulatedGameSeconds);
                    }
                }

                Span<ThermalHeatSourcePoint> heatPoints = stackalloc ThermalHeatSourcePoint[16];
                int heatPointCount = 0;
                for (int hi = 0; hi < _placedThermalStations.Count && heatPointCount < heatPoints.Length; hi++)
                {
                    Vector3Int st = _placedThermalStations[hi];
                    heatPoints[heatPointCount++] = new ThermalHeatSourcePoint
                    {
                        WorldPos = new System.Numerics.Vector3(st.x + 0.5f, st.y + 0.5f, st.z + 0.5f),
                        RadiusMeters = 5.0f,
                        ThermalPowerKw = 22.0f
                    };
                }
                if (_campfireCtrl.ActiveCampfireCount > 0 && heatPointCount < heatPoints.Length)
                {
                    float nearFireC = _campfireCtrl.EvaluateThermalBonusAndDrying(
                        playerPos + Vector3.up * 0.8f, 0f, false, ref _movementBridge.Vitals.Wetness01);
                    if (nearFireC > 2.0f)
                    {
                        heatPoints[heatPointCount++] = new ThermalHeatSourcePoint
                        {
                            WorldPos = new System.Numerics.Vector3(playerPos.x, playerPos.y, playerPos.z),
                            RadiusMeters = 4.8f,
                            ThermalPowerKw = 18.0f
                        };
                    }
                }
                if (_bloomeryCtrl.ActiveBloomeryCount > 0 && heatPointCount < heatPoints.Length)
                {
                    float nearBloomC = _bloomeryCtrl.EvaluateThermalBonus(playerPos + Vector3.up * 0.8f);
                    if (nearBloomC > 4.0f)
                    {
                        heatPoints[heatPointCount++] = new ThermalHeatSourcePoint
                        {
                            WorldPos = new System.Numerics.Vector3(playerPos.x, playerPos.y, playerPos.z),
                            RadiusMeters = 6.0f,
                            ThermalPowerKw = 55.0f
                        };
                    }
                }

                ReadOnlySpan<ThermalHeatSourcePoint> activeHeatSpan = heatPoints.Slice(0, heatPointCount);

                // 5.1) 2-Halkali (Yakin <= 3 chunk + Uzak tum yuklu chunk'lar) 0.25ms butceli bulut-izdusumu hidrolojisi
                if (_hydroQueueChunkCount != _worldChunks.Count || pCx != _hydroQueuePlayerCx || pCz != _hydroQueuePlayerCz)
                {
                    _hydroQueueChunkCount = _worldChunks.Count;
                    _hydroQueuePlayerCx = pCx;
                    _hydroQueuePlayerCz = pCz;
                    _nearHydroQueueScratch.Clear();
                    _farHydroQueueScratch.Clear();
                    foreach (var kv in _worldChunks)
                    {
                        int cheb = Math.Max(Math.Abs(kv.Key.cx - pCx), Math.Abs(kv.Key.cz - pCz));
                        if (cheb <= 3)
                        {
                            _nearHydroQueueScratch.Add(kv.Key);
                        }
                        else
                        {
                            _farHydroQueueScratch.Add(kv.Key);
                        }
                    }
                }

                double nowRealSec = Time.unscaledTimeAsDouble;
                _hydroBudgetSw.Restart();
                const double MaxHydrologyStepBudgetMs = 0.25;
                int processedNear = 0;
                int nearCount = _nearHydroQueueScratch.Count;
                int maxNearThisTick = Math.Min(nearCount, 6);
                for (int n = 0; n < maxNearThisTick; n++)
                {
                    if (_nearHydroCursor >= nearCount) _nearHydroCursor = 0;
                    var hKey = _nearHydroQueueScratch[_nearHydroCursor++];
                    StepSingleChunkCloudHydrology(hKey.cx, hKey.cz, chebDist: Math.Max(Math.Abs(hKey.cx - pCx), Math.Abs(hKey.cz - pCz)), activeHeatSpan, heatPointCount, nowRealSec);
                    processedNear++;
                    if (processedNear >= 3 && _hydroBudgetSw.Elapsed.TotalMilliseconds >= MaxHydrologyStepBudgetMs * 0.65)
                    {
                        break;
                    }
                }

                int farCount = _farHydroQueueScratch.Count;
                int maxFarThisTick = Math.Min(farCount, 12);
                for (int f = 0; f < maxFarThisTick; f++)
                {
                    if (_hydroBudgetSw.Elapsed.TotalMilliseconds >= MaxHydrologyStepBudgetMs)
                    {
                        break;
                    }
                    if (_farHydroCursor >= farCount) _farHydroCursor = 0;
                    var hKey = _farHydroQueueScratch[_farHydroCursor++];
                    StepSingleChunkCloudHydrology(hKey.cx, hKey.cz, chebDist: Math.Max(Math.Abs(hKey.cx - pCx), Math.Abs(hKey.cz - pCz)), activeHeatSpan, heatPointCount, nowRealSec);
                }
                _hydroBudgetSw.Stop();

                float hydroGameDt = rawStepGameDt;
                int pLx = Mathf.FloorToInt(playerPos.x) - pCx * 16;
                int pLz = Mathf.FloorToInt(playerPos.z) - pCz * 16;
                _lastPlayerSnowColumnSweMm = _snowSystem.GetColumnSweUnits(pCx, pCz, pLx, pLz) * SnowAccumulationAndMeltSystem.MmSwePerUnit;

                // 5B) Acik varil / kazan yagmur suyu dolumu (yalnizca sivi yagmurda)
                float playerLiquidRainMmHr = _currentPlayerAtmosphereCell.ActiveKind == PrecipitationKind.Snow ? 0.0f : localPrecipMmHr;
                if (playerLiquidRainMmHr > 0.05f && _activeOpenContainerCount > 0)
                {
                    WaterCycleAndEvaporationSystem.StepOpenContainerRainFill(
                        _openRainContainersScratch.AsSpan(0, _activeOpenContainerCount),
                        playerLiquidRainMmHr,
                        pondingDt);
                }

                // 5D) Karst yeralti akiferlerinin yagmur suzulmesiyle yeniden dolumu
                _karstAquiferSystem.StepAllBasinsRainRecharge(playerLiquidRainMmHr, hydroGameDt);

                // 5E) Acik gokyuzu altindaki Kamp Atesi ve Bloomery Izabe Firini yagmur sondurme/sogutma adimi
                bool playerAreaOpenSky = _lastConnectedAirVoxels >= EnclosedOxygenFloodFillSystem.OpenAtmosphereThresholdVoxels;
                bool proxyCampfireExtinguished = CampfireSimulationLogic.StepRainExposure(
                    ref _openSkyCampfireRainState,
                    localPrecipMmHr,
                    playerAreaOpenSky,
                    hydroGameDt,
                    _currentPlayerAtmosphereCell.AirTempCelsius);
                _ = BloomeryThermodynamicsSystem.StepRainExposure(
                    ref _openSkyBloomeryRainState,
                    localPrecipMmHr,
                    playerAreaOpenSky,
                    hydroGameDt,
                    _currentPlayerAtmosphereCell.AirTempCelsius);

                if (localPrecipMmHr > 1.5f && playerAreaOpenSky && _campfireCtrl.ActiveCampfireCount > 0)
                {
                    if (_campfireCtrl.IsTargetCampfireLit(PlayerCamera, playerPos, 6.0f) || proxyCampfireExtinguished)
                    {
                        _campfireCtrl.TryExtinguishTargetedCampfire(PlayerCamera, playerPos, _miningCtrl, _looseBuildSystem, 6.0f);
                    }
                }

                // Yerlestirilmis meteoroloji aletlerinin acik gokyuzu durumunu guncelle
                for (int i = 0; i < _placedWeatherInstruments.Count; i++)
                {
                    PlacedWeatherInstrumentRecord rec = _placedWeatherInstruments.GetRecordAt(i);
                    bool openSky = HasOpenSkyAboveWorldCoord(
                        Mathf.FloorToInt(rec.Position.X),
                        Mathf.Clamp(Mathf.FloorToInt(rec.Position.Y) + 1, 1, MaxEditableVoxelY - 1),
                        Mathf.FloorToInt(rec.Position.Z));
                    if (openSky && _rigidTimberBridge.ActivePieceCount > 0)
                    {
                        openSky = !_rigidTimberBridge.TryRaycastAnyPiece(
                            new Vector3(rec.Position.X, rec.Position.Y + 0.4f, rec.Position.Z),
                            Vector3.up,
                            24.0f,
                            out _,
                            out _,
                            out _,
                            out _);
                    }
                    _placedWeatherInstruments.SetOpenSkyStateAt(i, openSky);
                }
            }

            // 6) 5 Meteoroloji Aleti ve Metal Paratonerin canli fiziksel olcumlerini ve 3B donen alt parcalarini guncelle
            StepPlacedWeatherInstrumentsTelemetry(totalGameDeltaThisFrame);
            StepWeatherInstrument3DVisuals();
        }

        private float SampleBilinearAtmosphereTerrainHeight(float worldX, float worldZ)
        {
            float gx = ((worldX - _regionalAtmosphereSystem.OriginWorldX) / RegionalAtmosphereSimulationSystem.CellSizeMeters) - 0.5f;
            float gz = ((worldZ - _regionalAtmosphereSystem.OriginWorldZ) / RegionalAtmosphereSimulationSystem.CellSizeMeters) - 0.5f;
            int maxC = RegionalAtmosphereSimulationSystem.GridSideCells - 1;
            gx = Mathf.Clamp(float.IsFinite(gx) ? gx : 0.0f, 0.0f, maxC - 0.0001f);
            gz = Mathf.Clamp(float.IsFinite(gz) ? gz : 0.0f, 0.0f, maxC - 0.0001f);
            int x0 = (int)gx;
            int z0 = (int)gz;
            int x1 = Mathf.Min(x0 + 1, maxC);
            int z1 = Mathf.Min(z0 + 1, maxC);
            float tx = gx - x0;
            float tz = gz - z0;
            float h00 = _regionalAtmosphereSystem.GetCellTerrainHeight(x0, z0);
            float h10 = _regionalAtmosphereSystem.GetCellTerrainHeight(x1, z0);
            float h01 = _regionalAtmosphereSystem.GetCellTerrainHeight(x0, z1);
            float h11 = _regionalAtmosphereSystem.GetCellTerrainHeight(x1, z1);
            return (h00 * (1f - tx) + h10 * tx) * (1f - tz) + (h01 * (1f - tx) + h11 * tx) * tz;
        }

        private bool IsPositionEnclosedRoom(System.Numerics.Vector3 pos)
        {
            Vector3 uPos = new Vector3(pos.X, pos.Y + 0.6f, pos.Z);
            if (_rigidTimberBridge.ActivePieceCount > 0)
            {
                _rigidTimberBridge.EvaluateRealCabinEnclosure(uPos, out _, out _, out bool hasTimberRoof, out int enclosedDirs);
                if (hasTimberRoof && enclosedDirs >= 3)
                {
                    return true;
                }
            }

            int wx = Mathf.FloorToInt(pos.X);
            int wy = Mathf.Clamp(Mathf.FloorToInt(pos.Y) + 1, 1, MaxEditableVoxelY - 2);
            int wz = Mathf.FloorToInt(pos.Z);
            if (!HasOpenSkyAboveWorldCoord(wx, wy, wz))
            {
                int solidWalls = 0;
                for (int dir = 0; dir < 4; dir++)
                {
                    int dx = dir == 0 ? 1 : (dir == 1 ? -1 : 0);
                    int dz = dir == 2 ? 1 : (dir == 3 ? -1 : 0);
                    for (int r = 1; r <= 4; r++)
                    {
                        if (IsWorldVoxelSolidAt(wx + dx * r, wy, wz + dz * r))
                        {
                            solidWalls++;
                            break;
                        }
                    }
                }
                if (solidWalls >= 3)
                {
                    return true;
                }
            }
            return false;
        }

        private void EnsureLightningMaterialsAndPools()
        {
            if (_lightningBoltMat == null)
            {
                Shader? unlitShader = Shader.Find("Universal Render Pipeline/Unlit");
                if (unlitShader == null) unlitShader = Shader.Find("Sprites/Default");
                if (unlitShader == null) unlitShader = Shader.Find("Unlit/Color");
                if (unlitShader != null)
                {
                    _lightningBoltMat = new Material(unlitShader)
                    {
                        name = "StratocraftProceduralLightning_Mat",
                        hideFlags = HideFlags.HideAndDontSave
                    };
                    _lightningBoltMat.color = Color.white;
                    if (_lightningBoltMat.HasProperty("_BaseColor"))
                    {
                        _lightningBoltMat.SetColor("_BaseColor", Color.white);
                    }
                }
            }

            if (_lightningBoltGo == null)
            {
                _lightningBoltGo = new GameObject("StratocraftProceduralLightningBolt")
                {
                    hideFlags = HideFlags.HideAndDontSave
                };
                _lightningBoltLine = _lightningBoltGo.AddComponent<LineRenderer>();
                _lightningBoltLine.useWorldSpace = true;
                _lightningBoltLine.positionCount = _lightningBoltPoints.Length;
                _lightningBoltLine.startWidth = 0.42f;
                _lightningBoltLine.endWidth = 0.14f;
                _lightningBoltLine.numCapVertices = 2;
                _lightningBoltLine.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                _lightningBoltLine.receiveShadows = false;
                if (_lightningBoltMat != null)
                {
                    _lightningBoltLine.sharedMaterial = _lightningBoltMat;
                }
                _lightningBoltGo.SetActive(false);
            }

            if (_lightningSparkGo == null)
            {
                _lightningSparkGo = new GameObject("StratocraftProceduralLightningSpark")
                {
                    hideFlags = HideFlags.HideAndDontSave
                };
                _lightningSparkLine = _lightningSparkGo.AddComponent<LineRenderer>();
                _lightningSparkLine.useWorldSpace = true;
                _lightningSparkLine.positionCount = _lightningSparkPoints.Length;
                _lightningSparkLine.startWidth = 0.18f;
                _lightningSparkLine.endWidth = 0.06f;
                _lightningSparkLine.numCapVertices = 1;
                _lightningSparkLine.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                _lightningSparkLine.receiveShadows = false;
                if (_lightningBoltMat != null)
                {
                    _lightningSparkLine.sharedMaterial = _lightningBoltMat;
                }
                _lightningSparkGo.SetActive(false);
            }
        }

        private void TriggerLightningBoltVisual(float targetX, float impactWorldY, float targetZ, bool isThundersnow, bool hitRod)
        {
            EnsureLightningMaterialsAndPools();
            if (_lightningBoltGo == null || _lightningBoltLine == null) return;

            float cloudTopY = _lastCloudVisualBaseY > impactWorldY + 18.0f
                ? _lastCloudVisualBaseY
                : impactWorldY + 96.0f;
            uint seed = (uint)(Mathf.RoundToInt(targetX * 13f) * 73856093 ^ Mathf.RoundToInt(targetZ * 17f) * 19349663 ^ Time.frameCount * 83492791);
            float topOffX = (((seed & 0xFFu) / 255.0f) - 0.5f) * 14.0f;
            float topOffZ = ((((seed >> 8) & 0xFFu) / 255.0f) - 0.5f) * 14.0f;

            int n = _lightningBoltPoints.Length;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / (n - 1);
                float baseX = Mathf.Lerp(targetX + topOffX, targetX, t);
                float baseY = Mathf.Lerp(cloudTopY, impactWorldY, t);
                float baseZ = Mathf.Lerp(targetZ + topOffZ, targetZ, t);
                if (i > 0 && i < n - 1)
                {
                    seed = seed * 1664525u + 1013904223u;
                    float jx = (((seed & 0xFFu) / 255.0f) - 0.5f) * (7.2f * (1.0f - t * 0.45f));
                    float jz = ((((seed >> 8) & 0xFFu) / 255.0f) - 0.5f) * (7.2f * (1.0f - t * 0.45f));
                    baseX += jx;
                    baseZ += jz;
                }
                _lightningBoltPoints[i] = new Vector3(baseX, baseY, baseZ);
            }

            Color boltCol = isThundersnow
                ? new Color(0.78f, 0.88f, 1.0f, 1.0f)
                : (hitRod ? new Color(0.65f, 0.96f, 1.0f, 1.0f) : new Color(0.95f, 0.98f, 1.0f, 1.0f));
            _lightningBoltLine.startColor = boltCol;
            _lightningBoltLine.endColor = new Color(boltCol.r, boltCol.g, boltCol.b, 0.78f);
            _lightningBoltLine.startWidth = 0.44f;
            _lightningBoltLine.endWidth = 0.16f;
            _lightningBoltLine.SetPositions(_lightningBoltPoints);
            _lightningBoltGo.SetActive(true);
            _lightningBoltRemainingSec = 0.18f;
        }

        private void TriggerLightningSparkVisual(float worldX, float worldY, float worldZ)
        {
            EnsureLightningMaterialsAndPools();
            if (_lightningSparkGo == null || _lightningSparkLine == null) return;

            Vector3 c = new Vector3(worldX, worldY, worldZ);
            _lightningSparkPoints[0] = c + new Vector3(-0.75f, 0.25f, 0.0f);
            _lightningSparkPoints[1] = c + new Vector3(0.75f, 0.45f, 0.0f);
            _lightningSparkPoints[2] = c + new Vector3(0.0f, 0.05f, 0.0f);
            _lightningSparkPoints[3] = c + new Vector3(0.0f, 1.15f, 0.0f);
            _lightningSparkPoints[4] = c + new Vector3(0.0f, 0.15f, -0.75f);
            _lightningSparkPoints[5] = c + new Vector3(0.0f, 0.45f, 0.75f);

            _lightningSparkLine.startColor = new Color(1.0f, 0.72f, 0.20f, 1.0f);
            _lightningSparkLine.endColor = new Color(1.0f, 0.35f, 0.08f, 0.85f);
            _lightningSparkLine.SetPositions(_lightningSparkPoints);
            _lightningSparkGo.SetActive(true);
            _lightningSparkRemainingSec = 0.45f;
        }

        private void StepActiveLightningVisuals(float dt)
        {
            if (_lightningBoltRemainingSec > 0.0f)
            {
                _lightningBoltRemainingSec -= dt;
                if (_lightningBoltRemainingSec <= 0.0f)
                {
                    _lightningBoltRemainingSec = 0.0f;
                    if (_lightningBoltGo != null) _lightningBoltGo.SetActive(false);
                }
                else if (_lightningBoltLine != null)
                {
                    float fade01 = Mathf.Clamp01(_lightningBoltRemainingSec / 0.18f);
                    _lightningBoltLine.startWidth = 0.44f * fade01;
                    _lightningBoltLine.endWidth = 0.16f * fade01;
                }
            }

            if (_lightningSparkRemainingSec > 0.0f)
            {
                _lightningSparkRemainingSec -= dt;
                if (_lightningSparkRemainingSec <= 0.0f)
                {
                    _lightningSparkRemainingSec = 0.0f;
                    if (_lightningSparkGo != null) _lightningSparkGo.SetActive(false);
                }
                else if (_lightningSparkLine != null)
                {
                    float fade01 = Mathf.Clamp01(_lightningSparkRemainingSec / 0.45f);
                    _lightningSparkLine.startWidth = 0.18f * fade01;
                    _lightningSparkLine.endWidth = 0.06f * fade01;
                }
            }
        }

        private void StepPlacedWeatherInstrumentsTelemetry(float gameDeltaSeconds)
        {
            if (_placedWeatherInstruments.Count == 0 || gameDeltaSeconds <= 0.0f) return;

            _isWorldVoxelSolidCached ??= IsWorldVoxelSolidAt;
            for (int i = 0; i < _placedWeatherInstruments.Count; i++)
            {
                PlacedWeatherInstrumentRecord rec = _placedWeatherInstruments.GetRecordAt(i);
                AtmosphereCellState cell = _regionalAtmosphereSystem.SampleBilinearAtWorldXZ(rec.Position.X, rec.Position.Z);

                float cellTerrainH = SampleBilinearAtmosphereTerrainHeight(rec.Position.X, rec.Position.Z);
                float sampleSurfaceY = StratocraftFloatingIslandWorldGen.SampleIslandTopSurfaceY(rec.Position.X, rec.Position.Z);
                float towerDeltaY = rec.Position.Y - sampleSurfaceY;
                float effectiveElevationM = Mathf.Max(0.0f, cellTerrainH + (Mathf.Abs(towerDeltaY) > 1.5f ? towerDeltaY : 0.0f));
                float slpNow = WeatherForecastInstrumentsSystem.ComputeSeaLevelReducedPressureHpa(
                    cell.StationPressureHpa, cellTerrainH, cell.AirTempCelsius);
                float stationPressureAtInstrument = Mathf.Abs(towerDeltaY) > 1.5f
                    ? RegionalAtmosphereSimulationSystem.ComputeHydrostaticStationPressureHpa(slpNow, effectiveElevationM, cell.AirTempCelsius)
                    : cell.StationPressureHpa;
                float threeHourDelta = PlacedWeatherInstrumentsSystem.AdvanceBarometer3HourHistory(
                    ref rec, slpNow, _totalSimulatedGameSeconds);

                ZambrettiForecastResult zamb = WeatherForecastInstrumentsSystem.EvaluateZambrettiForecast(
                    slpNow,
                    threeHourDelta,
                    cell.WindVelX,
                    cell.WindVelZ,
                    _currentSolarEphem.Season);

                WeatherForecastInstrumentsSystem.EvaluatePsychrometer(
                    cell.AirTempCelsius,
                    cell.VaporPressureHpa,
                    out _,
                    out float rh01,
                    out float dewPointC,
                    out float lclAboveGroundM);

                bool isEnclosedRoom = !rec.HasOpenSkyAbove && IsPositionEnclosedRoom(rec.Position);
                LocalWindSample3D localWind = DynamicWindFieldSystem.EvaluateLocal3DWind(
                    _regionalAtmosphereSystem,
                    new System.Numerics.Vector3(rec.Position.X, rec.Position.Y + 0.8f, rec.Position.Z),
                    sampleSurfaceY,
                    _totalSimulatedGameSeconds,
                    isEnclosedRoom,
                    _isWorldVoxelSolidCached);
                float windVx = localWind.VelocityMps.X;
                float windVz = localWind.VelocityMps.Z;
                float windSpeed = localWind.SpeedMps;
                byte beaufort = WeatherForecastInstrumentsSystem.EvaluateBeaufortScale0To12(
                    windSpeed,
                    out _,
                    out string beaufortTr);
                WeatherForecastInstrumentsSystem.EvaluateWindCompassDirection8(
                    windVx,
                    windVz,
                    out _,
                    out string compassCode,
                    out string compassFullName);
                float windDeg = (windVx * windVx + windVz * windVz) > 1e-4f
                    ? Mathf.Atan2(-windVx, -windVz) * Mathf.Rad2Deg
                    : 0.0f;
                if (windDeg < 0.0f) windDeg += 360.0f;

                WeatherForecastInstrumentsSystem.StepRainGaugeAccumulation(
                    ref rec.CurrentStormAccumulatedMm,
                    ref rec.Rolling24hAccumulatedMm,
                    ref rec.DryGapTimerGameSec,
                    cell.SurfacePrecipMmPerHour,
                    rec.HasOpenSkyAbove,
                    gameDeltaSeconds);

                PlacedWeatherInstrumentsSystem.ApplyComputedTelemetryAndDna(
                    ref rec,
                    stationPressureAtInstrument,
                    zamb.SeaLevelPressureHpa,
                    zamb.ThreeHourPressureDeltaHpa,
                    zamb.Letter,
                    zamb.Index1To26,
                    zamb.TurkishForecastLabel,
                    zamb.FitzRoyStormWarning,
                    cell.AirTempCelsius,
                    rh01,
                    dewPointC,
                    rec.Position.Y + lclAboveGroundM,
                    windSpeed,
                    windDeg,
                    beaufort,
                    beaufortTr,
                    compassCode,
                    compassFullName,
                    cell.CapeJPerKg,
                    _currentSolarEphem.TotalDayIndex,
                    gameDeltaSeconds);

                _placedWeatherInstruments.SetRecordAt(i, in rec);
            }
        }

        private bool HasOpenSkyAboveWorldCoord(int wx, int startWy, int wz)
        {
            int cx = wx >= 0 ? (wx >> 4) : -(((-wx) + 15) >> 4);
            int cz = wz >= 0 ? (wz >> 4) : -(((-wz) + 15) >> 4);
            int lx = wx - cx * 16;
            int lz = wz - cz * 16;
            if (_skyOcclusionMaps.TryGetValue((cx, cz), out ChunkSkyOcclusionMap256? skyMap) && skyMap != null)
            {
                return skyMap.HasOpenSkyAbove(lx, Mathf.Clamp(startWy - 1, 0, 255), lz);
            }

            if (!_worldChunks.TryGetValue((cx, cz), out uint[]? vox) || vox == null)
            {
                return true;
            }

            int colBase = (lz << 4) | lx;
            int minY = Mathf.Clamp(startWy, 1, MaxEditableVoxelY - 1);
            for (int sy = minY; sy < MaxEditableVoxelY; sy++)
            {
                if (VoxelBitUtility.IsPhysicallySolid(vox[(sy << 8) | colBase]))
                {
                    return false;
                }
            }
            return true;
        }

        private void StepWeatherInstrument3DVisuals()
        {
            int count = Mathf.Min(_weatherInstrumentVisuals.Count, _placedWeatherInstruments.Count);
            for (int i = 0; i < count; i++)
            {
                PlacedWeatherInstrumentVisualEntry vis = _weatherInstrumentVisuals[i];
                if (vis.RootGo == null || vis.MainMf == null) continue;

                PlacedWeatherInstrumentRecord rec = _placedWeatherInstruments.GetRecordAt(i);

                // Canli alt-parca (Ruzgar Gulu, Anemometre 3-Kepce, Kadran Ibresi) rotasyonlari
                if (vis.RotatingVanePivot != null)
                {
                    vis.RotatingVanePivot.localRotation = Quaternion.Euler(0f, rec.WindFromDegrees, 0f);
                }
                if (vis.RotatingCupsPivot != null)
                {
                    vis.RotatingCupsPivot.localRotation = Quaternion.Euler(0f, rec.AnemometerRotorPhaseRad * Mathf.Rad2Deg, 0f);
                }
                if (vis.RotatingNeedlePivot != null)
                {
                    float norm01 = rec.ShapeDna.StageByte / 255.0f;
                    float needleDeg = (norm01 - 0.5f) * 250.0f;
                    vis.RotatingNeedlePivot.localRotation = Quaternion.Euler(0f, 0f, -needleDeg);
                }

                // 3B Mesh DNA (StageByte / ThermalTempByte) anlamli bir esik kadar degistiyse 3B modeli yenile
                int stageDiff = Mathf.Abs(rec.ShapeDna.StageByte - vis.LastRenderedStageByte);
                int tempDiff = Mathf.Abs(rec.ShapeDna.ThermalTempByte - vis.LastRenderedTempByte);
                int threshold = vis.OutputKind == PrimitiveCraftOutputId.WeatherWindVaneAnemometer ? 6 : 2;
                if (stageDiff >= threshold || tempDiff >= threshold)
                {
                    vis.LastRenderedStageByte = rec.ShapeDna.StageByte;
                    vis.LastRenderedTempByte = rec.ShapeDna.ThermalTempByte;
                    PhysicalItemArchetype arch = MapWeatherOutputToArchetype(vis.OutputKind);
                    vis.MainMf.sharedMesh = PhysicalItemMeshFactory.GetOrCreateMesh(arch, 0, in rec.ShapeDna, out _);
                }
            }
        }

        private int FindAimedWeatherInstrumentIndex(float maxReach = 3.6f)
        {
            int count = Mathf.Min(_weatherInstrumentVisuals.Count, _placedWeatherInstruments.Count);
            if (count == 0) return -1;

            Vector3 rayOrigin = PlayerCamera != null ? PlayerCamera.transform.position : transform.position + new Vector3(0f, 1.52f, 0f);
            Vector3 rayDir = PlayerCamera != null ? PlayerCamera.transform.forward : transform.forward;
            if (rayDir.sqrMagnitude < 0.001f) rayDir = Vector3.forward;
            rayDir.Normalize();

            int bestIdx = -1;
            float bestScore = float.MaxValue;
            Vector3 playerChest = transform.position + new Vector3(0f, 0.9f, 0f);

            for (int i = 0; i < count; i++)
            {
                PlacedWeatherInstrumentRecord rec = _placedWeatherInstruments.GetRecordAt(i);
                Vector3 center = new Vector3(rec.Position.X, rec.Position.Y + 0.15f, rec.Position.Z);

                float distPlayer = Vector3.Distance(playerChest, center);
                float distCam = Vector3.Distance(rayOrigin, center);
                if (distPlayer > maxReach && distCam > maxReach + 0.5f) continue;

                Vector3 toInst = center - rayOrigin;
                float along = Vector3.Dot(toInst, rayDir);
                if (along < -0.15f || along > maxReach + 0.65f) continue;

                Vector3 closest = rayOrigin + rayDir * Mathf.Max(0f, along);
                float perp = Vector3.Distance(closest, center);
                if (perp > 0.52f) continue;

                float score = perp * 2.2f + along * 0.25f;
                if (score < bestScore)
                {
                    bestScore = score;
                    bestIdx = i;
                }
            }

            return bestIdx;
        }

        private bool TryHandleWeatherInstrumentInteractKeyE(bool shiftHeld)
        {
            int idx = FindAimedWeatherInstrumentIndex(3.6f);
            if (idx < 0) return false;

            PlacedWeatherInstrumentRecord rec = _placedWeatherInstruments.GetRecordAt(idx);

            // [Shift+E] -> Yagmur Olcer ise hazneyi sifirla; diger aletlerde aleti sok/eline al!
            if (shiftHeld)
            {
                if (rec.OutputKind == PrimitiveCraftOutputId.WeatherRainGauge &&
                    !Input.GetKey(KeyCode.LeftControl) && !Input.GetKey(KeyCode.RightControl))
                {
                    if (_placedWeatherInstruments.TryResetRainGaugeAt(idx, out float clearedMm))
                    {
                        StepWeatherInstrument3DVisuals();
                        _miningCtrl.LastFeedbackText =
                            $"🌧️ Yağmur Ölçer su haznesi boşaltıldı ve sıfırlandı (Önceki Fırtına Birikimi: {clearedMm:0.0} mm -> 0.0 mm).";
                        return true;
                    }
                }

                return TryDismantleWeatherInstrumentAt(idx);
            }

            // [Ctrl+E] -> Herhangi bir meteoroloji aletini veya paratoneri sokup eline al
            if (Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl))
            {
                return TryDismantleWeatherInstrumentAt(idx);
            }

            // [E] -> Canli meteorolojik okuma raporunu bildir
            FormatWeatherInstrumentHudText(in rec, out string titleLine, out string detailLine);
            _miningCtrl.LastFeedbackText = $"{titleLine} — {detailLine}";
            return true;
        }

        private bool TryDismantleWeatherInstrumentAt(int idx)
        {
            if (!_placedWeatherInstruments.TryDismantleOrPickupAt(
                    idx,
                    out PlacedWeatherInstrumentRecord removed))
            {
                return false;
            }

            if (removed.OutputKind == PrimitiveCraftOutputId.MetalLightningRod)
            {
                _convectiveLightningSystem.UnregisterLightningRod(
                    removed.RegisteredRodWorldX,
                    removed.RegisteredRodWorldZ);
            }

            if ((uint)idx < (uint)_weatherInstrumentVisuals.Count)
            {
                if (_weatherInstrumentVisuals[idx].RootGo != null)
                {
                    Destroy(_weatherInstrumentVisuals[idx].RootGo);
                }
                _weatherInstrumentVisuals.RemoveAt(idx);
            }

            _heldWeatherInstrumentForPlacement = removed.OutputKind;
            _heldWeatherInstrumentDna = removed.ShapeDna;
            _miningCtrl.LastFeedbackText =
                $"🔧 {GetWeatherInstrumentDisplayName(removed.OutputKind)} söküldü! İstediğiniz zemine bakıp [Sağ Tık] ile yeniden yerleştirin.";
            return true;
        }

        private void GrantCreativeWeatherInstrumentForPlacement(PrimitiveCraftOutputId kind)
        {
            if (!PrimitiveSurvivalCraftingCatalog.IsWeatherInstrumentOrLightningRod(kind))
            {
                return;
            }

            _heldWeatherInstrumentForPlacement = kind;
            _heldWeatherInstrumentDna = PhysicalItemShapeDna.CreateNatural((uint)(0x4A900 + (int)kind * 7919 + _weatherInstrumentVisuals.Count * 131));
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
            _miningCtrl.LastFeedbackText =
                $"★ KREATİF: {GetWeatherInstrumentDisplayName(kind)} elinizde! Zemine bakıp [Sağ Tık] ile yerleştirin.";
        }

        private bool TryPlaceHeldWeatherInstrumentOnRightClick(bool uiBlocked)
        {
            if (uiBlocked || _heldWeatherInstrumentForPlacement == PrimitiveCraftOutputId.None)
            {
                return false;
            }

            if (!Input.GetMouseButtonDown(1))
            {
                return false;
            }

            Vector3 placePos;
            if (_miningCtrl.HasAimHit && _miningCtrl.AimHit.distance <= 4.5f)
            {
                placePos = _miningCtrl.AimHit.point + _miningCtrl.AimHit.normal * 0.20f;
            }
            else
            {
                Vector3 fwd = transform.forward;
                fwd.y = 0f;
                if (fwd.sqrMagnitude < 0.001f) fwd = Vector3.forward;
                fwd.Normalize();
                float px = transform.position.x + fwd.x * 1.8f;
                float pz = transform.position.z + fwd.z * 1.8f;
                float py = StratocraftFloatingIslandWorldGen.SampleIslandTopSurfaceY(px, pz) + 0.22f;
                placePos = new Vector3(px, py, pz);
            }

            Quaternion rot = Quaternion.Euler(0f, _cameraYaw + 180f, 0f);
            PrimitiveCraftOutputId placedKind = _heldWeatherInstrumentForPlacement;
            if (PlaceWeatherInstrumentInWorld(placedKind, placePos, rot, in _heldWeatherInstrumentDna))
            {
                _heldWeatherInstrumentForPlacement = PrimitiveCraftOutputId.None;
                _miningCtrl.LastFeedbackText =
                    $"✅ {GetWeatherInstrumentDisplayName(placedKind)} dünyaya yerleştirildi! ([E] Oku | [Shift+E / Ctrl+E] Sök)";
                return true;
            }

            return false;
        }

        private void HandleBuildArchitecturalStation(ArchitecturalStationType stationType)
        {
            Vector3 fwd = PlayerCamera != null
                ? new Vector3(PlayerCamera.transform.forward.x, 0f, PlayerCamera.transform.forward.z)
                : new Vector3(transform.forward.x, 0f, transform.forward.z);
            if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward;
            fwd.Normalize();

            Vector3 placePos;
            if (_miningCtrl.HasAimHit && _miningCtrl.AimHit.distance <= 4.5f)
            {
                placePos = _miningCtrl.AimHit.point;
            }
            else
            {
                placePos = transform.position + fwd * 2.2f;
                if (_worldSurfaceResolver.TrySampleHighestSupportBelow(
                        new SysVec3(placePos.x, placePos.y + 2.5f, placePos.z),
                        placePos.y + 3.0f,
                        0.15f,
                        out WorldSurfaceHit hit) && hit.HasHit)
                {
                    placePos.y = hit.SurfaceY;
                }
                else
                {
                    placePos.y = StratocraftFloatingIslandWorldGen.SampleIslandTopSurfaceY(placePos.x, placePos.z) + 0.50f;
                }
            }

            float yawDeg = (PlayerCamera != null ? PlayerCamera.transform.eulerAngles.y : transform.eulerAngles.y) + 180f;
            _timberSiteRigCtrl.TryBuildArchitecturalStation(
                stationType,
                placePos,
                yawDeg,
                _holsterCtrl.IsCreativeMode,
                _holsterCtrl,
                _miningCtrl,
                SharedVoxelMaterial,
                out string fb);
            _miningCtrl.LastFeedbackText = fb;
        }

        private int CountInventoryOrNearbySitePile(InventoryItemKind kind, byte subId, byte sitePileMatId = 0)
        {
            int count = _holsterCtrl.InventoryUi.CountItemInInventory(kind, subId, ignoreSubId: subId == 0);
            if (sitePileMatId != 0)
            {
                bool craneBoost = _timberSiteRigCtrl.HasActiveCraneInRange(transform.position, 14.0f);
                float radius = craneBoost
                    ? SiteStationAndPileRegistry.CraneBoostedPileSupplyRadiusMeters
                    : SiteStationAndPileRegistry.StandardPileSupplyRadiusMeters;
                float rSq = radius * radius;
                SysVec3 pPos = new SysVec3(transform.position.x, transform.position.y, transform.position.z);
                ReadOnlySpan<SiteMaterialPileRecord> piles = _timberSiteRigCtrl.StationsAndPiles.SitePilesSpan;
                for (int i = 0; i < piles.Length; i++)
                {
                    ref readonly SiteMaterialPileRecord pile = ref piles[i];
                    if (!pile.IsActive || pile.CurrentCount <= 0) continue;
                    if (pile.MaterialId != sitePileMatId) continue;
                    if (SysVec3.DistanceSquared(pPos, pile.Position) <= rSq)
                    {
                        count += pile.CurrentCount;
                    }
                }
            }
            return count;
        }

        private bool TryConsumeInventoryOrNearbySitePile(InventoryItemKind kind, byte subId, int amount, byte sitePileMatId = 0)
        {
            if (amount <= 0 || _holsterCtrl.IsCreativeMode) return true;
            int totalAvail = CountInventoryOrNearbySitePile(kind, subId, sitePileMatId);
            if (totalAvail < amount) return false;

            int rem = amount;
            int invAvail = _holsterCtrl.InventoryUi.CountItemInInventory(kind, subId, ignoreSubId: subId == 0);
            int takeInv = Mathf.Min(rem, invAvail);
            if (takeInv > 0 && _holsterCtrl.InventoryUi.TryConsumeItemFromInventory(kind, subId, takeInv, _miningCtrl, ignoreSubId: subId == 0))
            {
                rem -= takeInv;
            }

            if (rem > 0 && sitePileMatId != 0)
            {
                bool craneBoost = _timberSiteRigCtrl.HasActiveCraneInRange(transform.position, 14.0f);
                SysVec3 pPos = new SysVec3(transform.position.x, transform.position.y, transform.position.z);
                while (rem > 0 && _timberSiteRigCtrl.StationsAndPiles.TryConsumeFromNearestSitePile(pPos, sitePileMatId, 1, craneBoost, out _, out _))
                {
                    rem--;
                }
            }
            return rem == 0;
        }

        private bool TryConsumeMortarCharge(out MortarType mortarType)
        {
            mortarType = MortarType.Lime;
            if (_holsterCtrl.IsCreativeMode) return true;

            if (_freeMasonryMortarChargesRemaining > 0)
            {
                _freeMasonryMortarChargesRemaining--;
                return true;
            }

            if (TryConsumeInventoryOrNearbySitePile(InventoryItemKind.MortarBucket, 0, 1, MaterialIdCatalog.LimeMortarStoneWall))
            {
                _freeMasonryMortarChargesRemaining = 3; // 1 kova = 4 tugla/tas yatagi
                return true;
            }

            if (TryConsumeInventoryOrNearbySitePile(InventoryItemKind.SlakedLimePaste, 0, 1))
            {
                _freeMasonryMortarChargesRemaining = 2;
                return true;
            }

            mortarType = MortarType.None;
            return false;
        }

        private bool TryHandleSurvivalConstructionToolOrMaterialClick(bool isRightClick)
        {
            VisualInventorySlot active = _holsterCtrl.InventoryUi.GetActiveHotbarSlot();
            if (active.IsEmpty) return false;

            Ray camRay = PlayerCamera != null
                ? new Ray(PlayerCamera.transform.position, PlayerCamera.transform.forward)
                : new Ray(transform.position + Vector3.up * 1.60f, transform.forward);

            switch (active.Kind)
            {
                case InventoryItemKind.ToolConcreteVibrator:
                {
                    if (_rigidTimberBridge.TryRaycastAimedPiece(camRay, 6.2f, out int pIdx, out _))
                    {
                        _rigidTimberBridge.TryApplyConcreteVibratorWithFeedback(pIdx, out string vibFb);
                        _miningCtrl.LastFeedbackText = vibFb;
                        return true;
                    }
                    if (isRightClick)
                    {
                        _miningCtrl.LastFeedbackText = "Beton vibratörü için taze dökülmüş beton elemana nişan al.";
                        return true;
                    }
                    return false;
                }

                case InventoryItemKind.ToolTorqueWrench:
                {
                    if (_rigidTimberBridge.TryRaycastAimedPiece(camRay, 6.2f, out int pIdx, out _))
                    {
                        _rigidTimberBridge.TryApplyChinkingOrSteelFastener(pIdx, isChinking: false, isTorqueWrench: true, out string torqueFb);
                        _miningCtrl.LastFeedbackText = torqueFb;
                        return true;
                    }
                    if (isRightClick)
                    {
                        _miningCtrl.LastFeedbackText = "Tork anahtarı için çelik H-kolon, kiriş veya trapez sac bulonuna nişan al.";
                        return true;
                    }
                    return false;
                }

                case InventoryItemKind.ToolMasonChisel:
                {
                    if (_rigidTimberBridge.TryRaycastAimedPiece(camRay, 6.2f, out int pIdx, out _))
                    {
                        _rigidTimberBridge.TryApplyMasonChiselTrim(pIdx, out string chiselFb);
                        _miningCtrl.LastFeedbackText = chiselFb;
                        return true;
                    }
                    return false;
                }

                case InventoryItemKind.ToolTrowel:
                case InventoryItemKind.CobMudBall:
                case InventoryItemKind.SlakedLimePaste:
                case InventoryItemKind.QuicklimePowder:
                {
                    if (!_rigidTimberBridge.TryRaycastAimedPiece(camRay, 6.2f, out int pIdx, out _))
                    {
                        return false;
                    }

                    bool shiftHeld = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
                    bool creative = _holsterCtrl.IsCreativeMode;

                    if (active.Kind != InventoryItemKind.CobMudBall &&
                        _selectedWallPaintColorId >= 1 &&
                        _selectedWallPaintColorId <= 8)
                    {
                        int availPaint = creative
                            ? 64
                            : CountInventoryOrNearbySitePile(InventoryItemKind.SlakedLimePaste, 0) +
                              CountInventoryOrNearbySitePile(InventoryItemKind.QuicklimePowder, 0);
                        if (_rigidTimberBridge.TryPaintWallSurface(
                                pIdx,
                                _selectedWallPaintColorId,
                                batchWallFace: shiftHeld,
                                availPaint,
                                out int consumedCharges,
                                out _,
                                out string paintFb))
                        {
                            if (!creative && consumedCharges > 0)
                            {
                                int limeHave = CountInventoryOrNearbySitePile(InventoryItemKind.SlakedLimePaste, 0);
                                int takeLime = Mathf.Min(consumedCharges, limeHave);
                                if (takeLime > 0) TryConsumeInventoryOrNearbySitePile(InventoryItemKind.SlakedLimePaste, 0, takeLime);
                                int remPaint = consumedCharges - takeLime;
                                if (remPaint > 0) TryConsumeInventoryOrNearbySitePile(InventoryItemKind.QuicklimePowder, 0, remPaint);
                            }
                            _miningCtrl.LastFeedbackText = paintFb;
                            return true;
                        }
                        _miningCtrl.LastFeedbackText = paintFb;
                        return true;
                    }

                    if (TryApplySurvivalPlasterOnPiece(pIdx, active.Kind, shiftHeld, out string plasterFb))
                    {
                        _timberInteriorCtrl.RecomputeThermalState(_rigidTimberBridge, transform.position);
                        _miningCtrl.LastFeedbackText = plasterFb;
                        return true;
                    }
                    if (!string.IsNullOrEmpty(plasterFb))
                    {
                        _miningCtrl.LastFeedbackText = plasterFb;
                        return true;
                    }
                    return false;
                }
            }

            if (!isRightClick) return false;

            if (active.Kind == InventoryItemKind.ChinkingMossClay)
            {
                if (_rigidTimberBridge.TryRaycastAimedPiece(camRay, 6.2f, out int pIdx, out _))
                {
                    if (_rigidTimberBridge.TryApplyChinkingOrSteelFastener(pIdx, isChinking: true, isTorqueWrench: false, out string chinkFb))
                    {
                        if (!_holsterCtrl.IsCreativeMode)
                        {
                            _holsterCtrl.InventoryUi.TryConsumeActiveHotbarSlot(1);
                        }
                        _timberInteriorCtrl.RecomputeThermalState(_rigidTimberBridge, transform.position);
                    }
                    _miningCtrl.LastFeedbackText = chinkFb;
                    return true;
                }
                return false;
            }

            if (active.Kind == InventoryItemKind.SteelGuyWireBrace)
            {
                if (_rigidTimberBridge.TryRaycastAimedPiece(camRay, 6.2f, out int pIdx, out _))
                {
                    if (_rigidTimberBridge.TryApplyChinkingOrSteelFastener(pIdx, isChinking: false, isTorqueWrench: false, out string guyFb))
                    {
                        if (!_holsterCtrl.IsCreativeMode)
                        {
                            _holsterCtrl.InventoryUi.TryConsumeActiveHotbarSlot(1);
                        }
                    }
                    _miningCtrl.LastFeedbackText = guyFb;
                    return true;
                }
                _miningCtrl.LastFeedbackText = "Geçici çelik rüzgâr gergisi için dikili Çelik H-Kolona nişan al.";
                return true;
            }

            if (active.Kind == InventoryItemKind.FreshConcreteBucket)
            {
                if (_rigidTimberBridge.TryRaycastAimedPiece(camRay, 6.2f, out int pIdx, out _) &&
                    _rigidTimberBridge.TryPourConcreteOnPiece(pIdx, 0.25f, _holsterCtrl.IsCreativeMode, out _, out bool isFullPour, out string pourFb))
                {
                    TryConsumeInventoryOrNearbySitePile(InventoryItemKind.FreshConcreteBucket, 0, 1);
                    if (isFullPour)
                    {
                        _blueprintPlannerCtrl.SyncBuiltNodesFromWorld(_rigidTimberBridge, _timberInteriorCtrl, _miningCtrl);
                    }
                    _miningCtrl.LastFeedbackText = pourFb;
                    return true;
                }
            }

            return false;
        }

        private bool TryApplySurvivalPlasterOnPiece(int anchorIdx, InventoryItemKind heldKind, bool batchWallFace, out string feedback)
        {
            bool creative = _holsterCtrl.IsCreativeMode;
            bool hasTrowel = heldKind == InventoryItemKind.ToolTrowel ||
                             _holsterCtrl.InventoryUi.CountItemInInventory(InventoryItemKind.ToolTrowel, 0, ignoreSubId: true) > 0;

            if (heldKind == InventoryItemKind.CobMudBall)
            {
                int budget = creative ? 64 : CountInventoryOrNearbySitePile(InventoryItemKind.CobMudBall, 0);
                if (_rigidTimberBridge.TryApplyUniversalWallPlaster(
                        anchorIdx, (byte)WallPlasterStage.ClayStrawPlasterWet, batchWallFace, hasTrowel, budget,
                        out int used, out _, out feedback))
                {
                    if (!creative && used > 0) TryConsumeInventoryOrNearbySitePile(InventoryItemKind.CobMudBall, 0, used);
                    return true;
                }
                return false;
            }

            if (heldKind == InventoryItemKind.SlakedLimePaste || heldKind == InventoryItemKind.QuicklimePowder)
            {
                int budget = creative ? 64 : CountInventoryOrNearbySitePile(heldKind, 0);
                if (_rigidTimberBridge.TryApplyUniversalWallPlaster(
                        anchorIdx, (byte)WallPlasterStage.LimeWashedPlaster, batchWallFace, hasTrowel, budget,
                        out int used, out _, out feedback))
                {
                    if (!creative && used > 0) TryConsumeInventoryOrNearbySitePile(heldKind, 0, used);
                    return true;
                }
                return false;
            }

            // ToolTrowel: once ince kirec badana dene (slaked lime/quicklime varsa), kaba siva gerekiyorsa CobMudBall kullan
            int limeBudget = creative
                ? 64
                : CountInventoryOrNearbySitePile(InventoryItemKind.SlakedLimePaste, 0) +
                  CountInventoryOrNearbySitePile(InventoryItemKind.QuicklimePowder, 0);
            if (limeBudget > 0 &&
                _rigidTimberBridge.TryApplyUniversalWallPlaster(
                    anchorIdx, (byte)WallPlasterStage.LimeWashedPlaster, batchWallFace, hasTrowel: true, limeBudget,
                    out int usedLime, out _, out feedback))
            {
                if (!creative && usedLime > 0)
                {
                    int pasteHave = CountInventoryOrNearbySitePile(InventoryItemKind.SlakedLimePaste, 0);
                    int takePaste = Mathf.Min(usedLime, pasteHave);
                    if (takePaste > 0) TryConsumeInventoryOrNearbySitePile(InventoryItemKind.SlakedLimePaste, 0, takePaste);
                    int rem = usedLime - takePaste;
                    if (rem > 0) TryConsumeInventoryOrNearbySitePile(InventoryItemKind.QuicklimePowder, 0, rem);
                }
                return true;
            }

            int cobBudget = creative ? 64 : CountInventoryOrNearbySitePile(InventoryItemKind.CobMudBall, 0);
            if (cobBudget > 0 &&
                _rigidTimberBridge.TryApplyUniversalWallPlaster(
                    anchorIdx, (byte)WallPlasterStage.ClayStrawPlasterWet, batchWallFace, hasTrowel: true, cobBudget,
                    out int usedCob, out _, out feedback))
            {
                if (!creative && usedCob > 0) TryConsumeInventoryOrNearbySitePile(InventoryItemKind.CobMudBall, 0, usedCob);
                return true;
            }

            feedback = "Sıva için çantada Samanlı Kil Harcı (CobMudBall) veya Sönmüş Kireç Macunu (SlakedLimePaste) gerekir.";
            return false;
        }

        private bool TryPlaceFreeWorldConstructionMaterialRightClick()
        {
            VisualInventorySlot active = _holsterCtrl.InventoryUi.GetActiveHotbarSlot();
            if (active.IsEmpty) return false;

            bool isMasonry = active.Kind is InventoryItemKind.FiredBrick or InventoryItemKind.AshlarBlock;
            bool isMortar = active.Kind == InventoryItemKind.MortarBucket;
            bool isFormwork = active.Kind == InventoryItemKind.PlywoodSheathingPanel;
            bool isRebar = active.Kind == InventoryItemKind.SteelRebarBundle;
            bool isShoring = active.Kind == InventoryItemKind.TelescopicShoringProp;
            bool isSteelCol = active.Kind == InventoryItemKind.SteelHBeamColumn;
            bool isConcrete = active.Kind == InventoryItemKind.FreshConcreteBucket;

            if (!isMasonry && !isMortar && !isFormwork && !isRebar && !isShoring && !isSteelCol && !isConcrete)
            {
                return false;
            }

            if (_wheelbarrowCtrl.HasAimedWheelbarrow(PlayerCamera, transform.position, out _, out _) ||
                _windmillCtrl.HasAimedWindmill(PlayerCamera, transform.position, out _))
            {
                return false;
            }

            Ray camRay = PlayerCamera != null
                ? new Ray(PlayerCamera.transform.position, PlayerCamera.transform.forward)
                : new Ray(transform.position + Vector3.up * 1.60f, transform.forward);

            bool hitPiece = _rigidTimberBridge.TryRaycastAnyPiece(camRay.origin, camRay.direction, 6.2f, out int hitIdx, out Vector3 hitPt, out Vector3 hitNrm, out _);
            Vector3 basePt;
            Vector3 surfNrm = Vector3.up;
            bool isGrounded = false;
            if (hitPiece)
            {
                basePt = hitPt;
                surfNrm = hitNrm.sqrMagnitude > 1e-4f ? hitNrm.normalized : Vector3.up;
            }
            else if (_miningCtrl.HasAimHit && _miningCtrl.AimHit.distance <= 6.2f)
            {
                basePt = _miningCtrl.AimHit.point;
                surfNrm = _miningCtrl.AimHit.normal.sqrMagnitude > 1e-4f ? _miningCtrl.AimHit.normal.normalized : Vector3.up;
                isGrounded = true;
            }
            else
            {
                return false;
            }

            float yawSnap = Mathf.Round((PlayerCamera != null ? PlayerCamera.transform.eulerAngles.y : transform.eulerAngles.y) / 90f) * 90f;
            Quaternion rot = Quaternion.Euler(0f, yawSnap, 0f);
            bool creative = _holsterCtrl.IsCreativeMode;

            if (isMasonry || isMortar)
            {
                InventoryItemKind blockKind = isMortar
                    ? (CountInventoryOrNearbySitePile(InventoryItemKind.FiredBrick, 0, MaterialIdCatalog.FiredClayBrick) > 0
                        ? InventoryItemKind.FiredBrick
                        : InventoryItemKind.AshlarBlock)
                    : active.Kind;
                byte pileMat = blockKind == InventoryItemKind.FiredBrick ? MaterialIdCatalog.FiredClayBrick : MaterialIdCatalog.CutAshlarStone;
                if (!creative && CountInventoryOrNearbySitePile(blockKind, 0, pileMat) <= 0)
                {
                    _miningCtrl.LastFeedbackText = "Harçla örmek için çantada veya yığında Pişmiş Tuğla / Kesme Taş gerekir!";
                    return true;
                }

                bool isBrick = blockKind == InventoryItemKind.FiredBrick;
                Vector3 he = isBrick
                    ? new Vector3(CourseAssistPreviewSession.DefaultBrickLengthM * 0.5f, CourseAssistPreviewSession.DefaultBrickHeightM * 0.5f, CourseAssistPreviewSession.DefaultBrickDepthM * 0.5f)
                    : new Vector3(CourseAssistPreviewSession.DefaultAshlarLengthM * 0.5f, CourseAssistPreviewSession.DefaultAshlarHeightM * 0.5f, CourseAssistPreviewSession.DefaultAshlarDepthM * 0.5f);

                Vector3 placePos = basePt + surfNrm * he.y;
                if (hitPiece && surfNrm.y > 0.7f &&
                    (uint)hitIdx < (uint)_rigidTimberBridge.ActivePieceCount &&
                    _rigidTimberBridge.RawPieceRemovedFlags[hitIdx] == 0)
                {
                    ref readonly RigidStructurePiece hitPc = ref _rigidTimberBridge.RawPiecesBuffer[hitIdx];
                    Vector3 hPos = new Vector3(hitPc.Position.X, hitPc.Position.Y, hitPc.Position.Z);
                    Quaternion hRot = new Quaternion(hitPc.Rotation.X, hitPc.Rotation.Y, hitPc.Rotation.Z, hitPc.Rotation.W);
                    rot = hRot;
                    Vector3 tangent = rot * Vector3.right;
                    placePos = hPos + Vector3.up * (he.y * 2f) + tangent * (he.x * 0.5f);
                }

                if (!creative && !TryConsumeInventoryOrNearbySitePile(blockKind, 0, 1, pileMat))
                {
                    return false;
                }

                bool hasMortar = TryConsumeMortarCharge(out MortarType mortar);
                float cure01 = creative ? 1f : (hasMortar ? 0.25f : 0.0f);
                byte matId = isBrick ? MaterialIdCatalog.FiredClayBrick : MaterialIdCatalog.CutAshlarStone;

                if (_rigidTimberBridge.TryPlaceArchitecturalSchoolPiece(
                        placePos, rot, he, RigidTimberPieceKind.MasonryBlock, matId,
                        StructuralElementRole.AshlarMasonryWall, mortar, cure01,
                        TemporarySupportFlags.None, isGrounded, isCylinder: false,
                        _worldChunks, SharedVoxelMaterial, out _))
                {
                    _miningCtrl.LastFeedbackText = hasMortar
                        ? $"🧱 {(isBrick ? "Tuğla" : "Kesme Taş")} harçlı şaşırtmalı yerleştirildi!"
                        : $"🧱 {(isBrick ? "Tuğla" : "Kesme Taş")} kuru yerleştirildi (harç kovası eklersen kilitlenir).";
                    return true;
                }
                return false;
            }

            if (isConcrete)
            {
                if (!creative && !TryConsumeInventoryOrNearbySitePile(InventoryItemKind.FreshConcreteBucket, 0, 1))
                {
                    return false;
                }
                Vector3 he = new Vector3(0.42f, 0.22f, 0.42f);
                Vector3 placePos = basePt + surfNrm * he.y;
                byte matId = creative ? MaterialIdCatalog.CuredReinforcedConcrete : MaterialIdCatalog.WetPortlandConcrete;
                if (_rigidTimberBridge.TryPlaceArchitecturalSchoolPiece(
                        placePos, rot, he, RigidTimberPieceKind.ConcreteElement, matId,
                        StructuralElementRole.TimberRingBeam, MortarType.PortlandConcrete,
                        creative ? 1f : 0.05f,
                        creative ? TemporarySupportFlags.IsVibratedConcrete : TemporarySupportFlags.None,
                        isGrounded: true, isCylinder: false, _worldChunks, SharedVoxelMaterial, out int concIdx))
                {
                    if (!creative)
                    {
                        _rigidTimberBridge.SetPieceFillAndPaint(concIdx, 0.25f, 0);
                    }
                    _miningCtrl.LastFeedbackText = creative
                        ? "Beton blok yerleştirildi."
                        : "🪣 Serbest beton dökümü başlatıldı (%25 doldu) — %100 için üzerine tekrar dökün!";
                    return true;
                }
                return false;
            }

            // Formwork / Rebar / Shoring / SteelHColumn serbest dunya yerlesimi
            RigidTimberPieceKind fk;
            byte fMat;
            StructuralElementRole fRole;
            Vector3 fHe;
            bool fCyl;
            if (isFormwork)
            {
                fk = RigidTimberPieceKind.FormworkPanel;
                fMat = MaterialIdCatalog.FormworkTimberBoard;
                fRole = StructuralElementRole.ConcreteColumnFormwork;
                fHe = new Vector3(0.45f, 0.65f, 0.04f);
                fCyl = false;
            }
            else if (isRebar)
            {
                fk = RigidTimberPieceKind.ConcreteElement;
                fMat = MaterialIdCatalog.SteelRebarMesh;
                fRole = StructuralElementRole.RebarColumnCage;
                fHe = new Vector3(0.16f, 0.90f, 0.16f);
                fCyl = true;
            }
            else if (isShoring)
            {
                fk = RigidTimberPieceKind.ShoringProp;
                fMat = MaterialIdCatalog.Steel;
                fRole = StructuralElementRole.TelescopicShoringProp;
                fHe = new Vector3(0.08f, 1.35f, 0.08f);
                fCyl = true;
            }
            else
            {
                fk = RigidTimberPieceKind.SteelHBeam;
                fMat = MaterialIdCatalog.Steel;
                fRole = StructuralElementRole.SteelHBeamColumn;
                fHe = new Vector3(0.14f, 1.45f, 0.14f);
                fCyl = false;
            }

            if (!creative && !TryConsumeInventoryOrNearbySitePile(active.Kind, 0, 1))
            {
                return false;
            }

            TemporarySupportFlags fFlags = (isFormwork || isShoring) ? TemporarySupportFlags.TemporarySupport : TemporarySupportFlags.None;
            Vector3 fPos = basePt + surfNrm * fHe.y;
            if (_rigidTimberBridge.TryPlaceArchitecturalSchoolPiece(
                    fPos, rot, fHe, fk, fMat, fRole, MortarType.None, 1f, fFlags,
                    isGrounded, fCyl, _worldChunks, SharedVoxelMaterial, out _))
            {
                _miningCtrl.LastFeedbackText = $"Serbest yapı elemanı yerleştirildi: {active.Kind}";
                return true;
            }
            return false;
        }

        private bool TryPlaceHeldSchoolMaterialOnBlueprintDagRightClick()
        {
            if (!_blueprintPlannerCtrl.TryGetCrosshairReadyDagNode(out BlueprintDagNode dagNode, out BlueprintNodeSpec nodeSpec))
                return false;

            if (dagNode.PrimaryTool < DagRequiredTool.MasonryBlockAndMortar)
                return false;

            if (!_blueprintPlannerCtrl.TryGetHeldConstructionTool(out DagRequiredTool heldTool) || heldTool != dagNode.PrimaryTool)
                return false;

            VisualInventorySlot active = _holsterCtrl.InventoryUi.GetActiveHotbarSlot();
            if (active.Kind == InventoryItemKind.ToolConcreteVibrator ||
                active.Kind == InventoryItemKind.ToolTorqueWrench ||
                active.Kind == InventoryItemKind.ToolTrowel ||
                active.Kind == InventoryItemKind.SlakedLimePaste ||
                active.Kind == InventoryItemKind.QuicklimePowder ||
                active.Kind == InventoryItemKind.ChinkingMossClay ||
                active.Kind == InventoryItemKind.SteelGuyWireBrace)
            {
                return false;
            }

            bool creative = _holsterCtrl.IsCreativeMode;
            if (!creative)
            {
                if (active.Kind == InventoryItemKind.MortarBucket)
                {
                    if (CountInventoryOrNearbySitePile(InventoryItemKind.FiredBrick, 0, MaterialIdCatalog.FiredClayBrick) > 0)
                    {
                        TryConsumeInventoryOrNearbySitePile(InventoryItemKind.FiredBrick, 0, 1, MaterialIdCatalog.FiredClayBrick);
                    }
                    else if (CountInventoryOrNearbySitePile(InventoryItemKind.AshlarBlock, 0, MaterialIdCatalog.CutAshlarStone) > 0)
                    {
                        TryConsumeInventoryOrNearbySitePile(InventoryItemKind.AshlarBlock, 0, 1, MaterialIdCatalog.CutAshlarStone);
                    }
                    else
                    {
                        _miningCtrl.LastFeedbackText = "Harç kovasıyla duvar örmek için çantada Pişmiş Tuğla veya Kesme Taş gerekir!";
                        return false;
                    }
                    TryConsumeMortarCharge(out _);
                }
                else
                {
                    if (!TryConsumeInventoryOrNearbySitePile(active.Kind, active.SubId, 1))
                    {
                        _miningCtrl.LastFeedbackText = "Malzeme kalmadi — canta veya [B] katalogdan sec!";
                        return false;
                    }
                    if (dagNode.ElementKind is PlanElementKind.MasonryWallBlock or PlanElementKind.MasonryPier or PlanElementKind.ArchVoussoirStone or PlanElementKind.ArchKeystone)
                    {
                        TryConsumeMortarCharge(out _);
                    }
                }
            }

            ResolveSchoolPiecePhysicsMapping(
                dagNode.ElementKind,
                active.Kind,
                out RigidTimberPieceKind rKind,
                out byte matId,
                out StructuralElementRole role,
                out MortarType mortar,
                out float cure01,
                out TemporarySupportFlags tempFlags,
                out bool isCyl);

            Vector3 pos = new Vector3(nodeSpec.Position.X, nodeSpec.Position.Y, nodeSpec.Position.Z);
            Quaternion rot = new Quaternion(nodeSpec.Rotation.X, nodeSpec.Rotation.Y, nodeSpec.Rotation.Z, nodeSpec.Rotation.W);
            Vector3 he = new Vector3(nodeSpec.HalfExtents.X, nodeSpec.HalfExtents.Y, nodeSpec.HalfExtents.Z);
            if (he.sqrMagnitude < 1e-5f)
            {
                float rad = Mathf.Max(0.08f, nodeSpec.DiameterM * 0.5f);
                he = new Vector3(rad, Mathf.Max(0.15f, nodeSpec.LengthM * 0.5f), rad);
            }

            if (!_rigidTimberBridge.TryPlaceArchitecturalSchoolPiece(
                    pos, rot, he, rKind, matId, role, mortar, cure01, tempFlags,
                    nodeSpec.IsGrounded, isCyl, _worldChunks, SharedVoxelMaterial, out int placedIdx))
            {
                return false;
            }

            if (!creative &&
                rKind == RigidTimberPieceKind.ConcreteElement &&
                active.Kind == InventoryItemKind.FreshConcreteBucket &&
                dagNode.ElementKind is PlanElementKind.ConcreteFoundationSlab or PlanElementKind.ConcreteSlabDeck or PlanElementKind.ConcreteColumn)
            {
                _rigidTimberBridge.SetPieceFillAndPaint(placedIdx, 0.25f, 0);
                _miningCtrl.LastFeedbackText = "🪣 Sıvı beton dökümü başlatıldı (%25 doldu) — %100 için tekrar dök veya [Tab]→[Enter] kullan!";
                return true;
            }

            _blueprintPlannerCtrl.MarkDagNodeBuiltById(dagNode.NodeId);
            _miningCtrl.LastFeedbackText = $"Plan parcasi yerlestirildi: {dagNode.ElementKind}";
            return true;
        }

        private void ResolveSchoolPiecePhysicsMapping(
            PlanElementKind kind,
            InventoryItemKind heldItem,
            out RigidTimberPieceKind rKind,
            out byte matId,
            out StructuralElementRole role,
            out MortarType mortar,
            out float cure01,
            out TemporarySupportFlags tempFlags,
            out bool isCyl)
        {
            bool creative = _holsterCtrl.IsCreativeMode;
            switch (kind)
            {
                case PlanElementKind.MasonryWallBlock:
                    rKind = RigidTimberPieceKind.MasonryBlock;
                    matId = heldItem == InventoryItemKind.FiredBrick ? MaterialIdCatalog.FiredClayBrick : MaterialIdCatalog.CutAshlarStone;
                    role = StructuralElementRole.AshlarMasonryWall;
                    mortar = MortarType.Lime;
                    cure01 = creative ? 1f : 0.25f;
                    tempFlags = TemporarySupportFlags.None;
                    isCyl = false;
                    break;
                case PlanElementKind.MasonryPier:
                    rKind = RigidTimberPieceKind.MasonryBlock;
                    matId = MaterialIdCatalog.CutAshlarStone;
                    role = StructuralElementRole.AshlarMasonryWall;
                    mortar = MortarType.Lime;
                    cure01 = creative ? 1f : 0.40f;
                    tempFlags = TemporarySupportFlags.None;
                    isCyl = false;
                    break;
                case PlanElementKind.ArchCenteringFrame:
                    rKind = RigidTimberPieceKind.FormworkPanel;
                    matId = MaterialIdCatalog.FormworkTimberBoard;
                    role = StructuralElementRole.WoodenArchCentering;
                    mortar = MortarType.None;
                    cure01 = 1f;
                    tempFlags = TemporarySupportFlags.TemporarySupport;
                    isCyl = false;
                    break;
                case PlanElementKind.ArchVoussoirStone:
                    rKind = RigidTimberPieceKind.ArchVoussoir;
                    matId = MaterialIdCatalog.CutAshlarStone;
                    role = StructuralElementRole.ArchVoussoir;
                    mortar = MortarType.Lime;
                    cure01 = creative ? 1f : 0.35f;
                    tempFlags = TemporarySupportFlags.None;
                    isCyl = false;
                    break;
                case PlanElementKind.ArchKeystone:
                    rKind = RigidTimberPieceKind.ArchKeystone;
                    matId = MaterialIdCatalog.CutAshlarStone;
                    role = StructuralElementRole.ArchKeystone;
                    mortar = MortarType.Lime;
                    cure01 = creative ? 1f : 0.50f;
                    tempFlags = TemporarySupportFlags.None;
                    isCyl = false;
                    break;
                case PlanElementKind.ConcreteFoundationSlab:
                case PlanElementKind.ConcreteSlabDeck:
                    rKind = RigidTimberPieceKind.ConcreteElement;
                    matId = creative ? MaterialIdCatalog.CuredReinforcedConcrete : MaterialIdCatalog.WetPortlandConcrete;
                    role = StructuralElementRole.TimberRingBeam;
                    mortar = MortarType.PortlandConcrete;
                    cure01 = creative ? 1f : 0.05f;
                    tempFlags = creative ? TemporarySupportFlags.IsVibratedConcrete : TemporarySupportFlags.None;
                    isCyl = false;
                    break;
                case PlanElementKind.ConcreteColumn:
                    rKind = RigidTimberPieceKind.ConcreteElement;
                    matId = creative ? MaterialIdCatalog.CuredReinforcedConcrete : MaterialIdCatalog.WetPortlandConcrete;
                    role = StructuralElementRole.TimberRingBeam;
                    mortar = MortarType.PortlandConcrete;
                    cure01 = creative ? 1f : 0.15f;
                    tempFlags = creative ? TemporarySupportFlags.IsVibratedConcrete : TemporarySupportFlags.None;
                    isCyl = false;
                    break;
                case PlanElementKind.FormworkPanel:
                    rKind = RigidTimberPieceKind.FormworkPanel;
                    matId = MaterialIdCatalog.FormworkTimberBoard;
                    role = StructuralElementRole.ConcreteColumnFormwork;
                    mortar = MortarType.None;
                    cure01 = 1f;
                    tempFlags = TemporarySupportFlags.TemporarySupport;
                    isCyl = false;
                    break;
                case PlanElementKind.RebarCage:
                    rKind = RigidTimberPieceKind.ConcreteElement;
                    matId = MaterialIdCatalog.SteelRebarMesh;
                    role = StructuralElementRole.RebarColumnCage;
                    mortar = MortarType.None;
                    cure01 = 1f;
                    tempFlags = TemporarySupportFlags.None;
                    isCyl = true;
                    break;
                case PlanElementKind.ShoringProp:
                    rKind = RigidTimberPieceKind.ShoringProp;
                    matId = MaterialIdCatalog.Steel;
                    role = StructuralElementRole.TelescopicShoringProp;
                    mortar = MortarType.None;
                    cure01 = 1f;
                    tempFlags = TemporarySupportFlags.TemporarySupport;
                    isCyl = true;
                    break;
                case PlanElementKind.SteelHColumn:
                    rKind = RigidTimberPieceKind.SteelHBeam;
                    matId = MaterialIdCatalog.Steel;
                    role = StructuralElementRole.SteelHBeamColumn;
                    mortar = MortarType.None;
                    cure01 = 1f;
                    tempFlags = TemporarySupportFlags.None;
                    isCyl = false;
                    break;
                case PlanElementKind.SteelXBrace:
                    rKind = RigidTimberPieceKind.SteelHBeam;
                    matId = MaterialIdCatalog.Steel;
                    role = StructuralElementRole.SteelXBrace;
                    mortar = MortarType.None;
                    cure01 = 1f;
                    tempFlags = TemporarySupportFlags.None;
                    isCyl = true;
                    break;
                default:
                    rKind = RigidTimberPieceKind.MasonryBlock;
                    matId = MaterialIdCatalog.CutAshlarStone;
                    role = StructuralElementRole.AshlarMasonryWall;
                    mortar = MortarType.Lime;
                    cure01 = 1f;
                    tempFlags = TemporarySupportFlags.None;
                    isCyl = false;
                    break;
            }
        }

        private static string GetWeatherInstrumentDisplayName(PrimitiveCraftOutputId kind) => kind switch
        {
            PrimitiveCraftOutputId.WeatherBarometer => "Sıvılı Barometre",
            PrimitiveCraftOutputId.WeatherThermometer => "Cam Kapiler Termometre",
            PrimitiveCraftOutputId.WeatherHygrometer => "Psikrometre / Higrometre",
            PrimitiveCraftOutputId.WeatherWindVaneAnemometer => "Rüzgâr Gülü ve 3-Kepçeli Anemometre",
            PrimitiveCraftOutputId.WeatherRainGauge => "Dereceli Yağmur Ölçer (Plüvyometre)",
            PrimitiveCraftOutputId.MetalLightningRod => "Topraklamalı Metal Paratoner",
            _ => "Meteoroloji Aleti"
        };

        private void FormatWeatherInstrumentHudText(
            in PlacedWeatherInstrumentRecord rec,
            out string line1,
            out string line2)
        {
            switch (rec.OutputKind)
            {
                case PrimitiveCraftOutputId.WeatherBarometer:
                {
                    string zambrettiTr = !string.IsNullOrEmpty(rec.LastZambrettiForecastLabel)
                        ? rec.LastZambrettiForecastLabel
                        : "B - Güzel ve Açık Hava";
                    line1 = $"🧭 BAROMETRE: {rec.SeaLevelPressureHpa:0.0} hPa (İstasyon: {rec.StationPressureHpa:0.0} hPa)  |  3s ΔP/Δt: {rec.ThreeHourDeltaHpa:+0.0;-0.0;0.0} hPa";
                    line2 = $"Zambretti Tahmini [{rec.LastZambrettiLetter}]: {zambrettiTr}  |  [E] Oku  |  [Shift+E] Sök";
                    break;
                }
                case PrimitiveCraftOutputId.WeatherThermometer:
                {
                    string frostTag = rec.CurrentTempCelsius <= 0.0f
                        ? " ❄️ [DON UYARISI ≤ 0°C]"
                        : (rec.CurrentTempCelsius >= 35.0f ? " 🔥 [AŞIRI SICAK ≥ 35°C]" : string.Empty);
                    line1 = $"🌡️ TERMOMETRE: {rec.CurrentTempCelsius:0.0} °C{frostTag}";
                    line2 = $"Günlük Min: {rec.DailyMinTempCelsius:0.0} °C  |  Günlük Maks: {rec.DailyMaxTempCelsius:0.0} °C  |  [E] Oku  |  [Shift+E] Sök";
                    break;
                }
                case PrimitiveCraftOutputId.WeatherHygrometer:
                {
                    line1 = $"💧 HİGROMETRE: Bağıl Nem %{rec.RelativeHumidity01 * 100f:0} RH  |  Çiğ Noktası (Td): {rec.DewPointCelsius:0.0} °C";
                    line2 = $"Tahmini Bulut Tabanı (LCL): Y={rec.EstimatedCloudBaseWorldY:0}m  |  Sis Riski: %{rec.FogRisk01 * 100f:0}  |  [E] Oku  |  [Shift+E] Sök";
                    break;
                }
                case PrimitiveCraftOutputId.WeatherWindVaneAnemometer:
                {
                    string beaufortTr = !string.IsNullOrEmpty(rec.LastBeaufortMaritimeLabel)
                        ? rec.LastBeaufortMaritimeLabel
                        : "2 - Hafif Meltem";
                    string compass = !string.IsNullOrEmpty(rec.LastWindCompassFullName)
                        ? rec.LastWindCompassFullName
                        : "Batı (Günbatısı)";
                    line1 = $"🌬️ RÜZGÂR GÜLÜ & ANEMOMETRE: {rec.WindSpeedMps:0.0} m/s ({rec.WindFromDegrees:0}° {compass})";
                    line2 = $"Beaufort {rec.BeaufortScale}/12: {beaufortTr}  |  [E] Oku  |  [Shift+E] Sök";
                    break;
                }
                case PrimitiveCraftOutputId.WeatherRainGauge:
                {
                    string skyState = rec.HasOpenSkyAbove ? "Üstü Açık Gökyüzü" : "⚠️ Çatı Altında (Yağmur Alamaz)";
                    line1 = $"🌧️ YAĞMUR ÖLÇER: Fırtına Birikimi {rec.CurrentStormAccumulatedMm:0.0} mm  |  Son 24s: {rec.Rolling24hAccumulatedMm:0.0} mm";
                    line2 = $"{skyState}  |  [E] Oku  |  [Shift+E] Su Haznesini Boşalt/Sıfırla  |  [Ctrl+E] Sök";
                    break;
                }
                default:
                {
                    line1 = $"⚡ METAL PARATONER: 24m Koruma Konisi Aktif  |  Yakalanan Yıldırım: {rec.InterceptedStrikeCount}";
                    line2 = $"Yerel Konvektif Enerji (CAPE): {_currentPlayerAtmosphereCell.CapeJPerKg} J/kg  |  [E] Kontrol Et  |  [Shift+E] Sök";
                    break;
                }
            }
        }

        private void DrawWeatherInstrumentCrosshairPromptGui(bool showHud, bool uiBlocked)
        {
            if (!showHud || uiBlocked) return;

            int aimedIdx = _cachedAimedWeatherInstrumentIdx;
            if (aimedIdx < 0 && _heldWeatherInstrumentForPlacement == PrimitiveCraftOutputId.None)
            {
                return;
            }

            if (aimedIdx < 0 &&
                (_lastWeatherMode != WeatherPromptMode.Held ||
                 _lastWeatherKind != _heldWeatherInstrumentForPlacement ||
                 string.IsNullOrEmpty(_cachedWeatherLine1)))
            {
                RefreshCachedWeatherInstrumentPrompt(-1);
            }

            if (string.IsNullOrEmpty(_cachedWeatherLine1))
            {
                return;
            }

            if (_weatherInstrumentBannerBoxStyle == null || _weatherInstrumentBannerBoxStyle.normal.background == null)
            {
                _weatherInstrumentBannerBoxStyle = new GUIStyle(GUI.skin.box)
                {
                    alignment = TextAnchor.MiddleCenter,
                    padding = new RectOffset(10, 10, 6, 6)
                };
            }
            if (IsHudStyleBroken(_weatherInstrumentBannerTitleStyle, requiresBackground: false))
            {
                _weatherInstrumentBannerTitleStyle = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.MiddleCenter,
                    fontSize = 13,
                    fontStyle = FontStyle.Bold,
                    normal = { textColor = new Color(0.95f, 0.98f, 1.0f, 1.0f) }
                };
            }
            if (IsHudStyleBroken(_weatherInstrumentBannerSubStyle, requiresBackground: false))
            {
                _weatherInstrumentBannerSubStyle = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.MiddleCenter,
                    fontSize = 12,
                    fontStyle = FontStyle.Bold,
                    normal = { textColor = new Color(0.76f, 0.92f, 1.0f, 0.96f) }
                };
            }

            string line1 = _cachedWeatherLine1;
            string line2 = _cachedWeatherLine2;

            float w = 720f;
            float h = 52f;
            float x = (Screen.width - w) * 0.5f;
            float y = Screen.height * 0.56f;

            Color prev = GUI.color;
            GUI.color = new Color(0.05f, 0.09f, 0.14f, 0.88f);
            GUI.Box(new Rect(x, y, w, h), GUIContent.none, _weatherInstrumentBannerBoxStyle);
            GUI.color = prev;

            GUI.Label(new Rect(x + 8f, y + 5f, w - 16f, 20f), line1, _weatherInstrumentBannerTitleStyle);
            GUI.Label(new Rect(x + 8f, y + 26f, w - 16f, 20f), line2, _weatherInstrumentBannerSubStyle);
        }

        private void DrawTimeScaleBadgeAndCalendarHudGui(bool showHud, bool uiBlocked, bool refreshPeriodicStrings)
        {
            if (!showHud || uiBlocked) return;

            if (refreshPeriodicStrings || string.IsNullOrEmpty(_cachedCalendarHudLine))
            {
                string seasonTr = _currentSolarEphem.Season switch
                {
                    SeasonType.Spring => "İlkbahar",
                    SeasonType.Summer => "Yaz",
                    SeasonType.Autumn => "Sonbahar",
                    _ => "Kış"
                };
                int hour = Mathf.Clamp(Mathf.FloorToInt(_currentSolarEphem.LocalHour0To24), 0, 23);
                int minute = Mathf.Clamp(Mathf.FloorToInt((_currentSolarEphem.LocalHour0To24 - hour) * 60.0f), 0, 59);
                _cachedCalendarHudLine =
                    $"📅 Yıl {_currentSolarEphem.YearIndex + 1} | {seasonTr} Gün {_currentSolarEphem.DayOfSeason + 1}/91 ({hour:00}:{minute:00})";
            }

            if (IsHudStyleBroken(_timeScaleBadgeStyle, requiresBackground: true))
            {
                _timeScaleBadgeStyle = new GUIStyle(GUI.skin.box)
                {
                    fontSize = 12,
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleCenter,
                    normal = { textColor = new Color(1.0f, 0.94f, 0.68f, 0.98f), background = GUI.skin.box.normal.background ?? _hudBackdropTex }
                };
            }

            float topY = _holsterCtrl.IsCreativeMode ? 36f : 8f;
            float cx = Screen.width * 0.5f;
            GUI.Box(new Rect(cx - 175f, topY, 350f, 22f), _cachedCalendarHudLine, _timeScaleBadgeStyle);

            if (Stage1GameSettings.TimeScaleMultiplier > 1.01f)
            {
                if (Mathf.Abs(Stage1GameSettings.TimeScaleMultiplier - _lastCachedTimeScaleVal) > 0.05f ||
                    string.IsNullOrEmpty(_cachedTimeScaleBadgeText))
                {
                    _lastCachedTimeScaleVal = Stage1GameSettings.TimeScaleMultiplier;
                    _cachedTimeScaleBadgeText =
                        $"⏩ ZAMAN AKIŞ HIZI: {_lastCachedTimeScaleVal:0}x  ([ / ] Değiştir | Backspace: 1x)";
                }

                Color prev = GUI.color;
                GUI.color = new Color(1.0f, 0.82f, 0.28f, 0.96f);
                GUI.Box(new Rect(cx - 210f, topY + 24f, 420f, 24f), _cachedTimeScaleBadgeText, _timeScaleBadgeStyle);
                GUI.color = prev;
            }

            if (WaveADeepDiagnosticProbe.Enabled)
            {
                if (refreshPeriodicStrings || string.IsNullOrEmpty(_cachedWaveABadgeText))
                {
                    _cachedWaveABadgeText = WaveADeepDiagnosticProbe.GetLiveBadgeText();
                }
                float badgeY = Stage1GameSettings.TimeScaleMultiplier > 1.01f ? (topY + 50f) : (topY + 26f);
                Color prev = GUI.color;
                GUI.color = new Color(1.0f, 0.36f, 0.30f, 0.96f);
                GUI.Box(new Rect(cx - 260f, badgeY, 520f, 22f), _cachedWaveABadgeText, _timeScaleBadgeStyle);
                GUI.color = prev;
            }
        }

        private void PlayDelayedThunderRumble(float distanceMeters)
        {
            if (_weatherAudioSource == null)
            {
                _weatherAudioSource = GetComponent<AudioSource>();
                if (_weatherAudioSource == null)
                {
                    _weatherAudioSource = gameObject.AddComponent<AudioSource>();
                    _weatherAudioSource.spatialBlend = 0f;
                    _weatherAudioSource.playOnAwake = false;
                }
            }
            if (_weatherAudioSource == null) return;

            if (_thunderRumbleClip == null)
            {
                const int sampleRate = 22050;
                int samples = sampleRate * 2; // 2.0 sn derin gok gurultusu ugultusu
                float[] pcm = new float[samples];
                uint rng = 0x7F4A7C15u;
                float lp1 = 0f;
                float lp2 = 0f;
                for (int i = 0; i < samples; i++)
                {
                    rng = rng * 1664525u + 1013904223u;
                    float white = ((rng & 0xFFFFu) / 32768f) - 1f;
                    lp1 = lp1 * 0.94f + white * 0.06f;
                    lp2 = lp2 * 0.97f + lp1 * 0.03f;
                    float t = i / (float)samples;
                    float burst = MathF.Exp(-t * 2.4f) + 0.45f * MathF.Exp(-MathF.Pow((t - 0.35f) * 6.0f, 2.0f));
                    pcm[i] = Math.Clamp(lp2 * burst * 2.6f, -0.95f, 0.95f);
                }
                _thunderRumbleClip = AudioClip.Create("Sfx_ConvectiveThunderRumble", samples, 1, sampleRate, false);
                _thunderRumbleClip.SetData(pcm, 0);
            }

            float distAtten = Mathf.Clamp(1.0f - distanceMeters / 2200.0f, 0.15f, 1.0f);
            _weatherAudioSource.PlayOneShot(_thunderRumbleClip, distAtten * Stage1GameSettings.AmbientVolume);
        }

        /// <summary>
        /// [F2] Tek Tıkla Tam İnşaat Şantiyesi & Başlangıç Seti:
        /// 1) Önüne 16x16m dümdüz çimen/toprak şantiye zemini açar (ağaç/tepe temizler).
        /// 2) Kürek, Demir Balta, Demir Kazma + 48 Kalas + 32 Taş + 32 Toprak + 32 Yarma Odun + 32 Lif + 32 Çubuk verir.
        /// 3) Önüne Kütük El Arabası kurar ve şantiye kenarına 6x 4.2m Direk + 8x 3.2m Duvar Kütüğü dizer!
        /// </summary>
        public void GrantQuickTimberTestKit()
        {
            ExecuteHouseStagingPreset(1);
        }

        private void PrepareConstructionSitePadAndKit(
            out Vector3 padCenter,
            out float flatY,
            out float houseYaw,
            out Material? sharedMat,
            bool clearExistingStructures = true,
            F2BuildingPresetSchool school = F2BuildingPresetSchool.LogPostAndFill)
        {
            var inv = _holsterCtrl.InventoryUi;

            for (int h = 0; h < Stage1VisualHotbarAndInventoryUi.HotbarSlotCount; h++)
            {
                if (inv.HotbarSlots[h].IsEmpty) continue;
                for (int b = 0; b < Stage1VisualHotbarAndInventoryUi.BackpackSlotCount; b++)
                {
                    if (inv.BackpackSlots[b].IsEmpty)
                    {
                        inv.BackpackSlots[b] = inv.HotbarSlots[h];
                        inv.HotbarSlots[h] = default;
                        break;
                    }
                }
                inv.HotbarSlots[h] = default;
            }

            static VisualInventorySlot MakeKitSlot(InventoryItemKind kind, byte subId, int count) => new VisualInventorySlot
            {
                Kind = kind,
                SubId = subId,
                Count = Mathf.Max(1, count),
                Durability01 = 1.0f,
                ShapeDna = PhysicalItemShapeDna.CreateNatural(((uint)kind * 73856093u) ^ ((uint)subId * 19349663u) ^ 17u)
            };

            void SetHotbarMax(int slotIdx, InventoryItemKind kind, byte subId = 0)
            {
                int maxCnt = Stage1VisualHotbarAndInventoryUi.GetMaxStackCount(kind, subId);
                inv.HotbarSlots[slotIdx] = MakeKitSlot(kind, subId, maxCnt);
            }

            void EnsureInvCount(InventoryItemKind kind, byte subId, int desiredCount)
            {
                int cur = inv.CountItemInInventory(kind, subId);
                if (cur < desiredCount)
                {
                    inv.TryAddHarvestedWorldItem(kind, subId, desiredCount - cur, _miningCtrl);
                }
            }

            if (school == F2BuildingPresetSchool.StoneMasonry)
            {
                SetHotbarMax(0, InventoryItemKind.ToolShovel);
                SetHotbarMax(1, InventoryItemKind.ToolPickaxe);
                SetHotbarMax(2, InventoryItemKind.ToolTrowel);
                SetHotbarMax(3, InventoryItemKind.ToolMasonChisel);
                SetHotbarMax(4, InventoryItemKind.AshlarBlock);
                SetHotbarMax(5, InventoryItemKind.FiredBrick);
                SetHotbarMax(6, InventoryItemKind.MortarBucket);
                SetHotbarMax(7, InventoryItemKind.WoodenArchCentering);
                SetHotbarMax(8, InventoryItemKind.RoofTile);

                EnsureInvCount(InventoryItemKind.AshlarBlock, 0, 128);
                EnsureInvCount(InventoryItemKind.FiredBrick, 0, 64);
                EnsureInvCount(InventoryItemKind.MortarBucket, 0, 32);
                EnsureInvCount(InventoryItemKind.WoodenArchCentering, 0, 8);
                EnsureInvCount(InventoryItemKind.RoofTile, 0, 64);
                EnsureInvCount(InventoryItemKind.SlakedLimePaste, 0, 24);
                EnsureInvCount(InventoryItemKind.CobMudBall, 0, 16);
                EnsureInvCount(InventoryItemKind.TimberBeam, 0, 24);
                EnsureInvCount(InventoryItemKind.TimberPlank, 0, 48);
                EnsureInvCount(InventoryItemKind.ToolStoneHammer, 0, 1);
                EnsureInvCount(InventoryItemKind.DoorKit, 0, 2);
                EnsureInvCount(InventoryItemKind.WindowKit, 0, 4);
                EnsureInvCount(InventoryItemKind.StairKit, 0, 1);
                EnsureInvCount(InventoryItemKind.FoodRawMeat, 0, 4);
            }
            else if (school == F2BuildingPresetSchool.ReinforcedConcrete)
            {
                SetHotbarMax(0, InventoryItemKind.ToolShovel);
                SetHotbarMax(1, InventoryItemKind.ToolConcreteVibrator);
                SetHotbarMax(2, InventoryItemKind.ToolTrowel);
                SetHotbarMax(3, InventoryItemKind.FreshConcreteBucket);
                SetHotbarMax(4, InventoryItemKind.SteelRebarBundle);
                SetHotbarMax(5, InventoryItemKind.PlywoodSheathingPanel);
                SetHotbarMax(6, InventoryItemKind.TelescopicShoringProp);
                SetHotbarMax(7, InventoryItemKind.FiredBrick);
                SetHotbarMax(8, InventoryItemKind.MortarBucket);

                EnsureInvCount(InventoryItemKind.FreshConcreteBucket, 0, 96);
                EnsureInvCount(InventoryItemKind.PortlandCementBag, 0, 32);
                EnsureInvCount(InventoryItemKind.SteelRebarBundle, 0, 64);
                EnsureInvCount(InventoryItemKind.PlywoodSheathingPanel, 0, 64);
                EnsureInvCount(InventoryItemKind.TelescopicShoringProp, 0, 32);
                EnsureInvCount(InventoryItemKind.FiredBrick, 0, 128);
                EnsureInvCount(InventoryItemKind.MortarBucket, 0, 32);
                EnsureInvCount(InventoryItemKind.SlakedLimePaste, 0, 24);
                EnsureInvCount(InventoryItemKind.CobMudBall, 0, 16);
                EnsureInvCount(InventoryItemKind.DoorKit, 0, 2);
                EnsureInvCount(InventoryItemKind.WindowKit, 0, 4);
                EnsureInvCount(InventoryItemKind.StairKit, 0, 1);
                EnsureInvCount(InventoryItemKind.FoodRawMeat, 0, 4);
            }
            else if (school == F2BuildingPresetSchool.SteelFrame)
            {
                SetHotbarMax(0, InventoryItemKind.ToolShovel);
                SetHotbarMax(1, InventoryItemKind.ToolTorqueWrench);
                SetHotbarMax(2, InventoryItemKind.ToolTrowel);
                SetHotbarMax(3, InventoryItemKind.SteelHBeamColumn);
                SetHotbarMax(4, InventoryItemKind.SteelXBraceAndDeck);
                SetHotbarMax(5, InventoryItemKind.SteelAnchorBoltSet);
                SetHotbarMax(6, InventoryItemKind.FreshConcreteBucket);
                SetHotbarMax(7, InventoryItemKind.FiredBrick);
                SetHotbarMax(8, InventoryItemKind.MortarBucket);

                EnsureInvCount(InventoryItemKind.SteelHBeamColumn, 0, 64);
                EnsureInvCount(InventoryItemKind.SteelXBraceAndDeck, 0, 64);
                EnsureInvCount(InventoryItemKind.SteelAnchorBoltSet, 0, 64);
                EnsureInvCount(InventoryItemKind.FreshConcreteBucket, 0, 32);
                EnsureInvCount(InventoryItemKind.FiredBrick, 0, 128);
                EnsureInvCount(InventoryItemKind.MortarBucket, 0, 32);
                EnsureInvCount(InventoryItemKind.SlakedLimePaste, 0, 24);
                EnsureInvCount(InventoryItemKind.CobMudBall, 0, 16);
                EnsureInvCount(InventoryItemKind.DoorKit, 0, 2);
                EnsureInvCount(InventoryItemKind.WindowKit, 0, 4);
                EnsureInvCount(InventoryItemKind.StairKit, 0, 1);
                EnsureInvCount(InventoryItemKind.FoodRawMeat, 0, 4);
            }
            else
            {
                // Sutunlu Kutuk & Yigma Canti: Ahsap marangozluk aletleri & yeterli civi/kavela/kalas
                SetHotbarMax(0, InventoryItemKind.ToolShovel);
                SetHotbarMax(1, InventoryItemKind.ToolAxe);
                SetHotbarMax(2, InventoryItemKind.ToolAdze);
                SetHotbarMax(3, InventoryItemKind.ToolStoneHammer);
                SetHotbarMax(4, InventoryItemKind.ToolHandSaw);
                SetHotbarMax(5, InventoryItemKind.TimberPlank);
                SetHotbarMax(6, InventoryItemKind.WroughtIronNail);
                SetHotbarMax(7, InventoryItemKind.WoodenDowelPeg);
                SetHotbarMax(8, school == F2BuildingPresetSchool.LogCabinNotched ? InventoryItemKind.ChinkingMossClay : InventoryItemKind.RoughStoneChunk);

                EnsureInvCount(InventoryItemKind.TimberPlank, 0, 128);
                EnsureInvCount(InventoryItemKind.WroughtIronNail, 0, 96);
                EnsureInvCount(InventoryItemKind.WoodenDowelPeg, 0, 64);
                EnsureInvCount(InventoryItemKind.LogDebarked, 0, school == F2BuildingPresetSchool.LogCabinNotched ? 48 : 16);
                EnsureInvCount(InventoryItemKind.ChinkingMossClay, 0, 32);
                EnsureInvCount(InventoryItemKind.ToolPickaxe, 0, 1);
                EnsureInvCount(InventoryItemKind.ToolTrowel, 0, 1);
                EnsureInvCount(InventoryItemKind.RoughStoneChunk, 0, 24);
                EnsureInvCount(InventoryItemKind.LooseDirtClod, 0, 24);
                EnsureInvCount(InventoryItemKind.PlantFiber, 0, 24);
                EnsureInvCount(InventoryItemKind.InteriorFurnitureKit, 1, 1);
                EnsureInvCount(InventoryItemKind.DoorKit, 0, 2);
                EnsureInvCount(InventoryItemKind.WindowKit, 0, 4);
                EnsureInvCount(InventoryItemKind.StairKit, 0, 1);
                EnsureInvCount(InventoryItemKind.WattlePanel, 0, 8);
                EnsureInvCount(InventoryItemKind.ThatchBundle, 0, 12);
                EnsureInvCount(InventoryItemKind.CobMudBall, 0, 16);
                EnsureInvCount(InventoryItemKind.SlakedLimePaste, 0, 12);
                EnsureInvCount(InventoryItemKind.ClayLump, 0, 12);
                EnsureInvCount(InventoryItemKind.WoodenStake, 0, 8);
                EnsureInvCount(InventoryItemKind.RawHide, 0, 4);
                EnsureInvCount(InventoryItemKind.FoodRawMeat, 0, 4);
            }

            if (_miningCtrl.CurrentCrystalTier < 1)
            {
                int neededQuartz = Mathf.Clamp(3 - _miningCtrl.AwakeningQuartzFedCount, 1, 3);
                inv.TryAddHarvestedWorldItem(InventoryItemKind.OreChunk, MaterialIdCatalog.QuartzGem, neededQuartz, _miningCtrl);
                for (int i = 0; i < 3 && _miningCtrl.CurrentCrystalTier < 1; i++)
                {
                    if (!_miningCtrl.TryFeedQuartzToAwakenCrystal(_holsterCtrl, _combatBridge)) break;
                }
                if (_miningCtrl.CurrentCrystalTier < 1)
                {
                    _miningCtrl.AwakenOrUpgradeCrystalToTier(1);
                    inv.SyncWithCrystalStorage(_miningCtrl);
                }
            }
            _miningCtrl.IsCrystalActive = false;

            Vector3 fwd = PlayerCamera != null
                ? new Vector3(PlayerCamera.transform.forward.x, 0f, PlayerCamera.transform.forward.z)
                : new Vector3(transform.forward.x, 0f, transform.forward.z);
            if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward;
            fwd.Normalize();
            Vector3 right = new Vector3(fwd.z, 0f, -fwd.x);
            houseYaw = Mathf.Atan2(fwd.x, fwd.z) * Mathf.Rad2Deg;

            padCenter = transform.position + fwd * 10.5f;
            float sampledPadTerrainY = transform.position.y;
            bool foundPadTerrain = false;
            {
                int pwx = Mathf.FloorToInt(padCenter.x);
                int pwz = Mathf.FloorToInt(padCenter.z);
                int pcx = pwx >> 4, pcz = pwz >> 4;
                if (_worldChunks.TryGetValue((pcx, pcz), out uint[]? pvox) && pvox != null)
                {
                    int plx = pwx - (pcx << 4);
                    int plz = pwz - (pcz << 4);
                    int pcol = (plz << 4) | plx;
                    int pMaxY = (pvox.Length >> 8) - 2;
                    int pStartY = Mathf.Clamp(Mathf.RoundToInt(transform.position.y) + 12, 2, pMaxY);
                    for (int py = pStartY; py >= 1; py--)
                    {
                        uint raw = pvox[(py << 8) | pcol];
                        if (!Stage1PlayerMovementBridge.IsHardCollisionVoxelPure(raw)) continue;
                        if (Stage1LogArchCartController.IsTreeOrVerticalObstacleVoxel(raw)) continue;
                        uint above = (py + 1 < (pvox.Length >> 8)) ? pvox[((py + 1) << 8) | pcol] : 0u;
                        sampledPadTerrainY = Stage1PlayerMovementBridge.GetVoxelWalkableTopYPure(raw, above, py);
                        foundPadTerrain = true;
                        break;
                    }
                }
            }
            int playerFootTopY = Mathf.FloorToInt(transform.position.y) - 1;
            int terrainTopY = foundPadTerrain ? Mathf.FloorToInt(sampledPadTerrainY - 0.05f) : playerFootTopY;
            // Ucusta zeminden cok yuksekteysek veya onumuzdeki yamaç ayagimizdan yuksekse gercek arazi yuksekligini baz al -> ev yamaca gomulmez!
            int chosenTopY = (foundPadTerrain && (transform.position.y - sampledPadTerrainY > 2.2f || terrainTopY > playerFootTopY))
                ? terrainTopY
                : playerFootTopY;
            int minWx = Mathf.FloorToInt(padCenter.x) - 15;
            int maxWx = Mathf.FloorToInt(padCenter.x) + 15;
            int minWz = Mathf.FloorToInt(padCenter.z) - 15;
            int maxWz = Mathf.FloorToInt(padCenter.z) + 15;

            // Suyun altina ev/santiye kurulumunu onle: _worldChunks VE _fluidChunks (16-bit sonlu akiskan) icinde su/lav varsa kotu maxWaterY+2 yap
            int maxWaterY = -1;
            for (int sx = minWx; sx <= maxWx; sx++)
            {
                int scx = sx >> 4;
                int slx = sx - (scx << 4);
                for (int sz = minWz; sz <= maxWz; sz++)
                {
                    int scz = sz >> 4;
                    int slz = sz - (scz << 4);
                    int scol = (slz << 4) | slx;

                    if (_fluidChunks.TryGetValue((scx, scz), out ushort[]? sfl) && sfl != null)
                    {
                        int fMaxY = Mathf.Min((sfl.Length >> 8) - 1, Mathf.Clamp(chosenTopY + 12, 16, MaxEditableVoxelY - 4));
                        for (int sy = fMaxY; sy >= 1; sy--)
                        {
                            ushort rawFl = sfl[(sy << 8) | scol];
                            if (rawFl == 0) continue;
                            FluidCell16 fCell = new FluidCell16(rawFl);
                            if (fCell.Mass > 0 && fCell.Type != FluidType.None)
                            {
                                if (sy > maxWaterY) maxWaterY = sy;
                                break;
                            }
                        }
                    }

                    if ((sx - minWx) % 3 == 0 && (sz - minWz) % 3 == 0 &&
                        _worldChunks.TryGetValue((scx, scz), out uint[]? wvox) && wvox != null)
                    {
                        int sMaxY = Mathf.Min((wvox.Length >> 8) - 2, Mathf.Clamp(chosenTopY + 12, 16, MaxEditableVoxelY - 4));
                        for (int sy = sMaxY; sy >= 1; sy--)
                        {
                            uint wraw = wvox[(sy << 8) | scol];
                            if (wraw == 0u) continue;
                            byte mat = VoxelBitUtility.GetMaterialId(wraw);
                            if (mat == MaterialIdCatalog.FiniteWaterSurface ||
                                mat == MaterialIdCatalog.FiniteLavaSurface ||
                                mat == MaterialIdCatalog.FiniteAcidSurface)
                            {
                                if (sy > maxWaterY) maxWaterY = sy;
                            }
                            break;
                        }
                    }
                }
            }
            if (maxWaterY >= 0)
            {
                chosenTopY = Mathf.Max(chosenTopY, maxWaterY + 2);
            }
            int padTopY = Mathf.Clamp(chosenTopY, 4, MaxEditableVoxelY - 16);

            for (int wx = minWx; wx <= maxWx; wx++)
            {
                int cx = wx >> 4;
                int lx = wx - (cx << 4);
                for (int wz = minWz; wz <= maxWz; wz++)
                {
                    int cz = wz >> 4;
                    int lz = wz - (cz << 4);
                    if (!_worldChunks.TryGetValue((cx, cz), out uint[]? vox) || vox == null) continue;

                    int clearTop = Mathf.Min(MaxEditableVoxelY - 1, padTopY + 16);
                    int fillMinY = Mathf.Max(2, padTopY - 8);
                    for (int y = fillMinY; y < padTopY; y++)
                    {
                        vox[(y << 8) | (lz << 4) | lx] = VoxelBitUtility.PackStandard(MaterialIdCatalog.Dirt, VoxelBitUtility.FullDensity, 0, 0, default, 0);
                    }
                    vox[(padTopY << 8) | (lz << 4) | lx] = VoxelBitUtility.PackStandard(MaterialIdCatalog.Grass, VoxelBitUtility.FullDensity, 0, 0, default, 0);
                    for (int y = padTopY + 1; y <= clearTop; y++)
                    {
                        vox[(y << 8) | (lz << 4) | lx] = 0u;
                    }

                    if (_fluidChunks.TryGetValue((cx, cz), out ushort[]? fl) && fl != null)
                    {
                        int flMaxY = Mathf.Min(clearTop, (fl.Length >> 8) - 1);
                        for (int y = fillMinY; y <= flMaxY; y++)
                        {
                            fl[(y << 8) | (lz << 4) | lx] = 0;
                        }

                        MarkChunkDirtyFlag((cx, cz), ChunkDirtyFlags.Fluid);
                        _dirtyFluidChunks.Add((cx, cz));
                        _fluidSystem.InvalidateChunkActivityMask(cx, cz);
                        if (lx == 0) { _dirtyFluidChunks.Add((cx - 1, cz)); _fluidSystem.InvalidateChunkActivityMask(cx - 1, cz); }
                        if (lx == 15) { _dirtyFluidChunks.Add((cx + 1, cz)); _fluidSystem.InvalidateChunkActivityMask(cx + 1, cz); }
                        if (lz == 0) { _dirtyFluidChunks.Add((cx, cz - 1)); _fluidSystem.InvalidateChunkActivityMask(cx, cz - 1); }
                        if (lz == 15) { _dirtyFluidChunks.Add((cx, cz + 1)); _fluidSystem.InvalidateChunkActivityMask(cx, cz + 1); }
                        if (lx == 0 && lz == 0) { _dirtyFluidChunks.Add((cx - 1, cz - 1)); _fluidSystem.InvalidateChunkActivityMask(cx - 1, cz - 1); }
                        if (lx == 15 && lz == 0) { _dirtyFluidChunks.Add((cx + 1, cz - 1)); _fluidSystem.InvalidateChunkActivityMask(cx + 1, cz - 1); }
                        if (lx == 0 && lz == 15) { _dirtyFluidChunks.Add((cx - 1, cz + 1)); _fluidSystem.InvalidateChunkActivityMask(cx - 1, cz + 1); }
                        if (lx == 15 && lz == 15) { _dirtyFluidChunks.Add((cx + 1, cz + 1)); _fluidSystem.InvalidateChunkActivityMask(cx + 1, cz + 1); }
                    }

                    MarkChunkDirtyFlag((cx, cz), ChunkDirtyFlags.Terrain);
                    _dirtyChunks.Add((cx, cz));
                    if (lx == 0) _dirtyChunks.Add((cx - 1, cz));
                    if (lx == 15) _dirtyChunks.Add((cx + 1, cz));
                    if (lz == 0) _dirtyChunks.Add((cx, cz - 1));
                    if (lz == 15) _dirtyChunks.Add((cx, cz + 1));
                }
            }
            RebuildAllDirtyChunks(forceImmediateAll: true);

            if (transform.position.x >= minWx - 1.2f && transform.position.x <= maxWx + 1.2f &&
                transform.position.z >= minWz - 1.2f && transform.position.z <= maxWz + 1.2f &&
                transform.position.y < padTopY + 0.65f)
            {
                Vector3 liftedPos = transform.position;
                liftedPos.y = padTopY + 0.65f;
                transform.position = liftedPos;
                _movementBridge.VerticalVelocity = 0f;
                _movementBridge.MovementState.IsGrounded = 1;
            }

            sharedMat = SharedVoxelMaterial;
            if (sharedMat == null)
            {
                foreach (var kv in _chunkMeshRenderers)
                {
                    if (kv.Value != null && kv.Value.sharedMaterial != null)
                    {
                        sharedMat = kv.Value.sharedMaterial;
                        break;
                    }
                }
            }

            flatY = padTopY + 0.52f;
            if (clearExistingStructures)
            {
                _rigidTimberBridge.ClearPiecesInRadius(padCenter, 14.0f);
                _timberInteriorCtrl.ClearFixturesInRadius(padCenter, 14.0f);
                _collapseBridge.ClearFallenLogsInRadius(padCenter, 16.0f);
                _blueprintPlannerCtrl.ClearAllNodes(keepUndoHistory: false);
            }

            if (school == F2BuildingPresetSchool.LogPostAndFill || school == F2BuildingPresetSchool.LogCabinNotched)
            {
                float yawTowardsPlayer = Mathf.Atan2(-fwd.x, -fwd.z) * Mathf.Rad2Deg;
                Vector3 cartPos = new Vector3(
                    transform.position.x + fwd.x * 2.8f,
                    Mathf.Max(transform.position.y, flatY) + 0.25f,
                    transform.position.z + fwd.z * 2.8f);
                _logArchCartCtrl.DisposeAll();
                _logArchCartCtrl.SpawnLogArchCart(cartPos, yawTowardsPlayer, sharedMat, _worldChunks, out _);

                if (school == F2BuildingPresetSchool.LogPostAndFill)
                {
                    // Yeterli uzun kutukler (16x 8.5m direk/kiris kütüğü, 2 katli istif)
                    for (int i = 0; i < 16; i++)
                    {
                        int col = i % 8;
                        int layer = i / 8;
                        Vector3 p = padCenter - right * (6.2f + col * 0.48f);
                        p.y = flatY + 0.24f + layer * 0.42f;
                        _collapseBridge.SpawnExactLengthFallenLog(p, fwd, MaterialIdCatalog.OakWood, 8.5f, 0.40f, sharedMat);
                    }
                    // 24x 4.5m duvar/sove kutugu (2 katli istif)
                    for (int i = 0; i < 24; i++)
                    {
                        int idxInLayer = i % 12;
                        int layer = i / 12;
                        int col = idxInLayer % 6;
                        int row = idxInLayer / 6;
                        Vector3 p = padCenter + right * (6.2f + col * 0.46f) + fwd * ((row - 0.5f) * 4.8f);
                        p.y = flatY + 0.22f + layer * 0.36f;
                        _collapseBridge.SpawnExactLengthFallenLog(p, fwd, MaterialIdCatalog.OakWood, 4.5f, 0.34f, sharedMat);
                    }
                }
                else
                {
                    // Yigma Canti: 28x 6.8m uzun soyulmus canti duvar kutugu (sol ve sagda 2'ser katli istif)
                    for (int i = 0; i < 16; i++)
                    {
                        int col = i % 8;
                        int layer = i / 8;
                        Vector3 p = padCenter - right * (6.0f + col * 0.46f);
                        p.y = flatY + 0.22f + layer * 0.34f;
                        _collapseBridge.SpawnExactLengthFallenLog(p, fwd, MaterialIdCatalog.OakWood, 6.8f, 0.30f, sharedMat);
                    }
                    for (int i = 0; i < 16; i++)
                    {
                        int col = i % 8;
                        int layer = i / 8;
                        Vector3 p = padCenter + right * (6.0f + col * 0.46f);
                        p.y = flatY + 0.22f + layer * 0.34f;
                        _collapseBridge.SpawnExactLengthFallenLog(p, fwd, MaterialIdCatalog.OakWood, 4.5f, 0.30f, sharedMat);
                    }
                }

                // Sol/sag kalas istifleri (24x 3.60m + 20x 2.40m) + malzeme sandigi
                for (int i = 0; i < 24; i++)
                {
                    int col = i % 6;
                    int layer = i / 6;
                    Vector3 p = padCenter - right * (3.8f + col * 0.40f) - fwd * 5.2f;
                    p.y = flatY + 0.08f + layer * 0.11f;
                    _collapseBridge.SpawnExactLengthFallenPlank(p, fwd, MaterialIdCatalog.WoodPlank, 3.60f, sharedMat);
                }
                for (int i = 0; i < 20; i++)
                {
                    int col = i % 5;
                    int layer = i / 5;
                    Vector3 p = padCenter + right * (3.8f + col * 0.40f) - fwd * 5.2f;
                    p.y = flatY + 0.08f + layer * 0.11f;
                    _collapseBridge.SpawnExactLengthFallenPlank(p, fwd, MaterialIdCatalog.WoodPlank, 2.40f, sharedMat);
                }

                ReadOnlySpan<(InventoryItemKind Kind, byte SubId, int Count)> woodSupply = stackalloc (InventoryItemKind, byte, int)[]
                {
                    (InventoryItemKind.TimberPlank, 0, 128),
                    (InventoryItemKind.WroughtIronNail, 0, 128),
                    (InventoryItemKind.WoodenDowelPeg, 0, 128),
                    (InventoryItemKind.ChinkingMossClay, 0, 64),
                    (InventoryItemKind.DoorKit, 0, 4),
                    (InventoryItemKind.WindowKit, 0, 8),
                    (InventoryItemKind.StairKit, 0, 2)
                };
                _timberInteriorCtrl.SpawnStockedSiteSupplyChest(padCenter - right * 4.8f - fwd * 3.8f, houseYaw, sharedMat, woodSupply);
            }
            else if (school == F2BuildingPresetSchool.StoneMasonry)
            {
                _logArchCartCtrl.DisposeAll();
                _timberInteriorCtrl.SpawnSiteMortarTrough(padCenter - right * 5.2f - fwd * 3.8f, houseYaw, sharedMat);
                ReadOnlySpan<(InventoryItemKind Kind, byte SubId, int Count)> stoneSupply = stackalloc (InventoryItemKind, byte, int)[]
                {
                    (InventoryItemKind.AshlarBlock, 0, 512),
                    (InventoryItemKind.FiredBrick, 0, 256),
                    (InventoryItemKind.MortarBucket, 0, 64),
                    (InventoryItemKind.WoodenArchCentering, 0, 16),
                    (InventoryItemKind.RoofTile, 0, 192),
                    (InventoryItemKind.TimberBeam, 0, 48),
                    (InventoryItemKind.TimberPlank, 0, 128),
                    (InventoryItemKind.WroughtIronNail, 0, 64),
                    (InventoryItemKind.DoorKit, 0, 4),
                    (InventoryItemKind.WindowKit, 0, 8),
                    (InventoryItemKind.StairKit, 0, 2)
                };
                _timberInteriorCtrl.SpawnStockedSiteSupplyChest(padCenter + right * 5.2f - fwd * 3.8f, houseYaw, sharedMat, stoneSupply);
            }
            else if (school == F2BuildingPresetSchool.ReinforcedConcrete)
            {
                _logArchCartCtrl.DisposeAll();
                _timberInteriorCtrl.SpawnSiteMortarTrough(padCenter - right * 5.2f - fwd * 3.8f, houseYaw, sharedMat);
                ReadOnlySpan<(InventoryItemKind Kind, byte SubId, int Count)> rcSupply = stackalloc (InventoryItemKind, byte, int)[]
                {
                    (InventoryItemKind.FreshConcreteBucket, 0, 192),
                    (InventoryItemKind.PortlandCementBag, 0, 64),
                    (InventoryItemKind.SteelRebarBundle, 0, 128),
                    (InventoryItemKind.PlywoodSheathingPanel, 0, 128),
                    (InventoryItemKind.TelescopicShoringProp, 0, 48),
                    (InventoryItemKind.FiredBrick, 0, 256),
                    (InventoryItemKind.MortarBucket, 0, 64),
                    (InventoryItemKind.SlakedLimePaste, 0, 32),
                    (InventoryItemKind.CobMudBall, 0, 16),
                    (InventoryItemKind.DoorKit, 0, 4),
                    (InventoryItemKind.WindowKit, 0, 8),
                    (InventoryItemKind.StairKit, 0, 2)
                };
                _timberInteriorCtrl.SpawnStockedSiteSupplyChest(padCenter + right * 5.2f - fwd * 3.8f, houseYaw, sharedMat, rcSupply);
            }
            else if (school == F2BuildingPresetSchool.SteelFrame)
            {
                _logArchCartCtrl.DisposeAll();
                ReadOnlySpan<(InventoryItemKind Kind, byte SubId, int Count)> steelSupply = stackalloc (InventoryItemKind, byte, int)[]
                {
                    (InventoryItemKind.SteelHBeamColumn, 0, 128),
                    (InventoryItemKind.SteelXBraceAndDeck, 0, 128),
                    (InventoryItemKind.SteelAnchorBoltSet, 0, 128),
                    (InventoryItemKind.FreshConcreteBucket, 0, 64),
                    (InventoryItemKind.FiredBrick, 0, 256),
                    (InventoryItemKind.MortarBucket, 0, 64),
                    (InventoryItemKind.SlakedLimePaste, 0, 32),
                    (InventoryItemKind.CobMudBall, 0, 16),
                    (InventoryItemKind.DoorKit, 0, 4),
                    (InventoryItemKind.WindowKit, 0, 8),
                    (InventoryItemKind.StairKit, 0, 2)
                };
                _timberInteriorCtrl.SpawnStockedSiteSupplyChest(padCenter + right * 5.2f - fwd * 3.8f, houseYaw, sharedMat, steelSupply);
            }

            _holsterCtrl.ApplySelectedInventoryHotbarSlot(_miningCtrl, _combatBridge);
        }

        private void ToggleOptionalPlankGridPreview(InventoryItemKind heldKind)
        {
            if (_optionalPlankPreview.IsActive)
            {
                _optionalPlankPreview.Cancel();
                HideOptionalPlankGhostVisuals();
                _miningCtrl.LastFeedbackText = "🪵 Çoklu kalas sıra önizlemesi kapatıldı — tekil manuel yerleştirme aktif.";
                return;
            }

            OptionalPlankPreviewKind previewKind = heldKind == InventoryItemKind.ThatchBundle
                ? OptionalPlankPreviewKind.ThatchBundle
                : (_timberPreviewCtrl.CurrentPlankMode == 2
                    ? OptionalPlankPreviewKind.RoofSheathing
                    : OptionalPlankPreviewKind.FloorPlank);
            _optionalPlankPreview.BeginSession(previewKind);
            _optionalPlankRowWidthM = Mathf.Clamp(_optionalPlankRowWidthM, 0.48f, 4.80f);
            _optionalPlankSpanLenM = previewKind == OptionalPlankPreviewKind.ThatchBundle ? 0.85f : OptionalPlankGridPreviewSession.DefaultPlankLengthM;
            _miningCtrl.LastFeedbackText =
                "📏 OPSİYONEL KALAS SIRA ÖNİZLEME AÇILDI: [Enter] Onayla | [R] 90° Çevir | [H/J] Sıra Genişliği | [ESC]/[Sağ Tık] İptal (Manuel Serbest)";
        }

        private void HideOptionalPlankGhostVisuals()
        {
            for (int i = 0; i < _optionalPlankGhostGos.Count; i++)
            {
                if (_optionalPlankGhostGos[i] != null && _optionalPlankGhostGos[i].activeSelf)
                {
                    _optionalPlankGhostGos[i].SetActive(false);
                }
            }
        }

        private bool StepOptionalPlankGridPreviewSession(bool blocked)
        {
            if (!_optionalPlankPreview.IsActive)
            {
                HideOptionalPlankGhostVisuals();
                return false;
            }

            VisualInventorySlot held = _holsterCtrl.InventoryUi.GetActiveHotbarSlot();
            bool holdingValid = !held.IsEmpty && (held.Kind == InventoryItemKind.TimberPlank || held.Kind == InventoryItemKind.ThatchBundle);
            if (!holdingValid || blocked)
            {
                if (!holdingValid)
                {
                    _optionalPlankPreview.Cancel();
                    HideOptionalPlankGhostVisuals();
                }
                return false;
            }

            if (Input.GetKeyDown(KeyCode.Escape) || Input.GetMouseButtonDown(1))
            {
                _optionalPlankPreview.Cancel();
                HideOptionalPlankGhostVisuals();
                _miningCtrl.LastFeedbackText = "🪵 Çoklu kalas sıra önizlemesi iptal edildi — manuel serbest yerleştirme aktif.";
                return true;
            }

            if (Input.GetKeyDown(KeyCode.R))
            {
                _optionalPlankYawOffsetDeg = (_optionalPlankYawOffsetDeg + 90f) % 360f;
            }
            if (Input.GetKeyDown(KeyCode.H))
            {
                _optionalPlankRowWidthM = Mathf.Clamp(_optionalPlankRowWidthM - 0.242f, 0.242f, 6.0f);
            }
            if (Input.GetKeyDown(KeyCode.J))
            {
                _optionalPlankRowWidthM = Mathf.Clamp(_optionalPlankRowWidthM + 0.242f, 0.242f, 6.0f);
            }

            Vector3 camOrigin = PlayerCamera != null ? PlayerCamera.transform.position : transform.position + Vector3.up * 1.62f;
            Vector3 camFwd = PlayerCamera != null ? PlayerCamera.transform.forward : transform.forward;
            if (camFwd.sqrMagnitude < 1e-4f) camFwd = Vector3.forward;
            camFwd.Normalize();

            Vector3 anchorPt = camOrigin + camFwd * 3.0f;
            Vector3 surfNrm = Vector3.up;
            if (_rigidTimberBridge.TryRaycastAnyPiece(camOrigin, camFwd, 7.5f, out _, out Vector3 timberHitPt, out Vector3 timberHitNrm, out _))
            {
                anchorPt = timberHitPt;
                if (timberHitNrm.y > 0.25f) surfNrm = timberHitNrm.normalized;
            }
            else if (_worldSurfaceResolver.TrySampleHighestSupportBelow(
                         new SysVec3(anchorPt.x, anchorPt.y + 1.5f, anchorPt.z),
                         anchorPt.y + 2.0f,
                         0.12f,
                         out WorldSurfaceHit surfHit) && surfHit.HasHit)
            {
                anchorPt.y = surfHit.SurfaceY;
                surfNrm = new Vector3(surfHit.Normal.X, surfHit.Normal.Y, surfHit.Normal.Z);
            }

            float baseYaw = Mathf.Round((transform.eulerAngles.y + _optionalPlankYawOffsetDeg) / 90f) * 90f;
            Quaternion yawQ = Quaternion.Euler(0f, baseYaw, 0f);
            Vector3 lenAxis = yawQ * Vector3.forward;
            Vector3 rowAxis = yawQ * Vector3.right;

            _optionalPlankPreview.UpdateSpan(
                new SysVec3(anchorPt.x, anchorPt.y, anchorPt.z),
                new SysVec3(rowAxis.x, rowAxis.y, rowAxis.z),
                new SysVec3(lenAxis.x, lenAxis.y, lenAxis.z),
                new SysVec3(surfNrm.x, surfNrm.y, surfNrm.z),
                _optionalPlankRowWidthM,
                _optionalPlankSpanLenM,
                ModRegistry.Shared);

            ReadOnlySpan<OptionalPlankGhostSlot> slots = _optionalPlankPreview.GhostSlots;
            SyncOptionalPlankGhostVisuals(slots);
            _lastTimberPreviewHudHint = _optionalPlankPreview.BuildHudSummary();

            if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))
            {
                bool creative = _holsterCtrl.IsCreativeMode;
                InventoryItemKind matKind = _optionalPlankPreview.PreviewKind == OptionalPlankPreviewKind.ThatchBundle
                    ? InventoryItemKind.ThatchBundle
                    : InventoryItemKind.TimberPlank;
                int availPlanks = creative
                    ? 999
                    : _holsterCtrl.InventoryUi.CountItemInInventory(matKind, 0, ignoreSubId: true);
                int availFasteners = creative
                    ? 999
                    : (_holsterCtrl.InventoryUi.CountItemInInventory(InventoryItemKind.WroughtIronNail, 0, ignoreSubId: true) +
                       _holsterCtrl.InventoryUi.CountItemInInventory(InventoryItemKind.WoodenDowelPeg, 0, ignoreSubId: true));

                if (_optionalPlankPreview.TryConfirmAndEmit(
                        availPlanks,
                        availFasteners,
                        _confirmedPlankSlotScratch,
                        out int emitted,
                        out int consumedPlanks,
                        out int consumedFasteners,
                        out string confirmFb))
                {
                    int placedCount = _rigidTimberBridge.ApplyConfirmedPlankGridSlots(
                        _optionalPlankPreview.PreviewKind,
                        _confirmedPlankSlotScratch.AsSpan(0, emitted),
                        SharedVoxelMaterial,
                        _worldChunks);
                    _worldSurfaceResolver.BindPieces(
                        _rigidTimberBridge.RawPiecesBuffer,
                        _rigidTimberBridge.ActivePieceCount,
                        _rigidTimberBridge.RawPieceRemovedFlags);

                    if (!creative && placedCount > 0)
                    {
                        int actualPlanks = Mathf.Min(consumedPlanks, placedCount);
                        _holsterCtrl.InventoryUi.TryConsumeItemFromInventory(matKind, 0, actualPlanks, _miningCtrl, ignoreSubId: true);
                        int actualFast = Mathf.Min(consumedFasteners, placedCount * 2);
                        int nails = Mathf.Min(actualFast, _holsterCtrl.InventoryUi.CountItemInInventory(InventoryItemKind.WroughtIronNail, 0, ignoreSubId: true));
                        if (nails > 0)
                            _holsterCtrl.InventoryUi.TryConsumeItemFromInventory(InventoryItemKind.WroughtIronNail, 0, nails, _miningCtrl, ignoreSubId: true);
                        int dowels = actualFast - nails;
                        if (dowels > 0)
                            _holsterCtrl.InventoryUi.TryConsumeItemFromInventory(InventoryItemKind.WoodenDowelPeg, 0, dowels, _miningCtrl, ignoreSubId: true);
                    }

                    _worldSurfaceResolver.NotifyStructureChanged();
                    HideOptionalPlankGhostVisuals();
                    _miningCtrl.LastFeedbackText = placedCount > 0
                        ? $"{confirmFb} (Kurulan: {placedCount} tekil parça)"
                        : "⚠️ Seçilen aralıkta taşıyıcı kiriş/destek bulunamadı — kalaslar yalnızca gerçek desteğe çakılabilir.";
                }
                else
                {
                    _miningCtrl.LastFeedbackText = confirmFb;
                }
            }

            return true;
        }

        private void SyncOptionalPlankGhostVisuals(ReadOnlySpan<OptionalPlankGhostSlot> slots)
        {
            if (_optionalPlankGhostMat == null)
            {
                Shader? sh = Shader.Find("Sprites/Default") ?? Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
                if (sh != null)
                {
                    _optionalPlankGhostMat = new Material(sh) { color = new Color(0.22f, 0.85f, 0.56f, 0.38f) };
                }
            }

            while (_optionalPlankGhostGos.Count < slots.Length)
            {
                GameObject ghost = GameObject.CreatePrimitive(PrimitiveType.Cube);
                ghost.name = $"OptionalPlankGhost_{_optionalPlankGhostGos.Count}";
                Collider? col = ghost.GetComponent<Collider>();
                if (col != null) Destroy(col);
                MeshRenderer? mr = ghost.GetComponent<MeshRenderer>();
                if (mr != null && _optionalPlankGhostMat != null)
                {
                    mr.sharedMaterial = _optionalPlankGhostMat;
                    mr.shadowCastingMode = ShadowCastingMode.Off;
                    mr.receiveShadows = false;
                }
                ghost.SetActive(false);
                _optionalPlankGhostGos.Add(ghost);
            }

            for (int i = 0; i < _optionalPlankGhostGos.Count; i++)
            {
                GameObject go = _optionalPlankGhostGos[i];
                if (go == null) continue;
                if (i < slots.Length)
                {
                    ref readonly OptionalPlankGhostSlot sl = ref slots[i];
                    go.transform.position = new Vector3(sl.CenterWorld.X, sl.CenterWorld.Y, sl.CenterWorld.Z);
                    go.transform.rotation = new Quaternion(sl.RotationWorld.X, sl.RotationWorld.Y, sl.RotationWorld.Z, sl.RotationWorld.W);
                    go.transform.localScale = new Vector3(sl.SizeMeters.X, sl.SizeMeters.Y, sl.SizeMeters.Z);
                    if (!go.activeSelf) go.SetActive(true);
                }
                else if (go.activeSelf)
                {
                    go.SetActive(false);
                }
            }
        }

        private void ToggleCourseAssistPreview(InventoryItemKind heldKind)
        {
            if (_courseAssistPreview.IsActive)
            {
                _courseAssistPreview.Cancel();
                HideCourseAssistGhostVisuals();
                _miningCtrl.LastFeedbackText = "🧱 Sıra / toplu döküm önizlemesi kapatıldı — manuel tekil yerleşim aktif.";
                return;
            }

            CourseAssistKind assistKind = heldKind switch
            {
                InventoryItemKind.FreshConcreteBucket => CourseAssistKind.ConcreteBatchPour,
                InventoryItemKind.AshlarBlock => CourseAssistKind.MasonryAshlarCourse,
                _ => CourseAssistKind.MasonryBrickCourse
            };
            _courseAssistPreview.BeginSession(assistKind);
            _courseAssistBlockCount = Mathf.Clamp(_courseAssistBlockCount, 2, 16);
            _miningCtrl.LastFeedbackText = assistKind == CourseAssistKind.ConcreteBatchPour
                ? "🪣 TOPLU BETON DÖKÜM ÖNİZLEMESİ: [Enter] Onayla (Gerçek Kova Tüketir) | [ESC]/[Sağ Tık] İptal"
                : "🧱 KÂGİR SIRA ÖNİZLEMESİ: [Enter] Onayla | [R] 90° Çevir | [H/J] Blok Sayısı | [ESC]/[Sağ Tık] İptal";
        }

        private void HideCourseAssistGhostVisuals()
        {
            for (int i = 0; i < _courseAssistGhostGos.Count; i++)
            {
                if (_courseAssistGhostGos[i] != null && _courseAssistGhostGos[i].activeSelf)
                {
                    _courseAssistGhostGos[i].SetActive(false);
                }
            }
        }

        private bool StepCourseAssistPreviewSession(bool blocked)
        {
            if (!_courseAssistPreview.IsActive)
            {
                HideCourseAssistGhostVisuals();
                return false;
            }

            VisualInventorySlot held = _holsterCtrl.InventoryUi.GetActiveHotbarSlot();
            bool holdingValid = !held.IsEmpty &&
                (held.Kind == InventoryItemKind.FiredBrick ||
                 held.Kind == InventoryItemKind.AshlarBlock ||
                 held.Kind == InventoryItemKind.FreshConcreteBucket);
            if (!holdingValid || blocked)
            {
                if (!holdingValid)
                {
                    _courseAssistPreview.Cancel();
                    HideCourseAssistGhostVisuals();
                }
                return false;
            }

            if (Input.GetKeyDown(KeyCode.Escape) || Input.GetMouseButtonDown(1))
            {
                _courseAssistPreview.Cancel();
                HideCourseAssistGhostVisuals();
                _miningCtrl.LastFeedbackText = "🧱 Sıra / döküm önizlemesi iptal edildi — manuel tekil yerleşim aktif.";
                return true;
            }

            if (_courseAssistPreview.Kind == CourseAssistKind.ConcreteBatchPour)
            {
                _courseAssistPreview.ClearSlotsForRebuild();
                int liveCount = _rigidTimberBridge.ActivePieceCount;
                RigidStructurePiece[] rawPieces = _rigidTimberBridge.RawPiecesBuffer;
                byte[] rawRemoved = _rigidTimberBridge.RawPieceRemovedFlags;
                Vector3 playerPos = transform.position;
                for (int i = 0; i < liveCount && _courseAssistPreview.SlotCount < CourseAssistPreviewSession.MaxGhostSlots; i++)
                {
                    if (rawRemoved[i] != 0) continue;
                    ref readonly RigidStructurePiece pc = ref rawPieces[i];
                    Vector3 pPos = new Vector3(pc.Position.X, pc.Position.Y, pc.Position.Z);
                    if ((pPos - playerPos).sqrMagnitude > 144f) continue;
                    if (!_rigidTimberBridge.TryGetPieceStructuralMetadata(i, out _, out byte mortarByte, out _, out _, out _))
                        continue;
                    if (mortarByte != (byte)MortarType.PortlandConcrete) continue;
                    if (!_rigidTimberBridge.TryGetPieceFillAndPaint(i, out float fill01, out _) || fill01 >= 0.999f)
                        continue;

                    Quaternion pRot = new Quaternion(pc.Rotation.X, pc.Rotation.Y, pc.Rotation.Z, pc.Rotation.W);
                    Vector3 pHe = new Vector3(Mathf.Max(0.05f, pc.HalfExtents.X), Mathf.Max(0.05f, pc.HalfExtents.Y), Mathf.Max(0.05f, pc.HalfExtents.Z));
                    int bucketsNeeded = Mathf.Clamp(Mathf.CeilToInt((1.0f - fill01) / 0.25f), 1, 4);
                    var slot = new CourseAssistGhostSlot(
                        new SysVec3(pPos.x, pPos.y, pPos.z),
                        new System.Numerics.Quaternion(pRot.x, pRot.y, pRot.z, pRot.w),
                        new SysVec3(pHe.x * 2f, pHe.y * 2f, pHe.z * 2f),
                        i,
                        bucketsNeeded,
                        0);
                    _courseAssistPreview.TryAppendTargetSlot(in slot);
                }

                ReadOnlySpan<CourseAssistGhostSlot> cSlots = _courseAssistPreview.GhostSlots;
                SyncCourseAssistGhostVisuals(cSlots);
                _lastTimberPreviewHudHint = _courseAssistPreview.SlotCount > 0
                    ? _courseAssistPreview.BuildHudSummary()
                    : "🪣 Yakında doldurulacak (%25..%75) beton kalıbı/elemanı bulunamadı — [ESC] İptal";

                if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))
                {
                    bool creative = _holsterCtrl.IsCreativeMode;
                    int availBuckets = creative ? 999 : CountInventoryOrNearbySitePile(InventoryItemKind.FreshConcreteBucket, 0);
                    if (_courseAssistPreview.TryConfirmAndEmit(
                            availBuckets, 0, _confirmedCourseSlotScratch,
                            out int emitted, out int consumedBuckets, out _, out string confirmFb))
                    {
                        int poured = 0;
                        int actualBucketsUsed = 0;
                        for (int i = 0; i < emitted; i++)
                        {
                            ref readonly CourseAssistGhostSlot sl = ref _confirmedCourseSlotScratch[i];
                            if (sl.TargetPieceOrDagId >= 0 &&
                                _rigidTimberBridge.TryPourConcreteOnPiece(sl.TargetPieceOrDagId, 1.0f, creative, out _, out _, out _))
                            {
                                poured++;
                                actualBucketsUsed += sl.RequiredPrimaryUnits;
                            }
                        }
                        if (!creative && actualBucketsUsed > 0)
                        {
                            TryConsumeInventoryOrNearbySitePile(InventoryItemKind.FreshConcreteBucket, 0, Mathf.Min(consumedBuckets, actualBucketsUsed));
                        }
                        _blueprintPlannerCtrl.SyncBuiltNodesFromWorld(_rigidTimberBridge, _timberInteriorCtrl, _miningCtrl);
                        HideCourseAssistGhostVisuals();
                        _miningCtrl.LastFeedbackText = poured > 0 ? confirmFb : "Beton dökülecek hedef bulunamadı.";
                    }
                    else
                    {
                        _miningCtrl.LastFeedbackText = confirmFb;
                    }
                }
                return true;
            }

            if (Input.GetKeyDown(KeyCode.R))
            {
                _courseAssistYawOffsetDeg = (_courseAssistYawOffsetDeg + 90f) % 360f;
            }
            if (Input.GetKeyDown(KeyCode.H))
            {
                _courseAssistBlockCount = Mathf.Clamp(_courseAssistBlockCount - 1, 1, 16);
            }
            if (Input.GetKeyDown(KeyCode.J))
            {
                _courseAssistBlockCount = Mathf.Clamp(_courseAssistBlockCount + 1, 1, 16);
            }

            Vector3 camOrigin = PlayerCamera != null ? PlayerCamera.transform.position : transform.position + Vector3.up * 1.62f;
            Vector3 camFwd = PlayerCamera != null ? PlayerCamera.transform.forward : transform.forward;
            if (camFwd.sqrMagnitude < 1e-4f) camFwd = Vector3.forward;
            camFwd.Normalize();

            Vector3 anchorPt = camOrigin + camFwd * 3.0f;
            Vector3 surfNrm = Vector3.up;
            bool staggerHalf = false;
            float baseYaw = Mathf.Round((transform.eulerAngles.y + _courseAssistYawOffsetDeg) / 90f) * 90f;

            if (_rigidTimberBridge.TryRaycastAnyPiece(camOrigin, camFwd, 7.5f, out int hitPieceIdx, out Vector3 pieceHitPt, out Vector3 pieceHitNrm, out _))
            {
                anchorPt = pieceHitPt;
                if (pieceHitNrm.y > 0.45f)
                {
                    surfNrm = pieceHitNrm.normalized;
                    if ((uint)hitPieceIdx < (uint)_rigidTimberBridge.ActivePieceCount &&
                        _rigidTimberBridge.RawPieceRemovedFlags[hitPieceIdx] == 0)
                    {
                        ref readonly RigidStructurePiece hitPc = ref _rigidTimberBridge.RawPiecesBuffer[hitPieceIdx];
                        Vector3 hp = new Vector3(hitPc.Position.X, hitPc.Position.Y, hitPc.Position.Z);
                        Quaternion hr = new Quaternion(hitPc.Rotation.X, hitPc.Rotation.Y, hitPc.Rotation.Z, hitPc.Rotation.W);
                        anchorPt = hp + Vector3.up * Mathf.Max(0.05f, hitPc.HalfExtents.Y);
                        baseYaw = hr.eulerAngles.y + _courseAssistYawOffsetDeg;
                        staggerHalf = true;
                    }
                }
            }
            else if (_worldSurfaceResolver.TrySampleHighestSupportBelow(
                         new SysVec3(anchorPt.x, anchorPt.y + 1.5f, anchorPt.z),
                         anchorPt.y + 2.0f,
                         0.12f,
                         out WorldSurfaceHit surfHit) && surfHit.HasHit)
            {
                anchorPt.y = surfHit.SurfaceY;
                surfNrm = new Vector3(surfHit.Normal.X, surfHit.Normal.Y, surfHit.Normal.Z);
            }

            Quaternion yawQ = Quaternion.Euler(0f, baseYaw, 0f);
            Vector3 courseDir = yawQ * Vector3.right;
            bool isAshlar = held.Kind == InventoryItemKind.AshlarBlock;
            _courseAssistPreview.UpdateFreeMasonryCourse(
                new SysVec3(anchorPt.x, anchorPt.y, anchorPt.z),
                new SysVec3(courseDir.x, courseDir.y, courseDir.z),
                new SysVec3(surfNrm.x, surfNrm.y, surfNrm.z),
                _courseAssistBlockCount,
                isAshlar,
                staggerHalf);

            SyncCourseAssistGhostVisuals(_courseAssistPreview.GhostSlots);
            _lastTimberPreviewHudHint = _courseAssistPreview.BuildHudSummary();

            if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))
            {
                bool creative = _holsterCtrl.IsCreativeMode;
                InventoryItemKind blockKind = isAshlar ? InventoryItemKind.AshlarBlock : InventoryItemKind.FiredBrick;
                byte matId = isAshlar ? MaterialIdCatalog.CutAshlarStone : MaterialIdCatalog.FiredClayBrick;
                int availBlocks = creative ? 999 : CountInventoryOrNearbySitePile(blockKind, 0, matId);
                int availMortar = creative ? 999 : CountInventoryOrNearbySitePile(InventoryItemKind.MortarBucket, 0, MaterialIdCatalog.LimeMortarStoneWall);

                if (_courseAssistPreview.TryConfirmAndEmit(
                        availBlocks, availMortar, _confirmedCourseSlotScratch,
                        out int emitted, out int consumedBlocks, out int consumedMortar, out string confirmFb))
                {
                    int placed = 0;
                    for (int i = 0; i < emitted; i++)
                    {
                        ref readonly CourseAssistGhostSlot sl = ref _confirmedCourseSlotScratch[i];
                        Vector3 p = new Vector3(sl.CenterWorld.X, sl.CenterWorld.Y, sl.CenterWorld.Z);
                        Quaternion r = new Quaternion(sl.RotationWorld.X, sl.RotationWorld.Y, sl.RotationWorld.Z, sl.RotationWorld.W);
                        Vector3 he = new Vector3(sl.SizeMeters.X * 0.5f, sl.SizeMeters.Y * 0.5f, sl.SizeMeters.Z * 0.5f);
                        if (_rigidTimberBridge.TryPlaceArchitecturalSchoolPiece(
                                p, r, he, RigidTimberPieceKind.MasonryBlock, matId,
                                StructuralElementRole.AshlarMasonryWall, MortarType.Lime,
                                creative ? 1f : 0.25f, TemporarySupportFlags.None,
                                isGrounded: !staggerHalf, isCylinder: false, _worldChunks, SharedVoxelMaterial, out _))
                        {
                            placed++;
                        }
                    }

                    if (!creative && placed > 0)
                    {
                        TryConsumeInventoryOrNearbySitePile(blockKind, 0, Mathf.Min(consumedBlocks, placed), matId);
                        TryConsumeInventoryOrNearbySitePile(InventoryItemKind.MortarBucket, 0, Mathf.Max(1, consumedMortar), MaterialIdCatalog.LimeMortarStoneWall);
                    }
                    _blueprintPlannerCtrl.SyncBuiltNodesFromWorld(_rigidTimberBridge, _timberInteriorCtrl, _miningCtrl);
                    HideCourseAssistGhostVisuals();
                    _miningCtrl.LastFeedbackText = placed > 0 ? confirmFb : "Kâgir sıra yerleştirilemedi.";
                }
                else
                {
                    _miningCtrl.LastFeedbackText = confirmFb;
                }
            }

            return true;
        }

        private void SyncCourseAssistGhostVisuals(ReadOnlySpan<CourseAssistGhostSlot> slots)
        {
            if (_courseAssistGhostMat == null)
            {
                Shader? sh = Shader.Find("Sprites/Default") ?? Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
                if (sh != null)
                {
                    _courseAssistGhostMat = new Material(sh) { color = new Color(0.95f, 0.58f, 0.18f, 0.38f) };
                }
            }

            while (_courseAssistGhostGos.Count < slots.Length)
            {
                GameObject ghost = GameObject.CreatePrimitive(PrimitiveType.Cube);
                ghost.name = $"CourseAssistGhost_{_courseAssistGhostGos.Count}";
                Collider? col = ghost.GetComponent<Collider>();
                if (col != null) Destroy(col);
                MeshRenderer? mr = ghost.GetComponent<MeshRenderer>();
                if (mr != null && _courseAssistGhostMat != null)
                {
                    mr.sharedMaterial = _courseAssistGhostMat;
                    mr.shadowCastingMode = ShadowCastingMode.Off;
                    mr.receiveShadows = false;
                }
                ghost.SetActive(false);
                _courseAssistGhostGos.Add(ghost);
            }

            for (int i = 0; i < _courseAssistGhostGos.Count; i++)
            {
                GameObject go = _courseAssistGhostGos[i];
                if (go == null) continue;
                if (i < slots.Length)
                {
                    ref readonly CourseAssistGhostSlot sl = ref slots[i];
                    go.transform.position = new Vector3(sl.CenterWorld.X, sl.CenterWorld.Y, sl.CenterWorld.Z);
                    go.transform.rotation = new Quaternion(sl.RotationWorld.X, sl.RotationWorld.Y, sl.RotationWorld.Z, sl.RotationWorld.W);
                    go.transform.localScale = new Vector3(sl.SizeMeters.X, sl.SizeMeters.Y, sl.SizeMeters.Z);
                    if (!go.activeSelf) go.SetActive(true);
                }
                else if (go.activeSelf)
                {
                    go.SetActive(false);
                }
            }
        }

        private static void MapF2PresetSchool(F2BuildingPresetSchool school, out BuildingSchoolPlanKind planSchool, out bool isSteelVariant)
        {
            switch (school)
            {
                case F2BuildingPresetSchool.LogCabinNotched:
                    planSchool = BuildingSchoolPlanKind.LogCabinNotched;
                    isSteelVariant = false;
                    break;
                case F2BuildingPresetSchool.StoneMasonry:
                    planSchool = BuildingSchoolPlanKind.StoneMasonry;
                    isSteelVariant = false;
                    break;
                case F2BuildingPresetSchool.ReinforcedConcrete:
                    planSchool = BuildingSchoolPlanKind.ReinforcedConcrete;
                    isSteelVariant = false;
                    break;
                case F2BuildingPresetSchool.SteelFrame:
                    planSchool = BuildingSchoolPlanKind.ReinforcedConcrete;
                    isSteelVariant = true;
                    break;
                default:
                    planSchool = BuildingSchoolPlanKind.LogPostAndFill;
                    isSteelVariant = false;
                    break;
            }
        }

        private static string GetF2SchoolDisplayNameTr(F2BuildingPresetSchool school) => school switch
        {
            F2BuildingPresetSchool.LogCabinNotched => "Yığma Çantı",
            F2BuildingPresetSchool.StoneMasonry => "Taş / Tuğla (Kâgir)",
            F2BuildingPresetSchool.ReinforcedConcrete => "Betonarme",
            F2BuildingPresetSchool.SteelFrame => "Çelik İskelet",
            _ => "Sütunlu Kütük"
        };

        private static void GetF2StageSliceMeta(
            F2BuildingPresetSchool school,
            int stage,
            out string label,
            out string subLabel,
            out Color accentColor)
        {
            int s = Mathf.Clamp(stage, 1, 10);
            accentColor = s switch
            {
                1 => new Color(0.28f, 0.36f, 0.42f, 0.88f),
                2 => new Color(0.20f, 0.42f, 0.62f, 0.88f),
                3 => new Color(0.32f, 0.44f, 0.28f, 0.88f),
                4 => new Color(0.46f, 0.38f, 0.22f, 0.88f),
                5 => new Color(0.50f, 0.34f, 0.20f, 0.88f),
                6 => new Color(0.28f, 0.48f, 0.38f, 0.88f),
                7 => new Color(0.22f, 0.48f, 0.50f, 0.88f),
                8 => new Color(0.46f, 0.28f, 0.36f, 0.88f),
                9 => new Color(0.56f, 0.42f, 0.24f, 0.88f),
                _ => new Color(0.24f, 0.54f, 0.34f, 0.88f)
            };

            if (school == F2BuildingPresetSchool.LogPostAndFill)
            {
                (label, subLabel) = s switch
                {
                    1 => ("1: Ham Şantiye", "Düz alan, el arabası, araçlar ve tüm kütük/kalas malzemeleri"),
                    2 => ("2: Plan Çizili", "Malzemeler + 2 katlı, kapı & merdiven boşluklu çatı planı"),
                    3 => ("3: Direkler Dikili", "Plan + Tüm köşe, kapı söve ve mahya direkleri gömülü & sabit"),
                    4 => ("4: Oluk & Duvar", "Direk olukları oyulu + 1. ve 2. kat kütük duvarları örülü"),
                    5 => ("5: 2.Kat & Çatı Kirişi", "2. kat zemin kirişleri + tepe U-beşikleri + mahya & mertekler"),
                    6 => ("6: Zemin & Merdiven", "1. & 2. kat zemini (merdiven boşluklu) + 13 basamak merdiven"),
                    7 => ("7: Çatı & Kapı", "Eğimli ahşap çatı kaplaması + çalışan kapı & pencere kepenkleri"),
                    8 => ("8: Mobilyalı Ev", "Şömine, yatak, sandık, masa, bıçkı ve meşaleler dizili tam ev"),
                    9 => ("9: Sıva, Yalıtım & Korkuluk", "Samanlı kil sıva, badana, tavan yalıtımı, korkuluk & iç bölme"),
                    _ => ("10: Tam Yaşayan Ev + Hızar", "Odun rafı, kazan, yağmur oluğu+fıçı, kiler, halı, kandil & hızar")
                };
                return;
            }

            if (school == F2BuildingPresetSchool.LogCabinNotched)
            {
                (label, subLabel) = s switch
                {
                    1 => ("1: Şantiye & Çantı Kiti", "Düz alan, soyulmuş kütük yığınları, keser/balta ve el arabası"),
                    2 => ("2: 3B Çantı Planı", "Direksiz köşe kertikli 2 katlı çantı ev plan hologramı"),
                    3 => ("3: Temel Kütük Sıraları", "Direksiz çantı için alt taban yastık ve köşe kertik sıraları"),
                    4 => ("4: Kertikli Duvarlar", "1. ve 2. kat geçmeli çantı kütük duvarları + kapı/pencere söveleri"),
                    5 => ("5: Kiriş & Beşik Çatı", "Kat kirişleri, mahya ve eğimli çatı mertek iskeleti"),
                    6 => ("6: Döşeme & Merdiven", "1. & 2. kat döşeme kalasları + 13 basamaklı iç merdiven"),
                    7 => ("7: Çatı Kaplama & Kapı", "Ahşap çatı kaplaması + menteşeli kapı & açılır pencereler"),
                    8 => ("8: İç Mobilya & Şömine", "Taş şömine+baca, yatak, masa, sandık, bıçkı ve meşaleler"),
                    9 => ("9: Yalıtım & Harç Teknesi", "Kuru harç/yosun dolgu yalıtımı + dış harç karıştırma teknesi"),
                    _ => ("10: Tam Yaşam Çantı Evi", "Tüm istasyonlar, kiler kapağı, yağmur fıçısı ve mekanik hızar")
                };
                return;
            }

            if (school == F2BuildingPresetSchool.StoneMasonry)
            {
                (label, subLabel) = s switch
                {
                    1 => ("1: Şantiye & Taş Kiti", "Düz alan, kesme taş/tuğla, kireç harç kovası, keski & kemer iskelesi"),
                    2 => ("2: 3B Kâgir Planı", "0.40m şaşırtmalı taş/tuğla, kemerli kapı/pencere & beşik çatı planı"),
                    3 => ("3: Temel & Taban Taşları", "Zemin temel pabuçları ve alt sıra taban taşı örgüleri"),
                    4 => ("4: 0.40m Duvar & Kemer", "Şaşırtmalı taş/tuğla duvarlar, kama kemer taşları + ahşap kemer iskelesi"),
                    5 => ("5: Hatıl & Beşik Çatı", "Kilit taşı sonrası kemer iskelesi sökülür; ahşap hatıl & çatı kurulur"),
                    6 => ("6: Döşeme & Merdiven", "Kat döşeme kalasları + merdiven boşluğunda 13 basamak merdiven"),
                    7 => ("7: Çatı & Kapı/Pencere", "Kiremit çatı kaplaması + kapı ve kemer altı pencereler"),
                    8 => ("8: İç Mobilya & Şömine", "Taş şömine+baca, zanaat masası, yatak, sandık ve meşaleler"),
                    9 => ("9: Kireç Sıva & Tekne", "Kireç harç teknesi + yalıtımlı taş yapı"),
                    _ => ("10: Tam Yaşam Taş Evi", "Tüm üretim/depolama istasyonları, su fıçısı ve mekanik hızar")
                };
                return;
            }

            if (school == F2BuildingPresetSchool.ReinforcedConcrete)
            {
                (label, subLabel) = s switch
                {
                    1 => ("1: Şantiye & Beton Kiti", "Düz alan, taze beton, demir donatı, plywood kalıp, dikme & vibratör"),
                    2 => ("2: 3B Betonarme Planı", "Radye temel, seyrek kolon, tabliye, düz teras & son tuğla dolgu planı"),
                    3 => ("3: Radye & Kolon Kalıp", "Monolitik radye beton temel + donatılı & kalıplı seyrek beton kolonlar"),
                    4 => ("4: Kiriş & Dikme İskele", "Kat çerçeve kirişleri + geçici teleskopik dikme iskeleleri (tuğlasız!)"),
                    5 => ("5: Beton Tabliye & Teras", "Monolitik beton kat tabliyesi & 0.90m parapetli düz teras çatısı"),
                    6 => ("6: Kalıp Sök & Tuğla Ör", "Kürlenen kolon kalıp/dikmeleri SÖKÜLÜR; çerçeve içine tuğla EN SON örülür"),
                    7 => ("7: Kapı & Pencere", "Tuğla boşluklarına tam hizalı kapı ve pencere doğramaları"),
                    8 => ("8: İç Mobilya & Yaşam", "Şömine/ocak, çalışma tezgâhı, yatak, sandık ve iç aydınlatmalar"),
                    9 => ("9: Sıva & Harç Teknesi", "Dış harç teknesi ve ince sıva bitişleri"),
                    _ => ("10: Tam Yaşam Betonarme", "Tüm yaşam istasyonları, su fıçısı ve dış atölye kurulu bina")
                };
                return;
            }

            (label, subLabel) = s switch
            {
                1 => ("1: Şantiye & Çelik Kiti", "Düz alan, H-kolonlar, X-çapraz & trapez sac, ankraj ve tork anahtarı"),
                2 => ("2: 3B Çelik Planı", "Ankraj pabuçları, seyrek H-kolon, X-çapraz & trapez teras çatı planı"),
                3 => ("3: Ankraj & H-Kolonlar", "Beton ankraj temeli üzerinde bulonlu seyrek çelik H-kolonlar"),
                4 => ("4: Kiriş & X-Çapraz", "Çelik ana çerçeve kirişleri + parlak X-çapraz rüzgar gergileri"),
                5 => ("5: Trapez Tabliye & Teras", "Dikme iskelesiz kompozit trapez kat döşemeleri & düz teras çatısı"),
                6 => ("6: Merdiven & Cephe Dolgu", "Kat merdiveni + çelik iskelet arası cephe dolgu/kaplama duvarları"),
                7 => ("7: Kapı & Pencere", "Cephe açıklıklarına tam hizalı kapı ve pencere çerçeveleri"),
                8 => ("8: İç Mobilya & Yaşam", "İç ocak/şömine, masa, sandık, yatak ve meşaleler"),
                9 => ("9: Kaplama & Tekne", "Dış harç teknesi ve son cephe kaplama bitişleri"),
                _ => ("10: Tam Yaşam Çelik Ev", "Tüm yaşam istasyonları, su fıçısı ve mekanik hızar kurulu tesis")
            };
        }

        private void BeginF2StageGhostPreview(int stage)
            => BeginF2StageGhostPreview(F2BuildingPresetSchool.LogPostAndFill, stage);

        private void BeginF2StageGhostPreview(F2BuildingPresetSchool school, int stage)
        {
            int clamped = Mathf.Clamp(stage, 1, 10);
            Vector3 fwd = PlayerCamera != null
                ? new Vector3(PlayerCamera.transform.forward.x, 0f, PlayerCamera.transform.forward.z)
                : new Vector3(transform.forward.x, 0f, transform.forward.z);
            if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward;
            fwd.Normalize();

            float houseYaw = Mathf.Atan2(fwd.x, fwd.z) * Mathf.Rad2Deg;
            Vector3 padCenter = transform.position + fwd * 10.5f;
            int padTopY = Mathf.Clamp(Mathf.FloorToInt(transform.position.y) - 1, 4, MaxEditableVoxelY - 12);
            padCenter.y = padTopY + 0.52f;

            if (school == F2BuildingPresetSchool.LogPostAndFill)
            {
                _blueprintPlannerCtrl.BuildStagedTwoStoryBlueprint(padCenter, houseYaw, _worldChunks);
            }
            else
            {
                MapF2PresetSchool(school, out BuildingSchoolPlanKind planSchool, out bool isSteel);
                _blueprintPlannerCtrl.BuildStagedSchoolBlueprint(planSchool, isSteel, padCenter, houseYaw, _worldChunks, _rigidTimberBridge, _pendingF2RoofOverride);
            }

            _hasPendingF2StagePreview = true;
            _f2PreviewOpenedFrame = Time.frameCount;
            _pendingF2BuildingSchool = school;
            _pendingF2StageNumber = clamped;
            GetF2StageSliceMeta(school, clamped, out string lbl, out _, out _);
            _miningCtrl.LastFeedbackText =
                $"🏗️ [F2 · {GetF2SchoolDisplayNameTr(school)} · {lbl}] HAYALET ÖNİZLEME — [Enter] veya [Sol Tık] Kur | [ESC] / [Sağ Tık] İptal | ([Shift] Doğrudan Kur)";
        }

        public void ExecuteHouseStagingPreset(int stage)
            => ExecuteHouseStagingPreset(F2BuildingPresetSchool.LogPostAndFill, stage);

        private void ExecuteHouseStagingPreset(F2BuildingPresetSchool school, int stage)
        {
            int clamped = Mathf.Clamp(stage, 1, 10);
            if (school == F2BuildingPresetSchool.LogPostAndFill)
            {
                PrepareConstructionSitePadAndKit(out Vector3 padCenter, out float flatY, out float houseYaw, out Material? sharedMat, clearExistingStructures: true, school: school);
                padCenter.y = flatY;

                if (clamped >= 2)
                {
                    _blueprintPlannerCtrl.BuildStagedTwoStoryBlueprint(padCenter, houseYaw, _worldChunks);
                }

                float groundY = flatY;
                if (clamped >= 3)
                {
                    _rigidTimberBridge.SpawnStagedTwoStoryHouse(clamped, padCenter, houseYaw, sharedMat, _worldChunks, out groundY, out _);
                    _blueprintPlannerCtrl.SyncBuiltNodesFromWorld(_rigidTimberBridge, _timberInteriorCtrl, _miningCtrl);
                }

                if (clamped >= 7)
                {
                    _timberInteriorCtrl.SpawnStagedHouseFixtures(clamped, padCenter, groundY, houseYaw, sharedMat, _rigidTimberBridge);
                    if (clamped >= 2)
                    {
                        _blueprintPlannerCtrl.SyncBuiltNodesFromWorld(_rigidTimberBridge, _timberInteriorCtrl, _miningCtrl);
                    }
                }

                if (clamped >= 10)
                {
                    _blueprintPlannerCtrl.ClearAllNodes(keepUndoHistory: false);
                }

                _miningCtrl.LastFeedbackText = clamped switch
                {
                    1 => "🧱 [F2 Aşama 1/10] Ham Şantiye kuruldu! (8.5m+4.5m kütükler, 3.6m+2.4m omuz kalası istifi, El Arabası & malzemeler)",
                    2 => "📐 [F2 Aşama 2/10] Malzemeler + 2 Katlı, Kapı & Merdiven Boşluklu Beşik Çatı Planı çizildi!",
                    3 => "🪵 [F2 Aşama 3/10] Plan + Tüm köşe, kapı söve ve mahya direkleri dikilip toprağa gömüldü!",
                    4 => "🔨 [F2 Aşama 4/10] Direk olukları oyuldu + 1. ve 2. kat kütük duvarları kapı/pencere boşluklarıyla örüldü!",
                    5 => "🏗️ [F2 Aşama 5/10] 2. kat zemin kirişleri + direk tepesi U-beşikleri + mahya & eğimli mertekler atıldı!",
                    6 => "🪜 [F2 Aşama 6/10] 1. kat ve merdiven boşluklu 2. kat zemini döşendi + 13 basamaklı kat merdiveni kuruldu!",
                    7 => "🏠 [F2 Aşama 7/10] Eğimli ahşap zona çatı + çalışan ön kapı & pencere kepenkleri monte edildi!",
                    8 => "🛋️ [F2 Aşama 8/10] Temel mobilyalı ev hazır! (Şömine+Baca, Bıçkı Sehpası, Masa, Sandık, Üst Kat Yatağı)",
                    9 => "🧱 [F2 Aşama 9/10] Yalıtımlı & Sıvalı Ev! (Samanlı Kil İç Sıva, Kireç Badana, Korkuluk, İç Bölme, Çatı Saman Yalıtımı, Harç Teknesi)",
                    _ => "🏡 [F2 Aşama 10/10] Tam Yaşayan Ev! (Odun Kurutma, Kazan/Sırık, Yağmur Oluğu+Fıçı, Kiler Rafı/Kapağı, Alet Askısı, Halı, Kandil, Hızar)"
                };
                return;
            }

            MapF2PresetSchool(school, out BuildingSchoolPlanKind planSchool, out bool isSteelVariant);
            PrepareConstructionSitePadAndKit(out Vector3 schoolPadCenter, out float schoolFlatY, out float schoolYaw, out Material? schoolSharedMat, clearExistingStructures: true, school: school);
            schoolPadCenter.y = schoolFlatY;

            int spawnedPieces = 0;
            if (clamped >= 2)
            {
                _blueprintPlannerCtrl.BuildStagedSchoolBlueprint(planSchool, isSteelVariant, schoolPadCenter, schoolYaw, _worldChunks, _rigidTimberBridge, _pendingF2RoofOverride);
            }

            if (clamped >= 3)
            {
                float baseGroundY = Mathf.Max(schoolFlatY, _blueprintPlannerCtrl.LastStampedBaseY);
                spawnedPieces = _rigidTimberBridge.SpawnStagedSchoolHouseFromEmits(
                    planSchool,
                    isSteelVariant,
                    clamped,
                    _blueprintPlannerCtrl.EmittedElementsView,
                    baseGroundY,
                    _worldChunks,
                    schoolSharedMat);
                _blueprintPlannerCtrl.SyncBuiltNodesFromWorld(_rigidTimberBridge, _timberInteriorCtrl, _miningCtrl);

                if (spawnedPieces == 0)
                {
                    Debug.LogError($"[F2-SCHOOL-STAGE] FAILED school={planSchool} isSteel={isSteelVariant} stage={clamped} spawned=0!");
                    _miningCtrl.LastFeedbackText = $"⛔ [F2 · {GetF2SchoolDisplayNameTr(school)}] Yapı parçası oluşturulamadı (spawned=0)!";
                    return;
                }

                if (clamped >= 7)
                {
                    byte stagedPaintColor = clamped >= 10
                        ? (school == F2BuildingPresetSchool.ReinforcedConcrete
                            ? (byte)7 // PlasterPaintCream (206)
                            : (school == F2BuildingPresetSchool.SteelFrame ? (byte)1 : (byte)0)) // PlasterPaintWhite (200)
                        : (byte)0;
                    _timberInteriorCtrl.SpawnStagedSchoolFixtures(
                        clamped,
                        schoolPadCenter,
                        baseGroundY,
                        schoolYaw,
                        _blueprintPlannerCtrl.EmittedOpeningsView,
                        schoolSharedMat,
                        _rigidTimberBridge,
                        stagedPaintColor);
                    _blueprintPlannerCtrl.SyncBuiltNodesFromWorld(_rigidTimberBridge, _timberInteriorCtrl, _miningCtrl);
                }

                if (clamped >= 10)
                {
                    _blueprintPlannerCtrl.ClearAllNodes(keepUndoHistory: false);
                }
            }

            GetF2StageSliceMeta(school, clamped, out string stageTitle, out string stageDesc, out _);
            Debug.Log($"[F2-SCHOOL-STAGE] school={planSchool} isSteel={isSteelVariant} stage={clamped} spawned={spawnedPieces}");
            _miningCtrl.LastFeedbackText = $"🏗️ [F2 · {GetF2SchoolDisplayNameTr(school)} · {stageTitle}] {stageDesc}";
        }

        private void EnsureUnifiedRadialWheelWired()
        {
            if (_unifiedRadialWheelWired) return;
            _unifiedRadialWheelWired = true;
            _unifiedRadialWheel.OnSubWheelRequested = PopulateRadialSubWheel;
            _unifiedRadialWheel.OnSliceSelected = HandleRadialSliceSelected;
        }

        private void StepUnifiedRadialWheelAndTrigger(bool menuOpen)
        {
            EnsureUnifiedRadialWheelWired();
            if (menuOpen)
            {
                if (_unifiedRadialWheel.IsOpen) _unifiedRadialWheel.Close(restoreCursorLock: false);
                return;
            }

            if (_unifiedRadialWheel.StepInput()) return;

            if (_holsterCtrl.IsBackpackOpen || _holsterCtrl.InventoryUi.IsCreativeCatalogOpen)
                return;

            if (Input.GetKeyDown(KeyCode.F2) && Time.frameCount != _unifiedRadialWheel.LastClosedFrame)
            {
                OpenHouseStagingRadialWheelF2();
                return;
            }

            bool ctrlHeld = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
            bool altHeld = Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt);
            if (ctrlHeld || altHeld)
                return;

            if (Input.GetKeyDown(KeyCode.V) && Time.frameCount != _unifiedRadialWheel.LastClosedFrame)
            {
                OpenContextWheelForKeyV();
            }
        }

        private void OpenHouseStagingRadialWheelF2()
        {
            EnsureUnifiedRadialWheelWired();
            _unifiedRadialWheel.BeginMainWheel(RadialWheelContextId.HouseStagingF2, "🏗️ [F2] BİNA\nTÜRLERİ");
            _unifiedRadialWheel.AddMainSlice((int)F2BuildingPresetSchool.LogPostAndFill, "Sütunlu Kütük", "10 Aşama · Gömme Direk + Kütük Duvar + Beşik Çatı", new Color(0.76f, 0.50f, 0.24f, 0.90f), opensSubWheel: true);
            _unifiedRadialWheel.AddMainSlice((int)F2BuildingPresetSchool.LogCabinNotched, "Yığma Çantı", "10 Aşama · Direksiz Kertikli Kütük Ekolü", new Color(0.38f, 0.68f, 0.36f, 0.90f), opensSubWheel: true);
            _unifiedRadialWheel.AddMainSlice((int)F2BuildingPresetSchool.StoneMasonry, "Taş / Tuğla", "10 Aşama · 0.40m Şaşırtmalı Kâgir + Kemer + Beşik", new Color(0.76f, 0.46f, 0.34f, 0.90f), opensSubWheel: true);
            _unifiedRadialWheel.AddMainSlice((int)F2BuildingPresetSchool.ReinforcedConcrete, "Betonarme", "10 Aşama · Radye + Kolon + Tabliye + En Son Tuğla", new Color(0.46f, 0.62f, 0.84f, 0.90f), opensSubWheel: true);
            _unifiedRadialWheel.AddMainSlice((int)F2BuildingPresetSchool.SteelFrame, "Çelik İskelet", "10 Aşama · H-Kolon + X-Çapraz + Trapez Teras", new Color(0.30f, 0.74f, 0.76f, 0.90f), opensSubWheel: true);
            _unifiedRadialWheel.OpenImmediateAsToggle(KeyCode.F2);
        }

        private void OpenSwordStanceRadialWheel(KeyCode key)
        {
            EnsureUnifiedRadialWheelWired();
            _unifiedRadialWheel.StartKeyHoldOrToggle(key, RadialWheelContextId.SwordStances, "⚔️ KILIÇ\nSTİL ÇARKI", w =>
            {
                bool bypass = _holsterCtrl.IsCreativeMode;
                for (int s = 0; s < 4; s++)
                {
                    var st = (CombatMartialStance)s;
                    bool unlocked = _combatBridge.IsMartialStanceUnlocked(st, bypass);
                    bool cur = _combatBridge.ActiveMartialStance == st;
                    string lbl = Stage1DirectionalCombatBridge.GetStanceLabelForWheel(st);
                    w.AddMainSlice(s, unlocked ? lbl : $"🔒 {lbl}",
                        unlocked ? $"Dojo Stiline geç: {lbl}" : "Kilitli — Dojo parşömeni ile açılır",
                        new Color(0.24f, 0.34f, 0.56f, 0.85f), isActiveCurrent: cur, isLocked: !unlocked);
                }
                bool halfActive = _combatBridge.IsHalfSwordActive;
                w.AddMainSlice(100, halfActive ? "⚔️ Normal Tutuş" : "⚔️ Yarı-Kılıç",
                    "Halbschwert zırh delme / yakın mesafe tutuşunu aç-kapat",
                    new Color(0.55f, 0.28f, 0.24f, 0.85f), isActiveCurrent: halfActive);
            });
        }

        private void OpenContextWheelForKeyV()
        {
            if (_architectSiteCamera != null && _architectSiteCamera.IsOverheadActive)
            {
                return;
            }
            if (_blueprintPlannerCtrl.IsDrawingModeActive)
            {
                _unifiedRadialWheel.StartKeyHoldOrToggle(KeyCode.V, RadialWheelContextId.BlueprintPlanner, "📐 EV PLANI\nÇARKI", w =>
                {
                    int cur = (int)_blueprintPlannerCtrl.ActiveTool;
                    w.AddMainSlice(7, "🏡 Oto Ev Planı", "Köşe A->B çek: İstenen boyutta 1-3 kat tam ev kabuğu!", new Color(0.22f, 0.56f, 0.36f, 0.88f), isActiveCurrent: cur == 7);
                    w.AddMainSlice(0, "📐 Duvar Hattı", "Tıkla-uzat duvar planı", new Color(0.20f, 0.42f, 0.62f, 0.85f), isActiveCurrent: cur == 0);
                    w.AddMainSlice(1, "🏠 Dikdörtgen Oda", "Tek çekişte tam oda planı", new Color(0.20f, 0.42f, 0.62f, 0.85f), isActiveCurrent: cur == 1);
                    w.AddMainSlice(2, "🟫 Kat Döşemesi", "Kat döşeme / merdiven boşluğu", new Color(0.20f, 0.42f, 0.62f, 0.85f), isActiveCurrent: cur == 2);
                    w.AddMainSlice(3, "🔺 Beşik Çatı", "Manuel beşik çatı alanı çizimi", new Color(0.20f, 0.42f, 0.62f, 0.85f), isActiveCurrent: cur == 3);
                    w.AddMainSlice(6, "⛺ Kırma Çatı (4 Eğim)", "Kalkan üçgeni sıfır: 4 yüzey mahyaya kapanır!", new Color(0.24f, 0.46f, 0.56f, 0.85f), isActiveCurrent: cur == 6);
                    w.AddMainSlice(4, "🚪 Kapı / 🪟 Pencere", "Duvar açıklığı kes", new Color(0.20f, 0.42f, 0.62f, 0.85f), isActiveCurrent: cur == 4);
                    w.AddMainSlice(5, "🪵 Tekli Direk", "Destek direği noktası", new Color(0.20f, 0.42f, 0.62f, 0.85f), isActiveCurrent: cur == 5);
                    w.AddMainSlice(100, "🏗️ Kat & Ara Direk", "1./2./3. Kat seçimi veya ara direk", new Color(0.42f, 0.36f, 0.20f, 0.85f), opensSubWheel: true);
                });
                return;
            }

            if (_miningCtrl.IsCrystalActive)
            {
                _unifiedRadialWheel.StartKeyHoldOrToggle(KeyCode.V, RadialWheelContextId.MatterCrystal, "💎 KRİSTAL\nÇARKI", w =>
                {
                    bool isNat = !_miningCtrl.IsFlattenModeActive && _miningCtrl.SelectedShapeId == 0;
                    bool isFlat = _miningCtrl.IsFlattenModeActive;
                    w.AddMainSlice(0, "🌿 Doğal Fırça", "Zemini bozmadan doğal arazi saçılımı", new Color(0.18f, 0.46f, 0.28f, 0.85f), isActiveCurrent: isNat);
                    w.AddMainSlice(1, "📐 Yer Düzleme", "Astroneer tipi düz teras açma/traşlama", new Color(0.18f, 0.48f, 0.54f, 0.85f), isActiveCurrent: isFlat);
                    w.AddMainSlice(10, "🧱 Blok & Duvarlar", "Küp, Döşeme, Kiriş, Ok Mazgalı, Korniş, Izgara", new Color(0.32f, 0.36f, 0.56f, 0.85f), opensSubWheel: true);
                    w.AddMainSlice(11, "⛰️ Rampa & Çatılar", "45°/22.5° Rampalar, Çatı Köşeleri, Merdiven", new Color(0.32f, 0.36f, 0.56f, 0.85f), opensSubWheel: true);
                    w.AddMainSlice(12, "🏛️ Kemer & Detay", "Sütun, Kemerler, Payanda, Kaide, Mikro-Blok", new Color(0.32f, 0.36f, 0.56f, 0.85f), opensSubWheel: true);
                    w.AddMainSlice(14, "🪨 Kristal Malzemesi", $"Şu an: {Stage1MatterCrystalAndMiningController.GetMaterialDisplayName(_miningCtrl.SelectedMaterialId)}", new Color(0.42f, 0.34f, 0.24f, 0.85f), opensSubWheel: true);
                    w.AddMainSlice(13, "🎯 Fırça Yarıçapı", $"Şu an: {_miningCtrl.BrushAreaLabel} ({_miningCtrl.BrushRadiusMeters:0.1}m)", new Color(0.46f, 0.36f, 0.20f, 0.85f), opensSubWheel: true);
                });
                return;
            }

            VisualInventorySlot activeSlot = _holsterCtrl.InventoryUi.GetActiveHotbarSlot();
            if (!activeSlot.IsEmpty && activeSlot.Kind == InventoryItemKind.ToolAxe)
            {
                _unifiedRadialWheel.StartKeyHoldOrToggle(KeyCode.V, RadialWheelContextId.AxeCarpentry, "🪓 BALTA\nKİP ÇARKI", w =>
                {
                    bool autoOn = _timberPreviewCtrl.AxeAutoAssistEnabled;
                    var m = _timberPreviewCtrl.CurrentAxeMode;
                    w.AddMainSlice(0, "✨ Akıllı Otomatik", "Baktığın yere göre Tepe Beşiği / Oluk / Zıvana / Kesim seçer", new Color(0.20f, 0.52f, 0.38f, 0.88f), isActiveCurrent: autoOn);
                    w.AddMainSlice(5, "🪓 Tepe Kiriş Beşiği", "Direk tepesine kiriş/mahya için U-beşik oyar (Zıvanasız!)", new Color(0.26f, 0.44f, 0.32f, 0.85f), isActiveCurrent: !autoOn && m == Stage1RigidTimberBridge.AxeCarpentryToolMode.TopBeamSaddle);
                    w.AddMainSlice(2, "🧱 Dikey Duvar Oluğu", "Dikili direğin yan yüzüne duvar oluğu oyar", new Color(0.32f, 0.38f, 0.52f, 0.85f), isActiveCurrent: !autoOn && m == Stage1RigidTimberBridge.AxeCarpentryToolMode.VerticalWallGroove);
                    w.AddMainSlice(3, "🔩 Yan Kiriş & Zıvana", "Ara kat kiriş cebi, kütük zıvana dili veya eyer kertiği", new Color(0.46f, 0.36f, 0.20f, 0.85f), isActiveCurrent: !autoOn && m == Stage1RigidTimberBridge.AxeCarpentryToolMode.SideMortiseAndNotch);
                    w.AddMainSlice(1, "🪵 Ağaç & Kütük Kesim", "Yerdeki kütüğü/ağacı keser (ayaktaki yapı %100 korumalı)", new Color(0.34f, 0.40f, 0.28f, 0.85f), isActiveCurrent: !autoOn && m == Stage1RigidTimberBridge.AxeCarpentryToolMode.TreeAndLooseChop);
                    w.AddMainSlice(4, "✂️ Direk Ucu Budama", "Çatı üstünden taşan fazla direk ucunu keser", new Color(0.54f, 0.24f, 0.24f, 0.85f), isActiveCurrent: !autoOn && m == Stage1RigidTimberBridge.AxeCarpentryToolMode.StructuralTrimAndCut);
                });
                return;
            }

            if (!activeSlot.IsEmpty && activeSlot.Kind == InventoryItemKind.StairKit)
            {
                _unifiedRadialWheel.StartKeyHoldOrToggle(KeyCode.V, RadialWheelContextId.PlankOrThatchSurface, "🪜 KAT MERDİVENİ\nYÖN ÇARKI", w =>
                {
                    w.AddMainSlice(1, "🪜 Kat Merdiveni", "13 basamaklı çıkılabilir kat merdiveni (Merdiven Kiti) | [R] Döndür", new Color(0.30f, 0.38f, 0.54f, 0.88f), isActiveCurrent: true);
                });
                return;
            }
            if (!activeSlot.IsEmpty && (activeSlot.Kind is InventoryItemKind.TimberPlank or InventoryItemKind.ThatchBundle))
            {
                _unifiedRadialWheel.StartKeyHoldOrToggle(KeyCode.V, RadialWheelContextId.PlankOrThatchSurface, "🪵 TEKİL KALAS / SAZ\nYERLEŞTİRME ÇARKI", w =>
                {
                    int pm = _timberPreviewCtrl.CurrentPlankMode;
                    w.AddMainSlice(0, "🪵 Yüzeye & Kenara Hizala", "Mertek, kiriş, duvar veya komşu kalasa 1× tekil tahta yaslar", new Color(0.22f, 0.48f, 0.36f, 0.88f), isActiveCurrent: !_optionalPlankPreview.IsActive && pm == 0);
                    w.AddMainSlice(2, "🔄 Yüzeyde 90° Çevir", "Mertek veya kiriş boyunca 90° dik yönde tekil tahta çakar", new Color(0.36f, 0.44f, 0.28f, 0.88f), isActiveCurrent: !_optionalPlankPreview.IsActive && pm == 2);
                    w.AddMainSlice(3, "📐 Serbest Açı / Rampa", "Desteğe/zemine serbest açıyla tekil tahta ([R] 45°, [Shift+R] Eğim)", new Color(0.44f, 0.36f, 0.22f, 0.88f), isActiveCurrent: !_optionalPlankPreview.IsActive && pm == 3);
                    w.AddMainSlice(4, "📏 Çoklu Sıra Önizleme", "Opsiyonel çoklu 0.24m kalas sırası önizler ([Enter] Onayla | [ESC] Manuel)", new Color(0.20f, 0.44f, 0.58f, 0.88f), isActiveCurrent: _optionalPlankPreview.IsActive);
                });
                return;
            }

            if (!activeSlot.IsEmpty &&
                (activeSlot.Kind is InventoryItemKind.FiredBrick or InventoryItemKind.AshlarBlock or InventoryItemKind.FreshConcreteBucket))
            {
                _unifiedRadialWheel.StartKeyHoldOrToggle(KeyCode.V, RadialWheelContextId.PlankOrThatchSurface, "🧱 KÂGİR / BETON\nYARDIM ÇARKI", w =>
                {
                    w.AddMainSlice(0, "🧱 Tekil Manuel Yerleşim", "Nişangah yönünde tekil tuğla / taş veya tek kova beton dökümü", new Color(0.22f, 0.48f, 0.36f, 0.88f), isActiveCurrent: !_courseAssistPreview.IsActive);
                    w.AddMainSlice(10, "📏 Sıra / Toplu Döküm Önizleme", "Hayalet 1 sıra tuğla veya toplu beton döküm önizlemesi ([Tab] -> [Enter])", new Color(0.20f, 0.44f, 0.58f, 0.88f), isActiveCurrent: _courseAssistPreview.IsActive);
                });
                return;
            }

            if (TryResolveHeldSoilBackfillMaterial(out _))
            {
                bool isTerrainSoilMode = _soilPlacementMode != SoilPlacementMode.LooseClod;
                _unifiedRadialWheel.StartKeyHoldOrToggle(KeyCode.V, RadialWheelContextId.SoilPlacement, "🧱 TOPRAK\nYERLEŞTİRME", w =>
                {
                    w.AddMainSlice(1, "⛰️ Toprak Yığ / Çukur Doldur", "Nişan aldığın yere doğal toprak vokseli koyar (çukur doldurur veya tepe/rampa yapar)", new Color(0.24f, 0.50f, 0.34f, 0.88f), isActiveCurrent: isTerrainSoilMode);
                    w.AddMainSlice(3, "🪨 Serbest Topak Koy", "Kömür ocağı / Bloomery için fiziksel 3B topak bırakır", new Color(0.42f, 0.34f, 0.26f, 0.88f), isActiveCurrent: !isTerrainSoilMode);
                });
                return;
            }

            bool hasRealLog = Stage1TimberPlacementPreviewController.TryPeekAvailableRealLog(transform, _logArchCartCtrl, _holsterCtrl, _timberSiteRigCtrl, out int srcKind, out _, out _, out _, out _);
            bool allowLog = activeSlot.IsEmpty || _logArchCartCtrl.IsPullingCart || _holsterCtrl.IsCarryingShoulderLog;
            if (hasRealLog && allowLog && srcKind != 3)
            {
                _unifiedRadialWheel.StartKeyHoldOrToggle(KeyCode.V, RadialWheelContextId.RealLogPlacement, "🪵 KÜTÜK\nYERLEŞİM ÇARKI", w =>
                {
                    bool autoM = _timberPreviewCtrl.LogAutoOrientMode;
                    bool vert = _timberPreviewCtrl.LogVerticalMode;
                    w.AddMainSlice(0, "✨ Akıllı Otomatik", "Planda dikey direk, iki destek arası kiriş/eğimli mertek olur", new Color(0.22f, 0.48f, 0.36f, 0.88f), isActiveCurrent: autoM);
                    w.AddMainSlice(1, "🪵 Dikey Ana Direk", "Her zaman dikey ana taşıyıcı direk olarak diker", new Color(0.32f, 0.42f, 0.52f, 0.85f), isActiveCurrent: !autoM && vert);
                    w.AddMainSlice(2, "➖ Kiriş / Mertek / Duvar", "Yatay kiriş, eğimli mertek veya oluklu duvar kütüğü", new Color(0.46f, 0.36f, 0.22f, 0.85f), isActiveCurrent: !autoM && !vert);
                });
                return;
            }

            if (_timberInteriorCtrl.HasNearbySawhorse(transform.position, 4.2f))
            {
                _unifiedRadialWheel.StartKeyHoldOrToggle(KeyCode.V, RadialWheelContextId.SawhorseRecipes, "🪚 BIÇKI\nSEHPASI", w =>
                {
                    w.AddMainSlice(0, "🪵 Yapı Parçaları", "4× Kalas, Kat Merdiveni Kiti, Vinç Makarası (3)", new Color(0.32f, 0.44f, 0.26f, 0.88f), opensSubWheel: true);
                    w.AddMainSlice(1, "🚪 Kapı & Mobilya Kitleri", "Kapı, Pencere Kepengi, Yatak, Sandık, Masa, Meşale, Raf (7)", new Color(0.46f, 0.34f, 0.22f, 0.88f), opensSubWheel: true);
                    w.AddMainSlice(2, "🏡 Yaşayan Ev & Sıva Kitleri", "Harç Teknesi, Odun Rafı, Kazan, Fıçı, Kiler, Halı, Kandil, Korkuluk, Hızar (10)", new Color(0.28f, 0.42f, 0.56f, 0.88f), opensSubWheel: true);
                });
                return;
            }

            if (_holsterCtrl.IsCreativeMode)
            {
                _unifiedRadialWheel.StartKeyHoldOrToggle(KeyCode.V, RadialWheelContextId.CreativeDebug, "🛠️ [F4] TEST\nÇARKI", w =>
                {
                    w.AddMainSlice(0, "🌤️ Hava Durumu", "Otomatik, Yağmur, Fırtına, Kar, Tipi, Güneşli", new Color(0.22f, 0.42f, 0.58f, 0.85f), opensSubWheel: true);
                    w.AddMainSlice(1, "🧭 Mağara & Biyom", "Başlangıç, 3 Mağara, Orman, Bataklık, Buzul, Kanyon, Uçan Adalar, Kıta Sınırı", new Color(0.34f, 0.44f, 0.28f, 0.85f), opensSubWheel: true);
                    w.AddMainSlice(2, "⏱️ Zaman Ölçeği", $"Şu an: {Stage1GameSettings.TimeScaleMultiplier:0}x (1x .. 600x)", new Color(0.48f, 0.36f, 0.22f, 0.85f), opensSubWheel: true);
                });
            }
        }

        private void PopulateRadialSubWheel(RadialWheelContextId ctx, int parentActionId, int _)
        {
            if (ctx == RadialWheelContextId.HouseStagingF2)
            {
                int schoolIdx = Mathf.Clamp(parentActionId, 0, 4);
                F2BuildingPresetSchool school = (F2BuildingPresetSchool)schoolIdx;
                for (int stage = 1; stage <= 10; stage++)
                {
                    GetF2StageSliceMeta(school, stage, out string lbl, out string subLbl, out Color col);
                    _unifiedRadialWheel.AddSubSlice(
                        schoolIdx * 100 + stage,
                        lbl,
                        subLbl,
                        col,
                        isActiveCurrent: _hasPendingF2StagePreview && _pendingF2BuildingSchool == school && _pendingF2StageNumber == stage);
                }
                return;
            }

            if (ctx == RadialWheelContextId.BlueprintPlanner && parentActionId == 100)
            {
                for (int s = 0; s < 3; s++)
                {
                    _unifiedRadialWheel.AddSubSlice(s, $"{s + 1}. Kat (+{s * 2.6f:0.0}m)", $"Aktif çizim katını {s + 1}. kata al", new Color(0.22f, 0.42f, 0.58f, 0.88f), isActiveCurrent: _blueprintPlannerCtrl.ActiveStoryIndex == s);
                }
                _unifiedRadialWheel.AddSubSlice(10, "🪵 Ara Direk Aç/Kapat", "3.2m üstü duvarlarda otomatik ara destek direği", new Color(0.42f, 0.36f, 0.22f, 0.88f), isActiveCurrent: _blueprintPlannerCtrl.AutoIntermediatePosts);
                _unifiedRadialWheel.AddSubSlice(11, "↩️ Geri Al (Undo)", "Son çizilen plan parçasını geri al", new Color(0.54f, 0.26f, 0.24f, 0.88f));
                return;
            }

            if (ctx == RadialWheelContextId.MatterCrystal)
            {
                byte curShape = _miningCtrl.SelectedShapeId;
                void AddCrystalShape(byte shapeId) => _unifiedRadialWheel.AddSubSlice(shapeId, Stage1MatterCrystalAndMiningController.GetShapeDisplayName(shapeId), "Bu mimari şekli seç", new Color(0.28f, 0.38f, 0.58f, 0.88f), isActiveCurrent: curShape == shapeId);
                if (parentActionId == 10)
                {
                    AddCrystalShape(1); AddCrystalShape(8); AddCrystalShape(9); AddCrystalShape(15); AddCrystalShape(17); AddCrystalShape(19);
                }
                else if (parentActionId == 11)
                {
                    AddCrystalShape(3); AddCrystalShape(10); AddCrystalShape(11); AddCrystalShape(12); AddCrystalShape(13); AddCrystalShape(14);
                }
                else if (parentActionId == 12)
                {
                    AddCrystalShape(2); AddCrystalShape(4); AddCrystalShape(5); AddCrystalShape(18); AddCrystalShape(16); AddCrystalShape(20); AddCrystalShape(6); AddCrystalShape(7); AddCrystalShape(63);
                }
                else if (parentActionId == 13)
                {
                    int maxAllowed = _holsterCtrl.IsCreativeMode
                        ? (Stage1MatterCrystalAndMiningController.BrushRadiusStepCount - 1)
                        : Stage1MatterCrystalAndMiningController.GetMaxBrushIndexForCrystalTier(Mathf.Max(1, _miningCtrl.CurrentCrystalTier));
                    for (int r = 0; r < Stage1MatterCrystalAndMiningController.BrushRadiusStepCount; r++)
                    {
                        bool locked = r > maxAllowed;
                        string lbl = Stage1MatterCrystalAndMiningController.GetBrushRadiusLabelAt(r);
                        _unifiedRadialWheel.AddSubSlice(
                            200 + r,
                            locked ? $"🔒 {lbl}" : lbl,
                            locked ? $"Kilitli — Kademe T{r + 1} Kristal gerekir" : "Kristal vakum & fırça boyutu",
                            new Color(0.46f, 0.36f, 0.20f, 0.88f),
                            isActiveCurrent: _miningCtrl.CurrentBrushRadiusIndex == r,
                            isLocked: locked);
                    }
                }
                else if (parentActionId == 14)
                {
                    var mats = Stage1MatterCrystalAndMiningController.GetCrystalBuildableMaterials();
                    int cnt = Mathf.Min(mats.Length, 12);
                    for (int i = 0; i < cnt; i++)
                    {
                        byte matId = mats[i];
                        int stock = _miningCtrl.GetMaterialCountInCrystal(matId);
                        bool locked = !_holsterCtrl.IsCreativeMode && stock <= 0;
                        string mName = Stage1MatterCrystalAndMiningController.GetMaterialDisplayName(matId);
                        string stockLbl = _holsterCtrl.IsCreativeMode ? "∞" : stock.ToString();
                        _unifiedRadialWheel.AddSubSlice(
                            300 + matId,
                            locked ? $"🔒 {mName}" : $"{mName} ({stockLbl})",
                            locked ? "Stok yok — önce Sol Tık ile vakumla" : $"Kristal yapı malzemesini seç (Stok: {stockLbl})",
                            new Color(0.42f, 0.34f, 0.24f, 0.88f),
                            isActiveCurrent: _miningCtrl.SelectedMaterialId == matId,
                            isLocked: locked);
                    }
                }
                return;
            }

            if (ctx == RadialWheelContextId.SawhorseRecipes)
            {
                int curIdx = _timberInteriorCtrl.GetSawhorseSelectedRecipeNear(transform.position, 4.2f);
                if (parentActionId == 0)
                {
                    int[] ids = { 0, 9, 8 };
                    for (int i = 0; i < ids.Length; i++)
                    {
                        var rec = Stratocraft.Physics.RigidTimber.TimberCabinInteriorSystem.SawhorseRecipes[ids[i]];
                        _unifiedRadialWheel.AddSubSlice(ids[i], rec.DisplayName, "Bıçkı Sehpası [E] üretim tarifini ayarla", new Color(0.30f, 0.46f, 0.26f, 0.88f), isActiveCurrent: curIdx == ids[i]);
                    }
                }
                else if (parentActionId == 1)
                {
                    int[] ids = { 1, 2, 3, 4, 5, 6, 7 };
                    for (int i = 0; i < ids.Length; i++)
                    {
                        var rec = Stratocraft.Physics.RigidTimber.TimberCabinInteriorSystem.SawhorseRecipes[ids[i]];
                        _unifiedRadialWheel.AddSubSlice(ids[i], rec.DisplayName, "Bıçkı Sehpası [E] kit tarifini ayarla", new Color(0.46f, 0.34f, 0.22f, 0.88f), isActiveCurrent: curIdx == ids[i]);
                    }
                }
                else
                {
                    int[] ids = { 10, 11, 12, 13, 14, 15, 16, 17, 18, 19 };
                    for (int i = 0; i < ids.Length; i++)
                    {
                        var rec = Stratocraft.Physics.RigidTimber.TimberCabinInteriorSystem.SawhorseRecipes[ids[i]];
                        _unifiedRadialWheel.AddSubSlice(ids[i], rec.DisplayName, "Bıçkı Sehpası [E] yaşayan ev kiti tarifini ayarla", new Color(0.28f, 0.42f, 0.56f, 0.88f), isActiveCurrent: curIdx == ids[i]);
                    }
                }
                return;
            }

            if (ctx == RadialWheelContextId.CreativeDebug)
            {
                if (parentActionId == 0)
                {
                    string[] wNames = { "🔄 Otomatik İklim", "🌧️ Yağmur", "⛈️ Sağanak Fırtına", "❄️ Kar Yağışı", "🌨️ Tipi / Bora", "☀️ Açık Hava" };
                    for (int i = 0; i < wNames.Length; i++)
                        _unifiedRadialWheel.AddSubSlice(10 + i, wNames[i], "Hava durumunu anında değiştir", new Color(0.22f, 0.42f, 0.58f, 0.88f), isActiveCurrent: _testWeatherOverrideMode == i);
                }
                else if (parentActionId == 1)
                {
                    string[] bNames =
                    {
                        "🏠 Başlangıç Vadisi", "🕳️ Sığ Mağara (Y=75)", "💎 Orta Mağara (Y=54)", "🌋 Magma Tabanı (Y=12)",
                        "🌲 Demir Ormanı", "☠️ Zehirli Bataklık", "🏔️ Buzul Dağları", "🏜️ Kızıl Kanyon",
                        "☁️ Uçan Adalar", "🌌 Kıta Sınırı"
                    };
                    for (int i = 0; i < bNames.Length; i++)
                        _unifiedRadialWheel.AddSubSlice(50 + i, bNames[i], "Bu bölgeye hızlı ışınlan", new Color(0.32f, 0.44f, 0.28f, 0.88f));
                }
                else if (parentActionId == 2)
                {
                    float[] speeds = { 1f, 5f, 20f, 60f, 240f, 600f };
                    for (int i = 0; i < speeds.Length; i++)
                        _unifiedRadialWheel.AddSubSlice(100 + i, $"{speeds[i]:0}× Hız", "Dünya zaman akış çarpanını seç", new Color(0.48f, 0.36f, 0.22f, 0.88f), isActiveCurrent: Mathf.Abs(Stage1GameSettings.TimeScaleMultiplier - speeds[i]) < 0.5f);
                }
            }
        }

        private void HandleRadialSliceSelected(RadialWheelContextId ctx, int actionId, bool isSubSlice)
        {
            switch (ctx)
            {
                case RadialWheelContextId.AxeCarpentry:
                {
                    if (actionId == 0)
                    {
                        _timberPreviewCtrl.SetAxeAutoAssist(true);
                        _miningCtrl.LastFeedbackText = "✨ BALTA AKILLI OTOMATİK KİP: Tepede U-Beşik, ortada Dikey Oluk, kiriş kotunda Zıvana, yerde Kesim!";
                    }
                    else
                    {
                        var mode = actionId switch
                        {
                            5 => Stage1RigidTimberBridge.AxeCarpentryToolMode.TopBeamSaddle,
                            2 => Stage1RigidTimberBridge.AxeCarpentryToolMode.VerticalWallGroove,
                            3 => Stage1RigidTimberBridge.AxeCarpentryToolMode.SideMortiseAndNotch,
                            4 => Stage1RigidTimberBridge.AxeCarpentryToolMode.StructuralTrimAndCut,
                            _ => Stage1RigidTimberBridge.AxeCarpentryToolMode.TreeAndLooseChop
                        };
                        _timberPreviewCtrl.SetAxeModeDirect(mode);
                        string modeTr = mode switch
                        {
                            Stage1RigidTimberBridge.AxeCarpentryToolMode.TopBeamSaddle => "Tepe Kiriş Beşiği (U-Oluk)",
                            Stage1RigidTimberBridge.AxeCarpentryToolMode.VerticalWallGroove => "Dikey Duvar Oluğu",
                            Stage1RigidTimberBridge.AxeCarpentryToolMode.SideMortiseAndNotch => "Yan Kiriş Yuvası & Eyer Kertiği",
                            Stage1RigidTimberBridge.AxeCarpentryToolMode.StructuralTrimAndCut => "Yapı Kesim & Direk Budama",
                            _ => "Ağaç & Kütük Kesim"
                        };
                        _miningCtrl.LastFeedbackText = $"🪓 Balta Kipi Seçildi ([V Basılı Tut] Çark): {modeTr}";
                    }
                    break;
                }
                case RadialWheelContextId.PlankOrThatchSurface:
                {
                    if (actionId == 10)
                    {
                        VisualInventorySlot curCourseSlot = _holsterCtrl.InventoryUi.GetActiveHotbarSlot();
                        ToggleCourseAssistPreview(curCourseSlot.Kind);
                        break;
                    }
                    if (actionId == 4)
                    {
                        VisualInventorySlot curPlankSlot = _holsterCtrl.InventoryUi.GetActiveHotbarSlot();
                        ToggleOptionalPlankGridPreview(curPlankSlot.Kind);
                        break;
                    }
                    if (_courseAssistPreview.IsActive)
                    {
                        _courseAssistPreview.Cancel();
                        HideCourseAssistGhostVisuals();
                    }
                    if (_optionalPlankPreview.IsActive)
                    {
                        _optionalPlankPreview.Cancel();
                        HideOptionalPlankGhostVisuals();
                    }
                    _timberPreviewCtrl.SetPlankModeDirect(actionId);
                    _miningCtrl.LastFeedbackText = actionId switch
                    {
                        1 => "🪜 KAT MERDİVENİ seçildi ([R] Yön).",
                        2 => "🔄 YÜZEYDE 90° ÇEVİR seçildi — Tekil tahtayı destek eksenine dik koyar.",
                        3 => "📐 SERBEST AÇI / RAMPA seçildi ([R] 45° Yön, [Shift+R] 0°/30°/45°/90° Eğim).",
                        _ => "🪵 YÜZEYE & KENARA HİZALA seçildi — Tekil kalası mertek, kiriş veya yan kalasa düz çakar."
                    };
                    break;
                }
                case RadialWheelContextId.RealLogPlacement:
                {
                    if (actionId == 0) _timberPreviewCtrl.SetLogModeDirect(autoOrient: true, vertical: true);
                    else if (actionId == 1) _timberPreviewCtrl.SetLogModeDirect(autoOrient: false, vertical: true);
                    else _timberPreviewCtrl.SetLogModeDirect(autoOrient: false, vertical: false);
                    _miningCtrl.LastFeedbackText = actionId == 0
                        ? "✨ KÜTÜK AKILLI YÖN: Planda dikey direk, iki destek arası kiriş/mertek olur."
                        : (actionId == 1 ? "🪵 Kütük: DİKEY ANA DİREK modu." : "➖ Kütük: YATAY KİRİŞ / EĞİMLİ MERTEK modu.");
                    break;
                }
                case RadialWheelContextId.BlueprintPlanner:
                {
                    if (!isSubSlice && actionId >= 0 && actionId <= 6)
                        _blueprintPlannerCtrl.SetActiveToolDirect((BlueprintDrawTool)actionId, _miningCtrl);
                    else if (isSubSlice && actionId >= 0 && actionId <= 2)
                        _blueprintPlannerCtrl.SetStoryIndex(actionId, _miningCtrl);
                    else if (isSubSlice && actionId == 10)
                        _blueprintPlannerCtrl.ToggleAutoIntermediatePosts(_miningCtrl);
                    else if (isSubSlice && actionId == 11)
                        _blueprintPlannerCtrl.UndoLastBatch(_miningCtrl);
                    break;
                }
                case RadialWheelContextId.SawhorseRecipes:
                {
                    if (_timberInteriorCtrl.SetSawhorseRecipeNear(transform.position, actionId, out string shMsg, 4.2f))
                        _miningCtrl.LastFeedbackText = shMsg;
                    break;
                }
                case RadialWheelContextId.MatterCrystal:
                {
                    if (!isSubSlice && actionId == 0) _miningCtrl.SetCrystalNaturalMode();
                    else if (!isSubSlice && actionId == 1) _miningCtrl.SetCrystalFlattenMode();
                    else if (isSubSlice && actionId >= 300) _miningCtrl.SetCrystalMaterialById((byte)(actionId - 300), _holsterCtrl.IsCreativeMode);
                    else if (isSubSlice && actionId >= 200) _miningCtrl.SetCrystalBrushRadiusIndex(actionId - 200, _holsterCtrl.IsCreativeMode);
                    else if (isSubSlice) _miningCtrl.SetCrystalArchitecturalShapeId((byte)actionId);
                    break;
                }
                case RadialWheelContextId.SoilPlacement:
                {
                    _soilPlacementMode = actionId == 3 ? SoilPlacementMode.LooseClod : SoilPlacementMode.NaturalMound;
                    _miningCtrl.LastFeedbackText = _soilPlacementMode == SoilPlacementMode.LooseClod
                        ? "🪨 TOPRAK: Serbest Topak Koy modu (Kömür ocağı / Bloomery için fiziksel 3B topak)."
                        : "⛰️ TOPRAK: Toprak Yığ / Çukur Doldur modu (Nişan aldığın yere doğal toprak vokseli koyar).";
                    break;
                }
                case RadialWheelContextId.SwordStances:
                {
                    if (actionId == 100)
                    {
                        _combatBridge.ToggleHalfSwordMode(_rigAnimator.PlayerLeftArmSevered);
                        _miningCtrl.LastFeedbackText = _combatBridge.LastCombatActionText;
                    }
                    else if (actionId >= 0 && actionId < 4)
                    {
                        _combatBridge.SetMartialStanceDirect((CombatMartialStance)actionId, bypassUnlock: _holsterCtrl.IsCreativeMode);
                        _miningCtrl.LastFeedbackText = _combatBridge.LastCombatActionText;
                    }
                    break;
                }
                case RadialWheelContextId.CreativeDebug:
                {
                    if (actionId >= 10 && actionId < 20)
                    {
                        _testWeatherOverrideMode = (actionId - 10) - 1;
                        CycleTestWeatherOverrideMode();
                    }
                    else if (actionId >= 50 && actionId < 70)
                    {
                        _biomeTeleportIndex = ((actionId - 50) - 1 + 10) % 10;
                        CycleContinentBiomeAndCaveTeleport();
                    }
                    else if (actionId >= 100 && actionId < 110)
                    {
                        float[] speeds = { 1f, 5f, 20f, 60f, 240f, 600f };
                        int idx = Mathf.Clamp(actionId - 100, 0, speeds.Length - 1);
                        Stage1GameSettings.SetTimeScaleMultiplier(speeds[idx]);
                        Stage1GameSettings.SaveToPrefs();
                        _miningCtrl.LastFeedbackText = $"⏱️ Zaman Ölçeği: {speeds[idx]:0}×";
                    }
                    break;
                }
                case RadialWheelContextId.HouseStagingF2:
                {
                    if (isSubSlice && actionId >= 1)
                    {
                        int schoolIdx = actionId / 100;
                        int stage = actionId % 100;
                        if (schoolIdx >= 0 && schoolIdx <= 4 && stage >= 1 && stage <= 10)
                        {
                            F2BuildingPresetSchool school = (F2BuildingPresetSchool)schoolIdx;
                            bool shiftImmediate = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
                            if (shiftImmediate)
                            {
                                _hasPendingF2StagePreview = false;
                                _pendingF2RoofOverride = null;
                                ExecuteHouseStagingPreset(school, stage);
                            }
                            else
                            {
                                _pendingF2RoofOverride = null;
                                BeginF2StageGhostPreview(school, stage);
                            }
                        }
                    }
                    break;
                }
            }
        }
    }
}
#endif

namespace Stratocraft.Character
{
    /// <summary>Toprak cukuru cevre zemin kotuna esitlemek icin saf yukseklik cozucu (DOK4 T10).</summary>
    public static class SoilFlushLevelUtility
    {
        public static int ComputeSurroundingRimY(System.ReadOnlySpan<int> neighborTopYs, int candidateY)
        {
            int bestRim = int.MinValue;
            for (int i = 0; i < neighborTopYs.Length; i++)
            {
                int y = neighborTopYs[i];
                if (y > candidateY + 2 || y < candidateY - 2) continue;
                if (y > bestRim) bestRim = y;
            }
            return bestRim == int.MinValue ? candidateY - 1 : bestRim;
        }

        public static int ResolveFlushTargetY(int candidateY, int surroundingRimY, out bool alreadyFlush)
        {
            if (candidateY > surroundingRimY)
            {
                alreadyFlush = true;
                return surroundingRimY;
            }
            alreadyFlush = false;
            return candidateY;
        }
    }
}
