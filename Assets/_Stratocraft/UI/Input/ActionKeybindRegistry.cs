#nullable enable
using System;
using System.Collections.Generic;
using Stratocraft.UI.Config;

namespace Stratocraft.UI.Input
{
    public enum GameActionId : ushort
    {
        MoveForward = 0,
        MoveBackward = 1,
        MoveLeft = 2,
        MoveRight = 3,
        Jump = 4,
        Sprint = 5,
        Crouch = 6,
        Prone = 7,
        Dodge = 8,
        Interact = 9,
        QuickDrop = 10,
        Backpack = 11,
        RecipeBook = 12,
        MatterCrystal = 13,
        MartialStance = 14,
        KickOrBash = 15,
        FeintOrSheathe = 16,
        BlueprintPlanner = 17,
        StagingKitMenu = 18,
        DismantleMode = 19,
        CameraToggle = 20,
        PushToTalk = 21,

        DevDebugWorldRegen = 100,
        DevDebugLimbTest = 101,
        DevDebugSpawnDuelist = 102,
        DevDebugForceWeather = 103,
        DevDebugContinentTeleport = 104
    }

    public readonly struct KeyBindingConflict
    {
        public readonly GameActionId ExistingAction;
        public readonly int RequestedKeyCode;
        public readonly bool IsSecondarySlot;

        public KeyBindingConflict(GameActionId existingAction, int requestedKeyCode, bool isSecondarySlot)
        {
            ExistingAction = existingAction;
            RequestedKeyCode = requestedKeyCode;
            IsSecondarySlot = isSecondarySlot;
        }

        public bool HasConflict => RequestedKeyCode != 0;
    }

    /// <summary>
    /// Hardcoded '|| Input.GetKeyDown' yedeklerini tamamen kaldiran, sifir-GC tus atama kayit defteri.
    /// Unity KeyCode tam sayi degerleriyle birebir uyumludur; Enum.GetValues tahsisi yapmaz.
    /// </summary>
    public sealed class ActionKeybindRegistry
    {
        // UnityEngine.KeyCode ile birebir eslesen sabit tamsayi degerleri
        public const int KeyNone = 0;
        public const int KeyTab = 9;
        public const int KeySpace = 32;
        public const int KeyA = 97;
        public const int KeyB = 98;
        public const int KeyC = 99;
        public const int KeyD = 100;
        public const int KeyE = 101;
        public const int KeyF = 102;
        public const int KeyG = 103;
        public const int KeyI = 105;
        public const int KeyK = 107;
        public const int KeyN = 110;
        public const int KeyQ = 113;
        public const int KeyS = 115;
        public const int KeyV = 118;
        public const int KeyW = 119;
        public const int KeyX = 120;
        public const int KeyZ = 122;
        public const int KeyF2 = 283;
        public const int KeyF5 = 286;
        public const int KeyF7 = 288;
        public const int KeyF9 = 290;
        public const int KeyF10 = 291;
        public const int KeyF11 = 292;
        public const int KeyF12 = 293;
        public const int KeyLeftShift = 304;
        public const int KeyLeftControl = 306;
        public const int KeyLeftAlt = 308;

        private static readonly GameActionId[] AllActions =
        {
            GameActionId.MoveForward,
            GameActionId.MoveBackward,
            GameActionId.MoveLeft,
            GameActionId.MoveRight,
            GameActionId.Jump,
            GameActionId.Sprint,
            GameActionId.Crouch,
            GameActionId.Prone,
            GameActionId.Dodge,
            GameActionId.Interact,
            GameActionId.QuickDrop,
            GameActionId.Backpack,
            GameActionId.RecipeBook,
            GameActionId.MatterCrystal,
            GameActionId.MartialStance,
            GameActionId.KickOrBash,
            GameActionId.FeintOrSheathe,
            GameActionId.BlueprintPlanner,
            GameActionId.StagingKitMenu,
            GameActionId.DismantleMode,
            GameActionId.CameraToggle,
            GameActionId.PushToTalk,
            GameActionId.DevDebugWorldRegen,
            GameActionId.DevDebugLimbTest,
            GameActionId.DevDebugSpawnDuelist,
            GameActionId.DevDebugForceWeather,
            GameActionId.DevDebugContinentTeleport
        };

        /// <summary>
        /// Rebind bekleme dongusunde Enum.GetValues() yerine sifir-GC ile taranacak sabit tus tablosu.
        /// </summary>
        public static readonly int[] CapturableKeyCodes = BuildCapturableKeyCodes();

        private readonly int[] _primaryKeys;
        private readonly int[] _secondaryKeys;

        public ActionKeybindRegistry()
        {
            _primaryKeys = new int[AllActions.Length];
            _secondaryKeys = new int[AllActions.Length];
            ResetAllToDefaults();
        }

        public bool AllowDeveloperDebugHotkeys { get; set; }

        public ReadOnlySpan<GameActionId> Actions => AllActions;

        public static bool IsDeveloperDebugAction(GameActionId action)
        {
            return (ushort)action >= 100;
        }

        public bool IsActionAllowedInCurrentMode(GameActionId action, bool isCreativeMode)
        {
            if (IsDeveloperDebugAction(action))
            {
                return isCreativeMode || AllowDeveloperDebugHotkeys;
            }

            return true;
        }

        public int GetBoundKey(GameActionId action, bool secondarySlot = false)
        {
            int idx = IndexOfAction(action);
            if (idx < 0)
            {
                return KeyNone;
            }

            return secondarySlot ? _secondaryKeys[idx] : _primaryKeys[idx];
        }

        /// <summary>
        /// UI-NET-AK-17: Sadece guncel atanmis birincil/ikincil tusu kabul eder; eski varsayilan tus ASLA tetiklenmez.
        /// </summary>
        public bool MatchesKey(GameActionId action, int keyCode, bool isCreativeMode = false)
        {
            if (keyCode == KeyNone || !IsActionAllowedInCurrentMode(action, isCreativeMode))
            {
                return false;
            }

            int idx = IndexOfAction(action);
            if (idx < 0)
            {
                return false;
            }

            return _primaryKeys[idx] == keyCode || _secondaryKeys[idx] == keyCode;
        }

        public bool TrySetBinding(
            GameActionId action,
            int keyCode,
            bool secondarySlot,
            bool forceSwapOnConflict,
            out KeyBindingConflict conflict)
        {
            conflict = default;
            int targetIdx = IndexOfAction(action);
            if (targetIdx < 0)
            {
                return false;
            }

            if (keyCode == KeyNone)
            {
                if (secondarySlot) _secondaryKeys[targetIdx] = KeyNone;
                else _primaryKeys[targetIdx] = KeyNone;
                return true;
            }

            // Check conflict across all OTHER actions (and the other slot of the same action)
            int conflictIdx = -1;
            bool conflictWasSecondary = false;
            for (int i = 0; i < AllActions.Length; i++)
            {
                if (_primaryKeys[i] == keyCode && !(i == targetIdx && !secondarySlot))
                {
                    conflictIdx = i;
                    conflictWasSecondary = false;
                    break;
                }

                if (_secondaryKeys[i] == keyCode && !(i == targetIdx && secondarySlot))
                {
                    conflictIdx = i;
                    conflictWasSecondary = true;
                    break;
                }
            }

            if (conflictIdx >= 0)
            {
                conflict = new KeyBindingConflict(AllActions[conflictIdx], keyCode, conflictWasSecondary);
                if (!forceSwapOnConflict)
                {
                    return false;
                }

                int previousTargetKey = secondarySlot ? _secondaryKeys[targetIdx] : _primaryKeys[targetIdx];
                if (conflictWasSecondary)
                {
                    _secondaryKeys[conflictIdx] = previousTargetKey;
                }
                else
                {
                    _primaryKeys[conflictIdx] = previousTargetKey;
                }
            }

            if (secondarySlot)
            {
                _secondaryKeys[targetIdx] = keyCode;
            }
            else
            {
                _primaryKeys[targetIdx] = keyCode;
            }

            return true;
        }

        public bool HasAnyConflict(out KeyBindingConflict conflict)
        {
            conflict = default;
            for (int i = 0; i < AllActions.Length; i++)
            {
                int p = _primaryKeys[i];
                int s = _secondaryKeys[i];
                if (p != KeyNone && p == s)
                {
                    conflict = new KeyBindingConflict(AllActions[i], p, true);
                    return true;
                }

                for (int j = i + 1; j < AllActions.Length; j++)
                {
                    if (p != KeyNone && (_primaryKeys[j] == p || _secondaryKeys[j] == p))
                    {
                        conflict = new KeyBindingConflict(AllActions[j], p, _secondaryKeys[j] == p);
                        return true;
                    }

                    if (s != KeyNone && (_primaryKeys[j] == s || _secondaryKeys[j] == s))
                    {
                        conflict = new KeyBindingConflict(AllActions[j], s, _secondaryKeys[j] == s);
                        return true;
                    }
                }
            }

            return false;
        }

        public void ResetAllToDefaults()
        {
            for (int i = 0; i < AllActions.Length; i++)
            {
                _primaryKeys[i] = KeyNone;
                _secondaryKeys[i] = KeyNone;
            }

            SetRaw(GameActionId.MoveForward, KeyW);
            SetRaw(GameActionId.MoveBackward, KeyS);
            SetRaw(GameActionId.MoveLeft, KeyA);
            SetRaw(GameActionId.MoveRight, KeyD);
            SetRaw(GameActionId.Jump, KeySpace);
            SetRaw(GameActionId.Sprint, KeyLeftShift);
            SetRaw(GameActionId.Crouch, KeyLeftControl);
            SetRaw(GameActionId.Prone, KeyZ);
            SetRaw(GameActionId.Dodge, KeyLeftAlt);

            SetRaw(GameActionId.Interact, KeyE);
            SetRaw(GameActionId.QuickDrop, KeyX);
            SetRaw(GameActionId.Backpack, KeyI, KeyTab);
            SetRaw(GameActionId.RecipeBook, KeyB);
            SetRaw(GameActionId.MatterCrystal, KeyC);
            SetRaw(GameActionId.MartialStance, KeyG);
            SetRaw(GameActionId.KickOrBash, KeyF);
            SetRaw(GameActionId.FeintOrSheathe, KeyQ);

            SetRaw(GameActionId.BlueprintPlanner, KeyN);
            SetRaw(GameActionId.StagingKitMenu, KeyF2);
            SetRaw(GameActionId.DismantleMode, KeyK);

            // [F5] yalnizca CameraToggle'a baglidir (DBG-CFG-01 cakismasi giderildi)
            SetRaw(GameActionId.CameraToggle, KeyF5);
            SetRaw(GameActionId.PushToTalk, KeyV);

            // Survival'da varsayilan olarak kilitli gelistirici tuslari
            SetRaw(GameActionId.DevDebugWorldRegen, KeyF7);
            SetRaw(GameActionId.DevDebugLimbTest, KeyF9);
            SetRaw(GameActionId.DevDebugSpawnDuelist, KeyF10);
            SetRaw(GameActionId.DevDebugForceWeather, KeyF11);
            SetRaw(GameActionId.DevDebugContinentTeleport, KeyF12);
        }

        public void LoadFromControlsSettings(ControlsUserSettings controls)
        {
            ResetAllToDefaults();
            if (controls == null)
            {
                return;
            }

            AllowDeveloperDebugHotkeys = controls.AllowDeveloperDebugHotkeys;
            if (controls.Bindings == null)
            {
                return;
            }

            for (int i = 0; i < AllActions.Length; i++)
            {
                GameActionId action = AllActions[i];
                if (controls.Bindings.TryGetValue(action.ToString(), out KeyBindingPair pair))
                {
                    _primaryKeys[i] = pair.Primary;
                    _secondaryKeys[i] = pair.Secondary;
                }
            }
        }

        public void WriteToControlsSettings(ControlsUserSettings controls)
        {
            if (controls == null)
            {
                return;
            }

            controls.AllowDeveloperDebugHotkeys = AllowDeveloperDebugHotkeys;
            controls.Bindings ??= new Dictionary<string, KeyBindingPair>(StringComparer.OrdinalIgnoreCase);
            controls.Bindings.Clear();
            for (int i = 0; i < AllActions.Length; i++)
            {
                controls.Bindings[AllActions[i].ToString()] = new KeyBindingPair(_primaryKeys[i], _secondaryKeys[i]);
            }
        }

        public static string FormatKeyCodeLabel(int keyCode)
        {
            if (keyCode == KeyNone) return "Atanmamış";
            if (keyCode >= 97 && keyCode <= 122) return ((char)(keyCode - 32)).ToString();
            if (keyCode >= 48 && keyCode <= 57) return ((char)keyCode).ToString();
            if (keyCode >= 282 && keyCode <= 293) return "F" + (keyCode - 281);

            return keyCode switch
            {
                KeyTab => "Tab",
                KeySpace => "Space",
                KeyLeftShift => "L-Shift",
                303 => "R-Shift",
                KeyLeftControl => "L-Ctrl",
                305 => "R-Ctrl",
                KeyLeftAlt => "L-Alt",
                307 => "R-Alt",
                _ => "Key#" + keyCode
            };
        }

        private void SetRaw(GameActionId action, int primary, int secondary = KeyNone)
        {
            int idx = IndexOfAction(action);
            if (idx >= 0)
            {
                _primaryKeys[idx] = primary;
                _secondaryKeys[idx] = secondary;
            }
        }

        private static int IndexOfAction(GameActionId action)
        {
            for (int i = 0; i < AllActions.Length; i++)
            {
                if (AllActions[i] == action)
                {
                    return i;
                }
            }

            return -1;
        }

        private static int[] BuildCapturableKeyCodes()
        {
            var list = new List<int>(64);
            for (int k = 97; k <= 122; k++) list.Add(k); // A..Z
            for (int k = 48; k <= 57; k++) list.Add(k);  // 0..9
            for (int k = 282; k <= 293; k++) list.Add(k); // F1..F12
            list.Add(KeyTab);
            list.Add(KeySpace);
            list.Add(KeyLeftShift);
            list.Add(303); // RightShift
            list.Add(KeyLeftControl);
            list.Add(305); // RightControl
            list.Add(KeyLeftAlt);
            list.Add(307); // RightAlt
            return list.ToArray();
        }
    }
}
