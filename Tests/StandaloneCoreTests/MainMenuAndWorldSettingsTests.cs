#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using NUnit.Framework;
using Stratocraft.Character;
using Stratocraft.Core.Config;
using Stratocraft.Networking;
using Stratocraft.Networking.Config;
using Stratocraft.Networking.Discovery;
using Stratocraft.Networking.Transport;
using Stratocraft.UI.Config;
using Stratocraft.UI.Input;
using Stratocraft.UI.Persistence;
using Stratocraft.UI.ViewModels;

namespace Stratocraft.StandaloneCoreTests
{
    /// <summary>
    /// feat/main-menu-ui-ux (DOK1 UI-NET-AK-01..21, DOK2 DBG-CFG-01/DBG-UI-01..05, DOK4 UI-1..UI-4)
    /// Saf C# .NET 10 deterministik birim, kalicilik, guvenlik ve 0-GC performans test paketi.
    /// </summary>
    [TestFixture]
    public sealed class MainMenuAndWorldSettingsTests
    {
        private string _tempRoot = string.Empty;

        [SetUp]
        public void SetUp()
        {
            _tempRoot = Path.Combine(Path.GetTempPath(), "stratocraft_ui_tests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempRoot);
        }

        [TearDown]
        public void TearDown()
        {
            if (!string.IsNullOrEmpty(_tempRoot) && Directory.Exists(_tempRoot))
            {
                try
                {
                    Directory.Delete(_tempRoot, recursive: true);
                }
                catch
                {
                    // Best-effort temp cleanup
                }
            }
        }

        [Test]
        public void WorldRulesConfig_All5Presets_ApplyAndAutoSwitchToCustomOnEdit()
        {
            WorldPresetKind[] presets =
            {
                WorldPresetKind.Gercekci,
                WorldPresetKind.Standart,
                WorldPresetKind.Rahat,
                WorldPresetKind.Hardcore,
                WorldPresetKind.Yaratici
            };

            foreach (WorldPresetKind preset in presets)
            {
                WorldRulesConfig cfg = WorldRulesPresets.CreatePreset(preset, "Test-" + preset, 777123);
                Assert.That(cfg.ActivePreset, Is.EqualTo(preset));
                Assert.That(WorldRulesPresets.DetectMatchingPreset(cfg), Is.EqualTo(preset));

                // Lossless JSON round-trip
                string json = cfg.ToJson();
                bool ok = WorldRulesConfig.TryFromJson(json, out WorldRulesConfig roundTrip, out string err);
                Assert.That(ok, Is.True, err);
                Assert.That(roundTrip.ActivePreset, Is.EqualTo(preset));
                Assert.That(roundTrip.WorldDisplayName, Is.EqualTo("Test-" + preset));
                Assert.That(roundTrip.WorldSeed, Is.EqualTo(777123));
                Assert.That(roundTrip.ComputeDeterministicRulesHash32(), Is.EqualTo(cfg.ComputeDeterministicRulesHash32()));
            }

            // Specific preset invariants from DOK1 Section 3.2
            WorldRulesConfig hardcore = WorldRulesPresets.CreatePreset(WorldPresetKind.Hardcore);
            Assert.That(hardcore.HardcorePermadeath, Is.True);
            Assert.That(hardcore.DeathLootMode, Is.EqualTo(DeathLootRuleMode.Mod2TamYagma));
            Assert.That(hardcore.BloodMoonIntervalDays, Is.EqualTo(2));

            WorldRulesConfig creative = WorldRulesPresets.CreatePreset(WorldPresetKind.Yaratici);
            Assert.That(creative.CollapseEnabled, Is.False);
            Assert.That(creative.CalorieDrainMultiplier, Is.EqualTo(0.00f));
            Assert.That(creative.CreatureAggressionMultiplier, Is.EqualTo(0.00f));
            Assert.That(creative.GlobalDisasterFrequencyMultiplier, Is.EqualTo(0.00f));

            // Single manual edit switches ActivePreset automatically to Ozel
            var vm = new WorldCreationViewModel(WorldRulesPresets.CreatePreset(WorldPresetKind.Gercekci));
            Assert.That(vm.WorkingRules.ActivePreset, Is.EqualTo(WorldPresetKind.Gercekci));
            vm.MutateRule(r => r.CarryWeightCapacityMultiplier = 2.35f);
            Assert.That(vm.WorkingRules.ActivePreset, Is.EqualTo(WorldPresetKind.Ozel));
            Assert.That(vm.IsDirty, Is.True);
        }

        [Test]
        public void WorldRulesConfig_PeacefulZeroAggro_And_Easy070_NeverClampedToOne()
        {
            var cfg = WorldRulesPresets.CreatePreset(WorldPresetKind.Gercekci);

            // Peaceful sub-preset (0.00x)
            WorldRulesPresets.ApplyCombatDifficultySubPreset(cfg, 0);
            Assert.That(cfg.CreatureAggressionMultiplier, Is.EqualTo(0.00f).Within(1e-5f));
            Assert.That(cfg.ResolveEffectiveCreatureAggression(), Is.EqualTo(0.00f).Within(1e-5f));
            Assert.That(cfg.CreatureDamageMultiplier, Is.EqualTo(0.00f).Within(1e-5f));

            // Easy sub-preset (0.70x)
            WorldRulesPresets.ApplyCombatDifficultySubPreset(cfg, 1);
            Assert.That(cfg.CreatureAggressionMultiplier, Is.EqualTo(0.70f).Within(1e-5f));
            Assert.That(cfg.ResolveEffectiveCreatureAggression(), Is.EqualTo(0.70f).Within(1e-5f));

            // Custom manual 0.00x survives ClampAndValidate & JSON round-trip
            cfg.CombatDifficultySubPreset = 5;
            cfg.CreatureAggressionMultiplier = 0.00f;
            cfg.ClampAndValidate();
            Assert.That(cfg.ResolveEffectiveCreatureAggression(), Is.EqualTo(0.00f).Within(1e-5f));

            Assert.That(WorldRulesConfig.TryFromJson(cfg.ToJson(), out WorldRulesConfig loaded, out _), Is.True);
            Assert.That(loaded.ResolveEffectiveCreatureAggression(), Is.EqualTo(0.00f).Within(1e-5f));
        }

        [Test]
        public void WorldRulesConfig_ClampAndValidate_SanitizesOutOfRangeNaNAndInfinity()
        {
            var cfg = new WorldRulesConfig
            {
                WorldDisplayName = "   ",
                BiomScale = float.NaN,
                WorldSizeKm = 999f,
                GlobalClimateTempOffsetC = -50f,
                DayNightCycleMinutes = 2f,
                StartingHp = 9999,
                MortarAndConcreteCuringMultiplier = float.PositiveInfinity,
                BloodMoonIntervalDays = 99,
                OfflineRaidShieldEnabled = false,
                OfflineClanShieldHours = 72,
                MaxClanMembers = 0
            };

            cfg.ClampAndValidate();

            Assert.That(cfg.WorldDisplayName, Is.EqualTo("Yeni Ada"));
            Assert.That(cfg.BiomScale, Is.EqualTo(1.0f));
            Assert.That(cfg.WorldSizeKm, Is.EqualTo(32.0f));
            Assert.That(cfg.GlobalClimateTempOffsetC, Is.EqualTo(-10.0f));
            Assert.That(cfg.DayNightCycleMinutes, Is.EqualTo(10.0f));
            Assert.That(cfg.StartingHp, Is.EqualTo(500));
            Assert.That(cfg.MortarAndConcreteCuringMultiplier, Is.EqualTo(1.0f));
            Assert.That(cfg.BloodMoonIntervalDays, Is.EqualTo(14));
            Assert.That(cfg.OfflineClanShieldHours, Is.EqualTo(0));
            Assert.That(cfg.MaxClanMembers, Is.EqualTo(1));
        }

        [Test]
        public void WorldCreationViewModel_EditingExistingWorld_LocksSeedAndIslandScale_AndJsonRoundTrips()
        {
            WorldRulesConfig original = WorldRulesPresets.CreatePreset(WorldPresetKind.Standart, "Kuzey Adası", 424242);
            original.IslandScale = IslandScaleKind.Buyuk;
            original.WorldSizeKm = 16.0f;

            var vm = new WorldCreationViewModel();
            vm.BeginEditExistingWorld("kuzey_adasi_1", original);

            Assert.That(vm.IsWorldSeedLocked, Is.True);
            Assert.That(vm.IsIslandScaleLocked, Is.True);

            vm.MutateRule(r =>
            {
                r.WorldSeed = 999999;
                r.IslandScale = IslandScaleKind.Kita;
                r.WorldSizeKm = 32.0f;
                r.CarryWeightCapacityMultiplier = 2.5f;
            });

            // Locked fields remain intact, editable field updates
            Assert.That(vm.WorkingRules.WorldSeed, Is.EqualTo(424242));
            Assert.That(vm.WorkingRules.IslandScale, Is.EqualTo(IslandScaleKind.Buyuk));
            Assert.That(vm.WorkingRules.WorldSizeKm, Is.EqualTo(16.0f));
            Assert.That(vm.WorkingRules.CarryWeightCapacityMultiplier, Is.EqualTo(2.5f).Within(1e-4f));

            string exported = vm.ExportRulesJson();
            Assert.That(vm.TryImportRulesJson(exported, out string err), Is.True, err);
            Assert.That(vm.TryImportRulesJson("{ broken json", out _), Is.False);
        }

        [Test]
        public void WorldSaveSlotManager_Create_List_Backup_Rename_UpdateRules_Delete_AndCorruptedGuard()
        {
            string savesRoot = Path.Combine(_tempRoot, "saves");
            var mgr = new WorldSaveSlotManager(savesRoot);

            WorldRulesConfig rulesA = WorldRulesPresets.CreatePreset(WorldPresetKind.Gercekci, "Fırtına Kalesi", 111222);
            WorldRulesConfig rulesB = WorldRulesPresets.CreatePreset(WorldPresetKind.Rahat, "Ada Bahçesi", 333444);

            WorldSlotEntry slotA = mgr.CreateWorld("Fırtına Kalesi", rulesA);
            WorldSlotEntry slotB = mgr.CreateWorld("Ada Bahçesi", rulesB);

            Assert.That(File.Exists(Path.Combine(slotA.WorldDirectoryPath, WorldSaveSlotManager.MetaFileName)), Is.True);
            Assert.That(File.Exists(Path.Combine(slotA.WorldDirectoryPath, WorldSaveSlotManager.RulesFileName)), Is.True);
            Assert.That(slotA.Metadata.DiskSizeBytes, Is.GreaterThan(0));

            // List & sort by NameAsc
            List<WorldSlotEntry> listed = mgr.ListWorlds(WorldSlotSortMode.NameAsc);
            Assert.That(listed.Count, Is.EqualTo(2));
            Assert.That(listed[0].Metadata.DisplayName, Is.EqualTo("Ada Bahçesi"));
            Assert.That(listed[1].Metadata.DisplayName, Is.EqualTo("Fırtına Kalesi"));

            // Search filter by seed
            List<WorldSlotEntry> seedSearch = mgr.ListWorlds(WorldSlotSortMode.LastPlayedDesc, "111222");
            Assert.That(seedSearch.Count, Is.EqualTo(1));
            Assert.That(seedSearch[0].Metadata.WorldId, Is.EqualTo(slotA.Metadata.WorldId));

            // Update rules preserves locked WorldSeed
            WorldRulesConfig edited = slotA.Rules.Clone();
            edited.WorldSeed = 999999;
            edited.BloodMoonIntervalDays = 7;
            Assert.That(mgr.UpdateWorldRules(slotA.Metadata.WorldId, edited, preserveLockedGenerationFields: true), Is.True);
            Assert.That(mgr.TryLoadWorld(slotA.Metadata.WorldId, out WorldSlotEntry? reloadedA), Is.True);
            Assert.That(reloadedA!.Rules.WorldSeed, Is.EqualTo(111222));
            Assert.That(reloadedA.Rules.BloodMoonIntervalDays, Is.EqualTo(7));

            // Rename
            Assert.That(mgr.RenameWorld(slotA.Metadata.WorldId, "Kuzey Kalesi"), Is.True);
            Assert.That(mgr.TryLoadWorld(slotA.Metadata.WorldId, out WorldSlotEntry? renamedA), Is.True);
            Assert.That(renamedA!.Metadata.DisplayName, Is.EqualTo("Kuzey Kalesi"));

            // Backup creates isolated snapshot under _backups/ (and is NOT listed as a playable world!)
            Assert.That(mgr.BackupWorld(slotA.Metadata.WorldId, out string backupDir), Is.True);
            Assert.That(Directory.Exists(backupDir), Is.True);
            Assert.That(File.Exists(Path.Combine(backupDir, WorldSaveSlotManager.RulesFileName)), Is.True);
            Assert.That(mgr.ListWorlds().Count, Is.EqualTo(2));

            // Corrupted slot guard: malformed JSON never crashes ListWorlds, marks IsCorrupted = true
            string corruptDir = Path.Combine(savesRoot, "corrupt_slot_01");
            Directory.CreateDirectory(corruptDir);
            File.WriteAllText(Path.Combine(corruptDir, WorldSaveSlotManager.MetaFileName), "{ truncated");
            File.WriteAllText(Path.Combine(corruptDir, WorldSaveSlotManager.RulesFileName), "{ bad");
            List<WorldSlotEntry> withCorrupt = mgr.ListWorlds();
            Assert.That(withCorrupt.Count, Is.EqualTo(3));
            WorldSlotEntry? corruptEntry = withCorrupt.Find(x => x.Metadata.WorldId == "corrupt_slot_01");
            Assert.That(corruptEntry, Is.Not.Null);
            Assert.That(corruptEntry!.Metadata.IsCorrupted, Is.True);

            // 2-step confirmation delete rejects wrong confirmation, succeeds on exact display name
            Assert.That(mgr.DeleteWorldWithConfirmation(slotB.Metadata.WorldId, "Yanlis Ad"), Is.False);
            Assert.That(Directory.Exists(slotB.WorldDirectoryPath), Is.True);
            Assert.That(mgr.DeleteWorldWithConfirmation(slotB.Metadata.WorldId, "Ada Bahçesi"), Is.True);
            Assert.That(Directory.Exists(slotB.WorldDirectoryPath), Is.False);
        }

        [Test]
        public void UserSettingsConfig_PersistsAll6OptimizationFlags_And_MigratesLegacyPrefs()
        {
            string settingsPath = Path.Combine(_tempRoot, UserSettingsConfig.DefaultFileName);

            var cfg = new UserSettingsConfig();
            cfg.Profile.PlayerDisplayName = "MimarKaan";
            cfg.GraphicsAndPerformance.ResolutionWidth = 2560;
            cfg.GraphicsAndPerformance.ResolutionHeight = 1440;
            cfg.GraphicsAndPerformance.SsaoQuality = 3;
            cfg.GraphicsAndPerformance.EnableSubChunkPartialMeshing = false;
            cfg.GraphicsAndPerformance.EnableUndergroundCaveCulling = false;
            cfg.GraphicsAndPerformance.EnableDistantHorizonLod = false;
            cfg.GraphicsAndPerformance.EnableBurstAndAsyncBakeMesh = false;
            cfg.GraphicsAndPerformance.EnableFlowFieldAndSpatialBoids = false;
            cfg.GraphicsAndPerformance.EnableViewConeChunkStreaming = true;

            cfg.Audio.MasterVolume = 0.62f;
            cfg.Audio.MusicVolume = 0.41f;
            cfg.Audio.PreferredOutputDevice = "StudioDAC";
            cfg.Audio.PreferredMicrophoneDevice = "USB Condenser";

            cfg.GameplayAndHud.LanguageCode = "EN";
            cfg.GameplayAndHud.HudScalePercent = 125;
            cfg.GameplayAndHud.ShowTelemetryFpsOverlay = true;

            cfg.Network.PreferredRegion = "EU";
            cfg.Network.BandwidthProfileKbps = 256;
            cfg.Network.DefaultNetcodePort = 7888;
            cfg.Network.EnableLanAutoDiscovery = false;

            cfg.SaveToFileAtomic(settingsPath);

            UserSettingsConfig loaded = UserSettingsConfig.LoadOrCreateDefault(settingsPath, out bool wasCorrupted);
            Assert.That(wasCorrupted, Is.False);
            Assert.That(loaded.Profile.PlayerDisplayName, Is.EqualTo("MimarKaan"));
            Assert.That(loaded.GraphicsAndPerformance.ResolutionWidth, Is.EqualTo(2560));
            Assert.That(loaded.GraphicsAndPerformance.SsaoQuality, Is.EqualTo(3));
            Assert.That(loaded.GraphicsAndPerformance.EnableSubChunkPartialMeshing, Is.False);
            Assert.That(loaded.GraphicsAndPerformance.EnableUndergroundCaveCulling, Is.False);
            Assert.That(loaded.GraphicsAndPerformance.EnableDistantHorizonLod, Is.False);
            Assert.That(loaded.GraphicsAndPerformance.EnableBurstAndAsyncBakeMesh, Is.False);
            Assert.That(loaded.GraphicsAndPerformance.EnableFlowFieldAndSpatialBoids, Is.False);
            Assert.That(loaded.GraphicsAndPerformance.EnableViewConeChunkStreaming, Is.True);
            Assert.That(loaded.Audio.PreferredOutputDevice, Is.EqualTo("StudioDAC"));
            Assert.That(loaded.Audio.PreferredMicrophoneDevice, Is.EqualTo("USB Condenser"));
            Assert.That(loaded.GameplayAndHud.LanguageCode, Is.EqualTo("EN"));
            Assert.That(loaded.GameplayAndHud.HudScalePercent, Is.EqualTo(125));
            Assert.That(loaded.Network.BandwidthProfileKbps, Is.EqualTo(256));
            Assert.That(loaded.Network.DefaultNetcodePort, Is.EqualTo(7888));

            // Legacy PlayerPrefs one-time migration test
            var legacyFloats = new Dictionary<string, float>
            {
                ["SC_MouseSens"] = 1.85f,
                ["SC_CamFov"] = 92.0f,
                ["SC_MasterVol"] = 0.55f
            };
            var legacyInts = new Dictionary<string, int>
            {
                ["SC_InvertY"] = 1,
                ["SC_RenderDist_v3"] = 12,
                ["SC_Key_Interact"] = ActionKeybindRegistry.KeyF
            };

            var fresh = new UserSettingsConfig();
            bool migrated = fresh.MigrateFromLegacyPrefs(
                k => legacyFloats.ContainsKey(k) || legacyInts.ContainsKey(k),
                (k, fb) => legacyFloats.TryGetValue(k, out float v) ? v : fb,
                (k, fb) => legacyInts.TryGetValue(k, out int v) ? v : fb);

            Assert.That(migrated, Is.True);
            Assert.That(fresh.LegacyPrefsMigrated, Is.True);
            Assert.That(fresh.Controls.MouseSensitivity, Is.EqualTo(1.85f).Within(1e-4f));
            Assert.That(fresh.Controls.InvertMouseY, Is.True);
            Assert.That(fresh.GraphicsAndPerformance.CameraFieldOfView, Is.EqualTo(92.0f).Within(1e-4f));
            Assert.That(fresh.GraphicsAndPerformance.RenderDistanceChunks, Is.EqualTo(12));
            Assert.That(fresh.Controls.Bindings["Interact"].Primary, Is.EqualTo(ActionKeybindRegistry.KeyF));

            // Corrupted settings file falls back safely without throwing
            File.WriteAllText(settingsPath, "{{{ CORRUPT JSON");
            UserSettingsConfig fallback = UserSettingsConfig.LoadOrCreateDefault(settingsPath, out bool corruptedFlag);
            Assert.That(corruptedFlag, Is.True);
            Assert.That(fallback.GraphicsAndPerformance.EnableSubChunkPartialMeshing, Is.True);
        }

        [Test]
        public void ActionKeybindRegistry_RebindUnbindsOldDefault_DetectsConflicts_BlocksSurvivalDebugKeys()
        {
            var reg = new ActionKeybindRegistry();

            // Zero conflicts out of the box (F5 is exclusively CameraToggle!)
            Assert.That(reg.HasAnyConflict(out _), Is.False);
            Assert.That(reg.GetBoundKey(GameActionId.CameraToggle), Is.EqualTo(ActionKeybindRegistry.KeyF5));
            Assert.That(reg.MatchesKey(GameActionId.Interact, ActionKeybindRegistry.KeyE), Is.True);

            // Rebind Interact from E to key 'R' (114): old default E must NEVER match again!
            const int KeyR = 114;
            bool ok = reg.TrySetBinding(GameActionId.Interact, KeyR, secondarySlot: false, forceSwapOnConflict: false, out KeyBindingConflict noConflict);
            Assert.That(ok, Is.True);
            Assert.That(noConflict.HasConflict, Is.False);
            Assert.That(reg.MatchesKey(GameActionId.Interact, KeyR), Is.True);
            Assert.That(reg.MatchesKey(GameActionId.Interact, ActionKeybindRegistry.KeyE), Is.False);

            // Conflict detection: binding Interact to F (KickOrBash) fails without forceSwap and reports KickOrBash
            bool blocked = reg.TrySetBinding(GameActionId.Interact, ActionKeybindRegistry.KeyF, secondarySlot: false, forceSwapOnConflict: false, out KeyBindingConflict conflict);
            Assert.That(blocked, Is.False);
            Assert.That(conflict.HasConflict, Is.True);
            Assert.That(conflict.ExistingAction, Is.EqualTo(GameActionId.KickOrBash));

            // Force swap cleanly exchanges F <-> R with zero conflicts
            bool swapped = reg.TrySetBinding(GameActionId.Interact, ActionKeybindRegistry.KeyF, secondarySlot: false, forceSwapOnConflict: true, out _);
            Assert.That(swapped, Is.True);
            Assert.That(reg.GetBoundKey(GameActionId.Interact), Is.EqualTo(ActionKeybindRegistry.KeyF));
            Assert.That(reg.GetBoundKey(GameActionId.KickOrBash), Is.EqualTo(KeyR));
            Assert.That(reg.HasAnyConflict(out _), Is.False);

            // Survival debug key guard (UI-NET-AK-19): [F7] / [F9..F12] blocked in Survival!
            Assert.That(reg.IsActionAllowedInCurrentMode(GameActionId.DevDebugWorldRegen, isCreativeMode: false), Is.False);
            Assert.That(reg.MatchesKey(GameActionId.DevDebugWorldRegen, ActionKeybindRegistry.KeyF7, isCreativeMode: false), Is.False);
            Assert.That(reg.MatchesKey(GameActionId.DevDebugLimbTest, ActionKeybindRegistry.KeyF9, isCreativeMode: false), Is.False);
            Assert.That(reg.MatchesKey(GameActionId.DevDebugContinentTeleport, ActionKeybindRegistry.KeyF12, isCreativeMode: false), Is.False);

            // Allowed in Creative or when explicitly enabled
            Assert.That(reg.MatchesKey(GameActionId.DevDebugWorldRegen, ActionKeybindRegistry.KeyF7, isCreativeMode: true), Is.True);
            reg.AllowDeveloperDebugHotkeys = true;
            Assert.That(reg.MatchesKey(GameActionId.DevDebugWorldRegen, ActionKeybindRegistry.KeyF7, isCreativeMode: false), Is.True);
        }

        [Test]
        public void ModalInputAndCursorStack_LifoOrder_PreventsCursorRelockAndInputLeak_ZeroGc()
        {
            var stack = new ModalInputAndCursorStack();
            Assert.That(stack.ShouldBlockGameplayMovementAndCombat, Is.False);
            Assert.That(stack.ShouldUnlockAndShowCursor, Is.False);

            // Open ModStudio, then PauseMenu on top, then pop PauseMenu via ESC -> cursor MUST stay unlocked!
            stack.PushOrPromote(ModalLayerId.ModStudio);
            stack.PushOrPromote(ModalLayerId.PauseMenu);
            Assert.That(stack.TopLayer, Is.EqualTo(ModalLayerId.PauseMenu));
            Assert.That(stack.ActiveCount, Is.EqualTo(2));

            ModalLayerId popped = stack.PopTopForEscapeKey();
            Assert.That(popped, Is.EqualTo(ModalLayerId.PauseMenu));
            Assert.That(stack.TopLayer, Is.EqualTo(ModalLayerId.ModStudio));
            Assert.That(stack.ShouldUnlockAndShowCursor, Is.True);
            Assert.That(stack.ShouldBlockGameplayMovementAndCombat, Is.True);

            // Architect overhead camera blocks FPS movement but does not force cursor unlock
            stack.ClearAllForGameplayStart();
            stack.PushOrPromote(ModalLayerId.ArchitectOverheadCamera);
            Assert.That(stack.ShouldBlockGameplayMovementAndCombat, Is.True);
            Assert.That(stack.ShouldUnlockAndShowCursor, Is.False);

            // Verify 0 B steady-state GC over 1000 push/pop cycles in NoInlining helper (prevents JIT hoisting NUnit EqualConstraint)
            stack.ClearAllForGameplayStart();
            long allocBytes = MeasureModalStackAllocBytes(stack);
            Assert.That(allocBytes, Is.EqualTo(0L));
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static long MeasureModalStackAllocBytes(ModalInputAndCursorStack stack)
        {
            for (int w = 0; w < 16; w++)
            {
                stack.PushOrPromote(ModalLayerId.InventoryOrChest);
                stack.PushOrPromote(ModalLayerId.PauseMenu);
                stack.PopTopForEscapeKey();
                stack.Remove(ModalLayerId.InventoryOrChest);
            }

            _ = GC.GetAllocatedBytesForCurrentThread();
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 1000; i++)
            {
                stack.PushOrPromote(ModalLayerId.InventoryOrChest);
                stack.PushOrPromote(ModalLayerId.PauseMenu);
                stack.PopTopForEscapeKey();
                stack.Remove(ModalLayerId.InventoryOrChest);
            }

            return GC.GetAllocatedBytesForCurrentThread() - before;
        }

        [Test]
        public void ServerBrowserViewModel_5000Servers_FilterAndSort_Under2ms_ZeroGc()
        {
            const int serverCount = 5000;
            var entries = new List<ServerBrowserEntry>(serverCount);
            string[] regions = { "TR-ME", "EU", "NA", "AS" };
            for (int i = 0; i < serverCount; i++)
            {
                entries.Add(new ServerBrowserEntry
                {
                    ServerId = "srv_" + i,
                    Name = (i % 7 == 0 ? "Anatolia Clan War #" : "Stratocraft World #") + i,
                    Address = "10.0." + ((i >> 8) & 0xFF) + "." + (i & 0xFF),
                    Port = 7777 + (i % 10),
                    Region = regions[i % regions.Length],
                    Category = i % 5 == 0 ? ServerBrowserTab.Official : ServerBrowserTab.Community,
                    PvpMode = (PvpRuleMode)(i % 4),
                    CurrentPlayers = (i * 13) % 200,
                    MaxPlayers = 200,
                    PingMs = 15 + ((i * 37) % 220),
                    WorldDay = 1 + (i % 90),
                    TagsCsv = i % 3 == 0 ? "clan,2x,siege" : "pve,vanilla",
                    HasPassword = (i % 11) == 0,
                    IsModded = (i % 9) == 0,
                    VersionCompatible = (i % 20) != 0,
                    RulesSummaryText = "2x Kaynak · Mod-1 · 12 Afet"
                });
            }

            var vm = new ServerBrowserViewModel(serverCount);
            vm.SetServers(entries);
            vm.ActiveTab = ServerBrowserTab.Community;
            vm.SearchText = "Anatolia";
            vm.RegionFilter = "TR-ME";
            vm.MaxPingMs = 150;
            vm.HideEmpty = true;
            vm.HideFull = true;
            vm.PasswordlessOnly = true;
            vm.SortColumn = ServerSortColumn.PingAsc;

            // Warmup JIT
            int warmCount = vm.ApplyFilterAndSortZeroAlloc();
            Assert.That(warmCount, Is.GreaterThan(0));

            long allocBefore = GC.GetAllocatedBytesForCurrentThread();
            long tsStart = Stopwatch.GetTimestamp();
            int count = vm.ApplyFilterAndSortZeroAlloc();
            long tsEnd = Stopwatch.GetTimestamp();
            long allocAfter = GC.GetAllocatedBytesForCurrentThread();
            double elapsedMs = (tsEnd - tsStart) * 1000.0 / Stopwatch.Frequency;

            Assert.That(count, Is.EqualTo(warmCount));
            Assert.That(allocAfter - allocBefore, Is.EqualTo(0L), "Steady-state filter+sort must allocate 0 bytes!");
            Assert.That(elapsedMs, Is.LessThan(2.0), "Filter+sort over 5,000 servers must complete under 2.0 ms");

            // Verify strict ascending ping sort order
            for (int i = 1; i < count; i++)
            {
                Assert.That(vm.GetFilteredEntry(i).PingMs, Is.GreaterThanOrEqualTo(vm.GetFilteredEntry(i - 1).PingMs));
            }

            // Direct IP:Port validator + Favorites/History JSON persistence + Mod SHA-256 check
            Assert.That(ServerBrowserViewModel.TryValidateDirectAddress("192.168.1.45:7779", 7777, out string h1, out int p1, out _), Is.True);
            Assert.That(h1, Is.EqualTo("192.168.1.45"));
            Assert.That(p1, Is.EqualTo(7779));
            Assert.That(ServerBrowserViewModel.TryValidateDirectAddress("[::1]:7780", 7777, out string h2, out int p2, out _), Is.True);
            Assert.That(h2, Is.EqualTo("::1"));
            Assert.That(p2, Is.EqualTo(7780));
            Assert.That(ServerBrowserViewModel.TryValidateDirectAddress("play.stratocraft.gg", 7777, out string h3, out int p3, out _), Is.True);
            Assert.That(h3, Is.EqualTo("play.stratocraft.gg"));
            Assert.That(p3, Is.EqualTo(7777));
            Assert.That(ServerBrowserViewModel.TryValidateDirectAddress("bad host:99999", 7777, out _, out _, out _), Is.False);

            string prefsFile = Path.Combine(_tempRoot, "browser_prefs.json");
            vm.ToggleFavorite("srv_14");
            vm.RecordHistory("srv_21");
            vm.SaveFavoritesAndHistory(prefsFile);

            var vmReloaded = new ServerBrowserViewModel(serverCount);
            vmReloaded.SetServers(entries);
            Assert.That(vmReloaded.LoadFavoritesAndHistory(prefsFile), Is.True);
            Assert.That(vmReloaded.IsFavorite("srv_14"), Is.True);

            var moddedServer = new ServerBrowserEntry { IsModded = true, RequiredModManifestSha256 = "ABC123" };
            Assert.That(vm.CheckModCompatibility(moddedServer, "ABC123", out _), Is.True);
            Assert.That(vm.CheckModCompatibility(moddedServer, "WRONG", out string modErr), Is.False);
            Assert.That(modErr, Does.Contain("NET-ERR-05"));
        }

        [Test]
        public void HostSessionViewModel_InviteCodeRoundTrip_AdminRoles_AndTimeScaleAuthority()
        {
            string code = HostSessionViewModel.EncodeInviteCode("192.168.10.24", 7788, 0x0ABC);
            Assert.That(code, Does.StartWith("STRT-"));
            Assert.That(HostSessionViewModel.TryDecodeInviteCode(code, out string ip, out int port, out ushort salt), Is.True);
            Assert.That(ip, Is.EqualTo("192.168.10.24"));
            Assert.That(port, Is.EqualTo(7788));
            Assert.That(salt, Is.EqualTo(0x0ABC));
            Assert.That(HostSessionViewModel.TryDecodeInviteCode("INVALID", out _, out _, out _), Is.False);

            var hostVm = new HostSessionViewModel("Kaan") { MaxPlayers = 24 };
            Assert.That(hostVm.HasHighPlayerCountHardwareWarning, Is.True);

            hostVm.ConnectedPlayers.Add(new ConnectedPlayerRosterEntry { PlayerUuid = "u-host", DisplayName = "Kaan", Role = SessionPlayerRole.Host });
            hostVm.ConnectedPlayers.Add(new ConnectedPlayerRosterEntry { PlayerUuid = "u-peer", DisplayName = "Ali", Role = SessionPlayerRole.Player });

            Assert.That(hostVm.SetPlayerRole("u-peer", SessionPlayerRole.Admin), Is.True);
            Assert.That(hostVm.AdminUuids, Contains.Item("u-peer"));
            Assert.That(hostVm.KickPlayer("u-host"), Is.False);
            Assert.That(hostVm.BanPlayer("u-peer"), Is.True);
            Assert.That(hostVm.BannedUuids, Contains.Item("u-peer"));
            Assert.That(hostVm.ConnectedPlayers.Count, Is.EqualTo(1));

            // TimeScale authority matches SpatialAoiAndSwarmNetSystem
            Assert.That(HostSessionViewModel.CanRoleModifyTimeScale(NetworkTopologyMode.RemoteClient, SessionPlayerRole.Player), Is.False);
            Assert.That(HostSessionViewModel.CanRoleModifyTimeScale(NetworkTopologyMode.HostLoopback, SessionPlayerRole.Host), Is.True);
            Assert.That(HostSessionViewModel.CanRoleModifyTimeScale(NetworkTopologyMode.DedicatedServer, SessionPlayerRole.Admin), Is.True);
        }

        [Test]
        public void GameplayToastFeed_FixedCapacityRingBuffer_DropsOldestAndExpiresCleanly()
        {
            var feed = new GameplayToastFeed();
            for (int i = 0; i < GameplayToastFeed.MaxVisibleToasts + 2; i++)
            {
                feed.Publish("Bildirim #" + i, durationSeconds: 2.0f, isWarning: i % 2 == 1);
            }

            Assert.That(feed.Count, Is.EqualTo(GameplayToastFeed.MaxVisibleToasts));
            Assert.That(feed.GetAt(0).Message, Is.EqualTo("Bildirim #2"));

            feed.Tick(1.0f);
            Assert.That(feed.Count, Is.EqualTo(GameplayToastFeed.MaxVisibleToasts));
            feed.Tick(1.5f);
            Assert.That(feed.Count, Is.EqualTo(0));
        }

        [Test]
        public void WorldRulesConfig_SeedTextDerivation_IsDeterministicAndParsesIntegers()
        {
            Assert.That(WorldRulesConfig.DeriveDeterministicSeed("14532026"), Is.EqualTo(14532026));
            int h1 = WorldRulesConfig.DeriveDeterministicSeed("AnatoliaSkyIsland");
            int h2 = WorldRulesConfig.DeriveDeterministicSeed("AnatoliaSkyIsland");
            int h3 = WorldRulesConfig.DeriveDeterministicSeed("DifferentSeedText");
            Assert.That(h1, Is.EqualTo(h2));
            Assert.That(h1, Is.Not.EqualTo(h3));
            Assert.That(h1, Is.GreaterThanOrEqualTo(0));
        }

        [Test]
        public void UserSettingsConfig_ActionKeybindRegistry_SyncRoundTripsThroughJson()
        {
            var reg = new ActionKeybindRegistry();
            const int KeyH = 104;
            Assert.That(reg.TrySetBinding(GameActionId.Backpack, KeyH, secondarySlot: false, forceSwapOnConflict: false, out _), Is.True);
            reg.AllowDeveloperDebugHotkeys = true;

            var settings = new UserSettingsConfig();
            reg.WriteToControlsSettings(settings.Controls);

            string json = settings.ToJson();
            Assert.That(UserSettingsConfig.TryFromJson(json, out UserSettingsConfig reloaded), Is.True);

            var regReloaded = new ActionKeybindRegistry();
            regReloaded.LoadFromControlsSettings(reloaded.Controls);

            Assert.That(regReloaded.MatchesKey(GameActionId.Backpack, KeyH), Is.True);
            Assert.That(regReloaded.MatchesKey(GameActionId.Backpack, ActionKeybindRegistry.KeyI), Is.False);
            Assert.That(regReloaded.AllowDeveloperDebugHotkeys, Is.True);
        }

        [Test]
        public void PlayerProfileSettings_DeterministicUuid_IsStableRfc4122V4Format()
        {
            string u1 = PlayerProfileSettings.GenerateDeterministicUuid("GezginUsta");
            string u2 = PlayerProfileSettings.GenerateDeterministicUuid("GezginUsta");
            string u3 = PlayerProfileSettings.GenerateDeterministicUuid("BaskaOyuncu");

            Assert.That(u1, Is.EqualTo(u2));
            Assert.That(u1, Is.Not.EqualTo(u3));
            Assert.That(Guid.TryParse(u1, out _), Is.True);
            Assert.That(u1.Length, Is.EqualTo(36));
        }

        [Test]
        public void DedicatedLauncherConfigViewModel_ExportsPortableAsciiScriptsAndEnvLoaderCompatibleDotEnv()
        {
            var vm = new DedicatedLauncherConfigViewModel();
            vm.Mutate(c =>
            {
                c.ServerName = "Klan Kuşatması TR-1";
                c.WorldSeed = 20261453;
                c.MaxPlayers = 200;
                c.NetcodePort = 7790;
                c.VoxelStreamPort = 7791;
                c.AdminApiKey = "secret-admin-key";
            });

            Assert.That(vm.LatestPreview.CliPreview, Does.Contain("-dedicatedServer -batchmode -nographics"));
            Assert.That(DedicatedLauncherConfigViewModel.MaskSecretForDisplay(vm.Config.AdminApiKey), Is.EqualTo("***"));

            string exportDir = Path.Combine(_tempRoot, "dedicated_pkg");
            vm.ExportPackage(exportDir);

            string envPath = Path.Combine(exportDir, ".env");
            string ps1Path = Path.Combine(exportDir, "start-dedicated.ps1");
            string jsonPath = Path.Combine(exportDir, "ServerConfig.json");

            Assert.That(File.Exists(envPath), Is.True);
            Assert.That(File.Exists(ps1Path), Is.True);
            Assert.That(File.Exists(jsonPath), Is.True);

            // Verify EnvLoader parses the exported .env into exact GameRuntimeOptions
            GameRuntimeOptions parsedOpts = EnvLoader.LoadOptions(envPath);
            Assert.That(parsedOpts.ServerMode, Is.EqualTo(ServerExecutionMode.DedicatedServer));
            Assert.That(parsedOpts.WorldSeed, Is.EqualTo(20261453));
            Assert.That(parsedOpts.MaxPlayers, Is.EqualTo(200));
            Assert.That(parsedOpts.NetcodePort, Is.EqualTo(7790));
            Assert.That(parsedOpts.VoxelStreamPort, Is.EqualTo(7791));

            // Verify start-dedicated.ps1 is pure ASCII and uses $PSScriptRoot (zero hardcoded absolute paths)
            string ps1Content = File.ReadAllText(ps1Path);
            Assert.That(ps1Content, Does.Contain("$PSScriptRoot"));
            Assert.That(ps1Content, Does.Not.Contain("D:\\"));
            Assert.That(ps1Content, Does.Not.Contain("C:\\"));
            for (int i = 0; i < ps1Content.Length; i++)
            {
                Assert.That((int)ps1Content[i], Is.LessThanOrEqualTo(127), "start-dedicated.ps1 must be pure ASCII!");
            }
        }

        [Test]
        public void MainMenuNavigationViewModel_StateMachine_Events_LiveWorldEsc_ReconnectBackoff_AndLocalization()
        {
            var nav = new MainMenuNavigationViewModel();
            Assert.That(nav.CurrentScreen, Is.EqualTo(MenuScreenState.MainMenu));
            Assert.That(nav.ModalStack.TopLayer, Is.EqualTo(ModalLayerId.MainMenu));

            int spStarted = 0, hosted = 0, joined = 0, dedicated = 0, applied = 0, resumed = 0, saved = 0, returned = 0, quit = 0;
            nav.OnStartSingleplayerWorld += _ => spStarted++;
            nav.OnHostListenServer += _ => hosted++;
            nav.OnJoinServer += _ => joined++;
            nav.OnLaunchDedicatedServer += _ => dedicated++;
            nav.OnApplyUserSettings += _ => applied++;
            nav.OnResumeGame += () => resumed++;
            nav.OnSaveGame += () => saved++;
            nav.OnReturnToMainMenu += () => returned++;
            nav.OnQuitGame += () => quit++;

            nav.NavigateTo(MenuScreenState.Settings);
            Assert.That(nav.CurrentScreen, Is.EqualTo(MenuScreenState.Settings));
            nav.HandleEscapeKey();
            Assert.That(nav.CurrentScreen, Is.EqualTo(MenuScreenState.MainMenu));

            // Start SP -> Complete Loading -> InGame -> ESC Pause -> Resume -> Save -> Return
            var mgr = new WorldSaveSlotManager(Path.Combine(_tempRoot, "nav_saves"));
            WorldSlotEntry slot = mgr.CreateWorld("Deneme Adası", WorldRulesPresets.CreatePreset(WorldPresetKind.Standart));
            nav.RefreshContinueTarget(mgr.ListWorlds());
            Assert.That(nav.HasContinueTarget, Is.True);

            nav.StartSingleplayerWorld(slot);
            Assert.That(spStarted, Is.EqualTo(1));
            Assert.That(nav.CurrentScreen, Is.EqualTo(MenuScreenState.Loading));
            nav.UpdateLoadingProgress(3, 0.65f);
            Assert.That(nav.LoadingPhaseIndex, Is.EqualTo(3));

            nav.CompleteLoadingEnterInGame();
            Assert.That(nav.CurrentScreen, Is.EqualTo(MenuScreenState.InGame));
            Assert.That(nav.ModalStack.ActiveCount, Is.EqualTo(0));

            nav.HandleEscapeKey();
            Assert.That(nav.CurrentScreen, Is.EqualTo(MenuScreenState.EscPause));
            nav.RequestSaveGame();
            Assert.That(saved, Is.EqualTo(1));
            Assert.That(nav.ToastFeed.Count, Is.GreaterThan(0));
            nav.HandleEscapeKey();
            Assert.That(nav.CurrentScreen, Is.EqualTo(MenuScreenState.InGame));
            Assert.That(resumed, Is.EqualTo(1));

            // Multiplayer ESC NEVER pauses world even if SP pause toggle is enabled
            UserSettingsConfig mpSettings = nav.UserSettings.Clone();
            mpSettings.GameplayAndHud.SingleplayerEscPausesWorld = true;
            nav.ApplyUserSettings(mpSettings);
            Assert.That(applied, Is.EqualTo(1));

            nav.HostListenServer(new HostSessionRequest { RoomName = "Test", InviteCode = "STRT-0000-0000-0000" });
            Assert.That(hosted, Is.EqualTo(1));
            nav.CompleteLoadingEnterInGame();
            nav.OpenPauseMenu();
            Assert.That(nav.ShouldPauseSimulationTimeOnEsc(), Is.False);

            // Reconnect exponential backoff 2s -> 4s -> 8s -> stop
            nav.ShowReconnectOrErrorDialog(StratocraftErrorCode.NetErr07ConnectionLost, "Host closed");
            Assert.That(nav.CurrentScreen, Is.EqualTo(MenuScreenState.ReconnectDialog));
            Assert.That(nav.TryAdvanceReconnectAttempt(out int d1), Is.True);
            Assert.That(d1, Is.EqualTo(2));
            Assert.That(nav.TryAdvanceReconnectAttempt(out int d2), Is.True);
            Assert.That(d2, Is.EqualTo(4));
            Assert.That(nav.TryAdvanceReconnectAttempt(out int d3), Is.True);
            Assert.That(d3, Is.EqualTo(8));
            Assert.That(nav.TryAdvanceReconnectAttempt(out _), Is.False);

            nav.JoinServer(new JoinServerRequest { HostAddress = "127.0.0.1", Port = 7777 });
            nav.LaunchDedicatedServer(new DedicatedLauncherConfig());
            nav.ReturnToMainMenu();
            nav.RequestQuitGame();

            Assert.That(joined, Is.EqualTo(1));
            Assert.That(dedicated, Is.EqualTo(1));
            Assert.That(returned, Is.EqualTo(1));
            Assert.That(quit, Is.EqualTo(1));

            // All NET-ERR-01..07 and SAVE-ERR-01 localized in both TR and EN
            StratocraftErrorCode[] allErrors =
            {
                StratocraftErrorCode.NetErr01Timeout,
                StratocraftErrorCode.NetErr02ServerFull,
                StratocraftErrorCode.NetErr03InvalidPassword,
                StratocraftErrorCode.NetErr04VersionMismatch,
                StratocraftErrorCode.NetErr05ModHashMismatch,
                StratocraftErrorCode.NetErr06KickedOrBanned,
                StratocraftErrorCode.NetErr07ConnectionLost,
                StratocraftErrorCode.SaveErr01CorruptedSchema
            };

            foreach (StratocraftErrorCode errCode in allErrors)
            {
                Assert.That(LocalizationTableTrEn.GetErrorCodeTag(errCode), Is.Not.Empty);
                Assert.That(LocalizationTableTrEn.GetErrorTitle(errCode, "TR"), Is.Not.Empty);
                Assert.That(LocalizationTableTrEn.GetErrorTitle(errCode, "EN"), Is.Not.Empty);
                Assert.That(LocalizationTableTrEn.GetErrorDescription(errCode, "TR"), Is.Not.Empty);
            }
        }

        [Test]
        public void MainMenuWiringBridge_AppliesWorldRulesAndUserSettingsToStage1GameSettings_PreservingPeacefulZeroAggro()
        {
            var rules = new WorldRulesConfig
            {
                WorldDisplayName = "Kuzey Adasi",
                WorldSeed = 778899,
                CombatDifficultySubPreset = 0,
                CreatureAggressionMultiplier = 0.0f,
                CreatureHealthMultiplier = 0.65f,
                CreatureDamageMultiplier = 0.0f,
                CalorieDrainMultiplier = 0.45f,
                ThirstDrainMultiplier = 0.55f,
                CarryWeightCapacityMultiplier = 2.5f,
                EncumbranceEnabled = false,
                StructuralCollapseMode = CollapseRuleMode.Kapali,
                MortarAndConcreteCuringMultiplier = 2.0f,
                BloodMoonIntervalDays = 7,
                GlobalDisasterFrequencyMultiplier = 0.5f,
                StartingHp = 180
            };

            StratocraftMainMenuWiringHelpers.ApplyWorldRulesToGameSettings(rules);
            Assert.That(Stage1GameSettings.CreatureAggressionMultiplier, Is.EqualTo(0.0f).Within(0.0001f));
            Assert.That(Stage1GameSettings.DifficultyPreset, Is.EqualTo(0));
            Assert.That(Stage1GameSettings.CalorieDrainMultiplier, Is.EqualTo(0.45f).Within(0.001f));
            Assert.That(Stage1GameSettings.ThirstDrainMultiplier, Is.EqualTo(0.55f).Within(0.001f));
            Assert.That(Stage1GameSettings.CarryWeightCapacityMultiplier, Is.EqualTo(2.5f).Within(0.001f));
            Assert.That(Stage1GameSettings.EncumbranceEnabled, Is.False);
            Assert.That(Stage1GameSettings.StructuralCollapseEnabled, Is.False);
            Assert.That(Stage1GameSettings.MortarAndConcreteCuringMultiplier, Is.EqualTo(2.0f).Within(0.001f));
            Assert.That(Stage1GameSettings.BloodMoonIntervalDays, Is.EqualTo(7));
            Assert.That(Stage1GameSettings.StartingHp, Is.EqualTo(180));

            var userCfg = new UserSettingsConfig();
            userCfg.GraphicsAndPerformance.CameraFieldOfView = 92.0f;
            userCfg.GraphicsAndPerformance.RenderDistanceChunks = 12;
            userCfg.GraphicsAndPerformance.EnableViewConeChunkStreaming = true;
            userCfg.GraphicsAndPerformance.EnableDistantHorizonLod = false;
            userCfg.Audio.MasterVolume = 0.62f;
            userCfg.Controls.MouseSensitivity = 1.75f;
            userCfg.Controls.InvertMouseY = true;
            userCfg.GameplayAndHud.HudScalePercent = 115;

            StratocraftMainMenuWiringHelpers.ApplyUserSettingsToGameSettings(userCfg);
            Assert.That(Stage1GameSettings.CameraFieldOfView, Is.EqualTo(92.0f).Within(0.001f));
            Assert.That(Stage1GameSettings.RenderDistanceChunks, Is.EqualTo(12));
            Assert.That(Stage1GameSettings.EnableViewConeChunkStreaming, Is.True);
            Assert.That(Stage1GameSettings.EnableDistantHorizonLod, Is.False);
            Assert.That(Stage1GameSettings.MasterVolume, Is.EqualTo(0.62f).Within(0.001f));
            Assert.That(Stage1GameSettings.MouseSensitivity, Is.EqualTo(1.75f).Within(0.001f));
            Assert.That(Stage1GameSettings.InvertMouseY, Is.True);
            Assert.That(Stage1GameSettings.HudScalePercent, Is.EqualTo(115));

            // Restore neutral defaults so other test fixtures see clean static settings
            StratocraftMainMenuWiringHelpers.ApplyWorldRulesToGameSettings(new WorldRulesConfig());
            StratocraftMainMenuWiringHelpers.ApplyUserSettingsToGameSettings(new UserSettingsConfig());
        }

        [Test]
        public void MainMenuWiringBridge_MapsAllNetErrorsAndResolvesBothInviteCodeFormatsAndDirectEndpoints()
        {
            Assert.That(StratocraftMainMenuWiringHelpers.MapNetErrorToUiError(NetErrorCode.Timeout), Is.EqualTo(StratocraftErrorCode.NetErr01Timeout));
            Assert.That(StratocraftMainMenuWiringHelpers.MapNetErrorToUiError(NetErrorCode.ServerFull), Is.EqualTo(StratocraftErrorCode.NetErr02ServerFull));
            Assert.That(StratocraftMainMenuWiringHelpers.MapNetErrorToUiError(NetErrorCode.WrongPassword), Is.EqualTo(StratocraftErrorCode.NetErr03InvalidPassword));
            Assert.That(StratocraftMainMenuWiringHelpers.MapNetErrorToUiError(NetErrorCode.VersionMismatch), Is.EqualTo(StratocraftErrorCode.NetErr04VersionMismatch));
            Assert.That(StratocraftMainMenuWiringHelpers.MapNetErrorToUiError(NetErrorCode.ModHashMismatch), Is.EqualTo(StratocraftErrorCode.NetErr05ModHashMismatch));
            Assert.That(StratocraftMainMenuWiringHelpers.MapNetErrorToUiError(NetErrorCode.KickedOrBanned), Is.EqualTo(StratocraftErrorCode.NetErr06KickedOrBanned));
            Assert.That(StratocraftMainMenuWiringHelpers.MapNetErrorToUiError(NetErrorCode.ConnectionLost), Is.EqualTo(StratocraftErrorCode.NetErr07ConnectionLost));

            // Format 1: InviteCodeCodec compact STRT-XXXX-XXXX
            NetworkEndpoint orig = NetworkEndpoint.LocalhostIPv4(19876);
            string compactCode = InviteCodeCodec.Encode(in orig, 0x1234);
            Assert.That(
                StratocraftMainMenuWiringHelpers.TryResolveJoinEndpoint(new JoinServerRequest { InviteCode = compactCode }, 7777, out NetworkEndpoint ep1, out _),
                Is.True);
            Assert.That(ep1, Is.EqualTo(orig));

            // Format 2: HostSessionViewModel STRT-XXXX-XXXX-XXXX
            string vmCode = HostSessionViewModel.EncodeInviteCode("127.0.0.1", 19877, 0x0555);
            Assert.That(
                StratocraftMainMenuWiringHelpers.TryResolveJoinEndpoint(new JoinServerRequest { InviteCode = vmCode }, 7777, out NetworkEndpoint ep2, out _),
                Is.True);
            Assert.That(ep2, Is.EqualTo(NetworkEndpoint.LocalhostIPv4(19877)));

            // Format 3: Direct IP:Port
            Assert.That(
                StratocraftMainMenuWiringHelpers.TryResolveJoinEndpoint(new JoinServerRequest { HostAddress = "127.0.0.1", Port = 7799 }, 7777, out NetworkEndpoint ep3, out _),
                Is.True);
            Assert.That(ep3, Is.EqualTo(NetworkEndpoint.LocalhostIPv4(7799)));

            // ServerConfig builders from HostSessionRequest and DedicatedLauncherConfig
            var hostReq = new HostSessionRequest { RoomName = "Oda1", NetcodePort = 7780, MaxPlayers = 12, Password = "secret", Visibility = RoomVisibilityMode.LanOnly };
            WorldServerConfig hostCfg = StratocraftMainMenuWiringHelpers.BuildServerConfigFromHostRequest(hostReq, "HostA");
            Assert.That(hostCfg.ServerName, Is.EqualTo("Oda1"));
            Assert.That(hostCfg.NetcodePort, Is.EqualTo(7780));
            Assert.That(hostCfg.HasPassword, Is.True);
            Assert.That(hostCfg.Visibility, Is.EqualTo(ServerVisibilityMode.LanOnly));

            var dedCfg = new DedicatedLauncherConfig { ServerName = "Dedi1", NetcodePort = 7790, MaxPlayers = 250 };
            WorldServerConfig srvCfg = StratocraftMainMenuWiringHelpers.BuildServerConfigFromDedicatedConfig(dedCfg);
            Assert.That(srvCfg.IsDedicatedServer, Is.True);
            Assert.That(srvCfg.MaxPlayers, Is.EqualTo(250));
            Assert.That(srvCfg.NetcodePort, Is.EqualTo(7790));
        }

        [Test]
        public void MainMenuModalFlag_BlocksMovementHudHotkeysAndUnlocksCursor()
        {
            const ActiveModalFlags flag = ActiveModalFlags.MainMenuOrUiToolkit;
            Assert.That(Stage1ModalInputPolicy.NeedsUnlockedCursor(flag), Is.True);
            Assert.That(Stage1ModalInputPolicy.BlocksPlayerMovement(flag), Is.True);
            Assert.That(Stage1ModalInputPolicy.BlocksWorldHudOverlay(flag), Is.True);
            Assert.That(Stage1ModalInputPolicy.BlocksConsumablesAndHotkeys(flag), Is.True);
            Assert.That(Stage1ModalInputPolicy.BlocksGlobalHudHotkeys(flag), Is.True);
            Assert.That(Stage1ModalInputPolicy.ShouldRelockCursorOnLeftClick(flag), Is.False);
        }

        [Test]
        public void RadialWheelFlag_BlocksMovement_ButExcludedMaskAllowsWheelTriggerToStayOpen()
        {
            const ActiveModalFlags wheelFlag = ActiveModalFlags.RadialWheel;
            Assert.That(Stage1ModalInputPolicy.BlocksPlayerMovement(wheelFlag), Is.True);
            Assert.That(Stage1ModalInputPolicy.BlocksPlayerMovement(wheelFlag & ~ActiveModalFlags.RadialWheel), Is.False);
            Assert.That(
                Stage1ModalInputPolicy.BlocksPlayerMovement((ActiveModalFlags.RadialWheel | ActiveModalFlags.EscapeMenu) & ~ActiveModalFlags.RadialWheel),
                Is.True);
        }

        [Test]
        public void HostSessionViewModel_TryDecodeInviteCode_SupportsCompact8CharLoopbackAndLanCodes()
        {
            string loopbackCode = InviteCodeCodec.Encode(NetworkEndpoint.LocalhostIPv4(7777), 0x1234);
            Assert.That(HostSessionViewModel.TryDecodeInviteCode(loopbackCode, out string ip1, out int port1, out ushort salt1), Is.True);
            Assert.That(ip1, Is.EqualTo("127.0.0.1"));
            Assert.That(port1, Is.EqualTo(7777));
            Assert.That(salt1, Is.EqualTo(0x1234));

            string lanCode = InviteCodeCodec.Encode(NetworkEndpoint.FromIPv4(192, 168, 1, 42, 7778), 0x02);
            Assert.That(HostSessionViewModel.TryDecodeInviteCode(lanCode, out string ip2, out int port2, out _), Is.True);
            Assert.That(ip2, Is.EqualTo("192.168.1.42"));
            Assert.That(port2, Is.EqualTo(7778));
        }
    }
}
