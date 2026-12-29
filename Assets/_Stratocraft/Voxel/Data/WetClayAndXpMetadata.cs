#nullable enable
using System;
using System.IO;
using System.Runtime.CompilerServices;

namespace Stratocraft.Voxel.Data
{
    /// <summary>
    /// 5N1K Alan 6 — Yas tugla erimesinde (DropMeltMoisture01 = 0.10f) "2 yas tugla = 1 ClayLump" kuralini
    /// 0 dupe / 0 kayip garantisiyle yuruten 1-byte biriktirici (0 veya 1).
    /// </summary>
    public struct WetClayResidueAccumulator
    {
        public byte Residue; // 0 veya 1

        public WetClayResidueAccumulator(byte residue)
        {
            Residue = (byte)(residue & 1);
        }

        /// <summary>
        /// Verilen yas tugla sayisini biriktiriciye ekler ve uretilecek tam ClayLump adedini doner.
        /// Kalan tekil yarim (0 veya 1) biriktiricide saklanir.
        /// </summary>
        public int AddMeltedWetBricks(int meltedWetBrickCount)
        {
            if (meltedWetBrickCount <= 0) return 0;
            int total = (Residue & 1) + meltedWetBrickCount;
            Residue = (byte)(total & 1);
            return total >> 1;
        }

        public void Reset() => Residue = 0;

        public readonly void WriteTo(BinaryWriter bw) => bw.Write((byte)(Residue & 1));

        public static WetClayResidueAccumulator ReadFrom(BinaryReader br)
            => new WetClayResidueAccumulator(br.ReadByte());
    }

    /// <summary>
    /// 5N1K Alan 1 — Tugla/duvar yerlestirme XP anti-farm halka tamponu (oyuncu basina sabit 64 giris, 0-GC).
    /// Not: Stage1TimberSiteRigController icindeki 16 girislik tas ocagi RecentXpCellEntry halkasindan
    /// ayri bir yalin cekirdek veri yapisidir (1m hucre + matId + SplitMix32 karistirilmis 64-bit anahtar).
    /// </summary>
    public sealed class MasonryRecentXpCellRing
    {
        public const int Capacity = 64;
        public const float DefaultCooldownSec = 120.0f;

        private struct Entry
        {
            public ulong MixedKey;
            public float LastAwardedGameSec;
            public byte IsValid;
        }

        private readonly Entry[] _entries = new Entry[Capacity];
        private int _writeIndex;

        public int WriteIndex => _writeIndex;

        public void Clear()
        {
            Array.Clear(_entries, 0, _entries.Length);
            _writeIndex = 0;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static ulong ComputeMixedCellKey(int cellX, int cellY, int cellZ, byte materialId)
        {
            ulong h1 = SplitMix64(((ulong)(uint)cellX) | ((ulong)(uint)cellZ << 32));
            ulong h2 = SplitMix64(((ulong)(uint)cellY) | ((ulong)materialId << 32));
            return SplitMix64(h1 ^ (h2 * 0x9E3779B97F4A7C15UL));
        }

        /// <summary>
        /// Verilen 1m hucre + malzeme icin cooldown dolduysa XP odulune izin verir ve zamani kaydeder.
        /// Creative yerlestirmelerde cagrilmamalidir.
        /// </summary>
        public bool TryAwardCellXp(int cellX, int cellY, int cellZ, byte materialId, float nowGameSec, float cooldownSec = DefaultCooldownSec)
        {
            ulong key = ComputeMixedCellKey(cellX, cellY, cellZ, materialId);
            for (int i = 0; i < Capacity; i++)
            {
                if (_entries[i].IsValid == 0) continue;
                if (_entries[i].MixedKey == key)
                {
                    if ((nowGameSec - _entries[i].LastAwardedGameSec) < cooldownSec)
                    {
                        return false;
                    }
                    _entries[i].LastAwardedGameSec = nowGameSec;
                    return true;
                }
            }

            _entries[_writeIndex] = new Entry
            {
                MixedKey = key,
                LastAwardedGameSec = nowGameSec,
                IsValid = 1
            };
            _writeIndex = (_writeIndex + 1) & (Capacity - 1);
            return true;
        }

        public void WriteTo(BinaryWriter bw)
        {
            if (bw == null) throw new ArgumentNullException(nameof(bw));
            bw.Write(_writeIndex);
            for (int i = 0; i < Capacity; i++)
            {
                bw.Write(_entries[i].IsValid);
                bw.Write(_entries[i].MixedKey);
                bw.Write(_entries[i].LastAwardedGameSec);
            }
        }

        public bool TryReadFrom(BinaryReader? br)
        {
            if (br == null) return false;
            try
            {
                int wIdx = br.ReadInt32();
                if (wIdx < 0 || wIdx >= Capacity) return false;
                for (int i = 0; i < Capacity; i++)
                {
                    byte valid = br.ReadByte();
                    ulong key = br.ReadUInt64();
                    float sec = br.ReadSingle();
                    _entries[i] = new Entry
                    {
                        IsValid = valid != 0 ? (byte)1 : (byte)0,
                        MixedKey = key,
                        LastAwardedGameSec = float.IsFinite(sec) && sec >= 0f ? sec : 0f
                    };
                }
                _writeIndex = wIdx;
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static ulong SplitMix64(ulong z)
        {
            z += 0x9E3779B97F4A7C15UL;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }
    }
}
