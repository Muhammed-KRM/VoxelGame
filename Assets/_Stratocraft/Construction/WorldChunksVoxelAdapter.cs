#nullable enable
using System;
using System.Collections.Generic;
using System.Numerics;
using Stratocraft.Contracts.Construction;
using Stratocraft.Core.Constants;
using Stratocraft.Voxel.Data;

namespace Stratocraft.Construction
{
    /// <summary>
    /// Sozluk tabanli dunya voksel yiginini (_worldChunks) IWorldVoxelReader sozlesmesine baglayan
    /// motor-bagimsiz (0-Unity) adaptör. Kazilan her chunk + sinir komsulari onChunkTouched ile bildirilir.
    /// </summary>
    public sealed class WorldChunksVoxelAdapter : IWorldVoxelReader
    {
        private readonly Dictionary<(int cx, int cz), uint[]>? _worldChunks;
        private readonly Action<int, int>? _onChunkTouched;
        private readonly int _minEditableY;
        private readonly int _maxEditableY;
        private readonly HashSet<(int cx, int cz)> _touchedChunks = new HashSet<(int cx, int cz)>();

        public int TouchedChunkCount => _touchedChunks.Count;

        public WorldChunksVoxelAdapter(
            Dictionary<(int cx, int cz), uint[]>? worldChunks,
            Action<int, int>? onChunkTouched = null,
            int minEditableY = 1,
            int maxEditableY = 250)
        {
            _worldChunks = worldChunks;
            _onChunkTouched = onChunkTouched;
            _minEditableY = Math.Max(1, minEditableY);
            _maxEditableY = Math.Max(_minEditableY, maxEditableY);
        }

        public bool TrySampleSolidMaterialAt(Vector3 worldPos, out byte materialId)
        {
            materialId = 0;
            if (_worldChunks == null) return false;

            int gx = (int)MathF.Floor(worldPos.X);
            int gy = (int)MathF.Floor(worldPos.Y);
            int gz = (int)MathF.Floor(worldPos.Z);
            if (gy < 0) return false;

            int cx = gx >> 4;
            int cz = gz >> 4;
            if (!_worldChunks.TryGetValue((cx, cz), out uint[]? vox) || vox == null) return false;

            int maxY = (vox.Length >> 8) - 1;
            if (gy > maxY) return false;

            int lx = gx - (cx << 4);
            int lz = gz - (cz << 4);
            uint raw = vox[(gy << 8) | (lz << 4) | lx];
            if (raw == 0u) return false;

            byte mat = VoxelBitUtility.GetMaterialId(raw);
            if (mat == MaterialIdCatalog.Air ||
                mat == MaterialIdCatalog.FiniteWaterSurface ||
                mat == MaterialIdCatalog.FiniteLavaSurface ||
                mat == MaterialIdCatalog.FiniteAcidSurface)
            {
                return false;
            }

            materialId = mat;
            return true;
        }

        public bool TryTraceDownwardSolidVoxel(
            Vector3 startWorldPos,
            float maxDepthM,
            out float solidSurfaceY,
            out byte materialId)
        {
            solidSurfaceY = startWorldPos.Y - MathF.Max(0f, maxDepthM);
            materialId = 0;
            if (_worldChunks == null || maxDepthM <= 0f) return false;

            int gx = (int)MathF.Floor(startWorldPos.X);
            int gz = (int)MathF.Floor(startWorldPos.Z);
            int cx = gx >> 4;
            int cz = gz >> 4;
            if (!_worldChunks.TryGetValue((cx, cz), out uint[]? vox) || vox == null) return false;

            int maxChunkY = (vox.Length >> 8) - 1;
            int yStart = Math.Clamp((int)MathF.Floor(startWorldPos.Y), 0, maxChunkY);
            int yEnd = Math.Clamp((int)MathF.Floor(startWorldPos.Y - maxDepthM), 0, yStart);
            int lx = gx - (cx << 4);
            int lz = gz - (cz << 4);
            int col = (lz << 4) | lx;

            for (int gy = yStart; gy >= yEnd; gy--)
            {
                uint raw = vox[(gy << 8) | col];
                if (raw == 0u) continue;
                byte mat = VoxelBitUtility.GetMaterialId(raw);
                if (mat == MaterialIdCatalog.Air ||
                    mat == MaterialIdCatalog.FiniteWaterSurface ||
                    mat == MaterialIdCatalog.FiniteLavaSurface ||
                    mat == MaterialIdCatalog.FiniteAcidSurface)
                {
                    continue;
                }
                solidSurfaceY = gy + 1.0f;
                materialId = mat;
                return true;
            }

            return false;
        }

        public int CarveAxisAlignedBoxAir(Vector3 minWorld, Vector3 maxWorld)
        {
            if (_worldChunks == null) return 0;

            int x0 = (int)MathF.Floor(MathF.Min(minWorld.X, maxWorld.X));
            int x1 = (int)MathF.Ceiling(MathF.Max(minWorld.X, maxWorld.X));
            int z0 = (int)MathF.Floor(MathF.Min(minWorld.Z, maxWorld.Z));
            int z1 = (int)MathF.Ceiling(MathF.Max(minWorld.Z, maxWorld.Z));
            int yBot = Math.Clamp((int)MathF.Floor(MathF.Min(minWorld.Y, maxWorld.Y)), _minEditableY, _maxEditableY);
            int yTop = Math.Clamp((int)MathF.Ceiling(MathF.Max(minWorld.Y, maxWorld.Y)), yBot, _maxEditableY);

            int carved = 0;
            for (int gx = x0; gx <= x1; gx++)
            {
                int cx = gx >> 4;
                int lx = gx - (cx << 4);
                for (int gz = z0; gz <= z1; gz++)
                {
                    int cz = gz >> 4;
                    if (!_worldChunks.TryGetValue((cx, cz), out uint[]? vox) || vox == null) continue;
                    int lz = gz - (cz << 4);
                    int chunkMaxY = Math.Min(yTop, (vox.Length >> 8) - 1);
                    bool columnModified = false;

                    for (int gy = yBot; gy <= chunkMaxY; gy++)
                    {
                        int idx = (gy << 8) | (lz << 4) | lx;
                        if (vox[idx] != 0u)
                        {
                            vox[idx] = 0u;
                            carved++;
                            columnModified = true;
                        }
                    }

                    if (columnModified)
                    {
                        NotifyTouchedChunk(cx, cz);
                        if (lx == 0) NotifyTouchedChunk(cx - 1, cz);
                        if (lx == 15) NotifyTouchedChunk(cx + 1, cz);
                        if (lz == 0) NotifyTouchedChunk(cx, cz - 1);
                        if (lz == 15) NotifyTouchedChunk(cx, cz + 1);
                    }
                }
            }

            return carved;
        }

        private void NotifyTouchedChunk(int cx, int cz)
        {
            if (_touchedChunks.Add((cx, cz)))
            {
                _onChunkTouched?.Invoke(cx, cz);
            }
        }
    }
}
