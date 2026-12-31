#nullable enable
using System;
using Stratocraft.Contracts.Interaction;
using Stratocraft.Contracts.Items;
using Stratocraft.Contracts.Stations;
using Stratocraft.Items;

namespace Stratocraft.Stations
{
    /// <summary>
    /// StationBlueprintService icin Prompt == Action 0-Tofu rozet degerlendiricisi (0-GC).
    /// </summary>
    public static class StationBlueprintInteractionEvaluator
    {
        public static void Evaluate(
            in StationBlueprintSnapshot snap,
            in InteractionContext ctx,
            ref InteractionEvaluation eval,
            int preferredSlotIndex = -1)
        {
            if (snap.SiteId == 0u || snap.Stage == StationBlueprintStage.Empty || snap.Stage == StationBlueprintStage.Cancelled)
            {
                eval.Clear();
                return;
            }

            string title = StationBlueprintCatalog.GetDisplayNameTr(snap.Kind);
            eval.Clear(title, snap.SiteId, StationBlueprintService.TargetKindStationBlueprint, (byte)snap.Stage);

            if (snap.Stage == StationBlueprintStage.Assembling)
            {
                eval.SetActiveHold(Math.Clamp(snap.AssemblyProgress01, 0f, 1f), "Montaj Tamamlaniyor", 11);
                return;
            }

            if (snap.Stage == StationBlueprintStage.ReadyToAssemble)
            {
                eval.TryAddBadge(new InteractionBadgeSpec(
                    InteractionCommandKind.PrimaryUseE,
                    (byte)StationBlueprintCommandCode.BeginAssembly,
                    promptCategoryCode: 1,
                    actionGlyphCode: 11,
                    keyBadge: "[E]",
                    shortLabel: "Montaji Tamamla",
                    priorityRank: 2));
                eval.TryAddBadge(new InteractionBadgeSpec(
                    InteractionCommandKind.DismantleK,
                    (byte)StationBlueprintCommandCode.DismantleSite,
                    promptCategoryCode: 1,
                    actionGlyphCode: 9,
                    keyBadge: "[K]",
                    shortLabel: "Plani Kaldir",
                    priorityRank: 4));
                return;
            }

            InventoryItemKind offered = ctx.CarriedTotalCount > 0 ? ctx.CarriedPrimaryItem : ctx.ActiveHotbarItem;
            ReadOnlySpan<StationBlueprintSlotSpec> specs = StationBlueprintCatalog.GetSlotSpecsSpan(snap.Kind);
            bool acceptsOffered = offered != InventoryItemKind.Empty &&
                                  HasMatchingUnfilledSlot(in snap, specs, offered, preferredSlotIndex);

            if (acceptsOffered)
            {
                eval.TryAddBadge(new InteractionBadgeSpec(
                    InteractionCommandKind.PrimaryUseE,
                    (byte)StationBlueprintCommandCode.DeliverHeldComponent,
                    promptCategoryCode: 1,
                    actionGlyphCode: 1,
                    keyBadge: "[E]/[RMB]",
                    shortLabel: "Parca Yerlestir",
                    priorityRank: 2));
            }
            else if (offered != InventoryItemKind.Empty)
            {
                string reqName = ResolveRequiredShortItemLabel(in snap, specs);
                eval.TryAddBadge(new InteractionBadgeSpec(
                    InteractionCommandKind.PrimaryUseE,
                    (byte)StationBlueprintCommandCode.BlockedWrongMaterial,
                    promptCategoryCode: 5,
                    actionGlyphCode: 12,
                    keyBadge: "[E]",
                    shortLabel: reqName,
                    priorityRank: 1,
                    isBlocked: true,
                    reasonCode: StationBlueprintReasonCodes.WrongMaterial));
            }
            else
            {
                string reqName = ResolveRequiredShortItemLabel(in snap, specs);
                eval.TryAddBadge(new InteractionBadgeSpec(
                    InteractionCommandKind.PrimaryUseE,
                    (byte)StationBlueprintCommandCode.BlockedEmptyHand,
                    promptCategoryCode: 5,
                    actionGlyphCode: 12,
                    keyBadge: "[E]",
                    shortLabel: reqName,
                    priorityRank: 1,
                    isBlocked: true,
                    reasonCode: StationBlueprintReasonCodes.ZeroQuantity));
            }

            eval.TryAddBadge(new InteractionBadgeSpec(
                InteractionCommandKind.DismantleK,
                (byte)StationBlueprintCommandCode.DismantleSite,
                promptCategoryCode: 1,
                actionGlyphCode: 9,
                keyBadge: "[K]",
                shortLabel: "Plani Kaldir",
                priorityRank: 4));
        }

        private static bool HasMatchingUnfilledSlot(
            in StationBlueprintSnapshot snap,
            ReadOnlySpan<StationBlueprintSlotSpec> specs,
            InventoryItemKind offered,
            int preferredSlotIndex)
        {
            if (preferredSlotIndex >= 0 && preferredSlotIndex < specs.Length &&
                !snap.IsSlotFilled(preferredSlotIndex) &&
                specs[preferredSlotIndex].AcceptsItem(offered))
            {
                return true;
            }

            for (int s = 0; s < specs.Length; s++)
            {
                if (!snap.IsSlotFilled(s) && specs[s].AcceptsItem(offered))
                {
                    return true;
                }
            }
            return false;
        }

        private static string ResolveRequiredShortItemLabel(
            in StationBlueprintSnapshot snap,
            ReadOnlySpan<StationBlueprintSlotSpec> specs)
        {
            for (int s = 0; s < specs.Length; s++)
            {
                if (snap.IsSlotFilled(s)) continue;
                ref readonly MasterItemDefinition def = ref MasterItemRegistry.Get(specs[s].PrimaryItem);
                return def.IsValid && !string.IsNullOrEmpty(def.ShortBadgeLabel)
                    ? def.ShortBadgeLabel
                    : specs[s].LabelTr;
            }
            return "Parca Gerek";
        }
    }
}
