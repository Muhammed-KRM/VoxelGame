#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Stratocraft.UI.Config;

namespace Stratocraft.UI.Persistence
{
    [Serializable]
    public sealed class DedicatedLauncherConfig
    {
        public string ServerName = "Stratocraft Dedicated Sunucusu";
        public string Region = "TR-ME";
        public string SaveDirectoryRelative = "./saves/dedicated_world";
        public int WorldSeed = 14532026;
        public int NetcodePort = 7777;
        public int VoxelStreamPort = 7778;
        public int MaxPlayers = 64;
        public int MaxGameRamMb = 2400;
        public int MaxTextureVramMb = 16;
        public int ActiveChunkRadiusXz = 6;
        public string ServerPassword = string.Empty;
        public string AdminApiKey = string.Empty;
        public string ContractSigningSecret = string.Empty;
        public string LogLevel = "Information";
        public bool EnablePublicListing = true;
        public bool EnableLanBroadcast = true;
        public WorldRulesConfig WorldRules = new WorldRulesConfig();

        public void ClampAndValidate()
        {
            if (string.IsNullOrWhiteSpace(ServerName))
            {
                ServerName = "Stratocraft Dedicated Sunucusu";
            }
            else
            {
                ServerName = ServerName.Trim();
                if (ServerName.Length > 64) ServerName = ServerName.Substring(0, 64);
            }

            if (string.IsNullOrWhiteSpace(Region))
            {
                Region = "TR-ME";
            }

            if (string.IsNullOrWhiteSpace(SaveDirectoryRelative) || Path.IsPathRooted(SaveDirectoryRelative))
            {
                SaveDirectoryRelative = "./saves/dedicated_world";
            }

            NetcodePort = Math.Clamp(NetcodePort, 1024, 65535);
            VoxelStreamPort = Math.Clamp(VoxelStreamPort, 1024, 65535);
            if (VoxelStreamPort == NetcodePort)
            {
                VoxelStreamPort = NetcodePort < 65535 ? NetcodePort + 1 : NetcodePort - 1;
            }

            MaxPlayers = Math.Clamp(MaxPlayers, 2, 1000);
            MaxGameRamMb = Math.Clamp(MaxGameRamMb, 512, 2499);
            MaxTextureVramMb = Math.Clamp(MaxTextureVramMb, 4, 16);
            ActiveChunkRadiusXz = Math.Clamp(ActiveChunkRadiusXz, 4, 14);
            ServerPassword ??= string.Empty;
            AdminApiKey ??= string.Empty;
            ContractSigningSecret ??= string.Empty;
            if (string.IsNullOrWhiteSpace(LogLevel))
            {
                LogLevel = "Information";
            }

            WorldRules ??= new WorldRulesConfig();
            WorldRules.WorldSeed = WorldSeed;
            WorldRules.ClampAndValidate();
        }

        public DedicatedLauncherConfig Clone()
        {
            return new DedicatedLauncherConfig
            {
                ServerName = ServerName,
                Region = Region,
                SaveDirectoryRelative = SaveDirectoryRelative,
                WorldSeed = WorldSeed,
                NetcodePort = NetcodePort,
                VoxelStreamPort = VoxelStreamPort,
                MaxPlayers = MaxPlayers,
                MaxGameRamMb = MaxGameRamMb,
                MaxTextureVramMb = MaxTextureVramMb,
                ActiveChunkRadiusXz = ActiveChunkRadiusXz,
                ServerPassword = ServerPassword,
                AdminApiKey = AdminApiKey,
                ContractSigningSecret = ContractSigningSecret,
                LogLevel = LogLevel,
                EnablePublicListing = EnablePublicListing,
                EnableLanBroadcast = EnableLanBroadcast,
                WorldRules = WorldRules.Clone()
            };
        }
    }

    public sealed class DedicatedExportBundle
    {
        public string CliPreview { get; }
        public string ServerConfigJson { get; }
        public string DotEnvContent { get; }
        public string PowerShellLauncherAscii { get; }
        public string BashLauncherAscii { get; }

        public DedicatedExportBundle(
            string cliPreview,
            string serverConfigJson,
            string dotEnvContent,
            string powerShellLauncherAscii,
            string bashLauncherAscii)
        {
            CliPreview = cliPreview;
            ServerConfigJson = serverConfigJson;
            DotEnvContent = dotEnvContent;
            PowerShellLauncherAscii = powerShellLauncherAscii;
            BashLauncherAscii = bashLauncherAscii;
        }
    }

    /// <summary>
    /// Dedicated Sunucu Sihirbazi icin ServerConfig.json + .env + saf ASCII start-dedicated.ps1/.sh disa aktarici.
    /// EnvLoader.cs ve GameRuntimeOptions.cs anahtarlariyla %100 uyumludur; sabit mutlak yol kullanmaz.
    /// </summary>
    public static class DedicatedServerPackageExporter
    {
        private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

        public static string BuildCliArguments(DedicatedLauncherConfig config)
        {
            config.ClampAndValidate();
            return string.Format(
                CultureInfo.InvariantCulture,
                "-dedicatedServer -batchmode -nographics -config ./ServerConfig.json -world {0} -port {1} -voxelPort {2} -maxPlayers {3}",
                config.SaveDirectoryRelative,
                config.NetcodePort,
                config.VoxelStreamPort,
                config.MaxPlayers);
        }

        public static DedicatedExportBundle BuildBundle(DedicatedLauncherConfig config)
        {
            if (config == null)
            {
                throw new ArgumentNullException(nameof(config));
            }

            config.ClampAndValidate();

            string cli = BuildCliArguments(config);
            string serverConfigJson = BuildServerConfigJson(config);
            string dotEnv = BuildDotEnvContent(config);
            string ps1 = BuildPowerShellLauncherAscii(config);
            string sh = BuildBashLauncherAscii(config);

            return new DedicatedExportBundle(cli, serverConfigJson, dotEnv, ps1, sh);
        }

        public static void ExportToDirectory(DedicatedLauncherConfig config, string targetDirectory)
        {
            if (string.IsNullOrWhiteSpace(targetDirectory))
            {
                throw new ArgumentException("Hedef dizin bos olamaz.", nameof(targetDirectory));
            }

            Directory.CreateDirectory(targetDirectory);
            DedicatedExportBundle bundle = BuildBundle(config);

            File.WriteAllText(Path.Combine(targetDirectory, "ServerConfig.json"), bundle.ServerConfigJson, Utf8NoBom);
            File.WriteAllText(Path.Combine(targetDirectory, ".env"), bundle.DotEnvContent, Utf8NoBom);
            File.WriteAllText(Path.Combine(targetDirectory, "start-dedicated.ps1"), bundle.PowerShellLauncherAscii, Encoding.ASCII);
            File.WriteAllText(Path.Combine(targetDirectory, "start-dedicated.sh"), bundle.BashLauncherAscii, Encoding.ASCII);
        }

        private static string BuildServerConfigJson(DedicatedLauncherConfig config)
        {
            var root = new Dictionary<string, object?>
            {
                ["schemaVersion"] = 1,
                ["serverMode"] = "DedicatedServer",
                ["serverName"] = config.ServerName,
                ["region"] = config.Region,
                ["worldSeed"] = config.WorldSeed,
                ["saveDirectory"] = config.SaveDirectoryRelative,
                ["netcodePort"] = config.NetcodePort,
                ["voxelStreamPort"] = config.VoxelStreamPort,
                ["maxPlayers"] = config.MaxPlayers,
                ["maxGameRamMb"] = config.MaxGameRamMb,
                ["maxTextureVramMb"] = config.MaxTextureVramMb,
                ["activeChunkRadiusXz"] = config.ActiveChunkRadiusXz,
                ["requiresPassword"] = !string.IsNullOrEmpty(config.ServerPassword),
                ["enablePublicListing"] = config.EnablePublicListing,
                ["enableLanBroadcast"] = config.EnableLanBroadcast,
                ["rulesHash32"] = config.WorldRules.ComputeDeterministicRulesHash32(),
                ["rulesSummary"] = config.WorldRules.BuildShortSummaryBadges()
            };

            return StratocraftMiniJson.Serialize(root, indented: true);
        }

        private static string BuildDotEnvContent(DedicatedLauncherConfig config)
        {
            var sb = new StringBuilder(512);
            sb.AppendLine("# Stratocraft Dedicated Server Configuration (EnvLoader compatible)");
            sb.AppendLine("STRATOCRAFT_ENV=Production");
            sb.Append("STRATOCRAFT_WORLD_SEED=").AppendLine(config.WorldSeed.ToString(CultureInfo.InvariantCulture));
            sb.Append("STRATOCRAFT_SAVE_DIR=").AppendLine(config.SaveDirectoryRelative);
            sb.Append("STRATOCRAFT_LOG_LEVEL=").AppendLine(config.LogLevel);
            sb.AppendLine("SERVER_MODE=DedicatedServer");
            sb.Append("SERVER_PORT_NETCODE=").AppendLine(config.NetcodePort.ToString(CultureInfo.InvariantCulture));
            sb.Append("SERVER_PORT_VOXEL_STREAM=").AppendLine(config.VoxelStreamPort.ToString(CultureInfo.InvariantCulture));
            sb.Append("SERVER_MAX_PLAYERS=").AppendLine(config.MaxPlayers.ToString(CultureInfo.InvariantCulture));
            sb.Append("SERVER_ADMIN_API_KEY=").AppendLine(config.AdminApiKey);
            sb.Append("CONTRACT_SIGNING_SECRET=").AppendLine(config.ContractSigningSecret);
            sb.Append("MAX_GAME_RAM_MB=").AppendLine(config.MaxGameRamMb.ToString(CultureInfo.InvariantCulture));
            sb.Append("MAX_TEXTURE_VRAM_MB=").AppendLine(config.MaxTextureVramMb.ToString(CultureInfo.InvariantCulture));
            sb.Append("ACTIVE_CHUNK_RADIUS_XZ=").AppendLine(config.ActiveChunkRadiusXz.ToString(CultureInfo.InvariantCulture));
            sb.Append("SINGLEPLAYER_DUNGEON_HP_CAP=").AppendLine(config.WorldRules.SingleplayerDungeonBossHpCap.ToString("0.##", CultureInfo.InvariantCulture));
            return sb.ToString();
        }

        private static string BuildPowerShellLauncherAscii(DedicatedLauncherConfig config)
        {
            var sb = new StringBuilder(512);
            sb.AppendLine("# Stratocraft Headless Dedicated Server Launcher (Pure ASCII, Portable)");
            sb.AppendLine("$ErrorActionPreference = 'Stop'");
            sb.AppendLine("$RootDir = $PSScriptRoot");
            sb.AppendLine("$ExePath = Join-Path $RootDir 'Stratocraft.exe'");
            sb.AppendLine("$ConfigPath = Join-Path $RootDir 'ServerConfig.json'");
            sb.Append("Write-Host \"[Stratocraft] Starting Dedicated Server on UDP ");
            sb.Append(config.NetcodePort.ToString(CultureInfo.InvariantCulture));
            sb.Append('/');
            sb.Append(config.VoxelStreamPort.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("...\"");
            sb.AppendLine("$ArgsList = @(");
            sb.AppendLine("    '-dedicatedServer',");
            sb.AppendLine("    '-batchmode',");
            sb.AppendLine("    '-nographics',");
            sb.AppendLine("    '-config', $ConfigPath,");
            sb.Append("    '-world', '").Append(EscapeSingleQuotesAscii(config.SaveDirectoryRelative)).AppendLine("',");
            sb.Append("    '-port', '").Append(config.NetcodePort.ToString(CultureInfo.InvariantCulture)).AppendLine("',");
            sb.Append("    '-voxelPort', '").Append(config.VoxelStreamPort.ToString(CultureInfo.InvariantCulture)).AppendLine("',");
            sb.Append("    '-maxPlayers', '").Append(config.MaxPlayers.ToString(CultureInfo.InvariantCulture)).AppendLine("'");
            sb.AppendLine(")");
            sb.AppendLine("& $ExePath @ArgsList");
            return sb.ToString();
        }

        private static string BuildBashLauncherAscii(DedicatedLauncherConfig config)
        {
            var sb = new StringBuilder(384);
            sb.AppendLine("#!/usr/bin/env bash");
            sb.AppendLine("set -euo pipefail");
            sb.AppendLine("SCRIPT_DIR=\"$(cd \"$(dirname \"${BASH_SOURCE[0]}\")\" && pwd)\"");
            sb.Append("exec \"$SCRIPT_DIR/Stratocraft.x86_64\" -dedicatedServer -batchmode -nographics -config \"$SCRIPT_DIR/ServerConfig.json\" -world \"");
            sb.Append(EscapeSingleQuotesAscii(config.SaveDirectoryRelative));
            sb.Append("\" -port ").Append(config.NetcodePort.ToString(CultureInfo.InvariantCulture));
            sb.Append(" -voxelPort ").Append(config.VoxelStreamPort.ToString(CultureInfo.InvariantCulture));
            sb.Append(" -maxPlayers ").AppendLine(config.MaxPlayers.ToString(CultureInfo.InvariantCulture));
            return sb.ToString();
        }

        private static string EscapeSingleQuotesAscii(string input)
        {
            var sb = new StringBuilder(input.Length);
            for (int i = 0; i < input.Length; i++)
            {
                char c = input[i];
                if (c < 0x20 || c > 0x7E)
                {
                    sb.Append('_');
                }
                else if (c == '\'')
                {
                    sb.Append("''");
                }
                else
                {
                    sb.Append(c);
                }
            }

            return sb.ToString();
        }
    }
}
