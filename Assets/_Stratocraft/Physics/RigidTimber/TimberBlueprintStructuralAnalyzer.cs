#nullable enable
using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Text;
using Stratocraft.Contracts.Construction;
using Stratocraft.Core.Construction;
using Stratocraft.Core.Structures;

namespace Stratocraft.Physics.RigidTimber
{
    public enum BlueprintPieceKind : byte
    {
        Post = 0,
        WallLog = 1,
        FloorBeam = 2,
        FloorDeck = 3,
        RoofSlope = 4,
        RidgeOrTieBeam = 5
    }

    public enum BlueprintStabilityTier : byte
    {
        GroundedBlue = 0,
        SafeGreen = 1,
        CautionYellow = 2,
        CriticalRed = 3,
        BuiltSolid = 4
    }

    public enum BlueprintFailureReason : byte
    {
        None = 0,
        NoGroundPath = 1,
        UnsupportedSpanTooLong = 2,
        HighBendingStress = 3,
        MissingRoofTieBeam = 4,
        CantileverOverturn = 5,
        ShallowSoilEmbed = 6,
        PostOverloaded = 7
    }

    public struct BlueprintNodeSpec
    {
        public uint Id;
        public BlueprintPieceKind Kind;
        public Vector3 Position;
        public Quaternion Rotation;
        public float LengthM;
        public float DiameterM;
        public Vector3 HalfExtents;
        public TimberWoodSpecies Species;
        public bool IsGrounded;
        public float PlannedEmbedDepthM;
        public bool IsBuilt;
        public bool HasExplicitStructuralKind;
        public StructuralPieceKind ExplicitStructuralKind;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public BlueprintNodeSpec WithStructuralKind(StructuralPieceKind structuralKind)
        {
            BlueprintNodeSpec copy = this;
            copy.ExplicitStructuralKind = structuralKind;
            copy.HasExplicitStructuralKind = structuralKind != StructuralPieceKind.None;
            return copy;
        }

        public static BlueprintNodeSpec FromPlanElementEmit(
            uint id,
            in PlanElementEmit emit,
            BuildingSchoolPlanKind school,
            bool isSteelFrameVariant = false,
            TimberWoodSpecies species = TimberWoodSpecies.Oak,
            float defaultGroundedEmbedDepthM = 1.60f)
        {
            StructuralPieceKind sKind = StructuralPieceSaveMigration.FromPlanElementEmit(in emit, school, isSteelFrameVariant);
            return new BlueprintNodeSpec
            {
                Id = id,
                Kind = StructuralPieceSaveMigration.ToBlueprintPieceKind(sKind),
                Position = emit.Position,
                Rotation = emit.Rotation,
                LengthM = emit.LengthM,
                DiameterM = emit.DiameterM,
                HalfExtents = emit.HalfExtents,
                Species = species,
                IsGrounded = emit.IsGrounded,
                PlannedEmbedDepthM = emit.IsGrounded ? defaultGroundedEmbedDepthM : 0f,
                IsBuilt = emit.IsBuiltLocked,
                HasExplicitStructuralKind = true,
                ExplicitStructuralKind = sKind
            };
        }
    }

    public struct BlueprintNodeEvaluation
    {
        public BlueprintStabilityTier Tier;
        public int StabilityPct;
        public float StressRatio01;
        public float PredictedSagMm;
        public bool WillCollapse;
        public BlueprintFailureReason Reason;
    }

    public struct BlueprintPlanSummary
    {
        public int TotalPieces;
        public int BuiltPieces;
        public int GroundedPosts;
        public int SafeCount;
        public int WarningCount;
        public int CollapseCount;
        public bool WillStand;
        public int OverallStabilityPct;
        public BlueprintFailureReason PrimaryFailure;
    }

    public struct BlueprintFailureDiagnostic
    {
        public uint NodeId;
        public BlueprintPieceKind Kind;
        public BlueprintFailureReason Reason;
        public int HopDistance;
        public float EffectiveSpanM;
        public float StressRatio01;
        public float PredictedSagMm;
    }

    /// <summary>
    /// Insa oncesi 3B Mimari Plan (Blueprint) Yapisal Dayaniklilik Simulatörü (0 B steady-state GC, O(N) uzamsal hash + CSR BFS).
    /// Gercek TimberStaticEquilibriumSolver + WoodSpeciesPhysicsLut + Ground-Anchor BFS uzerinden
    /// her planlanan parcanin ayakta kalip kalmayacagini, gerilme oranini ve sehimini (mm) hesaplar.
    /// </summary>
    public static class TimberBlueprintStructuralAnalyzer
    {
        public const float MinSafePostEmbedDepthM = 0.45f;
        public const float MaxSafeUnsupportedSpanM = 4.20f;
        public const float CautionUnsupportedSpanM = 3.40f;
        public const float MaxSafeRoofTieSpanM = 6.60f;
        public const float CautionRoofTieSpanM = 5.40f;
        public const float MaxSafeReinforcedConcreteSpanM = 9.50f;
        public const float CautionReinforcedConcreteSpanM = 8.20f;

        private const float SpatialCellSizeM = 2.0f;
        private const float InvSpatialCellSize = 1.0f / SpatialCellSizeM;
        private const int GridBucketCount = 4096;
        private const int GridBucketMask = GridBucketCount - 1;
        private const float MaxContactExpandM = 0.56f;
        private const int MaxStoredFailureDiagnostics = 64;

        private static readonly TimberStaticEquilibriumSolver _solver = new();

        [ThreadStatic] private static RigidStructurePiece[]? _tlsSimPieces;
        [ThreadStatic] private static SoilEmbedProfile[]? _tlsSoilList;
        [ThreadStatic] private static CornerBond4Interface[]? _tlsBonds;
        [ThreadStatic] private static int[]? _tlsHopDist;
        [ThreadStatic] private static int[]? _tlsQueue;
        [ThreadStatic] private static int[]? _tlsPostIndices;
        [ThreadStatic] private static Vector3[]? _tlsAabbMin;
        [ThreadStatic] private static Vector3[]? _tlsAabbMax;
        [ThreadStatic] private static Vector3[]? _tlsAxisY;
        [ThreadStatic] private static Quaternion[]? _tlsInvRot;
        [ThreadStatic] private static byte[]? _tlsIsThinPanel;

        // CSR / linked adjacency list for O(V + E) Ground-Anchor BFS
        [ThreadStatic] private static int[]? _tlsAdjHead;
        [ThreadStatic] private static int[]? _tlsAdjTo;
        [ThreadStatic] private static int[]? _tlsAdjNext;
        [ThreadStatic] private static byte[]? _tlsAdjLoadBearing;

        // O(N) 3D spatial hash grid scratch (zero allocation after warm-up)
        [ThreadStatic] private static int[]? _tlsGridHead;
        [ThreadStatic] private static int[]? _tlsGridStamp;
        [ThreadStatic] private static int _tlsGridGen;
        [ThreadStatic] private static int[]? _tlsGridNext;
        [ThreadStatic] private static int[]? _tlsGridNode;
        [ThreadStatic] private static int[]? _tlsPairStamp;
        [ThreadStatic] private static int _tlsPairGen;

        // Son analizde coken dugumlerin tanilama ozeti
        [ThreadStatic] private static BlueprintFailureDiagnostic[]? _tlsFailureDiags;
        [ThreadStatic] private static int _tlsFailureDiagCount;
        [ThreadStatic] private static BuildingSchoolPlanKind _tlsActivePlanSchool;

        /// <summary>
        /// 2-argumanli AnalyzePlan cagrisinda kullanilacak varsayilan yapi ekolu ipucu (thread-local, 0 B GC).
        /// </summary>
        public static BuildingSchoolPlanKind ActivePlanSchoolHint
        {
            get => _tlsActivePlanSchool;
            set => _tlsActivePlanSchool = value;
        }

        public static int GetLastFailureDiagnostics(Span<BlueprintFailureDiagnostic> outDiagnostics)
        {
            if (_tlsFailureDiags == null || _tlsFailureDiagCount <= 0 || outDiagnostics.Length == 0)
            {
                return 0;
            }
            int count = Math.Min(_tlsFailureDiagCount, outDiagnostics.Length);
            _tlsFailureDiags.AsSpan(0, count).CopyTo(outDiagnostics);
            return count;
        }

        public static string FormatLastFailureSummary(int maxEntries = 8)
        {
            if (_tlsFailureDiags == null || _tlsFailureDiagCount <= 0)
            {
                return "OK (0 failures)";
            }
            int count = Math.Min(_tlsFailureDiagCount, Math.Max(1, maxEntries));
            var sb = new StringBuilder(count * 64);
            for (int i = 0; i < count; i++)
            {
                if (i > 0) sb.Append("; ");
                ref readonly var d = ref _tlsFailureDiags[i];
                sb.Append('#').Append(d.NodeId)
                  .Append('(').Append(d.Kind)
                  .Append(',').Append(d.Reason)
                  .Append(",hop=").Append(d.HopDistance)
                  .Append(",span=").Append(d.EffectiveSpanM.ToString("F2"))
                  .Append("m,stress=").Append(d.StressRatio01.ToString("F2"))
                  .Append(')');
            }
            if (_tlsFailureDiagCount > count)
            {
                sb.Append(" +").Append(_tlsFailureDiagCount - count).Append(" more");
            }
            return sb.ToString();
        }

        public static BlueprintPlanSummary AnalyzePlan(
            ReadOnlySpan<BlueprintNodeSpec> nodes,
            Span<BlueprintNodeEvaluation> outEvals)
        {
            return AnalyzePlan(nodes, outEvals, _tlsActivePlanSchool);
        }

        public static BlueprintPlanSummary AnalyzePlan(
            ReadOnlySpan<BlueprintNodeSpec> nodes,
            Span<BlueprintNodeEvaluation> outEvals,
            BuildingSchoolPlanKind school)
        {
            int n = nodes.Length;
            BlueprintPlanSummary summary = default;
            summary.TotalPieces = n;
            _tlsFailureDiagCount = 0;

            if (n == 0 || outEvals.Length < n)
            {
                return summary;
            }

            EnsureNodeBuffers(n);
            RigidStructurePiece[] simPieces = _tlsSimPieces!;
            SoilEmbedProfile[] soilList = _tlsSoilList!;
            int[] hopDist = _tlsHopDist!;
            int[] queue = _tlsQueue!;
            int[] postIndices = _tlsPostIndices!;
            Vector3[] aabbMin = _tlsAabbMin!;
            Vector3[] aabbMax = _tlsAabbMax!;
            Vector3[] axisY = _tlsAxisY!;
            Quaternion[] invRot = _tlsInvRot!;
            byte[] isThinPanel = _tlsIsThinPanel!;
            int[] adjHead = _tlsAdjHead!;

            int soilCount = 0;
            int postCount = 0;
            bool hasRidgeOrTie = false;
            int roofCount = 0;

            // 1) Tek O(N) geciste simPieces, soilList, world AABB, invRot ve postIndices hazirla
            for (int i = 0; i < n; i++)
            {
                ref readonly BlueprintNodeSpec nd = ref nodes[i];
                if (nd.IsBuilt) summary.BuiltPieces++;
                if (nd.Kind == BlueprintPieceKind.RidgeOrTieBeam) hasRidgeOrTie = true;
                if (nd.Kind == BlueprintPieceKind.RoofSlope) roofCount++;
                if (nd.Kind == BlueprintPieceKind.Post) postIndices[postCount++] = i;

                bool thin = IsThinPanelNode(in nd);
                isThinPanel[i] = thin ? (byte)1 : (byte)0;

                RigidTimberPieceKind rKind = MapToRigidKind(nd.Kind, in nd, thin, school);
                float diam = MathF.Max(0.16f, nd.DiameterM);
                float len = MathF.Max(0.50f, nd.LengthM);
                Vector3 he = nd.HalfExtents.LengthSquared() > 1e-4f
                    ? nd.HalfExtents
                    : new Vector3(diam * 0.5f, len * 0.5f, diam * 0.5f);

                Quaternion normRot = nd.Rotation.LengthSquared() > 1e-6f
                    ? Quaternion.Normalize(nd.Rotation)
                    : Quaternion.Identity;
                invRot[i] = Quaternion.Inverse(normRot);
                Vector3 ay = Vector3.Transform(Vector3.UnitY, normRot);
                axisY[i] = ay.LengthSquared() > 1e-6f ? Vector3.Normalize(ay) : Vector3.UnitY;

                WoodSpeciesSpec spec = WoodSpeciesPhysicsLut.Get(nd.Species);
                float massKg = rKind is RigidTimberPieceKind.Plank or RigidTimberPieceKind.RoofSheathing or RigidTimberPieceKind.Rafter
                    ? MathF.Max(14f, (he.X * 2f) * (he.Y * 2f) * (he.Z * 2f) * spec.DryDensityKgPerM3 * 0.65f)
                    : WoodSpeciesPhysicsLut.ComputeCylinderMassKg(nd.Species, len, diam);

                bool isMasonryOrNotchedBaseLog =
                    nd.Kind == BlueprintPieceKind.WallLog &&
                    nd.IsGrounded &&
                    (school == BuildingSchoolPlanKind.StoneMasonry ||
                     school == BuildingSchoolPlanKind.LogCabinNotched ||
                     school == BuildingSchoolPlanKind.ReinforcedConcrete);

                bool validGround =
                    (nd.Kind == BlueprintPieceKind.Post && nd.IsGrounded && nd.PlannedEmbedDepthM >= MinSafePostEmbedDepthM) ||
                    (nd.Kind == BlueprintPieceKind.FloorDeck && nd.IsGrounded) ||
                    (school == BuildingSchoolPlanKind.ReinforcedConcrete && nd.IsGrounded) ||
                    isMasonryOrNotchedBaseLog;
                if (validGround && (nd.Kind == BlueprintPieceKind.Post || isMasonryOrNotchedBaseLog ||
                    (school == BuildingSchoolPlanKind.ReinforcedConcrete && nd.Kind == BlueprintPieceKind.FloorDeck)))
                {
                    summary.GroundedPosts++;
                }

                simPieces[i] = new RigidStructurePiece
                {
                    PieceId = nd.Id != 0 ? nd.Id : (uint)(i + 1),
                    IslandId = 1,
                    Kind = rKind,
                    Species = nd.Species,
                    State = RigidTimberState.StaticAnchored,
                    Position = nd.Position,
                    Rotation = normRot,
                    LengthM = len,
                    DiameterM = diam,
                    HalfExtents = he,
                    MassKg = massKg,
                    Flags = validGround ? (byte)2 : (byte)0
                };

                ComputeWorldAabb(nd.Position, normRot, he, out aabbMin[i], out aabbMax[i]);
                adjHead[i] = -1;
                hopDist[i] = -1;

                if (nd.Kind == BlueprintPieceKind.Post && nd.IsGrounded && rKind == RigidTimberPieceKind.Post)
                {
                    float emb = nd.PlannedEmbedDepthM;
                    float resistM = emb >= MinSafePostEmbedDepthM ? MathF.Max(6500f, 32000f * emb * emb) : 120f;
                    float stiffK = emb >= MinSafePostEmbedDepthM ? MathF.Max(18000f, 95000f * emb * emb) : 400f;
                    soilList[soilCount++] = new SoilEmbedProfile
                    {
                        PieceId = simPieces[i].PieceId,
                        EmbedDepthM = emb,
                        DirDepthPosX = emb,
                        DirDepthNegX = emb,
                        DirDepthPosZ = emb,
                        DirDepthNegZ = emb,
                        DirSoilMatPosX = 2,
                        DirSoilMatNegX = 2,
                        DirSoilMatPosZ = 2,
                        DirSoilMatNegZ = 2,
                        CompactionFactor = 0.85f,
                        HasStoneCollar = 1,
                        PivotDepthZr = 0.70f * emb,
                        ResistMomentPosX = resistM,
                        ResistMomentNegX = resistM,
                        ResistMomentPosZ = resistM,
                        ResistMomentNegZ = resistM,
                        RotStiffnessPosX = stiffK,
                        RotStiffnessNegX = stiffK,
                        RotStiffnessPosZ = stiffK,
                        RotStiffnessNegZ = stiffK,
                        LastDecision = emb >= MinSafePostEmbedDepthM
                            ? SoilEmbedDecision.ElasticBalanced
                            : SoilEmbedDecision.GeotechnicalOverturn
                    };
                }
            }

            // 2) O(N) 3B Uzamsal Hash Izgarasi ile temas/baglanti cikarma + CSR komsuluk listesi
            ResetSpatialGrid();
            int gridEntryCount = 0;

            for (int i = 0; i < n; i++)
            {
                int minCx = FloorCell(aabbMin[i].X);
                int maxCx = FloorCell(aabbMax[i].X);
                int minCy = FloorCell(aabbMin[i].Y);
                int maxCy = FloorCell(aabbMax[i].Y);
                int minCz = FloorCell(aabbMin[i].Z);
                int maxCz = FloorCell(aabbMax[i].Z);

                for (int cx = minCx; cx <= maxCx; cx++)
                {
                    for (int cy = minCy; cy <= maxCy; cy++)
                    {
                        for (int cz = minCz; cz <= maxCz; cz++)
                        {
                            InsertGridEntry(HashCell(cx, cy, cz), i, ref gridEntryCount);
                        }
                    }
                }
            }

            int bondCount = 0;
            int adjEdgeCount = 0;
            int[] gridHead = _tlsGridHead!;
            int[] gridStamp = _tlsGridStamp!;
            int gridGen = _tlsGridGen;
            int[] gridNext = _tlsGridNext!;
            int[] gridNode = _tlsGridNode!;
            int[] pairStamp = _tlsPairStamp!;

            for (int i = 0; i < n; i++)
            {
                int curPairGen = NextPairStampGen();
                Vector3 qMin = aabbMin[i] - new Vector3(MaxContactExpandM);
                Vector3 qMax = aabbMax[i] + new Vector3(MaxContactExpandM);

                int minCx = FloorCell(qMin.X);
                int maxCx = FloorCell(qMax.X);
                int minCy = FloorCell(qMin.Y);
                int maxCy = FloorCell(qMax.Y);
                int minCz = FloorCell(qMin.Z);
                int maxCz = FloorCell(qMax.Z);

                for (int cx = minCx; cx <= maxCx; cx++)
                {
                    for (int cy = minCy; cy <= maxCy; cy++)
                    {
                        for (int cz = minCz; cz <= maxCz; cz++)
                        {
                            int bucket = HashCell(cx, cy, cz);
                            if (gridStamp[bucket] != gridGen) continue;

                            for (int e = gridHead[bucket]; e >= 0; e = gridNext[e])
                            {
                                int j = gridNode[e];
                                if (j <= i) continue;
                                if (pairStamp[j] == curPairGen) continue;
                                pairStamp[j] = curPairGen;

                                // Yanal dikis (kalas<->kalas, kaplama<->kaplama, ayni sira kutuk<->kutuk) dikey yuk veya BFS tasimaz -> O(1) ele!
                                if (isThinPanel[i] != 0 && isThinPanel[j] != 0)
                                {
                                    continue;
                                }
                                if (nodes[i].Kind == BlueprintPieceKind.WallLog &&
                                    nodes[j].Kind == BlueprintPieceKind.WallLog &&
                                    MathF.Abs(nodes[i].Position.Y - nodes[j].Position.Y) < 0.14f)
                                {
                                    bool allowArchCrownBond =
                                        school == BuildingSchoolPlanKind.StoneMasonry &&
                                        (MathF.Abs(axisY[i].Y) >= 0.12f || MathF.Abs(axisY[j].Y) >= 0.12f);
                                    if (!allowArchCrownBond)
                                    {
                                        continue;
                                    }
                                }

                                // Hizli AABB elemesi
                                if (aabbMax[j].X < qMin.X || aabbMin[j].X > qMax.X ||
                                    aabbMax[j].Y < qMin.Y || aabbMin[j].Y > qMax.Y ||
                                    aabbMax[j].Z < qMin.Z || aabbMin[j].Z > qMax.Z)
                                {
                                    continue;
                                }

                                if (!AreBlueprintPiecesConnected(
                                        in nodes[i], isThinPanel[i] != 0, axisY[i], invRot[i],
                                        in nodes[j], isThinPanel[j] != 0, axisY[j], invRot[j],
                                        out Vector3 contactPt, out TimberJoineryKind joinery))
                                {
                                    continue;
                                }

                                StructuralBondLoadRole loadRole = ClassifyBondLoadRole(
                                    in simPieces[i], in simPieces[j], contactPt);
                                if (loadRole != StructuralBondLoadRole.LoadBearingVerticalOrSeat)
                                {
                                    continue;
                                }

                                EnsureBondCapacity(bondCount + 1);
                                CornerBond4Interface[] bondBuf = _tlsBonds!;

                                // Gercek parca-yerel temas koordinatlari (TimberStaticEquilibriumSolver longProj icin kritik!)
                                Vector3 localA = Vector3.Transform(contactPt - simPieces[i].Position, invRot[i]);
                                Vector3 localB = Vector3.Transform(contactPt - simPieces[j].Position, invRot[j]);
                                float contactW = MathF.Min(simPieces[i].DiameterM, simPieces[j].DiameterM);

                                bondBuf[bondCount++] = new CornerBond4Interface
                                {
                                    BondId = (uint)bondCount,
                                    PieceA = simPieces[i].PieceId,
                                    PieceB = simPieces[j].PieceId,
                                    Joinery = joinery,
                                    LoadRole = loadRole,
                                    ContactAreaM2 = contactW * contactW,
                                    LocalA0 = localA,
                                    LocalA1 = localA,
                                    LocalA2 = localA,
                                    LocalA3 = localA,
                                    LocalB0 = localB,
                                    LocalB1 = localB,
                                    LocalB2 = localB,
                                    LocalB3 = localB,
                                    CornerBrokenMask = 0,
                                    IsActive = 1
                                };

                                byte lb = loadRole == StructuralBondLoadRole.LoadBearingVerticalOrSeat ? (byte)1 : (byte)0;
                                EnsureAdjEdgeCapacity(adjEdgeCount + 2);
                                int[] aTo = _tlsAdjTo!;
                                int[] aNext = _tlsAdjNext!;
                                byte[] aLb = _tlsAdjLoadBearing!;

                                int ea = adjEdgeCount++;
                                aTo[ea] = j;
                                aLb[ea] = lb;
                                aNext[ea] = adjHead[i];
                                adjHead[i] = ea;

                                int eb = adjEdgeCount++;
                                aTo[eb] = i;
                                aLb[eb] = lb;
                                aNext[eb] = adjHead[j];
                                adjHead[j] = eb;
                            }
                        }
                    }
                }
            }

            // 3) O(V + E) Ground-Anchor BFS (yalnizca LoadBearingVerticalOrSeat baglari uzerinden!)
            int qHead = 0, qTail = 0;
            for (int i = 0; i < n; i++)
            {
                if ((simPieces[i].Flags & 2) != 0)
                {
                    hopDist[i] = 0;
                    queue[qTail++] = i;
                }
            }

            int[] adjToArr = _tlsAdjTo!;
            int[] adjNextArr = _tlsAdjNext!;
            byte[] adjLbArr = _tlsAdjLoadBearing!;

            while (qHead < qTail)
            {
                int cur = queue[qHead++];
                int nextHop = hopDist[cur] + 1;
                bool curIsDeck = simPieces[cur].Kind == RigidTimberPieceKind.Plank ||
                                 simPieces[cur].Kind == RigidTimberPieceKind.RoofSheathing ||
                                 simPieces[cur].Kind == RigidTimberPieceKind.SteelDeck;

                for (int e = adjHead[cur]; e >= 0; e = adjNextArr[e])
                {
                    if (adjLbArr[e] == 0) continue;
                    int other = adjToArr[e];
                    if (hopDist[other] >= 0) continue;
                    if (curIsDeck && simPieces[other].Position.Y < simPieces[cur].Position.Y - 0.08f)
                    {
                        continue;
                    }
                    hopDist[other] = nextHop;
                    queue[qTail++] = other;
                }
            }

            // 4) Gercek TimberStaticEquilibriumSolver ile tum plan adasini simule et!
            var simSpan = simPieces.AsSpan(0, n);
            var soilSpan = soilList.AsSpan(0, soilCount);
            var bondSpan = bondCount > 0 ? _tlsBonds!.AsSpan(0, bondCount) : Span<CornerBond4Interface>.Empty;
            _solver.EvaluateDirtyIsland(1, simSpan, soilSpan, bondSpan, Vector3.Zero, 1L, traceSink: null);

            // 5) Her parca icin Valheim + Muhendislik Gerilme Haritasi (Mavi/Yesil/Sari/Kirmizi) olustur
            long stabilitySum = 0;
            BlueprintFailureDiagnostic[] diagBuf = _tlsFailureDiags!;

            for (int i = 0; i < n; i++)
            {
                ref readonly BlueprintNodeSpec nd = ref nodes[i];
                ref readonly RigidStructurePiece sp = ref simPieces[i];
                var ev = new BlueprintNodeEvaluation
                {
                    Tier = BlueprintStabilityTier.SafeGreen,
                    StabilityPct = 90,
                    StressRatio01 = 0.15f,
                    PredictedSagMm = 0f,
                    WillCollapse = false,
                    Reason = BlueprintFailureReason.None
                };
                float measuredSpanM = nd.LengthM;

                // A) Kok direk cukur derinligi kontrolu
                if (nd.Kind == BlueprintPieceKind.Post && nd.IsGrounded && nd.PlannedEmbedDepthM < MinSafePostEmbedDepthM)
                {
                    ev.Tier = BlueprintStabilityTier.CriticalRed;
                    ev.StabilityPct = 15;
                    ev.StressRatio01 = 1.0f;
                    ev.WillCollapse = true;
                    ev.Reason = BlueprintFailureReason.ShallowSoilEmbed;
                }
                // B) Zemine baglanti yolu yoksa kesin coker!
                else if (hopDist[i] < 0)
                {
                    ev.Tier = BlueprintStabilityTier.CriticalRed;
                    ev.StabilityPct = 0;
                    ev.StressRatio01 = 1.0f;
                    ev.WillCollapse = true;
                    ev.Reason = BlueprintFailureReason.NoGroundPath;
                }
                else
                {
                    // Yatay/egimli elemanlarda desteksiz aciklik ve egilme momenti kontrolu
                    if ((school == BuildingSchoolPlanKind.StoneMasonry || school == BuildingSchoolPlanKind.LogCabinNotched) &&
                        nd.Kind == BlueprintPieceKind.WallLog)
                    {
                        float masonrySpan = MathF.Max(nd.LengthM, MathF.Max(nd.HalfExtents.X, nd.HalfExtents.Z) * 2f);
                        measuredSpanM = masonrySpan;
                        ev.PredictedSagMm = 0f;
                        if (nd.IsGrounded)
                        {
                            ev.Tier = BlueprintStabilityTier.GroundedBlue;
                            ev.StabilityPct = 100;
                            ev.StressRatio01 = 0.08f;
                        }
                        else if (school == BuildingSchoolPlanKind.StoneMasonry && masonrySpan > TimberStaticEquilibriumSolver.MaxUnreinforcedFlatMasonrySpanMeters)
                        {
                            ev.Tier = BlueprintStabilityTier.CriticalRed;
                            ev.StabilityPct = 10;
                            ev.StressRatio01 = 1.0f;
                            ev.WillCollapse = true;
                            ev.Reason = BlueprintFailureReason.UnsupportedSpanTooLong;
                        }
                        else if (school == BuildingSchoolPlanKind.LogCabinNotched && masonrySpan > MaxSafeRoofTieSpanM)
                        {
                            ev.Tier = BlueprintStabilityTier.CriticalRed;
                            ev.StabilityPct = 10;
                            ev.StressRatio01 = 1.0f;
                            ev.WillCollapse = true;
                            ev.Reason = BlueprintFailureReason.UnsupportedSpanTooLong;
                        }
                        else
                        {
                            int hopPenalty = Math.Min(16, hopDist[i]);
                            ev.Tier = BlueprintStabilityTier.SafeGreen;
                            ev.StabilityPct = Math.Clamp(96 - hopPenalty, 78, 98);
                            ev.StressRatio01 = 0.14f;
                        }
                    }
                    else if (school == BuildingSchoolPlanKind.ReinforcedConcrete &&
                             (nd.Kind == BlueprintPieceKind.WallLog || nd.Kind == BlueprintPieceKind.FloorDeck) &&
                             nd.IsGrounded)
                    {
                        measuredSpanM = MathF.Max(nd.LengthM, MathF.Max(nd.HalfExtents.X, nd.HalfExtents.Z) * 2f);
                        ev.PredictedSagMm = 0f;
                        ev.Tier = BlueprintStabilityTier.GroundedBlue;
                        ev.StabilityPct = 100;
                        ev.StressRatio01 = 0.08f;
                    }
                    else if (nd.Kind is BlueprintPieceKind.WallLog or BlueprintPieceKind.FloorBeam
                        or BlueprintPieceKind.FloorDeck or BlueprintPieceKind.RoofSlope
                        or BlueprintPieceKind.RidgeOrTieBeam)
                    {
                        float clearSpan = EstimateEffectiveSpanMeters(
                            i, nodes, isThinPanel[i] != 0, postIndices, postCount);
                        measuredSpanM = clearSpan;

                        bool isReinforcedSchool = school == BuildingSchoolPlanKind.ReinforcedConcrete;
                        double wDist = (sp.MassKg * WoodSpeciesPhysicsLut.GravityMps2) / Math.Max(0.5, clearSpan);
                        double sagM = TimberStaticEquilibriumSolver.ComputeBeamMidpointSagMeters(
                            nd.Species, clearSpan, sp.DiameterM, wDist, centerPointLoadN: 0.0);
                        double mMax = (wDist * clearSpan * clearSpan) / 8.0;
                        double panelFactor = (nd.Kind == BlueprintPieceKind.FloorDeck || isThinPanel[i] != 0) ? 2.2 : 1.0;
                        double mYield = Math.Max(1.0, WoodSpeciesPhysicsLut.ComputeYieldMomentNm(nd.Species, sp.DiameterM) * panelFactor);
                        if (isReinforcedSchool)
                        {
                            sagM *= 0.10;
                            mYield *= 12.0;
                        }
                        float stress = (float)Math.Clamp(mMax / mYield, 0.0, 1.5);

                        ev.PredictedSagMm = (float)(sagM * 1000.0);
                        ev.StressRatio01 = Math.Clamp(stress, 0f, 1f);

                        // Yurunebilir kat kirisleri (FloorBeam) ahsapta 4.20m sinirinda kalirken,
                        // Betonarme & Celik Iskelet (ReinforcedConcrete) ekolu 8.50m acikliga kadar guvenle calisir.
                        bool isRoofTrussChord = nd.Kind == BlueprintPieceKind.RidgeOrTieBeam;
                        float maxSafeSpan = isReinforcedSchool
                            ? MaxSafeReinforcedConcreteSpanM
                            : (isRoofTrussChord ? MaxSafeRoofTieSpanM : MaxSafeUnsupportedSpanM);
                        float cautionSpan = isReinforcedSchool
                            ? CautionReinforcedConcreteSpanM
                            : (isRoofTrussChord ? CautionRoofTieSpanM : CautionUnsupportedSpanM);

                        if (clearSpan > maxSafeSpan)
                        {
                            ev.Tier = BlueprintStabilityTier.CriticalRed;
                            ev.StabilityPct = 10;
                            ev.WillCollapse = true;
                            ev.Reason = BlueprintFailureReason.UnsupportedSpanTooLong;
                        }
                        else if (stress >= 1.0f)
                        {
                            ev.Tier = BlueprintStabilityTier.CriticalRed;
                            ev.StabilityPct = 12;
                            ev.WillCollapse = true;
                            ev.Reason = BlueprintFailureReason.HighBendingStress;
                        }
                        else if (clearSpan > cautionSpan || stress >= 0.70f)
                        {
                            float spanBase = isReinforcedSchool ? 5.6f : (isRoofTrussChord ? 4.6f : 2.6f);
                            float spanRange = MathF.Max(1.0f, maxSafeSpan - spanBase + 0.6f);
                            ev.Tier = BlueprintStabilityTier.CautionYellow;
                            ev.StabilityPct = Math.Clamp((int)MathF.Round((1f - MathF.Max(stress, (clearSpan - spanBase) / spanRange)) * 100f), 38, 68);
                            ev.Reason = BlueprintFailureReason.UnsupportedSpanTooLong;
                        }
                        else
                        {
                            bool stackedBearingSchool = school == BuildingSchoolPlanKind.LogCabinNotched || school == BuildingSchoolPlanKind.StoneMasonry;
                            int hopPenalty = stackedBearingSchool
                                ? Math.Min(16, hopDist[i])
                                : Math.Min(30, hopDist[i] * 5);
                            ev.Tier = BlueprintStabilityTier.SafeGreen;
                            ev.StabilityPct = Math.Clamp(96 - hopPenalty - (int)(stress * 25f), 72, 98);
                        }

                        // Cati disa itme kontrolu (mahya/gergi kirisi yoksa uyar)
                        if (!ev.WillCollapse && !isReinforcedSchool && nd.Kind == BlueprintPieceKind.RoofSlope && roofCount >= 2 && !hasRidgeOrTie)
                        {
                            if (ev.Tier == BlueprintStabilityTier.SafeGreen)
                            {
                                ev.Tier = BlueprintStabilityTier.CautionYellow;
                                ev.StabilityPct = Math.Min(ev.StabilityPct, 58);
                                ev.Reason = BlueprintFailureReason.MissingRoofTieBeam;
                            }
                        }
                    }
                    else if (nd.Kind == BlueprintPieceKind.Post && hopDist[i] == 0)
                    {
                        ev.Tier = BlueprintStabilityTier.GroundedBlue;
                        ev.StabilityPct = 100;
                        ev.StressRatio01 = 0.08f;
                    }
                    else
                    {
                        int hopPenalty = Math.Min(28, hopDist[i] * 5);
                        ev.Tier = hopDist[i] <= 4 ? BlueprintStabilityTier.SafeGreen : BlueprintStabilityTier.CautionYellow;
                        ev.StabilityPct = Math.Clamp(96 - hopPenalty, 55, 96);
                    }

                    // Gercek statik cozucu bu parcayi uyandirdiysa (yikildiysa) kesin Kirmizi!
                    if (sp.State != RigidTimberState.StaticAnchored)
                    {
                        ev.Tier = BlueprintStabilityTier.CriticalRed;
                        ev.StabilityPct = 0;
                        ev.StressRatio01 = 1.0f;
                        ev.WillCollapse = true;
                        if (ev.Reason == BlueprintFailureReason.None)
                        {
                            ev.Reason = nd.Kind == BlueprintPieceKind.Post
                                ? BlueprintFailureReason.PostOverloaded
                                : BlueprintFailureReason.CantileverOverturn;
                        }
                    }
                }

                if (nd.IsBuilt)
                {
                    ev.Tier = BlueprintStabilityTier.BuiltSolid;
                    ev.WillCollapse = false;
                    ev.Reason = BlueprintFailureReason.None;
                    if (ev.StabilityPct < 90) ev.StabilityPct = 90;
                }

                outEvals[i] = ev;
                stabilitySum += ev.StabilityPct;

                if (ev.WillCollapse)
                {
                    summary.CollapseCount++;
                    if (summary.PrimaryFailure == BlueprintFailureReason.None)
                        summary.PrimaryFailure = ev.Reason;

                    if (_tlsFailureDiagCount < MaxStoredFailureDiagnostics)
                    {
                        diagBuf[_tlsFailureDiagCount++] = new BlueprintFailureDiagnostic
                        {
                            NodeId = sp.PieceId,
                            Kind = nd.Kind,
                            Reason = ev.Reason,
                            HopDistance = hopDist[i],
                            EffectiveSpanM = measuredSpanM,
                            StressRatio01 = ev.StressRatio01,
                            PredictedSagMm = ev.PredictedSagMm
                        };
                    }
                }
                else if (ev.Tier == BlueprintStabilityTier.CautionYellow)
                {
                    summary.WarningCount++;
                    if (summary.PrimaryFailure == BlueprintFailureReason.None)
                        summary.PrimaryFailure = ev.Reason;
                }
                else
                {
                    summary.SafeCount++;
                }
            }

            summary.WillStand = n > 0 && summary.CollapseCount == 0 && summary.GroundedPosts > 0;
            int avgPct = (int)(stabilitySum / n);
            summary.OverallStabilityPct = summary.WillStand ? Math.Clamp(avgPct, 35, 100) : Math.Clamp(avgPct, 0, 30);
            return summary;
        }

        public static string GetReasonTextTurkish(BlueprintFailureReason reason) => reason switch
        {
            BlueprintFailureReason.NoGroundPath => "Zemine gömülü taşıyıcı direğe bağlı değil — altına direk ekle!",
            BlueprintFailureReason.UnsupportedSpanTooLong => "Desteksiz açıklık çok geniş (>4.2m) — ortaya destek direği ekle!",
            BlueprintFailureReason.HighBendingStress => "Kiriş eğilme sınırını aşıyor — orta direk veya daha kısa açıklık kullan!",
            BlueprintFailureReason.MissingRoofTieBeam => "Çatı dışa itiyor — tepeye Mahya / Gergi Kirişi ekle!",
            BlueprintFailureReason.CantileverOverturn => "Dengesiz tek taraflı çıkma (konsol) — karşı köşeye direk ekle!",
            BlueprintFailureReason.ShallowSoilEmbed => "Direk çukuru sığ (<0.45m) — kürekle en az 0.5m derin kaz!",
            BlueprintFailureReason.PostOverloaded => "Taşıyıcı direk aşırı yüklü — yanına ek direk koy!",
            _ => "Yapı dengeli ve ayakta kalır."
        };

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool IsThinPanelNode(in BlueprintNodeSpec nd)
        {
            if (nd.Kind == BlueprintPieceKind.FloorDeck)
            {
                if (!nd.IsGrounded || nd.HalfExtents.Y < 0.08f) return true;
                float maxXZDeck = MathF.Max(nd.HalfExtents.X, nd.HalfExtents.Z);
                return maxXZDeck > nd.HalfExtents.Y * 1.8f;
            }
            if (nd.Kind == BlueprintPieceKind.RoofSlope)
            {
                // Mertekler yerel Y boyunca uzundur (HalfExtents.Y > max(X,Z));
                // cati kaplama tahtalari ise yerel Y'de ince (<= 0.12m) duz panellerdir!
                float maxXZ = MathF.Max(nd.HalfExtents.X, nd.HalfExtents.Z);
                return nd.HalfExtents.Y <= 0.12f && maxXZ > nd.HalfExtents.Y * 1.8f;
            }
            return false;
        }

        private static RigidTimberPieceKind MapToRigidKind(
            BlueprintPieceKind kind,
            in BlueprintNodeSpec nd,
            bool isThinPanel,
            BuildingSchoolPlanKind school)
        {
            if (nd.HasExplicitStructuralKind && nd.ExplicitStructuralKind != StructuralPieceKind.None)
            {
                return StructuralPieceSaveMigration.ToRigidTimberPieceKind(nd.ExplicitStructuralKind);
            }

            float minHe = MathF.Min(nd.HalfExtents.X, MathF.Min(nd.HalfExtents.Y, nd.HalfExtents.Z));
            float minHeXZ = MathF.Min(nd.HalfExtents.X, nd.HalfExtents.Z);

            return kind switch
            {
                BlueprintPieceKind.Post => school switch
                {
                    BuildingSchoolPlanKind.ReinforcedConcrete =>
                        (nd.DiameterM > 0f && nd.DiameterM <= 0.14f && nd.HalfExtents.X <= 0.08f && nd.HalfExtents.Z <= 0.08f)
                            ? RigidTimberPieceKind.ShoringProp
                            : RigidTimberPieceKind.ConcreteElement,
                    BuildingSchoolPlanKind.StoneMasonry => RigidTimberPieceKind.MasonryBlock,
                    _ => RigidTimberPieceKind.Post
                },
                BlueprintPieceKind.WallLog => school switch
                {
                    BuildingSchoolPlanKind.StoneMasonry =>
                        (nd.HalfExtents.LengthSquared() > 1e-5f && minHe <= 0.035f)
                            ? RigidTimberPieceKind.FormworkPanel
                            : RigidTimberPieceKind.MasonryBlock,
                    BuildingSchoolPlanKind.ReinforcedConcrete =>
                        (nd.DiameterM > 0f && nd.DiameterM <= 0.11f && minHeXZ <= 0.06f)
                            ? RigidTimberPieceKind.RebarCage
                            : ((nd.HalfExtents.LengthSquared() > 1e-5f && minHe <= 0.035f)
                                ? RigidTimberPieceKind.FormworkPanel
                                : RigidTimberPieceKind.MasonryBlock),
                    _ => RigidTimberPieceKind.Log
                },
                BlueprintPieceKind.FloorBeam => school == BuildingSchoolPlanKind.ReinforcedConcrete
                    ? RigidTimberPieceKind.ConcreteElement
                    : RigidTimberPieceKind.Beam,
                BlueprintPieceKind.FloorDeck => school == BuildingSchoolPlanKind.ReinforcedConcrete
                    ? (nd.HalfExtents.Y >= 0.07f ? RigidTimberPieceKind.ConcreteElement : RigidTimberPieceKind.SteelDeck)
                    : RigidTimberPieceKind.Plank,
                BlueprintPieceKind.RoofSlope => school == BuildingSchoolPlanKind.ReinforcedConcrete
                    ? (isThinPanel && nd.HalfExtents.Y < 0.07f ? RigidTimberPieceKind.SteelDeck : RigidTimberPieceKind.ConcreteElement)
                    : (isThinPanel ? RigidTimberPieceKind.RoofSheathing : RigidTimberPieceKind.Rafter),
                BlueprintPieceKind.RidgeOrTieBeam => school == BuildingSchoolPlanKind.ReinforcedConcrete
                    ? RigidTimberPieceKind.ConcreteElement
                    : (nd.DiameterM <= 0.24f ? RigidTimberPieceKind.TieBeam : RigidTimberPieceKind.RidgeBeam),
                _ => RigidTimberPieceKind.Log
            };
        }

        private static StructuralBondLoadRole ClassifyBondLoadRole(
            in RigidStructurePiece a,
            in RigidStructurePiece b,
            Vector3 contactPt)
        {
            bool aDeck = a.Kind == RigidTimberPieceKind.Plank ||
                         a.Kind == RigidTimberPieceKind.RoofSheathing ||
                         a.Kind == RigidTimberPieceKind.SteelDeck;
            bool bDeck = b.Kind == RigidTimberPieceKind.Plank ||
                         b.Kind == RigidTimberPieceKind.RoofSheathing ||
                         b.Kind == RigidTimberPieceKind.SteelDeck;

            // Kalas<->Kalas veya Kaplama<->Kaplama yanal dikis: asla dikey yuk tasimaz veya BFS aktarmaz!
            if (aDeck && bDeck)
            {
                return StructuralBondLoadRole.LateralStitchOnly;
            }

            // Ince kat doseme tahtasi (0.045m Plank / ince SteelDeck) yanindaki duvar kutugunun/tas blogunun dikey istif yukunu tasimaz!
            // Ancak >=0.14m kalinligindaki betonarme doseme plagi (HalfExtents.Y >= 0.07m) uzerine oturan tugla bolme duvarini tasir.
            if (((a.Kind == RigidTimberPieceKind.Plank || a.Kind == RigidTimberPieceKind.SteelDeck) &&
                 (b.Kind == RigidTimberPieceKind.Log || b.Kind == RigidTimberPieceKind.MasonryBlock)) ||
                ((b.Kind == RigidTimberPieceKind.Plank || b.Kind == RigidTimberPieceKind.SteelDeck) &&
                 (a.Kind == RigidTimberPieceKind.Log || a.Kind == RigidTimberPieceKind.MasonryBlock)))
            {
                bool aIsStructuralSlab = a.Kind == RigidTimberPieceKind.SteelDeck && a.HalfExtents.Y >= 0.07f &&
                                         b.Kind == RigidTimberPieceKind.MasonryBlock && b.Position.Y > a.Position.Y + 0.05f;
                bool bIsStructuralSlab = b.Kind == RigidTimberPieceKind.SteelDeck && b.HalfExtents.Y >= 0.07f &&
                                         a.Kind == RigidTimberPieceKind.MasonryBlock && a.Position.Y > b.Position.Y + 0.05f;
                if (!aIsStructuralSlab && !bIsStructuralSlab)
                {
                    return StructuralBondLoadRole.LateralStitchOnly;
                }
            }

            // Ayni siradaki yan yana duvar kutukleri birbirini havada tutamaz; yalnizca dikey istif yuk tasir
            if (a.Kind == RigidTimberPieceKind.Log && b.Kind == RigidTimberPieceKind.Log)
            {
                if (MathF.Abs(a.Position.Y - b.Position.Y) < 0.14f)
                {
                    return StructuralBondLoadRole.LateralStitchOnly;
                }
            }

            // Yatay duvar kutukleri yalnizca dikmelere ve ayni eksenli duvar yastik kirisine oturur;
            // duvara dik gelen ic doseme kirisinin (FloorBeam joist) ucuna duvar istif yuku bindirmez!
            if ((a.Kind == RigidTimberPieceKind.Log && b.Kind == RigidTimberPieceKind.Beam) ||
                (a.Kind == RigidTimberPieceKind.Beam && b.Kind == RigidTimberPieceKind.Log))
            {
                Vector3 axisA = Vector3.Transform(Vector3.UnitY, a.Rotation);
                Vector3 axisB = Vector3.Transform(Vector3.UnitY, b.Rotation);
                if (MathF.Abs(axisA.Y) < 0.70f &&
                    MathF.Abs(axisB.Y) < 0.70f &&
                    MathF.Abs(Vector3.Dot(axisA, axisB)) < 0.50f)
                {
                    return StructuralBondLoadRole.LateralStitchOnly;
                }
            }

            // Yan yana paralel mertekler yanal temas ederse yalnizca uc/mahya birlesimi yuk tasir
            if (a.Kind == RigidTimberPieceKind.Rafter && b.Kind == RigidTimberPieceKind.Rafter)
            {
                float dA = Vector3.Distance(contactPt, a.Position);
                float dB = Vector3.Distance(contactPt, b.Position);
                if (dA < a.LengthM * 0.25f && dB < b.LengthM * 0.25f)
                {
                    return StructuralBondLoadRole.LateralStitchOnly;
                }
            }

            return StructuralBondLoadRole.LoadBearingVerticalOrSeat;
        }

        private static float EstimateEffectiveSpanMeters(
            int idx,
            ReadOnlySpan<BlueprintNodeSpec> nodes,
            bool isThinPanel,
            int[] postIndices,
            int postCount)
        {
            ref readonly BlueprintNodeSpec cur = ref nodes[idx];
            float len = MathF.Max(0.6f, cur.LengthM);
            Vector3 axis = Vector3.Transform(Vector3.UnitY, cur.Rotation);

            if (isThinPanel)
            {
                // Tabliye ve cati kaplama panelleri kisa kenar boyunca desteklenir (2-yonlu destek kurali)
                float spanX = cur.HalfExtents.X * 2f;
                float spanZ = cur.HalfExtents.Z * 2f;
                if (spanX <= spanZ)
                {
                    axis = Vector3.Transform(Vector3.UnitX, cur.Rotation);
                    len = spanX;
                }
                else
                {
                    axis = Vector3.Transform(Vector3.UnitZ, cur.Rotation);
                    len = spanZ;
                }
                if (cur.Kind == BlueprintPieceKind.FloorDeck)
                {
                    len *= 0.75f;
                }
            }

            if (axis.LengthSquared() < 1e-4f) axis = Vector3.UnitX;
            axis = Vector3.Normalize(axis);

            // Eger elemanin orta bolgesinin altinda ara direk varsa efektif aciklik yariya iner!
            float halfL = len * 0.5f;
            float bestMidSupportDist = float.MaxValue;
            for (int pi = 0; pi < postCount; pi++)
            {
                int j = postIndices[pi];
                if (j == idx) continue;
                ref readonly BlueprintNodeSpec post = ref nodes[j];
                Vector3 d = post.Position - cur.Position;
                float proj = Vector3.Dot(d, axis);
                if (MathF.Abs(proj) >= halfL - 0.55f) continue;
                Vector3 perp = d - axis * proj;
                float perpXZSq = perp.X * perp.X + perp.Z * perp.Z;
                if (perpXZSq <= 0.49f && post.Position.Y + post.LengthM * 0.5f >= cur.Position.Y - 0.60f)
                {
                    float splitSpan = MathF.Max(halfL + proj, halfL - proj);
                    if (splitSpan < bestMidSupportDist) bestMidSupportDist = splitSpan;
                }
            }

            return bestMidSupportDist < len ? bestMidSupportDist : len;
        }

        private static bool AreBlueprintPiecesConnected(
            in BlueprintNodeSpec a,
            bool aThinPanel,
            Vector3 axisYA,
            Quaternion invRotA,
            in BlueprintNodeSpec b,
            bool bThinPanel,
            Vector3 axisYB,
            Quaternion invRotB,
            out Vector3 contactPt,
            out TimberJoineryKind joinery)
        {
            contactPt = (a.Position + b.Position) * 0.5f;
            joinery = TimberJoineryKind.GroovedChannel;

            Vector3 pa;
            Vector3 pb;

            if (!aThinPanel && !bThinPanel)
            {
                float halfA = MathF.Max(0.25f, a.LengthM * 0.5f);
                float halfB = MathF.Max(0.25f, b.LengthM * 0.5f);
                ClosestPointsSegmentSegment(
                    a.Position - axisYA * halfA, a.Position + axisYA * halfA,
                    b.Position - axisYB * halfB, b.Position + axisYB * halfB,
                    out pa, out pb);
            }
            else if (aThinPanel && !bThinPanel)
            {
                float halfB = MathF.Max(0.25f, b.LengthM * 0.5f);
                ClosestPointsPanelToSegment(
                    in a, invRotA,
                    b.Position - axisYB * halfB, b.Position + axisYB * halfB,
                    out pa, out pb);
            }
            else if (!aThinPanel && bThinPanel)
            {
                float halfA = MathF.Max(0.25f, a.LengthM * 0.5f);
                ClosestPointsPanelToSegment(
                    in b, invRotB,
                    a.Position - axisYA * halfA, a.Position + axisYA * halfA,
                    out pb, out pa);
            }
            else
            {
                return false;
            }

            float distSq = Vector3.DistanceSquared(pa, pb);
            float radA = aThinPanel ? MathF.Max(0.03f, a.HalfExtents.Y) : MathF.Max(0.10f, a.DiameterM * 0.50f);
            float radB = bThinPanel ? MathF.Max(0.03f, b.HalfExtents.Y) : MathF.Max(0.10f, b.DiameterM * 0.50f);

            // Gercek fiziksel temas payi:
            // - Kutuk<->Kutuk yalnizca bitisik siraya (<= 0.36m) baglanir; sira atlayip (0.56m) ustel yuk biriktirmez!
            // - Direk/Kiris/Mertek birlesimlerinde marangozluk yuva payi (+0.14m), kaplama-kiris temasinda (+0.12m).
            float clearance = (a.Kind == BlueprintPieceKind.WallLog && b.Kind == BlueprintPieceKind.WallLog)
                ? 0.08f
                : ((aThinPanel || bThinPanel) ? 0.12f : 0.17f);
            float tol = radA + radB + clearance;
            if (distSq > tol * tol) return false;

            contactPt = (pa + pb) * 0.5f;
            if (aThinPanel || bThinPanel)
            {
                joinery = TimberJoineryKind.IronNailed;
            }
            else if (a.Kind == BlueprintPieceKind.Post || b.Kind == BlueprintPieceKind.Post)
            {
                joinery = TimberJoineryKind.GroovedChannel;
            }
            else
            {
                joinery = TimberJoineryKind.Pegged;
            }
            return true;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void ClosestPointsSegmentSegment(
            Vector3 p1, Vector3 q1,
            Vector3 p2, Vector3 q2,
            out Vector3 c1, out Vector3 c2)
        {
            Vector3 d1 = q1 - p1;
            Vector3 d2 = q2 - p2;
            Vector3 r = p1 - p2;
            float a = Vector3.Dot(d1, d1);
            float e = Vector3.Dot(d2, d2);
            float f = Vector3.Dot(d2, r);

            float s, t;
            if (a <= 1e-6f && e <= 1e-6f)
            {
                s = 0f;
                t = 0f;
            }
            else if (a <= 1e-6f)
            {
                s = 0f;
                t = Math.Clamp(f / e, 0f, 1f);
            }
            else
            {
                float c = Vector3.Dot(d1, r);
                if (e <= 1e-6f)
                {
                    t = 0f;
                    s = Math.Clamp(-c / a, 0f, 1f);
                }
                else
                {
                    float b = Vector3.Dot(d1, d2);
                    float denom = a * e - b * b;
                    s = denom > 1e-6f ? Math.Clamp((b * f - c * e) / denom, 0f, 1f) : 0f;
                    t = (b * s + f) / e;
                    if (t < 0f)
                    {
                        t = 0f;
                        s = Math.Clamp(-c / a, 0f, 1f);
                    }
                    else if (t > 1f)
                    {
                        t = 1f;
                        s = Math.Clamp((b - c) / a, 0f, 1f);
                    }
                }
            }

            c1 = p1 + d1 * s;
            c2 = p2 + d2 * t;
        }

        private static void ClosestPointsPanelToSegment(
            in BlueprintNodeSpec panel,
            Quaternion invPanelRot,
            Vector3 segA,
            Vector3 segB,
            out Vector3 onPanelWorld,
            out Vector3 onSegWorld)
        {
            Vector3 he = panel.HalfExtents;
            Vector3 lp0 = Vector3.Transform(segA - panel.Position, invPanelRot);
            Vector3 lp1 = Vector3.Transform(segB - panel.Position, invPanelRot);
            Vector3 ld = lp1 - lp0;

            // 1) Once 2D XZ kesim araligini bul (kiris/mertek panelin altindan geciyorsa tam temas noktasini verir)
            float tMin = 0f;
            float tMax = 1f;
            bool overlapsXZ = ClipAxisInterval(lp0.X, ld.X, -he.X, he.X, ref tMin, ref tMax) &&
                              ClipAxisInterval(lp0.Z, ld.Z, -he.Z, he.Z, ref tMin, ref tMax);

            Vector3 bestSegLoc;
            Vector3 bestBoxLoc;

            if (overlapsXZ)
            {
                float tHit = 0.5f * (tMin + tMax);
                if (MathF.Abs(ld.Y) > 1e-4f)
                {
                    tHit = Math.Clamp(-lp0.Y / ld.Y, tMin, tMax);
                }
                bestSegLoc = lp0 + ld * tHit;
                bestBoxLoc = ClampToBox(bestSegLoc, he);
            }
            else
            {
                // Disarida kalan segment icin en yakin nokta (t=0, t=1 ve kutu merkezine izdusumden iyilestir)
                float dLenSq = ld.LengthSquared();
                float tCent = dLenSq > 1e-6f ? Math.Clamp(-Vector3.Dot(lp0, ld) / dLenSq, 0f, 1f) : 0.5f;

                Vector3 s0 = lp0;
                Vector3 b0 = ClampToBox(s0, he);
                float d0 = Vector3.DistanceSquared(s0, b0);

                Vector3 s1 = lp1;
                Vector3 b1 = ClampToBox(s1, he);
                float d1 = Vector3.DistanceSquared(s1, b1);

                Vector3 sc = lp0 + ld * tCent;
                Vector3 bc = ClampToBox(sc, he);
                float dc = Vector3.DistanceSquared(sc, bc);

                bestSegLoc = s0; bestBoxLoc = b0;
                float bestD = d0;
                if (d1 < bestD) { bestD = d1; bestSegLoc = s1; bestBoxLoc = b1; }
                if (dc < bestD) { bestSegLoc = sc; bestBoxLoc = bc; }

                // 2 adim rafine et
                if (dLenSq > 1e-6f)
                {
                    for (int iter = 0; iter < 2; iter++)
                    {
                        float t = Math.Clamp(Vector3.Dot(bestBoxLoc - lp0, ld) / dLenSq, 0f, 1f);
                        bestSegLoc = lp0 + ld * t;
                        bestBoxLoc = ClampToBox(bestSegLoc, he);
                    }
                }
            }

            onPanelWorld = panel.Position + Vector3.Transform(bestBoxLoc, panel.Rotation);
            onSegWorld = panel.Position + Vector3.Transform(bestSegLoc, panel.Rotation);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool ClipAxisInterval(float p, float d, float minB, float maxB, ref float tMin, ref float tMax)
        {
            if (MathF.Abs(d) < 1e-6f)
            {
                return p >= minB && p <= maxB;
            }
            float invD = 1f / d;
            float t0 = (minB - p) * invD;
            float t1 = (maxB - p) * invD;
            if (t0 > t1) { float tmp = t0; t0 = t1; t1 = tmp; }
            if (t0 > tMin) tMin = t0;
            if (t1 < tMax) tMax = t1;
            return tMin <= tMax;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static Vector3 ClampToBox(Vector3 p, Vector3 he) => new Vector3(
            Math.Clamp(p.X, -he.X, he.X),
            Math.Clamp(p.Y, -he.Y, he.Y),
            Math.Clamp(p.Z, -he.Z, he.Z));

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void ComputeWorldAabb(
            Vector3 pos,
            Quaternion rot,
            Vector3 he,
            out Vector3 min,
            out Vector3 max)
        {
            Vector3 ax = Vector3.Transform(Vector3.UnitX, rot);
            Vector3 ay = Vector3.Transform(Vector3.UnitY, rot);
            Vector3 az = Vector3.Transform(Vector3.UnitZ, rot);
            float ex = MathF.Abs(ax.X) * he.X + MathF.Abs(ay.X) * he.Y + MathF.Abs(az.X) * he.Z;
            float ey = MathF.Abs(ax.Y) * he.X + MathF.Abs(ay.Y) * he.Y + MathF.Abs(az.Y) * he.Z;
            float ez = MathF.Abs(ax.Z) * he.X + MathF.Abs(ay.Z) * he.Y + MathF.Abs(az.Z) * he.Z;
            Vector3 ext = new Vector3(ex, ey, ez);
            min = pos - ext;
            max = pos + ext;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static int FloorCell(float coord) => (int)MathF.Floor(coord * InvSpatialCellSize);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static int HashCell(int cx, int cy, int cz)
        {
            unchecked
            {
                int h = (cx * 73856093) ^ (cy * 19349663) ^ (cz * 83492791);
                return h & GridBucketMask;
            }
        }

        private static void ResetSpatialGrid()
        {
            if (_tlsGridHead == null)
            {
                _tlsGridHead = new int[GridBucketCount];
                _tlsGridStamp = new int[GridBucketCount];
                _tlsGridGen = 0;
            }
            _tlsGridGen++;
            if (_tlsGridGen <= 0)
            {
                Array.Clear(_tlsGridStamp!, 0, GridBucketCount);
                _tlsGridGen = 1;
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void InsertGridEntry(int bucket, int nodeIdx, ref int entryCount)
        {
            if (_tlsGridNext == null || entryCount >= _tlsGridNext.Length)
            {
                int newCap = _tlsGridNext == null ? 4096 : _tlsGridNext.Length * 2;
                Array.Resize(ref _tlsGridNext, newCap);
                Array.Resize(ref _tlsGridNode, newCap);
            }
            int[] head = _tlsGridHead!;
            int[] stamp = _tlsGridStamp!;
            int gen = _tlsGridGen;
            if (stamp[bucket] != gen)
            {
                stamp[bucket] = gen;
                head[bucket] = -1;
            }
            int e = entryCount++;
            _tlsGridNode![e] = nodeIdx;
            _tlsGridNext![e] = head[bucket];
            head[bucket] = e;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static int NextPairStampGen()
        {
            _tlsPairGen++;
            if (_tlsPairGen <= 0)
            {
                Array.Clear(_tlsPairStamp!, 0, _tlsPairStamp!.Length);
                _tlsPairGen = 1;
            }
            return _tlsPairGen;
        }

        private static int NextPowerOfTwo(int value, int minCap)
        {
            int cap = minCap;
            while (cap < value && cap < (1 << 30))
            {
                cap <<= 1;
            }
            return cap < value ? value : cap;
        }

        private static void EnsureNodeBuffers(int n)
        {
            int cap = NextPowerOfTwo(n, 1024);
            if (_tlsSimPieces == null || _tlsSimPieces.Length < n)
            {
                int doubled = _tlsSimPieces != null && _tlsSimPieces.Length <= (1 << 29)
                    ? _tlsSimPieces.Length * 2
                    : cap;
                int newCap = _tlsSimPieces == null ? cap : NextPowerOfTwo(Math.Max(cap, doubled), 1024);
                _tlsSimPieces = new RigidStructurePiece[newCap];
                _tlsSoilList = new SoilEmbedProfile[newCap];
                _tlsHopDist = new int[newCap];
                _tlsQueue = new int[newCap];
                _tlsPostIndices = new int[newCap];
                _tlsAabbMin = new Vector3[newCap];
                _tlsAabbMax = new Vector3[newCap];
                _tlsAxisY = new Vector3[newCap];
                _tlsInvRot = new Quaternion[newCap];
                _tlsIsThinPanel = new byte[newCap];
                _tlsAdjHead = new int[newCap];
                _tlsPairStamp = new int[newCap];
                _tlsPairGen = 0;
            }
            if (_tlsFailureDiags == null)
            {
                _tlsFailureDiags = new BlueprintFailureDiagnostic[MaxStoredFailureDiagnostics];
            }
            if (_tlsBonds == null)
            {
                _tlsBonds = new CornerBond4Interface[NextPowerOfTwo(n * 8, 2048)];
            }
            if (_tlsAdjTo == null)
            {
                int edgeCap = NextPowerOfTwo(n * 16, 4096);
                _tlsAdjTo = new int[edgeCap];
                _tlsAdjNext = new int[edgeCap];
                _tlsAdjLoadBearing = new byte[edgeCap];
            }
        }

        private static void EnsureBondCapacity(int needed)
        {
            if (_tlsBonds == null || _tlsBonds.Length < needed)
            {
                int doubled = _tlsBonds != null && _tlsBonds.Length <= (1 << 29)
                    ? _tlsBonds.Length * 2
                    : needed;
                int newCap = NextPowerOfTwo(Math.Max(needed, doubled), 2048);
                Array.Resize(ref _tlsBonds, newCap);
            }
        }

        private static void EnsureAdjEdgeCapacity(int needed)
        {
            if (_tlsAdjTo == null || _tlsAdjTo.Length < needed)
            {
                int doubled = _tlsAdjTo != null && _tlsAdjTo.Length <= (1 << 29)
                    ? _tlsAdjTo.Length * 2
                    : needed;
                int newCap = NextPowerOfTwo(Math.Max(needed, doubled), 4096);
                Array.Resize(ref _tlsAdjTo, newCap);
                Array.Resize(ref _tlsAdjNext, newCap);
                Array.Resize(ref _tlsAdjLoadBearing, newCap);
            }
        }
    }
}
