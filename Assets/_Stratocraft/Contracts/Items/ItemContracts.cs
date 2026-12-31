#nullable enable
using System;

namespace Stratocraft.Contracts.Items
{
    /// <summary>
    /// Kanonik envanter, hotbar ve dunya esyasi kimligi (0..173).
    /// Kayit uyumlulugu (Save/Load v7) icin sayisal degerler birebir dondurulmustur.
    /// Stratocraft.Contracts icinde sifir Unity bagimliligiyla (noEngineReferences: true) yasar.
    /// </summary>
    public enum InventoryItemKind : byte
    {
        Empty = 0,
        WeaponSword = 1,
        ToolPickaxe = 2,
        ToolAxe = 3,
        ToolMicroChisel = 4,
        ToolFluidFlask = 5,
        VoxelBlock = 6,
        OreChunk = 7,
        MetalIngot = 8,
        RoughStoneChunk = 9,
        LooseDirtClod = 10,
        SplitFirewood = 11,
        Stick = 12,
        ArmorHelmet = 13,
        ArmorChestplate = 14,
        ArmorVambrace = 15,
        ArmorGreaves = 16,
        PotionHealth = 17,
        PotionStamina = 18,
        MedicalBandage = 19,
        FoodCookedMeat = 20,
        FoodWildBerries = 21,
        FoodCleanWater = 22,
        PlaceableCampfire = 23,
        ToolFluidBucket = 24,
        ToolFluidCauldron = 25,
        FlintStone = 26,
        PlantFiber = 27,
        KnappedAxeHead = 28,
        KnappedPickaxeHead = 29,
        KnappedKnifeBlade = 30,
        PlaceableStoneKiln = 31,
        LeafPile = 32,
        ClayLump = 33,
        SandPile = 34,
        KnappedHammerHead = 35,
        ToolStoneHammer = 36,
        FoodRawMeat = 37,
        FoodBurntMeat = 38,
        RawHide = 39,
        CharcoalChunk = 40,
        RoastedOreChunk = 41,
        CrushedOrePowder = 42,
        ClayTuyerePipe = 43,
        LeatherBellows = 44,
        ClayCruciblePot = 45,
        IronBloomSponge = 46,
        WroughtIronBar = 47,
        SlagShard = 48,
        WoodenWheel = 49,
        ResonanceCrystal = 50,
        WindmillSailPanel = 51,
        WildGrainBundle = 52,
        MilledFlour = 53,
        CrushedFluxPowder = 54,
        WovenClothTunic = 55,
        OiledLeatherWindbreaker = 56,
        HeavyFurWinterParka = 57,
        FurLinedWinterBoots = 58,
        WeaponKatana = 59,
        WeaponGreatsword = 60,
        WeaponRapier = 61,
        ScrollMartialStance = 62,

        // --- DOK5 Insaat Hammaddeleri, Baglayicilar, Aletler ve Ic Mekan Kitleri (63..92) ---
        LogDebarked = 63,
        TimberPlank = 64,
        TimberBeam = 65,
        WattlePanel = 66,
        AdobeBrick = 67,
        ChinkingMossClay = 68,
        LimestoneChunk = 69,
        QuicklimePowder = 70,
        SlakedLimePaste = 71,
        MortarBucket = 72,
        AshlarBlock = 73,
        FiredBrick = 74,
        RoofTile = 75,
        IronHardware = 76,
        GlassPane = 77,
        ThatchBundle = 78,
        WoodShingle = 79,
        ToolTrowel = 80,
        ToolChalkLine = 81,
        ToolHandSaw = 82,
        ToolMasonChisel = 83,
        ToolAdze = 84,
        RopeAndPulley = 85,
        ModularScaffoldingKit = 86,
        PulleyCraneKit = 87,
        DoorKit = 88,
        WindowKit = 89,
        StairKit = 90,
        FireplaceChimneyKit = 91,
        InteriorFurnitureKit = 92,

        // --- 9-Ekol Yeni Insaat Aletleri, Gecici Destekler, Kalip/Donati ve Betonarme/Celik Esyalari (93..118) ---
        ToolShovel = 93,
        ToolEarthTamper = 94,
        ToolPlumbAndLevel = 95,
        WoodenStake = 96,
        WoodenDowelPeg = 97,
        TemporaryWoodBrace = 98,
        CobMudBall = 99,
        RammedEarthMixBucket = 100,
        GroovedTimberPost = 101,
        TimberFormworkBoard = 102,
        WoodenArchCentering = 103,
        SlidingEarthFormwork = 104,
        FloorJoistIronStrap = 105,
        PortlandCementBag = 106,
        FreshConcreteBucket = 107,
        SteelRebarBundle = 108,
        TimberWedgeShoringProp = 109,
        SteelAnchorBoltSet = 110,
        SteelHBeamColumn = 111,
        SteelGuyWireBrace = 112,
        SteelXBraceAndDeck = 113,
        IronTampingRod = 114,
        BlacksmithBoxSpannerAndDriftPin = 115,
        WroughtIronNail = 116,
        BentIronNail = 117,
        SimpleWoodenLadder = 118,

        // --- R1 Yeni Santiye Aletleri, Beton Karisimlari, Tasima Araclari ve Istasyonlar (119..147) ---
        WoodenFormworkMallet = 119,
        ResonanceCompactionStaff = 120,
        QuarryFeatherAndWedges = 121,
        BeltedWorkLantern = 122,
        TripodSiteFloodlight = 123,
        PozzolanaVolcanicAsh = 124,
        CrushedGravelAggregate = 125,
        CementClinkerNodule = 126,
        GrobetonLevelingBucket = 127,
        RomanPozzolanaConcreteBucket = 128,
        HydraulicResonanceConcreteBucket = 129,
        IronScrewJackProp = 130,
        BrickHod = 131,
        LogAndSteelCart = 132,
        SiteTarpaulinShed = 133,
        StrawShippingCrate = 134,
        HandQuernStone = 135,
        ConcreteMixingTrough = 136,
        MortarSlakingTrough = 137,
        SiteBrazier = 138,
        WaterwheelAssembly = 139,
        MechanicalAutoBellows = 140,
        ContinuousPaddleMixer = 141,
        HaulerCarryHook = 142,
        IronTongs = 143,
        WoodAsh = 144,
        BrickRubble = 145,
        ToolSledgehammer = 146,
        DemolitionChargeTNT = 147,

        // --- Bolum E: 1800'ler Mekanik/Buharli Motor, Kazan, Is Makinesi & Zaman Runleri (148..173) ---
        SteamRockDrill = 148,
        CoalChunk = 149,
        SteelIngot = 150,
        ForgedIronPlate = 151,
        MachinedShaftAxle = 152,
        RivetFastenerSet = 153,
        GearWheel = 154,
        SteamPiston = 155,
        PressureSafetyValve = 156,
        MechanicalRelayCoil = 157,
        SteamBoiler = 158,
        SteamEngineBlock = 159,
        TrackedChassisKit = 160,
        ExcavatorBoomAndBucket = 161,
        SteamExcavatorKit = 162,
        SteamTowerCraneKit = 163,
        SteamConcretePumpKit = 164,
        RopeSiteHoistKit = 165,
        DryingRuneStone = 166,
        FlameTimeRuneStone = 167,
        CoolingRuneStone = 168,
        BoilerRepairPatchKit = 169,
        LatheAndAnvilStation = 170,
        MechanicalAssemblyBench = 171,
        HeavyMachineryYardBay = 172,
        CopperWireSpool = 173
    }

    /// <summary>
    /// Envanter slotuna girmeyen ancak fiziksel tasima (PhysicalCarryState) icinde kimligi
    /// ve 1:1 olcusu korunan dunya nesneleri (1001..1007; ItemKindId == 0 yasagi icin!).
    /// </summary>
    public enum WorldPhysicalObjectId : ushort
    {
        None = 0,
        BrickMold1 = 1001,
        BrickMold4 = 1002,
        BrickMold6 = 1003,
        CurvedTileMold = 1004,
        EmptyWoodenPallet = 1005,
        HackBoard = 1006,
        CompositeDoorAssembly = 1007
    }

    /// <summary>
    /// Fiziksel tasima ergonomisi kipi (DEC-02 tek dogruluk kaynagi).
    /// </summary>
    public enum ItemCarryMode : byte
    {
        Pocket = 0,
        OneHandBucket = 1,
        TwoHandStack = 2,
        Shoulder = 3,
        CartOnly = 4,
        RemovedLegacyKit = 5
    }

    /// <summary>
    /// DOK4 §4.1 uyumlu ust-seviye tasima politikasi.
    /// </summary>
    public enum ItemCarryPolicy : byte
    {
        None = 0,
        PocketStackable = 1,
        ToolBelt = 2,
        PhysicalHandsOnly = 3,
        ShoulderOrTwoHanded = 4,
        RemovedLegacyKit = 5
    }

    /// <summary>
    /// [Q] Yavas birakma, [X] Yerlestirme ve [G] Acil birakma davranis kurali.
    /// </summary>
    public enum ItemDropRule : byte
    {
        WorldPhysicalItem = 0,
        SingleUnit2x2Stack = 1,
        UprightBucket = 2,
        FragileBreakable = 3,
        PlaceStationOrMold = 4,
        ContainerPreservePayload = 5
    }

    /// <summary>
    /// [F4]+[Tab] Yaratici Test Katalogu sekme sinifi (0 eksik garantisi icin).
    /// </summary>
    public enum CreativeCatalogTab : byte
    {
        None = 0,
        Blocks = 1,
        ToolsAndWeapons = 2,
        ArmorAndClothing = 3,
        PotionsAndScrolls = 4,
        NatureAndMetallurgy = 5,
        WeatherInstruments = 6,
        ArchitectureAndMachinery = 7
    }

    /// <summary>
    /// DOK4 §4.1 mantiksal katalog kategorisi (arama ve filtreleme icin).
    /// </summary>
    public enum ItemCatalogCategory : byte
    {
        ToolsAndWeapons = 0,
        RawResources = 1,
        TimberAndCarpentry = 2,
        MasonryAndClay = 3,
        ConcreteAndLime = 4,
        SteelAndForging = 5,
        StationsAndMachinery = 6,
        ArchitectureAndDoors = 7,
        ContainersAndLogistics = 8,
        FoodAndSurvival = 9
    }

    /// <summary>
    /// Esya semantik ozellik bayraklari (O(1) bit-maskesi sorgulari icin).
    /// </summary>
    [Flags]
    public enum ItemSemanticFlags : ushort
    {
        None = 0,
        IsBucket = 1 << 0,
        IsSackOrBulkPowder = 1 << 1,
        IsFuel = 1 << 2,
        IsMortarOrMudSealant = 1 << 3,
        IsFireStarter = 1 << 4,
        IsMoistureSensitive = 1 << 5,
        IsBrickHodLoadable = 1 << 6,
        IsCreativeVisible = 1 << 7,
        IsMoldStation = 1 << 8,
        IsContainer = 1 << 9,
        IsFragile = 1 << 10,
        IsRainSensitive = 1 << 11,
        IsRawTerrainCrystalMatter = 1 << 12
    }

    /// <summary>
    /// 3B dunya ve elde tutma (first-person) GLB / prosedurel gorsel politikasi.
    /// </summary>
    public enum ItemVisualPolicy : byte
    {
        GlbPreferred = 0,
        DedicatedProcedural = 1,
        SharedProcedural = 2,
        VoxelBlockCube = 3,
        RemovedKit = 4
    }

    /// <summary>
    /// 48x48 prosedurel ikon cizici arketipi (Stage1VisualHotbarAndInventoryUi icindeki
    /// 174-case switch blogunu tek tablo okumasina indirger).
    /// </summary>
    public enum ItemIconArchetype : byte
    {
        EmptyHand = 0,
        WeaponSword = 1,
        WeaponKatana = 2,
        WeaponGreatsword = 3,
        WeaponRapier = 4,
        MartialScroll = 5,
        Pickaxe = 6,
        Axe = 7,
        MicroChisel = 8,
        FluidFlask = 9,
        FluidBucket = 10,
        FluidCauldron = 11,
        VoxelCube = 12,
        OreChunk = 13,
        MetalIngot = 14,
        RoughStone = 15,
        LooseDirt = 16,
        Firewood = 17,
        Stick = 18,
        FlintStone = 19,
        PlantFiber = 20,
        KnappedAxeHead = 21,
        KnappedPickaxeHead = 22,
        KnappedKnifeBlade = 23,
        KnappedHammerHead = 24,
        LeafPile = 25,
        SoilMound = 26,
        StoneHammer = 27,
        RawMeat = 28,
        BurntMeat = 29,
        RawHide = 30,
        CharcoalChunk = 31,
        TuyerePipe = 32,
        LeatherBellows = 33,
        ClayCrucible = 34,
        BloomSponge = 35,
        WroughtIronBar = 36,
        SlagShard = 37,
        WoodenWheel = 38,
        ArmorHelmet = 39,
        ArmorChestplate = 40,
        ArmorVambrace = 41,
        ArmorGreaves = 42,
        PotionBottle = 43,
        Bandage = 44,
        CookedMeat = 45,
        WildBerries = 46,
        CleanWater = 47,
        Campfire = 48,
        StoneKiln = 49,
        ResonanceCrystal = 50,
        WindmillSail = 51,
        WildGrain = 52,
        FlourSack = 53,
        FluxPowder = 54,
        ClothTunic = 55,
        LeatherWindbreaker = 56,
        FurParka = 57,
        FurBoots = 58,
        LogDebarked = 59,
        TimberPlank = 60,
        TimberBeam = 61,
        WattlePanel = 62,
        AdobeBrick = 63,
        ChinkingMossClay = 64,
        LimestoneChunk = 65,
        QuicklimeBucket = 66,
        SlakedLimePaste = 67,
        MortarBucket = 68,
        AshlarBlock = 69,
        FiredBrick = 70,
        RoofTile = 71,
        IronHardware = 72,
        GlassPane = 73,
        ThatchBundle = 74,
        WoodShingle = 75,
        Trowel = 76,
        ChalkLine = 77,
        HandSaw = 78,
        MasonChisel = 79,
        Adze = 80,
        RopeAndPulley = 81,
        ScaffoldingKit = 82,
        PulleyCraneKit = 83,
        SimpleWoodenLadder = 84,
        DoorKit = 85,
        WindowKit = 86,
        StairKit = 87,
        FireplaceChimneyKit = 88,
        FurnitureKit = 89,
        Shovel = 90,
        EarthTamper = 91,
        PlumbAndLevel = 92,
        WoodenStake = 93,
        WoodenDowelPeg = 94,
        WroughtIronNail = 95,
        BentIronNail = 96,
        TemporaryWoodBrace = 97,
        GroovedTimberPost = 98,
        CobMudBall = 99,
        RammedEarthBucket = 100,
        FreshConcreteBucket = 101,
        PlywoodPanel = 102,
        WoodenArchCentering = 103,
        SlidingFormwork = 104,
        TelescopicProp = 105,
        FloorJoistStrap = 106,
        SteelRebarBundle = 107,
        SteelAnchorBolt = 108,
        SteelGuyWire = 109,
        PortlandCement = 110,
        CementClinker = 111,
        SteelHBeam = 112,
        SteelXBraceDeck = 113,
        TampingRod = 114,
        BoxSpanner = 115,
        Sledgehammer = 116,
        DemolitionTnt = 117,
        MachineryAccent = 118
    }
}
