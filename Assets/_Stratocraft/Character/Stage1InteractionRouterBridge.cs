#nullable enable
using System;
using System.Runtime.CompilerServices;
using Stratocraft.Contracts.Interaction;
using Stratocraft.Contracts.Items;
using Stratocraft.Interaction;
using SysVec3 = System.Numerics.Vector3;
#if UNITY_5_3_OR_NEWER
using UnityEngine;
#endif

namespace Stratocraft.Character
{
    /// <summary>
    /// Stratocraft.Character ile Stratocraft.Interaction arasinda 0-GC modal kilidi adaptoru.
    /// </summary>
    public sealed class Stage1ModalInputGate : IModalInputGate
    {
        private ActiveModalFlags _flags;
        private bool _isTypingInSearch;

        public ActiveModalFlags CurrentFlags => _flags;
        public bool IsWorldInputBlocked => Stage1ModalInputPolicy.BlocksConsumablesAndHotkeys(_flags) || _isTypingInSearch;
        public bool IsTypingInSearchField => _isTypingInSearch;

        public string ActiveModalName
        {
            get
            {
                if (_isTypingInSearch) return "SearchField";
                if (_flags == ActiveModalFlags.None) return string.Empty;
                if ((_flags & ActiveModalFlags.EscapeMenu) != 0) return "EscapeMenu";
                if ((_flags & ActiveModalFlags.RecipeBook) != 0) return "RecipeBook";
                if ((_flags & ActiveModalFlags.BackpackOrCatalog) != 0) return "BackpackOrCatalog";
                if ((_flags & ActiveModalFlags.CreativeCatalog) != 0) return "CreativeCatalog";
                if ((_flags & ActiveModalFlags.GeneralTestMenu) != 0) return "GeneralTestMenu";
                if ((_flags & ActiveModalFlags.StoneKnapping) != 0) return "StoneKnapping";
                if ((_flags & ActiveModalFlags.RadialWheel) != 0) return "RadialWheel";
                if ((_flags & ActiveModalFlags.ChestWindow) != 0) return "ChestWindow";
                if ((_flags & ActiveModalFlags.MainMenuOrUiToolkit) != 0) return "MainMenu";
                return "Modal";
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Update(ActiveModalFlags flags, bool isTypingInSearch = false)
        {
            _flags = flags;
            _isTypingInSearch = isTypingInSearch;
        }
    }

#if UNITY_5_3_OR_NEWER
    /// <summary>
    /// StratocraftDualInput + QaInputVirtualizer uzerinden 0-GC IPlayerInputSource adaptoru.
    /// </summary>
    public sealed class DualPlayerInputSource : IPlayerInputSource
    {
        public static readonly DualPlayerInputSource Shared = new DualPlayerInputSource();

        public bool IsShiftHeld =>
            StratocraftDualInput.GetKey(KeyCode.LeftShift) ||
            StratocraftDualInput.GetKey(KeyCode.RightShift)
#if UNITY_EDITOR
            || QaInputVirtualizer.IsKeyHeld(KeyCode.LeftShift)
            || QaInputVirtualizer.IsKeyHeld(KeyCode.RightShift)
#endif
            ;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool GetKeyDown(int keyCode)
        {
            if (keyCode <= 0) return false;
            KeyCode kc = (KeyCode)keyCode;
#if UNITY_EDITOR
            return StratocraftDualInput.GetKeyDown(kc) || QaInputVirtualizer.IsKeyDown(kc);
#else
            return StratocraftDualInput.GetKeyDown(kc);
#endif
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool GetKey(int keyCode)
        {
            if (keyCode <= 0) return false;
            KeyCode kc = (KeyCode)keyCode;
#if UNITY_EDITOR
            return StratocraftDualInput.GetKey(kc) || QaInputVirtualizer.IsKeyHeld(kc);
#else
            return StratocraftDualInput.GetKey(kc);
#endif
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool GetKeyUp(int keyCode)
        {
            if (keyCode <= 0) return false;
            KeyCode kc = (KeyCode)keyCode;
            return StratocraftDualInput.GetKeyUp(kc);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool GetMouseButtonDown(int button)
        {
            return StratocraftDualInput.GetMouseButtonDown(button);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool GetMouseButton(int button)
        {
            return StratocraftDualInput.GetMouseButton(button);
        }
    }
#endif

    /// <summary>
    /// InteractionRouter -> WorldInteractionPromptBuilder (0-Tofu) ve merkezi StratocraftDualInput
    /// etkilesim yardimcilari (0 B/frame GC).
    /// </summary>
    public static class Stage1InteractionRouterBridge
    {
        /// <summary>
        /// InteractionRouter'in son Evaluate() ciktisini 0-Tofu WorldInteractionPromptBuilder'a aktarir (Prompt == Action).
        /// </summary>
        public static bool SubmitRouterBadgesToPromptBuilder(
            InteractionRouter? router,
            WorldInteractionPromptBuilder? builder)
        {
            if (router == null || builder == null)
            {
                return false;
            }

            ref readonly InteractionEvaluation eval = ref router.CurrentEvaluation;
            ReadOnlySpan<InteractionBadgeSpec> badges = router.ActiveBadges;
            bool hasHold = eval.ActiveHoldProgress01 > 0.01f;
            if (badges.Length == 0 && !hasHold)
            {
                return false;
            }

            if (!string.IsNullOrEmpty(eval.HeaderTitle))
            {
                builder.SetHeaderTitle(eval.HeaderTitle);
            }

            if (hasHold)
            {
                builder.SetActiveHold(
                    eval.ActiveHoldProgress01,
                    eval.ActiveHoldLabel,
                    (InteractionActionGlyph)Math.Min((int)eval.ActiveHoldGlyphCode, (int)InteractionActionGlyph.KeyCap));
            }

            for (int i = 0; i < badges.Length; i++)
            {
                ref readonly InteractionBadgeSpec spec = ref badges[i];
                var cat = (InteractionPromptCategory)Math.Min((int)spec.PromptCategoryCode, (int)InteractionPromptCategory.BlockedReason);
                var glyph = (InteractionActionGlyph)Math.Min((int)spec.ActionGlyphCode, (int)InteractionActionGlyph.KeyCap);
                builder.SubmitSimple(
                    category: cat,
                    glyph: glyph,
                    keyBadge: spec.KeyBadge,
                    shortLabel: spec.ShortLabel,
                    priorityRank: spec.PriorityRank,
                    isBlocked: spec.IsBlocked,
                    isHoldAction: spec.RequiresHold);
            }

            return true;
        }

        /// <summary>
        /// Gecis donemindeki duz metin prompt'larini 0-Tofu rozet sistemine cevirir (color emoji temizlenir).
        /// </summary>
        public static void SubmitFallbackTextToPromptBuilder(string rawText, WorldInteractionPromptBuilder builder)
        {
            if (string.IsNullOrEmpty(rawText) || builder == null) return;
            string clean = WorldInteractionPromptBuilder.StripEmojiAndTrim(rawText, 72);
            InteractionPromptCategory cat = WorldInteractionPromptBuilder.GuessCategoryFromText(clean);
            bool isBlocked = rawText.IndexOf("DOLU", StringComparison.OrdinalIgnoreCase) >= 0 ||
                             rawText.IndexOf("Eksik", StringComparison.OrdinalIgnoreCase) >= 0 ||
                             rawText.IndexOf("Kilit", StringComparison.OrdinalIgnoreCase) >= 0 ||
                             rawText.IndexOf("⛔", StringComparison.Ordinal) >= 0 ||
                             rawText.IndexOf("🔒", StringComparison.Ordinal) >= 0;
            InteractionActionGlyph glyph = isBlocked
                ? InteractionActionGlyph.BlockedStop
                : (cat == InteractionPromptCategory.GroundItem
                    ? InteractionActionGlyph.PickupHand
                    : (cat == InteractionPromptCategory.VehicleMachine
                        ? InteractionActionGlyph.DriveWheel
                        : (clean.IndexOf("Kapı", StringComparison.OrdinalIgnoreCase) >= 0 || clean.IndexOf("Kapi", StringComparison.OrdinalIgnoreCase) >= 0
                            ? InteractionActionGlyph.DoorOpen
                            : (clean.IndexOf("Yak", StringComparison.OrdinalIgnoreCase) >= 0 || clean.IndexOf("Ateş", StringComparison.OrdinalIgnoreCase) >= 0
                                ? InteractionActionGlyph.IgniteFire
                                : (clean.IndexOf("Kır", StringComparison.OrdinalIgnoreCase) >= 0 || clean.IndexOf("Yık", StringComparison.OrdinalIgnoreCase) >= 0
                                    ? InteractionActionGlyph.BreakHammer
                                    : InteractionActionGlyph.KeyCap)))));
            string shortLbl = WorldInteractionPromptBuilder.StripEmojiAndTrim(clean, 22);
            if (clean.Length > 24) builder.SetHeaderTitle(clean);
            builder.SubmitSimple(
                cat,
                glyph,
                clean.IndexOf("[Shift+E]", StringComparison.OrdinalIgnoreCase) >= 0 ? "[Shift+E]" :
                (clean.IndexOf("[RMB]", StringComparison.OrdinalIgnoreCase) >= 0 ? "[RMB]" :
                (clean.IndexOf("[LMB]", StringComparison.OrdinalIgnoreCase) >= 0 ? "[LMB]" :
                (clean.IndexOf("[K]", StringComparison.OrdinalIgnoreCase) >= 0 ? "[K]" : "[E]"))),
                shortLbl.Length > 18 ? shortLbl.Substring(0, 18) : shortLbl,
                isBlocked ? (byte)1 : (byte)2,
                isBlocked);
        }

#if UNITY_5_3_OR_NEWER
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool IsKeyDown(KeyCode key)
        {
#if UNITY_EDITOR
            return key != KeyCode.None && (StratocraftDualInput.GetKeyDown(key) || QaInputVirtualizer.IsKeyDown(key));
#else
            return key != KeyCode.None && StratocraftDualInput.GetKeyDown(key);
#endif
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool IsInteractKeyDown()
        {
            KeyCode bound = Stage1GameSettings.KeyInteract;
            if (bound != KeyCode.None && IsKeyDown(bound))
            {
                return true;
            }
            return bound != KeyCode.E && IsKeyDown(KeyCode.E);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool IsInteractKeyHeld()
        {
            KeyCode bound = Stage1GameSettings.KeyInteract;
            if (bound != KeyCode.None && DualPlayerInputSource.Shared.GetKey((int)bound))
            {
                return true;
            }
            return bound != KeyCode.E && DualPlayerInputSource.Shared.GetKey((int)KeyCode.E);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool IsInteractKeyUp()
        {
            KeyCode bound = Stage1GameSettings.KeyInteract;
            return bound != KeyCode.None && DualPlayerInputSource.Shared.GetKeyUp((int)bound);
        }

        public static InteractionInputKeyBindings CreateKeyBindingsFromSettings()
        {
            return new InteractionInputKeyBindings(
                interactKeyCode: (int)Stage1GameSettings.KeyInteract,
                dismantleKeyCode: (int)KeyCode.K,
                rotateKeyCode: (int)KeyCode.R,
                slowPlaceKeyCode: (int)Stage1GameSettings.KeyQuickDrop,
                dropKeyCode: (int)Stage1GameSettings.KeyFeintOrSheathe,
                emergencyDropKeyCode: (int)Stage1GameSettings.KeyMartialStance,
                secondaryMouseButton: 1);
        }

        public static InteractionContext CreateContext(
            UnityEngine.Camera? cam,
            Vector3 playerPos,
            Vector3 hitPoint,
            Vector3 hitNormal,
            float hitDistanceM,
            bool hasDirectCrosshairHit,
            Stage1HolsterAndBackpackController? holsterCtrl,
            float holdElapsedSec = 0f)
        {
            Ray ray = cam != null
                ? SingleCrosshairRaycaster.CreateCentralCrosshairRay(cam)
                : new Ray(playerPos + new Vector3(0f, 1.60f, 0f), Vector3.forward);

            InventoryItemKind hotbarKind = InventoryItemKind.Empty;
            ushort hotbarCount = 0;
            byte carryKindCode = 0;
            InventoryItemKind carriedItem = InventoryItemKind.Empty;
            ushort carriedTotal = 0;
            float carriedMoisture = 0f;
            bool handsOccupied = false;
            bool isCreative = false;

            if (holsterCtrl != null)
            {
                VisualInventorySlot slot = holsterCtrl.InventoryUi.GetActiveHotbarSlot();
                hotbarKind = slot.Kind;
                hotbarCount = (ushort)Mathf.Clamp(slot.Count, 0, ushort.MaxValue);
                isCreative = holsterCtrl.IsCreativeMode;
                var carry = holsterCtrl.CarryCore.PhysicalCarry;
                if (carry.IsCarrying)
                {
                    carryKindCode = (byte)carry.Kind;
                    carriedTotal = (ushort)Mathf.Clamp(carry.TotalUnitCount, 0, ushort.MaxValue);
                    handsOccupied = true;
                    if (carry.TryGetSubEntry(0, out Stratocraft.Inventory.Systems.PhysicalCarrySubEntry se))
                    {
                        if (se.ItemKindId <= byte.MaxValue)
                        {
                            carriedItem = (InventoryItemKind)se.ItemKindId;
                        }
                        carriedMoisture = se.Moisture01;
                    }
                }
                else if (holsterCtrl.IsCarryingShoulderLog)
                {
                    handsOccupied = true;
                }
            }

            return new InteractionContext(
                cameraOrigin: new SysVec3(ray.origin.x, ray.origin.y, ray.origin.z),
                cameraForward: new SysVec3(ray.direction.x, ray.direction.y, ray.direction.z),
                hitPoint: new SysVec3(hitPoint.x, hitPoint.y, hitPoint.z),
                hitNormal: new SysVec3(hitNormal.x, hitNormal.y, hitNormal.z),
                hitDistanceM: hitDistanceM,
                hasDirectCrosshairHit: hasDirectCrosshairHit,
                activeHotbarItem: hotbarKind,
                activeHotbarCount: hotbarCount,
                activeCarryKindCode: carryKindCode,
                carriedPrimaryItem: carriedItem,
                carriedTotalCount: carriedTotal,
                carriedMoisture01: carriedMoisture,
                hasHandsOccupied: handsOccupied,
                isCreativeMode: isCreative,
                isShiftHeld: DualPlayerInputSource.Shared.IsShiftHeld,
                holdElapsedSec: holdElapsedSec,
                frameIndex: Time.frameCount);
        }
#endif
    }
}
