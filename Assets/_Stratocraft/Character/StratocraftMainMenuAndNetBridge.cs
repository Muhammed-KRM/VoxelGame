#nullable enable
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Threading;
using Stratocraft.Core.Logging;
using Stratocraft.Core.Weather;
using Stratocraft.Networking;
using Stratocraft.Networking.Config;
using Stratocraft.Networking.Discovery;
using Stratocraft.Networking.Replication;
using Stratocraft.Networking.Session;
using Stratocraft.Networking.Sharding;
using Stratocraft.Networking.Transport;
using Stratocraft.Physics.Materials;
using Stratocraft.Physics.RigidTimber;
using Stratocraft.UI.Config;
using Stratocraft.UI.Input;
using Stratocraft.UI.Persistence;
using Stratocraft.UI.ViewModels;
using SysVec3 = System.Numerics.Vector3;
#if UNITY_5_3_OR_NEWER
using Stratocraft.UI.Toolkit;
using Stratocraft.WorldGen;
using Stratocraft.WorldGen.Generators;
using UnityEngine;
#endif

namespace Stratocraft.Character
{
    /// <summary>
    /// Pure-C# integration helpers bridging UI Toolkit configs (<see cref="WorldRulesConfig"/>,
    /// <see cref="UserSettingsConfig"/>, <see cref="HostSessionRequest"/>, <see cref="JoinServerRequest"/>,
    /// <see cref="DedicatedLauncherConfig"/>) to <see cref="Stage1GameSettings"/> and
    /// <see cref="Stratocraft.Networking"/> sessions. Compiled in both Unity 6 and StandaloneCoreTests.
    /// </summary>
    public static class StratocraftMainMenuWiringHelpers
    {
        public static void ApplyWorldRulesToGameSettings(WorldRulesConfig? rules)
        {
            if (rules == null)
            {
                return;
            }

            rules.ClampAndValidate();

            Stage1GameSettings.ActiveWorldDisplayName = rules.WorldDisplayName;
            Stage1GameSettings.ActiveWorldRulesHash32 = rules.ComputeDeterministicRulesHash32();
            Stage1GameSettings.EnableEnvironmentalEffects = rules.EnableEnvironmentalEffects;
            Stage1GameSettings.DifficultyPreset = Math.Clamp(rules.CombatDifficultySubPreset, 0, 5);
            Stage1GameSettings.CreatureAggressionMultiplier = Stage1ModalInputPolicy.ComputeEffectiveCreatureAggression(
                Stage1GameSettings.DifficultyPreset,
                rules.ResolveEffectiveCreatureAggression());
            Stage1GameSettings.CreatureHealthMultiplier = Math.Clamp(rules.CreatureHealthMultiplier, 0.25f, 4.00f);
            Stage1GameSettings.CreatureDamageMultiplier = Math.Clamp(rules.CreatureDamageMultiplier, 0.00f, 4.00f);
            Stage1GameSettings.PlayerCombatDamageMultiplier = Math.Clamp(rules.PlayerCombatDamageMultiplier, 0.50f, 5.00f);
            Stage1GameSettings.MiningSpeedMultiplier = Math.Clamp(rules.MiningAndBuildSpeedMultiplier, 0.50f, 5.00f);
            Stage1GameSettings.StaminaDrainMultiplier = Math.Clamp(rules.StaminaDrainMultiplier, 0.00f, 2.00f);
            Stage1GameSettings.ToolDurabilityLossMultiplier = Math.Clamp(rules.ToolDurabilityLossMultiplier, 0.00f, 2.00f);

            Stage1GameSettings.CalorieDrainMultiplier = Math.Clamp(rules.CalorieDrainMultiplier, 0.00f, 3.00f);
            Stage1GameSettings.ThirstDrainMultiplier = Math.Clamp(rules.ThirstDrainMultiplier, 0.00f, 3.00f);
            Stage1GameSettings.BodyTempSensitivityMultiplier = Math.Clamp(rules.BodyTempSensitivityMultiplier, 0.00f, 3.00f);
            Stage1GameSettings.CarryWeightCapacityMultiplier = Math.Clamp(rules.CarryWeightCapacityMultiplier, 0.50f, 5.00f);
            Stage1GameSettings.EncumbranceEnabled = rules.EncumbranceEnabled;
            Stage1GameSettings.StructuralCollapseEnabled = rules.CollapseEnabled;
            Stage1GameSettings.StructuralLoadStrengthMultiplier = Math.Clamp(rules.StructuralLoadStrengthMultiplier, 0.50f, 3.00f);
            Stage1GameSettings.MortarAndConcreteCuringMultiplier = Math.Clamp(rules.MortarAndConcreteCuringMultiplier, 0.05f, 3.00f);
            Stage1GameSettings.GlobalDisasterFrequencyMultiplier = Math.Clamp(rules.GlobalDisasterFrequencyMultiplier, 0.00f, 3.00f);
            Stage1GameSettings.GlobalDisasterDamageMultiplier = Math.Clamp(rules.GlobalDisasterDamageMultiplier, 0.25f, 3.00f);
            Stage1GameSettings.BloodMoonIntervalDays = Math.Clamp(rules.BloodMoonIntervalDays, 0, 14);
            Stage1GameSettings.ExtremeWeatherFrequencyMultiplier = Math.Clamp(rules.ExtremeWeatherFrequencyMultiplier, 0.00f, 3.00f);
            Stage1GameSettings.BuildResourceMultiplier = Math.Clamp(rules.BuildResourceMultiplier, 0.25f, 3.00f);
            Stage1GameSettings.StartingHp = Math.Clamp(rules.StartingHp, 50, 500);
        }

        public static void ApplyUserSettingsToGameSettings(UserSettingsConfig? settings, ActionKeybindRegistry? keybinds = null)
        {
            if (settings == null)
            {
                return;
            }

            settings.ClampAndValidate();

            GraphicsAndPerformanceSettings gfx = settings.GraphicsAndPerformance;
            Stage1GameSettings.RenderDistanceChunks = Math.Clamp(gfx.RenderDistanceChunks, 6, 14);
            Stage1GameSettings.CameraFieldOfView = Math.Clamp(gfx.CameraFieldOfView, 60.0f, 105.0f);
            Stage1GameSettings.EnableSubChunkPartialMeshing = gfx.EnableSubChunkPartialMeshing;
            Stage1GameSettings.EnableUndergroundCaveCulling = gfx.EnableUndergroundCaveCulling;
            Stage1GameSettings.EnableDistantHorizonLod = gfx.EnableDistantHorizonLod;
            Stage1GameSettings.EnableBurstAndAsyncBakeMesh = gfx.EnableBurstAndAsyncBakeMesh;
            Stage1GameSettings.EnableFlowFieldAndSpatialBoids = gfx.EnableFlowFieldAndSpatialBoids;
            Stage1GameSettings.EnableViewConeChunkStreaming = gfx.EnableViewConeChunkStreaming;

            AudioUserSettings aud = settings.Audio;
            Stage1GameSettings.MasterVolume = Math.Clamp(aud.MasterVolume, 0.0f, 1.0f);
            Stage1GameSettings.CombatSfxVolume = Math.Clamp(aud.CombatSfxVolume, 0.0f, 1.0f);
            Stage1GameSettings.AmbientVolume = Math.Clamp(aud.AmbientVolume, 0.0f, 1.0f);

            ControlsUserSettings ctrl = settings.Controls;
            Stage1GameSettings.MouseSensitivity = Math.Clamp(ctrl.MouseSensitivity, 0.15f, 3.00f);
            Stage1GameSettings.InvertMouseY = ctrl.InvertMouseY;
            Stage1GameSettings.WeaponViewDistanceOffset = Math.Clamp(ctrl.WeaponViewDistanceOffset, -0.06f, 0.20f);
            Stage1GameSettings.AllowDeveloperDebugHotkeys = ctrl.AllowDeveloperDebugHotkeys;

            GameplayAndHudSettings hud = settings.GameplayAndHud;
            Stage1GameSettings.ApplyDifficultyPresetValuesOnly(Math.Clamp(hud.DifficultyPreset, 0, 5));
            Stage1GameSettings.EnableEnvironmentalEffects = hud.EnableEnvironmentalEffects;
            Stage1GameSettings.TimeScaleMultiplier = Math.Clamp(hud.TimeScaleMultiplier, 1.00f, 600.0f);
            if (hud.DifficultyPreset == 5)
            {
                Stage1GameSettings.CreatureAggressionMultiplier = Math.Clamp(hud.CreatureAggressionMultiplier, 0.00f, 3.00f);
                Stage1GameSettings.CreatureHealthMultiplier = Math.Clamp(hud.CreatureHealthMultiplier, 0.25f, 4.00f);
                Stage1GameSettings.CreatureDamageMultiplier = Math.Clamp(hud.CreatureDamageMultiplier, 0.00f, 4.00f);
            }
            Stage1GameSettings.PlayerCombatDamageMultiplier = Math.Clamp(hud.PlayerCombatDamageMultiplier, 0.50f, 5.00f);
            Stage1GameSettings.MiningSpeedMultiplier = Math.Clamp(hud.MiningSpeedMultiplier, 0.50f, 5.00f);
            Stage1GameSettings.PlayerMoveSpeedMultiplier = Math.Clamp(hud.PlayerMoveSpeedMultiplier, 0.50f, 2.50f);
            Stage1GameSettings.PlayerJumpMultiplier = Math.Clamp(hud.PlayerJumpMultiplier, 0.50f, 2.50f);
            Stage1GameSettings.StaminaDrainMultiplier = Math.Clamp(hud.StaminaDrainMultiplier, 0.00f, 2.00f);
            Stage1GameSettings.ToolDurabilityLossMultiplier = Math.Clamp(hud.ToolDurabilityLossMultiplier, 0.00f, 2.00f);
            Stage1GameSettings.HudScalePercent = Math.Clamp(hud.HudScalePercent, 75, 150);
            Stage1GameSettings.CrosshairOpacity = Math.Clamp(hud.CrosshairOpacity, 0.0f, 1.0f);
            Stage1GameSettings.ShowTelemetryFpsOverlay = hud.ShowTelemetryFpsOverlay;
            Stage1GameSettings.ShowHudFeedbackToasts = hud.EnableFeedbackToasts;
            Stage1GameSettings.SyncFromPromptConfig(
                (byte)hud.InteractionPromptMode,
                hud.ComputePromptCategoryMask(),
                (byte)hud.ColorblindMode);

#if UNITY_5_3_OR_NEWER
            Stage1GameSettings.KeyCourseAssist = MapKeyOrFallback(ctrl.CourseAssistKeyCode, KeyCode.V);
            if (keybinds != null)
            {
                Stage1GameSettings.KeyBackpack = MapKeyOrFallback(keybinds.GetBoundKey(GameActionId.Backpack), KeyCode.I);
                Stage1GameSettings.KeyMatterCrystal = MapKeyOrFallback(keybinds.GetBoundKey(GameActionId.MatterCrystal), KeyCode.C);
                Stage1GameSettings.KeyInteract = MapKeyOrFallback(keybinds.GetBoundKey(GameActionId.Interact), KeyCode.E);
                Stage1GameSettings.KeyMartialStance = MapKeyOrFallback(keybinds.GetBoundKey(GameActionId.MartialStance), KeyCode.G);
                Stage1GameSettings.KeyKickOrBash = MapKeyOrFallback(keybinds.GetBoundKey(GameActionId.KickOrBash), KeyCode.F);
                Stage1GameSettings.KeyFeintOrSheathe = MapKeyOrFallback(keybinds.GetBoundKey(GameActionId.FeintOrSheathe), KeyCode.Q);
                Stage1GameSettings.KeyQuickDrop = MapKeyOrFallback(keybinds.GetBoundKey(GameActionId.QuickDrop), KeyCode.X);
                Stage1GameSettings.KeyProne = MapKeyOrFallback(keybinds.GetBoundKey(GameActionId.Prone), KeyCode.Z);
                Stage1GameSettings.KeyDodge = MapKeyOrFallback(keybinds.GetBoundKey(GameActionId.Dodge), KeyCode.LeftAlt);
                Stage1GameSettings.KeyCameraToggle = MapKeyOrFallback(keybinds.GetBoundKey(GameActionId.CameraToggle), KeyCode.F5);
            }
#else
            _ = keybinds;
#endif
        }

#if UNITY_5_3_OR_NEWER
        private static KeyCode MapKeyOrFallback(int keyCodeInt, KeyCode fallback)
        {
            if (keyCodeInt <= 0)
            {
                return fallback;
            }

            return Enum.IsDefined(typeof(KeyCode), keyCodeInt) ? (KeyCode)keyCodeInt : fallback;
        }
#endif

        public static WorldServerConfig BuildServerConfigFromWorldSlot(
            WorldSlotEntry? slot,
            string hostDisplayName,
            string regionCode = "TR-ME")
        {
            WorldRulesConfig rules = slot != null ? slot.Rules.Clone() : new WorldRulesConfig();
            rules.ClampAndValidate();

            var cfg = new WorldServerConfig
            {
                ServerName = slot != null && !string.IsNullOrWhiteSpace(slot.Metadata.DisplayName)
                    ? slot.Metadata.DisplayName
                    : rules.WorldDisplayName,
                HostDisplayName = string.IsNullOrWhiteSpace(hostDisplayName) ? "Gezgin" : hostDisplayName,
                RegionCode = string.IsNullOrWhiteSpace(regionCode) ? "TR-ME" : regionCode,
                WorldSeed = rules.WorldSeed,
                SaveDirectory = slot != null && !string.IsNullOrWhiteSpace(slot.WorldDirectoryPath)
                    ? slot.WorldDirectoryPath
                    : "./saves/singleplayer_world",
                NetcodePort = 0,
                VoxelStreamPort = 0,
                MaxPlayers = 2,
                Visibility = ServerVisibilityMode.InviteOnly,
                PvpEnabled = rules.PvpEnabled,
                IsDedicatedServer = false,
                AllowHostTimeScaleControl = rules.AllowHostTimeScaleControl,
                OfflineSleeperMode = MapSleeperPolicy(rules.OfflineSleeperMode),
                WorldRulesSummaryBitpack64 = PackRulesSummary64(rules),
                RuleTags = rules.BuildShortSummaryBadges(),
                GameModeTag = rules.ActivePreset.ToString()
            };
            cfg.ClampAndSanitize();
            return cfg;
        }

        public static WorldServerConfig BuildServerConfigFromHostRequest(
            HostSessionRequest request,
            string hostDisplayName,
            string regionCode = "TR-ME")
        {
            if (request == null)
            {
                throw new ArgumentNullException(nameof(request));
            }

            WorldRulesConfig rules = request.WorldRules != null ? request.WorldRules.Clone() : new WorldRulesConfig();
            rules.ClampAndValidate();

            var cfg = new WorldServerConfig
            {
                ServerName = string.IsNullOrWhiteSpace(request.RoomName) ? rules.WorldDisplayName : request.RoomName,
                HostDisplayName = string.IsNullOrWhiteSpace(hostDisplayName) ? "GezginHost" : hostDisplayName,
                RegionCode = string.IsNullOrWhiteSpace(regionCode) ? "TR-ME" : regionCode,
                WorldSeed = rules.WorldSeed,
                SaveDirectory = string.IsNullOrWhiteSpace(request.WorldDirectoryPath) ? "./saves/listen_world" : request.WorldDirectoryPath,
                NetcodePort = (ushort)Math.Clamp(request.NetcodePort, 0, ushort.MaxValue),
                VoxelStreamPort = (ushort)Math.Clamp(request.VoxelStreamPort, 0, ushort.MaxValue),
                MaxPlayers = Math.Clamp(request.MaxPlayers, 2, 32),
                RoomPassword = request.Password ?? string.Empty,
                Visibility = MapVisibility(request.Visibility),
                PvpEnabled = rules.PvpEnabled,
                IsDedicatedServer = false,
                AllowHostTimeScaleControl = rules.AllowHostTimeScaleControl,
                OfflineSleeperMode = MapSleeperPolicy(rules.OfflineSleeperMode),
                WorldRulesSummaryBitpack64 = PackRulesSummary64(rules),
                RuleTags = rules.BuildShortSummaryBadges(),
                GameModeTag = rules.ActivePreset.ToString()
            };

            if (request.AdminUuids != null)
            {
                for (int i = 0; i < request.AdminUuids.Count; i++)
                {
                    if (!string.IsNullOrWhiteSpace(request.AdminUuids[i]))
                    {
                        cfg.AdminPlayerUuids.Add(request.AdminUuids[i].Trim());
                    }
                }
            }

            cfg.ClampAndSanitize();
            return cfg;
        }

        public static WorldServerConfig BuildServerConfigFromDedicatedConfig(DedicatedLauncherConfig config)
        {
            if (config == null)
            {
                throw new ArgumentNullException(nameof(config));
            }

            config.ClampAndValidate();
            WorldRulesConfig rules = config.WorldRules;

            var cfg = new WorldServerConfig
            {
                ServerName = config.ServerName,
                HostDisplayName = "Dedicated",
                RegionCode = config.Region,
                WorldSeed = config.WorldSeed,
                SaveDirectory = config.SaveDirectoryRelative,
                NetcodePort = (ushort)Math.Clamp(config.NetcodePort, 0, ushort.MaxValue),
                VoxelStreamPort = (ushort)Math.Clamp(config.VoxelStreamPort, 0, ushort.MaxValue),
                MaxPlayers = Math.Clamp(config.MaxPlayers, 2, 1000),
                RoomPassword = config.ServerPassword ?? string.Empty,
                Visibility = config.EnablePublicListing ? ServerVisibilityMode.Public : ServerVisibilityMode.LanOnly,
                PvpEnabled = rules.PvpEnabled,
                IsDedicatedServer = true,
                AllowHostTimeScaleControl = rules.AllowHostTimeScaleControl,
                OfflineSleeperMode = MapSleeperPolicy(rules.OfflineSleeperMode),
                WorldRulesSummaryBitpack64 = PackRulesSummary64(rules),
                RuleTags = rules.BuildShortSummaryBadges(),
                GameModeTag = rules.ActivePreset.ToString()
            };
            cfg.ClampAndSanitize();
            return cfg;
        }

        public static StratocraftErrorCode MapNetErrorToUiError(NetErrorCode code)
        {
            return code switch
            {
                NetErrorCode.Timeout => StratocraftErrorCode.NetErr01Timeout,
                NetErrorCode.ServerFull => StratocraftErrorCode.NetErr02ServerFull,
                NetErrorCode.WrongPassword => StratocraftErrorCode.NetErr03InvalidPassword,
                NetErrorCode.VersionMismatch => StratocraftErrorCode.NetErr04VersionMismatch,
                NetErrorCode.ModHashMismatch => StratocraftErrorCode.NetErr05ModHashMismatch,
                NetErrorCode.KickedOrBanned => StratocraftErrorCode.NetErr06KickedOrBanned,
                NetErrorCode.ConnectionLost => StratocraftErrorCode.NetErr07ConnectionLost,
                _ => StratocraftErrorCode.None
            };
        }

        public static bool TryResolveJoinEndpoint(
            JoinServerRequest? request,
            ushort defaultPort,
            out NetworkEndpoint endpoint,
            out string error)
        {
            endpoint = default;
            error = string.Empty;

            if (request == null)
            {
                error = "Katılım isteği boş.";
                return false;
            }

            if (!string.IsNullOrWhiteSpace(request.InviteCode))
            {
                if (InviteCodeCodec.TryDecode(request.InviteCode, out endpoint, out _))
                {
                    return true;
                }

                if (HostSessionViewModel.TryDecodeInviteCode(request.InviteCode, out string decodedIp, out int decodedPort, out _) &&
                    NetworkEndpoint.TryParse(decodedIp, (ushort)Math.Clamp(decodedPort, 1, ushort.MaxValue), out endpoint))
                {
                    return true;
                }

                error = "Geçersiz STRT davet kodu.";
                return false;
            }

            ushort safePort = request.Port > 0 && request.Port <= ushort.MaxValue
                ? (ushort)request.Port
                : (defaultPort == 0 ? (ushort)7777 : defaultPort);

            string host = string.IsNullOrWhiteSpace(request.HostAddress) ? "127.0.0.1" : request.HostAddress.Trim();
            if (NetworkEndpoint.TryParse(host, safePort, out endpoint))
            {
                return true;
            }

            try
            {
                IPAddress[] resolved = Dns.GetHostAddresses(host);
                for (int i = 0; i < resolved.Length; i++)
                {
                    if (resolved[i].AddressFamily == AddressFamily.InterNetwork)
                    {
                        endpoint = NetworkEndpoint.FromIPEndPoint(new IPEndPoint(resolved[i], safePort));
                        return true;
                    }
                }
            }
            catch
            {
                // DNS resolution failed; return friendly error below.
            }

            error = "Sunucu adresi çözümlenemedi: " + host;
            return false;
        }

        private static ServerVisibilityMode MapVisibility(RoomVisibilityMode mode)
        {
            return mode switch
            {
                RoomVisibilityMode.LanOnly => ServerVisibilityMode.LanOnly,
                RoomVisibilityMode.FriendsOnly => ServerVisibilityMode.Friends,
                RoomVisibilityMode.PublicList => ServerVisibilityMode.Public,
                _ => ServerVisibilityMode.InviteOnly
            };
        }

        private static OfflineSleeperPolicy MapSleeperPolicy(OfflineSleeperRuleMode mode)
        {
            return mode switch
            {
                OfflineSleeperRuleMode.KaliciYagmalanabilir => OfflineSleeperPolicy.PersistentLootable,
                OfflineSleeperRuleMode.YokOlur => OfflineSleeperPolicy.DespawnOnLogout,
                _ => OfflineSleeperPolicy.PersistentProtected
            };
        }

        private static ulong PackRulesSummary64(WorldRulesConfig rules)
        {
            uint hash32 = rules.ComputeDeterministicRulesHash32();
            ulong flags = 0UL;
            flags |= ((ulong)(byte)rules.ActivePreset & 0xFFUL) << 32;
            flags |= ((ulong)(byte)rules.DeathLootMode & 0xFFUL) << 40;
            flags |= (rules.CollapseEnabled ? 1UL : 0UL) << 48;
            flags |= (rules.PvpEnabled ? 1UL : 0UL) << 49;
            flags |= (rules.HardcorePermadeath ? 1UL : 0UL) << 50;
            flags |= (rules.EnableEnvironmentalEffects ? 1UL : 0UL) << 51;
            return flags | hash32;
        }
    }

    /// <summary>
    /// Faz U7 (DOK4 §8.3): Cok oyunculu montaj tezgahi CAS baglanti noktasi paketi (sabit 16 B, 0-GC).
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public readonly struct BenchFastenerCasSyncPacket
    {
        public const int ByteSize = 16;

        public readonly uint BenchId;
        public readonly ushort SlotIndex;
        public readonly ushort FastenerPointIndex;
        public readonly int PlayerNetId;
        public readonly byte FastenerKind;
        public readonly byte Accepted;
        public readonly ushort Reserved;

        public BenchFastenerCasSyncPacket(
            uint benchId,
            ushort slotIndex,
            ushort fastenerPointIndex,
            int playerNetId,
            AssemblyFastenerKind fastenerKind,
            bool accepted)
        {
            BenchId = benchId;
            SlotIndex = slotIndex;
            FastenerPointIndex = fastenerPointIndex;
            PlayerNetId = playerNetId;
            FastenerKind = (byte)fastenerKind;
            Accepted = accepted ? (byte)1 : (byte)0;
            Reserved = 0;
        }

        public int Encode(Span<byte> dst)
        {
            if (dst.Length < ByteSize) return -1;
            BinaryPrimitives.WriteUInt32LittleEndian(dst.Slice(0, 4), BenchId);
            BinaryPrimitives.WriteUInt16LittleEndian(dst.Slice(4, 2), SlotIndex);
            BinaryPrimitives.WriteUInt16LittleEndian(dst.Slice(6, 2), FastenerPointIndex);
            BinaryPrimitives.WriteInt32LittleEndian(dst.Slice(8, 4), PlayerNetId);
            dst[12] = FastenerKind;
            dst[13] = Accepted;
            BinaryPrimitives.WriteUInt16LittleEndian(dst.Slice(14, 2), Reserved);
            return ByteSize;
        }

        public static bool TryDecode(ReadOnlySpan<byte> src, out BenchFastenerCasSyncPacket packet)
        {
            packet = default;
            if (src.Length < ByteSize) return false;
            packet = new BenchFastenerCasSyncPacket(
                BinaryPrimitives.ReadUInt32LittleEndian(src.Slice(0, 4)),
                BinaryPrimitives.ReadUInt16LittleEndian(src.Slice(4, 2)),
                BinaryPrimitives.ReadUInt16LittleEndian(src.Slice(6, 2)),
                BinaryPrimitives.ReadInt32LittleEndian(src.Slice(8, 4)),
                (AssemblyFastenerKind)src[12],
                src[13] != 0);
            return true;
        }
    }

    /// <summary>
    /// Faz U7 (DOK4 §8.3): Palet stok, kurutma rafi nem ve Clamp/MasonryKiln sicaklik deltasi (sabit 24 B, &lt;= 2 Hz, yalnizca degistiginde).
    /// </summary>
    public enum SiteCeramicDeltaKind : byte
    {
        PalletStock = 1,
        DryingRackSlot = 2,
        KilnState = 3
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public readonly struct SitePalletAndCeramicDeltaPacket
    {
        public const int ByteSize = 24;

        public readonly SiteCeramicDeltaKind DeltaKind;
        public readonly byte MaterialOrOutcome;
        public readonly ushort SubSlotIndex;
        public readonly uint EntityId;
        public readonly int PrimaryCount;
        public readonly int SecondaryCount;
        public readonly float PrimaryFloat;   // Moisture01 veya CurrentTempC
        public readonly float SecondaryFloat; // FiringProgress01 veya PeakTempC

        public SitePalletAndCeramicDeltaPacket(
            SiteCeramicDeltaKind deltaKind,
            byte materialOrOutcome,
            ushort subSlotIndex,
            uint entityId,
            int primaryCount,
            int secondaryCount,
            float primaryFloat,
            float secondaryFloat)
        {
            DeltaKind = deltaKind;
            MaterialOrOutcome = materialOrOutcome;
            SubSlotIndex = subSlotIndex;
            EntityId = entityId;
            PrimaryCount = primaryCount;
            SecondaryCount = secondaryCount;
            PrimaryFloat = primaryFloat;
            SecondaryFloat = secondaryFloat;
        }

        public int Encode(Span<byte> dst)
        {
            if (dst.Length < ByteSize) return -1;
            dst[0] = (byte)DeltaKind;
            dst[1] = MaterialOrOutcome;
            BinaryPrimitives.WriteUInt16LittleEndian(dst.Slice(2, 2), SubSlotIndex);
            BinaryPrimitives.WriteUInt32LittleEndian(dst.Slice(4, 4), EntityId);
            BinaryPrimitives.WriteInt32LittleEndian(dst.Slice(8, 4), PrimaryCount);
            BinaryPrimitives.WriteInt32LittleEndian(dst.Slice(12, 4), SecondaryCount);
            BinaryPrimitives.WriteInt32LittleEndian(dst.Slice(16, 4), BitConverter.SingleToInt32Bits(PrimaryFloat));
            BinaryPrimitives.WriteInt32LittleEndian(dst.Slice(20, 4), BitConverter.SingleToInt32Bits(SecondaryFloat));
            return ByteSize;
        }

        public static bool TryDecode(ReadOnlySpan<byte> src, out SitePalletAndCeramicDeltaPacket packet)
        {
            packet = default;
            if (src.Length < ByteSize) return false;
            packet = new SitePalletAndCeramicDeltaPacket(
                (SiteCeramicDeltaKind)src[0],
                src[1],
                BinaryPrimitives.ReadUInt16LittleEndian(src.Slice(2, 2)),
                BinaryPrimitives.ReadUInt32LittleEndian(src.Slice(4, 4)),
                BinaryPrimitives.ReadInt32LittleEndian(src.Slice(8, 4)),
                BinaryPrimitives.ReadInt32LittleEndian(src.Slice(12, 4)),
                BitConverter.Int32BitsToSingle(BinaryPrimitives.ReadInt32LittleEndian(src.Slice(16, 4))),
                BitConverter.Int32BitsToSingle(BinaryPrimitives.ReadInt32LittleEndian(src.Slice(20, 4))));
            return true;
        }
    }

    /// <summary>
    /// Faz U7 (DOK4 §8.3): Hareketli bilesik kapi aci/hiz paketi (sabit 20 B; hareketliyken 20 Hz, uyurken 0 B/s).
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public readonly struct MovingDoorAngleSyncPacket
    {
        public const int ByteSize = 20;

        public readonly uint DoorId;
        public readonly float AngleRad;
        public readonly float AngularVelRadSec;
        public readonly float SagAngleRad;
        public readonly byte Flags; // bit0=IsBolted, bit1=HasBrokenFree
        public readonly byte Pad0;
        public readonly ushort Pad1;

        public bool IsBolted => (Flags & 1) != 0;
        public bool HasBrokenFree => (Flags & 2) != 0;

        public MovingDoorAngleSyncPacket(
            uint doorId,
            float angleRad,
            float angularVelRadSec,
            float sagAngleRad,
            bool isBolted,
            bool hasBrokenFree)
        {
            DoorId = doorId;
            AngleRad = angleRad;
            AngularVelRadSec = angularVelRadSec;
            SagAngleRad = sagAngleRad;
            Flags = (byte)((isBolted ? 1 : 0) | (hasBrokenFree ? 2 : 0));
            Pad0 = 0;
            Pad1 = 0;
        }

        public int Encode(Span<byte> dst)
        {
            if (dst.Length < ByteSize) return -1;
            BinaryPrimitives.WriteUInt32LittleEndian(dst.Slice(0, 4), DoorId);
            BinaryPrimitives.WriteInt32LittleEndian(dst.Slice(4, 4), BitConverter.SingleToInt32Bits(AngleRad));
            BinaryPrimitives.WriteInt32LittleEndian(dst.Slice(8, 4), BitConverter.SingleToInt32Bits(AngularVelRadSec));
            BinaryPrimitives.WriteInt32LittleEndian(dst.Slice(12, 4), BitConverter.SingleToInt32Bits(SagAngleRad));
            dst[16] = Flags;
            dst[17] = 0;
            dst[18] = 0;
            dst[19] = 0;
            return ByteSize;
        }

        public static bool TryDecode(ReadOnlySpan<byte> src, out MovingDoorAngleSyncPacket packet)
        {
            packet = default;
            if (src.Length < ByteSize) return false;
            byte flags = src[16];
            packet = new MovingDoorAngleSyncPacket(
                BinaryPrimitives.ReadUInt32LittleEndian(src.Slice(0, 4)),
                BitConverter.Int32BitsToSingle(BinaryPrimitives.ReadInt32LittleEndian(src.Slice(4, 4))),
                BitConverter.Int32BitsToSingle(BinaryPrimitives.ReadInt32LittleEndian(src.Slice(8, 4))),
                BitConverter.Int32BitsToSingle(BinaryPrimitives.ReadInt32LittleEndian(src.Slice(12, 4))),
                (flags & 1) != 0,
                (flags & 2) != 0);
            return true;
        }
    }

    /// <summary>
    /// Faz U7 (DOK4 §8.3): Saf C# 0-GC RUDP replikasyon kancalari:
    /// - Tezgah CAS civi/percin atomik senkronizasyonu (<see cref="TryApplyAuthoritativeBenchFastenerCas"/>),
    /// - Palet stok &amp; kurutma/firin degisim-bazli &lt;= 2 Hz delta sinirlayicisi,
    /// - Hareket eden kapilar icin 20 Hz, uyuyan kapilar icin 0 B/s aci yayini,
    /// - Kapi mentese kirilma/devrilme olayi icin 64 B <see cref="StructureCollapseNetEvent"/> yayini.
    /// </summary>
    public sealed class RealismCraftRudpSyncBridge
    {
        public const float LowFreqDeltaMinIntervalSec = 0.50f; // <= 2 Hz
        public const float MovingDoorSyncIntervalSec = 0.05f;  // 20 Hz
        public const float SleepingDoorAngularVelThresholdRadSec = 0.005f;
        public const int MaxTrackedLowFreqKeys = 128;
        public const int MaxTrackedDoors = 64;

        private struct LowFreqHashSlot
        {
            public ulong Key;
            public int LastStateHash;
            public float LastSentTimeSec;
            public bool Occupied;
        }

        private struct DoorSyncSlot
        {
            public uint DoorId;
            public float LastAngleRad;
            public float LastSentTimeSec;
            public byte LastFlags;
            public bool Occupied;
        }

        private readonly LowFreqHashSlot[] _lowFreqSlots = new LowFreqHashSlot[MaxTrackedLowFreqKeys];
        private readonly DoorSyncSlot[] _doorSlots = new DoorSyncSlot[MaxTrackedDoors];
        private float _clockSec;

        public long TotalBenchCasPacketsEmitted { get; private set; }
        public long TotalLowFreqDeltaPacketsEmitted { get; private set; }
        public long TotalDoorAnglePacketsEmitted { get; private set; }
        public long TotalDoorBreakCollapseEventsEmitted { get; private set; }

        public void Reset()
        {
            Array.Clear(_lowFreqSlots, 0, _lowFreqSlots.Length);
            Array.Clear(_doorSlots, 0, _doorSlots.Length);
            _clockSec = 0f;
            TotalBenchCasPacketsEmitted = 0;
            TotalLowFreqDeltaPacketsEmitted = 0;
            TotalDoorAnglePacketsEmitted = 0;
            TotalDoorBreakCollapseEventsEmitted = 0;
        }

        public void AdvanceClock(float dtSeconds)
        {
            if (dtSeconds > 0f) _clockSec += dtSeconds;
        }

        /// <summary>
        /// Sunucu-otoriter montaj tezgahi CAS baglanti kilidi: ayni noktaya eszamanli 2 oyuncu vurursa
        /// yalnizca biri onaylanir, 16 B sonuc paketi <paramref name="outEncodedPacket"/> icine yazilir.
        /// </summary>
        public bool TryApplyAuthoritativeBenchFastenerCas(
            CompositeAssemblyBench bench,
            int slotIndex,
            int fastenerPointIndex,
            int playerNetId,
            AssemblyFastenerKind fastenerKind,
            Span<byte> outEncodedPacket,
            out int encodedBytes)
        {
            bool accepted = bench.TryCommitFastenerPointCAS(slotIndex, fastenerPointIndex, playerNetId, fastenerKind);
            var pkt = new BenchFastenerCasSyncPacket(
                bench.BenchId,
                (ushort)Math.Clamp(slotIndex, 0, ushort.MaxValue),
                (ushort)Math.Clamp(fastenerPointIndex, 0, ushort.MaxValue),
                playerNetId,
                fastenerKind,
                accepted);
            encodedBytes = pkt.Encode(outEncodedPacket);
            if (encodedBytes > 0)
            {
                TotalBenchCasPacketsEmitted++;
            }
            return accepted;
        }

        /// <summary>
        /// Palet stogu, kurutma yuvasi veya firin durumu icin &lt;= 2 Hz ve yalnizca degistiginde 24 B delta uretir (0 B GC).
        /// </summary>
        public bool TryEmitLowFreqSiteOrCeramicDelta(
            in SitePalletAndCeramicDeltaPacket packet,
            Span<byte> outEncodedPacket,
            out int encodedBytes)
        {
            encodedBytes = 0;
            ulong key = ((ulong)(byte)packet.DeltaKind << 48) | ((ulong)packet.SubSlotIndex << 32) | packet.EntityId;
            int quantizedFloatA = (int)MathF.Round(packet.PrimaryFloat * 100f);
            int quantizedFloatB = (int)MathF.Round(packet.SecondaryFloat * 100f);
            int stateHash = HashCode.Combine(packet.MaterialOrOutcome, packet.PrimaryCount, packet.SecondaryCount, quantizedFloatA, quantizedFloatB);

            int slotIdx = -1;
            int freeIdx = -1;
            for (int i = 0; i < _lowFreqSlots.Length; i++)
            {
                if (_lowFreqSlots[i].Occupied)
                {
                    if (_lowFreqSlots[i].Key == key)
                    {
                        slotIdx = i;
                        break;
                    }
                }
                else if (freeIdx < 0)
                {
                    freeIdx = i;
                }
            }

            if (slotIdx >= 0)
            {
                ref LowFreqHashSlot existing = ref _lowFreqSlots[slotIdx];
                if (existing.LastStateHash == stateHash)
                    return false; // Degisiklik yok -> 0 B/s!

                if (_clockSec - existing.LastSentTimeSec < LowFreqDeltaMinIntervalSec - 1e-5f)
                    return false; // <= 2 Hz siniri

                existing.LastStateHash = stateHash;
                existing.LastSentTimeSec = _clockSec;
            }
            else
            {
                int target = freeIdx >= 0 ? freeIdx : 0;
                _lowFreqSlots[target] = new LowFreqHashSlot
                {
                    Key = key,
                    LastStateHash = stateHash,
                    LastSentTimeSec = _clockSec,
                    Occupied = true
                };
            }

            encodedBytes = packet.Encode(outEncodedPacket);
            if (encodedBytes > 0)
            {
                TotalLowFreqDeltaPacketsEmitted++;
                return true;
            }
            return false;
        }

        /// <summary>
        /// Bilesik kapi hareketliyken 20 Hz aci paketi uretir; uyuyan kapilarda (|omega| &lt;= 0.005 rad/s ve degisim yok) 0 B/s!
        /// </summary>
        public bool TryEmitMovingDoorAngleDelta(
            uint doorId,
            float angleRad,
            float angularVelRadSec,
            float sagAngleRad,
            bool isBolted,
            bool hasBrokenFree,
            Span<byte> outEncodedPacket,
            out int encodedBytes)
        {
            encodedBytes = 0;
            byte flags = (byte)((isBolted ? 1 : 0) | (hasBrokenFree ? 2 : 0));
            bool isMoving = MathF.Abs(angularVelRadSec) > SleepingDoorAngularVelThresholdRadSec;

            int slotIdx = -1;
            int freeIdx = -1;
            for (int i = 0; i < _doorSlots.Length; i++)
            {
                if (_doorSlots[i].Occupied)
                {
                    if (_doorSlots[i].DoorId == doorId)
                    {
                        slotIdx = i;
                        break;
                    }
                }
                else if (freeIdx < 0)
                {
                    freeIdx = i;
                }
            }

            if (slotIdx >= 0)
            {
                ref DoorSyncSlot slot = ref _doorSlots[slotIdx];
                bool angleChanged = MathF.Abs(angleRad - slot.LastAngleRad) > 0.002f;
                bool flagsChanged = flags != slot.LastFlags;

                if (!isMoving && !angleChanged && !flagsChanged)
                    return false; // Uyuyan kapi -> 0 B/s!

                if (!flagsChanged && (_clockSec - slot.LastSentTimeSec < MovingDoorSyncIntervalSec - 1e-5f))
                    return false; // 20 Hz tavan

                slot.LastAngleRad = angleRad;
                slot.LastFlags = flags;
                slot.LastSentTimeSec = _clockSec;
            }
            else
            {
                if (!isMoving && !hasBrokenFree)
                {
                    // Ilk kayitta uyuyan kapiyi hafizaya al ama ag trafigi uretme (0 B/s)
                    int target = freeIdx >= 0 ? freeIdx : 0;
                    _doorSlots[target] = new DoorSyncSlot
                    {
                        DoorId = doorId,
                        LastAngleRad = angleRad,
                        LastFlags = flags,
                        LastSentTimeSec = -100f, // Henuz paket gonderilmedi; kapi uyandigi an ilk hareket paketi aninda gider!
                        Occupied = true
                    };
                    return false;
                }

                int insertIdx = freeIdx >= 0 ? freeIdx : 0;
                _doorSlots[insertIdx] = new DoorSyncSlot
                {
                    DoorId = doorId,
                    LastAngleRad = angleRad,
                    LastFlags = flags,
                    LastSentTimeSec = _clockSec,
                    Occupied = true
                };
            }

            var pkt = new MovingDoorAngleSyncPacket(doorId, angleRad, angularVelRadSec, sagAngleRad, isBolted, hasBrokenFree);
            encodedBytes = pkt.Encode(outEncodedPacket);
            if (encodedBytes > 0)
            {
                TotalDoorAnglePacketsEmitted++;
                return true;
            }
            return false;
        }

        /// <summary>
        /// Kapi mentese/cita kirilmasi veya direk kesilmesi sonucu devrilme olayini mevcut 64 B
        /// <see cref="StructureCollapseNetEvent"/> hattindan kodlar ve istege bagli sunucuya yayinlar.
        /// </summary>
        public int BroadcastOrEncodeDoorBreakFreeCollapseEvent(
            uint doorGroupId,
            uint serverTick,
            uint deterministicSeed,
            SysVec3 hingeEpicenterWorld,
            SysVec3 fallDirectionWorld,
            ushort supportPieceId,
            Span<byte> outCollapsePacket,
            AuthoritativeServerSession? optionalServerSession = null)
        {
            Span<ushort> severedIds = stackalloc ushort[1];
            severedIds[0] = supportPieceId;

            int len = StructureCollapseNetEvent.Encode(
                doorGroupId,
                serverTick,
                deterministicSeed,
                hingeEpicenterWorld,
                fallDirectionWorld,
                severedIds,
                outCollapsePacket);

            if (len > 0)
            {
                TotalDoorBreakCollapseEventsEmitted++;
                optionalServerSession?.BroadcastDeterministicStructureCollapse(
                    doorGroupId,
                    deterministicSeed,
                    hingeEpicenterWorld,
                    fallDirectionWorld,
                    severedIds);
            }
            return len;
        }
    }

#if UNITY_5_3_OR_NEWER
    /// <summary>
    /// Runtime integration bridge connecting <see cref="StratocraftMainMenuHost"/> (UI Toolkit Main Menu,
    /// ARK World Settings, 5-Tab Settings, ESC Pause, Loading, Reconnect) with
    /// <see cref="Stage1InteractivePlayController"/> and real pure-C# RUDP networking sessions
    /// (<see cref="ListenServerSession"/>, <see cref="NetworkClientSession"/>,
    /// <see cref="HeadlessDedicatedServerRunner"/>, <see cref="LanDiscoveryBeacon"/>,
    /// <see cref="ServerBrowserQueryProbe"/>).
    /// </summary>
    public sealed class StratocraftMainMenuAndNetBridge : MonoBehaviour
    {
        private const float FixedNetworkStepSeconds = AuthoritativeServerSession.DefaultTickDtSeconds;
        private const int MaxNetworkSubstepsPerFrame = 4;

        public static StratocraftMainMenuAndNetBridge? ActiveInstance { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticStateOnDomainReload()
        {
            ActiveInstance = null;
        }

        private Stage1InteractivePlayController? _playController;
        private StratocraftMainMenuHost? _menuHost;

        private ListenServerSession? _listenServerSession;
        private NetworkClientSession? _clientSession;
        private HeadlessDedicatedServerRunner? _dedicatedRunner;
        private LanDiscoveryBeacon? _dedicatedLanBroadcaster;
        private LanDiscoveryBeacon? _lanDiscoveryListener;
        private ServerBrowserQueryProbe? _browserQueryProbe;

        private JoinServerRequest? _lastJoinRequest;
        private WorldRulesConfig? _activeWorldRules;
        private readonly List<ServerBrowserEntry> _discoveredBrowserEntries = new List<ServerBrowserEntry>(64);
        private float _netTickAccumulator;
        private float _dedicatedLanBeaconTimer;
        private float _lanPollTimer;
        private bool _clientWasConnected;
        private bool _isInitialized;
        private bool _cliStartupHandled;
        private float _hostLogTimer;
        private int _lastLoggedOnlineCount = -1;
        private readonly Dictionary<ushort, GameObject> _remotePlayerAvatars = new Dictionary<ushort, GameObject>(16);
        private readonly List<NetEntityStateSnapshot> _replicatedEntityScratch = new List<NetEntityStateSnapshot>(32);
        private readonly HashSet<ushort> _activeRemoteIdsScratch = new HashSet<ushort>();
        private readonly List<ushort> _staleRemoteIdsScratch = new List<ushort>(16);
        private readonly RealismCraftRudpSyncBridge _realismRudpSync = new RealismCraftRudpSyncBridge();
        private readonly byte[] _realismSyncPacketScratch = new byte[64];

        public RealismCraftRudpSyncBridge RealismRudpSync => _realismRudpSync;

        public StratocraftMainMenuHost? MenuHost => _menuHost;
        public ListenServerSession? ActiveListenServer => _listenServerSession;
        public NetworkClientSession? ActiveClientSession => _clientSession;
        public HeadlessDedicatedServerRunner? ActiveDedicatedServer => _dedicatedRunner;

        public MenuScreenState ActiveMenuScreen =>
            _menuHost != null && _menuHost.Navigation != null
                ? _menuHost.Navigation.CurrentScreen
                : MenuScreenState.InGame;

        public bool IsMainMenuVisible =>
            _menuHost != null &&
            _menuHost.Navigation != null &&
            _menuHost.Navigation.CurrentScreen != MenuScreenState.InGame;

        public bool IsBlockingGameplay => IsMainMenuVisible;

        public bool IsInMainMenuBackdrop =>
            _menuHost != null &&
            _menuHost.Navigation != null &&
            !_menuHost.Navigation.IsInActiveGameplaySession &&
            _menuHost.Navigation.CurrentScreen != MenuScreenState.InGame;

        public static StratocraftMainMenuAndNetBridge EnsureAttached(Stage1InteractivePlayController controller)
        {
            if (ActiveInstance != null)
            {
                ActiveInstance.BindController(controller);
                return ActiveInstance;
            }

            StratocraftMainMenuAndNetBridge? existing = controller.GetComponent<StratocraftMainMenuAndNetBridge>();
            if (existing == null)
            {
                existing = controller.gameObject.AddComponent<StratocraftMainMenuAndNetBridge>();
            }

            existing.BindController(controller);
            return existing;
        }

        private void Awake()
        {
            if (ActiveInstance != null && ActiveInstance != this)
            {
                Destroy(this);
                return;
            }

            ActiveInstance = this;
        }

        public void BindController(Stage1InteractivePlayController controller)
        {
            _playController = controller;
            InitializeBridgeIfNeeded();
            SyncDioramaOrbitPivot();
        }

        private void InitializeBridgeIfNeeded()
        {
            if (_isInitialized)
            {
                return;
            }

            _isInitialized = true;

            _menuHost = FindAnyObjectByType<StratocraftMainMenuHost>();
            if (_menuHost == null)
            {
                var hostGo = new GameObject("StratocraftMainMenuHost");
                _menuHost = hostGo.AddComponent<StratocraftMainMenuHost>();
            }

            _menuHost.InitializeIfNeeded();
            _menuHost.ShouldSuppressInGameEscape = ShouldSuppressInGameEscape;

            // Wire all 9 StratocraftMainMenuHost integration events
            _menuHost.OnStartSingleplayerWorld += HandleStartSingleplayerWorld;
            _menuHost.OnHostListenServer += HandleHostListenServer;
            _menuHost.OnJoinServer += HandleJoinServer;
            _menuHost.OnLaunchDedicatedServer += HandleLaunchDedicatedServer;
            _menuHost.OnApplyUserSettings += HandleApplyUserSettings;
            _menuHost.OnResumeGame += HandleResumeGame;
            _menuHost.OnSaveGame += HandleSaveGame;
            _menuHost.OnReturnToMainMenu += HandleReturnToMainMenu;
            _menuHost.OnQuitGame += HandleQuitGame;

            _menuHost.Navigation.OnCancelLoadingRequested += HandleCancelLoadingRequested;
            _menuHost.Navigation.OnRetryReconnectRequested += HandleRetryReconnectRequested;
            _menuHost.Navigation.OnScreenChanged += HandleMenuScreenChanged;

            // Apply loaded user settings immediately on startup
            HandleApplyUserSettings(_menuHost.Navigation.UserSettings);
            EnsureSeededDefaultWorldSlotIfEmpty();
            SyncDioramaOrbitPivot();
            ApplyCliNetworkOverridesAndAutoConnect();
        }

        private void ApplyCliNetworkOverridesAndAutoConnect()
        {
            if (_cliStartupHandled || _menuHost == null)
            {
                return;
            }

            _cliStartupHandled = true;
            string[] args = Environment.GetCommandLineArgs();
            if (args == null || args.Length == 0)
            {
                return;
            }

            string? cliPlayerName = null;
            string? cliPlayerUuid = null;
            string? cliAutoHostPort = null;
            string? cliAutoJoinAddr = null;

            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];
                if (string.Equals(a, "-playerName", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    cliPlayerName = args[++i];
                }
                else if (string.Equals(a, "-playerUuid", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    cliPlayerUuid = args[++i];
                }
                else if (string.Equals(a, "-autoHost", StringComparison.OrdinalIgnoreCase))
                {
                    if (i + 1 < args.Length && int.TryParse(args[i + 1], NumberStyles.Integer, CultureInfo.InvariantCulture, out _))
                    {
                        cliAutoHostPort = args[++i];
                    }
                    else
                    {
                        cliAutoHostPort = "7777";
                    }
                }
                else if (string.Equals(a, "-autoJoin", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    cliAutoJoinAddr = args[++i];
                }
            }

            if (!string.IsNullOrWhiteSpace(cliPlayerName) || !string.IsNullOrWhiteSpace(cliPlayerUuid))
            {
                // Override in-memory only so shared user_settings_v1.json is never overwritten by multi-instance tests
                UserSettingsConfig userCfg = _menuHost.Navigation.UserSettings;
                if (!string.IsNullOrWhiteSpace(cliPlayerName))
                {
                    userCfg.Profile.PlayerDisplayName = cliPlayerName!.Trim();
                    userCfg.Profile.PlayerDeterministicUuid = PlayerProfileSettings.GenerateDeterministicUuid(userCfg.Profile.PlayerDisplayName);
                }
                if (!string.IsNullOrWhiteSpace(cliPlayerUuid))
                {
                    userCfg.Profile.PlayerDeterministicUuid = cliPlayerUuid!.Trim();
                }
                Debug.Log(string.Format(
                    CultureInfo.InvariantCulture,
                    "[NET-CLI] Session identity overridden: name='{0}' uuid='{1}'",
                    userCfg.Profile.PlayerDisplayName,
                    userCfg.Profile.PlayerDeterministicUuid));
            }

            if (!string.IsNullOrWhiteSpace(cliAutoHostPort))
            {
                int port = 7777;
                if (int.TryParse(cliAutoHostPort, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed))
                {
                    port = Math.Clamp(parsed, 1, 65535);
                }

                var req = new HostSessionRequest
                {
                    RoomName = "AutoHost_" + _menuHost.Navigation.UserSettings.Profile.PlayerDisplayName,
                    MaxPlayers = 16,
                    NetcodePort = port,
                    Visibility = RoomVisibilityMode.LanOnly,
                    WorldRules = new WorldRulesConfig()
                };
                Debug.Log("[NET-CLI] Auto-hosting Listen-Server on UDP port " + port);
                HandleHostListenServer(req);
            }
            else if (!string.IsNullOrWhiteSpace(cliAutoJoinAddr))
            {
                string addr = cliAutoJoinAddr!.Trim();
                string hostIp = addr;
                int joinPort = 7777;
                int colon = addr.LastIndexOf(':');
                if (colon > 0 && colon < addr.Length - 1 &&
                    int.TryParse(addr.Substring(colon + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsedJoinPort))
                {
                    hostIp = addr.Substring(0, colon);
                    joinPort = Math.Clamp(parsedJoinPort, 1, 65535);
                }

                var req = new JoinServerRequest
                {
                    HostAddress = hostIp,
                    Port = joinPort,
                    InviteCode = string.Empty,
                    Password = string.Empty
                };
                Debug.Log("[NET-CLI] Auto-joining UDP server at " + hostIp + ":" + joinPort);
                HandleJoinServer(req);
            }
        }

        private void EnsureSeededDefaultWorldSlotIfEmpty()
        {
            if (_menuHost == null || _menuHost.SaveSlotManager == null)
            {
                return;
            }

            IReadOnlyList<WorldSlotEntry> slots = _menuHost.SaveSlotManager.ListWorlds();
            _menuHost.Navigation.RefreshContinueTarget(slots);
        }

        private void SyncDioramaOrbitPivot()
        {
            if (_menuHost == null || _menuHost.DioramaRig == null || _playController == null)
            {
                return;
            }

            Vector3 anchor = _playController.transform.position;
            _menuHost.DioramaRig.OrbitPivot = new Vector3(anchor.x, anchor.y + 8.0f, anchor.z);
            _menuHost.DioramaRig.OrbitRadius = 38.0f;
            _menuHost.DioramaRig.OrbitHeight = 14.0f;
            _menuHost.DioramaRig.Configure(
                _playController.PlayerCamera != null ? _playController.PlayerCamera : UnityEngine.Camera.main,
                _menuHost.Navigation.UserSettings.GraphicsAndPerformance.StaticMainMenuBackdrop,
                _menuHost.Navigation.UserSettings.GraphicsAndPerformance.MainMenuFpsCap);
        }

        private bool ShouldSuppressInGameEscape()
        {
            return _playController != null && _playController.HasInGameSubModalConsumingEscape();
        }

        private void HandleMenuScreenChanged(MenuScreenState screen)
        {
            if (_menuHost == null || _menuHost.Navigation == null)
            {
                return;
            }

            // Respect DOK1 Section 7.1: Multiplayer ESC NEVER pauses time; singleplayer respects user setting.
            Time.timeScale = _menuHost.Navigation.ShouldPauseSimulationTimeOnEsc() ? 0.0f : 1.0f;

            if (screen == MenuScreenState.PlayWithFriends || screen == MenuScreenState.ServerBrowser)
            {
                EnsureDiscoverySocketsBoundIfEnabled();
            }
            else if (screen == MenuScreenState.InGame)
            {
                ApplyInGameFrameRateCap(_menuHost.Navigation.UserSettings);
                _playController?.RestoreGameplayCursorAndCameraFromMenuBridge();
            }
        }

        private void HandleStartSingleplayerWorld(WorldSlotEntry slot)
        {
            if (_menuHost == null || slot == null)
            {
                return;
            }

            StopActiveGameplaySessions(sendCleanLogout: true);

            _menuHost.Navigation.UpdateLoadingProgress(2, 0.35f, "Dünya kuralları uygulanıyor...");
            _activeWorldRules = slot.Rules.Clone();
            ApplyWorldRulesLive(_activeWorldRules);

            _menuHost.Navigation.UpdateLoadingProgress(3, 0.65f, "Yerel Loopback sunucusu başlatılıyor...");
            UserSettingsConfig userCfg = _menuHost.Navigation.UserSettings;
            WorldServerConfig serverCfg = StratocraftMainMenuWiringHelpers.BuildServerConfigFromWorldSlot(
                slot,
                userCfg.Profile.PlayerDisplayName,
                userCfg.Network.PreferredRegion);

            _listenServerSession = ListenServerSession.CreateSingleplayerLoopback(
                serverCfg,
                hub: null,
                hostUuid: userCfg.Profile.PlayerDeterministicUuid,
                hostName: userCfg.Profile.PlayerDisplayName);

            Stage1GameSettings.ActiveNetworkTopology = NetworkTopologyMode.Singleplayer;
            Stage1GameSettings.IsLocalServerOrHostAuthority = true;

            _menuHost.Navigation.UpdateLoadingProgress(5, 0.98f, "Ada hazır!");
            Debug.Log(string.Format(
                CultureInfo.InvariantCulture,
                "[NET-SP] Singleplayer Loopback started | world='{0}' seed={1} preset={2} rulesHash=0x{3:X8}",
                slot.Metadata.DisplayName,
                slot.Rules.WorldSeed,
                slot.Rules.ActivePreset,
                slot.Rules.ComputeDeterministicRulesHash32()));

            _menuHost.Navigation.CompleteLoadingEnterInGame();
        }

        private void HandleHostListenServer(HostSessionRequest request)
        {
            if (_menuHost == null || request == null)
            {
                return;
            }

            StopActiveGameplaySessions(sendCleanLogout: true);

            _menuHost.Navigation.UpdateLoadingProgress(2, 0.30f, "Oda kuralları hazırlanıyor...");
            _activeWorldRules = request.WorldRules != null ? request.WorldRules.Clone() : new WorldRulesConfig();
            ApplyWorldRulesLive(_activeWorldRules);

            UserSettingsConfig userCfg = _menuHost.Navigation.UserSettings;
            WorldServerConfig serverCfg = StratocraftMainMenuWiringHelpers.BuildServerConfigFromHostRequest(
                request,
                userCfg.Profile.PlayerDisplayName,
                userCfg.Network.PreferredRegion);

            _menuHost.Navigation.UpdateLoadingProgress(3, 0.65f, "UDP Listen-Server soketi açılıyor...");
            Vector3 p = _playController != null ? _playController.transform.position : new Vector3(0f, 36f, 0f);
            bool enableLan = request.Visibility != RoomVisibilityMode.InviteCodePrivate;

            ListenServerSession session = ListenServerSession.CreateUdpFriendsHost(
                serverCfg,
                userCfg.Profile.PlayerDeterministicUuid,
                userCfg.Profile.PlayerDisplayName,
                new SysVec3(p.x, p.y, p.z),
                enableLanBeacon: enableLan);

            if (!session.Transport.IsBound || session.HostPlayerNetId == 0)
            {
                // Fallback to ephemeral port 0 if requested port is busy on this PC
                session.Dispose();
                serverCfg.NetcodePort = 0;
                session = ListenServerSession.CreateUdpFriendsHost(
                    serverCfg,
                    userCfg.Profile.PlayerDeterministicUuid,
                    userCfg.Profile.PlayerDisplayName,
                    new SysVec3(p.x, p.y, p.z),
                    enableLanBeacon: enableLan);
            }

            if (!session.Transport.IsBound || session.HostPlayerNetId == 0)
            {
                session.Dispose();
                Debug.LogWarning("[NET-HOST] Failed to bind UDP Listen-Server socket.");
                _menuHost.Navigation.ShowReconnectOrErrorDialog(
                    StratocraftErrorCode.NetErr07ConnectionLost,
                    "UDP Listen-Server portu açılamadı.");
                return;
            }

            _listenServerSession = session;
            _menuHost.Navigation.SetActiveSessionInviteCode(session.ActiveInviteCode);
            Stage1GameSettings.ActiveNetworkTopology = NetworkTopologyMode.HostLoopback;
            Stage1GameSettings.IsLocalServerOrHostAuthority = true;

            Debug.Log(string.Format(
                CultureInfo.InvariantCulture,
                "[NET-HOST] UDP Listen-Server live | room='{0}' port={1} invite={2} maxPlayers={3} lanBeacon={4}",
                serverCfg.ServerName,
                session.BoundPort,
                session.ActiveInviteCode,
                serverCfg.MaxPlayers,
                enableLan));

            _menuHost.PublishGameplayFeedbackToast(
                "Oda açıldı (UDP " + session.BoundPort + ") · Davet: " + session.ActiveInviteCode,
                5.0f);

            _menuHost.Navigation.UpdateLoadingProgress(5, 0.98f, "Oda aktif!");
            _menuHost.Navigation.CompleteLoadingEnterInGame();
        }

        private void HandleJoinServer(JoinServerRequest request)
        {
            if (_menuHost == null || request == null)
            {
                return;
            }

            StopActiveGameplaySessions(sendCleanLogout: true);
            _lastJoinRequest = request;
            _clientWasConnected = false;

            ushort defaultPort = (ushort)Math.Clamp(_menuHost.Navigation.UserSettings.Network.DefaultNetcodePort, 1, ushort.MaxValue);
            if (!StratocraftMainMenuWiringHelpers.TryResolveJoinEndpoint(request, defaultPort, out NetworkEndpoint endpoint, out string resolveError))
            {
                Debug.LogWarning("[NET-CLIENT] Endpoint resolve failed: " + resolveError);
                _menuHost.Navigation.ShowReconnectOrErrorDialog(StratocraftErrorCode.NetErr07ConnectionLost, resolveError);
                return;
            }

            UserSettingsConfig userCfg = _menuHost.Navigation.UserSettings;
            NetworkClientSession client = NetworkClientSession.CreateUdpClient(
                userCfg.Profile.PlayerDeterministicUuid,
                userCfg.Profile.PlayerDisplayName);

            bool started = client.BeginConnect(in endpoint, request.Password ?? string.Empty);
            if (!started)
            {
                client.Dispose();
                Debug.LogWarning("[NET-CLIENT] Failed to bind local UDP socket for join to " + endpoint);
                _menuHost.Navigation.ShowReconnectOrErrorDialog(
                    StratocraftErrorCode.NetErr07ConnectionLost,
                    "Yerel UDP istemci soketi açılamadı.");
                return;
            }

            _clientSession = client;
            Stage1GameSettings.ActiveNetworkTopology = NetworkTopologyMode.RemoteClient;
            Stage1GameSettings.IsLocalServerOrHostAuthority = false;

            _menuHost.Navigation.UpdateLoadingProgress(2, 0.35f, "Sunucuya el sıkışma gönderiliyor (" + endpoint + ")...");
            Debug.Log(string.Format(
                CultureInfo.InvariantCulture,
                "[NET-CLIENT] Connecting via UDP to {0} (invite='{1}', hasPassword={2})",
                endpoint,
                request.InviteCode,
                !string.IsNullOrEmpty(request.Password)));
        }

        private void HandleLaunchDedicatedServer(DedicatedLauncherConfig config)
        {
            if (_menuHost == null || config == null)
            {
                return;
            }

            StopDedicatedRunnerOnly();

            config.ClampAndValidate();
            WorldServerConfig serverCfg = StratocraftMainMenuWiringHelpers.BuildServerConfigFromDedicatedConfig(config);

            string safeFolder = SanitizeDirectoryToken(config.ServerName);
            string exportDir = Path.Combine(Application.persistentDataPath, "dedicated_exports", safeFolder);
            try
            {
                DedicatedServerPackageExporter.ExportToDirectory(config, exportDir);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[NET-DEDI] Package export warning: " + ex.Message);
            }

            string cliPreview = DedicatedServerPackageExporter.BuildCliArguments(config);
            var runner = new HeadlessDedicatedServerRunner(serverCfg);
            if (!runner.Start())
            {
                // Fallback to ephemeral port 0 if chosen port is occupied
                runner.Dispose();
                serverCfg.NetcodePort = 0;
                runner = new HeadlessDedicatedServerRunner(serverCfg);
                if (!runner.Start())
                {
                    runner.Dispose();
                    Debug.LogWarning("[NET-DEDI] Failed to start HeadlessDedicatedServerRunner.");
                    _menuHost.PublishGameplayFeedbackToast("Dedicated sunucu UDP portu açılamadı.", 4.5f, isWarning: true);
                    return;
                }
            }

            _dedicatedRunner = runner;
            _dedicatedLanBeaconTimer = 0f;
            if (config.EnableLanBroadcast)
            {
                _dedicatedLanBroadcaster = new LanDiscoveryBeacon();
                _dedicatedLanBroadcaster.TryBindBroadcaster();
            }

            Debug.Log(string.Format(
                CultureInfo.InvariantCulture,
                "[NET-DEDI] Dedicated runner live | name='{0}' port={1} maxPlayers={2} cli=\"{3}\" exportDir='{4}'",
                serverCfg.ServerName,
                runner.BoundPort,
                serverCfg.MaxPlayers,
                cliPreview,
                exportDir));

            _menuHost.PublishGameplayFeedbackToast(
                "Dedicated Sunucu aktif (UDP " + runner.BoundPort + " · Max " + serverCfg.MaxPlayers + " oyuncu)",
                5.0f);
        }

        private void HandleApplyUserSettings(UserSettingsConfig settings)
        {
            if (settings == null)
            {
                return;
            }

            ActionKeybindRegistry? keybinds = _menuHost != null ? _menuHost.Navigation.Keybinds : null;
            StratocraftMainMenuWiringHelpers.ApplyUserSettingsToGameSettings(settings, keybinds);

            GraphicsAndPerformanceSettings gfx = settings.GraphicsAndPerformance;
            QualitySettings.vSyncCount = gfx.VSyncEnabled ? 1 : 0;
            AudioListener.volume = settings.Audio.MasterVolume;

            if (!Application.isBatchMode && !Application.isEditor)
            {
                FullScreenMode fsMode = gfx.WindowMode switch
                {
                    DisplayWindowMode.Fullscreen => FullScreenMode.ExclusiveFullScreen,
                    DisplayWindowMode.Windowed => FullScreenMode.Windowed,
                    _ => FullScreenMode.FullScreenWindow
                };
                Screen.SetResolution(gfx.ResolutionWidth, gfx.ResolutionHeight, fsMode);
            }

            if (_menuHost != null && _menuHost.Navigation.CurrentScreen == MenuScreenState.InGame)
            {
                ApplyInGameFrameRateCap(settings);
            }

            if (_playController != null && _playController.PlayerCamera != null)
            {
                _playController.PlayerCamera.fieldOfView = Stage1GameSettings.CameraFieldOfView;
            }
            _playController?.ApplyLiveDifficultyFromMenuBridge();

            if (settings.Network.EnableLanAutoDiscovery &&
                _menuHost != null &&
                (_menuHost.Navigation.CurrentScreen == MenuScreenState.PlayWithFriends ||
                 _menuHost.Navigation.CurrentScreen == MenuScreenState.ServerBrowser))
            {
                EnsureDiscoverySocketsBoundIfEnabled();
            }
            else if (!settings.Network.EnableLanAutoDiscovery)
            {
                DisposeDiscoverySockets();
            }

            UnifiedSettingsStore.Shared.ReplaceAndSave(settings, persistToDisk: true);
        }

        private void HandleResumeGame()
        {
            Time.timeScale = 1.0f;
            _playController?.RestoreGameplayCursorAndCameraFromMenuBridge();
        }

        private void HandleSaveGame()
        {
            _playController?.SaveWorldFromMenuBridge();
        }

        private void HandleReturnToMainMenu()
        {
            Time.timeScale = 1.0f;
            StopActiveGameplaySessions(sendCleanLogout: true);
            Stage1GameSettings.ActiveNetworkTopology = NetworkTopologyMode.Singleplayer;
            Stage1GameSettings.IsLocalServerOrHostAuthority = true;
            SyncDioramaOrbitPivot();
        }

        private void HandleQuitGame()
        {
            if (_menuHost != null && _menuHost.Navigation.IsInActiveGameplaySession && _menuHost.Navigation.IsCurrentSessionHost)
            {
                _playController?.SaveWorldFromMenuBridge();
            }

            DisposeAllNetworkingResources(sendCleanLogout: true);
            Time.timeScale = 1.0f;

            Debug.Log("[NET-QUIT] Clean session shutdown complete.");
            if (!Application.isEditor)
            {
                Application.Quit();
            }
        }

        private void HandleCancelLoadingRequested()
        {
            StopActiveGameplaySessions(sendCleanLogout: true);
        }

        private void HandleRetryReconnectRequested()
        {
            if (_clientSession != null && _clientSession.ResumeToken.IsValid)
            {
                if (_clientSession.BeginFastReconnect())
                {
                    _menuHost?.Navigation.BeginLoading(isMultiplayerConnection: true);
                    _menuHost?.Navigation.UpdateLoadingProgress(3, 0.50f, "Hızlı oturum jetonuyla yeniden bağlanılıyor...");
                    Debug.Log("[NET-CLIENT] Fast reconnect attempt started with SessionResumeToken128.");
                    return;
                }
            }

            if (_lastJoinRequest != null)
            {
                _menuHost?.Navigation.JoinServer(_lastJoinRequest);
            }
        }

        private void ApplyWorldRulesLive(WorldRulesConfig rules)
        {
            StratocraftMainMenuWiringHelpers.ApplyWorldRulesToGameSettings(rules);
            _playController?.ApplyWorldRulesFromMenuBridge(rules);
        }

        private static void ApplyInGameFrameRateCap(UserSettingsConfig settings)
        {
            if (Application.isBatchMode)
            {
                return;
            }

            int cap = settings.GraphicsAndPerformance.InGameFpsCap;
            Application.targetFrameRate = cap <= 0 ? -1 : cap;
        }

        private void Update()
        {
            if (!_isInitialized)
            {
                return;
            }

            float dt = Mathf.Clamp(Time.unscaledDeltaTime, 0.0005f, 0.1f);
            StepFixedNetworkCadence(dt);
            StepDiscoveryAndBrowserPolling(dt);
        }

        private void StepFixedNetworkCadence(float unscaledDt)
        {
            bool hasNetWork = _listenServerSession != null || _clientSession != null || _dedicatedRunner != null;
            if (!hasNetWork)
            {
                _netTickAccumulator = 0f;
                return;
            }

            _netTickAccumulator += unscaledDt;
            int steps = 0;
            bool allowAutoReconnect = _menuHost != null && _menuHost.Navigation.UserSettings.Network.EnableAutoReconnect;

            while (_netTickAccumulator >= FixedNetworkStepSeconds && steps < MaxNetworkSubstepsPerFrame)
            {
                _netTickAccumulator -= FixedNetworkStepSeconds;
                steps++;

                if (_listenServerSession != null && _listenServerSession.Transport.IsBound)
                {
                    if (_playController != null && _listenServerSession.HostPlayerNetId != 0)
                    {
                        Vector3 hp = _playController.transform.position;
                        float hYaw = _playController.PlayerCamera != null
                            ? _playController.PlayerCamera.transform.eulerAngles.y
                            : _playController.transform.eulerAngles.y;
                        float hPitch = _playController.PlayerCamera != null
                            ? NormalizeSignedPitch(_playController.PlayerCamera.transform.eulerAngles.x)
                            : 0f;
                        _listenServerSession.SetAuthoritativePlayerPose(
                            _listenServerSession.HostPlayerNetId,
                            new SysVec3(hp.x, hp.y, hp.z),
                            hYaw,
                            hPitch);
                    }
                    _listenServerSession.StepListenServerTick(FixedNetworkStepSeconds);
                }

                if (_dedicatedRunner != null && _dedicatedRunner.IsRunning)
                {
                    _dedicatedRunner.StepSingleTick(FixedNetworkStepSeconds, parallelZonePass: false);
                }

                if (_clientSession != null)
                {
                    ClientConnectionState prevState = _clientSession.State;
                    _clientSession.StepClientTick(FixedNetworkStepSeconds, enableAutoReconnect: allowAutoReconnect);
                    SyncClientStateTransitions(prevState, _clientSession);

                    if (_clientSession.State == ClientConnectionState.Connected &&
                        _menuHost != null &&
                        _menuHost.Navigation.CurrentScreen == MenuScreenState.InGame &&
                        _playController != null)
                    {
                        float fwd = StratocraftDualInput.GetAxisRaw("Vertical");
                        float strafe = StratocraftDualInput.GetAxisRaw("Horizontal");
                        float yaw = _playController.PlayerCamera != null
                            ? _playController.PlayerCamera.transform.eulerAngles.y
                            : _playController.transform.eulerAngles.y;
                        float pitch = _playController.PlayerCamera != null
                            ? NormalizeSignedPitch(_playController.PlayerCamera.transform.eulerAngles.x)
                            : 0f;
                        _clientSession.SubmitInputCommand60Hz(fwd, strafe, yaw, pitch);
                    }
                }
            }

            if (_dedicatedRunner != null && _dedicatedRunner.IsRunning && _dedicatedLanBroadcaster != null)
            {
                _dedicatedLanBeaconTimer += unscaledDt;
                if (_dedicatedLanBeaconTimer >= 1.5f)
                {
                    _dedicatedLanBeaconTimer = 0f;
                    EmitDedicatedLanBeaconOnce();
                }
            }

            SyncRemotePlayerAvatars(unscaledDt);
            StepRealismCraftRudpSyncHooks(unscaledDt);

            if (_listenServerSession != null && _listenServerSession.Transport.IsBound)
            {
                _hostLogTimer += unscaledDt;
                int online = _listenServerSession.ActiveOnlinePlayerCount;
                if (online != _lastLoggedOnlineCount || _hostLogTimer >= 5.0f)
                {
                    _lastLoggedOnlineCount = online;
                    _hostLogTimer = 0f;
                    Debug.Log(string.Format(
                        CultureInfo.InvariantCulture,
                        "[NET-HOST-STATUS] online={0} port={1} avatars={2}",
                        online,
                        _listenServerSession.BoundPort,
                        _remotePlayerAvatars.Count));
                }
            }
        }

        private void SyncRemotePlayerAvatars(float dt)
        {
            ushort localNetId = 0;
            bool hasSource = false;

            if (_clientSession != null && _clientSession.State == ClientConnectionState.Connected)
            {
                localNetId = _clientSession.AssignedPlayerNetId;
                _clientSession.CopyReplicatedEntities(_replicatedEntityScratch);
                hasSource = true;
            }
            else if (_listenServerSession != null && _listenServerSession.Transport.IsBound)
            {
                localNetId = _listenServerSession.HostPlayerNetId;
                _listenServerSession.CopyActivePlayers(_replicatedEntityScratch);
                hasSource = true;
            }

            if (!hasSource)
            {
                if (_remotePlayerAvatars.Count > 0)
                {
                    ClearRemotePlayerAvatars();
                }
                return;
            }

            _activeRemoteIdsScratch.Clear();
            float lerpT = Mathf.Clamp01(dt * 12.0f);

            for (int i = 0; i < _replicatedEntityScratch.Count; i++)
            {
                NetEntityStateSnapshot snap = _replicatedEntityScratch[i];
                ushort id = snap.EntityNetId;
                if (id == 0 || id == localNetId)
                {
                    continue;
                }

                _activeRemoteIdsScratch.Add(id);
                Vector3 targetPos = new Vector3(snap.WorldX, snap.WorldY, snap.WorldZ);
                Quaternion targetRot = Quaternion.Euler(0f, snap.YawDegrees, 0f);

                if (!_remotePlayerAvatars.TryGetValue(id, out GameObject? avatar) || avatar == null)
                {
                    avatar = CreateRemotePlayerAvatar(id, targetPos, targetRot);
                    _remotePlayerAvatars[id] = avatar;
                    Debug.Log(string.Format(
                        CultureInfo.InvariantCulture,
                        "[NET-AVATAR] Spawned remote player proxy netId={0} pos=({1:0.0},{2:0.0},{3:0.0})",
                        id,
                        targetPos.x,
                        targetPos.y,
                        targetPos.z));
                }
                else
                {
                    avatar.transform.position = Vector3.Lerp(avatar.transform.position, targetPos, lerpT);
                    avatar.transform.rotation = Quaternion.Slerp(avatar.transform.rotation, targetRot, lerpT);
                }
            }

            _staleRemoteIdsScratch.Clear();
            foreach (KeyValuePair<ushort, GameObject> kvp in _remotePlayerAvatars)
            {
                if (!_activeRemoteIdsScratch.Contains(kvp.Key))
                {
                    _staleRemoteIdsScratch.Add(kvp.Key);
                }
            }

            for (int i = 0; i < _staleRemoteIdsScratch.Count; i++)
            {
                ushort staleId = _staleRemoteIdsScratch[i];
                if (_remotePlayerAvatars.TryGetValue(staleId, out GameObject? go) && go != null)
                {
                    Destroy(go);
                }
                _remotePlayerAvatars.Remove(staleId);
            }
        }

        private static GameObject CreateRemotePlayerAvatar(ushort netId, Vector3 pos, Quaternion rot)
        {
            var root = new GameObject("RemotePlayer_" + netId);
            root.transform.position = pos;
            root.transform.rotation = rot;

            var body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            body.name = "Body";
            body.transform.SetParent(root.transform, false);
            body.transform.localPosition = new Vector3(0f, 0.9f, 0f);
            body.transform.localScale = new Vector3(0.62f, 0.9f, 0.62f);
            Collider? bodyCol = body.GetComponent<Collider>();
            if (bodyCol != null) Destroy(bodyCol);
            Renderer? bodyRend = body.GetComponent<Renderer>();
            if (bodyRend != null)
            {
                float hue = (netId * 0.19f) % 1.0f;
                bodyRend.material.color = Color.HSVToRGB(hue, 0.75f, 0.92f);
            }

            var visor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            visor.name = "Visor";
            visor.transform.SetParent(root.transform, false);
            visor.transform.localPosition = new Vector3(0f, 1.48f, 0.25f);
            visor.transform.localScale = new Vector3(0.42f, 0.16f, 0.18f);
            Collider? visorCol = visor.GetComponent<Collider>();
            if (visorCol != null) Destroy(visorCol);
            Renderer? visorRend = visor.GetComponent<Renderer>();
            if (visorRend != null)
            {
                visorRend.material.color = new Color(0.12f, 0.14f, 0.18f, 1f);
            }

            var labelGo = new GameObject("NameLabel");
            labelGo.transform.SetParent(root.transform, false);
            labelGo.transform.localPosition = new Vector3(0f, 2.25f, 0f);
            TextMesh tm = labelGo.AddComponent<TextMesh>();
            tm.text = "Player #" + netId;
            tm.alignment = TextAlignment.Center;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.characterSize = 0.08f;
            tm.fontSize = 40;
            tm.color = Color.white;

            return root;
        }

        private void ClearRemotePlayerAvatars()
        {
            foreach (KeyValuePair<ushort, GameObject> kvp in _remotePlayerAvatars)
            {
                if (kvp.Value != null)
                {
                    Destroy(kvp.Value);
                }
            }
            _remotePlayerAvatars.Clear();
        }

        private void SyncClientStateTransitions(ClientConnectionState prevState, NetworkClientSession client)
        {
            if (_menuHost == null || _menuHost.Navigation == null)
            {
                return;
            }

            ClientConnectionState state = client.State;
            if (state == prevState)
            {
                return;
            }

            if (state == ClientConnectionState.SendingClientAuth)
            {
                _menuHost.Navigation.UpdateLoadingProgress(3, 0.65f, "Kimlik, parola ve mod manifesti doğrulanıyor...");
            }
            else if (state == ClientConnectionState.Connected)
            {
                _clientWasConnected = true;
                Stage1GameSettings.TimeScaleMultiplier = client.ServerTimeScale;
                Debug.Log(string.Format(
                    CultureInfo.InvariantCulture,
                    "[NET-CLIENT] Connected! netId={0} role={1} seed={2} rttMs={3:0.0}",
                    client.AssignedPlayerNetId,
                    client.AssignedRole,
                    client.WorldSeed,
                    client.SmoothedRttMs));

                _menuHost.Navigation.UpdateLoadingProgress(5, 1.0f, "Sunucuya bağlanıldı!");
                _menuHost.Navigation.CompleteLoadingEnterInGame();
            }
            else if (state == ClientConnectionState.RejectedOrDisconnected)
            {
                StratocraftErrorCode uiErr = StratocraftMainMenuWiringHelpers.MapNetErrorToUiError(client.LastErrorCode);
                if (uiErr == StratocraftErrorCode.None)
                {
                    uiErr = _clientWasConnected
                        ? StratocraftErrorCode.NetErr07ConnectionLost
                        : StratocraftErrorCode.NetErr01Timeout;
                }

                string detail = string.IsNullOrWhiteSpace(client.LastRejectOrDisconnectDetail)
                    ? client.LastErrorCode.ToTurkishSummary()
                    : client.LastRejectOrDisconnectDetail;

                Debug.LogWarning(string.Format(
                    CultureInfo.InvariantCulture,
                    "[NET-CLIENT] Rejected/Disconnected code={0} ({1}) detail='{2}'",
                    client.LastErrorCode,
                    client.LastErrorCode.ToStandardTag(),
                    detail));

                _menuHost.Navigation.ShowReconnectOrErrorDialog(uiErr, detail);
            }
        }

        private void EmitDedicatedLanBeaconOnce()
        {
            if (_dedicatedRunner == null || _dedicatedLanBroadcaster == null)
            {
                return;
            }

            WorldServerConfig cfg = _dedicatedRunner.Config;
            LanBeaconFlags flags = LanBeaconFlags.IsDedicated;
            if (cfg.HasPassword) flags |= LanBeaconFlags.HasPassword;
            if (cfg.IsModded) flags |= LanBeaconFlags.IsModded;
            if (cfg.PvpEnabled) flags |= LanBeaconFlags.PvpEnabled;

            var info = new LanBeaconInfo(
                _dedicatedRunner.BoundPort,
                (ushort)_dedicatedRunner.ServerSession.ActiveOnlinePlayerCount,
                (ushort)cfg.MaxPlayers,
                cfg.CurrentWorldDay,
                flags,
                (uint)(cfg.WorldRulesSummaryBitpack64 & 0xFFFFFFFFUL),
                cfg.ServerName,
                cfg.HostDisplayName,
                cfg.RegionCode + "|" + cfg.GameModeTag);

            _dedicatedLanBroadcaster.BroadcastBeacon(in info, cfg.LanBeaconPort);
        }

        private void EnsureDiscoverySocketsBoundIfEnabled()
        {
            if (_menuHost == null || !_menuHost.Navigation.UserSettings.Network.EnableLanAutoDiscovery)
            {
                return;
            }

            if (_lanDiscoveryListener == null)
            {
                var listener = new LanDiscoveryBeacon();
                if (listener.TryBindListener(LanDiscoveryBeacon.DefaultLanPort, allowSharedAddressReuse: true))
                {
                    _lanDiscoveryListener = listener;
                }
                else
                {
                    listener.Dispose();
                }
            }

            if (_browserQueryProbe == null)
            {
                _browserQueryProbe = new ServerBrowserQueryProbe();
            }
        }

        private void StepDiscoveryAndBrowserPolling(float unscaledDt)
        {
            if (_menuHost == null || _menuHost.Navigation == null)
            {
                return;
            }

            MenuScreenState screen = _menuHost.Navigation.CurrentScreen;
            if (screen != MenuScreenState.PlayWithFriends && screen != MenuScreenState.ServerBrowser)
            {
                return;
            }

            _lanPollTimer += unscaledDt;
            if (_lanPollTimer < 0.25f)
            {
                return;
            }

            _lanPollTimer = 0f;
            bool changed = false;

            if (_lanDiscoveryListener != null)
            {
                int guard = 16;
                while (guard-- > 0 && _lanDiscoveryListener.TryPollDiscoveredServer(out LanBeaconInfo beacon))
                {
                    UpsertDiscoveredLanRoom(in beacon);
                    changed = true;
                }
            }

            if (_browserQueryProbe != null)
            {
                int guard = 16;
                while (guard-- > 0 && _browserQueryProbe.TryPollPong(out ServerBrowserPongInfo pong))
                {
                    UpsertBrowserPongEntry(in pong);
                    changed = true;
                }
            }

            if (changed)
            {
                _menuHost.RefreshFriendsAndBrowserViews();
            }
        }

        private void UpsertDiscoveredLanRoom(in LanBeaconInfo beacon)
        {
            if (_menuHost == null || _menuHost.Navigation == null)
            {
                return;
            }

            string ip = beacon.SenderEndpoint.TryGetIPv4Bytes(out byte a, out byte b, out byte c, out byte d)
                ? string.Format(CultureInfo.InvariantCulture, "{0}.{1}.{2}.{3}", a, b, c, d)
                : "127.0.0.1";

            List<LanDiscoveredRoomEntry> rooms = _menuHost.HostSession.LanRooms;
            for (int i = 0; i < rooms.Count; i++)
            {
                if (rooms[i].Port == beacon.NetcodePort && string.Equals(rooms[i].IpAddress, ip, StringComparison.Ordinal))
                {
                    rooms[i].RoomName = beacon.RoomName;
                    rooms[i].HostName = beacon.HostName;
                    rooms[i].CurrentPlayers = beacon.CurrentPlayers;
                    rooms[i].MaxPlayers = beacon.MaxPlayers;
                    rooms[i].HasPassword = beacon.HasPassword;
                    rooms[i].RulesHash32 = beacon.RulesHash32;
                    return;
                }
            }

            rooms.Add(new LanDiscoveredRoomEntry
            {
                RoomName = beacon.RoomName,
                HostName = beacon.HostName,
                IpAddress = ip,
                Port = beacon.NetcodePort,
                CurrentPlayers = beacon.CurrentPlayers,
                MaxPlayers = beacon.MaxPlayers,
                PingMs = 1,
                HasPassword = beacon.HasPassword,
                VersionCompatible = true,
                RulesHash32 = beacon.RulesHash32
            });

            if (_browserQueryProbe != null)
            {
                NetworkEndpoint ep = beacon.SenderEndpoint;
                _browserQueryProbe.SendPing(in ep);
            }
        }

        private void UpsertBrowserPongEntry(in ServerBrowserPongInfo pong)
        {
            if (_menuHost == null || _menuHost.Navigation == null)
            {
                return;
            }

            string ip = pong.ServerEndpoint.TryGetIPv4Bytes(out byte a, out byte b, out byte c, out byte d)
                ? string.Format(CultureInfo.InvariantCulture, "{0}.{1}.{2}.{3}", a, b, c, d)
                : "127.0.0.1";

            string serverId = ip + ":" + pong.ServerEndpoint.Port.ToString(CultureInfo.InvariantCulture);
            bool updated = false;

            for (int i = 0; i < _discoveredBrowserEntries.Count; i++)
            {
                ServerBrowserEntry existing = _discoveredBrowserEntries[i];
                if (string.Equals(existing.ServerId, serverId, StringComparison.OrdinalIgnoreCase))
                {
                    existing.Name = pong.ServerName;
                    existing.CurrentPlayers = pong.CurrentPlayers;
                    existing.MaxPlayers = pong.MaxPlayers;
                    existing.QueueCount = pong.QueueCount;
                    existing.PingMs = Math.Max(1, (int)MathF.Round(pong.PingMs));
                    existing.WorldDay = pong.WorldDay;
                    existing.HasPassword = pong.HasPassword;
                    existing.IsModded = pong.IsModded;
                    updated = true;
                    break;
                }
            }

            if (!updated)
            {
                _discoveredBrowserEntries.Add(new ServerBrowserEntry
                {
                    ServerId = serverId,
                    Name = pong.ServerName,
                    Address = ip,
                    Port = pong.ServerEndpoint.Port,
                    Region = pong.RegionCode,
                    Category = pong.IsOfficial
                        ? ServerBrowserTab.Official
                        : (pong.IsDedicated ? ServerBrowserTab.Community : ServerBrowserTab.Lan),
                    CurrentPlayers = pong.CurrentPlayers,
                    MaxPlayers = pong.MaxPlayers,
                    QueueCount = pong.QueueCount,
                    PingMs = Math.Max(1, (int)MathF.Round(pong.PingMs)),
                    WorldDay = pong.WorldDay,
                    HasPassword = pong.HasPassword,
                    IsModded = pong.IsModded,
                    VersionCompatible = true,
                    TagsCsv = pong.MapAndModeTags,
                    RulesSummaryText = pong.MapAndModeTags
                });
            }

            _menuHost.ServerBrowser.SetServers(_discoveredBrowserEntries);
        }

        private void StopActiveGameplaySessions(bool sendCleanLogout)
        {
            if (_clientSession != null)
            {
                if (sendCleanLogout)
                {
                    _clientSession.SendCleanLogout();
                }

                _clientSession.Dispose();
                _clientSession = null;
            }

            if (_listenServerSession != null)
            {
                _listenServerSession.GracefulShutdown("Session closed.");
                _listenServerSession.Dispose();
                _listenServerSession = null;
            }

            ClearRemotePlayerAvatars();
            _clientWasConnected = false;
            _lastLoggedOnlineCount = -1;
        }

        private void StopDedicatedRunnerOnly()
        {
            if (_dedicatedLanBroadcaster != null)
            {
                _dedicatedLanBroadcaster.Dispose();
                _dedicatedLanBroadcaster = null;
            }

            if (_dedicatedRunner != null)
            {
                _dedicatedRunner.Stop("Dedicated runner replaced.");
                _dedicatedRunner.Dispose();
                _dedicatedRunner = null;
            }
        }

        private void DisposeDiscoverySockets()
        {
            if (_lanDiscoveryListener != null)
            {
                _lanDiscoveryListener.Dispose();
                _lanDiscoveryListener = null;
            }

            if (_browserQueryProbe != null)
            {
                _browserQueryProbe.Dispose();
                _browserQueryProbe = null;
            }
        }

        private void DisposeAllNetworkingResources(bool sendCleanLogout)
        {
            StopActiveGameplaySessions(sendCleanLogout);
            StopDedicatedRunnerOnly();
            DisposeDiscoverySockets();
        }

        private void OnApplicationQuit()
        {
            DisposeAllNetworkingResources(sendCleanLogout: true);
        }

        private void OnDestroy()
        {
            if (_menuHost != null)
            {
                _menuHost.OnStartSingleplayerWorld -= HandleStartSingleplayerWorld;
                _menuHost.OnHostListenServer -= HandleHostListenServer;
                _menuHost.OnJoinServer -= HandleJoinServer;
                _menuHost.OnLaunchDedicatedServer -= HandleLaunchDedicatedServer;
                _menuHost.OnApplyUserSettings -= HandleApplyUserSettings;
                _menuHost.OnResumeGame -= HandleResumeGame;
                _menuHost.OnSaveGame -= HandleSaveGame;
                _menuHost.OnReturnToMainMenu -= HandleReturnToMainMenu;
                _menuHost.OnQuitGame -= HandleQuitGame;

                if (_menuHost.Navigation != null)
                {
                    _menuHost.Navigation.OnCancelLoadingRequested -= HandleCancelLoadingRequested;
                    _menuHost.Navigation.OnRetryReconnectRequested -= HandleRetryReconnectRequested;
                    _menuHost.Navigation.OnScreenChanged -= HandleMenuScreenChanged;
                }
            }

            DisposeAllNetworkingResources(sendCleanLogout: true);
            Time.timeScale = 1.0f;

            if (ActiveInstance == this)
            {
                ActiveInstance = null;
            }
        }

        // =========================================================================
        // Public PlayMode Verification Helpers (for final-playtest-h & QA harness)
        // =========================================================================

        public void EnterMainMenuForTest()
        {
            InitializeBridgeIfNeeded();
            _menuHost?.Navigation.ReturnToMainMenu();
        }

        public void NavigateMenuScreenForTest(MenuScreenState screen)
        {
            InitializeBridgeIfNeeded();
            if (_menuHost == null || _menuHost.Navigation == null)
            {
                return;
            }

            if (screen == MenuScreenState.EscPause && !_menuHost.Navigation.IsInActiveGameplaySession)
            {
                StartSingleplayerForTest();
            }

            if (screen == MenuScreenState.EscPause)
            {
                _menuHost.Navigation.OpenPauseMenu();
            }
            else if (screen == MenuScreenState.ReconnectDialog)
            {
                _menuHost.Navigation.ShowReconnectOrErrorDialog(
                    StratocraftErrorCode.NetErr03InvalidPassword,
                    "PlayMode test preview (NET-ERR-03).");
            }
            else
            {
                _menuHost.Navigation.NavigateTo(screen, pushCurrentToHistory: false);
            }
        }

        public void StartSingleplayerForTest(WorldRulesConfig? customRules = null)
        {
            InitializeBridgeIfNeeded();
            if (_menuHost == null || _menuHost.Navigation == null)
            {
                return;
            }

            WorldRulesConfig rules = customRules != null ? customRules.Clone() : new WorldRulesConfig();
            rules.WorldSeed = StratocraftFloatingIslandWorldGen.ActiveWorldSeed;
            rules.ClampAndValidate();

            var meta = new WorldSaveMetadata
            {
                WorldId = "playmode_sp_test",
                DisplayName = rules.WorldDisplayName,
                PresetKind = rules.ActivePreset,
                WorldSeed = rules.WorldSeed
            };
            var slot = new WorldSlotEntry(meta, rules, "./saves/playmode_sp_test");
            _menuHost.Navigation.StartSingleplayerWorld(slot);
        }

        public bool StartListenHostAndLoopbackClientForTest(out string summary)
        {
            InitializeBridgeIfNeeded();
            StopActiveGameplaySessions(sendCleanLogout: true);

            var cfg = new WorldServerConfig
            {
                ServerName = "PlayMode Listen-Host Test",
                HostDisplayName = "HostTester",
                NetcodePort = 0,
                MaxPlayers = 8,
                RoomPassword = "test-room-pass",
                Visibility = ServerVisibilityMode.LanOnly,
                WorldSeed = StratocraftFloatingIslandWorldGen.ActiveWorldSeed
            };

            ListenServerSession? host = null;
            NetworkClientSession? client = null;
            LanDiscoveryBeacon? lanListener = null;
            ServerBrowserQueryProbe? probe = null;

            try
            {
                host = ListenServerSession.CreateUdpFriendsHost(
                    cfg,
                    "playmode-host-uuid",
                    "HostTester",
                    new SysVec3(0f, 36f, 0f),
                    enableLanBeacon: true);

                if (!host.Transport.IsBound || host.BoundPort == 0 || host.HostPlayerNetId == 0)
                {
                    summary = "FAIL: ListenServerSession failed to bind ephemeral UDP port.";
                    return false;
                }

                string inviteCode = host.ActiveInviteCode;
                client = NetworkClientSession.CreateUdpClient("playmode-client-uuid", "ClientTester");
                if (!client.BeginConnectWithInviteCode(inviteCode, "test-room-pass"))
                {
                    summary = "FAIL: NetworkClientSession failed to decode/connect invite code " + inviteCode;
                    return false;
                }

                bool connected = false;
                for (int i = 0; i < 180; i++)
                {
                    host.StepListenServerTick(FixedNetworkStepSeconds);
                    client.StepClientTick(FixedNetworkStepSeconds);
                    if (client.State == ClientConnectionState.Connected)
                    {
                        connected = true;
                        break;
                    }
                    Thread.Sleep(1);
                }

                if (!connected)
                {
                    summary = "FAIL: UDP Listen-Client handshake did not reach Connected (state=" + client.State + ", err=" + client.LastErrorCode + ").";
                    return false;
                }

                // Exchange 60 Hz movement inputs & receive authoritative snapshots
                for (int i = 0; i < 15; i++)
                {
                    client.SubmitInputCommand60Hz(1.0f, 0.0f, 90.0f, 0.0f);
                    host.StepListenServerTick(FixedNetworkStepSeconds);
                    client.StepClientTick(FixedNetworkStepSeconds);
                    Thread.Sleep(1);
                }

                // Verify real UDP LAN Discovery Beacon on ephemeral loopback port
                lanListener = new LanDiscoveryBeacon();
                bool lanOk = false;
                if (lanListener.TryBindListener(0, allowSharedAddressReuse: false))
                {
                    host.EmitLanBeaconOnce(lanListener.BoundPort);
                    for (int i = 0; i < 20; i++)
                    {
                        if (lanListener.TryPollDiscoveredServer(out LanBeaconInfo bInfo) && bInfo.NetcodePort == host.BoundPort)
                        {
                            lanOk = true;
                            break;
                        }
                        Thread.Sleep(1);
                    }
                }

                // Verify real UDP SC_PING / SC_PONG Browser Query Probe
                probe = new ServerBrowserQueryProbe();
                NetworkEndpoint hostEp = NetworkEndpoint.LocalhostIPv4(host.BoundPort);
                probe.SendPing(in hostEp);
                bool pongOk = false;
                float pongPingMs = -1f;
                for (int i = 0; i < 30; i++)
                {
                    host.StepListenServerTick(FixedNetworkStepSeconds);
                    if (probe.TryPollPong(out ServerBrowserPongInfo pong) && pong.CurrentPlayers >= 2)
                    {
                        pongOk = true;
                        pongPingMs = pong.PingMs;
                        break;
                    }
                    Thread.Sleep(1);
                }

                int onlineCount = host.ActiveOnlinePlayerCount;
                long clientRxPkts = client.TotalPacketsReceived;
                bool ok = connected && onlineCount >= 2 && lanOk && pongOk;

                summary = string.Format(
                    CultureInfo.InvariantCulture,
                    "{0}: ListenHost UDP port={1} invite={2} online={3} clientNetId={4} rxPkts={5} lanBeacon={6} scPong={7} ({8:0.00} ms)",
                    ok ? "PASS" : "FAIL",
                    host.BoundPort,
                    inviteCode,
                    onlineCount,
                    client.AssignedPlayerNetId,
                    clientRxPkts,
                    lanOk,
                    pongOk,
                    pongPingMs);

                Debug.Log("[NET-HOST-TEST] " + summary);
                return ok;
            }
            finally
            {
                probe?.Dispose();
                lanListener?.Dispose();
                if (client != null)
                {
                    client.SendCleanLogout();
                    client.Dispose();
                }
                if (host != null)
                {
                    host.GracefulShutdown("PlayMode test done.");
                    host.Dispose();
                }
            }
        }

        public bool StartDedicatedAndConnectClientsForTest(int clientCount, out string summary)
        {
            InitializeBridgeIfNeeded();
            int safeCount = Math.Clamp(clientCount, 1, 16);

            var cfg = new WorldServerConfig
            {
                ServerName = "PlayMode Dedicated Test",
                RegionCode = "TR-ME",
                NetcodePort = 0,
                MaxPlayers = Math.Max(16, safeCount + 4),
                IsDedicatedServer = true,
                WorldSeed = StratocraftFloatingIslandWorldGen.ActiveWorldSeed
            };

            HeadlessDedicatedServerRunner? runner = null;
            var clients = new List<NetworkClientSession>(safeCount);
            ServerBrowserQueryProbe? probe = null;

            try
            {
                runner = new HeadlessDedicatedServerRunner(cfg);
                if (!runner.Start() || runner.BoundPort == 0)
                {
                    summary = "FAIL: HeadlessDedicatedServerRunner failed to bind UDP port.";
                    return false;
                }

                NetworkEndpoint serverEp = NetworkEndpoint.LocalhostIPv4(runner.BoundPort);
                for (int i = 0; i < safeCount; i++)
                {
                    var cli = NetworkClientSession.CreateUdpClient("dedi-cli-" + i, "Oyuncu_" + i);
                    cli.BeginConnect(in serverEp);
                    clients.Add(cli);
                }

                int connectedCount = 0;
                for (int tick = 0; tick < 240; tick++)
                {
                    runner.StepSingleTick(FixedNetworkStepSeconds, parallelZonePass: false);
                    connectedCount = 0;
                    for (int i = 0; i < clients.Count; i++)
                    {
                        clients[i].StepClientTick(FixedNetworkStepSeconds);
                        if (clients[i].State == ClientConnectionState.Connected)
                        {
                            connectedCount++;
                        }
                    }

                    if (connectedCount == safeCount)
                    {
                        break;
                    }
                    Thread.Sleep(1);
                }

                for (int tick = 0; tick < 15; tick++)
                {
                    for (int i = 0; i < clients.Count; i++)
                    {
                        clients[i].SubmitInputCommand60Hz(0.8f, (i & 1) == 0 ? 0.25f : -0.25f, i * 45f, 0f);
                    }
                    runner.StepSingleTick(FixedNetworkStepSeconds, parallelZonePass: false);
                    for (int i = 0; i < clients.Count; i++)
                    {
                        clients[i].StepClientTick(FixedNetworkStepSeconds);
                    }
                    Thread.Sleep(1);
                }

                probe = new ServerBrowserQueryProbe();
                probe.SendPing(in serverEp);
                bool pongOk = false;
                ushort pongPlayers = 0;
                for (int i = 0; i < 30; i++)
                {
                    runner.StepSingleTick(FixedNetworkStepSeconds, parallelZonePass: false);
                    if (probe.TryPollPong(out ServerBrowserPongInfo pong))
                    {
                        pongOk = true;
                        pongPlayers = pong.CurrentPlayers;
                        break;
                    }
                    Thread.Sleep(1);
                }

                int activeOnline = runner.ServerSession.ActiveOnlinePlayerCount;
                bool ok = connectedCount == safeCount && activeOnline == safeCount && pongOk && pongPlayers == safeCount;

                summary = string.Format(
                    CultureInfo.InvariantCulture,
                    "{0}: Dedicated UDP port={1} connected={2}/{3} serverOnline={4} scPongPlayers={5} peakTickMs={6:0.000}",
                    ok ? "PASS" : "FAIL",
                    runner.BoundPort,
                    connectedCount,
                    safeCount,
                    activeOnline,
                    pongPlayers,
                    runner.PeakTickDurationMs);

                Debug.Log("[NET-DEDI-TEST] " + summary);
                return ok;
            }
            finally
            {
                probe?.Dispose();
                for (int i = 0; i < clients.Count; i++)
                {
                    clients[i].SendCleanLogout();
                    clients[i].Dispose();
                }
                if (runner != null)
                {
                    runner.Stop("PlayMode dedicated test done.");
                    runner.Dispose();
                }
            }
        }

        private static float NormalizeSignedPitch(float eulerX)
        {
            return eulerX > 180f ? eulerX - 360f : eulerX;
        }

        private static string SanitizeDirectoryToken(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                return "default_dedicated";
            }

            char[] chars = raw.Trim().ToCharArray();
            for (int i = 0; i < chars.Length; i++)
            {
                char c = chars[i];
                bool valid = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '_' || c == '-';
                if (!valid)
                {
                    chars[i] = '_';
                }
            }
            return new string(chars);
        }

        private void StepRealismCraftRudpSyncHooks(float dt)
        {
            _realismRudpSync.AdvanceClock(dt);
            if (_playController == null) return;

            bool isAuthoritativeHost = (_listenServerSession != null && _listenServerSession.Transport.IsBound) ||
                                       (_dedicatedRunner != null && _dedicatedRunner.IsRunning);
            if (!isAuthoritativeHost) return;

            Stage1TimberSiteRigController? rig = _playController.TimberSiteRigCtrl;
            if (rig == null) return;

            ReadOnlySpan<SiteMaterialPileRecord> piles = rig.StationsAndPiles.SitePilesSpan;
            for (int i = 0; i < piles.Length; i++)
            {
                ref readonly SiteMaterialPileRecord pile = ref piles[i];
                if (!pile.IsActive) continue;
                var delta = new SitePalletAndCeramicDeltaPacket(
                    SiteCeramicDeltaKind.PalletStock,
                    pile.MaterialId,
                    (ushort)i,
                    pile.Id,
                    pile.CurrentCount,
                    pile.MaxCapacity,
                    0f,
                    0f);
                _realismRudpSync.TryEmitLowFreqSiteOrCeramicDelta(in delta, _realismSyncPacketScratch, out _);
            }
        }
    }
#endif
}
