#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using Stratocraft.UI.Config;

namespace Stratocraft.UI.ViewModels
{
    public enum ServerBrowserTab : byte
    {
        Official = 0,
        Community = 1,
        Modded = 2,
        Favorites = 3,
        History = 4,
        Lan = 5
    }

    public enum ServerSortColumn : byte
    {
        PingAsc = 0,
        PlayersDesc = 1,
        NameAsc = 2,
        WorldDayDesc = 3
    }

    public sealed class ServerBrowserEntry
    {
        public string ServerId = string.Empty;
        public string Name = string.Empty;
        public string Address = "127.0.0.1";
        public int Port = 7777;
        public string Region = "TR-ME";
        public ServerBrowserTab Category = ServerBrowserTab.Community;
        public PvpRuleMode PvpMode = PvpRuleMode.YalnizcaKlanSavasi;
        public WorldPresetKind PresetKind = WorldPresetKind.Gercekci;
        public DeathLootRuleMode DeathLootMode = DeathLootRuleMode.Mod1EnvanterDuser;
        public int CurrentPlayers;
        public int MaxPlayers = 100;
        public int QueueCount;
        public int PingMs = 35;
        public int WorldDay = 1;
        public string SeasonName = "İlkbahar";
        public string LastWipeLabel = "3 gün önce";
        public string TagsCsv = string.Empty;
        public bool HasPassword;
        public bool IsModded;
        public bool VersionCompatible = true;
        public string RequiredModManifestSha256 = string.Empty;
        public string RulesSummaryText = string.Empty;

        // Cached state bits for 0-GC hot-path filtering
        internal bool IsFavoriteCached;
        internal bool IsInHistoryCached;
    }

    /// <summary>
    /// 5.000+ genel sunucu satirinda &lt;2.0 ms ve 0 B/kare steady-state GC ile filtreleme/siralama yapan ViewModel.
    /// Favoriler, Gecmis, Zero-Trust Mod hash kontrolu ve IP:Port dogrulamasi icerir.
    /// </summary>
    public sealed class ServerBrowserViewModel
    {
        private ServerBrowserEntry[] _allEntries;
        private int _totalCount;
        private int[] _filteredIndices;
        private int _filteredCount;

        private readonly HashSet<string> _favoriteServerIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly List<string> _historyServerIds = new List<string>(32);

        // Active filter & sort criteria
        public ServerBrowserTab ActiveTab { get; set; } = ServerBrowserTab.Official;
        public string SearchText { get; set; } = string.Empty;
        public string RegionFilter { get; set; } = string.Empty; // Empty = All
        public int PvpFilterMode { get; set; } = -1;             // -1 = All, else (int)PvpRuleMode
        public string TagFilter { get; set; } = string.Empty;    // Empty = All
        public int MaxPingMs { get; set; } = 0;                  // 0 = No limit
        public bool HideEmpty { get; set; }
        public bool HideFull { get; set; }
        public bool PasswordlessOnly { get; set; }
        public bool VersionCompatibleOnly { get; set; } = true;
        public ServerSortColumn SortColumn { get; set; } = ServerSortColumn.PingAsc;

        public int SelectedFilteredIndex { get; set; } = -1;

        public int TotalServerCount => _totalCount;
        public int FilteredCount => _filteredCount;

        public ServerBrowserViewModel(int initialCapacity = 512)
        {
            int cap = Math.Max(16, initialCapacity);
            _allEntries = new ServerBrowserEntry[cap];
            _filteredIndices = new int[cap];
        }

        public ServerBrowserEntry GetFilteredEntry(int visibleIndex)
        {
            return _allEntries[_filteredIndices[visibleIndex]];
        }

        public ServerBrowserEntry? SelectedEntry =>
            SelectedFilteredIndex >= 0 && SelectedFilteredIndex < _filteredCount
                ? _allEntries[_filteredIndices[SelectedFilteredIndex]]
                : null;

        public void SetServers(IReadOnlyList<ServerBrowserEntry> servers)
        {
            int count = servers != null ? servers.Count : 0;
            EnsureCapacity(count);
            _totalCount = count;
            for (int i = 0; i < count; i++)
            {
                ServerBrowserEntry e = servers![i];
                e.IsFavoriteCached = _favoriteServerIds.Contains(e.ServerId);
                e.IsInHistoryCached = ContainsIgnoreCase(_historyServerIds, e.ServerId);
                _allEntries[i] = e;
            }

            ApplyFilterAndSortZeroAlloc();
        }

        public void ToggleFavorite(string serverId)
        {
            if (string.IsNullOrWhiteSpace(serverId))
            {
                return;
            }

            bool added;
            if (_favoriteServerIds.Contains(serverId))
            {
                _favoriteServerIds.Remove(serverId);
                added = false;
            }
            else
            {
                _favoriteServerIds.Add(serverId);
                added = true;
            }

            for (int i = 0; i < _totalCount; i++)
            {
                if (string.Equals(_allEntries[i].ServerId, serverId, StringComparison.OrdinalIgnoreCase))
                {
                    _allEntries[i].IsFavoriteCached = added;
                }
            }
        }

        public bool IsFavorite(string serverId)
        {
            return !string.IsNullOrWhiteSpace(serverId) && _favoriteServerIds.Contains(serverId);
        }

        public void RecordHistory(string serverId)
        {
            if (string.IsNullOrWhiteSpace(serverId))
            {
                return;
            }

            for (int i = _historyServerIds.Count - 1; i >= 0; i--)
            {
                if (string.Equals(_historyServerIds[i], serverId, StringComparison.OrdinalIgnoreCase))
                {
                    _historyServerIds.RemoveAt(i);
                }
            }

            _historyServerIds.Insert(0, serverId);
            if (_historyServerIds.Count > 25)
            {
                _historyServerIds.RemoveAt(_historyServerIds.Count - 1);
            }

            for (int i = 0; i < _totalCount; i++)
            {
                if (string.Equals(_allEntries[i].ServerId, serverId, StringComparison.OrdinalIgnoreCase))
                {
                    _allEntries[i].IsInHistoryCached = true;
                }
            }
        }

        /// <summary>
        /// Steady-state 0 B GC filtreleme ve yerinde (in-place) siralama (UI-NET-AK-13, AK-28).
        /// </summary>
        public int ApplyFilterAndSortZeroAlloc()
        {
            int matched = 0;
            bool hasSearch = !string.IsNullOrEmpty(SearchText);
            bool hasRegion = !string.IsNullOrEmpty(RegionFilter);
            bool hasTag = !string.IsNullOrEmpty(TagFilter);

            for (int i = 0; i < _totalCount; i++)
            {
                ServerBrowserEntry e = _allEntries[i];

                // Tab filter
                switch (ActiveTab)
                {
                    case ServerBrowserTab.Official:
                        if (e.Category != ServerBrowserTab.Official) continue;
                        break;
                    case ServerBrowserTab.Community:
                        if (e.Category != ServerBrowserTab.Community) continue;
                        break;
                    case ServerBrowserTab.Modded:
                        if (!e.IsModded && e.Category != ServerBrowserTab.Modded) continue;
                        break;
                    case ServerBrowserTab.Favorites:
                        if (!e.IsFavoriteCached) continue;
                        break;
                    case ServerBrowserTab.History:
                        if (!e.IsInHistoryCached) continue;
                        break;
                    case ServerBrowserTab.Lan:
                        if (e.Category != ServerBrowserTab.Lan) continue;
                        break;
                }

                if (VersionCompatibleOnly && !e.VersionCompatible) continue;
                if (HideEmpty && e.CurrentPlayers <= 0) continue;
                if (HideFull && e.CurrentPlayers >= e.MaxPlayers) continue;
                if (PasswordlessOnly && e.HasPassword) continue;
                if (MaxPingMs > 0 && e.PingMs > MaxPingMs) continue;
                if (PvpFilterMode >= 0 && (int)e.PvpMode != PvpFilterMode) continue;
                if (hasRegion && !string.Equals(e.Region, RegionFilter, StringComparison.OrdinalIgnoreCase)) continue;
                if (hasTag && e.TagsCsv.IndexOf(TagFilter, StringComparison.OrdinalIgnoreCase) < 0) continue;

                if (hasSearch)
                {
                    bool nameHit = e.Name.IndexOf(SearchText, StringComparison.OrdinalIgnoreCase) >= 0;
                    bool tagHit = !nameHit && e.TagsCsv.IndexOf(SearchText, StringComparison.OrdinalIgnoreCase) >= 0;
                    bool ruleHit = !nameHit && !tagHit && e.RulesSummaryText.IndexOf(SearchText, StringComparison.OrdinalIgnoreCase) >= 0;
                    if (!nameHit && !tagHit && !ruleHit) continue;
                }

                _filteredIndices[matched++] = i;
            }

            _filteredCount = matched;

            if (_filteredCount > 1)
            {
                HeapSortFilteredZeroAlloc();
            }

            if (SelectedFilteredIndex >= _filteredCount)
            {
                SelectedFilteredIndex = _filteredCount > 0 ? 0 : -1;
            }

            return _filteredCount;
        }

        public bool CheckModCompatibility(ServerBrowserEntry entry, string localModManifestSha256, out string reason)
        {
            if (entry == null)
            {
                reason = "Sunucu seçilmedi.";
                return false;
            }

            if (!entry.IsModded || string.IsNullOrWhiteSpace(entry.RequiredModManifestSha256))
            {
                reason = "Vanilla / Mod uyumlu.";
                return true;
            }

            if (string.Equals(entry.RequiredModManifestSha256, localModManifestSha256, StringComparison.OrdinalIgnoreCase))
            {
                reason = "Zero-Trust SHA-256 mod manifesti doğrulandı.";
                return true;
            }

            reason = "NET-ERR-05: Mod SHA-256 manifesti sunucu ile uyuşmuyor.";
            return false;
        }

        public static bool TryValidateDirectAddress(
            string? input,
            int defaultPort,
            out string normalizedHost,
            out int port,
            out string error)
        {
            normalizedHost = string.Empty;
            port = Math.Clamp(defaultPort, 1, 65535);
            error = string.Empty;

            if (string.IsNullOrWhiteSpace(input))
            {
                error = "IP adresi veya alan adı boş olamaz.";
                return false;
            }

            string trimmed = input!.Trim();
            string hostPart = trimmed;

            // Bracketed IPv6: [::1]:7777
            if (trimmed.StartsWith("[", StringComparison.Ordinal))
            {
                int closeIdx = trimmed.IndexOf(']');
                if (closeIdx <= 1)
                {
                    error = "Geçersiz IPv6 adresi.";
                    return false;
                }

                hostPart = trimmed.Substring(1, closeIdx - 1);
                if (closeIdx + 1 < trimmed.Length)
                {
                    if (trimmed[closeIdx + 1] != ':')
                    {
                        error = "Geçersiz port ayırıcısı.";
                        return false;
                    }

                    string portStr = trimmed.Substring(closeIdx + 2);
                    if (!int.TryParse(portStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out int p) || p < 1 || p > 65535)
                    {
                        error = "Port 1–65535 aralığında olmalıdır.";
                        return false;
                    }

                    port = p;
                }
            }
            else
            {
                int firstColon = trimmed.IndexOf(':');
                int lastColon = trimmed.LastIndexOf(':');
                if (firstColon > 0 && firstColon == lastColon)
                {
                    hostPart = trimmed.Substring(0, firstColon);
                    string portStr = trimmed.Substring(firstColon + 1);
                    if (!int.TryParse(portStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out int p) || p < 1 || p > 65535)
                    {
                        error = "Port 1–65535 aralığında olmalıdır.";
                        return false;
                    }

                    port = p;
                }
            }

            if (string.IsNullOrWhiteSpace(hostPart) || hostPart.Length > 253)
            {
                error = "Geçersiz sunucu adresi.";
                return false;
            }

            if (IPAddress.TryParse(hostPart, out _))
            {
                normalizedHost = hostPart;
                return true;
            }

            // Hostname validation (letters, digits, hyphen, dot; no spaces)
            for (int i = 0; i < hostPart.Length; i++)
            {
                char c = hostPart[i];
                bool ok = (c >= 'a' && c <= 'z') ||
                          (c >= 'A' && c <= 'Z') ||
                          (c >= '0' && c <= '9') ||
                          c == '-' ||
                          c == '.';
                if (!ok)
                {
                    error = "Adres geçersiz karakter içeriyor.";
                    return false;
                }
            }

            if (hostPart[0] == '.' || hostPart[hostPart.Length - 1] == '.')
            {
                error = "Geçersiz alan adı biçimi.";
                return false;
            }

            normalizedHost = hostPart;
            return true;
        }

        public void SaveFavoritesAndHistory(string filePath)
        {
            var favList = new List<string>(_favoriteServerIds);
            var root = new Dictionary<string, object?>
            {
                ["favorites"] = favList,
                ["history"] = _historyServerIds
            };

            string? dir = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            File.WriteAllText(filePath, StratocraftMiniJson.Serialize(root, indented: true), new UTF8Encoding(false));
        }

        public bool LoadFavoritesAndHistory(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            {
                return false;
            }

            try
            {
                string raw = File.ReadAllText(filePath, Encoding.UTF8);
                if (!StratocraftMiniJson.TryParseObject(raw, out Dictionary<string, object?> root))
                {
                    return false;
                }

                _favoriteServerIds.Clear();
                List<object?>? favs = StratocraftMiniJson.GetArray(root, "favorites");
                if (favs != null)
                {
                    for (int i = 0; i < favs.Count; i++)
                    {
                        if (favs[i] is string s && !string.IsNullOrWhiteSpace(s))
                        {
                            _favoriteServerIds.Add(s);
                        }
                    }
                }

                _historyServerIds.Clear();
                List<object?>? hist = StratocraftMiniJson.GetArray(root, "history");
                if (hist != null)
                {
                    for (int i = 0; i < hist.Count; i++)
                    {
                        if (hist[i] is string s && !string.IsNullOrWhiteSpace(s))
                        {
                            _historyServerIds.Add(s);
                        }
                    }
                }

                for (int i = 0; i < _totalCount; i++)
                {
                    _allEntries[i].IsFavoriteCached = _favoriteServerIds.Contains(_allEntries[i].ServerId);
                    _allEntries[i].IsInHistoryCached = ContainsIgnoreCase(_historyServerIds, _allEntries[i].ServerId);
                }

                return true;
            }
            catch
            {
                return false;
            }
        }

        private void EnsureCapacity(int required)
        {
            if (required <= _allEntries.Length)
            {
                return;
            }

            int next = Math.Max(required, _allEntries.Length * 2);
            _allEntries = new ServerBrowserEntry[next];
            _filteredIndices = new int[next];
        }

        /// <summary>
        /// In-place HeapSort (O(N log N) worst-case, 0 recursion stack, 0 B managed allocation).
        /// </summary>
        private void HeapSortFilteredZeroAlloc()
        {
            int n = _filteredCount;
            for (int i = (n / 2) - 1; i >= 0; i--)
            {
                SiftDown(i, n);
            }

            for (int end = n - 1; end > 0; end--)
            {
                int tmp = _filteredIndices[0];
                _filteredIndices[0] = _filteredIndices[end];
                _filteredIndices[end] = tmp;
                SiftDown(0, end);
            }
        }

        private void SiftDown(int root, int count)
        {
            while (true)
            {
                int left = (root * 2) + 1;
                if (left >= count)
                {
                    break;
                }

                int largest = root;
                if (CompareEntries(_allEntries[_filteredIndices[left]], _allEntries[_filteredIndices[largest]]) > 0)
                {
                    largest = left;
                }

                int right = left + 1;
                if (right < count && CompareEntries(_allEntries[_filteredIndices[right]], _allEntries[_filteredIndices[largest]]) > 0)
                {
                    largest = right;
                }

                if (largest == root)
                {
                    break;
                }

                int tmp = _filteredIndices[root];
                _filteredIndices[root] = _filteredIndices[largest];
                _filteredIndices[largest] = tmp;
                root = largest;
            }
        }

        private int CompareEntries(ServerBrowserEntry a, ServerBrowserEntry b)
        {
            int cmp = SortColumn switch
            {
                ServerSortColumn.PlayersDesc => b.CurrentPlayers.CompareTo(a.CurrentPlayers),
                ServerSortColumn.NameAsc => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase),
                ServerSortColumn.WorldDayDesc => b.WorldDay.CompareTo(a.WorldDay),
                _ => a.PingMs.CompareTo(b.PingMs)
            };

            if (cmp != 0)
            {
                return cmp;
            }

            return string.Compare(a.ServerId, b.ServerId, StringComparison.Ordinal);
        }

        private static bool ContainsIgnoreCase(List<string> list, string value)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (string.Equals(list[i], value, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
