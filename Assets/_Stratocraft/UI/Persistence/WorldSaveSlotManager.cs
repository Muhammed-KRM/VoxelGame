#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Stratocraft.UI.Config;

namespace Stratocraft.UI.Persistence
{
    public enum WorldSlotSortMode : byte
    {
        LastPlayedDesc = 0,
        NameAsc = 1,
        SizeDesc = 2,
        PresetAsc = 3
    }

    [Serializable]
    public sealed class WorldSaveMetadata
    {
        public const int CurrentSaveSchemaVersion = 4;

        public string WorldId = string.Empty;
        public string DisplayName = "Yeni Ada";
        public string CreatedUtcIso = string.Empty;
        public string LastPlayedUtcIso = string.Empty;
        public long TotalPlaySeconds = 0;
        public int SaveSchemaVersion = CurrentSaveSchemaVersion;
        public WorldPresetKind PresetKind = WorldPresetKind.Gercekci;
        public int WorldSeed = 14532026;
        public long DiskSizeBytes = 0;
        public bool HasThumbnail = false;
        public bool IsCorrupted = false;
        public string CorruptedReason = string.Empty;

        public string ToJson(bool indented = true)
        {
            var dict = new Dictionary<string, object?>
            {
                ["worldId"] = WorldId,
                ["displayName"] = DisplayName,
                ["createdUtcIso"] = CreatedUtcIso,
                ["lastPlayedUtcIso"] = LastPlayedUtcIso,
                ["totalPlaySeconds"] = TotalPlaySeconds,
                ["saveSchemaVersion"] = SaveSchemaVersion,
                ["presetKind"] = PresetKind.ToString(),
                ["worldSeed"] = WorldSeed,
                ["diskSizeBytes"] = DiskSizeBytes,
                ["hasThumbnail"] = HasThumbnail
            };

            return StratocraftMiniJson.Serialize(dict, indented);
        }

        public static bool TryFromJson(string? json, out WorldSaveMetadata metadata, out string error)
        {
            metadata = new WorldSaveMetadata();
            error = string.Empty;
            if (!StratocraftMiniJson.TryParseObject(json, out Dictionary<string, object?> map))
            {
                error = "world_meta.json ayristirilamadi.";
                return false;
            }

            if (!map.ContainsKey("worldId") && !map.ContainsKey("displayName"))
            {
                error = "world_meta.json zorunlu alanlari eksik.";
                return false;
            }

            metadata.WorldId = StratocraftMiniJson.GetString(map, "worldId", string.Empty);
            metadata.DisplayName = StratocraftMiniJson.GetString(map, "displayName", "Yeni Ada");
            metadata.CreatedUtcIso = StratocraftMiniJson.GetString(map, "createdUtcIso", string.Empty);
            metadata.LastPlayedUtcIso = StratocraftMiniJson.GetString(map, "lastPlayedUtcIso", string.Empty);
            metadata.TotalPlaySeconds = Math.Max(0L, StratocraftMiniJson.GetLong(map, "totalPlaySeconds", 0L));
            metadata.SaveSchemaVersion = StratocraftMiniJson.GetInt(map, "saveSchemaVersion", CurrentSaveSchemaVersion);
            metadata.PresetKind = StratocraftMiniJson.GetEnum(map, "presetKind", WorldPresetKind.Gercekci);
            metadata.WorldSeed = StratocraftMiniJson.GetInt(map, "worldSeed", 14532026);
            metadata.DiskSizeBytes = Math.Max(0L, StratocraftMiniJson.GetLong(map, "diskSizeBytes", 0L));
            metadata.HasThumbnail = StratocraftMiniJson.GetBool(map, "hasThumbnail", false);
            return true;
        }
    }

    public sealed class WorldSlotEntry
    {
        public WorldSaveMetadata Metadata { get; }
        public WorldRulesConfig Rules { get; }
        public string WorldDirectoryPath { get; }

        public WorldSlotEntry(WorldSaveMetadata metadata, WorldRulesConfig rules, string worldDirectoryPath)
        {
            Metadata = metadata;
            Rules = rules;
            WorldDirectoryPath = worldDirectoryPath;
        }
    }

    /// <summary>
    /// Goreli saves/&lt;world_id&gt;/ yuvasi yoneticisi (DOK1 Bolum 3.1, DOK4 UI-1).
    /// Atomik .tmp yazma, _backups/ yedekleme, yeniden adlandirma, guvenli silme ve bozuk JSON korumasi icerir.
    /// </summary>
    public sealed class WorldSaveSlotManager
    {
        public const string MetaFileName = "world_meta.json";
        public const string RulesFileName = "world_rules.json";
        public const string BackupsFolderName = "_backups";

        private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

        public string SavesRootDirectory { get; }

        public WorldSaveSlotManager(string savesRootDirectory = "./saves")
        {
            SavesRootDirectory = string.IsNullOrWhiteSpace(savesRootDirectory) ? "./saves" : savesRootDirectory;
        }

        public WorldSlotEntry CreateWorld(string displayName, WorldRulesConfig rules)
        {
            if (rules == null)
            {
                throw new ArgumentNullException(nameof(rules));
            }

            Directory.CreateDirectory(SavesRootDirectory);

            WorldRulesConfig clonedRules = rules.Clone();
            if (!string.IsNullOrWhiteSpace(displayName))
            {
                clonedRules.WorldDisplayName = displayName.Trim();
            }

            clonedRules.ClampAndValidate();

            string worldId = GenerateUniqueWorldId(clonedRules.WorldDisplayName);
            string worldDir = Path.Combine(SavesRootDirectory, worldId);
            Directory.CreateDirectory(worldDir);
            Directory.CreateDirectory(Path.Combine(worldDir, "players"));

            string nowIso = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture);
            var meta = new WorldSaveMetadata
            {
                WorldId = worldId,
                DisplayName = clonedRules.WorldDisplayName,
                CreatedUtcIso = nowIso,
                LastPlayedUtcIso = nowIso,
                TotalPlaySeconds = 0,
                SaveSchemaVersion = WorldSaveMetadata.CurrentSaveSchemaVersion,
                PresetKind = clonedRules.ActivePreset,
                WorldSeed = clonedRules.WorldSeed,
                HasThumbnail = false,
                IsCorrupted = false
            };

            WriteTextAtomic(Path.Combine(worldDir, RulesFileName), clonedRules.ToJson(indented: true));
            WriteTextAtomic(Path.Combine(worldDir, MetaFileName), meta.ToJson(indented: true));
            meta.DiskSizeBytes = ComputeDirectorySizeBytes(worldDir);
            WriteTextAtomic(Path.Combine(worldDir, MetaFileName), meta.ToJson(indented: true));

            return new WorldSlotEntry(meta, clonedRules, worldDir);
        }

        public List<WorldSlotEntry> ListWorlds(
            WorldSlotSortMode sortMode = WorldSlotSortMode.LastPlayedDesc,
            string? searchFilter = null)
        {
            var list = new List<WorldSlotEntry>();
            if (!Directory.Exists(SavesRootDirectory))
            {
                return list;
            }

            string[] subDirs = Directory.GetDirectories(SavesRootDirectory);
            for (int i = 0; i < subDirs.Length; i++)
            {
                string dirPath = subDirs[i];
                string folderName = Path.GetFileName(dirPath);
                if (string.IsNullOrEmpty(folderName) ||
                    folderName.StartsWith("_", StringComparison.Ordinal) ||
                    string.Equals(folderName, BackupsFolderName, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                WorldSlotEntry entry = LoadSlotFromDirectory(dirPath, folderName);
                if (!string.IsNullOrWhiteSpace(searchFilter))
                {
                    string q = searchFilter!.Trim();
                    bool matchesName = entry.Metadata.DisplayName.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0;
                    bool matchesId = entry.Metadata.WorldId.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0;
                    bool matchesSeed = entry.Metadata.WorldSeed.ToString(CultureInfo.InvariantCulture).IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0;
                    if (!matchesName && !matchesId && !matchesSeed)
                    {
                        continue;
                    }
                }

                list.Add(entry);
            }

            list.Sort((a, b) => CompareEntries(a, b, sortMode));
            return list;
        }

        public bool TryLoadWorld(string worldId, out WorldSlotEntry? entry)
        {
            entry = null;
            if (!IsValidWorldId(worldId))
            {
                return false;
            }

            string dirPath = Path.Combine(SavesRootDirectory, worldId);
            if (!Directory.Exists(dirPath))
            {
                return false;
            }

            entry = LoadSlotFromDirectory(dirPath, worldId);
            return !entry.Metadata.IsCorrupted;
        }

        public bool UpdateWorldRules(string worldId, WorldRulesConfig updatedRules, bool preserveLockedGenerationFields = true)
        {
            if (!IsValidWorldId(worldId) || updatedRules == null)
            {
                return false;
            }

            string dirPath = Path.Combine(SavesRootDirectory, worldId);
            if (!Directory.Exists(dirPath))
            {
                return false;
            }

            WorldSlotEntry existing = LoadSlotFromDirectory(dirPath, worldId);
            if (existing.Metadata.IsCorrupted)
            {
                return false;
            }

            WorldRulesConfig next = updatedRules.Clone();
            if (preserveLockedGenerationFields)
            {
                next.WorldSeed = existing.Rules.WorldSeed;
                next.IslandScale = existing.Rules.IslandScale;
                next.WorldSizeKm = existing.Rules.WorldSizeKm;
            }

            next.ClampAndValidate();
            existing.Metadata.DisplayName = next.WorldDisplayName;
            existing.Metadata.PresetKind = next.ActivePreset;
            existing.Metadata.WorldSeed = next.WorldSeed;

            WriteTextAtomic(Path.Combine(dirPath, RulesFileName), next.ToJson(indented: true));
            existing.Metadata.DiskSizeBytes = ComputeDirectorySizeBytes(dirPath);
            WriteTextAtomic(Path.Combine(dirPath, MetaFileName), existing.Metadata.ToJson(indented: true));
            return true;
        }

        public bool RenameWorld(string worldId, string newDisplayName)
        {
            if (!IsValidWorldId(worldId) || string.IsNullOrWhiteSpace(newDisplayName))
            {
                return false;
            }

            string sanitized = newDisplayName.Trim();
            if (sanitized.Length > 48)
            {
                sanitized = sanitized.Substring(0, 48);
            }

            string dirPath = Path.Combine(SavesRootDirectory, worldId);
            if (!Directory.Exists(dirPath))
            {
                return false;
            }

            WorldSlotEntry existing = LoadSlotFromDirectory(dirPath, worldId);
            if (existing.Metadata.IsCorrupted)
            {
                return false;
            }

            existing.Metadata.DisplayName = sanitized;
            existing.Rules.WorldDisplayName = sanitized;

            WriteTextAtomic(Path.Combine(dirPath, RulesFileName), existing.Rules.ToJson(indented: true));
            existing.Metadata.DiskSizeBytes = ComputeDirectorySizeBytes(dirPath);
            WriteTextAtomic(Path.Combine(dirPath, MetaFileName), existing.Metadata.ToJson(indented: true));
            return true;
        }

        public bool TouchLastPlayed(string worldId, long addPlaySeconds = 0)
        {
            if (!IsValidWorldId(worldId))
            {
                return false;
            }

            string dirPath = Path.Combine(SavesRootDirectory, worldId);
            if (!Directory.Exists(dirPath))
            {
                return false;
            }

            WorldSlotEntry existing = LoadSlotFromDirectory(dirPath, worldId);
            if (existing.Metadata.IsCorrupted)
            {
                return false;
            }

            existing.Metadata.LastPlayedUtcIso = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture);
            if (addPlaySeconds > 0)
            {
                existing.Metadata.TotalPlaySeconds += addPlaySeconds;
            }

            existing.Metadata.DiskSizeBytes = ComputeDirectorySizeBytes(dirPath);
            WriteTextAtomic(Path.Combine(dirPath, MetaFileName), existing.Metadata.ToJson(indented: true));
            return true;
        }

        public bool BackupWorld(string worldId, out string backupDirectoryPath)
        {
            backupDirectoryPath = string.Empty;
            if (!IsValidWorldId(worldId))
            {
                return false;
            }

            string sourceDir = Path.Combine(SavesRootDirectory, worldId);
            if (!Directory.Exists(sourceDir))
            {
                return false;
            }

            string backupsRoot = Path.Combine(SavesRootDirectory, BackupsFolderName);
            Directory.CreateDirectory(backupsRoot);

            string stamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss_fff", CultureInfo.InvariantCulture);
            string finalBackupDir = Path.Combine(backupsRoot, worldId + "_" + stamp);
            string stagingDir = finalBackupDir + ".tmp";

            if (Directory.Exists(stagingDir))
            {
                Directory.Delete(stagingDir, recursive: true);
            }

            CopyDirectoryRecursive(sourceDir, stagingDir);
            if (Directory.Exists(finalBackupDir))
            {
                Directory.Delete(finalBackupDir, recursive: true);
            }

            Directory.Move(stagingDir, finalBackupDir);
            backupDirectoryPath = finalBackupDir;
            return true;
        }

        /// <summary>
        /// Cift onayli guvenli silme: confirmationDisplayName dunya adiyla eslesmeden silmez.
        /// </summary>
        public bool DeleteWorldWithConfirmation(string worldId, string confirmationDisplayName)
        {
            if (!IsValidWorldId(worldId) || string.IsNullOrWhiteSpace(confirmationDisplayName))
            {
                return false;
            }

            string dirPath = Path.Combine(SavesRootDirectory, worldId);
            if (!Directory.Exists(dirPath))
            {
                return false;
            }

            WorldSlotEntry existing = LoadSlotFromDirectory(dirPath, worldId);
            if (!string.Equals(existing.Metadata.DisplayName.Trim(), confirmationDisplayName.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            return DeleteWorldConfirmed(worldId);
        }

        public bool DeleteWorldConfirmed(string worldId)
        {
            if (!IsValidWorldId(worldId))
            {
                return false;
            }

            string dirPath = Path.Combine(SavesRootDirectory, worldId);
            if (!Directory.Exists(dirPath))
            {
                return false;
            }

            Directory.Delete(dirPath, recursive: true);
            return !Directory.Exists(dirPath);
        }

        public static long ComputeDirectorySizeBytes(string dirPath)
        {
            if (string.IsNullOrWhiteSpace(dirPath) || !Directory.Exists(dirPath))
            {
                return 0L;
            }

            long total = 0L;
            string[] files = Directory.GetFiles(dirPath, "*", SearchOption.AllDirectories);
            for (int i = 0; i < files.Length; i++)
            {
                try
                {
                    total += new FileInfo(files[i]).Length;
                }
                catch
                {
                    // Ignore transient IO race
                }
            }

            return total;
        }

        private WorldSlotEntry LoadSlotFromDirectory(string dirPath, string folderName)
        {
            string metaPath = Path.Combine(dirPath, MetaFileName);
            string rulesPath = Path.Combine(dirPath, RulesFileName);
            long sizeBytes = ComputeDirectorySizeBytes(dirPath);

            WorldSaveMetadata meta;
            WorldRulesConfig rules = new WorldRulesConfig();
            bool metaOk = false;
            bool rulesOk = false;
            string reason = string.Empty;

            if (File.Exists(metaPath))
            {
                try
                {
                    string metaJson = File.ReadAllText(metaPath, Encoding.UTF8);
                    metaOk = WorldSaveMetadata.TryFromJson(metaJson, out meta, out string metaErr);
                    if (!metaOk)
                    {
                        reason = metaErr;
                    }
                }
                catch (Exception ex)
                {
                    meta = new WorldSaveMetadata();
                    reason = ex.Message;
                }
            }
            else
            {
                meta = new WorldSaveMetadata();
                reason = "world_meta.json eksik.";
            }

            if (File.Exists(rulesPath))
            {
                try
                {
                    string rulesJson = File.ReadAllText(rulesPath, Encoding.UTF8);
                    rulesOk = WorldRulesConfig.TryFromJson(rulesJson, out rules, out string rulesErr);
                    if (!rulesOk && string.IsNullOrEmpty(reason))
                    {
                        reason = rulesErr;
                    }
                }
                catch (Exception ex)
                {
                    rules = new WorldRulesConfig();
                    if (string.IsNullOrEmpty(reason))
                    {
                        reason = ex.Message;
                    }
                }
            }
            else if (string.IsNullOrEmpty(reason))
            {
                reason = "world_rules.json eksik.";
            }

            if (string.IsNullOrWhiteSpace(meta.WorldId))
            {
                meta.WorldId = folderName;
            }

            if (string.IsNullOrWhiteSpace(meta.DisplayName))
            {
                meta.DisplayName = folderName;
            }

            meta.DiskSizeBytes = sizeBytes;
            meta.IsCorrupted = !metaOk || !rulesOk;
            meta.CorruptedReason = meta.IsCorrupted ? reason : string.Empty;
            meta.HasThumbnail = File.Exists(Path.Combine(dirPath, "thumbnail.png"));

            return new WorldSlotEntry(meta, rules, dirPath);
        }

        private static int CompareEntries(WorldSlotEntry a, WorldSlotEntry b, WorldSlotSortMode mode)
        {
            return mode switch
            {
                WorldSlotSortMode.NameAsc => string.Compare(a.Metadata.DisplayName, b.Metadata.DisplayName, StringComparison.OrdinalIgnoreCase),
                WorldSlotSortMode.SizeDesc => b.Metadata.DiskSizeBytes.CompareTo(a.Metadata.DiskSizeBytes),
                WorldSlotSortMode.PresetAsc => ((int)a.Metadata.PresetKind).CompareTo((int)b.Metadata.PresetKind),
                _ => string.Compare(b.Metadata.LastPlayedUtcIso, a.Metadata.LastPlayedUtcIso, StringComparison.Ordinal)
            };
        }

        private string GenerateUniqueWorldId(string displayName)
        {
            var sb = new StringBuilder(32);
            for (int i = 0; i < displayName.Length && sb.Length < 20; i++)
            {
                char c = char.ToLowerInvariant(displayName[i]);
                if ((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9'))
                {
                    sb.Append(c);
                }
                else if (c == ' ' || c == '-' || c == '_')
                {
                    if (sb.Length > 0 && sb[sb.Length - 1] != '_')
                    {
                        sb.Append('_');
                    }
                }
            }

            string slug = sb.ToString().Trim('_');
            if (string.IsNullOrEmpty(slug))
            {
                slug = "world";
            }

            string candidate = slug + "_" + DateTime.UtcNow.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            int suffix = 1;
            while (Directory.Exists(Path.Combine(SavesRootDirectory, candidate)))
            {
                candidate = slug + "_" + DateTime.UtcNow.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture) + "_" + suffix.ToString(CultureInfo.InvariantCulture);
                suffix++;
            }

            return candidate;
        }

        private static bool IsValidWorldId(string? worldId)
        {
            if (string.IsNullOrWhiteSpace(worldId))
            {
                return false;
            }

            string id = worldId!;
            if (id.Contains("..", StringComparison.Ordinal) ||
                id.IndexOf('/') >= 0 ||
                id.IndexOf('\\') >= 0 ||
                id.StartsWith("_", StringComparison.Ordinal))
            {
                return false;
            }

            return true;
        }

        private static void WriteTextAtomic(string path, string content)
        {
            string tmpPath = path + ".tmp";
            File.WriteAllText(tmpPath, content, Utf8NoBom);
            if (File.Exists(path))
            {
                File.Delete(path);
            }

            File.Move(tmpPath, path);
        }

        private static void CopyDirectoryRecursive(string sourceDir, string destDir)
        {
            Directory.CreateDirectory(destDir);
            string[] files = Directory.GetFiles(sourceDir);
            for (int i = 0; i < files.Length; i++)
            {
                string fileName = Path.GetFileName(files[i]);
                if (fileName.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                File.Copy(files[i], Path.Combine(destDir, fileName), overwrite: true);
            }

            string[] subDirs = Directory.GetDirectories(sourceDir);
            for (int i = 0; i < subDirs.Length; i++)
            {
                string subName = Path.GetFileName(subDirs[i]);
                CopyDirectoryRecursive(subDirs[i], Path.Combine(destDir, subName));
            }
        }
    }
}
