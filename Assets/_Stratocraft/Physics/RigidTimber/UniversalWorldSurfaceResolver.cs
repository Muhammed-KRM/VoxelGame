#nullable enable
using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.CompilerServices;
using Stratocraft.Core.Constants;
using Stratocraft.Voxel.Data;
using Stratocraft.Voxel.Jobs;

namespace Stratocraft.Physics.RigidTimber
{
    public readonly struct WorldSurfaceHit
    {
        public readonly bool HasHit;
        public readonly float SurfaceY;
        public readonly Vector3 Normal;
        public readonly byte MaterialId;
        public readonly int SupportPieceIdx; // >= 0: RigidStructurePiece, -1: VoxelTerrain, -2: FixtureOBB

        public WorldSurfaceHit(bool hasHit, float surfaceY, Vector3 normal, byte materialId, int supportPieceIdx)
        {
            HasHit = hasHit;
            SurfaceY = surfaceY;
            Normal = normal;
            MaterialId = materialId;
            SupportPieceIdx = supportPieceIdx;
        }
    }

    public interface IWorldSupportSurfaceQuery
    {
        bool TrySampleHighestSupportBelow(
            Vector3 probePos,
            float searchCeilingY,
            float itemRadiusM,
            out WorldSurfaceHit hit);

        bool TryResolveHorizontalItemCollision(
            Vector3 prevPos,
            ref Vector3 nextPos,
            ref Vector3 velocity,
            float itemRadiusM);
    }

    /// <summary>
    /// SPEC.md Bolum 3.1: Hem arazi vokselleri, hem 1./2. kat bina parcalari (OrientedBox3D vs FiniteCylinder3D),
    /// hem de ic mekan mobilya OBB'leri icin tekil, 0 B/kare GC tahsisli deterministik yuzey &amp; yatay carpisma cozucusu.
    /// </summary>
    public sealed class UniversalWorldSurfaceResolver : IWorldSupportSurfaceQuery
    {
        public const float DefaultHorizontalRestitution = 0.22f;

        /// <summary>
        /// Dis kaynaklardan (ornegin Stage1RigidTimberBridge veya Stage1TimberInteriorController)
        /// 0 B/kare GC ile dikey destek yuzeyi sorgulamak icin opsiyonel kanca.
        /// </summary>
        public delegate bool ExternalSupportSurfaceDelegate(
            Vector3 probePos,
            float searchCeilingY,
            float itemRadiusM,
            out float surfaceY,
            out Vector3 normal,
            out byte materialId,
            out int supportPieceIdx);

        /// <summary>
        /// Dis kaynaklardan 0 B/kare GC ile yatay carpisma/depenetration cozmek icin opsiyonel kanca.
        /// </summary>
        public delegate bool ExternalHorizontalCollisionDelegate(
            Vector3 prevPos,
            ref Vector3 nextPos,
            ref Vector3 velocity,
            float itemRadiusM);

        private RigidStructurePiece[]? _pieces;
        private byte[]? _pieceRemovedFlags;
        private int _pieceCount;

        private TimberChunkSpatialIndex? _spatialIndex;
        private int[] _queryPieceScratch = new int[2048];
        private int[] _visitStampScratch = new int[2048];
        private int _visitStampCounter;

        private OrientedBox3D[]? _fixtureObbs;
        private byte[]? _fixtureMaterialIds;
        private int _fixtureCount;

        private IReadOnlyDictionary<(int cx, int cz), uint[]>? _worldChunks;

        private ExternalSupportSurfaceDelegate? _externalTimberSurfaceQuery;
        private ExternalHorizontalCollisionDelegate? _externalTimberHorizontalCollision;
        private ExternalSupportSurfaceDelegate? _externalFixtureSurfaceQuery;
        private ExternalHorizontalCollisionDelegate? _externalFixtureHorizontalCollision;
        private Func<int>? _structureGenerationProvider;
        private int _manualStructureGeneration;

        public int StructureDirtyGeneration =>
            _structureGenerationProvider != null
                ? _structureGenerationProvider() + _manualStructureGeneration
                : _manualStructureGeneration;

        public void NotifyStructureChanged()
        {
            _manualStructureGeneration++;
        }

        public void BindExternalCallbacks(
            ExternalSupportSurfaceDelegate? externalTimberSurfaceQuery = null,
            ExternalHorizontalCollisionDelegate? externalTimberHorizontalCollision = null,
            ExternalSupportSurfaceDelegate? externalFixtureSurfaceQuery = null,
            ExternalHorizontalCollisionDelegate? externalFixtureHorizontalCollision = null,
            Func<int>? structureGenerationProvider = null)
        {
            _externalTimberSurfaceQuery = externalTimberSurfaceQuery;
            _externalTimberHorizontalCollision = externalTimberHorizontalCollision;
            _externalFixtureSurfaceQuery = externalFixtureSurfaceQuery;
            _externalFixtureHorizontalCollision = externalFixtureHorizontalCollision;
            _structureGenerationProvider = structureGenerationProvider;
        }

        public void BindWorldChunks(IReadOnlyDictionary<(int cx, int cz), uint[]>? worldChunks)
        {
            _worldChunks = worldChunks;
        }

        public void BindFixtureObbs(OrientedBox3D[]? fixtureObbs, int fixtureCount, byte[]? fixtureMaterialIds)
        {
            _fixtureObbs = fixtureObbs;
            _fixtureCount = fixtureObbs != null ? System.Math.Clamp(fixtureCount, 0, fixtureObbs.Length) : 0;
            _fixtureMaterialIds = fixtureMaterialIds;
        }

        public void BindSpatialIndex(TimberChunkSpatialIndex? spatialIndex)
        {
            _spatialIndex = spatialIndex;
            EnsureSpatialScratchCapacity();
        }

        public void BindPieces(RigidStructurePiece[]? pieces, int pieceCount, byte[]? pieceRemovedFlags)
        {
            _pieces = pieces;
            _pieceCount = pieces != null ? System.Math.Clamp(pieceCount, 0, pieces.Length) : 0;
            _pieceRemovedFlags = pieceRemovedFlags;
            EnsureSpatialScratchCapacity();
        }

        public void BindWorldSources(
            RigidStructurePiece[]? pieces,
            int pieceCount,
            byte[]? pieceRemovedFlags,
            OrientedBox3D[]? fixtureObbs,
            int fixtureCount,
            byte[]? fixtureMaterialIds,
            IReadOnlyDictionary<(int cx, int cz), uint[]>? worldChunks)
        {
            _pieces = pieces;
            _pieceCount = pieces != null ? System.Math.Clamp(pieceCount, 0, pieces.Length) : 0;
            _pieceRemovedFlags = pieceRemovedFlags;
            _fixtureObbs = fixtureObbs;
            _fixtureCount = fixtureObbs != null ? System.Math.Clamp(fixtureCount, 0, fixtureObbs.Length) : 0;
            _fixtureMaterialIds = fixtureMaterialIds;
            _worldChunks = worldChunks;
            EnsureSpatialScratchCapacity();
        }

        private void EnsureSpatialScratchCapacity()
        {
            int needed = _pieceCount;
            if (_spatialIndex != null && _spatialIndex.PieceCapacity > needed)
            {
                needed = _spatialIndex.PieceCapacity;
            }
            if (needed > _visitStampScratch.Length)
            {
                int newLen = _visitStampScratch.Length < 256 ? 256 : _visitStampScratch.Length;
                while (newLen < needed)
                {
                    newLen *= 2;
                }
                _visitStampScratch = new int[newLen];
                _visitStampCounter = 0;
            }
        }

        private int QuerySpatialCandidates(float minX, float minZ, float maxX, float maxZ)
        {
            TimberChunkSpatialIndex index = _spatialIndex!;
            int neededStampLen = System.Math.Max(_pieceCount, index.PieceCapacity);
            if (_visitStampScratch.Length < neededStampLen)
            {
                int newLen = _visitStampScratch.Length < 256 ? 256 : _visitStampScratch.Length;
                while (newLen < neededStampLen)
                {
                    newLen *= 2;
                }
                _visitStampScratch = new int[newLen];
                _visitStampCounter = 0;
            }

            int count = index.QueryAabbXZ(
                minX,
                minZ,
                maxX,
                maxZ,
                _queryPieceScratch.AsSpan(),
                _visitStampScratch,
                ref _visitStampCounter);

            while (count >= _queryPieceScratch.Length && _queryPieceScratch.Length < _pieceCount)
            {
                int newLen = System.Math.Min(_pieceCount, _queryPieceScratch.Length * 2);
                if (newLen <= _queryPieceScratch.Length)
                    break;
                _queryPieceScratch = new int[newLen];
                count = index.QueryAabbXZ(
                    minX,
                    minZ,
                    maxX,
                    maxZ,
                    _queryPieceScratch.AsSpan(),
                    _visitStampScratch,
                    ref _visitStampCounter);
            }

            return count;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private void EvaluatePieceSupportCandidate(
            int i,
            Vector3 probePos,
            float searchCeilingY,
            float radius,
            ref bool found,
            ref float bestY,
            ref Vector3 bestNormal,
            ref byte bestMat,
            ref int bestSupportIdx)
        {
            if (_pieceRemovedFlags != null && i < _pieceRemovedFlags.Length && _pieceRemovedFlags[i] != 0)
                return;

            ref readonly RigidStructurePiece piece = ref _pieces![i];
            if (piece.State == RigidTimberState.DynamicActive)
                return;

            bool pieceHit;
            float hitY;
            Vector3 hitNormal;

            if (UniversalCollisionAndSupportSolver.IsBoxShape(in piece))
            {
                OrientedBox3D obb = OrientedBox3D.FromPiece(in piece);
                pieceHit = TrySampleObbUpperSurfaceBelow(in obb, probePos.X, probePos.Z, searchCeilingY, radius, out hitY, out hitNormal);
            }
            else
            {
                FiniteCylinder3D cyl = FiniteCylinder3D.FromPiece(in piece);
                pieceHit = TrySampleCylinderUpperSurfaceBelow(in cyl, probePos.X, probePos.Z, searchCeilingY, radius, out hitY, out hitNormal);
            }

            if (pieceHit && hitY <= searchCeilingY + 1e-4f && (!found || hitY > bestY))
            {
                found = true;
                bestY = hitY;
                bestNormal = hitNormal;
                bestMat = piece.Kind == RigidTimberPieceKind.Plank || piece.Kind == RigidTimberPieceKind.RoofSheathing
                    ? MaterialIdCatalog.WoodPlank
                    : MaterialIdCatalog.OakWood;
                bestSupportIdx = i;
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private void EvaluatePieceHorizontalCandidate(
            int i,
            Vector3 prevPos,
            Vector3 nextPos,
            float radius,
            ref bool anyHit,
            ref float bestT,
            ref Vector3 bestNormal)
        {
            if (_pieceRemovedFlags != null && i < _pieceRemovedFlags.Length && _pieceRemovedFlags[i] != 0)
                return;

            ref readonly RigidStructurePiece piece = ref _pieces![i];
            if (piece.State == RigidTimberState.DynamicActive)
                return;

            OrientedBox3D obb = OrientedBox3D.FromPiece(in piece);
            if (TrySweepSegmentVsExpandedObb(prevPos, nextPos, in obb, radius, out float hitT, out Vector3 hitNormal) &&
                hitT < bestT)
            {
                bestT = hitT;
                bestNormal = hitNormal;
                anyHit = true;
            }
        }

        public bool TrySampleHighestSupportBelow(
            Vector3 probePos,
            float searchCeilingY,
            float itemRadiusM,
            out WorldSurfaceHit hit)
        {
            float radius = System.Math.Max(0.01f, itemRadiusM);
            bool found = false;
            float bestY = float.NegativeInfinity;
            Vector3 bestNormal = Vector3.UnitY;
            byte bestMat = MaterialIdCatalog.Stone;
            int bestSupportIdx = -1;

            // 1) Bina parcalari (RigidStructurePiece — yalnizca DynamicActive olmayanlar)
            if (_pieces != null && _pieceCount > 0)
            {
                if (_spatialIndex != null)
                {
                    // Donmus OBB'nin genisletilmis XZ izdusumunu garantilemek icin sqrt(2)*radius + guvenlik payi
                    float pad = radius * 1.5f + 0.05f;
                    int candidateCount = QuerySpatialCandidates(
                        probePos.X - pad,
                        probePos.Z - pad,
                        probePos.X + pad,
                        probePos.Z + pad);
                    for (int c = 0; c < candidateCount; c++)
                    {
                        int i = _queryPieceScratch[c];
                        if ((uint)i >= (uint)_pieceCount)
                            continue;
                        EvaluatePieceSupportCandidate(
                            i, probePos, searchCeilingY, radius,
                            ref found, ref bestY, ref bestNormal, ref bestMat, ref bestSupportIdx);
                    }
                }
                else
                {
                    for (int i = 0; i < _pieceCount; i++)
                    {
                        EvaluatePieceSupportCandidate(
                            i, probePos, searchCeilingY, radius,
                            ref found, ref bestY, ref bestNormal, ref bestMat, ref bestSupportIdx);
                    }
                }
            }

            // 1b) Dis ahsap yapi kancasi (yalnizca dogrudan dizi bagli degilken fallback olarak calisir)
            if ((_pieces == null || _pieceCount == 0) &&
                _externalTimberSurfaceQuery != null &&
                _externalTimberSurfaceQuery(probePos, searchCeilingY, radius, out float extTimberY, out Vector3 extTimberNrm, out byte extTimberMat, out int extTimberIdx) &&
                extTimberY <= searchCeilingY + 1e-4f && (!found || extTimberY > bestY))
            {
                found = true;
                bestY = extTimberY;
                bestNormal = extTimberNrm.LengthSquared() > 1e-6f ? Vector3.Normalize(extTimberNrm) : Vector3.UnitY;
                bestMat = extTimberMat;
                bestSupportIdx = extTimberIdx;
            }

            // 2) Ic mekan mobilya / istasyon OBB ust yuzeyleri (SupportPieceIdx = -2)
            if (_fixtureObbs != null && _fixtureCount > 0)
            {
                for (int i = 0; i < _fixtureCount; i++)
                {
                    ref readonly OrientedBox3D fxObb = ref _fixtureObbs[i];
                    float maxR = fxObb.HalfExtents.X + fxObb.HalfExtents.Y + fxObb.HalfExtents.Z + radius;
                    if (MathF.Abs(probePos.X - fxObb.Center.X) > maxR || MathF.Abs(probePos.Z - fxObb.Center.Z) > maxR)
                        continue;

                    if (TrySampleObbUpperSurfaceBelow(in fxObb, probePos.X, probePos.Z, searchCeilingY, radius, out float hitY, out Vector3 hitNormal) &&
                        hitY <= searchCeilingY + 1e-4f && (!found || hitY > bestY))
                    {
                        found = true;
                        bestY = hitY;
                        bestNormal = hitNormal;
                        bestMat = (_fixtureMaterialIds != null && i < _fixtureMaterialIds.Length)
                            ? _fixtureMaterialIds[i]
                            : MaterialIdCatalog.WoodPlank;
                        bestSupportIdx = -2;
                    }
                }
            }

            // 2b) Dis mobilya yuzey sorgusu kancasi (yalnizca OBB dizisi bagli degilken fallback olarak calisir)
            if ((_fixtureObbs == null || _fixtureCount == 0) &&
                _externalFixtureSurfaceQuery != null &&
                _externalFixtureSurfaceQuery(probePos, searchCeilingY, radius, out float extFxY, out Vector3 extFxNrm, out byte extFxMat, out int extFxIdx) &&
                extFxY <= searchCeilingY + 1e-4f && (!found || extFxY > bestY))
            {
                found = true;
                bestY = extFxY;
                bestNormal = extFxNrm.LengthSquared() > 1e-6f ? Vector3.Normalize(extFxNrm) : Vector3.UnitY;
                bestMat = extFxMat;
                bestSupportIdx = extFxIdx;
            }

            // 3) Arazi vokseli (VoxelSurfaceNetsGroundSampler + fallback non-air voksel sutun taramasi)
            if (_worldChunks != null && _worldChunks.Count > 0)
            {
                bool gotGround = false;
                if (VoxelSurfaceNetsGroundSampler.TrySampleSurfaceHeightAndNormalNumerics(
                    probePos.X, probePos.Z, probePos.Y, System.Math.Max(0.25f, searchCeilingY - probePos.Y),
                    _worldChunks, out float groundY, out Vector3 groundNormal) &&
                    groundY <= searchCeilingY + 1e-4f)
                {
                    gotGround = true;
                    if (!found || groundY > bestY)
                    {
                        found = true;
                        bestY = groundY;
                        bestNormal = groundNormal.LengthSquared() > 1e-6f ? Vector3.Normalize(groundNormal) : Vector3.UnitY;
                        bestMat = SampleVoxelMaterialAt(_worldChunks, probePos.X, groundY - 0.15f, probePos.Z);
                        bestSupportIdx = -1;
                    }
                }

                if (!gotGround &&
                    TrySampleFallbackVoxelColumnBelow(_worldChunks, probePos.X, probePos.Z, searchCeilingY, out float fbY, out byte fbMat) &&
                    fbY <= searchCeilingY + 1e-4f && (!found || fbY > bestY))
                {
                    found = true;
                    bestY = fbY;
                    bestNormal = Vector3.UnitY;
                    bestMat = fbMat;
                    bestSupportIdx = -1;
                }
            }

            hit = found
                ? new WorldSurfaceHit(true, bestY, bestNormal, bestMat, bestSupportIdx)
                : default;
            return found;
        }

        public bool TryResolveHorizontalItemCollision(
            Vector3 prevPos,
            ref Vector3 nextPos,
            ref Vector3 velocity,
            float itemRadiusM)
        {
            Vector3 delta = nextPos - prevPos;
            Vector3 horizDelta = new Vector3(delta.X, 0f, delta.Z);
            if (horizDelta.LengthSquared() <= 1e-8f)
                return false;

            float radius = System.Math.Max(0.02f, itemRadiusM);
            bool anyHit = false;
            float bestT = 2.0f;
            Vector3 bestNormal = Vector3.Zero;

            // 1) Bina parcalari (duvar, direk, kiris, kalas)
            if (_pieces != null && _pieceCount > 0)
            {
                if (_spatialIndex != null)
                {
                    // 3B donmus genisletilmis OBB icin sqrt(3)*radius + guvenlik payi
                    float pad = radius * 1.75f + 0.05f;
                    float minX = System.Math.Min(prevPos.X, nextPos.X) - pad;
                    float maxX = System.Math.Max(prevPos.X, nextPos.X) + pad;
                    float minZ = System.Math.Min(prevPos.Z, nextPos.Z) - pad;
                    float maxZ = System.Math.Max(prevPos.Z, nextPos.Z) + pad;
                    int candidateCount = QuerySpatialCandidates(minX, minZ, maxX, maxZ);
                    for (int c = 0; c < candidateCount; c++)
                    {
                        int i = _queryPieceScratch[c];
                        if ((uint)i >= (uint)_pieceCount)
                            continue;
                        EvaluatePieceHorizontalCandidate(i, prevPos, nextPos, radius, ref anyHit, ref bestT, ref bestNormal);
                    }
                }
                else
                {
                    for (int i = 0; i < _pieceCount; i++)
                    {
                        EvaluatePieceHorizontalCandidate(i, prevPos, nextPos, radius, ref anyHit, ref bestT, ref bestNormal);
                    }
                }
            }

            // 2) Ic mekan mobilya OBB'leri
            if (_fixtureObbs != null && _fixtureCount > 0)
            {
                float minSegX = System.Math.Min(prevPos.X, nextPos.X);
                float maxSegX = System.Math.Max(prevPos.X, nextPos.X);
                float minSegZ = System.Math.Min(prevPos.Z, nextPos.Z);
                float maxSegZ = System.Math.Max(prevPos.Z, nextPos.Z);
                for (int i = 0; i < _fixtureCount; i++)
                {
                    ref readonly OrientedBox3D fxObb = ref _fixtureObbs[i];
                    float maxR = fxObb.HalfExtents.X + fxObb.HalfExtents.Y + fxObb.HalfExtents.Z + radius;
                    if (fxObb.Center.X < minSegX - maxR || fxObb.Center.X > maxSegX + maxR ||
                        fxObb.Center.Z < minSegZ - maxR || fxObb.Center.Z > maxSegZ + maxR)
                    {
                        continue;
                    }

                    if (TrySweepSegmentVsExpandedObb(prevPos, nextPos, in fxObb, radius, out float hitT, out Vector3 hitNormal) &&
                        hitT < bestT)
                    {
                        bestT = hitT;
                        bestNormal = hitNormal;
                        anyHit = true;
                    }
                }
            }

            if (anyHit)
            {
                Vector3 nrm = bestNormal.LengthSquared() > 1e-8f ? Vector3.Normalize(bestNormal) : -Vector3.Normalize(horizDelta);
                float safeT = System.Math.Clamp(bestT, 0f, 1f);
                Vector3 contactPt = prevPos + delta * safeT;
                nextPos = contactPt + nrm * 0.006f;

                float vn = Vector3.Dot(velocity, nrm);
                if (vn < 0f)
                {
                    velocity -= (1.0f + DefaultHorizontalRestitution) * vn * nrm;
                }
            }

            // 3) Dis ahsap yapi & ic mekan mobilya yatay carpisma kancalari (yalnizca dogrudan dizi yokken fallback)
            if ((_pieces == null || _pieceCount == 0) &&
                _externalTimberHorizontalCollision != null &&
                _externalTimberHorizontalCollision(prevPos, ref nextPos, ref velocity, radius))
            {
                anyHit = true;
            }
            if ((_fixtureObbs == null || _fixtureCount == 0) &&
                _externalFixtureHorizontalCollision != null &&
                _externalFixtureHorizontalCollision(prevPos, ref nextPos, ref velocity, radius))
            {
                anyHit = true;
            }

            // 4) Arazi voksel duvari yatay carpisma korumasi (ucurum/magara duvarindan gecmeyi engeller)
            if (_worldChunks != null && _worldChunks.Count > 0 &&
                TryResolveHorizontalVoxelWallCollision(_worldChunks, prevPos, ref nextPos, ref velocity, radius))
            {
                anyHit = true;
            }

            return anyHit;
        }

        private static bool TryResolveHorizontalVoxelWallCollision(
            IReadOnlyDictionary<(int cx, int cz), uint[]> worldChunks,
            Vector3 prevPos,
            ref Vector3 nextPos,
            ref Vector3 velocity,
            float radius)
        {
            Vector3 step = nextPos - prevPos;
            float horizLenSq = step.X * step.X + step.Z * step.Z;
            if (horizLenSq <= 1e-8f) return false;

            float invLen = 1f / MathF.Sqrt(horizLenSq);
            float dirX = step.X * invLen;
            float dirZ = step.Z * invLen;
            float probeX = nextPos.X + dirX * radius;
            float probeZ = nextPos.Z + dirZ * radius;

            if (!IsSolidNonFluidVoxelAt(worldChunks, probeX, nextPos.Y, probeZ))
                return false;

            // Eger prevPos zaten ayni kati hucredeyse itme yapma (yuzey ustunde oturma durumu)
            if (IsSolidNonFluidVoxelAt(worldChunks, prevPos.X, nextPos.Y, prevPos.Z))
                return false;

            bool blockedX = IsSolidNonFluidVoxelAt(worldChunks, probeX, nextPos.Y, prevPos.Z);
            bool blockedZ = IsSolidNonFluidVoxelAt(worldChunks, prevPos.X, nextPos.Y, probeZ);
            Vector3 nrm = Vector3.Zero;
            if (blockedX) nrm.X = step.X >= 0f ? -1f : 1f;
            if (blockedZ) nrm.Z = step.Z >= 0f ? -1f : 1f;
            if (nrm.LengthSquared() <= 1e-6f)
            {
                nrm = new Vector3(-dirX, 0f, -dirZ);
            }
            else
            {
                nrm = Vector3.Normalize(nrm);
            }

            nextPos.X = prevPos.X + nrm.X * 0.006f;
            nextPos.Z = prevPos.Z + nrm.Z * 0.006f;
            float vn = Vector3.Dot(velocity, nrm);
            if (vn < 0f)
            {
                velocity -= (1.0f + DefaultHorizontalRestitution) * vn * nrm;
            }
            return true;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool IsSolidNonFluidVoxelAt(
            IReadOnlyDictionary<(int cx, int cz), uint[]> worldChunks,
            float worldX,
            float worldY,
            float worldZ)
        {
            int wx = (int)MathF.Floor(worldX);
            int wy = (int)MathF.Floor(worldY);
            int wz = (int)MathF.Floor(worldZ);
            if (wy < 0) return false;
            int cx = wx >= 0 ? (wx >> 4) : ((wx - 15) >> 4);
            int cz = wz >= 0 ? (wz >> 4) : ((wz - 15) >> 4);
            if (!worldChunks.TryGetValue((cx, cz), out uint[]? chunk) || chunk == null)
                return false;

            int maxY = (chunk.Length >> 8) - 1;
            if (wy > maxY) return false;

            int lx = wx - (cx << 4);
            int lz = wz - (cz << 4);
            byte mat = VoxelBitUtility.GetMaterialId(chunk[(wy << 8) | (lz << 4) | lx]);
            return mat != MaterialIdCatalog.Air &&
                   mat != MaterialIdCatalog.FiniteWaterSurface &&
                   mat != MaterialIdCatalog.FiniteLavaSurface &&
                   mat != MaterialIdCatalog.FiniteAcidSurface;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool TrySampleObbUpperSurfaceBelow(
            in OrientedBox3D obb,
            float worldX,
            float worldZ,
            float searchCeilingY,
            float itemRadiusM,
            out float hitY,
            out Vector3 hitNormal)
        {
            // Genisletilmis OBB yerel eksenleri uzerinde dikey isin: P(t) = (worldX, ceiling, worldZ) + t * (0, -1, 0), t >= 0
            Vector3 rayOrigin = new Vector3(worldX, searchCeilingY + 0.02f, worldZ);
            Vector3 rayDir = -Vector3.UnitY;

            Vector3 localO = obb.WorldToLocal(rayOrigin);
            Vector3 localD = new Vector3(
                Vector3.Dot(rayDir, obb.AxisX),
                Vector3.Dot(rayDir, obb.AxisY),
                Vector3.Dot(rayDir, obb.AxisZ));

            Vector3 half = new Vector3(
                obb.HalfExtents.X + itemRadiusM,
                obb.HalfExtents.Y,
                obb.HalfExtents.Z + itemRadiusM);

            float tMin = 0f;
            float tMax = 256f;
            int hitAxis = -1;
            float hitSign = 1f;

            for (int axis = 0; axis < 3; axis++)
            {
                float o = axis == 0 ? localO.X : (axis == 1 ? localO.Y : localO.Z);
                float d = axis == 0 ? localD.X : (axis == 1 ? localD.Y : localD.Z);
                float h = axis == 0 ? half.X : (axis == 1 ? half.Y : half.Z);

                if (MathF.Abs(d) < 1e-6f)
                {
                    if (o < -h || o > h)
                    {
                        hitY = 0f;
                        hitNormal = Vector3.UnitY;
                        return false;
                    }
                    continue;
                }

                float invD = 1f / d;
                float t1 = (-h - o) * invD;
                float t2 = (h - o) * invD;
                float sign = -1f;
                if (t1 > t2)
                {
                    float tmp = t1; t1 = t2; t2 = tmp;
                    sign = 1f;
                }

                if (t1 > tMin)
                {
                    tMin = t1;
                    hitAxis = axis;
                    hitSign = sign;
                }
                if (t2 < tMax) tMax = t2;
                if (tMin > tMax)
                {
                    hitY = 0f;
                    hitNormal = Vector3.UnitY;
                    return false;
                }
            }

            if (hitAxis < 0 || tMin < 0f)
            {
                // Isin baslangici kutunun icindeyse ust yuzey searchCeilingY'nin ustundedir — reddet!
                hitY = 0f;
                hitNormal = Vector3.UnitY;
                return false;
            }

            hitY = rayOrigin.Y - tMin;
            hitNormal = obb.GetAxis(hitAxis) * hitSign;
            if (hitNormal.Y < 0f) hitNormal = -hitNormal;
            return hitY <= searchCeilingY + 1e-3f;
        }

        public static bool TrySampleCylinderUpperSurfaceBelow(
            in FiniteCylinder3D cyl,
            float worldX,
            float worldZ,
            float searchCeilingY,
            float itemRadiusM,
            out float hitY,
            out Vector3 hitNormal)
        {
            Vector3 rayOrigin = new Vector3(worldX, searchCeilingY + 0.02f, worldZ);
            Vector3 d = -Vector3.UnitY;
            Vector3 a = cyl.UnitAxis;
            Vector3 m = rayOrigin - cyl.Center;
            float r = cyl.Radius + itemRadiusM;

            float bestT = float.PositiveInfinity;
            Vector3 bestNormal = Vector3.UnitY;

            // A) Silindir yan yuzeyi kesişimi
            Vector3 dPerp = d - a * Vector3.Dot(d, a);
            Vector3 mPerp = m - a * Vector3.Dot(m, a);
            float qa = dPerp.LengthSquared();
            if (qa > 1e-8f)
            {
                float qb = 2f * Vector3.Dot(dPerp, mPerp);
                float qc = mPerp.LengthSquared() - r * r;
                float disc = qb * qb - 4f * qa * qc;
                if (disc >= 0f)
                {
                    float sqrtDisc = MathF.Sqrt(disc);
                    float tEntry = (-qb - sqrtDisc) / (2f * qa);
                    if (tEntry >= 0f)
                    {
                        Vector3 pt = rayOrigin + d * tEntry;
                        float axial = Vector3.Dot(pt - cyl.Center, a);
                        if (MathF.Abs(axial) <= cyl.HalfLength)
                        {
                            bestT = tEntry;
                            Vector3 radial = (pt - cyl.Center) - a * axial;
                            bestNormal = radial.LengthSquared() > 1e-8f ? Vector3.Normalize(radial) : Vector3.UnitY;
                        }
                    }
                }
            }

            // B) Silindir alt/ust kapak diskleri
            float dDotA = Vector3.Dot(d, a);
            if (MathF.Abs(dDotA) > 1e-6f)
            {
                for (int s = -1; s <= 1; s += 2)
                {
                    Vector3 capCenter = cyl.Center + a * (s * cyl.HalfLength);
                    float tCap = Vector3.Dot(capCenter - rayOrigin, a) / dDotA;
                    if (tCap >= 0f && tCap < bestT)
                    {
                        Vector3 pt = rayOrigin + d * tCap;
                        if (Vector3.DistanceSquared(pt, capCenter) <= r * r)
                        {
                            bestT = tCap;
                            bestNormal = a * s;
                        }
                    }
                }
            }

            if (float.IsPositiveInfinity(bestT))
            {
                hitY = 0f;
                hitNormal = Vector3.UnitY;
                return false;
            }

            hitY = rayOrigin.Y - bestT;
            hitNormal = bestNormal.Y < 0f ? -bestNormal : bestNormal;
            return hitY <= searchCeilingY + 1e-3f;
        }

        private static bool TrySweepSegmentVsExpandedObb(
            Vector3 segStart,
            Vector3 segEnd,
            in OrientedBox3D obb,
            float radius,
            out float hitT,
            out Vector3 hitNormal)
        {
            Vector3 localO = obb.WorldToLocal(segStart);
            Vector3 localE = obb.WorldToLocal(segEnd);
            Vector3 localD = localE - localO;
            Vector3 half = new Vector3(
                obb.HalfExtents.X + radius,
                obb.HalfExtents.Y + radius,
                obb.HalfExtents.Z + radius);

            float tMin = 0f;
            float tMax = 1f;
            int hitAxis = -1;
            float hitSign = 1f;

            for (int axis = 0; axis < 3; axis++)
            {
                float o = axis == 0 ? localO.X : (axis == 1 ? localO.Y : localO.Z);
                float d = axis == 0 ? localD.X : (axis == 1 ? localD.Y : localD.Z);
                float h = axis == 0 ? half.X : (axis == 1 ? half.Y : half.Z);

                if (MathF.Abs(d) < 1e-7f)
                {
                    if (o < -h || o > h)
                    {
                        hitT = 1f;
                        hitNormal = Vector3.Zero;
                        return false;
                    }
                    continue;
                }

                float invD = 1f / d;
                float t1 = (-h - o) * invD;
                float t2 = (h - o) * invD;
                float sign = -1f;
                if (t1 > t2)
                {
                    float tmp = t1; t1 = t2; t2 = tmp;
                    sign = 1f;
                }

                if (t1 > tMin)
                {
                    tMin = t1;
                    hitAxis = axis;
                    hitSign = sign;
                }
                if (t2 < tMax) tMax = t2;
                if (tMin > tMax)
                {
                    hitT = 1f;
                    hitNormal = Vector3.Zero;
                    return false;
                }
            }

            if (hitAxis < 0)
            {
                // Segment baslangici zaten icerideyse en yakin eksen yuzunden disari it
                float dx = half.X - MathF.Abs(localO.X);
                float dy = half.Y - MathF.Abs(localO.Y);
                float dz = half.Z - MathF.Abs(localO.Z);
                if (dx <= dz && dx <= dy) { hitAxis = 0; hitSign = localO.X >= 0f ? 1f : -1f; }
                else if (dz <= dy) { hitAxis = 2; hitSign = localO.Z >= 0f ? 1f : -1f; }
                else { hitAxis = 1; hitSign = localO.Y >= 0f ? 1f : -1f; }
                tMin = 0f;
            }

            hitT = tMin;
            hitNormal = obb.GetAxis(hitAxis) * hitSign;
            return true;
        }

        private static bool TrySampleFallbackVoxelColumnBelow(
            IReadOnlyDictionary<(int cx, int cz), uint[]> worldChunks,
            float worldX,
            float worldZ,
            float searchCeilingY,
            out float surfaceY,
            out byte materialId)
        {
            int wx = (int)MathF.Floor(worldX);
            int wz = (int)MathF.Floor(worldZ);
            int cx = wx >= 0 ? (wx >> 4) : ((wx - 15) >> 4);
            int cz = wz >= 0 ? (wz >> 4) : ((wz - 15) >> 4);
            if (!worldChunks.TryGetValue((cx, cz), out uint[]? chunk) || chunk == null)
            {
                surfaceY = 0f;
                materialId = MaterialIdCatalog.Air;
                return false;
            }

            int lx = wx - (cx << 4);
            int lz = wz - (cz << 4);
            int maxY = System.Math.Min(255, (chunk.Length >> 8) - 1);
            int startY = System.Math.Clamp((int)MathF.Floor(searchCeilingY), 0, maxY);

            for (int y = startY; y >= 0; y--)
            {
                uint raw = chunk[(y << 8) | (lz << 4) | lx];
                byte mat = VoxelBitUtility.GetMaterialId(raw);
                if (mat != MaterialIdCatalog.Air &&
                    mat != MaterialIdCatalog.FiniteWaterSurface &&
                    mat != MaterialIdCatalog.FiniteLavaSurface &&
                    mat != MaterialIdCatalog.FiniteAcidSurface)
                {
                    surfaceY = y + 1.0f;
                    materialId = mat;
                    return true;
                }
            }

            surfaceY = 0f;
            materialId = MaterialIdCatalog.Air;
            return false;
        }

        private static byte SampleVoxelMaterialAt(
            IReadOnlyDictionary<(int cx, int cz), uint[]> worldChunks,
            float worldX,
            float worldY,
            float worldZ)
        {
            int wx = (int)MathF.Floor(worldX);
            int wy = (int)MathF.Floor(worldY);
            int wz = (int)MathF.Floor(worldZ);
            int cx = wx >= 0 ? (wx >> 4) : ((wx - 15) >> 4);
            int cz = wz >= 0 ? (wz >> 4) : ((wz - 15) >> 4);
            if (!worldChunks.TryGetValue((cx, cz), out uint[]? chunk) || chunk == null)
                return MaterialIdCatalog.Stone;

            int maxY = (chunk.Length >> 8) - 1;
            if ((uint)wy > (uint)maxY)
                return MaterialIdCatalog.Stone;

            int lx = wx - (cx << 4);
            int lz = wz - (cz << 4);
            byte mat = VoxelBitUtility.GetMaterialId(chunk[(wy << 8) | (lz << 4) | lx]);
            return mat != MaterialIdCatalog.Air ? mat : MaterialIdCatalog.Stone;
        }
    }
}
