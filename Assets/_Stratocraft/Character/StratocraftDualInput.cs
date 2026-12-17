#if UNITY_5_3_OR_NEWER
#nullable enable
using System;
using Stratocraft.Core.Construction;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.LowLevel;

namespace Stratocraft.Character
{
    /// <summary>
    /// 0-GC cift kaynakli giris koprusu: hem Legacy UnityEngine.Input (gercek donanim)
    /// hem de Unity.InputSystem (Keyboard.current / Mouse.current, or. Unity MCP simule edilmis tus/fare)
    /// olaylarini DualInputCoalescerState uzerinden birlestirir.
    /// F..F+2 capraz arka-uc yankilarini bastirir, tekil tuketim (ConsumeKeyDown/ConsumeMouseButtonDown)
    /// saglar ve DualGuiButton icinde gercek OS fare tiklamasini simule fareden kesin izole eder.
    /// </summary>
    public static class StratocraftDualInput
    {
        private const int MaxKeyEnum = DualInputCoalescerState.MaxKeyCode;
        private const int GuiToggleWindowFrames = 6;

        private readonly struct UnityLegacyInputSource : ILegacyInputSource
        {
            public bool GetKeyDown(int keyCode) => UnityEngine.Input.GetKeyDown((KeyCode)keyCode);
            public bool GetKey(int keyCode) => UnityEngine.Input.GetKey((KeyCode)keyCode);
            public bool GetMouseButtonDown(int button) => UnityEngine.Input.GetMouseButtonDown(button);
            public bool GetMouseButton(int button) => UnityEngine.Input.GetMouseButton(button);
        }

        private static readonly UnityLegacyInputSource _unityLegacySource = default;
        private static readonly DualInputCoalescerState _coalescer = new DualInputCoalescerState();

        private static bool _hooked;
        private static int _promotedUnityFrame = -1;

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

        private static readonly int[] _trackedKeyIndices;
        private static readonly bool[] _isTrackedKey = new bool[MaxKeyEnum];
        private static readonly int[] _lastLoggedEdgeFrame = new int[MaxKeyEnum];

        private static Vector3 _lastLegacyMousePos;
        private static Vector2 _lastSimMousePos;
        private static bool _hasLegacyInit;
        private static bool _useSimMousePos;
        private static int _lastSimEdgeFrame = -1;
        private static bool _hasSimMousePosInit;
        private static bool _wasCursorLockedForSimDelta;
        private static Vector2 _pendingSimMouseDelta;
        private static bool _hasPendingSimMouseDelta;
        private static Vector2 _activeSimMouseDelta;
        private static int _activeSimMouseDeltaFrame = -1;
        private static Vector2 _pendingScrollDelta;
        private static bool _hasPendingScroll;
        private static Vector2 _activeScrollDelta;
        private static int _activeScrollFrame = -1;
        private static int _guiToggleWindowStartFrame = -1000;
        private static int _guiTogglesInWindow;

        public static int KeyToggleBounceCount => _coalescer.KeyToggleBounceCount;

        static StratocraftDualInput()
        {
            _trackedKeyIndices = new int[_trackedKeyCodes.Length];
            for (int i = 0; i < _trackedKeyCodes.Length; i++)
            {
                int idx = (int)_trackedKeyCodes[i];
                _trackedKeyIndices[i] = idx;
                if ((uint)idx < MaxKeyEnum)
                {
                    _isTrackedKey[idx] = true;
                }
            }

            ResetState();
            EnsureHooked();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetState()
        {
            _coalescer.Reset();
            _promotedUnityFrame = -1;
            _lastLegacyMousePos = Vector3.zero;
            _lastSimMousePos = Vector2.zero;
            _hasLegacyInit = false;
            _useSimMousePos = false;
            _lastSimEdgeFrame = -1;
            _hasSimMousePosInit = false;
            _wasCursorLockedForSimDelta = false;
            _pendingSimMouseDelta = Vector2.zero;
            _hasPendingSimMouseDelta = false;
            _activeSimMouseDelta = Vector2.zero;
            _activeSimMouseDeltaFrame = -1;
            _pendingScrollDelta = Vector2.zero;
            _hasPendingScroll = false;
            _activeScrollDelta = Vector2.zero;
            _activeScrollFrame = -1;
            _guiToggleWindowStartFrame = -1000;
            _guiTogglesInWindow = 0;
            Array.Fill(_lastLoggedEdgeFrame, -1);
            _hooked = false;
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
            // Fixed / BeforeRender fazlarini yoksay; Dynamic, Manual ve Editor fazlarindan gelen
            // InputSystem olaylarini kabul et (ayni karede gelen yankilar coalescer ile ayiklanir).
            InputUpdateType updateType = InputState.currentUpdateType;
            if (updateType == InputUpdateType.Fixed || updateType == InputUpdateType.BeforeRender)
            {
                return;
            }

            int frameIndex = Time.frameCount;

            Keyboard? kb = Keyboard.current;
            if (kb != null)
            {
                for (int i = 0; i < _trackedKeyCodes.Length; i++)
                {
                    KeyCode kc = _trackedKeyCodes[i];
                    KeyControl? ctrl = ResolveKeyControl(kc);
                    if (ctrl == null) continue;
                    int idx = _trackedKeyIndices[i];
                    if (ctrl.wasPressedThisFrame)
                    {
                        _coalescer.RecordInputSystemKeyPress(idx, frameIndex, isFromRealHardwareDevice: false);
                    }
                    if (ctrl.wasReleasedThisFrame)
                    {
                        _coalescer.RecordInputSystemKeyRelease(idx, frameIndex);
                    }
                }
            }

            Mouse? mouse = Mouse.current;
            if (mouse != null)
            {
                if (mouse.leftButton.wasPressedThisFrame)
                {
                    _coalescer.RecordInputSystemMousePress(0, frameIndex, isFromRealHardwareDevice: false);
                }
                if (mouse.leftButton.wasReleasedThisFrame)
                {
                    _coalescer.RecordInputSystemMouseRelease(0, frameIndex);
                }
                if (mouse.rightButton.wasPressedThisFrame)
                {
                    _coalescer.RecordInputSystemMousePress(1, frameIndex, isFromRealHardwareDevice: false);
                }
                if (mouse.rightButton.wasReleasedThisFrame)
                {
                    _coalescer.RecordInputSystemMouseRelease(1, frameIndex);
                }
                if (mouse.middleButton.wasPressedThisFrame)
                {
                    _coalescer.RecordInputSystemMousePress(2, frameIndex, isFromRealHardwareDevice: false);
                }
                if (mouse.middleButton.wasReleasedThisFrame)
                {
                    _coalescer.RecordInputSystemMouseRelease(2, frameIndex);
                }

                Vector2 simPos = mouse.position.ReadValue();
                Vector2 rawPosDelta = _hasSimMousePosInit ? (simPos - _lastSimMousePos) : Vector2.zero;
                if (_hasSimMousePosInit &&
                    _wasCursorLockedForSimDelta &&
                    Cursor.lockState == CursorLockMode.Locked &&
                    rawPosDelta.sqrMagnitude > 0.01f)
                {
                    _pendingSimMouseDelta += rawPosDelta;
                    _hasPendingSimMouseDelta = true;
                }
                bool anyMouseBtnEdge =
                    mouse.leftButton.wasPressedThisFrame || mouse.leftButton.wasReleasedThisFrame ||
                    mouse.rightButton.wasPressedThisFrame || mouse.rightButton.wasReleasedThisFrame ||
                    mouse.middleButton.wasPressedThisFrame || mouse.middleButton.wasReleasedThisFrame;
                if (anyMouseBtnEdge || !_hasSimMousePosInit || rawPosDelta.sqrMagnitude > 0.01f)
                {
                    _lastSimMousePos = simPos;
                    _hasSimMousePosInit = true;
                    _useSimMousePos = true;
                    _lastSimEdgeFrame = frameIndex;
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
        /// Legacy donanim durumunu DualInputCoalescerState'e isler, capraz yankilari bastirir
        /// ve yalnizca saf InputSystem kenarlarini bu kareye terfi ettirir.
        /// </summary>
        private static void PromotePendingForFrame()
        {
            EnsureHooked();
            int f = Time.frameCount;
            if (_promotedUnityFrame == f) return;
            _promotedUnityFrame = f;

            _coalescer.BeginFrame(f, _trackedKeyIndices, in _unityLegacySource);

            if (_hasPendingScroll)
            {
                _hasPendingScroll = false;
                _activeScrollDelta = _pendingScrollDelta;
                _activeScrollFrame = f;
            }

            bool lockedNow = Cursor.lockState == CursorLockMode.Locked;
            if (!lockedNow || !_wasCursorLockedForSimDelta)
            {
                _pendingSimMouseDelta = Vector2.zero;
                _hasPendingSimMouseDelta = false;
                Mouse? mNow = Mouse.current;
                if (mNow != null)
                {
                    _lastSimMousePos = mNow.position.ReadValue();
                    _hasSimMousePosInit = true;
                }
            }
            else if (_hasPendingSimMouseDelta)
            {
                _activeSimMouseDelta = new Vector2(
                    Mathf.Clamp(_pendingSimMouseDelta.x, -180f, 180f),
                    Mathf.Clamp(_pendingSimMouseDelta.y, -180f, 180f));
                _activeSimMouseDeltaFrame = f;
                _pendingSimMouseDelta = Vector2.zero;
                _hasPendingSimMouseDelta = false;
            }
            _wasCursorLockedForSimDelta = lockedNow;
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
                for (int i = 0; i < _trackedKeyIndices.Length; i++)
                {
                    if (_coalescer.QueryKeyDown(_trackedKeyIndices[i], out _))
                    {
                        return true;
                    }
                }
                return false;
            }
        }

        public static string inputString => UnityEngine.Input.inputString;

        public static bool GetKeyDown(KeyCode key)
        {
            PromotePendingForFrame();
            int idx = (int)key;
            if ((uint)idx >= MaxKeyEnum || !_isTrackedKey[idx])
            {
                return UnityEngine.Input.GetKeyDown(key);
            }

            if (!_coalescer.QueryKeyDown(idx, out DualInputSource source))
            {
                return false;
            }

            if ((key == KeyCode.N || key == KeyCode.F5 || key == KeyCode.Escape) &&
                _lastLoggedEdgeFrame[idx] != Time.frameCount)
            {
                _lastLoggedEdgeFrame[idx] = Time.frameCount;
                Debug.Log($"[INPUT-CONTRACT][EDGE] key={key} frame={Time.frameCount} source={source} consumed=False bounces={_coalescer.KeyToggleBounceCount}");
            }

            return true;
        }

        public static bool ConsumeKeyDown(KeyCode key)
        {
            return ConsumeKeyDown(key, out _);
        }

        public static bool ConsumeKeyDown(KeyCode key, out DualInputSource source)
        {
            PromotePendingForFrame();
            int idx = (int)key;
            if ((uint)idx >= MaxKeyEnum || !_isTrackedKey[idx])
            {
                bool legacyDown = UnityEngine.Input.GetKeyDown(key);
                source = legacyDown ? DualInputSource.LegacyHardware : DualInputSource.None;
                return legacyDown;
            }

            if (!_coalescer.ConsumeKeyDown(idx, out source))
            {
                return false;
            }

            int f = Time.frameCount;
            _lastLoggedEdgeFrame[idx] = f;
            Debug.Log($"[INPUT-CONTRACT][EDGE] key={key} frame={f} source={source} consumed=True bounces={_coalescer.KeyToggleBounceCount}");
            return true;
        }

        public static bool GetKey(KeyCode key)
        {
            PromotePendingForFrame();
            if (UnityEngine.Input.GetKey(key)) return true;
            int idx = (int)key;
            // Hizli press darbesinde Down karesi boyunca da isPressed true gibi davransin
            if ((uint)idx < MaxKeyEnum && _coalescer.QueryKeyDown(idx, out _)) return true;
            KeyControl? ctrl = ResolveKeyControl(key);
            return ctrl != null && ctrl.isPressed;
        }

        public static bool GetKeyUp(KeyCode key)
        {
            PromotePendingForFrame();
            if (UnityEngine.Input.GetKeyUp(key)) return true;
            int idx = (int)key;
            return (uint)idx < MaxKeyEnum && _coalescer.QueryKeyUp(idx);
        }

        public static bool GetMouseButtonDown(int button)
        {
            PromotePendingForFrame();
            if ((uint)button >= DualInputCoalescerState.MaxMouseButtons)
            {
                return UnityEngine.Input.GetMouseButtonDown(button);
            }
            return _coalescer.QueryMouseDown(button, out _);
        }

        public static bool ConsumeMouseButtonDown(int button)
        {
            return ConsumeMouseButtonDown(button, out _);
        }

        public static bool ConsumeMouseButtonDown(int button, out DualInputSource source)
        {
            PromotePendingForFrame();
            if ((uint)button >= DualInputCoalescerState.MaxMouseButtons)
            {
                bool legacyDown = UnityEngine.Input.GetMouseButtonDown(button);
                source = legacyDown ? DualInputSource.LegacyHardware : DualInputSource.None;
                return legacyDown;
            }
            return _coalescer.ConsumeMouseDown(button, out source);
        }

        public static bool GetMouseButton(int button)
        {
            PromotePendingForFrame();
            if (UnityEngine.Input.GetMouseButton(button)) return true;
            if ((uint)button < DualInputCoalescerState.MaxMouseButtons && _coalescer.QueryMouseDown(button, out _)) return true;
            ButtonControl? bc = ResolveMouseButton(button);
            return bc != null && bc.isPressed;
        }

        public static bool GetMouseButtonUp(int button)
        {
            PromotePendingForFrame();
            if (UnityEngine.Input.GetMouseButtonUp(button)) return true;
            return (uint)button < DualInputCoalescerState.MaxMouseButtons && _coalescer.QueryMouseUp(button);
        }

        public static bool WasSimulatedMousePressedThisFrame(int button)
        {
            PromotePendingForFrame();
            if ((uint)button >= DualInputCoalescerState.MaxMouseButtons) return false;

            bool osHeld = UnityEngine.Input.GetMouseButton(button);
            bool osDown = UnityEngine.Input.GetMouseButtonDown(button);
            bool simDown = _coalescer.QueryMouseDown(button, out DualInputSource src) &&
                           src == DualInputSource.InputSystemSimulated;
            return _coalescer.CanTriggerSimulatedGuiHit(button, osHeld, osDown, simDown);
        }

        /// <summary>
        /// Gercek donanim tiklamasini GUI.Button uzerinden, saf Unity.InputSystem simulasyon tiklamasini ise
        /// Repaint sirasinda Bottom-Left -> IMGUI Top-Left koordinat eslemesi ile cift tetikleme olmadan isler.
        /// Gercek OS fare oturumu aktifken simule yol kesinlikle bastirilir.
        /// </summary>
        public static bool DualGuiButton(Rect rect, GUIContent content, GUIStyle style)
        {
            PromotePendingForFrame();
            if (GUI.Button(rect, content, style))
            {
                int f = Time.frameCount;
                _coalescer.MarkGuiButtonConsumed(f, wasSimulated: false);
                LogGuiContract(content?.text, f, "GuiButton", simSuppressed: true);
                return true;
            }
            return CheckSimulatedGuiHit(rect, content?.text);
        }

        public static bool DualGuiButton(Rect rect, GUIContent content)
        {
            PromotePendingForFrame();
            if (GUI.Button(rect, content))
            {
                int f = Time.frameCount;
                _coalescer.MarkGuiButtonConsumed(f, wasSimulated: false);
                LogGuiContract(content?.text, f, "GuiButton", simSuppressed: true);
                return true;
            }
            return CheckSimulatedGuiHit(rect, content?.text);
        }

        public static bool DualGuiButton(Rect rect, string text)
        {
            PromotePendingForFrame();
            if (GUI.Button(rect, text))
            {
                int f = Time.frameCount;
                _coalescer.MarkGuiButtonConsumed(f, wasSimulated: false);
                LogGuiContract(text, f, "GuiButton", simSuppressed: true);
                return true;
            }
            return CheckSimulatedGuiHit(rect, text);
        }

        private static bool CheckSimulatedGuiHit(Rect rect, string? buttonLabel)
        {
            Event? ev = Event.current;
            if (ev == null || ev.type != EventType.Repaint) return false;

            int f = Time.frameCount;
            bool osHeld = UnityEngine.Input.GetMouseButton(0);
            bool osDown = UnityEngine.Input.GetMouseButtonDown(0);
            bool simDown = _coalescer.QueryMouseDown(0, out DualInputSource src) &&
                           src == DualInputSource.InputSystemSimulated;

            if (!_coalescer.CanTriggerSimulatedGuiHit(0, osHeld, osDown, simDown))
            {
                return false;
            }

            Mouse? m = Mouse.current;
            Vector2 mp = m != null ? m.position.ReadValue() : (Vector2)mousePosition;
            Vector2 guiPos = new Vector2(mp.x, Screen.height - mp.y);
            if (!rect.Contains(guiPos)) return false;

            _coalescer.ConsumeMouseDown(0, out _);
            _coalescer.MarkGuiButtonConsumed(f, wasSimulated: true);
            LogGuiContract(buttonLabel, f, "InputSystemSimulated", simSuppressed: false);
            return true;
        }

        private static void LogGuiContract(string? rawLabel, int frame, string source, bool simSuppressed)
        {
            if (frame - _guiToggleWindowStartFrame > GuiToggleWindowFrames || frame < _guiToggleWindowStartFrame)
            {
                _guiToggleWindowStartFrame = frame;
                _guiTogglesInWindow = 1;
            }
            else
            {
                _guiTogglesInWindow++;
            }

            string label = SanitizeButtonLabel(rawLabel);
            Debug.Log($"[INPUT-CONTRACT][GUI] btn={label} frame={frame} source={source} simSuppressed={simSuppressed} togglesInWindow={_guiTogglesInWindow}");
        }

        private static string SanitizeButtonLabel(string? rawLabel)
        {
            if (string.IsNullOrWhiteSpace(rawLabel))
            {
                return "GuiButton";
            }

            string trimmed = rawLabel.Trim();
            if (trimmed.IndexOf('\n') >= 0 || trimmed.IndexOf('\r') >= 0)
            {
                trimmed = trimmed.Replace('\r', ' ').Replace('\n', ' ');
            }
            return trimmed;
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
                {
                    float d = Mouse.current != null ? Mouse.current.delta.ReadValue().x : 0f;
                    if (Mathf.Abs(d) <= 1e-4f && _activeSimMouseDeltaFrame == Time.frameCount)
                    {
                        d = _activeSimMouseDelta.x;
                    }
                    return d * 0.1f;
                }
                case "Mouse Y":
                {
                    float d = Mouse.current != null ? Mouse.current.delta.ReadValue().y : 0f;
                    if (Mathf.Abs(d) <= 1e-4f && _activeSimMouseDeltaFrame == Time.frameCount)
                    {
                        d = _activeSimMouseDelta.y;
                    }
                    return d * 0.1f;
                }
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
