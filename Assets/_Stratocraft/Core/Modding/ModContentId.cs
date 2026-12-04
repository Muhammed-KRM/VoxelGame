#nullable enable
using System;

namespace Stratocraft.Core.Modding
{
    /// <summary>
    /// Modlanabilir cekirdek icerik turleri ("Vanilla is the First Mod").
    /// </summary>
    public enum ModContentKind : byte
    {
        Unknown = 0,
        Material = 1,
        ItemOrBlock = 2,
        StructureElement = 3,
        MultiblockRule = 4,
        CreatureOrMount = 5,
        EffectOrField = 6,
        Recipe = 7,
        BlueprintOrPlan = 8,
        Fastener = 9
    }

    /// <summary>
    /// Kalici, deterministik ve ag/disk dostu icerik kimligi ("namespace:path").
    /// 32-bit FNV-1a karmasi tum platformlarda ve oturumlarda bit-ozdestir.
    /// </summary>
    public readonly struct ModContentId : IEquatable<ModContentId>
    {
        public const string DefaultNamespace = "stratocraft";

        public readonly string Namespace;
        public readonly string Path;
        public readonly string CanonicalId;

        /// <summary>
        /// CanonicalId uzerinden hesaplanan deterministik 32-bit FNV-1a karmasi.
        /// Gecerli kimlikler icin 0 rezervedir (FNV-1a sonucu 0 cikarsa 1'e cekilir).
        /// </summary>
        public readonly uint ContentHash32;

        private ModContentId(string ns, string path, string canonicalId, uint contentHash32)
        {
            Namespace = ns;
            Path = path;
            CanonicalId = canonicalId;
            ContentHash32 = contentHash32;
        }

        public static ModContentId Invalid => default;

        public bool IsValid =>
            ContentHash32 != 0u &&
            !string.IsNullOrEmpty(Namespace) &&
            !string.IsNullOrEmpty(Path) &&
            !string.IsNullOrEmpty(CanonicalId);

        /// <summary>
        /// Verilen normalize edilmis ASCII/UTF-16 dize icin deterministik 32-bit FNV-1a karmasi uretir.
        /// </summary>
        public static uint ComputeFnv1a32(string? normalized)
        {
            if (string.IsNullOrEmpty(normalized))
                return 0u;

            uint hash = 2166136261u;
            for (int i = 0; i < normalized.Length; i++)
            {
                hash ^= normalized[i];
                hash *= 16777619u;
            }

            return hash == 0u ? 1u : hash;
        }

        /// <summary>
        /// Verilen ad alani ve yoldan normalize edilmis bir <see cref="ModContentId"/> olusturur.
        /// </summary>
        public static ModContentId Create(string ns, string path)
        {
            string normNs = NormalizeToken(ns);
            if (string.IsNullOrEmpty(normNs))
                normNs = DefaultNamespace;

            string normPath = NormalizeToken(path);
            if (string.IsNullOrEmpty(normPath))
                throw new ArgumentException("ModContentId path cannot be null or whitespace.", nameof(path));

            if (normNs.IndexOf(':') >= 0)
                throw new ArgumentException("Namespace cannot contain ':'.", nameof(ns));
            if (normPath.IndexOf(':') >= 0)
                throw new ArgumentException("Path cannot contain ':'.", nameof(path));

            string canonical = string.Concat(normNs, ":", normPath);
            uint hash = ComputeFnv1a32(canonical);
            return new ModContentId(normNs, normPath, canonical, hash);
        }

        /// <summary>
        /// "namespace:path" (veya yalnizca "path" -> "stratocraft:path") dizesini ayristirir.
        /// </summary>
        public static ModContentId Parse(string raw)
        {
            if (!TryParse(raw, out ModContentId id))
                throw new ArgumentException($"Invalid ModContentId string: '{raw}'.", nameof(raw));
            return id;
        }

        /// <summary>
        /// Hata firlatmadan <see cref="ModContentId"/> ayristirmayi dener.
        /// </summary>
        public static bool TryParse(string? raw, out ModContentId id)
        {
            id = Invalid;
            if (string.IsNullOrWhiteSpace(raw))
                return false;

            string trimmed = raw.Trim();
            int colonIdx = trimmed.IndexOf(':');
            if (colonIdx < 0)
            {
                string normPathOnly = NormalizeToken(trimmed);
                if (string.IsNullOrEmpty(normPathOnly))
                    return false;

                string canonicalOnly = string.Concat(DefaultNamespace, ":", normPathOnly);
                id = new ModContentId(DefaultNamespace, normPathOnly, canonicalOnly, ComputeFnv1a32(canonicalOnly));
                return true;
            }

            // Birden fazla ':' karakterine izin verme
            if (trimmed.IndexOf(':', colonIdx + 1) >= 0)
                return false;

            string nsPart = NormalizeToken(trimmed.Substring(0, colonIdx));
            string pathPart = NormalizeToken(trimmed.Substring(colonIdx + 1));
            if (string.IsNullOrEmpty(nsPart) || string.IsNullOrEmpty(pathPart))
                return false;

            string canonical = string.Concat(nsPart, ":", pathPart);
            id = new ModContentId(nsPart, pathPart, canonical, ComputeFnv1a32(canonical));
            return true;
        }

        private static string NormalizeToken(string? raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
                return string.Empty;
            return raw.Trim().ToLowerInvariant();
        }

        public bool Equals(ModContentId other)
            => ContentHash32 == other.ContentHash32 &&
               string.Equals(CanonicalId, other.CanonicalId, StringComparison.Ordinal);

        public override bool Equals(object? obj) => obj is ModContentId other && Equals(other);

        public override int GetHashCode() => unchecked((int)ContentHash32);

        public override string ToString() => CanonicalId ?? string.Empty;

        public static bool operator ==(ModContentId left, ModContentId right) => left.Equals(right);
        public static bool operator !=(ModContentId left, ModContentId right) => !left.Equals(right);
    }
}
