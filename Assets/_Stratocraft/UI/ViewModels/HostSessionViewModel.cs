#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Stratocraft.Networking;
using Stratocraft.UI.Config;
using Stratocraft.UI.Persistence;

namespace Stratocraft.UI.ViewModels
{
    public enum RoomVisibilityMode : byte
    {
        LanOnly = 0,
        InviteCodePrivate = 1,
        FriendsOnly = 2,
        PublicList = 3
    }

    public enum SessionPlayerRole : byte
    {
        Player = 0,
        Moderator = 1,
        Admin = 2,
        Host = 3
    }

    public sealed class ConnectedPlayerRosterEntry
    {
        public string PlayerUuid { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public int PingMs { get; set; }
        public float PacketLossPercent { get; set; }
        public string ActiveZoneLabel { get; set; } = "Zone 0,0";
        public SessionPlayerRole Role { get; set; } = SessionPlayerRole.Player;
    }

    public sealed class LanDiscoveredRoomEntry
    {
        public string RoomName { get; set; } = string.Empty;
        public string HostName { get; set; } = string.Empty;
        public string IpAddress { get; set; } = "127.0.0.1";
        public int Port { get; set; } = 7777;
        public int CurrentPlayers { get; set; } = 1;
        public int MaxPlayers { get; set; } = 8;
        public int PingMs { get; set; } = 1;
        public bool HasPassword { get; set; }
        public bool VersionCompatible { get; set; } = true;
        public uint RulesHash32 { get; set; }
    }

    /// <summary>
    /// Arkadaslarla Oyna (Listen-Server Host/Join), STRT-XXXX-XXXX davet kodu, LAN listesi ve Host yetki paneli ViewModel'i.
    /// </summary>
    public sealed class HostSessionViewModel
    {
        private const string CrockfordAlphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";

        public string RoomName { get; set; } = "GezginUsta'nın Adası";
        public RoomVisibilityMode Visibility { get; set; } = RoomVisibilityMode.InviteCodePrivate;
        public string Password { get; set; } = string.Empty;
        public int MaxPlayers { get; set; } = 8;
        public int NetcodePort { get; set; } = 7777;
        public int VoxelStreamPort { get; set; } = 7778;
        public string HostAdvertisedIpv4 { get; set; } = "127.0.0.1";
        public ushort SessionSalt { get; private set; } = 0x4A29;
        public string CurrentInviteCode { get; private set; } = string.Empty;
        public bool WhitelistEnabled { get; set; }

        public WorldSlotEntry? SelectedWorldSlot { get; set; }
        public List<string> AdminUuids { get; } = new List<string>();
        public List<string> BannedUuids { get; } = new List<string>();
        public List<ConnectedPlayerRosterEntry> ConnectedPlayers { get; } = new List<ConnectedPlayerRosterEntry>();
        public List<LanDiscoveredRoomEntry> LanRooms { get; } = new List<LanDiscoveredRoomEntry>();

        public bool HasHighPlayerCountHardwareWarning => MaxPlayers > 16;

        public HostSessionViewModel(string? hostDisplayName = null)
        {
            if (!string.IsNullOrWhiteSpace(hostDisplayName))
            {
                RoomName = hostDisplayName!.Trim() + "'nın Adası";
            }

            RegenerateInviteCode();
        }

        public void ClampAndValidate()
        {
            if (string.IsNullOrWhiteSpace(RoomName))
            {
                RoomName = "Stratocraft Odası";
            }
            else
            {
                RoomName = RoomName.Trim();
                if (RoomName.Length > 48) RoomName = RoomName.Substring(0, 48);
            }

            Password ??= string.Empty;
            if (Password.Length > 32)
            {
                Password = Password.Substring(0, 32);
            }

            MaxPlayers = Math.Clamp(MaxPlayers, 2, 32);
            NetcodePort = Math.Clamp(NetcodePort, 1024, 65535);
            VoxelStreamPort = Math.Clamp(VoxelStreamPort, 1024, 65535);
            if (VoxelStreamPort == NetcodePort)
            {
                VoxelStreamPort = NetcodePort < 65535 ? NetcodePort + 1 : NetcodePort - 1;
            }
        }

        public string RegenerateInviteCode()
        {
            ClampAndValidate();
            SessionSalt = (ushort)((DateTime.UtcNow.Ticks ^ Environment.TickCount) & 0xFFFF);
            CurrentInviteCode = EncodeInviteCode(HostAdvertisedIpv4, NetcodePort, SessionSalt);
            return CurrentInviteCode;
        }

        public HostSessionRequest BuildHostRequest()
        {
            ClampAndValidate();
            if (string.IsNullOrWhiteSpace(CurrentInviteCode))
            {
                RegenerateInviteCode();
            }

            var req = new HostSessionRequest
            {
                WorldId = SelectedWorldSlot != null ? SelectedWorldSlot.Metadata.WorldId : string.Empty,
                WorldDirectoryPath = SelectedWorldSlot != null ? SelectedWorldSlot.WorldDirectoryPath : "./saves/listen_world",
                RoomName = RoomName,
                Password = Password,
                Visibility = Visibility,
                MaxPlayers = MaxPlayers,
                NetcodePort = NetcodePort,
                VoxelStreamPort = VoxelStreamPort,
                InviteCode = CurrentInviteCode,
                WorldRules = SelectedWorldSlot != null ? SelectedWorldSlot.Rules.Clone() : new WorldRulesConfig()
            };

            for (int i = 0; i < AdminUuids.Count; i++)
            {
                req.AdminUuids.Add(AdminUuids[i]);
            }

            return req;
        }

        public bool AddAdminUuid(string uuid)
        {
            if (string.IsNullOrWhiteSpace(uuid))
            {
                return false;
            }

            string clean = uuid.Trim();
            for (int i = 0; i < AdminUuids.Count; i++)
            {
                if (string.Equals(AdminUuids[i], clean, StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }
            }

            AdminUuids.Add(clean);
            return true;
        }

        public bool RemoveAdminUuid(string uuid)
        {
            for (int i = 0; i < AdminUuids.Count; i++)
            {
                if (string.Equals(AdminUuids[i], uuid, StringComparison.OrdinalIgnoreCase))
                {
                    AdminUuids.RemoveAt(i);
                    return true;
                }
            }

            return false;
        }

        public bool KickPlayer(string playerUuid, string reason = "Host tarafından çıkarıldı")
        {
            _ = reason;
            for (int i = 0; i < ConnectedPlayers.Count; i++)
            {
                if (string.Equals(ConnectedPlayers[i].PlayerUuid, playerUuid, StringComparison.OrdinalIgnoreCase))
                {
                    if (ConnectedPlayers[i].Role == SessionPlayerRole.Host)
                    {
                        return false;
                    }

                    ConnectedPlayers.RemoveAt(i);
                    return true;
                }
            }

            return false;
        }

        public bool BanPlayer(string playerUuid)
        {
            if (string.IsNullOrWhiteSpace(playerUuid))
            {
                return false;
            }

            KickPlayer(playerUuid, "Yasaklandı");
            for (int i = 0; i < BannedUuids.Count; i++)
            {
                if (string.Equals(BannedUuids[i], playerUuid, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            BannedUuids.Add(playerUuid.Trim());
            return true;
        }

        public bool SetPlayerRole(string playerUuid, SessionPlayerRole newRole)
        {
            if (newRole == SessionPlayerRole.Host)
            {
                return false;
            }

            for (int i = 0; i < ConnectedPlayers.Count; i++)
            {
                if (string.Equals(ConnectedPlayers[i].PlayerUuid, playerUuid, StringComparison.OrdinalIgnoreCase))
                {
                    if (ConnectedPlayers[i].Role == SessionPlayerRole.Host)
                    {
                        return false;
                    }

                    ConnectedPlayers[i].Role = newRole;
                    if (newRole == SessionPlayerRole.Admin)
                    {
                        AddAdminUuid(playerUuid);
                    }
                    else
                    {
                        RemoveAdminUuid(playerUuid);
                    }

                    return true;
                }
            }

            return false;
        }

        public static bool CanRoleModifyTimeScale(NetworkTopologyMode topology, SessionPlayerRole role)
        {
            bool isHostOrAdmin = role == SessionPlayerRole.Host || role == SessionPlayerRole.Admin;
            return SpatialAoiAndSwarmNetSystem.CanModifyTimeScale(topology, isHostOrAdmin);
        }

        /// <summary>
        /// IPv4 (32 bit) + Port (16 bit) + SessionSalt (12 bit) = 60 bit -> 12 Crockford Base32 karakteri (STRT-XXXX-XXXX-XXXX).
        /// </summary>
        public static string EncodeInviteCode(string ipv4Address, int port, ushort salt)
        {
            uint ipBits = 0x7F000001u; // 127.0.0.1 fallback
            if (IPAddress.TryParse(ipv4Address, out IPAddress? parsed) && parsed.AddressFamily == AddressFamily.InterNetwork)
            {
                byte[] b = parsed.GetAddressBytes();
                ipBits = ((uint)b[0] << 24) | ((uint)b[1] << 16) | ((uint)b[2] << 8) | b[3];
            }

            ushort safePort = (ushort)Math.Clamp(port, 1, 65535);
            ushort salt12 = (ushort)(salt & 0x0FFF);

            ulong packed = ((ulong)ipBits << 28) | ((ulong)safePort << 12) | salt12;
            char[] chars = new char[12];
            for (int i = 11; i >= 0; i--)
            {
                chars[i] = CrockfordAlphabet[(int)(packed & 0x1Ful)];
                packed >>= 5;
            }

            var sb = new StringBuilder(19);
            sb.Append("STRT-");
            sb.Append(chars, 0, 4);
            sb.Append('-');
            sb.Append(chars, 4, 4);
            sb.Append('-');
            sb.Append(chars, 8, 4);
            return sb.ToString();
        }

        public static bool TryDecodeInviteCode(string? inviteCode, out string ipv4Address, out int port, out ushort salt)
        {
            ipv4Address = string.Empty;
            port = 0;
            salt = 0;

            if (string.IsNullOrWhiteSpace(inviteCode))
            {
                return false;
            }

            string clean = inviteCode!.Trim().ToUpperInvariant().Replace("-", string.Empty).Replace(" ", string.Empty);
            if (clean.StartsWith("STRT", StringComparison.Ordinal))
            {
                clean = clean.Substring(4);
            }

            if (clean.Length == 8)
            {
                if (!TryReadBase32BitsLocal(clean, out ulong packed40))
                {
                    return false;
                }

                int profile = (int)((packed40 >> 38) & 0x03UL);
                if (profile == 0)
                {
                    ulong payload34 = packed40 >> 6;
                    if (((uint)packed40 & 0x3Fu) != ComputeInviteChecksum(payload34, 6))
                    {
                        return false;
                    }

                    port = (int)((payload34 >> 16) & 0xFFFFUL);
                    if (port <= 0)
                    {
                        return false;
                    }

                    salt = (ushort)(payload34 & 0xFFFFUL);
                    ipv4Address = "127.0.0.1";
                    return true;
                }
                else
                {
                    ulong payload36 = packed40 >> 4;
                    if (((uint)packed40 & 0x0Fu) != ComputeInviteChecksum(payload36, 4))
                    {
                        return false;
                    }

                    port = (int)((payload36 >> 18) & 0xFFFFUL);
                    if (port <= 0)
                    {
                        return false;
                    }

                    ushort tail = (ushort)((payload36 >> 2) & 0xFFFFUL);
                    salt = (ushort)(payload36 & 0x03UL);
                    byte c = (byte)(tail >> 8);
                    byte d = (byte)(tail & 0xFF);
                    ipv4Address = profile switch
                    {
                        1 => string.Format(CultureInfo.InvariantCulture, "192.168.{0}.{1}", c, d),
                        2 => string.Format(CultureInfo.InvariantCulture, "10.0.{0}.{1}", c, d),
                        _ => string.Format(CultureInfo.InvariantCulture, "172.16.{0}.{1}", c, d)
                    };
                    return true;
                }
            }

            if (clean.Length != 12)
            {
                return false;
            }

            if (!TryReadBase32BitsLocal(clean, out ulong packed60))
            {
                return false;
            }

            // Support InviteCodeCodec 60-bit checksummed WAN token first, fallback to legacy raw layout
            ulong wanPayload54 = packed60 >> 6;
            if (((uint)packed60 & 0x3Fu) == ComputeInviteChecksum(wanPayload54, 6))
            {
                uint wanIpBits = (uint)((wanPayload54 >> 22) & 0xFFFFFFFFUL);
                int wanPort = (int)((wanPayload54 >> 6) & 0xFFFFUL);
                if (wanPort > 0)
                {
                    port = wanPort;
                    salt = (ushort)(wanPayload54 & 0x3FUL);
                    ipv4Address = string.Format(
                        CultureInfo.InvariantCulture,
                        "{0}.{1}.{2}.{3}",
                        (wanIpBits >> 24) & 0xFF,
                        (wanIpBits >> 16) & 0xFF,
                        (wanIpBits >> 8) & 0xFF,
                        wanIpBits & 0xFF);
                    return true;
                }
            }

            salt = (ushort)(packed60 & 0x0FFFul);
            port = (int)((packed60 >> 12) & 0xFFFFul);
            uint ipBits = (uint)((packed60 >> 28) & 0xFFFFFFFFul);

            if (port <= 0)
            {
                return false;
            }

            ipv4Address = string.Format(
                CultureInfo.InvariantCulture,
                "{0}.{1}.{2}.{3}",
                (ipBits >> 24) & 0xFF,
                (ipBits >> 16) & 0xFF,
                (ipBits >> 8) & 0xFF,
                ipBits & 0xFF);
            return true;
        }

        private static bool TryReadBase32BitsLocal(string clean, out ulong value)
        {
            value = 0UL;
            for (int i = 0; i < clean.Length; i++)
            {
                char c = clean[i];
                if (c == 'O') c = '0';
                else if (c == 'I' || c == 'L') c = '1';

                int idx = CrockfordAlphabet.IndexOf(c);
                if (idx < 0)
                {
                    return false;
                }

                value = (value << 5) | (uint)idx;
            }
            return true;
        }

        private static uint ComputeInviteChecksum(ulong payload, int bitWidth)
        {
            ulong mix = payload ^ 0x5343_1453_2026_9E37UL;
            mix ^= mix >> 30;
            mix *= 0xBF58476D1CE4E5B9UL;
            mix ^= mix >> 27;
            mix *= 0x94D049BB133111EBUL;
            mix ^= mix >> 31;
            uint mask = (1u << bitWidth) - 1u;
            return (uint)mix & mask;
        }
    }
}
