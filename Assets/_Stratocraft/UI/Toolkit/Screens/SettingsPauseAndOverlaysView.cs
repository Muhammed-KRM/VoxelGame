#if UNITY_5_3_OR_NEWER
#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UIElements;
using Stratocraft.UI.Config;
using Stratocraft.UI.Input;
using Stratocraft.UI.ViewModels;

namespace Stratocraft.UI.Toolkit.Screens
{
    /// <summary>
    /// 5 Sekmeli Ayarlar, Canli-Dunya ESC Duraklatma Menusu, 5 Asamali Yukleme Ekrani,
    /// NET-ERR-01..07 Yeniden Baglanma Diyalogu ve GameplayToastFeedView (DBG-UI-01 cozumu).
    /// </summary>
    public sealed class SettingsPauseAndOverlaysView
    {
        private readonly MainMenuNavigationViewModel _nav;
        private readonly Action _onPersistSettings;

        private UserSettingsConfig _draftSettings;
        private int _activeSettingsTab;
        private GameActionId? _listeningAction;
        private bool _listeningSecondary;

        private readonly VisualElement _settingsTabStrip;
        private readonly ScrollView _settingsContent;
        private readonly Label _rebindBanner;

        private readonly Label _pauseInviteLabel;
        private readonly Button _pauseCopyInviteBtn;
        private readonly Label _pauseLiveWorldNote;

        private readonly Label _loadingPhaseLabel;
        private readonly VisualElement _loadingProgressFill;
        private readonly Label _loadingTipLabel;
        private readonly Button _loadingCancelBtn;

        private readonly Label _errorCodeTitle;
        private readonly Label _errorDescription;
        private readonly Label _errorModsList;
        private readonly Button _errorRetryBtn;

        private readonly VisualElement _toastRoot;
        private readonly Label[] _toastLabels = new Label[GameplayToastFeed.MaxVisibleToasts];

        public VisualElement SettingsRoot { get; }
        public VisualElement EscPauseRoot { get; }
        public VisualElement LoadingRoot { get; }
        public VisualElement ReconnectRoot { get; }
        public VisualElement ToastOverlayRoot => _toastRoot;

        public bool IsListeningForKeybind => _listeningAction.HasValue;

        public SettingsPauseAndOverlaysView(MainMenuNavigationViewModel nav, Action onPersistSettings)
        {
            _nav = nav;
            _onPersistSettings = onPersistSettings;
            _draftSettings = nav.UserSettings.Clone();

            _settingsTabStrip = new VisualElement();
            _settingsContent = new ScrollView(ScrollViewMode.Vertical);
            _rebindBanner = new Label();

            _pauseInviteLabel = new Label();
            _pauseCopyInviteBtn = StratocraftUiStyleHelper.CreateButton("Davet Kodunu Kopyala", CopyActiveInviteCode, "amber", centered: true);
            _pauseLiveWorldNote = new Label();

            _loadingPhaseLabel = new Label();
            _loadingProgressFill = new VisualElement();
            _loadingTipLabel = new Label();
            _loadingCancelBtn = StratocraftUiStyleHelper.CreateButton("İptal Et (Esc)", () => _nav.CancelLoading(), "danger", centered: true);

            _errorCodeTitle = new Label();
            _errorDescription = new Label();
            _errorModsList = new Label();
            _errorRetryBtn = StratocraftUiStyleHelper.CreateButton("Şimdi Yeniden Dene", OnRetryReconnectClicked, "primary", centered: true);

            _toastRoot = BuildToastOverlay();
            SettingsRoot = BuildSettingsScreen();
            EscPauseRoot = BuildEscPauseScreen();
            LoadingRoot = BuildLoadingScreen();
            ReconnectRoot = BuildReconnectScreen();
        }

        public void OpenSettingsFresh()
        {
            _draftSettings = _nav.UserSettings.Clone();
            _listeningAction = null;
            RefreshSettingsView();
        }

        public void RefreshPauseAndOverlays()
        {
            // Pause
            bool isHostWithCode = _nav.IsCurrentSessionMultiplayer && _nav.IsCurrentSessionHost && !string.IsNullOrEmpty(_nav.ActiveSessionInviteCode);
            _pauseInviteLabel.style.display = isHostWithCode ? DisplayStyle.Flex : DisplayStyle.None;
            _pauseCopyInviteBtn.style.display = isHostWithCode ? DisplayStyle.Flex : DisplayStyle.None;
            _pauseInviteLabel.text = "Aktif Davet Kodu: " + _nav.ActiveSessionInviteCode;
            _pauseLiveWorldNote.text = _nav.IsCurrentSessionMultiplayer
                ? "Canlı Dünya Aktif — Çok oyunculu oturumda zaman akmaya devam eder (TimeScale = 1.0)."
                : (_nav.UserSettings.GameplayAndHud.SingleplayerEscPausesWorld
                    ? "Tek Oyunculu Duraklatma Aktif."
                    : "Canlı Dünya Aktif — Tek oyunculuda zaman akmaya devam eder.");

            // Loading
            _loadingPhaseLabel.text = string.Format(
                CultureInfo.InvariantCulture,
                "Aşama {0}/5 — {1} ({2:0}%)",
                _nav.LoadingPhaseIndex,
                _nav.LoadingPhaseText,
                _nav.LoadingProgress01 * 100f);
            _loadingProgressFill.style.width = Length.Percent(Mathf.Clamp01(_nav.LoadingProgress01) * 100f);
            _loadingTipLabel.text = _nav.LoadingTipText;
            _loadingCancelBtn.style.display = _nav.LoadingCanCancel ? DisplayStyle.Flex : DisplayStyle.None;

            // Reconnect / Error
            string lang = _nav.UserSettings.GameplayAndHud.LanguageCode;
            string tag = LocalizationTableTrEn.GetErrorCodeTag(_nav.ActiveErrorCode);
            _errorCodeTitle.text = "[" + tag + "] " + LocalizationTableTrEn.GetErrorTitle(_nav.ActiveErrorCode, lang);
            _errorDescription.text = string.IsNullOrEmpty(_nav.ActiveErrorDetails)
                ? LocalizationTableTrEn.GetErrorDescription(_nav.ActiveErrorCode, lang)
                : LocalizationTableTrEn.GetErrorDescription(_nav.ActiveErrorCode, lang) + "\n\nDetay: " + _nav.ActiveErrorDetails;

            if (_nav.MismatchedModEntries.Count > 0)
            {
                _errorModsList.style.display = DisplayStyle.Flex;
                _errorModsList.text = "Uyumsuz / Eksik Modlar:\n• " + string.Join("\n• ", _nav.MismatchedModEntries);
            }
            else
            {
                _errorModsList.style.display = DisplayStyle.None;
            }

            _errorRetryBtn.text = _nav.CanAttemptAutoReconnect
                ? string.Format(CultureInfo.InvariantCulture, "Yeniden Bağlan (Deneme {0}/{1} · {2} sn)", _nav.ReconnectAttemptCount + 1, _nav.MaxReconnectAttempts, _nav.NextReconnectDelaySeconds)
                : "Şimdi Tekrar Dene";
        }

        /// <summary>
        /// Sifir-GC sabit tus tablosu taramasi (Enum.GetValues cagirmaz! DOK2 DBG-CFG-01 cozumu).
        /// </summary>
        public void PollKeybindCaptureZeroAlloc()
        {
            if (!_listeningAction.HasValue)
            {
                return;
            }

            if (UnityEngine.Input.GetKeyDown(KeyCode.Escape))
            {
                _listeningAction = null;
                _rebindBanner.style.display = DisplayStyle.None;
                return;
            }

            int[] keys = ActionKeybindRegistry.CapturableKeyCodes;
            for (int i = 0; i < keys.Length; i++)
            {
                int kc = keys[i];
                if (UnityEngine.Input.GetKeyDown((KeyCode)kc))
                {
                    GameActionId target = _listeningAction.Value;
                    bool ok = _nav.Keybinds.TrySetBinding(target, kc, _listeningSecondary, forceSwapOnConflict: false, out KeyBindingConflict conflict);
                    if (!ok && conflict.HasConflict)
                    {
                        _nav.Keybinds.TrySetBinding(target, kc, _listeningSecondary, forceSwapOnConflict: true, out _);
                        _nav.ToastFeed.Publish(
                            "Tuş çakışması çözüldü: '" + ActionKeybindRegistry.FormatKeyCodeLabel(kc) + "' ile '" + conflict.ExistingAction + "' yer değiştirildi.",
                            4.0f,
                            isWarning: true);
                    }

                    _nav.Keybinds.WriteToControlsSettings(_draftSettings.Controls);
                    _listeningAction = null;
                    _rebindBanner.style.display = DisplayStyle.None;
                    RefreshSettingsView();
                    return;
                }
            }
        }

        public void SyncToastOverlayZeroAlloc()
        {
            GameplayToastFeed feed = _nav.ToastFeed;
            int visibleCount = _nav.UserSettings.GameplayAndHud.EnableFeedbackToasts ? feed.Count : 0;
            for (int i = 0; i < _toastLabels.Length; i++)
            {
                Label lbl = _toastLabels[i];
                if (i < visibleCount)
                {
                    GameplayToastEntry entry = feed.GetAt(i);
                    lbl.text = entry.Message;
                    lbl.style.display = DisplayStyle.Flex;
                    lbl.style.borderLeftColor = entry.IsWarning
                        ? StratocraftUiStyleHelper.AccentAmber
                        : StratocraftUiStyleHelper.AccentEmerald;
                }
                else
                {
                    lbl.style.display = DisplayStyle.None;
                }
            }
        }

        private VisualElement BuildSettingsScreen()
        {
            VisualElement screen = StratocraftUiStyleHelper.CreateScreenContainer(dimmedBackdrop: true);
            screen.Add(StratocraftUiStyleHelper.CreateHeaderBar(
                "Ayarlar (UserSettingsConfig)",
                "5 Sekmeli Kalıcı İstemci Ayarları (user_settings_v1.json) · 6 Performans Bayrağı Dahil",
                () =>
                {
                    SyncPromptSettingsLive(_nav.UserSettings.GameplayAndHud);
                    _nav.NavigateBack();
                }));

            VisualElement panel = StratocraftUiStyleHelper.CreatePanel(16f);
            panel.style.flexGrow = 1;
            panel.style.minHeight = 0;

            _settingsTabStrip.style.flexDirection = FlexDirection.Row;
            _settingsTabStrip.style.flexWrap = Wrap.Wrap;
            _settingsTabStrip.style.marginBottom = 10;

            _rebindBanner.style.display = DisplayStyle.None;
            _rebindBanner.style.backgroundColor = new Color(0.878f, 0.624f, 0.243f, 0.25f);
            _rebindBanner.style.color = Color.white;
            _rebindBanner.style.paddingLeft = 10;
            _rebindBanner.style.paddingTop = 6;
            _rebindBanner.style.paddingBottom = 6;
            _rebindBanner.style.marginBottom = 8;

            _settingsContent.style.flexGrow = 1;
            _settingsContent.style.minHeight = 0;

            var footer = new VisualElement();
            footer.style.flexDirection = FlexDirection.Row;
            footer.style.justifyContent = Justify.SpaceBetween;
            footer.style.marginTop = 10;

            Button resetBtn = StratocraftUiStyleHelper.CreateButton("Varsayılanlara Sıfırla", () =>
            {
                _draftSettings = new UserSettingsConfig();
                _draftSettings.ClampAndValidate();
                _nav.Keybinds.ResetAllToDefaults();
                _nav.Keybinds.WriteToControlsSettings(_draftSettings.Controls);
                RefreshSettingsView();
            }, "default", centered: true);
            resetBtn.style.marginBottom = 0;

            Button saveBtn = StratocraftUiStyleHelper.CreateButton("✓  Ayarları Uygula ve Kaydet", () =>
            {
                _draftSettings.ClampAndValidate();
                _nav.ApplyUserSettings(_draftSettings);
                SyncPromptSettingsLive(_nav.UserSettings.GameplayAndHud);
                _onPersistSettings();
                _nav.ToastFeed.Publish("Ayarlar user_settings_v1.json dosyasına kaydedildi.", 3.0f);
            }, "primary", centered: true);
            saveBtn.style.marginBottom = 0;

            footer.Add(resetBtn);
            footer.Add(saveBtn);

            panel.Add(_settingsTabStrip);
            panel.Add(_rebindBanner);
            panel.Add(_settingsContent);
            panel.Add(footer);

            screen.Add(panel);
            return screen;
        }

        private void RefreshSettingsView()
        {
            string lang = _nav.UserSettings.GameplayAndHud.LanguageCode;
            _settingsTabStrip.Clear();
            string[] tabKeys =
            {
                "settings.tab.graphics",
                "settings.tab.audio",
                "settings.tab.controls",
                "settings.tab.gameplay",
                "settings.tab.network"
            };

            for (int i = 0; i < tabKeys.Length; i++)
            {
                int idx = i;
                _settingsTabStrip.Add(StratocraftUiStyleHelper.CreateTabButton(
                    LocalizationTableTrEn.Get(tabKeys[i], lang),
                    _activeSettingsTab == idx,
                    () =>
                    {
                        _activeSettingsTab = idx;
                        RefreshSettingsView();
                    }));
            }

            _settingsContent.Clear();
            switch (_activeSettingsTab)
            {
                case 0: BuildSettingsGraphicsTab(); break;
                case 1: BuildSettingsAudioTab(); break;
                case 2: BuildSettingsControlsTab(); break;
                case 3: BuildSettingsGameplayTab(); break;
                default: BuildSettingsNetworkTab(); break;
            }
        }

        private void BuildSettingsGraphicsTab()
        {
            GraphicsAndPerformanceSettings g = _draftSettings.GraphicsAndPerformance;

            var budgetBanner = new Label("Anayasa Bütçe Hedefi: Kaplama VRAM < 16.0 MB · Oyun RAM < 2.500 MB · 0 B/kare GC");
            budgetBanner.style.color = StratocraftUiStyleHelper.AccentEmerald;
            budgetBanner.style.marginBottom = 10;
            _settingsContent.Add(budgetBanner);

            _settingsContent.Add(StratocraftUiStyleHelper.CreateChoiceRow(
                "Ekran Modu", "Tam ekran veya pencereli mod",
                new List<string> { "Kenarlıksız Tam Ekran", "Tam Ekran", "Pencereli" },
                (int)g.WindowMode,
                idx => g.WindowMode = (DisplayWindowMode)idx));

            _settingsContent.Add(StratocraftUiStyleHelper.CreateToggleRow("VSync", "Dikey senkronizasyon", g.VSyncEnabled, v => g.VSyncEnabled = v));
            _settingsContent.Add(StratocraftUiStyleHelper.CreateArkIntSliderRow("Oyun İçi FPS Limiti (0=Sınırsız)", "FPS üst sınırı", g.InGameFpsCap, 0, 240, " FPS", v => g.InGameFpsCap = v));
            _settingsContent.Add(StratocraftUiStyleHelper.CreateArkIntSliderRow("Ana Menü FPS Limiti", "Menü GPU tasarruf limiti", g.MainMenuFpsCap, 30, 120, " FPS", v => g.MainMenuFpsCap = v));
            _settingsContent.Add(StratocraftUiStyleHelper.CreateToggleRow("Durağan Ana Menü Arka Planı", "Düşük donanım için yörüngeyi dondurur", g.StaticMainMenuBackdrop, v => g.StaticMainMenuBackdrop = v));
            _settingsContent.Add(StratocraftUiStyleHelper.CreateArkIntSliderRow("Render Ölçeği", "Çözünürlük ölçeği (%50–%100)", g.RenderScalePercent, 50, 100, "%", v => g.RenderScalePercent = v));
            _settingsContent.Add(StratocraftUiStyleHelper.CreateArkIntSliderRow("Görüş Mesafesi", "Aktif chunk yarıçapı (6–14)", g.RenderDistanceChunks, 6, 14, " ch", v => g.RenderDistanceChunks = v));
            _settingsContent.Add(StratocraftUiStyleHelper.CreateArkIntSliderRow("Gölge Kalitesi", "0 Kapalı .. 3 Yüksek", g.ShadowQuality, 0, 3, string.Empty, v => g.ShadowQuality = v));
            _settingsContent.Add(StratocraftUiStyleHelper.CreateArkIntSliderRow("SSAO Kalitesi", "0 Kapalı .. 3 Yüksek", g.SsaoQuality, 0, 3, string.Empty, v => g.SsaoQuality = v));
            _settingsContent.Add(StratocraftUiStyleHelper.CreateArkFloatSliderRow("Kamera Görüş Açısı (FOV)", "60°..105°", g.CameraFieldOfView, 60f, 105f, "°", v => { g.CameraFieldOfView = v; _draftSettings.Controls.CameraFieldOfView = v; }));

            // DOK2: 6 kalici performans bayragi
            var perfHeader = new Label("Anayasa Performans & Optimizasyon Bayrakları (Kalıcı)");
            perfHeader.style.color = StratocraftUiStyleHelper.AccentAmber;
            perfHeader.style.unityFontStyleAndWeight = FontStyle.Bold;
            perfHeader.style.marginTop = 10;
            perfHeader.style.marginBottom = 6;
            _settingsContent.Add(perfHeader);

            _settingsContent.Add(StratocraftUiStyleHelper.CreateToggleRow("16×16×16 Alt-Chunk Kısmi Meshing", "EnableSubChunkPartialMeshing", g.EnableSubChunkPartialMeshing, v => g.EnableSubChunkPartialMeshing = v));
            _settingsContent.Add(StratocraftUiStyleHelper.CreateToggleRow("Yeraltı Mağara Kırpma (Cave Culling)", "EnableUndergroundCaveCulling", g.EnableUndergroundCaveCulling, v => g.EnableUndergroundCaveCulling = v));
            _settingsContent.Add(StratocraftUiStyleHelper.CreateToggleRow("Uzak Ufuk LOD Kabukları (Distant Horizon)", "EnableDistantHorizonLod", g.EnableDistantHorizonLod, v => g.EnableDistantHorizonLod = v));
            _settingsContent.Add(StratocraftUiStyleHelper.CreateToggleRow("Burst + Asenkron Mesh Pişirme", "EnableBurstAndAsyncBakeMesh", g.EnableBurstAndAsyncBakeMesh, v => g.EnableBurstAndAsyncBakeMesh = v));
            _settingsContent.Add(StratocraftUiStyleHelper.CreateToggleRow("Flow-Field + Uzamsal Sürü Boids", "EnableFlowFieldAndSpatialBoids", g.EnableFlowFieldAndSpatialBoids, v => g.EnableFlowFieldAndSpatialBoids = v));
            _settingsContent.Add(StratocraftUiStyleHelper.CreateToggleRow("Görüş Konisi Chunk Akışı", "EnableViewConeChunkStreaming", g.EnableViewConeChunkStreaming, v => g.EnableViewConeChunkStreaming = v));
        }

        private void BuildSettingsAudioTab()
        {
            AudioUserSettings a = _draftSettings.Audio;
            _settingsContent.Add(StratocraftUiStyleHelper.CreateArkFloatSliderRow("Ana Ses (Master)", "Tüm kanalları ölçekler", a.MasterVolume, 0f, 1f, string.Empty, v => a.MasterVolume = v));
            _settingsContent.Add(StratocraftUiStyleHelper.CreateArkFloatSliderRow("Müzik", "Arka plan müzik seviyesi", a.MusicVolume, 0f, 1f, string.Empty, v => a.MusicVolume = v));
            _settingsContent.Add(StratocraftUiStyleHelper.CreateArkFloatSliderRow("Savaş & Aksiyon SFX", "Kılıç, darbe, patlama sesleri", a.CombatSfxVolume, 0f, 1f, string.Empty, v => a.CombatSfxVolume = v));
            _settingsContent.Add(StratocraftUiStyleHelper.CreateArkFloatSliderRow("İnşaat & Etkileşim SFX", "Çekiç, harç, kapı, tezgah", a.InteractionSfxVolume, 0f, 1f, string.Empty, v => a.InteractionSfxVolume = v));
            _settingsContent.Add(StratocraftUiStyleHelper.CreateArkFloatSliderRow("Ortam & Doğa (Ambient)", "Rüzgâr, yağmur, gök gürültüsü, ateş", a.AmbientVolume, 0f, 1f, string.Empty, v => a.AmbientVolume = v));
            _settingsContent.Add(StratocraftUiStyleHelper.CreateArkFloatSliderRow("Mikrofon Kazancı", "Giriş mikrofon seviyesi", a.MicrophoneGainVolume, 0f, 1f, string.Empty, v => a.MicrophoneGainVolume = v));
            _settingsContent.Add(StratocraftUiStyleHelper.CreateArkFloatSliderRow("Sesli Sohbet Çıkışı", "Diğer oyuncuların sesi", a.VoiceReceiveVolume, 0f, 1f, string.Empty, v => a.VoiceReceiveVolume = v));

            var outField = new TextField("Çıkış Aygıtı") { value = a.PreferredOutputDevice };
            outField.RegisterValueChangedCallback(evt => a.PreferredOutputDevice = evt.newValue);
            _settingsContent.Add(outField);

            var micField = new TextField("Mikrofon Aygıtı") { value = a.PreferredMicrophoneDevice };
            micField.RegisterValueChangedCallback(evt => a.PreferredMicrophoneDevice = evt.newValue);
            _settingsContent.Add(micField);

            _settingsContent.Add(StratocraftUiStyleHelper.CreateChoiceRow(
                "Sesli Sohbet Modu", "Bas-konuş veya ses aktivasyonu",
                new List<string> { "Kapalı", "Bas-Konuş", "Ses Aktivasyonu" },
                (int)a.VoiceChatMode,
                idx => a.VoiceChatMode = (VoiceChatActivationMode)idx));

            _settingsContent.Add(StratocraftUiStyleHelper.CreateToggleRow("3B Yakınlık Sesli Sohbeti", "Mesafeye göre ses zayıflaması", a.EnableProximity3dVoice, v => a.EnableProximity3dVoice = v));
            _settingsContent.Add(StratocraftUiStyleHelper.CreateToggleRow("Odak Dışında Sustur", "Pencere arka plandayken sesi kapat", a.MuteWhenUnfocused, v => a.MuteWhenUnfocused = v));
        }

        private void BuildSettingsControlsTab()
        {
            ControlsUserSettings c = _draftSettings.Controls;
            _settingsContent.Add(StratocraftUiStyleHelper.CreateArkFloatSliderRow("Fare Hassasiyeti", "Kamera dönüş hassasiyeti", c.MouseSensitivity, 0.15f, 3.00f, "x", v => c.MouseSensitivity = v));
            _settingsContent.Add(StratocraftUiStyleHelper.CreateArkFloatSliderRow("Kılıç Savurma Hassasiyeti", "240 Hz yönlü dövüş hassasiyeti", c.MeleeSwingSensitivityMultiplier, 0.25f, 3.00f, "x", v => c.MeleeSwingSensitivityMultiplier = v));
            _settingsContent.Add(StratocraftUiStyleHelper.CreateToggleRow("Y Ekseni Ters Çevir", "Kamera dikey eksenini tersle", c.InvertMouseY, v => c.InvertMouseY = v));
            _settingsContent.Add(StratocraftUiStyleHelper.CreateToggleRow("Geliştirici Debug Tuşları (F7/F9..F12)", "Survival modunda varsayılan olarak kilitlidir", c.AllowDeveloperDebugHotkeys, v => { c.AllowDeveloperDebugHotkeys = v; _nav.Keybinds.AllowDeveloperDebugHotkeys = v; }));

            var rebindHeader = new Label("Tuş Atamaları (Çakışma Algılamalı · Eski Tuş Asla Tetiklenmez)");
            rebindHeader.style.color = StratocraftUiStyleHelper.AccentAmber;
            rebindHeader.style.unityFontStyleAndWeight = FontStyle.Bold;
            rebindHeader.style.marginTop = 10;
            rebindHeader.style.marginBottom = 6;
            _settingsContent.Add(rebindHeader);

            ReadOnlySpan<GameActionId> actions = _nav.Keybinds.Actions;
            for (int i = 0; i < actions.Length; i++)
            {
                GameActionId action = actions[i];
                if (ActionKeybindRegistry.IsDeveloperDebugAction(action) && !c.AllowDeveloperDebugHotkeys)
                {
                    continue;
                }

                var row = new VisualElement();
                row.style.flexDirection = FlexDirection.Row;
                row.style.justifyContent = Justify.SpaceBetween;
                row.style.alignItems = Align.Center;
                row.style.marginBottom = 6;

                var lbl = new Label(action.ToString());
                lbl.style.color = StratocraftUiStyleHelper.TextPrimary;

                int primaryKey = _nav.Keybinds.GetBoundKey(action, secondarySlot: false);
                Button keyBtn = StratocraftUiStyleHelper.CreateButton(
                    ActionKeybindRegistry.FormatKeyCodeLabel(primaryKey),
                    () =>
                    {
                        _listeningAction = action;
                        _listeningSecondary = false;
                        _rebindBanner.text = "'" + action + "' için yeni bir tuşa basın (İptal: ESC)...";
                        _rebindBanner.style.display = DisplayStyle.Flex;
                    }, "default", centered: true);
                keyBtn.style.width = 130;
                keyBtn.style.height = 30;
                keyBtn.style.marginBottom = 0;

                row.Add(lbl);
                row.Add(keyBtn);
                _settingsContent.Add(row);
            }
        }

        private void BuildSettingsGameplayTab()
        {
            GameplayAndHudSettings h = _draftSettings.GameplayAndHud;
            _settingsContent.Add(StratocraftUiStyleHelper.CreateChoiceRow(
                "Zorluk / Barışçıl Mod", "Barışçıl (0) seçildiğinde canavarlar [F4] dahil saldırmaz",
                new List<string> { "Barışçıl (0)", "Kolay (1)", "Normal (2)", "Zor (3)", "Kâbus (4)" },
                Math.Clamp(h.DifficultyPreset, 0, 4),
                idx => h.DifficultyPreset = Math.Clamp(idx, 0, 4)));

            _settingsContent.Add(StratocraftUiStyleHelper.CreateChoiceRow(
                "Dil (Language)", "Arayüz dili",
                new List<string> { "Türkçe (TR)", "English (EN)" },
                string.Equals(h.LanguageCode, "EN", StringComparison.OrdinalIgnoreCase) ? 1 : 0,
                idx => h.LanguageCode = idx == 1 ? "EN" : "TR"));

            _settingsContent.Add(StratocraftUiStyleHelper.CreateArkIntSliderRow("HUD Ölçeği", "%75..%150", h.HudScalePercent, 75, 150, "%", v => h.HudScalePercent = v));
            _settingsContent.Add(StratocraftUiStyleHelper.CreateArkIntSliderRow("Nişangah Stili", "0:Kapalı 1:Nokta 2:Artı 3:Dinamik", h.CrosshairStyle, 0, 3, string.Empty, v => h.CrosshairStyle = v));
            _settingsContent.Add(StratocraftUiStyleHelper.CreateToggleRow("Geri Bildirim Toast Akışı", "Etkileşim ve tarif bildirimlerini ekranda göster", h.EnableFeedbackToasts, v => h.EnableFeedbackToasts = v));
            _settingsContent.Add(StratocraftUiStyleHelper.CreateToggleRow("Telemetri / FPS Göstergesi", "Kare hızı ve bellek üst katmanı", h.ShowTelemetryFpsOverlay, v => h.ShowTelemetryFpsOverlay = v));
            _settingsContent.Add(StratocraftUiStyleHelper.CreateToggleRow("Yeni Oyuncu Rehber İpuçları", "Bağlamsal hayatta kalma ipuçları", h.ShowNewPlayerOnboardingHints, v => h.ShowNewPlayerOnboardingHints = v));
            _settingsContent.Add(StratocraftUiStyleHelper.CreateToggleRow("Tek Oyunculuda ESC Zamanı Durdursun", "Çok oyunculuda daima kilitli/kapalıdır", h.SingleplayerEscPausesWorld, v => h.SingleplayerEscPausesWorld = v));
            _settingsContent.Add(StratocraftUiStyleHelper.CreateChoiceRow(
                "Renk Körlüğü Paleti", "Erişilebilirlik renk kontrastı",
                new List<string> { "Kapalı", "Deuteranopi", "Protanopi", "Tritanopi" },
                (int)h.ColorblindMode,
                idx => h.ColorblindMode = (ColorblindPaletteMode)idx));

            _settingsContent.Add(StratocraftUiStyleHelper.CreateChoiceRow(
                "Etkileşim Sembolleri (Nişangâh)", "Dünya nesnelerine bakarken 0-Tofu ikon + tuş rozetleri",
                new List<string> { "Her Zaman Açık", "Sadece [F3] Açıkken", "Kapalı" },
                (int)h.InteractionPromptMode,
                idx =>
                {
                    h.InteractionPromptMode = (WorldInteractionPromptMode)Math.Clamp(idx, 0, 2);
                    SyncPromptSettingsLive(h);
                }));

            _settingsContent.Add(StratocraftUiStyleHelper.CreateToggleRow("  [✓] Yerdeki Eşyalar & Malzemeler", "Tuğla, kil, taş, kütük, alet toplama rozetleri", h.PromptCatGroundItems, v => { h.PromptCatGroundItems = v; SyncPromptSettingsLive(h); }));
            _settingsContent.Add(StratocraftUiStyleHelper.CreateToggleRow("  [✓] İstasyonlar (Fırın, Kalıp, Raf, Tezgâh)", "Kalıp, kurutma rafı, ClampKiln, kamp ateşi, örs rozetleri", h.PromptCatStations, v => { h.PromptCatStations = v; SyncPromptSettingsLive(h); }));
            _settingsContent.Add(StratocraftUiStyleHelper.CreateToggleRow("  [✓] Yapılar, Bloklar & Kapılar", "Kapı, duvar, kolon, iskele, merdiven rozetleri", h.PromptCatStructures, v => { h.PromptCatStructures = v; SyncPromptSettingsLive(h); }));
            _settingsContent.Add(StratocraftUiStyleHelper.CreateToggleRow("  [✓] Arazi, Ağaç & Maden", "Toprak, kaya, ağaç ve maden damarı rozetleri", h.PromptCatTerrainAndNature, v => { h.PromptCatTerrainAndNature = v; SyncPromptSettingsLive(h); }));
            _settingsContent.Add(StratocraftUiStyleHelper.CreateToggleRow("  [✓] Araçlar & Makineler", "El arabası, vinç, ekskavatör ve buharlı makineler", h.PromptCatVehiclesAndMachines, v => { h.PromptCatVehiclesAndMachines = v; SyncPromptSettingsLive(h); }));
            _settingsContent.Add(StratocraftUiStyleHelper.CreateToggleRow("  [✓] Kilit / Hata Nedenleri", "El dolu, ıslak >%8, boş ocak, eksik malzeme uyarı rozetleri", h.PromptCatBlockedReasons, v => { h.PromptCatBlockedReasons = v; SyncPromptSettingsLive(h); }));
        }

        private static void SyncPromptSettingsLive(GameplayAndHudSettings h)
        {
            GameplayAndHudSettings.OnPromptSettingsLiveChanged?.Invoke(
                (byte)h.InteractionPromptMode,
                h.ComputePromptCategoryMask(),
                (byte)h.ColorblindMode);
        }

        private void BuildSettingsNetworkTab()
        {
            NetworkUserSettings n = _draftSettings.Network;
            _settingsContent.Add(StratocraftUiStyleHelper.CreateChoiceRow(
                "Tercih Edilen Sunucu Bölgesi", "Otomatik eşleştirme bölgesi",
                new List<string> { "TR-ME", "EU", "NA", "AS" },
                Math.Max(0, new List<string> { "TR-ME", "EU", "NA", "AS" }.IndexOf(n.PreferredRegion)),
                idx => n.PreferredRegion = new[] { "TR-ME", "EU", "NA", "AS" }[idx]));

            _settingsContent.Add(StratocraftUiStyleHelper.CreateChoiceRow(
                "Bant Genişliği Profili", "İstemci başına KB/s bütçesi",
                new List<string> { "Düşük (64 KB/s)", "Standart (128 KB/s)", "Yüksek (256 KB/s)" },
                n.BandwidthProfileKbps <= 64 ? 0 : (n.BandwidthProfileKbps <= 128 ? 1 : 2),
                idx => n.BandwidthProfileKbps = idx == 0 ? 64 : (idx == 1 ? 128 : 256)));

            _settingsContent.Add(StratocraftUiStyleHelper.CreateArkIntSliderRow("Varsayılan Listen Portu", "UDP Netcode portu", n.DefaultNetcodePort, 1024, 65534, string.Empty, v => n.DefaultNetcodePort = v));
            _settingsContent.Add(StratocraftUiStyleHelper.CreateToggleRow("LAN Otomatik Keşif (UDP 47777)", "Yerel ağdaki odaları otomatik bul", n.EnableLanAutoDiscovery, v => n.EnableLanAutoDiscovery = v));
            _settingsContent.Add(StratocraftUiStyleHelper.CreateToggleRow("Otomatik Yeniden Bağlan", "Kopmada 2s -> 4s -> 8s geri çekilme", n.EnableAutoReconnect, v => n.EnableAutoReconnect = v));
        }

        private VisualElement BuildEscPauseScreen()
        {
            VisualElement screen = StratocraftUiStyleHelper.CreateScreenContainer(dimmedBackdrop: true);
            screen.style.justifyContent = Justify.Center;
            screen.style.alignItems = Align.Center;

            VisualElement card = StratocraftUiStyleHelper.CreatePanel(22f);
            card.style.width = 400;
            card.style.maxWidth = Length.Percent(90);

            var title = new Label("Oyun Menüsü");
            title.style.fontSize = 24;
            title.style.unityFontStyleAndWeight = FontStyle.Bold;
            title.style.color = StratocraftUiStyleHelper.TextPrimary;
            title.style.unityTextAlign = TextAnchor.MiddleCenter;
            title.style.marginBottom = 4;

            _pauseLiveWorldNote.style.fontSize = 12;
            _pauseLiveWorldNote.style.color = StratocraftUiStyleHelper.AccentAmber;
            _pauseLiveWorldNote.style.unityTextAlign = TextAnchor.MiddleCenter;
            _pauseLiveWorldNote.style.whiteSpace = WhiteSpace.Normal;
            _pauseLiveWorldNote.style.marginBottom = 14;

            _pauseInviteLabel.style.color = StratocraftUiStyleHelper.AccentEmerald;
            _pauseInviteLabel.style.unityTextAlign = TextAnchor.MiddleCenter;
            _pauseInviteLabel.style.marginBottom = 6;

            card.Add(title);
            card.Add(_pauseLiveWorldNote);
            card.Add(_pauseInviteLabel);
            card.Add(StratocraftUiStyleHelper.CreateButton("▶  Oyuna Devam Et", () => _nav.ResumeFromPause(), "primary", centered: true));
            card.Add(StratocraftUiStyleHelper.CreateButton("💾  Dünyayı Kaydet", () => _nav.RequestSaveGame(), "default", centered: true));
            card.Add(_pauseCopyInviteBtn);
            card.Add(StratocraftUiStyleHelper.CreateButton("⚙  Ayarlar", () => { OpenSettingsFresh(); _nav.NavigateTo(MenuScreenState.Settings); }, "default", centered: true));
            card.Add(StratocraftUiStyleHelper.CreateButton("Ana Menüye Dön", () => _nav.ReturnToMainMenu(), "amber", centered: true));
            card.Add(StratocraftUiStyleHelper.CreateButton("Masaüstüne Çık", () => _nav.RequestQuitGame(), "danger", centered: true));

            screen.Add(card);
            return screen;
        }

        private VisualElement BuildLoadingScreen()
        {
            VisualElement screen = StratocraftUiStyleHelper.CreateScreenContainer(dimmedBackdrop: true);
            screen.style.justifyContent = Justify.Center;
            screen.style.alignItems = Align.Center;

            VisualElement card = StratocraftUiStyleHelper.CreatePanel(24f);
            card.style.width = 620;
            card.style.maxWidth = Length.Percent(90);

            var title = new Label("STRATOCRAFT — YÜKLENİYOR");
            title.style.fontSize = 20;
            title.style.unityFontStyleAndWeight = FontStyle.Bold;
            title.style.color = StratocraftUiStyleHelper.TextPrimary;
            title.style.marginBottom = 10;

            _loadingPhaseLabel.style.color = StratocraftUiStyleHelper.AccentAmber;
            _loadingPhaseLabel.style.marginBottom = 8;

            var barBg = new VisualElement();
            barBg.style.height = 14;
            barBg.style.backgroundColor = StratocraftUiStyleHelper.BgInput;
            barBg.style.borderTopLeftRadius = 7;
            barBg.style.borderTopRightRadius = 7;
            barBg.style.borderBottomLeftRadius = 7;
            barBg.style.borderBottomRightRadius = 7;
            barBg.style.overflow = Overflow.Hidden;
            barBg.style.marginBottom = 14;

            _loadingProgressFill.style.height = Length.Percent(100);
            _loadingProgressFill.style.width = Length.Percent(10);
            _loadingProgressFill.style.backgroundColor = StratocraftUiStyleHelper.AccentEmerald;
            barBg.Add(_loadingProgressFill);

            _loadingTipLabel.style.whiteSpace = WhiteSpace.Normal;
            _loadingTipLabel.style.color = StratocraftUiStyleHelper.TextSecondary;
            _loadingTipLabel.style.fontSize = 13;
            _loadingTipLabel.style.marginBottom = 14;

            card.Add(title);
            card.Add(_loadingPhaseLabel);
            card.Add(barBg);
            card.Add(_loadingTipLabel);
            card.Add(_loadingCancelBtn);

            screen.Add(card);
            return screen;
        }

        private VisualElement BuildReconnectScreen()
        {
            VisualElement screen = StratocraftUiStyleHelper.CreateScreenContainer(dimmedBackdrop: true);
            screen.style.justifyContent = Justify.Center;
            screen.style.alignItems = Align.Center;

            VisualElement card = StratocraftUiStyleHelper.CreatePanel(22f);
            card.style.width = 520;
            card.style.maxWidth = Length.Percent(90);

            _errorCodeTitle.style.fontSize = 18;
            _errorCodeTitle.style.unityFontStyleAndWeight = FontStyle.Bold;
            _errorCodeTitle.style.color = StratocraftUiStyleHelper.AccentCrimson;
            _errorCodeTitle.style.marginBottom = 8;

            _errorDescription.style.whiteSpace = WhiteSpace.Normal;
            _errorDescription.style.color = StratocraftUiStyleHelper.TextPrimary;
            _errorDescription.style.marginBottom = 10;

            _errorModsList.style.whiteSpace = WhiteSpace.Normal;
            _errorModsList.style.color = StratocraftUiStyleHelper.AccentAmber;
            _errorModsList.style.marginBottom = 12;

            card.Add(_errorCodeTitle);
            card.Add(_errorDescription);
            card.Add(_errorModsList);
            card.Add(_errorRetryBtn);
            card.Add(StratocraftUiStyleHelper.CreateButton("Sunucu Tarayıcısına Dön", () => _nav.NavigateTo(MenuScreenState.ServerBrowser, pushCurrentToHistory: false), "default", centered: true));
            card.Add(StratocraftUiStyleHelper.CreateButton("Ana Menüye Dön", () => _nav.ReturnToMainMenu(), "amber", centered: true));

            screen.Add(card);
            return screen;
        }

        private VisualElement BuildToastOverlay()
        {
            var container = new VisualElement();
            container.AddToClassList("sc-toast-container");
            container.pickingMode = PickingMode.Ignore;
            container.style.position = Position.Absolute;
            container.style.right = 24;
            container.style.bottom = 24;
            container.style.width = 380;
            container.style.flexDirection = FlexDirection.Column;
            container.style.alignItems = Align.FlexEnd;

            for (int i = 0; i < _toastLabels.Length; i++)
            {
                var lbl = new Label { pickingMode = PickingMode.Ignore };
                lbl.AddToClassList("sc-toast-item");
                lbl.style.display = DisplayStyle.None;
                lbl.style.backgroundColor = new Color(0.055f, 0.082f, 0.118f, 0.94f);
                lbl.style.borderLeftWidth = 4;
                lbl.style.borderLeftColor = StratocraftUiStyleHelper.AccentEmerald;
                lbl.style.borderTopLeftRadius = 6;
                lbl.style.borderTopRightRadius = 6;
                lbl.style.borderBottomLeftRadius = 6;
                lbl.style.borderBottomRightRadius = 6;
                lbl.style.paddingLeft = 12;
                lbl.style.paddingRight = 12;
                lbl.style.paddingTop = 8;
                lbl.style.paddingBottom = 8;
                lbl.style.marginTop = 6;
                lbl.style.color = StratocraftUiStyleHelper.TextPrimary;
                lbl.style.whiteSpace = WhiteSpace.Normal;
                _toastLabels[i] = lbl;
                container.Add(lbl);
            }

            return container;
        }

        private void CopyActiveInviteCode()
        {
            if (!string.IsNullOrEmpty(_nav.ActiveSessionInviteCode))
            {
                GUIUtility.systemCopyBuffer = _nav.ActiveSessionInviteCode;
                _nav.ToastFeed.Publish("Davet kodu panoya kopyalandı: " + _nav.ActiveSessionInviteCode, 3.0f);
            }
        }

        private void OnRetryReconnectClicked()
        {
            _nav.TryAdvanceReconnectAttempt(out _);
            RefreshPauseAndOverlays();
        }
    }
}
#endif
