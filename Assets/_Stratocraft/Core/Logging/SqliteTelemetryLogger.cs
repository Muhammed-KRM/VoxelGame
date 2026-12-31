#nullable enable
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;
using Stratocraft.Contracts.Telemetry;
using Stratocraft.Core.NativeBridge;

namespace Stratocraft.Core.Logging
{
    /// <summary>
    /// Bolum 2.4 ve 4.13.4'te tanimlanan Zorunlu 3 Katmanli Fail-Safe SQLite WAL Telemetri Loglayicisi.
    /// Ana oyun dongusunu (Main Thread) asla bloklamaz: kayitlari 10.000 kapasiteli sinirli kuyruga birakir
    /// ve arka plan yazici is parcaciginda toplu TRANSACTION olarak telemetry_logs.db + donen .log dosyasina yazar.
    /// </summary>
    public sealed class SqliteTelemetryLogger : IGameLogService
    {
        private const int MaxQueueCapacity = 10000;

        private enum LogLayer : byte
        {
            NetworkAction = 1,
            FunctionError = 2,
            SimulationPipeline = 3
        }

        private readonly struct TelemetryEntry
        {
            public readonly LogLayer Layer;
            public readonly string CreatedAtUtc;
            public readonly string TraceId;
            public readonly ulong PlayerId;
            public readonly string PrimaryKeyOrCode;
            public readonly string SecondaryStageOrMember;
            public readonly string FileOrStatus;
            public readonly int LineOrStatusCode;
            public readonly long DurationMicroseconds;
            public readonly string SanitizedMessage;
            public readonly string SanitizedContext;

            public TelemetryEntry(
                LogLayer layer,
                string createdAtUtc,
                string traceId,
                ulong playerId,
                string primaryKeyOrCode,
                string secondaryStageOrMember,
                string fileOrStatus,
                int lineOrStatusCode,
                long durationMicroseconds,
                string sanitizedMessage,
                string sanitizedContext)
            {
                Layer = layer;
                CreatedAtUtc = createdAtUtc;
                TraceId = traceId;
                PlayerId = playerId;
                PrimaryKeyOrCode = primaryKeyOrCode;
                SecondaryStageOrMember = secondaryStageOrMember;
                FileOrStatus = fileOrStatus;
                LineOrStatusCode = lineOrStatusCode;
                DurationMicroseconds = durationMicroseconds;
                SanitizedMessage = sanitizedMessage;
                SanitizedContext = sanitizedContext;
            }
        }

        private readonly struct ActivePipelineSpan
        {
            public readonly ulong TraceId;
            public readonly string SystemName;
            public readonly string StageName;
            public readonly long StartTimestampTicks;

            public ActivePipelineSpan(ulong traceId, string systemName, string stageName, long startTimestampTicks)
            {
                TraceId = traceId;
                SystemName = systemName;
                StageName = stageName;
                StartTimestampTicks = startTimestampTicks;
            }
        }

        private readonly ConcurrentQueue<TelemetryEntry> _queue = new ConcurrentQueue<TelemetryEntry>();
        private readonly ConcurrentQueue<ActionTraceEvent> _adHocActionTraces = new ConcurrentQueue<ActionTraceEvent>();
        private readonly ConcurrentDictionary<long, ActivePipelineSpan> _activeSpans =
            new ConcurrentDictionary<long, ActivePipelineSpan>();
        private readonly AutoResetEvent _wakeSignal = new AutoResetEvent(false);
        private readonly ManualResetEventSlim _idleSignal = new ManualResetEventSlim(true);
        private readonly string _sqliteDbPath;
        private readonly string _rollingTextLogPath;
        private readonly Thread _writerThread;

        private IntPtr _dbHandle;
        private int _queuedCount;
        private long _nextPipelineId;
        private volatile bool _isDisposing;
        private volatile ActionTraceRingBuffer? _attachedActionTrace;

        /// <summary>SQLite WAL veritabani dosya yolu.</summary>
        public string DatabasePath => _sqliteDbPath;

        /// <summary>
        /// Verilen kayit klasoru altinda telemetry_logs.db (SQLite WAL) ve donen metin logunu baslatir.
        /// </summary>
        public SqliteTelemetryLogger(string saveDirectoryPath)
        {
            string baseDir = string.IsNullOrWhiteSpace(saveDirectoryPath)
                ? Path.Combine(".", "saves", "default_world")
                : saveDirectoryPath;

            Directory.CreateDirectory(baseDir);
            string textLogDir = Path.Combine(baseDir, "logs");
            Directory.CreateDirectory(textLogDir);

            _sqliteDbPath = Path.Combine(baseDir, "telemetry_logs.db");
            string dateStamp = DateTime.UtcNow.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
            _rollingTextLogPath = Path.Combine(textLogDir, $"stratocraft-{dateStamp}.log");
            RotateOversizedLogFileIfNeeded(_sqliteDbPath, 64L * 1024L * 1024L, rotateWalCompanions: true);
            RotateOversizedLogFileIfNeeded(_rollingTextLogPath, 32L * 1024L * 1024L, rotateWalCompanions: false);

            try
            {
                StratocraftNativeBindings.TelemetryOpenWalDb(_sqliteDbPath, out _dbHandle);
                EnsureActionTracesTableSchema();
            }
            catch
            {
                _dbHandle = IntPtr.Zero;
            }

            _writerThread = new Thread(BackgroundWriterLoop)
            {
                Name = "StratocraftTelemetryWalWriter",
                IsBackground = true
            };
            _writerThread.Start();
        }

        /// <inheritdoc />
        public void LogNetworkAction(
            ulong traceId,
            ulong playerId,
            string actionType,
            string payloadSummary,
            int statusCode)
        {
            try
            {
                EnqueueNonBlocking(new TelemetryEntry(
                    LogLayer.NetworkAction,
                    UtcNowIso(),
                    FormatTraceId(traceId),
                    playerId,
                    SensitiveDataMasker.Mask(actionType, maskIpAddresses: false),
                    string.Empty,
                    string.Empty,
                    statusCode,
                    0L,
                    SensitiveDataMasker.Mask(payloadSummary),
                    string.Empty));
            }
            catch
            {
                // Fail-safe kurali: loglama hatasi oyun dongusunu asla durdurmaz.
            }
        }

        /// <inheritdoc />
        public void LogFunctionError(
            string errorCode,
            Exception? ex,
            string? contextJson = null,
            ulong traceId = 0,
            [CallerMemberName] string member = "",
            [CallerFilePath] string file = "",
            [CallerLineNumber] int line = 0)
        {
            try
            {
                string shortFile = string.IsNullOrEmpty(file) ? "unknown" : Path.GetFileName(file);
                string rawMsg = ex != null ? $"{ex.GetType().Name}: {ex.Message}" : errorCode;
                EnqueueNonBlocking(new TelemetryEntry(
                    LogLayer.FunctionError,
                    UtcNowIso(),
                    FormatTraceId(traceId),
                    0UL,
                    errorCode ?? "UNKNOWN_ERR",
                    member ?? string.Empty,
                    shortFile,
                    line,
                    0L,
                    SensitiveDataMasker.Mask(rawMsg),
                    SensitiveDataMasker.Mask(contextJson)));
            }
            catch
            {
                // Fail-safe
            }
        }

        /// <inheritdoc />
        public long LogPipelineStart(
            ulong traceId,
            string systemName,
            string stageName,
            string? inputMetaJson = null)
        {
            try
            {
                long spanId = Interlocked.Increment(ref _nextPipelineId);
                _activeSpans[spanId] = new ActivePipelineSpan(
                    traceId,
                    systemName ?? "UnknownSystem",
                    stageName ?? "Start",
                    Stopwatch.GetTimestamp());

                EnqueueNonBlocking(new TelemetryEntry(
                    LogLayer.SimulationPipeline,
                    UtcNowIso(),
                    FormatTraceId(traceId),
                    0UL,
                    systemName ?? "UnknownSystem",
                    stageName ?? "Start",
                    "STARTED",
                    0,
                    0L,
                    string.Empty,
                    SensitiveDataMasker.Mask(inputMetaJson)));
                return spanId;
            }
            catch
            {
                return -1L;
            }
        }

        /// <inheritdoc />
        public void LogPipelineEnd(long pipelineLogId, string? outputMetaJson = null)
        {
            try
            {
                if (!_activeSpans.TryRemove(pipelineLogId, out ActivePipelineSpan span))
                {
                    return;
                }

                long elapsedTicks = Stopwatch.GetTimestamp() - span.StartTimestampTicks;
                long elapsedMicros = (elapsedTicks * 1_000_000L) / Stopwatch.Frequency;

                EnqueueNonBlocking(new TelemetryEntry(
                    LogLayer.SimulationPipeline,
                    UtcNowIso(),
                    FormatTraceId(span.TraceId),
                    0UL,
                    span.SystemName,
                    span.StageName,
                    "COMPLETED",
                    0,
                    elapsedMicros,
                    string.Empty,
                    SensitiveDataMasker.Mask(outputMetaJson)));
            }
            catch
            {
                // Fail-safe
            }
        }

        /// <inheritdoc />
        public void LogPipelineWarning(
            ulong traceId,
            string systemName,
            string stageName,
            string warningMessage)
        {
            try
            {
                EnqueueNonBlocking(new TelemetryEntry(
                    LogLayer.SimulationPipeline,
                    UtcNowIso(),
                    FormatTraceId(traceId),
                    0UL,
                    systemName ?? "UnknownSystem",
                    stageName ?? "Warning",
                    "WARNING",
                    0,
                    0L,
                    string.Empty,
                    SensitiveDataMasker.Mask(warningMessage)));
            }
            catch
            {
                // Fail-safe
            }
        }

        /// <summary>
        /// Sifir-GC ActionTraceRingBuffer kaynagini arka plan SQLite WAL yazicisina baglar.
        /// </summary>
        public void AttachActionTraceBuffer(ActionTraceRingBuffer? ringBuffer)
        {
            _attachedActionTrace = ringBuffer;
            if (ringBuffer != null && ringBuffer.PendingFlushCount > 0)
            {
                _idleSignal.Reset();
                _wakeSignal.Set();
            }
        }

        /// <summary>
        /// Verilen (veya bagli olan) ActionTraceRingBuffer icindeki bekleyen tum olaylari
        /// action_traces SQLite WAL tablosuna ve donen .log dosyasina bosaltir.
        /// </summary>
        public void FlushActionTraces(ActionTraceRingBuffer? ringBuffer = null, int timeoutMilliseconds = 2000)
        {
            if (ringBuffer != null && !ReferenceEquals(ringBuffer, _attachedActionTrace))
            {
                if (_attachedActionTrace == null)
                {
                    _attachedActionTrace = ringBuffer;
                }
                else
                {
                    Span<ActionTraceEvent> scratch = stackalloc ActionTraceEvent[128];
                    while (true)
                    {
                        int drained = ringBuffer.DrainUnflushed(scratch, out _);
                        if (drained <= 0)
                        {
                            break;
                        }

                        for (int i = 0; i < drained; i++)
                        {
                            _adHocActionTraces.Enqueue(scratch[i]);
                        }
                    }
                }
            }

            Flush(timeoutMilliseconds);
        }

        /// <inheritdoc />
        public void Flush(int timeoutMilliseconds = 2000)
        {
            if (HasPendingWork())
            {
                _idleSignal.Reset();
            }

            _wakeSignal.Set();
            _idleSignal.Wait(timeoutMilliseconds);
        }

        /// <summary>Birim testleri ve F3 telemetri sayaclari icin tablo satir sayisini okur.</summary>
        public long GetLoggedRowCount(string tableName)
        {
            Flush();
            if (_dbHandle == IntPtr.Zero || string.IsNullOrWhiteSpace(tableName))
            {
                return 0L;
            }

            string safeTable = tableName.Replace(";", string.Empty).Replace("'", string.Empty);
            return StratocraftNativeBindings.TelemetryQueryScalarInt64(
                _dbHandle,
                $"SELECT COUNT(*) FROM {safeTable};");
        }

        /// <inheritdoc />
        public void Dispose()
        {
            if (_isDisposing)
            {
                return;
            }

            _isDisposing = true;
            _wakeSignal.Set();
            if (_writerThread.IsAlive)
            {
                _writerThread.Join(millisecondsTimeout: 2500);
            }

            if (_dbHandle != IntPtr.Zero)
            {
                try
                {
                    StratocraftNativeBindings.TelemetryCloseDb(_dbHandle);
                }
                catch
                {
                    // Fail-safe
                }
                _dbHandle = IntPtr.Zero;
            }

            _wakeSignal.Dispose();
            _idleSignal.Dispose();
        }

        private void EnqueueNonBlocking(in TelemetryEntry entry)
        {
            if (_isDisposing)
            {
                return;
            }

            if (Interlocked.Increment(ref _queuedCount) > MaxQueueCapacity)
            {
                Interlocked.Decrement(ref _queuedCount);
                return;
            }

            _idleSignal.Reset();
            _queue.Enqueue(entry);
            _wakeSignal.Set();
        }

        private bool HasPendingWork()
        {
            if (!_queue.IsEmpty || !_adHocActionTraces.IsEmpty)
            {
                return true;
            }

            ActionTraceRingBuffer? attached = _attachedActionTrace;
            return attached != null && attached.PendingFlushCount > 0;
        }

        private void EnsureActionTracesTableSchema()
        {
            if (_dbHandle == IntPtr.Zero)
            {
                return;
            }

            const string schemaSql =
                "CREATE TABLE IF NOT EXISTS action_traces (" +
                "id INTEGER PRIMARY KEY AUTOINCREMENT," +
                "sequence_id INTEGER NOT NULL," +
                "frame_index INTEGER NOT NULL," +
                "created_at_utc TEXT NOT NULL," +
                "category TEXT NOT NULL," +
                "outcome TEXT NOT NULL," +
                "input_action_code INTEGER NOT NULL," +
                "target_kind_code INTEGER NOT NULL," +
                "target_entity_id INTEGER NOT NULL," +
                "held_item_kind_id INTEGER NOT NULL," +
                "held_count INTEGER NOT NULL," +
                "carry_kind_code INTEGER NOT NULL," +
                "evaluated_badge_count INTEGER NOT NULL," +
                "chosen_command_code INTEGER NOT NULL," +
                "old_state INTEGER NOT NULL," +
                "new_state INTEGER NOT NULL," +
                "reason_code INTEGER NOT NULL," +
                "numeric_payload INTEGER NOT NULL);" +
                "CREATE INDEX IF NOT EXISTS idx_action_traces_cat_seq ON action_traces(category, sequence_id);";

            try
            {
                StratocraftNativeBindings.TelemetryExecuteSql(_dbHandle, schemaSql);
            }
            catch
            {
                // Fail-safe
            }
        }

        private void BackgroundWriterLoop()
        {
            var batch = new List<TelemetryEntry>(256);
            var actionBatch = new ActionTraceEvent[256];
            var sqlBuilder = new StringBuilder(16384);
            var textBuilder = new StringBuilder(8192);

            while (!_isDisposing || HasPendingWork())
            {
                if (!HasPendingWork())
                {
                    _idleSignal.Set();
                    _wakeSignal.WaitOne(millisecondsTimeout: 250);
                }

                batch.Clear();
                while (batch.Count < 512 && _queue.TryDequeue(out TelemetryEntry item))
                {
                    Interlocked.Decrement(ref _queuedCount);
                    batch.Add(item);
                }

                int actionCount = DrainPendingActionTraces(actionBatch);

                if (batch.Count == 0 && actionCount == 0)
                {
                    if (!HasPendingWork())
                    {
                        _idleSignal.Set();
                    }
                    continue;
                }

                if (batch.Count > 0)
                {
                    WriteBatchToWalAndRollingFile(batch, sqlBuilder, textBuilder);
                }

                if (actionCount > 0)
                {
                    WriteActionTracesToWalAndRollingFile(actionBatch, actionCount, sqlBuilder, textBuilder);
                }

                if (!HasPendingWork())
                {
                    _idleSignal.Set();
                }
            }

            _idleSignal.Set();
        }

        private int DrainPendingActionTraces(ActionTraceEvent[] destination)
        {
            int count = 0;
            while (count < destination.Length && _adHocActionTraces.TryDequeue(out ActionTraceEvent adHoc))
            {
                destination[count++] = adHoc;
            }

            if (count < destination.Length)
            {
                ActionTraceRingBuffer? attached = _attachedActionTrace;
                if (attached != null && attached.PendingFlushCount > 0)
                {
                    count += attached.DrainUnflushed(destination.AsSpan(count), out _);
                }
            }

            return count;
        }

        private void WriteActionTracesToWalAndRollingFile(
            ActionTraceEvent[] events,
            int count,
            StringBuilder sqlBuilder,
            StringBuilder textBuilder)
        {
            sqlBuilder.Clear();
            textBuilder.Clear();
            sqlBuilder.AppendLine("BEGIN IMMEDIATE TRANSACTION;");

            for (int i = 0; i < count; i++)
            {
                ref readonly ActionTraceEvent e = ref events[i];
                string isoUtc = e.UtcTicks > 0L
                    ? new DateTime(e.UtcTicks, DateTimeKind.Utc).ToString("O", CultureInfo.InvariantCulture)
                    : UtcNowIso();
                string catTag = ActionTraceLabels.GetCategoryTag(e.Category);
                if (catTag.Length == 0) catTag = "[UNKNOWN]";
                string outcomeLabel = ActionTraceLabels.GetOutcomeLabel(e.Outcome);
                if (outcomeLabel.Length == 0) outcomeLabel = "UNKNOWN";

                sqlBuilder.Append("INSERT INTO action_traces ")
                    .Append("(sequence_id, frame_index, created_at_utc, category, outcome, input_action_code, target_kind_code, target_entity_id, held_item_kind_id, held_count, carry_kind_code, evaluated_badge_count, chosen_command_code, old_state, new_state, reason_code, numeric_payload) VALUES (")
                    .Append(e.SequenceId.ToString(CultureInfo.InvariantCulture)).Append(',')
                    .Append(e.FrameIndex.ToString(CultureInfo.InvariantCulture)).Append(",'")
                    .Append(EscapeSql(isoUtc)).Append("','")
                    .Append(EscapeSql(catTag)).Append("','")
                    .Append(EscapeSql(outcomeLabel)).Append("',")
                    .Append(e.InputActionCode.ToString(CultureInfo.InvariantCulture)).Append(',')
                    .Append(e.TargetKindCode.ToString(CultureInfo.InvariantCulture)).Append(',')
                    .Append(e.TargetEntityId.ToString(CultureInfo.InvariantCulture)).Append(',')
                    .Append(e.HeldItemKindId.ToString(CultureInfo.InvariantCulture)).Append(',')
                    .Append(e.HeldCount.ToString(CultureInfo.InvariantCulture)).Append(',')
                    .Append(e.CarryKindCode.ToString(CultureInfo.InvariantCulture)).Append(',')
                    .Append(e.EvaluatedBadgeCount.ToString(CultureInfo.InvariantCulture)).Append(',')
                    .Append(e.ChosenCommandCode.ToString(CultureInfo.InvariantCulture)).Append(',')
                    .Append(e.StationStateBefore.ToString(CultureInfo.InvariantCulture)).Append(',')
                    .Append(e.StationStateAfter.ToString(CultureInfo.InvariantCulture)).Append(',')
                    .Append(e.DetailReasonCode.ToString(CultureInfo.InvariantCulture)).Append(',')
                    .Append(e.NumericPayload.ToString(CultureInfo.InvariantCulture)).AppendLine(");");

                textBuilder.Append('[').Append(isoUtc).Append("] [ACTION] ").Append(catTag)
                    .Append(" Seq=").Append(e.SequenceId)
                    .Append(" Frame=").Append(e.FrameIndex)
                    .Append(" Outcome=").Append(outcomeLabel)
                    .Append(" Target=").Append(e.TargetKindCode).Append(':').Append(e.TargetEntityId)
                    .Append(" Held=").Append(e.HeldItemKindId).Append('x').Append(e.HeldCount)
                    .Append(" Carry=").Append(e.CarryKindCode)
                    .Append(" Badges=").Append(e.EvaluatedBadgeCount)
                    .Append(" Cmd=").Append(e.ChosenCommandCode)
                    .Append(" State=").Append(e.StationStateBefore).Append("->").Append(e.StationStateAfter)
                    .Append(" Reason=").Append(e.DetailReasonCode)
                    .Append(" Payload=").AppendLine(e.NumericPayload.ToString(CultureInfo.InvariantCulture));
            }

            sqlBuilder.AppendLine("COMMIT;");

            if (_dbHandle != IntPtr.Zero)
            {
                try
                {
                    StratocraftNativeBindings.TelemetryExecuteSql(_dbHandle, sqlBuilder.ToString());
                }
                catch
                {
                    // Fail-safe
                }
            }

            try
            {
                File.AppendAllText(_rollingTextLogPath, textBuilder.ToString(), Encoding.UTF8);
            }
            catch
            {
                // Fail-safe
            }
        }

        private void WriteBatchToWalAndRollingFile(
            List<TelemetryEntry> batch,
            StringBuilder sqlBuilder,
            StringBuilder textBuilder)
        {
            sqlBuilder.Clear();
            textBuilder.Clear();
            sqlBuilder.AppendLine("BEGIN IMMEDIATE TRANSACTION;");

            for (int i = 0; i < batch.Count; i++)
            {
                AppendEntrySqlAndText(batch[i], sqlBuilder, textBuilder);
            }

            sqlBuilder.AppendLine("COMMIT;");

            if (_dbHandle != IntPtr.Zero)
            {
                try
                {
                    StratocraftNativeBindings.TelemetryExecuteSql(_dbHandle, sqlBuilder.ToString());
                }
                catch
                {
                    // Fail-safe
                }
            }

            try
            {
                File.AppendAllText(_rollingTextLogPath, textBuilder.ToString(), Encoding.UTF8);
            }
            catch
            {
                // Fail-safe
            }
        }

        private static void AppendEntrySqlAndText(
            in TelemetryEntry e,
            StringBuilder sql,
            StringBuilder txt)
        {
            switch (e.Layer)
            {
                case LogLayer.NetworkAction:
                    sql.Append("INSERT INTO network_action_logs ")
                       .Append("(created_at_utc, trace_id, player_id, action_type, payload_summary, status_code) VALUES ('")
                       .Append(EscapeSql(e.CreatedAtUtc)).Append("','")
                       .Append(EscapeSql(e.TraceId)).Append("',")
                       .Append(e.PlayerId.ToString(CultureInfo.InvariantCulture)).Append(",'")
                       .Append(EscapeSql(e.PrimaryKeyOrCode)).Append("','")
                       .Append(EscapeSql(e.SanitizedMessage)).Append("',")
                       .Append(e.LineOrStatusCode.ToString(CultureInfo.InvariantCulture)).AppendLine(");");
                    txt.Append('[').Append(e.CreatedAtUtc).Append("] [NET] [Trace:").Append(e.TraceId)
                       .Append("] Player=").Append(e.PlayerId).Append(" Action=").Append(e.PrimaryKeyOrCode)
                       .Append(" Status=").Append(e.LineOrStatusCode).Append(" Payload=").AppendLine(e.SanitizedMessage);
                    break;

                case LogLayer.FunctionError:
                    sql.Append("INSERT INTO function_error_logs ")
                       .Append("(created_at_utc, trace_id, error_code, caller_member, caller_file, caller_line, exception_message, context_json) VALUES ('")
                       .Append(EscapeSql(e.CreatedAtUtc)).Append("','")
                       .Append(EscapeSql(e.TraceId)).Append("','")
                       .Append(EscapeSql(e.PrimaryKeyOrCode)).Append("','")
                       .Append(EscapeSql(e.SecondaryStageOrMember)).Append("','")
                       .Append(EscapeSql(e.FileOrStatus)).Append("',")
                       .Append(e.LineOrStatusCode.ToString(CultureInfo.InvariantCulture)).Append(",'")
                       .Append(EscapeSql(e.SanitizedMessage)).Append("','")
                       .Append(EscapeSql(e.SanitizedContext)).AppendLine("');");
                    txt.Append('[').Append(e.CreatedAtUtc).Append("] [ERR] [Trace:").Append(e.TraceId)
                       .Append("] Code=").Append(e.PrimaryKeyOrCode).Append(' ').Append(e.FileOrStatus)
                       .Append(':').Append(e.LineOrStatusCode).Append(" (").Append(e.SecondaryStageOrMember)
                       .Append(") Msg=").Append(e.SanitizedMessage).Append(" Ctx=").AppendLine(e.SanitizedContext);
                    break;

                case LogLayer.SimulationPipeline:
                    sql.Append("INSERT INTO simulation_pipeline_logs ")
                       .Append("(created_at_utc, trace_id, system_name, stage_name, status, duration_microseconds, meta_json) VALUES ('")
                       .Append(EscapeSql(e.CreatedAtUtc)).Append("','")
                       .Append(EscapeSql(e.TraceId)).Append("','")
                       .Append(EscapeSql(e.PrimaryKeyOrCode)).Append("','")
                       .Append(EscapeSql(e.SecondaryStageOrMember)).Append("','")
                       .Append(EscapeSql(e.FileOrStatus)).Append("',")
                       .Append(e.DurationMicroseconds.ToString(CultureInfo.InvariantCulture)).Append(",'")
                       .Append(EscapeSql(e.SanitizedContext)).AppendLine("');");
                    txt.Append('[').Append(e.CreatedAtUtc).Append("] [PIPE] [Trace:").Append(e.TraceId)
                       .Append("] ").Append(e.PrimaryKeyOrCode).Append('/').Append(e.SecondaryStageOrMember)
                       .Append(" Status=").Append(e.FileOrStatus).Append(" Us=").Append(e.DurationMicroseconds)
                       .Append(" Meta=").AppendLine(e.SanitizedContext);
                    break;
            }
        }

        private static string EscapeSql(string? value)
        {
            return string.IsNullOrEmpty(value) ? string.Empty : value!.Replace("'", "''");
        }

        private static string UtcNowIso()
        {
            return DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture);
        }

        private static string FormatTraceId(ulong traceId)
        {
            return traceId.ToString("X16", CultureInfo.InvariantCulture);
        }

        private static void RotateOversizedLogFileIfNeeded(string path, long maxBytes, bool rotateWalCompanions)
        {
            try
            {
                if (!File.Exists(path)) return;
                var info = new FileInfo(path);
                if (info.Length <= maxBytes) return;

                string prevPath = path + ".prev";
                if (File.Exists(prevPath)) File.Delete(prevPath);
                File.Move(path, prevPath);

                if (rotateWalCompanions)
                {
                    string wal = path + "-wal";
                    string shm = path + "-shm";
                    if (File.Exists(wal)) File.Delete(wal);
                    if (File.Exists(shm)) File.Delete(shm);
                }
            }
            catch
            {
                // Dosya baska surec tarafindan aciksa sessizce gec
            }
        }
    }
}
