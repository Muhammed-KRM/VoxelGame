#nullable enable
using System;
using System.Numerics;
using Stratocraft.Contracts.Items;
using Stratocraft.Contracts.Stations;
using Stratocraft.Core.Constants;

namespace Stratocraft.Stations
{
    /// <summary>
    /// [B] tum mimari istasyonlar icin kanonik hayalet parca yuvasi, gorunen ad ve taban olcusu katalogu (0-GC).
    /// </summary>
    public static class StationBlueprintCatalog
    {
        private static readonly StationBlueprintSlotSpec[] MasonryKilnSlots =
        {
            new(0, "Sol Temel Tasi", InventoryItemKind.RoughStoneChunk, InventoryItemKind.AshlarBlock, InventoryItemKind.LimestoneChunk, 1, new Vector3(-0.52f, 0.24f, 0.00f), new Vector3(0.22f, 0.24f, 0.56f), MaterialIdCatalog.StoneBrick),
            new(1, "Sag Temel Tasi", InventoryItemKind.RoughStoneChunk, InventoryItemKind.AshlarBlock, InventoryItemKind.LimestoneChunk, 1, new Vector3(0.52f, 0.24f, 0.00f), new Vector3(0.22f, 0.24f, 0.56f), MaterialIdCatalog.StoneBrick),
            new(2, "Arka Ocak Tasi", InventoryItemKind.RoughStoneChunk, InventoryItemKind.AshlarBlock, InventoryItemKind.LimestoneChunk, 1, new Vector3(0.00f, 0.24f, -0.52f), new Vector3(0.46f, 0.24f, 0.22f), MaterialIdCatalog.StoneBrick),
            new(3, "On Kemer Tuglasi/Tasi", InventoryItemKind.FiredBrick, InventoryItemKind.RoughStoneChunk, InventoryItemKind.AdobeBrick, 1, new Vector3(0.00f, 0.72f, 0.22f), new Vector3(0.42f, 0.22f, 0.28f), MaterialIdCatalog.FiredClayBrick),
            new(4, "Harc & Kil Sivasi", InventoryItemKind.ClayLump, InventoryItemKind.MortarBucket, InventoryItemKind.AdobeBrick, 1, new Vector3(0.00f, 1.12f, 0.00f), new Vector3(0.36f, 0.18f, 0.36f), MaterialIdCatalog.Clay)
        };

        private static readonly StationBlueprintSlotSpec[] GlassPotFurnaceSlots =
        {
            new(0, "Sol Ates Tuglasi", InventoryItemKind.FiredBrick, InventoryItemKind.RoughStoneChunk, InventoryItemKind.AdobeBrick, 1, new Vector3(-0.48f, 0.28f, 0.00f), new Vector3(0.20f, 0.28f, 0.52f), MaterialIdCatalog.FiredClayBrick),
            new(1, "Sag Ates Tuglasi", InventoryItemKind.FiredBrick, InventoryItemKind.RoughStoneChunk, InventoryItemKind.AdobeBrick, 1, new Vector3(0.48f, 0.28f, 0.00f), new Vector3(0.20f, 0.28f, 0.52f), MaterialIdCatalog.FiredClayBrick),
            new(2, "Arka Ocak Tuglasi", InventoryItemKind.FiredBrick, InventoryItemKind.RoughStoneChunk, InventoryItemKind.AdobeBrick, 1, new Vector3(0.00f, 0.28f, -0.48f), new Vector3(0.44f, 0.28f, 0.20f), MaterialIdCatalog.FiredClayBrick),
            new(3, "Kubbe Ates Tuglasi", InventoryItemKind.FiredBrick, InventoryItemKind.RoughStoneChunk, InventoryItemKind.AdobeBrick, 1, new Vector3(0.00f, 0.88f, 0.00f), new Vector3(0.36f, 0.24f, 0.36f), MaterialIdCatalog.FiredClayBrick),
            new(4, "Pota Kili / Harc", InventoryItemKind.ClayLump, InventoryItemKind.ClayCruciblePot, InventoryItemKind.MortarBucket, 1, new Vector3(0.00f, 0.30f, 0.14f), new Vector3(0.22f, 0.20f, 0.22f), MaterialIdCatalog.Clay)
        };

        private static readonly StationBlueprintSlotSpec[] MasonsChiselTableSlots =
        {
            new(0, "Sol Kaya Kaide", InventoryItemKind.RoughStoneChunk, InventoryItemKind.AshlarBlock, InventoryItemKind.LimestoneChunk, 1, new Vector3(-0.48f, 0.36f, 0.00f), new Vector3(0.22f, 0.36f, 0.36f), MaterialIdCatalog.CutAshlarStone),
            new(1, "Sag Kaya Kaide", InventoryItemKind.RoughStoneChunk, InventoryItemKind.AshlarBlock, InventoryItemKind.LimestoneChunk, 1, new Vector3(0.48f, 0.36f, 0.00f), new Vector3(0.22f, 0.36f, 0.36f), MaterialIdCatalog.CutAshlarStone),
            new(2, "Ust Yontma Tablasi", InventoryItemKind.LimestoneChunk, InventoryItemKind.AshlarBlock, InventoryItemKind.RoughStoneChunk, 1, new Vector3(0.00f, 0.84f, 0.00f), new Vector3(0.68f, 0.10f, 0.44f), MaterialIdCatalog.Limestone),
            new(3, "Ahsap Destek Kalasi", InventoryItemKind.TimberPlank, InventoryItemKind.TimberBeam, InventoryItemKind.SplitFirewood, 1, new Vector3(0.00f, 0.30f, 0.00f), new Vector3(0.46f, 0.08f, 0.12f), MaterialIdCatalog.OakWood)
        };

        private static readonly StationBlueprintSlotSpec[] SteelRebarBenchSlots =
        {
            new(0, "Sol Tezgah Kalasi", InventoryItemKind.TimberPlank, InventoryItemKind.TimberBeam, InventoryItemKind.LogDebarked, 1, new Vector3(-0.56f, 0.38f, 0.00f), new Vector3(0.22f, 0.38f, 0.36f), MaterialIdCatalog.OakWood),
            new(1, "Sag Tezgah Kalasi", InventoryItemKind.TimberPlank, InventoryItemKind.TimberBeam, InventoryItemKind.LogDebarked, 1, new Vector3(0.56f, 0.38f, 0.00f), new Vector3(0.22f, 0.38f, 0.36f), MaterialIdCatalog.OakWood),
            new(2, "Celik / Demir Kulce", InventoryItemKind.SteelIngot, InventoryItemKind.WroughtIronBar, InventoryItemKind.MetalIngot, 1, new Vector3(-0.20f, 0.86f, 0.00f), new Vector3(0.38f, 0.08f, 0.34f), MaterialIdCatalog.Steel),
            new(3, "Bukme Pimi / Donanim", InventoryItemKind.IronHardware, InventoryItemKind.WroughtIronBar, InventoryItemKind.SteelIngot, 1, new Vector3(0.32f, 0.88f, 0.00f), new Vector3(0.30f, 0.10f, 0.30f), MaterialIdCatalog.SteelRebarMesh)
        };

        private static readonly StationBlueprintSlotSpec[] ConcreteMixingTroughSlots =
        {
            new(0, "Taban Agir Kalasi", InventoryItemKind.TimberPlank, InventoryItemKind.TimberFormworkBoard, InventoryItemKind.TimberBeam, 1, new Vector3(0.00f, 0.14f, 0.00f), new Vector3(0.84f, 0.12f, 0.48f), MaterialIdCatalog.TreatedTimberBeam),
            new(1, "Sol Yan Kalas Duvari", InventoryItemKind.TimberPlank, InventoryItemKind.TimberFormworkBoard, InventoryItemKind.SplitFirewood, 1, new Vector3(-0.82f, 0.46f, 0.00f), new Vector3(0.09f, 0.24f, 0.50f), MaterialIdCatalog.FormworkTimberBoard),
            new(2, "Sag Yan Kalas Duvari", InventoryItemKind.TimberPlank, InventoryItemKind.TimberFormworkBoard, InventoryItemKind.SplitFirewood, 1, new Vector3(0.82f, 0.46f, 0.00f), new Vector3(0.09f, 0.24f, 0.50f), MaterialIdCatalog.FormworkTimberBoard),
            new(3, "Celik Cember / Demir", InventoryItemKind.IronHardware, InventoryItemKind.WroughtIronBar, InventoryItemKind.WroughtIronNail, 1, new Vector3(0.00f, 0.64f, 0.48f), new Vector3(0.86f, 0.06f, 0.08f), MaterialIdCatalog.Steel),
            new(4, "Taban Kil / Harc", InventoryItemKind.ClayLump, InventoryItemKind.MortarBucket, InventoryItemKind.PortlandCementBag, 1, new Vector3(0.00f, 0.36f, 0.00f), new Vector3(0.62f, 0.10f, 0.32f), MaterialIdCatalog.WetPortlandConcrete)
        };

        private static readonly StationBlueprintSlotSpec[] MortarSlakingTroughSlots =
        {
            new(0, "Sol Tekne Kalasi", InventoryItemKind.TimberPlank, InventoryItemKind.TimberFormworkBoard, InventoryItemKind.SplitFirewood, 1, new Vector3(-0.70f, 0.40f, 0.00f), new Vector3(0.09f, 0.22f, 0.42f), MaterialIdCatalog.WoodPlank),
            new(1, "Sag Tekne Kalasi", InventoryItemKind.TimberPlank, InventoryItemKind.TimberFormworkBoard, InventoryItemKind.SplitFirewood, 1, new Vector3(0.70f, 0.40f, 0.00f), new Vector3(0.09f, 0.22f, 0.42f), MaterialIdCatalog.WoodPlank),
            new(2, "Tas Taban Kaidesi", InventoryItemKind.RoughStoneChunk, InventoryItemKind.LimestoneChunk, InventoryItemKind.AshlarBlock, 1, new Vector3(0.00f, 0.12f, 0.00f), new Vector3(0.68f, 0.12f, 0.40f), MaterialIdCatalog.Stone),
            new(3, "Kil / Kirec Yalitimi", InventoryItemKind.ClayLump, InventoryItemKind.QuicklimePowder, InventoryItemKind.SlakedLimePaste, 1, new Vector3(0.00f, 0.34f, 0.00f), new Vector3(0.54f, 0.09f, 0.28f), MaterialIdCatalog.LimeWashPlaster)
        };

        private static readonly StationBlueprintSlotSpec[] HandQuernStoneSlots =
        {
            new(0, "Ahsap Sehpa Kaidesi", InventoryItemKind.TimberPlank, InventoryItemKind.SplitFirewood, InventoryItemKind.Stick, 1, new Vector3(0.00f, 0.26f, 0.00f), new Vector3(0.44f, 0.26f, 0.44f), MaterialIdCatalog.OakWood),
            new(1, "Alt Ogutme Tasi", InventoryItemKind.RoughStoneChunk, InventoryItemKind.AshlarBlock, InventoryItemKind.LimestoneChunk, 1, new Vector3(0.00f, 0.64f, 0.00f), new Vector3(0.38f, 0.11f, 0.38f), MaterialIdCatalog.CutAshlarStone),
            new(2, "Ust Ogutme Tasi", InventoryItemKind.LimestoneChunk, InventoryItemKind.RoughStoneChunk, InventoryItemKind.AshlarBlock, 1, new Vector3(0.00f, 0.86f, 0.00f), new Vector3(0.34f, 0.10f, 0.34f), MaterialIdCatalog.Limestone)
        };

        public static string GetDisplayNameTr(StationBlueprintKind kind) => kind switch
        {
            StationBlueprintKind.MasonryKiln => "Kirec, Tugla & Cimento Firini",
            StationBlueprintKind.MasonsChiselTable => "Tasci Yontma Tezgahi",
            StationBlueprintKind.GlassPotFurnace => "Cam Ergitme Ocagi",
            StationBlueprintKind.SteelRebarBench => "Celik Hadde & Donati Tezgahi",
            StationBlueprintKind.HandQuernStone => "El Degirmeni Tasi",
            StationBlueprintKind.ConcreteMixingTrough => "Beton Karma Teknesi",
            StationBlueprintKind.MortarSlakingTrough => "Kirec Sondurme Teknesi",
            _ => "Istasyon Plani"
        };

        public static Vector3 GetFootprintHalfExtents(StationBlueprintKind kind) => kind switch
        {
            StationBlueprintKind.MasonryKiln => new Vector3(0.78f, 0.78f, 0.78f),
            StationBlueprintKind.GlassPotFurnace => new Vector3(0.72f, 0.82f, 0.72f),
            StationBlueprintKind.MasonsChiselTable => new Vector3(0.78f, 0.50f, 0.52f),
            StationBlueprintKind.SteelRebarBench => new Vector3(0.90f, 0.50f, 0.48f),
            StationBlueprintKind.HandQuernStone => new Vector3(0.50f, 0.54f, 0.50f),
            StationBlueprintKind.ConcreteMixingTrough => new Vector3(0.96f, 0.40f, 0.58f),
            StationBlueprintKind.MortarSlakingTrough => new Vector3(0.82f, 0.36f, 0.48f),
            _ => new Vector3(0.75f, 0.50f, 0.75f)
        };

        public static ReadOnlySpan<StationBlueprintSlotSpec> GetSlotSpecsSpan(StationBlueprintKind kind) => kind switch
        {
            StationBlueprintKind.MasonryKiln => MasonryKilnSlots,
            StationBlueprintKind.GlassPotFurnace => GlassPotFurnaceSlots,
            StationBlueprintKind.MasonsChiselTable => MasonsChiselTableSlots,
            StationBlueprintKind.SteelRebarBench => SteelRebarBenchSlots,
            StationBlueprintKind.ConcreteMixingTrough => ConcreteMixingTroughSlots,
            StationBlueprintKind.MortarSlakingTrough => MortarSlakingTroughSlots,
            StationBlueprintKind.HandQuernStone => HandQuernStoneSlots,
            _ => ReadOnlySpan<StationBlueprintSlotSpec>.Empty
        };
    }
}
