#nullable enable
using System;
using System.Runtime.CompilerServices;

namespace Stratocraft.Character
{
    public enum HudToastSeverity : byte
    {
        Info = 0,
        Success = 1,
        Warning = 2,
        Error = 3
    }

    public struct HudToastEntry
    {
        public bool Active;
        public HudToastSeverity Severity;
        public string Message;
        public float RemainingSec;
        public float TotalSec;
        public int SequenceId;
    }

    /// <summary>
    /// Dalga Q1.1 (QA-AK-01): 0 B/kare kararli durum bellek butceli, oncelik kuyruklu HUD bildirim yigini.
    /// LastFeedbackText ve sistem uyarilarinin asla sessiz kalmamasini saglar; ayni anda en fazla 3 satir cizer.
    /// </summary>
    public sealed class Stage1HudNotificationStack
    {
        public const int Capacity = 6;
        public const int MaxVisibleLines = 3;
        public const float DefaultDurationSec = 4.2f;

        private readonly HudToastEntry[] _entries = new HudToastEntry[Capacity];
        private int _nextSequenceId = 1;
        private int _activeCount;

        public int ActiveCount => _activeCount;

        public void Clear()
        {
            for (int i = 0; i < Capacity; i++)
            {
                _entries[i] = default;
            }
            _activeCount = 0;
        }

        public static HudToastSeverity ClassifyFeedbackSeverity(string? message)
        {
            if (string.IsNullOrWhiteSpace(message)) return HudToastSeverity.Info;
            if (message.Contains("❌", StringComparison.Ordinal) ||
                message.Contains("⛔", StringComparison.Ordinal) ||
                message.Contains("RED", StringComparison.Ordinal) ||
                message.Contains("HATA", StringComparison.Ordinal) ||
                message.Contains("ENGELLEND", StringComparison.Ordinal))
            {
                return HudToastSeverity.Error;
            }
            if (message.Contains("⚠", StringComparison.Ordinal) ||
                message.Contains("YETERSİZ", StringComparison.Ordinal) ||
                message.Contains("YETERSIZ", StringComparison.Ordinal) ||
                message.Contains("EKSİK", StringComparison.Ordinal) ||
                message.Contains("EKSIK", StringComparison.Ordinal) ||
                message.Contains("KİLİTLİ", StringComparison.Ordinal) ||
                message.Contains("KILITLI", StringComparison.Ordinal) ||
                message.Contains("DOLU", StringComparison.Ordinal))
            {
                return HudToastSeverity.Warning;
            }
            if (message.Contains("✅", StringComparison.Ordinal) ||
                message.Contains("TAMAMLANDI", StringComparison.Ordinal) ||
                message.Contains("KAYDEDİLDİ", StringComparison.Ordinal) ||
                message.Contains("YÜKLENDİ", StringComparison.Ordinal) ||
                message.Contains("BAĞLANDI", StringComparison.Ordinal))
            {
                return HudToastSeverity.Success;
            }
            return HudToastSeverity.Info;
        }

        public void Push(string? message, HudToastSeverity severity = HudToastSeverity.Info, float durationSec = DefaultDurationSec)
        {
            if (string.IsNullOrWhiteSpace(message)) return;
            float clampedDur = float.IsFinite(durationSec) ? Math.Clamp(durationSec, 1.0f, 12.0f) : DefaultDurationSec;

            // Ayni mesaj halihazirda aktifse suresini ve siddetini tazele (spam engeli)
            for (int i = 0; i < Capacity; i++)
            {
                if (_entries[i].Active && string.Equals(_entries[i].Message, message, StringComparison.Ordinal))
                {
                    if ((byte)severity > (byte)_entries[i].Severity)
                    {
                        _entries[i].Severity = severity;
                    }
                    _entries[i].RemainingSec = clampedDur;
                    _entries[i].TotalSec = clampedDur;
                    _entries[i].SequenceId = _nextSequenceId++;
                    return;
                }
            }

            // Bos yuva ara
            int targetIdx = -1;
            for (int i = 0; i < Capacity; i++)
            {
                if (!_entries[i].Active)
                {
                    targetIdx = i;
                    break;
                }
            }

            // Doluysa en dusuk oncelikli ve en eski olani ez (Error asla Info tarafindan ezilmez!)
            if (targetIdx < 0)
            {
                int worstIdx = 0;
                for (int i = 1; i < Capacity; i++)
                {
                    if (IsLowerPriorityThan(in _entries[i], in _entries[worstIdx]))
                    {
                        worstIdx = i;
                    }
                }

                if ((byte)severity < (byte)_entries[worstIdx].Severity)
                {
                    return;
                }
                targetIdx = worstIdx;
            }
            else
            {
                _activeCount++;
            }

            _entries[targetIdx] = new HudToastEntry
            {
                Active = true,
                Severity = severity,
                Message = message,
                RemainingSec = clampedDur,
                TotalSec = clampedDur,
                SequenceId = _nextSequenceId++
            };
        }

        public void Tick(float dt)
        {
            if (_activeCount <= 0 || dt <= 0f || !float.IsFinite(dt)) return;
            int alive = 0;
            for (int i = 0; i < Capacity; i++)
            {
                if (!_entries[i].Active) continue;
                _entries[i].RemainingSec -= dt;
                if (_entries[i].RemainingSec <= 0f)
                {
                    _entries[i].Active = false;
                    _entries[i].Message = string.Empty;
                    _entries[i].RemainingSec = 0f;
                }
                else
                {
                    alive++;
                }
            }
            _activeCount = alive;
        }

        /// <summary>
        /// En yuksek oncelikli (Severity DESC, SequenceId DESC) en fazla MaxVisibleLines (3) aktif mesaji
        /// 0 B tahsisle hedef diziye kopyalar.
        /// </summary>
        public int CopyTopVisibleNonAlloc(HudToastEntry[] dst)
        {
            if (dst == null || dst.Length == 0 || _activeCount <= 0) return 0;

            int maxOut = Math.Min(dst.Length, MaxVisibleLines);
            int picked = 0;
            int usedMask = 0;

            for (int slot = 0; slot < maxOut; slot++)
            {
                int bestIdx = -1;
                for (int i = 0; i < Capacity; i++)
                {
                    if ((usedMask & (1 << i)) != 0) continue;
                    if (!_entries[i].Active) continue;
                    if (bestIdx < 0 || IsHigherPriorityThan(in _entries[i], in _entries[bestIdx]))
                    {
                        bestIdx = i;
                    }
                }
                if (bestIdx < 0) break;
                usedMask |= (1 << bestIdx);
                dst[picked++] = _entries[bestIdx];
            }

            return picked;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool IsHigherPriorityThan(in HudToastEntry a, in HudToastEntry b)
        {
            if (a.Severity != b.Severity) return (byte)a.Severity > (byte)b.Severity;
            return a.SequenceId > b.SequenceId;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool IsLowerPriorityThan(in HudToastEntry a, in HudToastEntry b)
        {
            if (a.Severity != b.Severity) return (byte)a.Severity < (byte)b.Severity;
            return a.SequenceId < b.SequenceId;
        }
    }
}
