#if UNITY_5_3_OR_NEWER
#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UIElements;
using Stratocraft.UI.Config;
using Stratocraft.UI.Persistence;
using Stratocraft.UI.ViewModels;

namespace Stratocraft.UI.Toolkit.Screens
{
    /// <summary>
    /// Tek Oyunculu Dunya Yoneticisi (Save Slot Manager) + ARK Tarzi 6 Sekmeli Dunya Olusturma/Duzenleme Ekrani.
    /// </summary>
    public sealed class WorldManagerAndArkRulesView
    {
        private readonly MainMenuNavigationViewModel _nav;
        private readonly WorldSaveSlotManager _slotManager;
        private readonly WorldCreationViewModel _creationVm;
        private readonly Action<WorldSlotEntry> _onHostWorldRequested;

        private readonly ScrollView _worldListScroll;
        private readonly VisualElement _worldDetailPane;
        private readonly VisualElement _arkPresetBar;
        private readonly VisualElement _arkTabStrip;
        private readonly ScrollView _arkTabContent;
        private readonly Label _arkPresetStatusLabel;
        private readonly Button _arkConfirmBtn;

        private List<WorldSlotEntry> _worlds = new List<WorldSlotEntry>();
        private WorldSlotEntry? _selectedWorld;
        private WorldSlotSortMode _sortMode = WorldSlotSortMode.LastPlayedDesc;
        private string _searchQuery = string.Empty;

        public VisualElement SingleplayerRoot { get; }
        public VisualElement CreateWorldRoot { get; }

        public WorldManagerAndArkRulesView(
            MainMenuNavigationViewModel nav,
            WorldSaveSlotManager slotManager,
            WorldCreationViewModel creationVm,
            Action<WorldSlotEntry> onHostWorldRequested)
        {
            _nav = nav;
            _slotManager = slotManager;
            _creationVm = creationVm;
            _onHostWorldRequested = onHostWorldRequested;

            _worldListScroll = new ScrollView(ScrollViewMode.Vertical);
            _worldDetailPane = StratocraftUiStyleHelper.CreatePanel(16f);
            _arkPresetBar = new VisualElement();
            _arkTabStrip = new VisualElement();
            _arkTabContent = new ScrollView(ScrollViewMode.Vertical);
            _arkPresetStatusLabel = new Label();
            _arkConfirmBtn = StratocraftUiStyleHelper.CreateButton("Dünyayı Oluştur ve Başlat", CommitCreateOrEditWorld, "primary", centered: true);

            SingleplayerRoot = BuildSingleplayerScreen();
            CreateWorldRoot = BuildCreateWorldScreen();
            RefreshArkEditor();

            _creationVm.OnRulesChanged += RefreshArkEditor;
        }

        public void RefreshWorldList()
        {
            _worlds = _slotManager.ListWorlds(_sortMode, _searchQuery);
            _nav.RefreshContinueTarget(_worlds);

            _worldListScroll.Clear();
            if (_worlds.Count == 0)
            {
                var empty = new Label("Henüz kayıtlı dünya yok. 'Yeni Dünya Oluştur' ile ilk yüzen adanı kur.");
                empty.style.color = StratocraftUiStyleHelper.TextSecondary;
                empty.style.marginTop = 18;
                _worldListScroll.Add(empty);
                _selectedWorld = null;
                RebuildWorldDetailPane();
                return;
            }

            if (_selectedWorld == null || !_worlds.Exists(w => w.Metadata.WorldId == _selectedWorld.Metadata.WorldId))
            {
                _selectedWorld = _worlds[0];
            }

            for (int i = 0; i < _worlds.Count; i++)
            {
                WorldSlotEntry slot = _worlds[i];
                bool selected = _selectedWorld != null && slot.Metadata.WorldId == _selectedWorld.Metadata.WorldId;

                var card = new VisualElement { focusable = true };
                card.AddToClassList("sc-card");
                if (selected) card.AddToClassList("sc-card-selected");
                card.style.backgroundColor = selected ? new Color(0.157f, 0.220f, 0.282f, 0.96f) : StratocraftUiStyleHelper.BgCard;
                card.style.borderTopWidth = selected ? 2 : 1;
                card.style.borderBottomWidth = selected ? 2 : 1;
                card.style.borderLeftWidth = selected ? 2 : 1;
                card.style.borderRightWidth = selected ? 2 : 1;
                Color bCol = slot.Metadata.IsCorrupted
                    ? StratocraftUiStyleHelper.AccentCrimson
                    : (selected ? StratocraftUiStyleHelper.AccentAmber : StratocraftUiStyleHelper.BorderSubtle);
                card.style.borderTopColor = bCol;
                card.style.borderBottomColor = bCol;
                card.style.borderLeftColor = bCol;
                card.style.borderRightColor = bCol;
                card.style.borderTopLeftRadius = 8;
                card.style.borderTopRightRadius = 8;
                card.style.borderBottomLeftRadius = 8;
                card.style.borderBottomRightRadius = 8;
                card.style.paddingLeft = 14;
                card.style.paddingRight = 14;
                card.style.paddingTop = 10;
                card.style.paddingBottom = 10;
                card.style.marginBottom = 8;

                var topRow = new VisualElement();
                topRow.style.flexDirection = FlexDirection.Row;
                topRow.style.justifyContent = Justify.SpaceBetween;
                topRow.style.alignItems = Align.Center;

                var title = new Label(slot.Metadata.DisplayName);
                title.style.fontSize = 15;
                title.style.unityFontStyleAndWeight = FontStyle.Bold;
                title.style.color = StratocraftUiStyleHelper.TextPrimary;

                string badgeText = slot.Metadata.IsCorrupted
                    ? "BOZUK KAYIT"
                    : LocalizationTableTrEn.GetPresetDisplayName(slot.Metadata.PresetKind, _nav.UserSettings.GameplayAndHud.LanguageCode);
                Label badge = StratocraftUiStyleHelper.CreateBadge(
                    badgeText,
                    slot.Metadata.IsCorrupted ? StratocraftUiStyleHelper.AccentCrimson : StratocraftUiStyleHelper.AccentAmber);

                topRow.Add(title);
                topRow.Add(badge);

                double sizeMb = slot.Metadata.DiskSizeBytes / (1024.0 * 1024.0);
                var sub = new Label(string.Format(
                    CultureInfo.InvariantCulture,
                    "Tohum: {0}  ·  Boyut: {1:0.00} MB  ·  Şema v{2}",
                    slot.Metadata.WorldSeed,
                    sizeMb,
                    slot.Metadata.SaveSchemaVersion));
                sub.style.fontSize = 12;
                sub.style.color = StratocraftUiStyleHelper.TextSecondary;
                sub.style.marginTop = 4;

                card.Add(topRow);
                card.Add(sub);
                card.RegisterCallback<ClickEvent>(_ =>
                {
                    _selectedWorld = slot;
                    RefreshWorldList();
                });

                _worldListScroll.Add(card);
            }

            RebuildWorldDetailPane();
        }

        public void OpenNewWorldEditor()
        {
            _creationVm.BeginCreateNewWorld(WorldPresetKind.Gercekci);
            RefreshArkEditor();
            _nav.NavigateTo(MenuScreenState.CreateWorld);
        }

        private VisualElement BuildSingleplayerScreen()
        {
            VisualElement screen = StratocraftUiStyleHelper.CreateScreenContainer(dimmedBackdrop: true);
            screen.Add(StratocraftUiStyleHelper.CreateHeaderBar(
                "Tek Oyunculu — Dünya Yöneticisi",
                "İzole kayıt yuvaları (saves/<world_id>/), atomik yedekleme ve tek tıkla Listen-Server paylaşımı",
                () => _nav.NavigateBack()));

            // Ust arac cubugu
            var toolbar = new VisualElement();
            toolbar.style.flexDirection = FlexDirection.Row;
            toolbar.style.alignItems = Align.Center;
            toolbar.style.justifyContent = Justify.SpaceBetween;
            toolbar.style.marginBottom = 10;

            var searchField = new TextField { value = string.Empty };
            searchField.style.width = 260;
            searchField.RegisterValueChangedCallback(evt =>
            {
                _searchQuery = evt.newValue;
                RefreshWorldList();
            });

            var sortChoices = new List<string> { "Son Oynanan", "İsim (A-Z)", "Disk Boyutu", "Önayar" };
            var sortDd = new DropdownField("Sırala", sortChoices, 0);
            sortDd.style.width = 220;
            sortDd.RegisterValueChangedCallback(_ =>
            {
                _sortMode = (WorldSlotSortMode)Mathf.Clamp(sortDd.index, 0, 3);
                RefreshWorldList();
            });

            Button newBtn = StratocraftUiStyleHelper.CreateButton("+ Yeni Dünya Oluştur", OpenNewWorldEditor, "primary", centered: true);
            newBtn.style.marginBottom = 0;

            toolbar.Add(searchField);
            toolbar.Add(sortDd);
            toolbar.Add(newBtn);

            // Iki sutunlu duyarli govde
            var body = new VisualElement();
            body.style.flexDirection = FlexDirection.Row;
            body.style.flexGrow = 1;
            body.style.minHeight = 0;

            VisualElement leftListPanel = StratocraftUiStyleHelper.CreatePanel(12f);
            leftListPanel.style.flexGrow = 1;
            leftListPanel.style.marginRight = 14;
            _worldListScroll.style.flexGrow = 1;
            leftListPanel.Add(_worldListScroll);

            _worldDetailPane.style.width = 360;
            _worldDetailPane.style.maxWidth = Length.Percent(40);

            body.Add(leftListPanel);
            body.Add(_worldDetailPane);

            var topSection = new VisualElement();
            topSection.style.flexGrow = 1;
            topSection.style.minHeight = 0;
            topSection.Add(toolbar);
            topSection.Add(body);

            screen.Add(topSection);
            return screen;
        }

        private void RebuildWorldDetailPane()
        {
            _worldDetailPane.Clear();
            if (_selectedWorld == null)
            {
                var empty = new Label("İşlem yapmak için soldan bir dünya seçin.");
                empty.style.color = StratocraftUiStyleHelper.TextSecondary;
                _worldDetailPane.Add(empty);
                return;
            }

            WorldSlotEntry slot = _selectedWorld;
            var title = new Label(slot.Metadata.DisplayName);
            title.style.fontSize = 18;
            title.style.unityFontStyleAndWeight = FontStyle.Bold;
            title.style.color = StratocraftUiStyleHelper.TextPrimary;
            title.style.marginBottom = 6;

            var summary = new Label(slot.Metadata.IsCorrupted
                ? "Hata: " + slot.Metadata.CorruptedReason
                : slot.Rules.BuildShortSummaryBadges());
            summary.style.whiteSpace = WhiteSpace.Normal;
            summary.style.color = slot.Metadata.IsCorrupted
                ? StratocraftUiStyleHelper.AccentCrimson
                : StratocraftUiStyleHelper.AccentAmber;
            summary.style.marginBottom = 14;

            _worldDetailPane.Add(title);
            _worldDetailPane.Add(summary);

            if (!slot.Metadata.IsCorrupted)
            {
                _worldDetailPane.Add(StratocraftUiStyleHelper.CreateButton("▶  Dünyayı Başlat (Tek Oyunculu)", () =>
                {
                    _slotManager.TouchLastPlayed(slot.Metadata.WorldId);
                    _nav.StartSingleplayerWorld(slot);
                }, "primary", centered: true));

                _worldDetailPane.Add(StratocraftUiStyleHelper.CreateButton("👥  Arkadaşlara Aç (Listen-Server)", () =>
                {
                    _onHostWorldRequested(slot);
                }, "amber", centered: true));

                _worldDetailPane.Add(StratocraftUiStyleHelper.CreateButton("⚙  Kuralları Düzenle (6 Sekme)", () =>
                {
                    _creationVm.BeginEditExistingWorld(slot.Metadata.WorldId, slot.Rules);
                    RefreshArkEditor();
                    _nav.NavigateTo(MenuScreenState.CreateWorld);
                }, "default", centered: true));
            }

            _worldDetailPane.Add(StratocraftUiStyleHelper.CreateButton("💾  Yedekle (_backups/)", () =>
            {
                if (_slotManager.BackupWorld(slot.Metadata.WorldId, out string backupPath))
                {
                    _nav.ToastFeed.Publish("Yedek alındı: " + backupPath, 4.0f);
                }
            }, "default", centered: true));

            var renameField = new TextField("Yeni Ad") { value = slot.Metadata.DisplayName, maxLength = 48 };
            renameField.style.marginTop = 8;
            renameField.style.marginBottom = 6;
            _worldDetailPane.Add(renameField);
            _worldDetailPane.Add(StratocraftUiStyleHelper.CreateButton("Yeniden Adlandır", () =>
            {
                if (_slotManager.RenameWorld(slot.Metadata.WorldId, renameField.value))
                {
                    _nav.ToastFeed.Publish("Dünya adı güncellendi.", 3.0f);
                    RefreshWorldList();
                }
            }, "default", centered: true));

            var deleteConfirmField = new TextField("Silme Onayı (Adı Yaz)") { value = string.Empty };
            deleteConfirmField.style.marginTop = 8;
            deleteConfirmField.style.marginBottom = 6;
            _worldDetailPane.Add(deleteConfirmField);
            _worldDetailPane.Add(StratocraftUiStyleHelper.CreateButton("🗑  Dünyayı Kalıcı Sil", () =>
            {
                if (_slotManager.DeleteWorldWithConfirmation(slot.Metadata.WorldId, deleteConfirmField.value))
                {
                    _nav.ToastFeed.Publish("Dünya güvenli biçimde silindi.", 3.5f, isWarning: true);
                    _selectedWorld = null;
                    RefreshWorldList();
                }
                else
                {
                    _nav.ToastFeed.Publish("Silmek için dünya adını eksiksiz yazmalısınız.", 3.5f, isWarning: true);
                }
            }, "danger", centered: true));
        }

        private VisualElement BuildCreateWorldScreen()
        {
            VisualElement screen = StratocraftUiStyleHelper.CreateScreenContainer(dimmedBackdrop: true);
            screen.Add(StratocraftUiStyleHelper.CreateHeaderBar(
                "ARK Tarzı Gelişmiş Dünya Kuralları (6 Sekme)",
                "5 hazır şablon + kaydırıcılar + doğrudan sayısal giriş + JSON içe/dışa aktarım",
                () => _nav.NavigateBack()));

            VisualElement container = StratocraftUiStyleHelper.CreatePanel(16f);
            container.style.flexGrow = 1;
            container.style.minHeight = 0;

            _arkPresetBar.style.flexDirection = FlexDirection.Row;
            _arkPresetBar.style.flexWrap = Wrap.Wrap;
            _arkPresetBar.style.alignItems = Align.Center;
            _arkPresetBar.style.marginBottom = 10;

            _arkTabStrip.AddToClassList("sc-tab-strip");
            _arkTabStrip.style.flexDirection = FlexDirection.Row;
            _arkTabStrip.style.flexWrap = Wrap.Wrap;
            _arkTabStrip.style.marginBottom = 10;

            _arkTabContent.style.flexGrow = 1;
            _arkTabContent.style.minHeight = 0;

            var footer = new VisualElement();
            footer.style.flexDirection = FlexDirection.Row;
            footer.style.justifyContent = Justify.SpaceBetween;
            footer.style.alignItems = Align.Center;
            footer.style.marginTop = 12;

            var utilityBtns = new VisualElement();
            utilityBtns.style.flexDirection = FlexDirection.Row;
            utilityBtns.Add(StratocraftUiStyleHelper.CreateButton("JSON Kopyala", () =>
            {
                GUIUtility.systemCopyBuffer = _creationVm.ExportRulesJson();
                _nav.ToastFeed.Publish("WorldRulesConfig JSON panoya kopyalandı.", 3.0f);
            }, "default", centered: true));

            Button importBtn = StratocraftUiStyleHelper.CreateButton("Panodan İçe Aktar", () =>
            {
                if (_creationVm.TryImportRulesJson(GUIUtility.systemCopyBuffer, out string err))
                {
                    _nav.ToastFeed.Publish("Dünya kuralları panodan içe aktarıldı.", 3.0f);
                }
                else
                {
                    _nav.ToastFeed.Publish("İçe aktarma hatası: " + err, 4.0f, isWarning: true);
                }
            }, "default", centered: true);
            importBtn.style.marginLeft = 8;
            utilityBtns.Add(importBtn);

            Button resetBtn = StratocraftUiStyleHelper.CreateButton("Varsayılana Sıfırla", () => _creationVm.ResetToDefaults(), "default", centered: true);
            resetBtn.style.marginLeft = 8;
            utilityBtns.Add(resetBtn);

            _arkConfirmBtn.style.marginBottom = 0;
            footer.Add(utilityBtns);
            footer.Add(_arkConfirmBtn);

            container.Add(_arkPresetBar);
            container.Add(_arkTabStrip);
            container.Add(_arkTabContent);
            container.Add(footer);

            screen.Add(container);
            return screen;
        }

        public void RefreshArkEditor()
        {
            WorldRulesConfig r = _creationVm.WorkingRules;
            string lang = _nav.UserSettings.GameplayAndHud.LanguageCode;

            _arkConfirmBtn.text = _creationVm.IsEditingExistingWorld
                ? "Kuralları Kaydet"
                : "Dünyayı Oluştur ve Başlat";

            // 5 Preset + Ozel rozeti
            _arkPresetBar.Clear();
            WorldPresetKind[] presets =
            {
                WorldPresetKind.Gercekci,
                WorldPresetKind.Standart,
                WorldPresetKind.Rahat,
                WorldPresetKind.Hardcore,
                WorldPresetKind.Yaratici
            };

            for (int i = 0; i < presets.Length; i++)
            {
                WorldPresetKind p = presets[i];
                bool active = r.ActivePreset == p;
                _arkPresetBar.Add(StratocraftUiStyleHelper.CreateTabButton(
                    LocalizationTableTrEn.GetPresetDisplayName(p, lang),
                    active,
                    () => _creationVm.ApplyPreset(p)));
            }

            _arkPresetStatusLabel.text = "Aktif Profil: " + LocalizationTableTrEn.GetPresetDisplayName(r.ActivePreset, lang);
            _arkPresetStatusLabel.style.color = StratocraftUiStyleHelper.AccentAmber;
            _arkPresetStatusLabel.style.marginLeft = 12;
            _arkPresetBar.Add(_arkPresetStatusLabel);

            // 6 Sekme seridi
            _arkTabStrip.Clear();
            string[] tabKeys =
            {
                "ark.tab.world",
                "ark.tab.survival",
                "ark.tab.construction",
                "ark.tab.disasters",
                "ark.tab.combat",
                "ark.tab.clan"
            };

            for (int i = 0; i < tabKeys.Length; i++)
            {
                int tabIdx = i;
                _arkTabStrip.Add(StratocraftUiStyleHelper.CreateTabButton(
                    LocalizationTableTrEn.Get(tabKeys[i], lang),
                    _creationVm.ActiveTabIndex == tabIdx,
                    () => _creationVm.SelectTab(tabIdx)));
            }

            // Aktif sekme icerigi
            _arkTabContent.Clear();
            switch (_creationVm.ActiveTabIndex)
            {
                case 0: BuildTab1World(r); break;
                case 1: BuildTab2Survival(r); break;
                case 2: BuildTab3Construction(r); break;
                case 3: BuildTab4Disasters(r); break;
                case 4: BuildTab5Combat(r); break;
                default: BuildTab6ClanPvp(r); break;
            }
        }

        private void BuildTab1World(WorldRulesConfig r)
        {
            var nameField = new TextField("Dünya Adı") { value = r.WorldDisplayName, maxLength = 48 };
            nameField.style.marginBottom = 8;
            nameField.RegisterValueChangedCallback(evt => _creationVm.MutateRule(x => x.WorldDisplayName = evt.newValue));
            _arkTabContent.Add(nameField);

            var seedRow = new VisualElement();
            seedRow.style.flexDirection = FlexDirection.Row;
            seedRow.style.alignItems = Align.Center;
            seedRow.style.marginBottom = 8;

            var seedField = new TextField(_creationVm.IsWorldSeedLocked ? "🔒 Dünya Tohumu (Seed)" : "Dünya Tohumu (Seed)")
            {
                value = r.WorldSeed.ToString(CultureInfo.InvariantCulture)
            };
            seedField.style.flexGrow = 1;
            seedField.SetEnabled(!_creationVm.IsWorldSeedLocked);
            seedField.RegisterCallback<FocusOutEvent>(_ => _creationVm.SetSeedFromText(seedField.value));

            Button diceBtn = StratocraftUiStyleHelper.CreateButton("🎲 Zar", () => _creationVm.RandomizeSeed(), "amber", centered: true);
            diceBtn.style.marginLeft = 8;
            diceBtn.style.marginBottom = 0;
            diceBtn.SetEnabled(!_creationVm.IsWorldSeedLocked);

            seedRow.Add(seedField);
            seedRow.Add(diceBtn);
            _arkTabContent.Add(seedRow);

            _arkTabContent.Add(StratocraftUiStyleHelper.CreateChoiceRow(
                "Ada Ölçeği", "Üretim sonrası kilitlenir",
                new List<string> { "Küçük", "Standart", "Büyük", "Kıta" },
                (int)r.IslandScale,
                idx => _creationVm.MutateRule(x => x.IslandScale = (IslandScaleKind)idx),
                isLocked: _creationVm.IsIslandScaleLocked));

            _arkTabContent.Add(StratocraftUiStyleHelper.CreateArkFloatSliderRow(
                "Biyom Ölçeği", "Biyom bölgelerinin yayılım katsayısı",
                r.BiomScale, 0.25f, 4.00f, "x",
                v => _creationVm.MutateRule(x => x.BiomScale = v)));

            _arkTabContent.Add(StratocraftUiStyleHelper.CreateArkFloatSliderRow(
                "Dünya Boyutu (km)", "Toplam yüzen ada kuşağı yarıçapı",
                r.WorldSizeKm, 2.0f, 32.0f, " km",
                v => _creationVm.MutateRule(x => x.WorldSizeKm = v),
                isLocked: _creationVm.IsIslandScaleLocked));

            _arkTabContent.Add(StratocraftUiStyleHelper.CreateArkFloatSliderRow(
                "Gün / Gece Süresi", "1 tam oyun gününün dakika cinsinden süresi",
                r.DayNightCycleMinutes, 10f, 120f, " dk",
                v => _creationVm.MutateRule(x => x.DayNightCycleMinutes = v)));

            _arkTabContent.Add(StratocraftUiStyleHelper.CreateChoiceRow(
                "Başlangıç Mevsimi", "İlk doğuş iklimi",
                new List<string> { "İlkbahar", "Yaz", "Sonbahar", "Kış" },
                (int)r.StartingSeason,
                idx => _creationVm.MutateRule(x => x.StartingSeason = (StartingSeasonKind)idx)));

            _arkTabContent.Add(StratocraftUiStyleHelper.CreateArkFloatSliderRow(
                "Küresel Sıcaklık Ofseti", "İklim denge kayması (-10 °C .. +10 °C)",
                r.GlobalClimateTempOffsetC, -10f, 10f, " °C",
                v => _creationVm.MutateRule(x => x.GlobalClimateTempOffsetC = v)));

            _arkTabContent.Add(StratocraftUiStyleHelper.CreateArkFloatSliderRow(
                "Kaynak Bolluğu", "Maden damarı, orman ve taş yoğunluğu",
                r.ResourceAbundanceMultiplier, 0.25f, 5.00f, "x",
                v => _creationVm.MutateRule(x => x.ResourceAbundanceMultiplier = v)));

            _arkTabContent.Add(StratocraftUiStyleHelper.CreateToggleRow(
                "Host Zaman Ölçeği İzni (1x–600x)", "Yalnızca tek oyunculu veya Host/Admin değiştirebilir",
                r.AllowHostTimeScaleControl,
                v => _creationVm.MutateRule(x => x.AllowHostTimeScaleControl = v)));
        }

        private void BuildTab2Survival(WorldRulesConfig r)
        {
            _arkTabContent.Add(StratocraftUiStyleHelper.CreateToggleRow(
                "Çevre Etkileri (Üşüme / Sıcak / Boğulma)", "Termal ve sıvı tehlike simülasyonu",
                r.EnableEnvironmentalEffects,
                v => _creationVm.MutateRule(x => x.EnableEnvironmentalEffects = v)));

            _arkTabContent.Add(StratocraftUiStyleHelper.CreateArkFloatSliderRow(
                "Açlık / Kalori Tüketimi", "Metabolizma ve efor kalori tüketimi",
                r.CalorieDrainMultiplier, 0.00f, 3.00f, "x",
                v => _creationVm.MutateRule(x => x.CalorieDrainMultiplier = v)));

            _arkTabContent.Add(StratocraftUiStyleHelper.CreateArkFloatSliderRow(
                "Susuzluk Tüketimi", "Sıcaklık ve efor sıvı kaybı",
                r.ThirstDrainMultiplier, 0.00f, 3.00f, "x",
                v => _creationVm.MutateRule(x => x.ThirstDrainMultiplier = v)));

            _arkTabContent.Add(StratocraftUiStyleHelper.CreateArkFloatSliderRow(
                "Sıcaklık Şiddeti", "Hipotermi / hipertermi hız çarpanı",
                r.BodyTempSensitivityMultiplier, 0.00f, 3.00f, "x",
                v => _creationVm.MutateRule(x => x.BodyTempSensitivityMultiplier = v)));

            _arkTabContent.Add(StratocraftUiStyleHelper.CreateArkFloatSliderRow(
                "Yağmurda Bozulma Çarpanı", "Yağış altında bağlayıcı ve malzeme yıpranması",
                r.RainSpoilageMultiplier, 0.00f, 3.00f, "x",
                v => _creationVm.MutateRule(x => x.RainSpoilageMultiplier = v)));

            _arkTabContent.Add(StratocraftUiStyleHelper.CreateArkIntSliderRow(
                "Başlangıç Canı (HP)", "Oyuncu başlangıç sağlık puanı",
                r.StartingHp, 50, 500, " HP",
                v => _creationVm.MutateRule(x => x.StartingHp = v)));

            _arkTabContent.Add(StratocraftUiStyleHelper.CreateArkFloatSliderRow(
                "Stamina Tüketimi", "Koşu, kazı ve dövüş efor tüketimi",
                r.StaminaDrainMultiplier, 0.00f, 2.00f, "x",
                v => _creationVm.MutateRule(x => x.StaminaDrainMultiplier = v)));

            _arkTabContent.Add(StratocraftUiStyleHelper.CreateArkFloatSliderRow(
                "Doğal Can Yenilenmesi", "Dinlenme ve tokluk iyileşme hızı",
                r.NaturalHealthRegenMultiplier, 0.00f, 3.00f, "x",
                v => _creationVm.MutateRule(x => x.NaturalHealthRegenMultiplier = v)));
        }

        private void BuildTab3Construction(WorldRulesConfig r)
        {
            _arkTabContent.Add(StratocraftUiStyleHelper.CreateChoiceRow(
                "Yapısal Çökme (Two-Phase Collapse)", "Dial's Bucket + Tributary Load DAG",
                new List<string> { "Tam Fizik", "Esnek", "Kapalı" },
                (int)r.StructuralCollapseMode,
                idx => _creationVm.MutateRule(x => x.StructuralCollapseMode = (CollapseRuleMode)idx)));

            _arkTabContent.Add(StratocraftUiStyleHelper.CreateArkFloatSliderRow(
                "Yapısal Yük Dayanımı", "Kereste/taş/beton kırılma eşiği çarpanı",
                r.StructuralLoadStrengthMultiplier, 0.50f, 3.00f, "x",
                v => _creationVm.MutateRule(x => x.StructuralLoadStrengthMultiplier = v)));

            _arkTabContent.Add(StratocraftUiStyleHelper.CreateArkFloatSliderRow(
                "Harç & Beton Kürlenme Hızı", "Islak harç/beton priz alma süresi çarpanı",
                r.MortarAndConcreteCuringMultiplier, 0.05f, 3.00f, "x",
                v => _creationVm.MutateRule(x => x.MortarAndConcreteCuringMultiplier = v)));

            _arkTabContent.Add(StratocraftUiStyleHelper.CreateArkFloatSliderRow(
                "Taşıma Ağırlığı Kapasitesi", "Elle ve el arabası taşıma ağırlık tavanı",
                r.CarryWeightCapacityMultiplier, 0.50f, 5.00f, "x",
                v => _creationVm.MutateRule(x => x.CarryWeightCapacityMultiplier = v)));

            _arkTabContent.Add(StratocraftUiStyleHelper.CreateToggleRow(
                "Ağırlık Yavaşlaması (Encumbrance)", "Aşırı yükte hız ve stamina kısıtı",
                r.EncumbranceEnabled,
                v => _creationVm.MutateRule(x => x.EncumbranceEnabled = v)));

            _arkTabContent.Add(StratocraftUiStyleHelper.CreateArkFloatSliderRow(
                "İnşaat Kaynak Maliyeti", "Yapı malzemesi sarfiyat çarpanı",
                r.BuildResourceMultiplier, 0.25f, 3.00f, "x",
                v => _creationVm.MutateRule(x => x.BuildResourceMultiplier = v)));

            _arkTabContent.Add(StratocraftUiStyleHelper.CreateToggleRow(
                "Çevrimdışı Yapı Aşınması", "Bakımsız yapıların zamanla yıpranması",
                r.OfflineDecayEnabled,
                v => _creationVm.MutateRule(x => x.OfflineDecayEnabled = v)));

            _arkTabContent.Add(StratocraftUiStyleHelper.CreateToggleRow(
                "Örs Özel Silah Tasarımı (16×32×4)", "Anvil serbest silah üretimi",
                r.AllowCustomAnvilWeaponDesign,
                v => _creationVm.MutateRule(x => x.AllowCustomAnvilWeaponDesign = v)));
        }

        private void BuildTab4Disasters(WorldRulesConfig r)
        {
            _arkTabContent.Add(StratocraftUiStyleHelper.CreateArkFloatSliderRow(
                "Küresel Afet Sıklığı (12 Afet)", "0.00x tüm afetleri devre dışı bırakır",
                r.GlobalDisasterFrequencyMultiplier, 0.00f, 3.00f, "x",
                v => _creationVm.MutateRule(x => x.GlobalDisasterFrequencyMultiplier = v)));

            _arkTabContent.Add(StratocraftUiStyleHelper.CreateArkFloatSliderRow(
                "Afet Hasar Çarpanı", "Meteor, deprem, fırtına ve volkan hasarı",
                r.GlobalDisasterDamageMultiplier, 0.25f, 3.00f, "x",
                v => _creationVm.MutateRule(x => x.GlobalDisasterDamageMultiplier = v)));

            _arkTabContent.Add(StratocraftUiStyleHelper.CreateArkIntSliderRow(
                "Kanlı Ay Aralığı (Gün)", "0 = Kapalı, Anayasa varsayılanı = 3 gün",
                r.BloodMoonIntervalDays, 0, 14, " gün",
                v => _creationVm.MutateRule(x => x.BloodMoonIntervalDays = v)));

            _arkTabContent.Add(StratocraftUiStyleHelper.CreateToggleRow(
                "Afet Titanları (30k–100k HP)", "Devasa ufuk titanlarının doğmasına izin ver",
                r.EnableDisasterTitans,
                v => _creationVm.MutateRule(x => x.EnableDisasterTitans = v)));

            _arkTabContent.Add(StratocraftUiStyleHelper.CreateArkFloatSliderRow(
                "Titan HP / SGP Ölçeği", "Oyuncu sayısına göre dinamik Titan can ölçeği",
                r.TitanSgpScaleMultiplier, 0.50f, 5.00f, "x",
                v => _creationVm.MutateRule(x => x.TitanSgpScaleMultiplier = v)));

            _arkTabContent.Add(StratocraftUiStyleHelper.CreateArkFloatSliderRow(
                "Hava Oynaklığı / Aşırı Hava", "Tipi, yıldırım fırtınası ve sıcak dalgası sıklığı",
                r.ExtremeWeatherFrequencyMultiplier, 0.00f, 3.00f, "x",
                v => _creationVm.MutateRule(x => x.ExtremeWeatherFrequencyMultiplier = v)));
        }

        private void BuildTab5Combat(WorldRulesConfig r)
        {
            _arkTabContent.Add(StratocraftUiStyleHelper.CreateChoiceRow(
                "Savaş Zorluk Önayarları", "Canlı çarpanlarını toplu günceller",
                new List<string> { "Barışçıl (0.00x)", "Kolay (0.70x)", "Normal (1.00x)", "Zor (1.45x)", "Kabus (2.00x)", "Özel" },
                r.CombatDifficultySubPreset,
                idx => { if (idx <= 4) _creationVm.ApplyCombatSubPreset(idx); }));

            _arkTabContent.Add(StratocraftUiStyleHelper.CreateArkFloatSliderRow(
                "Canlı Agresifliği", "0.00x kesin barışçıl (asla 1.0x'e ezilmez!)",
                r.CreatureAggressionMultiplier, 0.00f, 3.00f, "x",
                v => _creationVm.MutateRule(x => x.CreatureAggressionMultiplier = v)));

            _arkTabContent.Add(StratocraftUiStyleHelper.CreateArkFloatSliderRow(
                "Canlı Can (HP) Çarpanı", "Yabani canlı ve boss sağlık çarpanı",
                r.CreatureHealthMultiplier, 0.25f, 4.00f, "x",
                v => _creationVm.MutateRule(x => x.CreatureHealthMultiplier = v)));

            _arkTabContent.Add(StratocraftUiStyleHelper.CreateArkFloatSliderRow(
                "Canlı Hasar Çarpanı", "Yabani canlı saldırı gücü",
                r.CreatureDamageMultiplier, 0.00f, 4.00f, "x",
                v => _creationVm.MutateRule(x => x.CreatureDamageMultiplier = v)));

            _arkTabContent.Add(StratocraftUiStyleHelper.CreateArkFloatSliderRow(
                "Oyuncu Hasar Çarpanı", "240 Hz yönlü yakın dövüş ve menzilli hasar",
                r.PlayerCombatDamageMultiplier, 0.50f, 5.00f, "x",
                v => _creationVm.MutateRule(x => x.PlayerCombatDamageMultiplier = v)));

            _arkTabContent.Add(StratocraftUiStyleHelper.CreateToggleRow(
                "Dost Ateşi (Friendly Fire)", "Klan üyeleri birbirine hasar verebilir",
                r.FriendlyFire,
                v => _creationVm.MutateRule(x => x.FriendlyFire = v)));

            _arkTabContent.Add(StratocraftUiStyleHelper.CreateToggleRow(
                "Tek Can (Hardcore Permadeath)", "Ölümde izleyici / kalıcı kilit",
                r.HardcorePermadeath,
                v => _creationVm.MutateRule(x => x.HardcorePermadeath = v)));
        }

        private void BuildTab6ClanPvp(WorldRulesConfig r)
        {
            _arkTabContent.Add(StratocraftUiStyleHelper.CreateChoiceRow(
                "PvP Kuralı", "Oyuncular arası hasar modu",
                new List<string> { "Kapalı (PvE)", "Yalnızca Klan Savaşı", "Tam PvP", "Planlı PvP" },
                (int)r.PvpMode,
                idx => _creationVm.MutateRule(x => x.PvpMode = (PvpRuleMode)idx)));

            _arkTabContent.Add(StratocraftUiStyleHelper.CreateChoiceRow(
                "Ölüm-Ganimet Kuralı (Mod 1 / 2 / 3)", "Anayasa 3 kademeli ölüm cezası",
                new List<string> { "Mod 1: Envanter Düşer", "Mod 2: Tam Yağma", "Mod 3: Eşya Korunur" },
                Math.Clamp((int)r.DeathLootMode - 1, 0, 2),
                idx => _creationVm.MutateRule(x => x.DeathLootMode = (DeathLootRuleMode)(idx + 1))));

            _arkTabContent.Add(StratocraftUiStyleHelper.CreateToggleRow(
                "Çevrimdışı Klan Kalkanı", "3-yollu IsSiegeable çevrimdışı koruma",
                r.OfflineRaidShieldEnabled,
                v => _creationVm.MutateRule(x => x.OfflineRaidShieldEnabled = v)));

            _arkTabContent.Add(StratocraftUiStyleHelper.CreateArkIntSliderRow(
                "Çevrimdışı Kalkan Süresi (Saat)", "0..168 saat (0..7 gün)",
                r.OfflineClanShieldHours, 0, 168, " sa",
                v => _creationVm.MutateRule(x => x.OfflineClanShieldHours = v)));

            _arkTabContent.Add(StratocraftUiStyleHelper.CreateArkIntSliderRow(
                "Maksimum Klan Üyesi", "1..100 üye",
                r.MaxClanMembers, 1, 100, " üye",
                v => _creationVm.MutateRule(x => x.MaxClanMembers = v)));

            _arkTabContent.Add(StratocraftUiStyleHelper.CreateChoiceRow(
                "Evcil Hayvan Limiti (Pet Cap)", "Anayasa varsayılanı: Sınırsız (DES + VAT)",
                new List<string> { "Sınırsız (Anayasa)", "Dengeli", "Kısıtlı" },
                (int)r.PetCapMode,
                idx => _creationVm.MutateRule(x => x.PetCapMode = (PetCapRuleMode)idx)));
        }

        private void CommitCreateOrEditWorld()
        {
            if (_creationVm.IsEditingExistingWorld)
            {
                if (_slotManager.UpdateWorldRules(_creationVm.EditingWorldId, _creationVm.WorkingRules, preserveLockedGenerationFields: true))
                {
                    _nav.ToastFeed.Publish("Dünya kuralları kaydedildi.", 3.0f);
                    RefreshWorldList();
                    _nav.NavigateBack();
                }

                return;
            }

            WorldSlotEntry created = _slotManager.CreateWorld(_creationVm.WorkingRules.WorldDisplayName, _creationVm.WorkingRules);
            _selectedWorld = created;
            RefreshWorldList();
            _nav.StartSingleplayerWorld(created);
        }
    }
}
#endif
