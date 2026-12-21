#nullable enable
using System;
using Stratocraft.UI.Config;
using Stratocraft.UI.Persistence;

namespace Stratocraft.UI.ViewModels
{
    /// <summary>
    /// Basliksiz (Headless) Dedicated Sunucu yapilandirma ve canli CLI / ServerConfig.json / .env onizleme ViewModel'i.
    /// </summary>
    public sealed class DedicatedLauncherConfigViewModel
    {
        public DedicatedLauncherConfig Config { get; }
        public DedicatedExportBundle LatestPreview { get; private set; }
        public string LastExportDirectory { get; private set; } = string.Empty;

        public event Action? OnPreviewUpdated;

        public DedicatedLauncherConfigViewModel(DedicatedLauncherConfig? initial = null)
        {
            Config = initial != null ? initial.Clone() : new DedicatedLauncherConfig();
            Config.ClampAndValidate();
            LatestPreview = DedicatedServerPackageExporter.BuildBundle(Config);
        }

        public void Mutate(Action<DedicatedLauncherConfig> mutator)
        {
            if (mutator == null)
            {
                return;
            }

            mutator(Config);
            Config.ClampAndValidate();
            RefreshPreview();
        }

        public void ApplyWorldPreset(WorldPresetKind preset)
        {
            WorldRulesPresets.ApplyPreset(Config.WorldRules, preset, preserveIdentityFields: true);
            Config.ClampAndValidate();
            RefreshPreview();
        }

        public void RefreshPreview()
        {
            Config.ClampAndValidate();
            LatestPreview = DedicatedServerPackageExporter.BuildBundle(Config);
            OnPreviewUpdated?.Invoke();
        }

        public void ExportPackage(string targetDirectory)
        {
            Config.ClampAndValidate();
            DedicatedServerPackageExporter.ExportToDirectory(Config, targetDirectory);
            LastExportDirectory = targetDirectory;
            RefreshPreview();
        }

        public static string MaskSecretForDisplay(string? secret)
        {
            return string.IsNullOrEmpty(secret) ? "(Boş)" : "***";
        }
    }
}
