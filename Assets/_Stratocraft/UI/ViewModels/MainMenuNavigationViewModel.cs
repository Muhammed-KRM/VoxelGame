#nullable enable
using System;
using System.Collections.Generic;
using Stratocraft.UI.Config;
using Stratocraft.UI.Input;
using Stratocraft.UI.Persistence;

namespace Stratocraft.UI.ViewModels
{
    public enum MenuScreenState : byte
    {
        MainMenu = 0,
        Singleplayer = 1,
        CreateWorld = 2,
        PlayWithFriends = 3,
        ServerBrowser = 4,
        DedicatedConfig = 5,
        Settings = 6,
        Profile = 7,
        About = 8,
        Loading = 9,
        EscPause = 10,
        ReconnectDialog = 11,
        InGame = 12
    }

    public sealed class HostSessionRequest
    {
        public string WorldId { get; set; } = string.Empty;
        public string WorldDirectoryPath { get; set; } = string.Empty;
        public string RoomName { get; set; } = string.Empty;
        public string Password { get; set; } = string.Empty;
        public RoomVisibilityMode Visibility { get; set; } = RoomVisibilityMode.InviteCodePrivate;
        public int MaxPlayers { get; set; } = 8;
        public int NetcodePort { get; set; } = 7777;
        public int VoxelStreamPort { get; set; } = 7778;
        public string InviteCode { get; set; } = string.Empty;
        public WorldRulesConfig WorldRules { get; set; } = new WorldRulesConfig();
        public List<string> AdminUuids { get; set; } = new List<string>();
    }

    public sealed class JoinServerRequest
    {
        public string HostAddress { get; set; } = "127.0.0.1";
        public int Port { get; set; } = 7777;
        public string Password { get; set; } = string.Empty;
        public string InviteCode { get; set; } = string.Empty;
        public string ServerName { get; set; } = string.Empty;
        public bool IsLanJoin { get; set; }
    }

    public struct GameplayToastEntry
    {
        public string Message;
        public float RemainingSeconds;
        public bool IsWarning;
    }

    /// <summary>
    /// Sabit kapasiteli 0-GC toast halkasi (DOK2 DBG-UI-01: sessiz LastFeedbackText sorununu cozer).
    /// </summary>
    public sealed class GameplayToastFeed
    {
        public const int MaxVisibleToasts = 6;
        private readonly GameplayToastEntry[] _items = new GameplayToastEntry[MaxVisibleToasts];
        private int _count;

        public int Count => _count;

        public GameplayToastEntry GetAt(int index) => _items[index];

        public void Publish(string message, float durationSeconds = 4.0f, bool isWarning = false)
        {
            if (string.IsNullOrWhiteSpace(message))
            {
                return;
            }

            float clamped = durationSeconds < 0.5f ? 0.5f : (durationSeconds > 15.0f ? 15.0f : durationSeconds);
            if (_count == MaxVisibleToasts)
            {
                for (int i = 0; i < MaxVisibleToasts - 1; i++)
                {
                    _items[i] = _items[i + 1];
                }

                _count = MaxVisibleToasts - 1;
            }

            _items[_count++] = new GameplayToastEntry
            {
                Message = message,
                RemainingSeconds = clamped,
                IsWarning = isWarning
            };
        }

        public void Tick(float deltaSeconds)
        {
            if (deltaSeconds <= 0f || _count == 0)
            {
                return;
            }

            int writeIdx = 0;
            for (int i = 0; i < _count; i++)
            {
                GameplayToastEntry item = _items[i];
                item.RemainingSeconds -= deltaSeconds;
                if (item.RemainingSeconds > 0f)
                {
                    _items[writeIdx++] = item;
                }
            }

            for (int i = writeIdx; i < _count; i++)
            {
                _items[i] = default;
            }

            _count = writeIdx;
        }

        public void Clear()
        {
            for (int i = 0; i < _count; i++)
            {
                _items[i] = default;
            }

            _count = 0;
        }
    }

    /// <summary>
    /// Ana Menu durum makinesi, Devam Et cozumleyicisi, Yukleme / Yeniden Baglanma ve temiz C# olay kancalari.
    /// </summary>
    public sealed class MainMenuNavigationViewModel
    {
        private const int MaxHistoryDepth = 16;
        private static readonly int[] ReconnectBackoffSeconds = { 2, 4, 8 };

        private readonly MenuScreenState[] _history = new MenuScreenState[MaxHistoryDepth];
        private int _historyCount;

        public MenuScreenState CurrentScreen { get; private set; } = MenuScreenState.MainMenu;
        public ModalInputAndCursorStack ModalStack { get; }
        public ActionKeybindRegistry Keybinds { get; }
        public UserSettingsConfig UserSettings { get; private set; }
        public GameplayToastFeed ToastFeed { get; } = new GameplayToastFeed();

        // Session / Continue state
        public bool IsInActiveGameplaySession { get; private set; }
        public bool IsCurrentSessionMultiplayer { get; private set; }
        public bool IsCurrentSessionHost { get; private set; }
        public string ActiveSessionInviteCode { get; private set; } = string.Empty;
        public WorldSlotEntry? ContinueWorldTarget { get; private set; }
        public string ContinueServerAddress { get; private set; } = string.Empty;

        public bool HasContinueTarget => ContinueWorldTarget != null || !string.IsNullOrWhiteSpace(ContinueServerAddress);

        public string ContinueSummaryText
        {
            get
            {
                if (ContinueWorldTarget != null)
                {
                    string preset = LocalizationTableTrEn.GetPresetDisplayName(
                        ContinueWorldTarget.Metadata.PresetKind,
                        UserSettings.GameplayAndHud.LanguageCode);
                    return ContinueWorldTarget.Metadata.DisplayName + " · " + preset;
                }

                if (!string.IsNullOrWhiteSpace(ContinueServerAddress))
                {
                    return ContinueServerAddress;
                }

                return string.Empty;
            }
        }

        // Loading screen state
        public float LoadingProgress01 { get; private set; }
        public int LoadingPhaseIndex { get; private set; } = 1;
        public string LoadingPhaseText { get; private set; } = string.Empty;
        public string LoadingTipText { get; private set; } = string.Empty;
        public bool LoadingCanCancel { get; private set; }

        // Reconnect / Error dialog state
        public StratocraftErrorCode ActiveErrorCode { get; private set; } = StratocraftErrorCode.None;
        public string ActiveErrorDetails { get; private set; } = string.Empty;
        public int ReconnectAttemptCount { get; private set; }
        public int MaxReconnectAttempts => ReconnectBackoffSeconds.Length;
        public int NextReconnectDelaySeconds =>
            ReconnectAttemptCount < ReconnectBackoffSeconds.Length
                ? ReconnectBackoffSeconds[ReconnectAttemptCount]
                : ReconnectBackoffSeconds[ReconnectBackoffSeconds.Length - 1];
        public bool CanAttemptAutoReconnect =>
            UserSettings.Network.EnableAutoReconnect &&
            (ActiveErrorCode == StratocraftErrorCode.NetErr01Timeout || ActiveErrorCode == StratocraftErrorCode.NetErr07ConnectionLost) &&
            ReconnectAttemptCount < MaxReconnectAttempts;
        public List<string> MismatchedModEntries { get; } = new List<string>();

        // Clean C# integration event hooks (for merge-wire-neon -> Stage1InteractivePlayController & Networking)
        public event Action<MenuScreenState>? OnScreenChanged;
        public event Action<WorldSlotEntry>? OnStartSingleplayerWorld;
        public event Action<HostSessionRequest>? OnHostListenServer;
        public event Action<JoinServerRequest>? OnJoinServer;
        public event Action<DedicatedLauncherConfig>? OnLaunchDedicatedServer;
        public event Action<UserSettingsConfig>? OnApplyUserSettings;
        public event Action? OnResumeGame;
        public event Action? OnSaveGame;
        public event Action? OnReturnToMainMenu;
        public event Action? OnQuitGame;
        public event Action? OnCancelLoadingRequested;
        public event Action? OnRetryReconnectRequested;

        public MainMenuNavigationViewModel(
            UserSettingsConfig? initialSettings = null,
            ModalInputAndCursorStack? modalStack = null,
            ActionKeybindRegistry? keybinds = null)
        {
            UserSettings = initialSettings != null ? initialSettings.Clone() : new UserSettingsConfig();
            UserSettings.ClampAndValidate();
            ModalStack = modalStack ?? new ModalInputAndCursorStack();
            Keybinds = keybinds ?? new ActionKeybindRegistry();
            Keybinds.LoadFromControlsSettings(UserSettings.Controls);
            ModalStack.PushOrPromote(ModalLayerId.MainMenu);
        }

        public void RefreshContinueTarget(IReadOnlyList<WorldSlotEntry> worlds)
        {
            ContinueWorldTarget = null;
            ContinueServerAddress = UserSettings.Profile.LastConnectedServerAddress;

            if (worlds == null || worlds.Count == 0)
            {
                return;
            }

            if (!string.IsNullOrWhiteSpace(UserSettings.Profile.LastPlayedWorldId))
            {
                for (int i = 0; i < worlds.Count; i++)
                {
                    if (!worlds[i].Metadata.IsCorrupted &&
                        string.Equals(worlds[i].Metadata.WorldId, UserSettings.Profile.LastPlayedWorldId, StringComparison.OrdinalIgnoreCase))
                    {
                        ContinueWorldTarget = worlds[i];
                        return;
                    }
                }
            }

            for (int i = 0; i < worlds.Count; i++)
            {
                if (!worlds[i].Metadata.IsCorrupted)
                {
                    ContinueWorldTarget = worlds[i];
                    return;
                }
            }
        }

        public void NavigateTo(MenuScreenState target, bool pushCurrentToHistory = true)
        {
            if (target == CurrentScreen)
            {
                return;
            }

            if (pushCurrentToHistory &&
                CurrentScreen != MenuScreenState.Loading &&
                CurrentScreen != MenuScreenState.ReconnectDialog &&
                _historyCount < MaxHistoryDepth)
            {
                _history[_historyCount++] = CurrentScreen;
            }

            CurrentScreen = target;
            SyncModalStackForScreen(target);
            OnScreenChanged?.Invoke(target);
        }

        public bool NavigateBack()
        {
            if (CurrentScreen == MenuScreenState.Loading)
            {
                if (LoadingCanCancel)
                {
                    CancelLoading();
                    return true;
                }

                return false;
            }

            if (CurrentScreen == MenuScreenState.EscPause)
            {
                ResumeFromPause();
                return true;
            }

            if (_historyCount > 0)
            {
                MenuScreenState prev = _history[--_historyCount];
                CurrentScreen = prev;
                SyncModalStackForScreen(prev);
                OnScreenChanged?.Invoke(prev);
                return true;
            }

            if (CurrentScreen != MenuScreenState.MainMenu && !IsInActiveGameplaySession)
            {
                CurrentScreen = MenuScreenState.MainMenu;
                SyncModalStackForScreen(MenuScreenState.MainMenu);
                OnScreenChanged?.Invoke(CurrentScreen);
                return true;
            }

            return false;
        }

        public void HandleEscapeKey()
        {
            if (CurrentScreen == MenuScreenState.InGame)
            {
                if (ModalStack.ActiveCount > 0)
                {
                    ModalStack.PopTopForEscapeKey();
                    return;
                }

                OpenPauseMenu();
                return;
            }

            if (CurrentScreen == MenuScreenState.EscPause)
            {
                ResumeFromPause();
                return;
            }

            NavigateBack();
        }

        public void OpenPauseMenu()
        {
            if (!IsInActiveGameplaySession)
            {
                return;
            }

            _historyCount = 0;
            CurrentScreen = MenuScreenState.EscPause;
            ModalStack.PushOrPromote(ModalLayerId.PauseMenu);
            OnScreenChanged?.Invoke(CurrentScreen);
        }

        public void ResumeFromPause()
        {
            if (!IsInActiveGameplaySession)
            {
                return;
            }

            _historyCount = 0;
            ModalStack.Remove(ModalLayerId.SettingsModal);
            ModalStack.Remove(ModalLayerId.PauseMenu);
            CurrentScreen = MenuScreenState.InGame;
            OnScreenChanged?.Invoke(CurrentScreen);
            OnResumeGame?.Invoke();
        }

        /// <summary>
        /// DOK1 Bolum 7.1: Cok oyunculu oturumda ESC menusu zamani ASLA durdurmaz!
        /// </summary>
        public bool ShouldPauseSimulationTimeOnEsc()
        {
            if (CurrentScreen != MenuScreenState.EscPause)
            {
                return false;
            }

            if (IsCurrentSessionMultiplayer)
            {
                return false;
            }

            return UserSettings.GameplayAndHud.SingleplayerEscPausesWorld;
        }

        public void TriggerContinue()
        {
            if (ContinueWorldTarget != null)
            {
                StartSingleplayerWorld(ContinueWorldTarget);
            }
            else if (!string.IsNullOrWhiteSpace(ContinueServerAddress))
            {
                if (ServerBrowserViewModel.TryValidateDirectAddress(
                        ContinueServerAddress,
                        UserSettings.Network.DefaultNetcodePort,
                        out string host,
                        out int port,
                        out _))
                {
                    JoinServer(new JoinServerRequest { HostAddress = host, Port = port });
                }
            }
        }

        public void StartSingleplayerWorld(WorldSlotEntry slot)
        {
            if (slot == null)
            {
                return;
            }

            IsCurrentSessionMultiplayer = false;
            IsCurrentSessionHost = true;
            ActiveSessionInviteCode = string.Empty;
            UserSettings.Profile.LastPlayedWorldId = slot.Metadata.WorldId;
            ContinueWorldTarget = slot;

            BeginLoading(isMultiplayerConnection: false, tipIndex: Math.Abs(slot.Metadata.WorldSeed));
            OnStartSingleplayerWorld?.Invoke(slot);
        }

        public void HostListenServer(HostSessionRequest request)
        {
            if (request == null)
            {
                return;
            }

            IsCurrentSessionMultiplayer = true;
            IsCurrentSessionHost = true;
            ActiveSessionInviteCode = request.InviteCode;
            if (!string.IsNullOrWhiteSpace(request.WorldId))
            {
                UserSettings.Profile.LastPlayedWorldId = request.WorldId;
            }

            BeginLoading(isMultiplayerConnection: true, tipIndex: request.NetcodePort);
            OnHostListenServer?.Invoke(request);
        }

        public void SetActiveSessionInviteCode(string inviteCode)
        {
            ActiveSessionInviteCode = inviteCode ?? string.Empty;
        }

        public void JoinServer(JoinServerRequest request)
        {
            if (request == null)
            {
                return;
            }

            IsCurrentSessionMultiplayer = true;
            IsCurrentSessionHost = false;
            ActiveSessionInviteCode = request.InviteCode;
            UserSettings.Profile.LastConnectedServerAddress = request.HostAddress + ":" + request.Port;
            ContinueServerAddress = UserSettings.Profile.LastConnectedServerAddress;

            BeginLoading(isMultiplayerConnection: true, tipIndex: request.Port);
            OnJoinServer?.Invoke(request);
        }

        public void LaunchDedicatedServer(DedicatedLauncherConfig config)
        {
            if (config == null)
            {
                return;
            }

            config.ClampAndValidate();
            ToastFeed.Publish("Dedicated sunucu yapılandırması başlatılıyor...", 4.0f);
            OnLaunchDedicatedServer?.Invoke(config);
        }

        public void ApplyUserSettings(UserSettingsConfig updated)
        {
            if (updated == null)
            {
                return;
            }

            UserSettings = updated.Clone();
            UserSettings.ClampAndValidate();
            Keybinds.LoadFromControlsSettings(UserSettings.Controls);
            OnApplyUserSettings?.Invoke(UserSettings);
        }

        public void RequestSaveGame()
        {
            if (!IsInActiveGameplaySession)
            {
                return;
            }

            ToastFeed.Publish("Dünya ve yapılar atomik olarak kaydedildi.", 3.5f);
            OnSaveGame?.Invoke();
        }

        public void ReturnToMainMenu()
        {
            IsInActiveGameplaySession = false;
            IsCurrentSessionMultiplayer = false;
            IsCurrentSessionHost = false;
            ActiveSessionInviteCode = string.Empty;
            _historyCount = 0;
            ModalStack.ClearAllForGameplayStart();
            ModalStack.PushOrPromote(ModalLayerId.MainMenu);
            CurrentScreen = MenuScreenState.MainMenu;
            OnScreenChanged?.Invoke(CurrentScreen);
            OnReturnToMainMenu?.Invoke();
        }

        public void RequestQuitGame()
        {
            OnQuitGame?.Invoke();
        }

        public void BeginLoading(bool isMultiplayerConnection, int tipIndex = 0)
        {
            LoadingProgress01 = 0.05f;
            LoadingPhaseIndex = 1;
            LoadingPhaseText = LocalizationTableTrEn.Get("loading.phase.1", UserSettings.GameplayAndHud.LanguageCode);
            LoadingTipText = LocalizationTableTrEn.GetSurvivalTip(tipIndex);
            LoadingCanCancel = isMultiplayerConnection;
            _historyCount = 0;
            CurrentScreen = MenuScreenState.Loading;
            SyncModalStackForScreen(CurrentScreen);
            OnScreenChanged?.Invoke(CurrentScreen);
        }

        public void UpdateLoadingProgress(int phaseIndex, float progress01, string? customPhaseText = null)
        {
            LoadingPhaseIndex = Math.Clamp(phaseIndex, 1, 5);
            LoadingProgress01 = Math.Clamp(progress01, 0f, 1f);
            LoadingPhaseText = !string.IsNullOrWhiteSpace(customPhaseText)
                ? customPhaseText!
                : LocalizationTableTrEn.Get("loading.phase." + LoadingPhaseIndex, UserSettings.GameplayAndHud.LanguageCode);
        }

        public void CompleteLoadingEnterInGame()
        {
            LoadingProgress01 = 1.0f;
            LoadingPhaseIndex = 5;
            IsInActiveGameplaySession = true;
            _historyCount = 0;
            ModalStack.ClearAllForGameplayStart();
            CurrentScreen = MenuScreenState.InGame;
            OnScreenChanged?.Invoke(CurrentScreen);
        }

        public void CancelLoading()
        {
            LoadingCanCancel = false;
            OnCancelLoadingRequested?.Invoke();
            ReturnToMainMenu();
        }

        public void ShowReconnectOrErrorDialog(
            StratocraftErrorCode errorCode,
            string? details = null,
            IReadOnlyList<string>? mismatchedMods = null)
        {
            ActiveErrorCode = errorCode;
            ActiveErrorDetails = details ?? string.Empty;
            ReconnectAttemptCount = 0;
            MismatchedModEntries.Clear();
            if (mismatchedMods != null)
            {
                for (int i = 0; i < mismatchedMods.Count; i++)
                {
                    MismatchedModEntries.Add(mismatchedMods[i]);
                }
            }

            CurrentScreen = MenuScreenState.ReconnectDialog;
            ModalStack.PushOrPromote(ModalLayerId.ReconnectOrErrorDialog);
            OnScreenChanged?.Invoke(CurrentScreen);
        }

        public bool TryAdvanceReconnectAttempt(out int waitDelaySeconds)
        {
            if (ReconnectAttemptCount >= MaxReconnectAttempts)
            {
                waitDelaySeconds = 0;
                return false;
            }

            waitDelaySeconds = ReconnectBackoffSeconds[ReconnectAttemptCount];
            ReconnectAttemptCount++;
            OnRetryReconnectRequested?.Invoke();
            return true;
        }

        private void SyncModalStackForScreen(MenuScreenState screen)
        {
            switch (screen)
            {
                case MenuScreenState.InGame:
                    ModalStack.Remove(ModalLayerId.MainMenu);
                    ModalStack.Remove(ModalLayerId.PauseMenu);
                    ModalStack.Remove(ModalLayerId.SettingsModal);
                    ModalStack.Remove(ModalLayerId.ReconnectOrErrorDialog);
                    break;
                case MenuScreenState.EscPause:
                    ModalStack.Remove(ModalLayerId.SettingsModal);
                    ModalStack.PushOrPromote(ModalLayerId.PauseMenu);
                    break;
                case MenuScreenState.Settings:
                    ModalStack.PushOrPromote(ModalLayerId.SettingsModal);
                    break;
                case MenuScreenState.ReconnectDialog:
                    ModalStack.PushOrPromote(ModalLayerId.ReconnectOrErrorDialog);
                    break;
                default:
                    ModalStack.Remove(ModalLayerId.SettingsModal);
                    ModalStack.Remove(ModalLayerId.ReconnectOrErrorDialog);
                    ModalStack.PushOrPromote(ModalLayerId.MainMenu);
                    break;
            }
        }
    }
}
