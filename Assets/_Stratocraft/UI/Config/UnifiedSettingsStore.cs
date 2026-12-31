#nullable enable
using System;
using System.IO;
#if UNITY_5_3_OR_NEWER
using UnityEngine;
#endif

namespace Stratocraft.UI.Config
{
    /// <summary>
    /// Faz 3 Tek Dogruluk Kaynagi (SSOT) ayar deposu:
    /// ESC Menusu, Ana Menu (UI Toolkit) ve oyun ici ayarlarin tamamini tek user_settings_v1.json
    /// dosyasi uzerinden yonetir; PlayerPrefs cift yazimini ortadan kaldirir.
    /// </summary>
    public sealed class UnifiedSettingsStore
    {
        public static UnifiedSettingsStore Shared { get; } = new UnifiedSettingsStore();

        private readonly object _sync = new object();
        private UserSettingsConfig _current = new UserSettingsConfig();
        private string _filePath = string.Empty;
        private bool _initialized;

        public event Action<UserSettingsConfig>? OnSettingsChanged;

        public bool IsInitialized
        {
            get { lock (_sync) { return _initialized; } }
        }

        public string FilePath
        {
            get { lock (_sync) { return _filePath; } }
        }

        public UserSettingsConfig Current
        {
            get { lock (_sync) { return _current; } }
        }

        public static string ResolveDefaultFilePath()
        {
#if UNITY_5_3_OR_NEWER
            return Path.Combine(Application.persistentDataPath, UserSettingsConfig.DefaultFileName);
#else
            return Path.Combine(Path.GetTempPath(), "Stratocraft", UserSettingsConfig.DefaultFileName);
#endif
        }

        public UserSettingsConfig Initialize(string? settingsFilePath, out bool wasCorruptedFallback, bool runLegacyMigration = true)
        {
            lock (_sync)
            {
                _filePath = string.IsNullOrWhiteSpace(settingsFilePath)
                    ? ResolveDefaultFilePath()
                    : settingsFilePath!;

                bool fileExisted = File.Exists(_filePath);
                UserSettingsConfig loaded = UserSettingsConfig.LoadOrCreateDefault(_filePath, out wasCorruptedFallback);

                if (runLegacyMigration && !loaded.LegacyPrefsMigrated)
                {
                    bool migrated = SettingsLegacyMigrator.TryMigrateFromUnityPlayerPrefs(loaded);
                    if (migrated || !fileExisted)
                    {
                        TrySaveInternal(loaded, _filePath);
                    }
                }

                loaded.ClampAndValidate();
                _current = loaded;
                _initialized = true;
                return _current;
            }
        }

        public UserSettingsConfig EnsureInitialized()
        {
            lock (_sync)
            {
                if (_initialized)
                {
                    return _current;
                }
            }

            return Initialize(null, out _, runLegacyMigration: true);
        }

        public void ReplaceAndSave(UserSettingsConfig updated, bool persistToDisk = true)
        {
            if (updated == null)
            {
                return;
            }

            UserSettingsConfig snapshot;
            lock (_sync)
            {
                if (!_initialized)
                {
                    _filePath = ResolveDefaultFilePath();
                    _initialized = true;
                }

                _current = updated.Clone();
                _current.LegacyPrefsMigrated = true;
                _current.ClampAndValidate();
                if (persistToDisk)
                {
                    TrySaveInternal(_current, _filePath);
                }
                snapshot = _current;
            }

            OnSettingsChanged?.Invoke(snapshot);
        }

        public void MutateAndSave(Action<UserSettingsConfig> mutator, bool persistToDisk = true)
        {
            if (mutator == null)
            {
                return;
            }

            UserSettingsConfig snapshot;
            lock (_sync)
            {
                if (!_initialized)
                {
                    _filePath = ResolveDefaultFilePath();
                    _current = UserSettingsConfig.LoadOrCreateDefault(_filePath, out _);
                    _initialized = true;
                }

                mutator(_current);
                _current.LegacyPrefsMigrated = true;
                _current.ClampAndValidate();
                if (persistToDisk)
                {
                    TrySaveInternal(_current, _filePath);
                }
                snapshot = _current;
            }

            OnSettingsChanged?.Invoke(snapshot);
        }

        public void SaveCurrent()
        {
            lock (_sync)
            {
                if (!_initialized)
                {
                    _filePath = ResolveDefaultFilePath();
                    _initialized = true;
                }

                _current.LegacyPrefsMigrated = true;
                _current.ClampAndValidate();
                TrySaveInternal(_current, _filePath);
            }
        }

        public void ResetForTests()
        {
            lock (_sync)
            {
                _current = new UserSettingsConfig();
                _filePath = string.Empty;
                _initialized = false;
            }
        }

        private static void TrySaveInternal(UserSettingsConfig cfg, string path)
        {
            try
            {
                cfg.SaveToFileAtomic(path);
            }
            catch (Exception ex)
            {
#if UNITY_5_3_OR_NEWER
                Debug.LogWarning("[UnifiedSettingsStore] Settings save warning: " + ex.Message);
#else
                _ = ex;
#endif
            }
        }
    }
}
