#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;

namespace Stratocraft.Voxel.Data
{
    /// <summary>
    /// 5N1K Alan 7 — Sifir-bit maliyetli (VoxelCell 32-bit yerlesimine dokunmadan) seyrek Yaratıcı Mod voksel maskesi.
    /// Her 16x256x16 = 65.536 voksel chunk icin 1024 adet ulong (8 KB); saf Survival dunyalarda 0 B ayirir.
    /// Tum bitleri 0 olan chunk dizisi otomatik olarak sozlukten dusurulur.
    /// </summary>
    public sealed class CreativeCreatedVoxelMask
    {
        public const int ChunkWidth = 16;
        public const int ChunkDepth = 16;
        public const int ChunkHeight = 256;
        public const int TotalVoxelsPerChunk = ChunkWidth * ChunkDepth * ChunkHeight; // 65.536
        public const int UlongsPerChunk = TotalVoxelsPerChunk / 64; // 1.024 (8 KB)
        public const uint SerializationMagic = 0x4D565243u; // 'CRVM'
        public const int SerializationVersion = 1;

        private readonly Dictionary<(int cx, int cz), ulong[]> _chunkMasks = new();

        public int AllocatedChunkCount => _chunkMasks.Count;

        public long EstimatedAllocatedBytes => (long)_chunkMasks.Count * UlongsPerChunk * sizeof(ulong);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int ComputeFlatIndex(int localX, int localY, int localZ)
        {
            return (localY << 8) | (localZ << 4) | localX;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void WorldToChunkAndLocal(int wx, int wy, int wz, out int cx, out int cz, out int lx, out int ly, out int lz)
        {
            cx = FloorDiv16(wx);
            cz = FloorDiv16(wz);
            lx = wx - (cx << 4);
            ly = wy;
            lz = wz - (cz << 4);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static int FloorDiv16(int v) => v >= 0 ? (v >> 4) : (((v + 1) >> 4) - 1);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool IsValidLocal(int lx, int ly, int lz)
            => (uint)lx < ChunkWidth && (uint)ly < ChunkHeight && (uint)lz < ChunkDepth;

        public bool IsCreativeCreated(int wx, int wy, int wz)
        {
            WorldToChunkAndLocal(wx, wy, wz, out int cx, out int cz, out int lx, out int ly, out int lz);
            return IsCreativeCreatedLocal(cx, cz, lx, ly, lz);
        }

        public bool IsCreativeCreatedLocal(int cx, int cz, int lx, int ly, int lz)
        {
            if (!IsValidLocal(lx, ly, lz)) return false;
            if (!_chunkMasks.TryGetValue((cx, cz), out ulong[]? bits)) return false;
            int flat = ComputeFlatIndex(lx, ly, lz);
            return (bits[flat >> 6] & (1UL << (flat & 63))) != 0UL;
        }

        public void SetCreativeCreated(int wx, int wy, int wz, bool value = true)
        {
            WorldToChunkAndLocal(wx, wy, wz, out int cx, out int cz, out int lx, out int ly, out int lz);
            SetCreativeCreatedLocal(cx, cz, lx, ly, lz, value);
        }

        public void SetCreativeCreatedLocal(int cx, int cz, int lx, int ly, int lz, bool value = true)
        {
            if (!IsValidLocal(lx, ly, lz)) return;

            int flat = ComputeFlatIndex(lx, ly, lz);
            int wordIdx = flat >> 6;
            ulong mask = 1UL << (flat & 63);
            var key = (cx, cz);

            if (value)
            {
                if (!_chunkMasks.TryGetValue(key, out ulong[]? bits))
                {
                    bits = new ulong[UlongsPerChunk];
                    _chunkMasks[key] = bits;
                }
                bits[wordIdx] |= mask;
            }
            else if (_chunkMasks.TryGetValue(key, out ulong[]? bits))
            {
                bits[wordIdx] &= ~mask;
                if (IsAllZero(bits))
                {
                    _chunkMasks.Remove(key);
                }
            }
        }

        /// <summary>
        /// Survival kazisinda veya [C] vakumda bit=1 ise temizler ve true doner (0 drop / 0 Q24.8 kurali).
        /// </summary>
        public bool ConsumeIfCreativeCreated(int wx, int wy, int wz)
        {
            WorldToChunkAndLocal(wx, wy, wz, out int cx, out int cz, out int lx, out int ly, out int lz);
            return ConsumeIfCreativeCreatedLocal(cx, cz, lx, ly, lz);
        }

        public bool ConsumeIfCreativeCreatedLocal(int cx, int cz, int lx, int ly, int lz)
        {
            if (!IsValidLocal(lx, ly, lz)) return false;
            var key = (cx, cz);
            if (!_chunkMasks.TryGetValue(key, out ulong[]? bits)) return false;

            int flat = ComputeFlatIndex(lx, ly, lz);
            int wordIdx = flat >> 6;
            ulong mask = 1UL << (flat & 63);
            if ((bits[wordIdx] & mask) == 0UL) return false;

            bits[wordIdx] &= ~mask;
            if (IsAllZero(bits))
            {
                _chunkMasks.Remove(key);
            }
            return true;
        }

        public bool RemoveChunk(int cx, int cz) => _chunkMasks.Remove((cx, cz));

        public ulong[]? GetRawChunkMaskReadOnly(int cx, int cz)
            => _chunkMasks.TryGetValue((cx, cz), out ulong[]? bits) ? bits : null;

        public void SetRawChunkMask(int cx, int cz, ulong[]? bits)
        {
            if (bits == null || bits.Length != UlongsPerChunk || IsAllZero(bits))
            {
                _chunkMasks.Remove((cx, cz));
                return;
            }

            var copy = new ulong[UlongsPerChunk];
            Array.Copy(bits, copy, UlongsPerChunk);
            _chunkMasks[(cx, cz)] = copy;
        }

        public void Clear() => _chunkMasks.Clear();

        public int CountMarkedVoxelsInChunk(int cx, int cz)
        {
            if (!_chunkMasks.TryGetValue((cx, cz), out ulong[]? bits)) return 0;
            int total = 0;
            for (int i = 0; i < bits.Length; i++)
            {
                if (bits[i] != 0UL) total += PopCount64(bits[i]);
            }
            return total;
        }

        public void WriteTo(BinaryWriter bw)
        {
            if (bw == null) throw new ArgumentNullException(nameof(bw));
            bw.Write(SerializationMagic);
            bw.Write(SerializationVersion);

            int nonEmptyCount = 0;
            foreach (KeyValuePair<(int cx, int cz), ulong[]> kv in _chunkMasks)
            {
                if (!IsAllZero(kv.Value)) nonEmptyCount++;
            }
            bw.Write(nonEmptyCount);

            foreach (KeyValuePair<(int cx, int cz), ulong[]> kv in _chunkMasks)
            {
                ulong[] bits = kv.Value;
                int nonZeroWords = 0;
                for (int i = 0; i < bits.Length; i++)
                {
                    if (bits[i] != 0UL) nonZeroWords++;
                }
                if (nonZeroWords == 0) continue;

                bw.Write(kv.Key.cx);
                bw.Write(kv.Key.cz);
                bw.Write(nonZeroWords);
                for (int i = 0; i < bits.Length; i++)
                {
                    if (bits[i] == 0UL) continue;
                    bw.Write((ushort)i);
                    bw.Write(bits[i]);
                }
            }
        }

        public bool TryReadFrom(BinaryReader? br, out string error)
        {
            error = string.Empty;
            if (br == null)
            {
                error = "BinaryReader null.";
                return false;
            }

            try
            {
                if (!HasRemaining(br, 12L))
                {
                    error = "CreativeCreatedVoxelMask basligi eksik.";
                    return false;
                }

                uint magic = br.ReadUInt32();
                if (magic != SerializationMagic)
                {
                    error = "CreativeCreatedVoxelMask imzasi gecersiz.";
                    return false;
                }

                int ver = br.ReadInt32();
                if (ver != SerializationVersion)
                {
                    error = $"Desteklenmeyen CreativeCreatedVoxelMask surumu: {ver}.";
                    return false;
                }

                int chunkCount = br.ReadInt32();
                if (chunkCount < 0 || chunkCount > 65536)
                {
                    error = $"Gecersiz chunk sayisi: {chunkCount}.";
                    return false;
                }

                var parsed = new Dictionary<(int cx, int cz), ulong[]>(chunkCount);
                for (int c = 0; c < chunkCount; c++)
                {
                    if (!HasRemaining(br, 12L))
                    {
                        error = "Chunk basligi kesik.";
                        return false;
                    }
                    int cx = br.ReadInt32();
                    int cz = br.ReadInt32();
                    int wordCount = br.ReadInt32();
                    if (wordCount < 0 || wordCount > UlongsPerChunk || !HasRemaining(br, (long)wordCount * 10L))
                    {
                        error = "Chunk bit kelime dizisi gecersiz veya kesik.";
                        return false;
                    }

                    ulong[]? bits = wordCount > 0 ? new ulong[UlongsPerChunk] : null;
                    for (int w = 0; w < wordCount; w++)
                    {
                        ushort idx = br.ReadUInt16();
                        ulong val = br.ReadUInt64();
                        if (idx >= UlongsPerChunk)
                        {
                            error = $"Bit kelime indeksi sinir disi: {idx}.";
                            return false;
                        }
                        bits![idx] = val;
                    }

                    if (bits != null && !IsAllZero(bits))
                    {
                        parsed[(cx, cz)] = bits;
                    }
                }

                _chunkMasks.Clear();
                foreach (KeyValuePair<(int cx, int cz), ulong[]> kv in parsed)
                {
                    _chunkMasks[kv.Key] = kv.Value;
                }
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        private static bool IsAllZero(ulong[] bits)
        {
            for (int i = 0; i < bits.Length; i++)
            {
                if (bits[i] != 0UL) return false;
            }
            return true;
        }

        private static bool HasRemaining(BinaryReader br, long requiredBytes)
        {
            Stream s = br.BaseStream;
            if (!s.CanSeek) return true;
            return (s.Length - s.Position) >= requiredBytes;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static int PopCount64(ulong v)
        {
            v -= (v >> 1) & 0x5555555555555555UL;
            v = (v & 0x3333333333333333UL) + ((v >> 2) & 0x3333333333333333UL);
            v = (v + (v >> 4)) & 0x0F0F0F0F0F0F0F0FUL;
            return (int)((v * 0x0101010101010101UL) >> 56);
        }
    }
}
