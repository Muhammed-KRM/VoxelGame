#nullable enable
using System;
using Stratocraft.UI.Config;

namespace Stratocraft.UI.ViewModels
{
    /// <summary>
    /// ARK tarzi 6 sekmeli Dunya Olusturma / Kural Duzenleme ViewModel'i (DOK1 Bolum 3.2, DOK4 UI-1/UI-2).
    /// </summary>
    public sealed class WorldCreationViewModel
    {
        public const int TabCount = 6;

        public WorldRulesConfig WorkingRules { get; private set; }
        public int ActiveTabIndex { get; private set; }
        public bool IsEditingExistingWorld { get; private set; }
        public string EditingWorldId { get; private set; } = string.Empty;
        public bool IsDirty { get; private set; }
        public string LastValidationMessage { get; private set; } = string.Empty;

        public bool IsWorldSeedLocked => IsEditingExistingWorld;
        public bool IsIslandScaleLocked => IsEditingExistingWorld;

        public event Action? OnRulesChanged;

        public WorldCreationViewModel(WorldRulesConfig? initial = null)
        {
            WorkingRules = initial != null ? initial.Clone() : WorldRulesPresets.CreatePreset(WorldPresetKind.Gercekci);
            WorkingRules.ClampAndValidate();
        }

        public void BeginCreateNewWorld(WorldPresetKind preset = WorldPresetKind.Gercekci)
        {
            IsEditingExistingWorld = false;
            EditingWorldId = string.Empty;
            ActiveTabIndex = 0;
            WorkingRules = WorldRulesPresets.CreatePreset(preset);
            RandomizeSeed();
            IsDirty = false;
            LastValidationMessage = string.Empty;
            OnRulesChanged?.Invoke();
        }

        public void BeginEditExistingWorld(string worldId, WorldRulesConfig existingRules)
        {
            IsEditingExistingWorld = true;
            EditingWorldId = worldId ?? string.Empty;
            ActiveTabIndex = 0;
            WorkingRules = existingRules != null ? existingRules.Clone() : new WorldRulesConfig();
            WorkingRules.ClampAndValidate();
            IsDirty = false;
            LastValidationMessage = string.Empty;
            OnRulesChanged?.Invoke();
        }

        public void SelectTab(int tabIndex)
        {
            ActiveTabIndex = Math.Clamp(tabIndex, 0, TabCount - 1);
            OnRulesChanged?.Invoke();
        }

        public void ApplyPreset(WorldPresetKind preset)
        {
            WorldRulesPresets.ApplyPreset(WorkingRules, preset, preserveIdentityFields: true);
            IsDirty = true;
            LastValidationMessage = string.Empty;
            OnRulesChanged?.Invoke();
        }

        public void ApplyCombatSubPreset(int subPreset)
        {
            WorldRulesPresets.ApplyCombatDifficultySubPreset(WorkingRules, subPreset);
            IsDirty = true;
            OnRulesChanged?.Invoke();
        }

        public void MutateRule(Action<WorldRulesConfig> mutator)
        {
            if (mutator == null)
            {
                return;
            }

            int lockedSeed = WorkingRules.WorldSeed;
            IslandScaleKind lockedScale = WorkingRules.IslandScale;
            float lockedSizeKm = WorkingRules.WorldSizeKm;

            mutator(WorkingRules);

            if (IsEditingExistingWorld)
            {
                WorkingRules.WorldSeed = lockedSeed;
                WorkingRules.IslandScale = lockedScale;
                WorkingRules.WorldSizeKm = lockedSizeKm;
            }

            WorkingRules.ClampAndValidate();
            WorkingRules.ActivePreset = WorldRulesPresets.DetectMatchingPreset(WorkingRules);
            IsDirty = true;
            OnRulesChanged?.Invoke();
        }

        public int RandomizeSeed()
        {
            if (IsWorldSeedLocked)
            {
                return WorkingRules.WorldSeed;
            }

            long ticks = DateTime.UtcNow.Ticks ^ Environment.TickCount;
            int nextSeed = (int)((ticks ^ (ticks >> 17)) & 0x3FFFFFFFL) + 100000;
            WorkingRules.WorldSeed = nextSeed;
            IsDirty = true;
            OnRulesChanged?.Invoke();
            return nextSeed;
        }

        public void SetSeedFromText(string? seedText)
        {
            if (IsWorldSeedLocked)
            {
                return;
            }

            WorkingRules.WorldSeed = WorldRulesConfig.DeriveDeterministicSeed(seedText, WorkingRules.WorldSeed);
            IsDirty = true;
            OnRulesChanged?.Invoke();
        }

        public string ExportRulesJson()
        {
            return WorkingRules.ToJson(indented: true);
        }

        public bool TryImportRulesJson(string? json, out string error)
        {
            if (!WorldRulesConfig.TryFromJson(json, out WorldRulesConfig imported, out error))
            {
                LastValidationMessage = error;
                return false;
            }

            if (IsEditingExistingWorld)
            {
                imported.WorldSeed = WorkingRules.WorldSeed;
                imported.IslandScale = WorkingRules.IslandScale;
                imported.WorldSizeKm = WorkingRules.WorldSizeKm;
            }

            imported.ActivePreset = WorldRulesPresets.DetectMatchingPreset(imported);
            WorkingRules = imported;
            IsDirty = true;
            LastValidationMessage = string.Empty;
            OnRulesChanged?.Invoke();
            return true;
        }

        public void ResetToDefaults()
        {
            ApplyPreset(WorldPresetKind.Gercekci);
        }
    }
}
