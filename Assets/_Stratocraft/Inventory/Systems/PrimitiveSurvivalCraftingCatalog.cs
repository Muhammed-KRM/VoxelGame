#nullable enable
using System;
using Stratocraft.Contracts.Items;
using Stratocraft.Core.Constants;
using Stratocraft.Core.Modding;
using Stratocraft.Core.Structures;
using Stratocraft.Items;

namespace Stratocraft.Inventory.Systems
{
    /// <summary>
    /// Paket 2 (IP-1) — Fiziksel Tas Yontma (Stone Knapping) kaliplari (Faz 7 16x32x4 Orsunun Tas Devri atasi).
    /// </summary>
    public enum StoneKnappingPattern : byte
    {
        AxeHead = 0,
        PickaxeHead = 1,
        KnifeBlade = 2
    }

    /// <summary>
    /// DOK5 §1.4 &amp; §3.6 — Zanaat ve mimari malzeme isleme istasyonu / firin turu.
    /// </summary>
    public enum CraftStationKind : byte
    {
        ClothMat = 0,
        Campfire = 1,
        CharcoalPit = 2,
        BloomeryFurnace = 3,
        AnvilForge = 4,
        Windmill = 5,
        SawhorseBench = 6,
        LimeAndBrickKiln = 7,
        MortarSlakingTrough = 8,
        MasonsChiselTable = 9,
        GlassPotFurnace = 10,
        SteelRebarBench = 11,
        HandQuernStone = 12,
        ConcreteMixingTrough = 13
    }

    /// <summary>
    /// Paket 2 (IP-1) &amp; DOK5 — Fiziksel Birlestirme (Cloth-Mat Assembly) ve 9 Ekol insaat/ic mekan cikti kimligi.
    /// </summary>
    public enum PrimitiveCraftOutputId : byte
    {
        None = 0,
        PrimitiveFlintAxe = 1,
        PrimitiveStonePickaxe = 2,
        PrimitiveFlintKnife = 3,
        PrimitiveWoodenBucket = 4,
        CampfireKit = 5,
        PrimitiveStoneKilnKit = 6,
        WeatherBarometer = 7,
        WeatherThermometer = 8,
        WeatherHygrometer = 9,
        WeatherWindVaneAnemometer = 10,
        WeatherRainGauge = 11,
        MetalLightningRod = 12,
        WindmillSailPanel = 13,
        WovenClothTunic = 14,
        OiledLeatherWindbreaker = 15,
        HeavyFurWinterParka = 16,
        FurLinedWinterBoots = 17,
        ReinforcedSteelBlock = 18,
        ObsidianBrick = 19,
        IronGrating = 20,
        DamascusSteel = 21,
        Floatstone = 22,

        // --- DOK5 Yeni Insaat El Aletleri (23..28) ---
        ToolChalkLineAndStakes = 23,
        ToolMasonTrowel = 24,
        ToolHandSaw = 25,
        ToolMasonChisel = 26,
        ToolAdze = 27,
        RopeAndPulleyWheel = 28,

        // --- DOK5 Kirec Zinciri & Ekol 1..4 Yapi Malzemeleri (29..43) ---
        QuicklimePowder = 29,
        SlakedLimePaste = 30,
        LimeMortarMix = 31,
        WattleAndDaubPanel = 32,
        AdobeBrickBlock = 33,
        ChinkingMossClay = 34,
        CutAshlarStone = 35,
        DressedMarbleBlock = 36,
        FiredClayBrick = 37,
        RoofClayTile = 38,
        LimeMortarStoneWall = 39,
        IronTieRodAndCramp = 40,
        LeadedGlassPane = 41,
        TimberShingleRoof = 42,
        ThatchRoofBundle = 43,

        // --- DOK5 Santiye Araclari & Ic Mekan Elemanlari (44..54) ---
        ModularScaffoldingKit = 44,
        PulleyCraneKit = 45,
        HingedDoorKit = 46,
        SlidingDoorKit = 47,
        DoubleGateKit = 48,
        ShutteredWindowKit = 49,
        StairFlightKit = 50,
        StoneFireplaceHearthKit = 51,
        IronHingeAndLockSet = 52,
        InteriorFurnitureKit = 53,
        WoodPlankBlock = 54,

        // --- 9-Ekol Yeni Insaat Aletleri, Gecici Destekler, Kalip/Donati ve Istasyon Ciktilari (55..87) ---
        ToolShovel = 55,
        ToolEarthTamper = 56,
        ToolPlumbAndLevel = 57,
        WoodenStake = 58,
        WoodenDowelPeg = 59,
        TemporaryWoodBrace = 60,
        CobMudBall = 61,
        RammedEarthMixBucket = 62,
        GroovedTimberPost = 63,
        TimberFormworkBoard = 64,
        WoodenArchCentering = 65,
        SlidingEarthFormwork = 66,
        FloorJoistIronStrap = 67,
        CementClinkerNodule = 68,
        PortlandCementBag = 69,
        FreshConcreteBucket = 70,
        SteelRebarBundle = 71,
        TimberWedgeShoringProp = 72,
        SteelAnchorBoltSet = 73,
        SteelHBeamColumn = 74,
        SteelGuyWireBrace = 75,
        SteelXBraceAndDeck = 76,
        IronTampingRod = 77,
        BlacksmithBoxSpannerAndDriftPin = 78,
        EnglishBondBrickMasonry = 79,
        DriedRammedEarthBlock = 80,
        TreatedTimberBeamBlock = 81,
        LimeWashPlasterMix = 82,
        CuredReinforcedConcreteBlock = 83,
        StrawChinkingBundle = 84,
        CrushedLimeAggregate = 85,
        FormworkTimberBoard = 86,
        HorasanMortarMix = 87,

        // --- Faz R3 Beton Kimya Zinciri, 4 Beton Karisimi ve Sikistirma Aletleri (88..94) ---
        CrushedGravelAggregate = 88,
        PozzolanaVolcanicAsh = 89,
        GrobetonLevelingBucket = 90,
        RomanPozzolanaConcreteBucket = 91,
        HydraulicResonanceConcreteBucket = 92,
        WoodenFormworkMallet = 93,
        ResonanceCompactionStaff = 94,

        // --- Dalga Q3 (QA-AK-11): 12 Faz R1/R6 Lojistik, Santiye Istasyonu ve Tork Ogeleri (95..106 -> ID 131..142) ---
        BrickHod = 95,
        LogAndSteelCart = 96,
        SiteTarpaulinShed = 97,
        StrawShippingCrate = 98,
        HandQuernStone = 99,
        ConcreteMixingTrough = 100,
        MortarSlakingTrough = 101,
        SiteBrazier = 102,
        WaterwheelAssembly = 103,
        MechanicalAutoBellows = 104,
        ContinuousPaddleMixer = 105,
        HaulerCarryHook = 106,

        // --- Alan 6 Yeni Kanonik Esyalar (107..109 -> ID 143..145) ---
        IronTongs = 107,
        WoodAsh = 108,
        BrickRubble = 109
    }

    /// <summary>
    /// 3B Kumas Canta Birlestirme Bezi uzerindeki soyut malzeme token kodlari (Unity UI enum'undan bagimsiz saf C#).
    /// </summary>
    public enum CraftIngredientToken : byte
    {
        None = 0,
        Stick = 1,
        PlantFiber = 2,
        FlintStone = 3,
        KnappedAxeHead = 4,
        KnappedPickaxeHead = 5,
        KnappedKnifeBlade = 6,
        SplitFirewood = 7,
        RoughStoneChunk = 8,
        LooseDirtClod = 9,
        QuartzCrystal = 10,
        CopperIngot = 11,
        WroughtIronBar = 12,
        ClayLump = 13,
        SlagGlassShard = 14,
        TacticalCloth = 15,
        LeatherPadding = 16,
        CreatureFurAsh = 17,
        WildGrainBundle = 18,
        MilledFlour = 19,
        CrushedFluxPowder = 20,

        // --- DOK5 Yeni Insaat Girdi Tokenlari (21..34) ---
        LimestoneChunk = 21,
        QuicklimePowder = 22,
        SlakedLimePaste = 23,
        LimeMortarBucket = 24,
        SandPile = 25,
        MossClump = 26,
        WaterBucket = 27,
        WoodPlank = 28,
        DebarkedLog = 29,
        FiredClayBrick = 30,
        IronHardware = 31,
        GlassPane = 32,
        CutAshlarBlock = 33,
        MarbleChunk = 34,

        // --- 9-Ekol Yeni Girdi Tokenlari (35..42) ---
        SteelIngot = 35,
        GravelClod = 36,
        WoodenStake = 37,
        TimberFormworkBoard = 38,
        PortlandCement = 39,
        SteelRebar = 40,
        CementClinker = 41,
        TimberBeam = 42,
        ResonanceCrystal = 43,
        PozzolanaAsh = 44
    }

    /// <summary>
    /// Faz R3 (DOK1 §3.1-§3.2 &amp; AK-12..AK-13): CanonicalInventoryItemIds (InventoryItemKind 1..145) tabanli
    /// kirec, klinker, el degirmeni / yel degirmeni, agrega, puzolan, 4 beton kovasi ve 3 sikistirma aleti tarifi (0-GC).
    /// </summary>
    public readonly struct ConcreteChemistryItemRecipe
    {
        public readonly PrimitiveCraftOutputId OutputId;
        public readonly int OutputCanonicalItemId;
        public readonly byte OutputCount;
        public readonly CraftStationKind Station;
        public readonly int StationCanonicalItemId;
        public readonly ConcreteMixKind ConcreteMix;
        public readonly int InputCanonicalItem0;
        public readonly byte InputCount0;
        public readonly int InputCanonicalItem1;
        public readonly byte InputCount1;
        public readonly int InputCanonicalItem2;
        public readonly byte InputCount2;
        public readonly int InputCanonicalItem3;
        public readonly byte InputCount3;
        public readonly float RequiredTempCelsius;
        public readonly float ProcessingSeconds;
        public readonly string DisplayName;

        public ConcreteChemistryItemRecipe(
            PrimitiveCraftOutputId outputId,
            int outputCanonicalItemId,
            byte outputCount,
            CraftStationKind station,
            int stationCanonicalItemId,
            ConcreteMixKind concreteMix,
            int inItem0, byte inCnt0,
            int inItem1, byte inCnt1,
            int inItem2, byte inCnt2,
            int inItem3, byte inCnt3,
            float requiredTempCelsius,
            float processingSeconds,
            string displayName)
        {
            OutputId = outputId;
            OutputCanonicalItemId = outputCanonicalItemId;
            OutputCount = outputCount;
            Station = station;
            StationCanonicalItemId = stationCanonicalItemId;
            ConcreteMix = concreteMix;
            InputCanonicalItem0 = inItem0;
            InputCount0 = inCnt0;
            InputCanonicalItem1 = inItem1;
            InputCount1 = inCnt1;
            InputCanonicalItem2 = inItem2;
            InputCount2 = inCnt2;
            InputCanonicalItem3 = inItem3;
            InputCount3 = inCnt3;
            RequiredTempCelsius = requiredTempCelsius;
            ProcessingSeconds = processingSeconds;
            DisplayName = displayName;
        }
    }

    public readonly struct ClothMatCraftMatch
    {
        public readonly PrimitiveCraftOutputId OutputId;
        public readonly CraftIngredientToken ReqToken0;
        public readonly byte ReqCount0;
        public readonly CraftIngredientToken ReqToken1;
        public readonly byte ReqCount1;
        public readonly CraftIngredientToken ReqToken2;
        public readonly byte ReqCount2;
        public readonly string DisplayName;

        public bool IsValid => OutputId != PrimitiveCraftOutputId.None;

        public ClothMatCraftMatch(
            PrimitiveCraftOutputId outputId,
            CraftIngredientToken req0, byte cnt0,
            CraftIngredientToken req1, byte cnt1,
            CraftIngredientToken req2, byte cnt2,
            string displayName)
        {
            OutputId = outputId;
            ReqToken0 = req0;
            ReqCount0 = cnt0;
            ReqToken1 = req1;
            ReqCount1 = cnt1;
            ReqToken2 = req2;
            ReqCount2 = cnt2;
            DisplayName = displayName;
        }
    }

    /// <summary>
    /// DOK5 §1.2-§1.4 &amp; Karar A2/A3 — Firin/Tezgah/Tekne tabanli mimari malzeme &amp; ic mekan uretim tarifi.
    /// </summary>
    public readonly struct BuildingProcessRecipe
    {
        public readonly PrimitiveCraftOutputId OutputId;
        public readonly CraftStationKind Station;
        public readonly ArchitecturalSchool School;
        public readonly byte OutputMaterialId;
        public readonly byte OutputCount;
        public readonly float ProcessingSeconds;
        public readonly float RequiredTempCelsius;
        public readonly float LoadBearingCureSeconds;
        public readonly float FullCureSeconds;
        public readonly bool IsCrystalVacuumImmune;
        public readonly string DisplayName;
        public readonly string IngredientsSummary;
        public readonly string ProcessNotes;

        public BuildingProcessRecipe(
            PrimitiveCraftOutputId outputId,
            CraftStationKind station,
            ArchitecturalSchool school,
            byte outputMaterialId,
            byte outputCount,
            float processingSeconds,
            float requiredTempCelsius,
            float loadBearingCureSeconds,
            float fullCureSeconds,
            bool isCrystalVacuumImmune,
            string displayName,
            string ingredientsSummary,
            string processNotes)
        {
            OutputId = outputId;
            Station = station;
            School = school;
            OutputMaterialId = outputMaterialId;
            OutputCount = outputCount;
            ProcessingSeconds = processingSeconds;
            RequiredTempCelsius = requiredTempCelsius;
            LoadBearingCureSeconds = loadBearingCureSeconds;
            FullCureSeconds = fullCureSeconds;
            IsCrystalVacuumImmune = isCrystalVacuumImmune;
            DisplayName = displayName;
            IngredientsSummary = ingredientsSummary;
            ProcessNotes = processNotes;
        }
    }

    public readonly struct CrystalEvolutionRequirement
    {
        public readonly byte TargetTier;
        public readonly byte CatalystMaterialA;
        public readonly byte RequiredCountA;
        public readonly byte CatalystMaterialB;
        public readonly byte RequiredCountB;
        public readonly bool CatalystAIsIngotSubId; // true ise SubId (1=Bakir, 2=Demir, 3=Mithril)
        public readonly string TierDisplayName;
        public readonly string RequirementSummary;

        public CrystalEvolutionRequirement(
            byte targetTier,
            byte matA, byte cntA,
            byte matB, byte cntB,
            bool aIsIngotSubId,
            string tierDisplayName,
            string requirementSummary)
        {
            TargetTier = targetTier;
            CatalystMaterialA = matA;
            RequiredCountA = cntA;
            CatalystMaterialB = matB;
            RequiredCountB = cntB;
            CatalystAIsIngotSubId = aIsIngotSubId;
            TierDisplayName = tierDisplayName;
            RequirementSummary = requirementSummary;
        }
    }

    /// <summary>
    /// Paket 2 (IP-1 &amp; IP-2) &amp; DOK5 — Sifir-GC Tas Devri Fiziksel Zanaat, 4-Ekol Yapi Malzemeleri,
    /// Kirec Harci Kimyasal Zinciri (Karar A2: 240s/600s), Ic Mekan / Atolye Kurallari (1.20 m yangin mesafesi)
    /// ve Madde Kristali Tier 0 -&gt; Tier 1..5 Rezonans Evrimi Katalogu.
    /// </summary>
    public static class PrimitiveSurvivalCraftingCatalog
    {
        public const int RequiredKnappingStrikes = 3;
        public const float ClothMatBindChannelSeconds = 0.80f;

        /// <summary>DOK5 §3.6 &amp; DOK4 §4.4: Yuksek isili firin/ocaklarin yanici ahsap duvardan minimum guvenli mesafesi (tas yangin duvari yoksa).</summary>
        public const float CombustibleFireClearanceMeters = 1.20f;

        private static readonly ClothMatCraftMatch[] CachedWeatherAndRodRecipes =
        {
            new(
                PrimitiveCraftOutputId.WeatherBarometer,
                CraftIngredientToken.CopperIngot, 2,
                CraftIngredientToken.QuartzCrystal, 1,
                CraftIngredientToken.SplitFirewood, 1,
                "Pirinç Aneroid Barometre (Zambretti A-Z)"),
            new(
                PrimitiveCraftOutputId.WeatherThermometer,
                CraftIngredientToken.QuartzCrystal, 1,
                CraftIngredientToken.CopperIngot, 1,
                CraftIngredientToken.Stick, 1,
                "Sıvı Sütunlu Termometre (°C Min/Maks)"),
            new(
                PrimitiveCraftOutputId.WeatherHygrometer,
                CraftIngredientToken.QuartzCrystal, 1,
                CraftIngredientToken.PlantFiber, 1,
                CraftIngredientToken.SplitFirewood, 1,
                "Kuru/Islak Hazneli Higrometre (Psikrometre & LCL)"),
            new(
                PrimitiveCraftOutputId.WeatherWindVaneAnemometer,
                CraftIngredientToken.WroughtIronBar, 1,
                CraftIngredientToken.CopperIngot, 1,
                CraftIngredientToken.Stick, 2,
                "Rüzgâr Gülü + Kepçeli Anemometre (Beaufort 0-12)"),
            new(
                PrimitiveCraftOutputId.WeatherRainGauge,
                CraftIngredientToken.QuartzCrystal, 1,
                CraftIngredientToken.ClayLump, 1,
                CraftIngredientToken.CopperIngot, 1,
                "Ölçekli Yağmur Ölçer / Plüviyometre (mm)"),
            new(
                PrimitiveCraftOutputId.MetalLightningRod,
                CraftIngredientToken.CopperIngot, 2,
                CraftIngredientToken.WroughtIronBar, 1,
                CraftIngredientToken.RoughStoneChunk, 1,
                "Topraklamalı Metal Paratoner Direği (Yıldırım Kalkanı)")
        };

        private static readonly ClothMatCraftMatch[] CachedWinterAndWindmillRecipes =
        {
            new(
                PrimitiveCraftOutputId.WindmillSailPanel,
                CraftIngredientToken.Stick, 2,
                CraftIngredientToken.TacticalCloth, 2,
                CraftIngredientToken.PlantFiber, 1,
                "Yel Değirmeni Yelken Kanadı (Betz Rotor Yelkeni)"),
            new(
                PrimitiveCraftOutputId.WovenClothTunic,
                CraftIngredientToken.TacticalCloth, 3,
                CraftIngredientToken.PlantFiber, 2,
                CraftIngredientToken.None, 0,
                "Dokuma Kumaş İçlik / Tunik (0.45 clo İç Katman)"),
            new(
                PrimitiveCraftOutputId.OiledLeatherWindbreaker,
                CraftIngredientToken.LeatherPadding, 3,
                CraftIngredientToken.TacticalCloth, 1,
                CraftIngredientToken.PlantFiber, 1,
                "Yağlı Deri Rüzgârlık Pelerin (0.80 clo, %88 Rüzgâr Kesici)"),
            new(
                PrimitiveCraftOutputId.HeavyFurWinterParka,
                CraftIngredientToken.CreatureFurAsh, 3,
                CraftIngredientToken.LeatherPadding, 2,
                CraftIngredientToken.PlantFiber, 1,
                "Ağır Kürk Kış Parkası (1.45 clo Tipi Koruması)"),
            new(
                PrimitiveCraftOutputId.FurLinedWinterBoots,
                CraftIngredientToken.CreatureFurAsh, 2,
                CraftIngredientToken.LeatherPadding, 1,
                CraftIngredientToken.PlantFiber, 1,
                "Kürk Astarlı Kış Çizmesi (Derin Kar & Donma Direnci)")
        };

        private static readonly ClothMatCraftMatch[] CachedBuildingMaterialRecipes =
        {
            new(
                PrimitiveCraftOutputId.ReinforcedSteelBlock,
                CraftIngredientToken.WroughtIronBar, 2,
                CraftIngredientToken.RoughStoneChunk, 2,
                CraftIngredientToken.CrushedFluxPowder, 1,
                "Güçlendirilmiş Çelik Kiriş Bloğu (12.000 Basınç Dayanımı)"),
            new(
                PrimitiveCraftOutputId.ObsidianBrick,
                CraftIngredientToken.SlagGlassShard, 2,
                CraftIngredientToken.RoughStoneChunk, 2,
                CraftIngredientToken.ClayLump, 1,
                "İşlenmiş Obsidyen Tuğla (25.000 Basınç Dayanımı)"),
            new(
                PrimitiveCraftOutputId.IronGrating,
                CraftIngredientToken.WroughtIronBar, 2,
                CraftIngredientToken.Stick, 1,
                CraftIngredientToken.PlantFiber, 1,
                "Demir Havalandırma Mazgalı (Oksijen ve Sıvı Geçirgen)"),
            new(
                PrimitiveCraftOutputId.DamascusSteel,
                CraftIngredientToken.WroughtIronBar, 3,
                CraftIngredientToken.CrushedFluxPowder, 1,
                CraftIngredientToken.SlagGlassShard, 1,
                "3B Prosedürel Şam Çeliği Bloğu (Damascus Steel)"),
            new(
                PrimitiveCraftOutputId.Floatstone,
                CraftIngredientToken.QuartzCrystal, 2,
                CraftIngredientToken.RoughStoneChunk, 2,
                CraftIngredientToken.CrushedFluxPowder, 1,
                "Gökyüzü Adası Uçan Taş / Floatstone (Yerçekimi Bağımsız SkyAnchor)")
        };

        /// <summary>
        /// DOK5 §1.3 &amp; §2: [I] Çanta Bezi üzerinden bağlanabilen inşaat el aletleri ve temel şantiye/yapı parçaları.
        /// Mevcut 22 tarifle %100 çakışmasız girdi üçlülerine sahiptir.
        /// </summary>
        private static readonly ClothMatCraftMatch[] CachedConstructionClothRecipes =
        {
            // 23) Kireç İpi & Kazık Seti: 2x Stick + 2x PlantFiber + 1x LimestoneChunk
            new(
                PrimitiveCraftOutputId.ToolChalkLineAndStakes,
                CraftIngredientToken.Stick, 2,
                CraftIngredientToken.PlantFiber, 2,
                CraftIngredientToken.LimestoneChunk, 1,
                "Kireç İpi & Kazık Seti (90° Gönye & Su Terazisi Kılavuzu)"),

            // 24) Taşçı Malası (Trowel): 1x WroughtIronBar + 1x SplitFirewood + 1x PlantFiber
            new(
                PrimitiveCraftOutputId.ToolMasonTrowel,
                CraftIngredientToken.WroughtIronBar, 1,
                CraftIngredientToken.SplitFirewood, 1,
                CraftIngredientToken.PlantFiber, 1,
                "Demir Taşçı Malası (Sürüklemeli Şaşırtmalı Harç Örme)"),

            // 25) El Testeresi (Hand Saw): 2x WroughtIronBar + 1x WoodPlank + 1x PlantFiber
            new(
                PrimitiveCraftOutputId.ToolHandSaw,
                CraftIngredientToken.WroughtIronBar, 2,
                CraftIngredientToken.WoodPlank, 1,
                CraftIngredientToken.PlantFiber, 1,
                "Marangoz El Testeresi (Bıçkı Sehpası Kalas & Kiriş Kesimi)"),

            // 26) Taşçı Keskisi (Mason's Chisel): 1x WroughtIronBar + 1x RoughStoneChunk + 1x SplitFirewood
            new(
                PrimitiveCraftOutputId.ToolMasonChisel,
                CraftIngredientToken.WroughtIronBar, 1,
                CraftIngredientToken.RoughStoneChunk, 1,
                CraftIngredientToken.SplitFirewood, 1,
                "Taşçı Keskisi & Gönye (Kesme Taş / Kemer Kama Taşı Yontma)"),

            // 27) Marangoz Keseri (Adze): 1x CopperIngot + 1x SplitFirewood + 1x PlantFiber
            new(
                PrimitiveCraftOutputId.ToolAdze,
                CraftIngredientToken.CopperIngot, 1,
                CraftIngredientToken.SplitFirewood, 1,
                CraftIngredientToken.PlantFiber, 1,
                "Marangoz Keseri (Kütük Kabuk Soyma, Kırlangıç Kertik & Zona Yarma)"),

            // 28) Halat & Makara Çarkı: 2x WoodPlank + 4x PlantFiber + 1x WroughtIronBar
            new(
                PrimitiveCraftOutputId.RopeAndPulleyWheel,
                CraftIngredientToken.WoodPlank, 2,
                CraftIngredientToken.PlantFiber, 4,
                CraftIngredientToken.WroughtIronBar, 1,
                "Halat & Makara Çarkı (Palanga / Döner Vinç Kaldırma Mekanizması)"),

            // 29) Dal Örgü + Çamur Sıva Paneli (Wattle & Daub, ID=131): 4x Stick + 2x ClayLump + 1x PlantFiber
            new(
                PrimitiveCraftOutputId.WattleAndDaubPanel,
                CraftIngredientToken.Stick, 4,
                CraftIngredientToken.ClayLump, 2,
                CraftIngredientToken.PlantFiber, 1,
                "Dal Örgü & Çamur Sıva Paneli (Wattle & Daub — Ekol 2 Dolgu)"),

            // 30) Kerpiç Tuğla (Adobe, ID=130): 2x ClayLump + 2x LooseDirtClod + 1x WildGrainBundle
            new(
                PrimitiveCraftOutputId.AdobeBrickBlock,
                CraftIngredientToken.ClayLump, 2,
                CraftIngredientToken.LooseDirtClod, 2,
                CraftIngredientToken.WildGrainBundle, 1,
                "Güneşte Kurutulmuş Kerpiç Tuğla (Adobe — Yüksek Isıl Kütle)"),

            // 31) Yosun/Kil Derz Dolgusu (Chinking, ID=133): 2x MossClump + 1x ClayLump + 1x SandPile
            new(
                PrimitiveCraftOutputId.ChinkingMossClay,
                CraftIngredientToken.MossClump, 2,
                CraftIngredientToken.ClayLump, 1,
                CraftIngredientToken.SandPile, 1,
                "Yosun & Kil Derz Dolgusu (Chinking — Kütük Ev Isı Mührü, Seal >= 0.70)"),

            // 32) Saz Çatı Demeti (ThatchTile, ID=124): 4x PlantFiber + 2x WildGrainBundle + 1x Stick
            new(
                PrimitiveCraftOutputId.ThatchRoofBundle,
                CraftIngredientToken.PlantFiber, 4,
                CraftIngredientToken.WildGrainBundle, 2,
                CraftIngredientToken.Stick, 1,
                "Saz / Saman Çatı Paneli (Ekol 1 Hafif İlk Gece Çatısı)"),

            // 33) Yürünebilir Ahşap İskele Modülü (ModularScaffolding 2x2x2m): 4x Stick + 2x WoodPlank + 2x PlantFiber
            new(
                PrimitiveCraftOutputId.ModularScaffoldingKit,
                CraftIngredientToken.Stick, 4,
                CraftIngredientToken.WoodPlank, 2,
                CraftIngredientToken.PlantFiber, 2,
                "Ahşap Şantiye İskelesi Modülü (2×2×2 m Platform + İç Merdiven + Korkuluk)"),

            // 34) Makaralı Vinç / Palanga Kiti (14.0 m şantiye menzili): 4x DebarkedLog + 2x WoodPlank + 2x IronHardware
            new(
                PrimitiveCraftOutputId.PulleyCraneKit,
                CraftIngredientToken.DebarkedLog, 4,
                CraftIngredientToken.WoodPlank, 2,
                CraftIngredientToken.IronHardware, 2,
                "Makaralı Şantiye Vinci / Palanga (14.0 m Yığın Besleme & 250 kg Kaldırma)"),

            // 35) Kalas Menteşeli Kapı Kiti: 4x WoodPlank + 2x IronHardware
            new(
                PrimitiveCraftOutputId.HingedDoorKit,
                CraftIngredientToken.WoodPlank, 4,
                CraftIngredientToken.IronHardware, 2,
                CraftIngredientToken.None, 0,
                "Menteşeli Ev Kapısı & İç Sürgü Kiti ([E] Aç/Kapa, [Shift+E] Kilitle)"),

            // 36) Sürgülü Ahır/Atölye Kapısı Kiti: 6x WoodPlank + 2x IronHardware + 1x DebarkedLog
            new(
                PrimitiveCraftOutputId.SlidingDoorKit,
                CraftIngredientToken.WoodPlank, 6,
                CraftIngredientToken.IronHardware, 2,
                CraftIngredientToken.DebarkedLog, 1,
                "Sürgülü Ahır & Atölye Kapısı Kiti (Duvara Paralel 0 Süpürme)"),

            // 37) Çift Kanatlı Kale/Saray Kapısı Kiti: 8x WoodPlank + 4x IronHardware + 2x WroughtIronBar
            new(
                PrimitiveCraftOutputId.DoubleGateKit,
                CraftIngredientToken.WoodPlank, 8,
                CraftIngredientToken.IronHardware, 4,
                CraftIngredientToken.WroughtIronBar, 2,
                "Çift Kanatlı Kale / Saray Kapısı Kiti (2.4m Geniş Geçit + Travers Sürgü)"),

            // 38) Kepenkli / Camlı Pencere Kiti: 2x WoodPlank + 2x GlassPane + 1x IronHardware
            new(
                PrimitiveCraftOutputId.ShutteredWindowKit,
                CraftIngredientToken.WoodPlank, 2,
                CraftIngredientToken.GlassPane, 2,
                CraftIngredientToken.IronHardware, 1,
                "Kepenkli & Camlı Pencere Kiti (Işık %88, Isı %100, Kapsül Engelli)"),

            // 39) Merdiven Kiti (Düz / L / Sarmal): 6x WoodPlank + 2x DebarkedLog + 1x IronHardware
            new(
                PrimitiveCraftOutputId.StairFlightKit,
                CraftIngredientToken.WoodPlank, 6,
                CraftIngredientToken.DebarkedLog, 2,
                CraftIngredientToken.IronHardware, 1,
                "Merdiven & Tırabzan Kiti (Düz / L-Dönüşlü / Taş Sarmal)"),

            // 40) Taş/Tuğla Şömine & Baca Kiti: 6x FiredClayBrick + 2x LimeMortarBucket + 2x RoughStoneChunk
            new(
                PrimitiveCraftOutputId.StoneFireplaceHearthKit,
                CraftIngredientToken.FiredClayBrick, 6,
                CraftIngredientToken.LimeMortarBucket, 2,
                CraftIngredientToken.RoughStoneChunk, 2,
                "Şömine Ocağı & Baca Şaftı Kiti (Yanmaz Taban + %100 Duman Çekişi)"),

            // 41) İç Mekân Mobilya & Aydınlatma Kiti: 4x WoodPlank + 2x Stick + 1x TacticalCloth
            new(
                PrimitiveCraftOutputId.InteriorFurnitureKit,
                CraftIngredientToken.WoodPlank, 4,
                CraftIngredientToken.Stick, 2,
                CraftIngredientToken.TacticalCloth, 1,
                "İç Mekân Mobilya Kiti (Masa, Bank, 16-Yuva Sandık, Raf & Meşale Askısı)"),

            // 42) Kürek (ToolShovel, ID=93): 2x FlintStone + 1x SplitFirewood + 1x PlantFiber
            new(
                PrimitiveCraftOutputId.ToolShovel,
                CraftIngredientToken.FlintStone, 2,
                CraftIngredientToken.SplitFirewood, 1,
                CraftIngredientToken.PlantFiber, 1,
                "İnşaat Küreği (Kireç İpi Temel Hendeği & Kum/Toprak/Çakıl Kazısı)"),

            // 43) Toprak & Blokaj Tokmağı (ToolEarthTamper, ID=94): 1x DebarkedLog + 2x Stick + 1x PlantFiber
            new(
                PrimitiveCraftOutputId.ToolEarthTamper,
                CraftIngredientToken.DebarkedLog, 1,
                CraftIngredientToken.Stick, 2,
                CraftIngredientToken.PlantFiber, 1,
                "Toprak & Blokaj Tokmağı (%50 Rammed Earth Sıkıştırma -> 0sn Kalıp Sökümü)"),

            // 44) Şakul & Su Terazisi (ToolPlumbAndLevel, ID=95): 1x RoughStoneChunk + 1x Stick + 2x PlantFiber
            new(
                PrimitiveCraftOutputId.ToolPlumbAndLevel,
                CraftIngredientToken.RoughStoneChunk, 1,
                CraftIngredientToken.Stick, 1,
                CraftIngredientToken.PlantFiber, 2,
                "Şakul & Su Terazisi (Duvar Diklik & Kot Göstergesi)"),

            // 45) Ahşap Temel Kazığı (WoodenStake, ID=96): 1x DebarkedLog + 1x FlintStone
            new(
                PrimitiveCraftOutputId.WoodenStake,
                CraftIngredientToken.DebarkedLog, 1,
                CraftIngredientToken.FlintStone, 1,
                CraftIngredientToken.None, 0,
                "Ahşap Temel Kazığı (Kireç İpi, Geçici Payanda & Kazıklı Temel Ankrajı)"),

            // 46) Meşe Kavela / Ahşap Pim (WoodenDowelPeg, ID=97): 2x Stick + 1x FlintStone
            new(
                PrimitiveCraftOutputId.WoodenDowelPeg,
                CraftIngredientToken.Stick, 2,
                CraftIngredientToken.FlintStone, 1,
                CraftIngredientToken.None, 0,
                "Meşe Kavela / Ahşap Pim (Kertikli Kütük & Zıvana-Delik Kilidi)"),

            // 47) Geçici 45° Kurulum Payandası (TemporaryWoodBrace, ID=98): 2x WoodPlank + 2x WoodenStake + 1x PlantFiber
            new(
                PrimitiveCraftOutputId.TemporaryWoodBrace,
                CraftIngredientToken.WoodPlank, 2,
                CraftIngredientToken.WoodenStake, 2,
                CraftIngredientToken.PlantFiber, 1,
                "Geçici 45° Kurulum Payandası ([Shift+E] ile %100 Geri Alınır)"),

            // 48) Ahşap Kemer Kalıbı (WoodenArchCentering, ID=103): 3x WoodPlank + 2x IronHardware + 1x WoodenStake
            new(
                PrimitiveCraftOutputId.WoodenArchCentering,
                CraftIngredientToken.WoodPlank, 3,
                CraftIngredientToken.IronHardware, 2,
                CraftIngredientToken.WoodenStake, 1,
                "Ahşap Kemer Kalıbı (Kilit Taşı + Kür Sonrası [Shift+E] %100 İade)"),

            // 49) Kayar Toprak Kalıbı (SlidingEarthFormwork, ID=104): 2x TimberFormworkBoard + 2x TimberBeam + 2x IronHardware
            new(
                PrimitiveCraftOutputId.SlidingEarthFormwork,
                CraftIngredientToken.TimberFormworkBoard, 2,
                CraftIngredientToken.TimberBeam, 2,
                CraftIngredientToken.IronHardware, 2,
                "Kayar Toprak Kalıbı (Rammed Earth Tokmak Sonrası 0sn'de [Shift+E] Sökülür)"),

            // 50) Kamalı Ahşap Dikme + Tabliye Kalıbı (TimberWedgeShoringProp, ID=109): 2x SteelIngot + 2x TimberFormworkBoard + 1x IronHardware
            new(
                PrimitiveCraftOutputId.TimberWedgeShoringProp,
                CraftIngredientToken.SteelIngot, 2,
                CraftIngredientToken.TimberFormworkBoard, 2,
                CraftIngredientToken.IronHardware, 1,
                "Kamalı Ahşap Dikme + Tabliye Kalıbı (%75 Kür Sonrası [Shift+E] %100 İade)"),

            // 51) Demir Beton Şişi (IronTampingRod, ID=114): 1x SteelIngot + 1x WroughtIronBar + 2x PlantFiber
            new(
                PrimitiveCraftOutputId.IronTampingRod,
                CraftIngredientToken.SteelIngot, 1,
                CraftIngredientToken.WroughtIronBar, 1,
                CraftIngredientToken.PlantFiber, 2,
                "Demir Beton Şişi (Taze Betonda %100 Sıkıştırma)"),

            // 52) Demirci Lokma Anahtarı & Kama Pimi (BlacksmithBoxSpannerAndDriftPin, ID=115): 1x SteelIngot + 1x WroughtIronBar + 1x IronHardware
            new(
                PrimitiveCraftOutputId.BlacksmithBoxSpannerAndDriftPin,
                CraftIngredientToken.SteelIngot, 1,
                CraftIngredientToken.WroughtIronBar, 1,
                CraftIngredientToken.IronHardware, 1,
                "Demirci Lokma Anahtarı & Kama Pimi (Snug-Tight -> Tam Tork Bulon Kilitleme)"),

            // 53) Ahşap Kalıp Tokmağı (WoodenFormworkMallet, ID=119): 1x TimberBeam + 1x Stick + 1x LeatherPadding
            new(
                PrimitiveCraftOutputId.WoodenFormworkMallet,
                CraftIngredientToken.TimberBeam, 1,
                CraftIngredientToken.Stick, 1,
                CraftIngredientToken.LeatherPadding, 1,
                "Ahşap Kalıp Tokmağı (Tiksotropik Kalıp Dış Vuruşu & %100 Hasarsız Kalıp Sökümü)"),

            // 54) Rezonans Sıkıştırma Asası (ResonanceCompactionStaff, ID=120): 1x ResonanceCrystal + 1x SteelIngot + 1x CopperIngot
            new(
                PrimitiveCraftOutputId.ResonanceCompactionStaff,
                CraftIngredientToken.ResonanceCrystal, 1,
                CraftIngredientToken.SteelIngot, 1,
                CraftIngredientToken.CopperIngot, 1,
                "Arkan Rezonans Sıkıştırma Asası (Akustik Rezonans ile <= %1.5 Hava Boşluğu)")
        };

        /// <summary>
        /// DOK5 §1.2-§1.4: Kireçtaşı (ID=20) -> Sönmemiş Kireç -> Sönmüş Kireç -> Kireç Harcı (Karar A2: 240s/600s)
        /// ile Bıçkı, Kireç/Tuğla Fırını, Taşçı Tezgâhı, Cam Ocağı ve Örs işleme zincirinin tamamı.
        /// Tamamı [C] Madde Kristali ile üretilemez (Karar A3)!
        /// </summary>
        private static readonly BuildingProcessRecipe[] CachedBuildingProcessRecipes =
        {
            // --- Kireç Zinciri (4 Aşama — Karar A2: 240s yük taşıma / 600s tam kür) ---
            new(
                PrimitiveCraftOutputId.QuicklimePowder,
                CraftStationKind.LimeAndBrickKiln,
                ArchitecturalSchool.StoneMasonry,
                MaterialIdCatalog.Air, 4,
                processingSeconds: 35.0f,
                requiredTempCelsius: 900.0f,
                loadBearingCureSeconds: 0.0f,
                fullCureSeconds: 0.0f,
                isCrystalVacuumImmune: true,
                displayName: "Sönmemiş Kireç Tozu (CaO — Kalsinasyon)",
                ingredientsSummary: "6x Kireçtaşı (Limestone ID=20) + 4x Odun Kömürü / Odun",
                processNotes: "Kireç Fırınında 900 °C'de 35 sn yakılır; voksel blok değil envanter tozudur (yağmurdan korunmalıdır)."),

            new(
                PrimitiveCraftOutputId.SlakedLimePaste,
                CraftStationKind.MortarSlakingTrough,
                ArchitecturalSchool.StoneMasonry,
                MaterialIdCatalog.Air, 4,
                processingSeconds: 6.0f,
                requiredTempCelsius: 85.0f,
                loadBearingCureSeconds: 0.0f,
                fullCureSeconds: 0.0f,
                isCrystalVacuumImmune: true,
                displayName: "Sönmüş Kireç Macunu (Ca(OH)2 — Söndürme)",
                ingredientsSummary: "4x Sönmemiş Kireç (CaO) + 1x Su Kovası",
                processNotes: "Söndürme Teknesinde 6 sn buharlı ekzotermik tepkime ile macuna dönüşür."),

            new(
                PrimitiveCraftOutputId.LimeMortarMix,
                CraftStationKind.MortarSlakingTrough,
                ArchitecturalSchool.StoneMasonry,
                MaterialIdCatalog.LimeMortarStoneWall, 8,
                processingSeconds: 4.0f,
                requiredTempCelsius: 20.0f,
                loadBearingCureSeconds: MortarConstants.LimeLoadBearingSeconds, // 240 sn (4 gerçek dk)
                fullCureSeconds: MortarConstants.LimeFullCureSeconds,           // 600 sn (10 gerçek dk)
                isCrystalVacuumImmune: true,
                displayName: "Kireç Harcı (Kova/Tekne — Karar A2: 240s/600s Kür)",
                ingredientsSummary: "1x Sönmüş Kireç + 3x Kum + Su (+1x Tuğla Tozu = Horasan Harcı)",
                processNotes: "Survival'da 240 sn (4 dk) içinde yük taşır (Cure >= 0.45), 600 sn (10 dk) sonunda %100 sertleşir ([F4] Yaratıcı Modda anında 1.0)."),

            // --- Ekol 1..2 Ahşap & Dolgu İşleme ---
            new(
                PrimitiveCraftOutputId.WoodPlankBlock,
                CraftStationKind.SawhorseBench,
                ArchitecturalSchool.TimberFrame,
                MaterialIdCatalog.WoodPlank, 4,
                processingSeconds: 2.0f,
                requiredTempCelsius: 0.0f,
                loadBearingCureSeconds: 0.0f,
                fullCureSeconds: 0.0f,
                isCrystalVacuumImmune: true,
                displayName: "Kalas, Kiriş, Aşık ve Mertek (WoodPlank ID=121)",
                ingredientsSummary: "1x Soyulmuş Kütük + El Testeresi / Keser",
                processNotes: "Bıçkı Sehpasında 2 dokunsal testere darbesiyle 4x Kalas veya 1x Ana Kiriş / 2x Mertek kesilir."),

            new(
                PrimitiveCraftOutputId.TimberShingleRoof,
                CraftStationKind.SawhorseBench,
                ArchitecturalSchool.TimberFrame,
                MaterialIdCatalog.TimberShingleRoof, 8,
                processingSeconds: 2.5f,
                requiredTempCelsius: 0.0f,
                loadBearingCureSeconds: 0.0f,
                fullCureSeconds: 0.0f,
                isCrystalVacuumImmune: true,
                displayName: "Ahşap Zona / Pedavra Çatı (TimberShingleRoof ID=136)",
                ingredientsSummary: "1x Soyulmuş Kütük + Marangoz Keseri",
                processNotes: "Sazdan 2.5x dayanıklı, kar yükünü kaydıran Ekol 1-2 bindirmeli ahşap çatı kaplaması."),

            new(
                PrimitiveCraftOutputId.WattleAndDaubPanel,
                CraftStationKind.MortarSlakingTrough,
                ArchitecturalSchool.TimberFrame,
                MaterialIdCatalog.WattleDaubPanelBlock, 4,
                processingSeconds: 3.0f,
                requiredTempCelsius: 20.0f,
                loadBearingCureSeconds: MortarConstants.ClayLoadBearingSeconds, // 120 sn
                fullCureSeconds: MortarConstants.ClayFullCureSeconds,           // 300 sn
                isCrystalVacuumImmune: true,
                displayName: "Dal Örgü + Çamur Sıva (Wattle & Daub ID=131)",
                ingredientsSummary: "4x Kuru Dal + 2x Kil + 2x Toprak + 1x Lif/Saman + Su",
                processNotes: "Ekol 2 karkas dolgu paneli; yağmurdan saçakla korunmalıdır (kil harcı 120s/300s kurur)."),

            new(
                PrimitiveCraftOutputId.AdobeBrickBlock,
                CraftStationKind.MortarSlakingTrough,
                ArchitecturalSchool.LogCabin,
                MaterialIdCatalog.AdobeBrickBlock, 4,
                processingSeconds: 18.0f,
                requiredTempCelsius: 28.0f,
                loadBearingCureSeconds: MortarConstants.ClayLoadBearingSeconds,
                fullCureSeconds: MortarConstants.ClayFullCureSeconds,
                isCrystalVacuumImmune: true,
                displayName: "Kerpiç Tuğla Bloğu (AdobeBrickBlock ID=130)",
                ingredientsSummary: "2x Kil + 2x Toprak + 1x Saman/Tahıl + Su (Ahşap Kalıp + Güneş)",
                processNotes: "Sıcak/kurak biyomlarda yüksek ısıl kütleli duvar; yağmura karşı geniş çatı saçağı ister."),

            new(
                PrimitiveCraftOutputId.ChinkingMossClay,
                CraftStationKind.ClothMat,
                ArchitecturalSchool.LogCabin,
                MaterialIdCatalog.ChinkedLogBlock, 4,
                processingSeconds: 2.0f,
                requiredTempCelsius: 0.0f,
                loadBearingCureSeconds: MortarConstants.ClayLoadBearingSeconds,
                fullCureSeconds: MortarConstants.ClayFullCureSeconds,
                isCrystalVacuumImmune: true,
                displayName: "Yosun/Kil Derz Dolgulu Kütük (ChinkedLogBlock ID=133)",
                ingredientsSummary: "2x Yosun + 1x Kil + 1x Kum (veya 2x Yosun + 1x Lif)",
                processNotes: "Kütük aralıklarını mühürler: IsEnclosedInterior=true ve SealFactor >= 0.70 aktif eder."),

            // --- Ekol 3..4 Taş, Tuğla, Kiremit, Demir ve Cam ---
            new(
                PrimitiveCraftOutputId.CutAshlarStone,
                CraftStationKind.MasonsChiselTable,
                ArchitecturalSchool.MonumentalArchDome,
                MaterialIdCatalog.CutAshlarStone, 2,
                processingSeconds: 3.0f,
                requiredTempCelsius: 0.0f,
                loadBearingCureSeconds: 0.0f,
                fullCureSeconds: 0.0f,
                isCrystalVacuumImmune: true,
                displayName: "Kesme Taş / Ashlar & Kemer Taşı (CutAshlarStone ID=126)",
                ingredientsSummary: "2x Kırma Taş veya 1x Ham Kaya/Kireçtaşı + Taşçı Keskisi & Çekiç",
                processNotes: "Taşçı Tezgâhında 2 darbede düz kesme taş, Quoin, Voussoir veya Keystone yontulur."),

            new(
                PrimitiveCraftOutputId.DressedMarbleBlock,
                CraftStationKind.MasonsChiselTable,
                ArchitecturalSchool.MonumentalArchDome,
                MaterialIdCatalog.DressedMarbleBlock, 2,
                processingSeconds: 3.5f,
                requiredTempCelsius: 0.0f,
                loadBearingCureSeconds: 0.0f,
                fullCureSeconds: 0.0f,
                isCrystalVacuumImmune: true,
                displayName: "İşlenmiş Anıtsal Mermer (DressedMarbleBlock ID=127)",
                ingredientsSummary: "1x Doğal Mermer (Marble ID=14) + Taşçı Keskisi & Çekiç",
                processNotes: "Mermer sütun tamburu, başlık, kaide ve anıtsal kemer taşı (%100 vakum bağışık)."),

            new(
                PrimitiveCraftOutputId.FiredClayBrick,
                CraftStationKind.LimeAndBrickKiln,
                ArchitecturalSchool.StoneMasonry,
                MaterialIdCatalog.FiredClayBrick, 6,
                processingSeconds: 30.0f,
                requiredTempCelsius: 950.0f,
                loadBearingCureSeconds: 0.0f,
                fullCureSeconds: 0.0f,
                isCrystalVacuumImmune: true,
                displayName: "Pişmiş Kırmızı Kil Tuğla (FiredClayBrick ID=128)",
                ingredientsSummary: "3x Kil + 1x Kum + Su -> Kalıp -> Tuğla Fırını (950 °C, 30 sn)",
                processNotes: "Taştan %30 daha hafif tonoz, kubbe ve yanmaz baca tuğlası."),

            new(
                PrimitiveCraftOutputId.RoofClayTile,
                CraftStationKind.LimeAndBrickKiln,
                ArchitecturalSchool.StoneMasonry,
                MaterialIdCatalog.RoofClayTile, 6,
                processingSeconds: 30.0f,
                requiredTempCelsius: 950.0f,
                loadBearingCureSeconds: 0.0f,
                fullCureSeconds: 0.0f,
                isCrystalVacuumImmune: true,
                displayName: "Terracotta Çatı Kiremiti (RoofClayTile ID=129)",
                ingredientsSummary: "3x Kil + 1x Kum + Su -> Kiremit Kalıbı -> Tuğla Fırını (950 °C, 30 sn)",
                processNotes: "%100 su geçirmez, yanmaz ve uzun ömürlü Ekol 3-4 çatı örtüsü."),

            new(
                PrimitiveCraftOutputId.IronHingeAndLockSet,
                CraftStationKind.AnvilForge,
                ArchitecturalSchool.TimberFrame,
                MaterialIdCatalog.Air, 2,
                processingSeconds: 6.0f,
                requiredTempCelsius: 720.0f,
                loadBearingCureSeconds: 0.0f,
                fullCureSeconds: 0.0f,
                isCrystalVacuumImmune: true,
                displayName: "Demir Kenet, Menteşe, Çivi ve Kilit Seti",
                ingredientsSummary: "1-2x Dövme Demir (WroughtIronBar, >= 720 °C) + Örs & Çekiç",
                processNotes: "1x Demir -> 12 Çivi / 2 Menteşe / 4 Taş Keneti; 2x Demir -> Ağır Kilit & Kale Sürgüsü."),

            new(
                PrimitiveCraftOutputId.IronTieRodAndCramp,
                CraftStationKind.AnvilForge,
                ArchitecturalSchool.MonumentalArchDome,
                MaterialIdCatalog.IronTieBeamBlock, 1,
                processingSeconds: 8.0f,
                requiredTempCelsius: 720.0f,
                loadBearingCureSeconds: 0.0f,
                fullCureSeconds: 0.0f,
                isCrystalVacuumImmune: true,
                displayName: "Anıtsal Demir Gergi Çubuğu (IronTieBeamBlock ID=134)",
                ingredientsSummary: "3x Dövme Demir Külçesi (WroughtIronBar) + Örs & Çekiç",
                processNotes: "Ekol 4 kemer ve kubbe yanal itmesini (Lateral Thrust) saf çekmeyle dengeler."),

            new(
                PrimitiveCraftOutputId.LeadedGlassPane,
                CraftStationKind.GlassPotFurnace,
                ArchitecturalSchool.MonumentalArchDome,
                MaterialIdCatalog.LeadedGlassPane, 2,
                processingSeconds: 25.0f,
                requiredTempCelsius: 1150.0f,
                loadBearingCureSeconds: 0.0f,
                fullCureSeconds: 0.0f,
                isCrystalVacuumImmune: true,
                displayName: "Kurşunlu Mimari Pencere Camı (LeadedGlassPane ID=135)",
                ingredientsSummary: "3x Kuru Silis Kumu + 1x Akı/Kireç Tozu + 2x Odun Kömürü (1150 °C, 25 sn)",
                processNotes: "Rüzgâr ve soğuğu %100 keserken gün ışığını %88 geçirir; cevher tozuyla Vitray Cam olur."),

            // --- 9-Ekol 6 İstasyon Genişlemesi (Bıçkı, Harç/Beton Teknesi, Kireç/Tuğla/Çimento Fırını 1450°C, Yel Değirmeni, Taşçı, Çelik Hadde & MaterialId 137..152) ---
            new(
                PrimitiveCraftOutputId.GroovedTimberPost,
                CraftStationKind.SawhorseBench,
                ArchitecturalSchool.LogPostAndFill,
                MaterialIdCatalog.GroovedLogTimber, 2,
                processingSeconds: 2.0f,
                requiredTempCelsius: 0.0f,
                loadBearingCureSeconds: 0.0f,
                fullCureSeconds: 0.0f,
                isCrystalVacuumImmune: true,
                displayName: "Oluklu Dikey Kütük Dikmesi (GroovedLogTimber ID=143)",
                ingredientsSummary: "1x Soyulmuş Kütük + El Testeresi / Keser",
                processNotes: "Bıçkı Sehpasında 2 darbede kanallı dikey dikme açılır; TemporaryWoodBrace ile sabitlenip yatay kütükler oluğa indirilir."),

            new(
                PrimitiveCraftOutputId.TreatedTimberBeamBlock,
                CraftStationKind.SawhorseBench,
                ArchitecturalSchool.TimberFrame,
                MaterialIdCatalog.TreatedTimberBeam, 2,
                processingSeconds: 2.5f,
                requiredTempCelsius: 0.0f,
                loadBearingCureSeconds: 0.0f,
                fullCureSeconds: 0.0f,
                isCrystalVacuumImmune: true,
                displayName: "İşlenmiş Ağır Yapısal Kiriş & Hatıl (TreatedTimberBeam ID=142)",
                ingredientsSummary: "1x Soyulmuş Kütük + El Testeresi",
                processNotes: "Taş/tuğla/kerpiç duvarlarda çekme kuşağı (TimberRingBeam) ve ağır karkas ana kirişi."),

            new(
                PrimitiveCraftOutputId.TimberFormworkBoard,
                CraftStationKind.SawhorseBench,
                ArchitecturalSchool.PlatformWoodFrame,
                MaterialIdCatalog.PlywoodOsbPanel, 2,
                processingSeconds: 2.5f,
                requiredTempCelsius: 0.0f,
                loadBearingCureSeconds: 0.0f,
                fullCureSeconds: 0.0f,
                isCrystalVacuumImmune: true,
                displayName: "Masif Çivili Kalıp Tahtası / Perde Levhası (TimberFormworkBoard)",
                ingredientsSummary: "4x Kalas + Demir Çivi / Lif Bağlayıcı",
                processNotes: "Platform ahşap çerçeveyi yanal rüzgâra karşı Shear Wall diyaframına kilitler ve beton/toprak kalıp yüzeyi oluşturur."),

            new(
                PrimitiveCraftOutputId.WoodenArchCentering,
                CraftStationKind.SawhorseBench,
                ArchitecturalSchool.StoneMasonry,
                MaterialIdCatalog.FormworkTimberBoard, 1,
                processingSeconds: 2.5f,
                requiredTempCelsius: 0.0f,
                loadBearingCureSeconds: 0.0f,
                fullCureSeconds: 0.0f,
                isCrystalVacuumImmune: true,
                displayName: "Ahşap Kemer Kalıbı (WoodenArchCentering — Formwork ID=152)",
                ingredientsSummary: "3x Kalas + 2x Çivi/Donanım + 1x Kazık",
                processNotes: "Kemer taşlarını Kilit Taşı ve harç yük eşiğine (Cure >= 0.45) kadar taşır; [Shift+E] ile %100 iadeyle sökülür."),

            new(
                PrimitiveCraftOutputId.SlidingEarthFormwork,
                CraftStationKind.SawhorseBench,
                ArchitecturalSchool.RammedEarth,
                MaterialIdCatalog.FormworkTimberBoard, 1,
                processingSeconds: 2.5f,
                requiredTempCelsius: 0.0f,
                loadBearingCureSeconds: 0.0f,
                fullCureSeconds: 0.0f,
                isCrystalVacuumImmune: true,
                displayName: "Kayar Toprak Kalıbı (SlidingEarthFormwork — Formwork ID=152)",
                ingredientsSummary: "2x Masif Kalıp Tahtası + 2x Kiriş + 2x Demir Saplama",
                processNotes: "Rammed Earth döküm kalıbı; tokmaklama sonrası 0 sn beklemeden [Shift+E] ile sökülüp bir üst/yan sıraya taşınır."),

            new(
                PrimitiveCraftOutputId.TemporaryWoodBrace,
                CraftStationKind.SawhorseBench,
                ArchitecturalSchool.TimberFrame,
                MaterialIdCatalog.FormworkTimberBoard, 2,
                processingSeconds: 2.0f,
                requiredTempCelsius: 0.0f,
                loadBearingCureSeconds: 0.0f,
                fullCureSeconds: 0.0f,
                isCrystalVacuumImmune: true,
                displayName: "Geçici 45° Kurulum Payandası (TemporaryWoodBrace)",
                ingredientsSummary: "2x Kalas + 2x Kazık + 1x Lif",
                processNotes: "2B karkas çerçeveleri ve dikmeleri üst kuşak/OSB kilitlenene kadar tutar; [Shift+E] ile %100 geri alınır."),

            new(
                PrimitiveCraftOutputId.FormworkTimberBoard,
                CraftStationKind.SawhorseBench,
                ArchitecturalSchool.ReinforcedConcreteAndSteel,
                MaterialIdCatalog.FormworkTimberBoard, 4,
                processingSeconds: 2.0f,
                requiredTempCelsius: 0.0f,
                loadBearingCureSeconds: 0.0f,
                fullCureSeconds: 0.0f,
                isCrystalVacuumImmune: true,
                displayName: "Kalıp ve Kemer İskelesi Tahtası (FormworkTimberBoard ID=152)",
                ingredientsSummary: "2x Kalas + Testere",
                processNotes: "Betonarme kolon/tabliye kalıbı ve kemer iskelesi tahtası."),

            new(
                PrimitiveCraftOutputId.CobMudBall,
                CraftStationKind.MortarSlakingTrough,
                ArchitecturalSchool.AdobeAndCob,
                MaterialIdCatalog.CobMudBrick, 6,
                processingSeconds: 3.0f,
                requiredTempCelsius: 20.0f,
                loadBearingCureSeconds: MortarConstants.CobLoadBearingSeconds,
                fullCureSeconds: MortarConstants.CobFullCureSeconds,
                isCrystalVacuumImmune: true,
                displayName: "Samanlı Cob Çamur Topu (CobMudBrick ID=138)",
                ingredientsSummary: "2x Kil + 1x Kum + 2x Saman/Tahıl + Su",
                processNotes: "Kalıpsız kavisli Cob duvar örme harcı (katman başına <= 45 cm, 90s yük taşıma / 180s tam kuruma)."),

            new(
                PrimitiveCraftOutputId.RammedEarthMixBucket,
                CraftStationKind.MortarSlakingTrough,
                ArchitecturalSchool.RammedEarth,
                MaterialIdCatalog.RammedEarthCompacted, 4,
                processingSeconds: 3.0f,
                requiredTempCelsius: 20.0f,
                loadBearingCureSeconds: MortarConstants.RammedEarthLoadBearingSeconds,
                fullCureSeconds: MortarConstants.RammedEarthFullCureSeconds,
                isCrystalVacuumImmune: true,
                displayName: "Sıkıştırılmış Toprak Karışımı (RammedEarthCompacted ID=139)",
                ingredientsSummary: "2x Kum + 1x Çakıl/Agrega + 1x Kil + Nemli Su",
                processNotes: "SlidingEarthFormwork içine 15 cm tabakalarla dökülüp ToolEarthTamper ile %50 sıkıştırılır (tokmak sonrası 0 sn kalıp sökümü!)."),

            new(
                PrimitiveCraftOutputId.DriedRammedEarthBlock,
                CraftStationKind.MortarSlakingTrough,
                ArchitecturalSchool.RammedEarth,
                MaterialIdCatalog.DriedRammedEarth, 4,
                processingSeconds: 4.0f,
                requiredTempCelsius: 24.0f,
                loadBearingCureSeconds: MortarConstants.RammedEarthLoadBearingSeconds,
                fullCureSeconds: MortarConstants.RammedEarthFullCureSeconds,
                isCrystalVacuumImmune: true,
                displayName: "Tam Kurumuş Sıkıştırılmış Toprak (DriedRammedEarth ID=140)",
                ingredientsSummary: "Tokmaklanmış Rammed Earth (240 sn tam kuruma)",
                processNotes: "Tam kuruduğunda kaya sertliğinde katmanlı monolitik toprak duvara dönüşür."),

            new(
                PrimitiveCraftOutputId.LimeWashPlasterMix,
                CraftStationKind.MortarSlakingTrough,
                ArchitecturalSchool.StoneMasonry,
                MaterialIdCatalog.LimeWashPlaster, 6,
                processingSeconds: 3.0f,
                requiredTempCelsius: 20.0f,
                loadBearingCureSeconds: MortarConstants.ClayLoadBearingSeconds,
                fullCureSeconds: MortarConstants.ClayFullCureSeconds,
                isCrystalVacuumImmune: true,
                displayName: "Kireç Badana & Koruyucu Mineral Sıva (LimeWashPlaster ID=144)",
                ingredientsSummary: "2x Sönmüş Kireç + 1x İnce Kum + Su",
                processNotes: "Kerpiç, Cob, taş ve tuğla cepheleri yağmur aşınmasına karşı koruyan nefes alır mineral sıva."),

            new(
                PrimitiveCraftOutputId.HorasanMortarMix,
                CraftStationKind.MortarSlakingTrough,
                ArchitecturalSchool.MonumentalArchDome,
                MaterialIdCatalog.LimeMortarStoneWall, 8,
                processingSeconds: 4.0f,
                requiredTempCelsius: 20.0f,
                loadBearingCureSeconds: MortarConstants.HorasanLoadBearingSeconds,
                fullCureSeconds: MortarConstants.HorasanFullCureSeconds,
                isCrystalVacuumImmune: true,
                displayName: "Horasan Harcı (Puzolanik Su Geçirmez Harç — 180s/450s Kür)",
                ingredientsSummary: "1x Sönmüş Kireç + 2x Kum + 2x Pişmiş Tuğla Tozu + Su",
                processNotes: "Suya ve yağmura %100 dayanıklı anıtsal kemer, kubbe ve radye temel harcı (180 sn yük eşiği / 450 sn tam kür)."),

            new(
                PrimitiveCraftOutputId.StrawChinkingBundle,
                CraftStationKind.MortarSlakingTrough,
                ArchitecturalSchool.LogPostAndFill,
                MaterialIdCatalog.StrawChinkingBundle, 6,
                processingSeconds: 2.5f,
                requiredTempCelsius: 20.0f,
                loadBearingCureSeconds: MortarConstants.ClayLoadBearingSeconds,
                fullCureSeconds: MortarConstants.ClayFullCureSeconds,
                isCrystalVacuumImmune: true,
                displayName: "Samanlı ve Lifli Kütük Derz Dolgusu (StrawChinkingBundle ID=150)",
                ingredientsSummary: "2x Saman/Lif + 1x Kil + 1x Kireç Macunu",
                processNotes: "Dikmeli-kanallı ve kertikli kütük duvarlarda rüzgâr sızdırmazlığını (Seal >= 0.70) mühürler."),

            new(
                PrimitiveCraftOutputId.EnglishBondBrickMasonry,
                CraftStationKind.LimeAndBrickKiln,
                ArchitecturalSchool.BrickMasonry,
                MaterialIdCatalog.EnglishBondBrickMasonry, 6,
                processingSeconds: 30.0f,
                requiredTempCelsius: 950.0f,
                loadBearingCureSeconds: MortarConstants.LimeLoadBearingSeconds,
                fullCureSeconds: MortarConstants.LimeFullCureSeconds,
                isCrystalVacuumImmune: true,
                displayName: "İngiliz Bağı Taşıyıcı Pişmiş Tuğla (EnglishBondBrickMasonry ID=137)",
                ingredientsSummary: "4x Kil + 1x Kum -> Tuğla Fırını (950 °C, 30 sn) + Kireç Harcı",
                processNotes: "Bir sıra boyuna, bir sıra enine kilitlenen çok katlı taşıyıcı tuğla duvar bloğu."),

            new(
                PrimitiveCraftOutputId.CementClinkerNodule,
                CraftStationKind.LimeAndBrickKiln,
                ArchitecturalSchool.ReinforcedConcreteAndSteel,
                MaterialIdCatalog.Air, 4,
                processingSeconds: 45.0f,
                requiredTempCelsius: 1450.0f,
                loadBearingCureSeconds: 0.0f,
                fullCureSeconds: 0.0f,
                isCrystalVacuumImmune: true,
                displayName: "Portland Çimento Klinkeri (1450 °C Sinterlenmiş Klinker)",
                ingredientsSummary: "4x Kireçtaşı + 2x Kil + 1x Demir Cürufu + Odun Kömürü (Körük ile 1450 °C, 45 sn)",
                processNotes: "Kireç/Çimento Fırınında körükle 1450 °C'de sinterlenir; ardından Yel Değirmeninde öğütülerek Portland Çimentosu olur."),

            new(
                PrimitiveCraftOutputId.PortlandCementBag,
                CraftStationKind.Windmill,
                ArchitecturalSchool.ReinforcedConcreteAndSteel,
                MaterialIdCatalog.Air, 4,
                processingSeconds: 12.0f,
                requiredTempCelsius: 0.0f,
                loadBearingCureSeconds: 0.0f,
                fullCureSeconds: 0.0f,
                isCrystalVacuumImmune: true,
                displayName: "Portland Çimento Torbası (Yel Değirmeni Klinker Öğütme)",
                ingredientsSummary: "4x Çimento Klinkeri -> Betz Yel Değirmeni Öğütme",
                processNotes: "1450 °C klinker nodülleri Yel Değirmeni taşında ince Portland Çimentosu tozuna öğütülür."),

            new(
                PrimitiveCraftOutputId.FreshConcreteBucket,
                CraftStationKind.ConcreteMixingTrough,
                ArchitecturalSchool.ReinforcedConcreteAndSteel,
                MaterialIdCatalog.WetPortlandConcrete, 2,
                processingSeconds: 5.0f,
                requiredTempCelsius: 20.0f,
                loadBearingCureSeconds: MortarConstants.ConcreteSlabShoringStripSeconds,
                fullCureSeconds: MortarConstants.ConcreteSlabShoringFullCureSeconds,
                isCrystalVacuumImmune: true,
                displayName: "Yapısal Portland Betonu Kovası (C25/30, 1:2:3, w/c 0.48, ID=107)",
                ingredientsSummary: "1x Portland Çimento Torbası + 2x Kum + 3x Kırmataş Agrega + Su -> Beton Teknesi",
                processNotes: "Kolon yan kalıbı 90s'de, kiriş/tabliye dikmeleri (TimberWedgeShoringProp) 300s (%75 kür) sonunda güvenle sökülür; pot-life 15 dk (900 sn)."),

            new(
                PrimitiveCraftOutputId.CuredReinforcedConcreteBlock,
                CraftStationKind.MortarSlakingTrough,
                ArchitecturalSchool.ReinforcedConcreteAndSteel,
                MaterialIdCatalog.CuredReinforcedConcrete, 4,
                processingSeconds: 5.0f,
                requiredTempCelsius: 20.0f,
                loadBearingCureSeconds: MortarConstants.ConcreteSlabShoringStripSeconds,
                fullCureSeconds: MortarConstants.ConcreteSlabShoringFullCureSeconds,
                isCrystalVacuumImmune: true,
                displayName: "Kürlenmiş Donatılı Betonarme (CuredReinforcedConcrete ID=147)",
                ingredientsSummary: "İnşaat Demiri Kafesi + Taze Beton + Vibratör Şişleme (300s / 600s kür)",
                processNotes: "Çekme yükünü çelik donatının, basınç yükünü betonun taşıdığı yüksek katlı monolitik betonarme eleman."),

            new(
                PrimitiveCraftOutputId.CrushedLimeAggregate,
                CraftStationKind.MasonsChiselTable,
                ArchitecturalSchool.StoneMasonry,
                MaterialIdCatalog.CrushedLimeAggregate, 6,
                processingSeconds: 2.5f,
                requiredTempCelsius: 0.0f,
                loadBearingCureSeconds: 0.0f,
                fullCureSeconds: 0.0f,
                isCrystalVacuumImmune: true,
                displayName: "Kırma Kireçtaşı & Çakıl Beton Agregası (CrushedLimeAggregate ID=151)",
                ingredientsSummary: "2x Kireçtaşı / Kırma Taş + Taşçı Çekici",
                processNotes: "Temel hendeği drenaj blokajı, Rammed Earth karışımı ve Portland betonu iri agregası."),

            new(
                PrimitiveCraftOutputId.FloorJoistIronStrap,
                CraftStationKind.AnvilForge,
                ArchitecturalSchool.BrickMasonry,
                MaterialIdCatalog.IronTieBeamBlock, 4,
                processingSeconds: 5.0f,
                requiredTempCelsius: 720.0f,
                loadBearingCureSeconds: 0.0f,
                fullCureSeconds: 0.0f,
                isCrystalVacuumImmune: true,
                displayName: "Döşeme Gergi Şeridi & Duvar Bağı (FloorJoistIronStrap)",
                ingredientsSummary: "1x Dövme Demir Külçesi (>= 720 °C) + Örs & Çekiç",
                processNotes: "Çok katlı taş/tuğla binalarda döşeme kirişlerini dış duvara kilitleyerek duvarların dışa açılmasını önler."),

            new(
                PrimitiveCraftOutputId.SteelRebarBundle,
                CraftStationKind.SteelRebarBench,
                ArchitecturalSchool.ReinforcedConcreteAndSteel,
                MaterialIdCatalog.SteelRebarMesh, 4,
                processingSeconds: 2.5f,
                requiredTempCelsius: 0.0f,
                loadBearingCureSeconds: 0.0f,
                fullCureSeconds: 0.0f,
                isCrystalVacuumImmune: true,
                displayName: "İnşaat Demiri, L-Filiz & Etriye Paketi (SteelRebarMesh ID=145)",
                ingredientsSummary: "2x Çelik Külçe -> Çelik Hadde & Donatı Tezgâhı (2 darbe)",
                processNotes: "Betonarme temel hasırı, L-kolon filizi, etriyeli kolon kafesi ve döşeme çift sıra donatısı."),

            new(
                PrimitiveCraftOutputId.TimberWedgeShoringProp,
                CraftStationKind.SteelRebarBench,
                ArchitecturalSchool.ReinforcedConcreteAndSteel,
                MaterialIdCatalog.FormworkTimberBoard, 2,
                processingSeconds: 2.5f,
                requiredTempCelsius: 0.0f,
                loadBearingCureSeconds: 0.0f,
                fullCureSeconds: 0.0f,
                isCrystalVacuumImmune: true,
                displayName: "Kamalı Ahşap Dikme + Tabliye Kalıbı (TimberWedgeShoringProp)",
                ingredientsSummary: "2x Çelik Külçe + 2x Kalıp Tahtası -> Çelik Hadde Tezgâhı",
                processNotes: "Betonarme tabliye dökümünün zorunlu alt dikme ormanı; %75 kür (300s) dolmadan sökülürse tavan çöker!"),

            new(
                PrimitiveCraftOutputId.SteelAnchorBoltSet,
                CraftStationKind.SteelRebarBench,
                ArchitecturalSchool.ReinforcedConcreteAndSteel,
                MaterialIdCatalog.StructuralSteelHBeam, 2,
                processingSeconds: 2.0f,
                requiredTempCelsius: 0.0f,
                loadBearingCureSeconds: 0.0f,
                fullCureSeconds: 0.0f,
                isCrystalVacuumImmune: true,
                displayName: "Çelik Ankraj Bulon Seti (SteelAnchorBoltSet)",
                ingredientsSummary: "1x Çelik Külçe -> Çelik Hadde Tezgâhı",
                processNotes: "Betonarme temele H-profil çelik kolonları sabitleyen şablonlu ankraj bulon ve somun takımı."),

            new(
                PrimitiveCraftOutputId.SteelHBeamColumn,
                CraftStationKind.SteelRebarBench,
                ArchitecturalSchool.ReinforcedConcreteAndSteel,
                MaterialIdCatalog.StructuralSteelHBeam, 2,
                processingSeconds: 3.0f,
                requiredTempCelsius: 0.0f,
                loadBearingCureSeconds: 0.0f,
                fullCureSeconds: 0.0f,
                isCrystalVacuumImmune: true,
                displayName: "H/I Profil Çelik Kolon & Kiriş (StructuralSteelHBeam ID=148)",
                ingredientsSummary: "3x Çelik Külçe -> Çelik Hadde Tezgâhı",
                processNotes: "Yüksek açıklıklı çok katlı çelik karkas taşıyıcı profili (Vinç 14 m ve Tork Anahtarı uyumlu)."),

            new(
                PrimitiveCraftOutputId.SteelGuyWireBrace,
                CraftStationKind.SteelRebarBench,
                ArchitecturalSchool.ReinforcedConcreteAndSteel,
                MaterialIdCatalog.StructuralSteelHBeam, 2,
                processingSeconds: 2.0f,
                requiredTempCelsius: 0.0f,
                loadBearingCureSeconds: 0.0f,
                fullCureSeconds: 0.0f,
                isCrystalVacuumImmune: true,
                displayName: "Geçici Çelik Halat Gergisi (SteelGuyWireBrace)",
                ingredientsSummary: "1x Çelik Külçe + Gerdirme -> Çelik Hadde Tezgâhı",
                processNotes: "Tek dikilen çelik kolonları X-Çapraz takılana kadar rüzgâra karşı tutar; [Shift+E] ile %100 geri alınır."),

            new(
                PrimitiveCraftOutputId.SteelXBraceAndDeck,
                CraftStationKind.SteelRebarBench,
                ArchitecturalSchool.ReinforcedConcreteAndSteel,
                MaterialIdCatalog.CorrugatedSteelDeck, 2,
                processingSeconds: 3.0f,
                requiredTempCelsius: 0.0f,
                loadBearingCureSeconds: 0.0f,
                fullCureSeconds: 0.0f,
                isCrystalVacuumImmune: true,
                displayName: "Çelik X-Çapraz & Trapez Sac Tabliye (CorrugatedSteelDeck ID=149)",
                ingredientsSummary: "2x Çelik Külçe -> Çelik Hadde Tezgâhı",
                processNotes: "Kalıcı çelik rüzgâr çaprazı ve altında dikme ormanı gerektirmeyen oluklu trapez çelik döşeme sacı."),

            new(
                PrimitiveCraftOutputId.IronTampingRod,
                CraftStationKind.SteelRebarBench,
                ArchitecturalSchool.ReinforcedConcreteAndSteel,
                MaterialIdCatalog.Air, 1,
                processingSeconds: 2.5f,
                requiredTempCelsius: 0.0f,
                loadBearingCureSeconds: 0.0f,
                fullCureSeconds: 0.0f,
                isCrystalVacuumImmune: true,
                displayName: "Demir Beton Şişi (IronTampingRod)",
                ingredientsSummary: "1x Çelik + 1x Dövme Demir -> Çelik Hadde Tezgâhı",
                processNotes: "Taze dökülen betonun hava boşluklarını gidererek mukavemeti %100'e çıkarır."),

            new(
                PrimitiveCraftOutputId.BlacksmithBoxSpannerAndDriftPin,
                CraftStationKind.SteelRebarBench,
                ArchitecturalSchool.ReinforcedConcreteAndSteel,
                MaterialIdCatalog.Air, 1,
                processingSeconds: 2.5f,
                requiredTempCelsius: 0.0f,
                loadBearingCureSeconds: 0.0f,
                fullCureSeconds: 0.0f,
                isCrystalVacuumImmune: true,
                displayName: "Demirci Lokma Anahtarı & Kama Pimi (BlacksmithBoxSpannerAndDriftPin)",
                ingredientsSummary: "1x Çelik + 1x Demir Donanım -> Çelik Hadde Tezgâhı",
                processNotes: "Çelik kolon ve kiriş bulonlarını Snug-Tight ön montajdan Tam Tork rijit kilide geçirir."),

            // --- Faz R3 Beton Kimya Zinciri, El Değirmeni, Puzolan, Kırmataş, 4 Beton Karışımı & 3 Sıkıştırma Aleti ---
            new(
                PrimitiveCraftOutputId.PortlandCementBag,
                CraftStationKind.HandQuernStone,
                ArchitecturalSchool.ReinforcedConcreteAndSteel,
                MaterialIdCatalog.Air, 2,
                processingSeconds: 18.0f,
                requiredTempCelsius: 0.0f,
                loadBearingCureSeconds: 0.0f,
                fullCureSeconds: 0.0f,
                isCrystalVacuumImmune: true,
                displayName: "Portland Çimento Torbası (Taş El Değirmeni Öğütme)",
                ingredientsSummary: "2x Çimento Klinkeri (1450 °C) -> Taş El Değirmeni (HandQuernStone)",
                processNotes: "Erken aşama manuel klinker öğütmesi; yüksek stamina tüketir, Yel Değirmeni seri öğütmenin öncülüdür."),

            new(
                PrimitiveCraftOutputId.CrushedGravelAggregate,
                CraftStationKind.MasonsChiselTable,
                ArchitecturalSchool.ReinforcedConcreteAndSteel,
                MaterialIdCatalog.CrushedLimeAggregate, 4,
                processingSeconds: 2.5f,
                requiredTempCelsius: 0.0f,
                loadBearingCureSeconds: 0.0f,
                fullCureSeconds: 0.0f,
                isCrystalVacuumImmune: true,
                displayName: "Köşeli Kırmataş Beton Agregası (CrushedGravelAggregate ID=125)",
                ingredientsSummary: "2x Ham Kaya / Kireçtaşı -> Taşçı Tezgâhı veya Mekanik Kırıcı",
                processNotes: "4 beton karışımının ana iskelet agregası; dere çakılından yüksek kenetlenme mukavemeti sağlar."),

            new(
                PrimitiveCraftOutputId.PozzolanaVolcanicAsh,
                CraftStationKind.HandQuernStone,
                ArchitecturalSchool.MonumentalArchDome,
                MaterialIdCatalog.Air, 4,
                processingSeconds: 5.0f,
                requiredTempCelsius: 0.0f,
                loadBearingCureSeconds: 0.0f,
                fullCureSeconds: 0.0f,
                isCrystalVacuumImmune: true,
                displayName: "Puzolanik Volkanik Kül & Tuğla Tozu (PozzolanaVolcanicAsh ID=124)",
                ingredientsSummary: "2x Pişmiş Kırmızı Tuğla / Bazalt Cürufu -> Taş El Değirmeni / Yel Değirmeni",
                processNotes: "Sönmemiş/sönmüş kireçle su altında C-S-H bağı kuran Roma/Horasan ve Hidrolik Rezonans puzolanı."),

            new(
                PrimitiveCraftOutputId.GrobetonLevelingBucket,
                CraftStationKind.ConcreteMixingTrough,
                ArchitecturalSchool.ReinforcedConcreteAndSteel,
                MaterialIdCatalog.WetPortlandConcrete, 2,
                processingSeconds: 4.0f,
                requiredTempCelsius: 20.0f,
                loadBearingCureSeconds: 180.0f,
                fullCureSeconds: 420.0f,
                isCrystalVacuumImmune: true,
                displayName: "Grobeton Tesviye Kovası (1:3:5, w/c 0.65, ID=127)",
                ingredientsSummary: "1x Kireç/Çimento + 3x Kum + 5x Kırmataş + Su -> Beton Teknesi",
                processNotes: "Yalnızca kazılı temel hendeği tabanına tesviye yatağı olarak dökülür; pot-life 18 dk (1080 sn)."),

            new(
                PrimitiveCraftOutputId.RomanPozzolanaConcreteBucket,
                CraftStationKind.ConcreteMixingTrough,
                ArchitecturalSchool.MonumentalArchDome,
                MaterialIdCatalog.WetPortlandConcrete, 2,
                processingSeconds: 4.5f,
                requiredTempCelsius: 35.0f,
                loadBearingCureSeconds: MortarConstants.HorasanLoadBearingSeconds,
                fullCureSeconds: MortarConstants.HorasanFullCureSeconds,
                isCrystalVacuumImmune: true,
                displayName: "Roma / Horasan Puzolanik Beton Kovası (Su Altı %100 Kür, ID=128)",
                ingredientsSummary: "1x Sönmemiş Kireç + 2x Puzolana + 2x Kırmataş + Su -> Beton Teknesi",
                processNotes: "Su altında yıkanmadan %100 priz alır (Opus Caementicium); pot-life 16 dk (960 sn)."),

            new(
                PrimitiveCraftOutputId.HydraulicResonanceConcreteBucket,
                CraftStationKind.ConcreteMixingTrough,
                ArchitecturalSchool.ReinforcedConcreteAndSteel,
                MaterialIdCatalog.WetPortlandConcrete, 2,
                processingSeconds: 5.5f,
                requiredTempCelsius: 20.0f,
                loadBearingCureSeconds: 240.0f,
                fullCureSeconds: 480.0f,
                isCrystalVacuumImmune: true,
                displayName: "Hidrolik Don-Dirençli Rezonans Betonu Kovası (C40+, w/c 0.40, ID=129)",
                ingredientsSummary: "1x Portland Çimento + 2x Puzolana + 3x Kırmataş + 1x Rezonans Kristali + Su",
                processNotes: "<= -10 °C soğuk biyomlarda donmaz (%0 mukavemet kaybı), 3-4+ katlı kule betonu; pot-life 12 dk (720 sn)."),

            new(
                PrimitiveCraftOutputId.WoodenFormworkMallet,
                CraftStationKind.SawhorseBench,
                ArchitecturalSchool.ReinforcedConcreteAndSteel,
                MaterialIdCatalog.Air, 1,
                processingSeconds: 2.0f,
                requiredTempCelsius: 0.0f,
                loadBearingCureSeconds: 0.0f,
                fullCureSeconds: 0.0f,
                isCrystalVacuumImmune: true,
                displayName: "Ahşap Kalıp Tokmağı (WoodenFormworkMallet ID=119)",
                ingredientsSummary: "1x Ağır Ahşap Kiriş + 1x Sap + 1x Deri Sargı -> Bıçkı Sehpası",
                processNotes: "Kalıp dış yüzeyine vurarak tiksotropik hava boşluğu giderir ve kür sonrası kalıbı %100 hasarsız söker."),

            new(
                PrimitiveCraftOutputId.ResonanceCompactionStaff,
                CraftStationKind.AnvilForge,
                ArchitecturalSchool.ReinforcedConcreteAndSteel,
                MaterialIdCatalog.Air, 1,
                processingSeconds: 6.0f,
                requiredTempCelsius: 720.0f,
                loadBearingCureSeconds: 0.0f,
                fullCureSeconds: 0.0f,
                isCrystalVacuumImmune: true,
                displayName: "Arkan Rezonans Sıkıştırma Asası (ResonanceCompactionStaff ID=120)",
                ingredientsSummary: "1x Rezonans Kristali + 1x Çelik + 1x Bakır Bilezik -> Örs (720 °C)",
                processNotes: "Akustik rezonans darbesiyle taze betonda hava boşluğunu <= %1.5 seviyesine indirir.")
        };

        /// <summary>
        /// Faz R3 (AK-12, AK-13, AK-18): CanonicalInventoryItemIds (InventoryItemKind) tabanli tam beton kimya ve alet zinciri.
        /// </summary>
        private static readonly ConcreteChemistryItemRecipe[] CachedConcreteChemistryChainRecipes =
        {
            // 1) LimestoneChunk (69) @ 900 °C -> QuicklimePowder (70)
            new(
                PrimitiveCraftOutputId.QuicklimePowder,
                CanonicalInventoryItemIds.QuicklimePowder, 4,
                CraftStationKind.LimeAndBrickKiln, CanonicalInventoryItemIds.PlaceableStoneKiln,
                ConcreteMixKind.None,
                CanonicalInventoryItemIds.LimestoneChunk, 6,
                CanonicalInventoryItemIds.CharcoalChunk, 4,
                CanonicalInventoryItemIds.Empty, 0,
                CanonicalInventoryItemIds.Empty, 0,
                requiredTempCelsius: 900.0f,
                processingSeconds: 35.0f,
                displayName: "Sönmemiş Kireç Tozu (900 °C Kalsinasyon)"),

            // 2) QuicklimePowder (70) + Su (24) -> SlakedLimePaste (71)
            new(
                PrimitiveCraftOutputId.SlakedLimePaste,
                CanonicalInventoryItemIds.SlakedLimePaste, 4,
                CraftStationKind.MortarSlakingTrough, CanonicalInventoryItemIds.MortarSlakingTrough,
                ConcreteMixKind.None,
                CanonicalInventoryItemIds.QuicklimePowder, 4,
                CanonicalInventoryItemIds.ToolFluidBucket, 1,
                CanonicalInventoryItemIds.Empty, 0,
                CanonicalInventoryItemIds.Empty, 0,
                requiredTempCelsius: 85.0f,
                processingSeconds: 6.0f,
                displayName: "Sönmüş Kireç Macunu (Ekzotermik Buharlı Söndürme)"),

            // 3) LimestoneChunk (69) + ClayLump (33) + SlagShard (48) @ 1450 °C -> CementClinkerNodule (126)
            new(
                PrimitiveCraftOutputId.CementClinkerNodule,
                CanonicalInventoryItemIds.CementClinkerNodule, 4,
                CraftStationKind.LimeAndBrickKiln, CanonicalInventoryItemIds.PlaceableStoneKiln,
                ConcreteMixKind.None,
                CanonicalInventoryItemIds.LimestoneChunk, 4,
                CanonicalInventoryItemIds.ClayLump, 2,
                CanonicalInventoryItemIds.SlagShard, 1,
                CanonicalInventoryItemIds.CharcoalChunk, 4,
                requiredTempCelsius: 1450.0f,
                processingSeconds: 45.0f,
                displayName: "Portland Çimento Klinkeri (1450 °C Sinterleme)"),

            // 4a) CementClinkerNodule (126) -> HandQuernStone (135) -> PortlandCementBag (106)
            new(
                PrimitiveCraftOutputId.PortlandCementBag,
                CanonicalInventoryItemIds.PortlandCementBag, 2,
                CraftStationKind.HandQuernStone, CanonicalInventoryItemIds.HandQuernStone,
                ConcreteMixKind.None,
                CanonicalInventoryItemIds.CementClinkerNodule, 2,
                CanonicalInventoryItemIds.Empty, 0,
                CanonicalInventoryItemIds.Empty, 0,
                CanonicalInventoryItemIds.Empty, 0,
                requiredTempCelsius: 0.0f,
                processingSeconds: 18.0f,
                displayName: "Portland Çimento Torbası (Taş El Değirmeni)"),

            // 4b) CementClinkerNodule (126) -> Windmill -> PortlandCementBag (106)
            new(
                PrimitiveCraftOutputId.PortlandCementBag,
                CanonicalInventoryItemIds.PortlandCementBag, 4,
                CraftStationKind.Windmill, CanonicalInventoryItemIds.WindmillSailPanel,
                ConcreteMixKind.None,
                CanonicalInventoryItemIds.CementClinkerNodule, 4,
                CanonicalInventoryItemIds.Empty, 0,
                CanonicalInventoryItemIds.Empty, 0,
                CanonicalInventoryItemIds.Empty, 0,
                requiredTempCelsius: 0.0f,
                processingSeconds: 12.0f,
                displayName: "Portland Çimento Torbası (Yel Değirmeni Seri Öğütme)"),

            // 5) RoughStoneChunk (9) -> CrushedGravelAggregate (125)
            new(
                PrimitiveCraftOutputId.CrushedGravelAggregate,
                CanonicalInventoryItemIds.CrushedGravelAggregate, 4,
                CraftStationKind.MasonsChiselTable, CanonicalInventoryItemIds.ToolMasonChisel,
                ConcreteMixKind.None,
                CanonicalInventoryItemIds.RoughStoneChunk, 2,
                CanonicalInventoryItemIds.Empty, 0,
                CanonicalInventoryItemIds.Empty, 0,
                CanonicalInventoryItemIds.Empty, 0,
                requiredTempCelsius: 0.0f,
                processingSeconds: 2.5f,
                displayName: "Kırmataş Beton Agregası"),

            // 6) FiredBrick (74) -> HandQuernStone (135) -> PozzolanaVolcanicAsh (124)
            new(
                PrimitiveCraftOutputId.PozzolanaVolcanicAsh,
                CanonicalInventoryItemIds.PozzolanaVolcanicAsh, 4,
                CraftStationKind.HandQuernStone, CanonicalInventoryItemIds.HandQuernStone,
                ConcreteMixKind.None,
                CanonicalInventoryItemIds.FiredBrick, 2,
                CanonicalInventoryItemIds.Empty, 0,
                CanonicalInventoryItemIds.Empty, 0,
                CanonicalInventoryItemIds.Empty, 0,
                requiredTempCelsius: 0.0f,
                processingSeconds: 5.0f,
                displayName: "Puzolanik Volkanik Kül & Tuğla Tozu"),

            // 7) Mix 1: GrobetonLevelingBucket (127)
            new(
                PrimitiveCraftOutputId.GrobetonLevelingBucket,
                CanonicalInventoryItemIds.GrobetonLevelingBucket, 1,
                CraftStationKind.ConcreteMixingTrough, CanonicalInventoryItemIds.ConcreteMixingTrough,
                ConcreteMixKind.Grobeton,
                CanonicalInventoryItemIds.SlakedLimePaste, 1,
                CanonicalInventoryItemIds.SandPile, 3,
                CanonicalInventoryItemIds.CrushedGravelAggregate, 5,
                CanonicalInventoryItemIds.ToolFluidBucket, 1,
                requiredTempCelsius: 20.0f,
                processingSeconds: 4.0f,
                displayName: "Grobeton Tesviye Kovası (1:3:5, w/c 0.65)"),

            // 8) Mix 2: RomanPozzolanaConcreteBucket (128)
            new(
                PrimitiveCraftOutputId.RomanPozzolanaConcreteBucket,
                CanonicalInventoryItemIds.RomanPozzolanaConcreteBucket, 1,
                CraftStationKind.ConcreteMixingTrough, CanonicalInventoryItemIds.ConcreteMixingTrough,
                ConcreteMixKind.RomanPozzolana,
                CanonicalInventoryItemIds.QuicklimePowder, 1,
                CanonicalInventoryItemIds.PozzolanaVolcanicAsh, 2,
                CanonicalInventoryItemIds.CrushedGravelAggregate, 2,
                CanonicalInventoryItemIds.ToolFluidBucket, 1,
                requiredTempCelsius: 35.0f,
                processingSeconds: 4.5f,
                displayName: "Roma / Horasan Puzolanik Beton Kovası (w/c 0.50, Su Altı Kür)"),

            // 9) Mix 3: FreshConcreteBucket (107 — Structural C25/30)
            new(
                PrimitiveCraftOutputId.FreshConcreteBucket,
                CanonicalInventoryItemIds.FreshConcreteBucket, 1,
                CraftStationKind.ConcreteMixingTrough, CanonicalInventoryItemIds.ConcreteMixingTrough,
                ConcreteMixKind.StructuralC25,
                CanonicalInventoryItemIds.PortlandCementBag, 1,
                CanonicalInventoryItemIds.SandPile, 2,
                CanonicalInventoryItemIds.CrushedGravelAggregate, 3,
                CanonicalInventoryItemIds.ToolFluidBucket, 1,
                requiredTempCelsius: 20.0f,
                processingSeconds: 5.0f,
                displayName: "Yapısal Portland Betonu Kovası (C25/30, 1:2:3, w/c 0.48)"),

            // 10) Mix 4: HydraulicResonanceConcreteBucket (129 — C40+ Freeze Immune)
            new(
                PrimitiveCraftOutputId.HydraulicResonanceConcreteBucket,
                CanonicalInventoryItemIds.HydraulicResonanceConcreteBucket, 1,
                CraftStationKind.ConcreteMixingTrough, CanonicalInventoryItemIds.ConcreteMixingTrough,
                ConcreteMixKind.HydraulicResonanceC40,
                CanonicalInventoryItemIds.PortlandCementBag, 1,
                CanonicalInventoryItemIds.PozzolanaVolcanicAsh, 2,
                CanonicalInventoryItemIds.CrushedGravelAggregate, 3,
                CanonicalInventoryItemIds.ResonanceCrystal, 1,
                requiredTempCelsius: 20.0f,
                processingSeconds: 5.5f,
                displayName: "Hidrolik Don-Dirençli Rezonans Betonu Kovası (C40+, w/c 0.40)"),

            // 11) Compaction Tool 1: IronTampingRod (114)
            new(
                PrimitiveCraftOutputId.IronTampingRod,
                CanonicalInventoryItemIds.IronTampingRod, 1,
                CraftStationKind.SteelRebarBench, CanonicalInventoryItemIds.WroughtIronBar,
                ConcreteMixKind.None,
                CanonicalInventoryItemIds.MetalIngot, 1,
                CanonicalInventoryItemIds.WroughtIronBar, 1,
                CanonicalInventoryItemIds.PlantFiber, 2,
                CanonicalInventoryItemIds.Empty, 0,
                requiredTempCelsius: 0.0f,
                processingSeconds: 2.5f,
                displayName: "Demir Beton Şişleme Çubuğu (IronTampingRod)"),

            // 12) Compaction Tool 2: WoodenFormworkMallet (119)
            new(
                PrimitiveCraftOutputId.WoodenFormworkMallet,
                CanonicalInventoryItemIds.WoodenFormworkMallet, 1,
                CraftStationKind.SawhorseBench, CanonicalInventoryItemIds.ToolHandSaw,
                ConcreteMixKind.None,
                CanonicalInventoryItemIds.TimberBeam, 1,
                CanonicalInventoryItemIds.Stick, 1,
                CanonicalInventoryItemIds.RawHide, 1,
                CanonicalInventoryItemIds.Empty, 0,
                requiredTempCelsius: 0.0f,
                processingSeconds: 2.0f,
                displayName: "Ahşap Kalıp Tokmağı (WoodenFormworkMallet)"),

            // 13) Compaction Tool 3: ResonanceCompactionStaff (120)
            new(
                PrimitiveCraftOutputId.ResonanceCompactionStaff,
                CanonicalInventoryItemIds.ResonanceCompactionStaff, 1,
                CraftStationKind.AnvilForge, CanonicalInventoryItemIds.ToolStoneHammer,
                ConcreteMixKind.None,
                CanonicalInventoryItemIds.ResonanceCrystal, 1,
                CanonicalInventoryItemIds.MetalIngot, 1,
                CanonicalInventoryItemIds.WroughtIronBar, 1,
                CanonicalInventoryItemIds.Empty, 0,
                requiredTempCelsius: 720.0f,
                processingSeconds: 6.0f,
                displayName: "Arkan Rezonans Sıkıştırma Asası (ResonanceCompactionStaff)")
        };

        /// <summary>
        /// Dalga Q3 (QA-AK-11): 12 Faz R1/R6 lojistik, branda, mangal, istasyon ve tork ogelerinin (ID 131..142) kanonik uretim tarifleri.
        /// </summary>
        private static readonly ConcreteChemistryItemRecipe[] CachedRevisionLogisticsAndStationRecipes =
        {
            new(PrimitiveCraftOutputId.BrickHod, CanonicalInventoryItemIds.BrickHod, 1,
                CraftStationKind.ClothMat, CanonicalInventoryItemIds.ToolHandSaw, ConcreteMixKind.None,
                CanonicalInventoryItemIds.TimberPlank, 2, CanonicalInventoryItemIds.Stick, 2, CanonicalInventoryItemIds.PlantFiber, 2, CanonicalInventoryItemIds.Empty, 0,
                0f, 2.0f, "Tuğla & Harç Teknesi (BrickHod)"),
            new(PrimitiveCraftOutputId.LogAndSteelCart, CanonicalInventoryItemIds.LogAndSteelCart, 1,
                CraftStationKind.SawhorseBench, CanonicalInventoryItemIds.ToolHandSaw, ConcreteMixKind.None,
                CanonicalInventoryItemIds.WoodenWheel, 2, CanonicalInventoryItemIds.TimberBeam, 2, CanonicalInventoryItemIds.WroughtIronBar, 2, CanonicalInventoryItemIds.PlantFiber, 4,
                0f, 5.0f, "Kütük & Çelik Arabası (LogAndSteelCart)"),
            new(PrimitiveCraftOutputId.SiteTarpaulinShed, CanonicalInventoryItemIds.SiteTarpaulinShed, 1,
                CraftStationKind.ClothMat, CanonicalInventoryItemIds.ToolAxe, ConcreteMixKind.None,
                CanonicalInventoryItemIds.Stick, 4, CanonicalInventoryItemIds.WovenClothTunic, 1, CanonicalInventoryItemIds.PlantFiber, 4, CanonicalInventoryItemIds.Empty, 0,
                0f, 3.0f, "Şantiye Branda Sundurması (SiteTarpaulinShed)"),
            new(PrimitiveCraftOutputId.StrawShippingCrate, CanonicalInventoryItemIds.StrawShippingCrate, 1,
                CraftStationKind.ClothMat, CanonicalInventoryItemIds.ToolHandSaw, ConcreteMixKind.None,
                CanonicalInventoryItemIds.TimberPlank, 2, CanonicalInventoryItemIds.ThatchBundle, 1, CanonicalInventoryItemIds.PlantFiber, 2, CanonicalInventoryItemIds.Empty, 0,
                0f, 2.5f, "Samanlı Kırılgan Kargo Kasası (StrawShippingCrate)"),
            new(PrimitiveCraftOutputId.HandQuernStone, CanonicalInventoryItemIds.HandQuernStone, 1,
                CraftStationKind.MasonsChiselTable, CanonicalInventoryItemIds.ToolMasonChisel, ConcreteMixKind.None,
                CanonicalInventoryItemIds.RoughStoneChunk, 4, CanonicalInventoryItemIds.Stick, 1, CanonicalInventoryItemIds.Empty, 0, CanonicalInventoryItemIds.Empty, 0,
                0f, 4.0f, "El Değirmeni Taşı (HandQuernStone)"),
            new(PrimitiveCraftOutputId.ConcreteMixingTrough, CanonicalInventoryItemIds.ConcreteMixingTrough, 1,
                CraftStationKind.SawhorseBench, CanonicalInventoryItemIds.ToolHandSaw, ConcreteMixKind.None,
                CanonicalInventoryItemIds.TimberPlank, 4, CanonicalInventoryItemIds.WroughtIronBar, 1, CanonicalInventoryItemIds.ClayLump, 2, CanonicalInventoryItemIds.Empty, 0,
                0f, 4.0f, "Beton Karıştırma Teknesi (ConcreteMixingTrough)"),
            new(PrimitiveCraftOutputId.MortarSlakingTrough, CanonicalInventoryItemIds.MortarSlakingTrough, 1,
                CraftStationKind.SawhorseBench, CanonicalInventoryItemIds.ToolHandSaw, ConcreteMixKind.None,
                CanonicalInventoryItemIds.TimberPlank, 3, CanonicalInventoryItemIds.ClayLump, 2, CanonicalInventoryItemIds.PlantFiber, 2, CanonicalInventoryItemIds.Empty, 0,
                0f, 3.5f, "Kireç Söndürme & Harç Teknesi (MortarSlakingTrough)"),
            new(PrimitiveCraftOutputId.SiteBrazier, CanonicalInventoryItemIds.SiteBrazier, 1,
                CraftStationKind.AnvilForge, CanonicalInventoryItemIds.ToolStoneHammer, ConcreteMixKind.None,
                CanonicalInventoryItemIds.WroughtIronBar, 3, CanonicalInventoryItemIds.RoughStoneChunk, 2, CanonicalInventoryItemIds.CharcoalChunk, 2, CanonicalInventoryItemIds.Empty, 0,
                650f, 4.0f, "Şantiye Mangalı (SiteBrazier)"),
            new(PrimitiveCraftOutputId.WaterwheelAssembly, CanonicalInventoryItemIds.WaterwheelAssembly, 1,
                CraftStationKind.SawhorseBench, CanonicalInventoryItemIds.ToolHandSaw, ConcreteMixKind.None,
                CanonicalInventoryItemIds.TimberBeam, 3, CanonicalInventoryItemIds.TimberPlank, 6, CanonicalInventoryItemIds.WroughtIronBar, 2, CanonicalInventoryItemIds.WoodenDowelPeg, 8,
                0f, 8.0f, "Su Çarkı Düzeneği (WaterwheelAssembly)"),
            new(PrimitiveCraftOutputId.MechanicalAutoBellows, CanonicalInventoryItemIds.MechanicalAutoBellows, 1,
                CraftStationKind.SawhorseBench, CanonicalInventoryItemIds.ToolHandSaw, ConcreteMixKind.None,
                CanonicalInventoryItemIds.LeatherBellows, 1, CanonicalInventoryItemIds.TimberPlank, 2, CanonicalInventoryItemIds.WroughtIronBar, 2, CanonicalInventoryItemIds.PlantFiber, 4,
                0f, 5.0f, "Mekanik Otomatik Körük (MechanicalAutoBellows)"),
            new(PrimitiveCraftOutputId.ContinuousPaddleMixer, CanonicalInventoryItemIds.ContinuousPaddleMixer, 1,
                CraftStationKind.SteelRebarBench, CanonicalInventoryItemIds.ToolStoneHammer, ConcreteMixKind.None,
                CanonicalInventoryItemIds.WroughtIronBar, 4, CanonicalInventoryItemIds.TimberBeam, 1, CanonicalInventoryItemIds.IronHardware, 2, CanonicalInventoryItemIds.Empty, 0,
                0f, 6.0f, "Sürekli Paletli Beton Mikseri (ContinuousPaddleMixer)"),
            new(PrimitiveCraftOutputId.HaulerCarryHook, CanonicalInventoryItemIds.HaulerCarryHook, 1,
                CraftStationKind.AnvilForge, CanonicalInventoryItemIds.ToolStoneHammer, ConcreteMixKind.None,
                CanonicalInventoryItemIds.WroughtIronBar, 2, CanonicalInventoryItemIds.Stick, 1, CanonicalInventoryItemIds.PlantFiber, 2, CanonicalInventoryItemIds.Empty, 0,
                600f, 2.5f, "Ağır Yük Taşıma Kancası (HaulerCarryHook)")
        };

        public static ReadOnlySpan<ConcreteChemistryItemRecipe> RevisionLogisticsAndStationRecipes => CachedRevisionLogisticsAndStationRecipes;

        /// <summary>Alan 6 yeni kanonik uretim tarifleri (IronTongs = 143; WoodAsh = 144 ve BrickRubble = 145 firin/yikim yan urunudur).</summary>
        private static readonly ConcreteChemistryItemRecipe[] CachedArea6CanonicalRecipes =
        {
            new(PrimitiveCraftOutputId.IronTongs, CanonicalInventoryItemIds.IronTongs, 1,
                CraftStationKind.AnvilForge, CanonicalInventoryItemIds.ToolStoneHammer, ConcreteMixKind.None,
                CanonicalInventoryItemIds.WroughtIronBar, 2, CanonicalInventoryItemIds.Empty, 0, CanonicalInventoryItemIds.Empty, 0, CanonicalInventoryItemIds.Empty, 0,
                650f, 3.0f, "Demirci Maşası (IronTongs)")
        };

        public static ReadOnlySpan<ConcreteChemistryItemRecipe> Area6CanonicalRecipes => CachedArea6CanonicalRecipes;

        public static bool TryGetArea6CanonicalRecipe(int canonicalItemKindId, out ConcreteChemistryItemRecipe recipe)
        {
            for (int i = 0; i < CachedArea6CanonicalRecipes.Length; i++)
            {
                if (CachedArea6CanonicalRecipes[i].OutputCanonicalItemId == canonicalItemKindId)
                {
                    recipe = CachedArea6CanonicalRecipes[i];
                    return true;
                }
            }
            recipe = default;
            return false;
        }

        public static bool TryGetRevisionLogisticsOrStationRecipe(int canonicalItemKindId, out ConcreteChemistryItemRecipe recipe)
        {
            for (int i = 0; i < CachedRevisionLogisticsAndStationRecipes.Length; i++)
            {
                if (CachedRevisionLogisticsAndStationRecipes[i].OutputCanonicalItemId == canonicalItemKindId)
                {
                    recipe = CachedRevisionLogisticsAndStationRecipes[i];
                    return true;
                }
            }
            recipe = default;
            return false;
        }

        public static ReadOnlySpan<ClothMatCraftMatch> WeatherInstrumentAndRodRecipes => CachedWeatherAndRodRecipes;

        public static ReadOnlySpan<ClothMatCraftMatch> WinterGarmentAndWindmillRecipes => CachedWinterAndWindmillRecipes;

        /// <summary>Mevcut 5 ileri yapı bloğu (geriye dönük test ve envanter uyumluluğu için tam 5 öğe korunur).</summary>
        public static ReadOnlySpan<ClothMatCraftMatch> BuildingMaterialRecipes => CachedBuildingMaterialRecipes;

        /// <summary>DOK5 yeni inşaat el aletleri, Ekol 1..4 malzeme bağlama ve iç mekân kit tarifleri.</summary>
        public static ReadOnlySpan<ClothMatCraftMatch> ConstructionClothRecipes => CachedConstructionClothRecipes;

        /// <summary>DOK5 Kireç zinciri (240s/600s) ve fırın/tezgâh tabanlı işleme tarifleri.</summary>
        public static ReadOnlySpan<BuildingProcessRecipe> BuildingProcessRecipes => CachedBuildingProcessRecipes;

        /// <summary>Faz R3 CanonicalInventoryItemIds tabanli kirec, klinker, agrega, puzolan, 4 beton kovasi ve 3 sikistirma aleti tarifleri.</summary>
        public static ReadOnlySpan<ConcreteChemistryItemRecipe> ConcreteChemistryChainRecipes => CachedConcreteChemistryChainRecipes;

        /// <summary>
        /// ModRegistry uzerindeki istasyon tariflerini (cloth_mat, sawhorse, mortar_trough, bloomery, campfire)
        /// 0-GC olarak sorgular.
        /// </summary>
        public static int CopyModRegistryStationRecipes(
            string stationTag,
            Span<CompiledRecipeRecord> destination,
            ModRegistry? registry = null)
        {
            ModRegistry reg = registry ?? ModRegistry.Shared;
            uint tagHash = ModContentId.ComputeFnv1a32(string.IsNullOrWhiteSpace(stationTag) ? "cloth_mat" : stationTag.Trim().ToLowerInvariant());
            return reg.CopyRecipesByStation(tagHash, destination);
        }

        public static bool IsWeatherInstrumentOrLightningRod(PrimitiveCraftOutputId outputId) =>
            outputId >= PrimitiveCraftOutputId.WeatherBarometer && outputId <= PrimitiveCraftOutputId.MetalLightningRod;

        public static bool IsWinterGarmentOutput(PrimitiveCraftOutputId outputId) =>
            outputId >= PrimitiveCraftOutputId.WovenClothTunic && outputId <= PrimitiveCraftOutputId.FurLinedWinterBoots;

        public static bool IsPaket4BCraftOutput(PrimitiveCraftOutputId outputId) =>
            outputId >= PrimitiveCraftOutputId.WindmillSailPanel && outputId <= PrimitiveCraftOutputId.FurLinedWinterBoots;

        public static bool IsBuildingMaterialBlockOutput(PrimitiveCraftOutputId outputId) =>
            outputId >= PrimitiveCraftOutputId.ReinforcedSteelBlock && outputId <= PrimitiveCraftOutputId.Floatstone;

        public static bool IsConstructionToolOutput(PrimitiveCraftOutputId outputId) =>
            (outputId >= PrimitiveCraftOutputId.ToolChalkLineAndStakes && outputId <= PrimitiveCraftOutputId.RopeAndPulleyWheel) ||
            outputId == PrimitiveCraftOutputId.ToolShovel ||
            outputId == PrimitiveCraftOutputId.ToolEarthTamper ||
            outputId == PrimitiveCraftOutputId.ToolPlumbAndLevel ||
            outputId == PrimitiveCraftOutputId.IronTampingRod ||
            outputId == PrimitiveCraftOutputId.BlacksmithBoxSpannerAndDriftPin ||
            outputId == PrimitiveCraftOutputId.WoodenFormworkMallet ||
            outputId == PrimitiveCraftOutputId.ResonanceCompactionStaff;

        public static bool IsArchitecturalMaterialOrInteriorOutput(PrimitiveCraftOutputId outputId) =>
            (outputId >= PrimitiveCraftOutputId.QuicklimePowder && outputId <= PrimitiveCraftOutputId.WoodPlankBlock) ||
            (outputId >= PrimitiveCraftOutputId.WoodenStake && outputId <= PrimitiveCraftOutputId.SteelXBraceAndDeck) ||
            (outputId >= PrimitiveCraftOutputId.EnglishBondBrickMasonry && outputId <= PrimitiveCraftOutputId.HydraulicResonanceConcreteBucket);

        /// <summary>
        /// Karar A3: [C] Madde Kristali ASLA tuğla, harçlı duvar, kertikli kütük veya herhangi bir işlenmiş mimari blok üretemez!
        /// </summary>
        public static bool CanMatterCrystalCraftOutput(PrimitiveCraftOutputId outputId)
        {
            _ = outputId;
            return false;
        }

        public static bool TryGetWeatherInstrumentRecipe(PrimitiveCraftOutputId outputId, out ClothMatCraftMatch recipe)
        {
            for (int i = 0; i < CachedWeatherAndRodRecipes.Length; i++)
            {
                if (CachedWeatherAndRodRecipes[i].OutputId == outputId)
                {
                    recipe = CachedWeatherAndRodRecipes[i];
                    return true;
                }
            }
            recipe = default;
            return false;
        }

        public static bool TryGetPaket4BRecipe(PrimitiveCraftOutputId outputId, out ClothMatCraftMatch recipe)
        {
            for (int i = 0; i < CachedWinterAndWindmillRecipes.Length; i++)
            {
                if (CachedWinterAndWindmillRecipes[i].OutputId == outputId)
                {
                    recipe = CachedWinterAndWindmillRecipes[i];
                    return true;
                }
            }
            recipe = default;
            return false;
        }

        public static bool TryGetBuildingMaterialRecipe(PrimitiveCraftOutputId outputId, out ClothMatCraftMatch recipe)
        {
            for (int i = 0; i < CachedBuildingMaterialRecipes.Length; i++)
            {
                if (CachedBuildingMaterialRecipes[i].OutputId == outputId)
                {
                    recipe = CachedBuildingMaterialRecipes[i];
                    return true;
                }
            }
            recipe = default;
            return false;
        }

        public static bool TryGetConstructionClothRecipe(PrimitiveCraftOutputId outputId, out ClothMatCraftMatch recipe)
        {
            for (int i = 0; i < CachedConstructionClothRecipes.Length; i++)
            {
                if (CachedConstructionClothRecipes[i].OutputId == outputId)
                {
                    recipe = CachedConstructionClothRecipes[i];
                    return true;
                }
            }
            recipe = default;
            return false;
        }

        public static bool TryGetBuildingProcessRecipe(PrimitiveCraftOutputId outputId, out BuildingProcessRecipe recipe)
        {
            for (int i = 0; i < CachedBuildingProcessRecipes.Length; i++)
            {
                if (CachedBuildingProcessRecipes[i].OutputId == outputId)
                {
                    recipe = CachedBuildingProcessRecipes[i];
                    return true;
                }
            }
            recipe = default;
            return false;
        }

        public static bool TryGetBuildingProcessRecipeForStation(
            PrimitiveCraftOutputId outputId,
            CraftStationKind station,
            out BuildingProcessRecipe recipe)
        {
            for (int i = 0; i < CachedBuildingProcessRecipes.Length; i++)
            {
                if (CachedBuildingProcessRecipes[i].OutputId == outputId &&
                    CachedBuildingProcessRecipes[i].Station == station)
                {
                    recipe = CachedBuildingProcessRecipes[i];
                    return true;
                }
            }
            recipe = default;
            return false;
        }

        public static bool TryGetConcreteMixRecipe(ConcreteMixKind mixKind, out ConcreteChemistryItemRecipe recipe)
        {
            if (mixKind != ConcreteMixKind.None)
            {
                for (int i = 0; i < CachedConcreteChemistryChainRecipes.Length; i++)
                {
                    if (CachedConcreteChemistryChainRecipes[i].ConcreteMix == mixKind)
                    {
                        recipe = CachedConcreteChemistryChainRecipes[i];
                        return true;
                    }
                }
            }
            recipe = default;
            return false;
        }

        public static bool TryGetConcreteChemistryItemRecipe(
            PrimitiveCraftOutputId outputId,
            out ConcreteChemistryItemRecipe recipe)
        {
            for (int i = 0; i < CachedConcreteChemistryChainRecipes.Length; i++)
            {
                if (CachedConcreteChemistryChainRecipes[i].OutputId == outputId)
                {
                    recipe = CachedConcreteChemistryChainRecipes[i];
                    return true;
                }
            }
            recipe = default;
            return false;
        }

        public static bool TryGetConcreteChemistryItemRecipeForStation(
            PrimitiveCraftOutputId outputId,
            CraftStationKind station,
            out ConcreteChemistryItemRecipe recipe)
        {
            for (int i = 0; i < CachedConcreteChemistryChainRecipes.Length; i++)
            {
                if (CachedConcreteChemistryChainRecipes[i].OutputId == outputId &&
                    CachedConcreteChemistryChainRecipes[i].Station == station)
                {
                    recipe = CachedConcreteChemistryChainRecipes[i];
                    return true;
                }
            }
            recipe = default;
            return false;
        }

        public static bool TryGetConcreteMixKindForBucketItemId(int canonicalItemKindId, out ConcreteMixKind mixKind)
        {
            switch (canonicalItemKindId)
            {
                case CanonicalInventoryItemIds.GrobetonLevelingBucket:
                    mixKind = ConcreteMixKind.Grobeton;
                    return true;
                case CanonicalInventoryItemIds.RomanPozzolanaConcreteBucket:
                    mixKind = ConcreteMixKind.RomanPozzolana;
                    return true;
                case CanonicalInventoryItemIds.FreshConcreteBucket:
                    mixKind = ConcreteMixKind.StructuralC25;
                    return true;
                case CanonicalInventoryItemIds.HydraulicResonanceConcreteBucket:
                    mixKind = ConcreteMixKind.HydraulicResonanceC40;
                    return true;
                default:
                    mixKind = ConcreteMixKind.None;
                    return false;
            }
        }

        public static int GetCanonicalBucketItemIdForMix(ConcreteMixKind mixKind) => mixKind switch
        {
            ConcreteMixKind.Grobeton => CanonicalInventoryItemIds.GrobetonLevelingBucket,
            ConcreteMixKind.RomanPozzolana => CanonicalInventoryItemIds.RomanPozzolanaConcreteBucket,
            ConcreteMixKind.StructuralC25 => CanonicalInventoryItemIds.FreshConcreteBucket,
            ConcreteMixKind.HydraulicResonanceC40 => CanonicalInventoryItemIds.HydraulicResonanceConcreteBucket,
            _ => CanonicalInventoryItemIds.Empty
        };

        public static bool TryGetCompactionToolKindForItemId(int canonicalItemKindId, out CompactionToolKind toolKind)
        {
            switch (canonicalItemKindId)
            {
                case CanonicalInventoryItemIds.IronTampingRod:
                    toolKind = CompactionToolKind.IronTampingRod;
                    return true;
                case CanonicalInventoryItemIds.WoodenFormworkMallet:
                    toolKind = CompactionToolKind.WoodenFormworkMallet;
                    return true;
                case CanonicalInventoryItemIds.ResonanceCompactionStaff:
                    toolKind = CompactionToolKind.ResonanceCompactionStaff;
                    return true;
                default:
                    toolKind = CompactionToolKind.None;
                    return false;
            }
        }

        public static int GetCanonicalItemIdForCompactionTool(CompactionToolKind toolKind) => toolKind switch
        {
            CompactionToolKind.IronTampingRod => CanonicalInventoryItemIds.IronTampingRod,
            CompactionToolKind.WoodenFormworkMallet => CanonicalInventoryItemIds.WoodenFormworkMallet,
            CompactionToolKind.ResonanceCompactionStaff => CanonicalInventoryItemIds.ResonanceCompactionStaff,
            _ => CanonicalInventoryItemIds.Empty
        };

        public static bool TryResolveCanonicalOutputItemId(PrimitiveCraftOutputId outputId, out int canonicalItemKindId)
        {
            canonicalItemKindId = outputId switch
            {
                PrimitiveCraftOutputId.QuicklimePowder => CanonicalInventoryItemIds.QuicklimePowder,
                PrimitiveCraftOutputId.SlakedLimePaste => CanonicalInventoryItemIds.SlakedLimePaste,
                PrimitiveCraftOutputId.LimeMortarMix => CanonicalInventoryItemIds.MortarBucket,
                PrimitiveCraftOutputId.HorasanMortarMix => CanonicalInventoryItemIds.MortarBucket,
                PrimitiveCraftOutputId.CementClinkerNodule => CanonicalInventoryItemIds.CementClinkerNodule,
                PrimitiveCraftOutputId.PortlandCementBag => CanonicalInventoryItemIds.PortlandCementBag,
                PrimitiveCraftOutputId.CrushedGravelAggregate => CanonicalInventoryItemIds.CrushedGravelAggregate,
                PrimitiveCraftOutputId.CrushedLimeAggregate => CanonicalInventoryItemIds.CrushedGravelAggregate,
                PrimitiveCraftOutputId.PozzolanaVolcanicAsh => CanonicalInventoryItemIds.PozzolanaVolcanicAsh,
                PrimitiveCraftOutputId.GrobetonLevelingBucket => CanonicalInventoryItemIds.GrobetonLevelingBucket,
                PrimitiveCraftOutputId.RomanPozzolanaConcreteBucket => CanonicalInventoryItemIds.RomanPozzolanaConcreteBucket,
                PrimitiveCraftOutputId.FreshConcreteBucket => CanonicalInventoryItemIds.FreshConcreteBucket,
                PrimitiveCraftOutputId.HydraulicResonanceConcreteBucket => CanonicalInventoryItemIds.HydraulicResonanceConcreteBucket,
                PrimitiveCraftOutputId.IronTampingRod => CanonicalInventoryItemIds.IronTampingRod,
                PrimitiveCraftOutputId.WoodenFormworkMallet => CanonicalInventoryItemIds.WoodenFormworkMallet,
                PrimitiveCraftOutputId.ResonanceCompactionStaff => CanonicalInventoryItemIds.ResonanceCompactionStaff,
                PrimitiveCraftOutputId.BlacksmithBoxSpannerAndDriftPin => CanonicalInventoryItemIds.BlacksmithBoxSpannerAndDriftPin,
                PrimitiveCraftOutputId.BrickHod => CanonicalInventoryItemIds.BrickHod,
                PrimitiveCraftOutputId.LogAndSteelCart => CanonicalInventoryItemIds.LogAndSteelCart,
                PrimitiveCraftOutputId.SiteTarpaulinShed => CanonicalInventoryItemIds.SiteTarpaulinShed,
                PrimitiveCraftOutputId.StrawShippingCrate => CanonicalInventoryItemIds.StrawShippingCrate,
                PrimitiveCraftOutputId.HandQuernStone => CanonicalInventoryItemIds.HandQuernStone,
                PrimitiveCraftOutputId.ConcreteMixingTrough => CanonicalInventoryItemIds.ConcreteMixingTrough,
                PrimitiveCraftOutputId.MortarSlakingTrough => CanonicalInventoryItemIds.MortarSlakingTrough,
                PrimitiveCraftOutputId.SiteBrazier => CanonicalInventoryItemIds.SiteBrazier,
                PrimitiveCraftOutputId.WaterwheelAssembly => CanonicalInventoryItemIds.WaterwheelAssembly,
                PrimitiveCraftOutputId.MechanicalAutoBellows => CanonicalInventoryItemIds.MechanicalAutoBellows,
                PrimitiveCraftOutputId.ContinuousPaddleMixer => CanonicalInventoryItemIds.ContinuousPaddleMixer,
                PrimitiveCraftOutputId.HaulerCarryHook => CanonicalInventoryItemIds.HaulerCarryHook,
                PrimitiveCraftOutputId.IronTongs => CanonicalInventoryItemIds.IronTongs,
                PrimitiveCraftOutputId.WoodAsh => CanonicalInventoryItemIds.WoodAsh,
                PrimitiveCraftOutputId.BrickRubble => CanonicalInventoryItemIds.BrickRubble,
                _ => CanonicalInventoryItemIds.Empty
            };
            return canonicalItemKindId != CanonicalInventoryItemIds.Empty;
        }

        public static bool TryResolveBuildingMaterialId(PrimitiveCraftOutputId outputId, out byte materialId)
        {
            switch (outputId)
            {
                case PrimitiveCraftOutputId.ReinforcedSteelBlock:
                    materialId = MaterialIdCatalog.ReinforcedSteelBlock;
                    return true;
                case PrimitiveCraftOutputId.ObsidianBrick:
                    materialId = MaterialIdCatalog.ObsidianBrick;
                    return true;
                case PrimitiveCraftOutputId.IronGrating:
                    materialId = MaterialIdCatalog.IronGrating;
                    return true;
                case PrimitiveCraftOutputId.DamascusSteel:
                    materialId = MaterialIdCatalog.DamascusSteel;
                    return true;
                case PrimitiveCraftOutputId.Floatstone:
                    materialId = MaterialIdCatalog.Floatstone;
                    return true;

                // DOK5 yeni işlenmiş mimari bloklar (121, 124, 126..136 — tamamı %100 CrystalImmune)
                case PrimitiveCraftOutputId.WoodPlankBlock:
                    materialId = MaterialIdCatalog.WoodPlank;
                    return true;
                case PrimitiveCraftOutputId.ThatchRoofBundle:
                    materialId = MaterialIdCatalog.ThatchTile;
                    return true;
                case PrimitiveCraftOutputId.CutAshlarStone:
                    materialId = MaterialIdCatalog.CutAshlarStone;
                    return true;
                case PrimitiveCraftOutputId.DressedMarbleBlock:
                    materialId = MaterialIdCatalog.DressedMarbleBlock;
                    return true;
                case PrimitiveCraftOutputId.FiredClayBrick:
                    materialId = MaterialIdCatalog.FiredClayBrick;
                    return true;
                case PrimitiveCraftOutputId.RoofClayTile:
                    materialId = MaterialIdCatalog.RoofClayTile;
                    return true;
                case PrimitiveCraftOutputId.AdobeBrickBlock:
                    materialId = MaterialIdCatalog.AdobeBrickBlock;
                    return true;
                case PrimitiveCraftOutputId.WattleAndDaubPanel:
                    materialId = MaterialIdCatalog.WattleDaubPanelBlock;
                    return true;
                case PrimitiveCraftOutputId.LimeMortarStoneWall:
                case PrimitiveCraftOutputId.LimeMortarMix:
                    materialId = MaterialIdCatalog.LimeMortarStoneWall;
                    return true;
                case PrimitiveCraftOutputId.ChinkingMossClay:
                    materialId = MaterialIdCatalog.ChinkedLogBlock;
                    return true;
                case PrimitiveCraftOutputId.IronTieRodAndCramp:
                    materialId = MaterialIdCatalog.IronTieBeamBlock;
                    return true;
                case PrimitiveCraftOutputId.LeadedGlassPane:
                    materialId = MaterialIdCatalog.LeadedGlassPane;
                    return true;
                case PrimitiveCraftOutputId.TimberShingleRoof:
                    materialId = MaterialIdCatalog.TimberShingleRoof;
                    return true;

                // 9-Ekol yeni işlenmiş mimari bloklar (137..152 — tamamı Karar A3 %100 CrystalImmune)
                case PrimitiveCraftOutputId.EnglishBondBrickMasonry:
                    materialId = MaterialIdCatalog.EnglishBondBrickMasonry;
                    return true;
                case PrimitiveCraftOutputId.CobMudBall:
                    materialId = MaterialIdCatalog.CobMudBrick;
                    return true;
                case PrimitiveCraftOutputId.RammedEarthMixBucket:
                    materialId = MaterialIdCatalog.RammedEarthCompacted;
                    return true;
                case PrimitiveCraftOutputId.DriedRammedEarthBlock:
                    materialId = MaterialIdCatalog.DriedRammedEarth;
                    return true;
                case PrimitiveCraftOutputId.TimberFormworkBoard:
                    materialId = MaterialIdCatalog.PlywoodOsbPanel;
                    return true;
                case PrimitiveCraftOutputId.TreatedTimberBeamBlock:
                    materialId = MaterialIdCatalog.TreatedTimberBeam;
                    return true;
                case PrimitiveCraftOutputId.GroovedTimberPost:
                    materialId = MaterialIdCatalog.GroovedLogTimber;
                    return true;
                case PrimitiveCraftOutputId.LimeWashPlasterMix:
                    materialId = MaterialIdCatalog.LimeWashPlaster;
                    return true;
                case PrimitiveCraftOutputId.SteelRebarBundle:
                    materialId = MaterialIdCatalog.SteelRebarMesh;
                    return true;
                case PrimitiveCraftOutputId.FreshConcreteBucket:
                    materialId = MaterialIdCatalog.WetPortlandConcrete;
                    return true;
                case PrimitiveCraftOutputId.CuredReinforcedConcreteBlock:
                    materialId = MaterialIdCatalog.CuredReinforcedConcrete;
                    return true;
                case PrimitiveCraftOutputId.SteelHBeamColumn:
                case PrimitiveCraftOutputId.SteelAnchorBoltSet:
                case PrimitiveCraftOutputId.SteelGuyWireBrace:
                    materialId = MaterialIdCatalog.StructuralSteelHBeam;
                    return true;
                case PrimitiveCraftOutputId.SteelXBraceAndDeck:
                    materialId = MaterialIdCatalog.CorrugatedSteelDeck;
                    return true;
                case PrimitiveCraftOutputId.StrawChinkingBundle:
                    materialId = MaterialIdCatalog.StrawChinkingBundle;
                    return true;
                case PrimitiveCraftOutputId.CrushedLimeAggregate:
                    materialId = MaterialIdCatalog.CrushedLimeAggregate;
                    return true;
                case PrimitiveCraftOutputId.FormworkTimberBoard:
                case PrimitiveCraftOutputId.TemporaryWoodBrace:
                case PrimitiveCraftOutputId.WoodenArchCentering:
                case PrimitiveCraftOutputId.SlidingEarthFormwork:
                case PrimitiveCraftOutputId.TimberWedgeShoringProp:
                    materialId = MaterialIdCatalog.FormworkTimberBoard;
                    return true;
                case PrimitiveCraftOutputId.HorasanMortarMix:
                    materialId = MaterialIdCatalog.LimeMortarStoneWall;
                    return true;
                case PrimitiveCraftOutputId.FloorJoistIronStrap:
                    materialId = MaterialIdCatalog.IronTieBeamBlock;
                    return true;
                default:
                    materialId = MaterialIdCatalog.Air;
                    return false;
            }
        }

        public static bool TryGetBuildingMaterialRecipeByMaterialId(byte materialId, out ClothMatCraftMatch recipe)
        {
            PrimitiveCraftOutputId target = materialId switch
            {
                MaterialIdCatalog.ReinforcedSteelBlock => PrimitiveCraftOutputId.ReinforcedSteelBlock,
                MaterialIdCatalog.ObsidianBrick => PrimitiveCraftOutputId.ObsidianBrick,
                MaterialIdCatalog.IronGrating => PrimitiveCraftOutputId.IronGrating,
                MaterialIdCatalog.DamascusSteel => PrimitiveCraftOutputId.DamascusSteel,
                MaterialIdCatalog.Floatstone => PrimitiveCraftOutputId.Floatstone,
                MaterialIdCatalog.WattleDaubPanelBlock => PrimitiveCraftOutputId.WattleAndDaubPanel,
                MaterialIdCatalog.AdobeBrickBlock => PrimitiveCraftOutputId.AdobeBrickBlock,
                MaterialIdCatalog.ChinkedLogBlock => PrimitiveCraftOutputId.ChinkingMossClay,
                MaterialIdCatalog.ThatchTile => PrimitiveCraftOutputId.ThatchRoofBundle,
                _ => PrimitiveCraftOutputId.None
            };
            if (TryGetBuildingMaterialRecipe(target, out recipe)) return true;
            return TryGetConstructionClothRecipe(target, out recipe);
        }

        public static string GetKnappingPatternDisplayName(StoneKnappingPattern pattern) => pattern switch
        {
            StoneKnappingPattern.AxeHead => "Yontulmus Tas Balta Basi",
            StoneKnappingPattern.PickaxeHead => "Yontulmus Tas Kazma Basi",
            StoneKnappingPattern.KnifeBlade => "Yontulmus Cakmaktasi Bicak Agzi",
            _ => "Yontulmus Tas Baslik"
        };

        public static StoneKnappingPattern CycleKnappingPattern(StoneKnappingPattern current) =>
            (StoneKnappingPattern)(((int)current + 1) % 3);

        /// <summary>
        /// [I] 3B Kumas Canta Ortusundeki 3 fiziksel girdi padine konulan malzemeleri sira bagimsiz (order-independent)
        /// olarak denetler ve eslesen tarifi dondurur (0 B GC).
        /// </summary>
        public static bool TryMatchClothMatRecipe(
            ReadOnlySpan<CraftIngredientToken> padTokens,
            ReadOnlySpan<int> padCounts,
            out ClothMatCraftMatch match)
        {
            match = default;
            if (padTokens.Length < 3 || padCounts.Length < 3) return false;

            Span<int> totals = stackalloc int[64];
            int distinctNonZeroTypes = 0;
            for (int i = 0; i < 3; i++)
            {
                CraftIngredientToken tok = padTokens[i];
                int cnt = padCounts[i];
                if (tok == CraftIngredientToken.None || cnt <= 0 || (uint)tok >= (uint)totals.Length) continue;
                if (totals[(int)tok] == 0) distinctNonZeroTypes++;
                totals[(int)tok] += cnt;
            }

            if (distinctNonZeroTypes == 0) return false;

            // 1) Ilkel Cakmaktasi Balta: 1x KnappedAxeHead + 1x Stick + 1x PlantFiber
            if (distinctNonZeroTypes == 3 &&
                totals[(int)CraftIngredientToken.KnappedAxeHead] >= 1 &&
                totals[(int)CraftIngredientToken.Stick] >= 1 &&
                totals[(int)CraftIngredientToken.PlantFiber] >= 1)
            {
                match = new ClothMatCraftMatch(
                    PrimitiveCraftOutputId.PrimitiveFlintAxe,
                    CraftIngredientToken.KnappedAxeHead, 1,
                    CraftIngredientToken.Stick, 1,
                    CraftIngredientToken.PlantFiber, 1,
                    "Ilkel Cakmaktasi Balta (T1)");
                return true;
            }

            // 2) Ilkel Tas Kazma: 1x KnappedPickaxeHead + 1x Stick + 1x PlantFiber
            if (distinctNonZeroTypes == 3 &&
                totals[(int)CraftIngredientToken.KnappedPickaxeHead] >= 1 &&
                totals[(int)CraftIngredientToken.Stick] >= 1 &&
                totals[(int)CraftIngredientToken.PlantFiber] >= 1)
            {
                match = new ClothMatCraftMatch(
                    PrimitiveCraftOutputId.PrimitiveStonePickaxe,
                    CraftIngredientToken.KnappedPickaxeHead, 1,
                    CraftIngredientToken.Stick, 1,
                    CraftIngredientToken.PlantFiber, 1,
                    "Ilkel Tas Kazma (T1)");
                return true;
            }

            // 3) Ilkel Cakmaktasi Av Bicagi: 1x KnappedKnifeBlade + 1x Stick + 1x PlantFiber
            if (distinctNonZeroTypes == 3 &&
                totals[(int)CraftIngredientToken.KnappedKnifeBlade] >= 1 &&
                totals[(int)CraftIngredientToken.Stick] >= 1 &&
                totals[(int)CraftIngredientToken.PlantFiber] >= 1)
            {
                match = new ClothMatCraftMatch(
                    PrimitiveCraftOutputId.PrimitiveFlintKnife,
                    CraftIngredientToken.KnappedKnifeBlade, 1,
                    CraftIngredientToken.Stick, 1,
                    CraftIngredientToken.PlantFiber, 1,
                    "Ilkel Cakmaktasi Av Bicagi");
                return true;
            }

            // 4) Ilkel Ahsap Su Kovasi: 2x SplitFirewood + 2x PlantFiber
            if (distinctNonZeroTypes == 2 &&
                totals[(int)CraftIngredientToken.SplitFirewood] >= 2 &&
                totals[(int)CraftIngredientToken.PlantFiber] >= 2)
            {
                match = new ClothMatCraftMatch(
                    PrimitiveCraftOutputId.PrimitiveWoodenBucket,
                    CraftIngredientToken.SplitFirewood, 2,
                    CraftIngredientToken.PlantFiber, 2,
                    CraftIngredientToken.None, 0,
                    "Ilkel Ahsap Su Kovasi");
                return true;
            }

            // 5) Kamp Atesi Kiti: 3x Stick + 2x FlintStone + 1x PlantFiber
            if (distinctNonZeroTypes == 3 &&
                totals[(int)CraftIngredientToken.Stick] >= 3 &&
                totals[(int)CraftIngredientToken.FlintStone] >= 2 &&
                totals[(int)CraftIngredientToken.PlantFiber] >= 1)
            {
                match = new ClothMatCraftMatch(
                    PrimitiveCraftOutputId.CampfireKit,
                    CraftIngredientToken.Stick, 3,
                    CraftIngredientToken.FlintStone, 2,
                    CraftIngredientToken.PlantFiber, 1,
                    "Kamp Atesi Kiti");
                return true;
            }

            // 6) Ilkel Tas Firin / Ocak Kiti: 5x RoughStoneChunk + 2x Stick + 1x LooseDirtClod
            if (distinctNonZeroTypes == 3 &&
                totals[(int)CraftIngredientToken.RoughStoneChunk] >= 5 &&
                totals[(int)CraftIngredientToken.Stick] >= 2 &&
                totals[(int)CraftIngredientToken.LooseDirtClod] >= 1)
            {
                match = new ClothMatCraftMatch(
                    PrimitiveCraftOutputId.PrimitiveStoneKilnKit,
                    CraftIngredientToken.RoughStoneChunk, 5,
                    CraftIngredientToken.Stick, 2,
                    CraftIngredientToken.LooseDirtClod, 1,
                    "Ilkel Tas Firin / Ocak Kiti");
                return true;
            }

            // 7..12) Meteoroloji Aletleri & Paratoner
            if (TryMatchFromTable(CachedWeatherAndRodRecipes, totals, distinctNonZeroTypes, out match))
                return true;

            // 13) Yel Degirmeni Yelken Kanadi (TacticalCloth veya LeatherPadding esnek eşleşme korunur)
            if (distinctNonZeroTypes == 3 &&
                totals[(int)CraftIngredientToken.Stick] >= 2 &&
                totals[(int)CraftIngredientToken.PlantFiber] >= 1 &&
                (totals[(int)CraftIngredientToken.TacticalCloth] >= 2 ||
                 totals[(int)CraftIngredientToken.LeatherPadding] >= 2))
            {
                match = CachedWinterAndWindmillRecipes[0];
                return true;
            }

            // 14..17) Kış Giysileri
            if (TryMatchFromTable(CachedWinterAndWindmillRecipes, totals, distinctNonZeroTypes, out match))
                return true;

            // 18..22) 5 İleri Yapı Bloğu
            if (TryMatchFromTable(CachedBuildingMaterialRecipes, totals, distinctNonZeroTypes, out match))
                return true;

            // 23..41) DOK5 İnşaat El Aletleri, Malzeme Panelleri, İskele, Vinç ve İç Mekân Kitleri
            if (TryMatchFromTable(CachedConstructionClothRecipes, totals, distinctNonZeroTypes, out match))
                return true;

            return false;
        }

        private static bool TryMatchFromTable(
            ClothMatCraftMatch[] table,
            ReadOnlySpan<int> totals,
            int distinctNonZeroTypes,
            out ClothMatCraftMatch match)
        {
            for (int i = 0; i < table.Length; i++)
            {
                ref readonly ClothMatCraftMatch r = ref table[i];
                int expectedDistinct = 0;
                if (r.ReqToken0 != CraftIngredientToken.None && r.ReqCount0 > 0) expectedDistinct++;
                if (r.ReqToken1 != CraftIngredientToken.None && r.ReqCount1 > 0) expectedDistinct++;
                if (r.ReqToken2 != CraftIngredientToken.None && r.ReqCount2 > 0) expectedDistinct++;

                if (distinctNonZeroTypes != expectedDistinct) continue;

                if (r.ReqToken0 != CraftIngredientToken.None && totals[(int)r.ReqToken0] < r.ReqCount0) continue;
                if (r.ReqToken1 != CraftIngredientToken.None && totals[(int)r.ReqToken1] < r.ReqCount1) continue;
                if (r.ReqToken2 != CraftIngredientToken.None && totals[(int)r.ReqToken2] < r.ReqCount2) continue;

                match = r;
                return true;
            }

            match = default;
            return false;
        }

        /// <summary>
        /// GAME LOGIC BIBLE Bolum 2.2.C uyumlu Madde Kristali uyanis ve kademe evrimi katalizor tablosu.
        /// </summary>
        public static bool TryGetNextCrystalEvolution(byte currentTier, out CrystalEvolutionRequirement req)
        {
            switch (currentTier)
            {
                case 0:
                    req = new CrystalEvolutionRequirement(
                        targetTier: 1,
                        matA: MaterialIdCatalog.QuartzGem, cntA: 3,
                        matB: 0, cntB: 0,
                        aIsIngotSubId: false,
                        tierDisplayName: "Seviye 1: Catlak Rezonans Kristali (500 Blok)",
                        requirementSummary: "3x Rezonans Kuvarsi (Quartz)");
                    return true;

                case 1:
                    req = new CrystalEvolutionRequirement(
                        targetTier: 2,
                        matA: 1, cntA: 3, // SubId=1 -> Bakir Kulcesi
                        matB: MaterialIdCatalog.QuartzGem, cntB: 4,
                        aIsIngotSubId: true,
                        tierDisplayName: "Seviye 2: Yogunlastirilmis Kristal (1.500 Blok)",
                        requirementSummary: "3x Bakir Kulcesi + 4x Rezonans Kuvarsi");
                    return true;

                case 2:
                    req = new CrystalEvolutionRequirement(
                        targetTier: 3,
                        matA: 2, cntA: 4, // SubId=2 -> Demir Kulcesi
                        matB: MaterialIdCatalog.AmethystGem, cntB: 3,
                        aIsIngotSubId: true,
                        tierDisplayName: "Seviye 3: Ejderha / Kiklop Cekirdek Kristali (4.000 Blok)",
                        requirementSummary: "4x Demir Kulcesi + 3x Ametist Kristali");
                    return true;

                case 3:
                    req = new CrystalEvolutionRequirement(
                        targetTier: 4,
                        matA: 3, cntA: 4, // SubId=3 -> Mithril Kulcesi
                        matB: MaterialIdCatalog.RubyGem, cntB: 3,
                        aIsIngotSubId: true,
                        tierDisplayName: "Seviye 4: Tektonik Titan Kristali (12.000 Blok - Obsidyen Emer)",
                        requirementSummary: "4x Mithril Kulcesi + 3x Yakut (veya Safir)");
                    return true;

                case 4:
                    req = new CrystalEvolutionRequirement(
                        targetTier: 5,
                        matA: MaterialIdCatalog.AstralOre, cntA: 4,
                        matB: MaterialIdCatalog.RedDiamondGem, cntB: 2,
                        aIsIngotSubId: false,
                        tierDisplayName: "Seviye 5: Khaos / Hiclik Kristali (50.000 Blok)",
                        requirementSummary: "4x Astral Cevheri + 2x Kizil Elmas");
                    return true;

                default:
                    req = default;
                    return false;
            }
        }
    }
}
