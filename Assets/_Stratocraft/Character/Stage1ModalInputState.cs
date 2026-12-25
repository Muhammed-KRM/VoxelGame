#nullable enable
using System;
using System.Runtime.CompilerServices;

namespace Stratocraft.Character
{
    /// <summary>
    /// Dalga Q1.2 (QA-AK-02, QA-AK-03, QA-AK-04): Tum etkilesimli modal pencereler icin tek kaynakli bayrak seti.
    /// </summary>
    [Flags]
    public enum ActiveModalFlags : uint
    {
        None              = 0,
        EscapeMenu        = 1u << 0,
        RecipeBook        = 1u << 1,
        BackpackOrCatalog = 1u << 2,
        ModStudio         = 1u << 3,
        StoneKnapping     = 1u << 4,
        BodyInspect       = 1u << 5,
        RadialWheel       = 1u << 6,
        OverheadArchitect = 1u << 7,
        DownedBleedOut    = 1u << 8,
        DeathScreen       = 1u << 9,
        ChestWindow       = 1u << 10,
        BlueprintPlanner  = 1u << 11,
        CreativeCatalog   = 1u << 12,
        MainMenuOrUiToolkit = 1u << 13,
        GeneralTestMenu   = 1u << 14
    }

    /// <summary>
    /// Merkezi modal girdi, imlec kilidi ve Hayatta Kalma gelistirici kisayolu karar politikasi (0 B GC).
    /// </summary>
    public static class Stage1ModalInputPolicy
    {
        private const ActiveModalFlags CursorUnlockingMask =
            ActiveModalFlags.EscapeMenu |
            ActiveModalFlags.RecipeBook |
            ActiveModalFlags.BackpackOrCatalog |
            ActiveModalFlags.CreativeCatalog |
            ActiveModalFlags.ModStudio |
            ActiveModalFlags.StoneKnapping |
            ActiveModalFlags.BodyInspect |
            ActiveModalFlags.RadialWheel |
            ActiveModalFlags.OverheadArchitect |
            ActiveModalFlags.DownedBleedOut |
            ActiveModalFlags.DeathScreen |
            ActiveModalFlags.ChestWindow |
            ActiveModalFlags.MainMenuOrUiToolkit |
            ActiveModalFlags.GeneralTestMenu;

        private const ActiveModalFlags MovementBlockingMask =
            ActiveModalFlags.EscapeMenu |
            ActiveModalFlags.RecipeBook |
            ActiveModalFlags.BackpackOrCatalog |
            ActiveModalFlags.CreativeCatalog |
            ActiveModalFlags.ModStudio |
            ActiveModalFlags.StoneKnapping |
            ActiveModalFlags.BodyInspect |
            ActiveModalFlags.RadialWheel |
            ActiveModalFlags.DownedBleedOut |
            ActiveModalFlags.DeathScreen |
            ActiveModalFlags.ChestWindow |
            ActiveModalFlags.MainMenuOrUiToolkit |
            ActiveModalFlags.GeneralTestMenu;

        private const ActiveModalFlags WorldHudBlockingMask =
            ActiveModalFlags.EscapeMenu |
            ActiveModalFlags.RecipeBook |
            ActiveModalFlags.BackpackOrCatalog |
            ActiveModalFlags.CreativeCatalog |
            ActiveModalFlags.ModStudio |
            ActiveModalFlags.StoneKnapping |
            ActiveModalFlags.BodyInspect |
            ActiveModalFlags.RadialWheel |
            ActiveModalFlags.DownedBleedOut |
            ActiveModalFlags.DeathScreen |
            ActiveModalFlags.ChestWindow |
            ActiveModalFlags.MainMenuOrUiToolkit |
            ActiveModalFlags.GeneralTestMenu;

        private const ActiveModalFlags ConsumablesAndHotkeyBlockingMask =
            ActiveModalFlags.EscapeMenu |
            ActiveModalFlags.RecipeBook |
            ActiveModalFlags.BackpackOrCatalog |
            ActiveModalFlags.CreativeCatalog |
            ActiveModalFlags.ModStudio |
            ActiveModalFlags.StoneKnapping |
            ActiveModalFlags.BodyInspect |
            ActiveModalFlags.RadialWheel |
            ActiveModalFlags.DownedBleedOut |
            ActiveModalFlags.DeathScreen |
            ActiveModalFlags.ChestWindow |
            ActiveModalFlags.MainMenuOrUiToolkit |
            ActiveModalFlags.GeneralTestMenu;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool NeedsUnlockedCursor(ActiveModalFlags flags)
            => (flags & CursorUnlockingMask) != 0;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool AcceptsOnGuiMouseEvents(ActiveModalFlags flags)
            => (flags & CursorUnlockingMask) != 0 || (flags & ActiveModalFlags.BlueprintPlanner) != 0;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool BlocksPlayerMovement(ActiveModalFlags flags)
            => (flags & MovementBlockingMask) != 0;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool BlocksWorldHudOverlay(ActiveModalFlags flags)
            => (flags & WorldHudBlockingMask) != 0;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool BlocksConsumablesAndHotkeys(ActiveModalFlags flags)
            => (flags & ConsumablesAndHotkeyBlockingMask) != 0;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool BlocksGlobalHudHotkeys(ActiveModalFlags flags)
            => (flags & (ActiveModalFlags.EscapeMenu |
                         ActiveModalFlags.RecipeBook |
                         ActiveModalFlags.ModStudio |
                         ActiveModalFlags.StoneKnapping |
                         ActiveModalFlags.BodyInspect |
                         ActiveModalFlags.RadialWheel |
                         ActiveModalFlags.DownedBleedOut |
                         ActiveModalFlags.DeathScreen |
                         ActiveModalFlags.ChestWindow |
                         ActiveModalFlags.MainMenuOrUiToolkit |
                         ActiveModalFlags.GeneralTestMenu)) != 0;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool ShouldRelockCursorOnLeftClick(ActiveModalFlags flags)
            => !NeedsUnlockedCursor(flags);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool AllowsDestructiveDebugHotkey(bool isCreativeMode, bool ctrlHeld, bool shiftHeld)
            => isCreativeMode && ctrlHeld && shiftHeld;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float ComputeEffectiveCreatureAggression(int difficultyPreset, float rawAggroMult)
        {
            if (!float.IsFinite(rawAggroMult)) return 1.0f;
            if (difficultyPreset == 0 && rawAggroMult <= 0.02f) return 0.0f;
            return Math.Clamp(rawAggroMult, 0.0f, 3.0f);
        }
    }
}
