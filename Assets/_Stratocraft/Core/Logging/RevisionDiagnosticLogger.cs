#nullable enable
using System;

namespace Stratocraft.Core.Logging
{
    public enum RevisionLogSeverity : byte
    {
        Event = 0,
        Warning = 1,
        Anomaly = 2
    }

    /// <summary>
    /// 0-GC halka tamponda (ring buffer) saklanan ayrik revizyon tanilama kaydi.
    /// </summary>
    public readonly struct RevisionLogEntry
    {
        public readonly long Sequence;
        public readonly RevisionLogSeverity Severity;
        public readonly string Tag;
        public readonly string FunctionName;
        public readonly string Details;
        public readonly string FormattedMessage;

        public RevisionLogEntry(
            long sequence,
            RevisionLogSeverity severity,
            string tag,
            string functionName,
            string details,
            string formattedMessage)
        {
            Sequence = sequence;
            Severity = severity;
            Tag = tag;
            FunctionName = functionName;
            Details = details;
            FormattedMessage = formattedMessage;
        }
    }

    /// <summary>
    /// Revizyon Faz R1..R7 icin ayrik durum degisimlerini, reddedilmeleri ve anomalileri kaydeden
    /// merkezi tanilama gunlukcusu. Idle karelerde ASLA cagrilmaz; sabit 256 kapasiteli halka tampon
    /// uzerinden 0-GC son kayit incelemesi ve birim testleri icin <see cref="TestSink"/> kancasi sunar.
    /// </summary>
    public static class RevisionDiagnosticLogger
    {
        public const int RingBufferCapacity = 256;

        public static bool Enabled = true;
        public static bool ForwardToUnityConsole = true;
        public static Action<string>? TestSink;

        private static readonly object s_Lock = new object();
        private static readonly RevisionLogEntry[] s_RingBuffer = new RevisionLogEntry[RingBufferCapacity];
        private static int s_WriteIndex;
        private static int s_Count;
        private static long s_TotalSequence;

        public static int BufferedCount
        {
            get
            {
                lock (s_Lock)
                {
                    return s_Count;
                }
            }
        }

        public static long TotalSequence
        {
            get
            {
                lock (s_Lock)
                {
                    return s_TotalSequence;
                }
            }
        }

        public static void Clear()
        {
            lock (s_Lock)
            {
                Array.Clear(s_RingBuffer, 0, s_RingBuffer.Length);
                s_WriteIndex = 0;
                s_Count = 0;
                s_TotalSequence = 0;
            }
        }

        /// <summary>
        /// Yalnizca ayrik olaylarda, durum gecislerinde ve kural redlerinde cagrilir.
        /// Unity konsolunda temiz bilgi satiri (0 Warning / 0 Error) olarak iletilir.
        /// </summary>
        public static void LogEvent(string tag, string fn, string details)
        {
            if (!Enabled) return;
            EmitInternal(RevisionLogSeverity.Event, tag, fn, details, logErrorInUnity: false);
        }

        /// <summary>
        /// Ayrik uyari bildirimleri icin opsiyonel giris noktasi.
        /// </summary>
        public static void LogWarning(string tag, string fn, string details)
        {
            if (!Enabled) return;
            EmitInternal(RevisionLogSeverity.Warning, tag, fn, details, logErrorInUnity: false);
        }

        /// <summary>
        /// Beklenmeyen veri/sozlesme anomalilerinde cagrilir.
        /// </summary>
        public static void LogAnomaly(string tag, string fn, string details)
        {
            if (!Enabled) return;
            EmitInternal(RevisionLogSeverity.Anomaly, tag, fn, details, logErrorInUnity: false);
        }

        /// <summary>
        /// Kritik veri/sozlesme ihlallerini hata seviyesinde isaretler.
        /// </summary>
        public static void LogAnomaly(string tag, string fn, string details, bool logAsError)
        {
            if (!Enabled) return;
            EmitInternal(RevisionLogSeverity.Anomaly, tag, fn, details, logErrorInUnity: logAsError);
        }

        /// <summary>
        /// Halka tampondaki kayitlari en eskiden en yeniye dogru 0-GC hedef Span icine kopyalar.
        /// </summary>
        public static int CopyRecentEntries(Span<RevisionLogEntry> destination)
        {
            if (destination.IsEmpty) return 0;

            lock (s_Lock)
            {
                int toCopy = System.Math.Min(s_Count, destination.Length);
                if (toCopy <= 0) return 0;

                int oldestIndex = s_Count < RingBufferCapacity
                    ? 0
                    : s_WriteIndex;
                int startOffset = s_Count - toCopy;

                for (int i = 0; i < toCopy; i++)
                {
                    int idx = (oldestIndex + startOffset + i) % RingBufferCapacity;
                    destination[i] = s_RingBuffer[idx];
                }

                return toCopy;
            }
        }

        /// <summary>
        /// En yeni kayittan geriye dogru (0 = en son kayit) 0-GC tekil okuma yapar.
        /// </summary>
        public static bool TryGetFromNewest(int offsetFromNewest, out RevisionLogEntry entry)
        {
            lock (s_Lock)
            {
                if (offsetFromNewest < 0 || offsetFromNewest >= s_Count)
                {
                    entry = default;
                    return false;
                }

                int idx = (s_WriteIndex - 1 - offsetFromNewest + RingBufferCapacity * 2) % RingBufferCapacity;
                entry = s_RingBuffer[idx];
                return true;
            }
        }

        private static void EmitInternal(
            RevisionLogSeverity severity,
            string tag,
            string fn,
            string details,
            bool logErrorInUnity)
        {
            string safeTag = NormalizeTag(tag);
            string safeFn = string.IsNullOrEmpty(fn) ? "UnknownFn" : fn;
            string safeDetails = details ?? string.Empty;
            string prefix = severity == RevisionLogSeverity.Anomaly ? "[ANOMALY]" : string.Empty;
            string formatted = prefix.Length > 0
                ? $"{safeTag}{prefix} fn={safeFn} | {safeDetails}"
                : $"{safeTag} fn={safeFn} | {safeDetails}";

            Action<string>? sinkSnapshot;
            lock (s_Lock)
            {
                long seq = ++s_TotalSequence;
                s_RingBuffer[s_WriteIndex] = new RevisionLogEntry(
                    seq,
                    severity,
                    safeTag,
                    safeFn,
                    safeDetails,
                    formatted);
                s_WriteIndex = (s_WriteIndex + 1) % RingBufferCapacity;
                if (s_Count < RingBufferCapacity)
                {
                    s_Count++;
                }
                sinkSnapshot = TestSink;
            }

            sinkSnapshot?.Invoke(formatted);

#if UNITY_5_3_OR_NEWER
            if (ForwardToUnityConsole)
            {
                if (severity == RevisionLogSeverity.Anomaly)
                {
                    if (logErrorInUnity)
                        UnityEngine.Debug.LogError(formatted);
                    else
                        UnityEngine.Debug.LogWarning(formatted);
                }
                else if (severity == RevisionLogSeverity.Warning)
                {
                    UnityEngine.Debug.LogWarning(formatted);
                }
                else
                {
                    UnityEngine.Debug.Log(formatted);
                }
            }
#endif
        }

        private static string NormalizeTag(string? rawTag)
        {
            if (string.IsNullOrWhiteSpace(rawTag))
                return "[REV-DIAG]";

            string trimmed = rawTag.Trim();
            if (trimmed.Length >= 2 && trimmed[0] == '[' && trimmed[trimmed.Length - 1] == ']')
                return trimmed;

            return $"[{trimmed}]";
        }
    }
}
