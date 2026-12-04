#nullable enable
using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;

namespace Stratocraft.Core.Modding
{
    public readonly struct ModSemanticVersion : IEquatable<ModSemanticVersion>
    {
        public readonly ushort Major;
        public readonly ushort Minor;
        public readonly ushort Patch;

        public ModSemanticVersion(ushort major, ushort minor, ushort patch)
        {
            Major = major;
            Minor = minor;
            Patch = patch;
        }

        public bool Equals(ModSemanticVersion other)
            => Major == other.Major && Minor == other.Minor && Patch == other.Patch;

        public override bool Equals(object? obj) => obj is ModSemanticVersion o && Equals(o);
        public override int GetHashCode() => HashCode.Combine(Major, Minor, Patch);
        public override string ToString() => $"{Major}.{Minor}.{Patch}";
    }

    public sealed class ModPackageManifest
    {
        public string ModNamespace { get; set; } = string.Empty;
        public ModSemanticVersion Version { get; set; }
        public string Sha256Hex { get; set; } = string.Empty;
        public string[] CardCanonicalIds { get; set; } = Array.Empty<string>();
    }

    public sealed class ModHandshakeResult
    {
        public bool IsAccepted;
        public readonly List<string> MissingOnClient = new();
        public readonly List<string> HashOrVersionMismatches = new();
        public string SummaryMessage = string.Empty;
    }

    /// <summary>
    /// Faz M6 (INV-05, TM17): .scmod paket manifesti SHA-256 karma hesabi ve
    /// Listen-Server Co-op acilis el sikisma (Handshake) dogrulayicisi.
    /// </summary>
    public static class ModPackageAndSyncSystem
    {
        public static string ComputeSha256Hex(ReadOnlySpan<byte> payload)
        {
            using var sha = SHA256.Create();
            byte[] hash = sha.ComputeHash(payload.ToArray());
            var sb = new StringBuilder(hash.Length * 2);
            for (int i = 0; i < hash.Length; i++)
            {
                sb.Append(hash[i].ToString("x2"));
            }
            return sb.ToString();
        }

        public static ModPackageManifest BuildManifestFromCards(
            string modNamespace,
            ModSemanticVersion version,
            ReadOnlySpan<byte> packagePayloadBytes,
            params string[] cardCanonicalIds)
        {
            return new ModPackageManifest
            {
                ModNamespace = modNamespace.Trim().ToLowerInvariant(),
                Version = version,
                Sha256Hex = ComputeSha256Hex(packagePayloadBytes),
                CardCanonicalIds = cardCanonicalIds ?? Array.Empty<string>()
            };
        }

        public static ModHandshakeResult ValidateClientAgainstServer(
            ReadOnlySpan<ModPackageManifest> serverMods,
            ReadOnlySpan<ModPackageManifest> clientMods)
        {
            var result = new ModHandshakeResult();
            var clientByNs = new Dictionary<string, ModPackageManifest>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < clientMods.Length; i++)
            {
                ModPackageManifest cm = clientMods[i];
                if (!string.IsNullOrWhiteSpace(cm.ModNamespace))
                {
                    clientByNs[cm.ModNamespace.Trim().ToLowerInvariant()] = cm;
                }
            }

            for (int s = 0; s < serverMods.Length; s++)
            {
                ModPackageManifest sm = serverMods[s];
                string ns = (sm.ModNamespace ?? string.Empty).Trim().ToLowerInvariant();
                if (!clientByNs.TryGetValue(ns, out ModPackageManifest? cm))
                {
                    result.MissingOnClient.Add($"{ns}@{sm.Version}");
                    continue;
                }

                if (!cm.Version.Equals(sm.Version) ||
                    !string.Equals(cm.Sha256Hex, sm.Sha256Hex, StringComparison.OrdinalIgnoreCase))
                {
                    result.HashOrVersionMismatches.Add(
                        $"{ns} (Server={sm.Version}/{Trunc(sm.Sha256Hex)} vs Client={cm.Version}/{Trunc(cm.Sha256Hex)})");
                }
            }

            result.IsAccepted = result.MissingOnClient.Count == 0 && result.HashOrVersionMismatches.Count == 0;
            result.SummaryMessage = result.IsAccepted
                ? $"Handshake OK ({serverMods.Length} mod dogrulandi)."
                : $"Handshake Reddedildi: Eksik={result.MissingOnClient.Count}, Uyusmazlik={result.HashOrVersionMismatches.Count}.";
            return result;
        }

        private static string Trunc(string s)
            => string.IsNullOrEmpty(s) ? "none" : (s.Length <= 8 ? s : s.Substring(0, 8));
    }
}
