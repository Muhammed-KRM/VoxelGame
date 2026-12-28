#if UNITY_5_3_OR_NEWER
#nullable enable
using System;
using System.IO;
using UnityEngine;
using UnityEngine.UIElements;
using Stratocraft.UI.Config;
using Stratocraft.UI.Input;
using Stratocraft.UI.Persistence;
using Stratocraft.UI.Toolkit.Screens;
using Stratocraft.UI.ViewModels;

namespace Stratocraft.UI.Toolkit
{
    /// <summary>
    /// Unity 6 UI Toolkit Ana Menu ve Katman Yoneticisi (DOK4 UI-2..UI-4).
    /// Inspector'da hicbir asset baglantisi olmadan da calisma zamaninda PanelSettings + UIDocument olusturur,
    /// 1280x720..4K/21:9 duyarli olcekleme uygular ve merge-wire-neon icin tum C# olay kancalarini sunar.
    /// </summary>
    public sealed class StratocraftMainMenuHost : MonoBehaviour
    {
        [Header("Optional Style Overrides (Works Automatically Without Inspector Refs)")]
        public StyleSheet? OptionalThemeStyleSheet;
        public ThemeStyleSheet? OptionalRuntimeTheme;
        public PanelSettings? OptionalPanelSettings;
        public int SortingOrder = 50;

        public MainMenuNavigationViewModel Navigation { get; private set; } = null!;
        public WorldSaveSlotManager SaveSlotManager { get; private set; } = null!;
        public WorldCreationViewModel WorldCreation { get; private set; } = null!;
        public HostSessionViewModel HostSession { get; private set; } = null!;
        public ServerBrowserViewModel ServerBrowser { get; private set; } = null!;
        public DedicatedLauncherConfigViewModel DedicatedLauncher { get; private set; } = null!;
        public MainMenuDioramaCameraRig? DioramaRig => _dioramaRig;
        public Func<bool>? ShouldSuppressInGameEscape { get; set; }

        // Clean C# integration hooks forwarded directly from Navigation ViewModel
        public event Action<WorldSlotEntry>? OnStartSingleplayerWorld;
        public event Action<HostSessionRequest>? OnHostListenServer;
        public event Action<JoinServerRequest>? OnJoinServer;
        public event Action<DedicatedLauncherConfig>? OnLaunchDedicatedServer;
        public event Action<UserSettingsConfig>? OnApplyUserSettings;
        public event Action? OnResumeGame;
        public event Action? OnSaveGame;
        public event Action? OnReturnToMainMenu;
        public event Action? OnQuitGame;

        private UIDocument? _uiDocument;
        private PanelSettings? _runtimePanelSettings;
        private MainMenuDioramaCameraRig? _dioramaRig;
        private VisualElement? _rootElement;

        private MainMenuAndProfileView? _mainAndProfileView;
        private WorldManagerAndArkRulesView? _worldAndArkView;
        private FriendsAndServerBrowserView? _friendsAndBrowserView;
        private SettingsPauseAndOverlaysView? _settingsAndOverlaysView;

        private string _settingsFilePath = string.Empty;
        private string _browserPrefsFilePath = string.Empty;
        private bool _initialized;

        private void Awake()
        {
            InitializeIfNeeded();
        }

        public void InitializeIfNeeded(string? customDataRoot = null)
        {
            if (_initialized)
            {
                return;
            }

            _initialized = true;

            string dataRoot = string.IsNullOrWhiteSpace(customDataRoot)
                ? Application.persistentDataPath
                : customDataRoot!;

            _settingsFilePath = Path.Combine(dataRoot, UserSettingsConfig.DefaultFileName);
            _browserPrefsFilePath = Path.Combine(dataRoot, "server_browser_prefs_v1.json");
            string savesRoot = Path.Combine(dataRoot, "saves");

            UserSettingsConfig loadedSettings = UserSettingsConfig.LoadOrCreateDefault(_settingsFilePath, out bool wasCorrupted);
            if (!loadedSettings.LegacyPrefsMigrated)
            {
                bool migrated = loadedSettings.MigrateFromLegacyPrefs(
                    PlayerPrefs.HasKey,
                    PlayerPrefs.GetFloat,
                    PlayerPrefs.GetInt);
                if (migrated)
                {
                    loadedSettings.SaveToFileAtomic(_settingsFilePath);
                }
            }

            SaveSlotManager = new WorldSaveSlotManager(savesRoot);
            Navigation = new MainMenuNavigationViewModel(loadedSettings);
            WorldCreation = new WorldCreationViewModel();
            HostSession = new HostSessionViewModel(loadedSettings.Profile.PlayerDisplayName);
            ServerBrowser = new ServerBrowserViewModel(256);
            ServerBrowser.LoadFavoritesAndHistory(_browserPrefsFilePath);
            DedicatedLauncher = new DedicatedLauncherConfigViewModel();

            if (wasCorrupted)
            {
                Navigation.ToastFeed.Publish("Ayar dosyası bozuktu; güvenli varsayılanlar yüklendi.", 4.5f, isWarning: true);
            }

            WireNavigationEvents();
            BuildRuntimeUiDocument();
            AttachDioramaRig();
            ApplyActiveScreenVisibility(Navigation.CurrentScreen);
        }

        public void PublishGameplayFeedbackToast(string message, float durationSeconds = 4.0f, bool isWarning = false)
        {
            Navigation?.ToastFeed.Publish(message, durationSeconds, isWarning);
        }

        public void RefreshFriendsAndBrowserViews()
        {
            if (!_initialized || Navigation == null)
            {
                return;
            }

            if (Navigation.CurrentScreen == MenuScreenState.PlayWithFriends)
            {
                _friendsAndBrowserView?.RefreshLanList();
            }
            else if (Navigation.CurrentScreen == MenuScreenState.ServerBrowser)
            {
                _friendsAndBrowserView?.RefreshServerBrowser();
            }
            else if (Navigation.CurrentScreen == MenuScreenState.EscPause ||
                     Navigation.CurrentScreen == MenuScreenState.Loading ||
                     Navigation.CurrentScreen == MenuScreenState.ReconnectDialog)
            {
                _settingsAndOverlaysView?.RefreshPauseAndOverlays();
            }
        }

        private void WireNavigationEvents()
        {
            Navigation.OnScreenChanged += ApplyActiveScreenVisibility;
            Navigation.OnStartSingleplayerWorld += slot => OnStartSingleplayerWorld?.Invoke(slot);
            Navigation.OnHostListenServer += req => OnHostListenServer?.Invoke(req);
            Navigation.OnJoinServer += req => OnJoinServer?.Invoke(req);
            Navigation.OnLaunchDedicatedServer += cfg => OnLaunchDedicatedServer?.Invoke(cfg);
            Navigation.OnApplyUserSettings += settings =>
            {
                ApplyColorblindAndDisplaySettings(settings);
                OnApplyUserSettings?.Invoke(settings);
            };
            Navigation.OnResumeGame += () => OnResumeGame?.Invoke();
            Navigation.OnSaveGame += () => OnSaveGame?.Invoke();
            Navigation.OnReturnToMainMenu += () => OnReturnToMainMenu?.Invoke();
            Navigation.OnQuitGame += () =>
            {
                PersistSettingsSafe();
                OnQuitGame?.Invoke();
            };
        }

        private void BuildRuntimeUiDocument()
        {
            _uiDocument = GetComponent<UIDocument>();
            if (_uiDocument == null)
            {
                _uiDocument = gameObject.AddComponent<UIDocument>();
            }

            if (OptionalPanelSettings != null)
            {
                if (OptionalPanelSettings.themeStyleSheet == null)
                {
                    OptionalPanelSettings.themeStyleSheet = ResolveRuntimeThemeStyleSheet();
                }

                _uiDocument.panelSettings = OptionalPanelSettings;
            }
            else
            {
                PanelSettings? template = Resources.Load<PanelSettings>("StratocraftMainMenuPanelSettings");
#if UNITY_EDITOR
                if (template == null)
                {
                    template = UnityEditor.AssetDatabase.LoadAssetAtPath<PanelSettings>(
                        "Assets/_Stratocraft/UI/Toolkit/Resources/StratocraftMainMenuPanelSettings.asset");
                }
#endif
                _runtimePanelSettings = template != null
                    ? Instantiate(template)
                    : ScriptableObject.CreateInstance<PanelSettings>();
                _runtimePanelSettings.themeStyleSheet = ResolveRuntimeThemeStyleSheet();
                _runtimePanelSettings.scaleMode = PanelScaleMode.ScaleWithScreenSize;
                _runtimePanelSettings.referenceResolution = new Vector2Int(1920, 1080);
                _runtimePanelSettings.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
                _runtimePanelSettings.match = 0.5f;
                _runtimePanelSettings.sortingOrder = SortingOrder;
                _uiDocument.panelSettings = _runtimePanelSettings;
            }

            _rootElement = _uiDocument.rootVisualElement;
            _rootElement.Clear();
            _rootElement.AddToClassList("sc-root");
            _rootElement.style.position = Position.Absolute;
            _rootElement.style.left = 0;
            _rootElement.style.top = 0;
            _rootElement.style.right = 0;
            _rootElement.style.bottom = 0;
            _rootElement.style.width = Length.Percent(100);
            _rootElement.style.height = Length.Percent(100);

            if (OptionalThemeStyleSheet != null)
            {
                _rootElement.styleSheets.Add(OptionalThemeStyleSheet);
            }

            _mainAndProfileView = new MainMenuAndProfileView(Navigation, PersistSettingsSafe);
            _worldAndArkView = new WorldManagerAndArkRulesView(Navigation, SaveSlotManager, WorldCreation, slot =>
            {
                _friendsAndBrowserView?.PrepareHostWithWorld(slot);
                Navigation.NavigateTo(MenuScreenState.PlayWithFriends);
            });
            _friendsAndBrowserView = new FriendsAndServerBrowserView(Navigation, HostSession, ServerBrowser, DedicatedLauncher);
            _settingsAndOverlaysView = new SettingsPauseAndOverlaysView(Navigation, PersistSettingsSafe);

            _rootElement.Add(_mainAndProfileView.MainMenuRoot);
            _rootElement.Add(_mainAndProfileView.ProfileRoot);
            _rootElement.Add(_mainAndProfileView.AboutRoot);
            _rootElement.Add(_worldAndArkView.SingleplayerRoot);
            _rootElement.Add(_worldAndArkView.CreateWorldRoot);
            _rootElement.Add(_friendsAndBrowserView.FriendsRoot);
            _rootElement.Add(_friendsAndBrowserView.ServerBrowserRoot);
            _rootElement.Add(_friendsAndBrowserView.DedicatedConfigRoot);
            _rootElement.Add(_settingsAndOverlaysView.SettingsRoot);
            _rootElement.Add(_settingsAndOverlaysView.EscPauseRoot);
            _rootElement.Add(_settingsAndOverlaysView.LoadingRoot);
            _rootElement.Add(_settingsAndOverlaysView.ReconnectRoot);
            _rootElement.Add(_settingsAndOverlaysView.ToastOverlayRoot);

            _worldAndArkView.RefreshWorldList();
            ApplyColorblindAndDisplaySettings(Navigation.UserSettings);
        }

        private ThemeStyleSheet? ResolveRuntimeThemeStyleSheet()
        {
            if (OptionalRuntimeTheme != null)
            {
                return OptionalRuntimeTheme;
            }

            ThemeStyleSheet? loaded = Resources.Load<ThemeStyleSheet>("StratocraftRuntimeTheme");
            if (loaded != null)
            {
                return loaded;
            }

#if UNITY_EDITOR
            loaded = UnityEditor.AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(
                "Assets/_Stratocraft/UI/Toolkit/Resources/StratocraftRuntimeTheme.tss");
            if (loaded != null)
            {
                return loaded;
            }
#endif

            return null;
        }

        private void AttachDioramaRig()
        {
            _dioramaRig = GetComponent<MainMenuDioramaCameraRig>();
            if (_dioramaRig == null)
            {
                _dioramaRig = gameObject.AddComponent<MainMenuDioramaCameraRig>();
            }

            _dioramaRig.Configure(
                Camera.main,
                Navigation.UserSettings.GraphicsAndPerformance.StaticMainMenuBackdrop,
                Navigation.UserSettings.GraphicsAndPerformance.MainMenuFpsCap);
        }

        private void ApplyActiveScreenVisibility(MenuScreenState screen)
        {
            if (_mainAndProfileView == null || _worldAndArkView == null || _friendsAndBrowserView == null || _settingsAndOverlaysView == null)
            {
                return;
            }

            SetDisplay(_mainAndProfileView.MainMenuRoot, screen == MenuScreenState.MainMenu);
            SetDisplay(_mainAndProfileView.ProfileRoot, screen == MenuScreenState.Profile);
            SetDisplay(_mainAndProfileView.AboutRoot, screen == MenuScreenState.About);
            SetDisplay(_worldAndArkView.SingleplayerRoot, screen == MenuScreenState.Singleplayer);
            SetDisplay(_worldAndArkView.CreateWorldRoot, screen == MenuScreenState.CreateWorld);
            SetDisplay(_friendsAndBrowserView.FriendsRoot, screen == MenuScreenState.PlayWithFriends);
            SetDisplay(_friendsAndBrowserView.ServerBrowserRoot, screen == MenuScreenState.ServerBrowser);
            SetDisplay(_friendsAndBrowserView.DedicatedConfigRoot, screen == MenuScreenState.DedicatedConfig);
            SetDisplay(_settingsAndOverlaysView.SettingsRoot, screen == MenuScreenState.Settings);
            SetDisplay(_settingsAndOverlaysView.EscPauseRoot, screen == MenuScreenState.EscPause);
            SetDisplay(_settingsAndOverlaysView.LoadingRoot, screen == MenuScreenState.Loading);
            SetDisplay(_settingsAndOverlaysView.ReconnectRoot, screen == MenuScreenState.ReconnectDialog);

            if (screen == MenuScreenState.MainMenu)
            {
                _worldAndArkView.RefreshWorldList();
                _mainAndProfileView.RefreshDynamicState();
            }
            else if (screen == MenuScreenState.Singleplayer)
            {
                _worldAndArkView.RefreshWorldList();
            }
            else if (screen == MenuScreenState.CreateWorld)
            {
                _worldAndArkView.RefreshArkEditor();
            }
            else if (screen == MenuScreenState.PlayWithFriends)
            {
                _friendsAndBrowserView.RefreshLanList();
            }
            else if (screen == MenuScreenState.ServerBrowser)
            {
                _friendsAndBrowserView.RefreshServerBrowser();
            }
            else if (screen == MenuScreenState.Settings)
            {
                _settingsAndOverlaysView.OpenSettingsFresh();
            }
            else if (screen == MenuScreenState.EscPause || screen == MenuScreenState.Loading || screen == MenuScreenState.ReconnectDialog)
            {
                _settingsAndOverlaysView.RefreshPauseAndOverlays();
            }

            bool isMenuBackdropActive = !Navigation.IsInActiveGameplaySession && screen != MenuScreenState.InGame;
            if (_dioramaRig != null)
            {
                _dioramaRig.SetMenuActive(isMenuBackdropActive);
                _dioramaRig.SetParallaxForScreen(screen);
            }

            SyncCursorState();
        }

        private void Update()
        {
            if (!_initialized || Navigation == null)
            {
                return;
            }

            Navigation.ToastFeed.Tick(Time.unscaledDeltaTime);
            _settingsAndOverlaysView?.SyncToastOverlayZeroAlloc();

            if (_settingsAndOverlaysView != null && _settingsAndOverlaysView.IsListeningForKeybind)
            {
                _settingsAndOverlaysView.PollKeybindCaptureZeroAlloc();
                return;
            }

            if (UnityEngine.Input.GetKeyDown(KeyCode.Escape))
            {
                if (Navigation.CurrentScreen == MenuScreenState.InGame &&
                    ShouldSuppressInGameEscape != null &&
                    ShouldSuppressInGameEscape())
                {
                    return;
                }

                Navigation.HandleEscapeKey();
            }

            if (Navigation.CurrentScreen == MenuScreenState.Loading)
            {
                _settingsAndOverlaysView?.RefreshPauseAndOverlays();
            }
        }

        private void SyncCursorState()
        {
            bool unlock = Navigation.ModalStack.ShouldUnlockAndShowCursor;
            UnityEngine.Cursor.lockState = unlock ? CursorLockMode.None : CursorLockMode.Locked;
            UnityEngine.Cursor.visible = unlock;
        }

        private void ApplyColorblindAndDisplaySettings(UserSettingsConfig settings)
        {
            if (_rootElement != null)
            {
                _rootElement.RemoveFromClassList("sc-cb-deuteranopia");
                _rootElement.RemoveFromClassList("sc-cb-protanopia");
                _rootElement.RemoveFromClassList("sc-cb-tritanopia");
                switch (settings.GameplayAndHud.ColorblindMode)
                {
                    case ColorblindPaletteMode.Deuteranopia:
                        _rootElement.AddToClassList("sc-cb-deuteranopia");
                        break;
                    case ColorblindPaletteMode.Protanopia:
                        _rootElement.AddToClassList("sc-cb-protanopia");
                        break;
                    case ColorblindPaletteMode.Tritanopia:
                        _rootElement.AddToClassList("sc-cb-tritanopia");
                        break;
                }
            }

            AudioListener.volume = settings.Audio.MasterVolume;
            if (_dioramaRig != null)
            {
                _dioramaRig.Configure(
                    Camera.main,
                    settings.GraphicsAndPerformance.StaticMainMenuBackdrop,
                    settings.GraphicsAndPerformance.MainMenuFpsCap);
            }
        }

        private void PersistSettingsSafe()
        {
            try
            {
                Navigation.UserSettings.SaveToFileAtomic(_settingsFilePath);
                ServerBrowser.SaveFavoritesAndHistory(_browserPrefsFilePath);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[StratocraftMainMenuHost] Settings persistence warning: " + ex.Message);
            }
        }

        private static void SetDisplay(VisualElement el, bool visible)
        {
            el.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private void OnDestroy()
        {
            if (_runtimePanelSettings != null)
            {
                Destroy(_runtimePanelSettings);
                _runtimePanelSettings = null;
            }
        }
    }
}
#endif
