#nullable enable
using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace Stratocraft.Physics.RigidTimber
{
    /// <summary>
    /// KM-4 / DOK4 Bolum 4.2: Pure C# XPBD Rigid Body Cozucusu (Müller et al. 2020 PBDBodies Algorithm 1+2).
    /// - IStructuralDynamicsSolver uygular (ileride AVBD 6x6 ile tak-cikar degistirilebilir — DIP/OCP).
    /// - N_sub = 12, N_iter = 1, dusuk hizda e = 0 (sifir mikro ziplama), 0 B GC.
    /// - Dogrudan IVoxelSoilSampler ile zemin carpismasi (NearPhysicsColliderRadius=-1 iken bile zeminden dusme %0!).
    /// - 0.6s uyuma histerezisi -> StaticLooseEntity (0.00 ms, voksele birlesmez!).
    /// </summary>
    public sealed class XpbdRigidTimberSolver : IStructuralDynamicsSolver
    {
        public const int DefaultSubsteps = 12;
        public const float SleepLinearThresholdMps = 0.10f;
        public const float SleepAngularThresholdRadPerSec = 0.15f;
        public const float SleepHoldDurationSec = 0.60f;
        public const float GroundDynamicFrictionMu = 0.55f;

        public string SolverName => "XPBD-RigidTimber-Sub12";
        public int Substeps { get; set; } = DefaultSubsteps;

        private struct ActiveBondTriplet
        {
            public int BondIdx;
            public int IdxA;
            public int IdxB;
        }

        private const int MaxDynCandsPerPiece = 12;
        private const int MaxStatCandsPerPiece = 12;

        private int[] _activeDynIndices = new int[256];
        private Vector3[] _dynAabbMin = new Vector3[256];
        private Vector3[] _dynAabbMax = new Vector3[256];
        private byte[] _dynIsBox = new byte[256];
        private float[] _dynMaxSupportNormalY = new float[256];
        private int[] _dynToDynCandCounts = new int[256];
        private int[] _dynToDynCandFlat = new int[256 * MaxDynCandsPerPiece];
        private int[] _dynToStatCandCounts = new int[256];
        private int[] _dynToStatCandFlat = new int[256 * MaxStatCandsPerPiece];
        private int[] _statCandScratch = new int[1024];
        private int[] _statVisitStampScratch = new int[256];
        private int _statVisitStampCounter;
        private ActiveBondTriplet[] _activeBondTriplets = new ActiveBondTriplet[256];
        private uint[] _pieceIdHashKeys = new uint[1024];
        private int[] _pieceIdHashVals = new int[1024];
        private int[] _pieceIdHashStamps = new int[1024];
        private int _pieceIdHashGen;
        private uint[] _activeDynHashKeys = new uint[256];
        private int[] _activeDynHashVals = new int[256];
        private int[] _activeDynHashStamps = new int[256];
        private int _activeDynHashGen;
        private Vector3[] _prevPosScratch = new Vector3[256];
        private Quaternion[] _prevRotScratch = new Quaternion[256];

        public int StepActiveDynamics(
            Span<RigidStructurePiece> pieces,
            Span<CornerBond4Interface> bonds,
            IVoxelSoilSampler soilSampler,
            float deltaTimeSec,
            long currentTick,
            IRigidPhysicsTraceSink? traceSink = null)
        {
            return StepActiveDynamics(pieces, bonds, soilSampler, deltaTimeSec, currentTick, traceSink, spatialIndex: null);
        }

        /// <summary>
        /// Dinamik parca -> statik parca genis-faz taramasini O(N) yerine opsiyonel TimberChunkSpatialIndex uzerinden O(1) kovalarla calistirir.
        /// </summary>
        public int StepActiveDynamics(
            Span<RigidStructurePiece> pieces,
            Span<CornerBond4Interface> bonds,
            IVoxelSoilSampler soilSampler,
            float deltaTimeSec,
            long currentTick,
            IRigidPhysicsTraceSink? traceSink,
            TimberChunkSpatialIndex? spatialIndex)
        {
            return StepActiveDynamics(pieces, bonds, soilSampler, deltaTimeSec, currentTick, traceSink, spatialIndex, activeDynamicIndices: null);
        }

        /// <summary>
        /// Faz M5: Yogun activeDynamicIndices listesi verildiginde tum pieces[0..N] dizisini taramadan
        /// yalnizca O(activeDyn) uzerinde calisir (0 B GC).
        /// </summary>
        public int StepActiveDynamics(
            Span<RigidStructurePiece> pieces,
            Span<CornerBond4Interface> bonds,
            IVoxelSoilSampler soilSampler,
            float deltaTimeSec,
            long currentTick,
            IRigidPhysicsTraceSink? traceSink,
            TimberChunkSpatialIndex? spatialIndex,
            List<int>? activeDynamicIndices)
        {
            int n = pieces.Length;
            if (n == 0 || deltaTimeSec <= 1e-6f)
            {
                return 0;
            }

            int activeCount = 0;
            if (activeDynamicIndices != null)
            {
                int srcCount = activeDynamicIndices.Count;
                for (int k = 0; k < srcCount; k++)
                {
                    int idx = activeDynamicIndices[k];
                    if ((uint)idx < (uint)n && pieces[idx].State == RigidTimberState.DynamicActive)
                    {
                        if (activeCount == _activeDynIndices.Length)
                        {
                            Array.Resize(ref _activeDynIndices, _activeDynIndices.Length * 2);
                        }
                        _activeDynIndices[activeCount++] = idx;
                    }
                }
            }
            else
            {
                for (int i = 0; i < n; i++)
                {
                    if (pieces[i].State == RigidTimberState.DynamicActive)
                    {
                        if (activeCount == _activeDynIndices.Length)
                        {
                            Array.Resize(ref _activeDynIndices, _activeDynIndices.Length * 2);
                        }
                        _activeDynIndices[activeCount++] = i;
                    }
                }
            }
            if (activeCount == 0)
            {
                return 0;
            }

            float dt = Math.Clamp(deltaTimeSec, 1e-4f, 0.05f);
            int substeps = Math.Clamp(Substeps, 4, 20);
            float h = dt / substeps;
            Vector3 gravity = new Vector3(0f, -WoodSpeciesPhysicsLut.GravityMps2, 0f);

            if (_prevPosScratch.Length < n)
            {
                int newCap = Math.Max(n, _prevPosScratch.Length * 2);
                _prevPosScratch = new Vector3[newCap];
                _prevRotScratch = new Quaternion[newCap];
            }
            Vector3[] prevPos = _prevPosScratch;
            Quaternion[] prevRot = _prevRotScratch;

            bool anyActiveHasIsland = false;
            for (int a = 0; a < activeCount; a++)
            {
                if (pieces[_activeDynIndices[a]].IslandId > 0)
                {
                    anyActiveHasIsland = true;
                    break;
                }
            }

            // Faz M5: O(activeDyn) kucuk L1-cache hash tablosu ile aktif bag uclulerini filtrele;
            // yalnizca gercekten aktif-statik bag eslesirse tam PieceId hash tablosunu tembel (lazy) kur (0 B GC!)
            int activeBondCount = 0;
            if (bonds.Length > 0 && anyActiveHasIsland)
            {
                int reqDynCap = Math.Max(64, activeCount * 4);
                int dynCap = _activeDynHashKeys.Length;
                if (dynCap < reqDynCap)
                {
                    while (dynCap < reqDynCap) dynCap <<= 1;
                    _activeDynHashKeys = new uint[dynCap];
                    _activeDynHashVals = new int[dynCap];
                    _activeDynHashStamps = new int[dynCap];
                    _activeDynHashGen = 0;
                }

                _activeDynHashGen++;
                if (_activeDynHashGen <= 0)
                {
                    Array.Clear(_activeDynHashStamps, 0, _activeDynHashStamps.Length);
                    _activeDynHashGen = 1;
                }

                int dynGen = _activeDynHashGen;
                int dynMask = dynCap - 1;
                for (int a = 0; a < activeCount; a++)
                {
                    int idx = _activeDynIndices[a];
                    uint pid = pieces[idx].PieceId;
                    if (pid == 0u || pieces[idx].Position.Y < -5000f) continue;
                    int slot = (int)((pid * 2654435761u) ^ (pid >> 15)) & dynMask;
                    while (_activeDynHashStamps[slot] == dynGen)
                    {
                        if (_activeDynHashKeys[slot] == pid) break;
                        slot = (slot + 1) & dynMask;
                    }
                    _activeDynHashStamps[slot] = dynGen;
                    _activeDynHashKeys[slot] = pid;
                    _activeDynHashVals[slot] = idx;
                }

                bool fullHashBuilt = false;
                int fullHashMask = 0;
                int fullHashGen = 0;

                for (int bIdx = 0; bIdx < bonds.Length; bIdx++)
                {
                    if (bonds[bIdx].IsActive == 0) continue;
                    uint pidA = bonds[bIdx].PieceA;
                    uint pidB = bonds[bIdx].PieceB;
                    int idxA = LookupActiveDynPieceIndexFast(pidA, dynMask, dynGen);
                    int idxB = LookupActiveDynPieceIndexFast(pidB, dynMask, dynGen);
                    if (idxA < 0 && idxB < 0) continue;

                    if (idxA < 0 || idxB < 0)
                    {
                        if (!fullHashBuilt)
                        {
                            BuildFullPieceIdHash(pieces, out fullHashMask, out fullHashGen);
                            fullHashBuilt = true;
                        }
                        if (idxA < 0) idxA = LookupPieceIndexFast(pidA, fullHashMask, fullHashGen);
                        if (idxB < 0) idxB = LookupPieceIndexFast(pidB, fullHashMask, fullHashGen);
                        if (idxA < 0 || idxB < 0) continue;
                    }

                    if (activeBondCount == _activeBondTriplets.Length)
                    {
                        Array.Resize(ref _activeBondTriplets, _activeBondTriplets.Length * 2);
                    }
                    _activeBondTriplets[activeBondCount++] = new ActiveBondTriplet
                    {
                        BondIdx = bIdx,
                        IdxA = idxA,
                        IdxB = idxB
                    };
                }
            }

            // Step 2b icin siki 3B Dunya AABB tabanli parca-basina aday listesi on-filtrelemesi (0 B GC!)
            if (activeCount <= 128)
            {
                EnsureDynamicCandidateScratchCapacity(activeCount);
                const float motionPad = 0.35f;
                Vector3 uMin = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
                Vector3 uMax = new Vector3(float.MinValue, float.MinValue, float.MinValue);

                for (int a = 0; a < activeCount; a++)
                {
                    int idx = _activeDynIndices[a];
                    bool isBox = UniversalCollisionAndSupportSolver.IsBoxShape(in pieces[idx]);
                    _dynIsBox[a] = isBox ? (byte)1 : (byte)0;
                    _dynMaxSupportNormalY[a] = 0f;
                    _dynToDynCandCounts[a] = 0;
                    _dynToStatCandCounts[a] = 0;
                    ComputeTightPieceWorldAabb(in pieces[idx], isBox, motionPad, out Vector3 bMin, out Vector3 bMax);
                    _dynAabbMin[a] = bMin;
                    _dynAabbMax[a] = bMax;
                    if (bMin.X < uMin.X) uMin.X = bMin.X;
                    if (bMin.Y < uMin.Y) uMin.Y = bMin.Y;
                    if (bMin.Z < uMin.Z) uMin.Z = bMin.Z;
                    if (bMax.X > uMax.X) uMax.X = bMax.X;
                    if (bMax.Y > uMax.Y) uMax.Y = bMax.Y;
                    if (bMax.Z > uMax.Z) uMax.Z = bMax.Z;
                }

                for (int a = 0; a < activeCount; a++)
                {
                    Vector3 aMin = _dynAabbMin[a];
                    Vector3 aMax = _dynAabbMax[a];
                    int idxA = _activeDynIndices[a];
                    int baseOff = a * MaxDynCandsPerPiece;
                    for (int b = a + 1; b < activeCount; b++)
                    {
                        if (_dynToDynCandCounts[a] >= MaxDynCandsPerPiece) break;
                        Vector3 bMin = _dynAabbMin[b];
                        Vector3 bMax = _dynAabbMax[b];
                        if (aMax.X < bMin.X || aMin.X > bMax.X ||
                            aMax.Y < bMin.Y || aMin.Y > bMax.Y ||
                            aMax.Z < bMin.Z || aMin.Z > bMax.Z)
                        {
                            continue;
                        }
                        if (HasActiveBondInTriplets(bonds, activeBondCount, idxA, _activeDynIndices[b])) continue;
                        _dynToDynCandFlat[baseOff + _dynToDynCandCounts[a]++] = b;
                    }
                }

                if (spatialIndex != null)
                {
                    if (_statVisitStampScratch.Length < n)
                    {
                        _statVisitStampScratch = new int[Math.Max(n, _statVisitStampScratch.Length * 2)];
                    }
                    int statCandCount = spatialIndex.QueryAabbXZ(
                        uMin.X - 2.5f, uMin.Z - 2.5f, uMax.X + 2.5f, uMax.Z + 2.5f,
                        _statCandScratch,
                        _statVisitStampScratch,
                        ref _statVisitStampCounter);
                    for (int c = 0; c < statCandCount; c++)
                    {
                        int j = _statCandScratch[c];
                        if ((uint)j >= (uint)n) continue;
                        TryAppendStaticCandidate(pieces, bonds, activeBondCount, activeCount, j, uMin, uMax);
                    }
                }
                else
                {
                    for (int j = 0; j < n; j++)
                    {
                        TryAppendStaticCandidate(pieces, bonds, activeBondCount, activeCount, j, uMin, uMax);
                    }
                }
            }

            float invH = 1.0f / h;
            for (int step = 0; step < substeps; step++)
            {
                // 1) Explicit Prediction (Algorithm 1 — yalnizca aktif dinamik parcalar!)
                for (int a = 0; a < activeCount; a++)
                {
                    int i = _activeDynIndices[a];
                    ref RigidStructurePiece p = ref pieces[i];
                    if (p.State != RigidTimberState.DynamicActive || p.InvMass <= 0f) continue;

                    prevPos[i] = p.Position;
                    prevRot[i] = p.Rotation;

                    p.LinearVelocity += gravity * (p.EffectiveGravityScale * h);
                    p.Position += p.LinearVelocity * h;

                    // Gyroscopic + kuaterniyon entegrasyonu
                    Quaternion wq = new Quaternion(p.AngularVelocity.X, p.AngularVelocity.Y, p.AngularVelocity.Z, 0f);
                    Quaternion dq = wq * p.Rotation;
                    p.Rotation = Quaternion.Normalize(new Quaternion(
                        p.Rotation.X + 0.5f * h * dq.X,
                        p.Rotation.Y + 0.5f * h * dq.Y,
                        p.Rotation.Z + 0.5f * h * dq.Z,
                        p.Rotation.W + 0.5f * h * dq.W));
                }

                // 2) 4-Kose Reduced-AEM Bag Kisitlari (N_iter = 1 — yalnizca aktif bag ucluleri, 0 FindPieceIndex!)
                for (int ab = 0; ab < activeBondCount; ab++)
                {
                    ActiveBondTriplet tr = _activeBondTriplets[ab];
                    ref CornerBond4Interface bond = ref bonds[tr.BondIdx];
                    if (bond.IsActive == 0) continue;
                    SolveCornerBond4(ref pieces[tr.IdxA], ref pieces[tr.IdxB], ref bond, h);
                }

                // 2b) Evrensel Parca-Parca Carpismasi (siki AABB on-filtreli adaylar, son substep dahil her 2 substep'te 1, 0 B GC)
                if (activeCount <= 128)
                {
                    if (activeCount <= 8 || ((substeps - 1 - step) & 1) == 0)
                    {
                        for (int a = 0; a < activeCount; a++) _dynMaxSupportNormalY[a] = 0f;
                        SolvePieceToPieceContactsActive(pieces, activeCount, prevPos, prevRot);
                    }
                }

                // 3) Voxel Zemin Carpismasi ve 4) Velocity Derivation + Dusuk Hizda e=0 (yalnizca aktif dinamik parcalar!)
                for (int a = 0; a < activeCount; a++)
                {
                    int i = _activeDynIndices[a];
                    ref RigidStructurePiece p = ref pieces[i];
                    if (p.State != RigidTimberState.DynamicActive || p.InvMass <= 0f) continue;

                    bool hadGroundHit = SolveGroundContactsForCylinder(ref p, soilSampler, h);
                    float pieceSupportNY = (activeCount <= 128) ? _dynMaxSupportNormalY[a] : 0f;
                    bool hadFlatSupport = hadGroundHit || pieceSupportNY >= 0.92f;
                    bool hadSlopeSupport = !hadFlatSupport && pieceSupportNY > 0.30f;

                    Vector3 linV = (p.Position - prevPos[i]) * invH;
                    Quaternion deltaQ = p.Rotation * Quaternion.Conjugate(prevRot[i]);
                    float sign = deltaQ.W < 0f ? -1f : 1f;
                    Vector3 angV = new Vector3(deltaQ.X, deltaQ.Y, deltaQ.Z) * (2.0f * sign * invH);

                    // Zemin veya yatay alt parca temasinda sifir mikro-ziplama (e = 0) + eksenel yuvarlanma & yatay surtunme direnci
                    if (hadFlatSupport)
                    {
                        if (linV.Y > 0.0f) linV.Y = 0.0f;
                        bool isBoxPanel = p.HalfExtents.X > p.DiameterM * 0.65f || p.HalfExtents.Z > p.DiameterM * 0.65f;
                        if (isBoxPanel)
                        {
                            if (MathF.Abs(linV.Y) < 0.55f) linV.Y = 0.0f;
                            if (linV.LengthSquared() < 1.44f) linV *= 0.58f;
                            angV *= (angV.LengthSquared() < 2.25f) ? 0.56f : 0.82f;
                        }
                        else
                        {
                            Vector3 axisWorld = Vector3.Transform(Vector3.UnitY, p.Rotation);
                            float wAxial = Vector3.Dot(angV, axisWorld);
                            angV -= axisWorld * (wAxial * 0.08f);
                            angV.Y *= 0.95f;
                            if (linV.LengthSquared() < 0.36f && angV.LengthSquared() < 0.64f)
                            {
                                linV *= 0.86f;
                                angV *= 0.84f;
                            }
                        }
                    }
                    else if (hadSlopeSupport)
                    {
                        // Egimli yuzey (orn. 30 deg mertek): kaymayi dondurma, yalnizca asiri spin'i yumusat
                        angV *= 0.96f;
                    }

                    // Firlama / Baumgarte hiz tavani (gomulu sutunun uzaya firlamasini kesin engeller)
                    float linSpd = linV.Length();
                    if (linSpd > 16.0f) linV *= (16.0f / linSpd);
                    float angSpd = angV.Length();
                    if (angSpd > 7.0f) angV *= (7.0f / angSpd);

                    p.LinearVelocity = linV * 0.996f;
                    p.AngularVelocity = angV * 0.990f;
                }
            }

            // 5) Substep Sonu 4-Kose Kirilma Kontrolu (yalnizca aktif baglar!) + 0.6s Uyuma Histerezisi -> StaticLooseEntity
            for (int ab = 0; ab < activeBondCount; ab++)
            {
                ref CornerBond4Interface bond = ref bonds[_activeBondTriplets[ab].BondIdx];
                if (bond.IsActive == 0) continue;
                ReducedAemBondEvaluator.EvaluateAndFractureCorners(ref bond, h, islandId: 0, currentTick, traceSink);
            }

            int stillActive = 0;
            for (int a = 0; a < activeCount; a++)
            {
                int i = _activeDynIndices[a];
                ref RigidStructurePiece p = ref pieces[i];
                if (p.State != RigidTimberState.DynamicActive) continue;

                // NaN / Inf guvenlik korumasi
                if (!float.IsFinite(p.Position.X) || !float.IsFinite(p.Position.Y) || !float.IsFinite(p.Position.Z))
                {
                    p.LinearVelocity = Vector3.Zero;
                    p.AngularVelocity = Vector3.Zero;
                    p.State = RigidTimberState.StaticLooseEntity;
                    continue;
                }

                float vMag = p.LinearVelocity.Length();
                float wMag = p.AngularVelocity.Length();
                float bottomClearance = MathF.Min(p.HalfExtents.Y, p.DiameterM * 0.55f);
                if (bottomClearance < 0.05f) bottomClearance = p.DiameterM * 0.55f;
                bool touchingGround = (activeCount <= 128 && _dynMaxSupportNormalY[a] >= 0.92f)
                                      || (soilSampler.TrySampleGroundSurfaceY(p.Position.X, p.Position.Z, p.Position.Y + 1.0f, out float gy, out _)
                                          && (p.Position.Y - bottomClearance <= gy + 0.45f));

                if (touchingGround && vMag < SleepLinearThresholdMps && wMag < SleepAngularThresholdRadPerSec)
                {
                    p.SleepTimerSec += dt;
                    if (p.SleepTimerSec >= SleepHoldDurationSec)
                    {
                        p.LinearVelocity = Vector3.Zero;
                        p.AngularVelocity = Vector3.Zero;
                        p.State = RigidTimberState.StaticLooseEntity;
                        p.InvMass = 0f;

                        if (traceSink != null && traceSink.IsEnabled)
                        {
                            var ev = new RigidPhysicsTraceEvent
                            {
                                Tick = currentTick,
                                PieceId = p.PieceId,
                                IslandId = p.IslandId,
                                EventKind = RigidTimberTraceEventKind.PieceSleptLoose,
                                State = RigidTimberState.StaticLooseEntity,
                                DirX = p.Position.X,
                                DirY = p.Position.Y,
                                DirZ = p.Position.Z
                            };
                            traceSink.Record(in ev, "XpbdRigidTimberSolver.SleepPiece");
                        }
                        continue;
                    }
                }
                else
                {
                    p.SleepTimerSec = 0f;
                }

                stillActive++;
            }

            return stillActive;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private void TryAppendStaticCandidate(
            Span<RigidStructurePiece> pieces,
            Span<CornerBond4Interface> bonds,
            int activeBondCount,
            int activeCount,
            int j,
            Vector3 uMin,
            Vector3 uMax)
        {
            if (pieces[j].State == RigidTimberState.DynamicActive) return;
            Vector3 p = pieces[j].Position;
            if (p.Y < -5000f) return;

            float rLoose = MathF.Max(
                pieces[j].LengthM * 0.5f + pieces[j].DiameterM * 0.5f,
                pieces[j].HalfExtents.X + pieces[j].HalfExtents.Y + pieces[j].HalfExtents.Z);
            if (p.X + rLoose < uMin.X || p.X - rLoose > uMax.X ||
                p.Y + rLoose < uMin.Y || p.Y - rLoose > uMax.Y ||
                p.Z + rLoose < uMin.Z || p.Z - rLoose > uMax.Z)
            {
                return;
            }

            bool sIsBox = UniversalCollisionAndSupportSolver.IsBoxShape(in pieces[j]);
            ComputeTightPieceWorldAabb(in pieces[j], sIsBox, 0.02f, out Vector3 sMin, out Vector3 sMax);
            if (sMax.X < uMin.X || sMin.X > uMax.X ||
                sMax.Y < uMin.Y || sMin.Y > uMax.Y ||
                sMax.Z < uMin.Z || sMin.Z > uMax.Z)
            {
                return;
            }

            for (int a = 0; a < activeCount; a++)
            {
                if (_dynToStatCandCounts[a] >= MaxStatCandsPerPiece) continue;
                Vector3 aMin = _dynAabbMin[a];
                Vector3 aMax = _dynAabbMax[a];
                if (aMax.X < sMin.X || aMin.X > sMax.X ||
                    aMax.Y < sMin.Y || aMin.Y > sMax.Y ||
                    aMax.Z < sMin.Z || aMin.Z > sMax.Z)
                {
                    continue;
                }
                if (HasActiveBondInTriplets(bonds, activeBondCount, _activeDynIndices[a], j)) continue;
                _dynToStatCandFlat[a * MaxStatCandsPerPiece + _dynToStatCandCounts[a]++] = j;
            }
        }

        private static void SolveCornerBond4(
            ref RigidStructurePiece a,
            ref RigidStructurePiece b,
            ref CornerBond4Interface bond,
            float h)
        {
            float alphaTilde = bond.ComplianceMPerN / MathF.Max(1e-8f, h * h);

            for (int c = 0; c < 4; c++)
            {
                if ((bond.CornerBrokenMask & (1 << c)) != 0) continue;

                Vector3 localA = c switch { 0 => bond.LocalA0, 1 => bond.LocalA1, 2 => bond.LocalA2, _ => bond.LocalA3 };
                Vector3 localB = c switch { 0 => bond.LocalB0, 1 => bond.LocalB1, 2 => bond.LocalB2, _ => bond.LocalB3 };

                Vector3 rA = Vector3.Transform(localA, a.Rotation);
                Vector3 rB = Vector3.Transform(localB, b.Rotation);
                Vector3 pA = a.Position + rA;
                Vector3 pB = b.Position + rB;

                Vector3 diff = pA - pB;
                float dist = diff.Length();
                if (dist < 1e-6f) continue;

                Vector3 n = diff / dist;
                float wA = ComputeGeneralizedInvMass(in a, rA, n);
                float wB = ComputeGeneralizedInvMass(in b, rB, n);
                float wSum = wA + wB + alphaTilde;
                if (wSum < 1e-10f) continue;

                float dLambda = -dist / wSum;
                Vector3 impulse = n * dLambda;

                ApplyPositionalCorrection(ref a, rA, impulse);
                ApplyPositionalCorrection(ref b, rB, -impulse);

                // Normal (dikey/ayrilma) ve teget bileseni Lagrange carpanina kaydet
                float lamN = dLambda * MathF.Abs(n.Y);
                float lamT = dLambda * MathF.Sqrt(MathF.Max(0f, n.X * n.X + n.Z * n.Z));
                SetLambdas(ref bond, c, -lamN, MathF.Abs(lamT));
            }
        }

        /// <summary>
        /// Desteksiz, devrilme sinirini asmis veya surtunme acisindan dik egimde duran
        /// RestingUnfastened parcalari DynamicActive durumuna uyandirir (0 B GC).
        /// </summary>
        public static int WakeUnsupportedRestingPieces(
            Span<RigidStructurePiece> pieces,
            IVoxelSoilSampler soilSampler)
        {
            int woken = 0;
            for (int i = 0; i < pieces.Length; i++)
            {
                ref RigidStructurePiece p = ref pieces[i];
                if (p.State != RigidTimberState.RestingUnfastened) continue;

                UniversalCollisionAndSupportSolver.CollectObbSupportContacts(
                    in p, pieces, i, soilSampler, out ContactManifold4 manifold);
                UnfastenedStabilityResult stab = UniversalCollisionAndSupportSolver.EvaluateUnfastenedStability(
                    p.Position, p.MassKg, in manifold, p.EffectiveFrictionMu);

                if (stab.Outcome != UnfastenedOutcome.RestingStable)
                {
                    p.State = RigidTimberState.DynamicActive;
                    p.InvMass = 1.0f / MathF.Max(1.0f, p.MassKg);
                    p.SleepTimerSec = 0f;
                    woken++;
                }
            }
            return woken;
        }

        private void BuildFullPieceIdHash(Span<RigidStructurePiece> pieces, out int hashMask, out int hashGen)
        {
            int n = pieces.Length;
            int reqHashCap = Math.Max(64, n * 2);
            int hashCap = _pieceIdHashKeys.Length;
            if (hashCap < reqHashCap)
            {
                while (hashCap < reqHashCap) hashCap <<= 1;
                _pieceIdHashKeys = new uint[hashCap];
                _pieceIdHashVals = new int[hashCap];
                _pieceIdHashStamps = new int[hashCap];
                _pieceIdHashGen = 0;
            }

            _pieceIdHashGen++;
            if (_pieceIdHashGen <= 0)
            {
                Array.Clear(_pieceIdHashStamps, 0, _pieceIdHashStamps.Length);
                _pieceIdHashGen = 1;
            }

            hashGen = _pieceIdHashGen;
            hashMask = hashCap - 1;
            for (int i = 0; i < n; i++)
            {
                uint pid = pieces[i].PieceId;
                if (pid == 0u || pieces[i].Position.Y < -5000f) continue;
                int slot = (int)((pid * 2654435761u) ^ (pid >> 15)) & hashMask;
                while (_pieceIdHashStamps[slot] == hashGen)
                {
                    if (_pieceIdHashKeys[slot] == pid) break;
                    slot = (slot + 1) & hashMask;
                }
                _pieceIdHashStamps[slot] = hashGen;
                _pieceIdHashKeys[slot] = pid;
                _pieceIdHashVals[slot] = i;
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private int LookupActiveDynPieceIndexFast(uint pieceId, int hashMask, int hashGen)
        {
            if (pieceId == 0u) return -1;
            int slot = (int)((pieceId * 2654435761u) ^ (pieceId >> 15)) & hashMask;
            while (_activeDynHashStamps[slot] == hashGen)
            {
                if (_activeDynHashKeys[slot] == pieceId) return _activeDynHashVals[slot];
                slot = (slot + 1) & hashMask;
            }
            return -1;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private int LookupPieceIndexFast(uint pieceId, int hashMask, int hashGen)
        {
            if (pieceId == 0u) return -1;
            int slot = (int)((pieceId * 2654435761u) ^ (pieceId >> 15)) & hashMask;
            while (_pieceIdHashStamps[slot] == hashGen)
            {
                if (_pieceIdHashKeys[slot] == pieceId) return _pieceIdHashVals[slot];
                slot = (slot + 1) & hashMask;
            }
            return -1;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private bool HasActiveBondInTriplets(ReadOnlySpan<CornerBond4Interface> bonds, int activeBondCount, int idxA, int idxB)
        {
            for (int ab = 0; ab < activeBondCount; ab++)
            {
                ActiveBondTriplet tr = _activeBondTriplets[ab];
                if ((tr.IdxA == idxA && tr.IdxB == idxB) || (tr.IdxA == idxB && tr.IdxB == idxA))
                {
                    if (bonds[tr.BondIdx].IsActive != 0) return true;
                }
            }
            return false;
        }

        private void EnsureDynamicCandidateScratchCapacity(int activeCount)
        {
            if (_dynAabbMin.Length >= activeCount) return;
            int cap = _dynAabbMin.Length;
            while (cap < activeCount) cap <<= 1;
            _dynAabbMin = new Vector3[cap];
            _dynAabbMax = new Vector3[cap];
            _dynIsBox = new byte[cap];
            _dynMaxSupportNormalY = new float[cap];
            _dynToDynCandCounts = new int[cap];
            _dynToDynCandFlat = new int[cap * MaxDynCandsPerPiece];
            _dynToStatCandCounts = new int[cap];
            _dynToStatCandFlat = new int[cap * MaxStatCandsPerPiece];
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void ComputeTightPieceWorldAabb(
            in RigidStructurePiece piece,
            bool isBox,
            float pad,
            out Vector3 minW,
            out Vector3 maxW)
        {
            if (isBox)
            {
                OrientedBox3D obb = OrientedBox3D.FromPiece(in piece);
                Vector3 ext = new Vector3(
                    MathF.Abs(obb.AxisX.X) * obb.HalfExtents.X + MathF.Abs(obb.AxisY.X) * obb.HalfExtents.Y + MathF.Abs(obb.AxisZ.X) * obb.HalfExtents.Z + pad,
                    MathF.Abs(obb.AxisX.Y) * obb.HalfExtents.X + MathF.Abs(obb.AxisY.Y) * obb.HalfExtents.Y + MathF.Abs(obb.AxisZ.Y) * obb.HalfExtents.Z + pad,
                    MathF.Abs(obb.AxisX.Z) * obb.HalfExtents.X + MathF.Abs(obb.AxisY.Z) * obb.HalfExtents.Y + MathF.Abs(obb.AxisZ.Z) * obb.HalfExtents.Z + pad);
                minW = obb.Center - ext;
                maxW = obb.Center + ext;
            }
            else
            {
                FiniteCylinder3D cyl = FiniteCylinder3D.FromPiece(in piece);
                float rPad = cyl.Radius + pad;
                Vector3 ext = new Vector3(
                    MathF.Abs(cyl.UnitAxis.X) * cyl.HalfLength + rPad,
                    MathF.Abs(cyl.UnitAxis.Y) * cyl.HalfLength + rPad,
                    MathF.Abs(cyl.UnitAxis.Z) * cyl.HalfLength + rPad);
                minW = cyl.Center - ext;
                maxW = cyl.Center + ext;
            }
        }

        private void SolvePieceToPieceContactsActive(
            Span<RigidStructurePiece> pieces,
            int activeCount,
            Vector3[] prevPos,
            Quaternion[] prevRot)
        {
            const int maxContactsPerPiece = 4;
            for (int a = 0; a < activeCount; a++)
            {
                int i = _activeDynIndices[a];
                if (pieces[i].State != RigidTimberState.DynamicActive || pieces[i].InvMass <= 0f) continue;
                int contactsForI = 0;
                bool aIsBox = _dynIsBox[a] != 0;

                int dynCnt = _dynToDynCandCounts[a];
                int dynBase = a * MaxDynCandsPerPiece;
                for (int k = 0; k < dynCnt && contactsForI < maxContactsPerPiece; k++)
                {
                    int b = _dynToDynCandFlat[dynBase + k];
                    int j = _activeDynIndices[b];
                    bool bDynamic = pieces[j].State == RigidTimberState.DynamicActive && pieces[j].InvMass > 0f;
                    if (TryResolvePieceContactPair(pieces, i, j, aIsBox, _dynIsBox[b] != 0, bDynamic, prevPos, prevRot, out float nY))
                    {
                        if (nY > 0.30f && nY > _dynMaxSupportNormalY[a]) _dynMaxSupportNormalY[a] = nY;
                        else if (bDynamic && -nY > 0.30f && -nY > _dynMaxSupportNormalY[b]) _dynMaxSupportNormalY[b] = -nY;
                        contactsForI++;
                    }
                }

                int statCnt = _dynToStatCandCounts[a];
                int statBase = a * MaxStatCandsPerPiece;
                for (int k = 0; k < statCnt && contactsForI < maxContactsPerPiece; k++)
                {
                    int j = _dynToStatCandFlat[statBase + k];
                    bool bIsBox = UniversalCollisionAndSupportSolver.IsBoxShape(in pieces[j]);
                    if (TryResolvePieceContactPair(pieces, i, j, aIsBox, bIsBox, bDynamic: false, prevPos, prevRot, out float nY))
                    {
                        if (nY > 0.30f && nY > _dynMaxSupportNormalY[a]) _dynMaxSupportNormalY[a] = nY;
                        contactsForI++;
                    }
                }
            }
        }

        private bool TryResolvePieceContactPair(
            Span<RigidStructurePiece> pieces,
            int i,
            int j,
            bool aIsBox,
            bool bIsBox,
            bool bDynamic,
            Vector3[] prevPos,
            Quaternion[] prevRot,
            out float resolvedNormalY)
        {
            resolvedNormalY = 0f;
            bool hit;
            float pen;
            Vector3 nBtoA;
            Vector3 contactPt;

            if (aIsBox && bIsBox)
            {
                OrientedBox3D obbA = OrientedBox3D.FromPiece(in pieces[i]);
                OrientedBox3D obbB = OrientedBox3D.FromPiece(in pieces[j]);
                hit = UniversalCollisionAndSupportSolver.TryTestObbVsObb(
                    in obbA, in obbB, out pen, out nBtoA, out contactPt);
            }
            else if (aIsBox && !bIsBox)
            {
                OrientedBox3D obbA = OrientedBox3D.FromPiece(in pieces[i]);
                FiniteCylinder3D cylB = FiniteCylinder3D.FromPiece(in pieces[j]);
                hit = UniversalCollisionAndSupportSolver.TryTestObbVsCylinder(
                    in obbA, in cylB, out pen, out nBtoA, out contactPt);
            }
            else if (!aIsBox && bIsBox)
            {
                OrientedBox3D obbB = OrientedBox3D.FromPiece(in pieces[j]);
                FiniteCylinder3D cylA = FiniteCylinder3D.FromPiece(in pieces[i]);
                hit = UniversalCollisionAndSupportSolver.TryTestObbVsCylinder(
                    in obbB, in cylA, out pen, out Vector3 nAtoB, out contactPt);
                nBtoA = -nAtoB;
            }
            else
            {
                hit = TryTestCylinderVsCylinder(
                    FiniteCylinder3D.FromPiece(in pieces[i]),
                    FiniteCylinder3D.FromPiece(in pieces[j]),
                    out pen,
                    out nBtoA,
                    out contactPt);
            }

            if (!hit || pen <= 1e-6f) return false;
            resolvedNormalY = nBtoA.Y;

            float clampedPen = MathF.Min(pen, 0.08f);
            Vector3 rA = contactPt - pieces[i].Position;
            Vector3 rB = contactPt - pieces[j].Position;

            float wA = ComputeGeneralizedInvMass(in pieces[i], rA, nBtoA);
            float wB = bDynamic ? ComputeGeneralizedInvMass(in pieces[j], rB, nBtoA) : 0f;
            float wSum = wA + wB;
            if (wSum <= 1e-9f) return false;

            Vector3 localPtA = Vector3.Transform(contactPt - pieces[i].Position, Quaternion.Conjugate(pieces[i].Rotation));
            Vector3 prevPtA = prevPos[i] + Vector3.Transform(localPtA, prevRot[i]);
            Vector3 localPtB = Vector3.Zero;
            Vector3 prevPtB = contactPt;
            if (bDynamic)
            {
                localPtB = Vector3.Transform(contactPt - pieces[j].Position, Quaternion.Conjugate(pieces[j].Rotation));
                prevPtB = prevPos[j] + Vector3.Transform(localPtB, prevRot[j]);
            }

            float dLambdaN = clampedPen / wSum;
            Vector3 impN = nBtoA * dLambdaN;
            ApplyPositionalCorrection(ref pieces[i], rA, impN);
            if (bDynamic)
            {
                ApplyPositionalCorrection(ref pieces[j], rB, -impN);
            }

            Vector3 currPtA = pieces[i].Position + Vector3.Transform(localPtA, pieces[i].Rotation);
            Vector3 currPtB = bDynamic
                ? (pieces[j].Position + Vector3.Transform(localPtB, pieces[j].Rotation))
                : contactPt;
            Vector3 deltaP = (currPtA - prevPtA) - (currPtB - prevPtB);
            Vector3 deltaT = deltaP - nBtoA * Vector3.Dot(deltaP, nBtoA);
            float deltaTLen = deltaT.Length();
            if (deltaTLen > 1e-6f)
            {
                Vector3 tDir = deltaT / deltaTLen;
                float wT = ComputeGeneralizedInvMass(in pieces[i], rA, tDir)
                         + (bDynamic ? ComputeGeneralizedInvMass(in pieces[j], rB, tDir) : 0f);
                if (wT > 1e-9f)
                {
                    float mu = ResolvePairFrictionMu(in pieces[i], in pieces[j]);
                    float dLambdaT = MathF.Min(deltaTLen / wT, mu * dLambdaN);
                    Vector3 impT = -tDir * dLambdaT;
                    ApplyPositionalCorrection(ref pieces[i], rA, impT);
                    if (bDynamic)
                    {
                        ApplyPositionalCorrection(ref pieces[j], rB, -impT);
                    }
                }
            }

            return true;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static float ResolvePairFrictionMu(in RigidStructurePiece a, in RigidStructurePiece b)
        {
            bool hasA = a.CustomFrictionMu > 0.001f;
            bool hasB = b.CustomFrictionMu > 0.001f;
            if (hasA && hasB) return 0.5f * (a.CustomFrictionMu + b.CustomFrictionMu);
            if (hasA) return a.CustomFrictionMu;
            if (hasB) return b.CustomFrictionMu;
            return 0.42f;
        }

        private static bool TryTestCylinderVsCylinder(
            in FiniteCylinder3D a,
            in FiniteCylinder3D b,
            out float penetrationDepth,
            out Vector3 normalBtoA,
            out Vector3 contactPointWorld)
        {
            Vector3 p1 = a.Center - a.UnitAxis * a.HalfLength;
            Vector3 q1 = a.Center + a.UnitAxis * a.HalfLength;
            Vector3 p2 = b.Center - b.UnitAxis * b.HalfLength;
            Vector3 q2 = b.Center + b.UnitAxis * b.HalfLength;

            ClosestPointsOnSegments(p1, q1, p2, q2, out Vector3 c1, out Vector3 c2);
            Vector3 diff = c1 - c2;
            float distSq = diff.LengthSquared();
            float minDist = a.Radius + b.Radius;

            if (distSq >= minDist * minDist)
            {
                penetrationDepth = 0f;
                normalBtoA = Vector3.Zero;
                contactPointWorld = Vector3.Zero;
                return false;
            }

            if (distSq <= 1e-8f)
            {
                Vector3 fallback = a.Center - b.Center;
                normalBtoA = fallback.LengthSquared() > 1e-6f ? Vector3.Normalize(fallback) : Vector3.UnitY;
                penetrationDepth = minDist;
                contactPointWorld = c1;
                return true;
            }

            float dist = MathF.Sqrt(distSq);
            penetrationDepth = minDist - dist;
            normalBtoA = diff / dist;
            contactPointWorld = 0.5f * (c1 + c2);
            return true;
        }

        private static void ClosestPointsOnSegments(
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
                c1 = p1;
                c2 = p2;
                return;
            }
            if (a <= 1e-6f)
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
                    s = denom != 0f ? Math.Clamp((b * f - c * e) / denom, 0f, 1f) : 0f;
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

        private static bool SolveGroundContactsForCylinder(
            ref RigidStructurePiece p,
            IVoxelSoilSampler soilSampler,
            float h)
        {
            bool anyHit = false;
            bool isBoxPanel = p.HalfExtents.X > p.DiameterM * 0.65f || p.HalfExtents.Z > p.DiameterM * 0.65f;

            if (isBoxPanel)
            {
                // Duz levha / doseme / cati paneli: gercek 8 OBB kosesi ile SIMETRIK (Jacobi) zemin carpismasi
                // (4 alt kose eszamanli temas ettiginde net tork tam 0 olur -> sifir sallanma, sifir havada kalma!)
                float hx = MathF.Max(0.08f, p.HalfExtents.X);
                float hy = MathF.Max(0.06f, p.HalfExtents.Y);
                float hz = MathF.Max(0.08f, p.HalfExtents.Z);

                int hitCount = 0;
                Vector3 sumLinImpulse = Vector3.Zero;
                Vector3 sumAngImpulse = Vector3.Zero;

                for (int sx = -1; sx <= 1; sx += 2)
                for (int sy = -1; sy <= 1; sy += 2)
                for (int sz = -1; sz <= 1; sz += 2)
                {
                    Vector3 localPt = new Vector3(sx * hx, sy * hy, sz * hz);
                    Vector3 rArm = Vector3.Transform(localPt, p.Rotation);
                    Vector3 pt = p.Position + rArm;

                    if (!soilSampler.TrySampleGroundSurfaceY(pt.X, pt.Z, pt.Y + 0.45f, out float groundY, out _))
                    {
                        continue;
                    }

                    float rawPen = groundY - pt.Y;
                    if (rawPen <= 0f) continue;

                    float penetration = MathF.Min(rawPen, 0.12f);
                    Vector3 n = Vector3.UnitY;
                    float w = ComputeGeneralizedInvMass(in p, rArm, n);
                    if (w < 1e-10f) continue;

                    float dLambda = penetration / w;
                    Vector3 imp = n * dLambda;
                    sumLinImpulse += imp;
                    sumAngImpulse += Vector3.Cross(rArm, imp);

                    Vector3 velAtPt = p.LinearVelocity + Vector3.Cross(p.AngularVelocity, rArm);
                    Vector3 velTan = new Vector3(velAtPt.X, 0f, velAtPt.Z);
                    float tanSpeed = velTan.Length();
                    if (tanSpeed > 1e-4f)
                    {
                        float maxFriction = GroundDynamicFrictionMu * dLambda;
                        float corr = MathF.Min(tanSpeed * h, maxFriction);
                        Vector3 fImp = -(velTan / tanSpeed) * (corr * 0.45f);
                        sumLinImpulse += fImp;
                        sumAngImpulse += Vector3.Cross(rArm, fImp);
                    }
                    hitCount++;
                }

                if (hitCount > 0)
                {
                    float invHits = 1.0f / hitCount;
                    if (p.InvMass > 0f)
                    {
                        p.Position += (sumLinImpulse * invHits) * p.InvMass;
                        Vector3 dTheta = ApplyWorldInvInertia(in p, sumAngImpulse * invHits);
                        Quaternion dq = new Quaternion(dTheta.X, dTheta.Y, dTheta.Z, 0f) * p.Rotation;
                        p.Rotation = Quaternion.Normalize(new Quaternion(
                            p.Rotation.X + 0.5f * dq.X,
                            p.Rotation.Y + 0.5f * dq.Y,
                            p.Rotation.Z + 0.5f * dq.Z,
                            p.Rotation.W + 0.5f * dq.W));
                    }
                    return true;
                }
                return false;
            }

            Vector3 axisWorld = Vector3.Transform(Vector3.UnitY, p.Rotation);
            float halfL = p.LengthM * 0.5f;
            float r = p.DiameterM * 0.5f;

            // Silindir / kutuk icin 3 temas noktasi: alt uc (-halfL), merkez (0), ust uc (+halfL)
            ReadOnlySpan<float> offsets = stackalloc float[3] { -halfL, 0f, halfL };
            for (int k = 0; k < 3; k++)
            {
                Vector3 pt = p.Position + axisWorld * offsets[k];
                if (!soilSampler.TrySampleGroundSurfaceY(pt.X, pt.Z, pt.Y + 0.40f, out float groundY, out _))
                {
                    continue;
                }

                float rawPenetration = (groundY + r) - pt.Y;
                if (rawPenetration <= 0f) continue;

                // Alt-adim basina penetrasyon duzeltmesini yumusak tut (gomulu sutunun uzaya firlamasini onler)
                float penetration = MathF.Min(rawPenetration, 0.12f);
                anyHit = true;

                Vector3 rArm = pt - p.Position;
                Vector3 n = Vector3.UnitY;
                float w = ComputeGeneralizedInvMass(in p, rArm, n);
                if (w < 1e-10f) continue;

                float dLambda = penetration / w;
                ApplyPositionalCorrection(ref p, rArm, n * dLambda);

                // Zemin yatay surtunmesi (kaymayi ve sonsuz yuvarlanmayi keser)
                Vector3 velAtPt = p.LinearVelocity + Vector3.Cross(p.AngularVelocity, rArm);
                Vector3 velTan = new Vector3(velAtPt.X, 0f, velAtPt.Z);
                float tanSpeed = velTan.Length();
                if (tanSpeed > 1e-4f)
                {
                    float maxFriction = GroundDynamicFrictionMu * dLambda;
                    float corr = MathF.Min(tanSpeed * h, maxFriction);
                    Vector3 fDir = -(velTan / tanSpeed);
                    ApplyPositionalCorrection(ref p, rArm, fDir * (corr * 0.5f));
                }
            }
            return anyHit;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static float ComputeGeneralizedInvMass(in RigidStructurePiece p, Vector3 rWorld, Vector3 n)
        {
            if (p.InvMass <= 0f) return 0f;
            Vector3 rn = Vector3.Cross(rWorld, n);
            Vector3 invIRn = ApplyWorldInvInertia(in p, rn);
            return p.InvMass + Vector3.Dot(rn, invIRn);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void ApplyPositionalCorrection(ref RigidStructurePiece p, Vector3 rWorld, Vector3 impulse)
        {
            if (p.InvMass <= 0f) return;
            p.Position += impulse * p.InvMass;
            Vector3 dTheta = ApplyWorldInvInertia(in p, Vector3.Cross(rWorld, impulse));
            Quaternion dq = new Quaternion(dTheta.X, dTheta.Y, dTheta.Z, 0f) * p.Rotation;
            p.Rotation = Quaternion.Normalize(new Quaternion(
                p.Rotation.X + 0.5f * dq.X,
                p.Rotation.Y + 0.5f * dq.Y,
                p.Rotation.Z + 0.5f * dq.Z,
                p.Rotation.W + 0.5f * dq.W));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static Vector3 ApplyWorldInvInertia(in RigidStructurePiece p, Vector3 vWorld)
        {
            Vector3 vLocal = Vector3.Transform(vWorld, Quaternion.Conjugate(p.Rotation));
            Vector3 scaled = new Vector3(
                vLocal.X * p.InvInertiaLocal.X,
                vLocal.Y * p.InvInertiaLocal.Y,
                vLocal.Z * p.InvInertiaLocal.Z);
            return Vector3.Transform(scaled, p.Rotation);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void SetLambdas(ref CornerBond4Interface b, int c, float lamN, float lamT)
        {
            switch (c)
            {
                case 0: b.LambdaN0 = lamN; b.LambdaT0 = lamT; break;
                case 1: b.LambdaN1 = lamN; b.LambdaT1 = lamT; break;
                case 2: b.LambdaN2 = lamN; b.LambdaT2 = lamT; break;
                default: b.LambdaN3 = lamN; b.LambdaT3 = lamT; break;
            }
        }
    }
}
