#nullable enable
using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace Stratocraft.Core.Construction
{
    public readonly struct CellCoord : IEquatable<CellCoord>
    {
        public readonly short X;
        public readonly short Z;

        public CellCoord(short x, short z)
        {
            X = x;
            Z = z;
        }

        public CellCoord(int x, int z)
        {
            X = (short)x;
            Z = (short)z;
        }

        public bool Equals(CellCoord other) => X == other.X && Z == other.Z;
        public override bool Equals(object? obj) => obj is CellCoord c && Equals(c);
        public override int GetHashCode() => (X << 16) ^ (ushort)Z;
        public static bool operator ==(CellCoord a, CellCoord b) => a.Equals(b);
        public static bool operator !=(CellCoord a, CellCoord b) => !a.Equals(b);
        public override string ToString() => $"({X}, {Z})";
    }

    [Flags]
    public enum GridCellFlags : byte
    {
        Empty = 0,
        OccupiedRoom = 1 << 0,
        SupportedPorch = 1 << 1,
        SupportedJetty = 1 << 2,
        BuiltLocked = 1 << 3,
        InvalidTerrain = 1 << 4
    }

    public enum CornerChamferMask : byte
    {
        None = 0,
        CutNorthEast = 1, // +X,+Z dis koseyi 45 derece pahla
        CutNorthWest = 2, // -X,+Z dis koseyi 45 derece pahla
        CutSouthEast = 3, // +X,-Z dis koseyi 45 derece pahla
        CutSouthWest = 4  // -X,-Z dis koseyi 45 derece pahla
    }

    public enum ModularEdgeKind : byte
    {
        None = 0,
        Exterior = 1,
        InteriorPartition = 2,
        OpenPortal = 3,
        ChamferExterior45 = 4,
        OpenFreestandingWall = 5
    }

    public enum WallOpeningKind : byte
    {
        Solid = 0,
        Door = 1,
        SingleWindow = 2,
        DoubleWindow = 3,
        WideArchPortal = 4
    }

    public enum StarterPresetKind : byte
    {
        HunterCabin1Story = 0,  // 6.4m x 4.8m (4x3 hucre, 1 kat, Besik)
        FamilyHouse2Story = 1,  // 6.4m x 6.4m (4x4 hucre, 2 kat, Besik)
        LManor2Story = 2,       // 9.6m x 6.4m L-plan (2 kat, Vadi-Mahya Besik)
        TWorkshop2Story = 3     // 9.6m x 6.4m T-plan (2 kat, Vadi-Mahya Besik/Kirma)
    }

    [Flags]
    public enum PostRoleFlags : byte
    {
        None = 0,
        ExteriorCorner = 1 << 0,
        BaySubdivision = 1 << 1,
        InteriorIntersection = 1 << 2,
        OpeningJamb = 1 << 3,
        PorchColumn = 1 << 4,
        InteriorGridSupport = 1 << 5,
        GableKingPost = 1 << 6
    }

    public struct ModularWallBay
    {
        public int BayId;
        public byte StoryIndex;
        public Vector2 LocalA;
        public Vector2 LocalB;
        public Vector2 WorldA;
        public Vector2 WorldB;
        public float SpanM;
        public ModularEdgeKind EdgeKind;
        public WallOpeningKind Opening;
        public bool HasBalconyOutside;
        public bool IsBuiltLocked;
        public bool IsGableEnd;
        public int PostIndexA;
        public int PostIndexB;
    }

    public struct ModularPostSpec
    {
        public int PostId;
        public Vector2 LocalXZ;
        public Vector2 WorldXZ;
        public float GroundY;
        public float BaseY;            // GroundY - PlannedEmbedDepthM (IsGrounded ise)
        public float TopY;
        public byte MinStory;
        public byte MaxStory;
        public float PlannedEmbedDepthM;
        public bool IsGrounded;
        public bool IsBuiltLocked;
        public PostRoleFlags Roles;
    }

    public enum ModularStairKind : byte
    {
        Staircase13Step = 0,      // 1x2 hucre: 13 basamakli ahsap merdiven
        VerticalLadderHatch = 1   // 1x1 hucre: dar/kucuk odalar icin dik tirmanma merdiveni + tavan kapagi
    }

    public struct ModularStairwellSpec
    {
        public CellCoord OriginCell;   // 1x2 ise baslangic hucresi (c0), 1x1 ise tek delik hucresi
        public byte FromStory;
        public byte Direction4;        // 0=+Z, 1=+X, 2=-Z, 3=-X (dik merdivende sirt duvari yonu)
        public ModularStairKind StairKind;
        public byte ComponentIndex;
        public bool IsValid;
    }

    public struct TerrainProbeResult
    {
        public float GroundY;
        public bool IsWater;
        public bool IsSteepCliff;
        public bool IsBlockedObstacle;
        public bool IsValid => !IsWater && !IsSteepCliff && !IsBlockedObstacle;
    }

    public struct PlanValidationReport
    {
        public bool IsValidForConfirm;
        public int InvalidTerrainCellCount;
        public int UnsupportedUpperCellCount;
        public bool MissingStairwellHint;
        public byte PrimaryIssueCode;  // 0=OK, 1=Water, 2=Cliff, 3=Obstacle, 4=Overhang, 5=MinSize
        public bool MarkHighSideRetainingWall;
        public float SlopeDiffM;
    }

    public interface ITerrainProbeSource
    {
        TerrainProbeResult Sample(Vector2 worldXZ);
    }

    public readonly struct FlatTerrainProbeSource : ITerrainProbeSource
    {
        public readonly float GroundY;

        public FlatTerrainProbeSource(float groundY = 0f)
        {
            GroundY = groundY;
        }

        public TerrainProbeResult Sample(Vector2 worldXZ) => new TerrainProbeResult
        {
            GroundY = GroundY,
            IsWater = false,
            IsSteepCliff = false,
            IsBlockedObstacle = false
        };
    }

    /// <summary>
    /// 1.60m yarim-modul / 3.20m tam aks gonyeli hucre-kenar mimari plan grafi.
    /// L/T/U/H/O oda birlesimi, gercek 45 deg kose pahi, tek gecisli direk birlestirme,
    /// S-01..S-10 gercek hayat kurallari ve 32 adimli 0-GC Undo/Redo icerir.
    /// </summary>
    public sealed class ModularBuildingPlanGraph
    {
        public const float HalfModuleM = 1.60f;
        public const float FullBayM = 3.20f;
        public const float MaxBaySpanM = 3.60f;
        public const float InteriorColumnTriggerSpanM = 4.20f;
        public const float SingleStoryTrussClearSpanM = 6.60f;
        public const float MaxBuildingExtentM = 32.0f;
        public const float MinDragDistanceM = 0.80f;
        public const float PostMergeToleranceM = 0.25f;
        public const int MaxExtentCells = 20; // 20 * 1.60m = 32.0m
        public const int GridDim = 24;
        public const int VertexDim = GridDim + 1; // 25
        public const int MaxStories = 24;
        public const int MaxStairwellSlots = 16;
        public const int MaxUndoDepth = 32;         // 1..4 kat icin tavan (~0.78 MB)
        public const int MaxUndoDepthMidRise = 16;  // 5..8 kat icin tavan (~0.75 MB)
        public const int MaxUndoDepthHighRise = 8;  // 9..24 kat icin tavan (~1.28 MB)
        public const float ExcavationWorkMarginM = 0.60f;
        public const float RetainingWallSlopeThresholdM = 2.95f;
        public const float SteepCliffSlopeLimitM = 4.0f;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int GetMaxUndoDepthForStories(int storyCount)
        {
            if (storyCount <= 4) return MaxUndoDepth;
            if (storyCount <= 8) return MaxUndoDepthMidRise;
            return MaxUndoDepthHighRise;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static int GetUndoAllocationTierStories(int storyCount)
        {
            if (storyCount <= 4) return 4;
            if (storyCount <= 8) return 8;
            return MaxStories;
        }

        public int CurrentMaxUndoDepth => GetMaxUndoDepthForStories(StoryCount);

        private const int CellsPerStory = GridDim * GridDim;           // 576
        private const int TotalCells = MaxStories * CellsPerStory;     // 2304
        private const int HorizEdgesPerStory = GridDim * VertexDim;    // 600 (x in 0..23, z in 0..24)
        private const int VertEdgesPerStory = VertexDim * GridDim;     // 600 (x in 0..24, z in 0..23)
        private const int EdgesPerStory = HorizEdgesPerStory + VertEdgesPerStory; // 1200
        private const int TotalEdges = MaxStories * EdgesPerStory;     // 4800
        private const int TotalVertices2D = VertexDim * VertexDim;     // 625
        private const int SnapshotSlots = MaxUndoDepth + 1;            // 33
        private const int MaxBayRefs = 512;

        private const byte PartitionNone = 0;
        private const byte PartitionInterior = 1;
        private const byte PartitionFreestanding = 2;

        // Salt okunur cikti listeleri (onceden tahsisli, 0-GC yeniden kullanim)
        public readonly List<ModularPostSpec> Posts = new(64);
        public readonly List<ModularWallBay> WallBays = new(256);
        public readonly List<ModularStairwellSpec> Stairwells = new(8);
        public readonly List<CellCoord> OccupiedCells = new(1024);

        public Vector2 OriginXZ { get; private set; }
        public float PrimaryYawRad { get; private set; }
        public float BaseGroundY { get; private set; }
        public int StoryCount { get; private set; } = 1;
        public BuildingSchoolPlanKind School { get; private set; } = BuildingSchoolPlanKind.LogPostAndFill;
        public bool IsSteelFrameVariant { get; private set; }
        public RoofStylePreset RoofStyle { get; set; } = RoofStylePreset.Gable;
        public float StoryHeightM { get; set; } = CanonicalCarpentrySpec.DefaultStoryHeightM;
        public float RoofPitchDeg { get; set; } = CanonicalCarpentrySpec.DefaultRoofPitchDeg;
        public PlanValidationReport Validation { get; private set; }
        public Vector2 LocalBoundsMinXZ { get; private set; }
        public Vector2 LocalBoundsMaxXZ { get; private set; }
        public int GridOriginX => _gridOriginX;
        public int GridOriginZ => _gridOriginZ;

        // Sabit kapasite duz veri dizileri (0-GC)
        private short _gridOriginX = -(GridDim / 2);
        private short _gridOriginZ = -(GridDim / 2);
        private byte _nextRoomId = 1;

        private readonly GridCellFlags[] _cells = new GridCellFlags[TotalCells];
        private readonly byte[] _cellRoomIds = new byte[TotalCells];
        private readonly CornerChamferMask[] _cellChamfers = new CornerChamferMask[TotalCells];
        private readonly WallOpeningKind[] _chamferOpenings = new WallOpeningKind[TotalCells];
        private readonly byte[] _edgeExplicit = new byte[TotalEdges];
        private readonly WallOpeningKind[] _edgeOpenings = new WallOpeningKind[TotalEdges];
        private readonly byte[] _edgeBuiltLocked = new byte[TotalEdges];
        private readonly ModularStairwellSpec[] _stairwellSlots = new ModularStairwellSpec[MaxStairwellSlots];
        private int _stairwellCount;

        // Sabit 33-yuvali 0-GC Undo/Redo halka tamponu
        private readonly UndoSnapshot[] _undoRing = new UndoSnapshot[SnapshotSlots];
        private int _undoHead;
        private int _undoTail;
        private int _undoTop;

        // Onbelleklenmis arazi ornekleri (Undo/Redo/Chamfer/Opening cagrilari icin 0-GC tutarli rebuild)
        private readonly TerrainProbeResult[] _cachedCellTerrain = new TerrainProbeResult[CellsPerStory];
        private readonly byte[] _cachedCellTerrainValid = new byte[CellsPerStory];
        private readonly TerrainProbeResult[] _cachedVertTerrain = new TerrainProbeResult[TotalVertices2D];
        private readonly byte[] _cachedVertTerrainValid = new byte[TotalVertices2D];
        private bool _hasCachedTerrain;

        // Tek gecisli topoloji ve BFS gecici tamponlari (0-GC)
        private readonly byte[] _scratchFlood = new byte[CellsPerStory];       // 0=courtyard, 1=outer, 2=occupied
        private readonly byte[] _courtyardMap = new byte[TotalCells];          // 1 if enclosed courtyard cell
        private readonly int[] _scratchQueue = new int[CellsPerStory * 2];
        private readonly byte[] _scratchCompIds = new byte[CellsPerStory];     // 576 B -> 0 B/kare GC
        private readonly short[] _scratchBfsQueue = new short[CellsPerStory];
        private readonly byte[] _scratchOldOcc = new byte[CellsPerStory];
        private readonly byte[] _scratchManDist = new byte[CellsPerStory];
        private readonly ModularEdgeKind[] _scratchEdgeKind = new ModularEdgeKind[EdgesPerStory];
        private readonly byte[] _scratchVertDegree = new byte[TotalVertices2D];
        private readonly byte[] _scratchVertHasHoriz = new byte[TotalVertices2D];
        private readonly byte[] _scratchVertHasVert = new byte[TotalVertices2D];
        private readonly byte[] _scratchVertHasInt = new byte[TotalVertices2D];
        private readonly byte[] _scratchVertIsChamferEnd = new byte[TotalVertices2D];
        private readonly int[] _scratchSharedEdges = new int[EdgesPerStory];
        private readonly GridCellFlags[] _scratchResampleCells = new GridCellFlags[TotalCells];
        private readonly byte[] _scratchResampleRooms = new byte[TotalCells];
        private readonly BaySourceRef[] _bayRefs = new BaySourceRef[MaxBayRefs];
        private int _bayRefCount;

        private struct BaySourceRef
        {
            public byte Story;
            public byte IsVertical;
            public byte IsChamfer;
            public short StartX;
            public short StartZ;
            public byte SegCount;
            public int ChamferCellFlatIdx;
            public sbyte OutwardSign; // +1 or -1 along normal axis
        }

        private sealed class UndoSnapshot
        {
            public int AllocatedStories;
            public int SavedStoryCount;
            public GridCellFlags[] Cells = Array.Empty<GridCellFlags>();
            public byte[] CellRoomIds = Array.Empty<byte>();
            public CornerChamferMask[] CellChamfers = Array.Empty<CornerChamferMask>();
            public WallOpeningKind[] ChamferOpenings = Array.Empty<WallOpeningKind>();
            public byte[] EdgeExplicit = Array.Empty<byte>();
            public WallOpeningKind[] EdgeOpenings = Array.Empty<WallOpeningKind>();
            public byte[] EdgeBuiltLocked = Array.Empty<byte>();
            public readonly ModularStairwellSpec[] Stairwells = new ModularStairwellSpec[MaxStairwellSlots];
            public int StairwellCount;
            public Vector2 OriginXZ;
            public float PrimaryYawRad;
            public int StoryCount;
            public BuildingSchoolPlanKind School;
            public bool IsSteelFrameVariant;
            public RoofStylePreset RoofStyle;
            public short GridOriginX;
            public short GridOriginZ;
            public byte NextRoomId;

            public void EnsureStoryCapacity(int requiredStories)
            {
                int tierStories = GetUndoAllocationTierStories(requiredStories);
                if (AllocatedStories >= tierStories) return;
                int cellCap = tierStories * CellsPerStory;
                int edgeCap = tierStories * EdgesPerStory;
                Cells = new GridCellFlags[cellCap];
                CellRoomIds = new byte[cellCap];
                CellChamfers = new CornerChamferMask[cellCap];
                ChamferOpenings = new WallOpeningKind[cellCap];
                EdgeExplicit = new byte[edgeCap];
                EdgeOpenings = new WallOpeningKind[edgeCap];
                EdgeBuiltLocked = new byte[edgeCap];
                AllocatedStories = tierStories;
            }
        }

        private readonly struct CachedTerrainSource : ITerrainProbeSource
        {
            private readonly ModularBuildingPlanGraph _graph;

            public CachedTerrainSource(ModularBuildingPlanGraph graph)
            {
                _graph = graph;
            }

            public TerrainProbeResult Sample(Vector2 worldXZ) => _graph.SampleFromCacheOrBase(worldXZ);
        }

        public ModularBuildingPlanGraph()
        {
            for (int i = 0; i < SnapshotSlots; i++)
            {
                _undoRing[i] = new UndoSnapshot();
            }
            SaveCurrentToSlot(0);
            _undoHead = 0;
            _undoTail = 0;
            _undoTop = 0;
            Validation = new PlanValidationReport
            {
                IsValidForConfirm = false,
                PrimaryIssueCode = 5
            };
        }

        // ==================== KOORDINAT VE SALT-OKUNUR YARDIMCILAR ====================

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public Vector2 LocalToWorldXZ(Vector2 localXZ)
        {
            float c = MathF.Cos(PrimaryYawRad);
            float s = MathF.Sin(PrimaryYawRad);
            return new Vector2(
                OriginXZ.X + localXZ.X * c + localXZ.Y * s,
                OriginXZ.Y - localXZ.X * s + localXZ.Y * c);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public Vector2 WorldToLocalXZ(Vector2 worldXZ)
        {
            float dx = worldXZ.X - OriginXZ.X;
            float dz = worldXZ.Y - OriginXZ.Y;
            float c = MathF.Cos(PrimaryYawRad);
            float s = MathF.Sin(PrimaryYawRad);
            return new Vector2(
                dx * c - dz * s,
                dx * s + dz * c);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public Vector3 LocalToWorld3D(Vector3 localPos)
        {
            Vector2 w = LocalToWorldXZ(new Vector2(localPos.X, localPos.Z));
            return new Vector3(w.X, localPos.Y, w.Y);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public CellCoord WorldToCellCoord(Vector2 worldXZ)
        {
            Vector2 local = WorldToLocalXZ(worldXZ);
            return new CellCoord(
                (short)MathF.Floor(local.X / HalfModuleM),
                (short)MathF.Floor(local.Y / HalfModuleM));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Vector2 CellToLocalMinXZ(CellCoord cell)
            => new Vector2(cell.X * HalfModuleM, cell.Z * HalfModuleM);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Vector2 CellToLocalCenterXZ(CellCoord cell)
            => new Vector2((cell.X + 0.5f) * HalfModuleM, (cell.Z + 0.5f) * HalfModuleM);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private Vector2 GridVertexToLocalXZ(int vx, int vz)
            => new Vector2((vx + _gridOriginX) * HalfModuleM, (vz + _gridOriginZ) * HalfModuleM);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private Vector2 GridCellCenterToLocalXZ(int gx, int gz)
            => new Vector2((gx + _gridOriginX + 0.5f) * HalfModuleM, (gz + _gridOriginZ + 0.5f) * HalfModuleM);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static int CellIdx(int story, int gx, int gz) => story * CellsPerStory + gz * GridDim + gx;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static int HorizEdgeLocalIdx(int gx, int vz) => vz * GridDim + gx;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static int VertEdgeLocalIdx(int vx, int gz) => HorizEdgesPerStory + gz * VertexDim + vx;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static int HorizEdgeIdx(int story, int gx, int vz) => story * EdgesPerStory + vz * GridDim + gx;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static int VertEdgeIdx(int story, int vx, int gz) => story * EdgesPerStory + HorizEdgesPerStory + gz * VertexDim + vx;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private bool TryCellToGridIndex(CellCoord c, out int gx, out int gz)
        {
            gx = c.X - _gridOriginX;
            gz = c.Z - _gridOriginZ;
            return (uint)gx < GridDim && (uint)gz < GridDim;
        }

        public GridCellFlags GetCellFlags(int story, CellCoord cell)
        {
            if ((uint)story >= MaxStories || !TryCellToGridIndex(cell, out int gx, out int gz))
                return GridCellFlags.Empty;
            return _cells[CellIdx(story, gx, gz)];
        }

        public bool IsCellOccupied(int story, CellCoord cell)
            => (GetCellFlags(story, cell) & GridCellFlags.OccupiedRoom) != 0;

        public bool IsCellOccupiedLocalIndex(int story, int gx, int gz)
        {
            if ((uint)story >= MaxStories || (uint)gx >= GridDim || (uint)gz >= GridDim) return false;
            return (_cells[CellIdx(story, gx, gz)] & GridCellFlags.OccupiedRoom) != 0;
        }

        public CornerChamferMask GetCellChamfer(int story, CellCoord cell)
        {
            if ((uint)story >= MaxStories || !TryCellToGridIndex(cell, out int gx, out int gz))
                return CornerChamferMask.None;
            return _cellChamfers[CellIdx(story, gx, gz)];
        }

        public CornerChamferMask GetCellChamferLocalIndex(int story, int gx, int gz)
        {
            if ((uint)story >= MaxStories || (uint)gx >= GridDim || (uint)gz >= GridDim)
                return CornerChamferMask.None;
            return _cellChamfers[CellIdx(story, gx, gz)];
        }

        public byte GetCellRoomId(int story, CellCoord cell)
        {
            if ((uint)story >= MaxStories || !TryCellToGridIndex(cell, out int gx, out int gz))
                return 0;
            return _cellRoomIds[CellIdx(story, gx, gz)];
        }

        public bool IsCourtyardCell(int story, CellCoord cell)
        {
            if ((uint)story >= MaxStories || !TryCellToGridIndex(cell, out int gx, out int gz))
                return false;
            return _courtyardMap[CellIdx(story, gx, gz)] != 0;
        }

        public bool HasEnclosedCourtyard(int story)
        {
            if ((uint)story >= MaxStories) return false;
            int offset = story * CellsPerStory;
            for (int i = 0; i < CellsPerStory; i++)
            {
                if (_courtyardMap[offset + i] != 0) return true;
            }
            return false;
        }

        public int GetOccupiedCellCount(int story)
        {
            if ((uint)story >= MaxStories) return 0;
            int offset = story * CellsPerStory;
            int count = 0;
            for (int i = 0; i < CellsPerStory; i++)
            {
                if ((_cells[offset + i] & GridCellFlags.OccupiedRoom) != 0) count++;
            }
            return count;
        }

        public bool TryGetWallBay(int bayId, out ModularWallBay bay)
        {
            for (int i = 0; i < WallBays.Count; i++)
            {
                if (WallBays[i].BayId == bayId)
                {
                    bay = WallBays[i];
                    return true;
                }
            }
            bay = default;
            return false;
        }

        public void SetWallBayGableEnd(int bayListIndex, bool isGableEnd)
        {
            if ((uint)bayListIndex >= (uint)WallBays.Count) return;
            ModularWallBay bay = WallBays[bayListIndex];
            bay.IsGableEnd = isGableEnd;
            WallBays[bayListIndex] = bay;
        }

        public void SetOriginAndYaw(Vector2 originXZ, float primaryYawRad)
        {
            OriginXZ = originXZ;
            PrimaryYawRad = primaryYawRad;
            InvalidateTerrainCache();
        }

        public void SetStoryCount(int storyCount)
        {
            StoryCount = storyCount < 1 ? 1 : (storyCount > MaxStories ? MaxStories : storyCount);
        }

        /// <summary>
        /// Kat sayisini (orn. 3/4 kattan 1/2 kata) guvenle indirir; BuiltLocked insa edilmis katlari korur,
        /// silinen ust katlardaki tum hucre/pah/aciklik/merdiven verisini sifirlar, direk boylarini aninda kisaltir
        /// ve 32 adimli 0-GC Undo halkasina kaydeder.
        /// </summary>
        public bool TryShrinkStoryCount<TTerrain>(
            int targetStoryCount,
            in TTerrain terrainSampler) where TTerrain : struct, ITerrainProbeSource
        {
            int clampedTarget = targetStoryCount < 1 ? 1 : (targetStoryCount > MaxStories ? MaxStories : targetStoryCount);
            if (clampedTarget >= StoryCount)
            {
                return false;
            }

            // S-09: Insa edilmis (BuiltLocked) en yuksek kati bul; insa edilmis dugumleri silmeden inebilecegi kata kelepcele
            int builtFloorMax = -1;
            for (int s = clampedTarget; s < MaxStories; s++)
            {
                bool storyHasLocked = false;
                int cellOff = s * CellsPerStory;
                for (int i = 0; i < CellsPerStory; i++)
                {
                    if ((_cells[cellOff + i] & GridCellFlags.BuiltLocked) != 0)
                    {
                        storyHasLocked = true;
                        break;
                    }
                }

                if (!storyHasLocked)
                {
                    int edgeOff = s * EdgesPerStory;
                    for (int e = 0; e < EdgesPerStory; e++)
                    {
                        if (_edgeBuiltLocked[edgeOff + e] != 0)
                        {
                            storyHasLocked = true;
                            break;
                        }
                    }
                }

                if (storyHasLocked)
                {
                    builtFloorMax = s;
                }
            }

            int actualTarget = builtFloorMax >= clampedTarget ? (builtFloorMax + 1) : clampedTarget;
            if (actualTarget >= StoryCount)
            {
                return false;
            }

            bool hadContentBefore = HasAnyOccupiedCells() || WallBays.Count > 0;

            // actualTarget ve ustundeki tum katlarin hucre, oda, pah, aciklik, kenar ve avlu verisini tamamen temizle
            for (int s = actualTarget; s < MaxStories; s++)
            {
                int cellOff = s * CellsPerStory;
                Array.Clear(_cells, cellOff, CellsPerStory);
                Array.Clear(_cellRoomIds, cellOff, CellsPerStory);
                Array.Clear(_cellChamfers, cellOff, CellsPerStory);
                Array.Clear(_chamferOpenings, cellOff, CellsPerStory);
                Array.Clear(_courtyardMap, cellOff, CellsPerStory);

                int edgeOff = s * EdgesPerStory;
                Array.Clear(_edgeExplicit, edgeOff, EdgesPerStory);
                Array.Clear(_edgeOpenings, edgeOff, EdgesPerStory);
                Array.Clear(_edgeBuiltLocked, edgeOff, EdgesPerStory);
            }

            // Kaldirilan katlara cikan merdiven kuyularini (FromStory >= actualTarget - 1) temizle
            int keptStairs = 0;
            for (int i = 0; i < _stairwellCount; i++)
            {
                if (_stairwellSlots[i].FromStory < actualTarget - 1)
                {
                    _stairwellSlots[keptStairs++] = _stairwellSlots[i];
                }
            }
            for (int i = keptStairs; i < _stairwellCount; i++)
            {
                _stairwellSlots[i] = default;
            }
            _stairwellCount = keptStairs;

            StoryCount = actualTarget;
            RebuildTopologyAndPostsSinglePass(in terrainSampler);
            if (hadContentBefore || HasAnyOccupiedCells() || WallBays.Count > 0)
            {
                PushUndoSnapshot();
            }
            return true;
        }

        public bool TrySetRoofStyle(RoofStylePreset style)
        {
            if (RoofStyle == style) return false;
            RoofStyle = style;
            if (OccupiedCells.Count > 0 || WallBays.Count > 0)
            {
                PushUndoSnapshot();
            }
            return true;
        }

        public bool TrySetBuildingSchool(BuildingSchoolPlanKind school)
        {
            if (School == school) return false;
            School = school;
            if (school == BuildingSchoolPlanKind.ReinforcedConcrete)
            {
                RoofStyle = RoofStylePreset.FlatTerrace;
            }
            else if (RoofStyle == RoofStylePreset.FlatTerrace)
            {
                RoofStyle = RoofStylePreset.Gable;
            }
            if (OccupiedCells.Count > 0 || WallBays.Count > 0)
            {
                RebuildTopologyAndPostsFromCache();
                PushUndoSnapshot();
            }
            return true;
        }

        public bool TrySetSteelFrameVariant(bool enabled)
        {
            if (IsSteelFrameVariant == enabled) return false;
            IsSteelFrameVariant = enabled;
            if (OccupiedCells.Count > 0 || WallBays.Count > 0)
            {
                RebuildTopologyAndPostsFromCache();
                PushUndoSnapshot();
            }
            return true;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private int GetMaxBayCellsForSchool() => School switch
        {
            BuildingSchoolPlanKind.ReinforcedConcrete => IsSteelFrameVariant ? 5 : 4,
            _ => 2
        };

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private bool SchoolUsesPerimeterWallPosts() =>
            School == BuildingSchoolPlanKind.LogPostAndFill ||
            School == BuildingSchoolPlanKind.ReinforcedConcrete;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private int GetInteriorGridStepForSchool() => School switch
        {
            BuildingSchoolPlanKind.ReinforcedConcrete => IsSteelFrameVariant ? 5 : 4,
            BuildingSchoolPlanKind.StoneMasonry => 3,
            _ => 2
        };

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private float GetInteriorColumnTriggerSpanForSchool() => School switch
        {
            BuildingSchoolPlanKind.ReinforcedConcrete => IsSteelFrameVariant
                ? (StoryCount >= 2 ? 8.00f : 9.60f)
                : (StoryCount >= 2 ? 6.40f : 7.20f),
            BuildingSchoolPlanKind.StoneMasonry => StoryCount >= 2 ? 5.00f : SingleStoryTrussClearSpanM,
            BuildingSchoolPlanKind.LogCabinNotched => StoryCount >= 2 ? 4.80f : SingleStoryTrussClearSpanM,
            _ => StoryCount >= 2 ? InteriorColumnTriggerSpanM : SingleStoryTrussClearSpanM
        };

        public void Clear()
        {
            Array.Clear(_cells, 0, TotalCells);
            Array.Clear(_cellRoomIds, 0, TotalCells);
            Array.Clear(_cellChamfers, 0, TotalCells);
            Array.Clear(_chamferOpenings, 0, TotalCells);
            Array.Clear(_edgeExplicit, 0, TotalEdges);
            Array.Clear(_edgeOpenings, 0, TotalEdges);
            Array.Clear(_edgeBuiltLocked, 0, TotalEdges);
            Array.Clear(_courtyardMap, 0, TotalCells);
            Array.Clear(_stairwellSlots, 0, MaxStairwellSlots);
            _stairwellCount = 0;
            _gridOriginX = -(GridDim / 2);
            _gridOriginZ = -(GridDim / 2);
            _nextRoomId = 1;
            StoryCount = 1;
            IsSteelFrameVariant = false;
            RoofStyle = RoofStylePreset.Gable;
            Posts.Clear();
            WallBays.Clear();
            Stairwells.Clear();
            OccupiedCells.Clear();
            _bayRefCount = 0;
            LocalBoundsMinXZ = Vector2.Zero;
            LocalBoundsMaxXZ = Vector2.Zero;
            InvalidateTerrainCache();
            Validation = new PlanValidationReport
            {
                IsValidForConfirm = false,
                PrimaryIssueCode = 5
            };
        }

        private void InvalidateTerrainCache()
        {
            Array.Clear(_cachedCellTerrainValid, 0, CellsPerStory);
            Array.Clear(_cachedVertTerrainValid, 0, TotalVertices2D);
            _hasCachedTerrain = false;
        }

        // ==================== ANA PLANLAMA METOTLARI (DOK4 §3.2) ====================

        /// <summary>
        /// Dunya koordinatinda surukle-birak oda ekleme yardimcisi (S-01: &lt; 0.80m tiklama yoksayilir).
        /// </summary>
        public bool TryAddRoomRectWorldDrag<TTerrain>(
            int story,
            Vector2 worldStartXZ,
            Vector2 worldEndXZ,
            in TTerrain terrainSampler) where TTerrain : struct, ITerrainProbeSource
        {
            if ((uint)story >= MaxStories) return false;

            Vector2 localA = WorldToLocalXZ(worldStartXZ);
            Vector2 localB = WorldToLocalXZ(worldEndXZ);
            float spanX = MathF.Abs(localB.X - localA.X);
            float spanZ = MathF.Abs(localB.Y - localA.Y);
            if (MathF.Max(spanX, spanZ) < MinDragDistanceM)
            {
                // S-01: < 0.80m yanlislikla kisa tiklama temizce yoksayilir
                return false;
            }

            float minX = MathF.Min(localA.X, localB.X);
            float maxX = MathF.Max(localA.X, localB.X);
            float minZ = MathF.Min(localA.Y, localB.Y);
            float maxZ = MathF.Max(localA.Y, localB.Y);

            int cx0 = (int)MathF.Floor(minX / HalfModuleM);
            int cz0 = (int)MathF.Floor(minZ / HalfModuleM);
            int cx1 = (int)MathF.Ceiling(maxX / HalfModuleM) - 1;
            int cz1 = (int)MathF.Ceiling(maxZ / HalfModuleM) - 1;
            if (cx1 < cx0) cx1 = cx0;
            if (cz1 < cz0) cz1 = cz0;

            return TryAddRoomRect(story, new CellCoord(cx0, cz0), new CellCoord(cx1, cz1), in terrainSampler);
        }

        public bool TryAddRoomRect<TTerrain>(
            int story,
            CellCoord cMin,
            CellCoord cMax,
            in TTerrain terrainSampler) where TTerrain : struct, ITerrainProbeSource
        {
            return TryAddRoomRectInternal(story, story, cMin, cMax, in terrainSampler, autoEnsureStairs: false);
        }

        /// <summary>
        /// Cok katli aktif secimle oda ekler:
        /// activeStory &gt; 0 iken secilen alan alt kattaki ayak izinden kopuksa veya &gt;= 2 hucre tasiyorsa
        /// 0..activeStory tum katlari zemin temelli doldurur ve merdivenleri otomatik saglar;
        /// yalnizca bitisik 1 hucrelik (1.60m) gercek cumba seridinde tek katli cumba ekler.
        /// </summary>
        public bool TryAddRoomRectFullHeightToStory<TTerrain>(
            int activeStory,
            CellCoord cMin,
            CellCoord cMax,
            in TTerrain terrainSampler,
            bool allowUpperOnlyJetty = true) where TTerrain : struct, ITerrainProbeSource
        {
            if ((uint)activeStory >= MaxStories) return false;

            int minX = cMin.X <= cMax.X ? cMin.X : cMax.X;
            int maxX = cMin.X <= cMax.X ? cMax.X : cMin.X;
            int minZ = cMin.Z <= cMax.Z ? cMin.Z : cMax.Z;
            int maxZ = cMin.Z <= cMax.Z ? cMax.Z : cMin.Z;

            if (activeStory == 0 ||
                (allowUpperOnlyJetty && IsPureAdjacentOneCellStrip(activeStory, minX, maxX, minZ, maxZ)))
            {
                return TryAddRoomRectInternal(
                    activeStory,
                    activeStory,
                    new CellCoord(minX, minZ),
                    new CellCoord(maxX, maxZ),
                    in terrainSampler,
                    autoEnsureStairs: activeStory > 0);
            }

            return TryAddRoomRectInternal(
                0,
                activeStory,
                new CellCoord(minX, minZ),
                new CellCoord(maxX, maxZ),
                in terrainSampler,
                autoEnsureStairs: true);
        }

        private bool IsPureAdjacentOneCellStrip(int activeStory, int minX, int maxX, int minZ, int maxZ)
        {
            if (activeStory <= 0 || GetOccupiedCellCount(activeStory - 1) == 0)
                return false;

            bool activeHasCells = GetOccupiedCellCount(activeStory) > 0;
            if (!activeHasCells && (maxX - minX + 1 < 2 || maxZ - minZ + 1 < 2))
                return false;

            if (activeHasCells && !TouchesOrOverlapsExistingOnStory(activeStory, minX, maxX, minZ, maxZ))
                return false;

            int belowStory = activeStory - 1;
            for (int cz = minZ; cz <= maxZ; cz++)
            {
                for (int cx = minX; cx <= maxX; cx++)
                {
                    if (IsCellOccupied(belowStory, new CellCoord(cx, cz)))
                        continue;

                    bool adj = IsCellOccupied(belowStory, new CellCoord(cx - 1, cz))
                            || IsCellOccupied(belowStory, new CellCoord(cx + 1, cz))
                            || IsCellOccupied(belowStory, new CellCoord(cx, cz - 1))
                            || IsCellOccupied(belowStory, new CellCoord(cx, cz + 1));
                    if (!adj)
                        return false;
                }
            }

            return true;
        }

        private bool TryAddRoomRectInternal<TTerrain>(
            int minStory,
            int maxStory,
            CellCoord cMin,
            CellCoord cMax,
            in TTerrain terrainSampler,
            bool autoEnsureStairs) where TTerrain : struct, ITerrainProbeSource
        {
            if ((uint)minStory >= MaxStories || (uint)maxStory >= MaxStories || minStory > maxStory) return false;

            int minX = cMin.X <= cMax.X ? cMin.X : cMax.X;
            int maxX = cMin.X <= cMax.X ? cMax.X : cMin.X;
            int minZ = cMin.Z <= cMax.Z ? cMin.Z : cMax.Z;
            int maxZ = cMin.Z <= cMax.Z ? cMax.Z : cMin.Z;

            bool baseStoryHasCells = GetOccupiedCellCount(minStory) > 0;
            bool buildingHasCells = HasAnyOccupiedCells();
            bool allSupportedBelow = minStory > 0;
            if (allSupportedBelow)
            {
                for (int cz = minZ; cz <= maxZ && allSupportedBelow; cz++)
                {
                    for (int cx = minX; cx <= maxX; cx++)
                    {
                        if (!IsCellOccupied(minStory - 1, new CellCoord(cx, cz)))
                        {
                            allSupportedBelow = false;
                            break;
                        }
                    }
                }
            }

            // S-01: Yeni bina baslatilirken (veya tek bagimsiz zemin odasi) 1x1 en kucuk gecerli 2x2 (3.20m x 3.20m) odaya kenetlenir;
            // ancak alt kati dolu olan ust kat 1x1 kule hucreleri zorla buyutulmez.
            if (!allSupportedBelow && (!buildingHasCells || !baseStoryHasCells || !TouchesOrOverlapsExistingOnStory(minStory, minX, maxX, minZ, maxZ)))
            {
                if (maxX - minX + 1 < 2) maxX = minX + 1;
                if (maxZ - minZ + 1 < 2) maxZ = minZ + 1;
            }

            // Maksimum bina siniri (32.0m = 20 hucre)
            if (maxX - minX + 1 > MaxExtentCells) maxX = minX + MaxExtentCells - 1;
            if (maxZ - minZ + 1 > MaxExtentCells) maxZ = minZ + MaxExtentCells - 1;

            if (!EnsureGridWindowCovers(minX, maxX, minZ, maxZ))
            {
                return false;
            }

            // Birlestirilmis genel bina boyutunun 32.0m sinirini asmadigini dogrula
            if (buildingHasCells)
            {
                GetOccupiedCellBoundsAllStories(out int bMinX, out int bMaxX, out int bMinZ, out int bMaxZ);
                int unionMinX = bMinX < minX ? bMinX : minX;
                int unionMaxX = bMaxX > maxX ? bMaxX : maxX;
                int unionMinZ = bMinZ < minZ ? bMinZ : minZ;
                int unionMaxZ = bMaxZ > maxZ ? bMaxZ : maxZ;
                if (unionMaxX - unionMinX + 1 > MaxExtentCells)
                {
                    if (maxX > bMaxX) maxX = unionMinX + MaxExtentCells - 1;
                    else minX = unionMaxX - MaxExtentCells + 1;
                }
                if (unionMaxZ - unionMinZ + 1 > MaxExtentCells)
                {
                    if (maxZ > bMaxZ) maxZ = unionMinZ + MaxExtentCells - 1;
                    else minZ = unionMaxZ - MaxExtentCells + 1;
                }
                if (maxX < minX || maxZ < minZ) return false;
            }

            int totalNewlyAdded = 0;
            int gMinX = minX - _gridOriginX;
            int gMaxX = maxX - _gridOriginX;
            int gMinZ = minZ - _gridOriginZ;
            int gMaxZ = maxZ - _gridOriginZ;

            for (int s = minStory; s <= maxStory; s++)
            {
                bool storyHadCells = GetOccupiedCellCount(s) > 0;
                int storyCellOff = s * CellsPerStory;
                if (storyHadCells)
                {
                    for (int i = 0; i < CellsPerStory; i++)
                    {
                        _scratchOldOcc[i] = (_cells[storyCellOff + i] & GridCellFlags.OccupiedRoom) != 0 ? (byte)1 : (byte)0;
                    }
                }

                byte newRoomId = _nextRoomId;
                _nextRoomId = _nextRoomId == 255 ? (byte)1 : (byte)(_nextRoomId + 1);

                for (int gz = gMinZ; gz <= gMaxZ; gz++)
                {
                    for (int gx = gMinX; gx <= gMaxX; gx++)
                    {
                        int cIdx = CellIdx(s, gx, gz);
                        if ((_cells[cIdx] & GridCellFlags.OccupiedRoom) == 0)
                        {
                            _cells[cIdx] |= GridCellFlags.OccupiedRoom;
                            _cellRoomIds[cIdx] = newRoomId;
                            _cellChamfers[cIdx] = CornerChamferMask.None;
                            _chamferOpenings[cIdx] = WallOpeningKind.Solid;
                            totalNewlyAdded++;
                        }
                        else
                        {
                            // Mevcut odanin pahi yeni eklenen odayla kapandiysa pah temizlenir
                            _cellChamfers[cIdx] = CornerChamferMask.None;
                        }
                    }
                }

                // Yeni eklenen oda bir mevcut paha bitisiyorsa artik dis kose olmadigi icin o pahi temizle
                SanitizeInvalidChamfers(s);

                // S-02 & S-07: Eski dolu hucreler ile yeni eklenen hucreler arasindaki eski dis duvarlari
                // tek bir InteriorPartition'a donustur; pencereleri Solid yap, mevcut Door'lari koru!
                if (storyHadCells)
                {
                    int sharedCount = 0;
                    bool anyPreservedDoor = false;
                    bool anyStrippedWindow = false;

                    // Yatay kenarlar (z = vz, guney hucre gz=vz-1, kuzey hucre gz=vz)
                    for (int vz = 1; vz < GridDim; vz++)
                    {
                        for (int gx = 0; gx < GridDim; gx++)
                        {
                            int southLocal = (vz - 1) * GridDim + gx;
                            int northLocal = vz * GridDim + gx;
                            bool southNow = (_cells[storyCellOff + southLocal] & GridCellFlags.OccupiedRoom) != 0;
                            bool northNow = (_cells[storyCellOff + northLocal] & GridCellFlags.OccupiedRoom) != 0;
                            if (!southNow || !northNow) continue;

                            bool southWas = _scratchOldOcc[southLocal] != 0;
                            bool northWas = _scratchOldOcc[northLocal] != 0;
                            if (southWas != northWas)
                            {
                                int eIdx = HorizEdgeIdx(s, gx, vz);
                                _edgeExplicit[eIdx] = PartitionInterior;
                                _scratchSharedEdges[sharedCount++] = eIdx;
                                SanitizeSharedEdgeOpening(eIdx, ref anyPreservedDoor, ref anyStrippedWindow);
                            }
                        }
                    }

                    // Dikey kenarlar (x = vx, bati hucre gx=vx-1, dogu hucre gx=vx)
                    for (int gz = 0; gz < GridDim; gz++)
                    {
                        for (int vx = 1; vx < GridDim; vx++)
                        {
                            int westLocal = gz * GridDim + (vx - 1);
                            int eastLocal = gz * GridDim + vx;
                            bool westNow = (_cells[storyCellOff + westLocal] & GridCellFlags.OccupiedRoom) != 0;
                            bool eastNow = (_cells[storyCellOff + eastLocal] & GridCellFlags.OccupiedRoom) != 0;
                            if (!westNow || !eastNow) continue;

                            bool westWas = _scratchOldOcc[westLocal] != 0;
                            bool eastWas = _scratchOldOcc[eastLocal] != 0;
                            if (westWas != eastWas)
                            {
                                int eIdx = VertEdgeIdx(s, vx, gz);
                                _edgeExplicit[eIdx] = PartitionInterior;
                                _scratchSharedEdges[sharedCount++] = eIdx;
                                SanitizeSharedEdgeOpening(eIdx, ref anyPreservedDoor, ref anyStrippedWindow);
                            }
                        }
                    }

                    // AK-07: Ortak duvar tamamen duz Solid ise (pencereden donusturulmediyse ve kapisi yoksa) orta bolmeye ic kapi ac
                    if (sharedCount > 0 && !anyPreservedDoor && !anyStrippedWindow)
                    {
                        int midIdx = sharedCount / 2;
                        int midEdge = _scratchSharedEdges[midIdx];
                        _edgeOpenings[midEdge] = WallOpeningKind.Door;
                        if (sharedCount >= 2)
                        {
                            int pairIdx = (midIdx & 1) == 0 ? (midIdx + 1 < sharedCount ? midIdx + 1 : midIdx - 1) : (midIdx - 1);
                            int pairEdge = _scratchSharedEdges[pairIdx];
                            if (System.Math.Abs(pairEdge - midEdge) == 1 || System.Math.Abs(pairEdge - midEdge) == VertexDim)
                            {
                                _edgeOpenings[pairEdge] = WallOpeningKind.Door;
                            }
                        }
                    }
                }
            }

            if (totalNewlyAdded == 0)
            {
                return false;
            }

            if (maxStory + 1 > StoryCount)
            {
                StoryCount = maxStory + 1;
            }

            if (autoEnsureStairs && StoryCount > 1)
            {
                AutoEnsureStairwellsForAllStoriesInternal(rebuildIfAdded: false);
            }

            RebuildTopologyAndPostsSinglePass(in terrainSampler);
            PushUndoSnapshot();
            return true;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private void SanitizeSharedEdgeOpening(int edgeIdx, ref bool anyPreservedDoor, ref bool anyStrippedWindow)
        {
            WallOpeningKind cur = _edgeOpenings[edgeIdx];
            if (cur == WallOpeningKind.SingleWindow || cur == WallOpeningKind.DoubleWindow)
            {
                _edgeOpenings[edgeIdx] = WallOpeningKind.Solid;
                anyStrippedWindow = true;
            }
            else if (cur == WallOpeningKind.Door || cur == WallOpeningKind.WideArchPortal)
            {
                anyPreservedDoor = true;
            }
        }

        public bool TryAddWallLine<TTerrain>(
            int story,
            CellCoord cA,
            CellCoord cB,
            in TTerrain terrainSampler) where TTerrain : struct, ITerrainProbeSource
        {
            if ((uint)story >= MaxStories) return false;

            // 90 derece gonye kilidi: egik cizgi baskin eksene kilitlenir
            int dx = cB.X - cA.X;
            int dz = cB.Z - cA.Z;
            if (dx == 0 && dz == 0) return false;

            int x0 = cA.X;
            int z0 = cA.Z;
            int x1 = cB.X;
            int z1 = cB.Z;
            if (System.Math.Abs(dx) >= System.Math.Abs(dz))
            {
                z1 = z0;
            }
            else
            {
                x1 = x0;
            }

            int minX = x0 < x1 ? x0 : x1;
            int maxX = x0 > x1 ? x0 : x1;
            int minZ = z0 < z1 ? z0 : z1;
            int maxZ = z0 > z1 ? z0 : z1;

            if (!EnsureGridWindowCovers(minX, maxX, minZ, maxZ))
            {
                return false;
            }

            bool anyChanged = false;
            if (z0 == z1)
            {
                // Yatay duvar (X boyunca, satir vz)
                int vz = z0 - _gridOriginZ;
                if ((uint)vz >= VertexDim) return false;
                int gx0 = minX - _gridOriginX;
                int gx1 = maxX - _gridOriginX;
                if (gx0 < 0 || gx1 > GridDim) return false;

                for (int gx = gx0; gx < gx1; gx++)
                {
                    int eIdx = HorizEdgeIdx(story, gx, vz);
                    bool sOcc = vz > 0 && IsCellOccupiedLocalIndex(story, gx, vz - 1);
                    bool nOcc = vz < GridDim && IsCellOccupiedLocalIndex(story, gx, vz);
                    if (sOcc && nOcc)
                    {
                        if (_edgeExplicit[eIdx] != PartitionInterior)
                        {
                            _edgeExplicit[eIdx] = PartitionInterior;
                            anyChanged = true;
                        }
                    }
                    else if (!sOcc && !nOcc)
                    {
                        if (_edgeExplicit[eIdx] != PartitionFreestanding)
                        {
                            _edgeExplicit[eIdx] = PartitionFreestanding;
                            anyChanged = true;
                        }
                    }
                }
            }
            else
            {
                // Dikey duvar (Z boyunca, sutun vx)
                int vx = x0 - _gridOriginX;
                if ((uint)vx >= VertexDim) return false;
                int gz0 = minZ - _gridOriginZ;
                int gz1 = maxZ - _gridOriginZ;
                if (gz0 < 0 || gz1 > GridDim) return false;

                for (int gz = gz0; gz < gz1; gz++)
                {
                    int eIdx = VertEdgeIdx(story, vx, gz);
                    bool wOcc = vx > 0 && IsCellOccupiedLocalIndex(story, vx - 1, gz);
                    bool eOcc = vx < GridDim && IsCellOccupiedLocalIndex(story, vx, gz);
                    if (wOcc && eOcc)
                    {
                        if (_edgeExplicit[eIdx] != PartitionInterior)
                        {
                            _edgeExplicit[eIdx] = PartitionInterior;
                            anyChanged = true;
                        }
                    }
                    else if (!wOcc && !eOcc)
                    {
                        if (_edgeExplicit[eIdx] != PartitionFreestanding)
                        {
                            _edgeExplicit[eIdx] = PartitionFreestanding;
                            anyChanged = true;
                        }
                    }
                }
            }

            if (!anyChanged) return false;

            // AK-08: Dis duvar zinciri kapali bir alan cevirdiyse icerideki hucreleri otomatik OccupiedRoom yap!
            PromoteEnclosedFreestandingRooms(story);

            if (story + 1 > StoryCount)
            {
                StoryCount = story + 1;
            }

            if (StoryCount > 1)
            {
                AutoEnsureStairwellsForAllStoriesInternal(rebuildIfAdded: false);
            }

            RebuildTopologyAndPostsSinglePass(in terrainSampler);
            PushUndoSnapshot();
            return true;
        }

        public bool TryToggleCornerChamfer45(int story, CellCoord cornerCell)
        {
            if ((uint)story >= MaxStories || !TryCellToGridIndex(cornerCell, out int gx, out int gz))
                return false;

            int cIdx = CellIdx(story, gx, gz);
            GridCellFlags flags = _cells[cIdx];
            if ((flags & GridCellFlags.OccupiedRoom) == 0 || (flags & GridCellFlags.BuiltLocked) != 0)
                return false;

            if (_cellChamfers[cIdx] != CornerChamferMask.None)
            {
                _cellChamfers[cIdx] = CornerChamferMask.None;
                _chamferOpenings[cIdx] = WallOpeningKind.Solid;
                if (StoryCount > 1)
                {
                    AutoEnsureStairwellsForAllStoriesInternal(rebuildIfAdded: false);
                }
                RebuildTopologyAndPostsFromCache();
                PushUndoSnapshot();
                return true;
            }

            CornerChamferMask validMask = DetectValidOuterCornerChamfer(story, gx, gz);
            if (validMask == CornerChamferMask.None)
            {
                return false;
            }

            _cellChamfers[cIdx] = validMask;
            _chamferOpenings[cIdx] = WallOpeningKind.Solid;
            if (StoryCount > 1)
            {
                AutoEnsureStairwellsForAllStoriesInternal(rebuildIfAdded: false);
            }
            RebuildTopologyAndPostsFromCache();
            PushUndoSnapshot();
            return true;
        }

        public bool TryCycleWallOpening(int wallBayId)
        {
            int bayIdx = FindWallBayIndex(wallBayId);
            if (bayIdx < 0 || bayIdx >= _bayRefCount) return false;

            ModularWallBay bay = WallBays[bayIdx];
            if (bay.IsBuiltLocked || bay.EdgeKind == ModularEdgeKind.OpenFreestandingWall)
                return false;

            WallOpeningKind next;
            if (bay.EdgeKind == ModularEdgeKind.InteriorPartition || bay.EdgeKind == ModularEdgeKind.OpenPortal)
            {
                next = bay.Opening switch
                {
                    WallOpeningKind.Solid => WallOpeningKind.Door,
                    WallOpeningKind.Door => WallOpeningKind.WideArchPortal,
                    _ => WallOpeningKind.Solid
                };
            }
            else
            {
                // Dis duvar veya 45 deg pah duvari: S-06 ust kat balkonsuzda Door atlanir!
                bool allowDoor = bay.StoryIndex == 0 || bay.HasBalconyOutside;
                bool allowDoubleWindow = bay.SpanM >= FullBayM - 0.01f;
                next = bay.Opening switch
                {
                    WallOpeningKind.Solid => allowDoor ? WallOpeningKind.Door : WallOpeningKind.SingleWindow,
                    WallOpeningKind.Door => WallOpeningKind.SingleWindow,
                    WallOpeningKind.SingleWindow => allowDoubleWindow ? WallOpeningKind.DoubleWindow : WallOpeningKind.Solid,
                    _ => WallOpeningKind.Solid
                };
            }

            ApplyOpeningToBayRef(_bayRefs[bayIdx], next);
            RebuildTopologyAndPostsFromCache();
            PushUndoSnapshot();
            return true;
        }

        public bool TrySetWallOpening(int wallBayId, WallOpeningKind opening)
        {
            int bayIdx = FindWallBayIndex(wallBayId);
            if (bayIdx < 0 || bayIdx >= _bayRefCount) return false;

            ModularWallBay bay = WallBays[bayIdx];
            if (bay.IsBuiltLocked) return false;

            if (bay.EdgeKind == ModularEdgeKind.InteriorPartition || bay.EdgeKind == ModularEdgeKind.OpenPortal)
            {
                if (opening == WallOpeningKind.SingleWindow || opening == WallOpeningKind.DoubleWindow)
                    return false;
            }
            else if (bay.EdgeKind == ModularEdgeKind.Exterior || bay.EdgeKind == ModularEdgeKind.ChamferExterior45)
            {
                if (opening == WallOpeningKind.WideArchPortal) return false;
                if (opening == WallOpeningKind.Door && bay.StoryIndex > 0 && !bay.HasBalconyOutside)
                    return false;
                if (opening == WallOpeningKind.DoubleWindow && bay.SpanM < FullBayM - 0.01f)
                    return false;
            }

            ApplyOpeningToBayRef(_bayRefs[bayIdx], opening);
            RebuildTopologyAndPostsFromCache();
            PushUndoSnapshot();
            return true;
        }

        public bool TryPlaceOrRotateStairwell(
            int fromStory,
            CellCoord cell,
            byte direction4,
            ModularStairKind kind = ModularStairKind.Staircase13Step)
        {
            if (fromStory < 0 || fromStory >= StoryCount - 1 || fromStory >= MaxStories - 1)
                return false;

            byte dir = (byte)(direction4 & 3);
            if (kind == ModularStairKind.Staircase13Step)
            {
                if (!IsValidStairwellPlacement(fromStory, cell, dir))
                    return false;
            }
            else
            {
                if (!IsValidVerticalLadderPlacement(fromStory, cell))
                    return false;
            }

            LabelStoryComponentsZeroGc(fromStory + 1);
            if (!TryCellToGridIndex(cell, out int gx, out int gz))
                return false;
            byte cid = _scratchCompIds[gz * GridDim + gx];
            if (cid == 0)
                return false;

            // Ayni kat ve ayni bagimsiz bilesen icin mevcut merdiven varsa guncelle, yoksa ekle
            int existing = -1;
            for (int i = 0; i < _stairwellCount; i++)
            {
                if (_stairwellSlots[i].FromStory == (byte)fromStory &&
                    GetSlotComponentIdFromScratch(in _stairwellSlots[i]) == cid)
                {
                    existing = i;
                    break;
                }
            }

            var spec = new ModularStairwellSpec
            {
                OriginCell = cell,
                FromStory = (byte)fromStory,
                Direction4 = dir,
                StairKind = kind,
                ComponentIndex = cid,
                IsValid = true
            };

            if (existing >= 0)
            {
                _stairwellSlots[existing] = spec;
            }
            else if (_stairwellCount < MaxStairwellSlots)
            {
                _stairwellSlots[_stairwellCount++] = spec;
            }
            else
            {
                return false;
            }

            RebuildTopologyAndPostsFromCache();
            PushUndoSnapshot();
            return true;
        }

        public bool TryResizeWallByGridSteps<TTerrain>(
            int wallBayId,
            int deltaHalfModules,
            bool uniformScaleAll,
            in TTerrain terrainSampler) where TTerrain : struct, ITerrainProbeSource
        {
            if (deltaHalfModules == 0) return false;
            int bayIdx = FindWallBayIndex(wallBayId);
            if (bayIdx < 0 || bayIdx >= _bayRefCount) return false;

            ModularWallBay bay = WallBays[bayIdx];
            BaySourceRef bref = _bayRefs[bayIdx];
            if (bay.EdgeKind != ModularEdgeKind.Exterior || bref.IsChamfer != 0)
                return false;

            if (uniformScaleAll)
            {
                return TryUniformScaleAll(bref, deltaHalfModules, in terrainSampler);
            }

            return TryStretchSingleWall(bref, deltaHalfModules, in terrainSampler);
        }

        public bool TryEraseCellOrEdge<TTerrain>(
            int story,
            CellCoord cell,
            int optionalWallBayId,
            in TTerrain terrainSampler) where TTerrain : struct, ITerrainProbeSource
        {
            if ((uint)story >= MaxStories) return false;

            // 1) Belirli bir duvar bolmesi (ic bolme veya bagimsiz duvar) siliniyorsa
            if (optionalWallBayId >= 0)
            {
                int bayIdx = FindWallBayIndex(optionalWallBayId);
                if (bayIdx < 0 || bayIdx >= _bayRefCount) return false;

                ModularWallBay bay = WallBays[bayIdx];
                if (bay.IsBuiltLocked) return false; // S-09: insa edilmis kilitli duvar silinemez

                BaySourceRef bref = _bayRefs[bayIdx];
                if (bay.EdgeKind == ModularEdgeKind.InteriorPartition ||
                    bay.EdgeKind == ModularEdgeKind.OpenPortal ||
                    bay.EdgeKind == ModularEdgeKind.OpenFreestandingWall)
                {
                    ClearExplicitWallBayRef(bref);
                    if (StoryCount > 1)
                    {
                        AutoEnsureStairwellsForAllStoriesInternal(rebuildIfAdded: false);
                    }
                    RebuildTopologyAndPostsSinglePass(in terrainSampler);
                    PushUndoSnapshot();
                    return true;
                }

                // Dis duvar silinmek istendiyse ic tarafindaki hucreyi (kilitli degilse) sil
                if (bref.IsChamfer != 0)
                {
                    if ((_cells[bref.ChamferCellFlatIdx] & GridCellFlags.BuiltLocked) != 0)
                        return false;
                    _cellChamfers[bref.ChamferCellFlatIdx] = CornerChamferMask.None;
                    if (StoryCount > 1)
                    {
                        AutoEnsureStairwellsForAllStoriesInternal(rebuildIfAdded: false);
                    }
                    RebuildTopologyAndPostsSinglePass(in terrainSampler);
                    PushUndoSnapshot();
                    return true;
                }

                // Dis kenarin ic tarafindaki ilk hucreye dus
                int innerGx = bref.IsVertical != 0 ? (bref.OutwardSign > 0 ? bref.StartX - 1 : bref.StartX) : bref.StartX;
                int innerGz = bref.IsVertical != 0 ? bref.StartZ : (bref.OutwardSign > 0 ? bref.StartZ - 1 : bref.StartZ);
                cell = new CellCoord(innerGx + _gridOriginX, innerGz + _gridOriginZ);
                story = bref.Story;
            }

            // 2) Hucre silme (S-09: BuiltLocked hucre kesinlikle korunur)
            if (!TryCellToGridIndex(cell, out int gx, out int gz))
                return false;

            int cIdx = CellIdx(story, gx, gz);
            GridCellFlags flags = _cells[cIdx];
            if ((flags & GridCellFlags.OccupiedRoom) == 0) return false;
            if ((flags & GridCellFlags.BuiltLocked) != 0) return false;

            _cells[cIdx] &= ~(GridCellFlags.OccupiedRoom | GridCellFlags.SupportedJetty | GridCellFlags.SupportedPorch | GridCellFlags.InvalidTerrain);
            _cellRoomIds[cIdx] = 0;
            _cellChamfers[cIdx] = CornerChamferMask.None;
            _chamferOpenings[cIdx] = WallOpeningKind.Solid;

            // Bu hucreye degip artik ic bolme olmaktan cikan kenarlari temizle (otomatik dis duvara doner -> AK-10)
            CleanupOrphanPartitionEdgesAroundCell(story, gx, gz);
            SanitizeInvalidChamfers(story);

            // Bosalan en ust katlari buda (StoryCount >= 1)
            while (StoryCount > 1 && GetOccupiedCellCount(StoryCount - 1) == 0)
            {
                StoryCount--;
            }

            if (StoryCount > 1)
            {
                AutoEnsureStairwellsForAllStoriesInternal(rebuildIfAdded: false);
            }

            RebuildTopologyAndPostsSinglePass(in terrainSampler);
            PushUndoSnapshot();
            return true;
        }

        public void StampStarterPreset<TTerrain>(
            StarterPresetKind preset,
            Vector2 originXZ,
            float yawRad,
            in TTerrain terrainSampler) where TTerrain : struct, ITerrainProbeSource
        {
            Clear();
            OriginXZ = originXZ;
            PrimaryYawRad = yawRad;
            RoofStyle = RoofStylePreset.Gable;

            switch (preset)
            {
                case StarterPresetKind.HunterCabin1Story:
                {
                    // 6.4m x 4.8m (4x3 hucre, 1 kat, Besik)
                    StoryCount = 1;
                    StampRectRaw(0, -2, 1, -1, 1, 1);
                    // On guney cephe (vz = -1 - (-12) = 11): sol bolme Kapi, sag bolme 1 Pencere; arka kuzey: 1 Pencere
                    SetRawHorizOpening(0, -2, -1, 2, WallOpeningKind.Door);
                    SetRawHorizOpening(0, 0, -1, 2, WallOpeningKind.SingleWindow);
                    SetRawHorizOpening(0, -2, 2, 2, WallOpeningKind.SingleWindow);
                    break;
                }
                case StarterPresetKind.FamilyHouse2Story:
                {
                    // 6.4m x 6.4m (4x4 hucre, 2 kat, Besik)
                    StoryCount = 2;
                    StampRectRaw(0, -2, 1, -2, 1, 1);
                    StampRectRaw(1, -2, 1, -2, 1, 2);
                    // Zemin kat ic bolme (x=0, z=0..2) kapili
                    SetRawVertPartition(0, 0, 0, 2, WallOpeningKind.Door);
                    // Zemin kat on kapi + on pencere + arka pencere
                    SetRawHorizOpening(0, -2, -2, 2, WallOpeningKind.Door);
                    SetRawHorizOpening(0, 0, -2, 2, WallOpeningKind.SingleWindow);
                    SetRawHorizOpening(0, -2, 2, 2, WallOpeningKind.SingleWindow);
                    // 2. kat hizali pencereler (tek parca tam-boy sove diregi birlesimi!)
                    SetRawHorizOpening(1, -2, -2, 2, WallOpeningKind.SingleWindow);
                    SetRawHorizOpening(1, 0, -2, 2, WallOpeningKind.SingleWindow);
                    SetRawHorizOpening(1, -2, 2, 2, WallOpeningKind.SingleWindow);
                    // 1x2 merdiven kuyusu
                    _stairwellSlots[0] = new ModularStairwellSpec
                    {
                        OriginCell = new CellCoord(1, -1),
                        FromStory = 0,
                        Direction4 = 0, // +Z
                        IsValid = true
                    };
                    _stairwellCount = 1;
                    break;
                }
                case StarterPresetKind.LManor2Story:
                {
                    // 9.6m x 6.4m L-plan (2 kat, Vadi-Mahya Besik)
                    StoryCount = 2;
                    for (int s = 0; s < 2; s++)
                    {
                        // Ana kanat: 6x2 (9.6m x 3.2m), Yan kanat: 2x2 (3.2m x 3.2m)
                        StampRectRaw(s, -3, 2, -2, -1, (byte)(s * 2 + 1));
                        StampRectRaw(s, -3, -2, 0, 1, (byte)(s * 2 + 2));
                        // Kanatlar arasi ortak duvar: kapili ic bolme (z=0, x=-3..-2)
                        SetRawHorizPartition(s, -3, 0, 2, WallOpeningKind.Door);
                    }
                    // Zemin kat on kapi + 2 pencere, ust kat hizali 3 pencere
                    SetRawHorizOpening(0, -1, -2, 2, WallOpeningKind.Door);
                    SetRawHorizOpening(0, 1, -2, 2, WallOpeningKind.SingleWindow);
                    SetRawHorizOpening(0, -3, 2, 2, WallOpeningKind.SingleWindow);
                    SetRawHorizOpening(1, -1, -2, 2, WallOpeningKind.SingleWindow);
                    SetRawHorizOpening(1, 1, -2, 2, WallOpeningKind.SingleWindow);
                    SetRawHorizOpening(1, -3, 2, 2, WallOpeningKind.SingleWindow);
                    _stairwellSlots[0] = new ModularStairwellSpec
                    {
                        OriginCell = new CellCoord(1, -2),
                        FromStory = 0,
                        Direction4 = 0, // +Z
                        IsValid = true
                    };
                    _stairwellCount = 1;
                    break;
                }
                case StarterPresetKind.TWorkshop2Story:
                {
                    // 9.6m x 6.4m T-plan (2 kat, Vadi-Mahya Besik)
                    StoryCount = 2;
                    for (int s = 0; s < 2; s++)
                    {
                        // Ust ana govde: 6x2 (9.6m x 3.2m), On govde: 2x2 (3.2m x 3.2m)
                        StampRectRaw(s, -3, 2, 0, 1, (byte)(s * 2 + 1));
                        StampRectRaw(s, -1, 0, -2, -1, (byte)(s * 2 + 2));
                        // Ortak gecis: kapili ic bolme (z=0, x=-1..0)
                        SetRawHorizPartition(s, -1, 0, 2, WallOpeningKind.Door);
                    }
                    SetRawHorizOpening(0, -1, -2, 2, WallOpeningKind.Door);
                    SetRawHorizOpening(0, -3, 2, 2, WallOpeningKind.SingleWindow);
                    SetRawHorizOpening(0, 1, 2, 2, WallOpeningKind.SingleWindow);
                    SetRawHorizOpening(1, -1, -2, 2, WallOpeningKind.SingleWindow);
                    SetRawHorizOpening(1, -3, 2, 2, WallOpeningKind.SingleWindow);
                    SetRawHorizOpening(1, 1, 2, 2, WallOpeningKind.SingleWindow);
                    _stairwellSlots[0] = new ModularStairwellSpec
                    {
                        OriginCell = new CellCoord(1, 0),
                        FromStory = 0,
                        Direction4 = 0, // +Z
                        IsValid = true
                    };
                    _stairwellCount = 1;
                    break;
                }
            }

            if (StoryCount > 1)
            {
                AutoEnsureStairwellsForAllStoriesInternal(rebuildIfAdded: false);
            }

            RebuildTopologyAndPostsSinglePass(in terrainSampler);
            PushUndoSnapshot();
        }

        public bool TryUndo()
        {
            if (_undoHead == _undoTail) return false;
            _undoHead = (_undoHead - 1 + SnapshotSlots) % SnapshotSlots;
            LoadStateFromSlot(_undoHead);
            RebuildTopologyAndPostsFromCache();
            return true;
        }

        public bool TryRedo()
        {
            if (_undoHead == _undoTop) return false;
            _undoHead = (_undoHead + 1) % SnapshotSlots;
            LoadStateFromSlot(_undoHead);
            RebuildTopologyAndPostsFromCache();
            return true;
        }

        public void LockBuiltRegionsFromNodes(ReadOnlySpan<Vector3> builtWorldPositions)
        {
            const float lockMarginM = 0.35f;
            for (int i = 0; i < builtWorldPositions.Length; i++)
            {
                Vector3 wp = builtWorldPositions[i];
                Vector2 local = WorldToLocalXZ(new Vector2(wp.X, wp.Z));
                int story = (int)MathF.Floor((wp.Y - BaseGroundY + 0.35f) / MathF.Max(1.0f, StoryHeightM));
                if (story < 0) story = 0;
                if (story >= MaxStories) story = MaxStories - 1;

                int minCx = (int)MathF.Floor((local.X - lockMarginM) / HalfModuleM);
                int maxCx = (int)MathF.Floor((local.X + lockMarginM) / HalfModuleM);
                int minCz = (int)MathF.Floor((local.Y - lockMarginM) / HalfModuleM);
                int maxCz = (int)MathF.Floor((local.Y + lockMarginM) / HalfModuleM);

                for (int cz = minCz; cz <= maxCz; cz++)
                {
                    for (int cx = minCx; cx <= maxCx; cx++)
                    {
                        if (!TryCellToGridIndex(new CellCoord(cx, cz), out int gx, out int gz))
                            continue;
                        int cIdx = CellIdx(story, gx, gz);
                        if ((_cells[cIdx] & GridCellFlags.OccupiedRoom) != 0)
                        {
                            _cells[cIdx] |= GridCellFlags.BuiltLocked;
                        }
                    }
                }

                // Yakin kenarlari da kilitli isaretle
                float fx = local.X / HalfModuleM - _gridOriginX;
                float fz = local.Y / HalfModuleM - _gridOriginZ;
                int nearVx = (int)MathF.Round(fx);
                int nearVz = (int)MathF.Round(fz);
                int cellGx = (int)MathF.Floor(fx);
                int cellGz = (int)MathF.Floor(fz);

                if (MathF.Abs(fz - nearVz) * HalfModuleM <= lockMarginM &&
                    (uint)nearVz < VertexDim && (uint)cellGx < GridDim)
                {
                    _edgeBuiltLocked[HorizEdgeIdx(story, cellGx, nearVz)] = 1;
                }
                if (MathF.Abs(fx - nearVx) * HalfModuleM <= lockMarginM &&
                    (uint)nearVx < VertexDim && (uint)cellGz < GridDim)
                {
                    _edgeBuiltLocked[VertEdgeIdx(story, nearVx, cellGz)] = 1;
                }
            }

            RebuildTopologyAndPostsFromCache();
        }

        // ==================== TEK GECISLI TOPOLOJI & DIREK URETICISI (0-GC) ====================

        private void RebuildTopologyAndPostsFromCache()
        {
            var cached = new CachedTerrainSource(this);
            RebuildTopologyAndPostsSinglePass(in cached);
        }

        public void RebuildTopologyAndPostsSinglePass<TTerrain>(in TTerrain terrainSampler)
            where TTerrain : struct, ITerrainProbeSource
        {
            Posts.Clear();
            WallBays.Clear();
            Stairwells.Clear();
            OccupiedCells.Clear();
            _bayRefCount = 0;

            bool isRealTerrainSource = typeof(TTerrain) != typeof(CachedTerrainSource);

            // 1) Gecici bayraklari temizle, OccupiedCells ve yerel sinirlari topla
            float bMinX = float.MaxValue, bMaxX = float.MinValue;
            float bMinZ = float.MaxValue, bMaxZ = float.MinValue;
            int totalOcc = 0;

            for (int s = 0; s < MaxStories; s++)
            {
                int storyOff = s * CellsPerStory;
                for (int gz = 0; gz < GridDim; gz++)
                {
                    for (int gx = 0; gx < GridDim; gx++)
                    {
                        int cIdx = storyOff + gz * GridDim + gx;
                        _cells[cIdx] &= ~(GridCellFlags.SupportedJetty | GridCellFlags.SupportedPorch | GridCellFlags.InvalidTerrain);
                        if ((_cells[cIdx] & GridCellFlags.OccupiedRoom) != 0)
                        {
                            totalOcc++;
                            if (s == 0)
                            {
                                OccupiedCells.Add(new CellCoord(gx + _gridOriginX, gz + _gridOriginZ));
                            }
                            float x0 = (gx + _gridOriginX) * HalfModuleM;
                            float z0 = (gz + _gridOriginZ) * HalfModuleM;
                            if (x0 < bMinX) bMinX = x0;
                            if (x0 + HalfModuleM > bMaxX) bMaxX = x0 + HalfModuleM;
                            if (z0 < bMinZ) bMinZ = z0;
                            if (z0 + HalfModuleM > bMaxZ) bMaxZ = z0 + HalfModuleM;
                        }
                    }
                }
            }

            // Story 0 bos ama ust kat doluysa (uc durum) OccupiedCells'i ust kattan doldur
            if (OccupiedCells.Count == 0 && totalOcc > 0)
            {
                for (int s = 1; s < MaxStories; s++)
                {
                    int storyOff = s * CellsPerStory;
                    for (int gz = 0; gz < GridDim; gz++)
                    {
                        for (int gx = 0; gx < GridDim; gx++)
                        {
                            if ((_cells[storyOff + gz * GridDim + gx] & GridCellFlags.OccupiedRoom) != 0)
                            {
                                OccupiedCells.Add(new CellCoord(gx + _gridOriginX, gz + _gridOriginZ));
                            }
                        }
                    }
                }
            }

            if (totalOcc == 0)
            {
                LocalBoundsMinXZ = Vector2.Zero;
                LocalBoundsMaxXZ = Vector2.Zero;
                Validation = new PlanValidationReport
                {
                    IsValidForConfirm = false,
                    PrimaryIssueCode = 5
                };
                return;
            }

            LocalBoundsMinXZ = new Vector2(bMinX, bMinZ);
            LocalBoundsMaxXZ = new Vector2(bMaxX, bMaxZ);

            // 2) Arazi taramasi (A.2 / S-04 & S-10): BaseGroundY = min(gecerli dolu oda kose groundY), avlu ic boslugu haric
            int invalidTerrainCount = 0;
            int unsupportedUpperCount = 0;
            byte primaryIssue = 0;
            float minValidGroundY = float.PositiveInfinity;
            float maxValidGroundY = float.NegativeInfinity;
            float fallbackGroundY = float.PositiveInfinity;

            for (int gz = 0; gz < GridDim; gz++)
            {
                for (int gx = 0; gx < GridDim; gx++)
                {
                    int c0 = CellIdx(0, gx, gz);
                    if ((_cells[c0] & GridCellFlags.OccupiedRoom) == 0) continue;

                    TerrainProbeResult centerProbe = ProbeAndCacheCell(gx, gz, isRealTerrainSource, in terrainSampler);
                    if (centerProbe.GroundY < fallbackGroundY) fallbackGroundY = centerProbe.GroundY;

                    bool cellInvalid = !centerProbe.IsValid;
                    byte cellIssue = GetTerrainIssueCode(in centerProbe);

                    // 4 koseyi de tara (A.2: en alcak gecerli kose + egim farki & S-10 su/ucurum denetimi)
                    for (int dz = 0; dz <= 1; dz++)
                    {
                        for (int dx = 0; dx <= 1; dx++)
                        {
                            TerrainProbeResult vp = ProbeAndCacheVertex(gx + dx, gz + dz, isRealTerrainSource, in terrainSampler);
                            if (vp.GroundY < fallbackGroundY) fallbackGroundY = vp.GroundY;
                            if (vp.IsValid)
                            {
                                if (vp.GroundY < minValidGroundY) minValidGroundY = vp.GroundY;
                                if (vp.GroundY > maxValidGroundY) maxValidGroundY = vp.GroundY;
                            }
                            else
                            {
                                cellInvalid = true;
                                if (cellIssue == 0) cellIssue = GetTerrainIssueCode(in vp);
                            }
                        }
                    }

                    if (centerProbe.IsValid)
                    {
                        if (centerProbe.GroundY < minValidGroundY) minValidGroundY = centerProbe.GroundY;
                        if (centerProbe.GroundY > maxValidGroundY) maxValidGroundY = centerProbe.GroundY;
                    }

                    if (cellInvalid)
                    {
                        _cells[c0] |= GridCellFlags.InvalidTerrain;
                        invalidTerrainCount++;
                        if (primaryIssue == 0) primaryIssue = cellIssue;
                    }
                }
            }

            if (float.IsFinite(minValidGroundY))
            {
                BaseGroundY = minValidGroundY;
            }
            else if (float.IsFinite(fallbackGroundY))
            {
                BaseGroundY = fallbackGroundY;
            }

            float slopeDiffM = (float.IsFinite(minValidGroundY) && float.IsFinite(maxValidGroundY))
                ? MathF.Max(0f, maxValidGroundY - minValidGroundY)
                : 0f;
            bool markHighSideRetainingWall = false;
            if (slopeDiffM > SteepCliffSlopeLimitM)
            {
                if (primaryIssue == 0) primaryIssue = 2; // SteepCliff
                invalidTerrainCount++;
            }
            else if (slopeDiffM > RetainingWallSlopeThresholdM)
            {
                markHighSideRetainingWall = true;
            }

            // 3) Ust kat destegi, <= 1.60m Cumba (SupportedJetty) & > 1.60m Sundurma Diregi (PorchColumn) (S-05)
            for (int s = 1; s < StoryCount; s++)
            {
                ComputeManhattanDistanceFromStorySupport(s - 1);
                int storyOff = s * CellsPerStory;

                for (int gz = 0; gz < GridDim; gz++)
                {
                    for (int gx = 0; gx < GridDim; gx++)
                    {
                        int cIdx = storyOff + gz * GridDim + gx;
                        if ((_cells[cIdx] & GridCellFlags.OccupiedRoom) == 0) continue;

                        byte dist = _scratchManDist[gz * GridDim + gx];
                        if (dist == 0)
                        {
                            // Alt katta dogrudan oda/sundurma destegi var
                            continue;
                        }
                        if (dist == 1)
                        {
                            // S-05: Alt kat dis duvarindan <= 1.60m (1 hucre) cikma -> SupportedJetty!
                            _cells[cIdx] |= GridCellFlags.SupportedJetty;
                            continue;
                        }

                        // S-05: > 1.60m cikma -> altinda gecerli arazi varsa SupportedPorch + PorchColumn, yoksa kirmizi uyari
                        TerrainProbeResult probe = ProbeAndCacheCell(gx, gz, isRealTerrainSource, in terrainSampler);
                        bool cornersValid = probe.IsValid;
                        for (int dz = 0; dz <= 1 && cornersValid; dz++)
                        {
                            for (int dx = 0; dx <= 1; dx++)
                            {
                                TerrainProbeResult vp = ProbeAndCacheVertex(gx + dx, gz + dz, isRealTerrainSource, in terrainSampler);
                                if (!vp.IsValid)
                                {
                                    cornersValid = false;
                                    break;
                                }
                            }
                        }

                        if (cornersValid)
                        {
                            _cells[cIdx] |= GridCellFlags.SupportedPorch;
                            for (int below = 0; below < s; below++)
                            {
                                int belowIdx = CellIdx(below, gx, gz);
                                if ((_cells[belowIdx] & GridCellFlags.OccupiedRoom) == 0)
                                {
                                    _cells[belowIdx] |= GridCellFlags.SupportedPorch;
                                }
                            }
                        }
                        else
                        {
                            _cells[cIdx] |= GridCellFlags.InvalidTerrain;
                            unsupportedUpperCount++;
                            invalidTerrainCount++;
                            if (primaryIssue == 0)
                            {
                                byte tCode = GetTerrainIssueCode(in probe);
                                primaryIssue = tCode != 0 ? tCode : (byte)4; // 4 = Overhang
                            }
                        }
                    }
                }
            }

            // 4) Kat bazli kenar siniflandirmasi, ic avlu BFS (S-03), tek gecisli WallBays ve Posts uretimi
            int nextBayId = 1;
            for (int s = 0; s < StoryCount; s++)
            {
                RunOuterSpaceFloodFill(s);
                BuildStoryEdgesAndWallBays(s, ref nextBayId, isRealTerrainSource, in terrainSampler);
            }

            // 5) SupportedPorch dis koselerine otomatik zemin kat PorchColumn direkleri (S-05)
            EmitPorchSupportColumns(isRealTerrainSource, in terrainSampler);

            // 6) Genis ic salonlar (> 4.20m x 4.20m) icin ic tasiyici aks direkleri (InteriorGridSupport)
            EmitInteriorGridSupportPosts(isRealTerrainSource, in terrainSampler);

            // 7) Aciklik kenar soveleri (OpeningJamb — yalnizca 3.20m bolmelerde, 0.25m birlestirme ile tam-boy!)
            EmitOpeningJambPosts(isRealTerrainSource, in terrainSampler);

            // 8) Tum direklerin GroundY / BaseY / TopY / WorldXZ degerlerini son kez dogrula (S-04 sifir havada direk!)
            FinalizePostsGeometry(isRealTerrainSource, in terrainSampler);

            // 9) Merdiven kuyusu yeniden konumlandirma / temizleme (S-08)
            ValidateAndRelocateStairwells();

            bool missingStairHint = false;
            if (StoryCount >= 2)
            {
                for (int fs = 0; fs < StoryCount - 1 && !missingStairHint; fs++)
                {
                    int compCount = LabelStoryComponentsZeroGc(fs + 1);
                    for (byte cid = 1; cid <= compCount; cid++)
                    {
                        bool found = false;
                        for (int i = 0; i < Stairwells.Count; i++)
                        {
                            ModularStairwellSpec st = Stairwells[i];
                            if (!st.IsValid || st.FromStory != fs) continue;
                            if (st.ComponentIndex == cid || GetSlotComponentIdFromScratch(in st) == cid)
                            {
                                found = true;
                                break;
                            }
                        }
                        if (!found)
                        {
                            missingStairHint = true;
                            break;
                        }
                    }
                }
            }

            Validation = new PlanValidationReport
            {
                IsValidForConfirm = totalOcc > 0 && invalidTerrainCount == 0 && unsupportedUpperCount == 0,
                InvalidTerrainCellCount = invalidTerrainCount,
                UnsupportedUpperCellCount = unsupportedUpperCount,
                MissingStairwellHint = missingStairHint,
                PrimaryIssueCode = primaryIssue,
                MarkHighSideRetainingWall = markHighSideRetainingWall,
                SlopeDiffM = slopeDiffM
            };
        }

        // ==================== TOPOLOJI IC YARDIMCILARI (0-GC) ====================

        private void RunOuterSpaceFloodFill(int story)
        {
            int storyOff = story * CellsPerStory;
            int qHead = 0, qTail = 0;

            for (int i = 0; i < CellsPerStory; i++)
            {
                if ((_cells[storyOff + i] & GridCellFlags.OccupiedRoom) != 0)
                {
                    _scratchFlood[i] = 2; // Occupied
                }
                else
                {
                    _scratchFlood[i] = 0; // Unvisited empty
                }
            }

            // 24x24 sinirindaki tum bos hucrelerden dis uzay BFS baslat
            for (int gx = 0; gx < GridDim; gx++)
            {
                TryEnqueueOuterFlood(gx, 0, ref qTail);
                TryEnqueueOuterFlood(gx, GridDim - 1, ref qTail);
            }
            for (int gz = 1; gz < GridDim - 1; gz++)
            {
                TryEnqueueOuterFlood(0, gz, ref qTail);
                TryEnqueueOuterFlood(GridDim - 1, gz, ref qTail);
            }

            while (qHead < qTail)
            {
                int idx = _scratchQueue[qHead++];
                int gx = idx % GridDim;
                int gz = idx / GridDim;
                if (gx > 0) TryEnqueueOuterFlood(gx - 1, gz, ref qTail);
                if (gx + 1 < GridDim) TryEnqueueOuterFlood(gx + 1, gz, ref qTail);
                if (gz > 0) TryEnqueueOuterFlood(gx, gz - 1, ref qTail);
                if (gz + 1 < GridDim) TryEnqueueOuterFlood(gx, gz + 1, ref qTail);
            }

            // 0 kalan bos hucreler = Kapali Ic Avlu (O-Plan, S-03)!
            for (int i = 0; i < CellsPerStory; i++)
            {
                _courtyardMap[storyOff + i] = _scratchFlood[i] == 0 ? (byte)1 : (byte)0;
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private void TryEnqueueOuterFlood(int gx, int gz, ref int qTail)
        {
            int idx = gz * GridDim + gx;
            if (_scratchFlood[idx] == 0)
            {
                _scratchFlood[idx] = 1; // Outer space
                _scratchQueue[qTail++] = idx;
            }
        }

        private void BuildStoryEdgesAndWallBays<TTerrain>(
            int story,
            ref int nextBayId,
            bool isRealTerrain,
            in TTerrain terrainSampler) where TTerrain : struct, ITerrainProbeSource
        {
            Array.Clear(_scratchEdgeKind, 0, EdgesPerStory);
            Array.Clear(_scratchVertDegree, 0, TotalVertices2D);
            Array.Clear(_scratchVertHasHoriz, 0, TotalVertices2D);
            Array.Clear(_scratchVertHasVert, 0, TotalVertices2D);
            Array.Clear(_scratchVertHasInt, 0, TotalVertices2D);
            Array.Clear(_scratchVertIsChamferEnd, 0, TotalVertices2D);

            int edgeBase = story * EdgesPerStory;

            // A) Yatay kenarlari siniflandir (gx in 0..23, vz in 0..24)
            for (int vz = 0; vz < VertexDim; vz++)
            {
                for (int gx = 0; gx < GridDim; gx++)
                {
                    bool sOcc = vz > 0 && IsCellOccupiedLocalIndex(story, gx, vz - 1);
                    bool nOcc = vz < GridDim && IsCellOccupiedLocalIndex(story, gx, vz);

                    // Pahlanmis dis kose kenarlari bastirilir (yerine ChamferExterior45 basilir)
                    if (sOcc && !nOcc && IsNorthEdgeCutByChamfer(story, gx, vz - 1)) continue;
                    if (nOcc && !sOcc && IsSouthEdgeCutByChamfer(story, gx, vz)) continue;

                    int localE = HorizEdgeLocalIdx(gx, vz);
                    int globalE = edgeBase + localE;
                    ModularEdgeKind kind = ModularEdgeKind.None;

                    if (sOcc != nOcc)
                    {
                        kind = ModularEdgeKind.Exterior;
                    }
                    else if (sOcc && nOcc)
                    {
                        if (_edgeExplicit[globalE] == PartitionInterior)
                        {
                            kind = _edgeOpenings[globalE] == WallOpeningKind.WideArchPortal
                                ? ModularEdgeKind.OpenPortal
                                : ModularEdgeKind.InteriorPartition;
                        }
                    }
                    else
                    {
                        if (_edgeExplicit[globalE] == PartitionFreestanding)
                        {
                            kind = ModularEdgeKind.OpenFreestandingWall;
                        }
                    }

                    if (kind != ModularEdgeKind.None)
                    {
                        _scratchEdgeKind[localE] = kind;
                        MarkVertexIncident(gx, vz, isVertEdge: false, kind);
                        MarkVertexIncident(gx + 1, vz, isVertEdge: false, kind);
                    }
                }
            }

            // B) Dikey kenarlari siniflandir (vx in 0..24, gz in 0..23)
            for (int gz = 0; gz < GridDim; gz++)
            {
                for (int vx = 0; vx < VertexDim; vx++)
                {
                    bool wOcc = vx > 0 && IsCellOccupiedLocalIndex(story, vx - 1, gz);
                    bool eOcc = vx < GridDim && IsCellOccupiedLocalIndex(story, vx, gz);

                    if (wOcc && !eOcc && IsEastEdgeCutByChamfer(story, vx - 1, gz)) continue;
                    if (eOcc && !wOcc && IsWestEdgeCutByChamfer(story, vx, gz)) continue;

                    int localE = VertEdgeLocalIdx(vx, gz);
                    int globalE = edgeBase + localE;
                    ModularEdgeKind kind = ModularEdgeKind.None;

                    if (wOcc != eOcc)
                    {
                        kind = ModularEdgeKind.Exterior;
                    }
                    else if (wOcc && eOcc)
                    {
                        if (_edgeExplicit[globalE] == PartitionInterior)
                        {
                            kind = _edgeOpenings[globalE] == WallOpeningKind.WideArchPortal
                                ? ModularEdgeKind.OpenPortal
                                : ModularEdgeKind.InteriorPartition;
                        }
                    }
                    else
                    {
                        if (_edgeExplicit[globalE] == PartitionFreestanding)
                        {
                            kind = ModularEdgeKind.OpenFreestandingWall;
                        }
                    }

                    if (kind != ModularEdgeKind.None)
                    {
                        _scratchEdgeKind[localE] = kind;
                        MarkVertexIncident(vx, gz, isVertEdge: true, kind);
                        MarkVertexIncident(vx, gz + 1, isVertEdge: true, kind);
                    }
                }
            }

            // C) 45 derece dis kose pah uclarini isaretle
            for (int gz = 0; gz < GridDim; gz++)
            {
                for (int gx = 0; gx < GridDim; gx++)
                {
                    CornerChamferMask ch = _cellChamfers[CellIdx(story, gx, gz)];
                    if (ch == CornerChamferMask.None) continue;
                    GetChamferVertexPair(gx, gz, ch, out int ax, out int az, out int bx, out int bz);
                    _scratchVertIsChamferEnd[az * VertexDim + ax] = 1;
                    _scratchVertIsChamferEnd[bz * VertexDim + bx] = 1;
                }
            }

            // D) Yatay kenarlari <= 3.20m (2 hucre) yapisal WallBay'lere birlestir
            for (int vz = 0; vz < VertexDim; vz++)
            {
                int gx = 0;
                while (gx < GridDim)
                {
                    int localE = HorizEdgeLocalIdx(gx, vz);
                    ModularEdgeKind kind = _scratchEdgeKind[localE];
                    if (kind == ModularEdgeKind.None)
                    {
                        gx++;
                        continue;
                    }

                    // Ayni yonelim, ayni dis-normal yonu ve ayni aciklikla kesintisiz run bul
                    bool sOcc0 = vz > 0 && IsCellOccupiedLocalIndex(story, gx, vz - 1);
                    sbyte outSign = kind == ModularEdgeKind.Exterior ? (sOcc0 ? (sbyte)+1 : (sbyte)-1) : (sbyte)0;
                    WallOpeningKind runOpening = _edgeOpenings[edgeBase + localE];

                    int runEnd = gx + 1;
                    while (runEnd < GridDim)
                    {
                        int nextLocalE = HorizEdgeLocalIdx(runEnd, vz);
                        ModularEdgeKind nextKind = _scratchEdgeKind[nextLocalE];
                        if (nextKind != kind) break;

                        // Ara dugumde dik duvar kavsagi, kose veya pah ucu varsa bay'i kes!
                        int vMid = vz * VertexDim + runEnd;
                        if (_scratchVertHasVert[vMid] != 0 || _scratchVertIsChamferEnd[vMid] != 0)
                            break;

                        if (kind == ModularEdgeKind.Exterior)
                        {
                            bool sOccN = vz > 0 && IsCellOccupiedLocalIndex(story, runEnd, vz - 1);
                            sbyte nextSign = sOccN ? (sbyte)+1 : (sbyte)-1;
                            if (nextSign != outSign) break;
                        }

                        if (_edgeOpenings[edgeBase + nextLocalE] != runOpening)
                            break;

                        runEnd++;
                    }

                    // Run uzunlugunu ekol aks acikligina gore yapisal bolmelere ayir (Ahsap/Kagir 3.2m, Beton 6.4m, Celik 8.0m)
                    int maxBayCells = GetMaxBayCellsForSchool();
                    int segStart = gx;
                    while (segStart < runEnd)
                    {
                        int remain = runEnd - segStart;
                        int step = remain >= maxBayCells ? maxBayCells : remain;
                        int segEnd = segStart + step;

                        EmitOrthogonalWallBay(
                            story, isVertical: false,
                            ax: segStart, az: vz, bx: segEnd, bz: vz,
                            segCount: step, kind: kind, outSign: outSign,
                            isStartSubdiv: segStart > gx,
                            isEndSubdiv: segEnd < runEnd,
                            ref nextBayId, isRealTerrain, in terrainSampler);

                        segStart = segEnd;
                    }

                    gx = runEnd;
                }
            }

            // E) Dikey kenarlari <= 3.20m (2 hucre) yapisal WallBay'lere birlestir
            for (int vx = 0; vx < VertexDim; vx++)
            {
                int gz = 0;
                while (gz < GridDim)
                {
                    int localE = VertEdgeLocalIdx(vx, gz);
                    ModularEdgeKind kind = _scratchEdgeKind[localE];
                    if (kind == ModularEdgeKind.None)
                    {
                        gz++;
                        continue;
                    }

                    bool wOcc0 = vx > 0 && IsCellOccupiedLocalIndex(story, vx - 1, gz);
                    sbyte outSign = kind == ModularEdgeKind.Exterior ? (wOcc0 ? (sbyte)+1 : (sbyte)-1) : (sbyte)0;
                    WallOpeningKind runOpening = _edgeOpenings[edgeBase + localE];

                    int runEnd = gz + 1;
                    while (runEnd < GridDim)
                    {
                        int nextLocalE = VertEdgeLocalIdx(vx, runEnd);
                        ModularEdgeKind nextKind = _scratchEdgeKind[nextLocalE];
                        if (nextKind != kind) break;

                        int vMid = runEnd * VertexDim + vx;
                        if (_scratchVertHasHoriz[vMid] != 0 || _scratchVertIsChamferEnd[vMid] != 0)
                            break;

                        if (kind == ModularEdgeKind.Exterior)
                        {
                            bool wOccN = vx > 0 && IsCellOccupiedLocalIndex(story, vx - 1, runEnd);
                            sbyte nextSign = wOccN ? (sbyte)+1 : (sbyte)-1;
                            if (nextSign != outSign) break;
                        }

                        if (_edgeOpenings[edgeBase + nextLocalE] != runOpening)
                            break;

                        runEnd++;
                    }

                    int maxBayCells = GetMaxBayCellsForSchool();
                    int segStart = gz;
                    while (segStart < runEnd)
                    {
                        int remain = runEnd - segStart;
                        int step = remain >= maxBayCells ? maxBayCells : remain;
                        int segEnd = segStart + step;

                        EmitOrthogonalWallBay(
                            story, isVertical: true,
                            ax: vx, az: segStart, bx: vx, bz: segEnd,
                            segCount: step, kind: kind, outSign: outSign,
                            isStartSubdiv: segStart > gz,
                            isEndSubdiv: segEnd < runEnd,
                            ref nextBayId, isRealTerrain, in terrainSampler);

                        segStart = segEnd;
                    }

                    gz = runEnd;
                }
            }

            // F) 45 derece dis kose pah bolmelerini (ChamferExterior45, 2.2627m) yay
            for (int gz = 0; gz < GridDim; gz++)
            {
                for (int gx = 0; gx < GridDim; gx++)
                {
                    int cIdx = CellIdx(story, gx, gz);
                    CornerChamferMask ch = _cellChamfers[cIdx];
                    if (ch == CornerChamferMask.None) continue;

                    GetChamferVertexPair(gx, gz, ch, out int ax, out int az, out int bx, out int bz);
                    Vector2 localA = GridVertexToLocalXZ(ax, az);
                    Vector2 localB = GridVertexToLocalXZ(bx, bz);
                    float spanM = Vector2.Distance(localA, localB);
                    bool locked = (_cells[cIdx] & GridCellFlags.BuiltLocked) != 0;
                    bool hasBalcony = HasBalconyOutsideChamfer(story, gx, gz, ch);
                    WallOpeningKind opening = _chamferOpenings[cIdx];
                    if (opening == WallOpeningKind.DoubleWindow) opening = WallOpeningKind.SingleWindow;
                    if (opening == WallOpeningKind.Door && story > 0 && !hasBalcony) opening = WallOpeningKind.Solid;

                    int postA = -1;
                    int postB = -1;
                    if (SchoolUsesPerimeterWallPosts())
                    {
                        postA = MergePostAtLocalXZ(localA, story, PostRoleFlags.ExteriorCorner, locked, isRealTerrain, in terrainSampler);
                        postB = MergePostAtLocalXZ(localB, story, PostRoleFlags.ExteriorCorner, locked, isRealTerrain, in terrainSampler);
                    }

                    int bayId = nextBayId++;
                    WallBays.Add(new ModularWallBay
                    {
                        BayId = bayId,
                        StoryIndex = (byte)story,
                        LocalA = localA,
                        LocalB = localB,
                        WorldA = LocalToWorldXZ(localA),
                        WorldB = LocalToWorldXZ(localB),
                        SpanM = spanM,
                        EdgeKind = ModularEdgeKind.ChamferExterior45,
                        Opening = opening,
                        HasBalconyOutside = hasBalcony,
                        IsBuiltLocked = locked,
                        IsGableEnd = false,
                        PostIndexA = postA,
                        PostIndexB = postB
                    });

                    if (_bayRefCount < MaxBayRefs)
                    {
                        _bayRefs[_bayRefCount++] = new BaySourceRef
                        {
                            Story = (byte)story,
                            IsVertical = 0,
                            IsChamfer = 1,
                            StartX = (short)gx,
                            StartZ = (short)gz,
                            SegCount = 1,
                            ChamferCellFlatIdx = cIdx,
                            OutwardSign = 0
                        };
                    }
                }
            }
        }

        private void EmitOrthogonalWallBay<TTerrain>(
            int story,
            bool isVertical,
            int ax,
            int az,
            int bx,
            int bz,
            int segCount,
            ModularEdgeKind kind,
            sbyte outSign,
            bool isStartSubdiv,
            bool isEndSubdiv,
            ref int nextBayId,
            bool isRealTerrain,
            in TTerrain terrainSampler) where TTerrain : struct, ITerrainProbeSource
        {
            Vector2 localA = GridVertexToLocalXZ(ax, az);
            Vector2 localB = GridVertexToLocalXZ(bx, bz);
            float spanM = segCount * HalfModuleM;

            bool locked = false;
            bool hasBalcony = false;
            WallOpeningKind opening = WallOpeningKind.Solid;

            for (int k = 0; k < segCount; k++)
            {
                int eIdx = isVertical
                    ? VertEdgeIdx(story, ax, az + k)
                    : HorizEdgeIdx(story, ax + k, az);
                if (_edgeBuiltLocked[eIdx] != 0) locked = true;

                WallOpeningKind eo = _edgeOpenings[eIdx];
                if (eo != WallOpeningKind.Solid && opening == WallOpeningKind.Solid)
                {
                    opening = eo;
                }

                // Hucre kilitli ise sinir kenari da kilitli sayilir (S-09)
                if (!locked)
                {
                    if (isVertical)
                    {
                        if (ax > 0 && (_cells[CellIdx(story, ax - 1, az + k)] & GridCellFlags.BuiltLocked) != 0) locked = true;
                        else if (ax < GridDim && (_cells[CellIdx(story, ax, az + k)] & GridCellFlags.BuiltLocked) != 0) locked = true;
                    }
                    else
                    {
                        if (az > 0 && (_cells[CellIdx(story, ax + k, az - 1)] & GridCellFlags.BuiltLocked) != 0) locked = true;
                        else if (az < GridDim && (_cells[CellIdx(story, ax + k, az)] & GridCellFlags.BuiltLocked) != 0) locked = true;
                    }
                }

                // S-06: Ust kat dis duvarinin hemen disinda alt kat odasi/sundurma varsa balkon mevcut!
                if (story > 0 && kind == ModularEdgeKind.Exterior && !hasBalcony)
                {
                    int outGx = isVertical ? (outSign > 0 ? ax : ax - 1) : (ax + k);
                    int outGz = isVertical ? (az + k) : (outSign > 0 ? az : az - 1);
                    if ((uint)outGx < GridDim && (uint)outGz < GridDim)
                    {
                        GridCellFlags belowOut = _cells[CellIdx(story - 1, outGx, outGz)];
                        if ((belowOut & (GridCellFlags.OccupiedRoom | GridCellFlags.SupportedPorch)) != 0)
                        {
                            hasBalcony = true;
                        }
                    }
                }
            }

            // Aciklik guvenlik kurallari (S-06, S-07)
            if (kind == ModularEdgeKind.InteriorPartition || kind == ModularEdgeKind.OpenPortal)
            {
                if (opening == WallOpeningKind.SingleWindow || opening == WallOpeningKind.DoubleWindow)
                    opening = WallOpeningKind.Solid;
                if (opening == WallOpeningKind.WideArchPortal)
                    kind = ModularEdgeKind.OpenPortal;
            }
            else if (kind == ModularEdgeKind.Exterior)
            {
                if (opening == WallOpeningKind.WideArchPortal) opening = WallOpeningKind.Solid;
                if (opening == WallOpeningKind.DoubleWindow && spanM < FullBayM - 0.01f)
                    opening = WallOpeningKind.SingleWindow;
                if (opening == WallOpeningKind.Door && story > 0 && !hasBalcony)
                    opening = WallOpeningKind.Solid;
            }
            else if (kind == ModularEdgeKind.OpenFreestandingWall)
            {
                opening = WallOpeningKind.Solid;
            }

            int postA = -1;
            int postB = -1;
            if (SchoolUsesPerimeterWallPosts())
            {
                PostRoleFlags roleA = DetermineVertexPostRole(ax, az, kind, isStartSubdiv);
                PostRoleFlags roleB = DetermineVertexPostRole(bx, bz, kind, isEndSubdiv);
                postA = MergePostAtLocalXZ(localA, story, roleA, locked, isRealTerrain, in terrainSampler);
                postB = MergePostAtLocalXZ(localB, story, roleB, locked, isRealTerrain, in terrainSampler);
            }

            int bayId = nextBayId++;
            WallBays.Add(new ModularWallBay
            {
                BayId = bayId,
                StoryIndex = (byte)story,
                LocalA = localA,
                LocalB = localB,
                WorldA = LocalToWorldXZ(localA),
                WorldB = LocalToWorldXZ(localB),
                SpanM = spanM,
                EdgeKind = kind,
                Opening = opening,
                HasBalconyOutside = hasBalcony,
                IsBuiltLocked = locked,
                IsGableEnd = false,
                PostIndexA = postA,
                PostIndexB = postB
            });

            if (_bayRefCount < MaxBayRefs)
            {
                _bayRefs[_bayRefCount++] = new BaySourceRef
                {
                    Story = (byte)story,
                    IsVertical = isVertical ? (byte)1 : (byte)0,
                    IsChamfer = 0,
                    StartX = (short)ax,
                    StartZ = (short)az,
                    SegCount = (byte)segCount,
                    ChamferCellFlatIdx = -1,
                    OutwardSign = outSign
                };
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private void MarkVertexIncident(int vx, int vz, bool isVertEdge, ModularEdgeKind kind)
        {
            int idx = vz * VertexDim + vx;
            _scratchVertDegree[idx]++;
            if (isVertEdge) _scratchVertHasVert[idx] = 1;
            else _scratchVertHasHoriz[idx] = 1;
            if (kind == ModularEdgeKind.InteriorPartition || kind == ModularEdgeKind.OpenPortal)
            {
                _scratchVertHasInt[idx] = 1;
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private PostRoleFlags DetermineVertexPostRole(int vx, int vz, ModularEdgeKind bayKind, bool isSubdivision)
        {
            int idx = vz * VertexDim + vx;
            PostRoleFlags roles = PostRoleFlags.None;
            if (isSubdivision) roles |= PostRoleFlags.BaySubdivision;
            if (_scratchVertHasInt[idx] != 0 || bayKind == ModularEdgeKind.InteriorPartition || bayKind == ModularEdgeKind.OpenPortal)
            {
                roles |= PostRoleFlags.InteriorIntersection;
            }
            if ((_scratchVertHasHoriz[idx] != 0 && _scratchVertHasVert[idx] != 0) ||
                _scratchVertIsChamferEnd[idx] != 0 ||
                bayKind == ModularEdgeKind.Exterior)
            {
                if (!isSubdivision && bayKind != ModularEdgeKind.InteriorPartition && bayKind != ModularEdgeKind.OpenPortal)
                {
                    roles |= PostRoleFlags.ExteriorCorner;
                }
            }
            if (roles == PostRoleFlags.None) roles = PostRoleFlags.BaySubdivision;
            return roles;
        }

        private int MergePostAtLocalXZ<TTerrain>(
            Vector2 localXZ,
            int story,
            PostRoleFlags roles,
            bool isBuiltLocked,
            bool isRealTerrain,
            in TTerrain terrainSampler) where TTerrain : struct, ITerrainProbeSource
        {
            const float mergeDistSq = PostMergeToleranceM * PostMergeToleranceM;
            for (int i = 0; i < Posts.Count; i++)
            {
                ModularPostSpec p = Posts[i];
                float dx = p.LocalXZ.X - localXZ.X;
                float dz = p.LocalXZ.Y - localXZ.Y;
                if (dx * dx + dz * dz <= mergeDistSq)
                {
                    if ((byte)story < p.MinStory) p.MinStory = (byte)story;
                    if ((byte)story > p.MaxStory) p.MaxStory = (byte)story;
                    p.Roles |= roles;
                    if (isBuiltLocked) p.IsBuiltLocked = true;
                    if (p.MinStory == 0 || (p.Roles & PostRoleFlags.PorchColumn) != 0) p.IsGrounded = true;
                    Posts[i] = p;
                    return i;
                }
            }

            Vector2 worldXZ = LocalToWorldXZ(localXZ);
            TerrainProbeResult probe = isRealTerrain
                ? terrainSampler.Sample(worldXZ)
                : SampleFromCacheOrBase(worldXZ);

            bool grounded = story == 0 || (roles & PostRoleFlags.PorchColumn) != 0;
            byte minS = grounded ? (byte)0 : (byte)story;
            float embed = CanonicalCarpentrySpec.DefaultPostEmbedDepthM;
            float baseY = grounded ? (probe.GroundY - embed) : (BaseGroundY + minS * StoryHeightM);
            float topY = BaseGroundY + (story + 1) * StoryHeightM;

            int postId = Posts.Count;
            Posts.Add(new ModularPostSpec
            {
                PostId = postId,
                LocalXZ = localXZ,
                WorldXZ = worldXZ,
                GroundY = probe.GroundY,
                BaseY = baseY,
                TopY = topY,
                MinStory = minS,
                MaxStory = (byte)story,
                PlannedEmbedDepthM = grounded ? embed : 0f,
                IsGrounded = grounded,
                IsBuiltLocked = isBuiltLocked,
                Roles = roles
            });
            return postId;
        }

        private void EmitPorchSupportColumns<TTerrain>(bool isRealTerrain, in TTerrain terrainSampler)
            where TTerrain : struct, ITerrainProbeSource
        {
            // Story 0 uzerinde SupportedPorch isaretli hucrelerin dis koselerine ve <= 3.20m akslarina PorchColumn ekle
            for (int gz = 0; gz < GridDim; gz++)
            {
                for (int gx = 0; gx < GridDim; gx++)
                {
                    if ((_cells[CellIdx(0, gx, gz)] & GridCellFlags.SupportedPorch) == 0)
                        continue;

                    // Bu porch hucresinin kacinci kata kadar tasiyici oldugunu bul
                    int maxPorchStory = 1;
                    for (int s = 1; s < StoryCount; s++)
                    {
                        if ((_cells[CellIdx(s, gx, gz)] & (GridCellFlags.OccupiedRoom | GridCellFlags.SupportedPorch)) != 0)
                        {
                            maxPorchStory = s;
                        }
                    }

                    // 4 kosesinden yalnizca dis cevre koselerine veya 2-hucre (3.20m) sinir akslarina kolon koy
                    for (int dz = 0; dz <= 1; dz++)
                    {
                        for (int dx = 0; dx <= 1; dx++)
                        {
                            int vx = gx + dx;
                            int vz = gz + dz;
                            if (!IsOuterPorchColumnVertex(vx, vz)) continue;

                            Vector2 localXZ = GridVertexToLocalXZ(vx, vz);
                            MergePostAtLocalXZ(localXZ, 0, PostRoleFlags.PorchColumn, false, isRealTerrain, in terrainSampler);
                            MergePostAtLocalXZ(localXZ, maxPorchStory, PostRoleFlags.PorchColumn, false, isRealTerrain, in terrainSampler);
                        }
                    }
                }
            }
        }

        private bool IsOuterPorchColumnVertex(int vx, int vz)
        {
            // Bu koseye degen 4 hucrenin kaci dolu/porch?
            int porchCount = 0;
            int occCount = 0;
            for (int dz = -1; dz <= 0; dz++)
            {
                for (int dx = -1; dx <= 0; dx++)
                {
                    int gx = vx + dx;
                    int gz = vz + dz;
                    if ((uint)gx >= GridDim || (uint)gz >= GridDim) continue;
                    GridCellFlags f = _cells[CellIdx(0, gx, gz)];
                    if ((f & GridCellFlags.OccupiedRoom) != 0) occCount++;
                    else if ((f & GridCellFlags.SupportedPorch) != 0) porchCount++;
                }
            }
            if (porchCount == 0 || occCount > 0) return false;
            // Dis kose (1 porch hucresi) veya uzun kenar 3.20m bolumu (2 porch hucresi ve cift koordinat)
            if (porchCount == 1 || porchCount == 3) return true;
            return ((vx + _gridOriginX) & 1) == 0 && ((vz + _gridOriginZ) & 1) == 0;
        }

        private void EmitInteriorGridSupportPosts<TTerrain>(bool isRealTerrain, in TTerrain terrainSampler)
            where TTerrain : struct, ITerrainProbeSource
        {
            for (int s = 0; s < StoryCount; s++)
            {
                // Her ic dugum icin X ve Z yonunde kesintisiz acik oda genisligini olc (> 4.20m ise ic destek dikmesi)
                int minGx = GridDim, minGz = GridDim;
                for (int gz = 0; gz < GridDim; gz++)
                {
                    for (int gx = 0; gx < GridDim; gx++)
                    {
                        if (IsCellOccupiedLocalIndex(s, gx, gz))
                        {
                            if (gx < minGx) minGx = gx;
                            if (gz < minGz) minGz = gz;
                        }
                    }
                }
                if (minGx >= GridDim) continue;

                int gridStep = GetInteriorGridStepForSchool();
                float triggerSpanM = GetInteriorColumnTriggerSpanForSchool();
                for (int vz = 1; vz < GridDim; vz++)
                {
                    for (int vx = 1; vx < GridDim; vx++)
                    {
                        // Ekol kafes adimi (Ahsap 3.2m, Kagir 4.8m, Betonarme 6.4m, Celik 8.0m)
                        if (((vx - minGx) % gridStep) != 0 || ((vz - minGz) % gridStep) != 0) continue;

                        // Etrafindaki 4 hucre de dolu olmali (tamamen oda ici)
                        if (!IsCellOccupiedLocalIndex(s, vx - 1, vz - 1) ||
                            !IsCellOccupiedLocalIndex(s, vx, vz - 1) ||
                            !IsCellOccupiedLocalIndex(s, vx - 1, vz) ||
                            !IsCellOccupiedLocalIndex(s, vx, vz))
                        {
                            continue;
                        }

                        // Bu noktada zaten bir ic duvar kavsagi varsa ayrica ic destek ekleme
                        if (HasInteriorPartitionTouchingVertex(s, vx, vz)) continue;

                        // Tek katli yapilarda (StoryCount <= 1) ust kat yasanabilir doseme yuku yoktur;
                        // cati makasi (King-Post Truss + TieBeam) 6.60m'ye kadar orta direksiz temiz aciklik gecer!
                        float openSpanX = MeasureOpenInteriorSpanX(s, vx, vz);
                        float openSpanZ = MeasureOpenInteriorSpanZ(s, vx, vz);
                        if (openSpanX > triggerSpanM && openSpanZ > triggerSpanM)
                        {
                            Vector2 localXZ = GridVertexToLocalXZ(vx, vz);
                            MergePostAtLocalXZ(localXZ, s, PostRoleFlags.InteriorGridSupport, false, isRealTerrain, in terrainSampler);
                        }
                    }
                }
            }
        }

        private bool HasInteriorPartitionTouchingVertex(int story, int vx, int vz)
        {
            if (vx > 0 && _edgeExplicit[HorizEdgeIdx(story, vx - 1, vz)] == PartitionInterior) return true;
            if (vx < GridDim && _edgeExplicit[HorizEdgeIdx(story, vx, vz)] == PartitionInterior) return true;
            if (vz > 0 && _edgeExplicit[VertEdgeIdx(story, vx, vz - 1)] == PartitionInterior) return true;
            if (vz < GridDim && _edgeExplicit[VertEdgeIdx(story, vx, vz)] == PartitionInterior) return true;
            return false;
        }

        private float MeasureOpenInteriorSpanX(int story, int vx, int vz)
        {
            int left = 0;
            for (int x = vx - 1; x >= 0; x--)
            {
                if (!IsCellOccupiedLocalIndex(story, x, vz) && !IsCellOccupiedLocalIndex(story, x, vz - 1)) break;
                left++;
                if (x > 0 && (_edgeExplicit[VertEdgeIdx(story, x, vz)] == PartitionInterior ||
                              _edgeExplicit[VertEdgeIdx(story, x, vz - 1)] == PartitionInterior))
                    break;
            }
            int right = 0;
            for (int x = vx; x < GridDim; x++)
            {
                if (!IsCellOccupiedLocalIndex(story, x, vz) && !IsCellOccupiedLocalIndex(story, x, vz - 1)) break;
                right++;
                if (x + 1 < GridDim && (_edgeExplicit[VertEdgeIdx(story, x + 1, vz)] == PartitionInterior ||
                                        _edgeExplicit[VertEdgeIdx(story, x + 1, vz - 1)] == PartitionInterior))
                    break;
            }
            return (left + right) * HalfModuleM;
        }

        private float MeasureOpenInteriorSpanZ(int story, int vx, int vz)
        {
            int down = 0;
            for (int z = vz - 1; z >= 0; z--)
            {
                if (!IsCellOccupiedLocalIndex(story, vx, z) && !IsCellOccupiedLocalIndex(story, vx - 1, z)) break;
                down++;
                if (z > 0 && (_edgeExplicit[HorizEdgeIdx(story, vx, z)] == PartitionInterior ||
                              _edgeExplicit[HorizEdgeIdx(story, vx - 1, z)] == PartitionInterior))
                    break;
            }
            int up = 0;
            for (int z = vz; z < GridDim; z++)
            {
                if (!IsCellOccupiedLocalIndex(story, vx, z) && !IsCellOccupiedLocalIndex(story, vx - 1, z)) break;
                up++;
                if (z + 1 < GridDim && (_edgeExplicit[HorizEdgeIdx(story, vx, z + 1)] == PartitionInterior ||
                                        _edgeExplicit[HorizEdgeIdx(story, vx - 1, z + 1)] == PartitionInterior))
                    break;
            }
            return (down + up) * HalfModuleM;
        }

        private void EmitOpeningJambPosts<TTerrain>(bool isRealTerrain, in TTerrain terrainSampler)
            where TTerrain : struct, ITerrainProbeSource
        {
            if (School != BuildingSchoolPlanKind.LogPostAndFill)
                return;

            const float jambHalfSpanSingleM = 0.62f;
            const float jambHalfSpanDoorM = 0.74f;
            const float jambHalfSpanDoubleM = 1.00f;

            for (int i = 0; i < WallBays.Count; i++)
            {
                ModularWallBay bay = WallBays[i];
                if (bay.Opening == WallOpeningKind.Solid || bay.Opening == WallOpeningKind.WideArchPortal)
                    continue;
                if (bay.SpanM < 2.20f)
                    continue; // 1.60m bolmede mevcut aks direkleri zaten kapi/pencere sovesidir

                float halfW = bay.Opening switch
                {
                    WallOpeningKind.DoubleWindow => jambHalfSpanDoubleM,
                    WallOpeningKind.Door => jambHalfSpanDoorM,
                    _ => jambHalfSpanSingleM
                };
                if (bay.SpanM * 0.5f - halfW <= PostMergeToleranceM + 0.05f)
                    continue;

                Vector2 dir = (bay.LocalB - bay.LocalA) / bay.SpanM;
                Vector2 mid = (bay.LocalA + bay.LocalB) * 0.5f;
                Vector2 jambL = mid - dir * halfW;
                Vector2 jambR = mid + dir * halfW;

                MergePostAtLocalXZ(jambL, bay.StoryIndex, PostRoleFlags.OpeningJamb, bay.IsBuiltLocked, isRealTerrain, in terrainSampler);
                MergePostAtLocalXZ(jambR, bay.StoryIndex, PostRoleFlags.OpeningJamb, bay.IsBuiltLocked, isRealTerrain, in terrainSampler);
            }
        }

        private void FinalizePostsGeometry<TTerrain>(bool isRealTerrain, in TTerrain terrainSampler)
            where TTerrain : struct, ITerrainProbeSource
        {
            float embed = CanonicalCarpentrySpec.DefaultPostEmbedDepthM;
            for (int i = 0; i < Posts.Count; i++)
            {
                ModularPostSpec p = Posts[i];
                p.PostId = i;
                p.WorldXZ = LocalToWorldXZ(p.LocalXZ);
                TerrainProbeResult probe = isRealTerrain
                    ? terrainSampler.Sample(p.WorldXZ)
                    : SampleFromCacheOrBase(p.WorldXZ);
                p.GroundY = probe.GroundY;

                bool grounded = p.MinStory == 0 || (p.Roles & PostRoleFlags.PorchColumn) != 0;
                p.IsGrounded = grounded;
                if (grounded)
                {
                    p.MinStory = 0;
                    p.PlannedEmbedDepthM = embed;
                    // S-04: Alçaktaki yamaç köşe direkleri kendi zemin kotunun >= 0.65m altına kadar uzar!
                    float anchorY = MathF.Min(BaseGroundY, p.GroundY);
                    p.BaseY = anchorY - p.PlannedEmbedDepthM;
                }
                else
                {
                    p.PlannedEmbedDepthM = 0f;
                    p.BaseY = BaseGroundY + p.MinStory * StoryHeightM;
                }

                p.TopY = BaseGroundY + (p.MaxStory + 1) * StoryHeightM;
                Posts[i] = p;
            }
        }

        // ==================== MERDIVEN KUYUSU DOGRULAMA & YENIDEN KONUMLANDIRMA (S-08) ====================

        /// <summary>
        /// 2+ katli yapilarda merdiveni eksik olan her bagimsiz ust-kat oda bileseni (cid) icin
        /// once 1x2 donuslu 13-basamakli merdiven (Staircase13Step), sigmazsa zorunlu yedek olarak
        /// 1x1 dik tirmanma merdiveni (VerticalLadderHatch) uretir.
        /// </summary>
        public int AutoEnsureStairwellsForAllStories()
        {
            return AutoEnsureStairwellsForAllStoriesInternal(rebuildIfAdded: true);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private bool CanPassBetweenAdjacentCells(int story, int gx1, int gz1, int gx2, int gz2)
        {
            int eIdx = gx1 == gx2
                ? HorizEdgeIdx(story, gx1, gz1 > gz2 ? gz1 : gz2)
                : VertEdgeIdx(story, gx1 > gx2 ? gx1 : gx2, gz1);
            if (_edgeExplicit[eIdx] != PartitionInterior)
                return true;
            return IsDoorOpeningEdge(eIdx);
        }

        private int LabelStoryComponentsZeroGc(int story)
        {
            Array.Clear(_scratchCompIds, 0, CellsPerStory);
            if ((uint)story >= MaxStories) return 0;

            byte compCount = 0;
            int off = story * CellsPerStory;

            for (int gz = 0; gz < GridDim; gz++)
            {
                for (int gx = 0; gx < GridDim; gx++)
                {
                    int idx = gz * GridDim + gx;
                    if (_scratchCompIds[idx] != 0 || (_cells[off + idx] & GridCellFlags.OccupiedRoom) == 0)
                        continue;
                    if (compCount >= MaxStairwellSlots)
                        return compCount;

                    compCount++;
                    int qHead = 0, qTail = 0;
                    _scratchCompIds[idx] = compCount;
                    _scratchBfsQueue[qTail++] = (short)idx;

                    while (qHead < qTail)
                    {
                        int cur = _scratchBfsQueue[qHead++];
                        int cx = cur % GridDim;
                        int cz = cur / GridDim;

                        for (int d = 0; d < 4; d++)
                        {
                            int nx = cx + (d == 1 ? 1 : d == 3 ? -1 : 0);
                            int nz = cz + (d == 0 ? 1 : d == 2 ? -1 : 0);
                            if ((uint)nx >= GridDim || (uint)nz >= GridDim) continue;
                            int nIdx = nz * GridDim + nx;
                            if (_scratchCompIds[nIdx] != 0 || (_cells[off + nIdx] & GridCellFlags.OccupiedRoom) == 0)
                                continue;
                            if (!CanPassBetweenAdjacentCells(story, cx, cz, nx, nz))
                                continue;

                            _scratchCompIds[nIdx] = compCount;
                            _scratchBfsQueue[qTail++] = (short)nIdx;
                        }
                    }
                }
            }

            return compCount;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private byte GetSlotComponentIdFromScratch(in ModularStairwellSpec st)
        {
            if (TryCellToGridIndex(st.OriginCell, out int gx, out int gz))
            {
                return _scratchCompIds[gz * GridDim + gx];
            }
            return 0;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private bool IsValidStairwellSpec(int fromStory, in ModularStairwellSpec st)
        {
            return st.StairKind == ModularStairKind.VerticalLadderHatch
                ? IsValidVerticalLadderPlacement(fromStory, st.OriginCell)
                : IsValidStairwellPlacement(fromStory, st.OriginCell, st.Direction4);
        }

        private int AutoEnsureStairwellsForAllStoriesInternal(bool rebuildIfAdded)
        {
            if (StoryCount <= 1) return 0;

            int added = 0;
            for (int s = 0; s < StoryCount - 1; s++)
            {
                int compCount = LabelStoryComponentsZeroGc(s + 1);
                for (byte cid = 1; cid <= compCount; cid++)
                {
                    int replaceSlotIdx = -1;
                    bool alreadyValid = false;
                    for (int i = 0; i < _stairwellCount; i++)
                    {
                        if (_stairwellSlots[i].FromStory != (byte)s) continue;
                        byte slotCid = GetSlotComponentIdFromScratch(in _stairwellSlots[i]);
                        if (slotCid == cid)
                        {
                            if (IsValidStairwellSpec(s, in _stairwellSlots[i]))
                            {
                                _stairwellSlots[i].ComponentIndex = cid;
                                _stairwellSlots[i].IsValid = true;
                                alreadyValid = true;
                                break;
                            }
                            replaceSlotIdx = i;
                        }
                        else if (slotCid == 0 && replaceSlotIdx < 0 && _stairwellSlots[i].ComponentIndex == cid)
                        {
                            replaceSlotIdx = i;
                        }
                    }

                    if (alreadyValid) continue;

                    if (replaceSlotIdx < 0)
                    {
                        for (int i = 0; i < _stairwellCount; i++)
                        {
                            if (_stairwellSlots[i].FromStory == (byte)s &&
                                GetSlotComponentIdFromScratch(in _stairwellSlots[i]) == 0)
                            {
                                replaceSlotIdx = i;
                                break;
                            }
                        }
                    }

                    ModularStairwellSpec spec;
                    if (TryFindBestSwitchbackStairwellForComponent(s, cid, out CellCoord bestC0, out byte bestDir))
                    {
                        spec = new ModularStairwellSpec
                        {
                            OriginCell = bestC0,
                            FromStory = (byte)s,
                            Direction4 = bestDir,
                            StairKind = ModularStairKind.Staircase13Step,
                            ComponentIndex = cid,
                            IsValid = true
                        };
                    }
                    else if (TryFindBestVerticalLadderCellForComponent(s, cid, out CellCoord ladderCell, out byte wallDir))
                    {
                        spec = new ModularStairwellSpec
                        {
                            OriginCell = ladderCell,
                            FromStory = (byte)s,
                            Direction4 = wallDir,
                            StairKind = ModularStairKind.VerticalLadderHatch,
                            ComponentIndex = cid,
                            IsValid = true
                        };
                    }
                    else
                    {
                        continue;
                    }

                    if (replaceSlotIdx >= 0)
                    {
                        _stairwellSlots[replaceSlotIdx] = spec;
                    }
                    else if (_stairwellCount < MaxStairwellSlots)
                    {
                        _stairwellSlots[_stairwellCount++] = spec;
                    }
                    else
                    {
                        continue;
                    }

                    added++;
                }
            }

            if (rebuildIfAdded && added > 0)
            {
                RebuildTopologyAndPostsFromCache();
            }
            return added;
        }

        private void ValidateAndRelocateStairwells()
        {
            if (StoryCount < 2)
            {
                Stairwells.Clear();
                _stairwellCount = 0;
                Array.Clear(_stairwellSlots, 0, MaxStairwellSlots);
                return;
            }

            int prevCount = _stairwellCount < MaxStairwellSlots ? _stairwellCount : MaxStairwellSlots;
            Span<ModularStairwellSpec> prevSlots = stackalloc ModularStairwellSpec[MaxStairwellSlots];
            Span<byte> handled = stackalloc byte[MaxStairwellSlots];
            for (int i = 0; i < prevCount; i++)
            {
                prevSlots[i] = _stairwellSlots[i];
                handled[i] = 0;
            }

            Stairwells.Clear();
            _stairwellCount = 0;

            Span<byte> compHasStair = stackalloc byte[MaxStairwellSlots + 1];

            for (int s = 0; s < StoryCount - 1 && s < MaxStories - 1; s++)
            {
                int compCount = LabelStoryComponentsZeroGc(s + 1);
                compHasStair.Clear();

                // 1) Gecerli tum mevcut merdiven ve dik merdivenleri koru
                for (int i = 0; i < prevCount; i++)
                {
                    if (handled[i] != 0 || prevSlots[i].FromStory != (byte)s) continue;
                    ModularStairwellSpec st = prevSlots[i];
                    if (!IsValidStairwellSpec(s, in st)) continue;

                    byte cid = GetSlotComponentIdFromScratch(in st);
                    if (cid == 0 || cid > MaxStairwellSlots || compHasStair[cid] != 0) continue;

                    if (_stairwellCount < MaxStairwellSlots)
                    {
                        st.ComponentIndex = cid;
                        st.IsValid = true;
                        _stairwellSlots[_stairwellCount++] = st;
                        Stairwells.Add(st);
                        compHasStair[cid] = 1;
                    }
                    handled[i] = 1;
                }

                // 2) S-08: Gecersiz kalan yuvalari kendi bileseni icinde en yakin yuvaya kaydir (gerekirse VerticalLadderHatch yedegine dus)
                for (int i = 0; i < prevCount; i++)
                {
                    if (handled[i] != 0 || prevSlots[i].FromStory != (byte)s) continue;
                    handled[i] = 1;

                    ModularStairwellSpec st = prevSlots[i];
                    byte cid = GetSlotComponentIdFromScratch(in st);
                    if (cid == 0 || cid > compCount || compHasStair[cid] != 0)
                    {
                        if (st.ComponentIndex >= 1 && st.ComponentIndex <= compCount && compHasStair[st.ComponentIndex] == 0)
                        {
                            cid = st.ComponentIndex;
                        }
                        else
                        {
                            cid = 0;
                            for (byte c = 1; c <= compCount; c++)
                            {
                                if (compHasStair[c] == 0)
                                {
                                    cid = c;
                                    break;
                                }
                            }
                        }
                    }

                    if (cid == 0) continue;

                    if (st.StairKind == ModularStairKind.Staircase13Step &&
                        TryFindNearestValidStairwellForComponent(s, cid, st.OriginCell, out CellCoord bestCell, out byte bestDir))
                    {
                        st.OriginCell = bestCell;
                        st.Direction4 = bestDir;
                        st.ComponentIndex = cid;
                        st.IsValid = true;
                        if (_stairwellCount < MaxStairwellSlots)
                        {
                            _stairwellSlots[_stairwellCount++] = st;
                            Stairwells.Add(st);
                            compHasStair[cid] = 1;
                        }
                    }
                    else if (TryFindBestVerticalLadderCellForComponent(s, cid, out CellCoord ladderCell, out byte wallDir))
                    {
                        st.OriginCell = ladderCell;
                        st.Direction4 = wallDir;
                        st.StairKind = ModularStairKind.VerticalLadderHatch;
                        st.ComponentIndex = cid;
                        st.IsValid = true;
                        if (_stairwellCount < MaxStairwellSlots)
                        {
                            _stairwellSlots[_stairwellCount++] = st;
                            Stairwells.Add(st);
                            compHasStair[cid] = 1;
                        }
                    }
                }
            }

            for (int i = _stairwellCount; i < MaxStairwellSlots; i++)
            {
                _stairwellSlots[i] = default;
            }
        }

        private bool IsValidStairwellPlacement(int fromStory, CellCoord cell, byte direction4)
        {
            if (fromStory < 0 || fromStory + 1 >= StoryCount) return false;
            CellCoord second = StepCellDir4(cell, direction4);

            if (!TryCellToGridIndex(cell, out int gx1, out int gz1) ||
                !TryCellToGridIndex(second, out int gx2, out int gz2))
            {
                return false;
            }

            // Ust kat merdiveninin baslangic hucresi (c0), alt katin merdiven kuyusu bosluguna (c0 veya 1x2'de c1) basmamalidir
            if (fromStory > 0)
            {
                for (int i = 0; i < _stairwellCount; i++)
                {
                    ModularStairwellSpec prev = _stairwellSlots[i];
                    if (prev.FromStory != (byte)(fromStory - 1)) continue;
                    CellCoord prevC0 = prev.OriginCell;
                    if (cell == prevC0)
                        return false;
                    if (prev.StairKind == ModularStairKind.Staircase13Step &&
                        cell == StepCellDir4(prevC0, prev.Direction4))
                        return false;
                }
            }

            // Her iki hucre hem alt katta hem ust katta dolu olmali ve pahli olmamali
            for (int s = fromStory; s <= fromStory + 1; s++)
            {
                int i1 = CellIdx(s, gx1, gz1);
                int i2 = CellIdx(s, gx2, gz2);
                if ((_cells[i1] & GridCellFlags.OccupiedRoom) == 0 || (_cells[i2] & GridCellFlags.OccupiedRoom) == 0)
                    return false;
                if (_cellChamfers[i1] != CornerChamferMask.None || _cellChamfers[i2] != CornerChamferMask.None)
                    return false;
                if (HasPartitionBetweenAdjacentCells(s, gx1, gz1, gx2, gz2))
                    return false;
            }

            return true;
        }

        private bool IsValidVerticalLadderPlacement(int fromStory, CellCoord cell)
        {
            if (fromStory < 0 || fromStory + 1 >= StoryCount) return false;
            if (!TryCellToGridIndex(cell, out int gx, out int gz)) return false;

            if (fromStory > 0)
            {
                for (int i = 0; i < _stairwellCount; i++)
                {
                    ModularStairwellSpec prev = _stairwellSlots[i];
                    if (prev.FromStory != (byte)(fromStory - 1)) continue;
                    if (prev.StairKind == ModularStairKind.Staircase13Step)
                    {
                        CellCoord prevC0 = prev.OriginCell;
                        CellCoord prevC1 = StepCellDir4(prevC0, prev.Direction4);
                        if (cell == prevC0 || cell == prevC1)
                            return false;
                    }
                }
            }

            for (int s = fromStory; s <= fromStory + 1; s++)
            {
                int idx = CellIdx(s, gx, gz);
                if ((_cells[idx] & GridCellFlags.OccupiedRoom) == 0)
                    return false;
                if (_cellChamfers[idx] != CornerChamferMask.None)
                    return false;
            }

            return true;
        }

        private bool TryFindBestSwitchbackStairwellForComponent(int fromStory, byte compId, out CellCoord bestCell, out byte bestDir)
        {
            bestCell = default;
            bestDir = 0;
            int bestScore = int.MaxValue;
            bool found = false;

            for (int gz = 0; gz < GridDim; gz++)
            {
                for (int gx = 0; gx < GridDim; gx++)
                {
                    if (_scratchCompIds[gz * GridDim + gx] != compId) continue;
                    if (!IsCellOccupiedLocalIndex(fromStory, gx, gz)) continue;

                    CellCoord cand = new CellCoord(gx + _gridOriginX, gz + _gridOriginZ);
                    bool doorAtOrigin = HasDoorwayAdjacentToCell(fromStory, gx, gz);

                    for (byte d = 0; d < 4; d++)
                    {
                        if (!IsValidStairwellPlacement(fromStory, cand, d)) continue;

                        CellCoord candC1 = StepCellDir4(cand, d);
                        int gx2 = candC1.X - _gridOriginX;
                        int gz2 = candC1.Z - _gridOriginZ;
                        int score = 0;

                        if (fromStory > 0)
                        {
                            int bestPrevDist = int.MaxValue;
                            ModularStairwellSpec nearestPrev = default;
                            bool hasNearestPrev = false;

                            for (int i = 0; i < _stairwellCount; i++)
                            {
                                ModularStairwellSpec prev = _stairwellSlots[i];
                                if (prev.FromStory != (byte)(fromStory - 1)) continue;

                                CellCoord prevC0 = prev.OriginCell;
                                CellCoord prevC1 = prev.StairKind == ModularStairKind.Staircase13Step
                                    ? StepCellDir4(prevC0, prev.Direction4)
                                    : prevC0;

                                if (candC1 == prevC0 || candC1 == prevC1)
                                    score += 10000;

                                int dist = System.Math.Abs(cand.X - prevC1.X) + System.Math.Abs(cand.Z - prevC1.Z);
                                if (dist < bestPrevDist)
                                {
                                    bestPrevDist = dist;
                                    nearestPrev = prev;
                                    hasNearestPrev = true;
                                }
                            }

                            if (hasNearestPrev)
                            {
                                score += bestPrevDist == 1 ? 0 : (bestPrevDist == 2 ? 5 : bestPrevDist * 10);

                                if (d == ((nearestPrev.Direction4 + 2) & 3)) score += 0;
                                else if ((d & 1) != (nearestPrev.Direction4 & 1)) score += 4;
                                else score += 12;
                            }
                        }

                        if (doorAtOrigin) score += 500;
                        if ((uint)gx2 < GridDim && (uint)gz2 < GridDim && HasDoorwayAdjacentToCell(fromStory, gx2, gz2))
                            score += 250;

                        if (score < bestScore)
                        {
                            bestScore = score;
                            bestCell = cand;
                            bestDir = d;
                            found = true;
                        }
                    }
                }
            }

            return found;
        }

        private bool TryFindBestVerticalLadderCellForComponent(int fromStory, byte compId, out CellCoord bestCell, out byte bestWallDir)
        {
            bestCell = default;
            bestWallDir = 0;
            int bestScore = int.MaxValue;
            bool found = false;

            for (int gz = 0; gz < GridDim; gz++)
            {
                for (int gx = 0; gx < GridDim; gx++)
                {
                    if (_scratchCompIds[gz * GridDim + gx] != compId) continue;
                    CellCoord cand = new CellCoord(gx + _gridOriginX, gz + _gridOriginZ);
                    if (!IsValidVerticalLadderPlacement(fromStory, cand)) continue;

                    int cellBaseScore = 0;
                    if (fromStory > 0)
                    {
                        for (int i = 0; i < _stairwellCount; i++)
                        {
                            ModularStairwellSpec prev = _stairwellSlots[i];
                            if (prev.FromStory != (byte)(fromStory - 1)) continue;
                            CellCoord prevC0 = prev.OriginCell;
                            if (cand == prevC0 ||
                                (prev.StairKind == ModularStairKind.Staircase13Step && cand == StepCellDir4(prevC0, prev.Direction4)))
                            {
                                cellBaseScore += 10000;
                            }
                        }
                    }

                    if (HasDoorwayAdjacentToCell(fromStory, gx, gz) || HasDoorwayAdjacentToCell(fromStory + 1, gx, gz))
                    {
                        cellBaseScore += 40;
                    }

                    for (byte d = 0; d < 4; d++)
                    {
                        int dirScore = cellBaseScore
                            + ScoreLadderBackingWallEdge(fromStory, gx, gz, d)
                            + ScoreLadderBackingWallEdge(fromStory + 1, gx, gz, d);

                        if (dirScore < bestScore)
                        {
                            bestScore = dirScore;
                            bestCell = cand;
                            bestWallDir = d;
                            found = true;
                        }
                    }
                }
            }

            return found;
        }

        private int ScoreLadderBackingWallEdge(int story, int gx, int gz, byte dir4)
        {
            int nx = gx + (dir4 == 1 ? 1 : dir4 == 3 ? -1 : 0);
            int nz = gz + (dir4 == 0 ? 1 : dir4 == 2 ? -1 : 0);
            int eIdx = (dir4 & 1) == 0
                ? HorizEdgeIdx(story, gx, dir4 == 0 ? gz + 1 : gz)
                : VertEdgeIdx(story, dir4 == 1 ? gx + 1 : gx, gz);

            bool neighborOcc = (uint)nx < GridDim && (uint)nz < GridDim && IsCellOccupiedLocalIndex(story, nx, nz);
            if (!neighborOcc || _edgeExplicit[eIdx] == PartitionInterior)
            {
                WallOpeningKind k = _edgeOpenings[eIdx];
                if (k == WallOpeningKind.Door || k == WallOpeningKind.WideArchPortal) return 400;
                if (k == WallOpeningKind.SingleWindow || k == WallOpeningKind.DoubleWindow) return 60;
                return neighborOcc ? 10 : 0;
            }

            return 250;
        }

        private bool HasDoorwayAdjacentToCell(int story, int gx, int gz)
        {
            if (IsDoorOpeningEdge(HorizEdgeIdx(story, gx, gz))) return true;
            if (IsDoorOpeningEdge(HorizEdgeIdx(story, gx, gz + 1))) return true;
            if (IsDoorOpeningEdge(VertEdgeIdx(story, gx, gz))) return true;
            if (IsDoorOpeningEdge(VertEdgeIdx(story, gx + 1, gz))) return true;
            return false;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private bool IsDoorOpeningEdge(int edgeIdx)
        {
            WallOpeningKind k = _edgeOpenings[edgeIdx];
            return k == WallOpeningKind.Door || k == WallOpeningKind.WideArchPortal;
        }

        private bool TryFindNearestValidStairwellForComponent(int fromStory, byte compId, CellCoord oldOrigin, out CellCoord bestCell, out byte bestDir)
        {
            bestCell = default;
            bestDir = 0;
            int bestDistSq = int.MaxValue;
            bool found = false;

            for (int gz = 0; gz < GridDim; gz++)
            {
                for (int gx = 0; gx < GridDim; gx++)
                {
                    if (_scratchCompIds[gz * GridDim + gx] != compId) continue;
                    if (!IsCellOccupiedLocalIndex(fromStory, gx, gz)) continue;
                    CellCoord cand = new CellCoord(gx + _gridOriginX, gz + _gridOriginZ);
                    int dx = cand.X - oldOrigin.X;
                    int dz = cand.Z - oldOrigin.Z;
                    int distSq = dx * dx + dz * dz;
                    if (distSq >= bestDistSq) continue;

                    for (byte d = 0; d < 4; d++)
                    {
                        if (IsValidStairwellPlacement(fromStory, cand, d))
                        {
                            bestDistSq = distSq;
                            bestCell = cand;
                            bestDir = d;
                            found = true;
                            break;
                        }
                    }
                }
            }
            return found;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static CellCoord StepCellDir4(CellCoord c, byte dir4) => (dir4 & 3) switch
        {
            0 => new CellCoord(c.X, c.Z + 1), // +Z
            1 => new CellCoord(c.X + 1, c.Z), // +X
            2 => new CellCoord(c.X, c.Z - 1), // -Z
            _ => new CellCoord(c.X - 1, c.Z)  // -X
        };

        private bool HasPartitionBetweenAdjacentCells(int story, int gx1, int gz1, int gx2, int gz2)
        {
            if (gx1 == gx2)
            {
                int vz = gz1 > gz2 ? gz1 : gz2;
                return _edgeExplicit[HorizEdgeIdx(story, gx1, vz)] == PartitionInterior;
            }
            else
            {
                int vx = gx1 > gx2 ? gx1 : gx2;
                return _edgeExplicit[VertEdgeIdx(story, vx, gz1)] == PartitionInterior;
            }
        }

        // ==================== BOYUTLANDIRMA & ORANTILI OLCEKLEME (AK-10, T12) ====================

        private bool TryStretchSingleWall<TTerrain>(
            BaySourceRef bref,
            int deltaHalfModules,
            in TTerrain terrainSampler) where TTerrain : struct, ITerrainProbeSource
        {
            if (bref.OutwardSign == 0) return false;

            GetOccupiedCellBoundsAllStories(out int minX, out int maxX, out int minZ, out int maxZ);
            int curW = maxX - minX + 1;
            int curD = maxZ - minZ + 1;

            int lineCoord = bref.IsVertical != 0 ? (bref.StartX + _gridOriginX) : (bref.StartZ + _gridOriginZ);
            int dir = bref.OutwardSign; // +1 veya -1

            if (deltaHalfModules > 0)
            {
                // Disa buyutme: 32.0m (20 hucre) sinirina sessizce kelepcele
                int allowed = bref.IsVertical != 0 ? (MaxExtentCells - curW) : (MaxExtentCells - curD);
                int steps = deltaHalfModules <= allowed ? deltaHalfModules : allowed;
                if (steps <= 0) return false;

                int reqMinX = minX, reqMaxX = maxX, reqMinZ = minZ, reqMaxZ = maxZ;
                if (bref.IsVertical != 0)
                {
                    if (dir > 0) reqMaxX = System.Math.Max(reqMaxX, lineCoord + steps - 1);
                    else reqMinX = System.Math.Min(reqMinX, lineCoord - steps);
                }
                else
                {
                    if (dir > 0) reqMaxZ = System.Math.Max(reqMaxZ, lineCoord + steps - 1);
                    else reqMinZ = System.Math.Min(reqMinZ, lineCoord - steps);
                }

                if (!EnsureGridWindowCovers(reqMinX, reqMaxX, reqMinZ, reqMaxZ))
                    return false;

                int localLine = lineCoord - (bref.IsVertical != 0 ? _gridOriginX : _gridOriginZ);
                bool anyAdded = false;

                for (int s = 0; s < StoryCount; s++)
                {
                    if (bref.IsVertical != 0)
                    {
                        int srcGx = dir > 0 ? localLine - 1 : localLine;
                        if ((uint)srcGx >= GridDim) continue;
                        for (int gz = 0; gz < GridDim; gz++)
                        {
                            int srcIdx = CellIdx(s, srcGx, gz);
                            if ((_cells[srcIdx] & GridCellFlags.OccupiedRoom) == 0) continue;
                            // Yalnizca dis duvari bu hat uzerinde olan hucreleri uzat
                            int nextGx = srcGx + dir;
                            if ((uint)nextGx < GridDim && IsCellOccupiedLocalIndex(s, nextGx, gz)) continue;

                            byte roomId = _cellRoomIds[srcIdx];
                            for (int st = 1; st <= steps; st++)
                            {
                                int dstGx = srcGx + dir * st;
                                if ((uint)dstGx >= GridDim) break;
                                int dstIdx = CellIdx(s, dstGx, gz);
                                _cells[dstIdx] |= GridCellFlags.OccupiedRoom;
                                _cellRoomIds[dstIdx] = roomId;
                                _cellChamfers[dstIdx] = CornerChamferMask.None;
                                anyAdded = true;
                            }
                        }
                    }
                    else
                    {
                        int srcGz = dir > 0 ? localLine - 1 : localLine;
                        if ((uint)srcGz >= GridDim) continue;
                        for (int gx = 0; gx < GridDim; gx++)
                        {
                            int srcIdx = CellIdx(s, gx, srcGz);
                            if ((_cells[srcIdx] & GridCellFlags.OccupiedRoom) == 0) continue;
                            int nextGz = srcGz + dir;
                            if ((uint)nextGz < GridDim && IsCellOccupiedLocalIndex(s, gx, nextGz)) continue;

                            byte roomId = _cellRoomIds[srcIdx];
                            for (int st = 1; st <= steps; st++)
                            {
                                int dstGz = srcGz + dir * st;
                                if ((uint)dstGz >= GridDim) break;
                                int dstIdx = CellIdx(s, gx, dstGz);
                                _cells[dstIdx] |= GridCellFlags.OccupiedRoom;
                                _cellRoomIds[dstIdx] = roomId;
                                _cellChamfers[dstIdx] = CornerChamferMask.None;
                                anyAdded = true;
                            }
                        }
                    }
                    SanitizeInvalidChamfers(s);
                }

                if (!anyAdded) return false;
                if (StoryCount > 1)
                {
                    AutoEnsureStairwellsForAllStoriesInternal(rebuildIfAdded: false);
                }
                RebuildTopologyAndPostsSinglePass(in terrainSampler);
                PushUndoSnapshot();
                return true;
            }
            else
            {
                // Ice daraltma (minimum 2 hucre = 3.20m genislik ve BuiltLocked korunur)
                int shrink = -deltaHalfModules;
                int avail = bref.IsVertical != 0 ? (curW - 2) : (curD - 2);
                if (avail <= 0) return false;
                if (shrink > avail) shrink = avail;

                int localLine = lineCoord - (bref.IsVertical != 0 ? _gridOriginX : _gridOriginZ);

                // Kilitli hucre kontrolu
                for (int s = 0; s < StoryCount; s++)
                {
                    for (int st = 0; st < shrink; st++)
                    {
                        if (bref.IsVertical != 0)
                        {
                            int gx = dir > 0 ? (localLine - 1 - st) : (localLine + st);
                            if ((uint)gx >= GridDim) continue;
                            for (int gz = 0; gz < GridDim; gz++)
                            {
                                if ((_cells[CellIdx(s, gx, gz)] & GridCellFlags.BuiltLocked) != 0)
                                    return false;
                            }
                        }
                        else
                        {
                            int gz = dir > 0 ? (localLine - 1 - st) : (localLine + st);
                            if ((uint)gz >= GridDim) continue;
                            for (int gx = 0; gx < GridDim; gx++)
                            {
                                if ((_cells[CellIdx(s, gx, gz)] & GridCellFlags.BuiltLocked) != 0)
                                    return false;
                            }
                        }
                    }
                }

                bool anyRemoved = false;
                for (int s = 0; s < StoryCount; s++)
                {
                    for (int st = 0; st < shrink; st++)
                    {
                        if (bref.IsVertical != 0)
                        {
                            int gx = dir > 0 ? (localLine - 1 - st) : (localLine + st);
                            if ((uint)gx >= GridDim) continue;
                            for (int gz = 0; gz < GridDim; gz++)
                            {
                                int cIdx = CellIdx(s, gx, gz);
                                if ((_cells[cIdx] & GridCellFlags.OccupiedRoom) != 0)
                                {
                                    _cells[cIdx] &= ~GridCellFlags.OccupiedRoom;
                                    _cellRoomIds[cIdx] = 0;
                                    _cellChamfers[cIdx] = CornerChamferMask.None;
                                    CleanupOrphanPartitionEdgesAroundCell(s, gx, gz);
                                    anyRemoved = true;
                                }
                            }
                        }
                        else
                        {
                            int gz = dir > 0 ? (localLine - 1 - st) : (localLine + st);
                            if ((uint)gz >= GridDim) continue;
                            for (int gx = 0; gx < GridDim; gx++)
                            {
                                int cIdx = CellIdx(s, gx, gz);
                                if ((_cells[cIdx] & GridCellFlags.OccupiedRoom) != 0)
                                {
                                    _cells[cIdx] &= ~GridCellFlags.OccupiedRoom;
                                    _cellRoomIds[cIdx] = 0;
                                    _cellChamfers[cIdx] = CornerChamferMask.None;
                                    CleanupOrphanPartitionEdgesAroundCell(s, gx, gz);
                                    anyRemoved = true;
                                }
                            }
                        }
                    }
                    SanitizeInvalidChamfers(s);
                }

                if (!anyRemoved) return false;
                if (StoryCount > 1)
                {
                    AutoEnsureStairwellsForAllStoriesInternal(rebuildIfAdded: false);
                }
                RebuildTopologyAndPostsSinglePass(in terrainSampler);
                PushUndoSnapshot();
                return true;
            }
        }

        private bool TryUniformScaleAll<TTerrain>(
            BaySourceRef bref,
            int deltaHalfModules,
            in TTerrain terrainSampler) where TTerrain : struct, ITerrainProbeSource
        {
            if (HasAnyBuiltLockedCells()) return false;
            if (!HasAnyOccupiedCells()) return false;

            GetOccupiedCellBoundsAllStories(out int oldMinX, out int oldMaxX, out int oldMinZ, out int oldMaxZ);
            int oldW = oldMaxX - oldMinX + 1;
            int oldD = oldMaxZ - oldMinZ + 1;
            float oldAspect = (float)oldW / oldD;

            // En/boy oranini (aspectDiff <= 0.03) tam koruyan en yakin tamsayi (targetW, targetD) ciftini sec
            int desiredPrimary = (bref.IsVertical != 0 ? oldW : oldD) + deltaHalfModules;
            int sign = deltaHalfModules > 0 ? 1 : -1;

            int bestW = oldW;
            int bestD = oldD;
            float bestScore = float.MaxValue;
            bool found = false;

            for (int tw = 2; tw <= MaxExtentCells; tw++)
            {
                for (int td = 2; td <= MaxExtentCells; td++)
                {
                    if (tw == oldW && td == oldD) continue;
                    if (sign > 0 && (tw < oldW || td < oldD)) continue;
                    if (sign < 0 && (tw > oldW || td > oldD)) continue;

                    float aspect = (float)tw / td;
                    float relDiff = MathF.Abs(aspect - oldAspect) / oldAspect;
                    float absDiff = MathF.Abs(aspect - oldAspect);
                    if (relDiff > 0.025f || absDiff > 0.025f) continue;

                    int primaryVal = bref.IsVertical != 0 ? tw : td;
                    float score = MathF.Abs(primaryVal - desiredPrimary) + relDiff * 100f;
                    if (score < bestScore)
                    {
                        bestScore = score;
                        bestW = tw;
                        bestD = td;
                        found = true;
                    }
                }
            }

            if (!found) return false;

            // Karsi koseyi sabit tutarak yeni sinirlari hesapla
            int newMinX = oldMinX;
            int newMinZ = oldMinZ;
            if (bref.IsVertical != 0 && bref.OutwardSign < 0)
            {
                newMinX = oldMaxX - bestW + 1;
            }
            if (bref.IsVertical == 0 && bref.OutwardSign < 0)
            {
                newMinZ = oldMaxZ - bestD + 1;
            }

            int newMaxX = newMinX + bestW - 1;
            int newMaxZ = newMinZ + bestD - 1;

            if (!EnsureGridWindowCovers(newMinX, newMaxX, newMinZ, newMaxZ))
                return false;

            // Eski dolulugu 0-GC tampona al ve L/T/U/O sekli korunarak yeni boyuta esle
            Array.Copy(_cells, _scratchResampleCells, TotalCells);
            Array.Copy(_cellRoomIds, _scratchResampleRooms, TotalCells);

            Array.Clear(_cells, 0, TotalCells);
            Array.Clear(_cellRoomIds, 0, TotalCells);
            Array.Clear(_cellChamfers, 0, TotalCells);
            Array.Clear(_chamferOpenings, 0, TotalCells);
            Array.Clear(_edgeExplicit, 0, TotalEdges);

            int oldOriginOffX = oldMinX - _gridOriginX;
            int oldOriginOffZ = oldMinZ - _gridOriginZ;
            int newOriginOffX = newMinX - _gridOriginX;
            int newOriginOffZ = newMinZ - _gridOriginZ;

            for (int s = 0; s < StoryCount; s++)
            {
                for (int nz = 0; nz < bestD; nz++)
                {
                    int oz = (int)((nz + 0.5f) * oldD / bestD);
                    if (oz >= oldD) oz = oldD - 1;
                    for (int nx = 0; nx < bestW; nx++)
                    {
                        int ox = (int)((nx + 0.5f) * oldW / bestW);
                        if (ox >= oldW) ox = oldW - 1;

                        int srcIdx = CellIdx(s, oldOriginOffX + ox, oldOriginOffZ + oz);
                        if ((_scratchResampleCells[srcIdx] & GridCellFlags.OccupiedRoom) != 0)
                        {
                            int dstIdx = CellIdx(s, newOriginOffX + nx, newOriginOffZ + nz);
                            _cells[dstIdx] |= GridCellFlags.OccupiedRoom;
                            _cellRoomIds[dstIdx] = _scratchResampleRooms[srcIdx];
                        }
                    }
                }
            }

            if (StoryCount > 1)
            {
                AutoEnsureStairwellsForAllStoriesInternal(rebuildIfAdded: false);
            }

            RebuildTopologyAndPostsSinglePass(in terrainSampler);
            PushUndoSnapshot();
            return true;
        }

        // ==================== PAH (45 DEG) & SERBEST DUVAR YARDIMCILARI ====================

        private CornerChamferMask DetectValidOuterCornerChamfer(int story, int gx, int gz)
        {
            bool n = IsCellOccupiedLocalIndex(story, gx, gz + 1);
            bool s = IsCellOccupiedLocalIndex(story, gx, gz - 1);
            bool e = IsCellOccupiedLocalIndex(story, gx + 1, gz);
            bool w = IsCellOccupiedLocalIndex(story, gx - 1, gz);

            // Yalnizca tam konveks dis kose (tam 2 bitisik bos, 2 bitisik dolu + ic capraz dolu)
            if (!n && !e && s && w && IsCellOccupiedLocalIndex(story, gx - 1, gz - 1))
                return CornerChamferMask.CutNorthEast;
            if (!n && !w && s && e && IsCellOccupiedLocalIndex(story, gx + 1, gz - 1))
                return CornerChamferMask.CutNorthWest;
            if (!s && !e && n && w && IsCellOccupiedLocalIndex(story, gx - 1, gz + 1))
                return CornerChamferMask.CutSouthEast;
            if (!s && !w && n && e && IsCellOccupiedLocalIndex(story, gx + 1, gz + 1))
                return CornerChamferMask.CutSouthWest;

            return CornerChamferMask.None;
        }

        private void SanitizeInvalidChamfers(int story)
        {
            for (int gz = 0; gz < GridDim; gz++)
            {
                for (int gx = 0; gx < GridDim; gx++)
                {
                    int cIdx = CellIdx(story, gx, gz);
                    CornerChamferMask ch = _cellChamfers[cIdx];
                    if (ch == CornerChamferMask.None) continue;
                    if ((_cells[cIdx] & GridCellFlags.OccupiedRoom) == 0 ||
                        DetectValidOuterCornerChamfer(story, gx, gz) != ch)
                    {
                        _cellChamfers[cIdx] = CornerChamferMask.None;
                        _chamferOpenings[cIdx] = WallOpeningKind.Solid;
                    }
                }
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void GetChamferVertexPair(int gx, int gz, CornerChamferMask ch, out int ax, out int az, out int bx, out int bz)
        {
            switch (ch)
            {
                case CornerChamferMask.CutNorthEast:
                    ax = gx; az = gz + 1; bx = gx + 1; bz = gz;
                    break;
                case CornerChamferMask.CutNorthWest:
                    ax = gx; az = gz; bx = gx + 1; bz = gz + 1;
                    break;
                case CornerChamferMask.CutSouthEast:
                    ax = gx; az = gz; bx = gx + 1; bz = gz + 1;
                    break;
                default: // CutSouthWest
                    ax = gx + 1; az = gz; bx = gx; bz = gz + 1;
                    break;
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private bool IsNorthEdgeCutByChamfer(int story, int gx, int gz)
        {
            CornerChamferMask ch = _cellChamfers[CellIdx(story, gx, gz)];
            return ch == CornerChamferMask.CutNorthEast || ch == CornerChamferMask.CutNorthWest;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private bool IsSouthEdgeCutByChamfer(int story, int gx, int gz)
        {
            CornerChamferMask ch = _cellChamfers[CellIdx(story, gx, gz)];
            return ch == CornerChamferMask.CutSouthEast || ch == CornerChamferMask.CutSouthWest;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private bool IsEastEdgeCutByChamfer(int story, int gx, int gz)
        {
            CornerChamferMask ch = _cellChamfers[CellIdx(story, gx, gz)];
            return ch == CornerChamferMask.CutNorthEast || ch == CornerChamferMask.CutSouthEast;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private bool IsWestEdgeCutByChamfer(int story, int gx, int gz)
        {
            CornerChamferMask ch = _cellChamfers[CellIdx(story, gx, gz)];
            return ch == CornerChamferMask.CutNorthWest || ch == CornerChamferMask.CutSouthWest;
        }

        private bool HasBalconyOutsideChamfer(int story, int gx, int gz, CornerChamferMask ch)
        {
            if (story <= 0) return false;
            int dx = (ch == CornerChamferMask.CutNorthEast || ch == CornerChamferMask.CutSouthEast) ? 1 : -1;
            int dz = (ch == CornerChamferMask.CutNorthEast || ch == CornerChamferMask.CutNorthWest) ? 1 : -1;
            if ((uint)(gx + dx) < GridDim && (_cells[CellIdx(story - 1, gx + dx, gz)] & (GridCellFlags.OccupiedRoom | GridCellFlags.SupportedPorch)) != 0)
                return true;
            if ((uint)(gz + dz) < GridDim && (_cells[CellIdx(story - 1, gx, gz + dz)] & (GridCellFlags.OccupiedRoom | GridCellFlags.SupportedPorch)) != 0)
                return true;
            return false;
        }

        private void PromoteEnclosedFreestandingRooms(int story)
        {
            int storyOff = story * CellsPerStory;
            int qHead = 0, qTail = 0;

            for (int i = 0; i < CellsPerStory; i++)
            {
                _scratchFlood[i] = (_cells[storyOff + i] & GridCellFlags.OccupiedRoom) != 0 ? (byte)2 : (byte)0;
            }

            // Sinirdan basla, hem dolu hucreleri hem OpenFreestandingWall kenarlarini bariyer say
            for (int gx = 0; gx < GridDim; gx++)
            {
                if (_scratchFlood[gx] == 0 && _edgeExplicit[HorizEdgeIdx(story, gx, 0)] != PartitionFreestanding)
                    TryEnqueueOuterFlood(gx, 0, ref qTail);
                if (_scratchFlood[(GridDim - 1) * GridDim + gx] == 0 && _edgeExplicit[HorizEdgeIdx(story, gx, GridDim)] != PartitionFreestanding)
                    TryEnqueueOuterFlood(gx, GridDim - 1, ref qTail);
            }
            for (int gz = 0; gz < GridDim; gz++)
            {
                if (_scratchFlood[gz * GridDim] == 0 && _edgeExplicit[VertEdgeIdx(story, 0, gz)] != PartitionFreestanding)
                    TryEnqueueOuterFlood(0, gz, ref qTail);
                if (_scratchFlood[gz * GridDim + (GridDim - 1)] == 0 && _edgeExplicit[VertEdgeIdx(story, GridDim, gz)] != PartitionFreestanding)
                    TryEnqueueOuterFlood(GridDim - 1, gz, ref qTail);
            }

            while (qHead < qTail)
            {
                int idx = _scratchQueue[qHead++];
                int gx = idx % GridDim;
                int gz = idx / GridDim;

                if (gx > 0 && _edgeExplicit[VertEdgeIdx(story, gx, gz)] != PartitionFreestanding)
                    TryEnqueueOuterFlood(gx - 1, gz, ref qTail);
                if (gx + 1 < GridDim && _edgeExplicit[VertEdgeIdx(story, gx + 1, gz)] != PartitionFreestanding)
                    TryEnqueueOuterFlood(gx + 1, gz, ref qTail);
                if (gz > 0 && _edgeExplicit[HorizEdgeIdx(story, gx, gz)] != PartitionFreestanding)
                    TryEnqueueOuterFlood(gx, gz - 1, ref qTail);
                if (gz + 1 < GridDim && _edgeExplicit[HorizEdgeIdx(story, gx, gz + 1)] != PartitionFreestanding)
                    TryEnqueueOuterFlood(gx, gz + 1, ref qTail);
            }

            // Yalnizca en az bir PartitionFreestanding kenariyla sinirlanan yeni kapali bolgeyi odaya terfi et
            // (Aksi halde mevcut O-Plan ic avlusunu yanlislikla doldurma!)
            bool touchesFreestanding = false;
            for (int gz = 0; gz < GridDim && !touchesFreestanding; gz++)
            {
                for (int gx = 0; gx < GridDim; gx++)
                {
                    if (_scratchFlood[gz * GridDim + gx] != 0) continue;
                    if (_edgeExplicit[HorizEdgeIdx(story, gx, gz)] == PartitionFreestanding ||
                        _edgeExplicit[HorizEdgeIdx(story, gx, gz + 1)] == PartitionFreestanding ||
                        _edgeExplicit[VertEdgeIdx(story, gx, gz)] == PartitionFreestanding ||
                        _edgeExplicit[VertEdgeIdx(story, gx + 1, gz)] == PartitionFreestanding)
                    {
                        touchesFreestanding = true;
                        break;
                    }
                }
            }

            if (!touchesFreestanding) return;

            byte roomId = _nextRoomId;
            _nextRoomId = _nextRoomId == 255 ? (byte)1 : (byte)(_nextRoomId + 1);

            for (int gz = 0; gz < GridDim; gz++)
            {
                for (int gx = 0; gx < GridDim; gx++)
                {
                    if (_scratchFlood[gz * GridDim + gx] != 0) continue;
                    int cIdx = storyOff + gz * GridDim + gx;
                    _cells[cIdx] |= GridCellFlags.OccupiedRoom;
                    _cellRoomIds[cIdx] = roomId;

                    // Cevresindeki freestanding duvarlari normal dis/ic duvar haline getir
                    ClearFreestandingFlagIfEdge(HorizEdgeIdx(story, gx, gz));
                    ClearFreestandingFlagIfEdge(HorizEdgeIdx(story, gx, gz + 1));
                    ClearFreestandingFlagIfEdge(VertEdgeIdx(story, gx, gz));
                    ClearFreestandingFlagIfEdge(VertEdgeIdx(story, gx + 1, gz));
                }
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private void ClearFreestandingFlagIfEdge(int eIdx)
        {
            if (_edgeExplicit[eIdx] == PartitionFreestanding)
            {
                _edgeExplicit[eIdx] = PartitionNone;
            }
        }

        private void ComputeManhattanDistanceFromStorySupport(int supportStory)
        {
            int qHead = 0, qTail = 0;
            int off = supportStory * CellsPerStory;
            for (int i = 0; i < CellsPerStory; i++)
            {
                if ((_cells[off + i] & (GridCellFlags.OccupiedRoom | GridCellFlags.SupportedPorch)) != 0)
                {
                    _scratchManDist[i] = 0;
                    _scratchQueue[qTail++] = i;
                }
                else
                {
                    _scratchManDist[i] = 255;
                }
            }

            while (qHead < qTail)
            {
                int idx = _scratchQueue[qHead++];
                byte nextDist = (byte)(_scratchManDist[idx] + 1);
                if (nextDist >= 254) continue;
                int gx = idx % GridDim;
                int gz = idx / GridDim;

                if (gx > 0 && _scratchManDist[idx - 1] > nextDist) { _scratchManDist[idx - 1] = nextDist; _scratchQueue[qTail++] = idx - 1; }
                if (gx + 1 < GridDim && _scratchManDist[idx + 1] > nextDist) { _scratchManDist[idx + 1] = nextDist; _scratchQueue[qTail++] = idx + 1; }
                if (gz > 0 && _scratchManDist[idx - GridDim] > nextDist) { _scratchManDist[idx - GridDim] = nextDist; _scratchQueue[qTail++] = idx - GridDim; }
                if (gz + 1 < GridDim && _scratchManDist[idx + GridDim] > nextDist) { _scratchManDist[idx + GridDim] = nextDist; _scratchQueue[qTail++] = idx + GridDim; }
            }
        }

        // ==================== GENEL YARDIMCILAR, PENCERE KAYDIRMA & UNDO (0-GC) ====================

        private bool EnsureGridWindowCovers(int reqMinX, int reqMaxX, int reqMinZ, int reqMaxZ)
        {
            if (reqMinX >= _gridOriginX && reqMaxX < _gridOriginX + GridDim &&
                reqMinZ >= _gridOriginZ && reqMaxZ < _gridOriginZ + GridDim)
            {
                return true;
            }

            int unionMinX = reqMinX, unionMaxX = reqMaxX, unionMinZ = reqMinZ, unionMaxZ = reqMaxZ;
            bool hasExisting = HasAnyOccupiedCells();
            if (hasExisting)
            {
                GetOccupiedCellBoundsAllStories(out int bMinX, out int bMaxX, out int bMinZ, out int bMaxZ);
                if (bMinX < unionMinX) unionMinX = bMinX;
                if (bMaxX > unionMaxX) unionMaxX = bMaxX;
                if (bMinZ < unionMinZ) unionMinZ = bMinZ;
                if (bMaxZ > unionMaxZ) unionMaxZ = bMaxZ;
            }

            if (unionMaxX - unionMinX + 1 > GridDim || unionMaxZ - unionMinZ + 1 > GridDim)
                return false;

            short newOriginX = (short)(unionMinX - (GridDim - (unionMaxX - unionMinX + 1)) / 2);
            short newOriginZ = (short)(unionMinZ - (GridDim - (unionMaxZ - unionMinZ + 1)) / 2);

            if (!hasExisting)
            {
                _gridOriginX = newOriginX;
                _gridOriginZ = newOriginZ;
                InvalidateTerrainCache();
                return true;
            }

            int shiftX = _gridOriginX - newOriginX; // old gx + shiftX = new gx
            int shiftZ = _gridOriginZ - newOriginZ;

            // 0-GC pencere kaydirma (gecici tampon kullanilarak)
            ShiftGridDataInPlace(shiftX, shiftZ);
            _gridOriginX = newOriginX;
            _gridOriginZ = newOriginZ;
            InvalidateTerrainCache();
            return true;
        }

        private void ShiftGridDataInPlace(int shiftX, int shiftZ)
        {
            // Hucre dizilerini kaydir
            Array.Copy(_cells, _scratchResampleCells, TotalCells);
            Array.Copy(_cellRoomIds, _scratchResampleRooms, TotalCells);
            Array.Clear(_cells, 0, TotalCells);
            Array.Clear(_cellRoomIds, 0, TotalCells);

            // Chamfer/Edge kaydirma icin mevcut slot 0 yerine gecici kopya yerine son kullanilmayan yuvayi degil,
            // dogrudan yon-duyarli in-place tarama kullan (0-GC, ekstra dizi yok!)
            for (int s = 0; s < MaxStories; s++)
            {
                for (int gz = 0; gz < GridDim; gz++)
                {
                    int ngz = gz + shiftZ;
                    if ((uint)ngz >= GridDim) continue;
                    for (int gx = 0; gx < GridDim; gx++)
                    {
                        int ngx = gx + shiftX;
                        if ((uint)ngx >= GridDim) continue;
                        int src = CellIdx(s, gx, gz);
                        int dst = CellIdx(s, ngx, ngz);
                        _cells[dst] = _scratchResampleCells[src];
                        _cellRoomIds[dst] = _scratchResampleRooms[src];
                    }
                }
            }

            ShiftCellArrayInPlace(_cellChamfers, shiftX, shiftZ, CornerChamferMask.None);
            ShiftCellArrayInPlace(_chamferOpenings, shiftX, shiftZ, WallOpeningKind.Solid);
            ShiftEdgeArrayInPlace(_edgeExplicit, shiftX, shiftZ, PartitionNone);
            ShiftEdgeArrayInPlace(_edgeOpenings, shiftX, shiftZ, WallOpeningKind.Solid);
            ShiftEdgeArrayInPlace(_edgeBuiltLocked, shiftX, shiftZ, (byte)0);
        }

        private static void ShiftCellArrayInPlace<T>(T[] arr, int shiftX, int shiftZ, T empty)
        {
            int zStart = shiftZ > 0 ? GridDim - 1 : 0;
            int zEnd = shiftZ > 0 ? -1 : GridDim;
            int zStep = shiftZ > 0 ? -1 : 1;
            int xStart = shiftX > 0 ? GridDim - 1 : 0;
            int xEnd = shiftX > 0 ? -1 : GridDim;
            int xStep = shiftX > 0 ? -1 : 1;

            for (int s = 0; s < MaxStories; s++)
            {
                for (int gz = zStart; gz != zEnd; gz += zStep)
                {
                    for (int gx = xStart; gx != xEnd; gx += xStep)
                    {
                        int sgx = gx - shiftX;
                        int sgz = gz - shiftZ;
                        int dst = CellIdx(s, gx, gz);
                        if ((uint)sgx < GridDim && (uint)sgz < GridDim)
                            arr[dst] = arr[CellIdx(s, sgx, sgz)];
                        else
                            arr[dst] = empty;
                    }
                }
            }
        }

        private static void ShiftEdgeArrayInPlace<T>(T[] arr, int shiftX, int shiftZ, T empty)
        {
            int zStartH = shiftZ > 0 ? VertexDim - 1 : 0;
            int zEndH = shiftZ > 0 ? -1 : VertexDim;
            int zStep = shiftZ > 0 ? -1 : 1;
            int xStartH = shiftX > 0 ? GridDim - 1 : 0;
            int xEndH = shiftX > 0 ? -1 : GridDim;
            int xStep = shiftX > 0 ? -1 : 1;

            int zStartV = shiftZ > 0 ? GridDim - 1 : 0;
            int zEndV = shiftZ > 0 ? -1 : GridDim;
            int xStartV = shiftX > 0 ? VertexDim - 1 : 0;
            int xEndV = shiftX > 0 ? -1 : VertexDim;

            for (int s = 0; s < MaxStories; s++)
            {
                for (int vz = zStartH; vz != zEndH; vz += zStep)
                {
                    for (int gx = xStartH; gx != xEndH; gx += xStep)
                    {
                        int sgx = gx - shiftX;
                        int svz = vz - shiftZ;
                        int dst = HorizEdgeIdx(s, gx, vz);
                        arr[dst] = ((uint)sgx < GridDim && (uint)svz < VertexDim)
                            ? arr[HorizEdgeIdx(s, sgx, svz)]
                            : empty;
                    }
                }
                for (int gz = zStartV; gz != zEndV; gz += zStep)
                {
                    for (int vx = xStartV; vx != xEndV; vx += xStep)
                    {
                        int svx = vx - shiftX;
                        int sgz = gz - shiftZ;
                        int dst = VertEdgeIdx(s, vx, gz);
                        arr[dst] = ((uint)svx < VertexDim && (uint)sgz < GridDim)
                            ? arr[VertEdgeIdx(s, svx, sgz)]
                            : empty;
                    }
                }
            }
        }

        private bool HasAnyOccupiedCells()
        {
            for (int i = 0; i < TotalCells; i++)
            {
                if ((_cells[i] & GridCellFlags.OccupiedRoom) != 0) return true;
            }
            return false;
        }

        private bool HasAnyBuiltLockedCells()
        {
            for (int i = 0; i < TotalCells; i++)
            {
                if ((_cells[i] & GridCellFlags.BuiltLocked) != 0) return true;
            }
            return false;
        }

        private bool TouchesOrOverlapsExistingOnStory(int story, int minX, int maxX, int minZ, int maxZ)
        {
            for (int cz = minZ - 1; cz <= maxZ + 1; cz++)
            {
                for (int cx = minX - 1; cx <= maxX + 1; cx++)
                {
                    // Sadece ust uste binme veya ortogonal komsuluk
                    bool inX = cx >= minX && cx <= maxX;
                    bool inZ = cz >= minZ && cz <= maxZ;
                    if (!inX && !inZ) continue;
                    if (IsCellOccupied(story, new CellCoord(cx, cz))) return true;
                }
            }
            return false;
        }

        private void GetOccupiedCellBoundsAllStories(out int minX, out int maxX, out int minZ, out int maxZ)
        {
            minX = int.MaxValue;
            maxX = int.MinValue;
            minZ = int.MaxValue;
            maxZ = int.MinValue;
            for (int s = 0; s < MaxStories; s++)
            {
                int off = s * CellsPerStory;
                for (int gz = 0; gz < GridDim; gz++)
                {
                    for (int gx = 0; gx < GridDim; gx++)
                    {
                        if ((_cells[off + gz * GridDim + gx] & GridCellFlags.OccupiedRoom) != 0)
                        {
                            int cx = gx + _gridOriginX;
                            int cz = gz + _gridOriginZ;
                            if (cx < minX) minX = cx;
                            if (cx > maxX) maxX = cx;
                            if (cz < minZ) minZ = cz;
                            if (cz > maxZ) maxZ = cz;
                        }
                    }
                }
            }
        }

        private int FindWallBayIndex(int wallBayId)
        {
            for (int i = 0; i < WallBays.Count; i++)
            {
                if (WallBays[i].BayId == wallBayId) return i;
            }
            return -1;
        }

        private void ApplyOpeningToBayRef(in BaySourceRef bref, WallOpeningKind opening)
        {
            if (bref.IsChamfer != 0)
            {
                _chamferOpenings[bref.ChamferCellFlatIdx] = opening;
                return;
            }

            for (int k = 0; k < bref.SegCount; k++)
            {
                int eIdx = bref.IsVertical != 0
                    ? VertEdgeIdx(bref.Story, bref.StartX, bref.StartZ + k)
                    : HorizEdgeIdx(bref.Story, bref.StartX + k, bref.StartZ);
                _edgeOpenings[eIdx] = opening;
            }
        }

        private void ClearExplicitWallBayRef(in BaySourceRef bref)
        {
            for (int k = 0; k < bref.SegCount; k++)
            {
                int eIdx = bref.IsVertical != 0
                    ? VertEdgeIdx(bref.Story, bref.StartX, bref.StartZ + k)
                    : HorizEdgeIdx(bref.Story, bref.StartX + k, bref.StartZ);
                _edgeExplicit[eIdx] = PartitionNone;
                _edgeOpenings[eIdx] = WallOpeningKind.Solid;
            }
        }

        private void CleanupOrphanPartitionEdgesAroundCell(int story, int gx, int gz)
        {
            // Silinen hucrenin 4 kenarinda artik iki tarafta birden dolu hucre kalmadiysa
            // PartitionInterior bayragini temizle -> kalan komsu hucre tarafinda temiz Exterior duvar olur!
            ClearPartitionIfNotBothOccupied(story, isVert: false, gx, gz);
            ClearPartitionIfNotBothOccupied(story, isVert: false, gx, gz + 1);
            ClearPartitionIfNotBothOccupied(story, isVert: true, gx, gz);
            ClearPartitionIfNotBothOccupied(story, isVert: true, gx + 1, gz);
        }

        private void ClearPartitionIfNotBothOccupied(int story, bool isVert, int ix, int iz)
        {
            if (isVert)
            {
                bool w = ix > 0 && IsCellOccupiedLocalIndex(story, ix - 1, iz);
                bool e = ix < GridDim && IsCellOccupiedLocalIndex(story, ix, iz);
                if (!(w && e))
                {
                    int eIdx = VertEdgeIdx(story, ix, iz);
                    if (_edgeExplicit[eIdx] == PartitionInterior)
                    {
                        _edgeExplicit[eIdx] = PartitionNone;
                        if (_edgeOpenings[eIdx] == WallOpeningKind.WideArchPortal)
                            _edgeOpenings[eIdx] = WallOpeningKind.Solid;
                    }
                }
            }
            else
            {
                bool s = iz > 0 && IsCellOccupiedLocalIndex(story, ix, iz - 1);
                bool n = iz < GridDim && IsCellOccupiedLocalIndex(story, ix, iz);
                if (!(s && n))
                {
                    int eIdx = HorizEdgeIdx(story, ix, iz);
                    if (_edgeExplicit[eIdx] == PartitionInterior)
                    {
                        _edgeExplicit[eIdx] = PartitionNone;
                        if (_edgeOpenings[eIdx] == WallOpeningKind.WideArchPortal)
                            _edgeOpenings[eIdx] = WallOpeningKind.Solid;
                    }
                }
            }
        }

        private TerrainProbeResult ProbeAndCacheCell<TTerrain>(
            int gx, int gz, bool isRealTerrain, in TTerrain terrainSampler)
            where TTerrain : struct, ITerrainProbeSource
        {
            int idx = gz * GridDim + gx;
            if (isRealTerrain)
            {
                Vector2 w = LocalToWorldXZ(GridCellCenterToLocalXZ(gx, gz));
                TerrainProbeResult res = terrainSampler.Sample(w);
                _cachedCellTerrain[idx] = res;
                _cachedCellTerrainValid[idx] = 1;
                _hasCachedTerrain = true;
                return res;
            }
            if (_cachedCellTerrainValid[idx] != 0)
                return _cachedCellTerrain[idx];
            return new TerrainProbeResult { GroundY = BaseGroundY };
        }

        private TerrainProbeResult ProbeAndCacheVertex<TTerrain>(
            int vx, int vz, bool isRealTerrain, in TTerrain terrainSampler)
            where TTerrain : struct, ITerrainProbeSource
        {
            int idx = vz * VertexDim + vx;
            if (isRealTerrain)
            {
                Vector2 w = LocalToWorldXZ(GridVertexToLocalXZ(vx, vz));
                TerrainProbeResult res = terrainSampler.Sample(w);
                _cachedVertTerrain[idx] = res;
                _cachedVertTerrainValid[idx] = 1;
                _hasCachedTerrain = true;
                return res;
            }
            if (_cachedVertTerrainValid[idx] != 0)
                return _cachedVertTerrain[idx];
            return new TerrainProbeResult { GroundY = BaseGroundY };
        }

        private TerrainProbeResult SampleFromCacheOrBase(Vector2 worldXZ)
        {
            if (!_hasCachedTerrain)
            {
                return new TerrainProbeResult { GroundY = BaseGroundY };
            }

            Vector2 local = WorldToLocalXZ(worldXZ);
            float fx = local.X / HalfModuleM - _gridOriginX;
            float fz = local.Y / HalfModuleM - _gridOriginZ;
            int vx = (int)MathF.Round(fx);
            int vz = (int)MathF.Round(fz);
            if ((uint)vx < VertexDim && (uint)vz < VertexDim && _cachedVertTerrainValid[vz * VertexDim + vx] != 0)
            {
                return _cachedVertTerrain[vz * VertexDim + vx];
            }
            int gx = (int)MathF.Floor(fx);
            int gz = (int)MathF.Floor(fz);
            if ((uint)gx < GridDim && (uint)gz < GridDim && _cachedCellTerrainValid[gz * GridDim + gx] != 0)
            {
                return _cachedCellTerrain[gz * GridDim + gx];
            }
            return new TerrainProbeResult { GroundY = BaseGroundY };
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static byte GetTerrainIssueCode(in TerrainProbeResult probe)
        {
            if (probe.IsWater) return 1;
            if (probe.IsSteepCliff) return 2;
            if (probe.IsBlockedObstacle) return 3;
            return 0;
        }

        private void StampRectRaw(int story, int minCx, int maxCx, int minCz, int maxCz, byte roomId)
        {
            for (int cz = minCz; cz <= maxCz; cz++)
            {
                for (int cx = minCx; cx <= maxCx; cx++)
                {
                    int gx = cx - _gridOriginX;
                    int gz = cz - _gridOriginZ;
                    int idx = CellIdx(story, gx, gz);
                    _cells[idx] |= GridCellFlags.OccupiedRoom;
                    _cellRoomIds[idx] = roomId;
                }
            }
        }

        private void SetRawHorizOpening(int story, int startCx, int rowCz, int count, WallOpeningKind opening)
        {
            int vz = rowCz - _gridOriginZ;
            for (int k = 0; k < count; k++)
            {
                int gx = startCx + k - _gridOriginX;
                _edgeOpenings[HorizEdgeIdx(story, gx, vz)] = opening;
            }
        }

        private void SetRawHorizPartition(int story, int startCx, int rowCz, int count, WallOpeningKind opening)
        {
            int vz = rowCz - _gridOriginZ;
            for (int k = 0; k < count; k++)
            {
                int gx = startCx + k - _gridOriginX;
                int eIdx = HorizEdgeIdx(story, gx, vz);
                _edgeExplicit[eIdx] = PartitionInterior;
                _edgeOpenings[eIdx] = opening;
            }
        }

        private void SetRawVertPartition(int story, int colCx, int startCz, int count, WallOpeningKind opening)
        {
            int vx = colCx - _gridOriginX;
            for (int k = 0; k < count; k++)
            {
                int gz = startCz + k - _gridOriginZ;
                int eIdx = VertEdgeIdx(story, vx, gz);
                _edgeExplicit[eIdx] = PartitionInterior;
                _edgeOpenings[eIdx] = opening;
            }
        }

        private void PushUndoSnapshot()
        {
            _undoHead = (_undoHead + 1) % SnapshotSlots;
            if (_undoHead == _undoTail)
            {
                _undoTail = (_undoTail + 1) % SnapshotSlots;
            }
            int maxDepth = GetMaxUndoDepthForStories(StoryCount);
            while ((_undoHead - _undoTail + SnapshotSlots) % SnapshotSlots > maxDepth)
            {
                _undoTail = (_undoTail + 1) % SnapshotSlots;
            }
            _undoTop = _undoHead;
            SaveCurrentToSlot(_undoHead);
        }

        private void SaveCurrentToSlot(int slotIdx)
        {
            UndoSnapshot dst = _undoRing[slotIdx];
            int storiesToSave = System.Math.Clamp(StoryCount, 1, MaxStories);
            dst.EnsureStoryCapacity(storiesToSave);
            dst.SavedStoryCount = storiesToSave;
            int cellCount = storiesToSave * CellsPerStory;
            int edgeCount = storiesToSave * EdgesPerStory;
            Array.Copy(_cells, dst.Cells, cellCount);
            Array.Copy(_cellRoomIds, dst.CellRoomIds, cellCount);
            Array.Copy(_cellChamfers, dst.CellChamfers, cellCount);
            Array.Copy(_chamferOpenings, dst.ChamferOpenings, cellCount);
            Array.Copy(_edgeExplicit, dst.EdgeExplicit, edgeCount);
            Array.Copy(_edgeOpenings, dst.EdgeOpenings, edgeCount);
            Array.Copy(_edgeBuiltLocked, dst.EdgeBuiltLocked, edgeCount);
            Array.Copy(_stairwellSlots, dst.Stairwells, MaxStairwellSlots);
            dst.StairwellCount = _stairwellCount;
            dst.OriginXZ = OriginXZ;
            dst.PrimaryYawRad = PrimaryYawRad;
            dst.StoryCount = StoryCount;
            dst.School = School;
            dst.IsSteelFrameVariant = IsSteelFrameVariant;
            dst.RoofStyle = RoofStyle;
            dst.GridOriginX = _gridOriginX;
            dst.GridOriginZ = _gridOriginZ;
            dst.NextRoomId = _nextRoomId;
        }

        private void LoadStateFromSlot(int slotIdx)
        {
            UndoSnapshot src = _undoRing[slotIdx];
            int savedStories = System.Math.Clamp(src.SavedStoryCount > 0 ? src.SavedStoryCount : src.StoryCount, 1, MaxStories);
            int cellCount = System.Math.Min(savedStories * CellsPerStory, TotalCells);
            int edgeCount = System.Math.Min(savedStories * EdgesPerStory, TotalEdges);
            Array.Copy(src.Cells, _cells, cellCount);
            Array.Copy(src.CellRoomIds, _cellRoomIds, cellCount);
            Array.Copy(src.CellChamfers, _cellChamfers, cellCount);
            Array.Copy(src.ChamferOpenings, _chamferOpenings, cellCount);
            Array.Copy(src.EdgeExplicit, _edgeExplicit, edgeCount);
            Array.Copy(src.EdgeOpenings, _edgeOpenings, edgeCount);
            Array.Copy(src.EdgeBuiltLocked, _edgeBuiltLocked, edgeCount);
            if (cellCount < TotalCells)
            {
                Array.Clear(_cells, cellCount, TotalCells - cellCount);
                Array.Clear(_cellRoomIds, cellCount, TotalCells - cellCount);
                Array.Clear(_cellChamfers, cellCount, TotalCells - cellCount);
                Array.Clear(_chamferOpenings, cellCount, TotalCells - cellCount);
            }
            if (edgeCount < TotalEdges)
            {
                Array.Clear(_edgeExplicit, edgeCount, TotalEdges - edgeCount);
                Array.Clear(_edgeOpenings, edgeCount, TotalEdges - edgeCount);
                Array.Clear(_edgeBuiltLocked, edgeCount, TotalEdges - edgeCount);
            }
            Array.Copy(src.Stairwells, _stairwellSlots, MaxStairwellSlots);
            _stairwellCount = src.StairwellCount;
            OriginXZ = src.OriginXZ;
            PrimaryYawRad = src.PrimaryYawRad;
            StoryCount = src.StoryCount;
            School = src.School;
            IsSteelFrameVariant = src.IsSteelFrameVariant;
            RoofStyle = src.RoofStyle;
            _gridOriginX = src.GridOriginX;
            _gridOriginZ = src.GridOriginZ;
            _nextRoomId = src.NextRoomId;
        }
    }
}
