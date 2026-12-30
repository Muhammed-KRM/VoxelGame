#nullable enable
using System;
using Stratocraft.Core.Logging;
using Stratocraft.Inventory.Data;
using Stratocraft.Inventory.Rendering;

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
    /// Unity-bagimsiz (.NET 10 ve Character katmani tarafindan ortak kullanilan) kanonik InventoryItemKind sabitleri (1..142).
    /// 4 anakronizm yerinde (in-place: 102, 109, 114, 115) degistirilmis, 24 yeni esya 119..142 araligina eklenmistir.
    /// </summary>
    public static class CanonicalInventoryItemIds
    {
        public const int Empty = 0;
        public const int WeaponSword = 1;
        public const int ToolPickaxe = 2;
        public const int ToolAxe = 3;
        public const int ToolMicroChisel = 4;
        public const int ToolFluidFlask = 5;
        public const int VoxelBlock = 6;
        public const int OreChunk = 7;
        public const int MetalIngot = 8;
        public const int RoughStoneChunk = 9;
        public const int LooseDirtClod = 10;
        public const int SplitFirewood = 11;
        public const int Stick = 12;
        public const int ArmorHelmet = 13;
        public const int ArmorChestplate = 14;
        public const int ArmorVambrace = 15;
        public const int ArmorGreaves = 16;
        public const int PotionHealth = 17;
        public const int PotionStamina = 18;
        public const int MedicalBandage = 19;
        public const int FoodCookedMeat = 20;
        public const int FoodWildBerries = 21;
        public const int FoodCleanWater = 22;
        public const int PlaceableCampfire = 23;
        public const int ToolFluidBucket = 24;
        public const int ToolFluidCauldron = 25;
        public const int FlintStone = 26;
        public const int PlantFiber = 27;
        public const int KnappedAxeHead = 28;
        public const int KnappedPickaxeHead = 29;
        public const int KnappedKnifeBlade = 30;
        public const int PlaceableStoneKiln = 31;
        public const int LeafPile = 32;
        public const int ClayLump = 33;
        public const int SandPile = 34;
        public const int KnappedHammerHead = 35;
        public const int ToolStoneHammer = 36;
        public const int FoodRawMeat = 37;
        public const int FoodBurntMeat = 38;
        public const int RawHide = 39;
        public const int CharcoalChunk = 40;
        public const int RoastedOreChunk = 41;
        public const int CrushedOrePowder = 42;
        public const int ClayTuyerePipe = 43;
        public const int LeatherBellows = 44;
        public const int ClayCruciblePot = 45;
        public const int IronBloomSponge = 46;
        public const int WroughtIronBar = 47;
        public const int SlagShard = 48;
        public const int WoodenWheel = 49;
        public const int ResonanceCrystal = 50;
        public const int WindmillSailPanel = 51;
        public const int WildGrainBundle = 52;
        public const int MilledFlour = 53;
        public const int CrushedFluxPowder = 54;
        public const int WovenClothTunic = 55;
        public const int OiledLeatherWindbreaker = 56;
        public const int HeavyFurWinterParka = 57;
        public const int FurLinedWinterBoots = 58;
        public const int WeaponKatana = 59;
        public const int WeaponGreatsword = 60;
        public const int WeaponRapier = 61;
        public const int ScrollMartialStance = 62;
        public const int LogDebarked = 63;
        public const int TimberPlank = 64;
        public const int TimberBeam = 65;
        public const int WattlePanel = 66;
        public const int AdobeBrick = 67;
        public const int ChinkingMossClay = 68;
        public const int LimestoneChunk = 69;
        public const int QuicklimePowder = 70;
        public const int SlakedLimePaste = 71;
        public const int MortarBucket = 72;
        public const int AshlarBlock = 73;
        public const int FiredBrick = 74;
        public const int RoofTile = 75;
        public const int IronHardware = 76;
        public const int GlassPane = 77;
        public const int ThatchBundle = 78;
        public const int WoodShingle = 79;
        public const int ToolTrowel = 80;
        public const int ToolChalkLine = 81;
        public const int ToolHandSaw = 82;
        public const int ToolMasonChisel = 83;
        public const int ToolAdze = 84;
        public const int RopeAndPulley = 85;
        public const int ModularScaffoldingKit = 86;
        public const int PulleyCraneKit = 87;
        public const int DoorKit = 88;
        public const int WindowKit = 89;
        public const int StairKit = 90;
        public const int FireplaceChimneyKit = 91;
        public const int InteriorFurnitureKit = 92;
        public const int ToolShovel = 93;
        public const int ToolEarthTamper = 94;
        public const int ToolPlumbAndLevel = 95;
        public const int WoodenStake = 96;
        public const int WoodenDowelPeg = 97;
        public const int TemporaryWoodBrace = 98;
        public const int CobMudBall = 99;
        public const int RammedEarthMixBucket = 100;
        public const int GroovedTimberPost = 101;
        public const int TimberFormworkBoard = 102; // Replaced PlywoodSheathingPanel in-place
        public const int WoodenArchCentering = 103;
        public const int SlidingEarthFormwork = 104;
        public const int FloorJoistIronStrap = 105;
        public const int PortlandCementBag = 106;
        public const int FreshConcreteBucket = 107;
        public const int SteelRebarBundle = 108;
        public const int TimberWedgeShoringProp = 109; // Replaced TelescopicShoringProp in-place
        public const int SteelAnchorBoltSet = 110;
        public const int SteelHBeamColumn = 111;
        public const int SteelGuyWireBrace = 112;
        public const int SteelXBraceAndDeck = 113;
        public const int IronTampingRod = 114; // Tarihi / el ile beton sisleme cubugu
        public const int BlacksmithBoxSpannerAndDriftPin = 115; // Replaced ToolTorqueWrench in-place
        public const int WroughtIronNail = 116;
        public const int BentIronNail = 117;
        public const int SimpleWoodenLadder = 118;

        // --- Faz R1 Yeni Esyalar ve Santiye Istasyonlari (119..142) ---
        public const int WoodenFormworkMallet = 119;
        public const int ResonanceCompactionStaff = 120;
        public const int QuarryFeatherAndWedges = 121;
        public const int BeltedWorkLantern = 122;
        public const int TripodSiteFloodlight = 123;
        public const int PozzolanaVolcanicAsh = 124;
        public const int CrushedGravelAggregate = 125;
        public const int CementClinkerNodule = 126;
        public const int GrobetonLevelingBucket = 127;
        public const int RomanPozzolanaConcreteBucket = 128;
        public const int HydraulicResonanceConcreteBucket = 129;
        public const int IronScrewJackProp = 130;
        public const int BrickHod = 131;
        public const int LogAndSteelCart = 132;
        public const int SiteTarpaulinShed = 133;
        public const int StrawShippingCrate = 134;
        public const int HandQuernStone = 135;
        public const int ConcreteMixingTrough = 136;
        public const int MortarSlakingTrough = 137;
        public const int SiteBrazier = 138;
        public const int WaterwheelAssembly = 139;
        public const int MechanicalAutoBellows = 140;
        public const int ContinuousPaddleMixer = 141;
        public const int HaulerCarryHook = 142;

        // --- Alan 6 Yeni Kanonik Esyalar (143..145) ---
        public const int IronTongs = 143;
        public const int WoodAsh = 144;
        public const int BrickRubble = 145;

        // --- Devir #138: Yikim Araclari (146..147) ---
        public const int ToolSledgehammer = 146;
        public const int DemolitionChargeTNT = 147;

        // --- BOLUM E: 1800'ler Mekanik/Buharli Motor, Kazan, Is Makinesi & Zaman Runleri (148..173) ---
        public const int SteamRockDrill = 148;
        public const int CoalChunk = 149;
        public const int SteelIngot = 150;
        public const int ForgedIronPlate = 151;
        public const int MachinedShaftAxle = 152;
        public const int RivetFastenerSet = 153;
        public const int GearWheel = 154;
        public const int SteamPiston = 155;
        public const int PressureSafetyValve = 156;
        public const int MechanicalRelayCoil = 157;
        public const int SteamBoiler = 158;
        public const int SteamEngineBlock = 159;
        public const int TrackedChassisKit = 160;
        public const int ExcavatorBoomAndBucket = 161;
        public const int SteamExcavatorKit = 162;
        public const int SteamTowerCraneKit = 163;
        public const int SteamConcretePumpKit = 164;
        public const int RopeSiteHoistKit = 165;
        public const int DryingRuneStone = 166;
        public const int FlameTimeRuneStone = 167;
        public const int CoolingRuneStone = 168;
        public const int BoilerRepairPatchKit = 169;
        public const int LatheAndAnvilStation = 170;
        public const int MechanicalAssemblyBench = 171;
        public const int HeavyMachineryYardBay = 172;
        public const int CopperWireSpool = 173;
    }

    /// <summary>
    /// DOK1 §2: 3-Katmanli fiziksel tasima ekonomisi, 1..147 eksiksiz esya kutle/kapasite katalogu,
    /// 35.0 kg sirt cantasi tavani, 4 kilogram yuklenme bandi ve [F4] Creative bypass cozucusu (Saf C#, 0-GC).
    /// </summary>
    public static class InventoryWeightAndEncumbranceSystem
    {
        public const string LogTagCarry = "[R1-CARRY]";
        public const string LogTagWeight = "[R1-WEIGHT]";

        public const int MinItemKindId = 1;
        public const int MaxLegacyItemKindId = 118;
        public const int MaxItemKindId = 173;
        public const int CreativeFallbackPocketStack = 64;

        public const float BackpackMaxMassKg = 35.0f;
        public const float FreeBandMaxMassKg = 25.0f;
        public const float SlowBandMaxMassKg = 45.0f;
        public const float HeavyBandMaxMassKg = 60.0f;
        public const float NearLockExhaustingMassKg = 85.0f;
        public const float HudReferenceMaxMassKg = 60.0f;

        private static readonly ItemCarrySpec s_FullFluidFlaskSpec = new ItemCarrySpec(
            CanonicalInventoryItemIds.ToolFluidFlask,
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
            CanonicalInventoryItemIds.ToolFluidBucket,
            "ToolFluidBucket_Full",
            unitMassKg: 14.00f,
            CarryTier.HandsAndArms,
            pocketMaxStack: 0,
            handsMaxCount: 2,
            brickHodMax: 2,
            wheelbarrowMax: 8,
            cartMax: 0,
            palletMax: 16);

        private static readonly ItemCarrySpec[] s_SpecsById = BuildCanonicalCarrySpecTable();
        private static readonly string[] s_CachedTierBlockedBackpackReasons = BuildCachedTierBlockedReasons(isHotbar: false);
        private static readonly string[] s_CachedTierBlockedHotbarReasons = BuildCachedTierBlockedReasons(isHotbar: true);
        private static readonly string[] s_CachedRemovedKitReasons = BuildCachedRemovedKitReasons();
        private static readonly string s_FullFluidBucketBackpackRejectReason =
            FormatTierBlockedReason(in s_FullFluidBucketSpec, isHotbar: false);
        private static readonly string s_FullFluidBucketHotbarRejectReason =
            FormatTierBlockedReason(in s_FullFluidBucketSpec, isHotbar: true);
        private static readonly PhysicalItemArchetype[] s_DefaultArchetypeById = BuildCanonicalArchetypeLut();

        /// <summary>
        /// 1..147 araligindaki esya ve alt-durum (subId: bos=0 / dolu!=0 kaplar) icin 0-GC tasima kartini dondurur.
        /// </summary>
        public static bool TryGetCarrySpec(int itemKindId, out ItemCarrySpec spec)
        {
            return TryGetCarrySpec(itemKindId, subId: 0, out spec);
        }

        /// <summary>
        /// 1..147 araligindaki esya ve alt-durum (subId: bos=0 / dolu!=0 kaplar) icin 0-GC tasima kartini dondurur.
        /// </summary>
        public static bool TryGetCarrySpec(int itemKindId, int subId, out ItemCarrySpec spec)
        {
            if (itemKindId < MinItemKindId || itemKindId > MaxItemKindId)
            {
                spec = default;
                return false;
            }

            if (subId != 0)
            {
                if (itemKindId == CanonicalInventoryItemIds.ToolFluidFlask)
                {
                    spec = s_FullFluidFlaskSpec;
                    return true;
                }

                if (itemKindId == CanonicalInventoryItemIds.ToolFluidBucket)
                {
                    spec = s_FullFluidBucketSpec;
                    return true;
                }
            }

            spec = s_SpecsById[itemKindId];
            return spec.IsValid;
        }

        public static ItemCarrySpec GetCarrySpec(int itemKindId, int subId = 0)
        {
            return TryGetCarrySpec(itemKindId, subId, out ItemCarrySpec spec) ? spec : default;
        }

        /// <summary>
        /// Tek bir esya biriminin kilogram kutlesini 0-GC ile dondurur (Empty=0 icin 0.0f).
        /// </summary>
        public static float GetUnitMassKg(int itemKindId, int subId = 0)
        {
            return TryGetCarrySpec(itemKindId, subId, out ItemCarrySpec spec) ? spec.UnitMassKg : 0f;
        }

        /// <summary>
        /// Tek bir envanter yuvasinin toplam kutlesini (adet * birim kg) 0-GC ile hesaplar.
        /// </summary>
        public static float ComputeSlotMassKg(int itemKindId, int subId, int count)
        {
            if (count <= 0 || itemKindId < MinItemKindId || itemKindId > MaxItemKindId)
                return 0f;

            return GetUnitMassKg(itemKindId, subId) * count;
        }

        /// <summary>
        /// Cep / Sirt Cantasi (Tier 1) tek yuva istif tavanini dondurur.
        /// Survival modunda Tier 2 / Tier 3 ve sihirli kitler icin 0 doner; [F4] Creative modda bypass edilir.
        /// </summary>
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

        /// <summary>
        /// DEC-02: Hicbir modda ([F4] Creative dahil) cep/hotbar/sirt cantasi stack'ine girmemesi gereken,
        /// yalnizca ellerde/omuzda/arabada/palette fiziksel olarak tasinan esyalari 0-GC dondurur.
        /// </summary>
        public static bool IsStrictlyPhysicalCarryOnly(int itemKindId, int subId = 0)
        {
            if (!TryGetCarrySpec(itemKindId, subId, out ItemCarrySpec spec))
                return false;

            return !spec.AllowsPocketOrBackpack && !spec.IsRemovedOnSiteOnly;
        }

        /// <summary>
        /// 1..147 esya kimligini dogru 3B fiziksel arketipe esler (LogDebarked/TimberBeam/GroovedTimberPost -> StructuralLogBeamItem,
        /// ModularScaffoldingKit/PulleyCraneKit -> HeavySiteRigKitItem).
        /// </summary>
        public static PhysicalItemArchetype ResolveDefaultArchetype(int itemKindId)
        {
            if (itemKindId < MinItemKindId || itemKindId > MaxItemKindId)
                return PhysicalItemArchetype.None;

            return s_DefaultArchetypeById[itemKindId];
        }

        /// <summary>
        /// DOK1 §2.2: Toplam tasinan kutleye ve [F4] Creative durumuna gore 4 yuklenme bandi carpanlarini 0-GC hesaplar.
        /// </summary>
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

        /// <summary>
        /// DOK1 §2.1 & AK-03 / AK-05 / AK-07: Esyanin Hotbar veya Sirt Cantasina girip giremeyecegini denetler
        /// ve ayrik [R1-CARRY] tanilama kaydi uretir.
        /// </summary>
        public static bool CanInsertIntoBagOrHotbar(
            int itemKindId,
            int subId,
            int currentQty,
            int addQty,
            float currentBagMassKg,
            bool isCreativeMode,
            bool isHotbar,
            out string rejectReason)
        {
            return EvaluateInsertIntoBagOrHotbar(
                itemKindId,
                subId,
                currentQty,
                addQty,
                currentBagMassKg,
                isCreativeMode,
                isHotbar,
                emitDiagnosticLog: true,
                out rejectReason);
        }

        /// <summary>
        /// UI on-kontrolu gibi sessiz sorgular icin log bayragi kontrol edilebilir alt denetleyici.
        /// </summary>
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
                if (subId != 0 && itemKindId == CanonicalInventoryItemIds.ToolFluidBucket)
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

        private static ItemCarrySpec[] BuildCanonicalCarrySpecTable()
        {
            var t = new ItemCarrySpec[MaxItemKindId + 1];

            void Reg(
                ushort id,
                string name,
                float kg,
                CarryTier tier,
                ushort pocket,
                ushort hands,
                ushort hod,
                ushort wb,
                ushort cart,
                ushort pallet,
                bool fragile = false,
                bool rain = false,
                bool removed = false)
            {
                t[id] = new ItemCarrySpec(id, name, kg, tier, pocket, hands, hod, wb, cart, pallet, fragile, rain, removed);
            }

            // --- Kategori 1: Aletler ve Silahlar ---
            Reg(1,   "WeaponSword",                      1.40f,  CarryTier.PocketClothMat,    1,   1,  0,   8,  0,   0);
            Reg(2,   "ToolPickaxe",                      2.20f,  CarryTier.PocketClothMat,    1,   1,  0,  10,  0,  16);
            Reg(3,   "ToolAxe",                          1.90f,  CarryTier.PocketClothMat,    1,   1,  0,  10,  0,  16);
            Reg(4,   "ToolMicroChisel",                  0.40f,  CarryTier.PocketClothMat,    1,   1,  0,  16,  0,   0);
            Reg(36,  "ToolStoneHammer",                  1.95f,  CarryTier.PocketClothMat,    1,   1,  0,  10,  0,  16);
            Reg(59,  "WeaponKatana",                     1.30f,  CarryTier.PocketClothMat,    1,   1,  0,   8,  0,   0);
            Reg(60,  "WeaponGreatsword",                 3.20f,  CarryTier.PocketClothMat,    1,   1,  0,   4,  0,   0);
            Reg(61,  "WeaponRapier",                     1.10f,  CarryTier.PocketClothMat,    1,   1,  0,   8,  0,   0);
            Reg(80,  "ToolTrowel",                       0.55f,  CarryTier.PocketClothMat,    1,   1,  0,  16,  0,  24);
            Reg(81,  "ToolChalkLine",                    0.60f,  CarryTier.PocketClothMat,    1,   1,  0,  16,  0,  24);
            Reg(82,  "ToolHandSaw",                      1.25f,  CarryTier.PocketClothMat,    1,   1,  0,  12,  0,  20);
            Reg(83,  "ToolMasonChisel",                  0.90f,  CarryTier.PocketClothMat,    1,   1,  0,  16,  0,  24);
            Reg(84,  "ToolAdze",                         1.55f,  CarryTier.PocketClothMat,    1,   1,  0,  12,  0,  20);
            Reg(93,  "ToolShovel",                       2.00f,  CarryTier.PocketClothMat,    1,   1,  0,  10,  0,  16);
            Reg(94,  "ToolEarthTamper",                  6.50f,  CarryTier.PocketClothMat,    1,   1,  0,   6,  0,  12);
            Reg(95,  "ToolPlumbAndLevel",                0.80f,  CarryTier.PocketClothMat,    1,   1,  0,  16,  0,  24);
            Reg(114, "IronTampingRod",                   4.20f,  CarryTier.PocketClothMat,    1,   1,  0,   8,  0,  16);
            Reg(115, "BlacksmithBoxSpannerAndDriftPin",  3.20f,  CarryTier.PocketClothMat,    1,   1,  0,  10,  0,  16);
            Reg(119, "WoodenFormworkMallet",             2.40f,  CarryTier.PocketClothMat,    1,   1,  0,  12,  0,  20);
            Reg(120, "ResonanceCompactionStaff",         4.80f,  CarryTier.PocketClothMat,    1,   1,  0,   6,  0,  12);
            Reg(121, "QuarryFeatherAndWedges",           2.80f,  CarryTier.PocketClothMat,    2,   1,  0,  16,  0,  24);
            Reg(122, "BeltedWorkLantern",                1.10f,  CarryTier.PocketClothMat,    1,   1,  0,  12,  0,  16);
            Reg(123, "TripodSiteFloodlight",             8.50f,  CarryTier.ExternalWorldOnly, 0,   1,  0,   4,  0,   8);

            // --- Kategori 2: Zirh, Gida, Iksir ve Hayatta Kalma ---
            Reg(13,  "ArmorHelmet",                      2.50f,  CarryTier.PocketClothMat,    1,   1,  0,   8,  0,   0);
            Reg(14,  "ArmorChestplate",                 11.00f,  CarryTier.PocketClothMat,    1,   1,  0,   4,  0,   0);
            Reg(15,  "ArmorVambrace",                    2.20f,  CarryTier.PocketClothMat,    1,   1,  0,  10,  0,   0);
            Reg(16,  "ArmorGreaves",                     4.50f,  CarryTier.PocketClothMat,    1,   1,  0,   6,  0,   0);
            Reg(17,  "PotionHealth",                     0.25f,  CarryTier.PocketClothMat,    8,   1,  0,  32,  0,   0);
            Reg(18,  "PotionStamina",                    0.25f,  CarryTier.PocketClothMat,    8,   1,  0,  32,  0,   0);
            Reg(19,  "MedicalBandage",                   0.10f,  CarryTier.PocketClothMat,   12,   4,  0,  64,  0,   0);
            Reg(20,  "FoodCookedMeat",                   0.55f,  CarryTier.PocketClothMat,   16,   2,  0,  48,  0,   0);
            Reg(21,  "FoodWildBerries",                  0.18f,  CarryTier.PocketClothMat,   24,   6,  0,  64,  0,   0);
            Reg(22,  "FoodCleanWater",                   0.80f,  CarryTier.PocketClothMat,    8,   1,  0,  24,  0,   0);
            Reg(37,  "FoodRawMeat",                      0.65f,  CarryTier.PocketClothMat,   16,   2,  0,  48,  0,   0);
            Reg(38,  "FoodBurntMeat",                    0.40f,  CarryTier.PocketClothMat,   16,   2,  0,  48,  0,   0);
            Reg(39,  "RawHide",                          1.40f,  CarryTier.PocketClothMat,    8,   4,  0,  24,  0,  32);
            Reg(44,  "LeatherBellows",                   3.40f,  CarryTier.PocketClothMat,    1,   1,  0,   6,  0,   8);
            Reg(52,  "WildGrainBundle",                  0.75f,  CarryTier.PocketClothMat,   16,   6,  0,  36,  0,  48);
            Reg(53,  "MilledFlour",                      1.00f,  CarryTier.PocketClothMat,   16,   4,  0,  32,  0,  48);
            Reg(55,  "WovenClothTunic",                  1.30f,  CarryTier.PocketClothMat,    1,   1,  0,  12,  0,   0);
            Reg(56,  "OiledLeatherWindbreaker",          2.10f,  CarryTier.PocketClothMat,    1,   1,  0,   8,  0,   0);
            Reg(57,  "HeavyFurWinterParka",              3.10f,  CarryTier.PocketClothMat,    1,   1,  0,   6,  0,   0);
            Reg(58,  "FurLinedWinterBoots",              1.40f,  CarryTier.PocketClothMat,    1,   1,  0,  10,  0,   0);
            Reg(62,  "ScrollMartialStance",              0.15f,  CarryTier.PocketClothMat,    4,   1,  0,  16,  0,   0);

            // --- Kategori 3: Madencilik, Cevher, Toprak, Agrega ve Mineraller ---
            Reg(6,   "VoxelBlock",                      24.00f,  CarryTier.ExternalWorldOnly, 0,   1,  0,   6,  0,  16);
            Reg(7,   "OreChunk",                         2.50f,  CarryTier.PocketClothMat,    8,   4,  8,  40,  0,  64);
            Reg(8,   "MetalIngot",                       2.90f,  CarryTier.PocketClothMat,    8,   4,  8,  40,  0,  64);
            Reg(9,   "RoughStoneChunk",                  6.50f,  CarryTier.HandsAndArms,      0,   2,  6,  24,  0,  64);
            Reg(10,  "LooseDirtClod",                    1.50f,  CarryTier.PocketClothMat,   12,   6, 12,  48,  0, 128);
            Reg(26,  "FlintStone",                       0.45f,  CarryTier.PocketClothMat,   24,   6,  0,  64,  0,  64);
            Reg(27,  "PlantFiber",                       0.15f,  CarryTier.PocketClothMat,   32,  16,  0,  64,  0,  64);
            Reg(28,  "KnappedAxeHead",                   0.95f,  CarryTier.PocketClothMat,    8,   2,  0,  32,  0,  32);
            Reg(29,  "KnappedPickaxeHead",               1.05f,  CarryTier.PocketClothMat,    8,   2,  0,  32,  0,  32);
            Reg(30,  "KnappedKnifeBlade",                0.35f,  CarryTier.PocketClothMat,   16,   4,  0,  48,  0,  48);
            Reg(32,  "LeafPile",                         0.25f,  CarryTier.PocketClothMat,   24,  12,  0,  48,  0,  64);
            Reg(33,  "ClayLump",                         1.25f,  CarryTier.PocketClothMat,   12,   6, 12,  48,  0,  96);
            Reg(34,  "SandPile",                         1.50f,  CarryTier.PocketClothMat,   12,   6, 12,  48,  0,  96);
            Reg(35,  "KnappedHammerHead",                1.25f,  CarryTier.PocketClothMat,    8,   2,  0,  32,  0,  32);
            Reg(40,  "CharcoalChunk",                    0.45f,  CarryTier.PocketClothMat,   24,  12, 24,  64,  0, 128);
            Reg(41,  "RoastedOreChunk",                  1.85f,  CarryTier.PocketClothMat,    8,   4,  8,  40,  0,  64);
            Reg(42,  "CrushedOrePowder",                 1.20f,  CarryTier.PocketClothMat,   16,   6,  0,  48,  0,  64);
            Reg(46,  "IronBloomSponge",                  4.80f,  CarryTier.PocketClothMat,    4,   2,  4,  24,  0,  48);
            Reg(47,  "WroughtIronBar",                   3.20f,  CarryTier.PocketClothMat,    6,   3,  6,  32,  0,  64);
            Reg(48,  "SlagShard",                        0.55f,  CarryTier.PocketClothMat,   24,  10, 16,  64,  0,  96);
            Reg(50,  "ResonanceCrystal",                 0.85f,  CarryTier.PocketClothMat,   16,   4,  0,  32,  0,  48);
            Reg(54,  "CrushedFluxPowder",                1.00f,  CarryTier.PocketClothMat,   16,   6,  0,  48,  0,  64);
            Reg(69,  "LimestoneChunk",                   6.50f,  CarryTier.HandsAndArms,      0,   2,  6,  24,  0,  64);
            Reg(124, "PozzolanaVolcanicAsh",             1.20f,  CarryTier.PocketClothMat,   12,   6,  0,  48,  0,  64);
            Reg(125, "CrushedGravelAggregate",           2.50f,  CarryTier.PocketClothMat,    8,   4, 12,  48,  0,  96);

            // --- Kategori 4: Ahsap, Kutuk, Kalas ve Dogal Cati ---
            Reg(11,  "SplitFirewood",                    1.20f,  CarryTier.PocketClothMat,    8,   6,  0,  36,  0,  64);
            Reg(12,  "Stick",                            0.35f,  CarryTier.PocketClothMat,   24,  12,  0,  64,  0,  96);
            Reg(51,  "WindmillSailPanel",                6.20f,  CarryTier.ExternalWorldOnly, 0,   1,  0,   4,  6,   8);
            Reg(63,  "LogDebarked",                     48.00f,  CarryTier.ExternalWorldOnly, 0,   1,  0,   0,  3,  16);
            Reg(64,  "TimberPlank",                     11.50f,  CarryTier.HandsAndArms,      0,   3,  0,  12, 16,  48);
            Reg(65,  "TimberBeam",                      50.00f,  CarryTier.ExternalWorldOnly, 0,   1,  0,   0,  3,  16);
            Reg(66,  "WattlePanel",                     10.00f,  CarryTier.HandsAndArms,      0,   1,  0,   6,  8,  16);
            Reg(68,  "ChinkingMossClay",                 3.50f,  CarryTier.PocketClothMat,    6,   4, 12,  24,  0,  48);
            Reg(78,  "ThatchBundle",                     4.20f,  CarryTier.PocketClothMat,    4,   4,  0,  16,  0,  32);
            Reg(79,  "WoodShingle",                      0.60f,  CarryTier.PocketClothMat,   16,   8, 16,  48,  0,  64);
            Reg(96,  "WoodenStake",                      1.10f,  CarryTier.PocketClothMat,    8,   6,  0,  32,  0,  48);
            Reg(98,  "TemporaryWoodBrace",              14.00f,  CarryTier.ExternalWorldOnly, 0,   2,  0,   6, 10,  16);
            Reg(101, "GroovedTimberPost",               55.00f,  CarryTier.ExternalWorldOnly, 0,   1,  0,   0,  3,  16);

            // --- Kategori 5: Kagir, Seramik, Kirec, Cimento ve 4 Beton Karisimi ---
            Reg(43,  "ClayTuyerePipe",                   2.60f,  CarryTier.PocketClothMat,    4,   2,  0,  16,  0,  24, fragile: true);
            Reg(45,  "ClayCruciblePot",                  2.20f,  CarryTier.PocketClothMat,    4,   2,  0,  16,  0,  24, fragile: true);
            Reg(67,  "AdobeBrick",                       3.80f,  CarryTier.HandsAndArms,      0,   4,  8,  28,  0,  64);
            Reg(70,  "QuicklimePowder",                 25.00f,  CarryTier.ExternalWorldOnly, 0,   1,  1,   6,  0,  24, rain: true);
            Reg(71,  "SlakedLimePaste",                 14.00f,  CarryTier.ExternalWorldOnly, 0,   2,  2,   8,  0,  24);
            Reg(72,  "MortarBucket",                    20.00f,  CarryTier.ExternalWorldOnly, 0,   2,  2,   6,  0,  16);
            Reg(73,  "AshlarBlock",                     36.00f,  CarryTier.ExternalWorldOnly, 0,   1,  3,  12,  0,  48);
            Reg(74,  "FiredBrick",                       3.20f,  CarryTier.HandsAndArms,      0,   4, 12,  40,  0,  64);
            Reg(75,  "RoofTile",                         3.20f,  CarryTier.HandsAndArms,      0,   4, 10,  36,  0,  64, fragile: true);
            Reg(77,  "GlassPane",                        6.00f,  CarryTier.HandsAndArms,      0,   1,  0,   8,  0,  16, fragile: true);
            Reg(99,  "CobMudBall",                       4.00f,  CarryTier.PocketClothMat,    4,   4,  8,  24,  0,  48);
            Reg(100, "RammedEarthMixBucket",            22.00f,  CarryTier.ExternalWorldOnly, 0,   2,  2,   6,  0,  16);
            Reg(106, "PortlandCementBag",               25.00f,  CarryTier.ExternalWorldOnly, 0,   1,  1,   6,  0,  24, rain: true);
            Reg(107, "FreshConcreteBucket",             22.00f,  CarryTier.ExternalWorldOnly, 0,   2,  2,   6,  0,  16);
            Reg(126, "CementClinkerNodule",              3.00f,  CarryTier.PocketClothMat,    6,   4,  8,  36,  0,  64);
            Reg(127, "GrobetonLevelingBucket",          22.00f,  CarryTier.ExternalWorldOnly, 0,   2,  2,   6,  0,  16);
            Reg(128, "RomanPozzolanaConcreteBucket",    21.00f,  CarryTier.ExternalWorldOnly, 0,   2,  2,   6,  0,  16);
            Reg(129, "HydraulicResonanceConcreteBucket",23.00f,  CarryTier.ExternalWorldOnly, 0,   2,  2,   6,  0,  16);

            // --- Kategori 6: Donati, Celik Iskelet, Baglanti Elemanlari ve Kalip/Dikme ---
            Reg(76,  "IronHardware",                     0.80f,  CarryTier.PocketClothMat,   12,   4,  0,  48,  0,  64);
            Reg(97,  "WoodenDowelPeg",                   0.08f,  CarryTier.PocketClothMat,  128,  32,  0, 256,  0, 256);
            Reg(102, "TimberFormworkBoard",             16.00f,  CarryTier.ExternalWorldOnly, 0,   2,  0,  10, 16,  24);
            Reg(103, "WoodenArchCentering",             35.00f,  CarryTier.ExternalWorldOnly, 0,   1,  0,   2,  4,   8);
            Reg(104, "SlidingEarthFormwork",            38.00f,  CarryTier.ExternalWorldOnly, 0,   1,  0,   2,  4,   8);
            Reg(105, "FloorJoistIronStrap",              2.20f,  CarryTier.PocketClothMat,    6,   4,  0,  24,  0,  48);
            Reg(108, "SteelRebarBundle",                38.00f,  CarryTier.ExternalWorldOnly, 0,   1,  0,   4,  6,  16);
            Reg(109, "TimberWedgeShoringProp",          20.00f,  CarryTier.ExternalWorldOnly, 0,   1,  0,   6,  8,  16);
            Reg(110, "SteelAnchorBoltSet",               3.50f,  CarryTier.PocketClothMat,    4,   2,  0,  16,  0,  32);
            Reg(111, "SteelHBeamColumn",               140.00f,  CarryTier.ExternalWorldOnly, 0,   1,  0,   0,  3,  16);
            Reg(112, "SteelGuyWireBrace",                8.00f,  CarryTier.PocketClothMat,    2,   2,  0,  12, 16,  24);
            Reg(113, "SteelXBraceAndDeck",              55.00f,  CarryTier.ExternalWorldOnly, 0,   1,  0,   0,  4,  16);
            Reg(116, "WroughtIronNail",                  0.04f,  CarryTier.PocketClothMat,  256,  64,  0, 512,  0, 512);
            Reg(117, "BentIronNail",                     0.04f,  CarryTier.PocketClothMat,  256,  64,  0, 512,  0, 512);
            Reg(130, "IronScrewJackProp",               26.00f,  CarryTier.ExternalWorldOnly, 0,   1,  0,   5,  8,  16);

            // --- Kategori 7: Kaplar, Tasiyicilar, Arabalar, Iskele ve Santiye Istasyonlari ---
            Reg(5,   "ToolFluidFlask",                   0.30f,  CarryTier.PocketClothMat,    4,   1,  0,  24,  0,   0);
            Reg(23,  "PlaceableCampfire",               15.00f,  CarryTier.HandsAndArms,      0,   1,  0,   4,  0,   0);
            Reg(24,  "ToolFluidBucket",                  2.00f,  CarryTier.PocketClothMat,    2,   2,  2,   8,  0,  16);
            Reg(25,  "ToolFluidCauldron",                8.00f,  CarryTier.HandsAndArms,      0,   1,  0,   4,  0,   8);
            Reg(31,  "PlaceableStoneKiln",               0.00f,  CarryTier.ExternalWorldOnly, 0,   0,  0,   0,  0,   0, removed: true);
            Reg(49,  "WoodenWheel",                      7.50f,  CarryTier.HandsAndArms,      0,   1,  0,   6,  8,  12);
            Reg(85,  "RopeAndPulley",                    4.50f,  CarryTier.PocketClothMat,    2,   2,  0,  12,  0,  16);
            Reg(86,  "ModularScaffoldingKit",           65.00f,  CarryTier.ExternalWorldOnly, 0,   1,  0,   2,  4,   8);
            Reg(87,  "PulleyCraneKit",                 140.00f,  CarryTier.ExternalWorldOnly, 0,   1,  0,   0,  2,   0);
            Reg(88,  "DoorKit",                         22.00f,  CarryTier.HandsAndArms,      0,   1,  0,   4,  6,   8);
            Reg(89,  "WindowKit",                       12.00f,  CarryTier.HandsAndArms,      0,   1,  0,   6,  8,  12);
            Reg(90,  "StairKit",                         0.00f,  CarryTier.ExternalWorldOnly, 0,   0,  0,   0,  0,   0, removed: true);
            Reg(91,  "FireplaceChimneyKit",              0.00f,  CarryTier.ExternalWorldOnly, 0,   0,  0,   0,  0,   0, removed: true);
            Reg(92,  "InteriorFurnitureKit",            28.00f,  CarryTier.ExternalWorldOnly, 0,   1,  0,   3,  4,   8);
            Reg(118, "SimpleWoodenLadder",              18.00f,  CarryTier.ExternalWorldOnly, 0,   1,  0,   0,  4,   8);
            Reg(131, "BrickHod",                         3.50f,  CarryTier.ExternalWorldOnly, 0,   1,  0,   4,  0,   8);
            Reg(132, "LogAndSteelCart",                 45.00f,  CarryTier.ExternalWorldOnly, 0,   1,  0,   0,  0,   0);
            Reg(133, "SiteTarpaulinShed",               14.00f,  CarryTier.ExternalWorldOnly, 0,   1,  0,   3,  6,   0);
            Reg(134, "StrawShippingCrate",               4.00f,  CarryTier.HandsAndArms,      0,   1,  0,   4,  0,  12);
            Reg(135, "HandQuernStone",                  32.00f,  CarryTier.ExternalWorldOnly, 0,   1,  0,   1,  2,   0);
            Reg(136, "ConcreteMixingTrough",            42.00f,  CarryTier.ExternalWorldOnly, 0,   1,  0,   1,  2,   0);
            Reg(137, "MortarSlakingTrough",             38.00f,  CarryTier.ExternalWorldOnly, 0,   1,  0,   1,  2,   0);
            Reg(138, "SiteBrazier",                     18.00f,  CarryTier.ExternalWorldOnly, 0,   1,  0,   2,  0,   0);
            Reg(139, "WaterwheelAssembly",             120.00f,  CarryTier.ExternalWorldOnly, 0,   0,  0,   0,  1,   0);
            Reg(140, "MechanicalAutoBellows",           24.00f,  CarryTier.ExternalWorldOnly, 0,   1,  0,   2,  0,   0);
            Reg(141, "ContinuousPaddleMixer",           48.00f,  CarryTier.ExternalWorldOnly, 0,   0,  0,   1,  2,   0);
            Reg(142, "HaulerCarryHook",                  2.60f,  CarryTier.PocketClothMat,    1,   1,  0,   8,  0,  16);

            // --- Alan 6 Yeni Kanonik Esyalar (143..145) ---
            Reg(143, "IronTongs",                        1.85f,  CarryTier.PocketClothMat,    1,   1,  0,  12,  0,  16);
            Reg(144, "WoodAsh",                          0.40f,  CarryTier.PocketClothMat,   24,  12, 24,  64,  0, 128);
            Reg(145, "BrickRubble",                      1.80f,  CarryTier.PocketClothMat,   12,   6, 12,  48,  0,  96);

            // --- Devir #138: Yikim Araclari (146..147) ---
            Reg(146, "ToolSledgehammer",                 6.50f,  CarryTier.PocketClothMat,    1,   1,  0,   2,  0,   4);
            Reg(147, "DemolitionChargeTNT",              2.50f,  CarryTier.PocketClothMat,    4,   2,  0,  12,  0,  24);

            // --- BOLUM E: 1800'ler Mekanik/Buharli Motor, Kazan, Is Makinesi & Zaman Runleri (148..173) ---
            Reg(148, "SteamRockDrill",                   8.20f,  CarryTier.PocketClothMat,    1,   1,  0,   2,  0,   4);
            Reg(149, "CoalChunk",                        1.15f,  CarryTier.PocketClothMat,   16,   8, 16,  48,  0,  96);
            Reg(150, "SteelIngot",                       3.40f,  CarryTier.PocketClothMat,    6,   3,  6,  24,  0,  48);
            Reg(151, "ForgedIronPlate",                  8.50f,  CarryTier.HandsAndArms,      0,   2,  4,  12,  8,  24);
            Reg(152, "MachinedShaftAxle",                6.20f,  CarryTier.HandsAndArms,      0,   2,  0,  12,  8,  24);
            Reg(153, "RivetFastenerSet",                 1.20f,  CarryTier.PocketClothMat,   12,   6,  0,  36,  0,  64);
            Reg(154, "GearWheel",                       11.00f,  CarryTier.HandsAndArms,      0,   1,  0,   6,  6,  12);
            Reg(155, "SteamPiston",                     14.50f,  CarryTier.HandsAndArms,      0,   1,  0,   4,  6,  12);
            Reg(156, "PressureSafetyValve",              3.80f,  CarryTier.PocketClothMat,    2,   1,  0,  12,  0,  16);
            Reg(157, "MechanicalRelayCoil",              2.10f,  CarryTier.PocketClothMat,    4,   2,  0,  16,  0,  24);
            Reg(158, "SteamBoiler",                    185.00f,  CarryTier.ExternalWorldOnly, 0,   0,  0,   0,  1,   1);
            Reg(159, "SteamEngineBlock",               240.00f,  CarryTier.ExternalWorldOnly, 0,   0,  0,   0,  1,   1);
            Reg(160, "TrackedChassisKit",              420.00f,  CarryTier.ExternalWorldOnly, 0,   0,  0,   0,  0,   1);
            Reg(161, "ExcavatorBoomAndBucket",         280.00f,  CarryTier.ExternalWorldOnly, 0,   0,  0,   0,  1,   1);
            Reg(162, "SteamExcavatorKit",              940.00f,  CarryTier.ExternalWorldOnly, 0,   0,  0,   0,  0,   0);
            Reg(163, "SteamTowerCraneKit",             310.00f,  CarryTier.ExternalWorldOnly, 0,   0,  0,   0,  1,   1);
            Reg(164, "SteamConcretePumpKit",           265.00f,  CarryTier.ExternalWorldOnly, 0,   0,  0,   0,  1,   1);
            Reg(165, "RopeSiteHoistKit",               290.00f,  CarryTier.ExternalWorldOnly, 0,   0,  0,   0,  1,   1);
            Reg(166, "DryingRuneStone",                  3.50f,  CarryTier.PocketClothMat,    2,   1,  0,   8,  0,  16);
            Reg(167, "FlameTimeRuneStone",               3.50f,  CarryTier.PocketClothMat,    2,   1,  0,   8,  0,  16);
            Reg(168, "CoolingRuneStone",                 3.50f,  CarryTier.PocketClothMat,    2,   1,  0,   8,  0,  16);
            Reg(169, "BoilerRepairPatchKit",             2.80f,  CarryTier.PocketClothMat,    4,   2,  0,  16,  0,  24);
            Reg(170, "LatheAndAnvilStation",            58.00f,  CarryTier.ExternalWorldOnly, 0,   0,  0,   1,  2,   2);
            Reg(171, "MechanicalAssemblyBench",         54.00f,  CarryTier.ExternalWorldOnly, 0,   0,  0,   1,  2,   2);
            Reg(172, "HeavyMachineryYardBay",           90.00f,  CarryTier.ExternalWorldOnly, 0,   0,  0,   0,  1,   1);
            Reg(173, "CopperWireSpool",                  1.60f,  CarryTier.PocketClothMat,    8,   4,  0,  24,  0,  48);

            return t;
        }

        private static PhysicalItemArchetype[] BuildCanonicalArchetypeLut()
        {
            var lut = new PhysicalItemArchetype[MaxItemKindId + 1];
            for (int i = 0; i < lut.Length; i++)
                lut[i] = PhysicalItemArchetype.None;

            lut[CanonicalInventoryItemIds.Stick] = PhysicalItemArchetype.NaturalStick;
            lut[CanonicalInventoryItemIds.SplitFirewood] = PhysicalItemArchetype.SplitFirewood;
            lut[CanonicalInventoryItemIds.LeafPile] = PhysicalItemArchetype.LeafPile;
            lut[CanonicalInventoryItemIds.PlantFiber] = PhysicalItemArchetype.PlantFiber;
            lut[CanonicalInventoryItemIds.RoughStoneChunk] = PhysicalItemArchetype.RoughStone;
            lut[CanonicalInventoryItemIds.FlintStone] = PhysicalItemArchetype.FlintStone;
            lut[CanonicalInventoryItemIds.OreChunk] = PhysicalItemArchetype.OreBearingRock;
            lut[CanonicalInventoryItemIds.LooseDirtClod] = PhysicalItemArchetype.DirtClod;
            lut[CanonicalInventoryItemIds.SandPile] = PhysicalItemArchetype.SandMound;
            lut[CanonicalInventoryItemIds.ClayLump] = PhysicalItemArchetype.ClayLump;
            lut[CanonicalInventoryItemIds.KnappedAxeHead] = PhysicalItemArchetype.KnappedAxeHead;
            lut[CanonicalInventoryItemIds.KnappedPickaxeHead] = PhysicalItemArchetype.KnappedPickaxeHead;
            lut[CanonicalInventoryItemIds.KnappedKnifeBlade] = PhysicalItemArchetype.KnappedKnifeBlade;
            lut[CanonicalInventoryItemIds.KnappedHammerHead] = PhysicalItemArchetype.KnappedHammerHead;
            lut[CanonicalInventoryItemIds.ToolStoneHammer] = PhysicalItemArchetype.ToolPrimitiveHammer;
            lut[CanonicalInventoryItemIds.FoodRawMeat] = PhysicalItemArchetype.RawMeatCut;
            lut[CanonicalInventoryItemIds.FoodCookedMeat] = PhysicalItemArchetype.CookedMeatCut;
            lut[CanonicalInventoryItemIds.FoodBurntMeat] = PhysicalItemArchetype.BurntCharredMeat;
            lut[CanonicalInventoryItemIds.FoodWildBerries] = PhysicalItemArchetype.WildBerryCluster;
            lut[CanonicalInventoryItemIds.RawHide] = PhysicalItemArchetype.RawHideRoll;
            lut[CanonicalInventoryItemIds.CharcoalChunk] = PhysicalItemArchetype.CharcoalChunk;
            lut[CanonicalInventoryItemIds.RoastedOreChunk] = PhysicalItemArchetype.RoastedCrackedOre;
            lut[CanonicalInventoryItemIds.CrushedOrePowder] = PhysicalItemArchetype.CrushedOrePowder;
            lut[CanonicalInventoryItemIds.ClayTuyerePipe] = PhysicalItemArchetype.ClayTuyerePipe;
            lut[CanonicalInventoryItemIds.ClayCruciblePot] = PhysicalItemArchetype.ClayCruciblePot;
            lut[CanonicalInventoryItemIds.LeatherBellows] = PhysicalItemArchetype.LeatherBellows;
            lut[CanonicalInventoryItemIds.IronBloomSponge] = PhysicalItemArchetype.IronBloomSponge;
            lut[CanonicalInventoryItemIds.WroughtIronBar] = PhysicalItemArchetype.WroughtIronBar;
            lut[CanonicalInventoryItemIds.SlagShard] = PhysicalItemArchetype.SlagGlassShard;
            lut[CanonicalInventoryItemIds.WoodenWheel] = PhysicalItemArchetype.WoodenWheel;
            lut[CanonicalInventoryItemIds.ResonanceCrystal] = PhysicalItemArchetype.QuartzCrystalCluster;
            lut[CanonicalInventoryItemIds.MetalIngot] = PhysicalItemArchetype.MetalIngotBar;
            lut[CanonicalInventoryItemIds.WindmillSailPanel] = PhysicalItemArchetype.WindmillSailPanel;
            lut[CanonicalInventoryItemIds.WildGrainBundle] = PhysicalItemArchetype.WildGrainBundle;
            lut[CanonicalInventoryItemIds.MilledFlour] = PhysicalItemArchetype.MilledFlour;
            lut[CanonicalInventoryItemIds.CrushedFluxPowder] = PhysicalItemArchetype.CrushedFluxPowder;
            lut[CanonicalInventoryItemIds.WovenClothTunic] = PhysicalItemArchetype.WovenClothTunic;
            lut[CanonicalInventoryItemIds.OiledLeatherWindbreaker] = PhysicalItemArchetype.OiledLeatherWindbreaker;
            lut[CanonicalInventoryItemIds.HeavyFurWinterParka] = PhysicalItemArchetype.HeavyFurWinterParka;
            lut[CanonicalInventoryItemIds.FurLinedWinterBoots] = PhysicalItemArchetype.FurLinedWinterBoots;

            // Yapisal kutuk/kiris/direk artik SplitFirewood degil, StructuralLogBeamItem (89) kullanir
            lut[CanonicalInventoryItemIds.LogDebarked] = PhysicalItemArchetype.StructuralLogBeamItem;
            lut[CanonicalInventoryItemIds.TimberBeam] = PhysicalItemArchetype.StructuralLogBeamItem;
            lut[CanonicalInventoryItemIds.GroovedTimberPost] = PhysicalItemArchetype.StructuralLogBeamItem;
            lut[CanonicalInventoryItemIds.TemporaryWoodBrace] = PhysicalItemArchetype.StructuralLogBeamItem;
            lut[CanonicalInventoryItemIds.WoodShingle] = PhysicalItemArchetype.TimberPlankBoard;
            lut[CanonicalInventoryItemIds.TimberPlank] = PhysicalItemArchetype.TimberPlankBoard;
            lut[CanonicalInventoryItemIds.WattlePanel] = PhysicalItemArchetype.WattleWeavePanel;
            lut[CanonicalInventoryItemIds.ThatchBundle] = PhysicalItemArchetype.ThatchRoofBundle;
            lut[CanonicalInventoryItemIds.AdobeBrick] = PhysicalItemMeshFactory.AdobeBrickItem;
            lut[CanonicalInventoryItemIds.AshlarBlock] = PhysicalItemArchetype.AshlarBlockItem;
            lut[CanonicalInventoryItemIds.FiredBrick] = PhysicalItemArchetype.FiredBrickItem;
            lut[CanonicalInventoryItemIds.RoofTile] = PhysicalItemArchetype.RoofTileItem;
            lut[CanonicalInventoryItemIds.GlassPane] = PhysicalItemMeshFactory.GlassPaneItem;
            lut[CanonicalInventoryItemIds.ChinkingMossClay] = PhysicalItemArchetype.ClayLump;
            lut[CanonicalInventoryItemIds.MortarBucket] = PhysicalItemArchetype.MortarBucketItem;
            lut[CanonicalInventoryItemIds.SlakedLimePaste] = PhysicalItemArchetype.LimePasteBucket;
            lut[CanonicalInventoryItemIds.QuicklimePowder] = PhysicalItemArchetype.LimePasteBucket;
            lut[CanonicalInventoryItemIds.LimestoneChunk] = PhysicalItemArchetype.RoughStone;
            lut[CanonicalInventoryItemIds.IronHardware] = PhysicalItemArchetype.WroughtIronBar;
            lut[CanonicalInventoryItemIds.ToolHandSaw] = PhysicalItemArchetype.ToolHandSaw;
            lut[CanonicalInventoryItemIds.ToolAdze] = PhysicalItemArchetype.ToolAdze;
            lut[CanonicalInventoryItemIds.ToolTrowel] = PhysicalItemArchetype.ToolTrowel;
            lut[CanonicalInventoryItemIds.ToolChalkLine] = PhysicalItemArchetype.ToolChalkLineItem;
            lut[CanonicalInventoryItemIds.ToolMasonChisel] = PhysicalItemArchetype.ToolMasonChiselItem;
            lut[CanonicalInventoryItemIds.RopeAndPulley] = PhysicalItemArchetype.WoodenWheel;

            // Iskele ve vinc kitleri artik ArchitecturalBlock degil, HeavySiteRigKitItem (90) kullanir
            lut[CanonicalInventoryItemIds.ModularScaffoldingKit] = PhysicalItemArchetype.HeavySiteRigKitItem;
            lut[CanonicalInventoryItemIds.PulleyCraneKit] = PhysicalItemArchetype.HeavySiteRigKitItem;
            lut[CanonicalInventoryItemIds.SimpleWoodenLadder] = PhysicalItemArchetype.CarpentryKitCrate;
            lut[CanonicalInventoryItemIds.DoorKit] = PhysicalItemArchetype.CarpentryKitCrate;
            lut[CanonicalInventoryItemIds.WindowKit] = PhysicalItemArchetype.CarpentryKitCrate;
            lut[CanonicalInventoryItemIds.StairKit] = PhysicalItemArchetype.CarpentryKitCrate;
            lut[CanonicalInventoryItemIds.FireplaceChimneyKit] = PhysicalItemArchetype.CarpentryKitCrate;
            lut[CanonicalInventoryItemIds.InteriorFurnitureKit] = PhysicalItemArchetype.CarpentryKitCrate;
            lut[CanonicalInventoryItemIds.ToolShovel] = PhysicalItemArchetype.ToolPrimitivePickaxe;
            lut[CanonicalInventoryItemIds.ToolEarthTamper] = PhysicalItemArchetype.ToolPrimitiveHammer;
            lut[CanonicalInventoryItemIds.ToolPlumbAndLevel] = PhysicalItemArchetype.ToolPlumbAndLevelItem;
            lut[CanonicalInventoryItemIds.IronTampingRod] = PhysicalItemArchetype.IronTampingRodItem;
            lut[CanonicalInventoryItemIds.BlacksmithBoxSpannerAndDriftPin] = PhysicalItemArchetype.BlacksmithBoxSpannerAndDriftPinItem;
            lut[CanonicalInventoryItemIds.WoodenStake] = PhysicalItemArchetype.WoodenWedgeStake;
            lut[CanonicalInventoryItemIds.WoodenDowelPeg] = PhysicalItemArchetype.WoodenDowelPegPin;
            lut[CanonicalInventoryItemIds.WroughtIronNail] = PhysicalItemArchetype.WroughtIronNailPin;
            lut[CanonicalInventoryItemIds.BentIronNail] = PhysicalItemArchetype.BentIronNailPin;
            lut[CanonicalInventoryItemIds.CobMudBall] = PhysicalItemArchetype.CobPlasterBall;
            lut[CanonicalInventoryItemIds.RammedEarthMixBucket] = PhysicalItemArchetype.RammedEarthMixBucketItem;
            lut[CanonicalInventoryItemIds.FreshConcreteBucket] = PhysicalItemArchetype.FreshConcreteBucketItem;
            lut[CanonicalInventoryItemIds.PortlandCementBag] = PhysicalItemArchetype.PortlandCementBagItem;
            lut[CanonicalInventoryItemIds.FloorJoistIronStrap] = PhysicalItemArchetype.FloorJoistIronStrapItem;
            lut[CanonicalInventoryItemIds.SteelRebarBundle] = PhysicalItemArchetype.SteelRebarBundleItem;
            lut[CanonicalInventoryItemIds.SteelAnchorBoltSet] = PhysicalItemArchetype.SteelAnchorBoltSetItem;
            lut[CanonicalInventoryItemIds.SteelGuyWireBrace] = PhysicalItemArchetype.SteelGuyWireBraceItem;
            lut[CanonicalInventoryItemIds.TimberFormworkBoard] = PhysicalItemArchetype.TimberFormworkBoardItem;
            lut[CanonicalInventoryItemIds.WoodenArchCentering] = PhysicalItemArchetype.WoodenArchCenteringItem;
            lut[CanonicalInventoryItemIds.SlidingEarthFormwork] = PhysicalItemArchetype.SlidingEarthFormworkItem;
            lut[CanonicalInventoryItemIds.TimberWedgeShoringProp] = PhysicalItemArchetype.TimberWedgeShoringPropItem;
            lut[CanonicalInventoryItemIds.SteelHBeamColumn] = PhysicalItemArchetype.SteelHBeamColumnItem;
            lut[CanonicalInventoryItemIds.SteelXBraceAndDeck] = PhysicalItemArchetype.SteelXBraceAndDeckItem;

            // Yeni 119..142 esyalari
            lut[CanonicalInventoryItemIds.WoodenFormworkMallet] = PhysicalItemArchetype.WoodenFormworkMalletItem;
            lut[CanonicalInventoryItemIds.ResonanceCompactionStaff] = PhysicalItemArchetype.ResonanceCompactionStaffItem;
            lut[CanonicalInventoryItemIds.QuarryFeatherAndWedges] = PhysicalItemArchetype.QuarryFeatherAndWedgesItem;
            lut[CanonicalInventoryItemIds.BeltedWorkLantern] = PhysicalItemArchetype.WeatherRainGauge;
            lut[CanonicalInventoryItemIds.TripodSiteFloodlight] = PhysicalItemArchetype.HeavySiteRigKitItem;
            lut[CanonicalInventoryItemIds.PozzolanaVolcanicAsh] = PhysicalItemArchetype.CrushedOrePowder;
            lut[CanonicalInventoryItemIds.CrushedGravelAggregate] = PhysicalItemArchetype.CrushedOreGravel;
            lut[CanonicalInventoryItemIds.CementClinkerNodule] = PhysicalItemArchetype.CementClinkerItem;
            lut[CanonicalInventoryItemIds.GrobetonLevelingBucket] = PhysicalItemMeshFactory.GrobetonLevelingBucketItem;
            lut[CanonicalInventoryItemIds.RomanPozzolanaConcreteBucket] = PhysicalItemMeshFactory.RomanPozzolanaConcreteBucketItem;
            lut[CanonicalInventoryItemIds.HydraulicResonanceConcreteBucket] = PhysicalItemMeshFactory.HydraulicResonanceConcreteBucketItem;
            lut[CanonicalInventoryItemIds.IronScrewJackProp] = PhysicalItemArchetype.TimberWedgeShoringPropItem;
            lut[CanonicalInventoryItemIds.BrickHod] = PhysicalItemArchetype.BrickHodCarrierItem;
            lut[CanonicalInventoryItemIds.LogAndSteelCart] = PhysicalItemArchetype.HeavySiteRigKitItem;
            lut[CanonicalInventoryItemIds.SiteTarpaulinShed] = PhysicalItemArchetype.HeavySiteRigKitItem;
            lut[CanonicalInventoryItemIds.StrawShippingCrate] = PhysicalItemArchetype.BrickHodCarrierItem;
            lut[CanonicalInventoryItemIds.HandQuernStone] = PhysicalItemArchetype.HeavySiteRigKitItem;
            lut[CanonicalInventoryItemIds.ConcreteMixingTrough] = PhysicalItemArchetype.HeavySiteRigKitItem;
            lut[CanonicalInventoryItemIds.MortarSlakingTrough] = PhysicalItemArchetype.HeavySiteRigKitItem;
            lut[CanonicalInventoryItemIds.SiteBrazier] = PhysicalItemArchetype.HeavySiteRigKitItem;
            lut[CanonicalInventoryItemIds.WaterwheelAssembly] = PhysicalItemArchetype.HeavySiteRigKitItem;
            lut[CanonicalInventoryItemIds.MechanicalAutoBellows] = PhysicalItemArchetype.HeavySiteRigKitItem;
            lut[CanonicalInventoryItemIds.ContinuousPaddleMixer] = PhysicalItemArchetype.HeavySiteRigKitItem;
            lut[CanonicalInventoryItemIds.HaulerCarryHook] = PhysicalItemArchetype.HaulerCarryHook;
            lut[CanonicalInventoryItemIds.IronTongs] = PhysicalItemArchetype.IronTongsItem;
            lut[CanonicalInventoryItemIds.WoodAsh] = PhysicalItemArchetype.WoodAshItem;
            lut[CanonicalInventoryItemIds.BrickRubble] = PhysicalItemArchetype.BrickRubbleItem;
            lut[CanonicalInventoryItemIds.ToolSledgehammer] = PhysicalItemArchetype.ToolSledgehammerItem;
            lut[CanonicalInventoryItemIds.DemolitionChargeTNT] = PhysicalItemArchetype.DemolitionChargeTntItem;
            lut[CanonicalInventoryItemIds.SteamRockDrill] = PhysicalItemArchetype.SteamRockDrillItem;
            lut[CanonicalInventoryItemIds.CoalChunk] = PhysicalItemArchetype.CoalChunkItem;
            lut[CanonicalInventoryItemIds.SteelIngot] = PhysicalItemArchetype.SteelIngotItem;
            lut[CanonicalInventoryItemIds.ForgedIronPlate] = PhysicalItemArchetype.ForgedIronPlateItem;
            lut[CanonicalInventoryItemIds.MachinedShaftAxle] = PhysicalItemArchetype.MachinedShaftAxleItem;
            lut[CanonicalInventoryItemIds.RivetFastenerSet] = PhysicalItemArchetype.RivetFastenerSetItem;
            lut[CanonicalInventoryItemIds.GearWheel] = PhysicalItemArchetype.GearWheelItem;
            lut[CanonicalInventoryItemIds.SteamPiston] = PhysicalItemArchetype.SteamPistonItem;
            lut[CanonicalInventoryItemIds.PressureSafetyValve] = PhysicalItemArchetype.PressureSafetyValveItem;
            lut[CanonicalInventoryItemIds.MechanicalRelayCoil] = PhysicalItemArchetype.MechanicalRelayCoilItem;
            lut[CanonicalInventoryItemIds.SteamBoiler] = PhysicalItemArchetype.SteamBoilerItem;
            lut[CanonicalInventoryItemIds.SteamEngineBlock] = PhysicalItemArchetype.SteamEngineBlockItem;
            lut[CanonicalInventoryItemIds.TrackedChassisKit] = PhysicalItemArchetype.TrackedChassisKitItem;
            lut[CanonicalInventoryItemIds.ExcavatorBoomAndBucket] = PhysicalItemArchetype.ExcavatorBoomAndBucketItem;
            lut[CanonicalInventoryItemIds.SteamExcavatorKit] = PhysicalItemArchetype.SteamExcavatorKitItem;
            lut[CanonicalInventoryItemIds.SteamTowerCraneKit] = PhysicalItemArchetype.SteamTowerCraneKitItem;
            lut[CanonicalInventoryItemIds.SteamConcretePumpKit] = PhysicalItemArchetype.SteamConcretePumpKitItem;
            lut[CanonicalInventoryItemIds.RopeSiteHoistKit] = PhysicalItemArchetype.RopeSiteHoistKitItem;
            lut[CanonicalInventoryItemIds.DryingRuneStone] = PhysicalItemArchetype.DryingRuneStoneItem;
            lut[CanonicalInventoryItemIds.FlameTimeRuneStone] = PhysicalItemArchetype.FlameTimeRuneStoneItem;
            lut[CanonicalInventoryItemIds.CoolingRuneStone] = PhysicalItemArchetype.CoolingRuneStoneItem;
            lut[CanonicalInventoryItemIds.BoilerRepairPatchKit] = PhysicalItemArchetype.BoilerRepairPatchKitItem;
            lut[CanonicalInventoryItemIds.LatheAndAnvilStation] = PhysicalItemArchetype.LatheAndAnvilStationItem;
            lut[CanonicalInventoryItemIds.MechanicalAssemblyBench] = PhysicalItemArchetype.MechanicalAssemblyBenchItem;
            lut[CanonicalInventoryItemIds.HeavyMachineryYardBay] = PhysicalItemArchetype.HeavyMachineryYardBayItem;
            lut[CanonicalInventoryItemIds.CopperWireSpool] = PhysicalItemArchetype.CopperWireSpoolItem;

            return lut;
        }
    }
}
