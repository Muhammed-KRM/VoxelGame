#nullable enable
using System;

namespace Stratocraft.Core.Construction
{
    public enum DualInputSource : byte
    {
        None = 0,
        LegacyHardware = 1,
        InputSystemSimulated = 2
    }

    /// <summary>
    /// Zero-GC struct-friendly reader for Legacy hardware input (UnityEngine.Input in Unity,
    /// deterministic mock struct in .NET 10 StandaloneCoreTests).
    /// </summary>
    public interface ILegacyInputSource
    {
        bool GetKeyDown(int keyCode);
        bool GetKey(int keyCode);
        bool GetMouseButtonDown(int button);
        bool GetMouseButton(int button);
    }

    /// <summary>
    /// Pure C# 0-GC edge coalescer that unifies Legacy hardware input and Unity.InputSystem
    /// simulated/device input, suppressing the 2-frame [F, F+2] cross-backend echo window
    /// and strictly isolating real OS mouse clicks from simulated GUI hits.
    /// </summary>
    public sealed class DualInputCoalescerState
    {
        public const int MaxKeyCode = 512;
        public const int MaxMouseButtons = 3;
        public const int LegacyEchoSuppressFrames = 2;

        private const int InvalidFrame = -1000;

        private int _currentFrame = InvalidFrame;
        private int _lastGuiButtonConsumedFrame = InvalidFrame;

        // Keyboard state (pre-allocated flat arrays, zero allocations after construction)
        private readonly bool[] _pendingSimKeyDown = new bool[MaxKeyCode];
        private readonly int[] _pendingSimKeyDownExpireFrame = new int[MaxKeyCode];
        private readonly bool[] _pendingSimKeyUp = new bool[MaxKeyCode];
        private readonly int[] _pendingSimKeyUpExpireFrame = new int[MaxKeyCode];
        private readonly int[] _activeKeyDownFrame = new int[MaxKeyCode];
        private readonly DualInputSource[] _activeKeyDownSource = new DualInputSource[MaxKeyCode];
        private readonly int[] _activeKeyUpFrame = new int[MaxKeyCode];
        private readonly int[] _consumedKeyDownFrame = new int[MaxKeyCode];
        private readonly int[] _lastLegacyKeyDownFrame = new int[MaxKeyCode];
        private readonly int[] _lastLegacyKeyUpFrame = new int[MaxKeyCode];
        private readonly bool[] _legacyKeyHeld = new bool[MaxKeyCode];
        private readonly int[] _lastSimKeyDownFrame = new int[MaxKeyCode];
        private readonly int[] _lastActivatedKeyDownFrame = new int[MaxKeyCode];

        // Mouse state (pre-allocated flat arrays, OS Pointer vs Simulated Pointer isolation)
        private readonly bool[] _pendingSimMouseDown = new bool[MaxMouseButtons];
        private readonly int[] _pendingSimMouseDownExpireFrame = new int[MaxMouseButtons];
        private readonly bool[] _pendingSimMouseUp = new bool[MaxMouseButtons];
        private readonly int[] _pendingSimMouseUpExpireFrame = new int[MaxMouseButtons];
        private readonly int[] _activeMouseDownFrame = new int[MaxMouseButtons];
        private readonly DualInputSource[] _activeMouseDownSource = new DualInputSource[MaxMouseButtons];
        private readonly int[] _activeMouseUpFrame = new int[MaxMouseButtons];
        private readonly int[] _consumedMouseDownFrame = new int[MaxMouseButtons];
        private readonly int[] _lastLegacyMouseDownFrame = new int[MaxMouseButtons];
        private readonly int[] _lastLegacyMouseUpFrame = new int[MaxMouseButtons];
        private readonly bool[] _legacyMouseHeld = new bool[MaxMouseButtons];
        private readonly int[] _lastSimMouseDownFrame = new int[MaxMouseButtons];
        private readonly int[] _lastActivatedMouseDownFrame = new int[MaxMouseButtons];

        public int KeyToggleBounceCount { get; private set; }
        public int SuppressedEchoCount { get; private set; }
        public int CurrentFrame => _currentFrame;

        public DualInputCoalescerState()
        {
            Reset();
        }

        public void Reset()
        {
            _currentFrame = InvalidFrame;
            _lastGuiButtonConsumedFrame = InvalidFrame;
            KeyToggleBounceCount = 0;
            SuppressedEchoCount = 0;

            for (int i = 0; i < MaxKeyCode; i++)
            {
                _pendingSimKeyDown[i] = false;
                _pendingSimKeyDownExpireFrame[i] = InvalidFrame;
                _pendingSimKeyUp[i] = false;
                _pendingSimKeyUpExpireFrame[i] = InvalidFrame;
                _activeKeyDownFrame[i] = InvalidFrame;
                _activeKeyDownSource[i] = DualInputSource.None;
                _activeKeyUpFrame[i] = InvalidFrame;
                _consumedKeyDownFrame[i] = InvalidFrame;
                _lastLegacyKeyDownFrame[i] = InvalidFrame;
                _lastLegacyKeyUpFrame[i] = InvalidFrame;
                _legacyKeyHeld[i] = false;
                _lastSimKeyDownFrame[i] = InvalidFrame;
                _lastActivatedKeyDownFrame[i] = InvalidFrame;
            }

            for (int b = 0; b < MaxMouseButtons; b++)
            {
                _pendingSimMouseDown[b] = false;
                _pendingSimMouseDownExpireFrame[b] = InvalidFrame;
                _pendingSimMouseUp[b] = false;
                _pendingSimMouseUpExpireFrame[b] = InvalidFrame;
                _activeMouseDownFrame[b] = InvalidFrame;
                _activeMouseDownSource[b] = DualInputSource.None;
                _activeMouseUpFrame[b] = InvalidFrame;
                _consumedMouseDownFrame[b] = InvalidFrame;
                _lastLegacyMouseDownFrame[b] = InvalidFrame;
                _lastLegacyMouseUpFrame[b] = InvalidFrame;
                _legacyMouseHeld[b] = false;
                _lastSimMouseDownFrame[b] = InvalidFrame;
                _lastActivatedMouseDownFrame[b] = InvalidFrame;
            }
        }

        public void BeginFrame<TLegacy>(int frameIndex, in TLegacy legacy)
            where TLegacy : struct, ILegacyInputSource
        {
            if (_currentFrame == frameIndex)
            {
                return;
            }

            _currentFrame = frameIndex;

            for (int idx = 0; idx < MaxKeyCode; idx++)
            {
                StepKeyForFrame(idx, frameIndex, in legacy);
            }

            for (int b = 0; b < MaxMouseButtons; b++)
            {
                StepMouseForFrame(b, frameIndex, in legacy);
            }
        }

        public void BeginFrame<TLegacy>(int frameIndex, ReadOnlySpan<int> trackedKeyCodes, in TLegacy legacy)
            where TLegacy : struct, ILegacyInputSource
        {
            if (_currentFrame == frameIndex)
            {
                return;
            }

            _currentFrame = frameIndex;

            for (int i = 0; i < trackedKeyCodes.Length; i++)
            {
                int idx = trackedKeyCodes[i];
                if ((uint)idx < MaxKeyCode)
                {
                    StepKeyForFrame(idx, frameIndex, in legacy);
                }
            }

            for (int b = 0; b < MaxMouseButtons; b++)
            {
                StepMouseForFrame(b, frameIndex, in legacy);
            }
        }

        public void RecordInputSystemKeyPress(int keyCode, int frameIndex, bool isFromRealHardwareDevice = false)
        {
            if ((uint)keyCode >= MaxKeyCode)
            {
                return;
            }

            bool suppressedByLegacy =
                _legacyKeyHeld[keyCode] ||
                IsWithinSuppressWindow(frameIndex, _lastLegacyKeyDownFrame[keyCode]) ||
                (_currentFrame != InvalidFrame && IsWithinSuppressWindow(_currentFrame, _lastLegacyKeyDownFrame[keyCode]));

            if (suppressedByLegacy)
            {
                SuppressedEchoCount++;
                return;
            }

            // Prevent same-frame duplicate enqueueing or real-hardware echo bounce within suppression window
            if (_activeKeyDownFrame[keyCode] == frameIndex ||
                _consumedKeyDownFrame[keyCode] == frameIndex ||
                (isFromRealHardwareDevice && IsWithinSuppressWindow(frameIndex, _lastSimKeyDownFrame[keyCode])))
            {
                SuppressedEchoCount++;
                return;
            }

            _pendingSimKeyDown[keyCode] = true;
            _pendingSimKeyDownExpireFrame[keyCode] = frameIndex + 1;
        }

        public void RecordInputSystemKeyRelease(int keyCode, int frameIndex)
        {
            if ((uint)keyCode >= MaxKeyCode)
            {
                return;
            }

            _pendingSimKeyUp[keyCode] = true;
            _pendingSimKeyUpExpireFrame[keyCode] = frameIndex + 2;
        }

        public void RecordInputSystemMousePress(int button, int frameIndex, bool isFromRealHardwareDevice = false)
        {
            if ((uint)button >= MaxMouseButtons)
            {
                return;
            }

            bool suppressedByLegacy =
                _legacyMouseHeld[button] ||
                IsWithinSuppressWindow(frameIndex, _lastLegacyMouseDownFrame[button]) ||
                IsWithinSuppressWindow(frameIndex, _lastLegacyMouseUpFrame[button]) ||
                (_currentFrame != InvalidFrame &&
                 (IsWithinSuppressWindow(_currentFrame, _lastLegacyMouseDownFrame[button]) ||
                  IsWithinSuppressWindow(_currentFrame, _lastLegacyMouseUpFrame[button])));

            if (suppressedByLegacy)
            {
                SuppressedEchoCount++;
                return;
            }

            if (_activeMouseDownFrame[button] == frameIndex ||
                _consumedMouseDownFrame[button] == frameIndex ||
                (isFromRealHardwareDevice && IsWithinSuppressWindow(frameIndex, _lastSimMouseDownFrame[button])))
            {
                SuppressedEchoCount++;
                return;
            }

            _pendingSimMouseDown[button] = true;
            _pendingSimMouseDownExpireFrame[button] = frameIndex + 1;
        }

        public void RecordInputSystemMouseRelease(int button, int frameIndex)
        {
            if ((uint)button >= MaxMouseButtons)
            {
                return;
            }

            _pendingSimMouseUp[button] = true;
            _pendingSimMouseUpExpireFrame[button] = frameIndex + 2;
        }

        public bool QueryKeyDown(int keyCode, out DualInputSource source)
        {
            source = DualInputSource.None;
            if ((uint)keyCode >= MaxKeyCode || _currentFrame == InvalidFrame)
            {
                return false;
            }

            if (_consumedKeyDownFrame[keyCode] == _currentFrame)
            {
                return false;
            }

            if (_activeKeyDownFrame[keyCode] == _currentFrame)
            {
                source = _activeKeyDownSource[keyCode];
                return true;
            }

            if (_pendingSimKeyDown[keyCode])
            {
                bool isLegacyEcho =
                    _legacyKeyHeld[keyCode] ||
                    IsWithinSuppressWindow(_currentFrame, _lastLegacyKeyDownFrame[keyCode]);

                if (isLegacyEcho)
                {
                    _pendingSimKeyDown[keyCode] = false;
                    SuppressedEchoCount++;
                    return false;
                }

                if (_currentFrame <= _pendingSimKeyDownExpireFrame[keyCode])
                {
                    _pendingSimKeyDown[keyCode] = false;
                    _lastSimKeyDownFrame[keyCode] = _currentFrame;
                    ActivateKeyDown(keyCode, _currentFrame, DualInputSource.InputSystemSimulated);
                    source = DualInputSource.InputSystemSimulated;
                    return true;
                }

                _pendingSimKeyDown[keyCode] = false;
            }

            return false;
        }

        public bool ConsumeKeyDown(int keyCode, out DualInputSource source)
        {
            if (!QueryKeyDown(keyCode, out source))
            {
                return false;
            }

            _consumedKeyDownFrame[keyCode] = _currentFrame;
            return true;
        }

        public bool QueryKeyUp(int keyCode)
        {
            if ((uint)keyCode >= MaxKeyCode || _currentFrame == InvalidFrame)
            {
                return false;
            }

            return _activeKeyUpFrame[keyCode] == _currentFrame;
        }

        public bool QueryMouseDown(int button, out DualInputSource source)
        {
            source = DualInputSource.None;
            if ((uint)button >= MaxMouseButtons || _currentFrame == InvalidFrame)
            {
                return false;
            }

            if (_consumedMouseDownFrame[button] == _currentFrame)
            {
                return false;
            }

            if (_activeMouseDownFrame[button] == _currentFrame)
            {
                source = _activeMouseDownSource[button];
                return true;
            }

            if (_pendingSimMouseDown[button])
            {
                bool isLegacyEcho =
                    _legacyMouseHeld[button] ||
                    IsWithinSuppressWindow(_currentFrame, _lastLegacyMouseDownFrame[button]) ||
                    IsWithinSuppressWindow(_currentFrame, _lastLegacyMouseUpFrame[button]);

                if (isLegacyEcho)
                {
                    _pendingSimMouseDown[button] = false;
                    SuppressedEchoCount++;
                    return false;
                }

                if (_currentFrame <= _pendingSimMouseDownExpireFrame[button])
                {
                    _pendingSimMouseDown[button] = false;
                    _lastSimMouseDownFrame[button] = _currentFrame;
                    ActivateMouseDown(button, _currentFrame, DualInputSource.InputSystemSimulated);
                    source = DualInputSource.InputSystemSimulated;
                    return true;
                }

                _pendingSimMouseDown[button] = false;
            }

            return false;
        }

        public bool ConsumeMouseDown(int button, out DualInputSource source)
        {
            if (!QueryMouseDown(button, out source))
            {
                return false;
            }

            _consumedMouseDownFrame[button] = _currentFrame;
            return true;
        }

        public bool QueryMouseUp(int button)
        {
            if ((uint)button >= MaxMouseButtons || _currentFrame == InvalidFrame)
            {
                return false;
            }

            return _activeMouseUpFrame[button] == _currentFrame;
        }

        /// <summary>
        /// Strictly isolates real OS mouse clicks (handled by IMGUI GUI.Button on MouseUp)
        /// from pure InputSystem simulated pointer clicks. Returns true ONLY when no real OS
        /// mouse session is active or within the 2-frame post-release suppression window.
        /// </summary>
        public bool CanTriggerSimulatedGuiHit(
            int button,
            bool currentOsMouseHeld,
            bool osMouseDownThisFrame,
            bool simMouseDownThisFrame)
        {
            if ((uint)button >= MaxMouseButtons)
            {
                return false;
            }

            if (currentOsMouseHeld || osMouseDownThisFrame || _legacyMouseHeld[button])
            {
                return false;
            }

            if (_currentFrame != InvalidFrame)
            {
                if (_lastGuiButtonConsumedFrame == _currentFrame ||
                    _consumedMouseDownFrame[button] == _currentFrame)
                {
                    return false;
                }

                if (IsWithinSuppressWindow(_currentFrame, _lastLegacyMouseDownFrame[button]) ||
                    IsWithinSuppressWindow(_currentFrame, _lastLegacyMouseUpFrame[button]))
                {
                    return false;
                }
            }

            return simMouseDownThisFrame;
        }

        public void MarkGuiButtonConsumed(int frameIndex, bool wasSimulated)
        {
            _lastGuiButtonConsumedFrame = frameIndex;
            if (wasSimulated)
            {
                _consumedMouseDownFrame[0] = frameIndex;
            }
        }

        public bool WasGuiButtonConsumedOnFrame(int frameIndex)
        {
            return _lastGuiButtonConsumedFrame == frameIndex;
        }

        public bool IsLegacyMouseSessionSuppressed(int button, int frameIndex)
        {
            if ((uint)button >= MaxMouseButtons)
            {
                return false;
            }

            return _legacyMouseHeld[button] ||
                   IsWithinSuppressWindow(frameIndex, _lastLegacyMouseDownFrame[button]) ||
                   IsWithinSuppressWindow(frameIndex, _lastLegacyMouseUpFrame[button]);
        }

        private void StepKeyForFrame<TLegacy>(int idx, int frameIndex, in TLegacy legacy)
            where TLegacy : struct, ILegacyInputSource
        {
            bool legacyDown = legacy.GetKeyDown(idx);
            bool legacyHeld = legacy.GetKey(idx);

            if (_legacyKeyHeld[idx] && !legacyHeld)
            {
                _lastLegacyKeyUpFrame[idx] = frameIndex;
            }
            _legacyKeyHeld[idx] = legacyHeld;

            if (legacyDown)
            {
                _lastLegacyKeyDownFrame[idx] = frameIndex;
                if (!legacyHeld)
                {
                    _lastLegacyKeyUpFrame[idx] = frameIndex;
                }

                if (_pendingSimKeyDown[idx])
                {
                    _pendingSimKeyDown[idx] = false;
                    SuppressedEchoCount++;
                }

                // Reverse echo guard: if an un-suppressed InputSystem press already fired on [F-2, F-1]
                // and Legacy hardware arrives late, suppress the delayed Legacy echo so toggle fires strictly once.
                if (IsWithinSuppressWindow(frameIndex, _lastSimKeyDownFrame[idx]))
                {
                    SuppressedEchoCount++;
                }
                else
                {
                    ActivateKeyDown(idx, frameIndex, DualInputSource.LegacyHardware);
                }
            }
            else if (_pendingSimKeyDown[idx])
            {
                _pendingSimKeyDown[idx] = false;
                bool isLegacyEcho =
                    legacyHeld ||
                    IsWithinSuppressWindow(frameIndex, _lastLegacyKeyDownFrame[idx]);

                if (isLegacyEcho)
                {
                    SuppressedEchoCount++;
                }
                else if (frameIndex <= _pendingSimKeyDownExpireFrame[idx])
                {
                    _lastSimKeyDownFrame[idx] = frameIndex;
                    ActivateKeyDown(idx, frameIndex, DualInputSource.InputSystemSimulated);
                }
            }
            else if (_pendingSimKeyUp[idx])
            {
                _pendingSimKeyUp[idx] = false;
                if (frameIndex <= _pendingSimKeyUpExpireFrame[idx])
                {
                    _activeKeyUpFrame[idx] = frameIndex;
                }
            }
        }

        private void StepMouseForFrame<TLegacy>(int button, int frameIndex, in TLegacy legacy)
            where TLegacy : struct, ILegacyInputSource
        {
            bool legacyDown = legacy.GetMouseButtonDown(button);
            bool legacyHeld = legacy.GetMouseButton(button);

            if (_legacyMouseHeld[button] && !legacyHeld)
            {
                _lastLegacyMouseUpFrame[button] = frameIndex;
            }
            _legacyMouseHeld[button] = legacyHeld;

            if (legacyDown)
            {
                _lastLegacyMouseDownFrame[button] = frameIndex;
                if (!legacyHeld)
                {
                    _lastLegacyMouseUpFrame[button] = frameIndex;
                }

                if (_pendingSimMouseDown[button])
                {
                    _pendingSimMouseDown[button] = false;
                    SuppressedEchoCount++;
                }

                if (IsWithinSuppressWindow(frameIndex, _lastSimMouseDownFrame[button]))
                {
                    SuppressedEchoCount++;
                }
                else
                {
                    ActivateMouseDown(button, frameIndex, DualInputSource.LegacyHardware);
                }
            }
            else if (_pendingSimMouseDown[button])
            {
                _pendingSimMouseDown[button] = false;
                bool isLegacyEcho =
                    legacyHeld ||
                    IsWithinSuppressWindow(frameIndex, _lastLegacyMouseDownFrame[button]) ||
                    IsWithinSuppressWindow(frameIndex, _lastLegacyMouseUpFrame[button]);

                if (isLegacyEcho)
                {
                    SuppressedEchoCount++;
                }
                else if (frameIndex <= _pendingSimMouseDownExpireFrame[button])
                {
                    _lastSimMouseDownFrame[button] = frameIndex;
                    ActivateMouseDown(button, frameIndex, DualInputSource.InputSystemSimulated);
                }
            }
            else if (_pendingSimMouseUp[button])
            {
                _pendingSimMouseUp[button] = false;
                if (frameIndex <= _pendingSimMouseUpExpireFrame[button])
                {
                    _activeMouseUpFrame[button] = frameIndex;
                }
            }
        }

        private void ActivateKeyDown(int keyCode, int frameIndex, DualInputSource source)
        {
            if (_lastActivatedKeyDownFrame[keyCode] != InvalidFrame &&
                frameIndex > _lastActivatedKeyDownFrame[keyCode] &&
                (frameIndex - _lastActivatedKeyDownFrame[keyCode]) <= LegacyEchoSuppressFrames)
            {
                KeyToggleBounceCount++;
            }

            _lastActivatedKeyDownFrame[keyCode] = frameIndex;
            _activeKeyDownFrame[keyCode] = frameIndex;
            _activeKeyDownSource[keyCode] = source;
        }

        private void ActivateMouseDown(int button, int frameIndex, DualInputSource source)
        {
            _lastActivatedMouseDownFrame[button] = frameIndex;
            _activeMouseDownFrame[button] = frameIndex;
            _activeMouseDownSource[button] = source;
        }

        private static bool IsWithinSuppressWindow(int currentFrame, int stampFrame)
        {
            if (stampFrame == InvalidFrame)
            {
                return false;
            }

            int delta = currentFrame - stampFrame;
            return delta >= 0 && delta <= LegacyEchoSuppressFrames;
        }
    }
}
