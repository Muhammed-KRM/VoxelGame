#nullable enable
using System;
using System.IO;

namespace Stratocraft.Core.Persistence
{
    /// <summary>
    /// Atomik CRC32 zarfli kayit dosyasi okuma/kurtarma sonucu.
    /// </summary>
    public enum AtomicSaveReadStatus : byte
    {
        Success = 0,
        RecoveredFromBackup = 1,
        NullOrEmptyPath = 2,
        NotFound = 3,
        TruncatedEnvelope = 4,
        InvalidTrailerMagic = 5,
        LengthMismatch = 6,
        ChecksumMismatch = 7,
        IoError = 8
    }

    /// <summary>
    /// Atomik CRC32 zarfli kayit dosyasi yazma sonucu.
    /// </summary>
    public enum AtomicSaveWriteStatus : byte
    {
        Success = 0,
        NullOrEmptyPath = 1,
        TempVerificationFailed = 2,
        IoError = 3
    }

    /// <summary>
    /// Standart IEEE 802.3 (ISO 3309) CRC32 hesaplayicisi (0-GC, yalin C#, Unity bagimsiz).
    /// </summary>
    public static class Crc32
    {
        private const uint Polynomial = 0xEDB88320u;
        private static readonly uint[] s_table = BuildTable();

        private static uint[] BuildTable()
        {
            var table = new uint[256];
            for (uint i = 0; i < 256u; i++)
            {
                uint c = i;
                for (int bit = 0; bit < 8; bit++)
                {
                    c = (c & 1u) != 0u ? (Polynomial ^ (c >> 1)) : (c >> 1);
                }
                table[i] = c;
            }
            return table;
        }

        public static uint Update(uint runningCrc, ReadOnlySpan<byte> data)
        {
            uint crc = runningCrc;
            uint[] table = s_table;
            for (int i = 0; i < data.Length; i++)
            {
                crc = table[(crc ^ data[i]) & 0xFFu] ^ (crc >> 8);
            }
            return crc;
        }

        public static uint Finalize(uint runningCrc) => runningCrc ^ 0xFFFFFFFFu;

        public static uint Compute(ReadOnlySpan<byte> data)
            => Finalize(Update(0xFFFFFFFFu, data));

        public static uint ComputeStream(Stream stream, long byteCount)
        {
            if (stream == null) throw new ArgumentNullException(nameof(stream));
            if (byteCount < 0) throw new ArgumentOutOfRangeException(nameof(byteCount));

            uint crc = 0xFFFFFFFFu;
            byte[] buffer = new byte[System.Math.Min(16384, (int)System.Math.Max(1L, System.Math.Min(byteCount, 16384L)))];
            long remaining = byteCount;
            while (remaining > 0)
            {
                int toRead = (int)System.Math.Min(buffer.Length, remaining);
                int read = stream.Read(buffer, 0, toRead);
                if (read <= 0)
                {
                    throw new EndOfStreamException("CRC32 akisi beklenenden erken sona erdi.");
                }
                crc = Update(crc, buffer.AsSpan(0, read));
                remaining -= read;
            }
            return Finalize(crc);
        }
    }

    /// <summary>
    /// Guvenli atomik dosya yazici ve CRC32 dogrulamali okuyucu:
    /// .tmp yaz -&gt; fsync (Flush(true)) -&gt; CRC32 trailer + istege bagli geri okuma dogrulamasi -&gt; .bak yedek -&gt; File.Replace / fallback move.
    /// Bozuk veya kesik dosya durumunda son saglam kayit dosyasi ve .bak ASLA silinmez.
    /// </summary>
    public static class AtomicSaveFileHelper
    {
        /// <summary>Kuyruk imzasi: 'CRC3' (little-endian).</summary>
        public const uint TrailerMagic = 0x33435243u;

        /// <summary>
        /// Trailer duzeni (16 byte): [uint payloadLength][uint versionTag][uint crc32][uint trailerMagic].
        /// </summary>
        public const int TrailerByteLength = 16;

        public static bool IsReadableSuccess(AtomicSaveReadStatus status)
            => status == AtomicSaveReadStatus.Success || status == AtomicSaveReadStatus.RecoveredFromBackup;

        public static string GetTempPath(string targetPath) => targetPath + ".tmp";
        public static string GetBackupPath(string targetPath) => targetPath + ".bak";

        /// <summary>
        /// Ham payload baytlarinin sonuna 16-byte CRC32 kuyruk zarfini ekler.
        /// </summary>
        public static byte[] WrapWithTrailer(ReadOnlySpan<byte> payload, uint versionTag = 1u)
        {
            byte[] wrapped = new byte[payload.Length + TrailerByteLength];
            payload.CopyTo(wrapped.AsSpan(0, payload.Length));
            WriteTrailerBytes(wrapped.AsSpan(payload.Length, TrailerByteLength), (uint)payload.Length, versionTag, Crc32.Compute(payload));
            return wrapped;
        }

        /// <summary>
        /// Bellek ici ham dosya baytlarindan CRC32 kuyruk zarfini dogrular ve payload dilimini doner.
        /// </summary>
        public static bool TryStripAndVerifyTrailer(
            ReadOnlySpan<byte> rawFileBytes,
            out ReadOnlySpan<byte> payload,
            out uint versionTag,
            out AtomicSaveReadStatus status)
        {
            payload = default;
            versionTag = 0u;

            if (rawFileBytes.Length < TrailerByteLength)
            {
                status = AtomicSaveReadStatus.TruncatedEnvelope;
                return false;
            }

            int payloadLen = rawFileBytes.Length - TrailerByteLength;
            ReadOnlySpan<byte> trailer = rawFileBytes.Slice(payloadLen, TrailerByteLength);

            uint storedLen = ReadUInt32LE(trailer, 0);
            uint storedVersion = ReadUInt32LE(trailer, 4);
            uint storedCrc = ReadUInt32LE(trailer, 8);
            uint storedMagic = ReadUInt32LE(trailer, 12);

            if (storedMagic != TrailerMagic)
            {
                status = AtomicSaveReadStatus.InvalidTrailerMagic;
                return false;
            }

            if ((long)storedLen != payloadLen)
            {
                status = AtomicSaveReadStatus.LengthMismatch;
                return false;
            }

            ReadOnlySpan<byte> candidatePayload = rawFileBytes.Slice(0, payloadLen);
            uint actualCrc = Crc32.Compute(candidatePayload);
            if (actualCrc != storedCrc)
            {
                status = AtomicSaveReadStatus.ChecksumMismatch;
                return false;
            }

            payload = candidatePayload;
            versionTag = storedVersion;
            status = AtomicSaveReadStatus.Success;
            return true;
        }

        /// <summary>
        /// Payload baytlarini .tmp -&gt; fsync -&gt; CRC32 verify -&gt; .bak -&gt; File.Replace zinciriyle atomik olarak diske yazar.
        /// </summary>
        public static AtomicSaveWriteStatus WriteAllBytesAtomic(
            string targetPath,
            ReadOnlySpan<byte> payload,
            out string error,
            uint versionTag = 1u,
            bool createBackup = true,
            bool verifyTempBeforeCommit = true)
        {
            error = string.Empty;
            if (string.IsNullOrWhiteSpace(targetPath))
            {
                error = "Hedef kayit yolu bos.";
                return AtomicSaveWriteStatus.NullOrEmptyPath;
            }

            string tmpPath = GetTempPath(targetPath);
            string bakPath = GetBackupPath(targetPath);

            try
            {
                string? dir = Path.GetDirectoryName(targetPath);
                if (!string.IsNullOrEmpty(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                uint crc = Crc32.Compute(payload);
                Span<byte> trailer = stackalloc byte[TrailerByteLength];
                WriteTrailerBytes(trailer, (uint)payload.Length, versionTag, crc);

                using (var fs = new FileStream(tmpPath, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    if (payload.Length > 0)
                    {
                        byte[] tempCopy = payload.ToArray();
                        fs.Write(tempCopy, 0, tempCopy.Length);
                    }
                    byte[] trailerCopy = trailer.ToArray();
                    fs.Write(trailerCopy, 0, TrailerByteLength);
                    fs.Flush(flushToDisk: true);
                }

                if (verifyTempBeforeCommit && !VerifyFileOnDisk(tmpPath, out _, out _, out AtomicSaveReadStatus verifyStatus))
                {
                    SafeDeleteTemp(tmpPath);
                    error = $"Gecici kayit dogrulamasi basarisiz: {verifyStatus}";
                    return AtomicSaveWriteStatus.TempVerificationFailed;
                }

                CommitTempFileAtomic(tmpPath, targetPath, bakPath, createBackup);
                return AtomicSaveWriteStatus.Success;
            }
            catch (Exception ex)
            {
                SafeDeleteTemp(tmpPath);
                error = ex.Message;
                return AtomicSaveWriteStatus.IoError;
            }
        }

        /// <summary>
        /// BinaryWriter geri cagrimiyla buyuk akislari ara dev dizi ayirmadan .tmp dosyasina yazar,
        /// CRC32 kuyruk zarfini hesaplayip dogrular ve atomik olarak hedefe alir.
        /// </summary>
        public static AtomicSaveWriteStatus WriteStreamAtomic(
            string targetPath,
            Action<BinaryWriter> writePayload,
            out string error,
            uint versionTag = 1u,
            bool createBackup = true,
            bool verifyTempBeforeCommit = true)
        {
            if (writePayload == null) throw new ArgumentNullException(nameof(writePayload));

            error = string.Empty;
            if (string.IsNullOrWhiteSpace(targetPath))
            {
                error = "Hedef kayit yolu bos.";
                return AtomicSaveWriteStatus.NullOrEmptyPath;
            }

            string tmpPath = GetTempPath(targetPath);
            string bakPath = GetBackupPath(targetPath);

            try
            {
                string? dir = Path.GetDirectoryName(targetPath);
                if (!string.IsNullOrEmpty(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                using (var fs = new FileStream(tmpPath, FileMode.Create, FileAccess.ReadWrite, FileShare.None))
                {
                    using (var bw = new BinaryWriter(fs, System.Text.Encoding.UTF8, leaveOpen: true))
                    {
                        writePayload(bw);
                        bw.Flush();
                    }

                    long payloadLength = fs.Position;
                    if (payloadLength < 0 || payloadLength > uint.MaxValue)
                    {
                        throw new InvalidDataException($"Kayit govde boyutu sinir disi: {payloadLength}");
                    }

                    fs.Position = 0;
                    uint crc = Crc32.ComputeStream(fs, payloadLength);
                    fs.Position = payloadLength;

                    Span<byte> trailer = stackalloc byte[TrailerByteLength];
                    WriteTrailerBytes(trailer, (uint)payloadLength, versionTag, crc);
                    for (int i = 0; i < TrailerByteLength; i++)
                    {
                        fs.WriteByte(trailer[i]);
                    }
                    fs.Flush(flushToDisk: true);
                }

                if (verifyTempBeforeCommit && !VerifyFileOnDisk(tmpPath, out _, out _, out AtomicSaveReadStatus verifyStatus))
                {
                    SafeDeleteTemp(tmpPath);
                    error = $"Gecici kayit dogrulamasi basarisiz: {verifyStatus}";
                    return AtomicSaveWriteStatus.TempVerificationFailed;
                }

                CommitTempFileAtomic(tmpPath, targetPath, bakPath, createBackup);
                return AtomicSaveWriteStatus.Success;
            }
            catch (Exception ex)
            {
                SafeDeleteTemp(tmpPath);
                error = ex.Message;
                return AtomicSaveWriteStatus.IoError;
            }
        }

        /// <summary>
        /// Kayit dosyasinin CRC32 zarfini diske dokunmadan dogrular.
        /// </summary>
        public static bool VerifyFileOnDisk(
            string path,
            out uint payloadLength,
            out uint versionTag,
            out AtomicSaveReadStatus status)
        {
            payloadLength = 0u;
            versionTag = 0u;

            if (string.IsNullOrWhiteSpace(path))
            {
                status = AtomicSaveReadStatus.NullOrEmptyPath;
                return false;
            }
            if (!File.Exists(path))
            {
                status = AtomicSaveReadStatus.NotFound;
                return false;
            }

            try
            {
                using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                if (fs.Length < TrailerByteLength)
                {
                    status = AtomicSaveReadStatus.TruncatedEnvelope;
                    return false;
                }

                long payloadLenLong = fs.Length - TrailerByteLength;
                fs.Position = payloadLenLong;

                byte[] trailer = new byte[TrailerByteLength];
                int read = 0;
                while (read < TrailerByteLength)
                {
                    int n = fs.Read(trailer, read, TrailerByteLength - read);
                    if (n <= 0)
                    {
                        status = AtomicSaveReadStatus.TruncatedEnvelope;
                        return false;
                    }
                    read += n;
                }

                uint storedLen = ReadUInt32LE(trailer, 0);
                uint storedVersion = ReadUInt32LE(trailer, 4);
                uint storedCrc = ReadUInt32LE(trailer, 8);
                uint storedMagic = ReadUInt32LE(trailer, 12);

                if (storedMagic != TrailerMagic)
                {
                    status = AtomicSaveReadStatus.InvalidTrailerMagic;
                    return false;
                }
                if ((long)storedLen != payloadLenLong)
                {
                    status = AtomicSaveReadStatus.LengthMismatch;
                    return false;
                }

                fs.Position = 0;
                uint actualCrc = Crc32.ComputeStream(fs, payloadLenLong);
                if (actualCrc != storedCrc)
                {
                    status = AtomicSaveReadStatus.ChecksumMismatch;
                    return false;
                }

                payloadLength = storedLen;
                versionTag = storedVersion;
                status = AtomicSaveReadStatus.Success;
                return true;
            }
            catch (Exception)
            {
                status = AtomicSaveReadStatus.IoError;
                return false;
            }
        }

        /// <summary>
        /// Hedef kayit dosyasini CRC32 dogrulamasiyla okur. Hedef bozuk/kesik/eksikse ve izin verilmisse .bak yedegine guvenle doner.
        /// Mevcut hedef veya .bak dosyasi ASLA silinmez.
        /// </summary>
        public static bool TryReadVerified(
            string targetPath,
            out byte[] payload,
            out uint versionTag,
            out AtomicSaveReadStatus status,
            bool allowBackupFallback = true)
        {
            payload = Array.Empty<byte>();
            versionTag = 0u;

            if (string.IsNullOrWhiteSpace(targetPath))
            {
                status = AtomicSaveReadStatus.NullOrEmptyPath;
                return false;
            }

            if (TryReadSingleVerifiedFile(targetPath, out payload, out versionTag, out status))
            {
                return true;
            }

            AtomicSaveReadStatus primaryStatus = status;
            if (allowBackupFallback)
            {
                string bakPath = GetBackupPath(targetPath);
                if (File.Exists(bakPath) &&
                    TryReadSingleVerifiedFile(bakPath, out byte[] bakPayload, out uint bakVersion, out _))
                {
                    payload = bakPayload;
                    versionTag = bakVersion;
                    status = AtomicSaveReadStatus.RecoveredFromBackup;
                    return true;
                }
            }

            payload = Array.Empty<byte>();
            versionTag = 0u;
            status = primaryStatus;
            return false;
        }

        /// <summary>
        /// Kayit dosyasini dogrudan CRC32 zarfiyla (veya eski zarfsiz uyumluluk icin istege bagli ham bayt olarak) okur.
        /// </summary>
        public static bool TryReadVerifiedWithLegacyFallback(
            string targetPath,
            out byte[] payload,
            out uint versionTag,
            out AtomicSaveReadStatus status,
            out bool isLegacyUnwrapped,
            bool allowBackupFallback = true,
            bool allowLegacyUnwrapped = true)
        {
            isLegacyUnwrapped = false;
            if (TryReadVerified(targetPath, out payload, out versionTag, out status, allowBackupFallback))
            {
                return true;
            }

            if (allowLegacyUnwrapped &&
                status == AtomicSaveReadStatus.InvalidTrailerMagic &&
                File.Exists(targetPath))
            {
                try
                {
                    payload = File.ReadAllBytes(targetPath);
                    versionTag = 0u;
                    isLegacyUnwrapped = true;
                    status = AtomicSaveReadStatus.Success;
                    return true;
                }
                catch (Exception)
                {
                    payload = Array.Empty<byte>();
                    status = AtomicSaveReadStatus.IoError;
                    return false;
                }
            }

            return false;
        }

        private static bool TryReadSingleVerifiedFile(
            string path,
            out byte[] payload,
            out uint versionTag,
            out AtomicSaveReadStatus status)
        {
            payload = Array.Empty<byte>();
            versionTag = 0u;

            if (!File.Exists(path))
            {
                status = AtomicSaveReadStatus.NotFound;
                return false;
            }

            try
            {
                byte[] raw = File.ReadAllBytes(path);
                if (!TryStripAndVerifyTrailer(raw, out ReadOnlySpan<byte> slice, out versionTag, out status))
                {
                    return false;
                }

                payload = slice.ToArray();
                return true;
            }
            catch (Exception)
            {
                status = AtomicSaveReadStatus.IoError;
                return false;
            }
        }

        private static void CommitTempFileAtomic(string tmpPath, string targetPath, string bakPath, bool createBackup)
        {
            if (File.Exists(targetPath))
            {
                try
                {
                    File.Replace(
                        tmpPath,
                        targetPath,
                        createBackup ? bakPath : null,
                        ignoreMetadataErrors: true);
                    return;
                }
                catch (Exception replaceEx) when (
                    replaceEx is PlatformNotSupportedException ||
                    replaceEx is NotSupportedException ||
                    replaceEx is IOException)
                {
                    // Fallback: mevcut hedefi .bak'a tasi, .tmp'yi hedefe tasi; basarisiz olursa .bak'i geri al.
                    bool movedTargetToBackup = false;
                    try
                    {
                        if (createBackup)
                        {
                            if (File.Exists(bakPath))
                            {
                                File.Delete(bakPath);
                            }
                            File.Move(targetPath, bakPath);
                            movedTargetToBackup = true;
                        }
                        else
                        {
                            File.Delete(targetPath);
                        }

                        File.Move(tmpPath, targetPath);
                        return;
                    }
                    catch
                    {
                        if (movedTargetToBackup && File.Exists(bakPath) && !File.Exists(targetPath))
                        {
                            try { File.Move(bakPath, targetPath); } catch { }
                        }
                        throw;
                    }
                }
            }

            File.Move(tmpPath, targetPath);
        }

        private static void SafeDeleteTemp(string tmpPath)
        {
            try
            {
                if (File.Exists(tmpPath))
                {
                    File.Delete(tmpPath);
                }
            }
            catch
            {
                // Gecici dosya temizlenemese bile ana kayit ve .bak korunur.
            }
        }

        private static void WriteTrailerBytes(Span<byte> dst, uint payloadLength, uint versionTag, uint crc32)
        {
            WriteUInt32LE(dst, 0, payloadLength);
            WriteUInt32LE(dst, 4, versionTag);
            WriteUInt32LE(dst, 8, crc32);
            WriteUInt32LE(dst, 12, TrailerMagic);
        }

        private static void WriteUInt32LE(Span<byte> dst, int offset, uint value)
        {
            dst[offset] = (byte)(value & 0xFFu);
            dst[offset + 1] = (byte)((value >> 8) & 0xFFu);
            dst[offset + 2] = (byte)((value >> 16) & 0xFFu);
            dst[offset + 3] = (byte)((value >> 24) & 0xFFu);
        }

        private static uint ReadUInt32LE(ReadOnlySpan<byte> src, int offset)
        {
            return (uint)src[offset]
                   | ((uint)src[offset + 1] << 8)
                   | ((uint)src[offset + 2] << 16)
                   | ((uint)src[offset + 3] << 24);
        }
    }
}
