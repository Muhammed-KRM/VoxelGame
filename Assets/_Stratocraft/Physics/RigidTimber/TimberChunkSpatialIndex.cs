#nullable enable
using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace Stratocraft.Physics.RigidTimber
{
    /// <summary>
    /// 16x16m XZ chunk tabanli O(1) amortize mekansal indeks (0 B/kare steady-state GC).
    /// Bina parcalarini (RigidStructurePiece) kapladiklari [minCx..maxCx, minCz..maxCz] chunk
    /// kovalarinda tutar; AABB ve 2D DDA isin sorgularinda cok-chunk'li parcalari
    /// visitStampScratch ile tahsissiz tekillestirir (dedup).
    /// </summary>
    public sealed class TimberChunkSpatialIndex
    {
        public const float ChunkSizeMeters = 16.0f;
        public const float InvChunkSizeMeters = 1.0f / ChunkSizeMeters;

        private const int DefaultInitialChunkCapacity = 256;
        private const int DefaultInitialPieceCapacity = 256;
        private const int DefaultBucketCapacity = 32;
        private const int MaxPooledBuckets = 2048;

        private sealed class ChunkBucket
        {
            public int[] Indices;
            public int Count;

            public ChunkBucket(int initialCapacity)
            {
                Indices = new int[initialCapacity];
                Count = 0;
            }

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public void Add(int pieceIdx)
            {
                if (Count == Indices.Length)
                {
                    int newCap = Indices.Length < 16 ? 16 : Indices.Length * 2;
                    Array.Resize(ref Indices, newCap);
                }
                Indices[Count++] = pieceIdx;
            }

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public bool RemoveUnordered(int pieceIdx)
            {
                int count = Count;
                int[] arr = Indices;
                for (int i = 0; i < count; i++)
                {
                    if (arr[i] == pieceIdx)
                    {
                        int last = count - 1;
                        arr[i] = arr[last];
                        Count = last;
                        return true;
                    }
                }
                return false;
            }
        }

        private readonly Dictionary<long, ChunkBucket> _chunks;
        private readonly Stack<ChunkBucket> _bucketPool;

        private byte[] _piecePresent;
        private int[] _pieceMinCx;
        private int[] _pieceMaxCx;
        private int[] _pieceMinCz;
        private int[] _pieceMaxCz;
        private int _indexedPieceCount;

        public int ActiveChunkCount => _chunks.Count;
        public int IndexedPieceCount => _indexedPieceCount;
        public int PieceCapacity => _piecePresent.Length;

        public TimberChunkSpatialIndex(
            int initialChunkCapacity = DefaultInitialChunkCapacity,
            int initialPieceCapacity = DefaultInitialPieceCapacity)
        {
            int chunkCap = System.Math.Max(16, initialChunkCapacity);
            int pieceCap = System.Math.Max(16, initialPieceCapacity);
            _chunks = new Dictionary<long, ChunkBucket>(chunkCap);
            _bucketPool = new Stack<ChunkBucket>(64);
            _piecePresent = new byte[pieceCap];
            _pieceMinCx = new int[pieceCap];
            _pieceMaxCx = new int[pieceCap];
            _pieceMinCz = new int[pieceCap];
            _pieceMaxCz = new int[pieceCap];
            _indexedPieceCount = 0;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int WorldToChunkCoord(float coordMeters)
        {
            return (int)MathF.Floor(coordMeters * InvChunkSizeMeters);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static long PackChunkKey(int cx, int cz)
        {
            return ((long)cx << 32) | (uint)cz;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void UnpackChunkKey(long key, out int cx, out int cz)
        {
            cx = (int)(key >> 32);
            cz = (int)(uint)key;
        }

        /// <summary>
        /// Bir RigidStructurePiece'in (OBB ve silindir sekillerini kapsayan) dunya AABB sinirlarini hesaplar.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void ComputePieceWorldAabb(in RigidStructurePiece piece, out Vector3 worldMin, out Vector3 worldMax)
        {
            OrientedBox3D obb = OrientedBox3D.FromPiece(in piece);
            Vector3 h = obb.HalfExtents;
            float ex = MathF.Abs(obb.AxisX.X) * h.X + MathF.Abs(obb.AxisY.X) * h.Y + MathF.Abs(obb.AxisZ.X) * h.Z;
            float ey = MathF.Abs(obb.AxisX.Y) * h.X + MathF.Abs(obb.AxisY.Y) * h.Y + MathF.Abs(obb.AxisZ.Y) * h.Z;
            float ez = MathF.Abs(obb.AxisX.Z) * h.X + MathF.Abs(obb.AxisY.Z) * h.Y + MathF.Abs(obb.AxisZ.Z) * h.Z;
            Vector3 ext = new Vector3(ex, ey, ez);
            worldMin = obb.Center - ext;
            worldMax = obb.Center + ext;
        }

        public void Clear()
        {
            foreach (KeyValuePair<long, ChunkBucket> kvp in _chunks)
            {
                ChunkBucket bucket = kvp.Value;
                bucket.Count = 0;
                if (_bucketPool.Count < MaxPooledBuckets)
                {
                    _bucketPool.Push(bucket);
                }
            }
            _chunks.Clear();
            Array.Clear(_piecePresent, 0, _piecePresent.Length);
            _indexedPieceCount = 0;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void UpsertPiece(int pieceIdx, in RigidStructurePiece piece)
        {
            ComputePieceWorldAabb(in piece, out Vector3 worldMin, out Vector3 worldMax);
            UpsertPiece(pieceIdx, worldMin, worldMax);
        }

        public void UpsertPiece(int pieceIdx, Vector3 worldMin, Vector3 worldMax)
        {
            if (pieceIdx < 0)
                return;

            if (!IsFinite(worldMin.X) || !IsFinite(worldMin.Z) || !IsFinite(worldMax.X) || !IsFinite(worldMax.Z))
            {
                RemovePiece(pieceIdx);
                return;
            }

            float minX = worldMin.X <= worldMax.X ? worldMin.X : worldMax.X;
            float maxX = worldMin.X <= worldMax.X ? worldMax.X : worldMin.X;
            float minZ = worldMin.Z <= worldMax.Z ? worldMin.Z : worldMax.Z;
            float maxZ = worldMin.Z <= worldMax.Z ? worldMax.Z : worldMin.Z;

            int newMinCx = WorldToChunkCoord(minX);
            int newMaxCx = WorldToChunkCoord(maxX);
            int newMinCz = WorldToChunkCoord(minZ);
            int newMaxCz = WorldToChunkCoord(maxZ);

            EnsurePieceCapacity(pieceIdx);

            if (_piecePresent[pieceIdx] != 0)
            {
                int oldMinCx = _pieceMinCx[pieceIdx];
                int oldMaxCx = _pieceMaxCx[pieceIdx];
                int oldMinCz = _pieceMinCz[pieceIdx];
                int oldMaxCz = _pieceMaxCz[pieceIdx];

                if (oldMinCx == newMinCx && oldMaxCx == newMaxCx &&
                    oldMinCz == newMinCz && oldMaxCz == newMaxCz)
                {
                    return;
                }

                // Eski dikdortgenden yeni disinda kalan chunk'lardan cikar
                for (int cz = oldMinCz; cz <= oldMaxCz; cz++)
                {
                    bool zInNew = cz >= newMinCz && cz <= newMaxCz;
                    for (int cx = oldMinCx; cx <= oldMaxCx; cx++)
                    {
                        if (zInNew && cx >= newMinCx && cx <= newMaxCx)
                            continue;
                        RemoveFromChunk(cx, cz, pieceIdx);
                    }
                }

                // Yeni dikdortgende eskide olmayan chunk'lara ekle
                for (int cz = newMinCz; cz <= newMaxCz; cz++)
                {
                    bool zInOld = cz >= oldMinCz && cz <= oldMaxCz;
                    for (int cx = newMinCx; cx <= newMaxCx; cx++)
                    {
                        if (zInOld && cx >= oldMinCx && cx <= oldMaxCx)
                            continue;
                        AddToChunk(cx, cz, pieceIdx);
                    }
                }
            }
            else
            {
                _piecePresent[pieceIdx] = 1;
                _indexedPieceCount++;
                for (int cz = newMinCz; cz <= newMaxCz; cz++)
                {
                    for (int cx = newMinCx; cx <= newMaxCx; cx++)
                    {
                        AddToChunk(cx, cz, pieceIdx);
                    }
                }
            }

            _pieceMinCx[pieceIdx] = newMinCx;
            _pieceMaxCx[pieceIdx] = newMaxCx;
            _pieceMinCz[pieceIdx] = newMinCz;
            _pieceMaxCz[pieceIdx] = newMaxCz;
        }

        public void RemovePiece(int pieceIdx)
        {
            if ((uint)pieceIdx >= (uint)_piecePresent.Length || _piecePresent[pieceIdx] == 0)
                return;

            int oldMinCx = _pieceMinCx[pieceIdx];
            int oldMaxCx = _pieceMaxCx[pieceIdx];
            int oldMinCz = _pieceMinCz[pieceIdx];
            int oldMaxCz = _pieceMaxCz[pieceIdx];

            for (int cz = oldMinCz; cz <= oldMaxCz; cz++)
            {
                for (int cx = oldMinCx; cx <= oldMaxCx; cx++)
                {
                    RemoveFromChunk(cx, cz, pieceIdx);
                }
            }

            _piecePresent[pieceIdx] = 0;
            _indexedPieceCount--;
        }

        /// <summary>
        /// Hedef (cx, cz) chunk kovasindaki tam parca sayisini dondurur (O(1), 0 B GC).
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public int GetSingleChunkBucketCount(int cx, int cz)
        {
            return _chunks.TryGetValue(PackChunkKey(cx, cz), out ChunkBucket? bucket) && bucket != null
                ? bucket.Count
                : 0;
        }

        /// <summary>
        /// Yalnizca hedef (cx, cz) chunk kovasindaki parca indekslerini dondurur (komsu 8 chunk taranmaz, 0 B GC).
        /// </summary>
        public int QuerySingleChunk(int cx, int cz, Span<int> outPieceIndices)
        {
            if (_chunks.Count == 0 || outPieceIndices.Length == 0)
                return 0;

            if (!_chunks.TryGetValue(PackChunkKey(cx, cz), out ChunkBucket? bucket) || bucket == null)
                return 0;

            int count = bucket.Count;
            int copyCount = count <= outPieceIndices.Length ? count : outPieceIndices.Length;
            int[] indices = bucket.Indices;
            for (int i = 0; i < copyCount; i++)
            {
                outPieceIndices[i] = indices[i];
            }
            return copyCount;
        }

        /// <summary>
        /// Yalnizca hedef (cx, cz) chunk kovasindaki parca indekslerini verilen listeye yazar (komsu 8 chunk taranmaz).
        /// </summary>
        public int QuerySingleChunk(int cx, int cz, List<int> outIndices)
        {
            if (outIndices == null)
                throw new ArgumentNullException(nameof(outIndices));

            outIndices.Clear();
            if (_chunks.Count == 0)
                return 0;

            if (!_chunks.TryGetValue(PackChunkKey(cx, cz), out ChunkBucket? bucket) || bucket == null)
                return 0;

            int count = bucket.Count;
            int[] indices = bucket.Indices;
            for (int i = 0; i < count; i++)
            {
                outIndices.Add(indices[i]);
            }
            return count;
        }

        public int QueryAabbXZ(
            float minX,
            float minZ,
            float maxX,
            float maxZ,
            Span<int> outUniquePieceIndices,
            int[] visitStampScratch,
            ref int curStamp)
        {
            if (_chunks.Count == 0 || outUniquePieceIndices.Length == 0)
                return 0;

            if (minX > maxX) { float tmp = minX; minX = maxX; maxX = tmp; }
            if (minZ > maxZ) { float tmp = minZ; minZ = maxZ; maxZ = tmp; }

            int minCx = WorldToChunkCoord(minX);
            int maxCx = WorldToChunkCoord(maxX);
            int minCz = WorldToChunkCoord(minZ);
            int maxCz = WorldToChunkCoord(maxZ);

            int stamp = NextVisitStamp(visitStampScratch, ref curStamp);
            int outCount = 0;
            int outCap = outUniquePieceIndices.Length;

            for (int cz = minCz; cz <= maxCz; cz++)
            {
                for (int cx = minCx; cx <= maxCx; cx++)
                {
                    if (EmitChunkBucket(cx, cz, stamp, visitStampScratch, outUniquePieceIndices, ref outCount, outCap))
                        return outCount;
                }
            }

            return outCount;
        }

        public int QueryRayXZ(
            Vector3 origin,
            Vector3 dir,
            float maxDist,
            float padM,
            Span<int> outUniquePieceIndices,
            int[] visitStampScratch,
            ref int curStamp)
        {
            if (_chunks.Count == 0 || outUniquePieceIndices.Length == 0)
                return 0;

            float clampedDist = System.Math.Max(0f, maxDist);
            float pad = System.Math.Max(0f, padM);
            float dirLenSq = dir.LengthSquared();

            float x0 = origin.X;
            float z0 = origin.Z;
            float x1 = x0;
            float z1 = z0;

            if (clampedDist > 0f && dirLenSq > 1e-12f)
            {
                float invDirLen = 1.0f / MathF.Sqrt(dirLenSq);
                x1 = x0 + dir.X * invDirLen * clampedDist;
                z1 = z0 + dir.Z * invDirLen * clampedDist;
            }

            float segDx = x1 - x0;
            float segDz = z1 - z0;
            if (segDx * segDx + segDz * segDz <= 1e-10f)
            {
                return QueryAabbXZ(x0 - pad, z0 - pad, x0 + pad, z0 + pad, outUniquePieceIndices, visitStampScratch, ref curStamp);
            }

            int cx = WorldToChunkCoord(x0);
            int cz = WorldToChunkCoord(z0);
            int endCx = WorldToChunkCoord(x1);
            int endCz = WorldToChunkCoord(z1);

            int stepX = segDx > 0f ? 1 : (segDx < 0f ? -1 : 0);
            int stepZ = segDz > 0f ? 1 : (segDz < 0f ? -1 : 0);

            float tDeltaX = stepX != 0 ? MathF.Abs(ChunkSizeMeters / segDx) : float.PositiveInfinity;
            float tDeltaZ = stepZ != 0 ? MathF.Abs(ChunkSizeMeters / segDz) : float.PositiveInfinity;

            float tMaxX = stepX > 0
                ? (((cx + 1) * ChunkSizeMeters) - x0) / segDx
                : (stepX < 0 ? ((cx * ChunkSizeMeters) - x0) / segDx : float.PositiveInfinity);

            float tMaxZ = stepZ > 0
                ? (((cz + 1) * ChunkSizeMeters) - z0) / segDz
                : (stepZ < 0 ? ((cz * ChunkSizeMeters) - z0) / segDz : float.PositiveInfinity);

            int stamp = NextVisitStamp(visitStampScratch, ref curStamp);
            int outCount = 0;
            int outCap = outUniquePieceIndices.Length;

            int maxSteps = System.Math.Abs(endCx - cx) + System.Math.Abs(endCz - cz) + 4;
            float tCur = 0f;

            for (int step = 0; step < maxSteps; step++)
            {
                float tNext = System.Math.Min(1.0f, System.Math.Min(tMaxX, tMaxZ));

                if (pad <= 0f)
                {
                    if (EmitChunkBucket(cx, cz, stamp, visitStampScratch, outUniquePieceIndices, ref outCount, outCap))
                        return outCount;
                }
                else
                {
                    float sx0 = x0 + segDx * tCur;
                    float sz0 = z0 + segDz * tCur;
                    float sx1 = x0 + segDx * tNext;
                    float sz1 = z0 + segDz * tNext;

                    int subMinCx = WorldToChunkCoord(System.Math.Min(sx0, sx1) - pad);
                    int subMaxCx = WorldToChunkCoord(System.Math.Max(sx0, sx1) + pad);
                    int subMinCz = WorldToChunkCoord(System.Math.Min(sz0, sz1) - pad);
                    int subMaxCz = WorldToChunkCoord(System.Math.Max(sz0, sz1) + pad);

                    for (int qz = subMinCz; qz <= subMaxCz; qz++)
                    {
                        for (int qx = subMinCx; qx <= subMaxCx; qx++)
                        {
                            if (EmitChunkBucket(qx, qz, stamp, visitStampScratch, outUniquePieceIndices, ref outCount, outCap))
                                return outCount;
                        }
                    }
                }

                if (cx == endCx && cz == endCz)
                    break;
                if (tNext >= 1.0f && tMaxX >= 1.0f && tMaxZ >= 1.0f)
                    break;

                if (tMaxX < tMaxZ)
                {
                    tCur = tMaxX;
                    cx += stepX;
                    tMaxX += tDeltaX;
                }
                else if (tMaxZ < tMaxX)
                {
                    tCur = tMaxZ;
                    cz += stepZ;
                    tMaxZ += tDeltaZ;
                }
                else
                {
                    tCur = tMaxX;
                    cx += stepX;
                    cz += stepZ;
                    tMaxX += tDeltaX;
                    tMaxZ += tDeltaZ;
                }
            }

            return outCount;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static int NextVisitStamp(int[] visitStampScratch, ref int curStamp)
        {
            curStamp++;
            if (curStamp <= 0)
            {
                if (visitStampScratch.Length > 0)
                {
                    Array.Clear(visitStampScratch, 0, visitStampScratch.Length);
                }
                curStamp = 1;
            }
            return curStamp;
        }

        /// <summary>
        /// Kova elemanlarini tekillestirerek ekler. Cikti tamponu dolduysa true doner.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private bool EmitChunkBucket(
            int cx,
            int cz,
            int stamp,
            int[] visitStampScratch,
            Span<int> outUniquePieceIndices,
            ref int outCount,
            int outCap)
        {
            if (!_chunks.TryGetValue(PackChunkKey(cx, cz), out ChunkBucket? bucket) || bucket == null)
                return false;

            int count = bucket.Count;
            int[] indices = bucket.Indices;
            int stampLen = visitStampScratch.Length;

            for (int i = 0; i < count; i++)
            {
                int pieceIdx = indices[i];
                if ((uint)pieceIdx < (uint)stampLen)
                {
                    if (visitStampScratch[pieceIdx] == stamp)
                        continue;
                    visitStampScratch[pieceIdx] = stamp;
                }
                else
                {
                    bool duplicate = false;
                    for (int j = 0; j < outCount; j++)
                    {
                        if (outUniquePieceIndices[j] == pieceIdx)
                        {
                            duplicate = true;
                            break;
                        }
                    }
                    if (duplicate)
                        continue;
                }

                outUniquePieceIndices[outCount++] = pieceIdx;
                if (outCount >= outCap)
                    return true;
            }

            return false;
        }

        private void AddToChunk(int cx, int cz, int pieceIdx)
        {
            long key = PackChunkKey(cx, cz);
            if (!_chunks.TryGetValue(key, out ChunkBucket? bucket) || bucket == null)
            {
                bucket = _bucketPool.Count > 0
                    ? _bucketPool.Pop()
                    : new ChunkBucket(DefaultBucketCapacity);
                bucket.Count = 0;
                _chunks[key] = bucket;
            }
            bucket.Add(pieceIdx);
        }

        private void RemoveFromChunk(int cx, int cz, int pieceIdx)
        {
            long key = PackChunkKey(cx, cz);
            if (!_chunks.TryGetValue(key, out ChunkBucket? bucket) || bucket == null)
                return;

            bucket.RemoveUnordered(pieceIdx);
            if (bucket.Count == 0)
            {
                _chunks.Remove(key);
                if (_bucketPool.Count < MaxPooledBuckets)
                {
                    _bucketPool.Push(bucket);
                }
            }
        }

        private void EnsurePieceCapacity(int pieceIdx)
        {
            if (pieceIdx < _piecePresent.Length)
                return;

            int newCap = _piecePresent.Length;
            while (newCap <= pieceIdx)
            {
                newCap *= 2;
            }

            Array.Resize(ref _piecePresent, newCap);
            Array.Resize(ref _pieceMinCx, newCap);
            Array.Resize(ref _pieceMaxCx, newCap);
            Array.Resize(ref _pieceMinCz, newCap);
            Array.Resize(ref _pieceMaxCz, newCap);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool IsFinite(float v)
        {
            return !(float.IsNaN(v) || float.IsInfinity(v));
        }
    }
}
