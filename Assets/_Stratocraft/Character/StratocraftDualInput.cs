#if UNITY_5_3_OR_NEWER
#nullable enable
using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace Stratocraft.Character
{
    /// <summary>
    /// 0-GC cift kaynakli giris koprusu: hem Legacy UnityEngine.Input (gercek donanim)
    /// hem de Unity.InputSystem (Keyboard.current / Mouse.current, or. Unity MCP simule edilmis tus/fare)
    /// olaylarini yakalar. Iki kare arasinda tetiklenen InputSystem darbelerini sonraki PlayerLoop karesinin
    /// tamami (Update + LateUpdate + OnGUI) boyunca aktif tutar ve asla cift tetiklemez.
    /// </summary>
    public static class StratocraftDualInput
    {
        private const int MaxKeyEnum = 512;

        private static bool _hooked;
        private static int _promotedUnityFrame = -1;

        private static readonly bool[] _pendingKeyDown = new bool[MaxKeyEnum];
        private static readonly bool[] _pendingKeyUp = new bool[MaxKeyEnum];
        private static readonly int[] _activeKeyDownFrame = new int[MaxKeyEnum];
        private static readonly int[] _activeKeyUpFrame = new int[MaxKeyEnum];

        private static readonly bool[] _pendingMouseDown = new bool[3];
        private static readonly bool[] _pendingMouseUp = new bool[3];
        private static readonly int[] _activeMouseDownFrame = new int[3];
        private static readonly int[] _activeMouseUpFrame = new int[3];

        private static readonly KeyCode[] _trackedKeyCodes =
        {
            KeyCode.A, KeyCode.B, KeyCode.C, KeyCode.D, KeyCode.E, KeyCode.F, KeyCode.G, KeyCode.H, KeyCode.I, KeyCode.J,
            KeyCode.K, KeyCode.L, KeyCode.M, KeyCode.N, KeyCode.O, KeyCode.P, KeyCode.Q, KeyCode.R, KeyCode.S, KeyCode.T,
            KeyCode.U, KeyCode.V, KeyCode.W, KeyCode.X, KeyCode.Y, KeyCode.Z,
            KeyCode.Alpha0, KeyCode.Alpha1, KeyCode.Alpha2, KeyCode.Alpha3, KeyCode.Alpha4,
            KeyCode.Alpha5, KeyCode.Alpha6, KeyCode.Alpha7, KeyCode.Alpha8, KeyCode.Alpha9,
            KeyCode.Keypad0, KeyCode.Keypad1, KeyCode.Keypad2, KeyCode.Keypad3, KeyCode.Keypad4,
            KeyCode.Keypad5, KeyCode.Keypad6, KeyCode.Keypad7, KeyCode.Keypad8, KeyCode.Keypad9,
            KeyCode.F1, KeyCode.F2, KeyCode.F3, KeyCode.F4, KeyCode.F5, KeyCode.F6,
            KeyCode.F7, KeyCode.F8, KeyCode.F9, KeyCode.F10, KeyCode.F11, KeyCode.F12,
            KeyCode.Space, KeyCode.Return, KeyCode.KeypadEnter, KeyCode.Escape, KeyCode.Tab, KeyCode.Backspace, KeyCode.Delete,
            KeyCode.LeftControl, KeyCode.RightControl, KeyCode.LeftAlt, KeyCode.RightAlt, KeyCode.LeftShift, KeyCode.RightShift,
            KeyCode.UpArrow, KeyCode.DownArrow, KeyCode.LeftArrow, KeyCode.RightArrow,
            KeyCode.PageUp, KeyCode.PageDown, KeyCode.Home, KeyCode.End, KeyCode.Insert,
            KeyCode.BackQuote, KeyCode.Minus, KeyCode.Equals, KeyCode.LeftBracket, KeyCode.RightBracket
        };

        private static Vector3 _lastLegacyMousePos;
        private static Vector2 _lastSimMousePos;
        private static bool _hasLegacyInit;
        private static bool _useSimMousePos;
        private static int _lastSimEdgeFrame = -1;
        private static Vector2 _pendingScrollDelta;
        private static bool _hasPendingScroll;
        private static Vector2 _activeScrollDelta;
        private static int _activeScrollFrame = -1;
        private static int _lastGuiButtonConsumedFrame = -1;

        static StratocraftDualInput()
        {
            EnsureHooked();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void EnsureHooked()
        {
            if (_hooked) return;
            _hooked = true;
            InputSystem.onAfterUpdate -= OnInputSystemAfterUpdate;
            InputSystem.onAfterUpdate += OnInputSystemAfterUpdate;
        }

        private static void OnInputSystemAfterUpdate()
        {
            Keyboard? kb = Keyboard.current;
            if (kb != null)
            {
                for (int i = 0; i < _trackedKeyCodes.Length; i++)
                {
                    KeyCode kc = _trackedKeyCodes[i];
                    KeyControl? ctrl = ResolveKeyControl(kc);
                    if (ctrl == null) continue;
                    int idx = (int)kc;
                    if (ctrl.wasPressedThisFrame) _pendingKeyDown[idx] = true;
                    if (ctrl.wasReleasedThisFrame) _pendingKeyUp[idx] = true;
                }
            }

            Mouse? mouse = Mouse.current;
            if (mouse != null)
            {
                if (mouse.leftButton.wasPressedThisFrame) _pendingMouseDown[0] = true;
                if (mouse.leftButton.wasReleasedThisFrame) _pendingMouseUp[0] = true;
                if (mouse.rightButton.wasPressedThisFrame) _pendingMouseDown[1] = true;
                if (mouse.rightButton.wasReleasedThisFrame) _pendingMouseUp[1] = true;
                if (mouse.middleButton.wasPressedThisFrame) _pendingMouseDown[2] = true;
                if (mouse.middleButton.wasReleasedThisFrame) _pendingMouseUp[2] = true;

                Vector2 simPos = mouse.position.ReadValue();
                bool anyMouseBtnEdge =
                    mouse.leftButton.wasPressedThisFrame || mouse.leftButton.wasReleasedThisFrame ||
                    mouse.rightButton.wasPressedThisFrame || mouse.rightButton.wasReleasedThisFrame ||
                    mouse.middleButton.wasPressedThisFrame || mouse.middleButton.wasReleasedThisFrame;
                if (anyMouseBtnEdge || (simPos - _lastSimMousePos).sqrMagnitude > 0.01f)
                {
                    _lastSimMousePos = simPos;
                    _useSimMousePos = true;
                    _lastSimEdgeFrame = Time.frameCount;
                }

                Vector2 scroll = mouse.scroll.ReadValue();
                if (scroll.sqrMagnitude > 0.0001f)
                {
                    _pendingScrollDelta = scroll / 120f;
                    _hasPendingScroll = true;
                }
            }
        }

        /// <summary>
        /// Yeni Unity karesi basladiginda (Update icindeki ilk DualInput erisiminde),
        /// bir onceki PlayerLoop disinda veya EarlyUpdate icinde yakalanan InputSystem kenarlarini
        /// bu karenin TAMAMI boyunca gecerli olacak sekilde terfi ettirir.
        /// Eger ayni anda hem Down hem Up geldiyse, Up bir sonraki kareye ertelenir ki tek tik/press asla yutulmasin.
        /// </summary>
        private static void PromotePendingForFrame()
        {
            EnsureHooked();
            int f = Time.frameCount;
            if (_promotedUnityFrame == f) return;
            _promotedUnityFrame = f;

            for (int i = 0; i < _trackedKeyCodes.Length; i++)
            {
                int idx = (int)_trackedKeyCodes[i];
                if (_pendingKeyDown[idx])
                {
                    _pendingKeyDown[idx] = false;
                    _activeKeyDownFrame[idx] = f;
                }
                else if (_pendingKeyUp[idx])
                {
                    _pendingKeyUp[idx] = false;
                    _activeKeyUpFrame[idx] = f;
                }
            }

            for (int b = 0; b < 3; b++)
            {
                if (_pendingMouseDown[b])
                {
                    _pendingMouseDown[b] = false;
                    _activeMouseDownFrame[b] = f;
                }
                else if (_pendingMouseUp[b])
                {
                    _pendingMouseUp[b] = false;
                    _activeMouseUpFrame[b] = f;
                }
            }

            if (_hasPendingScroll)
            {
                _hasPendingScroll = false;
                _activeScrollDelta = _pendingScrollDelta;
                _activeScrollFrame = f;
            }
        }

        public static Vector3 mousePosition
        {
            get
            {
                PromotePendingForFrame();
                Vector3 legacy = UnityEngine.Input.mousePosition;
                if (!_hasLegacyInit)
                {
                    _lastLegacyMousePos = legacy;
                    _hasLegacyInit = true;
                }
                else if (Time.frameCount > _lastSimEdgeFrame + 1 && (legacy - _lastLegacyMousePos).sqrMagnitude > 16f)
                {
                    _lastLegacyMousePos = legacy;
                    _useSimMousePos = false;
                }
                else
                {
                    _lastLegacyMousePos = legacy;
                }

                if (_useSimMousePos && Mouse.current != null)
                {
                    Vector2 p = Mouse.current.position.ReadValue();
                    return new Vector3(p.x, p.y, 0f);
                }
                return legacy;
            }
        }

        public static Vector2 mouseScrollDelta
        {
            get
            {
                PromotePendingForFrame();
                Vector2 legacy = UnityEngine.Input.mouseScrollDelta;
                if (legacy.sqrMagnitude > 0.0001f) return legacy;
                if (_activeScrollFrame == Time.frameCount) return _activeScrollDelta;
                return Vector2.zero;
            }
        }

        public static bool anyKey
        {
            get
            {
                PromotePendingForFrame();
                if (UnityEngine.Input.anyKey) return true;
                Keyboard? kb = Keyboard.current;
                if (kb != null && kb.anyKey.isPressed) return true;
                Mouse? m = Mouse.current;
                return m != null && (m.leftButton.isPressed || m.rightButton.isPressed || m.middleButton.isPressed);
            }
        }

        public static bool anyKeyDown
        {
            get
            {
                PromotePendingForFrame();
                if (UnityEngine.Input.anyKeyDown) return true;
                int f = Time.frameCount;
                for (int i = 0; i < _trackedKeyCodes.Length; i++)
                {
                    if (_activeKeyDownFrame[(int)_trackedKeyCodes[i]] == f) return true;
                }
                Keyboard? kb = Keyboard.current;
                return kb != null && kb.anyKey.wasPressedThisFrame;
            }
        }

        public static string inputString => UnityEngine.Input.inputString;

        public static bool GetKeyDown(KeyCode key)
        {
            PromotePendingForFrame();
            if (UnityEngine.Input.GetKeyDown(key)) return true;
            int idx = (int)key;
            if ((uint)idx < MaxKeyEnum && _activeKeyDownFrame[idx] == Time.frameCount) return true;
            KeyControl? ctrl = ResolveKeyControl(key);
            return ctrl != null && ctrl.wasPressedThisFrame;
        }

        public static bool GetKey(KeyCode key)
        {
            PromotePendingForFrame();
            if (UnityEngine.Input.GetKey(key)) return true;
            int idx = (int)key;
            // Hizli press darbesinde Down karesi boyunca da isPressed true gibi davransin
            if ((uint)idx < MaxKeyEnum && _activeKeyDownFrame[idx] == Time.frameCount) return true;
            KeyControl? ctrl = ResolveKeyControl(key);
            return ctrl != null && ctrl.isPressed;
        }

        public static bool GetKeyUp(KeyCode key)
        {
            PromotePendingForFrame();
            if (UnityEngine.Input.GetKeyUp(key)) return true;
            int idx = (int)key;
            if ((uint)idx < MaxKeyEnum && _activeKeyUpFrame[idx] == Time.frameCount) return true;
            KeyControl? ctrl = ResolveKeyControl(key);
            return ctrl != null && ctrl.wasReleasedThisFrame;
        }

        public static bool GetMouseButtonDown(int button)
        {
            PromotePendingForFrame();
            if (UnityEngine.Input.GetMouseButtonDown(button)) return true;
            if ((uint)button < 3 && _activeMouseDownFrame[button] == Time.frameCount) return true;
            ButtonControl? bc = ResolveMouseButton(button);
            return bc != null && bc.wasPressedThisFrame;
        }

        public static bool GetMouseButton(int button)
        {
            PromotePendingForFrame();
            if (UnityEngine.Input.GetMouseButton(button)) return true;
            if ((uint)button < 3 && _activeMouseDownFrame[button] == Time.frameCount) return true;
            ButtonControl? bc = ResolveMouseButton(button);
            return bc != null && bc.isPressed;
        }

        public static bool GetMouseButtonUp(int button)
        {
            PromotePendingForFrame();
            if (UnityEngine.Input.GetMouseButtonUp(button)) return true;
            if ((uint)button < 3 && _activeMouseUpFrame[button] == Time.frameCount) return true;
            ButtonControl? bc = ResolveMouseButton(button);
            return bc != null && bc.wasReleasedThisFrame;
        }

        public static bool WasSimulatedMousePressedThisFrame(int button)
        {
            PromotePendingForFrame();
            if (UnityEngine.Input.GetMouseButtonDown(button)) return false;
            if ((uint)button < 3 && _activeMouseDownFrame[button] == Time.frameCount) return true;
            ButtonControl? bc = ResolveMouseButton(button);
            return bc != null && bc.wasPressedThisFrame;
        }

        /// <summary>
        /// Gercek donanim tiklamasini GUI.Button uzerinden, Unity.InputSystem simulasyon tiklamasini ise
        /// Repaint sirasinda Bottom-Left -> IMGUI Top-Left koordinat eslemesi ile cift tetikleme olmadan isler.
        /// </summary>
        public static bool DualGuiButton(Rect rect, GUIContent content, GUIStyle style)
        {
            if (GUI.Button(rect, content, style))
            {
                _lastGuiButtonConsumedFrame = Time.frameCount;
                return true;
            }
            return CheckSimulatedGuiHit(rect);
        }

        public static bool DualGuiButton(Rect rect, GUIContent content)
        {
            if (GUI.Button(rect, content))
            {
                _lastGuiButtonConsumedFrame = Time.frameCount;
                return true;
            }
            return CheckSimulatedGuiHit(rect);
        }

        public static bool DualGuiButton(Rect rect, string text)
        {
            if (GUI.Button(rect, text))
            {
                _lastGuiButtonConsumedFrame = Time.frameCount;
                return true;
            }
            return CheckSimulatedGuiHit(rect);
        }

        private static bool CheckSimulatedGuiHit(Rect rect)
        {
            Event? ev = Event.current;
            if (ev == null || ev.type != EventType.Repaint) return false;
            int f = Time.frameCount;
            if (_lastGuiButtonConsumedFrame == f) return false;
            if (!WasSimulatedMousePressedThisFrame(0)) return false;

            Mouse? m = Mouse.current;
            Vector2 mp = m != null ? m.position.ReadValue() : (Vector2)mousePosition;
            Vector2 guiPos = new Vector2(mp.x, Screen.height - mp.y);
            if (!rect.Contains(guiPos)) return false;

            _lastGuiButtonConsumedFrame = f;
            return true;
        }

        public static float GetAxis(string axisName) => GetAxisRaw(axisName);

        public static float GetAxisRaw(string axisName)
        {
            PromotePendingForFrame();
            float leg = UnityEngine.Input.GetAxisRaw(axisName);
            if (Mathf.Abs(leg) > 1e-4f) return leg;

            switch (axisName)
            {
                case "Horizontal":
                    float hx = 0f;
                    if (GetKey(KeyCode.D) || GetKey(KeyCode.RightArrow)) hx += 1f;
                    if (GetKey(KeyCode.A) || GetKey(KeyCode.LeftArrow)) hx -= 1f;
                    return hx;
                case "Vertical":
                    float vz = 0f;
                    if (GetKey(KeyCode.W) || GetKey(KeyCode.UpArrow)) vz += 1f;
                    if (GetKey(KeyCode.S) || GetKey(KeyCode.DownArrow)) vz -= 1f;
                    return vz;
                case "Mouse X":
                    return Mouse.current != null ? Mouse.current.delta.ReadValue().x * 0.1f : 0f;
                case "Mouse Y":
                    return Mouse.current != null ? Mouse.current.delta.ReadValue().y * 0.1f : 0f;
                case "Mouse ScrollWheel":
                    return mouseScrollDelta.y * 0.1f;
                default:
                    return 0f;
            }
        }

        private static ButtonControl? ResolveMouseButton(int button)
        {
            Mouse? m = Mouse.current;
            if (m == null) return null;
            return button switch
            {
                0 => m.leftButton,
                1 => m.rightButton,
                2 => m.middleButton,
                _ => null
            };
        }

        private static KeyControl? ResolveKeyControl(KeyCode key)
        {
            Keyboard? kb = Keyboard.current;
            if (kb == null) return null;
            return key switch
            {
                KeyCode.A => kb.aKey,
                KeyCode.B => kb.bKey,
                KeyCode.C => kb.cKey,
                KeyCode.D => kb.dKey,
                KeyCode.E => kb.eKey,
                KeyCode.F => kb.fKey,
                KeyCode.G => kb.gKey,
                KeyCode.H => kb.hKey,
                KeyCode.I => kb.iKey,
                KeyCode.J => kb.jKey,
                KeyCode.K => kb.kKey,
                KeyCode.L => kb.lKey,
                KeyCode.M => kb.mKey,
                KeyCode.N => kb.nKey,
                KeyCode.O => kb.oKey,
                KeyCode.P => kb.pKey,
                KeyCode.Q => kb.qKey,
                KeyCode.R => kb.rKey,
                KeyCode.S => kb.sKey,
                KeyCode.T => kb.tKey,
                KeyCode.U => kb.uKey,
                KeyCode.V => kb.vKey,
                KeyCode.W => kb.wKey,
                KeyCode.X => kb.xKey,
                KeyCode.Y => kb.yKey,
                KeyCode.Z => kb.zKey,
                KeyCode.Alpha0 => kb.digit0Key,
                KeyCode.Alpha1 => kb.digit1Key,
                KeyCode.Alpha2 => kb.digit2Key,
                KeyCode.Alpha3 => kb.digit3Key,
                KeyCode.Alpha4 => kb.digit4Key,
                KeyCode.Alpha5 => kb.digit5Key,
                KeyCode.Alpha6 => kb.digit6Key,
                KeyCode.Alpha7 => kb.digit7Key,
                KeyCode.Alpha8 => kb.digit8Key,
                KeyCode.Alpha9 => kb.digit9Key,
                KeyCode.Keypad0 => kb.numpad0Key,
                KeyCode.Keypad1 => kb.numpad1Key,
                KeyCode.Keypad2 => kb.numpad2Key,
                KeyCode.Keypad3 => kb.numpad3Key,
                KeyCode.Keypad4 => kb.numpad4Key,
                KeyCode.Keypad5 => kb.numpad5Key,
                KeyCode.Keypad6 => kb.numpad6Key,
                KeyCode.Keypad7 => kb.numpad7Key,
                KeyCode.Keypad8 => kb.numpad8Key,
                KeyCode.Keypad9 => kb.numpad9Key,
                KeyCode.F1 => kb.f1Key,
                KeyCode.F2 => kb.f2Key,
                KeyCode.F3 => kb.f3Key,
                KeyCode.F4 => kb.f4Key,
                KeyCode.F5 => kb.f5Key,
                KeyCode.F6 => kb.f6Key,
                KeyCode.F7 => kb.f7Key,
                KeyCode.F8 => kb.f8Key,
                KeyCode.F9 => kb.f9Key,
                KeyCode.F10 => kb.f10Key,
                KeyCode.F11 => kb.f11Key,
                KeyCode.F12 => kb.f12Key,
                KeyCode.Space => kb.spaceKey,
                KeyCode.Return => kb.enterKey,
                KeyCode.KeypadEnter => kb.numpadEnterKey,
                KeyCode.Escape => kb.escapeKey,
                KeyCode.Tab => kb.tabKey,
                KeyCode.Backspace => kb.backspaceKey,
                KeyCode.Delete => kb.deleteKey,
                KeyCode.LeftControl => kb.leftCtrlKey,
                KeyCode.RightControl => kb.rightCtrlKey,
                KeyCode.LeftAlt => kb.leftAltKey,
                KeyCode.RightAlt => kb.rightAltKey,
                KeyCode.LeftShift => kb.leftShiftKey,
                KeyCode.RightShift => kb.rightShiftKey,
                KeyCode.UpArrow => kb.upArrowKey,
                KeyCode.DownArrow => kb.downArrowKey,
                KeyCode.LeftArrow => kb.leftArrowKey,
                KeyCode.RightArrow => kb.rightArrowKey,
                KeyCode.PageUp => kb.pageUpKey,
                KeyCode.PageDown => kb.pageDownKey,
                KeyCode.Home => kb.homeKey,
                KeyCode.End => kb.endKey,
                KeyCode.Insert => kb.insertKey,
                KeyCode.BackQuote => kb.backquoteKey,
                KeyCode.Minus => kb.minusKey,
                KeyCode.Equals => kb.equalsKey,
                KeyCode.LeftBracket => kb.leftBracketKey,
                KeyCode.RightBracket => kb.rightBracketKey,
                _ => null
            };
        }
    }
}
#endif
