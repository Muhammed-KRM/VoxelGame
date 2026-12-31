#nullable enable
using System;
using System.Runtime.CompilerServices;
using Stratocraft.Contracts.Telemetry;

namespace Stratocraft.Core.Logging
{
    /// <summary>
    /// Faz 0 (DOK1 §3 Ayak 6 &amp; DOK4 §3.1): Sabit kapasiteli (varsayilan 1024), sifir heap tahsisli (0 B/frame)
    /// dairesel olay izleme tamponu. Ana oyun is parcaciginda string formatlama yapmaz; yalnizca deger tipli
    /// <see cref="ActionTraceEvent"/> yazar ve arka plan <see cref="SqliteTelemetryLogger"/> tarafindan tuketilir.
    /// </summary>
    public sealed class ActionTraceRingBuffer : IActionTraceSink
    {
        public const int DefaultCapacity = 1024;
        public const int MinCapacity = 4;
        public const int MaxCapacity = 65536;

        private readonly ActionTraceEvent[] _buffer;
        private readonly int _mask;
        private readonly object _gate = new object();

        private ulong _totalRecorded;
        private ulong _lastFlushedSequenceId;
        private ulong _droppedUnflushedCount;

        public int Capacity => _buffer.Length;

        public int Count
        {
            get
            {
                lock (_gate)
                {
                    return _totalRecorded >= (ulong)_buffer.Length
                        ? _buffer.Length
                        : (int)_totalRecorded;
                }
            }
        }

        public ulong TotalRecorded
        {
            get
            {
                lock (_gate)
                {
                    return _totalRecorded;
                }
            }
        }

        public int PendingFlushCount
        {
            get
            {
                lock (_gate)
                {
                    if (_totalRecorded <= _lastFlushedSequenceId)
                    {
                        return 0;
                    }

                    ulong diff = _totalRecorded - _lastFlushedSequenceId;
                    return diff >= (ulong)_buffer.Length ? _buffer.Length : (int)diff;
                }
            }
        }

        public ulong DroppedUnflushedCount
        {
            get
            {
                lock (_gate)
                {
                    return _droppedUnflushedCount;
                }
            }
        }

        public ActionTraceRingBuffer(int capacity = DefaultCapacity)
        {
            if (capacity < MinCapacity || capacity > MaxCapacity || (capacity & (capacity - 1)) != 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(capacity),
                    capacity,
                    "ActionTraceRingBuffer kapasitesi [4..65536] araliginda 2'nin kuvveti olmalidir.");
            }

            _buffer = new ActionTraceEvent[capacity];
            _mask = capacity - 1;
        }

        /// <summary>
        /// Tampona yeni bir olay yazar. Ana is parcaciginda 0 B heap tahsisi garanti eder.
        /// Kapasite doldugunda en eski kaydin uzerine yazilir (FIFO wrap-around).
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Record(in ActionTraceEvent evt)
        {
            long ticks = evt.UtcTicks != 0L ? evt.UtcTicks : DateTime.UtcNow.Ticks;
            lock (_gate)
            {
                ulong seq = ++_totalRecorded;
                int index = (int)((seq - 1UL) & (ulong)_mask);
                _buffer[index] = evt.WithSequence(seq, ticks);
            }
        }

        /// <summary>
        /// [INTERACT], [CARRY], [STATION], [COLLAPSE], [SETTINGS] olaylari icin 0-GC dogrudan kayit yardimcisi.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void RecordCategory(
            ActionTraceCategory category,
            int frameIndex,
            uint targetId,
            byte oldState,
            byte newState,
            ushort reasonCode,
            int numericPayload = 0,
            ActionTraceOutcome outcome = ActionTraceOutcome.Executed,
            byte inputActionCode = 0,
            byte targetKindCode = 0,
            ushort heldItemKindId = 0,
            ushort heldCount = 0,
            byte carryKindCode = 0)
        {
            ActionTraceEvent evt = ActionTraceEvent.Create(
                category: category,
                frameIndex: frameIndex,
                targetId: targetId,
                oldState: oldState,
                newState: newState,
                reasonCode: reasonCode,
                numericPayload: numericPayload,
                outcome: outcome,
                inputActionCode: inputActionCode,
                targetKindCode: targetKindCode,
                heldItemKindId: heldItemKindId,
                heldCount: heldCount,
                carryKindCode: carryKindCode);
            Record(in evt);
        }

        /// <summary>
        /// En son kaydedilen olaylari kronolojik (FIFO: en eskiden en yeniye) sirayla hedef Span'e kopyalar (0 B GC).
        /// </summary>
        public int CopyRecent(Span<ActionTraceEvent> destination)
        {
            if (destination.IsEmpty)
            {
                return 0;
            }

            lock (_gate)
            {
                if (_totalRecorded == 0UL)
                {
                    return 0;
                }

                int available = _totalRecorded >= (ulong)_buffer.Length
                    ? _buffer.Length
                    : (int)_totalRecorded;
                int toCopy = available < destination.Length ? available : destination.Length;
                ulong startSeq = _totalRecorded - (ulong)toCopy + 1UL;

                for (int i = 0; i < toCopy; i++)
                {
                    int idx = (int)((startSeq + (ulong)i - 1UL) & (ulong)_mask);
                    destination[i] = _buffer[idx];
                }

                return toCopy;
            }
        }

        /// <summary>
        /// Henuz telemetri veritabanina yazilmamis kayitlari tuketerek hedef Span'e kopyalar (0 B GC).
        /// </summary>
        public int DrainUnflushed(Span<ActionTraceEvent> destination, out ulong droppedBeforeDrain)
        {
            droppedBeforeDrain = 0UL;
            if (destination.IsEmpty)
            {
                return 0;
            }

            lock (_gate)
            {
                if (_totalRecorded <= _lastFlushedSequenceId)
                {
                    return 0;
                }

                ulong oldestRetainedSeq = _totalRecorded > (ulong)_buffer.Length
                    ? (_totalRecorded - (ulong)_buffer.Length + 1UL)
                    : 1UL;
                ulong nextSeq = _lastFlushedSequenceId + 1UL;

                if (nextSeq < oldestRetainedSeq)
                {
                    droppedBeforeDrain = oldestRetainedSeq - nextSeq;
                    _droppedUnflushedCount += droppedBeforeDrain;
                    nextSeq = oldestRetainedSeq;
                }

                ulong remaining = _totalRecorded - nextSeq + 1UL;
                int toCopy = remaining < (ulong)destination.Length ? (int)remaining : destination.Length;

                for (int i = 0; i < toCopy; i++)
                {
                    int idx = (int)((nextSeq + (ulong)i - 1UL) & (ulong)_mask);
                    destination[i] = _buffer[idx];
                }

                _lastFlushedSequenceId = nextSeq + (ulong)toCopy - 1UL;
                return toCopy;
            }
        }

        /// <summary>
        /// Tamponu ve sayaclari sifirlar (0 B GC).
        /// </summary>
        public void Clear()
        {
            lock (_gate)
            {
                Array.Clear(_buffer, 0, _buffer.Length);
                _totalRecorded = 0UL;
                _lastFlushedSequenceId = 0UL;
                _droppedUnflushedCount = 0UL;
            }
        }
    }
}
