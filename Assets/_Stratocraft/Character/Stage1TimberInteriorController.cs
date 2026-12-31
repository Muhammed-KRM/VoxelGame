#if UNITY_5_3_OR_NEWER
#nullable enable
using System; using Stratocraft.Contracts.Items;
using System.Collections.Generic;
using Stratocraft.Core.Constants;
using Stratocraft.Core.Construction;
using Stratocraft.Core.Modding;
using Stratocraft.Inventory.Data;
using Stratocraft.Inventory.Rendering;
using Stratocraft.Inventory.Systems;
using Stratocraft.Physics.Modding;
using Stratocraft.Physics.RigidTimber;
using Stratocraft.Voxel.Data;
using Stratocraft.Voxel.Jobs;
using UnityEngine;
using SysVec3 = System.Numerics.Vector3;
using SysQuat = System.Numerics.Quaternion;

namespace Stratocraft.Character
{
    public enum InteriorFixtureKind : byte
    {
        HingedDoor = 0,
        WindowShutter = 1,
        StoneFireplaceWithChimney = 2,
        SawhorseBench = 3,
        WoodBed = 4,
        StorageChest = 5,
        TableAndBench = 6,
        WallTorchSconce = 7,
        MortarMixingTrough = 8,
        FirewoodDryingRack = 9,
        HearthPotAndDryingPole = 10,
        RainWaterBarrel = 11,
        PantryShelfAndJars = 12,
        WallToolAndWeaponRack = 13,
        WovenRugAndHideMat = 14,
        RootCellarTrapdoor = 15,
        OilTallowLamp = 16,
        StairRailingSegment = 17,
        MechanicalSawmill = 18,
        CarpentryAssemblyBench = 19,
        BlacksmithWeldingBench = 20
    }

    /// <summary>
    /// Asama 2: Gercek Yasanabilir Ev Ici Kontrolcusu (0 yeni doku VRAM):
    /// - [E] ile 90° acilip kapanan, [Shift+E] ile icerden surgulenen menteseli ahsap kapi & pencere kepengi
    /// - Yanmaz tas altlik + tas somine + catidan 0.6m tasan baca (isinma + duman/O2)
    /// - Chinking (kil/yosun) derz yalitimi -> EnclosedRoom sicak oda aktiflesmesi
    /// - Bicki / Marangoz Sehpasi (Sawhorse): kutukten balta/keserle kalas, kapi, kepenk, yatak, sandik, masa uretimi
    /// </summary>
    public sealed class Stage1TimberInteriorController
    {
        public sealed class InteriorFixture
        {
            public uint Id;
            public InteriorFixtureKind Kind;
            public Vector3 Position;
            public float BaseYawDeg;
            public float DoorWidthM = 1.90f;
            public float PanelHeightM = 2.15f;
            public float ChimneyTopLocalY = 4.20f;
            public float RoofExitLocalY = -1f;
            public bool IsOpenOrLit;
            public bool IsBoltedLocked;
            public bool HasChimney;
            public GameObject? RootGo;
            public Transform? PivotTr;
            public GameObject? FlameGo;
            public GameObject? WorkLogGo;
            public Light? PointLight;
            public bool PointLightBudgetAllowed;
            public bool VisualBudgetAllowed;
            public int SelectedRecipeIdx;
            public int WorkProgressStep;
            public bool HasMountedPhysicalLog;
            public float MountedLogLengthM;
            public float MountedLogBaseDiameterM = 0.36f;
            public float MountedLogTopDiameterM = 0.30f;
            public TimberWoodSpecies MountedLogSpecies = TimberWoodSpecies.Pine;
            public float MountedLogMoisture01 = 0.35f;
            public byte MountedLogMat;
            public float SawCutProgress01;
            public TimberSectionPreset SelectedSectionPreset = TimberSectionPreset.Board3x15Cm;
            public bool UseFreeSectionDimensions;
            public float CustomBoardWidthM = 0.15f;
            public float CustomBoardThicknessM = 0.03f;
            public float CustomCutLengthM;
            public TimberMillingTier SelectedMillingTier = TimberMillingTier.FrameSaw;
            public CompositeAssemblyBench? AssemblyBench;
            public GameObject? AssemblyPartsGo;
            public CompositeDoorRecord DoorRecord;
            public bool HasCompositeDoorRecord;
            public bool HasTriedLazyDoorSupport;
            public Mesh? CustomCompositeDoorMesh;
            public AssemblyPartSlot[]? DoorCompositeParts;
            public int DoorCompositePartCount;
            public float DoorPushTorqueNm;
            public float DoorPushTimerSec;
            public float DoorTargetAngleRad;
            public bool DoorTargetActive;
            public float DrynessOrFill01;
            public float WaterLiters;
            public bool HasOiledHidePane;
            public byte SourceSubId;
            public float FuelRemainingSec = 720f;
            public byte BuildStage = 3;
            public float VerticalVelocityY;
            public ModContentId ProductContentId;
            public ModProductPhysicsBody PhysicsBody;
            public bool HasPhysicsBody;
            public bool IsDetachedFalling;
            public float ToppleTiltDeg;
            public float ToppleAngularVelDeg;
            public Vector3 ToppleAxis = Vector3.right;
            public VisualInventorySlot[]? StoredSlots;
            public GameObject?[]? RackItemVisuals;
            public ChimneyCombustionState Combustion = new ChimneyCombustionState
            {
                Oxygen01 = 1.0f,
                StackDraft01 = 0f,
                IndoorSmoke01 = 0f,
                HasAirIntake = 1,
                HasClearExhaust = 1,
                ExtinguishedByChoke = 0
            };
            public float SmokeEmitAccum;
        }

        private struct SmokePuffSlot
        {
            public bool Active;
            public bool IsDarkIndoorSmoke;
            public float Age;
            public float MaxLife;
            public Vector3 Position;
            public Vector3 Velocity;
            public float BaseScale;
            public GameObject? Go;
            public MeshFilter? Mf;
            public MeshRenderer? Mr;
        }

        private readonly struct FixtureCardDescriptor
        {
            public readonly ModContentId ContentId;
            public readonly byte KitSubId;
            public readonly bool IsWallMounted;
            public readonly bool BlocksHorizontalAndSupport;
            public readonly Vector3 FallbackSize;
            public readonly byte FallbackMaterialId;
            public readonly string DisplayLabel;

            public FixtureCardDescriptor(
                string contentPath,
                byte kitSubId,
                bool isWallMounted,
                bool blocksHorizontalAndSupport,
                Vector3 fallbackSize,
                byte fallbackMaterialId,
                string displayLabel)
            {
                ContentId = ModContentId.Create(ModContentId.DefaultNamespace, contentPath);
                KitSubId = kitSubId;
                IsWallMounted = isWallMounted;
                BlocksHorizontalAndSupport = blocksHorizontalAndSupport;
                FallbackSize = fallbackSize;
                FallbackMaterialId = fallbackMaterialId;
                DisplayLabel = displayLabel;
            }
        }

        // 21 Ic Mekan Mobilya & Istasyon Karti (InteriorFixtureKind 0..20 ile birebir indeksli, 0 switch-case)
        private static readonly FixtureCardDescriptor[] s_FixtureDescriptors =
        {
            new("fixture_hinged_wood_door",           0,  true,  true,  new Vector3(1.90f, 2.10f, 0.24f), MaterialIdCatalog.WoodPlank,     "Bileşik Kapı"),
            new("fixture_window_shutter",             0,  true,  true,  new Vector3(1.70f, 1.05f, 0.20f), MaterialIdCatalog.WoodPlank,     "Pencere Kepengi"),
            new("station_bloomery_furnace",           0,  false, true,  new Vector3(1.84f, 1.90f, 1.24f), MaterialIdCatalog.StoneBrick,    "Taş Şömine"),
            new("station_sawhorse_bench",             1,  false, true,  new Vector3(2.10f, 0.94f, 0.56f), MaterialIdCatalog.WoodPlank,     "Bıçkı Sehpası"),
            new("fixture_bed_frame",                  5,  false, true,  new Vector3(1.10f, 0.62f, 2.10f), MaterialIdCatalog.WoodPlank,     "Ahşap Yatak"),
            new("fixture_storage_chest",              3,  false, true,  new Vector3(1.04f, 0.62f, 0.64f), MaterialIdCatalog.WoodPlank,     "Sandık"),
            new("fixture_table_and_bench",            4,  false, true,  new Vector3(1.76f, 0.86f, 1.72f), MaterialIdCatalog.WoodPlank,     "Masa & Bank"),
            new("fixture_wall_torch_sconce",          0,  true,  false, new Vector3(0.24f, 0.52f, 0.24f), MaterialIdCatalog.OakWood,       "Duvar Meşalesi"),
            new("fixture_mortar_mixing_trough",       7,  false, true,  new Vector3(1.52f, 0.68f, 0.84f), MaterialIdCatalog.OakWood,       "Harç Teknesi"),
            new("fixture_firewood_drying_rack",       8,  false, true,  new Vector3(1.10f, 0.90f, 0.48f), MaterialIdCatalog.WoodPlank,     "Odun Kurutma Rafı"),
            new("fixture_hearth_pot_and_drying_pole", 9,  false, true,  new Vector3(0.90f, 1.20f, 0.50f), MaterialIdCatalog.Steel,         "Ocak Kazanı"),
            new("fixture_rain_water_barrel",          10, false, true,  new Vector3(0.72f, 0.92f, 0.72f), MaterialIdCatalog.OakWood,       "Yağmur Fıçısı"),
            new("fixture_pantry_shelf_and_jars",      11, false, true,  new Vector3(1.30f, 1.44f, 0.48f), MaterialIdCatalog.WoodPlank,     "Kiler Rafı"),
            new("fixture_weapon_rack",                6,  true,  false, new Vector3(1.20f, 0.90f, 0.24f), MaterialIdCatalog.WoodPlank,     "Duvar Alet Askısı"),
            new("fixture_woven_rug_and_hide_mat",     12, false, false, new Vector3(1.90f, 0.06f, 1.30f), MaterialIdCatalog.TacticalCloth, "Zemin Halısı"),
            new("fixture_root_cellar_trapdoor",       13, false, false, new Vector3(1.10f, 0.10f, 1.10f), MaterialIdCatalog.WoodPlank,     "Kiler Kapağı"),
            new("fixture_oil_tallow_lamp",            14, false, false, new Vector3(0.28f, 0.36f, 0.28f), MaterialIdCatalog.Bronze,        "Yağ Kandili"),
            new("fixture_stair_railing_segment",      15, false, true,  new Vector3(0.20f, 1.00f, 1.70f), MaterialIdCatalog.WoodPlank,     "Merdiven Korkuluğu"),
            new("fixture_mechanical_sawmill",         16, false, true,  new Vector3(2.30f, 1.12f, 0.96f), MaterialIdCatalog.OakWood,       "Mekanik Hızar"),
            new("station_carpentry_assembly_bench",   17, false, true,  new Vector3(2.20f, 0.92f, 1.10f), MaterialIdCatalog.BeechWood,     "Marangozluk Montaj Tezgâhı"),
            new("station_blacksmith_welding_bench",   18, false, true,  new Vector3(2.40f, 0.94f, 1.20f), MaterialIdCatalog.Steel,         "Demirci / Kaynak Tezgâhı")
        };

        private const int MaxSmokePuffs = 28;
        public const int MaxRegisteredFixtures = 140;
        public const int MaxActiveFixtureGameObjects = 140;
        public const int MaxActivePointLights = 10;
        private const int MaxPooledFixtureGosTotal = 160;
        private const int MaxFireplacesPerAirflowStep = 4;
        private const float FireplaceAirflowMaxRadiusM = 32f;

        private struct PooledFixtureGoSlot
        {
            public GameObject RootGo;
            public Transform? PivotTr;
            public GameObject? FlameGo;
            public GameObject? WorkLogGo;
            public Light? PointLight;
            public MeshFilter? VisualMf;
            public MeshRenderer? VisualMr;
            public MeshFilter? FrameMf;
            public MeshRenderer? FrameMr;
        }

        private readonly List<InteriorFixture> _fixtures = new(32);
        private readonly Dictionary<InteriorFixtureKind, Mesh> _sharedFixtureMeshes = new(24);
        private readonly Dictionary<ulong, Mesh> _sharedFixtureVariantMeshes = new(32);
        private readonly Dictionary<uint, Mesh> _sharedWinFrameMeshes = new(8);
        private readonly Dictionary<InteriorFixtureKind, Stack<PooledFixtureGoSlot>> _fixtureGoPool = new(24);
        private int _pooledFixtureGoCount;
        private Mesh? _cachedSawhorseWorkLogMesh;
        private Mesh? _cachedTrapFrameMesh;
        private readonly int[] _topFixtureIndices = new int[MaxActiveFixtureGameObjects];
        private readonly float[] _topFixtureDistSq = new float[MaxActiveFixtureGameObjects];
        private readonly int[] _topLightIndices = new int[MaxActivePointLights];
        private readonly float[] _topLightDistSq = new float[MaxActivePointLights];
        private readonly List<FacetedVoxelTriangle> _meshScratch = new(256);
        private readonly List<FacetedVoxelTriangle> _auxMeshScratch = new(64);
        private readonly SmokePuffSlot[] _smokePool = new SmokePuffSlot[MaxSmokePuffs];
        private readonly System.Numerics.Vector2[] _sawhorsePackCentersScratch = new System.Numerics.Vector2[64];
        private readonly OrientedBox3D[] _doorSweepObstaclesScratch = new OrientedBox3D[64];
        private DoorSweepAngleObstaclePredicate? _hingeSafeDoorSweepPredicate;
        private float _activeSweepDoorStartAngleRad;
        private readonly AssemblyPartSlot[] _benchRecoveryScratch = new AssemblyPartSlot[CompositeAssemblyBenchCore.MaxPartsPerBench];
        private OrientedBox3D[] _cachedFixtureObbs = new OrientedBox3D[64];
        private byte[] _cachedFixtureMatIds = new byte[64];
        private int _cachedFixtureObbCount;
        private bool _fixtureObbCacheDirty = true;
        private Mesh? _cachedLightSmokeMesh;
        private Mesh? _cachedDarkSmokeMesh;
        private Mesh? _cachedFlameMesh;
        private int _smokeCursor;
        private int _fireplaceAirflowCursor;
        private uint _nextId = 1;
        private CabinInteriorThermalState _lastThermalState;
        private int _chinkedWallsCount;
        private Stratocraft.Character.Systems.BedSpawnPointService? _lastBedSpawnService;
        private int _lastFixtureSupportStructGen = -1;
        private int _fixtureSupportSweepCursor;
        private int _fixtureSupportSweepRemaining;
        private bool _anyFixtureFalling;
        private float _nextLightCullTime;
        private float _nextAirflowStepTime;
        private float _airflowAccumDt;
        private float _lastThermalEvalTime = -10f;
        private Vector3 _lastThermalEvalPos;
        private int _lastThermalEvalStructGen = -1;
        private bool _lastThermalBlocksWind;
        public bool LastThermalBlocksWind => _lastThermalBlocksWind;

        public IWorldSupportSurfaceQuery? SurfaceQueryRef { get; set; }
        public SiteStationAndPileRegistry? SitePileRegistryRef { get; set; }
        public DoorSweepAngleObstaclePredicate? ExtraDoorSweepObstaclePredicate { get; set; }
        public int FixtureDirtyGeneration { get; private set; }

        private void MarkFixturesDirty()
        {
            _fixtureObbCacheDirty = true;
            _lastFixtureSupportStructGen = -1;
            _lastThermalEvalStructGen = -1;
            FixtureDirtyGeneration++;
        }

        private static FixtureCardDescriptor GetDescriptor(InteriorFixtureKind kind)
        {
            int idx = (int)kind;
            return (uint)idx < (uint)s_FixtureDescriptors.Length
                ? s_FixtureDescriptors[idx]
                : s_FixtureDescriptors[0];
        }

        private static bool TryResolveFixtureProductRecord(InteriorFixtureKind kind, out CompiledProductRecord record)
        {
            FixtureCardDescriptor desc = GetDescriptor(kind);
            if (kind != InteriorFixtureKind.StoneFireplaceWithChimney &&
                ModRegistry.Shared.TryGetByContentId(desc.ContentId, out record))
            {
                return true;
            }
            record = new CompiledProductRecord
            {
                RuntimeId = 0,
                ContentHash32 = desc.ContentId.ContentHash32,
                Kind = ModContentKind.StructureElement,
                Capabilities = ProductCapabilityFlags.Solid | ProductCapabilityFlags.PlaceableInWorld | ProductCapabilityFlags.AllowsFastening,
                DefaultMaterialId = desc.FallbackMaterialId,
                MassKg = kind == InteriorFixtureKind.StoneFireplaceWithChimney ? 360f : 24f,
                GravityScale = 1.0f,
                BuoyancyRatio = kind == InteriorFixtureKind.StoneFireplaceWithChimney ? 0.1f : 0.9f,
                StaticFrictionMu = 0.72f,
                DynamicFrictionMu = 0.56f,
                Restitution = 0.05f,
                BoundsMeters = new SysVec3(desc.FallbackSize.x, desc.FallbackSize.y, desc.FallbackSize.z)
            };
            return false;
        }

        public bool HasIntactWoodBed(uint fixtureId)
        {
            for (int i = 0; i < _fixtures.Count; i++)
            {
                if (_fixtures[i].Id == fixtureId && _fixtures[i].Kind == InteriorFixtureKind.WoodBed)
                {
                    return true;
                }
            }
            return false;
        }

        public bool IsAimingWaterReceiver(UnityEngine.Camera? cam, Vector3 playerPos, float maxDist = 3.3f)
        {
            if (cam == null) return false;
            Ray ray = SingleCrosshairRaycaster.CreateCentralCrosshairRay(cam);
            int idx = FindTargetedOrNearestFixture(playerPos, ray.origin, ray.direction, maxDist);
            if (idx < 0) return false;
            var k = _fixtures[idx].Kind;
            return k == InteriorFixtureKind.MortarMixingTrough || k == InteriorFixtureKind.RainWaterBarrel;
        }

        public void SubmitInteriorFixtureObbCandidates(SingleCrosshairRaycaster raycaster, float maxDist = 3.7f)
        {
            if (raycaster == null) return;

            for (int i = 0; i < _fixtures.Count; i++)
            {
                InteriorFixture fx = _fixtures[i];
                if (!TryBuildFixturePrimaryObb(fx, includeOpenDoors: true, out OrientedBox3D obb, out _))
                {
                    continue;
                }

                if (((fx.Kind == InteriorFixtureKind.HingedDoor && !fx.HasCompositeDoorRecord) || fx.Kind == InteriorFixtureKind.WindowShutter) && fx.IsOpenOrLit)
                {
                    float openYaw = fx.BaseYawDeg - 90f;
                    Quaternion openRot = Quaternion.Euler(0f, openYaw, 0f);
                    float panelW = fx.DoorWidthM > 0.5f ? fx.DoorWidthM : (fx.Kind == InteriorFixtureKind.WindowShutter ? 1.70f : 1.90f);
                    float panelH = fx.PanelHeightM > 0.4f ? fx.PanelHeightM : (fx.Kind == InteriorFixtureKind.WindowShutter ? 1.00f : 2.15f);
                    Vector3 c = fx.Position + openRot * new Vector3(panelW * 0.5f, panelH * 0.5f, 0f);
                    Vector3 ax = openRot * Vector3.right;
                    Vector3 ay = openRot * Vector3.up;
                    Vector3 az = openRot * Vector3.forward;
                    obb = new OrientedBox3D(
                        new SysVec3(c.x, c.y, c.z),
                        new SysVec3(ax.x, ax.y, ax.z),
                        new SysVec3(ay.x, ay.y, ay.z),
                        new SysVec3(az.x, az.y, az.z),
                        new SysVec3(panelW * 0.5f, panelH * 0.5f, 0.08f));
                }

                float pad = (fx.Kind == InteriorFixtureKind.HingedDoor || fx.Kind == InteriorFixtureKind.WindowShutter) ? 0.04f : 0.02f;
                Vector3 center = new Vector3(obb.Center.X, obb.Center.Y, obb.Center.Z);
                Vector3 axY = new Vector3(obb.AxisY.X, obb.AxisY.Y, obb.AxisY.Z);
                Vector3 axZ = new Vector3(obb.AxisZ.X, obb.AxisZ.Y, obb.AxisZ.Z);
                Quaternion rot = (axZ.sqrMagnitude > 1e-6f && axY.sqrMagnitude > 1e-6f)
                    ? Quaternion.LookRotation(axZ, axY)
                    : Quaternion.identity;
                Vector3 halfExtents = new Vector3(
                    obb.HalfExtents.X + pad,
                    obb.HalfExtents.Y + pad,
                    obb.HalfExtents.Z + pad);

                raycaster.SubmitObbCandidate(new CrosshairObbCandidate(
                    CrosshairTargetKind.InteriorFixtureOrDoor,
                    (int)fx.Id,
                    i,
                    center,
                    rot,
                    halfExtents,
                    maxDist));
            }
        }

        private static bool TryRaycastFixtureObb(
            InteriorFixture fx,
            Vector3 rayOrigin,
            Vector3 rayDir,
            float maxDist,
            out float hitDist,
            out Vector3 obbCenterWorld)
        {
            hitDist = float.MaxValue;
            obbCenterWorld = fx.Position + Vector3.up * 0.55f;

            if (!TryBuildFixturePrimaryObb(fx, includeOpenDoors: true, out OrientedBox3D obb, out _))
            {
                return false;
            }

            if (((fx.Kind == InteriorFixtureKind.HingedDoor && !fx.HasCompositeDoorRecord) || fx.Kind == InteriorFixtureKind.WindowShutter) && fx.IsOpenOrLit)
            {
                float openYaw = fx.BaseYawDeg - 90f;
                Quaternion openRot = Quaternion.Euler(0f, openYaw, 0f);
                float panelW = fx.DoorWidthM > 0.5f ? fx.DoorWidthM : (fx.Kind == InteriorFixtureKind.WindowShutter ? 1.70f : 1.90f);
                float panelH = fx.PanelHeightM > 0.4f ? fx.PanelHeightM : (fx.Kind == InteriorFixtureKind.WindowShutter ? 1.00f : 2.15f);
                Vector3 c = fx.Position + openRot * new Vector3(panelW * 0.5f, panelH * 0.5f, 0f);
                Vector3 ax = openRot * Vector3.right;
                Vector3 ay = openRot * Vector3.up;
                Vector3 az = openRot * Vector3.forward;
                obb = new OrientedBox3D(
                    new SysVec3(c.x, c.y, c.z),
                    new SysVec3(ax.x, ax.y, ax.z),
                    new SysVec3(ay.x, ay.y, ay.z),
                    new SysVec3(az.x, az.y, az.z),
                    new SysVec3(panelW * 0.5f, panelH * 0.5f, 0.08f));
            }

            obbCenterWorld = new Vector3(obb.Center.X, obb.Center.Y, obb.Center.Z);
            Vector3 dOrigin = rayOrigin - obbCenterWorld;
            Vector3 axX = new Vector3(obb.AxisX.X, obb.AxisX.Y, obb.AxisX.Z);
            Vector3 axY = new Vector3(obb.AxisY.X, obb.AxisY.Y, obb.AxisY.Z);
            Vector3 axZ = new Vector3(obb.AxisZ.X, obb.AxisZ.Y, obb.AxisZ.Z);
            float pad = (fx.Kind == InteriorFixtureKind.HingedDoor || fx.Kind == InteriorFixtureKind.WindowShutter) ? 0.06f : 0.03f;
            float hx = obb.HalfExtents.X + pad;
            float hy = obb.HalfExtents.Y + pad;
            float hz = obb.HalfExtents.Z + pad;

            float ox = Vector3.Dot(dOrigin, axX);
            float oy = Vector3.Dot(dOrigin, axY);
            float oz = Vector3.Dot(dOrigin, axZ);
            float dx = Vector3.Dot(rayDir, axX);
            float dy = Vector3.Dot(rayDir, axY);
            float dz = Vector3.Dot(rayDir, axZ);

            float tMin = 0f;
            float tMax = maxDist;

            static bool ClipSlab(float o, float d, float h, ref float t0, ref float t1)
            {
                if (Mathf.Abs(d) < 1e-6f)
                {
                    return o >= -h && o <= h;
                }
                float inv = 1f / d;
                float s0 = (-h - o) * inv;
                float s1 = (h - o) * inv;
                if (s0 > s1) { float tmp = s0; s0 = s1; s1 = tmp; }
                if (s0 > t0) t0 = s0;
                if (s1 < t1) t1 = s1;
                return t0 <= t1;
            }

            if (!ClipSlab(ox, dx, hx, ref tMin, ref tMax)) return false;
            if (!ClipSlab(oy, dy, hy, ref tMin, ref tMax)) return false;
            if (!ClipSlab(oz, dz, hz, ref tMin, ref tMax)) return false;

            hitDist = tMin > 0.02f ? tMin : tMax;
            return hitDist > 0.02f && hitDist <= maxDist;
        }

        public bool HasAimedFixture(Vector3 playerPos, Vector3 camPos, Vector3 camFwd, float maxDist = 3.35f) =>
            FindTargetedOrNearestFixture(playerPos, camPos, camFwd, maxDist) >= 0;

        private int FindTargetedOrNearestFixture(Vector3 playerPos, Vector3 camPos, Vector3 camFwd, float maxDist = 3.2f)
        {
            // DEC-01: Yalnizca kesin 3B isin-OBB slab kesismesi! Sifir koni (dot >= 0.88) ve sifir FindNearest fallback!
            if (camFwd.sqrMagnitude < 0.001f || _fixtures.Count == 0)
            {
                return -1;
            }

            Vector3 fwd = camFwd.normalized;
            float reach = SingleCrosshairRaycaster.ClampToCurrentOcclusion(maxDist + 0.45f);

            int rayChosen = -1;
            float bestRayDist = reach;
            for (int i = 0; i < _fixtures.Count; i++)
            {
                if (TryRaycastFixtureObb(_fixtures[i], camPos, fwd, bestRayDist, out float hitDist, out _))
                {
                    if (hitDist < bestRayDist)
                    {
                        bestRayDist = hitDist;
                        rayChosen = i;
                    }
                }
            }
            return rayChosen;
        }

        private static string GetMortarTroughModeName(int modeIdx) => modeIdx switch
        {
            1 => "Taze Portland Betonu",
            2 => "Horasan Harcı",
            3 => "Kireç Harcı",
            4 => "Samanlı Kil Sıvası",
            5 => "Kireç Söndürme",
            _ => "Otomatik (Elde/Stok)"
        };

        private static bool TryConsumeCombined(
            Stage1VisualHotbarAndInventoryUi ui,
            InventoryItemKind kindA,
            InventoryItemKind kindB,
            int totalRequired,
            Stage1MatterCrystalAndMiningController miningCtrl)
        {
            int haveA = ui.CountItemInInventory(kindA, 0, ignoreSubId: true);
            int haveB = ui.CountItemInInventory(kindB, 0, ignoreSubId: true);
            if (haveA + haveB < totalRequired) return false;

            int takeA = Mathf.Min(haveA, totalRequired);
            if (takeA > 0 && !ui.TryConsumeItemFromInventory(kindA, 0, takeA, miningCtrl, ignoreSubId: true))
                return false;
            int takeB = totalRequired - takeA;
            if (takeB > 0 && !ui.TryConsumeItemFromInventory(kindB, 0, takeB, miningCtrl, ignoreSubId: true))
                return false;
            return true;
        }

        public int FixtureCount => _fixtures.Count;
        public CabinInteriorThermalState LastThermalState => _lastThermalState;
        public int ActiveSmokePuffCount
        {
            get
            {
                int c = 0;
                for (int i = 0; i < _smokePool.Length; i++) if (_smokePool[i].Active) c++;
                return c;
            }
        }

        public bool TryGetFirstFireplace(out InteriorFixture? fireplace)
        {
            for (int i = 0; i < _fixtures.Count; i++)
            {
                if (_fixtures[i].Kind == InteriorFixtureKind.StoneFireplaceWithChimney)
                {
                    fireplace = _fixtures[i];
                    return true;
                }
            }
            fireplace = null;
            return false;
        }

        public bool HasNearbySawhorse(Vector3 playerPos, float maxDist = 4.2f)
        {
            return FindNearestSawhorse(playerPos, maxDist) >= 0;
        }

        public bool HasFixtureNearWorld(Vector3 worldPos, InteriorFixtureKind kind, float maxDist = 1.65f)
        {
            float maxSq = maxDist * maxDist;
            for (int i = 0; i < _fixtures.Count; i++)
            {
                var fx = _fixtures[i];
                if (fx.Kind != kind || fx.RootGo == null) continue;
                Vector3 d = fx.Position - worldPos;
                if (d.x * d.x + d.y * d.y * 0.35f + d.z * d.z <= maxSq) return true;
            }
            return false;
        }

        private InteriorFixture? FindFixtureNearExact(
            InteriorFixtureKind kind,
            Vector3 worldPos,
            float radiusM = 0.55f,
            float maxVerticalDistM = 1.0f)
        {
            float maxHorizSq = radiusM * radiusM;
            for (int i = 0; i < _fixtures.Count; i++)
            {
                InteriorFixture fx = _fixtures[i];
                if (fx.Kind != kind || fx.RootGo == null) continue;
                if (fx.IsDetachedFalling) continue;
                if (fx.Kind == InteriorFixtureKind.HingedDoor && fx.HasCompositeDoorRecord && fx.DoorRecord.IsBrokenFree) continue;
                float dx = fx.Position.x - worldPos.x;
                float dz = fx.Position.z - worldPos.z;
                if (dx * dx + dz * dz > maxHorizSq) continue;
                if (Mathf.Abs(fx.Position.y - worldPos.y) > maxVerticalDistM) continue;
                return fx;
            }
            return null;
        }

        public bool HasFixtureNearExact(InteriorFixtureKind kind, Vector3 worldPos, float radiusM = 0.55f)
        {
            return FindFixtureNearExact(kind, worldPos, radiusM, maxVerticalDistM: 1.0f) != null;
        }

        public int GetSawhorseSelectedRecipeNear(Vector3 playerPos, float maxDist = 4.2f)
        {
            int idx = FindNearestSawhorse(playerPos, maxDist);
            return idx >= 0 ? (int)_fixtures[idx].SelectedSectionPreset : 0;
        }

        public bool SetSawhorseRecipeNear(Vector3 playerPos, int recipeIdx, out string feedback, float maxDist = 4.2f)
        {
            int idx = FindNearestSawhorse(playerPos, maxDist);
            if (idx < 0)
            {
                feedback = "🪚 Yakında kurulmuş bir Bıçkı Sehpası yok!";
                return false;
            }
            int safe = ((recipeIdx % TimberCrossSectionPlanner.PresetCount) + TimberCrossSectionPlanner.PresetCount) % TimberCrossSectionPlanner.PresetCount;
            InteriorFixture fx = _fixtures[idx];
            if (fx.SawCutProgress01 > 0.01f)
            {
                feedback = $"⚠️ Kesim devam ederken (%{fx.SawCutProgress01 * 100f:0}) kesit değiştirilemez! Önce kesimi tamamlayın veya [Shift+R] ile kütüğü indirin.";
                return false;
            }
            fx.SelectedSectionPreset = (TimberSectionPreset)safe;
            fx.UseFreeSectionDimensions = false;
            fx.SelectedRecipeIdx = safe;
            TimberBoardSpec spec = ResolveSawhorseBoardSpec(fx);
            feedback = $"🪚 Bıçkı Sehpası Kesit Şablonu [{safe + 1}/6]: {spec.WidthM * 100f:0.#}×{spec.ThicknessM * 100f:0.#} cm ({fx.SelectedSectionPreset}) | [E] Biç";
            return true;
        }

        public bool TrySetSawhorseFreeDimensionsNear(
            Vector3 playerPos,
            float widthM,
            float thicknessM,
            float cutLengthM,
            out string feedback,
            float maxDist = 4.2f)
        {
            int idx = FindNearestSawhorse(playerPos, maxDist);
            if (idx < 0)
            {
                feedback = "🪚 Yakında Bıçkı Sehpası yok.";
                return false;
            }
            InteriorFixture fx = _fixtures[idx];
            if (fx.SawCutProgress01 > 0.01f)
            {
                feedback = "⚠️ Yarım kesim varken kesit değiştirilemez!";
                return false;
            }
            float sourceLen = fx.HasMountedPhysicalLog && fx.MountedLogLengthM >= TimberCrossSectionPlanner.MinBoardLengthM
                ? fx.MountedLogLengthM
                : 4.0f;
            float targetLen = cutLengthM > 0.01f ? cutLengthM : sourceLen;
            if (!TimberCrossSectionPlanner.TryCreateFreeSpec(
                    fx.MountedLogSpecies,
                    widthM,
                    thicknessM,
                    targetLen,
                    sourceLen,
                    fx.MountedLogMoisture01,
                    fx.SelectedMillingTier,
                    out TimberBoardSpec freeSpec,
                    out string reject))
            {
                feedback = $"⛔ {reject}";
                return false;
            }
            fx.UseFreeSectionDimensions = true;
            fx.CustomBoardWidthM = freeSpec.WidthM;
            fx.CustomBoardThicknessM = freeSpec.ThicknessM;
            fx.CustomCutLengthM = freeSpec.LengthM;
            feedback = $"🪚 Serbest Kesit Ayarlandı: {freeSpec.WidthM * 100f:0.#}×{freeSpec.ThicknessM * 100f:0.#} cm × {freeSpec.LengthM:F2}m";
            return true;
        }

        /// <summary>
        /// Faz U3: Bıçkı Sehpasındaki kütüğün uç kesiti için canlı 2B yeşil/kırmızı kerf paketleme önizleme verisini 0-GC döndürür.
        /// </summary>
        public bool TryGetSawhorseCrossSectionPreview(
            Vector3 playerPos,
            Span<System.Numerics.Vector2> outBoardCenters2D,
            out TimberMillingPlanResult plan,
            out TimberBoardSpec spec,
            out string summaryText,
            float maxDist = 4.2f)
        {
            plan = default;
            spec = default;
            summaryText = string.Empty;
            int idx = FindNearestSawhorse(playerPos, maxDist);
            if (idx < 0 || !_fixtures[idx].HasMountedPhysicalLog)
                return false;

            InteriorFixture fx = _fixtures[idx];
            spec = ResolveSawhorseBoardSpec(fx);
            float dMin = TimberCrossSectionPlanner.ResolveEffectiveMinDiameter(fx.MountedLogBaseDiameterM, fx.MountedLogTopDiameterM);
            plan = TimberCrossSectionPlanner.PlanMilling(in spec, dMin, fx.MountedLogLengthM, outBoardCenters2D, emitLog: false);
            float kerfMm = TimberCrossSectionPlanner.GetKerfMeters(spec.MillingTier) * 1000f;
            summaryText = plan.IsGeometricallyValid
                ? $"🟢 2B Kesim Şeması: Ømin={dMin * 100f:0.#}cm × {fx.MountedLogLengthM:F2}m | {spec.WidthM * 100f:0.#}×{spec.ThicknessM * 100f:0.#}cm (Kerf {kerfMm:0}mm) → {plan.TotalBoards}× Tahta + {plan.ReusableFlitchCount}× Kapak + {plan.OffcutFirewoodCount}× Yonga | İlerleme %{fx.SawCutProgress01 * 100f:0}"
                : $"🔴 SIĞMIYOR! Ømin={dMin * 100f:0.#}cm (İç Ø{plan.InnerBarkFreeDiameterM * 100f:0.#}cm) içine {spec.WidthM * 100f:0.#}×{spec.ThicknessM * 100f:0.#}cm kesit sığmaz! [Shift+E] daha küçük şablon seç.";
            return true;
        }

        private static TimberBoardSpec ResolveSawhorseBoardSpec(InteriorFixture fx)
        {
            float sourceLen = fx.HasMountedPhysicalLog && fx.MountedLogLengthM >= TimberCrossSectionPlanner.MinBoardLengthM
                ? fx.MountedLogLengthM
                : 3.0f;
            float cutLen = fx.CustomCutLengthM >= TimberCrossSectionPlanner.MinBoardLengthM && fx.CustomCutLengthM <= sourceLen + 1e-4f
                ? fx.CustomCutLengthM
                : sourceLen;
            if (fx.UseFreeSectionDimensions)
            {
                return new TimberBoardSpec(
                    fx.MountedLogSpecies,
                    Mathf.Clamp(fx.CustomBoardWidthM, TimberCrossSectionPlanner.MinBoardWidthM, TimberCrossSectionPlanner.MaxBoardWidthM),
                    Mathf.Clamp(fx.CustomBoardThicknessM, TimberCrossSectionPlanner.MinBoardThicknessM, TimberCrossSectionPlanner.MaxBoardThicknessM),
                    cutLen,
                    fx.MountedLogMoisture01,
                    (byte)fx.SelectedMillingTier);
            }
            return TimberCrossSectionPlanner.CreatePresetSpec(
                fx.SelectedSectionPreset,
                fx.MountedLogSpecies,
                cutLen,
                fx.MountedLogMoisture01,
                fx.SelectedMillingTier);
        }

        private int FindNearestSawhorse(Vector3 playerPos, float maxDist)
        {
            int bestIdx = -1;
            float bestDistSq = maxDist * maxDist;
            for (int i = 0; i < _fixtures.Count; i++)
            {
                if (_fixtures[i].Kind != InteriorFixtureKind.SawhorseBench) continue;
                float dSq = (_fixtures[i].Position - playerPos).sqrMagnitude;
                if (dSq < bestDistSq) { bestDistSq = dSq; bestIdx = i; }
            }
            return bestIdx;
        }

        /// <summary>
        /// Tum ic mekan esyalari (kapi, pencere, somine/baca kolonu, bicki sehpasi, yatak, sandik, masa/bank) icin katı 3B oyuncu carpismasi cozer (0 B GC).
        /// Acilmis kapi/pencere kanadi gecidi serbest birakir; alcak mobilyalarin ustune cikilabilir.
        /// </summary>
        public void ResolvePlayerDoorCollision(ref Vector3 playerPos, float playerRadius, float playerHeight)
        {
            static void PushOutSolidBox(
                ref Vector3 wPos, Vector3 boxOrigin, Quaternion rot, Quaternion invRot,
                Vector3 localCenter, Vector3 halfExt, float pRadius, float pHeight, bool allowStepTop)
            {
                float minY = boxOrigin.y + localCenter.y - halfExt.y;
                float maxY = boxOrigin.y + localCenter.y + halfExt.y;
                if (wPos.y + pHeight <= minY + 0.05f || wPos.y >= maxY) return;

                Vector3 local = invRot * (wPos - boxOrigin);
                float dx = local.x - localCenter.x;
                float dz = local.z - localCenter.z;
                float limX = halfExt.x + pRadius;
                float limZ = halfExt.z + pRadius;
                if (Mathf.Abs(dx) >= limX || Mathf.Abs(dz) >= limZ) return;

                if (allowStepTop && wPos.y >= maxY - 0.36f)
                {
                    wPos.y = maxY;
                    return;
                }

                float penX = limX - Mathf.Abs(dx);
                float penZ = limZ - Mathf.Abs(dz);
                if (penX < penZ)
                    local.x = localCenter.x + (dx >= 0f ? limX : -limX);
                else
                    local.z = localCenter.z + (dz >= 0f ? limZ : -limZ);

                Vector3 pushed = boxOrigin + rot * local;
                wPos.x = pushed.x;
                wPos.z = pushed.z;
            }

            for (int i = 0; i < _fixtures.Count; i++)
            {
                InteriorFixture fx = _fixtures[i];
                Quaternion rot = Quaternion.Euler(0f, fx.BaseYawDeg, 0f);
                Quaternion invRot = Quaternion.Inverse(rot);

                if (fx.Kind == InteriorFixtureKind.HingedDoor || fx.Kind == InteriorFixtureKind.WindowShutter)
                {
                    if (fx.Kind == InteriorFixtureKind.HingedDoor && fx.HasCompositeDoorRecord)
                    {
                        if (fx.DoorRecord.IsBrokenFree) continue;
                        float doorAngleDeg = fx.DoorRecord.CurrentAngleRad * Mathf.Rad2Deg;
                        Quaternion doorRot = Quaternion.Euler(0f, fx.BaseYawDeg + doorAngleDeg, 0f);
                        Quaternion invDoorRot = Quaternion.Inverse(doorRot);
                        float dW = fx.DoorRecord.LeafWidthM;
                        float dH = fx.DoorRecord.LeafHeightM;
                        PushOutSolidBox(
                            ref playerPos, fx.Position, doorRot, invDoorRot,
                            new Vector3(dW * 0.5f, dH * 0.5f, 0f),
                            new Vector3(dW * 0.5f, dH * 0.5f, 0.08f),
                            playerRadius, playerHeight, allowStepTop: false);
                        continue;
                    }
                    if (fx.IsOpenOrLit) continue;
                    float panelW = fx.DoorWidthM > 0.5f ? fx.DoorWidthM : 1.90f;
                    float panelH = fx.Kind == InteriorFixtureKind.WindowShutter ? 1.00f : Mathf.Max(2.24f, fx.PanelHeightM);
                    PushOutSolidBox(
                        ref playerPos, fx.Position, rot, invRot,
                        new Vector3(panelW * 0.5f, panelH * 0.5f, 0f),
                        new Vector3(panelW * 0.5f, panelH * 0.5f, 0.08f),
                        playerRadius, playerHeight, allowStepTop: false);
                }
                else if (fx.Kind == InteriorFixtureKind.StoneFireplaceWithChimney)
                {
                    // Alt tas ocak govdesi
                    PushOutSolidBox(
                        ref playerPos, fx.Position, rot, invRot,
                        new Vector3(0f, 0.94f, -0.06f),
                        new Vector3(0.92f, 0.96f, 0.62f),
                        playerRadius, playerHeight, allowStepTop: false);
                    // 1. ve 2. kattan gecen tum dikey taş baca borusu
                    if (fx.HasChimney)
                    {
                        float shaftH = Mathf.Max(2.0f, fx.ChimneyTopLocalY - 1.40f);
                        PushOutSolidBox(
                            ref playerPos, fx.Position, rot, invRot,
                            new Vector3(0f, 1.40f + shaftH * 0.5f, 0f),
                            new Vector3(0.44f, shaftH * 0.5f, 0.44f),
                            playerRadius, playerHeight, allowStepTop: false);
                    }
                }
                else if (fx.Kind == InteriorFixtureKind.SawhorseBench ||
                         fx.Kind == InteriorFixtureKind.WoodBed ||
                         fx.Kind == InteriorFixtureKind.StorageChest ||
                         fx.Kind == InteriorFixtureKind.TableAndBench ||
                         fx.Kind == InteriorFixtureKind.MortarMixingTrough ||
                         fx.Kind == InteriorFixtureKind.FirewoodDryingRack ||
                         fx.Kind == InteriorFixtureKind.HearthPotAndDryingPole ||
                         fx.Kind == InteriorFixtureKind.RainWaterBarrel ||
                         fx.Kind == InteriorFixtureKind.PantryShelfAndJars ||
                         fx.Kind == InteriorFixtureKind.StairRailingSegment ||
                         fx.Kind == InteriorFixtureKind.MechanicalSawmill ||
                         fx.Kind == InteriorFixtureKind.CarpentryAssemblyBench ||
                         fx.Kind == InteriorFixtureKind.BlacksmithWeldingBench)
                {
                    GetFixtureFootprint(fx.Kind, out Vector3 ext, out float heightM);
                    PushOutSolidBox(
                        ref playerPos, fx.Position, rot, invRot,
                        new Vector3(0f, heightM * 0.5f, 0f),
                        new Vector3(ext.x, heightM * 0.5f, ext.z),
                        playerRadius, playerHeight, allowStepTop: fx.Kind != InteriorFixtureKind.StairRailingSegment);
                }
            }
        }

        /// <summary>
        /// Verilen yatay doseme plakasinin ustunde kurulu bir mobilya/somine olup olmadigini denetler (tasima kilidi icin).
        /// </summary>
        public bool HasFixtureRestingOnBox(Vector3 slabCenter, Vector3 slabHalfExtents, Quaternion slabRot)
        {
            Quaternion inv = Quaternion.Inverse(slabRot);
            float topY = slabCenter.y + slabHalfExtents.y;
            for (int i = 0; i < _fixtures.Count; i++)
            {
                InteriorFixture fx = _fixtures[i];
                if (fx.Kind == InteriorFixtureKind.WallTorchSconce ||
                    fx.Kind == InteriorFixtureKind.HingedDoor ||
                    fx.Kind == InteriorFixtureKind.WindowShutter)
                {
                    continue;
                }
                if (Mathf.Abs(fx.Position.y - topY) > 0.35f) continue;
                Vector3 local = inv * (fx.Position - slabCenter);
                if (Mathf.Abs(local.x) <= slabHalfExtents.x + 0.25f &&
                    Mathf.Abs(local.z) <= slabHalfExtents.z + 0.25f)
                {
                    return true;
                }
            }
            return false;
        }

        public void DisposeAll()
        {
            for (int i = 0; i < _fixtures.Count; i++)
            {
                ReleaseFixtureGameObject(_fixtures[i], allowPool: false);
            }
            _fixtures.Clear();
            DrainFixtureGoPool();
            DisposeSmokePool();
            _chinkedWallsCount = 0;
            MarkFixturesDirty();
        }

        private void DrainFixtureGoPool()
        {
            foreach (var kvp in _fixtureGoPool)
            {
                Stack<PooledFixtureGoSlot> stack = kvp.Value;
                while (stack.Count > 0)
                {
                    PooledFixtureGoSlot slot = stack.Pop();
                    if (slot.RootGo != null) UnityEngine.Object.Destroy(slot.RootGo);
                }
            }
            _pooledFixtureGoCount = 0;
        }

        private void ReleaseFixtureGameObject(InteriorFixture fx, bool allowPool = true)
        {
            if (fx.RackItemVisuals != null)
            {
                for (int r = 0; r < fx.RackItemVisuals.Length; r++)
                {
                    if (fx.RackItemVisuals[r] != null)
                    {
                        UnityEngine.Object.Destroy(fx.RackItemVisuals[r]);
                        fx.RackItemVisuals[r] = null;
                    }
                }
            }

            if (fx.CustomCompositeDoorMesh != null)
            {
                UnityEngine.Object.Destroy(fx.CustomCompositeDoorMesh);
                fx.CustomCompositeDoorMesh = null;
            }
            if (fx.FlameGo != null) fx.FlameGo.SetActive(false);
            if (fx.WorkLogGo != null) fx.WorkLogGo.SetActive(false);
            if (fx.PointLight != null) fx.PointLight.enabled = false;
            fx.PointLightBudgetAllowed = false;

            GameObject? root = fx.RootGo;
            if (root != null)
            {
                if (allowPool && _pooledFixtureGoCount < MaxPooledFixtureGosTotal)
                {
                    MeshFilter? visualMf = null;
                    MeshRenderer? visualMr = null;
                    MeshFilter? frameMf = null;
                    MeshRenderer? frameMr = null;
                    if (fx.PivotTr != null)
                    {
                        visualMf = fx.PivotTr.GetComponent<MeshFilter>();
                        visualMr = fx.PivotTr.GetComponent<MeshRenderer>();
                        if (visualMf != null && fx.Kind == InteriorFixtureKind.HingedDoor && fx.DoorCompositeParts != null)
                        {
                            visualMf.sharedMesh = null;
                        }
                        frameMf = root.GetComponent<MeshFilter>();
                        frameMr = root.GetComponent<MeshRenderer>();
                    }
                    else
                    {
                        visualMf = root.GetComponent<MeshFilter>();
                        visualMr = root.GetComponent<MeshRenderer>();
                    }

                    root.SetActive(false);
                    if (!_fixtureGoPool.TryGetValue(fx.Kind, out Stack<PooledFixtureGoSlot>? stack))
                    {
                        stack = new Stack<PooledFixtureGoSlot>(8);
                        _fixtureGoPool[fx.Kind] = stack;
                    }
                    stack.Push(new PooledFixtureGoSlot
                    {
                        RootGo = root,
                        PivotTr = fx.PivotTr,
                        FlameGo = fx.FlameGo,
                        WorkLogGo = fx.WorkLogGo,
                        PointLight = fx.PointLight,
                        VisualMf = visualMf,
                        VisualMr = visualMr,
                        FrameMf = frameMf,
                        FrameMr = frameMr
                    });
                    _pooledFixtureGoCount++;
                }
                else
                {
                    UnityEngine.Object.Destroy(root);
                }
            }

            fx.RootGo = null;
            fx.PivotTr = null;
            fx.FlameGo = null;
            fx.WorkLogGo = null;
            fx.PointLight = null;
        }

        public int UnloadFixturesInChunk(int cx, int cz)
        {
            int removed = 0;
            bool removedFireplace = false;
            for (int i = _fixtures.Count - 1; i >= 0; i--)
            {
                InteriorFixture fx = _fixtures[i];
                int fcx = Mathf.FloorToInt(fx.Position.x) >> 4;
                int fcz = Mathf.FloorToInt(fx.Position.z) >> 4;
                if (fcx != cx || fcz != cz) continue;

                if (fx.Kind == InteriorFixtureKind.StoneFireplaceWithChimney) removedFireplace = true;
                if (fx.Kind == InteriorFixtureKind.WoodBed &&
                    _lastBedSpawnService != null &&
                    _lastBedSpawnService.InteriorBedFixtureId == fx.Id)
                {
                    _lastBedSpawnService.ClearBedSpawnPoint();
                }

                ReleaseFixtureGameObject(fx);
                _fixtures.RemoveAt(i);
                removed++;
            }

            if (removed > 0)
            {
                if (removedFireplace) DisposeSmokePool();
                MarkFixturesDirty();
                RecomputeThermalState();
            }
            return removed;
        }

        public int UnloadFixturesBeyondRadius(Vector3 focusWorldPos, float maxRadius = 64f)
        {
            float maxSq = maxRadius * maxRadius;
            int removed = 0;
            bool removedFireplace = false;
            for (int i = _fixtures.Count - 1; i >= 0; i--)
            {
                InteriorFixture fx = _fixtures[i];
                float dx = fx.Position.x - focusWorldPos.x;
                float dz = fx.Position.z - focusWorldPos.z;
                if (dx * dx + dz * dz <= maxSq) continue;

                if (fx.Kind == InteriorFixtureKind.StoneFireplaceWithChimney) removedFireplace = true;
                if (fx.Kind == InteriorFixtureKind.WoodBed &&
                    _lastBedSpawnService != null &&
                    _lastBedSpawnService.InteriorBedFixtureId == fx.Id)
                {
                    _lastBedSpawnService.ClearBedSpawnPoint();
                }

                ReleaseFixtureGameObject(fx);
                _fixtures.RemoveAt(i);
                removed++;
            }

            if (removed > 0)
            {
                if (removedFireplace) DisposeSmokePool();
                MarkFixturesDirty();
                RecomputeThermalState();
            }
            removed += EnforceMaxRegisteredFixtures(focusWorldPos, MaxRegisteredFixtures);
            return removed;
        }

        private int EnforceMaxRegisteredFixtures(Vector3 focusPos, int maxAllowed)
        {
            int evicted = 0;
            bool removedFireplace = false;
            while (_fixtures.Count > maxAllowed)
            {
                int farthestIdx = -1;
                float farthestDistSq = -1f;
                for (int i = 0; i < _fixtures.Count; i++)
                {
                    InteriorFixture fx = _fixtures[i];
                    float dx = fx.Position.x - focusPos.x;
                    float dz = fx.Position.z - focusPos.z;
                    float dSq = dx * dx + dz * dz;
                    if (dSq > farthestDistSq)
                    {
                        farthestDistSq = dSq;
                        farthestIdx = i;
                    }
                }
                if (farthestIdx < 0) break;

                InteriorFixture victim = _fixtures[farthestIdx];
                if (victim.Kind == InteriorFixtureKind.StoneFireplaceWithChimney) removedFireplace = true;
                if (victim.Kind == InteriorFixtureKind.WoodBed &&
                    _lastBedSpawnService != null &&
                    _lastBedSpawnService.InteriorBedFixtureId == victim.Id)
                {
                    _lastBedSpawnService.ClearBedSpawnPoint();
                }
                ReleaseFixtureGameObject(victim);
                _fixtures.RemoveAt(farthestIdx);
                evicted++;
            }

            if (evicted > 0)
            {
                if (removedFireplace) DisposeSmokePool();
                MarkFixturesDirty();
            }
            return evicted;
        }

        private void DisposeSmokePool()
        {
            for (int i = 0; i < _smokePool.Length; i++)
            {
                if (_smokePool[i].Go != null) UnityEngine.Object.Destroy(_smokePool[i].Go);
                _smokePool[i] = default;
            }
            _smokeCursor = 0;
        }

        public bool TryDismantleNearestFixtureKeyK(
            Vector3 playerPos,
            bool isCreativeMode,
            Stage1HolsterAndBackpackController holster,
            Stage1MatterCrystalAndMiningController miningCtrl,
            Stage1RigidTimberBridge? rigidTimberBridge,
            out string feedback,
            Stage1StructuralCollapseBridge? collapseBridge = null,
            Vector3? aimOrigin = null,
            Vector3? aimForward = null)
        {
            feedback = string.Empty;
            // DEC-01: Kamera nisangahi (3B OBB raycast) olmadan [K] sokumu ASLA tetiklenmez!
            if (!aimOrigin.HasValue || !aimForward.HasValue || aimForward.Value.sqrMagnitude < 0.001f)
            {
                return false;
            }
            int idx = FindTargetedOrNearestFixture(playerPos, aimOrigin.Value, aimForward.Value, 3.2f);
            if (idx < 0) return false;

            InteriorFixture fx = _fixtures[idx];

            // Faz U5 (U6-2 & U6-7): Tezgâhta yarım montaj varsa önce üstündeki parça veya parçalar kurtarılır (sıfır silinme!)
            if ((fx.Kind == InteriorFixtureKind.CarpentryAssemblyBench || fx.Kind == InteriorFixtureKind.BlacksmithWeldingBench) &&
                fx.AssemblyBench != null && fx.AssemblyBench.OccupiedPartCount > 0)
            {
                int recovered = fx.AssemblyBench.DismantleBenchRecoverAllParts(_benchRecoveryScratch, out int bentNails);
                for (int r = 0; r < recovered && r < _benchRecoveryScratch.Length; r++)
                {
                    ref readonly AssemblyPartSlot part = ref _benchRecoveryScratch[r];
                    if (collapseBridge != null && (part.PartKind == AssemblyPartKind.WoodBoard || part.PartKind == AssemblyPartKind.RoundWoodSegment))
                    {
                        byte mat = part.MaterialId != 0 ? part.MaterialId : WoodSpeciesPhysicsLut.ToMaterialId(part.WoodSpecies);
                        collapseBridge.SpawnExactLengthFallenPlank(
                            fx.Position + Vector3.up * (0.45f + r * 0.08f),
                            Vector3.forward,
                            mat,
                            Mathf.Max(TimberCrossSectionPlanner.MinBoardLengthM, part.DimensionsM.Y),
                            null,
                            part.DimensionsM.X,
                            part.DimensionsM.Z,
                            part.Moisture01);
                    }
                }
                if (bentNails > 0 && !isCreativeMode)
                {
                    holster.InventoryUi.TryAddHarvestedWorldItem(InventoryItemKind.WroughtIronNail, 1, bentNails, miningCtrl);
                }
                MarkFixturesDirty();
                feedback = $"♻️ Tezgâh üstündeki {recovered} parça güvenle sökülüp kurtarıldı (+{bentNails}× Bükülmüş Demir Çivi)! Tezgâhı sökmek için tekrar [K] basın.";
                return true;
            }

            // Faz U6 (U7-8): Bileşik kapı menteşe pimleri [K] ile söküldüğünde bütünlüğünü koruyarak ayrılır!
            if (fx.Kind == InteriorFixtureKind.HingedDoor && fx.HasCompositeDoorRecord)
            {
                HingedCompositeDoorSystem.TryDismountIntactDoor(ref fx.DoorRecord);
                ReleaseFixtureGameObject(fx);
                _fixtures.RemoveAt(idx);
                MarkFixturesDirty();
                RecomputeThermalState(rigidTimberBridge, playerPos);
                feedback = $"🚪 Bileşik Kapı ({fx.DoorRecord.MassKg:F1} kg, {fx.DoorRecord.PartCount} parça) menteşeden sağlam söküldü — başka söveye takılabilir!";
                return true;
            }

            if (!isCreativeMode)
            {
                if (fx.Kind == InteriorFixtureKind.StoneFireplaceWithChimney)
                    holster.InventoryUi.TryAddHarvestedWorldItem(InventoryItemKind.FireplaceChimneyKit, 0, 1, miningCtrl);
                else if (fx.Kind == InteriorFixtureKind.WallTorchSconce)
                    holster.InventoryUi.TryAddHarvestedWorldItem(InventoryItemKind.Stick, 0, 1, miningCtrl);
                else if (fx.Kind == InteriorFixtureKind.WindowShutter)
                    holster.InventoryUi.TryAddHarvestedWorldItem(InventoryItemKind.WindowKit, fx.SourceSubId, 1, miningCtrl);
                else if (fx.Kind == InteriorFixtureKind.SawhorseBench)
                    holster.InventoryUi.TryAddHarvestedWorldItem(InventoryItemKind.InteriorFurnitureKit, 1, 1, miningCtrl);
                else if (fx.Kind == InteriorFixtureKind.WoodBed)
                    holster.InventoryUi.TryAddHarvestedWorldItem(InventoryItemKind.InteriorFurnitureKit, fx.SourceSubId != 0 ? fx.SourceSubId : (byte)5, 1, miningCtrl);
                else if (fx.Kind == InteriorFixtureKind.StorageChest)
                    holster.InventoryUi.TryAddHarvestedWorldItem(InventoryItemKind.InteriorFurnitureKit, 3, 1, miningCtrl);
                else if (fx.Kind == InteriorFixtureKind.TableAndBench)
                    holster.InventoryUi.TryAddHarvestedWorldItem(InventoryItemKind.InteriorFurnitureKit, 4, 1, miningCtrl);
                else if (GetKitSubIdForFixture(fx.Kind) > 0)
                    holster.InventoryUi.TryAddHarvestedWorldItem(InventoryItemKind.InteriorFurnitureKit, GetKitSubIdForFixture(fx.Kind), 1, miningCtrl);
                else
                    holster.InventoryUi.TryAddHarvestedWorldItem(InventoryItemKind.InteriorFurnitureKit, fx.SourceSubId, 1, miningCtrl);
            }

            if (fx.Kind == InteriorFixtureKind.WoodBed &&
                _lastBedSpawnService != null &&
                _lastBedSpawnService.InteriorBedFixtureId == fx.Id)
            {
                _lastBedSpawnService.ClearBedSpawnPoint();
            }

            if (!isCreativeMode && fx.StoredSlots != null)
            {
                for (int si = 0; si < fx.StoredSlots.Length; si++)
                {
                    if (!fx.StoredSlots[si].IsEmpty && fx.StoredSlots[si].Count > 0)
                    {
                        holster.InventoryUi.TryAddHarvestedWorldItem(
                            fx.StoredSlots[si].Kind, fx.StoredSlots[si].SubId, fx.StoredSlots[si].Count, miningCtrl, fx.StoredSlots[si].ShapeDna);
                        fx.StoredSlots[si] = default;
                    }
                }
            }

            ReleaseFixtureGameObject(fx);
            _fixtures.RemoveAt(idx);
            MarkFixturesDirty();
            RecomputeThermalState(rigidTimberBridge, playerPos);
            feedback = $"♻️ {fx.Kind} [K] ile güvenle söküldü ve malzemesi çantaya iade edildi!";
            return true;
        }

        public void ClearFixturesInRadius(Vector3 centerXZ, float radiusM)
        {
            float rSq = radiusM * radiusM;
            bool removedFireplace = false;
            for (int i = _fixtures.Count - 1; i >= 0; i--)
            {
                float dx = _fixtures[i].Position.x - centerXZ.x;
                float dz = _fixtures[i].Position.z - centerXZ.z;
                if (dx * dx + dz * dz > rSq) continue;
                if (_fixtures[i].Kind == InteriorFixtureKind.StoneFireplaceWithChimney) removedFireplace = true;
                ReleaseFixtureGameObject(_fixtures[i]);
                _fixtures.RemoveAt(i);
            }
            if (removedFireplace) DisposeSmokePool();
            MarkFixturesDirty();
            RecomputeThermalState();
        }

        /// <summary>
        /// Her mobilyanin lokal taban yari-olculerini ve toplam yuksekligini ModRegistry PhysicalProductCard uzerinden dondurur (0 switch-case).
        /// </summary>
        public static void GetFixtureFootprint(InteriorFixtureKind kind, out Vector3 halfExtents, out float heightM)
        {
            TryResolveFixtureProductRecord(kind, out CompiledProductRecord rec);
            Vector3 bounds = new Vector3(
                Mathf.Max(0.12f, rec.BoundsMeters.X),
                Mathf.Max(0.04f, rec.BoundsMeters.Y),
                Mathf.Max(0.12f, rec.BoundsMeters.Z));
            halfExtents = bounds * 0.5f;
            heightM = bounds.y;
        }

        public static byte GetKitSubIdForFixture(InteriorFixtureKind kind)
        {
            return GetDescriptor(kind).KitSubId;
        }

        private static bool TryBuildFixturePrimaryObb(InteriorFixture fx, bool includeOpenDoors, out OrientedBox3D obb, out byte matId)
        {
            FixtureCardDescriptor desc = GetDescriptor(fx.Kind);
            matId = TryResolveFixtureProductRecord(fx.Kind, out CompiledProductRecord prodRec) && prodRec.DefaultMaterialId != 0
                ? prodRec.DefaultMaterialId
                : desc.FallbackMaterialId;

            // Faz U6: Bileşik kapı OBB'si canlı sürekli açı (CurrentAngleRad) üzerinden hesaplanır!
            float openSwingYaw = fx.Kind == InteriorFixtureKind.HingedDoor && fx.HasCompositeDoorRecord
                ? fx.DoorRecord.CurrentAngleRad * Mathf.Rad2Deg
                : ((fx.Kind == InteriorFixtureKind.HingedDoor || fx.Kind == InteriorFixtureKind.WindowShutter) && fx.IsOpenOrLit
                    ? 90.0f
                    : 0.0f);
            Quaternion yawRot = Quaternion.Euler(0f, fx.BaseYawDeg + openSwingYaw, 0f);
            Quaternion worldRot = fx.ToppleTiltDeg > 0.01f
                ? yawRot * Quaternion.AngleAxis(fx.ToppleTiltDeg, fx.ToppleAxis.sqrMagnitude > 1e-4f ? fx.ToppleAxis : Vector3.right)
                : yawRot;

            Vector3 halfExt;
            Vector3 worldCenter;
            if (fx.Kind == InteriorFixtureKind.HingedDoor || fx.Kind == InteriorFixtureKind.WindowShutter)
            {
                float panelW = fx.DoorWidthM > 0.5f ? fx.DoorWidthM : (fx.Kind == InteriorFixtureKind.WindowShutter ? 1.70f : 1.90f);
                float panelH = fx.PanelHeightM > 0.4f ? fx.PanelHeightM : (fx.Kind == InteriorFixtureKind.WindowShutter ? 1.00f : 2.15f);
                halfExt = new Vector3(panelW * 0.5f, panelH * 0.5f, 0.08f);
                worldCenter = fx.Position + worldRot * new Vector3(panelW * 0.5f, panelH * 0.5f, 0f);
            }
            else if (fx.Kind == InteriorFixtureKind.WallTorchSconce)
            {
                GetFixtureFootprint(fx.Kind, out Vector3 ext, out float h);
                halfExt = new Vector3(ext.x, h * 0.5f, ext.z);
                worldCenter = fx.Position;
            }
            else if (fx.Kind == InteriorFixtureKind.WallToolAndWeaponRack)
            {
                GetFixtureFootprint(fx.Kind, out Vector3 ext, out float h);
                halfExt = new Vector3(ext.x, h * 0.5f, ext.z);
                worldCenter = fx.Position;
            }
            else
            {
                GetFixtureFootprint(fx.Kind, out Vector3 ext, out float h);
                halfExt = new Vector3(ext.x, h * 0.5f, ext.z);
                worldCenter = fx.Position + worldRot * new Vector3(0f, h * 0.5f, 0f);
            }

            obb = OrientedBox3D.FromPositionRotationHalfExtents(
                new SysVec3(worldCenter.x, worldCenter.y, worldCenter.z),
                new SysQuat(worldRot.x, worldRot.y, worldRot.z, worldRot.w),
                new SysVec3(halfExt.x, halfExt.y, halfExt.z));
            return true;
        }

        private void EnsureFixtureObbCacheSynced()
        {
            if (!_fixtureObbCacheDirty) return;
            _fixtureObbCacheDirty = false;

            int required = _fixtures.Count * 2;
            if (_cachedFixtureObbs.Length < required)
            {
                int newCap = Math.Max(64, required * 2);
                Array.Resize(ref _cachedFixtureObbs, newCap);
                Array.Resize(ref _cachedFixtureMatIds, newCap);
            }

            int count = 0;
            for (int i = 0; i < _fixtures.Count; i++)
            {
                InteriorFixture fx = _fixtures[i];
                if (fx.Kind == InteriorFixtureKind.WovenRugAndHideMat) continue;
                if (TryBuildFixturePrimaryObb(fx, includeOpenDoors: false, out OrientedBox3D obb, out byte matId))
                {
                    _cachedFixtureObbs[count] = obb;
                    _cachedFixtureMatIds[count] = matId;
                    count++;
                }

                if (fx.Kind == InteriorFixtureKind.StoneFireplaceWithChimney && fx.HasChimney)
                {
                    float shaftH = Mathf.Max(2.0f, fx.ChimneyTopLocalY - 1.40f);
                    Quaternion rot = Quaternion.Euler(0f, fx.BaseYawDeg, 0f);
                    Vector3 shaftCenter = fx.Position + rot * new Vector3(0f, 1.40f + shaftH * 0.5f, 0f);
                    _cachedFixtureObbs[count] = OrientedBox3D.FromPositionRotationHalfExtents(
                        new SysVec3(shaftCenter.x, shaftCenter.y, shaftCenter.z),
                        new SysQuat(rot.x, rot.y, rot.z, rot.w),
                        new SysVec3(0.44f, shaftH * 0.5f, 0.44f));
                    _cachedFixtureMatIds[count] = MaterialIdCatalog.StoneBrick;
                    count++;
                }
            }
            _cachedFixtureObbCount = count;
        }

        /// <summary>
        /// UniversalWorldSurfaceResolver icin 0 B/kare GC ile guncel mobilya OBB tamponlarini dondurur.
        /// </summary>
        public void SyncFixtureObbCache(out OrientedBox3D[] obbs, out byte[] materialIds, out int count)
        {
            EnsureFixtureObbCacheSynced();
            obbs = _cachedFixtureObbs;
            materialIds = _cachedFixtureMatIds;
            count = _cachedFixtureObbCount;
        }

        /// <summary>
        /// Masa, sandik, yatak, tezgah, somine ve kapali kapi/kepenk ust yuzeylerini 0 B/kare GC ile ornekler.
        /// </summary>
        public bool TrySampleHighestFixtureTop(
            Vector3 probePos,
            float searchCeilingY,
            float radiusM,
            out float topY,
            out byte matId)
        {
            return TrySampleHighestFixtureTopExcluding(0u, probePos.x, probePos.z, searchCeilingY, radiusM, out topY, out _, out matId);
        }

        public bool TrySampleHighestFixtureTopNumerics(
            SysVec3 probePos,
            float searchCeilingY,
            float radiusM,
            out float topY,
            out SysVec3 normal,
            out byte matId,
            out int supportIdx)
        {
            supportIdx = -2;
            return TrySampleHighestFixtureTopExcluding(0u, probePos.X, probePos.Z, searchCeilingY, radiusM, out topY, out normal, out matId);
        }

        private bool TrySampleHighestFixtureTopExcluding(
            uint excludeFixtureId,
            float worldX,
            float worldZ,
            float searchCeilingY,
            float radiusM,
            out float topY,
            out SysVec3 topNormal,
            out byte matId)
        {
            topY = float.NegativeInfinity;
            topNormal = SysVec3.UnitY;
            matId = MaterialIdCatalog.WoodPlank;
            bool found = false;
            float r = Mathf.Max(0.01f, radiusM);

            for (int i = 0; i < _fixtures.Count; i++)
            {
                InteriorFixture fx = _fixtures[i];
                if (fx.Id == excludeFixtureId) continue;
                if (fx.IsDetachedFalling) continue;
                if (fx.Kind == InteriorFixtureKind.WallTorchSconce || fx.Kind == InteriorFixtureKind.WallToolAndWeaponRack)
                    continue;
                if (!TryBuildFixturePrimaryObb(fx, includeOpenDoors: false, out OrientedBox3D obb, out byte fxMat))
                    continue;

                if (UniversalWorldSurfaceResolver.TrySampleObbUpperSurfaceBelow(
                        in obb, worldX, worldZ, searchCeilingY, r, out float hitY, out SysVec3 hitNrm) &&
                    hitY <= searchCeilingY + 1e-4f && (!found || hitY > topY))
                {
                    found = true;
                    topY = hitY;
                    topNormal = hitNrm;
                    matId = fxMat;
                }
            }

            if (!found) topY = 0f;
            return found;
        }

        /// <summary>
        /// Dusun/firlatilan esyalar icin masa, sandik, somine, tezgah ve kapali kapi/kepenk OBB'lerine karsi
        /// 0 B/kare GC yatay depenetration ve sekme cozucusu.
        /// </summary>
        public bool TryResolveHorizontalFixtureCollision(
            SysVec3 prevPos,
            ref SysVec3 nextPos,
            ref SysVec3 velocity,
            float radiusM)
        {
            EnsureFixtureObbCacheSynced();
            if (_cachedFixtureObbCount <= 0) return false;

            SysVec3 delta = nextPos - prevPos;
            SysVec3 horiz = new SysVec3(delta.X, 0f, delta.Z);
            if (horiz.LengthSquared() <= 1e-8f) return false;

            float radius = MathF.Max(0.02f, radiusM);
            bool anyHit = false;
            float bestT = 2.0f;
            SysVec3 bestNormal = SysVec3.Zero;

            for (int i = 0; i < _cachedFixtureObbCount; i++)
            {
                ref readonly OrientedBox3D obb = ref _cachedFixtureObbs[i];
                SysVec3 localO = obb.WorldToLocal(prevPos);
                SysVec3 localE = obb.WorldToLocal(nextPos);
                SysVec3 localD = localE - localO;
                SysVec3 half = new SysVec3(obb.HalfExtents.X + radius, obb.HalfExtents.Y + radius, obb.HalfExtents.Z + radius);

                float tMin = 0f;
                float tMax = 1f;
                int hitAxis = -1;
                float hitSign = 1f;
                bool missed = false;

                for (int axis = 0; axis < 3; axis++)
                {
                    float o = axis == 0 ? localO.X : (axis == 1 ? localO.Y : localO.Z);
                    float d = axis == 0 ? localD.X : (axis == 1 ? localD.Y : localD.Z);
                    float h = axis == 0 ? half.X : (axis == 1 ? half.Y : half.Z);

                    if (MathF.Abs(d) < 1e-7f)
                    {
                        if (o < -h || o > h) { missed = true; break; }
                        continue;
                    }
                    float invD = 1f / d;
                    float t1 = (-h - o) * invD;
                    float t2 = (h - o) * invD;
                    float sign = -1f;
                    if (t1 > t2) { float tmp = t1; t1 = t2; t2 = tmp; sign = 1f; }
                    if (t1 > tMin) { tMin = t1; hitAxis = axis; hitSign = sign; }
                    if (t2 < tMax) tMax = t2;
                    if (tMin > tMax) { missed = true; break; }
                }

                if (missed) continue;
                if (hitAxis < 0)
                {
                    float dx = half.X - MathF.Abs(localO.X);
                    float dy = half.Y - MathF.Abs(localO.Y);
                    float dz = half.Z - MathF.Abs(localO.Z);
                    if (dx <= dz && dx <= dy) { hitAxis = 0; hitSign = localO.X >= 0f ? 1f : -1f; }
                    else if (dz <= dy) { hitAxis = 2; hitSign = localO.Z >= 0f ? 1f : -1f; }
                    else { hitAxis = 1; hitSign = localO.Y >= 0f ? 1f : -1f; }
                    tMin = 0f;
                }

                if (tMin < bestT)
                {
                    bestT = tMin;
                    bestNormal = obb.GetAxis(hitAxis) * hitSign;
                    anyHit = true;
                }
            }

            if (!anyHit) return false;

            SysVec3 nrm = bestNormal.LengthSquared() > 1e-8f ? SysVec3.Normalize(bestNormal) : -SysVec3.Normalize(horiz);
            float safeT = System.Math.Clamp(bestT, 0f, 1f);
            nextPos = prevPos + delta * safeT + nrm * 0.006f;
            float vn = SysVec3.Dot(velocity, nrm);
            if (vn < 0f)
            {
                velocity -= (1.0f + UniversalWorldSurfaceResolver.DefaultHorizontalRestitution) * vn * nrm;
            }
            return true;
        }

        private static bool Do2DObbsOverlap(
            Vector3 posA, Vector3 extA, float yawA,
            Vector3 posB, Vector3 extB, float yawB)
        {
            Quaternion qA = Quaternion.Euler(0f, yawA, 0f);
            Quaternion qB = Quaternion.Euler(0f, yawB, 0f);
            Vector2 rightA = new Vector2((qA * Vector3.right).x, (qA * Vector3.right).z);
            Vector2 fwdA = new Vector2((qA * Vector3.forward).x, (qA * Vector3.forward).z);
            Vector2 rightB = new Vector2((qB * Vector3.right).x, (qB * Vector3.right).z);
            Vector2 fwdB = new Vector2((qB * Vector3.forward).x, (qB * Vector3.forward).z);
            Vector2 d = new Vector2(posB.x - posA.x, posB.z - posA.z);

            bool SeparateOnAxis(Vector2 axis)
            {
                float rA = Mathf.Abs(Vector2.Dot(rightA, axis)) * extA.x + Mathf.Abs(Vector2.Dot(fwdA, axis)) * extA.z;
                float rB = Mathf.Abs(Vector2.Dot(rightB, axis)) * extB.x + Mathf.Abs(Vector2.Dot(fwdB, axis)) * extB.z;
                return Mathf.Abs(Vector2.Dot(d, axis)) >= (rA + rB - 0.04f);
            }

            return !SeparateOnAxis(rightA) && !SeparateOnAxis(fwdA) && !SeparateOnAxis(rightB) && !SeparateOnAxis(fwdB);
        }

        /// <summary>
        /// Yerlestirilecek mobilyanin baska bir mobilya, ust kata cikan baca borusu veya ahsap duvar/direk icine girmesini engeller.
        /// </summary>
        public bool TryValidateFixtureClearance(
            InteriorFixtureKind kind,
            Vector3 worldPos,
            float yawDeg,
            Stage1RigidTimberBridge? rigidTimberBridge,
            out string blockReason)
        {
            blockReason = string.Empty;
            if (kind == InteriorFixtureKind.HingedDoor ||
                kind == InteriorFixtureKind.WindowShutter ||
                kind == InteriorFixtureKind.WallTorchSconce)
            {
                return true;
            }

            GetFixtureFootprint(kind, out Vector3 myExt, out float myHeight);
            float myMinY = worldPos.y;
            float myMaxY = worldPos.y + myHeight;
            Vector3 myCenter = new Vector3(worldPos.x, worldPos.y + myHeight * 0.5f, worldPos.z);

            for (int i = 0; i < _fixtures.Count; i++)
            {
                InteriorFixture other = _fixtures[i];
                GetFixtureFootprint(other.Kind, out Vector3 oExt, out float oHeight);
                float oMinY = other.Position.y;
                float oMaxY = other.Position.y + oHeight;
                if (myMinY < oMaxY - 0.05f && myMaxY > oMinY + 0.05f &&
                    Do2DObbsOverlap(worldPos, myExt, yawDeg, other.Position, oExt, other.BaseYawDeg))
                {
                    blockReason = $"⚠️ Mobilya başka bir eşyayla ({other.Kind}) çakışıyor — daha boş bir yer seçin!";
                    return false;
                }

                // 1. kattaki sominenin yukari uzanan BACA KOLONU ust kat esyalariyla da cakisamaz!
                if (other.Kind == InteriorFixtureKind.StoneFireplaceWithChimney && other.HasChimney)
                {
                    float shaftTopY = other.Position.y + other.ChimneyTopLocalY + 0.30f;
                    if (myMinY < shaftTopY && myMaxY > other.Position.y + 1.40f)
                    {
                        Vector3 shaftExt = new Vector3(0.46f, 1.0f, 0.46f);
                        if (Do2DObbsOverlap(worldPos, myExt, yawDeg, other.Position, shaftExt, other.BaseYawDeg))
                        {
                            blockReason = "⚠️ Bu nokta alttaki şöminenin taş baca borusu hattına denk geliyor — baca kolonundan uzaklaştırın!";
                            return false;
                        }
                    }
                }
            }

            if (rigidTimberBridge != null &&
                rigidTimberBridge.DoesObbIntersectStructuralTimber(myCenter, new Vector3(myExt.x, myHeight * 0.45f, myExt.z), yawDeg, ignoreFlatDecksAndRoof: true, out string hitPart))
            {
                blockReason = $"⚠️ Eşya evin {hitPart} duvarına/direğine çarpıyor — duvardan biraz içe kaydırın!";
                return false;
            }

            return true;
        }

        private static readonly InteriorFixtureKind[] s_CraftToFixtureKindLut =
        {
            InteriorFixtureKind.SawhorseBench,          // 0: WoodPlanks4
            InteriorFixtureKind.HingedDoor,             // 1: HingedWoodDoor
            InteriorFixtureKind.WindowShutter,          // 2: WindowShutter
            InteriorFixtureKind.WoodBed,                // 3: BedFrame
            InteriorFixtureKind.StorageChest,           // 4: StorageChest
            InteriorFixtureKind.TableAndBench,          // 5: TableAndBench
            InteriorFixtureKind.WallTorchSconce,        // 6: WallTorchSconce
            InteriorFixtureKind.WallToolAndWeaponRack,  // 7: WeaponRack
            InteriorFixtureKind.SawhorseBench,          // 8: WoodenPulleyWheel
            InteriorFixtureKind.StairRailingSegment,    // 9: StairFlightKit
            InteriorFixtureKind.MortarMixingTrough,     // 10: MortarMixingTrough
            InteriorFixtureKind.FirewoodDryingRack,     // 11: FirewoodDryingRack
            InteriorFixtureKind.HearthPotAndDryingPole, // 12: HearthPotAndDryingPole
            InteriorFixtureKind.RainWaterBarrel,        // 13: RainWaterBarrel
            InteriorFixtureKind.PantryShelfAndJars,     // 14: PantryShelfAndJars
            InteriorFixtureKind.WovenRugAndHideMat,     // 15: WovenRugAndHideMat
            InteriorFixtureKind.RootCellarTrapdoor,     // 16: RootCellarTrapdoor
            InteriorFixtureKind.OilTallowLamp,          // 17: OilTallowLamp
            InteriorFixtureKind.StairRailingSegment,    // 18: StairRailingSegment
            InteriorFixtureKind.MechanicalSawmill       // 19: MechanicalSawmill
        };

        public void SpawnSettlementFixtureDirect(
            TimberInteriorCraftKind craftKind,
            Vector3 worldPos,
            float yawDeg,
            Material? sharedMat)
        {
            int idx = (int)craftKind;
            InteriorFixtureKind fk = (uint)idx < (uint)s_CraftToFixtureKindLut.Length
                ? s_CraftToFixtureKindLut[idx]
                : InteriorFixtureKind.StorageChest;
            float dw = fk == InteriorFixtureKind.WindowShutter ? 1.14f : 1.24f;
            float dh = fk == InteriorFixtureKind.WindowShutter ? 0.78f : 2.18f;
            byte subId = fk == InteriorFixtureKind.WindowShutter ? (byte)1 : (byte)0;

            // Menteseli kapi ve pencere pivotlari sol kenarda (x=0..dw) oldugundan aciklik merkezini pivot basina kaydir
            if (fk == InteriorFixtureKind.HingedDoor || fk == InteriorFixtureKind.WindowShutter)
            {
                Vector3 rightAxis = Quaternion.Euler(0f, yawDeg, 0f) * Vector3.right;
                worldPos -= rightAxis * (dw * 0.5f);
            }

            SpawnFixtureInternal(fk, worldPos, yawDeg, sharedMat, hasChimney: false, doorWidthM: dw, doorHeightM: dh, sourceSubId: subId);
        }

        public void DetachAllFixtureRootsToParentAndClear(Transform newParent)
        {
            if (newParent != null)
            {
                for (int i = 0; i < _fixtures.Count; i++)
                {
                    GameObject? root = _fixtures[i].RootGo;
                    if (root != null)
                    {
                        root.transform.SetParent(newParent, worldPositionStays: true);
                    }
                }
            }
            _fixtures.Clear();
            _fixtureObbCacheDirty = true;
            _lastFixtureSupportStructGen = -1;
            _fixtureSupportSweepCursor = 0;
            _fixtureSupportSweepRemaining = 0;
            _anyFixtureFalling = false;
            _lastThermalEvalStructGen = -1;
        }

        /// <summary>
        /// [F2] 10 Asamali Ev Carki (Asama 7: Kapi+Kepenk | Asama 8..10: 1. &amp; 2. Kat Tam Mobilya) icin parcalari 0 cakismayla kurar.
        /// </summary>
        public void SpawnStagedHouseFixtures(
            int stage,
            Vector3 cabinOrigin,
            float groundY,
            float yawDeg,
            Material? sharedMat,
            Stage1RigidTimberBridge? rigidTimberBridge = null)
        {
            if (stage < 7) return;
            Quaternion rotY = Quaternion.Euler(0f, yawDeg, 0f);
            Vector3 ToW(Vector3 local) => new Vector3(cabinOrigin.x, groundY, cabinOrigin.z) + (rotY * local);

            // Asama 7: Calisan on menteseli kapi + 1. ve 2. kat 4x acilir-kapanir camli ahsap pencere!
            SpawnFixtureInternal(InteriorFixtureKind.HingedDoor, ToW(new Vector3(-0.84f, 0.24f, -2.40f)), yawDeg, sharedMat, hasChimney: false, doorWidthM: 1.68f, doorHeightM: 2.22f);
            SpawnFixtureInternal(InteriorFixtureKind.WindowShutter, ToW(new Vector3(-3.20f, 0.86f, -2.14f)), yawDeg - 90f, sharedMat, hasChimney: false, doorWidthM: 1.90f, doorHeightM: 0.86f, sourceSubId: 1);
            SpawnFixtureInternal(InteriorFixtureKind.WindowShutter, ToW(new Vector3( 3.20f, 0.86f, -2.14f)), yawDeg - 90f, sharedMat, hasChimney: false, doorWidthM: 1.90f, doorHeightM: 0.86f, sourceSubId: 1);
            SpawnFixtureInternal(InteriorFixtureKind.WindowShutter, ToW(new Vector3(-3.20f, 3.46f, -2.14f)), yawDeg - 90f, sharedMat, hasChimney: false, doorWidthM: 1.90f, doorHeightM: 0.86f, sourceSubId: 1);
            SpawnFixtureInternal(InteriorFixtureKind.WindowShutter, ToW(new Vector3( 3.20f, 3.46f, -2.14f)), yawDeg - 90f, sharedMat, hasChimney: false, doorWidthM: 1.90f, doorHeightM: 0.86f, sourceSubId: 1);

            if (stage >= 8)
            {
                // 1. Kat Yasam & Zanaat (tum mobilyalar ic duvardan >= 0.30m ve mertek aralarindan temiz!)
                const float firstFloorY = 0.23f;
                Vector3 fireplaceWorld = ToW(new Vector3(-1.95f, firstFloorY, 1.48f));
                InteriorFixture fp = SpawnFixtureInternal(
                    InteriorFixtureKind.StoneFireplaceWithChimney,
                    fireplaceWorld,
                    yawDeg,
                    sharedMat,
                    hasChimney: true,
                    chimneyTopLocalY: 7.05f,
                    roofExitLocalY: 5.88f);
                fp.IsOpenOrLit = true;
                if (fp.PointLight != null) fp.PointLight.enabled = true;
                if (fp.FlameGo != null) fp.FlameGo.SetActive(true);

                // Wave 4A: 2. kat dosemesi & cati kalaslari baca boslugunu dogal kalas durdurmayla birakir (monolitik kesim kaldirildi).
                SpawnFixtureInternal(InteriorFixtureKind.SawhorseBench, ToW(new Vector3(-1.82f, firstFloorY, -1.25f)), yawDeg, sharedMat, hasChimney: false);
                SpawnFixtureInternal(InteriorFixtureKind.TableAndBench, ToW(new Vector3(0.05f, firstFloorY, 0.45f)), yawDeg, sharedMat, hasChimney: false);
                SpawnFixtureInternal(InteriorFixtureKind.StorageChest, ToW(new Vector3(-2.35f, firstFloorY, -0.15f)), yawDeg + 90f, sharedMat, hasChimney: false);
                SpawnFixtureInternal(InteriorFixtureKind.WallTorchSconce, ToW(new Vector3(-2.82f, 1.90f, 0.0f)), yawDeg, sharedMat, hasChimney: false);

                // 2. Kat Yatak Odasi (baca kolonundan ve duvarlardan tamamen temiz konumlar!)
                const float secondFloorY = 2.91f;
                SpawnFixtureInternal(InteriorFixtureKind.WoodBed, ToW(new Vector3(-2.22f, secondFloorY, -0.95f)), yawDeg, sharedMat, hasChimney: false);
                SpawnFixtureInternal(InteriorFixtureKind.StorageChest, ToW(new Vector3(-0.30f, secondFloorY, -1.68f)), yawDeg, sharedMat, hasChimney: false);
                SpawnFixtureInternal(InteriorFixtureKind.WallTorchSconce, ToW(new Vector3(0.0f, 4.45f, 2.04f)), yawDeg + 90f, sharedMat, hasChimney: false);
            }

            if (stage >= 9)
            {
                // Asama 9: Dis giris yaninda Samanli Kil & Kirec Harc Teknesi; camli pencereleri (SourceSubId == 1) ASLA ezme!
                SpawnFixtureInternal(InteriorFixtureKind.MortarMixingTrough, ToW(new Vector3(4.35f, 0.02f, -2.55f)), yawDeg, sharedMat, hasChimney: false);
                for (int fi = 0; fi < _fixtures.Count; fi++)
                {
                    if (_fixtures[fi].Kind == InteriorFixtureKind.WindowShutter && _fixtures[fi].SourceSubId != 1)
                        _fixtures[fi].HasOiledHidePane = true;
                }
            }

            if (stage >= 10)
            {
                // Asama 10: Tam Yasayan Ev Donatilari (Odun Kurutma Rafi, Ocak Kazani/Et Sirigi, Yagmur Suyu Ficisi, Kiler Rafi, Alet Askisi, Zemin Kiler Kapagi, Hali, Yag Kandili & Mekanik Hizar)
                const float firstFloorY = 0.23f;
                const float secondFloorY = 2.91f;

                var fw = SpawnFixtureInternal(InteriorFixtureKind.FirewoodDryingRack, ToW(new Vector3(-0.62f, firstFloorY, 1.72f)), yawDeg, sharedMat, hasChimney: false);
                fw.DrynessOrFill01 = 0.85f;
                var pole = SpawnFixtureInternal(InteriorFixtureKind.HearthPotAndDryingPole, ToW(new Vector3(-1.95f, firstFloorY, 0.72f)), yawDeg, sharedMat, hasChimney: false);
                pole.DrynessOrFill01 = 0.70f;
                SpawnFixtureInternal(InteriorFixtureKind.PantryShelfAndJars, ToW(new Vector3(0.65f, firstFloorY, 1.98f)), yawDeg, sharedMat, hasChimney: false);
                SpawnFixtureInternal(InteriorFixtureKind.WallToolAndWeaponRack, ToW(new Vector3(1.55f, 1.50f, -2.14f)), yawDeg, sharedMat, hasChimney: false);
                SpawnFixtureInternal(InteriorFixtureKind.WovenRugAndHideMat, ToW(new Vector3(-0.10f, firstFloorY + 0.01f, -0.58f)), yawDeg, sharedMat, hasChimney: false);
                SpawnFixtureInternal(InteriorFixtureKind.RootCellarTrapdoor, ToW(new Vector3(0.68f, firstFloorY, -1.42f)), yawDeg, sharedMat, hasChimney: false);
                SpawnFixtureInternal(InteriorFixtureKind.OilTallowLamp, ToW(new Vector3(0.05f, firstFloorY + 0.86f, 0.45f)), yawDeg, sharedMat, hasChimney: false);

                // 2. Kat Yatak Odasi Hali & Dumansiz Yag Kandili
                SpawnFixtureInternal(InteriorFixtureKind.WovenRugAndHideMat, ToW(new Vector3(-1.12f, secondFloorY + 0.01f, -0.95f)), yawDeg + 90f, sharedMat, hasChimney: false);
                SpawnFixtureInternal(InteriorFixtureKind.OilTallowLamp, ToW(new Vector3(-0.30f, secondFloorY + 0.64f, -1.68f)), yawDeg, sharedMat, hasChimney: false);

                // Disari: Yagmur olugu altinda Su Ficisi & Mekanik Yel Degirmeni Hizari
                var brl = SpawnFixtureInternal(InteriorFixtureKind.RainWaterBarrel, ToW(new Vector3(-2.45f, 0.02f, -2.92f)), yawDeg, sharedMat, hasChimney: false);
                brl.DrynessOrFill01 = 0.65f;
                SpawnFixtureInternal(InteriorFixtureKind.MechanicalSawmill, ToW(new Vector3(5.05f, 0.02f, -1.75f)), yawDeg, sharedMat, hasChimney: false);
            }

            RecomputeThermalState(rigidTimberBridge);
        }

        public InteriorFixture SpawnSiteMortarTrough(Vector3 pos, float yawDeg, Material? sharedMat)
        {
            InteriorFixture fx = SpawnFixtureInternal(InteriorFixtureKind.MortarMixingTrough, pos, yawDeg, sharedMat, hasChimney: false);
            fx.IsDetachedFalling = false;
            fx.ToppleTiltDeg = 0f;
            fx.ToppleAngularVelDeg = 0f;
            return fx;
        }

        public InteriorFixture SpawnStockedSiteSupplyChest(
            Vector3 pos,
            float yawDeg,
            Material? sharedMat,
            ReadOnlySpan<(InventoryItemKind Kind, byte SubId, int Count)> items)
        {
            InteriorFixture fx = SpawnFixtureInternal(InteriorFixtureKind.StorageChest, pos, yawDeg, sharedMat, hasChimney: false);
            fx.IsDetachedFalling = false;
            fx.ToppleTiltDeg = 0f;
            fx.ToppleAngularVelDeg = 0f;
            int slotCap = Mathf.Max(12, items.Length);
            fx.StoredSlots = new VisualInventorySlot[slotCap];
            for (int i = 0; i < items.Length; i++)
            {
                var it = items[i];
                if (it.Kind == InventoryItemKind.Empty || it.Count <= 0) continue;
                fx.StoredSlots[i] = new VisualInventorySlot
                {
                    Kind = it.Kind,
                    SubId = it.SubId,
                    Count = it.Count,
                    Durability01 = 1.0f,
                    ShapeDna = PhysicalItemShapeDna.CreateNatural(((uint)it.Kind * 73856093u) ^ ((uint)it.SubId * 19349663u) ^ (uint)(i + 7))
                };
            }
            return fx;
        }

        /// <summary>
        /// [F2] Moduler aile evi (6.4x6.4m) ve ekol acikliklariyla birebir hizali kapi/pencere + zemine tam oturan mobilya + yasam istasyonlari yerlestirir.
        /// </summary>
        public void SpawnStagedSchoolFixtures(
            int stage,
            Vector3 cabinOrigin,
            float groundY,
            float yawDeg,
            IReadOnlyList<PlanOpeningEmit>? openings,
            Material? sharedMat,
            Stage1RigidTimberBridge? rigidTimberBridge = null,
            byte stagedPaintColorId = 0)
        {
            if (stage < 7) return;
            Quaternion rotY = Quaternion.Euler(0f, yawDeg, 0f);
            Vector3 ToW(Vector3 local) => new Vector3(cabinOrigin.x, groundY, cabinOrigin.z) + (rotY * local);

            Vector3 SnapFloor(Vector3 localXZ, float approxRelY)
            {
                Vector3 w = ToW(new Vector3(localXZ.x, approxRelY, localXZ.z));
                if (rigidTimberBridge != null &&
                    rigidTimberBridge.TrySampleSupportingFloorTopY(w.x, w.z, w.y + 0.55f, out float deckY) &&
                    deckY >= w.y - 0.80f && deckY <= w.y + 0.55f)
                {
                    w.y = deckY + 0.005f;
                }
                else if (approxRelY < 1.20f)
                {
                    w.y = groundY + 0.01f;
                }
                return w;
            }

            InteriorFixture SpawnGrounded(
                InteriorFixtureKind kind,
                Vector3 worldPos,
                float fyaw,
                bool hasChimney = false,
                float chimneyTop = 7.05f,
                float roofExit = -1f)
            {
                InteriorFixture? existing = FindFixtureNearExact(kind, worldPos, 0.55f);
                if (existing != null)
                {
                    return existing;
                }

                InteriorFixture fx = SpawnFixtureInternal(
                    kind, worldPos, fyaw, sharedMat,
                    hasChimney: hasChimney,
                    chimneyTopLocalY: chimneyTop,
                    roofExitLocalY: roofExit);
                fx.IsDetachedFalling = false;
                fx.ToppleTiltDeg = 0f;
                fx.ToppleAngularVelDeg = 0f;
                fx.VerticalVelocityY = 0f;
                return fx;
            }

            bool spawnedDoorFromOpenings = false;
            if (openings != null && openings.Count > 0)
            {
                for (int i = 0; i < openings.Count; i++)
                {
                    PlanOpeningEmit op = openings[i];
                    if (op.StoryIndex >= 2) continue;

                    Quaternion opRot = new Quaternion(op.Rotation.X, op.Rotation.Y, op.Rotation.Z, op.Rotation.W);
                    Vector3 wallDir = opRot * Vector3.up;
                    wallDir.y = 0f;
                    if (wallDir.sqrMagnitude < 1e-4f)
                    {
                        wallDir = opRot * Vector3.right;
                        wallDir.y = 0f;
                    }
                    if (wallDir.sqrMagnitude < 1e-4f) wallDir = rotY * Vector3.right;
                    wallDir.Normalize();

                    // HingedDoor & WindowShutter yerel +X boyunca [0..W] uzanir -> Euler(0, yaw, 0)*right == wallDir
                    float opYaw = Mathf.Atan2(-wallDir.z, wallDir.x) * Mathf.Rad2Deg;
                    Vector3 opCenter = new Vector3(op.BaseCenter.X, op.BaseCenter.Y, op.BaseCenter.Z);

                    if (!op.IsWindow)
                    {
                        float dw = Mathf.Clamp(op.SpanM > 0.3f ? op.SpanM : 1.48f, 1.00f, 1.75f);
                        float clearW = Mathf.Max(0.88f, dw - 0.04f);
                        const float clearDoorHeightM = 2.10f;
                        Vector3 hingePos = opCenter - wallDir * (clearW * 0.5f);
                        if (op.StoryIndex == 0) hingePos.y = Mathf.Max(hingePos.y, groundY + 0.02f);
                        spawnedDoorFromOpenings = true;
                        if (!HasFixtureNearExact(InteriorFixtureKind.HingedDoor, hingePos, 0.55f))
                        {
                            InteriorFixture doorFx = SpawnFixtureInternal(
                                InteriorFixtureKind.HingedDoor,
                                hingePos,
                                opYaw,
                                sharedMat,
                                hasChimney: false,
                                doorWidthM: clearW,
                                doorHeightM: clearDoorHeightM);
                            doorFx.IsDetachedFalling = false;
                            doorFx.ToppleTiltDeg = 0f;
                        }
                    }
                    else
                    {
                        float ww = Mathf.Clamp(op.SpanM > 0.3f ? op.SpanM : 1.24f, 0.85f, 1.70f);
                        Vector3 hingePos = opCenter - wallDir * (ww * 0.5f);
                        if (!HasFixtureNearExact(InteriorFixtureKind.WindowShutter, hingePos, 0.55f))
                        {
                            InteriorFixture winFx = SpawnFixtureInternal(
                                InteriorFixtureKind.WindowShutter,
                                hingePos,
                                opYaw,
                                sharedMat,
                                hasChimney: false,
                                doorWidthM: ww,
                                doorHeightM: 0.90f,
                                sourceSubId: 1);
                            winFx.IsDetachedFalling = false;
                            winFx.ToppleTiltDeg = 0f;
                        }
                    }
                }
            }

            if (!spawnedDoorFromOpenings)
            {
                Vector3 fbDoorPos = ToW(new Vector3(-2.35f, 0.04f, -3.20f));
                if (!HasFixtureNearExact(InteriorFixtureKind.HingedDoor, fbDoorPos, 0.55f))
                {
                    InteriorFixture fbDoor = SpawnFixtureInternal(
                        InteriorFixtureKind.HingedDoor,
                        fbDoorPos,
                        yawDeg,
                        sharedMat,
                        hasChimney: false,
                        doorWidthM: 1.44f,
                        doorHeightM: 2.10f);
                    fbDoor.IsDetachedFalling = false;
                }
            }

            if (stage >= 8)
            {
                Vector3 fpPos = SnapFloor(new Vector3(-2.15f, 0f, 2.15f), 0.24f);
                InteriorFixture fp = SpawnGrounded(
                    InteriorFixtureKind.StoneFireplaceWithChimney,
                    fpPos,
                    yawDeg,
                    hasChimney: true,
                    chimneyTop: 7.05f,
                    roofExit: 5.95f);
                fp.IsOpenOrLit = true;
                if (fp.PointLight != null) fp.PointLight.enabled = true;
                if (fp.FlameGo != null) fp.FlameGo.SetActive(true);

                Vector3 sawhorsePos = SnapFloor(new Vector3(-1.95f, 0f, -1.35f), 0.24f);
                SpawnGrounded(InteriorFixtureKind.SawhorseBench, sawhorsePos, yawDeg);

                Vector3 tablePos = SnapFloor(new Vector3(0.55f, 0f, -2.05f), 0.24f);
                SpawnGrounded(InteriorFixtureKind.TableAndBench, tablePos, yawDeg);

                Vector3 chest1Pos = SnapFloor(new Vector3(-2.45f, 0f, 0.25f), 0.24f);
                SpawnGrounded(InteriorFixtureKind.StorageChest, chest1Pos, yawDeg + 90f);

                Vector3 torch1Pos = ToW(new Vector3(-2.90f, 1.90f, 0.20f));
                InteriorFixture t1 = SpawnGrounded(InteriorFixtureKind.WallTorchSconce, torch1Pos, yawDeg + 90f);
                if (rigidTimberBridge != null && !HasStaticWallSupportForWallFixture(t1, rigidTimberBridge, null))
                {
                    t1.Position = ToW(new Vector3(-3.00f, 1.90f, 0.20f));
                    if (t1.RootGo != null) t1.RootGo.transform.position = t1.Position;
                }

                Vector3 bedPos = SnapFloor(new Vector3(-2.15f, 0f, -1.00f), 2.91f);
                SpawnGrounded(InteriorFixtureKind.WoodBed, bedPos, yawDeg);

                Vector3 chest2Pos = SnapFloor(new Vector3(-0.65f, 0f, -2.10f), 2.91f);
                SpawnGrounded(InteriorFixtureKind.StorageChest, chest2Pos, yawDeg);

                Vector3 torch2Pos = ToW(new Vector3(0.0f, 4.45f, 2.90f));
                InteriorFixture t2 = SpawnGrounded(InteriorFixtureKind.WallTorchSconce, torch2Pos, yawDeg);
                if (rigidTimberBridge != null && !HasStaticWallSupportForWallFixture(t2, rigidTimberBridge, null))
                {
                    t2.Position = ToW(new Vector3(0.0f, 4.45f, 3.00f));
                    if (t2.RootGo != null) t2.RootGo.transform.position = t2.Position;
                }
            }

            if (stage >= 9)
            {
                SpawnGrounded(InteriorFixtureKind.MortarMixingTrough, SnapFloor(new Vector3(4.55f, 0f, -3.30f), 0.02f), yawDeg);
                for (int fi = 0; fi < _fixtures.Count; fi++)
                {
                    if (_fixtures[fi].Kind == InteriorFixtureKind.WindowShutter && _fixtures[fi].SourceSubId != 1)
                        _fixtures[fi].HasOiledHidePane = true;
                }

                if (rigidTimberBridge != null)
                {
                    byte targetPlasterStage = stage >= 10
                        ? (byte)WallPlasterStage.LimeWashedPlaster
                        : (byte)WallPlasterStage.ClayStrawPlasterCured;
                    byte targetPaint = stage >= 10 ? stagedPaintColorId : (byte)0;
                    rigidTimberBridge.ApplyStagedPlasterAndPaintFinish(cabinOrigin, 12.0f, targetPlasterStage, targetPaint);
                }
            }

            if (stage >= 10)
            {
                SpawnGrounded(InteriorFixtureKind.FirewoodDryingRack, SnapFloor(new Vector3(-0.85f, 0f, 2.35f), 0.24f), yawDeg).DrynessOrFill01 = 0.85f;
                SpawnGrounded(InteriorFixtureKind.HearthPotAndDryingPole, SnapFloor(new Vector3(-2.05f, 0f, 1.25f), 0.24f), yawDeg).DrynessOrFill01 = 0.70f;
                SpawnGrounded(InteriorFixtureKind.PantryShelfAndJars, SnapFloor(new Vector3(0.95f, 0f, 2.45f), 0.24f), yawDeg);

                Vector3 rackPos = ToW(new Vector3(1.55f, 1.50f, -2.95f));
                SpawnGrounded(InteriorFixtureKind.WallToolAndWeaponRack, rackPos, yawDeg);

                Vector3 rug1Pos = SnapFloor(new Vector3(-0.45f, 0f, -0.75f), 0.24f);
                rug1Pos.y += 0.01f;
                SpawnGrounded(InteriorFixtureKind.WovenRugAndHideMat, rug1Pos, yawDeg);

                SpawnGrounded(InteriorFixtureKind.RootCellarTrapdoor, SnapFloor(new Vector3(0.95f, 0f, 1.40f), 0.24f), yawDeg);

                Vector3 tableLampPos = SnapFloor(new Vector3(0.55f, 0f, -2.05f), 0.24f) + Vector3.up * 0.82f;
                SpawnGrounded(InteriorFixtureKind.OilTallowLamp, tableLampPos, yawDeg);

                Vector3 rug2Pos = SnapFloor(new Vector3(-1.25f, 0f, -1.00f), 2.91f);
                rug2Pos.y += 0.01f;
                SpawnGrounded(InteriorFixtureKind.WovenRugAndHideMat, rug2Pos, yawDeg + 90f);

                Vector3 chestLampPos = SnapFloor(new Vector3(-0.65f, 0f, -2.10f), 2.91f) + Vector3.up * 0.60f;
                SpawnGrounded(InteriorFixtureKind.OilTallowLamp, chestLampPos, yawDeg);

                Vector3 brlPos = SnapFloor(new Vector3(-3.85f, 0f, -3.45f), 0.02f);
                SpawnGrounded(InteriorFixtureKind.RainWaterBarrel, brlPos, yawDeg).DrynessOrFill01 = 0.65f;

                Vector3 millPos = SnapFloor(new Vector3(5.25f, 0f, -2.25f), 0.02f);
                SpawnGrounded(InteriorFixtureKind.MechanicalSawmill, millPos, yawDeg);
            }

            RecomputeThermalState(rigidTimberBridge);
        }

        public bool TryCheckAnyFixtureSatCollision(
            Vector3 center,
            Quaternion rot,
            Vector3 halfExtents,
            out string hitFixtureLabel)
        {
            hitFixtureLabel = string.Empty;
            if (_fixtures.Count == 0) return false;

            var queryObb = OrientedBox3D.FromPositionRotationHalfExtents(
                new SysVec3(center.x, center.y, center.z),
                new System.Numerics.Quaternion(rot.x, rot.y, rot.z, rot.w),
                new SysVec3(
                    Mathf.Max(0.01f, halfExtents.x - 0.004f),
                    Mathf.Max(0.01f, halfExtents.y - 0.004f),
                    Mathf.Max(0.01f, halfExtents.z - 0.004f)));

            for (int f = 0; f < _fixtures.Count; f++)
            {
                var fx = _fixtures[f];
                if (fx.Kind == InteriorFixtureKind.WovenRugAndHideMat) continue;
                if (!TryBuildFixturePrimaryObb(fx, includeOpenDoors: true, out OrientedBox3D fxObb, out _)) continue;

                SysVec3 d = fxObb.Center - new SysVec3(center.x, center.y, center.z);
                if (d.LengthSquared() > 6.5f) continue;

                if (UniversalCollisionAndSupportSolver.TryTestObbVsObb(in queryObb, in fxObb, out float pen, out _) && pen > 0.008f)
                {
                    hitFixtureLabel = GetDescriptor(fx.Kind).DisplayLabel;
                    return true;
                }
            }
            return false;
        }

        private static bool TryValidateUniversalFixtureSupportAndSatClearance(
            InteriorFixtureKind kind,
            Vector3 worldPos,
            float doorWidthM,
            float doorHeightM,
            float yawDeg,
            Stage1RigidTimberBridge? rigidTimberBridge,
            out string failReason)
        {
            failReason = string.Empty;
            if (rigidTimberBridge == null) return true;

            // 1) Pencere Kepengi (WindowShutter): aciklik veya gercek yan duvar destek kontrolu (artik kosulsuz true donmez!)
            if (kind == InteriorFixtureKind.WindowShutter)
            {
                bool hasWindowOpening = rigidTimberBridge.TryMeasureWindowClearSpanAndHeight(worldPos, out _, out _, out _, out _);
                if (!hasWindowOpening)
                {
                    bool wallSupport = rigidTimberBridge.TryCheckUniversal3DSatCollision(
                        worldPos, Quaternion.Euler(0f, yawDeg, 0f), new Vector3(0.45f, 0.35f, 0.45f),
                        -1, ignoreFlatDecksAndRoof: true, out _, out _, out _);
                    if (!wallSupport)
                    {
                        failReason = "⛔ Pencere kepengi havaya konulamaz — pencere boşluğu veya kütük duvar yüzeyi gerekir!";
                        return false;
                    }
                }
            }

            // 2) Duvar Mesalesi (WallTorchSconce): havada duramaz, arkasinda/yaninda gercek direk veya duvar olmali!
            if (kind == InteriorFixtureKind.WallTorchSconce)
            {
                bool hasWallBehind = rigidTimberBridge.TryCheckUniversal3DSatCollision(
                    worldPos, Quaternion.Euler(0f, yawDeg, 0f), new Vector3(0.32f, 0.32f, 0.42f),
                    -1, ignoreFlatDecksAndRoof: true, out _, out _, out _);
                if (!hasWallBehind)
                {
                    failReason = "⛔ Duvar meşalesi boş havaya takılamaz — önce duvara veya direğe yasla!";
                    return false;
                }
                return true;
            }

            // 3) Kapi & Zemin Mobilyalari: Alt yuzey destegi + 3B SAT ic ice gecme denetimi
            if (kind == InteriorFixtureKind.HingedDoor || kind == InteriorFixtureKind.WindowShutter)
            {
                Vector3 spanCenter = worldPos + (Quaternion.Euler(0f, yawDeg, 0f) * Vector3.right) * (doorWidthM * 0.5f)
                    + Vector3.up * (doorHeightM * 0.5f);
                if (rigidTimberBridge.TryCheckUniversal3DSatCollision(
                        spanCenter, Quaternion.Euler(0f, yawDeg, 0f),
                        new Vector3(Mathf.Max(0.30f, doorWidthM * 0.34f), Mathf.Max(0.30f, doorHeightM * 0.40f), 0.14f),
                        -1, ignoreFlatDecksAndRoof: true, out _, out _, out string hitLbl))
                {
                    failReason = $"⛔ {kind} açıklık içinde başka bir yapıyla ({hitLbl}) çakışıyor!";
                    return false;
                }
                return true;
            }

            // Dik duran esyalar (Yatak, Sandik, Masa, Somine, Bicki, Tekne, Fici) zemine veya kat dosemesine basmali!
            bool hasFloorBelow = rigidTimberBridge.TrySampleSupportingFloorTopY(worldPos.x, worldPos.z, worldPos.y + 0.35f, out float deckY)
                && Mathf.Abs(worldPos.y - deckY) <= 0.45f;
            float terrainY = rigidTimberBridge.ResolveSupportingSurfaceY(worldPos.x, worldPos.z, worldPos.y + 0.35f);
            bool hasGroundBelow = Mathf.Abs(worldPos.y - terrainY) <= 0.45f;
            if (!hasFloorBelow && !hasGroundBelow)
            {
                failReason = "⛔ Eşya boş havaya konulamaz — zemin veya döşeme kalası üzerine yerleştirin!";
                return false;
            }

            GetFixtureFootprint(kind, out Vector3 footExt, out float footH);
            Vector3 bodyHalf = new Vector3(
                Mathf.Max(0.20f, footExt.x * 0.78f),
                Mathf.Max(0.20f, footH * 0.42f),
                Mathf.Max(0.20f, footExt.z * 0.78f));
            if (rigidTimberBridge.TryCheckUniversal3DSatCollision(
                    worldPos + Vector3.up * (bodyHalf.y + 0.08f),
                    Quaternion.Euler(0f, yawDeg, 0f),
                    bodyHalf,
                    -1,
                    ignoreFlatDecksAndRoof: true,
                    out _,
                    out _,
                    out string satHit))
            {
                failReason = $"⛔ Eşya duvar veya yapı elemanı ({satHit}) içine geçemez!";
                return false;
            }
            return true;
        }

        private bool HasStaticWallSupportForWallFixture(
            InteriorFixture fx,
            Stage1RigidTimberBridge rigidTimberBridge,
            Dictionary<(int cx, int cz), uint[]>? worldChunks)
        {
            Quaternion rot = Quaternion.Euler(0f, fx.BaseYawDeg, 0f);
            Vector3 right = rot * Vector3.right;

            if (fx.Kind == InteriorFixtureKind.HingedDoor || fx.Kind == InteriorFixtureKind.WindowShutter)
            {
                float panelW = fx.DoorWidthM > 0.5f ? fx.DoorWidthM : (fx.Kind == InteriorFixtureKind.WindowShutter ? 1.70f : 1.90f);
                float panelH = fx.PanelHeightM > 0.4f ? fx.PanelHeightM : (fx.Kind == InteriorFixtureKind.WindowShutter ? 1.00f : 2.15f);
                Vector3 hingeProbe = fx.Position + Vector3.up * (panelH * 0.45f);
                Vector3 latchProbe = fx.Position + right * panelW + Vector3.up * (panelH * 0.45f);
                Vector3 probeHalf = new Vector3(0.32f, panelH * 0.42f, 0.36f);
                if (rigidTimberBridge.TryCheckUniversal3DSatCollision(hingeProbe, rot, probeHalf, -1, ignoreFlatDecksAndRoof: true, out _, out _, out _, ignoreDynamicPieces: true))
                    return true;
                if (rigidTimberBridge.TryCheckUniversal3DSatCollision(latchProbe, rot, probeHalf, -1, ignoreFlatDecksAndRoof: true, out _, out _, out _, ignoreDynamicPieces: true))
                    return true;
                if (IsPointBlockedByWorldOrTimber(hingeProbe, 0.25f, fx.Position.y - 0.1f, null, worldChunks))
                    return true;
                return false;
            }

            // WallTorchSconce / WallToolAndWeaponRack: arkasinda veya yaninda statik duvar/direk bulunmalidir
            Vector3 backHalf = fx.Kind == InteriorFixtureKind.WallToolAndWeaponRack
                ? new Vector3(0.62f, 0.42f, 0.45f)
                : new Vector3(0.35f, 0.35f, 0.48f);
            if (rigidTimberBridge.TryCheckUniversal3DSatCollision(fx.Position, rot, backHalf, -1, ignoreFlatDecksAndRoof: true, out _, out _, out _, ignoreDynamicPieces: true))
                return true;
            return IsPointBlockedByWorldOrTimber(fx.Position, 0.32f, fx.Position.y - 0.35f, null, worldChunks);
        }

        private void StepUnsupportedFixturesGravity(
            float dt,
            Stage1RigidTimberBridge? rigidTimberBridge,
            Dictionary<(int cx, int cz), uint[]>? worldChunks)
        {
            if (rigidTimberBridge == null || dt <= 0f || _fixtures.Count == 0) return;

            int curStructGen = rigidTimberBridge.StructureDirtyGeneration;
            if (curStructGen != _lastFixtureSupportStructGen)
            {
                _lastFixtureSupportStructGen = curStructGen;
                _fixtureSupportSweepRemaining = _fixtures.Count;
            }
            if (!_anyFixtureFalling && _fixtureSupportSweepRemaining <= 0)
            {
                return;
            }

            bool anyMoved = false;
            bool anyStillFalling = false;
            int count = _fixtures.Count;

            // 1) Halihazirda dusmekte/devrilmekte olan mobilyalari her kare akici guncelle
            if (_anyFixtureFalling)
            {
                for (int f = 0; f < count; f++)
                {
                    var fx = _fixtures[f];
                    if (fx.IsDetachedFalling || MathF.Abs(fx.VerticalVelocityY) > 0.001f || fx.ToppleAngularVelDeg > 0.5f)
                    {
                        StepSingleFixtureSupportAndGravity(fx, dt, rigidTimberBridge, worldChunks, ref anyMoved, ref anyStillFalling);
                    }
                }
            }

            // 2) Yapi degisikligi sonrasi durgun mobilyalari kare basina maks 20 adet round-robin tara (0 donma!)
            if (_fixtureSupportSweepRemaining > 0)
            {
                int restingBudget = Math.Min(20, _fixtureSupportSweepRemaining);
                int visited = 0;
                while (restingBudget > 0 && _fixtureSupportSweepRemaining > 0 && visited < count)
                {
                    if (_fixtureSupportSweepCursor >= count) _fixtureSupportSweepCursor = 0;
                    var fx = _fixtures[_fixtureSupportSweepCursor++];
                    _fixtureSupportSweepRemaining--;
                    visited++;

                    if (fx.IsDetachedFalling || MathF.Abs(fx.VerticalVelocityY) > 0.001f || fx.ToppleAngularVelDeg > 0.5f)
                    {
                        continue;
                    }

                    restingBudget--;
                    StepSingleFixtureSupportAndGravity(fx, dt, rigidTimberBridge, worldChunks, ref anyMoved, ref anyStillFalling);
                }
            }

            _anyFixtureFalling = anyMoved || anyStillFalling;
            if (anyMoved)
            {
                MarkFixturesDirty();
            }
        }

        private void StepSingleFixtureSupportAndGravity(
            InteriorFixture fx,
            float dt,
            Stage1RigidTimberBridge rigidTimberBridge,
            Dictionary<(int cx, int cz), uint[]>? worldChunks,
            ref bool anyMoved,
            ref bool anyStillFalling)
        {
            FixtureCardDescriptor desc = GetDescriptor(fx.Kind);

            if (!fx.HasPhysicsBody)
            {
                TryResolveFixtureProductRecord(fx.Kind, out CompiledProductRecord rec);
                Quaternion initRot = Quaternion.Euler(0f, fx.BaseYawDeg, 0f);
                fx.PhysicsBody = ModProductPhysicsSimulator.CreateBody(
                    in rec,
                    new SysVec3(fx.Position.x, fx.Position.y + rec.BoundsMeters.Y * 0.5f, fx.Position.z),
                    new SysQuat(initRot.x, initRot.y, initRot.z, initRot.w));
                if (desc.IsWallMounted)
                {
                    Vector3 fwd = initRot * Vector3.forward;
                    ModProductPhysicsSimulator.TryFastenUsingNailSocket(
                        ModRegistry.Shared, ref fx.PhysicsBody, new SysVec3(fwd.x, fwd.y, fwd.z));
                }
                fx.HasPhysicsBody = true;
            }

            float halfH = fx.PhysicsBody.BoundsMeters.Y * 0.5f;
            float supportY = rigidTimberBridge.ResolveSupportingSurfaceY(fx.Position.x, fx.Position.z, fx.Position.y + 0.25f);
            if (rigidTimberBridge.TrySampleSupportingFloorTopY(fx.Position.x, fx.Position.z, fx.Position.y + 0.25f, out float deckY) &&
                deckY > supportY)
            {
                supportY = deckY;
            }

            // Masa/sandik ustundeki OilTallowLamp gibi kucuk esyalar altindaki mobilya uzerinde durabilir;
            // ancak altindaki mobilya duserse kendisi de serbest duser!
            if (fx.Kind == InteriorFixtureKind.OilTallowLamp &&
                TrySampleHighestFixtureTopExcluding(fx.Id, fx.Position.x, fx.Position.z, fx.Position.y + 0.12f, 0.14f, out float fxTopY, out _, out _) &&
                fxTopY > supportY)
            {
                supportY = fxTopY;
            }

            if (desc.IsWallMounted)
            {
                if (!fx.IsDetachedFalling)
                {
                    if (HasStaticWallSupportForWallFixture(fx, rigidTimberBridge, worldChunks))
                    {
                        fx.VerticalVelocityY = 0f;
                        return;
                    }
                    // Destek duvar/direk kirildi veya DynamicActive oldu -> civi ankrajini kopar ve dusur/devir!
                    ModProductPhysicsSimulator.UnfastenBody(ref fx.PhysicsBody);
                    fx.IsDetachedFalling = true;
                    Quaternion yawQ = Quaternion.Euler(0f, fx.BaseYawDeg, 0f);
                    Vector3 outward = yawQ * Vector3.back;
                    fx.PhysicsBody.LinearVelocity = new SysVec3(outward.x * 0.55f, -0.25f, outward.z * 0.55f);
                    fx.ToppleAxis = Vector3.right;
                    fx.ToppleAngularVelDeg = fx.Kind == InteriorFixtureKind.WallTorchSconce ? 165f : 115f;
                }
            }
            else
            {
                bool isFp = fx.Kind == InteriorFixtureKind.StoneFireplaceWithChimney;
                if (fx.Position.y > supportY + (isFp ? Stratocraft.Construction.ChimneyStructuralAnchorAdapter.MaxVerticalSnapToleranceM : 0.06f)) { if (!fx.IsDetachedFalling) { ModProductPhysicsSimulator.UnfastenBody(ref fx.PhysicsBody); fx.IsDetachedFalling = true; fx.ToppleAxis = ((fx.Id & 1u) == 0u) ? Vector3.right : Vector3.forward; fx.ToppleAngularVelDeg = fx.Kind == InteriorFixtureKind.WovenRugAndHideMat ? 0f : 65f; } }
                else if (!fx.IsDetachedFalling) { if (isFp && fx.Position.y > supportY + 0.005f) { fx.Position.y = supportY; fx.ToppleTiltDeg = 0f; if (fx.RootGo != null) fx.RootGo.transform.position = fx.Position; } fx.VerticalVelocityY = 0f; return; }
            }

            // Fiziksel dusus & devrilme (ModProductPhysicsSimulator — 0 B GC)
            float bodyCenterOffsetY = desc.IsWallMounted &&
                (fx.Kind == InteriorFixtureKind.WallTorchSconce || fx.Kind == InteriorFixtureKind.WallToolAndWeaponRack)
                ? 0.08f
                : halfH;
            fx.PhysicsBody.Position = new SysVec3(fx.Position.x, fx.Position.y + bodyCenterOffsetY, fx.Position.z);

            ModProductPhysicsSimulator.StepBody(
                ref fx.PhysicsBody,
                dt,
                supportY,
                waterSurfaceY: -10000f,
                externalForceNewtons: default);

            Vector3 newPos = new Vector3(
                fx.PhysicsBody.Position.X,
                fx.PhysicsBody.Position.Y - bodyCenterOffsetY,
                fx.PhysicsBody.Position.Z);

            bool isBrokenDetachedDoor = fx.Kind == InteriorFixtureKind.HingedDoor && fx.HasCompositeDoorRecord && fx.DoorRecord.IsBrokenFree;
            bool landed = newPos.y <= supportY + 0.025f && MathF.Abs(fx.PhysicsBody.LinearVelocity.Y) <= 0.15f;
            if (isBrokenDetachedDoor && fx.ToppleTiltDeg < 84f)
            {
                fx.ToppleAngularVelDeg = Mathf.Min(210f, Mathf.Max(fx.ToppleAngularVelDeg, 95f) + 220f * dt);
            }
            if (fx.ToppleAngularVelDeg > 0.5f)
            {
                bool isFp = fx.Kind == InteriorFixtureKind.StoneFireplaceWithChimney;
                fx.ToppleTiltDeg = isFp ? Stratocraft.Construction.ChimneyStructuralAnchorAdapter.StepToppleAngleDeg(fx.ToppleTiltDeg, dt, landed) : Mathf.Min((desc.IsWallMounted || isBrokenDetachedDoor) ? 86f : 32f, fx.ToppleTiltDeg + fx.ToppleAngularVelDeg * dt);
                if (landed && (!isBrokenDetachedDoor && !isFp || fx.ToppleTiltDeg >= 84f)) fx.ToppleAngularVelDeg = Mathf.Max(0f, fx.ToppleAngularVelDeg - 260f * dt);
            }

            if ((newPos - fx.Position).sqrMagnitude > 1e-6f || fx.ToppleAngularVelDeg > 0.5f)
            {
                anyMoved = true;
            }

            fx.Position = newPos;
            fx.VerticalVelocityY = fx.PhysicsBody.LinearVelocity.Y;

            if (fx.RootGo != null)
            {
                fx.RootGo.transform.position = fx.Position;
                Quaternion yawRot = Quaternion.Euler(0f, fx.BaseYawDeg, 0f);
                fx.RootGo.transform.rotation = fx.ToppleTiltDeg > 0.01f
                    ? yawRot * Quaternion.AngleAxis(fx.ToppleTiltDeg, fx.ToppleAxis)
                    : yawRot;
            }

            if (landed && fx.ToppleAngularVelDeg <= 0.5f)
            {
                fx.PhysicsBody.LinearVelocity = SysVec3.Zero;
                fx.VerticalVelocityY = 0f;
                if (!desc.IsWallMounted)
                {
                    fx.IsDetachedFalling = false;
                }
            }
            if (fx.IsDetachedFalling || fx.ToppleAngularVelDeg > 0.5f)
            {
                anyStillFalling = true;
            }
        }

        /// <summary>
        /// Survival'da oyuncu tarafindan Bicki Sehpasi, Tas Somine, Yatak, Sandik, Masa veya Kapi yerlestirir.
        /// </summary>
        public bool TryPlaceInteriorFixture(
            InteriorFixtureKind kind,
            Vector3 worldPos,
            float yawDeg,
            bool isCreativeMode,
            Stage1HolsterAndBackpackController holster,
            Material? sharedMat,
            out string feedback,
            Stage1RigidTimberBridge? rigidTimberBridge = null)
        {
            float doorWidth = kind == InteriorFixtureKind.WindowShutter ? 1.70f : 1.90f;
            float doorHeight = kind == InteriorFixtureKind.WindowShutter ? 1.05f : 2.20f;
            float chimneyTopLocalY = 4.20f;
            float roofExitLocalY = -1f;
            if (rigidTimberBridge != null)
            {
                if (kind == InteriorFixtureKind.HingedDoor)
                {
                    if (rigidTimberBridge.TryMeasureDoorwayClearSpanAndHeight(worldPos, out float measuredSpan, out float measuredH, out Vector3 hingePos, out float alignedYaw))
                    {
                        doorWidth = measuredSpan;
                        doorHeight = measuredH;
                        worldPos = hingePos;
                        yawDeg = alignedYaw;
                    }
                    else
                    {
                        feedback = "⚠️ Burada açık bir kapı boşluğu yok (önce iki kapı direği arasını en az 1.85m yüksekliğe kadar açık bırakın)!";
                        return false;
                    }
                }
                else if (kind == InteriorFixtureKind.WindowShutter)
                {
                    if (rigidTimberBridge.TryMeasureWindowClearSpanAndHeight(worldPos, out float winSpan, out float winH, out Vector3 winHingePos, out float winYaw))
                    {
                        doorWidth = winSpan;
                        doorHeight = winH;
                        worldPos = winHingePos;
                        yawDeg = winYaw;
                    }
                }
                else if (kind == InteriorFixtureKind.StoneFireplaceWithChimney)
                {
                    float roofTopWorldY = rigidTimberBridge.SampleHighestRoofTopYNear(worldPos.x, worldPos.z, worldPos.y);
                    chimneyTopLocalY = Mathf.Clamp((roofTopWorldY - worldPos.y) + 0.85f, 3.80f, 15.50f);
                    if (roofTopWorldY > worldPos.y + 2.20f)
                    {
                        roofExitLocalY = roofTopWorldY - worldPos.y - 0.10f;
                    }
                }
            }

            if (!TryValidateUniversalFixtureSupportAndSatClearance(kind, worldPos, doorWidth, doorHeight, yawDeg, rigidTimberBridge, out string satFail))
            {
                feedback = satFail;
                return false;
            }
            if (!TryValidateFixtureClearance(kind, worldPos, yawDeg, rigidTimberBridge, out string clearanceFail))
            {
                feedback = clearanceFail;
                return false;
            }

            byte placedSubId = 0;
            if (!isCreativeMode && !TryConsumeFixtureMaterials(kind, worldPos, holster, out string miss, out placedSubId))
            {
                feedback = miss;
                return false;
            }

            byte spawnSub = (isCreativeMode && kind == InteriorFixtureKind.WindowShutter && placedSubId == 0) ? (byte)1 : placedSubId;
            bool startUnfinishedFireplace = kind == InteriorFixtureKind.StoneFireplaceWithChimney && !isCreativeMode;
            InteriorFixture spawned = SpawnFixtureInternal(
                kind,
                worldPos,
                yawDeg,
                sharedMat,
                hasChimney: kind == InteriorFixtureKind.StoneFireplaceWithChimney && !startUnfinishedFireplace,
                doorWidthM: doorWidth,
                chimneyTopLocalY: chimneyTopLocalY,
                doorHeightM: doorHeight,
                roofExitLocalY: roofExitLocalY,
                buildStage: startUnfinishedFireplace ? (byte)1 : (byte)3,
                sourceSubId: spawnSub);

            RecomputeThermalState(rigidTimberBridge, worldPos);
            feedback = kind == InteriorFixtureKind.StoneFireplaceWithChimney && startUnfinishedFireplace
                ? "🔥 [Aşama 1/3] Taş Şömine Ocak Tabanı kuruldu! Kemer ve baca için 4× Taş + 1× Kil Harcı ile [E] devam edin."
                : (kind == InteriorFixtureKind.HingedDoor
                    ? $"🚪 {(placedSubId == 3 ? "İlkel Örgü Kapı" : "Menteşeli Ahşap Kapı")} ({doorWidth:F2}×{doorHeight:F2}m açıklığa sıfıra sıfır) monte edildi! [E] 90° Aç/Kapa | [Shift+E] İç Sürgü."
                    : $"🏠 {kind} yerleştirildi! Yaklaşıp [E] ile kullanabilirsiniz.");
            return true;
        }

        /// <summary>
        /// [E] / [Shift+E] ile kapi ac-kapa/surgule, kepenk ac-kapa, somine yak/sondur, yatakta SpawnPoint kaydet,
        /// Bicki Sehpasinda [Shift+E]/[E] ile kalas & kiriş uret veya elde kil/lif varken 3B Chinking derz yalitimi uygula!
        /// </summary>
        public bool TryInteract(
            Vector3 playerPos,
            bool shiftHeld,
            bool isCreativeMode,
            Stage1HolsterAndBackpackController holster,
            Stage1MatterCrystalAndMiningController miningCtrl,
            out string feedback,
            Stage1RigidTimberBridge? rigidTimberBridge = null,
            float nearbyWindmillOmega = 0f,
            bool isRaining = false,
            Stratocraft.Character.Systems.BedSpawnPointService? bedSpawnService = null,
            Vector3? aimOrigin = null,
            Vector3? aimForward = null,
            Stage1StructuralCollapseBridge? collapseBridge = null)
        {
            feedback = string.Empty;
            if (bedSpawnService != null) _lastBedSpawnService = bedSpawnService;
            VisualInventorySlot held = holster.InventoryUi.GetActiveHotbarSlot();
            Vector3 rOrigin = aimOrigin ?? (playerPos + Vector3.up * 1.65f);
            Vector3 rFwd = (aimForward ?? Vector3.forward);
            if (rFwd.sqrMagnitude > 0.001f) rFwd.Normalize(); else rFwd = Vector3.forward;

            // 0.75) Istasyon onceligi: oyuncu Bicki Sehpasi, Harc Teknesi, Mekanik Hizar, Somine, Fici vb. dibindeyken [E] duvar sivaya kacirilmaz!
            int stationIdx = FindTargetedOrNearestFixture(playerPos, rOrigin, rFwd, 2.65f);
            bool prioritizeStation = stationIdx >= 0 &&
                _fixtures[stationIdx].Kind is InteriorFixtureKind.SawhorseBench
                    or InteriorFixtureKind.MortarMixingTrough
                    or InteriorFixtureKind.MechanicalSawmill
                    or InteriorFixtureKind.CarpentryAssemblyBench
                    or InteriorFixtureKind.BlacksmithWeldingBench
                    or InteriorFixtureKind.RainWaterBarrel
                    or InteriorFixtureKind.FirewoodDryingRack
                    or InteriorFixtureKind.HearthPotAndDryingPole
                    or InteriorFixtureKind.RootCellarTrapdoor
                    or InteriorFixtureKind.HingedDoor
                    or InteriorFixtureKind.WindowShutter
                    or InteriorFixtureKind.StoneFireplaceWithChimney
                    or InteriorFixtureKind.WoodBed
                    or InteriorFixtureKind.PantryShelfAndJars
                    or InteriorFixtureKind.WallToolAndWeaponRack;

            // 0.85) Yontem A/B — Kamera Hedefli Samanli Kil Ic Sivasi, Kirec Badana, Tavan Samani ve Sacak Olugu
            if (!prioritizeStation && !shiftHeld && !held.IsEmpty && rigidTimberBridge != null)
            {
                if ((held.Kind == InventoryItemKind.PlantFiber || held.Kind == InventoryItemKind.ThatchBundle) &&
                    rigidTimberBridge.TryApplyAtticStrawOrEaveGutterAimed(playerPos, rOrigin, rFwd, isGutter: false, out string strawMsg))
                {
                    int req = held.Kind == InventoryItemKind.ThatchBundle ? 1 : 4;
                    if (isCreativeMode || holster.InventoryUi.TryConsumeItemFromInventory(held.Kind, 0, req, miningCtrl, ignoreSubId: true))
                    {
                        RecomputeThermalState(rigidTimberBridge, playerPos);
                        feedback = $"{strawMsg} (Yalıtım: %{_lastThermalState.SealFactor01 * 100f:0})";
                        return true;
                    }
                    feedback = $"🌾 Tavan yalıtımı için {req}× {(held.Kind == InventoryItemKind.ThatchBundle ? "Saz Demeti" : "Bitki Lifi")} gerekir!";
                    return true;
                }
                if (held.Kind == InventoryItemKind.ToolAdze &&
                    rigidTimberBridge.TryApplyAtticStrawOrEaveGutterAimed(playerPos, rOrigin, rFwd, isGutter: true, out string gutterMsg))
                {
                    if (isCreativeMode || holster.InventoryUi.TryConsumeItemFromInventory(InventoryItemKind.TimberPlank, 0, 1, miningCtrl, ignoreSubId: true))
                    {
                        feedback = gutterMsg;
                        return true;
                    }
                    feedback = "🌧️ Saçak yağmur oluğu oymak için Taş Keser ile birlikte çantada 1× Kalas gerekir!";
                    return true;
                }
                if (held.Kind == InventoryItemKind.CobMudBall || held.Kind == InventoryItemKind.ToolTrowel)
                {
                    int haveCob = holster.InventoryUi.CountItemInInventory(InventoryItemKind.CobMudBall, 0, ignoreSubId: true);
                    int haveLime = holster.InventoryUi.CountItemInInventory(InventoryItemKind.SlakedLimePaste, 0, ignoreSubId: true) +
                                   holster.InventoryUi.CountItemInInventory(InventoryItemKind.QuicklimePowder, 0, ignoreSubId: true);
                    bool hasTrowel = held.Kind == InventoryItemKind.ToolTrowel ||
                                     holster.InventoryUi.CountItemInInventory(InventoryItemKind.ToolTrowel, 0, ignoreSubId: true) >= 1;

                    if (held.Kind == InventoryItemKind.ToolTrowel && (isCreativeMode || haveLime > 0) &&
                        rigidTimberBridge.TryRaycastAimedPiece(new Ray(rOrigin, rFwd), 5.2f, out int limeAimIdx, out _) &&
                        rigidTimberBridge.TryApplyUniversalWallPlaster(
                            limeAimIdx,
                            (byte)WallPlasterStage.LimeWashedPlaster,
                            batchWallFace: false,
                            hasTrowel,
                            isCreativeMode ? 8 : haveLime,
                            out int usedLime,
                            out _,
                            out string limeUnivMsg))
                    {
                        if (!isCreativeMode && usedLime > 0)
                        {
                            if (!holster.InventoryUi.TryConsumeItemFromInventory(InventoryItemKind.SlakedLimePaste, 0, usedLime, miningCtrl, ignoreSubId: true))
                                holster.InventoryUi.TryConsumeItemFromInventory(InventoryItemKind.QuicklimePowder, 0, usedLime, miningCtrl, ignoreSubId: true);
                        }
                        RecomputeThermalState(rigidTimberBridge, playerPos);
                        feedback = $"{limeUnivMsg} (Termal Yalıtım: %{_lastThermalState.SealFactor01 * 100f:0})";
                        return true;
                    }

                    if (!isCreativeMode && haveCob < 1)
                    {
                        feedback = "🧱 İç duvarı sıvamak için önce Harç Teknesinde yoğrulmuş 1× Samanlı Kil Harcı (CobMudBall) gerekir!";
                        return true;
                    }

                    if (rigidTimberBridge.TryRaycastAimedPiece(new Ray(rOrigin, rFwd), 5.2f, out int cobAimIdx, out _) &&
                        rigidTimberBridge.TryApplyUniversalWallPlaster(
                            cobAimIdx,
                            (byte)WallPlasterStage.ClayStrawPlasterWet,
                            batchWallFace: false,
                            hasTrowel,
                            isCreativeMode ? 8 : haveCob,
                            out int usedCob,
                            out _,
                            out string cobUnivMsg))
                    {
                        if (!isCreativeMode && usedCob > 0)
                        {
                            holster.InventoryUi.TryConsumeItemFromInventory(InventoryItemKind.CobMudBall, 0, usedCob, miningCtrl, ignoreSubId: true);
                        }
                        RecomputeThermalState(rigidTimberBridge, playerPos);
                        feedback = $"{cobUnivMsg} (Termal Yalıtım: %{_lastThermalState.SealFactor01 * 100f:0})";
                        return true;
                    }

                    if (rigidTimberBridge.TryApplyInteriorWallPlasterAimed(
                            playerPos, rOrigin, rFwd, 5.2f, hasTrowel,
                            (byte)WallPlasterStage.ClayStrawPlasterWet, out _, out string cobMsg))
                    {
                        if (!isCreativeMode)
                        {
                            holster.InventoryUi.TryConsumeItemFromInventory(InventoryItemKind.CobMudBall, 0, 1, miningCtrl, ignoreSubId: true);
                        }
                        RecomputeThermalState(rigidTimberBridge, playerPos);
                        feedback = $"{cobMsg} (Termal Yalıtım: %{_lastThermalState.SealFactor01 * 100f:0})";
                        return true;
                    }
                }
                else if (held.Kind == InventoryItemKind.SlakedLimePaste || held.Kind == InventoryItemKind.QuicklimePowder)
                {
                    if (rigidTimberBridge.TryRaycastAimedPiece(new Ray(rOrigin, rFwd), 5.2f, out int pasteAimIdx, out _) &&
                        rigidTimberBridge.TryApplyUniversalWallPlaster(
                            pasteAimIdx,
                            (byte)WallPlasterStage.LimeWashedPlaster,
                            batchWallFace: false,
                            hasTrowel: true,
                            isCreativeMode ? 8 : Math.Max(1, held.Count),
                            out int usedPaste,
                            out _,
                            out string pasteUnivMsg))
                    {
                        if (usedPaste > 0 && !isCreativeMode)
                            holster.InventoryUi.TryConsumeActiveHotbarSlot(usedPaste);
                        RecomputeThermalState(rigidTimberBridge, playerPos);
                        feedback = $"{pasteUnivMsg} (Termal Yalıtım: %{_lastThermalState.SealFactor01 * 100f:0})";
                        return true;
                    }
                    if (rigidTimberBridge.TryApplyInteriorWallPlasterAimed(
                            playerPos, rOrigin, rFwd, 5.2f, hasTrowel: true,
                            (byte)WallPlasterStage.LimeWashedPlaster, out int appliedLime, out string limeMsg))
                    {
                        if (appliedLime > 0 && !isCreativeMode)
                            holster.InventoryUi.TryConsumeActiveHotbarSlot(1);
                        RecomputeThermalState(rigidTimberBridge, playerPos);
                        feedback = appliedLime > 0
                            ? $"{limeMsg} (Termal Yalıtım: %{_lastThermalState.SealFactor01 * 100f:0})"
                            : limeMsg;
                        return true;
                    }
                }
            }

            // 0.9) Yontem 3: Yakin acik Ucgen Dal Orgu Kalkan varsa 4x Kil Topagi + 2x Bitki Lifi ile [E] Siva & Kirec Badana uygula!
            if (!prioritizeStation && !shiftHeld && rigidTimberBridge != null && rigidTimberBridge.HasWattleGablePendingDaubNear(playerPos, 6.2f))
            {
                var wattleCost = Stratocraft.Physics.RigidTimber.GableRoofClosureMath.GetSurvivalCost(
                    Stratocraft.Physics.RigidTimber.GableClosureMethod.WattleAndDaubInfill);
                if (!isCreativeMode)
                {
                    int haveClay = holster.InventoryUi.CountItemInInventory(InventoryItemKind.ClayLump, 0, ignoreSubId: true);
                    int haveFiber = holster.InventoryUi.CountItemInInventory(InventoryItemKind.PlantFiber, 0, ignoreSubId: true);
                    if (haveClay < wattleCost.ClayLumpCount || haveFiber < wattleCost.FiberCount)
                    {
                        feedback = $"🧱 Üçgen Dal Örgü Kalkanı sıvamak için {wattleCost.ClayLumpCount}× Kil Topağı + {wattleCost.FiberCount}× Bitki Lifi gerekir! (Kil:{haveClay}/{wattleCost.ClayLumpCount}, Lif:{haveFiber}/{wattleCost.FiberCount})";
                        return true;
                    }
                    holster.InventoryUi.TryConsumeItemFromInventory(InventoryItemKind.ClayLump, 0, wattleCost.ClayLumpCount, miningCtrl, ignoreSubId: true);
                    holster.InventoryUi.TryConsumeItemFromInventory(InventoryItemKind.PlantFiber, 0, wattleCost.FiberCount, miningCtrl, ignoreSubId: true);
                }
                if (rigidTimberBridge.TryApplyClayDaubToGableNear(playerPos, 6.2f, null, out string daubMsg))
                {
                    _chinkedWallsCount = Mathf.Min(20, _chinkedWallsCount + 6);
                    RecomputeThermalState(rigidTimberBridge, playerPos);
                    feedback = $"{daubMsg} | İç Isı Farkı: +{_lastThermalState.IndoorTempDeltaC:F1}°C";
                    return true;
                }
            }

            // 1) Elde Kil veya Lif varken GERCEK 3B Chinking (derz yalitimi seridi) uygulama — yalnizca duvar kutugune dogrudan '+' ile bakiliyorsa ve baska bir ic mekan esyasi hedeflenmiyorsa!
            int aimedFixtureIdx = FindTargetedOrNearestFixture(playerPos, rOrigin, rFwd, 3.0f);
            if (!prioritizeStation && !shiftHeld && aimedFixtureIdx < 0 && !held.IsEmpty &&
                (held.Kind == InventoryItemKind.ClayLump || held.Kind == InventoryItemKind.PlantFiber) &&
                rigidTimberBridge != null &&
                rigidTimberBridge.TryRaycastAimedPiece(new Ray(rOrigin, rFwd), 3.6f, out _, out _))
            {
                int newlyChinked = rigidTimberBridge.ApplyVisualChinkingNear(playerPos, 5.5f, out int totalNear, out int chinkedNear);
                if (newlyChinked > 0)
                {
                    if (!isCreativeMode) holster.InventoryUi.TryConsumeActiveHotbarSlot(1);
                    _chinkedWallsCount = Mathf.Min(20, _chinkedWallsCount + Mathf.Max(4, newlyChinked));
                    RecomputeThermalState(rigidTimberBridge, playerPos);
                    feedback = $"🧱 3B Kütük Derz Yalıtımı (Chinking) sıvandı! Sızdırmazlık: %{_lastThermalState.SealFactor01 * 100f:0} | İç Isı Farkı: +{_lastThermalState.IndoorTempDeltaC:F1}°C" +
                               (_lastThermalState.IsEnclosedWarmRoom ? " (✅ SICAK KAPALI ODA AKTİF!)" : "");
                    return true;
                }
            }

            int idx = aimedFixtureIdx;
            if (idx < 0) return false;
            InteriorFixture fx = _fixtures[idx];

            switch (fx.Kind)
            {
                case InteriorFixtureKind.HingedDoor:
                case InteriorFixtureKind.WindowShutter:
                    if (fx.Kind == InteriorFixtureKind.WindowShutter && !shiftHeld && !held.IsEmpty &&
                        (held.Kind == InventoryItemKind.GlassPane || (held.Kind == InventoryItemKind.VoxelBlock && held.SubId == MaterialIdCatalog.LeadedGlassPane)) &&
                        fx.SourceSubId != 1)
                    {
                        if (!isCreativeMode) holster.InventoryUi.TryConsumeActiveHotbarSlot(1);
                        fx.SourceSubId = 1;
                        RebuildWindowShutterPanel(fx);
                        RecomputeThermalState(rigidTimberBridge, playerPos);
                        feedback = $"🪟 Pencereye KURŞUNLU CAM TAKILDI! Maksimum ışık ve %100 rüzgâr sızdırmazlığı (Yalıtım: %{_lastThermalState.SealFactor01 * 100f:0}).";
                        return true;
                    }
                    if (fx.Kind == InteriorFixtureKind.WindowShutter && !shiftHeld && !fx.HasOiledHidePane &&
                        fx.SourceSubId != 1 &&
                        !held.IsEmpty && held.Kind == InventoryItemKind.RawHide)
                    {
                        if (!isCreativeMode) holster.InventoryUi.TryConsumeActiveHotbarSlot(1);
                        fx.HasOiledHidePane = true;
                        RebuildWindowShutterPanel(fx);
                        RecomputeThermalState(rigidTimberBridge, playerPos);
                        feedback = $"📜 Pencere kasasına YAĞLI DERİ / PARŞÖMEN PERDE gerildi! Soğuk kesildi + gün ışığı girer (Yalıtım: %{_lastThermalState.SealFactor01 * 100f:0})";
                        return true;
                    }
                    if (shiftHeld)
                    {
                        if (fx.Kind == InteriorFixtureKind.HingedDoor)
                        {
                            EnsureCompositeDoorRecordInitialized(fx, rigidTimberBridge);
                            if (fx.DoorRecord.IsBrokenFree)
                            {
                                feedback = "💥 Kapı menteşesinden kopuk — sürgüsü kilitlenemez!";
                                return true;
                            }
                            if (Mathf.Abs(fx.DoorRecord.CurrentAngleRad) > 0.12f)
                            {
                                feedback = "🔒 Sürgüyü kullanmak için önce kapıyı tamamen kapatın!";
                                return true;
                            }
                            Quaternion doorYawQ = Quaternion.Euler(0f, fx.BaseYawDeg, 0f);
                            Vector3 doorRight = doorYawQ * Vector3.right;
                            Vector3 doorInward = doorYawQ * Vector3.forward;
                            float dw = fx.DoorWidthM > 0.3f ? fx.DoorWidthM : 1.48f;
                            Vector3 doorMid = fx.Position + doorRight * (dw * 0.5f) + Vector3.up * 1.0f;
                            if (rigidTimberBridge != null)
                            {
                                rigidTimberBridge.EvaluateRealCabinEnclosure(doorMid + doorInward * 1.1f, out _, out _, out bool posRoof, out int posDirs);
                                rigidTimberBridge.EvaluateRealCabinEnclosure(doorMid - doorInward * 1.1f, out _, out _, out bool negRoof, out int negDirs);
                                bool posInside = posRoof && posDirs >= 3;
                                bool negInside = negRoof && negDirs >= 3;
                                if (negInside && !posInside) doorInward = -doorInward;
                            }
                            Vector3 playerOffset = playerPos - doorMid;
                            playerOffset.y = 0f;
                            float signedPlaneDist = Vector3.Dot(playerOffset, doorInward);
                            float distSq = playerOffset.sqrMagnitude;
                            float inwardDot = distSq > 1e-4f ? Vector3.Dot(playerOffset / Mathf.Sqrt(distSq), doorInward) : 0f;
                            if (signedPlaneDist < 0.25f || inwardDot <= 0.15f)
                            {
                                feedback = "🔒 İç sürgü yalnızca kapının iç tarafından kilitlenip açılabilir! (Dışarıdan kırmak için balta/balyoz kullanın)";
                                return true;
                            }
                        }
                        else if (fx.Kind == InteriorFixtureKind.WindowShutter && fx.IsOpenOrLit)
                        {
                            feedback = "🔒 Sürgüyü kullanmak için önce kepengi kapatın!";
                            return true;
                        }
                        fx.IsBoltedLocked = !fx.IsBoltedLocked;
                        if (fx.Kind == InteriorFixtureKind.HingedDoor && fx.HasCompositeDoorRecord)
                        {
                            fx.DoorRecord.IsBolted = fx.IsBoltedLocked;
                            if (fx.DoorRecord.IsBolted && Mathf.Abs(fx.DoorRecord.CurrentAngleRad) <= 0.12f)
                            {
                                fx.DoorRecord.CurrentAngleRad = 0f;
                                fx.DoorRecord.AngularVelRadSec = 0f;
                                fx.DoorRecord.IsSleeping = true;
                                if (fx.PivotTr != null) fx.PivotTr.localRotation = Quaternion.identity;
                            }
                        }
                        feedback = fx.IsBoltedLocked ? "🔒 İç sürgü kilitlendi! (Sökmek için [K])" : "🔓 İç sürgü açıldı. (Sökmek için [K])";
                        return true;
                    }
                    if (fx.IsBoltedLocked || (fx.HasCompositeDoorRecord && fx.DoorRecord.IsBolted))
                    {
                        feedback = "🔒 Kapı/kepenk sürgülü! Açmak için önce [Shift+E] ile sürgüyü çekin (Sök: [K]).";
                        return true;
                    }
                    if (fx.Kind == InteriorFixtureKind.HingedDoor)
                    {
                        EnsureCompositeDoorRecordInitialized(fx, rigidTimberBridge);
                        if (fx.DoorRecord.IsBrokenFree)
                        {
                            feedback = "💥 Bu bileşik kapı menteşesinden kopmuş ve yerde yatıyor ([K] ile kaldırıp sağlam söveye takabilirsiniz).";
                            return true;
                        }
                        bool currentlyOpen = fx.DoorTargetActive
                            ? fx.DoorTargetAngleRad > 0.35f
                            : Mathf.Abs(fx.DoorRecord.CurrentAngleRad) > 0.35f;
                        fx.IsOpenOrLit = !currentlyOpen;
                        fx.DoorTargetAngleRad = fx.IsOpenOrLit ? 1.5708f : 0f; // Tek yon: 0° kapali <-> 90° acik
                        fx.DoorTargetActive = true;
                        fx.DoorPushTimerSec = 2.6f;
                        fx.DoorRecord.MinAngleRad = 0f;
                        fx.DoorRecord.MaxAngleRad = 1.5708f;
                        fx.DoorRecord.IsSleeping = false;
                        MarkFixturesDirty();
                        RecomputeThermalState(rigidTimberBridge, playerPos);
                        feedback = fx.IsOpenOrLit
                            ? $"🚪 Bileşik Kapı ({fx.DoorRecord.MassKg:F0} kg) açılıyor (0°→90°) | [K] Sök"
                            : $"🚪 Bileşik Kapı ({fx.DoorRecord.MassKg:F0} kg) kapatılıyor (90°→0°) | [K] Sök";
                        return true;
                    }
                    fx.IsOpenOrLit = !fx.IsOpenOrLit;
                    if (fx.PivotTr != null)
                    {
                        fx.PivotTr.localRotation = Quaternion.Euler(0f, fx.IsOpenOrLit ? -90f : 0f, 0f);
                    }
                    MarkFixturesDirty();
                    RecomputeThermalState(rigidTimberBridge, playerPos);
                    feedback = fx.IsOpenOrLit
                        ? $"🪟 Kepenk açıldı (Oda yalıtımı: %{_lastThermalState.SealFactor01 * 100f:0} | Sök: [K])."
                        : $"🪟 Kepenk kapatıldı (Oda yalıtımı: %{_lastThermalState.SealFactor01 * 100f:0} | Sök: [K]).";
                    return true;

                case InteriorFixtureKind.StoneFireplaceWithChimney:
                {
                    if (fx.BuildStage < 3)
                    {
                        if (!isCreativeMode)
                        {
                            var ui = holster.InventoryUi;
                            int stones = ui.CountItemInInventory(InventoryItemKind.RoughStoneChunk, 0, ignoreSubId: true)
                                       + ui.CountItemInInventory(InventoryItemKind.VoxelBlock, MaterialIdCatalog.Stone);
                            int mortar = ui.CountItemInInventory(InventoryItemKind.CobMudBall, 0, ignoreSubId: true)
                                       + ui.CountItemInInventory(InventoryItemKind.ClayLump, 0, ignoreSubId: true);
                            if (stones < 4 || mortar < 1)
                            {
                                feedback = $"🔥 Şömine İnşası (Aşama {fx.BuildStage}/3) — İlerletmek için 4× Taş ({stones}/4) + 1× Kil/Harç ({mortar}/1) gerekir!";
                                return true;
                            }
                            TryConsumeCombined(ui, InventoryItemKind.RoughStoneChunk, InventoryItemKind.VoxelBlock, 4, miningCtrl);
                            TryConsumeCombined(ui, InventoryItemKind.CobMudBall, InventoryItemKind.ClayLump, 1, miningCtrl);
                        }
                        fx.BuildStage++;
                        if (fx.BuildStage >= 3)
                        {
                            fx.HasChimney = true;
                            MarkFixturesDirty();
                        }
                        RebuildFireplaceMesh(fx);
                        RecomputeThermalState(rigidTimberBridge, playerPos);
                        feedback = fx.BuildStage >= 3
                            ? "🔥 [Aşama 3/3 TAMAMLANDI] Taş Şömine ve Çatı Üstü Baca kuruldu! Artık [E] ile ateş yakabilirsiniz."
                            : $"🔥 [Aşama {fx.BuildStage}/3] Ocak Kemeri ve Davlumbaz örüldü! Bacayı çıkarmak için tekrar 4× Taş + 1× Harç ile [E] bas.";
                        return true;
                    }

                    if (!shiftHeld && !held.IsEmpty && (held.Kind == InventoryItemKind.SplitFirewood || held.Kind == InventoryItemKind.Stick))
                    {
                        bool hasDryWoodBonus = HasNearbyDryFirewoodRack(fx.Position, 4.2f);
                        float baseGain = held.Kind == InventoryItemKind.SplitFirewood ? 600f : 200f;
                        float gainSec = hasDryWoodBonus ? baseGain * 1.40f : baseGain;
                        if (!isCreativeMode) holster.InventoryUi.TryConsumeActiveHotbarSlot(1);
                        fx.FuelRemainingSec = Mathf.Min(3600f, fx.FuelRemainingSec + gainSec);
                        feedback = hasDryWoodBonus
                            ? $"🪵 Kuru Odun eklendi (+%40 Kuruluk Bonusu: +{gainSec / 60f:0.0} dk -> Kalan: {fx.FuelRemainingSec / 60f:0.0} dk | Az Duman)!"
                            : $"🪵 Yakıt eklendi (+{gainSec / 60f:0.0} dk -> Kalan: {fx.FuelRemainingSec / 60f:0.0} dk)!";
                        return true;
                    }

                    if (!fx.IsOpenOrLit && fx.FuelRemainingSec <= 1f && !isCreativeMode)
                    {
                        feedback = "🔥 Şöminede yakıt tükendi! Elinde Yarma Odun veya Dal tutarken [E] ile odun at.";
                        return true;
                    }

                    fx.IsOpenOrLit = !fx.IsOpenOrLit;
                    if (fx.IsOpenOrLit && fx.Combustion.Oxygen01 <= 0.20f) fx.Combustion.Oxygen01 = 1.0f;
                    if (fx.PointLight != null) fx.PointLight.enabled = fx.IsOpenOrLit;
                    if (fx.FlameGo != null) fx.FlameGo.SetActive(fx.IsOpenOrLit);
                    RecomputeThermalState(rigidTimberBridge, playerPos);
                    feedback = fx.IsOpenOrLit
                        ? $"🔥 Taş şömine yakıldı! (Kalan Yakıt: {fx.FuelRemainingSec / 60f:0.0} dk | İç Isı: +{_lastThermalState.IndoorTempDeltaC:F1}°C | Yalıtım: %{_lastThermalState.SealFactor01 * 100f:0})" +
                          (_lastThermalState.IsEnclosedWarmRoom ? " (✅ SICAK KAPALI ODA!)" : "")
                        : "💨 Taş şömine söndürüldü. (Sökmek için [K])";
                    return true;
                }

                case InteriorFixtureKind.WoodBed:
                    if (bedSpawnService != null)
                    {
                        bedSpawnService.SetInteriorWoodBedSpawnPoint(fx.Id, new SysVec3(fx.Position.x, fx.Position.y, fx.Position.z));
                    }
                    feedback = $"🛏️ Gerçek Yeniden Doğma Noktası ({fx.Position.x:F1}, {fx.Position.y:F1}, {fx.Position.z:F1}) kaydedildi! Yataksız/yıkılırsa merkeze dönersiniz. (Sök: [K])";
                    return true;

                case InteriorFixtureKind.SawhorseBench:
                {
                    if (!shiftHeld && holster.IsCarryingRoundLog && !fx.HasMountedPhysicalLog)
                    {
                        float logLen = Mathf.Clamp(holster.ShoulderLogExactLengthM, TimberCrossSectionPlanner.MinBoardLengthM, 18.0f);
                        if (!TimberCrossSectionPlanner.ValidateLogLengthForBench(logLen, hasSawmillExtensionCarriage: false, out string lenReject))
                        {
                            feedback = $"⛔ {lenReject}";
                            return true;
                        }
                        byte logMat = holster.ShoulderLogMaterialId != 0 ? holster.ShoulderLogMaterialId : MaterialIdCatalog.OakWood;
                        float baseD = Mathf.Clamp(holster.ShoulderLogDiameterM, WoodSpeciesPhysicsLut.MinCanonicalLogDiameterM, WoodSpeciesPhysicsLut.MaxCanonicalLogDiameterM);
                        float topD = TimberLogHarvestCatalog.ComputeTopDiameterM(baseD);
                        fx.HasMountedPhysicalLog = true;
                        fx.MountedLogLengthM = logLen;
                        fx.MountedLogBaseDiameterM = baseD;
                        fx.MountedLogTopDiameterM = topD;
                        fx.MountedLogMat = logMat;
                        fx.MountedLogSpecies = WoodSpeciesPhysicsLut.FromMaterialIdOrDefault(logMat, TimberWoodSpecies.Oak);
                        fx.MountedLogMoisture01 = 0.35f;
                        fx.SawCutProgress01 = 0f;
                        fx.WorkProgressStep = 0;
                        if (fx.WorkLogGo != null)
                        {
                            fx.WorkLogGo.SetActive(true);
                            float diamScale = Mathf.Clamp(baseD / 0.36f, 0.34f, 2.35f);
                            fx.WorkLogGo.transform.localScale = new Vector3(Mathf.Clamp(logLen / 1.85f, 0.45f, 3.4f), diamScale, diamScale);
                        }
                        holster.ClearCarriedShoulderLog();
                        TryGetSawhorseCrossSectionPreview(fx.Position, _sawhorsePackCentersScratch, out _, out _, out string previewSummary, 1.5f);
                        feedback = $"🪵 {logLen:F2}m Ø{baseD * 100f:0}cm {WoodSpeciesPhysicsLut.GetTurkishName(fx.MountedLogSpecies)} kütüğü Bıçkı Sehpasına yatırıldı! {previewSummary}";
                        return true;
                    }

                    if (shiftHeld)
                    {
                        if (fx.SawCutProgress01 > 0.01f)
                        {
                            feedback = $"⚠️ Kesim devam ederken (%{fx.SawCutProgress01 * 100f:0}) şablon değiştirilemez!";
                            return true;
                        }
                        int nextPreset = ((int)fx.SelectedSectionPreset + 1) % TimberCrossSectionPlanner.PresetCount;
                        fx.SelectedSectionPreset = (TimberSectionPreset)nextPreset;
                        fx.UseFreeSectionDimensions = false;
                        fx.SelectedRecipeIdx = nextPreset;
                        TimberBoardSpec nextSpec = ResolveSawhorseBoardSpec(fx);
                        string prevHint = fx.HasMountedPhysicalLog && TryGetSawhorseCrossSectionPreview(fx.Position, _sawhorsePackCentersScratch, out _, out _, out string ps, 1.5f)
                            ? $" | {ps}"
                            : string.Empty;
                        feedback = $"🪚 Kesit Şablonu [{nextPreset + 1}/6]: {nextSpec.WidthM * 100f:0.#}×{nextSpec.ThicknessM * 100f:0.#} cm{prevHint}";
                        return true;
                    }

                    // Faz U3 (KN-07): SplitFirewood reddi — gerçek tomruk/kütük olmadan kesim yapılamaz!
                    if (!fx.HasMountedPhysicalLog)
                    {
                        if (!held.IsEmpty && held.Kind == InventoryItemKind.SplitFirewood)
                        {
                            TimberCrossSectionPlanner.ValidateMillingSourceItem(CanonicalInventoryItemIds.SplitFirewood, out string fwReject, emitLog: true);
                            feedback = $"⛔ {fwReject}";
                            return true;
                        }
                        if (!isCreativeMode)
                        {
                            feedback = "🪵 Bıçkı Sehpası boş! Yakacak odundan kalas biçilmez — omzunda gerçek kütük getirip [E] ile sehpaya yatır (Kapı/Mobilya montajı için: Marangozluk Montaj Tezgâhı).";
                            return true;
                        }
                        // [F4] Yaratici mod hizli test kutugu yatirma
                        fx.HasMountedPhysicalLog = true;
                        fx.MountedLogLengthM = 4.0f;
                        fx.MountedLogBaseDiameterM = 0.36f;
                        fx.MountedLogTopDiameterM = TimberLogHarvestCatalog.ComputeTopDiameterM(0.36f);
                        fx.MountedLogSpecies = TimberWoodSpecies.Pine;
                        fx.MountedLogMat = MaterialIdCatalog.PineWood;
                        fx.MountedLogMoisture01 = 0.25f;
                        fx.SawCutProgress01 = 0f;
                    }

                    var ui = holster.InventoryUi;
                    bool hasHandSaw = ui.CountItemInInventory(InventoryItemKind.ToolHandSaw, 0, ignoreSubId: true) >= 1;
                    bool hasAdzeOrAxe = ui.CountItemInInventory(InventoryItemKind.ToolAdze, 0, ignoreSubId: true) >= 1 ||
                                        ui.CountItemInInventory(InventoryItemKind.ToolAxe, 0, ignoreSubId: true) >= 1;
                    if (!isCreativeMode && !hasHandSaw && !hasAdzeOrAxe)
                    {
                        feedback = "🪓 Kütüğü biçmek/yarmak için elinde veya çantanda Çerçeve Testere, Geniş Balta veya Froe/Balta gerekir!";
                        return true;
                    }

                    fx.SelectedMillingTier = hasHandSaw
                        ? TimberMillingTier.FrameSaw
                        : (fx.SelectedSectionPreset >= TimberSectionPreset.Post10x10Cm ? TimberMillingTier.Hew : TimberMillingTier.Rive);

                    TimberBoardSpec millSpec = ResolveSawhorseBoardSpec(fx);
                    float dMin = TimberCrossSectionPlanner.ResolveEffectiveMinDiameter(fx.MountedLogBaseDiameterM, fx.MountedLogTopDiameterM);
                    TimberMillingPlanResult plan = TimberCrossSectionPlanner.PlanMilling(
                        in millSpec,
                        dMin,
                        fx.MountedLogLengthM,
                        _sawhorsePackCentersScratch,
                        emitLog: true);

                    if (!plan.IsGeometricallyValid)
                    {
                        feedback = $"🔴 SIĞMIYOR! Ømin={dMin * 100f:0.#}cm kütüğe {millSpec.WidthM * 100f:0.#}×{millSpec.ThicknessM * 100f:0.#}cm kesit sığmaz (Köşegen > 0.90·D_min)! [Shift+E] ile daha uygun kesit seçin.";
                        return true;
                    }

                    // Kesim ilerlemesi ağaç sertliğine göre kademeli akar ve yarım kalsa bile kütük üzerinde kalıcı saklanır (U2-2)!
                    WoodSpeciesSpec spSpec = WoodSpeciesPhysicsLut.Get(fx.MountedLogSpecies);
                    float hardnessFactor = Mathf.Clamp(spSpec.DryDensityKgPerM3 / 520f, 0.70f, 2.20f);
                    float stepGain = isCreativeMode ? 1.0f : Mathf.Clamp(0.55f / hardnessFactor, 0.22f, 0.55f);
                    fx.SawCutProgress01 = Mathf.Clamp01(fx.SawCutProgress01 + stepGain);
                    if (fx.SawCutProgress01 < 0.999f)
                    {
                        feedback = $"🪚 [{fx.SelectedMillingTier}] {WoodSpeciesPhysicsLut.GetTurkishName(fx.MountedLogSpecies)} kesiliyor: %{fx.SawCutProgress01 * 100f:0} ({millSpec.WidthM * 100f:0.#}×{millSpec.ThicknessM * 100f:0.#}cm → {plan.TotalBoards}× Tahta) | Devam: [E]";
                        return true;
                    }

                    // Kesim tamamlandi -> SIFIR cebe TimberPlank! Cikti en yakin TimberStack paletine veya fiziksel zemine duser!
                    byte boardMatId = fx.MountedLogMat != 0 ? fx.MountedLogMat : WoodSpeciesPhysicsLut.ToMaterialId(fx.MountedLogSpecies);
                    fx.HasMountedPhysicalLog = false;
                    fx.SawCutProgress01 = 0f;
                    fx.WorkProgressStep = 0;
                    if (fx.WorkLogGo != null) fx.WorkLogGo.SetActive(false);

                    int depositedToPile = DepositMilledBoardsToPileOrGround(
                        fx.Position,
                        rFwd,
                        in millSpec,
                        boardMatId,
                        plan.TotalBoards,
                        collapseBridge,
                        out int spawnedOnGround);

                    if (plan.OffcutFirewoodCount > 0)
                        ui.TryAddHarvestedWorldItem(InventoryItemKind.SplitFirewood, boardMatId, plan.OffcutFirewoodCount, miningCtrl);
                    if (plan.SawdustUnits > 0)
                        ui.TryAddHarvestedWorldItem(InventoryItemKind.PlantFiber, 0, plan.SawdustUnits, miningCtrl);

                    feedback = $"🪚 [{fx.SelectedMillingTier}] KESİM TAMAMLANDI! {plan.TotalBoards}× {millSpec.WidthM * 100f:0.#}×{millSpec.ThicknessM * 100f:0.#}cm × {millSpec.LengthM:F2}m {WoodSpeciesPhysicsLut.GetTurkishName(millSpec.Species)} ({depositedToPile} palete, {spawnedOnGround} çıkış rafına) + {plan.ReusableFlitchCount}× Kapak + {plan.OffcutFirewoodCount}× Yonga!";
                    return true;
                }

                case InteriorFixtureKind.CarpentryAssemblyBench:
                case InteriorFixtureKind.BlacksmithWeldingBench:
                {
                    fx.AssemblyBench ??= new CompositeAssemblyBench(
                        fx.Id,
                        fx.Kind == InteriorFixtureKind.BlacksmithWeldingBench
                            ? AssemblyBenchKind.BlacksmithWeldingBench
                            : AssemblyBenchKind.CarpentryAssemblyBench);

                    if (shiftHeld)
                    {
                        bool nextExt = !fx.AssemblyBench.HasExtensionRail;
                        fx.AssemblyBench.SetExtensionRail(nextExt);
                        feedback = nextExt
                            ? $"🔧 Uzatma Kızağı takıldı! Yeni tabla boyu: {fx.AssemblyBench.EffectiveTableLengthM:F2}m × {fx.AssemblyBench.EffectiveTableWidthM:F2}m."
                            : $"🔧 Uzatma Kızağı çıkarıldı ({fx.AssemblyBench.EffectiveTableLengthM:F2}m × {fx.AssemblyBench.EffectiveTableWidthM:F2}m).";
                        return true;
                    }

                    if (fx.AssemblyBench.IsReadyToFinalize())
                    {
                        if (TryFinalizeAssemblyBench(fx.Id, out FinalizedCompositeObject finalized, out string finMsg, clearBenchOnSuccess: true))
                        {
                            feedback = finMsg + $" (Toplam: {finalized.TotalMassKg:F1} kg, I_y={finalized.InertiaYKgM2:F2} kg·m², Z-Kuşak={(finalized.HasZBrace ? "Var" : "Yok")})";
                            return true;
                        }
                    }

                    bool hasHammer = isCreativeMode
                        || holster.InventoryUi.CountItemInInventory(InventoryItemKind.ToolStoneHammer, 0, ignoreSubId: true) >= 1
                        || holster.InventoryUi.CountItemInInventory(InventoryItemKind.ToolAxe, 0, ignoreSubId: true) >= 1;
                    if (fx.AssemblyBench.OccupiedPartCount > 0 && hasHammer)
                    {
                        AssemblyFastenerKind fastKind = fx.Kind == InteriorFixtureKind.BlacksmithWeldingBench
                            ? AssemblyFastenerKind.IronRivet
                            : (holster.InventoryUi.CountItemInInventory(InventoryItemKind.WroughtIronNail, 0, ignoreSubId: true) > 0
                                ? AssemblyFastenerKind.WroughtIronNail
                                : AssemblyFastenerKind.WoodenDowelPeg);
                        if (StepHoldFastenAssemblyBench(fx.Id, playerNetId: 1, fastKind, CompositeAssemblyBenchCore.SecondsPerFastenerHold, hasHammer, out string fastMsg))
                        {
                            feedback = fastMsg;
                            return true;
                        }
                    }

                    feedback = fx.Kind == InteriorFixtureKind.BlacksmithWeldingBench
                        ? $"⚒️ Demirci / Kaynak Tezgâhı ({fx.AssemblyBench.EffectiveTableLengthM:F2}×{fx.AssemblyBench.EffectiveTableWidthM:F2}m | Parçalar: {fx.AssemblyBench.OccupiedPartCount}/{fx.AssemblyBench.Capacity}) — Levha/profil ekleyin, çekiçle perçinleyin/kaynatın | [Shift+E] Uzatma | [K] Sök"
                        : $"🪚 Marangozluk Montaj Tezgâhı ({fx.AssemblyBench.EffectiveTableLengthM:F2}×{fx.AssemblyBench.EffectiveTableWidthM:F2}m | Parçalar: {fx.AssemblyBench.OccupiedPartCount}/{fx.AssemblyBench.Capacity}) — Gerçek kesitli tahta dizip çivileyin/kavelalayın | [Shift+E] 3.2m Uzatma | [K] Sök";
                    return true;
                }

                case InteriorFixtureKind.StorageChest:
                    fx.StoredSlots ??= new VisualInventorySlot[16];
                    fx.IsOpenOrLit = !fx.IsOpenOrLit;
                    if (fx.PivotTr != null)
                    {
                        fx.PivotTr.localRotation = Quaternion.Euler(fx.IsOpenOrLit ? -82f : 0f, 0f, 0f);
                    }
                    if (fx.IsOpenOrLit)
                    {
                        holster.InventoryUi.OpenStorageChest(fx.StoredSlots, "📦 Ahşap Eşya Sandığı (16 Yuva)");
                        feedback = "📦 Ahşap Eşya Sandığı açıldı (16 yuva — [Sol Tık] Al, [Sağ Tık] Koy, [ESC] Kapat)!";
                    }
                    else
                    {
                        holster.InventoryUi.CloseStorageChest();
                        feedback = "📦 Ahşap Eşya Sandığı kapatıldı. (Sökmek için [K])";
                    }
                    return true;

                case InteriorFixtureKind.TableAndBench:
                    fx.IsOpenOrLit = !fx.IsOpenOrLit;
                    feedback = "🪑 Masa & Bank üzerinde dinlendiniz (+Konfor & Stamina yenilenmesi)!";
                    return true;

                case InteriorFixtureKind.WallTorchSconce:
                    fx.IsOpenOrLit = !fx.IsOpenOrLit;
                    if (fx.PointLight != null) fx.PointLight.enabled = fx.IsOpenOrLit;
                    feedback = fx.IsOpenOrLit ? "🔥 Duvar meşalesi yakıldı!" : "💨 Duvar meşalesi söndürüldü.";
                    return true;

                case InteriorFixtureKind.MortarMixingTrough:
                {
                    if (!shiftHeld && !held.IsEmpty)
                    {
                        if (held.Kind == InventoryItemKind.ToolFluidBucket && held.SubId == 1)
                        {
                            if (!isCreativeMode)
                            {
                                var bSlot = held;
                                bSlot.SubId = 0;
                                bSlot.Durability01 = 0f;
                                holster.InventoryUi.HotbarSlots[holster.InventoryUi.SelectedHotbarIndex] = bSlot;
                            }
                            fx.WaterLiters = Mathf.Min(12f, fx.WaterLiters + 8f);
                            feedback = $"💧 Su kovası Harç Teknesine boşaltıldı (+8.0 L -> {fx.WaterLiters:0.0}/12.0 L)!";
                            return true;
                        }
                        if (held.Kind == InventoryItemKind.ToolFluidFlask && held.SubId == 1)
                        {
                            if (!isCreativeMode)
                            {
                                var fSlot = held;
                                float rem = (fSlot.Durability01 <= 0.01f ? 1f : fSlot.Durability01) - 0.25f;
                                if (rem <= 0.02f) { fSlot.SubId = 0; fSlot.Durability01 = 1f; }
                                else fSlot.Durability01 = rem;
                                holster.InventoryUi.HotbarSlots[holster.InventoryUi.SelectedHotbarIndex] = fSlot;
                            }
                            fx.WaterLiters = Mathf.Min(12f, fx.WaterLiters + 2f);
                            feedback = $"💧 Mataradan Harç Teknesine +2.0 L su döküldü ({fx.WaterLiters:0.0}/12.0 L)!";
                            return true;
                        }
                    }

                    // Yakin (<= 3.0m) su dolu Yagmur Ficisindan tek tikla su cekebilme kolayligi
                    if (!isCreativeMode && fx.WaterLiters < 1.0f)
                    {
                        for (int bIdx = 0; bIdx < _fixtures.Count; bIdx++)
                        {
                            var bf = _fixtures[bIdx];
                            if (bf.Kind == InteriorFixtureKind.RainWaterBarrel &&
                                bf.DrynessOrFill01 >= 0.15f &&
                                (bf.Position - fx.Position).sqrMagnitude <= 9.0f)
                            {
                                bf.DrynessOrFill01 = Mathf.Max(0f, bf.DrynessOrFill01 - 0.15f);
                                fx.WaterLiters = Mathf.Min(12f, fx.WaterLiters + 3.0f);
                                break;
                            }
                        }
                    }

                    if (!isCreativeMode && fx.WaterLiters < 1.0f)
                    {
                        feedback = $"🥣 Harç Teknesinde su yok ({fx.WaterLiters:0.0}/12.0 L)! Su Kovası veya Su Matarası ile [E] su dök ya da Yağmur Fıçısı yakınına kur.";
                        return true;
                    }

                    if (shiftHeld)
                    {
                        bool holdingLime = !held.IsEmpty &&
                            (held.Kind == InventoryItemKind.QuicklimePowder ||
                             held.Kind == InventoryItemKind.LimestoneChunk ||
                             (held.Kind == InventoryItemKind.RoughStoneChunk && held.SubId == MaterialIdCatalog.Limestone));
                        if (holdingLime || fx.SelectedRecipeIdx == 5)
                        {
                            if (!isCreativeMode)
                            {
                                int haveQ = holster.InventoryUi.CountItemInInventory(InventoryItemKind.QuicklimePowder, 0, ignoreSubId: true)
                                          + holster.InventoryUi.CountItemInInventory(InventoryItemKind.LimestoneChunk, 0, ignoreSubId: true);
                                if (haveQ < 1)
                                {
                                    feedback = "🪣 Kireç söndürme için en az 1× Sönmemiş Kireç (QuicklimePowder) veya Kireçtaşı gerekir!";
                                    return true;
                                }
                                if (!TryConsumeCombined(holster.InventoryUi, InventoryItemKind.QuicklimePowder, InventoryItemKind.LimestoneChunk, 1, miningCtrl))
                                    return true;
                                fx.WaterLiters = Mathf.Max(0f, fx.WaterLiters - 1.0f);
                            }
                            holster.InventoryUi.TryAddHarvestedWorldItem(InventoryItemKind.SlakedLimePaste, 0, 2, miningCtrl);
                            feedback = $"🪣 Harç Teknesinde söndürüldü (-1.0 L Su -> {fx.WaterLiters:0.0}/12 L): +2× Sönmüş Kireç Macunu! ([E] + Kum = Kireç Harcı | Tuğla Elde [E] = Horasan)";
                            return true;
                        }

                        fx.SelectedRecipeIdx = (fx.SelectedRecipeIdx + 1) % 6;
                        string modeName = GetMortarTroughModeName(fx.SelectedRecipeIdx);
                        feedback = $"🔄 Harç Teknesi Modu [{fx.SelectedRecipeIdx + 1}/6]: {modeName} ([E] ile karıştır)";
                        return true;
                    }

                    if (fx.SelectedRecipeIdx == 5)
                    {
                        if (!isCreativeMode)
                        {
                            int haveQ = holster.InventoryUi.CountItemInInventory(InventoryItemKind.QuicklimePowder, 0, ignoreSubId: true)
                                      + holster.InventoryUi.CountItemInInventory(InventoryItemKind.LimestoneChunk, 0, ignoreSubId: true);
                            if (haveQ < 1)
                            {
                                feedback = "🪣 Kireç söndürme için en az 1× Sönmemiş Kireç (QuicklimePowder) veya Kireçtaşı gerekir!";
                                return true;
                            }
                            if (!TryConsumeCombined(holster.InventoryUi, InventoryItemKind.QuicklimePowder, InventoryItemKind.LimestoneChunk, 1, miningCtrl))
                                return true;
                            fx.WaterLiters = Mathf.Max(0f, fx.WaterLiters - 1.0f);
                        }
                        holster.InventoryUi.TryAddHarvestedWorldItem(InventoryItemKind.SlakedLimePaste, 0, 2, miningCtrl);
                        feedback = $"🪣 Harç Teknesinde söndürüldü (-1.0 L Su -> {fx.WaterLiters:0.0}/12 L): +2× Sönmüş Kireç Macunu!";
                        return true;
                    }

                    bool holdingPortlandCement = !held.IsEmpty && held.Kind == InventoryItemKind.PortlandCementBag;
                    bool holdingConcreteAggregate = !held.IsEmpty &&
                        (held.Kind == InventoryItemKind.RoughStoneChunk ||
                         (held.Kind == InventoryItemKind.VoxelBlock &&
                          (held.SubId == MaterialIdCatalog.CrushedLimeAggregate ||
                           held.SubId == MaterialIdCatalog.Gravel ||
                           held.SubId == MaterialIdCatalog.Cobblestone)));
                    bool holdingHorasanBrick = !held.IsEmpty &&
                        (held.Kind == InventoryItemKind.FiredBrick ||
                         (held.Kind == InventoryItemKind.VoxelBlock && held.SubId == MaterialIdCatalog.FiredClayBrick));
                    bool holdingMortarBucketMix = !held.IsEmpty &&
                        (held.Kind == InventoryItemKind.SlakedLimePaste ||
                         held.Kind == InventoryItemKind.SandPile ||
                         (held.Kind == InventoryItemKind.ToolFluidBucket && held.SubId == 0));
                    bool holdingCobMix = !held.IsEmpty &&
                        (held.Kind == InventoryItemKind.ClayLump ||
                         held.Kind == InventoryItemKind.LooseDirtClod ||
                         held.Kind == InventoryItemKind.PlantFiber ||
                         held.Kind == InventoryItemKind.LeafPile);

                    int haveCement = holster.InventoryUi.CountItemInInventory(InventoryItemKind.PortlandCementBag, 0);
                    int haveClinker = holster.InventoryUi.CountItemInInventory(InventoryItemKind.PortlandCementBag, 1);
                    int haveTotalCement = haveCement + haveClinker;
                    int haveAgg = holster.InventoryUi.CountItemInInventory(InventoryItemKind.VoxelBlock, MaterialIdCatalog.CrushedLimeAggregate)
                                + holster.InventoryUi.CountItemInInventory(InventoryItemKind.RoughStoneChunk, 0, ignoreSubId: true)
                                + holster.InventoryUi.CountItemInInventory(InventoryItemKind.VoxelBlock, MaterialIdCatalog.Gravel)
                                + holster.InventoryUi.CountItemInInventory(InventoryItemKind.VoxelBlock, MaterialIdCatalog.Cobblestone);
                    int haveSlaked = holster.InventoryUi.CountItemInInventory(InventoryItemKind.SlakedLimePaste, 0, ignoreSubId: true);
                    int haveSand = holster.InventoryUi.CountItemInInventory(InventoryItemKind.SandPile, 0, ignoreSubId: true);
                    int haveBrick = holster.InventoryUi.CountItemInInventory(InventoryItemKind.FiredBrick, 0, ignoreSubId: true)
                                  + holster.InventoryUi.CountItemInInventory(InventoryItemKind.VoxelBlock, MaterialIdCatalog.FiredClayBrick);
                    int haveClay = holster.InventoryUi.CountItemInInventory(InventoryItemKind.ClayLump, 0, ignoreSubId: true)
                                 + holster.InventoryUi.CountItemInInventory(InventoryItemKind.LooseDirtClod, 0, ignoreSubId: true);
                    int haveFib = holster.InventoryUi.CountItemInInventory(InventoryItemKind.PlantFiber, 0, ignoreSubId: true)
                                + holster.InventoryUi.CountItemInInventory(InventoryItemKind.LeafPile, 0, ignoreSubId: true);

                    bool craftFreshConcrete = fx.SelectedRecipeIdx == 1 ||
                                              (fx.SelectedRecipeIdx == 0 &&
                                               (holdingPortlandCement ||
                                                (holdingConcreteAggregate && haveTotalCement >= 1) ||
                                                (!holdingCobMix && !holdingMortarBucketMix && !holdingHorasanBrick &&
                                                 haveTotalCement >= 1 && haveSand >= 1 && haveAgg >= 1)));
                    if (craftFreshConcrete)
                    {
                        if (!isCreativeMode)
                        {
                            if (haveTotalCement < 1 || haveSand < 1 || haveAgg < 1)
                            {
                                feedback = $"🧱 Taze Portland Betonu için 1× Çimento/Klinker ({haveTotalCement}/1) + 1× Kum ({haveSand}/1) + 1× Kaba Taş/Agrega ({haveAgg}/1) + 1.0 L Su gerekir!";
                                return true;
                            }
                            if (!holster.InventoryUi.TryConsumeItemFromInventory(InventoryItemKind.PortlandCementBag, 0, 1, miningCtrl) &&
                                !holster.InventoryUi.TryConsumeItemFromInventory(InventoryItemKind.PortlandCementBag, 1, 1, miningCtrl))
                            {
                                return true;
                            }
                            if (!holster.InventoryUi.TryConsumeItemFromInventory(InventoryItemKind.SandPile, 0, 1, miningCtrl, ignoreSubId: true))
                            {
                                return true;
                            }
                            if (!holster.InventoryUi.TryConsumeItemFromInventory(InventoryItemKind.VoxelBlock, MaterialIdCatalog.CrushedLimeAggregate, 1, miningCtrl) &&
                                !holster.InventoryUi.TryConsumeItemFromInventory(InventoryItemKind.RoughStoneChunk, 0, 1, miningCtrl, ignoreSubId: true) &&
                                !holster.InventoryUi.TryConsumeItemFromInventory(InventoryItemKind.VoxelBlock, MaterialIdCatalog.Gravel, 1, miningCtrl))
                            {
                                holster.InventoryUi.TryConsumeItemFromInventory(InventoryItemKind.VoxelBlock, MaterialIdCatalog.Cobblestone, 1, miningCtrl);
                            }
                            fx.WaterLiters = Mathf.Max(0f, fx.WaterLiters - 1.0f);
                        }
                        holster.InventoryUi.TryAddHarvestedWorldItem(InventoryItemKind.FreshConcreteBucket, 0, 4, miningCtrl);
                        feedback = $"🧱 Harç Teknesinde (-1.0 L Su -> {fx.WaterLiters:0.0}/12 L) karıldı: +4× Taze Portland Betonu Kovası! (Vibratörle %100 mukavemet | 90s kalıp / 300s dikme)";
                        return true;
                    }

                    bool craftHorasanMortar = fx.SelectedRecipeIdx == 2 ||
                                              (fx.SelectedRecipeIdx == 0 &&
                                               (holdingHorasanBrick ||
                                                (!holdingCobMix && !holdingMortarBucketMix && haveSlaked == 1 && haveSand >= 1 && haveBrick >= 1 && (haveClay < 2 || haveFib < 2))));
                    if (craftHorasanMortar)
                    {
                        if (!isCreativeMode)
                        {
                            if (haveSlaked < 1 || haveSand < 1 || haveBrick < 1)
                            {
                                feedback = $"🧱 Horasan Harcı için 1× Sönmüş Kireç ({haveSlaked}/1) + 1× Kum ({haveSand}/1) + 1× Pişmiş Tuğla ({haveBrick}/1) + 1.0 L Su gerekir!";
                                return true;
                            }
                            if (!holster.InventoryUi.TryConsumeItemFromInventory(InventoryItemKind.SlakedLimePaste, 0, 1, miningCtrl, ignoreSubId: true) ||
                                !holster.InventoryUi.TryConsumeItemFromInventory(InventoryItemKind.SandPile, 0, 1, miningCtrl, ignoreSubId: true))
                            {
                                return true;
                            }
                            if (!holster.InventoryUi.TryConsumeItemFromInventory(InventoryItemKind.FiredBrick, 0, 1, miningCtrl, ignoreSubId: true))
                            {
                                holster.InventoryUi.TryConsumeItemFromInventory(InventoryItemKind.VoxelBlock, MaterialIdCatalog.FiredClayBrick, 1, miningCtrl);
                            }
                            fx.WaterLiters = Mathf.Max(0f, fx.WaterLiters - 1.0f);
                        }
                        holster.InventoryUi.TryAddHarvestedWorldItem(InventoryItemKind.MortarBucket, 1, 2, miningCtrl);
                        feedback = $"🧱 Harç Teknesinde (-1.0 L Su -> {fx.WaterLiters:0.0}/12 L) karıldı: +2× Horasan Harcı Kovası (Su Geçirmez, 180s/450s)!";
                        return true;
                    }

                    bool craftLimeMortarBucket = fx.SelectedRecipeIdx == 3 ||
                                                 (fx.SelectedRecipeIdx == 0 &&
                                                  (holdingMortarBucketMix ||
                                                   (!holdingCobMix && haveSlaked >= 2 && haveSand >= 1 && (haveClay < 2 || haveFib < 2))));
                    if (craftLimeMortarBucket)
                    {
                        if (!isCreativeMode)
                        {
                            if (haveSlaked < 2 || haveSand < 1)
                            {
                                feedback = $"🪣 Kireç Harcı Kovası için 2× Sönmüş Kireç Macunu ({haveSlaked}/2) + 1× Kum ({haveSand}/1) + 1.0 L Su gerekir!";
                                return true;
                            }
                            if (!holster.InventoryUi.TryConsumeItemFromInventory(InventoryItemKind.SlakedLimePaste, 0, 2, miningCtrl, ignoreSubId: true) ||
                                !holster.InventoryUi.TryConsumeItemFromInventory(InventoryItemKind.SandPile, 0, 1, miningCtrl, ignoreSubId: true))
                            {
                                return true;
                            }
                            fx.WaterLiters = Mathf.Max(0f, fx.WaterLiters - 1.0f);
                        }
                        holster.InventoryUi.TryAddHarvestedWorldItem(InventoryItemKind.MortarBucket, 0, 2, miningCtrl);
                        feedback = $"🪣 Harç Teknesinde (-1.0 L Su -> {fx.WaterLiters:0.0}/12 L) karıldı: +2× Kireç Harcı Kovası!";
                        return true;
                    }

                    if (!isCreativeMode)
                    {
                        if (haveClay < 2 || haveFib < 2)
                        {
                            feedback = $"🥣 Harç Teknesi — Taze Beton: 1× Çimento ({haveTotalCement}/1) + 1× Kum ({haveSand}/1) + 1× Taş ({haveAgg}/1) | Kireç Harcı: 2× Macun ({haveSlaked}/2) + 1× Kum | Kil Sıva: 2× Kil ({haveClay}/2) + 2× Lif ({haveFib}/2) | [Shift+E]: Harç Modu / Kireç Söndür";
                            return true;
                        }
                        if (!TryConsumeCombined(holster.InventoryUi, InventoryItemKind.ClayLump, InventoryItemKind.LooseDirtClod, 2, miningCtrl) ||
                            !TryConsumeCombined(holster.InventoryUi, InventoryItemKind.PlantFiber, InventoryItemKind.LeafPile, 2, miningCtrl))
                        {
                            return true;
                        }
                        fx.WaterLiters = Mathf.Max(0f, fx.WaterLiters - 1.0f);
                    }
                    holster.InventoryUi.TryAddHarvestedWorldItem(InventoryItemKind.CobMudBall, 0, 3, miningCtrl);
                    feedback = $"🥣 Harç Teknesinde (-1.0 L Su -> {fx.WaterLiters:0.0}/12 L) yoğruldu: +3× Samanlı Kil Harcı! Duvara bakıp [E] sıva vur.";
                    return true;
                }

                case InteriorFixtureKind.FirewoodDryingRack:
                {
                    if (TryGetFirstFireplace(out var fpRef) && fpRef != null && fpRef.IsOpenOrLit && fx.DrynessOrFill01 >= 0.40f)
                    {
                        feedback = $"🪵 Şömine Yanı Odun Kurutma Rafı (Kuruluk: %{fx.DrynessOrFill01 * 100f:0}) — Kuru yakacak sayesinde şömine dumanı az, yanma süresi +%40 uzun!";
                    }
                    else
                    {
                        fx.DrynessOrFill01 = Mathf.Clamp01(fx.DrynessOrFill01 + 0.15f);
                        feedback = $"🪵 Odunlar havalandırılıp rafa dizildi (Kuruluk: %{fx.DrynessOrFill01 * 100f:0} | Şömine yanınca hızla kurur).";
                    }
                    return true;
                }

                case InteriorFixtureKind.HearthPotAndDryingPole:
                {
                    bool hasLitHeat = isCreativeMode;
                    if (!hasLitHeat)
                    {
                        for (int f = 0; f < _fixtures.Count; f++)
                        {
                            if (_fixtures[f].Kind == InteriorFixtureKind.StoneFireplaceWithChimney &&
                                _fixtures[f].IsOpenOrLit &&
                                (_fixtures[f].Position - fx.Position).sqrMagnitude <= 3.0f * 3.0f)
                            {
                                hasLitHeat = true;
                                break;
                            }
                        }
                    }
                    if (!hasLitHeat)
                    {
                        feedback = "🍲 Ocak Kazanı soğuk! Eti pişirmek veya tütsülemek için önce altındaki/yanındaki Taş Şömineyi yak.";
                        return true;
                    }
                    int rawMeat = holster.InventoryUi.CountItemInInventory(InventoryItemKind.FoodRawMeat, 0, ignoreSubId: true);
                    if (rawMeat >= 1 || isCreativeMode)
                    {
                        if (!isCreativeMode)
                            holster.InventoryUi.TryConsumeItemFromInventory(InventoryItemKind.FoodRawMeat, 0, 1, miningCtrl, ignoreSubId: true);
                        holster.InventoryUi.TryAddHarvestedWorldItem(InventoryItemKind.FoodCookedMeat, 0, 1, miningCtrl);
                        feedback = $"🍲 Yanan şömine üstündeki Ocak Kazanında pişirildi/tütsülendi: +1× Pişmiş Et!";
                    }
                    else
                    {
                        feedback = $"🍲 Ocak Kazanı & Sırık (Kurutma: %{fx.DrynessOrFill01 * 100f:0}) — Çantada Çiğ Et varsa [E] ile pişirip tütsüleyebilirsin.";
                    }
                    return true;
                }

                case InteriorFixtureKind.RainWaterBarrel:
                {
                    if (isRaining)
                    {
                        bool hasGutter = false, underEave = false, blocked = false;
                        rigidTimberBridge?.ClassifyRainBarrelRoofContext(fx.Position, out hasGutter, out underEave, out blocked);
                        if (!blocked)
                        {
                            fx.DrynessOrFill01 = Mathf.Clamp01(fx.DrynessOrFill01 + (hasGutter ? 0.35f : (underEave ? 0.20f : 0.12f)));
                        }
                    }

                    if (!held.IsEmpty && held.Kind == InventoryItemKind.ToolFluidBucket && held.SubId == 0 && (fx.DrynessOrFill01 >= 0.35f || isCreativeMode))
                    {
                        if (!isCreativeMode) fx.DrynessOrFill01 = Mathf.Max(0f, fx.DrynessOrFill01 - 0.35f);
                        var bSlot = held;
                        bSlot.SubId = 1;
                        bSlot.Durability01 = 1f;
                        holster.InventoryUi.HotbarSlots[holster.InventoryUi.SelectedHotbarIndex] = bSlot;
                        feedback = $"🛢️ Yağmur Fıçısından Tahta Kova tamamen dolduruldu! (Fıçı: %{fx.DrynessOrFill01 * 100f:0})";
                        return true;
                    }
                    if (!held.IsEmpty && held.Kind == InventoryItemKind.ToolFluidFlask && (fx.DrynessOrFill01 >= 0.15f || isCreativeMode))
                    {
                        if (!isCreativeMode) fx.DrynessOrFill01 = Mathf.Max(0f, fx.DrynessOrFill01 - 0.15f);
                        var fSlot = held;
                        fSlot.SubId = 1;
                        fSlot.Durability01 = 1f;
                        holster.InventoryUi.HotbarSlots[holster.InventoryUi.SelectedHotbarIndex] = fSlot;
                        feedback = $"🛢️ Yağmur Fıçısından Matara %100 dolduruldu! (Fıçı: %{fx.DrynessOrFill01 * 100f:0})";
                        return true;
                    }
                    if (fx.DrynessOrFill01 >= 0.20f || isCreativeMode)
                    {
                        if (!isCreativeMode) fx.DrynessOrFill01 = Mathf.Max(0f, fx.DrynessOrFill01 - 0.20f);
                        holster.InventoryUi.TryAddHarvestedWorldItem(InventoryItemKind.FoodCleanWater, 0, 1, miningCtrl);
                        feedback = $"🛢️ Yağmur Fıçısından +1× Temiz Su alındı! (Doluluk: %{fx.DrynessOrFill01 * 100f:0})";
                    }
                    else
                    {
                        feedback = $"🛢️ Yağmur Fıçısı boş (Doluluk: %{fx.DrynessOrFill01 * 100f:0}) — Saçak oluğu altında veya açık gökyüzünde yağmurda dolar.";
                    }
                    return true;
                }

                case InteriorFixtureKind.PantryShelfAndJars:
                {
                    fx.StoredSlots ??= new VisualInventorySlot[6];
                    if (!shiftHeld && !held.IsEmpty && IsPantryFoodKind(held.Kind))
                    {
                        if (TryDepositOneIntoSlots(fx.StoredSlots, in held, out int storedTotal))
                        {
                            if (!isCreativeMode) holster.InventoryUi.TryConsumeActiveHotbarSlot(1);
                            feedback = $"🏺 Kiler Rafına 1× {Stage1VisualHotbarAndInventoryUi.GetSlotDisplayName(in held)} konuldu (Raf Doluluğu: {storedTotal}/6).";
                            return true;
                        }
                        feedback = "🏺 Kiler Rafı dolu (6/6 yuva)! Almak için boş elle [E] bas.";
                        return true;
                    }
                    if (TryWithdrawLastFromSlots(fx.StoredSlots, out VisualInventorySlot taken))
                    {
                        holster.InventoryUi.TryAddHarvestedWorldItem(taken.Kind, taken.SubId, 1, miningCtrl, taken.ShapeDna);
                        feedback = $"🏺 Kiler Rafından 1× {Stage1VisualHotbarAndInventoryUi.GetSlotDisplayName(in taken)} alındı!";
                        return true;
                    }
                    feedback = "🏺 Kiler Rafı & Toprak Küpler (0/6 dolu): Elde yiyecek varken [E] ile sakla, boş elle al.";
                    return true;
                }

                case InteriorFixtureKind.WallToolAndWeaponRack:
                {
                    fx.StoredSlots ??= new VisualInventorySlot[4];
                    if (!shiftHeld && !held.IsEmpty && IsRackMountableToolOrWeapon(held.Kind))
                    {
                        if (TryDepositOneIntoSlots(fx.StoredSlots, in held, out int mountedCnt))
                        {
                            if (!isCreativeMode) holster.InventoryUi.TryConsumeActiveHotbarSlot(1);
                            RefreshWallToolRackVisuals(fx);
                            feedback = $"🪝 Duvar Askısına asıldı: {Stage1VisualHotbarAndInventoryUi.GetSlotDisplayName(in held)} ({mountedCnt}/4 kanca dolu)!";
                            return true;
                        }
                        feedback = "🪝 Duvar Alet Askısı dolu (4/4)! Geri almak için boş elle [E] bas.";
                        return true;
                    }
                    if (TryWithdrawLastFromSlots(fx.StoredSlots, out VisualInventorySlot pulled))
                    {
                        holster.InventoryUi.TryAddHarvestedWorldItem(pulled.Kind, pulled.SubId, 1, miningCtrl, pulled.ShapeDna);
                        RefreshWallToolRackVisuals(fx);
                        feedback = $"🪝 Duvar Askısından geri alındı: {Stage1VisualHotbarAndInventoryUi.GetSlotDisplayName(in pulled)}!";
                        return true;
                    }
                    feedback = "🪝 Duvar Alet & Silah Askısı (0/4): Elde balta/kazma/testere/keser/kılıç varken [E] ile duvara as!";
                    return true;
                }

                case InteriorFixtureKind.WovenRugAndHideMat:
                    feedback = "🧶 Hasır & Post Zemin Halısı: Ayak altındaki zemin soğuğunu keser ve ısı yalıtımını artırır.";
                    return true;

                case InteriorFixtureKind.RootCellarTrapdoor:
                {
                    fx.StoredSlots ??= new VisualInventorySlot[8];
                    if (!shiftHeld && !held.IsEmpty && IsPantryFoodKind(held.Kind))
                    {
                        if (TryDepositOneIntoSlots(fx.StoredSlots, in held, out int cellarCnt))
                        {
                            if (!isCreativeMode) holster.InventoryUi.TryConsumeActiveHotbarSlot(1);
                            feedback = $"🕳️ Yeraltı Kilerine 1× {Stage1VisualHotbarAndInventoryUi.GetSlotDisplayName(in held)} indirildi ({cellarCnt}/8 yuva — 0.3× yavaş bozulma)!";
                            return true;
                        }
                        feedback = "🕳️ Yeraltı Kileri dolu (8/8)! Çıkarmak için [Shift+E] bas.";
                        return true;
                    }
                    if (shiftHeld && TryWithdrawLastFromSlots(fx.StoredSlots, out VisualInventorySlot cellarItem))
                    {
                        holster.InventoryUi.TryAddHarvestedWorldItem(cellarItem.Kind, cellarItem.SubId, 1, miningCtrl, cellarItem.ShapeDna);
                        feedback = $"🕳️ Kilerden taze 1× {Stage1VisualHotbarAndInventoryUi.GetSlotDisplayName(in cellarItem)} çıkarıldı!";
                        return true;
                    }
                    fx.IsOpenOrLit = !fx.IsOpenOrLit;
                    if (fx.PivotTr != null)
                        fx.PivotTr.localRotation = Quaternion.Euler(fx.IsOpenOrLit ? -85f : 0f, 0f, 0f);
                    float spoilMult = TimberPlankAndCabinSystems.ComputeRootCellarSpoilMultiplier(true);
                    int countInCellar = CountOccupiedSlots(fx.StoredSlots);
                    feedback = fx.IsOpenOrLit
                        ? $"🕳️ Yeraltı Kiler Kapağı açıldı! (İçerik: {countInCellar}/8 | Bozulma: {spoilMult:0.0}× | Gıda koy: [E], Çıkar: [Shift+E])"
                        : $"🕳️ Yeraltı Kiler Kapağı kapatıldı (İçerik: {countInCellar}/8).";
                    return true;
                }

                case InteriorFixtureKind.OilTallowLamp:
                    fx.IsOpenOrLit = !fx.IsOpenOrLit;
                    if (fx.PointLight != null) fx.PointLight.enabled = fx.IsOpenOrLit;
                    feedback = fx.IsOpenOrLit
                        ? "🪔 Dumansız İç Mekan Yağ Kandili yakıldı! (Oda dumanı üretmeden temiz ışık verir)"
                        : "🪔 Yağ Kandili söndürüldü.";
                    return true;

                case InteriorFixtureKind.StairRailingSegment:
                    feedback = "🪜 Merdiven Güvenlik Korkuluğu — 2. kat düşmelerini önler ([K] Sök).";
                    return true;

                case InteriorFixtureKind.MechanicalSawmill:
                {
                    float effectiveOmega = isCreativeMode
                        ? Mathf.Max(nearbyWindmillOmega, TimberPlankAndCabinSystems.MinWindmillSawmillOmegaRadSec + 0.25f)
                        : nearbyWindmillOmega;
                    if (effectiveOmega < TimberPlankAndCabinSystems.MinWindmillSawmillOmegaRadSec)
                    {
                        feedback = $"🌬️ Mekanik Hızar için yakında dönen bir Su/Yel Tork ağı gerekir! ({nearbyWindmillOmega:F2} < {TimberPlankAndCabinSystems.MinWindmillSawmillOmegaRadSec:F2} rad/s)";
                        return true;
                    }
                    if (!shiftHeld && holster.IsCarryingRoundLog && !fx.HasMountedPhysicalLog)
                    {
                        float logLen = Mathf.Clamp(holster.ShoulderLogExactLengthM, TimberCrossSectionPlanner.MinBoardLengthM, 22.0f);
                        byte logMat = holster.ShoulderLogMaterialId != 0 ? holster.ShoulderLogMaterialId : MaterialIdCatalog.OakWood;
                        float baseD = Mathf.Clamp(holster.ShoulderLogDiameterM, WoodSpeciesPhysicsLut.MinCanonicalLogDiameterM, WoodSpeciesPhysicsLut.MaxCanonicalLogDiameterM);
                        fx.HasMountedPhysicalLog = true;
                        fx.MountedLogLengthM = logLen;
                        fx.MountedLogBaseDiameterM = baseD;
                        fx.MountedLogTopDiameterM = TimberLogHarvestCatalog.ComputeTopDiameterM(baseD);
                        fx.MountedLogMat = logMat;
                        fx.MountedLogSpecies = WoodSpeciesPhysicsLut.FromMaterialIdOrDefault(logMat, TimberWoodSpecies.Oak);
                        fx.MountedLogMoisture01 = 0.30f;
                        fx.SawCutProgress01 = 0f;
                        holster.ClearCarriedShoulderLog();
                    }
                    if (shiftHeld)
                    {
                        int nextPreset = ((int)fx.SelectedSectionPreset + 1) % TimberCrossSectionPlanner.PresetCount;
                        fx.SelectedSectionPreset = (TimberSectionPreset)nextPreset;
                        fx.UseFreeSectionDimensions = false;
                        TimberBoardSpec spNext = ResolveSawhorseBoardSpec(fx);
                        feedback = $"⚙️ Hızar Kesit Şablonu [{nextPreset + 1}/6]: {spNext.WidthM * 100f:0.#}×{spNext.ThicknessM * 100f:0.#} cm (3mm kerf)";
                        return true;
                    }
                    if (!fx.HasMountedPhysicalLog)
                    {
                        if (!held.IsEmpty && held.Kind == InventoryItemKind.SplitFirewood)
                        {
                            TimberCrossSectionPlanner.ValidateMillingSourceItem(CanonicalInventoryItemIds.SplitFirewood, out string fwReject, emitLog: true);
                            feedback = $"⛔ {fwReject}";
                            return true;
                        }
                        if (!isCreativeMode)
                        {
                            feedback = "⚙️ Mekanik Hızara gerçek tomruk/kütük yatırın ([E] omuzdan) — yakacak odundan kalas biçilmez!";
                            return true;
                        }
                        fx.HasMountedPhysicalLog = true;
                        fx.MountedLogLengthM = 4.0f;
                        fx.MountedLogBaseDiameterM = 0.42f;
                        fx.MountedLogTopDiameterM = TimberLogHarvestCatalog.ComputeTopDiameterM(0.42f);
                        fx.MountedLogSpecies = TimberWoodSpecies.Pine;
                        fx.MountedLogMat = MaterialIdCatalog.PineWood;
                        fx.MountedLogMoisture01 = 0.25f;
                    }

                    fx.SelectedMillingTier = TimberMillingTier.Sawmill;
                    TimberBoardSpec smSpec = ResolveSawhorseBoardSpec(fx);
                    float smDMin = TimberCrossSectionPlanner.ResolveEffectiveMinDiameter(fx.MountedLogBaseDiameterM, fx.MountedLogTopDiameterM);
                    TimberMillingPlanResult smPlan = TimberCrossSectionPlanner.PlanMilling(in smSpec, smDMin, fx.MountedLogLengthM, _sawhorsePackCentersScratch, emitLog: true);
                    if (!smPlan.IsGeometricallyValid)
                    {
                        feedback = $"🔴 Hızar kesiti sığmıyor! Ømin={smDMin * 100f:0.#}cm için [Shift+E] daha uygun şablon seçin.";
                        return true;
                    }

                    byte smMat = fx.MountedLogMat != 0 ? fx.MountedLogMat : WoodSpeciesPhysicsLut.ToMaterialId(fx.MountedLogSpecies);
                    fx.HasMountedPhysicalLog = false;
                    fx.SawCutProgress01 = 0f;
                    int smToPile = DepositMilledBoardsToPileOrGround(fx.Position, rFwd, in smSpec, smMat, smPlan.TotalBoards, collapseBridge, out int smToGround);
                    if (smPlan.OffcutFirewoodCount > 0)
                        holster.InventoryUi.TryAddHarvestedWorldItem(InventoryItemKind.SplitFirewood, smMat, smPlan.OffcutFirewoodCount, miningCtrl);
                    if (smPlan.SawdustUnits > 0)
                        holster.InventoryUi.TryAddHarvestedWorldItem(InventoryItemKind.PlantFiber, 0, smPlan.SawdustUnits, miningCtrl);
                    feedback = $"⚙️ [Tier 3 Mekanik Hızar — 3mm kerf] {smPlan.TotalBoards}× {smSpec.WidthM * 100f:0.#}×{smSpec.ThicknessM * 100f:0.#}cm × {smSpec.LengthM:F2}m ({smToPile} TimberStack, {smToGround} çıkış) + {smPlan.OffcutFirewoodCount}× Yonga!";
                    return true;
                }

                default:
                    return false;
            }
        }

        public CabinInteriorThermalState EvaluatePlayerThermalShelter(Vector3 playerPos, Stage1RigidTimberBridge? rigidTimberBridge, out bool blocksWind)
        {
            int curStructGen = rigidTimberBridge != null ? rigidTimberBridge.StructureDirtyGeneration : 0;
            float now = Time.unscaledTime;
            if (now - _lastThermalEvalTime >= 0.25f ||
                (playerPos - _lastThermalEvalPos).sqrMagnitude >= 0.16f ||
                curStructGen != _lastThermalEvalStructGen)
            {
                _lastThermalEvalTime = now;
                _lastThermalEvalPos = playerPos;
                _lastThermalEvalStructGen = curStructGen;
                RecomputeThermalState(rigidTimberBridge, playerPos);
                _lastThermalBlocksWind = _lastThermalState.HasRoofOverhead != 0 && _lastThermalState.SealFactor01 >= 0.45f;
            }
            blocksWind = _lastThermalBlocksWind;
            return _lastThermalState;
        }

        internal void RecomputeThermalState(Stage1RigidTimberBridge? rigidTimberBridge = null, Vector3 refPos = default)
        {
            int openings = 0, closed = 0, oiledPanes = 0, rugs = 0;
            bool litFire = false, hasChimney = false;
            float firewoodDry = 0f;
            for (int i = 0; i < _fixtures.Count; i++)
            {
                var f = _fixtures[i];
                if (f.Kind == InteriorFixtureKind.HingedDoor || f.Kind == InteriorFixtureKind.WindowShutter)
                {
                    openings++;
                    if (!f.IsOpenOrLit) closed++;
                    if (f.HasOiledHidePane) oiledPanes++;
                }
                else if (f.Kind == InteriorFixtureKind.StoneFireplaceWithChimney)
                {
                    if (f.IsOpenOrLit) litFire = true;
                    if (f.HasChimney) hasChimney = true;
                }
                else if (f.Kind == InteriorFixtureKind.WovenRugAndHideMat)
                {
                    rugs++;
                }
                else if (f.Kind == InteriorFixtureKind.FirewoodDryingRack)
                {
                    if (f.DrynessOrFill01 > firewoodDry) firewoodDry = f.DrynessOrFill01;
                }
            }

            int totalLogs = 20;
            int chinkedLogs = _chinkedWallsCount;
            bool hasRoof = false;
            float plasteredRatio01 = 0f;
            float limewashRatio01 = 0f;
            float atticInsulation01 = 0f;

            if (rigidTimberBridge != null && rigidTimberBridge.ActivePieceCount > 0)
            {
                Vector3 samplePos = refPos.sqrMagnitude > 0.01f ? refPos : (_fixtures.Count > 0 ? _fixtures[0].Position + Vector3.up * 1.0f : Vector3.zero);
                rigidTimberBridge.EvaluateRealCabinEnclosure(samplePos, out int realWalls, out int realChinked, out bool realRoof, out int enclosedDirs);
                if (realWalls > 0)
                {
                    totalLogs = Mathf.Max(12, realWalls);
                    chinkedLogs = enclosedDirs >= 4 ? Mathf.Max(realChinked, _chinkedWallsCount) : realChinked;
                    hasRoof = realRoof && enclosedDirs >= 4;
                }
                rigidTimberBridge.GetInteriorPlasterCoverageNear(samplePos, 9.0f, out int pTotal, out int pPlast, out int pLime, out atticInsulation01);
                if (pTotal > 0)
                {
                    plasteredRatio01 = Mathf.Clamp01((float)pPlast / pTotal);
                    limewashRatio01 = Mathf.Clamp01((float)pLime / pTotal);
                    chinkedLogs = Mathf.Max(chinkedLogs, pPlast);
                }
            }

            _lastThermalState = new CabinInteriorThermalState
            {
                TotalWallLogs = totalLogs,
                ChinkedWallLogs = Mathf.Min(totalLogs, chinkedLogs),
                TotalOpenings = openings,
                ClosedDoorsOrShutters = closed,
                HasRoofOverhead = hasRoof ? (byte)1 : (byte)0,
                HasLitFireplace = litFire ? (byte)1 : (byte)0,
                HasRoofChimneyFlue = hasChimney ? (byte)1 : (byte)0
            };
            TimberCabinInteriorSystem.EvaluateCabinThermalAndSmoke(ref _lastThermalState);
            float rugAndHide01 = Mathf.Clamp01(rugs * 0.35f + oiledPanes * 0.15f);
            TimberPlankAndCabinSystems.ComputeEnhancedCabinThermal(
                ref _lastThermalState,
                plasteredRatio01,
                limewashRatio01,
                atticInsulation01,
                rugAndHide01,
                firewoodDry);
        }

        private InteriorFixture SpawnFixtureInternal(
            InteriorFixtureKind kind,
            Vector3 pos,
            float yawDeg,
            Material? sharedMat,
            bool hasChimney,
            float doorWidthM = 1.90f,
            float chimneyTopLocalY = 12.20f,
            float doorHeightM = 2.20f,
            float roofExitLocalY = -1f,
            byte buildStage = 3,
            byte sourceSubId = 0)
        {
            uint id = _nextId++;
            float clampedDoorW = Mathf.Clamp(doorWidthM, 0.85f, 3.00f);
            float clampedDoorH = kind == InteriorFixtureKind.WindowShutter
                ? Mathf.Clamp(doorHeightM, 0.65f, 1.85f)
                : Mathf.Clamp(doorHeightM, 1.80f, 2.65f);
            float clampedChimneyTop = Mathf.Clamp(chimneyTopLocalY, 3.80f, 16.5f);
            var fx = new InteriorFixture
            {
                Id = id,
                Kind = kind,
                Position = pos,
                BaseYawDeg = yawDeg,
                DoorWidthM = clampedDoorW,
                PanelHeightM = clampedDoorH,
                ChimneyTopLocalY = clampedChimneyTop,
                RoofExitLocalY = roofExitLocalY,
                HasChimney = hasChimney && buildStage >= 3,
                BuildStage = buildStage,
                SourceSubId = sourceSubId,
                FuelRemainingSec = 720f
            };
            if (kind == InteriorFixtureKind.CarpentryAssemblyBench)
            {
                fx.AssemblyBench = new CompositeAssemblyBench(id, AssemblyBenchKind.CarpentryAssemblyBench);
            }
            else if (kind == InteriorFixtureKind.BlacksmithWeldingBench)
            {
                fx.AssemblyBench = new CompositeAssemblyBench(id, AssemblyBenchKind.BlacksmithWeldingBench);
            }
            else if (kind == InteriorFixtureKind.HingedDoor)
            {
                EnsureCompositeDoorRecordInitialized(fx, rigidTimberBridge: null);
            }

            // Wave 4A#2: ModRegistry PhysicalProductCard + ModProductPhysicsSimulator koprusu
            FixtureCardDescriptor cardDesc = GetDescriptor(kind);
            TryResolveFixtureProductRecord(kind, out CompiledProductRecord prodRec);
            fx.ProductContentId = cardDesc.ContentId;
            Quaternion initRot = Quaternion.Euler(0f, yawDeg, 0f);
            float initHalfH = prodRec.BoundsMeters.Y * 0.5f;
            fx.PhysicsBody = ModProductPhysicsSimulator.CreateBody(
                in prodRec,
                new SysVec3(pos.x, pos.y + initHalfH, pos.z),
                new SysQuat(initRot.x, initRot.y, initRot.z, initRot.w));
            if (cardDesc.IsWallMounted)
            {
                Vector3 wallOut = initRot * Vector3.forward;
                ModProductPhysicsSimulator.TryFastenUsingNailSocket(
                    ModRegistry.Shared,
                    ref fx.PhysicsBody,
                    new SysVec3(wallOut.x, wallOut.y, wallOut.z));
            }
            fx.HasPhysicsBody = true;

            GameObject root;
            GameObject visualTarget;
            MeshFilter visualMf;
            MeshRenderer visualMr;
            bool reusedFromPool = false;

            if (_fixtureGoPool.TryGetValue(kind, out Stack<PooledFixtureGoSlot>? poolStack) && poolStack.Count > 0)
            {
                PooledFixtureGoSlot slot = poolStack.Pop();
                _pooledFixtureGoCount--;
                if (slot.RootGo != null)
                {
                    reusedFromPool = true;
                    root = slot.RootGo;
                    root.name = $"Interior_{kind}_{id}";
                    root.transform.position = pos;
                    root.transform.rotation = Quaternion.Euler(0f, yawDeg, 0f);
                    root.transform.localScale = Vector3.one;
                    fx.RootGo = root;
                    fx.PivotTr = slot.PivotTr;
                    fx.FlameGo = slot.FlameGo;
                    fx.WorkLogGo = slot.WorkLogGo;
                    fx.PointLight = slot.PointLight;
                    if (fx.PivotTr != null)
                    {
                        fx.PivotTr.localRotation = Quaternion.identity;
                        if (kind == InteriorFixtureKind.RootCellarTrapdoor)
                            fx.PivotTr.localPosition = new Vector3(0f, 0.04f, -0.52f);
                        visualTarget = fx.PivotTr.gameObject;
                    }
                    else
                    {
                        visualTarget = root;
                    }

                    if (fx.FlameGo != null) fx.FlameGo.SetActive(false);
                    if (fx.WorkLogGo != null) fx.WorkLogGo.SetActive(false);
                    if (fx.PointLight != null)
                    {
                        bool defaultLit = kind == InteriorFixtureKind.WallTorchSconce || kind == InteriorFixtureKind.OilTallowLamp;
                        fx.PointLight.enabled = defaultLit;
                        if (defaultLit) fx.IsOpenOrLit = true;
                    }

                    if (kind == InteriorFixtureKind.WindowShutter && slot.FrameMf != null)
                    {
                        slot.FrameMf.sharedMesh = GetOrCreateSharedWindowFrameMesh(clampedDoorW, clampedDoorH);
                        if (slot.FrameMr != null && sharedMat != null) slot.FrameMr.sharedMaterial = sharedMat;
                    }
                    else if (kind == InteriorFixtureKind.RootCellarTrapdoor && slot.FrameMf != null)
                    {
                        slot.FrameMf.sharedMesh = GetOrCreateSharedTrapFrameMesh();
                        if (slot.FrameMr != null && sharedMat != null) slot.FrameMr.sharedMaterial = sharedMat;
                    }

                    visualMf = slot.VisualMf ?? visualTarget.GetComponent<MeshFilter>() ?? visualTarget.AddComponent<MeshFilter>();
                    visualMr = slot.VisualMr ?? visualTarget.GetComponent<MeshRenderer>() ?? visualTarget.AddComponent<MeshRenderer>();
                    root.SetActive(true);
                    goto AssignSharedFixtureMesh;
                }
            }

            root = new GameObject($"Interior_{kind}_{id}");
            root.transform.position = pos;
            root.transform.rotation = Quaternion.Euler(0f, yawDeg, 0f);
            fx.RootGo = root;

            visualTarget = root;
            if (kind == InteriorFixtureKind.HingedDoor || kind == InteriorFixtureKind.WindowShutter || kind == InteriorFixtureKind.RootCellarTrapdoor)
            {
                GameObject pivot = new GameObject("HingePivot");
                pivot.transform.SetParent(root.transform, false);
                if (kind == InteriorFixtureKind.RootCellarTrapdoor)
                    pivot.transform.localPosition = new Vector3(0f, 0.04f, -0.52f);
                fx.PivotTr = pivot.transform;
                visualTarget = pivot;
            }

            switch (kind)
            {
                case InteriorFixtureKind.WindowShutter:
                    root.AddComponent<MeshFilter>().sharedMesh = GetOrCreateSharedWindowFrameMesh(clampedDoorW, clampedDoorH);
                    MeshRenderer wfmr = root.AddComponent<MeshRenderer>();
                    if (sharedMat != null) wfmr.sharedMaterial = sharedMat;
                    wfmr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    break;
                case InteriorFixtureKind.StoneFireplaceWithChimney:
                    EnsureSmokeAndFlameMeshes();
                    GameObject flameGo = new GameObject("FireplaceFlame");
                    flameGo.transform.SetParent(root.transform, false);
                    flameGo.transform.localPosition = new Vector3(0f, 0.32f, -0.06f);
                    flameGo.AddComponent<MeshFilter>().sharedMesh = _cachedFlameMesh;
                    MeshRenderer fmr = flameGo.AddComponent<MeshRenderer>();
                    if (sharedMat != null) fmr.sharedMaterial = sharedMat;
                    flameGo.SetActive(false);
                    fx.FlameGo = flameGo;

                    GameObject fireLightGo = new GameObject("FireplaceLight");
                    fireLightGo.transform.SetParent(root.transform, false);
                    fireLightGo.transform.localPosition = new Vector3(0f, 0.65f, -0.55f);
                    Light fl = fireLightGo.AddComponent<Light>();
                    fl.type = LightType.Point;
                    fl.color = new Color(1.0f, 0.62f, 0.25f);
                    fl.intensity = 3.5f;
                    fl.range = 11.5f;
                    fl.enabled = false;
                    fx.PointLight = fl;
                    break;
                case InteriorFixtureKind.SawhorseBench:
                    GameObject workLogGo = new GameObject("SawhorseWorkLog");
                    workLogGo.transform.SetParent(root.transform, false);
                    workLogGo.AddComponent<MeshFilter>().sharedMesh = GetOrCreateSharedSawhorseWorkLogMesh();
                    MeshRenderer wlmr = workLogGo.AddComponent<MeshRenderer>();
                    if (sharedMat != null) wlmr.sharedMaterial = sharedMat;
                    wlmr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    workLogGo.SetActive(false);
                    fx.WorkLogGo = workLogGo;
                    break;
                case InteriorFixtureKind.WallTorchSconce:
                    GameObject tLightGo = new GameObject("TorchLight");
                    tLightGo.transform.SetParent(root.transform, false);
                    tLightGo.transform.localPosition = new Vector3(0f, 0.38f, 0f);
                    Light tl = tLightGo.AddComponent<Light>();
                    tl.type = LightType.Point;
                    tl.color = new Color(1.0f, 0.72f, 0.35f);
                    tl.intensity = 2.0f;
                    tl.range = 7.5f;
                    tl.enabled = true;
                    fx.PointLight = tl;
                    fx.IsOpenOrLit = true;
                    break;
                case InteriorFixtureKind.RootCellarTrapdoor:
                    root.AddComponent<MeshFilter>().sharedMesh = GetOrCreateSharedTrapFrameMesh();
                    MeshRenderer tfmr = root.AddComponent<MeshRenderer>();
                    if (sharedMat != null) tfmr.sharedMaterial = sharedMat;
                    tfmr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    break;
                case InteriorFixtureKind.OilTallowLamp:
                    GameObject lampGo = new GameObject("LampLight");
                    lampGo.transform.SetParent(root.transform, false);
                    lampGo.transform.localPosition = new Vector3(0f, 0.30f, 0f);
                    Light ll = lampGo.AddComponent<Light>();
                    ll.type = LightType.Point;
                    ll.color = new Color(1.0f, 0.82f, 0.48f);
                    ll.intensity = 1.85f;
                    ll.range = 8.0f;
                    ll.enabled = true;
                    fx.PointLight = ll;
                    fx.IsOpenOrLit = true;
                    break;
            }

            visualMf = visualTarget.AddComponent<MeshFilter>();
            visualMr = visualTarget.AddComponent<MeshRenderer>();

        AssignSharedFixtureMesh:
            _ = reusedFromPool;
            visualMf.sharedMesh = GetOrCreateSharedFixtureMesh(
                kind,
                clampedDoorW,
                clampedDoorH,
                fx.BuildStage,
                clampedChimneyTop,
                roofExitLocalY,
                sourceSubId,
                fx.HasOiledHidePane);
            if (sharedMat != null) visualMr.sharedMaterial = sharedMat;
            if (kind != InteriorFixtureKind.StoneFireplaceWithChimney &&
                kind != InteriorFixtureKind.MechanicalSawmill)
            {
                visualMr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }

            EnforceMaxRegisteredFixtures(pos, MaxRegisteredFixtures - 1);
            _fixtures.Add(fx);
            MarkFixturesDirty();
            return fx;
        }

        private static ulong PackFixtureVariantKey(InteriorFixtureKind kind, int p0, int p1, int p2)
        {
            return ((ulong)kind << 48)
                | (((ulong)(uint)(p0 & 0xFFFF)) << 32)
                | (((ulong)(uint)(p1 & 0xFFFF)) << 16)
                | ((ulong)(uint)(p2 & 0xFFFF));
        }

        private Mesh GetOrCreateSharedWindowFrameMesh(float clampedDoorW, float clampedDoorH)
        {
            uint key = ((uint)Mathf.RoundToInt(clampedDoorW * 100f) << 16) | (uint)Mathf.RoundToInt(clampedDoorH * 100f);
            if (_sharedWinFrameMeshes.TryGetValue(key, out Mesh? cached) && cached != null)
            {
                return cached;
            }
            _auxMeshScratch.Clear();
            EmitBox(_auxMeshScratch, new Vector3(-0.04f, -0.05f, -0.12f), new Vector3(clampedDoorW + 0.04f, 0.04f, 0.12f), MaterialIdCatalog.TreatedTimberBeam);
            EmitBox(_auxMeshScratch, new Vector3(-0.04f, clampedDoorH - 0.04f, -0.12f), new Vector3(clampedDoorW + 0.04f, clampedDoorH + 0.05f, 0.12f), MaterialIdCatalog.TreatedTimberBeam);
            EmitBox(_auxMeshScratch, new Vector3(-0.04f, 0.04f, -0.12f), new Vector3(0.05f, clampedDoorH - 0.04f, 0.12f), MaterialIdCatalog.TreatedTimberBeam);
            EmitBox(_auxMeshScratch, new Vector3(clampedDoorW - 0.05f, 0.04f, -0.12f), new Vector3(clampedDoorW + 0.04f, clampedDoorH - 0.04f, 0.12f), MaterialIdCatalog.TreatedTimberBeam);
            Mesh built = HybridSurfaceNetsAndShapeMesher.BuildUnityMeshZeroGc(_auxMeshScratch, $"Mesh_Int_SharedWinFrame_{key:X}");
            _sharedWinFrameMeshes[key] = built;
            return built;
        }

        private Mesh GetOrCreateSharedSawhorseWorkLogMesh()
        {
            if (_cachedSawhorseWorkLogMesh != null) return _cachedSawhorseWorkLogMesh;
            _auxMeshScratch.Clear();
            EmitBox(_auxMeshScratch, new Vector3(-0.82f, 0.94f, -0.14f), new Vector3(0.82f, 1.14f, 0.14f), MaterialIdCatalog.OakWood);
            EmitBox(_auxMeshScratch, new Vector3(-0.78f, 1.04f, -0.02f), new Vector3(0.78f, 1.15f, 0.02f), MaterialIdCatalog.Basalt);
            EmitBox(_auxMeshScratch, new Vector3(-0.08f, 1.12f, -0.05f), new Vector3(0.08f, 1.32f, 0.05f), MaterialIdCatalog.WoodPlank);
            _cachedSawhorseWorkLogMesh = HybridSurfaceNetsAndShapeMesher.BuildUnityMeshZeroGc(_auxMeshScratch, "Mesh_Int_Shared_SawhorseWorkLog");
            return _cachedSawhorseWorkLogMesh;
        }

        private Mesh GetOrCreateSharedTrapFrameMesh()
        {
            if (_cachedTrapFrameMesh != null) return _cachedTrapFrameMesh;
            _auxMeshScratch.Clear();
            EmitBox(_auxMeshScratch, new Vector3(-0.58f, -0.02f, -0.58f), new Vector3(0.58f, 0.04f, 0.58f), MaterialIdCatalog.OakWood);
            EmitBox(_auxMeshScratch, new Vector3(-0.46f, -0.45f, -0.46f), new Vector3(0.46f, 0.00f, 0.46f), MaterialIdCatalog.Basalt);
            _cachedTrapFrameMesh = HybridSurfaceNetsAndShapeMesher.BuildUnityMeshZeroGc(_auxMeshScratch, "Mesh_Int_Shared_TrapFrame");
            return _cachedTrapFrameMesh;
        }

        private Mesh GetOrCreateSharedFixtureMesh(
            InteriorFixtureKind kind,
            float clampedDoorW,
            float clampedDoorH,
            byte buildStage,
            float clampedChimneyTop,
            float roofExitLocalY,
            byte sourceSubId,
            bool hasOiledHidePane)
        {
            bool isVariantKind = kind == InteriorFixtureKind.HingedDoor
                || kind == InteriorFixtureKind.WindowShutter
                || kind == InteriorFixtureKind.StoneFireplaceWithChimney;

            ulong variantKey = 0;
            if (!isVariantKind)
            {
                if (_sharedFixtureMeshes.TryGetValue(kind, out Mesh? cached) && cached != null)
                {
                    return cached;
                }
            }
            else
            {
                if (kind == InteriorFixtureKind.HingedDoor)
                {
                    variantKey = PackFixtureVariantKey(kind, Mathf.RoundToInt(clampedDoorW * 100f), Mathf.RoundToInt(clampedDoorH * 100f), 0);
                }
                else if (kind == InteriorFixtureKind.WindowShutter)
                {
                    int paneMode = sourceSubId == 1 ? 1 : (hasOiledHidePane ? 2 : 0);
                    variantKey = PackFixtureVariantKey(kind, Mathf.RoundToInt(clampedDoorW * 100f), Mathf.RoundToInt(clampedDoorH * 100f), paneMode);
                }
                else
                {
                    variantKey = PackFixtureVariantKey(kind, buildStage, Mathf.RoundToInt(clampedChimneyTop * 20f), Mathf.RoundToInt(roofExitLocalY * 20f));
                }

                if (_sharedFixtureVariantMeshes.TryGetValue(variantKey, out Mesh? cachedVar) && cachedVar != null)
                {
                    return cachedVar;
                }
            }

            _meshScratch.Clear();
            switch (kind)
            {
                case InteriorFixtureKind.HingedDoor:
                {
                    // Faz U6: Sabit 3-kutu yerine gerçek çok-tahtalı + Z-kuşaklı + menteşe hırdavatlı bileşik kapı kanadı!
                    int plankCount = Mathf.Clamp(Mathf.RoundToInt(clampedDoorW / 0.22f), 4, 12);
                    float plankW = clampedDoorW / plankCount;
                    for (int p = 0; p < plankCount; p++)
                    {
                        float x0 = p * plankW + 0.004f;
                        float x1 = (p + 1) * plankW - 0.004f;
                        byte pMat = (p & 1) == 0 ? MaterialIdCatalog.PineWood : MaterialIdCatalog.OakWood;
                        EmitBox(_meshScratch, new Vector3(x0, 0f, -0.025f), new Vector3(x1, clampedDoorH, 0.025f), pMat);
                    }
                    // Üst ve alt yatay kuşak (ledge battens)
                    EmitBox(_meshScratch, new Vector3(0.06f, 0.26f, -0.055f), new Vector3(clampedDoorW - 0.06f, 0.40f, 0.055f), MaterialIdCatalog.OakWood);
                    EmitBox(_meshScratch, new Vector3(0.06f, clampedDoorH - 0.40f, -0.055f), new Vector3(clampedDoorW - 0.06f, clampedDoorH - 0.26f, 0.055f), MaterialIdCatalog.OakWood);
                    // Çapraz Z-kuşak segmentleri (sarkmayı önler)
                    const int zSteps = 6;
                    for (int zs = 0; zs < zSteps; zs++)
                    {
                        float t0 = zs / (float)zSteps;
                        float t1 = (zs + 1) / (float)zSteps;
                        float zx0 = Mathf.Lerp(0.10f, clampedDoorW - 0.16f, t0);
                        float zx1 = Mathf.Lerp(0.10f, clampedDoorW - 0.16f, t1) + 0.06f;
                        float zy0 = Mathf.Lerp(0.40f, clampedDoorH - 0.40f, t0);
                        float zy1 = Mathf.Lerp(0.40f, clampedDoorH - 0.40f, t1);
                        EmitBox(_meshScratch, new Vector3(zx0, zy0, 0.025f), new Vector3(zx1, zy1, 0.055f), MaterialIdCatalog.OakWood);
                    }
                    // 2 adet menteşe şeridi (sol eksen kenarı)
                    byte hingeMat = sourceSubId == 3 ? MaterialIdCatalog.LeatherPadding : MaterialIdCatalog.IronTieBeamBlock;
                    EmitBox(_meshScratch, new Vector3(0.0f, 0.28f, -0.062f), new Vector3(0.32f, 0.38f, 0.062f), hingeMat);
                    EmitBox(_meshScratch, new Vector3(0.0f, clampedDoorH - 0.38f, -0.062f), new Vector3(0.32f, clampedDoorH - 0.28f, 0.062f), hingeMat);
                    break;
                }
                case InteriorFixtureKind.WindowShutter:
                    EmitBox(_meshScratch, new Vector3(0.05f, 0.04f, -0.05f), new Vector3(clampedDoorW - 0.05f, 0.11f, 0.05f), MaterialIdCatalog.OakWood);
                    EmitBox(_meshScratch, new Vector3(0.05f, clampedDoorH - 0.11f, -0.05f), new Vector3(clampedDoorW - 0.05f, clampedDoorH - 0.04f, 0.05f), MaterialIdCatalog.OakWood);
                    EmitBox(_meshScratch, new Vector3(0.05f, 0.11f, -0.05f), new Vector3(0.12f, clampedDoorH - 0.11f, 0.05f), MaterialIdCatalog.OakWood);
                    EmitBox(_meshScratch, new Vector3(clampedDoorW - 0.12f, 0.11f, -0.05f), new Vector3(clampedDoorW - 0.05f, clampedDoorH - 0.11f, 0.05f), MaterialIdCatalog.OakWood);
                    EmitBox(_meshScratch, new Vector3(clampedDoorW * 0.5f - 0.03f, 0.11f, -0.04f), new Vector3(clampedDoorW * 0.5f + 0.03f, clampedDoorH - 0.11f, 0.04f), MaterialIdCatalog.TreatedTimberBeam);
                    EmitBox(_meshScratch, new Vector3(0.12f, clampedDoorH * 0.5f - 0.025f, -0.04f), new Vector3(clampedDoorW - 0.12f, clampedDoorH * 0.5f + 0.025f, 0.04f), MaterialIdCatalog.TreatedTimberBeam);
                    byte paneMat = sourceSubId == 1 ? MaterialIdCatalog.LeadedGlassPane : (hasOiledHidePane ? MaterialIdCatalog.LeatherPadding : MaterialIdCatalog.WoodPlank);
                    EmitBox(_meshScratch, new Vector3(0.12f, 0.11f, -0.015f), new Vector3(clampedDoorW - 0.12f, clampedDoorH - 0.11f, 0.015f), paneMat);
                    break;
                case InteriorFixtureKind.StoneFireplaceWithChimney:
                    EmitFireplaceMeshTris(_meshScratch, buildStage, clampedChimneyTop, roofExitLocalY);
                    break;
                case InteriorFixtureKind.SawhorseBench:
                    EmitBox(_meshScratch, new Vector3(-1.05f, 0.78f, -0.26f), new Vector3(1.05f, 0.94f, 0.26f), MaterialIdCatalog.WoodPlank);
                    EmitBox(_meshScratch, new Vector3(-0.88f, 0f, -0.24f), new Vector3(-0.72f, 0.80f, 0.24f), MaterialIdCatalog.OakWood);
                    EmitBox(_meshScratch, new Vector3( 0.72f, 0f, -0.24f), new Vector3( 0.88f, 0.80f, 0.24f), MaterialIdCatalog.OakWood);
                    break;
                case InteriorFixtureKind.WoodBed:
                    EmitBox(_meshScratch, new Vector3(-0.55f, 0f, -1.05f), new Vector3(0.55f, 0.42f, 1.05f), MaterialIdCatalog.TreatedTimberBeam);
                    EmitBox(_meshScratch, new Vector3(-0.48f, 0.42f, -0.96f), new Vector3(0.48f, 0.62f, 0.96f), MaterialIdCatalog.TacticalCloth);
                    break;
                case InteriorFixtureKind.StorageChest:
                    EmitBox(_meshScratch, new Vector3(-0.52f, 0f, -0.32f), new Vector3(0.52f, 0.62f, 0.32f), MaterialIdCatalog.WoodPlank);
                    break;
                case InteriorFixtureKind.TableAndBench:
                    EmitBox(_meshScratch, new Vector3(-0.88f, 0.74f, -0.46f), new Vector3(0.88f, 0.85f, 0.46f), MaterialIdCatalog.WoodPlank);
                    EmitBox(_meshScratch, new Vector3(-0.76f, 0f, -0.38f), new Vector3(-0.62f, 0.74f, 0.38f), MaterialIdCatalog.OakWood);
                    EmitBox(_meshScratch, new Vector3( 0.62f, 0f, -0.38f), new Vector3( 0.76f, 0.74f, 0.38f), MaterialIdCatalog.OakWood);
                    EmitBox(_meshScratch, new Vector3(-0.80f, 0.40f, -0.86f), new Vector3(0.80f, 0.48f, -0.56f), MaterialIdCatalog.TreatedTimberBeam);
                    EmitBox(_meshScratch, new Vector3(-0.68f, 0f, -0.82f), new Vector3(-0.56f, 0.40f, -0.60f), MaterialIdCatalog.OakWood);
                    EmitBox(_meshScratch, new Vector3( 0.56f, 0f, -0.82f), new Vector3( 0.68f, 0.40f, -0.60f), MaterialIdCatalog.OakWood);
                    EmitBox(_meshScratch, new Vector3(-0.80f, 0.40f,  0.56f), new Vector3(0.80f, 0.48f,  0.86f), MaterialIdCatalog.TreatedTimberBeam);
                    EmitBox(_meshScratch, new Vector3(-0.68f, 0f,  0.60f), new Vector3(-0.56f, 0.40f,  0.82f), MaterialIdCatalog.OakWood);
                    EmitBox(_meshScratch, new Vector3( 0.56f, 0f,  0.60f), new Vector3( 0.68f, 0.40f,  0.82f), MaterialIdCatalog.OakWood);
                    break;
                case InteriorFixtureKind.WallTorchSconce:
                    EmitBox(_meshScratch, new Vector3(-0.06f, -0.25f, -0.06f), new Vector3(0.06f, 0.30f, 0.06f), MaterialIdCatalog.OakWood);
                    break;
                case InteriorFixtureKind.MortarMixingTrough:
                    EmitBox(_meshScratch, new Vector3(-0.75f, 0.16f, -0.40f), new Vector3(0.75f, 0.24f, 0.40f), MaterialIdCatalog.WoodPlank);
                    EmitBox(_meshScratch, new Vector3(-0.75f, 0.24f, -0.40f), new Vector3(0.75f, 0.56f, -0.32f), MaterialIdCatalog.OakWood);
                    EmitBox(_meshScratch, new Vector3(-0.75f, 0.24f,  0.32f), new Vector3(0.75f, 0.56f,  0.40f), MaterialIdCatalog.OakWood);
                    EmitBox(_meshScratch, new Vector3(-0.75f, 0.24f, -0.32f), new Vector3(-0.67f, 0.56f, 0.32f), MaterialIdCatalog.OakWood);
                    EmitBox(_meshScratch, new Vector3( 0.67f, 0.24f, -0.32f), new Vector3( 0.75f, 0.56f, 0.32f), MaterialIdCatalog.OakWood);
                    EmitBox(_meshScratch, new Vector3(-0.64f, 0.24f, -0.30f), new Vector3( 0.64f, 0.44f, 0.30f), MaterialIdCatalog.Clay);
                    break;
                case InteriorFixtureKind.FirewoodDryingRack:
                    EmitBox(_meshScratch, new Vector3(-0.52f, 0f, -0.22f), new Vector3(-0.44f, 0.88f, 0.22f), MaterialIdCatalog.OakWood);
                    EmitBox(_meshScratch, new Vector3( 0.44f, 0f, -0.22f), new Vector3( 0.52f, 0.88f, 0.22f), MaterialIdCatalog.OakWood);
                    EmitBox(_meshScratch, new Vector3(-0.50f, 0.12f, -0.20f), new Vector3(0.50f, 0.20f, 0.20f), MaterialIdCatalog.TreatedTimberBeam);
                    EmitBox(_meshScratch, new Vector3(-0.42f, 0.22f, -0.18f), new Vector3(0.42f, 0.66f, 0.18f), MaterialIdCatalog.ChinkedLogBlock);
                    break;
                case InteriorFixtureKind.HearthPotAndDryingPole:
                    EmitBox(_meshScratch, new Vector3(-0.44f, 0f, -0.05f), new Vector3(-0.38f, 1.15f, 0.05f), MaterialIdCatalog.OakWood);
                    EmitBox(_meshScratch, new Vector3( 0.38f, 0f, -0.05f), new Vector3( 0.44f, 1.15f, 0.05f), MaterialIdCatalog.OakWood);
                    EmitBox(_meshScratch, new Vector3(-0.44f, 1.08f, -0.04f), new Vector3(0.44f, 1.16f, 0.04f), MaterialIdCatalog.TreatedTimberBeam);
                    EmitBox(_meshScratch, new Vector3(-0.18f, 0.42f, -0.18f), new Vector3(0.18f, 0.72f, 0.18f), MaterialIdCatalog.Basalt);
                    EmitBox(_meshScratch, new Vector3( 0.22f, 0.76f, -0.06f), new Vector3(0.32f, 1.06f, 0.06f), MaterialIdCatalog.StrawChinkingBundle);
                    break;
                case InteriorFixtureKind.RainWaterBarrel:
                    EmitBox(_meshScratch, new Vector3(-0.34f, 0f, -0.34f), new Vector3(0.34f, 0.86f, 0.34f), MaterialIdCatalog.OakWood);
                    EmitBox(_meshScratch, new Vector3(-0.36f, 0.18f, -0.36f), new Vector3(0.36f, 0.24f, 0.36f), MaterialIdCatalog.Basalt);
                    EmitBox(_meshScratch, new Vector3(-0.36f, 0.62f, -0.36f), new Vector3(0.36f, 0.68f, 0.36f), MaterialIdCatalog.Basalt);
                    EmitBox(_meshScratch, new Vector3(-0.28f, 0.72f, -0.28f), new Vector3(0.28f, 0.78f, 0.28f), MaterialIdCatalog.LeadedGlassPane);
                    break;
                case InteriorFixtureKind.PantryShelfAndJars:
                    EmitBox(_meshScratch, new Vector3(-0.64f, 0f, -0.22f), new Vector3(-0.56f, 1.40f, 0.22f), MaterialIdCatalog.OakWood);
                    EmitBox(_meshScratch, new Vector3( 0.56f, 0f, -0.22f), new Vector3( 0.64f, 1.40f, 0.22f), MaterialIdCatalog.OakWood);
                    EmitBox(_meshScratch, new Vector3(-0.62f, 0.45f, -0.22f), new Vector3(0.62f, 0.52f, 0.22f), MaterialIdCatalog.WoodPlank);
                    EmitBox(_meshScratch, new Vector3(-0.62f, 0.96f, -0.22f), new Vector3(0.62f, 1.03f, 0.22f), MaterialIdCatalog.WoodPlank);
                    EmitBox(_meshScratch, new Vector3(-0.40f, 0.52f, -0.14f), new Vector3(-0.14f, 0.82f, 0.14f), MaterialIdCatalog.AdobeBrickBlock);
                    EmitBox(_meshScratch, new Vector3( 0.12f, 0.52f, -0.14f), new Vector3( 0.40f, 0.84f, 0.14f), MaterialIdCatalog.Clay);
                    EmitBox(_meshScratch, new Vector3(-0.32f, 1.03f, -0.14f), new Vector3( 0.30f, 1.32f, 0.14f), MaterialIdCatalog.StrawChinkingBundle);
                    break;
                case InteriorFixtureKind.WallToolAndWeaponRack:
                    EmitBox(_meshScratch, new Vector3(-0.58f, -0.28f, -0.05f), new Vector3(0.58f, 0.28f, 0.05f), MaterialIdCatalog.TreatedTimberBeam);
                    EmitBox(_meshScratch, new Vector3(-0.42f, -0.34f, 0.05f), new Vector3(-0.34f, 0.24f, 0.11f), MaterialIdCatalog.OakWood);
                    EmitBox(_meshScratch, new Vector3(-0.04f, -0.34f, 0.05f), new Vector3( 0.04f, 0.24f, 0.11f), MaterialIdCatalog.OakWood);
                    EmitBox(_meshScratch, new Vector3( 0.34f, -0.34f, 0.05f), new Vector3( 0.42f, 0.24f, 0.11f), MaterialIdCatalog.Basalt);
                    break;
                case InteriorFixtureKind.WovenRugAndHideMat:
                    EmitBox(_meshScratch, new Vector3(-0.92f, 0f, -0.62f), new Vector3(0.92f, 0.03f, 0.62f), MaterialIdCatalog.StrawChinkingBundle);
                    EmitBox(_meshScratch, new Vector3(-0.74f, 0.015f, -0.46f), new Vector3(0.74f, 0.045f, 0.46f), MaterialIdCatalog.TacticalCloth);
                    break;
                case InteriorFixtureKind.RootCellarTrapdoor:
                    EmitBox(_meshScratch, new Vector3(-0.50f, 0f, 0f), new Vector3(0.50f, 0.07f, 1.04f), MaterialIdCatalog.WoodPlank);
                    EmitBox(_meshScratch, new Vector3(-0.18f, 0.07f, 0.80f), new Vector3(0.18f, 0.11f, 0.94f), MaterialIdCatalog.Basalt);
                    break;
                case InteriorFixtureKind.OilTallowLamp:
                    EmitBox(_meshScratch, new Vector3(-0.12f, 0f, -0.12f), new Vector3(0.12f, 0.12f, 0.12f), MaterialIdCatalog.CutAshlarStone);
                    EmitBox(_meshScratch, new Vector3(-0.04f, 0.12f, -0.04f), new Vector3(0.04f, 0.24f, 0.04f), MaterialIdCatalog.StrawChinkingBundle);
                    break;
                case InteriorFixtureKind.StairRailingSegment:
                    EmitBox(_meshScratch, new Vector3(-0.06f, 0f, -0.82f), new Vector3(0.06f, 0.96f, -0.70f), MaterialIdCatalog.OakWood);
                    EmitBox(_meshScratch, new Vector3(-0.06f, 0f,  0.70f), new Vector3(0.06f, 0.96f,  0.82f), MaterialIdCatalog.OakWood);
                    EmitBox(_meshScratch, new Vector3(-0.07f, 0.90f, -0.85f), new Vector3(0.07f, 1.00f, 0.85f), MaterialIdCatalog.TreatedTimberBeam);
                    EmitBox(_meshScratch, new Vector3(-0.04f, 0.50f, -0.82f), new Vector3(0.04f, 0.58f, 0.82f), MaterialIdCatalog.WoodPlank);
                    break;
                case InteriorFixtureKind.MechanicalSawmill:
                    EmitBox(_meshScratch, new Vector3(-1.12f, 0f, -0.45f), new Vector3(-0.92f, 0.92f, 0.45f), MaterialIdCatalog.OakWood);
                    EmitBox(_meshScratch, new Vector3( 0.92f, 0f, -0.45f), new Vector3( 1.12f, 0.92f, 0.45f), MaterialIdCatalog.OakWood);
                    EmitBox(_meshScratch, new Vector3(-1.12f, 0.72f, -0.45f), new Vector3(1.12f, 0.86f, 0.45f), MaterialIdCatalog.WoodPlank);
                    EmitBox(_meshScratch, new Vector3(-0.18f, 0.45f, -0.48f), new Vector3(0.18f, 1.14f, -0.40f), MaterialIdCatalog.IronTieBeamBlock);
                    EmitBox(_meshScratch, new Vector3(-0.03f, 0.65f, -0.36f), new Vector3(0.03f, 1.24f,  0.36f), MaterialIdCatalog.IronGrating);
                    break;
                case InteriorFixtureKind.CarpentryAssemblyBench:
                    // 2.20m x 1.10m kalın Kayın/Meşe Marangozluk Montaj Tezgâhı
                    EmitBox(_meshScratch, new Vector3(-1.10f, 0.80f, -0.55f), new Vector3(1.10f, 0.92f, 0.55f), MaterialIdCatalog.BeechWood);
                    EmitBox(_meshScratch, new Vector3(-1.00f, 0.00f, -0.46f), new Vector3(-0.84f, 0.80f, -0.30f), MaterialIdCatalog.OakWood);
                    EmitBox(_meshScratch, new Vector3( 0.84f, 0.00f, -0.46f), new Vector3( 1.00f, 0.80f, -0.30f), MaterialIdCatalog.OakWood);
                    EmitBox(_meshScratch, new Vector3(-1.00f, 0.00f,  0.30f), new Vector3(-0.84f, 0.80f,  0.46f), MaterialIdCatalog.OakWood);
                    EmitBox(_meshScratch, new Vector3( 0.84f, 0.00f,  0.30f), new Vector3( 1.00f, 0.80f,  0.46f), MaterialIdCatalog.OakWood);
                    EmitBox(_meshScratch, new Vector3(-0.92f, 0.22f, -0.42f), new Vector3( 0.92f, 0.30f,  0.42f), MaterialIdCatalog.PineWood);
                    break;
                case InteriorFixtureKind.BlacksmithWeldingBench:
                    // 2.40m x 1.20m ağır Demirci / Kaynak & Perçin Tezgâhı
                    EmitBox(_meshScratch, new Vector3(-1.20f, 0.82f, -0.60f), new Vector3(1.20f, 0.94f, 0.60f), MaterialIdCatalog.Steel);
                    EmitBox(_meshScratch, new Vector3(-1.10f, 0.00f, -0.50f), new Vector3(-0.94f, 0.82f, -0.34f), MaterialIdCatalog.IronTieBeamBlock);
                    EmitBox(_meshScratch, new Vector3( 0.94f, 0.00f, -0.50f), new Vector3( 1.10f, 0.82f, -0.34f), MaterialIdCatalog.IronTieBeamBlock);
                    EmitBox(_meshScratch, new Vector3(-1.10f, 0.00f,  0.34f), new Vector3(-0.94f, 0.82f,  0.50f), MaterialIdCatalog.IronTieBeamBlock);
                    EmitBox(_meshScratch, new Vector3( 0.94f, 0.00f,  0.34f), new Vector3( 1.10f, 0.82f,  0.50f), MaterialIdCatalog.IronTieBeamBlock);
                    EmitBox(_meshScratch, new Vector3( 0.55f, 0.94f, -0.22f), new Vector3( 1.02f, 1.16f,  0.22f), MaterialIdCatalog.Basalt);
                    break;
            }

            Mesh shared = HybridSurfaceNetsAndShapeMesher.BuildUnityMeshZeroGc(
                _meshScratch,
                isVariantKind ? $"Mesh_Int_Shared_{kind}_{variantKey:X}" : $"Mesh_Int_Shared_{kind}");
            if (isVariantKind)
            {
                _sharedFixtureVariantMeshes[variantKey] = shared;
                if (!_sharedFixtureMeshes.ContainsKey(kind)) _sharedFixtureMeshes[kind] = shared;
            }
            else
            {
                _sharedFixtureMeshes[kind] = shared;
            }
            return shared;
        }

        private static bool TryConsumeSpecificKit(Stage1VisualHotbarAndInventoryUi ui, InventoryItemKind kind, byte preferredSubId, out byte consumedSubId)
        {
            consumedSubId = preferredSubId;
            VisualInventorySlot active = ui.GetActiveHotbarSlot();
            if (!active.IsEmpty && active.Kind == kind && (preferredSubId == 255 || active.SubId == preferredSubId))
            {
                if (ui.TryConsumeActiveHotbarSlot(1))
                {
                    consumedSubId = active.SubId;
                    return true;
                }
            }
            if (preferredSubId != 255 && ui.TryConsumeItemFromInventory(kind, preferredSubId, 1, ignoreSubId: false))
            {
                consumedSubId = preferredSubId;
                return true;
            }
            if (preferredSubId == 255 && ui.TryConsumeItemFromInventory(kind, 0, 1, ignoreSubId: true))
            {
                consumedSubId = 0;
                return true;
            }
            return false;
        }

        private bool TryConsumeWoodBoardOrLogSource(
            Vector3 worldPos,
            Stage1HolsterAndBackpackController holster,
            int neededBoards,
            int fallbackFirewood,
            out string missingSummary)
        {
            missingSummary = string.Empty;
            var ui = holster.InventoryUi;

            // 1) Kucaktaki fiziksel tasima (PhysicalCarry: TimberBoardStack veya RoundLog)
            if (holster.PhysicalCarry.IsCarrying)
            {
                if (holster.PhysicalCarry.Kind == CarryKind.TimberBoardStack && holster.PhysicalCarry.TotalUnitCount >= neededBoards)
                {
                    if (holster.PhysicalCarryRef.TryDepositMatchingUnits(expectedItemKindId: 0, maxUnitsToDeposit: neededBoards, out _, emitLog: false) >= neededBoards)
                    {
                        if (!holster.PhysicalCarry.IsCarrying) holster.CarryCore.ClearAllShoulderCargo();
                        holster.RecalculateTotalCarriedMassKg(0f);
                        return true;
                    }
                }
                else if (holster.PhysicalCarry.Kind == CarryKind.RoundLog)
                {
                    holster.ClearCarriedShoulderLog();
                    holster.RecalculateTotalCarriedMassKg(0f);
                    return true;
                }
            }

            // 2) Yakindaki santiye kereste/kutuk paleti (<= 8.0m)
            if (SitePileRegistryRef != null)
            {
                SysVec3 p = new SysVec3(worldPos.x, worldPos.y, worldPos.z);
                if (SitePileRegistryRef.TryFindNearestSitePile(p, 8.0f, out SiteMaterialPileRecord timberPile, filterKind: SiteMaterialPileKind.TimberStack, requireStock: true) &&
                    timberPile.CurrentCount >= neededBoards &&
                    SitePileRegistryRef.TryConsumeFromSpecificSitePile(timberPile.Id, neededBoards, out _))
                {
                    return true;
                }
                if (SitePileRegistryRef.TryFindNearestSitePile(p, 8.0f, out SiteMaterialPileRecord logPile, filterKind: SiteMaterialPileKind.LogStack, requireStock: true) &&
                    logPile.CurrentCount >= 1 &&
                    SitePileRegistryRef.TryConsumeFromSpecificSitePile(logPile.Id, 1, out _))
                {
                    return true;
                }
            }

            // 3) Ham Survival canta malzemeleri (SplitFirewood veya mevcutsa TimberPlank)
            int havePlanks = ui.CountItemInInventory(InventoryItemKind.TimberPlank, 0, ignoreSubId: true);
            if (havePlanks >= neededBoards && ui.TryConsumeItemFromInventory(InventoryItemKind.TimberPlank, 0, neededBoards, ignoreSubId: true))
                return true;

            int haveFirewood = ui.CountItemInInventory(InventoryItemKind.SplitFirewood, 0, ignoreSubId: true);
            if (haveFirewood >= fallbackFirewood && ui.TryConsumeItemFromInventory(InventoryItemKind.SplitFirewood, 0, fallbackFirewood, ignoreSubId: true))
                return true;

            missingSummary = $"Kucakta {neededBoards}× Tahta / 1× Kütük, yakında (8m) Kereste/Kütük Paleti VEYA {fallbackFirewood}× Yarma Odun ({haveFirewood}/{fallbackFirewood})";
            return false;
        }

        private bool TryConsumeFixtureMaterials(
            InteriorFixtureKind kind,
            Vector3 worldPos,
            Stage1HolsterAndBackpackController holster,
            out string missing,
            out byte placedSubId)
        {
            missing = string.Empty;
            placedSubId = 0;
            var ui = holster.InventoryUi;

            switch (kind)
            {
                case InteriorFixtureKind.HingedDoor:
                    // Gercek uretilmis kapi kiti zorunlu (held DoorKit dahil SubId 0..3!)
                    if (TryConsumeSpecificKit(ui, InventoryItemKind.DoorKit, 255, out placedSubId))
                        return true;
                    missing = "🚪 Kapı kurmak için önce Bıçkı Sehpasında (veya İlkel Bez Örtüde) Kapı Kiti üretmelisin!";
                    return false;

                case InteriorFixtureKind.WindowShutter:
                    if (TryConsumeSpecificKit(ui, InventoryItemKind.WindowKit, 255, out placedSubId))
                        return true;
                    missing = "🪟 Pencere kepengi için önce Bıçkı Sehpasında (veya Bez Örtüde) Pencere Kiti üretmelisin!";
                    return false;

                case InteriorFixtureKind.SawhorseBench:
                {
                    if (TryConsumeSpecificKit(ui, InventoryItemKind.InteriorFurnitureKit, 1, out placedSubId))
                        return true;
                    // Survival ham malzeme yolu: 2x Yarma Odun (veya fiziksel kutuk/palet) + 2x Dal + 2x Bitki Lifi (yasakli canta kiti gerekmez!)
                    int shSticks = ui.CountItemInInventory(InventoryItemKind.Stick, 0, ignoreSubId: true);
                    int shFiber = ui.CountItemInInventory(InventoryItemKind.PlantFiber, 0, ignoreSubId: true);
                    if (shSticks >= 2 && shFiber >= 2 &&
                        TryConsumeWoodBoardOrLogSource(worldPos, holster, neededBoards: 2, fallbackFirewood: 2, out _))
                    {
                        ui.TryConsumeItemFromInventory(InventoryItemKind.Stick, 0, 2, ignoreSubId: true);
                        ui.TryConsumeItemFromInventory(InventoryItemKind.PlantFiber, 0, 2, ignoreSubId: true);
                        return true;
                    }
                    int shWood = ui.CountItemInInventory(InventoryItemKind.SplitFirewood, 0, ignoreSubId: true);
                    missing = $"🪚 Bıçkı Sehpası için 2× Yarma Odun ({shWood}/2) [veya Kütük/Kereste Paleti] + 2× Dal ({shSticks}/2) + 2× Bitki Lifi ({shFiber}/2) gerekir!";
                    return false;
                }

                case InteriorFixtureKind.CarpentryAssemblyBench:
                {
                    if (TryConsumeSpecificKit(ui, InventoryItemKind.InteriorFurnitureKit, GetKitSubIdForFixture(kind), out placedSubId) ||
                        TryConsumeSpecificKit(ui, InventoryItemKind.InteriorFurnitureKit, 0, out placedSubId))
                        return true;
                    int cbSticks = ui.CountItemInInventory(InventoryItemKind.Stick, 0, ignoreSubId: true);
                    int cbFiber = ui.CountItemInInventory(InventoryItemKind.PlantFiber, 0, ignoreSubId: true);
                    if (cbSticks >= 2 && cbFiber >= 2 &&
                        TryConsumeWoodBoardOrLogSource(worldPos, holster, neededBoards: 2, fallbackFirewood: 4, out _))
                    {
                        ui.TryConsumeItemFromInventory(InventoryItemKind.Stick, 0, 2, ignoreSubId: true);
                        ui.TryConsumeItemFromInventory(InventoryItemKind.PlantFiber, 0, 2, ignoreSubId: true);
                        return true;
                    }
                    missing = $"🪚 Marangozluk Montaj Tezgâhı için 2× Tahta (Kucak/Kereste Paleti veya 4× Yarma Odun) + 2× Dal ({cbSticks}/2) + 2× Bitki Lifi ({cbFiber}/2) gerekir!";
                    return false;
                }

                case InteriorFixtureKind.BlacksmithWeldingBench:
                {
                    if (TryConsumeSpecificKit(ui, InventoryItemKind.InteriorFurnitureKit, GetKitSubIdForFixture(kind), out placedSubId) ||
                        TryConsumeSpecificKit(ui, InventoryItemKind.InteriorFurnitureKit, 0, out placedSubId))
                        return true;
                    int ironCnt = ui.CountItemInInventory(InventoryItemKind.WroughtIronBar, 0, ignoreSubId: true)
                                + ui.CountItemInInventory(InventoryItemKind.MetalIngot, 0, ignoreSubId: true)
                                + ui.CountItemInInventory(InventoryItemKind.IronHardware, 0, ignoreSubId: true)
                                + ui.CountItemInInventory(InventoryItemKind.WroughtIronNail, 0, ignoreSubId: true);
                    int stoneCnt = ui.CountItemInInventory(InventoryItemKind.RoughStoneChunk, 0, ignoreSubId: true);
                    bool hasMetalOrStone = ironCnt >= 2 || stoneCnt >= 4;
                    if (hasMetalOrStone &&
                        TryConsumeWoodBoardOrLogSource(worldPos, holster, neededBoards: 2, fallbackFirewood: 4, out _))
                    {
                        if (ironCnt >= 2)
                        {
                            int rem = 2;
                            int takeBar = Mathf.Min(rem, ui.CountItemInInventory(InventoryItemKind.WroughtIronBar, 0, ignoreSubId: true));
                            if (takeBar > 0 && ui.TryConsumeItemFromInventory(InventoryItemKind.WroughtIronBar, 0, takeBar, ignoreSubId: true)) rem -= takeBar;
                            if (rem > 0)
                            {
                                int takeIngot = Mathf.Min(rem, ui.CountItemInInventory(InventoryItemKind.MetalIngot, 0, ignoreSubId: true));
                                if (takeIngot > 0 && ui.TryConsumeItemFromInventory(InventoryItemKind.MetalIngot, 0, takeIngot, ignoreSubId: true)) rem -= takeIngot;
                            }
                            if (rem > 0)
                            {
                                int takeHw = Mathf.Min(rem, ui.CountItemInInventory(InventoryItemKind.IronHardware, 0, ignoreSubId: true));
                                if (takeHw > 0 && ui.TryConsumeItemFromInventory(InventoryItemKind.IronHardware, 0, takeHw, ignoreSubId: true)) rem -= takeHw;
                            }
                            if (rem > 0) ui.TryConsumeItemFromInventory(InventoryItemKind.WroughtIronNail, 0, rem, ignoreSubId: true);
                        }
                        else
                        {
                            ui.TryConsumeItemFromInventory(InventoryItemKind.RoughStoneChunk, 0, 4, ignoreSubId: true);
                        }
                        return true;
                    }
                    missing = $"⚒️ Demirci / Kaynak Tezgâhı için (2× Demir [{ironCnt}/2] veya 4× Taş [{stoneCnt}/4]) + 2× Tahta (Palet/Kucak veya 4× Yarma Odun) gerekir!";
                    return false;
                }

                case InteriorFixtureKind.WoodBed:
                    if (TryConsumeSpecificKit(ui, InventoryItemKind.InteriorFurnitureKit, 2, out placedSubId) ||
                        TryConsumeSpecificKit(ui, InventoryItemKind.InteriorFurnitureKit, 5, out placedSubId) ||
                        TryConsumeSpecificKit(ui, InventoryItemKind.InteriorFurnitureKit, 0, out placedSubId))
                        return true;
                    if (ui.CountItemInInventory(InventoryItemKind.PlantFiber, 0, ignoreSubId: true) >= 4 &&
                        TryConsumeWoodBoardOrLogSource(worldPos, holster, neededBoards: 2, fallbackFirewood: 4, out _))
                    {
                        ui.TryConsumeItemFromInventory(InventoryItemKind.PlantFiber, 0, 4, ignoreSubId: true);
                        return true;
                    }
                    missing = "🛏️ Yatak için 2× Tahta (Kucak/Palet veya 4× Yarma Odun) + 4× Bitki Lifi gerekir!";
                    return false;

                case InteriorFixtureKind.StorageChest:
                    if (TryConsumeSpecificKit(ui, InventoryItemKind.InteriorFurnitureKit, 3, out placedSubId) ||
                        TryConsumeSpecificKit(ui, InventoryItemKind.InteriorFurnitureKit, 0, out placedSubId))
                        return true;
                    if (ui.CountItemInInventory(InventoryItemKind.PlantFiber, 0, ignoreSubId: true) >= 2 &&
                        TryConsumeWoodBoardOrLogSource(worldPos, holster, neededBoards: 4, fallbackFirewood: 4, out _))
                    {
                        ui.TryConsumeItemFromInventory(InventoryItemKind.PlantFiber, 0, 2, ignoreSubId: true);
                        return true;
                    }
                    missing = "📦 Eşya Sandığı için 4× Tahta (Kucak/Palet veya 4× Yarma Odun) + 2× Bitki Lifi gerekir!";
                    return false;

                case InteriorFixtureKind.TableAndBench:
                    if (TryConsumeSpecificKit(ui, InventoryItemKind.InteriorFurnitureKit, 4, out placedSubId) ||
                        TryConsumeSpecificKit(ui, InventoryItemKind.InteriorFurnitureKit, 0, out placedSubId))
                        return true;
                    if (ui.CountItemInInventory(InventoryItemKind.Stick, 0, ignoreSubId: true) >= 2 &&
                        TryConsumeWoodBoardOrLogSource(worldPos, holster, neededBoards: 2, fallbackFirewood: 4, out _))
                    {
                        ui.TryConsumeItemFromInventory(InventoryItemKind.Stick, 0, 2, ignoreSubId: true);
                        return true;
                    }
                    missing = "🪑 Masa & Bank için 2× Tahta (Kucak/Palet veya 4× Yarma Odun) + 2× Dal gerekir!";
                    return false;

                case InteriorFixtureKind.StoneFireplaceWithChimney:
                    if (ui.TryConsumeItemFromInventory(InventoryItemKind.FireplaceChimneyKit, 0, 1, ignoreSubId: true))
                        return true;
                    int stones = ui.CountItemInInventory(InventoryItemKind.RoughStoneChunk, 0, ignoreSubId: true)
                               + ui.CountItemInInventory(InventoryItemKind.VoxelBlock, MaterialIdCatalog.Stone);
                    int binders = ui.CountItemInInventory(InventoryItemKind.CobMudBall, 0, ignoreSubId: true)
                                + ui.CountItemInInventory(InventoryItemKind.ClayLump, 0, ignoreSubId: true)
                                + ui.CountItemInInventory(InventoryItemKind.LooseDirtClod, 0, ignoreSubId: true);
                    if (stones >= 4 && binders >= 1)
                    {
                        int stoneRem = 4;
                        int takeRough = Mathf.Min(stoneRem, ui.CountItemInInventory(InventoryItemKind.RoughStoneChunk, 0, ignoreSubId: true));
                        if (takeRough > 0 && ui.TryConsumeItemFromInventory(InventoryItemKind.RoughStoneChunk, 0, takeRough, ignoreSubId: true)) stoneRem -= takeRough;
                        if (stoneRem > 0) ui.TryConsumeItemFromInventory(InventoryItemKind.VoxelBlock, MaterialIdCatalog.Stone, stoneRem);

                        if (!ui.TryConsumeItemFromInventory(InventoryItemKind.CobMudBall, 0, 1, ignoreSubId: true) &&
                            !ui.TryConsumeItemFromInventory(InventoryItemKind.ClayLump, 0, 1, ignoreSubId: true))
                            ui.TryConsumeItemFromInventory(InventoryItemKind.LooseDirtClod, 0, 1, ignoreSubId: true);
                        return true;
                    }
                    missing = $"🔥 Taş Şömine Ocak Tabanı (Aşama 1/3) için 1x Şömine Kiti VEYA (4x Taş [{stones}/4] + 1x Kil/Harç [{binders}/1]) gerekir!";
                    return false;

                case InteriorFixtureKind.WallTorchSconce:
                default:
                {
                    byte kitSub = GetKitSubIdForFixture(kind);
                    if (kitSub != 0 && TryConsumeSpecificKit(ui, InventoryItemKind.InteriorFurnitureKit, kitSub, out placedSubId))
                        return true;
                    if (TryConsumeSpecificKit(ui, InventoryItemKind.InteriorFurnitureKit, 0, out placedSubId))
                        return true;

                    if (kind == InteriorFixtureKind.WallTorchSconce || kind == InteriorFixtureKind.OilTallowLamp)
                    {
                        int sticks = ui.CountItemInInventory(InventoryItemKind.Stick, 0, ignoreSubId: true)
                                   + ui.CountItemInInventory(InventoryItemKind.SplitFirewood, 0, ignoreSubId: true);
                        int fibers = ui.CountItemInInventory(InventoryItemKind.PlantFiber, 0, ignoreSubId: true);
                        if (sticks >= 1 && fibers >= 1)
                        {
                            if (!ui.TryConsumeItemFromInventory(InventoryItemKind.Stick, 0, 1, ignoreSubId: true))
                                ui.TryConsumeItemFromInventory(InventoryItemKind.SplitFirewood, 0, 1, ignoreSubId: true);
                            ui.TryConsumeItemFromInventory(InventoryItemKind.PlantFiber, 0, 1, ignoreSubId: true);
                            return true;
                        }
                        missing = $"🕯️ Işık/Kandil için en az 1x Dal ({sticks}/1) + 1x Bitki Lifi ({fibers}/1) gerekir!";
                        return false;
                    }

                    int haveSticks = ui.CountItemInInventory(InventoryItemKind.Stick, 0, ignoreSubId: true);
                    int haveFib = ui.CountItemInInventory(InventoryItemKind.PlantFiber, 0, ignoreSubId: true);
                    if (kind == InteriorFixtureKind.WovenRugAndHideMat && haveFib >= 6)
                    {
                        ui.TryConsumeItemFromInventory(InventoryItemKind.PlantFiber, 0, 6, ignoreSubId: true);
                        return true;
                    }
                    if (haveSticks >= 2 &&
                        TryConsumeWoodBoardOrLogSource(worldPos, holster, neededBoards: 2, fallbackFirewood: 3, out _))
                    {
                        ui.TryConsumeItemFromInventory(InventoryItemKind.Stick, 0, 2, ignoreSubId: true);
                        return true;
                    }
                    missing = $"🪚 {kind} için 2× Tahta (Kucak/Kereste Paleti veya 3× Yarma Odun) + 2× Dal ({haveSticks}/2) gerekir!";
                    return false;
                }
            }
        }

        private static void TryInsertTopBudget(
            int[] indices,
            float[] distSqs,
            ref int count,
            int maxCount,
            ref int maxSlotIdx,
            ref float maxSlotDistSq,
            int candidateIndex,
            float candidateDistSq)
        {
            if (count < maxCount)
            {
                indices[count] = candidateIndex;
                distSqs[count] = candidateDistSq;
                if (candidateDistSq > maxSlotDistSq)
                {
                    maxSlotDistSq = candidateDistSq;
                    maxSlotIdx = count;
                }
                count++;
                return;
            }

            if (candidateDistSq >= maxSlotDistSq || maxSlotIdx < 0) return;

            indices[maxSlotIdx] = candidateIndex;
            distSqs[maxSlotIdx] = candidateDistSq;

            float newMax = -1f;
            int newMaxIdx = 0;
            for (int i = 0; i < count; i++)
            {
                if (distSqs[i] > newMax)
                {
                    newMax = distSqs[i];
                    newMaxIdx = i;
                }
            }
            maxSlotDistSq = newMax;
            maxSlotIdx = newMaxIdx;
        }

        /// <summary>
        /// Her karede tum sominelerin hava girisini &amp; baca ust cikisini denetler, cekis/O2/bogulma simule eder
        /// ve acik bacadan (veya tikanmissa odanin icine) 0-GC havuzlu 3B duman parcaciklari yayar.
        /// </summary>
        public void StepFireplaceSmokeAndAirflow(
            float dt,
            Stage1RigidTimberBridge? rigidTimberBridge,
            Dictionary<(int cx, int cz), uint[]>? worldChunks,
            Vector3 windVelocity,
            Material? sharedMat,
            out string? hazardAlert,
            bool isRaining = false,
            Vector3? playerPos = null)
        {
            hazardAlert = null;
            float safeDt = Mathf.Clamp(dt, 0f, 0.25f);
            bool doLightCull = playerPos.HasValue && Time.unscaledTime >= _nextLightCullTime;
            if (doLightCull)
            {
                _nextLightCullTime = Time.unscaledTime + 0.25f;
            }
            bool anyLitFireplace = false;
            if (doLightCull)
            {
                int topFixCount = 0;
                int topFixMaxIdx = -1;
                float topFixMaxDist = -1f;
                int topLightCount = 0;
                int topLightMaxIdx = -1;
                float topLightMaxDist = -1f;
                Vector3 pPos = playerPos!.Value;

                for (int f = 0; f < _fixtures.Count; f++)
                {
                    InteriorFixture fItem = _fixtures[f];
                    fItem.VisualBudgetAllowed = false;
                    fItem.PointLightBudgetAllowed = false;

                    bool isLitFireplace = fItem.Kind == InteriorFixtureKind.StoneFireplaceWithChimney && fItem.IsOpenOrLit;
                    if (isLitFireplace) anyLitFireplace = true;

                    float dSq = (fItem.Position - pPos).sqrMagnitude;
                    if (fItem.RootGo != null && (dSq <= 42f * 42f || isLitFireplace))
                    {
                        TryInsertTopBudget(
                            _topFixtureIndices, _topFixtureDistSq,
                            ref topFixCount, MaxActiveFixtureGameObjects,
                            ref topFixMaxIdx, ref topFixMaxDist,
                            f, dSq);
                    }

                    if (fItem.PointLight != null && fItem.IsOpenOrLit)
                    {
                        bool wantsLight = fItem.Kind == InteriorFixtureKind.StoneFireplaceWithChimney
                            ? (fItem.BuildStage >= 3 && dSq <= 28f * 28f)
                            : (dSq <= 26f * 26f);
                        if (wantsLight)
                        {
                            TryInsertTopBudget(
                                _topLightIndices, _topLightDistSq,
                                ref topLightCount, MaxActivePointLights,
                                ref topLightMaxIdx, ref topLightMaxDist,
                                f, dSq);
                        }
                    }
                }

                for (int k = 0; k < topFixCount; k++)
                {
                    _fixtures[_topFixtureIndices[k]].VisualBudgetAllowed = true;
                }
                for (int k = 0; k < topLightCount; k++)
                {
                    _fixtures[_topLightIndices[k]].PointLightBudgetAllowed = true;
                }
                for (int f = 0; f < _fixtures.Count; f++)
                {
                    InteriorFixture fItem = _fixtures[f];
                    if (fItem.RootGo != null && fItem.RootGo.activeSelf != fItem.VisualBudgetAllowed)
                    {
                        fItem.RootGo.SetActive(fItem.VisualBudgetAllowed);
                    }
                    if (fItem.PointLight != null && fItem.Kind != InteriorFixtureKind.StoneFireplaceWithChimney)
                    {
                        bool shouldLight = fItem.VisualBudgetAllowed && fItem.PointLightBudgetAllowed;
                        if (fItem.PointLight.enabled != shouldLight) fItem.PointLight.enabled = shouldLight;
                    }
                }
            }
            else
            {
                for (int f = 0; f < _fixtures.Count; f++)
                {
                    InteriorFixture fItem = _fixtures[f];
                    if (fItem.Kind == InteriorFixtureKind.StoneFireplaceWithChimney && fItem.IsOpenOrLit)
                    {
                        anyLitFireplace = true;
                        break;
                    }
                }
            }

            if (rigidTimberBridge != null && safeDt > 0f)
            {
                int cured = rigidTimberBridge.StepWallPlasterCuring(safeDt, anyLitFireplace);
                if (cured > 0) RecomputeThermalState(rigidTimberBridge);
                StepUnsupportedFixturesGravity(safeDt, rigidTimberBridge, worldChunks);
            }
            if (safeDt > 0f)
            {
                StepCompositeDoorDynamics(safeDt, rigidTimberBridge, windVelocity, isRaining, ref hazardAlert);
            }

            _airflowAccumDt += safeDt;
            bool doAirflowStep = Time.unscaledTime >= _nextAirflowStepTime;
            if (doAirflowStep)
            {
                _nextAirflowStepTime = Time.unscaledTime + 0.25f;
                float airDt = _airflowAccumDt;
                _airflowAccumDt = 0f;

                float maxAirSq = FireplaceAirflowMaxRadiusM * FireplaceAirflowMaxRadiusM;
                for (int f = 0; f < _fixtures.Count; f++)
                {
                    var fxItem = _fixtures[f];
                    if (fxItem.Kind == InteriorFixtureKind.FirewoodDryingRack)
                        fxItem.DrynessOrFill01 = TimberPlankAndCabinSystems.StepFirewoodDrying(fxItem.DrynessOrFill01, anyLitFireplace, airDt);
                    else if (isRaining && fxItem.Kind == InteriorFixtureKind.RainWaterBarrel)
                    {
                        if (playerPos.HasValue && (fxItem.Position - playerPos.Value).sqrMagnitude > maxAirSq) continue;
                        bool hasGutter = false, underEave = false, blocked = false;
                        rigidTimberBridge?.ClassifyRainBarrelRoofContext(fxItem.Position, out hasGutter, out underEave, out blocked);
                        if (!blocked)
                        {
                            float rateMult = hasGutter ? 3.0f : (underEave ? 1.5f : 1.0f);
                            fxItem.DrynessOrFill01 = TimberPlankAndCabinSystems.StepRainBarrelFill(
                                fxItem.DrynessOrFill01, true, hasGutter, airDt * (hasGutter ? 1.0f : rateMult));
                        }
                    }
                    else if (isRaining && fxItem.Kind == InteriorFixtureKind.MortarMixingTrough)
                    {
                        if (playerPos.HasValue && (fxItem.Position - playerPos.Value).sqrMagnitude > maxAirSq) continue;
                        bool hasG = false, underE = false, blocked = false;
                        rigidTimberBridge?.ClassifyRainBarrelRoofContext(fxItem.Position, out hasG, out underE, out blocked);
                        if (!blocked)
                        {
                            fxItem.WaterLiters = Mathf.Min(12f, fxItem.WaterLiters + airDt * 0.25f);
                        }
                    }
                    else if (fxItem.Kind == InteriorFixtureKind.HearthPotAndDryingPole)
                        fxItem.DrynessOrFill01 = TimberPlankAndCabinSystems.StepHearthDryingPole(fxItem.DrynessOrFill01, anyLitFireplace, airDt);
                }

                int totalFixtures = _fixtures.Count;
                int processedFireplaces = 0;
                if (totalFixtures > 0)
                {
                    if (_fireplaceAirflowCursor >= totalFixtures) _fireplaceAirflowCursor = 0;
                    for (int step = 0; step < totalFixtures && processedFireplaces < MaxFireplacesPerAirflowStep; step++)
                    {
                        int i = (_fireplaceAirflowCursor + step) % totalFixtures;
                        InteriorFixture fx = _fixtures[i];
                        if (fx.Kind != InteriorFixtureKind.StoneFireplaceWithChimney) continue;
                        if (fx.BuildStage < 3) continue;
                        if (playerPos.HasValue && (fx.Position - playerPos.Value).sqrMagnitude > maxAirSq)
                        {
                            if (fx.PointLight != null && fx.PointLight.enabled) fx.PointLight.enabled = false;
                            if (fx.FlameGo != null && fx.FlameGo.activeSelf) fx.FlameGo.SetActive(false);
                            continue;
                        }
                        processedFireplaces++;
                        _fireplaceAirflowCursor = (i + 1) % totalFixtures;

                    if (fx.IsOpenOrLit && fx.FuelRemainingSec > 0f)
                    {
                        fx.FuelRemainingSec = Mathf.Max(0f, fx.FuelRemainingSec - airDt);
                        if (fx.FuelRemainingSec <= 0f)
                        {
                            fx.IsOpenOrLit = false;
                            if (fx.PointLight != null) fx.PointLight.enabled = false;
                            if (fx.FlameGo != null) fx.FlameGo.SetActive(false);
                            RecomputeThermalState(rigidTimberBridge, fx.Position);
                            hazardAlert ??= "🔥 Şömine yakıtı tükendi ve söndü — yeni odun ekleyin!";
                            continue;
                        }
                    }

                    Quaternion rotY = Quaternion.Euler(0f, fx.BaseYawDeg, 0f);
                    // 1) Ocak onunden hava girisi kontrolu (tikanirsa O2 duser)
                    Vector3 intakeProbe = fx.Position + rotY * new Vector3(0f, 0.55f, -0.82f);
                    bool hasAirIntake = !IsPointBlockedByWorldOrTimber(intakeProbe, 0.20f, fx.Position.y + 0.15f, rigidTimberBridge, worldChunks);

                    // 2) Baca ust borusu + 4 yatay acik cikis penceresi kontrolu (tikanirsa duman geri teper & soner)
                    Vector3 flueMouth = fx.Position + new Vector3(0f, fx.ChimneyTopLocalY + 0.16f, 0f);
                    bool boreBlocked = IsPointBlockedByWorldOrTimber(flueMouth, 0.16f, fx.Position.y + fx.ChimneyTopLocalY - 0.10f, rigidTimberBridge, worldChunks);
                    int openVents = 0;
                    if (!boreBlocked)
                    {
                        if (!IsPointBlockedByWorldOrTimber(flueMouth + new Vector3( 0.64f, 0.02f, 0f), 0.18f, fx.Position.y + fx.ChimneyTopLocalY - 0.05f, rigidTimberBridge, worldChunks)) openVents++;
                        if (!IsPointBlockedByWorldOrTimber(flueMouth + new Vector3(-0.64f, 0.02f, 0f), 0.18f, fx.Position.y + fx.ChimneyTopLocalY - 0.05f, rigidTimberBridge, worldChunks)) openVents++;
                        if (!IsPointBlockedByWorldOrTimber(flueMouth + new Vector3(0f, 0.02f,  0.64f), 0.18f, fx.Position.y + fx.ChimneyTopLocalY - 0.05f, rigidTimberBridge, worldChunks)) openVents++;
                        if (!IsPointBlockedByWorldOrTimber(flueMouth + new Vector3(0f, 0.02f, -0.64f), 0.18f, fx.Position.y + fx.ChimneyTopLocalY - 0.05f, rigidTimberBridge, worldChunks)) openVents++;
                    }
                    bool hasClearExhaust = fx.HasChimney && !boreBlocked && openVents >= 2;

                    fx.Combustion = TimberCabinInteriorSystem.StepChimneyCombustion(
                        in fx.Combustion,
                        fx.IsOpenOrLit,
                        hasAirIntake,
                        hasClearExhaust,
                        fx.ChimneyTopLocalY,
                        airDt);

                    if (fx.Combustion.ExtinguishedByChoke != 0 && fx.IsOpenOrLit)
                    {
                        fx.IsOpenOrLit = false;
                        if (fx.PointLight != null) fx.PointLight.enabled = false;
                        if (fx.FlameGo != null) fx.FlameGo.SetActive(false);
                        RecomputeThermalState(rigidTimberBridge, fx.Position);
                        hazardAlert = !hasClearExhaust
                            ? "💨 Baca çıkışı tıkalı — duman odaya doldu ve şömine oksijensizlikten söndü!"
                            : "💨 Şömine hava girişi kapatıldığı için ateş boğularak söndü!";
                    }

                    if (fx.IsOpenOrLit)
                    {
                        float flicker = 0.88f + 0.16f * Mathf.Sin(Time.time * 11.5f + fx.Id);
                        float oxyScale = Mathf.Clamp(fx.Combustion.Oxygen01, 0.20f, 1.0f);
                        if (fx.PointLight != null)
                        {
                            bool inLightRange = !playerPos.HasValue || (fx.PointLightBudgetAllowed && (fx.Position - playerPos.Value).sqrMagnitude <= 28f * 28f);
                            fx.PointLight.enabled = inLightRange;
                            if (inLightRange)
                            {
                                fx.PointLight.intensity = 3.6f * oxyScale * flicker;
                            }
                        }
                        if (fx.FlameGo != null)
                        {
                            fx.FlameGo.SetActive(true);
                            fx.FlameGo.transform.localScale = new Vector3(
                                0.85f + 0.25f * oxyScale,
                                (0.55f + 0.65f * oxyScale) * flicker,
                                0.85f + 0.25f * oxyScale);
                        }

                        fx.SmokeEmitAccum += airDt;
                        if (fx.SmokeEmitAccum >= 0.22f)
                        {
                            fx.SmokeEmitAccum = 0f;
                            if (hasClearExhaust)
                            {
                                // Gercek acik baca tepesinden ruzgarla suzulup yukselen beyaz/gri duman!
                                Vector3 exitPos = fx.Position + new Vector3(
                                    Mathf.Sin(Time.time * 2.7f + fx.Id) * 0.14f,
                                    fx.ChimneyTopLocalY + 0.10f,
                                    Mathf.Cos(Time.time * 3.1f + fx.Id) * 0.14f);
                                Vector3 vel = new Vector3(
                                    windVelocity.x * 0.45f + Mathf.Sin(Time.time * 1.9f) * 0.15f,
                                    1.35f + fx.Combustion.StackDraft01 * 0.85f,
                                    windVelocity.z * 0.45f + Mathf.Cos(Time.time * 2.3f) * 0.15f);
                                SpawnOrRecycleSmokePuff(exitPos, vel, isDarkIndoor: false, baseScale: 0.28f, maxLife: 2.8f, sharedMat);
                            }
                            else
                            {
                                // Tikanma -> koyu duman ocak agzindan geriye odanin icine yayilir!
                                Vector3 spillPos = fx.Position + rotY * new Vector3(Mathf.Sin(Time.time * 4.0f) * 0.22f, 1.18f, -0.66f);
                                Vector3 vel = rotY * new Vector3(0f, 0.65f, -0.45f);
                                SpawnOrRecycleSmokePuff(spillPos, vel, isDarkIndoor: true, baseScale: 0.34f, maxLife: 2.2f, sharedMat);
                            }
                        }
                    }
                    else
                    {
                        if (fx.FlameGo != null && fx.FlameGo.activeSelf) fx.FlameGo.SetActive(false);
                        if (fx.PointLight != null && fx.PointLight.enabled) fx.PointLight.enabled = false;
                    }
                }
                }
            }

            // Aktif duman parcaciklarini adimla (0 GC)
            for (int s = 0; s < _smokePool.Length; s++)
            {
                ref SmokePuffSlot slot = ref _smokePool[s];
                if (!slot.Active || slot.Go == null) continue;
                slot.Age += safeDt;
                if (slot.Age >= slot.MaxLife)
                {
                    slot.Active = false;
                    slot.Go.SetActive(false);
                    continue;
                }
                float t = slot.Age / slot.MaxLife;
                slot.Position += slot.Velocity * safeDt;
                slot.Velocity *= Mathf.Max(0f, 1f - 0.18f * safeDt);
                float grow = slot.BaseScale * (0.65f + t * 2.15f) * (t > 0.72f ? (1f - t) / 0.28f : 1f);
                slot.Go.transform.position = slot.Position;
                slot.Go.transform.Rotate(14f * safeDt, 22f * safeDt, 9f * safeDt, Space.Self);
                slot.Go.transform.localScale = Vector3.one * Mathf.Max(0.05f, grow);
            }
        }

        private static bool IsPointBlockedByWorldOrTimber(
            Vector3 worldPoint,
            float radiusM,
            float minPieceBottomY,
            Stage1RigidTimberBridge? bridge,
            Dictionary<(int cx, int cz), uint[]>? worldChunks)
        {
            if (bridge != null && bridge.IsPointBlockedBySolidTimber(worldPoint, radiusM, minPieceBottomY))
                return true;
            if (worldChunks == null) return false;

            int wx = Mathf.FloorToInt(worldPoint.x);
            int wy = Mathf.FloorToInt(worldPoint.y);
            int wz = Mathf.FloorToInt(worldPoint.z);
            if ((uint)wy >= 256u) return false;
            int cx = wx >> 4;
            int cz = wz >> 4;
            if (!worldChunks.TryGetValue((cx, cz), out uint[]? vox) || vox == null) return false;
            byte matId = VoxelBitUtility.GetMaterialId(vox[(wy << 8) | ((wz & 15) << 4) | (wx & 15)]);
            return matId != MaterialIdCatalog.Air &&
                   matId != MaterialIdCatalog.FiniteWaterSurface &&
                   matId != MaterialIdCatalog.FiniteLavaSurface;
        }

        private void EnsureSmokeAndFlameMeshes()
        {
            if (_cachedLightSmokeMesh == null)
            {
                _auxMeshScratch.Clear();
                EmitBox(_auxMeshScratch, new Vector3(-0.5f, -0.5f, -0.5f), new Vector3(0.5f, 0.5f, 0.5f), MaterialIdCatalog.LimeWashPlaster);
                _cachedLightSmokeMesh = HybridSurfaceNetsAndShapeMesher.BuildUnityMeshZeroGc(_auxMeshScratch, "Mesh_ChimneySmokeLight");
            }
            if (_cachedDarkSmokeMesh == null)
            {
                _auxMeshScratch.Clear();
                EmitBox(_auxMeshScratch, new Vector3(-0.5f, -0.5f, -0.5f), new Vector3(0.5f, 0.5f, 0.5f), MaterialIdCatalog.Basalt);
                _cachedDarkSmokeMesh = HybridSurfaceNetsAndShapeMesher.BuildUnityMeshZeroGc(_auxMeshScratch, "Mesh_ChimneySmokeDark");
            }
            if (_cachedFlameMesh == null)
            {
                _auxMeshScratch.Clear();
                EmitBox(_auxMeshScratch, new Vector3(-0.22f, 0.0f, -0.14f), new Vector3(0.22f, 0.42f, 0.14f), MaterialIdCatalog.CampfireBlock);
                EmitBox(_auxMeshScratch, new Vector3(-0.12f, 0.36f, -0.09f), new Vector3(0.12f, 0.64f, 0.09f), MaterialIdCatalog.CampfireBlock);
                _cachedFlameMesh = HybridSurfaceNetsAndShapeMesher.BuildUnityMeshZeroGc(_auxMeshScratch, "Mesh_FireplaceFlame");
            }
        }

        private void SpawnOrRecycleSmokePuff(
            Vector3 startPos,
            Vector3 velocity,
            bool isDarkIndoor,
            float baseScale,
            float maxLife,
            Material? sharedMat)
        {
            EnsureSmokeAndFlameMeshes();
            int idx = _smokeCursor;
            _smokeCursor = (_smokeCursor + 1) % _smokePool.Length;

            ref SmokePuffSlot slot = ref _smokePool[idx];
            if (slot.Go == null)
            {
                GameObject go = new GameObject($"ChimneySmokePuff_{idx}");
                slot.Go = go;
                slot.Mf = go.AddComponent<MeshFilter>();
                slot.Mr = go.AddComponent<MeshRenderer>();
                if (sharedMat != null) slot.Mr.sharedMaterial = sharedMat;
            }
            slot.Active = true;
            slot.IsDarkIndoorSmoke = isDarkIndoor;
            slot.Age = 0f;
            slot.MaxLife = maxLife;
            slot.Position = startPos;
            slot.Velocity = velocity;
            slot.BaseScale = baseScale;
            if (slot.Mf != null) slot.Mf.sharedMesh = isDarkIndoor ? _cachedDarkSmokeMesh : _cachedLightSmokeMesh;
            if (slot.Mr != null && sharedMat != null && slot.Mr.sharedMaterial == null) slot.Mr.sharedMaterial = sharedMat;
            slot.Go.transform.position = startPos;
            slot.Go.transform.localScale = Vector3.one * (baseScale * 0.65f);
            slot.Go.SetActive(true);
        }

        public bool TryBuildCrosshairOrProximityPrompt(
            Vector3 playerPos,
            Vector3 camPos,
            Vector3 camFwd,
            Stage1HolsterAndBackpackController holster,
            float nearbyWindmillOmega,
            out string titleLine,
            out string detailLine,
            out string controlsLine)
        {
            titleLine = string.Empty;
            detailLine = string.Empty;
            controlsLine = string.Empty;

            // DEC-01: HUD ipucu yalnizca merkezi '+' 3B OBB raycast vurusundan uretilir (sifir koni / sifir FindNearest fallback).
            int chosenIdx = FindTargetedOrNearestFixture(playerPos, camPos, camFwd, 3.35f);
            if (chosenIdx < 0) return false;

            InteriorFixture fx = _fixtures[chosenIdx];
            var ui = holster.InventoryUi;

            switch (fx.Kind)
            {
                case InteriorFixtureKind.SawhorseBench:
                {
                    TimberBoardSpec shSpec = ResolveSawhorseBoardSpec(fx);
                    titleLine = $"🪚 BIÇKI SEHPASI — Kesit [{(int)fx.SelectedSectionPreset + 1}/6]: {shSpec.WidthM * 100f:0.#}×{shSpec.ThicknessM * 100f:0.#} cm";
                    if (fx.HasMountedPhysicalLog && TryGetSawhorseCrossSectionPreview(fx.Position, _sawhorsePackCentersScratch, out _, out _, out string previewLine, 1.5f))
                    {
                        detailLine = previewLine;
                    }
                    else
                    {
                        detailLine = "Sehpa boş — omzunuzda gerçek kütük getirip [E] ile yatırın (Yakacak odundan tahta biçilmez!).";
                    }
                    controlsLine = "[E] Kütük Yatır / Biç (İlerleme Kalıcı)   |   [Shift+E] Sonraki Kesit (1..6)   |   [K] Sök";
                    return true;
                }
                case InteriorFixtureKind.CarpentryAssemblyBench:
                case InteriorFixtureKind.BlacksmithWeldingBench:
                {
                    int parts = fx.AssemblyBench?.OccupiedPartCount ?? 0;
                    int cap = fx.AssemblyBench?.Capacity ?? CompositeAssemblyBenchCore.MaxPartsPerBench;
                    float lenM = fx.AssemblyBench?.EffectiveTableLengthM ?? (fx.Kind == InteriorFixtureKind.BlacksmithWeldingBench ? 2.40f : 2.20f);
                    float widM = fx.AssemblyBench?.EffectiveTableWidthM ?? (fx.Kind == InteriorFixtureKind.BlacksmithWeldingBench ? 1.20f : 1.10f);
                    bool ready = fx.AssemblyBench != null && fx.AssemblyBench.IsReadyToFinalize();
                    titleLine = fx.Kind == InteriorFixtureKind.BlacksmithWeldingBench
                        ? $"⚒️ DEMİRCİ / KAYNAK TEZGÂHI ({lenM:F2}×{widM:F2}m)"
                        : $"🪚 MARANGOZLUK MONTAJ TEZGÂHI ({lenM:F2}×{widM:F2}m)";
                    detailLine = $"Yerleştirilen Parçalar: {parts}/{cap}   •   Durum: {(ready ? "✅ Kilitlemeye Hazır ([E])" : "Parça dizip çekiçle sabitleyin")}";
                    controlsLine = "[E] Çak / Kilitle   |   [Shift+E] 3.2m Uzatma Kızağı   |   [K] Parçaları Kurtar / Sök";
                    return true;
                }
                case InteriorFixtureKind.MortarMixingTrough:
                {
                    int haveCement = ui.CountItemInInventory(InventoryItemKind.PortlandCementBag, 0)
                                   + ui.CountItemInInventory(InventoryItemKind.PortlandCementBag, 1);
                    int haveAgg = ui.CountItemInInventory(InventoryItemKind.VoxelBlock, MaterialIdCatalog.CrushedLimeAggregate)
                                + ui.CountItemInInventory(InventoryItemKind.RoughStoneChunk, 0, ignoreSubId: true)
                                + ui.CountItemInInventory(InventoryItemKind.VoxelBlock, MaterialIdCatalog.Gravel)
                                + ui.CountItemInInventory(InventoryItemKind.VoxelBlock, MaterialIdCatalog.Cobblestone);
                    int haveSlaked = ui.CountItemInInventory(InventoryItemKind.SlakedLimePaste, 0, ignoreSubId: true);
                    int haveSand = ui.CountItemInInventory(InventoryItemKind.SandPile, 0, ignoreSubId: true);
                    int haveBrick = ui.CountItemInInventory(InventoryItemKind.FiredBrick, 0, ignoreSubId: true)
                                  + ui.CountItemInInventory(InventoryItemKind.VoxelBlock, MaterialIdCatalog.FiredClayBrick);
                    int haveClay = ui.CountItemInInventory(InventoryItemKind.ClayLump, 0, ignoreSubId: true)
                                 + ui.CountItemInInventory(InventoryItemKind.LooseDirtClod, 0, ignoreSubId: true);
                    int haveFib = ui.CountItemInInventory(InventoryItemKind.PlantFiber, 0, ignoreSubId: true)
                                + ui.CountItemInInventory(InventoryItemKind.LeafPile, 0, ignoreSubId: true);
                    int haveLime = ui.CountItemInInventory(InventoryItemKind.QuicklimePowder, 0, ignoreSubId: true)
                                 + ui.CountItemInInventory(InventoryItemKind.LimestoneChunk, 0, ignoreSubId: true);
                    string modeLabel = GetMortarTroughModeName(fx.SelectedRecipeIdx);
                    titleLine = $"🥣 AHŞAP HARÇ & BETON TEKNESİ • Mod: {modeLabel} (Su: {fx.WaterLiters:0.0} / 12.0 L)";
                    detailLine = $"Taze Beton: Çimento {haveCement}/1 + Kum {haveSand}/1 + Taş {haveAgg}/1  •  Kireç Harcı: Macun {haveSlaked}/2 + Kum {haveSand}/1  •  Horasan: +Tuğla {haveBrick}/1  •  Kil: {haveClay}/2+{haveFib}/2  •  Söndür: {haveLime}/1";
                    controlsLine = "[E] Karıştır (Çimento Elde = Taze Beton | Tuğla = Horasan) / Su Dök   |   [Shift+E] Harç Modu / Kireç Söndür   |   [K] Sök";
                    return true;
                }
                case InteriorFixtureKind.MechanicalSawmill:
                {
                    int haveWood = ui.CountItemInInventory(InventoryItemKind.SplitFirewood, 0, ignoreSubId: true)
                                 + ui.CountItemInInventory(InventoryItemKind.LogDebarked, 0, ignoreSubId: true)
                                 + ui.CountItemInInventory(InventoryItemKind.VoxelBlock, MaterialIdCatalog.OakWood);
                    bool powered = nearbyWindmillOmega >= TimberPlankAndCabinSystems.MinWindmillSawmillOmegaRadSec;
                    titleLine = $"⚙️ YEL DEĞİRMENLİ MEKANİK HIZAR ({(powered ? "⚡ GÜÇ AKTİF" : "⏸️ Yel Değirmeni Gücü Bekleniyor")})";
                    detailLine = $"Mil Hızı: {nearbyWindmillOmega:F2} / {TimberPlankAndCabinSystems.MinWindmillSawmillOmegaRadSec:F2} rad/s   •   Odun: {haveWood}/1 -> +6× Düz Kalas";
                    controlsLine = "[E] Tek Hamlede 6× Kalas Biç   |   [K] Sök";
                    return true;
                }
                case InteriorFixtureKind.StoneFireplaceWithChimney:
                    if (fx.BuildStage < 3)
                    {
                        titleLine = $"🔥 TAŞ ŞÖMİNE İNŞASI (Aşama {fx.BuildStage}/3)";
                        detailLine = fx.BuildStage == 1 ? "Sonraki: Ocak Kemeri & Davlumbaz (4× Kaba Taş + 1× Kil/Harç)" : "Sonraki: Çatı Üstü Baca Şaftı (4× Kaba Taş + 1× Kil/Harç)";
                        controlsLine = "[E] Taş & Harç Koy (Aşama İlerlet)   |   [K] Sök";
                    }
                    else
                    {
                        titleLine = $"🔥 TAŞ ŞÖMİNE & BACA ({(fx.IsOpenOrLit ? "YANAR DURUMDA" : "SÖNÜK")} • Yakıt: {fx.FuelRemainingSec / 60f:0.0} dk)";
                        detailLine = $"Oksijen: %{fx.Combustion.Oxygen01 * 100f:0}  •  Baca Çekişi: %{fx.Combustion.StackDraft01 * 100f:0}  •  İç Duman: %{fx.Combustion.IndoorSmoke01 * 100f:0}";
                        controlsLine = "[E] Yak / Söndür / Odun Ekle   |   [K] Sök";
                    }
                    return true;
                case InteriorFixtureKind.HingedDoor:
                {
                    float doorDeg = fx.HasCompositeDoorRecord ? fx.DoorRecord.CurrentAngleRad * Mathf.Rad2Deg : (fx.IsOpenOrLit ? 90f : 0f);
                    float doorMass = fx.HasCompositeDoorRecord ? fx.DoorRecord.MassKg : 32f;
                    string hingeLbl = fx.HasCompositeDoorRecord ? fx.DoorRecord.HingeKind.ToString() : "IronHinge";
                    titleLine = $"🚪 BİLEŞİK KAPI ({doorMass:F0} kg • {hingeLbl} • {(fx.IsBoltedLocked ? "🔒 SÜRGÜLÜ" : $"{Mathf.Abs(doorDeg):0}°")})";
                    detailLine = $"Oda Yalıtımı: %{_lastThermalState.SealFactor01 * 100f:0}   •   Z-Kuşak: {(fx.DoorRecord.HasZBrace ? "Var" : $"Yok (Sarkma {fx.DoorRecord.SagAngleRad * Mathf.Rad2Deg:F1}°)")}";
                    controlsLine = "[E] Yumuşak Aç / Kapat   |   [Shift+E] İç Sürgü   |   [K] Menteşeden Sök";
                    return true;
                }
                case InteriorFixtureKind.WindowShutter:
                    titleLine = $"🪟 KEPENKLİ PENCERE ({(fx.IsOpenOrLit ? "Açık" : "Kapalı")}{(fx.SourceSubId == 1 ? " • Kurşunlu Camlı" : (fx.HasOiledHidePane ? " • Yağlı Deri Perdeli" : ""))})";
                    detailLine = fx.SourceSubId == 1
                        ? "Kurşunlu cam pencere tam takılı (%100 rüzgâr koruması + gün ışığı)."
                        : (fx.HasOiledHidePane
                            ? "Yağlı deri perde takılı (Cam Panel ile [E] camlıya yükseltilebilir)."
                            : "Elde Cam Panel veya Ham Deri varken [E] ile cam/perde takılabilir.");
                    controlsLine = "[E] Aç / Kapat / Cam-Deri Tak   |   [Shift+E] Sürgüle   |   [K] Sök";
                    return true;
                case InteriorFixtureKind.PantryShelfAndJars:
                    titleLine = $"🏺 KİLER RAFI & TOPRAK KÜPLER ({CountOccupiedSlots(fx.StoredSlots)}/6 Dolu)";
                    detailLine = "Elde çiğ/pişmiş et, tahıl, su varken [E] ile rafa yerleştir, boş elle geri al.";
                    controlsLine = "[E] Gıda Sakla / Al   |   [K] Sök";
                    return true;
                case InteriorFixtureKind.WallToolAndWeaponRack:
                    titleLine = $"🪝 DUVAR ALET & SİLAH ASKISI ({CountOccupiedSlots(fx.StoredSlots)}/4 Asılı)";
                    detailLine = "Balta, kazma, testere, keser, mala ve kılıçları duvara 3B asar.";
                    controlsLine = "[E] Alet As / Geri Al   |   [K] Sök";
                    return true;
                case InteriorFixtureKind.RainWaterBarrel:
                    titleLine = $"🛢️ YAĞMUR SUYU FIÇISI (Doluluk: %{fx.DrynessOrFill01 * 100f:0})";
                    detailLine = "Çatı yağmur oluğu altında yağmurda dolar -> Temiz içme suyu sağlar.";
                    controlsLine = "[E] Temiz Su Al (+1×)   |   [K] Sök";
                    return true;
                case InteriorFixtureKind.FirewoodDryingRack:
                    titleLine = $"🪵 ODUN KURUTMA RAFI (Kuruluk: %{fx.DrynessOrFill01 * 100f:0})";
                    detailLine = "Şömine yanında kütükleri kurutarak yanma verimini %40 artırır ve dumanı azaltır.";
                    controlsLine = "[E] Odunları Havalandır   |   [K] Sök";
                    return true;
                case InteriorFixtureKind.HearthPotAndDryingPole:
                    titleLine = $"🍲 OCAK KAZANI & KURUTMA SIRIĞI (Hazırlık: %{fx.DrynessOrFill01 * 100f:0})";
                    detailLine = "Çantada Çiğ Et varsa şömine üzerinde dumansız pişirip tütsüler.";
                    controlsLine = "[E] Çiğ Et Pişir (+1× Pişmiş Et)   |   [K] Sök";
                    return true;
                case InteriorFixtureKind.RootCellarTrapdoor:
                    titleLine = $"🕳️ ZEMİN ALTI KİLER KAPAĞI ({(fx.IsOpenOrLit ? "Açık" : "Kapalı")} | {CountOccupiedSlots(fx.StoredSlots)}/8 Gıda)";
                    detailLine = "Serin yeraltı mahzeni ev içi gıda bozulmasını %70 yavaşlatır; gıda elde iken [E] ile sakla.";
                    controlsLine = "[E] Kapağı Aç / Kapat / Gıda Sakla   |   [K] Sök";
                    return true;
                case InteriorFixtureKind.OilTallowLamp:
                    titleLine = $"🪔 DUMANSIZ YAĞ KANDİLİ ({(fx.IsOpenOrLit ? "Aydınlık" : "Sönük")})";
                    detailLine = "Kapalı odada sıfır duman ile sıcak iç aydınlatma sağlar.";
                    controlsLine = "[E] Yak / Söndür   |   [K] Sök";
                    return true;
                case InteriorFixtureKind.StorageChest:
                    titleLine = "📦 AHŞAP EŞYA SANDIĞI (16 Yuva)";
                    detailLine = "[I] Çanta ekranında yakındaki sandık yuvalarıyla doğrudan aktarım yapılır.";
                    controlsLine = "[E] Kapağı Aç / Kapat   |   [K] Sök";
                    return true;
                case InteriorFixtureKind.WoodBed:
                    titleLine = "🛏️ AHŞAP YATAK / DÖŞEK";
                    detailLine = "Yeniden doğma noktası (SpawnPoint) ve dinlenme noktasıdır.";
                    controlsLine = "[E] Yeniden Doğma Noktasını Kaydet   |   [K] Sök";
                    return true;
                default:
                    return false;
            }
        }

        private bool HasNearbyDryFirewoodRack(Vector3 pos, float maxDist)
        {
            float maxSq = maxDist * maxDist;
            for (int i = 0; i < _fixtures.Count; i++)
            {
                if (_fixtures[i].Kind == InteriorFixtureKind.FirewoodDryingRack &&
                    _fixtures[i].DrynessOrFill01 >= 0.45f &&
                    (_fixtures[i].Position - pos).sqrMagnitude <= maxSq)
                {
                    return true;
                }
            }
            return false;
        }

        private static bool IsPantryFoodKind(InventoryItemKind kind) => kind is
            InventoryItemKind.FoodRawMeat or InventoryItemKind.FoodCookedMeat or
            InventoryItemKind.FoodWildBerries or InventoryItemKind.FoodCleanWater or
            InventoryItemKind.WildGrainBundle or InventoryItemKind.MilledFlour;

        private static bool IsRackMountableToolOrWeapon(InventoryItemKind kind) => kind is
            InventoryItemKind.ToolAxe or InventoryItemKind.ToolPickaxe or
            InventoryItemKind.ToolHandSaw or InventoryItemKind.ToolAdze or
            InventoryItemKind.ToolTrowel or InventoryItemKind.ToolShovel or
            InventoryItemKind.ToolStoneHammer or InventoryItemKind.WeaponSword;

        private static bool TryDepositOneIntoSlots(VisualInventorySlot[] slots, in VisualInventorySlot src, out int totalStored)
        {
            totalStored = 0;
            int freeIdx = -1;
            for (int i = 0; i < slots.Length; i++)
            {
                if (!slots[i].IsEmpty && slots[i].Count > 0) totalStored++;
                else if (freeIdx < 0) freeIdx = i;
            }
            if (freeIdx < 0) return false;
            var item = src;
            item.Count = 1;
            slots[freeIdx] = item;
            totalStored++;
            return true;
        }

        private static bool TryWithdrawLastFromSlots(VisualInventorySlot[]? slots, out VisualInventorySlot pulled)
        {
            pulled = default;
            if (slots == null) return false;
            for (int i = slots.Length - 1; i >= 0; i--)
            {
                if (!slots[i].IsEmpty && slots[i].Count > 0)
                {
                    pulled = slots[i];
                    slots[i] = default;
                    return true;
                }
            }
            return false;
        }

        private static int CountOccupiedSlots(VisualInventorySlot[]? slots)
        {
            if (slots == null) return 0;
            int c = 0;
            for (int i = 0; i < slots.Length; i++)
                if (!slots[i].IsEmpty && slots[i].Count > 0) c++;
            return c;
        }

        private static void EmitFireplaceMeshTris(List<FacetedVoxelTriangle> dst, byte buildStage, float clampedChimneyTop, float roofExitLocalY)
        {
            EmitBox(dst, new Vector3(-0.92f, -0.04f, -0.68f), new Vector3(0.92f, 0.14f, 0.56f), MaterialIdCatalog.CutAshlarStone);
            if (buildStage <= 1)
            {
                EmitBox(dst, new Vector3(-0.82f, 0.14f, -0.52f), new Vector3(-0.46f, 0.68f, 0.50f), MaterialIdCatalog.StoneBrick);
                EmitBox(dst, new Vector3( 0.46f, 0.14f, -0.52f), new Vector3( 0.82f, 0.68f, 0.50f), MaterialIdCatalog.StoneBrick);
                EmitBox(dst, new Vector3(-0.46f, 0.14f,  0.18f), new Vector3( 0.46f, 0.68f, 0.50f), MaterialIdCatalog.Basalt);
                return;
            }
            EmitBox(dst, new Vector3(-0.82f, 0.14f, -0.52f), new Vector3(-0.46f, 1.42f, 0.50f), MaterialIdCatalog.StoneBrick);
            EmitBox(dst, new Vector3( 0.46f, 0.14f, -0.52f), new Vector3( 0.82f, 1.42f, 0.50f), MaterialIdCatalog.StoneBrick);
            EmitBox(dst, new Vector3(-0.46f, 0.14f,  0.18f), new Vector3( 0.46f, 1.42f, 0.50f), MaterialIdCatalog.Basalt);
            EmitBox(dst, new Vector3(-0.34f, 0.15f, -0.28f), new Vector3( 0.34f, 0.30f, 0.12f), MaterialIdCatalog.OakWood);

            EmitBox(dst, new Vector3(-0.84f, 1.42f, -0.56f), new Vector3(-0.28f, 1.88f, 0.52f), MaterialIdCatalog.StoneBrick);
            EmitBox(dst, new Vector3( 0.28f, 1.42f, -0.56f), new Vector3( 0.84f, 1.88f, 0.52f), MaterialIdCatalog.StoneBrick);
            EmitBox(dst, new Vector3(-0.28f, 1.42f, -0.56f), new Vector3( 0.28f, 1.88f, -0.28f), MaterialIdCatalog.StoneBrick);
            EmitBox(dst, new Vector3(-0.28f, 1.42f,  0.28f), new Vector3( 0.28f, 1.88f,  0.52f), MaterialIdCatalog.Basalt);
            if (buildStage < 3) return;

            EmitBox(dst, new Vector3(-0.42f, 1.88f, -0.42f), new Vector3(-0.28f, clampedChimneyTop, 0.42f), MaterialIdCatalog.StoneBrick);
            EmitBox(dst, new Vector3( 0.28f, 1.88f, -0.42f), new Vector3( 0.42f, clampedChimneyTop, 0.42f), MaterialIdCatalog.StoneBrick);
            EmitBox(dst, new Vector3(-0.28f, 1.88f, -0.42f), new Vector3( 0.28f, clampedChimneyTop, -0.28f), MaterialIdCatalog.StoneBrick);
            EmitBox(dst, new Vector3(-0.28f, 1.88f,  0.28f), new Vector3( 0.28f, clampedChimneyTop,  0.42f), MaterialIdCatalog.StoneBrick);

            if (roofExitLocalY > 2.20f && roofExitLocalY < clampedChimneyTop - 0.25f)
            {
                float fMinY = roofExitLocalY - 0.14f;
                float fMaxY = roofExitLocalY + 0.14f;
                EmitBox(dst, new Vector3(-0.54f, fMinY, -0.54f), new Vector3(-0.42f, fMaxY, 0.54f), MaterialIdCatalog.Basalt);
                EmitBox(dst, new Vector3( 0.42f, fMinY, -0.54f), new Vector3( 0.54f, fMaxY, 0.54f), MaterialIdCatalog.Basalt);
                EmitBox(dst, new Vector3(-0.42f, fMinY, -0.54f), new Vector3( 0.42f, fMaxY, -0.42f), MaterialIdCatalog.Basalt);
                EmitBox(dst, new Vector3(-0.42f, fMinY,  0.42f), new Vector3( 0.42f, fMaxY,  0.54f), MaterialIdCatalog.Basalt);
            }

            float capBaseY = clampedChimneyTop;
            float capTopY = clampedChimneyTop + 0.34f;
            EmitBox(dst, new Vector3(-0.42f, capBaseY, -0.42f), new Vector3(-0.28f, capTopY, -0.28f), MaterialIdCatalog.CutAshlarStone);
            EmitBox(dst, new Vector3( 0.28f, capBaseY, -0.42f), new Vector3( 0.42f, capTopY, -0.28f), MaterialIdCatalog.CutAshlarStone);
            EmitBox(dst, new Vector3(-0.42f, capBaseY,  0.28f), new Vector3(-0.28f, capTopY,  0.42f), MaterialIdCatalog.CutAshlarStone);
            EmitBox(dst, new Vector3( 0.28f, capBaseY,  0.28f), new Vector3( 0.42f, capTopY,  0.42f), MaterialIdCatalog.CutAshlarStone);
            EmitBox(dst, new Vector3(-0.54f, capTopY, -0.54f), new Vector3( 0.54f, capTopY + 0.14f, 0.54f), MaterialIdCatalog.CutAshlarStone);
        }

        private void RebuildFireplaceMesh(InteriorFixture fx)
        {
            if (fx.RootGo == null) return;
            var mf = fx.RootGo.GetComponent<MeshFilter>();
            if (mf == null) return;
            mf.sharedMesh = GetOrCreateSharedFixtureMesh(
                InteriorFixtureKind.StoneFireplaceWithChimney,
                fx.DoorWidthM,
                fx.PanelHeightM,
                fx.BuildStage,
                fx.ChimneyTopLocalY,
                fx.RoofExitLocalY,
                fx.SourceSubId,
                fx.HasOiledHidePane);
        }

        private void RebuildWindowShutterPanel(InteriorFixture fx)
        {
            if (fx.PivotTr == null) return;
            var mf = fx.PivotTr.GetComponent<MeshFilter>();
            if (mf == null) return;
            float w = fx.DoorWidthM > 0.5f ? fx.DoorWidthM : 1.70f;
            float h = 1.05f;
            mf.sharedMesh = GetOrCreateSharedFixtureMesh(
                InteriorFixtureKind.WindowShutter,
                w,
                h,
                fx.BuildStage,
                fx.ChimneyTopLocalY,
                fx.RoofExitLocalY,
                fx.SourceSubId,
                fx.HasOiledHidePane);
        }

        private void RefreshWallToolRackVisuals(InteriorFixture fx)
        {
            if (fx.RootGo == null) return;
            fx.RackItemVisuals ??= new GameObject[4];
            Material? sharedMat = fx.RootGo.GetComponent<MeshRenderer>()?.sharedMaterial;
            for (int i = 0; i < 4; i++)
            {
                if (fx.RackItemVisuals[i] != null)
                {
                    UnityEngine.Object.Destroy(fx.RackItemVisuals[i]);
                    fx.RackItemVisuals[i] = null;
                }
                if (fx.StoredSlots == null || i >= fx.StoredSlots.Length) continue;
                var slot = fx.StoredSlots[i];
                if (slot.IsEmpty || slot.Count <= 0) continue;

                Mesh itemMesh = PhysicalItemMeshFactory.GetOrCreateMesh(
                    slot.MapToPhysicalArchetype(), slot.SubId, slot.GetEffectiveShapeDna(), out _);
                var go = new GameObject($"RackTool_{i}");
                go.transform.SetParent(fx.RootGo.transform, false);
                go.transform.localPosition = new Vector3(-0.36f + i * 0.24f, -0.06f, 0.10f);
                go.transform.localRotation = Quaternion.Euler(0f, 0f, -90f);
                go.transform.localScale = Vector3.one * 0.65f;
                go.AddComponent<MeshFilter>().sharedMesh = itemMesh;
                var mr = go.AddComponent<MeshRenderer>();
                if (sharedMat != null) mr.sharedMaterial = sharedMat;
                fx.RackItemVisuals[i] = go;
            }
        }

        private static void EmitBox(List<FacetedVoxelTriangle> dst, Vector3 min, Vector3 max, byte matId)
        {
            EmitQuad(dst, new Vector3(min.x, min.y, min.z), new Vector3(min.x, max.y, min.z), new Vector3(max.x, max.y, min.z), new Vector3(max.x, min.y, min.z), Vector3.back, matId);
            EmitQuad(dst, new Vector3(max.x, min.y, max.z), new Vector3(max.x, max.y, max.z), new Vector3(min.x, max.y, max.z), new Vector3(min.x, min.y, max.z), Vector3.forward, matId);
            EmitQuad(dst, new Vector3(min.x, min.y, max.z), new Vector3(min.x, max.y, max.z), new Vector3(min.x, max.y, min.z), new Vector3(min.x, min.y, min.z), Vector3.left, matId);
            EmitQuad(dst, new Vector3(max.x, min.y, min.z), new Vector3(max.x, max.y, min.z), new Vector3(max.x, max.y, max.z), new Vector3(max.x, min.y, max.z), Vector3.right, matId);
            EmitQuad(dst, new Vector3(min.x, max.y, min.z), new Vector3(min.x, max.y, max.z), new Vector3(max.x, max.y, max.z), new Vector3(max.x, max.y, min.z), Vector3.up, matId);
            EmitQuad(dst, new Vector3(min.x, min.y, max.z), new Vector3(min.x, min.y, min.z), new Vector3(max.x, min.y, min.z), new Vector3(max.x, min.y, max.z), Vector3.down, matId);
        }

        private static void EmitQuad(List<FacetedVoxelTriangle> dst, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n, byte matId)
        {
            var va = new SysVec3(a.x, a.y, a.z);
            var vb = new SysVec3(b.x, b.y, b.z);
            var vc = new SysVec3(c.x, c.y, c.z);
            var vd = new SysVec3(d.x, d.y, d.z);
            var vn = new SysVec3(n.x, n.y, n.z);
            dst.Add(new FacetedVoxelTriangle { V0 = va, V1 = vb, V2 = vc, Normal = vn, MaterialId = matId, FacetShade = 215, AmbientOcclusion = 255 });
            dst.Add(new FacetedVoxelTriangle { V0 = va, V1 = vc, V2 = vd, Normal = vn, MaterialId = matId, FacetShade = 215, AmbientOcclusion = 255 });
        }

        public void WriteBinaryState(System.IO.BinaryWriter bw)
        {
            if (bw == null) return;
            bw.Write(_nextId);
            bw.Write(_fixtures.Count);
            for (int i = 0; i < _fixtures.Count; i++)
            {
                InteriorFixture fx = _fixtures[i];
                bw.Write(fx.Id);
                bw.Write((byte)fx.Kind);
                bw.Write(fx.Position.x);
                bw.Write(fx.Position.y);
                bw.Write(fx.Position.z);
                bw.Write(fx.BaseYawDeg);
                bw.Write(fx.DoorWidthM);
                bw.Write(fx.ChimneyTopLocalY);
                bw.Write(fx.RoofExitLocalY);
                bw.Write(fx.IsOpenOrLit);
                bw.Write(fx.IsBoltedLocked);
                bw.Write(fx.HasChimney);
                bw.Write(fx.SelectedRecipeIdx);
                bw.Write(fx.WorkProgressStep);
                bw.Write(fx.HasMountedPhysicalLog);
                bw.Write(fx.MountedLogLengthM);
                bw.Write(fx.MountedLogMat);
                bw.Write(fx.DrynessOrFill01);
                bw.Write(fx.WaterLiters);
                bw.Write(fx.HasOiledHidePane);
                bw.Write(fx.SourceSubId);
                bw.Write(fx.FuelRemainingSec);
                bw.Write(fx.BuildStage);

                int slotCount = fx.StoredSlots?.Length ?? 0;
                bw.Write(slotCount);
                for (int s = 0; s < slotCount; s++)
                {
                    VisualInventorySlot slot = fx.StoredSlots![s];
                    bw.Write((byte)slot.Kind);
                    bw.Write(slot.SubId);
                    bw.Write(slot.Count);
                    bw.Write(slot.Durability01);
                    bw.Write(slot.ShapeDna.ShapeSeed);
                    bw.Write(slot.ShapeDna.KnapMask64);
                    bw.Write(slot.ShapeDna.QualityPct);
                    bw.Write(slot.ShapeDna.ThermalTempByte);
                    bw.Write(slot.ShapeDna.StageByte);
                    bw.Write(slot.ShapeDna.Flags);
                }
            }
        }

        public void ReadBinaryState(
            System.IO.BinaryReader br,
            Material? sharedMat,
            Stratocraft.Character.Systems.BedSpawnPointService? bedSpawnService = null,
            Stage1RigidTimberBridge? rigidTimberBridge = null)
        {
            if (br == null) return;
            DisposeAll();
            if (bedSpawnService != null) _lastBedSpawnService = bedSpawnService;

            uint savedNextId = br.ReadUInt32();
            int count = Math.Clamp(br.ReadInt32(), 0, 2048);
            for (int i = 0; i < count; i++)
            {
                uint savedId = br.ReadUInt32();
                InteriorFixtureKind kind = (InteriorFixtureKind)br.ReadByte();
                Vector3 pos = new Vector3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle());
                float yawDeg = br.ReadSingle();
                float doorW = br.ReadSingle();
                float chimneyTopY = br.ReadSingle();
                float roofExitY = br.ReadSingle();
                bool isOpenOrLit = br.ReadBoolean();
                bool isBolted = br.ReadBoolean();
                bool hasChimney = br.ReadBoolean();
                int selRecipe = br.ReadInt32();
                int workStep = br.ReadInt32();
                bool hasMountedLog = br.ReadBoolean();
                float mountedLogLen = br.ReadSingle();
                byte mountedLogMat = br.ReadByte();
                float dryOrFill = br.ReadSingle();
                float waterLiters = br.ReadSingle();
                bool hasHidePane = br.ReadBoolean();
                byte sourceSubId = br.ReadByte();
                float fuelSec = br.ReadSingle();
                byte buildStage = br.ReadByte();

                InteriorFixture fx = SpawnFixtureInternal(
                    kind, pos, yawDeg, sharedMat, hasChimney,
                    doorWidthM: doorW, chimneyTopLocalY: chimneyTopY,
                    doorHeightM: kind == InteriorFixtureKind.WindowShutter ? 1.05f : 2.15f,
                    roofExitLocalY: roofExitY, buildStage: buildStage, sourceSubId: sourceSubId);
                fx.Id = savedId;
                if (fx.RootGo != null) fx.RootGo.name = $"Interior_{kind}_{savedId}";
                fx.IsOpenOrLit = isOpenOrLit;
                fx.IsBoltedLocked = isBolted;
                fx.SelectedRecipeIdx = selRecipe;
                fx.WorkProgressStep = workStep;
                fx.HasMountedPhysicalLog = hasMountedLog;
                fx.MountedLogLengthM = mountedLogLen;
                fx.MountedLogMat = mountedLogMat;
                fx.DrynessOrFill01 = dryOrFill;
                fx.WaterLiters = waterLiters;
                fx.HasOiledHidePane = hasHidePane;
                fx.FuelRemainingSec = fuelSec;

                int slotCount = Math.Clamp(br.ReadInt32(), 0, 64);
                if (slotCount > 0)
                {
                    fx.StoredSlots ??= new VisualInventorySlot[slotCount];
                    for (int s = 0; s < slotCount; s++)
                    {
                        var slot = new VisualInventorySlot
                        {
                            Kind = (InventoryItemKind)br.ReadByte(),
                            SubId = br.ReadByte(),
                            Count = br.ReadInt32(),
                            Durability01 = br.ReadSingle(),
                            ShapeDna = new PhysicalItemShapeDna
                            {
                                ShapeSeed = br.ReadUInt32(),
                                KnapMask64 = br.ReadUInt64(),
                                QualityPct = br.ReadByte(),
                                ThermalTempByte = br.ReadByte(),
                                StageByte = br.ReadByte(),
                                Flags = br.ReadByte()
                            }
                        };
                        if (s < fx.StoredSlots.Length) fx.StoredSlots[s] = slot;
                    }
                }

                if (fx.PivotTr != null)
                {
                    if (kind == InteriorFixtureKind.RootCellarTrapdoor)
                        fx.PivotTr.localRotation = Quaternion.Euler(isOpenOrLit ? -88f : 0f, 0f, 0f);
                    else
                        fx.PivotTr.localRotation = Quaternion.Euler(0f, isOpenOrLit ? 85f : 0f, 0f);
                }
                if (fx.FlameGo != null) fx.FlameGo.SetActive(isOpenOrLit && fuelSec > 0.1f && buildStage >= 3);
                if (fx.PointLight != null) fx.PointLight.enabled = isOpenOrLit && (kind != InteriorFixtureKind.StoneFireplaceWithChimney || (fuelSec > 0.1f && buildStage >= 3));
                if (fx.WorkLogGo != null) fx.WorkLogGo.SetActive(hasMountedLog);
                if (kind == InteriorFixtureKind.WindowShutter && (hasHidePane || sourceSubId != 1))
                    RebuildWindowShutterPanel(fx);
                if (kind == InteriorFixtureKind.WallToolAndWeaponRack)
                    RefreshWallToolRackVisuals(fx);
            }

            if (_nextId < savedNextId) _nextId = savedNextId;
            RecomputeThermalState(rigidTimberBridge);
        }

        // =====================================================================
        // FAZ U3/U5/U6/U7: KERF ÇIKTI, FİZİKSEL MONTAJ TEZGÂHLARI, BİLEŞİK KAPI
        //                  VE SAVE/LOAD v5 KANCALARI (0 B/KARE GC)
        // =====================================================================

        private int DepositMilledBoardsToPileOrGround(
            Vector3 benchPos,
            Vector3 aimFwd,
            in TimberBoardSpec spec,
            byte boardMatId,
            int totalBoards,
            Stage1StructuralCollapseBridge? collapseBridge,
            out int spawnedOnGround)
        {
            spawnedOnGround = 0;
            if (totalBoards <= 0) return 0;

            int existingPileCapRem = 0;
            bool hasTargetPile = false;
            uint targetPileId = 0u;
            if (SitePileRegistryRef != null &&
                SitePileRegistryRef.TryFindNearestSitePile(
                    new SysVec3(benchPos.x, benchPos.y, benchPos.z),
                    maxDistM: 4.5f,
                    out SiteMaterialPileRecord pileRec,
                    filterKind: SiteMaterialPileKind.TimberStack))
            {
                hasTargetPile = true;
                targetPileId = pileRec.Id;
                existingPileCapRem = Math.Max(0, pileRec.MaxCapacity - pileRec.CurrentCount);
            }

            // Alan 2 (COMPLETE_SPEC #10): Eski Mathf.Min(remaining, 12) sessiz silme siniri kaldirildi!
            TimberStackBundlePlan plan = TimberPlankAndCabinSystems.PlanMilledBoardDeposit(totalBoards, existingPileCapRem);
            int depositedToPile = 0;
            if (hasTargetPile && plan.DepositedToPile > 0 && SitePileRegistryRef != null)
            {
                depositedToPile = SitePileRegistryRef.BulkDepositIntoPile(targetPileId, plan.DepositedToPile, boardMatId);
            }

            int remaining = totalBoards - depositedToPile;
            if (remaining > 0 && collapseBridge != null)
            {
                Vector3 fwd = new Vector3(aimFwd.x, 0f, aimFwd.z);
                if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward;
                fwd.Normalize();
                Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized;

                // 5x5 hucre spiral arama (0-GC stackalloc; r = 0..2, hucre basina maks 4 paket).
                // Not: Stage1StructuralCollapseBridge henuz yerlestirilmis paketler icin uzamsal sayim API'si
                // sunmadigindan cellCounts sifir baslatilir; yine de tum tasan tahtalar (13.+ dahil) eksiksiz dogar.
                Span<int> cellCounts = stackalloc int[TimberPlankAndCabinSystems.MaxSpiralSearchCells];
                cellCounts.Clear();
                int centerCellX = Mathf.FloorToInt(benchPos.x);
                int centerCellZ = Mathf.FloorToInt(benchPos.z);
                int neededBundles = Mathf.Max(1, plan.RequiredNewBundleObjects);
                int targetCellX = centerCellX;
                int targetCellZ = centerCellZ;
                if (TimberPlankAndCabinSystems.TryFindAvailableBundleCell(
                        centerCellX,
                        centerCellZ,
                        cellCounts,
                        neededBundles,
                        out int foundX,
                        out int foundZ,
                        out _))
                {
                    targetCellX = foundX;
                    targetCellZ = foundZ;
                }

                Vector3 baseDropOrigin = new Vector3(
                    benchPos.x + (targetCellX - centerCellX) * 0.90f,
                    benchPos.y,
                    benchPos.z + (targetCellZ - centerCellZ) * 0.90f);

                // Tum tasan tahtalar (13.+ dahil) hicbir adet silinmeden fiziksel olarak paket/katman halinde dogar
                for (int b = 0; b < remaining; b++)
                {
                    int bundleIdx = b / TimberPlankAndCabinSystems.MaxBoardsPerBundle;
                    int localIdx = b % TimberPlankAndCabinSystems.MaxBoardsPerBundle;
                    int row = localIdx % 4;
                    int layer = localIdx / 4;
                    Vector3 dropPos = baseDropOrigin
                        + fwd * (0.85f + row * (spec.WidthM + 0.04f))
                        + right * (bundleIdx * (spec.WidthM * 4.5f + 0.18f))
                        + Vector3.up * (0.25f + layer * (spec.ThicknessM + 0.03f));
                    collapseBridge.SpawnExactLengthFallenPlank(
                        dropPos,
                        fwd,
                        boardMatId,
                        spec.LengthM,
                        sharedMat: null,
                        spec.WidthM,
                        spec.ThicknessM,
                        spec.Moisture01,
                        spec.MillingTier);
                    spawnedOnGround++;
                }
            }

            return depositedToPile;
        }

        private void EnsureCompositeDoorRecordInitialized(InteriorFixture fx, Stage1RigidTimberBridge? rigidTimberBridge)
        {
            if (fx.HasCompositeDoorRecord)
                return;

            float w = Mathf.Clamp(fx.DoorWidthM > 0.3f ? fx.DoorWidthM : 1.48f, 0.40f, 4.50f);
            float h = Mathf.Clamp(fx.PanelHeightM > 0.3f ? fx.PanelHeightM : 2.15f, 0.40f, 4.50f);
            float massKg = Mathf.Max(8.0f, w * h * 0.045f * 540.0f);
            float leverX = w * 0.5f;
            float iy = (1.0f / 3.0f) * massKg * w * w;
            Quaternion baseQ = Quaternion.Euler(0f, fx.BaseYawDeg, 0f);

            int supIdx = -1;
            float supMaxTorque = HingedCompositeDoorSystem.GetPresetSupportMaxTorqueNm(DoorSupportPresetKind.OakMainColumn20x20);
            if (rigidTimberBridge != null &&
                rigidTimberBridge.TryFindNearestDoorSupportPiece(fx.Position, 1.25f, out int foundSupIdx, out float foundTorque, out _))
            {
                supIdx = foundSupIdx;
                supMaxTorque = foundTorque;
            }

            HingeKind hingeKind = fx.SourceSubId == 3 ? HingeKind.LeatherStrapHinge : HingeKind.IronHinge;
            byte hingeCount = massKg > 100f ? (byte)3 : (byte)2;

            fx.DoorRecord = new CompositeDoorRecord
            {
                DoorId = fx.Id,
                AssemblyRefId = fx.Id,
                PartCount = 6,
                MassKg = massKg,
                ComOffsetM = new SysVec3(leverX, h * 0.5f, 0f),
                InertiaY = Mathf.Max(0.25f, iy),
                CurrentAngleRad = fx.IsOpenOrLit ? 1.5708f : 0f,
                AngularVelRadSec = 0f,
                MinAngleRad = 0f,
                MaxAngleRad = 1.5708f,
                HingeKind = hingeKind,
                HingeCount = hingeCount,
                SupportPieceIdx = supIdx,
                SupportMaxTorqueNm = supMaxTorque,
                IsBolted = fx.IsBoltedLocked,
                HasZBrace = true,
                SagAngleRad = 0f,
                IsBrokenFree = false,
                IsSleeping = true,
                HingeOriginWorld = new SysVec3(fx.Position.x, fx.Position.y, fx.Position.z),
                HingeBaseRotation = new SysQuat(baseQ.x, baseQ.y, baseQ.z, baseQ.w),
                LeafBoundsMinLocalM = new SysVec3(0f, 0f, -0.055f),
                LeafBoundsMaxLocalM = new SysVec3(w, h, 0.055f),
                OverloadCrackDelaySec = 0.25f
            };
            fx.HasCompositeDoorRecord = true;
        }

        private void StepCompositeDoorDynamics(
            float dt,
            Stage1RigidTimberBridge? rigidTimberBridge,
            Vector3 windVelocity,
            bool isRaining,
            ref string? hazardAlert)
        {
            if (dt <= 0f || _fixtures.Count == 0)
                return;

            float windSpeed = new Vector2(windVelocity.x, windVelocity.z).magnitude;
            SysVec3 windDir = windSpeed > 0.05f
                ? new SysVec3(windVelocity.x / windSpeed, 0f, windVelocity.z / windSpeed)
                : SysVec3.UnitZ;

            for (int i = 0; i < _fixtures.Count; i++)
            {
                InteriorFixture fx = _fixtures[i];
                if (fx.Kind != InteriorFixtureKind.HingedDoor)
                    continue;
                if (!fx.HasCompositeDoorRecord)
                    EnsureCompositeDoorRecordInitialized(fx, rigidTimberBridge);
                else if (!fx.HasTriedLazyDoorSupport &&
                         fx.DoorRecord.SupportPieceIdx < 0 &&
                         fx.DoorCompositeParts == null &&
                         rigidTimberBridge != null)
                {
                    fx.HasTriedLazyDoorSupport = true;
                    if (rigidTimberBridge.TryFindNearestDoorSupportPiece(fx.Position, 1.25f, out int foundSupIdx, out float foundTorque, out _))
                    {
                        fx.DoorRecord.SupportPieceIdx = foundSupIdx;
                        fx.DoorRecord.SupportMaxTorqueNm = foundTorque;
                    }
                }
                if (fx.DoorRecord.MinAngleRad < 0f || fx.DoorRecord.MaxAngleRad > 1.58f)
                {
                    fx.DoorRecord.MinAngleRad = 0f;
                    fx.DoorRecord.MaxAngleRad = 1.5708f;
                    if (fx.DoorRecord.CurrentAngleRad < 0f) fx.DoorRecord.CurrentAngleRad = 0f;
                }
                if (fx.DoorRecord.IsBrokenFree)
                    continue;

                float pushNm = 0f;
                if (fx.DoorTargetActive)
                {
                    float err = fx.DoorTargetAngleRad - fx.DoorRecord.CurrentAngleRad;
                    float omega = fx.DoorRecord.AngularVelRadSec;
                    float inertia = Mathf.Max(0.8f, fx.DoorRecord.InertiaY);
                    if (Mathf.Abs(err) < 0.025f && Mathf.Abs(omega) < 0.25f)
                    {
                        fx.DoorRecord.CurrentAngleRad = fx.DoorTargetAngleRad;
                        fx.DoorRecord.AngularVelRadSec = 0f;
                        fx.DoorRecord.IsSleeping = true;
                        fx.DoorTargetActive = false;
                        fx.DoorPushTimerSec = 0f;
                        fx.DoorPushTorqueNm = 0f;
                    }
                    else
                    {
                        float pdTorque = inertia * (38.0f * err - 8.5f * omega);
                        pushNm = Mathf.Clamp(pdTorque, -950f, 950f);
                        fx.DoorPushTorqueNm = pushNm;
                        fx.DoorPushTimerSec = Mathf.Max(0f, fx.DoorPushTimerSec - dt);
                        if (fx.DoorPushTimerSec <= 0f)
                        {
                            fx.DoorRecord.CurrentAngleRad = fx.DoorTargetAngleRad;
                            fx.DoorRecord.AngularVelRadSec = 0f;
                            fx.DoorRecord.IsSleeping = true;
                            fx.DoorTargetActive = false;
                            fx.DoorPushTorqueNm = 0f;
                        }
                    }
                }
                else if (fx.DoorPushTimerSec > 0f)
                {
                    pushNm = fx.DoorPushTorqueNm;
                    fx.DoorPushTimerSec = Mathf.Max(0f, fx.DoorPushTimerSec - dt);
                    if (fx.DoorPushTimerSec <= 0f) fx.DoorPushTorqueNm = 0f;
                }

                // Hızlı 0-GC komşu OBB süpürme engel listesi (kendi sövesi/eşiği ve 0.40m menteşe komşusu hariç!)
                int obsCount = 0;
                if (!fx.DoorRecord.IsSleeping || Mathf.Abs(pushNm) > 0.01f || windSpeed > 2.0f)
                {
                    float doorReachSq = (fx.DoorRecord.LeafWidthM + 1.4f) * (fx.DoorRecord.LeafWidthM + 1.4f);
                    for (int j = 0; j < _fixtures.Count && obsCount < _doorSweepObstaclesScratch.Length; j++)
                    {
                        if (j == i) continue;
                        InteriorFixture other = _fixtures[j];
                        if (other.Kind == InteriorFixtureKind.WovenRugAndHideMat) continue;
                        if (other.Kind == InteriorFixtureKind.HingedDoor) continue;
                        float dSq = (other.Position - fx.Position).sqrMagnitude;
                        if (dSq < 0.25f || dSq > doorReachSq) continue;
                        if (TryBuildFixturePrimaryObb(other, includeOpenDoors: true, out OrientedBox3D otherObb, out _))
                        {
                            float doorMinY = fx.Position.y + 0.14f;
                            float doorMaxY = fx.Position.y + Mathf.Clamp(fx.PanelHeightM > 0.3f ? fx.PanelHeightM : 2.15f, 0.5f, 4.5f) - 0.10f;
                            float oMinY = otherObb.Center.Y - otherObb.HalfExtents.Y;
                            float oMaxY = otherObb.Center.Y + otherObb.HalfExtents.Y;
                            if (oMaxY <= doorMinY || oMinY >= doorMaxY) continue;
                            _doorSweepObstaclesScratch[obsCount++] = otherObb;
                        }
                    }
                }

                float prevAngle = fx.DoorRecord.CurrentAngleRad;
                DoorSweepAngleObstaclePredicate? sweepPredicate = null;
                if (ExtraDoorSweepObstaclePredicate != null)
                {
                    _hingeSafeDoorSweepPredicate ??= EvaluateHingeSafeDoorSweepObstacle;
                    _activeSweepDoorStartAngleRad = prevAngle;
                    sweepPredicate = _hingeSafeDoorSweepPredicate;
                }

                DoorDynamicsStepResult stepRes = HingedCompositeDoorSystem.StepDoorAngularDynamics(
                    ref fx.DoorRecord,
                    dt,
                    pushNm,
                    windSpeed,
                    windDir,
                    _doorSweepObstaclesScratch.AsSpan(0, obsCount),
                    sweepPredicate,
                    isWetWeather: isRaining,
                    emitLog: false);

                fx.IsOpenOrLit = Mathf.Abs(fx.DoorRecord.CurrentAngleRad) > 0.35f;
                fx.IsBoltedLocked = fx.DoorRecord.IsBolted;

                if (fx.PivotTr != null)
                {
                    float angleDeg = fx.DoorRecord.CurrentAngleRad * Mathf.Rad2Deg;
                    float sagDeg = -fx.DoorRecord.SagAngleRad * Mathf.Rad2Deg;
                    fx.PivotTr.localRotation = Quaternion.Euler(0f, angleDeg, sagDeg);
                }

                if (Mathf.Abs(fx.DoorRecord.CurrentAngleRad - prevAngle) > 0.005f)
                {
                    _fixtureObbCacheDirty = true;
                }

                if (stepRes.GlassShatteredThisStep && fx.DoorCompositeParts != null)
                {
                    for (int p = 0; p < fx.DoorCompositePartCount; p++)
                    {
                        if (fx.DoorCompositeParts[p].PartKind == AssemblyPartKind.GlassPaneInsert)
                            fx.DoorCompositeParts[p].IsBrokenGlass = true;
                    }
                    RebuildCompositeDoorVisual(fx);
                }

                if (stepRes.SupportBrokeThisStep)
                {
                    int brokenSupIdx = fx.DoorRecord.SupportPieceIdx;
                    if (rigidTimberBridge != null && brokenSupIdx >= 0)
                    {
                        rigidTimberBridge.TryBreakSupportPieceFromDoorOverload(brokenSupIdx, stepRes.CurrentDynamicTorqueNm, out string brkMsg);
                        if (!string.IsNullOrEmpty(brkMsg)) hazardAlert = brkMsg;
                    }
                    DetachCompositeDoorAsSingleFallingBody(fx);
                    hazardAlert ??= $"💥 Menteşe taşıyıcısı kırıldı! Bileşik kapı ({fx.DoorRecord.MassKg:F0} kg) tek parça devrildi!";
                }
            }
        }

        private bool EvaluateHingeSafeDoorSweepObstacle(float candidateAngleRad, in OrientedBox3D sweptLeafObb)
        {
            DoorSweepAngleObstaclePredicate? inner = ExtraDoorSweepObstaclePredicate;
            if (inner == null)
                return false;

            // Menteşe dibi (~0.12m) ve eşik/lento (~0.06m) sıyırma payı: kapı 0°'den açılırken kendi sövesine/direğine
            // takılıp kalmaz; salınım yolundaki gerçek mobilya/duvar/araç engelleri ise kanadın ana gövdesiyle engellenir.
            float fullW = sweptLeafObb.HalfExtents.X * 2.0f;
            float fullH = sweptLeafObb.HalfExtents.Y * 2.0f;
            const float hingeInsetM = 0.12f;
            bool leavingClosedFrame = Mathf.Abs(_activeSweepDoorStartAngleRad) < 0.14f && Mathf.Abs(candidateAngleRad) < 0.24f;
            float latchInsetM = leavingClosedFrame ? 0.06f : 0.0f;

            float maxTotalXInset = Mathf.Max(0f, fullW - 0.35f);
            float totalXInset = Mathf.Min(hingeInsetM + latchInsetM, maxTotalXInset);
            float actualHingeInset = Mathf.Min(hingeInsetM, totalXInset);
            float actualLatchInset = totalXInset - actualHingeInset;
            float vertInsetM = Mathf.Min(0.06f, Mathf.Max(0f, (fullH - 0.35f) * 0.5f));

            SysVec3 trimmedCenter = sweptLeafObb.Center + sweptLeafObb.AxisX * ((actualHingeInset - actualLatchInset) * 0.5f);
            SysVec3 trimmedHalfExt = new SysVec3(
                Mathf.Max(0.05f, sweptLeafObb.HalfExtents.X - totalXInset * 0.5f),
                Mathf.Max(0.05f, sweptLeafObb.HalfExtents.Y - vertInsetM),
                Mathf.Max(0.015f, sweptLeafObb.HalfExtents.Z - 0.008f));

            OrientedBox3D trimmedObb = new OrientedBox3D(
                trimmedCenter,
                sweptLeafObb.AxisX,
                sweptLeafObb.AxisY,
                sweptLeafObb.AxisZ,
                trimmedHalfExt);

            return inner(candidateAngleRad, in trimmedObb);
        }

        private void DetachCompositeDoorAsSingleFallingBody(InteriorFixture fx)
        {
            if (fx.IsDetachedFalling) return;
            ModProductPhysicsSimulator.UnfastenBody(ref fx.PhysicsBody);
            fx.IsDetachedFalling = true;
            Quaternion yawQ = Quaternion.Euler(0f, fx.BaseYawDeg, 0f);
            Vector3 outward = yawQ * Vector3.back;
            fx.PhysicsBody.LinearVelocity = new SysVec3(outward.x * 0.65f, -0.30f, outward.z * 0.65f);
            fx.ToppleAxis = Vector3.right;
            fx.ToppleAngularVelDeg = 120f;
            _anyFixtureFalling = true;
            MarkFixturesDirty();
        }

        /// <summary>
        /// Faz U6 (U7-1): Taşıyıcı direk/kiriş baltayla kesildiğinde veya aşırı yükle kırıldığında
        /// o parçaya bağlı tüm bileşik kapıları anında tek parça gövde olarak devirir.
        /// </summary>
        public void NotifySupportPieceBroken(int supportPieceIdx)
        {
            if (supportPieceIdx < 0) return;
            for (int i = 0; i < _fixtures.Count; i++)
            {
                InteriorFixture fx = _fixtures[i];
                if (fx.Kind != InteriorFixtureKind.HingedDoor || !fx.HasCompositeDoorRecord) continue;
                if (fx.DoorRecord.IsBrokenFree || fx.DoorRecord.SupportPieceIdx != supportPieceIdx) continue;

                HingedCompositeDoorSystem.NotifySupportPieceBrokenOrCut(ref fx.DoorRecord, fallImpactSpeedMps: 4.5f, emitLog: true);
                if (fx.DoorRecord.IsGlassShattered && fx.DoorCompositeParts != null)
                {
                    for (int p = 0; p < fx.DoorCompositePartCount; p++)
                    {
                        if (fx.DoorCompositeParts[p].PartKind == AssemblyPartKind.GlassPaneInsert)
                            fx.DoorCompositeParts[p].IsBrokenGlass = true;
                    }
                    RebuildCompositeDoorVisual(fx);
                }
                DetachCompositeDoorAsSingleFallingBody(fx);
            }
        }

        /// <summary>
        /// Faz U6 kamu montaj API'si: Tamamlanmış herhangi bir bileşik montajı (ahşap/çelik/cam/karma)
        /// gerçek menteşe hırdavatıyla (LeatherStrapHinge/IronHinge/HeavyForgedHinge) taşıyıcıya monte eder.
        /// Sarı uyarı ve aşırı yük engellenmez; gerçek fiziksel sonuç işlenir!
        /// </summary>
        public bool TryMountCompositeDoor(
            in FinalizedCompositeObject finalized,
            ReadOnlySpan<AssemblyPartSlot> parts,
            Vector3 hingeWorldPos,
            float yawDeg,
            HingeKind hingeKind,
            byte hingeCount,
            int supportPieceIdx,
            float supportMaxTorqueNm,
            Material? sharedMat,
            out HingeMountEvaluation mountEvaluation,
            out uint spawnedDoorFixtureId,
            out string feedback)
        {
            spawnedDoorFixtureId = 0u;
            mountEvaluation = HingedCompositeDoorSystem.EvaluateHingeMountSafety(
                finalized.TotalMassKg,
                finalized.HorizontalLeverArmM,
                supportMaxTorqueNm,
                hingeKind,
                hingeCount,
                dynamicMultiplier: 1.0f,
                emitLog: true,
                doorIdForLog: finalized.AssemblyId);

            if (!mountEvaluation.IsMountAllowed)
            {
                feedback = "⛔ Menteşe takmak için en az 1 geçerli menteşe hırdavatı (Deri/Demir/Ağır Dövme) gerekir!";
                return false;
            }
            if (supportPieceIdx < 0 && supportMaxTorqueNm <= 0f)
            {
                feedback = "⛔ Menteşe takmak için sağlam bir kapı sövesi veya taşıyıcı direk gereklidir!";
                return false;
            }

            float leafW = Mathf.Clamp(finalized.BoundsMaxLocalM.X - finalized.BoundsMinLocalM.X, 0.35f, 5.0f);
            float leafH = Mathf.Clamp(finalized.BoundsMaxLocalM.Y - finalized.BoundsMinLocalM.Y, 0.35f, 5.0f);
            InteriorFixture fx = SpawnFixtureInternal(
                InteriorFixtureKind.HingedDoor,
                hingeWorldPos,
                yawDeg,
                sharedMat,
                hasChimney: false,
                doorWidthM: leafW,
                doorHeightM: leafH);

            Quaternion baseQ = Quaternion.Euler(0f, yawDeg, 0f);
            fx.DoorRecord = CompositeDoorRecord.CreateFromFinalizedAssembly(
                doorId: fx.Id,
                in finalized,
                hingeKind: hingeKind,
                hingeCount: hingeCount,
                supportPieceIdx: supportPieceIdx,
                supportMaxTorqueNm: supportMaxTorqueNm,
                hingeOriginWorld: new SysVec3(hingeWorldPos.x, hingeWorldPos.y, hingeWorldPos.z),
                hingeBaseRotation: new SysQuat(baseQ.x, baseQ.y, baseQ.z, baseQ.w));
            fx.DoorRecord.MinAngleRad = 0f;
            fx.DoorRecord.MaxAngleRad = 1.5708f;
            fx.DoorRecord.CurrentAngleRad = 0f;
            fx.DoorTargetActive = false;
            fx.DoorTargetAngleRad = 0f;
            fx.HasCompositeDoorRecord = true;
            fx.HasTriedLazyDoorSupport = true;

            HingedCompositeDoorSystem.TryMountDoorOnSupport(
                ref fx.DoorRecord,
                supportPieceIdx,
                supportMaxTorqueNm,
                hingeKind,
                hingeCount,
                out mountEvaluation,
                overloadCrackDelaySec: 0.25f,
                emitLog: true);

            if (parts.Length > 0)
            {
                int copyCnt = Math.Min(parts.Length, CompositeAssemblyBenchCore.MaxPartsPerBench);
                fx.DoorCompositeParts = new AssemblyPartSlot[copyCnt];
                for (int p = 0; p < copyCnt; p++)
                    fx.DoorCompositeParts[p] = parts[p];
                fx.DoorCompositePartCount = copyCnt;
                RebuildCompositeDoorVisual(fx);
            }

            spawnedDoorFixtureId = fx.Id;
            feedback = mountEvaluation.SafetyState switch
            {
                HingeMountSafetyState.OverloadBreak =>
                    $"⚠️ AŞIRI TORK UYARISI ({mountEvaluation.AppliedTorqueNm:F0} > {mountEvaluation.SupportMaxTorqueNm:F0} N·m)! Bileşik kapı takıldı ama taşıyıcı çıta çatırdıyor!",
                HingeMountSafetyState.YellowWarning =>
                    $"⚠️ SARI UYARI ({mountEvaluation.SupportTorqueRatio * 100f:0}% kapasite): Bileşik kapı ({finalized.TotalMassKg:F1} kg) monte edildi; sert çarpmada kırılabilir!",
                _ =>
                    $"✅ Bileşik Kapı ({finalized.TotalMassKg:F1} kg, {finalized.PartCount} parça, {hingeCount}× {hingeKind}) güvenle monte edildi!"
            };
            return true;
        }

        private static void EmitOrientedBox(
            List<FacetedVoxelTriangle> dst,
            Vector3 center,
            Vector3 halfExtents,
            Quaternion rot,
            byte matId)
        {
            Vector3 c0 = center + rot * new Vector3(-halfExtents.x, -halfExtents.y, -halfExtents.z);
            Vector3 c1 = center + rot * new Vector3( halfExtents.x, -halfExtents.y, -halfExtents.z);
            Vector3 c2 = center + rot * new Vector3( halfExtents.x,  halfExtents.y, -halfExtents.z);
            Vector3 c3 = center + rot * new Vector3(-halfExtents.x,  halfExtents.y, -halfExtents.z);
            Vector3 c4 = center + rot * new Vector3(-halfExtents.x, -halfExtents.y,  halfExtents.z);
            Vector3 c5 = center + rot * new Vector3( halfExtents.x, -halfExtents.y,  halfExtents.z);
            Vector3 c6 = center + rot * new Vector3( halfExtents.x,  halfExtents.y,  halfExtents.z);
            Vector3 c7 = center + rot * new Vector3(-halfExtents.x,  halfExtents.y,  halfExtents.z);

            EmitQuad(dst, c3, c2, c1, c0, rot * Vector3.back, matId);
            EmitQuad(dst, c4, c5, c6, c7, rot * Vector3.forward, matId);
            EmitQuad(dst, c0, c4, c7, c3, rot * Vector3.left, matId);
            EmitQuad(dst, c5, c1, c2, c6, rot * Vector3.right, matId);
            EmitQuad(dst, c7, c6, c2, c3, rot * Vector3.up, matId);
            EmitQuad(dst, c0, c1, c5, c4, rot * Vector3.down, matId);
        }

        private void RebuildCompositeDoorVisual(InteriorFixture fx)
        {
            if (fx.PivotTr == null || fx.DoorCompositeParts == null || fx.DoorCompositePartCount <= 0)
                return;

            _meshScratch.Clear();
            float maxX = Mathf.Max(0.45f, fx.DoorRecord.LeafWidthM);
            float maxY = Mathf.Max(0.90f, fx.DoorRecord.LeafHeightM);
            float baseLeafHalfZ = 0.025f;
            int plankOrdinal = 0;

            float partMinX = float.MaxValue;
            float partMinY = float.MaxValue;
            for (int p = 0; p < fx.DoorCompositePartCount; p++)
            {
                ref readonly AssemblyPartSlot sp = ref fx.DoorCompositeParts[p];
                if (!sp.IsOccupied) continue;
                partMinX = Mathf.Min(partMinX, sp.LocalCenterM.X - sp.DimensionsM.X * 0.5f);
                partMinY = Mathf.Min(partMinY, sp.LocalCenterM.Y - sp.DimensionsM.Y * 0.5f);
            }
            Vector3 pivotOffset = (partMinX < float.MaxValue && (partMinX < -0.05f || partMinY < -0.05f))
                ? new Vector3(-partMinX, -partMinY, 0f)
                : Vector3.zero;

            for (int p = 0; p < fx.DoorCompositePartCount; p++)
            {
                ref readonly AssemblyPartSlot part = ref fx.DoorCompositeParts[p];
                if (!part.IsOccupied) continue;
                if (part.PartKind == AssemblyPartKind.GlassPaneInsert && part.IsBrokenGlass) continue;

                byte mat = part.MaterialId != 0
                    ? part.MaterialId
                    : (part.PartKind == AssemblyPartKind.SteelPlateOrBar
                        ? MaterialIdCatalog.Steel
                        : (part.PartKind == AssemblyPartKind.GlassPaneInsert
                            ? MaterialIdCatalog.LeadedGlassPane
                            : WoodSpeciesPhysicsLut.ToMaterialId(part.WoodSpecies)));

                Vector3 c = new Vector3(part.LocalCenterM.X, part.LocalCenterM.Y, part.LocalCenterM.Z) + pivotOffset;
                float hx = Mathf.Max(0.01f, part.DimensionsM.X * 0.5f);
                float hy = Mathf.Max(0.01f, part.DimensionsM.Y * 0.5f);
                float hz = Mathf.Max(0.008f, part.DimensionsM.Z * 0.5f);

                bool isBraceOrRail = part.Role == AssemblyStructuralRole.DiagonalZBrace
                                  || part.Role == AssemblyStructuralRole.HorizontalLedgeBatten;
                Quaternion q = new Quaternion(part.LocalRotation.X, part.LocalRotation.Y, part.LocalRotation.Z, part.LocalRotation.W);
                bool hasRotation = q.x * q.x + q.y * q.y + q.z * q.z > 1e-4f && q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w > 0.1f;

                if (isBraceOrRail)
                {
                    // Kuşak ve çapraz Z-kuşak kapı kanadından belirgin taşsın (±0.052m Z)
                    float braceHz = Mathf.Max(hz, 0.022f);
                    byte braceMat = mat == MaterialIdCatalog.PineWood ? MaterialIdCatalog.OakWood : mat;
                    Vector3 frontCenter = new Vector3(c.x, c.y, baseLeafHalfZ + braceHz * 0.72f);
                    Vector3 backCenter = new Vector3(c.x, c.y, -(baseLeafHalfZ + braceHz * 0.72f));
                    if (hasRotation)
                    {
                        q = Quaternion.Normalize(q);
                        EmitOrientedBox(_meshScratch, frontCenter, new Vector3(hx, hy, braceHz), q, braceMat);
                        EmitOrientedBox(_meshScratch, backCenter, new Vector3(hx, hy, braceHz), q, braceMat);
                    }
                    else
                    {
                        EmitBox(_meshScratch, frontCenter - new Vector3(hx, hy, braceHz), frontCenter + new Vector3(hx, hy, braceHz), braceMat);
                        EmitBox(_meshScratch, backCenter - new Vector3(hx, hy, braceHz), backCenter + new Vector3(hx, hy, braceHz), braceMat);
                    }
                }
                else
                {
                    // Dikey kapı tahtalarında 0.004m derz aralığı ve hafif ton kontrastı
                    if (part.PartKind == AssemblyPartKind.WoodBoard && hx > 0.025f)
                    {
                        hx = Mathf.Max(0.01f, hx - 0.002f);
                        if ((plankOrdinal & 1) == 1 && mat == MaterialIdCatalog.OakWood)
                        {
                            mat = MaterialIdCatalog.PineWood;
                        }
                        else if ((plankOrdinal & 1) == 1 && mat == MaterialIdCatalog.PineWood)
                        {
                            mat = MaterialIdCatalog.OakWood;
                        }
                        plankOrdinal++;
                    }
                    baseLeafHalfZ = Mathf.Max(baseLeafHalfZ, hz);
                    if (hasRotation)
                    {
                        EmitOrientedBox(_meshScratch, c, new Vector3(hx, hy, hz), Quaternion.Normalize(q), mat);
                    }
                    else
                    {
                        EmitBox(_meshScratch, c - new Vector3(hx, hy, hz), c + new Vector3(hx, hy, hz), mat);
                    }
                }

                maxX = Mathf.Max(maxX, c.x + hx);
                maxY = Mathf.Max(maxY, c.y + hy);
            }

            // Menteşe şeritleri (HingeCount adet, sol menteşe ekseninde x=0) + menteşe milleri + kilit mandalı
            byte hingeMat = fx.DoorRecord.HingeKind switch
            {
                HingeKind.LeatherStrapHinge => MaterialIdCatalog.LeatherPadding,
                HingeKind.HeavyForgedHinge => MaterialIdCatalog.Steel,
                _ => MaterialIdCatalog.IronTieBeamBlock
            };
            int hingeCount = Mathf.Clamp(fx.DoorRecord.HingeCount, 2, 4);
            float strapZ = baseLeafHalfZ + 0.036f;
            float strapLen = Mathf.Min(0.36f, maxX * 0.42f);
            for (int h = 0; h < hingeCount; h++)
            {
                float t = hingeCount == 1 ? 0.5f : (h / (float)(hingeCount - 1));
                float hyPos = Mathf.Lerp(0.28f, Mathf.Max(0.55f, maxY - 0.30f), t);
                EmitBox(_meshScratch, new Vector3(0.0f, hyPos - 0.045f, -strapZ), new Vector3(strapLen, hyPos + 0.045f, strapZ), hingeMat);
                // Düşey menteşe pimi / kovanı (x=0 ekseni)
                EmitBox(_meshScratch, new Vector3(-0.025f, hyPos - 0.065f, -0.025f), new Vector3(0.025f, hyPos + 0.065f, 0.025f), MaterialIdCatalog.Steel);
            }

            // Kapı kolu & mandal bloğu (sağ serbest kenar)
            float handleX = Mathf.Max(0.28f, maxX - 0.14f);
            float handleY = Mathf.Clamp(maxY * 0.48f, 0.70f, maxY - 0.30f);
            EmitBox(_meshScratch, new Vector3(handleX - 0.03f, handleY - 0.07f, -(baseLeafHalfZ + 0.045f)), new Vector3(handleX + 0.03f, handleY + 0.07f, baseLeafHalfZ + 0.045f), MaterialIdCatalog.IronTieBeamBlock);
            EmitBox(_meshScratch, new Vector3(handleX - 0.06f, handleY - 0.02f, -(baseLeafHalfZ + 0.068f)), new Vector3(handleX + 0.06f, handleY + 0.02f, baseLeafHalfZ + 0.068f), MaterialIdCatalog.Steel);

            if (_meshScratch.Count == 0) return;
            MeshFilter? mf = fx.PivotTr.GetComponent<MeshFilter>();
            if (mf != null)
            {
                fx.CustomCompositeDoorMesh = HybridSurfaceNetsAndShapeMesher.BuildUnityMeshZeroGc(
                    _meshScratch,
                    $"Mesh_CompositeDoor_{fx.Id}",
                    fx.CustomCompositeDoorMesh);
                mf.sharedMesh = fx.CustomCompositeDoorMesh;
            }
        }

        private void RebuildAssemblyBenchPartsVisual(InteriorFixture fx)
        {
            if (fx.RootGo == null || fx.AssemblyBench == null)
                return;

            if (fx.AssemblyBench.OccupiedPartCount <= 0)
            {
                if (fx.AssemblyPartsGo != null && fx.AssemblyPartsGo.activeSelf)
                {
                    fx.AssemblyPartsGo.SetActive(false);
                }
                return;
            }

            // Parça sınırlarının merkezini hesapla ki kapı/panel tezgah üstüne tam ortalı yatsın
            float minX = float.MaxValue, maxX = float.MinValue;
            float minY = float.MaxValue, maxY = float.MinValue;
            for (int s = 0; s < fx.AssemblyBench.Capacity; s++)
            {
                ref readonly AssemblyPartSlot slot = ref fx.AssemblyBench.GetSlotRef(s);
                if (!slot.IsOccupied) continue;
                minX = Mathf.Min(minX, slot.LocalCenterM.X - slot.DimensionsM.X * 0.5f);
                maxX = Mathf.Max(maxX, slot.LocalCenterM.X + slot.DimensionsM.X * 0.5f);
                minY = Mathf.Min(minY, slot.LocalCenterM.Y - slot.DimensionsM.Y * 0.5f);
                maxY = Mathf.Max(maxY, slot.LocalCenterM.Y + slot.DimensionsM.Y * 0.5f);
            }
            if (minX > maxX) return;

            float midX = (minX + maxX) * 0.5f;
            float midY = (minY + maxY) * 0.5f;
            const float tableTopY = 0.90f;

            _meshScratch.Clear();
            int plankOrd = 0;
            for (int s = 0; s < fx.AssemblyBench.Capacity; s++)
            {
                ref readonly AssemblyPartSlot slot = ref fx.AssemblyBench.GetSlotRef(s);
                if (!slot.IsOccupied) continue;

                byte mat = slot.MaterialId != 0
                    ? slot.MaterialId
                    : (slot.PartKind == AssemblyPartKind.SteelPlateOrBar
                        ? MaterialIdCatalog.Steel
                        : (slot.PartKind == AssemblyPartKind.GlassPaneInsert
                            ? MaterialIdCatalog.LeadedGlassPane
                            : WoodSpeciesPhysicsLut.ToMaterialId(slot.WoodSpecies)));

                bool isBraceOrRail = slot.Role == AssemblyStructuralRole.DiagonalZBrace
                                  || slot.Role == AssemblyStructuralRole.HorizontalLedgeBatten;

                // Kapı yerel (X=genişlik, Y=boy, Z=kalınlık) -> Tezgâh üstü (X=boy, Z=genişlik, Y=0.90m + kalınlık)
                float benchX = slot.LocalCenterM.Y - midY;
                float benchZ = slot.LocalCenterM.X - midX;
                float halfLenX = Mathf.Max(0.015f, slot.DimensionsM.Y * 0.5f);
                float halfWidZ = Mathf.Max(0.015f, slot.DimensionsM.X * 0.5f);
                float halfThickY = Mathf.Max(0.010f, slot.DimensionsM.Z * 0.5f);

                if (slot.PartKind == AssemblyPartKind.WoodBoard && !isBraceOrRail && halfWidZ > 0.025f)
                {
                    halfWidZ = Mathf.Max(0.012f, halfWidZ - 0.003f);
                    if ((plankOrd & 1) == 1 && mat == MaterialIdCatalog.OakWood) mat = MaterialIdCatalog.PineWood;
                    else if ((plankOrd & 1) == 1 && mat == MaterialIdCatalog.PineWood) mat = MaterialIdCatalog.OakWood;
                    plankOrd++;
                }

                float centerY = isBraceOrRail
                    ? (tableTopY + 0.036f + halfThickY)
                    : (tableTopY + halfThickY + 0.004f);

                // Eğer parça yerel Z ekseninde döndürülmüşse (örn. çapraz Z-kuşak), tezgâh üstü Y eksenine yansıt
                float rotZDeg = new Quaternion(slot.LocalRotation.X, slot.LocalRotation.Y, slot.LocalRotation.Z, slot.LocalRotation.W).eulerAngles.z;
                bool hasBenchYaw = Mathf.Abs(Mathf.DeltaAngle(0f, rotZDeg)) > 1.0f;
                Vector3 partCenter = new Vector3(benchX, centerY, benchZ);
                Vector3 partHalf = new Vector3(halfLenX, halfThickY, halfWidZ);

                if (hasBenchYaw)
                {
                    EmitOrientedBox(_meshScratch, partCenter, partHalf, Quaternion.Euler(0f, -rotZDeg, 0f), mat);
                }
                else
                {
                    EmitBox(_meshScratch, partCenter - partHalf, partCenter + partHalf, mat);
                }

                // Çakılmış çivi/perçin başlarını tezgah üzerindeki tahta üstünde belirgin koyu metal noktalar olarak göster
                int nails = Mathf.Clamp(slot.CompletedFasteners, 0, 8);
                if (nails > 0)
                {
                    byte nailMat = slot.AppliedFastenerKind == AssemblyFastenerKind.WoodenDowelPeg
                        ? MaterialIdCatalog.TreatedTimberBeam
                        : MaterialIdCatalog.IronTieBeamBlock;
                    float nailY = centerY + halfThickY + 0.006f;
                    for (int n = 0; n < nails; n++)
                    {
                        float frac = nails == 1 ? 0f : Mathf.Lerp(-0.70f, 0.70f, n / (float)(nails - 1));
                        float nx = benchX + frac * halfLenX;
                        EmitBox(_meshScratch, new Vector3(nx - 0.012f, nailY - 0.006f, benchZ - 0.012f), new Vector3(nx + 0.012f, nailY + 0.008f, benchZ + 0.012f), nailMat);
                    }
                }
            }

            if (_meshScratch.Count == 0) return;
            if (fx.AssemblyPartsGo == null)
            {
                fx.AssemblyPartsGo = new GameObject($"AssemblyBenchParts_{fx.Id}");
                fx.AssemblyPartsGo.transform.SetParent(fx.RootGo.transform, false);
                fx.AssemblyPartsGo.AddComponent<MeshFilter>();
                MeshRenderer mr = fx.AssemblyPartsGo.AddComponent<MeshRenderer>();
                MeshRenderer? parentMr = fx.RootGo.GetComponent<MeshRenderer>();
                if (parentMr != null && parentMr.sharedMaterial != null)
                {
                    mr.sharedMaterial = parentMr.sharedMaterial;
                }
            }
            if (!fx.AssemblyPartsGo.activeSelf) fx.AssemblyPartsGo.SetActive(true);
            MeshFilter? partsMf = fx.AssemblyPartsGo.GetComponent<MeshFilter>();
            if (partsMf != null)
            {
                partsMf.sharedMesh = HybridSurfaceNetsAndShapeMesher.BuildUnityMeshZeroGc(_meshScratch, $"Mesh_AssemblyParts_{fx.Id}", partsMf.sharedMesh);
            }
        }

        public bool TryFindNearestAssemblyBenchFixtureId(Vector3 worldPos, float maxDist, out uint fixtureId, out bool isBlacksmith)
        {
            fixtureId = 0u;
            isBlacksmith = false;
            float bestSq = maxDist * maxDist;
            for (int i = 0; i < _fixtures.Count; i++)
            {
                InteriorFixture fx = _fixtures[i];
                if (fx.Kind != InteriorFixtureKind.CarpentryAssemblyBench &&
                    fx.Kind != InteriorFixtureKind.BlacksmithWeldingBench)
                    continue;
                float dSq = (fx.Position - worldPos).sqrMagnitude;
                if (dSq <= bestSq)
                {
                    bestSq = dSq;
                    fixtureId = fx.Id;
                    isBlacksmith = fx.Kind == InteriorFixtureKind.BlacksmithWeldingBench;
                }
            }
            return fixtureId != 0u;
        }

        public bool TryAddPartToAssemblyBench(uint benchFixtureId, in AssemblyPartSlot part, out AddPartOutcome outcome, out string feedback)
        {
            outcome = default;
            InteriorFixture? fx = FindFixtureById(benchFixtureId);
            if (fx == null || fx.AssemblyBench == null)
            {
                feedback = "⛔ Montaj tezgâhı bulunamadı.";
                return false;
            }
            outcome = fx.AssemblyBench.TryAddPart(in part, emitLog: true);
            if (!outcome.Succeeded)
            {
                feedback = "⛔ Montaj tezgâhı parça kapasitesi dolu!";
                return false;
            }
            RebuildAssemblyBenchPartsVisual(fx);
            feedback = outcome.HasOverflowWarning
                ? $"⚠️ TABLA TAŞMA UYARISI ({outcome.CurrentSpanLengthM:F2}×{outcome.CurrentSpanWidthM:F2}m)! [Shift+E] Uzatma Kızağı veya Yerinde Şablon kullanın."
                : $"🪵 Parça tezgâha yerleştirildi (Slot #{outcome.SlotIndex + 1} | Toplam: {fx.AssemblyBench.OccupiedPartCount}).";
            return true;
        }

        public bool StepHoldFastenAssemblyBench(
            uint benchFixtureId,
            int playerNetId,
            AssemblyFastenerKind fastenerKind,
            float holdDtSeconds,
            bool hasHammerOrWelderTool,
            out string feedback)
        {
            InteriorFixture? fx = FindFixtureById(benchFixtureId);
            if (fx == null || fx.AssemblyBench == null)
            {
                feedback = "⛔ Montaj tezgâhı bulunamadı.";
                return false;
            }

            for (int s = 0; s < fx.AssemblyBench.Capacity; s++)
            {
                ref readonly AssemblyPartSlot slot = ref fx.AssemblyBench.GetSlotRef(s);
                if (!slot.IsOccupied || slot.IsFullyFastened) continue;
                if (fx.AssemblyBench.TryStepHoldToFasten(
                        s, playerNetId, fastenerKind, holdDtSeconds, hasHammerOrWelderTool,
                        out int newlyFastened, out bool partDone, emitLog: true))
                {
                    RebuildAssemblyBenchPartsVisual(fx);
                    ref readonly AssemblyPartSlot updated = ref fx.AssemblyBench.GetSlotRef(s);
                    feedback = partDone
                        ? $"🔨 Parça #{s + 1} tamamen sabitlendi ({updated.CompletedFasteners}/{updated.RequiredFasteners} {fastenerKind})!"
                        : $"🔨 Bağlantı çakılıyor (+{newlyFastened} -> {updated.CompletedFasteners}/{updated.RequiredFasteners} {fastenerKind})...";
                    return true;
                }
            }

            feedback = fx.AssemblyBench.IsReadyToFinalize()
                ? "✅ Tüm parçalar sabitlendi! Bileşik nesneyi kilitlemek için [E] basın."
                : "⚠️ Uyumlu bağlantı elemanı veya çekiç/kaynak aracı gerekli.";
            return false;
        }

        public bool TryPryPartFromAssemblyBench(
            uint benchFixtureId,
            int slotIndex,
            out AssemblyPartSlot removedPart,
            out PryRemovalResult salvage,
            out string feedback)
        {
            removedPart = default;
            salvage = default;
            InteriorFixture? fx = FindFixtureById(benchFixtureId);
            if (fx == null || fx.AssemblyBench == null || !fx.AssemblyBench.TryRemovePartWithPry(slotIndex, out removedPart, out salvage, emitLog: true))
            {
                feedback = "⛔ Sökülecek parça bulunamadı.";
                return false;
            }
            RebuildAssemblyBenchPartsVisual(fx);
            feedback = $"🔧 Parça #{slotIndex + 1} [K] ile söküldü (+{salvage.BentIronNailCount}× BentIronNail).";
            return true;
        }

        public bool TryFinalizeAssemblyBench(
            uint benchFixtureId,
            out FinalizedCompositeObject finalized,
            out string feedback,
            bool clearBenchOnSuccess = true)
        {
            finalized = default;
            InteriorFixture? fx = FindFixtureById(benchFixtureId);
            if (fx == null || fx.AssemblyBench == null)
            {
                feedback = "⛔ Montaj tezgâhı bulunamadı.";
                return false;
            }
            if (!fx.AssemblyBench.TryFinalizeIntoCompositeObject(out finalized, clearBenchOnSuccess, emitLog: true))
            {
                feedback = "⚠️ Montaj tamamlanmadı! Önce tüm parçaların bağlantılarını sabitleyin.";
                return false;
            }
            RebuildAssemblyBenchPartsVisual(fx);
            feedback = $"✅ Bileşik Nesne #{finalized.AssemblyId} kilitlendi!";
            return true;
        }

        private InteriorFixture? FindFixtureById(uint fixtureId)
        {
            for (int i = 0; i < _fixtures.Count; i++)
            {
                if (_fixtures[i].Id == fixtureId)
                    return _fixtures[i];
            }
            return null;
        }

        public RevisionV5BenchSnapshot[]? CaptureAssemblyBenchesForSaveV5()
        {
            int count = 0;
            for (int i = 0; i < _fixtures.Count; i++)
            {
                if (_fixtures[i].AssemblyBench != null) count++;
            }
            if (count == 0) return null;

            var arr = new RevisionV5BenchSnapshot[count];
            int dst = 0;
            for (int i = 0; i < _fixtures.Count && dst < count; i++)
            {
                InteriorFixture fx = _fixtures[i];
                if (fx.AssemblyBench == null) continue;
                int needed = fx.AssemblyBench.GetRequiredSerializationBytes();
                byte[] blob = new byte[needed];
                fx.AssemblyBench.WriteBinaryState(blob);
                arr[dst++] = new RevisionV5BenchSnapshot
                {
                    FixtureId = fx.Id,
                    Position = new SysVec3(fx.Position.x, fx.Position.y, fx.Position.z),
                    YawDeg = fx.BaseYawDeg,
                    BenchBinaryState = blob
                };
            }
            return arr;
        }

        public CompositeDoorRecord[]? CaptureCompositeDoorsForSaveV5()
        {
            int count = 0;
            for (int i = 0; i < _fixtures.Count; i++)
            {
                if (_fixtures[i].Kind == InteriorFixtureKind.HingedDoor && _fixtures[i].HasCompositeDoorRecord) count++;
            }
            if (count == 0) return null;

            var arr = new CompositeDoorRecord[count];
            int dst = 0;
            for (int i = 0; i < _fixtures.Count && dst < count; i++)
            {
                if (_fixtures[i].Kind == InteriorFixtureKind.HingedDoor && _fixtures[i].HasCompositeDoorRecord)
                {
                    arr[dst++] = _fixtures[i].DoorRecord;
                }
            }
            return arr;
        }

        public void RestoreFromSaveV5(in RevisionV5SavePayload payload, Material? sharedMat)
        {
            if (payload.AssemblyBenches != null)
            {
                for (int i = 0; i < payload.AssemblyBenches.Length; i++)
                {
                    ref readonly RevisionV5BenchSnapshot bs = ref payload.AssemblyBenches[i];
                    InteriorFixture? fx = FindFixtureById(bs.FixtureId);
                    if (fx == null && bs.BenchBinaryState != null && bs.BenchBinaryState.Length >= CompositeAssemblyBench.SerializedHeaderByteSize)
                    {
                        AssemblyBenchKind bKind = (AssemblyBenchKind)bs.BenchBinaryState[8];
                        InteriorFixtureKind fxKind = bKind == AssemblyBenchKind.BlacksmithWeldingBench
                            ? InteriorFixtureKind.BlacksmithWeldingBench
                            : InteriorFixtureKind.CarpentryAssemblyBench;
                        fx = SpawnFixtureInternal(
                            fxKind,
                            new Vector3(bs.Position.X, bs.Position.Y, bs.Position.Z),
                            bs.YawDeg,
                            sharedMat,
                            hasChimney: false);
                        fx.Id = bs.FixtureId;
                        if (_nextId <= bs.FixtureId) _nextId = bs.FixtureId + 1u;
                    }
                    if (fx != null && bs.BenchBinaryState != null)
                    {
                        fx.AssemblyBench ??= new CompositeAssemblyBench(fx.Id, AssemblyBenchKind.CarpentryAssemblyBench);
                        fx.AssemblyBench.TryReadBinaryState(bs.BenchBinaryState);
                        RebuildAssemblyBenchPartsVisual(fx);
                    }
                }
            }

            if (payload.CompositeDoors != null)
            {
                for (int i = 0; i < payload.CompositeDoors.Length; i++)
                {
                    CompositeDoorRecord d = payload.CompositeDoors[i];
                    InteriorFixture? fx = FindFixtureById(d.DoorId);
                    if (fx == null)
                    {
                        Quaternion q = new Quaternion(d.HingeBaseRotation.X, d.HingeBaseRotation.Y, d.HingeBaseRotation.Z, d.HingeBaseRotation.W);
                        fx = SpawnFixtureInternal(
                            InteriorFixtureKind.HingedDoor,
                            new Vector3(d.HingeOriginWorld.X, d.HingeOriginWorld.Y, d.HingeOriginWorld.Z),
                            q.eulerAngles.y,
                            sharedMat,
                            hasChimney: false,
                            doorWidthM: d.LeafWidthM,
                            doorHeightM: d.LeafHeightM);
                        fx.Id = d.DoorId;
                        if (_nextId <= d.DoorId) _nextId = d.DoorId + 1u;
                    }
                    fx.DoorRecord = d;
                    fx.HasCompositeDoorRecord = true;
                    fx.IsBoltedLocked = d.IsBolted;
                    fx.IsOpenOrLit = Mathf.Abs(d.CurrentAngleRad) > 0.35f;
                    if (fx.PivotTr != null)
                    {
                        fx.PivotTr.localRotation = Quaternion.Euler(0f, d.CurrentAngleRad * Mathf.Rad2Deg, -d.SagAngleRad * Mathf.Rad2Deg);
                    }
                }
            }
            MarkFixturesDirty();
        }
    }
}
#endif
