#nullable enable
using System;
using Stratocraft.Contracts.Items;
using Stratocraft.Core.Logging;
using Stratocraft.Inventory.Data;
using Stratocraft.Inventory.Rendering;
using Stratocraft.Items;

namespace Stratocraft.Inventory.Systems
{
    /// <summary>
    /// DOK1 §2.1: Uc katmanli fiziksel tasima sinifi.
    /// </summary>
    public enum CarryTier : byte
    {
        PocketClothMat = 0,
        HandsAndArms = 1,
        ExternalWorldOnly = 2
    }

    /// <summary>
    /// DOK1 §2.2: Kilogram (kg) bazli 4 agirlik yuklenme bandi.
    /// </summary>
    public enum EncumbranceBand : byte
    {
        FreeUnder25 = 0,
        Slow25To45 = 1,
        Heavy45To60 = 2,
        ExhaustingOver60 = 3
    }

    /// <summary>
    /// DOK1 §2.4: Tekil esya basina tam kutle, katman ve santiye lojistik kapasite sozlesmesi.
    /// Faz 1: Tum alanlar dogrudan <see cref="MasterItemRegistry"/> uzerinden beslenir.
    /// </summary>
    public readonly struct ItemCarrySpec
    {
        public readonly ushort ItemKindId;
        public readonly string CanonicalName;
        public readonly float UnitMassKg;
        public readonly CarryTier CarryTier;
        public readonly ushort PocketMaxStack;
        public readonly ushort HandsMaxCount;
        public readonly ushort BrickHodMax;
        public readonly ushort WheelbarrowMax;
        public readonly ushort CartMax;
        public readonly ushort PalletMax;
        public readonly bool IsFragile;
        public readonly bool IsRainSensitive;
        public readonly bool IsRemovedOnSiteOnly;

        public ItemCarrySpec(
            ushort itemKindId,
            string canonicalName,
            float unitMassKg,
            CarryTier carryTier,
            ushort pocketMaxStack,
            ushort handsMaxCount,
            ushort brickHodMax,
            ushort wheelbarrowMax,
            ushort cartMax,
            ushort palletMax,
            bool isFragile = false,
            bool isRainSensitive = false,
            bool isRemovedOnSiteOnly = false)
        {
            ItemKindId = itemKindId;
            CanonicalName = canonicalName;
            UnitMassKg = unitMassKg;
            CarryTier = carryTier;
            PocketMaxStack = pocketMaxStack;
            HandsMaxCount = handsMaxCount;
            BrickHodMax = brickHodMax;
            WheelbarrowMax = wheelbarrowMax;
            CartMax = cartMax;
            PalletMax = palletMax;
            IsFragile = isFragile;
            IsRainSensitive = isRainSensitive;
            IsRemovedOnSiteOnly = isRemovedOnSiteOnly;
        }

        public bool IsValid => ItemKindId >= InventoryWeightAndEncumbranceSystem.MinItemKindId &&
                               ItemKindId <= InventoryWeightAndEncumbranceSystem.MaxItemKindId &&
                               !string.IsNullOrEmpty(CanonicalName);

        public bool AllowsPocketOrBackpack =>
            CarryTier == CarryTier.PocketClothMat &&
            PocketMaxStack > 0 &&
            !IsRemovedOnSiteOnly;
    }

    /// <summary>
    /// DOK1 §2.2: Oyuncu hareket, ziplama, sprint, dik merdiven, stamina ve kalori/su carpani anlik gorunumu (0-GC).
    /// </summary>
    public readonly struct EncumbranceSnapshot
    {
        public readonly EncumbranceBand Band;
        public readonly float SpeedMultiplier;
        public readonly float JumpMultiplier;
        public readonly bool SprintAllowed;
        public readonly bool LadderAllowed;
        public readonly float LadderSpeedMultiplier;
        public readonly float StaminaDrainMultiplier;
        public readonly float StaminaRegenMultiplier;
        public readonly float MetabolismMultiplier;
        public readonly float TotalCarriedMassKg;
        public readonly bool IsCreativeBypass;

        public EncumbranceSnapshot(
            EncumbranceBand band,
            float speedMultiplier,
            float jumpMultiplier,
            bool sprintAllowed,
            bool ladderAllowed,
            float ladderSpeedMultiplier,
            float staminaDrainMultiplier,
            float staminaRegenMultiplier,
            float metabolismMultiplier,
            float totalCarriedMassKg,
            bool isCreativeBypass)
        {
            Band = band;
            SpeedMultiplier = speedMultiplier;
            JumpMultiplier = jumpMultiplier;
            SprintAllowed = sprintAllowed;
            LadderAllowed = ladderAllowed;
            LadderSpeedMultiplier = ladderSpeedMultiplier;
            StaminaDrainMultiplier = staminaDrainMultiplier;
            StaminaRegenMultiplier = staminaRegenMultiplier;
            MetabolismMultiplier = metabolismMultiplier;
            TotalCarriedMassKg = totalCarriedMassKg;
            IsCreativeBypass = isCreativeBypass;
        }
    }

    /// <summary>
    /// Geriye uyumlu int sabit yonlendiricisi: Sifir bagimsiz sayisal deger icerir; tamami derleme aninda
    /// tek kaynak <see cref="InventoryItemKind"/> enum uyelerinden uretilir.
    /// </summary>
    public static class CanonicalInventoryItemIds
    {
        public const int Empty = (int)InventoryItemKind.Empty;
        public const int WeaponSword = (int)InventoryItemKind.WeaponSword;
        public const int ToolPickaxe = (int)InventoryItemKind.ToolPickaxe;
        public const int ToolAxe = (int)InventoryItemKind.ToolAxe;
        public const int ToolMicroChisel = (int)InventoryItemKind.ToolMicroChisel;
        public const int ToolFluidFlask = (int)InventoryItemKind.ToolFluidFlask;
        public const int VoxelBlock = (int)InventoryItemKind.VoxelBlock;
        public const int OreChunk = (int)InventoryItemKind.OreChunk;
        public const int MetalIngot = (int)InventoryItemKind.MetalIngot;
        public const int RoughStoneChunk = (int)InventoryItemKind.RoughStoneChunk;
        public const int LooseDirtClod = (int)InventoryItemKind.LooseDirtClod;
        public const int SplitFirewood = (int)InventoryItemKind.SplitFirewood;
        public const int Stick = (int)InventoryItemKind.Stick;
        public const int ArmorHelmet = (int)InventoryItemKind.ArmorHelmet;
        public const int ArmorChestplate = (int)InventoryItemKind.ArmorChestplate;
        public const int ArmorVambrace = (int)InventoryItemKind.ArmorVambrace;
        public const int ArmorGreaves = (int)InventoryItemKind.ArmorGreaves;
        public const int PotionHealth = (int)InventoryItemKind.PotionHealth;
        public const int PotionStamina = (int)InventoryItemKind.PotionStamina;
        public const int MedicalBandage = (int)InventoryItemKind.MedicalBandage;
        public const int FoodCookedMeat = (int)InventoryItemKind.FoodCookedMeat;
        public const int FoodWildBerries = (int)InventoryItemKind.FoodWildBerries;
        public const int FoodCleanWater = (int)InventoryItemKind.FoodCleanWater;
        public const int PlaceableCampfire = (int)InventoryItemKind.PlaceableCampfire;
        public const int ToolFluidBucket = (int)InventoryItemKind.ToolFluidBucket;
        public const int ToolFluidCauldron = (int)InventoryItemKind.ToolFluidCauldron;
        public const int FlintStone = (int)InventoryItemKind.FlintStone;
        public const int PlantFiber = (int)InventoryItemKind.PlantFiber;
        public const int KnappedAxeHead = (int)InventoryItemKind.KnappedAxeHead;
        public const int KnappedPickaxeHead = (int)InventoryItemKind.KnappedPickaxeHead;
        public const int KnappedKnifeBlade = (int)InventoryItemKind.KnappedKnifeBlade;
        public const int PlaceableStoneKiln = (int)InventoryItemKind.PlaceableStoneKiln;
        public const int LeafPile = (int)InventoryItemKind.LeafPile;
        public const int ClayLump = (int)InventoryItemKind.ClayLump;
        public const int SandPile = (int)InventoryItemKind.SandPile;
        public const int KnappedHammerHead = (int)InventoryItemKind.KnappedHammerHead;
        public const int ToolStoneHammer = (int)InventoryItemKind.ToolStoneHammer;
        public const int FoodRawMeat = (int)InventoryItemKind.FoodRawMeat;
        public const int FoodBurntMeat = (int)InventoryItemKind.FoodBurntMeat;
        public const int RawHide = (int)InventoryItemKind.RawHide;
        public const int CharcoalChunk = (int)InventoryItemKind.CharcoalChunk;
        public const int RoastedOreChunk = (int)InventoryItemKind.RoastedOreChunk;
        public const int CrushedOrePowder = (int)InventoryItemKind.CrushedOrePowder;
        public const int ClayTuyerePipe = (int)InventoryItemKind.ClayTuyerePipe;
        public const int LeatherBellows = (int)InventoryItemKind.LeatherBellows;
        public const int ClayCruciblePot = (int)InventoryItemKind.ClayCruciblePot;
        public const int IronBloomSponge = (int)InventoryItemKind.IronBloomSponge;
        public const int WroughtIronBar = (int)InventoryItemKind.WroughtIronBar;
        public const int SlagShard = (int)InventoryItemKind.SlagShard;
        public const int WoodenWheel = (int)InventoryItemKind.WoodenWheel;
        public const int ResonanceCrystal = (int)InventoryItemKind.ResonanceCrystal;
        public const int WindmillSailPanel = (int)InventoryItemKind.WindmillSailPanel;
        public const int WildGrainBundle = (int)InventoryItemKind.WildGrainBundle;
        public const int MilledFlour = (int)InventoryItemKind.MilledFlour;
        public const int CrushedFluxPowder = (int)InventoryItemKind.CrushedFluxPowder;
        public const int WovenClothTunic = (int)InventoryItemKind.WovenClothTunic;
        public const int OiledLeatherWindbreaker = (int)InventoryItemKind.OiledLeatherWindbreaker;
        public const int HeavyFurWinterParka = (int)InventoryItemKind.HeavyFurWinterParka;
        public const int FurLinedWinterBoots = (int)InventoryItemKind.FurLinedWinterBoots;
        public const int WeaponKatana = (int)InventoryItemKind.WeaponKatana;
        public const int WeaponGreatsword = (int)InventoryItemKind.WeaponGreatsword;
        public const int WeaponRapier = (int)InventoryItemKind.WeaponRapier;
        public const int ScrollMartialStance = (int)InventoryItemKind.ScrollMartialStance;
        public const int LogDebarked = (int)InventoryItemKind.LogDebarked;
        public const int TimberPlank = (int)InventoryItemKind.TimberPlank;
        public const int TimberBeam = (int)InventoryItemKind.TimberBeam;
        public const int WattlePanel = (int)InventoryItemKind.WattlePanel;
        public const int AdobeBrick = (int)InventoryItemKind.AdobeBrick;
        public const int ChinkingMossClay = (int)InventoryItemKind.ChinkingMossClay;
        public const int LimestoneChunk = (int)InventoryItemKind.LimestoneChunk;
        public const int QuicklimePowder = (int)InventoryItemKind.QuicklimePowder;
        public const int SlakedLimePaste = (int)InventoryItemKind.SlakedLimePaste;
        public const int MortarBucket = (int)InventoryItemKind.MortarBucket;
        public const int AshlarBlock = (int)InventoryItemKind.AshlarBlock;
        public const int FiredBrick = (int)InventoryItemKind.FiredBrick;
        public const int RoofTile = (int)InventoryItemKind.RoofTile;
        public const int IronHardware = (int)InventoryItemKind.IronHardware;
        public const int GlassPane = (int)InventoryItemKind.GlassPane;
        public const int ThatchBundle = (int)InventoryItemKind.ThatchBundle;
        public const int WoodShingle = (int)InventoryItemKind.WoodShingle;
        public const int ToolTrowel = (int)InventoryItemKind.ToolTrowel;
        public const int ToolChalkLine = (int)InventoryItemKind.ToolChalkLine;
        public const int ToolHandSaw = (int)InventoryItemKind.ToolHandSaw;
        public const int ToolMasonChisel = (int)InventoryItemKind.ToolMasonChisel;
        public const int ToolAdze = (int)InventoryItemKind.ToolAdze;
        public const int RopeAndPulley = (int)InventoryItemKind.RopeAndPulley;
        public const int ModularScaffoldingKit = (int)InventoryItemKind.ModularScaffoldingKit;
        public const int PulleyCraneKit = (int)InventoryItemKind.PulleyCraneKit;
        public const int DoorKit = (int)InventoryItemKind.DoorKit;
        public const int WindowKit = (int)InventoryItemKind.WindowKit;
        public const int StairKit = (int)InventoryItemKind.StairKit;
        public const int FireplaceChimneyKit = (int)InventoryItemKind.FireplaceChimneyKit;
        public const int InteriorFurnitureKit = (int)InventoryItemKind.InteriorFurnitureKit;
        public const int ToolShovel = (int)InventoryItemKind.ToolShovel;
        public const int ToolEarthTamper = (int)InventoryItemKind.ToolEarthTamper;
        public const int ToolPlumbAndLevel = (int)InventoryItemKind.ToolPlumbAndLevel;
        public const int WoodenStake = (int)InventoryItemKind.WoodenStake;
        public const int WoodenDowelPeg = (int)InventoryItemKind.WoodenDowelPeg;
        public const int TemporaryWoodBrace = (int)InventoryItemKind.TemporaryWoodBrace;
        public const int CobMudBall = (int)InventoryItemKind.CobMudBall;
        public const int RammedEarthMixBucket = (int)InventoryItemKind.RammedEarthMixBucket;
        public const int GroovedTimberPost = (int)InventoryItemKind.GroovedTimberPost;
        public const int TimberFormworkBoard = (int)InventoryItemKind.TimberFormworkBoard;
        public const int WoodenArchCentering = (int)InventoryItemKind.WoodenArchCentering;
        public const int SlidingEarthFormwork = (int)InventoryItemKind.SlidingEarthFormwork;
        public const int FloorJoistIronStrap = (int)InventoryItemKind.FloorJoistIronStrap;
        public const int PortlandCementBag = (int)InventoryItemKind.PortlandCementBag;
        public const int FreshConcreteBucket = (int)InventoryItemKind.FreshConcreteBucket;
        public const int SteelRebarBundle = (int)InventoryItemKind.SteelRebarBundle;
        public const int TimberWedgeShoringProp = (int)InventoryItemKind.TimberWedgeShoringProp;
        public const int SteelAnchorBoltSet = (int)InventoryItemKind.SteelAnchorBoltSet;
        public const int SteelHBeamColumn = (int)InventoryItemKind.SteelHBeamColumn;
        public const int SteelGuyWireBrace = (int)InventoryItemKind.SteelGuyWireBrace;
        public const int SteelXBraceAndDeck = (int)InventoryItemKind.SteelXBraceAndDeck;
        public const int IronTampingRod = (int)InventoryItemKind.IronTampingRod;
        public const int BlacksmithBoxSpannerAndDriftPin = (int)InventoryItemKind.BlacksmithBoxSpannerAndDriftPin;
        public const int WroughtIronNail = (int)InventoryItemKind.WroughtIronNail;
        public const int BentIronNail = (int)InventoryItemKind.BentIronNail;
        public const int SimpleWoodenLadder = (int)InventoryItemKind.SimpleWoodenLadder;
        public const int WoodenFormworkMallet = (int)InventoryItemKind.WoodenFormworkMallet;
        public const int ResonanceCompactionStaff = (int)InventoryItemKind.ResonanceCompactionStaff;
        public const int QuarryFeatherAndWedges = (int)InventoryItemKind.QuarryFeatherAndWedges;
        public const int BeltedWorkLantern = (int)InventoryItemKind.BeltedWorkLantern;
        public const int TripodSiteFloodlight = (int)InventoryItemKind.TripodSiteFloodlight;
        public const int PozzolanaVolcanicAsh = (int)InventoryItemKind.PozzolanaVolcanicAsh;
        public const int CrushedGravelAggregate = (int)InventoryItemKind.CrushedGravelAggregate;
        public const int CementClinkerNodule = (int)InventoryItemKind.CementClinkerNodule;
        public const int GrobetonLevelingBucket = (int)InventoryItemKind.GrobetonLevelingBucket;
        public const int RomanPozzolanaConcreteBucket = (int)InventoryItemKind.RomanPozzolanaConcreteBucket;
        public const int HydraulicResonanceConcreteBucket = (int)InventoryItemKind.HydraulicResonanceConcreteBucket;
        public const int IronScrewJackProp = (int)InventoryItemKind.IronScrewJackProp;
        public const int BrickHod = (int)InventoryItemKind.BrickHod;
        public const int LogAndSteelCart = (int)InventoryItemKind.LogAndSteelCart;
        public const int SiteTarpaulinShed = (int)InventoryItemKind.SiteTarpaulinShed;
        public const int StrawShippingCrate = (int)InventoryItemKind.StrawShippingCrate;
        public const int HandQuernStone = (int)InventoryItemKind.HandQuernStone;
        public const int ConcreteMixingTrough = (int)InventoryItemKind.ConcreteMixingTrough;
        public const int MortarSlakingTrough = (int)InventoryItemKind.MortarSlakingTrough;
        public const int SiteBrazier = (int)InventoryItemKind.SiteBrazier;
        public const int WaterwheelAssembly = (int)InventoryItemKind.WaterwheelAssembly;
        public const int MechanicalAutoBellows = (int)InventoryItemKind.MechanicalAutoBellows;
        public const int ContinuousPaddleMixer = (int)InventoryItemKind.ContinuousPaddleMixer;
        public const int HaulerCarryHook = (int)InventoryItemKind.HaulerCarryHook;
        public const int IronTongs = (int)InventoryItemKind.IronTongs;
        public const int WoodAsh = (int)InventoryItemKind.WoodAsh;
        public const int BrickRubble = (int)InventoryItemKind.BrickRubble;
        public const int ToolSledgehammer = (int)InventoryItemKind.ToolSledgehammer;
        public const int DemolitionChargeTNT = (int)InventoryItemKind.DemolitionChargeTNT;
        public const int SteamRockDrill = (int)InventoryItemKind.SteamRockDrill;
        public const int CoalChunk = (int)InventoryItemKind.CoalChunk;
        public const int SteelIngot = (int)InventoryItemKind.SteelIngot;
        public const int ForgedIronPlate = (int)InventoryItemKind.ForgedIronPlate;
        public const int MachinedShaftAxle = (int)InventoryItemKind.MachinedShaftAxle;
        public const int RivetFastenerSet = (int)InventoryItemKind.RivetFastenerSet;
        public const int GearWheel = (int)InventoryItemKind.GearWheel;
        public const int SteamPiston = (int)InventoryItemKind.SteamPiston;
        public const int PressureSafetyValve = (int)InventoryItemKind.PressureSafetyValve;
        public const int MechanicalRelayCoil = (int)InventoryItemKind.MechanicalRelayCoil;
        public const int SteamBoiler = (int)InventoryItemKind.SteamBoiler;
        public const int SteamEngineBlock = (int)InventoryItemKind.SteamEngineBlock;
        public const int TrackedChassisKit = (int)InventoryItemKind.TrackedChassisKit;
        public const int ExcavatorBoomAndBucket = (int)InventoryItemKind.ExcavatorBoomAndBucket;
        public const int SteamExcavatorKit = (int)InventoryItemKind.SteamExcavatorKit;
        public const int SteamTowerCraneKit = (int)InventoryItemKind.SteamTowerCraneKit;
        public const int SteamConcretePumpKit = (int)InventoryItemKind.SteamConcretePumpKit;
        public const int RopeSiteHoistKit = (int)InventoryItemKind.RopeSiteHoistKit;
        public const int DryingRuneStone = (int)InventoryItemKind.DryingRuneStone;
        public const int FlameTimeRuneStone = (int)InventoryItemKind.FlameTimeRuneStone;
        public const int CoolingRuneStone = (int)InventoryItemKind.CoolingRuneStone;
        public const int BoilerRepairPatchKit = (int)InventoryItemKind.BoilerRepairPatchKit;
        public const int LatheAndAnvilStation = (int)InventoryItemKind.LatheAndAnvilStation;
        public const int MechanicalAssemblyBench = (int)InventoryItemKind.MechanicalAssemblyBench;
        public const int HeavyMachineryYardBay = (int)InventoryItemKind.HeavyMachineryYardBay;
        public const int CopperWireSpool = (int)InventoryItemKind.CopperWireSpool;
    }

    /// <summary>
    /// Faz 1: 3-Katmanli fiziksel tasima ekonomisi, 35.0 kg sirt cantasi tavani ve 4 kilogram yuklenme bandi.
    /// Tum agirlik, istif ve arketip verilerini sifir cift tablo ile dogrudan <see cref="MasterItemRegistry"/> uzerinden okur.
    /// </summary>
    public static class InventoryWeightAndEncumbranceSystem
    {
        public const string LogTagCarry = "[R1-CARRY]";
        public const string LogTagWeight = "[R1-WEIGHT]";

        public const int MinItemKindId = MasterItemRegistry.MinItemKindId;
        public const int MaxLegacyItemKindId = 118;
        public const int MaxItemKindId = MasterItemRegistry.MaxItemKindId;
        public const int CreativeFallbackPocketStack = 64;

        public const float BackpackMaxMassKg = 35.0f;
        public const float FreeBandMaxMassKg = 25.0f;
        public const float SlowBandMaxMassKg = 45.0f;
        public const float HeavyBandMaxMassKg = 60.0f;
        public const float NearLockExhaustingMassKg = 85.0f;
        public const float HudReferenceMaxMassKg = 60.0f;

        private static readonly ItemCarrySpec s_FullFluidFlaskSpec = new ItemCarrySpec(
            (ushort)InventoryItemKind.ToolFluidFlask,
            "ToolFluidFlask_Full",
            unitMassKg: 1.30f,
            CarryTier.PocketClothMat,
            pocketMaxStack: 1,
            handsMaxCount: 1,
            brickHodMax: 0,
            wheelbarrowMax: 24,
            cartMax: 0,
            palletMax: 0);

        private static readonly ItemCarrySpec s_FullFluidBucketSpec = new ItemCarrySpec(
            (ushort)InventoryItemKind.ToolFluidBucket,
            "ToolFluidBucket_Full",
            unitMassKg: 14.00f,
            CarryTier.HandsAndArms,
            pocketMaxStack: 0,
            handsMaxCount: 2,
            brickHodMax: 2,
            wheelbarrowMax: 8,
            cartMax: 0,
            palletMax: 16);

        private static readonly ItemCarrySpec[] s_SpecsById = ProjectFromMasterItemRegistry();
        private static readonly string[] s_CachedTierBlockedBackpackReasons = BuildCachedTierBlockedReasons(isHotbar: false);
        private static readonly string[] s_CachedTierBlockedHotbarReasons = BuildCachedTierBlockedReasons(isHotbar: true);
        private static readonly string[] s_CachedRemovedKitReasons = BuildCachedRemovedKitReasons();
        private static readonly string s_FullFluidBucketBackpackRejectReason =
            FormatTierBlockedReason(in s_FullFluidBucketSpec, isHotbar: false);
        private static readonly string s_FullFluidBucketHotbarRejectReason =
            FormatTierBlockedReason(in s_FullFluidBucketSpec, isHotbar: true);

        public static bool TryGetCarrySpec(int itemKindId, out ItemCarrySpec spec) =>
            TryGetCarrySpec(itemKindId, subId: 0, out spec);

        public static bool TryGetCarrySpec(int itemKindId, int subId, out ItemCarrySpec spec)
        {
            if (itemKindId < MinItemKindId || itemKindId > MaxItemKindId)
            {
                spec = default;
                return false;
            }

            if (subId != 0)
            {
                if (itemKindId == (int)InventoryItemKind.ToolFluidFlask)
                {
                    spec = s_FullFluidFlaskSpec;
                    return true;
                }

                if (itemKindId == (int)InventoryItemKind.ToolFluidBucket)
                {
                    spec = s_FullFluidBucketSpec;
                    return true;
                }
            }

            spec = s_SpecsById[itemKindId];
            return spec.IsValid;
        }

        public static ItemCarrySpec GetCarrySpec(int itemKindId, int subId = 0) =>
            TryGetCarrySpec(itemKindId, subId, out ItemCarrySpec spec) ? spec : default;

        public static float GetUnitMassKg(int itemKindId, int subId = 0) =>
            MasterItemRegistry.GetUnitMassKg(itemKindId, subId);

        public static float ComputeSlotMassKg(int itemKindId, int subId, int count)
        {
            if (count <= 0 || itemKindId < MinItemKindId || itemKindId > MaxItemKindId)
                return 0f;

            return MasterItemRegistry.GetUnitMassKg(itemKindId, subId) * count;
        }

        public static int GetPocketMaxStack(int itemKindId, int subId = 0, bool isCreativeMode = false)
        {
            if (!TryGetCarrySpec(itemKindId, subId, out ItemCarrySpec spec))
                return 0;

            if (spec.IsRemovedOnSiteOnly && !isCreativeMode)
                return 0;

            if (IsStrictlyPhysicalCarryOnly(itemKindId, subId))
                return 0;

            if (isCreativeMode)
            {
                return spec.PocketMaxStack > 0
                    ? spec.PocketMaxStack
                    : CreativeFallbackPocketStack;
            }

            return spec.AllowsPocketOrBackpack ? spec.PocketMaxStack : 0;
        }

        public static bool IsStrictlyPhysicalCarryOnly(int itemKindId, int subId = 0) =>
            MasterItemRegistry.IsPhysicalOnlyCarryRaw(itemKindId, subId);

        public static PhysicalItemArchetype ResolveDefaultArchetype(int itemKindId)
        {
            if (itemKindId < MinItemKindId || itemKindId > MaxItemKindId)
                return PhysicalItemArchetype.None;

            return (PhysicalItemArchetype)MasterItemRegistry.GetByRawId((ushort)itemKindId).PhysicalArchetypeId;
        }

        public static EncumbranceSnapshot ComputeEncumbrance(float totalCarriedMassKg, bool isCreativeMode)
        {
            float clampedMass = totalCarriedMassKg < 0f || float.IsNaN(totalCarriedMassKg)
                ? 0f
                : totalCarriedMassKg;

            if (isCreativeMode)
            {
                return new EncumbranceSnapshot(
                    band: EncumbranceBand.FreeUnder25,
                    speedMultiplier: 1.0f,
                    jumpMultiplier: 1.0f,
                    sprintAllowed: true,
                    ladderAllowed: true,
                    ladderSpeedMultiplier: 1.0f,
                    staminaDrainMultiplier: 1.0f,
                    staminaRegenMultiplier: 1.0f,
                    metabolismMultiplier: 1.0f,
                    totalCarriedMassKg: clampedMass,
                    isCreativeBypass: true);
            }

            if (clampedMass < FreeBandMaxMassKg)
            {
                return new EncumbranceSnapshot(
                    band: EncumbranceBand.FreeUnder25,
                    speedMultiplier: 1.0f,
                    jumpMultiplier: 1.0f,
                    sprintAllowed: true,
                    ladderAllowed: true,
                    ladderSpeedMultiplier: 1.0f,
                    staminaDrainMultiplier: 1.0f,
                    staminaRegenMultiplier: 1.0f,
                    metabolismMultiplier: 1.0f,
                    totalCarriedMassKg: clampedMass,
                    isCreativeBypass: false);
            }

            if (clampedMass < SlowBandMaxMassKg)
            {
                return new EncumbranceSnapshot(
                    band: EncumbranceBand.Slow25To45,
                    speedMultiplier: 0.85f,
                    jumpMultiplier: 0.80f,
                    sprintAllowed: true,
                    ladderAllowed: true,
                    ladderSpeedMultiplier: 1.0f,
                    staminaDrainMultiplier: 1.35f,
                    staminaRegenMultiplier: 0.85f,
                    metabolismMultiplier: 1.8f,
                    totalCarriedMassKg: clampedMass,
                    isCreativeBypass: false);
            }

            if (clampedMass <= HeavyBandMaxMassKg)
            {
                return new EncumbranceSnapshot(
                    band: EncumbranceBand.Heavy45To60,
                    speedMultiplier: 0.62f,
                    jumpMultiplier: 0.50f,
                    sprintAllowed: false,
                    ladderAllowed: true,
                    ladderSpeedMultiplier: 0.55f,
                    staminaDrainMultiplier: 1.90f,
                    staminaRegenMultiplier: 0.55f,
                    metabolismMultiplier: 2.4f,
                    totalCarriedMassKg: clampedMass,
                    isCreativeBypass: false);
            }

            float exhaustingSpeed = clampedMass > NearLockExhaustingMassKg ? 0.15f : 0.35f;
            return new EncumbranceSnapshot(
                band: EncumbranceBand.ExhaustingOver60,
                speedMultiplier: exhaustingSpeed,
                jumpMultiplier: 0.0f,
                sprintAllowed: false,
                ladderAllowed: false,
                ladderSpeedMultiplier: 0.0f,
                staminaDrainMultiplier: 2.60f,
                staminaRegenMultiplier: 0.25f,
                metabolismMultiplier: 3.0f,
                totalCarriedMassKg: clampedMass,
                isCreativeBypass: false);
        }

        public static bool CanInsertIntoBagOrHotbar(
            int itemKindId,
            int subId,
            int currentQty,
            int addQty,
            float currentBagMassKg,
            bool isCreativeMode,
            bool isHotbar,
            out string rejectReason) =>
            EvaluateInsertIntoBagOrHotbar(
                itemKindId,
                subId,
                currentQty,
                addQty,
                currentBagMassKg,
                isCreativeMode,
                isHotbar,
                emitDiagnosticLog: true,
                out rejectReason);

        public static bool EvaluateInsertIntoBagOrHotbar(
            int itemKindId,
            int subId,
            int currentQty,
            int addQty,
            float currentBagMassKg,
            bool isCreativeMode,
            bool isHotbar,
            bool emitDiagnosticLog,
            out string rejectReason)
        {
            string targetContainer = isHotbar ? "Hotbar" : "Backpack";
            if (!TryGetCarrySpec(itemKindId, subId, out ItemCarrySpec spec))
            {
                rejectReason = emitDiagnosticLog
                    ? $"Gecersiz esya kimligi (ID={itemKindId})."
                    : "Gecersiz esya kimligi.";
                if (emitDiagnosticLog)
                {
                    RevisionDiagnosticLogger.LogAnomaly(
                        LogTagCarry,
                        nameof(CanInsertIntoBagOrHotbar),
                        $"DECISION=REJECT reason=InvalidItemKind id={itemKindId} subId={subId} addQty={addQty} target={targetContainer}");
                }
                return false;
            }

            if (addQty <= 0 || currentQty < 0)
            {
                rejectReason = emitDiagnosticLog
                    ? $"Gecersiz esya adedi (current={currentQty}, add={addQty})."
                    : "Gecersiz esya adedi.";
                if (emitDiagnosticLog)
                {
                    RevisionDiagnosticLogger.LogAnomaly(
                        LogTagCarry,
                        nameof(CanInsertIntoBagOrHotbar),
                        $"DECISION=REJECT reason=InvalidQuantity item={spec.CanonicalName}(#{itemKindId}) currentQty={currentQty} addQty={addQty} target={targetContainer}");
                }
                return false;
            }

            float safeBagMassBefore = currentBagMassKg < 0f || float.IsNaN(currentBagMassKg) ? 0f : currentBagMassKg;
            float addedMassKg = spec.UnitMassKg * addQty;
            float projectedBagMassKg = safeBagMassBefore + addedMassKg;

            if (spec.IsRemovedOnSiteOnly && !isCreativeMode)
            {
                rejectReason = s_CachedRemovedKitReasons[itemKindId];
                if (emitDiagnosticLog)
                {
                    RevisionDiagnosticLogger.LogEvent(
                        LogTagCarry,
                        nameof(CanInsertIntoBagOrHotbar),
                        $"DECISION=REJECT reason=RemovedMagicKitOnSiteOnly item={spec.CanonicalName}(#{itemKindId},sub={subId}) tier={spec.CarryTier} target={targetContainer} creative=false");
                }
                return false;
            }

            if (IsStrictlyPhysicalCarryOnly(itemKindId, subId))
            {
                if (subId != 0 && itemKindId == (int)InventoryItemKind.ToolFluidBucket)
                {
                    rejectReason = isHotbar ? s_FullFluidBucketHotbarRejectReason : s_FullFluidBucketBackpackRejectReason;
                }
                else
                {
                    rejectReason = isHotbar
                        ? s_CachedTierBlockedHotbarReasons[itemKindId]
                        : s_CachedTierBlockedBackpackReasons[itemKindId];
                }

                if (emitDiagnosticLog)
                {
                    RevisionDiagnosticLogger.LogEvent(
                        LogTagCarry,
                        nameof(CanInsertIntoBagOrHotbar),
                        $"DECISION=REJECT reason=TierBlockedFromBag item={spec.CanonicalName}(#{itemKindId},sub={subId}) tier={spec.CarryTier} unitKg={spec.UnitMassKg:F2} pocketMax={spec.PocketMaxStack} addQty={addQty} bagKgBefore={safeBagMassBefore:F2}/{BackpackMaxMassKg:F1} target={targetContainer} creative={(isCreativeMode ? "true" : "false")}");
                }
                return false;
            }

            if (isCreativeMode)
            {
                rejectReason = string.Empty;
                if (emitDiagnosticLog && !isHotbar && projectedBagMassKg > BackpackMaxMassKg + 1e-4f)
                {
                    RevisionDiagnosticLogger.LogEvent(
                        LogTagCarry,
                        nameof(CanInsertIntoBagOrHotbar),
                        $"DECISION=ALLOW_CREATIVE_BYPASS item={spec.CanonicalName}(#{itemKindId},sub={subId}) tier={spec.CarryTier} addQty={addQty} bagKgBefore={safeBagMassBefore:F2} bagKgAfter={projectedBagMassKg:F2} target={targetContainer} creative=true");
                }
                return true;
            }

            int projectedSlotQty = currentQty + addQty;
            if (projectedSlotQty > spec.PocketMaxStack)
            {
                rejectReason = emitDiagnosticLog
                    ? $"{spec.CanonicalName} yuva istif siniri asildi ({projectedSlotQty}/{spec.PocketMaxStack})."
                    : "Yuva istif siniri asildi.";
                if (emitDiagnosticLog)
                {
                    RevisionDiagnosticLogger.LogEvent(
                        LogTagCarry,
                        nameof(CanInsertIntoBagOrHotbar),
                        $"DECISION=REJECT reason=PocketStackOverflow item={spec.CanonicalName}(#{itemKindId},sub={subId}) currentQty={currentQty} addQty={addQty} projectedQty={projectedSlotQty} pocketMax={spec.PocketMaxStack} bagKgBefore={safeBagMassBefore:F2}/{BackpackMaxMassKg:F1} target={targetContainer} creative=false");
                }
                return false;
            }

            if (projectedBagMassKg > BackpackMaxMassKg + 1e-4f)
            {
                string containerCapLabel = isHotbar ? "Kemer/Sirt cantasi" : "Sirt cantasi";
                rejectReason = emitDiagnosticLog
                    ? $"{containerCapLabel} {BackpackMaxMassKg:F1} kg kutle tavanini asti ({projectedBagMassKg:F1}/{BackpackMaxMassKg:F1} kg)! El arabasi veya santiye paleti kullanin."
                    : "Sirt cantasi 35.0 kg kutle tavanini asti! El arabasi veya santiye paleti kullanin.";
                if (emitDiagnosticLog)
                {
                    RevisionDiagnosticLogger.LogEvent(
                        LogTagCarry,
                        nameof(CanInsertIntoBagOrHotbar),
                        $"DECISION=REJECT reason=BackpackMassCapExceeded item={spec.CanonicalName}(#{itemKindId},sub={subId}) unitKg={spec.UnitMassKg:F2} addQty={addQty} bagKgBefore={safeBagMassBefore:F2} bagKgAfter={projectedBagMassKg:F2} maxBagKg={BackpackMaxMassKg:F1} target={targetContainer} creative=false");
                }
                return false;
            }

            rejectReason = string.Empty;
            return true;
        }

        private static string FormatTierBlockedReason(in ItemCarrySpec spec, bool isHotbar)
        {
            string containerTr = isHotbar ? "kemer yuvasina (Hotbar)" : "sirt cantasina (Backpack)";
            return $"{spec.CanonicalName} ({spec.UnitMassKg:F1} kg, {spec.CarryTier}) {containerTr} (maks 35.0 kg cep/canta sistemi) sigmaz! El arabasi, omuz veya santiye paleti kullanin.";
        }

        private static string[] BuildCachedTierBlockedReasons(bool isHotbar)
        {
            var reasons = new string[MaxItemKindId + 1];
            for (int id = 0; id <= MaxItemKindId; id++)
            {
                ItemCarrySpec spec = s_SpecsById[id];
                reasons[id] = spec.IsValid ? FormatTierBlockedReason(in spec, isHotbar) : string.Empty;
            }
            return reasons;
        }

        private static string[] BuildCachedRemovedKitReasons()
        {
            var reasons = new string[MaxItemKindId + 1];
            for (int id = 0; id <= MaxItemKindId; id++)
            {
                ItemCarrySpec spec = s_SpecsById[id];
                reasons[id] = spec.IsValid
                    ? $"{spec.CanonicalName}: Sihirli cep kiti kaldirildi; santiyede yerinde insa edilmelidir."
                    : string.Empty;
            }
            return reasons;
        }

        private static ItemCarrySpec[] ProjectFromMasterItemRegistry()
        {
            var t = new ItemCarrySpec[MaxItemKindId + 1];
            for (int id = MinItemKindId; id <= MaxItemKindId; id++)
            {
                ref readonly MasterItemDefinition def = ref MasterItemRegistry.GetByRawId((ushort)id);
                t[id] = new ItemCarrySpec(
                    itemKindId: def.RawId,
                    canonicalName: def.CanonicalKey,
                    unitMassKg: def.UnitMassKg,
                    carryTier: (CarryTier)def.CarryTierCode,
                    pocketMaxStack: def.PocketMaxStack,
                    handsMaxCount: def.HandsMaxCount,
                    brickHodMax: def.BrickHodMax,
                    wheelbarrowMax: def.WheelbarrowMax,
                    cartMax: def.CartMax,
                    palletMax: def.PalletMax,
                    isFragile: def.IsFragile,
                    isRainSensitive: def.IsRainSensitive,
                    isRemovedOnSiteOnly: def.IsRemovedKit);
            }
            return t;
        }
    }
}
