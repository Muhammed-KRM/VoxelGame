#nullable enable
using System;

namespace Stratocraft.UI.Input
{
    public enum ModalLayerId : byte
    {
        None = 0,
        MainMenu = 1,
        PauseMenu = 2,
        SettingsModal = 3,
        InventoryOrChest = 4,
        RecipeBook = 5,
        CreativeCatalog = 6,
        UnifiedRadialWheel = 7,
        ArchitectOverheadCamera = 8,
        ModStudio = 9,
        StoneKnapping = 10,
        BodyInspect = 11,
        DownedOrDeathScreen = 12,
        ReconnectOrErrorDialog = 13
    }

    /// <summary>
    /// Tum UI Toolkit ve mevcut OnGUI modallarini tek LIFO yiginda yoneten sifir-GC kilit hakemi.
    /// DBG-UI-02 ve DBG-UI-04 hatalarini kokunden ortadan kaldirir.
    /// </summary>
    public sealed class ModalInputAndCursorStack
    {
        private const int MaxLayers = 16;
        private readonly ModalLayerId[] _layers = new ModalLayerId[MaxLayers];
        private int _count;

        public int ActiveCount => _count;

        public ModalLayerId TopLayer => _count > 0 ? _layers[_count - 1] : ModalLayerId.None;

        public bool ShouldBlockGameplayMovementAndCombat => _count > 0;

        public bool ShouldUnlockAndShowCursor => _count > 0 && TopLayer != ModalLayerId.ArchitectOverheadCamera;

        public bool ShouldSuppressWorldCrosshairPrompts => _count > 0;

        public bool Contains(ModalLayerId layer)
        {
            if (layer == ModalLayerId.None)
            {
                return false;
            }

            for (int i = 0; i < _count; i++)
            {
                if (_layers[i] == layer)
                {
                    return true;
                }
            }

            return false;
        }

        public void PushOrPromote(ModalLayerId layer)
        {
            if (layer == ModalLayerId.None)
            {
                return;
            }

            int existing = IndexOf(layer);
            if (existing >= 0)
            {
                // Promote existing layer to top of stack without allocating
                for (int i = existing; i < _count - 1; i++)
                {
                    _layers[i] = _layers[i + 1];
                }

                _layers[_count - 1] = layer;
                return;
            }

            if (_count < MaxLayers)
            {
                _layers[_count++] = layer;
            }
        }

        public bool Remove(ModalLayerId layer)
        {
            int idx = IndexOf(layer);
            if (idx < 0)
            {
                return false;
            }

            for (int i = idx; i < _count - 1; i++)
            {
                _layers[i] = _layers[i + 1];
            }

            _layers[--_count] = ModalLayerId.None;
            return true;
        }

        public ModalLayerId PopTopForEscapeKey()
        {
            if (_count == 0)
            {
                return ModalLayerId.None;
            }

            ModalLayerId top = _layers[--_count];
            _layers[_count] = ModalLayerId.None;
            return top;
        }

        public void ClearAllForGameplayStart()
        {
            for (int i = 0; i < _count; i++)
            {
                _layers[i] = ModalLayerId.None;
            }

            _count = 0;
        }

        private int IndexOf(ModalLayerId layer)
        {
            for (int i = 0; i < _count; i++)
            {
                if (_layers[i] == layer)
                {
                    return i;
                }
            }

            return -1;
        }
    }
}
