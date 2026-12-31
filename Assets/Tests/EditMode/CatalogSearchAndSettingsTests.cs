#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using NUnit.Framework;
using Stratocraft.Character;
using Stratocraft.Contracts.Items;
using Stratocraft.Inventory.Systems;
using Stratocraft.Items;
using Stratocraft.UI.Config;
using Stratocraft.UI.Search;

namespace Stratocraft.Tests.EditMode
{
    /// <summary>
    /// Faz 3 (DOK4 §6): Ortak 0-GC CatalogSearchFilter / CatalogSearchBarDrawer +
    /// [B]/[Tab] Turkce-ASCII katalog aramasi + tek UserSettingsConfig JSON (UnifiedSettingsStore) testleri.
    /// </summary>
    [TestFixture]
    public sealed class CatalogSearchAndSettingsTests
    {
        private string _tempDir = string.Empty;

        [SetUp]
        public void SetUp()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "stratocraft_f3_ui_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempDir);
        }

        [TearDown]
        public void TearDown()
        {
            UnifiedSettingsStore.Shared.ResetForTests();
            if (!string.IsNullOrEmpty(_tempDir) && Directory.Exists(_tempDir))
            {
                try { Directory.Delete(_tempDir, recursive: true); } catch { /* ignore */ }
            }
        }

        [Test]
        public void CatalogSearchFilter_NormalizesTurkishAndAscii_CaseInsensitively()
        {
            Span<char> buf = stackalloc char[128];
            int len = CatalogSearchFilter.NormalizeTurkishAsciiToBuffer(
                "  ĞÜŞİÖÇ ğüşiöç Iı Kıreç Fırını  ".AsSpan(),
                buf);
            string normalized = new string(buf.Slice(0, len));
            Assert.That(normalized, Is.EqualTo("gusioc gusioc ii kirec firini"));

            CatalogSearchEntry[] entries =
            {
                new(0, CatalogSearchFilter.NormalizeTurkishAsciiString("Sönmemiş Kireç Kovası QuicklimePowder")),
                new(1, CatalogSearchFilter.NormalizeTurkishAsciiString("Ağır Yıkım Balyozu ToolSledgehammer")),
                new(2, CatalogSearchFilter.NormalizeTurkishAsciiString("Kireç Tuğla Çimento Fırını MasonryKiln")),
                new(3, CatalogSearchFilter.NormalizeTurkishAsciiString("Taş Şömine ve Odun Rafı StoneFireplace"))
            };

            var filter = new CatalogSearchFilter(16);

            Assert.That(filter.Filter(entries, "şömine"), Is.EqualTo(1));
            Assert.That(filter.GetMatchedIndex(0), Is.EqualTo(3));

            Assert.That(filter.Filter(entries, "SÖMİNE"), Is.EqualTo(1));
            Assert.That(filter.Filter(entries, "SOMİNE"), Is.EqualTo(1));
            Assert.That(filter.Filter(entries, "ŞÖMİNE"), Is.EqualTo(1));
            Assert.That(filter.Filter(entries, "somine"), Is.EqualTo(1));
            Assert.That(filter.Filter(entries, "olmayan_kelime"), Is.EqualTo(0));
            Assert.That(filter.Filter(entries, "kirec firini"), Is.EqualTo(1));
            Assert.That(filter.GetMatchedIndex(0), Is.EqualTo(2));

            Assert.That(filter.Filter(entries, "SONMEMIS KIREC"), Is.EqualTo(1));
            Assert.That(filter.GetMatchedIndex(0), Is.EqualTo(0));

            Assert.That(filter.Filter(entries, "Sledgehammer"), Is.EqualTo(1));
            Assert.That(filter.GetMatchedIndex(0), Is.EqualTo(1));
        }

        [Test]
        public void CatalogSearchFilter_AndDrawerCountCache_AllocateZeroBytes_OnSteadyStateAndFilter()
        {
            var entries = BuildMasterCreativeSearchEntries();
            var filter = new CatalogSearchFilter(entries.Length);
            var drawer = new CatalogSearchBarDrawer();

            // JIT isinma
            int warm1 = filter.Filter(entries, "firin", -1);
            int warm2 = filter.Filter(entries, "kirec", -1);
            string c1 = drawer.GetOrFormatCountText(warm1, entries.Length);
            string c2 = drawer.GetOrFormatCountText(warm2, entries.Length);
            Assert.That(warm1, Is.GreaterThan(0));
            Assert.That(warm2, Is.GreaterThan(0));
            Assert.That(c1, Does.Contain("/"));
            Assert.That(c2, Does.Contain("/"));

            long cachedHitAlloc = MeasureFilterAllocBytes(filter, entries, "kirec", entries.Length, drawer, warm2);
            Assert.That(cachedHitAlloc, Is.EqualTo(0L),
                "Ayni sorgu + kategori onbelleginde ve sonuc sayacinda 0 B GC Alloc zorunludur!");

            long alternatingAlloc = MeasureAlternatingFilterAllocBytes(filter, entries, "firin", "kirec");
            Assert.That(alternatingAlloc, Is.EqualTo(0L),
                "Degisen sorgularda sabit char[128] tamponu sayesinde 0 B GC Alloc zorunludur!");
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static long MeasureFilterAllocBytes(
            CatalogSearchFilter filter,
            CatalogSearchEntry[] entries,
            string query,
            int totalCount,
            CatalogSearchBarDrawer drawer,
            int matchedCount)
        {
            _ = GC.GetAllocatedBytesForCurrentThread();
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 500; i++)
            {
                _ = filter.Filter(entries, query, -1);
                _ = drawer.GetOrFormatCountText(matchedCount, totalCount);
            }
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static long MeasureAlternatingFilterAllocBytes(
            CatalogSearchFilter filter,
            CatalogSearchEntry[] entries,
            string q1,
            string q2)
        {
            _ = GC.GetAllocatedBytesForCurrentThread();
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 100; i++)
            {
                _ = filter.Filter(entries, (i & 1) == 0 ? q1 : q2, -1);
            }
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }

        [Test]
        public void CreativeCatalogAndRecipeBook_FindRequiredTerms_AcrossAllEntries()
        {
            CatalogSearchEntry[] creativeEntries = BuildMasterCreativeSearchEntries();
            var filter = new CatalogSearchFilter(creativeEntries.Length);

            Assert.That(filter.Filter(creativeEntries, "QuicklimePowder"), Is.GreaterThanOrEqualTo(1));
            Assert.That(filter.Filter(creativeEntries, "ClampKiln"), Is.GreaterThanOrEqualTo(1));
            Assert.That(filter.Filter(creativeEntries, "Sledgehammer"), Is.GreaterThanOrEqualTo(1));
            Assert.That(filter.Filter(creativeEntries, "Fire"), Is.GreaterThanOrEqualTo(1));
            Assert.That(filter.Filter(creativeEntries, "Firin"), Is.GreaterThanOrEqualTo(1));

            // [B] Tarif kitabi Tum Girisler (SurvivalRecipeBookCatalog.AllEntries) uzerinden Turkce/ASCII arama
            ReadOnlySpan<SurvivalRecipeBookEntry> bookAll = SurvivalRecipeBookCatalog.AllEntries;
            var bookSearchEntries = new CatalogSearchEntry[bookAll.Length];
            for (int i = 0; i < bookAll.Length; i++)
            {
                ref readonly SurvivalRecipeBookEntry e = ref bookAll[i];
                string hay = CatalogSearchFilter.NormalizeTurkishAsciiString(
                    $"{e.Title} {e.CategoryBadge} {e.IngredientsOrSource} {e.ToolOrKeybind} {e.StepByStepGuide} {e.Id}");
                bookSearchEntries[i] = new CatalogSearchEntry(i, hay, (byte)e.Tab);
            }

            var bookFilter = new CatalogSearchFilter(bookSearchEntries.Length);
            Assert.That(bookFilter.Filter(bookSearchEntries, "kirec"), Is.GreaterThanOrEqualTo(1));
            Assert.That(bookFilter.Filter(bookSearchEntries, "çimento"), Is.GreaterThanOrEqualTo(1));
            Assert.That(bookFilter.Filter(bookSearchEntries, "cimento"), Is.GreaterThanOrEqualTo(1));
            Assert.That(bookFilter.Filter(bookSearchEntries, "MasonryKiln"), Is.GreaterThanOrEqualTo(1));
        }

        [Test]
        public void UnifiedSettingsStore_AndStage1GameSettings_RoundTripThroughSingleJsonStore()
        {
            string settingsPath = Path.Combine(_tempDir, UserSettingsConfig.DefaultFileName);
            UnifiedSettingsStore.Shared.ResetForTests();

            UserSettingsConfig initial = UnifiedSettingsStore.Shared.Initialize(
                settingsPath,
                out bool wasCorrupted,
                runLegacyMigration: false);
            Assert.That(wasCorrupted, Is.False);
            Assert.That(initial.GameplayAndHud.EnableEnvironmentalEffects, Is.True);

            // Stage1GameSettings degisikliklerini tek JSON deposuna kaydet
            Stage1GameSettings.MouseSensitivity = 2.15f;
            Stage1GameSettings.InvertMouseY = true;
            Stage1GameSettings.CameraFieldOfView = 96.0f;
            Stage1GameSettings.RenderDistanceChunks = 13;
            Stage1GameSettings.MasterVolume = 0.44f;
            Stage1GameSettings.EnableEnvironmentalEffects = false;
            Stage1GameSettings.ShowHudFeedbackToasts = false;
            Stage1GameSettings.InteractionPromptMode = 1;
            Stage1GameSettings.InteractionPromptCategoryMask = 0x25; // bit 0, 2, 5
            Stage1GameSettings.DifficultyPreset = 5;
            Stage1GameSettings.CreatureAggressionMultiplier = 0.35f;
            Stage1GameSettings.CreatureHealthMultiplier = 1.75f;
            Stage1GameSettings.CreatureDamageMultiplier = 1.25f;
            Stage1GameSettings.PlayerCombatDamageMultiplier = 2.50f;
            Stage1GameSettings.MiningSpeedMultiplier = 1.80f;
            Stage1GameSettings.TimeScaleMultiplier = 60.0f;
            Stage1GameSettings.EnableViewConeChunkStreaming = true;
            Stage1GameSettings.SaveToPrefs();

            Assert.That(File.Exists(settingsPath), Is.True);

            // Yeni bir UnifiedSettingsStore ornegiyle diskten geri yukle ve birebir dogrula
            var freshStore = new UnifiedSettingsStore();
            UserSettingsConfig reloaded = freshStore.Initialize(
                settingsPath,
                out bool reloadCorrupted,
                runLegacyMigration: false);

            Assert.That(reloadCorrupted, Is.False);
            Assert.That(reloaded.Controls.MouseSensitivity, Is.EqualTo(2.15f).Within(1e-4f));
            Assert.That(reloaded.Controls.InvertMouseY, Is.True);
            Assert.That(reloaded.GraphicsAndPerformance.CameraFieldOfView, Is.EqualTo(96.0f).Within(1e-4f));
            Assert.That(reloaded.GraphicsAndPerformance.RenderDistanceChunks, Is.EqualTo(13));
            Assert.That(reloaded.GraphicsAndPerformance.EnableViewConeChunkStreaming, Is.True);
            Assert.That(reloaded.Audio.MasterVolume, Is.EqualTo(0.44f).Within(1e-4f));
            Assert.That(reloaded.GameplayAndHud.EnableEnvironmentalEffects, Is.False);
            Assert.That(reloaded.GameplayAndHud.EnableFeedbackToasts, Is.False);
            Assert.That(reloaded.GameplayAndHud.InteractionPromptMode, Is.EqualTo(WorldInteractionPromptMode.OnlyWhenF3Open));
            Assert.That(reloaded.GameplayAndHud.ComputePromptCategoryMask(), Is.EqualTo((byte)0x25));
            Assert.That(reloaded.GameplayAndHud.DifficultyPreset, Is.EqualTo(5));
            Assert.That(reloaded.GameplayAndHud.CreatureAggressionMultiplier, Is.EqualTo(0.35f).Within(1e-4f));
            Assert.That(reloaded.GameplayAndHud.CreatureHealthMultiplier, Is.EqualTo(1.75f).Within(1e-4f));
            Assert.That(reloaded.GameplayAndHud.CreatureDamageMultiplier, Is.EqualTo(1.25f).Within(1e-4f));
            Assert.That(reloaded.GameplayAndHud.PlayerCombatDamageMultiplier, Is.EqualTo(2.50f).Within(1e-4f));
            Assert.That(reloaded.GameplayAndHud.MiningSpeedMultiplier, Is.EqualTo(1.80f).Within(1e-4f));
            Assert.That(reloaded.GameplayAndHud.TimeScaleMultiplier, Is.EqualTo(60.0f).Within(1e-4f));

            // Varsayilanlari temizle ki diger testler kirlenmesin
            Stage1GameSettings.ResetMultipliersToDefault();
            StratocraftMainMenuWiringHelpers.ApplyUserSettingsToGameSettings(new UserSettingsConfig());
        }

        private static CatalogSearchEntry[] BuildMasterCreativeSearchEntries()
        {
            CreativeCatalogTab[] tabs =
            {
                CreativeCatalogTab.Blocks,
                CreativeCatalogTab.ToolsAndWeapons,
                CreativeCatalogTab.ArmorAndClothing,
                CreativeCatalogTab.PotionsAndScrolls,
                CreativeCatalogTab.NatureAndMetallurgy,
                CreativeCatalogTab.ArchitectureAndMachinery
            };

            var list = new List<CatalogSearchEntry>(256);
            for (int t = 0; t < tabs.Length; t++)
            {
                (InventoryItemKind Kind, byte SubId)[] arr = MasterItemRegistry.GetCreativeTabEntries(tabs[t]);
                for (int i = 0; i < arr.Length; i++)
                {
                    ref readonly MasterItemDefinition def = ref MasterItemRegistry.Get(arr[i].Kind);
                    string hay = CatalogSearchFilter.NormalizeTurkishAsciiString(
                        $"{def.CanonicalKey} {def.DisplayNameTr} {def.DisplayNameEn} {def.ShortBadgeLabel} {def.SearchTags} {def.UsageHintTr}");
                    list.Add(new CatalogSearchEntry(list.Count, hay, (byte)t));
                }
            }
            return list.ToArray();
        }
    }
}
