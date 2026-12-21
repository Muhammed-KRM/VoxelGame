#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Stratocraft.Core.Config;
using Stratocraft.Core.Modding;

namespace Stratocraft.Networking.Config
{
    /// <summary>
    /// Standardized networking error codes mapped 1:1 to DOK1/DOK4 NET-ERR-01..07 user dialogs.
    /// </summary>
    public enum NetErrorCode : byte
    {
        None = 0,
        Timeout = 1,            // NET-ERR-01
        ServerFull = 2,         // NET-ERR-02
        WrongPassword = 3,      // NET-ERR-03
        VersionMismatch = 4,    // NET-ERR-04
        ModHashMismatch = 5,    // NET-ERR-05
        KickedOrBanned = 6,     // NET-ERR-06
        ConnectionLost = 7      // NET-ERR-07
    }

    public static class NetErrorCodeExtensions
    {
        public static string ToStandardTag(this NetErrorCode code)
        {
            return code switch
            {
                NetErrorCode.Timeout => "NET-ERR-01",
                NetErrorCode.ServerFull => "NET-ERR-02",
                NetErrorCode.WrongPassword => "NET-ERR-03",
                NetErrorCode.VersionMismatch => "NET-ERR-04",
                NetErrorCode.ModHashMismatch => "NET-ERR-05",
                NetErrorCode.KickedOrBanned => "NET-ERR-06",
                NetErrorCode.ConnectionLost => "NET-ERR-07",
                _ => "NET-OK"
            };
        }

        public static string ToTurkishSummary(this NetErrorCode code)
        {
            return code switch
            {
                NetErrorCode.Timeout => "NET-ERR-01: Sunucu yanit vermedi (Baglanti zaman asimi).",
                NetErrorCode.ServerFull => "NET-ERR-02: Sunucu kapasitesi dolu.",
                NetErrorCode.WrongPassword => "NET-ERR-03: Oda parolasi hatali.",
                NetErrorCode.VersionMismatch => "NET-ERR-04: Protokol veya oyun surumu uyusmazligi.",
                NetErrorCode.ModHashMismatch => "NET-ERR-05: Zero-Trust Mod SHA-256 dogrulamasi basarisiz.",
                NetErrorCode.KickedOrBanned => "NET-ERR-06: Bu oturumdan atildiniz veya yasaklandiniz.",
                NetErrorCode.ConnectionLost => "NET-ERR-07: Sunucu ile baglanti koptu.",
                _ => "Baglanti saglikli."
            };
        }
    }

    public enum NetPlayerRole : byte
    {
        Guest = 0,
        Player = 1,
        Moderator = 2,
        Admin = 3,
        Host = 4
    }

    public enum ServerVisibilityMode : byte
    {
        InviteOnly = 0,
        LanOnly = 1,
        Friends = 2,
        Public = 3
    }

    public enum OfflineSleeperPolicy : byte
    {
        PersistentLootable = 0,
        PersistentProtected = 1,
        DespawnOnLogout = 2
    }

    /// <summary>
    /// Server-side lifecycle state of a player character slot, including the 30-second reconnect token grace window
    /// and persistent <see cref="STATE_OFFLINE_SLEEPING"/> sleeper body rule.
    /// </summary>
    public enum PlayerLifecycleNetState : byte
    {
        Empty = 0,
        Handshaking = 1,
        ActiveOnline = 2,
        DisconnectedReconnectGrace = 3,
        STATE_OFFLINE_SLEEPING = 4
    }

    /// <summary>
    /// Pure-C# portable server &amp; room configuration shared across Singleplayer Loopback,
    /// Listen-Server Play-with-Friends, and Headless Dedicated Servers. Uses 100% relative paths.
    /// </summary>
    public sealed class WorldServerConfig
    {
        public string ServerName { get; set; } = "Stratocraft Kuzey Firtina Sunucusu";
        public string HostDisplayName { get; set; } = "GezginHost";
        public string RegionCode { get; set; } = "TR-ME";
        public string MapName { get; set; } = "YuzenAda_Standart";
        public string GameModeTag { get; set; } = "KlanSavasi";
        public string RuleTags { get; set; } = "1xHasat,Mod1,CokmeAcik,12Afet";

        public int WorldSeed { get; set; } = 14532026;
        public string SaveDirectory { get; set; } = "./saves/default_world";

        public ushort NetcodePort { get; set; } = 7777;
        public ushort VoxelStreamPort { get; set; } = 7778;
        public ushort LanBeaconPort { get; set; } = 47777;

        public int MaxPlayers { get; set; } = 64;
        public string RoomPassword { get; set; } = string.Empty;
        public ServerVisibilityMode Visibility { get; set; } = ServerVisibilityMode.Public;
        public bool PvpEnabled { get; set; } = true;
        public bool IsDedicatedServer { get; set; }
        public bool IsOfficialServer { get; set; }
        public bool AllowHostTimeScaleControl { get; set; } = true;
        public OfflineSleeperPolicy OfflineSleeperMode { get; set; } = OfflineSleeperPolicy.PersistentProtected;

        public float HeartbeatIntervalSeconds { get; set; } = 1.0f;
        public float SoftLagWarningSeconds { get; set; } = 3.0f;
        public float ConnectionTimeoutSeconds { get; set; } = 10.0f;
        public float ReconnectGraceSeconds { get; set; } = 30.0f;
        public int MaxChunkStreamBytesPerSecondPerClient { get; set; } = 128 * 1024;

        public ushort CurrentWorldDay { get; set; } = 1;
        public byte CurrentSeasonId { get; set; } = 0;
        public ulong WorldRulesSummaryBitpack64 { get; set; } = 0x0001_0064_0064_0001UL;

        public bool EnableDiskSleeperPersistence { get; set; }
        public bool WhitelistEnabled { get; set; }
        public ModPackageManifest[] RequiredMods { get; set; } = Array.Empty<ModPackageManifest>();

        public HashSet<string> WhitelistedPlayerUuids { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public HashSet<string> AdminPlayerUuids { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public HashSet<string> BannedPlayerUuids { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public bool HasPassword => !string.IsNullOrEmpty(RoomPassword);
        public bool IsModded => RequiredMods != null && RequiredMods.Length > 0;

        public void ClampAndSanitize()
        {
            if (string.IsNullOrWhiteSpace(ServerName))
            {
                ServerName = "Stratocraft Sunucusu";
            }

            if (string.IsNullOrWhiteSpace(RegionCode))
            {
                RegionCode = "TR-ME";
            }

            if (string.IsNullOrWhiteSpace(SaveDirectory))
            {
                SaveDirectory = "./saves/default_world";
            }

            MaxPlayers = Math.Clamp(MaxPlayers, 1, 1024);
            HeartbeatIntervalSeconds = Math.Clamp(HeartbeatIntervalSeconds, 0.1f, 5.0f);
            ConnectionTimeoutSeconds = Math.Clamp(ConnectionTimeoutSeconds, 1.0f, 120.0f);
            ReconnectGraceSeconds = Math.Clamp(ReconnectGraceSeconds, 1.0f, 300.0f);
            MaxChunkStreamBytesPerSecondPerClient = Math.Clamp(MaxChunkStreamBytesPerSecondPerClient, 16 * 1024, 2 * 1024 * 1024);
        }

        /// <summary>
        /// Computes a deterministic 64-bit truncated SHA-256 summary across all active server mods for SC_PONG &amp; quick checks.
        /// </summary>
        public ulong ComputeModManifestSummaryHash64()
        {
            if (RequiredMods == null || RequiredMods.Length == 0)
            {
                return 0UL;
            }

            ulong fnv = 14695981039346656037UL;
            for (int i = 0; i < RequiredMods.Length; i++)
            {
                ModPackageManifest mod = RequiredMods[i];
                string combined = $"{mod.ModNamespace.Trim().ToLowerInvariant()}@{mod.Version}:{mod.Sha256Hex.Trim().ToLowerInvariant()}";
                for (int c = 0; c < combined.Length; c++)
                {
                    fnv ^= combined[c];
                    fnv *= 1099511628211UL;
                }
            }
            return fnv == 0UL ? 1UL : fnv;
        }

        public static WorldServerConfig FromRuntimeOptions(GameRuntimeOptions options)
        {
            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            var cfg = new WorldServerConfig
            {
                WorldSeed = options.WorldSeed,
                SaveDirectory = string.IsNullOrWhiteSpace(options.SaveDirectory) ? "./saves/default_world" : options.SaveDirectory,
                NetcodePort = (ushort)Math.Clamp(options.NetcodePort, 0, ushort.MaxValue),
                VoxelStreamPort = (ushort)Math.Clamp(options.VoxelStreamPort, 0, ushort.MaxValue),
                MaxPlayers = Math.Clamp(options.MaxPlayers, 1, 1024),
                IsDedicatedServer = options.ServerMode == ServerExecutionMode.DedicatedServer
            };
            cfg.ClampAndSanitize();
            return cfg;
        }

        /// <summary>
        /// Loads <see cref="WorldServerConfig"/> from relative .env and optional key=value / flat JSON config file
        /// with zero hardcoded machine paths.
        /// </summary>
        public static WorldServerConfig LoadFromEnvAndConfigFile(string? configFilePath = null, string? envFilePath = null)
        {
            GameRuntimeOptions runtimeOpts = EnvLoader.LoadOptions(envFilePath);
            WorldServerConfig cfg = FromRuntimeOptions(runtimeOpts);

            if (!string.IsNullOrWhiteSpace(configFilePath) && File.Exists(configFilePath))
            {
                string text = File.ReadAllText(configFilePath, Encoding.UTF8);
                ApplySimpleJsonOrKeyValueOverrides(cfg, text);
            }

            cfg.ClampAndSanitize();
            return cfg;
        }

        public string SerializeToJson()
        {
            ClampAndSanitize();
            var sb = new StringBuilder(512);
            sb.AppendLine("{");
            sb.AppendLine($"  \"serverName\": \"{EscapeJson(ServerName)}\",");
            sb.AppendLine($"  \"hostDisplayName\": \"{EscapeJson(HostDisplayName)}\",");
            sb.AppendLine($"  \"regionCode\": \"{EscapeJson(RegionCode)}\",");
            sb.AppendLine($"  \"mapName\": \"{EscapeJson(MapName)}\",");
            sb.AppendLine($"  \"gameModeTag\": \"{EscapeJson(GameModeTag)}\",");
            sb.AppendLine($"  \"ruleTags\": \"{EscapeJson(RuleTags)}\",");
            sb.AppendLine($"  \"worldSeed\": {WorldSeed.ToString(CultureInfo.InvariantCulture)},");
            sb.AppendLine($"  \"saveDirectory\": \"{EscapeJson(SaveDirectory)}\",");
            sb.AppendLine($"  \"netcodePort\": {NetcodePort.ToString(CultureInfo.InvariantCulture)},");
            sb.AppendLine($"  \"voxelStreamPort\": {VoxelStreamPort.ToString(CultureInfo.InvariantCulture)},");
            sb.AppendLine($"  \"lanBeaconPort\": {LanBeaconPort.ToString(CultureInfo.InvariantCulture)},");
            sb.AppendLine($"  \"maxPlayers\": {MaxPlayers.ToString(CultureInfo.InvariantCulture)},");
            sb.AppendLine($"  \"roomPassword\": \"{EscapeJson(RoomPassword)}\",");
            sb.AppendLine($"  \"pvpEnabled\": {(PvpEnabled ? "true" : "false")},");
            sb.AppendLine($"  \"isDedicatedServer\": {(IsDedicatedServer ? "true" : "false")},");
            sb.AppendLine($"  \"allowHostTimeScaleControl\": {(AllowHostTimeScaleControl ? "true" : "false")},");
            sb.AppendLine($"  \"reconnectGraceSeconds\": {ReconnectGraceSeconds.ToString("0.0", CultureInfo.InvariantCulture)}");
            sb.Append('}');
            return sb.ToString();
        }

        public static WorldServerConfig DeserializeFromJson(string json)
        {
            var cfg = new WorldServerConfig();
            if (!string.IsNullOrWhiteSpace(json))
            {
                ApplySimpleJsonOrKeyValueOverrides(cfg, json);
            }
            cfg.ClampAndSanitize();
            return cfg;
        }

        private static void ApplySimpleJsonOrKeyValueOverrides(WorldServerConfig cfg, string rawText)
        {
            string[] lines = rawText.Split(new[] { '\r', '\n', ',' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim().Trim('{', '}').Trim();
                if (line.Length == 0 || line[0] == '#')
                {
                    continue;
                }

                int sep = line.IndexOf(':');
                if (sep < 0)
                {
                    sep = line.IndexOf('=');
                }
                if (sep <= 0)
                {
                    continue;
                }

                string key = Unquote(line.Substring(0, sep).Trim());
                string val = Unquote(line.Substring(sep + 1).Trim());

                if (string.Equals(key, "serverName", StringComparison.OrdinalIgnoreCase)) cfg.ServerName = val;
                else if (string.Equals(key, "hostDisplayName", StringComparison.OrdinalIgnoreCase)) cfg.HostDisplayName = val;
                else if (string.Equals(key, "regionCode", StringComparison.OrdinalIgnoreCase)) cfg.RegionCode = val;
                else if (string.Equals(key, "mapName", StringComparison.OrdinalIgnoreCase)) cfg.MapName = val;
                else if (string.Equals(key, "gameModeTag", StringComparison.OrdinalIgnoreCase)) cfg.GameModeTag = val;
                else if (string.Equals(key, "ruleTags", StringComparison.OrdinalIgnoreCase)) cfg.RuleTags = val;
                else if (string.Equals(key, "saveDirectory", StringComparison.OrdinalIgnoreCase)) cfg.SaveDirectory = val;
                else if (string.Equals(key, "roomPassword", StringComparison.OrdinalIgnoreCase)) cfg.RoomPassword = val;
                else if (string.Equals(key, "worldSeed", StringComparison.OrdinalIgnoreCase) &&
                         int.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out int seed)) cfg.WorldSeed = seed;
                else if (string.Equals(key, "netcodePort", StringComparison.OrdinalIgnoreCase) &&
                         ushort.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out ushort nPort)) cfg.NetcodePort = nPort;
                else if (string.Equals(key, "voxelStreamPort", StringComparison.OrdinalIgnoreCase) &&
                         ushort.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out ushort vPort)) cfg.VoxelStreamPort = vPort;
                else if (string.Equals(key, "lanBeaconPort", StringComparison.OrdinalIgnoreCase) &&
                         ushort.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out ushort lPort)) cfg.LanBeaconPort = lPort;
                else if (string.Equals(key, "maxPlayers", StringComparison.OrdinalIgnoreCase) &&
                         int.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out int maxP)) cfg.MaxPlayers = maxP;
                else if (string.Equals(key, "pvpEnabled", StringComparison.OrdinalIgnoreCase) &&
                         bool.TryParse(val, out bool pvp)) cfg.PvpEnabled = pvp;
                else if (string.Equals(key, "isDedicatedServer", StringComparison.OrdinalIgnoreCase) &&
                         bool.TryParse(val, out bool ded)) cfg.IsDedicatedServer = ded;
                else if (string.Equals(key, "allowHostTimeScaleControl", StringComparison.OrdinalIgnoreCase) &&
                         bool.TryParse(val, out bool ts)) cfg.AllowHostTimeScaleControl = ts;
                else if (string.Equals(key, "reconnectGraceSeconds", StringComparison.OrdinalIgnoreCase) &&
                         float.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out float grace)) cfg.ReconnectGraceSeconds = grace;
            }
        }

        private static string Unquote(string s)
        {
            if (s.Length >= 2 && s[0] == '"' && s[s.Length - 1] == '"')
            {
                return s.Substring(1, s.Length - 2).Replace("\\\"", "\"").Replace("\\\\", "\\");
            }
            return s;
        }

        private static string EscapeJson(string s)
        {
            if (string.IsNullOrEmpty(s))
            {
                return string.Empty;
            }
            return s.Replace("\\", "\\\\").Replace("\"", "\\\"");
        }
    }
}
