#nullable enable
using System;
using Stratocraft.Core.Logging;
using Stratocraft.Items;

namespace Stratocraft.Inventory.Systems
{
    /// <summary>
    /// DOK1 §2.3 &amp; AK-09: [C] Madde Kristali kesin sinir anayasasi.
    /// Faz 1: Yalnizca <see cref="MasterItemDefinition.IsRawTerrainCrystalMatter"/> bayrakli 7 ham arazi/maden
    /// maddesini (OreChunk, RoughStoneChunk, LooseDirtClod, ClayLump, SandPile, LimestoneChunk, CrushedGravelAggregate)
    /// tek kaynak <see cref="MasterItemRegistry"/> uzerinden kabul eder.
    /// </summary>
    public static class MatterCrystalFilterPolicy
    {
        public const string LogTagCrystal = "[R1-CRYSTAL]";

        public static ReadOnlySpan<int> AllowedRawItemKindIds => MasterItemRegistry.RawTerrainCrystalItemIds;

        public static bool IsRawTerrainMatterOnlySilent(int itemKindId) =>
            itemKindId >= MasterItemRegistry.MinItemKindId &&
            itemKindId <= MasterItemRegistry.MaxItemKindId &&
            MasterItemRegistry.GetByRawId((ushort)itemKindId).IsRawTerrainCrystalMatter;

        public static bool IsRawTerrainMatterOnly(int itemKindId, out string rejectReason)
        {
            bool hasDef = MasterItemRegistry.TryGet(itemKindId, out MasterItemDefinition def);
            string itemName = hasDef ? def.CanonicalKey : "UnknownOrEmptyItem";

            if (hasDef && def.IsRawTerrainCrystalMatter)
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
