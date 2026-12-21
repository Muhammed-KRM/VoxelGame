#nullable enable
using System;
using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using Stratocraft.Core.Modding;
using Stratocraft.Networking.Config;
using Stratocraft.Networking.Discovery;
using Stratocraft.Networking.Transport;
using Stratocraft.Networking.Wire;

namespace Stratocraft.Networking.Session
{
    /// <summary>
    /// 128-bit cryptographic session resume token issued upon successful handshake and valid for 30 seconds
    /// after an unexpected UDP drop so players resume without re-downloading voxel chunks.
    /// </summary>
    public readonly struct SessionResumeToken128 : IEquatable<SessionResumeToken128>
    {
        public readonly ulong High64;
        public readonly ulong Low64;

        public SessionResumeToken128(ulong high64, ulong low64)
        {
            High64 = high64;
            Low64 = low64;
        }

        public bool IsValid => High64 != 0UL || Low64 != 0UL;

        public bool ConstantTimeEquals(in SessionResumeToken128 other)
        {
            ulong diff = (High64 ^ other.High64) | (Low64 ^ other.Low64);
            return diff == 0UL && IsValid;
        }

        public bool Equals(SessionResumeToken128 other) => ConstantTimeEquals(in other);
        public override bool Equals(object? obj) => obj is SessionResumeToken128 o && ConstantTimeEquals(in o);
        public override int GetHashCode() => (int)(High64 ^ Low64);
    }

    public readonly struct AuthenticatedClientClaims
    {
        public readonly string PlayerUuid;
        public readonly string PlayerDisplayName;

        public AuthenticatedClientClaims(string playerUuid, string playerDisplayName)
        {
            PlayerUuid = playerUuid;
            PlayerDisplayName = playerDisplayName;
        }
    }

    /// <summary>
    /// Stateless 4-way DoS-resistant cookie handshake, salted SHA-256 room password verifier,
    /// Zero-Trust <see cref="ModPackageAndSyncSystem"/> manifest SHA-256 validator, and 30-second
    /// <see cref="SessionResumeToken128"/> issuer.
    /// </summary>
    public sealed class ConnectionHandshakeManager
    {
        private readonly ulong _serverSecretA;
        private readonly ulong _serverSecretB;
        private ulong _tokenCounter = 1;

        public ConnectionHandshakeManager(ulong? deterministicSecretSeed = null)
        {
            if (deterministicSecretSeed.HasValue)
            {
                _serverSecretA = deterministicSecretSeed.Value ^ 0x9E3779B97F4A7C15UL;
                _serverSecretB = (deterministicSecretSeed.Value * 0xBF58476D1CE4E5B9UL) ^ 0x5343_1453_2026_7777UL;
            }
            else
            {
                Span<byte> rnd = stackalloc byte[16];
                using (var rng = RandomNumberGenerator.Create())
                {
                    byte[] tmp = new byte[16];
                    rng.GetBytes(tmp);
                    tmp.CopyTo(rnd);
                }
                _serverSecretA = BinaryPrimitives.ReadUInt64LittleEndian(rnd.Slice(0, 8));
                _serverSecretB = BinaryPrimitives.ReadUInt64LittleEndian(rnd.Slice(8, 8));
            }
        }

        // --- Step 1: ClientHello [ProtoVer:1B][ClientNonce64:8B] (9 B) ---
        public static int EncodeClientHello(ulong clientNonce64, Span<byte> dst, byte protocolVersion = WirePacketHeader.CurrentProtocolVersion)
        {
            if (dst.Length < 9)
            {
                return -1;
            }

            dst[0] = protocolVersion;
            BinaryPrimitives.WriteUInt64LittleEndian(dst.Slice(1, 8), clientNonce64);
            return 9;
        }

        public static bool TryDecodeClientHello(ReadOnlySpan<byte> payload, out byte clientProtoVersion, out ulong clientNonce64)
        {
            if (payload.Length < 9)
            {
                clientProtoVersion = 0;
                clientNonce64 = 0;
                return false;
            }

            clientProtoVersion = payload[0];
            clientNonce64 = BinaryPrimitives.ReadUInt64LittleEndian(payload.Slice(1, 8));
            return true;
        }

        // --- Step 2: ServerChallenge [Cookie64:8B][PasswordSalt64:8B][RequiresPassword:1B] (17 B) ---
        public int CreateStatelessServerChallenge(
            in NetworkEndpoint remoteEndpoint,
            ulong clientNonce64,
            bool requiresPassword,
            Span<byte> dst)
        {
            if (dst.Length < 17)
            {
                return -1;
            }

            ulong salt64 = ComputeEndpointHash(in remoteEndpoint, clientNonce64 ^ _serverSecretB);
            ulong cookie64 = ComputeStatelessCookie(in remoteEndpoint, clientNonce64, salt64);

            BinaryPrimitives.WriteUInt64LittleEndian(dst.Slice(0, 8), cookie64);
            BinaryPrimitives.WriteUInt64LittleEndian(dst.Slice(8, 8), salt64);
            dst[16] = requiresPassword ? (byte)1 : (byte)0;
            return 17;
        }

        public static bool TryDecodeServerChallenge(
            ReadOnlySpan<byte> payload,
            out ulong cookie64,
            out ulong passwordSalt64,
            out bool requiresPassword)
        {
            if (payload.Length < 17)
            {
                cookie64 = 0;
                passwordSalt64 = 0;
                requiresPassword = false;
                return false;
            }

            cookie64 = BinaryPrimitives.ReadUInt64LittleEndian(payload.Slice(0, 8));
            passwordSalt64 = BinaryPrimitives.ReadUInt64LittleEndian(payload.Slice(8, 8));
            requiresPassword = payload[16] != 0;
            return true;
        }

        // --- Step 3: ClientAuth [ProtoVer:1B][ClientNonce64:8B][Cookie64:8B][Salt64:8B][SaltedPassSha256:32B][Uuid36B][Name24B][ModCount:1B][Mods...] ---
        public static int EncodeClientAuth(
            ulong clientNonce64,
            ulong echoCookie64,
            ulong echoSalt64,
            string? roomPassword,
            string playerUuid,
            string playerDisplayName,
            ReadOnlySpan<ModPackageManifest> clientMods,
            Span<byte> dst,
            byte protocolVersion = WirePacketHeader.CurrentProtocolVersion)
        {
            int modCount = Math.Min(12, clientMods.Length);
            // Each mod entry: Namespace(32B) + Major(2B) + Minor(2B) + Patch(2B) + Sha256Hex(64B) = 102 B
            int totalBytes = 1 + 8 + 8 + 8 + 32 + 36 + 24 + 1 + (modCount * 102);
            if (dst.Length < totalBytes)
            {
                return -1;
            }

            dst.Slice(0, totalBytes).Clear();
            dst[0] = protocolVersion;
            BinaryPrimitives.WriteUInt64LittleEndian(dst.Slice(1, 8), clientNonce64);
            BinaryPrimitives.WriteUInt64LittleEndian(dst.Slice(9, 8), echoCookie64);
            BinaryPrimitives.WriteUInt64LittleEndian(dst.Slice(17, 8), echoSalt64);

            ComputeSaltedPasswordSha256(echoSalt64, roomPassword ?? string.Empty, dst.Slice(25, 32));
            LanDiscoveryBeacon.WriteFixedUtf8(playerUuid, dst.Slice(57, 36));
            LanDiscoveryBeacon.WriteFixedUtf8(playerDisplayName, dst.Slice(93, 24));
            dst[117] = (byte)modCount;

            int offset = 118;
            for (int i = 0; i < modCount; i++)
            {
                ModPackageManifest m = clientMods[i];
                LanDiscoveryBeacon.WriteFixedUtf8(m.ModNamespace, dst.Slice(offset, 32));
                BinaryPrimitives.WriteUInt16LittleEndian(dst.Slice(offset + 32, 2), m.Version.Major);
                BinaryPrimitives.WriteUInt16LittleEndian(dst.Slice(offset + 34, 2), m.Version.Minor);
                BinaryPrimitives.WriteUInt16LittleEndian(dst.Slice(offset + 36, 2), m.Version.Patch);
                LanDiscoveryBeacon.WriteFixedUtf8(m.Sha256Hex, dst.Slice(offset + 38, 64));
                offset += 102;
            }

            return totalBytes;
        }

        public bool ValidateClientAuth(
            in NetworkEndpoint remoteEndpoint,
            ReadOnlySpan<byte> payload,
            WorldServerConfig serverConfig,
            int currentOnlinePlayers,
            out AuthenticatedClientClaims claims,
            out NetErrorCode errorCode,
            out string rejectDetail)
        {
            claims = default;
            errorCode = NetErrorCode.None;
            rejectDetail = string.Empty;

            if (payload.Length < 118)
            {
                errorCode = NetErrorCode.VersionMismatch;
                rejectDetail = "Malformed ClientAuth packet.";
                return false;
            }

            byte clientProto = payload[0];
            if (clientProto != WirePacketHeader.CurrentProtocolVersion)
            {
                errorCode = NetErrorCode.VersionMismatch;
                rejectDetail = $"Protocol mismatch (Client={clientProto}, Server={WirePacketHeader.CurrentProtocolVersion}).";
                return false;
            }

            ulong clientNonce64 = BinaryPrimitives.ReadUInt64LittleEndian(payload.Slice(1, 8));
            ulong echoCookie64 = BinaryPrimitives.ReadUInt64LittleEndian(payload.Slice(9, 8));
            ulong echoSalt64 = BinaryPrimitives.ReadUInt64LittleEndian(payload.Slice(17, 8));

            ulong expectedCookie = ComputeStatelessCookie(in remoteEndpoint, clientNonce64, echoSalt64);
            if (echoCookie64 != expectedCookie)
            {
                errorCode = NetErrorCode.Timeout;
                rejectDetail = "Stateless DoS cookie verification failed.";
                return false;
            }

            string uuid = LanDiscoveryBeacon.ReadFixedUtf8(payload.Slice(57, 36));
            string displayName = LanDiscoveryBeacon.ReadFixedUtf8(payload.Slice(93, 24));
            if (string.IsNullOrWhiteSpace(uuid))
            {
                uuid = $"anon-{remoteEndpoint.GetHashCode():x8}";
            }
            if (string.IsNullOrWhiteSpace(displayName))
            {
                displayName = "Gezgin";
            }

            if (serverConfig.BannedPlayerUuids.Contains(uuid) ||
                (serverConfig.WhitelistEnabled && !serverConfig.WhitelistedPlayerUuids.Contains(uuid)))
            {
                errorCode = NetErrorCode.KickedOrBanned;
                rejectDetail = "Player UUID is banned or not whitelisted.";
                return false;
            }

            if (currentOnlinePlayers >= serverConfig.MaxPlayers)
            {
                errorCode = NetErrorCode.ServerFull;
                rejectDetail = $"Server full ({currentOnlinePlayers}/{serverConfig.MaxPlayers}).";
                return false;
            }

            if (serverConfig.HasPassword)
            {
                Span<byte> expectedPassHash = stackalloc byte[32];
                ComputeSaltedPasswordSha256(echoSalt64, serverConfig.RoomPassword, expectedPassHash);
                if (!FixedTimeEquals32(payload.Slice(25, 32), expectedPassHash))
                {
                    errorCode = NetErrorCode.WrongPassword;
                    rejectDetail = "Invalid room password.";
                    return false;
                }
            }

            byte modCount = payload[117];
            if (payload.Length < 118 + (modCount * 102))
            {
                errorCode = NetErrorCode.ModHashMismatch;
                rejectDetail = "Truncated mod manifest list.";
                return false;
            }

            ModPackageManifest[] serverMods = serverConfig.RequiredMods ?? Array.Empty<ModPackageManifest>();
            if (serverMods.Length > 0 || modCount > 0)
            {
                var clientMods = modCount == 0 ? Array.Empty<ModPackageManifest>() : new ModPackageManifest[modCount];
                int offset = 118;
                for (int i = 0; i < modCount; i++)
                {
                    string ns = LanDiscoveryBeacon.ReadFixedUtf8(payload.Slice(offset, 32));
                    ushort maj = BinaryPrimitives.ReadUInt16LittleEndian(payload.Slice(offset + 32, 2));
                    ushort min = BinaryPrimitives.ReadUInt16LittleEndian(payload.Slice(offset + 34, 2));
                    ushort pat = BinaryPrimitives.ReadUInt16LittleEndian(payload.Slice(offset + 36, 2));
                    string shaHex = LanDiscoveryBeacon.ReadFixedUtf8(payload.Slice(offset + 38, 64));
                    clientMods[i] = new ModPackageManifest
                    {
                        ModNamespace = ns,
                        Version = new ModSemanticVersion(maj, min, pat),
                        Sha256Hex = shaHex
                    };
                    offset += 102;
                }

                ModHandshakeResult modCheck = ModPackageAndSyncSystem.ValidateClientAgainstServer(serverMods, clientMods);
                if (!modCheck.IsAccepted)
                {
                    errorCode = NetErrorCode.ModHashMismatch;
                    rejectDetail = modCheck.SummaryMessage;
                    return false;
                }
            }

            claims = new AuthenticatedClientClaims(uuid, displayName);
            return true;
        }

        // --- Step 4A: ServerWelcome [AssignedNetId:2B][Role:1B][Reserved:1B][WorldSeed:4B][ServerTick:4B][TokenHi:8B][TokenLo:8B][RulesBitpack:8B] (36 B) ---
        public SessionResumeToken128 IssueResumeToken(string playerUuid, ushort assignedNetId)
        {
            ulong c = _tokenCounter++;
            ulong uuidHash = StratocraftWireProtocol.ComputeXxh32(Encoding.UTF8.GetBytes(playerUuid));
            ulong hi = Mix64(_serverSecretA ^ (uuidHash << 16) ^ assignedNetId ^ c);
            ulong lo = Mix64(_serverSecretB ^ (c * 0x9E3779B97F4A7C15UL) ^ uuidHash);
            if (hi == 0UL && lo == 0UL)
            {
                lo = 1UL;
            }
            return new SessionResumeToken128(hi, lo);
        }

        public static int EncodeServerWelcome(
            ushort assignedPlayerNetId,
            NetPlayerRole assignedRole,
            int worldSeed,
            uint currentServerTick,
            in SessionResumeToken128 resumeToken,
            ulong worldRulesSummaryBitpack64,
            Span<byte> dst)
        {
            if (dst.Length < 36)
            {
                return -1;
            }

            BinaryPrimitives.WriteUInt16LittleEndian(dst.Slice(0, 2), assignedPlayerNetId);
            dst[2] = (byte)assignedRole;
            dst[3] = 0;
            BinaryPrimitives.WriteInt32LittleEndian(dst.Slice(4, 4), worldSeed);
            BinaryPrimitives.WriteUInt32LittleEndian(dst.Slice(8, 4), currentServerTick);
            BinaryPrimitives.WriteUInt64LittleEndian(dst.Slice(12, 8), resumeToken.High64);
            BinaryPrimitives.WriteUInt64LittleEndian(dst.Slice(20, 8), resumeToken.Low64);
            BinaryPrimitives.WriteUInt64LittleEndian(dst.Slice(28, 8), worldRulesSummaryBitpack64);
            return 36;
        }

        public static bool TryDecodeServerWelcome(
            ReadOnlySpan<byte> payload,
            out ushort assignedPlayerNetId,
            out NetPlayerRole assignedRole,
            out int worldSeed,
            out uint serverTick,
            out SessionResumeToken128 resumeToken,
            out ulong worldRulesSummaryBitpack64)
        {
            if (payload.Length < 36)
            {
                assignedPlayerNetId = 0;
                assignedRole = NetPlayerRole.Guest;
                worldSeed = 0;
                serverTick = 0;
                resumeToken = default;
                worldRulesSummaryBitpack64 = 0;
                return false;
            }

            assignedPlayerNetId = BinaryPrimitives.ReadUInt16LittleEndian(payload.Slice(0, 2));
            assignedRole = (NetPlayerRole)payload[2];
            worldSeed = BinaryPrimitives.ReadInt32LittleEndian(payload.Slice(4, 4));
            serverTick = BinaryPrimitives.ReadUInt32LittleEndian(payload.Slice(8, 4));
            ulong hi = BinaryPrimitives.ReadUInt64LittleEndian(payload.Slice(12, 8));
            ulong lo = BinaryPrimitives.ReadUInt64LittleEndian(payload.Slice(20, 8));
            resumeToken = new SessionResumeToken128(hi, lo);
            worldRulesSummaryBitpack64 = BinaryPrimitives.ReadUInt64LittleEndian(payload.Slice(28, 8));
            return true;
        }

        // --- Step 4B: HandshakeReject / DisconnectNotice [NetErrorCode:1B][DetailUtf8<=96B] ---
        public static int EncodeRejectOrDisconnect(NetErrorCode errorCode, string? detail, Span<byte> dst)
        {
            if (dst.Length < 97)
            {
                return -1;
            }

            dst.Slice(0, 97).Clear();
            dst[0] = (byte)errorCode;
            LanDiscoveryBeacon.WriteFixedUtf8(detail, dst.Slice(1, 96));
            return 97;
        }

        public static bool TryDecodeRejectOrDisconnect(ReadOnlySpan<byte> payload, out NetErrorCode errorCode, out string detail)
        {
            if (payload.Length < 1)
            {
                errorCode = NetErrorCode.ConnectionLost;
                detail = string.Empty;
                return false;
            }

            errorCode = (NetErrorCode)payload[0];
            detail = payload.Length > 1 ? LanDiscoveryBeacon.ReadFixedUtf8(payload.Slice(1, Math.Min(96, payload.Length - 1))) : string.Empty;
            return true;
        }

        // --- 30-Second Fast Reconnect Resume [Uuid36B][TokenHi:8B][TokenLo:8B][LastReceivedServerTick:4B] (56 B) ---
        public static int EncodeReconnectRequest(
            string playerUuid,
            in SessionResumeToken128 token,
            uint lastReceivedServerTick,
            Span<byte> dst)
        {
            if (dst.Length < 56)
            {
                return -1;
            }

            dst.Slice(0, 56).Clear();
            LanDiscoveryBeacon.WriteFixedUtf8(playerUuid, dst.Slice(0, 36));
            BinaryPrimitives.WriteUInt64LittleEndian(dst.Slice(36, 8), token.High64);
            BinaryPrimitives.WriteUInt64LittleEndian(dst.Slice(44, 8), token.Low64);
            BinaryPrimitives.WriteUInt32LittleEndian(dst.Slice(52, 4), lastReceivedServerTick);
            return 56;
        }

        public static bool TryDecodeReconnectRequest(
            ReadOnlySpan<byte> payload,
            out string playerUuid,
            out SessionResumeToken128 token,
            out uint lastReceivedServerTick)
        {
            if (payload.Length < 56)
            {
                playerUuid = string.Empty;
                token = default;
                lastReceivedServerTick = 0;
                return false;
            }

            playerUuid = LanDiscoveryBeacon.ReadFixedUtf8(payload.Slice(0, 36));
            ulong hi = BinaryPrimitives.ReadUInt64LittleEndian(payload.Slice(36, 8));
            ulong lo = BinaryPrimitives.ReadUInt64LittleEndian(payload.Slice(44, 8));
            token = new SessionResumeToken128(hi, lo);
            lastReceivedServerTick = BinaryPrimitives.ReadUInt32LittleEndian(payload.Slice(52, 4));
            return true;
        }

        private ulong ComputeStatelessCookie(in NetworkEndpoint endpoint, ulong clientNonce64, ulong salt64)
        {
            ulong epHash = ComputeEndpointHash(in endpoint, _serverSecretA);
            return Mix64(epHash ^ clientNonce64 ^ (salt64 * 0x94D049BB133111EBUL));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static ulong ComputeEndpointHash(in NetworkEndpoint endpoint, ulong secret)
        {
            ulong v = endpoint.PackedAddressHi ^ (endpoint.PackedAddressLo * 0xBF58476D1CE4E5B9UL) ^ endpoint.Port ^ secret;
            return Mix64(v);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static ulong Mix64(ulong z)
        {
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }

        private static void ComputeSaltedPasswordSha256(ulong salt64, string password, Span<byte> outHash32)
        {
            int pwdByteCount = Encoding.UTF8.GetByteCount(password);
            byte[] buf = new byte[8 + pwdByteCount];
            BinaryPrimitives.WriteUInt64LittleEndian(buf.AsSpan(0, 8), salt64);
            if (pwdByteCount > 0)
            {
                Encoding.UTF8.GetBytes(password, 0, password.Length, buf, 8);
            }

            using var sha = SHA256.Create();
            byte[] digest = sha.ComputeHash(buf);
            digest.AsSpan(0, 32).CopyTo(outHash32);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool FixedTimeEquals32(ReadOnlySpan<byte> a, ReadOnlySpan<byte> b)
        {
            if (a.Length != 32 || b.Length != 32)
            {
                return false;
            }

            int diff = 0;
            for (int i = 0; i < 32; i++)
            {
                diff |= a[i] ^ b[i];
            }
            return diff == 0;
        }
    }
}
