#nullable enable
#if UNITY_EDITOR
using System;
using UnityEngine;

namespace Stratocraft.Character
{
    /// <summary>
    /// Modül 1 (Faz QA-1): Genişletilebilir QA aksiyon tuşu kataloğu.
    /// Yeni bir tuş veya mekanik eklendiğinde yalnızca buraya 1 satır eklenir.
    /// </summary>
    public enum QaActionKey : byte
    {
        None = 0,
        W, A, S, D,
        Space, LeftShift, LeftControl,
        E, F, G, C, K, R, N, B,
        Tab, Escape, F2, F4,
        MouseLeft, MouseRight,
        Slot0, Slot1, Slot2, Slot3, Slot4, Slot5, Slot6, Slot7, Slot8, Slot9
    }

    /// <summary>
    /// #if UNITY_EDITOR izole sıfır-GC sanal giriş katmanı.
    /// Pasifken (IsActive == false) oyuncu klavye/fare kontrolü %100 değişmeden çalışır.
    /// </summary>
    public static class QaInputVirtualizer
    {
        private const int KeyArraySize = 48;

        private static readonly bool[] s_Held = new bool[KeyArraySize];
        private static readonly bool[] s_DownPending = new bool[KeyArraySize];
        private static readonly bool[] s_UpPending = new bool[KeyArraySize];
        private static readonly int[] s_DownSetFrame = new int[KeyArraySize];
        private static readonly bool[] s_TapAutoRelease = new bool[KeyArraySize];

        public static bool IsActive { get; set; }
        public static float MoveHorizontal { get; set; }
        public static float MoveVertical { get; set; }
        public static bool HasLookOverride { get; set; }
        public static float TargetCameraYaw { get; set; }
        public static float TargetCameraPitch { get; set; }

        public static void SetMovementAxis(float horizontal, float vertical)
        {
            MoveHorizontal = Mathf.Clamp(horizontal, -1f, 1f);
            MoveVertical = Mathf.Clamp(vertical, -1f, 1f);
        }

        public static void TapKey(QaActionKey key)
        {
            int idx = (int)key;
            if (idx <= 0 || idx >= KeyArraySize) return;
            s_DownPending[idx] = true;
            s_DownSetFrame[idx] = Time.frameCount;
            s_TapAutoRelease[idx] = true;
            s_Held[idx] = true;
        }

        public static void SetKeyHeld(QaActionKey key, bool held)
        {
            int idx = (int)key;
            if (idx <= 0 || idx >= KeyArraySize) return;
            if (held && !s_Held[idx])
            {
                s_DownPending[idx] = true;
                s_DownSetFrame[idx] = Time.frameCount;
                s_TapAutoRelease[idx] = false;
            }
            if (!held && s_Held[idx])
            {
                s_UpPending[idx] = true;
                s_TapAutoRelease[idx] = false;
            }
            else if (!held)
            {
                s_TapAutoRelease[idx] = false;
            }
            s_Held[idx] = held;
        }

        public static void LookAngles(float yawDeg, float pitchDeg)
        {
            HasLookOverride = true;
            TargetCameraYaw = yawDeg;
            TargetCameraPitch = Mathf.Clamp(pitchDeg, -85f, 85f);
        }

        public static void LookAtWorldPoint(Vector3 eyePos, Vector3 targetPos)
        {
            Vector3 d = targetPos - eyePos;
            float horiz = Mathf.Sqrt(d.x * d.x + d.z * d.z);
            if (horiz < 1e-4f && Mathf.Abs(d.y) < 1e-4f) return;
            float yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
            float pitch = -Mathf.Atan2(d.y, Mathf.Max(1e-4f, horiz)) * Mathf.Rad2Deg;
            LookAngles(yaw, pitch);
        }

        public static bool IsKeyDown(KeyCode code)
        {
            if (!IsActive) return false;
            QaActionKey k = MapKeyCode(code);
            return k != QaActionKey.None && s_DownPending[(int)k];
        }

        public static bool IsKeyHeld(KeyCode code)
        {
            if (!IsActive) return false;
            QaActionKey k = MapKeyCode(code);
            return k != QaActionKey.None && (s_Held[(int)k] || s_DownPending[(int)k]);
        }

        public static bool IsKeyUp(KeyCode code)
        {
            if (!IsActive) return false;
            QaActionKey k = MapKeyCode(code);
            return k != QaActionKey.None && s_UpPending[(int)k];
        }

        public static bool IsMouseHeld(int button)
        {
            if (!IsActive) return false;
            QaActionKey k = button == 0 ? QaActionKey.MouseLeft : (button == 1 ? QaActionKey.MouseRight : QaActionKey.None);
            return k != QaActionKey.None && (s_Held[(int)k] || s_DownPending[(int)k]);
        }

        public static bool IsMouseUp(int button)
        {
            if (!IsActive) return false;
            QaActionKey k = button == 0 ? QaActionKey.MouseLeft : (button == 1 ? QaActionKey.MouseRight : QaActionKey.None);
            return k != QaActionKey.None && s_UpPending[(int)k];
        }

        public static void EndFrameTick()
        {
            if (!IsActive) return;
            int frame = Time.frameCount;
            for (int i = 1; i < KeyArraySize; i++)
            {
                if (s_DownPending[i] && s_DownSetFrame[i] != frame)
                {
                    s_DownPending[i] = false;
                    if (s_TapAutoRelease[i])
                    {
                        s_TapAutoRelease[i] = false;
                        s_Held[i] = false;
                        s_UpPending[i] = true;
                    }
                }
                else if (s_UpPending[i])
                {
                    s_UpPending[i] = false;
                }
            }
        }

        public static void ReleaseAll()
        {
            MoveHorizontal = 0f;
            MoveVertical = 0f;
            HasLookOverride = false;
            Array.Clear(s_Held, 0, s_Held.Length);
            Array.Clear(s_DownPending, 0, s_DownPending.Length);
            Array.Clear(s_UpPending, 0, s_UpPending.Length);
            Array.Clear(s_DownSetFrame, 0, s_DownSetFrame.Length);
            Array.Clear(s_TapAutoRelease, 0, s_TapAutoRelease.Length);
        }

        public static QaActionKey MapKeyCode(KeyCode code) => code switch
        {
            KeyCode.W => QaActionKey.W,
            KeyCode.A => QaActionKey.A,
            KeyCode.S => QaActionKey.S,
            KeyCode.D => QaActionKey.D,
            KeyCode.Space => QaActionKey.Space,
            KeyCode.LeftShift => QaActionKey.LeftShift,
            KeyCode.LeftControl => QaActionKey.LeftControl,
            KeyCode.E => QaActionKey.E,
            KeyCode.F => QaActionKey.F,
            KeyCode.G => QaActionKey.G,
            KeyCode.C => QaActionKey.C,
            KeyCode.K => QaActionKey.K,
            KeyCode.R => QaActionKey.R,
            KeyCode.N => QaActionKey.N,
            KeyCode.B => QaActionKey.B,
            KeyCode.Tab => QaActionKey.Tab,
            KeyCode.Escape => QaActionKey.Escape,
            KeyCode.F2 => QaActionKey.F2,
            KeyCode.F4 => QaActionKey.F4,
            KeyCode.Alpha0 => QaActionKey.Slot0,
            KeyCode.Alpha1 => QaActionKey.Slot1,
            KeyCode.Alpha2 => QaActionKey.Slot2,
            KeyCode.Alpha3 => QaActionKey.Slot3,
            KeyCode.Alpha4 => QaActionKey.Slot4,
            KeyCode.Alpha5 => QaActionKey.Slot5,
            KeyCode.Alpha6 => QaActionKey.Slot6,
            KeyCode.Alpha7 => QaActionKey.Slot7,
            KeyCode.Alpha8 => QaActionKey.Slot8,
            KeyCode.Alpha9 => QaActionKey.Slot9,
            _ => QaActionKey.None
        };
    }
}
#endif
