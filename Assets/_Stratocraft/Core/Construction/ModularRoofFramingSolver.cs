#nullable enable
using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace Stratocraft.Core.Construction
{
    public enum RoofRafterRole : byte
    {
        Common = 0,
        Hip = 1,
        Valley = 2,
        Jack = 3
    }

    public struct RoofFacetSpec
    {
        public int FacetId;
        public Vector3 EaveOriginLocal;
        public Vector3 EaveDirLocal;        // Sacak boyunca birim vektor
        public Vector3 UpSlopeDirLocal;     // Egim yukari birim vektoru
        public Vector3 SlopeNormalLocal;    // Duzlemsel dis normal (%100 sabit!)
        public float EaveLengthM;
        public float SlopeRunM;
        public bool LeftClip45;             // Sol ucta 45 derece vadi/sirt kirpma
        public bool RightClip45;            // Sag ucta 45 derece vadi/sirt kirpma
        public int LinkedRidgeId;
        public int LinkedWallPlateBayId;
    }

    public struct RoofRidgeSpec
    {
        public int RidgeId;
        public Vector3 StartLocal;
        public Vector3 EndLocal;
        public float DiameterM;
        public float LengthM;
        public int SupportKingPostIdA;
        public int SupportKingPostIdB;
    }

    public struct RoofRafterSpec
    {
        public int RafterId;
        public int FacetId;
        public RoofRafterRole Role;
        public Vector3 BottomLocal;
        public Vector3 TopLocal;
        public float DiameterM;
        public int SupportPlateBayId;
        public int SupportRidgeOrDiagId;    // Common -> RidgeId, Jack -> Hip/Valley RafterId
    }

    public struct RoofPlankSpec
    {
        public int PlankId;
        public int FacetId;
        public int RowIndex;
        public Vector3 CenterLocal;
        public Quaternion RotationLocal;
        public float WidthM;                // 0.24m (son sirada remainW <= 0.24m)
        public float ThicknessM;            // 0.045m
        public float LengthM;               // ComputeClampedBayPlankInterval ciktisi
        public int LeftRafterId;            // DAG on-kosul #1
        public int RightRafterId;           // DAG on-kosul #2
        public bool IsTopRowAtRidge;
    }

    public struct RidgeCapSpec
    {
        public int CapId;
        public int RidgeId;
        public Vector3 CenterLocal;
        public Quaternion RotationLocal;
        public float LengthM;               // capSegLen - 0.012f
        public float WidthM;                // 0.32m
        public float ThicknessM;            // 0.045m
        public int LeftTopPlankId;          // DAG on-kosul #1
        public int RightTopPlankId;         // DAG on-kosul #2
    }

    public struct GableKingPostSpec
    {
        public int KingPostId;
        public Vector2 PositionLocalXZ;
        public float BaseY;
        public float TopY;
        public float DiameterM;
        public int SupportWallBayId;
        public bool IsGrounded;             // Daima false (WallPlate/TieBeam ustunde oturur)
    }

    public struct GableTriangleLogSpec
    {
        public int LogId;
        public int WallBayId;
        public Vector3 CenterLocal;
        public Quaternion RotationLocal;
        public float LengthM;
        public float DiameterM;
        public int CourseIndex;
    }

    public sealed class ModularRoofFramingResult
    {
        public readonly List<RoofFacetSpec> Facets = new(64);
        public readonly List<RoofRidgeSpec> Ridges = new(32);
        public readonly List<RoofRafterSpec> Rafters = new(256);
        public readonly List<RoofPlankSpec> Planks = new(1024);
        public readonly List<RidgeCapSpec> RidgeCaps = new(64);
        public readonly List<GableKingPostSpec> GableKingPosts = new(32);
        public readonly List<GableTriangleLogSpec> GableTriangleLogs = new(128);

        public RoofStylePreset SolvedStyle;
        public float EaveY;
        public float PitchDeg;
        public float MaxPlankOverlapM;
        public float MaxPlaneDeviationM;
        public int FloatingGablePostCount;
        public int GableClipCount;
        public int ValleyRafterCount;
        public int HipRafterCount;

        public void Clear()
        {
            Facets.Clear();
            Ridges.Clear();
            Rafters.Clear();
            Planks.Clear();
            RidgeCaps.Clear();
            GableKingPosts.Clear();
            GableTriangleLogs.Clear();
            SolvedStyle = RoofStylePreset.Gable;
            EaveY = 0f;
            PitchDeg = 0f;
            MaxPlankOverlapM = 0f;
            MaxPlaneDeviationM = 0f;
            FloatingGablePostCount = 0;
            GableClipCount = 0;
            ValleyRafterCount = 0;
            HipRafterCount = 0;
        }
    }

    /// <summary>
    /// 47-Case (8-komsu) maske + 0.80m yarim-hucre Chebyshev mesafe alani ile
    /// %100 duzlemsel Gable / Hip / Shed / FlatTerrace cati cozucu (Rect, L, T, U, H, O + 45 deg pah).
    /// Tekil 0.24m x 0.045m bay-kirpilmis cati tahtalari (0.246m adim, 0.008m derz, maxOverlap == 0.000m),
    /// 45 deg vadi/sirt mertekleri, RidgeCapSpec, sifir havada kalkan dikmesi ve 0-GC kararli durum.
    /// </summary>
    public sealed class ModularRoofFramingSolver
    {
        private const int GridDim = ModularBuildingPlanGraph.GridDim;           // 24
        private const int CellsPerStory = GridDim * GridDim;                    // 576
        private const int SubDim = GridDim * 2;                                 // 48 (0.80m yarim-hucre)
        private const int SubVertDim = SubDim + 1;                              // 49
        private const int SubCellsTotal = SubDim * SubDim;                      // 2304
        private const int SubVertsTotal = SubVertDim * SubVertDim;              // 2401
        private const float HalfStepM = ModularBuildingPlanGraph.HalfModuleM * 0.5f; // 0.80m
        private const float CellM = ModularBuildingPlanGraph.HalfModuleM;       // 1.60m

        // Sub-piece clip turleri
        private const byte ClipNone = 0;
        private const byte ClipLeftHip = 1;
        private const byte ClipRightHip = 2;
        private const byte ClipLeftValley = 3;
        private const byte ClipRightValley = 4;

        private const int MaxBoundaryRuns = 128;
        private const int MaxSlopePlanes = 128;
        private const int MaxPiecesPerPlane = 1024;
        private const int MaxRawPieces = 4096;
        private const int MaxDiagSegs = 256;
        private const int MaxIntervals = 64;

        // On-tahsisli 0-GC calisma tamponlari
        private readonly byte[] _topOcc = new byte[CellsPerStory];
        private readonly CornerChamferMask[] _topChamfer = new CornerChamferMask[CellsPerStory];
        private readonly byte[] _mask8 = new byte[CellsPerStory];
        private readonly byte[] _courtyard = new byte[CellsPerStory];
        private readonly byte[] _subOcc = new byte[SubCellsTotal];       // 0=bos, 1=normal, 2=pah hucresi
        private readonly byte[] _vertOcc = new byte[SubVertsTotal];
        private readonly byte[] _vertIsEave = new byte[SubVertsTotal];
        private readonly byte[] _vertIsGableOnly = new byte[SubVertsTotal];
        private readonly short[] _vertDist = new short[SubVertsTotal];
        private readonly int[] _bfsQueue = new int[SubVertsTotal * 2];

        private readonly BoundaryRun[] _runs = new BoundaryRun[MaxBoundaryRuns];
        private int _runCount;

        private readonly SlopePlaneBucket[] _planes = new SlopePlaneBucket[MaxSlopePlanes];
        private int _planeCount;

        private readonly SubSlopePiece[] _rawPieces = new SubSlopePiece[MaxRawPieces];
        private int _rawPieceCount;

        private readonly DiagSeg[] _diagSegs = new DiagSeg[MaxDiagSegs];
        private int _diagSegCount;
        private readonly byte[] _diagUsed = new byte[MaxDiagSegs];

        // Satir tarama / aralik birlestirme tamponlari (0-GC)
        private readonly byte[] _colHasPiece = new byte[SubDim];
        private readonly float[] _colUMin = new float[SubDim];
        private readonly float[] _colUMax = new float[SubDim];
        private readonly float[] _segStartU = new float[MaxIntervals];
        private readonly float[] _segEndU = new float[MaxIntervals];
        private readonly float[] _rafterStationsU = new float[64];
        private readonly int[] _rafterStationIds = new int[64];
        private readonly float[] _rafterStationMinR = new float[64];
        private readonly float[] _rafterStationMaxR = new float[64];
        private readonly byte[] _ridgeHorizMask = new byte[SubDim * SubVertDim];
        private readonly byte[] _ridgeVertMask = new byte[SubVertDim * SubDim];

        // 3D OBB SAT denetim onbellekleri (0-GC)
        private readonly Vector3[] _auditAabbMin = new Vector3[2048];
        private readonly Vector3[] _auditAabbMax = new Vector3[2048];

        private struct BoundaryRun
        {
            public byte Dir4;       // 0=South(-Z out), 1=North(+Z out), 2=West(-X out), 3=East(+X out)
            public int LineCoord;   // Sabit eksen (grid vertex 0..24)
            public int StartCoord;  // Degisen eksen baslangic (0..23)
            public int EndCoord;    // Degisen eksen bitis (1..24)
            public bool BordersCourtyard;
            public bool StartConvex;
            public bool EndConvex;
            public bool TouchesConcave;
            public bool TouchesChamfer;
            public bool IsGableEnd;
        }

        private struct SlopePlaneBucket
        {
            public byte Dir4;       // 0=South(+Z up), 1=North(-Z up), 2=West(+X up), 3=East(-X up)
            public int EaveLineSub; // Yarim-hucre birimi sacak ekseni
            public int MinUSub;
            public int MaxUSub;
            public int MaxRSub;
            public bool LeftClip45;
            public bool RightClip45;
            public int FacetId;
            public int LinkedRidgeId;
            public int LinkedPlateBayId;
        }

        private struct SubSlopePiece
        {
            public int PlaneIndex;
            public short USub;      // 0..47
            public short RSub;      // 0..47 (sacak mesafesi yarim-hucre bandi)
            public byte ClipKind;   // ClipNone / ClipLeftHip / ClipRightHip / ClipLeftValley / ClipRightValley
            public byte TouchesChamferLeft;
            public byte TouchesChamferRight;
        }

        private struct DiagSeg
        {
            public short Vx0;
            public short Vz0;
            public short Vx1;
            public short Vz1;
            public short D0;
            public short D1;
            public RoofRafterRole Role; // Hip veya Valley
        }

        public void Solve(ModularBuildingPlanGraph graph, ModularRoofFramingResult outResult)
        {
            outResult.Clear();
            if (graph == null) return;

            int topStory = FindTopOccupiedStory(graph);
            if (topStory < 0) return;

            float eaveY = graph.BaseGroundY + (topStory + 1) * graph.StoryHeightM;
            outResult.SolvedStyle = graph.RoofStyle;
            outResult.EaveY = eaveY;

            // 1) En ust kat doluluk, 45 deg pah, avlu ve 8-komsu (47-Case) maskesini cikar
            int topCellCount = ExtractTopStoryMaskAndCourtyard(graph, topStory);
            if (topCellCount == 0) return;

            // Tum ust kat duvar bolmelerinin IsGableEnd bayragini sifirla
            for (int i = 0; i < graph.WallBays.Count; i++)
            {
                if (graph.WallBays[i].IsGableEnd)
                {
                    graph.SetWallBayGableEnd(i, false);
                }
            }

            if (graph.RoofStyle == RoofStylePreset.FlatTerrace)
            {
                outResult.PitchDeg = 0f;
                SolveFlatTerrace(graph, topStory, eaveY, outResult);
                RunFinalAudits(outResult);
                return;
            }

            if (graph.RoofStyle == RoofStylePreset.Shed)
            {
                float shedDeg = MathF.Min(Clamp(graph.RoofPitchDeg, 10f, 35f), CanonicalCarpentrySpec.DefaultShedPitchDeg);
                outResult.PitchDeg = shedDeg;
                SolveShedRoof(graph, topStory, eaveY, shedDeg, outResult);
                RunFinalAudits(outResult);
                return;
            }

            // Gable veya Hip
            float pitchDeg = Clamp(graph.RoofPitchDeg, 12f, 52f);
            outResult.PitchDeg = pitchDeg;
            SolveGableOrHipRoof(graph, topStory, eaveY, pitchDeg, graph.RoofStyle == RoofStylePreset.Gable, outResult);
            RunFinalAudits(outResult);
        }

        // ==================== ADIM 1: EN UST KAT & 47-CASE MASKE ====================

        private int FindTopOccupiedStory(ModularBuildingPlanGraph graph)
        {
            for (int s = graph.StoryCount - 1; s >= 0; s--)
            {
                if (graph.GetOccupiedCellCount(s) > 0) return s;
            }
            for (int s = ModularBuildingPlanGraph.MaxStories - 1; s >= 0; s--)
            {
                if (graph.GetOccupiedCellCount(s) > 0) return s;
            }
            return -1;
        }

        private int ExtractTopStoryMaskAndCourtyard(ModularBuildingPlanGraph graph, int topStory)
        {
            int count = 0;
            for (int gz = 0; gz < GridDim; gz++)
            {
                for (int gx = 0; gx < GridDim; gx++)
                {
                    int idx = gz * GridDim + gx;
                    bool occ = graph.IsCellOccupiedLocalIndex(topStory, gx, gz);
                    _topOcc[idx] = occ ? (byte)1 : (byte)0;
                    _topChamfer[idx] = occ ? graph.GetCellChamferLocalIndex(topStory, gx, gz) : CornerChamferMask.None;
                    _courtyard[idx] = !occ && graph.IsCourtyardCell(topStory, new CellCoord(gx + graph.GridOriginX, gz + graph.GridOriginZ))
                        ? (byte)1 : (byte)0;
                    if (occ) count++;
                }
            }

            // 8-komsu (47-Case) bitmask: bit0=N, 1=NE, 2=E, 3=SE, 4=S, 5=SW, 6=W, 7=NW
            for (int gz = 0; gz < GridDim; gz++)
            {
                for (int gx = 0; gx < GridDim; gx++)
                {
                    int idx = gz * GridDim + gx;
                    if (_topOcc[idx] == 0)
                    {
                        _mask8[idx] = 0;
                        continue;
                    }
                    byte m = 0;
                    if (IsTopOcc(gx, gz + 1)) m |= 1 << 0;     // N
                    if (IsTopOcc(gx + 1, gz + 1)) m |= 1 << 1; // NE
                    if (IsTopOcc(gx + 1, gz)) m |= 1 << 2;     // E
                    if (IsTopOcc(gx + 1, gz - 1)) m |= 1 << 3; // SE
                    if (IsTopOcc(gx, gz - 1)) m |= 1 << 4;     // S
                    if (IsTopOcc(gx - 1, gz - 1)) m |= 1 << 5; // SW
                    if (IsTopOcc(gx - 1, gz)) m |= 1 << 6;     // W
                    if (IsTopOcc(gx - 1, gz + 1)) m |= 1 << 7; // NW
                    _mask8[idx] = m;
                }
            }
            return count;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private bool IsTopOcc(int gx, int gz)
            => (uint)gx < GridDim && (uint)gz < GridDim && _topOcc[gz * GridDim + gx] != 0;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private bool IsTopCourtyard(int gx, int gz)
            => (uint)gx < GridDim && (uint)gz < GridDim && _courtyard[gz * GridDim + gx] != 0;

        // ==================== ADIM 2: GABLE / HIP COZUCU ====================

        private void SolveGableOrHipRoof(
            ModularBuildingPlanGraph graph,
            int topStory,
            float eaveY,
            float pitchDeg,
            bool isGable,
            ModularRoofFramingResult outResult)
        {
            float pitchRad = pitchDeg * (MathF.PI / 180f);
            float cosP = MathF.Cos(pitchRad);
            float sinP = MathF.Sin(pitchRad);
            float tanP = MathF.Tan(pitchRad);

            // 1) Dis cevre sinir kosularini topla ve GableEnd duvarlarini sec
            CollectBoundaryRuns();
            if (isGable)
            {
                SelectGableEndRuns();
                MarkGraphWallBaysGableEnd(graph, topStory);
            }

            // 2) 48x48 yarim-hucre doluluk & 49x49 Chebyshev mesafe alani (0-GC BFS)
            ComputeHalfGridDistanceField();

            // 3) Mahya hatlarini (Ridges) cikar
            ExtractRidges(graph, eaveY, tanP, outResult);

            // 4) Kalkan babalari (GableKingPosts) ve mertek-kirpilmis kalkan kutuklerini (GableTriangleLogs) uret
            if (isGable)
            {
                EmitGablesAndLinkRidges(graph, topStory, eaveY, cosP, tanP, outResult);
            }

            // 5) 48x48 alt-hucrelerden duzlemsel yuzey parcalarini, 45 deg Hip & Valley merteklerini cikar
            ExtractSlopePiecesAndDiagonalRafters(graph, topStory, eaveY, tanP, outResult);

            // 6) Her duzlemsel yuzey (RoofFacetSpec) icin mertekler (Common/Jack) ve 0.24m x 0.045m tahtalar
            EmitCardinalFacetsRaftersAndPlanks(graph, topStory, eaveY, cosP, sinP, tanP, outResult);

            // 7) 45 deg pahli koseler icin duzlemsel kirma pahi yuzeyleri + mertekler + tahtalar
            EmitChamferBevelFacets(graph, topStory, eaveY, cosP, sinP, tanP, outResult);

            // 8) Mahya kapak tahtalari (RidgeCapSpec, 0.32m, 0.012m derz)
            EmitRidgeCaps(graph, eaveY, cosP, sinP, tanP, outResult);
        }

        private void CollectBoundaryRuns()
        {
            _runCount = 0;

            // South-facing exterior edges (z = vz, north cell occupied, south cell empty) -> Dir4 = 0
            for (int vz = 0; vz <= GridDim; vz++)
            {
                int gx = 0;
                while (gx < GridDim)
                {
                    if (!IsTopOcc(gx, vz) || IsTopOcc(gx, vz - 1)) { gx++; continue; }
                    bool court = IsTopCourtyard(gx, vz - 1);
                    int start = gx;
                    bool hasChamfer = _topChamfer[vz * GridDim + gx] == CornerChamferMask.CutSouthWest ||
                                      _topChamfer[vz * GridDim + gx] == CornerChamferMask.CutSouthEast;
                    gx++;
                    while (gx < GridDim && IsTopOcc(gx, vz) && !IsTopOcc(gx, vz - 1) && IsTopCourtyard(gx, vz - 1) == court)
                    {
                        CornerChamferMask ch = _topChamfer[vz * GridDim + gx];
                        if (ch == CornerChamferMask.CutSouthWest || ch == CornerChamferMask.CutSouthEast) hasChamfer = true;
                        gx++;
                    }
                    bool startConvex = !IsTopOcc(start - 1, vz) && !IsTopOcc(start - 1, vz - 1);
                    bool endConvex = !IsTopOcc(gx, vz) && !IsTopOcc(gx, vz - 1);
                    bool touchesConcave = IsTopOcc(start - 1, vz - 1) || IsTopOcc(gx, vz - 1);
                    AddBoundaryRun(0, vz, start, gx, court, startConvex, endConvex, touchesConcave, hasChamfer);
                }
            }

            // North-facing exterior edges (z = vz, south cell occupied, north cell empty) -> Dir4 = 1
            for (int vz = 0; vz <= GridDim; vz++)
            {
                int gx = 0;
                while (gx < GridDim)
                {
                    if (!IsTopOcc(gx, vz - 1) || IsTopOcc(gx, vz)) { gx++; continue; }
                    bool court = IsTopCourtyard(gx, vz);
                    int start = gx;
                    bool hasChamfer = _topChamfer[(vz - 1) * GridDim + gx] == CornerChamferMask.CutNorthWest ||
                                      _topChamfer[(vz - 1) * GridDim + gx] == CornerChamferMask.CutNorthEast;
                    gx++;
                    while (gx < GridDim && IsTopOcc(gx, vz - 1) && !IsTopOcc(gx, vz) && IsTopCourtyard(gx, vz) == court)
                    {
                        CornerChamferMask ch = _topChamfer[(vz - 1) * GridDim + gx];
                        if (ch == CornerChamferMask.CutNorthWest || ch == CornerChamferMask.CutNorthEast) hasChamfer = true;
                        gx++;
                    }
                    bool startConvex = !IsTopOcc(start - 1, vz - 1) && !IsTopOcc(start - 1, vz);
                    bool endConvex = !IsTopOcc(gx, vz - 1) && !IsTopOcc(gx, vz);
                    bool touchesConcave = IsTopOcc(start - 1, vz) || IsTopOcc(gx, vz);
                    AddBoundaryRun(1, vz, start, gx, court, startConvex, endConvex, touchesConcave, hasChamfer);
                }
            }

            // West-facing exterior edges (x = vx, east cell occupied, west cell empty) -> Dir4 = 2
            for (int vx = 0; vx <= GridDim; vx++)
            {
                int gz = 0;
                while (gz < GridDim)
                {
                    if (!IsTopOcc(vx, gz) || IsTopOcc(vx - 1, gz)) { gz++; continue; }
                    bool court = IsTopCourtyard(vx - 1, gz);
                    int start = gz;
                    bool hasChamfer = _topChamfer[gz * GridDim + vx] == CornerChamferMask.CutSouthWest ||
                                      _topChamfer[gz * GridDim + vx] == CornerChamferMask.CutNorthWest;
                    gz++;
                    while (gz < GridDim && IsTopOcc(vx, gz) && !IsTopOcc(vx - 1, gz) && IsTopCourtyard(vx - 1, gz) == court)
                    {
                        CornerChamferMask ch = _topChamfer[gz * GridDim + vx];
                        if (ch == CornerChamferMask.CutSouthWest || ch == CornerChamferMask.CutNorthWest) hasChamfer = true;
                        gz++;
                    }
                    bool startConvex = !IsTopOcc(vx, start - 1) && !IsTopOcc(vx - 1, start - 1);
                    bool endConvex = !IsTopOcc(vx, gz) && !IsTopOcc(vx - 1, gz);
                    bool touchesConcave = IsTopOcc(vx - 1, start - 1) || IsTopOcc(vx - 1, gz);
                    AddBoundaryRun(2, vx, start, gz, court, startConvex, endConvex, touchesConcave, hasChamfer);
                }
            }

            // East-facing exterior edges (x = vx, west cell occupied, east cell empty) -> Dir4 = 3
            for (int vx = 0; vx <= GridDim; vx++)
            {
                int gz = 0;
                while (gz < GridDim)
                {
                    if (!IsTopOcc(vx - 1, gz) || IsTopOcc(vx, gz)) { gz++; continue; }
                    bool court = IsTopCourtyard(vx, gz);
                    int start = gz;
                    bool hasChamfer = _topChamfer[gz * GridDim + (vx - 1)] == CornerChamferMask.CutSouthEast ||
                                      _topChamfer[gz * GridDim + (vx - 1)] == CornerChamferMask.CutNorthEast;
                    gz++;
                    while (gz < GridDim && IsTopOcc(vx - 1, gz) && !IsTopOcc(vx, gz) && IsTopCourtyard(vx, gz) == court)
                    {
                        CornerChamferMask ch = _topChamfer[gz * GridDim + (vx - 1)];
                        if (ch == CornerChamferMask.CutSouthEast || ch == CornerChamferMask.CutNorthEast) hasChamfer = true;
                        gz++;
                    }
                    bool startConvex = !IsTopOcc(vx - 1, start - 1) && !IsTopOcc(vx, start - 1);
                    bool endConvex = !IsTopOcc(vx - 1, gz) && !IsTopOcc(vx, gz);
                    bool touchesConcave = IsTopOcc(vx, start - 1) || IsTopOcc(vx, gz);
                    AddBoundaryRun(3, vx, start, gz, court, startConvex, endConvex, touchesConcave, hasChamfer);
                }
            }
        }

        private void AddBoundaryRun(
            byte dir4, int lineCoord, int startCoord, int endCoord,
            bool bordersCourtyard, bool startConvex, bool endConvex, bool touchesConcave, bool touchesChamfer)
        {
            if (_runCount >= MaxBoundaryRuns) return;
            _runs[_runCount++] = new BoundaryRun
            {
                Dir4 = dir4,
                LineCoord = lineCoord,
                StartCoord = startCoord,
                EndCoord = endCoord,
                BordersCourtyard = bordersCourtyard,
                StartConvex = startConvex,
                EndConvex = endConvex,
                TouchesConcave = touchesConcave,
                TouchesChamfer = touchesChamfer,
                IsGableEnd = false
            };
        }

        private void SelectGableEndRuns()
        {
            // Ic avlulu O-Plan ise surekli halka cati olustur (kalkan ucu yok)
            bool hasCourtyard = false;
            for (int i = 0; i < CellsPerStory; i++)
            {
                if (_courtyard[i] != 0) { hasCourtyard = true; break; }
            }
            if (hasCourtyard) return;

            bool anyConcaveOnOuter = false;
            for (int i = 0; i < _runCount; i++)
            {
                if (!_runs[i].BordersCourtyard && _runs[i].TouchesConcave)
                {
                    anyConcaveOnOuter = true;
                    break;
                }
            }

            if (!anyConcaveOnOuter)
            {
                // Tek dikdortgen (Rect): kisa eksen uclari GableEnd (W >= D ise West & East, D > W ise South & North)
                int spanX = 0, spanZ = 0;
                for (int i = 0; i < _runCount; i++)
                {
                    int len = _runs[i].EndCoord - _runs[i].StartCoord;
                    if (_runs[i].Dir4 <= 1 && len > spanX) spanX = len;
                    else if (_runs[i].Dir4 >= 2 && len > spanZ) spanZ = len;
                }

                bool gableOnWE = spanX >= spanZ;
                // Eger secilen ucta pah varsa diger pahsiz cifti sec
                bool weHasChamfer = false, snHasChamfer = false;
                for (int i = 0; i < _runCount; i++)
                {
                    if (!_runs[i].TouchesChamfer) continue;
                    if (_runs[i].Dir4 >= 2) weHasChamfer = true;
                    else snHasChamfer = true;
                }
                if (gableOnWE && weHasChamfer && !snHasChamfer) gableOnWE = false;
                else if (!gableOnWE && snHasChamfer && !weHasChamfer) gableOnWE = true;

                for (int i = 0; i < _runCount; i++)
                {
                    if (_runs[i].BordersCourtyard || _runs[i].TouchesChamfer) continue;
                    bool match = gableOnWE ? (_runs[i].Dir4 == 2 || _runs[i].Dir4 == 3) : (_runs[i].Dir4 == 0 || _runs[i].Dir4 == 1);
                    if (match && _runs[i].StartConvex && _runs[i].EndConvex)
                    {
                        _runs[i].IsGableEnd = true;
                    }
                }
                return;
            }

            // Cok kanatli L / T / U / H / + plani:
            // Iki ucu konveks olan VE bitisik dik kenarlarindan en az biri icbukey koseye degen her serbest kanat ucu GableEnd!
            for (int i = 0; i < _runCount; i++)
            {
                if (_runs[i].BordersCourtyard || _runs[i].TouchesChamfer || _runs[i].TouchesConcave) continue;
                if (!_runs[i].StartConvex || !_runs[i].EndConvex) continue;

                GetRunEndpoints(in _runs[i], out int ax, out int az, out int bx, out int bz);
                int adjA = FindPerpendicularRunTouchingVertex(i, ax, az);
                int adjB = FindPerpendicularRunTouchingVertex(i, bx, bz);

                bool adjTouchesConcave =
                    (adjA >= 0 && _runs[adjA].TouchesConcave) ||
                    (adjB >= 0 && _runs[adjB].TouchesConcave);
                if (!adjTouchesConcave) continue;

                // Iki bitisik dik kenar ayni anda GableEnd olamaz
                if ((adjA >= 0 && _runs[adjA].IsGableEnd) || (adjB >= 0 && _runs[adjB].IsGableEnd)) continue;

                _runs[i].IsGableEnd = true;
            }
        }

        private static void GetRunEndpoints(in BoundaryRun r, out int ax, out int az, out int bx, out int bz)
        {
            if (r.Dir4 <= 1)
            {
                ax = r.StartCoord; az = r.LineCoord;
                bx = r.EndCoord; bz = r.LineCoord;
            }
            else
            {
                ax = r.LineCoord; az = r.StartCoord;
                bx = r.LineCoord; bz = r.EndCoord;
            }
        }

        private int FindPerpendicularRunTouchingVertex(int excludeIdx, int vx, int vz)
        {
            bool excludeHoriz = _runs[excludeIdx].Dir4 <= 1;
            for (int i = 0; i < _runCount; i++)
            {
                if (i == excludeIdx) continue;
                bool isHoriz = _runs[i].Dir4 <= 1;
                if (isHoriz == excludeHoriz) continue;
                GetRunEndpoints(in _runs[i], out int ax, out int az, out int bx, out int bz);
                if ((ax == vx && az == vz) || (bx == vx && bz == vz))
                {
                    return i;
                }
            }
            return -1;
        }

        private void MarkGraphWallBaysGableEnd(ModularBuildingPlanGraph graph, int topStory)
        {
            for (int r = 0; r < _runCount; r++)
            {
                if (!_runs[r].IsGableEnd) continue;
                GetRunEndpoints(in _runs[r], out int ax, out int az, out int bx, out int bz);
                Vector2 pA = GridCellVertexToLocalXZ(graph, ax, az);
                Vector2 pB = GridCellVertexToLocalXZ(graph, bx, bz);

                for (int i = 0; i < graph.WallBays.Count; i++)
                {
                    ModularWallBay bay = graph.WallBays[i];
                    if (bay.StoryIndex != topStory || bay.EdgeKind != ModularEdgeKind.Exterior) continue;
                    if (IsPointOnOrthogonalSegment(bay.LocalA, pA, pB) &&
                        IsPointOnOrthogonalSegment(bay.LocalB, pA, pB))
                    {
                        graph.SetWallBayGableEnd(i, true);
                    }
                }
            }
        }

        // ==================== ADIM 3: 49x49 CHEBYSHEV MESAFE ALANI (0-GC BFS) ====================

        private void ComputeHalfGridDistanceField()
        {
            Array.Clear(_subOcc, 0, SubCellsTotal);
            Array.Clear(_vertOcc, 0, SubVertsTotal);
            Array.Clear(_vertIsEave, 0, SubVertsTotal);
            Array.Clear(_vertIsGableOnly, 0, SubVertsTotal);

            for (int i = 0; i < SubVertsTotal; i++) _vertDist[i] = short.MaxValue;

            // 1) 48x48 alt-hucre ve 49x49 kose dolulugu
            for (int gz = 0; gz < GridDim; gz++)
            {
                for (int gx = 0; gx < GridDim; gx++)
                {
                    int cIdx = gz * GridDim + gx;
                    if (_topOcc[cIdx] == 0) continue;
                    byte subFlag = _topChamfer[cIdx] != CornerChamferMask.None ? (byte)2 : (byte)1;

                    int sx0 = gx * 2;
                    int sz0 = gz * 2;
                    for (int dz = 0; dz < 2; dz++)
                    {
                        for (int dx = 0; dx < 2; dx++)
                        {
                            _subOcc[(sz0 + dz) * SubDim + (sx0 + dx)] = subFlag;
                        }
                    }
                    for (int dz = 0; dz <= 2; dz++)
                    {
                        for (int dx = 0; dx <= 2; dx++)
                        {
                            _vertOcc[(sz0 + dz) * SubVertDim + (sx0 + dx)] = 1;
                        }
                    }
                }
            }

            // 2) GableEnd ic dugumlerini (iki sacak ucunu haric tutarak!) isaretle
            for (int i = 0; i < _runCount; i++)
            {
                if (!_runs[i].IsGableEnd) continue;
                int s0 = _runs[i].StartCoord * 2;
                int s1 = _runs[i].EndCoord * 2;
                int line = _runs[i].LineCoord * 2;
                if (_runs[i].Dir4 <= 1)
                {
                    for (int vx = s0 + 1; vx < s1; vx++)
                    {
                        _vertIsGableOnly[line * SubVertDim + vx] = 1;
                    }
                }
                else
                {
                    for (int vz = s0 + 1; vz < s1; vz++)
                    {
                        _vertIsGableOnly[vz * SubVertDim + line] = 1;
                    }
                }
            }

            // 3) Tum dis/avlu sacak sinir dugumlerini d = 0 ile tohumla (GableEnd ic dugumleri haric!)
            int qHead = 0, qTail = 0;
            for (int vz = 0; vz < SubVertDim; vz++)
            {
                for (int vx = 0; vx < SubVertDim; vx++)
                {
                    int vIdx = vz * SubVertDim + vx;
                    if (_vertOcc[vIdx] == 0 || _vertIsGableOnly[vIdx] != 0) continue;

                    // 4 komsu alt-hucreden en az biri bos ise bu dugum dis/avlu sacak sinirindadir!
                    bool b00 = vx > 0 && vz > 0 && _subOcc[(vz - 1) * SubDim + (vx - 1)] != 0;
                    bool b10 = vx < SubDim && vz > 0 && _subOcc[(vz - 1) * SubDim + vx] != 0;
                    bool b01 = vx > 0 && vz < SubDim && _subOcc[vz * SubDim + (vx - 1)] != 0;
                    bool b11 = vx < SubDim && vz < SubDim && _subOcc[vz * SubDim + vx] != 0;
                    if (!(b00 && b10 && b01 && b11))
                    {
                        _vertIsEave[vIdx] = 1;
                        _vertDist[vIdx] = 0;
                        _bfsQueue[qTail++] = vIdx;
                    }
                }
            }

            // 4) 8-komsu (Chebyshev L-inf, birim maliyet 1) BFS — yalnizca dolu alt-hucreler uzerinden gecer!
            while (qHead < qTail)
            {
                int vIdx = _bfsQueue[qHead++];
                int vx = vIdx % SubVertDim;
                int vz = vIdx / SubVertDim;
                short nextD = (short)(_vertDist[vIdx] + 1);

                for (int dz = -1; dz <= 1; dz++)
                {
                    int nz = vz + dz;
                    if ((uint)nz >= SubVertDim) continue;
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        if (dx == 0 && dz == 0) continue;
                        int nx = vx + dx;
                        if ((uint)nx >= SubVertDim) continue;

                        int nIdx = nz * SubVertDim + nx;
                        if (_vertOcc[nIdx] == 0 || _vertDist[nIdx] <= nextD) continue;

                        // Bosluktan capraz sicramayi engelle: aradaki alt-hucre dolu olmali
                        if (!CanTraverseSubVertEdge(vx, vz, dx, dz)) continue;

                        _vertDist[nIdx] = nextD;
                        _bfsQueue[qTail++] = nIdx;
                    }
                }
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private bool CanTraverseSubVertEdge(int vx, int vz, int dx, int dz)
        {
            if (dx != 0 && dz != 0)
            {
                int sx = dx > 0 ? vx : vx - 1;
                int sz = dz > 0 ? vz : vz - 1;
                return (uint)sx < SubDim && (uint)sz < SubDim && _subOcc[sz * SubDim + sx] != 0;
            }
            if (dx != 0)
            {
                int sx = dx > 0 ? vx : vx - 1;
                if ((uint)sx >= SubDim) return false;
                bool below = vz > 0 && _subOcc[(vz - 1) * SubDim + sx] != 0;
                bool above = vz < SubDim && _subOcc[vz * SubDim + sx] != 0;
                return below || above;
            }
            else
            {
                int sz = dz > 0 ? vz : vz - 1;
                if ((uint)sz >= SubDim) return false;
                bool left = vx > 0 && _subOcc[sz * SubDim + (vx - 1)] != 0;
                bool right = vx < SubDim && _subOcc[sz * SubDim + vx] != 0;
                return left || right;
            }
        }

        // ==================== ADIM 4: MAHYA HATLARINI (RIDGES) CIKARMA ====================

        private void ExtractRidges(
            ModularBuildingPlanGraph graph,
            float eaveY,
            float tanP,
            ModularRoofFramingResult outResult)
        {
            Array.Clear(_ridgeHorizMask, 0, _ridgeHorizMask.Length);
            Array.Clear(_ridgeVertMask, 0, _ridgeVertMask.Length);

            // Yatay mahya yarim-kenarlari (z = vz, x = sx..sx+1): kuzey ve guneydeki alt-hucreler bu hattan asagi egimli
            for (int vz = 1; vz < SubDim; vz++)
            {
                for (int sx = 0; sx < SubDim; sx++)
                {
                    if (_subOcc[(vz - 1) * SubDim + sx] == 0 || _subOcc[vz * SubDim + sx] == 0) continue;
                    short dA = _vertDist[vz * SubVertDim + sx];
                    short dB = _vertDist[vz * SubVertDim + (sx + 1)];
                    if (dA <= 0 || dA != dB) continue;

                    short dS0 = _vertDist[(vz - 1) * SubVertDim + sx];
                    short dS1 = _vertDist[(vz - 1) * SubVertDim + (sx + 1)];
                    short dN0 = _vertDist[(vz + 1) * SubVertDim + sx];
                    short dN1 = _vertDist[(vz + 1) * SubVertDim + (sx + 1)];
                    bool southLower = dS0 < dA || dS1 < dB;
                    bool northLower = dN0 < dA || dN1 < dB;
                    bool southNotHigher = dS0 <= dA && dS1 <= dB;
                    bool northNotHigher = dN0 <= dA && dN1 <= dB;
                    if (southLower && northLower && southNotHigher && northNotHigher)
                    {
                        _ridgeHorizMask[vz * SubDim + sx] = 1;
                    }
                }
            }

            // Dikey mahya yarim-kenarlari (x = vx, z = sz..sz+1): bati ve dogudaki alt-hucreler bu hattan asagi egimli
            for (int vx = 1; vx < SubDim; vx++)
            {
                for (int sz = 0; sz < SubDim; sz++)
                {
                    if (_subOcc[sz * SubDim + (vx - 1)] == 0 || _subOcc[sz * SubDim + vx] == 0) continue;
                    short dA = _vertDist[sz * SubVertDim + vx];
                    short dB = _vertDist[(sz + 1) * SubVertDim + vx];
                    if (dA <= 0 || dA != dB) continue;

                    short dW0 = _vertDist[sz * SubVertDim + (vx - 1)];
                    short dW1 = _vertDist[(sz + 1) * SubVertDim + (vx - 1)];
                    short dE0 = _vertDist[sz * SubVertDim + (vx + 1)];
                    short dE1 = _vertDist[(sz + 1) * SubVertDim + (vx + 1)];
                    bool westLower = dW0 < dA || dW1 < dB;
                    bool eastLower = dE0 < dA || dE1 < dB;
                    bool westNotHigher = dW0 <= dA && dW1 <= dB;
                    bool eastNotHigher = dE0 <= dA && dE1 <= dB;
                    if (westLower && eastLower && westNotHigher && eastNotHigher)
                    {
                        _ridgeVertMask[sz * SubVertDim + vx] = 1;
                    }
                }
            }

            // Yatay mahya kosularini birlestir
            for (int vz = 1; vz < SubDim; vz++)
            {
                int sx = 0;
                while (sx < SubDim)
                {
                    if (_ridgeHorizMask[vz * SubDim + sx] == 0) { sx++; continue; }
                    short d = _vertDist[vz * SubVertDim + sx];
                    int start = sx;
                    sx++;
                    while (sx < SubDim && _ridgeHorizMask[vz * SubDim + sx] != 0 && _vertDist[vz * SubVertDim + sx] == d)
                    {
                        sx++;
                    }

                    Vector2 a2 = SubVertToLocalXZ(graph, start, vz);
                    Vector2 b2 = SubVertToLocalXZ(graph, sx, vz);
                    float y = eaveY + d * HalfStepM * tanP;
                    int id = outResult.Ridges.Count;
                    outResult.Ridges.Add(new RoofRidgeSpec
                    {
                        RidgeId = id,
                        StartLocal = new Vector3(a2.X, y, a2.Y),
                        EndLocal = new Vector3(b2.X, y, b2.Y),
                        DiameterM = CanonicalCarpentrySpec.RidgeBeamDiameterM,
                        LengthM = Vector2.Distance(a2, b2),
                        SupportKingPostIdA = -1,
                        SupportKingPostIdB = -1
                    });
                }
            }

            // Dikey mahya kosularini birlestir
            for (int vx = 1; vx < SubDim; vx++)
            {
                int sz = 0;
                while (sz < SubDim)
                {
                    if (_ridgeVertMask[sz * SubVertDim + vx] == 0) { sz++; continue; }
                    short d = _vertDist[sz * SubVertDim + vx];
                    int start = sz;
                    sz++;
                    while (sz < SubDim && _ridgeVertMask[sz * SubVertDim + vx] != 0 && _vertDist[sz * SubVertDim + vx] == d)
                    {
                        sz++;
                    }

                    Vector2 a2 = SubVertToLocalXZ(graph, vx, start);
                    Vector2 b2 = SubVertToLocalXZ(graph, vx, sz);
                    float y = eaveY + d * HalfStepM * tanP;
                    int id = outResult.Ridges.Count;
                    outResult.Ridges.Add(new RoofRidgeSpec
                    {
                        RidgeId = id,
                        StartLocal = new Vector3(a2.X, y, a2.Y),
                        EndLocal = new Vector3(b2.X, y, b2.Y),
                        DiameterM = CanonicalCarpentrySpec.RidgeBeamDiameterM,
                        LengthM = Vector2.Distance(a2, b2),
                        SupportKingPostIdA = -1,
                        SupportKingPostIdB = -1
                    });
                }
            }
        }

        // ==================== ADIM 5: KALKAN BABALARI & KIRPILMIS KALKAN KUTUKLERI ====================

        private void EmitGablesAndLinkRidges(
            ModularBuildingPlanGraph graph,
            int topStory,
            float eaveY,
            float cosP,
            float tanP,
            ModularRoofFramingResult outResult)
        {
            float logDiam = CanonicalCarpentrySpec.WallLogDiameterM;
            float logRadius = logDiam * 0.5f;
            float rafterDiam = CanonicalCarpentrySpec.RafterDiameterM;
            float ridgeDiam = CanonicalCarpentrySpec.RidgeBeamDiameterM;
            float coursePitch = CanonicalCarpentrySpec.WallCoursePitchM;

            for (int r = 0; r < _runCount; r++)
            {
                if (!_runs[r].IsGableEnd) continue;

                int s0 = _runs[r].StartCoord * 2;
                int s1 = _runs[r].EndCoord * 2;
                int line = _runs[r].LineCoord * 2;
                int midSub = (s0 + s1) / 2;

                short peakDist = _runs[r].Dir4 <= 1
                    ? _vertDist[line * SubVertDim + midSub]
                    : _vertDist[midSub * SubVertDim + line];
                if (peakDist <= 0 || peakDist >= short.MaxValue / 2) continue;

                Vector2 apexXZ = _runs[r].Dir4 <= 1
                    ? SubVertToLocalXZ(graph, midSub, line)
                    : SubVertToLocalXZ(graph, line, midSub);

                // Sifir havada kalkan dikmesi garantisi (EG-2 kok duzeltmesi):
                // Yalnizca gercek bir ust kat dis WallBay ekseni ustundeyse GableKingPost ekle!
                int supportBayId = FindSupportingTopWallBayId(graph, topStory, apexXZ);
                if (supportBayId < 0)
                {
                    continue;
                }

                float peakY = eaveY + peakDist * HalfStepM * tanP;
                int kingId = outResult.GableKingPosts.Count;
                outResult.GableKingPosts.Add(new GableKingPostSpec
                {
                    KingPostId = kingId,
                    PositionLocalXZ = apexXZ,
                    BaseY = eaveY,
                    TopY = peakY,
                    DiameterM = 0.24f,
                    SupportWallBayId = supportBayId,
                    IsGrounded = false
                });

                // Dokundugu mahya ucuna bagla
                for (int ri = 0; ri < outResult.Ridges.Count; ri++)
                {
                    RoofRidgeSpec ridge = outResult.Ridges[ri];
                    Vector2 rStart = new Vector2(ridge.StartLocal.X, ridge.StartLocal.Z);
                    Vector2 rEnd = new Vector2(ridge.EndLocal.X, ridge.EndLocal.Z);
                    if (Vector2.DistanceSquared(rStart, apexXZ) <= 0.04f)
                    {
                        ridge.SupportKingPostIdA = kingId;
                        outResult.Ridges[ri] = ridge;
                    }
                    else if (Vector2.DistanceSquared(rEnd, apexXZ) <= 0.04f)
                    {
                        ridge.SupportKingPostIdB = kingId;
                        outResult.Ridges[ri] = ridge;
                    }
                }

                // Mertek altina tam kirpilmis ucgen kalkan kutukleri (UnifiedSettlementStructureSpawner #L1444-1460 ile birebir!)
                float gableSpanM = (_runs[r].EndCoord - _runs[r].StartCoord) * CellM;
                float sheathingBottomAtRidgeY = peakY + (rafterDiam * 0.5f) / cosP;
                float maxGableCenterY = peakY - ridgeDiam * 0.5f - 0.015f - logRadius;
                bool alongX = _runs[r].Dir4 <= 1;
                Quaternion logRot = alongX
                    ? Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI * 0.5f)
                    : Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI * 0.5f);

                int courseIdx = 0;
                for (float gy = eaveY + 0.18f; gy <= maxGableCenterY; gy += coursePitch)
                {
                    float yTop = gy + logRadius;
                    float maxHalfLen = (sheathingBottomAtRidgeY - 0.015f - yTop) / tanP;
                    float gableLen = MathF.Min(gableSpanM - 0.08f, maxHalfLen * 2.0f);
                    if (gableLen < 0.45f) break;

                    // Analitik tasma kontrolu
                    float endOff = gableLen * 0.5f;
                    float allowedTopY = sheathingBottomAtRidgeY - endOff * tanP - 0.015f;
                    if (yTop > allowedTopY + 1e-3f)
                    {
                        outResult.GableClipCount++;
                    }

                    outResult.GableTriangleLogs.Add(new GableTriangleLogSpec
                    {
                        LogId = outResult.GableTriangleLogs.Count,
                        WallBayId = supportBayId,
                        CenterLocal = new Vector3(apexXZ.X, gy, apexXZ.Y),
                        RotationLocal = logRot,
                        LengthM = gableLen,
                        DiameterM = logDiam,
                        CourseIndex = courseIdx++
                    });
                }
            }
        }

        // ==================== ADIM 6: DUZLEMSEL YUZEY PARCALARI + 45 DEG HIP/VALLEY MERTEKLER ====================

        private void ExtractSlopePiecesAndDiagonalRafters(
            ModularBuildingPlanGraph graph,
            int topStory,
            float eaveY,
            float tanP,
            ModularRoofFramingResult outResult)
        {
            _planeCount = 0;
            _rawPieceCount = 0;
            _diagSegCount = 0;

            for (int sz = 0; sz < SubDim; sz++)
            {
                for (int sx = 0; sx < SubDim; sx++)
                {
                    // Pahli hucreler (subFlag == 2) kendi ozel duzlemsel pah yuzeyinde cozulur
                    if (_subOcc[sz * SubDim + sx] != 1) continue;

                    short d00 = _vertDist[sz * SubVertDim + sx];
                    short d10 = _vertDist[sz * SubVertDim + (sx + 1)];
                    short d01 = _vertDist[(sz + 1) * SubVertDim + sx];
                    short d11 = _vertDist[(sz + 1) * SubVertDim + (sx + 1)];

                    short m = d00;
                    if (d10 < m) m = d10;
                    if (d01 < m) m = d01;
                    if (d11 < m) m = d11;

                    int hi = (d00 > m ? 1 : 0) | (d10 > m ? 2 : 0) | (d11 > m ? 4 : 0) | (d01 > m ? 8 : 0);

                    byte chLeftX = (sx > 0 && _subOcc[sz * SubDim + (sx - 1)] == 2) ? (byte)1 : (byte)0;
                    byte chRightX = (sx + 1 < SubDim && _subOcc[sz * SubDim + (sx + 1)] == 2) ? (byte)1 : (byte)0;
                    byte chLeftZ = (sz > 0 && _subOcc[(sz - 1) * SubDim + sx] == 2) ? (byte)1 : (byte)0;
                    byte chRightZ = (sz + 1 < SubDim && _subOcc[(sz + 1) * SubDim + sx] == 2) ? (byte)1 : (byte)0;

                    switch (hi)
                    {
                        // --- 4 Saf Kardinal Egim ---
                        case 12: // 1100: South-facing (+Z up), u=sx, r=m
                            AddSlopePiece(0, sz - m, sx, m, ClipNone, chLeftX, chRightX);
                            break;
                        case 3: // 0011: North-facing (-Z up), u=sx, r=m
                            AddSlopePiece(1, (sz + 1) + m, sx, m, ClipNone, chLeftX, chRightX);
                            break;
                        case 6: // 0110: West-facing (+X up), u=sz, r=m
                            AddSlopePiece(2, sx - m, sz, m, ClipNone, chLeftZ, chRightZ);
                            break;
                        case 9: // 1001: East-facing (-X up), u=sz, r=m
                            AddSlopePiece(3, (sx + 1) + m, sz, m, ClipNone, chLeftZ, chRightZ);
                            break;

                        // --- 4 Disbukey Hip (45 deg Sirt) ---
                        case 4: // 0100: d11=m+1, Hip (sx,sz)->(sx+1,sz+1)
                            AddSlopePiece(0, sz - m, sx, m, ClipLeftHip, 0, chRightX);
                            AddSlopePiece(2, sx - m, sz, m, ClipLeftHip, 0, chRightZ);
                            AddDiagSeg(sx, sz, sx + 1, sz + 1, m, (short)(m + 1), RoofRafterRole.Hip);
                            break;
                        case 8: // 1000: d01=m+1, Hip (sx+1,sz)->(sx,sz+1)
                            AddSlopePiece(0, sz - m, sx, m, ClipRightHip, chLeftX, 0);
                            AddSlopePiece(3, (sx + 1) + m, sz, m, ClipLeftHip, 0, chRightZ);
                            AddDiagSeg(sx + 1, sz, sx, sz + 1, m, (short)(m + 1), RoofRafterRole.Hip);
                            break;
                        case 2: // 0010: d10=m+1, Hip (sx,sz+1)->(sx+1,sz)
                            AddSlopePiece(1, (sz + 1) + m, sx, m, ClipLeftHip, 0, chRightX);
                            AddSlopePiece(2, sx - m, sz, m, ClipRightHip, chLeftZ, 0);
                            AddDiagSeg(sx, sz + 1, sx + 1, sz, m, (short)(m + 1), RoofRafterRole.Hip);
                            break;
                        case 1: // 0001: d00=m+1, Hip (sx+1,sz+1)->(sx,sz)
                            AddSlopePiece(1, (sz + 1) + m, sx, m, ClipRightHip, chLeftX, 0);
                            AddSlopePiece(3, (sx + 1) + m, sz, m, ClipRightHip, chLeftZ, 0);
                            AddDiagSeg(sx + 1, sz + 1, sx, sz, m, (short)(m + 1), RoofRafterRole.Hip);
                            break;

                        // --- 4 Icbukey Valley (45 deg Vadi) ---
                        case 11: // 1011: d11=m low, Valley (sx+1,sz+1)->(sx,sz)
                            AddSlopePiece(1, (sz + 1) + m, sx, m, ClipLeftValley, 0, chRightX);
                            AddSlopePiece(3, (sx + 1) + m, sz, m, ClipLeftValley, 0, chRightZ);
                            AddDiagSeg(sx + 1, sz + 1, sx, sz, m, (short)(m + 1), RoofRafterRole.Valley);
                            break;
                        case 7: // 0111: d01=m low, Valley (sx,sz+1)->(sx+1,sz)
                            AddSlopePiece(1, (sz + 1) + m, sx, m, ClipRightValley, chLeftX, 0);
                            AddSlopePiece(2, sx - m, sz, m, ClipLeftValley, 0, chRightZ);
                            AddDiagSeg(sx, sz + 1, sx + 1, sz, m, (short)(m + 1), RoofRafterRole.Valley);
                            break;
                        case 13: // 1101: d10=m low, Valley (sx+1,sz)->(sx,sz+1)
                            AddSlopePiece(0, sz - m, sx, m, ClipLeftValley, 0, chRightX);
                            AddSlopePiece(3, (sx + 1) + m, sz, m, ClipRightValley, chLeftZ, 0);
                            AddDiagSeg(sx + 1, sz, sx, sz + 1, m, (short)(m + 1), RoofRafterRole.Valley);
                            break;
                        case 14: // 1110: d00=m low, Valley (sx,sz)->(sx+1,sz+1)
                            AddSlopePiece(0, sz - m, sx, m, ClipRightValley, chLeftX, 0);
                            AddSlopePiece(2, sx - m, sz, m, ClipRightValley, chLeftZ, 0);
                            AddDiagSeg(sx, sz, sx + 1, sz + 1, m, (short)(m + 1), RoofRafterRole.Valley);
                            break;

                        default:
                            // Eger uc bir satranc-tahtasi eyeri olusursa guvenli bolunme
                            if (hi == 5 || hi == 10)
                            {
                                AddSlopePiece(0, sz - m, sx, m, ClipLeftHip, 0, chRightX);
                                AddSlopePiece(2, sx - m, sz, m, ClipLeftHip, 0, chRightZ);
                            }
                            break;
                    }
                }
            }

            // Bitisik es-dogrultulu 45 deg Hip & Valley segmentlerini tam boy diyagonal merteklere birlestir
            MergeAndEmitDiagonalRafters(graph, topStory, eaveY, tanP, outResult);
        }

        private void AddSlopePiece(
            byte dir4, int eaveLineSub, int uSub, int rSub, byte clipKind,
            byte touchesChamferLeft, byte touchesChamferRight)
        {
            int pIdx = FindOrCreatePlaneBucket(dir4, eaveLineSub);
            if (pIdx < 0 || _rawPieceCount >= MaxRawPieces) return;

            SlopePlaneBucket b = _planes[pIdx];
            if (uSub < b.MinUSub) b.MinUSub = uSub;
            if (uSub + 1 > b.MaxUSub) b.MaxUSub = uSub + 1;
            if (rSub + 1 > b.MaxRSub) b.MaxRSub = rSub + 1;
            if (clipKind == ClipLeftHip || clipKind == ClipLeftValley) b.LeftClip45 = true;
            if (clipKind == ClipRightHip || clipKind == ClipRightValley) b.RightClip45 = true;
            _planes[pIdx] = b;

            _rawPieces[_rawPieceCount++] = new SubSlopePiece
            {
                PlaneIndex = pIdx,
                USub = (short)uSub,
                RSub = (short)rSub,
                ClipKind = clipKind,
                TouchesChamferLeft = touchesChamferLeft,
                TouchesChamferRight = touchesChamferRight
            };
        }

        private int FindOrCreatePlaneBucket(byte dir4, int eaveLineSub)
        {
            for (int i = 0; i < _planeCount; i++)
            {
                if (_planes[i].Dir4 == dir4 && _planes[i].EaveLineSub == eaveLineSub)
                    return i;
            }
            if (_planeCount >= MaxSlopePlanes) return -1;
            int idx = _planeCount++;
            _planes[idx] = new SlopePlaneBucket
            {
                Dir4 = dir4,
                EaveLineSub = eaveLineSub,
                MinUSub = SubDim,
                MaxUSub = 0,
                MaxRSub = 0,
                LeftClip45 = false,
                RightClip45 = false,
                FacetId = -1,
                LinkedRidgeId = -1,
                LinkedPlateBayId = -1
            };
            return idx;
        }

        private void AddDiagSeg(int vx0, int vz0, int vx1, int vz1, short d0, short d1, RoofRafterRole role)
        {
            if (_diagSegCount >= MaxDiagSegs) return;
            _diagSegs[_diagSegCount++] = new DiagSeg
            {
                Vx0 = (short)vx0,
                Vz0 = (short)vz0,
                Vx1 = (short)vx1,
                Vz1 = (short)vz1,
                D0 = d0,
                D1 = d1,
                Role = role
            };
        }

        private void MergeAndEmitDiagonalRafters(
            ModularBuildingPlanGraph graph,
            int topStory,
            float eaveY,
            float tanP,
            ModularRoofFramingResult outResult)
        {
            Array.Clear(_diagUsed, 0, _diagSegCount);

            for (int i = 0; i < _diagSegCount; i++)
            {
                if (_diagUsed[i] != 0) continue;
                DiagSeg seed = _diagSegs[i];
                _diagUsed[i] = 1;

                int dx = seed.Vx1 - seed.Vx0; // +1 veya -1
                int dz = seed.Vz1 - seed.Vz0; // +1 veya -1

                int startX = seed.Vx0, startZ = seed.Vz0, startD = seed.D0;
                int endX = seed.Vx1, endZ = seed.Vz1, endD = seed.D1;

                // Geriye uzat (asagi dogru)
                bool extended = true;
                while (extended)
                {
                    extended = false;
                    for (int j = 0; j < _diagSegCount; j++)
                    {
                        if (_diagUsed[j] != 0) continue;
                        DiagSeg c = _diagSegs[j];
                        if (c.Role != seed.Role) continue;
                        if (c.Vx1 == startX && c.Vz1 == startZ && (c.Vx1 - c.Vx0) == dx && (c.Vz1 - c.Vz0) == dz)
                        {
                            _diagUsed[j] = 1;
                            startX = c.Vx0; startZ = c.Vz0; startD = c.D0;
                            extended = true;
                        }
                    }
                }

                // Ileriye uzat (yukari dogru)
                extended = true;
                while (extended)
                {
                    extended = false;
                    for (int j = 0; j < _diagSegCount; j++)
                    {
                        if (_diagUsed[j] != 0) continue;
                        DiagSeg c = _diagSegs[j];
                        if (c.Role != seed.Role) continue;
                        if (c.Vx0 == endX && c.Vz0 == endZ && (c.Vx1 - c.Vx0) == dx && (c.Vz1 - c.Vz0) == dz)
                        {
                            _diagUsed[j] = 1;
                            endX = c.Vx1; endZ = c.Vz1; endD = c.D1;
                            extended = true;
                        }
                    }
                }

                Vector2 bot2 = SubVertToLocalXZ(graph, startX, startZ);
                Vector2 top2 = SubVertToLocalXZ(graph, endX, endZ);
                Vector3 bot3 = new Vector3(bot2.X, eaveY + startD * HalfStepM * tanP, bot2.Y);
                Vector3 top3 = new Vector3(top2.X, eaveY + endD * HalfStepM * tanP, top2.Y);

                int plateBayId = FindSupportingTopWallBayId(graph, topStory, bot2);
                int ridgeId = FindNearestRidgeId(outResult, top3);

                outResult.Rafters.Add(new RoofRafterSpec
                {
                    RafterId = outResult.Rafters.Count,
                    FacetId = -1,
                    Role = seed.Role,
                    BottomLocal = bot3,
                    TopLocal = top3,
                    DiameterM = CanonicalCarpentrySpec.RafterDiameterM,
                    SupportPlateBayId = plateBayId,
                    SupportRidgeOrDiagId = ridgeId
                });

                if (seed.Role == RoofRafterRole.Valley) outResult.ValleyRafterCount++;
                else if (seed.Role == RoofRafterRole.Hip) outResult.HipRafterCount++;
            }
        }

        // ==================== ADIM 7: KARDINAL YUZEYLER, MERTEKLER & 0.24m TAHTALAR ====================

        private void EmitCardinalFacetsRaftersAndPlanks(
            ModularBuildingPlanGraph graph,
            int topStory,
            float eaveY,
            float cosP,
            float sinP,
            float tanP,
            ModularRoofFramingResult outResult)
        {
            float rafterDiam = CanonicalCarpentrySpec.RafterDiameterM;
            float plankThick = CanonicalCarpentrySpec.PlankThicknessM;
            float plankWidth = CanonicalCarpentrySpec.PlankWidthM;
            float rowPitch = CanonicalCarpentrySpec.RoofRowPitchM;
            float bayGap = CanonicalCarpentrySpec.RoofBaySeamGapM;
            float sheathingLift = rafterDiam * 0.5f + plankThick * 0.5f;

            // 3B OBB ayirma duzlemi guvenlik paylari (vadi icinde normal yatay kaymasi + 18mm kanal)
            float valleyInsetM = (rafterDiam * 0.5f + plankThick) * sinP + 0.018f;
            float hipInsetM = 0.025f;
            float chamferInsetM = 0.025f;

            for (int pIdx = 0; pIdx < _planeCount; pIdx++)
            {
                SlopePlaneBucket plane = _planes[pIdx];
                if (plane.MaxUSub <= plane.MinUSub || plane.MaxRSub <= 0) continue;

                GetPlaneBasis(plane.Dir4, cosP, sinP, out Vector3 eaveDir, out Vector3 upSlope, out Vector3 slopeNormal);
                Quaternion plankRot = CreateBasisRotation(eaveDir, slopeNormal, Vector3.Cross(eaveDir, slopeNormal));

                float eaveCoordM = SubCoordToAxisM(graph, plane.Dir4 <= 1 ? false : true, plane.EaveLineSub);
                float uOriginM = SubCoordToAxisM(graph, plane.Dir4 <= 1 ? true : false, plane.MinUSub);
                float eaveLenM = (plane.MaxUSub - plane.MinUSub) * HalfStepM;
                float slopeRunM = plane.MaxRSub * HalfStepM;
                float slopeSpanLen = slopeRunM / cosP;

                Vector3 eaveOrigin = PlaneURToLocal3D(plane.Dir4, eaveCoordM, uOriginM, 0f, eaveY, tanP);
                Vector3 ridgeSample = PlaneURToLocal3D(plane.Dir4, eaveCoordM, uOriginM + eaveLenM * 0.5f, slopeRunM, eaveY, tanP);
                int linkedRidgeId = FindNearestRidgeId(outResult, ridgeSample);
                Vector2 eaveMid2 = new Vector2(eaveOrigin.X + eaveDir.X * eaveLenM * 0.5f, eaveOrigin.Z + eaveDir.Z * eaveLenM * 0.5f);
                int linkedPlateBayId = FindSupportingTopWallBayId(graph, topStory, eaveMid2);

                int facetId = outResult.Facets.Count;
                plane.FacetId = facetId;
                plane.LinkedRidgeId = linkedRidgeId;
                plane.LinkedPlateBayId = linkedPlateBayId;
                _planes[pIdx] = plane;

                outResult.Facets.Add(new RoofFacetSpec
                {
                    FacetId = facetId,
                    EaveOriginLocal = eaveOrigin,
                    EaveDirLocal = eaveDir,
                    UpSlopeDirLocal = upSlope,
                    SlopeNormalLocal = slopeNormal,
                    EaveLengthM = eaveLenM,
                    SlopeRunM = slopeRunM,
                    LeftClip45 = plane.LeftClip45,
                    RightClip45 = plane.RightClip45,
                    LinkedRidgeId = linkedRidgeId,
                    LinkedWallPlateBayId = linkedPlateBayId
                });

                // A) 1.60m izgarasinda (ve <= 1.80m uc istasyonlarinda) Common & Jack mertekleri uret
                int stationCount = EmitFacetRafters(
                    graph, topStory, pIdx, in plane, eaveCoordM, eaveY, tanP, outResult);

                // B) 0.246m egim satirlariyla asagidan mahyaya yuruyup tekil 0.24m x 0.045m tahtalar uret
                for (int row = 0; ; row++)
                {
                    float sStart = row * rowPitch;
                    float remain = slopeSpanLen - sStart;
                    if (remain < 0.04f) break;

                    float rowW = remain >= plankWidth ? plankWidth : remain;
                    float sCenter = sStart + rowW * 0.5f;
                    bool isTopRow = (slopeSpanLen - (sStart + rowPitch)) < 0.04f;

                    float runLowM = sStart * cosP;
                    float runHighM = (sStart + rowW) * cosP;
                    float runMidM = sCenter * cosP;

                    int segCount = ComputeClippedRowIntervalsU(
                        graph, pIdx, plane.Dir4 <= 1, runLowM, runHighM,
                        valleyInsetM, hipInsetM, chamferInsetM);

                    for (int si = 0; si < segCount; si++)
                    {
                        float segU0 = _segStartU[si];
                        float segU1 = _segEndU[si];
                        if (segU1 - segU0 < 0.14f) continue;

                        EmitBayClampedRowPlanks(
                            plane.Dir4, facetId, row, isTopRow,
                            eaveCoordM, runMidM, eaveY, tanP,
                            slopeNormal, sheathingLift, plankRot,
                            rowW, plankThick, bayGap,
                            segU0, segU1, stationCount, outResult);
                    }
                }
            }
        }

        private int EmitFacetRafters(
            ModularBuildingPlanGraph graph,
            int topStory,
            int planeIdx,
            in SlopePlaneBucket plane,
            float eaveCoordM,
            float eaveY,
            float tanP,
            ModularRoofFramingResult outResult)
        {
            bool uIsX = plane.Dir4 <= 1;
            int count = 0;

            // 1.60m tam izgaradaki (cift sub-koordinat) tum istasyonlari + sinir uclarini topla
            int startU = plane.MinUSub;
            int endU = plane.MaxUSub;

            for (int uSub = startU; uSub <= endU; uSub++)
            {
                bool isGridAxis = (uSub & 1) == 0;
                bool isBoundary = uSub == startU || uSub == endU;
                if (!isGridAxis && !isBoundary) continue;

                // Bu uSub hattindaki aktif [rMin, rMax] araligini bul
                if (!EvaluatePlaneRunRangeAtU(planeIdx, uSub, out float rMinSub, out float rMaxSub))
                    continue;
                if (rMaxSub - rMinSub < 0.25f) continue;

                float uM = SubCoordToAxisM(graph, uIsX, uSub);
                float rMinM = rMinSub * HalfStepM;
                float rMaxM = rMaxSub * HalfStepM;

                Vector3 bot = PlaneURToLocal3D(plane.Dir4, eaveCoordM, uM, rMinM, eaveY, tanP);
                Vector3 top = PlaneURToLocal3D(plane.Dir4, eaveCoordM, uM, rMaxM, eaveY, tanP);

                bool isJack = rMinSub > 0.05f || rMaxSub < plane.MaxRSub - 0.05f;
                int supportDiagOrRidge = isJack
                    ? FindNearestDiagonalRafterId(outResult, rMinSub > 0.05f ? bot : top)
                    : plane.LinkedRidgeId;
                if (supportDiagOrRidge < 0) supportDiagOrRidge = plane.LinkedRidgeId;

                int plateBayId = rMinSub <= 0.05f
                    ? FindSupportingTopWallBayId(graph, topStory, new Vector2(bot.X, bot.Z))
                    : plane.LinkedPlateBayId;

                int rafterId = outResult.Rafters.Count;
                outResult.Rafters.Add(new RoofRafterSpec
                {
                    RafterId = rafterId,
                    FacetId = plane.FacetId,
                    Role = isJack ? RoofRafterRole.Jack : RoofRafterRole.Common,
                    BottomLocal = bot,
                    TopLocal = top,
                    DiameterM = CanonicalCarpentrySpec.RafterDiameterM,
                    SupportPlateBayId = plateBayId,
                    SupportRidgeOrDiagId = supportDiagOrRidge
                });

                if (count < _rafterStationsU.Length)
                {
                    _rafterStationsU[count] = uM;
                    _rafterStationIds[count] = rafterId;
                    _rafterStationMinR[count] = rMinM;
                    _rafterStationMaxR[count] = rMaxM;
                    count++;
                }
            }

            return count;
        }

        private bool EvaluatePlaneRunRangeAtU(int planeIdx, int uSub, out float minR, out float maxR)
        {
            minR = float.MaxValue;
            maxR = float.MinValue;
            bool found = false;

            for (int i = 0; i < _rawPieceCount; i++)
            {
                SubSlopePiece p = _rawPieces[i];
                if (p.PlaneIndex != planeIdx) continue;

                // uSub ya bu parcanin sol kenari (p.USub) ya da sag kenari (p.USub + 1)
                if (uSub != p.USub && uSub != p.USub + 1) continue;

                bool atLeft = uSub == p.USub;
                float r0 = p.RSub;
                float r1 = p.RSub + 1f;

                switch (p.ClipKind)
                {
                    case ClipLeftHip: // u >= p.USub + frac => frac <= u - p.USub
                        if (atLeft) r1 = r0; // sadece r0 noktasinda deger (sifir boy)
                        break;
                    case ClipRightHip: // u <= p.USub + 1 - frac => frac <= p.USub + 1 - u
                        if (!atLeft) r1 = r0;
                        break;
                    case ClipLeftValley: // u >= p.USub + 1 - frac => frac >= p.USub + 1 - u
                        if (atLeft) r0 = r1;
                        break;
                    case ClipRightValley: // u <= p.USub + frac => frac >= u - p.USub
                        if (!atLeft) r0 = r1;
                        break;
                }

                if (r1 - r0 > 1e-3f)
                {
                    if (r0 < minR) minR = r0;
                    if (r1 > maxR) maxR = r1;
                    found = true;
                }
            }

            return found;
        }

        private int ComputeClippedRowIntervalsU(
            ModularBuildingPlanGraph graph,
            int planeIdx,
            bool uIsX,
            float runLowM,
            float runHighM,
            float valleyInsetM,
            float hipInsetM,
            float chamferInsetM)
        {
            Array.Clear(_colHasPiece, 0, SubDim);

            float rLowSub = runLowM / HalfStepM;
            float rHighSub = runHighM / HalfStepM;
            int rBandLow = System.Math.Clamp((int)MathF.Floor(rLowSub + 1e-4f), 0, SubDim - 1);
            int rBandHigh = System.Math.Clamp((int)MathF.Floor(rHighSub - 1e-4f), 0, SubDim - 1);
            if (rBandHigh < rBandLow) rBandHigh = rBandLow;

            // 1) Satirin kapsadigi alt-hucre satirlarinda her uSub sutununun guvenli [uMinM, uMaxM] kesisimini bul
            for (int i = 0; i < SubDim; i++)
            {
                _colUMin[i] = float.NegativeInfinity;
                _colUMax[i] = float.PositiveInfinity;
            }

            for (int rBand = rBandLow; rBand <= rBandHigh; rBand++)
            {
                float fLo = Clamp(rLowSub - rBand, 0f, 1f);
                float fHi = Clamp(rHighSub - rBand, 0f, 1f);

                for (int i = 0; i < _rawPieceCount; i++)
                {
                    SubSlopePiece p = _rawPieces[i];
                    if (p.PlaneIndex != planeIdx || p.RSub != rBand) continue;

                    float baseU = SubCoordToAxisM(graph, uIsX, p.USub);
                    float uLo = baseU;
                    float uHi = baseU + HalfStepM;
                    int col = p.USub;

                    switch (p.ClipKind)
                    {
                        case ClipLeftHip:
                            // En dar bound fHi'dedir (+ hipInsetM); komsu sutuna tasarsa oraya da aktar
                            uLo = baseU + fHi * HalfStepM + hipInsetM;
                            if (uLo > baseU + HalfStepM && col + 1 < SubDim && uLo > _colUMin[col + 1])
                                _colUMin[col + 1] = uLo;
                            break;
                        case ClipRightHip:
                            uHi = baseU + (1f - fHi) * HalfStepM - hipInsetM;
                            if (uHi < baseU && col > 0 && uHi < _colUMax[col - 1])
                                _colUMax[col - 1] = uHi;
                            break;
                        case ClipLeftValley:
                            // En dar bound fLo'dadir (+ valleyInsetM -> 3B OBB vadi ayirma garantisi!);
                            // vadi ucu komsu Full sutununa tastiginda guvenlik payini col+1'e de uygula!
                            uLo = baseU + (1f - fLo) * HalfStepM + valleyInsetM;
                            if (uLo > baseU + HalfStepM && col + 1 < SubDim && uLo > _colUMin[col + 1])
                                _colUMin[col + 1] = uLo;
                            break;
                        case ClipRightValley:
                            uHi = baseU + fLo * HalfStepM - valleyInsetM;
                            if (uHi < baseU && col > 0 && uHi < _colUMax[col - 1])
                                _colUMax[col - 1] = uHi;
                            break;
                    }

                    if (p.TouchesChamferLeft != 0) uLo = MathF.Max(uLo, baseU + chamferInsetM);
                    if (p.TouchesChamferRight != 0) uHi = MathF.Min(uHi, baseU + HalfStepM - chamferInsetM);

                    _colHasPiece[col] = 1;
                    if (uLo > _colUMin[col]) _colUMin[col] = uLo;
                    if (uHi < _colUMax[col]) _colUMax[col] = uHi;
                }
            }

            // Eger satir 2 rBand'a birden yayiliyorsa her iki rBand'da da aktif olmayan sutunu ele
            if (rBandHigh > rBandLow)
            {
                for (int col = 0; col < SubDim; col++)
                {
                    if (_colHasPiece[col] == 0) continue;
                    bool inLo = HasPieceInPlane(planeIdx, col, rBandLow);
                    bool inHi = HasPieceInPlane(planeIdx, col, rBandHigh);
                    if (!inLo || !inHi)
                    {
                        _colHasPiece[col] = 0;
                    }
                }
            }

            // 2) Bitisik sutunlari kesintisiz [segStartU, segEndU] araliklarina birlestir
            int segCount = 0;
            for (int col = 0; col < SubDim; col++)
            {
                if (_colHasPiece[col] == 0) continue;
                float u0 = _colUMin[col];
                float u1 = _colUMax[col];
                if (u1 <= u0 + 1e-3f) continue;

                if (segCount > 0 && MathF.Abs(u0 - _segEndU[segCount - 1]) <= 0.005f)
                {
                    _segEndU[segCount - 1] = u1;
                }
                else if (segCount < MaxIntervals)
                {
                    _segStartU[segCount] = u0;
                    _segEndU[segCount] = u1;
                    segCount++;
                }
            }

            return segCount;
        }

        private bool HasPieceInPlane(int planeIdx, int uSub, int rSub)
        {
            for (int i = 0; i < _rawPieceCount; i++)
            {
                SubSlopePiece p = _rawPieces[i];
                if (p.PlaneIndex == planeIdx && p.USub == uSub && p.RSub == rSub) return true;
            }
            return false;
        }

        private void EmitBayClampedRowPlanks(
            byte dir4,
            int facetId,
            int rowIndex,
            bool isTopRow,
            float eaveCoordM,
            float runMidM,
            float eaveY,
            float tanP,
            Vector3 slopeNormal,
            float sheathingLift,
            Quaternion plankRot,
            float rowW,
            float plankThick,
            float bayGap,
            float segU0,
            float segU1,
            int stationCount,
            ModularRoofFramingResult outResult)
        {
            // 1.60m mertek istasyonlarina gore [segU0, segU1] araligini bay'lere bol
            float curLeft = segU0;
            int leftRafterId = FindNearestStationRafterId(segU0, stationCount, outResult, facetId);

            for (int st = 0; st < stationCount; st++)
            {
                float uSt = _rafterStationsU[st];
                if (uSt <= curLeft + 0.14f) continue;
                if (uSt >= segU1 - 0.14f) break;

                int rightRafterId = _rafterStationIds[st];
                EmitSingleClampedPlank(
                    dir4, facetId, rowIndex, isTopRow,
                    eaveCoordM, runMidM, eaveY, tanP,
                    slopeNormal, sheathingLift, plankRot,
                    rowW, plankThick, bayGap,
                    curLeft, uSt, leftRafterId, rightRafterId, outResult);

                curLeft = uSt;
                leftRafterId = rightRafterId;
            }

            // Son bay [curLeft .. segU1] (eger 1.60m'den uzunsa 1.60m adimla bol)
            while (segU1 - curLeft > CellM + 0.14f)
            {
                float nextU = curLeft + CellM;
                int midRafterId = FindNearestStationRafterId(nextU, stationCount, outResult, facetId);
                EmitSingleClampedPlank(
                    dir4, facetId, rowIndex, isTopRow,
                    eaveCoordM, runMidM, eaveY, tanP,
                    slopeNormal, sheathingLift, plankRot,
                    rowW, plankThick, bayGap,
                    curLeft, nextU, leftRafterId, midRafterId, outResult);
                curLeft = nextU;
                leftRafterId = midRafterId;
            }

            if (segU1 - curLeft >= 0.14f)
            {
                int finalRightId = FindNearestStationRafterId(segU1, stationCount, outResult, facetId);
                EmitSingleClampedPlank(
                    dir4, facetId, rowIndex, isTopRow,
                    eaveCoordM, runMidM, eaveY, tanP,
                    slopeNormal, sheathingLift, plankRot,
                    rowW, plankThick, bayGap,
                    curLeft, segU1, leftRafterId, finalRightId, outResult);
            }
        }

        private static void EmitSingleClampedPlank(
            byte dir4,
            int facetId,
            int rowIndex,
            bool isTopRow,
            float eaveCoordM,
            float runMidM,
            float eaveY,
            float tanP,
            Vector3 slopeNormal,
            float sheathingLift,
            Quaternion plankRot,
            float rowW,
            float plankThick,
            float bayGap,
            float bayLeftU,
            float bayRightU,
            int leftRafterId,
            int rightRafterId,
            ModularRoofFramingResult outResult)
        {
            CanonicalCarpentrySpec.ComputeClampedBayPlankInterval(
                bayLeftU,
                bayRightU,
                isFirstBay: false,
                isLastBay: false,
                outerOverhangM: 0f,
                seamGapM: bayGap,
                out float centerU,
                out float lengthM,
                out _,
                out _);

            if (lengthM < 0.08f) return;

            Vector3 onPlane = PlaneURToLocal3D(dir4, eaveCoordM, centerU, runMidM, eaveY, tanP);
            Vector3 center = onPlane + slopeNormal * sheathingLift;

            outResult.Planks.Add(new RoofPlankSpec
            {
                PlankId = outResult.Planks.Count,
                FacetId = facetId,
                RowIndex = rowIndex,
                CenterLocal = center,
                RotationLocal = plankRot,
                WidthM = rowW,
                ThicknessM = plankThick,
                LengthM = lengthM,
                LeftRafterId = leftRafterId,
                RightRafterId = rightRafterId,
                IsTopRowAtRidge = isTopRow
            });
        }

        // ==================== ADIM 8: 45 DEG PAH KIRMA YUZEYLERI (CHAMFER BEVEL) ====================

        private void EmitChamferBevelFacets(
            ModularBuildingPlanGraph graph,
            int topStory,
            float eaveY,
            float cosP,
            float sinP,
            float tanP,
            ModularRoofFramingResult outResult)
        {
            float rafterDiam = CanonicalCarpentrySpec.RafterDiameterM;
            float plankThick = CanonicalCarpentrySpec.PlankThicknessM;
            float plankWidth = CanonicalCarpentrySpec.PlankWidthM;
            float rowPitch = CanonicalCarpentrySpec.RoofRowPitchM;
            float bayGap = CanonicalCarpentrySpec.RoofBaySeamGapM;
            float sheathingLift = rafterDiam * 0.5f + plankThick * 0.5f;

            for (int gz = 0; gz < GridDim; gz++)
            {
                for (int gx = 0; gx < GridDim; gx++)
                {
                    CornerChamferMask ch = _topChamfer[gz * GridDim + gx];
                    if (ch == CornerChamferMask.None) continue;

                    // Ucgen kirma pahi: EaveA, EaveB (y = eaveY) ve ic kose Apex (y = eaveY + dist * 0.80 * tanP)
                    int ax, az, bx, bz, px, pz;
                    switch (ch)
                    {
                        case CornerChamferMask.CutNorthEast:
                            ax = gx; az = gz + 1; bx = gx + 1; bz = gz; px = gx; pz = gz;
                            break;
                        case CornerChamferMask.CutNorthWest:
                            ax = gx; az = gz; bx = gx + 1; bz = gz + 1; px = gx + 1; pz = gz;
                            break;
                        case CornerChamferMask.CutSouthEast:
                            ax = gx; az = gz; bx = gx + 1; bz = gz + 1; px = gx; pz = gz + 1;
                            break;
                        default: // CutSouthWest
                            ax = gx + 1; az = gz; bx = gx; bz = gz + 1; px = gx + 1; pz = gz + 1;
                            break;
                    }

                    short apexDist = _vertDist[(pz * 2) * SubVertDim + (px * 2)];
                    if (apexDist <= 0 || apexDist >= short.MaxValue / 2) apexDist = 2;

                    Vector2 a2 = GridCellVertexToLocalXZ(graph, ax, az);
                    Vector2 b2 = GridCellVertexToLocalXZ(graph, bx, bz);
                    Vector2 p2 = GridCellVertexToLocalXZ(graph, px, pz);

                    Vector3 eaveA = new Vector3(a2.X, eaveY, a2.Y);
                    Vector3 eaveB = new Vector3(b2.X, eaveY, b2.Y);
                    Vector3 apex = new Vector3(p2.X, eaveY + apexDist * HalfStepM * tanP, p2.Y);

                    Vector3 eaveVec = eaveB - eaveA;
                    float eaveLen = eaveVec.Length();
                    Vector3 eaveDir = eaveVec / eaveLen;
                    Vector3 eaveMid = (eaveA + eaveB) * 0.5f;
                    Vector3 upVec = apex - eaveMid;
                    float slopeSpanLen = upVec.Length();
                    Vector3 upSlopeDir = upVec / slopeSpanLen;
                    Vector3 slopeNormal = Vector3.Normalize(Vector3.Cross(eaveDir, upSlopeDir));
                    if (slopeNormal.Y < 0f) slopeNormal = -slopeNormal;

                    Quaternion plankRot = CreateBasisRotation(eaveDir, slopeNormal, Vector3.Cross(eaveDir, slopeNormal));
                    int plateBayId = FindSupportingTopWallBayId(graph, topStory, (a2 + b2) * 0.5f);
                    int ridgeId = FindNearestRidgeId(outResult, apex);

                    int facetId = outResult.Facets.Count;
                    outResult.Facets.Add(new RoofFacetSpec
                    {
                        FacetId = facetId,
                        EaveOriginLocal = eaveA,
                        EaveDirLocal = eaveDir,
                        UpSlopeDirLocal = upSlopeDir,
                        SlopeNormalLocal = slopeNormal,
                        EaveLengthM = eaveLen,
                        SlopeRunM = Vector2.Distance((a2 + b2) * 0.5f, p2),
                        LeftClip45 = true,
                        RightClip45 = true,
                        LinkedRidgeId = ridgeId,
                        LinkedWallPlateBayId = plateBayId
                    });

                    // Iki kirma mertegi (Hip) + bir orta Jack mertegi
                    int hipLeftId = outResult.Rafters.Count;
                    outResult.Rafters.Add(new RoofRafterSpec
                    {
                        RafterId = hipLeftId,
                        FacetId = facetId,
                        Role = RoofRafterRole.Hip,
                        BottomLocal = eaveA,
                        TopLocal = apex,
                        DiameterM = rafterDiam,
                        SupportPlateBayId = plateBayId,
                        SupportRidgeOrDiagId = ridgeId
                    });
                    int hipRightId = outResult.Rafters.Count;
                    outResult.Rafters.Add(new RoofRafterSpec
                    {
                        RafterId = hipRightId,
                        FacetId = facetId,
                        Role = RoofRafterRole.Hip,
                        BottomLocal = eaveB,
                        TopLocal = apex,
                        DiameterM = rafterDiam,
                        SupportPlateBayId = plateBayId,
                        SupportRidgeOrDiagId = ridgeId
                    });
                    outResult.HipRafterCount += 2;

                    int centerJackId = outResult.Rafters.Count;
                    outResult.Rafters.Add(new RoofRafterSpec
                    {
                        RafterId = centerJackId,
                        FacetId = facetId,
                        Role = RoofRafterRole.Common,
                        BottomLocal = eaveMid,
                        TopLocal = apex,
                        DiameterM = rafterDiam,
                        SupportPlateBayId = plateBayId,
                        SupportRidgeOrDiagId = ridgeId
                    });

                    // Ucgen pah uzerinde 0.24m x 0.045m tahtalar (her iki kirma kenarindan 3B guvenli kirpma!)
                    float sideInset = (rafterDiam * 0.5f + plankThick) * 0.55f + 0.03f;
                    for (int row = 0; ; row++)
                    {
                        float sStart = row * rowPitch;
                        float remain = slopeSpanLen - sStart;
                        if (remain < 0.04f) break;
                        float rowW = remain >= plankWidth ? plankWidth : remain;
                        float sHigh = sStart + rowW;
                        float sMid = sStart + rowW * 0.5f;
                        bool isTopRow = (slopeSpanLen - (sStart + rowPitch)) < 0.04f;

                        // En dar genislik sHigh satirinin ust kenarindadir
                        float fracRemain = 1f - (sHigh / slopeSpanLen);
                        float rawLen = eaveLen * fracRemain - 2f * sideInset;
                        if (rawLen < 0.14f) break;

                        CanonicalCarpentrySpec.ComputeClampedBayPlankInterval(
                            -rawLen * 0.5f, rawLen * 0.5f,
                            false, false, 0f, bayGap,
                            out _, out float plankLen, out _, out _);
                        if (plankLen < 0.08f) break;

                        Vector3 center = eaveMid + upSlopeDir * sMid + slopeNormal * sheathingLift;
                        outResult.Planks.Add(new RoofPlankSpec
                        {
                            PlankId = outResult.Planks.Count,
                            FacetId = facetId,
                            RowIndex = row,
                            CenterLocal = center,
                            RotationLocal = plankRot,
                            WidthM = rowW,
                            ThicknessM = plankThick,
                            LengthM = plankLen,
                            LeftRafterId = hipLeftId,
                            RightRafterId = hipRightId,
                            IsTopRowAtRidge = isTopRow
                        });
                    }
                }
            }
        }

        // ==================== ADIM 9: MAHYA KAPAK TAHTALARI (RIDGE CAPS) ====================

        private void EmitRidgeCaps(
            ModularBuildingPlanGraph graph,
            float eaveY,
            float cosP,
            float sinP,
            float tanP,
            ModularRoofFramingResult outResult)
        {
            float rafterDiam = CanonicalCarpentrySpec.RafterDiameterM;
            float plankThick = CanonicalCarpentrySpec.PlankThicknessM;
            float capWidth = CanonicalCarpentrySpec.RidgeCapWidthM;
            float capGap = CanonicalCarpentrySpec.RidgeCapSeamGapM;
            float capYOffset = cosP * (rafterDiam * 0.5f + plankThick) + plankThick * 0.5f + 0.010f;
            float junctionTrimM = MathF.Max(capWidth * 0.5f + capGap, (rafterDiam * 0.5f + plankThick) * sinP + 0.06f);

            for (int r = 0; r < outResult.Ridges.Count; r++)
            {
                RoofRidgeSpec ridge = outResult.Ridges[r];
                if (ridge.LengthM < 0.25f) continue;

                Vector3 dir = Vector3.Normalize(ridge.EndLocal - ridge.StartLocal);
                bool startMeetsPerpOrHigher = HasPerpendicularRidgeAtPoint(outResult, r, ridge.StartLocal) ||
                                              MeetsHigherRoofSlopeBeyondEndpoint(graph, ridge.StartLocal, -dir, eaveY, tanP);
                bool endMeetsPerpOrHigher = HasPerpendicularRidgeAtPoint(outResult, r, ridge.EndLocal) ||
                                            MeetsHigherRoofSlopeBeyondEndpoint(graph, ridge.EndLocal, dir, eaveY, tanP);

                // Kavsakta (dik mahya veya yukselen ana cati yamaci) ucu iceri cek -> 0.000m 3B cakisma!
                float tStart = startMeetsPerpOrHigher ? junctionTrimM : 0f;
                float tEnd = endMeetsPerpOrHigher ? (ridge.LengthM - junctionTrimM) : ridge.LengthM;
                float usableLen = tEnd - tStart;
                if (usableLen < 0.14f) continue;

                Quaternion capRot = CreateBasisRotation(dir, Vector3.UnitY, Vector3.Cross(dir, Vector3.UnitY));
                int bays = System.Math.Max(1, (int)MathF.Ceiling(usableLen / CellM));
                float bayStep = usableLen / bays;

                for (int b = 0; b < bays; b++)
                {
                    float b0 = tStart + b * bayStep;
                    float b1 = tStart + (b + 1) * bayStep;
                    CanonicalCarpentrySpec.ComputeClampedBayPlankInterval(
                        b0, b1, false, false, 0f, capGap,
                        out float cAlong, out float segLen, out _, out _);
                    if (segLen < 0.08f) continue;

                    Vector3 capCenter = ridge.StartLocal + dir * cAlong + Vector3.UnitY * capYOffset;
                    FindTopRowPlanksForRidgeSegment(outResult, capCenter, dir, out int leftTopId, out int rightTopId);

                    outResult.RidgeCaps.Add(new RidgeCapSpec
                    {
                        CapId = outResult.RidgeCaps.Count,
                        RidgeId = ridge.RidgeId,
                        CenterLocal = capCenter,
                        RotationLocal = capRot,
                        LengthM = segLen,
                        WidthM = capWidth,
                        ThicknessM = plankThick,
                        LeftTopPlankId = leftTopId,
                        RightTopPlankId = rightTopId
                    });
                }
            }
        }

        private bool MeetsHigherRoofSlopeBeyondEndpoint(
            ModularBuildingPlanGraph graph,
            Vector3 endpointLocal,
            Vector3 outwardDir,
            float eaveY,
            float tanP)
        {
            int curDist = (int)MathF.Round((endpointLocal.Y - eaveY) / MathF.Max(1e-4f, HalfStepM * tanP));
            Vector3 probe = endpointLocal + outwardDir * HalfStepM;
            int vx = (int)MathF.Round((probe.X / CellM - graph.GridOriginX) * 2f);
            int vz = (int)MathF.Round((probe.Z / CellM - graph.GridOriginZ) * 2f);
            if ((uint)vx >= SubVertDim || (uint)vz >= SubVertDim) return false;
            int idx = vz * SubVertDim + vx;
            if (_vertOcc[idx] == 0) return false;
            short nextD = _vertDist[idx];
            return nextD > curDist && nextD < short.MaxValue / 2;
        }

        private static bool HasPerpendicularRidgeAtPoint(ModularRoofFramingResult res, int ridgeIdx, Vector3 pt)
        {
            RoofRidgeSpec self = res.Ridges[ridgeIdx];
            Vector3 selfDir = Vector3.Normalize(self.EndLocal - self.StartLocal);

            for (int i = 0; i < res.Ridges.Count; i++)
            {
                if (i == ridgeIdx) continue;
                RoofRidgeSpec other = res.Ridges[i];
                Vector3 otherDir = Vector3.Normalize(other.EndLocal - other.StartLocal);
                if (MathF.Abs(Vector3.Dot(selfDir, otherDir)) > 0.5f) continue;

                // Sadece onceligi dusuk olan (daha buyuk index veya daha kisa) mahya kirpilir
                bool otherHasPriority = other.LengthM > self.LengthM + 0.01f ||
                                        (MathF.Abs(other.LengthM - self.LengthM) <= 0.01f && i < ridgeIdx);
                if (!otherHasPriority) continue;

                if (DistancePointToSegmentSq(pt, other.StartLocal, other.EndLocal) <= 0.04f)
                    return true;
            }
            return false;
        }

        // ==================== FLAT TERRACE & SHED COZUCULERI ====================

        private void SolveFlatTerrace(
            ModularBuildingPlanGraph graph,
            int topStory,
            float eaveY,
            ModularRoofFramingResult outResult)
        {
            ComputeTopStoryLocalBounds(graph, out int minGx, out int maxGx, out int minGz, out int maxGz);
            if (maxGx < minGx) return;

            Vector2 origin2 = GridCellVertexToLocalXZ(graph, minGx, minGz);
            float spanX = (maxGx - minGx + 1) * CellM;
            float spanZ = (maxGz - minGz + 1) * CellM;
            int plateBayId = FindSupportingTopWallBayId(graph, topStory, origin2 + new Vector2(spanX * 0.5f, 0f));

            outResult.Facets.Add(new RoofFacetSpec
            {
                FacetId = 0,
                EaveOriginLocal = new Vector3(origin2.X, eaveY, origin2.Y),
                EaveDirLocal = Vector3.UnitX,
                UpSlopeDirLocal = Vector3.UnitZ,
                SlopeNormalLocal = Vector3.UnitY,
                EaveLengthM = spanX,
                SlopeRunM = spanZ,
                LeftClip45 = false,
                RightClip45 = false,
                LinkedRidgeId = -1,
                LinkedWallPlateBayId = plateBayId
            });

            EmitPlanarSingleSlopeFraming(
                graph, topStory, minGx, maxGx, minGz, maxGz,
                eaveY, pitchRad: 0f, riseAlongZ: true, outResult);
        }

        private void SolveShedRoof(
            ModularBuildingPlanGraph graph,
            int topStory,
            float eaveY,
            float shedPitchDeg,
            ModularRoofFramingResult outResult)
        {
            ComputeTopStoryLocalBounds(graph, out int minGx, out int maxGx, out int minGz, out int maxGz);
            if (maxGx < minGx) return;

            float pitchRad = shedPitchDeg * (MathF.PI / 180f);
            float cosP = MathF.Cos(pitchRad);
            float sinP = MathF.Sin(pitchRad);

            int cellsX = maxGx - minGx + 1;
            int cellsZ = maxGz - minGz + 1;
            bool riseAlongZ = cellsX >= cellsZ; // Kisa eksen boyunca yukselir -> makul yukseklik!

            Vector2 origin2 = GridCellVertexToLocalXZ(graph, minGx, minGz);
            float eaveLen = (riseAlongZ ? cellsX : cellsZ) * CellM;
            float slopeRun = (riseAlongZ ? cellsZ : cellsX) * CellM;

            Vector3 eaveDir = riseAlongZ ? Vector3.UnitX : Vector3.UnitZ;
            Vector3 upSlope = riseAlongZ ? new Vector3(0f, sinP, cosP) : new Vector3(cosP, sinP, 0f);
            Vector3 slopeNormal = riseAlongZ ? new Vector3(0f, cosP, -sinP) : new Vector3(-sinP, cosP, 0f);
            int plateBayId = FindSupportingTopWallBayId(graph, topStory, origin2 + new Vector2(eaveDir.X * eaveLen * 0.5f, eaveDir.Z * eaveLen * 0.5f));

            outResult.Facets.Add(new RoofFacetSpec
            {
                FacetId = 0,
                EaveOriginLocal = new Vector3(origin2.X, eaveY, origin2.Y),
                EaveDirLocal = eaveDir,
                UpSlopeDirLocal = upSlope,
                SlopeNormalLocal = slopeNormal,
                EaveLengthM = eaveLen,
                SlopeRunM = slopeRun,
                LeftClip45 = false,
                RightClip45 = false,
                LinkedRidgeId = -1,
                LinkedWallPlateBayId = plateBayId
            });

            EmitPlanarSingleSlopeFraming(
                graph, topStory, minGx, maxGx, minGz, maxGz,
                eaveY, pitchRad, riseAlongZ, outResult);
        }

        private void EmitPlanarSingleSlopeFraming(
            ModularBuildingPlanGraph graph,
            int topStory,
            int minGx,
            int maxGx,
            int minGz,
            int maxGz,
            float eaveY,
            float pitchRad,
            bool riseAlongZ,
            ModularRoofFramingResult outResult)
        {
            float cosP = MathF.Cos(pitchRad);
            float sinP = MathF.Sin(pitchRad);
            float tanP = MathF.Tan(pitchRad);

            float rafterDiam = CanonicalCarpentrySpec.RafterDiameterM;
            float plankThick = CanonicalCarpentrySpec.PlankThicknessM;
            float plankWidth = CanonicalCarpentrySpec.PlankWidthM;
            float rowPitch = CanonicalCarpentrySpec.RoofRowPitchM;
            float bayGap = CanonicalCarpentrySpec.RoofBaySeamGapM;
            float sheathingLift = rafterDiam * 0.5f + plankThick * 0.5f;

            Vector3 eaveDir = riseAlongZ ? Vector3.UnitX : Vector3.UnitZ;
            Vector3 slopeNormal = riseAlongZ ? new Vector3(0f, cosP, -sinP) : new Vector3(-sinP, cosP, 0f);
            Quaternion plankRot = CreateBasisRotation(eaveDir, slopeNormal, Vector3.Cross(eaveDir, slopeNormal));

            int uMin = riseAlongZ ? minGx : minGz;
            int uMax = riseAlongZ ? maxGx : maxGz;
            int rMin = riseAlongZ ? minGz : minGx;
            int rMax = riseAlongZ ? maxGz : maxGx;

            float rBaseM = (rMin + (riseAlongZ ? graph.GridOriginZ : graph.GridOriginX)) * CellM;
            float totalRunM = (rMax - rMin + 1) * CellM;
            float slopeSpanLen = totalRunM / cosP;

            // 1) Mertekler: 1.60m izgarada, dolu hucre araliklari boyunca kirpilmis (avlu bos!)
            int stationCount = 0;
            for (int uVert = uMin; uVert <= uMax + 1; uVert++)
            {
                float uM = (uVert + (riseAlongZ ? graph.GridOriginX : graph.GridOriginZ)) * CellM;
                int rCur = rMin;
                int firstRafterAtStation = -1;

                while (rCur <= rMax)
                {
                    bool occHere = IsRunVertexActiveForShed(uVert, rCur, riseAlongZ);
                    if (!occHere) { rCur++; continue; }
                    int segStart = rCur;
                    while (rCur <= rMax && IsRunVertexActiveForShed(uVert, rCur, riseAlongZ)) rCur++;
                    int segEnd = rCur;

                    float run0 = (segStart - rMin) * CellM;
                    float run1 = (segEnd - rMin) * CellM;
                    Vector3 bot = SingleSlopeLocal3D(riseAlongZ, uM, rBaseM + run0, eaveY + run0 * tanP);
                    Vector3 top = SingleSlopeLocal3D(riseAlongZ, uM, rBaseM + run1, eaveY + run1 * tanP);
                    int plateId = FindSupportingTopWallBayId(graph, topStory, new Vector2(bot.X, bot.Z));

                    int rId = outResult.Rafters.Count;
                    if (firstRafterAtStation < 0) firstRafterAtStation = rId;
                    outResult.Rafters.Add(new RoofRafterSpec
                    {
                        RafterId = rId,
                        FacetId = 0,
                        Role = RoofRafterRole.Common,
                        BottomLocal = bot,
                        TopLocal = top,
                        DiameterM = rafterDiam,
                        SupportPlateBayId = plateId,
                        SupportRidgeOrDiagId = -1
                    });
                }

                if (firstRafterAtStation >= 0 && stationCount < _rafterStationsU.Length)
                {
                    _rafterStationsU[stationCount] = uM;
                    _rafterStationIds[stationCount] = firstRafterAtStation;
                    stationCount++;
                }
            }

            // 2) 0.246m adimli tekil 0.24m x 0.045m tahtalar (her dolu hucre/pah sinirina kirpilmis)
            for (int row = 0; ; row++)
            {
                float sStart = row * rowPitch;
                float remain = slopeSpanLen - sStart;
                if (remain < 0.04f) break;
                float rowW = remain >= plankWidth ? plankWidth : remain;
                float sMid = sStart + rowW * 0.5f;
                bool isTopRow = (slopeSpanLen - (sStart + rowPitch)) < 0.04f;

                float runLoM = sStart * cosP;
                float runHiM = (sStart + rowW) * cosP;
                float runMidM = sMid * cosP;
                int rCellLo = System.Math.Clamp(rMin + (int)MathF.Floor((runLoM + 1e-4f) / CellM), rMin, rMax);
                int rCellHi = System.Math.Clamp(rMin + (int)MathF.Floor((runHiM - 1e-4f) / CellM), rMin, rMax);

                int uCell = uMin;
                while (uCell <= uMax)
                {
                    if (!IsCellValidForShedRow(uCell, rCellLo, rCellHi, riseAlongZ)) { uCell++; continue; }

                    float bayLeftM = (uCell + (riseAlongZ ? graph.GridOriginX : graph.GridOriginZ)) * CellM;
                    float bayRightM = bayLeftM + CellM;

                    // 45 deg pah hucresi ise satirin en dar u araligina kirp
                    ClipSingleCellForChamfer(
                        uCell, rCellLo, rCellHi, riseAlongZ,
                        runLoM, runHiM, rMin, ref bayLeftM, ref bayRightM);

                    if (bayRightM - bayLeftM >= 0.14f)
                    {
                        CanonicalCarpentrySpec.ComputeClampedBayPlankInterval(
                            bayLeftM, bayRightM, false, false, 0f, bayGap,
                            out float cU, out float lenM, out _, out _);

                        if (lenM >= 0.08f)
                        {
                            Vector3 onPlane = SingleSlopeLocal3D(riseAlongZ, cU, rBaseM + runMidM, eaveY + runMidM * tanP);
                            int lRaf = FindNearestStationRafterId(bayLeftM, stationCount, outResult, 0);
                            int rRaf = FindNearestStationRafterId(bayRightM, stationCount, outResult, 0);

                            outResult.Planks.Add(new RoofPlankSpec
                            {
                                PlankId = outResult.Planks.Count,
                                FacetId = 0,
                                RowIndex = row,
                                CenterLocal = onPlane + slopeNormal * sheathingLift,
                                RotationLocal = plankRot,
                                WidthM = rowW,
                                ThicknessM = plankThick,
                                LengthM = lenM,
                                LeftRafterId = lRaf,
                                RightRafterId = rRaf,
                                IsTopRowAtRidge = isTopRow
                            });
                        }
                    }

                    uCell++;
                }
            }
        }

        private bool IsRunVertexActiveForShed(int uVert, int rCell, bool riseAlongZ)
        {
            if (riseAlongZ)
            {
                return IsTopOcc(uVert - 1, rCell) || IsTopOcc(uVert, rCell);
            }
            return IsTopOcc(rCell, uVert - 1) || IsTopOcc(rCell, uVert);
        }

        private bool IsCellValidForShedRow(int uCell, int rCellLo, int rCellHi, bool riseAlongZ)
        {
            for (int r = rCellLo; r <= rCellHi; r++)
            {
                int gx = riseAlongZ ? uCell : r;
                int gz = riseAlongZ ? r : uCell;
                if (!IsTopOcc(gx, gz)) return false;
            }
            return true;
        }

        private void ClipSingleCellForChamfer(
            int uCell, int rCellLo, int rCellHi, bool riseAlongZ,
            float runLoM, float runHiM, int rMin, ref float uLoM, ref float uHiM)
        {
            for (int r = rCellLo; r <= rCellHi; r++)
            {
                int gx = riseAlongZ ? uCell : r;
                int gz = riseAlongZ ? r : uCell;
                CornerChamferMask ch = _topChamfer[gz * GridDim + gx];
                if (ch == CornerChamferMask.None) continue;

                float cellR0 = (r - rMin) * CellM;
                float fracLo = Clamp((runLoM - cellR0) / CellM, 0f, 1f);
                float fracHi = Clamp((runHiM - cellR0) / CellM, 0f, 1f);
                float cellU0 = uLoM;
                float cellU1 = uHiM;

                if (riseAlongZ)
                {
                    if (ch == CornerChamferMask.CutNorthEast) uHiM = MathF.Min(uHiM, cellU1 - fracHi * CellM);
                    else if (ch == CornerChamferMask.CutNorthWest) uLoM = MathF.Max(uLoM, cellU0 + fracHi * CellM);
                    else if (ch == CornerChamferMask.CutSouthEast) uHiM = MathF.Min(uHiM, cellU0 + fracLo * CellM);
                    else if (ch == CornerChamferMask.CutSouthWest) uLoM = MathF.Max(uLoM, cellU1 - fracLo * CellM);
                }
                else
                {
                    if (ch == CornerChamferMask.CutNorthEast) uHiM = MathF.Min(uHiM, cellU1 - fracHi * CellM);
                    else if (ch == CornerChamferMask.CutSouthEast) uLoM = MathF.Max(uLoM, cellU0 + fracHi * CellM);
                    else if (ch == CornerChamferMask.CutNorthWest) uHiM = MathF.Min(uHiM, cellU0 + fracLo * CellM);
                    else if (ch == CornerChamferMask.CutSouthWest) uLoM = MathF.Max(uLoM, cellU1 - fracLo * CellM);
                }
            }
        }

        // ==================== ADIM 10: 3B SAT OBB CAKISMA & DUZLEMSELLIK DENETIMI (0-GC) ====================

        private void RunFinalAudits(ModularRoofFramingResult result)
        {
            // 1) Duzlemsellik kontrolu (her tahtanin kendi yuzey duzleminden sapmasi < 1e-4m!)
            float maxPlaneDev = 0f;
            float sheathingLift = CanonicalCarpentrySpec.RafterDiameterM * 0.5f + CanonicalCarpentrySpec.PlankThicknessM * 0.5f;

            for (int i = 0; i < result.Planks.Count; i++)
            {
                RoofPlankSpec p = result.Planks[i];
                if ((uint)p.FacetId >= (uint)result.Facets.Count) continue;
                RoofFacetSpec f = result.Facets[p.FacetId];
                float signedDist = Vector3.Dot(p.CenterLocal - f.EaveOriginLocal, f.SlopeNormalLocal);
                float dev = MathF.Abs(signedDist - sheathingLift);
                if (dev > maxPlaneDev) maxPlaneDev = dev;
            }
            result.MaxPlaneDeviationM = maxPlaneDev;

            // 2) Havada kalkan dikmesi kontrolu
            int floatingGables = 0;
            for (int i = 0; i < result.GableKingPosts.Count; i++)
            {
                if (result.GableKingPosts[i].SupportWallBayId < 0 || result.GableKingPosts[i].IsGrounded)
                {
                    floatingGables++;
                }
            }
            result.FloatingGablePostCount = floatingGables;

            // 3) 3B OBB SAT cift-tarama (AABB on-eleme ile <0.1ms, 0-GC)
            result.MaxPlankOverlapM = AuditPlankOverlap3D(result);
        }

        public float AuditPlankOverlap3D(ModularRoofFramingResult result)
        {
            int n = result.Planks.Count;
            if (n < 2) return 0f;
            int cap = System.Math.Min(n, _auditAabbMin.Length);

            for (int i = 0; i < cap; i++)
            {
                ComputePlankAabb(result.Planks[i], out _auditAabbMin[i], out _auditAabbMax[i]);
            }

            float maxOverlap = 0f;
            for (int i = 0; i < cap; i++)
            {
                Vector3 minA = _auditAabbMin[i];
                Vector3 maxA = _auditAabbMax[i];
                RoofPlankSpec pA = result.Planks[i];

                for (int j = i + 1; j < cap; j++)
                {
                    Vector3 minB = _auditAabbMin[j];
                    Vector3 maxB = _auditAabbMax[j];
                    if (maxA.X <= minB.X || minA.X >= maxB.X ||
                        maxA.Y <= minB.Y || minA.Y >= maxB.Y ||
                        maxA.Z <= minB.Z || minA.Z >= maxB.Z)
                    {
                        continue;
                    }

                    float overlap = ComputePlankPairOverlap3D(in pA, result.Planks[j]);
                    if (overlap > maxOverlap) maxOverlap = overlap;
                }
            }

            return maxOverlap;
        }

        /// <summary>
        /// Tam 15-eksen 3B SAT OBB-vs-OBB nufuz derinligi (0.000f = sifir cakisma).
        /// </summary>
        public static float ComputePlankPairOverlap3D(in RoofPlankSpec a, in RoofPlankSpec b)
        {
            Vector3 ax = Vector3.Transform(Vector3.UnitX, a.RotationLocal);
            Vector3 ay = Vector3.Transform(Vector3.UnitY, a.RotationLocal);
            Vector3 az = Vector3.Transform(Vector3.UnitZ, a.RotationLocal);
            Vector3 bx = Vector3.Transform(Vector3.UnitX, b.RotationLocal);
            Vector3 by = Vector3.Transform(Vector3.UnitY, b.RotationLocal);
            Vector3 bz = Vector3.Transform(Vector3.UnitZ, b.RotationLocal);

            Vector3 ea = new Vector3(a.LengthM * 0.5f, a.ThicknessM * 0.5f, a.WidthM * 0.5f);
            Vector3 eb = new Vector3(b.LengthM * 0.5f, b.ThicknessM * 0.5f, b.WidthM * 0.5f);
            Vector3 d = b.CenterLocal - a.CenterLocal;

            float minPen = float.MaxValue;

            if (!TestSatAxis(ax, d, ax, ay, az, ea, bx, by, bz, eb, ref minPen)) return 0f;
            if (!TestSatAxis(ay, d, ax, ay, az, ea, bx, by, bz, eb, ref minPen)) return 0f;
            if (!TestSatAxis(az, d, ax, ay, az, ea, bx, by, bz, eb, ref minPen)) return 0f;
            if (!TestSatAxis(bx, d, ax, ay, az, ea, bx, by, bz, eb, ref minPen)) return 0f;
            if (!TestSatAxis(by, d, ax, ay, az, ea, bx, by, bz, eb, ref minPen)) return 0f;
            if (!TestSatAxis(bz, d, ax, ay, az, ea, bx, by, bz, eb, ref minPen)) return 0f;

            if (!TestSatCrossAxis(ax, bx, d, ax, ay, az, ea, bx, by, bz, eb, ref minPen)) return 0f;
            if (!TestSatCrossAxis(ax, by, d, ax, ay, az, ea, bx, by, bz, eb, ref minPen)) return 0f;
            if (!TestSatCrossAxis(ax, bz, d, ax, ay, az, ea, bx, by, bz, eb, ref minPen)) return 0f;
            if (!TestSatCrossAxis(ay, bx, d, ax, ay, az, ea, bx, by, bz, eb, ref minPen)) return 0f;
            if (!TestSatCrossAxis(ay, by, d, ax, ay, az, ea, bx, by, bz, eb, ref minPen)) return 0f;
            if (!TestSatCrossAxis(ay, bz, d, ax, ay, az, ea, bx, by, bz, eb, ref minPen)) return 0f;
            if (!TestSatCrossAxis(az, bx, d, ax, ay, az, ea, bx, by, bz, eb, ref minPen)) return 0f;
            if (!TestSatCrossAxis(az, by, d, ax, ay, az, ea, bx, by, bz, eb, ref minPen)) return 0f;
            if (!TestSatCrossAxis(az, bz, d, ax, ay, az, ea, bx, by, bz, eb, ref minPen)) return 0f;

            return minPen > 1e-5f ? minPen : 0f;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool TestSatCrossAxis(
            Vector3 u, Vector3 v, Vector3 d,
            Vector3 ax, Vector3 ay, Vector3 az, Vector3 ea,
            Vector3 bx, Vector3 by, Vector3 bz, Vector3 eb,
            ref float minPen)
        {
            Vector3 c = Vector3.Cross(u, v);
            float lenSq = c.LengthSquared();
            if (lenSq < 1e-6f) return true; // Paralel eksenler zaten yuz normallerinde test edildi
            return TestSatAxis(c / MathF.Sqrt(lenSq), d, ax, ay, az, ea, bx, by, bz, eb, ref minPen);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool TestSatAxis(
            Vector3 axis, Vector3 d,
            Vector3 ax, Vector3 ay, Vector3 az, Vector3 ea,
            Vector3 bx, Vector3 by, Vector3 bz, Vector3 eb,
            ref float minPen)
        {
            float dist = MathF.Abs(Vector3.Dot(d, axis));
            float rA = MathF.Abs(Vector3.Dot(ax, axis)) * ea.X +
                       MathF.Abs(Vector3.Dot(ay, axis)) * ea.Y +
                       MathF.Abs(Vector3.Dot(az, axis)) * ea.Z;
            float rB = MathF.Abs(Vector3.Dot(bx, axis)) * eb.X +
                       MathF.Abs(Vector3.Dot(by, axis)) * eb.Y +
                       MathF.Abs(Vector3.Dot(bz, axis)) * eb.Z;
            float pen = (rA + rB) - dist;
            if (pen <= 1e-5f) return false;
            if (pen < minPen) minPen = pen;
            return true;
        }

        private static void ComputePlankAabb(in RoofPlankSpec p, out Vector3 min, out Vector3 max)
        {
            Vector3 ax = Vector3.Transform(Vector3.UnitX, p.RotationLocal);
            Vector3 ay = Vector3.Transform(Vector3.UnitY, p.RotationLocal);
            Vector3 az = Vector3.Transform(Vector3.UnitZ, p.RotationLocal);
            float hx = p.LengthM * 0.5f;
            float hy = p.ThicknessM * 0.5f;
            float hz = p.WidthM * 0.5f;

            float ex = MathF.Abs(ax.X) * hx + MathF.Abs(ay.X) * hy + MathF.Abs(az.X) * hz;
            float ey = MathF.Abs(ax.Y) * hx + MathF.Abs(ay.Y) * hy + MathF.Abs(az.Y) * hz;
            float ez = MathF.Abs(ax.Z) * hx + MathF.Abs(ay.Z) * hy + MathF.Abs(az.Z) * hz;
            Vector3 ext = new Vector3(ex, ey, ez);
            min = p.CenterLocal - ext;
            max = p.CenterLocal + ext;
        }

        // ==================== KOORDINAT, MATEMATIK & ARAMA YARDIMCILARI ====================

        private void ComputeTopStoryLocalBounds(
            ModularBuildingPlanGraph graph,
            out int minGx, out int maxGx, out int minGz, out int maxGz)
        {
            minGx = GridDim; maxGx = -1; minGz = GridDim; maxGz = -1;
            for (int gz = 0; gz < GridDim; gz++)
            {
                for (int gx = 0; gx < GridDim; gx++)
                {
                    if (_topOcc[gz * GridDim + gx] == 0) continue;
                    if (gx < minGx) minGx = gx;
                    if (gx > maxGx) maxGx = gx;
                    if (gz < minGz) minGz = gz;
                    if (gz > maxGz) maxGz = gz;
                }
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static Vector2 GridCellVertexToLocalXZ(ModularBuildingPlanGraph graph, int vx, int vz)
            => new Vector2((vx + graph.GridOriginX) * CellM, (vz + graph.GridOriginZ) * CellM);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static Vector2 SubVertToLocalXZ(ModularBuildingPlanGraph graph, int subVx, int subVz)
            => new Vector2((subVx * 0.5f + graph.GridOriginX) * CellM, (subVz * 0.5f + graph.GridOriginZ) * CellM);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static float SubCoordToAxisM(ModularBuildingPlanGraph graph, bool isXAxis, int subCoord)
            => (subCoord * 0.5f + (isXAxis ? graph.GridOriginX : graph.GridOriginZ)) * CellM;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static Vector3 SingleSlopeLocal3D(bool riseAlongZ, float uM, float rM, float y)
            => riseAlongZ ? new Vector3(uM, y, rM) : new Vector3(rM, y, uM);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void GetPlaneBasis(byte dir4, float cosP, float sinP, out Vector3 eaveDir, out Vector3 upSlope, out Vector3 slopeNormal)
        {
            switch (dir4)
            {
                case 0: // South-facing, +Z up
                    eaveDir = Vector3.UnitX;
                    upSlope = new Vector3(0f, sinP, cosP);
                    slopeNormal = new Vector3(0f, cosP, -sinP);
                    break;
                case 1: // North-facing, -Z up
                    eaveDir = Vector3.UnitX;
                    upSlope = new Vector3(0f, sinP, -cosP);
                    slopeNormal = new Vector3(0f, cosP, sinP);
                    break;
                case 2: // West-facing, +X up
                    eaveDir = Vector3.UnitZ;
                    upSlope = new Vector3(cosP, sinP, 0f);
                    slopeNormal = new Vector3(-sinP, cosP, 0f);
                    break;
                default: // East-facing, -X up
                    eaveDir = Vector3.UnitZ;
                    upSlope = new Vector3(-cosP, sinP, 0f);
                    slopeNormal = new Vector3(sinP, cosP, 0f);
                    break;
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static Vector3 PlaneURToLocal3D(byte dir4, float eaveCoordM, float uM, float runM, float eaveY, float tanP)
        {
            float y = eaveY + runM * tanP;
            return dir4 switch
            {
                0 => new Vector3(uM, y, eaveCoordM + runM),
                1 => new Vector3(uM, y, eaveCoordM - runM),
                2 => new Vector3(eaveCoordM + runM, y, uM),
                _ => new Vector3(eaveCoordM - runM, y, uM)
            };
        }

        private static int FindSupportingTopWallBayId(ModularBuildingPlanGraph graph, int topStory, Vector2 localXZ)
        {
            int bestId = -1;
            float bestDistSq = 0.09f; // 0.30m tolerans

            for (int i = 0; i < graph.WallBays.Count; i++)
            {
                ModularWallBay bay = graph.WallBays[i];
                if (bay.StoryIndex != topStory) continue;
                if (bay.EdgeKind != ModularEdgeKind.Exterior && bay.EdgeKind != ModularEdgeKind.ChamferExterior45)
                    continue;

                float dSq = DistancePointToSegment2DSq(localXZ, bay.LocalA, bay.LocalB);
                if (dSq <= bestDistSq)
                {
                    bestDistSq = dSq;
                    bestId = bay.BayId;
                }
            }
            return bestId;
        }

        private static int FindNearestRidgeId(ModularRoofFramingResult res, Vector3 pt)
        {
            int bestId = -1;
            float bestDistSq = 4.0f;
            for (int i = 0; i < res.Ridges.Count; i++)
            {
                float dSq = DistancePointToSegmentSq(pt, res.Ridges[i].StartLocal, res.Ridges[i].EndLocal);
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    bestId = res.Ridges[i].RidgeId;
                }
            }
            return bestId;
        }

        private static int FindNearestDiagonalRafterId(ModularRoofFramingResult res, Vector3 pt)
        {
            int bestId = -1;
            float bestDistSq = 1.0f;
            for (int i = 0; i < res.Rafters.Count; i++)
            {
                RoofRafterSpec raf = res.Rafters[i];
                if (raf.Role != RoofRafterRole.Hip && raf.Role != RoofRafterRole.Valley) continue;
                float dSq = DistancePointToSegmentSq(pt, raf.BottomLocal, raf.TopLocal);
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    bestId = raf.RafterId;
                }
            }
            return bestId;
        }

        private int FindNearestStationRafterId(float targetU, int stationCount, ModularRoofFramingResult res, int facetId)
        {
            int bestId = -1;
            float bestDist = float.MaxValue;
            for (int i = 0; i < stationCount; i++)
            {
                float d = MathF.Abs(_rafterStationsU[i] - targetU);
                if (d < bestDist)
                {
                    bestDist = d;
                    bestId = _rafterStationIds[i];
                }
            }
            if (bestId >= 0) return bestId;
            for (int i = 0; i < res.Rafters.Count; i++)
            {
                if (res.Rafters[i].FacetId == facetId) return res.Rafters[i].RafterId;
            }
            return res.Rafters.Count > 0 ? res.Rafters[0].RafterId : -1;
        }

        private static void FindTopRowPlanksForRidgeSegment(
            ModularRoofFramingResult res,
            Vector3 capCenter,
            Vector3 ridgeDir,
            out int leftTopId,
            out int rightTopId)
        {
            leftTopId = -1;
            rightTopId = -1;
            float bestLeftSq = float.MaxValue;
            float bestRightSq = float.MaxValue;
            Vector3 sideAxis = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, ridgeDir));

            for (int i = 0; i < res.Planks.Count; i++)
            {
                RoofPlankSpec p = res.Planks[i];
                if (!p.IsTopRowAtRidge) continue;
                Vector3 diff = p.CenterLocal - capCenter;
                float dSq = diff.LengthSquared();
                if (dSq > 6.25f) continue;

                float side = Vector3.Dot(diff, sideAxis);
                if (side <= 0f)
                {
                    if (dSq < bestLeftSq) { bestLeftSq = dSq; leftTopId = p.PlankId; }
                }
                else
                {
                    if (dSq < bestRightSq) { bestRightSq = dSq; rightTopId = p.PlankId; }
                }
            }
        }

        private static bool IsPointOnOrthogonalSegment(Vector2 pt, Vector2 a, Vector2 b)
            => DistancePointToSegment2DSq(pt, a, b) <= 0.0025f;

        private static float DistancePointToSegment2DSq(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float lenSq = ab.LengthSquared();
            if (lenSq < 1e-6f) return Vector2.DistanceSquared(p, a);
            float t = Clamp(Vector2.Dot(p - a, ab) / lenSq, 0f, 1f);
            Vector2 proj = a + ab * t;
            return Vector2.DistanceSquared(p, proj);
        }

        private static float DistancePointToSegmentSq(Vector3 p, Vector3 a, Vector3 b)
        {
            Vector3 ab = b - a;
            float lenSq = ab.LengthSquared();
            if (lenSq < 1e-6f) return Vector3.DistanceSquared(p, a);
            float t = Clamp(Vector3.Dot(p - a, ab) / lenSq, 0f, 1f);
            Vector3 proj = a + ab * t;
            return Vector3.DistanceSquared(p, proj);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static float Clamp(float v, float min, float max) => v < min ? min : (v > max ? max : v);

        /// <summary>
        /// Sag-el ortonormal bazdan (X=rightX, Y=upY, Z=forwardZ) birim Quaternion uretir.
        /// Vector3.Transform(UnitX/Y/Z, q) == rightX/upY/forwardZ esitligini saglar.
        /// </summary>
        private static Quaternion CreateBasisRotation(Vector3 rightX, Vector3 upY, Vector3 forwardZ)
        {
            Vector3 x = Vector3.Normalize(rightX);
            Vector3 y = Vector3.Normalize(upY);
            Vector3 z = Vector3.Normalize(forwardZ);

            float m00 = x.X, m01 = y.X, m02 = z.X;
            float m10 = x.Y, m11 = y.Y, m12 = z.Y;
            float m20 = x.Z, m21 = y.Z, m22 = z.Z;

            float trace = m00 + m11 + m22;
            Quaternion q;
            if (trace > 0f)
            {
                float s = MathF.Sqrt(trace + 1f) * 2f;
                q.W = 0.25f * s;
                q.X = (m21 - m12) / s;
                q.Y = (m02 - m20) / s;
                q.Z = (m10 - m01) / s;
            }
            else if (m00 > m11 && m00 > m22)
            {
                float s = MathF.Sqrt(1f + m00 - m11 - m22) * 2f;
                q.W = (m21 - m12) / s;
                q.X = 0.25f * s;
                q.Y = (m01 + m10) / s;
                q.Z = (m02 + m20) / s;
            }
            else if (m11 > m22)
            {
                float s = MathF.Sqrt(1f + m11 - m00 - m22) * 2f;
                q.W = (m02 - m20) / s;
                q.X = (m01 + m10) / s;
                q.Y = 0.25f * s;
                q.Z = (m12 + m21) / s;
            }
            else
            {
                float s = MathF.Sqrt(1f + m22 - m00 - m11) * 2f;
                q.W = (m10 - m01) / s;
                q.X = (m02 + m20) / s;
                q.Y = (m12 + m21) / s;
                q.Z = 0.25f * s;
            }
            return Quaternion.Normalize(q);
        }
    }
}
