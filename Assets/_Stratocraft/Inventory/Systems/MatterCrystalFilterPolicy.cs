#nullable enable
using System;
using Stratocraft.Core.Logging;

namespace Stratocraft.Inventory.Systems
{
    /// <summary>
    /// DOK1 §2.3 & AK-09: [C] Madde Kristali kesin sinir anayasasi.
    /// Yalnizca 7 ham arazi/maden maddesini (7=OreChunk, 9=RoughStoneChunk, 10=LooseDirtClod,
    /// 33=ClayLump, 34=SandPile, 69=LimestoneChunk, 125=CrushedGravelAggregate) kabul eder;
    /// pismis tugla, kesme tas, cimento, yas beton, kalas, celik H-kolon vb. tum islenmis urunleri reddeder.
    /// </summary>
    public static class MatterCrystalFilterPolicy
    {
        public const string LogTagCrystal = "[R1-CRYSTAL]";

        private static readonly int[] s_AllowedRawItemKindIds =
        {
            CanonicalInventoryItemIds.OreChunk,               // 7
            CanonicalInventoryItemIds.RoughStoneChunk,        // 9
            CanonicalInventoryItemIds.LooseDirtClod,          // 10
            CanonicalInventoryItemIds.ClayLump,               // 33
            CanonicalInventoryItemIds.SandPile,               // 34
            CanonicalInventoryItemIds.LimestoneChunk,         // 69
            CanonicalInventoryItemIds.CrushedGravelAggregate  // 125
        };

        public static ReadOnlySpan<int> AllowedRawItemKindIds => s_AllowedRawItemKindIds;

        /// <summary>
        /// Sessiz O(1) ham arazi maddesi kontrolu (UI ikon boyama veya sik sorgular icin log uretmez).
        /// </summary>
        public static bool IsRawTerrainMatterOnlySilent(int itemKindId)
        {
            return itemKindId switch
            {
                CanonicalInventoryItemIds.OreChunk => true,
                CanonicalInventoryItemIds.RoughStoneChunk => true,
                CanonicalInventoryItemIds.LooseDirtClod => true,
                CanonicalInventoryItemIds.ClayLump => true,
                CanonicalInventoryItemIds.SandPile => true,
                CanonicalInventoryItemIds.LimestoneChunk => true,
                CanonicalInventoryItemIds.CrushedGravelAggregate => true,
                _ => false
            };
        }

        /// <summary>
        /// Ayrik [C] Madde Kristali emme/depolama kontrolu. Kabul ve red kararlarini [R1-CRYSTAL] etiketiyle kaydeder.
        /// </summary>
        public static bool IsRawTerrainMatterOnly(int itemKindId, out string rejectReason)
        {
            bool hasSpec = InventoryWeightAndEncumbranceSystem.TryGetCarrySpec(itemKindId, out ItemCarrySpec spec);
            string itemName = hasSpec ? spec.CanonicalName : "UnknownOrEmptyItem";

            if (IsRawTerrainMatterOnlySilent(itemKindId))
            {
                rejectReason = string.Empty;
                RevisionDiagnosticLogger.LogEvent(
                    LogTagCrystal,
                    nameof(IsRawTerrainMatterOnly),
                    $"DECISION=ALLOW item={itemName}(#{itemKindId}) category=RawTerrainOrOreMatter");
                return true;
            }

            rejectReason = $"[C] Madde Kristali yalnizca ham arazi/maden maddelerini kabul eder; islenmis veya yapisal esya reddedildi: {itemName} (#{itemKindId}).";
            RevisionDiagnosticLogger.LogEvent(
                LogTagCrystal,
                nameof(IsRawTerrainMatterOnly),
                $"DECISION=REJECT item={itemName}(#{itemKindId}) reason=ProcessedOrStructuralItemForbidden");
            return false;
        }
    }
}
