#if UNITY_5_3_OR_NEWER
#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UIElements;
using Stratocraft.UI.Config;
using Stratocraft.UI.ViewModels;

namespace Stratocraft.UI.Toolkit.Screens
{
    /// <summary>
    /// Ana Giris Menusu (canli 3B arka plan ustu seffaf pencere), Profil/Karakter ve Surum/Hakkinda gorunumleri.
    /// </summary>
    public sealed class MainMenuAndProfileView
    {
        private readonly MainMenuNavigationViewModel _nav;
        private readonly Action _onProfileSaved;

        private Button? _continueButton;
        private Label? _continueSubLabel;
        private Label? _profileCornerLabel;

        public VisualElement MainMenuRoot { get; }
        public VisualElement ProfileRoot { get; }
        public VisualElement AboutRoot { get; }

        public MainMenuAndProfileView(MainMenuNavigationViewModel nav, Action onProfileSaved)
        {
            _nav = nav;
            _onProfileSaved = onProfileSaved;

            MainMenuRoot = BuildMainMenuScreen();
            ProfileRoot = BuildProfileScreen();
            AboutRoot = BuildAboutScreen();
        }

        public void RefreshDynamicState()
        {
            string lang = _nav.UserSettings.GameplayAndHud.LanguageCode;
            if (_continueButton != null && _continueSubLabel != null)
            {
                bool hasContinue = _nav.HasContinueTarget;
                _continueButton.style.display = hasContinue ? DisplayStyle.Flex : DisplayStyle.None;
                _continueSubLabel.text = _nav.ContinueSummaryText;
            }

            if (_profileCornerLabel != null)
            {
                string uuidShort = _nav.UserSettings.Profile.PlayerDeterministicUuid.Length >= 8
                    ? _nav.UserSettings.Profile.PlayerDeterministicUuid.Substring(0, 8)
                    : _nav.UserSettings.Profile.PlayerDeterministicUuid;
                _profileCornerLabel.text = _nav.UserSettings.Profile.PlayerDisplayName + " · #" + uuidShort + " [" + lang + "]";
            }
        }

        private VisualElement BuildMainMenuScreen()
        {
            // Canli 3B kamera arka plani tam gorunur (dimmed=false)
            VisualElement screen = StratocraftUiStyleHelper.CreateScreenContainer(dimmedBackdrop: false);
            string lang = _nav.UserSettings.GameplayAndHud.LanguageCode;

            // Ust serit: Sol ust marka + sag ust profil rozeti
            var topBar = new VisualElement();
            topBar.style.flexDirection = FlexDirection.Row;
            topBar.style.justifyContent = Justify.SpaceBetween;
            topBar.style.alignItems = Align.FlexStart;

            var brandBox = new VisualElement();
            var title = new Label(LocalizationTableTrEn.Get("menu.title", lang));
            title.AddToClassList("sc-title-hero");
            title.style.fontSize = 42;
            title.style.unityFontStyleAndWeight = FontStyle.Bold;
            title.style.color = StratocraftUiStyleHelper.TextPrimary;
            title.style.letterSpacing = 5;

            var subtitle = new Label(LocalizationTableTrEn.Get("menu.subtitle", lang));
            subtitle.AddToClassList("sc-subtitle-hero");
            subtitle.style.fontSize = 12;
            subtitle.style.color = StratocraftUiStyleHelper.AccentAmber;
            subtitle.style.letterSpacing = 2;

            var versionBtn = new Button(() => _nav.NavigateTo(MenuScreenState.About))
            {
                text = "v0.9.0-R7.5 · Anayasa Çekirdeği ⓘ",
                focusable = true
            };
            versionBtn.style.backgroundColor = new Color(0.06f, 0.09f, 0.13f, 0.72f);
            versionBtn.style.color = StratocraftUiStyleHelper.TextSecondary;
            versionBtn.style.borderTopWidth = 1;
            versionBtn.style.borderBottomWidth = 1;
            versionBtn.style.borderLeftWidth = 1;
            versionBtn.style.borderRightWidth = 1;
            versionBtn.style.borderTopColor = StratocraftUiStyleHelper.BorderSubtle;
            versionBtn.style.borderBottomColor = StratocraftUiStyleHelper.BorderSubtle;
            versionBtn.style.borderLeftColor = StratocraftUiStyleHelper.BorderSubtle;
            versionBtn.style.borderRightColor = StratocraftUiStyleHelper.BorderSubtle;
            versionBtn.style.borderTopLeftRadius = 6;
            versionBtn.style.borderTopRightRadius = 6;
            versionBtn.style.borderBottomLeftRadius = 6;
            versionBtn.style.borderBottomRightRadius = 6;
            versionBtn.style.marginTop = 6;
            versionBtn.style.paddingLeft = 10;
            versionBtn.style.paddingRight = 10;
            versionBtn.style.height = 26;

            brandBox.Add(title);
            brandBox.Add(subtitle);
            brandBox.Add(versionBtn);

            var profilePill = StratocraftUiStyleHelper.CreatePanel(10f);
            profilePill.style.flexDirection = FlexDirection.Row;
            profilePill.style.alignItems = Align.Center;
            _profileCornerLabel = new Label(_nav.UserSettings.Profile.PlayerDisplayName);
            _profileCornerLabel.style.color = StratocraftUiStyleHelper.TextPrimary;
            _profileCornerLabel.style.fontSize = 13;
            _profileCornerLabel.style.unityFontStyleAndWeight = FontStyle.Bold;
            profilePill.Add(_profileCornerLabel);

            topBar.Add(brandBox);
            topBar.Add(profilePill);

            // Orta bolum: Sol dikey navigasyon sutunu (duyarli min/max genislik)
            VisualElement navCard = StratocraftUiStyleHelper.CreatePanel(18f);
            navCard.style.width = 330;
            navCard.style.maxWidth = Length.Percent(38);
            navCard.style.backgroundColor = StratocraftUiStyleHelper.BgGlass;

            // Kosullu Hizli Devam Et karti
            _continueButton = StratocraftUiStyleHelper.CreateButton(string.Empty, () => _nav.TriggerContinue(), "primary");
            _continueButton.style.height = 56;
            _continueButton.style.flexDirection = FlexDirection.Column;
            _continueButton.style.alignItems = Align.FlexStart;
            _continueButton.style.justifyContent = Justify.Center;
            var contTitle = new Label("▶  " + LocalizationTableTrEn.Get("menu.continue", lang));
            contTitle.style.fontSize = 15;
            contTitle.style.unityFontStyleAndWeight = FontStyle.Bold;
            contTitle.style.color = Color.white;
            _continueSubLabel = new Label(string.Empty);
            _continueSubLabel.style.fontSize = 11;
            _continueSubLabel.style.color = StratocraftUiStyleHelper.TextSecondary;
            _continueButton.Add(contTitle);
            _continueButton.Add(_continueSubLabel);

            navCard.Add(_continueButton);
            navCard.Add(StratocraftUiStyleHelper.CreateButton("Tek Oyunculu", () => _nav.NavigateTo(MenuScreenState.Singleplayer), "amber"));
            navCard.Add(StratocraftUiStyleHelper.CreateButton("Arkadaşlarla Oyna", () => _nav.NavigateTo(MenuScreenState.PlayWithFriends)));
            navCard.Add(StratocraftUiStyleHelper.CreateButton("Çok Oyunculu (Sunucular)", () => _nav.NavigateTo(MenuScreenState.ServerBrowser)));
            navCard.Add(StratocraftUiStyleHelper.CreateButton("Ayarlar", () => _nav.NavigateTo(MenuScreenState.Settings)));
            navCard.Add(StratocraftUiStyleHelper.CreateButton("Profil ve Karakter", () => _nav.NavigateTo(MenuScreenState.Profile)));
            navCard.Add(StratocraftUiStyleHelper.CreateButton("Hakkında", () => _nav.NavigateTo(MenuScreenState.About)));
            navCard.Add(StratocraftUiStyleHelper.CreateButton("Çıkış", () => _nav.RequestQuitGame(), "danger"));

            // Alt serit: Klavye gezinme ve butce ozeti
            var footer = new VisualElement();
            footer.style.flexDirection = FlexDirection.Row;
            footer.style.justifyContent = Justify.SpaceBetween;
            footer.style.alignItems = Align.Center;

            var hint = new Label("[↑/↓/Tab] Seç  ·  [Enter] Onayla  ·  [Esc] Geri");
            hint.style.color = StratocraftUiStyleHelper.TextSecondary;
            hint.style.fontSize = 12;

            var budget = new Label("UI Toolkit +0.0 MB VRAM · 0 B/kare GC · Unity 6");
            budget.style.color = StratocraftUiStyleHelper.AccentEmerald;
            budget.style.fontSize = 12;

            footer.Add(hint);
            footer.Add(budget);

            screen.Add(topBar);
            screen.Add(navCard);
            screen.Add(footer);
            return screen;
        }

        private VisualElement BuildProfileScreen()
        {
            VisualElement screen = StratocraftUiStyleHelper.CreateScreenContainer(dimmedBackdrop: true);
            screen.Add(StratocraftUiStyleHelper.CreateHeaderBar(
                "Profil ve Karakter",
                "Deterministik Oyuncu Kimliği, Zırh Silueti ve Oturum İstatistikleri",
                () => _nav.NavigateBack()));

            VisualElement panel = StratocraftUiStyleHelper.CreatePanel(20f);
            panel.style.maxWidth = 680;
            panel.style.flexGrow = 1;

            var nameField = new TextField("Oyuncu Adı")
            {
                value = _nav.UserSettings.Profile.PlayerDisplayName,
                maxLength = 32
            };
            nameField.style.marginBottom = 12;

            var uuidLabel = new Label("Yerel UUID: " + _nav.UserSettings.Profile.PlayerDeterministicUuid);
            uuidLabel.style.color = StratocraftUiStyleHelper.AccentAmber;
            uuidLabel.style.marginBottom = 12;

            var armorChoices = new List<string>
            {
                "0 — Gezgin Keteni (Hafif)",
                "1 — Deri İzci Takımı",
                "2 — Zincir Zırh (Orta)",
                "3 — Plaka Şövalye (Ağır)",
                "4 — Usta Mimar Önlüğü",
                "5 — Kuşatma Mühendisi"
            };

            int selectedArmor = _nav.UserSettings.Profile.ArmorPreviewPreset;
            VisualElement armorRow = StratocraftUiStyleHelper.CreateChoiceRow(
                "Karakter Görünüm Önayarları",
                "3 katmanlı zırh önizleme profili",
                armorChoices,
                selectedArmor,
                idx => selectedArmor = idx);

            long hours = _nav.UserSettings.Profile.TotalPlaySeconds / 3600;
            long mins = (_nav.UserSettings.Profile.TotalPlaySeconds % 3600) / 60;
            var stats = new Label(string.Format(
                CultureInfo.InvariantCulture,
                "Toplam Oynama Süresi: {0} sa {1} dk  ·  Son Sunucu: {2}",
                hours,
                mins,
                string.IsNullOrEmpty(_nav.UserSettings.Profile.LastConnectedServerAddress)
                    ? "(Yok)"
                    : _nav.UserSettings.Profile.LastConnectedServerAddress));
            stats.style.color = StratocraftUiStyleHelper.TextSecondary;
            stats.style.marginTop = 10;
            stats.style.marginBottom = 16;

            Button saveBtn = StratocraftUiStyleHelper.CreateButton("Profili Kaydet", () =>
            {
                UserSettingsConfig copy = _nav.UserSettings.Clone();
                string previousName = copy.Profile.PlayerDisplayName;
                copy.Profile.PlayerDisplayName = nameField.value;
                copy.Profile.ArmorPreviewPreset = selectedArmor;
                copy.Profile.ClampAndValidate();
                if (!string.Equals(previousName, copy.Profile.PlayerDisplayName, StringComparison.Ordinal))
                {
                    copy.Profile.PlayerDeterministicUuid = PlayerProfileSettings.GenerateDeterministicUuid(copy.Profile.PlayerDisplayName);
                }
                _nav.ApplyUserSettings(copy);
                uuidLabel.text = "Yerel UUID: " + _nav.UserSettings.Profile.PlayerDeterministicUuid;
                _onProfileSaved();
                _nav.ToastFeed.Publish("Oyuncu profili kaydedildi.", 3.0f);
            }, "primary", centered: true);

            panel.Add(nameField);
            panel.Add(uuidLabel);
            panel.Add(armorRow);
            panel.Add(stats);
            panel.Add(saveBtn);

            screen.Add(panel);
            screen.Add(new VisualElement());
            return screen;
        }

        private VisualElement BuildAboutScreen()
        {
            VisualElement screen = StratocraftUiStyleHelper.CreateScreenContainer(dimmedBackdrop: true);
            screen.Add(StratocraftUiStyleHelper.CreateHeaderBar(
                "Sürüm ve Hakkında",
                "Stratocraft Evrensel Oyun Tasarım ve Mantık Anayasası",
                () => _nav.NavigateBack()));

            VisualElement panel = StratocraftUiStyleHelper.CreatePanel(20f);
            panel.style.maxWidth = 760;
            panel.style.flexGrow = 1;

            var info = new Label(
                "Stratocraft — Unity 6 (URP / UI Toolkit / Saf C# MVVM)\n\n" +
                "• Mimari: 16×16×16 Alt-Chunk 64-bit Binary Greedy Meshing, İki Aşamalı Yapısal Çökme (Dial's Bucket + Tributary DAG), 240 Hz Yönlü Yakın Dövüş, 12 Küresel Afet ve 512×512 m ZoneTile Online Omurga.\n" +
                "• Performans Bütçeleri: Kaplama VRAM < 16.0 MB · Oyun RAM < 2.500 MB · Steady-State GC = 0 B/kare · 0 Error / 0 Warning.\n" +
                "• Ekran Uyumluluğu: 1280×720, 1280×800 (16:10), 1920×1080, 2560×1440, 3840×2160 (4K) ve 21:9 Ultrawide.");
            info.style.whiteSpace = WhiteSpace.Normal;
            info.style.color = StratocraftUiStyleHelper.TextPrimary;
            info.style.fontSize = 14;

            panel.Add(info);
            screen.Add(panel);
            screen.Add(new VisualElement());
            return screen;
        }
    }
}
#endif
