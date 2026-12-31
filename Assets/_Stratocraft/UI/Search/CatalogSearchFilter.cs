#nullable enable
using System;

namespace Stratocraft.UI.Search
{
    /// <summary>
    /// Tekil aranabilir katalog girisi (acilista bir kez normalize edilmis haystack ile 0-GC arama).
    /// </summary>
    public readonly struct CatalogSearchEntry
    {
        public readonly int IndexId;
        public readonly string NormalizedHaystack;
        public readonly byte CategoryCode;

        public CatalogSearchEntry(int indexId, string normalizedHaystack, byte categoryCode = 0)
        {
            IndexId = indexId;
            NormalizedHaystack = normalizedHaystack ?? string.Empty;
            CategoryCode = categoryCode;
        }
    }

    /// <summary>
    /// 0-GC evrensel [B] ve [Tab]/[F4+Tab] katalog arama motoru.
    /// OnGUI icinde her karede cagrilsa bile _lastRawQuery + _lastCategoryFilter onbellegi
    /// ve sabit char[128] tamponu sayesinde kararli durumda 0 B/kare heap tahsisi uretir.
    /// </summary>
    public sealed class CatalogSearchFilter
    {
        public const int MaxQueryChars = 128;

        private int[] _matchedIndices;
        private readonly char[] _normalizedQueryBuf = new char[MaxQueryChars];
        private int _normalizedQueryLen;
        private string? _lastRawQuery;
        private int _lastCategoryFilter = int.MinValue;
        private int _lastEntryCount = -1;

        public int MatchedCount { get; private set; }
        public string Query => _lastRawQuery ?? string.Empty;

        public CatalogSearchFilter(int maxCapacity = 512)
        {
            int cap = maxCapacity < 16 ? 16 : maxCapacity;
            _matchedIndices = new int[cap];
        }

        public ReadOnlySpan<int> MatchedSpan => _matchedIndices.AsSpan(0, MatchedCount);

        public int GetMatchedIndex(int matchPosition) => _matchedIndices[matchPosition];

        public void InvalidateCache()
        {
            _lastRawQuery = null;
            _lastCategoryFilter = int.MinValue;
            _lastEntryCount = -1;
        }

        /// <summary>
        /// Sifir heap tahsisli Turkce-ASCII normalize edici (g, u, s, i, o, c ve kucuk harf).
        /// Bas/son bosluklari kirpar; birlesen vurgu isaretlerini (\u0300..\u036F) atlar.
        /// </summary>
        public static int NormalizeTurkishAsciiToBuffer(ReadOnlySpan<char> source, Span<char> destination)
        {
            int start = 0;
            int end = source.Length - 1;
            while (start <= end && char.IsWhiteSpace(source[start]))
            {
                start++;
            }
            while (end >= start && char.IsWhiteSpace(source[end]))
            {
                end--;
            }

            int written = 0;
            for (int i = start; i <= end && written < destination.Length; i++)
            {
                char ch = source[i];
                if (ch >= '\u0300' && ch <= '\u036F')
                {
                    continue;
                }

                destination[written++] = NormalizeChar(ch);
            }
            return written;
        }

        /// <summary>
        /// Katalog baslatmada bir kez haystack uretmek icin yardimci (sicak yolda cagrilmaz).
        /// </summary>
        public static string NormalizeTurkishAsciiString(string? source)
        {
            if (string.IsNullOrEmpty(source))
            {
                return string.Empty;
            }

            char[] buf = source.Length <= 1024 ? new char[source.Length] : new char[source.Length];
            int len = NormalizeTurkishAsciiToBuffer(source.AsSpan(), buf.AsSpan());
            return len == 0 ? string.Empty : new string(buf, 0, len);
        }

        private static char NormalizeChar(char ch) => ch switch
        {
            'Ç' or 'ç' => 'c',
            'Ğ' or 'ğ' => 'g',
            'İ' or 'I' or 'ı' => 'i',
            'Ö' or 'ö' => 'o',
            'Ş' or 'ş' => 's',
            'Ü' or 'ü' => 'u',
            >= 'A' and <= 'Z' => (char)(ch + 32),
            _ => ch
        };

        /// <summary>
        /// Verilen girisleri sorgu + kategoriye gore filtreler; ayni sorguda O(1) ve 0 B GC doner.
        /// Boslukla ayrilan tum terimlerin haystack icinde gecmesini (veya tek terimli alt-dizeyi) dogrular.
        /// </summary>
        public int Filter(ReadOnlySpan<CatalogSearchEntry> entries, string? rawQuery, int categoryFilter = -1)
        {
            string effective = rawQuery ?? string.Empty;
            if (string.Equals(_lastRawQuery, effective, StringComparison.Ordinal)
                && _lastCategoryFilter == categoryFilter
                && _lastEntryCount == entries.Length)
            {
                return MatchedCount;
            }

            if (_matchedIndices.Length < entries.Length)
            {
                _matchedIndices = new int[entries.Length];
            }

            _lastRawQuery = effective;
            _lastCategoryFilter = categoryFilter;
            _lastEntryCount = entries.Length;
            _normalizedQueryLen = NormalizeTurkishAsciiToBuffer(effective.AsSpan(), _normalizedQueryBuf);
            ReadOnlySpan<char> needle = _normalizedQueryBuf.AsSpan(0, _normalizedQueryLen);

            MatchedCount = 0;
            for (int i = 0; i < entries.Length && MatchedCount < _matchedIndices.Length; i++)
            {
                ref readonly CatalogSearchEntry entry = ref entries[i];
                if (categoryFilter >= 0 && entry.CategoryCode != categoryFilter)
                {
                    continue;
                }

                if (needle.Length == 0 || MatchesAllTokens(entry.NormalizedHaystack.AsSpan(), needle))
                {
                    _matchedIndices[MatchedCount++] = entry.IndexId;
                }
            }

            return MatchedCount;
        }

        private static bool MatchesAllTokens(ReadOnlySpan<char> haystack, ReadOnlySpan<char> normalizedNeedle)
        {
            int idx = 0;
            int len = normalizedNeedle.Length;
            while (idx < len)
            {
                while (idx < len && normalizedNeedle[idx] == ' ')
                {
                    idx++;
                }
                if (idx >= len) break;

                int tokenStart = idx;
                while (idx < len && normalizedNeedle[idx] != ' ')
                {
                    idx++;
                }

                ReadOnlySpan<char> token = normalizedNeedle.Slice(tokenStart, idx - tokenStart);
                if (haystack.IndexOf(token, StringComparison.Ordinal) < 0)
                {
                    return false;
                }
            }
            return true;
        }
    }
}
