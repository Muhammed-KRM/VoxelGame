#nullable enable
using System;
using System.Collections.Generic;
using Stratocraft.Core.Constants;
using Stratocraft.Voxel.Data;

namespace Stratocraft.Physics.Voxel
{
    /// <summary>
    /// Faz S2 (HATA-4 Kesin Cozumu): Kazi, duzleme veya TNT patlamasi sonrasinda cevresi acilan
    /// ve anakara/alt zeminle baglantisi kopan kucuk (&lt;= 16 voksel) yuzen toprak/kaya/yaprak adalarini
    /// 6-komsu BFS ile tespit edip temizler; buyuk kopuk adalari opsiyonel callback'e bildirir.
    /// DEC-05 akiskan dosyalarina (su/lav/asit) ASLA dokunmaz!
    /// </summary>
    public readonly struct FloatingVoxelSweepResult
    {
        public readonly int ClearedSmallVoxelCount;
        public readonly int ClearedSmallIslandCount;
        public readonly int LargeFloatingIslandCount;
        public readonly int TouchedChunkCount;

        public FloatingVoxelSweepResult(
            int clearedSmallVoxelCount,
            int clearedSmallIslandCount,
            int largeFloatingIslandCount,
            int touchedChunkCount)
        {
            ClearedSmallVoxelCount = clearedSmallVoxelCount;
            ClearedSmallIslandCount = clearedSmallIslandCount;
            LargeFloatingIslandCount = largeFloatingIslandCount;
            TouchedChunkCount = touchedChunkCount;
        }
    }

    public static class FloatingVoxelIslandSweeper
    {
        public const int DefaultSmallIslandThreshold = 16;
        public const int DefaultMaxVisitedPerComponent = 64;
        private static readonly int[] Dx = { 1, -1, 0, 0, 0, 0 };
        private static readonly int[] Dy = { 0, 0, 1, -1, 0, 0 };
        private static readonly int[] Dz = { 0, 0, 0, 0, 1, -1 };

        /// <summary>
        /// Verilen dunya sinir kutusunun +haloM genisletilmis cevresinde 6-komsu BFS taramasi yapar.
        /// Kucuk kopuk adalar (<= smallIslandMaxVoxels) dogrudan 0u olarak temizlenir.
        /// </summary>
        public static FloatingVoxelSweepResult SweepRegion(
            Dictionary<(int cx, int cz), uint[]>? worldChunks,
            int minX, int minY, int minZ,
            int maxX, int maxY, int maxZ,
            int haloVoxels = 3,
            int smallIslandMaxVoxels = DefaultSmallIslandThreshold,
            Action<int, int>? onChunkTouched = null,
            Action<int, int, int, int>? onLargeFloatingIslandFound = null)
        {
            if (worldChunks == null || worldChunks.Count == 0)
            {
                return new FloatingVoxelSweepResult(0, 0, 0, 0);
            }

            int sx0 = minX - haloVoxels;
            int sx1 = maxX + haloVoxels;
            int sy0 = Math.Max(1, minY - 1);
            int sy1 = Math.Min(250, maxY + haloVoxels);
            int sz0 = minZ - haloVoxels;
            int sz1 = maxZ + haloVoxels;

            // Zemin alt sınırı: sy0'ın 2 blok altına kadar inen her bileşen anakaraya bağlı kabul edilir.
            int anchorFloorY = Math.Max(0, sy0 - 2);
            int maxCheck = Math.Max(smallIslandMaxVoxels + 1, DefaultMaxVisitedPerComponent);

            var visited = new HashSet<long>();
            var queue = new Queue<(int x, int y, int z)>(64);
            var comp = new List<(int x, int y, int z)>(64);
            var dirtyChunks = new HashSet<(int cx, int cz)>();

            int clearedVoxels = 0;
            int clearedIslands = 0;
            int largeIslands = 0;

            for (int y = sy0; y <= sy1; y++)
            {
                for (int z = sz0; z <= sz1; z++)
                {
                    for (int x = sx0; x <= sx1; x++)
                    {
                        if (!IsSolidNonFluid(worldChunks, x, y, z)) continue;
                        long key = PackCoordKey(x, y, z);
                        if (!visited.Add(key)) continue;

                        queue.Clear();
                        comp.Clear();
                        queue.Enqueue((x, y, z));
                        comp.Add((x, y, z));
                        bool grounded = false;

                        while (queue.Count > 0)
                        {
                            var cur = queue.Dequeue();
                            if (cur.y <= anchorFloorY)
                            {
                                grounded = true;
                                break;
                            }
                            if (comp.Count > maxCheck)
                            {
                                // Cok buyuk kutle (muhtemelen anakara veya buyuk tepe): bu bileseni atla
                                grounded = true;
                                break;
                            }

                            for (int d = 0; d < 6; d++)
                            {
                                int nx = cur.x + Dx[d];
                                int ny = cur.y + Dy[d];
                                int nz = cur.z + Dz[d];
                                if (ny < 0 || ny > 252) continue;

                                if (!IsSolidNonFluid(worldChunks, nx, ny, nz)) continue;

                                // Tarama bolgesinin cok disina tasarsa anakara kabul et (performans korumasi)
                                if (nx < sx0 - 4 || nx > sx1 + 4 || nz < sz0 - 4 || nz > sz1 + 4 || ny < anchorFloorY)
                                {
                                    grounded = true;
                                    break;
                                }

                                long nk = PackCoordKey(nx, ny, nz);
                                if (visited.Add(nk))
                                {
                                    queue.Enqueue((nx, ny, nz));
                                    comp.Add((nx, ny, nz));
                                }
                            }

                            if (grounded) break;
                        }

                        if (!grounded)
                        {
                            if (comp.Count <= smallIslandMaxVoxels)
                            {
                                for (int i = 0; i < comp.Count; i++)
                                {
                                    var p = comp[i];
                                    if (ClearVoxel(worldChunks, p.x, p.y, p.z))
                                    {
                                        clearedVoxels++;
                                        MarkChunkAndNeighbors(p.x, p.z, dirtyChunks, onChunkTouched);
                                    }
                                }
                                clearedIslands++;
                            }
                            else
                            {
                                largeIslands++;
                                onLargeFloatingIslandFound?.Invoke(x, y, z, comp.Count);
                            }
                        }
                    }
                }
            }

            return new FloatingVoxelSweepResult(clearedVoxels, clearedIslands, largeIslands, dirtyChunks.Count);
        }

        private static bool IsSolidNonFluid(Dictionary<(int cx, int cz), uint[]> worldChunks, int gx, int gy, int gz)
        {
            if (gy < 0) return false;
            int cx = gx >> 4;
            int cz = gz >> 4;
            if (!worldChunks.TryGetValue((cx, cz), out uint[]? vox) || vox == null) return false;
            if (gy >= (vox.Length >> 8)) return false;
            int lx = gx - (cx << 4);
            int lz = gz - (cz << 4);
            uint raw = vox[(gy << 8) | (lz << 4) | lx];
            if (raw == 0u) return false;
            byte mat = VoxelBitUtility.GetMaterialId(raw);
            return mat != MaterialIdCatalog.Air &&
                   mat != MaterialIdCatalog.FiniteWaterSurface &&
                   mat != MaterialIdCatalog.FiniteLavaSurface &&
                   mat != MaterialIdCatalog.FiniteAcidSurface;
        }

        private static bool ClearVoxel(Dictionary<(int cx, int cz), uint[]> worldChunks, int gx, int gy, int gz)
        {
            int cx = gx >> 4;
            int cz = gz >> 4;
            if (!worldChunks.TryGetValue((cx, cz), out uint[]? vox) || vox == null) return false;
            if (gy < 0 || gy >= (vox.Length >> 8)) return false;
            int lx = gx - (cx << 4);
            int lz = gz - (cz << 4);
            int idx = (gy << 8) | (lz << 4) | lx;
            if (vox[idx] == 0u) return false;
            vox[idx] = 0u;
            return true;
        }

        private static void MarkChunkAndNeighbors(int gx, int gz, HashSet<(int cx, int cz)> dirty, Action<int, int>? cb)
        {
            int cx = gx >> 4;
            int cz = gz >> 4;
            int lx = gx - (cx << 4);
            int lz = gz - (cz << 4);
            if (dirty.Add((cx, cz))) cb?.Invoke(cx, cz);
            if (lx == 0 && dirty.Add((cx - 1, cz))) cb?.Invoke(cx - 1, cz);
            if (lx == 15 && dirty.Add((cx + 1, cz))) cb?.Invoke(cx + 1, cz);
            if (lz == 0 && dirty.Add((cx, cz - 1))) cb?.Invoke(cx, cz - 1);
            if (lz == 15 && dirty.Add((cx, cz + 1))) cb?.Invoke(cx, cz + 1);
        }

        private static long PackCoordKey(int x, int y, int z)
        {
            long ux = ((long)(x + 524288)) & 0xFFFFF;
            long uz = ((long)(z + 524288)) & 0xFFFFF;
            long uy = ((long)(y + 16)) & 0xFFF;
            return (ux << 32) | (uz << 12) | uy;
        }
    }
}
