#nullable enable
using System;
using Stratocraft.Core.Weather;
using Stratocraft.Networking;
using Stratocraft.Physics.Data;
using Stratocraft.UI.Config;
using Stratocraft.WorldGen;
#if UNITY_5_3_OR_NEWER
using UnityEngine;
#endif

namespace Stratocraft.Character
{
    /// <summary>
    /// Oyun içi canlı ayarlar, zorluk çarpanları, çevre etkileri anahtarı, zaman akış hızı (1x..600x) ve değiştirilebilir kontrol tuşları.
    /// ESC menüsü açıldığında dış dünya (Time.timeScale = 1.0f) ASLA durmaz; canlılar, sıvılar ve fizik akmaya devam eder.
    /// </summary>
    public static class Stage1GameSettings
    {
#if UNITY_5_3_OR_NEWER
        private static bool _loadedFromPrefs;
#endif

        // 1) Fare, Kamera ve Ses Ayarları
        public static float MouseSensitivity = 1.00f;
        public static bool InvertMouseY;
        public static float CameraFieldOfView = 75.0f;
        public static float WeaponViewDistanceOffset = 0.0f;
        public static int RenderDistanceChunks = 8;
        public static float MasterVolume = 0.85f;
        public static float CombatSfxVolume = 0.90f;
        public static float AmbientVolume = 0.75f;

        // 2) Çevre Etkileri (Üşüme / Sıcaklama / Boğulma / Lav-Asit Hasarı) ve Paket 4A Zaman Akış Hızı (1x - 600x)
        public static bool EnableEnvironmentalEffects = true;
        public static bool ShowHudFeedbackToasts = true;
        public static float TimeScaleMultiplier = 1.0f;
        public static NetworkTopologyMode ActiveNetworkTopology = NetworkTopologyMode.Singleplayer;
        public static bool IsLocalServerOrHostAuthority = true;
        public static readonly float[] QuickTimeScalePresets = { 1.0f, 10.0f, 60.0f, 300.0f, 600.0f };

        public static bool CanLocalPlayerModifyTimeScale()
        {
            return SpatialAoiAndSwarmNetSystem.CanModifyTimeScale(ActiveNetworkTopology, IsLocalServerOrHostAuthority);
        }

        public static float SetTimeScaleMultiplier(float requestedScale)
        {
            bool canModify = CanLocalPlayerModifyTimeScale();
            if (!canModify)
            {
                TimeScaleMultiplier = Math.Clamp(TimeScaleMultiplier, SolarCalendarAndTimeScaleSystem.MinTimeAccelerationMultiplier, SolarCalendarAndTimeScaleSystem.MaxTimeAccelerationMultiplier);
                return TimeScaleMultiplier;
            }

            TimeScaleMultiplier = SolarCalendarAndTimeScaleSystem.ClampTimeScale(requestedScale, isServerOrHostAuthority: true);
            return TimeScaleMultiplier;
        }

        // 3) Oyun Zorluk Seviyesi (0: Barışçıl, 1: Kolay, 2: Normal, 3: Zor, 4: Kabus, 5: Özel)
        public static int DifficultyPreset = 2;
        public static float CreatureAggressionMultiplier = 1.00f;
        public static float CreatureHealthMultiplier = 1.00f;
        public static float CreatureDamageMultiplier = 1.00f;

        // 4) Değiştirilebilir Oyun Mekanik & Fizik Çarpanları
        public static float PlayerCombatDamageMultiplier = 1.00f;
        public static float MiningSpeedMultiplier = 1.00f;
        public static float PlayerMoveSpeedMultiplier = 1.00f;
        public static float PlayerJumpMultiplier = 1.00f;
        public static float StaminaDrainMultiplier = 1.00f;
        public static float ToolDurabilityLossMultiplier = 1.00f;

        // 4A) ARK-Tarzi WorldRulesConfig & UI Toolkit Istemci Ayarlari Canli Kopru Alanlari
        public static float CalorieDrainMultiplier = 1.00f;
        public static float ThirstDrainMultiplier = 1.00f;
        public static float BodyTempSensitivityMultiplier = 1.00f;
        public static float CarryWeightCapacityMultiplier = 1.00f;
        public static bool EncumbranceEnabled = true;
        public static bool StructuralCollapseEnabled = true;
        public static float StructuralLoadStrengthMultiplier = 1.00f;
        public static float MortarAndConcreteCuringMultiplier = 1.00f;
        public static float GlobalDisasterFrequencyMultiplier = 1.00f;
        public static float GlobalDisasterDamageMultiplier = 1.00f;
        public static int BloodMoonIntervalDays = 3;
        public static float ExtremeWeatherFrequencyMultiplier = 1.00f;
        public static float BuildResourceMultiplier = 1.00f;
        public static int StartingHp = 100;
        public static bool AllowDeveloperDebugHotkeys = false;
        public static int HudScalePercent = 100;
        public static float CrosshairOpacity = 0.90f;
        public static bool ShowTelemetryFpsOverlay = false;
        public static byte InteractionPromptMode = 0;            // 0=AlwaysOn, 1=OnlyWhenF3Open, 2=Off
        public static byte InteractionPromptCategoryMask = 0x3F;   // bit0..5: Ground, Station, Structure, Terrain, Vehicle, Blocked
        public static byte ColorblindMode = 0;
        public static string ActiveWorldDisplayName = "Yeni Ada";
        public static uint ActiveWorldRulesHash32 = 0u;

        /// <summary>
        /// Tek Dogruluk Kaynagi (UserSettingsConfig -> Stage1GameSettings) senkronizasyonu.
        /// </summary>
        public static void SyncFromPromptConfig(byte mode, byte categoryMask, byte colorblindMode)
        {
            InteractionPromptMode = (byte)Math.Clamp((int)mode, 0, 2);
            InteractionPromptCategoryMask = (byte)(categoryMask & 0x3F);
            ColorblindMode = (byte)Math.Clamp((int)colorblindMode, 0, 3);
        }

        public static bool IsPromptCategoryEnabled(int bitIndex)
            => (InteractionPromptCategoryMask & (1 << bitIndex)) != 0;

        public static void SetPromptCategoryEnabled(int bitIndex, bool enabled)
        {
            if (enabled) InteractionPromptCategoryMask |= (byte)(1 << bitIndex);
            else InteractionPromptCategoryMask &= (byte)~(1 << bitIndex);
        }

        // 4B) Performans, Chunk LOD (Distant Horizons) & Sürü Optimizasyon Ayarları (Varsayılan: Tümü AÇIK)
        public static bool EnableSubChunkPartialMeshing = true;
        public static bool EnableUndergroundCaveCulling = true;
        public static bool EnableDistantHorizonLod = true;
        public static bool EnableBurstAndAsyncBakeMesh = true;
        public static bool EnableFlowFieldAndSpatialBoids = true;
        public static bool EnableViewConeChunkStreaming = false;

        /// <summary>
        /// Dalga Q2.1 (QA-AK-21): 6 performans bayragini bitmask olarak seri hale getirir (PlayerPrefs + .NET testleri).
        /// </summary>
        public static int PackPerformanceFlagsMask()
        {
            int mask = 0;
            if (EnableSubChunkPartialMeshing) mask |= 1 << 0;
            if (EnableUndergroundCaveCulling) mask |= 1 << 1;
            if (EnableDistantHorizonLod) mask |= 1 << 2;
            if (EnableBurstAndAsyncBakeMesh) mask |= 1 << 3;
            if (EnableFlowFieldAndSpatialBoids) mask |= 1 << 4;
            if (EnableViewConeChunkStreaming) mask |= 1 << 5;
            return mask;
        }

        public static void UnpackPerformanceFlagsMask(int mask)
        {
            EnableSubChunkPartialMeshing = (mask & (1 << 0)) != 0;
            EnableUndergroundCaveCulling = (mask & (1 << 1)) != 0;
            EnableDistantHorizonLod = (mask & (1 << 2)) != 0;
            EnableBurstAndAsyncBakeMesh = (mask & (1 << 3)) != 0;
            EnableFlowFieldAndSpatialBoids = (mask & (1 << 4)) != 0;
            EnableViewConeChunkStreaming = (mask & (1 << 5)) != 0;
        }

        /// <summary>
        /// Saf C# yeniden atanmis tus kontrolu (eski varsayilan tus asla || ile kabul edilmez — QA-AK-07).
        /// </summary>
        public static bool IsBoundKeyTriggered(int boundKeyCode, int pressedKeyCode)
            => boundKeyCode != 0 && boundKeyCode == pressedKeyCode;

#if UNITY_5_3_OR_NEWER
        // 5) Değiştirilebilir Kontrol Tuşları
        public static KeyCode KeyBackpack = KeyCode.I;
        public static KeyCode KeyMatterCrystal = KeyCode.C;
        public static KeyCode KeyInteract = KeyCode.E;
        public static KeyCode KeyMartialStance = KeyCode.G;
        public static KeyCode KeyKickOrBash = KeyCode.F;
        public static KeyCode KeyFeintOrSheathe = KeyCode.Q;
        public static KeyCode KeyQuickDrop = KeyCode.X;
        public static KeyCode KeyProne = KeyCode.Z;
        public static KeyCode KeyDodge = KeyCode.LeftAlt;
        public static KeyCode KeyCameraToggle = KeyCode.F5;
        public static KeyCode KeyCourseAssist = KeyCode.V;

        public static bool IsActionKeyDown(KeyCode boundKey)
#if UNITY_EDITOR
            => boundKey != KeyCode.None && (Input.GetKeyDown(boundKey) || QaInputVirtualizer.IsKeyDown(boundKey));
#else
            => boundKey != KeyCode.None && Input.GetKeyDown(boundKey);
#endif

        public static bool IsActionKey(KeyCode boundKey)
#if UNITY_EDITOR
            => boundKey != KeyCode.None && (Input.GetKey(boundKey) || QaInputVirtualizer.IsKeyHeld(boundKey));
#else
            => boundKey != KeyCode.None && Input.GetKey(boundKey);
#endif

        public static bool IsActionKeyUp(KeyCode boundKey)
#if UNITY_EDITOR
            => boundKey != KeyCode.None && (Input.GetKeyUp(boundKey) || QaInputVirtualizer.IsKeyUp(boundKey));
#else
            => boundKey != KeyCode.None && Input.GetKeyUp(boundKey);
#endif

        public static void EnsureLoaded()
        {
            if (_loadedFromPrefs) return;
            _loadedFromPrefs = true;
            GameplayAndHudSettings.OnPromptSettingsLiveChanged = SyncFromPromptConfig;

            UserSettingsConfig cfg = UnifiedSettingsStore.Shared.EnsureInitialized();
            LoadFromUserSettingsConfig(cfg);
            AudioListener.volume = MasterVolume;
        }

        public static void LoadFromUserSettingsConfig(UserSettingsConfig? cfg)
        {
            if (cfg == null) return;
            cfg.ClampAndValidate();

            ControlsUserSettings ctrl = cfg.Controls;
            GraphicsAndPerformanceSettings gfx = cfg.GraphicsAndPerformance;
            AudioUserSettings aud = cfg.Audio;
            GameplayAndHudSettings hud = cfg.GameplayAndHud;

            MouseSensitivity = Mathf.Clamp(ctrl.MouseSensitivity, 0.15f, 3.00f);
            InvertMouseY = ctrl.InvertMouseY;
            CameraFieldOfView = Mathf.Clamp(gfx.CameraFieldOfView, 60.0f, 105.0f);
            WeaponViewDistanceOffset = Mathf.Clamp(ctrl.WeaponViewDistanceOffset, -0.06f, 0.20f);
            RenderDistanceChunks = Mathf.Clamp(gfx.RenderDistanceChunks, 6, 14);
            MasterVolume = Mathf.Clamp01(aud.MasterVolume);
            CombatSfxVolume = Mathf.Clamp01(aud.CombatSfxVolume);
            AmbientVolume = Mathf.Clamp01(aud.AmbientVolume);

            EnableEnvironmentalEffects = hud.EnableEnvironmentalEffects;
            ShowHudFeedbackToasts = hud.EnableFeedbackToasts;
            InteractionPromptMode = (byte)Mathf.Clamp((int)hud.InteractionPromptMode, 0, 2);
            InteractionPromptCategoryMask = (byte)(hud.ComputePromptCategoryMask() & 0x3F);
            ColorblindMode = (byte)Mathf.Clamp((int)hud.ColorblindMode, 0, 3);
            TimeScaleMultiplier = SolarCalendarAndTimeScaleSystem.ClampTimeScale(
                hud.TimeScaleMultiplier,
                isServerOrHostAuthority: true);
            DifficultyPreset = Mathf.Clamp(hud.DifficultyPreset, 0, 5);
            CreatureAggressionMultiplier = Mathf.Clamp(hud.CreatureAggressionMultiplier, 0.00f, 3.00f);
            CreatureHealthMultiplier = Mathf.Clamp(hud.CreatureHealthMultiplier, 0.25f, 4.00f);
            CreatureDamageMultiplier = Mathf.Clamp(hud.CreatureDamageMultiplier, 0.00f, 4.00f);

            PlayerCombatDamageMultiplier = Mathf.Clamp(hud.PlayerCombatDamageMultiplier, 0.50f, 5.00f);
            MiningSpeedMultiplier = Mathf.Clamp(hud.MiningSpeedMultiplier, 0.50f, 5.00f);
            PlayerMoveSpeedMultiplier = Mathf.Clamp(hud.PlayerMoveSpeedMultiplier, 0.50f, 2.50f);
            PlayerJumpMultiplier = Mathf.Clamp(hud.PlayerJumpMultiplier, 0.50f, 2.50f);
            StaminaDrainMultiplier = Mathf.Clamp(hud.StaminaDrainMultiplier, 0.00f, 2.00f);
            ToolDurabilityLossMultiplier = Mathf.Clamp(hud.ToolDurabilityLossMultiplier, 0.00f, 2.00f);

            EnableSubChunkPartialMeshing = gfx.EnableSubChunkPartialMeshing;
            EnableUndergroundCaveCulling = gfx.EnableUndergroundCaveCulling;
            EnableDistantHorizonLod = gfx.EnableDistantHorizonLod;
            EnableBurstAndAsyncBakeMesh = gfx.EnableBurstAndAsyncBakeMesh;
            EnableFlowFieldAndSpatialBoids = gfx.EnableFlowFieldAndSpatialBoids;
            EnableViewConeChunkStreaming = gfx.EnableViewConeChunkStreaming;

            KeyBackpack = ResolveBoundKey(ctrl, "Backpack", KeyCode.I);
            KeyMatterCrystal = ResolveBoundKey(ctrl, "MatterCrystal", KeyCode.C);
            KeyInteract = ResolveBoundKey(ctrl, "Interact", KeyCode.E);
            KeyMartialStance = ResolveBoundKey(ctrl, "MartialStance", KeyCode.G);
            KeyKickOrBash = ResolveBoundKey(ctrl, "KickOrBash", KeyCode.F);
            KeyFeintOrSheathe = ResolveBoundKey(ctrl, "FeintOrSheathe", KeyCode.Q);
            KeyQuickDrop = ResolveBoundKey(ctrl, "QuickDrop", KeyCode.X);
            KeyProne = ResolveBoundKey(ctrl, "Prone", KeyCode.Z);
            KeyDodge = ResolveBoundKey(ctrl, "Dodge", KeyCode.LeftAlt);
            KeyCameraToggle = ResolveBoundKey(ctrl, "CameraToggle", KeyCode.F5);
            KeyCourseAssist = ResolveRawKey(ctrl.CourseAssistKeyCode, KeyCode.V);
        }

        private static KeyCode ResolveBoundKey(ControlsUserSettings ctrl, string actionName, KeyCode defaultKey)
        {
            if (ctrl.Bindings != null && ctrl.Bindings.TryGetValue(actionName, out KeyBindingPair pair) && pair.Primary > 0)
            {
                return ResolveRawKey(pair.Primary, defaultKey);
            }
            return defaultKey;
        }

        private static KeyCode ResolveRawKey(int raw, KeyCode defaultKey)
        {
            return raw > 0 && Enum.IsDefined(typeof(KeyCode), raw) ? (KeyCode)raw : defaultKey;
        }

        /// <summary>
        /// Tek Dogruluk Kaynagi: tum ayarlari UserSettingsConfig JSON (user_settings_v1.json) uzerine yazar.
        /// Eski PlayerPrefs cift yazimi kaldirilmistir.
        /// </summary>
        public static void SaveToPrefs()
        {
            UnifiedSettingsStore.Shared.MutateAndSave(WriteIntoUserSettingsConfig, persistToDisk: true);
        }

        public static void WriteIntoUserSettingsConfig(UserSettingsConfig cfg)
        {
            if (cfg == null) return;

            ControlsUserSettings ctrl = cfg.Controls;
            GraphicsAndPerformanceSettings gfx = cfg.GraphicsAndPerformance;
            AudioUserSettings aud = cfg.Audio;
            GameplayAndHudSettings hud = cfg.GameplayAndHud;

            ctrl.MouseSensitivity = MouseSensitivity;
            ctrl.InvertMouseY = InvertMouseY;
            ctrl.CameraFieldOfView = CameraFieldOfView;
            ctrl.WeaponViewDistanceOffset = WeaponViewDistanceOffset;
            gfx.CameraFieldOfView = CameraFieldOfView;
            gfx.RenderDistanceChunks = RenderDistanceChunks;
            aud.MasterVolume = MasterVolume;
            aud.CombatSfxVolume = CombatSfxVolume;
            aud.AmbientVolume = AmbientVolume;

            hud.EnableEnvironmentalEffects = EnableEnvironmentalEffects;
            hud.EnableFeedbackToasts = ShowHudFeedbackToasts;
            hud.InteractionPromptMode = (WorldInteractionPromptMode)Mathf.Clamp(InteractionPromptMode, 0, 2);
            hud.ApplyPromptCategoryMask(InteractionPromptCategoryMask);
            hud.ColorblindMode = (ColorblindPaletteMode)Mathf.Clamp(ColorblindMode, 0, 3);
            hud.TimeScaleMultiplier = TimeScaleMultiplier;
            hud.DifficultyPreset = Mathf.Clamp(DifficultyPreset, 0, 5);
            hud.CreatureAggressionMultiplier = CreatureAggressionMultiplier;
            hud.CreatureHealthMultiplier = CreatureHealthMultiplier;
            hud.CreatureDamageMultiplier = CreatureDamageMultiplier;

            hud.PlayerCombatDamageMultiplier = PlayerCombatDamageMultiplier;
            hud.MiningSpeedMultiplier = MiningSpeedMultiplier;
            hud.PlayerMoveSpeedMultiplier = PlayerMoveSpeedMultiplier;
            hud.PlayerJumpMultiplier = PlayerJumpMultiplier;
            hud.StaminaDrainMultiplier = StaminaDrainMultiplier;
            hud.ToolDurabilityLossMultiplier = ToolDurabilityLossMultiplier;

            gfx.EnableSubChunkPartialMeshing = EnableSubChunkPartialMeshing;
            gfx.EnableUndergroundCaveCulling = EnableUndergroundCaveCulling;
            gfx.EnableDistantHorizonLod = EnableDistantHorizonLod;
            gfx.EnableBurstAndAsyncBakeMesh = EnableBurstAndAsyncBakeMesh;
            gfx.EnableFlowFieldAndSpatialBoids = EnableFlowFieldAndSpatialBoids;
            gfx.EnableViewConeChunkStreaming = EnableViewConeChunkStreaming;

            ctrl.Bindings["Backpack"] = new KeyBindingPair((int)KeyBackpack, ctrl.Bindings.TryGetValue("Backpack", out var b0) ? b0.Secondary : 0);
            ctrl.Bindings["MatterCrystal"] = new KeyBindingPair((int)KeyMatterCrystal, 0);
            ctrl.Bindings["Interact"] = new KeyBindingPair((int)KeyInteract, 0);
            ctrl.Bindings["MartialStance"] = new KeyBindingPair((int)KeyMartialStance, 0);
            ctrl.Bindings["KickOrBash"] = new KeyBindingPair((int)KeyKickOrBash, 0);
            ctrl.Bindings["FeintOrSheathe"] = new KeyBindingPair((int)KeyFeintOrSheathe, 0);
            ctrl.Bindings["QuickDrop"] = new KeyBindingPair((int)KeyQuickDrop, 0);
            ctrl.Bindings["Prone"] = new KeyBindingPair((int)KeyProne, 0);
            ctrl.Bindings["Dodge"] = new KeyBindingPair((int)KeyDodge, 0);
            ctrl.Bindings["CameraToggle"] = new KeyBindingPair((int)KeyCameraToggle, 0);
            ctrl.CourseAssistKeyCode = (int)KeyCourseAssist;
        }
#else
        public static void SaveToPrefs()
        {
            UnifiedSettingsStore.Shared.MutateAndSave(cfg =>
            {
                GameplayAndHudSettings hud = cfg.GameplayAndHud;
                GraphicsAndPerformanceSettings gfx = cfg.GraphicsAndPerformance;
                AudioUserSettings aud = cfg.Audio;
                ControlsUserSettings ctrl = cfg.Controls;

                ctrl.MouseSensitivity = MouseSensitivity;
                ctrl.InvertMouseY = InvertMouseY;
                ctrl.CameraFieldOfView = CameraFieldOfView;
                ctrl.WeaponViewDistanceOffset = WeaponViewDistanceOffset;
                gfx.CameraFieldOfView = CameraFieldOfView;
                gfx.RenderDistanceChunks = RenderDistanceChunks;
                aud.MasterVolume = MasterVolume;
                aud.CombatSfxVolume = CombatSfxVolume;
                aud.AmbientVolume = AmbientVolume;

                hud.EnableEnvironmentalEffects = EnableEnvironmentalEffects;
                hud.EnableFeedbackToasts = ShowHudFeedbackToasts;
                hud.InteractionPromptMode = (WorldInteractionPromptMode)Math.Clamp((int)InteractionPromptMode, 0, 2);
                hud.ApplyPromptCategoryMask(InteractionPromptCategoryMask);
                hud.ColorblindMode = (ColorblindPaletteMode)Math.Clamp((int)ColorblindMode, 0, 3);
                hud.TimeScaleMultiplier = TimeScaleMultiplier;
                hud.DifficultyPreset = Math.Clamp(DifficultyPreset, 0, 5);
                hud.CreatureAggressionMultiplier = CreatureAggressionMultiplier;
                hud.CreatureHealthMultiplier = CreatureHealthMultiplier;
                hud.CreatureDamageMultiplier = CreatureDamageMultiplier;
                hud.PlayerCombatDamageMultiplier = PlayerCombatDamageMultiplier;
                hud.MiningSpeedMultiplier = MiningSpeedMultiplier;
                hud.PlayerMoveSpeedMultiplier = PlayerMoveSpeedMultiplier;
                hud.PlayerJumpMultiplier = PlayerJumpMultiplier;
                hud.StaminaDrainMultiplier = StaminaDrainMultiplier;
                hud.ToolDurabilityLossMultiplier = ToolDurabilityLossMultiplier;

                gfx.EnableSubChunkPartialMeshing = EnableSubChunkPartialMeshing;
                gfx.EnableUndergroundCaveCulling = EnableUndergroundCaveCulling;
                gfx.EnableDistantHorizonLod = EnableDistantHorizonLod;
                gfx.EnableBurstAndAsyncBakeMesh = EnableBurstAndAsyncBakeMesh;
                gfx.EnableFlowFieldAndSpatialBoids = EnableFlowFieldAndSpatialBoids;
                gfx.EnableViewConeChunkStreaming = EnableViewConeChunkStreaming;
            }, persistToDisk: true);
        }
#endif

        public static void ApplyDifficultyPresetValuesOnly(int preset)
        {
            DifficultyPreset = Math.Clamp(preset, 0, 5);
            switch (DifficultyPreset)
            {
                case 0: // Barışçıl (Peaceful)
                    CreatureAggressionMultiplier = 0.00f;
                    CreatureHealthMultiplier = 0.65f;
                    CreatureDamageMultiplier = 0.00f;
                    break;
                case 1: // Kolay (Easy)
                    CreatureAggressionMultiplier = 0.70f;
                    CreatureHealthMultiplier = 0.75f;
                    CreatureDamageMultiplier = 0.60f;
                    break;
                case 2: // Normal
                    CreatureAggressionMultiplier = 1.00f;
                    CreatureHealthMultiplier = 1.00f;
                    CreatureDamageMultiplier = 1.00f;
                    break;
                case 3: // Zor (Hard)
                    CreatureAggressionMultiplier = 1.45f;
                    CreatureHealthMultiplier = 1.50f;
                    CreatureDamageMultiplier = 1.50f;
                    break;
                case 4: // Kabus (Nightmare)
                    CreatureAggressionMultiplier = 2.00f;
                    CreatureHealthMultiplier = 2.25f;
                    CreatureDamageMultiplier = 2.20f;
                    break;
            }
        }

        public static void ApplyDifficultyPreset(int preset)
        {
            ApplyDifficultyPresetValuesOnly(Math.Clamp(preset, 0, 4));
            SaveToPrefs();
        }

        public static void ResetMultipliersToDefault()
        {
            ApplyDifficultyPreset(2);
            EnableEnvironmentalEffects = true;
            if (CanLocalPlayerModifyTimeScale())
            {
                TimeScaleMultiplier = 1.00f;
            }
            PlayerCombatDamageMultiplier = 1.00f;
            MiningSpeedMultiplier = 1.00f;
            PlayerMoveSpeedMultiplier = 1.00f;
            PlayerJumpMultiplier = 1.00f;
            StaminaDrainMultiplier = 1.00f;
            ToolDurabilityLossMultiplier = 1.00f;
            SaveToPrefs();
        }

#if UNITY_5_3_OR_NEWER
        public static void ResetKeybindsToDefault()
        {
            KeyBackpack = KeyCode.I;
            KeyMatterCrystal = KeyCode.C;
            KeyInteract = KeyCode.E;
            KeyMartialStance = KeyCode.G;
            KeyKickOrBash = KeyCode.F;
            KeyFeintOrSheathe = KeyCode.Q;
            KeyQuickDrop = KeyCode.X;
            KeyProne = KeyCode.Z;
            KeyDodge = KeyCode.LeftAlt;
            KeyCameraToggle = KeyCode.F5;
            SaveToPrefs();
        }
#endif

        public static string GetDifficultyDisplayName(int preset) => preset switch
        {
            0 => "BARIŞÇIL (Canlılar Saldırmaz)",
            1 => "KOLAY (0.7x Agresiflik & 0.6x Hasar)",
            2 => "NORMAL (Standart Denge 1.0x)",
            3 => "ZOR (1.45x Agresiflik & 1.5x Can/Hasar)",
            4 => "KABUS (2.0x Agresiflik & 2.25x Can/Hasar)",
            _ => "ÖZEL (Kullanıcı Çarpanları)"
        };
    }

#if UNITY_5_3_OR_NEWER

    /// <summary>
    /// [ESC] tuşu ile açılan, dış dünyayı DURDURMAYAN (Canlı Dünya) Sistem &amp; Ayarlar Menüsü.
    /// - Ana Menü: Oyuna Devam Et, Ayarlar, Dünyayı Kaydet (.sregion), Oyundan Çık.
    /// - Ayarlar Sekmeleri:
    ///   1) Fare Hassasiyeti, Kamera FOV &amp; Ses Seviyeleri
    ///   2) Zorluk Seviyesi (Canlı Agresifliği/Canı/Hasarı) &amp; Çevre Etkilerini (Üşüme/Sıcaklama) Kapatma
    ///   3) Değiştirilebilir Oyun &amp; Fizik Çarpanları (Kazı Hızı, Oyuncu Hasarı, Koşu/Zıplama, Stamina, Alet Ömrü)
    ///   4) Değiştirilebilir Kontrol Tuşları + Tüm Oyun Kontrolleri Tam Rehberi
    /// </summary>
    public sealed class Stage1EscapeMenuAndSettingsController
    {
        public bool IsMenuOpen { get; private set; }
        public bool IsInSettingsSubMenu { get; private set; }
        public int ActiveSettingsTab { get; private set; } // 0: Fare & Ses, 1: Zorluk & Çevre, 2: Çarpanlar, 3: Kontroller
        public bool IsWaitingForKeyRebind => IsMenuOpen && _waitingForRebindSlot >= 0;
        private int _waitingForRebindSlot = -1;
        private Vector2 _difficultyTabScroll;
        private Vector2 _controlsScrollPos;

        private GUIStyle? _windowBoxStyle;
        private GUIStyle? _titleStyle;
        private GUIStyle? _subHeaderStyle;
        private GUIStyle? _buttonStyle;
        private GUIStyle? _activeTabButtonStyle;
        private GUIStyle? _dangerButtonStyle;
        private GUIStyle? _labelStyle;
        private GUIStyle? _valueLabelStyle;
        private GUIStyle? _controlRowStyle;
        private Texture2D? _darkOverlayTex;
        private Texture2D? _panelBgTex;

        public void StepEscapeKeyAndRebind(
            ref bool isBackpackOpen,
            Action closeBackpackAction,
            Stage1CreatureSimulationBridge creatureBridge,
            UnityEngine.Camera? playerCamera)
        {
            Stage1GameSettings.EnsureLoaded();

            if (playerCamera != null && Mathf.Abs(playerCamera.fieldOfView - Stage1GameSettings.CameraFieldOfView) > 0.05f)
            {
                playerCamera.fieldOfView = Stage1GameSettings.CameraFieldOfView;
            }

            // Tuş atama (Rebind) bekleniyorsa basılan ilk geçerli tuşu yakala
            if (IsMenuOpen && _waitingForRebindSlot >= 0)
            {
                if (Input.GetKeyDown(KeyCode.Escape))
                {
                    _waitingForRebindSlot = -1;
                    return;
                }

                foreach (KeyCode kc in Enum.GetValues(typeof(KeyCode)))
                {
                    if (kc == KeyCode.None || kc == KeyCode.Escape ||
                        kc == KeyCode.Mouse0 || kc == KeyCode.Mouse1)
                    {
                        continue;
                    }
                    if (Input.GetKeyDown(kc))
                    {
                        AssignReboundKey(_waitingForRebindSlot, kc);
                        _waitingForRebindSlot = -1;
                        Stage1GameSettings.SaveToPrefs();
                        return;
                    }
                }
                return;
            }

            if (Input.GetKeyDown(KeyCode.Escape))
            {
                // Eğer [I] 3B Çanta açıksa önce çantayı kapat, tekrar ESC basıldığında menüyü aç/kapat
                if (isBackpackOpen && !IsMenuOpen)
                {
                    closeBackpackAction();
                    return;
                }

                ToggleMenu();
                if (!IsMenuOpen)
                {
                    creatureBridge.ApplyLiveDifficultyMultipliers();
                }
            }
        }

        public Func<bool>? ShouldKeepCursorUnlockedProvider { get; set; }

        public void ToggleMenu()
        {
            IsMenuOpen = !IsMenuOpen;
            _waitingForRebindSlot = -1;
            // Dış dünya ASLA durmaz: Time.timeScale daima 1.0f kalır!
            Time.timeScale = 1.0f;

            if (IsMenuOpen)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
            else
            {
                IsInSettingsSubMenu = false;
                Stage1GameSettings.SaveToPrefs();
                bool keepUnlocked = ShouldKeepCursorUnlockedProvider != null && ShouldKeepCursorUnlockedProvider();
                Cursor.lockState = keepUnlocked ? CursorLockMode.None : CursorLockMode.Locked;
                Cursor.visible = keepUnlocked;
            }
        }

        public void CloseMenuAndResume(Stage1CreatureSimulationBridge creatureBridge)
        {
            IsMenuOpen = false;
            IsInSettingsSubMenu = false;
            _waitingForRebindSlot = -1;
            Time.timeScale = 1.0f;
            Stage1GameSettings.SaveToPrefs();
            creatureBridge.ApplyLiveDifficultyMultipliers();
            bool keepUnlocked = ShouldKeepCursorUnlockedProvider != null && ShouldKeepCursorUnlockedProvider();
            Cursor.lockState = keepUnlocked ? CursorLockMode.None : CursorLockMode.Locked;
            Cursor.visible = keepUnlocked;
        }

        private static void AssignReboundKey(int slot, KeyCode newKey)
        {
            switch (slot)
            {
                case 0: Stage1GameSettings.KeyBackpack = newKey; break;
                case 1: Stage1GameSettings.KeyMatterCrystal = newKey; break;
                case 2: Stage1GameSettings.KeyInteract = newKey; break;
                case 3: Stage1GameSettings.KeyMartialStance = newKey; break;
                case 4: Stage1GameSettings.KeyKickOrBash = newKey; break;
                case 5: Stage1GameSettings.KeyFeintOrSheathe = newKey; break;
                case 6: Stage1GameSettings.KeyQuickDrop = newKey; break;
                case 7: Stage1GameSettings.KeyProne = newKey; break;
                case 8: Stage1GameSettings.KeyDodge = newKey; break;
                case 9: Stage1GameSettings.KeyCameraToggle = newKey; break;
            }
        }

        private void EnsureStyles()
        {
            if (_darkOverlayTex == null)
            {
                _darkOverlayTex = new Texture2D(1, 1);
                _darkOverlayTex.SetPixel(0, 0, new Color(0.03f, 0.05f, 0.08f, 0.62f));
                _darkOverlayTex.Apply();
            }
            if (_panelBgTex == null)
            {
                _panelBgTex = new Texture2D(1, 1);
                _panelBgTex.SetPixel(0, 0, new Color(0.08f, 0.11f, 0.16f, 0.94f));
                _panelBgTex.Apply();
            }

            _windowBoxStyle ??= new GUIStyle(GUI.skin.box)
            {
                normal = { background = _panelBgTex, textColor = Color.white },
                padding = new RectOffset(16, 16, 14, 14)
            };
            _titleStyle ??= new GUIStyle(GUI.skin.label)
            {
                fontSize = 20,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                normal = { textColor = new Color(0.95f, 0.88f, 0.55f, 1f) }
            };
            _subHeaderStyle ??= new GUIStyle(GUI.skin.label)
            {
                fontSize = 14,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft,
                normal = { textColor = new Color(0.55f, 0.92f, 1.0f, 1f) }
            };
            _buttonStyle ??= new GUIStyle(GUI.skin.button)
            {
                fontSize = 14,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                normal = { textColor = Color.white }
            };
            _activeTabButtonStyle ??= new GUIStyle(GUI.skin.button)
            {
                fontSize = 13,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                normal = { textColor = new Color(1.0f, 0.92f, 0.35f, 1f) }
            };
            _dangerButtonStyle ??= new GUIStyle(GUI.skin.button)
            {
                fontSize = 14,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                normal = { textColor = new Color(1.0f, 0.55f, 0.55f, 1f) }
            };
            _labelStyle ??= new GUIStyle(GUI.skin.label)
            {
                fontSize = 13,
                alignment = TextAnchor.MiddleLeft,
                normal = { textColor = new Color(0.90f, 0.94f, 0.98f, 1f) }
            };
            _valueLabelStyle ??= new GUIStyle(GUI.skin.label)
            {
                fontSize = 13,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleRight,
                normal = { textColor = new Color(1.0f, 0.90f, 0.48f, 1f) }
            };
            _controlRowStyle ??= new GUIStyle(GUI.skin.box)
            {
                fontSize = 12,
                alignment = TextAnchor.MiddleLeft,
                normal = { textColor = new Color(0.88f, 0.95f, 1.0f, 1f) }
            };
        }

        public void DrawEscapeMenuOnGui(
            Stage1CreatureSimulationBridge creatureBridge,
            Stage1MatterCrystalAndMiningController miningCtrl,
            Action saveWorldAction,
            Action loadWorldAction)
        {
            if (!IsMenuOpen) return;
            EnsureStyles();

            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), _darkOverlayTex);

            if (!IsInSettingsSubMenu)
            {
                DrawMainEscapeWindow(creatureBridge, miningCtrl, saveWorldAction, loadWorldAction);
            }
            else
            {
                DrawSettingsSubMenuWindow(creatureBridge, miningCtrl);
            }
        }

        private void DrawMainEscapeWindow(
            Stage1CreatureSimulationBridge creatureBridge,
            Stage1MatterCrystalAndMiningController miningCtrl,
            Action saveWorldAction,
            Action loadWorldAction)
        {
            float w = 480f, h = 430f;
            float x = (Screen.width - w) * 0.5f;
            float y = (Screen.height - h) * 0.5f;

            GUI.Box(new Rect(x, y, w, h), string.Empty, _windowBoxStyle!);
            GUI.Label(new Rect(x + 20f, y + 16f, w - 40f, 30f), "⚔️ STRATOCRAFT — CANLI SİSTEM MENÜSÜ", _titleStyle!);

            string liveNote = "● Dış Dünya Canlı Devam Ediyor (Simülasyon & AI Durmaz)";
            GUIStyle liveStyle = new GUIStyle(_labelStyle!) { alignment = TextAnchor.MiddleCenter, normal = { textColor = new Color(0.50f, 0.98f, 0.68f, 1f) } };
            GUI.Label(new Rect(x + 20f, y + 46f, w - 40f, 22f), liveNote, liveStyle);

            string diffSummary = $"Zorluk: {Stage1GameSettings.GetDifficultyDisplayName(Stage1GameSettings.DifficultyPreset)} | " +
                                 $"Çevre Etkileri: {(Stage1GameSettings.EnableEnvironmentalEffects ? "AÇIK" : "KAPALI")}";
            GUIStyle subInfoStyle = new GUIStyle(_labelStyle!) { alignment = TextAnchor.MiddleCenter, fontSize = 12, normal = { textColor = new Color(0.82f, 0.88f, 0.96f, 1f) } };
            GUI.Label(new Rect(x + 16f, y + 70f, w - 32f, 22f), diffSummary, subInfoStyle);

            float btnX = x + 45f, btnW = w - 90f, btnH = 44f;
            float curY = y + 104f;

            if (GUI.Button(new Rect(btnX, curY, btnW, btnH), "▶  OYUNA DEVAM ET  [ESC]", _buttonStyle!))
            {
                CloseMenuAndResume(creatureBridge);
                return;
            }
            curY += 56f;

            if (GUI.Button(new Rect(btnX, curY, btnW, btnH), "⚙️  AYARLAR  (Fare, Ses, Zorluk, Çevre, Çarpanlar & Kontroller)", _buttonStyle!))
            {
                IsInSettingsSubMenu = true;
                return;
            }
            curY += 56f;

            // Hızlı Çevre Etkisi & Zorluk Butonları (Ana menüden de tek tıkla erişilebilir)
            string envQuickLabel = Stage1GameSettings.EnableEnvironmentalEffects
                ? "🌡️ Çevre Etkileri (Üşüme/Sıcaklama): AÇIK  (Kapatmak İçin Tıkla)"
                : "🛡️ Çevre Etkileri (Üşüme/Sıcaklama): KAPALI  (Açmak İçin Tıkla)";
            if (GUI.Button(new Rect(btnX, curY, btnW, 38f), envQuickLabel, _buttonStyle!))
            {
                Stage1GameSettings.EnableEnvironmentalEffects = !Stage1GameSettings.EnableEnvironmentalEffects;
                Stage1GameSettings.SaveToPrefs();
                miningCtrl.LastFeedbackText = Stage1GameSettings.EnableEnvironmentalEffects
                    ? "Çevre Etkileri (Üşüme / Sıcaklama / Oksijen) AÇILDI."
                    : "Çevre Etkileri (Üşüme / Sıcaklama / Oksijen) KAPATILDI (Sabit 37.0°C & %100 Oksijen).";
            }
            curY += 44f;

            string toastQuickLabel = Stage1GameSettings.ShowHudFeedbackToasts
                ? "🔔 Ekran Bildirim Yazıları (Toast): AÇIK  (Kapatmak İçin Tıkla)"
                : "🔕 Ekran Bildirim Yazıları (Toast): KAPALI  (Açmak İçin Tıkla)";
            if (GUI.Button(new Rect(btnX, curY, btnW, 34f), toastQuickLabel, _buttonStyle!))
            {
                Stage1GameSettings.ShowHudFeedbackToasts = !Stage1GameSettings.ShowHudFeedbackToasts;
                Stage1GameSettings.SaveToPrefs();
            }
            curY += 42f;

            float halfW = (btnW - 12f) * 0.5f;
            if (GUI.Button(new Rect(btnX, curY, halfW, 38f), "💾 Dünyayı Kaydet [F6]", _buttonStyle!))
            {
                saveWorldAction();
            }
            if (GUI.Button(new Rect(btnX + halfW + 12f, curY, halfW, 38f), "📂 Kaydı Yükle [Shift+F9]", _buttonStyle!))
            {
                loadWorldAction();
            }
            curY += 52f;

            if (GUI.Button(new Rect(btnX, curY, btnW, btnH), "🚪  OYUNDAN ÇIK  (Quit Game)", _dangerButtonStyle!))
            {
                Stage1GameSettings.SaveToPrefs();
#if UNITY_EDITOR
                UnityEditor.EditorApplication.isPlaying = false;
#else
                Application.Quit();
#endif
            }
        }

        private void DrawSettingsSubMenuWindow(
            Stage1CreatureSimulationBridge creatureBridge,
            Stage1MatterCrystalAndMiningController miningCtrl)
        {
            float w = Mathf.Min(860f, Screen.width - 40f);
            float h = Mathf.Min(645f, Screen.height - 40f);
            float x = (Screen.width - w) * 0.5f;
            float y = (Screen.height - h) * 0.5f;

            GUI.Box(new Rect(x, y, w, h), string.Empty, _windowBoxStyle!);
            GUI.Label(new Rect(x + 20f, y + 12f, w - 40f, 28f), "⚙️ OYUN AYARLARI, ZORLUK, ÇARPANLAR VE KONTROLLER", _titleStyle!);

            // Üst Sekme (Tab) Çubuğu
            float tabY = y + 46f;
            float tabW = (w - 56f) * 0.25f;
            string[] tabNames =
            {
                "1. Fare, Kamera & Ses",
                "2. Zorluk & Çevre Etkileri",
                "3. Oyun Çarpanları",
                "4. Kontroller & Tuşlar"
            };

            for (int t = 0; t < tabNames.Length; t++)
            {
                GUIStyle st = ActiveSettingsTab == t ? _activeTabButtonStyle! : _buttonStyle!;
                if (GUI.Button(new Rect(x + 16f + t * (tabW + 8f), tabY, tabW, 34f), tabNames[t], st))
                {
                    ActiveSettingsTab = t;
                    _waitingForRebindSlot = -1;
                }
            }

            Rect contentRect = new Rect(x + 22f, y + 92f, w - 44f, h - 150f);
            switch (ActiveSettingsTab)
            {
                case 0:
                    DrawMouseAndAudioTab(contentRect);
                    break;
                case 1:
                    DrawDifficultyAndEnvironmentTab(contentRect, creatureBridge, miningCtrl);
                    break;
                case 2:
                    DrawGameplayMultipliersTab(contentRect, creatureBridge);
                    break;
                case 3:
                    DrawControlsAndKeybindsTab(contentRect);
                    break;
            }

            // Alt Geri & Oyuna Dön Çubuğu
            float bottomY = y + h - 50f;
            if (GUI.Button(new Rect(x + 22f, bottomY, 220f, 38f), "⬅  Ana ESC Menüsüne Dön", _buttonStyle!))
            {
                IsInSettingsSubMenu = false;
                _waitingForRebindSlot = -1;
                Stage1GameSettings.SaveToPrefs();
                creatureBridge.ApplyLiveDifficultyMultipliers();
            }

            if (GUI.Button(new Rect(x + w - 242f, bottomY, 220f, 38f), "▶  Kaydet ve Oyuna Dön [ESC]", _activeTabButtonStyle!))
            {
                CloseMenuAndResume(creatureBridge);
            }
        }

        private void DrawMouseAndAudioTab(Rect area)
        {
            float cy = area.y;
            GUI.Label(new Rect(area.x, cy, area.width, 24f), "🖱️ FARE VE KAMERA AYARLARI", _subHeaderStyle!);
            cy += 30f;

            Stage1GameSettings.MouseSensitivity = DrawSliderRow(
                area.x, ref cy, area.width,
                "Fare Hassasiyeti (Mouse Sensitivity):",
                Stage1GameSettings.MouseSensitivity, 0.15f, 3.00f,
                $"{Stage1GameSettings.MouseSensitivity:0.00}x");

            Stage1GameSettings.CameraFieldOfView = DrawSliderRow(
                area.x, ref cy, area.width,
                "Kamera Görüş Açısı (FOV):",
                Stage1GameSettings.CameraFieldOfView, 60.0f, 105.0f,
                $"{Stage1GameSettings.CameraFieldOfView:0}°");

            Stage1GameSettings.WeaponViewDistanceOffset = DrawSliderRow(
                area.x, ref cy, area.width,
                "Silah Kamera Mesafesi (Weapon Distance):",
                Stage1GameSettings.WeaponViewDistanceOffset, -0.06f, 0.20f,
                $"{Stage1GameSettings.WeaponViewDistanceOffset:+0.00;-0.00;0.00} m");

            Stage1GameSettings.RenderDistanceChunks = Mathf.RoundToInt(DrawSliderRow(
                area.x, ref cy, area.width,
                "3B Blok Görüş Mesafesi (LOD Ufuk 768m):",
                Stage1GameSettings.RenderDistanceChunks, 6f, 14f,
                $"{Stage1GameSettings.RenderDistanceChunks} Chunk ({Stage1GameSettings.RenderDistanceChunks * 16}m 3B + 768m Ufuk)"));

            bool nextInvert = GUI.Toggle(
                new Rect(area.x, cy, 380f, 26f),
                Stage1GameSettings.InvertMouseY,
                "  Dikey Fare Eksenini Ters Çevir (Invert Mouse Y)");
            if (nextInvert != Stage1GameSettings.InvertMouseY)
            {
                Stage1GameSettings.InvertMouseY = nextInvert;
            }
            cy += 38f;

            GUI.Label(new Rect(area.x, cy, area.width, 24f), "🔊 SES SEVİYELERİ (AUDIO MIXER)", _subHeaderStyle!);
            cy += 30f;

            float prevMaster = Stage1GameSettings.MasterVolume;
            Stage1GameSettings.MasterVolume = DrawSliderRow(
                area.x, ref cy, area.width,
                "Ana Ses Seviyesi (Master Volume):",
                Stage1GameSettings.MasterVolume, 0.0f, 1.0f,
                $"%{Mathf.RoundToInt(Stage1GameSettings.MasterVolume * 100f)}");
            if (Mathf.Abs(prevMaster - Stage1GameSettings.MasterVolume) > 0.001f)
            {
                AudioListener.volume = Stage1GameSettings.MasterVolume;
            }

            Stage1GameSettings.CombatSfxVolume = DrawSliderRow(
                area.x, ref cy, area.width,
                "Savaş, Kılıç & Alet Sesleri (SFX Volume):",
                Stage1GameSettings.CombatSfxVolume, 0.0f, 1.0f,
                $"%{Mathf.RoundToInt(Stage1GameSettings.CombatSfxVolume * 100f)}");

            Stage1GameSettings.AmbientVolume = DrawSliderRow(
                area.x, ref cy, area.width,
                "Ortam, Rüzgar & Doğa Sesleri (Ambient Volume):",
                Stage1GameSettings.AmbientVolume, 0.0f, 1.0f,
                $"%{Mathf.RoundToInt(Stage1GameSettings.AmbientVolume * 100f)}");

            cy += 8f;
            GUI.Label(new Rect(area.x, cy, area.width, 22f), "🚀 PERFORMANS, CHUNK LOD & SÜRÜ OPTİMİZASYON SİSTEMLERİ", _subHeaderStyle!);
            cy += 26f;

            Stage1GameSettings.EnableSubChunkPartialMeshing = GUI.Toggle(
                new Rect(area.x, cy, 400f, 22f),
                Stage1GameSettings.EnableSubChunkPartialMeshing,
                "  16x16x16 Kübik Alt-Chunk Kısmi Örme (10x Hızlı Kazı)");
            Stage1GameSettings.EnableUndergroundCaveCulling = GUI.Toggle(
                new Rect(area.x + 410f, cy, 400f, 22f),
                Stage1GameSettings.EnableUndergroundCaveCulling,
                "  Yeraltı Mağara Gizleme (Yüzeydeyken Uzak Mağaraları Gizle)");
            cy += 24f;

            Stage1GameSettings.EnableDistantHorizonLod = GUI.Toggle(
                new Rect(area.x, cy, 400f, 22f),
                Stage1GameSettings.EnableDistantHorizonLod,
                "  Uzak Kıta LOD Kabuğu (Distant Horizons 64-Bit Sütun Özeti)");
            Stage1GameSettings.EnableBurstAndAsyncBakeMesh = GUI.Toggle(
                new Rect(area.x + 410f, cy, 400f, 22f),
                Stage1GameSettings.EnableBurstAndAsyncBakeMesh,
                "  Burst SIMD + PhysX BakeMesh & İndeksli Köşe Paylaşımı");
            cy += 24f;

            Stage1GameSettings.EnableFlowFieldAndSpatialBoids = GUI.Toggle(
                new Rect(area.x, cy, 520f, 22f),
                Stage1GameSettings.EnableFlowFieldAndSpatialBoids,
                "  Paylaşımlı 3B Akış Alanı (Flow Field) & O(1) Spatial Hash Sürü AI");
            cy += 28f;

            if (GUI.Button(new Rect(area.x, cy, 280f, 32f), "↺ Fare, Ses & Performans Sıfırla", _buttonStyle!))
            {
                Stage1GameSettings.MouseSensitivity = 1.00f;
                Stage1GameSettings.InvertMouseY = false;
                Stage1GameSettings.CameraFieldOfView = 75.0f;
                Stage1GameSettings.WeaponViewDistanceOffset = 0.0f;
                Stage1GameSettings.MasterVolume = 0.85f;
                Stage1GameSettings.CombatSfxVolume = 0.90f;
                Stage1GameSettings.AmbientVolume = 0.75f;
                Stage1GameSettings.EnableSubChunkPartialMeshing = true;
                Stage1GameSettings.EnableUndergroundCaveCulling = true;
                Stage1GameSettings.EnableDistantHorizonLod = true;
                Stage1GameSettings.EnableBurstAndAsyncBakeMesh = true;
                Stage1GameSettings.EnableFlowFieldAndSpatialBoids = true;
                AudioListener.volume = Stage1GameSettings.MasterVolume;
                Stage1GameSettings.SaveToPrefs();
            }
        }

        private void DrawDifficultyAndEnvironmentTab(
            Rect area,
            Stage1CreatureSimulationBridge creatureBridge,
            Stage1MatterCrystalAndMiningController miningCtrl)
        {
            float contentW = area.width - 20f;
            _difficultyTabScroll = GUI.BeginScrollView(
                area,
                _difficultyTabScroll,
                new Rect(0f, 0f, contentW, 690f));
            Rect inner = new Rect(0f, 0f, contentW, 690f);
            float cy = inner.y;
            GUI.Label(new Rect(inner.x, cy, inner.width, 24f), "🌡️ ÇEVRE VE İKLİM ETKİLERİ (ÜŞÜME / SICAKLAMA / OKSİJEN)", _subHeaderStyle!);
            cy += 28f;

            string envStateText = Stage1GameSettings.EnableEnvironmentalEffects
                ? "ÇEVRE ETKİLERİ: AÇIK (Üşüme / Sıcaklama / Oksijen Aktif)"
                : "ÇEVRE ETKİLERİ: KAPALI (Sabit 37.0°C & %100 Oksijen)";
            if (GUI.Button(new Rect(inner.x, cy, inner.width, 40f), envStateText,
                    Stage1GameSettings.EnableEnvironmentalEffects ? _buttonStyle! : _activeTabButtonStyle!))
            {
                Stage1GameSettings.EnableEnvironmentalEffects = !Stage1GameSettings.EnableEnvironmentalEffects;
                Stage1GameSettings.SaveToPrefs();
                miningCtrl.LastFeedbackText = Stage1GameSettings.EnableEnvironmentalEffects
                    ? "Çevre Etkileri AÇILDI."
                    : "Çevre Etkileri KAPATILDI (Üşüme ve sıcaklama devre dışı).";
            }
            cy += 46f;

            string toastTabText = Stage1GameSettings.ShowHudFeedbackToasts
                ? "🔔 EKRAN BİLDİRİM YAZILARI (TOAST): AÇIK (Kapatmak için tıkla)"
                : "🔕 EKRAN BİLDİRİM YAZILARI (TOAST): KAPALI (Açmak için tıkla)";
            if (GUI.Button(new Rect(inner.x, cy, inner.width, 34f), toastTabText,
                    Stage1GameSettings.ShowHudFeedbackToasts ? _buttonStyle! : _activeTabButtonStyle!))
            {
                Stage1GameSettings.ShowHudFeedbackToasts = !Stage1GameSettings.ShowHudFeedbackToasts;
                Stage1GameSettings.SaveToPrefs();
            }
            cy += 40f;

            GUI.Label(new Rect(inner.x, cy, inner.width, 22f), "ETKİLEŞİM SEMBOLLERİ (NİŞANGÂH ROZETLERİ — 0-TOFU PİKSEL İKON)", _subHeaderStyle!);
            cy += 24f;
            string[] pModes = { "Her Zaman Açık", "Sadece [F3] Açıkken", "Kapalı" };
            float pModeW = (inner.width - 16f) / 3f;
            for (int pm = 0; pm < 3; pm++)
            {
                GUIStyle pmSt = Stage1GameSettings.InteractionPromptMode == pm ? _activeTabButtonStyle! : _buttonStyle!;
                if (GUI.Button(new Rect(inner.x + pm * (pModeW + 8f), cy, pModeW, 28f), pModes[pm], pmSt))
                {
                    Stage1GameSettings.InteractionPromptMode = (byte)pm;
                    Stage1GameSettings.SaveToPrefs();
                }
            }
            cy += 32f;
            string[] pCats =
            {
                "Yerdeki Eşyalar",
                "İstasyonlar (Fırın/Kalıp/Raf)",
                "Yapılar & Kapılar",
                "Arazi, Ağaç & Maden",
                "Araçlar & Makineler",
                "Kilit / Hata Nedenleri"
            };
            float colW = (inner.width - 16f) / 3f;
            for (int ci = 0; ci < 6; ci++)
            {
                int row = ci / 3;
                int col = ci % 3;
                bool cur = Stage1GameSettings.IsPromptCategoryEnabled(ci);
                bool nxt = GUI.Toggle(new Rect(inner.x + col * (colW + 8f), cy + row * 22f, colW, 20f), cur, "  " + pCats[ci]);
                if (nxt != cur)
                {
                    Stage1GameSettings.SetPromptCategoryEnabled(ci, nxt);
                    Stage1GameSettings.SaveToPrefs();
                }
            }
            cy += 50f;

            GUI.Label(new Rect(inner.x, cy, inner.width, 24f),
                "⚔️ OYUN ZORLUK SEVİYESİ (Zorluk Arttıkça Canlıların Agresifliği, Canları ve Hasarları Artar)", _subHeaderStyle!);
            cy += 28f;

            string[] diffLabels =
            {
                "0: BARIŞÇIL\n(Saldırmaz)",
                "1: KOLAY\n(0.7x Güç)",
                "2: NORMAL\n(1.0x Standart)",
                "3: ZOR\n(1.5x Güç)",
                "4: KABUS\n(2.2x Güç)"
            };
            float btnW = (inner.width - 32f) / 5f;
            for (int d = 0; d < 5; d++)
            {
                GUIStyle st = Stage1GameSettings.DifficultyPreset == d ? _activeTabButtonStyle! : _buttonStyle!;
                if (GUI.Button(new Rect(inner.x + d * (btnW + 8f), cy, btnW, 44f), diffLabels[d], st))
                {
                    Stage1GameSettings.ApplyDifficultyPreset(d);
                    creatureBridge.ApplyLiveDifficultyMultipliers();
                    miningCtrl.LastFeedbackText = $"Zorluk Seviyesi Değiştirildi: {Stage1GameSettings.GetDifficultyDisplayName(d)}";
                }
            }
            cy += 58f;

            GUI.Label(new Rect(inner.x, cy, inner.width, 22f), "🎚️ CANLI DAVRANIŞ VE ZORLUK DETAY ÇARPANLARI (Anında Sahnedeki Canlılara Uygulanır)", _subHeaderStyle!);
            cy += 28f;

            float prevAggro = Stage1GameSettings.CreatureAggressionMultiplier;
            float prevHp = Stage1GameSettings.CreatureHealthMultiplier;
            float prevDmg = Stage1GameSettings.CreatureDamageMultiplier;

            Stage1GameSettings.CreatureAggressionMultiplier = DrawSliderRow(
                inner.x, ref cy, inner.width,
                "Canlı Agresifliği (Algılama Menzili, Takip & Saldırı Hızı):",
                Stage1GameSettings.CreatureAggressionMultiplier, 0.00f, 3.00f,
                Stage1GameSettings.CreatureAggressionMultiplier <= 0.01f
                    ? "0.00x (BARIŞÇIL)"
                    : $"{Stage1GameSettings.CreatureAggressionMultiplier:0.00}x");

            Stage1GameSettings.CreatureHealthMultiplier = DrawSliderRow(
                inner.x, ref cy, inner.width,
                "Canlıların Can (Max HP) Çarpanı:",
                Stage1GameSettings.CreatureHealthMultiplier, 0.25f, 4.00f,
                $"{Stage1GameSettings.CreatureHealthMultiplier:0.00}x");

            Stage1GameSettings.CreatureDamageMultiplier = DrawSliderRow(
                inner.x, ref cy, inner.width,
                "Canlıların Saldırı Hasarı Çarpanı:",
                Stage1GameSettings.CreatureDamageMultiplier, 0.00f, 4.00f,
                $"{Stage1GameSettings.CreatureDamageMultiplier:0.00}x");

            if (Mathf.Abs(prevAggro - Stage1GameSettings.CreatureAggressionMultiplier) > 0.005f ||
                Mathf.Abs(prevHp - Stage1GameSettings.CreatureHealthMultiplier) > 0.005f ||
                Mathf.Abs(prevDmg - Stage1GameSettings.CreatureDamageMultiplier) > 0.005f)
            {
                Stage1GameSettings.DifficultyPreset = 5; // Özel
                creatureBridge.ApplyLiveDifficultyMultipliers();
            }

            cy += 8f;
            DrawTimeScaleControlSection(inner.x, ref cy, inner.width, miningCtrl);

            GUI.Box(new Rect(inner.x, cy, inner.width, 40f),
                "ℹ️ Not: Oyuncu açlık/susuzluk tüketimi bu aşamada pasif tutulmuştur. Üşüme veya sıcaklama oluştuğunda karakter asla yere düşüp kilitlenmez.",
                _controlRowStyle!);
            GUI.EndScrollView();
        }

        private void DrawTimeScaleControlSection(
            float x,
            ref float cy,
            float width,
            Stage1MatterCrystalAndMiningController? miningCtrl = null)
        {
            bool canModifyTimeScale = SpatialAoiAndSwarmNetSystem.CanModifyTimeScale(
                Stage1GameSettings.ActiveNetworkTopology,
                Stage1GameSettings.IsLocalServerOrHostAuthority);

            string authTag = canModifyTimeScale
                ? "([ / ] Kısayol | Backspace: 1x)"
                : "🔒 SALT-OKUNUR (İstemci Modu — Sunucu/Host Yetkisi Gerekir)";
            GUI.Label(new Rect(x, cy, width, 22f),
                $"⏱️ ZAMAN AKIŞ HIZI (1x - 600x) — {authTag}",
                _subHeaderStyle!);
            cy += 24f;

            bool prevEnabled = GUI.enabled;
            GUI.enabled = prevEnabled && canModifyTimeScale;

            float prevScale = Stage1GameSettings.TimeScaleMultiplier;
            float sliderVal = DrawSliderRow(
                x, ref cy, width,
                "Zaman Akış Hızı (1x - 600x):",
                Stage1GameSettings.TimeScaleMultiplier,
                SolarCalendarAndTimeScaleSystem.MinTimeAccelerationMultiplier,
                SolarCalendarAndTimeScaleSystem.MaxTimeAccelerationMultiplier,
                canModifyTimeScale
                    ? $"{Stage1GameSettings.TimeScaleMultiplier:0.#}x"
                    : $"{Stage1GameSettings.TimeScaleMultiplier:0.#}x (Salt-Okunur)");

            if (canModifyTimeScale && Mathf.Abs(sliderVal - prevScale) > 0.05f)
            {
                Stage1GameSettings.SetTimeScaleMultiplier(Mathf.Round(sliderVal));
                Stage1GameSettings.SaveToPrefs();
            }

            float[] presets = Stage1GameSettings.QuickTimeScalePresets;
            float presetBtnW = (width - (presets.Length - 1) * 8f) / presets.Length;
            for (int i = 0; i < presets.Length; i++)
            {
                float p = presets[i];
                bool isSelected = Mathf.Abs(Stage1GameSettings.TimeScaleMultiplier - p) < 0.45f;
                GUIStyle btnSt = isSelected ? _activeTabButtonStyle! : _buttonStyle!;
                if (GUI.Button(new Rect(x + i * (presetBtnW + 8f), cy, presetBtnW, 28f), $"{p:0}x", btnSt) && canModifyTimeScale)
                {
                    Stage1GameSettings.SetTimeScaleMultiplier(p);
                    Stage1GameSettings.SaveToPrefs();
                    if (miningCtrl != null)
                    {
                        miningCtrl.LastFeedbackText = $"⏩ Zaman Akış Hızı: {Stage1GameSettings.TimeScaleMultiplier:0}x olarak ayarlandı.";
                    }
                }
            }
            cy += 34f;
            GUI.enabled = prevEnabled;
        }

        private void DrawGameplayMultipliersTab(Rect area, Stage1CreatureSimulationBridge creatureBridge)
        {
            float cy = area.y;
            DrawTimeScaleControlSection(area.x, ref cy, area.width, null);
            cy += 4f;

            GUI.Label(new Rect(area.x, cy, area.width, 24f), "⚡ OYUN MEKANİK, SAVAŞ, KAZI VE FİZİK ÇARPANLARI", _subHeaderStyle!);
            cy += 28f;

            Stage1GameSettings.PlayerCombatDamageMultiplier = DrawSliderRow(
                area.x, ref cy, area.width,
                "Oyuncu Kılıç / Silah Hasar Çarpanı:",
                Stage1GameSettings.PlayerCombatDamageMultiplier, 0.50f, 5.00f,
                $"{Stage1GameSettings.PlayerCombatDamageMultiplier:0.00}x");

            Stage1GameSettings.MiningSpeedMultiplier = DrawSliderRow(
                area.x, ref cy, area.width,
                "Kazma / Balta / Kristal Kazı & Kırma Hızı Çarpanı:",
                Stage1GameSettings.MiningSpeedMultiplier, 0.50f, 5.00f,
                $"{Stage1GameSettings.MiningSpeedMultiplier:0.00}x");

            Stage1GameSettings.PlayerMoveSpeedMultiplier = DrawSliderRow(
                area.x, ref cy, area.width,
                "Oyuncu Yürüme & Koşu Hızı Çarpanı:",
                Stage1GameSettings.PlayerMoveSpeedMultiplier, 0.50f, 2.50f,
                $"{Stage1GameSettings.PlayerMoveSpeedMultiplier:0.00}x");

            Stage1GameSettings.PlayerJumpMultiplier = DrawSliderRow(
                area.x, ref cy, area.width,
                "Oyuncu Zıplama Yüksekliği Çarpanı:",
                Stage1GameSettings.PlayerJumpMultiplier, 0.50f, 2.50f,
                $"{Stage1GameSettings.PlayerJumpMultiplier:0.00}x");

            Stage1GameSettings.StaminaDrainMultiplier = DrawSliderRow(
                area.x, ref cy, area.width,
                "Dayanıklılık (Stamina) Tüketim Çarpanı (0 = Sınırsız):",
                Stage1GameSettings.StaminaDrainMultiplier, 0.00f, 2.00f,
                Stage1GameSettings.StaminaDrainMultiplier <= 0.01f
                    ? "0.00x (SINIRSIZ STAMINA)"
                    : $"{Stage1GameSettings.StaminaDrainMultiplier:0.00}x");

            Stage1GameSettings.ToolDurabilityLossMultiplier = DrawSliderRow(
                area.x, ref cy, area.width,
                "Kazma / Balta Aşınma Çarpanı (0 = Kırılmaz Alet):",
                Stage1GameSettings.ToolDurabilityLossMultiplier, 0.00f, 2.00f,
                Stage1GameSettings.ToolDurabilityLossMultiplier <= 0.01f
                    ? "0.00x (KIRILMAZ ALET)"
                    : $"{Stage1GameSettings.ToolDurabilityLossMultiplier:0.00}x");

            cy += 12f;
            if (GUI.Button(new Rect(area.x, cy, 320f, 36f), "↺ Tüm Çarpanları Varsayılana (1.00x) Sıfırla", _buttonStyle!))
            {
                Stage1GameSettings.ResetMultipliersToDefault();
                creatureBridge.ApplyLiveDifficultyMultipliers();
            }
        }

        private void DrawControlsAndKeybindsTab(Rect area)
        {
            float cy = area.y;
            GUI.Label(new Rect(area.x, cy, area.width - 240f, 24f),
                "⌨️ DEĞİŞTİRİLEBİLİR KONTROL TUŞLARI (Değiştirmek İçin Butona Tıklayıp Yeni Tuşa Basın)", _subHeaderStyle!);

            if (GUI.Button(new Rect(area.x + area.width - 230f, cy - 2f, 230f, 28f), "↺ Varsayılan Tuşlara Sıfırla", _buttonStyle!))
            {
                _waitingForRebindSlot = -1;
                Stage1GameSettings.ResetKeybindsToDefault();
            }
            cy += 30f;

            // 2 sütunlu değiştirilebilir tuş dizilimi (10 adet temel aksiyon tuşu)
            float colW = (area.width - 18f) * 0.5f;
            DrawKeybindButton(area.x, cy, colW, 0, "3B Kumaş Çanta / Envanter:", Stage1GameSettings.KeyBackpack);
            DrawKeybindButton(area.x + colW + 18f, cy, colW, 1, "Madde Kristali (Vakum Modu):", Stage1GameSettings.KeyMatterCrystal);
            cy += 32f;

            DrawKeybindButton(area.x, cy, colW, 2, "Etkileşim (Sandık/Örs/Evcilleştir):", Stage1GameSettings.KeyInteract);
            DrawKeybindButton(area.x + colW + 18f, cy, colW, 3, "Dövüş Sanatı / Dojo Stili Değiştir:", Stage1GameSettings.KeyMartialStance);
            cy += 32f;

            DrawKeybindButton(area.x, cy, colW, 4, "Fiziksel Tekme / Kabza Darbesi:", Stage1GameSettings.KeyKickOrBash);
            DrawKeybindButton(area.x + colW + 18f, cy, colW, 5, "Aldatma İptali (Feint) / Boş El:", Stage1GameSettings.KeyFeintOrSheathe);
            cy += 32f;

            DrawKeybindButton(area.x, cy, colW, 6, "Silahı Yere At (0.0s Quick-Drop):", Stage1GameSettings.KeyQuickDrop);
            DrawKeybindButton(area.x + colW + 18f, cy, colW, 7, "Yüzüstü Sürünme (Prone):", Stage1GameSettings.KeyProne);
            cy += 32f;

            DrawKeybindButton(area.x, cy, colW, 8, "Atik Yan-Adım / Kaçış (Dodge):", Stage1GameSettings.KeyDodge);
            DrawKeybindButton(area.x + colW + 18f, cy, colW, 9, "Kamera Açısı (FPS / Omuz TPS):", Stage1GameSettings.KeyCameraToggle);
            cy += 38f;

            GUI.Label(new Rect(area.x, cy, area.width, 22f), "📖 TÜM OYUN KONTROLLERİ TAM REHBERİ", _subHeaderStyle!);
            cy += 24f;

            Rect scrollViewOuter = new Rect(area.x, cy, area.width, area.yMax - cy);
            string[] allControlLines =
            {
                "• [W / A / S / D] : Fiziksel Karakter Yürüme (4.0 m/s)  |  [Left Shift + WASD] : Depar / Koşu (7.0 m/s)",
                "• [Left Ctrl] : Çömelme (Crouch 1.15m)  |  [Depar + Left Ctrl] : Eğim Duyarlı Kayma (Slide 3.58m)",
                $"• [{Stage1GameSettings.KeyProne}] : Yüzüstü Sürünme (Prone 0.45m — 1x1m tüneller)  |  [{Stage1GameSettings.KeyDodge}] / [Mouse3-4] : Yan-Adım Dodge (Savaşta)",
                "• [Space] : Zıplama & 2.2m Çıkıntıya Tutunup Tırmanma (0.55s Kübik Bezier Mantle) & Suda Yüzme",
                "• [Sol Tık (LMB) Basılı Tut + Fareyi Savur] : Kılıç [1] / Kazma [2] / Balta [3] Tam-Yay Balistik Savurma Vuruşu",
                "• [Sağ Tık (RMB) Basılı Tut + Fareyi Yönlendir] : Kılıç Yönlü Guard / Siper Blok & Son Anda Saptırma (Deflect)",
                "• [Fare Tekerleği İleri (ScrollUp)] : Savurma Başlangıcını Zırh Delici İleri Saplamaya (Thrust Morph) Dönüştür",
                $"• [{Stage1GameSettings.KeyFeintOrSheathe}] : Savurmayı İlk %35'te İptal Et (Feint)  |  [Q] (Savaş Dışı) : Seçili Eşyadan 1 Adet Yere Bırak ([Ctrl+Q] Yığın)",
                $"• [{Stage1GameSettings.KeyKickOrBash}] : Fiziksel Tekme (Düşman Bloğunu Yarar)  |  [Sağ Tık + {Stage1GameSettings.KeyKickOrBash}] : Kabza Darbesi (Pommel Bash)",
                $"• [X] (Elde Kılıç Varken) : Yarı-Kılıç (Halbschwert) Zırh Delici Yakın Tutuş  |  [{Stage1GameSettings.KeyMartialStance}] : 4 Dövüş Sanatı Stili Değiştir",
                "• [1..9] veya [Fare Tekerleği] : Kemer/Sırt Kılıfı Seçimi (Aynı tuşa tekrar basış veya [0]/[H]: Kılıfa Koy & Boş Ele Geç)",
                "• [B] : Hayatta Kalma Tarif, Yapı & Meteoroloji Kitabı Aç/Kapat  |  [U] : Canlı 3B Karakter & Zırh Katmanı İnceleme",
                $"• [{Stage1GameSettings.KeyBackpack}] veya [Tab] : 3B Kumaş Çanta Örtüsü Envanteri ([F4] Yaratıcı Modda [Tab]: Tam Eşya Kataloğu)",
                "• [T] : Zihin İnşası & SOTF Çok-Malzemeli Modüler Yapı Menüsü (6 Yapı Malzemesi: Kütük, Demir Ağacı, Taş, Bazalt, Mermer, Çelik + 3 Kesit Kalınlığı)",
                "• [İnşa Modunda] : [Sol Tık] Yarı-Şeffaf Hayaleti Katman Katman Diz | [V] Parça | [G] Malzeme | [R] 90° Döndür | [Shift+R] Kesit Kalınlığı | [Sağ Tık / ESC / Q / 0..9] İptal & Eli Boşalt",
                $"• [{Stage1GameSettings.KeyMatterCrystal}] : Sol Bilek Madde Kristali Vakum/İnşa Modu (Sol Tık: Vakum Kazı, Sağ Tık: Blok İnşa)",
                "• [Kristal Aktifken] : [Shift+B / Tekerlek] Malzeme  |  [Alt Basılı] 17'li Tıklanabilir Sağ Palet  |  [V / Shift+V / Alt+Tekerlek] Şekil  |  [R / Shift+R] Döndür  |  [Shift+T / Shift+Tekerlek] Vakum Çapı",
                $"• [{Stage1GameSettings.KeyInteract}] : Yerdeki Eşyayı/Kütüğü Al / Örs Onarımı / Sandık Aç / El Arabası Sür  |  [R] (Yerdeki Taşa Bakarken) : Çakmaktaşı Yontma",
                "• [N] : Parametrik Mimari Bina Planlayıcı (5 Ekol DAG)  |  [K] : Şantiye İskele / Kalıp / İstasyon / Branda Sökümü (%100 İade)",
                $"• [{Stage1GameSettings.KeyCourseAssist}] : Tuğla / Taş / Kalas / 4 Beton Kovası Sıra-Yardımı (Course-Assist) Hayalet Önizleme",
                "• [Shift + G] (veya Kılıç Dışı Eşyada [X]) : Eldeki Eşyayı Hızlıca Yere Bırak  |  [G] (Ağır Yük Varken) : Acil Yük Bırakma",
                $"• [{Stage1GameSettings.KeyCameraToggle}] : 1. Şahıs (FPS) <-> 3. Şahıs Omuz Üstü (TPS) Kamera Geçişi",
                "• [ [ / ] ] : Zaman Akış Hızını Azalt / Artır (1x..600x)  |  [Backspace] : Zaman Akış Hızını 1x'e Sıfırla",
                "• [F1] : Tüm Arayüzü Gizle (Sinematik Mod)  |  [F2] : 14m Şantiye Hazırlık Kiti  |  [F3] : Simülasyon Bilgi Yazıları  |  [F4] : Yaratıcı Mod",
                "• [F6] : Dünyayı Kaydet (.sregion)  |  [Shift + F9] : Dünyayı Yükle (.sregion)  |  [F8] : Mod Stüdyosu (veya Kılıç Arketipi)",
                "• [Yaratıcı Mod + Ctrl + Shift + F7/F9/F10/F11/F12] : Geliştirici Test Araçları (Seed / Uzuv / Düellocu / İklim / Biyom)"
            };

            float contentH = allControlLines.Length * 24f + 8f;
            _controlsScrollPos = GUI.BeginScrollView(scrollViewOuter, _controlsScrollPos, new Rect(0f, 0f, area.width - 24f, contentH));
            for (int i = 0; i < allControlLines.Length; i++)
            {
                GUI.Box(new Rect(0f, i * 24f, area.width - 24f, 22f), allControlLines[i], _controlRowStyle!);
            }
            GUI.EndScrollView();
        }

        private void DrawKeybindButton(float x, float y, float width, int slotIndex, string actionLabel, KeyCode currentKey)
        {
            float labelW = width * 0.64f;
            float btnW = width - labelW - 4f;
            GUI.Label(new Rect(x, y, labelW, 28f), actionLabel, _labelStyle!);

            bool waiting = _waitingForRebindSlot == slotIndex;
            string btnText = waiting ? ">> TUŞA BASIN... [ESC: İptal] <<" : $"[{currentKey}]";
            GUIStyle st = waiting ? _activeTabButtonStyle! : _buttonStyle!;
            if (GUI.Button(new Rect(x + labelW + 4f, y, btnW, 28f), btnText, st))
            {
                _waitingForRebindSlot = waiting ? -1 : slotIndex;
            }
        }

        private float DrawSliderRow(
            float x, ref float y, float totalWidth, string label, float value, float min, float max, string formattedValue)
        {
            float labelW = totalWidth * 0.48f;
            float valW = 135f;
            float sliderW = totalWidth - labelW - valW - 16f;

            GUI.Label(new Rect(x, y, labelW, 24f), label, _labelStyle!);
            float nextVal = GUI.HorizontalSlider(new Rect(x + labelW + 8f, y + 6f, sliderW, 18f), value, min, max);
            GUI.Label(new Rect(x + labelW + sliderW + 14f, y, valW, 24f), formattedValue, _valueLabelStyle!);
            y += 30f;
            return nextVal;
        }
    }
#endif
}
