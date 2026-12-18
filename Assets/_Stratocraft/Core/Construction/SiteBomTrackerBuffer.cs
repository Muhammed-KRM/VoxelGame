#nullable enable
using System;
using Stratocraft.Core.Logging;

namespace Stratocraft.Core.Construction
{
    using Math = System.Math;

    /// <summary>Santiye BOM kategorileri (bit indeksi = LowStockMask biti).</summary>
    public enum SiteBomCategory : byte
    {
        Bricks = 0,
        Ashlar = 1,
        Logs = 2,
        Planks = 3,
        MortarBuckets = 4,
        ConcreteBuckets = 5,
        CementBags = 6,
        Formwork = 7,
        Rebar = 8,
        SteelHColumns = 9,
        SteelXBraces = 10
    }

    /// <summary>Kategori basina tamsayi sayac (Required veya Available) - 11 alan, 0-GC deger tipi.</summary>
    public struct SiteBomCounts
    {
        public int Bricks;
        public int Ashlar;
        public int Logs;
        public int Planks;
        public int MortarBuckets;
        public int ConcreteBuckets;
        public int CementBags;
        public int Formwork;
        public int Rebar;
        public int SteelHColumns;
        public int SteelXBraces;

        public int Get(SiteBomCategory category) => category switch
        {
            SiteBomCategory.Bricks => Bricks,
            SiteBomCategory.Ashlar => Ashlar,
            SiteBomCategory.Logs => Logs,
            SiteBomCategory.Planks => Planks,
            SiteBomCategory.MortarBuckets => MortarBuckets,
            SiteBomCategory.ConcreteBuckets => ConcreteBuckets,
            SiteBomCategory.CementBags => CementBags,
            SiteBomCategory.Formwork => Formwork,
            SiteBomCategory.Rebar => Rebar,
            SiteBomCategory.SteelHColumns => SteelHColumns,
            SiteBomCategory.SteelXBraces => SteelXBraces,
            _ => 0
        };

        public void Set(SiteBomCategory category, int value)
        {
            switch (category)
            {
                case SiteBomCategory.Bricks: Bricks = value; break;
                case SiteBomCategory.Ashlar: Ashlar = value; break;
                case SiteBomCategory.Logs: Logs = value; break;
                case SiteBomCategory.Planks: Planks = value; break;
                case SiteBomCategory.MortarBuckets: MortarBuckets = value; break;
                case SiteBomCategory.ConcreteBuckets: ConcreteBuckets = value; break;
                case SiteBomCategory.CementBags: CementBags = value; break;
                case SiteBomCategory.Formwork: Formwork = value; break;
                case SiteBomCategory.Rebar: Rebar = value; break;
                case SiteBomCategory.SteelHColumns: SteelHColumns = value; break;
                case SiteBomCategory.SteelXBraces: SteelXBraces = value; break;
            }
        }
    }

    /// <summary>
    /// R5.1 Olay-Tabanli Santiye Malzeme Listesi (BOM) Tamponu: aktif ModularPlanGraph icin kategori bazinda
    /// Gereken (Required) ve Mevcut (Available, 12 m yaricap icinde) sayaclari sabit dizilerde tutar.
    /// Kalan oran &lt; %20 olan kategoriler LowStockMask bitmask'ine yazilir; Turkce kompakt HUD satiri
    /// yalnizca veri degistiginde yeniden uretilir (kararli durumda 0 B GC). [R5-BOM] logu yalnizca plan/stok
    /// guncellemesinde (degisim varsa) yazilir.
    /// </summary>
    public sealed class SiteBomTrackerBuffer
    {
        public const string LogTag = "[R5-BOM]";
        public const int CategoryCount = 11;
        public const float MaxBomRadiusM = 12.0f;
        public const float LowStockThreshold01 = 0.20f;

        private static readonly string[] s_ShortNamesTr =
        {
            "Tuğla", "Kesme Taş", "Kütük", "Tahta", "Harç", "Beton", "Çimento", "Kalıp", "Demir", "H-Kolon", "X-Çapraz"
        };

        private readonly int[] _required = new int[CategoryCount];
        private readonly int[] _available = new int[CategoryCount];
        private readonly int[] _scratchAvailable = new int[CategoryCount];
        private uint _lowStockMask;
        private string _cachedHudLine = string.Empty;
        private bool _hudDirty = true;
        private bool _hasPlan;

        /// <summary>Kalan oran &lt; %20 olan (Required &gt; 0) kategoriler icin set edilen bitler (bit = SiteBomCategory).</summary>
        public uint LowStockMask => _lowStockMask;

        public bool HasActivePlan => _hasPlan;

        public int GetRequired(SiteBomCategory category) => (uint)category < CategoryCount ? _required[(int)category] : 0;

        public int GetAvailable(SiteBomCategory category) => (uint)category < CategoryCount ? _available[(int)category] : 0;

        public bool IsLowStock(SiteBomCategory category) => (uint)category < CategoryCount && (_lowStockMask & (1u << (int)category)) != 0;

        /// <summary>Mevcut / Gereken orani (0..1). Gereken 0 ise 1.0 (sorun yok).</summary>
        public float GetRemaining01(SiteBomCategory category)
        {
            if ((uint)category >= CategoryCount) return 1.0f;
            int req = _required[(int)category];
            if (req <= 0) return 1.0f;
            return Math.Clamp((float)_available[(int)category] / req, 0.0f, 1.0f);
        }

        /// <summary>12 m yaricap kontrolu: stok kaynagi BOM'a sayilir mi?</summary>
        public static bool IsWithinBomRadius(float distanceM) =>
            float.IsFinite(distanceM) && distanceM >= 0.0f && distanceM <= MaxBomRadiusM;

        public void Clear()
        {
            bool had = _hasPlan;
            Array.Clear(_required, 0, CategoryCount);
            Array.Clear(_available, 0, CategoryCount);
            Array.Clear(_scratchAvailable, 0, CategoryCount);
            _lowStockMask = 0;
            _hasPlan = false;
            _hudDirty = true;
            _cachedHudLine = string.Empty;
            if (had)
            {
                RevisionDiagnosticLogger.LogEvent(LogTag, nameof(Clear), "PlanCleared");
            }
        }

        /// <summary>Stok tarama oturumu baslatir (Available gecici tamponu sifirlanir).</summary>
        public void BeginStockScan() => Array.Clear(_scratchAvailable, 0, CategoryCount);

        /// <summary>Bir yigin/sandik/sepet kaynagini ekler; yalnizca MaxBomRadiusM (12 m) icindeyse sayilir.</summary>
        public bool AddStockSource(SiteBomCategory category, int count, float distanceFromSiteM)
        {
            if ((uint)category >= CategoryCount || count <= 0 || !IsWithinBomRadius(distanceFromSiteM)) return false;
            long sum = (long)_scratchAvailable[(int)category] + count;
            _scratchAvailable[(int)category] = sum > int.MaxValue ? int.MaxValue : (int)sum;
            return true;
        }

        /// <summary>Stok taramasini isler: Required ile birlikte BOM'u yeniden hesaplar.</summary>
        public bool CommitStockScan()
        {
            return RecomputeBomInternal(_required, _scratchAvailable, hasPlan: _hasPlan, nameof(CommitStockScan));
        }

        /// <summary>Aktif plan icin Gereken sayilari ayarlar (plan degistiginde bir kez cagrilir) ve BOM'u yeniler.</summary>
        public bool SetRequired(in SiteBomCounts required)
        {
            Span<int> req = stackalloc int[CategoryCount];
            Flatten(in required, req);
            return RecomputeBomInternal(req, _available, hasPlan: true, nameof(SetRequired));
        }

        /// <summary>Tam yeniden hesap: Gereken (plan) ve Mevcut (12 m icindeki stok) sayaclarindan.</summary>
        public bool RecomputeBom(in SiteBomCounts required, in SiteBomCounts available)
        {
            Span<int> req = stackalloc int[CategoryCount];
            Span<int> avail = stackalloc int[CategoryCount];
            Flatten(in required, req);
            Flatten(in available, avail);
            return RecomputeBomInternal(req, avail, hasPlan: true, nameof(RecomputeBom));
        }

        public bool RecomputeBom(ReadOnlySpan<int> required, ReadOnlySpan<int> available)
        {
            Span<int> req = stackalloc int[CategoryCount];
            Span<int> avail = stackalloc int[CategoryCount];
            for (int i = 0; i < CategoryCount; i++)
            {
                req[i] = i < required.Length ? Math.Max(0, required[i]) : 0;
                avail[i] = i < available.Length ? Math.Max(0, available[i]) : 0;
            }

            return RecomputeBomInternal(req, avail, hasPlan: true, nameof(RecomputeBom));
        }

        private static void Flatten(in SiteBomCounts counts, Span<int> dst)
        {
            dst[0] = Math.Max(0, counts.Bricks);
            dst[1] = Math.Max(0, counts.Ashlar);
            dst[2] = Math.Max(0, counts.Logs);
            dst[3] = Math.Max(0, counts.Planks);
            dst[4] = Math.Max(0, counts.MortarBuckets);
            dst[5] = Math.Max(0, counts.ConcreteBuckets);
            dst[6] = Math.Max(0, counts.CementBags);
            dst[7] = Math.Max(0, counts.Formwork);
            dst[8] = Math.Max(0, counts.Rebar);
            dst[9] = Math.Max(0, counts.SteelHColumns);
            dst[10] = Math.Max(0, counts.SteelXBraces);
        }

        private bool RecomputeBomInternal(ReadOnlySpan<int> required, ReadOnlySpan<int> available, bool hasPlan, string fn)
        {
            bool changed = hasPlan != _hasPlan;
            uint mask = 0;
            for (int i = 0; i < CategoryCount; i++)
            {
                int req = required[i];
                int avail = available[i];
                if (req != _required[i] || avail != _available[i]) changed = true;
                if (req > 0 && (float)avail / req < LowStockThreshold01) mask |= 1u << i;
            }

            if (!changed) return false;

            bool maskChanged = mask != _lowStockMask;
            for (int i = 0; i < CategoryCount; i++)
            {
                _required[i] = required[i];
                _available[i] = available[i];
            }

            _hasPlan = hasPlan;
            _lowStockMask = mask;
            _hudDirty = true;

            RevisionDiagnosticLogger.LogEvent(
                LogTag,
                fn,
                $"BomUpdate lowMask=0x{mask:X3} lowChanged={maskChanged} {BuildCompactBomHudLine()}");
            return true;
        }

        /// <summary>Kompakt Turkce HUD satiri (orn. "MALZEME: Tuğla 12/48 ! | Harç 4/6"). Veri degismedikce ayni cache string doner.</summary>
        public string BuildCompactBomHudLine()
        {
            if (!_hudDirty) return _cachedHudLine;

            if (!_hasPlan)
            {
                _cachedHudLine = string.Empty;
                _hudDirty = false;
                return _cachedHudLine;
            }

            var sb = new System.Text.StringBuilder(160);
            sb.Append("MALZEME: ");
            bool any = false;
            for (int i = 0; i < CategoryCount; i++)
            {
                int req = _required[i];
                if (req <= 0) continue;
                if (any) sb.Append(" | ");
                sb.Append(s_ShortNamesTr[i]).Append(' ').Append(_available[i]).Append('/').Append(req);
                if ((_lowStockMask & (1u << i)) != 0) sb.Append(" !");
                any = true;
            }

            if (!any) sb.Append("Gerekli malzeme yok");
            _cachedHudLine = sb.ToString();
            _hudDirty = false;
            return _cachedHudLine;
        }
    }
}
