#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Stratocraft.UI.Config
{
    public enum DisplayWindowMode : byte
    {
        BorderlessFullscreen = 0,
        Fullscreen = 1,
        Windowed = 2
    }

    public enum VoiceChatActivationMode : byte
    {
        Off = 0,
        PushToTalk = 1,
        VoiceActivation = 2
    }

    public enum ColorblindPaletteMode : byte
    {
        None = 0,
        Deuteranopia = 1,
        Protanopia = 2,
        Tritanopia = 3
    }

    public enum NetDiagnosticOverlayMode : byte
    {
        Off = 0,
        CompactPing = 1,
        FullStats = 2
    }

    public enum WorldInteractionPromptMode : byte
    {
        AlwaysOn = 0,
        OnlyWhenF3Open = 1,
        Off = 2
    }

    [Serializable]
    public struct KeyBindingPair
    {
        public int Primary;
        public int Secondary;

        public KeyBindingPair(int primary, int secondary = 0)
        {
            Primary = primary;
            Secondary = secondary;
        }
    }

    [Serializable]
    public sealed class PlayerProfileSettings
    {
        public string PlayerDisplayName = "GezginUsta";
        public string PlayerDeterministicUuid = string.Empty;
        public int ArmorPreviewPreset = 0;
        public long TotalPlaySeconds = 0;
        public string LastPlayedWorldId = string.Empty;
        public string LastConnectedServerAddress = string.Empty;

        public void ClampAndValidate()
        {
            if (string.IsNullOrWhiteSpace(PlayerDisplayName))
            {
                PlayerDisplayName = "GezginUsta";
            }
            else
            {
                PlayerDisplayName = PlayerDisplayName.Trim();
                if (PlayerDisplayName.Length > 32)
                {
                    PlayerDisplayName = PlayerDisplayName.Substring(0, 32);
                }
            }

            if (string.IsNullOrWhiteSpace(PlayerDeterministicUuid))
            {
                PlayerDeterministicUuid = GenerateDeterministicUuid(PlayerDisplayName);
            }

            ArmorPreviewPreset = Math.Clamp(ArmorPreviewPreset, 0, 5);
            if (TotalPlaySeconds < 0)
            {
                TotalPlaySeconds = 0;
            }

            LastPlayedWorldId ??= string.Empty;
            LastConnectedServerAddress ??= string.Empty;
        }

        public static string GenerateDeterministicUuid(string seedText)
        {
            string input = string.IsNullOrWhiteSpace(seedText) ? "StratocraftPlayer" : seedText.Trim();
            ulong h1 = 14695981039346656037ul;
            ulong h2 = 1099511628211ul ^ 0x9E3779B97F4A7C15ul;
            for (int i = 0; i < input.Length; i++)
            {
                h1 ^= input[i];
                h1 *= 1099511628211ul;
                h2 ^= (ulong)(input[i] * (i + 31));
                h2 *= 1099511628211ul;
            }

            byte[] bytes = new byte[16];
            for (int i = 0; i < 8; i++)
            {
                bytes[i] = (byte)((h1 >> (i * 8)) & 0xFF);
                bytes[8 + i] = (byte)((h2 >> (i * 8)) & 0xFF);
            }

            bytes[6] = (byte)((bytes[6] & 0x0F) | 0x40); // Version 4 format
            bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80); // RFC 4122 variant
            return new Guid(bytes).ToString("D");
        }

        public PlayerProfileSettings Clone()
        {
            return new PlayerProfileSettings
            {
                PlayerDisplayName = PlayerDisplayName,
                PlayerDeterministicUuid = PlayerDeterministicUuid,
                ArmorPreviewPreset = ArmorPreviewPreset,
                TotalPlaySeconds = TotalPlaySeconds,
                LastPlayedWorldId = LastPlayedWorldId,
                LastConnectedServerAddress = LastConnectedServerAddress
            };
        }
    }

    [Serializable]
    public sealed class GraphicsAndPerformanceSettings
    {
        public DisplayWindowMode WindowMode = DisplayWindowMode.BorderlessFullscreen;
        public int ResolutionWidth = 1920;
        public int ResolutionHeight = 1080;
        public int RefreshRateHz = 60;
        public bool VSyncEnabled = true;
        public int InGameFpsCap = 120;            // 0 = Unlimited, else 30..240
        public int MainMenuFpsCap = 60;           // 30..120
        public bool StaticMainMenuBackdrop = false;
        public int RenderScalePercent = 100;      // 50..100
        public int RenderDistanceChunks = 8;      // 6..14
        public int ShadowQuality = 2;             // 0..3
        public int SsaoQuality = 2;               // 0..3
        public int VolumetricCloudQuality = 2;    // 0..3
        public int WaterReflectionQuality = 2;    // 0..3
        public int VfxDensityBudget = 2;          // 0..3
        public float GammaBrightness = 1.0f;      // 0.5..1.5
        public float CameraFieldOfView = 75.0f;   // 60..105

        // DOK2 DBG-CFG-01: 6 kritik performans & optimizasyon bayragi (%100 kalici!)
        public bool EnableSubChunkPartialMeshing = true;
        public bool EnableUndergroundCaveCulling = true;
        public bool EnableDistantHorizonLod = true;
        public bool EnableBurstAndAsyncBakeMesh = true;
        public bool EnableFlowFieldAndSpatialBoids = true;
        public bool EnableViewConeChunkStreaming = false;

        public void ClampAndValidate()
        {
            if (!Enum.IsDefined(typeof(DisplayWindowMode), WindowMode))
            {
                WindowMode = DisplayWindowMode.BorderlessFullscreen;
            }

            ResolutionWidth = Math.Clamp(ResolutionWidth, 1280, 7680);
            ResolutionHeight = Math.Clamp(ResolutionHeight, 720, 4320);
            RefreshRateHz = Math.Clamp(RefreshRateHz, 30, 360);
            InGameFpsCap = InGameFpsCap <= 0 ? 0 : Math.Clamp(InGameFpsCap, 30, 360);
            MainMenuFpsCap = Math.Clamp(MainMenuFpsCap, 30, 120);
            RenderScalePercent = Math.Clamp(RenderScalePercent, 50, 100);
            RenderDistanceChunks = Math.Clamp(RenderDistanceChunks, 6, 14);
            ShadowQuality = Math.Clamp(ShadowQuality, 0, 3);
            SsaoQuality = Math.Clamp(SsaoQuality, 0, 3);
            VolumetricCloudQuality = Math.Clamp(VolumetricCloudQuality, 0, 3);
            WaterReflectionQuality = Math.Clamp(WaterReflectionQuality, 0, 3);
            VfxDensityBudget = Math.Clamp(VfxDensityBudget, 0, 3);
            GammaBrightness = ClampFloat(GammaBrightness, 0.50f, 1.50f, 1.00f);
            CameraFieldOfView = ClampFloat(CameraFieldOfView, 60.0f, 105.0f, 75.0f);
        }

        public GraphicsAndPerformanceSettings Clone()
        {
            return new GraphicsAndPerformanceSettings
            {
                WindowMode = WindowMode,
                ResolutionWidth = ResolutionWidth,
                ResolutionHeight = ResolutionHeight,
                RefreshRateHz = RefreshRateHz,
                VSyncEnabled = VSyncEnabled,
                InGameFpsCap = InGameFpsCap,
                MainMenuFpsCap = MainMenuFpsCap,
                StaticMainMenuBackdrop = StaticMainMenuBackdrop,
                RenderScalePercent = RenderScalePercent,
                RenderDistanceChunks = RenderDistanceChunks,
                ShadowQuality = ShadowQuality,
                SsaoQuality = SsaoQuality,
                VolumetricCloudQuality = VolumetricCloudQuality,
                WaterReflectionQuality = WaterReflectionQuality,
                VfxDensityBudget = VfxDensityBudget,
                GammaBrightness = GammaBrightness,
                CameraFieldOfView = CameraFieldOfView,
                EnableSubChunkPartialMeshing = EnableSubChunkPartialMeshing,
                EnableUndergroundCaveCulling = EnableUndergroundCaveCulling,
                EnableDistantHorizonLod = EnableDistantHorizonLod,
                EnableBurstAndAsyncBakeMesh = EnableBurstAndAsyncBakeMesh,
                EnableFlowFieldAndSpatialBoids = EnableFlowFieldAndSpatialBoids,
                EnableViewConeChunkStreaming = EnableViewConeChunkStreaming
            };
        }

        private static float ClampFloat(float v, float min, float max, float fallback)
        {
            if (float.IsNaN(v) || float.IsInfinity(v)) return fallback;
            return v < min ? min : (v > max ? max : v);
        }
    }

    [Serializable]
    public sealed class AudioUserSettings
    {
        public float MasterVolume = 0.85f;
        public float CombatSfxVolume = 0.90f;
        public float InteractionSfxVolume = 0.85f;
        public float AmbientVolume = 0.75f;
        public float MusicVolume = 0.65f;
        public float UiVolume = 0.80f;
        public float MicrophoneGainVolume = 0.85f;
        public float VoiceReceiveVolume = 0.90f;
        public string PreferredOutputDevice = "Default";
        public string PreferredMicrophoneDevice = "Default";
        public VoiceChatActivationMode VoiceChatMode = VoiceChatActivationMode.PushToTalk;
        public float VoiceNoiseGateDb = -42.0f;
        public bool EnableProximity3dVoice = true;
        public bool MuteWhenUnfocused = false;

        public void ClampAndValidate()
        {
            MasterVolume = Clamp01(MasterVolume, 0.85f);
            CombatSfxVolume = Clamp01(CombatSfxVolume, 0.90f);
            InteractionSfxVolume = Clamp01(InteractionSfxVolume, 0.85f);
            AmbientVolume = Clamp01(AmbientVolume, 0.75f);
            MusicVolume = Clamp01(MusicVolume, 0.65f);
            UiVolume = Clamp01(UiVolume, 0.80f);
            MicrophoneGainVolume = Clamp01(MicrophoneGainVolume, 0.85f);
            VoiceReceiveVolume = Clamp01(VoiceReceiveVolume, 0.90f);
            PreferredOutputDevice = string.IsNullOrWhiteSpace(PreferredOutputDevice) ? "Default" : PreferredOutputDevice.Trim();
            PreferredMicrophoneDevice = string.IsNullOrWhiteSpace(PreferredMicrophoneDevice) ? "Default" : PreferredMicrophoneDevice.Trim();
            if (!Enum.IsDefined(typeof(VoiceChatActivationMode), VoiceChatMode))
            {
                VoiceChatMode = VoiceChatActivationMode.PushToTalk;
            }

            if (float.IsNaN(VoiceNoiseGateDb) || float.IsInfinity(VoiceNoiseGateDb))
            {
                VoiceNoiseGateDb = -42.0f;
            }
            else
            {
                VoiceNoiseGateDb = Math.Clamp(VoiceNoiseGateDb, -80.0f, -5.0f);
            }
        }

        public AudioUserSettings Clone()
        {
            return new AudioUserSettings
            {
                MasterVolume = MasterVolume,
                CombatSfxVolume = CombatSfxVolume,
                InteractionSfxVolume = InteractionSfxVolume,
                AmbientVolume = AmbientVolume,
                MusicVolume = MusicVolume,
                UiVolume = UiVolume,
                MicrophoneGainVolume = MicrophoneGainVolume,
                VoiceReceiveVolume = VoiceReceiveVolume,
                PreferredOutputDevice = PreferredOutputDevice,
                PreferredMicrophoneDevice = PreferredMicrophoneDevice,
                VoiceChatMode = VoiceChatMode,
                VoiceNoiseGateDb = VoiceNoiseGateDb,
                EnableProximity3dVoice = EnableProximity3dVoice,
                MuteWhenUnfocused = MuteWhenUnfocused
            };
        }

        private static float Clamp01(float v, float fallback)
        {
            if (float.IsNaN(v) || float.IsInfinity(v)) return fallback;
            return v < 0f ? 0f : (v > 1f ? 1f : v);
        }

        private static float ClampRange(float v, float min, float max, float fallback)
        {
            if (float.IsNaN(v) || float.IsInfinity(v)) return fallback;
            return v < min ? min : (v > max ? max : v);
        }
    }

    [Serializable]
    public sealed class ControlsUserSettings
    {
        public float MouseSensitivity = 1.00f;                 // [0.15 .. 3.00]
        public float MeleeSwingSensitivityMultiplier = 1.00f;  // [0.25 .. 3.00]
        public bool InvertMouseY = false;
        public float CameraFieldOfView = 75.0f;                // [60.0 .. 105.0]
        public float WeaponViewDistanceOffset = 0.0f;          // [-0.06 .. +0.20]
        public bool AllowDeveloperDebugHotkeys = false;
        public bool ToggleCrouch = false;
        public bool ToggleSprint = false;
        public int CourseAssistKeyCode = 118;                   // KeyCode.V
        [NonSerialized]
        public Dictionary<string, KeyBindingPair> Bindings = new Dictionary<string, KeyBindingPair>(StringComparer.OrdinalIgnoreCase);

        public void ClampAndValidate()
        {
            MouseSensitivity = ClampFloat(MouseSensitivity, 0.15f, 3.00f, 1.00f);
            MeleeSwingSensitivityMultiplier = ClampFloat(MeleeSwingSensitivityMultiplier, 0.25f, 3.00f, 1.00f);
            CameraFieldOfView = ClampFloat(CameraFieldOfView, 60.0f, 105.0f, 75.0f);
            WeaponViewDistanceOffset = ClampFloat(WeaponViewDistanceOffset, -0.06f, 0.20f, 0.0f);
            if (CourseAssistKeyCode <= 0) CourseAssistKeyCode = 118;
            Bindings ??= new Dictionary<string, KeyBindingPair>(StringComparer.OrdinalIgnoreCase);
        }

        public ControlsUserSettings Clone()
        {
            var copy = new ControlsUserSettings
            {
                MouseSensitivity = MouseSensitivity,
                MeleeSwingSensitivityMultiplier = MeleeSwingSensitivityMultiplier,
                InvertMouseY = InvertMouseY,
                CameraFieldOfView = CameraFieldOfView,
                WeaponViewDistanceOffset = WeaponViewDistanceOffset,
                AllowDeveloperDebugHotkeys = AllowDeveloperDebugHotkeys,
                ToggleCrouch = ToggleCrouch,
                ToggleSprint = ToggleSprint,
                CourseAssistKeyCode = CourseAssistKeyCode,
                Bindings = new Dictionary<string, KeyBindingPair>(StringComparer.OrdinalIgnoreCase)
            };

            if (Bindings != null)
            {
                foreach (KeyValuePair<string, KeyBindingPair> kv in Bindings)
                {
                    copy.Bindings[kv.Key] = kv.Value;
                }
            }

            return copy;
        }

        private static float ClampFloat(float v, float min, float max, float fallback)
        {
            if (float.IsNaN(v) || float.IsInfinity(v)) return fallback;
            return v < min ? min : (v > max ? max : v);
        }
    }

    [Serializable]
    public sealed class GameplayAndHudSettings
    {
        public string LanguageCode = "TR";
        public int DifficultyPreset = 2;              // 0:Barışçıl 1:Kolay 2:Normal 3:Zor 4:Kâbus 5:Özel
        public int HudScalePercent = 100;             // 75..150
        public int SafeAreaPaddingPx = 16;            // 0..64
        public int CrosshairStyle = 1;                // 0..3
        public float CrosshairOpacity = 0.90f;        // 0.0..1.0
        public bool EnableFeedbackToasts = true;
        public bool EnableEnvironmentalEffects = true;
        public float TimeScaleMultiplier = 1.00f;
        public float CreatureAggressionMultiplier = 1.00f;
        public float CreatureHealthMultiplier = 1.00f;
        public float CreatureDamageMultiplier = 1.00f;
        public float PlayerCombatDamageMultiplier = 1.00f;
        public float MiningSpeedMultiplier = 1.00f;
        public float PlayerMoveSpeedMultiplier = 1.00f;
        public float PlayerJumpMultiplier = 1.00f;
        public float StaminaDrainMultiplier = 1.00f;
        public float ToolDurabilityLossMultiplier = 1.00f;
        public bool ShowDamageNumbers = true;
        public bool ShowTelemetryFpsOverlay = false;
        public bool ShowNewPlayerOnboardingHints = true;
        public bool SingleplayerEscPausesWorld = false;
        public ColorblindPaletteMode ColorblindMode = ColorblindPaletteMode.None;
        public float CameraShakeScale = 1.00f;        // 0.0..1.0
        public bool EnableAcousticSubtitles = true;
        public string SqliteTelemetryLogLevel = "Information";

        public static Action<byte, byte, byte>? OnPromptSettingsLiveChanged;

        // 5N1K Evrensel Sembol Etkilesim Dili (0-Tofu Piksel Atlas + 6 Kategori Filtresi)
        public WorldInteractionPromptMode InteractionPromptMode = WorldInteractionPromptMode.AlwaysOn;
        public bool PromptCatGroundItems = true;
        public bool PromptCatStations = true;
        public bool PromptCatStructures = true;
        public bool PromptCatTerrainAndNature = true;
        public bool PromptCatVehiclesAndMachines = true;
        public bool PromptCatBlockedReasons = true;

        public byte ComputePromptCategoryMask()
        {
            byte mask = 0;
            if (PromptCatGroundItems) mask |= 1 << 0;
            if (PromptCatStations) mask |= 1 << 1;
            if (PromptCatStructures) mask |= 1 << 2;
            if (PromptCatTerrainAndNature) mask |= 1 << 3;
            if (PromptCatVehiclesAndMachines) mask |= 1 << 4;
            if (PromptCatBlockedReasons) mask |= 1 << 5;
            return mask;
        }

        public void ApplyPromptCategoryMask(byte mask)
        {
            PromptCatGroundItems = (mask & (1 << 0)) != 0;
            PromptCatStations = (mask & (1 << 1)) != 0;
            PromptCatStructures = (mask & (1 << 2)) != 0;
            PromptCatTerrainAndNature = (mask & (1 << 3)) != 0;
            PromptCatVehiclesAndMachines = (mask & (1 << 4)) != 0;
            PromptCatBlockedReasons = (mask & (1 << 5)) != 0;
        }

        public void ClampAndValidate()
        {
            LanguageCode = string.Equals(LanguageCode, "EN", StringComparison.OrdinalIgnoreCase) ? "EN" : "TR";
            DifficultyPreset = Math.Clamp(DifficultyPreset, 0, 5);
            HudScalePercent = Math.Clamp(HudScalePercent, 75, 150);
            SafeAreaPaddingPx = Math.Clamp(SafeAreaPaddingPx, 0, 64);
            CrosshairStyle = Math.Clamp(CrosshairStyle, 0, 3);
            CrosshairOpacity = Clamp01(CrosshairOpacity, 0.90f);
            CameraShakeScale = Clamp01(CameraShakeScale, 1.00f);
            TimeScaleMultiplier = ClampRange(TimeScaleMultiplier, 1.00f, 600.0f, 1.00f);
            CreatureAggressionMultiplier = ClampRange(CreatureAggressionMultiplier, 0.00f, 3.00f, 1.00f);
            CreatureHealthMultiplier = ClampRange(CreatureHealthMultiplier, 0.25f, 4.00f, 1.00f);
            CreatureDamageMultiplier = ClampRange(CreatureDamageMultiplier, 0.00f, 4.00f, 1.00f);
            PlayerCombatDamageMultiplier = ClampRange(PlayerCombatDamageMultiplier, 0.50f, 5.00f, 1.00f);
            MiningSpeedMultiplier = ClampRange(MiningSpeedMultiplier, 0.50f, 5.00f, 1.00f);
            PlayerMoveSpeedMultiplier = ClampRange(PlayerMoveSpeedMultiplier, 0.50f, 2.50f, 1.00f);
            PlayerJumpMultiplier = ClampRange(PlayerJumpMultiplier, 0.50f, 2.50f, 1.00f);
            StaminaDrainMultiplier = ClampRange(StaminaDrainMultiplier, 0.00f, 2.00f, 1.00f);
            ToolDurabilityLossMultiplier = ClampRange(ToolDurabilityLossMultiplier, 0.00f, 2.00f, 1.00f);
            if (!Enum.IsDefined(typeof(ColorblindPaletteMode), ColorblindMode))
            {
                ColorblindMode = ColorblindPaletteMode.None;
            }

            if (string.IsNullOrWhiteSpace(SqliteTelemetryLogLevel))
            {
                SqliteTelemetryLogLevel = "Information";
            }

            if (!Enum.IsDefined(typeof(WorldInteractionPromptMode), InteractionPromptMode))
            {
                InteractionPromptMode = WorldInteractionPromptMode.AlwaysOn;
            }
        }

        public GameplayAndHudSettings Clone()
        {
            return new GameplayAndHudSettings
            {
                LanguageCode = LanguageCode,
                DifficultyPreset = DifficultyPreset,
                HudScalePercent = HudScalePercent,
                SafeAreaPaddingPx = SafeAreaPaddingPx,
                CrosshairStyle = CrosshairStyle,
                CrosshairOpacity = CrosshairOpacity,
                EnableFeedbackToasts = EnableFeedbackToasts,
                EnableEnvironmentalEffects = EnableEnvironmentalEffects,
                TimeScaleMultiplier = TimeScaleMultiplier,
                CreatureAggressionMultiplier = CreatureAggressionMultiplier,
                CreatureHealthMultiplier = CreatureHealthMultiplier,
                CreatureDamageMultiplier = CreatureDamageMultiplier,
                PlayerCombatDamageMultiplier = PlayerCombatDamageMultiplier,
                MiningSpeedMultiplier = MiningSpeedMultiplier,
                PlayerMoveSpeedMultiplier = PlayerMoveSpeedMultiplier,
                PlayerJumpMultiplier = PlayerJumpMultiplier,
                StaminaDrainMultiplier = StaminaDrainMultiplier,
                ToolDurabilityLossMultiplier = ToolDurabilityLossMultiplier,
                ShowDamageNumbers = ShowDamageNumbers,
                ShowTelemetryFpsOverlay = ShowTelemetryFpsOverlay,
                ShowNewPlayerOnboardingHints = ShowNewPlayerOnboardingHints,
                SingleplayerEscPausesWorld = SingleplayerEscPausesWorld,
                ColorblindMode = ColorblindMode,
                CameraShakeScale = CameraShakeScale,
                EnableAcousticSubtitles = EnableAcousticSubtitles,
                SqliteTelemetryLogLevel = SqliteTelemetryLogLevel,
                InteractionPromptMode = InteractionPromptMode,
                PromptCatGroundItems = PromptCatGroundItems,
                PromptCatStations = PromptCatStations,
                PromptCatStructures = PromptCatStructures,
                PromptCatTerrainAndNature = PromptCatTerrainAndNature,
                PromptCatVehiclesAndMachines = PromptCatVehiclesAndMachines,
                PromptCatBlockedReasons = PromptCatBlockedReasons
            };
        }

        private static float Clamp01(float v, float fallback)
        {
            if (float.IsNaN(v) || float.IsInfinity(v)) return fallback;
            return v < 0f ? 0f : (v > 1f ? 1f : v);
        }

        private static float ClampRange(float v, float min, float max, float fallback)
        {
            if (float.IsNaN(v) || float.IsInfinity(v)) return fallback;
            return v < min ? min : (v > max ? max : v);
        }
    }

    [Serializable]
    public sealed class NetworkUserSettings
    {
        public string PreferredRegion = "TR-ME";
        public int BandwidthProfileKbps = 128;        // 64, 128, 256
        public int DefaultNetcodePort = 7777;         // 1024..65535
        public int DefaultVoxelStreamPort = 7778;     // 1024..65535
        public bool EnableLanAutoDiscovery = true;
        public bool EnableAutoReconnect = true;
        public bool EnableAutoRelayFallback = true;
        public NetDiagnosticOverlayMode NetDiagnosticOverlayMode = NetDiagnosticOverlayMode.CompactPing;

        public void ClampAndValidate()
        {
            if (string.IsNullOrWhiteSpace(PreferredRegion))
            {
                PreferredRegion = "TR-ME";
            }
            else
            {
                PreferredRegion = PreferredRegion.Trim();
            }

            if (BandwidthProfileKbps <= 64) BandwidthProfileKbps = 64;
            else if (BandwidthProfileKbps <= 128) BandwidthProfileKbps = 128;
            else BandwidthProfileKbps = 256;

            DefaultNetcodePort = Math.Clamp(DefaultNetcodePort, 1024, 65535);
            DefaultVoxelStreamPort = Math.Clamp(DefaultVoxelStreamPort, 1024, 65535);
            if (DefaultVoxelStreamPort == DefaultNetcodePort)
            {
                DefaultVoxelStreamPort = DefaultNetcodePort < 65535 ? DefaultNetcodePort + 1 : DefaultNetcodePort - 1;
            }

            if (!Enum.IsDefined(typeof(NetDiagnosticOverlayMode), NetDiagnosticOverlayMode))
            {
                NetDiagnosticOverlayMode = NetDiagnosticOverlayMode.CompactPing;
            }
        }

        public NetworkUserSettings Clone()
        {
            return new NetworkUserSettings
            {
                PreferredRegion = PreferredRegion,
                BandwidthProfileKbps = BandwidthProfileKbps,
                DefaultNetcodePort = DefaultNetcodePort,
                DefaultVoxelStreamPort = DefaultVoxelStreamPort,
                EnableLanAutoDiscovery = EnableLanAutoDiscovery,
                EnableAutoReconnect = EnableAutoReconnect,
                EnableAutoRelayFallback = EnableAutoRelayFallback,
                NetDiagnosticOverlayMode = NetDiagnosticOverlayMode
            };
        }
    }

    /// <summary>
    /// 5 sekmeli istemci ayarlari (user_settings_v1.json) + eski PlayerPrefs anahtarlarindan tek seferlik goc.
    /// </summary>
    [Serializable]
    public sealed class UserSettingsConfig
    {
        public const int CurrentSchemaVersion = 1;
        public const string DefaultFileName = "user_settings_v1.json";

        public int SchemaVersion = CurrentSchemaVersion;
        public bool LegacyPrefsMigrated = false;

        public PlayerProfileSettings Profile = new PlayerProfileSettings();
        public GraphicsAndPerformanceSettings GraphicsAndPerformance = new GraphicsAndPerformanceSettings();
        public AudioUserSettings Audio = new AudioUserSettings();
        public ControlsUserSettings Controls = new ControlsUserSettings();
        public GameplayAndHudSettings GameplayAndHud = new GameplayAndHudSettings();
        public NetworkUserSettings Network = new NetworkUserSettings();

        public void ClampAndValidate()
        {
            SchemaVersion = CurrentSchemaVersion;
            Profile ??= new PlayerProfileSettings();
            GraphicsAndPerformance ??= new GraphicsAndPerformanceSettings();
            Audio ??= new AudioUserSettings();
            Controls ??= new ControlsUserSettings();
            GameplayAndHud ??= new GameplayAndHudSettings();
            Network ??= new NetworkUserSettings();

            Profile.ClampAndValidate();
            GraphicsAndPerformance.ClampAndValidate();
            Audio.ClampAndValidate();
            Controls.ClampAndValidate();
            GameplayAndHud.ClampAndValidate();
            Network.ClampAndValidate();

            // Keep FOV synchronized across Graphics and Controls views
            Controls.CameraFieldOfView = GraphicsAndPerformance.CameraFieldOfView;
        }

        public UserSettingsConfig Clone()
        {
            return new UserSettingsConfig
            {
                SchemaVersion = SchemaVersion,
                LegacyPrefsMigrated = LegacyPrefsMigrated,
                Profile = Profile.Clone(),
                GraphicsAndPerformance = GraphicsAndPerformance.Clone(),
                Audio = Audio.Clone(),
                Controls = Controls.Clone(),
                GameplayAndHud = GameplayAndHud.Clone(),
                Network = Network.Clone()
            };
        }

        /// <summary>
        /// Eski Stage1GameSettings PlayerPrefs anahtarlarindan (DOK2 DBG-CFG-01) tek seferlik guvenli goc.
        /// </summary>
        public bool MigrateFromLegacyPrefs(
            Func<string, bool> hasKey,
            Func<string, float, float> getFloat,
            Func<string, int, int> getInt)
        {
            if (LegacyPrefsMigrated || hasKey == null || getFloat == null || getInt == null)
            {
                return false;
            }

            bool migratedAny = false;
            if (hasKey("SC_MouseSens"))
            {
                Controls.MouseSensitivity = getFloat("SC_MouseSens", Controls.MouseSensitivity);
                migratedAny = true;
            }

            if (hasKey("SC_InvertY"))
            {
                Controls.InvertMouseY = getInt("SC_InvertY", 0) != 0;
                migratedAny = true;
            }

            if (hasKey("SC_CamFov"))
            {
                float fov = getFloat("SC_CamFov", GraphicsAndPerformance.CameraFieldOfView);
                GraphicsAndPerformance.CameraFieldOfView = fov;
                Controls.CameraFieldOfView = fov;
                migratedAny = true;
            }

            if (hasKey("SC_WeaponViewDist"))
            {
                Controls.WeaponViewDistanceOffset = getFloat("SC_WeaponViewDist", Controls.WeaponViewDistanceOffset);
                migratedAny = true;
            }

            if (hasKey("SC_RenderDist_v3"))
            {
                GraphicsAndPerformance.RenderDistanceChunks = getInt("SC_RenderDist_v3", GraphicsAndPerformance.RenderDistanceChunks);
                migratedAny = true;
            }

            if (hasKey("SC_MasterVol"))
            {
                Audio.MasterVolume = getFloat("SC_MasterVol", Audio.MasterVolume);
                migratedAny = true;
            }

            if (hasKey("SC_CombatVol"))
            {
                Audio.CombatSfxVolume = getFloat("SC_CombatVol", Audio.CombatSfxVolume);
                migratedAny = true;
            }

            if (hasKey("SC_AmbientVol"))
            {
                Audio.AmbientVolume = getFloat("SC_AmbientVol", Audio.AmbientVolume);
                migratedAny = true;
            }

            migratedAny |= TryMigrateKey(hasKey, getInt, "SC_Key_Backpack", "Backpack");
            migratedAny |= TryMigrateKey(hasKey, getInt, "SC_Key_Crystal", "MatterCrystal");
            migratedAny |= TryMigrateKey(hasKey, getInt, "SC_Key_Interact", "Interact");
            migratedAny |= TryMigrateKey(hasKey, getInt, "SC_Key_Stance", "MartialStance");
            migratedAny |= TryMigrateKey(hasKey, getInt, "SC_Key_Kick", "KickOrBash");
            migratedAny |= TryMigrateKey(hasKey, getInt, "SC_Key_Feint", "FeintOrSheathe");
            migratedAny |= TryMigrateKey(hasKey, getInt, "SC_Key_Drop", "QuickDrop");
            migratedAny |= TryMigrateKey(hasKey, getInt, "SC_Key_Prone", "Prone");
            migratedAny |= TryMigrateKey(hasKey, getInt, "SC_Key_Dodge", "Dodge");
            migratedAny |= TryMigrateKey(hasKey, getInt, "SC_Key_Cam", "CameraToggle");

            if (hasKey("SC_Key_CourseAssist")) { Controls.CourseAssistKeyCode = getInt("SC_Key_CourseAssist", Controls.CourseAssistKeyCode); migratedAny = true; }
            if (hasKey("SC_EnvEffects")) { GameplayAndHud.EnableEnvironmentalEffects = getInt("SC_EnvEffects", 1) != 0; migratedAny = true; }
            if (hasKey("SC_ShowHudToasts")) { GameplayAndHud.EnableFeedbackToasts = getInt("SC_ShowHudToasts", 1) != 0; migratedAny = true; }
            if (hasKey("SC_PromptMode")) { GameplayAndHud.InteractionPromptMode = (WorldInteractionPromptMode)Math.Clamp(getInt("SC_PromptMode", 0), 0, 2); migratedAny = true; }
            if (hasKey("SC_PromptCatMask")) { GameplayAndHud.ApplyPromptCategoryMask((byte)(getInt("SC_PromptCatMask", 0x3F) & 0x3F)); migratedAny = true; }
            if (hasKey("SC_TimeScaleMult")) { GameplayAndHud.TimeScaleMultiplier = getFloat("SC_TimeScaleMult", GameplayAndHud.TimeScaleMultiplier); migratedAny = true; }
            if (hasKey("SC_DiffPreset")) { GameplayAndHud.DifficultyPreset = getInt("SC_DiffPreset", GameplayAndHud.DifficultyPreset); migratedAny = true; }
            if (hasKey("SC_MobAggro")) { GameplayAndHud.CreatureAggressionMultiplier = getFloat("SC_MobAggro", GameplayAndHud.CreatureAggressionMultiplier); migratedAny = true; }
            if (hasKey("SC_MobHp")) { GameplayAndHud.CreatureHealthMultiplier = getFloat("SC_MobHp", GameplayAndHud.CreatureHealthMultiplier); migratedAny = true; }
            if (hasKey("SC_MobDmg")) { GameplayAndHud.CreatureDamageMultiplier = getFloat("SC_MobDmg", GameplayAndHud.CreatureDamageMultiplier); migratedAny = true; }
            if (hasKey("SC_PlrDmg")) { GameplayAndHud.PlayerCombatDamageMultiplier = getFloat("SC_PlrDmg", GameplayAndHud.PlayerCombatDamageMultiplier); migratedAny = true; }
            if (hasKey("SC_MineSpd")) { GameplayAndHud.MiningSpeedMultiplier = getFloat("SC_MineSpd", GameplayAndHud.MiningSpeedMultiplier); migratedAny = true; }
            if (hasKey("SC_MoveSpd")) { GameplayAndHud.PlayerMoveSpeedMultiplier = getFloat("SC_MoveSpd", GameplayAndHud.PlayerMoveSpeedMultiplier); migratedAny = true; }
            if (hasKey("SC_JumpMult")) { GameplayAndHud.PlayerJumpMultiplier = getFloat("SC_JumpMult", GameplayAndHud.PlayerJumpMultiplier); migratedAny = true; }
            if (hasKey("SC_StamDrain")) { GameplayAndHud.StaminaDrainMultiplier = getFloat("SC_StamDrain", GameplayAndHud.StaminaDrainMultiplier); migratedAny = true; }
            if (hasKey("SC_ToolLoss")) { GameplayAndHud.ToolDurabilityLossMultiplier = getFloat("SC_ToolLoss", GameplayAndHud.ToolDurabilityLossMultiplier); migratedAny = true; }
            if (hasKey("SC_Perf_SubChunkPartial")) { GraphicsAndPerformance.EnableSubChunkPartialMeshing = getInt("SC_Perf_SubChunkPartial", 1) != 0; migratedAny = true; }
            if (hasKey("SC_Perf_CaveCulling")) { GraphicsAndPerformance.EnableUndergroundCaveCulling = getInt("SC_Perf_CaveCulling", 1) != 0; migratedAny = true; }
            if (hasKey("SC_Perf_DistantLod")) { GraphicsAndPerformance.EnableDistantHorizonLod = getInt("SC_Perf_DistantLod", 1) != 0; migratedAny = true; }
            if (hasKey("SC_Perf_BurstAsyncBake")) { GraphicsAndPerformance.EnableBurstAndAsyncBakeMesh = getInt("SC_Perf_BurstAsyncBake", 1) != 0; migratedAny = true; }
            if (hasKey("SC_Perf_FlowBoids")) { GraphicsAndPerformance.EnableFlowFieldAndSpatialBoids = getInt("SC_Perf_FlowBoids", 1) != 0; migratedAny = true; }
            if (hasKey("SC_Perf_ViewConeStream")) { GraphicsAndPerformance.EnableViewConeChunkStreaming = getInt("SC_Perf_ViewConeStream", 0) != 0; migratedAny = true; }

            LegacyPrefsMigrated = true;
            ClampAndValidate();
            return migratedAny;
        }

        private bool TryMigrateKey(
            Func<string, bool> hasKey,
            Func<string, int, int> getInt,
            string prefKey,
            string actionName)
        {
            if (!hasKey(prefKey))
            {
                return false;
            }

            int kc = getInt(prefKey, 0);
            if (kc > 0)
            {
                Controls.Bindings[actionName] = new KeyBindingPair(kc, 0);
                return true;
            }

            return false;
        }

        public string ToJson(bool indented = true)
        {
            ClampAndValidate();

            var bindingsObj = new Dictionary<string, object?>();
            foreach (KeyValuePair<string, KeyBindingPair> kv in Controls.Bindings)
            {
                bindingsObj[kv.Key] = new Dictionary<string, object?>
                {
                    ["primary"] = kv.Value.Primary,
                    ["secondary"] = kv.Value.Secondary
                };
            }

            var root = new Dictionary<string, object?>
            {
                ["schemaVersion"] = SchemaVersion,
                ["legacyPrefsMigrated"] = LegacyPrefsMigrated,
                ["profile"] = new Dictionary<string, object?>
                {
                    ["playerDisplayName"] = Profile.PlayerDisplayName,
                    ["playerDeterministicUuid"] = Profile.PlayerDeterministicUuid,
                    ["armorPreviewPreset"] = Profile.ArmorPreviewPreset,
                    ["totalPlaySeconds"] = Profile.TotalPlaySeconds,
                    ["lastPlayedWorldId"] = Profile.LastPlayedWorldId,
                    ["lastConnectedServerAddress"] = Profile.LastConnectedServerAddress
                },
                ["graphicsAndPerformance"] = new Dictionary<string, object?>
                {
                    ["windowMode"] = GraphicsAndPerformance.WindowMode.ToString(),
                    ["resolutionWidth"] = GraphicsAndPerformance.ResolutionWidth,
                    ["resolutionHeight"] = GraphicsAndPerformance.ResolutionHeight,
                    ["refreshRateHz"] = GraphicsAndPerformance.RefreshRateHz,
                    ["vSyncEnabled"] = GraphicsAndPerformance.VSyncEnabled,
                    ["inGameFpsCap"] = GraphicsAndPerformance.InGameFpsCap,
                    ["mainMenuFpsCap"] = GraphicsAndPerformance.MainMenuFpsCap,
                    ["staticMainMenuBackdrop"] = GraphicsAndPerformance.StaticMainMenuBackdrop,
                    ["renderScalePercent"] = GraphicsAndPerformance.RenderScalePercent,
                    ["renderDistanceChunks"] = GraphicsAndPerformance.RenderDistanceChunks,
                    ["shadowQuality"] = GraphicsAndPerformance.ShadowQuality,
                    ["ssaoQuality"] = GraphicsAndPerformance.SsaoQuality,
                    ["volumetricCloudQuality"] = GraphicsAndPerformance.VolumetricCloudQuality,
                    ["waterReflectionQuality"] = GraphicsAndPerformance.WaterReflectionQuality,
                    ["vfxDensityBudget"] = GraphicsAndPerformance.VfxDensityBudget,
                    ["gammaBrightness"] = GraphicsAndPerformance.GammaBrightness,
                    ["cameraFieldOfView"] = GraphicsAndPerformance.CameraFieldOfView,
                    ["enableSubChunkPartialMeshing"] = GraphicsAndPerformance.EnableSubChunkPartialMeshing,
                    ["enableUndergroundCaveCulling"] = GraphicsAndPerformance.EnableUndergroundCaveCulling,
                    ["enableDistantHorizonLod"] = GraphicsAndPerformance.EnableDistantHorizonLod,
                    ["enableBurstAndAsyncBakeMesh"] = GraphicsAndPerformance.EnableBurstAndAsyncBakeMesh,
                    ["enableFlowFieldAndSpatialBoids"] = GraphicsAndPerformance.EnableFlowFieldAndSpatialBoids,
                    ["enableViewConeChunkStreaming"] = GraphicsAndPerformance.EnableViewConeChunkStreaming
                },
                ["audio"] = new Dictionary<string, object?>
                {
                    ["masterVolume"] = Audio.MasterVolume,
                    ["combatSfxVolume"] = Audio.CombatSfxVolume,
                    ["interactionSfxVolume"] = Audio.InteractionSfxVolume,
                    ["ambientVolume"] = Audio.AmbientVolume,
                    ["musicVolume"] = Audio.MusicVolume,
                    ["uiVolume"] = Audio.UiVolume,
                    ["microphoneGainVolume"] = Audio.MicrophoneGainVolume,
                    ["voiceReceiveVolume"] = Audio.VoiceReceiveVolume,
                    ["preferredOutputDevice"] = Audio.PreferredOutputDevice,
                    ["preferredMicrophoneDevice"] = Audio.PreferredMicrophoneDevice,
                    ["voiceChatMode"] = Audio.VoiceChatMode.ToString(),
                    ["voiceNoiseGateDb"] = Audio.VoiceNoiseGateDb,
                    ["enableProximity3dVoice"] = Audio.EnableProximity3dVoice,
                    ["muteWhenUnfocused"] = Audio.MuteWhenUnfocused
                },
                ["controls"] = new Dictionary<string, object?>
                {
                    ["mouseSensitivity"] = Controls.MouseSensitivity,
                    ["meleeSwingSensitivityMultiplier"] = Controls.MeleeSwingSensitivityMultiplier,
                    ["invertMouseY"] = Controls.InvertMouseY,
                    ["cameraFieldOfView"] = Controls.CameraFieldOfView,
                    ["weaponViewDistanceOffset"] = Controls.WeaponViewDistanceOffset,
                    ["allowDeveloperDebugHotkeys"] = Controls.AllowDeveloperDebugHotkeys,
                    ["toggleCrouch"] = Controls.ToggleCrouch,
                    ["toggleSprint"] = Controls.ToggleSprint,
                    ["courseAssistKeyCode"] = Controls.CourseAssistKeyCode,
                    ["bindings"] = bindingsObj
                },
                ["gameplayAndHud"] = new Dictionary<string, object?>
                {
                    ["languageCode"] = GameplayAndHud.LanguageCode,
                    ["difficultyPreset"] = GameplayAndHud.DifficultyPreset,
                    ["hudScalePercent"] = GameplayAndHud.HudScalePercent,
                    ["safeAreaPaddingPx"] = GameplayAndHud.SafeAreaPaddingPx,
                    ["crosshairStyle"] = GameplayAndHud.CrosshairStyle,
                    ["crosshairOpacity"] = GameplayAndHud.CrosshairOpacity,
                    ["enableFeedbackToasts"] = GameplayAndHud.EnableFeedbackToasts,
                    ["enableEnvironmentalEffects"] = GameplayAndHud.EnableEnvironmentalEffects,
                    ["timeScaleMultiplier"] = GameplayAndHud.TimeScaleMultiplier,
                    ["creatureAggressionMultiplier"] = GameplayAndHud.CreatureAggressionMultiplier,
                    ["creatureHealthMultiplier"] = GameplayAndHud.CreatureHealthMultiplier,
                    ["creatureDamageMultiplier"] = GameplayAndHud.CreatureDamageMultiplier,
                    ["playerCombatDamageMultiplier"] = GameplayAndHud.PlayerCombatDamageMultiplier,
                    ["miningSpeedMultiplier"] = GameplayAndHud.MiningSpeedMultiplier,
                    ["playerMoveSpeedMultiplier"] = GameplayAndHud.PlayerMoveSpeedMultiplier,
                    ["playerJumpMultiplier"] = GameplayAndHud.PlayerJumpMultiplier,
                    ["staminaDrainMultiplier"] = GameplayAndHud.StaminaDrainMultiplier,
                    ["toolDurabilityLossMultiplier"] = GameplayAndHud.ToolDurabilityLossMultiplier,
                    ["showDamageNumbers"] = GameplayAndHud.ShowDamageNumbers,
                    ["showTelemetryFpsOverlay"] = GameplayAndHud.ShowTelemetryFpsOverlay,
                    ["showNewPlayerOnboardingHints"] = GameplayAndHud.ShowNewPlayerOnboardingHints,
                    ["singleplayerEscPausesWorld"] = GameplayAndHud.SingleplayerEscPausesWorld,
                    ["colorblindMode"] = GameplayAndHud.ColorblindMode.ToString(),
                    ["cameraShakeScale"] = GameplayAndHud.CameraShakeScale,
                    ["enableAcousticSubtitles"] = GameplayAndHud.EnableAcousticSubtitles,
                    ["sqliteTelemetryLogLevel"] = GameplayAndHud.SqliteTelemetryLogLevel,
                    ["interactionPromptMode"] = GameplayAndHud.InteractionPromptMode.ToString(),
                    ["promptCatGroundItems"] = GameplayAndHud.PromptCatGroundItems,
                    ["promptCatStations"] = GameplayAndHud.PromptCatStations,
                    ["promptCatStructures"] = GameplayAndHud.PromptCatStructures,
                    ["promptCatTerrainAndNature"] = GameplayAndHud.PromptCatTerrainAndNature,
                    ["promptCatVehiclesAndMachines"] = GameplayAndHud.PromptCatVehiclesAndMachines,
                    ["promptCatBlockedReasons"] = GameplayAndHud.PromptCatBlockedReasons
                },
                ["network"] = new Dictionary<string, object?>
                {
                    ["preferredRegion"] = Network.PreferredRegion,
                    ["bandwidthProfileKbps"] = Network.BandwidthProfileKbps,
                    ["defaultNetcodePort"] = Network.DefaultNetcodePort,
                    ["defaultVoxelStreamPort"] = Network.DefaultVoxelStreamPort,
                    ["enableLanAutoDiscovery"] = Network.EnableLanAutoDiscovery,
                    ["enableAutoReconnect"] = Network.EnableAutoReconnect,
                    ["enableAutoRelayFallback"] = Network.EnableAutoRelayFallback,
                    ["netDiagnosticOverlayMode"] = Network.NetDiagnosticOverlayMode.ToString()
                }
            };

            return StratocraftMiniJson.Serialize(root, indented);
        }

        public static bool TryFromJson(string? json, out UserSettingsConfig settings)
        {
            settings = new UserSettingsConfig();
            if (!StratocraftMiniJson.TryParseObject(json, out Dictionary<string, object?> root))
            {
                settings.ClampAndValidate();
                return false;
            }

            if (!root.ContainsKey("schemaVersion") && !root.ContainsKey("graphicsAndPerformance") && !root.ContainsKey("audio"))
            {
                settings.ClampAndValidate();
                return false;
            }

            settings.SchemaVersion = StratocraftMiniJson.GetInt(root, "schemaVersion", CurrentSchemaVersion);
            settings.LegacyPrefsMigrated = StratocraftMiniJson.GetBool(root, "legacyPrefsMigrated", false);

            Dictionary<string, object?>? prof = StratocraftMiniJson.GetObject(root, "profile");
            if (prof != null)
            {
                settings.Profile.PlayerDisplayName = StratocraftMiniJson.GetString(prof, "playerDisplayName", settings.Profile.PlayerDisplayName);
                settings.Profile.PlayerDeterministicUuid = StratocraftMiniJson.GetString(prof, "playerDeterministicUuid", settings.Profile.PlayerDeterministicUuid);
                settings.Profile.ArmorPreviewPreset = StratocraftMiniJson.GetInt(prof, "armorPreviewPreset", settings.Profile.ArmorPreviewPreset);
                settings.Profile.TotalPlaySeconds = StratocraftMiniJson.GetLong(prof, "totalPlaySeconds", settings.Profile.TotalPlaySeconds);
                settings.Profile.LastPlayedWorldId = StratocraftMiniJson.GetString(prof, "lastPlayedWorldId", settings.Profile.LastPlayedWorldId);
                settings.Profile.LastConnectedServerAddress = StratocraftMiniJson.GetString(prof, "lastConnectedServerAddress", settings.Profile.LastConnectedServerAddress);
            }

            Dictionary<string, object?>? gfx = StratocraftMiniJson.GetObject(root, "graphicsAndPerformance");
            if (gfx != null)
            {
                GraphicsAndPerformanceSettings g = settings.GraphicsAndPerformance;
                g.WindowMode = StratocraftMiniJson.GetEnum(gfx, "windowMode", g.WindowMode);
                g.ResolutionWidth = StratocraftMiniJson.GetInt(gfx, "resolutionWidth", g.ResolutionWidth);
                g.ResolutionHeight = StratocraftMiniJson.GetInt(gfx, "resolutionHeight", g.ResolutionHeight);
                g.RefreshRateHz = StratocraftMiniJson.GetInt(gfx, "refreshRateHz", g.RefreshRateHz);
                g.VSyncEnabled = StratocraftMiniJson.GetBool(gfx, "vSyncEnabled", g.VSyncEnabled);
                g.InGameFpsCap = StratocraftMiniJson.GetInt(gfx, "inGameFpsCap", g.InGameFpsCap);
                g.MainMenuFpsCap = StratocraftMiniJson.GetInt(gfx, "mainMenuFpsCap", g.MainMenuFpsCap);
                g.StaticMainMenuBackdrop = StratocraftMiniJson.GetBool(gfx, "staticMainMenuBackdrop", g.StaticMainMenuBackdrop);
                g.RenderScalePercent = StratocraftMiniJson.GetInt(gfx, "renderScalePercent", g.RenderScalePercent);
                g.RenderDistanceChunks = StratocraftMiniJson.GetInt(gfx, "renderDistanceChunks", g.RenderDistanceChunks);
                g.ShadowQuality = StratocraftMiniJson.GetInt(gfx, "shadowQuality", g.ShadowQuality);
                g.SsaoQuality = StratocraftMiniJson.GetInt(gfx, "ssaoQuality", g.SsaoQuality);
                g.VolumetricCloudQuality = StratocraftMiniJson.GetInt(gfx, "volumetricCloudQuality", g.VolumetricCloudQuality);
                g.WaterReflectionQuality = StratocraftMiniJson.GetInt(gfx, "waterReflectionQuality", g.WaterReflectionQuality);
                g.VfxDensityBudget = StratocraftMiniJson.GetInt(gfx, "vfxDensityBudget", g.VfxDensityBudget);
                g.GammaBrightness = StratocraftMiniJson.GetFloat(gfx, "gammaBrightness", g.GammaBrightness);
                g.CameraFieldOfView = StratocraftMiniJson.GetFloat(gfx, "cameraFieldOfView", g.CameraFieldOfView);

                g.EnableSubChunkPartialMeshing = StratocraftMiniJson.GetBool(gfx, "enableSubChunkPartialMeshing", g.EnableSubChunkPartialMeshing);
                g.EnableUndergroundCaveCulling = StratocraftMiniJson.GetBool(gfx, "enableUndergroundCaveCulling", g.EnableUndergroundCaveCulling);
                g.EnableDistantHorizonLod = StratocraftMiniJson.GetBool(gfx, "enableDistantHorizonLod", g.EnableDistantHorizonLod);
                g.EnableBurstAndAsyncBakeMesh = StratocraftMiniJson.GetBool(gfx, "enableBurstAndAsyncBakeMesh", g.EnableBurstAndAsyncBakeMesh);
                g.EnableFlowFieldAndSpatialBoids = StratocraftMiniJson.GetBool(gfx, "enableFlowFieldAndSpatialBoids", g.EnableFlowFieldAndSpatialBoids);
                g.EnableViewConeChunkStreaming = StratocraftMiniJson.GetBool(gfx, "enableViewConeChunkStreaming", g.EnableViewConeChunkStreaming);
            }

            Dictionary<string, object?>? aud = StratocraftMiniJson.GetObject(root, "audio");
            if (aud != null)
            {
                AudioUserSettings a = settings.Audio;
                a.MasterVolume = StratocraftMiniJson.GetFloat(aud, "masterVolume", a.MasterVolume);
                a.CombatSfxVolume = StratocraftMiniJson.GetFloat(aud, "combatSfxVolume", a.CombatSfxVolume);
                a.InteractionSfxVolume = StratocraftMiniJson.GetFloat(aud, "interactionSfxVolume", a.InteractionSfxVolume);
                a.AmbientVolume = StratocraftMiniJson.GetFloat(aud, "ambientVolume", a.AmbientVolume);
                a.MusicVolume = StratocraftMiniJson.GetFloat(aud, "musicVolume", a.MusicVolume);
                a.UiVolume = StratocraftMiniJson.GetFloat(aud, "uiVolume", a.UiVolume);
                a.MicrophoneGainVolume = StratocraftMiniJson.GetFloat(aud, "microphoneGainVolume", a.MicrophoneGainVolume);
                a.VoiceReceiveVolume = StratocraftMiniJson.GetFloat(aud, "voiceReceiveVolume", a.VoiceReceiveVolume);
                a.PreferredOutputDevice = StratocraftMiniJson.GetString(aud, "preferredOutputDevice", a.PreferredOutputDevice);
                a.PreferredMicrophoneDevice = StratocraftMiniJson.GetString(aud, "preferredMicrophoneDevice", a.PreferredMicrophoneDevice);
                a.VoiceChatMode = StratocraftMiniJson.GetEnum(aud, "voiceChatMode", a.VoiceChatMode);
                a.VoiceNoiseGateDb = StratocraftMiniJson.GetFloat(aud, "voiceNoiseGateDb", a.VoiceNoiseGateDb);
                a.EnableProximity3dVoice = StratocraftMiniJson.GetBool(aud, "enableProximity3dVoice", a.EnableProximity3dVoice);
                a.MuteWhenUnfocused = StratocraftMiniJson.GetBool(aud, "muteWhenUnfocused", a.MuteWhenUnfocused);
            }

            Dictionary<string, object?>? ctrl = StratocraftMiniJson.GetObject(root, "controls");
            if (ctrl != null)
            {
                ControlsUserSettings c = settings.Controls;
                c.MouseSensitivity = StratocraftMiniJson.GetFloat(ctrl, "mouseSensitivity", c.MouseSensitivity);
                c.MeleeSwingSensitivityMultiplier = StratocraftMiniJson.GetFloat(ctrl, "meleeSwingSensitivityMultiplier", c.MeleeSwingSensitivityMultiplier);
                c.InvertMouseY = StratocraftMiniJson.GetBool(ctrl, "invertMouseY", c.InvertMouseY);
                c.CameraFieldOfView = StratocraftMiniJson.GetFloat(ctrl, "cameraFieldOfView", settings.GraphicsAndPerformance.CameraFieldOfView);
                settings.GraphicsAndPerformance.CameraFieldOfView = c.CameraFieldOfView;
                c.WeaponViewDistanceOffset = StratocraftMiniJson.GetFloat(ctrl, "weaponViewDistanceOffset", c.WeaponViewDistanceOffset);
                c.AllowDeveloperDebugHotkeys = StratocraftMiniJson.GetBool(ctrl, "allowDeveloperDebugHotkeys", c.AllowDeveloperDebugHotkeys);
                c.ToggleCrouch = StratocraftMiniJson.GetBool(ctrl, "toggleCrouch", c.ToggleCrouch);
                c.ToggleSprint = StratocraftMiniJson.GetBool(ctrl, "toggleSprint", c.ToggleSprint);
                c.CourseAssistKeyCode = StratocraftMiniJson.GetInt(ctrl, "courseAssistKeyCode", c.CourseAssistKeyCode);

                Dictionary<string, object?>? bindings = StratocraftMiniJson.GetObject(ctrl, "bindings");
                if (bindings != null)
                {
                    c.Bindings.Clear();
                    foreach (KeyValuePair<string, object?> kv in bindings)
                    {
                        if (kv.Value is Dictionary<string, object?> pairObj)
                        {
                            int primary = StratocraftMiniJson.GetInt(pairObj, "primary", 0);
                            int secondary = StratocraftMiniJson.GetInt(pairObj, "secondary", 0);
                            c.Bindings[kv.Key] = new KeyBindingPair(primary, secondary);
                        }
                    }
                }
            }

            Dictionary<string, object?>? hud = StratocraftMiniJson.GetObject(root, "gameplayAndHud");
            if (hud != null)
            {
                GameplayAndHudSettings h = settings.GameplayAndHud;
                h.LanguageCode = StratocraftMiniJson.GetString(hud, "languageCode", h.LanguageCode);
                h.DifficultyPreset = StratocraftMiniJson.GetInt(hud, "difficultyPreset", h.DifficultyPreset);
                h.HudScalePercent = StratocraftMiniJson.GetInt(hud, "hudScalePercent", h.HudScalePercent);
                h.SafeAreaPaddingPx = StratocraftMiniJson.GetInt(hud, "safeAreaPaddingPx", h.SafeAreaPaddingPx);
                h.CrosshairStyle = StratocraftMiniJson.GetInt(hud, "crosshairStyle", h.CrosshairStyle);
                h.CrosshairOpacity = StratocraftMiniJson.GetFloat(hud, "crosshairOpacity", h.CrosshairOpacity);
                h.EnableFeedbackToasts = StratocraftMiniJson.GetBool(hud, "enableFeedbackToasts", h.EnableFeedbackToasts);
                h.EnableEnvironmentalEffects = StratocraftMiniJson.GetBool(hud, "enableEnvironmentalEffects", h.EnableEnvironmentalEffects);
                h.TimeScaleMultiplier = StratocraftMiniJson.GetFloat(hud, "timeScaleMultiplier", h.TimeScaleMultiplier);
                h.CreatureAggressionMultiplier = StratocraftMiniJson.GetFloat(hud, "creatureAggressionMultiplier", h.CreatureAggressionMultiplier);
                h.CreatureHealthMultiplier = StratocraftMiniJson.GetFloat(hud, "creatureHealthMultiplier", h.CreatureHealthMultiplier);
                h.CreatureDamageMultiplier = StratocraftMiniJson.GetFloat(hud, "creatureDamageMultiplier", h.CreatureDamageMultiplier);
                h.PlayerCombatDamageMultiplier = StratocraftMiniJson.GetFloat(hud, "playerCombatDamageMultiplier", h.PlayerCombatDamageMultiplier);
                h.MiningSpeedMultiplier = StratocraftMiniJson.GetFloat(hud, "miningSpeedMultiplier", h.MiningSpeedMultiplier);
                h.PlayerMoveSpeedMultiplier = StratocraftMiniJson.GetFloat(hud, "playerMoveSpeedMultiplier", h.PlayerMoveSpeedMultiplier);
                h.PlayerJumpMultiplier = StratocraftMiniJson.GetFloat(hud, "playerJumpMultiplier", h.PlayerJumpMultiplier);
                h.StaminaDrainMultiplier = StratocraftMiniJson.GetFloat(hud, "staminaDrainMultiplier", h.StaminaDrainMultiplier);
                h.ToolDurabilityLossMultiplier = StratocraftMiniJson.GetFloat(hud, "toolDurabilityLossMultiplier", h.ToolDurabilityLossMultiplier);
                h.ShowDamageNumbers = StratocraftMiniJson.GetBool(hud, "showDamageNumbers", h.ShowDamageNumbers);
                h.ShowTelemetryFpsOverlay = StratocraftMiniJson.GetBool(hud, "showTelemetryFpsOverlay", h.ShowTelemetryFpsOverlay);
                h.ShowNewPlayerOnboardingHints = StratocraftMiniJson.GetBool(hud, "showNewPlayerOnboardingHints", h.ShowNewPlayerOnboardingHints);
                h.SingleplayerEscPausesWorld = StratocraftMiniJson.GetBool(hud, "singleplayerEscPausesWorld", h.SingleplayerEscPausesWorld);
                h.ColorblindMode = StratocraftMiniJson.GetEnum(hud, "colorblindMode", h.ColorblindMode);
                h.CameraShakeScale = StratocraftMiniJson.GetFloat(hud, "cameraShakeScale", h.CameraShakeScale);
                h.EnableAcousticSubtitles = StratocraftMiniJson.GetBool(hud, "enableAcousticSubtitles", h.EnableAcousticSubtitles);
                h.SqliteTelemetryLogLevel = StratocraftMiniJson.GetString(hud, "sqliteTelemetryLogLevel", h.SqliteTelemetryLogLevel);
                h.InteractionPromptMode = StratocraftMiniJson.GetEnum(hud, "interactionPromptMode", h.InteractionPromptMode);
                h.PromptCatGroundItems = StratocraftMiniJson.GetBool(hud, "promptCatGroundItems", h.PromptCatGroundItems);
                h.PromptCatStations = StratocraftMiniJson.GetBool(hud, "promptCatStations", h.PromptCatStations);
                h.PromptCatStructures = StratocraftMiniJson.GetBool(hud, "promptCatStructures", h.PromptCatStructures);
                h.PromptCatTerrainAndNature = StratocraftMiniJson.GetBool(hud, "promptCatTerrainAndNature", h.PromptCatTerrainAndNature);
                h.PromptCatVehiclesAndMachines = StratocraftMiniJson.GetBool(hud, "promptCatVehiclesAndMachines", h.PromptCatVehiclesAndMachines);
                h.PromptCatBlockedReasons = StratocraftMiniJson.GetBool(hud, "promptCatBlockedReasons", h.PromptCatBlockedReasons);
            }

            Dictionary<string, object?>? net = StratocraftMiniJson.GetObject(root, "network");
            if (net != null)
            {
                NetworkUserSettings n = settings.Network;
                n.PreferredRegion = StratocraftMiniJson.GetString(net, "preferredRegion", n.PreferredRegion);
                n.BandwidthProfileKbps = StratocraftMiniJson.GetInt(net, "bandwidthProfileKbps", n.BandwidthProfileKbps);
                n.DefaultNetcodePort = StratocraftMiniJson.GetInt(net, "defaultNetcodePort", n.DefaultNetcodePort);
                n.DefaultVoxelStreamPort = StratocraftMiniJson.GetInt(net, "defaultVoxelStreamPort", n.DefaultVoxelStreamPort);
                n.EnableLanAutoDiscovery = StratocraftMiniJson.GetBool(net, "enableLanAutoDiscovery", n.EnableLanAutoDiscovery);
                n.EnableAutoReconnect = StratocraftMiniJson.GetBool(net, "enableAutoReconnect", n.EnableAutoReconnect);
                n.EnableAutoRelayFallback = StratocraftMiniJson.GetBool(net, "enableAutoRelayFallback", n.EnableAutoRelayFallback);
                n.NetDiagnosticOverlayMode = StratocraftMiniJson.GetEnum(net, "netDiagnosticOverlayMode", n.NetDiagnosticOverlayMode);
            }

            settings.ClampAndValidate();
            return true;
        }

        public void SaveToFileAtomic(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath))
            {
                throw new ArgumentException("Ayar dosya yolu bos olamaz.", nameof(filePath));
            }

            string? dir = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            string json = ToJson(indented: true);
            string tmpPath = filePath + ".tmp";
            File.WriteAllText(tmpPath, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

            if (File.Exists(filePath))
            {
                File.Delete(filePath);
            }

            File.Move(tmpPath, filePath);
        }

        public static UserSettingsConfig LoadOrCreateDefault(string filePath, out bool wasCorruptedFallback)
        {
            wasCorruptedFallback = false;
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            {
                var fresh = new UserSettingsConfig();
                fresh.ClampAndValidate();
                return fresh;
            }

            try
            {
                string raw = File.ReadAllText(filePath, Encoding.UTF8);
                if (TryFromJson(raw, out UserSettingsConfig loaded))
                {
                    return loaded;
                }

                wasCorruptedFallback = true;
                var fallback = new UserSettingsConfig();
                fallback.ClampAndValidate();
                return fallback;
            }
            catch
            {
                wasCorruptedFallback = true;
                var fallback = new UserSettingsConfig();
                fallback.ClampAndValidate();
                return fallback;
            }
        }
    }
}
