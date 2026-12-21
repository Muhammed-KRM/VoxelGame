#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Stratocraft.UI.Config
{
    public enum WorldPresetKind : byte
    {
        Gercekci = 0,   // Anayasa varsayilani
        Standart = 1,
        Rahat = 2,
        Hardcore = 3,
        Yaratici = 4,
        Ozel = 5        // Herhangi bir kaydirici elle degistirildiginde otomatik secilir
    }

    public enum IslandScaleKind : byte
    {
        Kucuk = 0,
        Standart = 1,
        Buyuk = 2,
        Kita = 3
    }

    public enum StartingSeasonKind : byte
    {
        Ilkbahar = 0,
        Yaz = 1,
        Sonbahar = 2,
        Kis = 3
    }

    public enum CollapseRuleMode : byte
    {
        TamFizik = 0,
        Esnek = 1,
        Kapali = 2
    }

    public enum PvpRuleMode : byte
    {
        Kapali = 0,
        YalnizcaKlanSavasi = 1,
        TamPvp = 2,
        PlanliPvp = 3
    }

    public enum DeathLootRuleMode : byte
    {
        Mod1EnvanterDuser = 1,
        Mod2TamYagma = 2,
        Mod3EsyaKorunur = 3
    }

    public enum OfflineSleeperRuleMode : byte
    {
        KaliciYagmalanabilir = 0,
        KaliciKorumali = 1,
        YokOlur = 2
    }

    public enum PetCapRuleMode : byte
    {
        Sinirsiz = 0, // Anayasa varsayilani (DES OffScreen + VAT)
        Dengeli = 1,
        Kisitli = 2
    }

    /// <summary>
    /// saves/&lt;world_id&gt;/world_rules.json icinde saklanan ve sunucu el sikismasinda istemcilere ozetlenen
    /// 6 sekmeli ARK tarzi deterministik dunya kural seti (DOK1 &amp; DOK4).
    /// </summary>
    [Serializable]
    public sealed class WorldRulesConfig
    {
        public const int CurrentSchemaVersion = 1;

        public int SchemaVersion = CurrentSchemaVersion;
        public WorldPresetKind ActivePreset = WorldPresetKind.Gercekci;

        // Sekme 1: Dunya, Tohum ve Biyomlar (Uretim sonrasi WorldSeed ve IslandScale kilitlenir)
        public string WorldDisplayName = "Yeni Ada";
        public int WorldSeed = 14532026;
        public IslandScaleKind IslandScale = IslandScaleKind.Standart;
        public float BiomScale = 1.0f;                     // [0.25 .. 4.00]
        public float WorldSizeKm = 8.0f;                   // [2.0 .. 32.0]
        public float GlobalClimateTempOffsetC = 0.0f;      // [-10.0 .. +10.0]
        public float DayNightCycleMinutes = 30.0f;         // [10.0 .. 120.0]
        public StartingSeasonKind StartingSeason = StartingSeasonKind.Ilkbahar;
        public bool AllowHostTimeScaleControl = true;
        public float ResourceAbundanceMultiplier = 1.0f;   // [0.25 .. 5.00]
        public float ResourceRespawnMultiplier = 1.0f;     // [0.00 .. 5.00]

        // Sekme 2: Hayatta Kalma
        public bool EnableEnvironmentalEffects = true;
        public float CalorieDrainMultiplier = 1.0f;        // [0.00 .. 3.00]
        public float ThirstDrainMultiplier = 1.0f;         // [0.00 .. 3.00]
        public float BodyTempSensitivityMultiplier = 1.0f; // [0.00 .. 3.00]
        public float FoodSpoilageMultiplier = 1.0f;        // [0.00 .. 3.00]
        public float RainSpoilageMultiplier = 1.0f;        // [0.00 .. 3.00]
        public int StartingHp = 100;                       // [50 .. 500]
        public float StaminaDrainMultiplier = 1.0f;        // [0.00 .. 2.00]
        public float ToolDurabilityLossMultiplier = 1.0f;  // [0.00 .. 2.00]
        public float NaturalHealthRegenMultiplier = 1.0f;  // [0.00 .. 3.00]

        // Sekme 3: Insaat, Cokme, Kurlenme ve Tasima
        public CollapseRuleMode StructuralCollapseMode = CollapseRuleMode.TamFizik;
        public float StructuralLoadStrengthMultiplier = 1.0f; // [0.50 .. 3.00]
        public float MortarAndConcreteCuringMultiplier = 1.0f;// [0.05 .. 3.00]
        public bool EnableRainBinderSpoilage = true;
        public float CarryWeightCapacityMultiplier = 1.0f;    // [0.50 .. 5.00]
        public bool EncumbranceEnabled = true;
        public float MiningAndBuildSpeedMultiplier = 1.0f;    // [0.50 .. 5.00]
        public float BuildResourceMultiplier = 1.0f;          // [0.25 .. 3.00]
        public bool OfflineDecayEnabled = true;
        public bool AllowCustomAnvilWeaponDesign = true;

        // Sekme 4: Afetler ve Hava Durumu
        public float GlobalDisasterFrequencyMultiplier = 1.0f;// [0.00 .. 3.00]
        public float GlobalDisasterDamageMultiplier = 1.0f;   // [0.25 .. 3.00]
        public int BloodMoonIntervalDays = 3;                 // [0 (Kapali) .. 14]
        public bool EnableDisasterTitans = true;
        public float TitanSgpScaleMultiplier = 1.0f;          // [0.50 .. 5.00]
        public float ExtremeWeatherFrequencyMultiplier = 1.0f;// [0.00 .. 3.00]

        // Sekme 5: Savas, Zorluk ve Canlilar
        public int CombatDifficultySubPreset = 2;             // 0:Bariscil, 1:Kolay, 2:Normal, 3:Zor, 4:Kabus, 5:Ozel
        public float CreatureAggressionMultiplier = 1.0f;     // [0.00 .. 3.00] (0.00 = kesin bariscil!)
        public float CreatureHealthMultiplier = 1.0f;         // [0.25 .. 4.00]
        public float CreatureDamageMultiplier = 1.0f;         // [0.00 .. 4.00]
        public float PlayerCombatDamageMultiplier = 1.0f;     // [0.50 .. 5.00]
        public bool FriendlyFire = false;
        public float SingleplayerDungeonBossHpCap = 1.30f;    // [1.00 .. 2.00]
        public bool EnableLimbSeveranceAndRegionalDamage = true;
        public float PetTamingAndIncubationMultiplier = 1.0f; // [0.25 .. 5.00]

        // Sekme 6: Klan, PvP, Cevrimdisi Kalkan ve Olum
        public PvpRuleMode PvpMode = PvpRuleMode.YalnizcaKlanSavasi;
        public DeathLootRuleMode DeathLootMode = DeathLootRuleMode.Mod1EnvanterDuser;
        public bool OfflineRaidShieldEnabled = true;
        public int OfflineClanShieldHours = 48;               // [0 .. 168]
        public OfflineSleeperRuleMode OfflineSleeperMode = OfflineSleeperRuleMode.KaliciKorumali;
        public int MaxClanMembers = 25;                       // [1 .. 100]
        public float ClanTerritoryBudgetMultiplier = 1.0f;    // [0.50 .. 3.00]
        public int SiegePrepMinutes = 5;                      // [1 .. 30]
        public int SiegeActiveMinutes = 60;                   // [15 .. 180]
        public PetCapRuleMode PetCapMode = PetCapRuleMode.Sinirsiz;
        public bool HardcorePermadeath = false;

        // Kisa yardimci ozellikler (UI ve sim kopruleri icin okunakli erisim)
        public bool CollapseEnabled
        {
            get => StructuralCollapseMode != CollapseRuleMode.Kapali;
            set => StructuralCollapseMode = value
                ? (StructuralCollapseMode == CollapseRuleMode.Kapali ? CollapseRuleMode.TamFizik : StructuralCollapseMode)
                : CollapseRuleMode.Kapali;
        }

        public bool PvpEnabled
        {
            get => PvpMode != PvpRuleMode.Kapali;
            set => PvpMode = value
                ? (PvpMode == PvpRuleMode.Kapali ? PvpRuleMode.YalnizcaKlanSavasi : PvpMode)
                : PvpRuleMode.Kapali;
        }

        public float OfflineShieldDays
        {
            get => OfflineClanShieldHours / 24.0f;
            set => OfflineClanShieldHours = ClampInt((int)Math.Round(SanitizeFloat(value, 2.0f) * 24.0f), 0, 168);
        }

        public bool IsCreativeMode => ActivePreset == WorldPresetKind.Yaratici;

        /// <summary>
        /// DBG-UI-05 / UI-NET-AK-09: Bariscil (0.00x) ve Kolay (0.70x) degerlerinin 1.0x'e ezilmesini kesin olarak onler.
        /// </summary>
        public float ResolveEffectiveCreatureAggression()
        {
            return ClampFloat(CreatureAggressionMultiplier, 0.00f, 3.00f, 1.00f);
        }

        public void ClampAndValidate()
        {
            SchemaVersion = CurrentSchemaVersion;

            if (!Enum.IsDefined(typeof(WorldPresetKind), ActivePreset))
            {
                ActivePreset = WorldPresetKind.Ozel;
            }

            if (string.IsNullOrWhiteSpace(WorldDisplayName))
            {
                WorldDisplayName = "Yeni Ada";
            }
            else
            {
                WorldDisplayName = WorldDisplayName.Trim();
                if (WorldDisplayName.Length > 48)
                {
                    WorldDisplayName = WorldDisplayName.Substring(0, 48);
                }
            }

            if (!Enum.IsDefined(typeof(IslandScaleKind), IslandScale))
            {
                IslandScale = IslandScaleKind.Standart;
            }

            if (!Enum.IsDefined(typeof(StartingSeasonKind), StartingSeason))
            {
                StartingSeason = StartingSeasonKind.Ilkbahar;
            }

            if (!Enum.IsDefined(typeof(CollapseRuleMode), StructuralCollapseMode))
            {
                StructuralCollapseMode = CollapseRuleMode.TamFizik;
            }

            if (!Enum.IsDefined(typeof(PvpRuleMode), PvpMode))
            {
                PvpMode = PvpRuleMode.YalnizcaKlanSavasi;
            }

            if (!Enum.IsDefined(typeof(DeathLootRuleMode), DeathLootMode))
            {
                DeathLootMode = DeathLootRuleMode.Mod1EnvanterDuser;
            }

            if (!Enum.IsDefined(typeof(OfflineSleeperRuleMode), OfflineSleeperMode))
            {
                OfflineSleeperMode = OfflineSleeperRuleMode.KaliciKorumali;
            }

            if (!Enum.IsDefined(typeof(PetCapRuleMode), PetCapMode))
            {
                PetCapMode = PetCapRuleMode.Sinirsiz;
            }

            // Tab 1
            BiomScale = ClampFloat(BiomScale, 0.25f, 4.00f, 1.00f);
            WorldSizeKm = ClampFloat(WorldSizeKm, 2.0f, 32.0f, 8.0f);
            GlobalClimateTempOffsetC = ClampFloat(GlobalClimateTempOffsetC, -10.0f, 10.0f, 0.0f);
            DayNightCycleMinutes = ClampFloat(DayNightCycleMinutes, 10.0f, 120.0f, 30.0f);
            ResourceAbundanceMultiplier = ClampFloat(ResourceAbundanceMultiplier, 0.25f, 5.00f, 1.00f);
            ResourceRespawnMultiplier = ClampFloat(ResourceRespawnMultiplier, 0.00f, 5.00f, 1.00f);

            // Tab 2
            CalorieDrainMultiplier = ClampFloat(CalorieDrainMultiplier, 0.00f, 3.00f, 1.00f);
            ThirstDrainMultiplier = ClampFloat(ThirstDrainMultiplier, 0.00f, 3.00f, 1.00f);
            BodyTempSensitivityMultiplier = ClampFloat(BodyTempSensitivityMultiplier, 0.00f, 3.00f, 1.00f);
            FoodSpoilageMultiplier = ClampFloat(FoodSpoilageMultiplier, 0.00f, 3.00f, 1.00f);
            RainSpoilageMultiplier = ClampFloat(RainSpoilageMultiplier, 0.00f, 3.00f, 1.00f);
            StartingHp = ClampInt(StartingHp, 50, 500);
            StaminaDrainMultiplier = ClampFloat(StaminaDrainMultiplier, 0.00f, 2.00f, 1.00f);
            ToolDurabilityLossMultiplier = ClampFloat(ToolDurabilityLossMultiplier, 0.00f, 2.00f, 1.00f);
            NaturalHealthRegenMultiplier = ClampFloat(NaturalHealthRegenMultiplier, 0.00f, 3.00f, 1.00f);

            // Tab 3
            StructuralLoadStrengthMultiplier = ClampFloat(StructuralLoadStrengthMultiplier, 0.50f, 3.00f, 1.00f);
            MortarAndConcreteCuringMultiplier = ClampFloat(MortarAndConcreteCuringMultiplier, 0.05f, 3.00f, 1.00f);
            CarryWeightCapacityMultiplier = ClampFloat(CarryWeightCapacityMultiplier, 0.50f, 5.00f, 1.00f);
            MiningAndBuildSpeedMultiplier = ClampFloat(MiningAndBuildSpeedMultiplier, 0.50f, 5.00f, 1.00f);
            BuildResourceMultiplier = ClampFloat(BuildResourceMultiplier, 0.25f, 3.00f, 1.00f);

            // Tab 4
            GlobalDisasterFrequencyMultiplier = ClampFloat(GlobalDisasterFrequencyMultiplier, 0.00f, 3.00f, 1.00f);
            GlobalDisasterDamageMultiplier = ClampFloat(GlobalDisasterDamageMultiplier, 0.25f, 3.00f, 1.00f);
            BloodMoonIntervalDays = ClampInt(BloodMoonIntervalDays, 0, 14);
            TitanSgpScaleMultiplier = ClampFloat(TitanSgpScaleMultiplier, 0.50f, 5.00f, 1.00f);
            ExtremeWeatherFrequencyMultiplier = ClampFloat(ExtremeWeatherFrequencyMultiplier, 0.00f, 3.00f, 1.00f);

            // Tab 5
            CombatDifficultySubPreset = ClampInt(CombatDifficultySubPreset, 0, 5);
            CreatureAggressionMultiplier = ClampFloat(CreatureAggressionMultiplier, 0.00f, 3.00f, 1.00f);
            CreatureHealthMultiplier = ClampFloat(CreatureHealthMultiplier, 0.25f, 4.00f, 1.00f);
            CreatureDamageMultiplier = ClampFloat(CreatureDamageMultiplier, 0.00f, 4.00f, 1.00f);
            PlayerCombatDamageMultiplier = ClampFloat(PlayerCombatDamageMultiplier, 0.50f, 5.00f, 1.00f);
            SingleplayerDungeonBossHpCap = ClampFloat(SingleplayerDungeonBossHpCap, 1.00f, 2.00f, 1.30f);
            PetTamingAndIncubationMultiplier = ClampFloat(PetTamingAndIncubationMultiplier, 0.25f, 5.00f, 1.00f);

            // Tab 6
            OfflineClanShieldHours = ClampInt(OfflineClanShieldHours, 0, 168);
            if (!OfflineRaidShieldEnabled)
            {
                OfflineClanShieldHours = 0;
            }

            MaxClanMembers = ClampInt(MaxClanMembers, 1, 100);
            ClanTerritoryBudgetMultiplier = ClampFloat(ClanTerritoryBudgetMultiplier, 0.50f, 3.00f, 1.00f);
            SiegePrepMinutes = ClampInt(SiegePrepMinutes, 1, 30);
            SiegeActiveMinutes = ClampInt(SiegeActiveMinutes, 15, 180);
        }

        public WorldRulesConfig Clone()
        {
            return new WorldRulesConfig
            {
                SchemaVersion = SchemaVersion,
                ActivePreset = ActivePreset,
                WorldDisplayName = WorldDisplayName,
                WorldSeed = WorldSeed,
                IslandScale = IslandScale,
                BiomScale = BiomScale,
                WorldSizeKm = WorldSizeKm,
                GlobalClimateTempOffsetC = GlobalClimateTempOffsetC,
                DayNightCycleMinutes = DayNightCycleMinutes,
                StartingSeason = StartingSeason,
                AllowHostTimeScaleControl = AllowHostTimeScaleControl,
                ResourceAbundanceMultiplier = ResourceAbundanceMultiplier,
                ResourceRespawnMultiplier = ResourceRespawnMultiplier,

                EnableEnvironmentalEffects = EnableEnvironmentalEffects,
                CalorieDrainMultiplier = CalorieDrainMultiplier,
                ThirstDrainMultiplier = ThirstDrainMultiplier,
                BodyTempSensitivityMultiplier = BodyTempSensitivityMultiplier,
                FoodSpoilageMultiplier = FoodSpoilageMultiplier,
                RainSpoilageMultiplier = RainSpoilageMultiplier,
                StartingHp = StartingHp,
                StaminaDrainMultiplier = StaminaDrainMultiplier,
                ToolDurabilityLossMultiplier = ToolDurabilityLossMultiplier,
                NaturalHealthRegenMultiplier = NaturalHealthRegenMultiplier,

                StructuralCollapseMode = StructuralCollapseMode,
                StructuralLoadStrengthMultiplier = StructuralLoadStrengthMultiplier,
                MortarAndConcreteCuringMultiplier = MortarAndConcreteCuringMultiplier,
                EnableRainBinderSpoilage = EnableRainBinderSpoilage,
                CarryWeightCapacityMultiplier = CarryWeightCapacityMultiplier,
                EncumbranceEnabled = EncumbranceEnabled,
                MiningAndBuildSpeedMultiplier = MiningAndBuildSpeedMultiplier,
                BuildResourceMultiplier = BuildResourceMultiplier,
                OfflineDecayEnabled = OfflineDecayEnabled,
                AllowCustomAnvilWeaponDesign = AllowCustomAnvilWeaponDesign,

                GlobalDisasterFrequencyMultiplier = GlobalDisasterFrequencyMultiplier,
                GlobalDisasterDamageMultiplier = GlobalDisasterDamageMultiplier,
                BloodMoonIntervalDays = BloodMoonIntervalDays,
                EnableDisasterTitans = EnableDisasterTitans,
                TitanSgpScaleMultiplier = TitanSgpScaleMultiplier,
                ExtremeWeatherFrequencyMultiplier = ExtremeWeatherFrequencyMultiplier,

                CombatDifficultySubPreset = CombatDifficultySubPreset,
                CreatureAggressionMultiplier = CreatureAggressionMultiplier,
                CreatureHealthMultiplier = CreatureHealthMultiplier,
                CreatureDamageMultiplier = CreatureDamageMultiplier,
                PlayerCombatDamageMultiplier = PlayerCombatDamageMultiplier,
                FriendlyFire = FriendlyFire,
                SingleplayerDungeonBossHpCap = SingleplayerDungeonBossHpCap,
                EnableLimbSeveranceAndRegionalDamage = EnableLimbSeveranceAndRegionalDamage,
                PetTamingAndIncubationMultiplier = PetTamingAndIncubationMultiplier,

                PvpMode = PvpMode,
                DeathLootMode = DeathLootMode,
                OfflineRaidShieldEnabled = OfflineRaidShieldEnabled,
                OfflineClanShieldHours = OfflineClanShieldHours,
                OfflineSleeperMode = OfflineSleeperMode,
                MaxClanMembers = MaxClanMembers,
                ClanTerritoryBudgetMultiplier = ClanTerritoryBudgetMultiplier,
                SiegePrepMinutes = SiegePrepMinutes,
                SiegeActiveMinutes = SiegeActiveMinutes,
                PetCapMode = PetCapMode,
                HardcorePermadeath = HardcorePermadeath
            };
        }

        /// <summary>
        /// Platformlar arasi birebir ayni FNV-1a 32-bit kural ozeti (LAN Beacon &amp; Ping Probe).
        /// </summary>
        public uint ComputeDeterministicRulesHash32()
        {
            uint hash = 2166136261u;
            MixInt(ref hash, SchemaVersion);
            MixInt(ref hash, (int)ActivePreset);
            MixInt(ref hash, WorldSeed);
            MixInt(ref hash, (int)IslandScale);
            MixFloat(ref hash, BiomScale);
            MixFloat(ref hash, WorldSizeKm);
            MixFloat(ref hash, GlobalClimateTempOffsetC);
            MixFloat(ref hash, DayNightCycleMinutes);
            MixInt(ref hash, (int)StartingSeason);
            MixBool(ref hash, AllowHostTimeScaleControl);
            MixFloat(ref hash, ResourceAbundanceMultiplier);
            MixFloat(ref hash, ResourceRespawnMultiplier);

            MixBool(ref hash, EnableEnvironmentalEffects);
            MixFloat(ref hash, CalorieDrainMultiplier);
            MixFloat(ref hash, ThirstDrainMultiplier);
            MixFloat(ref hash, BodyTempSensitivityMultiplier);
            MixFloat(ref hash, FoodSpoilageMultiplier);
            MixFloat(ref hash, RainSpoilageMultiplier);
            MixInt(ref hash, StartingHp);
            MixFloat(ref hash, StaminaDrainMultiplier);
            MixFloat(ref hash, ToolDurabilityLossMultiplier);
            MixFloat(ref hash, NaturalHealthRegenMultiplier);

            MixInt(ref hash, (int)StructuralCollapseMode);
            MixFloat(ref hash, StructuralLoadStrengthMultiplier);
            MixFloat(ref hash, MortarAndConcreteCuringMultiplier);
            MixBool(ref hash, EnableRainBinderSpoilage);
            MixFloat(ref hash, CarryWeightCapacityMultiplier);
            MixBool(ref hash, EncumbranceEnabled);
            MixFloat(ref hash, MiningAndBuildSpeedMultiplier);
            MixFloat(ref hash, BuildResourceMultiplier);
            MixBool(ref hash, OfflineDecayEnabled);
            MixBool(ref hash, AllowCustomAnvilWeaponDesign);

            MixFloat(ref hash, GlobalDisasterFrequencyMultiplier);
            MixFloat(ref hash, GlobalDisasterDamageMultiplier);
            MixInt(ref hash, BloodMoonIntervalDays);
            MixBool(ref hash, EnableDisasterTitans);
            MixFloat(ref hash, TitanSgpScaleMultiplier);
            MixFloat(ref hash, ExtremeWeatherFrequencyMultiplier);

            MixInt(ref hash, CombatDifficultySubPreset);
            MixFloat(ref hash, CreatureAggressionMultiplier);
            MixFloat(ref hash, CreatureHealthMultiplier);
            MixFloat(ref hash, CreatureDamageMultiplier);
            MixFloat(ref hash, PlayerCombatDamageMultiplier);
            MixBool(ref hash, FriendlyFire);
            MixFloat(ref hash, SingleplayerDungeonBossHpCap);
            MixBool(ref hash, EnableLimbSeveranceAndRegionalDamage);
            MixFloat(ref hash, PetTamingAndIncubationMultiplier);

            MixInt(ref hash, (int)PvpMode);
            MixInt(ref hash, (int)DeathLootMode);
            MixBool(ref hash, OfflineRaidShieldEnabled);
            MixInt(ref hash, OfflineClanShieldHours);
            MixInt(ref hash, (int)OfflineSleeperMode);
            MixInt(ref hash, MaxClanMembers);
            MixFloat(ref hash, ClanTerritoryBudgetMultiplier);
            MixInt(ref hash, SiegePrepMinutes);
            MixInt(ref hash, SiegeActiveMinutes);
            MixInt(ref hash, (int)PetCapMode);
            MixBool(ref hash, HardcorePermadeath);
            return hash;
        }

        public string BuildShortSummaryBadges()
        {
            var sb = new StringBuilder(96);
            sb.Append(ResourceAbundanceMultiplier.ToString("0.##", CultureInfo.InvariantCulture)).Append("x Kaynak");
            sb.Append(" · Mod-").Append((int)DeathLootMode);
            sb.Append(GlobalDisasterFrequencyMultiplier > 0.001f ? " · 12 Afet" : " · Afetsiz");
            sb.Append(CollapseEnabled ? " · Cokme Acik" : " · Cokme Kapali");
            if (HardcorePermadeath)
            {
                sb.Append(" · Tek Can");
            }

            return sb.ToString();
        }

        public string ToJson(bool indented = true)
        {
            ClampAndValidate();
            var root = new Dictionary<string, object?>
            {
                ["schemaVersion"] = SchemaVersion,
                ["activePreset"] = ActivePreset.ToString(),
                ["world"] = new Dictionary<string, object?>
                {
                    ["worldDisplayName"] = WorldDisplayName,
                    ["worldSeed"] = WorldSeed,
                    ["islandScale"] = IslandScale.ToString(),
                    ["biomScale"] = BiomScale,
                    ["worldSizeKm"] = WorldSizeKm,
                    ["globalClimateTempOffsetC"] = GlobalClimateTempOffsetC,
                    ["dayNightCycleMinutes"] = DayNightCycleMinutes,
                    ["startingSeason"] = StartingSeason.ToString(),
                    ["allowHostTimeScaleControl"] = AllowHostTimeScaleControl,
                    ["resourceAbundanceMultiplier"] = ResourceAbundanceMultiplier,
                    ["resourceRespawnMultiplier"] = ResourceRespawnMultiplier
                },
                ["survival"] = new Dictionary<string, object?>
                {
                    ["enableEnvironmentalEffects"] = EnableEnvironmentalEffects,
                    ["calorieDrainMultiplier"] = CalorieDrainMultiplier,
                    ["thirstDrainMultiplier"] = ThirstDrainMultiplier,
                    ["bodyTempSensitivityMultiplier"] = BodyTempSensitivityMultiplier,
                    ["foodSpoilageMultiplier"] = FoodSpoilageMultiplier,
                    ["rainSpoilageMultiplier"] = RainSpoilageMultiplier,
                    ["startingHp"] = StartingHp,
                    ["staminaDrainMultiplier"] = StaminaDrainMultiplier,
                    ["toolDurabilityLossMultiplier"] = ToolDurabilityLossMultiplier,
                    ["naturalHealthRegenMultiplier"] = NaturalHealthRegenMultiplier
                },
                ["construction"] = new Dictionary<string, object?>
                {
                    ["structuralCollapseMode"] = StructuralCollapseMode.ToString(),
                    ["structuralLoadStrengthMultiplier"] = StructuralLoadStrengthMultiplier,
                    ["mortarAndConcreteCuringMultiplier"] = MortarAndConcreteCuringMultiplier,
                    ["enableRainBinderSpoilage"] = EnableRainBinderSpoilage,
                    ["carryWeightCapacityMultiplier"] = CarryWeightCapacityMultiplier,
                    ["encumbranceEnabled"] = EncumbranceEnabled,
                    ["miningAndBuildSpeedMultiplier"] = MiningAndBuildSpeedMultiplier,
                    ["buildResourceMultiplier"] = BuildResourceMultiplier,
                    ["offlineDecayEnabled"] = OfflineDecayEnabled,
                    ["allowCustomAnvilWeaponDesign"] = AllowCustomAnvilWeaponDesign
                },
                ["disasters"] = new Dictionary<string, object?>
                {
                    ["globalDisasterFrequencyMultiplier"] = GlobalDisasterFrequencyMultiplier,
                    ["globalDisasterDamageMultiplier"] = GlobalDisasterDamageMultiplier,
                    ["bloodMoonIntervalDays"] = BloodMoonIntervalDays,
                    ["enableDisasterTitans"] = EnableDisasterTitans,
                    ["titanSgpScaleMultiplier"] = TitanSgpScaleMultiplier,
                    ["extremeWeatherFrequencyMultiplier"] = ExtremeWeatherFrequencyMultiplier
                },
                ["combat"] = new Dictionary<string, object?>
                {
                    ["combatDifficultySubPreset"] = CombatDifficultySubPreset,
                    ["creatureAggressionMultiplier"] = CreatureAggressionMultiplier,
                    ["creatureHealthMultiplier"] = CreatureHealthMultiplier,
                    ["creatureDamageMultiplier"] = CreatureDamageMultiplier,
                    ["playerCombatDamageMultiplier"] = PlayerCombatDamageMultiplier,
                    ["friendlyFire"] = FriendlyFire,
                    ["singleplayerDungeonBossHpCap"] = SingleplayerDungeonBossHpCap,
                    ["enableLimbSeveranceAndRegionalDamage"] = EnableLimbSeveranceAndRegionalDamage,
                    ["petTamingAndIncubationMultiplier"] = PetTamingAndIncubationMultiplier
                },
                ["clanAndPvp"] = new Dictionary<string, object?>
                {
                    ["pvpMode"] = PvpMode.ToString(),
                    ["deathLootMode"] = DeathLootMode.ToString(),
                    ["offlineRaidShieldEnabled"] = OfflineRaidShieldEnabled,
                    ["offlineClanShieldHours"] = OfflineClanShieldHours,
                    ["offlineSleeperMode"] = OfflineSleeperMode.ToString(),
                    ["maxClanMembers"] = MaxClanMembers,
                    ["clanTerritoryBudgetMultiplier"] = ClanTerritoryBudgetMultiplier,
                    ["siegePrepMinutes"] = SiegePrepMinutes,
                    ["siegeActiveMinutes"] = SiegeActiveMinutes,
                    ["petCapMode"] = PetCapMode.ToString(),
                    ["hardcorePermadeath"] = HardcorePermadeath
                }
            };

            return StratocraftMiniJson.Serialize(root, indented);
        }

        public static bool TryFromJson(string? json, out WorldRulesConfig config, out string error)
        {
            config = new WorldRulesConfig();
            error = string.Empty;

            if (!StratocraftMiniJson.TryParseObject(json, out Dictionary<string, object?> root))
            {
                error = "JSON ayristirilamadi (gecersiz veya bozuk bicim).";
                return false;
            }

            if (!root.ContainsKey("schemaVersion") && !root.ContainsKey("world") && !root.ContainsKey("activePreset"))
            {
                error = "Beklenen WorldRulesConfig alanlari bulunamadi.";
                return false;
            }

            config.SchemaVersion = StratocraftMiniJson.GetInt(root, "schemaVersion", CurrentSchemaVersion);
            config.ActivePreset = StratocraftMiniJson.GetEnum(root, "activePreset", WorldPresetKind.Gercekci);

            Dictionary<string, object?>? world = StratocraftMiniJson.GetObject(root, "world");
            if (world != null)
            {
                config.WorldDisplayName = StratocraftMiniJson.GetString(world, "worldDisplayName", config.WorldDisplayName);
                config.WorldSeed = StratocraftMiniJson.GetInt(world, "worldSeed", config.WorldSeed);
                config.IslandScale = StratocraftMiniJson.GetEnum(world, "islandScale", config.IslandScale);
                config.BiomScale = StratocraftMiniJson.GetFloat(world, "biomScale", config.BiomScale);
                config.WorldSizeKm = StratocraftMiniJson.GetFloat(world, "worldSizeKm", config.WorldSizeKm);
                config.GlobalClimateTempOffsetC = StratocraftMiniJson.GetFloat(world, "globalClimateTempOffsetC", config.GlobalClimateTempOffsetC);
                config.DayNightCycleMinutes = StratocraftMiniJson.GetFloat(world, "dayNightCycleMinutes", config.DayNightCycleMinutes);
                config.StartingSeason = StratocraftMiniJson.GetEnum(world, "startingSeason", config.StartingSeason);
                config.AllowHostTimeScaleControl = StratocraftMiniJson.GetBool(world, "allowHostTimeScaleControl", config.AllowHostTimeScaleControl);
                config.ResourceAbundanceMultiplier = StratocraftMiniJson.GetFloat(world, "resourceAbundanceMultiplier", config.ResourceAbundanceMultiplier);
                config.ResourceRespawnMultiplier = StratocraftMiniJson.GetFloat(world, "resourceRespawnMultiplier", config.ResourceRespawnMultiplier);
            }

            Dictionary<string, object?>? survival = StratocraftMiniJson.GetObject(root, "survival");
            if (survival != null)
            {
                config.EnableEnvironmentalEffects = StratocraftMiniJson.GetBool(survival, "enableEnvironmentalEffects", config.EnableEnvironmentalEffects);
                config.CalorieDrainMultiplier = StratocraftMiniJson.GetFloat(survival, "calorieDrainMultiplier", config.CalorieDrainMultiplier);
                config.ThirstDrainMultiplier = StratocraftMiniJson.GetFloat(survival, "thirstDrainMultiplier", config.ThirstDrainMultiplier);
                config.BodyTempSensitivityMultiplier = StratocraftMiniJson.GetFloat(survival, "bodyTempSensitivityMultiplier", config.BodyTempSensitivityMultiplier);
                config.FoodSpoilageMultiplier = StratocraftMiniJson.GetFloat(survival, "foodSpoilageMultiplier", config.FoodSpoilageMultiplier);
                config.RainSpoilageMultiplier = StratocraftMiniJson.GetFloat(survival, "rainSpoilageMultiplier", config.RainSpoilageMultiplier);
                config.StartingHp = StratocraftMiniJson.GetInt(survival, "startingHp", config.StartingHp);
                config.StaminaDrainMultiplier = StratocraftMiniJson.GetFloat(survival, "staminaDrainMultiplier", config.StaminaDrainMultiplier);
                config.ToolDurabilityLossMultiplier = StratocraftMiniJson.GetFloat(survival, "toolDurabilityLossMultiplier", config.ToolDurabilityLossMultiplier);
                config.NaturalHealthRegenMultiplier = StratocraftMiniJson.GetFloat(survival, "naturalHealthRegenMultiplier", config.NaturalHealthRegenMultiplier);
            }

            Dictionary<string, object?>? construction = StratocraftMiniJson.GetObject(root, "construction");
            if (construction != null)
            {
                config.StructuralCollapseMode = StratocraftMiniJson.GetEnum(construction, "structuralCollapseMode", config.StructuralCollapseMode);
                config.StructuralLoadStrengthMultiplier = StratocraftMiniJson.GetFloat(construction, "structuralLoadStrengthMultiplier", config.StructuralLoadStrengthMultiplier);
                config.MortarAndConcreteCuringMultiplier = StratocraftMiniJson.GetFloat(construction, "mortarAndConcreteCuringMultiplier", config.MortarAndConcreteCuringMultiplier);
                config.EnableRainBinderSpoilage = StratocraftMiniJson.GetBool(construction, "enableRainBinderSpoilage", config.EnableRainBinderSpoilage);
                config.CarryWeightCapacityMultiplier = StratocraftMiniJson.GetFloat(construction, "carryWeightCapacityMultiplier", config.CarryWeightCapacityMultiplier);
                config.EncumbranceEnabled = StratocraftMiniJson.GetBool(construction, "encumbranceEnabled", config.EncumbranceEnabled);
                config.MiningAndBuildSpeedMultiplier = StratocraftMiniJson.GetFloat(construction, "miningAndBuildSpeedMultiplier", config.MiningAndBuildSpeedMultiplier);
                config.BuildResourceMultiplier = StratocraftMiniJson.GetFloat(construction, "buildResourceMultiplier", config.BuildResourceMultiplier);
                config.OfflineDecayEnabled = StratocraftMiniJson.GetBool(construction, "offlineDecayEnabled", config.OfflineDecayEnabled);
                config.AllowCustomAnvilWeaponDesign = StratocraftMiniJson.GetBool(construction, "allowCustomAnvilWeaponDesign", config.AllowCustomAnvilWeaponDesign);
            }

            Dictionary<string, object?>? disasters = StratocraftMiniJson.GetObject(root, "disasters");
            if (disasters != null)
            {
                config.GlobalDisasterFrequencyMultiplier = StratocraftMiniJson.GetFloat(disasters, "globalDisasterFrequencyMultiplier", config.GlobalDisasterFrequencyMultiplier);
                config.GlobalDisasterDamageMultiplier = StratocraftMiniJson.GetFloat(disasters, "globalDisasterDamageMultiplier", config.GlobalDisasterDamageMultiplier);
                config.BloodMoonIntervalDays = StratocraftMiniJson.GetInt(disasters, "bloodMoonIntervalDays", config.BloodMoonIntervalDays);
                config.EnableDisasterTitans = StratocraftMiniJson.GetBool(disasters, "enableDisasterTitans", config.EnableDisasterTitans);
                config.TitanSgpScaleMultiplier = StratocraftMiniJson.GetFloat(disasters, "titanSgpScaleMultiplier", config.TitanSgpScaleMultiplier);
                config.ExtremeWeatherFrequencyMultiplier = StratocraftMiniJson.GetFloat(disasters, "extremeWeatherFrequencyMultiplier", config.ExtremeWeatherFrequencyMultiplier);
            }

            Dictionary<string, object?>? combat = StratocraftMiniJson.GetObject(root, "combat");
            if (combat != null)
            {
                config.CombatDifficultySubPreset = StratocraftMiniJson.GetInt(combat, "combatDifficultySubPreset", config.CombatDifficultySubPreset);
                config.CreatureAggressionMultiplier = StratocraftMiniJson.GetFloat(combat, "creatureAggressionMultiplier", config.CreatureAggressionMultiplier);
                config.CreatureHealthMultiplier = StratocraftMiniJson.GetFloat(combat, "creatureHealthMultiplier", config.CreatureHealthMultiplier);
                config.CreatureDamageMultiplier = StratocraftMiniJson.GetFloat(combat, "creatureDamageMultiplier", config.CreatureDamageMultiplier);
                config.PlayerCombatDamageMultiplier = StratocraftMiniJson.GetFloat(combat, "playerCombatDamageMultiplier", config.PlayerCombatDamageMultiplier);
                config.FriendlyFire = StratocraftMiniJson.GetBool(combat, "friendlyFire", config.FriendlyFire);
                config.SingleplayerDungeonBossHpCap = StratocraftMiniJson.GetFloat(combat, "singleplayerDungeonBossHpCap", config.SingleplayerDungeonBossHpCap);
                config.EnableLimbSeveranceAndRegionalDamage = StratocraftMiniJson.GetBool(combat, "enableLimbSeveranceAndRegionalDamage", config.EnableLimbSeveranceAndRegionalDamage);
                config.PetTamingAndIncubationMultiplier = StratocraftMiniJson.GetFloat(combat, "petTamingAndIncubationMultiplier", config.PetTamingAndIncubationMultiplier);
            }

            Dictionary<string, object?>? clanAndPvp = StratocraftMiniJson.GetObject(root, "clanAndPvp");
            if (clanAndPvp != null)
            {
                config.PvpMode = StratocraftMiniJson.GetEnum(clanAndPvp, "pvpMode", config.PvpMode);
                config.DeathLootMode = StratocraftMiniJson.GetEnum(clanAndPvp, "deathLootMode", config.DeathLootMode);
                config.OfflineRaidShieldEnabled = StratocraftMiniJson.GetBool(clanAndPvp, "offlineRaidShieldEnabled", config.OfflineRaidShieldEnabled);
                config.OfflineClanShieldHours = StratocraftMiniJson.GetInt(clanAndPvp, "offlineClanShieldHours", config.OfflineClanShieldHours);
                config.OfflineSleeperMode = StratocraftMiniJson.GetEnum(clanAndPvp, "offlineSleeperMode", config.OfflineSleeperMode);
                config.MaxClanMembers = StratocraftMiniJson.GetInt(clanAndPvp, "maxClanMembers", config.MaxClanMembers);
                config.ClanTerritoryBudgetMultiplier = StratocraftMiniJson.GetFloat(clanAndPvp, "clanTerritoryBudgetMultiplier", config.ClanTerritoryBudgetMultiplier);
                config.SiegePrepMinutes = StratocraftMiniJson.GetInt(clanAndPvp, "siegePrepMinutes", config.SiegePrepMinutes);
                config.SiegeActiveMinutes = StratocraftMiniJson.GetInt(clanAndPvp, "siegeActiveMinutes", config.SiegeActiveMinutes);
                config.PetCapMode = StratocraftMiniJson.GetEnum(clanAndPvp, "petCapMode", config.PetCapMode);
                config.HardcorePermadeath = StratocraftMiniJson.GetBool(clanAndPvp, "hardcorePermadeath", config.HardcorePermadeath);
            }

            config.ClampAndValidate();
            return true;
        }

        public static int DeriveDeterministicSeed(string? seedText, int fallbackSeed = 14532026)
        {
            if (string.IsNullOrWhiteSpace(seedText))
            {
                return fallbackSeed;
            }

            string trimmed = seedText!.Trim();
            if (int.TryParse(trimmed, NumberStyles.Integer, CultureInfo.InvariantCulture, out int numeric))
            {
                return numeric;
            }

            uint hash = 2166136261u;
            for (int i = 0; i < trimmed.Length; i++)
            {
                hash ^= trimmed[i];
                hash *= 16777619u;
            }

            return (int)(hash & 0x7FFFFFFFu);
        }

        private static float SanitizeFloat(float value, float fallback)
        {
            return float.IsNaN(value) || float.IsInfinity(value) ? fallback : value;
        }

        private static float ClampFloat(float value, float min, float max, float fallback)
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
            {
                return fallback;
            }

            if (value < min) return min;
            if (value > max) return max;
            return value;
        }

        private static int ClampInt(int value, int min, int max)
        {
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }

        private static void MixInt(ref uint hash, int v)
        {
            unchecked
            {
                hash ^= (uint)v;
                hash *= 16777619u;
            }
        }

        private static void MixBool(ref uint hash, bool b)
        {
            MixInt(ref hash, b ? 1 : 0);
        }

        private static void MixFloat(ref uint hash, float f)
        {
            // Quantize to 0.001 so identical decimal values produce identical hashes
            int quantized = (int)Math.Round(SanitizeFloat(f, 0f) * 1000.0f);
            MixInt(ref hash, quantized);
        }
    }
}
