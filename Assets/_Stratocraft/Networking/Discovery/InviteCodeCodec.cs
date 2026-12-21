#nullable enable
using System;
using Stratocraft.Networking.Transport;

namespace Stratocraft.Networking.Discovery
{
    /// <summary>
    /// Crockford Base32 invite code codec encoding IPv4:Port + SessionSalt + integrity checksum into
    /// human-friendly <c>STRT-XXXX-XXXX</c> (40-bit compact loopback/LAN/Relay) or
    /// <c>STRT-XXXX-XXXX-XXXX</c> (60-bit arbitrary public WAN IPv4) tokens.
    /// </summary>
    public static class InviteCodeCodec
    {
        public const string Prefix = "STRT";
        private const string CrockfordAlphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";

        // 2-bit compact address profiles for STRT-XXXX-XXXX (8 Base32 chars = 40 bits):
        // Bits [39..38] = Profile:
        //   0 = Loopback 127.0.0.1  | Bits [37..22] = Port(16) | Bits [21..6] = Salt(16)    | Bits [5..0] = Checksum6
        //   1 = LAN 192.168.C.D     | Bits [37..22] = Port(16) | Bits [21..6] = C(8):D(8)   | Bits [5..4] = Salt2 | Bits [3..0] = Checksum4
        //   2 = LAN 10.0.C.D        | Bits [37..22] = Port(16) | Bits [21..6] = C(8):D(8)   | Bits [5..4] = Salt2 | Bits [3..0] = Checksum4
        //   3 = LAN 172.16.C.D      | Bits [37..22] = Port(16) | Bits [21..6] = C(8):D(8)   | Bits [5..4] = Salt2 | Bits [3..0] = Checksum4

        /// <summary>
        /// Encodes <paramref name="endpoint"/> and <paramref name="sessionSalt"/> into a copy-pasteable
        /// <c>STRT-XXXX-XXXX</c> (for localhost/private LAN) or <c>STRT-XXXX-XXXX-XXXX</c> (for public WAN IPv4) code.
        /// </summary>
        public static string Encode(in NetworkEndpoint endpoint, ushort sessionSalt = 0)
        {
            if (!endpoint.TryGetIPv4Bytes(out byte a, out byte b, out byte c, out byte d))
            {
                a = 127;
                b = 0;
                c = 0;
                d = 1;
            }

            ushort port = endpoint.Port == 0 ? (ushort)7777 : endpoint.Port;

            if (a == 127 && b == 0 && c == 0 && d == 1)
            {
                ulong payload34 = (0UL << 32) | ((ulong)port << 16) | sessionSalt;
                uint chk6 = ComputeChecksum(payload34, 6);
                ulong packed40 = (payload34 << 6) | chk6;
                return FormatBase32_8(packed40);
            }

            int lanProfile = -1;
            if (a == 192 && b == 168) lanProfile = 1;
            else if (a == 10 && b == 0) lanProfile = 2;
            else if (a == 172 && b == 16) lanProfile = 3;

            if (lanProfile > 0)
            {
                ushort subnetTail = (ushort)((c << 8) | d);
                uint salt2 = (uint)(sessionSalt & 0x03);
                ulong payload36 = ((ulong)lanProfile << 34) | ((ulong)port << 18) | ((ulong)subnetTail << 2) | salt2;
                uint chk4 = ComputeChecksum(payload36, 4);
                ulong packed40 = (payload36 << 4) | chk4;
                return FormatBase32_8(packed40);
            }

            // Full 60-bit public WAN IPv4 token: IPv4(32) + Port(16) + Salt(6) + Checksum(6) = 60 bits -> 12 chars
            uint ipv4 = ((uint)a << 24) | ((uint)b << 16) | ((uint)c << 8) | d;
            ulong wanPayload54 = ((ulong)ipv4 << 22) | ((ulong)port << 6) | ((ulong)(sessionSalt & 0x3Fu));
            uint wanChk6 = ComputeChecksum(wanPayload54, 6);
            ulong packed60 = (wanPayload54 << 6) | wanChk6;
            return FormatBase32_12(packed60);
        }

        /// <summary>
        /// Decodes a <c>STRT-XXXX-XXXX</c> or <c>STRT-XXXX-XXXX-XXXX</c> invite code (case-insensitive,
        /// whitespace/hyphen-tolerant, Crockford O/0 and I/L/1 tolerant) back into endpoint + salt.
        /// </summary>
        public static bool TryDecode(string? inviteCode, out NetworkEndpoint endpoint, out ushort sessionSalt)
        {
            endpoint = default;
            sessionSalt = 0;

            if (string.IsNullOrWhiteSpace(inviteCode))
            {
                return false;
            }

            Span<char> clean = stackalloc char[32];
            int cleanLen = 0;
            for (int i = 0; i < inviteCode!.Length; i++)
            {
                char ch = inviteCode[i];
                if (ch == '-' || ch == ' ' || ch == '\t' || ch == '_')
                {
                    continue;
                }

                if (cleanLen >= clean.Length)
                {
                    return false;
                }

                clean[cleanLen++] = char.ToUpperInvariant(ch);
            }

            ReadOnlySpan<char> body = clean.Slice(0, cleanLen);
            if (body.Length >= 4 &&
                body[0] == 'S' && body[1] == 'T' && body[2] == 'R' && body[3] == 'T')
            {
                body = body.Slice(4);
            }

            if (body.Length == 8)
            {
                if (!TryReadBase32Bits(body, out ulong packed40))
                {
                    return false;
                }

                int profile = (int)((packed40 >> 38) & 0x03UL);
                if (profile == 0)
                {
                    ulong payload34 = packed40 >> 6;
                    uint expectedChk6 = ComputeChecksum(payload34, 6);
                    if (((uint)packed40 & 0x3Fu) != expectedChk6)
                    {
                        return false;
                    }

                    ushort port = (ushort)((payload34 >> 16) & 0xFFFFUL);
                    if (port == 0)
                    {
                        return false;
                    }

                    sessionSalt = (ushort)(payload34 & 0xFFFFUL);
                    endpoint = NetworkEndpoint.LocalhostIPv4(port);
                    return true;
                }
                else
                {
                    ulong payload36 = packed40 >> 4;
                    uint expectedChk4 = ComputeChecksum(payload36, 4);
                    if (((uint)packed40 & 0x0Fu) != expectedChk4)
                    {
                        return false;
                    }

                    ushort port = (ushort)((payload36 >> 18) & 0xFFFFUL);
                    if (port == 0)
                    {
                        return false;
                    }

                    ushort tail = (ushort)((payload36 >> 2) & 0xFFFFUL);
                    sessionSalt = (ushort)(payload36 & 0x03UL);
                    byte c = (byte)(tail >> 8);
                    byte d = (byte)(tail & 0xFF);

                    endpoint = profile switch
                    {
                        1 => NetworkEndpoint.FromIPv4(192, 168, c, d, port),
                        2 => NetworkEndpoint.FromIPv4(10, 0, c, d, port),
                        _ => NetworkEndpoint.FromIPv4(172, 16, c, d, port)
                    };
                    return true;
                }
            }

            if (body.Length == 12)
            {
                if (!TryReadBase32Bits(body, out ulong packed60))
                {
                    return false;
                }

                ulong payload54 = packed60 >> 6;
                uint expectedChk6 = ComputeChecksum(payload54, 6);
                if (((uint)packed60 & 0x3Fu) != expectedChk6)
                {
                    return false;
                }

                uint ipv4 = (uint)((payload54 >> 22) & 0xFFFFFFFFUL);
                ushort port = (ushort)((payload54 >> 6) & 0xFFFFUL);
                if (port == 0)
                {
                    return false;
                }

                sessionSalt = (ushort)(payload54 & 0x3FUL);
                endpoint = NetworkEndpoint.FromIPv4(
                    (byte)(ipv4 >> 24),
                    (byte)(ipv4 >> 16),
                    (byte)(ipv4 >> 8),
                    (byte)ipv4,
                    port);
                return true;
            }

            return false;
        }

        private static string FormatBase32_8(ulong value40)
        {
            Span<char> chars = stackalloc char[14]; // "STRT-XXXX-XXXX"
            chars[0] = 'S';
            chars[1] = 'T';
            chars[2] = 'R';
            chars[3] = 'T';
            chars[4] = '-';
            for (int i = 0; i < 4; i++)
            {
                int shift = 35 - (i * 5);
                chars[5 + i] = CrockfordAlphabet[(int)((value40 >> shift) & 0x1FUL)];
            }
            chars[9] = '-';
            for (int i = 0; i < 4; i++)
            {
                int shift = 15 - (i * 5);
                chars[10 + i] = CrockfordAlphabet[(int)((value40 >> shift) & 0x1FUL)];
            }
            return new string(chars);
        }

        private static string FormatBase32_12(ulong value60)
        {
            Span<char> chars = stackalloc char[19]; // "STRT-XXXX-XXXX-XXXX"
            chars[0] = 'S';
            chars[1] = 'T';
            chars[2] = 'R';
            chars[3] = 'T';
            chars[4] = '-';
            for (int i = 0; i < 4; i++)
            {
                int shift = 55 - (i * 5);
                chars[5 + i] = CrockfordAlphabet[(int)((value60 >> shift) & 0x1FUL)];
            }
            chars[9] = '-';
            for (int i = 0; i < 4; i++)
            {
                int shift = 35 - (i * 5);
                chars[10 + i] = CrockfordAlphabet[(int)((value60 >> shift) & 0x1FUL)];
            }
            chars[14] = '-';
            for (int i = 0; i < 4; i++)
            {
                int shift = 15 - (i * 5);
                chars[15 + i] = CrockfordAlphabet[(int)((value60 >> shift) & 0x1FUL)];
            }
            return new string(chars);
        }

        private static bool TryReadBase32Bits(ReadOnlySpan<char> chars, out ulong value)
        {
            value = 0UL;
            for (int i = 0; i < chars.Length; i++)
            {
                int digit = DecodeCrockfordChar(chars[i]);
                if (digit < 0)
                {
                    return false;
                }

                value = (value << 5) | (uint)digit;
            }
            return true;
        }

        private static int DecodeCrockfordChar(char ch)
        {
            if (ch == 'O') ch = '0';
            else if (ch == 'I' || ch == 'L') ch = '1';

            int idx = CrockfordAlphabet.IndexOf(ch);
            return idx;
        }

        private static uint ComputeChecksum(ulong payload, int bitWidth)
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
