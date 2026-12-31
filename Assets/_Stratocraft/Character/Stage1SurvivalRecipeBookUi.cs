#nullable enable
using System;
using System.Collections.Generic;
using Stratocraft.Contracts.Items;
using Stratocraft.Contracts.Stations;
using Stratocraft.Core.Modding;
using Stratocraft.Inventory.Systems;
using Stratocraft.Physics.Materials;
using Stratocraft.Physics.RigidTimber;
using Stratocraft.UI.Search;

#if UNITY_5_3_OR_NEWER
using Input = Stratocraft.Character.StratocraftDualInput;
using UnityEngine;
#endif

namespace Stratocraft.Character
{
    /// <summary>
    /// Paket 2 [B] Hayatta Kalma Tarif ve Malzeme Rehber Kitabi — Fiziksel Acik Iki Sayfali Deri Kitap IMGUI Arayuzu.
    /// Tum GUIStyle, GUIContent ve Color nesneleri EnsureStyles() icinde tek sefer onbelleklenir;
    /// DrawOnGui icinde GUI.color daima Color.white tutulur ve tum dikdortgenler DrawSolidRect ile cizilerek
    /// kare basina 0 B GC tahsisi ve tam okunabilir yuksek kontrastli tipografi saglanir.
    /// </summary>
    public sealed class Stage1SurvivalRecipeBookUi
    {
        public const int EntriesPerPage = 2;
        public const int EntriesPerSpread = EntriesPerPage * 2;
        private const int MaxCachedPageNumbers = 64;

        public bool IsOpen { get; private set; }
        public int HubTabIndex { get; private set; }
        public int SelectedTabIndex { get; private set; }
        public int ActiveTabIndex => SelectedTabIndex;
        public int CurrentSpreadIndex { get; private set; }
        public ModRegistry? ActiveModRegistry { get; set; }

        /// <summary>
        /// Faz U5 (DOK1 §6.1 / KN-17): Yalnizca [F4] Yaratici Modda Sekme 5 hizli test spawner'i acilir.
        /// Survival modunda [B] kitabi sihirli tek-tik istasyon/ekipman uretmez; yalnizca fiziksel tezgah &amp; santiye rehberidir.
        /// </summary>
        public bool IsCreativeMode { get; set; }

        public static bool AllowsTab5DirectMagicCraft(bool isCreativeMode) => isCreativeMode;

        public static string ResolvePhysicalAssemblyStationGuideForItem(int canonicalItemKindId) => canonicalItemKindId switch
        {
            CanonicalInventoryItemIds.BrickHod or
            CanonicalInventoryItemIds.StrawShippingCrate or
            CanonicalInventoryItemIds.SiteTarpaulinShed or
            CanonicalInventoryItemIds.WaterwheelAssembly or
            CanonicalInventoryItemIds.TimberFormworkBoard or
            CanonicalInventoryItemIds.WoodenFormworkMallet or
            CanonicalInventoryItemIds.TimberWedgeShoringProp =>
                "Marangozluk Montaj Tezgâhı (CarpentryAssemblyBench)",

            CanonicalInventoryItemIds.IronScrewJackProp or
            CanonicalInventoryItemIds.ContinuousPaddleMixer or
            CanonicalInventoryItemIds.SiteBrazier or
            CanonicalInventoryItemIds.HaulerCarryHook or
            CanonicalInventoryItemIds.LogAndSteelCart or
            CanonicalInventoryItemIds.IronTampingRod or
            CanonicalInventoryItemIds.BlacksmithBoxSpannerAndDriftPin or
            CanonicalInventoryItemIds.QuarryFeatherAndWedges =>
                "Demirci & Kaynak Tezgâhı (BlacksmithWeldingBench)",

            CanonicalInventoryItemIds.HandQuernStone or
            CanonicalInventoryItemIds.ConcreteMixingTrough or
            CanonicalInventoryItemIds.MortarSlakingTrough or
            CanonicalInventoryItemIds.MechanicalAutoBellows =>
                "Yerinde Şablon Montajı (On-Site Blueprint Assembly)",

            _ => "Marangozluk / Demirci Tezgâhı veya Yerinde Fiziksel Şablon"
        };

        public int GetRegisteredModRecipeCount()
        {
            return (ActiveModRegistry ?? ModRegistry.Shared).RecipeCount;
        }

        public void SelectHubTab(int hubTabIndex)
        {
            HubTabIndex = Math.Clamp(hubTabIndex, 0, 4);
        }

        public void OpenHub(int hubTabIndex)
        {
            int clamped = Math.Clamp(hubTabIndex, 0, 4);
            if (IsOpen && HubTabIndex == clamped)
            {
                Close(restoreCursorLock: true);
                return;
            }
            HubTabIndex = clamped;
            Open();
        }

        public void OpenAtMindTab() => OpenHub(1);

        public SurvivalRecipeBookTab ActiveTab =>
            (SurvivalRecipeBookTab)SurvivalRecipeBookCatalog.ClampTabIndex(SelectedTabIndex);

        public int TotalSpreadsInActiveTab
        {
            get
            {
                if (HubTabIndex == 3 && !string.IsNullOrWhiteSpace(_searchQuery))
                {
                    int matchCount = _catalogSearchFilter.Filter(s_Tab3AllSearchEntries, _searchQuery);
                    return Math.Max(1, (matchCount + EntriesPerSpread - 1) / EntriesPerSpread);
                }
                int activeTab = SurvivalRecipeBookCatalog.ClampTabIndex(SelectedTabIndex);
                int entryCount = SurvivalRecipeBookCatalog.GetEntriesForTab(activeTab).Length;
                return Math.Max(1, (entryCount + EntriesPerSpread - 1) / EntriesPerSpread);
            }
        }

        public void Toggle()
        {
            if (IsOpen)
            {
                Close(restoreCursorLock: true);
            }
            else
            {
                Open();
            }
        }

        public void Open()
        {
            IsOpen = true;
            CurrentSpreadIndex = Math.Clamp(CurrentSpreadIndex, 0, TotalSpreadsInActiveTab - 1);
#if UNITY_5_3_OR_NEWER
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
#endif
        }

        public void Close() => Close(restoreCursorLock: true);

        public void Close(bool restoreCursorLock)
        {
            if (!IsOpen) return;
            IsOpen = false;
#if UNITY_5_3_OR_NEWER
            _isSearchFieldFocused = false;
            if (restoreCursorLock)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
#endif
        }

        public void SelectTab(int tabIndex)
        {
            int clamped = SurvivalRecipeBookCatalog.ClampTabIndex(tabIndex);
            SelectedTabIndex = clamped;
            CurrentSpreadIndex = 0;
#if UNITY_5_3_OR_NEWER
            _leftPageScroll = Vector2.zero;
            _rightPageScroll = Vector2.zero;
#endif
        }

        public void SelectTab(SurvivalRecipeBookTab tab) => SelectTab((int)tab);

        public void NextSpread()
        {
            int maxSpread = Math.Max(0, TotalSpreadsInActiveTab - 1);
            if (CurrentSpreadIndex < maxSpread)
            {
                CurrentSpreadIndex++;
#if UNITY_5_3_OR_NEWER
                _leftPageScroll = Vector2.zero;
                _rightPageScroll = Vector2.zero;
#endif
            }
        }

        public void PreviousSpread()
        {
            if (CurrentSpreadIndex > 0)
            {
                CurrentSpreadIndex--;
#if UNITY_5_3_OR_NEWER
                _leftPageScroll = Vector2.zero;
                _rightPageScroll = Vector2.zero;
#endif
            }
        }

        private readonly CatalogSearchFilter _catalogSearchFilter = new(512);
        private readonly CatalogSearchFilter _hub4RightSearchFilter = new(32);
        private string _searchQuery = string.Empty;
        private static readonly CatalogSearchEntry[] s_Tab3AllSearchEntries = BuildTab3SearchEntries();

        private static CatalogSearchEntry[] BuildTab3SearchEntries()
        {
            ReadOnlySpan<SurvivalRecipeBookEntry> all = SurvivalRecipeBookCatalog.AllEntries;
            var arr = new CatalogSearchEntry[all.Length];
            for (int i = 0; i < all.Length; i++)
            {
                ref readonly SurvivalRecipeBookEntry e = ref all[i];
                string haystack = CatalogSearchFilter.NormalizeTurkishAsciiString(
                    $"{e.Title} {e.CategoryBadge} {e.IngredientsOrSource} {e.ToolOrKeybind} {e.StepByStepGuide} {e.Id}");
                arr[i] = new CatalogSearchEntry(i, haystack, (byte)e.Tab);
            }
            return arr;
        }

        private static bool IsSearchMatch(CatalogSearchFilter filter, int id)
        {
            ReadOnlySpan<int> span = filter.MatchedSpan;
            for (int i = 0; i < span.Length; i++)
            {
                if (span[i] == id) return true;
            }
            return false;
        }

#if UNITY_5_3_OR_NEWER
        public Action<int>? OnBlueprintToolAction;
        public Action<TimberBuildPreviewKind, bool>? OnSiteOrFixtureAction;
        public Action<MindStructureBlueprintId>? OnValidateMindClusterAction;
        public Action<int>? OnSelectSawhorseRecipeAction;
        public Action<StationBlueprintKind>? OnQueueStationBlueprintAction;
        public Action<int>? OnCraftRevisionItemAction;
        public Action<SiteMaterialPileKind>? OnPlaceSitePalletAction;
        public Action<bool>? OnPlaceAssemblyBenchAction; // false=Carpentry, true=Blacksmith
        public Action<BrickMoldKind>? OnPlaceBrickMoldAction;
        public Action? OnPlaceBrickDryingRackAction;
        public Action? OnPlacePalletSledAction;
        public Action? OnOpenAdvanced9SchoolMenuAction;

        private static readonly GUIContent[] s_HubTabLabels =
        {
            new("1: 📐 Ev Planı [N]"),
            new("2: 🌿 İlkel & Şantiye"),
            new("3: 🚪 Kapı, Mobilya & Ocak"),
            new("4: 📖 Tarifler & Rehber"),
            new("5: 📋 Fiziksel Montaj & Palet")
        };

        private sealed class CachedEntryGuiContent
        {
            public readonly string Id;
            public readonly GUIContent BadgeContent;
            public readonly GUIContent TitleContent;
            public readonly GUIContent SourceLabelContent;
            public readonly GUIContent ToolKeyContent;
            public readonly GUIContent GuideBodyContent;
            public readonly float FallbackCardHeight;
            public GUIContent[]? IngredientCountContents;

            public CachedEntryGuiContent(in SurvivalRecipeBookEntry entry)
            {
                Id = entry.Id;
                BadgeContent = new GUIContent(entry.CategoryBadge);
                TitleContent = new GUIContent(entry.Title);
                SourceLabelContent = new GUIContent($"Kaynak / Gereksinim:  {entry.IngredientsOrSource}");
                ToolKeyContent = new GUIContent($"Alet / Tuş & Yöntem:  {entry.ToolOrKeybind}");
                GuideBodyContent = new GUIContent(entry.StepByStepGuide);

                int guideLines = Mathf.Max(3, Mathf.CeilToInt(entry.StepByStepGuide.Length / 68f));
                FallbackCardHeight = 104f + guideLines * 18f;
            }
        }

        // 1) Arka plan perdesi ve dis deri kapak renk paleti
        private static readonly Color ColBackdropDim = new(0f, 0f, 0f, 0.58f);
        private static readonly Color ColLeatherOuterBorder = new(0x1D / 255f, 0x10 / 255f, 0x08 / 255f, 1f); // #1D1008
        private static readonly Color ColLeatherFill = new(0x38 / 255f, 0x21 / 255f, 0x12 / 255f, 1f);        // #382112
        private static readonly Color ColLeatherStitch = new(0x6B / 255f, 0x47 / 255f, 0x28 / 255f, 1f);      // #6B4728
        private static readonly Color ColBrassCorner = new(0xC8 / 255f, 0x9B / 255f, 0x4F / 255f, 1f);        // #C89B4F
        private static readonly Color ColBrassCornerShadow = new(0x7A / 255f, 0x5A / 255f, 0x26 / 255f, 1f);

        // 2) 3 kademeli kagit yigini derinligi ve parsomen yapraklar
        private static readonly Color ColPageStack1 = new(0xBC / 255f, 0xA7 / 255f, 0x82 / 255f, 1f);         // #BCA782
        private static readonly Color ColPageStack2 = new(0xD6 / 255f, 0xC4 / 255f, 0xA0 / 255f, 1f);         // #D6C4A0
        private static readonly Color ColPageStack3 = new(0xEF / 255f, 0xE3 / 255f, 0xC6 / 255f, 1f);         // #EFE3C6
        private static readonly Color ColParchmentPage = new(0xF4 / 255f, 0xEA / 255f, 0xD2 / 255f, 1f);      // #F4EAD2
        private static readonly Color ColPageRuledLine = new(0xD8 / 255f, 0xC7 / 255f, 0xA6 / 255f, 1f);      // #D8C7A6

        // 3) Orta dikey cilt/sirt olugu ve kirmizi ipek ayirac kurdelesi
        private static readonly Color ColSpineShadowOuter = new(0xB9 / 255f, 0xA3 / 255f, 0x7E / 255f, 1f);   // #B9A37E
        private static readonly Color ColSpineCreaseInner = new(0x8A / 255f, 0x71 / 255f, 0x50 / 255f, 1f);   // #8A7150
        private static readonly Color ColSilkBookmarkRibbon = new(0x8F / 255f, 0x1D / 255f, 0x1D / 255f, 1f); // #8F1D1D
        private static readonly Color ColSilkRibbonHighlight = new(0xB8 / 255f, 0x32 / 255f, 0x32 / 255f, 1f);

        // 4) Ustten disari tasan 4 bolum ayiraci sekmesi
        private static readonly Color ColTabActiveFill = new(0xF8 / 255f, 0xEE / 255f, 0xD8 / 255f, 1f);      // #F8EED8
        private static readonly Color ColTabActiveGoldTop = new(0xD4 / 255f, 0x9B / 255f, 0x35 / 255f, 1f);   // #D49B35
        private static readonly Color ColTabActiveText = new(0x1A / 255f, 0x11 / 255f, 0x0A / 255f, 1f);      // #1A110A
        private static readonly Color ColTabInactiveFill = new(0xD8 / 255f, 0xC3 / 255f, 0x9E / 255f, 1f);    // #D8C39E
        private static readonly Color ColTabInactiveBorder = new(0x6E / 255f, 0x55 / 255f, 0x36 / 255f, 1f);  // #6E5536
        private static readonly Color ColTabInactiveText = new(0x24 / 255f, 0x17 / 255f, 0x0D / 255f, 1f);    // #24170D

        // 5) Sag ust kirmizi kurdele Kapat butonu
        private static readonly Color ColCloseRibbonFill = new(0x8E / 255f, 0x1F / 255f, 0x1F / 255f, 1f);    // #8E1F1F
        private static readonly Color ColCloseRibbonBorder = new(0xDF / 255f, 0xB1 / 255f, 0x5B / 255f, 1f);  // #DFB15B
        private static readonly Color ColCloseRibbonText = new(0xFF / 255f, 0xF8 / 255f, 0xEB / 255f, 1f);    // #FFF8EB

        // 6) Kartlar ve yuksek kontrast tipografi
        private static readonly Color ColCardFill = new(0xFA / 255f, 0xF2 / 255f, 0xDF / 255f, 1f);           // #FAF2DF
        private static readonly Color ColCardBorder = new(0xC9 / 255f, 0xB5 / 255f, 0x90 / 255f, 1f);         // #C9B590
        private static readonly Color ColBadgeFill = new(0x6A / 255f, 0x24 / 255f, 0x16 / 255f, 1f);          // #6A2416
        private static readonly Color ColBadgeText = new(0xFF / 255f, 0xF7 / 255f, 0xE8 / 255f, 1f);          // #FFF7E8
        private static readonly Color ColEntryTitleText = new(0x18 / 255f, 0x10 / 255f, 0x09 / 255f, 1f);     // #181009
        private static readonly Color ColSourceText = new(0x14 / 255f, 0x47 / 255f, 0x26 / 255f, 1f);         // #144726
        private static readonly Color ColToolKeyText = new(0x15 / 255f, 0x34 / 255f, 0x62 / 255f, 1f);        // #153462
        private static readonly Color ColGuideBodyText = new(0x2A / 255f, 0x1E / 255f, 0x14 / 255f, 1f);      // #2A1E14

        // 7) Sayfa baslik, altlik ve yaprak cevirme buton renkleri
        private static readonly Color ColPageHeaderRunningText = new(0x5C / 255f, 0x3D / 255f, 0x22 / 255f, 1f);
        private static readonly Color ColPageSectionTitleText = new(0x1A / 255f, 0x11 / 255f, 0x0A / 255f, 1f);
        private static readonly Color ColPageSubtitleText = new(0x3B / 255f, 0x28 / 255f, 0x18 / 255f, 1f);
        private static readonly Color ColPageNumberText = new(0x4A / 255f, 0x33 / 255f, 0x1E / 255f, 1f);
        private static readonly Color ColNavBtnActiveFill = new(0xE6 / 255f, 0xD4 / 255f, 0xB3 / 255f, 1f);
        private static readonly Color ColNavBtnActiveBorder = new(0x7D / 255f, 0x5E / 255f, 0x3B / 255f, 1f);
        private static readonly Color ColNavBtnDisabledFill = new(0xEC / 255f, 0xE0 / 255f, 0xC8 / 255f, 1f);
        private static readonly Color ColNavBtnDisabledBorder = new(0xC9 / 255f, 0xB8 / 255f, 0x9A / 255f, 1f);
        private static readonly Color ColNavBtnDisabledText = new(0x8C / 255f, 0x78 / 255f, 0x5E / 255f, 1f);

        private Vector2 _leftPageScroll;
        private Vector2 _rightPageScroll;
        private bool _stylesInitialized;
        private const string SearchInputControlName = "StratocraftRecipeBookSearchInput";
        private static readonly Func<Rect, GUIContent, GUIStyle, bool> s_DualGuiButtonCached = StratocraftDualInput.DualGuiButton;
        private readonly CatalogSearchBarDrawer _catalogSearchBar = new();
        private bool _isSearchFieldFocused;
        private CachedEntryGuiContent[]? _allTab3GuiEntries;

        private static readonly CatalogSearchEntry[] s_Hub0SearchEntries = BuildHub0SearchEntries();
        private static readonly CatalogSearchEntry[] s_Hub1SearchEntries = BuildHub1SearchEntries();
        private static readonly CatalogSearchEntry[] s_Hub2SearchEntries = BuildHub2SearchEntries();
        private static readonly CatalogSearchEntry[] s_Hub4RightSearchEntries = BuildHub4RightSearchEntries();
        private static readonly CatalogSearchEntry[] s_Hub4LeftSearchEntries = BuildHub4LeftSearchEntries();

        private static CatalogSearchEntry[] BuildHub0SearchEntries() => new[]
        {
            new CatalogSearchEntry(0, CatalogSearchFilter.NormalizeTurkishAsciiString("Oto Ev Plani 1..3 Kat kose A->B duvar kapi pencere dosemesi cati somine"), 0),
            new CatalogSearchEntry(1, CatalogSearchFilter.NormalizeTurkishAsciiString("Duvar Hatti Ciz Tekli Zincir Sol Tik Ctrl 90 Dik"), 0),
            new CatalogSearchEntry(2, CatalogSearchFilter.NormalizeTurkishAsciiString("Dikdortgen Oda Plani Kose A B tek cekiste tam oda iskeleti"), 0),
            new CatalogSearchEntry(3, CatalogSearchFilter.NormalizeTurkishAsciiString("Kat Dosemesi Alani ust kat yuruyus dosemesi merdiven acikligi"), 0),
            new CatalogSearchEntry(4, CatalogSearchFilter.NormalizeTurkishAsciiString("Besik Cati Mahya direklere otomatik kur elle ciz"), 0),
            new CatalogSearchEntry(5, CatalogSearchFilter.NormalizeTurkishAsciiString("Kirma Cati 4 Egim 0 Kalkan ucgen acikliksiz"), 0),
            new CatalogSearchEntry(6, CatalogSearchFilter.NormalizeTurkishAsciiString("Kapi Pencere Ac J direk araligina cerceve"), 0),
            new CatalogSearchEntry(7, CatalogSearchFilter.NormalizeTurkishAsciiString("1. Kat +0.0m Zemin seviyesi duvar temel direk"), 1),
            new CatalogSearchEntry(8, CatalogSearchFilter.NormalizeTurkishAsciiString("2. Kat +2.6m Ust kat kiris duvar doseme"), 1),
            new CatalogSearchEntry(9, CatalogSearchFilter.NormalizeTurkishAsciiString("3. Kat +5.2m Ucuncu kat cati kati"), 1),
            new CatalogSearchEntry(10, CatalogSearchFilter.NormalizeTurkishAsciiString("Plan Cizimini Bitir Gizle N mavi rehber"), 1),
            new CatalogSearchEntry(11, CatalogSearchFilter.NormalizeTurkishAsciiString("Tum Ev Planini Temizle Sil mavi hayalet"), 1)
        };

        private static CatalogSearchEntry[] BuildHub1SearchEntries() => new[]
        {
            new CatalogSearchEntry(0, CatalogSearchFilter.NormalizeTurkishAsciiString("Kamp Atesi Dogrula Campfire 2 Dal 2 Yarma Odun 2 Yaprak Lif pisirme isinma"), 0),
            new CatalogSearchEntry(1, CatalogSearchFilter.NormalizeTurkishAsciiString("Odun Komuru Kumbeti CharcoalPit 4 Odun 4 Toprak Kil kubbe"), 0),
            new CatalogSearchEntry(2, CatalogSearchFilter.NormalizeTurkishAsciiString("Ilkel Izabe Firini BloomeryFurnace 8 Tas 6 Kil baca halka"), 0),
            new CatalogSearchEntry(3, CatalogSearchFilter.NormalizeTurkishAsciiString("Yuk El Arabasi Kur WoodenWheelbarrow Tekerlek Odun Dal Lif 36 Yuva"), 0),
            new CatalogSearchEntry(4, CatalogSearchFilter.NormalizeTurkishAsciiString("Yel Degirmeni Kur Windmill 4 Tas 4 Odun Teker 4 Yelken Kanat Betz"), 0),
            new CatalogSearchEntry(5, CatalogSearchFilter.NormalizeTurkishAsciiString("Kutuk El Arabasi LogArchCart 2 Ahsap Tekerlek Odun Dal Lif govde tasir"), 1),
            new CatalogSearchEntry(6, CatalogSearchFilter.NormalizeTurkishAsciiString("Ahsap Iskele WoodScaffolding 2x2x2m 4 Dal Odun platform K Sok"), 1),
            new CatalogSearchEntry(7, CatalogSearchFilter.NormalizeTurkishAsciiString("2:1 Parbuckle Rampa ParbuckleRamp2To1 2 Sirik 1 Lif agir tomruk"), 1),
            new CatalogSearchEntry(8, CatalogSearchFilter.NormalizeTurkishAsciiString("Gin Pole Kule Vinci GinPoleHoist 2 Direk 2 Lif 10.5m 14m makarali vinc"), 1)
        };

        private static CatalogSearchEntry[] BuildHub2SearchEntries() => new[]
        {
            new CatalogSearchEntry(0, CatalogSearchFilter.NormalizeTurkishAsciiString("Bicki Sehpasi Mekanik Hizar SawhorseBench kalas kama testere hizar"), 0),
            new CatalogSearchEntry(1, CatalogSearchFilter.NormalizeTurkishAsciiString("Harc Beton Teknesi MortarMixingTrough 0 Demir beton kirec horasan"), 0),
            new CatalogSearchEntry(2, CatalogSearchFilter.NormalizeTurkishAsciiString("Kapi Pencere Deri Perde HingedDoor ham deri"), 0),
            new CatalogSearchEntry(3, CatalogSearchFilter.NormalizeTurkishAsciiString("Tas Somine Odun Rafi Kazan StoneFireplace 8 Tas 4 Kil"), 0),
            new CatalogSearchEntry(4, CatalogSearchFilter.NormalizeTurkishAsciiString("Yagmur Ficisi Zemin Kileri RainWaterBarrel oluk kiler"), 0),
            new CatalogSearchEntry(5, CatalogSearchFilter.NormalizeTurkishAsciiString("Kiler Rafi Alet Askisi Korkuluk PantryShelfAndJars toprak kup"), 0),
            new CatalogSearchEntry(6, CatalogSearchFilter.NormalizeTurkishAsciiString("Hasir Hali Dumansiz Yag Kandili WovenRugAndHideMat"), 0),
            new CatalogSearchEntry(7, CatalogSearchFilter.NormalizeTurkishAsciiString("Yel Degirmenli Mekanik Hizar MechanicalSawmill 6 Uzun Kalas"), 0),
            new CatalogSearchEntry(8, CatalogSearchFilter.NormalizeTurkishAsciiString("Kirec Tugla Cimento Firini MasonryKiln 4 Tas kirec 900C tugla 950C klinker 1450C plan"), 0),
            new CatalogSearchEntry(9, CatalogSearchFilter.NormalizeTurkishAsciiString("Cam Ergitme Ocagi GlassPotFurnace 4 Tugla 1150C kursunlu pencere cami plan"), 0),
            new CatalogSearchEntry(10, CatalogSearchFilter.NormalizeTurkishAsciiString("Kalas Bic Yar 3 Kademeli ilkel kama el testeresi hizar"), 1),
            new CatalogSearchEntry(11, CatalogSearchFilter.NormalizeTurkishAsciiString("Kapi Pencere Merdiven civi kavela cekic balta 20 tarif"), 1),
            new CatalogSearchEntry(12, CatalogSearchFilter.NormalizeTurkishAsciiString("Harc Teknesi Kiti Kirec Horasan Beton 1 Odun 3 Kalas 2 Dal 1 Lif 4 Civi"), 1),
            new CatalogSearchEntry(13, CatalogSearchFilter.NormalizeTurkishAsciiString("Odun Rafi Ocak Kazani Kiti odun kurutur tutsuler"), 1),
            new CatalogSearchEntry(14, CatalogSearchFilter.NormalizeTurkishAsciiString("Yagmur Ficisi Kiler Kapagi 4 Civi Kavela"), 1),
            new CatalogSearchEntry(15, CatalogSearchFilter.NormalizeTurkishAsciiString("Kiler Rafi Alet Askisi Kiti silah askisi toprak kup"), 1),
            new CatalogSearchEntry(16, CatalogSearchFilter.NormalizeTurkishAsciiString("Hasir Hali Yag Kandili Kiti isi konforu"), 1),
            new CatalogSearchEntry(17, CatalogSearchFilter.NormalizeTurkishAsciiString("Yel Degirmenli Mekanik Hizar Kiti 2 Odun 6 Kalas 4 Dal 4 Lif 8 Civi"), 1),
            new CatalogSearchEntry(18, CatalogSearchFilter.NormalizeTurkishAsciiString("Tasci Yontma Tezgahi MasonsChiselTable 2 Tas kesme tas mermer cimento ogutme plan"), 1),
            new CatalogSearchEntry(19, CatalogSearchFilter.NormalizeTurkishAsciiString("Celik Hadde Donati Tezgahi SteelRebarBench 2 Celik Demir rebar dikme H kolon X sac plan"), 1)
        };

        private static CatalogSearchEntry[] BuildHub4LeftSearchEntries()
        {
            ReadOnlySpan<ConcreteChemistryItemRecipe> recipes = PrimitiveSurvivalCraftingCatalog.RevisionLogisticsAndStationRecipes;
            var arr = new CatalogSearchEntry[recipes.Length];
            for (int i = 0; i < recipes.Length; i++)
            {
                ref readonly ConcreteChemistryItemRecipe rec = ref recipes[i];
                string stationGuide = ResolvePhysicalAssemblyStationGuideForItem(rec.OutputCanonicalItemId);
                string kindName = ((InventoryItemKind)rec.OutputCanonicalItemId).ToString();
                arr[i] = new CatalogSearchEntry(
                    i,
                    CatalogSearchFilter.NormalizeTurkishAsciiString($"{rec.DisplayName} {kindName} {stationGuide}"),
                    0);
            }
            return arr;
        }

        private static CatalogSearchEntry[] BuildHub4RightSearchEntries() => new[]
        {
            new CatalogSearchEntry(0, CatalogSearchFilter.NormalizeTurkishAsciiString("Marangozluk Montaj Tezgahi CarpentryAssemblyBench Bos Palet BrickMold1 BrickMold4 CurvedTileMold BrickDryingRack BrickHod PalletSled Bilesik Kapi"), 1),
            new CatalogSearchEntry(1, CatalogSearchFilter.NormalizeTurkishAsciiString("Demirci Kaynak Tezgahi BlacksmithWeldingBench 900C demir celik IronHingeHardware donati H kiris SiteBrazier IronScrewJackProp HaulerCarryHook"), 1),
            new CatalogSearchEntry(2, CatalogSearchFilter.NormalizeTurkishAsciiString("Yerinde Sablon Montaji On-Site Blueprint Assembly MasonryKiln ClampKiln Harc Beton Teknesi HandQuernStone Su Carki Kurutma Rafi"), 1),
            new CatalogSearchEntry(3, CatalogSearchFilter.NormalizeTurkishAsciiString("Tugla Kiremit Zinciri Kalip Kurutma Firin kil kumla bas siyir cikar Kurutma Rafi Clamp MasonryKiln"), 1),
            new CatalogSearchEntry(4, CatalogSearchFilter.NormalizeTurkishAsciiString("Palet Lojistigi E Dizme Bos Palet 18 kg BrickHod 64 capraz istif tugla palet"), 1),
            new CatalogSearchEntry(5, CatalogSearchFilter.NormalizeTurkishAsciiString("Dolu Palet 223 kg Tasima P Isinlama YOK El Arabasi BrickHod Palet Kizagi PalletSled Makarali Vinc GinPoleHoist"), 1),
            new CatalogSearchEntry(6, CatalogSearchFilter.NormalizeTurkishAsciiString("Istasyonlar El Degirmeni Harc Beton Teknesi ConcreteMixingTrough Kirec Sondurme 4 Beton Karisimi Pot-Life Potasli Cam plan"), 1),
            new CatalogSearchEntry(7, CatalogSearchFilter.NormalizeTurkishAsciiString("Merkezi Iki-El Kilidi G Acil Birakma Harc Teknesi MortarSlakingTrough Tugla Tas Kiremit Kalas Dolu Kova BrickHod plan"), 1)
        };

        private GUIStyle? _runningHeaderStyle;
        private GUIStyle? _pageTitleStyle;
        private GUIStyle? _subtitleStyle;
        private GUIStyle? _activeTabLabelStyle;
        private GUIStyle? _inactiveTabLabelStyle;
        private GUIStyle? _closeButtonLabelStyle;
        private GUIStyle? _badgeStyle;
        private GUIStyle? _entryTitleStyle;
        private GUIStyle? _hubCardTitleStyle;
        private GUIStyle? _hubCardSubStyle;
        private GUIStyle? _sourceLineStyle;
        private GUIStyle? _keybindLineStyle;
        private GUIStyle? _guideBodyStyle;
        private GUIStyle? _pageNumberLeftStyle;
        private GUIStyle? _pageNumberRightStyle;
        private GUIStyle? _navButtonActiveStyle;
        private GUIStyle? _navButtonDisabledStyle;
        private GUIStyle? _footerHintStyle;

        private GUIContent? _bookRunningHeaderContent;
        private GUIContent? _closeFullButtonContent;
        private GUIContent? _prevSpreadButtonContent;
        private GUIContent? _nextSpreadButtonContent;
        private GUIContent? _footerHintContent;
        private GUIContent[]? _tabButtonContents;
        private GUIContent[]? _tabTitleContents;
        private GUIContent[]? _tabSubtitleContents;
        private GUIContent[]? _cachedPageNumberContents;
        private CachedEntryGuiContent[][]? _cachedTabEntries;

        /// <summary>
        /// Yalnizca duz [B] tusu (!ctrlHeld &amp;&amp; !shiftHeld &amp;&amp; !altHeld) ile kitabi acar/kapatir;
        /// boylece [Shift+B] kristal malzeme secimiyle veya Unity Editor derleme kisayoluyla asla cakismaz.
        /// Kitap acikken [1..4] sekme degistirir, [A/D/Sol/Sag Ok] ve fare tekerlegi yaprak cevirir, [ESC] kapatir.
        /// </summary>
        public bool StepHotkeys(bool externalUiBlocked = false)
        {
            if (externalUiBlocked)
            {
                if (IsOpen)
                {
                    Close(restoreCursorLock: false);
                }
                return false;
            }

            bool ctrlHeld = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
            bool shiftHeld = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            bool altHeld = Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt);

            if (IsOpen && _isSearchFieldFocused)
            {
                if (Input.GetKeyDown(KeyCode.Escape))
                {
                    if (!string.IsNullOrEmpty(_searchQuery))
                    {
                        _searchQuery = string.Empty;
                        _isSearchFieldFocused = false;
                        CurrentSpreadIndex = 0;
                    }
                    else
                    {
                        Close(restoreCursorLock: true);
                    }
                    return true;
                }
                return false;
            }

            if (!ctrlHeld && !shiftHeld && !altHeld && Input.ConsumeKeyDown(KeyCode.B))
            {
                Toggle();
                return true;
            }
            // [T] sadece kitap acikken burada tuketilir (kapat/sekmeye gec); kitap kapaliyken oyun ici [T]
            // (sablon kume dogrulama / zihin menusu acma) Stage1InteractivePlayController tarafindan islenir.
            if (IsOpen && !ctrlHeld && !shiftHeld && !altHeld && Input.ConsumeKeyDown(KeyCode.T))
            {
                if (HubTabIndex == 1)
                {
                    Close(restoreCursorLock: true);
                }
                else
                {
                    SelectHubTab(1);
                }
                return true;
            }

            if (!IsOpen) return false;

            if (Input.GetKeyDown(KeyCode.Escape))
            {
                Close(restoreCursorLock: true);
                return true;
            }

            if (Input.GetKeyDown(KeyCode.Alpha1)) { SelectHubTab(0); return true; }
            if (Input.GetKeyDown(KeyCode.Alpha2)) { SelectHubTab(1); return true; }
            if (Input.GetKeyDown(KeyCode.Alpha3)) { SelectHubTab(2); return true; }
            if (Input.GetKeyDown(KeyCode.Alpha4)) { SelectHubTab(3); return true; }
            if (HubTabIndex != 3 && Input.GetKeyDown(KeyCode.Alpha5)) { SelectHubTab(4); return true; }
            if (HubTabIndex == 3 && Input.GetKeyDown(KeyCode.Alpha5)) { SelectTab(4); return true; }

            if (HubTabIndex == 3 && (Input.GetKeyDown(KeyCode.A) || Input.GetKeyDown(KeyCode.LeftArrow)))
            {
                PreviousSpread();
                return true;
            }

            if (HubTabIndex == 3 && (Input.GetKeyDown(KeyCode.D) || Input.GetKeyDown(KeyCode.RightArrow)))
            {
                NextSpread();
                return true;
            }

            float scroll = Input.GetAxis("Mouse ScrollWheel");
            if (HubTabIndex == 3 && scroll > 0.02f)
            {
                PreviousSpread();
                return true;
            }
            if (HubTabIndex == 3 && scroll < -0.02f)
            {
                NextSpread();
                return true;
            }

            return false;
        }

        private static void DrawSolidRect(Rect r, Color col)
        {
            GUI.DrawTexture(r, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, col, 0f, 0f);
        }

        private static void DrawFramedRect(Rect r, Color fillCol, Color borderCol, float borderPx = 1f)
        {
            DrawSolidRect(r, borderCol);
            DrawSolidRect(
                new Rect(
                    r.x + borderPx,
                    r.y + borderPx,
                    Mathf.Max(0f, r.width - borderPx * 2f),
                    Mathf.Max(0f, r.height - borderPx * 2f)),
                fillCol);
        }

        private static void DrawBrassCorner(float x, float y, float size, bool leftSide, bool topSide)
        {
            Rect plateRect = new Rect(x, y, size, size);
            DrawFramedRect(plateRect, ColBrassCorner, ColBrassCornerShadow, 1f);

            float rivetX = leftSide ? x + 4f : x + size - 7f;
            float rivetY = topSide ? y + 4f : y + size - 7f;
            DrawSolidRect(new Rect(rivetX, rivetY, 3f, 3f), ColLeatherOuterBorder);
        }

        public void DrawOnGui() => DrawOnGui(Screen.width, Screen.height);

        public void DrawOnGui(float screenW, float screenH)
        {
            if (!IsOpen) return;
            EnsureStyles();

            Color prevColor = GUI.color;
            GUI.color = Color.white;

            // Fare tekerlegi ile yaprak cevirme (IMGUI EventType.ScrollWheel destegi)
            Event? ev = Event.current;
            if (ev != null && ev.type == EventType.ScrollWheel)
            {
                if (ev.delta.y > 0.05f)
                {
                    NextSpread();
                    ev.Use();
                }
                else if (ev.delta.y < -0.05f)
                {
                    PreviousSpread();
                    ev.Use();
                }
            }

            // 1) Arka plan yari saydam koyu perde
            DrawSolidRect(new Rect(0f, 0f, screenW, screenH), ColBackdropDim);

            // 2) Acik Fiziksel Deri Kitap Ana Boyutlari
            float bookW = Mathf.Clamp(screenW - 56f, 760f, 1180f);
            float bookH = Mathf.Clamp(screenH - 76f, 500f, 780f);
            float bookX = Mathf.Round((screenW - bookW) * 0.5f);
            float bookY = Mathf.Round((screenH - bookH) * 0.5f + 14f);

            int activeTab = SurvivalRecipeBookCatalog.ClampTabIndex(SelectedTabIndex);
            int totalSpreads = TotalSpreadsInActiveTab;
            if (CurrentSpreadIndex >= totalSpreads)
            {
                CurrentSpreadIndex = Math.Max(0, totalSpreads - 1);
            }
            if (CurrentSpreadIndex < 0)
            {
                CurrentSpreadIndex = 0;
            }

            // 3) Ust kenardan disari tasan 5 Ana Birlesik Merkez Sekmesi ([1]..[5])
            float tabsStartX = bookX + 24f;
            float tabsTotalW = bookW - 48f;
            float tabGap = 6f;
            const int hubTabCount = 5;
            float singleTabW = (tabsTotalW - tabGap * (hubTabCount - 1)) / hubTabCount;

            for (int t = 0; t < hubTabCount; t++)
            {
                bool isSelected = t == HubTabIndex;
                float tabH = isSelected ? 36f : 30f;
                float tabY = isSelected ? (bookY - 31f) : (bookY - 25f);
                Rect tabRect = new Rect(tabsStartX + t * (singleTabW + tabGap), tabY, singleTabW, tabH);

                if (isSelected)
                {
                    DrawFramedRect(tabRect, ColTabActiveFill, ColTabInactiveBorder, 2f);
                    DrawSolidRect(new Rect(tabRect.x + 2f, tabRect.y + 2f, tabRect.width - 4f, 5f), ColTabActiveGoldTop);
                    GUI.Label(
                        new Rect(tabRect.x + 6f, tabRect.y + 6f, tabRect.width - 12f, tabRect.height - 8f),
                        s_HubTabLabels[t],
                        _activeTabLabelStyle!);
                }
                else
                {
                    DrawFramedRect(tabRect, ColTabInactiveFill, ColTabInactiveBorder, 1.5f);
                    GUI.Label(
                        new Rect(tabRect.x + 6f, tabRect.y + 3f, tabRect.width - 12f, tabRect.height - 6f),
                        s_HubTabLabels[t],
                        _inactiveTabLabelStyle!);
                }

                if (GUI.Button(tabRect, GUIContent.none, GUIStyle.none))
                {
                    SelectHubTab(t);
                }
            }

            // 4) En Dis Katman: Dikisli Koyu Kahverengi Deri Kapak + 4 Eskitilmis Pirinc Kosebent
            Rect leatherRect = new Rect(bookX, bookY, bookW, bookH);
            DrawFramedRect(leatherRect, ColLeatherFill, ColLeatherOuterBorder, 3f);

            // Ic dikis cercevesi (#6B4728)
            Rect stitchOuter = new Rect(bookX + 6f, bookY + 6f, bookW - 12f, bookH - 12f);
            DrawFramedRect(stitchOuter, ColLeatherFill, ColLeatherStitch, 1.5f);

            // 4 kosede pirinc kosebent (#C89B4F)
            const float cornerSize = 18f;
            DrawBrassCorner(bookX + 3f, bookY + 3f, cornerSize, leftSide: true, topSide: true);
            DrawBrassCorner(bookX + bookW - cornerSize - 3f, bookY + 3f, cornerSize, leftSide: false, topSide: true);
            DrawBrassCorner(bookX + 3f, bookY + bookH - cornerSize - 3f, cornerSize, leftSide: true, topSide: false);
            DrawBrassCorner(bookX + bookW - cornerSize - 3f, bookY + bookH - cornerSize - 3f, cornerSize, leftSide: false, topSide: false);

            // 5) Kalin Kagit Yigini Derinligi (Sol, Sag ve Alt kenarlarda 3 kademeli krem sayfa kalinligi)
            Rect stackRect1 = new Rect(bookX + 12f, bookY + 10f, bookW - 24f, bookH - 22f);
            DrawSolidRect(stackRect1, ColPageStack1);

            Rect stackRect2 = new Rect(stackRect1.x + 4f, stackRect1.y + 2f, stackRect1.width - 8f, stackRect1.height - 6f);
            DrawSolidRect(stackRect2, ColPageStack2);

            Rect stackRect3 = new Rect(stackRect2.x + 4f, stackRect2.y + 2f, stackRect2.width - 8f, stackRect2.height - 6f);
            DrawSolidRect(stackRect3, ColPageStack3);

            // 6) Acik Iki Sayfa (Sol Sayfa + Sag Sayfa) Parsomen Alani (#F4EAD2)
            Rect spreadRect = new Rect(stackRect3.x + 4f, stackRect3.y + 2f, stackRect3.width - 8f, stackRect3.height - 6f);
            DrawSolidRect(spreadRect, ColParchmentPage);

            // 7) Ortada tam merkezden gecen dikey cilt/sirt olugu (20px) + Kirmizi ipek ayirac kurdelesi (#8F1D1D)
            const float spineW = 20f;
            float spineX = Mathf.Round(spreadRect.x + (spreadRect.width - spineW) * 0.5f);
            Rect spineOuterRect = new Rect(spineX, spreadRect.y, spineW, spreadRect.height);
            DrawSolidRect(spineOuterRect, ColSpineShadowOuter);

            Rect spineInnerRect = new Rect(spineX + 6f, spreadRect.y, spineW - 12f, spreadRect.height);
            DrawSolidRect(spineInnerRect, ColSpineCreaseInner);

            // Kirmizi ipek ayirac kurdelesi + alt kapaktan disari sarkan V-ucu
            float ribbonW = 8f;
            float ribbonX = Mathf.Round(spineX + (spineW - ribbonW) * 0.5f);
            float ribbonBodyH = (bookY + bookH) - spreadRect.y + 12f;
            DrawSolidRect(new Rect(ribbonX, spreadRect.y, ribbonW, ribbonBodyH), ColSilkBookmarkRibbon);
            DrawSolidRect(new Rect(ribbonX + 2f, spreadRect.y, 2f, ribbonBodyH - 2f), ColSilkRibbonHighlight);
            // V-ucu catal (sol ve sag uc)
            float ribbonTailY = spreadRect.y + ribbonBodyH;
            DrawSolidRect(new Rect(ribbonX, ribbonTailY, 3f, 6f), ColSilkBookmarkRibbon);
            DrawSolidRect(new Rect(ribbonX + ribbonW - 3f, ribbonTailY, 3f, 6f), ColSilkBookmarkRibbon);

            // 8) Sol ve Sag Yaprak Ic Cerceveleri ve Cetvel Cizgileri (#D8C7A6)
            float singlePageW = Mathf.Floor((spreadRect.width - spineW) * 0.5f);
            Rect leftPageRect = new Rect(spreadRect.x, spreadRect.y, singlePageW, spreadRect.height);
            Rect rightPageRect = new Rect(spineX + spineW, spreadRect.y, spreadRect.xMax - (spineX + spineW), spreadRect.height);

            Rect leftInnerFrame = new Rect(leftPageRect.x + 10f, leftPageRect.y + 8f, leftPageRect.width - 16f, leftPageRect.height - 16f);
            Rect rightInnerFrame = new Rect(rightPageRect.x + 6f, rightPageRect.y + 8f, rightPageRect.width - 16f, rightPageRect.height - 16f);

            DrawFramedRect(leftInnerFrame, ColParchmentPage, ColPageRuledLine, 1f);
            DrawFramedRect(rightInnerFrame, ColParchmentPage, ColPageRuledLine, 1f);

            // 9) Sol Sayfa Ust Baslik (Merkez Sekme veya Kitap Bolum Adi)
            Rect leftHeaderArea = new Rect(leftInnerFrame.x + 12f, leftInnerFrame.y + 6f, leftInnerFrame.width - 24f, 46f);
            string leftTitleStr = HubTabIndex switch
            {
                0 => "📐 3B EV PLANI & MİMARİ ÇİZİM ([N])",
                1 => "🌿 İLKEL BARINAK & ŞANTİYE LOJİSTİĞİ ([T])",
                2 => "🚪 KAPI, MOBİLYA, BIÇKI & OCAKLAR",
                4 => "📋 FİZİKSEL MONTAJ REHBERİ, TEZGÂHLAR & PALETLER",
                _ => _tabTitleContents![activeTab].text
            };
            string rightSubStr = HubTabIndex switch
            {
                0 => "Çizim araçlarını, kat yüksekliğini ve ölçü kısayollarını buradan seçin.",
                1 => "0 Metal başlangıç kulübesinden ağır kütük taşıma & temel şantiyesine.",
                2 => "Üretilmiş kitlerle kapı/mobilya kurun, kömür & izabe ocaklarını mühürleyin.",
                4 => IsCreativeMode
                    ? "[F4] Yaratıcı Mod açık: Fiziksel rehber + Yaratıcı hızlı şantiye yerleştirme aktif."
                    : "Sihirli üretim yok! Tüm ekipman & istasyonlar fiziksel tezgâhlarda veya yerinde şablonla kurulur.",
                _ => _tabSubtitleContents![activeTab].text
            };
            GUI.Label(
                new Rect(leftHeaderArea.x, leftHeaderArea.y, leftHeaderArea.width, 18f),
                _bookRunningHeaderContent!,
                _runningHeaderStyle!);
            GUI.Label(
                new Rect(leftHeaderArea.x, leftHeaderArea.y + 18f, leftHeaderArea.width, 26f),
                leftTitleStr,
                _pageTitleStyle!);
            DrawSolidRect(new Rect(leftInnerFrame.x + 10f, leftInnerFrame.y + 54f, leftInnerFrame.width - 20f, 1.5f), ColPageRuledLine);

            // 10) Sag Sayfa Ust Baslik (Alt Baslik + Sag Ust Kirmizi Kurdele Kapat Butonu)
            const float closeBtnW = 166f;
            const float closeBtnH = 28f;
            Rect closeBtnRect = new Rect(rightInnerFrame.xMax - closeBtnW - 10f, rightInnerFrame.y + 8f, closeBtnW, closeBtnH);
            DrawFramedRect(closeBtnRect, ColCloseRibbonFill, ColCloseRibbonBorder, 2f);
            GUI.Label(closeBtnRect, _closeFullButtonContent!, _closeButtonLabelStyle!);
            if (GUI.Button(closeBtnRect, GUIContent.none, GUIStyle.none))
            {
                GUI.color = prevColor;
                Close(restoreCursorLock: true);
                return;
            }

            Rect rightSubtitleRect = new Rect(
                rightInnerFrame.x + 12f,
                rightInnerFrame.y + 6f,
                Mathf.Max(120f, closeBtnRect.x - (rightInnerFrame.x + 20f)),
                46f);
            GUI.Label(rightSubtitleRect, rightSubStr, _subtitleStyle!);
            DrawSolidRect(new Rect(rightInnerFrame.x + 10f, rightInnerFrame.y + 54f, rightInnerFrame.width - 20f, 1.5f), ColPageRuledLine);

            // 11) Sol ve Sag Sayfa Govde Alanlari
            const float headerZoneH = 60f;
            const float footerZoneH = 54f;
            Rect leftBodyRect = new Rect(
                leftInnerFrame.x + 8f,
                leftInnerFrame.y + headerZoneH,
                leftInnerFrame.width - 16f,
                Mathf.Max(120f, leftInnerFrame.height - headerZoneH - footerZoneH));
            Rect rightBodyRect = new Rect(
                rightInnerFrame.x + 8f,
                rightInnerFrame.y + headerZoneH,
                rightInnerFrame.width - 16f,
                Mathf.Max(120f, rightInnerFrame.height - headerZoneH - footerZoneH));

            // Tum 5 sekmede (0..4) ortak 0-GC arama cubugu
            ComputeSearchCountsForHubTab(HubTabIndex, out int searchMatchedCount, out int searchTotalCount);
            const float searchBarH = 26f;
            Rect searchRow = new Rect(rightBodyRect.x, rightBodyRect.y, rightBodyRect.width, searchBarH);
            bool searchChanged = _catalogSearchBar.Draw(
                searchRow,
                SearchInputControlName,
                ref _searchQuery,
                searchMatchedCount,
                searchTotalCount,
                in CatalogSearchBarDrawer.ThemeColors.Parchment,
                out _isSearchFieldFocused,
                s_DualGuiButtonCached);
            if (searchChanged)
            {
                CurrentSpreadIndex = 0;
                _leftPageScroll = Vector2.zero;
                _rightPageScroll = Vector2.zero;
                _r1r6LeftScroll = Vector2.zero;
                ComputeSearchCountsForHubTab(HubTabIndex, out searchMatchedCount, out searchTotalCount);
            }

            Rect adjustedRightBody = new Rect(
                rightBodyRect.x,
                rightBodyRect.y + searchBarH + 6f,
                rightBodyRect.width,
                Mathf.Max(80f, rightBodyRect.height - searchBarH - 6f));

            if (HubTabIndex == 0)
            {
                DrawBlueprintHubSpread(leftBodyRect, adjustedRightBody);
            }
            else if (HubTabIndex == 1)
            {
                DrawPrimitiveAndSiteHubSpread(leftBodyRect, adjustedRightBody);
            }
            else if (HubTabIndex == 2)
            {
                DrawDoorsFurnitureAndKilnsHubSpread(leftBodyRect, adjustedRightBody);
            }
            else if (HubTabIndex == 4)
            {
                DrawPalletsAndR1R6HubSpread(leftBodyRect, adjustedRightBody);
            }
            else
            {
                // Sekme 4 (HubTabIndex == 3): 5 alt bolum secici + mevcut 2 sayfali rehber kitabi!
                float subBarH = 28f;
                float subGap = 4f;
                float subW = (leftBodyRect.width - subGap * (SurvivalRecipeBookCatalog.TabCount - 1)) / SurvivalRecipeBookCatalog.TabCount;
                for (int st = 0; st < SurvivalRecipeBookCatalog.TabCount; st++)
                {
                    bool subSel = st == activeTab;
                    Rect subRect = new Rect(leftBodyRect.x + st * (subW + subGap), leftBodyRect.y, subW, subBarH);
                    DrawFramedRect(subRect, subSel ? ColTabActiveFill : ColTabInactiveFill, ColTabInactiveBorder, 1f);
                    GUI.Label(subRect, _tabButtonContents![st], subSel ? _activeTabLabelStyle! : _inactiveTabLabelStyle!);
                    if (GUI.Button(subRect, GUIContent.none, GUIStyle.none))
                    {
                        SelectTab(st);
                        activeTab = SurvivalRecipeBookCatalog.ClampTabIndex(SelectedTabIndex);
                        totalSpreads = TotalSpreadsInActiveTab;
                    }
                }

                Rect bookLeftBody = new Rect(leftBodyRect.x, leftBodyRect.y + subBarH + 6f, leftBodyRect.width, Mathf.Max(80f, leftBodyRect.height - subBarH - 6f));
                Rect bookRightBody = adjustedRightBody;

                if (!string.IsNullOrWhiteSpace(_searchQuery))
                {
                    ReadOnlySpan<int> matched = _catalogSearchFilter.MatchedSpan;
                    totalSpreads = Math.Max(1, (matched.Length + EntriesPerSpread - 1) / EntriesPerSpread);
                    if (CurrentSpreadIndex >= totalSpreads) CurrentSpreadIndex = Math.Max(0, totalSpreads - 1);
                    int baseEntryIdx = CurrentSpreadIndex * EntriesPerSpread;

                    if (matched.Length == 0)
                    {
                        GUI.Label(bookLeftBody, "Aranan ifadeyle eşleşen tarif bulunamadı.", _subtitleStyle!);
                    }
                    else
                    {
                        DrawFilteredTab3PageCards(bookLeftBody, matched, baseEntryIdx, EntriesPerPage, ref _leftPageScroll);
                        DrawFilteredTab3PageCards(bookRightBody, matched, baseEntryIdx + EntriesPerPage, EntriesPerPage, ref _rightPageScroll);
                    }
                }
                else
                {
                    CachedEntryGuiContent[] entries = _cachedTabEntries![activeTab];
                    totalSpreads = Math.Max(1, (entries.Length + EntriesPerSpread - 1) / EntriesPerSpread);
                    if (CurrentSpreadIndex >= totalSpreads) CurrentSpreadIndex = Math.Max(0, totalSpreads - 1);
                    int baseEntryIdx = CurrentSpreadIndex * EntriesPerSpread;

                    if (entries.Length == 0)
                    {
                        GUI.Label(bookLeftBody, "Aranan ifadeyle eşleşen tarif bulunamadı.", _subtitleStyle!);
                    }
                    else
                    {
                        DrawPageCards(bookLeftBody, entries, baseEntryIdx, EntriesPerPage, ref _leftPageScroll);
                        DrawPageCards(bookRightBody, entries, baseEntryIdx + EntriesPerPage, EntriesPerPage, ref _rightPageScroll);
                    }
                }
            }

            // 12) Alt Cetvel Cizgisi + Sayfa Numaralari (0 B GC) + Yaprak Cevirme Butonlari + Kisayol Ipucu
            float leftFooterY = leftInnerFrame.yMax - footerZoneH;
            float rightFooterY = rightInnerFrame.yMax - footerZoneH;
            DrawSolidRect(new Rect(leftInnerFrame.x + 10f, leftFooterY, leftInnerFrame.width - 20f, 1.5f), ColPageRuledLine);
            DrawSolidRect(new Rect(rightInnerFrame.x + 10f, rightFooterY, rightInnerFrame.width - 20f, 1.5f), ColPageRuledLine);

            int leftPageNumberZeroBased = Mathf.Clamp(CurrentSpreadIndex * 2, 0, MaxCachedPageNumbers - 1);
            int rightPageNumberZeroBased = Mathf.Clamp(CurrentSpreadIndex * 2 + 1, 0, MaxCachedPageNumbers - 1);

            // Sol sayfa numarasi (Sol alt kose)
            Rect leftPageNumRect = new Rect(leftInnerFrame.x + 12f, leftFooterY + 6f, 92f, 26f);
            GUI.Label(leftPageNumRect, _cachedPageNumberContents![leftPageNumberZeroBased], _pageNumberLeftStyle!);

            // Sol sayfa "[◀ Onceki Yaprak (A / Sol Ok)]" butonu
            bool canGoPrev = CurrentSpreadIndex > 0;
            Rect prevBtnRect = new Rect(leftInnerFrame.xMax - 238f, leftFooterY + 5f, 226f, 26f);
            DrawFramedRect(
                prevBtnRect,
                canGoPrev ? ColNavBtnActiveFill : ColNavBtnDisabledFill,
                canGoPrev ? ColNavBtnActiveBorder : ColNavBtnDisabledBorder,
                1.5f);
            GUI.Label(
                prevBtnRect,
                _prevSpreadButtonContent!,
                canGoPrev ? _navButtonActiveStyle! : _navButtonDisabledStyle!);
            if (canGoPrev && GUI.Button(prevBtnRect, GUIContent.none, GUIStyle.none))
            {
                PreviousSpread();
            }

            // Sag sayfa "[Sonraki Yaprak (D / Sag Ok) ▶]" butonu
            bool canGoNext = CurrentSpreadIndex < totalSpreads - 1;
            Rect nextBtnRect = new Rect(rightInnerFrame.x + 12f, rightFooterY + 5f, 226f, 26f);
            DrawFramedRect(
                nextBtnRect,
                canGoNext ? ColNavBtnActiveFill : ColNavBtnDisabledFill,
                canGoNext ? ColNavBtnActiveBorder : ColNavBtnDisabledBorder,
                1.5f);
            GUI.Label(
                nextBtnRect,
                _nextSpreadButtonContent!,
                canGoNext ? _navButtonActiveStyle! : _navButtonDisabledStyle!);
            if (canGoNext && GUI.Button(nextBtnRect, GUIContent.none, GUIStyle.none))
            {
                NextSpread();
            }

            // Sag sayfa numarasi (Sag alt kose)
            Rect rightPageNumRect = new Rect(rightInnerFrame.xMax - 104f, rightFooterY + 6f, 92f, 26f);
            GUI.Label(rightPageNumRect, _cachedPageNumberContents![rightPageNumberZeroBased], _pageNumberRightStyle!);

            // Alt kisayol seridi (iki sayfa altinda tek birlesik serit - ust uste binmez)
            Rect fullFooterHintRect = new Rect(
                leftInnerFrame.x + 10f,
                leftFooterY + 32f,
                Mathf.Max(200f, rightInnerFrame.xMax - leftInnerFrame.x - 20f),
                18f);
            GUI.Label(fullFooterHintRect, _footerHintContent!, _footerHintStyle!);

            GUI.color = prevColor;
        }

        private bool DrawHubCardButton(Rect rect, string title, string sub, string primaryLabel, string? secondaryLabel, out bool secondaryClicked)
        {
            secondaryClicked = false;
            DrawFramedRect(rect, ColCardFill, ColCardBorder, 1.5f);
            float btnW = secondaryLabel != null ? 104f : 122f;
            float textW = Mathf.Max(80f, rect.width - btnW - (secondaryLabel != null ? btnW + 22f : 18f));

            GUI.Label(new Rect(rect.x + 8f, rect.y + 2f, textW, 18f), title, _hubCardTitleStyle ?? _entryTitleStyle!);
            GUI.Label(new Rect(rect.x + 8f, rect.y + 19f, textW, Mathf.Max(14f, rect.height - 21f)), sub, _hubCardSubStyle ?? _guideBodyStyle!);

            Rect btn1 = new Rect(rect.xMax - btnW - 8f, rect.y + (rect.height - 28f) * 0.5f, btnW, 28f);
            DrawFramedRect(btn1, ColNavBtnActiveFill, ColNavBtnActiveBorder, 1.5f);
            GUI.Label(btn1, primaryLabel, _navButtonActiveStyle!);
            if (GUI.Button(btn1, GUIContent.none, GUIStyle.none))
            {
                return true;
            }

            if (secondaryLabel != null)
            {
                Rect btn2 = new Rect(btn1.x - btnW - 6f, btn1.y, btnW, 28f);
                DrawFramedRect(btn2, ColTabActiveFill, ColBrassCornerShadow, 1.5f);
                GUI.Label(btn2, secondaryLabel, _navButtonActiveStyle!);
                if (GUI.Button(btn2, GUIContent.none, GUIStyle.none))
                {
                    secondaryClicked = true;
                    return false;
                }
            }
            return false;
        }

        private void ComputeSearchCountsForHubTab(int hubTab, out int matchedCount, out int totalCount)
        {
            switch (hubTab)
            {
                case 0:
                    matchedCount = _catalogSearchFilter.Filter(s_Hub0SearchEntries, _searchQuery);
                    totalCount = s_Hub0SearchEntries.Length;
                    break;
                case 1:
                    matchedCount = _catalogSearchFilter.Filter(s_Hub1SearchEntries, _searchQuery);
                    totalCount = s_Hub1SearchEntries.Length;
                    break;
                case 2:
                    matchedCount = _catalogSearchFilter.Filter(s_Hub2SearchEntries, _searchQuery);
                    totalCount = s_Hub2SearchEntries.Length;
                    break;
                case 4:
                    int leftM = _catalogSearchFilter.Filter(s_Hub4LeftSearchEntries, _searchQuery);
                    int rightM = _hub4RightSearchFilter.Filter(s_Hub4RightSearchEntries, _searchQuery);
                    matchedCount = leftM + rightM;
                    totalCount = s_Hub4LeftSearchEntries.Length + s_Hub4RightSearchEntries.Length;
                    break;
                default:
                    matchedCount = _catalogSearchFilter.Filter(s_Tab3AllSearchEntries, _searchQuery);
                    totalCount = s_Tab3AllSearchEntries.Length;
                    break;
            }
        }

        private void DrawBlueprintHubSpread(Rect leftBody, Rect rightBody)
        {
            bool hasQuery = !string.IsNullOrWhiteSpace(_searchQuery);
            const float gap = 6f;
            float cardH = Mathf.Floor((leftBody.height - gap * 6f) / 7f);
            int leftSlot = 0;
            void Btn(int searchId, int actionId, string title, string desc)
            {
                if (hasQuery && !IsSearchMatch(_catalogSearchFilter, searchId)) return;
                int slot = hasQuery ? leftSlot++ : searchId;
                Rect r = new Rect(leftBody.x, leftBody.y + slot * (cardH + gap), leftBody.width, cardH);
                if (DrawHubCardButton(r, title, desc, "Aracı Seç", null, out _))
                {
                    OnBlueprintToolAction?.Invoke(actionId);
                    Close(restoreCursorLock: true);
                }
            }

            Btn(0, 7, "🏡 Oto Ev Planı (1..3 Kat)", "Köşe A->B çek: duvar, kapı/pencere, döşeme, çatı & şömine köşesi");
            Btn(1, 0, "📐 Duvar Hattı Çiz (Tekli / Zincir)", "[Sol Tık] Başlat & Uzat | [Ctrl] 90° Dik");
            Btn(2, 1, "🏠 Dikdörtgen Oda Planı", "Köşe A -> Köşe B tek çekişte tam oda iskeleti");
            Btn(3, 2, "🟫 Kat Döşemesi Alanı", "Üst kat yürüyüş döşemesi & merdiven açıklığı planı");

            if (!hasQuery || IsSearchMatch(_catalogSearchFilter, 4))
            {
                int slot = hasQuery ? leftSlot++ : 4;
                Rect roofRect = new Rect(leftBody.x, leftBody.y + slot * (cardH + gap), leftBody.width, cardH);
                if (DrawHubCardButton(roofRect, "🔺 Beşik Çatı & Mahya", "Mevcut direklere otomatik kur veya elle çiz", "Elle Çiz", "✨ Eve Otomatik", out bool autoRoofClick))
                {
                    OnBlueprintToolAction?.Invoke(3);
                    Close(restoreCursorLock: true);
                }
                else if (autoRoofClick)
                {
                    OnBlueprintToolAction?.Invoke(30);
                    Close(restoreCursorLock: true);
                }
            }

            if (!hasQuery || IsSearchMatch(_catalogSearchFilter, 5))
            {
                int slot = hasQuery ? leftSlot++ : 5;
                Rect hipRect = new Rect(leftBody.x, leftBody.y + slot * (cardH + gap), leftBody.width, cardH);
                if (DrawHubCardButton(hipRect, "⛺ Kırma Çatı (4 Eğim, 0 Kalkan)", "Üçgen açıklıksız 4 eğimli çatı: direklere otomatik kur veya çiz", "Elle Çiz", "✨ Otomatik Kırma", out bool autoHipClick))
                {
                    OnBlueprintToolAction?.Invoke(6);
                    Close(restoreCursorLock: true);
                }
                else if (autoHipClick)
                {
                    OnBlueprintToolAction?.Invoke(31);
                    Close(restoreCursorLock: true);
                }
            }

            Btn(6, 4, "🚪 Kapı / 🪟 Pencere Aç ([J])", "Direk aralığına kapı/pencere çerçevesi ekler");

            if (hasQuery && leftSlot == 0)
            {
                GUI.Label(leftBody, "Aranan ifadeyle eşleşen araç bulunamadı.", _subtitleStyle!);
            }

            float rH = Mathf.Floor((rightBody.height - gap * 5f) / 6f);
            int rightSlot = 0;
            void RBtn(int searchId, int fixedSlot, int actionId, string title, string desc, string btnLbl)
            {
                if (hasQuery && !IsSearchMatch(_catalogSearchFilter, searchId)) return;
                int slot = hasQuery ? rightSlot++ : fixedSlot;
                Rect r = new Rect(rightBody.x, rightBody.y + slot * (rH + gap), rightBody.width, rH);
                if (DrawHubCardButton(r, title, desc, btnLbl, null, out _))
                {
                    OnBlueprintToolAction?.Invoke(actionId);
                    Close(restoreCursorLock: true);
                }
            }

            RBtn(7, 0, 10, "1️⃣ 1. Kat (+0.0m)", "Zemin seviyesi duvar & temel direkleri planla", "1. Kata Geç");
            RBtn(8, 1, 11, "2️⃣ 2. Kat (+2.6m)", "Üst kat kiriş, duvar ve döşemelerini planla", "2. Kata Geç");
            RBtn(9, 2, 12, "3️⃣ 3. Kat (+5.2m)", "Üçüncü kat veya çatı katını planla", "3. Kata Geç");
            RBtn(10, 3, 98, "✏️ Plan Çizimini Bitir / Gizle [N]", "Mevcut plan dünyada mavi rehber olarak kalır", "Çizimi Kapat");
            RBtn(11, 4, 99, "🗑️ Tüm Ev Planını Temizle", "Planlanan tüm mavi hayalet çizimleri siler", "Planı Sil");

            if (!hasQuery)
            {
                Rect infoRect = new Rect(rightBody.x, rightBody.y + 5f * (rH + gap), rightBody.width, rH);
                DrawFramedRect(infoRect, ColCardFill, ColCardBorder, 1.5f);
                GUI.Label(new Rect(infoRect.x + 8f, infoRect.y + 4f, infoRect.width - 16f, 20f), "📏 YENİ: ÖLÇÜ ÇUBUĞU [M] / Orta Tık & [V] Çark", _entryTitleStyle!);
                GUI.Label(new Rect(infoRect.x + 8f, infoRect.y + 24f, infoRect.width - 16f, infoRect.height - 26f),
                    "İki direğe bakıp [M] bas -> [2] Balta Kip 1/4 ile sıfır atıkla tam boy kütük kes!", _guideBodyStyle!);
            }
            else if (rightSlot == 0)
            {
                GUI.Label(rightBody, "Sağ sayfada eşleşen kat/plan komutu yok.", _subtitleStyle!);
            }
        }

        private void DrawPrimitiveAndSiteHubSpread(Rect leftBody, Rect rightBody)
        {
            bool hasQuery = !string.IsNullOrWhiteSpace(_searchQuery);
            const float gap = 6f;
            float lH = Mathf.Floor((leftBody.height - gap * 4f) / 5f);

            float startY = leftBody.y;
            if (!hasQuery)
            {
                Rect guide = new Rect(leftBody.x, leftBody.y, leftBody.width, lH * 1.35f);
                DrawFramedRect(guide, ColCardFill, ColCardBorder, 1.5f);
                GUI.Label(new Rect(guide.x + 8f, guide.y + 3f, guide.width - 16f, 18f), "🏕️ İLKEL BARINAK & KALKAN REHBERİ (0 METAL)", _hubCardTitleStyle ?? _entryTitleStyle!);
                GUI.Label(new Rect(guide.x + 8f, guide.y + 21f, guide.width - 16f, Mathf.Max(16f, guide.height - 23f)),
                    "• 1) Açılı Kalkan Kütüğü: Kütük al -> Açık üçgene tut -> Sol Tık (+2× Lif yosun, artan düşer)\n" +
                    "• 2) Düşey Bindirme (Board&Batten): [Kalas] Otomatik modda üçgene Sol Tık (4 Kalas+2 Dal)\n" +
                    "• 3) Dal Örgü + Kil Sıva: 2× Örgü Paneli ör -> [E] 4× Kil + 2× Lif ile sızdırmaz sıva\n" +
                    "• 4) Alın Tahtası ([V] Kalas Mod 4: 2 Kalas+1 Dal) veya [B] Kırma Çatı (0 üçgen açık!)", _hubCardSubStyle ?? _guideBodyStyle!);
                startY = leftBody.y + guide.height + gap;
            }

            float remH = hasQuery
                ? Mathf.Floor((leftBody.height - gap * 4f) / 5f)
                : (leftBody.yMax - startY - gap * 4f) / 5f;
            int leftSlot = 0;

            void LCluster(int idx, MindStructureBlueprintId bp, string title, string desc)
            {
                if (hasQuery && !IsSearchMatch(_catalogSearchFilter, idx)) return;
                int slot = hasQuery ? leftSlot++ : idx;
                Rect r = new Rect(leftBody.x, startY + slot * (remH + gap), leftBody.width, remH);
                if (DrawHubCardButton(r, title, desc, "Kümeyi Doğrula", null, out _))
                {
                    OnValidateMindClusterAction?.Invoke(bp);
                    Close(restoreCursorLock: true);
                }
            }
            LCluster(0, MindStructureBlueprintId.Campfire, "🔥 Kamp Ateşi (Doğrula)", "2× Dal + 2× Yarma Odun + 2× Yaprak/Lif -> Pişirme & Isınma");
            LCluster(1, MindStructureBlueprintId.CharcoalPit, "🪵 Odun Kömürü Kümbeti", ">=4 Odun + >=4 Toprak/Kil (Üstü kapalı & >=3 yön kubbe!)");
            LCluster(2, MindStructureBlueprintId.BloomeryFurnace, "🏺 İlkel İzabe Fırını (Bloomery)", ">=8 Taş + >=6 Kil (Dikey >=0.38m baca & >=3/4 çevre halka!)");
            LCluster(3, MindStructureBlueprintId.WoodenWheelbarrow, "🛒 Yük El Arabası Kur", "1 Tekerlek + >=2 Odun + >=2 Dal (>=6 ahşap) + 2 Lif -> 36 Yuva");
            LCluster(4, MindStructureBlueprintId.Windmill, "🌬️ Yel Değirmeni Kur", "4 Taş + 4 Odun/Dal/Teker + 4 Yelken Kanat -> Betz Değirmeni");

            if (hasQuery && leftSlot == 0)
            {
                GUI.Label(leftBody, "Aranan ifadeyle eşleşen ilkel yapı yok.", _subtitleStyle!);
            }

            float rH = Mathf.Floor((rightBody.height - gap * 4f) / 5f);
            int rightSlot = 0;
            void RTool(int searchId, int fixedSlot, TimberBuildPreviewKind kind, string title, string desc, bool supportsSpatialClusterValidation = true)
            {
                if (hasQuery && !IsSearchMatch(_catalogSearchFilter, searchId)) return;
                int slot = hasQuery ? rightSlot++ : fixedSlot;
                Rect r = new Rect(rightBody.x, rightBody.y + slot * (rH + gap), rightBody.width, rH);
                string? secLbl = supportsSpatialClusterValidation ? "Kümeyi Doğrula" : null;
                bool pClick = DrawHubCardButton(r, title, desc, "Kılavuz Koy", secLbl, out bool sClick);
                if (pClick)
                {
                    OnSiteOrFixtureAction?.Invoke(kind, false);
                    Close(restoreCursorLock: true);
                }
                else if (sClick && supportsSpatialClusterValidation)
                {
                    OnSiteOrFixtureAction?.Invoke(kind, true);
                    Close(restoreCursorLock: true);
                }
            }

            RTool(5, 0, TimberBuildPreviewKind.LogArchCart, "🛒 Kütük El Arabası", "2 Ahşap Tekerlek + 2 Odun/Dal + 1 Lif — Devrik uzun gövde taşır");
            RTool(6, 1, TimberBuildPreviewKind.WoodScaffolding, "🪜 Ahşap İskele (2×2×2m)", "4 Dal/Odun — Üst üste 8m+ istiflenebilir platform ([K] Sök)");
            RTool(7, 2, TimberBuildPreviewKind.ParbuckleRamp2To1, "📐 2:1 Parbuckle Rampa", "2 Sırık + 1 Lif — Ağır tomrukları üst kata yuvarlar ([K] Sök)");
            RTool(8, 3, TimberBuildPreviewKind.GinPoleHoist, "🏗️ Gin Pole Kule Vinci", "2 Direk + 2 Lif — 10.5m / 14m dikey makaralı vinç ([K] Sök)");

            if (!hasQuery)
            {
                Rect ladderInfoRect = new Rect(rightBody.x, rightBody.y + 4f * (rH + gap), rightBody.width, rH);
                DrawFramedRect(ladderInfoRect, ColCardFill, ColCardBorder, 1.5f);
                GUI.Label(new Rect(ladderInfoRect.x + 8f, ladderInfoRect.y + 4f, ladderInfoRect.width - 16f, 20f),
                    "🪜 [I] ÇANTA BEZİNDE MERDİVEN, İSKELE & VİNÇ ([K] Sök)", _entryTitleStyle!);
                GUI.Label(new Rect(ladderInfoRect.x + 8f, ladderInfoRect.y + 24f, ladderInfoRect.width - 16f, Mathf.Max(16f, ladderInfoRect.height - 26f)),
                    "• Ahşap El Merdiveni (3.4m): 3× Dal + 2× Lif  |  2× İskele Kiti: 4× Dal + 2× Kalas + 2× Lif  |  Vinç: 3× Dal + 1× Makara + 2× Çivi ([K] Sök)",
                    _guideBodyStyle!);
            }
            else if (rightSlot == 0)
            {
                GUI.Label(rightBody, "Sağ sayfada eşleşen şantiye aracı yok.", _subtitleStyle!);
            }
        }

        private void DrawDoorsFurnitureAndKilnsHubSpread(Rect leftBody, Rect rightBody)
        {
            bool hasQuery = !string.IsNullOrWhiteSpace(_searchQuery);
            const float gap = 5f;
            float lH = Mathf.Floor((leftBody.height - gap * 9f) / 10f);
            int leftSlot = 0;

            void FBtn(int idx, TimberBuildPreviewKind kind, string title, string desc)
            {
                if (hasQuery && !IsSearchMatch(_catalogSearchFilter, idx)) return;
                int slot = hasQuery ? leftSlot++ : idx;
                Rect r = new Rect(leftBody.x, leftBody.y + slot * (lH + gap), leftBody.width, lH);
                if (DrawHubCardButton(r, title, desc, "Kur / Önizle", null, out _))
                {
                    OnSiteOrFixtureAction?.Invoke(kind, false);
                    Close(restoreCursorLock: true);
                }
            }

            void DrawStationBlueprintCard(int searchId, int fixedSlot, Rect body, float cardH, int slotOffset, StationBlueprintKind bpKind, string title, string desc)
            {
                if (hasQuery && !IsSearchMatch(_catalogSearchFilter, searchId)) return;
                int slot = hasQuery ? slotOffset : fixedSlot;
                Rect rect = new Rect(body.x, body.y + slot * (cardH + gap), body.width, cardH);
                if (DrawHubCardButton(
                        rect,
                        title,
                        desc,
                        OnQueueStationBlueprintAction != null ? "Plan Yerleştir" : "Rehbere Git",
                        null,
                        out _))
                {
                    if (OnQueueStationBlueprintAction != null)
                    {
                        OnQueueStationBlueprintAction.Invoke(bpKind);
                        Close(restoreCursorLock: true);
                    }
                    else
                    {
                        SelectHubTab(3);
                        SelectTab(SurvivalRecipeBookTab.MindBuildingStructures);
                    }
                }
            }

            FBtn(0, TimberBuildPreviewKind.SawhorseBench, "🪚 Bıçkı Sehpası & Mekanik Hızar", "[I] Bezi (2 Odun+2 Dal+2 Lif) | Kalas: Kama(2×)->Testere(4×)->Hızar(6×)");
            FBtn(1, TimberBuildPreviewKind.MortarMixingTrough, "🥣 Harç & Beton Teknesi", "0 Demir (2 Odun+1 Kil+2 Lif) | [E] Beton/Kireç/Horasan | [Shift+E] Mod");
            FBtn(2, TimberBuildPreviewKind.HingedDoor, "🚪 Kapı & Pencere (+Deri Perde)", "Gereken: Kapı/Pencere Kiti (Pencereye [E] Ham Deri gerilebilir)");
            FBtn(3, TimberBuildPreviewKind.StoneFireplace, "🔥 Taş Şömine, Odun Rafı & Kazan", "8 Taş+4 Kil (Odun kurutma rafı ve et/çorba kazanı takılır)");
            FBtn(4, TimberBuildPreviewKind.RainWaterBarrel, "🛢️ Yağmur Fıçısı & Zemin Kileri", "Oluk altında yağmurda dolar; kiler kapağı bozulmayı %70 yavaşlatır");
            FBtn(5, TimberBuildPreviewKind.PantryShelfAndJars, "🏺 Kiler Rafı, Alet Askısı & Korkuluk", "Toprak küpler, duvara alet asma ve 2. kat düşme korkuluğu");
            FBtn(6, TimberBuildPreviewKind.WovenRugAndHideMat, "🧶 Hasır Halı & Dumansız Yağ Kandili", "Zemin soğuğunu keser; kandil kapalı odada dumansız ışık verir");
            FBtn(7, TimberBuildPreviewKind.MechanicalSawmill, "⚙️ Yel Değirmenli Mekanik Hızar", "Dönen Yel Değirmeni yanında 1 Odun -> 6× Uzun Kalas keser!");

            DrawStationBlueprintCard(8, 8, leftBody, lH, leftSlot, StationBlueprintKind.MasonryKiln,
                "🔥 Kireç, Tuğla & Çimento Fırını (MasonryKiln)",
                "4× Taş | [Shift+E] Kireç 900°C / Tuğla 950°C / Klinker 1450°C | [E] Parça Diz");
            if (!hasQuery || IsSearchMatch(_catalogSearchFilter, 8)) leftSlot++;

            DrawStationBlueprintCard(9, 9, leftBody, lH, leftSlot, StationBlueprintKind.GlassPotFurnace,
                "🪟 Cam Ergitme Ocağı (GlassPotFurnace)",
                "4× Tuğla | 1150°C Kurşunlu Pencere Camı | [E] Parça Diz / Yak / Al");
            if (!hasQuery || IsSearchMatch(_catalogSearchFilter, 9)) leftSlot++;

            if (hasQuery && leftSlot == 0)
            {
                GUI.Label(leftBody, "Sol sayfada eşleşen mobilya/ocak yok.", _subtitleStyle!);
            }

            float rH = Mathf.Floor((rightBody.height - gap * 9f) / 10f);
            int rightSlot = 0;
            void SRecipeBtn(int searchId, int fixedSlot, int recipeIdx, string title, string cost)
            {
                if (hasQuery && !IsSearchMatch(_catalogSearchFilter, searchId)) return;
                int slot = hasQuery ? rightSlot++ : fixedSlot;
                Rect r = new Rect(rightBody.x, rightBody.y + slot * (rH + gap), rightBody.width, rH);
                if (DrawHubCardButton(r, title, cost, "Tarifi Seç", null, out _))
                {
                    OnSelectSawhorseRecipeAction?.Invoke(recipeIdx);
                    Close(restoreCursorLock: true);
                }
            }

            SRecipeBtn(10, 0, 0, "🪵 Kalas Biç/Yar (3 Kademeli)", "ModRegistry: İlkel Kama(2×) | El Testeresi(4×) | Yel Değirmenli Hızar(6×)");
            SRecipeBtn(11, 1, 1, "🚪 Kapı & 🪟 Pencere & 🪜 Merdiven", "Çivi/Kavela + Çekiç/Balta gerekir (Bıçkıda [Shift+E] 20 tarif)");
            SRecipeBtn(12, 2, 10, "🥣 Harç Teknesi Kiti (Kireç, Horasan & Beton)", "1 Odun + 3 Kalas + 2 Dal + 1 Lif + 4 Çivi -> Taze Beton/Kireç/Horasan");
            SRecipeBtn(13, 3, 11, "🪵 Odun Rafı & 🍲 Ocak Kazanı Kiti", "Çivi/Kavela ile sabitle: odun kurutur, eti dumansız tütsüler");
            SRecipeBtn(14, 4, 13, "🛢️ Yağmur Fıçısı & 🕳️ Kiler Kapağı", "4 Çivi/Kavela ile çemberle; yağmur biriktirir & kiler açar");
            SRecipeBtn(15, 5, 14, "🏺 Kiler Rafı & 🪝 Alet Askısı Kiti", "Duvara çivili alet/silah askısı ve toprak küp depolama rafı");
            SRecipeBtn(16, 6, 15, "🧶 Hasır Halı & 🪔 Yağ Kandili Kiti", "Isı konforu artırıcı post halı + temiz iç mekan kandili");
            SRecipeBtn(17, 7, 19, "⚙️ Yel Değirmenli Mekanik Hızar Kiti", "2 Odun + 6 Kalas + 4 Dal + 4 Lif + 8 Çivi/Kavela ([Shift+E])");

            DrawStationBlueprintCard(18, 8, rightBody, rH, rightSlot, StationBlueprintKind.MasonsChiselTable,
                "⚒️ Taşçı Yontma Tezgâhı (MasonsChiselTable)",
                "2× Taş | Kesme Taş, Mermer & Çimento Öğütme ([E] Parça Diz | [Shift+E] Profil)");
            if (!hasQuery || IsSearchMatch(_catalogSearchFilter, 18)) rightSlot++;

            DrawStationBlueprintCard(19, 9, rightBody, rH, rightSlot, StationBlueprintKind.SteelRebarBench,
                "🔩 Çelik Hadde & Donatı Tezgâhı (SteelRebarBench)",
                "2× Çelik/Demir | Rebar, Dikme, H-Kolon, X-Sac, Vibratör & Tork | [E] Parça Diz");
            if (!hasQuery || IsSearchMatch(_catalogSearchFilter, 19)) rightSlot++;

            if (hasQuery && rightSlot == 0)
            {
                GUI.Label(rightBody, "Sağ sayfada eşleşen tarif/istasyon yok.", _subtitleStyle!);
            }
        }

        private Vector2 _r1r6LeftScroll;

        private void DrawPalletsAndR1R6HubSpread(Rect leftBody, Rect rightBody)
        {
            bool hasQuery = !string.IsNullOrWhiteSpace(_searchQuery);
            const float gap = 5f;
            ReadOnlySpan<ConcreteChemistryItemRecipe> recipes = PrimitiveSurvivalCraftingCatalog.RevisionLogisticsAndStationRecipes;

            const float bannerH = 44f;
            Rect guideBanner = new Rect(leftBody.x, leftBody.y, leftBody.width, bannerH);
            DrawFramedRect(guideBanner, ColCardFill, ColBrassCornerShadow, 1.5f);
            GUI.Label(
                new Rect(guideBanner.x + 8f, guideBanner.y + 3f, guideBanner.width - 16f, 18f),
                IsCreativeMode
                    ? "★ [F4] YARATICI HIZLI TEST + FİZİKSEL MONTAJ REHBERİ"
                    : "📋 FİZİKSEL MONTAJ & ŞANTİYE PLAN REHBERİ (SİHİRSİZ)",
                _hubCardTitleStyle ?? _entryTitleStyle!);
            GUI.Label(
                new Rect(guideBanner.x + 8f, guideBanner.y + 21f, guideBanner.width - 16f, 20f),
                IsCreativeMode
                    ? "Yaratıcı modda test için tek-tık yerleştirme açık; Survival'da tümü fiziksel tezgâhta kurulur."
                    : "Ahşap: CarpentryAssemblyBench | Metal: BlacksmithWeldingBench | Büyük İstasyon: Yerinde Şablon!",
                _hubCardSubStyle ?? _guideBodyStyle!);

            Rect listViewport = new Rect(leftBody.x, leftBody.y + bannerH + gap, leftBody.width, Mathf.Max(80f, leftBody.height - bannerH - gap));
            int visibleLeftCount = hasQuery ? _catalogSearchFilter.MatchedCount : recipes.Length;
            float itemH = 48f;
            float contentH = Math.Max(listViewport.height, visibleLeftCount * (itemH + gap) + 4f);
            Rect viewRect = new Rect(0f, 0f, Mathf.Max(120f, listViewport.width - 18f), contentH);

            _r1r6LeftScroll = GUI.BeginScrollView(listViewport, _r1r6LeftScroll, viewRect);
            if (visibleLeftCount == 0)
            {
                GUI.Label(new Rect(4f, 6f, viewRect.width - 8f, 24f), "Sol listede eşleşen ekipman yok.", _subtitleStyle!);
            }
            for (int v = 0; v < visibleLeftCount; v++)
            {
                int i = hasQuery ? _catalogSearchFilter.GetMatchedIndex(v) : v;
                ref readonly ConcreteChemistryItemRecipe rec = ref recipes[i];
                Rect r = new Rect(0f, v * (itemH + gap), viewRect.width, itemH);
                string stationGuide = ResolvePhysicalAssemblyStationGuideForItem(rec.OutputCanonicalItemId);
                string cost = $"{stationGuide}  |  Gereken: {FormatRecipeShortCost(in rec)}";

                if (IsCreativeMode)
                {
                    if (DrawHubCardButton(r, rec.DisplayName, cost, "[F4] Test Ver", null, out _))
                    {
                        OnCraftRevisionItemAction?.Invoke(rec.OutputCanonicalItemId);
                    }
                }
                else
                {
                    DrawFramedRect(r, ColCardFill, ColCardBorder, 1.2f);
                    GUI.Label(new Rect(r.x + 8f, r.y + 3f, r.width - 16f, 18f), rec.DisplayName, _hubCardTitleStyle ?? _entryTitleStyle!);
                    GUI.Label(new Rect(r.x + 8f, r.y + 21f, r.width - 16f, 24f), cost, _hubCardSubStyle ?? _guideBodyStyle!);
                }
            }
            GUI.EndScrollView();

            float rH = Mathf.Floor((rightBody.height - gap * 7f) / 8f);
            int rightSlot = 0;
            void DrawGuideCard(int searchId, string title, string desc, Action? quickAction = null, string? quickBtnLbl = null, bool creativeOnlyButton = true)
            {
                if (hasQuery && !IsSearchMatch(_hub4RightSearchFilter, searchId)) return;
                int slot = hasQuery ? rightSlot++ : searchId;
                Rect r = new Rect(rightBody.x, rightBody.y + slot * (rH + gap), rightBody.width, rH);
                bool showBtn = quickAction != null && !string.IsNullOrEmpty(quickBtnLbl) && (!creativeOnlyButton || IsCreativeMode);
                if (showBtn)
                {
                    if (DrawHubCardButton(r, title, desc, quickBtnLbl!, null, out _))
                    {
                        quickAction!();
                        Close(restoreCursorLock: true);
                    }
                }
                else
                {
                    DrawFramedRect(r, ColCardFill, ColCardBorder, 1.4f);
                    GUI.Label(new Rect(r.x + 8f, r.y + 3f, r.width - 16f, 18f), title, _hubCardTitleStyle ?? _entryTitleStyle!);
                    GUI.Label(new Rect(r.x + 8f, r.y + 21f, r.width - 16f, Mathf.Max(14f, r.height - 23f)), desc, _hubCardSubStyle ?? _guideBodyStyle!);
                }
            }

            DrawGuideCard(0,
                "🪚 1. Marangozluk Montaj Tezgâhı (CarpentryAssemblyBench)",
                "2.2×1.1m (+3.2m kızak) | Boş Palet, BrickMold1/4, CurvedTileMold, BrickDryingRack, BrickHod, PalletSled & Bileşik Kapı!",
                () => OnPlaceAssemblyBenchAction?.Invoke(false),
                "Kur",
                creativeOnlyButton: false);
            DrawGuideCard(1,
                "🔥 2. Demirci & Kaynak Tezgâhı (BlacksmithWeldingBench)",
                ">900°C kızgın demir/çelik | IronHingeHardware, Donatı, H-Kiriş, SiteBrazier, IronScrewJackProp & HaulerCarryHook!",
                () => OnPlaceAssemblyBenchAction?.Invoke(true),
                "Kur",
                creativeOnlyButton: false);
            DrawGuideCard(2,
                "📐 3. Yerinde Şablon Montajı (On-Site Blueprint Assembly)",
                "Büyük şantiye istasyonları: MasonryKiln, ClampKiln (16..64 kuru tuğla), Harç/Beton Teknesi, HandQuernStone & Su Çarkı!",
                () => OnPlaceBrickDryingRackAction?.Invoke(),
                "Kurutma Rafı",
                creativeOnlyButton: false);
            DrawGuideCard(3,
                "🧱 Tuğla & Kiremit Zinciri (Kalıp -> Kurutma -> Fırın)",
                "1) Kil Yoğur -> 2) Kalıbı Kumla+Bas+Sıyır+Çıkar (kalıp fırına girmez!) -> 3) Kurutma Rafı (%22->%5) -> 4) Clamp/MasonryKiln 950°C!",
                () => OnPlaceBrickMoldAction?.Invoke(BrickMoldKind.BrickMold4),
                "4'lü Kalıp",
                creativeOnlyButton: false);
            DrawGuideCard(4,
                "📦 Palet Lojistiği: [E] Dizme & Boş Palet (18 kg)",
                "Kucaktan/BrickHod'dan [E] ile 64'lük çapraz istife diz | 0/64 boşalınca malzeme sıfırlanır | [F4] Shift+E tam 64/64!",
                () => OnPlaceSitePalletAction?.Invoke(SiteMaterialPileKind.StoneBrickPallet),
                "[F4] Tuğla Palet",
                creativeOnlyButton: true);
            DrawGuideCard(5,
                "🛷 Dolu Palet (223 kg) Taşıma: [P] Işınlama YOK!",
                "Survival'da dolu palet elle taşınamaz! El Arabası, BrickHod, Palet Kızağı (PalletSled) veya Makaralı Vinç (GinPoleHoist) kullan!",
                () => OnPlacePalletSledAction?.Invoke(),
                "Palet Kızağı",
                creativeOnlyButton: false);
            DrawGuideCard(6,
                "🥣 İstasyonlar: El Değirmeni, Harç & Beton Teknesi",
                "Kireç Söndürme (CaO+Su), 4 Beton Karışımı (Pot-Life) & Potaslı Cam (Odun Külü -> Potas -> 1250°C -> Yavaş Tavlama)!",
                () => OnQueueStationBlueprintAction?.Invoke(StationBlueprintKind.ConcreteMixingTrough),
                "Plan Yerleştir",
                creativeOnlyButton: false);
            DrawGuideCard(7,
                "✋ Merkezi İki-El Kilidi & [G] Acil Bırakma (0.1s)",
                "Tuğla/Taş/Kiremit/Kalas/Dolu Kova cebe girmez! Eldeyken [G] 0.1s'de sıfır kayıpla yere bırakır (BrickHod 1 eli merdiven için serbest bırakır)!",
                () => OnQueueStationBlueprintAction?.Invoke(StationBlueprintKind.MortarSlakingTrough),
                "Plan Yerleştir",
                creativeOnlyButton: false);

            if (hasQuery && rightSlot == 0)
            {
                GUI.Label(rightBody, "Sağ sayfada eşleşen rehber kartı yok.", _subtitleStyle!);
            }
        }

        private void DrawFilteredTab3PageCards(
            Rect pageBodyRect,
            ReadOnlySpan<int> matchedAllIndices,
            int startIndex,
            int count,
            ref Vector2 pageScroll)
        {
            CachedEntryGuiContent[] all = _allTab3GuiEntries!;
            const float cardGap = 10f;
            float availW = pageBodyRect.width;
            float measureCardW = availW - 4f;
            float totalNeededH = 4f;
            int validCards = 0;

            for (int c = 0; c < count; c++)
            {
                int idx = startIndex + c;
                if (idx < 0 || idx >= matchedAllIndices.Length) break;
                validCards++;
                totalNeededH += MeasureCardHeight(all[matchedAllIndices[idx]], measureCardW) + cardGap;
            }

            if (validCards == 0) return;

            bool needsScroll = totalNeededH > pageBodyRect.height + 2f;
            float cardW = needsScroll ? (availW - 18f) : (availW - 2f);
            if (needsScroll)
            {
                totalNeededH = 4f;
                for (int c = 0; c < count; c++)
                {
                    int idx = startIndex + c;
                    if (idx < 0 || idx >= matchedAllIndices.Length) break;
                    totalNeededH += MeasureCardHeight(all[matchedAllIndices[idx]], cardW) + cardGap;
                }

                Rect viewRect = new Rect(0f, 0f, cardW, Mathf.Max(pageBodyRect.height, totalNeededH));
                pageScroll = GUI.BeginScrollView(pageBodyRect, pageScroll, viewRect, false, true);
                float curY = 2f;
                for (int c = 0; c < count; c++)
                {
                    int idx = startIndex + c;
                    if (idx < 0 || idx >= matchedAllIndices.Length) break;
                    CachedEntryGuiContent card = all[matchedAllIndices[idx]];
                    float cardH = MeasureCardHeight(card, cardW);
                    DrawSingleCard(new Rect(0f, curY, cardW, cardH), card);
                    curY += cardH + cardGap;
                }
                GUI.EndScrollView();
            }
            else
            {
                float curY = pageBodyRect.y + 2f;
                for (int c = 0; c < count; c++)
                {
                    int idx = startIndex + c;
                    if (idx < 0 || idx >= matchedAllIndices.Length) break;
                    CachedEntryGuiContent card = all[matchedAllIndices[idx]];
                    float cardH = MeasureCardHeight(card, cardW);
                    DrawSingleCard(new Rect(pageBodyRect.x + 1f, curY, cardW, cardH), card);
                    curY += cardH + cardGap;
                }
            }
        }

        private static string FormatRecipeShortCost(in ConcreteChemistryItemRecipe rec)
        {
            string s = string.Empty;
            void Append(int id, int count)
            {
                if (id <= 0 || count <= 0) return;
                if (s.Length > 0) s += " + ";
                s += count + "× " + (InventoryItemKind)id;
            }
            Append(rec.InputCanonicalItem0, rec.InputCount0);
            Append(rec.InputCanonicalItem1, rec.InputCount1);
            Append(rec.InputCanonicalItem2, rec.InputCount2);
            Append(rec.InputCanonicalItem3, rec.InputCount3);
            return s.Length > 0 ? s : "Ücretsiz";
        }

        private void DrawPageCards(
            Rect pageBodyRect,
            CachedEntryGuiContent[] entries,
            int startIndex,
            int count,
            ref Vector2 pageScroll)
        {
            const float cardGap = 10f;
            float availW = pageBodyRect.width;

            // Once bu sayfadaki (en fazla 2) kartin toplam dinamik yuksekligini hesapla
            float measureCardW = availW - 4f;
            float totalNeededH = 4f;
            int validCards = 0;

            for (int c = 0; c < count; c++)
            {
                int idx = startIndex + c;
                if (idx < 0 || idx >= entries.Length) break;
                validCards++;
                totalNeededH += MeasureCardHeight(entries[idx], measureCardW) + cardGap;
            }

            if (validCards == 0)
            {
                return;
            }

            bool needsScroll = totalNeededH > pageBodyRect.height + 2f;
            float cardW = needsScroll ? (availW - 18f) : (availW - 2f);
            if (needsScroll)
            {
                totalNeededH = 4f;
                for (int c = 0; c < count; c++)
                {
                    int idx = startIndex + c;
                    if (idx < 0 || idx >= entries.Length) break;
                    totalNeededH += MeasureCardHeight(entries[idx], cardW) + cardGap;
                }

                Rect viewRect = new Rect(0f, 0f, cardW, Mathf.Max(pageBodyRect.height, totalNeededH));
                pageScroll = GUI.BeginScrollView(pageBodyRect, pageScroll, viewRect, false, true);

                float curY = 2f;
                for (int c = 0; c < count; c++)
                {
                    int idx = startIndex + c;
                    if (idx < 0 || idx >= entries.Length) break;
                    float cardH = MeasureCardHeight(entries[idx], cardW);
                    DrawSingleCard(new Rect(0f, curY, cardW, cardH), entries[idx]);
                    curY += cardH + cardGap;
                }

                GUI.EndScrollView();
            }
            else
            {
                float curY = pageBodyRect.y + 2f;
                for (int c = 0; c < count; c++)
                {
                    int idx = startIndex + c;
                    if (idx < 0 || idx >= entries.Length) break;
                    float cardH = MeasureCardHeight(entries[idx], cardW);
                    DrawSingleCard(new Rect(pageBodyRect.x + 1f, curY, cardW, cardH), entries[idx]);
                    curY += cardH + cardGap;
                }
            }
        }

        private float MeasureCardHeight(CachedEntryGuiContent card, float cardWidth)
        {
            float innerW = Mathf.Max(140f, cardWidth - 20f);
            float titleW = Mathf.Max(90f, innerW - 156f);

            float titleH = Mathf.Max(24f, _entryTitleStyle!.CalcHeight(card.TitleContent, titleW));
            float headerRowH = Mathf.Max(24f, titleH);
            float sourceH = Mathf.Max(20f, _sourceLineStyle!.CalcHeight(card.SourceLabelContent, innerW));
            float keybindH = Mathf.Max(20f, _keybindLineStyle!.CalcHeight(card.ToolKeyContent, innerW));
            float bodyH = Mathf.Max(36f, _guideBodyStyle!.CalcHeight(card.GuideBodyContent, innerW));

            float computed = 10f + headerRowH + 6f + MeasureFigureHeight(card) + sourceH + 4f + keybindH + 6f + bodyH + 10f;
            return Mathf.Max(computed, 132f);
        }

        // ------------------------------------------------------------------
        // Gorsel sekil alani: solda gercek 3B model onizlemesi, sagda "Gerekenler" malzeme ikon seridi
        // ------------------------------------------------------------------
        private const float FigureHeight = 128f;
        private static readonly Color ColFigureFrame = new(0x8A / 255f, 0x71 / 255f, 0x50 / 255f, 1f);
        private static readonly Color ColFigureFill = new(0.90f, 0.85f, 0.74f, 1f);
        private static readonly Color ColIngredientSlot = new(0xEF / 255f, 0xE3 / 255f, 0xC6 / 255f, 1f);
        private GUIStyle? _figureCaptionStyle;
        private GUIStyle? _ingredientCountStyle;
        private GUIStyle? _ingredientNameStyle;
        private GUIContent? _ingredientsHeaderContent;
        private GUIContent? _previewLoadingContent;

        /// <summary>Tarif kitabi 3B onizleme kaynagi (Stage1InteractivePlayController baglar).</summary>
        public Stage1RecipeBookPreviewRenderer? PreviewRenderer { get; set; }

        private float MeasureFigureHeight(CachedEntryGuiContent card)
        {
            if (PreviewRenderer == null) return 0f;
            return PreviewRenderer.HasVisual(card.Id) ? FigureHeight + 8f : 0f;
        }

        private float DrawFigure(float innerX, float curY, float innerW, CachedEntryGuiContent card)
        {
            if (PreviewRenderer == null || !PreviewRenderer.HasVisual(card.Id)) return curY;

            float x = innerX;
            bool hasModel = PreviewRenderer.HasPreviewModel(card.Id);
            if (hasModel)
            {
                Rect frame = new Rect(x, curY, FigureHeight, FigureHeight);
                DrawFramedRect(frame, ColFigureFill, ColFigureFrame, 2f);
                Rect imgRect = new Rect(frame.x + 2f, frame.y + 2f, frame.width - 4f, frame.height - 4f);
                Texture? tex = PreviewRenderer.GetPreview(card.Id);
                if (tex != null)
                {
                    GUI.DrawTexture(imgRect, tex, ScaleMode.ScaleToFit, false);
                }
                else
                {
                    GUI.Label(imgRect, _previewLoadingContent!, _figureCaptionStyle!);
                }
                x = frame.xMax + 10f;
            }

            Stage1RecipeBookPreviewRenderer.IngredientIcon[]? ingredients = PreviewRenderer.GetIngredients(card.Id);
            if (ingredients != null && ingredients.Length > 0)
            {
                if (card.IngredientCountContents == null)
                {
                    card.IngredientCountContents = new GUIContent[ingredients.Length * 2];
                    for (int i = 0; i < ingredients.Length; i++)
                    {
                        card.IngredientCountContents[i * 2] = new GUIContent($"x{ingredients[i].Count}");
                        card.IngredientCountContents[i * 2 + 1] = new GUIContent(ingredients[i].Name);
                    }
                }

                float areaW = innerX + innerW - x;
                GUI.Label(new Rect(x, curY, areaW, 18f), _ingredientsHeaderContent!, _sourceLineStyle!);

                const float slotW = 68f;
                const float slotH = 50f;
                int cols = Mathf.Max(1, Mathf.FloorToInt(areaW / (slotW + 4f)));
                for (int i = 0; i < ingredients.Length; i++)
                {
                    int col = i % cols;
                    int row = i / cols;
                    if (row > 1) break; // en fazla 2 satir (figur yuksekligi icinde)
                    Rect slot = new Rect(x + col * (slotW + 4f), curY + 22f + row * (slotH + 4f), slotW, slotH);
                    DrawFramedRect(slot, ColIngredientSlot, ColCardBorder, 1f);
                    Texture2D icon = Stage1VisualHotbarAndInventoryUi.GetStaticItemIcon(ingredients[i].Kind, ingredients[i].SubId);
                    GUI.DrawTexture(new Rect(slot.x + (slotW - 32f) * 0.5f, slot.y + 2f, 32f, 32f), icon, ScaleMode.ScaleToFit, true);
                    GUI.Label(new Rect(slot.x + 2f, slot.y + 2f, slotW - 4f, 16f), card.IngredientCountContents[i * 2], _ingredientCountStyle!);
                    GUI.Label(new Rect(slot.x + 1f, slot.y + slotH - 16f, slotW - 2f, 15f), card.IngredientCountContents[i * 2 + 1], _ingredientNameStyle!);
                }
            }

            return curY + FigureHeight + 8f;
        }

        private void DrawSingleCard(Rect cardRect, CachedEntryGuiContent card)
        {
            DrawFramedRect(cardRect, ColCardFill, ColCardBorder, 1.5f);

            float innerX = cardRect.x + 10f;
            float innerW = Mathf.Max(140f, cardRect.width - 20f);
            float curY = cardRect.y + 8f;

            // Kategori rozeti (#6A2416 uzerinde #FFF7E8 yazi) + Baslik (#181009, 15px Bold)
            const float badgeW = 148f;
            const float badgeH = 22f;
            Rect badgeRect = new Rect(innerX, curY + 1f, badgeW, badgeH);
            DrawSolidRect(badgeRect, ColBadgeFill);
            GUI.Label(badgeRect, card.BadgeContent, _badgeStyle!);

            float titleX = badgeRect.xMax + 8f;
            float titleW = Mathf.Max(90f, cardRect.xMax - 10f - titleX);
            float titleH = Mathf.Max(24f, _entryTitleStyle!.CalcHeight(card.TitleContent, titleW));
            GUI.Label(new Rect(titleX, curY, titleW, titleH), card.TitleContent, _entryTitleStyle!);

            curY += Mathf.Max(badgeH, titleH) + 5f;
            DrawSolidRect(new Rect(innerX, curY - 2f, innerW, 1f), ColPageRuledLine);

            // Gorsel: gercek 3B model onizlemesi + gereken malzeme ikonlari
            curY = DrawFigure(innerX, curY + 2f, innerW, card) - 2f;

            // Kaynak / Gereksinim (#144726, 12px Bold, wordWrap = true)
            float sourceH = Mathf.Max(20f, _sourceLineStyle!.CalcHeight(card.SourceLabelContent, innerW));
            GUI.Label(new Rect(innerX, curY, innerW, sourceH), card.SourceLabelContent, _sourceLineStyle!);
            curY += sourceH + 4f;

            // Alet / Tus & Yontem (#153462, 12px Bold, wordWrap = true)
            float keybindH = Mathf.Max(20f, _keybindLineStyle!.CalcHeight(card.ToolKeyContent, innerW));
            GUI.Label(new Rect(innerX, curY, innerW, keybindH), card.ToolKeyContent, _keybindLineStyle!);
            curY += keybindH + 5f;

            // Adim Adim Aciklama (#2A1E14, 12px Normal, wordWrap = true)
            float remainingH = Mathf.Max(32f, cardRect.yMax - 6f - curY);
            GUI.Label(new Rect(innerX, curY, innerW, remainingH), card.GuideBodyContent, _guideBodyStyle!);
        }

        private void EnsureStyles()
        {
            if (_stylesInitialized && _entryTitleStyle != null) return;
            _stylesInitialized = true;

            _runningHeaderStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 11,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft,
                wordWrap = false,
                clipping = TextClipping.Overflow,
                normal = { textColor = ColPageHeaderRunningText }
            };

            _pageTitleStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 16,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft,
                wordWrap = true,
                clipping = TextClipping.Overflow,
                normal = { textColor = ColPageSectionTitleText }
            };

            _subtitleStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 12,
                fontStyle = FontStyle.Italic,
                alignment = TextAnchor.MiddleLeft,
                wordWrap = true,
                clipping = TextClipping.Overflow,
                normal = { textColor = ColPageSubtitleText }
            };

            _activeTabLabelStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 12,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                wordWrap = true,
                clipping = TextClipping.Overflow,
                normal = { textColor = ColTabActiveText }
            };

            _inactiveTabLabelStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 11,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                wordWrap = true,
                clipping = TextClipping.Overflow,
                normal = { textColor = ColTabInactiveText }
            };

            _closeButtonLabelStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 12,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                wordWrap = false,
                clipping = TextClipping.Overflow,
                normal = { textColor = ColCloseRibbonText }
            };

            _badgeStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 11,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                wordWrap = true,
                clipping = TextClipping.Overflow,
                normal = { textColor = ColBadgeText }
            };

            _entryTitleStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 15,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.UpperLeft,
                wordWrap = true,
                clipping = TextClipping.Overflow,
                normal = { textColor = ColEntryTitleText }
            };

            _hubCardTitleStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 12,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.UpperLeft,
                wordWrap = false,
                clipping = TextClipping.Clip,
                normal = { textColor = ColEntryTitleText }
            };

            _hubCardSubStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 10,
                fontStyle = FontStyle.Normal,
                alignment = TextAnchor.UpperLeft,
                wordWrap = true,
                clipping = TextClipping.Clip,
                normal = { textColor = ColGuideBodyText }
            };

            _sourceLineStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 12,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.UpperLeft,
                wordWrap = true,
                clipping = TextClipping.Overflow,
                normal = { textColor = ColSourceText }
            };

            _keybindLineStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 12,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.UpperLeft,
                wordWrap = true,
                clipping = TextClipping.Overflow,
                normal = { textColor = ColToolKeyText }
            };

            _guideBodyStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 12,
                fontStyle = FontStyle.Normal,
                alignment = TextAnchor.UpperLeft,
                wordWrap = true,
                clipping = TextClipping.Overflow,
                normal = { textColor = ColGuideBodyText }
            };

            _pageNumberLeftStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 12,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft,
                wordWrap = false,
                clipping = TextClipping.Overflow,
                normal = { textColor = ColPageNumberText }
            };

            _pageNumberRightStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 12,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleRight,
                wordWrap = false,
                clipping = TextClipping.Overflow,
                normal = { textColor = ColPageNumberText }
            };

            _navButtonActiveStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 12,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                wordWrap = false,
                clipping = TextClipping.Overflow,
                normal = { textColor = ColTabActiveText }
            };

            _navButtonDisabledStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 12,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                wordWrap = false,
                clipping = TextClipping.Overflow,
                normal = { textColor = ColNavBtnDisabledText }
            };

            _footerHintStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 11,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                wordWrap = false,
                clipping = TextClipping.Overflow,
                normal = { textColor = ColPageHeaderRunningText }
            };

            _figureCaptionStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 11,
                fontStyle = FontStyle.Italic,
                alignment = TextAnchor.MiddleCenter,
                wordWrap = true,
                normal = { textColor = ColPageSubtitleText }
            };

            _ingredientCountStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 12,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.UpperRight,
                wordWrap = false,
                clipping = TextClipping.Overflow,
                normal = { textColor = ColBadgeFill }
            };

            _ingredientNameStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 10,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                wordWrap = false,
                clipping = TextClipping.Clip,
                normal = { textColor = ColEntryTitleText }
            };

            _ingredientsHeaderContent = new GUIContent("Gerekenler:");
            _previewLoadingContent = new GUIContent("Görsel hazırlanıyor…");

            _bookRunningHeaderContent = new GUIContent("STRATOCRAFT HAYATTA KALMA TARİF & MALZEME EL KİTABI");
            _closeFullButtonContent = new GUIContent("[X] Kapat [B / ESC]");
            _prevSpreadButtonContent = new GUIContent("◀ Önceki Yaprak (A / Sol Ok)");
            _nextSpreadButtonContent = new GUIContent("Sonraki Yaprak (D / Sağ Ok) ▶");
            _footerHintContent = new GUIContent(
                "[1..4] Merkez Sekme  |  [A/D / Ok / Tekerlek] Yaprak Çevir  |  [I] Çanta  |  [N] Ev Planı  |  [M] Ölçü Çubuğu  |  [V] Çark  |  [B]/[T] Kapat");

            _cachedPageNumberContents = new GUIContent[MaxCachedPageNumbers];
            for (int p = 0; p < MaxCachedPageNumbers; p++)
            {
                _cachedPageNumberContents[p] = new GUIContent($"Sayfa {p + 1}");
            }

            _tabButtonContents = new GUIContent[SurvivalRecipeBookCatalog.TabCount];
            _tabTitleContents = new GUIContent[SurvivalRecipeBookCatalog.TabCount];
            _tabSubtitleContents = new GUIContent[SurvivalRecipeBookCatalog.TabCount];
            _cachedTabEntries = new CachedEntryGuiContent[SurvivalRecipeBookCatalog.TabCount][];

            int totalAllEntries = 0;
            for (int t = 0; t < SurvivalRecipeBookCatalog.TabCount; t++)
            {
                _tabButtonContents[t] = new GUIContent(SurvivalRecipeBookCatalog.GetShortTabLabel(t));
                _tabTitleContents[t] = new GUIContent(SurvivalRecipeBookCatalog.GetTabTitle(t));
                _tabSubtitleContents[t] = new GUIContent(SurvivalRecipeBookCatalog.GetTabSubtitle(t));

                SurvivalRecipeBookEntry[] rawEntries = SurvivalRecipeBookCatalog.GetEntriesArrayForTab(t);
                var cachedList = new CachedEntryGuiContent[rawEntries.Length];
                for (int i = 0; i < rawEntries.Length; i++)
                {
                    cachedList[i] = new CachedEntryGuiContent(in rawEntries[i]);
                }
                _cachedTabEntries[t] = cachedList;
                totalAllEntries += cachedList.Length;
            }

            _allTab3GuiEntries = new CachedEntryGuiContent[totalAllEntries];
            int dstIdx = 0;
            for (int t = 0; t < SurvivalRecipeBookCatalog.TabCount; t++)
            {
                CachedEntryGuiContent[] src = _cachedTabEntries[t];
                Array.Copy(src, 0, _allTab3GuiEntries, dstIdx, src.Length);
                dstIdx += src.Length;
            }
        }
#else
        public bool StepHotkeys(bool externalUiBlocked = false)
        {
            if (externalUiBlocked && IsOpen)
            {
                Close(restoreCursorLock: false);
            }
            return false;
        }

        public void DrawOnGui() { }

        public void DrawOnGui(float screenW, float screenH) { }
#endif
    }
}
